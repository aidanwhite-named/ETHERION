using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 4: 덱 조정실(웹 showEditor · PC 배치) — 위 띠(TopBar) 아래
    //   덱 띠 = 문장 · 덱 이름 칸 · 계기판(덱 장수 칸 · 상태 글) · 대기실로 · 되돌리기 · 기본 덱 · 덱 코드 · 저장 · 이 덱으로 대전,
    //   왼쪽 = 운명의 서(장수 · 유닛/마법/아이템 · 덱 점수 평가 · 레벨 촛대(누르면 그 레벨로 거름) · 덱 줄(− ×n +) · 비우기),
    //   오른쪽 = 카드 보관함(이름 검색 · 가진/새로 산/모든 카드 · 레벨 · 남은 카드만 · 보관함/내 덱 · 종류(마법은 공격·방어·공용·계략) · 등급 · 카드 격자(− 마름모 +)).
    //   넣기: 두 번 누르기(없으면 가득 · 가득이면 모두 빼기) · + · 마름모 · 왼쪽 서로 끌어 놓기. 빼기: 오른쪽 누르기 · − · 덱 줄을 오른쪽으로 끌어 놓기.
    //   한 번 누르기 = 크게 보기(넣기 · 빼기 · 가득 넣기). 고칠 때마다 초안(setDraft)으로 서버에, 저장 = saveDeck(서버가 다시 검사).
    public sealed class DeckEditor
    {
        const float RowH = 30, TileW = 100, TileCardH = 140, TileH = 188, Gap = 12, SecH = 28;
        readonly GameData D;
        readonly RectTransform root;
        readonly Image art;
        // 덱 띠
        readonly Image barBox, emb; readonly TextBox nameBox;
        readonly Image gaugeBox; readonly TMP_Text gaugeNum, gaugeMsg; readonly RectTransform gaugeCells; readonly List<Image> cells = new List<Image>();
        readonly FlatButton bBack, bRevert, bStarter, bCode, bSave, bPlay;
        // 운명의 서
        readonly Image deckBox; readonly TMP_Text deckTitle, mix, scoreTier, scoreText, deckFoot, deckEmpty;
        readonly Image tierBadge;
        readonly List<(Image bar, Image flame, TMP_Text n, TMP_Text lv)> curve = new List<(Image, Image, TMP_Text, TMP_Text)>();
        readonly RectTransform deckClip, deckContent;
        readonly List<DeckRow> rows = new List<DeckRow>();
        readonly FlatButton bClear;
        readonly Image alarmBox; readonly TMP_Text alarmText;
        // 보관함
        readonly Image poolBox; readonly TMP_Text poolTitle; readonly TextBox search;
        readonly List<FilterChip> ownChips = new List<FilterChip>(), lvChips = new List<FilterChip>(), kindChips = new List<FilterChip>(), gradeChips = new List<FilterChip>(), scopeChips = new List<FilterChip>();
        readonly FilterChip shopChip; readonly CheckBox hideOut;
        readonly RectTransform poolClip, poolContent;
        readonly Dictionary<string, Tile> tiles = new Dictionary<string, Tile>();
        readonly List<TMP_Text> secHeads = new List<TMP_Text>();
        readonly TMP_Text poolEmpty, help;
        // 크게 보기 · 덱 코드 창
        readonly RectTransform zoomRoot; readonly CardView zoomCard; readonly TMP_Text zoomInfo; readonly FlatButton zRm, zAdd, zFill, zForge, zClose; string zoomId;
        readonly RectTransform codeRoot; readonly Image codePanel; readonly TMP_Text codeTitle, codeNote; readonly TextBox codeOut, codeIn, codeInv; readonly FlatButton cClose, cCopy, cLoad, cInvite; readonly TMP_Text invNote;
        readonly CardView ghost;

        Vector2 canvas;
        Rect deckClipR, poolClipR, deckBoxR, poolBoxR, gaugeR;
        float deckScroll, poolScroll, deckContentH, poolContentH;
        readonly List<(Rect r, string id)> poolHits = new List<(Rect, string)>();
        float clock, alarmLeft, shake, lastTapAt = -9, pendingAt = -1, glow;
        string lastTapKey, pendingZoom;
        int lastN = -1;
        bool saving;
        // 누르기 · 끌기
        Vector2 downAt; float downScroll; bool downIn, moved; string dragKind, dragId, downArea;

        public DeckEdit E { get; private set; }
        public Net Net;                      // 없으면(시험) 기기 사본만 고친다
        public Action<string> Act;           // "back" · "play" · "shop" · "forge:<카드>"
        public Action<string> Toast;
        public Action<string, string, Action> Confirm;   // (제목, 글, 예) — 비우기
        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool Dragging { get { return downIn && moved; } }
        public bool Typing { get { return nameBox.Focused || search.Focused || (codeRoot.gameObject.activeSelf && (codeIn.Focused || codeOut.Focused || codeInv.Focused)); } }
        public bool ZoomOpen { get { return zoomRoot.gameObject.activeSelf; } }
        public bool CodeOpen { get { return codeRoot.gameObject.activeSelf; } }
        public bool InviteShown { get { return CodeOpen && cInvite.bg.gameObject.activeSelf && codeInv.Value == InviteCode; } }
        public string Alarm { get { return alarmBox.gameObject.activeSelf ? alarmText.text : null; } }
        public string F { get { return E == null ? null : E.F; } }

        sealed class DeckRow
        {
            public RectTransform node; public Image bg, lvDot; public TMP_Text lv, name, sub, n, minus, plus; public Image flash; public string id; public float flashT;
        }

        sealed class Tile
        {
            public RectTransform node; public CardView card; public Image badge, newTag, lockShade, minus, plus; public TMP_Text badgeT, lockT, minusT, plusT, meta, shopT; public Image shopBtn;
            public readonly List<Image> pips = new List<Image>(); public Rect content;
        }

        public DeckEditor(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "Editor"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            art = Gfx.Image(root, "Art", ArtLib.Title(), Color.white);   // 웹 .ed-art — 타이틀 그림 한 장을 멈춘 채
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .8f)); Gfx.Fill(shade.rectTransform);

            barBox = Gfx.Image(root, "Bar", Gfx.Rounded(), new Color(.05f, .055f, .085f, .94f)); Gfx.Outline(barBox.rectTransform, Theme.LineGold);
            emb = Gfx.Image(root, "Emb", null, Color.white, true);
            nameBox = new TextBox(root, "Name", null, "덱 이름", false, 24);
            nameBox.field.onValueChanged.AddListener(v => { if (E == null || v == E.Name) return; E.Name = v; Persist(); Draw(); });
            gaugeBox = Gfx.Image(root, "Gauge", Gfx.Rounded(), new Color(.03f, .035f, .06f, .9f)); Gfx.Outline(gaugeBox.rectTransform, Theme.LineGold);
            gaugeNum = Gfx.Text(gaugeBox.rectTransform, "Num", Theme.Number, 30, Theme.GoldHi, TextAlignmentOptions.MidlineRight);
            gaugeCells = Gfx.Node(gaugeBox.rectTransform, "Cells");
            gaugeMsg = Gfx.Text(gaugeBox.rectTransform, "Msg", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.MidlineLeft);
            bBack = new FlatButton(root, "Back", "대기실로", 15);
            bRevert = new FlatButton(root, "Revert", "되돌리기", 15);
            bStarter = new FlatButton(root, "Starter", "기본 덱", 15);
            bCode = new FlatButton(root, "Code", "덱 코드", 15);
            bSave = new FlatButton(root, "Save", "저장", 16);
            bPlay = new FlatButton(root, "Play", "이 덱으로 대전", 16);

            deckBox = Gfx.Image(root, "Deck", Gfx.Rounded(), new Color(.045f, .05f, .08f, .94f)); Gfx.Outline(deckBox.rectTransform, Theme.LineGold);
            deckTitle = Gfx.Text(deckBox.rectTransform, "Title", Theme.Body, 18, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            mix = Gfx.Text(deckBox.rectTransform, "Mix", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.MidlineLeft);
            tierBadge = Gfx.Image(deckBox.rectTransform, "Tier", Gfx.Circle(), Theme.Gold);
            scoreTier = Gfx.Text(tierBadge.rectTransform, "T", Theme.Title, 20, Theme.Night, TextAlignmentOptions.Center); Gfx.Fill(scoreTier.rectTransform);
            scoreText = Gfx.Text(deckBox.rectTransform, "Score", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.MidlineLeft);
            for (int i = 0; i < 8; i++)
            {
                var bar = Gfx.Image(deckBox.rectTransform, "Cv" + (i + 1), Gfx.Rounded(), new Color(.85f, .72f, .45f, .8f));
                var fl = Gfx.Image(deckBox.rectTransform, "Flame" + (i + 1), Gfx.Circle(), new Color(1, .78f, .4f, .9f));
                var n = Gfx.Text(deckBox.rectTransform, "CvN" + (i + 1), Theme.Number, 13, Theme.GoldHi, TextAlignmentOptions.Center);
                var lv = Gfx.Text(deckBox.rectTransform, "CvL" + (i + 1), Theme.Number, 12, Theme.Muted, TextAlignmentOptions.Center); lv.text = "Lv" + (i + 1);
                curve.Add((bar, fl, n, lv));
            }
            deckClip = Gfx.Node(root, "DeckClip"); deckClip.gameObject.AddComponent<RectMask2D>();
            deckContent = Gfx.Node(deckClip, "Rows");
            Gfx.Place(deckContent, new Rect(0, 0, 10, 10));
            deckEmpty = Gfx.Text(deckClip, "Empty", Theme.Body, 14, Theme.Muted, TextAlignmentOptions.Center); deckEmpty.textWrappingMode = TextWrappingModes.Normal;
            deckEmpty.text = "운명의 서가 비어 있습니다.\n오른쪽 카드를 두 번 누르거나 끌어 오세요.";
            deckFoot = Gfx.Text(deckBox.rectTransform, "Foot", Theme.Body, 11, Theme.Muted, TextAlignmentOptions.MidlineLeft); deckFoot.textWrappingMode = TextWrappingModes.Normal;
            deckFoot.text = "− 1장 빼기 · 두 번 누르면 모두 · 오른쪽으로 끌어내도 뺌";
            bClear = new FlatButton(root, "Clear", "비우기", 13);
            alarmBox = Gfx.Image(root, "Alarm", Gfx.Rounded(), new Color(.32f, .07f, .06f, .96f)); Gfx.Outline(alarmBox.rectTransform, Theme.Bad);
            alarmText = Gfx.Text(alarmBox.rectTransform, "T", Theme.Body, 13, Theme.Ink, TextAlignmentOptions.MidlineLeft); alarmText.textWrappingMode = TextWrappingModes.Normal;
            Gfx.Fill(alarmText.rectTransform, 12, 4, 10, 4);
            alarmBox.gameObject.SetActive(false);

            poolBox = Gfx.Image(root, "Pool", Gfx.Rounded(), new Color(.045f, .05f, .08f, .94f)); Gfx.Outline(poolBox.rectTransform, Theme.LineGold);
            poolTitle = Gfx.Text(root, "PoolTitle", Theme.Body, 18, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            search = new TextBox(root, "Search", null, "이름 검색", false, 30);
            search.field.onValueChanged.AddListener(v => { if (E == null) return; E.Q = (v ?? "").Trim(); poolScroll = 0; Draw(); });
            for (int i = 0; i < 3; i++) ownChips.Add(new FilterChip(root, "Own" + i));
            shopChip = new FilterChip(root, "Shop"); shopChip.label.text = "상점에서 사기 →";
            for (int i = 0; i <= 8; i++) { var c = new FilterChip(root, "Lv" + i, 12); c.key = i.ToString(); lvChips.Add(c); }
            hideOut = new CheckBox(root, "HideOut", "남은 카드만");
            scopeChips.Add(new FilterChip(root, "ScopePool", 14) { key = "pool" }); scopeChips.Add(new FilterChip(root, "ScopeDeck", 14) { key = "deck" });
            for (int i = 0; i < 9; i++) kindChips.Add(new FilterChip(root, "Kind" + i));
            for (int i = 0; i < 9; i++) gradeChips.Add(new FilterChip(root, "Grade" + i, 12));
            poolClip = Gfx.Node(root, "PoolClip"); poolClip.gameObject.AddComponent<RectMask2D>();
            poolContent = Gfx.Node(poolClip, "Grid");
            Gfx.Place(poolContent, new Rect(0, 0, 10, 10));
            poolEmpty = Gfx.Text(poolClip, "Empty", Theme.Body, 15, Theme.Muted, TextAlignmentOptions.Center); poolEmpty.textWrappingMode = TextWrappingModes.Normal;
            help = Gfx.Text(root, "Help", Theme.Body, 11, Theme.Muted, TextAlignmentOptions.MidlineRight);
            help.text = "누르기 크게 보기 · 두 번 누르기 없으면 가득 / 가득이면 모두 빼기 · 오른쪽 누르기 1장 빼기 · ◆ 장수 맞추기 · 왼쪽 서로 끌어 넣기 · Ctrl+S 저장";

            ghost = CardView.Create(root, CardSize.Hand); ghost.SetWidth(84); ghost.gameObject.SetActive(false);
            ghost.GetComponent<CanvasGroup>().alpha = .85f;

            zoomRoot = Gfx.Fill(Gfx.Node(root, "Zoom"));
            var zdim = Gfx.Image(zoomRoot, "Dim", null, new Color(0, 0, 0, .7f)); Gfx.Fill(zdim.rectTransform);
            zoomCard = CardView.Create(zoomRoot, CardSize.Zoom);
            zoomInfo = Gfx.Text(zoomRoot, "Info", Theme.Body, 16, Theme.Ink, TextAlignmentOptions.TopLeft); zoomInfo.textWrappingMode = TextWrappingModes.Normal;
            zRm = new FlatButton(zoomRoot, "ZRm", "− 1장 빼기", 16); zAdd = new FlatButton(zoomRoot, "ZAdd", "+ 1장 넣기", 16);
            zFill = new FlatButton(zoomRoot, "ZFill", "가득 넣기", 16); zForge = new FlatButton(zoomRoot, "ZForge", "합성소에서 보기", 15); zClose = new FlatButton(zoomRoot, "ZClose", "닫기", 16);
            zoomRoot.gameObject.SetActive(false);

            codeRoot = Gfx.Fill(Gfx.Node(root, "CodeWin"));
            var cdim = Gfx.Image(codeRoot, "Dim", null, new Color(0, 0, 0, .7f)); Gfx.Fill(cdim.rectTransform);
            codePanel = Gfx.Image(codeRoot, "Panel", Gfx.Rounded(), new Color(.06f, .065f, .1f, .98f)); Gfx.Outline(codePanel.rectTransform, Theme.Gold);
            codeTitle = Gfx.Text(codeRoot, "Title", Theme.Body, 22, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); codeTitle.text = "덱 코드";
            codeNote = Gfx.Text(codeRoot, "Note", Theme.Body, 13, Theme.Muted, TextAlignmentOptions.TopLeft); codeNote.textWrappingMode = TextWrappingModes.Normal;
            codeNote.text = "이 글을 친구에게 보내면 같은 덱을 꾸밀 수 있습니다. 받는 사람은 가진 카드만큼만 들어갑니다.";
            codeOut = new TextBox(codeRoot, "CodeOut", "지금 덱", "", false, 0); codeOut.field.readOnly = true;
            codeIn = new TextBox(codeRoot, "CodeIn", "받은 코드 넣기", "E1:…", false, 0);
            cClose = new FlatButton(codeRoot, "CClose", "닫기", 16); cCopy = new FlatButton(codeRoot, "CCopy", "복사", 16); cLoad = new FlatButton(codeRoot, "CLoad", "넣기", 16);
            // 친구 초대(웹 v3.48 DeckCode.inviteLink — 앱에는 주소가 없어 js inviteText 모양의 코드 "INV:이름:깃발"을 준다. 받은 친구는 등록 화면의 초대 코드 칸에)
            invNote = Gfx.Text(codeRoot, "InvNote", Theme.Body, 13, Theme.Muted, TextAlignmentOptions.TopLeft); invNote.textWrappingMode = TextWrappingModes.Normal;
            codeInv = new TextBox(codeRoot, "CodeInv", "친구 초대 코드", "", false, 0); codeInv.field.readOnly = true;
            cInvite = new FlatButton(codeRoot, "CInvite", "초대 코드 복사", 15);
            codeRoot.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        // ── 열기 · 닫기 ──
        public void Show(Vector2 size, JObject me, string f, Net net)
        {
            canvas = size; Net = net;
            E = new DeckEdit(D, me, f);
            deckScroll = poolScroll = 0; lastN = -1; alarmLeft = 0; alarmBox.gameObject.SetActive(false);
            zoomRoot.gameObject.SetActive(false); codeRoot.gameObject.SetActive(false); ghost.gameObject.SetActive(false);
            nameBox.Value = E.Name; search.Value = ""; hideOut.On = false; hideOut.Refresh();
            foreach (var t in tiles.Values) { if (Application.isPlaying) UnityEngine.Object.Destroy(t.node.gameObject); else UnityEngine.Object.DestroyImmediate(t.node.gameObject); }
            tiles.Clear();
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = art.sprite;
            if (s != null)
            {
                float ar = s.rect.width / s.rect.height, w = size.x, h = w / ar;
                if (h < size.y) { h = size.y; w = h * ar; }
                Gfx.Place(art.rectTransform, new Rect((size.x - w) * .5f, (size.y - h) * .52f, w, h));
            }
            Layout();
            Draw();
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; }

        // 다른 데서 me가 바뀜(상점 · 교역 · 다른 기기) — 초안 또는 저장된 덱을 다시 읽는다(이름은 치는 중이면 그대로)
        public void Refresh(JObject me)
        {
            if (!Open || E == null) return;
            E.Me = me;
            var nm = E.Name; E.FromStore();
            if (nameBox.Focused) E.Name = nm; else nameBox.Value = E.Name;
            Draw();
        }

        void Layout()
        {
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 8, bh = 60;
            Gfx.Place(barBox.rectTransform, new Rect(14, top, W - 28, bh));
            Gfx.Place(emb.rectTransform, new Rect(22, top + 6, 48, 48));
            emb.sprite = ArtLib.Emblem(F);
            nameBox.Place(new Rect(76, top + 10, 230, 40));
            float bx = W - 22; var btns = new[] { (bPlay, 148f), (bSave, 118f), (bCode, 88f), (bStarter, 88f), (bRevert, 92f), (bBack, 92f) };
            foreach (var (b, w) in btns) { bx -= w; b.Place(new Rect(bx, top + 8, w, 44)); bx -= 6; }
            gaugeR = new Rect(318, top + 6, bx - 318 - 6, 48);
            Gfx.Place(gaugeBox.rectTransform, gaugeR);
            Gfx.Place(gaugeNum.rectTransform, new Rect(6, 0, 96, 48));
            Gfx.Place(gaugeCells, new Rect(112, 8, gaugeR.width - 124, 14));
            Gfx.Place(gaugeMsg.rectTransform, new Rect(112, 25, gaugeR.width - 124, 20));

            float y0 = top + bh + 10, ph = H - y0 - 10;
            deckBoxR = new Rect(14, y0, 380, ph);
            Gfx.Place(deckBox.rectTransform, deckBoxR);
            float w0 = deckBoxR.width;
            Gfx.Place(deckTitle.rectTransform, new Rect(14, 8, w0 - 28, 28));
            Gfx.Place(mix.rectTransform, new Rect(14, 38, w0 - 28, 22));
            Gfx.Place(tierBadge.rectTransform, new Rect(14, 64, 30, 30));
            Gfx.Place(scoreText.rectTransform, new Rect(52, 62, w0 - 66, 34));
            Gfx.Place(alarmBox.rectTransform, new Rect(deckBoxR.x + 10, deckBoxR.y + 36, w0 - 20, 54));
            float cvTop = 102, cvH = 62, colW = (w0 - 28) / 8;
            for (int i = 0; i < 8; i++)
            {
                Gfx.Place(curve[i].n.rectTransform, new Rect(14 + i * colW, cvTop, colW, 16));
                Gfx.Place(curve[i].lv.rectTransform, new Rect(14 + i * colW, cvTop + cvH - 14, colW, 14));
            }
            deckClipR = new Rect(deckBoxR.x + 8, deckBoxR.y + cvTop + cvH + 8, w0 - 16, ph - (cvTop + cvH + 8) - 44);
            Gfx.Place(deckClip, deckClipR);
            Gfx.Place(deckEmpty.rectTransform, new Rect(10, 30, deckClipR.width - 20, 80));
            Gfx.Place(deckFoot.rectTransform, new Rect(14, ph - 40, w0 - 112, 32));
            bClear.Place(new Rect(deckBoxR.xMax - 90, deckBoxR.yMax - 40, 78, 32));

            poolBoxR = new Rect(deckBoxR.xMax + 12, y0, W - deckBoxR.xMax - 12 - 14, ph);
            Gfx.Place(poolBox.rectTransform, poolBoxR);
            Gfx.Place(poolTitle.rectTransform, new Rect(poolBoxR.x + 14, poolBoxR.y + 8, 520, 30));
            search.Place(new Rect(poolBoxR.xMax - 250, poolBoxR.y + 8, 236, 34));
            Gfx.Place(help.rectTransform, new Rect(poolBoxR.x + 14, poolBoxR.yMax - 22, poolBoxR.width - 28, 18));
            poolClipR = new Rect(poolBoxR.x + 10, poolBoxR.y + 158, poolBoxR.width - 20, poolBoxR.height - 158 - 26);
            Gfx.Place(poolClip, poolClipR);
            Gfx.Place(poolEmpty.rectTransform, new Rect(20, 40, poolClipR.width - 40, 60));
        }

        // ── 그리기 ──
        public void Draw()
        {
            if (E == null || !Open) return;
            int n = E.Count, N = E.N;
            var st = E.Status();
            Color stc = st.cls == "bad" ? Theme.Bad : st.cls == "need" ? Theme.Warn : st.cls == "ready" ? Theme.GoldHi : Theme.Good;
            gaugeNum.text = "<b>" + n + "</b><size=55%><color=#8a8577> / " + N + "</color></size>";
            gaugeNum.color = n > N ? Theme.Bad : n == N ? Theme.Good : Theme.GoldHi;
            gaugeMsg.text = st.text; gaugeMsg.color = stc;
            DrawCells();
            ((Image)gaugeBox.transform.Find("Line").GetComponent<Image>()).color = st.cls == "bad" ? Theme.Bad : st.cls == "ok" ? new Color(Theme.Good.r, Theme.Good.g, Theme.Good.b, .7f) : Theme.LineGold;

            bSave.Enabled = E.CanSave; bSave.label.text = E.SaveLabel; bSave.Style(true);
            bPlay.Enabled = E.CanPlay; bPlay.Style(false);
            bRevert.Enabled = E.Dirty; bRevert.Style(false);
            bBack.Style(false); bStarter.Style(false); bCode.Style(false);
            bClear.Enabled = n > 0; bClear.Style(false);

            deckTitle.text = "운명의 서  <size=80%><color=" + (n == N ? "#7fd49a" : n > N ? "#ef6a5c" : "#b9b2a0") + ">" + n + " / " + N + "</color></size>";
            var mx = E.Mix();
            mix.text = "<color=#d9b46a>유닛 <b>" + mx.unit + "</b></color>    <color=#a57ae6>마법 <b>" + mx.spell + "</b></color>    <color=#d4893a>아이템 <b>" + mx.item + "</b></color>";
            var sc = E.Score();
            scoreTier.text = sc.tier;
            tierBadge.color = sc.tier == "S" ? new Color32(0xff, 0xd2, 0x7a, 0xff) : sc.tier == "A" ? Theme.Gold : sc.tier == "B" ? new Color32(0x9f, 0xc8, 0xe8, 0xff) : sc.tier == "C" ? new Color32(0x9a, 0x9a, 0x92, 0xff) : sc.tier == "D" ? new Color32(0x8a, 0x5a, 0x4a, 0xff) : new Color(.3f, .3f, .33f, 1);
            scoreText.text = "덱 점수 <b><color=#f6e2a8>" + sc.total + "</color></b>점" + (sc.n == N ? "" : " · " + sc.n + "/" + N + "장") + "  <size=90%>등급 " + sc.grade + " + 레벨 " + sc.lv + "</size>\n<size=90%>기본 덱 " + sc.starter + "점" + (sc.n > 0 ? (sc.diff >= 0 ? " 대비 +" : " 대비 ") + sc.diff + "%" : "") + "</size>";
            DrawCurve();
            DrawRows();
            DrawFilters();
            DrawPool();
            if (lastN != -1 && n == N && lastN != N) { glow = 1; Sfx.Play("deck_full", .55f); }
            lastN = n;
        }

        void DrawCells()
        {
            var kinds = E.GaugeKinds();
            int N = E.N, cnt = Mathf.Max(N, kinds.Count);
            while (cells.Count < cnt) cells.Add(Gfx.Image(gaugeCells, "C" + cells.Count, null, Color.white));
            float w = gaugeCells.sizeDelta.x, notch = 3, cw = (w - (cnt - 1) * 1.5f - (cnt - 1) / 10 * notch) / cnt;
            float x = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                if (i >= cnt) { c.gameObject.SetActive(false); continue; }
                c.gameObject.SetActive(true);
                Gfx.Place(c.rectTransform, new Rect(x, 0, cw, 14));
                x += cw + 1.5f + (i % 10 == 9 ? notch : 0);
                if (i >= N) c.color = Theme.Bad;
                else if (i < kinds.Count) c.color = kinds[i] == "unit" ? Theme.Gold : kinds[i] == "item" ? Theme.Brass : Theme.Arcane;
                else c.color = new Color(1, 1, 1, .08f);
            }
        }

        void DrawCurve()
        {
            var lvN = E.Curve(); int mxv = Mathf.Max(4, lvN.Max());
            float w0 = deckBoxR.width, colW = (w0 - 28) / 8, cvTop = 102, barTop = cvTop + 16, barMax = 30;
            for (int i = 0; i < 8; i++)
            {
                int k = lvN[i]; float h = barMax * k / mxv;
                var cv = curve[i]; bool on = E.Lv == i + 1;
                Gfx.Place(cv.bar.rectTransform, new Rect(14 + i * colW + colW / 2 - 7, barTop + barMax - h, 14, Mathf.Max(2, h)));
                cv.bar.color = on ? Theme.GoldHi : k > 0 ? new Color(.85f, .72f, .45f, .85f) : new Color(1, 1, 1, .1f);
                cv.flame.gameObject.SetActive(k > 0);
                Gfx.Place(cv.flame.rectTransform, new Rect(14 + i * colW + colW / 2 - 4, barTop + barMax - h - 7, 8, 8));
                cv.n.text = k > 0 ? k.ToString() : "";
                cv.lv.color = on ? Theme.GoldHi : Theme.Muted;
            }
        }
        public Rect CurveRect(int lv) { float colW = (deckBoxR.width - 28) / 8; return new Rect(deckBoxR.x + 14 + (lv - 1) * colW, deckBoxR.y + 102, colW, 62); }

        void DrawRows()
        {
            var cs = E.DeckCards();
            while (rows.Count < cs.Count) rows.Add(MakeRow(rows.Count));
            float w = deckClipR.width;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (i >= cs.Count) { r.node.gameObject.SetActive(false); r.id = null; continue; }
                var c = cs[i]; r.id = c.id;
                r.node.gameObject.SetActive(true);
                Gfx.Place(r.node, new Rect(0, i * RowH, w, RowH - 2));
                var kind = DeckEdit.KindOf(c);
                Color kc = kind == "unit" ? Theme.Gold : kind == "item" ? Theme.Brass : Theme.Arcane;
                r.bg.color = new Color(kc.r * .16f, kc.g * .14f, kc.b * .14f, .92f);
                r.lvDot.color = ElColor(c);
                r.lv.text = c.lv.ToString();
                r.name.text = c.name;
                string sub = c.type == "unit" ? c.a + "/" + c.d + "/" + c.h + (c.up != 0 ? " ◆" + c.up : "") : c.type == "item" ? "아이템" : LobbyData.TypeName.ContainsKey(c.type) ? LobbyData.TypeName[c.type] : c.type;
                r.sub.text = sub;
                r.n.text = "×" + E.In(c.id);
                bool canAdd = E.In(c.id) < E.Cap(c.id) && CardFns.UniqueBlock(D, E.Cards, c.id) == null;
                r.plus.alpha = canAdd ? 1 : .3f;
                Gfx.Place(r.lv.rectTransform, new Rect(4, 3, 22, 22)); Gfx.Place(r.lvDot.rectTransform, new Rect(4, 3, 22, 22));
                Gfx.Place(r.name.rectTransform, new Rect(32, 0, w - 32 - 150, RowH - 2));
                Gfx.Place(r.sub.rectTransform, new Rect(w - 160, 0, 66, RowH - 2));
                Gfx.Place(r.minus.rectTransform, new Rect(w - 92, 0, 26, RowH - 2));
                Gfx.Place(r.n.rectTransform, new Rect(w - 66, 0, 34, RowH - 2));
                Gfx.Place(r.plus.rectTransform, new Rect(w - 30, 0, 26, RowH - 2));
            }
            deckEmpty.gameObject.SetActive(cs.Count == 0);
            deckContentH = cs.Count * RowH;
            ClampScroll();
            deckContent.anchoredPosition = new Vector2(0, deckScroll);
        }

        Color ElColor(CardDef c)
        {
            var col = Theme.Element(c.el ?? (c.type == "item" ? "steel" : null));
            return new Color(col.r * .8f, col.g * .8f, col.b * .8f, .9f);
        }

        DeckRow MakeRow(int i)
        {
            var r = new DeckRow();
            r.node = Gfx.Node(deckContent, "Row" + i);
            r.bg = Gfx.Image(r.node, "Bg", Gfx.Rounded(), Color.white); Gfx.Fill(r.bg.rectTransform);
            r.flash = Gfx.Image(r.node, "Flash", Gfx.Rounded(), new Color(1, .9f, .6f, 0)); Gfx.Fill(r.flash.rectTransform);
            r.lvDot = Gfx.Image(r.node, "LvDot", Gfx.Circle(), Color.white);
            r.lv = Gfx.Text(r.node, "Lv", Theme.Number, 13, Color.white, TextAlignmentOptions.Center);
            r.name = Gfx.Text(r.node, "Name", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.MidlineLeft); r.name.overflowMode = TextOverflowModes.Ellipsis;
            r.sub = Gfx.Text(r.node, "Sub", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.MidlineRight);
            r.minus = Gfx.Text(r.node, "Minus", Theme.Body, 20, Theme.GoldHi, TextAlignmentOptions.Center); r.minus.text = "−";
            r.n = Gfx.Text(r.node, "N", Theme.Number, 14, Theme.GoldHi, TextAlignmentOptions.Center);
            r.plus = Gfx.Text(r.node, "Plus", Theme.Body, 20, Theme.GoldHi, TextAlignmentOptions.Center); r.plus.text = "+";
            return r;
        }

        void DrawFilters()
        {
            float x0 = poolBoxR.x + 14, y = poolBoxR.y;
            poolTitle.text = (E.All ? "카드 보관함" : "보유 카드") + "  <size=70%><color=#8a8577>" + D.T.GROUPS[F].name + "의 유닛·마법·아이템만 넣을 수 있습니다</color></size>";
            // 줄 2: 보유 · 상점 | 레벨 · 남은 카드만
            var oc = E.OwnChips(); float x = x0;
            for (int i = 0; i < ownChips.Count; i++)
            {
                var c = ownChips[i]; c.key = oc[i].key;
                float w = c.Want(oc[i].label + (oc[i].key == "fresh" && E.GroupCards().Any(k => E.Fresh(k.id)) ? " <color=#ff8a5c>●</color>" : ""));
                c.Place(new Rect(x, y + 50, w, 28)); c.Style(E.Own == c.key && E.Scope == "pool", Theme.Gold); x += w + 6;
            }
            { float w = shopChip.Want("상점에서 사기 →"); shopChip.Place(new Rect(x + 6, y + 50, w, 28)); shopChip.Style(false, Theme.Brass); }
            float rx = poolBoxR.xMax - 14 - 128;
            hideOut.Place(new Rect(rx, y + 50, 128, 28));
            for (int i = lvChips.Count - 1; i >= 0; i--)
            {
                var c = lvChips[i]; float w = c.Want(i == 0 ? "모든 레벨" : "Lv" + i);
                rx -= w + 4; c.Place(new Rect(rx, y + 50, w, 28)); c.Style(E.Lv == i, Theme.Ether);
            }
            // 줄 3: 보관함 / 내 덱 · 종류
            x = x0;
            for (int i = 0; i < 2; i++)
            {
                var c = scopeChips[i]; float w = c.Want(i == 0 ? "카드 보관함" : "내 덱 <size=80%>" + E.Count + "</size>");
                c.Place(new Rect(x, y + 86, w, 30)); c.Style(E.Scope == c.key, Theme.GoldHi); x += w + 4;
            }
            x += 14;
            bool deck = E.Scope == "deck";
            var R = deck ? E.DeckRows() : E.PoolRows();
            for (int i = 0; i < kindChips.Count; i++)
            {
                var c = kindChips[i]; var k = R.kinds[i];
                bool sub = k.type == "spell" && k.kind != null;
                c.key = k.type + (k.kind != null ? ":" + k.kind : "");
                float w = c.Want((sub ? "<size=90%>" : "") + k.label + " <b>" + k.n + "</b>" + (sub ? "</size>" : ""));
                c.Enabled = k.n > 0 || k.on;
                if (sub && !(deck ? E.DType == "spell" : E.Type == "spell")) { c.Hide(); continue; }   // 공격 · 방어 · 공용 · 계략은 마법을 켰을 때만
                c.Place(new Rect(x, y + (sub ? 89 : 86), w, sub ? 24 : 30)); x += w + (k.type == "spell" && k.kind == null ? 2 : 4);
                c.Style(k.on, KindColor(k.type, k.kind));
            }
            // 줄 4: 등급
            x = x0;
            for (int i = 0; i < gradeChips.Count; i++)
            {
                var c = gradeChips[i];
                if (i > R.grades.Count) { c.Hide(); continue; }
                if (i == 0)
                {
                    c.key = ""; float w0 = c.Want("모든 등급 <b>" + R.all + "</b>");
                    c.Place(new Rect(x, y + 122, w0, 26)); c.Style(deck ? E.DGrade == "" : E.Grade == "", Theme.Gold); x += w0 + 4; continue;
                }
                var g = R.grades[i - 1]; var GD = D.T.GRADES[g.grade];
                c.key = g.grade;
                float w = c.Want("<color=" + (GD.color ?? "#ece6d6") + ">●</color> " + GD.name + " <b>" + g.n + "</b>");
                c.Place(new Rect(x, y + 122, w, 26)); x += w + 4;
                Color gc; c.Style(g.on, ColorUtility.TryParseHtmlString(GD.color ?? "#d9b46a", out gc) ? gc : Theme.Gold);
            }
        }

        static Color KindColor(string t, string k)
        {
            if (t == "unit") return Theme.Gold; if (t == "item") return Theme.Brass; if (t == "upgrade") return Theme.Ether;
            if (t == "spell") return k == "atk" ? Theme.RiteAtk : k == "def" ? Theme.RiteDef : k == "any" ? Theme.RiteAny : k == "hand" ? Theme.RiteHand : Theme.Arcane;
            return Theme.GoldHi;
        }

        void DrawPool()
        {
            var vis = E.Visible();
            bool deck = E.Scope == "deck";
            var secN = new Dictionary<string, int>();
            foreach (var c in vis) secN[c.type] = (secN.ContainsKey(c.type) ? secN[c.type] : 0) + (deck ? E.In(c.id) : 1);
            bool showSec = secN.Count > 1;
            float W = poolClipR.width; int cols = Mathf.Max(1, (int)((W + Gap) / (TileW + Gap)));
            float padX = (W - (cols * TileW + (cols - 1) * Gap)) / 2;
            float y = 4; int col = 0; string last = null; int si = 0;
            poolHits.Clear();
            var used = new HashSet<string>();
            foreach (var c in vis)
            {
                if (showSec && c.type != last)
                {
                    if (col > 0) { y += TileH + Gap; col = 0; }
                    while (secHeads.Count <= si) { var t = Gfx.Text(poolContent, "Sec" + secHeads.Count, Theme.Body, 15, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); secHeads.Add(t); }
                    var sh = secHeads[si++]; sh.gameObject.SetActive(true);
                    var ps = DeckEdit.PoolSecs.ContainsKey(c.type) ? DeckEdit.PoolSecs[c.type] : (c.type, "");
                    var kc = ColorUtility.ToHtmlStringRGB(KindColor(c.type == "unit" || c.type == "item" ? c.type : "spell", c.type));
                    sh.text = "<color=#" + kc + ">◆</color> " + ps.Item1 + " <b>" + secN[c.type] + "</b>" + (ps.Item2.Length > 0 ? "  <size=75%><color=#8a8577>" + ps.Item2 + "</color></size>" : "");
                    Gfx.Place(sh.rectTransform, new Rect(padX, y, W - padX * 2, SecH - 4));
                    y += SecH; last = c.type;
                }
                var tile = TileOf(c);
                tile.content = new Rect(padX + col * (TileW + Gap), y, TileW, TileH);
                Gfx.Place(tile.node, tile.content);
                BindTile(tile, c);
                used.Add(c.id);
                poolHits.Add((tile.content, c.id));
                col++;
                if (col >= cols) { col = 0; y += TileH + Gap; }
            }
            if (col > 0) y += TileH + Gap;
            for (int i = si; i < secHeads.Count; i++) secHeads[i].gameObject.SetActive(false);
            foreach (var kv in tiles) if (!used.Contains(kv.Key)) kv.Value.node.gameObject.SetActive(false);
            poolEmpty.text = E.EmptyText(); poolEmpty.gameObject.SetActive(vis.Count == 0);
            poolContentH = y;
            ClampScroll();
            ApplyPoolScroll();
        }

        Tile TileOf(CardDef c)
        {
            Tile t;
            if (tiles.TryGetValue(c.id, out t)) return t;
            t = new Tile();
            t.node = Gfx.Node(poolContent, "Tile_" + c.id);
            t.card = CardView.Create(t.node, CardSize.Hand); t.card.SetWidth(TileW);
            Gfx.Place((RectTransform)t.card.transform, new Rect(0, 0, TileW, TileCardH));
            t.card.Bind(CardFace.Of(D, c));
            t.lockShade = Gfx.Image(t.node, "Lock", Gfx.Rounded(), new Color(0, 0, 0, .55f)); Gfx.Place(t.lockShade.rectTransform, new Rect(0, 0, TileW, TileCardH));
            t.lockT = Gfx.Text(t.lockShade.rectTransform, "T", Theme.Body, 12, Theme.Ink2, TextAlignmentOptions.Center); Gfx.Fill(t.lockT.rectTransform); t.lockT.text = "가지고 있지 않음";
            t.badge = Gfx.Image(t.node, "Badge", Gfx.Circle(), Theme.Gold); Gfx.Place(t.badge.rectTransform, new Rect(TileW - 26, -4, 28, 28));
            t.badgeT = Gfx.Text(t.badge.rectTransform, "T", Theme.Number, 15, Theme.Night, TextAlignmentOptions.Center); Gfx.Fill(t.badgeT.rectTransform);
            t.newTag = Gfx.Image(t.node, "New", Gfx.Rounded(), new Color(.9f, .35f, .2f, .95f)); Gfx.Place(t.newTag.rectTransform, new Rect(-2, -4, 40, 18));
            var nt = Gfx.Text(t.newTag.rectTransform, "T", Theme.Number, 11, Color.white, TextAlignmentOptions.Center); Gfx.Fill(nt.rectTransform); nt.text = "NEW";
            float cy = TileCardH + 4;
            t.minus = Gfx.Image(t.node, "Minus", Gfx.Rounded(), new Color(.12f, .1f, .08f, .95f)); Gfx.Place(t.minus.rectTransform, new Rect(0, cy, 24, 22)); Gfx.Outline(t.minus.rectTransform, Theme.LineGold);
            t.minusT = Gfx.Text(t.minus.rectTransform, "T", Theme.Body, 17, Theme.GoldHi, TextAlignmentOptions.Center); Gfx.Fill(t.minusT.rectTransform); t.minusT.text = "−";
            t.plus = Gfx.Image(t.node, "Plus", Gfx.Rounded(), new Color(.12f, .1f, .08f, .95f)); Gfx.Place(t.plus.rectTransform, new Rect(TileW - 24, cy, 24, 22)); Gfx.Outline(t.plus.rectTransform, Theme.LineGold);
            t.plusT = Gfx.Text(t.plus.rectTransform, "T", Theme.Body, 17, Theme.GoldHi, TextAlignmentOptions.Center); Gfx.Fill(t.plusT.rectTransform); t.plusT.text = "+";
            int mx = E.Max(c.id);
            float pw = 12, px0 = TileW / 2 - (mx * pw + (mx - 1) * 3) / 2;
            for (int k = 0; k < mx; k++)
            {
                var p = Gfx.Image(t.node, "Pip" + (k + 1), null, Theme.Gold);
                Gfx.Place(p.rectTransform, new Rect(px0 + k * (pw + 3) + 2, cy + 5, pw - 4, pw - 4));
                p.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                t.pips.Add(p);
            }
            t.meta = Gfx.Text(t.node, "Meta", Theme.Body, 11, Theme.Muted, TextAlignmentOptions.Center); Gfx.Place(t.meta.rectTransform, new Rect(-6, cy + 24, TileW + 12, 16));
            t.shopBtn = Gfx.Image(t.node, "ShopBtn", Gfx.Bevel(), FlatButton.Primary); Gfx.Place(t.shopBtn.rectTransform, new Rect(4, cy + 2, TileW - 8, 26));
            t.shopT = Gfx.Text(t.shopBtn.rectTransform, "T", Theme.Body, 12, FlatButton.PrimaryInk, TextAlignmentOptions.Center); Gfx.Fill(t.shopT.rectTransform, 0, 1, 0, 0); t.shopT.text = "<b>상점에서 사기</b>";
            tiles[c.id] = t;
            return t;
        }

        void BindTile(Tile t, CardDef c)
        {
            int own = E.Owned(c.id), inDeck = E.In(c.id), cap = E.Cap(c.id), left = own - inDeck;
            bool locked = own == 0;
            t.node.gameObject.SetActive(true);
            t.lockShade.gameObject.SetActive(locked); t.shopBtn.gameObject.SetActive(locked);
            t.card.GetComponent<CanvasGroup>().alpha = locked ? .55f : left <= 0 ? .62f : 1;
            t.badge.gameObject.SetActive(inDeck > 0); t.badgeT.text = inDeck.ToString();
            t.newTag.gameObject.SetActive(!locked && E.Fresh(c.id));
            t.minus.gameObject.SetActive(!locked); t.plus.gameObject.SetActive(!locked);
            t.minusT.alpha = inDeck > 0 ? 1 : .3f;
            t.plusT.alpha = left > 0 && inDeck < cap ? 1 : .3f;
            for (int k = 0; k < t.pips.Count; k++)
            {
                t.pips[k].gameObject.SetActive(!locked);
                t.pips[k].color = k < inDeck ? Theme.GoldHi : k >= cap ? new Color(1, 1, 1, .08f) : new Color(.85f, .72f, .45f, .35f);
            }
            int bought = E.Bought(c.id);
            t.meta.gameObject.SetActive(!locked);
            t.meta.text = E.All ? (bought > 0 ? "상점에서 산 것 <b>" + bought + "</b>" : "관리자 카드") : "남음 <b>" + Mathf.Max(0, left) + "</b> · 보유 " + bought;
        }

        void ApplyPoolScroll()
        {
            poolContent.anchoredPosition = new Vector2(0, poolScroll);
            float top = poolScroll - TileH, bottom = poolScroll + poolClipR.height + TileH;
            foreach (var kv in tiles)
            {
                if (!kv.Value.node.gameObject.activeSelf && !poolHits.Any(h => h.id == kv.Key)) continue;
                bool on = poolHits.Any(h => h.id == kv.Key);
                if (!on) continue;
                bool inView = kv.Value.content.yMax >= top && kv.Value.content.y <= bottom;
                kv.Value.card.gameObject.SetActive(inView);
            }
        }

        void ClampScroll()
        {
            deckScroll = Mathf.Clamp(deckScroll, 0, Mathf.Max(0, deckContentH - deckClipR.height));
            poolScroll = Mathf.Clamp(poolScroll, 0, Mathf.Max(0, poolContentH - poolClipR.height));
        }

        // ── 고치기 ──
        void Persist()
        {
            E.PutDraftLocal();
            if (Net != null && Net.Token != null) { Net.Queue("setDraft", E.F, DeckEdit.Json(E.Cards), E.Name); Net.SoftFlush(); }
        }

        void Did(bool changed, int before, string id, string alarm, bool warn, string later)
        {
            if (alarm != null) { ShowAlarm(alarm, warn); return; }
            if (!changed) return;
            Persist(); Draw();
            if (E.In(id) > before) { Sfx.Play("deck_add", .3f); FlashRow(id); } else Sfx.Play("deck_remove", .5f);
            if (later != null) ShowAlarm(later, false);
            if (ZoomOpen && zoomId == id) ShowZoom(id);
        }
        public void AddCard(string id, int n = 1) { int b = E.In(id); string a, l; bool w; Did(E.Add(id, n, out a, out w, out l), b, id, a, w, l); }
        public void RemoveCard(string id) { int b = E.In(id); string a, l; bool w; Did(E.Remove(id, out a, out w, out l), b, id, a, w, l); }
        public void FillCard(string id) { int b = E.In(id); string a, l; bool w; Did(E.Fill(id, out a, out w, out l), b, id, a, w, l); }
        public void DoubleTapCard(string id) { int b = E.In(id); string a, l; bool w; Did(E.DoubleTap(id, out a, out w, out l), b, id, a, w, l); }
        public void PipCard(string id, int k) { int b = E.In(id); string a, l; bool w; Did(E.Pip(id, k, out a, out w, out l), b, id, a, w, l); }

        void FlashRow(string id) { foreach (var r in rows) if (r.id == id) r.flashT = .6f; }

        void ShowAlarm(string msg, bool warn)
        {
            alarmBox.gameObject.SetActive(true); alarmBox.transform.SetAsLastSibling();
            alarmBox.color = warn ? new Color(.3f, .2f, .04f, .96f) : new Color(.32f, .07f, .06f, .96f);
            alarmBox.transform.Find("Line").GetComponent<Image>().color = warn ? Theme.Warn : Theme.Bad;
            alarmText.text = "<color=" + (warn ? "#f0b44c" : "#ef6a5c") + "><b>!</b></color>  " + msg;
            alarmLeft = 2.6f; shake = .45f;
            Sfx.Play("deny", .9f);
        }

        public async void Save()
        {
            int n = E.Count, N = E.N;
            if (n != N) { ShowAlarm(n < N ? "덱은 정확히 " + N + "장이어야 저장할 수 있습니다. <b>" + (N - n) + "장</b>이 더 필요합니다." : "<b>" + (n - N) + "장 초과</b> — " + N + "장으로 줄여야 저장할 수 있습니다.", false); return; }
            if (saving) return;
            saving = true;
            string msg = null;
            try
            {
                if (Net != null && Net.Token != null)
                {
                    var r = await Net.Run("saveDeck", E.F, DeckEdit.Json(E.Cards), E.Name);
                    if (r is JObject o && o.Value<bool?>("ok") == false) msg = o.Value<string>("msg") ?? "저장하지 못했습니다.";
                    else if (Net.Me != null) E.Me = Net.Me;
                }
                else SaveLocal();
            }
            finally { saving = false; }
            if (!Open) return;
            if (msg != null) { ShowAlarm(LobbyChat.Plain(msg), false); return; }
            E.Name = E.SavedName(); nameBox.Value = E.Name;
            Toast?.Invoke("덱을 저장했습니다. 이제 이 덱으로 대전할 수 있습니다.");
            Sfx.Play("deck_save", .8f);
            Draw();
        }

        // 서버 없이(시험 · 오프라인): Store.saveDeck처럼 기기 사본에
        void SaveLocal()
        {
            var me = E.Me; if (me == null) return;
            var ds = me["decks"] as JObject; if (ds == null) { ds = new JObject(); me["decks"] = ds; }
            var nm = (E.Name ?? "").Trim(); if (nm.Length > 40) nm = nm.Substring(0, 40);
            ds[E.F] = new JObject { ["name"] = nm.Length > 0 ? nm : D.T.GROUPS[E.F].name + " 덱", ["cards"] = DeckEdit.Json(E.Cards) };
            if (me["drafts"] is JObject dr) dr.Remove(E.F);
        }

        public void Revert()
        {
            E.Revert(); nameBox.Value = E.Name;
            if (Net != null && Net.Token != null) Net.Queue("clearDraft", E.F);
            E.PutDraftLocal();
            Draw(); Toast?.Invoke("마지막으로 저장한 덱으로 되돌렸습니다.");
        }
        public void Starter() { E.Starter(); nameBox.Value = E.Name; Persist(); Draw(); Toast?.Invoke("기본 덱을 불러왔습니다. 저장해야 반영됩니다."); }
        public void ClearAll()
        {
            if (E.Count == 0) return;
            Action go = () => { E.Clear(); Persist(); Draw(); };
            if (Confirm != null) Confirm("운명의 서 비우기", "덱의 카드 " + E.Count + "장을 모두 뺍니다. 저장하기 전에는 되돌리기로 돌아올 수 있습니다.", go); else go();
        }

        // ── 크게 보기 ──
        public void ShowZoom(string id)
        {
            zoomId = id; var c = D.CARDS[id];
            zoomRoot.gameObject.SetActive(true); zoomRoot.SetAsLastSibling();
            zoomCard.Bind(CardFace.Of(D, c));
            float zw = Mathf.Min(320, (canvas.y - 120) / CardView.Ratio), zh = zw * CardView.Ratio;
            float total = zw + 30 + 300, x0 = (canvas.x - total) / 2, y0 = (canvas.y - zh) / 2;
            zoomCard.SetWidth(zw); Gfx.Place((RectTransform)zoomCard.transform, new Rect(x0, y0, zw, zh));
            int own = E.Owned(id), inDeck = E.In(id), left = own - inDeck;
            zoomInfo.text = "<size=130%><color=#f6e2a8>" + c.name + "</color></size>\n덱 <b>" + inDeck + "</b>장 · 남음 <b>" + Mathf.Max(0, left) + "</b> · 보유 " + (E.All ? "모두" : own.ToString()) + (own == 0 ? "\n<color=#ef6a5c>가지고 있지 않은 카드입니다.</color>" : "");
            float bx = x0 + zw + 30;
            Gfx.Place(zoomInfo.rectTransform, new Rect(bx, y0, 300, 110));
            float by = y0 + 120;
            zRm.bg.gameObject.SetActive(inDeck > 0); if (inDeck > 0) { zRm.Place(new Rect(bx, by, 220, 46)); zRm.Style(false); by += 54; }
            zAdd.bg.gameObject.SetActive(left > 0); if (left > 0) { zAdd.Place(new Rect(bx, by, 220, 46)); zAdd.Style(true); by += 54; }
            bool fill = left > 1 && inDeck < E.Max(id);
            zFill.bg.gameObject.SetActive(fill); if (fill) { zFill.Place(new Rect(bx, by, 220, 46)); zFill.Style(false); by += 54; }
            var fg = new ForgeData(D, ShopMeta.Shared, E.Me); var fl = fg.ButtonLabel(id);
            zForge.bg.gameObject.SetActive(fl != null);
            if (fl != null)
            {
                zForge.label.text = fl; zForge.Place(new Rect(bx, by, 300, 46)); zForge.Style(fg.CheckOf(fg.BaseOf(id)).ok); by += 54;
                zoomInfo.text += "\n<size=88%>" + fg.Note(id) + "</size>"; Gfx.Place(zoomInfo.rectTransform, new Rect(bx, y0 - 20, 340, 140));
            }
            zClose.Place(new Rect(bx, by, 220, 46)); zClose.Style(false);
        }
        public void CloseZoom() { zoomRoot.gameObject.SetActive(false); zoomId = null; }

        // ── 덱 코드 창 ──
        public void ShowCode()
        {
            codeRoot.gameObject.SetActive(true); codeRoot.SetAsLastSibling();
            var inv = InviteCode;
            float w = 680, h = inv != null ? 470 : 340, x = (canvas.x - w) / 2, y = (canvas.y - h) / 2;
            Gfx.Place(codePanel.rectTransform, new Rect(x, y, w, h));
            Gfx.Place(codeTitle.rectTransform, new Rect(x + 24, y + 16, w - 48, 32));
            Gfx.Place(codeNote.rectTransform, new Rect(x + 24, y + 52, w - 48, 40));
            codeOut.Value = DeckEdit.Encode(D, E.F, E.Cards);
            codeOut.Place(new Rect(x + 24, y + 122, w - 48, 40));
            codeOut.bg.transform.parent.Find("CodeOutCap").GetComponent<TMP_Text>().text = "지금 덱 (" + E.Count + "장)";
            codeIn.Value = "";
            codeIn.Place(new Rect(x + 24, y + 200, w - 48, 40));
            foreach (var t in new[] { invNote.gameObject }) t.SetActive(inv != null);
            codeInv.Show(inv != null); cInvite.bg.gameObject.SetActive(inv != null);
            if (inv != null)
            {
                int days = ShopMeta.Shared.trialDays;
                invNote.text = "친구 초대 — 아직 가입하지 않은 친구가 이 코드를 등록 화면의 초대 코드 칸에 넣고 등록하면, 내가 <b>저장한</b> " + D.T.GROUPS[E.F].name + " 덱을 " + days + "일 동안 써 볼 수 있습니다(카드를 사지 않아도).";
                Gfx.Place(invNote.rectTransform, new Rect(x + 24, y + 262, w - 48, 40));
                codeInv.Value = inv; codeInv.Place(new Rect(x + 24, y + 330, w - 48 - 170, 40));
                cInvite.Place(new Rect(x + w - 24 - 160, y + 330 - 2, 160, 44)); cInvite.Style(false);
            }
            cClose.Place(new Rect(x + w - 24 - 3 * 120 - 16, y + h - 64, 120, 44)); cClose.Style(false);
            cCopy.Place(new Rect(x + w - 24 - 2 * 120 - 8, y + h - 64, 120, 44)); cCopy.Style(false);
            cLoad.Place(new Rect(x + w - 24 - 120, y + h - 64, 120, 44)); cLoad.Style(true);
        }
        public void CloseCode() { codeRoot.gameObject.SetActive(false); }
        // 서버에 붙은 등록 모험가(손님 · 관리자 아님)가 그 깃발 덱을 저장했을 때만(웹 inviteLink 조건)
        public string InviteCode
        {
            get
            {
                var me = E.Me;
                if (Net == null || Net.Token == null || me == null || me.Value<bool?>("guest") == true || me.Value<bool?>("admin") == true) return null;
                if (!LobbyData.Playable(D, me, E.F)) return null;
                return "INV:" + (string)me["id"] + ":" + E.F;
            }
        }
        public void CopyInvite()
        {
            var inv = InviteCode; if (inv == null) return;
            GUIUtility.systemCopyBuffer = inv;
            Toast?.Invoke("초대 코드를 복사했습니다. 친구에게 보내 주세요."); CloseCode();
        }
        public void CopyCode()
        {
            GUIUtility.systemCopyBuffer = DeckEdit.Encode(D, E.F, E.Cards);
            Sfx.Play("deck_code", .7f); Toast?.Invoke("덱 코드를 복사했습니다."); CloseCode();
        }
        public void LoadCode(string text)
        {
            var r = E.ApplyCode(text);
            if (!r.ok) { Toast?.Invoke(r.msg); return; }
            CloseCode(); Persist(); Draw();
            Sfx.Play("deck_code", .7f);
            if (r.shortList.Count > 0 || r.skipped > 0)
            {
                var sb = new StringBuilder();
                if (r.shortList.Count > 0) sb.Append("가지지 않아 빠진 카드: ").Append(string.Join(" · ", r.shortList)).Append('\n');
                if (r.skipped > 0) sb.Append("게임에 없는 카드 ").Append(r.skipped).Append("종은 건너뛰었습니다.\n");
                sb.Append("빈 자리를 채우고 저장해 주세요.");
                if (Confirm != null) Confirm("덱을 넣었습니다 (" + r.got + "장)", sb.ToString(), null); else Toast?.Invoke(sb.ToString());
            }
            else Toast?.Invoke("덱 코드로 " + r.got + "장을 넣었습니다. 저장해야 반영됩니다.");
        }

        // ── 매 프레임 ──
        public void Tick(float dt)
        {
            if (!Open) return;
            clock += dt;
            if (alarmLeft > 0) { alarmLeft -= dt; float a = Mathf.Clamp01(alarmLeft / .45f); alarmBox.color = new Color(alarmBox.color.r, alarmBox.color.g, alarmBox.color.b, .96f * a); alarmText.alpha = a; if (alarmLeft <= 0) alarmBox.gameObject.SetActive(false); }
            if (shake > 0) { shake -= dt; float o = shake > 0 ? Mathf.Sin(clock * 70) * 6 * (shake / .45f) : 0; Gfx.Place(gaugeBox.rectTransform, new Rect(gaugeR.x + o, gaugeR.y, gaugeR.width, gaugeR.height)); }
            if (glow > 0) { glow -= dt; gaugeNum.transform.localScale = Vector3.one * (1 + .25f * Mathf.Max(0, glow)); }
            foreach (var r in rows) if (r.flashT > 0) { r.flashT -= dt; r.flash.color = new Color(1, .9f, .6f, .45f * Mathf.Max(0, r.flashT) / .6f); }
            if (pendingZoom != null && clock - pendingAt > .32f) { var id = pendingZoom; pendingZoom = null; ShowZoom(id); }
        }

        // ── 누르기 · 끌기 · 굴리기 ── 좌표 = 화면(캔버스) 왼쪽 위 기준
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            var m = Mouse.current;
            float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (CodeOpen) { if (f.up) TapCode(f.at); return; }
            if (ZoomOpen) { if (f.up) TapZoom(f.at); return; }
            if (wheel != 0)
            {
                if (poolClipR.Contains(f.at)) { poolScroll -= wheel * .5f; ClampScroll(); ApplyPoolScroll(); }
                else if (deckClipR.Contains(f.at)) { deckScroll -= wheel * .5f; ClampScroll(); deckContent.anchoredPosition = new Vector2(0, deckScroll); }
            }
            if (m != null && m.rightButton.wasPressedThisFrame && !f.touch)
            {
                var pid = PoolCardAt(f.at); if (pid != null && E.Owned(pid) > 0) { RemoveCard(pid); return; }
                var rid = RowAt(f.at); if (rid != null) { RemoveCard(rid); return; }
            }
            if (f.down)
            {
                downIn = true; moved = false; downAt = f.at; dragKind = null; dragId = null;
                downArea = poolClipR.Contains(f.at) ? "pool" : deckClipR.Contains(f.at) ? "deck" : null;
                downScroll = downArea == "pool" ? poolScroll : deckScroll;
                return;
            }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up)
            {
                if (!moved && d.magnitude > 10)
                {
                    moved = true;
                    if (Mathf.Abs(d.x) > Mathf.Abs(d.y))
                    {
                        if (downArea == "pool") { var id = PoolCardAt(downAt); if (id != null && E.Owned(id) > 0 && OnFace(id, downAt)) { dragKind = "add"; dragId = id; } }
                        else if (downArea == "deck") { var id = RowAt(downAt); if (id != null) { dragKind = "rm"; dragId = id; } }
                        if (dragId != null) { ghost.Bind(CardFace.Of(D, D.CARDS[dragId])); ghost.gameObject.SetActive(true); ghost.transform.SetAsLastSibling(); }
                    }
                }
                if (moved && dragId != null) Gfx.Place((RectTransform)ghost.transform, new Rect(f.at.x - 42, f.at.y - 59, 84, 84 * CardView.Ratio));
                else if (moved && downArea == "pool") { poolScroll = downScroll - d.y; ClampScroll(); ApplyPoolScroll(); }
                else if (moved && downArea == "deck") { deckScroll = downScroll - d.y; ClampScroll(); deckContent.anchoredPosition = new Vector2(0, deckScroll); }
                return;
            }
            if (!f.up) return;
            downIn = false;
            if (moved)
            {
                ghost.gameObject.SetActive(false);
                if (dragKind == "add" && deckBoxR.Contains(f.at)) AddCard(dragId);
                else if (dragKind == "rm" && poolBoxR.Contains(f.at)) RemoveCard(dragId);
                dragKind = dragId = null;
                return;
            }
            Tap(f.at);
        }

        string PoolCardAt(Vector2 p)
        {
            if (!poolClipR.Contains(p)) return null;
            var q = new Vector2(p.x - poolClipR.x, p.y - poolClipR.y + poolScroll);
            foreach (var h in poolHits) if (h.r.Contains(q)) return h.id;
            return null;
        }
        Vector2 InTile(string id, Vector2 p) { var t = tiles[id]; return new Vector2(p.x - poolClipR.x - t.content.x, p.y - poolClipR.y + poolScroll - t.content.y); }
        bool OnFace(string id, Vector2 p) { return InTile(id, p).y <= TileCardH; }
        string RowAt(Vector2 p)
        {
            if (!deckClipR.Contains(p)) return null;
            int i = (int)((p.y - deckClipR.y + deckScroll) / RowH);
            return i >= 0 && i < rows.Count && rows[i].node.gameObject.activeSelf ? rows[i].id : null;
        }

        bool Double(string key) { bool dbl = lastTapKey == key && clock - lastTapAt < .4f; lastTapKey = dbl ? null : key; lastTapAt = clock; return dbl; }

        public void Tap(Vector2 p)
        {
            if (!Open) return;
            if (CodeOpen) { TapCode(p); return; }
            if (ZoomOpen) { TapZoom(p); return; }
            if (bBack.Hit(p, Vector2.zero)) { Act?.Invoke("back"); return; }
            if (bRevert.Hit(p, Vector2.zero)) { Revert(); return; }
            if (bStarter.Hit(p, Vector2.zero)) { Starter(); return; }
            if (bCode.Hit(p, Vector2.zero)) { ShowCode(); return; }
            if (bSave.Hit(p, Vector2.zero)) { Save(); return; }
            if (Inside(bSave, p)) { Save(); return; }   // 꺼진 저장 = 까닭 경보
            if (bPlay.Hit(p, Vector2.zero)) { Act?.Invoke("play"); return; }
            if (Inside(bPlay, p)) { ShowAlarm(E.N + "장을 채우고 저장해야 게임에 들어갈 수 있습니다.", true); return; }
            if (bClear.Hit(p, Vector2.zero)) { ClearAll(); return; }
            for (int lv = 1; lv <= 8; lv++) if (CurveRect(lv).Contains(p)) { E.PickLv(lv); poolScroll = 0; Sfx.Play("ui_click", .5f); Draw(); return; }
            // 덱 줄
            var rid = RowAt(p);
            if (rid != null)
            {
                float rx = p.x - deckClipR.x, w = deckClipR.width;
                if (rx >= w - 92 && rx < w - 66) { RemoveCard(rid); return; }
                if (rx >= w - 30) { AddCard(rid); return; }
                if (Double("d:" + rid)) { pendingZoom = null; DoubleTapCard(rid); return; }
                pendingZoom = rid; pendingAt = clock; return;
            }
            // 거르기
            foreach (var c in ownChips) if (c.Hit(p)) { E.Own = c.key; E.Scope = "pool"; poolScroll = 0; Draw(); return; }
            if (shopChip.Hit(p)) { Act?.Invoke("shop"); return; }
            if (hideOut.Hit(p)) { hideOut.Toggle(); E.HideOut = hideOut.On; E.Scope = "pool"; poolScroll = 0; Draw(); return; }
            foreach (var c in lvChips) if (c.Hit(p)) { int lv = int.Parse(c.key); E.Scope = "pool"; E.Lv = lv; poolScroll = 0; Draw(); return; }
            foreach (var c in scopeChips) if (c.Hit(p)) { E.Scope = c.key; poolScroll = 0; Draw(); return; }
            bool deck = E.Scope == "deck";
            foreach (var c in kindChips) if (c.Hit(p)) { var sp = c.key.Split(':'); E.PickKind(deck, sp[0], sp.Length > 1 ? sp[1] : null); poolScroll = 0; Draw(); return; }
            foreach (var c in gradeChips) if (c.Hit(p)) { E.PickGrade(deck, c.key); poolScroll = 0; Draw(); return; }
            // 카드 칸
            var pid = PoolCardAt(p);
            if (pid != null)
            {
                var q = InTile(pid, p); int own = E.Owned(pid);
                if (own == 0) { if (q.y > TileCardH) Act?.Invoke("shop"); else ShowZoom(pid); return; }
                if (q.y > TileCardH && q.y < TileCardH + 30)
                {
                    if (q.x < 26) { RemoveCard(pid); return; }
                    if (q.x > TileW - 26) { AddCard(pid); return; }
                    var t = tiles[pid];
                    for (int k = 0; k < t.pips.Count; k++)
                    {
                        var pr = t.pips[k].rectTransform; float px = pr.anchoredPosition.x;
                        if (q.x >= px - 4 && q.x <= px + 12) { if (k < E.Cap(pid)) PipCard(pid, k + 1); return; }
                    }
                    return;
                }
                if (q.y <= TileCardH)
                {
                    if (Double("p:" + pid)) { pendingZoom = null; DoubleTapCard(pid); return; }
                    pendingZoom = pid; pendingAt = clock;
                }
            }
        }

        void TapZoom(Vector2 p)
        {
            var id = zoomId;
            if (zRm.Hit(p, Vector2.zero)) { RemoveCard(id); return; }
            if (zAdd.Hit(p, Vector2.zero)) { AddCard(id); return; }
            if (zFill.Hit(p, Vector2.zero)) { FillCard(id); return; }
            if (zClose.Hit(p, Vector2.zero)) { CloseZoom(); return; }
            if (zForge.Hit(p, Vector2.zero)) { CloseZoom(); Act?.Invoke("forge:" + id); return; }
            var cr = (RectTransform)zoomCard.transform;
            var r = new Rect(cr.anchoredPosition.x, -cr.anchoredPosition.y, cr.sizeDelta.x, cr.sizeDelta.y);
            if (!r.Contains(p) && !(p.x > r.xMax && p.x < r.xMax + 340 && p.y > r.y && p.y < r.yMax)) CloseZoom();
        }

        void TapCode(Vector2 p)
        {
            if (cClose.Hit(p, Vector2.zero)) { CloseCode(); return; }
            if (cCopy.Hit(p, Vector2.zero)) { CopyCode(); return; }
            if (cLoad.Hit(p, Vector2.zero)) { LoadCode(codeIn.Value); return; }
            if (cInvite.Visible && cInvite.Hit(p, Vector2.zero)) { CopyInvite(); return; }
        }

        static bool Inside(FlatButton b, Vector2 p) { var a = b.bg.rectTransform; return b.Visible && new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y).Contains(p); }

        // 쓴 키면 true
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            bool esc = kbd.escapeKey.wasPressedThisFrame;
            if (CodeOpen) { if (esc) CloseCode(); else if ((kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame) && codeIn.Focused) LoadCode(codeIn.Value); return true; }
            if (ZoomOpen) { if (esc) CloseZoom(); return true; }
            bool mod = kbd.leftCtrlKey.isPressed || kbd.rightCtrlKey.isPressed || kbd.leftCommandKey.isPressed || kbd.rightCommandKey.isPressed;
            if (mod && kbd.sKey.wasPressedThisFrame) { Save(); return true; }
            if (esc) { Act?.Invoke("back"); return true; }
            return Typing;
        }

        // 시험 · 그림 찍기
        public string DeckText { get { return string.Join("\n", rows.Where(r => r.id != null).Select(r => r.name.text + " " + r.n.text)); } }
        public List<string> VisibleIds { get { return poolHits.Select(h => h.id).ToList(); } }
        // 상점에서 "덱 조정실에서 보기": 그 카드로 굴려 크게 보기
        public void Focus(string id) { if (!tiles.ContainsKey(id)) return; ScrollTo(id); ShowZoom(id); }
        public void ScrollTo(string id) { var t = tiles[id]; poolScroll = t.content.y - 4; ClampScroll(); ApplyPoolScroll(); }
        public Vector2 TileCenter(string id) { var t = tiles[id]; return new Vector2(poolClipR.x + t.content.x + TileW / 2, poolClipR.y + t.content.y - poolScroll + TileCardH / 2); }
        public Vector2 TilePlus(string id) { var t = tiles[id]; return new Vector2(poolClipR.x + t.content.x + TileW - 10, poolClipR.y + t.content.y - poolScroll + TileCardH + 14); }
        public Vector2 TileMinus(string id) { var t = tiles[id]; return new Vector2(poolClipR.x + t.content.x + 10, poolClipR.y + t.content.y - poolScroll + TileCardH + 14); }
        public Vector2 RowCenter(string id) { int i = rows.FindIndex(r => r.id == id); return new Vector2(deckClipR.x + 60, deckClipR.y + i * RowH + RowH / 2 - deckScroll); }
        public Rect ButtonRect(string name)
        {
            var b = name == "save" ? bSave : name == "revert" ? bRevert : name == "starter" ? bStarter : name == "code" ? bCode : name == "play" ? bPlay : name == "clear" ? bClear : bBack;
            var a = b.bg.rectTransform; return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y);
        }
        public Rect ChipRect(string group, string key)
        {
            var l = group == "kind" ? kindChips : group == "grade" ? gradeChips : group == "lv" ? lvChips : group == "own" ? ownChips : scopeChips;
            var c = l.Find(x => x.key == key && x.bg.gameObject.activeSelf); return c == null ? Rect.zero : c.at;
        }
        public string CodeOutText { get { return codeOut.Value; } }
        public void TypeCode(string s) { codeIn.Value = s; }
        public void TypeSearch(string s) { search.Value = s; }
        public void TypeName(string s) { nameBox.Value = s; }
        public void ForceZoomNow() { if (pendingZoom != null) { var id = pendingZoom; pendingZoom = null; ShowZoom(id); } }
        public string ZoomId { get { return ZoomOpen ? zoomId : null; } }
    }
}
