using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2164–2230 절의 일부(기준 커밋 b7deed93) — Task 11이 채운다.
    // Task 8: nwFirm · nwFirmVs · nwHpMark · nwRegenHold 전부, nwRegenTick(regenHold 지우기 — 정답 스냅숏에 보인다)은 [재생]이 없는 길,
    //   nwPurify는 [정화] 유닛이 없는 길. 그 밖에 들어서면 던진다. Task 9: nwFirmArrange 전부(SPELL_OPS.mirror).
    public static partial class Engine
    {
        // 2176 nwFirm(u)
        public static bool NwFirm(GameData D, CardInst u) { return u != null && IsUnit(D, u) && u.t != null && AbilOf(D, u).firm; }

        // 2177 nwFirmVs(X, caster, u): 상대의 [굳건] 유닛이면 글자를 띄우고 true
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

        // 2187–2208 nwRegenTick(X): 맞붙음이 시작될 때 — regenHold를 지우고, [재생] 유닛이 있으면 던진다
        public static void NwRegenTick(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in LiveUnits(X.D, p))
            {
                var hold = u.t.regenHold; if (hold == true) u.t.regenHold = null;   // if (hold) delete u.t.regenHold
                int n0 = AbilOf(X.D, u).regen; if (!(n0 > 0)) continue;
                throw Todo(2191, "nwRegenTick [재생]", 11);
            }
        }

        // 2209–2230 nwPurify(X): 전투가 시작될 때 [정화] 유닛 — 없으면 아무 일도 없다
        public static void NwPurify(CombatCtx X)
        {
            foreach (var p in X.P)
                foreach (var u in LiveUnits(X.D, p))
                    if (AbilOf(X.D, u).purify) throw Todo(2213, "nwPurify [정화]", 11);
        }
    }
}
