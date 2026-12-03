using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Api
{
    // 처리 함수의 답: 바로 답(Status · Body) · 큐 밖에서 기다린 뒤 답(Later — 롱폴 · 메일) · 몸 없이 끝(Closed — Node `res.end()`)
    public sealed class ApiResult
    {
        public int Status = 200;
        public JToken Body;
        public Func<Task<ApiResult>> Later;
        public bool Closed;

        public static ApiResult Ok(JToken body) { return new ApiResult { Body = body }; }
        public static ApiResult Of(int status, JToken body) { return new ApiResult { Status = status, Body = body }; }
        public static ApiResult Wait(Func<Task<ApiResult>> later) { return new ApiResult { Later = later }; }
        public static ApiResult End() { return new ApiResult { Closed = true }; }
        public static ApiResult Msg(int status, string msg) { return Of(status, new JObject { ["ok"] = false, ["msg"] = msg }); }
    }

    // 요청 하나
    public sealed class ApiRequest
    {
        public HttpContext Ctx;
        public string Route;          // url.split("?")[0]
        public string Method;
        public JToken Body;           // POST 몸(빈 몸이면 {}), POST가 아니면 {}
        public string Ip;             // ipOf(req)
        public Sessions.Sess Sess;    // 로그인 뒤 단계에서만
        public CancellationToken Aborted;   // 기기가 끊음(HTTP: RequestAborted · WebSocket: 구독을 끝냄 · 연결이 끊김)
        public IDictionary<string, string> Headers;   // WebSocket의 req: 머리 대신(Authorization 등). null이면 HTTP 요청의 머리
        public string Header(string name)
        {
            if (Headers != null) { string h; return Headers.TryGetValue(name, out h) ? h : null; }
            var v = Ctx.Request.Headers[name]; return v.Count == 0 ? null : v.ToString();
        }
    }

    // 경로 단계 (server.js 712–744의 차례)
    public enum Phase
    {
        Open,        // 로그인 전 (hello · auth · register · login · guest · billing/catalog)
        NoApiLimit,  // 로그인 뒤, api 한도 밖 (relay · match · lobby — 저마다 한도)
        Session      // 로그인 뒤, api 한도 안 (room · admin/bots · logout · me · account · billing/order · ops · trade)
    }

    // server.js 704–746 요청 처리를 같은 차례 · 같은 응답 · 같은 글로. 경로는 표(Add)로 붙인다 — 뒤 Task들이 기능을 더하는 자리.
    public sealed class HttpApi
    {
        public const int MaxBody = 1000000;   // readBody: n > 1e6이면 거절
        public const string MsgBadBody = "요청을 읽지 못했습니다.";
        public const string MsgNoSession = "로그인이 필요합니다. (서버의 세션이 끝났습니다)";
        public const string MsgAdminPlace = "관리자는 이 주소에서 쓸 수 없습니다.";
        public const string MsgTooMany = "요청이 너무 잦습니다. 잠시 뒤에 다시 해 주세요.";
        public const string MsgNoRoute = "없는 주소입니다.";
        public const string MsgServerError = "서버에서 문제가 생겼습니다. 잠시 뒤에 다시 해 주세요.";

        sealed class Entry { public Phase Phase; public Func<string, string, bool> Match; public Func<ApiRequest, ApiResult> Handle; }

        readonly EtherionServer _s;
        readonly List<Entry> _routes = new List<Entry>();

        // /api/ 밖의 요청 (정적 파일 — Task 20 어댑터). 기본은 404 "Not found"
        public Func<HttpContext, Task> Static;

        public HttpApi(EtherionServer s)
        {
            _s = s;
            Static = async ctx => { ctx.Response.StatusCode = 404; await WriteText(ctx, "Not found"); };
            AddExact(Phase.Open, "/api/hello", null, r => ApiResult.Ok(_s.Hello()));
        }

        // 경로 붙이기. method가 null이면 아무 방식이나(Node에서 방식을 보지 않는 경로)
        public void AddExact(Phase phase, string route, string method, Func<ApiRequest, ApiResult> handle)
        {
            Add(phase, (r, m) => r == route && (method == null || m == method), handle);
        }

        public void Add(Phase phase, Func<string, string, bool> match, Func<ApiRequest, ApiResult> handle)
        {
            _routes.Add(new Entry { Phase = phase, Match = match, Handle = handle });
        }

        Entry Find(Phase phase, string route, string method)
        {
            foreach (var e in _routes) if (e.Phase == phase && e.Match(route, method)) return e;
            return null;
        }

        // cors(res): 모든 답에
        public static void Cors(HttpResponse res)
        {
            var h = res.Headers;
            h["Access-Control-Allow-Origin"] = "*";
            h["Access-Control-Allow-Headers"] = "Authorization, Content-Type";
            h["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "SAMEORIGIN";
            h["Content-Security-Policy"] = "frame-ancestors 'self'; object-src 'none'; base-uri 'self'";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        }

        public async Task Handle(HttpContext ctx)
        {
            Cors(ctx.Response);
            string method = ctx.Request.Method;
            if (method == "OPTIONS") { ctx.Response.StatusCode = 204; return; }
            string url = RawUrl(ctx);
            if (!url.StartsWith("/api/", StringComparison.Ordinal))
            {
                try { await Static(ctx); }
                catch (Exception e) { _s.Log.Error(e); if (!ctx.Response.HasStarted) ctx.Response.StatusCode = 500; }
                return;
            }
            var req = new ApiRequest { Ctx = ctx, Route = url.Split('?')[0], Method = method, Body = new JObject() };
            if (method == "POST")
            {
                req.Body = await ReadBody(ctx);
                if (req.Body == null) { await Send(ctx, 400, Fail(MsgBadBody)); return; }
            }
            req.Ip = Limits.IpOf(ctx.Connection.RemoteIpAddress == null ? "" : ctx.Connection.RemoteIpAddress.ToString(), req.Header("X-Forwarded-For"));
            req.Aborted = ctx.RequestAborted;
            var res = await Run(req);
            if (res.Closed) return;
            try { await Send(ctx, res.Status, res.Body); }
            catch (Exception e) { _s.Log.Error(e); throw; }
        }

        // 요청 하나를 끝까지(큐 안의 처리 → 큐 밖의 기다림). HTTP와 WebSocket(req · sub)이 함께 쓴다
        public async Task<ApiResult> Run(ApiRequest req)
        {
            try
            {
                var res = await _s.Serial.Run(() => Dispatch(req));
                while (res.Later != null) res = await res.Later();
                return res;
            }
            catch (Exception e)
            {
                _s.Log.Error(e);   // 자세한 내용은 서버 기록에만
                return ApiResult.Msg(500, MsgServerError);
            }
        }

        // 큐 안: 경로 찾기 · 세션 · 한도 · 처리
        ApiResult Dispatch(ApiRequest req)
        {
            var open = Find(Phase.Open, req.Route, req.Method);
            if (open != null) return open.Handle(req);
            var sess = _s.Sessions.Of(req.Header("Authorization"));
            if (sess == null) return ApiResult.Of(401, new JObject { ["ok"] = false, ["auth"] = false, ["msg"] = MsgNoSession });
            if (Json.JsValue.Truthy(sess.U["admin"]) && !Limits.AdminPlaceOk(_s.Cfg.AdminFrom, req.Ip)) return ApiResult.Msg(403, MsgAdminPlace);
            req.Sess = sess;
            var free = Find(Phase.NoApiLimit, req.Route, req.Method);
            if (free != null) return free.Handle(req);
            if (_s.Limits.Limited("api", sess.Key)) return ApiResult.Msg(429, MsgTooMany);
            _s.Limits.Hit("api", sess.Key);
            var e = Find(Phase.Session, req.Route, req.Method);
            if (e != null) return e.Handle(req);
            return ApiResult.Msg(404, MsgNoRoute);
        }

        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }

        // req.url 그대로(경로 + ?질의)
        public static string RawUrl(HttpContext ctx)
        {
            var f = ctx.Features.Get<IHttpRequestFeature>();
            string raw = f != null ? f.RawTarget : null;
            if (string.IsNullOrEmpty(raw)) raw = (ctx.Request.PathBase + ctx.Request.Path).Value + ctx.Request.QueryString.Value;
            return string.IsNullOrEmpty(raw) ? "/" : raw;
        }

        // readBody: 빈 몸 → {}, 1e6바이트 넘음 · JSON이 아님 → null(400). Node는 넘치면 연결을 끊는다 — C#은 400 글로 답함(QUIRKS 서버 절)
        static async Task<JToken> ReadBody(HttpContext ctx)
        {
            var ms = new MemoryStream();
            var buf = new byte[16384];
            try
            {
                int n;
                while ((n = await ctx.Request.Body.ReadAsync(buf, 0, buf.Length)) > 0)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > MaxBody) return null;
                }
            }
            catch (Exception) { return null; }
            if (ms.Length == 0) return new JObject();
            try { return JsJson.Parse(new UTF8Encoding(false, false).GetString(ms.GetBuffer(), 0, (int)ms.Length)); }
            catch (Exception) { return null; }
        }

        // send(res, code, obj)
        public static async Task Send(HttpContext ctx, int code, JToken obj)
        {
            var body = Encoding.UTF8.GetBytes(JsJson.Stringify(obj) ?? "");
            ctx.Response.StatusCode = code;
            ctx.Response.Headers["Content-Type"] = "application/json; charset=utf-8";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.ContentLength = body.Length;
            await ctx.Response.Body.WriteAsync(body, 0, body.Length);
        }

        static async Task WriteText(HttpContext ctx, string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            ctx.Response.ContentLength = b.Length;
            await ctx.Response.Body.WriteAsync(b, 0, b.Length);
        }
    }
}
