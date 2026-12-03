using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // JS JSON.stringify · JSON.parse를 JToken 위에서 그대로 (서버 계획 S2).
    //   쓰기: 키 차례 그대로(단 JS 객체처럼 배열 번호 키 "0" "1" … 는 숫자 차례로 맨 앞), 한글 · U+2028/2029 · DEL은 그대로,
    //         " \ 와 0x20 아래 제어 글자만 이스케이프(\b \f \n \r \t 외에는 \u00xx 소문자), 짝 없는 서로게이트는 \udxxx,
    //         숫자는 JsMath.NumberToString(-0 → "0"), NaN · Infinity → null.
    //   읽기: JSON.parse처럼 엄격하게(작은따옴표 · 주석 · 끝 쉼표 · NaN 글자 없음). 같은 키가 또 나오면 뒤 값이 이기고 자리는 처음 자리.
    //         정수 글이고 |값| < 2^53이면 long, 아니면 double(-0 포함) — 쓸 때는 둘 다 같은 숫자 글이 된다.
    public static class JsJson
    {
        // 읽기 깊이 상한 — 이보다 깊으면 FormatException (JS는 훨씬 깊이 읽는다 — QUIRKS 서버 절)
        public const int MaxDepth = 512;

        public static string Stringify(JToken t) { return Stringify(t, null); }

        // gap: JSON.stringify(x, null, gap)의 gap ("  " 등). null · ""이면 한 줄. 값이 undefined면 null을 돌려준다(JS undefined)
        public static string Stringify(JToken t, string gap)
        {
            var sb = new StringBuilder();
            if (!Write(sb, t, string.IsNullOrEmpty(gap) ? null : gap, "")) return null;
            return sb.ToString();
        }

        // JS 객체로 읽었을 때의 키 차례: 배열 번호(0 ~ 2^32-2의 정규 글)는 숫자 차례로 먼저, 나머지는 넣은 차례
        public static List<JProperty> KeyOrder(JObject o)
        {
            var idx = new List<JProperty>();
            var rest = new List<JProperty>();
            foreach (var p in o.Properties()) (IsArrayIndex(p.Name) ? idx : rest).Add(p);
            if (idx.Count == 0) return rest;
            JsSort.Stable(idx, (a, b) => IndexValue(a.Name).CompareTo(IndexValue(b.Name)));
            idx.AddRange(rest);
            return idx;
        }

        public static bool IsArrayIndex(string k)
        {
            if (k.Length == 0 || k.Length > 10) return false;
            if (k[0] == '0') return k.Length == 1;
            for (int i = 0; i < k.Length; i++) if (k[i] < '0' || k[i] > '9') return false;
            return IndexValue(k) <= 4294967294L;
        }

        static long IndexValue(string k) { return long.Parse(k, NumberStyles.None, CultureInfo.InvariantCulture); }

        // 숫자 JValue → JS 숫자(double)
        public static double NumberOf(JValue v)
        {
            switch (v.Value)
            {
                case double d: return d;
                case long l: return l;
                case int i: return i;
                case float f: return f;
                case decimal m: return double.Parse(m.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
                case BigInteger b: return double.Parse(b.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
                case ulong u: return u;
                case uint u2: return u2;
                case short s: return s;
                case byte by: return by;
                default: return Convert.ToDouble(v.Value, CultureInfo.InvariantCulture);
            }
        }

        static bool Write(StringBuilder sb, JToken t, string gap, string indent)
        {
            if (t == null) { sb.Append("null"); return true; }
            switch (t.Type)
            {
                case JTokenType.Object: WriteObject(sb, (JObject)t, gap, indent); return true;
                case JTokenType.Array: WriteArray(sb, (JArray)t, gap, indent); return true;
                case JTokenType.Undefined: return false;
                case JTokenType.Null: sb.Append("null"); return true;
                case JTokenType.Boolean: sb.Append((bool)((JValue)t).Value ? "true" : "false"); return true;
                case JTokenType.Integer:
                case JTokenType.Float:
                {
                    double d = NumberOf((JValue)t);
                    sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : JsMath.NumberToString(d));
                    return true;
                }
                case JTokenType.String: Quote(sb, (string)((JValue)t).Value); return true;
                case JTokenType.Raw: sb.Append(((JValue)t).Value); return true;
                case JTokenType.Property: return Write(sb, ((JProperty)t).Value, gap, indent);
                default:
                {
                    var v = t as JValue;
                    if (v == null || v.Value == null) { sb.Append("null"); return true; }
                    Quote(sb, Convert.ToString(v.Value, CultureInfo.InvariantCulture));
                    return true;
                }
            }
        }

        static void WriteObject(StringBuilder sb, JObject o, string gap, string indent)
        {
            string inner = gap == null ? null : indent + gap;
            bool any = false;
            sb.Append('{');
            foreach (var p in KeyOrder(o))
            {
                if (p.Value != null && p.Value.Type == JTokenType.Undefined) continue;
                if (any) sb.Append(',');
                if (gap != null) sb.Append('\n').Append(inner);
                Quote(sb, p.Name);
                sb.Append(gap == null ? ":" : ": ");
                Write(sb, p.Value, gap, inner);
                any = true;
            }
            if (any && gap != null) sb.Append('\n').Append(indent);
            sb.Append('}');
        }

        static void WriteArray(StringBuilder sb, JArray a, string gap, string indent)
        {
            string inner = gap == null ? null : indent + gap;
            sb.Append('[');
            for (int i = 0; i < a.Count; i++)
            {
                if (i > 0) sb.Append(',');
                if (gap != null) sb.Append('\n').Append(inner);
                if (!Write(sb, a[i], gap, inner)) sb.Append("null");
            }
            if (a.Count > 0 && gap != null) sb.Append('\n').Append(indent);
            sb.Append(']');
        }

        public static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            Quote(sb, s);
            return sb.ToString();
        }

        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); continue;
                    case '\\': sb.Append("\\\\"); continue;
                    case '\b': sb.Append("\\b"); continue;
                    case '\f': sb.Append("\\f"); continue;
                    case '\n': sb.Append("\\n"); continue;
                    case '\r': sb.Append("\\r"); continue;
                    case '\t': sb.Append("\\t"); continue;
                }
                if (c < 0x20) { Hex(sb, c); continue; }
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c).Append(s[i + 1]); i++; continue; }
                    Hex(sb, c); continue;
                }
                if (char.IsLowSurrogate(c)) { Hex(sb, c); continue; }
                sb.Append(c);
            }
            sb.Append('"');
        }

        static void Hex(StringBuilder sb, char c)
        {
            sb.Append("\\u").Append(((ushort)c).ToString("x4", CultureInfo.InvariantCulture));
        }

        // ---------- 읽기 (JSON.parse) ----------

        public static JToken Parse(string s)
        {
            if (s == null) throw new FormatException("JSON: null");
            int i = 0;
            Ws(s, ref i);
            var v = Value(s, ref i, 0);
            Ws(s, ref i);
            if (i != s.Length) throw Bad(s, i);
            return v;
        }

        static FormatException Bad(string s, int i)
        {
            return new FormatException(i >= s.Length ? "Unexpected end of JSON input" : "Unexpected token in JSON at position " + i.ToString(CultureInfo.InvariantCulture));
        }

        static void Ws(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') i++;
                else break;
            }
        }

        static JToken Value(string s, ref int i, int depth)
        {
            if (i >= s.Length) throw Bad(s, i);
            char c = s[i];
            switch (c)
            {
                case '{': return Obj(s, ref i, depth + 1);
                case '[': return Arr(s, ref i, depth + 1);
                case '"': return new JValue(Str(s, ref i));
                case 't': Word(s, ref i, "true"); return new JValue(true);
                case 'f': Word(s, ref i, "false"); return new JValue(false);
                case 'n': Word(s, ref i, "null"); return JValue.CreateNull();
            }
            if (c == '-' || (c >= '0' && c <= '9')) return Num(s, ref i);
            throw Bad(s, i);
        }

        static void Word(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0 || i + w.Length > s.Length) throw Bad(s, i);
            i += w.Length;
        }

        static JObject Obj(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("JSON: too deep");
            var o = new JObject();
            i++;
            Ws(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return o; }
            while (true)
            {
                Ws(s, ref i);
                if (i >= s.Length || s[i] != '"') throw Bad(s, i);
                string k = Str(s, ref i);
                Ws(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Bad(s, i);
                i++;
                Ws(s, ref i);
                var v = Value(s, ref i, depth);
                var old = o.Property(k, StringComparison.Ordinal);
                if (old != null) old.Value = v;   // JS: 뒤 값이 이기고 자리는 처음 자리
                else o.Add(k, v);
                Ws(s, ref i);
                if (i >= s.Length) throw Bad(s, i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return o; }
                throw Bad(s, i);
            }
        }

        static JArray Arr(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("JSON: too deep");
            var a = new JArray();
            i++;
            Ws(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return a; }
            while (true)
            {
                Ws(s, ref i);
                a.Add(Value(s, ref i, depth));
                Ws(s, ref i);
                if (i >= s.Length) throw Bad(s, i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return a; }
                throw Bad(s, i);
            }
        }

        static string Str(string s, ref int i)
        {
            i++;   // 여는 "
            StringBuilder sb = null;
            int run = i;
            while (true)
            {
                if (i >= s.Length) throw Bad(s, i);
                char c = s[i];
                if (c == '"')
                {
                    string r = sb == null ? s.Substring(run, i - run) : sb.Append(s, run, i - run).ToString();
                    i++;
                    return r;
                }
                if (c < 0x20) throw Bad(s, i);
                if (c != '\\') { i++; continue; }
                if (sb == null) sb = new StringBuilder();
                sb.Append(s, run, i - run);
                if (i + 1 >= s.Length) throw Bad(s, i + 1);
                char e = s[i + 1];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                    {
                        if (i + 6 > s.Length) throw Bad(s, i);
                        int code = 0;
                        for (int k = i + 2; k < i + 6; k++)
                        {
                            int h = HexVal(s[k]);
                            if (h < 0) throw Bad(s, k);
                            code = code * 16 + h;
                        }
                        sb.Append(Convert.ToChar(code));
                        i += 4;
                        break;
                    }
                    default: throw Bad(s, i + 1);
                }
                i += 2;
                run = i;
            }
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        static JValue Num(string s, ref int i)
        {
            int st = i;
            bool frac = false;
            if (s[i] == '-') i++;
            if (i >= s.Length) throw Bad(s, i);
            if (s[i] == '0') i++;
            else if (s[i] >= '1' && s[i] <= '9') { while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++; }
            else throw Bad(s, i);
            if (i < s.Length && s[i] == '.')
            {
                frac = true; i++;
                if (i >= s.Length || s[i] < '0' || s[i] > '9') throw Bad(s, i);
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                frac = true; i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                if (i >= s.Length || s[i] < '0' || s[i] > '9') throw Bad(s, i);
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            string t = s.Substring(st, i - st);
            double d = double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (!frac && d != 0 && Math.Abs(d) < 9007199254740992.0) return new JValue(long.Parse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
            if (!frac && d == 0 && t[0] != '-') return new JValue(0L);
            return new JValue(d);
        }
    }
}
