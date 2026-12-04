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
    //   구현은 Core Meta(unity/Packages/com.etherion.core/Runtime/Meta)를 부르는 CoreMetaRules.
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
        // MetaApi 이름으로 부르기(server.js runOp의 Store[fn] · /api/trade의 TradeLocal[fn]) — cur: Store.user(). save는 부르는 쪽(ops · trade)이 한다.
        //   기기가 보낸 인자는 그대로(정답 기록기의 { "$user": id } 바꾸기 없음). 돌려준 C# null = undefined
        bool Has(string fn);
        JToken Call(string fn, JObject cur, JToken target, JArray args);
        // R.pilOkDays(t) — 서버 시계의 오늘 · 어제 날짜 열쇠
        JArray PilOkDays(double t);
    }

    // Core Meta(unity/Packages/com.etherion.core/Runtime/Meta — js/store.js · economy.js · trade.js · level.js · rewards.js · quests.js를 옮긴 것)로 부르는 구현.
    //   Node server.js가 규칙 문맥의 Store · TradeLocal · R.ctx를 바로 부르던 자리. 모두 맨 위 db 하나(Store.data — S1)를 본다.
    //   부를 때마다 MetaCtx를 하나 만든다(Store.user() = 그 모험가, Date.now = 서버 시계, Math.random = Random.Shared).
    //   Core Meta는 Store.save()를 부르지 않으므로, JS가 this.save()를 부르는 자리(같은 조건)에서만 save(= markDirty — db.rev도 Node처럼 오른다)를 부른다.
    public sealed class CoreMetaRules : IMetaRules
    {
        // store.js ADMIN_ID · ADMIN_PW(server/rules.js 문맥의 기본 관리자 — 서버는 config의 adminId · adminHash로 바꿔 쓴다) · GUEST_ID · GUEST_OLD
        public const string AdminId = "admin", AdminPw = "etherion", GuestId = "필멸자", GuestOld = "손님";

        readonly MetaData _md;
        readonly Func<JObject> _db;
        readonly Action _save;
        readonly IClock _clock;
        public Func<double> Random = () => System.Random.Shared.NextDouble();

        public CoreMetaRules(GameData d, Func<JObject> db, Action save, IClock clock) { _md = new MetaData(d); _db = db; _save = save; _clock = clock; }

        public MetaData MD { get { return _md; } }

        // 메타 규칙 한 번 부르기의 문맥 — cur: Store.user()(요청한 모험가, 없으면 null)
        public MetaCtx Ctx(JObject cur = null)
        {
            return new MetaCtx(_md, _db(), () => _clock.NowMs, Random) { Cur = cur };
        }

        static string Err(JToken t) { return t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined ? null : JsValue.Str(t); }

        public string Register(string id, string pw, JToken groups)
        {
            var e = Err(Etherion.Core.Meta.Store.Register(Ctx(), id == null ? null : new JValue(id), pw == null ? null : new JValue(pw), groups));
            if (e == null) _save();   // store.js 86
            return e;
        }

        public string Login(string id, string pw)
        {
            var e = Err(Etherion.Core.Meta.Store.Login(Ctx(), id == null ? null : new JValue(id), pw == null ? null : new JValue(pw)));
            if (e == null) _save();   // store.js 98 · 103
            return e;
        }

        public JObject InviteParse(string s) { return Quests.InviteParse(Ctx(), s == null ? null : new JValue(s)) as JObject; }

        public JObject InviteApply(JObject u, JObject inv)
        {
            var r = Quests.InviteApply(Ctx(u), u, inv);
            if (r != null && JsValue.Truthy(r["ok"])) _save();   // quests.js inviteApply
            return r;
        }

        public JObject ShopCfg()
        {
            return Etherion.Core.Meta.Store.ShopCfg(Ctx());
        }

        public int RefundAllRetiredUpgrades()
        {
            return Convert.ToInt32(Etherion.Core.Meta.Store.RefundAllRetiredUpgrades(Ctx()));   // 돌려준 것이 있으면 서버가 markDirty
        }

        public JObject Held(string uid)
        {
            var r = TradeLocal.Held(Ctx(), uid == null ? null : new JValue(uid));
            return r["held"] as JObject ?? r;
        }

        public void AddGold(JObject u, double n, string why)
        {
            try { Etherion.Core.Meta.Store.AddGold(Ctx(u), u, n, why); }
            finally { _save(); }
        }

        public double Gold(JObject u) { return JsValue.Num(Etherion.Core.Meta.Store.Gold(Ctx(u), u)); }

        public int LevelOf(double xp) { return Level.Of(_md, xp); }

        public bool OwnsGroup(JObject u, string g) { return Etherion.Core.Meta.Store.OwnsGroup(Ctx(u), u, g); }

        public bool DeckPlayable(JObject u, string g) { return Etherion.Core.Meta.Store.DeckPlayable(Ctx(u), u, g); }

        public JObject Deck(JObject u, string g)
        {
            return Etherion.Core.Meta.Store.Deck(Ctx(u), u, g) as JObject;   // 없으면 기본 덱을 만들어 넣는다(JS도 save 없음)
        }

        public JObject TrialDeckOf(JObject u) { return Etherion.Core.Meta.Store.TrialDeckOf(Ctx(u), u, 0); }

        // 관찰용(시험): 판 끝 · 판 시작을 부른 수
        public int MatchSrvEnds, MatchStarts;
        public (JObject u0, JObject u1, JObject r) LastMatchSrvEnd;

        public void MatchSrvEnd(JObject u0, JObject u1, JObject r)
        {
            MatchSrvEnds++; LastMatchSrvEnd = (u0, u1, r);
            try { Etherion.Core.Meta.Store.MatchSrvEnd(Ctx(), u0, u1, r); }
            finally { _save(); }
        }

        public JObject StarterCollection(string g) { return Etherion.Core.Meta.Store.StarterCollection(Ctx(), g); }

        public JObject FreshDeck(string g) { return Etherion.Core.Meta.Store.FreshDeck(Ctx(), g); }

        public JObject SaveDeck(JObject u, string g, JObject cards, string name)
        {
            var r = Etherion.Core.Meta.Store.SaveDeck(Ctx(u), u, g == null ? null : new JValue(g), cards, name == null ? null : new JValue(name));
            if (r != null && JsValue.Truthy(r["ok"])) _save();   // store.js 154
            return r;
        }

        public bool Has(string fn) { return MetaApi.Has(fn); }

        public JToken Call(string fn, JObject cur, JToken target, JArray args)
        {
            var x = Ctx(cur); x.UserRefs = false;
            return MetaApi.Call(x, fn, target, args);
        }

        public JArray PilOkDays(double t)
        {
            var x = Ctx();
            return new JArray(Pilgrim.DayKey(x, t), Pilgrim.DayKey(x, t - 86400e3));
        }

        public void MatchStart(JObject u, JObject info)
        {
            MatchStarts++;
            var r = Etherion.Core.Meta.Store.MatchStart(Ctx(u), u, info);
            if (r != null && JsValue.Truthy(r["ok"])) _save();   // rewards.js 98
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
