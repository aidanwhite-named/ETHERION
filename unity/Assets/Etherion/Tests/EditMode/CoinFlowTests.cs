using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 10: 코인 맞붙음 흐름(가짜 시계) · 판과 잇기(CoinBridge)
    public class CoinFlowTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); Pace.Speed = 1; }

        sealed class FakeHost : ICoinHost
        {
            public readonly List<string> log = new List<string>();
            public bool reflipHeads = true; public int cpuG = -1; public bool cpuHeads;
            public bool Reflip(int side, int gi) { log.Add("reflip" + side + ":" + gi); return reflipHeads; }
            public void Skip(int side) { log.Add("skip" + side); }
            public int CpuPick(int side, out bool heads) { heads = cpuHeads; return cpuG; }
        }

        static CoinGroup G(int g, bool heads, params (string st, int v)[] parts)
        {
            return new CoinGroup { g = g, heads = heads, p = .5, parts = parts.Select(x => new CoinPart { st = x.st, v = x.v }).ToList() };
        }

        static CoinSideIn Side(string who, int p, bool human, params CoinGroup[] gs)
        {
            return new CoinSideIn { who = who, p = p, human = human, name = human ? "나" : "상대", unit = "유닛", groups = gs.ToList(), canReflip = true, ether = 3 };
        }

        static void Run(CoinFlow f, double untilMs, double step = 10) { while (f.Now < untilMs - 1e-9 && !f.Closed) f.Tick(Math.Min(step, untilMs - f.Now)); }

        // Review Focus 4: 사람이 아무것도 안 누르면 6.5초에 봉인, 고르기 8초 뒤 "아니요" — 창이 닫힌다
        [Test]
        public void CoinAsk_Timeout_DefaultsToKeep()
        {
            var h = new FakeHost();
            var f = new CoinFlow(Side("a", 0, true, G(0, false, ("a", 1))), Side("d", 1, false), 0, h, 1, rand: () => .5);
            Run(f, 6499);
            Assert.AreEqual("spin", f.Phase); Assert.IsFalse(f.Sides[0].stopped);
            Run(f, 6500 + 640);
            Assert.AreEqual("decide", f.Phase, "lands 640ms after the 6.5s seal");
            Assert.IsTrue(f.Sides[0].buttons); Assert.AreEqual(0, f.Sides[0].pick);
            Assert.AreEqual(7140, f.Sides[0].sandAt, 1e-6);
            Run(f, 7140 + 7990);
            Assert.IsNull(f.Sides[0].decision); Assert.IsEmpty(h.log);
            Run(f, 7140 + 8000);
            Assert.AreEqual(false, f.Sides[0].decision, "time up = keep (no reflip)");
            CollectionAssert.AreEqual(new[] { "skip0" }, h.log);
            Run(f, 7140 + 8000 + 900 + 239);
            Assert.IsFalse(f.Closed);
            Run(f, 7140 + 8000 + 900 + 241);
            Assert.IsTrue(f.Closed);
            CollectionAssert.AreEqual(new[] { "skip0" }, h.log, "answered once");
        }

        [Test]
        public void CoinFlow_SealsAt6500()
        {
            var h = new FakeHost();
            // 사람 쪽 앞면(손해 없음) · 컴퓨터 쪽은 rand=1 → min(2300, 6200)ms에 스스로 봉인 · 결과는 가려져 있다
            var f = new CoinFlow(Side("a", 0, true, G(0, true, ("a", 1))), Side("d", 1, false, G(0, false, ("d", 1))), 0, h, 1, rand: () => 1);
            Assert.IsTrue(f.Sides[1].hide, "opponent coins are veiled while I roll");
            Run(f, 2299); Assert.IsFalse(f.Sides[1].stopped);
            Run(f, 2300); Assert.IsTrue(f.Sides[1].stopped); Assert.AreEqual(CoinAnim.Veiled, f.Sides[1].coins[0].anim);
            Run(f, 6499); Assert.IsFalse(f.Sides[0].stopped);
            Run(f, 6500); Assert.IsTrue(f.Sides[0].stopped); Assert.AreEqual(CoinAnim.Land, f.Sides[0].coins[0].anim);
            Run(f, 7140); Assert.AreEqual("decide", f.Phase);
            Assert.IsFalse(f.Sides[0].buttons, "nothing to reflip");
            Assert.IsFalse(f.Sides[1].hide, "revealed after every decision");
            Run(f, 7140 + 2200 + 840 + 240 + 1);
            Assert.IsTrue(f.Closed);
            Assert.IsEmpty(h.log);
        }

        [Test]
        public void CoinFlow_IgnoresInputFirst400ms()
        {
            var h = new FakeHost();
            var f = new CoinFlow(Side("a", 0, true, G(0, true, ("a", 2))), Side("d", 1, false), 0, h, 1, rand: () => .5);
            Run(f, 300);
            Assert.IsFalse(f.KeySeal(), "a key carried over from the previous step");
            Assert.IsFalse(f.Sides[0].stopped);
            Run(f, 450);
            Assert.IsTrue(f.KeySeal());
            Assert.IsTrue(f.Sides[0].landed, "seal shows the result at once");
            Assert.IsTrue(f.Sides[0].coins[0].shown);
            Assert.AreEqual("앞면 1 — 공격 +2", f.Sides[0].res);
            Assert.AreEqual("decide", f.Phase);
        }

        // 컴퓨터 쪽 다시 던지기는 판이 정했다(AiWantsReflip) — 창은 그것을 650ms 뒤 보여 준다
        [Test]
        public void CoinFlow_CpuSide_ShowsBoardReflip()
        {
            var h = new FakeHost { cpuG = 0, cpuHeads = true };
            var f = new CoinFlow(Side("a", 0, false, G(0, false, ("a", 1))), Side("d", 1, true), 1, h, 1, rand: () => 0);
            Assert.IsFalse(f.Sides[0].hide, "I have no coins: nothing to veil");
            Assert.AreEqual(new[] { 1, 0 }, f.Order, "my panel on the left");
            Run(f, 900 + 640);
            Assert.AreEqual("decide", f.Phase);
            StringAssert.Contains("다시 던집니다", f.Sides[0].hint);
            Run(f, 900 + 640 + 650);
            CollectionAssert.Contains(f.Events, "ether:0");
            Assert.AreEqual(CoinAnim.Reflip, f.Sides[0].coins[0].anim);
            Run(f, 900 + 640 + 650 + 520 + 640);
            Assert.IsTrue(f.Sides[0].groups[0].heads); Assert.IsTrue(f.Sides[0].coins[0].shown);
            Assert.AreEqual("앞면! 값이 붙습니다", f.Sides[0].hint);
            Run(f, 900 + 640 + 650 + 520 + 640 + 1800 + 241);
            Assert.IsTrue(f.Closed);
        }

        [Test]
        public void CoinFlow_KeptDefense_NoQuestion()
        {
            var h = new FakeHost();
            var d = Side("d", 0, true, G(0, false, ("d", 2))); d.kept = true;
            var f = new CoinFlow(Side("a", 1, false, G(0, true, ("a", 1))), d, 0, h, 1, rand: () => 0);
            Assert.IsTrue(f.Solo);
            Assert.IsTrue(f.Sides[1].landed); Assert.AreEqual("운명이 봉인되어 있다", f.Sides[1].cpuState);
            Assert.IsFalse(f.Sides[0].hide, "no human roll, nothing veiled");
            Run(f, 20000);
            Assert.IsTrue(f.Closed);
            Assert.IsNull(f.Sides[1].decision); Assert.IsEmpty(h.log, "a fixed defense coin is never asked");
        }

        [Test]
        public void CoinFlow_PickBest_AndClickCoin()
        {
            var h = new FakeHost { reflipHeads = false };
            // 방어 쪽: 공+1(값 1) · 방+1(값 1+2) → 방 코인을 먼저 고른다(AiWantsReflip과 같은 값)
            var f = new CoinFlow(Side("a", 1, false), Side("d", 0, true, G(0, false, ("a", 1)), G(1, false, ("d", 1))), 0, h, 1, rand: () => 0);
            Run(f, 450); f.KeySeal();
            Assert.AreEqual("decide", f.Phase);
            Assert.AreEqual(1, f.Sides[1].pick);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, f.Sides[1].canFlip);
            f.ClickCoin(1, 0); Assert.AreEqual(0, f.Sides[1].pick, "another bad coin: pick it");
            f.ClickCoin(1, 0);
            CollectionAssert.AreEqual(new[] { "reflip1:0" }, h.log, "clicking the picked coin rerolls it");
            Assert.AreEqual(true, f.Sides[1].decision);
            Run(f, 450 + 520 + 640);
            Assert.AreEqual("또 뒷면…", f.Sides[1].hint);
        }

        [Test]
        public void CoinFlow_Close_SkipsAndEnds()
        {
            var h = new FakeHost();
            var f = new CoinFlow(Side("a", 0, true, G(0, false, ("a", 1))), Side("d", 1, false), 0, h, 1, rand: () => .5);
            Run(f, 100);
            f.Close();
            Assert.IsTrue(f.Hidden); Assert.IsTrue(f.Sides[0].landed);
            Run(f, 100 + 300 + 240 + 1);
            Assert.IsTrue(f.Closed);
            CollectionAssert.AreEqual(new[] { "skip0" }, h.log);
        }

        [Test]
        public void SpellCoin_Timing()
        {
            var s = new SpellCoinFlow(3, 1);
            Assert.AreEqual(650, s.LandStart(0), 1e-9); Assert.AreEqual(990, s.LandStart(2), 1e-9);
            Assert.AreEqual(650 + 340 + 560 + 60, s.LandedAll, 1e-9);
            Assert.AreEqual(s.LandedAll + 1100, s.CloseAt, 1e-9);
            Assert.AreEqual("앞면 2 — 공격 +4", SpellCoinFlow.RowText("공격", 2, false, new[] { true, false, true }));
            Assert.AreEqual("뒷면 — 발동 안 함", SpellCoinFlow.RowText("x", 0, true, new[] { false }));
            Assert.AreEqual("모두 뒷면", SpellCoinFlow.RowText("x", 1, false, new[] { false, false }));
        }

        // ── 판과 잇기: 사람(0번) 대 컴퓨터 판에서 내 코인 물음이 걸린 맞붙음을 찾아, 창을 아무것도 안 누른 채 닫으면 전투가 끝까지 이어진다 ──

        sealed class FakeMain
        {
            readonly BlockingCollection<Action> q = new BlockingCollection<Action>();
            public void Post(Action a) { q.Add(a); }
            public bool PumpOne(int ms = 30000) { Action a; if (!q.TryTake(out a, ms)) return false; a(); return true; }
        }

        static MatchCfg Cfg(long seed)
        {
            var g = D.Manifest.groups;
            string g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 7 + 3) % g.Count)];
            SideCfg Sd(string name, string grp, bool ai) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of("normal") : JsNullable<string>.Null };
            return new MatchCfg { mode = "ai", speed = 1, seed = seed, verify = true, p0 = Sd("나", g0, false), p1 = Sd("상대", g1, true) };
        }

        // 사람 쪽 준비: 결정 하나 · 놓을 수 있는 카드는 다 놓고 준비 완료
        static void HumanPrep(MatchSession s)
        {
            s.Act((m, p) => { foreach (var it in p.hand.ToList()) if (MatchFlow.ActCrystal(m, p, it.uid)) return true; return false; });
            for (int guard = 0; guard < 12; guard++)
            {
                bool any = false;
                s.Act((m, p) => { foreach (var it in p.hand.ToList()) if (MatchFlow.ActPlace(m, p, it.uid, null)) { any = true; return true; } return false; });
                if (!any) break;
            }
            s.Ready();
        }

        [Test]
        public void CoinBridge_HumanQuestion_WindowClosesAndCombatContinues()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720);
            var board = BoardView.Create(r);
            int asked = 0, clashes = 0, cpuFlips = 0;
            for (long seed = 1; seed <= 12 && asked < 2; seed++)
            {
                var fm = new FakeMain();
                var s = new MatchSession(D, Cfg(seed), 0, who => new AiNormal(), fm.Post);
                CombatPlayer pl = null;
                pl = new CombatPlayer(s, board, () => board.Render(pl.View ?? s.M, 0));
                CoinFlow flow = null; CoinBridge br = null;
                pl.Clash += (run, c) =>
                {
                    clashes++;
                    br = new CoinBridge(s, run, c);
                    bool mine = run.Pending != null && run.PendingPlayer == 0 && run.Pending.n == c.n;
                    if (mine) asked++;
                    flow = new CoinFlow(br.Sides[0], br.Sides[1], 0, br, 1, rand: () => .5);
                    if (mine) Assert.IsTrue(flow.Sides.Any(x => x.Human && CoinFlow.Tails(x).Count > 0), "the window offers what the board asks");
                };
                pl.SpellCoin += sc => { };
                s.Start();
                var sw = Stopwatch.StartNew();
                while (s.Need.kind != NeedKind.Over && s.M.turn < 14)
                {
                    Assert.Less(sw.ElapsedMilliseconds, 120000);
                    var n = s.Need;
                    if (s.Combat != null)
                    {
                        var run = s.Combat;
                        pl.Play(run);
                        for (int g = 0; g < 200000 && pl.Playing; g++)
                        {
                            if (pl.WaitingCoin)
                            {
                                if (flow != null)
                                {
                                    for (int t = 0; t < 4000 && !flow.Closed; t++) flow.Tick(10);
                                    Assert.IsTrue(flow.Closed, "window closes on its own");
                                    foreach (var sd in flow.Sides) if (sd.reflipped && !sd.Human) cpuFlips++;
                                    // 창에 보인 면 = 판의 면
                                    for (int si = 0; si < 2; si++) for (int i = 0; i < flow.Sides[si].groups.Count; i++)
                                        Assert.AreEqual(br.Face(si, flow.Sides[si].groups[i].g), flow.Sides[si].groups[i].heads, "shown face matches the board");
                                    br.SkipRest(); flow = null;
                                }
                                Assert.IsTrue(run.Pending == null || run.PendingPlayer != 0 || run.Pending.n != (pl.LastStep.fx.coin != null ? pl.LastStep.fx.coin.n : -1));
                                pl.Resume();
                            }
                            pl.Tick(.05f);
                        }
                        Assert.IsFalse(pl.Playing, "combat played to the end");
                        Assert.IsNull(s.Combat, "CombatDone ran");
                        continue;
                    }
                    if (n.kind == NeedKind.Mulligan && n.who == 0) { s.Mulligan(new List<int>()); continue; }
                    if (n.kind == NeedKind.Prep && n.who == 0) { HumanPrep(s); continue; }
                    if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                    if (s.AiThinking || s.Paused) { Assert.IsTrue(fm.PumpOne(), "think result never came"); continue; }
                    Assert.Fail("stuck at " + n);
                }
            }
            Assert.Greater(clashes, 0, "saw clashes");
            Assert.Greater(asked, 0, "found a clash where the board asked me");
            UnityEngine.Debug.Log("coin bridge: clashes " + clashes + " asked " + asked + " cpuFlips " + cpuFlips);
        }
    }
}
