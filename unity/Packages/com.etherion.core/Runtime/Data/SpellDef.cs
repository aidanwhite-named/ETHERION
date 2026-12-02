using System.Collections.Generic;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // JS에서 number 이거나 string 인 값(op의 x)
    public readonly struct JsNumStr
    {
        public readonly bool IsString;
        public readonly string Str;      // IsString 일 때
        public readonly double Number;   // !IsString 일 때

        JsNumStr(bool isString, string s, double n) { IsString = isString; Str = s; Number = n; }
        public static JsNumStr FromString(string s) { return new JsNumStr(true, s, 0); }
        public static JsNumStr FromNumber(double n) { return new JsNumStr(false, null, n); }

        internal static JsNumStr Read(JToken t, At at)
        {
            if (t.Type == JTokenType.String) return FromString((string)t);
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return FromNumber((double)t);
            throw at.Wrong("string or number", t);
        }
    }

    // JS에서 string 이거나 string 배열인 값(op의 st)
    public sealed class JsStrOrList
    {
        public bool IsList;
        public string Str;           // !IsList
        public List<string> Items;   // IsList

        internal static JsStrOrList Read(JToken t, At at)
        {
            if (t.Type == JTokenType.String) return new JsStrOrList { Str = (string)t };
            if (t.Type == JTokenType.Array) return new JsStrOrList { IsList = true, Items = R.StrList(t, at) };
            throw at.Wrong("string or array of strings", t);
        }
    }

    // 마법의 범위(area · mine)
    public sealed class AreaDef : JsObj
    {
        public string t;
        public int n;

        internal static AreaDef Read(JToken tok, At at)
        {
            var o = R.Obj(tok, at); var r = new AreaDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; r.Seen(k);
                switch (k)
                {
                    case "n": r.n = R.Int(v, at.Key(k)); break;
                    case "t": r.t = R.Str(v, at.Key(k)); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // 마법 cost · gain (에테르 · 생명)
    public sealed class CostDef : JsObj
    {
        public int ether, life;

        internal static CostDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new CostDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; r.Seen(k);
                switch (k)
                {
                    case "ether": r.ether = R.Int(v, at.Key(k)); break;
                    case "life": r.life = R.Int(v, at.Key(k)); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // op의 ab(능력 묶음)
    public sealed class OpAbDef : JsObj
    {
        public int amp, chain, farmor, heal, leech, regen;
        public JsNumBool crit, magic, ranged, shred;
        public bool swell;

        internal static OpAbDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new OpAbDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "amp": r.amp = R.Int(v, a); break;
                    case "chain": r.chain = R.Int(v, a); break;
                    case "crit": r.crit = R.NumBool(v, a); break;
                    case "farmor": r.farmor = R.Int(v, a); break;
                    case "heal": r.heal = R.Int(v, a); break;
                    case "leech": r.leech = R.Int(v, a); break;
                    case "magic": r.magic = R.NumBool(v, a); break;
                    case "ranged": r.ranged = R.NumBool(v, a); break;
                    case "regen": r.regen = R.Int(v, a); break;
                    case "shred": r.shred = R.NumBool(v, a); break;
                    case "swell": r.swell = R.Bool(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // 마법 op 하나. op마다 쓰는 열쇠가 달라 모든 열쇠의 합집합이다(어느 열쇠가 있었는지는 KeyOrder / Has).
    // id · tok · stay · free · v는 지금 데이터에는 없고 엔진만 읽는 열쇠다(echo · conjure의 id, summon의 tok · stay · free, pin의 v — engine.js 941–1204).
    // min · sapMul도 그렇다(armorCrush의 가장 작은 피해, hpSlam 예전 꼴의 몰아 받은 몫 배수 — engine.js 2243 · 2294).
    public sealed class OpDef : JsObj
    {
        public string op;
        public int a, @base, bonus, d, dir, div, h, k, lv, min, more, mul, n, need, per, plus, sapMul, skip, splash, step, v, ward;
        public string by, cs, @from, id, @into, kind, m, pool, side, tag, to, tok, which, y;
        public bool asc, free, front, gt, half, ifNeg, ifPrev, phys, stay, taunt, zero;
        public List<int> coin, xs;
        public OpAbDef ab;
        public AreaDef area, mine;
        public JsNumStr x;
        public JsStrOrList st;

        internal static OpDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new OpDef();
            foreach (var p in o.Properties())
            {
                var key = p.Name; var v = p.Value; var a = at.Key(key); r.Seen(key);
                switch (key)
                {
                    case "a": r.a = R.Int(v, a); break;
                    case "ab": r.ab = OpAbDef.Read(v, a); break;
                    case "area": r.area = AreaDef.Read(v, a); break;
                    case "asc": r.asc = R.Bool(v, a); break;
                    case "base": r.@base = R.Int(v, a); break;
                    case "bonus": r.bonus = R.Int(v, a); break;
                    case "by": r.by = R.Str(v, a); break;
                    case "coin": r.coin = R.IntList(v, a); break;
                    case "cs": r.cs = R.Str(v, a); break;
                    case "d": r.d = R.Int(v, a); break;
                    case "dir": r.dir = R.Int(v, a); break;
                    case "div": r.div = R.Int(v, a); break;
                    case "free": r.free = R.Bool(v, a); break;
                    case "from": r.@from = R.Str(v, a); break;
                    case "front": r.front = R.Bool(v, a); break;
                    case "gt": r.gt = R.Bool(v, a); break;
                    case "h": r.h = R.Int(v, a); break;
                    case "half": r.half = R.Bool(v, a); break;
                    case "id": r.id = R.Str(v, a); break;
                    case "ifNeg": r.ifNeg = R.Bool(v, a); break;
                    case "ifPrev": r.ifPrev = R.Bool(v, a); break;
                    case "into": r.@into = R.Str(v, a); break;
                    case "k": r.k = R.Int(v, a); break;
                    case "kind": r.kind = R.Str(v, a); break;
                    case "lv": r.lv = R.Int(v, a); break;
                    case "m": r.m = R.Str(v, a); break;
                    case "min": r.min = R.Int(v, a); break;
                    case "mine": r.mine = AreaDef.Read(v, a); break;
                    case "more": r.more = R.Int(v, a); break;
                    case "mul": r.mul = R.Int(v, a); break;
                    case "n": r.n = R.Int(v, a); break;
                    case "need": r.need = R.Int(v, a); break;
                    case "op": r.op = R.Str(v, a); break;
                    case "per": r.per = R.Int(v, a); break;
                    case "phys": r.phys = R.Bool(v, a); break;
                    case "plus": r.plus = R.Int(v, a); break;
                    case "pool": r.pool = R.Str(v, a); break;
                    case "sapMul": r.sapMul = R.Int(v, a); break;
                    case "side": r.side = R.Str(v, a); break;
                    case "skip": r.skip = R.Int(v, a); break;
                    case "splash": r.splash = R.Int(v, a); break;
                    case "st": r.st = JsStrOrList.Read(v, a); break;
                    case "stay": r.stay = R.Bool(v, a); break;
                    case "step": r.step = R.Int(v, a); break;
                    case "tag": r.tag = R.Str(v, a); break;
                    case "taunt": r.taunt = R.Bool(v, a); break;
                    case "to": r.to = R.Str(v, a); break;
                    case "tok": r.tok = R.Str(v, a); break;
                    case "v": r.v = R.Int(v, a); break;
                    case "ward": r.ward = R.Int(v, a); break;
                    case "which": r.which = R.Str(v, a); break;
                    case "x": r.x = JsNumStr.Read(v, a); break;
                    case "xs": r.xs = R.IntList(v, a); break;
                    case "y": r.y = R.Str(v, a); break;
                    case "zero": r.zero = R.Bool(v, a); break;
                    default: throw at.Unknown(key);
                }
            }
            return r;
        }
    }
}
