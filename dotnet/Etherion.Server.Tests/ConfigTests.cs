using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Config;
using Etherion.Server.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 1: server.js loadConfig(54–96)와 같은 일
    public class ConfigTests
    {
        static ServerLog Log(StringWriter w) { return new ServerLog(new SystemClock(), w, w); }

        static ServerConfig Load(string path, string[] args = null, Dictionary<string, string> env = null, StringWriter w = null)
        {
            return ServerConfig.Load(path, "/def/db.json", args ?? new string[0], k => env != null && env.TryGetValue(k, out var v) ? v : null, Log(w ?? new StringWriter()));
        }

        [Fact]
        public void Config_FirstRun_WritesDefaultsAndKeys()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "config.json");
            var w = new StringWriter();
            var cfg = Load(path, w: w);
            Assert.True(File.Exists(path));
            var text = File.ReadAllText(path);
            Assert.EndsWith("}\n", text);
            var j = (JObject)JsJson.Parse(text);
            // DEFAULT_CONFIG 차례 그대로 + 열쇠 둘
            Assert.Equal(new[] { "port", "host", "adminPassword", "openBrowser", "backupKeep", "adminFrom", "adminHours", "adminId", "adminHash", "secret", "emailEncKey" },
                j.Properties().Select(p => p.Name).ToArray());
            Assert.Equal(8787L, (long)j["port"]);
            Assert.Equal("0.0.0.0", (string)j["host"]);
            Assert.True((bool)j["openBrowser"]);
            Assert.Equal(14L, (long)j["backupKeep"]);
            Assert.Equal("any", (string)j["adminFrom"]);
            Assert.Equal(720L, (long)j["adminHours"]);
            Assert.Equal("admin", (string)j["adminId"]);
            Assert.Equal("", (string)j["adminHash"]);
            Assert.Matches("^[A-Za-z0-9_-]{16}$", (string)j["adminPassword"]);   // randomBytes(12) base64url
            Assert.Matches("^[0-9a-f]{64}$", (string)j["secret"]);
            Assert.Matches("^[0-9a-f]{64}$", (string)j["emailEncKey"]);
            Assert.NotEqual((string)j["secret"], (string)j["emailEncKey"]);
            // JSON.stringify(cfg, null, 2) + "\n" 모양
            Assert.Equal(JsJson.Stringify(j, "  ") + "\n", text);
            Assert.StartsWith("{\n  \"port\": 8787,\n  \"host\": \"0.0.0.0\",", text);
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.Contains("관리자 암호를 새로 만들어", w.ToString());
            Assert.Contains("계정 열쇠를 새로 만들어", w.ToString());
            Assert.Equal((string)j["secret"], cfg.Secret);
            // 두 번째 켜기: 파일을 다시 쓰지 않는다
            var before = File.ReadAllText(path);
            var w2 = new StringWriter();
            Load(path, w: w2);
            Assert.Equal(before, File.ReadAllText(path));
            Assert.Equal("", w2.ToString());
        }

        [Fact]
        public void Config_KeepsUnknownKeys()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "config.json");
            File.WriteAllText(path, "{\"zeta\":{\"a\":[1,2]},\"port\":9000,\"mail\":{\"provider\":\"console\"},\"adminId\":\"주인\"}");
            var cfg = Load(path);
            // cfg = Object.assign({}, DEFAULT_CONFIG, c): 기본 키 차례 + 모르는 키는 파일 차례
            Assert.Equal(new[] { "port", "host", "adminPassword", "openBrowser", "backupKeep", "adminFrom", "adminHours", "adminId", "adminHash", "zeta", "mail", "secret", "emailEncKey" },
                cfg.Raw.Properties().Select(p => p.Name).ToArray());
            Assert.Equal(9000, cfg.Port);
            Assert.Equal("주인", cfg.AdminName);
            // 파일에는 열쇠만 덧붙는다(기본값을 써 넣지 않음, adminPassword도 만들지 않음 — 파일이 있었으므로)
            var j = (JObject)JsJson.Parse(File.ReadAllText(path));
            Assert.Equal(new[] { "zeta", "port", "mail", "adminId", "secret", "emailEncKey" }, j.Properties().Select(p => p.Name).ToArray());
            Assert.Equal("{\"a\":[1,2]}", JsJson.Stringify(j["zeta"]));
            Assert.Equal((string)j["secret"], cfg.Secret);
            // 열쇠가 이미 맞으면 손대지 않는다
            var before = File.ReadAllText(path);
            Load(path);
            Assert.Equal(before, File.ReadAllText(path));
            // 깨진 열쇠 하나만 바꾼다
            j["emailEncKey"] = "ABC";
            File.WriteAllText(path, JsJson.Stringify(j, "  ") + "\n");
            var c3 = Load(path);
            var j3 = (JObject)JsJson.Parse(File.ReadAllText(path));
            Assert.Equal((string)j["secret"], (string)j3["secret"]);
            Assert.Matches("^[0-9a-f]{64}$", (string)j3["emailEncKey"]);
        }

        [Fact]
        public void Config_BrokenFile_ReportsAndUsesDefaults()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "config.json");
            File.WriteAllText(path, "{ port: 1 ");
            var w = new StringWriter();
            var cfg = Load(path, w: w);
            Assert.Contains("config.json을 읽지 못했습니다:", w.ToString());
            Assert.Equal(8787, cfg.Port);
        }

        [Fact]
        public void Config_CliOverrides()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "config.json");
            File.WriteAllText(path, "{\"port\":9000,\"host\":\"0.0.0.0\"}");
            var env = new Dictionary<string, string> { ["PORT"] = "7001" };
            Assert.Equal(7001, Load(path, env: env).Port);
            // --port가 PORT보다 나중에 덮는다
            var c = Load(path, new[] { "--port", "7002", "--no-open", "--data", "x/db.json", "--host", "127.0.0.1" }, env);
            Assert.Equal(7002, c.Port);
            Assert.False(c.OpenBrowser);
            Assert.Equal(Path.GetFullPath("x/db.json"), c.DataFile);
            Assert.Equal("127.0.0.1", c.Host);
            // 아무것도 없으면 기본
            var d = Load(path);
            Assert.True(d.OpenBrowser);
            Assert.Equal("/def/db.json", d.DataFile);
            // 덮은 값은 파일에 쓰지 않는다
            Assert.Equal(9000L, (long)JsJson.Parse(File.ReadAllText(path))["port"]);
        }

        [Fact]
        public void Config_ConfigFlag_UsedByServer()
        {
            var dir = TestKit.TempDir();
            var s = TestKit.Make(dir);
            Assert.Equal(Path.Combine(dir, "config.json"), s.Cfg.ConfigPath);
            Assert.True(File.Exists(Path.Combine(dir, "config.json")));
            Assert.Equal(Path.Combine(dir, "db.json"), s.Cfg.DataFile);
        }
    }

    public class HelloTests
    {
        [Fact]
        public async Task Hello_SameShape()
        {
            var dir = TestKit.TempDir();
            var clock = new ManualClock(1764900000123);
            await using var s = await TestKit.Start(dir, clock);
            using var c = TestKit.Client(s);
            var (st, body, res) = await TestKit.Get(c, "/api/hello");
            Assert.Equal(200, st);
            Assert.Equal("{\"ok\":true,\"etherion\":true,\"version\":\"3.27\",\"now\":1764900000123,\"auth\":{\"code\":true,\"mail\":false,\"emailRequired\":false,\"pwMin\":8},\"legal\":{\"terms\":\"2026-11-24\",\"privacy\":\"2026-11-24\"}}",
                JsJson.Stringify(body));
            Assert.Equal("application/json; charset=utf-8", res.Content.Headers.ContentType.ToString());
            Assert.Equal("no-store", res.Headers.CacheControl.ToString());
        }

        [Fact]
        public async Task Hello_MailAndRequireEmail()
        {
            var dir = TestKit.TempDir();
            File.WriteAllText(Path.Combine(dir, "config.json"), "{\"mail\":{\"provider\":\"smtp\",\"user\":\"u@example.test\",\"pass\":\"test-pass\"}}");
            await using var s = await TestKit.Start(dir);
            using var c = TestKit.Client(s);
            var body = (await TestKit.Get(c, "/api/hello")).body;
            Assert.True((bool)body["auth"]["mail"]);
            Assert.True((bool)body["auth"]["emailRequired"]);   // requireEmail 없음 → mailer.real

            var dir2 = TestKit.TempDir();
            File.WriteAllText(Path.Combine(dir2, "config.json"), "{\"mail\":{\"provider\":\"resend\",\"from\":\"a@b.test\"},\"requireEmail\":1}");
            await using var s2 = await TestKit.Start(dir2);
            using var c2 = TestKit.Client(s2);
            var b2 = (await TestKit.Get(c2, "/api/hello")).body;
            Assert.False((bool)b2["auth"]["mail"]);            // apiKey 없음
            Assert.True((bool)b2["auth"]["emailRequired"]);
        }

        [Fact]
        public void Header_PrintsAddressAndData()
        {
            var dir = TestKit.TempDir();
            var w = new StringWriter();
            var s = TestKit.Make(dir, null, w);
            s.StartAsync().GetAwaiter().GetResult();
            try
            {
                var o = w.ToString();
                Assert.Contains("ETHERION 서버 v3.27", o);
                Assert.Contains("게임 주소   http://localhost:" + s.BoundPort, o);
                Assert.Contains("카드 " + TestKit.Data.CARD_LIST.Count + "종", o);
            }
            finally { s.StopAsync().GetAwaiter().GetResult(); }
        }
    }
}
