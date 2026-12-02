using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Etherion.Core.Data;
using Etherion.Core.Js;

namespace Etherion.Core.Canonical
{
    // canon으로 옮길 수 없는 값(맨 위 undefined · 범위 밖 수 · 순환 · JSON이 아닌 형 · 같은 열쇠 두 번)
    public sealed class CanonException : Exception
    {
        public CanonException(string message) : base(message) { }
    }

    // tools/oracle/canon.js 의 canon(value)와 글자 단위로 같은 정규 JSON.
    public static class Canon
    {
        public static string Write(ICanon o) { return WriteValue(o); }

        // 받는 값: null · bool · int · long · uint · double · string · JsNumBool · JsBoolStr · JsNumStr · JsIntStr · JsNullable<T> · JsUndefined(속성 · 배열 안에서만)
        //         ICanon · OrderedMap<,>(IOrderedMap — 열쇠는 문자열 또는 정수) · IList(List<T> · 배열)
        public static string WriteValue(object v)
        {
            var w = new CanonWriter();
            w.Value(v);
            return w.Finish();
        }
    }

    /* canon 규칙(canon.js 머리 주석):
       - 객체 열쇠는 UTF-16 코드 단위 순(string.CompareOrdinal). 공백 없음.
       - undefined 속성은 뺀다. null은 남긴다. 배열 안의 undefined는 null.
       - NaN · ±Infinity → null, -0 → 0. 정수는 소수점 없이, 정수가 아닌 수는 JS String(x)(JsMath.NumberToString).
       - 0이 아닌 수가 |x| < 1e-6 또는 |x| >= 1e21이면 던진다.
       - 문자열은 JSON.stringify 그대로: " \ U+0000~U+001F만 이스케이프(\b \f \n \r \t, 나머지 \u00xx 소문자), 짝 없는 서로게이트는 \udxxx.
       - JSON으로 옮길 수 없는 값 · 순환은 던진다.
       객체는 열쇠를 아무 차례로 써도 된다 — EndObject가 정렬한다(이미 정렬돼 있으면 그대로). */
    public sealed class CanonWriter
    {
        sealed class Frame
        {
            public bool IsArray;
            public int Count;
            public bool WantValue;                              // 객체: 열쇠를 쓰고 값을 기다리는 중
            public readonly List<string> Keys = new List<string>();
            public readonly List<int> Pos = new List<int>();    // 객체: 열쇠마다 "열쇠":값 조각이 시작하는 자리
        }

        readonly StringBuilder _sb = new StringBuilder();
        readonly List<Frame> _frames = new List<Frame>();       // 깊이마다 다시 쓴다
        readonly List<object> _open = new List<object>();       // 지금 쓰는 중인 객체 · 배열(순환 검사)
        int _depth;
        int _top;                                               // 맨 위에 쓴 값 수

        public string Finish()
        {
            if (_depth != 0 || _top != 1) throw new CanonException("canon: unfinished value (depth " + _depth + ", top values " + _top + ")");
            return _sb.ToString();
        }

        // ---------- 구조 ----------

        public void BeginObject() { BeforeValue(); Push(false); _sb.Append('{'); }

        public void EndObject()
        {
            var f = Top();
            if (f.IsArray) throw Fail("EndObject inside an array");
            if (f.WantValue) throw Fail("key '" + f.Keys[f.Keys.Count - 1] + "' has no value");
            int n = f.Keys.Count;
            bool sorted = true;
            for (int i = 1; i < n && sorted; i++)
            {
                int c = string.CompareOrdinal(f.Keys[i - 1], f.Keys[i]);
                if (c == 0) throw Fail("duplicate key '" + f.Keys[i] + "'");
                if (c > 0) sorted = false;
            }
            if (!sorted)
            {
                var seg = new string[n];
                for (int i = 0; i < n; i++)
                {
                    int s = f.Pos[i], e = i + 1 < n ? f.Pos[i + 1] - 1 : _sb.Length;   // -1: 다음 조각 앞의 쉼표
                    seg[i] = _sb.ToString(s, e - s);
                }
                var order = new List<int>(n);
                for (int i = 0; i < n; i++) order.Add(i);
                var keys = f.Keys;
                JsSort.Stable(order, (a, b) => string.CompareOrdinal(keys[a], keys[b]));
                for (int i = 1; i < n; i++)
                    if (string.CompareOrdinal(keys[order[i - 1]], keys[order[i]]) == 0) throw Fail("duplicate key '" + keys[order[i]] + "'");
                _sb.Length = f.Pos[0];
                for (int i = 0; i < n; i++) { if (i > 0) _sb.Append(','); _sb.Append(seg[order[i]]); }
            }
            _sb.Append('}');
            _depth--;
        }

