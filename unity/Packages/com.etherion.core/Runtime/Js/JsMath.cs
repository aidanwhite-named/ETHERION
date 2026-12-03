using System;
using System.Globalization;

namespace Etherion.Core.Js
{
    // JS 숫자 연산을 그대로 옮긴 것(Math.imul · |0 · >>>0 · Math.round ...)
    public static class JsMath
    {
        public static int Imul(int a, int b) { return unchecked(a * b); }

        // JS ToInt32: NaN · ±Infinity → 0, 0쪽으로 자른 뒤 2^32로 나머지
        public static int ToInt32(double x)
        {
            return unchecked((int)ToUint32(x));   // js-ok: ToInt32 그 자체 — uint32 비트를 그대로 int32로
        }

        // JS a >>> n 을 다음 비트 연산(^ · | · Math.imul — 모두 ToInt32)에 넘길 때의 값: 부호 없이 민 비트를 int32로 본다
        public static int UshrBits(int a, int n) { return unchecked((int)((uint)a >> n)); }   // js-ok: >>>의 비트를 그대로 int32로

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

        // JS String(x) (ECMAScript Number::toString, 기수 10). 런타임의 "R" · 기본 짧은 꼴에 기대지 않는다(Mono · IL2CPP가 .NET과 다르다):
        // 정밀도 p = 1..17 차례로 "E{p-1}" 글을 만들어 다시 읽으면 x와 같은 가장 작은 p를 찾고, 그 숫자를 ECMAScript 꼴로 늘어놓는다.
        public static string NumberToString(double x)
        {
            if (double.IsNaN(x)) return "NaN";
            if (x == 0) return "0";   // -0도
            if (double.IsInfinity(x)) return x > 0 ? "Infinity" : "-Infinity";
            if (x < 0) return "-" + NumberToString(-x);
            // 2^53 아래 정수는 숫자 그대로가 가장 짧은 꼴이다(정확한 long 글)
            if (x < 9007199254740992.0 && Math.Floor(x) == x) return ((long)x).ToString(CultureInfo.InvariantCulture);   // js-ok: 정수값을 확인함

            string s; int n;
            ShortestDigits(x, out s, out n);
            int k = s.Length;
            if (k <= n && n <= 21) return s + new string('0', n - k);
            if (0 < n && n <= 21) return s.Substring(0, n) + "." + s.Substring(n);
            if (-6 < n && n <= 0) return "0." + new string('0', -n) + s;
            int e = n - 1;
            string es = (e < 0 ? "-" : "+") + Math.Abs(e).ToString(CultureInfo.InvariantCulture);
            return k == 1 ? s + "e" + es : s.Substring(0, 1) + "." + s.Substring(1) + "e" + es;
        }

        // x(> 0, 유한) = s × 10^(n − k), k = s의 자릿수가 가장 작게. 같은 k에서 되돌아오는 후보가 여럿이면 x에 가장 가까운 것.
        static void ShortestDigits(double x, out string digits, out int n)
        {
            for (int p = 1; p <= 17; p++)
            {
                string f = x.ToString("E" + (p - 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);   // d.ddd…E+xxx
                int ei = f.IndexOf('E');
                long m = long.Parse(f.Substring(0, ei).Replace(".", ""), NumberStyles.None, CultureInfo.InvariantCulture);   // p자리
                int q = int.Parse(f.Substring(ei + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) - (p - 1);   // x ≈ m × 10^q
                // E 글은 p자리 가운데 x에 가장 가까운 수다. 2의 거듭제곱 바로 위처럼 아래쪽 간격이 좁은 곳에서는 그것이 되돌아오지 않고
                // 바로 옆(m ± 1)이 되돌아올 수 있다 — 그러면 그것이 이 자릿수의 답이다(볼록한 구간이라 둘 다일 수는 없다)
                if (RoundTrips(m, q, x)) { Normalize(m, q, out digits, out n); return; }
                if (RoundTrips(m + 1, q, x)) { Normalize(m + 1, q, out digits, out n); return; }
                if (m > 1 && RoundTrips(m - 1, q, x)) { Normalize(m - 1, q, out digits, out n); return; }
            }
            throw new InvalidOperationException("NumberToString: no round-trip precision for " + x.ToString("E16", CultureInfo.InvariantCulture));
        }

        static bool RoundTrips(long m, int q, double x)
        {
            double y;
            return double.TryParse(m.ToString(CultureInfo.InvariantCulture) + "E" + q.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out y) && y == x;
        }

        static void Normalize(long m, int q, out string digits, out int n)
        {
            string s = m.ToString(CultureInfo.InvariantCulture);
            int end = s.Length;
            while (end > 1 && s[end - 1] == '0') { end--; q++; }
            digits = s.Substring(0, end);
            n = digits.Length + q;
        }
    }
}
