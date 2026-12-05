using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 5: 린데어 상점(웹 showShop · PC 배치) — 위 띠(TopBar) 아래
    //   왼쪽 = 조직도(린데어 상점 → 세 진영 → 진영을 누르면 그 아래 세 단체), 오른쪽 = 머리(제목 · 종 수 · 지갑) · 덱 길(산 카드를 덱 초안에 · 그 단체 덱 조정실 · 확률 보기) ·
    //   거르기(종류 · 레벨 · 등급) · 카드 칸(값 · 보유 · 재고 막대 · 등급 · 구매 · 판매). 카드를 누르면 크게 보기(1 · 4 · 10장 구매 · 1장 판매 · 덱 조정실에서 보기).
    //   카드 칸은 보이는 줄만 만든다(모든 카드 600여 장). 사고파는 일은 서버(buyCard · sellCard), 답의 me · stock으로 다시 그린다.
    //   6단계 Task 12: 관리자 상점(웹 v3.37 shopAdminBar · shopAdminBulk · shopAdminEdit) — 관리자만, 거르기 아래 한 줄: 상태 칩(모든 카드 · 판매 중 · 새 카드 · 내림 · 기간 판매 · 예정 · 끝남 — 수) ·
    //   지금 보이는 카드에 모두 공개 · 판매 / 모두 내리기 / 설정 바꾸기… / 재고 채우기 · 재고 모두 채우기(확인 창). 카드 칸에 상태 띠, 크게 보기에 "이 카드 재고 채우기" · "상점 설정…"(ShopAdminPanel).
    public sealed class ShopScreen
    {
        public const string PrefToDeck = "etherion.pref.shopToDeck";
        const float BuyX = 15, SellX = 64, BtnW = 47;
        const float TileW = 112, CardW = 100, CardH = 140, TileH = 214, Gap = 12, TreeW = 300;
        readonly GameData D;
        readonly RectTransform root;
        readonly Image bg;
        readonly List<Node> nodes = new List<Node>();
        readonly Image mainBox, wallet; readonly TMP_Text eyebrow, title, walletT;
        readonly CheckBox toDeck; readonly FlatButton deckLink, oddsBtn;
        readonly List<FilterChip> typeChips = new List<FilterChip>(), lvChips = new List<FilterChip>(), gradeChips = new List<FilterChip>();
        readonly TMP_Text fType, fLv, fGrade, empty;
        readonly RectTransform clip, content;
        readonly List<Tile> pool = new List<Tile>();
        readonly Image zoomPanel;
        readonly RectTransform zoomRoot; readonly CardView zoomCard; readonly TMP_Text zoomInfo; readonly List<FlatButton> zBtns = new List<FlatButton>(); readonly List<string> zActs = new List<string>(); string zoomId;
        public readonly OddsPanel Odds;
        public readonly ShopAdminPanel AdminPanel;
        public string Adm = "all";   // 관리자 상태 거르기
        public Action<string, string, string, Action> Confirm;   // 머리 · 글 · 예 단추 · 예
        readonly RectTransform admBar; readonly List<(string key, Rect r, Action a)> admHits = new List<(string, Rect, Action)>();
        bool AdminOn { get { return S != null && S.Admin; } }

        Vector2 canvas; Rect clipR, mainR;
        float scroll, contentH; int cols = 1;
        List<CardDef> list = new List<CardDef>();
        Vector2 downAt; float downScroll; bool downIn, moved;
        bool busy;

        public ShopData S { get; private set; }
        ForgeData forge;
        public ForgeData Forge { get { if (forge == null || forge.Me != S.Me) forge = new ForgeData(D, ShopMeta.Shared, S.Me); return forge; } }
        public string NodeId = "root", Type = "all", Grade = "";
        public int Lv;
        public readonly HashSet<string> OpenFac = new HashSet<string>();
        public Net Net;
        public Action<string> Toast;
        public Action<string> Act;          // "editor:<깃발>[:<카드>]" · "changed"(지갑 · me가 바뀜)
        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool ZoomOpen { get { return zoomRoot.gameObject.activeSelf; } }
        public bool Dragging { get { return downIn && moved; } }
        public string ZoomId { get { return ZoomOpen ? zoomId : null; } }
        public List<string> Ids { get { return list.Select(c => c.id).ToList(); } }

        sealed class Node { public string id, kind; public Image box, art, emb; public TMP_Text name, en, role; public Rect at; }
        sealed class Tile
        {
            public RectTransform node; public CardView card; public string id;
            public Image badge, newTag, sold, state, stockBar, stockFill, buy, sell, gradeDot; public TMP_Text badgeT, newT, soldT, stateT, price, own, stockT, buyT, sellT, gradeT, onlyUp;
            public Rect content;
        }

        public ShopScreen(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "Shop"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("shop/shop_lindear"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .72f)); Gfx.Fill(shade.rectTransform);
            AddNode("root", "root");
            foreach (var kv in D.T.FACTIONS) { AddNode(kv.Key, "faction"); foreach (var g in kv.Value.groups) AddNode(g, "group"); }

            mainBox = Gfx.Image(root, "Main", Gfx.Rounded(), new Color(.045f, .05f, .08f, .9f)); Gfx.Outline(mainBox.rectTransform, Theme.LineGold);
            eyebrow = Gfx.Text(root, "Eyebrow", Theme.Number, 12, Theme.Gold, TextAlignmentOptions.MidlineLeft); eyebrow.characterSpacing = 3; eyebrow.overflowMode = TextOverflowModes.Ellipsis;
            title = Gfx.Text(root, "Title", Theme.Body, 26, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            wallet = Gfx.Image(root, "Wallet", Gfx.Rounded(), new Color(.12f, .09f, .04f, .94f)); Gfx.Outline(wallet.rectTransform, Theme.Gold);
            walletT = Gfx.Text(wallet.rectTransform, "T", Theme.Body, 15, Theme.GoldHi, TextAlignmentOptions.MidlineRight); Gfx.Fill(walletT.rectTransform, 14, 0, 14, 0);
            toDeck = new CheckBox(root, "ToDeck", "산 카드를 덱 초안에 바로 넣기");
            toDeck.On = PlayerPrefs.GetInt(PrefToDeck, 1) == 1; toDeck.Refresh();
            deckLink = new FlatButton(root, "DeckLink", "", 14);
            oddsBtn = new FlatButton(root, "Odds", "확률 보기", 14);
            fType = Label("FType", "종류"); fLv = Label("FLv", "레벨"); fGrade = Label("FGrade", "등급");
            foreach (var k in new[] { "all", "unit", "spell", "item", "upgrade" }) typeChips.Add(new FilterChip(root, "Type_" + k) { key = k });
            for (int i = 0; i <= 8; i++) lvChips.Add(new FilterChip(root, "Lv" + i, 12) { key = i.ToString() });
            gradeChips.Add(new FilterChip(root, "Grade_all", 12) { key = "" });
            foreach (var kv in D.T.GRADES) gradeChips.Add(new FilterChip(root, "Grade_" + kv.Key, 12) { key = kv.Key });
            clip = Gfx.Node(root, "Clip"); clip.gameObject.AddComponent<RectMask2D>();
            content = Gfx.Node(clip, "Grid"); Gfx.Place(content, new Rect(0, 0, 10, 10));
            empty = Gfx.Text(clip, "Empty", Theme.Body, 15, Theme.Muted, TextAlignmentOptions.Center); empty.text = "조건에 맞는 카드가 없습니다.";

            zoomRoot = Gfx.Fill(Gfx.Node(root, "Zoom"));
            var zdim = Gfx.Image(zoomRoot, "Dim", null, new Color(.01f, .01f, .02f, .9f)); Gfx.Fill(zdim.rectTransform);   // 뒤 상점 글 · 그림이 비치지 않게
            zoomPanel = Gfx.Image(zoomRoot, "Panel", Gfx.Rounded(), Theme.PanelSolid); Gfx.Outline(zoomPanel.rectTransform, Theme.LineGold);
            zoomCard = CardView.Create(zoomRoot, CardSize.Zoom);
            zoomInfo = Gfx.Text(zoomRoot, "Info", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.TopLeft); zoomInfo.textWrappingMode = TextWrappingModes.Normal;
            for (int i = 0; i < 10; i++) zBtns.Add(new FlatButton(zoomRoot, "ZB" + i, "", 15));
            zoomRoot.gameObject.SetActive(false);
            admBar = Gfx.Node(root, "AdminBar"); Gfx.Place(admBar, new Rect(0, 0, 10, 10));
            Odds = new OddsPanel(root);
            AdminPanel = new ShopAdminPanel(root, D);
            AdminPanel.Saved = () => { if (Net != null) { S.Me = Net.Me; S.Stock = Net.Stock; if (Net.Shop != null) S.Cfg = Net.Shop; } Draw(); if (ZoomOpen) ShowZoom(zoomId); };
            root.gameObject.SetActive(false);
        }

        TMP_Text Label(string name, string text) { var t = Gfx.Text(root, name, Theme.Body, 13, Theme.Muted, TextAlignmentOptions.MidlineLeft); t.text = text; return t; }

        void AddNode(string id, string kind)
        {
            var n = new Node { id = id, kind = kind };
            n.box = Gfx.Image(root, "Node_" + id, Gfx.Rounded(), new Color(.06f, .065f, .1f, .94f)); Gfx.Outline(n.box.rectTransform, Theme.LineGold);
            var clipN = Gfx.Node(n.box.rectTransform, "ArtClip"); Gfx.Fill(clipN, 2, 2, 2, 2); clipN.gameObject.AddComponent<RectMask2D>();
            string art = kind == "root" ? "shop/shop_lindear" : kind == "faction" ? "shop/shop_" + id : null;
            n.art = Gfx.Image(clipN, "Art", art != null ? ArtLib.Ui(art) : null, new Color(1, 1, 1, .32f)); Gfx.Fill(n.art.rectTransform);
            n.art.gameObject.SetActive(art != null && n.art.sprite != null); n.art.preserveAspect = false;
            var emb = kind == "root" ? ArtLib.Ui("emblem/shop_lindear") : kind == "faction" ? ArtLib.Ui("emblem/faction_" + id) : ArtLib.Emblem(id);
            n.emb = Gfx.Image(n.box.rectTransform, "Emb", emb, Color.white, true);
            n.name = Gfx.Text(n.box.rectTransform, "Name", Theme.Body, kind == "group" ? 15 : 17, Theme.GoldHi, TextAlignmentOptions.TopLeft);
            n.en = Gfx.Text(n.box.rectTransform, "En", Theme.Number, 11, Theme.Ink2, TextAlignmentOptions.TopLeft);
            n.role = Gfx.Text(n.box.rectTransform, "Role", Theme.Body, 11, Theme.Muted, TextAlignmentOptions.TopLeft);
            nodes.Add(n);
        }

        public void Show(Vector2 size, JObject me, JObject stock, JObject cfg, Net net, string node = null, string focus = null)
        {
            canvas = size; Net = net;
            if (S == null) S = new ShopData(D, ShopMeta.Shared);
            S.Me = me; S.Stock = stock; S.Cfg = cfg;
            if (node != null) { NodeId = node; if (D.T.GROUPS.ContainsKey(node)) OpenFac.Add(D.T.GROUPS[node].faction); else if (D.T.FACTIONS.ContainsKey(node)) OpenFac.Add(node); scroll = 0; }
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            zoomRoot.gameObject.SetActive(false); Odds.Hide(); AdminPanel.Hide();
            Layout(); Draw();
            if (focus != null && D.CARDS.ContainsKey(focus)) { int i = list.FindIndex(c => c.id == focus); if (i >= 0) { scroll = (i / cols) * (TileH + Gap); Clamp(); Fill(); } ShowZoom(focus); }
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; }
        public void Refresh(JObject me, JObject stock, JObject cfg) { if (S == null) return; S.Me = me; S.Stock = stock; S.Cfg = cfg; if (Open) { Draw(); if (ZoomOpen) ShowZoom(zoomId); } }

        void Layout()
        {
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 10;
            var s = bg.sprite;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            mainR = new Rect(14 + TreeW + 12, top, W - 14 - TreeW - 12 - 14, H - top - 10);
            Gfx.Place(mainBox.rectTransform, mainR);
            float x = mainR.x + 16;
            Gfx.Place(eyebrow.rectTransform, new Rect(x, mainR.y + 8, mainR.width - 330, 18));
            Gfx.Place(title.rectTransform, new Rect(x, mainR.y + 26, mainR.width - 330, 36));
            Gfx.Place(wallet.rectTransform, new Rect(mainR.xMax - 16 - 280, mainR.y + 12, 280, 46));
            toDeck.Place(new Rect(x, mainR.y + 70, 260, 30));
            oddsBtn.Place(new Rect(mainR.xMax - 16 - 120, mainR.y + 68, 120, 34)); oddsBtn.Style(false);
            float fy = mainR.y + 110;
            Gfx.Place(fType.rectTransform, new Rect(x, fy, 40, 28)); Gfx.Place(fLv.rectTransform, new Rect(x, fy + 32, 40, 26)); Gfx.Place(fGrade.rectTransform, new Rect(x, fy + 62, 40, 26));
            float cy = fy + 96 + (AdminOn ? 40 : 0);
            clipR = new Rect(mainR.x + 8, cy, mainR.width - 16, mainR.yMax - cy - 8);
            Gfx.Place(clip, clipR);
            Gfx.Place(empty.rectTransform, new Rect(0, 40, clipR.width, 30));
            cols = Mathf.Max(1, (int)((clipR.width + Gap) / (TileW + Gap)));
        }

        // ── 그리기 ──
        public void Draw()
        {
            if (!Open || S == null) return;
            long now = ShopData.NowMs;
            DrawTree();
            var gN = S.GradeN(NodeId, Type, Lv, now);
            if (Grade != "" && !gN.ContainsKey(Grade)) Grade = "";
            list = S.Cards(NodeId, Type, Lv, Grade, now);
            if (AdminOn && Adm != "all") list = list.Where(c => AdmMatch(c.id, now)).ToList();
            DrawAdminBar(now);
            var T = S.Title(NodeId);
            eyebrow.text = "LINDEAR MARKET · " + T.s;
            title.text = T.t + "  <size=60%><color=#8a8577>" + list.Count + "종</color></size>";
            walletT.text = "<size=75%><color=#b9b2a0>환석 조각</color></size>   " + (S.Admin ? "<b>∞</b> <size=70%>관리자</size>" : "<b>" + S.Gold.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "</b>");
            // 덱 길
            string dg = D.T.GROUPS.ContainsKey(NodeId) && LobbyData.Owns(S.Me, NodeId) ? NodeId : null;
            deckLink.bg.gameObject.SetActive(dg != null);
            if (dg != null)
            {
                var de = new DeckEdit(D, S.Me, dg); int n = de.Count;
                deckLink.label.text = "덱 조정실 · “" + LobbyChat.Plain(de.Name) + "” <color=" + (n == D.RULES.deckSize ? "#7fd49a" : "#ef6a5c") + "><b>" + n + "</b></color>/" + D.RULES.deckSize + (de.Draft() != null ? " · 초안" : "");
                float w = Mathf.Min(420, deckLink.label.Pref(deckLink.label.text).x + 30);
                deckLink.Place(new Rect(mainR.x + 16 + 280, mainR.y + 68, w, 34)); deckLink.Style(false);
            }
            // 거르기
            float x = mainR.x + 16 + 44, fy = mainR.y + 110;
            string[] tl = { "전체", "유닛", "마법", "아이템", "업그레이드" };
            for (int i = 0; i < typeChips.Count; i++) { var c = typeChips[i]; float w = c.Want(tl[i]); c.Place(new Rect(x, fy, w, 28)); c.Style(Type == c.key, c.key == "upgrade" ? Theme.Ether : Theme.Gold); x += w + 5; }
            x = mainR.x + 16 + 44;
            for (int i = 0; i < lvChips.Count; i++) { var c = lvChips[i]; float w = c.Want(i == 0 ? "모든 레벨" : "Lv " + i); c.Place(new Rect(x, fy + 32, w, 26)); c.Style(Lv == i, Theme.Ether); x += w + 4; }
            x = mainR.x + 16 + 44;
            for (int i = 0; i < gradeChips.Count; i++)
            {
                var c = gradeChips[i];
                if (i == 0) { float w0 = c.Want("모든 등급"); c.Place(new Rect(x, fy + 62, w0, 26)); c.Enabled = true; c.Style(Grade == "", Theme.Gold); x += w0 + 4; continue; }
                var GD = D.T.GRADES[c.key]; int k = gN.ContainsKey(c.key) ? gN[c.key] : 0;
                float w = c.Want("<color=" + (GD.color ?? "#ece6d6") + ">●</color> " + GD.name + " <size=85%>" + k + "</size>");
                c.Enabled = k > 0; c.Place(new Rect(x, fy + 62, w, 26)); x += w + 4;
                Color gc; c.Style(Grade == c.key, ColorUtility.TryParseHtmlString(GD.color ?? "#d9b46a", out gc) ? gc : Theme.Gold);
            }
            empty.gameObject.SetActive(list.Count == 0);
            contentH = ((list.Count + cols - 1) / cols) * (TileH + Gap);
            Clamp();
            foreach (var t in pool) t.id = null;   // 다시 묶기
            Fill();
        }

        void DrawTree()
        {
            float x = 14, y = TopBar.Height + 10;
            foreach (var n in nodes)
            {
                bool vis = n.kind != "group" || OpenFac.Contains(D.T.GROUPS[n.id].faction);
                n.box.gameObject.SetActive(vis);
                if (!vis) continue;
                float h = n.kind == "root" ? 74 : n.kind == "faction" ? 64 : 50, ix = n.kind == "group" ? 22 : 0;
                n.at = new Rect(x + ix, y, TreeW - ix, h);
                Gfx.Place(n.box.rectTransform, n.at);
                bool on = NodeId == n.id;
                Color accent = n.kind == "root" ? Theme.Gold : n.kind == "faction" ? Theme.Faction(n.id) : Theme.Group(n.id);
                n.box.color = on ? new Color(accent.r * .3f, accent.g * .26f, accent.b * .22f, .96f) : new Color(.06f, .065f, .1f, .94f);
                var line = n.box.transform.Find("Line").GetComponent<Image>(); line.color = on ? accent : new Color(accent.r, accent.g, accent.b, .5f);
                float e = h - 12;
                Gfx.Place(n.emb.rectTransform, new Rect(8, 6, e, e));
                Gfx.Place(n.name.rectTransform, new Rect(e + 16, 6, n.at.width - e - 40, 22));
                Gfx.Place(n.en.rectTransform, new Rect(e + 16, n.kind == "group" ? 26 : 28, n.at.width - e - 40, 16));
                Gfx.Place(n.role.rectTransform, new Rect(e + 16, n.kind == "group" ? 38 : 44, n.at.width - e - 30, 16));
                if (n.kind == "root") { n.name.text = "린데어 상점"; n.en.text = "Lindear Market · " + D.CARD_LIST.Count(c => !c.retired) + "종"; n.role.text = ""; }
                else if (n.kind == "faction")
                {
                    var F = D.T.FACTIONS[n.id];
                    n.name.text = F.name + "  <size=75%><color=#d9b46a>" + (OpenFac.Contains(n.id) ? "−" : "+") + "</color></size>"; n.en.text = F.en;
                    n.role.text = "단체 3 · 카드 " + D.CARD_LIST.Count(c => !c.retired && c.faction == n.id) + "종";
                }
                else
                {
                    var G = D.T.GROUPS[n.id];
                    n.name.text = G.name; n.en.text = G.en; n.role.gameObject.SetActive(false);
                    n.en.text = G.role + " · " + CardFns.CardsOfGroup(D, n.id).Count(c => !c.retired) + "종";
                }
                y += h + (n.kind == "root" ? 10 : 6);
            }
        }

        // 보이는 줄의 카드 칸만 묶는다
        void Fill()
        {
            content.anchoredPosition = new Vector2(0, scroll);
            float padX = (clipR.width - (cols * TileW + (cols - 1) * Gap)) / 2;
            int r0 = Mathf.Max(0, (int)(scroll / (TileH + Gap)) - 1), r1 = (int)((scroll + clipR.height) / (TileH + Gap)) + 1;
            int i0 = r0 * cols, i1 = Mathf.Min(list.Count, (r1 + 1) * cols);
            var want = new HashSet<string>(); for (int i = i0; i < i1; i++) want.Add(list[i].id);
            foreach (var t in pool) if (t.id != null && !want.Contains(t.id)) { t.id = null; }
            for (int i = i0; i < i1; i++)
            {
                var c = list[i];
                var t = pool.Find(x => x.id == c.id) ?? pool.Find(x => x.id == null) ?? NewTile();
                bool rebind = t.id != c.id;
                t.id = c.id;
                t.content = new Rect(padX + (i % cols) * (TileW + Gap), (i / cols) * (TileH + Gap), TileW, TileH);
                Gfx.Place(t.node, t.content);
                t.node.gameObject.SetActive(true);
                if (rebind) t.card.Bind(CardFace.Of(D, c));
                BindTile(t, c);
            }
            foreach (var t in pool) if (t.id == null) t.node.gameObject.SetActive(false);
        }

        Tile NewTile()
        {
            var t = new Tile();
            t.node = Gfx.Node(content, "Tile" + pool.Count);
            t.card = CardView.Create(t.node, CardSize.Hand); t.card.SetWidth(CardW);
            Gfx.Place((RectTransform)t.card.transform, new Rect((TileW - CardW) / 2, 0, CardW, CardH));
            t.newTag = Gfx.Image(t.node, "New", Gfx.Rounded(), new Color(.9f, .35f, .2f, .95f)); Gfx.Place(t.newTag.rectTransform, new Rect(2, -4, 40, 18));
            t.newT = Gfx.Text(t.newTag.rectTransform, "T", Theme.Number, 11, Color.white, TextAlignmentOptions.Center); Gfx.Fill(t.newT.rectTransform); t.newT.text = "NEW";
            t.badge = Gfx.Image(t.node, "Badge", Gfx.Rounded(), Color.black); Gfx.Place(t.badge.rectTransform, new Rect(TileW - 46, -4, 46, 20));
            t.badgeT = Gfx.Text(t.badge.rectTransform, "T", Theme.Number, 11, Color.white, TextAlignmentOptions.Center); Gfx.Fill(t.badgeT.rectTransform);
            t.sold = Gfx.Image(t.node, "Sold", Gfx.Rounded(), new Color(.25f, .05f, .05f, .9f)); Gfx.Place(t.sold.rectTransform, new Rect(16, CardH / 2 - 14, TileW - 32, 28));
            t.soldT = Gfx.Text(t.sold.rectTransform, "T", Theme.Body, 15, Theme.Bad, TextAlignmentOptions.Center); Gfx.Fill(t.soldT.rectTransform); t.soldT.text = "<b>품절</b>";
            t.state = Gfx.Image(t.node, "State", Gfx.Rounded(), new Color(.2f, .14f, .04f, .92f)); Gfx.Place(t.state.rectTransform, new Rect(4, CardH - 22, TileW - 8, 18));
            t.stateT = Gfx.Text(t.state.rectTransform, "T", Theme.Body, 10, Theme.Warn, TextAlignmentOptions.Center); Gfx.Fill(t.stateT.rectTransform);
            float y = CardH + 4;
            t.price = Gfx.Text(t.node, "Price", Theme.Number, 13, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); Gfx.Place(t.price.rectTransform, new Rect(2, y, 64, 18));
            t.own = Gfx.Text(t.node, "Own", Theme.Body, 11, Theme.Muted, TextAlignmentOptions.MidlineRight); Gfx.Place(t.own.rectTransform, new Rect(50, y, TileW - 52, 18));
            t.stockBar = Gfx.Image(t.node, "Stock", Gfx.Rounded(), new Color(1, 1, 1, .08f)); Gfx.Place(t.stockBar.rectTransform, new Rect(2, y + 22, 44, 6));
            t.stockFill = Gfx.Image(t.stockBar.rectTransform, "Fill", Gfx.Rounded(), Theme.Good);
            t.stockT = Gfx.Text(t.node, "StockT", Theme.Body, 10, Theme.Muted, TextAlignmentOptions.MidlineLeft); Gfx.Place(t.stockT.rectTransform, new Rect(50, y + 18, TileW - 50, 14));
            t.gradeDot = Gfx.Image(t.node, "GradeDot", Gfx.Circle(), Color.white); Gfx.Place(t.gradeDot.rectTransform, new Rect(2, y + 44, 9, 9));
            t.gradeT = Gfx.Text(t.node, "Grade", Theme.Body, 10, Theme.Ink2, TextAlignmentOptions.MidlineLeft); Gfx.Place(t.gradeT.rectTransform, new Rect(14, y + 38, 40, 18)); t.gradeT.gameObject.SetActive(false);
            t.buy = Gfx.Image(t.node, "Buy", Gfx.Bevel(), FlatButton.Primary); Gfx.Place(t.buy.rectTransform, new Rect(BuyX, y + 36, BtnW, 26));
            t.buyT = Gfx.Text(t.buy.rectTransform, "T", Theme.Body, 12, FlatButton.PrimaryInk, TextAlignmentOptions.Center); Gfx.Fill(t.buyT.rectTransform, 0, 2, 0, 0);
            t.sell = Gfx.Image(t.node, "Sell", Gfx.Bevel(), FlatButton.Secondary); Gfx.Place(t.sell.rectTransform, new Rect(SellX, y + 36, BtnW, 26));
            t.sellT = Gfx.Text(t.sell.rectTransform, "T", Theme.Body, 12, Theme.GoldHi, TextAlignmentOptions.Center); Gfx.Fill(t.sellT.rectTransform, 0, 2, 0, 0); t.sellT.text = "판매";
            t.onlyUp = Gfx.Text(t.node, "OnlyUp", Theme.Body, 10, Theme.Ether, TextAlignmentOptions.Center); Gfx.Place(t.onlyUp.rectTransform, new Rect(0, y + 36, TileW, 28)); t.onlyUp.textWrappingMode = TextWrappingModes.Normal;
            t.onlyUp.text = "구매 불가 · 업그레이드로만";
            pool.Add(t);
            return t;
        }

        void BindTile(Tile t, CardDef c)
        {
            bool up = !string.IsNullOrEmpty(c.@base);
            var g = Grades.GradeOf(D, c); var GD = D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g] : null;
            Color gc; if (GD == null || !ColorUtility.TryParseHtmlString(GD.color ?? "#ece6d6", out gc)) gc = Theme.Ink;
            t.gradeDot.color = gc; t.gradeT.text = GD != null ? GD.name : g;
            t.newTag.gameObject.SetActive(S.Fresh(c.id));
            var fb = Forge.Badge(c.id);
            t.badge.gameObject.SetActive(fb.HasValue);
            if (fb.HasValue)
            {
                var kc = ForgeScreen.KindColor(fb.Value.kind);
                t.badge.color = fb.Value.ready ? kc : new Color(0, 0, 0, .82f);
                t.badgeT.color = fb.Value.ready ? new Color(.04f, .06f, .1f) : kc;
                t.badgeT.text = "◆ " + fb.Value.n + "<size=80%>/" + Forge.Cost + "</size>";
            }
            foreach (var x in new Component[] { t.price, t.stockBar, t.stockT, t.buy, t.sell }) x.gameObject.SetActive(!up);
            t.onlyUp.gameObject.SetActive(up);
            if (up)
            {
                int ownU = S.All ? 1 : S.Bought(c.id);
                t.own.text = "보유 " + ownU + "/1"; t.sold.gameObject.SetActive(false); t.state.gameObject.SetActive(false);
                t.card.GetComponent<CanvasGroup>().alpha = 1;
                return;
            }
            var b = S.BuyState(c.id, toDeck.On);
            t.price.text = "◆ " + b.price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            t.own.text = "보유 " + b.own + (S.Admin ? "" : "/" + b.mx); t.own.color = b.own > 0 ? Theme.Good : Theme.Muted;
            int mx = Mathf.Max(1, S.StockMax(c.id));
            Gfx.Place(t.stockFill.rectTransform, new Rect(0, 0, 44 * Mathf.Clamp01((float)b.left / mx), 6)); t.stockFill.color = gc;
            t.stockT.text = "재고 <b>" + b.left + "</b>/" + S.StockMax(c.id);
            t.sold.gameObject.SetActive(b.left == 0);
            long until = S.Until(c.id); string stt = S.State(c.id, ShopData.NowMs); bool timed = until != 0 && stt != "ended";
            if (AdminOn)
            {
                // 관리자: 판매 중(기간 없음)이 아니면 상태 띠(shopStateBadge admin)
                bool show = stt != "on" || until != 0; t.state.gameObject.SetActive(show);
                if (show) { t.stateT.text = ShopAdminPanel.StateName(stt) + (until != 0 && stt != "ended" ? " ~" + Dt(until) : "") + (stt == "soon" ? " " + Dt(S.From(c.id)) + "~" : ""); t.stateT.color = StateColor(stt); }
            }
            else
            {
                t.state.gameObject.SetActive(timed); t.stateT.color = Theme.Warn;
                if (timed) t.stateT.text = "기간 한정 ~" + Dt(until);
            }
            t.card.GetComponent<CanvasGroup>().alpha = b.left == 0 ? .5f : b.full ? .8f : 1;
            t.buyT.text = b.label.Length > 3 ? "<size=80%>" + b.label + "</size>" : b.label;
            t.buy.color = b.off ? new Color(.55f, .48f, .36f, 1) : FlatButton.Primary; t.buyT.alpha = b.off ? .5f : 1;
            bool canSell = S.Sellable(c.id) > 0;
            t.sell.color = canSell ? FlatButton.Secondary : new Color(.26f, .23f, .2f, 1); t.sellT.alpha = canSell ? 1 : .45f;
        }

        void Clamp() { scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, contentH - clipR.height)); }

        // ── 사고팔기 ──
        public async void BuyCard(string id, int n)
        {
            if (busy) return;
            var b = S.BuyState(id, toDeck.On);
            if (b.off && !S.Admin) { Toast?.Invoke(b.why); return; }
            busy = true; JToken r;
            try { r = Net != null ? await Net.Run("buyCard", id, n, new JObject { ["toDeck"] = toDeck.On }) : null; }
            finally { busy = false; }
            var o = r as JObject;
            if (o == null || o.Value<bool?>("ok") == false) { Toast?.Invoke(o != null ? o.Value<string>("msg") ?? "사지 못했습니다." : "서버가 답하지 않습니다."); return; }
            Sfx.Play("shop_buy", .6f);
            AfterTrade();
            Toast?.Invoke(S.BuyMsg(id, o));
        }
        public async void SellCard(string id)
        {
            if (busy) return;
            if (S.Sellable(id) <= 0) { Toast?.Invoke(S.Bought(id) > 0 ? "덱에 " + S.DeckUse(id) + "장이 들어 있어 팔 수 없습니다. 덱 조정실에서 빼고 파세요." : "가지고 있지 않은 카드입니다."); return; }
            busy = true; JToken r;
            try { r = Net != null ? await Net.Run("sellCard", id) : null; }
            finally { busy = false; }
            var o = r as JObject;
            if (o == null || o.Value<bool?>("ok") == false) { Toast?.Invoke(o != null ? o.Value<string>("msg") ?? "팔지 못했습니다." : "서버가 답하지 않습니다."); return; }
            Sfx.Play("shop_sell", .6f);
            AfterTrade();
            Toast?.Invoke(S.SellMsg(id, o));
        }
        void AfterTrade()
        {
            if (Net != null) { S.Me = Net.Me; S.Stock = Net.Stock; if (Net.Shop != null) S.Cfg = Net.Shop; }
            if (!Open) return;
            Draw(); if (ZoomOpen) ShowZoom(zoomId);
            Act?.Invoke("changed");
        }

        // ── 크게 보기 ──
        public void ShowZoom(string id)
        {
            zoomId = id; var c = D.CARDS[id];
            zoomRoot.gameObject.SetActive(true); zoomRoot.SetAsLastSibling();
            zoomCard.Bind(CardFace.Of(D, c));
            float zw = Mathf.Min(320, (canvas.y - 120) / CardView.Ratio), zh = zw * CardView.Ratio, x0 = (canvas.x - (zw + 30 + 330)) / 2, y0 = (canvas.y - zh) / 2;
            zoomCard.SetWidth(zw); Gfx.Place((RectTransform)zoomCard.transform, new Rect(x0, y0, zw, zh));
            float bx = x0 + zw + 30;
            zActs.Clear(); var labels = new List<(string label, bool primary)>();
            var g = Grades.GradeOf(D, c); var GD = D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g] : null;
            string gname = "<color=" + (GD != null ? GD.color : "#ece6d6") + "><b>" + (GD != null ? GD.name : g) + "</b></color>";
            if (!string.IsNullOrEmpty(c.@base))
            {
                zoomInfo.text = "<size=130%><color=#f6e2a8>" + c.name + "</color></size>\n등급 " + gname + " · 상점에서 사고팔 수 없습니다\n“" + D.CARDS[c.@base].name + "” 같은 카드를 합쳐 만드는 강화 카드입니다.";
            }
            else
            {
                int own = S.Owned(id), mx = S.Max(id), price = S.Price(id), left = S.StockLeft(id);
                zoomInfo.text = "<size=130%><color=#f6e2a8>" + c.name + "</color></size>\n등급 " + gname + " · 값 " + ShopData.Fmt(price) + "\n재고 <b>" + left + "</b>/" + S.StockMax(id) + " · 보유 " + own + (S.Admin ? "" : "/" + mx) +
                    "\n지갑 " + (S.Admin ? "∞ (관리자)" : ShopData.Fmt(S.Gold)) + (toDeck.On ? "\n<size=90%><color=#b9b2a0>산 카드는 덱 초안에 바로 들어갑니다</color></size>" : "");
                var q = S.Qty(id);
                foreach (var n in q) { zActs.Add("buy" + n); labels.Add(((n == 1 ? "1장 구매" : n + "장 모두 구매") + (S.Admin ? "" : " (" + ShopData.Fmt(price * n) + ")"), n == 1)); }
                if (S.Sellable(id) > 0) { zActs.Add("sell"); labels.Add((S.Admin ? "1장 판매 (재고로)" : "1장 판매 (+" + ShopData.Fmt(S.SellPrice(id)) + ")", false)); }
                if (q.Count == 0 && S.Sellable(id) == 0) zoomInfo.text += "\n<color=#ef6a5c>" + S.BuyState(id, toDeck.On).why + "</color>";
            }
            var fl = Forge.ButtonLabel(id);
            if (fl != null) { zActs.Add("forge"); labels.Add((fl, Forge.CheckOf(Forge.BaseOf(id)).ok)); var fn = Forge.Note(id); if (fn != "") zoomInfo.text += "\n<size=90%>" + fn + "</size>"; }
            if (D.T.GROUPS.ContainsKey(c.group) && LobbyData.Owns(S.Me, c.group)) { zActs.Add("editor"); labels.Add(("덱 조정실에서 보기", false)); }
            zActs.Add("close"); labels.Add(("닫기", false));
            int adm0 = zActs.Count;   // 관리자 단추는 오른쪽 둘째 줄에
            if (AdminOn && string.IsNullOrEmpty(c.@base))
            {
                if (S.StockLeft(id) < S.StockMax(id)) { zActs.Add("restock"); labels.Add(("이 카드 재고 채우기", false)); }
                zActs.Add("admin"); labels.Add(("상점 설정…", false));
                zoomInfo.text += "\n<size=90%><color=#8fdcff>상점: " + ShopAdminPanel.StateName(S.State(id, ShopData.NowMs)) + "</color></size>";
            }
            Gfx.Place(zoomInfo.rectTransform, new Rect(bx, y0, 360, 190));
            int nMain = 0, nAdm = 0; for (int i = 0; i < zActs.Count; i++) if (i >= adm0) nAdm++; else nMain++;
            float ph = Mathf.Max(zh, 196 + Mathf.Max(nMain, nAdm) * 48);
            Gfx.Place(zoomPanel.rectTransform, new Rect(x0 - 24, y0 - 24, zw + 30 + (nAdm > 0 ? 560 : 360) + 48, ph + 48));
            zoomPanel.transform.SetSiblingIndex(1);
            float by = y0 + 196, by2 = y0 + 196;
            for (int i = 0; i < zBtns.Count; i++)
            {
                var b = zBtns[i];
                if (i >= zActs.Count) { b.bg.gameObject.SetActive(false); continue; }
                b.bg.gameObject.SetActive(true); b.label.text = labels[i].label;
                if (i >= adm0) { b.Place(new Rect(bx + 316, by2, 220, 42)); by2 += 48; }
                else { b.Place(new Rect(bx, by, 300, 42)); by += 48; }
                b.Style(labels[i].primary);
            }
        }
        public void CloseZoom() { zoomRoot.gameObject.SetActive(false); zoomId = null; }

        void ZoomAct(string a)
        {
            var id = zoomId;
            if (a == "close") { CloseZoom(); return; }
            if (a == "sell") { SellCard(id); return; }
            if (a == "forge") { CloseZoom(); Act?.Invoke("forge:" + id); return; }
            if (a == "editor") { CloseZoom(); Act?.Invoke("editor:" + D.CARDS[id].group + ":" + id); return; }
            if (a == "admin") { AdminPanel.Toast = Toast; AdminPanel.Show(canvas, S, Net, new List<string> { id }); return; }
            if (a == "restock") { _ = AdminOp("restock", null, new JArray(id), () => "“" + D.CARDS[id].name + "” 재고를 " + S.StockMax(id) + "장으로 채웠습니다."); return; }
            if (a.StartsWith("buy", StringComparison.Ordinal)) { BuyCard(id, int.Parse(a.Substring(3))); return; }
        }

        // ── 누르기 · 굴리기 ──
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            if (Odds.Open) { Odds.Pointer(f); return; }
            if (AdminPanel.Open || ZoomOpen) { if (f.up) Tap(f.at); return; }
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0 && clipR.Contains(f.at)) { scroll -= wheel * .5f; Clamp(); Fill(); }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downScroll = scroll; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up)
            {
                if (!moved && d.magnitude > 10 && clipR.Contains(downAt)) moved = true;
                if (moved) { scroll = downScroll - d.y; Clamp(); Fill(); }
                return;
            }
            if (!f.up) return;
            downIn = false;
            if (!moved) Tap(f.at);
            moved = false;
        }

        public void Tap(Vector2 p)
        {
            if (!Open) return;
            if (Odds.Open) { Odds.Tap(p); return; }
            if (AdminPanel.Open) { AdminPanel.Tap(p); return; }
            if (ZoomOpen)
            {
                for (int i = 0; i < zActs.Count && i < zBtns.Count; i++) if (zBtns[i].Hit(p, Vector2.zero)) { ZoomAct(zActs[i]); return; }
                var cr = (RectTransform)zoomCard.transform; var r = new Rect(cr.anchoredPosition.x, -cr.anchoredPosition.y, cr.sizeDelta.x, cr.sizeDelta.y);
                if (!r.Contains(p) && !(p.x > r.xMax && p.x < r.xMax + 360 && p.y > r.y && p.y < r.yMax)) CloseZoom();
                return;
            }
            foreach (var n in nodes)
            {
                if (!n.box.gameObject.activeSelf || !n.at.Contains(p)) continue;
                if (n.kind == "faction") { if (NodeId == n.id && OpenFac.Contains(n.id)) OpenFac.Remove(n.id); else OpenFac.Add(n.id); }
                NodeId = n.id; scroll = 0; Sfx.Play("ui_click", .5f); Draw(); return;
            }
            if (AdminOn) foreach (var h in admHits) if (h.r.Contains(p)) { h.a(); return; }
            if (toDeck.Hit(p)) { toDeck.Toggle(); PlayerPrefs.SetInt(PrefToDeck, toDeck.On ? 1 : 0); Draw(); return; }
            if (deckLink.Hit(p, Vector2.zero)) { Act?.Invoke("editor:" + NodeId); return; }
            if (oddsBtn.Hit(p, Vector2.zero)) { Odds.Show(canvas, null); return; }
            foreach (var c in typeChips) if (c.Hit(p)) { Type = c.key; scroll = 0; Draw(); return; }
            foreach (var c in lvChips) if (c.Hit(p)) { Lv = int.Parse(c.key); scroll = 0; Draw(); return; }
            foreach (var c in gradeChips) if (c.Hit(p)) { Grade = c.key; scroll = 0; Draw(); return; }
            if (!clipR.Contains(p)) return;
            var q = new Vector2(p.x - clipR.x, p.y - clipR.y + scroll);
            foreach (var t in pool)
            {
                if (t.id == null || !t.content.Contains(q)) continue;
                var l = new Vector2(q.x - t.content.x, q.y - t.content.y);
                var c = D.CARDS[t.id];
                if (string.IsNullOrEmpty(c.@base) && l.y >= CardH + 36 && l.y <= CardH + 64)
                {
                    if (l.x >= BuyX && l.x < BuyX + BtnW) { BuyCard(t.id, 1); return; }
                    if (l.x >= SellX && l.x < SellX + BtnW) { SellCard(t.id); return; }
                }
                if (t.badge.gameObject.activeSelf && l.x >= TileW - 46 && l.y < 18) { Act?.Invoke("forge:" + t.id); return; }
                if (l.y <= CardH) ShowZoom(t.id);
                return;
            }
        }

        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            bool esc = kbd.escapeKey.wasPressedThisFrame;
            if (Odds.Open) { if (esc) Odds.Hide(); return true; }
            if (AdminPanel.Open) { AdminPanel.Keys(kbd); return true; }
            if (ZoomOpen) { if (esc) CloseZoom(); return true; }
            return false;
        }

        // ── 관리자 상점 ──
        static string Dt(long ms) { return DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("M/d HH:mm"); }
        static Color StateColor(string st) { return st == "on" ? Theme.Good : st == "off" ? Theme.Bad : st == "new" ? Theme.Ether : st == "soon" ? Theme.Warn : Theme.Muted; }
        bool AdmMatch(string id, long now)
        {
            if (Adm == "timed") { var o = (S.Cfg?["c"] as JObject)?[id] as JObject; return o != null && ((o["from"] != null && o["from"].Type == JTokenType.Integer) || (o["until"] != null && o["until"].Type == JTokenType.Integer)); }
            return S.State(id, now) == Adm;
        }
        public Dictionary<string, int> AdmCounts(long now)
        {
            var n = new Dictionary<string, int> { ["all"] = 0, ["on"] = 0, ["off"] = 0, ["new"] = 0, ["soon"] = 0, ["ended"] = 0, ["timed"] = 0 };
            foreach (var c in D.CARD_LIST.Where(c => string.IsNullOrEmpty(c.@base) && !c.retired))
            {
                n["all"]++; n[S.State(c.id, now)]++;
                var o = (S.Cfg?["c"] as JObject)?[c.id] as JObject;
                if (o != null && ((o["from"] != null && o["from"].Type == JTokenType.Integer) || (o["until"] != null && o["until"].Type == JTokenType.Integer))) n["timed"]++;
            }
            return n;
        }
        void DrawAdminBar(long now)
        {
            for (int i = admBar.childCount - 1; i >= 0; i--) { var g = admBar.GetChild(i).gameObject; if (Application.isPlaying) { g.SetActive(false); UnityEngine.Object.Destroy(g); } else UnityEngine.Object.DestroyImmediate(g); }
            admHits.Clear();
            admBar.gameObject.SetActive(AdminOn);
            if (!AdminOn) return;
            float y = mainR.y + 110 + 94, x = mainR.x + 16;
            var lab = Gfx.Text(admBar, "L", Theme.Body, 12, Theme.Ether, TextAlignmentOptions.MidlineLeft); lab.text = "관리자 상점"; Gfx.Place(lab.rectTransform, new Rect(x, y, 80, 30)); x += 82;
            var n = AdmCounts(now);
            foreach (var (k, l) in new[] { ("all", "모든 카드"), ("on", "판매 중"), ("new", "새 카드"), ("off", "내림"), ("timed", "기간 판매"), ("soon", "예정"), ("ended", "끝남") })
            {
                var c = new FilterChip(admBar, "A_" + k, 12) { key = k }; float w = c.Want(l + " <size=85%>" + n[k] + "</size>");
                var r = new Rect(x, y + 2, w, 26); c.Place(r); c.Style(Adm == k, Theme.Ether);
                string kk = k; admHits.Add(("adm:" + k, r, () => { Adm = kk; scroll = 0; Draw(); }));
                x += w + 4;
            }
            x += 10;
            int ids = list.Count(c => string.IsNullOrEmpty(c.@base));
            foreach (var (k, l) in new[] { ("open", "모두 공개 · 판매"), ("close", "모두 내리기"), ("edit", "설정 바꾸기…"), ("fill", "재고 채우기"), ("restockAll", "재고 모두 채우기") })
            {
                var b = new FlatButton(admBar, "AB_" + k, l, 12); float w = b.label.Pref(l).x + 22;
                if (x + w > mainR.xMax - 12) break;
                var r = new Rect(x, y + 1, w, 28); b.Place(r); b.Enabled = ids > 0 || k == "restockAll"; b.Style(false);
                string kk = k; if (b.Enabled) admHits.Add(("bulk:" + k, r, () => Bulk(kk)));
                x += w + 5;
            }
        }
        public void Bulk(string k)
        {
            var ids = list.Where(c => string.IsNullOrEmpty(c.@base)).Select(c => c.id).ToList();
            if (k == "restockAll")
            {
                string grades = string.Join(" · ", D.T.GRADES.Select(g => g.Value.name + " " + (S.M.gradeStock.ContainsKey(g.Key) ? S.M.gradeStock[g.Key] : 0)));
                Ask("재고 모두 채우기", "모든 카드의 상점 재고를 등급별 처음 장수로 되돌립니다.\n" + grades, "채우기", () => _ = AdminOp("restock", null, null, () => "상점 재고를 모두 채웠습니다."));
                return;
            }
            if (ids.Count == 0) return;
            if (k == "edit") { AdminPanel.Toast = Toast; AdminPanel.Show(canvas, S, Net, ids); return; }
            string label = k == "open" ? "공개하고 판매" : k == "close" ? "내리기" : "재고를 최대 장수까지 채우기";
            Ask("관리자 상점", "지금 보이는 카드 " + ids.Count + "종을 " + label + "합니다.", label, () =>
            {
                var arr = new JArray(ids.ToArray());
                if (k == "fill") _ = AdminOp("shopStock", arr, null, () => ids.Count + "종: " + label + " 했습니다.");
                else _ = AdminOp("shopSet", arr, k == "open" ? new JObject { ["off"] = null, ["pub"] = 1 } : new JObject { ["off"] = 1 }, () => ids.Count + "종: " + label + " 했습니다.");
            });
        }
        void Ask(string head, string text, string yes, Action act) { if (Confirm != null) Confirm(head, text, yes, act); else act(); }
        // 관리자 op(대상 모험가 없음): restock([ids]) · shopStock(ids) · shopSet(ids, patch)
        async System.Threading.Tasks.Task AdminOp(string fn, JArray ids, JToken arg, Func<string> done)
        {
            if (Net == null || busy) return;
            busy = true; JToken r;
            try { r = fn == "restock" ? (arg != null ? await Net.RunFor(null, fn, arg) : await Net.RunFor(null, fn)) : arg != null ? await Net.RunFor(null, fn, ids, arg) : await Net.RunFor(null, fn, ids); }
            finally { busy = false; }
            if (r is JObject o && o.Value<bool?>("ok") == false) { Toast?.Invoke((string)o["msg"] ?? "하지 못했습니다."); return; }
            S.Me = Net.Me; S.Stock = Net.Stock; if (Net.Shop != null) S.Cfg = Net.Shop;
            Toast?.Invoke(done());
            Draw(); if (ZoomOpen) ShowZoom(zoomId);
        }
        public void ZoomPress(string a) { if (ZoomOpen && zActs.Contains(a)) ZoomAct(a); }
        public List<string> AdminKeys { get { return admHits.Select(h => h.key).ToList(); } }
        public bool AdminPress(string key) { var h = admHits.FirstOrDefault(x => x.key == key); if (h.a == null) return false; h.a(); return true; }

        // 시험 · 그림 찍기
        public void ScrollTo(string id) { int i = list.FindIndex(c => c.id == id); if (i < 0) return; scroll = (i / cols) * (TileH + Gap); Clamp(); Fill(); }
        Tile TileOf(string id) { return pool.Find(t => t.id == id); }
        public Vector2 BuyAt(string id) { var t = TileOf(id); return new Vector2(clipR.x + t.content.x + BuyX + BtnW / 2, clipR.y + t.content.y - scroll + CardH + 50); }
        public Vector2 SellAt(string id) { var t = TileOf(id); return new Vector2(clipR.x + t.content.x + SellX + BtnW / 2, clipR.y + t.content.y - scroll + CardH + 50); }
        public Vector2 CardAt(string id) { var t = TileOf(id); return new Vector2(clipR.x + t.content.x + TileW / 2, clipR.y + t.content.y - scroll + CardH / 2); }
        public Rect NodeRect(string id) { return nodes.Find(n => n.id == id).at; }
        public Rect ChipRect(string group, string key) { var l = group == "type" ? typeChips : group == "lv" ? lvChips : gradeChips; var c = l.Find(x => x.key == key); return c == null ? Rect.zero : c.at; }
        public Rect OddsRect { get { var a = oddsBtn.bg.rectTransform; return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y); } }
        public Rect DeckLinkRect { get { var a = deckLink.bg.rectTransform; return deckLink.Visible ? new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y) : Rect.zero; } }
        public List<string> ZoomActs { get { return ZoomOpen ? zActs.ToList() : new List<string>(); } }
        public string TitleText { get { return title.text; } }
        public string WalletText { get { return walletT.text; } }
        public bool ToDeck { get { return toDeck.On; } }
    }

    // 확률 정보 창(js/odds.js Odds.show) — 섹션 제목 · 글 · 표를 한 글 상자에(표는 <pos>로 칸 맞춤). 고른 섹션이 맨 위. 휠 · 끌기로 굴림
    public sealed class OddsPanel
    {
        readonly RectTransform root, clip; readonly Image panel; readonly TMP_Text head, body; readonly FlatButton close;
        Rect panelR, clipR; float scroll, bodyH; Vector2 downAt; float downScroll; bool downIn, moved;
        public bool Open { get { return root.gameObject.activeSelf; } }
        public string Text { get { return body.text; } }

        public OddsPanel(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "OddsWin"));
            var dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .72f)); Gfx.Fill(dim.rectTransform);
            panel = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.055f, .06f, .095f, .98f)); Gfx.Outline(panel.rectTransform, Theme.Gold);
            head = Gfx.Text(root, "Head", Theme.Body, 24, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); head.text = "확률 정보";
            clip = Gfx.Node(root, "Clip"); clip.gameObject.AddComponent<RectMask2D>();
            body = Gfx.Text(clip, "Body", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.TopLeft); body.textWrappingMode = TextWrappingModes.Normal; body.lineSpacing = 6;
            close = new FlatButton(root, "Close", "닫기", 16);
            root.gameObject.SetActive(false);
        }

        public static string Build(ShopMeta m, string focus)
        {
            var secs = m.odds.Where(s => s.open).ToList();
            var f = secs.FindIndex(s => s.key == focus); if (f > 0) { var x = secs[f]; secs.RemoveAt(f); secs.Insert(0, x); }
            var sb = new System.Text.StringBuilder();
            sb.Append("<size=88%><color=#8a8577>").Append(m.lead).Append("</color></size>\n");
            foreach (var s in secs)
            {
                sb.Append("\n<size=125%><color=#f6e2a8><b>◆ ").Append(s.title).Append("</b></color></size>\n");
                foreach (var b in s.blocks)
                {
                    if (b.h != null) sb.Append("<color=#d9b46a><b>").Append(b.h).Append("</b></color>\n");
                    else if (b.p != null) sb.Append(b.muted ? "<size=88%><color=#8a8577>" + b.p + "</color></size>" : b.p).Append('\n');
                    else if (b.cols != null)
                    {
                        int n = Math.Max(1, b.cols.Count); float step = n <= 2 ? 40 : n == 3 ? 30 : 24;
                        string Row(List<string> cells, bool hd)
                        {
                            var r = new System.Text.StringBuilder("<indent=3%>");
                            for (int i = 0; i < cells.Count; i++) { if (i > 0) r.Append("<pos=").Append((i * step + 3).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("%>"); r.Append(hd ? "<color=#8a8577><size=88%>" + cells[i] + "</size></color>" : cells[i]); }
                            return r.Append("</indent>").ToString();
                        }
                        sb.Append(Row(b.cols, true)).Append('\n');
                        foreach (var row in b.rows) sb.Append(Row(row, false)).Append('\n');
                    }
                }
            }
            return sb.ToString();
        }

        public void Show(Vector2 canvas, string focus)
        {
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float w = Mathf.Min(860, canvas.x - 80), h = canvas.y - TopBar.Height - 24;
            panelR = new Rect((canvas.x - w) / 2, TopBar.Height + 12, w, h);
            Gfx.Place(panel.rectTransform, panelR);
            Gfx.Place(head.rectTransform, new Rect(panelR.x + 28, panelR.y + 14, w - 56, 36));
            clipR = new Rect(panelR.x + 28, panelR.y + 58, w - 56, h - 58 - 70);
            Gfx.Place(clip, clipR);
            body.text = Build(ShopMeta.Shared, focus);
            bodyH = body.Pref(body.text, clipR.width, 0).y + 20;
            scroll = 0; Place();
            close.Place(new Rect(panelR.xMax - 28 - 140, panelR.yMax - 58, 140, 44)); close.Style(true);
        }
        void Place() { scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, bodyH - clipR.height)); Gfx.Place(body.rectTransform, new Rect(0, -scroll, clipR.width, bodyH)); }
        public void Hide() { root.gameObject.SetActive(false); }

        public void Pointer(PointerFrame f)
        {
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0) { scroll -= wheel * .5f; Place(); }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downScroll = scroll; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up) { if (!moved && d.magnitude > 10) moved = true; if (moved) { scroll = downScroll - d.y; Place(); } return; }
            if (!f.up) return;
            downIn = false; if (!moved) Tap(f.at);
        }
        public void Tap(Vector2 p)
        {
            if (close.Hit(p, Vector2.zero) || !panelR.Contains(p)) Hide();
        }
    }
}
