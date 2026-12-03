using System;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/trade.js의 Store 확장(기준 커밋 b7deed93) — 거래가 보유 카드 · 지갑을 고치는 곳
    public static partial class Store
    {
        // draftUse(u, id): 덱 초안에 든 장수
        public static double DraftUse(MetaCtx x, JObject u, string id)
        {
            var c = x.MD.Card(id);
            if (c == null) return 0;
            var drafts = Js.Get(u, "drafts");
            if (!Js.Truthy(drafts)) return 0;
            var d = Js.Get(drafts, c.group);
            if (!Js.Truthy(d) || !Js.Truthy(Js.Get(d, "cards"))) return 0;
            return Js.Num0(Js.Get(d, "cards"), id);
        }

        // 거래에 걸 수 있는 장수 = 보유 − (저장한 덱 · 덱 초안 중 더 많이 쓰는 장수). 이상한 값(NaN)은 0
        public static double Tradeable(MetaCtx x, JObject u, string id)
        {
            if (id == null || !x.D.CARDS.ContainsKey(id)) return 0;
            Func<JToken, double> num = v => { var n = Js.Num(v); return !double.IsNaN(n) && !double.IsInfinity(n) ? n : 0; };
            var colT = Js.Get(u, "collection");
            var have = num(Js.Get(Js.Truthy(colT) ? colT : new JObject(), id));
            var use = Math.Max(num(Js.N(DeckUse(x, u, id))), num(Js.N(DraftUse(x, u, id))));
            return Math.Max(0, Math.Floor(have - use));
        }
    }
}
