using System;
using System.Text.RegularExpressions;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // 로그인 세션 (server.js 211–238) — 읽기(sessionOf)만. 만들기 · 지우기 · 옮기기는 Task 13(계정).
    public sealed class Sessions
    {
        public const int SessionDays = 30, GuestDays = 14, SessionsPerUser = 10;
        public const bool GuestOpen = false;   // server.js GUEST_OPEN (2026-12-01 필멸자 닫음)

        public sealed class Sess
        {
            public string Key;
            public JObject S;
            public JObject U;
            public string Uid { get { return JsValue.Str(S["uid"]); } }
        }

        readonly EtherionServer _srv;
        public Sessions(EtherionServer srv) { _srv = srv; }

        // /^Bearer\s+(\S+)$/ (JS \s)
        const string JsWs = "\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff";
        static readonly Regex BearerRe = new Regex("^Bearer[" + JsWs + "]+([^" + JsWs + "]+)\\z", RegexOptions.CultureInvariant);

        // sessionOld(s, u, now): 관리자는 config adminHours(기본 720)시간, 필멸자 14일, 나머지 30일 안 쓰면 끝
        public bool SessionOld(JObject s, JObject u, long now)
        {
            double ms;
            if (JsValue.Truthy(u["admin"]))
            {
                double h = JsValue.Num(_srv.Cfg["adminHours"]);
                if (h == 0 || double.IsNaN(h)) h = 720;
                ms = Math.Max(1, h) * 3600e3;
            }
            else ms = (JsValue.Truthy(u["guest"]) ? GuestDays : SessionDays) * 86400e3;
            double seen = JsValue.Truthy(s["seen"]) ? JsValue.Num(s["seen"]) : JsValue.Truthy(s["at"]) ? JsValue.Num(s["at"]) : 0;
            return now - seen > ms;
        }

        // sessionOf(req): Authorization 머리의 토큰 → 세션. 끝났거나(오래됨 · 닫힌 필멸자) 없으면 null
        public Sess Of(string authorization)
        {
            var m = BearerRe.Match(authorization ?? "");
            if (!m.Success) return null;
            string key = Tokens.TokenKey(m.Groups[1].Value);
            var db = _srv.Db;
            JObject s = ((ISessions)db).Get(key);
            if (s == null) return null;
            JObject u = ((IUsers)db).Get(JsValue.Str(s["uid"]));
            if (u == null) return null;
            long now = _srv.Now;
            if (SessionOld(s, u, now) || (!GuestOpen && JsValue.Truthy(u["guest"])))
            {
                ((ISessions)db).Remove(key);
                db.MarkDirty();
                return null;
            }
            s["seen"] = now;
            double useen = JsValue.Truthy(u["seen"]) ? JsValue.Num(u["seen"]) : 0;
            if (now - useen > 86400e3) { u["seen"] = now; db.MarkDirty(); }
            return new Sess { Key = key, S = s, U = u };
        }
    }
}