        public void BeginArray() { BeforeValue(); Push(true); _sb.Append('['); }

        public void EndArray()
        {
            var f = Top();
            if (!f.IsArray) throw Fail("EndArray inside an object");
            _sb.Append(']');
            _depth--;
        }

        public void Key(string k)
        {
            if (k == null) throw Fail("null key");
            var f = Top();
            if (f.IsArray) throw Fail("Key inside an array");
            if (f.WantValue) throw Fail("key '" + f.Keys[f.Keys.Count - 1] + "' has no value");
            if (f.Count > 0) _sb.Append(',');
            f.Keys.Add(k);
            f.Pos.Add(_sb.Length);
            Quote(_sb, k);
            _sb.Append(':');
            f.Count++;
            f.WantValue = true;
        }

        // ---------- 원시값 ----------

        public void Null() { BeforeValue(); _sb.Append("null"); }
        public void Bool(bool b) { BeforeValue(); _sb.Append(b ? "true" : "false"); }
        public void String(string s)
        {
            if (s == null) { Null(); return; }
            BeforeValue();
            Quote(_sb, s);
        }
        public void Number(int x) { BeforeValue(); _sb.Append(x.ToString(CultureInfo.InvariantCulture)); }
        public void Number(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) { BeforeValue(); _sb.Append("null"); return; }
            if (x == 0) { BeforeValue(); _sb.Append('0'); return; }   // -0도
            double a = Math.Abs(x);
            if (a < 1e-6 || a >= 1e21)
                throw Fail("number " + JsMath.NumberToString(x) + " is outside the canonical range (non-zero |x| < 1e-6 or |x| >= 1e21)");
            BeforeValue();
            _sb.Append(JsMath.NumberToString(x));
        }

        // ---------- 아무 값 ----------

        public void Value(object v)
        {
            if (v == null) { Null(); return; }
            var s = v as string;
            if (s != null) { String(s); return; }
            if (v is bool b) { Bool(b); return; }
            if (v is int i) { Number(i); return; }
            if (v is double d) { Number(d); return; }
            if (v is long lg) { Number((double)lg); return; }
            if (v is uint u) { Number((double)u); return; }
            if (v is JsNumBool nb) { if (nb.IsBool) Bool(nb.Bool); else Number(nb.Number); return; }
            if (v is JsBoolStr bs) { if (bs.IsString) String(bs.Str); else Bool(bs.Bool); return; }
            if (v is JsNumStr ns) { if (ns.IsString) String(ns.Str); else Number(ns.Number); return; }
            if (v is JsIntStr ist) { if (ist.IsString) String(ist.Str); else Number(ist.Int); return; }
            var jn = v as IJsNullable;
            if (jn != null)
            {
                if (jn.IsUndefined) throw Fail("undefined value here (only object properties may be undefined)");
                if (jn.IsNull) Null(); else Value(jn.BoxedValue);
                return;
            }
            if (v is JsUndefined) throw Fail("undefined value here (only object properties may be undefined)");
            var c = v as ICanon;
            if (c != null) { Enter(c); c.WriteCanon(this); Leave(); return; }
            var m = v as IOrderedMap;
            if (m != null)
            {
                Enter(m);
                BeginObject();
                foreach (var kv in m.BoxedEntries())
                {
                    if (IsUndefined(kv.Value)) continue;
                    Key(KeyText(kv.Key));
                    Value(kv.Value);
                }
                EndObject();
                Leave();
                return;
            }
            var l = v as IList;
            if (l != null)
            {
                Enter(l);
                BeginArray();
                for (int j = 0; j < l.Count; j++) { var x = l[j]; if (IsUndefined(x)) Null(); else Value(x); }
                EndArray();
                Leave();
                return;
            }
            throw Fail("value of type " + v.GetType().Name + " is not JSON");
        }

        // ---------- 속성(없으면 쓰지 않는다) ----------

