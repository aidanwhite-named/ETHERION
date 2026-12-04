using System;

namespace Etherion.Client
{
    // 3단계 Task 8: 멀리건 · 턴 시계(순수 — 가짜 시계로 시험). 초 단위.
    //   Tick(dt, running): running일 때만 흐른다(창이 열렸거나 드로우 중이면 멈춤). 시간이 다 되면 TimeUp이 한 번만 참.
    public sealed class Countdown
    {
        public readonly float limit;
        public float Elapsed { get; private set; }
        public bool Running { get; private set; }
        bool fired;

        public Countdown(float limitSeconds) { limit = limitSeconds; }

        public float Left { get { return Math.Max(0, limit - Elapsed); } }
        public bool Low { get { return Left <= 10; } }
        public bool Urgent { get { return Left <= 5; } }
        public bool Done { get { return fired; } }

        // 한 번에 1.1초보다 많이 흐르지 않는다(웹 Math.min(1100, …) — 멈췄다 돌아온 프레임)
        // 돌려주는 값: 이번 Tick에 시간이 다 됐으면 참(한 번만)
        public bool Tick(float dt, bool running)
        {
            Running = running;
            if (fired) return false;
            if (running) Elapsed += Math.Min(1.1f, Math.Max(0, dt));
            if (Elapsed >= limit) { fired = true; return true; }
            return false;
        }

        public void Reset() { Elapsed = 0; fired = false; }

        // "0:46" — 남은 초를 올림
        public string Text { get { int t = (int)Math.Ceiling(Left); return t / 60 + ":" + (t % 60).ToString("00"); } }
    }

    public static class Clocks
    {
        public const float MulliganLimit = 20;   // MULL_LIMIT_MS
        public const float TurnLimit = 46;       // TURN_LIMIT_MS
        public static Countdown Mulligan() { return new Countdown(MulliganLimit); }
        public static Countdown Turn() { return new Countdown(TurnLimit); }
    }

    // 연출 박자(T(ms) = ms / speed, GJ:25). SPEEDS GJ:18
    public static class Pace
    {
        public static readonly float[] Speeds = { .5f, 1, 1.5f, 2, 3 };
        public static float Speed = 1;
        public static float T(float ms) { return ms / 1000f / Speed; }
        // 띠: 길이 ÷ max(1, speed × 0.75)
        public static float Banner(float ms) { return ms / 1000f / Math.Max(1, Speed * .75f); }
        public static float Next(float s) { int i = Array.IndexOf(Speeds, s); return Speeds[(i + 1) % Speeds.Length]; }

        // 드로우(DRAW_T GJ:3697)
        public const float DrawFly = 640, DrawGap = 150, ShuffleWait = 620, HandAfter = 280, ClockAfter = 1000;
        // 컴퓨터 준비 쉼(aiPrep GJ:786-834): 처음 500 · 결정화/소각 320 · 내기/장착 420 · 끝 350
        public static float AiBeat(string fn)
        {
            switch (fn)
            {
                case "actCrystal": case "actBurnField": case "actBurnHand": return 320;
                case "actPlace": case "actEquip": return 420;
                default: return 350;
            }
        }
        public const float AiStart = 500, AiEnd = 350, AfterCombat = 700, BeforeResult = 500, FirstBanner = 1500, BannerBase = 1150;
    }
}
