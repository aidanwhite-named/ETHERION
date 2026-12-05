using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Client
{
    // 판 하나(3단계 Task 3). 화면은 이것만 보고 그린다 — 규칙은 Core(MatchDriver · CombatRun)가 정한다.
    //   모든 공개 멤버는 메인 스레드에서 부른다. 알림(Changed · AiReady · CombatStarted · Over)도 메인 스레드에서 온다.
    //   컴퓨터 차례: MatchDriver.PrepareThink(메인)로 판을 살아 있는 복제본으로 뜨고, Task.Run 작업 스레드에서 그 복제본으로 생각한 뒤,
    //     post로 메인 스레드에 돌아와 PendingAiActs에 둔다. 화면이 ApplyNextAiAct로 하나씩 꺼내며 연출하고, 다 꺼내면 세션이 다음으로 간다.
    //   한 번만 적용: 생각마다 세대 번호(gen)를 둔다. 지금 세대가 아니거나 이미 받은 세대의 결과는 버린다(같은 결과가 두 번 옴 · 항복 뒤에 옴).
    //     Pause 동안 온 결과는 붙잡아 두었다가 Resume에서 한 번 보인다. Pause 동안에는 새 생각을 시작하지 않는다.
    //   컴퓨터 수의 판 상태: 생각을 마친 복제본을 판으로 삼는 것이 Core 규약이라(MatchDriver.Apply — 판 난수가 생각 중에도 쓰인다),
    //     첫 ApplyNextAiAct에서 M이 그 컴퓨터 차례가 끝난 판으로 바뀐다. 화면은 자기가 보던 판에서 수 목록(LastAiAct)을 따라 연출한다.
    //   코인 다시 던지기: 사람 쪽(me)은 Combat.Pending을 보고 AnswerCoin. 컴퓨터 쪽은 aiReflips가 참이면 MatchFlow.AiWantsReflip으로 곧바로 답한다
    //     (웹판 coinClash와 같다 — 컴퓨터전 화면에서 컴퓨터도 다시 던진다). 거짓이면 묻지 않는다(Headless와 같다 — 시험용).
    public sealed class MatchSession : IMatchSession
    {
        readonly MatchDriver driver;
        readonly IMoveSource[] ai = new IMoveSource[2];
        readonly Action<Action> post;
        readonly bool aiReflips;

        int gen;                 // 지금 생각의 세대(0 = 없음)
        int deliveredGen;        // 이미 받은 세대
        HeldThink held;          // Pause 동안 온 결과
        Queue<VlogEntry> aiQueue;
        DriverNeed aiNeed;
        bool aiAdopted, overSent, started;

        sealed class HeldThink { public int gen; public DriverNeed need; public IReadOnlyList<VlogEntry> acts; }

        public Match M { get { return driver.M; } }
        public int Me { get; private set; }
        public DriverNeed Need { get { return driver.Need; } }
        public bool AiThinking { get; private set; }
        public bool Paused { get; private set; }
        public CombatRun Run { get; private set; }
        LocalCombat combat;
        public ICombat Combat { get { return combat; } }
        // 컴퓨터가 정한 수 중 아직 꺼내지 않은 것(없으면 null). LastAiAct = 방금 꺼낸 수
        public IReadOnlyCollection<VlogEntry> PendingAiActs { get { return aiQueue; } }
        public VlogEntry LastAiAct { get; private set; }
        public Exception Error { get; private set; }

        public event Action Changed;
        public event Action AiReady;
        public event Action<ICombat> CombatStarted;
        public event Action Over;
        public event Action<Exception> Failed;

        // me: 사람 쪽(−1 = 컴퓨터끼리). aiFor: 컴퓨터 쪽의 수 원천(쪽마다 한 번 부른다). post: 메인 스레드에 일을 넘긴다(Unity는 MainThread.Post)
        public MatchSession(GameData D, MatchCfg cfg, int me, Func<int, IMoveSource> aiFor, Action<Action> post, bool aiReflips = true)
        {
            if (me < -1 || me > 1) throw new ArgumentOutOfRangeException("me");
            this.post = post ?? throw new ArgumentNullException("post");
            this.aiReflips = aiReflips;
            Me = me;
            for (int i = 0; i < 2; i++) if (i != me) ai[i] = aiFor(i) ?? throw new ArgumentNullException("aiFor", "no move source for player " + i);
            driver = new MatchDriver(D, cfg);
        }

        // 이벤트를 단 뒤 부른다 — 첫 차례(멀리건)로 간다
        public void Start()
        {
            if (started) throw new InvalidOperationException("MatchSession.Start: already started");
            started = true;
            Next();
        }

        bool Mine(NeedKind k) { var n = Need; return Me >= 0 && n.kind == k && n.who == Me && Run == null; }

        // 사람의 준비 수: 지금이 내 준비일 때만 부르고 결과를 돌려준다(거짓이면 판은 그대로 — Core의 Act*가 거절한 것)
        public bool Act(Func<Match, Player, bool> act)
        {
            if (!Mine(NeedKind.Prep)) return false;
            bool ok = act(M, M.players[Me]);
            if (ok) { Fire(Changed); if (M.phase == "over") Next(); }
            return ok;
        }

        public void Mulligan(IReadOnlyList<int> uids)
        {
            if (!Mine(NeedKind.Mulligan)) throw new InvalidOperationException("MatchSession.Mulligan: not my mulligan (" + Need + ")");
            driver.Mulligan(Me, uids);
            Fire(Changed);
            Next();
        }

        public void Ready()
        {
            if (!Mine(NeedKind.Prep) && !(Me >= 0 && M.phase == "over")) throw new InvalidOperationException("MatchSession.Ready: not my prep (" + Need + ")");
            if (M.phase != "over") driver.PrepDone(Me);
            Fire(Changed);
            Next();
        }

        // 나간다(컴퓨터끼리면 0번이 나간 것으로). 생각 중이던 결과는 세대가 바뀌어 버려진다
        public void Surrender()
        {
            if (M.phase == "over") return;
            MatchFlow.Surrender(M, Me >= 0 ? Me : 0);
            Drop();
            Run = null; combat = null;
            Fire(Changed);
            Next();
        }

        // 지금 사람 쪽 코인 물음에 답한다. 그 뒤 컴퓨터 쪽 물음은 곧바로 답하고, 화면은 Combat.Steps를 다시 읽는다
        public void AnswerCoin(bool reflip)
        {
            if (Run == null || Run.Pending == null || Run.PendingPlayer != Me) throw new InvalidOperationException("MatchSession.AnswerCoin: no coin question for me");
            Run.Answer(reflip);
            AnswerAiCoins();
            Fire(Changed);
        }

        // 화면이 전투 재생을 마쳤다
        public void CombatDone()
        {
            if (Run == null) throw new InvalidOperationException("MatchSession.CombatDone: no combat");
            if (Run.Pending != null) throw new InvalidOperationException("MatchSession.CombatDone: a coin question is pending");
            Run.Finish();
            Run = null; combat = null;
            Fire(Changed);
            Next();
        }

        // 컴퓨터 수를 하나 꺼낸다(LastAiAct). 첫 번째에서 판을 그 차례가 끝난 상태로 바꾸고, 다 꺼내면 그 쪽 차례를 끝내고 다음으로.
        //   꺼낼 것이 없으면(받은 결과가 없음) 거짓
        public bool ApplyNextAiAct()
        {
            if (aiQueue == null) return false;
            if (!aiAdopted)
            {
                driver.Apply(aiNeed, pendingActs);
                aiAdopted = true;
            }
            if (aiQueue.Count > 0)
            {
                LastAiAct = aiQueue.Dequeue();
                Fire(Changed);
                if (aiQueue.Count > 0) return true;
            }
            // 다 꺼냄 — 멀리건은 Apply가 끝냈다. 준비는 PrepDone(판이 끝났으면 그대로)
            var need = aiNeed;
            aiQueue = null; pendingActs = null; aiAdopted = false; LastAiAct = null;
            if (need.kind == NeedKind.Prep) driver.PrepDone(need.who);
            Fire(Changed);
            Next();
            return true;
        }
        IReadOnlyList<VlogEntry> pendingActs;

        // 앱이 내려감: 새 생각을 시작하지 않고, 그 사이 온 결과는 붙잡아 둔다(작업 스레드는 그대로 끝까지 돈다)
        public void Pause() { Paused = true; }

        public void Resume()
        {
            if (!Paused) return;
            Paused = false;
            var h = held; held = null;
            if (h != null) Show(h);
            else Next();
        }

        void Drop()
        {
            gen++;                       // 생각 중이던 결과는 이제 지난 세대
            AiThinking = false;
            held = null;
            aiQueue = null; pendingActs = null; aiAdopted = false; LastAiAct = null;
        }

        // 다음 할 일: 사람 차례면 기다리고, 컴퓨터 차례면 생각을 띄우고, 전투면 CombatRun을 시작한다
        void Next()
        {
            if (Error != null || Run != null || AiThinking || aiQueue != null || held != null) return;
            var n = Need;
            switch (n.kind)
            {
                case NeedKind.Over:
                    if (!overSent) { overSent = true; Fire(Over); }
                    return;
                case NeedKind.Combat:
                    Run = driver.BeginCombat(Asks(0), Asks(1));
                    combat = new LocalCombat(Run);
                    AnswerAiCoins();
                    var c = combat;
                    if (CombatStarted != null) CombatStarted(c);
                    return;
                default:
                    if (n.who == Me) return;   // 사람 차례 — 화면이 Mulligan · Act · Ready
                    if (Paused) return;        // Resume에서 다시
                    Think(n);
                    return;
            }
        }

        bool Asks(int i) { return i == Me || aiReflips; }

        void AnswerAiCoins()
        {
            while (Run.Pending != null && Run.PendingPlayer != Me)
                Run.Answer(MatchFlow.AiWantsReflip(M, Run.PendingP, Run.Pending));
        }

        void Think(DriverNeed n)
        {
            int g = ++gen;
            var think = driver.PrepareThink(n);   // 메인 스레드 — 판을 복제본으로 뜬다
            var src = ai[n.who];
            AiThinking = true;
            Task.Run(() =>
            {
                IReadOnlyList<VlogEntry> acts;
                try { acts = think.Run(src); }
                catch (Exception e) { post(() => Fail(g, e)); return; }
                post(() => Deliver(g, n, acts));
            });
        }

        void Deliver(int g, DriverNeed n, IReadOnlyList<VlogEntry> acts)
        {
            if (g != gen || g <= deliveredGen) return;   // 지난 세대 · 이미 받은 결과
            deliveredGen = g;
            AiThinking = false;
            var h = new HeldThink { gen = g, need = n, acts = acts };
            if (Paused) { held = h; return; }
            Show(h);
        }

        void Show(HeldThink h)
        {
            aiNeed = h.need;
            pendingActs = h.acts;
            aiQueue = new Queue<VlogEntry>(h.acts);
            aiAdopted = false;
            Fire(AiReady);
            Fire(Changed);
        }

        void Fail(int g, Exception e)
        {
            if (g != gen) return;
            AiThinking = false;
            Error = e;
            if (Failed != null) Failed(e);
        }

        static void Fire(Action a) { if (a != null) a(); }
    }
}
