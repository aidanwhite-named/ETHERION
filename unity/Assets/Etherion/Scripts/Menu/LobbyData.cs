using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 3: 대기실이 그리는 값 — 서버가 준 me(Net.Me) 사본에서 읽기만 한다(store.js ownsGroup · deck · deckPlayable · renderLobbyDeck).
    //   덱이 바른지는 서버가 저장할 때 이미 본다(saveDeck → validateDeck) — 기기는 장수만 센다.
    public static class LobbyData
    {
        public static readonly Dictionary<string, string> TypeName = new Dictionary<string, string>
        {
            { "unit", "유닛" }, { "atk", "공격 마법" }, { "def", "방어 마법" }, { "any", "공용 마법" }, { "hand", "계략 마법" }, { "item", "아이템" },
        };

        public static bool AllCards(JObject me) { return me != null && (me.Value<bool?>("admin") == true || me.Value<bool?>("guest") == true); }

        public static bool Owns(JObject me, string g)
        {
            if (me == null) return false;
            if (AllCards(me)) return true;
            var o = me["owned"] as JObject;
            return o != null && o.Value<bool?>(g) == true;
        }

        // 덱 카드(차례 그대로). 가진 깃발인데 덱이 없으면 기본 덱(store.js deck → freshDeck)
        public static OrderedMap<string, int> Cards(GameData D, JObject me, string g)
        {
            var m = new OrderedMap<string, int>();
            var d = me == null ? null : me["decks"] is JObject ds ? ds[g] as JObject : null;
            var cards = d == null ? null : d["cards"] as JObject;
            if (cards == null)
            {
                if (D.STARTER_DECKS.ContainsKey(g)) foreach (var kv in D.STARTER_DECKS[g]) m[kv.Key] = kv.Value;
                return m;
            }
            foreach (var p in cards.Properties()) { int n = p.Value.Type == JTokenType.Integer ? (int)p.Value : 0; if (n > 0) m[p.Name] = n; }
            return m;
        }

        public static string DeckName(GameData D, JObject me, string g)
        {
            var d = me == null ? null : me["decks"] is JObject ds ? ds[g] as JObject : null;
            var n = d == null ? null : d.Value<string>("name");
            return string.IsNullOrEmpty(n) ? D.T.GROUPS[g].name + " 덱" : n;
        }

        // v3.48 친구 초대 체험 덱(js/quests.js trialDeckOf): me.trial { from, group, name, cards, until } — 기한 안이고 카드 · 깃발이 맞을 때만
        public static JObject Trial(GameData D, JObject me, long nowMs = 0)
        {
            var T = me?["trial"] as JObject; if (T == null || !(T["cards"] is JObject)) return null;
            string g = (string)T["group"]; if (g == null || !D.T.GROUPS.ContainsKey(g)) return null;
            long until = T["until"] != null && (T["until"].Type == JTokenType.Integer || T["until"].Type == JTokenType.Float) ? (long)(double)T["until"] : 0;
            if (nowMs == 0) nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return nowMs < until ? T : null;
        }
        public static OrderedMap<string, int> TrialCards(GameData D, JObject me)
        {
            var m = new OrderedMap<string, int>(); var T = Trial(D, me); if (T == null) return m;
            foreach (var p in ((JObject)T["cards"]).Properties()) { int n = p.Value.Type == JTokenType.Integer ? (int)p.Value : 0; if (n > 0 && D.CARDS.ContainsKey(p.Name)) m[p.Name] = n; }
            return m;
        }
        // 남은 시간 글("3일 5시간 남음" — js trialBannerHTML)
        public static string TrialLeft(JObject T, long nowMs = 0)
        {
            if (nowMs == 0) nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long left = Math.Max(0, (long)(double)T["until"] - nowMs), days = left / 86400000L, hours = left % 86400000L / 3600000L;
            return (days > 0 ? days + "일 " : "") + hours + "시간 남음";
        }

        public static int Count(OrderedMap<string, int> m) { int n = 0; foreach (var kv in m) n += kv.Value; return n; }

        public static bool Playable(GameData D, JObject me, string g)
        {
            if (!Owns(me, g)) return false;   // 가진 깃발에 덱이 없으면 기본 덱(store.js deck이 만들어 둠)
            return Count(Cards(D, me, g)) == D.RULES.deckSize;
        }

        // 대기실이 처음 고를 깃발: 등록 때 고른 것(me.group) → 가진 것 중 첫째
        public static string FirstGroup(GameData D, JObject me)
        {
            var g = me == null ? null : me.Value<string>("group");
            if (g != null && D.T.GROUPS.ContainsKey(g) && Owns(me, g)) return g;
            foreach (var x in D.Manifest.groups) if (Owns(me, x)) return x;
            return D.Manifest.groups[0];
        }

        public static string KindOf(CardDef c) { return c.type == "unit" ? "unit" : c.type == "item" ? "item" : "spell"; }

        // 덱 보기 줄: 종류(유닛 · 마법 · 아이템)마다 레벨 · 등급 · id 차례(sortDeckCards)
        public sealed class Row { public string id, name, sub, grade; public int lv, n; public CardDef c; }
        public static List<(string kind, string label, int total, List<Row> rows)> Sections(GameData D, OrderedMap<string, int> cards)
        {
            var order = new Dictionary<string, int> { { "unit", 0 }, { "atk", 1 }, { "def", 2 }, { "any", 3 }, { "hand", 4 }, { "item", 5 } };
            var rows = new List<Row>();
            foreach (var kv in cards)
            {
                if (kv.Value <= 0 || !D.CARDS.ContainsKey(kv.Key)) continue;
                var c = D.CARDS[kv.Key];
                string sub = c.type == "unit" ? c.a + "/" + c.d + "/" + c.h : c.type == "item" ? "아이템" : TypeName.ContainsKey(c.type) ? TypeName[c.type] : c.type;
                rows.Add(new Row { id = kv.Key, name = c.name, sub = sub, lv = c.lv, n = kv.Value, c = c, grade = Grades.GradeOf(D, c) });
            }
            rows = rows.OrderBy(r => order.ContainsKey(r.c.type) ? order[r.c.type] : 9).ThenBy(r => r.lv)
                .ThenBy(r => D.T.GRADES.ContainsKey(r.grade) ? D.T.GRADES[r.grade].rank : 0).ThenBy(r => r.id, System.StringComparer.Ordinal).ToList();
            var outp = new List<(string, string, int, List<Row>)>();
            foreach (var sec in new[] { ("unit", "유닛"), ("spell", "마법"), ("item", "아이템") })
            {
                var rs = rows.Where(r => KindOf(r.c) == sec.Item1).ToList();
                if (rs.Count > 0) outp.Add((sec.Item1, sec.Item2, rs.Sum(r => r.n), rs));
            }
            return outp;
        }

        // 등급별 장수(GRADE_IDS 차례)
        public static List<(string grade, int n)> GradeCounts(GameData D, OrderedMap<string, int> cards)
        {
            var n = new Dictionary<string, int>();
            foreach (var kv in cards) if (kv.Value > 0 && D.CARDS.ContainsKey(kv.Key)) { var g = Grades.GradeOf(D, D.CARDS[kv.Key]); n[g] = (n.ContainsKey(g) ? n[g] : 0) + kv.Value; }
            var outp = new List<(string, int)>();
            foreach (var kv in D.T.GRADES) if (n.ContainsKey(kv.Key)) outp.Add((kv.Key, n[kv.Key]));
            return outp;
        }
    }
}
