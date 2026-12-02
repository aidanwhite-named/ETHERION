using System;

namespace Etherion.Core.Js
{
    // JsNullable<T>를 형을 모르고 볼 때(canon · 시험)
    public interface IJsNullable
    {
        bool IsUndefined { get; }
        bool IsNull { get; }
        object BoxedValue { get; }   // HasValue일 때만 뜻이 있다
    }

    // JS 속성 하나의 세 상태: 열쇠 없음(undefined) · null · 값. 상태 필드 가운데 JS가 null을 일부러 넣는 곳(fields.json 값 종류에 null)에 쓴다.
    // canon은 undefined를 빼고 null은 "null"로 쓴다. default(…) = undefined(열쇠 없음).
    //   it.item = null           → null (T가 참조형이면 C# null을 넣어도 JS null — 열쇠를 지우려면 JsNullable<T>.Undefined)
    //   it.item = new ItemInst() → 값
    //   x.IsNullish              → JS의 `x == null`
    public readonly struct JsNullable<T> : IJsNullable
    {
        const byte UNDEF = 0, NUL = 1, VAL = 2;
        readonly byte _s;
        readonly T _v;

        JsNullable(byte s, T v) { _s = s; _v = v; }

        public static JsNullable<T> Undefined { get { return default(JsNullable<T>); } }
        public static JsNullable<T> Null { get { return new JsNullable<T>(NUL, default(T)); } }
        public static JsNullable<T> Of(T v) { return v == null ? Null : new JsNullable<T>(VAL, v); }

        public bool IsUndefined { get { return _s == UNDEF; } }
        public bool IsNull { get { return _s == NUL; } }
        public bool HasValue { get { return _s == VAL; } }
        public bool IsNullish { get { return _s != VAL; } }

        public T Value
        {
            get
            {
                if (_s != VAL) throw new InvalidOperationException("JsNullable has no value (" + (_s == NUL ? "null" : "undefined") + ")");
                return _v;
            }
        }
        // 값이 없으면 default(T)
        public T ValueOrDefault { get { return _v; } }

        public static implicit operator JsNullable<T>(T v) { return Of(v); }

        object IJsNullable.BoxedValue { get { return _v; } }

        public override string ToString() { return _s == UNDEF ? "undefined" : _s == NUL ? "null" : Convert.ToString(_v, System.Globalization.CultureInfo.InvariantCulture); }
    }

    // JS undefined 값 자체(형이 정해지지 않은 자리 — List<object> · OrderedMap<string,object>). 객체 속성이면 canon에서 빠지고 배열 안이면 null.
    public sealed class JsUndefined
    {
        public static readonly JsUndefined Value = new JsUndefined();
        JsUndefined() { }
        public override string ToString() { return "undefined"; }
    }

    // JS에서 boolean 이거나 string 인 값(t.shield: false · true · "half", t.mind: true · "그림자 강탈").
    // 기본값(default) = false.
    public readonly struct JsBoolStr : IEquatable<JsBoolStr>
    {
        public readonly bool IsString;
        public readonly bool Bool;    // !IsString 일 때
        public readonly string Str;   // IsString 일 때

        JsBoolStr(bool isString, bool b, string s) { IsString = isString; Bool = b; Str = s; }

        public static JsBoolStr FromBool(bool b) { return new JsBoolStr(false, b, null); }
        public static JsBoolStr FromString(string s)
        {
            if (s == null) throw new ArgumentNullException("s", "JsBoolStr: string must not be null");
            return new JsBoolStr(true, false, s);
        }
        public static implicit operator JsBoolStr(bool b) { return FromBool(b); }
        public static implicit operator JsBoolStr(string s) { return FromString(s); }

        // JS의 참/거짓: 빈 글은 거짓
        public bool Truthy { get { return IsString ? Str.Length > 0 : Bool; } }

        // JS의 ===
        public bool Equals(JsBoolStr o) { return IsString == o.IsString && (IsString ? string.Equals(Str, o.Str, StringComparison.Ordinal) : Bool == o.Bool); }
        public override bool Equals(object obj) { return obj is JsBoolStr && Equals((JsBoolStr)obj); }
        public override int GetHashCode() { return IsString ? StringComparer.Ordinal.GetHashCode(Str) : (Bool ? 1 : 2); }
        public static bool operator ==(JsBoolStr a, JsBoolStr b) { return a.Equals(b); }
        public static bool operator !=(JsBoolStr a, JsBoolStr b) { return !a.Equals(b); }

        public override string ToString() { return IsString ? Str : (Bool ? "true" : "false"); }
    }
}
