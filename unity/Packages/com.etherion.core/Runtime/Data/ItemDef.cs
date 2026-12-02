using System.Collections.Generic;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // 아이템 정의의 "이전 값"(prev) 칸
    public sealed class PrevDef : JsObj
    {
        public int a, d, h, thorns, @throw, ward;
        public List<CoinDef> co;
        public JsNumBool magic;
        public StatSet set;   // null 이면 JSON null (없음과는 Has로 가른다)

        internal static PrevDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new PrevDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, a); break;
                    case "co": r.co = R.List(v, a, CoinDef.Read); break;
                    case "d": r.d = R.Int(v, a); break;
                    case "h": r.h = R.Int(v, a); break;
                    case "magic": r.magic = R.NumBool(v, a); break;
                    case "set": r.set = StatSet.ReadOrNull(v, a); break;
                    case "thorns": r.thorns = R.Int(v, a); break;
                    case "throw": r.@throw = R.Int(v, a); break;
                    case "ward": r.ward = R.Int(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // 아이템 정의. 필드 이름 = JS 열쇠. 없는 열쇠는 기본값이고 Has(열쇠)로 가른다.
    public sealed class ItemDef : JsObj
    {
        public int a, arcane, bleed, chain, d, every, h, heal, ignite, limit, lv, pact, regen, shield, shock, thorns, @throw, ward;
        public bool bash, conduct, devour, drain, firm, flow, huntfire, judge, leech, mark, mesmer, overload, riposte, sentry, special, taunt, veil;
        public JsNumBool crit, magic, ranged, shred;
        public double ev, ev9;
        public string cat, desc, evName, evText, g, icon, id, n;
        public List<string> abOrder, cls;
        public List<CoinDef> co;
        public StatSet @lock, set, to;
        public PinDef pin;
        public PrevDef prev;

        internal static ItemDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new ItemDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, a); break;
                    case "abOrder": r.abOrder = R.StrList(v, a); break;
                    case "arcane": r.arcane = R.Int(v, a); break;
                    case "bash": r.bash = R.Bool(v, a); break;
                    case "bleed": r.bleed = R.Int(v, a); break;
                    case "cat": r.cat = R.Str(v, a); break;
                    case "chain": r.chain = R.Int(v, a); break;
                    case "cls": r.cls = R.StrList(v, a); break;
                    case "co": r.co = R.List(v, a, CoinDef.Read); break;
                    case "conduct": r.conduct = R.Bool(v, a); break;
                    case "crit": r.crit = R.NumBool(v, a); break;
                    case "d": r.d = R.Int(v, a); break;
                    case "desc": r.desc = R.Str(v, a); break;
                    case "devour": r.devour = R.Bool(v, a); break;
                    case "drain": r.drain = R.Bool(v, a); break;
                    case "ev": r.ev = R.Num(v, a); break;
                    case "ev9": r.ev9 = R.Num(v, a); break;
                    case "evName": r.evName = R.Str(v, a); break;
                    case "evText": r.evText = R.Str(v, a); break;
                    case "every": r.every = R.Int(v, a); break;
                    case "firm": r.firm = R.Bool(v, a); break;
                    case "flow": r.flow = R.Bool(v, a); break;
                    case "g": r.g = R.Str(v, a); break;
                    case "h": r.h = R.Int(v, a); break;
                    case "heal": r.heal = R.Int(v, a); break;
                    case "huntfire": r.huntfire = R.Bool(v, a); break;
                    case "icon": r.icon = R.Str(v, a); break;
                    case "id": r.id = R.Str(v, a); break;
                    case "ignite": r.ignite = R.Int(v, a); break;
                    case "judge": r.judge = R.Bool(v, a); break;
                    case "leech": r.leech = R.Bool(v, a); break;
                    case "limit": r.limit = R.Int(v, a); break;
                    case "lock": r.@lock = StatSet.Read(v, a); break;
                    case "lv": r.lv = R.Int(v, a); break;
                    case "magic": r.magic = R.NumBool(v, a); break;
                    case "mark": r.mark = R.Bool(v, a); break;
                    case "mesmer": r.mesmer = R.Bool(v, a); break;
                    case "n": r.n = R.Str(v, a); break;
                    case "overload": r.overload = R.Bool(v, a); break;
                    case "pact": r.pact = R.Int(v, a); break;
                    case "pin": r.pin = PinDef.Read(v, a); break;
                    case "prev": r.prev = PrevDef.Read(v, a); break;
                    case "ranged": r.ranged = R.NumBool(v, a); break;
                    case "regen": r.regen = R.Int(v, a); break;
                    case "riposte": r.riposte = R.Bool(v, a); break;
                    case "sentry": r.sentry = R.Bool(v, a); break;
                    case "set": r.set = StatSet.Read(v, a); break;
                    case "shield": r.shield = R.Int(v, a); break;
                    case "shock": r.shock = R.Int(v, a); break;
                    case "shred": r.shred = R.NumBool(v, a); break;
                    case "special": r.special = R.Bool(v, a); break;
                    case "taunt": r.taunt = R.Bool(v, a); break;
                    case "thorns": r.thorns = R.Int(v, a); break;
                    case "throw": r.@throw = R.Int(v, a); break;
                    case "to": r.to = StatSet.Read(v, a); break;
                    case "veil": r.veil = R.Bool(v, a); break;
                    case "ward": r.ward = R.Int(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }
}
