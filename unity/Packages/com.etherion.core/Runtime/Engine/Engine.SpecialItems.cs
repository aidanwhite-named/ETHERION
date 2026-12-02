using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2471–2552 절의 일부(기준 커밋 b7deed93) — Task 12가 채운다(v3.81 스페셜 아이템 능력).
    // Task 9: spDrain 전부 — 기능 열쇠 "drain"이 op drain(SPELL_OPS 1237)과 [뿌리 흡수](이 함수)를 함께 뜻해서, op drain 전투를 돌리려면 이것도 옮겨야 한다.
    //   이 절의 나머지(spHunt · spRiposte · spOnKill · spCombatStart · spMark)는 아직 Engine.Stubs.cs에 있다.
    public static partial class Engine
    {
        // 2496–2502 spDrain(X, atk, def): [뿌리 흡수] — 이 유닛을 맞붙어 공격한 상대 체력 −1, 이 유닛 체력 +1(받은 피해가 있을 때, 살아 있으면)
        public static void SpDrain(CombatCtx X, CardInst atk, CardInst def)
        {
            if (!AbilOf(X.D, def).drain || !atk.t.alive) return;
            Hurt(X, atk, 1, "뿌리 흡수");
            if (!atk.t.alive) atk.t.killer = def.uid;
            if (def.t.alive && def.t.dmg > 0) { def.t.dmg -= 1; Fl(X, def.uid, "뿌리 흡수 ♥+1", "heal"); }
            Lg(X, "[뿌리 흡수] " + C(X.D, def).name + "이(가) " + C(X.D, atk).name + "의 체력 1을 빨아들였다");
        }
    }
}
