using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Client
{
    // 6단계 Task 10: 판 화면(MatchScreen · PrepInput · CombatPlayer · 코인 창)이 보는 판 하나.
    //   MatchSession = 이 기기가 두는 판(컴퓨터 대전 · 다시보기 · 이어하기), OnlineSession = 서버가 갖는 판(수만 보내고 내가 볼 판을 받는다).
    //   모든 멤버는 메인 스레드에서 부르고, 알림도 메인 스레드에서 온다.
    public interface IMatchSession
    {
        Match M { get; }
        int Me { get; }
        DriverNeed Need { get; }
        bool AiThinking { get; }                       // 상대(컴퓨터 · 다른 기기)를 기다리는 중
        bool Paused { get; }
        ICombat Combat { get; }
        IReadOnlyCollection<VlogEntry> PendingAiActs { get; }   // 하나씩 보일 컴퓨터 수(온라인은 늘 null — 판을 서버 것으로 덮는다)
        VlogEntry LastAiAct { get; }
        Exception Error { get; }

        event Action Changed;
        event Action AiReady;
        event Action<ICombat> CombatStarted;
        event Action Over;
        event Action<Exception> Failed;

        void Start();
        bool Act(Func<Match, Player, bool> act);
        void Mulligan(IReadOnlyList<int> uids);
        void Ready();
        void Surrender();
        void AnswerCoin(bool reflip);
        void CombatDone();
        bool ApplyNextAiAct();
        void Pause();
        void Resume();
    }

    // 전투 한 번(화면이 재생한다): 걸음 · 들어간 다시 던지기 · 지금 사람에게 묻는 코인(온라인은 묻지 않는다 — 코인 창이 서버에 직접)
    public interface ICombat
    {
        IReadOnlyList<Step> Steps { get; }
        IReadOnlyList<VlogEntry> Flips { get; }
        CoinAsk Pending { get; }
        int PendingPlayer { get; }
        Player PendingP { get; }
    }

    // 이 기기의 전투(Core CombatRun) — 물음 · 답은 MatchSession이 CombatRun에 직접 한다
    public sealed class LocalCombat : ICombat
    {
        public readonly CombatRun Run;
        public LocalCombat(CombatRun run) { Run = run ?? throw new ArgumentNullException("run"); }
        public IReadOnlyList<Step> Steps { get { return Run.Steps; } }
        public IReadOnlyList<VlogEntry> Flips { get { return Run.Flips; } }
        public CoinAsk Pending { get { return Run.Pending; } }
        public int PendingPlayer { get { return Run.PendingPlayer; } }
        public Player PendingP { get { return Run.PendingP; } }
        public int PendingStepIndex { get { return Run.PendingStepIndex; } }
    }
}
