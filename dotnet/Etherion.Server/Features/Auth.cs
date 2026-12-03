using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/auth.js 전부 — 이메일 인증 코드 · 비밀번호 두 가지 로그인, 이메일 연결, 탈퇴.
    //   db.emails { k: 이름 } · db.codes { 쓰임:열쇠: { h, exp, tries } } · db.tickets { sha256(표): { k, enc, exp } } · db.nameHold { 이름: 풀리는 때 }
    //   가입한 주소인지는 알려 주지 않는다. 주소 원문은 db · 백업 · 기록 어디에도 없다.
    //   메일을 보내는 함수(AuthCode · AccountCode)는 Task를 돌려준다 — console 메일이면 이미 끝난 Task(큐 안에서 그대로 이어 감).
    public sealed class Auth
    {
        public const int CodeMin = 10, CodeTries = 5, TicketMin = 30, NameHoldDays = 30, PwMin = 8;
        public const string BadCode = "코드가 맞지 않거나 시간이 지났습니다. 코드를 다시 받아 주세요.";

        readonly EtherionServer _s;
        readonly EmailCrypto _ec;
        public readonly Mailer Mailer;

        public Auth(EtherionServer s, Mailer mailer)
        {
            _s = s; Mailer = mailer;
            _ec = new EmailCrypto(s.Cfg.Secret, s.Cfg.EmailEncKey);
            var db = s.Db;
            foreach (var k in new[] { "emails", "codes", "tickets", "nameHold" }) db.Ensure(k);
        }

        JsonDb Db { get { return _s.Db; } }
        JObject Users { get { return Db.Ensure("users"); } }
        long Now { get { return _s.Now; } }
        void Dirty() { Db.MarkDirty(); }
        void Log(params object[] a) { _s.Log.Log(a); }

        public static JObject Legal() { return new JObject { ["terms"] = EtherionServer.LegalTerms, ["privacy"] = EtherionServer.LegalPrivacy }; }
        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static bool Own(JObject o, string k) { return JsValue.Own(o, k); }
        static JToken P(JToken b, string k) { return Accounts.Prop(b, k); }

        public string Sha(string s) { return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s))); }
        public string Hmac(string s) { return _ec.Hmac(s); }

        // ---------- 이메일 ----------
        public static string NormEmail(JToken s) { return EmailCrypto.NormEmail(s == null || s.Type == JTokenType.Null || s.Type == JTokenType.Undefined ? "" : JsValue.Str(s)); }
        public string EmailKey(string e) { return _ec.EmailKey(e); }
        public string EncEmail(string e) { return _ec.EncEmail(e); }
        public string DecEmail(JToken enc) { return _ec.DecEmail(enc == null || enc.Type == JTokenType.Undefined ? "undefined" : JsValue.Str(enc)); }
        public string MaskOf(JObject u)
        {
            if (u == null || !JsValue.Truthy(u["email"])) return null;
            var e = DecEmail(u["email"]["enc"]);
            return e != null && e.Length > 0 ? Mailer.Mask(e) : null;
        }
        public JObject UserOfEmail(string k)
        {
            var emails = Db.Emails;
            if (!Own(emails, k)) return null;
            string id = JsValue.Str(emails[k]);
            return Own(Users, id) ? Users[id] as JObject : null;
        }

        // ---------- 코드 ----------
        // sendCode(purpose, to, scope, k, ip): 한도를 보고 코드를 만들어 보낸다. 답은 Task (보낸 뒤 · 실패하면 코드를 지움 — 큐 안에서)
        Task<JObject> SendCode(string purpose, string to, string scope, string k, string ip)
        {
            var L = _s.Limits;
            if (L.Limited("codeIp", ip)) return Task.FromResult(Fail("코드 요청이 너무 잦습니다. 잠시 뒤에 다시 해 주세요."));
            if (L.Limited("codeGap", purpose + ":" + k)) return Task.FromResult(Fail("방금 코드를 보냈습니다. 1분 뒤에 다시 받을 수 있습니다."));
            if (L.Limited("codeHour", k) || L.Limited("codeDay", k)) return Task.FromResult(Fail("이 주소로 코드를 너무 많이 보냈습니다. 나중에 다시 해 주세요."));
            L.Hit("codeIp", ip); L.Hit("codeGap", purpose + ":" + k); L.Hit("codeHour", k); L.Hit("codeDay", k);
            var ok = new JObject { ["ok"] = true, ["sent"] = true, ["minutes"] = CodeMin };
            if (to == null) return Task.FromResult(ok);
            string code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            Db.Codes[scope] = new JObject { ["h"] = Hmac("code:" + scope + ":" + code), ["exp"] = Now + CodeMin * 60000L, ["tries"] = 0 };
            Dirty();
            Task t;
            try { t = Mailer.SendCode(to, code, purpose, CodeMin); }
            catch (Exception e) { t = Task.FromException(e); }
            JObject Failed(Exception e)
            {
                Db.Codes.Remove(scope);
                Log("메일 실패", Mailer.Mask(to), e.GetBaseException().Message);
                return Fail("메일을 보내지 못했습니다. 잠시 뒤에 다시 해 주세요.");
            }
            if (t.IsCompleted) return Task.FromResult(t.IsFaulted ? Failed(t.Exception) : ok);
            return After(t, ok, Failed);
        }

        async Task<JObject> After(Task t, JObject ok, Func<Exception, JObject> failed)
        {
            try { await t; return ok; }
            catch (Exception e) { return await _s.Serial.Run(() => failed(e)); }
        }

        // checkCode(scope, code, ip) → 오류 글 또는 null
        public string CheckCode(string scope, JToken code, string ip)
        {
            var L = _s.Limits;
            if (L.Limited("codeFail", ip)) return "코드를 여러 번 틀렸습니다. 15분 뒤에 다시 해 주세요.";
            var codes = Db.Codes;
            var rec = Own(codes, scope) ? codes[scope] : null;
            string Bad() { L.Hit("codeFail", ip); return BadCode; }
            if (rec == null || rec.Type == JTokenType.Null) return Bad();
            if (Now > JsValue.Num(rec["exp"]) || JsValue.Num(rec["tries"]) >= CodeTries) { codes.Remove(scope); Dirty(); return Bad(); }
            string typed = code == null || code.Type == JTokenType.Null || code.Type == JTokenType.Undefined ? "" : JsValue.Str(code);
            typed = Regex.Replace(typed, "[^0-9]", "");
            if (typed.Length > 6) typed = typed.Substring(0, 6);
            byte[] a = Encoding.UTF8.GetBytes(Hmac("code:" + scope + ":" + typed)), b = Encoding.UTF8.GetBytes(JsValue.Str(rec["h"]));
            if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
            {
                rec["tries"] = JsValue.NumToken(JsValue.Num(rec["tries"]) + 1); Dirty(); return Bad();
            }
            codes.Remove(scope); Dirty();   // 한 번 쓰면 끝
            return null;
        }

        // ---------- 들어가기 (로그인 전) ----------
        // POST /api/auth/code {email} — 가입했든 아니든 같은 답
        public Task<JObject> AuthCode(JToken b, string ip)
        {
            var e = NormEmail(P(b, "email")); if (e == null) return Task.FromResult(Fail("이메일 주소를 다시 확인해 주세요."));
            var k = EmailKey(e);
            return SendCode("login", e, "login:" + k, k, ip);
        }

        // POST /api/auth/verify {email, code} — 가입한 주소면 { ok, user }, 아니면 가입 표
        public JObject AuthVerify(JToken b, string ip, out JObject user)
        {
            user = null;
            var e = NormEmail(P(b, "email")); if (e == null) return Fail("이메일 주소를 다시 확인해 주세요.");
            var k = EmailKey(e);
            var err = CheckCode("login:" + k, P(b, "code"), ip); if (err != null) return Fail(err);
            var u = UserOfEmail(k);
            if (u != null) { Log("로그인", JsValue.Str(u["id"]), "(메일 코드)"); user = u; return new JObject { ["ok"] = true }; }
            string ticket = Tokens.NewToken();
            Db.Tickets[Sha(ticket)] = new JObject { ["k"] = k, ["enc"] = EncEmail(e), ["exp"] = Now + TicketMin * 60000L };
            Dirty();
            return new JObject { ["ok"] = true, ["need"] = "signup", ["ticket"] = ticket, ["email"] = Mailer.Mask(e), ["minutes"] = TicketMin };
        }

        public sealed class Ticket { public string H, K; public JToken Enc; }

        Ticket TicketOf(JToken t)
        {
            bool truthy = JsValue.Truthy(t);
            string h = Sha(truthy ? JsValue.Str(t) : "");
            var tickets = Db.Tickets;
            var rec = truthy && Own(tickets, h) ? tickets[h] : null;
            if (!JsValue.Truthy(rec) || Now > JsValue.Num(rec["exp"])) return null;
            return new Ticket { H = h, K = rec["k"] == null ? "undefined" : JsValue.Str(rec["k"]), Enc = rec["enc"] };
        }

        public sealed class RegCheck { public string Msg; public Ticket Ticket; public string Pw; }

        // 등록 전에: 이름 · 암호 · 동의 · 이메일 표
        public RegCheck RegisterCheck(JToken b, string id)
        {
            if (id.Contains('@')) return new RegCheck { Msg = "이름에 @는 쓸 수 없습니다." };
            var hold = Db.NameHold;
            if (Own(hold, id) && JsValue.Num(hold[id]) > Now) return new RegCheck { Msg = "이 이름은 지금 쓸 수 없습니다. 다른 이름을 골라 주세요." };
            var agree = P(b, "agree"); var a = JsValue.Truthy(agree) ? agree : new JObject();
            if (!JsValue.Truthy(P(a, "terms")) || !JsValue.Truthy(P(a, "privacy")) || !JsValue.Truthy(P(a, "age14"))) return new RegCheck { Msg = "이용약관 · 개인정보 수집 · 이용에 동의하고 만 14세 이상임을 확인해 주세요." };
            var bt = P(b, "ticket");
            var tk = JsValue.Truthy(bt) ? TicketOf(bt) : null;
            if (JsValue.Truthy(bt) && tk == null) return new RegCheck { Msg = "이메일 확인 시간이 지났습니다. 코드를 다시 받아 주세요." };
            if (tk != null && UserOfEmail(tk.K) != null) return new RegCheck { Msg = "이미 모험가가 있는 이메일입니다. 로그인해 주세요." };
            if (tk == null && _s.EmailRequired) return new RegCheck { Msg = "이메일 확인이 필요합니다. 이메일로 코드를 받아 주세요." };
            var bp = P(b, "pw");
            string pw = JsValue.Truthy(bp) ? JsValue.Str(bp) : "";
            if (pw.Length > 0 ? pw.Length < PwMin : tk == null) return new RegCheck { Msg = "암호는 " + PwMin + "자 이상으로 정해 주세요." };
            if (pw.Length > 200) return new RegCheck { Msg = "암호가 너무 깁니다." };
            return new RegCheck { Ticket = tk, Pw = pw };
        }

        // 등록한 뒤에: 계정 번호 · 동의 · 이메일 · 암호
        public void RegisterDone(JObject u, RegCheck chk)
        {
            u["uid"] = NewUid();
            u["agree"] = new JObject { ["terms"] = EtherionServer.LegalTerms, ["privacy"] = EtherionServer.LegalPrivacy, ["age14"] = true, ["at"] = Now };
            u["pw"] = chk.Pw.Length > 0 ? (JToken)Passwords.HashPw(chk.Pw) : JValue.CreateNull();
            if (chk.Ticket != null)
            {
                u["email"] = new JObject { ["k"] = chk.Ticket.K, ["enc"] = chk.Ticket.Enc == null ? JValue.CreateUndefined() : chk.Ticket.Enc.DeepClone(), ["at"] = Now };
                if (chk.Ticket.Enc == null) ((JObject)u["email"]).Remove("enc");
                Db.Emails[chk.Ticket.K] = u["id"].DeepClone();
                Db.Tickets.Remove(chk.Ticket.H);
            }
            Dirty();
        }

        public string NewUid()
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in ((IUsers)Db).All()) { var x = kv.Value["uid"]; if (x != null && x.Type == JTokenType.String) used.Add((string)x); }
            var gone = Db.Root["gone"] as JObject;
            string id;
            do id = "A" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).Substring(0, 12);
            while (used.Contains(id) || (gone != null && JsValue.Truthy(gone[id])));
            return id;
        }

        // 이름 또는 이메일 + 암호: 이메일이면 그 계정의 이름(없으면 null)
        public string IdOfLogin(string typed)
        {
            if (!typed.Contains('@')) return typed;
            var e = EmailCrypto.NormEmail(typed); var u = e != null ? UserOfEmail(EmailKey(e)) : null;
            return u != null ? JsValue.Str(u["id"]) : null;
        }

        // ---------- 계정 관리 (로그인 뒤) ----------
        static bool Plain(JObject u) { return !JsValue.Truthy(u["guest"]) && !JsValue.Truthy(u["admin"]); }
        static bool Given(JToken t) { return t != null && t.Type != JTokenType.Null && t.Type != JTokenType.Undefined && !(t.Type == JTokenType.String && (string)t == ""); }

        // 본인 확인: 지금 암호 또는 내 메일로 받은 코드
        string Reauth(JObject u, JToken b, string ip)
        {
            var cur = P(b, "cur");
            if (Given(cur))
            {
                if (_s.Limits.Limited("loginFail", ip)) return "암호를 여러 번 틀렸습니다. 15분 뒤에 다시 해 주세요.";
                if (JsValue.Truthy(u["pw"]) && Passwords.CheckPw(JsValue.Str(cur), JsValue.Str(u["pw"]))) return null;
                _s.Limits.Hit("loginFail", ip); return "지금 암호가 맞지 않습니다.";
            }
            var code = P(b, "code");
            if (Given(code)) return CheckCode("confirm:" + JsValue.Str(u["id"]), code, ip);
            return JsValue.Truthy(u["email"]) ? "지금 암호를 넣거나, 메일로 확인 코드를 받아 넣어 주세요." : "지금 암호를 넣어 주세요.";
        }

        // POST /api/account/code {purpose: "link", email} 또는 {purpose: "confirm"}
        public Task<JObject> AccountCode(JObject u, JToken b, string ip)
        {
            if (!Plain(u)) return Task.FromResult(Fail("이 계정에서는 쓸 수 없습니다."));
            string uid = JsValue.Str(u["id"]);
            var purpose = P(b, "purpose");
            if (purpose != null && purpose.Type == JTokenType.String && (string)purpose == "confirm")
            {
                string e0 = JsValue.Truthy(u["email"]) ? DecEmail(u["email"]["enc"]) : null;
                if (string.IsNullOrEmpty(e0)) return Task.FromResult(Fail("연결된 이메일이 없습니다."));
                return SendCode("confirm", e0, "confirm:" + uid, JsValue.Str(u["email"]["k"]), ip);
            }
            var e = NormEmail(P(b, "email")); if (e == null) return Task.FromResult(Fail("이메일 주소를 다시 확인해 주세요."));
            var k = EmailKey(e); var taken = UserOfEmail(k);
            bool other = taken != null && !ReferenceEquals(taken, u);
            if (other) Log("이메일 연결", uid, "이미 쓰는 주소 — 보내지 않음");
            return SendCode("link", other ? null : e, "link:" + uid + ":" + k, k, ip);   // 남이 쓰는 주소여도 같은 답(보내지는 않는다)
        }

        // POST /api/account/email {email, code}
        public JObject AccountEmail(JObject u, JToken b, string ip, Action dropOthers)
        {
            if (!Plain(u)) return Fail("이 계정에서는 쓸 수 없습니다.");
            var e = NormEmail(P(b, "email")); if (e == null) return Fail("이메일 주소를 다시 확인해 주세요.");
            var k = EmailKey(e);
            string uid = JsValue.Str(u["id"]);
            var err = CheckCode("link:" + uid + ":" + k, P(b, "code"), ip); if (err != null) return Fail(err);
            var taken = UserOfEmail(k); if (taken != null && !ReferenceEquals(taken, u)) return Fail(BadCode);
            if (JsValue.Truthy(u["email"])) Db.Emails.Remove(JsValue.Str(u["email"]["k"]));
            u["email"] = new JObject { ["k"] = k, ["enc"] = EncEmail(e), ["at"] = Now };
            Db.Emails[k] = uid;
            dropOthers(); Dirty();
            Log("이메일 연결", uid, Mailer.Mask(e));
            return new JObject { ["ok"] = true, ["email"] = Mailer.Mask(e) };
        }

        // POST /api/account/password {pw, cur? | code?}
        public JObject AccountPassword(JObject u, JToken b, string ip, Action dropOthers)
        {
            if (!Plain(u)) return Fail("이 계정에서는 쓸 수 없습니다.");
            var bp = P(b, "pw");
            string pw = JsValue.Truthy(bp) ? JsValue.Str(bp) : "";
            if (pw.Length == 0 && !JsValue.Truthy(u["email"])) return Fail("이메일이 없는 계정은 암호를 없앨 수 없습니다.");
            if (pw.Length > 0 && (pw.Length < PwMin || pw.Length > 200)) return Fail("암호는 " + PwMin + "자 이상으로 정해 주세요.");
            var err = Reauth(u, b, ip); if (err != null) return Fail(err);
            u["pw"] = pw.Length > 0 ? (JToken)Passwords.HashPw(pw) : JValue.CreateNull();
            dropOthers(); Dirty();
            Log("암호 바꿈", JsValue.Str(u["id"]), pw.Length > 0 ? "" : "(없앰)");
            return new JObject { ["ok"] = true, ["hasPw"] = JsValue.Truthy(u["pw"]) };
        }

        // POST /api/account/delete {cur? | code?} — 맡긴 것이 있으면 거절, 아니면 바로 지운다
        public JObject AccountDelete(JObject u, JToken b, string ip, Func<string, JObject> held, Action<JObject> wipe)
        {
            if (!Plain(u)) return Fail("이 계정에서는 쓸 수 없습니다.");
            var err = Reauth(u, b, ip); if (err != null) return Fail(err);
            string uid = JsValue.Str(u["id"]);
            var h = held(uid);
            if (h != null && (JsValue.Num(h["shards"]) > 0 || (h["cards"] is JObject hc && hc.Count > 0)))
                return Fail("교역소에 맡겨 둔 카드 · 조각이 있습니다. 올린 거래를 내리고 참여를 거둔 뒤에 다시 해 주세요.");
            if (JsValue.Truthy(u["email"])) Db.Emails.Remove(JsValue.Str(u["email"]["k"]));
            var codes = Db.Codes;
            foreach (var s in codes.Properties().Select(p => p.Name).ToList())
                if (s.StartsWith("confirm:" + uid, StringComparison.Ordinal) || s.StartsWith("link:" + uid + ":", StringComparison.Ordinal)) codes.Remove(s);
            Db.NameHold[uid] = Now + NameHoldDays * 86400000L;
            wipe(u);
            Dirty();
            Log("탈퇴", JsValue.Truthy(u["uid"]) ? JsValue.Str(u["uid"]) : uid);
            return new JObject { ["ok"] = true, ["gone"] = true };
        }

        // 화면에 주는 내 계정 정보 (주소는 가려서)
        public JObject PublicOf(JObject u)
        {
            return new JObject
            {
                ["uid"] = JsValue.Truthy(u["uid"]) ? u["uid"].DeepClone() : JValue.CreateNull(), ["email"] = JsValue.S(MaskOf(u)), ["hasPw"] = JsValue.Truthy(u["pw"]),
                ["agree"] = JsValue.Truthy(u["agree"]) ? u["agree"].DeepClone() : JValue.CreateNull(), ["legal"] = Legal()
            };
        }

        // 예전 계정(계정 번호가 없던 때) 채우기 · 이메일 찾기 표 고치기 — 켤 때 한 번
        public void Migrate()
        {
            int n = 0;
            var emails = Db.Emails;
            foreach (var kv in ((IUsers)Db).All())
            {
                var u = kv.Value;
                if (!JsValue.Truthy(u["guest"]) && !JsValue.Truthy(u["uid"])) { u["uid"] = NewUid(); n++; }
                if (JsValue.Truthy(u["email"]) && JsValue.Truthy(u["email"]["k"]))
                {
                    string k = JsValue.Str(u["email"]["k"]);
                    if (!(emails[k] != null && emails[k].Type == JTokenType.String && (string)emails[k] == JsValue.Str(u["id"]))) { emails[k] = u["id"].DeepClone(); n++; }
                }
            }
            foreach (var p in JsJson.KeyOrder(emails).ToList())
                if (!Own(Users, JsValue.Str(p.Value))) { emails.Remove(p.Name); n++; }
            if (n > 0) Dirty();
        }

        public void Prune()
        {
            long now = Now; int n = 0;
            foreach (var box in new[] { Db.Codes, Db.Tickets })
                foreach (var p in JsJson.KeyOrder(box).ToList())
                    if (now > JsValue.Num(p.Value is JObject o ? o["exp"] : null)) { box.Remove(p.Name); n++; }
            var hold = Db.NameHold;
            foreach (var p in JsJson.KeyOrder(hold).ToList()) if (now > JsValue.Num(p.Value)) { hold.Remove(p.Name); n++; }
            if (n > 0) Dirty();
        }
    }
}
