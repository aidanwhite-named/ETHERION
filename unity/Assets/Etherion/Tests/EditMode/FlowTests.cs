using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 8: 판 흐름 — 시계(가짜 시간) · 띠 글 · 멀리건 창
    public class FlowTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) Object.DestroyImmediate(host); Pace.Speed = 1; }

        [Test]
        public void Clocks_MulliganTimeout_KeepsOnce()
        {
            var c = Clocks.Mulligan();
            Assert.AreEqual("0:20", c.Text);
            int fired = 0;
            for (int i = 0; i < 199; i++) if (c.Tick(.1f, true)) fired++;
            Assert.AreEqual(0, fired); Assert.IsTrue(c.Low); Assert.IsTrue(c.Urgent);
            Assert.AreEqual("0:01", c.Text);
            for (int i = 0; i < 30; i++) if (c.Tick(.1f, true)) fired++;
            Assert.AreEqual(1, fired, "time up exactly once");
            Assert.IsTrue(c.Done); Assert.AreEqual("0:00", c.Text);
            c.Reset();
            Assert.IsFalse(c.Done); Assert.AreEqual("0:20", c.Text);
        }

        [Test]
        public void Clocks_TurnTimeout_ReadyOnce()
        {
            var c = Clocks.Turn();
            Assert.AreEqual("0:46", c.Text); Assert.IsFalse(c.Low);
            int fired = 0;
            for (int i = 0; i < 36; i++) if (c.Tick(1, true)) fired++;
            Assert.IsTrue(c.Low, "10 seconds left");
            Assert.IsFalse(c.Urgent);
            for (int i = 0; i < 20; i++) if (c.Tick(1, true)) fired++;
            Assert.AreEqual(1, fired);
        }

        [Test]
        public void Clocks_PauseWhileDialog_AndBigFramesClamp()
        {
            var c = Clocks.Turn();
            c.Tick(5, true);
            Assert.AreEqual(1.1f, c.Elapsed, 1e-4, "a long frame counts at most 1.1s (web Math.min(1100, …))");
            for (int i = 0; i < 100; i++) c.Tick(1, false);
            Assert.AreEqual(1.1f, c.Elapsed, 1e-4, "paused: no time passes");
            Assert.IsFalse(c.Running);
            c.Tick(.5f, true);
            Assert.AreEqual(1.6f, c.Elapsed, 1e-4);
        }

        [Test]
        public void Pace_SpeedDividesBeats()
        {
            Assert.AreEqual(.5f, Pace.T(500), 1e-5);
            Pace.Speed = 2;
            Assert.AreEqual(.25f, Pace.T(500), 1e-5);
            Assert.AreEqual(1.15f / 1.5f, Pace.Banner(1150), 1e-5, "banner ÷ max(1, speed × 0.75)");
            Pace.Speed = .5f;
            Assert.AreEqual(1.15f, Pace.Banner(1150), 1e-5);
            Assert.AreEqual(1f, Pace.Next(.5f)); Assert.AreEqual(.5f, Pace.Next(3));
            Assert.AreEqual(420, Pace.AiBeat("actPlace")); Assert.AreEqual(320, Pace.AiBeat("actCrystal"));
        }

        [Test]
        public void BannerText_Cases()
        {
            var s = InputRulesTests.MyPrep(4, new InputRulesTests.FakeMain());
            var m = s.M.CloneLive(() => .5);
            string A = m.players[0].name, B = m.players[1].name;
            m.turn = 3;
            m.attacker = 0; m.phase = "atkPrep";
            var b = BannerText.For(m, 0).Value;
            Assert.AreEqual("ROUND 2", b.title); Assert.AreEqual("me", b.kind); Assert.AreEqual("atk", b.icon); Assert.AreEqual(3, b.hold);
            StringAssert.StartsWith(A, b.sub);
            m.phase = "defPrep";
            b = BannerText.For(m, 0).Value;
            Assert.AreEqual("상대 차례", b.title); Assert.AreEqual("foe", b.kind);
            Assert.AreEqual(B + "이(가) 준비하고 있습니다", b.sub);
            m.attacker = 1; m.phase = "atkPrep";
            b = BannerText.For(m, 0).Value;
            Assert.AreEqual("라운드 2 · 상대 차례", b.title); Assert.AreEqual("foe", b.kind);
            m.phase = "defPrep";
            b = BannerText.For(m, 0).Value;
            Assert.AreEqual("ROUND 2", b.title); Assert.AreEqual("def", b.icon); Assert.AreEqual("me", b.kind);
            m.phase = "combat";
            b = BannerText.For(m, 0).Value;
            Assert.AreEqual("전투", b.title); Assert.AreEqual(B + " → " + A, b.sub); Assert.AreEqual(1, b.hold);
            m.phase = "over";
            Assert.IsNull(BannerText.For(m, 0));
            Assert.AreEqual(m.attacker == 0 ? "선공" : "후공", BannerText.First(m, 0).title);
            Assert.AreEqual(1, BannerText.RoundOf(1)); Assert.AreEqual(1, BannerText.RoundOf(2)); Assert.AreEqual(2, BannerText.RoundOf(3));
        }

        [Test]
        public void Mulligan_Panel_TogglesLabelsAndTimesOut()
        {
            var fm = new InputRulesTests.FakeMain();
            var g = D.Manifest.groups;
            var s = new MatchSession(D, new MatchCfg
            {
                mode = "ai", speed = 0, headless = true, seed = 7, verify = true,
                p0 = new SideCfg { name = "A", group = g[0], cards = Etherion.Core.State.JsonCopy.IntMap(D.STARTER_DECKS[g[0]]), isAI = false, ai = Etherion.Core.Js.JsNullable<string>.Null },
                p1 = new SideCfg { name = "B", group = g[1], cards = Etherion.Core.State.JsonCopy.IntMap(D.STARTER_DECKS[g[1]]), isAI = true, ai = Etherion.Core.Js.JsNullable<string>.Of("normal") },
            }, 0, w => new Etherion.Core.Ai.AiNormal(), fm.Post);
            s.Start();
            Assert.AreEqual(NeedKind.Mulligan, s.Need.kind);
            host = new GameObject("Host", typeof(RectTransform));
            ((RectTransform)host.transform).sizeDelta = new Vector2(1600, 720);
            var panel = new MulliganPanel((RectTransform)host.transform);
            var me = s.M.players[0];
            panel.Show(s.M, me, new Vector2(1600, 720));
            Assert.IsTrue(panel.Open);
            Assert.AreEqual("바꾸기", panel.SwapLabel);
            panel.Toggle(me.hand[0].uid); panel.Toggle(me.hand[2].uid);
            Assert.AreEqual("2장 바꾸기", panel.SwapLabel);
            panel.Toggle(me.hand[0].uid);
            Assert.AreEqual("1장 바꾸기", panel.SwapLabel);
            CollectionAssert.AreEquivalent(new[] { me.hand[2].uid }, panel.Picked.ToArray());
            // 다른 창이 위에 있으면 시계가 멈춘다
            for (int i = 0; i < 300; i++) Assert.IsNull(panel.Tick(.1f, false));
            Assert.IsTrue(panel.Open);
            // 시간이 다 되면 고른 것과 상관없이 그대로 시작(빈 목록), 한 번만
            System.Collections.Generic.List<int> got = null; int closes = 0;
            for (int i = 0; i < 250; i++) { var r = panel.Tick(.1f, true); if (r != null) { got = r; closes++; } }
            Assert.AreEqual(1, closes);
            Assert.IsNotNull(got); Assert.AreEqual(0, got.Count);
            Assert.IsFalse(panel.Open);
        }
    }
}
