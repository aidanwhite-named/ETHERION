using System;
using System.Collections.Generic;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 9: 작은 트윈 도우미 — 지연 · 길이 · 매 프레임 apply(0..1) · 끝에 done. 에셋 스토어 트윈 팩은 4단계.
    //   Tick을 부르는 쪽(CombatPlayer)이 시간을 쥔다 — 시험은 큰 dt로 단숨에 끝낼 수 있다.
    public sealed class Tweens
    {
        sealed class T { public float delay, dur, t; public Action<float> apply; public Action done; public bool started; }
        readonly List<T> list = new List<T>();

        public int Count { get { return list.Count; } }

        public void Add(float delay, float dur, Action<float> apply, Action done = null)
        {
            list.Add(new T { delay = Mathf.Max(0, delay), dur = Mathf.Max(.0001f, dur), apply = apply, done = done });
        }

        // 지연 뒤 한 번만
        public void At(float delay, Action a) { Add(delay, .0001f, null, a); }

        public void Tick(float dt)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i]; float d = dt;
                if (t.delay > 0) { t.delay -= d; if (t.delay > 0) continue; d = -t.delay; t.delay = 0; }
                t.t = Mathf.Min(t.dur, t.t + d);
                if (t.apply != null) t.apply(t.t / t.dur);
            }
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var t = list[i];
                if (t.delay <= 0 && t.t >= t.dur) { list.RemoveAt(i); if (t.done != null) t.done(); }
            }
        }

        public void Clear() { list.Clear(); }

        public static float EaseOut(float k) { return 1 - (1 - k) * (1 - k) * (1 - k); }
        public static float EaseInOut(float k) { return k < .5f ? 4 * k * k * k : 1 - Mathf.Pow(-2 * k + 2, 3) / 2; }
        // 0 → 1 → 0 (튀었다 돌아옴)
        public static float Bump(float k) { return Mathf.Sin(k * Mathf.PI); }
    }
}
