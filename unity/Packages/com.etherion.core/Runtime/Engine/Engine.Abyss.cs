using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1664–1785 절의 일부(기준 커밋 b7deed93) — Task 11이 채운다.
    // Task 8: abOn(늘 참 — ABYSS에 off가 없다) · abOwed(전투가 끝났는지 dead()가 매번 부른다) 전부,
    //   abPaid(X.paid — [피의 계약]이 없는 길) · abOfferClose(증표가 없는 길).
    public static partial class Engine
    {
        // 1667 abOn(k): ABYSS.off[k]로 끈 능력(도구 전용, 게임 데이터에는 off가 없다 — AbyssDef)
        public static bool AbOn(GameData D, string k) { return true; }

        // 1670–1673 abPaid(X, caster, n): 마법이 생명을 냈다 — 이번 턴 낸 대가(X.paid)에 더하고, [피의 계약] 유닛이 있으면 던진다
        public static void AbPaid(CombatCtx X, int caster, int n)
        {
            X.paid = X.paid ?? new[] { 0, 0 }; X.paid[caster] += n;
            foreach (var u in LiveUnits(X.D, X.P[caster])) if (AbilOf(X.D, u).pact != 0) throw Todo(1672, "abPaid [피의 계약]", 11);
        }

        // 1763–1767 abOfferClose(X, caster): 지금 마법의 [제물] 증표를 닫는다 — 증표가 없으면(제물 없는 마법) 아무 일도 없다
        public static void AbOfferClose(CombatCtx X, int caster)
        {
            var off = X.offerNow; if (off == null || off.p != caster) return;
            throw Todo(1764, "abOfferClose [제물]", 11);
        }

        // 1768–1772 abOwed(X, i): 아직 돌아올 수 있는 제물 생명
        public static int AbOwed(CombatCtx X, int i)
        {
            int n = 0;
            if (X.offers == null) return 0;
            foreach (var off in X.offers)
            {
                if (off.p != i || off.done) continue;
                bool live = false;
                foreach (var u in X.P[1 - i].field) if (IsUnit(X.D, u) && u.t.alive && off.uids.Contains(u.uid)) { live = true; break; }
                if (live) n += off.n;
            }
            return n;
        }
    }
}
