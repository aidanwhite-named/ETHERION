using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // 메타 규칙이 JObject(사용자 기록 · db) 위에서 JS 뜻을 그대로 쓰기 위한 도우미 (서버 계획 S1 · Task 7).
    //   값 약속: C# null = JS undefined(열쇠 없음 · 넘기지 않은 인자), JValue(Null) = JS null.
    //   숫자는 JValue(long — 2^53 아래 정수) 또는 JValue(double). 글자로 쓸 때(JsJson)는 둘 다 같은 숫자 글이 된다.
    //   열쇠 차례: JObject는 넣은 차례 — JS처럼 있던 열쇠는 그 자리, 새 열쇠는 끝, 지운 뒤 다시 넣으면 끝(Set · Delete).
    //   배열 번호 꼴 열쇠("0" "12")는 JS에서 맨 앞에 숫자 차례로 온다 — Keys가 그 차례(JsJson.KeyOrder)를 돌려준다.
    public static class Js
    {
        // Object.prototype의 이름들 — 보통 객체에 o[k]로 물으면 함수(참)가 나온다(JS 이상한 점, QUIRKS 메타 절)
        static readonly HashSet<string> ProtoNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "constructor", "__proto__", "toString", "toLocaleString", "valueOf", "hasOwnProperty", "isPrototypeOf",
            "propertyIsEnumerable", "__defineGetter__", "__defineSetter__", "__lookupGetter__", "__lookupSetter__"
        };

        // k가 보통 객체({})의 물려받은 이름인가 — o[k]가 undefined가 아니라 함수(참)가 되는 열쇠
        public static bool IsProtoName(string k) { return k != null && ProtoNames.Contains(k); }

        public static bool IsUndef(JToken t) { return t == null || t.Type == JTokenType.Undefined; }
        // x == null (undefined 또는 null)
        public static bool IsNullish(JToken t) { return t == null || t.Type == JTokenType.Undefined || t.Type == JTokenType.Null; }
        public static bool IsNumber(JToken t) { return t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float); }
        public static bool IsString(JToken t) { return t != null && t.Type == JTokenType.String; }
        public static bool IsBool(JToken t) { return t != null && t.Type == JTokenType.Boolean; }
        // typeof x === "object" && x !== null (배열 포함)
        public static bool IsObjectLike(JToken t) { return t != null && (t.Type == JTokenType.Object || t.Type == JTokenType.Array); }
        // 보통 객체(배열 아님)
        public static JObject AsObj(JToken t) { return t as JObject; }
        public static JArray AsArr(JToken t) { return t as JArray; }

        // !!x
        public static bool Truthy(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Undefined:
                case JTokenType.Null: return false;
                case JTokenType.Boolean: return (bool)((JValue)t).Value;
                case JTokenType.Integer:
                case JTokenType.Float: { var d = JsJson.NumberOf((JValue)t); return d != 0 && !double.IsNaN(d); }
                case JTokenType.String: return ((string)((JValue)t).Value).Length > 0;
                default: return true;
            }
        }

        // x === true
        public static bool IsTrue(JToken t) { return IsBool(t) && (bool)((JValue)t).Value; }

        // 단항 +x (Number(x))
        public static double Num(JToken t)
        {
            if (t == null) return double.NaN;
            switch (t.Type)
            {
                case JTokenType.Undefined: return double.NaN;
                case JTokenType.Null: return 0;
                case JTokenType.Boolean: return (bool)((JValue)t).Value ? 1 : 0;
                case JTokenType.Integer:
                case JTokenType.Float: return JsJson.NumberOf((JValue)t);
                case JTokenType.String: return StrToNum((string)((JValue)t).Value);
                case JTokenType.Array: return StrToNum(Str(t));   // ToPrimitive → join(",")
                default: return double.NaN;                      // "[object Object]"
            }
        }

        // 수 JValue의 값(수가 아니면 NaN — 이미 수인 줄 아는 칸에서)
        public static double NumOf(JToken t) { return IsNumber(t) ? JsJson.NumberOf((JValue)t) : double.NaN; }

        // Number("…") — JS StringToNumber: 앞뒤 빈칸(JS 공백 · 줄바꿈)을 지우고, 비면 0, 0x · 0o · 0b, Infinity, 10진 글. 그 밖은 NaN
        public static double StrToNum(string s)
        {
            var t = TrimJs(s);
            if (t.Length == 0) return 0;
            if (t.Length > 2 && t[0] == '0' && (t[1] == 'x' || t[1] == 'X' || t[1] == 'o' || t[1] == 'O' || t[1] == 'b' || t[1] == 'B'))
            {
                int radix = t[1] == 'x' || t[1] == 'X' ? 16 : t[1] == 'o' || t[1] == 'O' ? 8 : 2;
                double v = 0;
                for (int i = 2; i < t.Length; i++)
                {
                    int dgt = HexVal(t[i]);
                    if (dgt < 0 || dgt >= radix) return double.NaN;
                    v = v * radix + dgt;
                }
                return v;
            }
            int k = 0;
            if (t[0] == '+' || t[0] == '-') k = 1;
            var body = t.Substring(k);
            if (body == "Infinity") return t[0] == '-' ? double.NegativeInfinity : double.PositiveInfinity;
            // 10진: 숫자* (. 숫자*)? ([eE] [+-]? 숫자+)? — 숫자가 하나는 있어야
            int p = 0, digits = 0;
            while (p < body.Length && body[p] >= '0' && body[p] <= '9') { p++; digits++; }
            if (p < body.Length && body[p] == '.') { p++; while (p < body.Length && body[p] >= '0' && body[p] <= '9') { p++; digits++; } }
            if (digits == 0) return double.NaN;
            if (p < body.Length && (body[p] == 'e' || body[p] == 'E'))
            {
                p++;
                if (p < body.Length && (body[p] == '+' || body[p] == '-')) p++;
                int ed = 0;
                while (p < body.Length && body[p] >= '0' && body[p] <= '9') { p++; ed++; }
                if (ed == 0) return double.NaN;
            }
            if (p != body.Length) return double.NaN;
            return double.Parse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        internal static bool JsSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\v' || c == '\f' || c == '\u00a0' || c == '\ufeff'
                || c == '\u1680' || (c >= '\u2000' && c <= '\u200a') || c == '\u2028' || c == '\u2029' || c == '\u202f' || c == '\u205f' || c == '\u3000';
        }

        // String.prototype.trim
        public static string TrimJs(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && JsSpace(s[a])) a++;
            while (b > a && JsSpace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        // String(x) · `${x}`
        public static string Str(JToken t)
        {
            if (t == null) return "undefined";
            switch (t.Type)
            {
                case JTokenType.Undefined: return "undefined";
                case JTokenType.Null: return "null";
                case JTokenType.Boolean: return (bool)((JValue)t).Value ? "true" : "false";
                case JTokenType.Integer:
                case JTokenType.Float: return JsMath.NumberToString(JsJson.NumberOf((JValue)t));
                case JTokenType.String: return (string)((JValue)t).Value;
                case JTokenType.Array:
                {
                    var sb = new StringBuilder();
                    var a = (JArray)t;
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        if (!IsNullish(a[i])) sb.Append(Str(a[i]));
                    }
                    return sb.ToString();
                }
                default: return "[object Object]";
            }
        }

        // 수 → JValue (정수 · 2^53 안이면 long, 아니면 double. -0은 0)
        public static JValue N(double d)
        {
            if (d == Math.Floor(d) && Math.Abs(d) < 9007199254740992.0) return new JValue(L(d));
            return new JValue(d);
        }

        // 정수인 double → long (범위를 확인한 자리에서만)
        static long L(double d) { return (long)d; }

        public static JValue S(string s) { return new JValue(s); }
        public static JValue B(bool b) { return new JValue(b); }
        public static JValue Null() { return JValue.CreateNull(); }

        // o[k] (o가 객체가 아니거나 열쇠가 없으면 undefined). 배열이면 번호 열쇠 · "length"
        public static JToken Get(JToken o, string k)
        {
            var ob = o as JObject;
            if (ob != null) { JToken v; return ob.TryGetValue(k, out v) ? v : null; }
            var ar = o as JArray;
            if (ar != null)
            {
                if (k == "length") return N(ar.Count);
                if (JsJson.IsArrayIndex(k)) { long i = long.Parse(k, CultureInfo.InvariantCulture); return i < ar.Count ? ar[(int)i] : null; }   // js-ok: IsArrayIndex가 범위를 확인했다
            }
            return null;
        }

        // o[k]가 참인가 — 보통 객체에 물려받은 이름(constructor …)을 물으면 JS는 함수(참)를 돌려준다
        public static bool HasTruthy(JToken o, string k)
        {
            if (o is JObject && IsProtoName(k) && !((JObject)o).ContainsKey(k)) return true;
            return Truthy(Get(o, k));
        }

        // Object.prototype.hasOwnProperty.call(o, k)
        public static bool Own(JObject o, string k) { return o != null && o.ContainsKey(k); }

        // o[k] = v (있던 열쇠는 그 자리, 새 열쇠는 끝 — JObject도 그렇다)
        public static void Set(JObject o, string k, JToken v) { o[k] = v; }
        public static void Set(JObject o, string k, double v) { o[k] = N(v); }

        // delete o[k]
        public static void Delete(JObject o, string k) { if (o != null) o.Remove(k); }

        // Object.keys(o) — JS 차례(배열 번호 꼴 먼저)
        public static List<string> Keys(JObject o)
        {
            var r = new List<string>();
            if (o == null) return r;
            foreach (var p in JsJson.KeyOrder(o)) r.Add(p.Name);
            return r;
        }

        // for…in 값 목록(Object.values)
        public static List<JToken> Values(JObject o)
        {
            var r = new List<JToken>();
            if (o == null) return r;
            foreach (var p in JsJson.KeyOrder(o)) r.Add(p.Value);
            return r;
        }

        // o[k] || 0 을 수로 쓰는 자리(값이 수 · 없음이라고 아는 칸). 참인 수가 아니면 0
        public static double Num0(JToken o, string k)
        {
            var v = Get(o, k);
            if (!Truthy(v)) return 0;
            return Num(v);
        }

        // JSON.parse(JSON.stringify(x)) — undefined 열쇠는 빠지고, NaN · Infinity는 null
        public static JToken Copy(JToken t) { return t == null ? null : JsJson.Parse(JsJson.Stringify(t)); }

        // 새 빈 객체 · 배열
        public static JObject Obj() { return new JObject(); }
        public static JArray Arr() { return new JArray(); }

        // x | 0 같은 정수 꼴로 들어온 수를 int로(목록 번호). 범위 밖이면 -1
        public static int Index(double d)
        {
            if (double.IsNaN(d) || d < 0 || d > int.MaxValue || d != Math.Floor(d)) return -1;
            return JsMath.ToInt32(d);
        }

        // 지금 시각의 KST 같은 고정 시간대 달력 — new Date(t)의 getFullYear · getMonth · getDate · getDay · getHours (offsetMs = 지역 시각 − UTC)
        public static void LocalParts(double t, double offsetMs, out int year, out int month0, out int date, out int day, out int hours)
        {
            var ms = t + offsetMs;
            var days = Math.Floor(ms / 86400000.0);
            var msInDay = ms - days * 86400000.0;
            hours = JsMath.FloorInt(msInDay / 3600000.0);
            day = JsMath.ToInt32(((days % 7) + 11) % 7);   // 1970-01-01은 목요일(4)
            CivilFromDays(L(days), out year, out month0, out date);
        }

        // 지역 달력 → 시각(new Date(y, m0, d, h, …).getTime() 꼴, 고정 시간대). m0 · d가 범위 밖이면 넘어간다(JS처럼)
        public static double LocalTime(int year, int month0, int date, int hours, double offsetMs)
        {
            int y = year + JsMath.FloorInt(month0 / 12.0);
            int m = ((month0 % 12) + 12) % 12;
            long days = DaysFromCivil(y, m + 1, 1) + (date - 1);
            return days * 86400000.0 + hours * 3600000.0 - offsetMs;
        }

        // H. Hinnant days_from_civil (m 1..12)
        static long DaysFromCivil(long y, int m, int d)
        {
            y -= m <= 2 ? 1 : 0;
            long era = (y >= 0 ? y : y - 399) / 400;
            long yoe = y - era * 400;
            long doy = (153 * (m + (m > 2 ? -3 : 9)) + 2) / 5 + d - 1;
            long doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
            return era * 146097 + doe - 719468;
        }

        static void CivilFromDays(long z, out int year, out int month0, out int date)
        {
            z += 719468;
            long era = (z >= 0 ? z : z - 146096) / 146097;
            long doe = z - era * 146097;
            long yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
            long y = yoe + era * 400;
            long doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
            long mp = (5 * doy + 2) / 153;
            long d = doy - (153 * mp + 2) / 5 + 1;
            long m = mp < 10 ? mp + 3 : mp - 9;
            year = JsMath.ToInt32(y + (m <= 2 ? 1 : 0));
            month0 = JsMath.ToInt32(m - 1);
            date = JsMath.ToInt32(d);
        }

        // 2자리 0 채움(String(n).padStart(2, "0"))
        public static string Pad2(int n) { var s = JsMath.NumberToString(n); return s.Length >= 2 ? s : "0" + s; }

        // (n).toLocaleString("ko-KR") — 정수를 세 자리마다 쉼표(Node ICU ko-KR, 소수는 셋째 자리에서 반올림)
        public static string KoNum(double n)
        {
            if (double.IsNaN(n)) return "NaN";
            if (double.IsInfinity(n)) return n > 0 ? "∞" : "-∞";
            bool neg = n < 0;
            var a = Math.Abs(n);
            var r = JsMath.Round(a * 1000) / 1000;   // 최대 소수 셋째 자리
            var ip = Math.Floor(r);
            var frac = r - ip;
            var digits = JsMath.NumberToString(ip);
            var sb = new StringBuilder();
            for (int i = 0; i < digits.Length; i++)
            {
                if (i > 0 && (digits.Length - i) % 3 == 0) sb.Append(',');
                sb.Append(digits[i]);
            }
            if (frac > 0)
            {
                var f = JsMath.NumberToString(JsMath.Round(frac * 1000));
                while (f.Length < 3) f = "0" + f;
                f = f.TrimEnd('0');
                if (f.Length > 0) sb.Append('.').Append(f);
            }
            var s = sb.ToString();
            return neg && s != "0" ? "-" + s : s;
        }
            // ---------- Task 10~11 ----------

        // (x).toString(radix) — V8 DoubleToRadixCString 그대로(소수 자리는 입력 double의 정밀도까지, 짝수 쪽 반올림)
        public static string ToRadix(double value, int radix)
        {
            const string chars = "0123456789abcdefghijklmnopqrstuvwxyz";
            if (double.IsNaN(value)) return "NaN";
            if (double.IsInfinity(value)) return value > 0 ? "Infinity" : "-Infinity";
            if (value == 0) return "0";
            bool negative = value < 0;
            if (negative) value = -value;
            double integer = Math.Floor(value);
            double fraction = value - integer;
            double delta = 0.5 * (NextDouble(value) - value);
            delta = Math.Max(NextDouble(0.0), delta);
            var frac = new StringBuilder();
            if (fraction >= delta)
            {
                frac.Append('.');
                do
                {
                    fraction *= radix;
                    delta *= radix;
                    int digit = JsMath.ToInt32(Math.Floor(fraction));
                    frac.Append(chars[digit]);
                    fraction -= digit;
                    if (fraction > 0.5 || (fraction == 0.5 && (digit & 1) != 0))
                    {
                        if (fraction + delta > 1)
                        {
                            // 올림: 이미 쓴 자리를 거슬러 고친다
                            while (true)
                            {
                                int last = frac.Length - 1;
                                if (last == 0) { integer += 1; frac.Length = 1; break; }
                                char c = frac[last];
                                int d = c > '9' ? (c - 'a' + 10) : (c - '0');
                                frac.Length = last;
                                if (d + 1 < radix) { frac.Append(chars[d + 1]); break; }
                            }
                            break;
                        }
                    }
                } while (fraction >= delta);
                if (frac.Length == 1) frac.Length = 0;
            }
            var ip = new StringBuilder();
            while (Exponent(integer / radix) > 0) { integer /= radix; ip.Insert(0, '0'); }
            do
            {
                double rem = integer % radix;
                ip.Insert(0, chars[JsMath.ToInt32(rem)]);
                integer = (integer - rem) / radix;
            } while (integer > 0);
            return (negative ? "-" : "") + ip + frac;
        }

        static double NextDouble(double d)
        {
            if (double.IsPositiveInfinity(d)) return d;
            return BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(d) + 1);
        }

        // V8 Double::Exponent(): 2진 지수 − 52 (비정규 수는 −1074)
        static int Exponent(double d)
        {
            long bits = BitConverter.DoubleToInt64Bits(d);
            int be = JsMath.ToInt32((bits >> 52) & 0x7FF);
            return be == 0 ? -1074 : be - 1075;
        }

        // decodeURIComponent(s) — 잘못된 %XX · UTF-8이면 null(JS URIError)
        public static string DecodeUriComponent(string s)
        {
            var sb = new StringBuilder();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c != '%') { sb.Append(c); i++; continue; }
                int b = PctByte(s, i);
                if (b < 0) return null;
                i += 3;
                if (b < 0x80) { sb.Append((char)b); continue; }
                int n = (b & 0xE0) == 0xC0 ? 1 : (b & 0xF0) == 0xE0 ? 2 : (b & 0xF8) == 0xF0 ? 3 : -1;
                if (n < 0) return null;
                int cp = b & (0x3F >> n);
                for (int k = 0; k < n; k++)
                {
                    if (i >= s.Length || s[i] != '%') return null;
                    int cb = PctByte(s, i);
                    if (cb < 0 || (cb & 0xC0) != 0x80) return null;
                    cp = (cp << 6) | (cb & 0x3F);
                    i += 3;
                }
                int min = n == 1 ? 0x80 : n == 2 ? 0x800 : 0x10000;
                if (cp < min || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF)) return null;
                sb.Append(char.ConvertFromUtf32(cp));
            }
            return sb.ToString();
        }

        static int PctByte(string s, int i)
        {
            if (i + 2 >= s.Length) return -1;
            int h = HexVal(s[i + 1]), l = HexVal(s[i + 2]);
            return h < 0 || l < 0 ? -1 : h * 16 + l;
        }

        // pilDayKey(t): 지역 날짜 "YYYY-MM-DD"
        public static string DayKey(double t, double offsetMs)
        {
            int y, m0, d, wd, h;
            LocalParts(t, offsetMs, out y, out m0, out d, out wd, out h);
            return JsMath.NumberToString(y) + "-" + Pad2(m0 + 1) + "-" + Pad2(d);
        }

        // pilWeekKey(t, dow): 그 주가 시작한 날(가장 가까운 지난 dow 요일)의 날짜
        public static string WeekKey(double t, double offsetMs, int dow)
        {
            var days = Math.Floor((t + offsetMs) / 86400000.0);
            var wd = ((days % 7) + 11) % 7;
            var back = ((wd - dow) % 7 + 7) % 7;
            return DayKey((days - back) * 86400000.0 - offsetMs, offsetMs);
        }

        // questSeason(t): 지역 "YYYY-MM"
        public static string MonthKey(double t, double offsetMs)
        {
            int y, m0, d, wd, h;
            LocalParts(t, offsetMs, out y, out m0, out d, out wd, out h);
            return JsMath.NumberToString(y) + "-" + Pad2(m0 + 1);
        }

        // Object.assign(target, src) — src의 열쇠를 JS 차례로 target에 넣는다(있던 열쇠는 그 자리)
        public static JObject Assign(JObject target, JToken src)
        {
            var o = src as JObject;
            if (o != null) foreach (var k in Keys(o)) target[k] = o[k].DeepClone();
            return target;
        }

        // Object.prototype.hasOwnProperty.call(o, k)
        public static bool HasOwn(JToken o, string k) { var ob = o as JObject; return ob != null && ob.ContainsKey(k); }
    }
}
