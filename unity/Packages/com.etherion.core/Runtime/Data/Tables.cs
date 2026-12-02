using System.Collections.Generic;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    public sealed class AbyssDef : JsObj
    {
        public string robCond, robGain;
        public double leech;
        public bool leechOver;

        internal static AbyssDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new AbyssDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "robCond": r.robCond = R.Str(v, a); break;
                    case "robGain": r.robGain = R.Str(v, a); break;
                    case "leech": r.leech = R.Num(v, a); break;
                    case "leechOver": r.leechOver = R.Bool(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    public sealed class FactionDef : JsObj
    {
        public string id, camp, name, en, motto, color;
        public List<string> groups;

        internal static FactionDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new FactionDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "id": r.id = R.Str(v, a); break;
                    case "camp": r.camp = R.Str(v, a); break;
                    case "name": r.name = R.Str(v, a); break;
                    case "en": r.en = R.Str(v, a); break;
                    case "motto": r.motto = R.Str(v, a); break;
                    case "color": r.color = R.Str(v, a); break;
                    case "groups": r.groups = R.StrList(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    public sealed class GroupDef : JsObj
    {
        public string name, @short, en, faction, role, el, glyph, color, ai, motto, blurb, id;

        internal static GroupDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new GroupDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "name": r.name = R.Str(v, a); break;
                    case "short": r.@short = R.Str(v, a); break;
                    case "en": r.en = R.Str(v, a); break;
                    case "faction": r.faction = R.Str(v, a); break;
                    case "role": r.role = R.Str(v, a); break;
                    case "el": r.el = R.Str(v, a); break;
                    case "glyph": r.glyph = R.Str(v, a); break;
                    case "color": r.color = R.Str(v, a); break;
                    case "ai": r.ai = R.Str(v, a); break;
                    case "motto": r.motto = R.Str(v, a); break;
                    case "blurb": r.blurb = R.Str(v, a); break;
                    case "id": r.id = R.Str(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    public sealed class GradeDef : JsObj
    {
        public string id, name, en, color;
        public double rank;

        internal static GradeDef Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new GradeDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "id": r.id = R.Str(v, a); break;
                    case "rank": r.rank = R.Num(v, a); break;
                    case "name": r.name = R.Str(v, a); break;
                    case "en": r.en = R.Str(v, a); break;
                    case "color": r.color = R.Str(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // tables.json — 22개 모두 있어야 한다. 이름은 JS 전역 이름 그대로.
    public sealed class Tables : JsObj
    {
        public OrderedMap<string, string> RETIRED_CARDS, UNIQUE_ABIL_SHORT, STAT_KO, PIN_KO, PIN_MARK, STAT_ICON, ITEM_KW_GEN, CARD_GRADES;
        public OrderedMap<string, bool> GONE_CARDS;
        public OrderedMap<string, int> ELF_BOW_UNITS, DECK_GRADE_PT;
        public OrderedMap<string, FactionDef> FACTIONS;
        public OrderedMap<string, GroupDef> GROUPS;
        public OrderedMap<string, GradeDef> GRADES;
        public AbyssDef ABYSS;
        public int UNIQUE_DECK_MAX, ABIL_CAP;
        public List<string> PIN_KO_KEYS, ABIL_SLOT_KEYS, CLASS_NAMES;
        public List<List<string>> SP_ABIL_NAMES;   // [이름 열쇠, 글] 쌍
        public JsRegexDef COIN_NOTE;

        static readonly string[] All =
        {
            "RETIRED_CARDS", "GONE_CARDS", "UNIQUE_ABIL_SHORT", "UNIQUE_DECK_MAX", "ABYSS", "ELF_BOW_UNITS", "FACTIONS", "GROUPS", "STAT_KO",
            "PIN_KO", "PIN_MARK", "PIN_KO_KEYS", "STAT_ICON", "SP_ABIL_NAMES", "ABIL_CAP", "ABIL_SLOT_KEYS", "ITEM_KW_GEN", "COIN_NOTE",
            "CLASS_NAMES", "GRADES", "CARD_GRADES", "DECK_GRADE_PT"
        };

        internal static Tables Read(JToken t, string file)
        {
            var at = new At(file, "");
            var o = R.Obj(t, at); var r = new Tables();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "RETIRED_CARDS": r.RETIRED_CARDS = R.Map(v, a, R.Str); break;
                    case "GONE_CARDS": r.GONE_CARDS = R.Map(v, a, R.Bool); break;
                    case "UNIQUE_ABIL_SHORT": r.UNIQUE_ABIL_SHORT = R.Map(v, a, R.Str); break;
                    case "UNIQUE_DECK_MAX": r.UNIQUE_DECK_MAX = R.Int(v, a); break;
                    case "ABYSS": r.ABYSS = AbyssDef.Read(v, a); break;
                    case "ELF_BOW_UNITS": r.ELF_BOW_UNITS = R.Map(v, a, R.Int); break;
                    case "FACTIONS": r.FACTIONS = R.Map(v, a, FactionDef.Read); break;
                    case "GROUPS": r.GROUPS = R.Map(v, a, GroupDef.Read); break;
                    case "STAT_KO": r.STAT_KO = R.Map(v, a, R.Str); break;
                    case "PIN_KO": r.PIN_KO = R.Map(v, a, R.Str); break;
                    case "PIN_MARK": r.PIN_MARK = R.Map(v, a, R.Str); break;
                    case "PIN_KO_KEYS": r.PIN_KO_KEYS = R.StrList(v, a); break;
                    case "STAT_ICON": r.STAT_ICON = R.Map(v, a, R.Str); break;
                    case "SP_ABIL_NAMES": r.SP_ABIL_NAMES = R.List(v, a, R.StrList); break;
                    case "ABIL_CAP": r.ABIL_CAP = R.Int(v, a); break;
                    case "ABIL_SLOT_KEYS": r.ABIL_SLOT_KEYS = R.StrList(v, a); break;
                    case "ITEM_KW_GEN": r.ITEM_KW_GEN = R.Map(v, a, R.Str); break;
                    case "COIN_NOTE": r.COIN_NOTE = JsRegexDef.Read(v, a); break;
                    case "CLASS_NAMES": r.CLASS_NAMES = R.StrList(v, a); break;
                    case "GRADES": r.GRADES = R.Map(v, a, GradeDef.Read); break;
                    case "CARD_GRADES": r.CARD_GRADES = R.Map(v, a, R.Str); break;
                    case "DECK_GRADE_PT": r.DECK_GRADE_PT = R.Map(v, a, R.Int); break;
                    default: throw at.Unknown(k);
                }
            }
            foreach (var need in All) if (!r.Has(need)) throw at.Fail("missing key '" + need + "'");
            return r;
        }
    }
}
