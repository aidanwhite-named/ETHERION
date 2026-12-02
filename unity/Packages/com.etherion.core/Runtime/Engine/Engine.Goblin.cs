using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2014–2163 절의 일부(기준 커밋 b7deed93) — Task 11이 채운다.
    // Task 8: gbBurnTick이 전투마다 살아 있는 유닛 모두의 keep에 화상 빈 목록을 적는 몫(gbBurns: burns = [] · scorch = 0 · scorchT = null)이
    //   정답 스냅숏에 남으므로, 화상이 없는 길만 옮겼다. 화상이 있으면(scorch > 0) 던진다.
    // Task 10: gbKegNew 전부(유니크 [시한 화약]이 놓는 화약통).
    public static partial class Engine
    {
        // 2023–2029 gbBurns(u): 지금 붙은 화상 목록 — 화상이 없으면 keep을 비운 꼴로 맞춘다
        public static List<KeepMark> GbBurns(CardInst u)
        {
            var k = UK(u);
            if (!(k.scorch > 0)) { k.burns = new List<KeepMark>(); k.scorch = 0; k.scorchT = JsNullable<int>.Null; return k.burns; }
            throw Todo(2026, "gbBurns (scorch > 0)", 11);
        }

        // 2063–2084 gbBurnUnits(X, p, units, due, extra): 고른 화상을 터뜨린다 — 터질 것이 없으면 false(due · extra는 gbBurnTick의 꼴만)
        public static bool GbBurnUnits(CombatCtx X, Player p, List<CardInst> units)
        {
            int jobs = 0;
            foreach (var u in units)
            {
                if (!u.t.alive) continue;
                var L = GbBurns(u);
                var go = L.FindAll(b => b.t < X.turn);
                if (go.Count == 0) continue;   // !go.length && !extra(gbBurnTick은 extra 없음)
                jobs++;
            }
            if (jobs > 0) throw Todo(2068, "gbBurnUnits (burn jobs)", 11);
            return false;
        }

        // 2087–2091 gbBurnTick(X, sweep): 전투가 시작될 때 지난 턴까지 붙은 화상이 터진다
        public static void GbBurnTick(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P) any = GbBurnUnits(X, p, LiveUnits(X.D, p)) || any;
            if (any) { Step(X, new Fx(), 420); sweep(); }
        }

        // 2098–2102 gbKegNew(X): [시한 화약]의 불붙은 화약통(다음 턴 터짐, [화상 3]) — Task 10이 앞당겨 옮김(sweep의 t.bombAt 자리 · uPostSweep의 빈 칸)
        public static CardInst GbKegNew(CombatCtx X)
        {
            var u = new CardInst { uid = TokUid(X), id = "TK-U-BOMB", item = JsNullable<ItemInst>.Null, summoned = X.turn };
            ResetTurn(X.D, u, false, X.CRULES); u.t.keep = new Keep { fuse = X.turn, face = 3, tb = true }; SetTok(X, u.uid, u.id);
            return u;
        }
    }
}
