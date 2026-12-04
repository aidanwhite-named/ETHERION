using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 7: 교역소가 그리는 값(js/trade.js TA · Store.tradeBlock · tradeable · escrowCheck, trade-ui.js tLeft · tAgo).
    //   거래 꾸러미 = { cards: {카드: 장수}, shards }. 맡기기 · 성사 · 정산은 모두 서버(/api/trade의 TradeLocal) — 기기는 미리 검사해 단추를 켜고 끌 뿐.
    public static class TA
    {
        static ShopMeta.Trade T { get { return ShopMeta.Shared.trade; } }
        static int Int(JToken t) { if (t == null || t.Type == JTokenType.Null) return 0; double v; return double.TryParse(t.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? (int)Math.Floor(v) : 0; }

        public static JObject Blank() { return new JObject { ["cards"] = new JObject(), ["shards"] = 0 }; }
        // TA.clean: 모르는 카드 · 0장 이하 빼기, 장수 maxCards까지, 조각 0 ~ maxShards
        public static JObject Clean(GameData D, JToken a)
        {
            var cards = new JObject();
            if (a?["cards"] is JObject src) foreach (var p in src.Properties()) { int k = Int(p.Value); if (k > 0 && D.CARDS.ContainsKey(p.Name)) cards[p.Name] = Math.Min(k, T.maxCards); }
            int s = Math.Max(0, Int(a?["shards"]));
            return new JObject { ["cards"] = cards, ["shards"] = Math.Min(T.maxShards, s) };
        }
        public static JObject Cards(JToken a) { return a?["cards"] as JObject ?? new JObject(); }
        public static int Shards(JToken a) { return Int(a?["shards"]); }
        public static int N(JToken a) { return Cards(a).Properties().Sum(p => Math.Max(0, Int(p.Value))); }
        public static int Of(JToken a, string id) { return Int(Cards(a)[id]); }
        public static List<string> Ids(JToken a) { return Cards(a).Properties().Where(p => Int(p.Value) > 0).Select(p => p.Name).ToList(); }
        public static bool Empty(JToken a) { return N(a) == 0 && Shards(a) == 0; }
        public static bool Covers(JToken a, JToken want)
        {
            foreach (var id in Ids(want)) if (Of(a, id) < Of(want, id)) return false;
            return Shards(a) >= Shards(want);
        }
        public static string Key(JToken a) { return string.Join(",", Ids(a).OrderBy(x => x, StringComparer.Ordinal).Select(id => id + ":" + Of(a, id))) + "|" + Shards(a); }
        // 「불씨 수습생」 ×2 · 300 조각 (글꼴에 「」가 없어 “”)
        public static string Text(GameData D, JToken a)
        {
            var o = Ids(a).Select(id => "“" + (D.CARDS.ContainsKey(id) ? D.CARDS[id].name : id) + "”" + (Of(a, id) > 1 ? " ×" + Of(a, id) : "")).ToList();
            if (Shards(a) > 0) o.Add(ShopData.Fmt(Shards(a)));
            return o.Count > 0 ? string.Join(" · ", o) : "없음";
        }
        public static string TopGrade(GameData D, JToken a)
        {
            string best = null; double br = -1;
            foreach (var id in Ids(a)) { if (!D.CARDS.ContainsKey(id)) continue; var g = Grades.GradeOf(D, D.CARDS[id]); double r = D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g].rank : 0; if (r > br) { br = r; best = g; } }
            return best;
        }
        public static void Add(JObject a, string id, int k) { var c = Cards(a); int n = Of(a, id) + k; if (n > 0) c[id] = n; else c.Remove(id); a["cards"] = c; }
    }

    public sealed class TradeData
    {
        public readonly GameData D; public JObject Me;
        public ShopMeta.Trade T { get { return ShopMeta.Shared.trade; } }
        public TradeData(GameData d, JObject me) { D = d; Me = me; }
        static int Int(JToken t) { if (t == null || t.Type == JTokenType.Null) return 0; double v; return double.TryParse(t.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? (int)Math.Floor(v) : 0; }
        public string Id { get { return (string)Me?["id"]; } }
        public int Gold { get { return Int(Me?["gold"]); } }
        public int Have(string id) { return Int((Me?["collection"] as JObject)?[id]); }
        int Use(string kind, string id) { if (!D.CARDS.ContainsKey(id)) return 0; var d = (Me?[kind] as JObject)?[D.CARDS[id].group] as JObject; return Int((d?["cards"] as JObject)?[id]); }
        public int InDeck(string id) { return Math.Max(Use("decks", id), Use("drafts", id)); }
        public int Tradeable(string id) { return D.CARDS.ContainsKey(id) ? Math.Max(0, Have(id) - InDeck(id)) : 0; }

        // Store.tradeBlock(서버 모드): 관리자 · 필멸자 · 새 모험가(등록 24시간 · 대전 3판). null이면 거래할 수 있음
        public string Block(long now)
        {
            if (Me == null) return "로그인이 필요합니다.";
            if (Me.Value<bool?>("admin") == true) return "관리자 계정은 모든 카드를 가진 계정이라 거래에 참여할 수 없습니다. 둘러보기와 시험 도구(지금 마감)만 쓸 수 있습니다.";
            if (Me.Value<bool?>("guest") == true) return "필멸자 계정은 모든 카드를 빌려 쓰는 계정이라 거래할 수 없습니다. '새 모험가'로 등록하면 거래할 수 있습니다.";
            double created = Me["created"] != null && Me["created"].Type != JTokenType.Null ? (double)Me["created"] : 0;
            double hrs = (now - created) / 3600e3; int n = Int(Me["stats"]?["w"]) + Int(Me["stats"]?["l"]);
            if (hrs < T.newHours || n < T.newMatches) return "새 모험가는 등록하고 " + T.newHours + "시간이 지나고 대전을 " + T.newMatches + "판 마쳐야 거래할 수 있습니다. (지금 " + (int)Math.Floor(hrs) + "시간 · " + n + "판)";
            return null;
        }
        // Store.escrowCheck: 맡길 수 있나 — null이면 됨
        public string EscrowCheck(JToken a, long now)
        {
            var b = Block(now); if (b != null) return b;
            foreach (var id in TA.Ids(a))
            {
                int can = Tradeable(id);
                if (TA.Of(a, id) > can) { int inDeck = InDeck(id); return "걸 수 없는 카드: “" + D.CARDS[id].name + "” " + TA.Of(a, id) + "장 (거래 가능 " + can + "장" + (inDeck > 0 ? " · 덱에 " + inDeck + "장" : "") + "). 덱에 든 장수는 걸 수 없습니다."; }
            }
            if (TA.Shards(a) > Gold) return "환석 조각이 부족합니다. (" + ShopData.Fmt(TA.Shards(a)) + " 필요, 지갑 " + ShopData.Fmt(Gold) + ")";
            return null;
        }
        // 꾸러미의 한쪽(give: 내 카드 · want: 모든 카드)에 이 카드를 더 넣을 자리
        public int Room(string side, JToken a, string id) { return side == "give" ? Tradeable(id) - TA.Of(a, id) : CardFns.MaxCopiesOf(D, D.CARDS[id]) - TA.Of(a, id); }

        // 남은 시간: 3일 4시간 · 5시간 12분 · 12:09
        public static string Left(double ms)
        {
            if (ms <= 0) return "마감";
            long s = (long)Math.Ceiling(ms / 1000); long d = s / 86400, h = s % 86400 / 3600, m = s % 3600 / 60, ss = s % 60;
            if (d > 0) return d + "일 " + h + "시간";
            if (h > 0) return h + "시간 " + m + "분";
            return m + ":" + ss.ToString("00");
        }
        public static string Ago(double at, long now)
        {
            long s = Math.Max(0, (long)Math.Round((now - at) / 1000));
            if (s < 60) return "방금"; if (s < 3600) return s / 60 + "분 전"; if (s < 86400) return s / 3600 + "시간 전";
            return s / 86400 + "일 전";
        }
        public static string KindName(string k) { return k == "auction" ? "경매" : k == "live" ? "실시간" : "교환 제안"; }
    }
}
