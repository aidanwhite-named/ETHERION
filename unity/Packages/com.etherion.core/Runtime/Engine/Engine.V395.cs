using System.Collections.Generic;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2732–2970 절의 일부(기준 커밋 b7deed93) — Task 12가 채운다(천족 심판 · 엘프 혼란 · 마족 저주).
    // Task 9: a1MindEnd 전부 — SPELL_OPS.steal(1021)이 빼앗은 유닛(t.mind = "그림자 강탈")이 살아남으면 전투가 끝날 때 이것이 돌려보낸다.
    //   이 절의 나머지 가운데 바탕이 부르는 것(a1CurseWash · a1CurseTick · a1HandCurseIn · a1CurseSum · kz…)은 아직 Engine.Stubs.cs에 있다.
    public static partial class Engine
    {
        // 2907–2925 a1MindEnd(X): 정신 지배 · 그림자 강탈로 데려온 유닛 — 살아남았으면 원래 주인의 전장 맨 뒤로(칸이 없으면 그대로 두어 흩어지게)
        public static void A1MindEnd(CombatCtx X)
        {
            var D = X.D;
            bool any = false;
            foreach (var p in X.P)
                foreach (var u in new List<CardInst>(p.field))   // p.field.slice()
                {
                    if (!IsUnit(D, u) || u.t == null || !u.t.alive || !(u.t.mind.HasValue && u.t.mind.Value.Truthy)) continue;
                    Player o = null;
                    if (u.from.HasValue) foreach (var q in X.P) if (q.idx == u.from.Value) { o = q; break; }
                    if (o == null || o == p) continue;
                    string nm = u.t.mind.Value.IsString ? u.t.mind.Value.Str : "정신 지배";
                    var xs = o.field.FindAll(c => c != null);
                    if (xs.Count >= D.RULES.slots) { Lg(X, "[" + nm + "] " + C(D, u).name + "이(가) 돌아갈 칸이 없어 흩어졌다", "sys"); continue; }
                    int at = p.field.IndexOf(u); if (at >= 0) p.field[at] = null;
                    var mine = p.field.FindAll(c => c != null); while (mine.Count < D.RULES.slots) mine.Add(null); p.field = mine;
                    xs.Add(u); while (xs.Count < D.RULES.slots) xs.Add(null); o.field = xs;
                    u.from = JsNullable<int>.Null; u.tokTemp = false; u.t.stolen = false; u.t.mind = false;
                    Fl(X, u.uid, nm == "정신 지배" ? "정신 돌아옴" : "돌아감", "heal");
                    Lg(X, nm == "정신 지배" ? "[정신 지배] " + C(D, u).name + "이(가) 정신을 차리고 " + o.name + "의 전장 맨 뒤로 돌아갔다" : "[" + nm + "] " + C(D, u).name + "이(가) " + o.name + "의 전장 맨 뒤로 돌아갔다", "sys");
                    any = true;
                }
            if (any) Step(X, new Fx(), 420);
        }
    }
}
