using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;

namespace Etherion.Client.Tests
{
    // 3단계 Task 3: MatchSession — 컴퓨터는 작업 스레드(Task.Run)에서 생각하고, 결과는 post로 메인 스레드에 돌아와 한 번만 들어간다
    public class MatchSessionTests
    {
        static GameData D { get { return DataBundle.Shared; } }

        static MatchCfg Cfg(long seed, bool ai0 = true, bool ai1 = true)
        {
            var g = D.Manifest.groups;
            string g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 7 + 3) % g.Count)];
            SideCfg S(string name, string grp, bool ai) => new SideCfg
            {
                name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of("normal") : JsNullable<string>.Null,
            };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = S("A", g0, ai0), p1 = S("B", g1, ai1) };
        }

        // 가짜 메인 스레드: post는 큐에 넣고, 시험 스레드가 꺼내 부른다. twice면 같은 일을 두 번 넘긴다(같은 결과가 두 번 오는 경우)
        sealed class FakeMain
        {
            readonly BlockingCollection<Action> q = new BlockingCollection<Action>();
            public bool twice;
            public void Post(Action a) { q.Add(a); if (twice) q.Add(a); }
            public bool PumpOne(int ms = 30000) { Action a; if (!q.TryTake(out a, ms)) return false; a(); return true; }
            public int Drain() { int n = 0; Action a; while (q.TryTake(out a)) { a(); n++; } return n; }
        }

        // 화면 흉내: 컴퓨터 수는 다 두고, 전투는 바로 끝낸다. 판이 끝날 때까지
        static void RunToEnd(MatchSession s, FakeMain fm, Action<MatchSession> eachThink = null)
        {
            var sw = Stopwatch.StartNew();
            while (s.Need.kind != NeedKind.Over)
            {
                Assert.Less(sw.ElapsedMilliseconds, 120000, "match did not finish");
                if (s.Combat != null) { s.CombatDone(); continue; }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                if (s.AiThinking || s.Paused) { if (eachThink != null) eachThink(s); else Assert.IsTrue(fm.PumpOne(), "think result never came"); continue; }
                Assert.Fail("stuck at " + s.Need);
            }
            fm.Drain();
        }

        [Test]
        public void Session_AiVsAi_SameAsHeadless()
        {
            for (long seed = 1; seed <= 10; seed++)
            {
                var direct = Headless.Play(D, Cfg(seed), new AiNormal(), new AiNormal());
                var fm = new FakeMain();
                int over = 0;
                var s = new MatchSession(D, Cfg(seed), -1, who => new AiNormal(), fm.Post, aiReflips: false);
                s.Over += () => over++;
                s.Start();
                RunToEnd(s, fm);
                Assert.AreEqual(Canon.Write(direct), Canon.Write(s.M), "seed " + seed);
                Assert.AreEqual(1, over, "Over fires once");
            }
        }

        // Review Focus 1: 생각 결과가 두 번 오고, 그 사이 앱이 내려갔다(Pause) 올라옴(Resume) — 수는 한 번만, 판은 끝까지, 결과는 Headless와 같다
        [Test]
        public void AiTurn_ResultAppliedOnce_AfterPauseResume()
        {
            for (long seed = 1; seed <= 4; seed++)
            {
                var direct = Headless.Play(D, Cfg(seed), new AiNormal(), new AiNormal());
                var fm = new FakeMain { twice = true };
                var s = new MatchSession(D, Cfg(seed), -1, who => new AiNormal(), fm.Post, aiReflips: false);
                int ready = 0;
                s.AiReady += () => ready++;
                s.Start();
                int thinks = 0;
                RunToEnd(s, fm, ss =>
                {
                    thinks++;
                    ss.Pause();
                    Assert.IsTrue(fm.PumpOne(), "think result never came");   // 멈춘 동안 온 첫 결과 — 붙잡아 둔다
                    Assert.IsNull(ss.PendingAiActs, "paused: result is held, not shown");
                    fm.PumpOne(5000);                                          // 같은 결과 두 번째 — 버린다
                    ss.Resume();                                               // 붙잡아 둔 것을 이제 한 번
                    Assert.IsNotNull(ss.PendingAiActs);
                    Assert.AreEqual(0, fm.Drain(), "nothing else queued");
                });
                Assert.AreEqual(Canon.Write(direct), Canon.Write(s.M), "seed " + seed);
                Assert.AreEqual(thinks, ready, "each think delivered once");
            }
        }

        [Test]
        public void Act_WhenNotMyPrep_Refused()
        {
            var fm = new FakeMain();
            var s = new MatchSession(D, Cfg(3, ai0: false), 0, who => new AiNormal(), fm.Post);
            s.Start();
            Assert.AreEqual(new DriverNeed(NeedKind.Mulligan, 0), s.Need);
            s.Mulligan(new List<int>());
            Assert.AreEqual(new DriverNeed(NeedKind.Mulligan, 1), s.Need);
            Assert.IsTrue(s.AiThinking);
            var before = Canon.Write(s.M);
            int called = 0;
            Assert.IsFalse(s.Act((m, p) => { called++; return true; }));
            Assert.AreEqual(0, called);
            Assert.AreEqual(before, Canon.Write(s.M));
            Assert.Throws<InvalidOperationException>(() => s.Ready());
            Assert.IsTrue(fm.PumpOne());
            while (s.ApplyNextAiAct()) { }
            // 이제 내 준비이거나(내가 먼저) 컴퓨터가 준비 중
            if (s.Need.who == 0) Assert.AreEqual(NeedKind.Prep, s.Need.kind);
        }

        // 사람 한 자리: 수는 AiNormal로 대신 두고 Ready, 코인 물음엔 늘 "예" — 판이 끝까지 가고 Over가 한 번
        [Test]
        public void Session_HumanSeat_PlaysToEnd()
        {
            for (long seed = 1; seed <= 6; seed++)
            {
                var fm = new FakeMain();
                var s = new MatchSession(D, Cfg(seed, ai0: false), 0, who => new AiNormal(), fm.Post);
                int over = 0; s.Over += () => over++;
                s.Start();
                var me = new AiNormal();
                var sw = Stopwatch.StartNew();
                while (s.Need.kind != NeedKind.Over)
                {
                    Assert.Less(sw.ElapsedMilliseconds, 120000);
                    var n = s.Need;
                    if (s.Combat != null)
                    {
                        if (s.Combat.Pending != null) { Assert.AreEqual(0, s.Combat.PendingPlayer); s.AnswerCoin(true); }
                        else s.CombatDone();
                    }
                    else if (n.who == 0 && n.kind == NeedKind.Mulligan) s.Mulligan(new List<int>());
                    else if (n.who == 0 && n.kind == NeedKind.Prep) { Assert.IsTrue(s.Act((m, p) => { me.Prep(m, p); return true; })); s.Ready(); }
                    else if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } }
                    else Assert.IsTrue(fm.PumpOne());
                }
                Assert.AreEqual(1, over);
            }
        }

        [Test]
        public void Surrender_WhileAiThinks_DropsResult()
        {
            var fm = new FakeMain();
            var s = new MatchSession(D, Cfg(4, ai0: false), 0, who => new AiNormal(), fm.Post);
            int over = 0; s.Over += () => over++;
            s.Start();
            s.Mulligan(new List<int>());
            Assert.IsTrue(s.AiThinking);
            s.Surrender();
            Assert.AreEqual(NeedKind.Over, s.Need.kind);
            Assert.AreEqual(1, s.M.winner);
            Assert.IsTrue(fm.PumpOne());
            Assert.IsNull(s.PendingAiActs);
            Assert.AreEqual(1, over);
        }
    }
}
