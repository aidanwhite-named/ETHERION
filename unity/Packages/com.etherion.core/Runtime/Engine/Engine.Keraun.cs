using System;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2971–2994 (기준 커밋 b7deed93): 2026-11-22 케라운 [전도] · [감전] — KZ_CONDUCT · kzConduct · kzShock · kzShockEnd.
    public static partial class Engine
    {
        // 2977 KZ_CONDUCT
        public const int KZ_CONDUCT = 2;

        // 2978–2982 kzConduct(X, src, tgt): [전도] — 이번 턴 내 마법에 맞은(t.zap) 상대 유닛과 맞붙으면 피해 +KZ_CONDUCT
        public static int KzConduct(CombatCtx X, CardInst src, CardInst tgt)
        {
            if (!AbilOf(X.D, src).conduct || tgt == null || tgt.t == null || tgt.t.zap != true) return 0;
            Fl(X, tgt.uid, "전도 +" + KZ_CONDUCT, "debuff");
            return KZ_CONDUCT;
        }

        // 2983–2990 kzShock(X, Au, Du): [감전 N] — 이 유닛(Du)을 맞붙어 공격한 상대(Au)는 다음 턴 공격 −N(여러 번이면 큰 값 하나, keep.shock)
        public static void KzShock(CombatCtx X, CardInst Au, CardInst Du)
        {
            int n = AbilOf(X.D, Du).shock;
            if (!(n > 0) || !Au.t.alive) return;
            var k = UK(Au); int was = k.shock != null && k.shock.turn > X.turn ? k.shock.n : 0;
            k.shock = new Shock { turn = X.turn + 1, n = Math.Max(was, n) };
            Fl(X, Au.uid, "감전 " + n, "debuff");
            Lg(X, "[감전 " + n + "] " + C(X.D, Du).name + "을(를) 친 " + C(X.D, Au).name + " — 다음 턴 공격 −" + k.shock.n, "sys");
        }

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
