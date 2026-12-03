using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Xunit;

namespace Etherion.Core.Tests.Flow
{
    // Unity 3단계 Task 2: MatchDriver(이어 둘 수 있는 판 · 복제본에서 생각) · CombatRun(코인 묻기)
    public class MatchDriverTests
    {
        static GameData D { get { return TestData.Load(); } }

        static MatchCfg Cfg(long seed, string g0, string g1, bool ai0 = true, bool ai1 = true, string level = "normal")
        {
            SideCfg S(string name, string g, bool ai) => new SideCfg
            {
                name = name, group = g, cards = JsonCopy.IntMap(D.STARTER_DECKS[g]), isAI = ai, ai = ai ? JsNullable<string>.Of(level) : JsNullable<string>.Null,
            };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = S("A", g0, ai0), p1 = S("B", g1, ai1) };
        }

        static (string g0, string g1) Groups(long seed)
        {
            var g = D.Manifest.groups;
            return (g[(int)(seed % g.Count)], g[(int)((seed * 7 + 3) % g.Count)]);
        }

        // Think → Apply로만 둔 판
        static Match DriveByThink(MatchCfg cfg, Func<IMoveSource> ai)
        {
            var d = new MatchDriver(D, cfg);
            IMoveSource a0 = ai(), a1 = ai();
            for (var n = d.Need; n.kind != NeedKind.Over; n = d.Need)
            {
                if (n.kind == NeedKind.Combat) { d.BeginCombat(false, false).Finish(); continue; }
                var src = n.who == 0 ? a0 : a1;
                var acts = d.Think(src, n);
                d.Apply(n, acts);
                if (n.kind == NeedKind.Prep) d.PrepDone(n.who);
            }
            return d.M;
        }

        static void SameAsDirect(long seed, Func<IMoveSource> ai, string level)
        {
            var (g0, g1) = Groups(seed);
            var direct = Headless.Play(D, Cfg(seed, g0, g1, level: level), ai(), ai());
            var think = DriveByThink(Cfg(seed, g0, g1, level: level), ai);
            Assert.True(Canon.Write(direct) == Canon.Write(think), "seed " + seed + " " + g0 + "-" + g1 + " " + level + ": think/apply differs from direct");
            Assert.Equal(direct.winner, think.winner);
            Assert.Equal(direct.reason, think.reason);
        }

        [Fact]
        public void Driver_ThinkOnSnapshotThenApply_SameAsDirect()
        {
            for (long s = 1; s <= 30; s++) SameAsDirect(s, () => new AiNormal(), "normal");
        }

        [Fact]
        [Trait("Category", "Slow")]
        public void Driver_ThinkOnSnapshotThenApply_SameAsDirect_Hard()
        {
            for (long s = 1; s <= 3; s++) SameAsDirect(s, () => new AiHard(2), "hard");
        }

        [Fact]
        public void Snapshot_IsIndependent()
        {
            var cfgA = Cfg(5, "B1", "G2"); var cfgB = Cfg(5, "B1", "G2");
            var a = new MatchDriver(D, cfgA); var b = new MatchDriver(D, cfgB);
            foreach (var d in new[] { a, b })
                for (var n = d.Need; n.kind == NeedKind.Mulligan; n = d.Need) d.Apply(n, d.Think(new AiNormal(), n));
            var need = a.Need;
            Assert.Equal(NeedKind.Prep, need.kind);
            var before = Canon.Write(a.M);
            var s = a.Snapshot();
            new AiNormal().Prep(s, s.players[need.who]);
            Assert.NotEqual(before, Canon.Write(s));   // 복제본은 실제로 바뀌었다
            Assert.Equal(before, Canon.Write(a.M));
            Assert.Equal(Canon.Write(b.M), Canon.Write(a.M));
            Assert.Equal(b.M.GRand(), a.M.GRand());     // 원본의 판 난수는 복제본이 뽑은 만큼 나아가지 않았다
        }

        [Fact]
        public void Apply_WithoutThink_Throws()
        {
            var d = new MatchDriver(D, Cfg(2, "A1", "A2"));
            var n = d.Need;
            Assert.Throws<InvalidOperationException>(() => d.Apply(n, new List<VlogEntry>()));
        }

