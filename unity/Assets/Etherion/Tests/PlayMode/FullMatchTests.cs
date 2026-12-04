using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.PlayTests
{
    // 3단계 Task 13: Match.unity에서 사람 쪽을 자동 입력으로 두어 결과 창까지 — 오류 로그가 나오면 시험 틀(LogAssert)이 실패시킨다.
    public sealed class FullMatchTests
    {
        float speed0;

        [SetUp] public void Up() { speed0 = Pace.Speed; AutoPilot.Prefs(); }
        [TearDown] public void Down() { Pace.Speed = speed0; ResumeStore.Clear(); }

        [UnityTest, Timeout(1200000)]
        public IEnumerator FullMatch_ThroughScreen_Completes([Values("normal", "hard")] string level)
        {
            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            var groups = DataBundle.Shared.Manifest.groups;
            Pace.Speed = 3;
            screen.TestStart(groups[0], groups[1 % groups.Count], level, level == "hard" ? 20261204 : 7, 2);
            var pilot = new AutoPilot(screen);
            float t0 = Time.realtimeSinceStartup;
            while (!screen.ResultOpen)
            {
                pilot.Step();
                Assert.Less(Time.realtimeSinceStartup - t0, 1100f, "결과 창까지 가지 못했다 — 턴 " + screen.Session.M.turn + " · " + screen.Session.M.phase);
                yield return null;
            }
            var m = screen.Session.M;
            Assert.AreEqual("over", m.phase);
            Assert.IsFalse(string.IsNullOrEmpty(screen.ResultHead));
            Assert.Greater(pilot.Readies, 0, "사람 쪽이 한 번도 준비 완료를 하지 않았다");
            Debug.Log("FullMatch " + level + ": 턴 " + m.turn + " · 놓기/결정 " + pilot.Acts + " · 준비 " + pilot.Readies + " · " + (Time.realtimeSinceStartup - t0).ToString("0") + "초 · " + screen.ResultHead);
        }
    }
}
