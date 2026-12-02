using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.State;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    // engine.js 878–890 landSlot · landAt — 정답 묶음이 닿지 않는 길(뒤쪽 빈 칸 찾기 indexOf(null, at + 1) · 그 대체 lastIndexOf(null))
    public class SummonTests
    {
        static CardInst U(int uid) { return new CardInst { uid = uid, id = "U" + uid }; }

        static Player Side(params CardInst[] field) { return new Player { field = field.ToList() }; }

        static int?[] Uids(Player p) { return p.field.Select(c => c == null ? (int?)null : c.uid).ToArray(); }

        [Fact]
        public void LandSlot_FollowsFromThenFirstEmpty()
        {
            CardInst a = U(1), b = U(2);
            Assert.Equal(-1, Engine.LandSlot(Side(a, b), a));               // 빈 칸이 없으면 -1
            Assert.Equal(1, Engine.LandSlot(Side(a, null, b, null), a));    // from 바로 다음 칸
            Assert.Equal(3, Engine.LandSlot(Side(a, null, b, null), b));
            Assert.Equal(1, Engine.LandSlot(Side(a, null, b, null), null)); // from 없음 → 첫 빈 칸
            Assert.Equal(1, Engine.LandSlot(Side(a, null, b, null), U(9))); // 전장에 없는 from → 첫 빈 칸
        }

        [Fact]
        public void LandAt_RemovesNearestEmptyBehind()
        {
            // [A, _, B, _, _]에 1번 칸으로 X → [A, X, _, B, _, _] → 2번 뒤쪽 첫 빈 칸(2)을 지움
            var p = Side(U(1), null, U(2), null, null);
            Engine.LandAt(p, 1, U(7));
            Assert.Equal(new int?[] { 1, 7, 2, null, null }, Uids(p));

            // 빈 칸이 바로 뒤가 아니어도 뒤쪽에서 가장 가까운 것: [A, B, _, C, _] at 1 → [A, X, B, _, C, _] → 3을 지움
            p = Side(U(1), U(2), null, U(3), null);
            Engine.LandAt(p, 1, U(7));
            Assert.Equal(new int?[] { 1, 7, 2, 3, null }, Uids(p));
        }

        [Fact]
        public void LandAt_FallsBackToLastEmptyInFront()
        {
            // 뒤쪽에 빈 칸이 없으면 앞쪽의 마지막 빈 칸: [A, _, _, C, D] at 4 → [A, _, _, C, X, D] → indexOf(null, 5) = -1 → lastIndexOf = 2
            var p = Side(U(1), null, null, U(3), U(4));
            Engine.LandAt(p, 4, U(7));
            Assert.Equal(new int?[] { 1, null, 3, 7, 4 }, Uids(p));

            // at이 맨 끝(at + 1 = 끼운 뒤 길이 — JS indexOf는 -1): [_, A] at 2 → [_, A, X] → 0을 지움
            p = Side(null, U(1));
            Engine.LandAt(p, 2, U(7));
            Assert.Equal(new int?[] { 1, 7 }, Uids(p));
        }
    }
}
