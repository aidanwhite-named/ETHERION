using System;
using System.Globalization;

namespace Etherion.Core.Js
{
    // 형이 섞인 JS 값(능력 묶음 gift · 아이템 · t.gx의 값)을 상자(object)로 다룰 때의 JS 규칙.
    //   null = undefined(열쇠 없음) · bool · double(수) · string · 그 밖의 객체(StatSet · PinDef · 목록 …)
    public static class JsV
    {
        // JS 참 거짓(!!v)
        public static bool Truthy(object v)
        {
            if (v == null) return false;
            if (v is bool b) return b;
            if (v is double d) return d != 0 && !double.IsNaN(d);
            if (v is string s) return s.Length > 0;
            return true;
        }

        // v === true
        public static bool IsTrue(object v) { return v is bool b && b; }

        // typeof v === "number"
        public static bool IsNumber(object v) { return v is double; }

        // JS 단항 + (Number(v)). 객체는 NaN(이 엔진이 +로 읽는 자리에는 오지 않는다)
        public static double Num(object v)
        {
            if (v == null) return double.NaN;
            if (v is double d) return d;
            if (v is bool b) return b ? 1 : 0;
            if (v is string s) return StrToNum(s);
            return double.NaN;
        }

        // +v || 0
        public static double NumOr0(object v)
        {
            var n = Num(v);
            return n == 0 || double.IsNaN(n) ? 0 : n;
        }

        // JS 글 → 수(Number("…")): 앞뒤 빈칸을 지우고, 비면 0, 10진 수 글이 아니면 NaN
        public static double StrToNum(string s)
        {
            var t = s.Trim();
            if (t.Length == 0) return 0;
            double r;
            if (double.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out r)) return r;
            if (t == "Infinity" || t == "+Infinity") return double.PositiveInfinity;
            if (t == "-Infinity") return double.NegativeInfinity;
            return double.NaN;
        }

        // 템플릿 글자 `${v}` · String(v)
        public static string Str(object v)
        {
            if (v == null) return "undefined";
            if (v is bool b) return b ? "true" : "false";
            if (v is double d) return JsMath.NumberToString(d);
            if (v is int i) return JsMath.NumberToString(i);   // 상태 칸의 정수(int · int?) — 문화권과 상관없이 JS 글자 그대로
            if (v is string s) return s;
            return v.ToString();
        }

        // JsNumBool(데이터의 수 또는 참 거짓) → 상자
        public static object Box(JsNumBool v) { return v.IsBool ? (object)v.Bool : v.Number; }

        // 정수여야 하는 JS 수를 int로(엔진의 스탯 · 능력 수치). 정수가 아니면 던진다 — 조용히 자르지 않는다
        public static int Int(double v, string what)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v != Math.Floor(v) || v > int.MaxValue || v < int.MinValue)
                throw new InvalidOperationException(what + ": expected an integer, got " + JsMath.NumberToString(v));
            return JsMath.ToInt32(v);
        }
    }
}
