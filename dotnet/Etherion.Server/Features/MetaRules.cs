using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // 서버가 부르는 메타 규칙(js/store.js · economy.js · quests.js · trade.js · level.js) — 꼭 부르는 것만.
    //   Node server.js는 규칙 문맥의 Store · TradeLocal · R.ctx를 바로 불렀다. C#은 이 인터페이스 뒤에서 부르고,
    //   진짜 구현은 Core Meta(unity/Packages/com.etherion.core/Runtime/Meta — 다른 일꾼이 옮기는 중)가 맡는다.
    //   모두 Node의 Store.data = 맨 위 db 하나를 본다(S1). 고치면 save(= markDirty)를 부른다(Store.save).
    public interface IMetaRules
    {
        // Store.register(id, pw, groups): 새 모험가를 db.users[id]에 만들고 null, 아니면 오류 글
        string Register(string id, string pw, JToken groups);
        // Store.login(id, pw): 서버는 관리자 계정 만들기(R.ADMIN_ID · R.ADMIN_PW)에만 부른다
        string Login(string id, string pw);
        // R.ctx.inviteParse(s) → { from, group } 또는 null
        JObject InviteParse(string s);
        // Store.inviteApply(u, inv) → { ok, from, group, days } · { ok: false, msg } · { ok: false }
        JObject InviteApply(JObject u, JObject inv);
        // Store.shopCfg() — db.shop을 (없으면 만들어) 돌려준다
        JObject ShopCfg();
        // Store.refundAllRetiredUpgrades() — 켤 때 한 번, 돌려준 장수
        int RefundAllRetiredUpgrades();
        // TradeLocal.held(uid).held → { cards, shards }
        JObject Held(string uid);
        // Store.addGold(u, n, why) · Store.gold(u) — 결제 장부(billing)가 준 것 · 거둔 것
        void AddGold(JObject u, double n, string why);
        double Gold(JObject u);
        // LEVEL.of(xp) — 방 · 대기실이 보이는 레벨
        int LevelOf(double xp);
        // Store.ownsGroup(u, g) · Store.deckPlayable(u, g) · Store.deck(u, g) — 방(rooms.js flagOf · startSrv)
        bool OwnsGroup(JObject u, string g);
        bool DeckPlayable(JObject u, string g);
        JObject Deck(JObject u, string g);
        // R.ctx.trialDeckOf(u) — 친구 초대 체험 덱(u.trial) 또는 null
        JObject TrialDeckOf(JObject u);
        // Store.matchSrvEnd(u0, u1, { winner, turns, broken, kills, decks, id }) — 서버가 갖는 판이 끝났을 때(server.js 533–538 onEnd). 모험가가 없으면 null
        void MatchSrvEnd(JObject u0, JObject u1, JObject r);
        // 서버 봇(server/bots/index.js): starterCollection(g) · R.freshDeck(g) · Store.saveDeck(u, g, cards, name) → { ok } · { ok: false, msg } ·
        //   Store.matchStart(u, { mode: "online", group }) — 사람 기기가 판을 시작할 때 하는 일(보상 · 전적이 맞물리게)
        JObject StarterCollection(string g);
        JObject FreshDeck(string g);
        JObject SaveDeck(JObject u, string g, JObject cards, string name);
        void MatchStart(JObject u, JObject info);
    }

    // ※ 임시 구현 — Core Meta(Store · Economy · Trade · Level · Quests)가 들어오면 이것을 지우고 그 구현으로 바꾼다.
    //   계정 시험에 필요한 만큼만 js/store.js를 그대로 옮겼다:
    //   - Register · Login: js/store.js 64–100 그대로 (starterCollection · freshDeck 포함)
    //   - ShopCfg: economy.js 154–159 그대로 (known = JS CARD_LIST 차례 = meta.json cards 차례에서 활성 카드)
    //   - InviteParse: quests.js 374–383 그대로 / InviteApply: 덱 검사(deckPlayable)를 "저장한 덱 · 깃발 보유"로 줄임
    //   - LevelOf: level.js LEVEL.of (meta.json LEVEL.table)
    //   - RefundAllRetiredUpgrades: 0(아무 일 안 함) · Held: sweep 없이 열린 거래만 셈 · AddGold: 지갑만(경험치 · 기록 없음)
    //   - MatchSrvEnd: 아무 일 안 함(부른 수만 셈) — 서버 판(Task 17)의 끝 자리만
    //   - OwnsGroup · Deck · DeckPlayable(validateDeck): store.js 122–145 · 185–188 그대로 · TrialDeckOf: quests.js 385 그대로
    public sealed class TempMetaRules : IMetaRules
    {
        public const string AdminId = "admin", AdminPw = "etherion", GuestId = "필멸자", GuestOld = "손님";

        readonly GameData _d;
        readonly Func<JObject> _db;
        readonly Action _save;
        readonly IClock _clock;

        public TempMetaRules(GameData d, Func<JObject> db, Action save, IClock clock) { _d = d; _db = db; _save = save; _clock = clock; }

        JObject Db { get { return _db(); } }
        JObject Users
        {
            get
            {
                var u = Db["users"] as JObject;
                if (u == null) { u = new JObject(); Db["users"] = u; }
                return u;
            }
        }
        long Now { get { return _clock.NowMs; } }
        JObject Tables { get { return _d.Meta.Tables; } }

        // JS `obj[key]`가 Object.prototype에서 참을 찾는 이름 (this.data.users[id]가 이 이름이면 "있음"으로 본다)
        public static readonly HashSet<string> ProtoNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "constructor", "__proto__", "__defineGetter__", "__defineSetter__", "__lookupGetter__", "__lookupSetter__",
            "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable", "toLocaleString", "toString", "valueOf"
        };

        static bool Own(JObject o, string k) { return JsValue.Own(o, k); }
        bool UserTruthy(string id) { return Own(Users, id) ? JsValue.Truthy(Users[id]) : ProtoNames.Contains(id); }

        GroupDef Group(JToken g)
        {
            if (g == null || g.Type != JTokenType.String) return null;
            GroupDef r; return _d.T.GROUPS.TryGetValue((string)g, out r) ? r : null;
        }

        int MaxCopies(CardDef c) { return CardFns.MaxCopiesOf(_d, c); }

        // store.js 23 isHighGrade: GRADES[gradeOf(c)].rank >= 3
        bool IsHighGrade(CardDef c)
        {
            var m = _d.Meta.Card(c.id);
            string g = m != null ? m.grade : Etherion.Core.Ai.Grades.GradeOf(_d, c);
            GradeDef gd; return _d.T.GRADES.TryGetValue(g, out gd) && gd.rank >= 3;
        }

        // store.js 16–21 starterCollection(g)
        public JObject StarterCollection(string g)
        {
            var col = new JObject();
            foreach (var kv in _d.STARTER_DECKS[g]) col[kv.Key] = kv.Value;
            foreach (var c in CardFns.CardsOfGroup(_d, g))
            {
                if (c.special || IsHighGrade(c)) continue;
                int now = col[c.id] == null ? 0 : (int)JsValue.Num(col[c.id]);
                col[c.id] = Math.Min(MaxCopies(c), Math.Max(now, 1));
            }
            return col;
        }

        // store.js 24 starterDeckName · 37 freshDeck
        string StarterDeckName(string g)
        {
            var dl = _d.Meta.Data["DECK_LISTS"] as JObject;
            if (dl != null && dl[g] is JObject d && d["name"] != null) return JsValue.Str(d["name"]);
            return _d.T.GROUPS[g].name + " 기본 덱";
        }

        public JObject FreshDeck(string g)
        {
            var cards = new JObject();
            foreach (var kv in _d.STARTER_DECKS[g]) cards[kv.Key] = kv.Value;
            return new JObject { ["name"] = StarterDeckName(g), ["cards"] = cards, ["savedAt"] = Now };
        }

        // store.js 64–88 register
        public string Register(string id, string pw, JToken groups)
        {
            id = JsValue.Trim(id ?? "");
            var gs = new List<JToken>();
            if (groups is JArray arr) foreach (var x in arr) gs.Add(x); else gs.Add(groups);
            int maxFlags = (int)JsValue.Num(Tables["REG_MAX_FLAGS"]);
            if (id.Length < 2 || id.Length > 16) return "이름은 2~16자로 정해 주세요.";
            if (Etherion.Server.Crypto.EmailCrypto.JsLower(id) == AdminId || id == GuestId || id == GuestOld) return "이 이름은 쓸 수 없습니다.";
            if (UserTruthy(id)) return "이미 있는 이름입니다. 로그인해 주세요.";
            if (string.IsNullOrEmpty(pw) || pw.Length < 2) return "암호는 2자 이상으로 정해 주세요.";
            // groups.filter((g, i) => groups.indexOf(g) === i) — indexOf는 ===
            var uniq = new List<JToken>();
            for (int i = 0; i < gs.Count; i++)
            {
                int first = gs.FindIndex(x => StrictEq(x, gs[i]));
                if (first == i) uniq.Add(gs[i]);
            }
            if (uniq.Count == 0) return "깃발을 하나 이상 골라 주세요. (최대 " + maxFlags + "개까지 무료)";
            foreach (var g in uniq) if (Group(g) == null) return "없는 깃발입니다. 다시 골라 주세요.";
            if (uniq.Count > maxFlags) return "깃발은 " + maxFlags + "개까지 고를 수 있습니다.";
            foreach (var f in _d.T.FACTIONS)
            {
                int n = 0;
                foreach (var g in uniq) if (Group(g).faction == f.Key) n++;
                if (n > 1) return "한 진영에서는 깃발을 하나만 고를 수 있습니다.";
            }
            var collection = new JObject(); var owned = new JObject(); var decks = new JObject();
            foreach (var gt in uniq)
            {
                string g = (string)gt;
                foreach (var p in StarterCollection(g).Properties()) collection[p.Name] = p.Value;
                owned[g] = true;
                decks[g] = FreshDeck(g);
            }
            var econ = (JObject)Tables["ECON"];
            Users[id] = new JObject
            {
                ["id"] = id, ["pw"] = pw, ["admin"] = false, ["created"] = Now, ["group"] = (string)uniq[0],
                ["owned"] = owned, ["collection"] = collection, ["decks"] = decks,
                ["stats"] = new JObject { ["w"] = 0, ["l"] = 0 }, ["gold"] = econ["startGold"].DeepClone(), ["deck50"] = 1
            };
            Db["session"] = id;
            _save();
            return null;
        }

        // store.js 89–102 login
        public string Login(string id, string pw)
        {
            id = JsValue.Trim(id ?? "");
            if (Etherion.Server.Crypto.EmailCrypto.JsLower(id) == AdminId)
            {
                if (pw != AdminPw) return "관리자 암호가 맞지 않습니다.";
                if (!UserTruthy(AdminId))
                {
                    var decks = new JObject(); var owned = new JObject();
                    foreach (var g in _d.T.GROUPS) { decks[g.Key] = FreshDeck(g.Key); owned[g.Key] = true; }
                    Users[AdminId] = new JObject
                    {
                        ["id"] = AdminId, ["pw"] = AdminPw, ["admin"] = true, ["created"] = Now, ["group"] = "B1", ["owned"] = owned,
                        ["collection"] = new JObject(), ["decks"] = decks, ["stats"] = new JObject { ["w"] = 0, ["l"] = 0 }, ["deck50"] = 1
                    };
                }
                Db["session"] = AdminId; _save(); return null;
            }
            var u = Own(Users, id) ? Users[id] as JObject : null;
            if (u == null || JsValue.Truthy(u["guest"])) return "등록되지 않은 이름입니다. '새 모험가'로 등록해 주세요.";
            if (!StrictEq(u["pw"], pw == null ? null : new JValue(pw))) return "암호가 맞지 않습니다.";
            Db["session"] = id; _save(); return null;
        }

        static bool StrictEq(JToken a, JToken b)
        {
            bool an = a == null || a.Type == JTokenType.Undefined, bn = b == null || b.Type == JTokenType.Undefined;
            if (an || bn) return an && bn;
            if (a.Type == JTokenType.Null || b.Type == JTokenType.Null) return a.Type == b.Type;
            if (a is JValue va && b is JValue vb)
            {
                bool na = a.Type == JTokenType.Integer || a.Type == JTokenType.Float, nb = b.Type == JTokenType.Integer || b.Type == JTokenType.Float;
                if (na && nb) return JsJson.NumberOf(va) == JsJson.NumberOf(vb);
                if (a.Type != b.Type) return false;
                return Equals(va.Value, vb.Value);
            }
            return ReferenceEquals(a, b);
        }

        // quests.js 374–383 inviteParse
        static string JsUpper(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var r in s.EnumerateRunes()) sb.Append(r.Value == 0xDF ? "SS" : System.Text.Rune.ToUpperInvariant(r).ToString());
            return sb.ToString();
        }

        public JObject InviteParse(string s)
        {
            s = JsValue.Trim(s ?? ""); if (s.Length == 0) return null;
            var m = System.Text.RegularExpressions.Regex.Match(s, "[?&]invite=([^&#\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff]+)");
            if (m.Success)
            {
                try { s = JsUri.DecodeURIComponent(m.Groups[1].Value); } catch (FormatException) { return null; }
            }
            s = System.Text.RegularExpressions.Regex.Replace(s, "^INV:", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            int k = Math.Max(s.LastIndexOf(':'), s.LastIndexOf('.'));
            if (k < 1) return null;
            string from = JsValue.Trim(s.Substring(0, k)), group = JsUpper(JsValue.Trim(s.Substring(k + 1)));
            return from.Length > 0 && _d.T.GROUPS.ContainsKey(group) ? new JObject { ["from"] = from, ["group"] = group } : null;
        }

        // quests.js 388–398 inviteApply (덱 검사는 줄임 — 위 머리글)
        public JObject InviteApply(JObject u, JObject inv)
        {
            if (u == null || JsValue.Truthy(u["guest"]) || JsValue.Truthy(u["admin"]) || inv == null) return new JObject { ["ok"] = false };
            string fromId = JsValue.Str(inv["from"]), g = JsValue.Str(inv["group"]);
            var f = Own(Users, fromId) ? Users[fromId] as JObject : null;
            if (f == null || JsValue.Truthy(f["guest"]) || JsValue.Truthy(f["admin"]) || JsValue.Str(f["id"]) == JsValue.Str(u["id"])) return new JObject { ["ok"] = false, ["msg"] = "초대한 모험가를 찾지 못했습니다." };
            var d = (f["decks"] as JObject)?[g] as JObject;
            bool owns = JsValue.Truthy(f["admin"]) || JsValue.Truthy(f["guest"]) || JsValue.Truthy((f["owned"] as JObject)?[g]);
            if (d == null || !owns || !(d["cards"] is JObject)) return new JObject { ["ok"] = false, ["msg"] = "초대한 모험가의 그 깃발 덱이 저장되어 있지 않습니다." };
            var cards = new JObject();
            foreach (var p in JsJson.KeyOrder((JObject)d["cards"]))
            {
                double n = Math.Floor(JsValue.Num(p.Value));
                if (!double.IsNaN(n) && !double.IsInfinity(n) && n > 0 && _d.CARDS.ContainsKey(p.Name)) cards[p.Name] = Math.Min(n, 9999);
            }
            int days = (int)JsValue.Num(Tables["TRIAL"]["days"]);
            string name = JsValue.Truthy(d["name"]) ? JsValue.Str(d["name"]) : _d.T.GROUPS[g].name;
            u["trial"] = new JObject { ["from"] = f["id"].DeepClone(), ["group"] = g, ["name"] = name.Length > 40 ? name.Substring(0, 40) : name, ["cards"] = cards, ["until"] = Now + days * 86400000L };
            u["invitedBy"] = f["id"].DeepClone();
            _save();
            return new JObject { ["ok"] = true, ["from"] = f["id"].DeepClone(), ["group"] = g, ["days"] = days };
        }

        // economy.js 154–159 shopCfg
        public JObject ShopCfg()
        {
            var s = Db["shop"] as JObject;
            if (s == null || !JsValue.Truthy(Db["shop"])) { s = new JObject(); Db["shop"] = s; }
            if (!JsValue.Truthy(s["c"])) s["c"] = new JObject();
            if (!JsValue.Truthy(s["known"]))
            {
                var known = new JArray();
                foreach (var kv in _d.Meta.Cards)
                {
                    CardDef c;
                    if (_d.CARDS.TryGetValue(kv.Key, out c) && c.active && string.IsNullOrEmpty(c.@base)) known.Add(kv.Key);
                }
                s["known"] = known;
            }
            return s;
        }

        public int RefundAllRetiredUpgrades() { return 0; }

        // trade.js 241–250 held (sweep 없이)
        public JObject Held(string uid)
        {
            var cards = new JObject(); double shards = 0;
            var listings = (Db["trade"] as JObject)?["listings"] as JObject;
            void Add(JToken a)
            {
                if (a["cards"] is JObject cs) foreach (var p in JsJson.KeyOrder(cs)) cards[p.Name] = (cards[p.Name] == null ? 0 : JsValue.Num(cards[p.Name])) + JsValue.Num(p.Value);
                shards += JsValue.Num(a["shards"]);
            }
            if (listings != null)
                foreach (var p in JsJson.KeyOrder(listings))
                {
                    var L = p.Value as JObject; if (L == null || JsValue.Str(L["state"]) != "open") continue;
                    if (JsValue.Str(L["owner"]) == uid && L["give"] is JObject give) Add(give);
                    if (L["offers"] is JArray offers) foreach (var o in offers) if (o is JObject oo && JsValue.Str(oo["by"]) == uid && JsValue.Str(oo["state"]) == "open") Add(oo);
                }
            return new JObject { ["cards"] = cards, ["shards"] = JsValue.NumToken(shards) };
        }

        public double Gold(JObject u)
        {
            if (u["gold"] == null || u["gold"].Type == JTokenType.Null) u["gold"] = Tables["ECON"]["startGold"].DeepClone();
            return JsValue.Num(u["gold"]);
        }

        public void AddGold(JObject u, double n, string why)
        {
            u["gold"] = JsValue.NumToken(Gold(u) + n);
            _save();
        }

        // store.js 59 allCards · 121 ownedCount · 122 ownsGroup
        static bool AllCards(JObject u) { return u != null && (JsValue.Truthy(u["admin"]) || JsValue.Truthy(u["guest"])); }

        public bool OwnsGroup(JObject u, string g)
        {
            if (AllCards(u)) return true;
            var owned = u["owned"];
            if (owned == null || owned.Type == JTokenType.Null || owned.Type == JTokenType.Undefined) throw new InvalidOperationException("u.owned is undefined");   // JS TypeError
            return owned is JObject o && Own(o, g) && JsValue.Truthy(o[g]);
        }

        int OwnedCount(JObject u, CardDef c)
        {
            if (AllCards(u)) return MaxCopies(c);
            var col = u["collection"] as JObject;
            double have = col != null && Own(col, c.id) && JsValue.Truthy(col[c.id]) ? JsValue.Num(col[c.id]) : 0;
            return (int)Math.Min(MaxCopies(c), have);
        }

        static JObject Decks(JObject u)
        {
            var d = u["decks"];
            if (d == null || d.Type == JTokenType.Null || d.Type == JTokenType.Undefined) throw new InvalidOperationException("u.decks is undefined");   // JS TypeError
            return d as JObject;
        }

        // store.js 123–126 deck(u, g): 없고 깃발이 있으면 기본 덱을 만들어 넣는다
        public JObject Deck(JObject u, string g)
        {
            var decks = Decks(u);
            if (decks == null) return null;
            if (!(Own(decks, g) && JsValue.Truthy(decks[g])) && OwnsGroup(u, g)) decks[g] = FreshDeck(g);
            return Own(decks, g) ? decks[g] as JObject : null;
        }

        // store.js 33–40 cleanCount · cleanCards · cardsExact
        static double CleanCount(JToken x)
        {
            double d = Math.Floor(JsValue.Num(x));
            return !double.IsNaN(d) && !double.IsInfinity(d) && d > 0 ? Math.Min(d, 9999) : 0;
        }

        OrderedMap<string, int> CleanCards(JToken m)
        {
            var o = new OrderedMap<string, int>();
            if (m is JObject mo) foreach (var p in JsJson.KeyOrder(mo)) { double k = CleanCount(p.Value); if (k > 0 && _d.CARDS.ContainsKey(p.Name)) o[p.Name] = (int)k; }
            return o;
        }

        static bool CardsExact(JToken m, OrderedMap<string, int> clean)
        {
            if (!(m is JObject mo)) return false;
            foreach (var p in mo.Properties())
            {
                bool num = p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float;
                if (num && JsJson.NumberOf((JValue)p.Value) == 0) continue;
                int c;
                if (!num || !clean.TryGetValue(p.Name, out c) || JsJson.NumberOf((JValue)p.Value) != c) return false;
            }
            return true;
        }

        // store.js 130–145 validateDeck(u, f, cards) → null(된다) 또는 까닭 글
        public string ValidateDeck(JObject u, string f, JToken cards)
        {
            if (!_d.T.GROUPS.ContainsKey(f)) return "없는 깃발입니다.";
            var cc = CleanCards(cards);
            if (!CardsExact(cards, cc)) return "덱의 카드 장수가 올바르지 않습니다.";
            int n = 0; foreach (var kv in cc) n += kv.Value;
            int size = _d.RULES.deckSize;
            if (n < size) return "카드가 부족합니다. (" + n + " / " + size + "장)";
            if (n > size) return "카드가 너무 많습니다. (" + n + " / " + size + "장)";
            foreach (var kv in cc)
            {
                var c = _d.CARDS[kv.Key];
                if (c.retired) return "레거시 카드는 덱에 넣을 수 없습니다: " + c.name;
                if (c.group != f) return "다른 단체의 카드는 넣을 수 없습니다. 덱은 한 단체의 카드로만 만듭니다.";
                if (kv.Value > MaxCopies(c)) return "같은 카드는 " + MaxCopies(c) + "장까지입니다: " + c.name;
                if (kv.Value > OwnedCount(u, c)) return "보유하지 않은 카드가 있습니다: " + c.name;
            }
            if (CardFns.UniqueKinds(_d, cc).Count > _d.T.UNIQUE_DECK_MAX) return "유니크는 덱에 " + _d.T.UNIQUE_DECK_MAX + "종까지 넣을 수 있습니다.";
            return null;
        }

        // store.js 185–188 deckPlayable(u, f)
        public bool DeckPlayable(JObject u, string g)
        {
            var decks = Decks(u);
            var d = decks != null && Own(decks, g) ? decks[g] : null;
            if (!JsValue.Truthy(d) || !OwnsGroup(u, g)) return false;
            return ValidateDeck(u, g, d["cards"]) == null;
        }

        // quests.js 385 trialDeckOf(u): T && T.cards && GROUPS[T.group] && Date.now() < T.until ? T : null
        public JObject TrialDeckOf(JObject u)
        {
            var T = u == null ? null : u["trial"] as JObject;
            if (T == null || !JsValue.Truthy(T["cards"])) return null;
            var g = T["group"];
            if (g == null || g.Type != JTokenType.String || !_d.T.GROUPS.ContainsKey((string)g)) return null;
            return Now < JsValue.Num(T["until"]) ? T : null;
        }

        // ※ 임시: 판 끝 보상 · 전적 · 등급(store.js matchSrvEnd)은 Core Meta가 들어오면 그것으로. 지금은 몇 번 불렀는지만 센다(시험이 본다)
        public int MatchSrvEnds;
        public (JObject u0, JObject u1, JObject r) LastMatchSrvEnd;
        public void MatchSrvEnd(JObject u0, JObject u1, JObject r) { MatchSrvEnds++; LastMatchSrvEnd = (u0, u1, r); }

        // store.js 148–156 saveDeck
        public JObject SaveDeck(JObject u, string g, JObject cards, string name)
        {
            string why = ValidateDeck(u, g, cards);
            if (why != null) return new JObject { ["ok"] = false, ["msg"] = why };
            var clean = new JObject(); foreach (var kv in CleanCards(cards)) clean[kv.Key] = kv.Value;
            string nm = JsValue.Trim(name ?? ""); if (nm.Length > 40) nm = nm.Substring(0, 40);
            Decks(u)[g] = new JObject { ["name"] = nm.Length > 0 ? nm : _d.T.GROUPS[g].name + " 덱", ["cards"] = clean, ["savedAt"] = Now };
            if (u["drafts"] is JObject dr) dr.Remove(g);
            _save();
            return new JObject { ["ok"] = true };
        }

        // ※ 임시: 판 시작 기록(store.js matchStart — 보상 · 전적)은 Core Meta가 들어오면 그것으로. 지금은 부른 수만 센다
        public int MatchStarts;
        public void MatchStart(JObject u, JObject info) { MatchStarts++; }

        double[] _lvTable;
        public int LevelOf(double xp)
        {
            if (_lvTable == null)
            {
                var t = (JArray)Tables["LEVEL"]["table"]; var a = new double[t.Count];
                for (int i = 0; i < a.Length; i++) a[i] = JsValue.Num(t[i]);
                _lvTable = a;
            }
            int lo = 1, hi = (int)JsValue.Num(Tables["LEVEL"]["max"]);
            while (lo < hi) { int m = (lo + hi + 1) >> 1; if (xp >= _lvTable[m]) lo = m; else hi = m - 1; }
            return lo;
        }
    }

    // JS decodeURIComponent (깨진 %는 FormatException — JS URIError 자리)
    public static class JsUri
    {
        public static string DecodeURIComponent(string s)
        {
            var bytes = new List<byte>();
            var sb = new System.Text.StringBuilder();
            int i = 0;
            while (i < s.Length)
            {
                if (s[i] != '%') { sb.Append(s[i]); i++; continue; }
                bytes.Clear();
                while (i < s.Length && s[i] == '%')
                {
                    if (i + 2 >= s.Length) throw new FormatException("URI malformed");
                    int h = Hex(s[i + 1]), l = Hex(s[i + 2]);
                    if (h < 0 || l < 0) throw new FormatException("URI malformed");
                    bytes.Add((byte)(h * 16 + l));
                    i += 3;
                    // 한 글자의 UTF-8 바이트가 다 모이면 끊는다
                    if (Complete(bytes)) break;
                }
                if (!Complete(bytes)) throw new FormatException("URI malformed");
                try { sb.Append(new System.Text.UTF8Encoding(false, true).GetString(bytes.ToArray())); }
                catch (ArgumentException) { throw new FormatException("URI malformed"); }
            }
            return sb.ToString();
        }

        static bool Complete(List<byte> b)
        {
            if (b.Count == 0) return false;
            int lead = b[0], need = lead < 0x80 ? 1 : (lead & 0xE0) == 0xC0 ? 2 : (lead & 0xF0) == 0xE0 ? 3 : (lead & 0xF8) == 0xF0 ? 4 : -1;
            if (need < 0) throw new FormatException("URI malformed");
            return b.Count >= need;
        }

        static int Hex(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }
}
