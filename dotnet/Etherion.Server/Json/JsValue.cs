using System;
using System.Globalization;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Json
{
    // JToken 위의 JS 뜻 (서버 쪽 — 설정 · 요청 몸 읽기에 쓰는 것만)
    public static class JsValue
    {
        // JS 참 거짓: undefined · null · false · 0 · NaN · "" 이 거짓
        public static bool Truthy(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Null: case JTokenType.Undefined: return false;
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: case JTokenType.Float: { double d = JsJson.NumberOf((JValue)t); return d != 0 && !double.IsNaN(d); }
                case JTokenType.String: return ((string)t).Length > 0;
                default: return true;
            }
        }

        // String(x) — undefined는 "undefined"
        public static string Str(JToken t)
        {
            if (t == null || t.Type == JTokenType.Undefined) return "undefined";
            switch (t.Type)
            {
                case JTokenType.Null: return "null";
                case JTokenType.String: return (string)t;
                case JTokenType.Boolean: return (bool)t ? "true" : "false";
                case JTokenType.Integer: case JTokenType.Float: return JsMath.NumberToString(JsJson.NumberOf((JValue)t));
                case JTokenType.Array:
                {
                    var a = (JArray)t; var parts = new string[a.Count];
                    for (int i = 0; i < a.Count; i++) parts[i] = a[i] == null || a[i].Type == JTokenType.Null || a[i].Type == JTokenType.Undefined ? "" : Str(a[i]);
                    return string.Join(",", parts);
                }
                default: return "[object Object]";
            }
        }

        // +x (ToNumber)
        public static double Num(JToken t)
        {
            if (t == null || t.Type == JTokenType.Undefined) return double.NaN;
            switch (t.Type)
            {
                case JTokenType.Null: return 0;
                case JTokenType.Boolean: return (bool)t ? 1 : 0;
                case JTokenType.Integer: case JTokenType.Float: return JsJson.NumberOf((JValue)t);
                case JTokenType.String: return Num((string)t);
                default: return Num(Str(t));
            }
        }

        // +"글" (StringToNumber)
        public static double Num(string s)
        {
            if (s == null) return double.NaN;
            s = Trim(s);
            if (s.Length == 0) return 0;
            if (s.Length > 2 && s[0] == '0' && (s[1] == 'x' || s[1] == 'X' || s[1] == 'o' || s[1] == 'O' || s[1] == 'b' || s[1] == 'B'))
            {
                int radix = s[1] == 'x' || s[1] == 'X' ? 16 : s[1] == 'o' || s[1] == 'O' ? 8 : 2;
                double v = 0;
                for (int i = 2; i < s.Length; i++)
                {
                    int h = Digit(s[i]);
                    if (h < 0 || h >= radix) return double.NaN;
                    v = v * radix + h;
                }
                return v;
            }
            string body = s[0] == '+' || s[0] == '-' ? s.Substring(1) : s;
            if (body == "Infinity") return s[0] == '-' ? double.NegativeInfinity : double.PositiveInfinity;
            foreach (char c in body) if (!(c >= '0' && c <= '9' || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-')) return double.NaN;
            double r;
            return double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out r) ? r : double.NaN;
        }

        static int Digit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'z') return c - 'a' + 10;
            if (c >= 'A' && c <= 'Z') return c - 'A' + 10;
            return -1;
        }

        // JS 공백(String.prototype.trim · 정규식 \s): WhiteSpace + LineTerminator
        public static bool IsJsSpace(char c)
        {
            switch (c)
            {
                case '\t': case '\n': case '\v': case '\f': case '\r': case ' ': case '\u00a0': case '\u1680':
                case '\u2028': case '\u2029': case '\u202f': case '\u205f': case '\u3000': case '\ufeff':
                    return true;
            }
            return c >= '\u2000' && c <= '\u200a';
        }

        public static string Trim(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && IsJsSpace(s[a])) a++;
            while (b > a && IsJsSpace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        // 숫자를 JToken으로: 정수면 long(쓸 때 글이 같다)
        public static JValue NumToken(double d)
        {
            if (!double.IsNaN(d) && !double.IsInfinity(d) && Math.Floor(d) == d && Math.Abs(d) < 9007199254740992.0 && !(d == 0 && double.IsNegative(d)))
                return new JValue(Convert.ToInt64(d));
            return new JValue(d);
        }

        // 글 또는 null → JToken (Newtonsoft의 (JToken)(string)null은 글 꼴의 빈 값이라 쓰기에서 깨진다)
        public static JToken S(string s) { return s == null ? JValue.CreateNull() : new JValue(s); }

        public static bool Own(JObject o, string k) { return o != null && o.Property(k, StringComparison.Ordinal) != null; }

        // `+x || 0` — NaN · 0 · -0이면 0
        public static double NumOr0(JToken t) { double d = Num(t); return double.IsNaN(d) || d == 0 ? 0 : d; }

        // s.replace(/\s+/g, " ") — JS 공백이 이어진 곳을 빈칸 하나로
        public static string Collapse(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            bool sp = false;
            foreach (char c in s)
            {
                if (IsJsSpace(c)) { if (!sp) sb.Append(' '); sp = true; }
                else { sb.Append(c); sp = false; }
            }
            return sb.ToString();
        }

        // s.slice(0, n) — UTF-16 단위
        public static string Slice(string s, int n) { return s.Length > n ? s.Substring(0, n) : s; }

        // s.toUpperCase() — 글자마다 (ß는 SS)
        public static string Upper(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var r in s.EnumerateRunes()) sb.Append(r.Value == 0xDF ? "SS" : System.Text.Rune.ToUpperInvariant(r).ToString());
            return sb.ToString();
        }
    }
}
