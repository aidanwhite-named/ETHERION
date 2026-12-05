using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 8: 수첩이 그리는 값(js/quests.js questBookOf · questBookPct · questReady · questTierOf · 업적 v · titleName, js/level.js LEVEL.of · info, js/journal.js jrTabDot).
    //   퀘스트를 뽑고 · 세고 · 보상을 주는 일은 모두 서버(questSync · questClaim · questReroll · starClaim · achClaim · bookClaim · titleSet · rankClaim) — 기기는 me를 읽어 그릴 뿐.
    //   수치 · 글은 export_meta.js가 shopmeta.json의 journal로 뽑아 둔다.
    public sealed class JournalData
    {
        public readonly GameData D; public JObject Me;
        public static JObject J { get { return ShopMeta.Shared.journal; } }
        public JournalData(GameData d, JObject me) { D = d; Me = me; }
        static int Int(JToken t) { if (t == null || t.Type == JTokenType.Null) return 0; double v; return double.TryParse(t.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? (int)Math.Floor(v) : 0; }

        public bool Ok { get { return Me != null && Me.Value<bool?>("guest") != true && Me.Value<bool?>("admin") != true; } }   // questOk: 필멸자 · 관리자는 보상 없음
        public JObject Q { get { return Me?["quests"] as JObject ?? new JObject(); } }
        public JObject Ach { get { return Me?["ach"] as JObject ?? new JObject(); } }
        public JObject Rank { get { return Me?["rank"] as JObject ?? new JObject(); } }
        public List<string> BookGot { get { return (Me?["book"]?["got"] as JArray ?? new JArray()).Select(x => (string)x).ToList(); } }
        public List<string> Titles { get { return (Me?["titles"] as JArray ?? new JArray()).Select(x => (string)x).ToList(); } }
        public string Title { get { return (string)Me?["title"]; } }
        public bool Owns(string g) { return Me?["owned"]?[g] != null && Me["owned"][g].Type == JTokenType.Boolean && (bool)Me["owned"][g]; }

        // ── 글 ──
        public static JObject QuestDef(string id) { return (J["daily"] as JArray).Concat(J["weekly"] as JArray).OfType<JObject>().FirstOrDefault(d => (string)d["id"] == id); }
        public string QuestText(JToken q)
        {
            var d = QuestDef((string)q["id"]); if (d == null) return (string)q["id"];
            var f = (string)q["flag"];
            return ((string)d["text"]).Replace("{flag}", "“" + (f != null && D.T.GROUPS.ContainsKey(f) ? D.T.GROUPS[f].name : f) + "”");
        }
        public string TitleName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            if (id.StartsWith("flag:", StringComparison.Ordinal)) { var g = id.Substring(5); return D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name + "의 유산을 잇는 자" : ""; }
            return (string)J["titles"]?[id] ?? "";
        }
        public string CardOdds(JObject t)
        {
            string Nm(string g) { return D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g].name : g; }
            var ks = t.Properties().ToList();
            return ks.Count == 1 ? Nm(ks[0].Name) + " 카드" : string.Join(" / ", ks.Select(p => Nm(p.Name) + " " + Math.Round((double)p.Value * 100) + "%")) + " 카드";
        }
        public string StarWhat(JObject s)
        {
            var o = new List<string>();
            if (Int(s["gold"]) > 0) o.Add(ShopData.Fmt(Int(s["gold"])));
            if (Int(s["spins"]) > 0) o.Add("수레바퀴 표 " + Int(s["spins"]) + "장");
            if (s["card"] is JObject c) o.Add(CardOdds(c));
            if (s["title"] != null) o.Add("칭호 “" + TitleName((string)s["title"]) + "”");
            return string.Join(" · ", o);
        }

        // ── 레벨 · 등급 ──
        public static int LevelOf(long xp)
        {
            var t = J["level"]["table"] as JArray; int lo = 1, hi = (int)J["level"]["max"];
            while (lo < hi) { int m = (lo + hi + 1) >> 1; if (xp >= (long)t[m]) lo = m; else hi = m - 1; }
            return lo;
        }
        public int Level { get { return LevelOf(Me?["xp"] != null && Me["xp"].Type != JTokenType.Null ? (long)Me["xp"] : 0); } }
        public static JArray Tiers { get { return J["quest"]["tiers"] as JArray; } }
        public static int TierOf(int pts) { int t = 0; for (int i = 0; i < Tiers.Count; i++) if (pts >= (int)Tiers[i]["pts"]) t = i; return t; }
        public int BestTier { get { var r = Rank; return Math.Max(Int(r["bestTier"]), TierOf(Int(r["pts"]))); } }

        // ── 도감 ──
        static readonly Regex Summon = new Regex("^T[KS]-");
        Dictionary<string, List<string>> pool;
        public List<string> BookPool(string g)
        {
            if (pool == null) { pool = new Dictionary<string, List<string>>(); foreach (var c in D.CARD_LIST) { if (!string.IsNullOrEmpty(c.@base) || Summon.IsMatch(c.id) || !D.T.GROUPS.ContainsKey(c.group ?? "")) continue; if (!pool.ContainsKey(c.group)) pool[c.group] = new List<string>(); pool[c.group].Add(c.id); } }
            return pool.ContainsKey(g) ? pool[g] : new List<string>();
        }
        public struct Book { public int have, all, got, max, pct; }
        public Book BookOf(string g)
        {
            var col = Me?["collection"] as JObject; var b = new Book();
            foreach (var id in BookPool(g)) { int k = Int(col?[id]), m = CardFns.MaxCopiesOf(D, D.CARDS[id]); if (k > 0) b.have++; b.got += Math.Min(k, m); b.max += m; }
            b.all = BookPool(g).Count; b.pct = b.max > 0 ? (int)Math.Floor(b.got * 100.0 / b.max) : 0;
            return b;
        }
        public int BookPct { get { int h = 0, a = 0; foreach (var g in D.Manifest.groups) if (Owns(g)) { var b = BookOf(g); h += b.got; a += b.max; } return a > 0 ? (int)Math.Floor(h * 100.0 / a) : 0; } }

        // ── 업적 ──
        public static List<JObject> AchList { get { return (J["ach"] as JArray).OfType<JObject>().ToList(); } }
        public List<string> AchCats { get { return AchList.Select(a => (string)a["cat"]).Distinct().Where(c => c != "순례" || J.Value<bool>("pilOpen")).ToList(); } }
        public int AchValue(JObject a)
        {
            var v = (string)a["v"]; var A = Ach;
            if (v.StartsWith("c:", StringComparison.Ordinal)) return Int(A["c"]?[v.Substring(2)]);
            var flags = (A["flags"] as JObject)?.Properties().Select(p => p.Name).ToList() ?? new List<string>();
            switch (v)
            {
                case "flags": return flags.Count;
                case "fac": return flags.Where(g => D.T.GROUPS.ContainsKey(g)).Select(g => D.T.GROUPS[g].faction).Where(f => f != null).Distinct().Count();
                case "book": return BookPct;
                case "level": return Level;
                case "tier": return BestTier;
            }
            return 0;
        }
        public bool AchGot(string id) { var t = Ach["got"]?[id]; return t != null && t.Type != JTokenType.Null && !(t.Type == JTokenType.Boolean && !(bool)t) && !(t.Type == JTokenType.Integer && (long)t == 0); }   // js: 참이면 받음

        // ── 받을 것 ──
        public List<JObject> Daily { get { return (Q["daily"] as JArray ?? new JArray()).OfType<JObject>().ToList(); } }
        public List<JObject> Weekly { get { return (Q["weekly"] as JArray ?? new JArray()).OfType<JObject>().ToList(); } }
        public int Stars { get { return Int(Q["stars"]); } }
        public List<int> StarGot { get { return (Q["starGot"] as JArray ?? new JArray()).Select(x => Int(x)).ToList(); } }
        public static List<JObject> StarBoxes { get { return (J["quest"]["stars"] as JArray).OfType<JObject>().ToList(); } }
        public static List<JObject> BookMs { get { return (J["quest"]["book"] as JArray).OfType<JObject>().ToList(); } }
        static bool Done(JObject q) { return q.Value<bool?>("done") == true; }
        static bool Got(JObject q) { return q.Value<bool?>("got") == true; }
        public bool RankPrevReady { get { var P = Rank["prev"] as JObject; return P != null && P.Value<bool?>("got") != true && Int(Tiers[Math.Min(Tiers.Count - 1, Int(P["best"]))]["gold"]) > 0; } }

        // jrTabDot: 탭마다 받을 것의 수
        public int Dot(string k)
        {
            if (!Ok) return 0;
            int n = 0;
            if (k == "quest") { n = Daily.Concat(Weekly).Count(q => Done(q) && !Got(q)); var sg = StarGot; var bs = StarBoxes; for (int i = 0; i < bs.Count; i++) if (Stars >= (int)bs[i]["n"] && !sg.Contains(i)) n++; }
            if (k == "ach") n = AchList.Count(a => !AchGot((string)a["id"]) && AchValue(a) >= (int)a["goal"]);
            if (k == "book") { var bg = BookGot; foreach (var g in D.Manifest.groups) { var b = BookOf(g); n += BookMs.Count(m => b.pct >= (int)m["p"] && !bg.Contains(g + ":" + (int)m["p"])); } }
            if (k == "rank") n = RankPrevReady ? 1 : 0;
            return n;
        }
        // questReady: 위 띠 퀘스트 단추의 수
        public int Ready { get { if (!Ok || Me?["quests"] == null) return 0; return Dot("quest") + Dot("ach") + Dot("book") + Dot("rank"); } }

        // ── 남은 시간(기기 시계, pilDayKey · pilWeekKey와 같은 지역 시간) ──
        public static TimeSpan ToNextDay(DateTime now) { return now.Date.AddDays(1) - now; }
        public static TimeSpan ToNextWeek(DateTime now)
        {
            int dow = (int)J["resetDow"]; var start = now.Date.AddDays(-(((int)now.DayOfWeek - dow + 7) % 7));
            return start.AddDays(7) - now;
        }
        public static string Left(TimeSpan t) { int h = (int)Math.Floor(t.TotalHours), m = t.Minutes; return h >= 24 ? h / 24 + "일 " + h % 24 + "시간" : h + "시간 " + m + "분"; }
    }
}
