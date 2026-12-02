using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2231–2302 (기준 커밋 b7deed93): v3.75 · v3.76 이끼 트롤 — SPELL_OPS(2235 · 2264 Object.assign): armorCrush · hpGather · hpSlam, trHpTop.
    public static partial class Engine
    {
        // 2236–2251 armorCrush { area: { t: "maxD" | "all", n }, need, mul, base, min, zero }: 상대 유닛에게 그 유닛 방어에 비례한 피해(방어로 막지 못함).
        //   피해 = base + mul × 지금 방어(min보다 작으면 min). zero = 피해 뒤 그 유닛 방어를 이번 턴 0으로([저주 면역]이면 방어는 그대로)
        static void ArmorCrush(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var P = X.P[1 - caster]; var ar = op.area ?? Area("maxD", 1);
            var L = LiveUnits(D, P).FindAll(u => Math.Max(0, u.t.d) >= op.need);
            if (ar.t == "maxD")
            {
                JsSort.Stable(L, (x, y) => { int c = y.t.d - x.t.d; if (c != 0) return c; c = C(D, y).lv - C(D, x).lv; if (c != 0) return c; return ColOf(P, x) - ColOf(P, y); });
                L = Head(L, ar.n != 0 ? ar.n : 1);
            }
            L = UEyeFilter(X, P, L);
            if (L.Count == 0) { Fl(X, it.uid, "조일 갑옷 없음", "miss"); Lg(X, "방어를 가진 상대 유닛이 없어 덩굴이 헛돌았다", "sys"); return; }
            foreach (var u in L)
            {
                int d = Math.Max(0, u.t.d), x = Math.Max(op.min, op.@base + (op.mul != 0 ? op.mul : 1) * d);
                Lg(X, "[갑옷 조이기] " + C(D, u).name + "(방 " + d + ") → 피해 " + x);
                if (x > 0) Hurt(X, u, x, "조이기");
                if (op.zero && u.t.alive && d > 0)
                {
                    if (u.t.@lock) Fl(X, u.uid, "저주 면역", "miss");
                    else { u.t.d = 0; ApplyFloor(u); Fl(X, u.uid, u.t.d > 0 ? D.T.PIN_KO[u.t.floor.d.m] : "방어 0", u.t.d > 0 ? "miss" : "debuff"); }
                }
            }
        }

        // 2263 trHpTop(P): 남은 체력이 가장 높은 아군 유닛(같으면 앞 칸)
        public static CardInst TrHpTop(GameData D, Player P)
        {
            var L = LiveUnits(D, P);
            JsSort.Stable(L, (x, y) => { int c = HpLeft(y) - HpLeft(x); return c != 0 ? c : ColOf(P, x) - ColOf(P, y); });
            return First(L);
        }

        // 2265–2279 hpGather { bonus, taunt }: 체력이 가장 높은 아군 1기가 받는 쪽 — 나머지 아군은 남은 체력이 1이 되고(줄어든 만큼은 받은 피해),
        //   줄어든 체력의 합 + (내준 유닛 수 × bonus)를 받는 쪽 체력에 더한다(t.sap에도 적는다). taunt = 받는 쪽이 이번 턴 [수호]
        static void HpGather(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var P = X.P[caster]; var top = TrHpTop(D, P);
            if (top == null) { Fl(X, it.uid, "아군 없음", "miss"); return; }
            int sum = 0, cnt = 0;
            foreach (var u in LiveUnits(D, P))
            {
                if (u == top) continue;
                int x = HpLeft(u) - 1; if (x <= 0) continue;
                u.t.dmg += x; sum += x; cnt++;
                Fl(X, u.uid, "♥ → 1", "debuff");
            }
            int add = sum + cnt * op.bonus;
            Lg(X, "[수액 몰아주기] 아군 " + cnt + "기의 체력 " + sum + (op.bonus != 0 ? " + " + cnt * op.bonus : "") + " → " + C(D, top).name + " 체력 +" + add, "spell");
            if (add > 0) { top.t.h += add; top.t.sap = (top.t.sap ?? 0) + add; ApplyFloor(top); Fl(X, top.uid, "♥+" + add, "buff"); }
            if (op.taunt) { top.t.taunt = true; Fl(X, top.uid, "수호", "buff"); }
        }

        // 2280–2300 hpSlam { half, need } · { sapMul }(예전 꼴): 체력이 가장 높은 아군 1기의 체력으로 방어가 need 이상인 상대 유닛마다 피해(방어로 막지 못함).
        //   half: 그 아군 체력이 절반(내림)이 되고 줄어든 만큼 상대마다 체력 −. 아니면 남은 체력(+ 몰아 받은 몫 × (sapMul − 1)) ÷ 상대 수(내림)씩, 그 아군은 체력 1
        static void HpSlam(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var me = TrHpTop(D, X.P[caster]); var F = X.P[1 - caster];
            var L = UEyeFilter(X, F, LiveUnits(D, F).FindAll(u => Math.Max(0, u.t.d) >= op.need));
            if (me == null || L.Count == 0) { Fl(X, it.uid, me != null ? "칠 상대 없음" : "아군 없음", "miss"); return; }
            int hp = HpLeft(me);
            if (op.half)
            {
                int y = hp - JsMath.FloorInt(hp / 2.0);
                Lg(X, "[고목 내려찍기] " + C(D, me).name + "의 체력 " + hp + " → " + (hp - y) + " · 줄어든 " + y + "만큼 상대 " + L.Count + "기 체력 −" + y, "spell");
                me.t.sap = 0;
                if (y > 0) { me.t.dmg += y; Fl(X, me.uid, "♥−" + y, "debuff"); }
                Step(X, new Fx { act = me.uid }, 300);
                if (y > 0) foreach (var u in L) Hurt(X, u, y, "내려찍기");
                return;
            }
            int sap = Math.Min(hp, me.t.sap ?? 0) * ((op.sapMul != 0 ? op.sapMul : 1) - 1), x = JsMath.FloorInt(1.0 * (hp + sap) / L.Count);
            Lg(X, "[고목 내려찍기] " + C(D, me).name + "의 체력 " + hp + (sap != 0 ? " + 몰아 받은 몫 " + sap + " 더" : "") + " ÷ 상대 " + L.Count + "기 → 한 기마다 피해 " + x, "spell");
            me.t.sap = 0;
            if (hp > 1) { me.t.dmg += hp - 1; Fl(X, me.uid, "♥ → 1", "debuff"); }
            Step(X, new Fx { act = me.uid }, 300);
            if (x > 0) foreach (var u in L) Hurt(X, u, x, "내려찍기");
        }
    }
}
