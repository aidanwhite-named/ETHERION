using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2471–2552 (기준 커밋 b7deed93): v3.81 스페셜 아이템 능력 — SP_* 수치 · spHunt([불꽃 사냥]) · spRiposte([되받기]) · spDrain([뿌리 흡수]) ·
    //   spOverload([과부하]) · spOnKill([심판] · [포식]) · spCombatStart([밀물] · [경계의 화살]) · spMark([표식]).
    //   spDrain은 Task 9가 먼저 옮겼다(기능 열쇠 "drain"이 op drain과 [뿌리 흡수]를 함께 뜻한다).
    public static partial class Engine
    {
        // 2482 SP_GROW_CAP · SP_OVERLOAD_CAP · SP_SENTRY · SP_JUDGE
        public const int SP_GROW_CAP = 3, SP_OVERLOAD_CAP = 3, SP_SENTRY = 3, SP_JUDGE = 1;

        // 2483–2488 spHunt(X, src, tgt): [불꽃 사냥] — 화상이 붙은 상대와 맞붙으면 피해 + 그 화상 수치
        public static int SpHunt(CombatCtx X, CardInst src, CardInst tgt)
        {
            if (!AbilOf(X.D, src).huntfire || tgt == null || tgt.t == null) return 0;
            int s = tgt.t.keep != null ? tgt.t.keep.scorch ?? 0 : 0; if (!(s > 0)) return 0;
            Fl(X, tgt.uid, "불꽃 사냥 +" + s, "debuff");
            return s;
        }

        // 2489–2495 spRiposte(X, atk, def, blocked): [되받기] — 맞붙어 공격받을 때 내 방어가 막아 낸 피해만큼 공격자 체력 −(이 유닛이 쓰러져도)
        public static void SpRiposte(CombatCtx X, CardInst atk, CardInst def, int blocked)
        {
            if (!AbilOf(X.D, def).riposte || !atk.t.alive) return;
            int n = Math.Max(0, blocked); if (n == 0) return;
            int t = Hurt(X, atk, n, "되받기", src: HitSrc.NoDef);
            if (t != 0) Lg(X, "[되받기] " + C(X.D, def).name + "의 방어가 막은 " + n + "을(를) " + C(X.D, atk).name + "에게 되돌렸다");
            if (!atk.t.alive) atk.t.killer = def.uid;
        }

        // 2496–2502 spDrain(X, atk, def): [뿌리 흡수] — 이 유닛을 맞붙어 공격한 상대 체력 −1, 이 유닛 체력 +1(받은 피해가 있을 때, 살아 있으면)
        public static void SpDrain(CombatCtx X, CardInst atk, CardInst def)
        {
            if (!AbilOf(X.D, def).drain || !atk.t.alive) return;
            Hurt(X, atk, 1, "뿌리 흡수", src: HitSrc.NoDef);
            if (!atk.t.alive) atk.t.killer = def.uid;
            if (def.t.alive && def.t.dmg > 0) { def.t.dmg -= 1; Fl(X, def.uid, "뿌리 흡수 ♥+1", "heal"); }
            Lg(X, "[뿌리 흡수] " + C(X.D, def).name + "이(가) " + C(X.D, atk).name + "의 체력 1을 빨아들였다");
        }

        // 2503–2508 spOverload(X, caster): [과부하] — 내 마법이 발동할 때마다(uOnCast) 이 유닛 공격 +1(이번 턴, SP_OVERLOAD_CAP까지 — 표시는 다시 보지 않는다)
        public static void SpOverload(CombatCtx X, int caster)
        {
            foreach (var u in LiveUnits(X.D, X.P[caster]))
            {
                if (!AbilOf(X.D, u).overload || (u.t.ovl ?? 0) >= SP_OVERLOAD_CAP) continue;
                u.t.ovl = (u.t.ovl ?? 0) + 1; u.t.a += 1; Fl(X, u.uid, "과부하 ⚔+1", "buff");
            }
        }

        // 2509–2524 spOnKill(X, o, killer, v): 상대 유닛을 쓰러뜨렸을 때(연쇄 · 꿰뚫기 빼고 — killVia) — [심판] 내 생명 +SP_JUDGE(턴에 한 번) ·
        //   [포식] 살아 있으면 공격 +1 · 체력 +1(판 끝까지 keep.grow, 각 SP_GROW_CAP까지)
        public static void SpOnKill(CombatCtx X, Player o, CardInst killer, CardInst v)
        {
            if (killer == null || !string.IsNullOrEmpty(v.t.killVia)) return;
            var D = X.D; var ab = AbilOf(D, killer);
            if (ab.judge && UK(killer).judgeT != X.turn)
            {
                UK(killer).judgeT = X.turn;
                int lv = SP_JUDGE, b = o.life; o.life = Math.Min(D.RULES.lifeCap, o.life + lv);
                if (o.life > b)
                {
                    Fl(X, "life" + o.idx, "심판 +" + (o.life - b), "heal");
                    Lg(X, "[심판] " + C(D, killer).name + "이(가) " + C(D, v).name + "을(를) 쓰러뜨려 " + o.name + "의 생명 +" + (o.life - b), "good");
                }
            }
            if (ab.devour && killer.t.alive)
            {
                var k = UK(killer); if (k.grow == null) k.grow = new OrderedMap<string, int>();
                string up = "";
                int ga; k.grow.TryGetValue("a", out ga);
                if (ga < SP_GROW_CAP) { k.grow["a"] = ga + 1; killer.t.a += 1; up += "⚔+1 "; }
                int gh; k.grow.TryGetValue("h", out gh);
                if (gh < SP_GROW_CAP) { k.grow["h"] = gh + 1; killer.t.h += 1; up += "♥+1"; }
                if (up.Length > 0)
                {
                    Fl(X, killer.uid, "포식 " + up.Trim(), "buff");
                    Lg(X, "[포식] " + C(D, killer).name + "이(가) " + C(D, v).name + "을(를) 삼켜 판이 끝날 때까지 " + up.Trim(), "good");
                }
            }
        }

        // 2525–2544 spCombatStart(X): 전투가 시작될 때 — [밀물] 받은 피해가 가장 큰 아군 하나(자기 포함) 체력 +2(밀물 유닛마다) ·
        //   [경계의 화살] 이번 턴 상대 전장에 새로 놓인 유닛마다 체력 −SP_SENTRY(방어 무시, 경계 유닛마다)
        public static void SpCombatStart(CombatCtx X)
        {
            var D = X.D;
            foreach (var p in X.P)
            {
                var flows = LiveUnits(D, p).FindAll(u => AbilOf(D, u).flow);
                foreach (var f in flows)
                {
                    var hurtOnes = LiveUnits(D, p).FindAll(u => u.t.dmg > 0);
                    JsSort.Stable(hurtOnes, (a, b) => b.t.dmg - a.t.dmg);
                    var u0 = First(hurtOnes); if (u0 == null) break;
                    int n = Math.Min(2, u0.t.dmg); u0.t.dmg -= n;
                    Fl(X, u0.uid, "밀물 ♥+" + n, "heal"); Lg(X, "[밀물] " + C(D, f).name + " — " + C(D, u0).name + " 체력 +" + n, "good");
                }
                var sentries = LiveUnits(D, p).FindAll(u => AbilOf(D, u).sentry);
                if (sentries.Count == 0) continue;
                Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
                foreach (var s in sentries)
                    foreach (var u in LiveUnits(D, o))
                    {
                        if (u.summoned != X.turn) continue;
                        Hurt(X, u, SP_SENTRY, "경계의 화살", src: HitSrc.NoDef);
                        Lg(X, "[경계의 화살] " + C(D, s).name + " → 새로 놓인 " + C(D, u).name + " 체력 −" + SP_SENTRY);
                        if (!u.t.alive) u.t.killer = s.uid;
                    }
            }
        }

        // 2545–2551 spMark(X, src, tgt): [표식] — 이 유닛이 피해를 준 상대는 이번 턴 방어 −2(유닛마다 턴에 한 번, 표시가 막으면 깎이지 않음)
        public static void SpMark(CombatCtx X, CardInst src, CardInst tgt)
        {
            if (!AbilOf(X.D, src).mark || tgt == null || tgt.t == null || !tgt.t.alive || tgt.t.marked == true) return;
            tgt.t.marked = true;
            int before = tgt.t.d; tgt.t.d -= 2; ApplyFloor(tgt);
            int red = before - tgt.t.d;
            if (red > 0) { Fl(X, tgt.uid, "표식 ⛨−" + red, "debuff"); Lg(X, "[표식] " + C(X.D, src).name + "이(가) " + C(X.D, tgt).name + "에 표식 — 이번 턴 방어 −" + red); }
        }
    }
}
