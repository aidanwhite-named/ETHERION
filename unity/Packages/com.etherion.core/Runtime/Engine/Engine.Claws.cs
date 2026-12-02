using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2553–2635 (기준 커밋 b7deed93): v3.82 고르바스의 발톱(G1) · 베르단의 뿔(G2) 마법 — g1VictoryEnd · SPELL_OPS(2570: g1Crouch · g1Victory · g1Ram · g2Weight) ·
    //   v3.85 이끼 덮기(CS-G2) SPELL_OPS(2622: negBuff).
    public static partial class Engine
    {
        // 2559–2569 g1VictoryEnd(X): [승전의 함성] — 전투가 끝날 때 장마다 살아남은 아군 유닛 수 × per만큼 상대 생명 −
        public static void G1VictoryEnd(CombatCtx X)
        {
            var V = X.g1Vic; if (V == null) return;
            X.g1Vic = null;
            for (int i = 0; i < 2; i++)
            {
                List<int> Vi; if (!V.TryGetValue(i, out Vi) || Vi == null) continue;
                foreach (int per in Vi)
                {
                    int alive = LiveUnits(X.D, X.P[i]).Count, n = alive * per; var o = X.P[1 - i];
                    if (n == 0) { Lg(X, "[승전의 함성] 살아남은 아군이 없어 함성이 흩어졌다", "sys"); continue; }
                    o.life -= n; Fl(X, "life" + o.idx, "함성 −" + n, "dmg big");
                    Lg(X, "[승전의 함성] 살아남은 아군 " + alive + "기 → " + o.name + " 생명 −" + n, "spell");   // n / per = 살아남은 수
                    Step(X, new Fx(), 420);
                }
            }
        }

        // ---------- SPELL_OPS (2570) ----------

        // 2573–2584 g1Crouch: v3.95 웅크린 늑대(MC-01) — 아군 유닛 전체의 공격을 이번 턴 1로 고정(pin L 1)하고, 그래서 줄어든 공격의 합 D만큼
        //   상대 유닛 전체 공격 −D(이번 턴, 0 아래로는 내리지 않음). 공격이 1 이하던 유닛은 D에 보태지 않는다
        static void G1Crouch(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var Dd = X.D; var M = LiveUnits(Dd, X.P[caster]);
            if (M.Count == 0) { Fl(X, it.uid, "아군 없음", "miss"); return; }
            var b = M.ConvertAll(u => u.t.a);
            // SPELL_OPS.pin(X, caster, it, k, { side: "ally", area: { t: "all" }, st: ["a"], m: "L", v: 1 })
            var pin = new OpDef { side = "ally", area = Area("all"), st = new JsStrOrList { IsList = true, Items = new List<string> { "a" } }, m = "L", v = 1 };
            pin.Seen("side"); pin.Seen("area"); pin.Seen("st"); pin.Seen("m"); pin.Seen("v");
            Pin(X, caster, it, k, pin);
            int D = 0; for (int i = 0; i < M.Count; i++) D += Math.Max(0, b[i] - M[i].t.a);
            if (D == 0) { Lg(X, "[웅크린 늑대] 줄어든 아군 공격이 없어 상대 공격도 그대로", "sys"); Fl(X, it.uid, "줄어든 공격 0", "miss"); return; }
            Lg(X, "[웅크린 늑대] 아군 공격이 1로 묶이며 줄어든 " + D + "만큼 상대 유닛 전체 공격 −" + D, "spell");
            Step(X, new Fx(), 260);
            var F = X.P[1 - caster];
            foreach (var v in UEyeFilter(X, F, LiveUnits(Dd, F))) { int c = Math.Min(D, Math.Max(0, v.t.a)); if (c > 0) AddStat(X, v, "a", -c); }
        }

        // 2585–2589 g1Victory { per }: [승전의 함성] 준비 — 전투가 끝날 때(g1VictoryEnd) 살아남은 아군 유닛 수 × per만큼 상대 생명 −
        static void G1Victory(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            if (X.g1Vic == null) X.g1Vic = new OrderedMap<int, List<int>>();
            List<int> V; if (!X.g1Vic.TryGetValue(caster, out V) || V == null) { V = new List<int>(); X.g1Vic[caster] = V; }
            V.Add(op.per != 0 ? op.per : 1);
            Fl(X, it.uid, "함성 준비", "buff");
            Lg(X, "[승전의 함성] 전투가 끝날 때 살아남은 아군 수만큼 상대 생명을 깎는다", "sys");
        }

        // 2590–2598 g1Ram { mul }: 아군 유닛 수 n → 상대 유닛 전체 체력 −(n × mul, [증폭]은 더함), 그 뒤 아군마다 체력 −n
        static void G1Ram(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var M = LiveUnits(D, X.P[caster]); int n = M.Count; var F = X.P[1 - caster];
            if (n == 0) { Fl(X, it.uid, "아군 없음", "miss"); return; }
            int x = n * (op.mul != 0 ? op.mul : 2), amp = AmpKind(C(D, it)) ? Amplify(D, X.P[caster]) : 0;
            Lg(X, "[몸통 박치기] 아군 " + n + "기 → 상대 유닛 전체 체력 −" + x + (amp != 0 ? " +증폭 " + amp : "") + ", 아군마다 체력 −" + n, "spell");
            foreach (var v in UEyeFilter(X, F, LiveUnits(D, F))) Hurt(X, v, SpellDmg(X, v, x, amp, false), "박치기");
            Step(X, new Fx(), 300);
            foreach (var u in M)
            {
                if (!u.t.alive) continue;
                u.t.dmg += n; Fl(X, u.uid, "박치기 ♥−" + n, "debuff");
                if (HpLeft(u) <= 0) { u.t.alive = false; LgDeath(X, u); }
            }
        }

        // 2599–2617 g2Weight { pool, tag }: 아군 유닛 남은 체력(pool "a"면 공격)의 합을 몫으로 상대 대기열 맨 앞부터 공격 → 방어 → 체력 순으로 깎는다.
        //   몫은 깎을 만큼(그 스탯 값까지) 쓰인다. 체력까지 다 깎아 쓰러뜨리면 남은 몫이 다음 유닛에게, 보호막에 막히거나 상대가 버티면 거기서 멈춘다
        static void G2Weight(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; bool byA = op.pool == "a"; string tag = !string.IsNullOrEmpty(op.tag) ? op.tag : "숲의 무게";
            int x = 0; foreach (var u in LiveUnits(D, X.P[caster])) x += Math.Max(0, byA ? u.t.a : HpLeft(u));
            if (x == 0) { Fl(X, it.uid, byA ? "아군 공격 0" : "아군 없음", "miss"); return; }
            Lg(X, "[" + tag + "] 아군 " + (byA ? "공격" : "체력") + "의 합 " + x + " → 상대 맨 앞부터 공격 → 방어 → 체력 순으로 깎는다", "spell");
            foreach (var u in QueueOf(D, X.P[1 - caster]))
            {
                if (x <= 0) break;
                foreach (var st in new[] { "a", "d" })
                {
                    int v = Math.Min(x, Math.Max(0, St(u.t, st)));
                    if (v > 0) { AddStat(X, u, st, -v); x -= v; }
                    if (x <= 0) break;
                }
                if (x <= 0) break;
                int need = HpLeft(u) + (u.t.ward != 0 && !u.t.wardUsed ? u.t.ward : 0) + (ShieldOn(u.t.shield) ? JsV.Int(Math.Ceiling(x / 2.0), "g2Weight shield") : 0);
                Hurt(X, u, x, tag);
                if (u.t.alive) break;
                x -= need; Step(X, new Fx(), 240);
            }
        }

        // ---------- SPELL_OPS (2622) ----------

        // 2623–2633 negBuff { side, area, a, d, h }: 같은 마법의 negate가 이번에 마법을 1장 이상 무효로 했으면(X.negBy[이 마법 uid]) 대상에 a · d · h를 더한다
        static void NegBuff(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            int nb;
            if (!(X.negBy != null && X.negBy.TryGetValue(it.uid, out nb) && nb > 0)) { Lg(X, C(X.D, it).name + ": 무효로 한 마법이 없어 강화도 없다", "sys"); return; }
            foreach (var u in PickTargets(X, caster, Or(op.side, "ally"), op.area ?? Area("front", 2), k))
            {
                var b0 = new Stats { a = u.t.a, d = u.t.d, h = u.t.h };
                if (op.a != 0) u.t.a += op.a; if (op.d != 0) u.t.d += op.d; if (op.h != 0) u.t.h += op.h;
                ApplyFloor(u);
                int ra = u.t.a - b0.a, rd = u.t.d - b0.d, rh = u.t.h - b0.h;
                var tx = new List<string>();
                if (ra != 0) tx.Add("⚔" + CardFns.SgnNum(ra)); if (rd != 0) tx.Add("⛨" + CardFns.SgnNum(rd)); if (rh != 0) tx.Add("♥" + CardFns.SgnNum(rh));
                if (tx.Count > 0) Fl(X, u.uid, string.Join(" ", tx), "buff");
            }
        }
    }
}
