using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // 카드 정의(읽기 전용으로 쓴다). 필드 이름 = JS 열쇠.
    // 열쇠가 없던 것과 null이던 것은 Has(열쇠)로 가른다. 없는 열쇠의 값은 기본값(0 · false · null).
    public sealed class CardDef : JsObj
    {
        public string id, type, name, group, faction, el, cl, kin, rev, flavor, grade, cat, anchor, prevText, text, @base, classSpell;
        public int lv, up, a, d, h, limit;
        public double? w, team, e, eA, eB;
        public bool active, retired, still, tok, special, unique, legend, anyItem, comeback, opening;
        public List<CoinDef> co, origCo, v12Co;
        public List<int> orig, v12;
        public List<string> cls;
        public StatSet @lock;
        public PinDef pin;
        public Gift gift;
        public ItemDef item;
        public List<OpDef> ops;
        public CostDef cost, gain;

        internal static CardDef Read(JToken t, string owner)
        {
            var at = new At(owner, "");
            var o = R.Obj(t, at); var c = new CardDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); c.Seen(k);
                switch (k)
                {
                    case "a": c.a = R.Int(v, a); break;
                    case "active": c.active = R.Bool(v, a); break;
                    case "anchor": c.anchor = R.Str(v, a); break;
                    case "anyItem": c.anyItem = R.Bool(v, a); break;
                    case "base": c.@base = R.StrOrNull(v, a); break;
                    case "cat": c.cat = R.Str(v, a); break;
                    case "cl": c.cl = R.Str(v, a); break;
                    case "classSpell": c.classSpell = R.StrOrNull(v, a); break;
                    case "cls": c.cls = R.StrList(v, a); break;
                    case "co": c.co = R.List(v, a, CoinDef.Read); break;
                    case "comeback": c.comeback = R.Bool(v, a); break;
                    case "cost": c.cost = CostDef.Read(v, a); break;
                    case "d": c.d = R.Int(v, a); break;
                    case "e": c.e = R.Num(v, a); break;
                    case "eA": c.eA = R.Num(v, a); break;
                    case "eB": c.eB = R.Num(v, a); break;
                    case "el": c.el = R.Str(v, a); break;
                    case "faction": c.faction = R.Str(v, a); break;
                    case "flavor": c.flavor = R.Str(v, a); break;
                    case "gain": c.gain = CostDef.Read(v, a); break;
                    case "gift": c.gift = Gift.ReadOrNull(v, a); break;
                    case "grade": c.grade = R.Str(v, a); break;
                    case "group": c.group = R.Str(v, a); break;
                    case "h": c.h = R.Int(v, a); break;
                    case "id": c.id = R.Str(v, a); break;
                    case "item": c.item = ItemDef.Read(v, a); break;
                    case "kin": c.kin = R.Str(v, a); break;
                    case "legend": c.legend = R.Bool(v, a); break;
                    case "limit": c.limit = R.Int(v, a); break;
                    case "lock": c.@lock = StatSet.ReadOrNull(v, a); break;
                    case "lv": c.lv = R.Int(v, a); break;
                    case "name": c.name = R.Str(v, a); break;
                    case "opening": c.opening = R.Bool(v, a); break;
                    case "ops": c.ops = R.List(v, a, OpDef.Read); break;
                    case "orig": c.orig = R.ListOrNull(v, a, R.Int); break;
                    case "origCo": c.origCo = R.ListOrNull(v, a, CoinDef.Read); break;
                    case "pin": c.pin = PinDef.ReadOrNull(v, a); break;
                    case "prevText": c.prevText = R.Str(v, a); break;
                    case "retired": c.retired = R.Bool(v, a); break;
                    case "rev": c.rev = R.Str(v, a); break;
                    case "special": c.special = R.Bool(v, a); break;
                    case "still": c.still = R.Bool(v, a); break;
                    case "team": c.team = R.NumOrNull(v, a); break;
                    case "text": c.text = R.Str(v, a); break;
                    case "tok": c.tok = R.Bool(v, a); break;
                    case "type": c.type = R.Str(v, a); break;
                    case "unique": c.unique = R.Bool(v, a); break;
                    case "up": c.up = R.Int(v, a); break;
                    case "v12": c.v12 = R.ListOrNull(v, a, R.Int); break;
                    case "v12Co": c.v12Co = R.ListOrNull(v, a, CoinDef.Read); break;
                    case "w": c.w = R.NumOrNull(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            if (c.id != owner) throw at.Fail("id '" + c.id + "' differs from its key");
            return c;
        }
    }
}
