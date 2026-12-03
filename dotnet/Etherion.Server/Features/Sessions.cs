using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using System.Text.RegularExpressions;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // 로그인 세션 (server.js 211–261): 읽기(sessionOf) · 만들기(newSession) · 끊기(dropSessions) · 옛 원문 토큰 열쇠 옮기기 · 정리(pruneSessions)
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
    
        // newSession(uid): 이 사람의 로그인이 10개를 넘지 않게 오래 안 쓴 것부터 지우고, 새 토큰(원문은 돌려주기만 — db에는 해시)
        public string NewSession(string uid)
        {
            var db = _srv.Db; var sess = (ISessions)db;
            var mine = sess.All().Where(kv => JsValue.Str(kv.Value["uid"]) == uid).ToList();
            JsSort.Stable(mine, (a, b) => { double d = JsValue.Num(a.Value["seen"]) - JsValue.Num(b.Value["seen"]); return double.IsNaN(d) ? 0 : Math.Sign(d); });
            for (int i = 0; i < Math.Max(0, mine.Count - SessionsPerUser + 1); i++) sess.Remove(mine[i].Key);
            string token = Tokens.NewToken();
            long now = _srv.Now;
            sess.Put(Tokens.TokenKey(token), new JObject { ["uid"] = uid, ["at"] = now, ["seen"] = now, ["clients"] = new JObject() });
            var u = ((IUsers)db).Get(uid);
            if (u != null) u["seen"] = now;   // 마지막으로 들어온 때
            db.MarkDirty();
            return token;
        }

        // dropSessions(uid, keep): 이 모험가의 로그인을 모두 끊는다(keep = 남길 하나)
        public void DropSessions(string uid, string keep)
        {
            var sess = (ISessions)_srv.Db;
            foreach (var kv in sess.All()) if (JsValue.Str(kv.Value["uid"]) == uid && kv.Key != keep) sess.Remove(kv.Key);
            _srv.Db.MarkDirty();
        }

        // v3.27 예전 db의 로그인(토큰 원문이 열쇠)을 해시 열쇠로 옮긴다 — 켤 때 한 번
        public void MigrateRawKeys()
        {
            var box = _srv.Db.Ensure("sessions");
            int n = 0;
            foreach (var p in JsJson.KeyOrder(box).ToList())
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(p.Name, "^[0-9a-f]{64}\\z")) continue;
                var v = p.Value;
                box[Tokens.TokenKey(p.Name)] = v.DeepClone();
                box.Remove(p.Name);
                n++;
            }
            if (n > 0) _srv.Db.MarkDirty();
        }

        // pruneSessions(): 오래 안 쓴 로그인 · 로그인이 없는 필멸자를 지운다 (켤 때와 6시간마다), 이어서 Auth · Billing 정리
        public void Prune()
        {
            var db = _srv.Db; var sess = (ISessions)db; var users = (IUsers)db;
            long now = _srv.Now; int n = 0, g = 0;
            foreach (var kv in sess.All())
            {
                var u = users.Get(JsValue.Str(kv.Value["uid"]));
                if (u == null || SessionOld(kv.Value, u, now)) { sess.Remove(kv.Key); n++; }
            }
            var live = new HashSet<string>(sess.All().Select(kv => JsValue.Str(kv.Value["uid"])), StringComparer.Ordinal);
            foreach (var kv in users.All()) if (JsValue.Truthy(kv.Value["guest"]) && !live.Contains(kv.Key)) { users.Remove(kv.Key); g++; }
            if (n > 0 || g > 0) { _srv.Log.Log("정리", "끝난 로그인 " + n + "개 · 필멸자 " + g + "명"); db.MarkDirty(); }
            _srv.Auth.Prune(); _srv.Billing.Prune();
        }
    }
}
