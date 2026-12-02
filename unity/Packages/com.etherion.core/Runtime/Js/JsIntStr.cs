using System;
using System.Globalization;

namespace Etherion.Core.Js
{
    // JS에서 정수 이거나 string 인 값 — 전투 기록의 대상(fx.tgt · floats[i][0]): 유닛 uid 또는 자리 이름("life0" · "crys1").
    // canon은 정수면 수, 아니면 문자열로 쓴다(7 과 "7" 은 다른 값). 기본값(default) = 정수 0.
    public readonly struct JsIntStr : IEquatable<JsIntStr>
    {
        public readonly bool IsString;
        public readonly int Int;      // !IsString 일 때
        public readonly string Str;   // IsString 일 때

        JsIntStr(bool isString, int n, string s) { IsString = isString; Int = n; Str = s; }

        public static JsIntStr FromInt(int n) { return new JsIntStr(false, n, null); }
        public static JsIntStr FromString(string s)
        {
            if (s == null) throw new ArgumentNullException("s", "JsIntStr: string must not be null");
            return new JsIntStr(true, 0, s);
        }
        public static implicit operator JsIntStr(int n) { return FromInt(n); }
        public static implicit operator JsIntStr(string s) { return FromString(s); }

        // JS의 ===
        public bool Equals(JsIntStr o) { return IsString == o.IsString && (IsString ? string.Equals(Str, o.Str, StringComparison.Ordinal) : Int == o.Int); }
        public override bool Equals(object obj) { return obj is JsIntStr && Equals((JsIntStr)obj); }
        public override int GetHashCode() { return IsString ? StringComparer.Ordinal.GetHashCode(Str) : Int; }
        public static bool operator ==(JsIntStr a, JsIntStr b) { return a.Equals(b); }
        public static bool operator !=(JsIntStr a, JsIntStr b) { return !a.Equals(b); }

        // JS의 String(x) (game.js가 String(fx.tgt)로 견준다)
        public override string ToString() { return IsString ? Str : Int.ToString(CultureInfo.InvariantCulture); }
    }
}
