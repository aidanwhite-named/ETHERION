using UnityEngine;

namespace Etherion.Client
{
    // 4단계 Task 1: 연출 단계 — 끔 · 낮음 · 보통 · 화려함(etherion.pref.fx). PC 기본 화려함, 폰 기본 보통.
    //   Mult = 입자 수 비율. 끔이면 연출을 만들지 않고 걸음 길이 × OffPace(웹 FX_OFF_PACE).
    public enum FxLevel { Off = 0, Low = 1, Mid = 2, Rich = 3 }

    public static class FxTier
    {
        public const string Pref = "etherion.pref.fx";
        public const float OffPace = .55f;
        static FxLevel? cur;

        public static FxLevel Default { get { return Application.isMobilePlatform ? FxLevel.Mid : FxLevel.Rich; } }

        public static FxLevel Current
        {
            get
            {
                if (cur == null)
                {
                    var s = PlayerPrefs.GetString(Pref, "");
                    cur = s == "off" ? FxLevel.Off : s == "low" ? FxLevel.Low : s == "mid" ? FxLevel.Mid : s == "rich" ? FxLevel.Rich : Default;
                }
                return cur.Value;
            }
            set { cur = value; PlayerPrefs.SetString(Pref, Key(value)); }
        }

        public static string Key(FxLevel l) { return l == FxLevel.Off ? "off" : l == FxLevel.Low ? "low" : l == FxLevel.Mid ? "mid" : "rich"; }
        public static string Name(FxLevel l) { return l == FxLevel.Off ? "끔" : l == FxLevel.Low ? "낮음" : l == FxLevel.Mid ? "보통" : "화려함"; }
        public static FxLevel Next(FxLevel l) { return (FxLevel)(((int)l + 1) % 4); }

        public static bool On { get { return Current != FxLevel.Off; } }
        public static bool Rich { get { return Current == FxLevel.Rich; } }
        public static float Mult(FxLevel l) { return l == FxLevel.Off ? 0 : l == FxLevel.Low ? .35f : l == FxLevel.Mid ? .7f : 1; }
        public static float Mult() { return Mult(Current); }

        // 입자 n개 → 이 단계의 개수(끔 0, 그 밖은 1 이상)
        public static int Count(int n, FxLevel l) { if (l == FxLevel.Off || n <= 0) return 0; return Mathf.Max(1, Mathf.RoundToInt(n * Mult(l))); }
        public static int Count(int n) { return Count(n, Current); }

        // 시험 · 시연에서 단계를 잠깐 바꿀 때(저장하지 않음)
        public static void Override(FxLevel? l) { cur = l; }
    }
}
