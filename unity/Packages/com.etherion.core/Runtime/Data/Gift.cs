using System.Collections.Generic;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // 유닛 gift(능력 묶음). 필드 이름 = JS 열쇠. 없는 열쇠는 기본값(0 · false · null)이고 Has(열쇠)로 가른다.
    public sealed class Gift : JsObj
    {
        public int arcane, aura, bleed, calm, chain, every, farmor, heal, ignite, pact, regen, shield, thorns, @throw, tidal, ward;
        public bool bash, conduct, firm, leech, purify, rob, swell, taunt, veil;
        public JsNumBool crit, magic, ranged, shred;
        public string auraG, evName, evText, u;
        // 규칙이 읽는 미리 계산한 값(tools/oracle/export.js ruleFields — 설계 6.2 "규칙은 한국어 글을 읽지 않는다"). 글(evName · 능력 글)은 화면용으로 남는다.
        //   slotKeys: 능력 칸 열쇠를 카드에 보이는 차례로(js/cards.js abilSlotsOf의 결과 · 장착할 때 한 번인 칸은 이미 뺌). 모든 gift · item에 꼭 있다(빈 목록 가능).
        //   evKind · evN: evName이 있고 "amp"(/^증폭/ — engine.js:42) 또는 "life"(/^생명 \+/ — game.js:189)일 때만. evN = parseInt(evName.replace(/\D/g, "")) || 0.
        public List<string> slotKeys;
        public string evKind;
        public int evN;

        internal static Gift ReadOrNull(JToken t, At at) { return t.Type == JTokenType.Null ? null : Read(t, at); }

        internal static Gift Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var g = new Gift();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); g.Seen(k);
                switch (k)
                {
                    case "arcane": g.arcane = R.Int(v, a); break;
                    case "aura": g.aura = R.Int(v, a); break;
                    case "auraG": g.auraG = R.Str(v, a); break;
                    case "bash": g.bash = R.Bool(v, a); break;
                    case "bleed": g.bleed = R.Int(v, a); break;
                    case "calm": g.calm = R.Int(v, a); break;
                    case "chain": g.chain = R.Int(v, a); break;
                    case "conduct": g.conduct = R.Bool(v, a); break;
                    case "crit": g.crit = R.NumBool(v, a); break;
                    case "evName": g.evName = R.Str(v, a); break;
                    case "evText": g.evText = R.Str(v, a); break;
                    case "evKind": g.evKind = R.Str(v, a); break;
                    case "evN": g.evN = R.Int(v, a); break;
                    case "slotKeys": g.slotKeys = R.StrList(v, a); break;
                    case "every": g.every = R.Int(v, a); break;
                    case "farmor": g.farmor = R.Int(v, a); break;
                    case "firm": g.firm = R.Bool(v, a); break;
                    case "heal": g.heal = R.Int(v, a); break;
                    case "ignite": g.ignite = R.Int(v, a); break;
                    case "leech": g.leech = R.Bool(v, a); break;
                    case "magic": g.magic = R.NumBool(v, a); break;
                    case "pact": g.pact = R.Int(v, a); break;
                    case "purify": g.purify = R.Bool(v, a); break;
                    case "ranged": g.ranged = R.NumBool(v, a); break;
                    case "regen": g.regen = R.Int(v, a); break;
                    case "rob": g.rob = R.Bool(v, a); break;
                    case "shield": g.shield = R.Int(v, a); break;
                    case "shred": g.shred = R.NumBool(v, a); break;
                    case "swell": g.swell = R.Bool(v, a); break;
                    case "taunt": g.taunt = R.Bool(v, a); break;
                    case "thorns": g.thorns = R.Int(v, a); break;
                    case "throw": g.@throw = R.Int(v, a); break;
                    case "tidal": g.tidal = R.Int(v, a); break;
                    case "u": g.u = R.Str(v, a); break;
                    case "veil": g.veil = R.Bool(v, a); break;
                    case "ward": g.ward = R.Int(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            if (g.slotKeys == null) throw at.Fail("missing key 'slotKeys' (tools/oracle/export.js ruleFields)");
            if (g.evKind != null && g.evKind != "amp" && g.evKind != "life") throw at.Fail("evKind must be 'amp' or 'life', got '" + g.evKind + "'");
            if (g.evKind != null && g.evName == null) throw at.Fail("evKind '" + g.evKind + "' needs evName");
            return g;
        }
    }
}
