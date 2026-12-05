using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 3: 대기실(웹 showLobby · PC 배치) — 위 띠(TopBar) 아래
    //   왼쪽 = 덱 보관함(진영마다 세 깃발, 가진 덱은 이름 · 장수/30 · 출전 가능, 없는 덱은 잠김 — 누르면 고름 · 두 번 누르면 덱 조정실),
    //   가운데 = 고른 덱(문장 · 이름 · 등급별 장수 · 탭: 카드 구성 / 내 전적 / 퀘스트),
    //   오른쪽 = 출정 단추(컴퓨터와 대전 · 온라인 대전) · 공지 · 대기실 채팅(롱폴) · 글 넣기.
    public sealed class LobbyScreen
    {
        GameData D;
        readonly RectTransform root;
        readonly Image bg;
        readonly TMP_Text vaultHead, vaultNote;
        readonly List<(string f, TMP_Text head)> facHeads = new List<(string, TMP_Text)>();
        readonly List<(string g, Image box, Image emb, TMP_Text name, TMP_Text state, Image bar, Image barFill)> tiles = new List<(string, Image, Image, TMP_Text, TMP_Text, Image, Image)>();
        readonly Image deckPanel, deckEmb;
        readonly TMP_Text deckName, deckSub, deckCount, grades, colL, colR, tip;
        readonly FlatButton[] tabs = new FlatButton[3];
        readonly FlatButton goAi, goPvp, goEdit, goExp;
        readonly Image noticeBox, chatBox; readonly TMP_Text noticeText, chatHead, chatLog;
        readonly RectTransform chatClip;
        readonly TextBox chatIn; readonly FlatButton chatSend;
        readonly Image trialBox, trialEmb; readonly TMP_Text trialHead, trialSub; readonly FlatButton trView, trAi, trPvp;   // 6단계 Task 13: 친구 초대 체험 덱 띠(js trialBannerHTML)
        static readonly string[] TabKeys = { "deck", "stats", "quest" };
        const string PrefTab = "etherion.pref.lobbyTab";
        Vector2 canvas;
        float lastTapAt = -9; string lastTapG;
        float clock;

        public JObject Me;
        public LobbyChat Chat;
        public string Group { get; private set; }
        public string Tab { get; private set; }
        public Action<string> Act;   // "ai" · "pvp" · "exp" · "editor" · "locked" · "send" · "trial:view" · "trial:ai" · "trial:online"
        public bool Open { get { return root.gameObject.activeSelf; } }
        public string ChatDraft { get { return chatIn.Value; } set { chatIn.Value = value; } }
        public bool ChatFocused { get { return chatIn.Focused; } }

        public LobbyScreen(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "Lobby"));
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .72f)); Gfx.Fill(shade.rectTransform);
            vaultHead = Gfx.Text(root, "VaultHead", Theme.Body, 18, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            vaultHead.text = "덱 보관함";
            foreach (var kv in D.T.FACTIONS)
            {
                var F = kv.Value;
                var h = Gfx.Text(root, "Fac" + F.id, Theme.Body, 14, Theme.Faction(F.id), TextAlignmentOptions.MidlineLeft);
                h.text = F.name + " <size=75%><color=#8a8577>" + F.en + "</color></size>";
                facHeads.Add((F.id, h));
                foreach (var g in F.groups)
                {
                    var box = Gfx.Image(root, "Deck" + g, Gfx.Rounded(), new Color(.06f, .07f, .11f, .92f));
                    Gfx.Outline(box.rectTransform, Theme.LineGold);
                    // 고른 덱: 깃발 뒤 단체 빛(부드러운 원) + 왼쪽 단체 색 줄 — 두꺼운 테 대신
                    var glow = Gfx.Image(box.rectTransform, "Glow", Gfx.SoftDot(), Color.white); glow.raycastTarget = false; glow.gameObject.SetActive(false);
                    var acc = Gfx.Image(box.rectTransform, "Accent", Gfx.Rounded(), Color.white); acc.raycastTarget = false; acc.gameObject.SetActive(false);
                    var emb = Gfx.Image(box.rectTransform, "Emb", ArtLib.Emblem(g), Color.white, true);
                    var nm = Gfx.Text(box.rectTransform, "Name", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.MidlineLeft);
                    var st = Gfx.Text(box.rectTransform, "State", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.MidlineLeft);
                    var bar = Gfx.Image(box.rectTransform, "Bar", Gfx.Rounded(), new Color(1, 1, 1, .08f));
                    var fill = Gfx.Image(bar.rectTransform, "Fill", Gfx.Rounded(), Theme.Good);
                    tiles.Add((g, box, emb, nm, st, bar, fill));
                }
            }
            vaultNote = Gfx.Text(root, "VaultNote", Theme.Body, 11, Theme.Muted, TextAlignmentOptions.TopLeft); vaultNote.textWrappingMode = TextWrappingModes.Normal;

            deckPanel = Gfx.Image(root, "DeckPanel", Gfx.Rounded(), new Color(.045f, .05f, .08f, .92f)); Gfx.Outline(deckPanel.rectTransform, Theme.LineGold);
            deckEmb = Gfx.Image(deckPanel.rectTransform, "Emb", null, Color.white, true);
            deckName = Gfx.Text(deckPanel.rectTransform, "Name", Theme.Body, 22, Theme.GoldHi, TextAlignmentOptions.BottomLeft);
            deckSub = Gfx.Text(deckPanel.rectTransform, "Sub", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.TopLeft);
            deckCount = Gfx.Text(deckPanel.rectTransform, "Count", Theme.Body, 14, Theme.Good, TextAlignmentOptions.MidlineRight);
            grades = Gfx.Text(deckPanel.rectTransform, "Grades", Theme.Body, 13, Theme.Ink, TextAlignmentOptions.MidlineLeft);
            string[] tl = { "카드 구성", "내 전적", "퀘스트" };
            for (int i = 0; i < 3; i++) tabs[i] = new FlatButton(root, "Tab_" + TabKeys[i], tl[i], 14);
            goEdit = new FlatButton(root, "GoEdit", "덱 조정실", 14);
            colL = Gfx.Text(deckPanel.rectTransform, "ColL", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.TopLeft);
            colR = Gfx.Text(deckPanel.rectTransform, "ColR", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.TopLeft);
            colL.textWrappingMode = colR.textWrappingMode = TextWrappingModes.Normal;
            colL.lineSpacing = colR.lineSpacing = 6;
            tip = Gfx.Text(deckPanel.rectTransform, "Tip", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.MidlineRight);

            goAi = new FlatButton(root, "GoAi", "컴퓨터와 대전  <size=70%>SPARRING</size>", 18);
            goPvp = new FlatButton(root, "GoPvp", "온라인 대전  <size=70%>ONLINE</size>", 18);
            goExp = new FlatButton(root, "GoExp", "원정 계속  <size=70%>EXPEDITION</size>", 18);   // 6단계 Task 12: 하던 원정이 끝나지 않았을 때만(웹 altarHTML expOn). 순례는 닫혀 있어(PILGRIM.open) 단추가 없다
            noticeBox = Gfx.Image(root, "Notice", Gfx.Rounded(), new Color(.12f, .09f, .04f, .92f)); Gfx.Outline(noticeBox.rectTransform, Theme.Gold);
            noticeText = Gfx.Text(noticeBox.rectTransform, "T", Theme.Body, 14, Theme.GoldHi, TextAlignmentOptions.TopLeft); noticeText.textWrappingMode = TextWrappingModes.Normal;
            chatBox = Gfx.Image(root, "Chat", Gfx.Rounded(), new Color(.04f, .045f, .07f, .92f)); Gfx.Outline(chatBox.rectTransform, Theme.LineGold);
            chatHead = Gfx.Text(chatBox.rectTransform, "Head", Theme.Body, 16, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            chatClip = Gfx.Node(chatBox.rectTransform, "Clip"); chatClip.gameObject.AddComponent<RectMask2D>();
            chatLog = Gfx.Text(chatClip, "Log", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.BottomLeft); chatLog.textWrappingMode = TextWrappingModes.Normal;
            chatLog.lineSpacing = 4;
            chatIn = new TextBox(root, "ChatIn", null, "메시지 입력…", false, 200);
            chatSend = new FlatButton(root, "ChatSend", "보내기", 15);
            trialBox = Gfx.Image(root, "Trial", Gfx.Rounded(), new Color(.07f, .1f, .09f, .94f)); Gfx.Outline(trialBox.rectTransform, Theme.Good);
            trialEmb = Gfx.Image(trialBox.rectTransform, "Emb", null, Color.white, true);
            trialHead = Gfx.Text(trialBox.rectTransform, "Head", Theme.Body, 15, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            trialSub = Gfx.Text(trialBox.rectTransform, "Sub", Theme.Body, 12, Theme.Ink2, TextAlignmentOptions.TopLeft); trialSub.textWrappingMode = TextWrappingModes.Normal;
            trView = new FlatButton(root, "TrialView", "카드 보기", 13);
            trAi = new FlatButton(root, "TrialAi", "컴퓨터와 대전", 13);
            trPvp = new FlatButton(root, "TrialPvp", "온라인 대전", 13);
            Tab = PlayerPrefs.GetString(PrefTab, "deck");
            if (Array.IndexOf(TabKeys, Tab) < 0) Tab = "deck";
            root.gameObject.SetActive(false);
        }

        public void Hide() { root.gameObject.SetActive(false); }
        public void Select(string g) { if (LobbyData.Owns(Me, g) || Me == null) Group = g; }

        public void Show(Vector2 size, JObject me)
        {
            canvas = size; Me = me;
            if (Group == null || !LobbyData.Owns(me, Group)) Group = LobbyData.FirstGroup(D, me);
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = bg.sprite;
            if (s != null)
            {
                float ar = s.rect.width / s.rect.height, w = size.x, h = w / ar;
                if (h < size.y) { h = size.y; w = h * ar; }
                Gfx.Place(bg.rectTransform, new Rect((size.x - w) / 2, (size.y - h) / 2, w, h));
            }
            Layout();
        }

        public void Refresh(JObject me) { Me = me; if (Open) Layout(); }

        void Layout()
        {
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 10;
            // 왼쪽 보관함
            float vx = 14, vw = 320, y = top;
            Gfx.Place(vaultHead.rectTransform, new Rect(vx, y, vw + 40, 26)); y += 30;
            float th = Mathf.Clamp((H - y - 46 - 3 * 24) / 9 - 4, 40, 56);
            int fi = 0;
            foreach (var kv in D.T.FACTIONS)
            {
                Gfx.Place(facHeads[fi].head.rectTransform, new Rect(vx + 4, y, vw, 22)); y += 24;
                foreach (var g in kv.Value.groups)
                {
                    var t = tiles.Find(x => x.g == g);
                    PlaceTile(t, new Rect(vx, y, vw, th)); y += th + 4;
                }
                fi++;
            }
            bool admin = Me != null && Me.Value<bool?>("admin") == true;
            vaultNote.text = admin ? "관리자는 9개 단체의 덱과 모든 카드를 가지고 있습니다." : "등록할 때 고른 깃발(최대 3개)의 덱만 쓸 수 있습니다. 컴퓨터와 대전에서 카드를 얻고, 상점에서 사고팔 수도 있습니다.";
            Gfx.Place(vaultNote.rectTransform, new Rect(vx, y + 2, vw, H - y - 4));
            vaultNote.gameObject.SetActive(H - y > 30);

            // 가운데 덱 · 오른쪽 출정 · 채팅
            float mx = vx + vw + 16, colW = (W - mx - 14 - 14) / 2;
            float my = top, mh = H - top - 12;
            Gfx.Place(deckPanel.rectTransform, new Rect(mx, my, colW, mh));
            DrawDeck(colW, mh, mx, my);

            float rx = mx + colW + 14;
            float by = top;
            bool exp = new ExpData(D, Me).InProgress;
            goExp.bg.gameObject.SetActive(exp);
            // 단추가 셋이면 영어 꼬리를 줄 바꿈해 좁은 칸에 맞춘다
            goAi.label.text = exp ? "컴퓨터와 대전\n<size=62%>SPARRING</size>" : "컴퓨터와 대전  <size=70%>SPARRING</size>";
            goPvp.label.text = exp ? "온라인 대전\n<size=62%>ONLINE</size>" : "온라인 대전  <size=70%>ONLINE</size>";
            goExp.label.text = "원정 계속\n<size=62%>EXPEDITION</size>";
            goAi.label.lineSpacing = goPvp.label.lineSpacing = goExp.label.lineSpacing = exp ? -18 : 0;
            if (exp) { float bw = (colW - 16) / 3; goAi.Place(new Rect(rx, by, bw, 56)); goExp.Place(new Rect(rx + bw + 8, by, bw, 56)); goPvp.Place(new Rect(rx + 2 * (bw + 8), by, bw, 56)); goExp.Style(false); }
            else { goAi.Place(new Rect(rx, by, colW / 2 - 6, 56)); goPvp.Place(new Rect(rx + colW / 2 + 6, by, colW / 2 - 6, 56)); }
            bool play = LobbyData.Playable(D, Me, Group);
            goAi.Enabled = goPvp.Enabled = play;
            goAi.Style(true); goPvp.Style(false);
            by += 66;
            var T = LobbyData.Trial(D, Me);
            foreach (var o in new[] { trialBox.gameObject, trView.bg.gameObject, trAi.bg.gameObject, trPvp.bg.gameObject }) o.SetActive(T != null);
            if (T != null)
            {
                string tg = (string)T["group"];
                float th2 = 104; Gfx.Place(trialBox.rectTransform, new Rect(rx, by, colW, th2));
                trialEmb.sprite = ArtLib.Emblem(tg); Gfx.Place(trialEmb.rectTransform, new Rect(10, 10, 46, 46));
                Gfx.Place(trialHead.rectTransform, new Rect(64, 8, colW - 74, 24));
                trialHead.text = "체험 덱 · " + LobbyChat.Plain((string)T["from"]) + "님의 “" + LobbyChat.Plain((string)T["name"]) + "”";
                Gfx.Place(trialSub.rectTransform, new Rect(64, 32, colW - 74, 30));
                trialSub.text = D.T.GROUPS[tg].name + " · " + LobbyData.Count(LobbyData.TrialCards(D, Me)) + "장 · <color=#7fd49a>" + LobbyData.TrialLeft(T) + "</color> — 카드를 사지 않아도 대전에 쓸 수 있습니다";
                float bw = (colW - 20 - 16) / 3, bx = rx + 10, byy = by + th2 - 42;
                trView.Place(new Rect(bx, byy, bw, 34)); trAi.Place(new Rect(bx + bw + 8, byy, bw, 34)); trPvp.Place(new Rect(bx + 2 * (bw + 8), byy, bw, 34));
                trView.Style(false); trAi.Style(true); trPvp.Style(false);
                by += th2 + 8;
            }
            var ns = Chat != null ? Chat.Notices : null;
            bool hasNotice = ns != null && ns.Count > 0;
            noticeBox.gameObject.SetActive(hasNotice);
            if (hasNotice)
            {
                var sb = new StringBuilder();
                foreach (var n in ns) { if (sb.Length > 0) sb.Append('\n'); sb.Append("<color=#f0b44c>공지</color>  ").Append(LobbyChat.Plain(n.text)); }
                noticeText.text = sb.ToString();
                float nh = Mathf.Min(140, noticeText.Pref(noticeText.text, colW - 28, 0).y + 20);
                Gfx.Place(noticeBox.rectTransform, new Rect(rx, by, colW, nh));
                Gfx.Place(noticeText.rectTransform, new Rect(14, 10, colW - 28, nh - 20));
                by += nh + 8;
            }
            float ch = H - by - 12 - 52;
            Gfx.Place(chatBox.rectTransform, new Rect(rx, by, colW, ch));
            Gfx.Place(chatHead.rectTransform, new Rect(14, 6, colW - 28, 28));
            Gfx.Place(chatClip, new Rect(14, 38, colW - 28, ch - 46));
            Gfx.Place(chatLog.rectTransform, new Rect(0, 0, colW - 28, ch - 46));
            chatIn.Place(new Rect(rx, H - 58, colW - 104, 44));
            chatSend.Place(new Rect(rx + colW - 96, H - 58, 96, 44)); chatSend.Style(true);
            DrawChat();
            RestyleTiles();
        }

        void PlaceTile((string g, Image box, Image emb, TMP_Text name, TMP_Text state, Image bar, Image barFill) t, Rect a)
        {
            Gfx.Place(t.box.rectTransform, a);
            float e = a.height - 8;
            Gfx.Place(t.emb.rectTransform, new Rect(6, 4, e, e));
            Gfx.Place((RectTransform)t.box.transform.Find("Glow"), new Rect(6 - e * .3f, 4 - e * .3f, e * 1.6f, e * 1.6f));
            Gfx.Place((RectTransform)t.box.transform.Find("Accent"), new Rect(1, 10, 3, a.height - 20));
            Gfx.Place(t.name.rectTransform, new Rect(e + 14, 4, a.width - e - 20, a.height * .5f - 2));
            Gfx.Place(t.state.rectTransform, new Rect(e + 14, a.height * .5f, a.width - e - 100, a.height * .5f - 4));
            Gfx.Place(t.bar.rectTransform, new Rect(a.width - 80, a.height * .5f + 6, 68, 6));
            bool own = LobbyData.Owns(Me, t.g);
            var G = D.T.GROUPS[t.g];
            t.emb.color = own ? Color.white : new Color(.4f, .4f, .45f, .6f);
            t.bar.gameObject.SetActive(own);
            if (!own) { t.name.text = G.name; t.state.text = "보유하지 않은 덱"; return; }
            var cards = LobbyData.Cards(D, Me, t.g);
            int n = LobbyData.Count(cards); bool ok = LobbyData.Playable(D, Me, t.g);
            t.name.text = LobbyChat.Plain(LobbyData.DeckName(D, Me, t.g));
            t.state.text = "<color=" + (ok ? "#7fd49a" : "#ef6a5c") + "><b>" + n + "</b>/" + D.RULES.deckSize + " · " + (ok ? "출전 가능" : "저장 필요") + "</color>";
            Gfx.Place(t.barFill.rectTransform, new Rect(0, 0, 68 * Mathf.Clamp01((float)n / D.RULES.deckSize), 6));
            t.barFill.color = ok ? Theme.Good : Theme.Bad;
        }

        void RestyleTiles()
        {
            foreach (var t in tiles)
            {
                bool on = t.g == Group, own = LobbyData.Owns(Me, t.g);
                var line = t.box.transform.Find("Line").GetComponent<Image>();
                var gc = Theme.Group(t.g);
                line.color = on ? new Color(gc.r, gc.g, gc.b, .75f) : Theme.LineGold;
                line.pixelsPerUnitMultiplier = 1;   // 고른 덱도 가는 테(두꺼운 둥근 테가 타원처럼 보이던 것)
                var glow = t.box.transform.Find("Glow").GetComponent<Image>(); glow.gameObject.SetActive(on); glow.color = new Color(gc.r, gc.g, gc.b, .55f);
                var acc = t.box.transform.Find("Accent").GetComponent<Image>(); acc.gameObject.SetActive(on); acc.color = gc;
                t.emb.rectTransform.localScale = on ? new Vector3(1.06f, 1.06f, 1) : Vector3.one;
                t.box.color = on ? Color.Lerp(new Color(.1f, .1f, .12f, .96f), new Color(gc.r, gc.g, gc.b, .96f), .16f) : own ? new Color(.06f, .07f, .11f, .92f) : new Color(.04f, .04f, .06f, .8f);
                t.name.color = own ? (on ? Theme.GoldHi : Theme.Ink) : Theme.Muted;
            }
        }

        void DrawDeck(float w, float h, float px, float py)
        {
            var g = Group; var G = D.T.GROUPS[g];
            var cards = LobbyData.Cards(D, Me, g);
            int n = LobbyData.Count(cards); bool ok = LobbyData.Playable(D, Me, g);
            deckEmb.sprite = ArtLib.Emblem(g);
            Gfx.Place(deckEmb.rectTransform, new Rect(14, 12, 64, 64));
            deckName.text = LobbyChat.Plain(LobbyData.DeckName(D, Me, g));
            Gfx.Place(deckName.rectTransform, new Rect(90, 10, w - 430, 36));
            deckSub.text = G.name + " · " + G.role + " · " + D.T.FACTIONS[G.faction].name;
            Gfx.Place(deckSub.rectTransform, new Rect(90, 48, w - 220, 22));
            bool draft = Me != null && Me["drafts"] is JObject drs && drs[g] != null;
            deckCount.text = n + "/" + D.RULES.deckSize + " · " + (ok ? "출전 가능" : "저장 필요") + (draft ? "  <color=#f0b44c>· 고치던 초안 있음</color>" : ""); deckCount.color = ok ? Theme.Good : Theme.Bad;
            Gfx.Place(deckCount.rectTransform, new Rect(w - 330, 14, 316, 28));
            var gsb = new StringBuilder();
            foreach (var (grade, k) in LobbyData.GradeCounts(D, cards))
            {
                var GD = D.T.GRADES[grade];
                gsb.Append("<color=").Append(GD.color ?? "#ece6d6").Append(">■</color> ").Append(GD.name).Append(" <b>").Append(k).Append("</b>   ");
            }
            grades.text = gsb.ToString();
            Gfx.Place(grades.rectTransform, new Rect(14, 84, w - 28, 22));
            float tx = px + 14;
            for (int i = 0; i < 3; i++) { tabs[i].Place(new Rect(tx + i * 112, py + 114, 104, 34)); tabs[i].Style(TabKeys[i] == Tab); }
            goEdit.Place(new Rect(px + w - 14 - 120, py + 114, 120, 34)); goEdit.Style(false);
            float ly = 158, lh = h - ly - 30;
            Gfx.Place(colL.rectTransform, new Rect(16, ly, w / 2 - 22, lh));
            Gfx.Place(colR.rectTransform, new Rect(w / 2 + 6, ly, w / 2 - 22, lh));
            Gfx.Place(tip.rectTransform, new Rect(14, h - 28, w - 28, 22));
            tip.text = Tab == "deck" ? "덱을 두 번 누르면 덱 조정실" : "";
            colR.gameObject.SetActive(true);
            if (Tab == "deck") DeckList(cards);
            else if (Tab == "stats") Stats();
            else { colL.text = "<color=#8a8577>오늘 · 주간 퀘스트는 수첩 화면을 옮길 때(6단계 Task 8) 여기에 보입니다.</color>"; colR.text = ""; }
        }

        void DeckList(OrderedMap<string, int> cards)
        {
            var secs = LobbyData.Sections(D, cards);
            var lines = new List<string>();
            foreach (var (kind, label, total, rows) in secs)
            {
                lines.Add("<color=#d9b46a><b>" + label + " " + total + "</b></color>");
                foreach (var r in rows)
                    lines.Add("<color=" + (D.T.GRADES.ContainsKey(r.grade) ? D.T.GRADES[r.grade].color : "#ece6d6") + ">●</color> <color=#8fdcff>" + r.lv + "</color>  " + r.name + "  <size=85%><color=#8a8577>" + r.sub + "</color></size>  <b>×" + r.n + "</b>");
            }
            if (lines.Count == 0) { colL.text = "<color=#8a8577>덱이 비어 있습니다. 덱을 두 번 눌러 덱 조정실에서 꾸미세요.</color>"; colR.text = ""; return; }
            int half = (lines.Count + 1) / 2;
            if (half < lines.Count && lines[half - 1].StartsWith("<color=#d9b46a>", StringComparison.Ordinal)) half--;   // 머리만 왼쪽 끝에 남지 않게
            colL.text = string.Join("\n", lines.GetRange(0, half));
            colR.text = string.Join("\n", lines.GetRange(half, lines.Count - half));
        }

        void Stats()
        {
            var st = Me == null ? null : Me["stats"] as JObject;
            int w = st != null ? st.Value<int?>("w") ?? 0 : 0, l = st != null ? st.Value<int?>("l") ?? 0 : 0, n = w + l;
            var ach = Me == null ? null : Me["ach"] as JObject;
            var A = ach == null ? null : ach["c"] as JObject; var flags = ach == null ? null : ach["flags"] as JObject;
            int Num(JObject o, string k) { return o == null ? 0 : o.Value<int?>(k) ?? 0; }
            var L = new StringBuilder();
            L.Append("<color=#d9b46a><b>전체 전적</b></color> <size=80%><color=#8a8577>컴퓨터 · 온라인 · 순례 모두</color></size>\n");
            L.Append("<size=130%><b>").Append(w).Append("</b></size>승  <size=130%><b>").Append(l).Append("</b></size>패  승률 <b>").Append(n > 0 ? Mathf.RoundToInt(100f * w / n) + "%" : "—").Append("</b>  ").Append(n).Append("판\n\n");
            L.Append("<color=#d9b46a><b>쌓인 기록</b></color>\n");
            L.Append("쓰러뜨린 유닛 <b>").Append(Num(A, "kills")).Append("</b>\n어려움 승리 <b>").Append(Num(A, "hard")).Append("</b>\n온라인 승리 <b>").Append(Num(A, "online")).Append("</b>\n12턴 안 승리 <b>").Append(Num(A, "quick")).Append("</b>");
            var R = new StringBuilder("<color=#d9b46a><b>깃발별 승리</b></color>\n");
            foreach (var g in D.Manifest.groups)
            {
                if (!LobbyData.Owns(Me, g)) continue;
                R.Append(g == Group ? "<color=#f6e2a8>" : "<color=#b9b2a0>").Append(D.T.GROUPS[g].name).Append("</color>  <b>").Append(Num(flags, g)).Append("</b>\n");
            }
            colL.text = L.ToString(); colR.text = R.ToString();
        }

        void DrawChat()
        {
            int on = Chat != null ? Chat.Online : 0;
            bool reach = Chat == null || Chat.Reached || Chat.N > 0;
            chatHead.text = "대기실 채팅  <size=75%><color=" + (reach ? "#7fd49a" : "#ef6a5c") + ">" + (reach ? "● " + on + "명" : "● 연결 안 됨") + "</color></size>";
            if (Chat == null || Chat.Lines.Count == 0) { chatLog.text = "<color=#8a8577>아직 글이 없습니다. 먼저 인사해 보세요.</color>"; return; }
            var sb = new StringBuilder();
            int from = Mathf.Max(0, Chat.Lines.Count - 40);
            for (int i = from; i < Chat.Lines.Count; i++)
            {
                var m = Chat.Lines[i];
                if (sb.Length > 0) sb.Append('\n');
                string who = m.admin ? "#f0b44c" : m.guest ? "#8a8577" : "#d9b46a";
                sb.Append("<color=").Append(who).Append("><b>").Append(Lang.Raw(LobbyChat.Plain(m.from))).Append("</b></color>  ").Append(Lang.Raw(LobbyChat.Plain(m.text)));   // 사람 글은 바꾸지 않음
            }
            chatLog.text = sb.ToString();
        }

        public void ChatChanged() { if (Open) Layout(); }

        public void Tick(float dt) { clock += dt; }

        public void Tap(Vector2 p)
        {
            if (!Open) return;
            foreach (var t in tiles)
            {
                var a = t.box.rectTransform; var r = new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y);
                if (!r.Contains(p)) continue;
                if (!LobbyData.Owns(Me, t.g)) { Act?.Invoke("locked"); return; }
                bool dbl = lastTapG == t.g && clock - lastTapAt < .45f;
                lastTapG = t.g; lastTapAt = clock;
                if (Group != t.g) { Group = t.g; Sfx.Play("flag_pick", .7f); Layout(); }
                if (dbl) Act?.Invoke("editor");
                return;
            }
            for (int i = 0; i < 3; i++) if (tabs[i].Hit(p, Vector2.zero)) { Tab = TabKeys[i]; PlayerPrefs.SetString(PrefTab, Tab); Sfx.Play("ui_click", .6f); Layout(); return; }
            if (goEdit.Hit(p, Vector2.zero)) { Act?.Invoke("editor"); return; }
            if (trView.Hit(p, Vector2.zero)) { Act?.Invoke("trial:view"); return; }
            if (trAi.Hit(p, Vector2.zero)) { Act?.Invoke("trial:ai"); return; }
            if (trPvp.Hit(p, Vector2.zero)) { Act?.Invoke("trial:online"); return; }
            if (goAi.Hit(p, Vector2.zero)) { Act?.Invoke("ai"); return; }
            if (goPvp.Hit(p, Vector2.zero)) { Act?.Invoke("pvp"); return; }
            if (goExp.bg.gameObject.activeSelf && goExp.Hit(p, Vector2.zero)) { Act?.Invoke("exp"); return; }
            if ((goAi.Visible && !goAi.Enabled) && (Inside(goAi, p) || Inside(goPvp, p))) { Act?.Invoke("unplayable"); return; }
            if (chatSend.Hit(p, Vector2.zero)) { Act?.Invoke("send"); return; }
        }

        static bool Inside(FlatButton b, Vector2 p)
        {
            var a = b.bg.rectTransform; return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y).Contains(p);
        }

        public Rect TileRect(string g) { var t = tiles.Find(x => x.g == g); var a = t.box.rectTransform; return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y); }
        public string ListText { get { return colL.text + "\n" + colR.text; } }

        // 6단계 Task 11: 대기실 둘러보기가 짚는 칸(웹 선택자 → 화면 좌표)
        static Rect R(RectTransform a) { return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y); }
        static Rect U(params Rect[] l) { return Rect.MinMaxRect(l.Min(r => r.xMin), l.Min(r => r.yMin), l.Max(r => r.xMax), l.Max(r => r.yMax)); }
        public Rect? Spot(string sel)
        {
            if (!Open) return null;
            switch (sel)
            {
                case ".decks": return tiles.Count == 0 ? (Rect?)null : U(tiles.Select(t => R(t.box.rectTransform)).Concat(new[] { R(vaultHead.rectTransform) }).ToArray());
                case "#go-edit": return goEdit.bg.gameObject.activeInHierarchy ? R(goEdit.bg.rectTransform) : (Rect?)null;
                case ".altar-gates": return goExp.bg.gameObject.activeSelf ? U(R(goAi.bg.rectTransform), R(goPvp.bg.rectTransform), R(goExp.bg.rectTransform)) : U(R(goAi.bg.rectTransform), R(goPvp.bg.rectTransform));
                case ".chat": return chatBox.gameObject.activeInHierarchy ? U(R(chatBox.rectTransform), R(chatSend.bg.rectTransform)) : (Rect?)null;
            }
            return null;
        }
        public string ChatText { get { return chatLog.text; } }
        public bool TrialShown { get { return trialBox.gameObject.activeSelf; } }
        public string TrialText { get { return trialHead.text + "\n" + trialSub.text; } }
        public Rect TrialButton(string k) { var b = k == "view" ? trView : k == "ai" ? trAi : trPvp; return R(b.bg.rectTransform); }
    }
}
