using System;
using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Rng;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    public enum NeedKind { Mulligan, Prep, Combat, Over }

    // 판이 지금 누구의 무엇을 기다리나. Combat · Over는 who = −1
    public struct DriverNeed : IEquatable<DriverNeed>
    {
        public NeedKind kind;
        public int who;
        public DriverNeed(NeedKind kind, int who) { this.kind = kind; this.who = who; }
        public bool Equals(DriverNeed o) { return kind == o.kind && who == o.who; }
        public override bool Equals(object o) { return o is DriverNeed d && Equals(d); }
        public override int GetHashCode() { return kind.GetHashCode() * 397 ^ who; }
        public override string ToString() { return kind + (who >= 0 ? "(" + who + ")" : ""); }
    }

    // 이어 둘 수 있는 판 진행(Unity 3단계 Task 2). 차례는 Headless.Play와 같다: 0번 멀리건 → 1번 멀리건 → (준비하는 쪽 → 준비 완료)… → 전투 → ….
    //   사람의 수: M에 MatchFlow.Act* 등으로 둔 뒤 PrepDone · Mulligan. 전투: BeginCombat → (물음에 답) → Finish.
    //   컴퓨터의 수(작업 스레드 규약): PrepareThink(메인 스레드 — 판을 살아 있는 복제본으로 뜸) → Run(아무 스레드 — 복제본에서 생각) → Apply(메인 스레드).
    //     컴퓨터의 생각도 판 난수(GRand)를 쓰고, 그 사이의 수도 판 난수를 쓴다 — 그래서 둔 수만 원본에 다시 두면 난수가 어긋난다.
    //     Apply는 생각을 마친 복제본을 판으로 삼는다(난수 상태 · uid 카운터 포함) — 원본에서 바로 생각한 것과 같은 판이 된다.
    //     Apply 뒤에는 M이 새 객체다 — 화면은 M과 그 안의 카드를 다시 읽는다.
    public sealed class MatchDriver
    {
        Mulberry32 rng;                     // 판 난수(cfg.seed) — 복제할 수 있게 직접 갖는다. 다른 난수(rand 인자)를 받으면 null(생각 복제 불가)
        readonly bool[] mulled = new bool[2];
        PendingThink pending;

        public Match M { get; private set; }

        public MatchDriver(GameData D, MatchCfg cfg, Func<double> rand = null)
        {
            if (rand == null)
            {
                if (cfg.seed == null) throw new ArgumentException("MatchDriver: cfg.seed or rand is required");
                rng = new Mulberry32(JsMath.ToInt32(cfg.seed.Value));   // = Engine.Mulberry32Of(seed) — MatchFlow.Start가 쓰는 것과 같은 난수
                rand = rng.Next;
            }
            M = MatchFlow.Start(D, cfg, rand);
        }

        public DriverNeed Need
        {
            get
            {
                if (M.phase == "over") return new DriverNeed(NeedKind.Over, -1);   // 멀리건 중 항복 등
                if (!mulled[0]) return new DriverNeed(NeedKind.Mulligan, 0);
                if (!mulled[1]) return new DriverNeed(NeedKind.Mulligan, 1);
                if (M.phase == "atkPrep" || M.phase == "defPrep") return new DriverNeed(NeedKind.Prep, MatchFlow.PrepIdx(M));
                if (M.phase == "combat") return new DriverNeed(NeedKind.Combat, -1);
                return new DriverNeed(NeedKind.Over, -1);
            }
        }

        void Expect(NeedKind k, int who)
        {
            var n = Need;
            if (n.kind != k || n.who != who) throw new InvalidOperationException("MatchDriver: waiting for " + n + ", not " + new DriverNeed(k, who));
        }

        // 멀리건: 빈 목록 = 그대로(MatchFlow.Mulligan을 부르지 않음)
        public void Mulligan(int who, IReadOnlyList<int> uids)
        {
            Expect(NeedKind.Mulligan, who);
            if (uids != null && uids.Count > 0) MatchFlow.Mulligan(M, M.players[who], uids);
            mulled[who] = true;
        }

        // 멀리건 수를 이미 M에 둔 뒤(IMoveSource · 기록 다시 두기) 끝났다고만 알린다
        public void MulliganDone(int who) { Expect(NeedKind.Mulligan, who); mulled[who] = true; }

        // 준비 완료: 판이 끝났으면 그대로(다음 Need = Over), 아니면 MatchFlow.Ready(유지비 · 다음 단계)
        public void PrepDone(int who)
        {
            if (M.phase == "over") return;   // 준비 중에 판이 끝남(항복 등) — 예전 Headless의 break와 같다
            Expect(NeedKind.Prep, who);
            MatchFlow.Ready(M, M.players[who]);
        }

        // 전투: 누구에게 코인 다시 던지기를 물을지. Finish()까지 부르면 MatchFlow.RunCombat과 같다
        public CombatRun BeginCombat(bool ask0, bool ask1)
        {
            Expect(NeedKind.Combat, -1);
            return MatchFlow.BeginCombat(M, ask0, ask1);
        }

        // 놀 수 있는 복제본: 난수 상태 · uid 카운터까지 복제하고 vlog를 켠 채로(컴퓨터의 수도 남긴다). 원본은 그대로
        public Match Snapshot()
        {
            Func<double> r;
            return SnapshotWith(out r);
        }

        Match SnapshotWith(out Func<double> next)
        {
            if (rng == null) throw new NotSupportedException("MatchDriver.Snapshot: the match uses an outside rand (cfg.rand) that cannot be cloned");
            var r2 = rng.Clone();
            next = r2.Next;
            var s = M.CloneLive(next);
            s.cfg.vlogAI = true;
            s.vlog = new List<VlogEntry>();
            snapRng = r2;
            return s;
        }
        Mulberry32 snapRng;

        // 생각할 판을 뜬다(메인 스레드 — M을 아무도 고치지 않을 때). Run은 아무 스레드에서
        public PendingThink PrepareThink(DriverNeed need)
        {
            var n = Need;
            if (!n.Equals(need) || (need.kind != NeedKind.Mulligan && need.kind != NeedKind.Prep)) throw new InvalidOperationException("MatchDriver.PrepareThink: waiting for " + n + ", not " + need);
            Func<double> next;
            var s = SnapshotWith(out next);
            pending = new PendingThink(need, s, snapRng, Canon.Write(M));
            return pending;
        }

        // 한 번에(같은 스레드): 복제본에서 그 쪽의 멀리건 또는 준비를 두고 둔 수를 돌려준다(order 포함)
        public IReadOnlyList<VlogEntry> Think(IMoveSource ai, DriverNeed need) { return PrepareThink(need).Run(ai); }

        // 생각한 수를 판에 둔다 = 생각을 마친 복제본을 판으로 삼는다. 멀리건이면 그 쪽 멀리건도 끝난다(준비는 PrepDone을 따로)
        public void Apply(DriverNeed need, IReadOnlyList<VlogEntry> acts)
        {
            var p = pending;
            if (p == null || !p.need.Equals(need) || !p.Done || !ReferenceEquals(p.Acts, acts))
                throw new InvalidOperationException("MatchDriver.Apply: no finished think for " + need + " (call PrepareThink/Run or Think first, and pass its result)");
            if (!Need.Equals(need) || Canon.Write(M) != p.before) throw new InvalidOperationException("MatchDriver.Apply: the match changed since the think for " + need);
            var s = p.snap;
            var who = M.players[need.who];
            // cfg · vlog는 원본의 것 — 생각하느라 켠 vlogAI · 복제 vlog는 버리고, 원본이 남겼을 수만 원본 vlog에 더한다
            s.cfg = M.cfg;
            s.vlog = M.vlog;
            if (M.vlog != null && (who.isAI != true || M.cfg.vlogAI == true)) foreach (var e in acts) M.vlog.Add(e.Clone());
            M = s;
            rng = p.rng;
            pending = null;
            if (need.kind == NeedKind.Mulligan) mulled[need.who] = true;
        }

        public sealed class PendingThink
        {
            internal readonly DriverNeed need;
            internal readonly Match snap;
            internal readonly Mulberry32 rng;
            internal readonly string before;
            public IReadOnlyList<VlogEntry> Acts { get; private set; }
            public bool Done { get { return Acts != null; } }

            internal PendingThink(DriverNeed need, Match snap, Mulberry32 rng, string before) { this.need = need; this.snap = snap; this.rng = rng; this.before = before; }

            public IReadOnlyList<VlogEntry> Run(IMoveSource ai)
            {
                if (Done) throw new InvalidOperationException("PendingThink.Run: already ran");
                var p = snap.players[need.who];
                if (need.kind == NeedKind.Mulligan) ai.Mulligan(snap, p); else ai.Prep(snap, p);
                Acts = new List<VlogEntry>(snap.vlog);
                return Acts;
            }
        }
    }
}
