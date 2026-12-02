using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2636–2692 절의 일부(기준 커밋 b7deed93) — Task 12가 채운다.
    // Task 8: g1BloodSum 전부(resetTurn · evalScore), g1OathEnd는 지난 턴 피(keep.blood)를 지우는 몫 — 이번 전투에 맺은 피(t.blood)가 있으면 던진다.
    public static partial class Engine
    {
        // 2643 g1BloodSum(it)
        public static int G1BloodSum(CardInst it)
        {
            var b = it != null && it.t != null && it.t.keep != null ? it.t.keep.blood : null;
            int s = 0;
            if (b != null && b.v != null) foreach (var e in b.v) s += e.a;
            return s;
        }

        // 2663–2675 g1OathEnd(X): 전투가 끝날 때
        public static void G1OathEnd(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in p.field)
            {
                if (!IsUnit(X.D, u) || u.t == null) continue;
                var k = u.t.keep;
                if (k != null && k.blood != null && k.blood.turn <= X.turn) k.blood = null;   // delete k.blood
                if (!u.t.alive || u.tokTemp == true || u.t.blood == null) continue;
                foreach (var e in u.t.blood) if (e.a.HasValue) throw Todo(2669, "g1OathEnd [피의 맹세]", 12);
            }
        }
    }
}
