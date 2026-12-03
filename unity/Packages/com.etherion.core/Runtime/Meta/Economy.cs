using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/economy.js (기준 커밋 b7deed93) — 지갑 · 상점(사고팔기 · 재고 · 관리자 상점) · 강화 · 레거시 정리, 가격 함수.
    //   addGold는 level.js가 감싼 뒤의 뜻(경험치 + 지갑)이 정답이다(Level.cs AddGold).
    //   옮기지 않은 것: fmtGold의 화면 쓰임 · newEcon · econRate · econBreak · econSettle(대전 화면 — 서버는 rewards.js가 정산) · pachinkoRoll(화면).
    //   econGain · econLucky는 rewards.js가 부르므로 Task 10에서(Rewards.cs).
    public static partial class Store
    {
        // ---------- 가격 ----------

        // shopPriceAdmin(id): db.shop.c[id].price (1 이상 유한이면 반올림, 아니면 null)
        public static double? ShopPriceAdmin(MetaCtx x, string id)
        {
            var S = Js.Get(x.Db, "shop");
            if (!Js.Truthy(S)) return null;
            var c = Js.Get(S, "c");
            if (!Js.Truthy(c)) return null;
            var o = Js.Get(c, id);
            if (!Js.Truthy(o)) return null;
            var v = Js.Num(Js.Get(o, "price"));
            return v >= 1 && !double.IsInfinity(v) ? JsMath.Round(v) : (double?)null;
        }

        // shopPrice(c) — 없는 카드 0
        public static double ShopPrice(MetaCtx x, string id)
        {
            var mc = x.MD.MC(id);
            if (mc == null) return 0;
            var adm = ShopPriceAdmin(x, id);
            return adm ?? mc.shopPriceBase;
        }

        public static double ShopSellPrice(MetaCtx x, string id) { return Math.Floor(ShopPrice(x, id) * Js.Num(x.MD.T("SHOP_SELL_RATE"))); }
        public static double StockMax(MetaCtx x, string id) { var mc = x.MD.MC(id); return mc == null ? 0 : mc.stockMax; }
        public static double CardPrice(MetaCtx x, string id) { var mc = x.MD.MC(id); return mc == null ? 0 : mc.cardPrice; }
        public static bool ShopTradable(MetaCtx x, string id) { var mc = x.MD.MC(id); return mc != null && mc.tradable; }

        // fmtGold(n): Math.round(n).toLocaleString("ko-KR") + " 조각"
        public static string FmtGold(double n) { return Js.KoNum(JsMath.Round(n)) + " 조각"; }

        static string GradeName(MetaCtx x, CardDef c)
        {
            GradeDef g;
            return x.D.T.GRADES.TryGetValue(Etherion.Core.Ai.Grades.GradeOf(x.D, c), out g) ? g.name : "undefined";
        }

        // ---------- 지갑 ----------

        // gold(u): 없으면 처음 지갑을 채워 넣는다
        public static JToken Gold(MetaCtx x, JObject u)
        {
            u = U(x, u);
            if (u == null) return 0;
            if (Js.IsNullish(Js.Get(u, "gold"))) u["gold"] = x.MD.T("ECON")["startGold"].DeepClone();
            return u["gold"];
        }

        static double GoldNum(MetaCtx x, JObject u) { return Js.Num(Gold(x, u)); }

        // economy.js의 addGold(감싸기 전) — 지갑 · 장부
        static JToken AddGold0(MetaCtx x, JObject u, JToken nArg, JToken why)
        {
            u = U(x, u);
            if (u == null) return 0;
            var n = JsMath.Round(Js.Num(nArg));
            if (n == 0 || double.IsNaN(n)) return Gold(x, u);
            u["gold"] = Js.N(Math.Max(0, GoldNum(x, u) + n));
            var ledger = LedgerOf(u);
            ledger.Add(new JObject { ["at"] = Js.N(x.Now()), ["n"] = Js.N(n), ["why"] = Js.Truthy(why) ? why.DeepClone() : "" });
            if (ledger.Count > 100) { while (ledger.Count > 100) ledger.RemoveAt(0); }
            return u["gold"];
        }

        // u.ledger = u.ledger || []
        internal static JArray LedgerOf(JObject u)
        {
            if (!Js.Truthy(Js.Get(u, "ledger"))) u["ledger"] = new JArray();
            return (JArray)u["ledger"];
        }

        // ---------- 상점 ----------

        public static JObject BuyCard(MetaCtx x, JObject u, JToken idArg, JToken nArg, JToken optsArg)
        {
            u = U(x, u);
            bool isId = IsCardId(x, idArg);
            var n = CleanCount(nArg);
            if (n == 0) n = 1;
            var opts = Js.IsObjectLike(optsArg) ? optsArg : new JObject();
            if (u == null || !isId) return Fail("없는 카드입니다.");
            var id = (string)idArg;
            var c = x.MD.Card(id);
            if (c.@base != null) return Fail("「" + c.name + "」은 강화 카드라 살 수 없습니다. 「" + x.MD.Card(c.@base).name + "」 3장을 업그레이드하세요.");
            if (!ShopTradable(x, id) && !IsAdmin(x, u)) return Fail("「" + c.name + "」은 " + GradeName(x, c) + " 카드라 상점에서 살 수 없습니다.");
            var price = ShopPrice(x, id);
            bool admin = IsAdmin(x, u);
            var stock = StockLeft(x, id);
            if (!admin && !ShopOpen(x, id, null)) return Fail("「" + c.name + "」은 지금 상점에서 팔지 않습니다.");
            if (stock <= 0) return Fail("「" + c.name + "」 재고가 없습니다." + (admin ? " 재고 채우기를 누르세요." : ""));
            if (n > stock) n = stock;
            var have = ColNum(u, id);
            if (!admin)
            {
                var room = CardFns.MaxCopiesOf(x.D, c) - ShopOwned(x, u, id);
                if (room <= 0) return Fail("이미 " + CardFns.MaxCopiesOf(x.D, c) + "장을 가지고 있습니다.");
                if (n > room) n = room;
                if (GoldNum(x, u) < price * n)
                {
                    n = Math.Floor(GoldNum(x, u) / price);
                    if (n < 1) return Fail("환석 조각이 부족합니다. (" + FmtGold(price) + " 필요, 지갑 " + FmtGold(GoldNum(x, u)) + ")");
                }
            }
            ((JObject)u["collection"])[id] = Js.N(have + n);
            if (!Js.Truthy(Js.Get(x.Db, "stock"))) x.Db["stock"] = new JObject();
            ((JObject)x.Db["stock"])[id] = Js.N(stock - n);
            if (!Js.Truthy(Js.Get(u, "fresh"))) u["fresh"] = new JObject();
            ((JObject)u["fresh"])[id] = Js.N(x.Now());
            if (admin) LedgerOf(u).Add(new JObject { ["at"] = Js.N(x.Now()), ["n"] = 0, ["why"] = "관리자 구매 " + c.name + " ×" + JsMath.NumberToString(n) });
            else AddGold(x, u, Js.N(-price * n), "구매 " + c.name + " ×" + JsMath.NumberToString(n));
            JToken put = Js.Truthy(Js.Get(opts, "toDeck")) ? (JToken)DraftAdd(x, u, id, Js.N(n)) : JValue.CreateNull();
            return new JObject { ["ok"] = true, ["n"] = Js.N(n), ["price"] = Js.N(price * n), ["have"] = u["collection"][id].DeepClone(), ["stock"] = Js.N(stock - n), ["put"] = put };
        }

        // deckUse(u, id): 저장한 덱에 든 장수
        public static double DeckUse(MetaCtx x, JObject u, string id)
        {
            var c = x.MD.Card(id);
            if (c == null) return 0;
            var decks = Js.Get(u, "decks");
            if (!Js.Truthy(decks)) return 0;
            var d = Js.Get(decks, c.group);
            if (!Js.Truthy(d) || !Js.Truthy(Js.Get(d, "cards"))) return 0;
            return Js.Num0(Js.Get(d, "cards"), id);
        }

        public static double Sellable(MetaCtx x, JObject u, string id)
        {
            var c = x.MD.Card(id);
            if (c != null && (c.@base != null || (!ShopTradable(x, id) && !IsAdmin(x, u)))) return 0;
            var have = ColNum(u, id);
            return Math.Max(0, have - (AllCards(x, u) ? 0 : DeckUse(x, u, id)));
        }

        public static JObject SellCard(MetaCtx x, JObject u, JToken idArg)
        {
            u = U(x, u);
            if (u == null || !IsCardId(x, idArg)) return Fail("없는 카드입니다.");
            var id = (string)idArg;
            var c = x.MD.Card(id);
            if (c.@base != null) return Fail("강화 카드는 팔 수 없습니다.");
            if (!ShopTradable(x, id) && !IsAdmin(x, u)) return Fail(GradeName(x, c) + " 카드는 상점에서 팔 수 없습니다.");
            var have = ColNum(u, id);
            if (have == 0) return Fail("가지고 있지 않은 카드입니다.");
            if (Sellable(x, u, id) == 0) return Fail("덱에 " + JsMath.NumberToString(DeckUse(x, u, id)) + "장이 들어 있어 팔 수 없습니다. 덱 조정실에서 빼고 파세요.");
            var price = ShopSellPrice(x, id);
            var col = (JObject)u["collection"];
            col[id] = Js.N(have - 1);
            if (!Js.Truthy(col[id]))
            {
                col.Remove(id);
                var fresh = Js.AsObj(Js.Get(u, "fresh"));
                if (Js.Truthy(Js.Get(u, "fresh")) && fresh != null) fresh.Remove(id);
            }
            if (!Js.Truthy(Js.Get(x.Db, "stock"))) x.Db["stock"] = new JObject();
            var max = ShopMax(x, id);
            var left = StockLeft(x, id);
            ((JObject)x.Db["stock"])[id] = Js.N(Math.Min(Js.Num(max), left + 1));
            if (!IsAdmin(x, u)) AddGold(x, u, Js.N(price), "판매 " + c.name);
            return new JObject { ["ok"] = true, ["price"] = Js.N(IsAdmin(x, u) ? 0 : price), ["have"] = Js.N(ColNum(u, id)) };
        }

        // 보유 장수(상점에서 산 장수)
        public static double ShopOwned(MetaCtx x, JObject u, string id) { return AllCards(x, u) ? ColNum(u, id) : OwnedCount(x, u, id); }

        // 상점 재고: 없으면 최대 장수(shopMax), 수가 아니면 0
        public static double StockLeft(MetaCtx x, string id)
        {
            var st = Js.Get(x.Db, "stock");
            JToken s = Js.Truthy(st) ? Js.Get(st, id) : st;
            if (Js.IsNullish(s)) return Js.Num(ShopMax(x, id));
            var v = Js.Num(s);
            return !double.IsNaN(v) && !double.IsInfinity(v) ? Math.Max(0, v) : 0;
        }

        // restock(ids): ids의 재고를 지움(최대로 돌아감), ids가 없으면 모두
        public static void Restock(MetaCtx x, JToken ids)
        {
            if (!Js.Truthy(Js.Get(x.Db, "stock"))) return;
            if (Js.Truthy(ids))
            {
                var st = (JObject)x.Db["stock"];
                foreach (var id in Iter(ids)) st.Remove(Js.Str(id));
            }
            else x.Db["stock"] = new JObject();
        }

        // for (const v of x) — 배열 · 글(글자마다). 그 밖은 TypeError
        static IEnumerable<JToken> Iter(JToken t)
        {
            var a = t as JArray;
            if (a != null) { foreach (var v in a) yield return v; yield break; }
            if (Js.IsString(t)) { foreach (var ch in (string)t) yield return ch.ToString(); yield break; }
            throw new JsError("TypeError: object is not iterable");
        }

        // shopCfg(): db.shop을 만들고(없으면) 돌려준다 — known = 처음 생길 때 있던 카드(강화 빼고, CARD_LIST 차례)
        public static JObject ShopCfg(MetaCtx x)
        {
            if (!Js.Truthy(Js.Get(x.Db, "shop"))) x.Db["shop"] = new JObject();
            var s = (JObject)x.Db["shop"];
            if (!Js.Truthy(Js.Get(s, "c"))) s["c"] = new JObject();
            if (!Js.Truthy(Js.Get(s, "known")))
            {
                var k = new JArray();
                foreach (var c in x.MD.CardListJs) if (c.@base == null) k.Add(c.id);
                s["known"] = k;
            }
            return s;
        }

        // "on" · "off" · "new" · "soon" · "ended"
        public static string ShopState(MetaCtx x, string id, double? nowArg)
        {
            var s = ShopCfg(x);
            var o = Js.Get(s["c"], id);
            if (!Js.Truthy(o)) o = new JObject();
            double now = nowArg.HasValue && nowArg.Value != 0 && !double.IsNaN(nowArg.Value) ? nowArg.Value : x.Now();
            if (Js.Truthy(Js.Get(o, "off"))) return "off";
            if (!Js.Truthy(Js.Get(o, "pub")) && IndexOf(s["known"], id) < 0) return "new";
            var from = Js.Get(o, "from");
            if (Js.Truthy(from) && now < Js.Num(from)) return "soon";
            var until = Js.Get(o, "until");
            if (Js.Truthy(until) && now > Js.Num(until)) return "ended";
            return "on";
        }

        // arr.indexOf(글) (배열이 아니면 글의 indexOf — known은 늘 배열)
        static int IndexOf(JToken arr, string v)
        {
            var a = arr as JArray;
            if (a != null) { for (int i = 0; i < a.Count; i++) if (Js.IsString(a[i]) && (string)a[i] == v) return i; return -1; }
            if (Js.IsString(arr)) return ((string)arr).IndexOf(v, StringComparison.Ordinal);
            throw new JsError("TypeError: s.known.indexOf is not a function");
        }

        public static bool ShopOpen(MetaCtx x, string id, double? now) { return ShopState(x, id, now) == "on"; }

        // shopMax(id): 관리자가 정한 max(그 값 그대로) 또는 stockMax
        public static JToken ShopMax(MetaCtx x, string id)
        {
            var o = Js.Get(ShopCfg(x)["c"], id);
            if (Js.Truthy(o) && !Js.IsNullish(Js.Get(o, "max"))) return Js.Get(o, "max");
            return Js.N(StockMax(x, id));
        }

        // [].concat(ids || [])
        static List<JToken> ConcatIds(JToken ids)
        {
            var r = new List<JToken>();
            if (!Js.Truthy(ids)) return r;
            var a = ids as JArray;
            if (a != null) foreach (var v in a) r.Add(v);
            else r.Add(ids);
            return r;
        }

        // CARDS[id] (id를 글로 바꿔 찾음)
        static CardDef CardOfKey(MetaCtx x, JToken id) { return Js.IsNullish(id) && id != null && id.Type == JTokenType.Null ? x.MD.Card("null") : x.MD.Card(Js.Str(id)); }

        static readonly string[] ShopKeys = { "off", "pub", "from", "until", "max", "price" };

        // 관리자: ids 카드에 설정을 덮어쓴다. patch 값이 null · false면 그 칸을 지운다
        public static JObject ShopSet(MetaCtx x, JToken idsArg, JToken patch)
        {
            var s = ShopCfg(x);
            var ids = new List<string>();
            foreach (var v in ConcatIds(idsArg)) { var c = CardOfKey(x, v); if (c != null && c.@base == null) ids.Add(Js.Str(v)); }
            var po = patch as JObject;
            if (Js.Truthy(patch) && po == null && !(patch is JArray)) throw new JsError("TypeError: Cannot use 'in' operator");
            var sc = (JObject)s["c"];
            foreach (var id in ids)
            {
                var o = new JObject();
                var prev = Js.AsObj(Js.Get(sc, id));
                if (prev != null) foreach (var p in prev.Properties()) o[p.Name] = p.Value.DeepClone();
                if (po != null) foreach (var k in ShopKeys)
                {
                    if (!po.ContainsKey(k)) continue;
                    var v = po[k];
                    if (Js.IsNullish(v) || (Js.IsBool(v) && !(bool)v) || (k == "price" && !(Js.Num(v) >= 1))) o.Remove(k);
                    else if (k == "off" || k == "pub") o[k] = 1;
                    else
                    {
                        var r = JsMath.Round(Js.Num(v));
                        if (double.IsNaN(r) || r == 0) r = 0;
                        o[k] = Js.N(Math.Max(0, Math.Min(k == "price" ? 1e7 : double.PositiveInfinity, r)));
                    }
                }
                if (o.Count > 0) sc[id] = o; else sc.Remove(id);
            }
            return new JObject { ["ok"] = true, ["n"] = ids.Count };
        }

        // 관리자: 재고를 n장으로(n이 없으면 최대 장수)
        public static JObject ShopStock(MetaCtx x, JToken idsArg, JToken n)
        {
            if (!Js.Truthy(Js.Get(x.Db, "stock"))) x.Db["stock"] = new JObject();
            var ids = new List<string>();
            foreach (var v in ConcatIds(idsArg)) if (CardOfKey(x, v) != null) ids.Add(Js.Str(v));
            var st = (JObject)x.Db["stock"];
            foreach (var id in ids)
            {
                JToken val;
                if (Js.IsNullish(n)) val = ShopMax(x, id).DeepClone();
                else
                {
                    var r = JsMath.Round(Js.Num(n));
                    val = Js.N(double.IsNaN(r) ? double.NaN : Math.Max(0, r));
                }
                st[id] = val;
            }
            return new JObject { ["ok"] = true, ["n"] = ids.Count };
        }

        // ---------- 강화 · 순례의 인장 ----------

        public static double Seals(MetaCtx x, JObject u)
        {
            u = U(x, u);
            var n = u == null ? double.NaN : Js.Num(Js.Get(u, "seals"));
            return !double.IsNaN(n) && !double.IsInfinity(n) && n > 0 ? Math.Floor(n) : 0;
        }

        public static double AddSeals(MetaCtx x, JObject u, double nArg, string why)
        {
            u = U(x, u);
            var n = Math.Truncate(double.IsNaN(nArg) ? 0 : nArg);
            if (u == null || n == 0) return Seals(x, u);
            u["seals"] = Js.N(Math.Max(0, Seals(x, u) + n));
            LedgerOf(u).Add(new JObject { ["at"] = Js.N(x.Now()), ["n"] = 0, ["seals"] = Js.N(n), ["why"] = string.IsNullOrEmpty(why) ? "순례의 인장" : why });
            return Js.NumOf(u["seals"]);
        }

        public static double UpgradeFree(MetaCtx x, JObject u, string baseId)
        {
            u = U(x, u);
            if (u == null) return 0;
            return Tradeable(x, u, baseId);   // trade.js가 읽혀 있어 늘 tradeable
        }

        public static JObject UpgradeCheck(MetaCtx x, JObject u, JToken upArg)
        {
            u = U(x, u);
            CardDef c = IsCardId(x, upArg) ? x.MD.Card((string)upArg) : null;
            if (u == null || c == null || c.@base == null || x.MD.Card(c.@base) == null) return Fail("업그레이드할 수 있는 카드가 아닙니다.");
            var b = x.MD.Card(c.@base);
            if (c.retired || b.retired) return Fail("「" + c.name + "」은 레거시 카드라 더는 만들 수 없습니다.");
            var free = UpgradeFree(x, u, b.id);
            var r = new JObject { ["base"] = b.id, ["up"] = c.id, ["free"] = Js.N(free) };
            Func<string, JObject> no = m => { r["ok"] = false; r["msg"] = m; return r; };
            if (AllCards(x, u)) return no("관리자 · 필멸자는 모든 카드를 이미 쓸 수 있습니다.");
            if (!OwnsGroup(x, u, c.group)) return no(x.MD.Group(c.group).name + " 깃발이 없습니다.");
            int max = CardFns.MaxCopiesOf(x.D, c);
            if (ColNum(u, c.id) >= max) return no("「" + c.name + "」은 이미 가지고 있습니다. (덱에 " + max + "장)");
            var cost = Js.Num(x.MD.T("UPGRADE_COST"));
            if (free < cost)
            {
                var have = ColNum(u, b.id);
                return no("「" + b.name + "」 " + JsMath.NumberToString(cost) + "장이 필요합니다. (가진 " + JsMath.NumberToString(have) + "장"
                    + (have > free ? " 가운데 덱 · 초안에 든 " + JsMath.NumberToString(have - free) + "장은 쓸 수 없음" : "") + ")");
            }
            var seals = Js.Num(x.MD.T("UPGRADE_SEALS"));
            if (Seals(x, u) < seals)
            {
                r["ok"] = false; r["seal"] = true;
                r["msg"] = "순례의 인장 " + JsMath.NumberToString(seals) + "개가 필요합니다. (가진 " + JsMath.NumberToString(Seals(x, u)) + "개 — 성로 순례의 관문을 이기면 얻습니다)";
                return r;
            }
            r["ok"] = true;
            return r;
        }

        // economy.js upgradeCard(감싸기 전) — quests.js가 감싼 것은 Quests.cs UpgradeCard
        internal static JObject UpgradeCard0(MetaCtx x, JObject u, JToken upArg)
        {
            u = U(x, u);
            var r = UpgradeCheck(x, u, upArg);
            if (!Js.Truthy(r["ok"])) return r;
            var cost = Js.Num(x.MD.T("UPGRADE_COST"));
            var bid = (string)r["base"];
            var uid = (string)r["up"];
            var col = (JObject)u["collection"];
            var left = ColNum(u, bid) - cost;
            if (left > 0) col[bid] = Js.N(left); else col.Remove(bid);
            col[uid] = Js.N(ColNum(u, uid) + 1);
            if (!Js.Truthy(Js.Get(u, "fresh"))) u["fresh"] = new JObject();
            ((JObject)u["fresh"])[uid] = Js.N(x.Now());
            var seals = Js.Num(x.MD.T("UPGRADE_SEALS"));
            AddSeals(x, u, -seals, "강화: " + x.MD.Card(uid).name);
            return new JObject { ["ok"] = true, ["base"] = bid, ["up"] = uid, ["used"] = Js.N(cost), ["seals"] = Js.N(seals) };
        }

        // ---------- 레거시 정리 ----------

        public static double RefundRetiredUpgrades(MetaCtx x, JObject u)
        {
            if (u == null) return 0;
            double n = 0;
            var col = Js.Truthy(Js.Get(u, "collection")) ? Js.AsObj(u["collection"]) : new JObject();
            var R = (JObject)x.MD.DataT("UPGRADE_RETIRED");
            foreach (var up in Js.Keys(R))
            {
                var bse = Js.Str(R[up]);
                Action<JToken> swap = cardsT =>
                {
                    var cards = Js.AsObj(cardsT);
                    if (!Js.Truthy(cardsT) || cards == null || !Js.Truthy(Js.Get(cards, up))) return;
                    var k = Js.Num(cards[up]);
                    cards.Remove(up);
                    if (x.MD.Card(bse) != null) cards[bse] = Js.N(Math.Min(MaxCopies(x, bse), Js.Num0(cards, bse) + k));
                };
                foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "decks")))) { var d = Js.Get(u["decks"], g); swap(Js.Truthy(d) ? Js.Get(d, "cards") : null); }
                foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "drafts")))) { var d = Js.Get(u["drafts"], g); swap(Js.Truthy(d) ? Js.Get(d, "cards") : null); }
                var fresh = Js.AsObj(Js.Get(u, "fresh"));
                if (Js.Truthy(Js.Get(u, "fresh")) && fresh != null) fresh.Remove(up);
                var kk = Js.Num0(col, up);
                if (kk == 0) { col.Remove(up); continue; }
                col.Remove(up);
                if (!Js.Truthy(Js.Get(u, "admin")) && !Js.Truthy(Js.Get(u, "guest"))) col[bse] = Js.N(Js.Num0(col, bse) + kk * Js.Num(x.MD.T("UPGRADE_COST")));
                n += kk;
            }
            return n;
        }

        // goneIds(): GONE_CARDS · RETIRED_CARDS 열쇠(그 차례)
        static List<string> GoneIds(MetaCtx x)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var r = new List<string>();
            foreach (var kv in x.D.T.GONE_CARDS) if (seen.Add(kv.Key)) r.Add(kv.Key);
            foreach (var kv in x.D.T.RETIRED_CARDS) if (seen.Add(kv.Key)) r.Add(kv.Key);
            return r;
        }

        static string KindOf(CardDef c) { return c.type == "unit" ? "unit" : c.type == "item" ? "item" : "spell"; }

        // 같은 깃발 · 같은 종류 · 가까운 레벨의 레거시 아닌 카드(스페셜 · 유니크 · 강화 빼고) 차례
        static List<string> NearSwap(MetaCtx x, string group, CardDef c)
        {
            var l = new List<CardDef>();
            foreach (var y in x.MD.CardListJs) if (y.group == group && KindOf(y) == KindOf(c) && !y.retired && y.@base == null && !y.special && !y.unique) l.Add(y);
            JsSort.Stable(l, (a, b) => { var d = Math.Abs(a.lv - c.lv) - Math.Abs(b.lv - c.lv); return d != 0 ? d : a.lv - b.lv; });
            var r = new List<string>();
            foreach (var y in l) r.Add(y.id);
            return r;
        }

        public static double RefundGoneCards(MetaCtx x, JObject u)
        {
            if (u == null) return 0;
            var GONE = GoneIds(x);
            double n = 0, gold = 0;
            var col = Js.Truthy(Js.Get(u, "collection")) ? Js.AsObj(u["collection"]) : new JObject();
            Func<CardDef, List<string>> swapOf = c =>
            {
                var gs = Js.Get(x.MD.DataT("GONE_SWAP"), c.group);
                if (c.lv >= 8 && Js.Truthy(gs))
                {
                    var r = new List<string>();
                    foreach (var v in (JArray)gs) r.Add(Js.Str(v));
                    return r;
                }
                return NearSwap(x, c.group, c);
            };
            Action<JToken> fill = cardsT =>
            {
                var cards = Js.AsObj(cardsT);
                if (!Js.Truthy(cardsT) || cards == null) return;
                foreach (var id in GONE)
                {
                    var k = Js.Num0(cards, id);
                    if (!cards.ContainsKey(id)) continue;
                    cards.Remove(id);
                    var c = x.MD.Card(id);
                    var swap = c != null ? swapOf(c) : new List<string>();
                    for (int i = 0; i < k; i++) foreach (var r in swap)
                    {
                        var rc = x.MD.Card(r);
                        if (rc == null || rc.retired) continue;
                        var now = Js.Num0(cards, r);
                        var have = AllCards(x, u) ? MaxCopies(x, r) : Math.Min(MaxCopies(x, r), Js.Num0(col, r));
                        if (now < have) { cards[r] = Js.N(now + 1); break; }
                    }
                }
            };
            foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "decks")))) { var d = Js.Get(u["decks"], g); fill(Js.Truthy(d) ? Js.Get(d, "cards") : null); }
            foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "drafts")))) { var d = Js.Get(u["drafts"], g); fill(Js.Truthy(d) ? Js.Get(d, "cards") : null); }
            foreach (var id in GONE)
            {
                var fresh = Js.AsObj(Js.Get(u, "fresh"));
                if (Js.Truthy(Js.Get(u, "fresh")) && fresh != null) fresh.Remove(id);
                var k = Js.Num0(col, id);
                col.Remove(id);
                if (k == 0) continue;
                n += k;
                if (!AllCards(x, u) && x.MD.Card(id) != null) gold += ShopPrice(x, id) * k;
            }
            if (gold > 0) AddGold(x, u, Js.N(gold), "판매(레거시 카드 " + JsMath.NumberToString(n) + "장)");
            return n;
        }

        public static double Deck50(MetaCtx x, JObject u)
        {
            if (u == null || Js.Truthy(Js.Get(u, "deck50"))) return 0;
            bool all = AllCards(x, u);
            if (!Js.Truthy(Js.Get(u, "collection"))) u["collection"] = new JObject();
            var col = (JObject)u["collection"];
            var add = (JObject)x.MD.DataT("DECK50_ADD");
            double n = 0;
            if (!all) foreach (var g in Js.Keys(add))
            {
                if (!(Js.Truthy(Js.Get(u, "owned")) && Js.Truthy(Js.Get(u["owned"], g)))) continue;
                foreach (var id in Js.Keys((JObject)add[g]))
                {
                    if (x.MD.Card(id) == null) continue;
                    var k = Math.Max(0, Math.Min(Js.Num(add[g][id]), MaxCopies(x, id) - Js.Num0(col, id)));
                    if (k != 0) { col[id] = Js.N(Js.Num0(col, id) + k); n += k; }
                }
            }
            Func<string, bool, double> have = (id, own) => own ? Math.Min(MaxCopies(x, id), all ? MaxCopies(x, id) : Js.Num0(col, id)) : MaxCopies(x, id);
            Action<JToken, string, bool> fill = (cardsT, g, own) =>
            {
                var cards = Js.AsObj(cardsT);
                if (!Js.Truthy(cardsT) || cards == null || x.MD.Group(g) == null || CountMap(cards) != 40) return;
                var order = new List<string>();
                var ag = Js.AsObj(Js.Get(add, g));
                if (ag != null) order.AddRange(Js.Keys(ag));
                OrderedMap<string, int> sd;
                if (x.D.STARTER_DECKS.TryGetValue(g, out sd)) foreach (var kv in sd) order.Add(kv.Key);
                var units = new List<CardDef>();
                foreach (var c in x.MD.CardListJs) if (c.group == g && c.type == "unit" && !c.retired && !c.special && !c.unique && c.@base == null) units.Add(c);
                JsSort.Stable(units, (a, b) => a.lv - b.lv);
                foreach (var c in units) order.Add(c.id);
                var m = CountMap(cards);
                int size = x.D.RULES.deckSize;
                for (int pass = 0; pass < 4 && m < size; pass++) foreach (var id in order)
                {
                    if (m >= size) break;
                    var c = x.MD.Card(id);
                    if (c == null || c.retired || !(c.group == g && !c.retired)) continue;
                    if (UniqueBlock(x, cards, id) != null) continue;
                    if (Js.Num0(cards, id) < have(id, own)) { cards[id] = Js.N(Js.Num0(cards, id) + 1); m++; }
                }
                n++;
            };
            foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "decks")))) { var d = Js.Get(u["decks"], g); fill(Js.Truthy(d) ? Js.Get(d, "cards") : null, g, true); }
            foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "drafts")))) { var d = Js.Get(u["drafts"], g); fill(Js.Truthy(d) ? Js.Get(d, "cards") : null, g, true); }
            var tr = Js.Get(u, "trial");
            if (Js.Truthy(tr) && Js.Truthy(Js.Get(tr, "cards"))) fill(Js.Get(tr, "cards"), Js.Str(Js.Get(tr, "group")), false);
            u["deck50"] = 1;
            return n + 1;
        }

        public static double FixMovedCards(MetaCtx x, JObject u)
        {
            if (u == null) return 0;
            bool all = AllCards(x, u);
            var col = Js.Truthy(Js.Get(u, "collection")) ? Js.AsObj(u["collection"]) : new JObject();
            double n = 0;
            Action<JToken, string, bool> fill = (cardsT, g, own) =>
            {
                var cards = Js.AsObj(cardsT);
                if (!Js.Truthy(cardsT) || cards == null || x.MD.Group(g) == null) return;
                foreach (var id in Js.Keys(cards))
                {
                    var c = x.MD.Card(id);
                    if (c == null || c.retired || c.group == g || !(Js.Num(Js.Get(cards, id)) > 0)) continue;
                    var k = Js.Num(cards[id]);
                    cards.Remove(id);
                    n += k;
                    var swap = NearSwap(x, g, c);
                    for (int i = 0; i < k; i++) foreach (var r in swap)
                    {
                        var now = Js.Num0(cards, r);
                        var have = !own || all ? MaxCopies(x, r) : Math.Min(MaxCopies(x, r), Js.Num0(col, r));
                        if (now < have) { cards[r] = Js.N(now + 1); break; }
                    }
                }
            };
            foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "decks")))) { var d = Js.Get(u["decks"], g); fill(Js.Truthy(d) ? Js.Get(d, "cards") : null, g, true); }
            foreach (var g in Js.Keys(Js.AsObj(Js.Get(u, "drafts")))) { var d = Js.Get(u["drafts"], g); fill(Js.Truthy(d) ? Js.Get(d, "cards") : null, g, true); }
            var tr = Js.Get(u, "trial");
            if (Js.Truthy(tr) && Js.Truthy(Js.Get(tr, "cards"))) fill(Js.Get(tr, "cards"), Js.Str(Js.Get(tr, "group")), false);
            return n;
        }

        public static double RefundAllRetiredUpgrades(MetaCtx x)
        {
            double n = 0;
            var users = Js.AsObj(Js.Get(x.Db, "users"));
            foreach (var id in Js.Keys(users))
            {
                var u = Js.AsObj(users[id]);
                n += RefundRetiredUpgrades(x, u) + RefundGoneCards(x, u) + Deck50(x, u) + FixMovedCards(x, u);
            }
            return n;
        }
    }
}
