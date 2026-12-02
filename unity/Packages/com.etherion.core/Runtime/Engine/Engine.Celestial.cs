using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2303–2470 절의 일부(기준 커밋 b7deed93) — Task 12가 채운다.
    // Task 8: a2SideIdx · a2Blk · a2LightStart 전부, a2LightAdd · a2LightEnd는 [새벽빛]이 없는 플레이어(p.light == null)의 길.
    public static partial class Engine
    {
        public const int A2_LIGHT_CAP = 37;

        // 2320 a2SideIdx(X, u)
        public static int A2SideIdx(CombatCtx X, CardInst u)
        {
            for (int i = 0; i < X.P.Length; i++) if (X.P[i].field.Contains(u)) return i;
            return -1;
        }

        // 2321–2327 a2Blk(X, u, v): hurt가 부른다 — 보호막 · 가호로 막은 피해
        public static void A2Blk(CombatCtx X, CardInst u, int v)
        {
            if (!(v > 0)) return;
            int i = A2SideIdx(X, u); if (i < 0) return;
            if (X.a2Blk == null || X.a2Blk.turn != X.turn) X.a2Blk = new A2Blk { turn = X.turn, v = new[] { 0, 0 } };
            X.a2Blk.v[i] += v;
            A2LightAdd(X, i, v, "막음", u.uid);
        }

        // 2406–2413 a2LightAdd(X, i, v, why, src): [새벽빛]이 있는 플레이어만 — 없으면 0
        public static int A2LightAdd(CombatCtx X, int i, int v, string why, JsIntStr src)
        {
            var p = i >= 0 && i < X.P.Length ? X.P[i] : null;
            if (p == null || p.light == null || !(v > 0)) return 0;
            throw Todo(2408, "a2LightAdd [새벽빛]", 12);
        }

        // 2414–2416 a2LightStart(X)
        public static void A2LightStart(CombatCtx X)
        {
            X.a2LifeAt = new int?[X.P.Length];
            for (int i = 0; i < X.P.Length; i++) X.a2LifeAt[i] = X.P[i].light != null ? X.P[i].life : (int?)null;
        }

        // 2417–2425 a2LightEnd(X)
        public static void A2LightEnd(CombatCtx X)
        {
            for (int i = 0; i < 2; i++) { var p = X.P[i]; if (p.light == null) continue; throw Todo(2419, "a2LightEnd [새벽빛]", 12); }
            X.a2LightGot = null;
        }
    }
}
