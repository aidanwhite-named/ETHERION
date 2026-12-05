using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 10: 온라인 대전 — 방 목록(js/rooms.js showRooms) · 방 대기실(showRoom), PC 배치. 위 띠 아래에 그린다.
    //   목록 = 왼쪽 방 줄(깃발 · 제목 · 잠김 · 방장 LV · 상태 · 인원, 5초마다 새로) · 오른쪽 내 명판 · 출전 깃발 · [빠른 입장 · 방 만들기 · 대기실로].
    //   방 = 제목 띠(깃발 공개 · 상태 · 인원) · 나 VS 상대 자리(이름 · LV · 전적 · 깃발 · 덱 점수와 평가 · 준비 상태 · 내보내기) · 내 깃발 · [나가기 · 준비 · 대전 시작] · 오른쪽 방 채팅.
    //   창 = 방 만들기(제목 · 비밀번호 · 깃발 공개) · 비밀번호 방 들어가기 · 빠른 입장에 열린 방이 없을 때.
    //   방 일은 RoomClient. 그릴 때마다 조각을 새로 만들고 누를 자리를 함께 적는다(HotPanel).
    public sealed class RoomScreen : HotPanel
    {
        const float SideW = 300, ChatW = 340;
        readonly RectTransform root, page, win, inputs;
        readonly Image bg;
        readonly List<Hot> pageHots = new List<Hot>(), winHots = new List<Hot>();
        readonly List<Scroller> pageScr = new List<Scroller>(), winScr = new List<Scroller>();
        readonly TextBox titleBox, pwBox, joinPw, chatBox;
        Vector2 canvas; Rect winR;
        public readonly RoomClient C;
        public string WinKind { get; private set; }   // create · pw · none
        string joinId, winNote; bool showFlag = true;
        float listAt;
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;
        public Action<string> Toast;
        public Action Lobby;      // 대기실로

        public bool Open { get { return root != null && root.gameObject.activeSelf; } }
        public bool WinOpen { get { return WinKind != null; } }
        public bool Typing { get { return Open && new[] { titleBox, pwBox, joinPw, chatBox }.Any(t => t.Visible && t.Focused); } }
        JObject Me { get { return C.Net != null ? C.Net.Me : null; } }

        public RoomScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Rooms"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .78f)); Gfx.Fill(shade.rectTransform);
            page = Gfx.Fill(Gfx.Node(root, "Page"));
            win = Gfx.Fill(Gfx.Node(root, "Win"));
            inputs = Gfx.Fill(Gfx.Node(root, "Inputs"));
            titleBox = new TextBox(inputs, "Title", "방 제목", "", false, 24);
            pwBox = new TextBox(inputs, "Pw", "비밀번호 (비워 두면 누구나 들어옵니다)", "없음", false, 32);
            joinPw = new TextBox(inputs, "JoinPw", "비밀번호", "", false, 32);
            chatBox = new TextBox(inputs, "Chat", "", "메시지 입력…", false, 200);
            foreach (var t in new[] { titleBox, pwBox, joinPw, chatBox }) t.Show(false);
            C = new RoomClient(d);
            C.Changed += () => { if (Open) Draw(); };
            C.Toast = s => Toast?.Invoke(s);
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, Net net, string flag, bool trial = false)
        {
            canvas = size; C.Net = net;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float W = size.x, H = size.y; var s = bg.sprite;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            C.PickDefault(flag, trial);
            WinKind = null;
            Draw();
            if (!C.InRoom) { listAt = Time.realtimeSinceStartup; _ = C.Refresh(); }
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; WinKind = null; foreach (var t in new[] { titleBox, pwBox, joinPw, chatBox }) t.Show(false); }

        // 5초마다 방 목록을 다시(창이 떠 있으면 쉰다)
        public void Tick(float dt)
        {
            if (!Open || C.InRoom || WinOpen) return;
            if (Time.realtimeSinceStartup - listAt > 5) { listAt = Time.realtimeSinceStartup; _ = C.Refresh(); }
        }

        public void Draw()
        {
            if (!Open) return;
            foreach (var sc in pageScr) keepScroll[sc.key] = sc.scroll;
            Kill(page); pageHots.Clear(); pageScr.Clear(); cur = pageHots; curScr = pageScr;
            chatBox.Show(false);
            if (C.InRoom) DrawRoom(); else DrawList();
            DrawWin();
        }

        Color GroupColor(string g) { Color c; return g != null && D.T.GROUPS.ContainsKey(g) && ColorUtility.TryParseHtmlString(D.T.GROUPS[g].color ?? "", out c) ? c : Theme.Muted; }
        string GroupName(string g) { return g != null && D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name : null; }

        // 깃발 문장(없으면 ? — 깃발 비공개)
        void Emblem(Transform p, Rect r, string g)
        {
            var c = GroupColor(g);
            var b = Box(p, r, new Color(c.r * .25f, c.g * .25f, c.b * .25f, .95f), g != null ? c : Theme.LineGold);
            var sp = g != null ? ArtLib.Emblem(g) : null;
            if (sp != null) { var im = Gfx.Image(b.transform, "Emb", sp, Color.white, true); Gfx.Place(im.rectTransform, new Rect(4, 4, r.width - 8, r.height - 8)); }
            else Txt(b.transform, new Rect(0, 0, r.width, r.height), g != null ? (D.T.GROUPS[g].glyph ?? g) : "?", r.height * .45f, g != null ? c : Theme.Muted, TextAlignmentOptions.Center);
        }

        static string Rec(JToken m) { int w = m.Value<int?>("w") ?? 0, l = m.Value<int?>("l") ?? 0, n = w + l; return "<color=#f6e2a8>" + w + "</color>승 <color=#f6e2a8>" + l + "</color>패 · 승률 " + (n > 0 ? Mathf.RoundToInt(w * 100f / n) + "%" : "—"); }

        // ── 방 목록 ──
        void DrawList()
        {
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 10;
            var main = new Rect(14, top, W - 14 - SideW - 12 - 14, H - top - 12);
            Box(page, main, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            var e = Txt(page, new Rect(main.x + 18, main.y + 10, 400, 16), "ONLINE DUEL · ROOMS", 12, Theme.Gold); e.font = Theme.Number; e.characterSpacing = 3;
            Txt(page, new Rect(main.x + 18, main.y + 28, 400, 34), "방 목록  <size=60%><color=#b9b2a0>" + (C.ListErr == null ? "열린 방 " + C.Total + "개" : "") + "</color></size>", 24, Theme.GoldHi);
            Btn(page, new Rect(main.xMax - 120, main.y + 22, 104, 34), "새로고침", false, !C.Busy, "refresh", () => { listAt = Time.realtimeSinceStartup; _ = C.Refresh(); }, null, 14);
            float cx = main.x + 18, cw = main.width - 36;
            float[] col = { 0, 64, cw * .52f, cw * .74f, cw * .88f };
            string[] heads = { "", "방", "방장", "상태", "인원" };
            for (int i = 1; i < heads.Length; i++) Txt(page, new Rect(cx + col[i], main.y + 70, 120, 18), heads[i], 12, Theme.Muted);
            var clip = new Rect(main.x + 10, main.y + 94, main.width - 20, main.height - 102);
            if (C.ListErr != null || C.List.Count == 0)
            {
                Txt(page, new Rect(clip.x, clip.y + 60, clip.width, 30), C.ListErr ?? "아직 열린 방이 없습니다", 18, C.ListErr != null ? Theme.Bad : Theme.Ink, TextAlignmentOptions.Center);
                Txt(page, new Rect(clip.x, clip.y + 92, clip.width, 22), C.ListErr != null ? "잠시 뒤 새로고침을 눌러 주세요." : "첫 방을 열어 도전자를 기다려 보세요.", 13, Theme.Muted, TextAlignmentOptions.Center);
            }
            else
            {
                var sc = Scroll(page, "list", clip, C.List.Count * 62 + 8);
                float y = 4;
                foreach (var r in C.List)
                {
                    bool play = (string)r["status"] == "play", full = (int)r["n"] >= (int)r["max"];
                    string g = r["flag"] != null && r["flag"].Type == JTokenType.String ? (string)r["flag"] : null;
                    var rr = new Rect(4, y, clip.width - 8, 56);
                    Box(sc.content, rr, play || full ? new Color(.05f, .05f, .07f, .9f) : new Color(.07f, .075f, .11f, .95f), Theme.LineGold);
                    Emblem(sc.content, new Rect(14, y + 6, 44, 44), g);
                    string title = (r.Value<bool?>("lock") == true ? "<color=#d9b46a>[잠김]</color> " : "") + "<b>" + Esc((string)r["title"]) + "</b>";
                    Txt(sc.content, new Rect(8 + col[1], y + 6, col[2] - col[1] - 10, 26), title, 16, play ? Theme.Ink2 : Theme.Ink);
                    Txt(sc.content, new Rect(8 + col[1], y + 30, col[2] - col[1] - 10, 20), GroupName(g) ?? "깃발 비공개", 12, Theme.Muted);
                    var host = r["host"] as JObject;
                    Txt(sc.content, new Rect(8 + col[2], y + 16, col[3] - col[2] - 8, 24), host != null ? "<size=75%><color=#d9b46a>LV</color></size> " + (host.Value<int?>("lv") ?? 1) + "  " + Esc((string)host["id"]) : "?", 15, Theme.Ink);
                    Tag(sc.content, 8 + col[3], y + 17, play ? "대전 중" : "대기 중", play ? Theme.Bad : Theme.Good);
                    Txt(sc.content, new Rect(8 + col[4], y + 16, 80, 24), "<b>" + (int)r["n"] + "</b>/" + (int)r["max"], 16, Theme.Ink);
                    string id = (string)r["id"];
                    HotAdd("room:" + id, rr, () => _ = JoinUi(id), sc);
                    y += 62;
                }
            }
            DrawSide(new Rect(W - 14 - SideW, top, SideW, H - top - 12));
        }

        void DrawSide(Rect r)
        {
            Box(page, r, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            var me = Me; if (me == null) return;
            var plate = Box(page, new Rect(r.x + 12, r.y + 12, r.width - 24, 70), new Color(.08f, .07f, .05f, .95f), Theme.Gold);
            int lv = JournalData.LevelOf((long)Math.Max(0, me.Value<double?>("xp") ?? 0));
            Txt(plate.transform, new Rect(14, 8, 60, 54), "<size=55%>LV</size>\n<b>" + lv + "</b>", 22, Theme.GoldHi, TextAlignmentOptions.Center, true);
            Txt(plate.transform, new Rect(80, 10, r.width - 120, 26), "<b>" + Esc((string)me["id"]) + "</b>", 18, Theme.Ink);
            Txt(plate.transform, new Rect(80, 38, r.width - 120, 22), Rec(me["stats"] ?? new JObject()), 13, Theme.Ink2);
            Txt(page, new Rect(r.x + 16, r.y + 94, r.width, 24), "출전 깃발", 17, Theme.GoldHi);
            float y = r.y + 124;
            var ops = C.Options();
            if (!C.HasPick) { Txt(page, new Rect(r.x + 16, y, r.width - 32, 60), "저장된 " + D.RULES.deckSize + "장 덱이 있어야 대전할 수 있습니다.", 13, Theme.Bad, TextAlignmentOptions.TopLeft, true); y += 64; }
            foreach (var g in ops)
            {
                bool on = g == C.Flag && !C.Trial; var rr = new Rect(r.x + 12, y, r.width - 24, 48);
                var c = GroupColor(g);
                Box(page, rr, on ? new Color(c.r * .35f, c.g * .32f, c.b * .26f, .96f) : new Color(.06f, .065f, .1f, .94f), on ? c : Theme.LineGold);
                Emblem(page, new Rect(rr.x + 6, y + 6, 36, 36), g);
                int sc = C.Score(g);
                Txt(page, new Rect(rr.x + 50, y + 4, rr.width - 60, 22), "<b>" + GroupName(g) + "</b>", 15, on ? Theme.GoldHi : Theme.Ink);
                Txt(page, new Rect(rr.x + 50, y + 25, rr.width - 60, 18), "덱 점수 " + sc + " · " + C.Tier(g, sc), 12, Theme.Muted);
                string gg = g; HotAdd("flag:" + g, rr, () => { if (C.Flag != gg || C.Trial) { Sfx.Play("ui_click", .5f); C.Flag = gg; C.Trial = false; Draw(); } });
                y += 54;
                if (y > r.yMax - 190) break;
            }
            // v3.48 친구 초대 체험 덱(기한 안일 때만 — js Rooms.options 끝의 "체험 덱 · 이름")
            string tg = C.TrialGroup;
            if (tg != null && y <= r.yMax - 190)
            {
                bool on = C.Trial && C.Flag == tg; var rr = new Rect(r.x + 12, y, r.width - 24, 48); var c = GroupColor(tg);
                Box(page, rr, on ? new Color(c.r * .35f, c.g * .32f, c.b * .26f, .96f) : new Color(.06f, .065f, .1f, .94f), on ? c : Theme.LineGold);
                Emblem(page, new Rect(rr.x + 6, y + 6, 36, 36), tg);
                int sc = C.Score(tg, true);
                Txt(page, new Rect(rr.x + 50, y + 4, rr.width - 60, 22), "<b>" + GroupName(tg) + "</b> <color=#7fd1ff>체험</color>", 15, on ? Theme.GoldHi : Theme.Ink);
                Txt(page, new Rect(rr.x + 50, y + 25, rr.width - 60, 18), "덱 점수 " + sc + " · " + C.Tier(tg, sc), 12, Theme.Muted);
                HotAdd("flag:trial", rr, () => { if (!C.Trial || C.Flag != tg) { Sfx.Play("ui_click", .5f); C.Flag = tg; C.Trial = true; Draw(); } });
                y += 54;
            }
            float by = r.yMax - 176; bool can = C.HasPick && !C.Busy;
            Btn(page, new Rect(r.x + 12, by, r.width - 24, 50), "빠른 입장  <size=70%>기다리는 상대와 바로 붙기</size>", true, can, "quick", () => _ = QuickUi(), null, 16);
            Btn(page, new Rect(r.x + 12, by + 58, r.width - 24, 50), "방 만들기  <size=70%>내 방을 열고 기다리기</size>", false, can, "create", OpenCreate, null, 16);
            Btn(page, new Rect(r.x + 12, by + 116, r.width - 24, 44), "대기실로", false, true, "back", () => Lobby?.Invoke(), null, 15);
        }

        async Task QuickUi()
        {
            var r = await C.Quick();
            if (r == "none") { WinKind = "none"; winNote = null; Draw(); }
            else if (!string.IsNullOrEmpty(r)) Toast?.Invoke(r);
        }

        async Task JoinUi(string id, string pw = null)
        {
            var row = C.List.FirstOrDefault(x => (string)x["id"] == id);
            if (row != null && row.Value<bool?>("lock") == true && pw == null && (string)row["status"] != "play" && (int)row["n"] < (int)row["max"]) { joinId = id; winNote = null; WinKind = "pw"; joinPw.Value = ""; Draw(); joinPw.Focus(); return; }
            var (msg, need) = await C.Join(id, pw);
            if (msg == null) { WinKind = null; Draw(); return; }
            if (need && row != null && row.Value<bool?>("lock") == true)
            {
                if (msg.Contains("여러 번")) { WinKind = null; Toast?.Invoke(msg); Draw(); return; }
                joinId = id; winNote = msg; WinKind = "pw"; Draw(); return;
            }
            if (msg != "") Toast?.Invoke(msg);
        }

        void OpenCreate()
        {
            WinKind = "create"; winNote = null; showFlag = true;
            titleBox.Value = ((string)Me["id"] + "의 방"); pwBox.Value = "";
            Draw(); titleBox.Focus();
        }

        // ── 방 대기실 ──
        void DrawRoom()
        {
            var R = C.Room; float W = canvas.x, H = canvas.y, top = TopBar.Height + 10;
            var main = new Rect(14, top, W - 14 - ChatW - 12 - 14, H - top - 12);
            // 제목 띠
            var tb = new Rect(main.x, main.y, main.width, 56);
            Box(page, tb, new Color(.06f, .055f, .045f, .95f), Theme.Gold);
            Txt(page, new Rect(tb.x + 18, tb.y + 10, tb.width - 380, 36), (R.Value<bool?>("lock") == true ? "<color=#d9b46a>[잠김]</color> " : "") + "<b>" + Esc((string)R["title"]) + "</b>", 22, Theme.GoldHi);
            bool play = C.Status == "play";
            float tx = tb.xMax - 16;
            foreach (var (t, c) in new[] { (((JArray)R["members"]).Count + "/" + ((int?)R["max"] ?? 2), Theme.Ink2), (play ? "대전 중" : "대기 중", play ? Theme.Bad : Theme.Good), (R.Value<bool?>("showFlag") == true ? "깃발 공개" : "깃발 비공개", Theme.Gold) })
            {
                var tag = Tag(page, 0, tb.y + 17, t, c); var rt = tag.transform.parent as RectTransform;
                float w = rt.rect.width; tx -= w; Gfx.Place(rt, new Rect(tx, tb.y + 17, w, 22)); tx -= 8;
            }
            // 두 자리
            float sy = tb.yMax + 10, sh = 250, sw = (main.width - 70) / 2;
            Seat(new Rect(main.x, sy, sw, sh), C.MeM, true);
            Txt(page, new Rect(main.x + sw, sy + sh / 2 - 20, 70, 40), "<b>VS</b>", 26, Theme.Gold, TextAlignmentOptions.Center);
            Seat(new Rect(main.x + sw + 70, sy, sw, sh), C.FoeM, false);
            // 내 깃발
            float fy = sy + sh + 12;
            var fr = new Rect(main.x, fy, main.width, 72);
            Box(page, fr, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            Txt(page, new Rect(fr.x + 16, fr.y + 6, 300, 22), "내 깃발  <size=75%><color=#8a8577>바꾸면 준비가 풀립니다</color></size>", 15, Theme.GoldHi);
            bool wait = !play && !C.Starting;
            float x = fr.x + 16;
            foreach (var g in C.Options())
            {
                string gg = g; int sc = C.Score(g);
                float w = Chip(page, x, fr.y + 34, GroupName(g) + " · " + sc + " " + C.Tier(g, sc), g == C.Flag && !C.Trial, GroupColor(g), "rflag:" + g, () => { if (C.Flag != gg || C.Trial) { Sfx.Play("ui_click", .5f); _ = C.SetFlag(gg); } }, null, 30, wait);
                x += w + 8; if (x > fr.xMax - 120) break;
            }
            string tgr = C.TrialGroup;
            if (tgr != null && x <= fr.xMax - 120)
            {
                int sc = C.Score(tgr, true);
                Chip(page, x, fr.y + 34, GroupName(tgr) + " 체험 · " + sc + " " + C.Tier(tgr, sc), C.Trial && C.Flag == tgr, GroupColor(tgr), "rflag:trial", () => { if (!C.Trial || C.Flag != tgr) { Sfx.Play("ui_click", .5f); _ = C.SetFlag(tgr, true); } }, null, 30, wait);
            }
            // 할 일
            var me = C.MeM; var foe = C.FoeM;
            bool both = me != null && foe != null && me.Value<bool?>("ready") == true && foe.Value<bool?>("ready") == true;
            string hint = C.Starting ? "대전을 여는 중…" : play ? (me != null && me.Value<bool?>("inGame") == true ? "대전이 진행 중입니다." : "상대가 대전 화면에서 돌아오기를 기다립니다.")
                : foe == null ? "도전자를 기다리는 중입니다." : both ? (C.AmHost ? "두 사람 모두 준비했습니다. 대전을 시작하세요." : "방장이 대전을 시작하기를 기다립니다.")
                : me != null && me.Value<bool?>("ready") == true ? "상대의 준비를 기다립니다." : "깃발을 고르고 준비를 눌러 주세요.";
            float ay = fr.yMax + 10, ah = main.yMax - ay;
            var ar = new Rect(main.x, ay, main.width, ah);
            Box(page, ar, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            Txt(page, new Rect(ar.x + 18, ar.y + 8, ar.width - 36, 24), hint, 15, both && wait ? Theme.GoldHi : Theme.Ink2);
            float bw = 150, bx = ar.xMax - 16 - (C.AmHost ? bw * 3 + 20 : bw * 2 + 10), byy = ar.y + ah - 54;
            Btn(page, new Rect(bx, byy, bw, 44), "나가기", false, true, "leave", () => _ = LeaveUi(), null, 15);
            bool rdy = me != null && me.Value<bool?>("ready") == true;
            Btn(page, new Rect(bx + bw + 10, byy, bw, 44), rdy ? "준비 취소" : "준비", !rdy, wait, "ready", () => _ = C.Ready(!rdy), null, 16);
            if (C.AmHost) Btn(page, new Rect(bx + (bw + 10) * 2, byy, bw, 44), "대전 시작", true, wait && both, "start", () => _ = C.Start(), null, 16);
            DrawChat(new Rect(W - 14 - ChatW, top, ChatW, H - top - 12));
        }

        void Seat(Rect r, JObject m, bool mine)
        {
            if (m == null)
            {
                Box(page, r, new Color(.04f, .045f, .065f, .9f), Theme.LineGold);
                Txt(page, new Rect(r.x, r.y + r.height / 2 - 30, r.width, 30), "빈 자리", 20, Theme.Ink2, TextAlignmentOptions.Center);
                Txt(page, new Rect(r.x, r.y + r.height / 2 + 2, r.width, 22), "도전자를 기다리는 중…", 13, Theme.Muted, TextAlignmentOptions.Center);
                return;
            }
            var R = C.Room; bool play = C.Status == "play";
            string g = m["flag"] != null && m["flag"].Type == JTokenType.String ? (string)m["flag"] : null;
            var c = GroupColor(g);
            bool ready = m.Value<bool?>("ready") == true && !play;
            Box(page, r, new Color(.05f, .055f, .08f, .95f), ready ? Theme.Good : g != null ? c : Theme.LineGold);
            var cloth = Box(page, new Rect(r.x + 2, r.y + 2, r.width - 4, 92), new Color(c.r * .3f, c.g * .28f, c.b * .24f, .96f));
            Emblem(page, new Rect(r.x + 14, r.y + 16, 64, 64), g);
            string tag = (mine ? "나" : "상대") + (m.Value<bool?>("host") == true ? " · 방장" : "");
            Txt(page, new Rect(r.x + 90, r.y + 14, r.width - 170, 20), tag, 13, Theme.Gold);
            string badge = (m.Value<bool?>("admin") == true ? "<color=#e8705a>[ADMIN]</color> " : "") + (m.Value<bool?>("guest") == true ? "<color=#9fb4c8>[필멸자]</color> " : "");
            Txt(page, new Rect(r.x + 90, r.y + 36, r.width - 170, 34), badge + "<b>" + Esc((string)m["id"]) + "</b>", 22, Theme.Ink);
            Txt(page, new Rect(r.xMax - 76, r.y + 18, 62, 58), "<size=55%>LV</size>\n<b>" + (m.Value<int?>("lv") ?? 1) + "</b>", 22, Theme.GoldHi, TextAlignmentOptions.Center, true);
            float y = r.y + 104;
            Txt(page, new Rect(r.x + 18, y, r.width - 36, 22), Rec(m), 14, Theme.Ink2); y += 28;
            Txt(page, new Rect(r.x + 18, y, r.width - 36, 24), g != null ? "<b>" + GroupName(g) + "</b>  <size=80%><color=#8a8577>" + (D.T.GROUPS[g].role ?? "") + (m.Value<bool?>("trial") == true ? " · 체험 덱" : "") + "</color></size>" : "<b>깃발 비공개</b>  <size=80%><color=#8a8577>대전이 시작되면 드러납니다</color></size>", 16, Theme.Ink); y += 28;
            int? score = m["score"] != null && m["score"].Type == JTokenType.Integer ? (int)m["score"] : (int?)null;
            string tier = g != null ? C.Tier(g, score) : "";
            Txt(page, new Rect(r.x + 18, y, r.width - 36, 24), "덱 점수 <b>" + (g != null && score != null ? score.ToString() : "?") + "</b>" + (tier != "" ? "  <color=#f6e2a8>" + tier + "</color>" : ""), 15, Theme.Ink); y += 30;
            string st = play ? (m.Value<bool?>("inGame") == true ? "대전 중" : "방에서 기다리는 중") : ready ? "준비 완료" : "준비 중";
            Tag(page, r.x + 18, y, st, ready ? Theme.Good : play ? Theme.Bad : Theme.Ink2);
            if (!mine && C.AmHost && !play) Btn(page, new Rect(r.xMax - 110, y - 4, 96, 30), "내보내기", false, true, "kick", () => _ = C.Kick(), null, 13);
        }

        void DrawChat(Rect r)
        {
            Box(page, r, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            Txt(page, new Rect(r.x + 16, r.y + 10, r.width - 32, 24), "방 채팅", 17, Theme.GoldHi);
            var lines = C.ChatLines(40);
            string my = (string)Me["id"];
            var sb = new System.Text.StringBuilder();
            foreach (var l in lines)
            {
                string from = l["from"] != null && l["from"].Type == JTokenType.String ? (string)l["from"] : null;
                if (from == null) sb.Append("<color=#8a8577>").Append(Esc((string)l["text"])).Append("</color>\n");
                else sb.Append(from == my ? "<color=#f6e2a8>" : "<color=#9fb4c8>").Append(Lang.Raw(Esc(from))).Append("</color>  ").Append(Lang.Raw(Esc((string)l["text"]))).Append('\n');   // 사람 글은 바꾸지 않음
            }
            var clip = new Rect(r.x + 12, r.y + 42, r.width - 24, r.height - 104);
            var t = Txt(page, clip, sb.ToString(), 14, Theme.Ink, TextAlignmentOptions.BottomLeft, true);
            t.overflowMode = TextOverflowModes.Masking;
            chatBox.Place(new Rect(r.x + 12, r.yMax - 52, r.width - 24 - 80, 40)); chatBox.Show(!WinOpen);
            Btn(page, new Rect(r.xMax - 12 - 72, r.yMax - 52, 72, 40), "보내기", true, true, "send", SendChat, null, 14);
        }

        void SendChat() { var s = chatBox.Value; chatBox.Value = ""; if (!string.IsNullOrWhiteSpace(s)) _ = C.Chat(s); chatBox.Focus(); }

        async Task LeaveUi() { await C.Leave(); listAt = Time.realtimeSinceStartup; _ = C.Refresh(); }

        // ── 창 ──
        void DrawWin()
        {
            Kill(win); winHots.Clear(); winScr.Clear();
            titleBox.Show(false); pwBox.Show(false); joinPw.Show(false);
            if (WinKind == null) return;
            cur = winHots; curScr = winScr;
            var dim = Gfx.Image(win, "Dim", null, new Color(0, 0, 0, .55f)); Gfx.Fill(dim.rectTransform);
            float w = 520, h = WinKind == "create" ? 380 : WinKind == "pw" ? 260 : 200;
            winR = new Rect((canvas.x - w) / 2, (canvas.y - h) / 2, w, h);
            Box(win, winR, new Color(.06f, .06f, .09f, .98f), Theme.Gold);
            float x = winR.x + 24, y = winR.y + 18, iw = w - 48;
            if (WinKind == "create")
            {
                Txt(win, new Rect(x, y, iw, 30), "<b>방 만들기</b>", 22, Theme.GoldHi); y += 64;
                titleBox.Place(new Rect(x, y, iw, 40)); titleBox.Show(true); y += 74;
                pwBox.Place(new Rect(x, y, iw, 40)); pwBox.Show(true); y += 52;
                var cr = new Rect(x, y, iw, 30);
                Box(win, new Rect(x, y + 4, 22, 22), new Color(.035f, .04f, .07f, .94f), Theme.Gold);
                if (showFlag) Box(win, new Rect(x + 5, y + 9, 12, 12), Theme.Gold);
                Txt(win, new Rect(x + 32, y, iw - 32, 30), "<b>깃발 공개</b>  <size=80%><color=#8a8577>끄면 대전이 시작될 때까지 서로의 깃발 · 덱 점수가 가려집니다</color></size>", 14, Theme.Ink);
                HotAdd("w:flag", cr, () => { showFlag = !showFlag; DrawWin(); });
                y += 36;
                Txt(win, new Rect(x, y, iw, 22), "덱은 지금 고른 <color=#f6e2a8>" + GroupName(C.Flag) + (C.Trial ? " 체험 덱" : "") + "</color>입니다. 방 안에서 바꿀 수 있습니다.", 13, Theme.Muted);
                Btn(win, new Rect(winR.xMax - 24 - 140, winR.yMax - 60, 140, 42), "방 만들기", true, !C.Busy, "w:ok", () => _ = CreateOk());
            }
            else if (WinKind == "pw")
            {
                var row = C.List.FirstOrDefault(r => (string)r["id"] == joinId);
                Txt(win, new Rect(x, y, iw, 30), "<b>비밀번호 방</b>", 22, Theme.GoldHi); y += 34;
                Txt(win, new Rect(x, y, iw, 22), row != null ? "“" + Esc((string)row["title"]) + "” — 방장 " + Esc((string)row["host"]?["id"]) : "", 14, Theme.Ink2); y += 52;
                joinPw.Place(new Rect(x, y, iw, 40)); joinPw.Show(true); y += 46;
                if (!string.IsNullOrEmpty(winNote)) Txt(win, new Rect(x, y, iw, 22), winNote, 13, Theme.Bad);
                Btn(win, new Rect(winR.xMax - 24 - 140, winR.yMax - 60, 140, 42), "들어가기", true, !C.Busy, "w:ok", () => _ = PwOk());
            }
            else
            {
                Txt(win, new Rect(x, y, iw, 30), "<b>빠른 입장</b>", 22, Theme.GoldHi); y += 40;
                Txt(win, new Rect(x, y, iw, 60), "지금 바로 들어갈 수 있는 열린 방이 없습니다. 방을 만들어 도전자를 기다릴까요?", 15, Theme.Ink, TextAlignmentOptions.TopLeft, true);
                Btn(win, new Rect(winR.xMax - 24 - 140, winR.yMax - 60, 140, 42), "방 만들기", true, true, "w:ok", OpenCreate);
            }
            Btn(win, new Rect(winR.xMax - 24 - 140 - 12 - 110, winR.yMax - 60, 110, 42), "취소", false, true, "w:cancel", CloseWin);
            cur = pageHots; curScr = pageScr;
        }
        void CloseWin() { WinKind = null; Draw(); }

        async Task CreateOk()
        {
            var msg = await C.Create(titleBox.Value, pwBox.Value, showFlag);
            if (msg != null) { Toast?.Invoke(msg); return; }
            WinKind = null; Draw();
        }
        async Task PwOk()
        {
            var pw = joinPw.Value ?? "";
            if (pw == "") { winNote = "비밀번호를 넣어 주세요."; DrawWin(); return; }
            await JoinUi(joinId, pw);
        }

        // ── 누르기 · 굴리기 ──
        Scroller ScrollerAt(Vector2 p) { foreach (var s in (WinOpen ? winScr : pageScr)) if (s.clip.Contains(p)) return s; return null; }
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0) { var ws = ScrollerAt(f.at); if (ws != null) { ws.scroll -= wheel * .5f; ws.Clamp(); } }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downS = ScrollerAt(f.at); downScroll = downS != null ? downS.scroll : 0; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up) { if (!moved && d.magnitude > 10 && downS != null) moved = true; if (moved && downS != null) { downS.scroll = downScroll - d.y; downS.Clamp(); } return; }
            if (!f.up) return;
            downIn = false; if (!moved) Tap(f.at); moved = false;
        }
        public void Tap(Vector2 p)
        {
            if (!Open) return;
            if (WinOpen)
            {
                for (int i = winHots.Count - 1; i >= 0; i--) if (In(winHots[i], p)) { winHots[i].a(); return; }
                if (!winR.Contains(p)) CloseWin();
                return;
            }
            for (int i = pageHots.Count - 1; i >= 0; i--) if (In(pageHots[i], p)) { pageHots[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            bool esc = kbd.escapeKey.wasPressedThisFrame, enter = kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame;
            if (WinOpen)
            {
                if (esc) CloseWin();
                else if (enter && WinKind == "create") _ = CreateOk();
                else if (enter && WinKind == "pw") _ = PwOk();
                return true;
            }
            if (enter && chatBox.Visible && chatBox.Focused) { SendChat(); return true; }
            return Typing;
        }

        // 시험 · 그림 찍기
        public List<string> HotKeys { get { return (WinOpen ? winHots : pageHots).Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public bool Press(string key)
        {
            var l = WinOpen ? winHots : pageHots;
            var h = l.LastOrDefault(x => x.key == key); if (h == null) return false;
            if (h.s != null && (h.r.y - h.s.scroll < 0 || h.r.yMax - h.s.scroll > h.s.clip.height)) { h.s.scroll = h.r.y - 4; h.s.Clamp(); }
            Tap(h.s == null ? h.r.center : new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll)); return true;
        }
        public void SetText(string box, string v) { var t = box == "title" ? titleBox : box == "pw" ? pwBox : box == "joinPw" ? joinPw : chatBox; t.Value = v; }
        public string PageText { get { return string.Join("\n", page.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public string WinText { get { return string.Join("\n", win.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
