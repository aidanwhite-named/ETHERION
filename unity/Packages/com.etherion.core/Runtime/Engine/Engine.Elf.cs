using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1986–2013 (기준 커밋 b7deed93): v3.70 바람 궁수 엘프 — SPELL_OPS(1992 Object.assign): retreat · volley.
    public static partial class Engine
    {
        // 1993–2004 retreat { ab }: 내 맨 앞 유닛(칸 순, [수호] 무시)이 내 전장 맨 뒤로 물러선다. ab가 있으면 이번 턴 그 능력(grant와 같음).
        //   내 유닛이 하나뿐이면 물러서지 않고 능력만 받는다
        static void Retreat(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; var u = First(LiveUnits(D, p));
            if (u == null) { Lg(X, "아군 유닛이 없어 물러설 자가 없다", "sys"); return; }
            if (op.ab != null) { u.t.gx = MergeAbil(u.t.gx.HasValue ? u.t.gx.Value : null, op.ab); Fl(X, u.uid, GrantLabel(op), "buff"); }
            if (LiveUnits(D, p).Count < 2) { Lg(X, C(D, u).name + " 뒤에 설 아군이 없어 물러서지 않았다", "sys"); return; }
            var xs = p.field.FindAll(c => c != null && c != u); xs.Add(u);
            var nf = new List<CardInst>(xs); while (nf.Count < D.RULES.slots) nf.Add(null);   // xs.concat(Array(RULES.slots - xs.length).fill(null))
            p.field = nf;
            if (X.pend != null) foreach (var q in X.pend) q.k = q.p.field.IndexOf(q.it) + 1;
            Fl(X, u.uid, "후퇴", "shield");
            Lg(X, "[후퇴] " + C(D, u).name + "이(가) 맨 뒤(" + xs.Count + "번 칸)로 물러섰다", "sys");
            Step(X, new Fx(), 520);
        }

        // 2005–2011 volley { x, skip }: 상대 대기열 맨 앞 skip기(기본 1)를 뺀 나머지 상대 유닛 모두에게 피해 x. [증폭]은 맞는 유닛마다
        static void Volley(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var o = X.P[1 - caster]; int amp = AmpKind(C(D, it)) ? Amplify(D, X.P[caster]) : 0;
            var L = UEyeFilter(X, o, Tail(QueueOf(D, o), op.Has("skip") ? op.skip : 1));
            if (L.Count == 0) { Lg(X, "맨 앞 뒤에 상대 유닛이 없어 화살이 닿지 않았다", "sys"); return; }
            foreach (var u in L) if (u.t.alive) Hurt(X, u, SpellDmg(X, u, JsV.Int(OpXNum(op, 2009, "volley"), "SPELL_OPS.volley op.x"), amp, false), null);
            Step(X, new Fx(), 300);
        }
    }
}
