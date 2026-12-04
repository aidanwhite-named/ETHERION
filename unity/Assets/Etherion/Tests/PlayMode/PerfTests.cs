using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.PlayTests
{
    // 3단계 Task 13: 어려움 컴퓨터(기본 sims 10)가 작업 스레드에서 생각하는 동안 화면 프레임이 50ms를 넘지 않는다.
    //   폰 기준(9장 60fps) 측정은 사용자 기기에서 — 여기서는 에디터 PlayMode.
    public sealed class PerfTests
    {
        float speed0;

        [SetUp] public void Up() { speed0 = Pace.Speed; AutoPilot.Prefs(); }
        [TearDown] public void Down() { Pace.Speed = speed0; ResumeStore.Clear(); }

        [UnityTest, Timeout(900000)]
        public IEnumerator Perf_HardAiThinking_NoLongFrame()
        {
            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            var groups = DataBundle.Shared.Manifest.groups;
            Pace.Speed = 3;
            screen.TestStart(groups[0], groups[1 % groups.Count], "hard", 99, AiHardSims);
            var pilot = new AutoPilot(screen);
            int thinks = 0, frames = 0; float worst = 0, t0 = Time.realtimeSinceStartup;
            bool was = false;
            var sw = new System.Diagnostics.Stopwatch();
            while (thinks < 20 && !screen.ResultOpen)
            {
                bool thinking = screen.Session.AiThinking;
                if (thinking && !was) thinks++;
                sw.Restart();
                yield return null;
                float ms = (float)sw.Elapsed.TotalMilliseconds;
                // 생각이 이어지던 프레임만 잰다(생각 시작 · 결과가 들어오는 프레임은 판 바뀜 그리기라 따로)
                if (thinking && was && screen.Session.AiThinking) { frames++; if (ms > worst) worst = ms; }
                was = thinking;
                pilot.Step();
                Assert.Less(Time.realtimeSinceStartup - t0, 850f, "시간 안에 생각 20번을 보지 못했다");
            }
            Debug.Log("Perf: 생각 " + thinks + "번 · 잰 프레임 " + frames + " · 가장 긴 프레임 " + worst.ToString("0.0") + "ms");
            Assert.Greater(frames, 0, "생각하는 동안의 프레임을 하나도 재지 못했다");
            Assert.LessOrEqual(worst, 50f, "생각하는 동안 긴 프레임");
        }

        const int AiHardSims = Etherion.Core.Ai.AiHard.HARD.sims;
    }
}
