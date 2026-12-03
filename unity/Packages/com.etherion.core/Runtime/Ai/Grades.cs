using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;

namespace Etherion.Core.Ai
{
    // deckScore(cards)의 돌려주는 값 { total, grade, lv, n } — 열쇠 이름 = JS 그대로(덱 점수 정답 줄 aideck.jsonl 첫 줄과 같은 꼴)
    public sealed class DeckScoreResult : ICanon
    {
        public int total, grade, lv, n;

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject(); w.Prop("grade", grade); w.Prop("lv", lv); w.Prop("n", n); w.Prop("total", total); w.EndObject();
        }
    }

    // grades.js 72 · 79–85 (기준 커밋 b7deed93): gradeOf · cardScore · deckScore — 카드 등급과 덱 점수(카드 한 장 = 등급 점수 + 레벨).
    //   등급 표 CARD_GRADES(24–70의 덮어쓰기를 모두 거친 값) · DECK_GRADE_PT(79)는 데이터(tables.json — D.T)에서 읽는다.
    //   gradeBadgeHTML(74)은 화면, 73의 c.grade 붙이기는 데이터 내보내기가 이미 한 것이라 옮기지 않는다.
    public static class Grades
    {
        // 72 gradeOf(c): 카드 → 등급 id. 표에 없으면(또는 빈 글이면) "common". JS는 id 글도 받지만 옮긴 곳은 모두 카드를 넘긴다
        public static string GradeOf(GameData D, CardDef c)
        {
            string g;
            return c != null && c.id != null && D.T.CARD_GRADES.TryGetValue(c.id, out g) && !string.IsNullOrEmpty(g) ? g : "common";
        }

        // 79 DECK_GRADE_PT[gradeOf(c)] || 6 — 표에 없거나 0이면 6
        static int GradePt(GameData D, CardDef c)
        {
            int v;
            return D.T.DECK_GRADE_PT.TryGetValue(GradeOf(D, c), out v) && v != 0 ? v : 6;
        }

        // 80 cardScore(c): 등급 점수 + 레벨
        public static int CardScore(GameData D, CardDef c) { return GradePt(D, c) + c.lv; }

        // 81–85 deckScore(cards): for…in 차례로 장수만큼 더한다(모르는 카드 · 0장 이하는 건너뜀) → { total: grade + lv, grade, lv, n }.
        //   cards가 없으면(undefined — for…in이 돌지 않는다) 모두 0
        public static DeckScoreResult DeckScore(GameData D, OrderedMap<string, int> cards)
        {
            int g = 0, l = 0, n = 0;
            if (cards != null) foreach (var kv in cards)
            {
                CardDef c; int k = kv.Value;
                if (!D.CARDS.TryGetValue(kv.Key, out c) || k <= 0) continue;
                g += k * GradePt(D, c); l += k * c.lv; n += k;
            }
            return new DeckScoreResult { total = g + l, grade = g, lv = l, n = n };
        }
    }
}
