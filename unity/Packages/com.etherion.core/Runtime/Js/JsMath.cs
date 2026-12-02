using System;

namespace Etherion.Core.Js
{
    // JS 숫자 연산을 그대로 옮긴 것(Math.imul · |0 · >>>0 · Math.round ...)
    public static class JsMath
    {
        public static int Imul(int a, int b) { return unchecked(a * b); }

        // JS ToInt32: NaN · ±Infinity → 0, 0쪽으로 자른 뒤 2^32로 나머지
        public static int ToInt32(double x)
        {
            return unchecked((int)ToUint32(x));
        }

        public static uint ToUint32(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
            double t = Math.Truncate(x);
            double m = t % 4294967296.0;      // 부호는 t를 따름, 정확한 연산
            if (m < 0) m += 4294967296.0;     // [-2^32, 0) + 2^32 는 정확(정수 < 2^53)
            return (uint)m;
        }

        // JS Math.round: floor(x + 0.5) 이되 0.49999999999999994 → 0, [-0.5, 0) → -0
        public static double Round(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            double r = Math.Floor(x);
            double res = (x - r >= 0.5) ? r + 1 : r;
            if (res == 0 && (x < 0 || double.IsNegative(x))) return -0.0;
            return res;
        }

        public static double Floor(double x) { return Math.Floor(x); }
        public static double Ceil(double x) { return Math.Ceiling(x); }
        public static double Trunc(double x) { return Math.Truncate(x); }
        public static int FloorInt(double x) { return ToInt32(Math.Floor(x)); }
        public static int RoundInt(double x) { return ToInt32(Round(x)); }
    }
}
