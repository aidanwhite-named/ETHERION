using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Json;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Api
{
    // /ws — 옛 HTTP API와 같은 흐름을 내주는 둘째 출입구 (서버 계획 Task 22). Node 서버에는 없다(C#만).
    //   1) 첫 메시지 { t: "auth", token } → { t: "auth", ok: true, id } · 실패면 { t: "auth", ok: false, msg }를 보내고 닫는다
    //      (세션 · 관리자 자리(adminFrom tailnet) 검사는 HTTP와 같다)
    //   2) { t: "req", id, path: "/api/…", method?, body } → { t: "res", id, status, body } — HTTP와 같은 처리(HttpApi.Run: 큐 · 한도 · 세션 단계)
    //      (몸 없이 끝난 요청 — Node res.end() — 은 body: null)
    //   3) { t: "sub", ch: "room" | "match" | "lobby" | "relay", …커서 } → 커서보다 새 것이 생길 때마다 { t: ch, status, …옛 롱폴의 답 }
    //        room { ver } · match { id, ver, ln, en } · lobby { n, nv } · relay { code, key, n }
    //      속은 그 롱폴(POST /api/room {a:"poll"} …)을 커서를 옮겨 가며 되풀이하는 것 — 붙잡는 시간이 끝나 바뀐 것 없이 돌아온 답은 보내지 않는다.
    //      gone · 실패(ok: false) · HTTP 상태가 200이 아니면 그 답을 보내고 구독을 끝낸다. 같은 ch를 다시 sub하면 앞 구독을 바꾼다.
    //      다시 연결한 기기는 마지막으로 받은 커서로 sub하면 그 뒤부터 이어 받는다.
    //   4) { t: "unsub", ch }
    public sealed class WsApi
    {
        public const int MaxMsg = 1000000;   // 메시지 하나(HTTP 몸과 같은 1e6)
        readonly EtherionServer _s;
        public WsApi(EtherionServer s) { _s = s; }

        sealed class Conn
        {
            public WebSocket Ws;
            public readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);
            public string Token, Ip;
            public readonly Dictionary<string, CancellationTokenSource> Subs = new Dictionary<string, CancellationTokenSource>(StringComparer.Ordinal);
            public CancellationTokenSource Life = new CancellationTokenSource();
        }

        public async Task Handle(HttpContext ctx)
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            var c = new Conn { Ws = await ctx.WebSockets.AcceptWebSocketAsync() };
            c.Ip = Limits.IpOf(ctx.Connection.RemoteIpAddress == null ? "" : ctx.Connection.RemoteIpAddress.ToString(), ctx.Request.Headers["X-Forwarded-For"].Count == 0 ? null : ctx.Request.Headers["X-Forwarded-For"].ToString());
            try
            {
                var first = await Receive(c);
                if (first == null) return;
                if (!await Auth(c, first)) { await Close(c, WebSocketCloseStatus.PolicyViolation, "auth"); return; }
                for (;;)
                {
                    var m = await Receive(c);
                    if (m == null) break;
                    var o = m as JObject;
                    string t = o != null ? JsValue.Str(o["t"] ?? "") : "";
                    if (t == "req") _ = Req(c, o);
                    else if (t == "sub") Sub(c, o);
                    else if (t == "unsub") Unsub(c, JsValue.Str(o["ch"] ?? ""));
                    else await Send(c, new JObject { ["t"] = "error", ["msg"] = "모르는 메시지입니다." });
                }
            }
            catch (WebSocketException) { }
            catch (OperationCanceledException) { }
            finally
            {
                c.Life.Cancel();
                lock (c.Subs) { foreach (var x in c.Subs.Values) x.Cancel(); c.Subs.Clear(); }
                if (c.Ws.State == WebSocketState.Open) { try { await Close(c, WebSocketCloseStatus.NormalClosure, ""); } catch (Exception) { } }
            }
        }

        async Task<bool> Auth(Conn c, JToken first)
        {
            var o = first as JObject;
            if (o == null || JsValue.Str(o["t"] ?? "") != "auth") { await Send(c, new JObject { ["t"] = "auth", ["ok"] = false, ["msg"] = "먼저 로그인 토큰을 보내 주세요." }); return false; }
            string tok = JsValue.Truthy(o["token"]) ? JsValue.Str(o["token"]) : "";
            var r = await _s.Serial.Run(() =>
            {
                var sess = _s.Sessions.Of("Bearer " + tok);
                if (sess == null) return new JObject { ["t"] = "auth", ["ok"] = false, ["auth"] = false, ["msg"] = HttpApi.MsgNoSession };
                if (JsValue.Truthy(sess.U["admin"]) && !Limits.AdminPlaceOk(_s.Cfg.AdminFrom, c.Ip)) return new JObject { ["t"] = "auth", ["ok"] = false, ["msg"] = HttpApi.MsgAdminPlace };
                return new JObject { ["t"] = "auth", ["ok"] = true, ["id"] = sess.U["id"] };
            });
            await Send(c, r);
            if (!(bool)r["ok"]) return false;
            c.Token = tok;
            return true;
        }

        ApiRequest Make(Conn c, string path, string method, JToken body, CancellationToken aborted)
        {
            return new ApiRequest
            {
                Route = path.Split('?')[0], Method = method, Body = body ?? new JObject(), Ip = c.Ip, Aborted = aborted,
                Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Authorization"] = "Bearer " + c.Token }
            };
        }

        async Task Req(Conn c, JObject o)
        {
            var id = o["id"];
            string path = JsValue.Truthy(o["path"]) ? JsValue.Str(o["path"]) : "";
            string method = JsValue.Truthy(o["method"]) ? JsValue.Str(o["method"]).ToUpperInvariant() : "POST";
            if (!path.StartsWith("/api/", StringComparison.Ordinal))
            {
                await Send(c, new JObject { ["t"] = "res", ["id"] = id, ["status"] = 404, ["body"] = new JObject { ["ok"] = false, ["msg"] = HttpApi.MsgNoRoute } });
                return;
            }
            var body = method == "POST" ? (o["body"] == null || o["body"].Type == JTokenType.Null ? new JObject() : o["body"]) : new JObject();
            var res = await _s.Api.Run(Make(c, path, method, body, c.Life.Token));
            await Send(c, new JObject { ["t"] = "res", ["id"] = id, ["status"] = res.Closed ? 0 : res.Status, ["body"] = res.Closed ? null : res.Body });
        }

        // 구독: 채널마다 롱폴 경로 · 묻는 몸 · 커서 옮기기
        static readonly Dictionary<string, (string path, string a, string[] keys)> Chans = new Dictionary<string, (string, string, string[])>(StringComparer.Ordinal)
        {
            ["room"] = ("/api/room", "poll", new[] { "ver" }),
            ["match"] = ("/api/match", "poll", new[] { "id", "ver", "ln", "en" }),
            ["lobby"] = ("/api/lobby", "poll", new[] { "n", "nv" }),
            ["relay"] = ("/api/relay", "recv", new[] { "code", "key", "n" }),
        };

        void Sub(Conn c, JObject o)
        {
            string ch = JsValue.Str(o["ch"] ?? "");
            if (!Chans.ContainsKey(ch)) { _ = Send(c, new JObject { ["t"] = "error", ["msg"] = "모르는 구독입니다.", ["ch"] = ch }); return; }
            var cts = CancellationTokenSource.CreateLinkedTokenSource(c.Life.Token);
            lock (c.Subs) { CancellationTokenSource old; if (c.Subs.TryGetValue(ch, out old)) old.Cancel(); c.Subs[ch] = cts; }
            var spec = Chans[ch];
            var body = new JObject { ["a"] = spec.a };
            foreach (var k in spec.keys) if (o[k] != null) body[k] = o[k].DeepClone();
            _ = Loop(c, ch, spec.path, body, cts);
        }

        void Unsub(Conn c, string ch)
        {
            lock (c.Subs) { CancellationTokenSource old; if (c.Subs.TryGetValue(ch, out old)) { old.Cancel(); c.Subs.Remove(ch); } }
        }

        async Task Loop(Conn c, string ch, string path, JObject body, CancellationTokenSource cts)
        {
            try
            {
                bool first = true;
                while (!cts.IsCancellationRequested)
                {
                    var res = await _s.Api.Run(Make(c, path, "POST", body.DeepClone(), cts.Token));
                    if (cts.IsCancellationRequested || res.Closed) return;
                    var b = res.Body as JObject;
                    bool stop = res.Status != 200 || b == null || (b["ok"] != null && !JsValue.Truthy(b["ok"])) || JsValue.Truthy(b["gone"]);
                    bool moved = Advance(ch, body, b);
                    if (first || moved || stop)
                    {
                        var push = new JObject { ["t"] = ch, ["status"] = res.Status };
                        if (b != null) foreach (var p in b.Properties()) push[p.Name] = p.Value;
                        await Send(c, push);
                    }
                    first = false;
                    if (stop) return;
                }
            }
            catch (Exception e) when (!(e is OperationCanceledException)) { if (!(e is WebSocketException)) _s.Log.Error(e); }
            catch (OperationCanceledException) { }
            finally
            {
                lock (c.Subs) { CancellationTokenSource cur; if (c.Subs.TryGetValue(ch, out cur) && cur == cts) c.Subs.Remove(ch); }
            }
        }

        // 답에서 커서를 옮긴다 — 옮겼으면 참
        static bool Advance(string ch, JObject body, JObject b)
        {
            if (b == null) return false;
            bool moved = false;
            Action<string, JToken> set = (k, v) =>
            {
                if (v == null || v.Type == JTokenType.Null) return;
                if (body[k] == null || !JToken.DeepEquals(body[k], v)) { body[k] = v.DeepClone(); moved = true; }
            };
            if (ch == "room") { var r = b["room"] as JObject; if (r != null) set("ver", r["ver"]); }
            else if (ch == "match") { set("ver", b["ver"]); set("ln", b["ln"]); set("en", b["en"]); }
            else if (ch == "lobby") { set("n", b["n"]); set("nv", b["nv"]); }
            else if (ch == "relay") { var ms = b["ms"] as JArray; if (ms != null && ms.Count > 0) set("n", ms[ms.Count - 1]["n"]); }
            return moved;
        }

        // ---------- 보내기 · 받기 ----------
        async Task Send(Conn c, JToken o)
        {
            var bytes = Encoding.UTF8.GetBytes(JsJson.Stringify(o));
            await c.SendLock.WaitAsync();
            try { if (c.Ws.State == WebSocketState.Open) await c.Ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None); }
            catch (WebSocketException) { }
            finally { c.SendLock.Release(); }
        }

        static async Task Close(Conn c, WebSocketCloseStatus st, string why)
        {
            await c.SendLock.WaitAsync();
            try { await c.Ws.CloseAsync(st, why, CancellationToken.None); }
            catch (Exception) { }
            finally { c.SendLock.Release(); }
        }

        // 글 메시지 하나(JSON) — 닫힘이면 null. 너무 크거나 JSON이 아니면 { } 대신 error를 보내고 다음 것을 기다린다
        async Task<JToken> Receive(Conn c)
        {
            for (;;)
            {
                var buf = new byte[16384];
                var ms = new System.IO.MemoryStream();
                WebSocketReceiveResult r;
                bool big = false;
                do
                {
                    r = await c.Ws.ReceiveAsync(new ArraySegment<byte>(buf), c.Life.Token);
                    if (r.MessageType == WebSocketMessageType.Close) return null;
                    if (!big) ms.Write(buf, 0, r.Count);
                    if (ms.Length > MaxMsg) { big = true; ms.SetLength(0); }
                } while (!r.EndOfMessage);
                if (big) { await Send(c, new JObject { ["t"] = "error", ["msg"] = HttpApi.MsgBadBody }); continue; }
                try { return JsJson.Parse(new UTF8Encoding(false, false).GetString(ms.GetBuffer(), 0, (int)ms.Length)); }
                catch (Exception) { await Send(c, new JObject { ["t"] = "error", ["msg"] = HttpApi.MsgBadBody }); }
            }
        }
    }
}
