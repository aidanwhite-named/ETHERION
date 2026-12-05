using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.PlayTests
{
    // 6단계 Task 8: 컴퓨터 판을 끝까지 두면 다시보기가 남고(ReplayStore), 그것을 판 화면에서 다시 보면(보기 모드 — 입력 · 멀리건 창 · 저장 없음)
    //   같은 수(vlog) · 같은 턴 · 같은 승자로 끝난다. 코인 다시 던지기(자동 모드)도 기록대로 다시 들어간다.
    public sealed class ReplayTests
    {
        float speed0; string path;

        [SetUp] public void Up() { speed0 = Pace.Speed; AutoPilot.Prefs(); path = Path.Combine(Application.temporaryCachePath, "replays-test.json"); ReplayStore.PathOverride = path; ReplayStore.Clear(); }
        [TearDown] public void Down() { Pace.Speed = speed0; ResumeStore.Clear(); ReplayStore.Clear(); ReplayStore.PathOverride = null; }

        static string Log(Etherion.Core.State.Match m) { return ResumeStore.ToJson(ResumeStore.From(m.cfg, "x", m.vlog, 0)); }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Finished_Match_Replays_Same_On_Screen()
        {
            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            var groups = DataBundle.Shared.Manifest.groups;
            Pace.Speed = 3;
            screen.TestStart(groups[2 % groups.Count], groups[3 % groups.Count], "normal", 20261205, 2);
            var pilot = new AutoPilot(screen);
            float t0 = Time.realtimeSinceStartup;
            while (!screen.ResultOpen)
            {
                pilot.Step();
                Assert.Less(Time.realtimeSinceStartup - t0, 900f, "첫 판이 끝나지 않았다");
                yield return null;
            }
            var m0 = screen.Session.M; string log0 = Log(m0); int turn0 = m0.turn; int? win0 = m0.winner;
            var list = ReplayStore.All();
            Assert.AreEqual(1, list.Count, "끝난 판이 다시보기로 남음");
            var rec = list[0];
            Assert.AreEqual(turn0, rec.turn); Assert.AreEqual(win0 == 0, rec.won); Assert.AreEqual(m0.vlog.Count, rec.data.log.Count);

            bool exited = false; screen.ReplayExit = () => exited = true;
            screen.PlayReplay(rec);
            Assert.IsTrue(screen.Viewing); Assert.IsTrue(screen.Bar.Open); StringAssert.Contains("다시보기", screen.Bar.Text);
            Assert.IsTrue(screen.Bar.Press("speed:4")); Assert.AreEqual(4f, Pace.Speed);
            Assert.IsTrue(screen.Prep.Blocked(), "보기 모드는 판 입력을 막음");
            float t1 = Time.realtimeSinceStartup; int mullSeen = 0;
            while (!screen.ResultOpen)
            {
                if (screen.MulliganOpen) mullSeen++;
                Assert.IsNull(screen.Session.Error, "판 오류: " + screen.Session.Error);
                Assert.Less(Time.realtimeSinceStartup - t1, 900f, "다시보기가 끝나지 않았다 — 턴 " + screen.Session.M.turn + " · " + screen.Session.M.phase);
                yield return null;
            }
            var m1 = screen.Session.M;
            Assert.AreEqual(0, mullSeen, "멀리건 창은 열리지 않음");
            Assert.AreEqual(turn0, m1.turn, "같은 턴에 끝남"); Assert.AreEqual(win0, m1.winner, "같은 승자");
            Assert.AreEqual(log0, Log(m1), "같은 수를 같은 차례로 둠(코인 다시 던지기 포함)");
            Assert.AreEqual(1, ReplayStore.All().Count, "다시보기는 다시 남지 않음");
            Assert.IsNull(ResumeStore.Load(), "다시보기는 이어하기를 남기지 않음");
            // 6단계 Task 12: 라운드 고르기 — 막대의 + 로 라운드 2부터(그 앞은 단숨에 두고, 같은 판으로 끝남)
            int rounds = ReplayBar.Rounds(rec);
            if (rounds >= 2)
            {
                screen.PlayReplay(rec, 1, 4);
                Assert.IsTrue(screen.Bar.Press("round:+"), "라운드 + 단추");
                Assert.AreEqual(2, screen.SeekRound); Assert.IsTrue(screen.Seeking, "라운드 2 첫 턴까지 두는 중");
                float t2 = Time.realtimeSinceStartup;
                while (screen.Seeking) { Assert.Less(Time.realtimeSinceStartup - t2, 300f, "라운드까지 두지 못함"); yield return null; }
                Assert.GreaterOrEqual(screen.Session.M.turn, 3, "라운드 2 = 턴 3부터"); Assert.AreEqual(4f, Pace.Speed, "다 둔 뒤 고른 속도");
                StringAssert.Contains("라운드 <b>2</b>", screen.Bar.Text);
                while (!screen.ResultOpen) { Assert.IsNull(screen.Session.Error); Assert.Less(Time.realtimeSinceStartup - t2, 900f, "라운드 다시보기가 끝나지 않았다"); yield return null; }
                Assert.AreEqual(win0, screen.Session.M.winner, "라운드부터 봐도 같은 승자"); Assert.AreEqual(log0, Log(screen.Session.M));
            }
            Debug.Log("Replay: 턴 " + m1.turn + " · 수 " + m1.vlog.Count + " · 첫 판 " + (t1 - t0).ToString("0") + "초 · 다시보기(×4) " + (Time.realtimeSinceStartup - t1).ToString("0") + "초");
            screen.Bar.Press("exit");
            Assert.IsTrue(exited); Assert.IsFalse(screen.Viewing); Assert.AreEqual(3f, Pace.Speed, "다시보기 속도는 그 판에서만");
        }
    }
}
