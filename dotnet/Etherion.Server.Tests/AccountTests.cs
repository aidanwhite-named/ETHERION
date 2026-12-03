using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Crypto;
using Etherion.Server.Features;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 13: 계정 — 가입 · 로그인 · 세션 · 메일 코드 · 계정 관리 · 결제 장부 (tools/auth/test.js · tools/admin/test.js와 겹치는 빠른 고리)
    public class AccountTests
    {
        static readonly JObject Agree = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true };
        const string AdminPw = "test-admin-password";

        sealed class Rig : IAsyncDisposable
        {
            public string Dir;
            public StringWriter Out = new StringWriter();
            public ManualClock Clock = new ManualClock(1800000000000L);
            public EtherionServer S;
            public HttpClient C;
            public string Cfg = "{\"adminPassword\":\"" + AdminPw + "\",\"codeGapSec\":0}";

            public async Task<Rig> Up(string cfg = null)
            {
                Dir = Dir ?? TestKit.TempDir();
                File.WriteAllText(Path.Combine(Dir, "config.json"), cfg ?? Cfg);
                S = await TestKit.Start(Dir, Clock, Out);
                C = TestKit.Client(S);
                return this;
            }

            public async Task Restart(string cfg = null)
            {
                C.Dispose();
                await S.ShutdownAsync();
                Out = new StringWriter();
                if (cfg != null) File.WriteAllText(Path.Combine(Dir, "config.json"), cfg);
                S = await TestKit.Start(Dir, Clock, Out);
                C = TestKit.Client(S);
            }

            public async Task<JObject> Post(string p, JObject b, string tok = null, string xff = null)
            {
                var h = xff == null ? null : new Dictionary<string, string> { ["X-Forwarded-For"] = xff };
                var r = await TestKit.Post(C, p, JsJson.Stringify(b ?? new JObject()), tok, h);
                var o = (JObject)r.body; o["status"] = r.status; return o;
            }

            public async Task<JObject> Get(string p, string tok = null)
            {
                var r = await TestKit.Get(C, p, tok);
                var o = (JObject)r.body; o["status"] = r.status; return o;
            }

            public string LastCode()
            {
                var m = Regex.Matches(Out.ToString(), "코드 (\\d{6})");
                return m.Count == 0 ? null : m[m.Count - 1].Groups[1].Value;
            }

            public Task<JObject> Reg(string id, string pw = "longpassword", string xff = null, JObject extra = null)
            {
                var b = new JObject { ["id"] = id, ["pw"] = pw, ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone() };
                if (extra != null) foreach (var p in extra.Properties()) b[p.Name] = p.Value;
                return Post("/api/register", b, null, xff);
            }

            public async ValueTask DisposeAsync() { C?.Dispose(); if (S != null) await S.DisposeAsync(); }
        }

        static string Wrong(string c) { return ((int.Parse(c) + 1) % 1000000).ToString("D6"); }

        [Fact]
        public async Task Register_Rules_AndSnapshot()
        {
            await using var r = await new Rig().Up();
            Assert.False((bool)(await r.Post("/api/register", new JObject { ["id"] = "가람", ["pw"] = "longpassword", ["groups"] = new JArray("B1") }))["ok"]);
            var shortPw = await r.Reg("가람", "short");
            Assert.Equal("암호는 8자 이상으로 정해 주세요.", (string)shortPw["msg"]);
            Assert.Equal("이름에는 글자 · 숫자 · 띄어쓰기와 _ - · . 만 쓸 수 있습니다.", (string)(await r.Reg("가@람"))["msg"]);   // NAME_RE가 먼저 — registerCheck의 @ 글은 닿지 않는다
            Assert.Equal("이름에는 글자 · 숫자 · 띄어쓰기와 _ - · . 만 쓸 수 있습니다.", (string)(await r.Reg("가<람"))["msg"]);
            foreach (var bad in new[] { "admin", "ADMIN", "필멸자·1234", "손님A" })
                Assert.Equal("이 이름은 쓸 수 없습니다.", (string)(await r.Reg(bad))["msg"]);
            Assert.Equal("이름은 2~16자로 정해 주세요.", (string)(await r.Reg("가"))["msg"]);
            Assert.Equal("이미 있는 이름입니다. 로그인해 주세요.", (string)(await r.Reg("constructor"))["msg"]);   // JS users[id]가 프로토타입을 찾음
            Assert.Equal("한 진영에서는 깃발을 하나만 고를 수 있습니다.", (string)(await r.Reg("둘깃발", extra: new JObject { ["groups"] = new JArray("B1", "B2") }))["msg"]);
            var r1 = await r.Reg("가람");
            Assert.True((bool)r1["ok"]);
            Assert.Equal(32, ((string)r1["token"]).Length);
            var me = (JObject)r1["me"];
            Assert.Null(me["pw"]); Assert.Null(me["email"]);
            Assert.Matches("^A[0-9A-F]{12}$", (string)me["account"]["uid"]);
            Assert.True((bool)me["account"]["hasPw"]);
            Assert.Equal(JTokenType.Null, me["account"]["email"].Type);
            Assert.True((bool)me["agree"]["age14"]);
            Assert.Equal(JTokenType.Null, r1["invite"].Type);
            Assert.Equal(new[] { "ok", "token", "invite", "me", "stock", "shop", "unread", "rev", "now", "status" }, r1.Properties().Select(p => p.Name));
            Assert.True(((JArray)r1["shop"]["known"]).Count > 600);
            Assert.Equal("이미 있는 이름입니다. 로그인해 주세요.", (string)(await r.Reg("가람"))["msg"]);
            Assert.Contains("등록 가람 B1", r.Out.ToString());
            // 하루 3명 (같은 바깥 주소)
            for (int i = 0; i < 3; i++) Assert.True((bool)(await r.Reg("손" + i + "x", xff: "9.9.9.9"))["ok"]);
            Assert.Equal(Accounts.RegLimitMsg, (string)(await r.Reg("넷째", xff: "9.9.9.9"))["msg"]);
            r.Clock.Advance(24 * 3600000L);
            Assert.True((bool)(await r.Reg("넷째", xff: "9.9.9.9"))["ok"]);
            // 배열이 아닌 groups: 등록은 되고 기록 줄에서 500 (Node와 같음)
            var str = await r.Post("/api/register", new JObject { ["id"] = "글깃발", ["pw"] = "longpassword", ["groups"] = "B1", ["agree"] = Agree.DeepClone() });
            Assert.Equal(500, (int)str["status"]);
            Assert.NotNull(((IUsers)r.S.Db).Get("글깃발"));
        }

        [Fact]
        public async Task Register_MatchesNodeStore()
        {
            string node = NodeJsFind();
            if (node == null) return;
            await using var r = await new Rig().Up();
            Assert.True((bool)(await r.Reg("비교", extra: new JObject { ["groups"] = new JArray("G2", "A1", "B3") }))["ok"]);
            var mine = (JObject)((IUsers)r.S.Db).Get("비교").DeepClone();
            // Node Store.register와 같은 모양 (때 · 암호 · 서버가 덧붙인 칸만 뺌)
            foreach (var k in new[] { "pw", "created", "uid", "agree", "seen" }) mine.Remove(k);
            foreach (var d in ((JObject)mine["decks"]).Properties()) ((JObject)d.Value).Remove("savedAt");
            string root = TestKit.Root.Replace("\\", "/");
            string js = "const R=require(" + JsJson.Quote(root + "/server/rules.js") + ").load();R.Store.data={users:{},session:null};R.Store.save=()=>{};"
                + "const e=R.Store.register('비교','xxxxxxxx',['G2','A1','B3']);if(e)throw new Error(e);const u=R.Store.data.users['비교'];"
                + "delete u.pw;delete u.created;for(const g in u.decks)delete u.decks[g].savedAt;process.stdout.write(JSON.stringify(u));";
            Assert.Equal(NodeJsRun(node, js), JsJson.Stringify(mine));
            // 관리자 계정 (Store.login(admin))
            var t = new CoreMetaRules(TestKit.Data, () => r.S.Db.Root, () => { }, r.Clock);
            Assert.Null(t.Login("admin", "etherion"));
            var adm = (JObject)((IUsers)r.S.Db).Get("admin").DeepClone();
            adm.Remove("created"); foreach (var d in ((JObject)adm["decks"]).Properties()) ((JObject)d.Value).Remove("savedAt");
            string js2 = "const R=require(" + JsJson.Quote(root + "/server/rules.js") + ").load();R.Store.data={users:{},session:null};R.Store.save=()=>{};"
                + "R.Store.login('admin','etherion');const u=R.Store.data.users.admin;delete u.created;for(const g in u.decks)delete u.decks[g].savedAt;process.stdout.write(JSON.stringify(u));";
            Assert.Equal(NodeJsRun(node, js2), JsJson.Stringify(adm));
            // 상점 설정의 known 차례 = JS CARD_LIST 차례
            r.S.Db.Root["shop"] = null;
            string js3 = "const R=require(" + JsJson.Quote(root + "/server/rules.js") + ").load();R.Store.data={users:{}};process.stdout.write(JSON.stringify(R.Store.shopCfg()));";
            Assert.Equal(NodeJsRun(node, js3), JsJson.Stringify(r.S.Meta.ShopCfg()));
        }

        [Fact]
        public async Task Login_NameAndPassword_Locks_AndLogsKnownNamesOnly()
        {
            await using var r = await new Rig().Up();
            await r.Reg("가람");
            Assert.True((bool)(await r.Post("/api/login", new JObject { ["id"] = " 가람 ", ["pw"] = "longpassword" }))["ok"]);
            Assert.Equal("암호가 맞지 않습니다.", (string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "nope-nope" }))["msg"]);
            Assert.Equal("등록되지 않은 이름입니다. '새 모험가'로 등록해 주세요.", (string)(await r.Post("/api/login", new JObject { ["id"] = "secret-typed-pw", ["pw"] = "x" }))["msg"]);
            var log = r.Out.ToString();
            Assert.Contains("로그인 실패 가람 local", log);
            Assert.Contains("로그인 실패 (없는 이름) local", log);
            Assert.DoesNotContain("secret-typed-pw", log);
            // 같은 주소에서 10번 틀리면 15분 쉼
            for (int i = 0; i < 8; i++) await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "bad" }, null, "7.7.7.7");
            var lockMsg = "암호를 여러 번 틀렸습니다. 15분 뒤에 다시 해 주세요.";
            await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "bad" }, null, "7.7.7.7");
            await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "bad" }, null, "7.7.7.7");
            Assert.Equal(lockMsg, (string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }, null, "7.7.7.7"))["msg"]);
            // 이름에는 여러 주소에서 20번 (이미 local 1 + 7.7.7.7 10 = 11)
            for (int i = 0; i < 9; i++) await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "bad" }, null, "6.6.6." + i);
            Assert.Equal(lockMsg, (string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }, null, "5.5.5.5"))["msg"]);
            r.Clock.Advance(15 * 60000L + 1);
            Assert.True((bool)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }, null, "7.7.7.7"))["ok"]);
            // 몸이 null이면 500 (Node: null.id)
            var nul = await TestKit.Post(r.C, "/api/login", "null");
            Assert.Equal(500, nul.status);
        }

        [Fact]
        public async Task Admin_LegacyPassword_Hash_Tailnet_Rename_Sweep()
        {
            await using var r = new Rig();
            // 약한 암호 → 막힘
            await r.Up("{\"adminPassword\":\"short\"}");
            var weak = await r.Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = "short" });
            Assert.Equal("관리자 로그인이 꺼져 있습니다. 서버의 관리자 암호를 먼저 바꿔 주세요.", (string)weak["msg"]);
            Assert.Contains("관리자 로그인 막음 관리자 암호가 10자보다 짧습니다", r.Out.ToString());
            await r.Restart("{\"adminPassword\":\"etherion\"}");
            Assert.Contains("꺼짐 — 관리자 암호가 공개된 기본값(etherion)입니다", r.Out.ToString());
            // 옛 방식 (admin + adminPassword)
            await r.Restart("{\"adminPassword\":\"" + AdminPw + "\"}");
            Assert.Contains("  관리자      admin / server/config.json의 adminPassword", r.Out.ToString());
            var a0 = await r.Post("/api/login", new JObject { ["id"] = "ADMIN", ["pw"] = AdminPw });
            Assert.True((bool)a0["ok"]);
            Assert.True((bool)a0["me"]["admin"]);
            Assert.Equal("admin", (string)a0["me"]["id"]);
            Assert.Null(a0["me"]["pw"]); Assert.Null(a0["me"]["account"]);
            Assert.Equal(9, ((JObject)a0["me"]["decks"]).Count);
            Assert.Empty((JArray)a0["others"]);
            ((JObject)((IUsers)r.S.Db).Get("admin")["decks"]["B1"])["name"] = "관리자 시험 덱";
            await r.Reg("가람");
            var a1 = await r.Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = AdminPw });
            Assert.Single((JArray)a1["others"]);
            Assert.Null(a1["others"][0]["account"]);
            Assert.Equal("관리자 암호가 맞지 않습니다.", (string)(await r.Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = "wrongwrongwrong" }))["msg"]);
            string oldTok = (string)a1["token"];
            // 이름 · 해시로 바꿈 → 옛 admin 계정이 옮겨지고 옛 로그인은 끊김
            string hash = Passwords.HashPw("new-admin-pw-1");
            await r.Restart("{\"adminId\":\"aidan\",\"adminHash\":\"" + hash + "\"}");
            Assert.Contains("  관리자      aidan / 암호 해시", r.Out.ToString());
            Assert.Contains("관리자 로그인 2개를 끊음", r.Out.ToString());
            Assert.Equal(401, (int)(await r.Get("/api/me", oldTok))["status"]);
            Assert.False((bool)(await r.Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = "new-admin-pw-1" }))["ok"]);
            Assert.False((bool)(await r.Post("/api/login", new JObject { ["id"] = "aidan", ["pw"] = AdminPw }))["ok"]);
            var a2 = await r.Post("/api/login", new JObject { ["id"] = "Aidan", ["pw"] = "new-admin-pw-1" });
            Assert.True((bool)a2["ok"]);
            Assert.Equal("aidan", (string)a2["me"]["id"]);
            Assert.Equal("관리자 시험 덱", (string)a2["me"]["decks"]["B1"]["name"]);
            Assert.Null(((IUsers)r.S.Db).Get("admin"));
            Assert.DoesNotContain("scrypt$", JsJson.Stringify(a2));
            foreach (var id in new[] { "aidan", "AIDAN", "admin" }) Assert.False((bool)(await r.Reg(id))["ok"]);
            // tailnet: 바깥 주소 거절
            string tok = (string)a2["token"];
            await r.Restart("{\"adminId\":\"aidan\",\"adminHash\":\"" + hash + "\",\"adminFrom\":\"tailnet\"}");
            Assert.Equal(200, (int)(await r.Get("/api/me", tok))["status"]);   // 같은 이름 · 해시 → 로그인 이어짐
            var far = await r.Post("/api/login", new JObject { ["id"] = "aidan", ["pw"] = "new-admin-pw-1" }, null, "8.8.8.8");
            Assert.Equal("관리자는 이 주소에서 로그인할 수 없습니다.", (string)far["msg"]);
            Assert.True((bool)(await r.Post("/api/login", new JObject { ["id"] = "aidan", ["pw"] = "new-admin-pw-1" }, null, "100.100.1.1"))["ok"]);
            // 메일 코드로는 관리자 토큰이 나오지 않음
            Assert.Null((await r.Post("/api/auth/code", new JObject { ["email"] = "x@example.com" }))["token"]);
        }

        [Fact]
        public async Task Guest_Closed_AndGuestSessionsEnd()
        {
            await using var r = await new Rig().Up();
            var g = await r.Post("/api/guest", null);
            Assert.Equal("{\"ok\":false,\"msg\":\"로그인 없이 하기는 닫았습니다. '새 모험가'로 등록해 주세요.\",\"status\":200}", JsJson.Stringify(g));
            // 남은 필멸자 로그인: 끝, 정리 때 계정도 지움
            ((IUsers)r.S.Db).Put("필멸자·AB12", new JObject { ["id"] = "필멸자·AB12", ["guest"] = true });
            ((ISessions)r.S.Db).Put(Tokens.TokenKey("guest-tok"), new JObject { ["uid"] = "필멸자·AB12", ["at"] = r.Clock.NowMs, ["seen"] = r.Clock.NowMs, ["clients"] = new JObject() });
            Assert.Equal(401, (int)(await r.Get("/api/me", "guest-tok"))["status"]);
            await r.S.Serial.Run(r.S.Sessions.Prune);
            Assert.Null(((IUsers)r.S.Db).Get("필멸자·AB12"));
            Assert.Contains("정리 끝난 로그인 0개 · 필멸자 1명", r.Out.ToString());
        }

        [Fact]
        public async Task Sessions_Cap10_RawMigration_Prune30Days()
        {
            await using var r = await new Rig().Up();
            await r.Reg("가람");
            var toks = new List<string>();
            for (int i = 0; i < 11; i++) { r.Clock.Advance(1000); toks.Add((string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }))["token"]); }
            Assert.Equal(10, ((ISessions)r.S.Db).All().Count(kv => (string)kv.Value["uid"] == "가람"));
            Assert.Equal(401, (int)(await r.Get("/api/me", toks[0]))["status"]);   // 가입 토큰 · 첫 로그인이 밀려남
            Assert.Equal(200, (int)(await r.Get("/api/me", toks[10]))["status"]);
            // 옛 원문 토큰 열쇠 → 다시 켜면 해시 열쇠로
            r.S.Db.Root["sessions"]["old-raw-token"] = new JObject { ["uid"] = "가람", ["at"] = r.Clock.NowMs, ["seen"] = r.Clock.NowMs, ["clients"] = new JObject() };
            r.S.Db.MarkDirty();
            await r.Restart();
            Assert.Null(r.S.Db.Root["sessions"]["old-raw-token"]);
            Assert.Equal(200, (int)(await r.Get("/api/me", "old-raw-token"))["status"]);
            // 30일 안 쓰면 끝
            r.Clock.Advance(30 * 86400000L + 1000);
            Assert.Equal(401, (int)(await r.Get("/api/me", toks[10]))["status"]);
            await r.S.Serial.Run(r.S.Sessions.Prune);
            Assert.Equal(0, ((ISessions)r.S.Db).Count);
            // 나가기
            var t = (string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }))["token"];
            Assert.Equal("{\"ok\":true,\"status\":200}", JsJson.Stringify(await r.Post("/api/logout", null, t)));
            Assert.Equal(401, (int)(await r.Get("/api/me", t))["status"]);
            Assert.Contains("나감 가람", r.Out.ToString());
        }

        [Fact]
        public async Task MailCode_Signup_Login_Account_Delete()
        {
            await using var r = await new Rig().Up();
            const string E1 = "Mira.Test@Example.com";
            Assert.False((bool)(await r.Post("/api/auth/code", new JObject { ["email"] = "not-an-email" }))["ok"]);
            var c1 = await r.Post("/api/auth/code", new JObject { ["email"] = E1 });
            Assert.Equal("{\"ok\":true,\"sent\":true,\"minutes\":10,\"status\":200}", JsJson.Stringify(c1));
            string code1 = r.LastCode();
            Assert.Matches("^\\d{6}$", code1);
            Assert.Contains("메일(시험) mi***@ex***.com 코드 " + code1 + " (login · 10분) — 진짜 메일은 config.json의 mail을 채우면 나갑니다", r.Out.ToString());
            Assert.DoesNotContain("example.com", r.Out.ToString());
            Assert.False((bool)(await r.Post("/api/auth/verify", new JObject { ["email"] = E1, ["code"] = Wrong(code1) }))["ok"]);
            var v1 = await r.Post("/api/auth/verify", new JObject { ["email"] = " mira.test@example.com ", ["code"] = code1 });
            Assert.Equal("signup", (string)v1["need"]);
            Assert.Equal(30, (int)v1["minutes"]);
            Assert.Equal("mi***@ex***.com", (string)v1["email"]);
            Assert.False((bool)(await r.Post("/api/auth/verify", new JObject { ["email"] = E1, ["code"] = code1 }))["ok"]);
            Assert.Equal("이메일 확인 시간이 지났습니다. 코드를 다시 받아 주세요.", (string)(await r.Post("/api/register", new JObject { ["id"] = "미라", ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone(), ["ticket"] = "bogus" }))["msg"]);
            var r2 = await r.Post("/api/register", new JObject { ["id"] = "미라", ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone(), ["ticket"] = v1["ticket"] });
            Assert.True((bool)r2["ok"]);
            Assert.Equal("mi***@ex***.com", (string)r2["me"]["account"]["email"]);
            Assert.False((bool)r2["me"]["account"]["hasPw"]);
            Assert.Equal("암호를 정하지 않은 모험가입니다. '메일 코드로 로그인'으로 들어와 주세요.", (string)(await r.Post("/api/login", new JObject { ["id"] = "미라", ["pw"] = "" }))["msg"]);
            // 코드로 로그인
            await r.Post("/api/auth/code", new JObject { ["email"] = E1 });
            var v2 = await r.Post("/api/auth/verify", new JObject { ["email"] = E1, ["code"] = r.LastCode() });
            Assert.Equal("미라", (string)v2["me"]["id"]);
            string tA = (string)r2["token"], tB = (string)v2["token"];
            // 확인 코드로 암호 정하기 → 다른 기기 끊김
            Assert.Equal("지금 암호를 넣거나, 메일로 확인 코드를 받아 넣어 주세요.", (string)(await r.Post("/api/account/password", new JObject { ["pw"] = "newpassword1" }, tB))["msg"]);
            Assert.True((bool)(await r.Post("/api/account/code", new JObject { ["purpose"] = "confirm" }, tB))["ok"]);
            var p1 = await r.Post("/api/account/password", new JObject { ["pw"] = "newpassword1", ["code"] = r.LastCode() }, tB);
            Assert.True((bool)p1["hasPw"]); Assert.True((bool)p1["me"]["account"]["hasPw"]);
            Assert.Equal(401, (int)(await r.Get("/api/me", tA))["status"]);
            Assert.True((bool)(await r.Post("/api/login", new JObject { ["id"] = E1, ["pw"] = "newpassword1" }))["ok"]);
            var m1 = await r.Post("/api/login", new JObject { ["id"] = E1, ["pw"] = "wrongwrong" });
            var m2 = await r.Post("/api/login", new JObject { ["id"] = "nobody@example.com", ["pw"] = "wrongwrong" });
            Assert.Equal((string)m1["msg"], (string)m2["msg"]);
            Assert.Contains("로그인 실패 (이메일) local", r.Out.ToString());
            // 이메일 연결 · 남의 주소
            await r.Reg("가람");
            string tG = (string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }))["token"];
            Assert.True((bool)(await r.Post("/api/account/code", new JObject { ["purpose"] = "link", ["email"] = "garam@example.org" }, tG))["ok"]);
            var l1 = await r.Post("/api/account/email", new JObject { ["email"] = "garam@example.org", ["code"] = r.LastCode() }, tG);
            Assert.Equal("ga***@ex***.org", (string)l1["email"]);
            int before = Regex.Matches(r.Out.ToString(), "코드 \\d{6}").Count;
            Assert.True((bool)(await r.Post("/api/account/code", new JObject { ["purpose"] = "link", ["email"] = E1 }, tG))["ok"]);
            Assert.Equal(before, Regex.Matches(r.Out.ToString(), "코드 \\d{6}").Count);
            Assert.Contains("이메일 연결 가람 이미 쓰는 주소 — 보내지 않음", r.Out.ToString());
            var acc = await r.Get("/api/account", tG);
            Assert.StartsWith("{\"ok\":true,\"account\":{\"uid\":", JsJson.Stringify(acc));
            Assert.Equal(new[] { "ok", "account", "orders", "mail", "status" }, acc.Properties().Select(p => p.Name));
            Assert.False((bool)acc["mail"]);
            // 5번 틀리면 코드 버림 · 1시간 5통
            const string E3 = "tries@example.com";
            await r.Post("/api/auth/code", new JObject { ["email"] = E3 }); string code3 = r.LastCode();
            for (int i = 0; i < 5; i++) await r.Post("/api/auth/verify", new JObject { ["email"] = E3, ["code"] = Wrong(code3) });
            Assert.False((bool)(await r.Post("/api/auth/verify", new JObject { ["email"] = E3, ["code"] = code3 }))["ok"]);
            JObject last = null; for (int i = 0; i < 5; i++) last = await r.Post("/api/auth/code", new JObject { ["email"] = E3 });
            Assert.Equal("이 주소로 코드를 너무 많이 보냈습니다. 나중에 다시 해 주세요.", (string)last["msg"]);
            // 모든 기기에서 나가기
            string tG2 = (string)(await r.Post("/api/login", new JObject { ["id"] = "가람", ["pw"] = "longpassword" }))["token"];
            await r.Post("/api/account/logoutAll", null, tG2);
            Assert.Equal(401, (int)(await r.Get("/api/me", tG))["status"]);
            Assert.Equal(200, (int)(await r.Get("/api/me", tG2))["status"]);
            Assert.Equal("{\"ok\":false,\"msg\":\"없는 주소입니다.\",\"status\":200}", JsJson.Stringify(await r.Post("/api/account/nope", null, tG2)));
            // 탈퇴: 맡긴 것이 있으면 거절 → 없으면 지움 · 이름 30일 잠금
            r.S.Db.Root["trade"] = new JObject { ["v"] = 1, ["seq"] = 2, ["live"] = new JObject(), ["listings"] = new JObject { ["L1"] = new JObject { ["state"] = "open", ["owner"] = "미라", ["give"] = new JObject { ["cards"] = new JObject(), ["shards"] = 5 }, ["offers"] = new JArray() } }, ["notices"] = new JObject { ["미라"] = new JArray(new JObject { ["read"] = false }) } };
            Assert.Equal(1, (int)(await r.Get("/api/me", tB))["unread"]);
            Assert.Equal("지금 암호가 맞지 않습니다.", (string)(await r.Post("/api/account/delete", new JObject { ["cur"] = "wrongwrong" }, tB))["msg"]);
            Assert.StartsWith("교역소에 맡겨 둔", (string)(await r.Post("/api/account/delete", new JObject { ["cur"] = "newpassword1" }, tB))["msg"]);   // trade.js db(): v 1이 아니면 새 장부
            r.S.Db.Root["trade"]["listings"]["L1"]["state"] = "closed";
            var del = await r.Post("/api/account/delete", new JObject { ["cur"] = "newpassword1" }, tB);
            Assert.Equal("{\"ok\":true,\"gone\":true,\"status\":200}", JsJson.Stringify(del));
            Assert.Equal(401, (int)(await r.Get("/api/me", tB))["status"]);
            Assert.Null(((IUsers)r.S.Db).Get("미라"));
            Assert.DoesNotContain("미라", JsJson.Stringify(r.S.Db.Emails));
            Assert.Null(r.S.Db.Root["trade"]["notices"]["미라"]);
            Assert.True((double)r.S.Db.NameHold["미라"] > r.Clock.NowMs);
            Assert.Empty(r.S.Db.Gone);
            Assert.Equal("이 이름은 지금 쓸 수 없습니다. 다른 이름을 골라 주세요.", (string)(await r.Reg("미라"))["msg"]);
            // db.json에 주소 · 토큰 · 암호 원문 없음
            await r.S.Serial.Run(r.S.Db.ForceWrite);
            var txt = File.ReadAllText(Path.Combine(r.Dir, "db.json"));
            Assert.DoesNotMatch("example\\.(com|org|net)", txt);
            Assert.DoesNotContain(tG2, txt);
            Assert.DoesNotContain("longpassword", txt);
            // 30일 뒤 정리: 이름 잠금 풀림
            r.Clock.Advance(31 * 86400000L);
            await r.S.Serial.Run(r.S.Sessions.Prune);
            Assert.Null(r.S.Db.NameHold["미라"]);
        }

        [Fact]
        public async Task Mail_SendFailure_DropsCode()
        {
            await using var r = await new Rig().Up("{\"adminPassword\":\"" + AdminPw + "\",\"codeGapSec\":0,\"mail\":{\"provider\":\"resend\",\"apiKey\":\"test-key\",\"from\":\"no@etherion.test\"}}");
            Assert.True((bool)(await r.Get("/api/hello"))["auth"]["mail"]);
            Assert.True((bool)(await r.Get("/api/hello"))["auth"]["emailRequired"]);
            var sent = new List<Mailer.Mail>();
            var gate = new TaskCompletionSource<bool>();
            r.S.Mailer.SendOverride = async (prov, m) => { sent.Add(m); if (!await gate.Task) throw new Exception("메일 서비스 응답 500"); };
            gate.SetResult(true);
            Assert.True((bool)(await r.Post("/api/auth/code", new JObject { ["email"] = "a@example.com" }))["ok"]);
            Assert.Single(sent);
            Assert.Equal("ETHERION 인증 코드", sent[0].Subject);
            Assert.Contains("이 코드는 10분 동안 한 번만 쓸 수 있습니다.", sent[0].Text);
            Assert.Contains("메일 a***@ex***.com login", r.Out.ToString());
            Assert.Single(r.S.Db.Codes);
            r.S.Mailer.SendOverride = (prov, m) => throw new Exception("메일 서비스 응답 500");
            var bad = await r.Post("/api/auth/code", new JObject { ["email"] = "b@example.com" });
            Assert.Equal("메일을 보내지 못했습니다. 잠시 뒤에 다시 해 주세요.", (string)bad["msg"]);
            Assert.Single(r.S.Db.Codes);
            Assert.Contains("메일 실패 b***@ex***.com 메일 서비스 응답 500", r.Out.ToString());
            // 이메일 필수: 표 없는 가입 거절
            Assert.Equal("이메일 확인이 필요합니다. 이메일로 코드를 받아 주세요.", (string)(await r.Reg("가람"))["msg"]);
            // MIME 모양 (smtp)
            var mime = r.S.Mailer.MimeOf(new Mailer.Mail { To = "x@y.z", Subject = "제목", Text = "본문", Html = "<p>본문</p>" });
            Assert.Contains("Subject: =?UTF-8?B?7KCc66qp?=", mime);
            Assert.Contains("Content-Transfer-Encoding: base64\r\n\r\n67O466y4\r\n", mime);
        }

        [Fact]
        public void Billing_SameAsNodeModuleTest()
        {
            var clock = new ManualClock(1800000000000L);
            var db = (JObject)JsJson.Parse("{\"users\":{\"가\":{\"id\":\"가\",\"uid\":\"A1\",\"gold\":0,\"email\":{\"k\":\"k\",\"enc\":\"v1.x\"},\"adult\":true},\"손\":{\"id\":\"손\",\"guest\":true}}}");
            var cfg = JsJson.Parse("{\"enabled\":true,\"catalog\":{\"shard100\":{\"title\":\"조각 100\",\"amount\":1100,\"give\":{\"gold\":100}}}}");
            var B = new Billing(new Billing.Env
            {
                Db = () => db, BillingCfg = () => cfg, MarkDirty = () => { }, Log = a => { }, Clock = clock,
                Grant = (u, g, w) => u["gold"] = (double)u["gold"] + (double)g["gold"],
                TakeBack = (u, g, w) => { if ((double)u["gold"] < (double)g["gold"]) return false; u["gold"] = (double)u["gold"] - (double)g["gold"]; return true; }
            });
            var ga = (JObject)db["users"]["가"];
            Assert.Single((JArray)B.Catalog()["items"]);
            Assert.False((bool)B.Create((JObject)db["users"]["손"], "shard100")["ok"]);
            Assert.False((bool)B.Create(ga, "none")["ok"]);
            ga["adult"] = false; Assert.False((bool)B.Create(ga, "shard100")["ok"]); ga["adult"] = true;
            var o = (JObject)B.Create(ga, "shard100")["order"];
            Assert.Equal(1100, (int)o["amount"]); Assert.Equal("created", (string)o["state"]);
            Assert.Matches("^O\\d{8}-[0-9A-F]{10}$", (string)o["oid"]);
            Assert.Empty(B.List("A1"));
            string oid = (string)o["oid"];
            Assert.False((bool)B.MarkPaid(oid, new JObject { ["pg"] = "t", ["tid"] = "T1", ["amount"] = 1 })["ok"]);
            Assert.True((bool)B.MarkPaid(oid, new JObject { ["pg"] = "t", ["tid"] = "T1", ["amount"] = 1100 })["ok"]);
            Assert.Equal(100, (double)ga["gold"]);
            Assert.True((bool)B.MarkPaid(oid, new JObject { ["pg"] = "t", ["tid"] = "T1", ["amount"] = 1100 })["again"]);
            Assert.Equal(100, (double)ga["gold"]);
            var o2 = (string)B.Create(ga, "shard100")["order"]["oid"];
            Assert.False((bool)B.MarkPaid(o2, new JObject { ["pg"] = "t", ["tid"] = "T1", ["amount"] = 1100 })["ok"]);
            var list = B.List("A1");
            Assert.Single(list); Assert.Equal("granted", (string)list[0]["state"]); Assert.Null(list[0]["uid"]);
            Assert.True((bool)B.Refund(oid, "시험")["ok"]); Assert.Equal(0, (double)ga["gold"]);
            Assert.False((bool)B.Refund(oid, null)["ok"]);
            Assert.True(B.Detach(ga));
            Assert.Equal("v1.x", (string)db["gone"]["A1"]["enc"]);
            Assert.Equal("canceled", (string)db["orders"][o2]["state"]);
            Assert.DoesNotContain("\"가\"", JsJson.Stringify(db["orders"]));
            // 정리: 안 낸 주문은 하루 뒤
            clock.Advance(24 * 3600000L + 1);
            B.Prune();
            Assert.Null(db["orders"][o2]);
            Assert.NotNull(db["orders"][oid]);
        }

        [Fact]
        public async Task Billing_OffByDefault()
        {
            await using var r = await new Rig().Up();
            Assert.Equal("{\"ok\":true,\"enabled\":false,\"items\":[],\"status\":200}", JsJson.Stringify(await r.Get("/api/billing/catalog")));
            var t = (string)(await r.Reg("가람"))["token"];
            Assert.Equal("지금은 결제를 받지 않습니다.", (string)(await r.Post("/api/billing/order", new JObject { ["sku"] = "x" }, t))["msg"]);
        }

        [Fact]
        public void Names_SameAsNodeRegex()
        {
            foreach (var ok in new[] { "가람", "Mira_2", "a-b·c.d e", "𝒜lpha", "é" }) Assert.True(Names.NameOk(ok), ok);
            foreach (var bad in new[] { "a<b", "a\"b", "a'b", "a&b", "", "a\tb", "a😀", "\ud800x" }) Assert.False(Names.NameOk(bad), bad);
        }

        static string NodeJsFind() { return NodeJs.Find(); }
        static string NodeJsRun(string node, string js) { return NodeJs.Run(node, js); }
    }
}
