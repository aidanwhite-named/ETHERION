using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Etherion.Core.Js;
using Etherion.Server.Api;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/lobby.js 그대로 — 대기실 채팅(메모리에만) · 관리자 공지(db.notices).
    //   POST /api/lobby { a: poll(롱폴) · say · notices · setNotices } — 로그인 뒤, api 한도 밖(lobbyChat · lobbyChatMin · lobbyNotice 한도)
    public sealed class Lobby
    {
        // LOBBY (lobby.js 19–29)
        public const int ChatMax = 200, Keep = 100, First = 50, HoldMs = 20000, SeenMs = 45000, SameMs = 30000, NoticesMax = 8, NoticeLen = 300, NoticeLines = 4;

        sealed class Said { public string Text; public long At; }

        readonly EtherionServer _s;
        readonly List<JObject> _msgs = new List<JObject>();   // { n, from, admin, guest, text, at }
        long _lastN;
        readonly WaitList _waiters = new WaitList();
        readonly OrderedMap<string, long> _seen = new OrderedMap<string, long>();   // uid → 마지막으로 물은 때
        readonly OrderedMap<string, Said> _lastSay = new OrderedMap<string, Said>();

        public Lobby(EtherionServer s) { _s = s; }

        long Now { get { return _s.Now; } }

        // ---------- 글 다듬기 ----------
        // 줄바꿈(\n) 말고 제어 글자 · 보이지 않는 글자 · 글 방향 뒤집기
        static bool IsCtrl(char c) { return (c <= '\u001f' && c != '\n') || c == '\u007f' || (c >= '\u200b' && c <= '\u200f') || (c >= '\u2028' && c <= '\u202f') || c == '\ufeff'; }

        static string Prep(JToken s)
        {
            string t = s == null || s.Type == JTokenType.Null || s.Type == JTokenType.Undefined ? "" : JsValue.Str(s);
            t = t.Replace("\r\n", "\n").Replace('\r', '\n');
            var a = t.ToCharArray();
            for (int i = 0; i < a.Length; i++) if (IsCtrl(a[i])) a[i] = ' ';
            return new string(a);
        }

        public static string Clean(JToken s, int n) { return JsValue.Slice(JsValue.Trim(JsValue.Collapse(Prep(s))), n); }

        public static string CleanNotice(JToken s)
        {
            var lines = Prep(s).Split('\n').Select(l => JsValue.Trim(JsValue.Collapse(l))).Where(l => l.Length > 0).Take(NoticeLines);
            return JsValue.Slice(string.Join("\n", lines), NoticeLen);
        }

        // ---------- 공지 (db.notices) ----------
        JObject Store() { return _s.Db.Notices; }

        JArray NoticeView()
        {
            var a = new JArray();
            foreach (var x in (JArray)Store()["list"])
            {
                var o = new JObject();
                foreach (var k in new[] { "id", "text", "at" })
                {
                    var v = x is JObject xo ? xo[k] : null;
                    if (v != null && v.Type != JTokenType.Undefined) o[k] = v.DeepClone();
                }
                a.Add(o);
            }
            return a;
        }

        static bool SameVer(JToken b, JToken ver)
        {
            // (+b.nv || 0) !== N.ver — N.ver가 숫자가 아니면 늘 다르다
            if (ver == null || (ver.Type != JTokenType.Integer && ver.Type != JTokenType.Float)) return false;
            return JsValue.NumOr0(b) == JsJsonNum(ver);
        }
        static double JsJsonNum(JToken t) { return Etherion.Core.Meta.JsJson.NumberOf((JValue)t); }

        // ---------- 알림 ----------
        void Bump() { _waiters.WakeAll(); }

        public int Online()
        {
            long now = Now; int k = 0;
            foreach (var kv in _seen.ToList()) { if (now - kv.Value > SeenMs) _seen.Remove(kv.Key); else k++; }
            return k;
        }

        JArray Since(JToken nt)
        {
            double n = Math.Floor(JsValue.NumOr0(nt));
            IEnumerable<JObject> list = n <= 0 || n > _lastN ? _msgs.Skip(Math.Max(0, _msgs.Count - First)) : _msgs.Where(m => (long)m["n"] > n);   // 처음 · 서버를 다시 켠 뒤
            var a = new JArray(); foreach (var m in list) a.Add(m.DeepClone());
            return a;
        }

        JObject Answer(JObject b)
        {
            var N = Store();
            var o = new JObject { ["ok"] = true, ["msgs"] = Since(b["n"]), ["n"] = _lastN };
            if (N["ver"] != null) o["nv"] = N["ver"].DeepClone();   // undefined면 빠짐
            o["online"] = Online();
            if (!SameVer(b["nv"], N["ver"])) o["notices"] = NoticeView();
            return o;
        }

        // ---------- 요청 ----------
        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }

        ApiResult Poll(JObject u, JObject b, CancellationToken aborted)
        {
            string uid = JsValue.Str(u["id"]);
            _seen[uid] = Now;
            var N = Store();
            double n = Math.Floor(JsValue.NumOr0(b["n"]));
            if (n != _lastN || !SameVer(b["nv"], N["ver"])) return ApiResult.Ok(Answer(b));
            Hold h = null;
            h = _s.Streams.Begin(uid, () => { _seen[uid] = Now; return Answer(b); });
            _waiters.Add(h);
            return _s.Streams.Wait(h, HoldMs, () => { _waiters.Remove(h); h.Done(); }, () => _waiters.Remove(h), aborted);
        }

        JObject Say(JObject u, JObject b)
        {
            string uid = JsValue.Str(u["id"]);
            string text = Clean(b["text"], ChatMax); if (text.Length == 0) return Fail("빈 글입니다.");
            var L = _s.Limits;
            if (L.Limited("lobbyChat", uid) || L.Limited("lobbyChatMin", uid)) return Fail("채팅이 너무 잦습니다. 잠깐 쉬었다가 보내 주세요.");
            Said prev; _lastSay.TryGetValue(uid, out prev); long now = Now;
            if (prev != null && prev.Text == text && now - prev.At < SameMs) return Fail("같은 글을 잇달아 보낼 수 없습니다.");
            L.Hit("lobbyChat", uid); L.Hit("lobbyChatMin", uid);
            _lastSay[uid] = new Said { Text = text, At = now };
            _seen[uid] = now;
            _msgs.Add(new JObject { ["n"] = ++_lastN, ["from"] = uid, ["admin"] = JsValue.Truthy(u["admin"]), ["guest"] = JsValue.Truthy(u["guest"]), ["text"] = text, ["at"] = now });
            if (_msgs.Count > Keep) _msgs.RemoveRange(0, _msgs.Count - Keep);
            Bump();
            return new JObject { ["ok"] = true, ["n"] = _lastN };
        }

        JObject SetNotices(JObject u, JObject b)
        {
            string uid = JsValue.Str(u["id"]);
            if (!JsValue.Truthy(u["admin"])) return Fail("관리자만 공지를 고칠 수 있습니다.");
            var L = _s.Limits;
            if (L.Limited("lobbyNotice", uid)) return Fail("너무 잦습니다. 잠깐 뒤에 다시 저장해 주세요.");
            L.Hit("lobbyNotice", uid);
            var arr = b["list"] as JArray;
            if (arr == null) return Fail("공지 목록이 없습니다.");
            var N = Store(); long now = Now;
            var old = new Dictionary<string, JToken>();
            foreach (var x in (JArray)N["list"])
            {
                var t = x is JObject xo ? xo["text"] : null;
                // new Map(list.map(x => [x.text, x])) — 열쇠는 x.text 그대로(글이 아니면 글 열쇠와 맞지 않는다)
                if (t != null && t.Type == JTokenType.String) old[(string)t] = x;
            }
            var list = new JArray();
            foreach (var text in arr.Take(NoticesMax).Select(CleanNotice).Where(t => t.Length > 0))
            {
                JToken o;
                list.Add(old.TryGetValue(text, out o) ? o.DeepClone() : new JObject { ["id"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)), ["text"] = text, ["at"] = now, ["by"] = uid });
            }
            N["list"] = list;
            N["ver"] = JsValue.NumToken((JsValue.Truthy(N["ver"]) ? JsValue.Num(N["ver"]) : 1) + 1);
            _s.Db.MarkDirty();
            _s.Log.Log("공지", uid + " · " + list.Count + "개");
            Bump();
            return new JObject { ["ok"] = true, ["list"] = NoticeView(), ["nv"] = N["ver"].DeepClone() };
        }

        public ApiResult Handle(JObject u, JToken body, CancellationToken aborted)
        {
            if (u == null) return ApiResult.Ok(Fail("모험가가 없습니다."));
            var b = body as JObject ?? new JObject();
            string a = JsValue.Truthy(b["a"]) ? JsValue.Str(b["a"]) : "";
            if (a == "poll") return Poll(u, b, aborted);
            if (a == "say") return ApiResult.Ok(Say(u, b));
            if (a == "notices")
            {
                var N = Store(); var o = new JObject { ["ok"] = true, ["list"] = NoticeView() };
                if (N["ver"] != null) o["nv"] = N["ver"].DeepClone();   // undefined면 빠짐
                return ApiResult.Ok(o);
            }
            if (a == "setNotices") return ApiResult.Ok(SetNotices(u, b));
            return ApiResult.Ok(Fail("모르는 대기실 요청입니다."));
        }

        // 계정을 지우거나 로그인이 모두 끊기면 대기실에서도 뺀다
        public void Forget(string uid) { _seen.Remove(uid); _lastSay.Remove(uid); }

        // 1분마다: 접속 수 정리 · 묵은 "같은 글" 기록 지우기
        public void Sweep()
        {
            Online();
            long now = Now;
            foreach (var kv in _lastSay.ToList()) if (now - kv.Value.At > SameMs) _lastSay.Remove(kv.Key);
        }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.NoApiLimit, "/api/lobby", "POST", r => Handle(r.Sess.U, r.Body, r.Ctx.RequestAborted));
        }
    }
}
