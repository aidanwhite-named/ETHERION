using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.State;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Etherion.Client
{
    // 3단계 Task 7: 준비 단계 입력. 마우스 · 손가락 · 키를 받아 InputRules로 명령을 얻고 MatchSession.Act로 둔다.
    //   좌표는 모두 Canvas 왼쪽 위 기준(1600×720 단위). Pointer* · Key는 시험이 바로 부를 수 있게 공개.
    //   UGUI 이벤트(EventSystem) 대신 Input System을 직접 읽는다 — 보드 · 크게 보기 단추 · 창을 한 곳에서 좌표로 찾으려고.
    public sealed class PrepInput : MonoBehaviour
    {
        BoardView board;
        IMatchSession session;
        FocusPanel focus;
        ToastView toast;
        AskModal ask;

        public Sel Selected { get; private set; }
        public int InspectUid { get; private set; } = -1;
        public string PeekId { get; private set; }
        public string LastToast { get; private set; }
        public FocusPanel Focus { get { return focus; } }
        public AskModal Ask { get { return ask; } }

        // 판 흐름(MatchScreen)이 끼우는 것: 입력을 막을 때(멀리건 · 결과 · 시작 화면) · 핸드 잠금(드로우) · 띠 꾸미기 · 도구 단추
        public Func<bool> Blocked = () => false;
        public Action OnBack;   // Esc인데 닫거나 풀 것이 없을 때(Task 12 뒤로 차례)
        public Func<bool> HandLocked = () => false;
        public Action<BoardUi> Decorate;
        public Action<CmdKind> Acted;                 // 6단계 Task 11: 판을 바꾼 행동이 받아들여짐(첫 판 안내 · 결정화 손짓)
        public Func<PointerFrame, bool> Intercept;    // 6단계 Task 11: 판보다 먼저 받는 누르기(첫 판 안내 말풍선) — 참이면 판에 넘기지 않음
        public Action OnSpeed, OnExit, OnRules, OnEmote, OnSettings;
        public Func<Match> View;      // 전투 재생 중이면 재생용 판(CombatPlayer.View)을 그린다

        // 누르기 · 끌기 상태
        sealed class Press { public Vector2 at, offset; public bool touch, onCard; public DragSrc src; public int uid = -1; }
        Press press;
        bool dragging;
        int lastHandUid = -1; float lastHandAt = -9; bool lastHandTouch;
        float ctrlAt = -9, zoomGoneAt = -9;
        bool wasCtrl;

        // 돌아가는 카드(놓을 수 없는 곳에 놓았을 때)
        sealed class Back { public int uid; public Vector2 from, to; public float t; }
        readonly List<Back> backs = new List<Back>();
        public bool Returning { get { return backs.Count > 0; } }

        float now;   // 시험이 Tick으로 돌리는 시계(초)

        public static PrepInput Attach(BoardView board, IMatchSession session)
        {
            var pi = board.gameObject.AddComponent<PrepInput>();
            pi.board = board; pi.session = session;
            pi.focus = new FocusPanel(board.OverLayer);
            pi.toast = new ToastView(board.OverLayer);
            pi.ask = new AskModal(board.OverLayer);
            return pi;
        }

        public void Rebind(IMatchSession s) { session = s; Selected = Sel.None; InspectUid = -1; PeekId = null; press = null; dragging = false; backs.Clear(); ask.Close(); Refresh(); }

        Match M { get { return session.M; } }
        int Me { get { return Math.Max(0, session.Me); } }
        Player MeP { get { return M.players[Me]; } }

        // 내 준비 차례이고 입력을 받을 때
        public bool Ctrl
        {
            get
            {
                if (session == null || session.Me < 0 || session.Error != null) return false;
                var n = session.Need;
                return n.kind == NeedKind.Prep && n.who == session.Me && session.Combat == null && !session.AiThinking && session.PendingAiActs == null;
            }
        }

        // ── 그리기 ──
        public void Refresh()
        {
            if (session == null) return;
            bool ctrl = Ctrl;
            if (ctrl && !wasCtrl) ctrlAt = now;
            wasCtrl = ctrl;
            if (!ctrl && Selected.kind != SelKind.None) Selected = Sel.None;
            Selected = Valid(Selected);
            var ui = new BoardUi { ctrl = ctrl, sel = Selected, dragUid = dragging && press != null ? press.uid : -1, shuffleOk = ctrl && MatchFlow.ShuffleBlock(MeP) == null };
            if (dragging && press != null) ui.glow = InputRules.DropTargets(M, MeP, press.src);
            if (Decorate != null) Decorate(ui);
            var vm = View != null ? View() : null;
            board.Render(vm ?? M, Me, ui);
            foreach (var b in backs) board.MoveCard(b.uid, Vector2.Lerp(b.from, b.to, Ease(b.t)));
            ShowFocus(ctrl);
        }

        Sel Valid(Sel s)
        {
            if (s.IsHand && !MeP.hand.Any(x => x.uid == s.uid)) return Sel.None;
            if (s.IsField && (s.slot >= MeP.field.Count || MeP.field[s.slot] == null)) return Sel.None;
            return s;
        }

        void ShowFocus(bool ctrl)
        {
            bool had = focus.Visible;
            var L = board.Layout;
            if (Selected.IsHand)
            {
                var it = MeP.hand.First(x => x.uid == Selected.uid);
                var c = Engine.C(M.D, it);
                bool can = MatchFlow.CanPlay(M, MeP, c) == null;
                var taps = new List<(Tap, string, bool)>();
                if (c.type != "item") taps.Add((Tap.DoPlace, "내기", can));
                taps.Add((Tap.DoCrystal, "결정화 C", MatchFlow.CrysOpen(M, MeP)));
                taps.Add((Tap.DoBurn, "소각 X", true));
                taps.Add((Tap.DoCancel, "취소", true));
                focus.Show(L.zoom, CardFace.Of(M, it, Me, CardSize.Zoom), taps);
            }
            else if (Selected.IsField)
            {
                var it = MeP.field[Selected.slot];
                focus.Show(L.zoom, CardFace.Of(M, it, Me, CardSize.Zoom), new List<(Tap, string, bool)> { (Tap.DoBurnField, "소각 X", true), (Tap.DoCancel, "취소", true) });
            }
            else if (InspectUid >= 0 && M.reg.ContainsKey(InspectUid) && Visible(InspectUid))
                focus.Show(L.zoom, CardFace.Of(M, M.reg[InspectUid], Me, CardSize.Zoom), null);
            else if (PeekId != null && M.D.CARDS.ContainsKey(PeekId))
                focus.Show(L.zoom, CardFace.Of(M.D, M.D.CARDS[PeekId]), null);
            else
            {
                InspectUid = -1; PeekId = null;
                focus.Hide();
            }
            if (had && !focus.Visible) zoomGoneAt = now;
        }

        bool Visible(int uid)
        {
            foreach (var p in M.players)
            {
                if (p.field.Any(x => x != null && x.uid == uid)) return true;
                if (p.idx == Me && p.hand.Any(x => x.uid == uid)) return true;
            }
            return false;
        }

        // ── 명령 실행 ──
        public bool Execute(PrepCommand c)
        {
            if (c == null || c.kind == CmdKind.None) return false;
            if (c.ChangesMatch)
            {
                var why = InputRules.WhyRefused(M, MeP, c);
                string cardId = null; CardInst ci; if (c.uid >= 0 && M.reg.TryGetValue(c.uid, out ci) && ci != null) cardId = ci.id;
                bool ok = session.Act((m, p) => c.Run(m, p));
                if (ok) { Selected = Sel.None; InspectUid = -1; PeekId = null; Sound(c.kind, cardId); Acted?.Invoke(c.kind); }
                else { if (why != null) ShowToast(why); Sfx.Play("deny", .6f); }
                Refresh();
                return ok;
            }
            switch (c.kind)
            {
                case CmdKind.Ready: TryReady(false); return true;
                case CmdKind.Select: Selected = c.sel; InspectUid = -1; PeekId = null; Sfx.Play("select", .7f); break;
                case CmdKind.Deselect: Selected = Sel.None; InspectUid = -1; PeekId = null; Sfx.Play("unselect", .6f); break;
                case CmdKind.Inspect: InspectUid = InspectUid == c.uid ? -1 : c.uid; Selected = Sel.None; PeekId = null; break;
                case CmdKind.Peek: PeekId = PeekId == c.text ? null : c.text; InspectUid = -1; if (Selected.IsField) Selected = Sel.None; break;
                case CmdKind.Toast: ShowToast(c.text); break;
            }
            Refresh();
            return true;
        }

        // 준비 행동 소리(웹 GJ:3882-3894 · FEEL): 놓기 place · 장착 휙 + 아이템마다 장착 소리 · 결정/소각 불 · 셔플
        static void Sound(CmdKind k, string id)
        {
            switch (k)
            {
                case CmdKind.Place: Sfx.Play("place"); break;
                case CmdKind.Equip: Sfx.Play("swing", .6f); Sfx.Card(id, "equip", .9f, "equip", 1, .25f); break;
                case CmdKind.Crystal: case CmdKind.BurnHand: case CmdKind.BurnField: Sfx.Play("burn", .8f); break;
                case CmdKind.Move: case CmdKind.Reorder: Sfx.Play("move"); break;
                case CmdKind.Shuffle: Sfx.Play("shuffle"); break;
            }
        }

        public void ShowToast(string s) { LastToast = s; toast.Show(s, board.Layout.canvas); }

        // 시간 끝(clockTimeUp GJ:3829): 끌던 카드를 놓고 창을 닫고 확인 없이 준비 완료
        public void TimeUp()
        {
            if (!Ctrl) return;
            if (dragging) { dragging = false; press = null; }
            ask.Close();
            ShowToast("시간이 다 되어 턴이 넘어갑니다.");
            FinishReady();
        }

        // 준비 완료(finishPrep GJ:4978): 누름은 지킴 시간(크게 보기가 닫힌 직후 650ms · 내 차례가 막 온 뒤 450ms) 안이면 버린다. Enter는 지킴 없음
        public void TryReady(bool guarded)
        {
            if (!Ctrl) return;
            if (guarded && (now - zoomGoneAt < InputRules.ReadyGuardZoomMs / 1000f || now - ctrlAt < InputRules.ReadyGuardCtrlMs / 1000f)) return;
            var me = MeP;
            switch (InputRules.ReadyCheck(M, me))
            {
                case InputRules.ReadyAsk.NoCrystal:
                    ask.Ask(board.Layout.canvas, "아직 결정화하지 않았습니다",
                        "에테르가 0이라 카드를 낼 수 없습니다. 핸드에서 <b>지금 안 쓸 카드 1장을 누른 뒤 왼쪽 구슬(에테르)을 누르면</b> 결정이 되어 에테르가 1 생깁니다.\n<color=#8a8577>결정은 판 내내 남아 매 턴 에테르를 줍니다.</color>",
                        "돌아가서 결정화", false, "그대로 마치기", true, 0, false, ok => { if (ok) AfterNoCrystal(); });
                    return;
                case InputRules.ReadyAsk.Upkeep:
                    AskUpkeep();
                    return;
            }
            FinishReady();
        }

        void AfterNoCrystal()
        {
            if (!Ctrl) return;
            if (InputRules.ReadyCheck(M, MeP) == InputRules.ReadyAsk.Upkeep || MatchFlow.Ether(M, MeP) < 0) { AskUpkeep(); return; }
            FinishReady();
        }

        void AskUpkeep()
        {
            int short_ = -MatchFlow.Ether(M, MeP);
            ask.Ask(board.Layout.canvas, "유지비가 모자랍니다",
                "이번 턴 에테르가 " + short_ + " 모자랍니다. 이대로 마치면 유지비가 큰 유닛부터 소각됩니다.\n<color=#8a8577>핸드를 결정으로 바꾸면 에테르가 늘어납니다.</color>",
                "돌아가기", false, "그대로 마치기", true, -1, true, ok => { if (ok) FinishReady(); });
        }

        void FinishReady()
        {
            if (!Ctrl) return;
            Selected = Sel.None; InspectUid = -1; PeekId = null;
            Sfx.Play("confirm", .8f);
            session.Ready();
        }

        // ── 누르기 · 끌기(Canvas 왼쪽 위 좌표) ──
        public void PointerDown(Vector2 p, bool touch)
        {
            if (ask.Open) { ask.TapAt(p); return; }
            press = new Press { at = p, touch = touch };
            if (!Ctrl || backs.Count > 0 || focus.Contains(p) || HandLocked()) return;
            int uid; Zone at;
            if (board.CardAt(p, out uid, out at) && at.owner == Me)
            {
                Rect home; board.HomeOf(uid, out home);
                press.onCard = true; press.uid = uid; press.offset = p - home.position;
                press.src = at.kind == ZoneKind.Hand ? DragSrc.Hand(uid) : DragSrc.Field(at.slot, uid);
            }
        }

        public void PointerMove(Vector2 p)
        {
            if (press == null) return;
            if (!dragging && press.onCard && (p - press.at).magnitude >= InputRules.DragThreshold && Ctrl)
            {
                dragging = true;
                Selected = Sel.None; InspectUid = -1; PeekId = null;
                Refresh();
            }
            if (dragging) board.MoveCard(press.uid, p - press.offset, 1.04f);
        }

        public void PointerUp(Vector2 p)
        {
            var pr = press; press = null;
            if (pr == null) return;
            if (dragging) { dragging = false; press = pr; EndDrag(p); press = null; return; }
            Click(p, pr.touch);
        }

        void EndDrag(Vector2 p)
        {
            var pr = press;
            Vector2 dropAt = p - pr.offset;
            var zone = board.ZoneAt(p);
            bool ok = false;
            if (pr.src.fromHand && zone.kind == ZoneKind.Hand && zone.owner == Me)
            {
                // 핸드 안에서 순서 바꾸기(handReorder GJ:4692)
                var order = board.HandOrder.Where(u => u != pr.uid).ToList();
                order.Insert(Mathf.Clamp(board.HandIndexAt(p.x, pr.uid), 0, order.Count), pr.uid);
                if (!order.SequenceEqual(board.HandOrder)) { press = null; ok = Execute(PrepCommand.Reorder(order)); }
                else ok = false;
            }
            else
            {
                var cmd = InputRules.Drop(M, MeP, pr.src, zone);
                press = null;
                if (cmd.ChangesMatch) ok = Execute(cmd);
                else if (cmd.kind == CmdKind.Toast) ShowToast(cmd.text);
            }
            press = null;
            if (ok) { Refresh(); return; }
            // 놓을 수 없는 곳: 제자리로(FT.back 300ms)
            Refresh();
            Rect home;
            if (board.HomeOf(pr.uid, out home))
            {
                backs.Add(new Back { uid = pr.uid, from = dropAt, to = home.position, t = 0 });
                board.MoveCard(pr.uid, dropAt);
            }
        }

        void Click(Vector2 p, bool touch)
        {
            bool ctrl = Ctrl;
            var me = MeP;
            var ft = focus.TapAt(p);
            if (ft.HasValue) { Execute(InputRules.Click(M, me, ctrl, Selected, ft.Value)); return; }
            if (focus.Contains(p)) return;   // 크게 본 카드 위 — 아무 일 없음
            if (board.OnReady(p)) { if (ctrl) TryReady(true); return; }
            if (board.OnShuffle(p)) { if (!HandLocked()) Execute(InputRules.Click(M, me, ctrl, Selected, Tap.Shuffle)); return; }
            if (board.OnSpeed(p)) { if (OnSpeed != null) OnSpeed(); return; }
            if (board.OnRules(p)) { if (OnRules != null) OnRules(); return; }
            if (board.OnEmote(p)) { if (OnEmote != null) OnEmote(); return; }
            if (board.OnSettings(p)) { if (OnSettings != null) OnSettings(); return; }
            if (board.OnExit(p)) { if (OnExit != null) OnExit(); return; }
            int uid; Zone at;
            if (board.CardAt(p, out uid, out at) && at.kind == ZoneKind.Hand)
            {
                if (ctrl && uid == lastHandUid && now - lastHandAt < (lastHandTouch ? InputRules.DblTouchMs : InputRules.DblMouseMs) / 1000f)
                {
                    lastHandUid = -1;
                    Selected = Sel.Hand(uid);
                    var cmd = InputRules.PlaceSelected(M, me, uid);
                    if (cmd.kind == CmdKind.Toast) { ShowToast(cmd.text); Refresh(); } else Execute(cmd);
                    return;
                }
                lastHandUid = uid; lastHandAt = now; lastHandTouch = touch;
                Execute(InputRules.Click(M, me, ctrl, Selected, Tap.HandCard, default(Zone), uid));
                return;
            }
            var zone = board.ZoneAt(p);
            switch (zone.kind)
            {
                case ZoneKind.Slot: Execute(InputRules.Click(M, me, ctrl, Selected, Tap.Slot, zone)); return;
                case ZoneKind.Altar: Execute(InputRules.Click(M, me, ctrl, Selected, Tap.Altar, zone)); return;
                case ZoneKind.Pyre: Execute(InputRules.Click(M, me, ctrl, Selected, Tap.Pyre, zone)); return;
            }
            Execute(InputRules.Click(M, me, ctrl, Selected, Tap.Empty));
        }

        // 키: "1"~"9" · "q" … · "enter" · "escape"
        public void Key(string key)
        {
            if (ask.Open)
            {
                if (key == "escape") ask.Choose(0);
                return;
            }
            if (key == "escape" && Selected.kind == SelKind.None && InspectUid < 0 && PeekId == null) { if (OnBack != null) OnBack(); return; }
            var cmd = InputRules.Key(M, MeP, Ctrl, Selected, key, HandLocked());
            if (cmd.kind == CmdKind.Ready) { TryReady(false); return; }
            if (cmd.kind == CmdKind.Deselect) { InspectUid = -1; PeekId = null; }
            Execute(cmd);
        }

        // ── 시계 ──
        public void Tick(float dt)
        {
            now += dt;
            toast.Tick(dt);
            for (int i = backs.Count - 1; i >= 0; i--)
            {
                var b = backs[i];
                b.t = Mathf.Min(1, b.t + dt / (InputRules.BackMs / 1000f));
                board.MoveCard(b.uid, Vector2.Lerp(b.from, b.to, Ease(b.t)));
                if (b.t >= 1) backs.RemoveAt(i);
            }
        }

        static float Ease(float t) { return 1 - (1 - t) * (1 - t) * (1 - t); }

        // ── Input System 읽기 ──
        static readonly (UnityEngine.InputSystem.Key key, string name)[] Keys =
        {
            (UnityEngine.InputSystem.Key.Digit1, "1"), (UnityEngine.InputSystem.Key.Digit2, "2"), (UnityEngine.InputSystem.Key.Digit3, "3"),
            (UnityEngine.InputSystem.Key.Digit4, "4"), (UnityEngine.InputSystem.Key.Digit5, "5"), (UnityEngine.InputSystem.Key.Digit6, "6"),
            (UnityEngine.InputSystem.Key.Digit7, "7"), (UnityEngine.InputSystem.Key.Digit8, "8"), (UnityEngine.InputSystem.Key.Digit9, "9"),
            (UnityEngine.InputSystem.Key.Q, "q"), (UnityEngine.InputSystem.Key.W, "w"), (UnityEngine.InputSystem.Key.E, "e"),
            (UnityEngine.InputSystem.Key.R, "r"), (UnityEngine.InputSystem.Key.T, "t"), (UnityEngine.InputSystem.Key.C, "c"),
            (UnityEngine.InputSystem.Key.X, "x"), (UnityEngine.InputSystem.Key.S, "s"),
            (UnityEngine.InputSystem.Key.Enter, "enter"), (UnityEngine.InputSystem.Key.NumpadEnter, "enter"), (UnityEngine.InputSystem.Key.Escape, "escape"),
        };

        void Update()
        {
            if (session == null) return;
            Tick(Time.unscaledDeltaTime);
            if (Blocked()) { press = null; dragging = false; return; }
            var kb = Keyboard.current;
            if (kb != null) foreach (var k in Keys) if (kb[k.key].wasPressedThisFrame) Key(k.name);
            var f = PointerFrame.Read((RectTransform)board.transform);
            if (!f.any) return;
            if (Intercept != null && Intercept(f)) { if (f.down) { press = null; dragging = false; } return; }
            if (f.down) PointerDown(f.at, f.touch);
            else if (f.up) PointerUp(f.at);
            else if (f.held) PointerMove(f.at);
        }

    }
}
