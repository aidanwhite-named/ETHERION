using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Etherion.Client
{
    // 3단계 Task 8: Match.unity 맨 위 지휘 — 시작 화면 → 처음 나누기 · 멀리건 → 선공/후공 띠 → (단계 띠 · 준비 · 전투)… → 결과.
    //   박자는 웹 loop GJ:951-999를 따른다(Pace). 사람 = 0번(아래), 컴퓨터 = 1번.
    //   아직 없는 것(Task 10~): 코인 다시 던지기 물음(지금은 늘 "아니요") · 컴퓨터 수를 하나씩 보이기(첫 수에 판이 그 차례 끝 상태가 된다).
    public sealed class MatchScreen : MonoBehaviour
    {
        public const float RefW = 1600, RefH = 720;
        const int Human = 0;

        GameData D;
        RectTransform canvasRoot;
        BoardView board;
        PrepInput input;
        StartScreen start;
        MulliganPanel mull;
        PhaseBanner banner;
        ResultPanel result;
        MatchSession session;
        CombatPlayer player;

        float now, busyUntil, mullOpenAt = -1, aiNextAt = -1, overAt = -1, clockHold, handHold;
        string shownKey;
        bool firstShown, quitting;
        readonly Queue<Banner> banners = new Queue<Banner>();
        readonly HashSet<int> known = new HashSet<int>();
        readonly Countdown turnClock = Clocks.Turn();
        string clockKey;

        void Start()
        {
            D = DataBundle.Shared;
            var canvas = Ui.Canvas("MatchCanvas", RefW, RefH);
            canvasRoot = (RectTransform)canvas.transform;
            board = BoardView.Create(canvasRoot);
            banner = new PhaseBanner(board.OverLayer);
            mull = new MulliganPanel(canvasRoot);
            result = new ResultPanel(canvasRoot);
            start = new StartScreen(canvasRoot, D);
            start.Show(Size);
            start.RunSelfCheck(D);
            board.gameObject.SetActive(false);
        }

        Vector2 Size { get { var s = canvasRoot.rect.size; return s.x < 10 ? new Vector2(RefW, RefH) : s; } }

        // ── 판 시작 ──
        void NewGame()
        {
            var g = D.Manifest.groups;
            var seed = (long)(uint)Random.Range(int.MinValue, int.MaxValue);   // 화면용 무작위 — 판에는 시드로만 들어간다(32비트)
            string g0 = start.MyGroup, g1 = start.OppGroup ?? g[Random.Range(0, g.Count)];
            SideCfg S(string name, string grp, bool ai) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of(start.Level) : JsNullable<string>.Null };
            var cfg = new MatchCfg { mode = "ai", speed = 1, seed = seed, verify = true, p0 = S("나", g0, false), p1 = S("상대", g1, true) };
            string level = start.Level;
            Detach();
            session = new MatchSession(D, cfg, Human, i => level == "hard" ? (IMoveSource)new AiHard() : new AiNormal(), MainThread.Post);
            board.gameObject.SetActive(true);
            if (input == null)
            {
                input = PrepInput.Attach(board, session);
                input.Blocked = () => start.Open || mull.Open || result.Open || banner.Active || quitting;
                input.HandLocked = () => now < handHold;
                input.Decorate = Decorate;
                input.OnSpeed = () => { Pace.Speed = Pace.Next(Pace.Speed); input.Refresh(); };
                input.OnExit = AskExit;
            }
            else input.Rebind(session);
            known.Clear(); banners.Clear(); banner.Hide(); result.Hide();
            shownKey = null; firstShown = false; quitting = false;
            busyUntil = now; mullOpenAt = -1; aiNextAt = -1; overAt = -1; clockHold = handHold = now;
            if (player != null) player.Stop();
            player = new CombatPlayer(session, board, input.Refresh);
            player.Finished += () => { busyUntil = Mathf.Max(busyUntil, now + Pace.T(Pace.AfterCombat)); };
            player.CoinAsked += r => { AutoCoins(); player.Resume(); };   // 코인 창은 Task 10
            input.View = () => player != null ? player.View : null;
            session.Changed += OnChanged;
            session.AiReady += OnAiReady;
            session.CombatStarted += OnCombat;
            session.Over += OnOver;
            session.Failed += OnFailed;
            session.Start();
            OnChanged();
        }

        void OnAiReady() { aiNextAt = Mathf.Max(now + Pace.T(Pace.AiStart), busyUntil); }
        void OnCombat(CombatRun c) { AutoCoins(); }
        void OnOver() { overAt = now + Pace.T(Pace.BeforeResult); }
        static void OnFailed(System.Exception e) { Debug.LogException(e); }

        // 지난 판의 알림을 끊는다(나가기 · 다시)
        void Detach()
        {
            if (session == null) return;
            session.Changed -= OnChanged; session.AiReady -= OnAiReady; session.CombatStarted -= OnCombat; session.Over -= OnOver; session.Failed -= OnFailed;
            session.Pause();
        }

        void OnChanged()
        {
            if (session == null) return;
            input.Refresh();
            // 새로 손에 든 카드: 덱에서 날아온다(처음 나누기 · 멀리건 · 드로우 · 셔플)
            var hand = session.M.players[Human].hand.Select(h => h.uid).ToList();
            var fresh = hand.Where(u => !known.Contains(u)).ToList();
            known.Clear(); foreach (var u in hand) known.Add(u);
            if (fresh.Count > 0)
            {
                float end = board.FlyIn(fresh);
                clockHold = Mathf.Max(clockHold, now + end + Pace.T(Pace.ClockAfter));
                handHold = Mathf.Max(handHold, now + end + Pace.T(Pace.HandAfter));
                busyUntil = Mathf.Max(busyUntil, now + end);
                if (session.Need.kind == NeedKind.Mulligan && session.Need.who == Human && mullOpenAt < 0) mullOpenAt = now + end + .2f;
            }
            var n = session.Need;
            if (n.kind == NeedKind.Mulligan && n.who == Human && mullOpenAt < 0) mullOpenAt = now;
            // 멀리건이 다 끝나면 선공/후공 띠 한 번, 그 뒤로 단계마다 띠 한 번
            if (n.kind != NeedKind.Mulligan && !firstShown)
            {
                firstShown = true;
                banners.Enqueue(BannerText.First(session.M, Human));
            }
            var m = session.M;
            string key = m.turn + ":" + m.phase;
            if (firstShown && key != shownKey && m.phase != "over")
            {
                shownKey = key;
                var b = BannerText.For(m, Human);
                if (b.HasValue) banners.Enqueue(b.Value);
            }
            AutoCoins();
        }

        // 코인 다시 던지기 물음: 화면이 생길 때까지(Task 9) 늘 "아니요"
        void AutoCoins()
        {
            var c = session.Combat;
            while (c != null && c.Pending != null && c.PendingPlayer == Human) session.AnswerCoin(false);
        }

        void Decorate(BoardUi ui)
        {
            ui.clockText = input.Ctrl ? turnClock.Text : null;
            ui.clockLow = turnClock.Low;
            ui.thinking = session.AiThinking || session.PendingAiActs != null;
            ui.speedLabel = "×" + Pace.Speed.ToString("0.#");
            ui.tools = true;
        }

        void AskExit()
        {
            input.Ask.Ask(Size, "판에서 나가기", "나가면 이 판은 패배로 끝납니다.", "돌아가기", false, "나가기", true, 0, true, ok =>
            {
                if (!ok) return;
                quitting = true;
                session.Surrender();
                GoHome();
            });
        }

        void GoHome()
        {
            if (player != null) player.Stop();
            Detach();
            session = null;
            mull.Close(false); result.Hide(); banner.Hide(); banners.Clear();
            board.gameObject.SetActive(false);
            start.Show(Size);
        }

        // ── 매 프레임 ──
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            now += dt;
            board.TickFx(dt);
            banner.Tick(dt);
            Pointers();
            if (session == null) return;
            var n = session.Need;

            // 띠: 앞 일이 끝난 뒤 차례로
            if (!banner.Active && banners.Count > 0 && now >= busyUntil && !mull.Open)
            {
                var b = banners.Dequeue();
                banner.Show(b, Size, b.kind == "coin" ? Pace.FirstBanner : Pace.BannerBase);
                input.Refresh();
            }

            // 멀리건
            if (n.kind == NeedKind.Mulligan && n.who == Human && !mull.Open && mullOpenAt >= 0 && now >= mullOpenAt)
            {
                mullOpenAt = float.MaxValue;
                mull.Show(session.M, session.M.players[Human], Size);
            }
            if (mull.Open)
            {
                var back = mull.Tick(dt, !input.Ask.Open);
                if (back != null) { if (back.Count == 0 && mull.Clock.Done) input.ShowToast("시간이 다 되어 그대로 시작합니다."); Mulligan(back); }
            }

            // 컴퓨터 수: 띠 · 드로우가 끝난 뒤 쉼 박자대로 하나씩
            if (session.PendingAiActs != null && aiNextAt >= 0 && now >= aiNextAt && !banner.Active && banners.Count == 0)
            {
                bool more = session.PendingAiActs != null && session.PendingAiActs.Count > 0;
                session.ApplyNextAiAct();
                if (session != null && session.PendingAiActs != null)
                    aiNextAt = now + Pace.T(more && session.LastAiAct != null ? Pace.AiBeat(session.LastAiAct.fn) : Pace.AiEnd);
            }

            // 전투: 띠가 지나간 뒤 재생(CombatPlayer) → 끝나면 CombatDone · 700ms 쉼
            if (session != null && session.Combat != null && !player.Playing && !banner.Active && banners.Count == 0)
                player.Play(session.Combat);
            if (player != null) player.Tick(dt);

            // 턴 시계(내 준비에서만, 창 · 띠 · 드로우 동안 멈춤)
            if (session != null)
            {
                var m = session.M;
                string ck = m.turn + ":" + m.phase;
                if (ck != clockKey) { clockKey = ck; turnClock.Reset(); }
                bool run = input.Ctrl && !input.Ask.Open && !banner.Active && banners.Count == 0 && now >= clockHold && !mull.Open;
                string before = turnClock.Text;
                if (turnClock.Tick(dt, run)) input.TimeUp();
                else if (input.Ctrl && turnClock.Text != before) input.Refresh();
            }

            // 끝 → 결과 창
            if (session != null && overAt >= 0 && now >= overAt && !quitting)
            {
                overAt = -1;
                result.Show(session.M, Human, Size);
            }
        }

        void Mulligan(List<int> back)
        {
            if (session == null) return;
            if (back.Count > 0) input.ShowToast(back.Count + "장을 새로 뽑았습니다.");
            session.Mulligan(back);
        }

        void Pointers()
        {
            if (!(start.Open || mull.Open || result.Open)) return;
            if (input != null && input.Ask.Open) return;
            var f = PointerFrame.Read(canvasRoot);
            if (!f.any || !f.up) return;
            if (start.Open)
            {
                switch (start.Tap(f.at))
                {
                    case StartScreen.Pick.Start: start.Hide(); NewGame(); break;
                    case StartScreen.Pick.Watch: SceneManager.LoadScene("Watch"); break;
                }
                return;
            }
            if (mull.Open) { var back = mull.Tap(f.at); if (back != null) Mulligan(back); return; }
            if (result.Open)
            {
                var r = result.Tap(f.at);
                if (r == "again") NewGame(); else if (r == "home") GoHome();
            }
        }

        void OnApplicationPause(bool paused) { if (session == null) return; if (paused) session.Pause(); else session.Resume(); }
    }
}
