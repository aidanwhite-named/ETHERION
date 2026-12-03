using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 3: JsJson(= Node JSON.stringify/parse) · JsonDb(db.json)
    public class JsJsonTests
    {
        static JObject Fx() { return (JObject)JsJson.Parse(File.ReadAllText(TestKit.Fixture("js_json.json"), Encoding.UTF8)); }

        [Fact]
        public void JsJson_MatchesNodeStringify()
        {
            var fx = Fx();
            var cases = (JArray)fx["cases"];
            Assert.True(cases.Count >= 40);
            foreach (var c in cases)
            {
                string text = (string)c["text"];
                var v = JsJson.Parse(text);
                Assert.True((string)c["out"] == JsJson.Stringify(v), "JSON.stringify(JSON.parse(" + JsJson.Quote(text) + "))");
                Assert.True((string)c["pretty"] == JsJson.Stringify(v, "  "), "pretty " + JsJson.Quote(text));
                // 다시 읽어 다시 써도 같다
                Assert.Equal((string)c["out"], JsJson.Stringify(JsJson.Parse((string)c["out"])));
            }
        }

        [Fact]
        public void JsJson_ParseRejectsWhatNodeRejects()
        {
            foreach (var b in (JArray)Fx()["bad"])
                Assert.Throws<FormatException>(() => JsJson.Parse((string)b));
        }

        [Fact]
        public void JsJson_BuiltTokens()
        {
            // 서버가 만든 JObject(넣은 차례 · C# 수 형)도 JS처럼
            var o = new JObject { ["b"] = 1, ["a"] = 2.5, ["9"] = true, ["1"] = null, ["s"] = "\u2028\u0007\ud800", ["n"] = double.NaN, ["i"] = double.PositiveInfinity, ["z"] = -0.0, ["big"] = 1e21, ["l"] = 9007199254740993L };
            Assert.Equal("{\"1\":null,\"9\":true,\"b\":1,\"a\":2.5,\"s\":\"\u2028\\u0007\\ud800\",\"n\":null,\"i\":null,\"z\":0,\"big\":1e+21,\"l\":9007199254740992}", JsJson.Stringify(o));
            Assert.Equal("[null,1]", JsJson.Stringify(new JArray(JValue.CreateUndefined(), 1)));
            Assert.Equal("{\"a\":1}", JsJson.Stringify(new JObject { ["u"] = JValue.CreateUndefined(), ["a"] = 1 }));
            Assert.Null(JsJson.Stringify(JValue.CreateUndefined()));
            Assert.Equal("{}", JsJson.Stringify(new JObject(), "  "));
            Assert.Equal("{\n  \"a\": [\n    1,\n    {}\n  ]\n}", JsJson.Stringify(new JObject { ["a"] = new JArray(1, new JObject()) }, "  "));
        }

        [Fact]
        public void JsJson_ParseNumbersLikeJs()
        {
            Assert.Equal(JTokenType.Integer, JsJson.Parse("12").Type);
            Assert.Equal(JTokenType.Float, JsJson.Parse("1.5").Type);
            Assert.True(double.IsNegative((double)JsJson.Parse("-0")));          // JS -0
            Assert.Equal(9007199254740992.0, (double)JsJson.Parse("9007199254740993"));   // 2^53 넘으면 double
            Assert.Equal("0", JsJson.Stringify(JsJson.Parse("-0")));
        }

        [Fact]
        public void JsJson_TooDeep_Throws()
        {
            Assert.Throws<FormatException>(() => JsJson.Parse(new string('[', JsJson.MaxDepth + 1) + new string(']', JsJson.MaxDepth + 1)));
            JsJson.Parse(new string('[', JsJson.MaxDepth) + new string(']', JsJson.MaxDepth));
        }
    }

    public class JsonDbTests
    {
        static readonly long T0 = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        static JsonDb Open(string path, IClock clock = null, StringWriter w = null, double keep = 14)
        {
            return JsonDb.Open(path, clock ?? new ManualClock(T0), new ServerLog(clock ?? new ManualClock(T0), w ?? new StringWriter(), w ?? new StringWriter()), () => keep);
        }

        [Fact]
        public void JsonDb_RoundTrip_ByteEqual()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            var node = File.ReadAllBytes(TestKit.Fixture("node_db.json"));
            File.WriteAllBytes(path, node);
            var db = Open(path);
            db.ForceWrite();   // 끌 때처럼 (rev는 그대로)
            Assert.Equal(Encoding.UTF8.GetString(node), File.ReadAllText(path, Encoding.UTF8));
            Assert.Equal(node, File.ReadAllBytes(path));
            // 모르는 맨 위 키를 지킨다
            Assert.Contains("futureKey", ((IMeta)db).UnknownKeys());
        }

        [Fact]
        public void JsonDb_Missing_Empty()
        {
            var dir = TestKit.TempDir();
            var db = Open(Path.Combine(dir, "sub", "db.json"));
            Assert.Equal("{\"v\":1,\"created\":" + T0 + ",\"users\":{},\"session\":null,\"chat\":[],\"stock\":{},\"shop\":null,\"trade\":null,\"sessions\":{},\"rev\":0}", JsJson.Stringify(db.Root));
            Assert.False(File.Exists(Path.Combine(dir, "sub", "db.json")));   // 바뀐 것이 없으면 쓰지 않는다
            db.WriteNow();
            Assert.False(File.Exists(Path.Combine(dir, "sub", "db.json")));
        }

        [Fact]
        public void JsonDb_MissingKeys_FilledLikeObjectAssign()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            File.WriteAllText(path, "{\"zz\":1,\"users\":{\"a\":{\"id\":\"a\"}},\"rev\":5,\"created\":7}");
            var db = Open(path);
            // Object.assign(emptyDB(), db): emptyDB 차례 + 남는 키는 파일 차례
            Assert.Equal("{\"v\":1,\"created\":7,\"users\":{\"a\":{\"id\":\"a\"}},\"session\":null,\"chat\":[],\"stock\":{},\"shop\":null,\"trade\":null,\"sessions\":{},\"rev\":5,\"zz\":1}", JsJson.Stringify(db.Root));
        }

        [Fact]
        public void JsonDb_Broken_Throws()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            File.WriteAllText(path, "{\"users\":{");
            var e = Assert.Throws<StartupException>(() => Open(path));
            Assert.Contains("!! " + path + " 를 읽지 못했습니다:", e.Message);
            Assert.Contains("서버를 멈춥니다.", e.Message);
            File.WriteAllText(path, "\ufeff{}", new UTF8Encoding(true));   // BOM — JSON.parse도 실패
            Assert.Throws<StartupException>(() => Open(path));
        }

        [Fact]
        public void JsonDb_Debounce300_AtomicWrite_Mode600()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            var db = Open(path, new SystemClock());
            ((IUsers)db).Put("시험", new JObject { ["id"] = "시험" });
            db.MarkDirty();
            db.MarkDirty();
            Assert.False(File.Exists(path));            // 바로 쓰지 않는다
            Thread.Sleep(100);
            Assert.False(File.Exists(path));
            var until = DateTime.UtcNow.AddSeconds(5);
            while (!File.Exists(path) && DateTime.UtcNow < until) Thread.Sleep(20);
            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".tmp"));
            Thread.Sleep(50);
            var j = (JObject)JsJson.Parse(File.ReadAllText(path));
            Assert.Equal(2L, (long)j["rev"]);
            Assert.Equal("시험", (string)j["users"]["시험"]["id"]);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.False(db.Dirty);
        }

        [Fact]
        public void JsonDb_DailyBackup_Keep()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            var clock = new ManualClock(T0);
            var db = Open(path, clock, null, 3);
            for (int day = 0; day < 6; day++)
            {
                db.MarkDirty();
                db.WriteNow();
                db.MarkDirty();
                db.WriteNow();   // 같은 날 두 번째는 백업을 다시 만들지 않는다
                clock.Advance(86400000);
            }
            var names = Directory.GetFiles(Path.Combine(dir, "backup")).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var want = Enumerable.Range(3, 3).Select(i => "db-" + DateTimeOffset.FromUnixTimeMilliseconds(T0 + i * 86400000L).ToLocalTime().ToString("yyyy-MM-dd") + ".json").ToArray();
            Assert.Equal(want, names);
            // 백업 = 그날 처음 쓴 db (rev 1 · 3 · 5 … 의 첫 쓰기)
            var first = (JObject)JsJson.Parse(File.ReadAllText(Path.Combine(dir, "backup", want[0])));
            Assert.Equal(7L, (long)first["rev"]);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(dir, "backup", want[0])));
            // 모르는 이름은 건드리지 않는다
            File.WriteAllText(Path.Combine(dir, "backup", "keep-me.json"), "{}");
            db.MarkDirty(); db.WriteNow();
            Assert.True(File.Exists(Path.Combine(dir, "backup", "keep-me.json")));
        }

        [Fact]
        public void JsonDb_SessionNullOnWrite()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            File.WriteAllText(path, "{\"session\":{\"x\":1}}");
            var db = Open(path);
            Assert.Equal(JTokenType.Object, db.Root["session"].Type);
            db.MarkDirty(); db.WriteNow();
            Assert.Equal(JTokenType.Null, JsJson.Parse(File.ReadAllText(path))["session"].Type);
        }

        [Fact]
        public void Rev_IncrementsOnMarkDirty()
        {
            var dir = TestKit.TempDir();
            var db = Open(Path.Combine(dir, "db.json"));
            Assert.Equal(0, ((IMeta)db).Rev);
            db.MarkDirty(); db.MarkDirty(); db.MarkDirty();
            Assert.Equal(3, ((IMeta)db).Rev);
            db.Root["rev"] = null;                       // (db.rev || 0) + 1
            db.MarkDirty();
            Assert.Equal(1, ((IMeta)db).Rev);
            db.WriteNow();
        }

        [Fact]
        public void Server_BrokenDb_StopsStartup()
        {
            var dir = TestKit.TempDir();
            File.WriteAllText(Path.Combine(dir, "db.json"), "{broken");
            Assert.Throws<StartupException>(() => TestKit.Make(dir));
        }

        [Fact]
        public void Views_SeeTheSameRoot()
        {
            var dir = TestKit.TempDir();
            var path = Path.Combine(dir, "db.json");
            File.WriteAllBytes(path, File.ReadAllBytes(TestKit.Fixture("node_db.json")));
            var db = Open(path);
            IUsers users = db;
            Assert.Equal(3, users.Count);
            Assert.Equal(new[] { "123", "시험모험가", "admin" }, users.All().Select(kv => kv.Key).ToArray());
            Assert.True(users.Has("admin"));
            Assert.False(users.Has("constructor"));
            Assert.Null(users.Get("toString"));
            users.Get("시험모험가")["gold"] = 1;
            Assert.Equal(1L, (long)db.Root["users"]["시험모험가"]["gold"]);
            Assert.True(users.Remove("123"));
            Assert.Equal(2, users.Count);
            ISessions s = db;
            Assert.Equal("시험모험가", (string)s.Get(new string('a', 64))["uid"]);
            IAuthBox a = db;
            Assert.Equal(1767000000000L, (long)a.NameHold["옛이름"]);
            Assert.Equal(2L, (long)((INotices)db).Notices["ver"]);
            Assert.Equal("queued", (string)((IMatchStore)db).Matches["m1"]["state"]);
            Assert.Equal("봇하나", (string)((IBotStore)db).Bots["ids"][0]);
            Assert.Equal("0123456789abcdef", ((IMeta)db).AdminTag);
            Assert.Equal(7L, (long)((ITradeStore)db).Trade["seq"]);
            Assert.Equal(3L, (long)((IShop)db).Stock["B1-01"]);

            // 없는 자리는 Node 모듈처럼 만든다
            var empty = Open(Path.Combine(dir, "e.json"));
            Assert.Equal("{\"ver\":1,\"list\":[]}", JsJson.Stringify(((INotices)empty).Notices));
            Assert.Equal("{\"ids\":[]}", JsJson.Stringify(((IBotStore)empty).Bots));
            Assert.Empty(((IAuthBox)empty).Emails);
        }
    }
}
