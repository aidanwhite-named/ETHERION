using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1786–1903 절의 일부(기준 커밋 b7deed93) — Task 11이 채운다.
    // Task 8: mrArc · mrCalm 전부(맞붙음 · hurt가 늘 부른다), mrHeal(X.clash를 비우는 몫 — [치유]가 있으면 던진다), mrMesmer(던진다).
    public static partial class Engine
    {
        public const int MR_CALM_CUT = 1;

        public struct Arc { public int dmg, bonus; }

        // 1793–1799 mrArc(a, d, n): [마력 공격 N]
        public static Arc MrArc(int a, int d, int n)
        {
            if (!(n > 0 && a > 0)) return new Arc { dmg = Hit(a, d), bonus = 0 };
            int bonus = Math.Min(n, Math.Max(0, d));
            return new Arc { dmg = a + bonus, bonus = bonus };
        }

        // 1807–1811 mrMesmer(X, me, foe): [매혹]
        public static int MrMesmer(CombatCtx X, CardInst me, CardInst foe) { throw Todo(1807, "mrMesmer [매혹]", 11); }

        // 1812–1820 mrCalm(X, u): [바다의 보호] 피해 줄임
        public static int MrCalm(CombatCtx X, CardInst u)
        {
            if (X == null || X.P == null) return 0;
            Player p = null; foreach (var q in X.P) if (q.field.Contains(u)) { p = q; break; }
            if (p == null) return 0;
            var us = p.field.FindAll(it => IsUnit(X.D, it) && it.t != null && it.t.alive); int i = us.IndexOf(u); if (i < 0) return 0;
            int cut = 0;
            for (int j = 0; j < us.Count; j++) { var v = us[j]; if (v == u) continue; int r = AbilOf(X.D, v).calm; if (r > 0 && Math.Abs(i - j) <= r) cut += MR_CALM_CUT; }
            int auCalm = u.t.au.HasValue && u.t.au.Value != null && u.t.au.Value.calm.HasValue ? u.t.au.Value.calm.Value : 0;
            return Math.Max(cut, auCalm * MR_CALM_CUT) + (u.t.calmT ?? 0) * MR_CALM_CUT;
        }

        // 1821–1833 mrHeal(X): 맞붙음이 끝난 뒤 [치유] — X.clash를 비운다
        public static void MrHeal(CombatCtx X)
        {
            var xs = X.clash; X.clash = null; if (xs == null) return;
            foreach (var u in xs)
            {
                if (u == null || u.t == null || !u.t.alive || u.t.dmg <= 0) continue;
                int n = AbilOf(X.D, u).heal; if (n == 0) continue;
                throw Todo(1826, "mrHeal [치유]", 11);
            }
        }
    }
}
