using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Api;
using Etherion.Server.Core;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/server.js 200–356 · 522–572: 가입 · 로그인(관리자 포함) · 필멸자(닫힘) · 나가기 · 내 데이터 · 계정 관리 · 스냅샷.
    //   세션 만들기 · 끊기 · 정리는 Sessions, 메일 코드 · 이메일은 Auth, 주문 장부는 Billing.
    public sealed class Accounts
    {
        public const string RegLimitMsg = "이 곳에서 오늘 새 모험가를 너무 많이 만들었습니다. 내일 다시 해 주세요.";

        readonly EtherionServer _s;
        public readonly string AdminName;
        public readonly bool AdminNameOk;

        // 탈퇴 · 나가기 때 방 · 판 · 대기실에서 그 사람을 지움 (rooms.js · match.js · lobby.js forget — 그 기능이 붙인다)
        public Action<string> RoomsForget = _ => { }, MatchesForget = _ => { }, LobbyForget = _ => { };

        public Accounts(EtherionServer s)
        {
            _s = s;
            AdminName = s.Cfg.AdminName;
            AdminNameOk = AdminName.Length >= 2 && AdminName.Length <= 16 && Names.NameOk(AdminName) && !Names.GuestRe.IsMatch(AdminName);
        }

        JsonDb Db { get { return _s.Db; } }
        JObject Users { get { return Db.Ensure("users"); } }
        IMetaRules Meta { get { return _s.Meta; } }
        Auth A { get { return _s.Auth; } }
        long Now { get { return _s.Now; } }
        void Log(params object[] a) { _s.Log.Log(a); }
        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static bool Own(JObject o, string k) { return JsValue.Own(o, k); }
        static string Lower(string s) { return EmailCrypto.JsLower(s); }
        public static bool SameName(string a, string b) { return Lower(a) == Lower(b); }

        // b.k — JS 속성 읽기: 몸이 null이면 TypeError(→ 500, Node와 같음), 객체가 아니면 undefined(null)
        public static JToken Prop(JToken b, string k)
        {
            if (b == null || b.Type == JTokenType.Null || b.Type == JTokenType.Undefined) throw new InvalidOperationException("TypeError: Cannot read properties of " + (b == null || b.Type == JTokenType.Undefined ? "undefined" : "null") + " (reading '" + k + "')");
            var o = b as JObject;
            if (o == null) return null;
            var p = o.Property(k, StringComparison.Ordinal);
            return p == null ? null : p.Value;
        }

        // String(x || "")
        static string StrOr(JToken t) { return JsValue.Truthy(t) ? JsValue.Str(t) : ""; }
        static string Slice(string s, int n) { return s.Length > n ? s.Substring(0, n) : s; }

        // ---------- 스냅샷 ----------
        // strip(u, mine): 암호 · 이메일은 빼고, 내 것이면(필멸자 · 관리자 아님) 가린 주소와 암호가 있는지(account)
        public JObject Strip(JObject u, bool mine)
        {
            var o = (JObject)JsJson.Parse(JsJson.Stringify(u));
            o.Remove("pw"); o.Remove("email");
            if (mine && !JsValue.Truthy(u["guest"]) && !JsValue.Truthy(u["admin"])) o["account"] = A.PublicOf(u);
            return o;
        }

        public int UnreadOf(string uid)
        {
            var notices = (Db.Root["trade"] as JObject)?["notices"] as JObject;
            var box = notices != null && Own(notices, uid) ? notices[uid] as JArray : null;
            return box == null ? 0 : box.Count(n => !JsValue.Truthy(n is JObject no ? no["read"] : null));
        }

        public JObject Snapshot(JObject u)
        {
            var stock = Db.Root["stock"];
            var out_ = new JObject
            {
                ["me"] = Strip(u, true), ["stock"] = JsValue.Truthy(stock) ? stock : new JObject(), ["shop"] = Meta.ShopCfg(),
                ["unread"] = UnreadOf(JsValue.Str(u["id"])), ["rev"] = JsValue.Truthy(Db.Root["rev"]) ? Db.Root["rev"] : new JValue(0), ["now"] = Now
            };
            if (JsValue.Truthy(u["admin"]))
            {
                var others = new JArray();
                foreach (var kv in ((IUsers)Db).All()) if (JsValue.Str(kv.Value["id"]) != JsValue.Str(u["id"])) others.Add(Strip(kv.Value, false));
                out_["others"] = others;
            }
            return out_;
        }

        static JObject Merge(JObject a, JObject b) { foreach (var p in b.Properties()) a[p.Name] = p.Value; return a; }

        // ---------- 가입 ----------
        public JObject Register(JToken b, string ip)
        {
            string id = JsValue.Trim(StrOr(Prop(b, "id")));
            if (Names.GuestRe.IsMatch(id) || SameName(id, AdminName)) return Fail("이 이름은 쓸 수 없습니다.");
            if (!Names.NameOk(id)) return Fail("이름에는 글자 · 숫자 · 띄어쓰기와 _ - · . 만 쓸 수 있습니다.");
            var chk = A.RegisterCheck(b, id);
            if (chk.Msg != null) return Fail(chk.Msg);
            if (_s.Limits.Limited("register", ip)) return Fail(RegLimitMsg);
            var groups = Prop(b, "groups");
            string err = Meta.Register(id, chk.Pw.Length > 0 ? chk.Pw : Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)), groups);
            Db.Root["session"] = null;
            if (err != null) return Fail(err);
            var u = (JObject)Users[id];
            A.RegisterDone(u, chk);
            _s.Limits.Hit("register", ip);
            var invite = Prop(b, "invite");
            var inv = JsValue.Truthy(invite) ? Meta.InviteParse(Slice(JsValue.Str(invite), 200)) : null;
            var ir = inv != null ? Meta.InviteApply(u, inv) : null;
            Log("등록", id, JoinGroups(groups), ir != null ? (JsValue.Truthy(ir["ok"]) ? "· 초대 " + JsValue.Str(ir["from"]) + " " + JsValue.Str(ir["group"]) : "· 초대 실패: " + JsValue.Str(ir["msg"])) : "");
            return Merge(new JObject { ["ok"] = true, ["token"] = _s.Sessions.NewSession(id), ["invite"] = (JToken)ir ?? JValue.CreateNull() }, Snapshot(u));
        }

        // (b.groups || []).join(" · ") — 배열이 아닌 참 값이면 Node는 여기서 TypeError(→ 500, 모험가는 이미 만들어짐). C#도 던진다
        static string JoinGroups(JToken g)
        {
            if (!JsValue.Truthy(g)) return "";
            if (!(g is JArray a)) throw new InvalidOperationException("TypeError: (b.groups || []).join is not a function");
            return string.Join(" · ", a.Select(x => x == null || x.Type == JTokenType.Null || x.Type == JTokenType.Undefined ? "" : JsValue.Str(x)));
        }

        // ---------- 관리자 ----------
        // 공개 코드에 적힌 옛 기본값(etherion) · 짧은 암호면 관리자 로그인을 막는다
        public string AdminPwProblem()
        {
            if (!AdminNameOk) return "관리자 이름(adminId)이 올바르지 않습니다";
            {
                var o = Own(Users, AdminName) ? Users[AdminName] as JObject : null;
                if (o != null && !JsValue.Truthy(o["admin"])) return "「" + AdminName + "」은 이미 있는 모험가 이름입니다 — 다른 관리자 이름을 정하세요";
            }
            if (JsValue.Truthy(_s.Cfg["adminHash"]))
                return Regex.IsMatch(JsValue.Str(_s.Cfg["adminHash"]), "^scrypt\\$[0-9a-f]{32}\\$[0-9a-f]{64}\\z") ? null : "관리자 암호 해시(adminHash)가 깨졌습니다 — node server/admin.js set 으로 다시 정하세요";
            string pw = _s.Cfg.AdminPassword;
            if (pw.Length == 0) return "관리자 암호가 정해지지 않았습니다";
            if (pw == "etherion" || pw == CoreMetaRules.AdminPw) return "관리자 암호가 공개된 기본값(etherion)입니다";
            if (pw.Length < 10) return "관리자 암호가 10자보다 짧습니다";
            return null;
        }

        // 관리자 계정(db.users[ADMIN_NAME], admin: true) — 없으면 만든다. 이름을 바꿨으면 옛 admin 계정을 옮긴다
        public JObject AdminUser()
        {
            var u = Own(Users, AdminName) ? Users[AdminName] as JObject : null;
            if (u != null) return JsValue.Truthy(u["admin"]) ? u : null;
            string AID = CoreMetaRules.AdminId;
            var old = Own(Users, AID) ? Users[AID] as JObject : null;
            if (AdminName != AID && old != null && JsValue.Truthy(old["admin"])) { _s.Sessions.DropSessions(AID, null); u = old; }
            else { Meta.Login(AID, CoreMetaRules.AdminPw); Db.Root["session"] = null; u = Own(Users, AID) ? Users[AID] as JObject : null; }
            Users.Remove(AID);
            if (u == null) throw new InvalidOperationException("TypeError: Cannot set properties of undefined (setting 'id')");
            u["id"] = AdminName; u.Remove("pw"); Users[AdminName] = u;
            u = (JObject)Users[AdminName];   // 떼어 낸 JProperty가 아직 부모라 위 넣기는 복사본을 넣는다 — db에 든 그 객체를 돌려준다(seen 등이 응답에 보이게)
            Db.MarkDirty();
            return u;
        }

        // 켤 때: 지금 관리자 이름이 아닌 관리자 계정 · 암호가 바뀐 관리자의 로그인을 끊는다
        public void AdminSweep()
        {
            string secret = JsValue.Truthy(_s.Cfg["adminHash"]) ? JsValue.Str(_s.Cfg["adminHash"]) : JsValue.Truthy(_s.Cfg["adminPassword"]) ? JsValue.Str(_s.Cfg["adminPassword"]) : "";
            string tag = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(AdminName + "|" + secret))).Substring(0, 16);
            var cur = Db.Root["adminTag"];
            bool changed = !(cur != null && cur.Type == JTokenType.String && (string)cur == tag);
            int n = 0;
            var sess = (ISessions)Db;
            foreach (var kv in sess.All())
            {
                string uid = JsValue.Str(kv.Value["uid"]);
                var u = Own(Users, uid) ? Users[uid] as JObject : null;
                if (u != null && JsValue.Truthy(u["admin"]) && (changed || JsValue.Str(u["id"]) != AdminName)) { sess.Remove(kv.Key); n++; }
            }
            if (changed) { Db.AdminTag = tag; Db.MarkDirty(); }
            if (n > 0) { Log("관리자", "이름 · 암호가 바뀌어 관리자 로그인 " + n + "개를 끊음"); Db.MarkDirty(); }
        }

        // 머리 글의 관리자 줄 (server.js 777)
        public string HeaderLine()
        {
            var bad = AdminPwProblem();
            return "  관리자      " + (bad != null ? "꺼짐 — " + bad + " (node server/admin.js set <이름>)"
                : AdminName + (JsValue.Truthy(_s.Cfg["adminHash"]) ? " / 암호 해시(config.json adminHash — node server/admin.js set 으로 바꿈)" : " / server/config.json의 adminPassword"))
                + (_s.Cfg.AdminFrom == "tailnet" ? " · 이 컴퓨터와 Tailscale 안에서만" : "");
        }

        // ---------- 로그인 ----------
        public JObject Login(JToken b, string ip)
        {
            string typed = Slice(JsValue.Trim(StrOr(Prop(b, "id"))), 254), pw = StrOr(Prop(b, "pw"));
            bool byMail = typed.Contains('@');
            string lim = byMail ? A.EmailKey(Lower(typed)) : Lower(typed);
            var L = _s.Limits;
            if (L.Limited("loginFail", ip) || L.Limited("loginFailId", lim)) return Fail("암호를 여러 번 틀렸습니다. 15분 뒤에 다시 해 주세요.");
            // 기록에는 있는 모험가 이름만 — 이름 칸에 잘못 친 암호 · 이메일이 기록에 남지 않게
            bool known = !byMail && (Own(Users, typed) || SameName(typed, AdminName));
            JObject Bad(string msg)
            {
                L.Hit("loginFail", ip); L.Hit("loginFailId", lim);
                Log("로그인 실패", byMail ? "(이메일)" : known ? Slice(typed, 40) : "(없는 이름)", ip);
                return Fail(msg);
            }
            string id = byMail ? A.IdOfLogin(typed) : Slice(typed, 40);
            if (byMail)
            {
                var mu = id != null && Own(Users, id) ? Users[id] as JObject : null;
                if (mu == null || JsValue.Truthy(mu["guest"]) || JsValue.Truthy(mu["admin"]) || !JsValue.Truthy(mu["pw"]) || !Passwords.CheckPw(pw, JsValue.Str(mu["pw"])))
                    return Bad("이메일 또는 암호가 맞지 않습니다. 암호를 정하지 않았다면 '메일 코드로 로그인'을 눌러 주세요.");
                Log("로그인", id, "(이메일 + 암호)");
                return Merge(new JObject { ["ok"] = true, ["token"] = _s.Sessions.NewSession(id) }, Snapshot(mu));
            }
            if (SameName(id, AdminName) || SameName(id, CoreMetaRules.AdminId))
            {
                if (!SameName(id, AdminName)) return Bad("관리자 암호가 맞지 않습니다.");   // 관리자 이름을 바꿨으면 옛 이름(admin)으로는 못 들어온다
                if (!Limits.AdminPlaceOk(_s.Cfg.AdminFrom, ip)) { Log("관리자 로그인 거절", "바깥 주소", ip); return Fail("관리자는 이 주소에서 로그인할 수 없습니다."); }
                var bad = AdminPwProblem();
                if (bad != null) { Log("관리자 로그인 막음", bad + " — node server/admin.js set <이름> 으로 관리자 암호를 정하고 서버를 다시 켜세요."); return Bad("관리자 로그인이 꺼져 있습니다. 서버의 관리자 암호를 먼저 바꿔 주세요."); }
                bool good = JsValue.Truthy(_s.Cfg["adminHash"]) ? Passwords.CheckPw(pw, JsValue.Str(_s.Cfg["adminHash"])) : Tokens.SameText(pw, JsValue.Str(_s.Cfg["adminPassword"]));
                if (!good) return Bad("관리자 암호가 맞지 않습니다.");
                var au = AdminUser();
                if (au == null) return Bad("관리자 암호가 맞지 않습니다.");
                Log("로그인", JsValue.Str(au["id"]), "(관리자)");
                return Merge(new JObject { ["ok"] = true, ["token"] = _s.Sessions.NewSession(JsValue.Str(au["id"])) }, Snapshot(au));
            }
            var u = Own(Users, id) ? Users[id] as JObject : null;
            if (u == null || JsValue.Truthy(u["guest"])) return Bad("등록되지 않은 이름입니다. '새 모험가'로 등록해 주세요.");
            if (!JsValue.Truthy(u["pw"])) return Bad(JsValue.Truthy(u["email"]) ? "암호를 정하지 않은 모험가입니다. '메일 코드로 로그인'으로 들어와 주세요." : "암호가 맞지 않습니다.");
            if (!Passwords.CheckPw(pw, JsValue.Str(u["pw"]))) return Bad("암호가 맞지 않습니다.");
            Log("로그인", id);
            return Merge(new JObject { ["ok"] = true, ["token"] = _s.Sessions.NewSession(id) }, Snapshot(u));
        }

        // 필멸자: 2026-12-01 닫힘(GUEST_OPEN = false). 열린 길(server.js 324–336)은 GUEST_OPEN이 상수라 죽은 코드 — 옮기지 않음
        public JObject Guest(string ip)
        {
            return Fail("로그인 없이 하기는 닫았습니다. '새 모험가'로 등록해 주세요.");
        }

        // 메일 코드 확인: 가입한 주소면 로그인, 아니면 가입 표
        public JObject AuthVerify(JToken b, string ip)
        {
            JObject user;
            var r = A.AuthVerify(b, ip, out user);
            if (!JsValue.Truthy(r["ok"]) || user == null) return r;
            if (JsValue.Truthy(user["admin"]) || JsValue.Truthy(user["guest"])) return Fail("이 계정은 메일 코드로 들어올 수 없습니다.");
            return Merge(new JObject { ["ok"] = true, ["token"] = _s.Sessions.NewSession(JsValue.Str(user["id"])) }, Snapshot(user));
        }

        // 탈퇴: 계정 · 로그인 · 소식 · 못 끝낸 판을 지운다
        public void WipeUser(JObject u)
        {
            string id = JsValue.Str(u["id"]);
            _s.Billing.Detach(u);
            _s.Sessions.DropSessions(id, null);
            RoomsForget(id); MatchesForget(id); LobbyForget(id);
            var notices = (Db.Root["trade"] as JObject)?["notices"] as JObject;
            if (notices != null) notices.Remove(id);
            var matches = Db.Root["matches"] as JObject;
            if (matches != null)
                foreach (var p in JsJson.KeyOrder(matches).ToList())
                    if (p.Value is JObject m && m["uid"] != null && m["uid"].Type == JTokenType.String && (string)m["uid"] == id) matches.Remove(p.Name);
            Users.Remove(id);
        }

        // /api/account · /api/account/* (server.js 556–570)
        public ApiResult Account(Sessions.Sess sess, string route, JToken body, string ip)
        {
            var u = sess.U;
            string uid = JsValue.Str(u["id"]);
            Action others = () => _s.Sessions.DropSessions(uid, sess.Key);
            if (route == "/api/account") return ApiResult.Ok(new JObject { ["ok"] = true, ["account"] = A.PublicOf(u), ["orders"] = _s.Billing.List(u["uid"]), ["mail"] = _s.Mailer.Real });
            JObject r;
            if (route == "/api/account/code")
            {
                var t = A.AccountCode(u, body, ip);
                if (!t.IsCompleted) return ApiResult.Wait(async () => { var rr = await t; return await _s.Serial.Run(() => ApiResult.Ok(WithSnap(rr, u))); });
                r = t.Result;
            }
            else if (route == "/api/account/email") r = A.AccountEmail(u, body, ip, others);
            else if (route == "/api/account/password") r = A.AccountPassword(u, body, ip, others);
            else if (route == "/api/account/logoutAll") { others(); Log("모든 기기에서 나감", uid); r = new JObject { ["ok"] = true }; }
            else if (route == "/api/account/delete") { r = A.AccountDelete(u, body, ip, x => Meta.Held(x), WipeUser); if (JsValue.Truthy(r["ok"])) return ApiResult.Ok(r); }
            else return ApiResult.Ok(Fail("없는 주소입니다."));
            return ApiResult.Ok(WithSnap(r, u));
        }

        JObject WithSnap(JObject r, JObject u) { return JsValue.Truthy(r["ok"]) ? Merge(r, Snapshot(u)) : r; }

        // ---------- 경로 붙이기 (server.js 712–744의 차례) ----------
        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.Open, "/api/auth/code", "POST", r =>
            {
                var t = A.AuthCode(r.Body, r.Ip);
                return t.IsCompleted ? ApiResult.Ok(t.Result) : ApiResult.Wait(async () => ApiResult.Ok(await t));
            });
            api.AddExact(Phase.Open, "/api/auth/verify", "POST", r => ApiResult.Ok(AuthVerify(r.Body, r.Ip)));
            api.AddExact(Phase.Open, "/api/billing/catalog", null, r => ApiResult.Ok(_s.Billing.Catalog()));
            api.AddExact(Phase.Open, "/api/register", "POST", r => ApiResult.Ok(Register(r.Body, r.Ip)));
            api.AddExact(Phase.Open, "/api/login", "POST", r => ApiResult.Ok(Login(r.Body, r.Ip)));
            api.AddExact(Phase.Open, "/api/guest", "POST", r => ApiResult.Ok(Guest(r.Ip)));
        }

        // 로그인 뒤 경로 (room · admin/bots 다음 자리 — HttpApi가 붙인 차례로 찾는다)
        public void MountSession(HttpApi api)
        {
            api.AddExact(Phase.Session, "/api/logout", "POST", r =>
            {
                string id = JsValue.Str(r.Sess.U["id"]);
                RoomsForget(id);
                ((ISessions)Db).Remove(r.Sess.Key); Db.MarkDirty();
                Log("나감", id);
                return ApiResult.Ok(new JObject { ["ok"] = true });
            });
            api.AddExact(Phase.Session, "/api/me", null, r => ApiResult.Ok(Merge(new JObject { ["ok"] = true }, Snapshot(r.Sess.U))));
            api.Add(Phase.Session, (route, m) => route == "/api/account" || (route.StartsWith("/api/account/", StringComparison.Ordinal) && m == "POST"),
                r => Account(r.Sess, r.Route, r.Body, r.Ip));
            api.AddExact(Phase.Session, "/api/billing/order", "POST", r => ApiResult.Ok(_s.Billing.Create(r.Sess.U, Prop(r.Body, "sku"))));
        }
    }

    // 이름 규칙 (server.js NAME_RE · GUEST_RE)
    public static class Names
    {
        public static readonly Regex GuestRe = new Regex("^(손님|필멸자)", RegexOptions.CultureInvariant);

        // /^[\p{L}\p{N}\p{M} _\-·.]+$/u — 코드 포인트(유니코드 글자)마다 본다
        public static bool NameOk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (var r in s.EnumerateRunes())
            {
                if (r.Value == ' ' || r.Value == '_' || r.Value == '-' || r.Value == '·' || r.Value == '.') continue;
                var c = System.Text.Rune.GetUnicodeCategory(r);
                switch (c)
                {
                    case UnicodeCategory.UppercaseLetter: case UnicodeCategory.LowercaseLetter: case UnicodeCategory.TitlecaseLetter:
                    case UnicodeCategory.ModifierLetter: case UnicodeCategory.OtherLetter:
                    case UnicodeCategory.DecimalDigitNumber: case UnicodeCategory.LetterNumber: case UnicodeCategory.OtherNumber:
                    case UnicodeCategory.NonSpacingMark: case UnicodeCategory.SpacingCombiningMark: case UnicodeCategory.EnclosingMark:
                        continue;
                }
                return false;
            }
            // 짝 잃은 대리 글자(EnumerateRunes가 U+FFFD로 바꿈)는 JS /u에서 어느 묶음에도 들지 않는다
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i])) { if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; } return false; }
                if (char.IsLowSurrogate(s[i])) return false;
            }
            return true;
        }
    }
}
