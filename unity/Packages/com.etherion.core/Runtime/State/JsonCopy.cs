using System;
using System.Collections;
using System.Collections.Generic;
using Etherion.Core.Js;

namespace Etherion.Core.State
{
    // 상태를 다루다 JS와 어긋날 수밖에 없는 값을 만났을 때(예: 수 칸에 NaN을 복사하려 함)
    public sealed class StateException : Exception
    {
        public StateException(string message) : base(message) { }
    }

    // JS JSON.parse(JSON.stringify(x))와 같은 깊은 복사의 조각들.
    //   undefined 속성은 빠진다(모델에서는 원래 "없음"이라 그대로) · null은 남는다 · -0 → 0 · NaN/±Infinity → null
    //   같은 객체를 두 곳에서 가리켜도 복사본에서는 따로따로.
    // NaN/±Infinity가 수 칸(double · double? · JsNumBool)에 있으면 JSON에서는 null이 되는데 그 칸은 null을 담을 수 없다 → 던진다(조용히 어긋나지 않게).
    public static class JsonCopy
    {
        public static double Num(double x, string what)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) throw new StateException("Clone: " + what + " is " + x + " — JSON would make it null, which this number field cannot hold");
            return x == 0 ? 0.0 : x;   // -0 → 0
        }

        public static double? Num(double? x, string what) { return x.HasValue ? Num(x.Value, what) : (double?)null; }

        public static JsNumBool NumBool(JsNumBool v, string what) { return v.IsBool ? v : JsNumBool.FromNumber(Num(v.Number, what)); }

        public static List<string> Strs(List<string> l) { return l == null ? null : new List<string>(l); }
        public static List<int> Ints(List<int> l) { return l == null ? null : new List<int>(l); }

        // 원소가 객체인 목록(null 원소는 null 그대로)
        public static List<T> List<T>(List<T> l, Func<T, T> copy) where T : class
        {
            if (l == null) return null;
            var r = new List<T>(l.Count);
            foreach (var x in l) r.Add(x == null ? null : copy(x));
            return r;
        }

        public static OrderedMap<string, int> IntMap(OrderedMap<string, int> m)
        {
            if (m == null) return null;
            var r = new OrderedMap<string, int>();
            foreach (var kv in m) r[kv.Key] = kv.Value;
            return r;
        }

        public static OrderedMap<TKey, TValue> Map<TKey, TValue>(OrderedMap<TKey, TValue> m, Func<TValue, TValue> copy)
        {
            if (m == null) return null;
            var r = new OrderedMap<TKey, TValue>();
            foreach (var kv in m) r[kv.Key] = copy(kv.Value);
            return r;
        }

        // 없음 · null은 그대로, 값은 copy로
        public static JsNullable<T> Opt<T>(JsNullable<T> v, Func<T, T> copy) { return v.HasValue ? JsNullable<T>.Of(copy(v.Value)) : v; }

        // 형이 정해지지 않은 값(List<object> · OrderedMap<string,object> · 원시값 · ICopy)
        public static object Boxed(object v)
        {
            if (v == null || v is string || v is bool || v is int || v is long) return v;
            if (v is double d) return double.IsNaN(d) || double.IsInfinity(d) ? null : (object)(d == 0 ? 0.0 : d);
            if (v is JsNumBool nb) return nb.IsBool ? (object)nb : (double.IsNaN(nb.Number) || double.IsInfinity(nb.Number) ? null : (object)JsNumBool.FromNumber(nb.Number == 0 ? 0.0 : nb.Number));
            if (v is JsBoolStr) return v;
            if (v is JsUndefined) return JsUndefined.Value;   // 부르는 쪽이 속성이면 빼고 배열이면 null로
            if (v is IJsCopy c) return c.CopyBoxed();
            if (v is OrderedMap<string, object> m)
            {
                var r = new OrderedMap<string, object>();
                foreach (var kv in m)
                {
                    if (kv.Value is JsUndefined || (kv.Value is IJsNullable n && n.IsUndefined)) continue;   // undefined 속성은 빠진다
                    r[kv.Key] = Boxed(kv.Value);
                }
                return r;
            }
            if (v is IList l)
            {
                var r = new List<object>(l.Count);
                foreach (var x in l) r.Add(x is JsUndefined || (x is IJsNullable n && n.IsUndefined) ? null : Boxed(x));   // 배열 안 undefined → null
                return r;
            }
            if (v is IJsNullable jn) return jn.IsNull ? null : Boxed(jn.BoxedValue);
            throw new StateException("Clone: value of type " + v.GetType().Name + " cannot be copied as JSON");
        }
    }

    // 형을 모를 때 복사(JsonCopy.Boxed)
    public interface IJsCopy
    {
        object CopyBoxed();
    }
}
