using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2014–2163 (기준 커밋 b7deed93): v3.73 잿불 고블린 — 화상(keep.burns · scorch · scorchT) gbBurns · gbSync · gbBurnText · gbScorch ·
    //   [점화] gbIgnite · [화염 갑주] gbArmor · gbBurnUnits · gbBurn · gbBurnTick · 화약통 gbKegFace · gbKegNew · gbKegBurst ·
    //   SPELL_OPS(2113 Object.assign): scorch · detonate · gbKegs · gbBlast · scorchMod.
    //   gbBurns는 화상이 없는 유닛의 keep에도 burns = [] · scorch = 0 · scorchT = null을 적는다(전투마다 gbBurnTick이 부른다 — QUIRKS).
    public static partial class Engine
    {
        // gbBurnUnits가 터뜨리는 몫 하나 — keep.burns의 기록 또는 [기폭]의 덤 피해 { n, by: null, bonus: true }
        sealed class BurnHit { public int n; public JsNullable<int> by; public bool bonus; }

        // gbBurnUnits의 jobs[] — { u, go: 터질 화상, nb: 대기열 바로 앞 · 뒤 아군 }
        sealed class BurnJob { public CardInst u; public List<KeepMark> go; public List<CardInst> nb; }

        static CardInst AtOrNull(List<CardInst> L, int i) { return i >= 0 && i < L.Count ? L[i] : null; }

        // ---------- 2014–2163 ----------

        // 2023–2029 gbBurns(u): 지금 붙은 화상 목록(옛 기록 · 숫자만 고친 경우를 하나로 맞춤) — 화상이 없으면 keep을 비운 꼴로 맞춘다
        public static List<KeepMark> GbBurns(CardInst u)
        {
            var k = UK(u);
            if (!(k.scorch > 0)) { k.burns = new List<KeepMark>(); k.scorch = 0; k.scorchT = JsNullable<int>.Null; return k.burns; }
            int sum = k.burns != null ? k.burns.Sum(b => b.n) : -1;
            if (sum != k.scorch) k.burns = new List<KeepMark> { new KeepMark { n = k.scorch.Value, t = k.scorchT.HasValue ? k.scorchT.Value : -1, by = k.scorchBy.HasValue ? JsNullable<int>.Of(k.scorchBy.Value) : JsNullable<int>.Null } };
            return k.burns;
        }

        // 2030–2034 gbSync(u): burns에서 scorch(합) · scorchT(마지막으로 붙은 턴)를 다시 센다
        public static void GbSync(CardInst u)
        {
            var k = UK(u); var L = k.burns ?? new List<KeepMark>();
            k.scorch = L.Sum(b => b.n);
            if (k.scorch == 0) { k.burns = new List<KeepMark>(); k.scorchT = JsNullable<int>.Null; }
            else { int m = -1; foreach (var b in L) m = Math.Max(m, b.t); k.scorchT = m; }
        }

        // 2035 gbBurnText(u)
        public static string GbBurnText(CardInst u) { return string.Join(" · ", GbBurns(u).Select(b => "화상 " + b.n)); }

        // 2036–2043 gbScorch(X, u, n, by, cls): [화상 n]을 붙인다(마렌시아의 노래 유닛은 −1). cls: 떠오르는 글자에 덧붙일 갈래
        public static void GbScorch(CombatCtx X, CardInst u, int n, int? by, string cls = null)
        {
            if (u == null || u.t == null || !u.t.alive || !(n > 0)) return;
            if (MrWet(X.D, u))
            {
                n -= MR_WET_CUT;
                if (!(n > 0)) { Fl(X, u.uid, "물에 꺼짐", "miss"); Lg(X, "[화상] " + C(X.D, u).name + "은(는) 물의 몸이라 불이 붙지 않았다", "sys"); return; }
            }
            var L = GbBurns(u); L.Add(new KeepMark { n = n, t = X.turn, by = by.HasValue ? JsNullable<int>.Of(by.Value) : JsNullable<int>.Null }); GbSync(u);
            if (by != null) UK(u).scorchBy = by;
            Fl(X, u.uid, "화상 " + n, "debuff" + (!string.IsNullOrEmpty(cls) ? " " + cls : ""));
            Lg(X, "[화상 " + n + "] " + C(X.D, u).name + (cls == "spread" ? "에 불이 번졌다" : "") + " (" + GbBurnText(u) + ") — 다음 턴 전투가 시작될 때 터진다", "sys");
        }

        // 2044–2052 gbIgnite(X, u, tg): [점화 N] — 공격한 상대에 [화상 N](칸마다 따로)
        public static void GbIgnite(CombatCtx X, CardInst u, CardInst tg)
        {
            int n0 = AbilOf(X.D, u).ignite;
            if (!(n0 > 0) || tg == null || !tg.t.alive) return;
            var ps = AbilPieces(X.D, u, "ignite", n0);
            for (int i = 0; i < ps.Count; i++)
            {
                int n = ps[i];
                if (i != 0) Step(X, new Fx { tgt = tg.uid }, PIECE_MS);
                Lg(X, C(X.D, u).name + "의 [점화 " + n + "] → " + C(X.D, tg).name);
                GbScorch(X, tg, n, u.uid, "ignite");
            }
        }

        // 2053–2061 gbArmor(X, Au, Du): [화염 갑주 N] — 이 유닛을 맞붙어 공격한 상대에 [화상 N](원거리 공격자는 빼고, 칸마다 따로)
        public static void GbArmor(CombatCtx X, CardInst Au, CardInst Du)
        {
            int n0 = AbilOf(X.D, Du).farmor;
            if (!(n0 > 0) || !Au.t.alive || AbilOf(X.D, Au).ranged) return;
            var ps = AbilPieces(X.D, Du, "farmor", n0);
            for (int i = 0; i < ps.Count; i++)
            {
                int n = ps[i];
                if (i != 0) Step(X, new Fx { tgt = Au.uid }, PIECE_MS);
                Lg(X, "[화염 갑주 " + n + "] " + C(X.D, Du).name + "을(를) 친 " + C(X.D, Au).name + "에 불이 옮겨붙었다", "sys");
                GbScorch(X, Au, n, Du.uid, "farmor");
            }
        }

        // 2063–2085 gbBurnUnits(X, p, units, due, extra): 고른 [화상]들(due)이 체력을 깎고 꺼진 뒤, N ≥ 2면 양옆에 [화상 N−1].
        //   extra: 유닛마다 한 번 더하는 피해([기폭]). 터뜨린 유닛이 있으면 true
        public static bool GbBurnUnits(CombatCtx X, Player p, List<CardInst> units, Func<KeepMark, bool> due, int extra)
        {
            var Q = QueueOf(X.D, p); var jobs = new List<BurnJob>();
            foreach (var u in units)
            {
                if (!u.t.alive) continue;
                var L = GbBurns(u); var go = L.FindAll(b => due(b));
                if (go.Count == 0 && extra == 0) continue;
                UK(u).burns = L.FindAll(b => !go.Contains(b)); GbSync(u);
                int i = Q.IndexOf(u);
                var nb = new List<CardInst>(); foreach (var v in new[] { AtOrNull(Q, i - 1), AtOrNull(Q, i + 1) }) if (v != null) nb.Add(v);
                jobs.Add(new BurnJob { u = u, go = go, nb = nb });
            }
            foreach (var j in jobs)
            {
                var u = j.u; Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
                var hits = new List<BurnHit>();
                foreach (var b in j.go) hits.Add(new BurnHit { n = b.n, by = b.by });
                if (extra != 0) hits.Add(new BurnHit { n = extra, by = JsNullable<int>.Null, bonus = true });
                for (int i = 0; i < hits.Count; i++)
                {
                    var b = hits[i];
                    if (!u.t.alive) continue;
                    if (i != 0) Step(X, new Fx { tgt = u.uid }, PIECE_MS);
                    Lg(X, b.bonus ? "[기폭] " + C(X.D, u).name + " 체력 −" + b.n + " 더" : "[화상 " + b.n + "] " + C(X.D, u).name + "의 화상이 터졌다 — 체력 −" + b.n, "bad");
                    Hurt(X, u, b.n, "화상", src: HitSrc.NoDef);
                    if (!u.t.alive && b.by.HasValue && o != null && o.field.Exists(x => x != null && x.uid == b.by.Value)) u.t.killer = b.by.Value;
                }
            }
            foreach (var j in jobs) foreach (var b in j.go) if (b.n >= 2) foreach (var v in j.nb) GbScorch(X, v, b.n - 1, b.by.HasValue ? b.by.Value : (int?)null, "spread");
            return jobs.Count > 0;
        }

        // 2086 gbBurn(X, p, u, extra): 한 유닛의 화상을 모두 터뜨린다(옛 이름 — 다른 규칙이 부름)
        public static void GbBurn(CombatCtx X, Player p, CardInst u, int extra) { GbBurnUnits(X, p, new List<CardInst> { u }, b => true, extra); }

        // 2087–2091 gbBurnTick(X, sweep): 전투가 시작될 때 지난 턴까지 붙은 화상이 터진다
        public static void GbBurnTick(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P) any = GbBurnUnits(X, p, LiveUnits(X.D, p), b => b.t < X.turn, 0) || any;
            if (any) { Step(X, new Fx(), 420); sweep(); }
        }

        // 2094–2097 gbKegFace(X, p, keg): 화약통과 같은 칸 번호의 상대 유닛(비었거나 유닛이 아니면 null — 불발)
        public static CardInst GbKegFace(CombatCtx X, Player p, CardInst keg)
        {
            Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
            var v = AtOrNull(o.field, p.field.IndexOf(keg));
            return IsUnit(X.D, v) && v.t.alive ? v : null;
        }

        // 2098–2102 gbKegNew(X): [시한 화약]의 불붙은 화약통(다음 턴 터짐, [화상 3]) — Task 10이 앞당겨 옮김(sweep의 t.bombAt 자리 · uPostSweep의 빈 칸)
        public static CardInst GbKegNew(CombatCtx X)
        {
            var u = new CardInst { uid = TokUid(X), id = "TK-U-BOMB", item = JsNullable<ItemInst>.Null, summoned = X.turn };
            ResetTurn(X.D, u, false, X.CRULES); u.t.keep = new Keep { fuse = X.turn, face = 3, tb = true }; SetTok(X, u.uid, u.id);
            return u;
        }

        // 2103–2112 gbKegBurst(X, p, keg): 불붙은 화약통이 터진다 — 같은 칸 번호의 상대 유닛에게 [화상 face]
        public static void GbKegBurst(CombatCtx X, Player p, CardInst keg)
        {
            var k = UK(keg); Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
            var tg = GbKegFace(X, p, keg);
            var who = tg != null ? C(X.D, tg).name : "맞은 유닛 없음";
            Lg(X, k.tb == true ? "[시한 화약] 불붙은 화약통이 터졌다 → " + who : "[화약통] 불붙은 화약통이 터졌다 → " + who, "bad");
            Step(X, tg != null ? new Fx { act = keg.uid, tgt = tg.uid } : new Fx { act = keg.uid }, 360);
            if (tg != null && !UEyeDodge(X, o, tg)) GbScorch(X, tg, k.face.HasValue && k.face.Value != 0 ? k.face.Value : 3, null);
            keg.t.alive = false;
            Step(X, new Fx { act = keg.uid, hit = true }, 420);
        }

        // ---------- SPELL_OPS (2113–2162) ----------

        // 2114–2118 scorch { side, area, n }: [화상 n]
        static void Scorch(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = PickTargets(X, caster, Or(op.side, "foe"), op.area, k);
            if (Or(op.side, "foe") == "foe") L = UEyeFilter(X, X.P[1 - caster], L);
            foreach (var u in L) GbScorch(X, u, op.n != 0 ? op.n : 1, null);
        }

        // 2119–2125 detonate { bonus }: 상대 유닛의 화상을 지금 모두 터뜨린다(화상마다 피해 + 유닛마다 bonus, 번짐도 그대로)
        static void Detonate(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var o = X.P[1 - caster];
            var L = LiveUnits(X.D, o).FindAll(u => u.t.keep != null && u.t.keep.scorch > 0);
            if (L.Count == 0) { Lg(X, "화상이 붙은 상대 유닛이 없다", "sys"); return; }
            GbBurnUnits(X, o, L, b => true, op.bonus);
            Step(X, new Fx(), 360);
        }

        // 2127–2140 gbKegs { n }: 화약통 깔기 — 이 마법 자리와 아군 빈 칸마다 불붙은 화약통(다음 턴 첫 공격 전에 터져 같은 칸 번호의 상대에게 [화상 n])
        static void GbKegs(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var p = X.P[caster]; int n = 0; int face = op.n != 0 ? op.n : 3;
            int own = it.echo == true ? -1 : p.field.IndexOf(it);
            for (int s = 0; s < p.field.Count; s++)
            {
                if (p.field[s] != null && s != own) continue;
                var u = new CardInst { uid = TokUid(X), id = "TK-U-BOMB", item = JsNullable<ItemInst>.Null, summoned = X.turn };
                ResetTurn(X.D, u, false, X.CRULES); u.t.keep = new Keep { fuse = X.turn, face = face };
                if (s == own) X.tokFrom = it.uid;
                p.field[s] = u; SetTok(X, u.uid, u.id); n++;
                Fl(X, u.uid, "화약통", "buff");
            }
            Lg(X, n != 0 ? "[화약통 깔기] 불붙은 화약통 " + n + "개 — 다음 턴 첫 공격 전에 터져 같은 칸 번호의 상대 유닛에게 [화상 " + face + "]" : "화약통을 놓을 빈 칸이 없다", n != 0 ? "good" : "sys");
            if (n != 0)
            {
                var first = p.field.Find(x => x != null && x.id == "TK-U-BOMB" && x.summoned == X.turn);
                Step(X, new Fx { conjure = first != null ? first.uid : (int?)null }, 650);
            }
        }

        // 2143–2154 gbBlast { per, n }: 화약고 폭파 — 아군 화약통 N개를 모두 터뜨려 부순다. 상대 맨 앞부터 N기에게 체력 −N² · [화상 n](기본 2),
        //   아군 유닛 전체에게 체력 −N
        static void GbBlast(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; var o = X.P[1 - caster];
            var kegs = LiveUnits(D, p).FindAll(u => u.id == "TK-U-BOMB"); int n = kegs.Count;
            if (n == 0) { Lg(X, "[화약고 폭파] 터뜨릴 화약통이 없다", "sys"); return; }
            foreach (var kg in kegs) { kg.t.alive = false; Fl(X, kg.uid, "폭발", "debuff"); }
            Step(X, new Fx { shatter = kegs.Select(x => x.uid).ToList() }, 420);
            var L = UEyeFilter(X, o, Head(QueueOf(D, o), n)); var mine = LiveUnits(D, p);
            int sn = op.n != 0 ? op.n : 2; var names = string.Join(" · ", L.Select(x => C(D, x).name));
            Lg(X, "[화약고 폭파] 화약통 " + n + "개가 한꺼번에 터졌다 → " + (names.Length > 0 ? names : "맞은 상대 없음") + " 체력 −" + n * n + " · [화상 " + sn + "], 아군 전체 체력 −" + n, "bad");
            foreach (var tg in L) { if (!tg.t.alive) continue; Step(X, new Fx { tgt = tg.uid }, 220); Hurt(X, tg, n * n, "화약", src: HitSrc.NoDef); GbScorch(X, tg, sn, null); }
            foreach (var u in mine) if (u.t.alive) Hurt(X, u, n, "화약", src: HitSrc.NoDef);
            Step(X, new Fx(), 360);
        }

        // 2155–2161 scorchMod { side, area, a }: 그 범위에서 화상이 있는 유닛만 공격 +a
        static void ScorchMod(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            foreach (var u in PickTargets(X, caster, Or(op.side, "foe"), op.area, k))
            {
                if (!(u.t.keep != null && u.t.keep.scorch > 0)) continue;
                int b = u.t.a; u.t.a += op.a; ApplyFloor(u);
                int d = u.t.a - b;
                Fl(X, u.uid, d != 0 ? "⚔" + CardFns.SgnNum(d) : (u.t.floor != null && u.t.floor.a != null ? D.T.PIN_KO[u.t.floor.a.m] + " 공격" : "그대로"), d < 0 ? "debuff" : d != 0 ? "buff" : "miss");
            }
        }
    }
}
