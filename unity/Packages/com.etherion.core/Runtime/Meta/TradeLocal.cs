using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/trade.js TA(거래 꾸러미 { cards: {id: 장수}, shards }) — 기준 커밋 b7deed93
    public static class TA
    {
        static double Tr(MetaCtx x, string k) { return Js.Num(x.MD.T("TRADE")[k]); }

        public static JObject Clean(MetaCtx x, JToken a)
        {
            var cards = new JObject();
            var srcT = Js.Truthy(a) ? Js.Get(a, "cards") : null;
            if (!Js.Truthy(srcT)) srcT = new JObject();
            if (Js.IsObjectLike(srcT))
                foreach (var id in Store.KeysOf(srcT))
                {
                    var v = Js.Num(Js.Get(srcT, id));
                    var k = Math.Floor(double.IsNaN(v) || v == 0 ? 0 : v);
                    if (k > 0 && x.D.CARDS.ContainsKey(id)) cards[id] = Js.N(Math.Min(k, Tr(x, "maxCards")));
                }
            var shT = Js.Truthy(a) ? Js.Get(a, "shards") : null;
            var sv = Js.Num(Js.Truthy(shT) ? shT : Js.N(0));
            var s = Math.Floor(double.IsNaN(sv) || sv == 0 ? 0 : sv);
            if (double.IsNaN(s) || double.IsInfinity(s) || s < 0) s = 0;
            return new JObject { ["cards"] = cards, ["shards"] = Js.N(Math.Min(Tr(x, "maxShards"), s)) };
        }

        public static double N(JToken a) { var c = Js.Get(a, "cards"); return Store.CountMap(Js.Truthy(c) ? Js.AsObj(c) : null); }
        public static bool Empty(JToken a) { return N(a) == 0 && !Js.Truthy(Js.Get(a, "shards")); }

        // a가 want의 카드를 모두(장수까지) 담고 조각도 그 이상인가
        public static bool Covers(JToken a, double aShards, JToken want)
        {
            var wc = Js.AsObj(Js.Get(want, "cards"));
            foreach (var id in Js.Keys(wc)) if (Js.Num0(Js.Get(a, "cards"), id) < Js.Num(wc[id])) return false;
            return aShards >= Js.Num(Js.Get(want, "shards"));
        }

        public static bool Covers(JToken a, JToken want) { return Covers(a, Js.Num(Js.Get(a, "shards")), want); }

        public static string Key(JToken a)
        {
            var c = (JObject)Js.Get(a, "cards");
            var keys = Js.Keys(c);
            JsSort.Stable(keys, string.CompareOrdinal);
            var arr = new JArray();
            foreach (var k in keys) arr.Add(new JArray(k, c[k].DeepClone()));
            return JsJson.Stringify(new JArray(arr, Js.Get(a, "shards") ?? JValue.CreateNull()));
        }

        public static List<string> Ids(JToken a) { return Js.Keys(Js.AsObj(Js.Get(a, "cards"))); }

        // 「불씨 수습생」 ×2 · 「참호 사격」 · 300 조각
        public static string Text(MetaCtx x, JToken a)
        {
            var out1 = new List<string>();
            foreach (var id in Ids(a))
            {
                var c = x.MD.Card(id);
                var n = Js.Get(a["cards"], id);
                out1.Add("「" + (c != null ? c.name : id) + "」" + (Js.Num(n) > 1 ? " ×" + Js.Str(n) : ""));
            }
            var sh = Js.Get(a, "shards");
            if (Js.Truthy(sh)) out1.Add(Store.FmtGold(Js.Num(sh)));
            var s = string.Join(" · ", out1);
            return s.Length > 0 ? s : "없음";
        }

        // 가장 높은 등급 id(없으면 null)
        public static string TopGrade(MetaCtx x, JToken a)
        {
            GradeDef best = null;
            foreach (var id in Ids(a))
            {
                GradeDef g;
                if (!x.D.T.GRADES.TryGetValue(Etherion.Core.Ai.Grades.GradeOf(x.D, x.MD.Card(id)), out g)) continue;
                if (best == null || g.rank > best.rank) best = g;
            }
            return best == null ? null : best.id;
        }
    }

    // js/trade.js Store 확장 — 거래가 보유 카드 · 지갑을 고치는 곳
    public static partial class Store
    {
        public static string TradeBlock(MetaCtx x, JObject u)
        {
            u = U(x, u);
            if (u == null) return "로그인이 필요합니다.";
            if (Js.Truthy(Js.Get(u, "admin"))) return "관리자 계정은 모든 카드를 가진 계정이라 거래에 참여할 수 없습니다. 둘러보기와 시험 도구(지금 마감)만 쓸 수 있습니다.";
            if (Js.Truthy(Js.Get(u, "guest"))) return "필멸자 계정은 모든 카드를 빌려 쓰는 계정이라 거래할 수 없습니다. '새 모험가'로 등록하면 거래할 수 있습니다.";
            if (x.TradeServer)
            {
                var T = x.MD.T("TRADE");
                var created = Js.Get(u, "created");
                var hrs = (x.Now() - Js.Num(Js.Truthy(created) ? created : Js.N(0))) / 3600e3;
                var st = Js.Get(u, "stats");
                var w = Js.Truthy(st) ? Js.Get(st, "w") : null;
                var l = Js.Truthy(st) ? Js.Get(st, "l") : null;
                var n = Js.Num(Js.Truthy(w) ? w : Js.N(0)) + Js.Num(Js.Truthy(l) ? l : Js.N(0));
                double nh = Js.Num(T["newHours"]), nm = Js.Num(T["newMatches"]);
                if (hrs < nh || n < nm)
                    return "새 모험가는 등록하고 " + JsMath.NumberToString(nh) + "시간이 지나고 대전을 " + JsMath.NumberToString(nm) + "판 마쳐야 거래할 수 있습니다. (지금 "
                        + JsMath.NumberToString(Math.Floor(hrs)) + "시간 · " + JsMath.NumberToString(n) + "판)";
            }
            return null;
        }

        // 맡길 수 있는지: null이면 된다
        public static string EscrowCheck(MetaCtx x, JObject u, JObject a)
        {
            var b = TradeBlock(x, u);
            if (b != null) return b;
            foreach (var id in TA.Ids(a))
            {
                var can = Tradeable(x, u, id);
                var want = Js.Num(a["cards"][id]);
                if (!(want <= can))
                {
                    var inDeck = Math.Max(DeckUse(x, u, id), DraftUse(x, u, id));
                    return "걸 수 없는 카드: 「" + x.MD.Card(id).name + "」 " + JsMath.NumberToString(want) + "장 (거래 가능 " + JsMath.NumberToString(can) + "장"
                        + (inDeck != 0 && !double.IsNaN(inDeck) ? " · 덱에 " + JsMath.NumberToString(inDeck) + "장" : "") + "). 덱에 든 장수는 걸 수 없습니다.";
                }
            }
            var sh = Js.Num(a["shards"]);
            if (sh > GoldNum(x, u)) return "환석 조각이 부족합니다. (" + FmtGold(sh) + " 필요, 지갑 " + FmtGold(GoldNum(x, u)) + ")";
            return null;
        }

        // 맡기기: 보유에서 뺀다
        public static void EscrowTake(MetaCtx x, JObject u, JObject a, string why)
        {
            var col = (JObject)u["collection"];
            foreach (var id in TA.Ids(a))
            {
                col[id] = Js.N(Js.Num0(col, id) - Js.Num(a["cards"][id]));
                if (Js.Num(col[id]) <= 0)
                {
                    col.Remove(id);
                    var fresh = Js.AsObj(Js.Get(u, "fresh"));
                    if (Js.Truthy(Js.Get(u, "fresh")) && fresh != null) fresh.Remove(id);
                }
            }
            if (Js.Truthy(a["shards"])) AddGold(x, u, Js.N(-Js.Num(a["shards"])), why);
        }

        // 주기 · 돌려주기: 같은 카드 최대 장수를 넘는 장수는 상점 값의 조각으로 → { extra, over }
        public static JObject EscrowGive(MetaCtx x, JObject u, JObject a, string why, bool fresh)
        {
            double extra = 0;
            var over = new JArray();
            var col = (JObject)u["collection"];
            foreach (var id in TA.Ids(a))
            {
                var c = x.MD.Card(id);
                var have = Js.Num0(col, id);
                var room = Math.Max(0, CardFns.MaxCopiesOf(x.D, c) - have);
                var n = Js.Num(a["cards"][id]);
                var put = Math.Min(room, n);
                if (put != 0)
                {
                    col[id] = Js.N(have + put);
                    if (fresh)
                    {
                        if (!Js.Truthy(Js.Get(u, "fresh"))) u["fresh"] = new JObject();
                        ((JObject)u["fresh"])[id] = Js.N(x.Now());
                    }
                }
                if (n > put) { var k = n - put; over.Add(new JObject { ["id"] = id, ["n"] = Js.N(k) }); extra += k * ShopPrice(x, id); }
            }
            var sh = Js.Num(a["shards"]) + extra;
            if (sh != 0) AddGold(x, u, Js.N(sh), why + (extra != 0 ? " (최대 장수 넘침 " + FmtGold(extra) + ")" : ""));
            return new JObject { ["extra"] = Js.N(extra), ["over"] = over };
        }
    }

    // js/trade.js TradeLocal의 서버 쪽(TradeLocal.server = true) — 게시판 · 경매 · 맡김 · 기한 정산 · 실시간 거래 · 소식.
    //   uid = 요청한 모험가(글). 돌려주는 값 { ok, msg?, … }. 옮기지 않은 것: TradeAPI · TradeHttp(기기) · 화면 · liveSettle의 기기 길(server가 늘 참).
    public static class TradeLocal
    {
        static double Tr(MetaCtx x, string k) { return Js.Num(x.MD.T("TRADE")[k]); }

        public static JObject Db(MetaCtx x)
        {
            var t = Js.Get(x.Db, "trade");
            if (!Js.Truthy(t) || !(Js.IsNumber(Js.Get(t, "v")) && Js.NumOf(Js.Get(t, "v")) == 1))
                x.Db["trade"] = new JObject { ["v"] = 1, ["seq"] = 1, ["listings"] = new JObject(), ["notices"] = new JObject(), ["live"] = new JObject() };
            return (JObject)x.Db["trade"];
        }

        static JObject User(MetaCtx x, JToken uid) { return Js.Truthy(uid) ? x.UserById(Js.Str(uid)) : null; }
        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static string Name(JToken uid) { return Js.Truthy(uid) ? Js.Str(uid) : "?"; }
        static string Tag(JObject L) { return "#" + Js.Str(L["id"]); }

        static double NextSeq(JObject db)
        {
            var s = Js.Num(db["seq"]);
            db["seq"] = Js.N(s + 1);
            return s;
        }

        public static void Notify(MetaCtx x, JToken uid, string kind, string text, JToken lid)
        {
            var db = Db(x);
            var notices = (JObject)db["notices"];
            var key = Js.Str(uid);
            if (!Js.Truthy(Js.Get(notices, key))) notices[key] = new JArray();
            var box = (JArray)notices[key];
            box.Add(new JObject { ["id"] = Js.N(NextSeq(db)), ["at"] = Js.N(x.Now()), ["kind"] = kind, ["text"] = text, ["lid"] = Js.Truthy(lid) ? lid.DeepClone() : JValue.CreateNull(), ["read"] = false });
            var max = Tr(x, "noticeMax");
            while (box.Count > max) box.RemoveAt(0);
        }

        static IEnumerable<JObject> Offers(JObject L) { foreach (var o in (JArray)L["offers"]) yield return (JObject)o; }
        static bool IsOpen(JToken o) { return Js.Str(Js.Get(o, "state")) == "open" && Js.IsString(Js.Get(o, "state")); }

        public static JObject BestOf(JObject L)
        {
            JObject b = null;
            foreach (var o in Offers(L))
                if (IsOpen(o) && (b == null || Js.Num(o["shards"]) > Js.Num(b["shards"]) || (Js.Num(o["shards"]) == Js.Num(b["shards"]) && Js.Num(o["at"]) < Js.Num(b["at"])))) b = o;
            return b;
        }

        public static double MinBid(MetaCtx x, JObject L)
        {
            var b = BestOf(L);
            if (b == null) return Math.Max(Js.Num(L["want"]["shards"]), 0);
            var bs = Js.Num(b["shards"]);
            return bs + Math.Max(Tr(x, "stepMin"), Math.Ceiling(bs * Tr(x, "stepRate") / 10) * 10);
        }

        static bool IsAuction(JObject L) { return Js.Str(L["kind"]) == "auction"; }

        // 화면에 보낼 모습: 복사 + 계산한 값
        public static JObject View(MetaCtx x, JObject L, JToken uid)
        {
            var v = (JObject)Js.Copy(L);
            var best = IsAuction(L) ? BestOf(L) : null;
            v["left"] = Js.N(Math.Max(0, Js.Num(L["ends"]) - x.Now()));
            v["mine"] = Store.StrictEq(L["owner"], uid);
            int open = 0;
            foreach (var o in (JArray)v["offers"]) if (IsOpen(o)) open++;
            v["open"] = open;
            JToken my = JValue.CreateNull();
            bool joined = false;
            foreach (var o in (JArray)v["offers"]) if (Store.StrictEq(o["by"], uid) && IsOpen(o)) { my = o.DeepClone(); break; }
            foreach (var o in (JArray)v["offers"]) if (Store.StrictEq(o["by"], uid)) { joined = true; break; }
            v["myOffer"] = my;
            v["joined"] = joined;
            v["best"] = best != null ? Js.Copy(best) : JValue.CreateNull();
            v["minBid"] = IsAuction(L) ? (JToken)Js.N(MinBid(x, L)) : JValue.CreateNull();
            var top = TA.TopGrade(x, L["give"]);
            v["top"] = top != null ? (JToken)top : JValue.CreateNull();
            return v;
        }

        // 기한이 지난 거래를 정산한다 · 오지 않은 실시간 거래를 돌려준다 → 정산한 수
        public static double Sweep(MetaCtx x)
        {
            var db = Db(x);
            var now = x.Now();
            double n = 0;
            var listings = (JObject)db["listings"];
            foreach (var id in Js.Keys(listings))
            {
                var L = (JObject)listings[id];
                if (IsOpen(L) && Js.Num(L["ends"]) <= now) { Close(x, L, "deadline", null); n++; }
            }
            var lp = Js.AsObj(Js.Get(db, "livePend"));
            foreach (var pk in Js.Keys(lp))
            {
                var P = (JObject)lp[pk];
                if (now - Js.Num(P["at"]) < Tr(x, "livePendMs")) continue;
                lp.Remove(pk); n++;
                var u = User(x, P["uid"]);
                if (u == null) continue;
                Store.EscrowGive(x, u, TA.Clean(x, P["give"]), "거래(실시간) 돌려받음 #" + Js.Str(P["id"]), false);
                Notify(x, P["uid"], "lost", "실시간 거래 #" + Js.Str(P["id"]) + " — " + Js.Str(P["peer"]) + "님 쪽 확인이 오지 않아 맡긴 것을 돌려받았습니다: " + TA.Text(x, TA.Clean(x, P["give"])), null);
            }
            if (n != 0) Prune(x);
            return n;
        }

        public static void Prune(MetaCtx x)
        {
            var db = Db(x);
            var listings = (JObject)db["listings"];
            var closed = new List<JObject>();
            foreach (var v in Js.Values(listings)) if (!IsOpen(v)) closed.Add((JObject)v);
            JsSort.Stable(closed, (a, b) => Cmp(Js.Num(b["closed"]) - Js.Num(a["closed"])));
            int keep = JsMath.ToInt32(Tr(x, "keepClosed") * 4);
            for (int i = keep; i < closed.Count; i++) listings.Remove(Js.Str(closed[i]["id"]));
        }

        // JS 비교 함수의 값(NaN = 0)
        static int Cmp(double d) { return double.IsNaN(d) || d == 0 ? 0 : d < 0 ? -1 : 1; }

        // 거래 닫기. why: "accept" · "deadline" · "cancel"
        public static void Close(MetaCtx x, JObject L, string why, JToken oid)
        {
            var owner = User(x, L["owner"]);
            var open = new List<JObject>();
            foreach (var o in Offers(L)) if (IsOpen(o)) open.Add(o);
            JObject win = null;
            if (why == "accept") { foreach (var o in open) if (Store.StrictEq(o["id"], oid)) { win = o; break; } }
            else if (why == "deadline")
            {
                if (IsAuction(L)) win = BestOf(L);
                else
                {
                    var meets = new List<JObject>();
                    foreach (var o in open) if (Js.Truthy(o["meets"])) meets.Add(o);
                    JsSort.Stable(meets, (a, b) => Cmp(Js.Num(a["at"]) - Js.Num(b["at"])));
                    win = meets.Count > 0 ? meets[0] : null;
                }
            }
            var tag = Tag(L);
            bool auction = IsAuction(L);
            if (win != null)
            {
                var winner = User(x, win["by"]);
                var got = TA.Clean(x, win);
                var gave = TA.Clean(x, L["give"]);
                var r1 = Store.EscrowGive(x, owner, got, "거래 받음 " + tag, true);
                var r2 = Store.EscrowGive(x, winner, gave, "거래 받음 " + tag, true);
                win["state"] = "won";
                foreach (var o in open)
                {
                    if (ReferenceEquals(o, win)) continue;
                    o["state"] = "lost";
                    Store.EscrowGive(x, User(x, o["by"]), TA.Clean(x, o), "거래 돌려받음 " + tag, false);
                    Notify(x, o["by"], "lost", (auction ? "경매" : "교환 제안") + " " + tag + " — " + Name(win["by"]) + "님과 성사되어 맡긴 것을 돌려받았습니다: " + TA.Text(x, TA.Clean(x, o)), L["id"]);
                }
                L["state"] = "done";
                L["result"] = new JObject { ["oid"] = win["id"].DeepClone(), ["by"] = win["by"].DeepClone(), ["why"] = why };
                var how = why == "accept" ? "올린 사람이 골라" : auction ? "경매 마감으로" : "기한이 되어";
                Func<JObject, string> ov = r =>
                {
                    var over = (JArray)r["over"];
                    if (over.Count == 0) return "";
                    var parts = new List<string>();
                    foreach (var o in over) parts.Add("「" + x.MD.Card((string)o["id"]).name + "」 " + Js.Str(o["n"]) + "장");
                    return " (최대 장수를 넘은 " + string.Join(" · ", parts) + "은 " + Store.FmtGold(Js.Num(r["extra"])) + "으로)";
                };
                Notify(x, L["owner"], "done", "거래 성사 " + tag + " — " + how + " " + Name(win["by"]) + "님과 맞바꿨습니다. 내줌: " + TA.Text(x, gave) + " / 받음: " + TA.Text(x, got) + ov(r1), L["id"]);
                Notify(x, win["by"], "done", "거래 성사 " + tag + " — " + how + " " + Name(L["owner"]) + "님과 맞바꿨습니다. 내줌: " + TA.Text(x, got) + " / 받음: " + TA.Text(x, gave) + ov(r2), L["id"]);
            }
            else
            {
                Store.EscrowGive(x, owner, TA.Clean(x, L["give"]), "거래 돌려받음 " + tag, false);
                foreach (var o in open)
                {
                    o["state"] = "lost";
                    Store.EscrowGive(x, User(x, o["by"]), TA.Clean(x, o), "거래 돌려받음 " + tag, false);
                    Notify(x, o["by"], "lost", "거래 " + tag + " — " + (why == "cancel" ? "올린 사람이 내려" : "성사되지 않고 닫혀") + " 맡긴 것을 돌려받았습니다: " + TA.Text(x, TA.Clean(x, o)), L["id"]);
                }
                L["state"] = why == "cancel" ? "cancelled" : "expired";
                L["result"] = new JObject { ["oid"] = null, ["by"] = null, ["why"] = why };
                Notify(x, L["owner"], why == "cancel" ? "cancel" : "expired", why == "cancel"
                    ? "거래 " + tag + " — 내렸습니다. 맡긴 것을 돌려받았습니다: " + TA.Text(x, TA.Clean(x, L["give"]))
                    : "거래 " + tag + " — 기한까지 성사되지 않아 닫혔습니다. " + (Js.Str(L["kind"]) == "offer" && open.Count > 0 ? "조건을 채운 참여가 없었습니다. " : "") + "맡긴 것을 돌려받았습니다.", L["id"]);
            }
            L["closed"] = Js.N(x.Now());
        }

        static JObject Listing(MetaCtx x, JToken lid)
        {
            var listings = (JObject)Db(x)["listings"];
            return Js.AsObj(Js.Get(listings, Js.Str(lid)));
        }

        // ----- 읽기 -----

        public static JObject Board(MetaCtx x, JToken uid, JToken q)
        {
            Sweep(x);
            if (!Js.Truthy(q)) q = new JObject();
            var kind = Js.Get(q, "kind");
            var list = new JArray();
            foreach (var v in Js.Values((JObject)Db(x)["listings"]))
            {
                var L = (JObject)v;
                if (IsOpen(L) && (!Js.Truthy(kind) || Store.StrictEq(L["kind"], kind))) list.Add(View(x, L, uid));
            }
            return new JObject { ["ok"] = true, ["list"] = list, ["now"] = Js.N(x.Now()) };
        }

        public static JObject Get(MetaCtx x, JToken uid, JToken lid)
        {
            Sweep(x);
            var L = Listing(x, lid);
            if (L == null) return Fail("없는 거래입니다.");
            return new JObject { ["ok"] = true, ["listing"] = View(x, L, uid), ["now"] = Js.N(x.Now()) };
        }

        static bool Mine(JObject L, JToken uid)
        {
            if (Store.StrictEq(L["owner"], uid)) return true;
            foreach (var o in Offers(L)) if (Store.StrictEq(o["by"], uid)) return true;
            return false;
        }

        public static JObject Mine(MetaCtx x, JToken uid)
        {
            Sweep(x);
            var all = new List<JObject>();
            foreach (var v in Js.Values((JObject)Db(x)["listings"])) if (Mine((JObject)v, uid)) all.Add((JObject)v);
            var open = new JArray();
            var closed = new List<JObject>();
            foreach (var L in all) if (IsOpen(L)) open.Add(View(x, L, uid)); else closed.Add(L);
            JsSort.Stable(closed, (a, b) => Cmp(Js.Num(b["closed"]) - Js.Num(a["closed"])));
            var cl = new JArray();
            int keep = JsMath.ToInt32(Tr(x, "keepClosed"));
            for (int i = 0; i < closed.Count && i < keep; i++) cl.Add(View(x, closed[i], uid));
            return new JObject { ["ok"] = true, ["open"] = open, ["closed"] = cl, ["now"] = Js.N(x.Now()) };
        }

        public static JObject Held(MetaCtx x, JToken uid)
        {
            Sweep(x);
            var cards = new JObject();
            double shards = 0;
            Action<JToken> add = a =>
            {
                foreach (var id in Js.Keys(Js.AsObj(a["cards"]))) cards[id] = Js.N(Js.Num0(cards, id) + Js.Num(a["cards"][id]));
                shards += Js.Num(a["shards"]);
            };
            foreach (var v in Js.Values((JObject)Db(x)["listings"]))
            {
                var L = (JObject)v;
                if (!IsOpen(L)) continue;
                if (Store.StrictEq(L["owner"], uid)) add(L["give"]);
                foreach (var o in Offers(L)) if (Store.StrictEq(o["by"], uid) && IsOpen(o)) add(o);
            }
            return new JObject { ["ok"] = true, ["held"] = new JObject { ["cards"] = cards, ["shards"] = Js.N(shards) } };
        }

        public static JObject Notices(MetaCtx x, JToken uid)
        {
            Sweep(x);
            var box = Js.Get(Db(x)["notices"], Js.Str(uid));
            var list = new JArray();
            var arr = Js.Truthy(box) ? (JArray)box : new JArray();
            for (int i = arr.Count - 1; i >= 0; i--) list.Add(arr[i].DeepClone());
            return new JObject { ["ok"] = true, ["list"] = Js.Copy(list) };
        }

        public static JObject ReadAll(MetaCtx x, JToken uid)
        {
            var box = Js.Get(Db(x)["notices"], Js.Str(uid));
            if (Js.Truthy(box)) foreach (var n in (JArray)box) n["read"] = true;
            return new JObject { ["ok"] = true };
        }

        // ----- 쓰기 -----

        public static JObject Create(MetaCtx x, JToken uid, JToken spec)
        {
            Sweep(x);
            var u = User(x, uid);
            var b = Store.TradeBlock(x, u);
            if (b != null) return Fail(b);
            if (!Js.Truthy(spec)) spec = new JObject();
            var kind = Js.Get(spec, "kind") is JValue kv && kv.Type == JTokenType.String && (string)kv == "auction" ? "auction" : "offer";
            var give = TA.Clean(x, Js.Get(spec, "give"));
            var want = TA.Clean(x, Js.Get(spec, "want"));
            var mins = Js.Num(Js.Get(spec, "minutes"));
            bool okDur = false;
            foreach (var d in (JArray)x.MD.T("TRADE")["durations"]) if (Js.Num(d[0]) == mins) { okDur = true; break; }
            var dur = okDur ? mins : Tr(x, "defDur");
            var db = Db(x);
            var listings = (JObject)db["listings"];
            int mineOpen = 0;
            foreach (var v in Js.Values(listings)) if (Store.StrictEq(v["owner"], uid) && IsOpen(v)) mineOpen++;
            var maxOpen = Tr(x, "maxOpen");
            if (mineOpen >= maxOpen) return Fail("거래는 한 번에 " + JsMath.NumberToString(maxOpen) + "개까지 올려 둘 수 있습니다.");
            if (TA.N(give) == 0 && kind == "auction") return Fail("경매에는 카드를 한 장 이상 올려야 합니다.");
            if (TA.Empty(give)) return Fail("내놓을 카드나 조각을 넣어 주세요.");
            var maxCards = Tr(x, "maxCards");
            if (TA.N(give) > maxCards || TA.N(want) > maxCards) return Fail("한쪽에 카드는 " + JsMath.NumberToString(maxCards) + "장까지입니다.");
            foreach (var id in TA.Ids(want)) if (Js.Truthy(Js.Get(give["cards"], id))) return Fail("같은 카드를 내놓으면서 원할 수는 없습니다.");
            if (kind == "offer" && TA.Empty(want) && !Js.Truthy(Js.Get(spec, "open"))) return Fail("원하는 카드나 조각을 적어 주세요. (조건 없이 제안만 받으려면 '조건 없이 제안 받기'를 켜세요)");
            if (kind == "offer" && TA.N(give) == 0 && TA.N(want) == 0) return Fail("조각만 서로 바꿀 수는 없습니다. 어느 한쪽에 카드를 넣어 주세요.");
            var minStart = Tr(x, "minStart");
            if (kind == "auction" && Js.Num(want["shards"]) < minStart) return Fail("경매 시작가는 " + Store.FmtGold(minStart) + " 이상입니다.");
            var e = Store.EscrowCheck(x, u, give);
            if (e != null) return Fail(e);
            var id2 = "T" + JsMath.NumberToString(NextSeq(db));
            var now = x.Now();
            Store.EscrowTake(x, u, give, "거래 맡김 #" + id2);
            var noteT = Js.Get(spec, "note");
            var note = Js.TrimJs(Js.Str(Js.Truthy(noteT) ? noteT : (JToken)""));
            int noteMax = JsMath.ToInt32(Tr(x, "noteMax"));
            if (note.Length > noteMax) note = note.Substring(0, noteMax);
            listings[id2] = new JObject
            {
                ["id"] = id2, ["owner"] = uid.DeepClone(), ["kind"] = kind, ["created"] = Js.N(now), ["ends"] = Js.N(now + dur * 60000), ["minutes"] = Js.N(dur), ["note"] = note,
                ["give"] = give, ["want"] = want, ["openWant"] = kind == "offer" && TA.Empty(want), ["offers"] = new JArray(), ["state"] = "open", ["closed"] = null, ["result"] = null
            };
            return new JObject { ["ok"] = true, ["listing"] = View(x, (JObject)listings[id2], uid) };
        }

        public static JObject Offer(MetaCtx x, JToken uid, JToken lid, JToken assets)
        {
            Sweep(x);
            var L = Listing(x, lid);
            var u = User(x, uid);
            if (L == null || !IsOpen(L)) return Fail("이미 닫힌 거래입니다.");
            if (Store.StrictEq(L["owner"], uid)) return Fail("내가 올린 거래에는 참여할 수 없습니다.");
            var b = Store.TradeBlock(x, u);
            if (b != null) return Fail(b);
            var a = TA.Clean(x, assets);
            if (TA.Empty(a)) return Fail("맡길 카드나 조각을 넣어 주세요.");
            var maxCards = Tr(x, "maxCards");
            if (TA.N(a) > maxCards) return Fail("카드는 " + JsMath.NumberToString(maxCards) + "장까지입니다.");
            if (IsAuction(L))
            {
                if (!TA.Covers(a, double.PositiveInfinity, L["want"])) return Fail("이 경매에 꼭 함께 내야 할 카드가 빠졌습니다.");
                var need = MinBid(x, L);
                var best0 = BestOf(L);
                if (best0 != null && Store.StrictEq(best0["by"], uid)) return Fail("이미 최고 입찰입니다.");
                if (Js.Num(a["shards"]) < need) return Fail("입찰은 " + Store.FmtGold(need) + " 이상이어야 합니다.");
            }
            var tag = Tag(L);
            JObject prev = null;
            foreach (var o in Offers(L)) if (Store.StrictEq(o["by"], uid) && IsOpen(o)) { prev = o; break; }
            if (prev != null) Store.EscrowGive(x, u, TA.Clean(x, prev), "거래 돌려받음 " + tag + " (새 참여로 바꿈)", false);
            var e = Store.EscrowCheck(x, u, a);
            if (e != null) { if (prev != null) Store.EscrowTake(x, u, TA.Clean(x, prev), "거래 맡김 " + tag); return Fail(e); }
            if (prev != null) prev["state"] = "withdrawn";
            if (IsAuction(L))
            {
                var best = BestOf(L);
                if (best != null)
                {
                    best["state"] = "out";
                    Store.EscrowGive(x, User(x, best["by"]), TA.Clean(x, best), "거래 돌려받음 " + tag + " (더 높은 입찰)", false);
                    Notify(x, best["by"], "out", "경매 " + tag + " — 더 높은 입찰(" + Store.FmtGold(Js.Num(a["shards"])) + ")이 들어와 맡긴 것을 돌려받았습니다: " + TA.Text(x, TA.Clean(x, best)), L["id"]);
                }
            }
            Store.EscrowTake(x, u, a, "거래 맡김 " + tag);
            var offers = (JArray)L["offers"];
            var o2 = new JObject
            {
                ["id"] = Js.Str(L["id"]) + "-" + JsMath.NumberToString(offers.Count + 1), ["by"] = uid.DeepClone(), ["at"] = Js.N(x.Now()),
                ["cards"] = a["cards"].DeepClone(), ["shards"] = a["shards"].DeepClone(), ["meets"] = !Js.Truthy(L["openWant"]) && TA.Covers(a, L["want"]), ["state"] = "open"
            };
            offers.Add(o2);
            Notify(x, L["owner"], "join", IsAuction(L)
                ? "경매 " + tag + "에 " + Js.Str(uid) + "님이 " + Store.FmtGold(Js.Num(a["shards"])) + "으로 입찰했습니다."
                : "교환 제안 " + tag + "에 " + Js.Str(uid) + "님이 " + (Js.Truthy(o2["meets"]) ? "조건을 채워" : "다른 제안으로") + " 참여했습니다: " + TA.Text(x, a), L["id"]);
            return new JObject { ["ok"] = true, ["listing"] = View(x, L, uid), ["offer"] = Js.Copy(o2) };
        }

        public static JObject Withdraw(MetaCtx x, JToken uid, JToken lid)
        {
            Sweep(x);
            var L = Listing(x, lid);
            if (L == null || !IsOpen(L)) return Fail("이미 닫힌 거래입니다.");
            JObject o = null;
            foreach (var y in Offers(L)) if (Store.StrictEq(y["by"], uid) && IsOpen(y)) { o = y; break; }
            if (o == null) return Fail("거둘 참여가 없습니다.");
            if (IsAuction(L)) return Fail("경매의 최고 입찰은 거둘 수 없습니다. 더 높은 입찰이 들어오면 저절로 돌려받습니다.");
            o["state"] = "withdrawn";
            Store.EscrowGive(x, User(x, uid), TA.Clean(x, o), "거래 돌려받음 #" + Js.Str(L["id"]) + " (거둠)", false);
            return new JObject { ["ok"] = true, ["listing"] = View(x, L, uid) };
        }

        public static JObject Accept(MetaCtx x, JToken uid, JToken lid, JToken oid)
        {
            Sweep(x);
            var L = Listing(x, lid);
            if (L == null || !IsOpen(L)) return Fail("이미 닫힌 거래입니다.");
            if (!Store.StrictEq(L["owner"], uid)) return Fail("올린 사람만 고를 수 있습니다.");
            JObject o = null;
            foreach (var y in Offers(L)) if (Store.StrictEq(y["id"], oid) && IsOpen(y)) { o = y; break; }
            if (o == null) return Fail("그 참여는 이미 거둬졌습니다.");
            if (IsAuction(L) && !ReferenceEquals(o, BestOf(L))) return Fail("경매는 최고 입찰만 받을 수 있습니다.");
            Close(x, L, "accept", oid);
            return new JObject { ["ok"] = true, ["listing"] = View(x, L, uid) };
        }

        public static JObject Cancel(MetaCtx x, JToken uid, JToken lid)
        {
            Sweep(x);
            var L = Listing(x, lid);
            if (L == null || !IsOpen(L)) return Fail("이미 닫힌 거래입니다.");
            if (!Store.StrictEq(L["owner"], uid)) return Fail("올린 사람만 내릴 수 있습니다.");
            if (IsAuction(L) && BestOf(L) != null) return Fail("입찰이 들어온 경매는 내릴 수 없습니다. 지금 받으려면 '최고 입찰 받기'를 누르세요.");
            Close(x, L, "cancel", null);
            return new JObject { ["ok"] = true, ["listing"] = View(x, L, uid) };
        }

        // 관리자 시험 도구: 기한을 지금으로 당긴다
        public static JObject ForceEnd(MetaCtx x, JToken uid, JToken lid)
        {
            var u = User(x, uid);
            if (u == null || !Js.Truthy(Js.Get(u, "admin"))) return Fail("관리자만 쓸 수 있습니다.");
            var L = Listing(x, lid);
            if (L == null || !IsOpen(L)) return Fail("이미 닫힌 거래입니다.");
            L["ends"] = Js.N(x.Now());
            Sweep(x);
            return new JObject { ["ok"] = true, ["listing"] = View(x, L, uid) };
        }

        // 실시간 거래의 반영(서버 = livePair)
        public static JObject LiveSettle(MetaCtx x, JToken uid, JToken give, JToken get, JToken peer, JToken key)
        {
            if (!x.TradeServer) throw new NotSupportedException("TradeLocal.liveSettle: device path is not ported (server only)");
            return LivePair(x, uid, give, get, peer, key);
        }

        static JArray LiveOf(JObject db, string uid)
        {
            var live = (JObject)db["live"];
            if (!Js.Truthy(Js.Get(live, uid))) live[uid] = new JArray();
            return (JArray)live[uid];
        }

        public static JObject LivePair(MetaCtx x, JToken uid, JToken giveArg, JToken getArg, JToken peerArg, JToken keyArg)
        {
            var u = User(x, uid);
            var b = Store.TradeBlock(x, u);
            if (b != null) return Fail(b);
            var peer = Js.Str(Js.Truthy(peerArg) ? peerArg : (JToken)"");
            var key = Js.Str(Js.Truthy(keyArg) ? keyArg : (JToken)"");
            if (key.Length > 80) key = key.Substring(0, 80);
            var v = peer.Length > 0 ? x.UserById(peer) : null;
            if (key.Length == 0) return Fail("거래 방 열쇠가 없습니다.");
            var uidS = Js.Str(uid);
            if (v == null || peer == uidS) return Fail("상대 모험가를 찾지 못했습니다.");
            var vb = Store.TradeBlock(x, v);
            if (vb != null) return Fail("상대가 거래할 수 없는 계정입니다: " + vb);
            var give = TA.Clean(x, giveArg);
            var get = TA.Clean(x, getArg);
            var maxCards = Tr(x, "maxCards");
            if (TA.N(give) > maxCards || TA.N(get) > maxCards) return Fail("한쪽에 카드는 " + JsMath.NumberToString(maxCards) + "장까지입니다.");
            if (TA.Empty(give) && TA.Empty(get)) return Fail("양쪽 모두 비어 있습니다.");
            var db = Db(x);
            if (!Js.Truthy(Js.Get(db, "livePend"))) db["livePend"] = new JObject();
            var P = (JObject)db["livePend"];
            var pair = new List<string> { uidS, peer };
            JsSort.Stable(pair, string.CompareOrdinal);
            var pk = key + "|" + string.Join("|", pair);
            var done = LiveOf(db, uidS);
            foreach (var d in done)
                if (Js.IsString(d["key"]) && (string)d["key"] == key && Js.IsString(d["peer"]) && (string)d["peer"] == peer)
                    return new JObject { ["ok"] = true, ["id"] = d["id"].DeepClone(), ["over"] = Js.Truthy(Js.Get(d, "over")) ? d["over"].DeepClone() : new JArray(), ["extra"] = Js.Truthy(Js.Get(d, "extra")) ? d["extra"].DeepClone() : Js.N(0), ["again"] = true };
            var wait = Js.AsObj(Js.Get(P, pk));
            if (wait != null && Store.StrictEq(wait["uid"], uid))
            {
                if (TA.Key(wait["give"]) != TA.Key(give) || TA.Key(wait["get"]) != TA.Key(get)) return Fail("이미 다른 내용으로 반영을 보냈습니다. 잠시 뒤 다시 해 주세요.");
                return new JObject { ["ok"] = true, ["pending"] = true, ["id"] = wait["id"].DeepClone() };
            }
            if (wait == null)
            {
                int mine = 0;
                foreach (var pv in Js.Values(P)) if (Store.StrictEq(pv["uid"], uid)) mine++;
                if (mine >= 3) return Fail("상대 확인을 기다리는 실시간 거래가 너무 많습니다. 잠시 뒤 다시 해 주세요.");
                var e0 = Store.EscrowCheck(x, u, give);
                if (e0 != null) return Fail(e0);
                var id = "L" + JsMath.NumberToString(NextSeq(db));
                Store.EscrowTake(x, u, give, "거래(실시간) 맡김 #" + id);
                P[pk] = new JObject { ["id"] = id, ["uid"] = uid.DeepClone(), ["peer"] = peer, ["key"] = key, ["give"] = give, ["get"] = get, ["at"] = Js.N(x.Now()) };
                return new JObject { ["ok"] = true, ["pending"] = true, ["id"] = id };
            }
            // 상대가 먼저 와 있다: 서로 맞물리는지 본다
            var wid = Js.Str(wait["id"]);
            var tag = "#" + wid;
            Func<string, JObject> back = msg =>
            {
                P.Remove(pk);
                Store.EscrowGive(x, v, TA.Clean(x, wait["give"]), "거래(실시간) 돌려받음 " + tag, false);
                Notify(x, peer, "lost", "실시간 거래 " + tag + " — " + msg + " 맡긴 것을 돌려받았습니다.", null);
                return Fail(msg);
            };
            if (TA.Key(wait["give"]) != TA.Key(get) || TA.Key(wait["get"]) != TA.Key(give)) return back("두 기기가 본 거래 내용이 다릅니다.");
            var e = Store.EscrowCheck(x, u, give);
            if (e != null) return back(uidS + "님 쪽: " + e);
            P.Remove(pk);
            Store.EscrowTake(x, u, give, "거래(실시간) 내줌 " + tag);
            var r1 = Store.EscrowGive(x, u, get, "거래(실시간) 받음 " + tag, true);
            var r2 = Store.EscrowGive(x, v, (JObject)wait["get"], "거래(실시간) 받음 " + tag, true);
            Action<string, string, JToken, JToken, JObject> rec = (who, other, g1, g2, r) =>
            {
                var L = LiveOf(db, who);
                L.Add(new JObject { ["id"] = wid, ["key"] = key, ["at"] = Js.N(x.Now()), ["peer"] = other, ["give"] = g1.DeepClone(), ["get"] = g2.DeepClone(), ["over"] = r["over"].DeepClone(), ["extra"] = r["extra"].DeepClone() });
                var keep = Tr(x, "keepClosed");
                while (L.Count > keep) L.RemoveAt(0);
                Notify(x, who, "done", "실시간 거래 " + tag + " — " + other + "님과 맞바꿨습니다. 내줌: " + TA.Text(x, g1) + " / 받음: " + TA.Text(x, g2)
                    + (((JArray)r["over"]).Count > 0 ? " (최대 장수를 넘은 카드는 " + Store.FmtGold(Js.Num(r["extra"])) + "으로)" : ""), null);
            };
            rec(uidS, peer, give, get, r1);
            rec(peer, uidS, wait["give"], wait["get"], r2);
            return new JObject { ["ok"] = true, ["id"] = wid, ["over"] = r1["over"].DeepClone(), ["extra"] = r1["extra"].DeepClone() };
        }

        // 먼저 보낸 쪽이 기다리는 동안 서버가 묻는다: 끝났으면 그 결과, 아직이면 null
        public static JToken LiveResult(MetaCtx x, JToken uid, JToken peer, JToken key)
        {
            var box = Js.Get(Db(x)["live"], Js.Str(uid));
            if (Js.Truthy(box))
                foreach (var L in (JArray)box)
                    if (Store.StrictEq(L["key"], key) && Store.StrictEq(L["peer"], peer))
                        return new JObject { ["ok"] = true, ["id"] = L["id"].DeepClone(), ["over"] = Js.Truthy(Js.Get(L, "over")) ? L["over"].DeepClone() : new JArray(), ["extra"] = Js.Truthy(Js.Get(L, "extra")) ? L["extra"].DeepClone() : Js.N(0) };
            return JValue.CreateNull();
        }
    }
}
