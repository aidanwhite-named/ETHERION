using System;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2995–3048 (기준 커밋 b7deed93): 2026-11-24 인어 [너울] · [물때 N] — mrTideOne · mrTideStart · mrSwell · SPELL_OPS(3040: mrTideNow).
    public static partial class Engine
    {
        // 3002–3010 mrTideOne(X, u, n, atk): 공격하는 턴(밀물)이면 공격 +n, 방어하는 턴(썰물)이면 방어 +n(이번 턴, 표시가 막으면 거기까지). 실제로 오른 값
        public static int MrTideOne(CombatCtx X, CardInst u, int n, bool atk)
        {
            if (!(n > 0) || u == null || u.t == null || !u.t.alive) return 0;
            string k = atk ? "a" : "d"; int b = St(u.t, k);
            SetSt(u.t, k, b + n); ApplyFloor(u);
            int r = St(u.t, k) - b;
            u.t.tide = atk ? "in" : "out";
            Fl(X, u.uid, (atk ? "밀물 ⚔" : "썰물 ⛨") + CardFns.SgnNum(r), r > 0 ? "buff" : "miss");
            return r;
        }

        // 3011–3022 mrTideStart(X): 전투가 시작될 때 [물때 N] 유닛마다 mrTideOne
        public static void MrTideStart(CombatCtx X)
        {
            bool any = false;
            for (int i = 0; i < X.P.Length; i++)
                foreach (var u in LiveUnits(X.D, X.P[i]))
                {
                    int n = AbilOf(X.D, u).tidal; if (!(n > 0)) continue;
                    bool atk = i == X.ai; int r = MrTideOne(X, u, n, atk);
                    Lg(X, "[물때 " + n + "] " + C(X.D, u).name + " — " + (atk ? "밀물: 공격" : "썰물: 방어") + " +" + r, "good");
                    any = true;
                }
            if (any) Step(X, new Fx(), 420);
        }

        // 3023–3039 mrSwell(X): [너울] — 이 유닛이 맞붙어 공격한 상대 유닛이 살아남으면 바로 뒤(살아 있고 [굳건]이 아닌) 유닛과 자리를 바꾼다
        public static void MrSwell(CombatCtx X)
        {
            var xs = X.clash; if (xs == null) return;
            var Au = xs[0]; var Du = xs[1];
            if (Au == null || Du == null || Du.t == null || !Du.t.alive || !AbilOf(X.D, Au).swell) return;
            Player Dp = null; foreach (var p in X.P) if (p.field.Contains(Du)) { Dp = p; break; }
            if (Dp == null) return;
            if (NwFirm(X.D, Du)) { Fl(X, Du.uid, "굳건", "miss"); Lg(X, "[너울] " + C(X.D, Du).name + "은(는) [굳건]해 밀리지 않았다", "sys"); return; }
            var F = Dp.field; int i = F.IndexOf(Du);
            int j = i + 1;
            while (j < F.Count && !(IsUnit(X.D, F[j]) && F[j].t != null && F[j].t.alive && !NwFirm(X.D, F[j]))) j++;
            if (j >= F.Count) return;   // 뒤에 바꿀 유닛이 없다
            var w = F[j];
            F[i] = w; F[j] = Du;
            Fl(X, Du.uid, "너울 · 밀려남", "debuff");
            Lg(X, "[너울] " + C(X.D, Au).name + "의 물살이 " + C(X.D, Du).name + "을(를) " + C(X.D, w).name + " 뒤로 밀어냈다", "spell");
            RareAuraSync(X);   // typeof rareAuraSync === "function" — 늘 있다
            Step(X, new Fx { swell = new FxSwell { by = Au.uid, u = Du.uid, w = w.uid } }, 520);
        }

        // ---------- SPELL_OPS (3040) ----------

        // 3041–3047 mrTideNow { n, more }: 물때의 노래 — 아군 전체에게 지금 바로 물때 n을 한 번, [물때] 유닛은 more를 더
        static void MrTideNow(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = LiveUnits(X.D, X.P[caster]);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            bool atk = caster == X.ai; int n = op.n != 0 ? op.n : 1;
            foreach (var u in L) MrTideOne(X, u, n + (AbilOf(X.D, u).tidal > 0 ? op.more : 0), atk);
            Lg(X, "[물때의 노래] " + (atk ? "밀물 — 아군 공격" : "썰물 — 아군 방어") + " +" + n + (op.more != 0 ? " ([물때] 유닛은 +" + (n + op.more) + ")" : ""), "spell");
        }
    }
}
