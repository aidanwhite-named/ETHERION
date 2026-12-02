using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Core.Tests.ParityKit;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    // 기록기 fight()(tools/oracle/record.js 251-259 · tools/goblin/test.js)와 같은 순서로 전투 하나를 돈다:
    //   정답의 sides를 복사 → 전장 유닛마다 resetTurn(atk 없음) → ctx(P, ai, turn, [], { seed }) → runCombatCore → resetRng.
    //   기록기는 전투마다 새 JS 맥락이라 CRULES = {}(setCombatRules를 부르지 않음) · IM_KEPT도 비어 있다.
    public static class FightCase
    {
        public static List<Step> Run(GameData D, string json) { return (List<Step>)RunWithAfter(D, json).steps; }

        public static FightOut RunWithAfter(GameData D, string json)
        {
            var root = (OrderedMap<string, object>)TestJson.Parse(json);
            var P = StepJson.ReadSides(json).ToArray();
            int ai = Num(root, "ai"), turn = Num(root, "turn");
            double seed = (double)root["seed"];
            var crules = new MatchRules();
            foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) Engine.ResetTurn(D, it, false, crules);
            var X = Engine.Ctx(D, P, ai, turn, new List<Step>(), new CtxOpts { seed = seed, crules = crules });
            Engine.RunCombatCore(X);
            Engine.ResetRng(X);
            return new FightOut { steps = X.rec, after = X.P };
        }

        static int Num(OrderedMap<string, object> o, string k)
        {
            var v = (double)o[k];
            if (v != Math.Floor(v)) throw new InvalidDataException(k + " is not an integer");
            return JsMath.ToInt32(v);
        }
    }

    public class FightParityTests
    {
        readonly ITestOutputHelper _out;
        public FightParityTests(ITestOutputHelper output) { _out = output; }

        static string SmokeFights { get { return Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "smoke", "fights.jsonl.gz"); } }

        // 짠 전투(tools/oracle/crafted.js가 golden/crafted/specs.json을 기준 JS로 기록) — ETHERION_GOLDEN과 상관없이 늘 이 파일
        static string CraftedFights { get { return Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "crafted", "fights.jsonl.gz"); } }

        Report RunAll(string file, Func<IReadOnlyList<string>, bool> pick = null, bool gated = true)
        {
            var D = TestData.Load();
            var sw = Stopwatch.StartNew();
            var r = ParityRun.FightsWithAfter(file, line => FightCase.RunWithAfter(D, line), null, pick, gated);
            sw.Stop();
            _out.WriteLine(r + "\nruntime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            return r;
        }

        static string Why(Report r)
        {
            var head = r.failed.Count > 0 ? "first divergence: " + r.failed[0].id + " @ " + r.failed[0].d.path + "\n" : "";
            return head + r;
        }

        // Task 8 바탕: 정답 묶음(GoldenReader.Dir — 큰 묶음이 있으면 그것, 없으면 smoke)에서 tags가 모두 Ported인 전투
        [Fact]
        public void Fights_Core_MatchGolden()
        {
            var r = RunAll(GoldenReader.PathOf("fights.jsonl.gz"));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // Task 9 마법 등록부 · 소환(engine.js 864–1343): tags가 모두 Ported이고 이 Task의 op 열쇠(ParityFeatures.SpellOps)가 하나라도 든 전투
        [Fact]
        public void Fights_SpellOps_MatchGolden()
        {
            var r = RunAll(GoldenReader.PathOf("fights.jsonl.gz"), tags => tags.Any(ParityFeatures.SpellOps.Contains));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // Task 10 유니크 강화 능력(engine.js 1344–1663): tags가 모두 Ported이고 이 Task의 u:<유니크> 열쇠(ParityFeatures.Uniques)가 하나라도 든 전투
        [Fact]
        public void Fights_Uniques_MatchGolden()
        {
            var r = RunAll(GoldenReader.PathOf("fights.jsonl.gz"), tags => tags.Any(ParityFeatures.Uniques.Contains));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // Task 11 깃발 갈래 ①(engine.js 1664–2230): tags가 모두 Ported이고 이 Task의 열쇠(ParityFeatures.FlagsA)가 하나라도 든 전투
        [Fact]
        public void Fights_FlagsA_MatchGolden()
        {
            var r = RunAll(GoldenReader.PathOf("fights.jsonl.gz"), tags => tags.Any(ParityFeatures.FlagsA.Contains));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // Task 12 깃발 갈래 ②(engine.js 2231–3048 + d0Swap): tags가 모두 Ported이고 이 Task의 열쇠(ParityFeatures.FlagsB)가 하나라도 든 전투
        [Fact]
        public void Fights_FlagsB_MatchGolden()
        {
            var r = RunAll(GoldenReader.PathOf("fights.jsonl.gz"), tags => tags.Any(ParityFeatures.FlagsB.Contains));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // Task 12 끝: 정답 묶음(GoldenReader.Dir)의 모든 전투 — vanilla · card · mixed 모두. tags가 모두 Ported여야 돌므로
        //   건너뜀 0 = Ported가 정답 묶음에 나온 열쇠 전부를 덮는다는 뜻이다.
        [Fact]
        public void Fights_All_MatchGolden()
        {
            var r = RunAll(GoldenReader.PathOf("fights.jsonl.gz"));
            Assert.True(r.total >= 1, Why(r));
            Assert.True(r.skipped == 0, Why(r));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed == r.total, Why(r));
        }

        // 짠 전투: 무작위 정답 묶음에 나올 수 없는 갈래(지난 턴에서 넘어온 keep · 드문 짝) — Ported 문 없이 모든 줄을 돈다.
        //   줄마다 그때까지 옮긴 코드만 쓰게 짰다. Task 10: 유니크 14개 · Task 11: 깃발 갈래 ① 5개 · Task 12: 깃발 갈래 ② 12개(specs.json의 task · why). 뒤 Task가 줄을 더하면 수를 고친다.
        [Fact]
        public void Fights_Crafted_MatchGolden()
        {
            var r = RunAll(CraftedFights, gated: false);
            Assert.True(r.total == 31, Why(r));
            Assert.True(r.skipped == 0, Why(r));
            Assert.True(r.failedCount == 0, Why(r));
        }

        // Task 12 끝: 커밋된 smoke 묶음의 모든 전투 — 큰 묶음이 없는 곳에서도 건너뜀 0 · 어긋남 0
        [Fact]
        public void Fights_All_MatchSmoke()
        {
            var r = RunAll(SmokeFights);
            Assert.True(r.total >= 1, Why(r));
            Assert.True(r.skipped == 0, Why(r));
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed == r.total, Why(r));
        }

        // 커밋된 smoke 묶음(언제나 있음) — 큰 묶음이 없는 곳에서도 바탕이 돈다
        [Fact]
        public void Fights_Core_MatchSmoke()
        {
            var r = RunAll(SmokeFights);
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // CardFns가 글 앞머리로 보는 ON_EQUIP_KW가 데이터의 정규식과 같다
        [Fact]
        public void CardFns_OnEquipMatchesData()
        {
            var D = TestData.Load();
            Assert.Equal("^\\[생명 \\+", D.KW.ON_EQUIP_KW.Source);
            Assert.Equal("", D.KW.ON_EQUIP_KW.Flags);
            Assert.Equal("[생명 +", CardFns.OnEquipPrefix);
        }
    }
}
