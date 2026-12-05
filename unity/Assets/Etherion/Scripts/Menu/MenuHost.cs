using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Etherion.Client
{
    // 6단계 Task 3: 메뉴 장면 틀 — 타이틀 → (서버 확인 · 로그인) → 대기실, 위 띠 · 확인 창 · 컴퓨터와 대전 창 · 토스트.
    //   한 번에 화면 하나(타이틀 · 로그인 · 대기실 — 앞으로 상점 · 교역소 …도 여기에), 그 위에 창(확인 · 대전 고르기).
    //   서버 주소가 없으면(오프라인 시험판) 타이틀 → 연습 대전 시작 화면(ShowPractice — 예전 StartScreen).
    public sealed class MenuHost
    {
        readonly GameData D;
        readonly Func<Vector2> size;
        readonly ToastView toast;
        public readonly TitleScreen Title;
        public readonly LoginScreen Login;
        public readonly LobbyScreen Lobby;
        public readonly DeckEditor Editor;
        public readonly ShopScreen Shop;
        public readonly TradeScreen Trade;
        public readonly JournalScreen Journal;
        public readonly BookScreen Book;
        public readonly MapScreen Map;
        public readonly ExpeditionScreen Exp;
        public readonly VaultScreen Vault;
        public readonly RoomScreen Rooms;
        public readonly ForgeScreen Forge;
        public readonly TopBar Bar;
        public readonly AiSetupPanel AiSetup;
        public readonly AskModal Ask;
        public readonly TutorialScreen Tut;   // 6단계 Task 11: 튜토리얼 · 1분 만에 알기 · 대기실 둘러보기 · 전투 배우기
        public readonly SettingsPanel Settings;   // 6단계 Task 12: 설정 창 · 계정 관리
        public readonly TrialPanel TrialWin;      // 6단계 Task 13: 친구 초대 체험 덱 카드 보기
        public readonly SoundPanel Sound;     // 6단계 Task 11: 위 띠 소리 창(음량 슬라이더)
        float soundClosedAt = -1;
        public LobbyChat Chat { get; private set; }
        Task<bool> boot;
        Net hooked;
        bool needLogin;

        public Action<ResumeData> LaunchAi;   // 대기실에서 연 컴퓨터 판(내 저장 덱 · 맞춤 덱)
        public Action ShowPractice;           // 연습 대전 시작 화면(오프라인)
        public Func<ResumeData> PendingResume;  // 기기에 남은 이어할 판
        public Action<ResumeData> Resume;
        public Action<ReplayRec> PlayReplay;  // 수첩 다시보기 → 판 화면
        public Action<OnlineSession> PlayOnline;   // 방에서 대전이 시작됨 → 판 화면(서버가 갖는 판)
        bool resumeAsked;
        public bool WantsHome { get { return Online.LoggedIn || needLogin; } }

        public MenuHost(RectTransform parent, GameData d, Func<Vector2> sizeOf, ToastView toastView)
        {
            D = d; size = sizeOf; toast = toastView; live = this; parentRt = parent;
            Lobby = new LobbyScreen(parent, D);
            Editor = new DeckEditor(parent, D);
            Shop = new ShopScreen(parent, D);
            Trade = new TradeScreen(parent, D);
            Journal = new JournalScreen(parent, D);
            Book = new BookScreen(parent, D);
            Map = new MapScreen(parent, D);
            Exp = new ExpeditionScreen(parent, D);
            Vault = new VaultScreen(parent, D);
            Rooms = new RoomScreen(parent, D);
            Bar = new TopBar(parent);
            Forge = new ForgeScreen(parent, D);
            Login = new LoginScreen(parent, D);
            Title = new TitleScreen(parent);
            AiSetup = new AiSetupPanel(parent, D);
            Tut = new TutorialScreen(parent, D);
            Sound = new SoundPanel(parent, D);
            Settings = new SettingsPanel(parent, D);
            TrialWin = new TrialPanel(parent, D);
            Pace.Speed = SettingsPanel.SavedSpeed;
            Ask = new AskModal(parent);
            Tut.Act = a =>
            {
                if (a == "manual") { Tut.Hide(); ShowBook("manual"); }
                else if (a == "tour") StartTour();
                else if (a == "practice") Practice();
            };
            Tut.SpotOf = sel =>
            {
                if (sel == ".tbw-left") return Bar.Spot("left");
                if (sel == ".tbw-right") return Bar.Spot("right");
                if (sel == ".user-chip.seal") return Bar.Spot("seal");
                if (sel == ".tb-shard") return Bar.Spot("shard");
                if (sel.StartsWith(".tb-nav[data-nav=", StringComparison.Ordinal)) return Bar.Spot("nav:" + sel.Split('"')[1]);
                return Lobby.Spot(sel);
            };
            Tut.GroupOf = () => Lobby.Group;
            Tut.Seen = () => { if (Bar.Open) RefreshBar(); };
            Sound.Changed = () => { if (Bar.Open) RefreshBar(); };
            Settings.Toast = Say;
            Settings.Changed = () => { if (Bar.Open) RefreshBar(); Settings.Raise(); };
            Settings.Confirm = (head, text, yes, act) => Ask.Ask(size(), head, text, "그만두기", false, yes, true, 1, true, ok => { if (ok) act(); });
            Settings.Deleted = () => { DeviceStore.Set(Online.KeyToken, null); HideAll(); ShowTitle(); };
            Title.Entered = AfterTitle;
            Login.Entered = msg => { HookNet(); ShowLobby(); Say(msg); };
            Login.Practice = () => { Login.Hide(); ShowPractice?.Invoke(); };
            Login.Reconnect = addr => { if (!string.IsNullOrEmpty(addr) && addr != Online.ServerAddress()) DeviceStore.Set(Online.KeyServer, addr); boot = null; Connect(); };
            Lobby.Act = OnLobby;
            Editor.Act = OnEditor;
            Editor.Toast = Say;
            Shop.Toast = Say;
            Shop.Act = OnShop;
            Shop.Confirm = (head, text, yes, act) => Ask.Ask(size(), head, text, "취소", false, yes, true, 1, true, ok => { if (ok) act(); });
            Trade.Toast = Say;
            Trade.Act = a => { if (a == "changed") RefreshBar(); };
            Trade.Confirm = (head, text, yes, act) => Ask.Ask(size(), head, text, "취소", false, yes, true, 1, yes == "내리기", ok => { if (ok) act(); });
            Journal.Toast = Say;
            Book.Toast = Say;
            Map.Toast = Say;
            Exp.Toast = Say;
            Exp.Confirm = (head, text, yes, act) => Ask.Ask(size(), head, text, "취소", false, yes, true, 1, true, ok => { if (ok) act(); });
            Exp.Act = OnExp;
            Vault.Toast = Say;
            Vault.Confirm = (head, text, yes, act) => Ask.Ask(size(), head, text, "취소", false, yes, true, 1, true, ok => { if (ok) act(); });
            Vault.Act = a => { if (a.StartsWith("editor:", StringComparison.Ordinal)) ShowEditor(a.Substring(7)); else if (a == "changed") RefreshBar(); };
            Map.Chronicle = at => ShowBook("chronicle", at);
            Journal.Replays = ReplayStore.All;
            Journal.RemoveReplay = ReplayStore.Remove;
            Journal.Act = a =>
            {
                if (a == "changed") { RefreshBar(); return; }
                if (a.StartsWith("replay:", StringComparison.Ordinal))
                {
                    var l = ReplayStore.All(); int i; if (!int.TryParse(a.Substring(7), out i) || i < 0 || i >= l.Count) { Say("기록을 찾지 못했습니다."); return; }
                    HideAll(); PlayReplay?.Invoke(l[i]);
                }
            };
            Rooms.Toast = Say;
            Rooms.Lobby = () => { LeaveRooms(); ShowLobby(); };
            Rooms.C.Out = msg => MainThread.Post(() => { if (Rooms.Open) Say(msg); else if (!string.IsNullOrEmpty(msg) && Open) Say(msg); });
            Rooms.C.MatchReady = mid => MainThread.Post(() => JoinOnline(mid));
            Forge.Toast = Say;
            Forge.Closed = ids =>
            {
                if (ids.Count == 0 || Online.Net == null) return;
                var me = Online.Net.Me;
                if (Shop.Open) Shop.Refresh(me, Online.Net.Stock, Online.Net.Shop);
                if (Editor.Open) Editor.Refresh(me);
                RefreshBar();
            };
            Editor.Confirm = (head, text, yes) =>
            {
                if (yes == null) { Ask.Ask(size(), head, text, "확인", true, "확인", true, 1, false, _ => { }); return; }
                Ask.Ask(size(), head, text, "취소", false, "비우기", true, 1, true, ok => { if (ok) yes(); });
            };
        }

        public bool Open { get { return Title.Open || Login.Open || Lobby.Open || Editor.Open || Shop.Open || Trade.Open || Journal.Open || Book.Open || Map.Open || Exp.Open || Vault.Open || Rooms.Open || Forge.Open || AiSetup.Open || Ask.Open || Tut.Open || Settings.Open || TrialWin.Open; } }
        public bool HasServer { get { return Online.ServerAddress() != null; } }

        void Say(string msg) { if (!string.IsNullOrEmpty(msg)) toast.Show(msg, size()); }

        // ── 타이틀 ── 서버 확인은 타이틀이 떠 있는 동안 미리 시작한다
        public static bool SkipTitle;   // 말을 바꿔 장면을 다시 읽음 → 타이틀 없이 바로 이어서(SettingsPanel.Reload)
        // ── 7단계 Task 2: 데이터 묶음 · 앱 업데이트(Net/DataSync) ──
        //   받아 둔 묶음은 안전한 때(타이틀 뒤 · 서버에 붙은 뒤 · 판에서 돌아올 때 · 대기실에서 받았을 때)에 바꾸고 장면을 다시 읽는다(화면이 GameData를 들고 있음)
        static MenuHost live; readonly RectTransform parentRt;
        static string sayAfterReload; static bool updateShown;
        static MenuHost() { DataSync.Changed += () => MainThread.Post(() => { if (live != null && live.parentRt != null) live.OnData(); }); }
        void OnData()
        {
            if (DataSync.UpdateNeeded != null) { if (Open && !Title.Open) ShowUpdate(); return; }
            if (Open && !Title.Open && !Login.Open && !launching) ApplyData();
        }
        bool ApplyData()
        {
            if (!DataBundle.HasPending || !DataBundle.ApplyPending()) return false;
            sayAfterReload = "새 카드 데이터를 받았습니다.";
            SkipTitle = true;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            return true;
        }
        void ShowUpdate()
        {
            if (updateShown || DataSync.UpdateNeeded == null) return;
            updateShown = true;
            var url = DataSync.UpdateUrl;
            Ask.Ask(size(), "새 버전의 앱이 필요합니다", "카드 데이터가 이 앱보다 새 앱(" + DataSync.UpdateNeeded + " 이상)을 요구합니다. 지금 앱 " + DataBundle.AppVersion + "에서는 온라인 대전 · 보상이 있는 판을 시작할 수 없습니다 — 앱을 업데이트해 주세요.",
                "닫기", false, url != null ? "내려받기" : "확인", url != null, 1, false, go => { if (go && url != null) Application.OpenURL(url); });
        }
        void AfterReload() { if (sayAfterReload != null) { Say(sayAfterReload); sayAfterReload = null; } if (DataSync.UpdateNeeded != null) ShowUpdate(); }

        public void ShowTitle()
        {
            if (SkipTitle) { SkipTitle = false; HideAll(); if (HasServer && boot == null) boot = Online.Boot(); AfterTitle(); return; }
            SkipTitle = false;
            HideAll();
            Title.Foot = HasServer ? null : "오프라인 시험판 — 컴퓨터와 연습 대전";
            Title.Show(size());
            if (HasServer && boot == null) boot = Online.Boot();
            Bgm.Scene("title");
        }

        void AfterTitle()
        {
            if (ApplyData()) return;
            if (!HasServer) { ShowPractice?.Invoke(); return; }
            if (Online.LoggedIn) { HookNet(); ShowLobby(); Say("다시 왔습니다, " + (string)Online.Net.Me["id"] + "."); return; }
            Connect();
        }

        // 서버에 붙기 → 저장한 토큰으로 다시 들어가기 → 안 되면 로그인 화면 · 닿지 않으면 오프라인 창
        public async void Connect()
        {
            HideAll();
            Login.ShowConnecting(size());
            if (boot == null || boot.IsCompleted && !boot.Result) boot = Online.Boot();
            bool reached;
            try { reached = await boot; } catch (Exception) { reached = false; }
            if (!Login.Open) return;   // 기다리는 동안 다른 데로 감
            if (ApplyData()) return;
            if (Online.LoggedIn) { HookNet(); ShowLobby(); Say("다시 왔습니다, " + (string)Online.Net.Me["id"] + "."); }
            else if (reached) Login.Show(size(), Online.Net);
            else { boot = null; Login.ShowOffline(size(), Online.ServerAddress()); }
        }

        // 판이 끝나 돌아올 때: 로그인했으면 대기실, 아니면 연습 시작 화면
        public void Home()
        {
            if (ApplyData()) return;
            if (needLogin && Online.Ready) { needLogin = false; HideAll(); Login.Show(size(), Online.Net, "로그인이 끝났습니다. 다시 로그인해 주세요."); return; }
            if (Online.LoggedIn) ShowLobby(); else ShowPractice?.Invoke();
        }

        void HookNet()
        {
            needLogin = false;
            if (hooked == Online.Net) return;
            if (hooked != null) { hooked.Lost -= OnLost; hooked.Changed -= OnChanged; }
            hooked = Online.Net;
            if (hooked != null) { hooked.Lost += OnLost; hooked.Changed += OnChanged; }
            if (Chat != null) Chat.Stop();
            Chat = hooked != null ? new LobbyChat(hooked) : null;
            if (Chat != null) Chat.Changed += () => MainThread.Post(() => Lobby.ChatChanged());
        }

        void OnLost()
        {
            MainThread.Post(() =>
            {
                DeviceStore.Set(Online.KeyToken, null);
                if (Chat != null) Chat.Stop();
                needLogin = true;
                if (Lobby.Open || Editor.Open || Shop.Open || Trade.Open || Journal.Open || Book.Open || Map.Open || Exp.Open || Vault.Open || Rooms.Open) { LeaveRooms(); Home(); }
            });
        }
        void OnChanged() { MainThread.Post(() => { CheckRewardLog(); if (Lobby.Open) ShowLobby(); else if (Editor.Open && Online.Net != null) Editor.Refresh(Online.Net.Me); else if (Forge.Open && Online.Net != null) Forge.Refresh(Online.Net.Me); if (Shop.Open && Online.Net != null) { Shop.Refresh(Online.Net.Me, Online.Net.Stock, Online.Net.Shop); RefreshBar(); } if (Trade.Open && Online.Net != null) { Trade.Refresh(Online.Net.Me); RefreshBar(); } if (Journal.Open && Online.Net != null) { Journal.Refresh(Online.Net.Me); RefreshBar(); } if (Rooms.Open) Rooms.Draw(); }); }

        // ── 대기실 ──
        public void ShowLobby()
        {
            if (!Online.LoggedIn) { Home(); return; }
            Title.Hide(); Login.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); LeaveRooms();
            var me = Online.Net.Me;
            Lobby.Chat = Chat;
            Lobby.Show(size(), me);
            AfterReload();
            Bar.Current = "lobby";
            Bar.Show(size(), me, "대기실", !SoundPrefs.AllOff);
            if (Chat != null) Chat.Start();
            AskResume();
        }

        // 로그인한 뒤 처음 대기실에 올 때 한 번: 끝나지 않은 판이 기기에 있으면 묻는다
        void AskResume()
        {
            if (resumeAsked || PendingResume == null) return;
            resumeAsked = true;
            var r = PendingResume();
            if (r == null) return;
            string Name(string g) { return g != null && D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name : g; }
            Ask.Ask(size(), "끝나지 않은 판", "라운드 " + BannerText.RoundOf(Mathf.Max(1, r.turn)) + " · " + Name(r.g0) + " 대 " + Name(r.g1) + " — 이어서 할까요?\n새로 시작하면 이 판은 지워집니다.", "지우기", false, "이어하기", true, 1, false, ok =>
            {
                if (!ok) { ResumeStore.Clear(); return; }
                var again = PendingResume();
                if (again == null) return;
                HideAll();
                Resume?.Invoke(again);
            });
        }

        void HideAll()
        {
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); Rooms.Hide(); Forge.Hide(); Bar.Hide(); AiSetup.Hide(); Ask.Close(); Tut.Hide(); Sound.Hide(); Settings.Hide(); TrialWin.Hide();
            if (Chat != null) Chat.Stop();
        }

        // 판을 열 때
        public void HideForMatch() { HideAll(); }

        static readonly (string key, string name, int task)[] Later =
        {
        };

        void OnNav(string key)
        {
            switch (key)
            {
                case "lobby": if (Editor.Open && Editor.F != null) Lobby.Select(Editor.F); ShowLobby(); return;
                case "shop": ShowShop(Editor.Open ? Editor.F : Lobby.Open ? Lobby.Group : null); return;
                case "trade": ShowTrade(); return;
                case "journal": ShowJournal(); return;
                case "chronicle": ShowBook("chronicle"); return;
                case "map": ShowMap(); return;
                case "admin": ShowVault(); return;
                case "settings": Sound.Hide(); Settings.Show(size(), Online.Net); return;
                case "sound":
                    // 소리 창을 열고 닫기(방금 창 밖 누르기로 닫혔으면 다시 열지 않는다)
                    if (Sound.Open) { Sound.Hide(); return; }
                    if (Time.unscaledTime - soundClosedAt < .35f) return;
                    Sound.Show(size(), Bar.SoundRect);
                    return;
                case "tutorial": Sound.Hide(); Tut.ShowMenu(size()); return;
                case "exit": AskExit(); return;
            }
            foreach (var l in Later) if (l.key == key) { Say(l.name + "은(는) Unity판에 곧 옮겨 옵니다(6단계 Task " + l.task + ")."); return; }
        }

        void AskExit()
        {
            Ask.Ask(size(), "게임에서 나갈까요?", "처음 화면으로 돌아갑니다. 다시 들어오려면 로그인해야 합니다.", "취소", false, "나가기", true, 1, false, async ok =>
            {
                if (!ok) return;
                HideAll();
                if (Online.Net != null) { await Online.Net.Logout(); DeviceStore.Set(Online.KeyToken, null); }
                ShowTitle();
            });
        }

        void OnLobby(string act)
        {
            switch (act)
            {
                case "locked": Say("보유하지 않은 덱입니다."); return;
                case "unplayable": Say("저장된 " + D.RULES.deckSize + "장 덱이 있어야 대전할 수 있습니다."); return;
                case "editor": ShowEditor(Lobby.Group); return;
                case "pvp":
                    if (!LobbyData.Playable(D, Lobby.Me, Lobby.Group)) { OnLobby("unplayable"); return; }
                    ShowRooms(Lobby.Group); return;
                case "send": SendChat(); return;
                case "exp": ShowExpedition(); return;
                case "trial:view": if (LobbyData.Trial(D, Lobby.Me) != null) TrialWin.Show(size(), Lobby.Me); else TrialOver(); return;
                case "trial:ai": StartTrial(false); return;
                case "trial:online": StartTrial(true); return;
                case "ai":
                    if (!LobbyData.Playable(D, Lobby.Me, Lobby.Group)) { OnLobby("unplayable"); return; }
                    AiSetup.Show(size(), ok => { if (ok) StartAi(); });
                    return;
            }
        }

        // ── 덱 조정실 ──
        public void ShowEditor(string g)
        {
            if (!Online.LoggedIn) { Home(); return; }
            var me = Online.Net.Me;
            if (!LobbyData.Owns(me, g)) { Say("보유하지 않은 덱입니다."); return; }
            Lobby.Hide(); if (Chat != null) Chat.Stop();
            Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); LeaveRooms();
            Editor.Show(size(), me, g, Online.Net);
            Bar.Current = null;
            Bar.Show(size(), me, "덱 조정실", !SoundPrefs.AllOff);
        }

        void OnEditor(string act)
        {
            switch (act)
            {
                case "back":
                    if (Editor.E != null && Editor.E.Dirty) Say("고치던 덱은 초안으로 남아 있습니다. 다시 오면 이어서 고칠 수 있습니다.");
                    if (Editor.F != null) Lobby.Select(Editor.F);
                    ShowLobby(); return;
                case "shop": ShowShop(Editor.F); return;
                default: if (act.StartsWith("forge:", StringComparison.Ordinal)) ShowForge(act.Substring(6)); return;
                case "play":
                    if (Editor.E == null || !Editor.E.CanPlay) return;
                    Lobby.Select(Editor.F);
                    AiSetup.Show(size(), ok => { if (ok) StartAi(); });
                    return;
            }
        }

        // ── 상점 ── node: 처음 고를 조직도 칸(깃발이면 그 단체 · 없으면 그대로)
        public void ShowShop(string node = null, string focus = null)
        {
            if (!Online.LoggedIn) { Home(); return; }
            var net = Online.Net;
            Lobby.Hide(); Editor.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Shop.Show(size(), net.Me, net.Stock, net.Shop, net, node, focus);
            Bar.Current = "shop";
            Bar.Show(size(), net.Me, "린데어 상점", !SoundPrefs.AllOff);
        }

        void OnShop(string act)
        {
            if (act == "changed") { RefreshBar(); return; }
            if (act.StartsWith("forge:", StringComparison.Ordinal)) { ShowForge(act.Substring(6)); return; }
            if (act.StartsWith("editor:", StringComparison.Ordinal))
            {
                var p = act.Substring(7).Split(':');
                ShowEditor(p[0]);
                if (p.Length > 1 && Editor.Open) Editor.Focus(p[1]);
            }
        }

        // ── 교역소 ──
        public void ShowTrade(string tab = null)
        {
            if (!Online.LoggedIn) { Home(); return; }
            var net = Online.Net;
            Lobby.Hide(); Editor.Hide(); Shop.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Trade.Show(size(), net.Me, net, tab);
            Bar.Current = "trade";
            RefreshBar();
        }

        // ── 퀘스트 수첩 ──
        public void ShowJournal(string tab = null)
        {
            if (!Online.LoggedIn) { Home(); return; }
            var net = Online.Net;
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Journal.Show(size(), net.Me, net, tab);
            Bar.Current = "journal";
            RefreshBar();
        }

        // ── 읽을거리(매뉴얼 · 룰북 · 연대기) ──
        public void ShowBook(string kind, string at = null)
        {
            if (!Online.LoggedIn) { Home(); return; }
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Map.Hide(); Exp.Hide(); Vault.Hide();
            Book.Show(size(), kind, at);
            Bar.Current = "chronicle";
            RefreshBar();
        }

        public void ShowMap(string sel = null)
        {
            if (!Online.LoggedIn) { Home(); return; }
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Map.Show(size(), sel);
            Bar.Current = "map";
            RefreshBar();
        }

        // ── 6단계 Task 12: 칠룡의 고리 원정(이어하기만) ──
        public void ShowExpedition()
        {
            if (!Online.LoggedIn) { Home(); return; }
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Exp.Show(size(), Online.Net.Me);
            Bar.Current = "lobby";
            RefreshBar();
        }
        // 6단계 Task 12: 관리자 보관소(관리자만)
        public void ShowVault(string tab = null)
        {
            if (!Online.LoggedIn || Online.Net.Me?.Value<bool?>("admin") != true) { ShowLobby(); return; }
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); LeaveRooms(); if (Chat != null) Chat.Stop();
            Vault.Show(size(), Online.Net, tab);
            Bar.Current = "admin";
            RefreshBar();
        }

        void OnExp(string a)
        {
            switch (a)
            {
                case "lobby": ShowLobby(); return;
                case "map": ShowMap(); return;
                case "changed": if (Online.Net != null) Online.Net.SoftFlush(); return;
                case "fight": LaunchExp(); return;
            }
        }
        // 원정 판: 원정 덱(내 깃발) 대 상대 깃발의 기본 덱 · 판 규칙(용 · 빈 자리) · 서버 판 번호(matchStart mode exp — 검산)
        public async void LaunchExp()
        {
            if (launching || !Online.LoggedIn) return;
            var x = new ExpData(D, Online.Net.Me);
            if (!x.InProgress || x.Pending != null || x.Node == null) { Exp.Draw(); return; }
            launching = true;
            try
            {
                long seed = (long)(uint)UnityEngine.Random.Range(int.MinValue, int.MaxValue);
                string mid = null;
                if (MatchRewards.Eligible)
                {
                    var (id, s, msg) = await MatchRewards.Start(Online.Net, x.Group, "exp", x.Stage);
                    if (id != null) { mid = id; if (s.HasValue) seed = s.Value; }
                    else Say("이번 판은 보상 없이 둡니다: " + msg);
                }
                if (!Online.LoggedIn) { Home(); return; }
                x = new ExpData(D, Online.Net.Me);
                var (opp, name, rules) = x.Fight(seed);
                var r = new ResumeData
                {
                    seed = seed, g0 = x.Group, g1 = opp, level = "normal", c0 = ResumeStore.List(x.Deck), c1 = null,
                    n0 = (string)Online.Net.Me["id"], n1 = name, mid = mid, exp = true, rules = rules,
                };
                HideAll();
                LaunchAi?.Invoke(r);
            }
            finally { launching = false; }
        }
        // 원정 판이 끝남(판 화면 OnOver): 이기면 보상 후보 · 지면 끝 — 기기 soft 칸
        public void ExpEnded(bool won)
        {
            if (!Online.LoggedIn) return;
            new ExpData(D, Online.Net.Me).OnEnd(won, new System.Random());
            Online.Net.SoftFlush();
        }

        // ── 온라인 대전(방) ──
        public void ShowRooms(string flag = null, bool trial = false)
        {
            if (!Online.LoggedIn) { Home(); return; }
            var net = Online.Net;
            Title.Hide(); Login.Hide(); Lobby.Hide(); Editor.Hide(); Shop.Hide(); Trade.Hide(); Journal.Hide(); Book.Hide(); Map.Hide(); Exp.Hide(); Vault.Hide(); if (Chat != null) Chat.Stop();
            Rooms.Show(size(), net, flag ?? Lobby.Group, trial);
            Bar.Current = "lobby";
            Bar.Show(size(), net.Me, "온라인 대전", !SoundPrefs.AllOff);
        }
        // 방 밖으로(위 띠로 다른 화면 · 대기실로) — 대전 중인 판은 건드리지 않는다
        void LeaveRooms() { Rooms.Hide(); if (Rooms.C.InRoom) _ = Rooms.C.Leave(); }

        bool joining;
        async void JoinOnline(string mid)
        {
            if (joining || Online.Net == null) return;
            joining = true;
            OnlineSession s = null; string err = null;
            try { s = await OnlineSession.Join(D, Online.Net, mid); }
            catch (Exception e) { err = e.Message; }
            joining = false;
            if (s == null) { Say("대전을 열지 못했습니다. 다시 준비해 주세요." + (string.IsNullOrEmpty(err) ? "" : " (" + err + ")")); _ = Rooms.C.Back(true); return; }
            HideAll();
            PlayOnline?.Invoke(s);
        }

        // 온라인 판에서 나왔다: 방으로(다시 준비) 또는 방을 떠나 대기실로. 보상 · 전적이 바뀌었으니 다시 읽는다
        public async void AfterOnline(bool toRoom)
        {
            if (!Online.LoggedIn) { Home(); return; }
            if (toRoom && Rooms.C.InRoom) { ShowRooms(); _ = Rooms.C.Back(); }
            else { if (Rooms.C.InRoom) await Rooms.C.Leave(); ShowLobby(); }
            try { await Online.Net.Sync(); } catch (Exception e) { Debug.LogException(e); }
            RefreshBar();
        }

        // ── 합성소 ── 상점 · 덱 조정실 위에 뜨는 창(pick: 고른 카드)
        public void ShowForge(string pick = null, string mode = null)
        {
            if (!Online.LoggedIn) return;
            Forge.Show(size(), Online.Net.Me, Online.Net, pick, mode);
        }

        void RefreshBar()
        {
            string t = Shop.Open ? "린데어 상점" : Trade.Open ? "린데어 교역소" : Journal.Open ? "퀘스트 수첩" : Book.Open ? BookScreen.Title(Book.Kind) : Map.Open ? "카일란 대륙 전도" : Exp.Open ? "칠룡의 고리 원정" : Vault.Open ? "관리자 보관소" : Rooms.Open ? "온라인 대전" : Editor.Open ? "덱 조정실" : "대기실";
            Bar.TradeUnread = Trade.Open ? Trade.Unread : Online.Net != null ? Online.Net.Unread : 0;
            Bar.JournalReady = Online.Net != null ? new JournalData(D, Online.Net.Me).Ready : 0;
            CheckRewardLog();
            Bar.Show(size(), Online.Net != null ? Online.Net.Me : null, t, !SoundPrefs.AllOff);
        }

        async void SendChat()
        {
            if (Chat == null) return;
            var text = Lobby.ChatDraft;
            if (string.IsNullOrWhiteSpace(text)) return;
            var r = await Chat.Say(text);
            if (!r.ok) { Say(r.msg ?? "보내지 못했습니다."); return; }
            Lobby.ChatDraft = "";
            Sfx.Play("chat", .6f);
        }

        // 내 저장 덱 · 상대 깃발(무작위면 내 깃발 빼고) · 맞춤 덱(aiDeckFor — 덱 점수 100%, 시드로 정해짐) → 판
        public ResumeData BuildAi(string g0, string opp, string diff, long seed) { return BuildAi(D, Online.Net.Me, g0, opp, diff, seed); }
        public static ResumeData BuildAi(GameData D, Newtonsoft.Json.Linq.JObject me, string g0, string opp, string diff, long seed, bool trial = false)
        {
            var mine = trial ? LobbyData.TrialCards(D, me) : LobbyData.Cards(D, me, g0);   // v3.48 체험 덱이면 친구가 저장한 덱
            if (opp == null)
            {
                var pool = D.Manifest.groups.FindAll(x => x != g0);
                opp = pool[(int)(seed % pool.Count)];
            }
            var ai = AiDeck.AiDeckFor(D, opp, g0, mine, null, seed);
            return new ResumeData
            {
                seed = seed, g0 = g0, g1 = opp, level = diff,
                c0 = ResumeStore.List(mine), c1 = ResumeStore.List(ai.cards),
                n0 = (string)me["id"], n1 = D.T.GROUPS[opp].ai ?? D.T.GROUPS[opp].name,
            };
        }

        // v3.48 친구 초대 체험 덱(대기실 띠): 컴퓨터와 대전(난이도는 지난번 것 · 상대 무작위 — 웹 startVsAI(trial)) · 온라인 대전(방 화면에서 체험 덱을 고른 채로)
        void TrialOver() { Say("체험 기간이 끝났습니다."); ShowLobby(); }
        void StartTrial(bool online)
        {
            var T = LobbyData.Trial(D, Online.Net?.Me); if (T == null) { TrialOver(); return; }
            string g = (string)T["group"];
            if (online) { ShowRooms(g, true); return; }
            string diff = PlayerPrefs.GetString(AiSetupPanel.PrefDiff, "normal") == "hard" ? "hard" : "normal";
            if (TutorialScreen.NeedIntro) { Tut.ShowIntro(size(), () => LaunchServerAi(g, null, diff, true)); return; }
            LaunchServerAi(g, null, diff, true);
        }

        // 첫 컴퓨터 대전 앞에는 "1분 만에 알기"를 한 번(js/intro.js — 닫으면 그대로 시작)
        void StartAi()
        {
            string g = Lobby.Group, opp = AiSetup.Opp, diff = AiSetup.Diff;
            if (TutorialScreen.NeedIntro) { Tut.ShowIntro(size(), () => LaunchServerAi(g, opp, diff)); return; }
            LaunchServerAi(g, opp, diff);
        }

        // ── 튜토리얼 ──
        void StartTour()
        {
            if (!Online.LoggedIn) { Home(); return; }
            ShowLobby();
            if (!Tut.StartTour(size())) Say("둘러볼 칸을 찾지 못했습니다.");
        }
        // 연습 대전: 지금 덱(없으면 저장된 덱이 있는 다른 단체)으로 컴퓨터와 — 상대 무작위 · 고른 난이도
        void Practice()
        {
            if (!Online.LoggedIn) { ShowPractice?.Invoke(); return; }
            var me = Online.Net.Me; string g = Lobby.Group;
            if (g == null || !LobbyData.Playable(D, me, g))
            {
                var ok = D.Manifest.groups.FirstOrDefault(x => LobbyData.Owns(me, x) && LobbyData.Playable(D, me, x));
                if (ok == null) { Say("저장된 " + D.RULES.deckSize + "장 덱이 있어야 연습 대전을 할 수 있습니다. 덱 조정실에서 덱을 저장하세요."); return; }
                Lobby.Select(ok); g = ok;
            }
            string diff = PlayerPrefs.GetString(AiSetupPanel.PrefDiff, "normal") == "hard" ? "hard" : "normal";
            FirstGuide.ResetForPractice();   // 전장의 첫 판 안내 · 처음 안내 · 결정화 손짓을 처음부터(웹 Tutorial.practice)
            if (TutorialScreen.NeedIntro) { Tut.ShowIntro(size(), () => LaunchServerAi(g, null, diff)); return; }
            LaunchServerAi(g, null, diff);
        }

        // 6단계 Task 9: 로그인한 모험가는 서버가 판 번호 · 시드를 준다(matchStart) — 그 시드로 맞춤 덱 · 판을 정한다. 거절되면 보상 없이 둔다
        bool launching;
        public async void LaunchServerAi(string g0, string opp, string diff, bool trial = false)
        {
            if (launching) return;
            launching = true;
            try
            {
                long seed = (long)(uint)UnityEngine.Random.Range(int.MinValue, int.MaxValue);
                string mid = null;
                if (MatchRewards.Eligible)
                {
                    var (id, s, msg) = await MatchRewards.Start(Online.Net, g0, "ai", 0, trial);
                    if (id != null) { mid = id; if (s.HasValue) seed = s.Value; }
                    else Say("이번 판은 보상 없이 둡니다: " + msg);
                }
                if (!Online.LoggedIn) { Home(); return; }
                var r = BuildAi(D, Online.Net.Me, g0, opp, diff, seed, trial); r.mid = mid;
                HideAll();
                LaunchAi?.Invoke(r);
            }
            finally { launching = false; }
        }

        // 판 확인 소식(me.rewardLog)이 새로 오면 알림(js/net.js v3.40)
        HashSet<string> rewardSeen;
        public Func<string, bool> RewardShown;   // 결과 창이 이미 보인 소식이면 참(판 화면)
        void CheckRewardLog()
        {
            var me = Online.Net?.Me; var L = me?["rewardLog"] as Newtonsoft.Json.Linq.JArray; if (L == null) return;
            var all = L.OfType<Newtonsoft.Json.Linq.JObject>().ToList();
            if (rewardSeen == null) { rewardSeen = new HashSet<string>(all.Select(MatchRewards.Key)); return; }
            foreach (var x in all)
            {
                var k = MatchRewards.Key(x); if (!rewardSeen.Add(k)) continue;
                if (RewardShown != null && RewardShown((string)x["id"])) continue;
                Say(MatchRewards.NoteLine(D, x));
            }
        }

        // ── 매 프레임 · 누르기 · 키 ──
        // 창 크기가 바뀌었을 때(최대화 · 창 끌기 · 전체 화면) 지금 화면을 새 크기로 다시 놓는다 — 타이틀 · 대기실(창이 떠 있으면 그대로 둔다)
        public void Relayout()
        {
            if (Ask.Open || Settings.Open || Tut.Open || Sound.Open || AiSetup.Open || TrialWin.Open) return;
            if (Title.Open && !Title.Leaving) Title.Show(size());
            else if (Lobby.Open) ShowLobby();
        }

        public void Tick(float dt)
        {
            Title.Tick(dt); Login.Tick(dt); Lobby.Tick(dt); Editor.Tick(dt); Forge.Tick(dt); Trade.Tick(dt); Rooms.Tick(dt); Book.Tick(dt);
            Tut.Tick(dt); Sound.Tick();
            if (!Ask.Open) Tut.Raise();
        }

        public void Tap(Vector2 p)
        {
            if (Ask.Open) { Ask.TapAt(p); return; }
            if (Tut.Open) { Tut.Tap(p); return; }
            if (Settings.Open) { Settings.Tap(p); return; }
            if (TrialWin.Open) { TrialWin.Tap(p); return; }
            if (Sound.Open)
            {
                if (Sound.Contains(p)) { Sound.Tap(p); return; }
                Sound.Hide(); soundClosedAt = Time.unscaledTime;
            }
            if (Forge.Open) { Forge.Tap(p); return; }
            if (AiSetup.Open) { AiSetup.Tap(p); return; }
            if (Title.Open) { Title.Tap(p); return; }
            if (Login.Open) { Login.Tap(p); return; }
            if (Lobby.Open || Editor.Open || Shop.Open || Trade.Open || Journal.Open || Book.Open || Map.Open || Exp.Open || Vault.Open || Rooms.Open)
            {
                if (p.y <= TopBar.Height && !Shop.ZoomOpen && !Shop.Odds.Open && !Shop.AdminPanel.Open && !Trade.WinOpen && !Rooms.WinOpen) { var k = Bar.Tap(p); if (k != null) { Sfx.Play("ui_click", .6f); OnNav(k); } return; }
                if (Lobby.Open) Lobby.Tap(p); else if (Editor.Open) Editor.Tap(p); else if (Shop.Open) Shop.Tap(p); else if (Journal.Open) Journal.Tap(p); else if (Book.Open) Book.Tap(p); else if (Map.Open) Map.Tap(p); else if (Exp.Open) Exp.Tap(p); else if (Vault.Open) Vault.Tap(p); else if (Rooms.Open) Rooms.Tap(p); else Trade.Tap(p);
            }
        }

        // 화면의 포인터 한 프레임: 덱 조정실은 누름 · 끌기 · 굴리기를 모두 받고, 나머지는 뗄 때 누르기
        public void Pointer(PointerFrame f)
        {
            if (!f.any) return;
            if (Tut.Open && !Ask.Open) { Tut.Pointer(f); return; }
            if (Settings.Open && !Ask.Open) { if (f.up) Settings.Tap(f.at); return; }
            if (TrialWin.Open && !Ask.Open) { TrialWin.Pointer(f); return; }
            if (Sound.Open && !Ask.Open && (Sound.Dragging || Sound.Contains(f.at))) { Sound.Pointer(f); return; }
            if (Forge.Open && !Ask.Open) { Forge.Pointer(f); return; }
            if (Editor.Open && !Ask.Open && !AiSetup.Open && !(f.at.y <= TopBar.Height && !Editor.Dragging && !Editor.ZoomOpen && !Editor.CodeOpen))
            { Editor.Pointer(f); return; }
            if (Shop.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Shop.Dragging && !Shop.ZoomOpen && !Shop.Odds.Open && !Shop.AdminPanel.Open))
            { Shop.Pointer(f); return; }
            if (Trade.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Trade.Dragging && !Trade.WinOpen))
            { Trade.Pointer(f); return; }
            if (Journal.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Journal.Dragging))
            { Journal.Pointer(f); return; }
            if (Book.Open && !Ask.Open && f.at.y > TopBar.Height)
            { Book.Pointer(f); return; }
            if (Map.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Map.Dragging))
            { Map.Pointer(f); return; }
            if (Rooms.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Rooms.WinOpen))
            { Rooms.Pointer(f); return; }
            if (Vault.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Vault.WinOpen))
            { Vault.Pointer(f); return; }
            if (Exp.Open && !Ask.Open && !(f.at.y <= TopBar.Height && !Exp.DeckOpen))
            { Exp.Pointer(f); return; }
            if (f.up) Tap(f.at);
        }

        // 쓴 키면 true(밖에서 더 쓰지 않음)
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null) return false;
            bool esc = kbd.escapeKey.wasPressedThisFrame, enter = kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame;
            if (Ask.Open) { if (esc) Ask.Choose(0); return true; }
            if (Tut.Open) return Tut.Keys(kbd);
            if (Sound.Open && esc) { Sound.Hide(); return true; }
            if (Settings.Open) return Settings.Keys(kbd) || true;
            if (TrialWin.Open) return TrialWin.Keys(kbd) || true;
            if (Forge.Open) return Forge.Keys(kbd);
            if (AiSetup.Open) { if (esc) AiSetup.Choose(false); else if (enter) AiSetup.Choose(true); return true; }
            if (Title.Open) { if (enter) Title.Go(); return enter; }
            if (Login.Open) return Login.Keys(kbd) || !esc;
            if (Editor.Open) return Editor.Keys(kbd);
            if (Shop.Open) { if (Shop.Keys(kbd)) return true; if (esc) { ShowLobby(); return true; } return false; }
            if (Trade.Open) { if (Trade.Keys(kbd)) return true; if (esc) { ShowLobby(); return true; } return false; }
            if (Journal.Open) { if (Journal.Keys(kbd)) return true; if (esc) { ShowLobby(); return true; } return false; }
            if (Exp.Open) { if (Exp.Keys(kbd)) return true; if (esc) { ShowLobby(); return true; } return false; }
            if (Vault.Open) { if (Vault.Keys(kbd)) return true; if (esc && !Vault.Typing) { ShowLobby(); return true; } return false; }
            if (Map.Open) { if (Map.Keys(kbd)) return true; if (esc) { ShowLobby(); return true; } return false; }
            if (Book.Open) { if (Book.Keys(kbd)) return true; if (esc) { ShowLobby(); return true; } return false; }
            if (Rooms.Open) { if (Rooms.Keys(kbd)) return true; if (esc) { if (Rooms.C.InRoom) _ = Rooms.C.Leave(); else { LeaveRooms(); ShowLobby(); } return true; } return false; }
            if (Lobby.Open)
            {
                if (enter && Lobby.ChatFocused) { SendChat(); return true; }
                if (esc) { AskExit(); return true; }
                return Lobby.ChatFocused;   // 글을 치는 동안 M · N · F 키를 쓰지 않는다
            }
            return false;
        }

        public bool Typing { get { return Login.Open || Settings.Typing || (Lobby.Open && Lobby.ChatFocused) || (Editor.Open && Editor.Typing) || Trade.Typing || Rooms.Typing || Book.Typing || Vault.Typing || (Shop.Open && Shop.AdminPanel.Typing); } }
    }
}
