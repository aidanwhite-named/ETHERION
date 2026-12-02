using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2971–2994 절의 일부(기준 커밋 b7deed93) — Task 12가 채운다.
    // Task 8: kzShockEnd 전부(지난 턴 [감전] keep.shock을 지운다 — 정답 스냅숏에 보인다).
    public static partial class Engine
    {
        // 2991–2993 kzShockEnd(X)
        public static void KzShockEnd(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in p.field)
            {
                var k = IsUnit(X.D, u) && u.t != null ? u.t.keep : null;
                if (k != null && k.shock != null && k.shock.turn <= X.turn) k.shock = null;
            }
        }
    }
}
