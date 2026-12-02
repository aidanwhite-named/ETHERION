using System;
using System.Globalization;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 870–898 (기준 커밋 b7deed93): 소환 규칙 — tokUid · landSlot · landAt · packField · fizzle
    //   전장 위에는 보이지 않는 "소환 영역"이 있다. 마법 · 능력이 카드를 소환하면 카드는 먼저 그곳에 나타나고,
    //   - 전장에 빈 칸이 하나라도 있으면: 소환한 카드 바로 다음 칸에 내려앉는다. 그 뒤의 카드는 한 칸씩 밀려난다.
    //   - 빈 칸이 없으면: 나타나자마자 흐려지며 부서진다. 효과도 없다.
    //   "이 칸에 부른다"(summon, free 없음)는 소환 마법이 부서진 자리에 앉으므로 빈 칸이 필요 없다.
    public static partial class Engine
    {
        // 876 tokUid(X)
        public static int TokUid(CombatCtx X) { return 900000 + (X.turn % 1000) * 100 + (++X.tokN); }

        // 878–882 landSlot(p, from): 소환된 카드가 내려앉을 칸 번호(0부터). 빈 칸이 없으면 -1
        public static int LandSlot(Player p, CardInst from)
        {
            if (!p.field.Contains(null)) return -1;
            int s = from != null ? p.field.IndexOf(from) : -1;
            return s >= 0 ? s + 1 : p.field.IndexOf(null);
        }

        // 884–890 landAt(p, at, card): at 칸에 끼워 넣고, 뒤쪽에서 가장 가까운 빈 칸 하나를 없앤다(없으면 앞쪽의 마지막 빈 칸)
        public static void LandAt(Player p, int at, CardInst card)
        {
            int cut = Math.Max(0, Math.Min(at, p.field.Count));   // slice(0, at) · slice(at)
            var f = p.field.GetRange(0, cut);
            f.Add(card);
            f.AddRange(p.field.GetRange(cut, p.field.Count - cut));
            int j = at + 1 <= f.Count ? f.IndexOf(null, at + 1) : -1;
            if (j < 0) j = f.LastIndexOf(null);
            f.RemoveAt(j < 0 ? f.Count + j : j);   // splice(-1, 1)은 맨 끝 하나를 지운다
            p.field = f;
        }

        // 891 packField(p): 빈 칸을 빼고 앞으로 당긴 뒤 RULES.slots칸으로
        public static void PackField(GameData D, Player p)
        {
            var xs = p.field.FindAll(c => c != null);
            while (xs.Count < D.RULES.slots) xs.Add(null);
            p.field = xs;
        }

        // 893–896 fizzle(X, p, id, from, i, n): 빈 칸이 없어 소환 영역에서 부서짐
        public static void Fizzle(CombatCtx X, Player p, string id, CardInst from, int i, int n)
        {
            Lg(X, "↳ " + X.D.CARDS[id].name + " 소환" + (n > 1 ? " (" + i + "/" + n + ")" : "") + " — 전장에 빈 칸이 없어 나타나자마자 부서진다", "bad");
            Step(X, new Fx { fizzle = new FxFizzle { p = p.idx, id = id, from = from != null ? JsNullable<int>.Of(from.uid) : JsNullable<int>.Null } }, 820);
        }

        // X.toks[uid] = id — 열쇠는 uid 글(snap.toks)
        static void SetTok(CombatCtx X, int uid, string id) { X.toks[uid.ToString(CultureInfo.InvariantCulture)] = id; }
    }
}
