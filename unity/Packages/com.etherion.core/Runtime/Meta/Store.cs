using System;
using System.Collections.Generic;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/store.js (기준 커밋 b7deed93) — 계정 · 컬렉션 · 덱 · 초안 · 카드 주기. 서버 문맥(server/rules.js)의 뜻 그대로:
    //   Store.data = x.Db, Store.user() = x.Cur, Store.save = 아무것도 안 함(서버가 저장), Date.now = x.Now().
    //   옮기지 않은 것: load · save · logout · guest(서버는 server.js guest()) · ensureOpen(OPEN_PLAY = false) · ChatNet(채팅 — 서버 기능).
    //   u 인자는 모험가 객체(JObject) 또는 null(= JS undefined → this.user()). 돌려주는 값 = JS 돌려준 값(C# null = undefined).
    public static partial class Store
    {
        // ---------- store.js 맨 위 함수 ----------

        // 신규 모험가의 보유 카드: 고른 단체의 기본 덱 + 그 단체의 다른 카드 1장씩(스페셜 · 레어 이상 빼고)
        public static JObject StarterCollection(MetaCtx x, string g)
        {
            var col = new JObject();
            OrderedMap<string, int> sd;
            if (g != null && x.D.STARTER_DECKS.TryGetValue(g, out sd)) foreach (var kv in sd) col[kv.Key] = Js.N(kv.Value);
            if (g != null) foreach (var c in x.MD.CardListJs) if (c.group == g && !c.special && !IsHighGrade(x, c))
            {
                double now = Js.Num0(col, c.id);
                col[c.id] = Js.N(Math.Min(CardFns.MaxCopiesOf(x.D, c), Math.Max(now, 1)));
            }
            return col;
        }

        // GRADES[gradeOf(c)].rank >= 3
        public static bool IsHighGrade(MetaCtx x, CardDef c)
        {
            GradeDef gd;
            return x.D.T.GRADES.TryGetValue(Grades.GradeOf(x.D, c), out gd) && gd.rank >= 3;
        }

        public static string StarterDeckName(MetaCtx x, string g)
        {
            var dl = Js.Get(x.MD.DataT("DECK_LISTS"), g);
            if (Js.Truthy(dl)) return Js.Str(Js.Get(dl, "name"));
            var gd = x.MD.Group(g);
            if (gd == null) throw new JsError("TypeError: Cannot read properties of undefined (reading 'name')");
            return gd.name + " 기본 덱";
        }

        public static bool IsCardId(MetaCtx x, JToken id) { return Js.IsString(id) && x.D.CARDS.ContainsKey((string)id); }

        // cleanCount(x): 정수 1 이상(9999까지)만, 아니면 0
        public static double CleanCount(JToken v)
        {
            var n = Math.Floor(Js.Num(v));
            return !double.IsNaN(n) && !double.IsInfinity(n) && n > 0 ? Math.Min(n, 9999) : 0;
        }

        public static JObject CleanCards(MetaCtx x, JToken m)
        {
            var o = new JObject();
            if (Js.IsObjectLike(m)) foreach (var id in KeysOf(m))
            {
                var k = CleanCount(Js.Get(m, id));
                if (k != 0 && x.D.CARDS.ContainsKey(id)) o[id] = Js.N(k);
            }
            return o;
        }

        // Object.keys(객체 또는 배열)
        internal static List<string> KeysOf(JToken m)
        {
            var o = m as JObject;
            if (o != null) return Js.Keys(o);
            var r = new List<string>();
            var a = m as JArray;
            if (a != null) for (int i = 0; i < a.Count; i++) r.Add(JsMath.NumberToString(i));
            return r;
        }

        // 받은 목록이 다듬은 것과 똑같은가 (m[id] === 0 || clean[id] === m[id])
        public static bool CardsExact(JToken m, JObject clean)
        {
            var o = m as JObject;
            if (o == null) return false;
            foreach (var id in Js.Keys(o))
            {
                var v = o[id];
                if (Js.IsNumber(v) && Js.NumOf(v) == 0) continue;
                if (Js.IsProtoName(id) && !clean.ContainsKey(id)) return false;   // clean[id]는 함수 — 어떤 값과도 같지 않다
                if (!StrictEq(Js.Get(clean, id), v)) return false;
            }
            return true;
        }

        // a === b (원시 값은 값, 객체는 같은 것)
        public static bool StrictEq(JToken a, JToken b)
        {
            if (Js.IsUndef(a) || Js.IsUndef(b)) return Js.IsUndef(a) && Js.IsUndef(b);
            if (Js.IsNumber(a) && Js.IsNumber(b)) return Js.NumOf(a) == Js.NumOf(b);
            if (a.Type != b.Type) return false;
            switch (a.Type)
            {
                case JTokenType.Null: return true;
                case JTokenType.Boolean:
                case JTokenType.String: return Equals(((JValue)a).Value, ((JValue)b).Value);
                default: return ReferenceEquals(a, b);
            }
        }

        public static JObject FreshDeck(MetaCtx x, string g)
        {
            var name = StarterDeckName(x, g);
            var cards = new JObject();
            OrderedMap<string, int> sd;
            if (x.D.STARTER_DECKS.TryGetValue(g, out sd)) foreach (var kv in sd) cards[kv.Key] = Js.N(kv.Value);
            return new JObject { ["name"] = name, ["cards"] = cards, ["savedAt"] = Js.N(x.Now()) };
        }

        // maxCopiesOf(id 또는 카드): 카드의 limit || RULES.maxCopies (모르는 id도 RULES.maxCopies)
        public static int MaxCopies(MetaCtx x, string id) { return CardFns.MaxCopiesOf(x.D, x.MD.Card(id)); }

        // countMap(m): 값의 합(JS + — 글이 섞이면 이어 붙임. 다듬은 목록만 넘긴다)
        public static double CountMap(JObject m)
        {
            double s = 0;
            if (m != null) foreach (var v in Js.Values(m)) s += Js.Num(v);
            return s;
        }

        // ---------- Store ----------

        static JObject U(MetaCtx x, JObject u) { return u ?? x.Cur; }

        public static bool IsAdmin(MetaCtx x, JObject u) { u = U(x, u); return u != null && Js.Truthy(u["admin"]); }
        public static bool IsGuest(MetaCtx x, JObject u) { u = U(x, u); return u != null && Js.Truthy(u["guest"]); }
        // 모든 카드를 가진 계정(관리자 · 필멸자)
        public static bool AllCards(MetaCtx x, JObject u) { u = U(x, u); return u != null && (Js.Truthy(u["admin"]) || Js.Truthy(u["guest"])); }

        // (id || "").trim() — 글이 아닌 참 값은 JS에서 TypeError
        static string TrimArg(JToken v)
        {
            if (!Js.Truthy(v)) return "";
            if (!Js.IsString(v)) throw new JsError("TypeError: (id || \"\").trim is not a function");
            return Js.TrimJs((string)v);
        }

        // x.length (글 · 배열만, 그 밖은 undefined → NaN)
        static double LengthOf(JToken v)
        {
            if (Js.IsString(v)) return ((string)v).Length;
            var a = v as JArray;
            return a != null ? a.Count : double.NaN;
        }

        static bool UserExists(MetaCtx x, string id) { return Js.HasTruthy(x.Users, id); }

        public static JToken Register(MetaCtx x, JToken idArg, JToken pw, JToken groupsArg)
        {
            var id = TrimArg(idArg);
            var groups = groupsArg as JArray ?? new JArray(groupsArg == null ? JValue.CreateUndefined() : groupsArg.DeepClone());
            int regMax = JsMath.ToInt32(Js.Num(x.MD.T("REG_MAX_FLAGS")));
            if (id.Length < 2 || id.Length > 16) return "이름은 2~16자로 정해 주세요.";
            if (id.ToLowerInvariant() == Js.Str(x.MD.T("ADMIN_ID")) || id == Js.Str(x.MD.T("GUEST_ID")) || id == Js.Str(x.MD.T("GUEST_OLD"))) return "이 이름은 쓸 수 없습니다.";
            if (UserExists(x, id)) return "이미 있는 이름입니다. 로그인해 주세요.";
            if (!Js.Truthy(pw) || LengthOf(pw) < 2) return "암호는 2자 이상으로 정해 주세요.";
            var uniq = new List<JToken>();
            for (int i = 0; i < groups.Count; i++)
            {
                int first = -1;
                for (int j = 0; j < groups.Count; j++) if (StrictEq(groups[j], groups[i])) { first = j; break; }
                if (first == i) uniq.Add(groups[i]);
            }
            if (uniq.Count == 0) return "깃발을 하나 이상 골라 주세요. (최대 " + regMax + "개까지 무료)";
            var gs = new List<string>();
            foreach (var g in uniq)
            {
                var k = Js.Str(g);
                if (x.MD.Group(k) == null) return "없는 깃발입니다. 다시 골라 주세요.";   // QUIRKS: 물려받은 이름(constructor …) 깃발은 C#에서 없는 깃발
                gs.Add(k);
            }
            if (gs.Count > regMax) return "깃발은 " + regMax + "개까지 고를 수 있습니다.";
            foreach (var f in x.D.T.FACTIONS)
            {
                int n = 0;
                foreach (var g in gs) if (x.MD.Group(g).faction == f.Key) n++;
                if (n > 1) return "한 진영에서는 깃발을 하나만 고를 수 있습니다.";
            }
            var collection = new JObject();
            var owned = new JObject();
            var decks = new JObject();
            foreach (var g in gs)
            {
                foreach (var p in StarterCollection(x, g).Properties()) collection[p.Name] = p.Value;
                owned[g] = true;
                decks[g] = FreshDeck(x, g);
            }
            x.Users[id] = new JObject
            {
                ["id"] = id, ["pw"] = pw.DeepClone(), ["admin"] = false, ["created"] = Js.N(x.Now()), ["group"] = gs[0],
                ["owned"] = owned, ["collection"] = collection, ["decks"] = decks,
                ["stats"] = new JObject { ["w"] = 0, ["l"] = 0 }, ["gold"] = x.MD.T("ECON")["startGold"].DeepClone(), ["deck50"] = 1
            };
            x.Db["session"] = id;
            return JValue.CreateNull();
        }

        public static JToken Login(MetaCtx x, JToken idArg, JToken pw)
        {
            var id = TrimArg(idArg);
            var adminId = Js.Str(x.MD.T("ADMIN_ID"));
            var adminPw = x.MD.T("ADMIN_PW");
            if (id.ToLowerInvariant() == adminId)
            {
                if (!StrictEq(pw, adminPw)) return "관리자 암호가 맞지 않습니다.";
                if (!UserExists(x, adminId))
                {
                    var decks = new JObject();
                    var owned = new JObject();
                    foreach (var g in x.MD.GroupIds) { decks[g] = FreshDeck(x, g); owned[g] = true; }
                    x.Users[adminId] = new JObject
                    {
                        ["id"] = adminId, ["pw"] = adminPw.DeepClone(), ["admin"] = true, ["created"] = Js.N(x.Now()), ["group"] = "B1",
                        ["owned"] = owned, ["collection"] = new JObject(), ["decks"] = decks, ["stats"] = new JObject { ["w"] = 0, ["l"] = 0 }, ["deck50"] = 1
                    };
                }
                x.Db["session"] = adminId;
                return JValue.CreateNull();
            }
            var u = Js.AsObj(Js.Get(x.Users, id));
            if (u == null && Js.IsProtoName(id))
            {
                // 물려받은 이름: u = 함수(참), u.guest · u.pw는 undefined (QUIRKS 메타 절)
                if (!Js.IsUndef(pw)) return "암호가 맞지 않습니다.";
                x.Db["session"] = id;
                return JValue.CreateNull();
            }
            if (u == null || Js.Truthy(u["guest"])) return "등록되지 않은 이름입니다. '새 모험가'로 등록해 주세요.";
            if (!StrictEq(Js.Get(u, "pw"), pw)) return "암호가 맞지 않습니다.";
            x.Db["session"] = id;
            return JValue.CreateNull();
        }

        // 컬렉션: 관리자 · 필멸자는 모든 카드를 최대 장수만큼 가진다
        public static double OwnedCount(MetaCtx x, JObject u, string cardId)
        {
            int max = MaxCopies(x, cardId);
            if (AllCards(x, u)) return max;
            return Math.Min(max, ColNum(u, cardId));
        }

        // u.collection[id] || 0 (수로)
        internal static double ColNum(JObject u, string id)
        {
            var col = Js.Get(u, "collection");
            if (Js.IsProtoName(id) && col is JObject && !((JObject)col).ContainsKey(id)) return double.NaN;   // 함수 → 수로 NaN
            return Js.Num0(col, id);
        }

        public static bool OwnsGroup(MetaCtx x, JObject u, string g) { return AllCards(x, u) || Js.HasTruthy(Js.Get(u, "owned"), g); }

        public static JToken Deck(MetaCtx x, JObject u, string g)
        {
            var decks = (JObject)u["decks"];
            if (!Js.Truthy(Js.Get(decks, g)) && OwnsGroup(x, u, g)) decks[g] = FreshDeck(x, g);
            return Js.Get(decks, g);
        }

        public static JObject Starter(MetaCtx x, string g) { return FreshDeck(x, g); }

        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static JObject Ok() { return new JObject { ["ok"] = true }; }

        // 덱 검증: 저장 가능한 덱인지 → { ok } | { ok: false, msg }
        public static JObject ValidateDeck(MetaCtx x, JObject u, JToken fArg, JToken cardsArg)
        {
            var f = Js.Str(fArg);
            if (Js.IsUndef(fArg) || x.MD.Group(f) == null) return Fail("없는 깃발입니다.");
            var cc = CleanCards(x, cardsArg);
            if (!CardsExact(cardsArg, cc)) return Fail("덱의 카드 장수가 올바르지 않습니다.");
            var cards = cc;
            var n = CountMap(cards);
            int size = x.D.RULES.deckSize;
            if (n < size) return Fail("카드가 부족합니다. (" + JsMath.NumberToString(n) + " / " + size + "장)");
            if (n > size) return Fail("카드가 너무 많습니다. (" + JsMath.NumberToString(n) + " / " + size + "장)");
            foreach (var id in Js.Keys(cards))
            {
                var c = x.MD.Card(id);
                if (c != null && c.retired) return Fail("레거시 카드는 덱에 넣을 수 없습니다: " + c.name);
                if (c == null || !(c.group == f && !c.retired)) return Fail("다른 단체의 카드는 넣을 수 없습니다. 덱은 한 단체의 카드로만 만듭니다.");
                var k = Js.NumOf(cards[id]);
                int max = CardFns.MaxCopiesOf(x.D, c);
                if (k > max) return Fail("같은 카드는 " + max + "장까지입니다: " + c.name);
                if (k > OwnedCount(x, u, id)) return Fail("보유하지 않은 카드가 있습니다: " + c.name);
            }
            if (UniqueKinds(x, cards).Count > x.D.T.UNIQUE_DECK_MAX) return Fail("유니크는 덱에 " + x.D.T.UNIQUE_DECK_MAX + "종까지 넣을 수 있습니다.");
            return Ok();
        }

        // uniqueKinds(cards): (cards[id] || 0) > 0 이고 유니크인 id
        public static List<string> UniqueKinds(MetaCtx x, JObject cards)
        {
            var r = new List<string>();
            foreach (var id in Js.Keys(cards)) if (Js.Num0(cards, id) > 0 && CardFns.IsUniqueCard(x.D, id)) r.Add(id);
            return r;
        }

        // uniqueBlock(cards, id): 넘으면 까닭 글, 아니면 null
        public static string UniqueBlock(MetaCtx x, JObject cards, string id)
        {
            int max = x.D.T.UNIQUE_DECK_MAX;
            if (!CardFns.IsUniqueCard(x.D, id) || (cards != null && Js.Num(Js.Get(cards, id)) > 0)) return null;
            return UniqueKinds(x, cards).Count >= max ? "유니크는 덱에 " + max + "종까지 넣을 수 있습니다." : null;
        }

        public static JObject SaveDeck(MetaCtx x, JObject u, JToken fArg, JToken cards, JToken name)
        {
            var v = ValidateDeck(x, u, fArg, cards);
            if (!Js.Truthy(v["ok"])) return v;
            var f = Js.Str(fArg);
            var clean = CleanCards(x, cards);
            var nm = Js.TrimJs(Js.Str(Js.Truthy(name) ? name : (JToken)""));
            if (nm.Length > 40) nm = nm.Substring(0, 40);
            if (nm.Length == 0) nm = x.MD.Group(f).name + " 덱";
            ((JObject)u["decks"])[f] = new JObject { ["name"] = nm, ["cards"] = clean, ["savedAt"] = Js.N(x.Now()) };
            var drafts = Js.AsObj(Js.Get(u, "drafts"));
            if (Js.Truthy(Js.Get(u, "drafts")) && drafts != null) drafts.Remove(f);
            return Ok();
        }

        public static JToken Draft(MetaCtx x, JObject u, string g)
        {
            var d = Js.Get(Js.Get(u, "drafts"), g);
            return Js.Truthy(Js.Get(u, "drafts")) && Js.Truthy(d) ? d : JValue.CreateNull();
        }

        // 정렬한 [열쇠, 값] 목록의 JSON 글 (setDraft의 같음 비교)
        static string SortedPairs(JObject m, bool onlyPositive)
        {
            var keys = new List<string>();
            foreach (var k in Js.Keys(m)) if (!onlyPositive || Js.Num(m[k]) > 0) keys.Add(k);
            JsSort.Stable(keys, string.CompareOrdinal);
            var a = new JArray();
            foreach (var k in keys) a.Add(new JArray(k, m[k].DeepClone()));
            return JsJson.Stringify(a);
        }

        public static void SetDraft(MetaCtx x, JObject u, JToken gArg, JToken cards, JToken name)
        {
            var g = Js.Str(gArg);
            if (Js.IsUndef(gArg) || x.MD.Group(g) == null || !OwnsGroup(x, u, g)) return;
            var d = Deck(x, u, g);
            var clean = CleanCards(x, cards);
            var nm = Js.Str(Js.Truthy(name) ? name : (JToken)"");
            if (nm.Length > 40) nm = nm.Substring(0, 40);
            var dName = Js.Truthy(Js.Get(d, "name")) ? Js.Str(Js.Get(d, "name")) : "";
            bool same = nm == dName && SortedPairs(clean, false) == SortedPairs((JObject)Js.Get(d, "cards"), true);
            if (!Js.Truthy(Js.Get(u, "drafts"))) u["drafts"] = new JObject();
            var drafts = (JObject)u["drafts"];
            if (same) drafts.Remove(g);
            else drafts[g] = new JObject { ["cards"] = clean, ["name"] = nm, ["at"] = Js.N(x.Now()) };
        }

        public static void ClearDraft(MetaCtx x, JObject u, JToken gArg)
        {
            var g = Js.Str(gArg);
            var drafts = Js.AsObj(Js.Get(u, "drafts"));
            if (Js.Truthy(Js.Get(u, "drafts")) && drafts != null && Js.Truthy(Js.Get(drafts, g))) drafts.Remove(g);
        }

        // 산 카드를 그 단체의 덱 초안에 넣는다 → { g, added, why }
        public static JObject DraftAdd(MetaCtx x, JObject u, JToken idArg, JToken nArg)
        {
            if (!IsCardId(x, idArg)) return new JObject { ["added"] = 0, ["why"] = "none" };
            var id = (string)idArg;
            var c = x.MD.Card(id);
            var n = CleanCount(nArg);
            if (n == 0) n = 1;
            var g = c.group;
            if (x.MD.Group(g) == null || !OwnsGroup(x, u, g)) return new JObject { ["g"] = g, ["added"] = 0, ["why"] = "group" };
            var cur = Draft(x, u, g);
            if (!Js.Truthy(cur)) cur = Deck(x, u, g);
            var cards = new JObject();
            foreach (var p in ((JObject)cur["cards"]).Properties()) cards[p.Name] = p.Value.DeepClone();
            var inDeck = Js.Num0(cards, id);
            var room = x.D.RULES.deckSize - CountMap(cards);
            var cap = Math.Min(CardFns.MaxCopiesOf(x.D, c), OwnedCount(x, u, id)) - inDeck;
            if (UniqueBlock(x, cards, id) != null) return new JObject { ["g"] = g, ["added"] = 0, ["why"] = "unique" };
            var add = Math.Max(0, Math.Min(n, Math.Min(room, cap)));
            if (add != 0) { cards[id] = Js.N(inDeck + add); SetDraft(x, u, g, cards, Js.Get(cur, "name") ?? JValue.CreateUndefined()); }
            return new JObject { ["g"] = g, ["added"] = Js.N(add), ["why"] = add != 0 ? "" : room <= 0 ? "full" : "copies" };
        }

        public static bool DeckPlayable(MetaCtx x, JObject u, string f)
        {
            var d = Js.Get(Js.Get(u, "decks"), f);
            return Js.Truthy(d) && OwnsGroup(x, u, f) && Js.Truthy(ValidateDeck(x, u, f, Js.Get(d, "cards"))["ok"]);
        }

        public static bool GrantCard(MetaCtx x, JObject u, JToken cardIdArg)
        {
            if (AllCards(x, u)) return false;
            var cardId = Js.Str(cardIdArg);
            var col = (JObject)u["collection"];
            var now = Js.Num0(col, cardId);
            if (now >= MaxCopies(x, cardId)) return false;
            col[cardId] = Js.N(now + 1);
            return true;
        }

        public static void GrantGroup(MetaCtx x, JObject u, JToken gArg)
        {
            var g = Js.Str(gArg);
            var owned = (JObject)u["owned"];
            if (Js.HasTruthy(owned, g)) return;
            owned[g] = true;
            var extra = StarterCollection(x, g);
            var col = (JObject)u["collection"];
            foreach (var k in Js.Keys(extra)) col[k] = Js.N(Math.Max(Js.Num0(col, k), Js.NumOf(extra[k])));
            ((JObject)u["decks"])[g] = FreshDeck(x, g);
        }

        public static void RevokeGroup(MetaCtx x, JObject u, JToken gArg)
        {
            if (StrictEq(Js.Get(u, "group"), gArg)) return;
            ((JObject)u["owned"]).Remove(Js.Str(gArg));
        }

        // 관리자 보관소 "모든 카드 지급": 보유한 단체의 모든 카드를 최대 장수만큼 (CARD_LIST 차례 — JS 전체 차례)
        public static void GrantAllCards(MetaCtx x, JObject u)
        {
            var owned = Js.Get(u, "owned");
            var col = (JObject)u["collection"];
            foreach (var c in x.MD.CardListJs) if (Js.Truthy(Js.Get(owned, c.group))) col[c.id] = CardFns.MaxCopiesOf(x.D, c);
        }
    }
}
