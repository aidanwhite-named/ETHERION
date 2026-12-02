using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1786–1903 (기준 커밋 b7deed93): v3.68 푸른비늘 인어 — MR_CALM_CUT · mrArc([마력 공격]) · mrMesmerN · mrMesmer([매혹]) ·
    //   mrCalm([바다의 보호]) · mrHeal([치유]) · MR_WET_CUT · mrWet(물의 몸) · mrNameLen ·
    //   SPELL_OPS(1846 Object.assign): randSwap · mindCapture · mrPurge · mrVeil · sortFoe.
    public static partial class Engine
    {
        // 1792
        public const int MR_CALM_CUT = 1;

        public struct Arc { public int dmg, bonus; }

        // 1793–1799 mrArc(a, d, n): [마력 공격 N]
        public static Arc MrArc(int a, int d, int n)
        {
            if (!(n > 0 && a > 0)) return new Arc { dmg = Hit(a, d), bonus = 0 };
            int bonus = Math.Min(n, Math.Max(0, d));
            return new Arc { dmg = a + bonus, bonus = bonus };
        }

        // 1803–1806 mrMesmerN(u): 유닛 카드 코인 + 장착 아이템 코인 개수(앞면 · 뒷면 상관없음)
        public static int MrMesmerN(GameData D, CardInst u)
        {
            Func<List<CoinDef>, int> n = k => { int s = 0; if (k != null) foreach (var x in k) s += x.n; return s; };
            CardDef ic = null;
            int item = u.item.HasValue && u.item.Value != null && D.CARDS.TryGetValue(u.item.Value.id, out ic) && ic != null ? n(ic.co) : 0;
            return n(C(D, u).co) + item;
        }

        // 1807–1811 mrMesmer(X, me, foe): [매혹] — 맞붙은 상대 카드의 코인 개수만큼 추가 피해
        public static int MrMesmer(CombatCtx X, CardInst me, CardInst foe)
        {
            int n = MrMesmerN(X.D, foe);
            if (n > 0) Fl(X, me.uid, "매혹 +" + n, "buff");
            return n;
        }

        // 1812–1820 mrCalm(X, u): [바다의 보호] 피해 줄임
        public static int MrCalm(CombatCtx X, CardInst u)
        {
            if (X == null || X.P == null) return 0;
            Player p = null; foreach (var q in X.P) if (q.field.Contains(u)) { p = q; break; }
            if (p == null) return 0;
            var us = p.field.FindAll(it => IsUnit(X.D, it) && it.t != null && it.t.alive); int i = us.IndexOf(u); if (i < 0) return 0;
            int cut = 0;
            for (int j = 0; j < us.Count; j++) { var v = us[j]; if (v == u) continue; int r = AbilOf(X.D, v).calm; if (r > 0 && Math.Abs(i - j) <= r) cut += MR_CALM_CUT; }
            int auCalm = u.t.au.HasValue && u.t.au.Value != null && u.t.au.Value.calm.HasValue ? u.t.au.Value.calm.Value : 0;
            return Math.Max(cut, auCalm * MR_CALM_CUT) + (u.t.calmT ?? 0) * MR_CALM_CUT;
        }

        // 1821–1833 mrHeal(X): 맞붙음(X.clash)에서 살아남은 [치유 N] 유닛이 받은 피해를 N 채운다 — 칸마다 따로
        public static void MrHeal(CombatCtx X)
        {
            var xs = X.clash; X.clash = null; if (xs == null) return;
            foreach (var u in xs)
            {
                if (u == null || u.t == null || !u.t.alive || u.t.dmg <= 0) continue;
                int n = AbilOf(X.D, u).heal; if (n == 0) continue;
                var ps = AbilPieces(X.D, u, "heal", n);
                for (int i = 0; i < ps.Count; i++)
                {
                    int m = ps[i];
                    if (u.t.dmg <= 0) continue;
                    if (i != 0) Step(X, new Fx { tgt = u.uid }, PIECE_MS);
                    int r = Math.Min(m, u.t.dmg); u.t.dmg -= r;
                    Fl(X, u.uid, "치유 +" + r, "heal"); Lg(X, "[치유] " + C(X.D, u).name + "의 체력 +" + r, "good");
                }
            }
        }

        // 1837
        public const int MR_WET_CUT = 1;

        // 1838 mrWet(u): 마렌시아의 노래(G3) 유닛 — C(u).g는 카드 데이터에 없는 열쇠라 늘 거짓, id 꼴(/(^|-)G3(-|$)/)로 본다
        public static bool MrWet(GameData D, CardInst u) { return u != null && IsUnit(D, u) && C(D, u) != null && IdHasFlag(u.id, "G3"); }

        // 1845 mrNameLen(c): 이름 글자 수(JS \s 빈칸은 빼고, UTF-16 단위)
        public static int MrNameLen(CardDef c)
        {
            var s = c.name ?? ""; int n = 0;
            foreach (var ch in s) if (!JsIsSpace(ch)) n++;
            return n;
        }

        // JS 정규식 \s(WhiteSpace · LineTerminator) — JS 함수가 아님
        static bool JsIsSpace(char ch)
        {
            int c = ch;
            switch (c)
            {
                case 0x09: case 0x0a: case 0x0b: case 0x0c: case 0x0d: case 0x20: case 0xa0: case 0x1680:
                case 0x2028: case 0x2029: case 0x202f: case 0x205f: case 0x3000: case 0xfeff:
                    return true;
            }
            return c >= 0x2000 && c <= 0x200a;
        }

        // ---------- SPELL_OPS (1846–1902) ----------

        // 1847–1852 randSwap { n }: 상대 유닛 가운데 무작위 n기의 공격과 (남은) 체력을 맞바꾼다(판 시드 RNG)
        static void RandSwap(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = LiveUnits(X.D, X.P[1 - caster]); var pick = new List<CardInst>();
            int want = op.n != 0 ? op.n : 1;
            while (L.Count > 0 && pick.Count < want) { int at = JsMath.FloorInt(X.RNG() * L.Count); pick.Add(L[at]); L.RemoveAt(at); }
            if (pick.Count == 0) { Lg(X, "공격과 체력을 바꿀 상대 유닛이 없다", "sys"); return; }
            foreach (var u in pick) SetStats(X, u, new StatNv { a = Math.Max(0, HpLeft(u)), h = Math.Max(0, u.t.a) }, "공체 교환");
        }

        // 1853–1864 mindCapture: 이 마법 바로 뒤 내 카드와 이름 글자 수가 같은 상대 카드 가운데 맨 앞 1장을 빼앗는다(유닛 · 아직 발동하지 않은 마법)
        static void MindCapture(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; var o = X.P[1 - caster];
            int s = it.echo == true ? -1 : p.field.IndexOf(it);
            var bk = s >= 0 && s + 1 < p.field.Count ? p.field[s + 1] : null;
            if (bk == null || (IsUnit(D, bk) && !(bk.t != null && bk.t.alive))) { Lg(X, "이 마법 바로 뒤에 카드가 없어 환각이 닿지 않았다", "sys"); Fl(X, it.uid, "뒤에 카드 없음", "miss"); return; }
            int n = MrNameLen(C(D, bk));
            var pend = X.pend ?? new List<PendSpell>();
            var tg = o.field.Find(c => c != null && (IsUnit(D, c) ? c.t != null && c.t.alive && !NwFirm(D, c) : pend.Exists(q => q.it == c)) && MrNameLen(C(D, c)) == n);
            if (tg == null) { Lg(X, "이름이 " + n + "글자인 상대 카드가 없어 환각이 닿지 않았다 (뒤 카드 " + C(D, bk).name + ")", "sys"); Fl(X, it.uid, n + "글자 없음", "miss"); return; }
            Lg(X, "[환각의 통제] 뒤 카드 " + C(D, bk).name + "(" + n + "글자) — 같은 글자 수의 " + C(D, tg).name + "을(를) 붙잡는다", "spell");
            bool before = o.field.Contains(tg);
            StealCard(X, caster, it, tg);
            if (before && !o.field.Contains(tg) && IsUnit(D, tg)) { tg.tokTemp = false; if (tg.t != null) tg.t.stolen = false; Fl(X, tg.uid, "포획", "debuff"); }
        }

        // 1867–1882 mrPurge { area }: 아군에게 이번 턴 [정화] — 지금 붙은 화상 · 불씨 · 계약의 낙인 · 저주를 바로 지우고, 이번 턴 [출혈]이 붙지 않는다(t.noBleed)
        static void MrPurge(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = PickTargets(X, caster, "ally", op.area ?? Area("all"), k);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            foreach (var u in L)
            {
                var gx = MergeAbil(u.t.gx.HasValue ? u.t.gx.Value : null, null); gx["purify"] = JsNumBool.FromBool(true);   // mergeAbil(u.t.gx || {}, { purify: true })
                u.t.gx = gx; u.t.noBleed = true;
                var kp = u.t.keep; var had = new List<string>();
                if (kp != null)
                {
                    if (kp.scorch > 0) { had.Add("화상 " + kp.scorch); kp.scorch = 0; kp.scorchT = JsNullable<int>.Null; kp.burns = new List<KeepMark>(); }
                    if (kp.ember.HasValue) { had.Add("불씨"); kp.ember = JsNullable<int>.Null; }   // kp.ember != null
                    if (kp.brand == true) { had.Add("낙인"); kp.brand = false; }
                    had.AddRange(A1CurseWash(u));
                }
                Fl(X, u.uid, had.Count > 0 ? "정화 · " + string.Join(" · ", had) : "정화", "heal");
                if (had.Count > 0) Lg(X, "[정화] " + C(X.D, u).name + "의 " + string.Join(" · ", had) + "을(를) 씻었다", "good");
            }
        }

        // 1885–1891 mrVeil { area, n }: 아군에게 이번 턴 [바다의 보호] — 받는 피해 −n(t.calmT, 오라가 아니라 옆으로 번지지 않는다)
        static void MrVeil(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = PickTargets(X, caster, "ally", op.area ?? Area("front", 2), k);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            int n = op.n != 0 ? op.n : 1;
            foreach (var u in L) { u.t.calmT = (u.t.calmT ?? 0) + n; Fl(X, u.uid, "바다의 보호 −" + n, "shield"); }
            Lg(X, "[물의 장막] " + string.Join(" · ", L.Select(u => C(X.D, u).name)) + " — 이번 턴 받는 피해 −" + n, "good");
        }

        // 1892–1901 sortFoe { asc, by }: 상대 유닛을 (방어 + 남은 체력)이 높은 순으로 맨 앞부터 다시 세운다([굳건] 유닛 · 마법 칸은 제자리, 같으면 원래 차례).
        //   asc: 낮은 순 · by "hp": 남은 체력만
        static void SortFoe(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var o = X.P[1 - caster]; var slots = new List<int>(); var us = new List<CardInst>();
            for (int i = 0; i < o.field.Count; i++) { var c = o.field[i]; if (IsUnit(D, c) && c.t != null && c.t.alive && !NwFirm(D, c)) { slots.Add(i); us.Add(c); } }
            if (us.Count < 2) { Lg(X, "상대 유닛이 둘보다 적어 물길이 바뀌지 않았다", "sys"); return; }
            bool byHp = op.by == "hp"; int sg = op.asc ? -1 : 1;
            Func<CardInst, int> w = u => byHp ? HpLeft(u) : u.t.d + HpLeft(u);
            var pairs = new List<(CardInst u, int i)>(); for (int i = 0; i < us.Count; i++) pairs.Add((us[i], i));
            JsSort.Stable(pairs, (a, b) => { int c = sg * (w(b.u) - w(a.u)); return c != 0 ? c : a.i - b.i; });
            var sorted = pairs.Select(x => x.u).ToList();
            for (int i = 0; i < slots.Count; i++) o.field[slots[i]] = sorted[i];
            Lg(X, "상대 유닛을 " + (byHp ? "남은 체력이" : "방어 + 체력이") + " " + (op.asc ? "낮은" : "높은") + " 순으로 다시 세웠다: " + string.Join(" → ", sorted.Select(u => C(D, u).name + "(" + w(u) + ")")), "sys");
            Fl(X, sorted[0].uid, "맨 앞으로", "debuff");
            Step(X, new Fx(), 520);
        }
    }
}
