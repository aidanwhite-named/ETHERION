using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // rules.json (JS의 RULES)
    public sealed class RulesDef : JsObj
    {
        public int deckSize, maxCopies, startLife, lifeCap, handSize, slots, essence, maxCrystals, crystalsPerTurn;
        public double coinP;

        internal static RulesDef Read(JToken t, string file)
        {
            var at = new At(file, "");
            var o = R.Obj(t, at); var r = new RulesDef();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "deckSize": r.deckSize = R.Int(v, a); break;
                    case "maxCopies": r.maxCopies = R.Int(v, a); break;
                    case "startLife": r.startLife = R.Int(v, a); break;
                    case "lifeCap": r.lifeCap = R.Int(v, a); break;
                    case "handSize": r.handSize = R.Int(v, a); break;
                    case "slots": r.slots = R.Int(v, a); break;
                    case "essence": r.essence = R.Int(v, a); break;
                    case "maxCrystals": r.maxCrystals = R.Int(v, a); break;
                    case "crystalsPerTurn": r.crystalsPerTurn = R.Int(v, a); break;
                    case "coinP": r.coinP = R.Num(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            foreach (var need in new[] { "deckSize", "maxCopies", "startLife", "lifeCap", "handSize", "slots", "essence", "maxCrystals", "crystalsPerTurn", "coinP" })
                if (!r.Has(need)) throw at.Fail("missing key '" + need + "'");
            return r;
        }
    }
}
