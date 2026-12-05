using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 10: 서버가 준 "내가 볼 판"(server/matchwork.js mView) → 화면의 판(Match). 웹 Online.srvApply와 같은 일.
    //   서버는 상대 손패를 uid만({ uid }), 두 덱을 장수만(deckN), 상대가 뒷면으로 놓은 마법을 자리만({ uid, hid: 1 }) 준다 —
    //   이 기기는 그 카드를 모르므로 자리 카드(아무 카드 · 아무 마법 카드)로 채운다. 화면은 상대 손패를 뒷면으로, 뒷면 마법은 SpellHidden으로 가린다.
    //   읽기는 Core의 엄격한 상태 읽기(StateJson — 모르는 열쇠는 오류)를 쓴다. Core에 공개 입구가 없어(규칙 패키지는 고치지 않는다) 리플렉션으로 부른다.
    public static class OnlineView
    {
        static MethodInfo reader;

        // 이 기기가 모르는 카드의 자리
        public static string HandHolder(GameData D) { foreach (var kv in D.CARDS) return kv.Key; return ""; }
        public static string SpellHolder(GameData D) { foreach (var kv in D.CARDS) if (kv.Value.type == "spell") return kv.Key; return HandHolder(D); }

        // view: { turn, phase, attacker, winner, reason, uid, rules, kills, leave, players }
        public static Match Read(GameData D, JObject view, IList<string> names, IList<string> groups)
        {
            if (view == null) throw new ArgumentNullException("view");
            string hold = HandHolder(D), spell = SpellHolder(D);
            var ps = new JArray();
            foreach (JObject vp in (JArray)view["players"])
            {
                var o = (JObject)vp.DeepClone();
                int deckN = o.Value<int?>("deckN") ?? 0;
                o.Remove("deckN"); o.Remove("ether");
                if (o["hand"] is JArray hand)
                    foreach (var h in hand.OfType<JObject>()) if (h["id"] == null) h["id"] = hold;
                if (o["field"] is JArray field)
                    for (int i = 0; i < field.Count; i++)
                        if (field[i] is JObject f && f["hid"] != null) field[i] = new JObject { ["uid"] = f["uid"], ["id"] = spell };
                var deck = new JArray(); for (int i = 0; i < deckN; i++) deck.Add(hold);
                o["deck"] = deck;
                ps.Add(o);
            }
            var state = new JObject { ["turn"] = view["turn"], ["attacker"] = view["attacker"], ["phase"] = view["phase"], ["uid"] = view["uid"], ["players"] = ps };
            var m = ReadState(D, state);
            m.rules = Rules(view["rules"] as JObject);
            m.kills = view["kills"] is JArray k && k.Count == 2 ? new[] { (int)k[0], (int)k[1] } : new[] { 0, 0 };
            m.leave = new OrderedMap<int, string>();
            if (view["leave"] is JObject lv) foreach (var p in lv.Properties()) { int u; if (int.TryParse(p.Name, out u)) m.leave[u] = (string)p.Value; }
            m.winner = view["winner"] == null || view["winner"].Type == JTokenType.Null ? (int?)null : (int)view["winner"];
            m.reason = (string)view["reason"] ?? "";
            m.mode = "online";
            m.rand = () => .5;   // 이 판에서 뽑기 · 섞기의 결과는 서버가 정한다(덮인다)
            m.cfg = new MatchCfg
            {
                mode = "online", rules = m.rules,
                p0 = new SideCfg { name = Name(names, 0), group = Name(groups, 0), isAI = false },
                p1 = new SideCfg { name = Name(names, 1), group = Name(groups, 1), isAI = false },
            };
            m.vlog = new List<VlogEntry>();   // 내 준비 수를 받아 서버로 보낸다
            foreach (var p in m.players) p.isAI = false;
            return m;
        }

        // 전투 시작 그림(cloneForCombat — { idx, name, life, crystals, burn, fell, reload, bonus, light, field })
        public static Player[] Players(GameData D, JArray start)
        {
            var ps = new JArray();
            foreach (JObject p in start) { var o = (JObject)p.DeepClone(); if (o["hand"] == null) o["hand"] = new JArray(); ps.Add(o); }
            var m = ReadState(D, new JObject { ["turn"] = 0, ["attacker"] = 0, ["phase"] = "combat", ["uid"] = 0, ["players"] = ps });
            foreach (var p in m.players) { p.hand = null; }
            return m.players;
        }

        public static MatchRules Rules(JObject r)
        {
            var x = new MatchRules();
            if (r == null) return x;
            x.defAll = r.Value<int?>("defAll"); x.hpAll = r.Value<int?>("hpAll"); x.coinMul = r.Value<int?>("coinMul");
            x.lifeTide = r.Value<int?>("lifeTide"); x.handSize = r.Value<int?>("handSize");
            x.noHeal = r.Value<bool?>("noHeal"); x.freeItem = r.Value<bool?>("freeItem"); x.noSpell = r.Value<bool?>("noSpell");
            x.name = r.Value<string>("name"); x.text = r.Value<string>("text");
            return x;
        }

        static string Name(IList<string> a, int i) { return a != null && i < a.Count ? a[i] : null; }

        static Match ReadState(GameData D, JObject state)
        {
            if (reader == null)
            {
                var t = typeof(Match).Assembly.GetType("Etherion.Core.State.StateJson", true);
                reader = t.GetMethod("ReadMatchState", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (reader == null) throw new MissingMethodException("StateJson.ReadMatchState");
            }
            try { return (Match)reader.Invoke(null, new object[] { state.ToString(Newtonsoft.Json.Formatting.None), D }); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }
    }
}
