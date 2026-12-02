using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 727–829 (기준 커밋 b7deed93): ownerOf · runCombatCore(한 턴의 전투 전체)
    public static partial class Engine
    {
        // 732 ownerOf(X, it, p): 빼앗긴 카드(from)는 원래 주인에게
        public static Player OwnerOf(CombatCtx X, CardInst it, Player p)
        {
            if (it != null && it.from.HasValue)
            {
                foreach (var q in X.P) if (q.idx == it.from.Value) return q;
                return p;
            }
            return p;
        }

        // 733–829 runCombatCore(X): 직접 공격 피해 합을 돌려준다
        public static int RunCombatCore(CombatCtx X)
        {
            var Dd = X.D;
            var A = X.P[X.ai]; var D = X.P[1 - X.ai];
            var pend = new List<PendSpell>();
            X.pend = pend; X.A = A;
            foreach (var (p, who) in new[] { (A, "atk"), (D, "def") })
                for (int i = 0; i < p.field.Count; i++) { var it = p.field[i]; if (IsSpell(Dd, it)) pend.Add(new PendSpell { p = p, it = it, who = who, k = i + 1 }); }
            var acted = new HashSet<CardInst>(ReferenceEqualityComparer<CardInst>.Instance);
            Func<bool> dead = () => X.P.Any(p => p.life + AbOwed(X, p.idx) < 0);
            Func<PendSpell, bool> ready = q =>
            {
                if (C(Dd, q.it).opening) return true;
                if (q.who == "atk")
                {
                    for (int i = 0; i < A.field.Count; i++) { var u = A.field[i]; if (!(!IsUnit(Dd, u) || i + 1 >= q.k || acted.Contains(u) || !u.t.alive)) return false; }
                    return true;
                }
                for (int i = 0; i < D.field.Count; i++) { var u = D.field[i]; if (IsUnit(Dd, u) && u.t.alive && i + 1 < q.k) return false; }
                return true;
            };
            // 749–763 sweep(extraUids, dur): 쓰러진 카드를 치우고 좌측 정렬, 치운 게 있으면 한 수
            Action<List<int>, int> sweep = null;
            sweep = (extraUids, dur) =>
            {
                var gone = extraUids != null ? new List<int>(extraUids) : new List<int>();
                UPreSweep(X);
                A2MartyrSweep(X);
                G1OathSweep(X);
                foreach (var p in X.P)
                {
                    for (int s = 0; s < p.field.Count; s++)
                    {
                        var it = p.field[s];
                        if (!(IsUnit(Dd, it) && !it.t.alive)) continue;
                        gone.Add(it.uid);
                        p.field[s] = it.t.bombAt == true ? GbKegNew(X) : null;
                        var bp = OwnerOf(X, it, p);
                        if (it.phantom == true) { }
                        else if (!C(Dd, it).tok) UBury(X, it, p, bp);
                        else if (it.t.keep != null && !string.IsNullOrEmpty(it.t.keep.rev)) { bp.burn.Add(it.t.keep.rev); BrokeCard(X, bp, it.t.keep.rev, "unit"); }
                        if (it.item.HasValue && it.item.Value != null)
                        {
                            var item = it.item.Value;
                            var ip = bp;
                            if (item.from.HasValue) { ip = null; foreach (var q in X.P) if (q.idx == item.from.Value) { ip = q; break; } if (ip == null) ip = bp; }
                            ip.burn.Add(item.id); BrokeCard(X, ip, item.id, "item");
                        }
                    }
                    var xs = p.field.Where(c => c != null).ToList();
                    while (xs.Count < Dd.RULES.slots) xs.Add(null);
                    p.field = xs;
                }
                foreach (var q in pend) q.k = q.p.field.IndexOf(q.it) + 1;
                RareAuraSync(X);
                if (gone.Count > 0) Step(X, new Fx { shatter = gone }, dur != 0 ? dur : 520);
                if (UPostSweep(X)) foreach (var q in pend) q.k = q.p.field.IndexOf(q.it) + 1;
            };
            Action sweep0 = () => sweep(null, 0);
            // 765–783 fire(all): 같은 때 양쪽 마법이 모두 발동할 수 있으면 번갈아(공격 → 방어 → …)
            Action<bool> fire = all =>
            {
                string last = null;
                for (;;)
                {
                    PendSpell q = null;
                    Func<string, List<PendSpell>> L = w =>
                    {
                        var r = pend.Where(z => z.who == w && (all || ready(z))).ToList();
                        JsSort.Stable(r, (a, b) => a.k - b.k);
                        return r;
                    };
                    var La = L("atk"); var Ld = L("def");
                    if (La.Count > 0 && Ld.Count > 0) q = last == "atk" ? Ld[0] : La[0];
                    else q = La.Count > 0 ? La[0] : Ld.Count > 0 ? Ld[0] : null;
                    if (q != null) last = q.who;
                    if (q == null || dead()) return;
                    pend.RemoveAt(pend.IndexOf(q));
                    Step(X, new Fx { act = q.it.uid, reveal = q.it.uid }, 950);
                    CastSpell(X, q.p.idx, q.it, q.k);
                    Step(X, new Fx { spell = q.it.id, shown = q.it.uid }, 800);
                    int s = q.p.field.IndexOf(q.it); if (s >= 0) q.p.field[s] = null;
                    var bp = OwnerOf(X, q.it, q.p); bp.burn.Add(q.it.id); BrokeCard(X, bp, q.it.id, "spell");
                    sweep(new List<int> { q.it.uid }, 560);
                }
            };
            RareAuraSync(X);
            A2LightStart(X);
            ShieldCoinsAtCombat(X);
            NwPurify(X);
            A1CurseTick(X, sweep0);
            SpCombatStart(X);
            MrTideStart(X);
            UCombatStart(X, sweep0);
            GbBurnTick(X, sweep0);
            fire(false);
            if (!dead() && UBombs(X, sweep0)) fire(false);
            for (;;)
            {
                if (dead()) break;
                CardInst Au = null;
                foreach (var u in A.field) if (IsUnit(Dd, u) && u.t.alive && !acted.Contains(u)) { Au = u; break; }
                if (Au == null) break;
                acted.Add(Au);
                if (!Au.t.rest && !C(Dd, Au).still)
                {
                    if (AbilOf(Dd, Au).snipe != 0) { SnipeOne(X, Au); sweep0(); if (dead()) break; }
                    if (Au.t.alive && QueueOf(Dd, D).Count > 0) NwRegenTick(X);
                    if (Au.t.alive)
                    {
                        bool clash = QueueOf(Dd, D).Count > 0;
                        X.clash = null; AttackOne(X, Au); MrSwell(X); MrHeal(X); sweep0();
                        if (dead()) break;
                        if (clash && AbBleedTick(X)) { sweep0(); if (dead()) break; }
                    }
                }
                fire(false);
            }
            if (dead()) { Lg(X, "생명이 다해 전투가 그 자리에서 끝났다", "bad"); Step(X, new Fx(), 300); return X.direct; }
            fire(true);
            sweep0();
            G1VictoryEnd(X);
            A2RetribEnd(X, sweep0);
            A2LightEnd(X);
            UCombatEnd(X, sweep0);
            KzShockEnd(X);
            G1OathEnd(X);
            A1MindEnd(X);
            bool fade = false;
            foreach (var p in X.P) foreach (var u in p.field)
                if (IsUnit(Dd, u) && u.tokTemp == true && u.t.alive)
                {
                    u.t.alive = false; fade = true;
                    Lg(X, u.from.HasValue ? "빼앗은 " + C(Dd, u).name + "이(가) 그림자로 흩어져 원래 주인의 소각장으로 갔다" : C(Dd, u).name + "이(가) 사라졌다", "sys");
                }
            if (fade) sweep0();
            Step(X, new Fx(), 300);
            return X.direct;
        }
    }
}