        public void Prop(string k, int v) { Key(k); Number(v); }
        public void Prop(string k, int? v) { if (v.HasValue) { Key(k); Number(v.Value); } }
        public void Prop(string k, long? v) { if (v.HasValue) { Key(k); Number((double)v.Value); } }
        public void Prop(string k, double v) { Key(k); Number(v); }
        public void Prop(string k, double? v) { if (v.HasValue) { Key(k); Number(v.Value); } }
        public void Prop(string k, bool v) { Key(k); Bool(v); }
        public void Prop(string k, bool? v) { if (v.HasValue) { Key(k); Bool(v.Value); } }
        public void Prop(string k, string v) { if (v != null) { Key(k); String(v); } }
        public void Prop(string k, JsNumBool v) { Key(k); Value(v); }
        public void Prop(string k, JsBoolStr v) { Key(k); Value(v); }
        public void Prop(string k, JsBoolStr? v) { if (v.HasValue) { Key(k); Value(v.Value); } }
        public void Prop(string k, JsIntStr? v) { if (v.HasValue) { Key(k); Value(v.Value); } }
        public void Prop(string k, ICanon v) { if (v != null) { Key(k); Value(v); } }
        public void Prop(string k, IList v) { if (v != null) { Key(k); Value(v); } }
        public void Prop(string k, IOrderedMap v) { if (v != null) { Key(k); Value(v); } }
        public void Prop<T>(string k, JsNullable<T> v)
        {
            if (v.IsUndefined) return;
            Key(k);
            if (v.IsNull) Null(); else Value(v.Value);
        }

        // ---------- 속 ----------

        static bool IsUndefined(object x)
        {
            if (x is JsUndefined) return true;
            var n = x as IJsNullable;
            return n != null && n.IsUndefined;
        }

        static string KeyText(object k)
        {
            var s = k as string;
            if (s != null) return s;
            if (k is int i) return i.ToString(CultureInfo.InvariantCulture);
            if (k is long l) return l.ToString(CultureInfo.InvariantCulture);
            throw new CanonException("canon: map key of type " + (k == null ? "null" : k.GetType().Name) + " is not a string or integer");
        }

        void BeforeValue()
        {
            if (_depth == 0)
            {
                if (_top++ > 0) throw new CanonException("canon: more than one top-level value");
                return;
            }
            var f = _frames[_depth - 1];
            if (f.IsArray) { if (f.Count > 0) _sb.Append(','); f.Count++; }
            else
            {
                if (!f.WantValue) throw Fail("value without a key inside an object");
                f.WantValue = false;
            }
        }

        void Push(bool isArray)
        {
            if (_depth == _frames.Count) _frames.Add(new Frame());
            var f = _frames[_depth++];
            f.IsArray = isArray; f.Count = 0; f.WantValue = false; f.Keys.Clear(); f.Pos.Clear();
        }

        Frame Top()
        {
            if (_depth == 0) throw new CanonException("canon: no open object or array");
            return _frames[_depth - 1];
        }

        void Enter(object o)
        {
            for (int i = 0; i < _open.Count; i++) if (ReferenceEquals(_open[i], o)) throw Fail("circular reference");
            _open.Add(o);
        }
        void Leave() { _open.RemoveAt(_open.Count - 1); }

        // 지금 쓰는 자리: $.players[0].field[2].t
        string Path()
        {
            var sb = new StringBuilder("$");
            for (int i = 0; i < _depth; i++)
            {
                var f = _frames[i];
                if (f.IsArray) sb.Append('[').Append(Math.Max(0, f.Count - 1).ToString(CultureInfo.InvariantCulture)).Append(']');
                else if (f.Keys.Count > 0) sb.Append('.').Append(f.Keys[f.Keys.Count - 1]);
            }
            return sb.ToString();
        }

        CanonException Fail(string message) { return new CanonException("canon: " + Path() + ": " + message); }

        // JSON.stringify의 문자열 글(well-formed JSON.stringify — Node 12+)
        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) Hex(sb, c);
                        else if (char.IsHighSurrogate(c))
                        {
                            if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c).Append(s[i + 1]); i++; }
                            else Hex(sb, c);
                        }
                        else if (char.IsLowSurrogate(c)) Hex(sb, c);
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        static void Hex(StringBuilder sb, char c)
        {
            int code = c;
            sb.Append("\\u").Append(code.ToString("x4", CultureInfo.InvariantCulture));
        }
    }
}
