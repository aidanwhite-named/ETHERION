using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Parity;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Basics
{
    // Task 12 지적: 엔진은 카드 데이터에 없는 op 꼴을 만나면 전투 중에 InvalidOperationException("…data shape not in card data")으로 멈춘다
    //   (JS는 그 꼴을 조용히 다르게 셈한다 — 글 op.x를 이어 붙이거나 목록 op.st를 열쇠 글로 바꾼다).
    //   그 꼴이 그 op를 쓰는 어느 카드에도 없음을 여기서 본다 — 데이터가 바뀌면 전투가 아니라 시험에서 걸린다.
    public class DataShapeTests
    {
        readonly ITestOutputHelper _out;
        public DataShapeTests(ITestOutputHelper output) { _out = output; }

        static string EngineDir { get { return Path.Combine(RepoPaths.Root, "unity", "Packages", "com.etherion.core", "Runtime", "Engine"); } }

        // 엔진 소스에서 막개를 부르는 op 이름: OpXNum(op, <JS 줄>, "<op>") 꼴. 손으로 적지 않고 읽는다 — 새로 부르는 곳이 생기면 저절로 들어온다
        static SortedSet<string> GuardedOps(string guard)
        {
            var r = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var f in Directory.GetFiles(EngineDir, "*.cs"))
                foreach (Match m in Regex.Matches(File.ReadAllText(f), guard + @"\(op,\s*(?:""\w+"",\s*)?\d+,\s*""(\w+)""\)"))
                    r.Add(m.Groups[1].Value);
            return r;
        }

        // 막는 꼴 하나: 이름 · 어느 op · 그 op에서 막히는 꼴인가
        sealed class Shape
        {
            public string guard; public ISet<string> ops; public Func<OpDef, bool> rejected;
        }

        static IEnumerable<CardDef> Cards(GameData D) { foreach (var kv in D.CARDS) yield return kv.Value; }

        static List<Shape> Shapes(GameData D)
        {
            // CoinX(Engine.Hurt.cs — engine.js:392): castSpellCore가 SPELL_OPS도 copy도 아닌 op마다 부른다(Engine.Cast.cs: CoinX(X, op, fc))
            var coinOps = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var c in Cards(D))
                if (c.ops != null && c.type != "hand")                       // 손 카드(type hand)의 ops는 HAND_OPS가 맡는다 — castSpell을 지나지 않는다
                    foreach (var op in c.ops)
                        if (!Engine.SPELL_OPS.ContainsKey(op.op) && op.op != "copy") coinOps.Add(op.op);
            return new List<Shape>
            {
                new Shape { guard = "OpXNum — string op.x", ops = GuardedOps("OpXNum"), rejected = op => op.Has("x") && op.x.IsString },
                new Shape { guard = "OpXKey — op.x is not a stat key", ops = GuardedOps("OpXKey"), rejected = op => !op.Has("x") || !op.x.IsString },
                new Shape { guard = "StKey — op.st is a list", ops = GuardedOps("StKey"), rejected = op => op.st != null && op.st.IsList },
                new Shape { guard = "CoinX — string op.x", ops = coinOps, rejected = op => op.Has("x") && op.x.IsString },
            };
        }

        static List<string> Rejected(GameData D, List<Shape> shapes, Action<string> log)
        {
            var bad = new List<string>();
            foreach (var s in shapes)
                foreach (var name in s.ops)
                {
                    int users = 0;
                    foreach (var c in Cards(D))
                    {
                        if (c.ops == null) continue;
                        if (s.guard.StartsWith("CoinX") && c.type == "hand") continue;
                        foreach (var op in c.ops)
                        {
                            if (op.op != name) continue;
                            users++;
                            if (s.rejected(op)) bad.Add(s.guard + ": " + c.id + " op " + name);
                        }
                    }
                    log?.Invoke(s.guard + " · " + name + ": " + users + " op(s)");
                }
            return bad;
        }

        [Fact]
        public void Data_RejectedOpShapesAbsent()
        {
            var D = TestData.Load();
            var shapes = Shapes(D);
            // 막개를 부르는 op를 소스에서 실제로 읽었다(빈 목록이면 이 시험은 아무것도 보지 않는다)
            Assert.Equal(new[] { "blast", "drain", "multi", "volley" }, shapes[0].ops);
            Assert.Equal(new[] { "swapSt" }, shapes[1].ops);
            Assert.Equal(new[] { "xchg" }, shapes[2].ops);
            Assert.Contains("dmg", shapes[3].ops);
            var bad = Rejected(D, shapes, _out.WriteLine);
            Assert.True(bad.Count == 0, bad.Count + " card op(s) have a shape the engine rejects mid-combat:\n" + string.Join("\n", bad));
        }

        // 검사가 실제로 잡는다: 막히는 꼴을 카드 데이터에 넣으면 그 카드 · op 하나만 걸린다(막개마다 하나씩)
        [Fact]
        public void Data_RejectedOpShapes_Detected()
        {
            var D = TestData.Load();
            var cases = new[]
            {
                (op: "multi", key: "x", val: (JToken)"a", guard: "OpXNum"),
                (op: "swapSt", key: "x", val: (JToken)1, guard: "OpXKey"),
                (op: "xchg", key: "st", val: (JToken)new JArray("a", "h"), guard: "StKey"),
                (op: "dmg", key: "x", val: (JToken)"2", guard: "CoinX"),
            };
            foreach (var cs in cases)
            {
                var id = Cards(D).First(c => c.ops != null && c.type != "hand" && c.ops.Any(o => o.op == cs.op)).id;
                var G = GameData.Load(PutInOp(id, cs.op, cs.key, cs.val));
                var bad = Rejected(G, Shapes(G), null);
                Assert.True(bad.Count == 1 && bad[0].StartsWith(cs.guard) && bad[0].EndsWith(": " + id + " op " + cs.op), cs.op + ": " + string.Join(" | ", bad));
            }
        }

        // id 카드가 든 cards/*.json에서 그 카드의 첫 op(이름 op)의 key를 val로 바꿔(없으면 넣어) 읽게 하는 readFile
        static Func<string, string> PutInOp(string id, string op, string key, JToken val)
        {
            var rel = Directory.GetFiles(Path.Combine(TestData.DataDir, "cards"), "*.json").Select(f => "cards/" + Path.GetFileName(f))
                .First(r => JObject.Parse(TestData.Read(r))[id] != null);
            return TestData.Override(rel, s =>
            {
                var o = JObject.Parse(s);
                var t = (JObject)((JArray)o[id]["ops"]).First(x => (string)x["op"] == op);
                t[key] = val.DeepClone();
                return o.ToString(Formatting.None);
            });
        }
    }
}
