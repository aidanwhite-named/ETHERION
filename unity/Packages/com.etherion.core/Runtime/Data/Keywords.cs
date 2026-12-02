using System.Collections.Generic;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    public sealed class UniqueAbilDef : JsObj
    {
        public string n, text;

        internal static UniqueAbilDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new UniqueAbilDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; r.Seen(k);
                switch (k)
                {
                    case "n": r.n = R.Str(v, at.Key(k)); break;
                    case "text": r.text = R.Str(v, at.Key(k)); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // RARE_AURA[깃발].eff — 합집합(깃발마다 한두 열쇠)
    public sealed class RareAuraEff : JsObj
    {
        public int a, d, amp, thorns, ward, magic;
        public bool leech;

        internal static RareAuraEff Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new RareAuraEff();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, a); break;
                    case "d": r.d = R.Int(v, a); break;
                    case "amp": r.amp = R.Int(v, a); break;
                    case "thorns": r.thorns = R.Int(v, a); break;
                    case "ward": r.ward = R.Int(v, a); break;
                    case "magic": r.magic = R.Int(v, a); break;
                    case "leech": r.leech = R.Bool(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    public sealed class RareAuraDef : JsObj
    {
        public string n, need, text;
        public RareAuraEff eff;

        internal static RareAuraDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new RareAuraDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "n": r.n = R.Str(v, a); break;
                    case "eff": r.eff = RareAuraEff.Read(v, a); break;
                    case "need": r.need = R.Str(v, a); break;
                    case "text": r.text = R.Str(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    public sealed class AbilWhen : JsObj
    {
        public List<string> both, atk, def;

        internal static AbilWhen Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new AbilWhen();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "both": r.both = R.StrList(v, a); break;
                    case "atk": r.atk = R.StrList(v, a); break;
                    case "def": r.def = R.StrList(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // keywords.json — 여덟 개 모두 있어야 한다
    public sealed class Keywords : JsObj
    {
        public OrderedMap<string, string> ITEM_KW, ITEM_KW_SHORT, SPELL_KW, SPELL_BRIEF;
        public OrderedMap<string, UniqueAbilDef> UNIQUE_ABIL;
        public OrderedMap<string, RareAuraDef> RARE_AURA;
        public AbilWhen ABIL_WHEN;
        public JsRegexDef ON_EQUIP_KW;

        internal static Keywords Read(JToken t, string file)
        {
            var at = new At(file, "");
            var o = R.Obj(t, at); var r = new Keywords();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "ITEM_KW": r.ITEM_KW = R.Map(v, a, R.Str); break;
                    case "ITEM_KW_SHORT": r.ITEM_KW_SHORT = R.Map(v, a, R.Str); break;
                    case "SPELL_KW": r.SPELL_KW = R.Map(v, a, R.Str); break;
                    case "SPELL_BRIEF": r.SPELL_BRIEF = R.Map(v, a, R.Str); break;
                    case "UNIQUE_ABIL": r.UNIQUE_ABIL = R.Map(v, a, UniqueAbilDef.Read); break;
                    case "RARE_AURA": r.RARE_AURA = R.Map(v, a, RareAuraDef.Read); break;
                    case "ABIL_WHEN": r.ABIL_WHEN = AbilWhen.Read(v, a); break;
                    case "ON_EQUIP_KW": r.ON_EQUIP_KW = JsRegexDef.Read(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            foreach (var need in new[] { "ITEM_KW", "ITEM_KW_SHORT", "SPELL_KW", "SPELL_BRIEF", "UNIQUE_ABIL", "RARE_AURA", "ABIL_WHEN", "ON_EQUIP_KW" })
                if (!r.Has(need)) throw at.Fail("missing key '" + need + "'");
            return r;
        }
    }
}
