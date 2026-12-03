using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;

namespace Etherion.Core.Ai
{
    // aiDeckBuild · aiDeckFor가 돌려주는 값 { cards, score, base } (+ aiDeckFor의 target · ratio). 열쇠 이름 = JS 그대로
    public sealed class AiDeckResult
    {
        public OrderedMap<string, int> cards;   // 카드 id → 장수(JS 객체 열쇠 차례 — 지운 뒤 다시 넣은 카드는 맨 뒤)
        public int score;                       // 꾸민 덱의 덱 점수(total)
        public string @base;                    // "starter" · "hard"(시작한 다듬은 덱)
        public double target, ratio;            // aiDeckFor만: 목표 점수(Math.round) · 사람 덱 / 그 깃발 기본 덱 점수
    }

    // aideck.js 14–65 (기준 커밋 b7deed93): 컴퓨터 맞춤 덱 — 사람 덱 점수의 비율(그 깃발 기본 덱 대비)에 맞춰 컴퓨터 깃발의 덱을 꾸민다.
    //   덱 점수는 Grades(grades.js), 카드 목록 · 장수 제한은 CardFns(cards.js cardsOfGroup · maxCopiesOf · uniqueBlock).
    //   난수: aiDeckFor의 opt.seed가 있으면 mulberry32(seed >>> 0), 없으면 JS Math.random — C#에는 Math.random이 없어 던진다(QUIRKS 의도한 차이, MatchFlow.Start와 같다).
    //   덱(JS 객체)은 OrderedMap — for…in 차례가 바꿀 후보의 차례이고, 그 차례로 무게를 빼며 고르므로 차례가 결과를 바꾼다.
    public static class AiDeck
    {
        // 14–18 AIDECK: 목표 점수와 이만큼 차이면 그만 · 레벨 합이 시작 덱에서 이만큼까지만 달라진다 · 바꾸기 시도 상한
        public static class AIDECK
        {
            public const int tol = 2, lvDrift = 4, steps = 400;
        }

        // 19 aiDeckKind(c): 유닛 "u" · 아이템 "i" · 마법 "s"
        public static string AiDeckKind(CardDef c) { return c.type == "unit" ? "u" : c.type == "item" ? "i" : "s"; }

        // 22–53 aiDeckBuild(g, target, rnd): 깃발 g의 덱을 덱 점수 target에 맞춰 꾸민다 → { cards, score, base }
        //   23 rnd || Math.random — C#은 rnd가 없으면 던진다(Core에 Math.random이 없다)
        public static AiDeckResult AiDeckBuild(GameData D, string g, double target, Func<double> rnd)
        {
            if (rnd == null) throw new ArgumentException("AiDeck.AiDeckBuild: rnd is required — aiDeckFor needs opt.seed (JS would fall back to Math.random)", nameof(rnd));
            var pool = CardFns.CardsOfGroup(D, g);
            var starter = DeckOf(D.STARTER_DECKS, g); var hard = DeckOf(D.HARD_DECKS, g);
            int sS = Grades.DeckScore(D, starter).total, sH = Grades.DeckScore(D, hard).total;
            bool fromHard = Math.Abs(target - sH) < Math.Abs(target - sS);
            var deck = new OrderedMap<string, int>();   // Object.assign({}, …) — undefined면 빈 덱
            var from = fromHard ? hard : starter;
            if (from != null) foreach (var kv in from) deck[kv.Key] = kv.Value;
            int total = fromHard ? sH : sS, lv = 0;
            for (int step = 0; step < AIDECK.steps; step++)
            {
                double gap = target - total;
                if (Math.Abs(gap) <= AIDECK.tol) break;
                var moves = new List<Move>(); double sum = 0;
                foreach (var kvx in deck)
                {
                    var xid = kvx.Key;
                    if (kvx.Value == 0) continue;   // !deck[xid]
                    var x = D.CARDS[xid]; var kx = AiDeckKind(x); int sx = Grades.CardScore(D, x);
                    foreach (var y in pool)
                    {
                        // v3.31 유니크 2종까지: uniqueBlock(deck에서 x를 하나 뺀 것, y.id). uniqueBlock은 유니크가 아닌 y에 곧 null이라
                        //   그 덱을 만들기 전에 isUniqueCard로 먼저 거른다(값은 같고 복사만 줄인다)
                        if (y.id == xid || AiDeckKind(y) != kx || Have(deck, y.id) >= CardFns.MaxCopiesOf(D, y)
                            || (CardFns.IsUniqueCard(D, y.id) && CardFns.UniqueBlock(D, OneLess(deck, xid), y.id) != null)) continue;
                        int dl = y.lv - x.lv; if (dl > 1 || dl < -1 || Math.Abs(lv + dl) > AIDECK.lvDrift) continue;
                        int d = Grades.CardScore(D, y) - sx;
                        if (d * gap <= 0 || Math.Abs(d) > Math.Abs(gap) + AIDECK.tol) continue;
                        double w = (dl != 0 ? 0.25 : 1) * (y.type == x.type ? 1 : 0.5);   // 같은 레벨 · 같은 마법 종류를 먼저
                        moves.Add(new Move { xid = xid, yid = y.id, d = d, dl = dl, w = w }); sum += w;
                    }
                }
                if (moves.Count == 0) break;
                double r = rnd() * sum; var m = moves[moves.Count - 1];
                foreach (var k in moves) { r -= k.w; if (r <= 0) { m = k; break; } }
                deck[m.xid] = deck[m.xid] - 1;
                if (deck[m.xid] <= 0) deck.Remove(m.xid);   // if (--deck[m.xid] <= 0) delete deck[m.xid]
                deck[m.yid] = Have(deck, m.yid) + 1;        // 지웠던 카드를 다시 넣으면 맨 뒤
                total += m.d; lv += m.dl;
            }
            return new AiDeckResult { cards = deck, score = total, @base = fromHard ? "hard" : "starter" };
        }

