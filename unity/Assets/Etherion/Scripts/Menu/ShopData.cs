using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 5: 상점이 그리는 값(js/economy.js shopPrice · shopSellPrice · stockMax · Store.stockLeft · shopMax · shopState · shopOwned · sellable · shop.js shopBuyState · shopCards).
    //   값 · 재고 표는 tools/unity/export_meta.js가 게임 상수에서 뽑은 Resources/shopmeta.json, 관리자가 정한 값 · 최대 · 판매 상태는 서버 스냅샷(shop.c · known), 재고는 스냅샷 stock.
    //   사고파는 일은 서버(buyCard · sellCard)가 하고 기기는 결과를 그린다.
    public sealed class ShopMeta
    {
        public double sellRate;
        public Dictionary<string, int> gradePrice = new Dictionary<string, int>(), gradeStock = new Dictionary<string, int>();
        public Dictionary<string, (int price, int max, bool tradable)> cards = new Dictionary<string, (int, int, bool)>();
        public HashSet<string> known = new HashSet<string>();
        public string lead;
        // 합성소(js/fusion.js RARE_FUSE · ORB, economy.js UPGRADE_COST · UPGRADE_SEALS, upgrades.js UPGRADE_OF)
        public sealed class Fuse { public int cost = 3, seals = 3; public string from = "uncommon", to = "rare"; public double @base = 14, power = 2, orbUnique = .08; public string orbName = "운명의 구슬"; public int orbDaily = 1; public Dictionary<string, double> adj = new Dictionary<string, double>(); public Dictionary<string, string> up = new Dictionary<string, string>(); }
        public Fuse fuse = new Fuse();
        // 교역소(js/trade.js TRADE)
        public sealed class Trade { public int maxCards = 6, maxShards = 1000000, maxOpen = 5, minStart = 10, stepMin = 10, noteMax = 60, defDur = 1440, newHours = 24, newMatches = 3, livePendMs = 120000; public double stepRate = .05; public List<(int min, string name)> durations = new List<(int, string)>(); }
        public Trade trade = new Trade();
        public JObject journal;   // 수첩(js/quests.js · level.js) — JournalData가 읽음
        public JObject rules, emote;
        public int trialDays = 7;     // 친구 초대 체험 덱 기간(js/quests.js TRIAL.days)  // 6단계 Task 13: 판 도구 칸 — 전투 규칙 요약(game.js showRules) · 이모티콘(emote.js)
        public JObject exp, arcade;   // 6단계 Task 12: 원정(js/expedition.js — ExpData) · 전장의 작은 게임(REWARD — ArcadeBox)
        public sealed class Block { public string h, p; public bool muted; public List<string> cols; public List<List<string>> rows; }
        public sealed class Section { public string key, title; public bool open; public List<Block> blocks = new List<Block>(); }
        public List<Section> odds = new List<Section>();

        static ShopMeta shared;
        public static ShopMeta Shared { get { if (shared == null) { var t = Resources.Load<TextAsset>("shopmeta"); if (t == null) throw new Exception("Resources/shopmeta.json 없음 — node tools/unity/export_meta.js"); shared = Parse(t.text); } return shared; } }

        public static ShopMeta Parse(string json)
        {
            var o = JObject.Parse(json); var m = new ShopMeta();
            m.sellRate = (double)o["sellRate"];
            foreach (var p in ((JObject)o["grades"]["price"]).Properties()) m.gradePrice[p.Name] = (int)p.Value;
            foreach (var p in ((JObject)o["grades"]["stock"]).Properties()) m.gradeStock[p.Name] = (int)p.Value;
            foreach (var p in ((JObject)o["cards"]).Properties()) { var a = (JArray)p.Value; m.cards[p.Name] = ((int)a[0], (int)a[1], (int)a[2] == 1); }
            foreach (var x in (JArray)o["known"]) m.known.Add((string)x);
            m.lead = (string)o["lead"];
            m.journal = o["journal"] as JObject;
            m.exp = o["exp"] as JObject; m.arcade = o["arcade"] as JObject;
            m.rules = o["rules"] as JObject; m.emote = o["emote"] as JObject;
            if (o["trial"] is JObject tri && tri["days"] != null) m.trialDays = (int)tri["days"];
            if (o["trade"] is JObject tr)
            {
                var T = m.trade;
                T.maxCards = (int)tr["maxCards"]; T.maxShards = (int)tr["maxShards"]; T.maxOpen = (int)tr["maxOpen"]; T.minStart = (int)tr["minStart"]; T.stepRate = (double)tr["stepRate"]; T.stepMin = (int)tr["stepMin"];
                T.noteMax = (int)tr["noteMax"]; T.defDur = (int)tr["defDur"]; T.newHours = (int)tr["newHours"]; T.newMatches = (int)tr["newMatches"]; T.livePendMs = (int)tr["livePendMs"];
                foreach (JArray d in (JArray)tr["durations"]) T.durations.Add(((int)d[0], (string)d[1]));
            }
            if (o["fuse"] is JObject fu)
            {
                var F = m.fuse;
                F.cost = (int)fu["cost"]; F.seals = (int)fu["seals"]; F.from = (string)fu["from"]; F.to = (string)fu["to"]; F.@base = (double)fu["base"]; F.power = (double)fu["power"];
                F.orbName = (string)fu["orb"]["name"]; F.orbUnique = (double)fu["orb"]["unique"]; F.orbDaily = (int)fu["orb"]["daily"];
                foreach (var p in ((JObject)fu["adj"]).Properties()) F.adj[p.Name] = (double)p.Value;
                foreach (var p in ((JObject)fu["up"]).Properties()) F.up[p.Name] = (string)p.Value;
            }
            foreach (JObject s in (JArray)o["odds"])
            {
                var sec = new Section { key = (string)s["key"], title = (string)s["title"], open = (bool)s["open"] };
                foreach (JObject b in (JArray)s["blocks"])
                {
                    var bl = new Block { h = (string)b["h"], p = (string)b["p"], muted = b.Value<bool?>("muted") == true };
                    if (b["cols"] != null) { bl.cols = b["cols"].Select(x => (string)x).ToList(); bl.rows = b["rows"].Select(r => r.Select(x => (string)x).ToList()).ToList(); }
                    sec.blocks.Add(bl);
                }
                m.odds.Add(sec);
            }
            return m;
        }
    }

    public sealed class ShopData
    {
        public readonly GameData D; public readonly ShopMeta M;
        public JObject Me, Stock, Cfg;   // 서버 스냅샷: me · stock · shop
        public ShopData(GameData d, ShopMeta m) { D = d; M = m; }

        public bool Admin { get { return Me != null && Me.Value<bool?>("admin") == true; } }
        public bool Guest { get { return Me != null && Me.Value<bool?>("guest") == true; } }
        public bool All { get { return LobbyData.AllCards(Me); } }
        public int Gold { get { return Me != null && Me["gold"] != null && Me["gold"].Type == JTokenType.Integer ? (int)Me["gold"] : 0; } }
        int Col(string id) { var c = Me == null ? null : Me["collection"] as JObject; return c != null && c[id] != null && c[id].Type == JTokenType.Integer ? (int)c[id] : 0; }
        public int Max(string id) { return CardFns.MaxCopiesOf(D, D.CARDS[id]); }
        JObject C(string id) { var c = Cfg == null ? null : Cfg["c"] as JObject; return c == null ? null : c[id] as JObject; }

        // shopPrice: 관리자가 정한 값(1 이상) → 기본 값
        public int Price(string id)
        {
            var o = C(id); double v;
            if (o != null && o["price"] != null && double.TryParse(o["price"].ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 1 && !double.IsInfinity(v)) return (int)Math.Round(v, MidpointRounding.AwayFromZero);
            return M.cards.ContainsKey(id) ? M.cards[id].price : 0;
        }
        public int SellPrice(string id) { return (int)Math.Floor(Price(id) * M.sellRate); }
        public bool Tradable(string id) { return M.cards.ContainsKey(id) && M.cards[id].tradable; }
        public int StockMax(string id) { var o = C(id); return o != null && o["max"] != null && o["max"].Type != JTokenType.Null ? (int)o["max"] : M.cards.ContainsKey(id) ? M.cards[id].max : 0; }
        public int StockLeft(string id)
        {
            var s = Stock == null ? null : Stock[id];
            if (s == null || s.Type == JTokenType.Null) return StockMax(id);
            double v; return double.TryParse(s.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? (int)Math.Max(0, v) : 0;
        }
        // shopState: off 내림 · new 새 카드(공개 전) · soon 기간 전 · ended 기간 끝 · on 판매 중
        public string State(string id, long now)
        {
            var o = C(id);
            if (o != null && Truthy(o["off"])) return "off";
            bool known = Cfg != null && Cfg["known"] is JArray ka ? ka.Any(x => (string)x == id) : M.known.Contains(id);
            if (!(o != null && Truthy(o["pub"])) && !known) return "new";
            long from = o != null && o["from"] != null && o["from"].Type == JTokenType.Integer ? (long)o["from"] : 0, until = o != null && o["until"] != null && o["until"].Type == JTokenType.Integer ? (long)o["until"] : 0;
            if (from != 0 && now < from) return "soon";
            if (until != 0 && now > until) return "ended";
            return "on";
        }
        public long From(string id) { var o = C(id); return o != null && o["from"] != null && o["from"].Type == JTokenType.Integer ? (long)o["from"] : 0; }
        public long Until(string id) { var o = C(id); return o != null && o["until"] != null && o["until"].Type == JTokenType.Integer ? (long)o["until"] : 0; }
        static bool Truthy(JToken t) { if (t == null) return false; switch (t.Type) { case JTokenType.Null: return false; case JTokenType.Boolean: return (bool)t; case JTokenType.Integer: case JTokenType.Float: return (double)t != 0; case JTokenType.String: return ((string)t).Length > 0; default: return true; } }
        public bool Open(string id, long now) { return State(id, now) == "on"; }

        // shopOwned: 관리자 · 손님은 산 장수, 아니면 보유(최대까지)
        public int Owned(string id) { return All ? Col(id) : Math.Min(Max(id), Col(id)); }
        public int Bought(string id) { return Col(id); }
        public int DeckUse(string id)
        {
            var c = D.CARDS[id]; var d = Me == null ? null : Me["decks"] is JObject ds ? ds[c.group] as JObject : null;
            var cards = d == null ? null : d["cards"] as JObject;
            return cards != null && cards[id] != null && cards[id].Type == JTokenType.Integer ? (int)cards[id] : 0;
        }
        public int Sellable(string id)
        {
            var c = D.CARDS[id];
            if (!string.IsNullOrEmpty(c.@base) || (!Tradable(id) && !Admin)) return 0;
            return Math.Max(0, Col(id) - (All ? 0 : DeckUse(id)));
        }
        public bool Fresh(string id)
        {
            var fr = Me == null ? null : Me["fresh"] as JObject; return fr != null && Truthy(fr[id]);
        }

        public sealed class Buy { public bool off, full, poor, noSale; public int own, mx, price, left; public string why, label; }
        // shopBuyState
        public Buy BuyState(string id, bool toDeck)
        {
            var c = D.CARDS[id];
            var b = new Buy { own = Owned(id), mx = Max(id), price = Price(id), left = StockLeft(id) };
            b.full = !Admin && b.own >= b.mx; b.poor = !Admin && Gold < b.price;
            b.why = b.left == 0 ? "재고가 없습니다" : b.full ? "최대 장수를 모두 가지고 있습니다" : b.poor ? "환석 조각이 부족합니다" : Fmt(b.price) + "에 1장 구매" + (toDeck ? " · 덱 초안에 바로 넣음" : "");
            if (!Admin && !Tradable(id)) { b.why = GradeName(c) + " 카드는 상점에서 살 수 없습니다 — 보상으로만 얻습니다"; b.off = true; b.label = "구매 불가"; b.noSale = true; return b; }
            if (Guest) { b.why = "필멸자는 둘러보기만 할 수 있습니다 — '새 모험가'로 등록하면 살 수 있습니다"; b.off = true; b.label = "둘러보기"; return b; }
            b.off = b.left == 0 || b.full || b.poor; b.label = b.left == 0 ? "품절" : b.full ? "모두 보유" : "구매";
            return b;
        }
        // 카드 창의 구매 장수 단추: 1 · 4 · 10 중 살 수 있는 것
        public List<int> Qty(string id)
        {
            if (Guest) return new List<int>();
            int left = StockLeft(id), price = Math.Max(1, Price(id));
            // 구매 단추는 둘까지: 1장 · (2장 이상 살 수 있으면) 살 수 있는 만큼 — 최대 보유 · 재고 · 지갑 안에서(관리자는 최대 보유 · 재고 안)
            int room = Admin ? Math.Max(0, Math.Min(left, Max(id) - Owned(id))) : Math.Max(0, Math.Min(left, Math.Min(Max(id) - Owned(id), Gold / price)));
            var q = new List<int>();
            if (room >= 1) q.Add(1);
            if (room >= 2) q.Add(room);
            return q;
        }
        public int Room(string id) { int left = StockLeft(id), price = Math.Max(1, Price(id)); return Admin ? left : Math.Max(0, Math.Min(left, Math.Min(Max(id) - Owned(id), Gold / price))); }

        public string GradeName(CardDef c) { var g = Grades.GradeOf(D, c); return D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g].name : g; }
        public static string Fmt(int n) { return n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " 조각"; }

        // ── 상점 목록(shopCards) ── node = "root" · 진영 id · 깃발 id
        static readonly Dictionary<string, double> TypeOrder = new Dictionary<string, double> { { "unit", 0 }, { "atk", 1 }, { "def", 2 }, { "any", 3 }, { "hand", 3.5 }, { "item", 4 } };   // 웹 표에는 hand가 빠져 있다(그 자리는 뒤섞임) — 공용 뒤 · 아이템 앞에
        public List<CardDef> Cards(string node, string type, int lv, string grade, long now, bool noGrade = false)
        {
            IEnumerable<CardDef> list = D.CARD_LIST.Where(c => !c.retired);
            if (node != "root") list = D.T.FACTIONS.ContainsKey(node) ? list.Where(c => c.faction == node) : list.Where(c => c.group == node);
            if (type == "unit") list = list.Where(c => c.type == "unit");
            if (type == "spell") list = list.Where(c => c.type != "unit" && c.type != "item");
            if (type == "item") list = list.Where(c => c.type == "item");
            if (type == "upgrade") list = list.Where(c => !string.IsNullOrEmpty(c.@base));
            if (lv != 0) list = list.Where(c => c.lv == lv);
            if (!string.IsNullOrEmpty(grade) && !noGrade) list = list.Where(c => Grades.GradeOf(D, c) == grade);
            if (!Admin) list = list.Where(c => Open(string.IsNullOrEmpty(c.@base) ? c.id : c.@base, now));
            var gi = D.Manifest.groups;
            return list.OrderBy(c => gi.IndexOf(c.group)).ThenBy(c => TypeOrder.ContainsKey(c.type) ? TypeOrder[c.type] : 9).ThenBy(c => c.lv).ThenBy(c => c.id, StringComparer.Ordinal).ToList();
        }
        public Dictionary<string, int> GradeN(string node, string type, int lv, long now)
        {
            var n = new Dictionary<string, int>();
            foreach (var c in Cards(node, type, lv, null, now, true)) { var g = Grades.GradeOf(D, c); n[g] = (n.ContainsKey(g) ? n[g] : 0) + 1; }
            return n;
        }

        public (string t, string s) Title(string node)
        {
            if (node == "root") return ("모든 카드", "린데어 자유시 상점 · 세 진영 아홉 단체의 카드가 모두 모인다");
            if (D.T.FACTIONS.ContainsKey(node)) { var F = D.T.FACTIONS[node]; return (F.name, F.en + " · " + F.motto); }
            var G = D.T.GROUPS[node]; return (G.name, G.en + " · " + D.T.FACTIONS[G.faction].name + " · " + G.role + " · " + G.motto);
        }

        public static long NowMs { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); } }

        // 구매 결과 글(shopBuy의 toast)
        public string BuyMsg(string id, JObject r)
        {
            var c = D.CARDS[id]; int n = r.Value<int?>("n") ?? 1, price = r.Value<int?>("price") ?? 0;
            string deckMsg = "";
            if (r["put"] is JObject put)
            {
                var g = put.Value<string>("g"); int added = put.Value<int?>("added") ?? 0; var why = put.Value<string>("why");
                var de = g != null && D.T.GROUPS.ContainsKey(g) && LobbyData.Owns(Me, g) ? new DeckEdit(D, Me, g) : null;
                if (added > 0) deckMsg = " → 덱 초안에 " + added + "장 (" + (de != null ? de.Count : 0) + "/" + D.RULES.deckSize + ")";
                else if (why == "full") deckMsg = " → 덱이 " + D.RULES.deckSize + "장이라 보관함에만 넣었습니다";
                else if (why == "copies") deckMsg = " → 덱에 이미 " + Max(id) + "장이라 보관함에만 넣었습니다";
                else if (why == "unique") deckMsg = " → 유니크는 덱에 " + D.T.UNIQUE_DECK_MAX + "종까지라 보관함에만 넣었습니다";
            }
            return "“" + c.name + "” " + n + "장 구매" + (Admin ? " (관리자 · 무료)" : " · −" + Fmt(price)) + deckMsg;
        }
        public string SellMsg(string id, JObject r)
        {
            var c = D.CARDS[id]; int price = r.Value<int?>("price") ?? 0, have = r.Value<int?>("have") ?? 0;
            return "“" + c.name + "” 판매" + (price > 0 ? " · +" + Fmt(price) : "") + " (보유 " + have + ") · 재고로 돌아갔습니다";
        }
    }
}
