using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2636–2692 (기준 커밋 b7deed93): v3.87 바위주먹 오크 — 피의 맹세(RS-G1-2) · 원한의 일격(MG-04):
    //   g1BloodSum · g1OathSweep · g1OathEnd · SPELL_OPS(2675: g1Oath · g1Grudge).
    public static partial class Engine
    {
        // 2643 g1BloodSum(it)
        public static int G1BloodSum(CardInst it)
        {
            var b = it != null && it.t != null && it.t.keep != null ? it.t.keep.blood : null;
            int s = 0;
            if (b != null && b.v != null) foreach (var e in b.v) s += e.a;
            return s;
        }

        // 2644–2662 g1OathSweep(X): sweep 직전 — 결속한 유닛이 쓰러지면 자기 피 + 받은 피가 모두 바로 뒤(칸 순) 유닛에게 옮겨 간다.
        //   피의 값 = 그 피 주인이 쓰러질 때의 공격(0 아래는 0). JS 머리글은 "코인 몫 cb는 빼고"라고 하지만 코드는 t.a 그대로다(QUIRKS)
        public static void G1OathSweep(CombatCtx X)
        {
            if (!X.g1Oath) return;
            var D = X.D;
            foreach (var p in X.P)
            {
                var F = p.field;
                for (int s = 0; s < F.Count; s++)
                {
                    var v = F[s];
                    if (!IsUnit(D, v) || v.t == null || v.t.alive || v.phantom == true || v.t.bloodGone == true || !(v.t.blood != null && v.t.blood.Count > 0)) continue;
                    v.t.bloodGone = true;
                    foreach (var e in v.t.blood) if (e.u == v.uid && e.a.IsNullish) e.a = JsNullable<int>.Of(Math.Max(0, v.t.a));
                    CardInst w = null;
                    for (int j = s + 1; j < F.Count && w == null; j++)
                        if (IsUnit(D, F[j]) && F[j].t != null && F[j].phantom != true && F[j].tokTemp != true && F[j].t.bloodGone != true) w = F[j];
                    var L = v.t.blood; v.t.blood = new List<Blood>();
                    if (w == null) { Lg(X, "[피의 맹세] " + C(D, v).name + "의 피 " + L.Count + "개가 이어 줄 아군이 없어 흩어졌다", "sys"); continue; }
                    var nb = w.t.blood != null ? new List<Blood>(w.t.blood) : new List<Blood>(); nb.AddRange(L); w.t.blood = nb;   // (w.t.blood || []).concat(L)
                    Fl(X, w.uid, "🩸+" + L.Count, "buff blood");
                    Lg(X, "[피의 맹세] 쓰러진 " + C(D, v).name + "의 피 " + L.Count + "개가 " + C(D, w).name + "에게 옮겨 갔다 (지금 " + w.t.blood.Count + "개)", "spell");
                }
            }
        }

        // 2663–2675 g1OathEnd(X): 전투가 끝날 때 — 지난 턴 피(keep.blood)를 지우고, 살아남아 값이 있는 피를 가진 유닛은 keep.blood = { turn: 다음 턴, v }
        public static void G1OathEnd(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in p.field)
            {
                if (!IsUnit(X.D, u) || u.t == null) continue;
                var k = u.t.keep;
                if (k != null && k.blood != null && k.blood.turn <= X.turn) k.blood = null;   // delete k.blood — 지난 턴 피는 이번 턴에 썼다
                if (!u.t.alive || u.tokTemp == true || u.t.blood == null) continue;
                var got = u.t.blood.FindAll(e => !e.a.IsNullish);
                if (got.Count == 0) continue;
                UK(u).blood = new KeepBlood { turn = X.turn + 1, v = got.ConvertAll(e => new KeepBloodVal { a = e.a.Value, n = e.n }) };
                Lg(X, "[피의 맹세] " + C(X.D, u).name + "이(가) 피 " + got.Count + "개를 머금었다 — 다음 턴 공격 +" + got.Sum(e => e.a.Value)
                    + " (" + string.Join(" · ", got.Select(e => e.n + " " + e.a.Value)) + ")", "good");
            }
        }

        // ---------- SPELL_OPS (2675) ----------

        // 2676–2682 g1Oath: 방어 마법이 발동하면 그때 살아 있는 아군 유닛마다 피 하나(t.blood = [{u, n, a: null}])를 맺는다(이미 자기 피가 있으면 빼고)
        static void G1Oath(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            var L = LiveUnits(D, X.P[caster]).FindAll(u => u.phantom != true && !(u.t.blood != null && u.t.blood.Exists(e => e.u == u.uid)));
            if (L.Count == 0) { Fl(X, it.uid, "결속할 아군 없음", "miss"); Lg(X, "[피의 맹세] 결속할 아군이 없다", "sys"); return; }
            X.g1Oath = true;
            foreach (var u in L)
            {
                var nb = u.t.blood != null ? new List<Blood>(u.t.blood) : new List<Blood>();
                nb.Add(new Blood { u = u.uid, n = C(D, u).name, a = JsNullable<int>.Null });
                u.t.blood = nb; Fl(X, u.uid, "🩸 피의 결속", "buff blood");
            }
            Lg(X, "[피의 맹세] 아군 " + L.Count + "기가 피로 결속했다 — 쓰러지면 피가 뒤 아군에게 옮겨 가고, 피를 받고 살아남은 유닛은 다음 턴 그 공격만큼 강해진다", "spell");
        }

        // 2683–2690 g1Grudge { area }: 대상 아군 공격 + (내 소각장의 유닛 카드 수)
        static void G1Grudge(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; int n = 0;
            if (p.burn != null) foreach (var id in p.burn) { CardDef c; if (id != null && D.CARDS.TryGetValue(id, out c) && c != null && c.type == "unit") n++; }
            var L = PickTargets(X, caster, "ally", op.area ?? Area("back", 1), k);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            if (n == 0) { Fl(X, it.uid, "소각장에 유닛 없음", "miss"); Lg(X, "[원한의 일격] 소각장에 유닛이 없어 원한이 없다", "sys"); return; }
            foreach (var u in L) AddStat(X, u, "a", n);
            Lg(X, "[원한의 일격] 소각장의 유닛 " + n + "장 → " + string.Join(" · ", L.Select(u => C(D, u).name)) + " 공격 +" + n, "spell");
        }
    }
}