        // 58–65 aiDeckFor(oppGroup, myGroup, myCards, opt): 사람 덱(myGroup · myCards)에 맞춘 상대 깃발 oppGroup의 덱.
        //   opt.scale(난이도 배수 — 없거나 0이면 1) · opt.seed(씨앗 — 같으면 같은 덱)는 매개변수로(null = 열쇠 없음).
        //   seed가 null이면 JS는 Math.random으로 꾸민다 — C#은 AiDeckBuild가 던진다
        public static AiDeckResult AiDeckFor(GameData D, string oppGroup, string myGroup, OrderedMap<string, int> myCards, double? scale, double? seed)
        {
            double mine = Grades.DeckScore(D, myCards).total, mineBase = Grades.DeckScore(D, DeckOf(D.STARTER_DECKS, myGroup)).total;
            double ratio = mine / mineBase;
            double sc = scale.HasValue && scale.Value != 0 && !double.IsNaN(scale.Value) ? scale.Value : 1;   // opt.scale || 1
            double target = JsMath.Round(Grades.DeckScore(D, DeckOf(D.STARTER_DECKS, oppGroup)).total * ratio * sc);
            var r = AiDeckBuild(D, oppGroup, target, seed != null ? Engine.Mulberry32Of(JsMath.ToUint32(seed.Value)) : null);
            r.target = target; r.ratio = ratio;
            return r;
        }

        // 바꾸기 한 수 { xid, yid, d, dl, w }
        sealed class Move
        {
            public string xid, yid;
            public int d, dl;
            public double w;
        }

        // (deck[id] || 0)
        static int Have(OrderedMap<string, int> deck, string id) { int n; return deck.TryGetValue(id, out n) ? n : 0; }

        // Object.assign({}, deck, { [xid]: Math.max(0, (deck[xid] || 0) - 1) })
        static OrderedMap<string, int> OneLess(OrderedMap<string, int> deck, string xid)
        {
            var r = new OrderedMap<string, int>();
            foreach (var kv in deck) r[kv.Key] = kv.Value;
            r[xid] = Math.Max(0, Have(deck, xid) - 1);
            return r;
        }

        // STARTER_DECKS[g] · HARD_DECKS[g] — 없는 깃발은 undefined(deckScore · Object.assign이 빈 덱으로 본다)
        static OrderedMap<string, int> DeckOf(OrderedMap<string, OrderedMap<string, int>> decks, string g)
        {
            OrderedMap<string, int> d;
            return g != null && decks.TryGetValue(g, out d) ? d : null;
        }
    }
}
