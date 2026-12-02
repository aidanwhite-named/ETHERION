using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1344–1663 절의 일부(기준 커밋 b7deed93) — Task 10이 채운다.
    // Task 8은 바탕이 부르는 함수 가운데 유니크가 없는 전투에서도 일하는 몫만 옮겼다:
    //   uK · uHas · uSideOf · uLive · linkSoloOp(전부), uOnHit(쓰러뜨린 유닛 기록), uPreSweep(uDone · 쓰러뜨린 유닛 찾기 · 갈래 검사),
    //   uBury(소각장 · 쓰러진 기록), uPostSweep(빈 목록).
    //   유니크 갈래(불씨 · 낙인 · 세이렌 · 전리품 · 영혼 · 늑대 · 시한 화약 · 새벽 · 뿌리 · 고철)에 들어서면 던진다.
    public static partial class Engine
    {
        static Exception Todo(int line, string name, int task) { return new NotImplementedException("engine.js:" + line + " " + name + " — Task " + task); }

        // 1350 uK(u): u.t.keep = u.t.keep || {}
        public static Keep UK(CardInst u) { return u.t.keep ?? (u.t.keep = new Keep()); }

        // 1351 uHas(u, key)
        public static bool UHas(CombatCtx X, CardInst u, string key)
        {
            return u != null && IsUnit(X.D, u) && u.t != null && u.t.alive && AbilOf(X.D, u).u == key;
        }

        // 1352 uSideOf(X, u)
        public static Player USideOf(CombatCtx X, CardInst u)
        {
            foreach (var p in X.P) if (p.field.Contains(u)) return p;
            return null;
        }

        // 1353 uLive(p, key)
        public static List<CardInst> ULive(CombatCtx X, Player p, string key)
        {
            var o = new List<CardInst>();
            foreach (var u in LiveUnits(X.D, p)) if (AbilOf(X.D, u).u == key) o.Add(u);
            return o;
        }

        // 1388–1391 linkSoloOp(op): 한 대상만 치는 효과인가([강철 사슬] 나눔)
        public static bool LinkSoloOp(OpDef op)
        {
            var a = op.area;
            return a != null ? ((a.Has("n") && a.n == 1) || a.t == "behind") : (op.op == "duel" || op.op == "confuse" || op.op == "a1Hellfire");
        }

        // 1462–1470 uOnHit(X, src, tgt, got, ctr): 맞붙어 피해를 준 뒤 — 불씨 · 출혈 · 낙인, 쓰러뜨린 유닛 기록
        public static void UOnHit(CombatCtx X, CardInst src, CardInst tgt, int got, bool ctr)
        {
            if (src == null || tgt == null) return;
            if (got > 0 && tgt.t.alive && !C(X.D, tgt).tok)
            {
                if (UHas(X, src, "ember") && UK(tgt).ember.IsNullish && UK(src).emberT != X.turn) throw Todo(1465, "uOnHit [불씨 전염]", 10);
                AbBleedOn(X, src, tgt);
                if (UHas(X, src, "brand") && UK(tgt).brand != true) throw Todo(1467, "uOnHit [계약의 낙인]", 10);
            }
            if (!tgt.t.alive && src.t.alive) { tgt.t.killer = src.uid; tgt.t.killCtr = ctr; }
        }

        // 1472–1534 uPreSweep(X): 쓰러진 유닛을 치우기 전에
        public static void UPreSweep(CombatCtx X)
        {
            X.uAfter = X.uAfter ?? new List<UAfter>();
            foreach (var p in X.P)
            {
                var F = p.field;
                for (int s = 0; s < F.Count; s++)
                {
                    var v = F[s];
                    if (!IsUnit(X.D, v) || v.t.alive || v.t.uDone == true) continue;
                    v.t.uDone = true;
                    if (v.phantom == true) continue;
                    Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
                    CardInst killer = null;
                    if (v.t.killer.HasValue)
                    {
                        foreach (var x in o.field) if (x != null && x.uid == v.t.killer.Value) { killer = x; break; }
                        CardInst bs;
                        if (killer == null && v.t.bledOut == true && X.bleedSrc != null && X.bleedSrc.TryGetValue(v.t.killer.Value, out bs)) killer = bs;
                    }
                    if (killer != null && UHas(X, killer, "siren") && (UK(killer).sang ?? 0) < 1 && o.field.Contains(null) && !C(X.D, v).tok && !NwFirm(X.D, v))
                        throw Todo(1481, "uPreSweep [세이렌의 노래]", 10);
                    AbOffer(X, o, v);
                    if (killer != null && AbilOf(X.D, killer).rob && string.IsNullOrEmpty(v.t.killVia)) throw Todo(1495, "uPreSweep → abRob", 11);
                    SpOnKill(X, o, killer, v);
                    if (killer != null && killer.t.alive)
                    {
                        bool vItem = v.item.HasValue && v.item.Value != null;
                        if (UHas(X, killer, "loot") && ((!vItem && !C(X.D, v).tok) || vItem)) throw Todo(1499, "uPreSweep [전리품]", 10);
                        if (UHas(X, killer, "soul") && v.t.killCtr == true && !C(X.D, v).tok && UK(killer).soulT != X.turn) throw Todo(1519, "uPreSweep [영혼 강탈]", 10);
                        if (UHas(X, killer, "wolves")) throw Todo(1524, "uPreSweep [늑대 무리]", 10);
                    }
                    var ab = AbilOf(X.D, v).u;
                    if (ab == "timebomb") throw Todo(1528, "uPreSweep [시한 화약]", 10);
                    if (ab == "dawn") throw Todo(1529, "uPreSweep [새벽의 부활]", 10);
                    if (ab == "root" && UK(v).rooted != true && !v.t.soul.HasValue) throw Todo(1530, "uPreSweep [다시 자라는 뿌리]", 10);
                    if (!C(X.D, v).tok && ULive(X, p, "scrap").Count > 0) throw Todo(1532, "uPreSweep [고철 골렘]", 10);
                }
            }
        }

        // 1536–1554 uBury(X, v, p, bp): 쓰러진 카드를 보낸다 — 그 밖(영혼 · 뿌리 · 제물이 아닌 것)은 주인 소각장
        public static void UBury(CombatCtx X, CardInst v, Player p, Player bp)
        {
            if (v.t.soul.HasValue) throw Todo(1537, "uBury [영혼 강탈]", 10);
            if (v.t.rootNow == true) return;
            if (v.t.sacTo.HasValue) throw Todo(1545, "uBury [제물]", 10);
            bp.burn.Add(v.id); (bp.fell = bp.fell ?? new List<string>()).Add(v.id); BrokeCard(X, bp, v.id, "unit");
            X.died = X.died ?? new OrderedMap<int, List<string>>();
            List<string> dl; if (!X.died.TryGetValue(bp.idx, out dl) || dl == null) { dl = new List<string>(); X.died[bp.idx] = dl; }
            dl.Add(v.id);
        }

        // 1556–1580 uPostSweep(X): 치운 뒤 모아 둔 소환 — 모아 둔 것이 있으면 던진다
        public static bool UPostSweep(CombatCtx X)
        {
            var L = X.uAfter ?? new List<UAfter>(); X.uAfter = new List<UAfter>();
            if (L.Count > 0) throw Todo(1558, "uPostSweep", 10);
            return false;
        }
    }
}
