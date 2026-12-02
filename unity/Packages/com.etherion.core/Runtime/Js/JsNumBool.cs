using System;
using System.Globalization;

namespace Etherion.Core.Js
{
    // JS에서 boolean 이거나 number 인 값(gift · item의 magic · shred · ranged · crit).
    // JSON으로 다시 쓸 때 true 와 1 을 JS 그대로 가르려고 형을 지킨다. 기본값(없음)은 숫자 0.
    public readonly struct JsNumBool : IEquatable<JsNumBool>
    {
        public readonly bool IsBool;
        public readonly bool Bool;      // IsBool 일 때만 뜻이 있다
        public readonly double Number;  // !IsBool 일 때만 뜻이 있다

        JsNumBool(bool isBool, bool b, double n) { IsBool = isBool; Bool = b; Number = n; }

        public static JsNumBool FromBool(bool b) { return new JsNumBool(true, b, 0); }
        public static JsNumBool FromNumber(double n) { return new JsNumBool(false, false, n); }

        // JS의 참/거짓: 숫자는 0 · NaN 이 거짓
        public bool Truthy { get { return IsBool ? Bool : (Number != 0 && !double.IsNaN(Number)); } }

        // JS의 +v : true → 1, false → 0
        public double ToNumber() { return IsBool ? (Bool ? 1.0 : 0.0) : Number; }

        // JS의 === (true !== 1)
        public bool Equals(JsNumBool o)
        {
            if (IsBool != o.IsBool) return false;
            return IsBool ? Bool == o.Bool : Number == o.Number;
        }
        public override bool Equals(object obj) { return obj is JsNumBool && Equals((JsNumBool)obj); }
        public override int GetHashCode() { return IsBool ? (Bool ? 1 : 2) : Number.GetHashCode(); }
        public static bool operator ==(JsNumBool a, JsNumBool b) { return a.Equals(b); }
        public static bool operator !=(JsNumBool a, JsNumBool b) { return !a.Equals(b); }

        public override string ToString() { return IsBool ? (Bool ? "true" : "false") : Number.ToString("R", CultureInfo.InvariantCulture); }
    }
}
