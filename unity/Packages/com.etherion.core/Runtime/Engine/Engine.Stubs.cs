using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // 바탕(engine.js 1–863)이 부르지만 뒤 절(Task 9–12)에 있는 함수들의 자리.
    // 저마다 JS의 첫 거름(이 기능이 일할 것이 있는가)을 그대로 따져서, 일할 것이 없으면 JS와 같은 값(아무 일도 없음)을 돌려주고,
    // 있으면 NotImplementedException("engine.js:<줄> <이름> — Task N")을 던진다 — 아무 일도 없다는 가정이 틀리면 정답 비교가 깨져 드러난다.
    // 옮길 Task가 함수 몸 전체를 제 절 파일로 옮기고 여기서 지운다.
    public static partial class Engine
    {
        // ---------------- Task 9 (864–1343) ----------------
        // (addStat 899는 castSpellCore d2a가 부르므로 Engine.SpellOps.cs에 전부 옮겼다)

        // ---------------- Task 10 유니크 (1344–1663) ----------------

        // 1371–1384 uWingBlock(X, D, tg, tag): 뒤 유닛을 겨눈 [사격] · [투척]을 앞의 [날개 그늘] 유닛이 막는다
        public static bool UWingBlock(CombatCtx X, Player D, CardInst tg, string tag)
        {
            if (tg == null || !tg.t.alive) return false;
            var L = LiveUnits(X.D, D); int at = L.IndexOf(tg);
            for (int i = 0; i < L.Count; i++) if (i < at && AbilOf(X.D, L[i]).u == "wings") throw Todo(1374, "uWingBlock [날개 그늘]", 10);
            return false;
        }

        // 1392–1413 uLinkSplit(X, u, x, tag, nd): [강철 사슬] — 바로 뒤가 사슬 유닛일 때만 나눈다
        public static int ULinkSplit(CombatCtx X, CardInst u, int x, string tag, bool nd)
        {
            if (x < 2) return x;
            if (X.casting != 0 && !X.linkSolo) return x;
            var p = USideOf(X, u); if (p == null) return x;
            var L = LiveUnits(X.D, p); int at = L.IndexOf(u);
            if (at >= 0 && UHas(X, at + 1 < L.Count ? L[at + 1] : null, "link")) throw Todo(1398, "uLinkSplit [강철 사슬]", 10);
            return x;
        }

        // 1414–1420 uEyeTry(X, u): [폭풍의 눈]
        public static bool UEyeTry(CombatCtx X, CardInst u)
        {
            if (!UHas(X, u, "eye")) return false;
            throw Todo(1415, "uEyeTry [폭풍의 눈]", 10);
        }

        // 1422–1434 uEyeFilter(X, P, L): 상대 마법이 겨눈 유닛 — [마력 흡수] · [폭풍의 눈]이 없으면 그대로
        public static List<CardInst> UEyeFilter(CombatCtx X, Player P, List<CardInst> L)
        {
            if (X.eyeCast == null || L.Count == 0) return L;
            foreach (var u in L) if (UHas(X, u, "absorb") || UHas(X, u, "eye")) throw Todo(1425, "uEyeFilter [마력 흡수] · [폭풍의 눈]", 10);
            return new List<CardInst>(L);
        }

        // 1436–1440 uEyeDodge(X, P, u)
        public static bool UEyeDodge(CombatCtx X, Player P, CardInst u)
        {
            if (!UEyeTry(X, u)) return false;
            throw Todo(1437, "uEyeDodge [폭풍의 눈]", 10);
        }

        // 1442–1458 uOnCast(X, caster, it): 마법이 발동할 때 — [과부하] · [축전] · [마력 흡수] · [돌아오는 물결]
        public static void UOnCast(CombatCtx X, int caster, CardInst it)
        {
            foreach (var u in LiveUnits(X.D, X.P[caster])) if (AbilOf(X.D, u).overload && (u.t.ovl ?? 0) < 3) throw Todo(2503, "uOnCast → spOverload [과부하]", 12);
            if (ULive(X, X.P[caster], "charge").Count > 0) throw Todo(1446, "uOnCast [축전]", 10);
            if (ULive(X, X.P[1 - caster], "absorb").Count > 0) throw Todo(1447, "uOnCast [마력 흡수]", 10);
            if (ULive(X, X.P[caster], "tide").Count > 0) throw Todo(1449, "uOnCast [돌아오는 물결]", 10);
        }

        // 1582–1595 uBombs(X, sweep): 불붙은 화약통이 터진다
        public static bool UBombs(CombatCtx X, Action sweep)
        {
            foreach (var p in X.P)
                foreach (var u in p.field)
                {
                    if (!IsUnit(X.D, u) || !u.t.alive || u.id != "TK-U-BOMB") continue;
                    var k = UK(u);
                    if (k.fuse == null || k.fuse >= X.turn) continue;
                    throw Todo(1590, "uBombs [화약통]", 10);
                }
            return false;
        }

        // 1598–1640 uCombatStart(X, sweep): 뿌리 되살림 · [축전] · 불씨
        public static void UCombatStart(CombatCtx X, Action sweep)
        {
            foreach (var p in X.P)
            {
                foreach (var u in p.field)
                {
                    if (!IsUnit(X.D, u) || !u.t.alive) continue;
                    var k = UK(u);
                    if (u.id == "TK-U-ROOT" && k.born != null && k.born < X.turn && !string.IsNullOrEmpty(k.rev) && X.D.CARDS.ContainsKey(k.rev)) throw Todo(1606, "uCombatStart [다시 자라는 뿌리]", 10);
                    if (AbilOf(X.D, u).u == "charge" && (k.charge ?? 0) >= 2) throw Todo(1616, "uCombatStart [축전]", 10);
                }
                foreach (var u in p.field)
                {
                    if (!IsUnit(X.D, u) || !u.t.alive) continue;
                    var k = UK(u);
                    if (k.ember.HasValue && k.ember.Value < X.turn) throw Todo(1629, "uCombatStart [불씨 전염]", 10);
                }
            }
        }

        // 1642–1661 uCombatEnd(X, sweep): 잿빛 늑대 · [고철 골렘] · [씨앗]
        public static void UCombatEnd(CombatCtx X, Action sweep)
        {
            foreach (var p in X.P)
            {
                foreach (var u in p.field) if (IsUnit(X.D, u) && u.t.alive && u.id == "TK-U-WOLF" && (UK(u).expire ?? 0) <= X.turn) throw Todo(1646, "uCombatEnd 잿빛 늑대", 10);
                foreach (var s in ULive(X, p, "scrap")) if ((UK(s).scrap ?? 0) >= 3) throw Todo(1648, "uCombatEnd [고철 골렘]", 10);
                if (ULive(X, p, "seed").Count > 0) throw Todo(1650, "uCombatEnd [씨앗]", 10);
            }
        }

        // ---------------- Task 11 심연 · 인어 · 레어 오라 · 고블린 (1664–2230) ----------------

        // 1676–1685 abLeech(X, u, got, foeHp): [흡혈]
        public static void AbLeech(CombatCtx X, CardInst u, int got, int foeHp)
        {
            if (!(got > 0) || !u.t.alive || !AbilOf(X.D, u).leech) return;
            throw Todo(1678, "abLeech [흡혈]", 11);
        }

        // 1690–1706 abBleedOn(X, src, tgt): [출혈 N]
        public static void AbBleedOn(CombatCtx X, CardInst src, CardInst tgt)
        {
            int n = AbilOf(X.D, src).bleed;
            if (!(n > 0) || !tgt.t.alive) return;
            throw Todo(1693, "abBleedOn [출혈]", 11);
        }

        // 1709–1724 abBleedTick(X): 맞붙음이 끝난 뒤 출혈 — 출혈 유닛이 없으면 false
        public static bool AbBleedTick(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in LiveUnits(X.D, p)) if (u.t.bleed > 0) throw Todo(1712, "abBleedTick [출혈]", 11);
            return false;
        }

        // 1726–1734 abVeil(X, src, tgt, x): [그림자 걸음]
        public static int AbVeil(CombatCtx X, CardInst src, CardInst tgt, int x)
        {
            if (!(x > 0) || !tgt.t.alive || !AbilOf(X.D, tgt).veil) return x;
            throw Todo(1728, "abVeil [그림자 걸음]", 11);
        }

        // 1751–1755 abOfferOpen(X, caster, n, name): [제물] 증표를 연다(생명을 내는 마법마다)
        public static void AbOfferOpen(CombatCtx X, int caster, int n, string name) { throw Todo(1751, "abOfferOpen [제물]", 11); }

        // 1756–1762 abMark(X, u): [제물 증표]
        public static void AbMark(CombatCtx X, CardInst u)
        {
            if (X.offerNow == null) return;
            throw Todo(1757, "abMark [제물 증표]", 11);
        }

        // 1773–1785 abOffer(X, o, v): 증표 유닛이 쓰러지면 제물이 돌아온다
        public static void AbOffer(CombatCtx X, Player o, CardInst v)
        {
            var ids = v.t.sac; if (ids == null || ids.Count == 0) return;
            throw Todo(1775, "abOffer [제물]", 11);
        }

        // 1911–1975 rareAuraSync(X): 레어 오라 — 오라 유닛도 지난 몫(t.au)도 없으면 셀 것이 없다(JS 빠른 길)
        public static void RareAuraSync(CombatCtx X)
        {
            if (X == null || X.P == null) return;
            foreach (var p in X.P)
                foreach (var it in p.field)
                {
                    if (it == null || it.t == null || !IsUnit(X.D, it)) continue;
                    var g = C(X.D, it).gift;
                    if ((it.t.au.HasValue && it.t.au.Value != null) || (g != null && (g.aura > 0 || g.calm > 0))) throw Todo(1916, "rareAuraSync [레어 오라]", 11);
                }
        }

        // 1978–1983 auraFloatText(d): 보일 오라 몫이 있을 때만 불린다(rareAuraSync가 X.auraFx를 채운 뒤)
        public static string AuraFloatText(CombatCtx X, OrderedMap<string, JsNumBool> d) { throw Todo(1978, "auraFloatText", 11); }

        // 2044–2051 gbIgnite(X, u, tg): [점화 N]
        public static void GbIgnite(CombatCtx X, CardInst u, CardInst tg)
        {
            int n0 = AbilOf(X.D, u).ignite;
            if (!(n0 > 0) || tg == null || !tg.t.alive) return;
            throw Todo(2046, "gbIgnite [점화]", 11);
        }

        // 2053–2061 gbArmor(X, Au, Du): [화염 갑주 N]
        public static void GbArmor(CombatCtx X, CardInst Au, CardInst Du)
        {
            int n0 = AbilOf(X.D, Du).farmor;
            if (!(n0 > 0) || !Au.t.alive || AbilOf(X.D, Au).ranged) return;
            throw Todo(2055, "gbArmor [화염 갑주]", 11);
        }

        // 2098–2102 gbKegNew(X): [시한 화약]의 불붙은 화약통(sweep이 t.bombAt 유닛 자리에)
        public static CardInst GbKegNew(CombatCtx X) { throw Todo(2098, "gbKegNew [시한 화약]", 11); }

        // ---------------- Task 12 (2231–3048) ----------------

        // 2328–2340 a2RetribEnd(X, sweep): [응보의 빛]
        public static void A2RetribEnd(CombatCtx X, Action sweep)
        {
            if (X.a2Ret == null) return;
            throw Todo(2329, "a2RetribEnd [응보의 빛]", 12);
        }

        // 2427–2445 a2MartyrSweep(X): [순교]
        public static void A2MartyrSweep(CombatCtx X)
        {
            if (X.a2Mar == null) return;
            throw Todo(2428, "a2MartyrSweep [순교]", 12);
        }

        // 2483–2488 spHunt(X, src, tgt): [불꽃 사냥]
        public static int SpHunt(CombatCtx X, CardInst src, CardInst tgt)
        {
            if (!AbilOf(X.D, src).huntfire || tgt == null || tgt.t == null) return 0;
            int s = tgt.t.keep != null && tgt.t.keep.scorch.HasValue ? tgt.t.keep.scorch.Value : 0; if (!(s > 0)) return 0;
            throw Todo(2485, "spHunt [불꽃 사냥]", 12);
        }

        // 2489–2495 spRiposte(X, atk, def, blocked): [되받기]
        public static void SpRiposte(CombatCtx X, CardInst atk, CardInst def, int blocked)
        {
            if (!AbilOf(X.D, def).riposte || !atk.t.alive) return;
            int n = Math.Max(0, blocked); if (n == 0) return;
            throw Todo(2491, "spRiposte [되받기]", 12);
        }

        // 2496–2502 spDrain(X, atk, def): [뿌리 흡수]
        public static void SpDrain(CombatCtx X, CardInst atk, CardInst def)
        {
            if (!AbilOf(X.D, def).drain || !atk.t.alive) return;
            throw Todo(2497, "spDrain [뿌리 흡수]", 12);
        }

        // 2509–2524 spOnKill(X, o, killer, v): [심판] · [포식]
        public static void SpOnKill(CombatCtx X, Player o, CardInst killer, CardInst v)
        {
            if (killer == null || !string.IsNullOrEmpty(v.t.killVia)) return;
            var ab = AbilOf(X.D, killer);
            if (ab.judge && UK(killer).judgeT != X.turn) throw Todo(2512, "spOnKill [심판]", 12);
            if (ab.devour && killer.t.alive) throw Todo(2517, "spOnKill [포식]", 12);
        }

        // 2525–2544 spCombatStart(X): [밀물] · [경계의 화살]
        public static void SpCombatStart(CombatCtx X)
        {
            foreach (var p in X.P)
            {
                foreach (var f in LiveUnits(X.D, p))
                {
                    if (!AbilOf(X.D, f).flow) continue;
                    foreach (var u in LiveUnits(X.D, p)) if (u.t.dmg > 0) throw Todo(2530, "spCombatStart [밀물]", 12);
                    break;   // 다친 유닛이 없으면 break(JS: if (!u) break)
                }
                bool sentry = false;
                foreach (var u in LiveUnits(X.D, p)) if (AbilOf(X.D, u).sentry) { sentry = true; break; }
                if (!sentry) continue;
                Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
                foreach (var u in LiveUnits(X.D, o)) if (u.summoned == X.turn) throw Todo(2538, "spCombatStart [경계의 화살]", 12);
            }
        }

        // 2545–2551 spMark(X, src, tgt): [표식]
        public static void SpMark(CombatCtx X, CardInst src, CardInst tgt)
        {
            if (!AbilOf(X.D, src).mark || tgt == null || tgt.t == null || !tgt.t.alive || tgt.t.marked == true) return;
            throw Todo(2547, "spMark [표식]", 12);
        }

        // 2559–2568 g1VictoryEnd(X): [승전의 함성]
        public static void G1VictoryEnd(CombatCtx X)
        {
            if (X.g1Vic == null) return;
            throw Todo(2560, "g1VictoryEnd [승전의 함성]", 12);
        }

        // 2644–2662 g1OathSweep(X): [피의 맹세]
        public static void G1OathSweep(CombatCtx X)
        {
            if (!X.g1Oath) return;
            throw Todo(2645, "g1OathSweep [피의 맹세]", 12);
        }

        // 2739–2743 a2WoundLight(X, u, v): [성흔]
        public static void A2WoundLight(CombatCtx X, CardInst u, int v)
        {
            if (X.a2Wound == null || !(v > 0)) return;
            var p = USideOf(X, u); int i = p != null ? Array.IndexOf(X.P, p) : -1;
            if (i >= 0 && X.a2Wound[i]) throw Todo(2742, "a2WoundLight [성흔]", 12);
        }

        // 2846–2852 a1CurseWash(u): [정화] · [저주 면역] — 걸린 저주가 없으면 빈 목록
        public static List<string> A1CurseWash(CardInst u)
        {
            var k = u != null && u.t != null ? u.t.keep : null;
            if (k == null || !(k.curse.HasValue && k.curse.Value != null)) return new List<string>();
            throw Todo(2849, "a1CurseWash [저주]", 12);
        }

        // 2853–2887 a1CurseTick(X, sweep): 걸린 저주가 발동한다
        public static void A1CurseTick(CombatCtx X, Action sweep)
        {
            foreach (var p in X.P)
                foreach (var u in LiveUnits(X.D, p))
                    if (u.t.keep != null && u.t.keep.curse.HasValue && u.t.keep.curse.Value != null) throw Todo(2859, "a1CurseTick [저주]", 12);
        }

        // 2890–2897 a1HandCurseIn(it): 핸드에서 걸린 저주(it.hc)를 keep.curse로(resetTurn이 부른다)
        public static void A1HandCurseIn(CardInst it)
        {
            if (it == null || it.hc == null || it.t == null) return;
            throw Todo(2891, "a1HandCurseIn [저주]", 12);
        }

        // 2899–2904 a1CurseSum(p): 컴퓨터 판단 — 걸린 저주의 무게
        public static double A1CurseSum(GameData D, Player p)
        {
            foreach (var u in p.field)
                if (IsUnit(D, u) && u.t != null && u.t.alive && u.t.keep != null && u.t.keep.curse.HasValue && u.t.keep.curse.Value != null)
                    throw Todo(2901, "a1CurseSum [저주]", 12);
            return 0;
        }

        // 2907–2925 a1MindEnd(X): 정신 지배로 데려온 유닛을 돌려보낸다
        public static void A1MindEnd(CombatCtx X)
        {
            foreach (var p in X.P)
                foreach (var u in p.field)
                    if (IsUnit(X.D, u) && u.t != null && u.t.alive && u.t.mind.HasValue && u.t.mind.Value.Truthy) throw Todo(2910, "a1MindEnd [정신 지배]", 12);
        }

        // 2978–2982 kzConduct(X, src, tgt): [전도]
        public static int KzConduct(CombatCtx X, CardInst src, CardInst tgt)
        {
            if (!AbilOf(X.D, src).conduct || tgt == null || tgt.t == null || tgt.t.zap != true) return 0;
            throw Todo(2980, "kzConduct [전도]", 12);
        }

        // 2983–2990 kzShock(X, Au, Du): [감전 N]
        public static void KzShock(CombatCtx X, CardInst Au, CardInst Du)
        {
            int n = AbilOf(X.D, Du).shock;
            if (!(n > 0) || !Au.t.alive) return;
            throw Todo(2985, "kzShock [감전]", 12);
        }

        // 3011–3022 mrTideStart(X): [물때 N]
        public static void MrTideStart(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in LiveUnits(X.D, p)) if (AbilOf(X.D, u).tidal > 0) throw Todo(3014, "mrTideStart [물때]", 12);
        }

        // 3023–3040 mrSwell(X): [너울]
        public static void MrSwell(CombatCtx X)
        {
            var xs = X.clash; if (xs == null) return;
            var Au = xs[0]; var Du = xs[1];
            if (Au == null || Du == null || Du.t == null || !Du.t.alive || !AbilOf(X.D, Au).swell) return;
            throw Todo(3026, "mrSwell [너울]", 12);
        }
    }
}
