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
            System.GC.Collect();
            for (int i = 0; i < 10; i++) yield return null;   // 앞 시험이 남긴 정리가 끝나게
            var screen = MatchScreen.Live;
            var groups = DataBundle.Shared.Manifest.groups;
            Pace.Speed = 3;
            screen.TestStart(groups[0], groups[1 % groups.Count], "hard", 99, AiHardSims);
            var pilot = new AutoPilot(screen);
            int thinks = 0, frames = 0; float worst = 0, t0 = Time.realtimeSinceStartup;
            var all = new System.Collections.Generic.List<float>();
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
                if (thinking && was && screen.Session.AiThinking) { frames++; all.Add(ms); if (ms > worst) worst = ms; }
                was = thinking;
                pilot.Step();
                Assert.Less(Time.realtimeSinceStartup - t0, 850f, "시간 안에 생각 20번을 보지 못했다");
            }
            all.Sort();
            int over = all.FindAll(x => x > 50f).Count;
            float p99 = all.Count > 0 ? all[Mathf.Min(all.Count - 1, (int)(all.Count * .99f))] : 0;
            Debug.Log("Perf: 생각 " + thinks + "번 · 잰 프레임 " + frames + " · 99% " + p99.ToString("0.0") + "ms · 가장 긴 프레임 " + worst.ToString("0.0") + "ms · 50ms 넘음 " + over);
            Assert.Greater(frames, 0, "생각하는 동안의 프레임을 하나도 재지 못했다");
            // 4단계: 여러 시험을 이어 돌리면 에디터 GC로 한 프레임이 튈 때가 있다 — 99%가 50ms 이하, 넘는 프레임은 둘까지
            Assert.LessOrEqual(p99, 50f, "생각하는 동안 긴 프레임(99%)");
            Assert.LessOrEqual(over, 2, "생각하는 동안 50ms 넘는 프레임이 잦다");
        }

        // 4단계 Task 9: 연출 화려함으로 판을 두며(속도 ×1 — 연출이 다 나옴) 전투 재생 중 프레임을 잰다. 9장 기준 33ms.
        //   에디터 GC · 첫 그림 굽기로 튀는 한두 프레임이 있어 99번째 백분위수 ≤ 33ms, 가장 긴 프레임 ≤ 66ms로 본다(값은 로그에).
        [UnityTest, Timeout(900000)]
        public IEnumerator Perf_RichFx_NoLongFrame()
        {
            FxTier.Override(FxLevel.Rich);
            try
            {
                yield return AutoPilot.Load();
                var screen = MatchScreen.Live;
                var groups = DataBundle.Shared.Manifest.groups;
                Pace.Speed = 1;
                screen.TestStart(groups[2 % groups.Count], groups[3 % groups.Count], "normal", 7, 2);
                var pilot = new AutoPilot(screen);
                var ms = new System.Collections.Generic.List<float>();
                int combats = 0, peak = 0; bool was = false; float t0 = Time.realtimeSinceStartup;
                var sw = new System.Diagnostics.Stopwatch();
                while (combats < 5 && !screen.ResultOpen)
                {
                    bool fight = screen.Session != null && screen.Session.Combat != null;
                    if (fight && !was) combats++;
                    sw.Restart();
                    yield return null;
                    float f = (float)sw.Elapsed.TotalMilliseconds;
                    if (fight && was) { ms.Add(f); peak = Mathf.Max(peak, screen.Board.Fx.Live); }
                    was = fight;
                    pilot.Step();
                    Assert.Less(Time.realtimeSinceStartup - t0, 850f, "시간 안에 전투 5번을 보지 못했다");
                }
                ms.Sort();
                Assert.Greater(ms.Count, 30, "전투 프레임을 충분히 재지 못했다");
                float p99 = ms[Mathf.Min(ms.Count - 1, (int)(ms.Count * .99f))], worst = ms[ms.Count - 1];
                Debug.Log("Perf 연출: 전투 " + combats + "번 · 프레임 " + ms.Count + " · 99% " + p99.ToString("0.0") + "ms · 가장 긴 " + worst.ToString("0.0") + "ms · 33ms 넘음 " + ms.FindAll(x => x > 33f).Count + " · 입자 최대 " + peak);
                Assert.Greater(peak, 0, "화려함인데 입자가 없다");
                Assert.LessOrEqual(p99, 33f, "연출 중 긴 프레임(99%)");
                Assert.LessOrEqual(ms.FindAll(x => x > 66f).Count, 2, "연출 중 아주 긴 프레임이 잦다");
            }
            finally { FxTier.Override(null); System.GC.Collect(); System.GC.WaitForPendingFinalizers(); }
        }

        // 연출 시연(원소 9 × 한 바퀴)도 같은 기준
        [UnityTest, Timeout(600000)]
        public IEnumerator Perf_FxDemo_NoLongFrame()
        {
            FxTier.Override(FxLevel.Rich);
            try
            {
                yield return AutoPilot.Load();
                var screen = MatchScreen.Live;
                screen.TestOpenDemo();
                var demo = screen.Demo;
                var ms = new System.Collections.Generic.List<float>();
                var sw = new System.Diagnostics.Stopwatch();
                int peak = 0;
                for (int e = 0; e < FxDemo.Elements.Length; e++)
                {
                    demo.Go(e);
                    for (int i = 0; i < 3; i++) yield return null;   // 카드 그림 굽기
                    float start = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - start < FxDemo.Loop * .9f / 2)
                    {
                        sw.Restart(); yield return null; ms.Add((float)sw.Elapsed.TotalMilliseconds); peak = Mathf.Max(peak, demo.Kit.Live);
                    }
                }
                ms.Sort();
                float p99 = ms[Mathf.Min(ms.Count - 1, (int)(ms.Count * .99f))], worst = ms[ms.Count - 1];
                Debug.Log("Perf 시연: 프레임 " + ms.Count + " · 99% " + p99.ToString("0.0") + "ms · 가장 긴 " + worst.ToString("0.0") + "ms · 33ms 넘음 " + ms.FindAll(x => x > 33f).Count + " · 입자 최대 " + peak);
                demo.Hide();
                Assert.Greater(peak, 50);
                Assert.LessOrEqual(p99, 33f, "시연 중 긴 프레임(99%)");
                Assert.LessOrEqual(ms.FindAll(x => x > 66f).Count, 2, "시연 중 아주 긴 프레임이 잦다");
            }
            finally { FxTier.Override(null); System.GC.Collect(); System.GC.WaitForPendingFinalizers(); }
        }

        const int AiHardSims = Etherion.Core.Ai.AiHard.HARD.sims;
    }
}
