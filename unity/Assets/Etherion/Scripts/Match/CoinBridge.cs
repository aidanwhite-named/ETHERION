using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Client
{
    // 3단계 Task 10: 코인 창(CoinFlow) ↔ 판(MatchSession · CombatRun) 잇기.
    //   창에 보일 두 쪽 자료(다시 던지기 전 면)를 만들고, 사람이 고른 것을 판의 물음(CombatRun.Pending)에 답한다.
    //   판은 동전마다 따로 묻는다(손해 동전 차례로, 처음 "예"에서 그 쪽 끝) — 창의 "gi번째 다시 굴리기"는 그 동전 물음에만 "예", 나머지는 "아니요".
    //   컴퓨터 쪽은 MatchSession이 이미 답했다(AiWantsReflip) — CombatRun.Flips에서 읽는다.
    public sealed class CoinBridge : ICoinHost
    {
        readonly IMatchSession s;
        readonly ICombat run;
        readonly int n;
        readonly int[] uid = new int[2];
        public readonly CoinSideIn[] Sides = new CoinSideIn[2];

        // script(6단계 Task 8 다시보기): 내 물음도 기록대로 먼저 답하고, 두 쪽 모두 컴퓨터처럼(창이 고른 것을 보여 주기만) 연다
        public CoinBridge(IMatchSession s, ICombat run, FxCoin c, System.Func<CoinAsk, bool> script = null)
        {
            this.s = s; this.run = run; n = c.n;
            if (script != null) while (MineHere) s.AnswerCoin(script(run.Pending));
            uid[0] = c.a; uid[1] = c.d;
            var sides = BuildSides(s, run, c, script != null);
            Sides[0] = sides[0]; Sides[1] = sides[1];
        }

        // 창에 보일 두 쪽(다시 던지기 전 면). scripted = 다시보기(두 쪽 모두 컴퓨터처럼)
        public static CoinSideIn[] BuildSides(IMatchSession s, ICombat run, FxCoin c, bool scripted)
        {
            var m = s.M;
            var outs = new CoinSideIn[2];
            for (int i = 0; i < 2; i++)
            {
                string who = i == 0 ? "a" : "d";
                int p = i == 0 ? c.pa : c.pd;
                int u0 = i == 0 ? c.a : c.d;
                var coins = (i == 0 ? c.coinsA : c.coinsD) ?? new List<ClashCoin>();
                var groups = Engine.CoinGroups(null, coins);
                // 이미 들어간 다시 던지기(컴퓨터가 먼저 답한 공격 쪽 · 먼저 온 상대 결정 등)는 손해였던 면으로 되돌려 보인다 — 창이 다시 던지는 모습을 보인다
                foreach (var f in run.Flips)
                    if (f.n == c.n && f.uid == u0)
                    {
                        var o = groups.FirstOrDefault(x => x.g == f.idx);
                        if (o != null) o.heads = MatchFlow.CoinNeg(o, who);
                    }
                var P = p >= 0 && p < m.players.Length ? m.players[p] : null;
                CardInst u; m.reg.TryGetValue(u0, out u);
                var c0 = coins.Count > 0 ? coins[0] : null;
                outs[i] = new CoinSideIn
                {
                    who = who, p = p, human = !scripted && p == s.Me, kept = i == 1 && c.keptD && coins.Count > 0,
                    name = P != null ? P.name : "", unit = u != null && m.D.CARDS.ContainsKey(u.id) ? m.D.CARDS[u.id].name : "",
                    groups = groups, canReflip = MatchFlow.CanReflip(m, p), ether = P != null ? MatchFlow.Ether(m, P) : 0,
                    clean = c0 != null && c0.clean, fate = c0 != null && c0.fate, jam = c0 != null && c0.jam, coinP = m.D.RULES.coinP,
                };
            }
            return outs;
        }

        bool MineHere { get { return run.Pending != null && run.PendingPlayer == s.Me && run.Pending.n == n; } }

        // 이 맞붙음에서 아직 남은 내 물음은 모두 "아니요"(넘김 · 창 닫기 · 다시 던지기 끔)
        public void SkipRest() { while (MineHere) s.AnswerCoin(false); }

        public bool Reflip(int side, int gi)
        {
            var g = Sides[side].groups[gi].g;
            bool said = false;
            while (MineHere) { bool yes = !said && run.Pending.idx == g && run.Pending.uid == uid[side]; s.AnswerCoin(yes); if (yes) said = true; }
            return Face(side, g);
        }

        public void Skip(int side) { SkipRest(); }

        public int CpuPick(int side, out bool heads)
        {
            SkipRest();
            heads = false;
            foreach (var f in run.Flips)
                if (f.n == n && f.uid == uid[side])
                {
                    int gi = Sides[side].groups.FindIndex(o => o.g == f.idx);
                    if (gi < 0) return -1;
                    heads = Face(side, f.idx.Value);
                    return gi;
                }
            return -1;
        }

        // 지금 기록에서 이 맞붙음 · 이 쪽 동전 g의 면
        public bool Face(int side, int g)
        {
            var st = run.Steps.FirstOrDefault(z => z.fx != null && z.fx.coin != null && z.fx.coin.n == n);
            if (st == null) return false;
            var o = Engine.CoinGroups(null, side == 0 ? st.fx.coin.coinsA : st.fx.coin.coinsD).FirstOrDefault(x => x.g == g);
            return o != null && o.heads;
        }
    }
}
