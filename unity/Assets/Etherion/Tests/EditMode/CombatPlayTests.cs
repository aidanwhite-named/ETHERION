using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 9: 전투 재생 — 박자(StepSchedule) · 떠오르는 글(FloatText) · 재생기(CombatPlayer)
    public class CombatPlayTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); Pace.Speed = 1; }

        static Step S(int dur, Fx fx, params (string t, string text, string cls)[] fl)
        {
            var s = new Step { dur = dur, fx = fx, floats = new List<(JsIntStr, string, string)>() };
            foreach (var f in fl) s.floats.Add((JsIntStr.FromString(f.t), f.text, f.cls));
            return s;
        }

        [Test]
        public void Schedule_DurationScalesWithSpeed()
        {
            var s = S(400, new Fx());
            Assert.AreEqual(.7, StepSchedule.Of(s, 1).dur, 1e-9);
            Assert.AreEqual(1.4, StepSchedule.Of(s, .5).dur, 1e-9);
            Assert.AreEqual(.7 / 3, StepSchedule.Of(s, 3).dur, 1e-3);
        }

        [Test]
        public void Schedule_HitTimes_CounterChainPierce()
        {
            var fx = new Fx { act = 5, tgt = JsIntStr.FromString("7"), counter = 7 };
            var s = S(400, fx, ("5", "−2", "dmg"), ("7", "−3", "dmg"));
            var sc = StepSchedule.Of(s, 1);
            Assert.AreEqual(.7 * .45, sc.HitAt("5"), 1e-9, "countered attacker is hit at .45");
            Assert.AreEqual(.7 * StepSchedule.StrikeAt, sc.HitAt("7"), 1e-9, "4단계: 공격 대상은 박히는 때");

            var c = StepSchedule.Of(S(400, new Fx { act = 5, tgt = JsIntStr.FromString("7"), chain = 9 }, ("9", "−1", "dmg")), 2);
            Assert.AreEqual(.35 * .5, c.HitAt("9"), 1e-9, "chain at .5, half time at x2");
            var p = StepSchedule.Of(S(400, new Fx { act = 5, tgt = JsIntStr.FromString("7"), pierce = 11 }, ("11", "−1", "dmg")), 1);
            Assert.AreEqual(.7 * .4, p.HitAt("11"), 1e-9);
        }

        [Test]
        public void Schedule_SpellHarmStages_Spaced()
        {
            var s = S(200, new Fx(), ("7", "⚔−1 ⛨−1 ♥−2", "debuff"));
            var sc = StepSchedule.Of(s, 1, casting: true);
            var ats = sc.floats.Select(f => f.at).ToList();
            var dbg = string.Join(", ", sc.floats.Select(f => f.f + "@" + f.at));
            Assert.AreEqual(3, ats.Count, dbg);
            double L = StepSchedule.SpellLead;   // 4단계 Task 5: 발사체가 닿는 때
            Assert.AreEqual(L, ats[0], 1e-9); Assert.AreEqual(L + .28, ats[1], 1e-9, dbg); Assert.AreEqual(L + .56, ats[2], 1e-9);
            Assert.AreEqual(L + .56, sc.HitAt("7"), 1e-9, "stat changes show with the last stage");
            Assert.AreEqual(L + .56 + StepSchedule.Tail, sc.wait, 1e-9, "step waits for the last stage");
            var fast = StepSchedule.Of(s, 3, casting: true);
            Assert.AreEqual((L + .56) / 3, fast.HitAt("7"), 1e-9);
            var notCast = StepSchedule.Of(s, 1, casting: false);
            Assert.AreEqual(0, notCast.HitAt("7"), 1e-9, "outside a spell the rows are shown together");
        }

        [Test]
        public void NormFloats_MatchesWeb()
        {
            var n = FloatText.Norm(new[] {
                new FloatItem("3", "♥−4", "debuff", null),
                new FloatItem("3", "♥+2", "buff", null),
                new FloatItem("4", "⚔+2 ♥+1", "buff", null),
                new FloatItem("4", "♥−1", "debuff aura", null),
                new FloatItem("life0", "−5", "dmg", null),
            });
            Assert.AreEqual(new[] { "3|−4|dmg|-", "3|♥+2|heal|-", "4|⚔+2|buff|0", "4|♥+1|heal|1", "4|♥−1|debuff aura|-", "life0|−5|dmg|-" }, n.Select(x => x.ToString()).ToArray());
            Assert.AreEqual(FloatKind.Damage, FloatText.KindOf(n[0]));
            Assert.AreEqual(FloatKind.Heal, FloatText.KindOf(n[1]));
            Assert.AreEqual(FloatKind.Buff, FloatText.KindOf(n[2]));
            Assert.AreEqual(FloatKind.Plate, FloatText.KindOf(new FloatItem("3", "반격", "", null)));
            Assert.AreEqual(5, FloatText.Amount("−5"));
        }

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
            SideCfg Sd(string name, string grp) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = JsNullable<string>.Of("normal") };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = Sd("A", g0), p1 = Sd("B", g1) };
        }

        // 컴퓨터끼리 판을 CombatPlayer로 재생: 전투마다 끝까지 돌면 화면은 끝난 판과 같고, 판 결과는 Headless와 같다
        [Test]
        public void Playback_EndsOnFinalState()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720);
            var board = BoardView.Create(r);
            long seed = 3;
            var direct = Headless.Play(D, Cfg(seed), new AiNormal(), new AiNormal());
            var fm = new FakeMain();
            var s = new MatchSession(D, Cfg(seed), -1, who => new AiNormal(), fm.Post, aiReflips: false);
            CombatPlayer player = null;
            Action render = () => board.Render(player != null && player.View != null ? player.View : s.M, 0);
            player = new CombatPlayer(s, board, render);
            int finished = 0, combats = 0, steps = 0;
            player.Finished += () => finished++;
            player.Clash += (run, c) => { Assert.IsNull(run.Pending, "AI-only match never asks"); player.Resume(); };
            s.Start();
            var sw = Stopwatch.StartNew();
            while (s.Need.kind != NeedKind.Over)
            {
                Assert.Less(sw.ElapsedMilliseconds, 120000, "match did not finish");
                if (s.Combat != null)
                {
                    var run = s.Combat; combats++;
                    player.Play(run);
                    Assert.IsNotNull(player.View);
                    int guard = 0;
                    while (player.Playing && guard++ < 100000) player.Tick(.05f);
                    Assert.IsFalse(player.Playing);
                    Assert.AreEqual(run.Steps.Count, player.StepsPlayed, "every step played");
                    steps += player.StepsPlayed;
                    Assert.IsNull(player.View);
                    for (int i = 0; i < 40; i++) player.Tick(.05f);   // 남은 연출이 판을 건드리지 않음
                    var fresh = s.M;
                    foreach (var p in fresh.players) foreach (var it in p.field) if (it != null) Assert.IsTrue(board.Cards.ContainsKey(it.uid), "field card drawn after combat");
                    Assert.AreEqual(Gfx.N(fresh.players[0].life), board.LifeMe.Text);
                    Assert.AreEqual(Gfx.N(fresh.players[1].life), board.LifeOpp.Text);
                    continue;
                }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                if (s.AiThinking || s.Paused) { Assert.IsTrue(fm.PumpOne(), "think result never came"); continue; }
                Assert.Fail("stuck at " + s.Need);
            }
            Assert.Greater(combats, 3); Assert.Greater(steps, 10);
            Assert.AreEqual(combats, finished);
            Assert.AreEqual(Canon.Write(direct), Canon.Write(s.M), "playback does not change the match");
        }

        // 재생 중 판(View)은 맞기 전까지 앞 생명을 붙잡는다
        [Test]
        public void Playback_HoldsLifeUntilHit()
        {
            var sc = StepSchedule.Of(S(400, new Fx { act = 5, tgt = JsIntStr.FromString("life1"), counter = null }, ("life1", "−3", "dmg")), 1);
            Assert.AreEqual(.7 * StepSchedule.StrikeAt, sc.HitAt("life1"), 1e-9, "4단계: 생명도 박히는 때");
            var sc2 = StepSchedule.Of(S(400, new Fx { act = 5, tgt = JsIntStr.FromString("7"), chain = 8 }, ("8", "−3", "dmg")), 1);
            Assert.Greater(sc2.HitAt("8"), 0);
        }
    }
}
