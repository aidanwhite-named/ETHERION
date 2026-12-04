using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // 서버가 부르는 메타 규칙의 한 창구: JS 이름("Store.buyCard" · "TradeLocal.offer" · "inviteParse") → 옮긴 함수.
    //   JS 서버(server.js OPS · /api/trade)와 정답 기록기(tools/oracle/meta_record.js)의 부르는 꼴 그대로:
    //     Store.<f>: target(모험가 id)이 있으면 f(users[target], ...args), 없으면 f(...args)
    //     TradeLocal.<f>: target(uid 글)이 있으면 f(uid, ...args), 없으면 f(...args)
    //     맨 위 함수: f(...args)
    //   인자 자리의 { "$user": id }는 그 모험가 객체(matchSrvEnd의 두 사람).
    //   돌려주는 값 = JS 돌려준 값(C# null = undefined). 규칙이 던지면(JsError) 그대로 던진다.
    public static class MetaApi
    {
        public delegate JToken Fn(MetaCtx x, JToken target, JArray args);

        static readonly Dictionary<string, Fn> Table = Build();

        // 옮긴 함수 이름(서버가 허락 목록으로 쓴다). 정답 줄의 fn과 같은 꼴
        public static readonly IReadOnlyList<string> Functions = Names();

        public static bool Has(string fn) { return fn != null && Table.ContainsKey(fn); }

        public static JToken Call(MetaCtx x, string fn, JToken target, JArray args)
        {
            Fn f;
            if (!Table.TryGetValue(fn, out f)) throw new ArgumentException("meta: not ported: " + fn);
            return f(x, target, args ?? new JArray());
        }

        // args[i] (없으면 undefined = null), { "$user": id }는 모험가 객체(x.UserRefs일 때만)
        public static JToken A(MetaCtx x, JArray a, int i)
        {
            if (i >= a.Count) return null;
            var v = a[i];
            var o = v as JObject;
            if (x.UserRefs && o != null && o.Count == 1 && o["$user"] != null && o["$user"].Type == JTokenType.String) return x.UserById((string)o["$user"]);
            return v;
        }

        static string S(JToken t) { return t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined ? null : Js.Str(t); }

        // Store 함수의 u: target 모험가(없으면 null = this.user())
        static JObject U(MetaCtx x, JToken target) { return x.UserById(S(target)); }

        static JToken V(bool b) { return new JValue(b); }

        static IReadOnlyList<string> Names()
        {
            var r = new List<string>(Table.Keys);
            r.Sort(string.CompareOrdinal);   // js-ok: 이름 목록(규칙 차례와 무관)
            return r.AsReadOnly();
        }

        static Dictionary<string, Fn> Build()
        {
            var t = new Dictionary<string, Fn>(StringComparer.Ordinal);
            // ---- store.js (Task 7)
            t["Store.register"] = (x, g, a) => Store.Register(x, A(x, a, 0), A(x, a, 1), A(x, a, 2));
            t["Store.login"] = (x, g, a) => Store.Login(x, A(x, a, 0), A(x, a, 1));
            t["Store.saveDeck"] = (x, g, a) => Store.SaveDeck(x, U(x, g), A(x, a, 0), A(x, a, 1), A(x, a, 2));
            t["Store.setDraft"] = (x, g, a) => { Store.SetDraft(x, U(x, g), A(x, a, 0), A(x, a, 1), A(x, a, 2)); return null; };
            t["Store.clearDraft"] = (x, g, a) => { Store.ClearDraft(x, U(x, g), A(x, a, 0)); return null; };
            t["Store.draftAdd"] = (x, g, a) => Store.DraftAdd(x, U(x, g), A(x, a, 0), A(x, a, 1));
            t["Store.grantCard"] = (x, g, a) => V(Store.GrantCard(x, U(x, g), A(x, a, 0)));
            t["Store.grantGroup"] = (x, g, a) => { Store.GrantGroup(x, U(x, g), A(x, a, 0)); return null; };
            t["Store.revokeGroup"] = (x, g, a) => { Store.RevokeGroup(x, U(x, g), A(x, a, 0)); return null; };
            t["Store.grantAllCards"] = (x, g, a) => { Store.GrantAllCards(x, U(x, g)); return null; };
            // ---- economy.js · level.js (Task 8)
            t["Store.addGold"] = (x, g, a) => Store.AddGold(x, U(x, g), A(x, a, 0), A(x, a, 1));
            t["Store.buyCard"] = (x, g, a) => Store.BuyCard(x, U(x, g), A(x, a, 0), A(x, a, 1), A(x, a, 2));
            t["Store.sellCard"] = (x, g, a) => Store.SellCard(x, U(x, g), A(x, a, 0));
            t["Store.restock"] = (x, g, a) => { Store.Restock(x, A(x, a, 0)); return null; };
            t["Store.shopSet"] = (x, g, a) => Store.ShopSet(x, A(x, a, 0), A(x, a, 1));
            t["Store.shopStock"] = (x, g, a) => Store.ShopStock(x, A(x, a, 0), A(x, a, 1));
            t["Store.refundAllRetiredUpgrades"] = (x, g, a) => Js.N(Store.RefundAllRetiredUpgrades(x));
            // ---- trade.js TradeLocal 서버 쪽 (Task 9) — target = uid 글(sweep · prune은 없음)
            t["TradeLocal.sweep"] = (x, g, a) => Js.N(TradeLocal.Sweep(x));
            t["TradeLocal.prune"] = (x, g, a) => { TradeLocal.Prune(x); return null; };
            t["TradeLocal.board"] = (x, g, a) => TradeLocal.Board(x, g, A(x, a, 0));
            t["TradeLocal.get"] = (x, g, a) => TradeLocal.Get(x, g, A(x, a, 0));
            t["TradeLocal.mine"] = (x, g, a) => TradeLocal.Mine(x, g);
            t["TradeLocal.held"] = (x, g, a) => TradeLocal.Held(x, g);
            t["TradeLocal.notices"] = (x, g, a) => TradeLocal.Notices(x, g);
            t["TradeLocal.readAll"] = (x, g, a) => TradeLocal.ReadAll(x, g);
            t["TradeLocal.create"] = (x, g, a) => TradeLocal.Create(x, g, A(x, a, 0));
            t["TradeLocal.offer"] = (x, g, a) => TradeLocal.Offer(x, g, A(x, a, 0), A(x, a, 1));
            t["TradeLocal.withdraw"] = (x, g, a) => TradeLocal.Withdraw(x, g, A(x, a, 0));
            t["TradeLocal.accept"] = (x, g, a) => TradeLocal.Accept(x, g, A(x, a, 0), A(x, a, 1));
            t["TradeLocal.cancel"] = (x, g, a) => TradeLocal.Cancel(x, g, A(x, a, 0));
            t["TradeLocal.forceEnd"] = (x, g, a) => TradeLocal.ForceEnd(x, g, A(x, a, 0));
            t["TradeLocal.liveSettle"] = (x, g, a) => TradeLocal.LiveSettle(x, g, A(x, a, 0), A(x, a, 1), A(x, a, 2), A(x, a, 3));
            t["TradeLocal.liveResult"] = (x, g, a) => TradeLocal.LiveResult(x, g, A(x, a, 0), A(x, a, 1));
            // ---- rewards.js · pilgrim-rules.js · fusion.js · expedition.js 판 규칙 (Task 10) — wheelSpin · pilgrimClaim · fuseRare는 quests.js가 감싼 것
            t["Store.matchStart"] = (x, g, a) => Store.MatchStart(x, U(x, g), A(x, a, 0));
            t["Store.matchArcade"] = (x, g, a) => Store.MatchArcade(x, U(x, g), A(x, a, 0), A(x, a, 1), A(x, a, 2));
            t["Store.matchEnd"] = (x, g, a) => Store.MatchEnd(x, U(x, g), A(x, a, 0), A(x, a, 1));
            t["Store.matchSettle"] = (x, g, a) => Store.MatchSettle(x, U(x, g), A(x, a, 0), A(x, a, 1));
            t["Store.matchSrvEnd"] = (x, g, a) => { Store.MatchSrvEnd(x, A(x, a, 0), A(x, a, 1), A(x, a, 2)); return null; };
            t["Store.matchSweep"] = (x, g, a) => Js.N(Store.MatchSweep(x));
            t["Store.wheelSpin"] = (x, g, a) => Quests.WheelSpin(x, U(x, g));
            t["Store.pilgrimClaim"] = (x, g, a) => Quests.PilgrimClaim(x, U(x, g), A(x, a, 0), A(x, a, 1), A(x, a, 2));
            t["Store.fuseRare"] = (x, g, a) => Quests.FuseRare(x, U(x, g), A(x, a, 0), A(x, a, 1));
            // ---- quests.js (Task 11) — upgradeCard도 quests.js가 감싼 것
            t["Store.upgradeCard"] = (x, g, a) => Quests.UpgradeCard(x, U(x, g), A(x, a, 0));
            t["Store.questSync"] = (x, g, a) => Quests.QuestSync(x, U(x, g));
            t["Store.questClaim"] = (x, g, a) => Quests.QuestClaim(x, U(x, g), A(x, a, 0), A(x, a, 1));
            t["Store.questReroll"] = (x, g, a) => Quests.QuestReroll(x, U(x, g), A(x, a, 0));
            t["Store.starClaim"] = (x, g, a) => Quests.StarClaim(x, U(x, g), A(x, a, 0));
            t["Store.achClaim"] = (x, g, a) => Quests.AchClaim(x, U(x, g), A(x, a, 0));
            t["Store.bookClaim"] = (x, g, a) => Quests.BookClaim(x, U(x, g), A(x, a, 0), A(x, a, 1));
            t["Store.titleSet"] = (x, g, a) => Quests.TitleSet(x, U(x, g), A(x, a, 0));
            t["Store.rankClaim"] = (x, g, a) => Quests.RankClaim(x, U(x, g));
            t["Store.inviteApply"] = (x, g, a) => Quests.InviteApply(x, U(x, g), A(x, a, 0));
            t["inviteParse"] = (x, g, a) => Quests.InviteParse(x, A(x, a, 0));
            return t;
        }
    }
}
