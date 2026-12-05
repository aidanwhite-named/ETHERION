using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Flow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.PlayTests
{
    // 6단계 Task 11: 판 화면의 첫 판 안내(js/game.js Guide) — 연습 대전처럼 처음으로 되돌린 뒤 컴퓨터 판:
    //   첫 준비에 에테르 말풍선(구슬이 빛남) → 핸드 → … → 준비 완료 · 말풍선 동안 턴 시계 멈춤 · 결정화 손짓 · 결정화하면 "Lv N" · 안내 끄기
    public sealed class GuideTests
    {
        float speed0;
        static readonly string[] Keys = { FirstGuide.PrefDone, FirstGuide.PrefOff, FirstGuide.PrefTips, FirstGuide.PrefTeach };
        [SetUp] public void Up() { speed0 = Pace.Speed; AutoPilot.Prefs(); FirstGuide.ResetForPractice(); }
        [TearDown] public void Down() { Pace.Speed = speed0; ResumeStore.Clear(); AutoPilot.Prefs(); }

        [UnityTest, Timeout(600000)]
        public IEnumerator FirstMatch_Balloons_Clock_Hint()
        {
            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            var groups = DataBundle.Shared.Manifest.groups;
            Pace.Speed = 3;
            screen.TestStart(groups[0], groups[1 % groups.Count], "normal", 7, 2);
            float t0 = Time.realtimeSinceStartup;
            while (!(screen.Prep.Ctrl && screen.GuideUi != null && screen.GuideUi.Visible))
            {
                if (screen.MulliganOpen) screen.TestKeepHand();
                Assert.Less(Time.realtimeSinceStartup - t0, 120f, "첫 준비에 말풍선이 뜨지 않았다");
                yield return null;
            }
            var g = screen.GuideUi;
            StringAssert.Contains("첫 판 안내 · 에테르 · 결정화", g.Text);
            var me = screen.Session.M.players[screen.Session.Me];
            bool canC = MatchFlow.CrysOpen(screen.Session.M, me);
            if (canC) Assert.IsTrue(g.GhostOn, "결정화할 수 있으면 손짓");
            // 말풍선 동안 시계 멈춤(컴퓨터 판)
            string c0 = screen.ClockText;
            float w0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - w0 < 2.2f) yield return null;
            Assert.AreEqual(c0, screen.ClockText, "말풍선이 떠 있으면 턴 시계가 멈춘다");
            // 다음 · 다음 … 알겠어요
            var titles = new List<string>();
            for (int i = 0; i < 12 && g.Visible; i++)
            {
                titles.Add(g.Text.Split('\n')[0]);
                g.Tap(g.NextRect.center);
                yield return null; yield return null;
            }
            Assert.IsFalse(g.Visible, "끝까지 넘기면 닫힌다: " + string.Join(" / ", titles));
            Assert.IsTrue(titles.Any(t => t.EndsWith("핸드")), string.Join(" / ", titles));
            Assert.IsTrue(titles.Last().EndsWith("준비 완료"), string.Join(" / ", titles));
            if (screen.Session.M.phase == "defPrep") Assert.IsTrue(titles.Any(t => t.Contains("처음 안내 · 방어 턴")), string.Join(" / ", titles));
            // 결정화 → 구슬 위에 Lv N · 손짓 한 번 배움
            if (canC)
            {
                var c = PrepCommand.Crystal(me.hand[0].uid);
                Assert.IsTrue(screen.Prep.Execute(c));
                yield return null;
                StringAssert.Contains("Lv " + MatchFlow.Ether(screen.Session.M, me), g.LevelText);
                Assert.AreEqual(1, PlayerPrefs.GetInt(FirstGuide.PrefTeach, 0));
            }
            Assert.AreEqual(0, PlayerPrefs.GetInt(FirstGuide.PrefOff, 0));
            // 다음 준비에서 안내 끄기
            screen.Prep.Execute(PrepCommand.Ready());
            var pilot = new AutoPilot(screen);
            t0 = Time.realtimeSinceStartup;
            while (!g.Visible && !screen.ResultOpen)
            {
                if (screen.MulliganOpen) screen.TestKeepHand();
                if (screen.Prep.Ask.Open) screen.Prep.Ask.Choose(1);
                Assert.Less(Time.realtimeSinceStartup - t0, 240f, "다음 말풍선이 오지 않았다");
                yield return null;
            }
            if (g.Visible)
            {
                g.Tap(g.OffRect.center); yield return null;
                Assert.IsFalse(g.Visible);
                Assert.AreEqual(1, PlayerPrefs.GetInt(FirstGuide.PrefDone, 0)); Assert.AreEqual(1, PlayerPrefs.GetInt(FirstGuide.PrefOff, 0));
                Assert.IsFalse(FirstGuide.HintOn, "안내를 끄면 손짓도 끔");
            }
        }
    }
}
