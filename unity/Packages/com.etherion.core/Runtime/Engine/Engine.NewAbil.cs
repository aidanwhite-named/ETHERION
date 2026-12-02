using System;
using System.Collections.Generic;
using System.Globalization;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2164–2230 (기준 커밋 b7deed93): v3.74 새 능력 — nwFirm · nwFirmVs([굳건]) · nwFirmArrange · nwHpMark · nwRegenHold ·
    //   nwRegenTick([재생 N]) · nwPurify([정화]). [방패 반격](bash)은 attackOne, [수호](taunt)는 resetTurn에 있다.
    //   nwPurify가 부르는 a2LightAdd([새벽빛]) · a1CurseWash([저주])는 Task 12 몫 — 일할 것이 있으면 그쪽 자리가 던진다.
    public static partial class Engine
    {
        // 2175 nwFirm(u)
        public static bool NwFirm(GameData D, CardInst u) { return u != null && IsUnit(D, u) && u.t != null && AbilOf(D, u).firm; }

        // 2176 nwFirmVs(X, caster, u): 상대의 [굳건] 유닛이면 글자를 띄우고 true
        public static bool NwFirmVs(CombatCtx X, int caster, CardInst u)
        {
            if (!(NwFirm(X.D, u) && !X.P[caster].field.Contains(u))) return false;
            Fl(X, u.uid, "굳건", "shield block"); return true;
        }

        // 2178–2184 nwFirmArrange(old, want): 새 배치 want를 쓰되 [굳건] 유닛은 old 칸 그대로 두고, 나머지 카드를 want 차례대로 빈 칸에 채운다
        //   (Task 9가 옮김 — SPELL_OPS.mirror가 부른다)
        public static List<CardInst> NwFirmArrange(GameData D, List<CardInst> old, List<CardInst> want)
        {
            if (!old.Exists(c => NwFirm(D, c))) return want;
            var res = new List<CardInst>(); foreach (var c in old) res.Add(null);
            var rest = want.FindAll(c => c != null && !(NwFirm(D, c) && old.Contains(c)));
            for (int i = 0; i < old.Count; i++) if (NwFirm(D, old[i])) res[i] = old[i];
            for (int i = 0; i < res.Count && rest.Count > 0; i++) if (res[i] == null) { res[i] = rest[0]; rest.RemoveAt(0); }
            return res;
        }

        // 2185 nwHpMark(X): 살아 있는 유닛마다 남은 체력(Map — 넣은 차례, 같은 유닛이면 값만 바꿈)
        public static List<(CardInst u, int h)> NwHpMark(CombatCtx X)
        {
            var m = new List<(CardInst u, int h)>();
            foreach (var p in X.P) foreach (var u in LiveUnits(X.D, p))
            {
                int at = m.FindIndex(e => ReferenceEquals(e.u, u));
                if (at >= 0) m[at] = (u, HpLeft(u)); else m.Add((u, HpLeft(u)));
            }
            return m;
        }

        // 2186 nwRegenHold(m)
        public static void NwRegenHold(List<(CardInst u, int h)> m)
        {
            foreach (var (u, h) in m) if (u.t != null && u.t.alive && HpLeft(u) < h) u.t.regenHold = true;
        }

        // 2187–2208 nwRegenTick(X): 맞붙음이 하나 시작될 때마다 [재생 N] 유닛이 받은 피해를 N 채우고, 깎인 방어를 N 되돌린다(카드 기준 t.rb.d까지).
        //   화상 · 불씨가 붙어 있으면 멈추고, 마법에 체력이 깎인 직후(regenHold)면 한 번 쉰다. 칸마다 따로
        public static void NwRegenTick(CombatCtx X)
        {
            var D = X.D;
            bool any = false;
            foreach (var p in X.P) foreach (var u in LiveUnits(D, p))
            {
                bool hold = u.t.regenHold == true; if (hold) u.t.regenHold = null;   // if (hold) delete u.t.regenHold — 마법 바로 다음 맞붙음 한 번만 쉰다
                int n0 = AbilOf(D, u).regen; if (!(n0 > 0)) continue;
                var k = u.t.keep ?? new Keep();
                if (k.scorch > 0 || k.ember.HasValue) { if (u.t.dmg > 0 || u.t.d < u.t.rb.d) Fl(X, u.uid, "불길 · 재생 멈춤", "miss"); continue; }   // k.ember != null
                if (hold) { if (u.t.dmg > 0 || u.t.d < u.t.rb.d) Lg(X, "[재생] " + C(D, u).name + " — 마법에 체력이 깎인 직후라 이번 맞붙음은 쉰다", "sys"); continue; }
                bool capH = !(u.t.floor != null && u.t.floor.h != null && !u.t.floor.h.hi.IsNullish);
                int done = 0;
                foreach (var n in AbilPieces(D, u, "regen", n0))
                {
                    int h = capH ? Math.Min(n, u.t.dmg) : 0, d = Math.Max(0, Math.Min(n, u.t.rb.d - u.t.d));
                    if (h == 0 && d == 0) break;
                    if (done++ != 0) Step(X, new Fx { tgt = u.uid }, PIECE_MS);
                    u.t.dmg -= h; if (d != 0) { u.t.d += d; ApplyFloor(u); }
                    Fl(X, u.uid, "재생" + (h != 0 ? " ♥+" + h : "") + (d != 0 ? " ⛨+" + d : ""), "heal");
                    Lg(X, "[재생 " + n + "] " + C(D, u).name + (h != 0 ? " 체력 +" + h : "") + (d != 0 ? " 방어 +" + d : ""), "good");
                    any = true;
                }
            }
            if (any) Step(X, new Fx(), 300);
        }

        // 2209–2229 nwPurify(X): 전투가 시작될 때(불씨 · 화상이 타기 전) [정화] 유닛 자신의 화상 · 불씨 · 계약의 낙인 · 저주를 지운다.
        //   살아 있는 [정화] 유닛 하나마다, 그리고 씻은 것 하나마다 [새벽빛] +1(a2LightAdd — [새벽빛]이 없는 플레이어면 0)
        public static void NwPurify(CombatCtx X)
        {
            var D = X.D;
            foreach (var p in X.P)
            {
                var us = LiveUnits(D, p); JsSort.Stable(us, (a, b) => ColOf(p, a) - ColOf(p, b));
                var hit = new List<CardInst>();   // new Set() — 넣은 차례, 같은 유닛은 한 번
                foreach (var u in us) if (AbilOf(D, u).purify && !hit.Contains(u)) hit.Add(u);
                int pi = Array.IndexOf(X.P, p);
                {
                    int got = 0; foreach (var u in hit) got += A2LightAdd(X, pi, 1, "정화 유닛", u.uid);
                    if (got != 0) Lg(X, "[새벽빛] [정화] 유닛 " + hit.Count + "기 — 새벽빛 +" + got + " (" + (p.light.HasValue ? p.light.Value.ToString(CultureInfo.InvariantCulture) : "null") + ")", "good");
                }
                foreach (var v in hit)
                {
                    var k = v.t.keep; if (k == null) continue;
                    var had = new List<string>();
                    if (k.scorch > 0) { had.Add("화상 " + k.scorch); k.scorch = 0; k.scorchT = JsNullable<int>.Null; }
                    if (k.ember.HasValue) { had.Add("불씨"); k.ember = JsNullable<int>.Null; }   // k.ember != null
                    if (k.brand == true) { had.Add("낙인"); k.brand = false; }
                    had.AddRange(A1CurseWash(v));
                    if (had.Count == 0) continue;
                    A2LightAdd(X, pi, had.Count, "정화", v.uid);
                    Fl(X, v.uid, "정화", "heal");
                    Lg(X, "[정화] " + C(D, v).name + "의 " + string.Join(" · ", had) + "을(를) 지웠다", "good");
                }
            }
        }
    }
}
