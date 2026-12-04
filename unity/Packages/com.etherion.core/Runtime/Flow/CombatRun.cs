using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // 전투 한 번을 멈췄다 이어 가며 돌린다(Unity 3단계 Task 2): 코인 다시 던지기를 물을 때마다 멈추고(Pending) 답(Answer)을 받는다.
    //   MatchFlow.RunCombat은 이 위의 고리다 — 묻는 차례 · 건너뛰는 조건 · 기록(vrec) · 다시 돌림(replayCoins)은 예전 AskCoins와 한 글자씩 같다:
    //   맞붙음 번호(n) 오름차순, 공격 쪽("a") → 방어 쪽("d"). 묻는 때마다 지금 기록에서 그 맞붙음을 다시 찾는다.
    //   묻지 않는 쪽: 물을 사람이 없음(ask0 · ask1 거짓) · 이미 정해진 방어 코인(keptD) · 에테르 1 아래.
    //   물을 동전: 확률이 0과 1 사이이고 손해인 면(coinBad)인 것, 동전 번호 차례로 — 처음 "예"인 동전 하나만 다시 던진다(교전마다 한 번).
    //   cfg.replay가 있으면 묻지 않고 기록한 코인을 다시 둔다(replayCoins).
    public sealed class CombatRun
    {
        readonly Match m;
        readonly bool ask0, ask1;
        readonly long seed;
        readonly Player[] start;
        readonly OrderedMap<string, bool> over = new OrderedMap<string, bool>();
        readonly Func<(List<Step> rec, CombatCtx X)> run;
        List<Step> rec;
        CombatCtx X;
        bool finished;

        // 묻는 자리(AskCoins의 반복 상태)
        int lastN, n, whoIdx, gi;
        List<CoinGroup> groups;
        int pi, uid;
        Player P;

        public IReadOnlyList<Step> Steps { get { return rec; } }
        // 이 전투에서 들어간 다시 던지기(물음에 "예"한 차례대로) — 화면이 누가 어느 동전을 다시 던졌는지 보인다(Unity 3단계 Task 10). 판 셈에는 쓰지 않는다
        public IReadOnlyList<VlogEntry> Flips { get { return flips; } }
        readonly List<VlogEntry> flips = new List<VlogEntry>();
        public CoinAsk Pending { get; private set; }
        public int PendingPlayer { get { return Pending == null ? -1 : pi; } }
        public Player PendingP { get { return Pending == null ? null : P; } }
        // Steps에서 Pending의 맞붙음(n)을 가진 첫 fx.coin 걸음 — 화면은 거기까지 재생하고 묻는다
        public int PendingStepIndex { get { return Pending == null ? -1 : rec.FindIndex(z => z.fx.coin != null && z.fx.coin.n == Pending.n); } }

        // game.js 446–465: 전투 시드 = (GRand() × 2^32) >>> 0 · 시작 상태를 떠 두고(start) 매번 그것을 다시 복제해 엔진을 돌린다
        internal CombatRun(Match m, bool ask0, bool ask1)
        {
            this.m = m; this.ask0 = ask0; this.ask1 = ask1;
            seed = JsMath.ToUint32(m.GRand() * 4294967296.0);
            start = new Player[m.players.Length];
            for (int i = 0; i < start.Length; i++) start[i] = MatchFlow.CloneForCombat(m.players[i]);
            run = () =>
            {
                var rec0 = new List<Step>();
                var Pc = new Player[start.Length];
                for (int i = 0; i < Pc.Length; i++) Pc[i] = MatchFlow.CloneForCombat(start[i]);
                var X0 = Engine.Ctx(m.D, Pc, m.attacker, m.turn, rec0, new CtxOpts { seed = seed, over = over, rules = m.rules, crules = MatchFlow.Crules(m), gameRand = m.GRand });
                Engine.RunCombatCore(X0);
                Engine.ResetRng(X0);
                return (rec0, X0);
            };
            (rec, X) = run();
            if (m.cfg.replay != null) { (rec, X) = MatchFlow.ReplayCoins(m, m.cfg.replayAll, rec, X, run, over); return; }
            if (!ask0 && !ask1) return;
            Advance();
        }

        // 다음 물음까지 간다(없으면 Pending = null)
        void Advance()
        {
            Pending = null;
            for (; ; )
            {
                if (n == 0)
                {
                    var first = rec.Find(z => z.fx.coin != null && z.fx.coin.n > lastN);
                    if (first == null) return;
                    n = first.fx.coin.n; whoIdx = 0; groups = null;
                }
                if (whoIdx > 1) { lastN = n; n = 0; continue; }
                string who = whoIdx == 0 ? "a" : "d";
                if (groups == null)
                {
                    int nn = n;
                    var st = rec.Find(z => z.fx.coin != null && z.fx.coin.n == nn);
                    if (st == null) throw new InvalidOperationException("coin clash " + n + " vanished after a reflip (record.js 133 TypeError)");
                    var c = st.fx.coin;
                    pi = who == "a" ? c.pa : c.pd;
                    bool asks = pi == 0 ? ask0 : pi == 1 ? ask1 : false;
                    P = MatchFlow.Pl(m, pi);
                    if (!asks || P == null || (who == "d" && c.keptD) || MatchFlow.Ether(m, P) < 1) { whoIdx++; continue; }
                    uid = who == "a" ? c.a : c.d;
                    groups = Engine.CoinGroups(X, who == "a" ? c.coinsA : c.coinsD);
                    gi = 0;
                }
                for (; gi < groups.Count; gi++)
                {
                    var o = groups[gi];
                    if (!(o.p > 0 && o.p < 1 && MatchFlow.CoinBad(o, who))) continue;
                    // kept는 늘 거짓 — 정해진 방어 코인(keptD)은 위에서 이미 건너뛰었다(묻지 않는다). 참은 화면 coinClash(1813)를 옮기는 쪽만 둔다
                    Pending = new CoinAsk { turn = m.turn, n = n, uid = uid, idx = o.g, who = who, groups = groups, kept = false };
                    return;
                }
                whoIdx++; groups = null;
            }
        }

        // 지금 물음에 답한다. 예 → vrec({ t: "coin", turn, n, p, uid, idx })(game.js 529)하고 그 한 줄로 replayCoins, 그 쪽(이 맞붙음)은 끝.
        public void Answer(bool reflip)
        {
            if (Pending == null) throw new InvalidOperationException("CombatRun.Answer: no pending coin question");
            if (!reflip) { gi++; Advance(); return; }
            var pick = groups[gi];
            var e = new VlogEntry { t = "coin", turn = m.turn, n = n, p = pi, uid = uid, idx = pick.g };
            MatchFlow.Vrec(m, e);
            flips.Add(e);
            int spent = MatchFlow.P0(P.spent);
            (rec, X) = MatchFlow.ReplayCoins(m, new List<VlogEntry> { e }, rec, X, run, over);
            if (MatchFlow.P0(P.spent) != spent + 1) throw new InvalidOperationException("coin reflip " + n + ":" + uid + ":" + pick.g + " was not applied");
            whoIdx++; groups = null;
            Advance();
        }

        // game.js 544–565: 마지막 판 그림 입히기 → 핸드로 온 카드 → 부서진 카드 · 쓰러뜨린 수 → 전장 정렬 → 승패 → 다음 턴
        public CombatResult Finish()
        {
            if (Pending != null) throw new InvalidOperationException("CombatRun.Finish: a coin question is still pending");
            if (finished) throw new InvalidOperationException("CombatRun.Finish: already finished");
            finished = true;
            if (rec.Count > 0) MatchFlow.ApplySnap(m, rec[rec.Count - 1].snap);
            // [영혼 강탈] 빼앗은 카드 · [돌아오는 물결] 소각장에서 꺼낸 카드는 핸드로(전투 복제본에 모아 둔 것)
            for (int i = 0; i < X.P.Length; i++)
            {
                var q = X.P[i]; var p = m.players[i];
                if (q.gain != null) foreach (var id in q.gain) p.hand.Add(MatchFlow.MkInst(m, id));
                if (q.back != null) foreach (var id in q.back) p.hand.Add(MatchFlow.MkInst(m, id));
            }
            if (m.broken != null) foreach (var b in X.broken) m.broken.Add(b.id);
            if (m.kills != null) foreach (var b in X.broken) if (b.how == "unit" && (b.p == 0 || b.p == 1)) m.kills[1 - b.p]++;
            var res = new CombatResult { steps = rec, seed = seed, start = start };
            MatchFlow.CompactFields(m);   // 턴이 끝나면 전장을 항상 좌측부터 정렬한다
            if (MatchFlow.CheckEnd(m)) return res;
            m.turn++; m.attacker = 1 - m.attacker;
            MatchFlow.BeginTurn(m);
            return res;
        }
    }
}
