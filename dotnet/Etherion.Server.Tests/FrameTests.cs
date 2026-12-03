using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Api;
using Etherion.Server.Core;
using Etherion.Server.Crypto;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 4: 단일 큐 · 속도 제한 · 주소 · HTTP 틀
    public class SerialAndLimitsTests
    {
        [Fact]
        public async Task Serial_ConcurrentBuys_OneWins()
        {
            var serial = new Serial();
            int stock = 1, sold = 0;
            var tasks = Enumerable.Range(0, 32).Select(_ => Task.Run(() => serial.Run(() =>
            {
                if (stock <= 0) return false;
                Thread.Sleep(1);           // 읽기와 쓰기 사이에 틈 — 큐가 아니면 여럿이 1장을 본다
                stock--; sold++;
                return true;
            }))).ToArray();
            var r = await Task.WhenAll(tasks);
            Assert.Equal(1, r.Count(x => x));
            Assert.Equal(0, stock);
            Assert.Equal(1, sold);
        }

        [Fact]
        public async Task Serial_ConcurrentBuys_OverHttp_OneWins()
        {
            // HTTP 요청이 모두 같은 큐를 지나간다 — 시험 경로(같은 마지막 1장)를 붙여 32번 한꺼번에
            var dir = TestKit.TempDir();
            await using var s = TestKit.Make(dir);
            int stock = 1;
            s.Api.AddExact(Phase.Open, "/api/test/buy", "POST", r =>
            {
                if (stock <= 0) return ApiResult.Ok(new JObject { ["ok"] = false });
                Thread.Sleep(2);
                stock--;
                return ApiResult.Ok(new JObject { ["ok"] = true });
            });
            await s.StartAsync();
            using var c = TestKit.Client(s);
            var rs = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => TestKit.Post(c, "/api/test/buy", "{}")));
            Assert.Equal(1, rs.Count(x => (bool)x.body["ok"]));
            Assert.Equal(0, stock);
        }

        [Fact]
        public async Task Serial_LaterRunsOutsideQueue()
        {
            // 롱폴처럼 기다리는 요청이 큐를 붙잡지 않는다
            var dir = TestKit.TempDir();
            await using var s = TestKit.Make(dir);
            var release = new TaskCompletionSource<bool>();
            s.Api.AddExact(Phase.Open, "/api/test/wait", "POST", r => ApiResult.Wait(async () => { await release.Task; return ApiResult.Ok(new JObject { ["ok"] = true, ["w"] = 1 }); }));
            await s.StartAsync();
            using var c = TestKit.Client(s);
            var waiting = TestKit.Post(c, "/api/test/wait", "{}");
            var hello = await TestKit.Get(c, "/api/hello");   // 기다리는 동안에도 다른 요청은 돈다
            Assert.Equal(200, hello.status);
            Assert.False(waiting.IsCompleted);
            release.SetResult(true);
            Assert.Equal(1L, (long)(await waiting).body["w"]);
        }

        [Fact]
        public void Limits_Table_SameAsNode()
        {
            var t = Limits.NodeTable();
            string mine = JsJson.Stringify(new JObject(t.Select(kv =>
            {
                var o = new JObject { ["n"] = kv.Value.N, ["ms"] = kv.Value.Ms };
                if (kv.Value.Local.HasValue) o["local"] = kv.Value.Local.Value;
                return new JProperty(kv.Key, o);
            })));
            // 박아 둔 값(노드 없이도 봄)
            Assert.Equal("{\"loginFail\":{\"n\":10,\"ms\":900000},\"loginFailId\":{\"n\":20,\"ms\":900000},\"register\":{\"n\":3,\"ms\":86400000,\"local\":30},\"guest\":{\"n\":10,\"ms\":3600000,\"local\":60},\"api\":{\"n\":300,\"ms\":60000},"
                + "\"codeGap\":{\"n\":1,\"ms\":60000},\"codeHour\":{\"n\":5,\"ms\":3600000},\"codeDay\":{\"n\":10,\"ms\":86400000},\"codeIp\":{\"n\":10,\"ms\":3600000,\"local\":300},\"codeFail\":{\"n\":30,\"ms\":900000,\"local\":300},"
                + "\"roomCreate\":{\"n\":6,\"ms\":60000},\"roomChat\":{\"n\":8,\"ms\":10000},\"roomPw\":{\"n\":8,\"ms\":60000},\"roomJoin\":{\"n\":20,\"ms\":60000},\"matchAct\":{\"n\":600,\"ms\":60000},"
                + "\"lobbyChat\":{\"n\":5,\"ms\":10000},\"lobbyChatMin\":{\"n\":20,\"ms\":60000},\"lobbyNotice\":{\"n\":30,\"ms\":60000},\"relayOpen\":{\"n\":20,\"ms\":60000},\"relayJoin\":{\"n\":30,\"ms\":60000},\"relayMsg\":{\"n\":900,\"ms\":60000}}", mine);
            // Node 소스에서 바로 읽은 표와 같음 (server.js LIMITS 글 + 모듈들의 *_LIMITS를 server.js와 같은 차례로 합침) — node가 없으면 건너뜀
            string node = NodeJs.Find();
            if (node == null) return;
            string root = TestKit.Root.Replace("\\", "/");
            string script = "const fs=require('fs');const R=" + JsJson.Quote(root) + ";"
                + "const src=fs.readFileSync(R+'/server/server.js','utf8');const m=/const LIMITS = (\\{[\\s\\S]*?\\n\\});/.exec(src);"
                + "const L=eval('('+m[1]+')');"
                + "Object.assign(L, require(R+'/server/auth.js').AUTH_LIMITS, require(R+'/server/rooms.js').ROOM_LIMITS, require(R+'/server/match.js').MATCH_LIMITS, require(R+'/server/lobby.js').LOBBY_LIMITS, require(R+'/server/relay.js').RELAY_LIMITS);"
                + "process.stdout.write(JSON.stringify(L));";
            Assert.Equal(mine, NodeJs.Run(node, script));
        }

        [Fact]
        public void Limits_SlidingWindow_LocalAllowance()
        {
            var clock = new ManualClock(1000000);
            var L = new Limits(clock);
            // register: 3번 / 24시간, "local"은 30번
            for (int i = 0; i < 3; i++) { Assert.False(L.Limited("register", "1.2.3.4")); L.Hit("register", "1.2.3.4"); clock.Advance(1000); }
            Assert.True(L.Limited("register", "1.2.3.4"));
            Assert.False(L.Limited("register", "5.6.7.8"));          // 주소마다 따로
            for (int i = 0; i < 29; i++) L.Hit("register", "local");
            Assert.False(L.Limited("register", "local"));
            L.Hit("register", "local");
            Assert.True(L.Limited("register", "local"));
            // 창이 미끄러진다: 첫 친 때가 24시간을 넘으면 하나가 풀린다
            clock.Set(1000000 + 24 * 3600000L);
            Assert.False(L.Limited("register", "1.2.3.4"));
            // local이 없는 종류는 "local"에도 n
            for (int i = 0; i < 10; i++) L.Hit("loginFail", "local");
            Assert.True(L.Limited("loginFail", "local"));
            // 정리: 창 밖 기록만 있는 열쇠는 지워진다
            int before = L.KeyCount;
            clock.Advance(48 * 3600000L);
            L.Sweep();
            Assert.Equal(0, L.KeyCount);
            Assert.True(before > 0);
            // codeGapSec(시험용)
            var g = new Limits(clock, 0);
            Assert.Equal(0, g["codeGap"].Ms);
            Assert.Equal(5000, new Limits(clock, 5)["codeGap"].Ms);
            Assert.Equal(60000, new Limits(clock)["codeGap"].Ms);
            Assert.Throws<KeyNotFoundException>(() => L.Limited("nope", "x"));
        }

        [Fact]
        public void IpOf_LoopbackUsesLastForwarded()
        {
            Assert.Equal("local", Limits.IpOf("127.0.0.1", null));
            Assert.Equal("local", Limits.IpOf("::1", ""));
            Assert.Equal("local", Limits.IpOf("::ffff:127.0.0.1", " , "));
            Assert.Equal("9.9.9.9", Limits.IpOf("127.0.0.1", "1.1.1.1, 9.9.9.9"));          // 맨 끝 = 프록시가 본 주소
            Assert.Equal("9.9.9.9", Limits.IpOf("127.0.0.1", "1.1.1.1,9.9.9.9 ,"));
            Assert.Equal("2.2.2.2", Limits.IpOf("127.0.0.1", "::ffff:2.2.2.2"));
            Assert.Equal("5.5.5.5", Limits.IpOf("::ffff:5.5.5.5", "1.1.1.1"));             // 바깥에서 바로 온 요청은 머리를 믿지 않는다
            Assert.Equal("?", Limits.IpOf("", "1.1.1.1"));
            Assert.Equal("fd00::1", Limits.IpOf("fd00::1", null));
        }

        [Fact]
        public void InsideIp_Tailnet()
        {
            foreach (var ip in new[] { "local", "::1", "127.0.0.1", "127.9.9.9", "100.64.0.1", "100.127.255.255", "100.100.1.1", "fd7a:115c:a1e0::1", "FD7A:115C:A1E0:ab::1" })
                Assert.True(Limits.InsideIp(ip), ip);
            foreach (var ip in new[] { "100.63.0.1", "100.128.0.1", "10.0.0.1", "?", "1.127.0.0", "fd7a:115c:a1e1::1", "100.064.0.1x" })
                Assert.Equal(ip == "100.064.0.1x", Limits.InsideIp(ip));   // "100.064." — Node도 +"064" = 64로 안쪽
            Assert.True(Limits.AdminPlaceOk("any", "8.8.8.8"));
            Assert.True(Limits.AdminPlaceOk(null, "8.8.8.8"));
            Assert.False(Limits.AdminPlaceOk("tailnet", "8.8.8.8"));
            Assert.True(Limits.AdminPlaceOk("tailnet", "100.101.1.2"));
        }

        [Fact]
        public void Log_LineShape()
        {
            var clock = new ManualClock(new DateTimeOffset(2026, 12, 3, 9, 5, 7, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 3, 9, 5, 7))).ToUnixTimeMilliseconds());
            var w = new StringWriter();
            var log = new ServerLog(clock, w, w);
            log.Log("상점", "시험", "구매 카드", "");
            log.Log("메일(시험)", "te***@ex***.com", "코드 123456", 1.5, 10);
            Assert.Equal("[09:05:07] 상점 시험 구매 카드 \n[09:05:07] 메일(시험) te***@ex***.com 코드 123456 1.5 10\n", w.ToString().Replace("\r\n", "\n"));
        }
    }

    public class HttpFrameTests
    {
        static void AddUser(EtherionServer s, string id, string token, bool admin = false, long? seen = null)
        {
            var now = s.Now;
            ((IUsers)s.Db).Put(id, new JObject { ["id"] = id, ["admin"] = admin, ["seen"] = now });
            ((ISessions)s.Db).Put(Tokens.TokenKey(token), new JObject { ["uid"] = id, ["at"] = now, ["seen"] = seen ?? now, ["clients"] = new JObject() });
        }

        [Fact]
        public async Task Http_SecurityHeaders()
        {
            await using var s = await TestKit.Start(TestKit.TempDir());
            using var c = TestKit.Client(s);
            foreach (var path in new[] { "/api/hello", "/api/nope", "/index.html" })
            {
                var res = await c.GetAsync(path);
                Assert.Equal("*", res.Headers.GetValues("Access-Control-Allow-Origin").Single());
                Assert.Equal("Authorization, Content-Type", res.Headers.GetValues("Access-Control-Allow-Headers").Single());
                Assert.Equal("GET, POST, OPTIONS", res.Headers.GetValues("Access-Control-Allow-Methods").Single());
                Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
                Assert.Equal("SAMEORIGIN", res.Headers.GetValues("X-Frame-Options").Single());
                Assert.Equal("frame-ancestors 'self'; object-src 'none'; base-uri 'self'", res.Headers.GetValues("Content-Security-Policy").Single());
                Assert.Equal("strict-origin-when-cross-origin", res.Headers.GetValues("Referrer-Policy").Single());
                Assert.False(res.Headers.Contains("Server"));
            }
        }

        [Fact]
        public async Task Http_Options_204()
        {
            await using var s = await TestKit.Start(TestKit.TempDir());
            using var c = TestKit.Client(s);
            foreach (var path in new[] { "/api/ops", "/api/hello", "/x" })
            {
                var res = await c.SendAsync(new HttpRequestMessage(HttpMethod.Options, path));
                Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
                Assert.Equal("*", res.Headers.GetValues("Access-Control-Allow-Origin").Single());
                Assert.Equal("", await res.Content.ReadAsStringAsync());
            }
        }

        [Fact]
        public async Task Http_BodyTooBig_400()
        {
            await using var s = await TestKit.Start(TestKit.TempDir());
            using var c = TestKit.Client(s);
            var big = "{\"x\":\"" + new string('a', 1000000) + "\"}";
            var (st, body, _) = await TestKit.Post(c, "/api/login", big);
            Assert.Equal(400, st);
            Assert.Equal("{\"ok\":false,\"msg\":\"요청을 읽지 못했습니다.\"}", JsJson.Stringify(body));
            // 딱 1e6바이트는 읽는다 (그다음 경로가 없으니 401)
            var exact = "{\"x\":\"" + new string('a', 1000000 - 8) + "\"}";
            Assert.Equal(1000000, Encoding.UTF8.GetByteCount(exact));
            Assert.Equal(401, (await TestKit.Post(c, "/api/xyz", exact)).status);
        }

        [Fact]
        public async Task Http_BadJson_400Msg()
        {
            await using var s = await TestKit.Start(TestKit.TempDir());
            using var c = TestKit.Client(s);
            foreach (var bad in new[] { "{", "{'a':1}", "[1,]", "\ufeff{}", "nul" })
            {
                var (st, body, _) = await TestKit.Post(c, "/api/hello", bad);
                Assert.Equal(400, st);
                Assert.Equal("{\"ok\":false,\"msg\":\"요청을 읽지 못했습니다.\"}", JsJson.Stringify(body));
            }
            // 빈 몸은 {} — hello가 답한다
            Assert.Equal(200, (await TestKit.Post(c, "/api/hello", "")).status);
        }

        [Fact]
        public async Task Http_NoSession_401Msg()
        {
            await using var s = await TestKit.Start(TestKit.TempDir());
            using var c = TestKit.Client(s);
            const string want = "{\"ok\":false,\"auth\":false,\"msg\":\"로그인이 필요합니다. (서버의 세션이 끝났습니다)\"}";
            var r1 = await TestKit.Post(c, "/api/ops", "{}");
            Assert.Equal(401, r1.status);
            Assert.Equal(want, JsJson.Stringify(r1.body));
            var r2 = await TestKit.Get(c, "/api/me", "no-such-token");
            Assert.Equal(401, r2.status);
            Assert.Equal(want, JsJson.Stringify(r2.body));
            // 오래된 세션은 지워진다(30일)
            AddUser(s, "옛사람", "old-token", false, s.Now - 31L * 86400000);
            Assert.Equal(401, (await TestKit.Get(c, "/api/me", "old-token")).status);
            Assert.Null(((ISessions)s.Db).Get(Tokens.TokenKey("old-token")));
        }

        [Fact]
        public async Task Http_UnknownRoute_404Msg()
        {
            await using var s = await TestKit.Start(TestKit.TempDir());
            AddUser(s, "시험", "test-token");
            using var c = TestKit.Client(s);
            var (st, body, _) = await TestKit.Post(c, "/api/nothing-here?x=1", "{}", "test-token");
            Assert.Equal(404, st);
            Assert.Equal("{\"ok\":false,\"msg\":\"없는 주소입니다.\"}", JsJson.Stringify(body));
            // /api/ 밖은 정적 파일 자리(지금은 404 글)
            var res = await c.GetAsync("/nope.txt");
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
            Assert.Equal("Not found", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Http_Exception_500Msg()
        {
            var dir = TestKit.TempDir();
            var w = new StringWriter();
            await using var s = TestKit.Make(dir, null, w);
            s.Api.AddExact(Phase.Open, "/api/test/boom", null, r => throw new InvalidOperationException("시험 폭발"));
            s.Api.AddExact(Phase.Open, "/api/test/boom-later", null, r => ApiResult.Wait(() => throw new InvalidOperationException("나중 폭발")));
            await s.StartAsync();
            using var c = TestKit.Client(s);
            foreach (var p in new[] { "/api/test/boom", "/api/test/boom-later" })
            {
                var (st, body, _) = await TestKit.Get(c, p);
                Assert.Equal(500, st);
                Assert.Equal("{\"ok\":false,\"msg\":\"서버에서 문제가 생겼습니다. 잠시 뒤에 다시 해 주세요.\"}", JsJson.Stringify(body));
            }
            Assert.Contains("시험 폭발", w.ToString());
            Assert.Contains("나중 폭발", w.ToString());
            Assert.Equal(200, (await TestKit.Get(c, "/api/hello")).status);   // 서버는 계속 돈다
        }

        [Fact]
        public async Task Http_ApiLimit_429_AndAdminPlace_403()
        {
            var dir = TestKit.TempDir();
            File.WriteAllText(Path.Combine(dir, "config.json"), "{\"adminFrom\":\"tailnet\"}");
            await using var s = await TestKit.Start(dir);
            AddUser(s, "시험", "test-token");
            AddUser(s, "admin", "admin-token", true);
            int hits = 0;
            s.Api.AddExact(Phase.Session, "/api/test/count", "POST", r => { hits++; return ApiResult.Ok(new JObject { ["ok"] = true, ["who"] = (string)r.Sess.U["id"] }); });
            s.Api.AddExact(Phase.NoApiLimit, "/api/test/free", "POST", r => ApiResult.Ok(new JObject { ["ok"] = true }));
            using var c = TestKit.Client(s);
            var first = await TestKit.Post(c, "/api/test/count", "{}", "test-token");
            Assert.Equal("시험", (string)first.body["who"]);
            for (int i = 1; i < 300; i++) s.Limits.Hit("api", Tokens.TokenKey("test-token"));
            var (st, body, _) = await TestKit.Post(c, "/api/test/count", "{}", "test-token");
            Assert.Equal(429, st);
            Assert.Equal("{\"ok\":false,\"msg\":\"요청이 너무 잦습니다. 잠시 뒤에 다시 해 주세요.\"}", JsJson.Stringify(body));
            Assert.Equal(1, hits);
            Assert.Equal(200, (await TestKit.Post(c, "/api/test/free", "{}", "test-token")).status);   // 한도 밖 경로
            // 관리자: 127.0.0.1 + 바깥 X-Forwarded-For → 403, 머리 없으면 local → 됨
            var far = await TestKit.Post(c, "/api/test/free", "{}", "admin-token", new Dictionary<string, string> { ["X-Forwarded-For"] = "8.8.8.8" });
            Assert.Equal(403, far.status);
            Assert.Equal("{\"ok\":false,\"msg\":\"관리자는 이 주소에서 쓸 수 없습니다.\"}", JsJson.Stringify(far.body));
            Assert.Equal(200, (await TestKit.Post(c, "/api/test/free", "{}", "admin-token")).status);
            Assert.Equal(200, (await TestKit.Post(c, "/api/test/free", "{}", "admin-token", new Dictionary<string, string> { ["X-Forwarded-For"] = "100.90.1.1" })).status);
        }
    }

    static class NodeJs
    {
        public static string Find()
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Concat(new[] { "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin" }))
            {
                var f = Path.Combine(dir, OperatingSystem.IsWindows() ? "node.exe" : "node");
                if (File.Exists(f)) return f;
            }
            return null;
        }

        public static string Run(string node, string script)
        {
            var psi = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add(script);
            using var p = Process.Start(psi);
            string o = p.StandardOutput.ReadToEnd();
            string e = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, e);
            return o;
        }
    }
}
