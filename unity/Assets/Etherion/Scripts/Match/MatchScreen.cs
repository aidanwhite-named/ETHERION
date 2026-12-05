using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Etherion.Client
{
    // 3단계 Task 8: Match.unity 맨 위 지휘 — 시작 화면 → 처음 나누기 · 멀리건 → 선공/후공 띠 → (단계 띠 · 준비 · 전투)… → 결과.
    //   박자는 웹 loop GJ:951-999를 따른다(Pace). 사람 = 0번(아래), 컴퓨터 = 1번.
    //   코인 맞붙음 · 마법 코인 창(Task 10)은 전투 재생이 그 걸음에서 멈추고 연다.
    //   아직 없는 것: 컴퓨터 수를 하나씩 보이기(첫 수에 판이 그 차례 끝 상태가 된다).
    public sealed class MatchScreen : MonoBehaviour
    {
        public const float RefW = 1600, RefH = 720;
        int Human { get { return session != null ? session.Me : 0; } }

        GameData D;
        RectTransform canvasRoot, menuRoot;
        ScreenFit menuFit;
        Vector2 menuSizeSeen; float menuSizeAt;
        BoardView board;
        PrepInput input;
        StartScreen start;
        MenuHost menus;      // 6단계 Task 2 · 3: 타이틀 · 로그인 · 대기실 · 위 띠 · 창
        ResumeData lastLaunch;   // 대기실에서 연 판(다시 하기 = 같은 덱 · 상대 · 난이도, 새 시드)
        FxDemo demo;   // 4단계 Task 8: 연출 시연
        public FxDemo Demo { get { return demo; } }
        MulliganPanel mull;
        PhaseBanner banner;
        ResultPanel result;
        IMatchSession session;
        CombatPlayer player;
        CoinClashPanel coinPanel;
        SpellCoinPanel spellPanel;
        CoinBridge coinBridge;
        OnlineCoins onlineCoins;
        // 6단계 Task 10: 서버가 갖는 온라인 판(없으면 null)
        OnlineSession online;
        public OnlineSession OnlineMatch { get { return online; } }
        public System.Action<bool> OnlineExit;   // 온라인 판에서 나감(참 = 방으로 · 거짓 = 대기실로)
        const string PrefAuto = "etherion.pref.coinAuto", PrefNoFlip = "etherion.pref.coinNoFlip";

        float now, busyUntil, mullOpenAt = -1, aiNextAt = -1, overAt = -1, clockHold, handHold;
        string shownKey;
        bool firstShown, quitting;
        readonly Queue<Banner> banners = new Queue<Banner>();
        readonly HashSet<int> known = new HashSet<int>();
        readonly Countdown turnClock = Clocks.Turn();
        string clockKey;
        // 6단계 Task 11: 첫 판 안내 · 처음 안내 · 결정화 손짓(js/game.js Guide · CrysHint)
        readonly FirstGuide guide = FirstGuide.Shared;
        GuideView guideView; string guideKey; FirstGuide.Step guideShown;
        public GuideView GuideUi { get { return guideView; } }
        public string ClockText { get { return turnClock.Text; } }
        // Task 12: 화면 맞춤 · 세로 덮개 · 뒤로 · 이어하기
        ScreenFit fit;
        RotateOverlay rotate;
        ToastView homeToast;
        readonly BackButton back = new BackButton();
        ResumeRunner replay;
        string level = "normal";
        string savedKey;
        bool Replaying { get { return replay != null && !replay.Live && (!viewing || seekTurn > 0); } }
        int seekTurn, seekRound = 1; float seekSpeed = 1;   // 6단계 Task 12: 다시보기 라운드 고르기 — 그 라운드 첫 턴까지 단숨에 둔다(웹 replays.js seekTurn)
        // 6단계 Task 8: 다시보기 — 기록대로 사람 수를 천천히 둔다(입력 · 멀리건 창 · 턴 시계 · 저장 없음, 나가도 항복 아님)
        ArcadeBox arcade;
        RulesPanel rules; EmoteBox emote;   // 6단계 Task 13: 도구 칸 [규칙] · 이모티콘
        public RulesPanel Rules { get { return rules; } }
        public EmoteBox Emote { get { return emote; } }   // 6단계 Task 12: 전장의 작은 게임(PC · 서버 판만)
        bool viewing; ReplayRec viewRec; float viewNextAt, speedBefore = 1; ReplayBar replayBar;
        ResumeData curMeta;
        public bool Viewing { get { return viewing; } }
        public bool ViewDone { get { return viewing && replay != null && replay.Live; } }
        public ReplayBar Bar { get { return replayBar; } }
        public System.Action ReplayExit;   // 다시보기에서 나가면(없으면 처음으로)

        // ── Task 13: PlayMode 시험 손잡이 — 입력은 화면 길 그대로(PrepInput.Execute · 멀리건 창 닫기 · 확인 창 고르기) ──
        public static MatchScreen Live { get; private set; }
        public IMatchSession Session { get { return session; } }
        public PrepInput Prep { get { return input; } }
        public bool StartOpen { get { return start != null && start.Open; } }
        public MenuHost Menus { get { return menus; } }
        public bool TitleOpen { get { return menus != null && menus.Title.Open; } }
        public bool MulliganOpen { get { return mull != null && mull.Open; } }
        public bool ResultOpen { get { return result != null && result.Open; } }
        public string ResultHead { get { return result != null ? result.Head : null; } }
        int hardSims = AiHard.HARD.sims;
        // 시작 화면을 건너뛰고 판을 연다(시드 · 무리 · 수준 · 어려움 굴림 횟수)
        public BoardView Board { get { return board; } }
        public void TestOpenDemo() { menus.HideForMatch(); start.Hide(); demo.Show(Size); }
        public void TestStart(string g0, string g1, string lv, long seed, int sims = AiHard.HARD.sims)
        {
            hardSims = sims;
            menus.HideForMatch(); start.Hide();
            NewGame(new ResumeData { seed = seed, g0 = g0, g1 = g1, level = lv }, false);
        }
        // 멀리건 창: 바꾸지 않고 시작(창의 "그대로 시작"과 같은 길)
        public void TestKeepHand() { if (mull.Open) Mulligan(mull.Close(false)); }

        void Awake() { Live = this; }
        void OnDestroy() { if (Live == this) Live = null; if (menus != null) menus.Rooms.C.Stop(); if (online != null) online.Stop(); }

        void Start()
        {
            D = DataBundle.Shared;
            var canvas = Ui.Canvas("MatchCanvas", RefW, RefH);
            var backdrop = Gfx.Image(canvas.transform, "Backdrop", null, Theme.Night); Gfx.Fill(backdrop.rectTransform);
            fit = ScreenFit.Attach(canvas);
            canvasRoot = fit.Frame;
            board = BoardView.Create(canvasRoot);
            banner = new PhaseBanner(board.OverLayer);
            mull = new MulliganPanel(canvasRoot);
            coinPanel = new CoinClashPanel(canvasRoot);
            coinPanel.AutoChanged = on => PlayerPrefs.SetString(PrefAuto, on ? "on" : "off");
            coinPanel.NoFlipChanged = on => PlayerPrefs.SetString(PrefNoFlip, on ? "on" : "off");
            spellPanel = new SpellCoinPanel(canvasRoot);
            result = new ResultPanel(canvasRoot);
            start = new StartScreen(canvasRoot, D);
            demo = new FxDemo(canvasRoot, D);
            // 메뉴(타이틀 · 대기실 · 상점 · 창)는 판 위 따로 된 캔버스 — PC는 넓은 판(1600 폭 · 높이 전부, ScreenFit.RoomyW), 폰은 판과 같은 720 높이
            var menuCanvas = Ui.Canvas("MenuCanvas", RefW, RefH); menuCanvas.sortingOrder = 10;
            menuFit = ScreenFit.Attach(menuCanvas, !Application.isMobilePlatform);
            menuRoot = menuFit.Frame;
            homeToast = new ToastView(menuRoot);
            rotate = new RotateOverlay(menuCanvas.transform);
            menus = new MenuHost(menuRoot, D, () => MenuSize, homeToast);
            menus.ShowPractice = () => { lastLaunch = null; ShowStart(); };
            menus.LaunchAi = r => { lastLaunch = r; start.Hide(); NewGame(r, false); };
            menus.PendingResume = ResumeStore.Load;
            menus.Resume = r => { start.Hide(); NewGame(r); };
            menus.PlayReplay = PlayReplay;
            menus.PlayOnline = PlayOnline;
            OnlineExit = toRoom => menus.AfterOnline(toRoom);
            menus.RewardShown = id => id != null && id == noteMid && noteShown;
            replayBar = new ReplayBar(canvasRoot, D);
            replayBar.SpeedPicked = sp => { Pace.Speed = sp; if (input != null) input.Refresh(); };
            replayBar.Exit = GoHome;
            arcade = new ArcadeBox((RectTransform)board.transform, D);
            arcade.Round = () => session != null ? BannerText.RoundOf(Mathf.Max(1, session.M.turn)) : 1;
            arcade.Over = () => session == null || session.M.phase == "over" || quitting;
            arcade.Call = (kind, rd) => Online.Net.Run("matchArcade", curMeta.mid, kind, rd);
            arcade.Say = t => { if (input != null) input.ShowToast(t); };
            emote = new EmoteBox((RectTransform)board.transform);
            emote.Send = i => { if (online != null) online.SendEmote(i); };
            rules = new RulesPanel(canvasRoot);
            replayBar.RoundPicked = rd => { if (viewing && viewRec != null) { var rec = viewRec; float sp = replayBar.Speed; GoQuietForReseek(); PlayReplay(rec, rd, sp); } };
            start.Hide();   // 시작 화면은 타이틀 뒤(연습 대전)에서만
            menus.ShowTitle();
            start.RunSelfCheck(D);
            Bgm.Scene("title");
            board.gameObject.SetActive(false);
        }

        Vector2 Size { get { var s = canvasRoot.rect.size; return s.x < 10 ? new Vector2(RefW, RefH) : s; } }
        Vector2 MenuSize { get { var s = menuRoot.rect.size; return s.x < 10 ? new Vector2(RefW, RefH) : s; } }

        async void AccountPressed()
        {
            if (Online.LoggedIn) { start.Hide(); menus.ShowLobby(); return; }
            start.Hide(); menus.Connect();
            await System.Threading.Tasks.Task.CompletedTask;
        }

        // 시작 화면(이어할 판이 있으면 "이어하기" 단추)
        void ShowStart()
        {
            if (Online.LoggedIn) { start.AccountLine = "<color=#f6e2a8>" + (string)Online.Net.Me["id"] + "</color>"; start.AccountButton = "대기실로"; }
            else if (Online.ServerAddress() != null) { start.AccountLine = "연습 대전(로그인하지 않음 · 보상 없음)"; start.AccountButton = "로그인"; }
            else { start.AccountLine = null; start.AccountButton = null; }
            var r = ResumeStore.Load();
            start.ResumeLabel = r == null ? null : "이어하기 — 라운드 " + BannerText.RoundOf(Mathf.Max(1, r.turn)) + " · " + GroupName(r.g0) + " 대 " + GroupName(r.g1);
            start.Show(Size);
        }

        string GroupName(string g) { return g != null && D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name : g; }

        // ── 판 시작 ──
        void NewGame() { NewGame(null, false); }
        void NewGame(ResumeData resume) { NewGame(resume, resume != null); }

        // resume이 있으면 그 판을 같은 시드로 열고 기록을 다시 둔 뒤 손을 넘긴다(ResumeRunner)
        public void PlayReplay(ReplayRec r) { PlayReplay(r, 1, 1); }
        // round > 1: 처음부터 그 라운드 첫 턴(round × 2 − 1)까지 연출 없이 두고, 거기서부터 speed로 보여 준다(뒤로 가기도 같은 길 — 처음부터 다시)
        public void PlayReplay(ReplayRec r, int round, float speed)
        {
            if (r == null || r.data == null) return;
            if (!viewing) speedBefore = Pace.Speed;
            int rounds = ReplayBar.Rounds(r);
            seekRound = Mathf.Clamp(round, 1, rounds); seekSpeed = speed;
            viewRec = r; Pace.Speed = speed;
            menus.HideForMatch(); start.Hide();
            seekTurn = seekRound > 1 ? seekRound * 2 - 1 : 0;
            NewGame(r.data, false, true);
            if (seekTurn > 0) input.ShowToast("라운드 " + seekRound + "까지 두는 중…");
            ShowBar();
        }
        public int SeekRound { get { return seekRound; } }
        public bool Seeking { get { return viewing && seekTurn > 0; } }

        // 6단계 Task 10: 서버가 갖는 판을 연다(방에서 대전이 시작됨)
        public void PlayOnline(OnlineSession s)
        {
            if (s == null) return;
            if (viewing) { viewing = false; Pace.Speed = speedBefore; }
            replayBar.Hide();
            menus.HideForMatch(); start.Hide();
            endLine = null; noteMid = null; noteShown = false;
            Detach();
            session = s; online = s; replay = null; curMeta = null; lastLaunch = null; savedKey = null;
            s.Say += OnlineSay;
            s.Emote += i => { if (online == s && emote != null) emote.Recv(i, 1, board.Layout, now); };
            Begin();
            input.ShowToast(s.FoeName + "와(과) 연결되었습니다. 행운을!");
            Sfx.Play("match_found", .9f);
            OnChanged();
        }
        void OnlineSay(string t) { if (input != null && online != null) input.ShowToast(t); }

        void ShowBar() { var L = board.Layout; replayBar.Show(Size, viewRec, Pace.Speed, L.toolBar, L.midbar, L.readyBox, seekRound); }

        void NewGame(ResumeData given, bool isResume, bool view = false)
        {
            if (viewing && !view) Pace.Speed = speedBefore;
            if (!view) { seekTurn = 0; seekRound = 1; }
            viewing = view; viewNextAt = 0;
            endLine = null; noteMid = null; noteShown = false;
            if (!view) replayBar.Hide();
            var resume = isResume ? given : null;
            var g = D.Manifest.groups;
            var meta = given ?? new ResumeData
            {
                seed = (long)(uint)Random.Range(int.MinValue, int.MaxValue),   // 화면용 무작위 — 판에는 시드로만 들어간다(32비트)
                g0 = start.MyGroup, g1 = start.OppGroup ?? g[Random.Range(0, g.Count)], level = start.Level,
            };
            var cfg = ResumeStore.Cfg(D, meta);
            level = meta.level ?? "normal"; curMeta = meta;
            string lv = level; int sims = hardSims;
            Detach();
            if (!isResume && !view) ResumeStore.Clear();
            savedKey = null;
            var ms = new MatchSession(D, cfg, 0, i => lv == "hard" ? (IMoveSource)new AiHard(sims) : new AiNormal(), MainThread.Post);
            session = ms;
            replay = resume != null ? new ResumeRunner(ms, ResumeStore.Entries(resume), resume.turn, resume.need) : view ? new ResumeRunner(ms, ResumeStore.Entries(given)) : null;
            online = null;
            Begin();
            if (Replaying) input.ShowToast("지난 판을 이어 두는 중…");
            OnChanged();
        }

        // 판 화면을 이 세션에 붙이고 시작한다(컴퓨터 판 · 온라인 판 같은 길)
        void Begin()
        {
            board.gameObject.SetActive(true);
            Bgm.Scene("play");
            if (input == null)
            {
                input = PrepInput.Attach(board, session);
                input.Blocked = () => start.Open || menus.Open || rules.Open || mull.Open || result.Open || banner.Active || quitting || coinPanel.Open || spellPanel.Open || Replaying || viewing || rotate.Visible;
                input.OnBack = Back;
                input.HandLocked = () => now < handHold;
                input.Decorate = Decorate;
                input.Acted = OnActed;
                input.Intercept = f =>
                {
                    if (emote != null && emote.PickOpen) { if (f.up) emote.Tap(f.at, Human, board.Layout, now); return true; }
                    if (arcade != null && arcade.Contains(f.at)) { if (f.up) arcade.Tap(f.at); return true; }
                    if (guideView == null || !guideView.Contains(f.at)) return false; if (f.up) guideView.Tap(f.at); return true;
                };
                input.OnSpeed = () => { Pace.Speed = Pace.Next(Pace.Speed); if (!viewing) SettingsPanel.SaveSpeed(Pace.Speed); input.Refresh(); };
                input.OnRules = () => { emote.Close(); rules.Show(Size); };
                input.OnEmote = () => emote.Toggle(board.EmoteButton, board.Layout.canvas.x > 10 ? board.Layout.canvas : Size, now);
                input.OnSettings = () => { emote.Close(); menus.Settings.Show(MenuSize, Online.Net, true); };
                input.OnExit = AskExit;
            }
            else input.Rebind(session);
            known.Clear(); banners.Clear(); banner.Hide(); result.Hide();
            board.ResetFx();
            shownKey = null; firstShown = false; quitting = false;
            busyUntil = now; mullOpenAt = -1; aiNextAt = -1; overAt = -1; clockHold = handHold = now;
            if (player != null) player.Stop();
            player = new CombatPlayer(session, board, input.Refresh);
            if (viewing) { var rr = replay; player.Script = q => rr.CoinAnswer(q); }
            player.Finished += () => { busyUntil = Mathf.Max(busyUntil, now + Pace.T(Pace.AfterCombat)); };
            player.Clash += OnClash;
            player.SpellCoin += OnSpellCoin;
            input.View = () => player != null ? player.View : null;
            session.Changed += OnChanged;
            session.AiReady += OnAiReady;
            session.CombatStarted += OnCombat;
            session.Over += OnOver;
            session.Failed += OnFailed;
            session.Start();
            // 전장의 작은 게임: PC · 로그인 · 서버 판 번호가 있는 컴퓨터 · 원정 판(다시보기 · 온라인 · 연습 대전 빼고)
            emote.Clear(); rules.Hide();
            bool arc = ArcadeBox.Supported && online == null && !viewing && curMeta != null && !string.IsNullOrEmpty(curMeta.mid) && Online.LoggedIn;
            if (arc) arcade.Show(ArcadeRect()); else arcade.Hide();
        }
        public ArcadeBox Arcade { get { return arcade; } }
        Rect ArcadeRect() { var L = board.Layout; if (L.slotsBot == null) L = BoardLayout.Compute(Size); return ArcadeBox.Spot(L); }   // 첫 그리기 전에는 판 크기로 셈

        // 이어 두기: 한 프레임에 12ms까지 기록을 둔다. 다 두면 지금 단계의 띠부터 화면이 넘겨받는다
        void TickReplay()
        {
            if (!Replaying) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (Replaying && sw.ElapsedMilliseconds < 12)
            {
                if (SeekReached) break;
                if (!replay.Step()) break;
                if (session.AiThinking && session.PendingAiActs == null) break;   // 생각 결과는 MainThread가 다음 프레임에 가져온다
            }
            if (seekTurn > 0 && (SeekReached || replay.Live))
            {
                // 고른 라운드에 닿음(또는 기록이 먼저 끝남): 여기서부터 다시보기 박자로
                seekTurn = 0;
                known.Clear(); foreach (var it in session.M.players[Human].hand) known.Add(it.uid);
                firstShown = true; shownKey = null; aiNextAt = now; viewNextAt = now + .3f; busyUntil = now;
                Pace.Speed = seekSpeed;
                input.ShowToast("라운드 " + seekRound + "부터 봅니다.");
                OnChanged();
                return;
            }
            if (replay.Live)
            {
                known.Clear(); foreach (var it in session.M.players[Human].hand) known.Add(it.uid);
                firstShown = true; shownKey = null; aiNextAt = now;
                input.ShowToast("이어서 둡니다.");
                OnChanged();
            }
        }

        bool SeekReached { get { return seekTurn > 0 && session.M.turn >= seekTurn && session.Combat == null && session.PendingAiActs == null && !session.AiThinking; } }

        // 저장(이어하기): 사람 차례가 올 때마다 · 앱이 내려가거나 꺼질 때
        void SaveResume(bool force)
        {
            if (session == null || Replaying || viewing || quitting || online != null) return;
            var m = session.M;
            if (m.phase == "over" || m.vlog == null) return;
            var n = session.Need;
            string key = m.turn + ":" + n.kind + ":" + n.who;
            if (!force && key == savedKey) return;
            if (!force && !(n.who == Human && (n.kind == NeedKind.Prep || n.kind == NeedKind.Mulligan))) return;
            savedKey = key;
            ResumeStore.Save(ResumeStore.From(m.cfg, level, m.vlog, ResumeStore.NowMs, m.turn, n.kind.ToString()));
        }

        // 뒤로(Esc · 안드로이드 뒤로): 맨 위 창 → 결과 창 무시 → 판 중 항복 확인 → 시작 화면 두 번
        void Back()
        {
            if (rules != null && rules.Open) { rules.Hide(); return; }
            if (emote != null && emote.PickOpen) { emote.Close(); return; }
            bool top = (input != null && input.Ask.Open) || coinPanel.Open;
            bool inMatch = session != null && !start.Open && session.M.phase != "over";
            switch (back.Press(top, result.Open, inMatch, now * 1000.0))
            {
                case BackAct.CloseTop:
                    if (input != null && input.Ask.Open) input.Ask.Choose(0);
                    else if (coinPanel.Flow != null) coinPanel.Flow.Close();
                    break;
                case BackAct.AskSurrender: if (viewing) GoHome(); else if (!quitting && !Replaying) AskExit(); break;
                case BackAct.QuitHint: homeToast.Show("한 번 더 누르면 게임을 끝냅니다.", MenuSize); break;
                case BackAct.Quit: Application.Quit(); break;
            }
        }

        void OnAiReady() { aiNextAt = Mathf.Max(now + Pace.T(Pace.AiStart), busyUntil); }
        void OnCombat(ICombat c) { }

        // 단계 띠 소리(bannerSfx GJ:1502): 내 공격 준비 띠엔 에테르 차오름(+300ms) · 유지비(+750ms)
        void BannerSound(Banner b)
        {
            var m = session.M;
            if (b.kind == "coin") { Sfx.Play("first_turn"); return; }
            Sfx.Play(SfxPicker.ForBanner(m.phase, b.kind));
            if (m.phase == "atkPrep" && b.kind != "foe")
            {
                Sfx.At(.3f, "ether_gain", .7f);
                if (MatchFlow.UpkeepOf(m, m.players[Human]) > 0) Sfx.At(.75f, "upkeep", .7f);
            }
        }

        // M · N 키: 음악 · 효과음 끄고 켜기
        void SoundKeys()
        {
            var kb = Keyboard.current;
            if (kb == null || (input != null && input.Ask.Open) || menus.Typing) return;   // 글 칸에 치는 글자
            if (kb.mKey.wasPressedThisFrame) { bool on = Bgm.Toggle(); if (input != null && session != null) input.ShowToast(on ? "음악을 켰습니다." : "음악을 껐습니다."); }
            if (kb.nKey.wasPressedThisFrame) { bool on = Sfx.Toggle(); if (input != null && session != null) input.ShowToast(on ? "효과음을 켰습니다." : "효과음을 껐습니다."); }
            if (kb.fKey.wasPressedThisFrame && session != null && !demo.Open) CycleFx();
        }

        // 4단계 Task 9: 연출 단계 끔 → 낮음 → 보통 → 화려함(저장). 끔이면 걸음도 짧아진다(FxTier.OffPace)
        void CycleFx()
        {
            FxTier.Current = FxTier.Next(FxTier.Current);
            if (!FxTier.On) board.Fx.Clear();
            if (input != null) { input.ShowToast("연출: " + FxTier.Name(FxTier.Current)); input.Refresh(); }
        }

        // 코인 맞붙음 걸음: 창을 열고, 닫히면 남은 내 물음을 "아니요"로 답한 뒤 재생을 잇는다
        void OnClash(ICombat run, Etherion.Core.Combat.FxCoin c)
        {
            if (online != null && run is OnlineCombat oc)
            {
                bool nf = PlayerPrefs.GetString(PrefNoFlip, "off") == "on";
                onlineCoins = new OnlineCoins(online, oc, c, nf);
                coinPanel.Show(new CoinFlow(onlineCoins.Sides[0], onlineCoins.Sides[1], Human, onlineCoins, 1 / Pace.Speed, PlayerPrefs.GetString(PrefAuto, "off") == "on", nf), Size);
                return;
            }
            var rr = replay;
            coinBridge = new CoinBridge(session, run, c, viewing && rr != null ? (System.Func<CoinAsk, bool>)(q => rr.CoinAnswer(q)) : null);
            var flow = new CoinFlow(coinBridge.Sides[0], coinBridge.Sides[1], Human, coinBridge, 1 / Pace.Speed,
                PlayerPrefs.GetString(PrefAuto, "off") == "on", PlayerPrefs.GetString(PrefNoFlip, "off") == "on");
            coinPanel.Show(flow, Size);
        }

        void OnSpellCoin(Etherion.Core.Combat.FxSpellCoin sc)
        {
            var m = session.M; Etherion.Core.State.CardInst it; string name = null;
            if (m.reg.TryGetValue(sc.uid, out it) && it != null && D.CARDS.ContainsKey(it.id)) name = D.CARDS[it.id].name;
            else if (sc.id != null && D.CARDS.ContainsKey(sc.id)) name = D.CARDS[sc.id].name;
            spellPanel.Show(sc, name, 1 / Pace.Speed, Size);
            Sfx.Play("coin_flip");
        }

        void TickCoins(float dt)
        {
            if (coinPanel.Open)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) coinPanel.KeySeal();
                    if (kb.rKey.wasPressedThisFrame) coinPanel.KeyReflip();
                    if (kb.aKey.wasPressedThisFrame) coinPanel.KeyAuto();
                }
                var flow = coinPanel.Flow;
                if (flow != null) { foreach (var e in flow.Events) CoinEvent(e); flow.Events.Clear(); }
                if (coinPanel.Tick(dt))
                {
                    if (coinBridge != null) coinBridge.SkipRest();
                    if (onlineCoins != null) onlineCoins.SkipRest();
                    coinBridge = null; onlineCoins = null;
                    if (player != null) player.Resume();
                }
            }
            if (spellPanel.Open && spellPanel.Tick(dt) && player != null) player.Resume();
        }

        // 창의 알림: 에테르 −1 떠오름(소리는 Task 11)
        void CoinEvent(string e)
        {
            if (e.StartsWith("sfx:", System.StringComparison.Ordinal)) { Sfx.Play(e.Substring(4)); return; }
            if (e.StartsWith("ether:", System.StringComparison.Ordinal)) input.ShowToast(e.EndsWith(":" + Human, System.StringComparison.Ordinal) ? "에테르 1로 코인을 다시 던졌습니다." : "상대가 에테르 1로 코인을 다시 던졌습니다.");
        }
        void OnOver()
        {
            overAt = now + Pace.T(Pace.BeforeResult);
            if (viewing || online != null) return;
            ResumeStore.Clear();
            KeepReplay();
            SendEnd();
            if (curMeta != null && curMeta.exp) menus.ExpEnded(session.M.winner == Human);   // 6단계 Task 12: 원정 진행(이기면 보상 후보 · 지면 끝)
        }

        // 6단계 Task 9: 서버 판이면 판 끝 보고(matchEnd) → 결과 창 줄. 확인 중이면 결과 창이 열린 동안 3초마다 소식(me.rewardLog)을 본다
        string endLine, noteMid; bool noteShown; float notePollAt; int notePolls;
        public string RewardLine { get { return result != null ? result.Note : null; } }
        async void SendEnd()
        {
            endLine = null; noteMid = null; noteShown = false; notePolls = 0;
            if (session == null || curMeta == null || string.IsNullOrEmpty(curMeta.mid) || !Online.LoggedIn) return;
            var m = session.M; string mid = curMeta.mid; noteMid = mid;
            endLine = "판 끝을 서버에 알리는 중…";
            JObject r = null;
            try { r = await MatchRewards.End(Online.Net, mid, m, Human, level, curMeta.exp); } catch (System.Exception e) { Debug.LogException(e); }
            if (noteMid != mid) return;
            endLine = MatchRewards.Line(r);
            if (r != null && r.Value<bool?>("pending") != true) noteShown = true;
            if (result.Open) result.Note = endLine;
            notePollAt = now + 3;
        }
        async void PollNote()
        {
            if (noteMid == null || noteShown || !result.Open || endLine != MatchRewards.Checking || now < notePollAt || notePolls > 40 || !Online.LoggedIn) return;
            notePollAt = float.MaxValue; notePolls++;
            string mid = noteMid;
            try { await Online.Net.Sync(); } catch (System.Exception e) { Debug.LogException(e); }
            if (noteMid != mid) return;
            var x = MatchRewards.Note(Online.Net.Me, mid);
            if (x != null) { noteShown = true; endLine = MatchRewards.NoteLine(D, x); if (result.Open) result.Note = endLine; }
            notePollAt = now + 3;
        }

        // 다시보기로 남긴다(컴퓨터와 대전 · 끝까지 둔 판만 — 나가기(항복)로 끝난 판은 기록이 중간에 끊긴다)
        void KeepReplay()
        {
            if (session == null || quitting || curMeta == null) return;
            var m = session.M;
            if (m.vlog == null || !m.cfg.seed.HasValue) return;
            var d = ResumeStore.From(m.cfg, level, m.vlog, ResumeStore.NowMs, m.turn);
            d.c0 = curMeta.c0; d.c1 = curMeta.c1; d.n0 = curMeta.n0; d.n1 = curMeta.n1;
            ReplayStore.Add(new ReplayRec { at = d.savedAt, who = Online.LoggedIn ? (string)Online.Net.Me["id"] : "", won = m.winner == Human, turn = m.turn, data = d });
        }
        static void OnFailed(System.Exception e) { Debug.LogException(e); }

        // 지난 판의 알림을 끊는다(나가기 · 다시)
        void Detach()
        {
            if (session == null) return;
            session.Changed -= OnChanged; session.AiReady -= OnAiReady; session.CombatStarted -= OnCombat; session.Over -= OnOver; session.Failed -= OnFailed;
            if (online != null) online.Say -= OnlineSay;
            session.Pause();
        }

        void OnChanged()
        {
            if (session == null || Replaying) return;   // 이어 두는 동안엔 띠 · 드로우 연출 없이
            input.Refresh();
            // 새로 손에 든 카드: 덱에서 날아온다(처음 나누기 · 멀리건 · 드로우 · 셔플)
            var hand = session.M.players[Human].hand.Select(h => h.uid).ToList();
            var fresh = hand.Where(u => !known.Contains(u)).ToList();
            known.Clear(); foreach (var u in hand) known.Add(u);
            if (fresh.Count > 0)
            {
                float end = board.FlyIn(fresh);
                for (int i = 0; i < fresh.Count && i < 6; i++) Sfx.At(i * .15f / Pace.Speed, "draw", .7f);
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
        }

        // ── 첫 판 안내 ── 내 준비 단계가 시작될 때 말풍선 차례를 정하고(웹 humanPrep → Guide.maybe), 띠 · 창이 없을 때 보인다
        Rect GuideTarget(string t)
        {
            var L = board.Layout;
            switch (t)
            {
                case "crys": return L.altarMe;
                case "hand": return L.handMe;
                case "slot0": return L.slotsBot[0];
                case "slots": { var a = L.slotsBot; return Rect.MinMaxRect(a.Min(r => r.xMin), a.Min(r => r.yMin), a.Max(r => r.xMax), a.Max(r => r.yMax)); }
                case "ready": return L.readyBox;
                case "lifeFoe": return L.lifeOpp;
            }
            return L.midbar;
        }
        void TickGuide(float dt)
        {
            if (guideView == null) { guideView = new GuideView(board.OverLayer); guideView.OnNext = () => { guide.Next(session != null ? session.M : null); guideShown = null; }; guideView.OnOff = () => { guide.Off(); guideShown = null; guideView.Ghost(null, null); }; }
            guideView.Tick(dt);
            bool mine = session != null && input != null && !viewing && Human >= 0 && input.Ctrl && !quitting && !result.Open;
            if (!mine)
            {
                if (guide.Cur != null) guide.Hide();
                guideKey = null; guideShown = null; guideView.Show(null, default, board.Layout.canvas, false); guideView.Ghost(null, null);
                return;
            }
            var m = session.M; var me = m.players[Human];
            string k = m.turn + ":" + m.phase;
            if (k != guideKey) { guideKey = k; guide.Maybe(m, me, Application.isMobilePlatform); guideShown = null; }
            bool clear = !banner.Active && banners.Count == 0 && !mull.Open && !menus.Open && !input.Ask.Open && !coinPanel.Open && !spellPanel.Open;
            var cur = clear ? guide.Cur : null;
            if (cur != guideShown || (cur != null) != guideView.Visible) { guideView.Show(cur, cur != null ? GuideTarget(cur.target) : default, board.Layout.canvas, guide.Left > 0); guideShown = cur; }
            // 결정화 손짓: 결정화할 수 있으면 핸드 맨 왼쪽 카드 자리 → 구슬
            if (clear && FirstGuide.HintOn && MatchFlow.CrysOpen(m, me))
            {
                var h = board.Layout.handMe; float cw = h.height * .72f;
                guideView.Ghost(new Rect(h.x + 6, h.y, cw, h.height), board.Layout.altarMe);
            }
            else guideView.Ghost(null, null);
        }
        void OnActed(CmdKind k)
        {
            if (k != CmdKind.Crystal || session == null || Human < 0) return;
            guide.Crystallized(); if (guideView != null) guideView.NoPulse();
            FirstGuide.Learn();
            if (!FirstGuide.HintOff && guideView != null) guideView.LevelUp(MatchFlow.Ether(session.M, session.M.players[Human]), board.Layout.altarMe);
        }

        // 아직 꺼내지 않은 컴퓨터 수가 핸드에서 꺼내는 카드(놓기 · 장착 · 결정 · 핸드 태우기의 첫 인자) — 하나씩 나타나게
        static HashSet<int> LaterUids(IReadOnlyCollection<VlogEntry> acts)
        {
            if (acts == null || acts.Count == 0) return null;
            HashSet<int> s = null;
            foreach (var e in acts)
            {
                if (e == null || e.a == null || e.a.Count == 0 || e.a[0] == null) continue;
                if (e.fn != "actPlace" && e.fn != "actEquip" && e.fn != "actCrystal" && e.fn != "actBurnHand") continue;
                try { (s ?? (s = new HashSet<int>())).Add(System.Convert.ToInt32(e.a[0], System.Globalization.CultureInfo.InvariantCulture)); } catch (System.Exception) { }
            }
            return s;
        }

        void Decorate(BoardUi ui)
        {
            ui.clockText = input.Ctrl ? turnClock.Text : null;
            ui.clockLow = turnClock.Low;
            ui.thinking = session.AiThinking || session.PendingAiActs != null;
            ui.later = LaterUids(session.PendingAiActs);
            ui.speedLabel = "×" + Pace.Speed.ToString("0.#");
            ui.fxLabel = FxTier.Name(FxTier.Current);
            ui.tools = !viewing;   // 다시보기는 띠(ReplayBar)가 속도 · 나가기
        }

        void AskExit()
        {
            input.Ask.Ask(Size, "판에서 나가기", "나가면 이 판은 패배로 끝납니다.", "돌아가기", false, "나가기", true, 0, true, ok =>
            {
                if (!ok) return;
                quitting = true;
                ResumeStore.Clear();
                session.Surrender();
                GoHome();
            });
        }

        // 라운드를 다시 고름: 판만 내리고(메뉴로 가지 않고) 같은 기록을 처음부터 다시 연다
        void GoQuietForReseek()
        {
            if (player != null) player.Stop();
            coinPanel.Hide(); spellPanel.Hide(); coinBridge = null;
            Detach();
            mull.Close(false); result.Hide(); banner.Hide(); banners.Clear();
            replay = null;
        }

        bool onlineToRoom = true, expToLobby;
        void GoHome()
        {
            bool wasView = viewing; var wasOnline = online; online = null;
            if (viewing) { viewing = false; Pace.Speed = speedBefore; }
            replayBar.Hide(); arcade.Hide(); emote.Clear(); rules.Hide();
            if (player != null) player.Stop();
            coinPanel.Hide(); spellPanel.Hide(); coinBridge = null;
            if (onlineCoins != null) { onlineCoins.SkipRest(); onlineCoins = null; }
            Detach();
            session = null;
            mull.Close(false); result.Hide(); banner.Hide(); banners.Clear();
            board.gameObject.SetActive(false);
            replay = null;
            if (wasOnline != null) { if (OnlineExit != null) OnlineExit(onlineToRoom); else menus.Home(); }
            else if (wasView && ReplayExit != null) ReplayExit();
            else if (wasView && menus.WantsHome) menus.ShowJournal("replay");
            else if (lastLaunch != null && lastLaunch.exp && menus.WantsHome) { var to = expToLobby; expToLobby = false; if (to) menus.Home(); else menus.ShowExpedition(); }
            else if (menus.WantsHome) menus.Home(); else ShowStart();
            Bgm.Scene("title");
        }

        // 결과 창 "다시 하기": 대기실에서 연 판이면 같은 덱 · 상대 · 난이도로 새 시드(맞춤 덱도 새로), 아니면 시작 화면의 고른 것으로
        void Again()
        {
            if (lastLaunch != null && lastLaunch.exp) { GoHome(); return; }   // 원정 판: 다시 하기 대신 원정 화면으로
            if (lastLaunch != null && Online.LoggedIn)
            {
                menus.LaunchServerAi(lastLaunch.g0, lastLaunch.g1, lastLaunch.level);   // 새 판 번호 · 시드(matchStart)
                return;
            }
            NewGame();
        }

        // ── 매 프레임 ──
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            now += dt;
            board.TickFx(dt);
            banner.Tick(dt);
            homeToast.Tick(dt);
            rotate.Tick();
            menus.Tick(dt);
            // 창 크기가 바뀌면 잠깐(0.25초) 멈춘 뒤 메뉴를 다시 놓는다
            var ms = MenuSize;
            if ((ms - menuSizeSeen).sqrMagnitude > 1) { menuSizeSeen = ms; menuSizeAt = Time.unscaledTime; }
            else if (menuSizeAt > 0 && Time.unscaledTime - menuSizeAt > .25f) { menuSizeAt = 0; if (menus.Open) menus.Relayout(); }
            if (!rotate.Visible) Pointers();
            SoundKeys();
            var kbd = Keyboard.current;
            if (kbd != null && kbd.f11Key.wasPressedThisFrame) AppBoot.ToggleFullscreen();
            if (menus.Open) { if (!menus.Keys(kbd) && kbd != null && kbd.escapeKey.wasPressedThisFrame) Back(); return; }
            if (demo.Open)
            {
                demo.Tick(dt);
                if (kbd != null)
                {
                    if (kbd.escapeKey.wasPressedThisFrame) { demo.Hide(); ShowStart(); return; }
                    if (kbd.leftArrowKey.wasPressedThisFrame) demo.Go(demo.Index - 1);
                    if (kbd.rightArrowKey.wasPressedThisFrame) demo.Go(demo.Index + 1);
                    if (kbd.fKey.wasPressedThisFrame) demo.CycleLevel();
                }
                return;
            }
            if (kbd != null && kbd.escapeKey.wasPressedThisFrame && !rotate.Visible && (input == null || session == null || input.Blocked())) Back();
            if (session == null) return;
            TickReplay();
            emote.Tick(now);
            if (arcade.Open)
            {
                arcade.Place(ArcadeRect()); arcade.Tick(now);
                // 판 입력이 막힌 동안(띠 · 전투 · 컴퓨터 차례)에도 상자는 누를 수 있다(웹처럼 라운드 안 언제든)
                if (input != null && input.Blocked() && !result.Open && !mull.Open && !coinPanel.Open && !spellPanel.Open && !menus.Open && !quitting)
                { var fa = PointerFrame.Read((RectTransform)board.transform); if (fa.any && fa.up && arcade.Contains(fa.at)) arcade.Tap(fa.at); }
            }
            SaveResume(false);
            if (Replaying) return;
            TickView();
            var n = session.Need;

            // 띠: 앞 일이 끝난 뒤 차례로
            if (!banner.Active && banners.Count > 0 && now >= busyUntil && !mull.Open)
            {
                var b = banners.Dequeue();
                banner.Show(b, Size, b.kind == "coin" ? Pace.FirstBanner : Pace.BannerBase);
                BannerSound(b);
                input.Refresh();
            }

            // 멀리건
            if (n.kind == NeedKind.Mulligan && n.who == Human && !viewing && !mull.Open && mullOpenAt >= 0 && now >= mullOpenAt)
            {
                mullOpenAt = float.MaxValue;
                mull.Show(session.M, session.M.players[Human], Size);
            }
            if (mull.Open && online != null && n.kind != NeedKind.Mulligan) { mull.Close(false); input.ShowToast("시간이 다 되어 그대로 시작합니다."); }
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
            TickCoins(dt);

            // 턴 시계(내 준비에서만, 창 · 띠 · 드로우 동안 멈춤)
            if (session != null)
            {
                var m = session.M;
                string ck = m.turn + ":" + m.phase;
                if (ck != clockKey) { clockKey = ck; turnClock.Reset(); }
                bool run = !viewing && input.Ctrl && !input.Ask.Open && !banner.Active && banners.Count == 0 && now >= clockHold && !mull.Open && !(online == null && guideView != null && guideView.Visible);
                string before = turnClock.Text;
                if (turnClock.Tick(dt, run)) { if (!viewing && !(SettingsPanel.TurnLimitOff && Online.LoggedIn && Online.Net.Me.Value<bool?>("admin") == true)) input.TimeUp(); }   // 6단계 Task 12: 관리자는 설정에서 시간 제한을 끌 수 있다(js turnLimitOn)
                else if (input.Ctrl && turnClock.Text != before) input.Refresh();
            }

            TickGuide(dt);

            // 끝 → 결과 창
            PollNote();
            if (session != null && overAt >= 0 && now >= overAt && !quitting)
            {
                overAt = -1;
                if (viewing) result.Show(session.M, Human, Size, "처음부터 다시", "나가기");
                else if (online != null) result.Show(session.M, Human, Size, "방으로", "대기실로");
                else if (curMeta != null && curMeta.exp) { result.Show(session.M, Human, Size, "원정으로", "대기실로"); if (endLine != null) result.Note = endLine; }
                else { result.Show(session.M, Human, Size); if (endLine != null) result.Note = endLine; }
            }
        }

        // 다시보기: 앞 일(띠 · 드로우 · 전투 · 컴퓨터 수 · 코인 창)이 다 끝난 뒤 박자마다 기록의 사람 수 하나
        void TickView()
        {
            if (viewing && replayBar.Open && replayBar.Canvas != Size && !result.Open) ShowBar();   // 창 크기가 바뀌면 판 배치를 따라
            if (!viewing || replay == null || replay.Live || session == null) return;
            if (now < viewNextAt || now < busyUntil || banner.Active || banners.Count > 0 || coinPanel.Open || spellPanel.Open) return;
            if (player != null && player.Playing) return;
            if (session.PendingAiActs != null) return;
            var n = session.Need;
            if (replay.ViewStep())
            {
                var la = session.M.vlog != null && session.M.vlog.Count > 0 ? session.M.vlog[session.M.vlog.Count - 1] : null;
                viewNextAt = now + Pace.T(n.kind == NeedKind.Prep && la != null && la.t == "act" ? Pace.AiBeat(la.fn) : Pace.AiEnd);
                input.Refresh();
            }
            else if (replay.Live && session.M.phase != "over") input.ShowToast("기록이 여기서 끝납니다.");
        }

        void Mulligan(List<int> back)
        {
            if (session == null) return;
            if (back.Count > 0) input.ShowToast(back.Count + "장을 새로 뽑았습니다.");
            Sfx.Play("mulligan");
            session.Mulligan(back);
        }

        void Pointers()
        {
            if (rules.Open)
            {
                rules.Pointer(PointerFrame.Read(canvasRoot));
                var ms = Mouse.current; if (ms != null) { float dy = ms.scroll.ReadValue().y; if (dy != 0) rules.Wheel(dy * .6f); }
                return;
            }
            if (input != null && input.Ask.Open)
            {
                // 판 입력이 막힌 동안(멀리건 · 코인 창) 뜬 확인 창은 여기서 누른다
                if (input.Blocked()) { var fa = PointerFrame.Read(canvasRoot); if (fa.any && fa.up) input.Ask.TapAt(fa.at); }
                return;
            }
            if (demo.Open) { var fd = PointerFrame.Read(canvasRoot); if (fd.any && fd.up && demo.Tap(fd.at)) ShowStart(); return; }
            if (menus.Open) { var fl = PointerFrame.Read(menuRoot); menus.Pointer(fl); return; }
            if (viewing && replayBar.Open && !result.Open)
            {
                var fv = PointerFrame.Read(canvasRoot);
                if (fv.any && fv.up && replayBar.Tap(fv.at)) return;
                if (!coinPanel.Open) return;
            }
            if (!(start.Open || mull.Open || result.Open || coinPanel.Open)) return;
            var f = PointerFrame.Read(canvasRoot);
            if (coinPanel.Open) { if (f.any && f.up) coinPanel.Tap(f.at); return; }
            if (!f.any || !f.up) return;
            if (start.Open)
            {
                switch (start.Tap(f.at))
                {
                    case StartScreen.Pick.Start: start.Hide(); NewGame(); break;
                    case StartScreen.Pick.Watch: SceneManager.LoadScene("Watch"); break;
                    case StartScreen.Pick.FxDemo: start.Hide(); demo.Show(Size); break;
                    case StartScreen.Pick.Account: AccountPressed(); break;
                    case StartScreen.Pick.Resume:
                        {
                            var r = ResumeStore.Load();
                            if (r == null) { ShowStart(); break; }
                            start.Hide(); NewGame(r); break;
                        }
                }
                return;
            }
            if (mull.Open) { var back = mull.Tap(f.at); if (back != null) Mulligan(back); return; }
            if (result.Open)
            {
                var r = result.Tap(f.at);
                if (online != null) { onlineToRoom = r == "again"; GoHome(); onlineToRoom = true; }
                else if (r == "again") { if (viewing) PlayReplay(viewRec, 1, replayBar.Speed); else Again(); }
                else if (r == "home") { expToLobby = lastLaunch != null && lastLaunch.exp; GoHome(); }
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (session == null) return;
            if (paused) { SaveResume(true); session.Pause(); } else session.Resume();
        }

        void OnApplicationQuit() { SaveResume(true); }
    }
}
