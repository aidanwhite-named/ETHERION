using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Etherion.Core.Js;

namespace Etherion.Core.Tests.Basics
{
    // 시험용 엄격한 JSON 읽개 → OrderedMap<string,object> · List<object> · double · string · bool · null.
    // Newtonsoft는 짝 없는 서로게이트(\ud800)를 U+FFFD로 바꾸고 큰 정수를 BigInteger로 읽어서, 글자 단위 비교에는 이것을 쓴다.
    // 수는 원문 조각을 double.Parse(가장 가까운 값 — JS Number()와 같음).
    public static class TestJson
    {
        public static object Parse(string s)
        {
            int i = 0;
            var v = ReadValue(s, ref i);
            Ws(s, ref i);
            if (i != s.Length) throw new FormatException("trailing content at " + i);
            return v;
        }

        // canon_cases.json의 표식: {"$num": "<JS Number() 글>"} → 수, {"$undefined": true} → JsUndefined
        public static object Markers(object v)
        {
            if (v is OrderedMap<string, object> m)
            {
                if (m.Count == 1 && m.ContainsKey("$num")) return JsNumber((string)m["$num"]);
                if (m.Count == 1 && m.ContainsKey("$undefined")) return JsUndefined.Value;
                var r = new OrderedMap<string, object>();
                foreach (var kv in m) r[kv.Key] = Markers(kv.Value);
                return r;
            }
            if (v is List<object> l) return l.ConvertAll(Markers);
            return v;
        }

        static double JsNumber(string s)
        {
            switch (s)
            {
                case "NaN": return double.NaN;
                case "Infinity": return double.PositiveInfinity;
                case "-Infinity": return double.NegativeInfinity;
                case "-0": return -0.0;
                default: return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }

        // .jsonl.gz를 한 줄씩(파일 하나를 글 하나로 읽지 않는다)
        public static IEnumerable<string> GzLines(string file)
        {
            using (var fs = File.OpenRead(file))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            using (var sr = new StreamReader(gz, new UTF8Encoding(false)))
            {
                string line;
                while ((line = sr.ReadLine()) != null) if (line.Length > 0) yield return line;
            }
        }

        static void Ws(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static object ReadValue(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char c = s[i];
            if (c == '{')
            {
                i++;
                var m = new OrderedMap<string, object>();
                Ws(s, ref i);
                if (s[i] == '}') { i++; return m; }
                while (true)
                {
                    Ws(s, ref i);
                    if (s[i] != '"') throw new FormatException("key expected at " + i);
                    var k = ReadString(s, ref i);
                    Ws(s, ref i);
                    if (s[i] != ':') throw new FormatException("':' expected at " + i);
                    i++;
                    if (m.ContainsKey(k)) throw new FormatException("duplicate key " + k);
                    m[k] = ReadValue(s, ref i);
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return m; }
                    throw new FormatException("',' or '}' expected at " + i);
                }
            }
            if (c == '[')
            {
                i++;
                var l = new List<object>();
                Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(ReadValue(s, ref i));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException("',' or ']' expected at " + i);
                }
            }
            if (c == '"') return ReadString(s, ref i);
            if (Lit(s, ref i, "true")) return true;
            if (Lit(s, ref i, "false")) return false;
            if (Lit(s, ref i, "null")) return null;
            int st = i;
            if (s[i] == '-') i++;
            while (i < s.Length && "0123456789.eE+-".IndexOf(s[i]) >= 0) i++;
            if (i == st) throw new FormatException("value expected at " + i);
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static bool Lit(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static string ReadString(string s, ref int i)
        {
            i++;   // "
            var sb = new StringBuilder();
            while (true)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c < 0x20) throw new FormatException("raw control char in string");
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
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
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException("bad escape \\" + e);
                }
            }
        }
    }
}
