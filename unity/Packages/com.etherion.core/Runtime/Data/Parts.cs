using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // JSON 객체 하나에 실제로 있던 열쇠(JSON 차례). 없음 / null 구분과 `for (k in obj)` 순서를 위해.
    // 정의는 읽기 전용으로 쓴다(JS에서는 일부 op · area 객체가 카드끼리 같은 객체였지만 JSON은 복사본이다 — QUIRKS).
    public abstract class JsObj
    {
        readonly List<string> _keys = new List<string>();
        readonly HashSet<string> _set = new HashSet<string>();

        public IReadOnlyList<string> KeyOrder { get { return _keys; } }
        public bool Has(string key) { return _set.Contains(key); }
        internal void Seen(string key) { _keys.Add(key); _set.Add(key); }
    }

    // [스탯, 코인 수, 값] — 예: ["a", 1, 1]
    public sealed class CoinDef
    {
        public string stat;
        public int n;
        public int v;

        internal static CoinDef Read(JToken t, At at)
        {
            var a = R.Arr(t, at);
            if (a.Count != 3) throw at.Fail("'" + at.Path + "' must be [stat, n, v]");
            return new CoinDef { stat = R.Str(a[0], at.Idx(0)), n = R.Int(a[1], at.Idx(1)), v = R.Int(a[2], at.Idx(2)) };
        }
    }

    // 공 · 방 · 체 숫자 묶음(lock · set · to · prev.set)
    public sealed class StatSet : JsObj
    {
        public int a, d, h;

        internal static StatSet Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new StatSet();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; r.Seen(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, at.Key(k)); break;
                    case "d": r.d = R.Int(v, at.Key(k)); break;
                    case "h": r.h = R.Int(v, at.Key(k)); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
        internal static StatSet ReadOrNull(JToken t, At at) { return t.Type == JTokenType.Null ? null : Read(t, at); }
    }

    // 스탯 쪽 표식(pin) — 글
    public sealed class PinDef : JsObj
    {
        public string a, d, h;

        internal static PinDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new PinDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; r.Seen(k);
                switch (k)
                {
                    case "a": r.a = R.Str(v, at.Key(k)); break;
                    case "d": r.d = R.Str(v, at.Key(k)); break;
                    case "h": r.h = R.Str(v, at.Key(k)); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
        internal static PinDef ReadOrNull(JToken t, At at) { return t.Type == JTokenType.Null ? null : Read(t, at); }
    }

    // JS RegExp 값 `{"$regex": 원문, "flags": 깃발}` — 여기서는 .NET Regex로 바꾸지 않는다
    public sealed class JsRegexDef
    {
        public string Source;
        public string Flags;

        internal static JsRegexDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at);
            JsRegexDef r = new JsRegexDef(); bool src = false, fl = false;
            foreach (var p in o.Properties())
            {
                switch (p.Name)
                {
                    case "$regex": r.Source = R.Str(p.Value, at.Key(p.Name)); src = true; break;
                    case "flags": r.Flags = R.Str(p.Value, at.Key(p.Name)); fl = true; break;
                    default: throw at.Unknown(p.Name);
                }
            }
            if (!src || !fl) throw at.Fail("'" + at.Path + "' must have both '$regex' and 'flags'");
            return r;
        }
    }
}
