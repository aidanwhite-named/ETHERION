using System;
using System.Collections.Generic;
using Etherion.Core.Js;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // 데이터가 어긋났을 때(모르는 열쇠 · 틀린 형 · 숫자 불일치 …)
    public sealed class DataException : Exception
    {
        public DataException(string message) : base(message) { }
    }

    // 어디를 읽는 중인가: 소유자(카드 id 또는 파일 이름) + 그 안의 열쇠 길
    internal sealed class At
    {
        public readonly string Owner;
        public readonly string Path;
        public At(string owner, string path) { Owner = owner; Path = path; }
        public At Key(string k) { return new At(Owner, Path.Length == 0 ? k : Path + "." + k); }
        public At Idx(int i) { return new At(Owner, Path + "[" + i + "]"); }
        public DataException Unknown(string k) { return new DataException(Owner + ": unknown key '" + Key(k).Path + "'"); }
        public DataException Fail(string message) { return new DataException(Owner + ": " + message); }
        public DataException Wrong(string expected, JToken got)
        {
            return new DataException(Owner + ": '" + (Path.Length == 0 ? "(root)" : Path) + "' must be " + expected + " (got " + Describe(got) + ")");
        }
        static string Describe(JToken t)
        {
            switch (t.Type)
            {
                case JTokenType.Integer: case JTokenType.Float: return "number " + t.ToString(Formatting.None);
                case JTokenType.String: return "string";
                case JTokenType.Boolean: return "boolean";
                case JTokenType.Null: return "null";
                case JTokenType.Array: return "array";
                case JTokenType.Object: return "object";
                default: return t.Type.ToString();
            }
        }
    }

    // JSON → 값. 형이 틀리면 던진다(조용히 바꾸지 않는다).
    internal static class R
    {
        public static JToken Parse(string text, string owner)
        {
            try
            {
                using (var sr = new System.IO.StringReader(text))
                using (var jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
                {
                    var t = JToken.ReadFrom(jr, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (jr.Read()) throw new DataException(owner + ": trailing content after JSON value");
                    return t;
                }
            }
            catch (JsonException e) { throw new DataException(owner + ": invalid JSON — " + e.Message); }
        }

        public static JObject Obj(JToken t, At at)
        {
            var o = t as JObject;
            if (o == null) throw at.Wrong("object", t);
            return o;
        }

        public static JArray Arr(JToken t, At at)
        {
            var a = t as JArray;
            if (a == null) throw at.Wrong("array", t);
            return a;
        }

        public static string Str(JToken t, At at)
        {
            if (t.Type != JTokenType.String) throw at.Wrong("string", t);
            return (string)t;
        }

        public static bool Bool(JToken t, At at)
        {
            if (t.Type != JTokenType.Boolean) throw at.Wrong("boolean", t);
            return (bool)t;
        }

        public static double Num(JToken t, At at)
        {
            if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float) throw at.Wrong("number", t);
            return (double)t;
        }

        public static int Int(JToken t, At at)
        {
            if (t.Type == JTokenType.Integer)
            {
                var l = (long)t;
                if (l < int.MinValue || l > int.MaxValue) throw at.Wrong("32-bit integer", t);
                return (int)l;   // js-ok: 범위를 확인한 정수
            }
            if (t.Type == JTokenType.Float)
            {
                var d = (double)t;
                if (d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue) return (int)d;   // js-ok: 정수값을 확인함
            }
            throw at.Wrong("integer", t);
        }

        public static JsNumBool NumBool(JToken t, At at)
        {
            if (t.Type == JTokenType.Boolean) return JsNumBool.FromBool((bool)t);
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return JsNumBool.FromNumber((double)t);
            throw at.Wrong("boolean or number", t);
        }

        public static string StrOrNull(JToken t, At at) { return t.Type == JTokenType.Null ? null : Str(t, at); }
        public static double? NumOrNull(JToken t, At at) { return t.Type == JTokenType.Null ? (double?)null : Num(t, at); }

        public static List<T> List<T>(JToken t, At at, Func<JToken, At, T> item)
        {
            var a = Arr(t, at);
            var r = new List<T>(a.Count);
            for (int i = 0; i < a.Count; i++) r.Add(item(a[i], at.Idx(i)));
            return r;
        }

        public static List<string> StrList(JToken t, At at) { return List(t, at, Str); }
        public static List<int> IntList(JToken t, At at) { return List(t, at, Int); }
        public static List<T> ListOrNull<T>(JToken t, At at, Func<JToken, At, T> item) { return t.Type == JTokenType.Null ? null : List(t, at, item); }

        // 열쇠가 자유로운 사전(키 차례를 지킴)
        public static OrderedMap<string, T> Map<T>(JToken t, At at, Func<JToken, At, T> val)
        {
            var o = Obj(t, at);
            var m = new OrderedMap<string, T>();
            foreach (var p in o.Properties()) m[p.Name] = val(p.Value, at.Key(p.Name));
            return m;
        }
    }
}
