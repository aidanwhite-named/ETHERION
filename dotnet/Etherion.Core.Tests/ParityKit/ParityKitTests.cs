using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.ParityKit
{
    // 큰 정답 묶음에서만 뜻이 있는 시험: ETHERION_GOLDEN을 줄 때만 돈다(기본 smoke면 건너뜀으로 보인다 — 조용히 통과하지 않는다. R36)
    public sealed class FullGoldenFactAttribute : FactAttribute
    {
        public FullGoldenFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(GoldenReader.EnvVar)))
                Skip = "큰 정답 묶음 전용 — " + GoldenReader.EnvVar + "=tools/oracle/golden 일 때만 돈다(기본은 smoke)";
        }
    }

    public class ParityKitTests
    {
        readonly ITestOutputHelper _out;
        public ParityKitTests(ITestOutputHelper output) { _out = output; }

        static string Golden(params string[] rel) { return Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", Path.Combine(rel)); }
        public static string SmokeFights { get { return Golden("smoke", "fights.jsonl.gz"); } }
        public static string SmokeMatches { get { return Golden("smoke", "matches.jsonl.gz"); } }

        static OrderedMap<string, object> Obj(object o) { return (OrderedMap<string, object>)o; }
        static List<object> Arr(object o) { return (List<object>)o; }

        // smoke fights 가운데 걸음이 n개 이상이고 steps[3].snap.units가 있는 첫 줄
        static GoldenLine FightWithSteps(int n)
        {
            foreach (var g in GoldenReader.Fights(SmokeFights))
            {
                var steps = Arr(Obj(StrictJson.Parse(g.json))["steps"]);
                if (steps.Count >= n && Obj(Obj(Obj(steps[3])["snap"])["units"]).Count > 0) return g;
            }
            throw new Exception("no smoke fight with " + n + " steps");
        }

        // ---------- GoldenReader ----------

        [Fact]
        public void GoldenReader_ReadsSmoke()
        {
            var f = GoldenReader.Fights(SmokeFights).ToList();
            Assert.Equal(100, f.Count);
            Assert.Equal("vanilla-0000", f[0].id);
            Assert.Equal("vanilla", f[0].set);
            Assert.Equal(new[] { "vanilla" }, f[0].tags);
            Assert.Equal(1, f[0].line);
            Assert.Equal(100, f[99].line);
            Assert.Equal(StrictJson.GzLines(SmokeFights).First(), f[0].json);   // 원문 그대로
            Assert.All(f, g => { Assert.False(string.IsNullOrEmpty(g.id)); Assert.NotEmpty(g.tags); });
            Assert.Equal(30, f.Count(g => g.set == "vanilla"));
            Assert.Equal(50, f.Count(g => g.set == "card"));
            Assert.Equal(20, f.Count(g => g.set == "mixed"));
            Assert.Equal(100, f.Select(g => g.id).Distinct().Count());
            // 기능 열쇠는 기록기가 정렬해 둔 차례 그대로
            Assert.All(f, g => Assert.Equal(g.tags.OrderBy(x => x, StringComparer.Ordinal), g.tags));

            var m = GoldenReader.Matches(SmokeMatches).ToList();
            Assert.Equal(20, m.Count);
            Assert.Equal("botbot-A2G1-09", m[0].id);
            Assert.Equal("botbot", m[0].set);
            Assert.Null(m[0].tags);   // matches 줄에는 tags가 없다
            Assert.Equal(8, m.Count(g => g.set == "botbot"));
            Assert.Equal(6, m.Count(g => g.set == "botnormal"));
            Assert.Equal(4, m.Count(g => g.set == "normal"));
            Assert.Equal(2, m.Count(g => g.set == "hard"));
        }

        [Fact]
        public void GoldenReader_IsLazy()
        {
            var missing = Path.Combine(Path.GetTempPath(), "etherion-no-such-" + Guid.NewGuid().ToString("N") + ".jsonl.gz");
            var seq = GoldenReader.Fights(missing);                    // 아직 열지 않는다
            Assert.ThrowsAny<IOException>(() => seq.First());          // 돌 때 연다
            // 첫 줄만 꺼내도 된다(파일 전체를 읽지 않는다)
            Assert.Equal("vanilla-0000", GoldenReader.Fights(SmokeFights).First().id);
        }

        [Fact]
        public void GoldenReader_RejectsBadHeader()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "etherion-golden-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string Gz(string name, params string[] lines)
                {
                    var p = Path.Combine(tmp, name);
                    using (var fs = File.Create(p))
                    using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
                    using (var sw = new StreamWriter(gz, new UTF8Encoding(false)))
                        foreach (var l in lines) { sw.Write(l); sw.Write('\n'); }
                    return p;
                }
                var ok = "{\"id\":\"a\",\"set\":\"card\",\"steps\":[],\"tags\":[\"mod\"]}";
                var noTags = Gz("f1.jsonl.gz", ok, "{\"id\":\"b\",\"set\":\"card\",\"steps\":[]}");
                var e = Assert.ThrowsAny<Exception>(() => GoldenReader.Fights(noTags).ToList());
                Assert.Contains("f1.jsonl.gz:2", e.Message);
                Assert.Contains("tags", e.Message);
                var intId = Gz("f2.jsonl.gz", "{\"id\":7,\"set\":\"card\",\"tags\":[]}");
                e = Assert.ThrowsAny<Exception>(() => GoldenReader.Fights(intId).ToList());
                Assert.Contains("f2.jsonl.gz:1", e.Message);
                Assert.Contains("id", e.Message);
                var badTag = Gz("f3.jsonl.gz", "{\"id\":\"c\",\"set\":\"card\",\"tags\":[\"mod\",1]}");
                Assert.ThrowsAny<Exception>(() => GoldenReader.Fights(badTag).ToList());
                var noSet = Gz("m1.jsonl.gz", "{\"id\":\"m\",\"timeline\":[]}");
                Assert.ThrowsAny<Exception>(() => GoldenReader.Matches(noSet).ToList());
                Assert.Single(GoldenReader.Fights(Gz("f4.jsonl.gz", ok)));
            }
            finally { Directory.Delete(tmp, true); }
        }

        [Fact]
        public void GoldenReader_ResolvesDir()
        {
            var root = Path.Combine(Path.GetTempPath(), "etherion-root-" + Guid.NewGuid().ToString("N"));
            var golden = Path.Combine(root, "tools", "oracle", "golden");
            Directory.CreateDirectory(Path.Combine(golden, "smoke"));
            try
            {
                // 환경 변수가 없으면 smoke
                var r = GoldenReader.Resolve(null, root);
                Assert.Equal(Path.Combine(golden, "smoke"), r.dir); Assert.Equal("smoke", r.source);
                Assert.Equal("smoke", GoldenReader.Resolve("", root).source);
                // 큰 묶음(fights.jsonl.gz)이 있어도 저절로 쓰지 않는다(R36 — 큰 묶음 판 시험은 한 시간을 넘는다)
                File.WriteAllBytes(Path.Combine(golden, "fights.jsonl.gz"), new byte[0]);
                r = GoldenReader.Resolve(null, root);
                Assert.Equal(Path.Combine(golden, "smoke"), r.dir); Assert.Equal("smoke", r.source);
                // 환경 변수가 있으면 그것 — 절대 길
                var other = Path.Combine(root, "elsewhere");
                Directory.CreateDirectory(other);
                r = GoldenReader.Resolve(other, root);
                Assert.Equal(Path.GetFullPath(other), r.dir); Assert.Equal("ETHERION_GOLDEN", r.source);
                // 상대 길은 저장소 뿌리에서(dotnet test의 작업 폴더는 bin/…라 README의 ETHERION_GOLDEN=tools/oracle/golden이 거기서 풀리면 안 된다)
                r = GoldenReader.Resolve(Path.Combine("tools", "oracle", "golden"), root);
                Assert.Equal(golden, r.dir); Assert.Equal("ETHERION_GOLDEN", r.source);
                // 없는 폴더를 가리키면 던진다(조용히 smoke로 가지 않는다)
                Assert.Throws<DirectoryNotFoundException>(() => GoldenReader.Resolve(Path.Combine(root, "nope"), root));
                Assert.Throws<DirectoryNotFoundException>(() => GoldenReader.Resolve("nope", root));
            }
            finally { Directory.Delete(root, true); }
            // 지금 쓰는 위치
            var now = GoldenReader.Resolve(Environment.GetEnvironmentVariable("ETHERION_GOLDEN"), RepoPaths.Root);
            Assert.Equal(now.dir, GoldenReader.Dir);
            Assert.Equal(now.source, GoldenReader.Source);
            Assert.Equal(Path.Combine(GoldenReader.Dir, "fights.jsonl.gz"), GoldenReader.PathOf("fights.jsonl.gz"));
            _out.WriteLine("golden: " + GoldenReader.Dir + " (" + GoldenReader.Source + ")");
        }

        // ---------- StepDiff ----------

        [Fact]
        public void StepDiff_NoneForIdentical()
        {
            var want = ParityRun.ExpectedSteps(FightWithSteps(4).json);
            Assert.True(want.Count >= 4);
            Assert.Null(StepDiff.First(want, want.ToList()));
            Assert.Null(StepDiff.First(new List<string>(), new List<string>()));
            // 모든 smoke fight: 자기 자신과는 다르지 않다
            foreach (var g in GoldenReader.Fights(SmokeFights))
            {
                var s = ParityRun.ExpectedSteps(g.json);
                Assert.Null(StepDiff.First(s, s.Select(x => new string(x.ToCharArray())).ToList()));
            }
        }

        [Fact]
        public void StepDiff_FindsAlteredField()
        {
            var want = ParityRun.ExpectedSteps(FightWithSteps(6).json);
            var s3 = Obj(StrictJson.Parse(want[3]));
            var units = Obj(Obj(s3["snap"])["units"]);
            var uid = units.Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).First();
            var u = Obj(units[uid]);
            var dmg = (double)u["dmg"];
            u["dmg"] = dmg + 1;
            var got = want.ToList();
            got[3] = Canon.WriteValue(s3);
            var d = StepDiff.First(want, got);
            Assert.NotNull(d);
            Assert.Equal(3, d.step);
            Assert.Equal("steps[3].snap.units." + uid + ".dmg", d.path);
            Assert.EndsWith(".dmg", d.path);
            Assert.Equal(JsMath.NumberToString(dmg), d.expected);
            Assert.Equal(JsMath.NumberToString(dmg + 1), d.actual);
            // 뒤 걸음이 또 달라도 첫 걸음만
            var s5 = Obj(StrictJson.Parse(want[5]));
            Obj(s5)["dur"] = 1.0;
            got[5] = Canon.WriteValue(s5);
            Assert.Equal(3, StepDiff.First(want, got).step);
            // 앞 걸음이 다르면 그것
            var s1 = Obj(StrictJson.Parse(want[1]));
            var p0 = Obj(Arr(Obj(s1["snap"])["players"])[0]);
            p0["life"] = (double)p0["life"] - 1;
            got[1] = Canon.WriteValue(s1);
            d = StepDiff.First(want, got);
            Assert.Equal(1, d.step);
            Assert.Equal("steps[1].snap.players[0].life", d.path);
        }

        [Fact]
        public void StepDiff_ReportsLengthDifference()
        {
            var want = ParityRun.ExpectedSteps(FightWithSteps(4).json);
            int n = want.Count;
            var d = StepDiff.First(want, want.Take(n - 1).ToList());
            Assert.Equal(n - 1, d.step);
            Assert.Equal("steps[" + (n - 1) + "]", d.path);
            Assert.Equal(want[n - 1], d.expected);
            Assert.Equal("<none>", d.actual);
            var more = want.Concat(new[] { want[0] }).ToList();
            d = StepDiff.First(want, more);
            Assert.Equal(n, d.step);
            Assert.Equal("steps[" + n + "]", d.path);
            Assert.Equal("<none>", d.expected);
            Assert.Equal(want[0], d.actual);
            d = StepDiff.First(want, new List<string>());
            Assert.Equal(0, d.step); Assert.Equal("steps[0]", d.path);
        }

        static Divergence One(string e, string a) { return StepDiff.First(new[] { e }, new[] { a }); }

        [Fact]
        public void StepDiff_WalksToFirstLeaf()
        {
            var d = One("{\"a\":[1,2,{\"x\":1}],\"b\":1}", "{\"a\":[1,2,{\"x\":2}],\"b\":1}");
            Assert.Equal("steps[0].a[2].x", d.path); Assert.Equal("1", d.expected); Assert.Equal("2", d.actual);
            // 열쇠는 canon 차례(UTF-16): "B" < "a"
            d = One("{\"B\":1,\"a\":1}", "{\"B\":2,\"a\":2}");
            Assert.Equal("steps[0].B", d.path);
            d = One("{\"b\":1,\"a\":1}", "{\"b\":2,\"a\":2}");   // 글의 차례가 아니라 canon 차례
            Assert.Equal("steps[0].a", d.path);
            // 없는 열쇠
            d = One("{\"a\":1,\"b\":2}", "{\"a\":1}");
            Assert.Equal("steps[0].b", d.path); Assert.Equal("2", d.expected); Assert.Equal("<absent>", d.actual);
            d = One("{\"a\":1}", "{\"a\":1,\"c\":[3]}");
            Assert.Equal("steps[0].c", d.path); Assert.Equal("<absent>", d.expected); Assert.Equal("[3]", d.actual);
            // 없는 열쇠와 값이 다른 열쇠 — 정렬 차례로 앞선 것
            d = One("{\"a\":1,\"z\":2}", "{\"b\":1,\"z\":3}");
            Assert.Equal("steps[0].a", d.path);
            // 배열 길이
            d = One("{\"x\":[1,2]}", "{\"x\":[1,2,3]}");
            Assert.Equal("steps[0].x[2]", d.path); Assert.Equal("<none>", d.expected); Assert.Equal("3", d.actual);
            // 종류가 다르면 그 자리 전체
            d = One("{\"a\":[1]}", "{\"a\":{\"0\":1}}");
            Assert.Equal("steps[0].a", d.path); Assert.Equal("[1]", d.expected); Assert.Equal("{\"0\":1}", d.actual);
            d = One("{\"a\":\"1\"}", "{\"a\":1}");
            Assert.Equal("steps[0].a", d.path); Assert.Equal("\"1\"", d.expected); Assert.Equal("1", d.actual);
            d = One("{\"a\":null}", "{\"a\":false}");
            Assert.Equal("steps[0].a", d.path); Assert.Equal("null", d.expected); Assert.Equal("false", d.actual);
            // 숫자 열쇠(uid)도 점으로
            d = One("{\"u\":{\"7000003\":{\"dmg\":1}}}", "{\"u\":{\"7000003\":{\"dmg\":2}}}");
            Assert.Equal("steps[0].u.7000003.dmg", d.path);
            // 읽을 수 없는 글이어도 멈추지 않고 걸음 전체를 낸다
            d = One("{\"a\":1}", "not json");
            Assert.Equal(0, d.step); Assert.Equal("steps[0]", d.path); Assert.Equal("not json", d.actual);
            d = One("{\"a\":1}", null);
            Assert.Equal("steps[0]", d.path);
            // 같은 값이어도 글이 다르면(canon이 아닌 글) 숨기지 않는다
            d = One("{\"a\":1}", "{ \"a\":1}");
            Assert.NotNull(d); Assert.Equal("steps[0]", d.path);
        }

        // ---------- 전투 기록 모델(Step · Snap · Fx) ----------

        // smoke fights의 모든 걸음: 읽어서 다시 쓰면 기록된 canon 그대로
        [Fact]
        public void Step_RoundTrip_SmokeFights()
        {
            int lines = 0, steps = 0, tgtInt = 0, tgtStr = 0, floatInt = 0, floatStr = 0, light = 0, noLight = 0, kept = 0, emptyField = 0;
            foreach (var g in GoldenReader.Fights(SmokeFights))
            {
                lines++;
                var root = Obj(StrictJson.Parse(g.json));
                // 줄 전체가 canon과 같다 → 줄 안 걸음의 canon = 그 걸음의 원문 조각
                Assert.True(g.json == Canon.WriteValue(root), g.id + ": generic canon differs from recorded line");
                var want = Arr(root["steps"]).Select(Canon.WriteValue).ToList();
                var got = StepJson.ReadSteps(g.json);
                Assert.Equal(want.Count, got.Count);
                for (int i = 0; i < want.Count; i++)
                {
                    steps++;
                    var c = Canon.Write(got[i]);
                    if (c != want[i]) Assert.Fail(g.id + " step " + i + ": " + CanonTests.FirstDiff(want[i], c));
                    var s = got[i];
                    if (s.fx.tgt.HasValue) { if (s.fx.tgt.Value.IsString) tgtStr++; else tgtInt++; }
                    foreach (var f in s.floats) { if (f.target.IsString) floatStr++; else floatInt++; }
                    foreach (var p in s.snap.players) { if (p.light.HasValue) light++; else noLight++; emptyField += p.field.Count(x => x == null); }
                    if (s.fx.coin != null) kept += s.fx.coin.coinsD.Count(x => x.kept.HasValue);
                }
            }
            Assert.Equal(100, lines);
            Assert.Equal(1554, steps);
            // 섞인 형 · 없음이 둘 다 나왔고 그대로 돌아왔다
            Assert.True(tgtInt > 0 && tgtStr > 0, "tgt int " + tgtInt + " str " + tgtStr);
            Assert.True(floatInt > 0 && floatStr > 0, "float target int " + floatInt + " str " + floatStr);
            Assert.True(light > 0 && noLight > 0, "light " + light + " absent " + noLight);
            Assert.True(kept > 0 && emptyField > 0, "kept " + kept + " empty field " + emptyField);
            _out.WriteLine("smoke fights " + lines + " · steps " + steps);
        }

        // smoke matches의 전투(timeline combat)의 모든 걸음도
        [Fact]
        public void Step_RoundTrip_SmokeMatchCombats()
        {
            int combats = 0, steps = 0;
            foreach (var g in GoldenReader.Matches(SmokeMatches))
            {
                var root = Obj(StrictJson.Parse(g.json));
                foreach (var ev in Arr(root["timeline"]))
                {
                    var e = Obj(ev);
                    if ((string)e["t"] != "combat") continue;
                    combats++;
                    var text = Canon.WriteValue(e);
                    var want = Arr(e["steps"]).Select(Canon.WriteValue).ToList();
                    var got = StepJson.ReadSteps(text);
                    Assert.Equal(want.Count, got.Count);
                    for (int i = 0; i < want.Count; i++)
                    {
                        steps++;
                        var c = Canon.Write(got[i]);
                        if (c != want[i]) Assert.Fail(g.id + " combat " + combats + " step " + i + ": " + CanonTests.FirstDiff(want[i], c));
                    }
                }
            }
            Assert.Equal(245, combats);
            Assert.Equal(2621, steps);
        }

        // 손으로 쓴 걸음: 큰 묶음에만 나온 열쇠(fizzle · pyre · coin p 정수 …)와 JS가 낼 수 있는 꼴(fizzle.from null · spellCoin gate · pierce)
        public const string HandStep = @"{
 ""dur"":820,
 ""floats"":[[7,""−3"",""dmg""],[""life0"",""−2"",""dmg big""],[""crys1"",""다음 턴 에테르 +1"",""heal""]],
 ""logs"":[[""코인: 앞면"",""sys""],[""X 쓰러짐"",""bad""],[""줄"",""""]],
 ""fx"":{""act"":7,""tgt"":""life1"",""hit"":true,""thr"":9,""sn"":1,""chain"":8,""pierce"":8,""dg"":1,""counter"":7,
   ""coin"":{""n"":2,""a"":7,""d"":8,""pa"":0,""pd"":1,""keptD"":true,
     ""coinsA"":[{""st"":""a"",""v"":2,""src"":""u"",""g"":0,""heads"":true,""p"":1,""clean"":false,""fate"":true,""jam"":false},
                 {""st"":""d"",""v"":-1,""src"":""item"",""g"":1,""heads"":false,""p"":0,""clean"":true,""fate"":false,""jam"":true}],
     ""coinsD"":[{""st"":""h"",""v"":1,""src"":""u"",""g"":0,""heads"":true,""p"":0.5,""clean"":false,""fate"":false,""jam"":false,""kept"":true}]},
   ""coinRes"":true,
   ""spellCoin"":{""uid"":12,""id"":""A2-29"",""sets"":[{""v"":2,""faces"":[true,false],""label"":""피해""},{""v"":0,""faces"":[false],""label"":""보호막"",""gate"":true}]},
   ""reveal"":12,""spell"":""A2-29"",""shown"":12,""shatter"":[7,8],""conjure"":900301,""pyre"":1,
   ""fizzle"":{""p"":1,""id"":""TK-U-WOLF"",""from"":7},
   ""aura"":[7,9],""auraSrc"":[11],
   ""swell"":{""by"":7,""u"":8,""w"":9}},
 ""snap"":{
   ""players"":[{""field"":[7,null,9,null,null],""life"":25,""crystals"":[""A2-03""],""burn"":[""A2-29""],""fell"":[""B1-01""],""reload"":1,""bonus"":2,""light"":3},
                {""field"":[8,null,null,null,null],""life"":-2,""crystals"":[],""burn"":[],""fell"":[],""reload"":0,""bonus"":0}],
   ""units"":{
     ""9"":{""a"":1,""d"":0,""h"":2,""rb"":{""a"":1,""d"":0,""h"":2},""cb"":{""a"":0,""d"":0,""h"":0},""dmg"":1,""alive"":false,""shield"":false,""sroll"":null,""ward"":0,
          ""wardUsed"":false,""wardP"":[],""thornsP"":[],""thorns"":0,""taunt"":false,""lock"":false,""rest"":false,""thrown"":false,""noCoin"":true,""coins"":[],""floor"":{},""keep"":{}},
     ""10"":{""a"":2,""d"":1,""h"":3,""rb"":{""a"":2,""d"":1,""h"":3},""cb"":{""a"":0,""d"":0,""h"":0},""dmg"":0,""alive"":true,""shield"":""half"",""sroll"":{""h"":true,""n"":""c3:3""},""ward"":0,
          ""wardUsed"":false,""wardP"":[],""thornsP"":[],""thorns"":0,""taunt"":false,""lock"":false,""rest"":false,""thrown"":false,""noCoin"":false,""coins"":[],""floor"":{},""keep"":{},""killer"":null}},
   ""toks"":{""900301"":""TK-U-WOLF"",""900302"":""TK-U-ROOT""}}}";

        static string CanonOf(string json) { return Canon.WriteValue(StrictJson.Parse(json)); }
        static string Line(params string[] steps) { return "{\"id\":\"hand\",\"steps\":[" + string.Join(",", steps) + "]}"; }

        [Fact]
        public void Step_RoundTrip_HandStep()
        {
            var want = CanonOf(HandStep);
            var s = StepJson.ReadStep(want);
            Assert.Equal(want, Canon.Write(s));
            Assert.Equal(want, Canon.Write(StepJson.ReadStep(HandStep)));   // 정렬 안 된 차례도 같은 모델
            Assert.Equal(want, Canon.Write(StepJson.ReadSteps(Line(HandStep))[0]));
            Assert.True(s.fx.tgt.Value.IsString); Assert.Equal("life1", s.fx.tgt.Value.Str);
            Assert.Equal(7, s.floats[0].target.Int); Assert.False(s.floats[0].target.IsString); Assert.Equal("life0", s.floats[1].target.Str);
            Assert.Equal("", s.logs[2].cls);
            Assert.Equal(8, s.fx.pierce); Assert.Equal(1, s.fx.pyre);
            Assert.Equal(7, s.fx.fizzle.from.Value);
            Assert.True(s.fx.spellCoin.sets[1].gate.Value); Assert.Null(s.fx.spellCoin.sets[0].gate);
            Assert.Equal(1.0, s.fx.coin.coinsA[0].p); Assert.Equal(0.5, s.fx.coin.coinsD[0].p);
            Assert.Null(s.fx.coin.coinsA[0].kept); Assert.True(s.fx.coin.coinsD[0].kept.Value);
            Assert.Equal(3, s.snap.players[0].light); Assert.Null(s.snap.players[1].light);
            Assert.Null(s.snap.players[0].field[1]); Assert.Equal(9, s.snap.players[0].field[2]);
            Assert.Equal(-2, s.snap.players[1].life);
            Assert.True(s.snap.units["10"].killer.IsNull); Assert.True(s.snap.units["9"].killer.IsUndefined);
            Assert.Equal("TK-U-ROOT", s.snap.toks["900302"]);
            // fizzle.from null(JS: from ? from.uid : null)은 없음과 다르다
            var nul = want.Replace("\"from\":7", "\"from\":null");
            var sn = StepJson.ReadStep(nul);
            Assert.True(sn.fx.fizzle.from.IsNull);
            Assert.Equal(nul, Canon.Write(sn));
            // 빈 fx · 빈 목록
            var empty = CanonOf("{\"dur\":450,\"floats\":[],\"logs\":[],\"fx\":{},\"snap\":{\"players\":[],\"units\":{},\"toks\":{}}}");
            Assert.Equal(empty, Canon.Write(StepJson.ReadStep(empty)));
        }

        [Fact]
        public void Step_WritesFromCode()
        {
            // 엔진(Task 8)이 만들 꼴: 정수 · 문자열 대상을 그대로 넣는다
            var s = new Step
            {
                fx = new Fx { act = 7, tgt = "life1", hit = true },
                dur = 380,
                floats = new List<(JsIntStr target, string text, string cls)> { (7, "−3", "dmg"), ("life1", "−2", "dmg big") },
                logs = new List<(string text, string cls)> { ("a", "") },
                snap = new Snap
                {
                    players = new List<SnapPlayer> { new SnapPlayer { field = new List<int?> { 7, null }, life = 3, crystals = new List<string>(), burn = new List<string>(), fell = new List<string>(), reload = 0, bonus = 0 } },
                    units = new OrderedMap<string, UnitTurn>(),
                    toks = new OrderedMap<string, string>(),
                },
            };
            Assert.Equal("{\"dur\":380,\"floats\":[[7,\"−3\",\"dmg\"],[\"life1\",\"−2\",\"dmg big\"]],\"fx\":{\"act\":7,\"hit\":true,\"tgt\":\"life1\"},\"logs\":[[\"a\",\"\"]],"
                + "\"snap\":{\"players\":[{\"bonus\":0,\"burn\":[],\"crystals\":[],\"fell\":[],\"field\":[7,null],\"life\":3,\"reload\":0}],\"toks\":{},\"units\":{}}}", Canon.Write(s));
            JsIntStr a = 7, b = "7";
            Assert.NotEqual(a, b);                 // JS 7 !== "7"
            Assert.Equal("7", b.ToString()); Assert.Equal("7", a.ToString());
            Assert.Equal((JsIntStr)7, a);
            Assert.Throws<ArgumentNullException>(() => JsIntStr.FromString(null));
        }

        [Fact]
        public void StepJson_RejectsUnknownKey()
        {
            var g = GoldenReader.Fights(SmokeFights).First();
            var root = Obj(StrictJson.Parse(g.json));
            Obj(Obj(Arr(root["steps"])[2])["fx"])["zzz"] = 1.0;
            var e = Assert.Throws<DataException>(() => StepJson.ReadSteps(Canon.WriteValue(root)));
            Assert.Equal("fight " + g.id + ": unknown key 'steps[2].fx.zzz'", e.Message);

            var h = CanonOf(HandStep);
            void Unknown(string from, string to, string path)
            {
                var bad = h.Replace(from, to);
                Assert.NotEqual(h, bad);
                var ex = Assert.Throws<DataException>(() => StepJson.ReadStep(bad));
                Assert.Equal("step: unknown key '" + path + "'", ex.Message);
            }
            Unknown("\"dur\":820", "\"dur\":820,\"extra\":1", "extra");
            Unknown("\"keptD\":true", "\"keptD\":true,\"zz\":1", "fx.coin.zz");
            Unknown("\"kept\":true", "\"kept\":true,\"zz\":1", "fx.coin.coinsD[0].zz");
            Unknown("\"label\":\"피해\"", "\"label\":\"피해\",\"zz\":1", "fx.spellCoin.sets[0].zz");
            Unknown("\"from\":7", "\"from\":7,\"zz\":1", "fx.fizzle.zz");
            Unknown("\"w\":9", "\"w\":9,\"zz\":1", "fx.swell.zz");
            Unknown("\"light\":3", "\"light\":3,\"zz\":1", "snap.players[0].zz");
            Unknown("\"toks\":{", "\"zz\":1,\"toks\":{", "snap.zz");
            Unknown("\"wardUsed\":false}", "\"wardUsed\":false,\"zz\":1}", "snap.units.10.zz");
        }

        [Fact]
        public void StepJson_RejectsWrongTypeAndMissingRequired()
        {
            var h = CanonOf(HandStep);
            void Bad(string from, string to, string expect)
            {
                var bad = h.Replace(from, to);
                Assert.NotEqual(h, bad);
                var ex = Assert.Throws<DataException>(() => StepJson.ReadStep(bad));
                Assert.Contains(expect, ex.Message);
            }
            Bad("\"tgt\":\"life1\"", "\"tgt\":true", "'fx.tgt' must be integer or string");
            Bad("\"tgt\":\"life1\"", "\"tgt\":1.5", "'fx.tgt' must be integer or string");
            Bad("\"tgt\":\"life1\"", "\"tgt\":null", "'fx.tgt'");
            Bad("\"dur\":820", "\"dur\":8.5", "'dur' must be integer");
            Bad("[7,\"−3\",\"dmg\"]", "[7,\"−3\"]", "'floats[0]'");
            Bad("[7,\"−3\",\"dmg\"]", "[7,\"−3\",\"dmg\",1]", "'floats[0]'");
            Bad("[7,\"−3\",\"dmg\"]", "[7,\"−3\",null]", "'floats[0][2]' must be string");
            Bad("[\"코인: 앞면\",\"sys\"]", "[\"코인: 앞면\"]", "'logs[0]'");
            Bad("\"from\":7", "\"from\":\"x\"", "'fx.fizzle.from'");
            Bad("\"p\":0.5", "\"p\":\"x\"", "'fx.coin.coinsD[0].p' must be number");
            Bad("\"field\":[7,null,9", "\"field\":[7,\"x\",9", "'snap.players[0].field[1]'");
            Bad("\"900302\":\"TK-U-ROOT\"", "\"900302\":1", "'snap.toks.900302' must be string");
            Bad("\"shatter\":[7,8]", "\"shatter\":[7,\"8\"]", "'fx.shatter[1]'");
            Bad("\"hit\":true", "\"hit\":1", "'fx.hit' must be boolean");
            // 늘 있는 열쇠가 빠지면(값형 — 0 · false로 조용히 바뀌지 않게)
            Bad("\"dur\":820,", "", "missing key 'dur'");
            Bad("\"life\":25,", "", "missing key 'life'");
            Bad("\"keptD\":true,", "", "missing key 'keptD'");
            Bad("\"heads\":true,\"jam\":false,\"p\":1,", "\"jam\":false,\"p\":1,", "missing key 'heads'");
            Bad("\"by\":7,", "", "missing key 'by'");
            Bad("\"bonus\":2,", "", "missing key 'bonus'");
            var e = Assert.Throws<DataException>(() => StepJson.ReadSteps("{\"id\":\"x\"}"));
            Assert.Contains("steps", e.Message);
            Assert.Throws<DataException>(() => StepJson.ReadSteps("[1]"));
            Assert.Throws<DataException>(() => StepJson.ReadSteps("{\"steps\":[1]}"));
        }

        // ---------- fields.json 열쇠 → 전투 기록 모델 필드 ----------

        static readonly Dictionary<string, Type> Roots = new Dictionary<string, Type>
        {
            { "step", typeof(Step) }, { "snap", typeof(Snap) }, { "snapPlayer", typeof(SnapPlayer) }, { "fx", typeof(Fx) },
        };

        [Fact]
        public void CombatRecordModel_CoversAllGoldenKeys()
        {
            var full = Obj(StrictJson.Parse(File.ReadAllText(Golden("fields.json"))));
            var problems = new List<string>();
            int cats = 0, keys = 0;
            var seen = new HashSet<string>();
            foreach (var cat in full)
            {
                var head = cat.Key.Split('.')[0];
                Type owner;
                if (head == "combatPlayer")
                {
                    // 전투 복제 플레이어 = CombatCtx.P의 원소
                    owner = ElemType(typeof(CombatCtx).GetField("P").FieldType);
                    if (cat.Key != "combatPlayer") { problems.Add("unexpected category " + cat.Key); continue; }
                }
                else if (Roots.ContainsKey(head))
                {
                    try { owner = Resolve(cat.Key); }
                    catch (Exception e) { problems.Add(cat.Key + ": " + e.Message); continue; }
                }
                else continue;
                cats++; seen.Add(head);
                var entries = Obj(cat.Value);
                double maxN = entries.Max(kv => (double)Obj(kv.Value)["n"]);
                foreach (var kv in entries)
                {
                    keys++;
                    var info = Obj(kv.Value);
                    var types = Types(info, "types"); var elems = Types(info, "elems");
                    bool optional = (double)info["n"] < maxN;
                    Type ft;
                    var map = MapValueType(owner);
                    if (map != null) ft = map;
                    else
                    {
                        var f = owner.GetField(kv.Key, BindingFlags.Public | BindingFlags.Instance);
                        if (f == null) { problems.Add(cat.Key + "." + kv.Key + ": no field on " + owner.Name); continue; }
                        ft = f.FieldType;
                        if (optional && !CanBeAbsent(ft)) problems.Add(cat.Key + "." + kv.Key + ": sometimes absent but " + Name(ft) + " cannot be absent");
                    }
                    var why = Compatible(ft, types, elems);
                    if (why != null) problems.Add(cat.Key + "." + kv.Key + " " + string.Join("|", types) + ": " + why);
                }
            }
            Assert.True(problems.Count == 0, string.Join("\n", problems));
            Assert.Equal(new[] { "combatPlayer", "fx", "snap", "snapPlayer", "step" }, seen.OrderBy(x => x, StringComparer.Ordinal));
            Assert.True(cats >= 13 && keys >= 80, "checked " + cats + " categories, " + keys + " keys");
            // floats · logs의 원소(fields.json은 안쪽 배열을 적지 않는다 — 큰 묶음을 훑어 본 꼴: [int|str, str, str] · [str, str])
            Assert.Equal(typeof(List<(JsIntStr, string, string)>), typeof(Step).GetField("floats").FieldType);
            Assert.Equal(typeof(List<(string, string)>), typeof(Step).GetField("logs").FieldType);
            // snap.units의 값 = 유닛 t(Task 6의 UnitTurn — fields.json "t"는 StateTests가 본다)
            Assert.Equal(typeof(OrderedMap<string, UnitTurn>), typeof(Snap).GetField("units").FieldType);
            _out.WriteLine("checked " + cats + " categories, " + keys + " keys");
        }

        static List<string> Types(OrderedMap<string, object> o, string k)
        {
            return o.ContainsKey(k) ? Arr(o[k]).Cast<string>().ToList() : new List<string>();
        }

        static Type Resolve(string cat)
        {
            var parts = cat.Split('.');
            var ty = Roots[parts[0]];
            for (int i = 1; i < parts.Length; i++)
            {
                var p = parts[i]; bool arr = p.EndsWith("[]"); var name = arr ? p.Substring(0, p.Length - 2) : p;
                var mv = MapValueType(ty);
                if (mv != null) ty = mv;
                else
                {
                    var f = ty.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                    if (f == null) throw new Exception("no field '" + name + "' on " + ty.Name);
                    ty = f.FieldType;
                }
                ty = Unwrap(ty);
                if (arr) ty = Unwrap(ElemType(ty) ?? throw new Exception(name + " is not a list on the model"));
            }
            return Unwrap(ty);
        }

        static Type Unwrap(Type t)
        {
            if (IsJsNullable(t)) t = t.GetGenericArguments()[0];
            return Nullable.GetUnderlyingType(t) ?? t;
        }
        static bool IsJsNullable(Type t) { return t.IsGenericType && t.GetGenericTypeDefinition() == typeof(JsNullable<>); }
        static bool IsTuple(Type t) { return t.IsValueType && t.IsGenericType && t.FullName.StartsWith("System.ValueTuple`", StringComparison.Ordinal); }
        static Type ElemType(Type t)
        {
            if (t.IsArray) return t.GetElementType();
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return t.GetGenericArguments()[0];
            return null;
        }
        static Type MapValueType(Type t)
        {
            t = Unwrap(t);
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(OrderedMap<,>)) return t.GetGenericArguments()[1];
            return null;
        }
        static bool CanBeAbsent(Type t) { return !t.IsValueType || Nullable.GetUnderlyingType(t) != null || IsJsNullable(t); }
        static string Name(Type t) { return t.IsGenericType ? t.Name + "<" + string.Join(",", t.GetGenericArguments().Select(Name)) + ">" : t.Name; }

        static string Compatible(Type ft, List<string> types, List<string> elems)
        {
            if (types.Contains("null") && !IsJsNullable(ft)) return "has null but field is " + Name(ft) + " (needs JsNullable<>)";
            var inner = Unwrap(ft);
            foreach (var ty in types)
            {
                if (ty == "null") continue;
                if (!Accepts(inner, ty)) return Name(ft) + " cannot hold " + ty;
            }
            if (types.Contains("arr"))
            {
                var et = ElemType(inner);
                foreach (var e in elems)
                {
                    if (e == "null") { if (et.IsValueType && Nullable.GetUnderlyingType(et) == null && !IsJsNullable(et)) return "list " + Name(et) + " cannot hold null"; continue; }
                    if (!Accepts(Unwrap(et), e)) return "list " + Name(et) + " cannot hold " + e;
                }
            }
            return null;
        }

        static bool Accepts(Type t, string ty)
        {
            switch (ty)
            {
                case "int": return t == typeof(int) || t == typeof(long) || t == typeof(double) || t == typeof(JsNumBool) || t == typeof(JsIntStr);
                case "num": return t == typeof(double) || t == typeof(JsNumBool);
                case "bool": return t == typeof(bool) || t == typeof(JsNumBool) || t == typeof(JsBoolStr);
                case "str": return t == typeof(string) || t == typeof(JsBoolStr) || t == typeof(JsIntStr);
                case "arr": return ElemType(t) != null || IsTuple(t);   // 튜플 = 길이가 정해진 JSON 배열(floats · logs의 원소)
                case "obj": return MapValueType(t) != null || (t.IsClass && typeof(ICanon).IsAssignableFrom(t));
                default: return false;
            }
        }

        // ---------- CombatCtx: engine.js가 X에 두는 칸 전부 ----------

        [Fact]
        public void CombatCtx_HasEveryJsCtxField()
        {
            var src = File.ReadAllText(Path.Combine(RepoPaths.Root, "js", "engine.js"));
            // ctx()가 만드는 칸
            var m = Regex.Match(src, @"function ctx\(P, ai, turn, rec, opts\) \{.*?\breturn \{(.*?)\};", RegexOptions.Singleline);
            Assert.True(m.Success, "engine.js ctx() not found");
            var lit = m.Groups[1].Value.Split(',').Select(p => p.Split(':')[0].Trim()).Where(k => Regex.IsMatch(k, "^[A-Za-z_][A-Za-z0-9_]*$")).ToList();
            Assert.Equal(new[] { "P", "ai", "turn", "rec", "floats", "logs", "direct", "broke", "broken", "clashN", "defFix", "over", "rules", "toks", "tokN", "deaths" }, lit);
            // 전투 중에 붙이는 칸(X.<이름>)
            var used = Regex.Matches(src, @"\bX\.([A-Za-z_][A-Za-z0-9_]*)").Select(x => x.Groups[1].Value).Distinct().ToList();
            Assert.True(used.Count >= 40, "X fields " + used.Count);
            var missing = lit.Concat(used).Distinct().Where(k => typeof(CombatCtx).GetField(k, BindingFlags.Public | BindingFlags.Instance) == null).ToList();
            Assert.True(missing.Count == 0, "CombatCtx lacks: " + string.Join(", ", missing));
            // JS 전역(RNG · CARDS · RULES)은 인스턴스 칸으로
            Assert.Equal(typeof(Func<double>), typeof(CombatCtx).GetField("RNG").FieldType);
            Assert.Equal(typeof(GameData), typeof(CombatCtx).GetField("D").FieldType);
            // 기록은 Step 모델과 같은 꼴(recPush가 그대로 옮긴다)
            Assert.Equal(typeof(List<Step>), typeof(CombatCtx).GetField("rec").FieldType);
            Assert.Equal(typeof(Step).GetField("floats").FieldType, typeof(CombatCtx).GetField("floats").FieldType);
            Assert.Equal(typeof(Step).GetField("logs").FieldType, typeof(CombatCtx).GetField("logs").FieldType);
            Assert.Equal(typeof(Step).GetField("logs").FieldType, typeof(CombatCtx).GetField("deaths").FieldType);
            Assert.Equal(typeof(Snap).GetField("toks").FieldType, typeof(CombatCtx).GetField("toks").FieldType);
            Assert.Equal(typeof(Player), ElemType(typeof(CombatCtx).GetField("P").FieldType));
            // 정적 가변 상태 없음
            Assert.DoesNotContain(typeof(CombatCtx).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic), f => !f.IsInitOnly && !f.IsLiteral);
        }

        // R24: engine.js가 유닛 턴 상태(it.t)에 쓰는 열쇠는 모두 UnitTurn 필드여야 한다(아니면 기록 snap.units가 어긋난다).
        //   - `<무엇>.t.<열쇠> =` · `+=` · `-=` · `||=` · `++` · `--` 쓰기
        //   - `t.<열쇠> =` (앞에 . 이나 이름 글자가 없는 t): 줄 319의 `const t = units[uid]`(유닛 t) 쓰기와 주석 속 설명
        //     (181 t.shield · 1747 t.sac · 2637 t.blood · 2802 t.cursed · 2906 t.mind) — 모두 t 열쇠라 허용 목록이 필요 없다
        //   - resetTurn의 `it.t = { … }` 열쇠
        //   - `t[k]` 쓰기(동적 열쇠 — 900 · 1196 · 1509 · 1944 · 1947 · 3004 · 319)는 a · d · h · ward · thorns 뿐이라 여기서 보지 않는다
        // 허용 목록(t 필드가 아닌데 위 꼴에 걸리는 열쇠): 없음(2026-12-03 기준 커밋).
        static readonly string[] TWriteAllow = { };

        [Fact]
        public void UnitTurn_HasEveryEngineTKey()
        {
            var src = File.ReadAllText(Path.Combine(RepoPaths.Root, "js", "engine.js"));
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(src, @"\.t\.([A-Za-z_]\w*)\s*(?:=(?!=)|\+=|-=|\*=|/=|\|\|=|&&=|\?\?=|\+\+|--)")) keys.Add(m.Groups[1].Value);
            int dotted = keys.Count;
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(src, @"(?<![.\w$])t\.([A-Za-z_]\w*)\s*(?:=(?!=)|\+=|-=|\|\|=|\+\+|--)")) keys.Add(m.Groups[1].Value);
            var lit = Regex.Match(src, @"\bit\.t = \{(.*?)\};", RegexOptions.Singleline);
            Assert.True(lit.Success, "resetTurn it.t = { … } not found");
            // 주석 · 괄호(함수 인자) · 안쪽 { } 를 지우고 쉼표로 가른다
            var body = Regex.Replace(lit.Groups[1].Value, @"//[^\n]*", "");
            body = Regex.Replace(body, @"\([^()]*\)", "");
            body = Regex.Replace(body, @"\{[^{}]*\}", "0");
            var litKeys = body.Split(',').Select(p => p.Split(':')[0].Trim()).ToList();
            Assert.Equal(22, litKeys.Count);
            Assert.All(litKeys, k => Assert.Matches("^[A-Za-z_][A-Za-z0-9_]*$", k));
            foreach (var k in litKeys) keys.Add(k);
            Assert.True(dotted >= 50, ".t.<key> writes " + dotted);
            // R24 열쇠가 정말 잡히는가
            foreach (var k in new[] { "soul", "bombAt", "rootNow", "sacTo", "a2Mar", "bloodGone", "pierce", "keep" }) Assert.Contains(k, keys);
            var missing = keys.Where(k => Array.IndexOf(TWriteAllow, k) < 0 && typeof(UnitTurn).GetField(k, BindingFlags.Public | BindingFlags.Instance) == null).OrderBy(k => k, StringComparer.Ordinal).ToList();
            Assert.True(missing.Count == 0, "UnitTurn lacks: " + string.Join(", ", missing));
            // 새 열쇠는 없을 때 canon에서 빠지고, 있으면 쓰이고, 다시 읽힌다
            var t = new UnitTurn { coins = new List<CoinState>(), keep = new Keep(), rb = new Stats(), cb = new Stats(), floor = new Floor(), thornsP = new List<int>(), wardP = new List<int>(), sroll = JsNullable<SRoll>.Null };
            var bare = Canon.Write(t);
            foreach (var k in new[] { "soul", "bombAt", "rootNow", "sacTo", "a2Mar", "bloodGone", "pierce" }) Assert.DoesNotContain("\"" + k + "\"", bare);
            t.soul = 1; t.sacTo = 0; t.bombAt = true; t.rootNow = true; t.a2Mar = true; t.bloodGone = true; t.pierce = true;
            var full = Canon.Write(t);
            foreach (var k in new[] { "soul", "bombAt", "rootNow", "sacTo", "a2Mar", "bloodGone", "pierce" }) Assert.Contains("\"" + k + "\":", full);
            Assert.Equal(full, Canon.Write(t.Clone()));
        }

        // ---------- ParityRun ----------

        // run은 답(steps · after)을 뺀 줄을 받는다(R26) — 시험의 run은 id로 원래 줄을 찾아 답을 돌려준다
        static readonly Lazy<Dictionary<string, string>> SmokeById = new Lazy<Dictionary<string, string>>(
            () => GoldenReader.Fights(SmokeFights).ToDictionary(g => g.id, g => g.json, StringComparer.Ordinal));
        static string Full(string question) { return SmokeById.Value[(string)Obj(StrictJson.Parse(question))["id"]]; }
        static IReadOnlyList<Step> Echo(string line) { return StepJson.ReadSteps(Full(line)); }
        static HashSet<string> AllTags() { return new HashSet<string>(GoldenReader.Fights(SmokeFights).SelectMany(g => g.tags)); }

        [Fact]
        public void ParityRun_SkipsLinesWithUnportedTags()
        {
            int ran = 0;
            var r = ParityRun.Fights(SmokeFights, line => { ran++; return Echo(line); }, new HashSet<string>());
            Assert.Equal(100, r.total); Assert.Equal(100, r.skipped); Assert.Equal(0, r.passed); Assert.Equal(0, r.failedCount);
            Assert.Equal(0, ran);
            // vanilla만 옮겼으면 vanilla 줄만 돈다
            r = ParityRun.Fights(SmokeFights, line => { ran++; return Echo(line); }, new HashSet<string> { "vanilla" });
            int vanilla = GoldenReader.Fights(SmokeFights).Count(g => g.tags.All(t => t == "vanilla"));
            Assert.True(vanilla > 0);
            Assert.Equal(vanilla, ran); Assert.Equal(vanilla, r.passed); Assert.Equal(100 - vanilla, r.skipped);
            // 열쇠 하나라도 빠지면 건너뛴다
            var all = AllTags();
            var one = GoldenReader.Fights(SmokeFights).First(g => g.tags.Count > 1);
            all.Remove(one.tags[0]);
            r = ParityRun.Fights(SmokeFights, Echo, all);
            Assert.True(r.skipped >= 1);
            Assert.Equal(100, r.total);
            Assert.Equal(r.total, r.skipped + r.passed + r.failedCount);
            // 기본은 ParityFeatures.Ported
            int want = GoldenReader.Fights(SmokeFights).Count(g => !g.tags.All(ParityFeatures.Ported.Contains));
            Assert.Equal(want, ParityRun.Fights(SmokeFights, Echo).skipped);
        }

        [Fact]
        public void ParityRun_PassesEchoRun()
        {
            var r = ParityRun.Fights(SmokeFights, Echo, AllTags());
            Assert.True(r.failedCount == 0, r.ToString());
            Assert.Equal(100, r.total); Assert.Equal(100, r.passed); Assert.Equal(0, r.skipped);
            var text = r.ToString();
            Assert.Contains(GoldenReader.Dir, text);
            Assert.Contains(GoldenReader.Source, text);
            Assert.Contains("passed 100", text);
            _out.WriteLine(text);
        }

        [Fact]
        public void ParityRun_CountsThrowingRunAsFailure()
        {
            var r = ParityRun.Fights(SmokeFights, line => throw new InvalidOperationException("boom"), AllTags());
            Assert.Equal(100, r.total); Assert.Equal(0, r.passed); Assert.Equal(100, r.failedCount);
            Assert.Equal(20, r.failed.Count);   // 찍을 것은 앞의 20개만, 수는 모두
            var d = r.failed[0].d;
            Assert.Equal("vanilla-0000", r.failed[0].id);
            Assert.Equal(-1, d.step);
            Assert.StartsWith("System.InvalidOperationException: boom", d.actual);
            Assert.Contains("ParityKitTests", d.actual);   // 맨 위 틀
            Assert.Contains("failed 100", r.ToString());
            Assert.Contains("80 more", r.ToString());
            // null을 돌려줘도 실패(멈추지 않는다)
            r = ParityRun.Fights(SmokeFights, line => null, AllTags());
            Assert.Equal(100, r.failedCount);
            // 일부만 던지면 나머지는 그대로 센다
            r = ParityRun.Fights(SmokeFights, line => line.Contains("\"set\":\"card\"") ? throw new Exception("x") : Echo(line), AllTags());
            Assert.Equal(50, r.failedCount); Assert.Equal(50, r.passed);
        }

        [Fact]
        public void ParityRun_ReportsFirstDivergence()
        {
            var r = ParityRun.Fights(SmokeFights, line =>
            {
                var s = StepJson.ReadSteps(Full(line));
                if (s.Count > 3) s[3].snap.players[1].life += 1;
                return s;
            }, AllTags());
            int longer = GoldenReader.Fights(SmokeFights).Count(g => StepJson.ReadSteps(g.json).Count > 3);
            Assert.Equal(longer, r.failedCount);
            Assert.Equal(100 - longer, r.passed);
            Assert.All(r.failed, f => { Assert.Equal(3, f.d.step); Assert.Equal("steps[3].snap.players[1].life", f.d.path); });
            Assert.Contains("steps[3].snap.players[1].life", r.ToString());
            // 걸음이 모자라면
            r = ParityRun.Fights(SmokeFights, line => StepJson.ReadSteps(Full(line)).Take(1).ToList(), AllTags());
            Assert.All(r.failed, f => { Assert.Equal(1, f.d.step); Assert.Equal("<none>", f.d.actual); });
        }

        [Fact]
        public void ParityRun_ComparesAfterToo()
        {
            var tags = AllTags();
            var r = ParityRun.FightsWithAfter(SmokeFights, line => new FightOut { steps = Echo(line), after = StepJson.ReadAfter(Full(line)) }, tags);
            Assert.True(r.failedCount == 0, r.ToString());
            Assert.Equal(100, r.passed);
            // 걸음이 같아도 전투 뒤 플레이어가 다르면 실패
            r = ParityRun.FightsWithAfter(SmokeFights, line =>
            {
                var a = StepJson.ReadAfter(Full(line));
                a[0].burn.Add("X");
                return new FightOut { steps = Echo(line), after = a };
            }, tags);
            Assert.Equal(100, r.failedCount);
            var f0 = r.failed[0];
            Assert.Equal(StepJson.ReadSteps(GoldenReader.Fights(SmokeFights).First().json).Count, f0.d.step);
            Assert.StartsWith("after[0].burn[", f0.d.path);
            Assert.Equal("<none>", f0.d.expected); Assert.Equal("\"X\"", f0.d.actual);
            // 걸음이 먼저 다르면 걸음을
            r = ParityRun.FightsWithAfter(SmokeFights, line =>
            {
                var s = StepJson.ReadSteps(Full(line)); s[0].dur += 1;
                return new FightOut { steps = s, after = StepJson.ReadAfter(Full(line)) };
            }, tags);
            Assert.All(r.failed, f => Assert.Equal("steps[0].dur", f.d.path));
        }

        // pick: ported 줄 가운데 고른 줄만 돌고, 나머지는 skipped
        [Fact]
        public void ParityRun_PickNarrowsLines()
        {
            var tags = AllTags();
            Func<string, FightOut> echo = line => new FightOut { steps = Echo(line), after = StepJson.ReadAfter(Full(line)) };
            int ran = 0;
            var r = ParityRun.FightsWithAfter(SmokeFights, line => { ran++; return echo(line); }, tags, t => t.Contains("vanilla"));
            int vanilla = GoldenReader.Fights(SmokeFights).Count(g => g.tags.Contains("vanilla"));
            Assert.True(vanilla > 0 && vanilla < 100);
            Assert.Equal(vanilla, ran); Assert.Equal(vanilla, r.passed); Assert.Equal(100 - vanilla, r.skipped); Assert.Equal(100, r.total);
            // ported가 먼저: 고른 줄이라도 ported에 없는 열쇠가 있으면 건너뛴다
            r = ParityRun.FightsWithAfter(SmokeFights, echo, new HashSet<string>(), t => true);
            Assert.Equal(100, r.skipped); Assert.Equal(0, r.passed);
            // pick 없음 = 모두
            Assert.Equal(100, ParityRun.FightsWithAfter(SmokeFights, echo, tags).passed);
            // gated: false = ported를 보지 않는다(짠 전투) — 빈 ported여도 모두 돌고, pick은 그대로 고른다
            r = ParityRun.FightsWithAfter(SmokeFights, echo, new HashSet<string>(), null, gated: false);
            Assert.Equal(100, r.passed); Assert.Equal(0, r.skipped);
            r = ParityRun.FightsWithAfter(SmokeFights, echo, new HashSet<string>(), t => t.Contains("vanilla"), gated: false);
            Assert.Equal(vanilla, r.passed); Assert.Equal(100 - vanilla, r.skipped);
        }

        [Fact]
        public void ParityRun_HidesAnswersFromRun()
        {
            var seen = new List<string>();
            ParityRun.FightsWithAfter(SmokeFights, line => { seen.Add(line); return null; }, AllTags());
            ParityRun.Fights(SmokeFights, line => { seen.Add(line); return null; }, AllTags());
            Assert.Equal(200, seen.Count);
            foreach (var q in seen)
            {
                var o = Obj(StrictJson.Parse(q));
                Assert.False(o.ContainsKey("steps")); Assert.False(o.ContainsKey("after"));
                // 물음 열쇠는 그대로(원래 줄의 차례 · 값)
                var full = Obj(StrictJson.Parse(Full(q)));
                foreach (var k in new[] { "ai", "id", "seed", "set", "sides", "tags", "turn" })
                    Assert.Equal(Canon.WriteValue(full[k]), Canon.WriteValue(o[k]));
                Assert.Equal(full.Count - 2, o.Count);
                Assert.Equal(q, Canon.WriteValue(o));
            }
        }

        // ---------- 큰 묶음 전체(ETHERION_GOLDEN=tools/oracle/golden — 없으면 건너뜀, R36) ----------

        [FullGoldenFact]
        public void Step_RoundTrip_FullGolden()
        {
            int fights = 0, matches = 0, steps = 0;
            foreach (var g in GoldenReader.Fights(GoldenReader.PathOf("fights.jsonl.gz")))
            {
                fights++;
                var root = Obj(StrictJson.Parse(g.json));
                Assert.True(g.json == Canon.WriteValue(root), g.id + ": generic canon differs");
                var want = Arr(root["steps"]).Select(Canon.WriteValue).ToList();
                var got = StepJson.ReadSteps(g.json);
                Assert.Equal(want.Count, got.Count);
                for (int i = 0; i < want.Count; i++, steps++)
                {
                    var c = Canon.Write(got[i]);
                    if (c != want[i]) Assert.Fail(g.id + " step " + i + ": " + CanonTests.FirstDiff(want[i], c));
                }
                var after = Canon.WriteValue(root["after"]);
                Assert.Equal(after, Canon.WriteValue(StepJson.ReadAfter(g.json)));
            }
            foreach (var g in GoldenReader.Matches(GoldenReader.PathOf("matches.jsonl.gz")))
            {
                matches++;
                var root = Obj(StrictJson.Parse(g.json));
                foreach (var ev in Arr(root["timeline"]))
                {
                    var e = Obj(ev);
                    if ((string)e["t"] != "combat") continue;
                    var want = Arr(e["steps"]).Select(Canon.WriteValue).ToList();
                    var got = StepJson.ReadSteps(Canon.WriteValue(e));
                    Assert.Equal(want.Count, got.Count);
                    for (int i = 0; i < want.Count; i++, steps++)
                    {
                        var c = Canon.Write(got[i]);
                        if (c != want[i]) Assert.Fail(g.id + " step " + i + ": " + CanonTests.FirstDiff(want[i], c));
                    }
                }
            }
            _out.WriteLine(GoldenReader.Dir + " (" + GoldenReader.Source + "): fights " + fights + " · matches " + matches + " · steps " + steps);
            Assert.True(fights > 0 && matches > 0);
        }

        // R10: 덮개를 C#이 둔 판에서 다시 센다(Coverage) — 그 셈이 기록기(record.js playMatch)의 셈과 같은지 smoke로 본다.
        //   smoke의 coverage.json은 record.js all --smoke가 smoke matches(20판, 덮개 채우기 없음)에서 센 것 — cards(활성 카드)와 ops(SPELL_OPS) 모두 수까지 같아야 한다.
        //   ETHERION_GOLDEN과 상관없이 늘 smoke(큰 묶음의 셈은 도구 parity가 같은 Coverage.DiffRecorder로 견준다).
        //   pin 하나만 범위로 견준다(g1Crouch 안의 SPELL_OPS.pin — Coverage.DiffRecorder)
        [Fact]
        public void Coverage_Recount_SameAsRecorder_Smoke()
        {
            var D = TestData.Load();
            var smoke = Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "smoke");
            var cov = new Coverage();
            int n = 0;
            foreach (var gl in GoldenReader.Matches(Path.Combine(smoke, "matches.jsonl.gz")))
            {
                var one = new Coverage();
                GoldenPlay.Play(D, GoldenMatch.Read(gl.json), GoldenPlay.Computer, one);
                cov.Add(one); n++;
            }
            Assert.Equal(20, n);
            var diff = cov.DiffRecorder(D, File.ReadAllText(Path.Combine(smoke, "coverage.json")));
            _out.WriteLine("smoke: cards " + Coverage.ActiveCards(D).Count(cov.cards.ContainsKey) + " / " + Coverage.ActiveCards(D).Count + " · ops " + Coverage.ReachableOps(D).Count(cov.ops.ContainsKey) + " / " + Coverage.ReachableOps(D).Count);
            Assert.True(diff.Count == 0, string.Join("\n", diff));
            Assert.Contains(cov.cards, kv => D.CARDS[kv.Key].type == "hand");   // 계략 마법(castHand)도 셌다
        }
    }
}
