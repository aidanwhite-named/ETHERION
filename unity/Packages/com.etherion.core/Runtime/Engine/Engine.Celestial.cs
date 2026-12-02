using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2303–2470 (기준 커밋 b7deed93): v3.77 성광 천족(무력화 · 구원 · 심판 · 응보) · v3.86 새벽빛 · 순교 —
    //   A2_ALL_ABS · a2HasAbil · a2Silence · a2SideIdx · a2Blk · a2RetribEnd · SPELL_OPS(2342: a2Hush · a2Redeem · a2Scale · a2Retrib) ·
    //   A2_LIGHT_CAP · a2LightAdd · a2LightStart · a2LightEnd · a2MartyrSweep · SPELL_OPS(2445: a2Dawn · a2Martyr).
    public static partial class Engine
    {
        // 2311 A2_ALL_ABS = Object.keys(ABIL_KEY) — Engine.Abil.cs의 ABIL_KEY_NAMES

        // 2312–2315 a2HasAbil(u): 유니크 능력 또는 ABIL_KEY 능력이 하나라도 있나(Object.values — 같은 열쇠가 두 번 있어도 some이라 같다)
        public static bool A2HasAbil(GameData D, CardInst u)
        {
            var ab = AbilOf(D, u);
            if (!string.IsNullOrEmpty(ab.u)) return true;
            foreach (var k in ABIL_KEY_VALUES) if (ab.On(k)) return true;
            return false;
        }

        // 2316–2319 a2Silence(X, u): t.off에 모든 능력 이름(이미 꺼진 것 다음에, 한 번씩) — 걸린 보호막 · 가시 · 가호 · 수호도 끈다
        public static void A2Silence(CombatCtx X, CardInst u)
        {
            var o = new List<string>();   // Array.from(new Set((u.t.off || []).concat(A2_ALL_ABS)))
            if (u.t.off.HasValue && u.t.off.Value != null) foreach (var n in u.t.off.Value) if (!o.Contains(n)) o.Add(n);
            foreach (var n in ABIL_KEY_NAMES) if (!o.Contains(n)) o.Add(n);
            u.t.off = o;
            u.t.shield = false; u.t.thorns = 0; u.t.ward = 0; u.t.taunt = false;
        }

        // 2320 a2SideIdx(X, u)
        public static int A2SideIdx(CombatCtx X, CardInst u)
        {
            for (int i = 0; i < X.P.Length; i++) if (X.P[i].field.Contains(u)) return i;
            return -1;
        }

        // 2321–2327 a2Blk(X, u, v): hurt가 부른다 — 보호막 · 가호로 막은 피해
        public static void A2Blk(CombatCtx X, CardInst u, int v)
        {
            if (!(v > 0)) return;
            int i = A2SideIdx(X, u); if (i < 0) return;
            if (X.a2Blk == null || X.a2Blk.turn != X.turn) X.a2Blk = new A2Blk { turn = X.turn, v = new[] { 0, 0 } };
            X.a2Blk.v[i] += v;
            A2LightAdd(X, i, v, "막음", u.uid);
        }

        // 2328–2341 a2RetribEnd(X, sweep): [응보의 빛] — 전투가 끝날 때 장마다 이번 턴 막은 피해를 체력이 가장 높은 상대 유닛에게 체력 −로(방어 · 보호막 무시)
        public static void A2RetribEnd(CombatCtx X, Action sweep)
        {
            var R = X.a2Ret; if (R == null) return;
            X.a2Ret = null;
            for (int i = 0; i < 2; i++)
            {
                List<int> Ri; if (!R.TryGetValue(i, out Ri) || Ri == null) continue;
                foreach (var _ in Ri)
                {
                    int x = X.a2Blk != null && X.a2Blk.turn == X.turn ? X.a2Blk.v[i] : 0;
                    var F = X.P[1 - i]; var L = LiveUnits(X.D, F);
                    JsSort.Stable(L, (a, b) => { int c = HpLeft(b) - HpLeft(a); return c != 0 ? c : ColOf(F, a) - ColOf(F, b); });
                    var tg = First(L);
                    if (x == 0 || tg == null) { Lg(X, "[응보의 빛] " + (x != 0 ? "되돌릴 상대가 없다" : "이번 턴 막은 피해가 없어 빛이 흩어졌다"), "sys"); continue; }
                    Lg(X, "[응보의 빛] " + X.P[i].name + "이(가) 이번 턴 막은 피해 " + x + " → " + C(X.D, tg).name + " 체력 −" + x, "spell");
                    tg.t.dmg += x; Fl(X, tg.uid, "응보 −" + x, "dmg big");
                    if (HpLeft(tg) <= 0) { tg.t.alive = false; LgDeath(X, tg); }
                    Step(X, new Fx { act = tg.uid }, 520);
                }
            }
            sweep();
        }

        // ---------- SPELL_OPS (2342) ----------

        // 2343–2351 a2Hush { n }: 상대 맨 앞 n기(칸 순, 아군에 [정화] 유닛이 살아 있으면 상대 전체)의 특수능력을 이번 턴 끈다
        static void A2Hush(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var F = X.P[1 - caster];
            bool pure = false; foreach (var u in LiveUnits(D, X.P[caster])) if (AbilOf(D, u).purify) { pure = true; break; }
            var L = LiveUnits(D, F); if (!pure) L = Head(L, op.n != 0 ? op.n : 2);
            L = UEyeFilter(X, F, L);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            if (pure) Lg(X, "[정화] 아군의 정화 유닛이 기도를 넓혀 상대 전체가 침묵한다", "good");
            foreach (var u in L) { A2Silence(X, u); Fl(X, u.uid, "침묵 · 능력 꺼짐", "debuff"); }
            Lg(X, "[침묵의 기도] " + string.Join(" · ", L.Select(u => C(D, u).name)) + "의 특수능력이 이번 턴 꺼졌다", "spell");
        }

        // 2352–2369 a2Redeem { into }: 아군 맨 앞 유닛보다 레벨이 낮고 특수능력이 있는 상대 유닛 중 맨 앞 1기를 이번 턴 into 카드로(t.look — 이름 · 레벨 · 스탯 · 능력),
        //   능력은 모두 끈다. 받은 피해는 그대로(새 체력에서 1은 남긴다). [저주 면역]이면 막힌다
        static void A2Redeem(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var me = First(LiveUnits(D, X.P[caster])); var F = X.P[1 - caster];
            CardDef into = null; if (op.@into != null) D.CARDS.TryGetValue(op.@into, out into);
            if (me == null || into == null) { Fl(X, it.uid, "아군 없음", "miss"); return; }
            int lv = C(D, me).lv;
            var L = UEyeFilter(X, F, LiveUnits(D, F).FindAll(u => C(D, u).lv < lv && A2HasAbil(D, u)));
            var v = First(L);
            if (v == null) { Fl(X, it.uid, "구원할 상대 없음", "miss"); Lg(X, "[구원의 빛] " + C(D, me).name + "(레벨 " + lv + ")보다 레벨이 낮고 능력이 있는 상대 유닛이 없다", "sys"); return; }
            if (v.t.@lock) { Fl(X, v.uid, "저주 면역", "miss"); return; }
            string was = C(D, v).name;
            v.t.look = op.@into;
            v.t.a = into.a; v.t.d = into.d; v.t.h = into.h; v.t.rb = new Stats { a = into.a, d = into.d, h = into.h };
            v.t.floor = FloorOf(D, v); v.t.ward = 0; v.t.wardP = new List<int>(); v.t.thorns = 0; v.t.thornsP = new List<int>(); v.t.taunt = false;
            if (v.t.dmg > v.t.h - 1) v.t.dmg = Math.Max(0, v.t.h - 1);
            A2Silence(X, v); v.t.redeemed = op.@into;
            ApplyFloor(v);
            Fl(X, v.uid, "구원 · " + into.name, "debuff");
            Lg(X, "[구원의 빛] " + was + "이(가) 이번 턴 " + into.name + "(" + into.a + "/" + into.d + "/" + into.h + ", 능력 없음)이 되었다", "spell");
        }

        // 2370–2386 a2Scale: 같은 능력 열쇠(Object.values(ABIL_KEY) 차례, u:<유니크> 포함)를 가진 상대 유닛이 둘 이상이면 그 유닛들의 공격 − 자기 레벨(0 아래로는 안 내려감).
        //   ABIL_KEY에 "arcane"이 두 번 있어 [방어 이용] 유닛 하나도 그 열쇠를 두 번 센다(QUIRKS)
        static void A2Scale(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var F = X.P[1 - caster]; var L = LiveUnits(D, F);
            var keys = new Dictionary<CardInst, List<string>>(ReferenceEqualityComparer<CardInst>.Instance);
            var cnt = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var u in L)
            {
                var ab = AbilOf(D, u); var ks = new List<string>();
                foreach (var q in ABIL_KEY_VALUES) if (ab.On(q)) ks.Add(q);
                if (!string.IsNullOrEmpty(ab.u)) ks.Add("u:" + ab.u);
                keys[u] = ks; foreach (var q in ks) { int c; cnt.TryGetValue(q, out c); cnt[q] = c + 1; }
            }
            var T = UEyeFilter(X, F, L.FindAll(u => keys[u].Exists(q => cnt[q] >= 2)));
            if (T.Count == 0) { Fl(X, it.uid, "같은 능력 없음", "miss"); Lg(X, "[심판의 저울] 같은 특수능력을 가진 상대 유닛이 둘 이상 없다", "sys"); return; }
            foreach (var u in T)
            {
                int lv = C(D, u).lv;
                if (!(u.t.a > 0)) { Fl(X, u.uid, "저울 · 그대로", "miss"); continue; }
                int b = u.t.a; u.t.a = Math.Max(0, b - lv); ApplyFloor(u);
                Fl(X, u.uid, u.t.a < b ? "⚔ −" + (b - u.t.a) + " (레벨)" : D.T.PIN_KO[u.t.floor.a.m] + " 공격", u.t.a < b ? "debuff" : "miss");
            }
            Lg(X, "[심판의 저울] " + string.Join(" · ", T.Select(u => C(D, u).name + " 공 → " + u.t.a)), "spell");
        }

        // 2387–2391 a2Retrib: [응보의 빛] 준비 — 전투가 끝날 때(a2RetribEnd) 이번 턴 막은 피해를 되돌린다(장마다 한 번)
        static void A2Retrib(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            if (X.a2Ret == null) X.a2Ret = new OrderedMap<int, List<int>>();
            List<int> R; if (!X.a2Ret.TryGetValue(caster, out R) || R == null) { R = new List<int>(); X.a2Ret[caster] = R; }
            R.Add(1);
            Fl(X, it.uid, "응보 준비", "buff");
            Lg(X, "[응보의 빛] 전투가 끝날 때 이번 턴 막은 피해만큼 되돌린다", "sys");
        }

        // 2405 A2_LIGHT_CAP
        public const int A2_LIGHT_CAP = 37;

        // 2406–2413 a2LightAdd(X, i, v, why, src): [새벽빛]이 있는 플레이어(p.light != null)만 v를 모은다(A2_LIGHT_CAP까지). 실제로 모은 몫을 돌려준다.
        //   src: 빛이 난 곳(유닛 uid · "life"+i) — 부르는 곳마다 늘 있다(JS src != null)
        public static int A2LightAdd(CombatCtx X, int i, int v, string why, JsIntStr src)
        {
            var p = i >= 0 && i < X.P.Length ? X.P[i] : null;
            if (p == null || p.light == null || !(v > 0)) return 0;
            int b = p.light.Value; p.light = Math.Min(A2_LIGHT_CAP, b + v);
            int got = p.light.Value - b;
            if (got != 0) { if (X.a2LightGot == null) X.a2LightGot = new[] { 0, 0 }; X.a2LightGot[i] += got; }
            if (got != 0) Fl(X, src, "새벽빛 +" + got, "lightmote to-" + i);
            return got;
        }

        // 2414–2416 a2LightStart(X)
        public static void A2LightStart(CombatCtx X)
        {
            X.a2LifeAt = new int?[X.P.Length];
            for (int i = 0; i < X.P.Length; i++) X.a2LifeAt[i] = X.P[i].light != null ? X.P[i].life : (int?)null;
        }

        // 2417–2426 a2LightEnd(X): 전투가 끝날 때 — 이번 턴 깎인 생명(시작 때보다 2 이상)의 절반(내림)을 모으고, 모은 빛을 기록에 적는다
        public static void A2LightEnd(CombatCtx X)
        {
            for (int i = 0; i < 2; i++)
            {
                var p = X.P[i]; if (p.light == null) continue;
                int? at = X.a2LifeAt != null ? X.a2LifeAt[i] : null;
                if (at != null && at.Value - p.life >= 2) A2LightAdd(X, i, JsMath.FloorInt((at.Value - p.life) / 2.0), "생명", "life" + i);
                int got = X.a2LightGot != null ? X.a2LightGot[i] : 0;
                if (got != 0) Lg(X, "[새벽빛] " + p.name + "이(가) 이번 턴 새벽빛 " + got + "을 모았다 (지금 " + JsV.Str(p.light) + " / " + A2_LIGHT_CAP + ")", "good");
            }
            X.a2LightGot = null;
        }

        // 2427–2444 a2MartyrSweep(X): [순교의 서약] — 이 마법 주인 쪽 유닛이 쓰러질 때마다 양옆(칸 순으로 가장 가까운 살아 있는 아군 유닛)에게 [보호막].
        //   sweep이 치우기 전에(uPreSweep 다음) 본다. 이미 보호막(true)이 있으면 그대로
        public static void A2MartyrSweep(CombatCtx X)
        {
            var M = X.a2Mar; if (M == null) return;
            var D = X.D;
            for (int i = 0; i < 2; i++)
            {
                if (!M[i]) continue;
                var p = X.P[i]; var us = p.field.FindAll(it => IsUnit(D, it) && it.t != null);
                for (int k = 0; k < us.Count; k++)
                {
                    var v = us[k];
                    if (v.t.alive || v.t.a2Mar == true || v.phantom == true) continue;
                    v.t.a2Mar = true;
                    var got = new List<CardInst>();
                    foreach (int d in new[] { -1, 1 })
                    {
                        int j = k + d; while (j >= 0 && j < us.Count && !us[j].t.alive) j += d;
                        var w = j >= 0 && j < us.Count ? us[j] : null;
                        if (w == null || w.t.shield == true) continue;
                        w.t.shield = true; got.Add(w); Fl(X, w.uid, "순교 · 보호막", "shield");
                    }
                    if (got.Count > 0) Lg(X, "[순교의 서약] 쓰러진 " + C(D, v).name + "의 빛이 " + string.Join(" · ", got.Select(w => C(D, w).name)) + "에게 [보호막]이 되었다", "good");
                }
            }
        }

        // ---------- SPELL_OPS (2445) ----------

        // 2446–2463 a2Dawn: 새벽빛을 모두 쓴다 — 새벽빛 + 내 생명이 상대보다 적은 만큼(새벽빛이 켜진 쪽만)을 상대 맨 앞 칸 유닛부터 차례로 체력 −(방어 · 보호막 무시),
        //   쓰러뜨리면 남은 몫은 다음 유닛에게. 그래도 남은 몫은 새벽빛으로 돌아온다(A2_LIGHT_CAP까지)
        static void A2Dawn(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; var F = X.P[1 - caster]; int L0 = p.light ?? 0;
            int behind = p.light == null ? 0 : Math.Max(0, F.life - p.life);
            if (L0 + behind == 0)
            {
                Fl(X, it.uid, "새벽빛 없음", "miss");
                Lg(X, "[새벽의 해방] " + (p.light == null ? "모으던 새벽빛이 없다(천족 깃발만 모은다)" : "모은 새벽빛이 0이고 생명도 밀리지 않았다"), "sys");
                return;
            }
            p.light = 0;
            int rem = L0 + behind;
            var T = UEyeFilter(X, F, LiveUnits(D, F));
            JsSort.Stable(T, (a, b) => ColOf(F, a) - ColOf(F, b));
            var hit = new List<string>();
            foreach (var tg in T)
            {
                if (rem <= 0) break;
                int x = Math.Min(rem, HpLeft(tg)); if (x <= 0) continue;
                rem -= x; tg.t.dmg += x; hit.Add(C(D, tg).name + " −" + x);
                Fl(X, tg.uid, "새벽빛 −" + x, "dmg big");
                if (HpLeft(tg) <= 0) { tg.t.alive = false; LgDeath(X, tg); }
            }
            int back = rem > 0 ? A2LightAdd(X, caster, rem, "해방", it.uid) : 0;
            Lg(X, "[새벽의 해방] 새벽빛 " + L0 + (behind != 0 ? " + 밀린 생명 " + behind : "") + "을 모두 풀었다" + (hit.Count > 0 ? " → " + string.Join(" · ", hit) : "")
                + (back != 0 ? " · 남은 빛 " + back + "은 새벽빛으로 돌아왔다" : ""), "spell");
        }

        // 2464–2468 a2Martyr: [순교의 서약] 켬 — 이번 턴(이 전투) 이 마법 주인 쪽 유닛이 쓰러질 때마다 양옆 아군에게 [보호막](a2MartyrSweep)
        static void A2Martyr(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            if (X.a2Mar == null) X.a2Mar = new[] { false, false };
            X.a2Mar[caster] = true;
            Fl(X, it.uid, "순교의 서약", "buff");
            Lg(X, "[순교의 서약] 이번 턴 아군이 쓰러질 때마다 양옆 아군에게 [보호막]", "sys");
        }
    }
}
