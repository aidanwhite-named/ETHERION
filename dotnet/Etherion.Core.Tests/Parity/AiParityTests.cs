using System;
using System.Collections.Generic;
using System.Diagnostics;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Core.Tests.ParityKit;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    // 컴퓨터 판(정답 묶음 matches의 set botnormal · normal · hard)을 C#으로 두어 사건마다 견준다
    public class AiParityTests
    {
        readonly ITestOutputHelper _out;
        public AiParityTests(ITestOutputHelper output) { _out = output; }

        static string MatchesFile { get { return GoldenReader.PathOf("matches.jsonl.gz"); } }

        // 컴퓨터 쪽 수: '보통'만(어려움은 Task 15) — 다른 값이면 그 판의 실패
        static IMoveSource Normal(SideCfg s)
        {
            var ai = s.ai.HasValue && !string.IsNullOrEmpty(s.ai.Value) ? s.ai.Value : "normal";   // mkPlayer(78) cfg.ai || "normal"
            if (ai != "normal") throw new InvalidOperationException("computer '" + ai + "' is not ported here");
            return new AiNormal();
        }

        // set botnormal(0번 = 사람 쪽 봇 · 1번 = 보통) · normal(둘 다 보통): 멀리건 · 준비를 마친 판(ai 사건) · 전투 · 끝이 정답과 같다
        [Fact]
        public void Matches_Normal_MatchGolden()
        {
            var sw = Stopwatch.StartNew();
            var rs = GoldenPlay.Run(TestData.Load(), MatchesFile, new[] { "botnormal", "normal" }, g => true, (D, g) => GoldenPlay.Play(D, g, Normal));
            sw.Stop();
            foreach (var r in rs) _out.WriteLine(r.ToString());
            _out.WriteLine("runtime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            foreach (var r in rs)
            {
                Assert.True(r.failedCount == 0, GoldenPlay.Why(r));
                Assert.True(r.passed >= 1, GoldenPlay.Why(r));
            }
        }

        // bestHost(711–718)의 세트 아이템 갈래 — 세트 아이템(I4-2, 레벨 2 이하 유닛에게)은 정답 묶음의 컴퓨터 덱에 없어 코드에서 읽은 경우로
        [Fact]
        public void BestHost_SetItem_LowestLevelUpTo2()
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "B1", cards = new OrderedMap<string, int> { ["B1-02"] = 30 }, isAI = true, ai = JsNullable<string>.Of("normal") };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 1, verify = true, p0 = side, p1 = side.Clone() });
            var p = m.players[0];
            var c = D.CARDS["I4-2"];
            Assert.NotNull(c.item.set);
            Func<string, CardInst> U = id => MatchFlow.MkInst(m, id);
            var lv2a = U("B1-08"); var lv1 = U("B1-02"); var lv2b = U("B1-10");
            p.field = new List<CardInst> { U("B1-13"), lv2a, lv1, lv2b, null };   // 레벨 3 · 2 · 1 · 2

            var h = AiNormal.BestHost(m, p, c);
            Assert.True(h.HasValue);
            Assert.Same(lv1, h.Value.it); Assert.Equal(2, h.Value.s);           // 레벨 2 이하 가운데 가장 낮은 유닛

            lv1.item = JsNullable<ItemInst>.Of(new ItemInst { id = "I4-2" });     // 아이템이 있는 유닛은 받지 못한다(equipHosts 113)
            h = AiNormal.BestHost(m, p, c);
            Assert.Same(lv2a, h.Value.it); Assert.Equal(1, h.Value.s);          // 같은 레벨이면 앞 칸(안정 정렬)

            p.field = new List<CardInst> { U("B1-13"), U("B1-16"), null, null, null };
            Assert.Null(AiNormal.BestHost(m, p, c));                             // 레벨 2 이하가 없으면 null(… || null)
        }

        // aiPrep의 유닛 유지비 거름 — game.js 803 `if (c.up && upkeepOf(p) + c.up > etherTotal(p) - p.reload - 1) continue;`.
        //   정답 판(큰 묶음 앞 1000판 계측)이 닿지 않아 손으로 짠 판으로. 에테르 총량 5(결정 5 · essence 0 · bonusNow 0),
        //   전장에 지난 턴(2) 나온 A1-21(유지비 1 → upkeepOf 1), 핸드에 A1-21(레벨 4 · 유지비 1).
        //   거름: 1 + 1 > 5 − reload − 1 ⇔ reload ≥ 3. reloadNow는 0이라 이번 턴 에테르(4)와 canPlay는 reload와 상관없다 — 거름만 p.reload를 본다.
        //   핸드가 1장이라 결정화(aiCrystalPlan — 핸드 2장 이하)는 없고, 남은 수가 그 유닛 하나라 점수(약 4.7 ± 0.9)가 문턱 0.8을 늘 넘는다.
        [Theory]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void AiPrep_UnitUpkeepFilter_UsesReload(int reload, bool placed)
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "A1", cards = new OrderedMap<string, int> { ["A1-21"] = 30 }, isAI = true, ai = JsNullable<string>.Of("normal") };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 7, verify = true, p0 = side, p1 = side.Clone() });
            m.turn = 3; m.attacker = 0; m.phase = "atkPrep";
            var p = m.players[0];
            var old = MatchFlow.MkInst(m, "A1-21");
            old.item = JsNullable<ItemInst>.Null; old.summoned = 2; Engine.ResetTurn(D, old, true, new MatchRules());
            p.field = new List<CardInst> { old, null, null, null, null };
            var card = MatchFlow.MkInst(m, "A1-21");
            p.hand = new List<CardInst> { card };
            p.crystals = new List<string> { "A1-21", "A1-21", "A1-21", "A1-21", "A1-21" };
            p.crysBank = 0; p.reloadNow = 0; p.bonusNow = 0; p.upkeepNow = 1; p.spent = 0; p.reload = reload;
            Assert.Equal(1, MatchFlow.UpkeepOf(m, p));
            Assert.Equal(4, MatchFlow.Ether(m, p));
            Assert.Null(MatchFlow.CanPlay(m, p, D.CARDS["A1-21"]));   // 거름 말고는 낼 수 있다

            AiNormal.AiPrep(m, p);

            if (placed) { Assert.Empty(p.hand); Assert.Contains(card, p.field); }
            else { Assert.Single(p.hand); Assert.DoesNotContain(card, p.field); }
        }

        // AiNormal.Reflip = MatchFlow.AiWantsReflip(game.js coinClash 1977–2019) — 헤드리스는 컴퓨터에게 묻지 않아(R13) 정답 판이 덮지 못한다
        [Fact]
        public void Reflip_IsAiWantsReflip()
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "B1", cards = new OrderedMap<string, int> { ["B1-02"] = 30 }, isAI = true, ai = JsNullable<string>.Of("normal") };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 12345, verify = true, p0 = side, p1 = side.Clone() });
            var p = m.players[0];
            p.crystals = new List<string> { "B1-02" };   // 에테르 1
            var tails = new CoinGroup { g = 0, heads = false, p = 0.5, parts = new List<CoinPart> { new CoinPart { st = "a", v = 2 } } };
            var ask = new CoinAsk { turn = m.turn, n = 1, uid = 1, idx = 0, who = "a", groups = new List<CoinGroup> { tails }, kept = false };
            var ai = new AiNormal();
            Assert.True(ai.Reflip(m, p, ask));            // + 동전 뒷면(손해) · 확률 0.5 · 에테르 1
            ask.kept = true;
            Assert.False(ai.Reflip(m, p, ask));           // 정해진 방어 코인은 다시 던질 수 없다(1977)
            ask.kept = false; p.crystals.Clear();
            Assert.False(ai.Reflip(m, p, ask));           // 에테르 0(1675 canReflip)
        }
    }
}
