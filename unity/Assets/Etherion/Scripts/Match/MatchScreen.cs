using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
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
        CoinClashPanel coinPanel;
        SpellCoinPanel spellPanel;
        CoinBridge coinBridge;
        const string PrefAuto = "etherion.pref.coinAuto", PrefNoFlip = "etherion.pref.coinNoFlip";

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
            coinPanel = new CoinClashPanel(canvasRoot);
            coinPanel.AutoChanged = on => PlayerPrefs.SetString(PrefAuto, on ? "on" : "off");
            coinPanel.NoFlipChanged = on => PlayerPrefs.SetString(PrefNoFlip, on ? "on" : "off");
            spellPanel = new SpellCoinPanel(canvasRoot);
            result = new ResultPanel(canvasRoot);
            start = new StartScreen(canvasRoot, D);
            start.Show(Size);
            start.RunSelfCheck(D);
            Bgm.Scene("title");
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
            Bgm.Scene("play");
            if (input == null)
            {
                input = PrepInput.Attach(board, session);
                input.Blocked = () => start.Open || mull.Open || result.Open || banner.Active || quitting || coinPanel.Open || spellPanel.Open;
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
            player.Clash += OnClash;
            player.SpellCoin += OnSpellCoin;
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
        void OnCombat(CombatRun c) { }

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
            if (kb == null || (input != null && input.Ask.Open)) return;
            if (kb.mKey.wasPressedThisFrame) { bool on = Bgm.Toggle(); if (input != null && session != null) input.ShowToast(on ? "음악을 켰습니다." : "음악을 껐습니다."); }
            if (kb.nKey.wasPressedThisFrame) { bool on = Sfx.Toggle(); if (input != null && session != null) input.ShowToast(on ? "효과음을 켰습니다." : "효과음을 껐습니다."); }
        }

        // 코인 맞붙음 걸음: 창을 열고, 닫히면 남은 내 물음을 "아니요"로 답한 뒤 재생을 잇는다
        void OnClash(CombatRun run, Etherion.Core.Combat.FxCoin c)
        {
            coinBridge = new CoinBridge(session, run, c);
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
                    coinBridge = null;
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
            coinPanel.Hide(); spellPanel.Hide(); coinBridge = null;
            Detach();
            session = null;
            mull.Close(false); result.Hide(); banner.Hide(); banners.Clear();
            board.gameObject.SetActive(false);
            start.Show(Size);
            Bgm.Scene("title");
        }

        // ── 매 프레임 ──
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            now += dt;
            board.TickFx(dt);
            banner.Tick(dt);
            Pointers();
            SoundKeys();
            if (session == null) return;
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
            TickCoins(dt);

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
            Sfx.Play("mulligan");
            session.Mulligan(back);
        }

        void Pointers()
        {
            if (!(start.Open || mull.Open || result.Open || coinPanel.Open)) return;
            if (input != null && input.Ask.Open) return;
            var f = PointerFrame.Read(canvasRoot);
            if (coinPanel.Open) { if (f.any && f.up) coinPanel.Tap(f.at); return; }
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