        // 다시 던지기 정책: 수는 AiNormal, 코인 물음은 정책대로
        sealed class Policy : IMoveSource
        {
            readonly AiNormal ai = new AiNormal();
            readonly Func<Match, Player, CoinAsk, bool> decide;
            public int asked, yes;
            public Policy(Func<Match, Player, CoinAsk, bool> decide) { this.decide = decide; }
            public void Mulligan(Match m, Player p) { ai.Mulligan(m, p); }
            public void Prep(Match m, Player p) { ai.Prep(m, p); }
            public bool Reflip(Match m, Player p, CoinAsk ask) { asked++; bool r = decide(m, p, ask); if (r) yes++; return r; }
        }

        static readonly (string name, Func<Match, Player, CoinAsk, bool> f)[] Policies =
        {
            ("yes", (m, p, a) => true),
            ("no", (m, p, a) => false),
            ("ai", MatchFlow.AiWantsReflip),
        };

        [Fact]
        public void CombatRun_SameAsRunCombat()
        {
            int reflips = 0, questions = 0;
            foreach (var (name, f) in Policies)
                for (long seed = 1; seed <= 12; seed++)
                {
                    var (g0, g1) = Groups(seed);
                    // A: 사람 자리 둘 · RunCombat이 정책 원천에게 묻는다
                    var steps = new List<string>();
                    var pa0 = new Policy(f); var pa1 = new Policy(f);
                    var direct = Headless.Play(D, Cfg(seed, g0, g1, false, false), pa0, pa1, (m, ev) => { if (ev.t == "combat") steps.Add(Canon.WriteValue(ev.combat.steps)); });
                    // B: MatchDriver + CombatRun에 같은 답
                    var d = new MatchDriver(D, Cfg(seed, g0, g1, false, false));
                    var pb0 = new Policy(f); var pb1 = new Policy(f);
                    int k = 0;
                    for (var n = d.Need; n.kind != NeedKind.Over; n = d.Need)
                    {
                        var m = d.M;
                        if (n.kind == NeedKind.Mulligan) { (n.who == 0 ? pb0 : pb1).Mulligan(m, m.players[n.who]); d.MulliganDone(n.who); }
                        else if (n.kind == NeedKind.Prep) { (n.who == 0 ? pb0 : pb1).Prep(m, m.players[n.who]); d.PrepDone(n.who); }
                        else
                        {
                            var run = d.BeginCombat(true, true);
                            while (run.Pending != null)
                            {
                                questions++;
                                var st = run.Steps[run.PendingStepIndex];
                                Assert.NotNull(st.fx.coin);
                                Assert.Equal(run.Pending.n, st.fx.coin.n);   // CombatRun_PendingStepIsCoinStep
                                var src = run.PendingPlayer == 0 ? pb0 : pb1;
                                run.Answer(src.Reflip(m, run.PendingP, run.Pending));
                            }
                            var r = run.Finish();
                            Assert.True(k < steps.Count && steps[k] == Canon.WriteValue(r.steps), name + " seed " + seed + ": combat " + k + " steps differ");
                            k++;
                        }
                    }
                    Assert.Equal(steps.Count, k);
                    Assert.True(Canon.Write(direct) == Canon.Write(d.M), name + " seed " + seed + ": final state differs");
                    Assert.Equal(pa0.asked + pa1.asked, pb0.asked + pb1.asked);
                    Assert.Equal(Canon.WriteValue(direct.vlog), Canon.WriteValue(d.M.vlog));
                    if (name == "yes") reflips += pb0.yes + pb1.yes;
                }
            Assert.True(reflips > 0, "no reflip happened — pick seeds where coins are asked");
            Assert.True(questions > 0);
        }

        [Fact]
        public void CombatRun_FinishWhilePending_Throws()
        {
            for (long seed = 1; seed <= 12; seed++)
            {
                var (g0, g1) = Groups(seed);
                var d = new MatchDriver(D, Cfg(seed, g0, g1, false, false));
                var p = new Policy((m, pl, a) => false);
                for (var n = d.Need; n.kind != NeedKind.Over; n = d.Need)
                {
                    var m = d.M;
                    if (n.kind == NeedKind.Mulligan) { p.Mulligan(m, m.players[n.who]); d.MulliganDone(n.who); }
                    else if (n.kind == NeedKind.Prep) { p.Prep(m, m.players[n.who]); d.PrepDone(n.who); }
                    else
                    {
                        var run = d.BeginCombat(true, true);
                        if (run.Pending != null) { Assert.Throws<InvalidOperationException>(() => run.Finish()); return; }
                        run.Finish();
                    }
                }
            }
            Assert.Fail("no coin question in seeds 1..12");
        }
    }
}
