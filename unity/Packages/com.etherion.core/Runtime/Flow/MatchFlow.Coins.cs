using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.Rng;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 65–69 · 1672–1675 · 1977–2019 (기준 커밋 b7deed93): reflipRand · coinSwap · coinNeg · coinBad · canReflip ·
    // coinClash decide()의 컴퓨터 판단(AiWantsReflip). 그리고 헤드리스에서 코인 주인에게 묻는 길(AskCoins — 기록기 tools/oracle/record.js 125–147).
    //   기록한 코인을 다시 두는 replayCoins(1151–1164)는 MatchFlow.Replay.cs.
    //   코인 다시 던지기 = 덮어쓰기 표(over["교전:uid:동전"] = 앞면?)에 한 줄 넣고 같은 시드로 전투를 처음부터 다시 돌린다.
    //   적용한 코인 객체는 고치지 않는다(표 + 다시 돌림) — 그래서 다시 돈 기록이 곧 결과다.
    public static partial class MatchFlow
    {
        // 65–69 reflipRand(n, uid, idx): 판 시드 · 턴 · 코인 자리로 정한 다시 던지기 값(서버가 같은 값을 다시 낸다).
        //   JS는 검산 · 기록 판(verify · keepLog · replayView)이 아니거나 seed가 없으면 Math.random — C#은 늘 이 공식(seed 없으면 0, QUIRKS 의도한 차이).
        public static double ReflipRand(Match m, int n, int uid, int idx)
        {
            int seed = m.cfg != null && m.cfg.seed != null ? JsMath.ToInt32(m.cfg.seed.Value) : 0;
            return Reflip.Rand(seed, m.turn, n, uid, idx);
        }

        // 헤드리스에서 코인 주인에게 묻는 길(기록기 record.js 125–147의 replayCoins 감싸개)은 CombatRun(Flow/CombatRun.cs) — RunCombat이 그 위의 고리다.

        // 1672 coinSwap(o): 한 동전에 + · − 가 함께(맞바꿈 코인)
        public static bool CoinSwap(CoinGroup o)
        {
            bool pos = false, neg = false;
            foreach (var k in o.parts) { if (k.v > 0) pos = true; if (k.v < 0) neg = true; }
            return pos && neg;
        }

        // 1673 coinNeg(o, who): − 동전인가 — 맞바꿈 코인은 그 맞붙음에서 쓰는 몫(공격 쪽은 공격, 방어 쪽은 방어 · 체력)의 부호, 그 몫이 0이면 합의 부호
        public static bool CoinNeg(CoinGroup o, string who)
        {
            int mine = 0, all = 0;
            foreach (var k in o.parts) { all += k.v; if ((k.st == "a") == (who == "a")) mine += k.v; }
            int v = CoinSwap(o) ? mine : 0;   // (coinSwap(o) && sum(…)) || sum(() => true)
            if (v == 0) v = all;
            return v < 0;
        }

        // 1674 coinBad(o, who): 손해인 면 — + 동전은 뒷면, − 동전은 앞면
        public static bool CoinBad(CoinGroup o, string who) { return CoinNeg(o, who) ? o.heads : !o.heads; }

        // 1675 canReflip(pIdx): 그 플레이어가 있고 에테르가 1 이상
        public static bool CanReflip(Match m, int pIdx) { var p = Pl(m, pIdx); return p != null && Ether(m, p) >= 1; }

        // 1977–2019 coinClash decide()의 컴퓨터 쪽: 다시 던질 동전이 ask.idx인가.
        //   1977 정해진 방어 코인(kept)은 다시 던질 수 없다 · 1980 tails = 손해인 면이고 확률이 0과 1 사이인 동전 ·
        //   1982 tails가 없거나 canReflip이 거짓이면 넘어간다 · 1990–1992 worth가 가장 큰 동전(공격 쪽은 공격, 방어 쪽은 방어 · 체력을 먼저) ·
        //   2017 그 worth가 0 이하면 다시 던지지 않는다. 헤드리스(Headless.Play)는 부르지 않는다 — 실제로 대전하는 화면만.
        public static bool AiWantsReflip(Match m, Player p, CoinAsk ask)
        {
            if (ask.kept) return false;
            var gs = ask.groups ?? new List<CoinGroup>();
            var tails = new List<int>();
            for (int i = 0; i < gs.Count; i++) if (CoinBad(gs[i], ask.who) && gs[i].p > 0 && gs[i].p < 1) tails.Add(i);
            if (tails.Count == 0 || !CanReflip(m, p.idx)) return false;
            Func<string, int> pref = st => ask.who == "a" ? (st == "a" ? 2 : st == "h" ? 1 : 0) : (st == "d" ? 2 : st == "h" ? 2 : 0);
            Func<int, int> worth = i =>
            {
                var o = gs[i]; int g = CoinNeg(o, ask.who) ? -1 : 1, s = 0;
                foreach (var k in o.parts) s += g * k.v + (g * k.v > 0 ? pref(k.st) : 0);
                return s;
            };
            var order = new List<int>(tails);
            JsSort.Stable(order, (x, y) => worth(y) - worth(x));
            int best = order[0];
            if (worth(best) <= 0) return false;
            return gs[best].g == ask.idx;
        }
    }
}
