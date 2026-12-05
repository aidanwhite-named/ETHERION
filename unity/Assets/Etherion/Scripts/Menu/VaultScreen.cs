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
    // 6단계 Task 12: 관리자 보관소(웹 showAdmin — 관리자만, 위 띠 "보관소").
    //   왼쪽 탭: 단체 아홉(카드 종 수) · 모험가 관리(수) · 공지.
    //   단체 = 머리(문장 · 이름 · 영어 · 진영 · 역할 · 덱 조정실) · 소개 · 기본 덱 · 유닛 · 마법 · 아이템 카드(누르면 크게).
    //   모험가 관리 = 서버의 모든 모험가(스냅샷 others, 관리자 빼고): 시작 단체 · 단체마다 보유/미보유(누르면 grantGroup · revokeGroup — 시작 단체는 못 바꿈) · 보유 카드 · 레벨 · 전적 · 모든 카드 지급(grantAllCards).
    //   공지 = 대기실 채팅창 위 · 대전 화면 공지(/api/lobby notices · setNotices): 공지마다 여러 줄 글 상자 · 위로 · 아래로 · 빼기 · 더하기(8개까지, 300자) · 저장 · 미리 보기.
    public sealed class VaultScreen : HotPanel
    {
        public const int NoticeMax = 8, NoticeLen = 300;
        readonly RectTransform root, page, win, boxes;
        readonly Image bg;
        readonly List<Hot> hots = new List<Hot>(), winHots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>(), winScr = new List<Scroller>();
        readonly List<TextBox> nBoxes = new List<TextBox>();
        Vector2 canvas;
        public Net Net;
        public string Tab = "";
        public string ZoomId { get; private set; }
        public Action<string> Act;        // "editor:<깃발>" · "changed"
        public Action<string> Toast;
        public Action<string, string, string, Action> Confirm;
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;
        bool busy;
        // 공지 탭
        public List<string> Rows = new List<string>();
        bool nLoaded; public string NoticeState { get; private set; } = ""; string nCls = "muted";

        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool WinOpen { get { return ZoomId != null; } }
        JObject Me { get { return Net?.Me; } }
        public List<JObject> Users { get { return (Net?.Others ?? new JArray()).OfType<JObject>().Where(x => x.Value<bool?>("admin") != true).ToList(); } }

        public VaultScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Vault"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .8f)); Gfx.Fill(shade.rectTransform);
            page = Gfx.Fill(Gfx.Node(root, "Page")); boxes = Gfx.Fill(Gfx.Node(root, "Boxes")); win = Gfx.Fill(Gfx.Node(root, "Win"));
            for (int i = 0; i < NoticeMax; i++)
            {
                var t = new TextBox(boxes, "Notice" + i, null, "공지 " + (i + 1), false, NoticeLen);
                t.field.lineType = TMP_InputField.LineType.MultiLineNewline; t.field.textComponent.textWrappingMode = TextWrappingModes.Normal;
                t.field.textComponent.fontSize = 15; t.field.pointSize = 15; t.field.textComponent.alignment = TextAlignmentOptions.TopLeft;
                int k = i; t.field.onValueChanged.AddListener(v => { if (k < Rows.Count && Rows[k] != v) { Rows[k] = v; Say("저장하지 않은 변경이 있습니다.", "warn"); } });
                t.Show(false); nBoxes.Add(t);
            }
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, Net net, string tab = null)
        {
            canvas = size; Net = net; ZoomId = null;
            if (tab != null) Tab = tab;
            if (Tab == "" || (!D.T.GROUPS.ContainsKey(Tab) && Tab != "users" && Tab != "notice")) Tab = D.Manifest.groups[0];
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = bg.sprite; float W = size.x, H = size.y;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            Draw();
            if (Tab == "notice" && !nLoaded) _ = LoadNotices();
        }
        public void Hide() { root.gameObject.SetActive(false); ZoomId = null; foreach (var t in nBoxes) t.Show(false); }
        public bool Typing { get { return Open && nBoxes.Any(t => t.Visible && t.Focused); } }

        public void SetTab(string t)
        {
            Tab = t; ZoomId = null; keepScroll.Remove("body");
            Draw();
            if (t == "notice" && !nLoaded) _ = LoadNotices();
        }

        public void Draw()
        {
            if (!Open) return;
            foreach (var s in scr) keepScroll[s.key] = s.scroll;
            Kill(page); hots.Clear(); scr.Clear(); cur = hots; curScr = scr;
            foreach (var t in nBoxes) t.Show(false);
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 10, sw = 250;
            // 왼쪽 탭
            var side = new Rect(14, top, sw, H - top - 10);
            Box(page, side, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            Txt(page, new Rect(side.x + 16, side.y + 10, sw - 32, 30), "관리자 보관소", 20, Theme.GoldHi);
            Txt(page, new Rect(side.x + 16, side.y + 38, sw - 32, 18), "ADMIN VAULT", 11, Theme.Muted);
            float y = side.y + 64;
            string lastF = null;
            foreach (var g in D.Manifest.groups)
            {
                var G = D.T.GROUPS[g];
                if (G.faction != lastF) { lastF = G.faction; Txt(page, new Rect(side.x + 16, y, sw - 32, 18), D.T.FACTIONS.ContainsKey(G.faction) ? D.T.FACTIONS[G.faction].name : G.faction, 11, Theme.Faction(G.faction)); y += 20; }
                TabRow(new Rect(side.x + 10, y, sw - 20, 34), g, G.name, CardFns.CardsOfGroup(D, g).Count.ToString(), Theme.Group(g), ArtLib.Emblem(g)); y += 38;
            }
            y += 6;
            TabRow(new Rect(side.x + 10, y, sw - 20, 36), "users", "모험가 관리", Users.Count.ToString(), Theme.Gold, null); y += 40;
            TabRow(new Rect(side.x + 10, y, sw - 20, 36), "notice", "공지", null, Theme.Ether, null);
            // 본문
            var body = new Rect(side.xMax + 12, top, W - side.xMax - 12 - 14, H - top - 10);
            Box(page, body, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            if (D.T.GROUPS.ContainsKey(Tab)) DrawGroup(body);
            else if (Tab == "users") DrawUsers(body);
            else DrawNotice(body);
            if (WinOpen) DrawZoom(); else { Kill(win); winHots.Clear(); winScr.Clear(); }
        }

        void TabRow(Rect r, string key, string name, string n, Color c, Sprite emb)
        {
            bool on = Tab == key;
            Box(page, r, on ? new Color(c.r * .3f, c.g * .26f, c.b * .22f, .96f) : new Color(.06f, .065f, .1f, .9f), on ? c : new Color(c.r, c.g, c.b, .35f));
            float x = r.x + 10;
            if (emb != null) { var im = Gfx.Image(page, "E", emb, Color.white, true); Gfx.Place(im.rectTransform, new Rect(r.x + 6, r.y + 3, r.height - 6, r.height - 6)); x = r.x + r.height + 6; }
            Txt(page, new Rect(x, r.y, r.xMax - x - 44, r.height), Esc(name), 14, on ? Theme.GoldHi : Theme.Ink);
            if (n != null) Txt(page, new Rect(r.xMax - 48, r.y, 40, r.height), n, 12, Theme.Muted, TextAlignmentOptions.MidlineRight);
            HotAdd("tab:" + key, r, () => { Sfx.Play("ui_click", .5f); SetTab(key); });
        }

        // ── 단체 카드 ──
        void DrawGroup(Rect b)
        {
            var g = Tab; var G = D.T.GROUPS[g]; var gc = Theme.Group(g);
            var cs = CardFns.CardsOfGroup(D, g);
            var sorter = new DeckEdit(D, Me ?? new JObject(), g);
            var units = cs.Where(c => c.type == "unit").ToList();
            var spells = cs.Where(c => c.type != "unit" && c.type != "item").OrderBy(c => c.lv).ToList();
            var items = cs.Where(c => c.type == "item").ToList();
            var deck = D.STARTER_DECKS.ContainsKey(g) ? D.STARTER_DECKS[g] : null;
            var deckIds = deck != null ? sorter.Sort(deck.Select(kv => kv.Key).Where(D.CARDS.ContainsKey).Select(k => D.CARDS[k])) : new List<CardDef>();
            int deckN = deck != null ? deck.Sum(kv => kv.Value) : 0;
            float x = b.x + 20, y = b.y + 14;
            var emb = ArtLib.Emblem(g); if (emb != null) { var im = Gfx.Image(page, "Emb", emb, Color.white, true); Gfx.Place(im.rectTransform, new Rect(x, y, 56, 56)); }
            var F = D.T.FACTIONS.ContainsKey(G.faction) ? D.T.FACTIONS[G.faction] : null;
            Txt(page, new Rect(x + 68, y + 2, b.width - 300, 30), "<color=" + Hex(gc) + ">" + Esc(G.name) + "</color>", 22, Theme.GoldHi);
            Txt(page, new Rect(x + 68, y + 32, b.width - 300, 20), Esc(G.en) + " · " + Esc(F?.name ?? "") + " · " + Esc(G.role), 13, Theme.Muted);
            Btn(page, new Rect(b.xMax - 20 - 190, y + 10, 190, 36), Esc(G.name) + " 덱 조정실", false, true, "edit", () => Act?.Invoke("editor:" + g), null, 14);
            y += 62;
            string blurb = Esc(G.blurb) + " 카드 " + cs.Count + "종: 유닛 " + units.Count + " · 마법 " + spells.Count + " · 아이템 " + items.Count;
            float bh = Height(page, blurb, 13, b.width - 40);
            Txt(page, new Rect(x, y, b.width - 40, bh), blurb, 13, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
            y += bh + 8;
            // 카드 칸(굴림)
            var clip = new Rect(b.x + 8, y, b.width - 16, b.yMax - y - 8);
            float cw = 104, ch = cw * CardView.Ratio, gap = 10; int cols = Mathf.Max(1, (int)((clip.width - 24 + gap) / (cw + gap)));
            var secs = new List<(string title, string sub, List<CardDef> cards)>
            {
                ("기본 덱", D.RULES.deckSize + "장 · 컴퓨터끼리 대전시켜 다듬은 덱 (" + deckN + "장)", deckIds),
                ("유닛", units.Count + "장 · 코인 카드 시뮬레이터", units),
                ("마법", spells.Count + "장 · 마법 카드 시뮬레이터 v0.3 잣대", spells),
                ("아이템", items.Count + "장 · 아이템 카드 시뮬레이터 잣대", items),
            };
            float total = 0; foreach (var s in secs) total += 34 + ((s.cards.Count + cols - 1) / cols) * (ch + gap) + 10;
            var sc = Scroll(page, "body", clip, total + 10);
            float yy = 6;
            foreach (var s in secs)
            {
                Txt(sc.content, new Rect(12, yy, clip.width - 24, 28), "<b>" + s.title + "</b>  <size=80%><color=#8a8577>" + s.sub + "</color></size>", 16, Theme.GoldHi);
                yy += 34;
                for (int i = 0; i < s.cards.Count; i++)
                {
                    var c = s.cards[i]; float cx = 12 + (i % cols) * (cw + gap), cy = yy + (i / cols) * (ch + gap);
                    int n = s.title == "기본 덱" && deck != null ? deck[c.id] : 1;
                    Card(sc.content, cx, cy, cw, c.id, n, null, null, sc);
                    string id = c.id; HotAdd("card:" + s.title + ":" + id, new Rect(cx, cy, cw, ch), () => { ZoomId = id; Draw(); }, sc);
                }
                yy += ((s.cards.Count + cols - 1) / cols) * (ch + gap) + 10;
            }
        }

        void DrawZoom()
        {
            Kill(win); winHots.Clear(); winScr.Clear(); cur = winHots; curScr = winScr;
            float W = canvas.x, H = canvas.y;
            var dim = Box(win, new Rect(0, 0, W, H), new Color(0, 0, 0, .72f));
            HotAdd("dim", new Rect(0, 0, W, H), () => { ZoomId = null; Draw(); });
            float zw = Mathf.Min(320, (H - 120) / CardView.Ratio), zh = zw * CardView.Ratio;
            var cv = CardView.Create(win, CardSize.Zoom); cv.SetWidth(zw); Gfx.Place((RectTransform)cv.transform, new Rect((W - zw) / 2, (H - zh) / 2 - 20, zw, zh));
            if (D.CARDS.ContainsKey(ZoomId)) cv.Bind(CardFace.Of(D, D.CARDS[ZoomId]));
            HotAdd("zoomcard", new Rect((W - zw) / 2, (H - zh) / 2 - 20, zw, zh), () => { });
            Btn(win, new Rect((W - 140) / 2, (H + zh) / 2 - 8, 140, 38), "닫기", true, true, "close", () => { ZoomId = null; Draw(); }, null, 14);
            cur = hots; curScr = scr;
        }

        // ── 모험가 관리 ──
        void DrawUsers(Rect b)
        {
            var users = Users; var gs = D.Manifest.groups;
            float x = b.x + 20, y = b.y + 14;
            Txt(page, new Rect(x, y, b.width - 40, 30), "모험가 관리  <size=70%><color=#8a8577>" + users.Count + "명</color></size>", 20, Theme.GoldHi);
            y += 40;
            if (users.Count == 0)
            {
                Txt(page, new Rect(x, y + 20, b.width - 40, 60), "아직 등록된 모험가가 없습니다. 로그아웃한 뒤 \"새 모험가\"로 등록하면 여기에 나타납니다.", 15, Theme.Muted, TextAlignmentOptions.Center, true);
                return;
            }
            // 머리 줄
            float idW = 150, gW = 74, startW = 110, restW = 80;
            float avail = b.width - 40 - idW - startW - restW * 3 - 130;
            gW = Mathf.Clamp(avail / gs.Count, 56, 84);
            float cx = x;
            void Head(float w, string t) { Txt(page, new Rect(cx, y, w, 34), t, 11, Theme.Muted, TextAlignmentOptions.Center, true); cx += w; }
            Head(idW, "모험가"); Head(startW, "시작 단체"); foreach (var g in gs) Head(gW, D.T.GROUPS[g].name); Head(restW, "보유 카드"); Head(restW, "레벨"); Head(restW, "전적"); Head(130, "");
            y += 38;
            var clip = new Rect(b.x + 8, y, b.width - 16, b.yMax - y - 44);
            float rowH = 40; var sc = Scroll(page, "body", clip, users.Count * rowH + 8);
            for (int i = 0; i < users.Count; i++)
            {
                var u = users[i]; string uid = (string)u["id"]; float ry = 4 + i * rowH, rx = x - clip.x;
                if (i % 2 == 0) Box(sc.content, new Rect(4, ry, clip.width - 8, rowH - 2), new Color(1, 1, 1, .03f));
                Txt(sc.content, new Rect(rx, ry, idW, rowH - 2), "<b>" + Esc(uid) + "</b>", 14, Theme.Ink); rx += idW;
                string start = (string)u["group"];
                Txt(sc.content, new Rect(rx, ry, startW, rowH - 2), start != null && D.T.GROUPS.ContainsKey(start) ? D.T.GROUPS[start].name : "-", 12, Theme.Ink2, TextAlignmentOptions.Center); rx += startW;
                var owned = u["owned"] as JObject;
                foreach (var g in gs)
                {
                    bool has = owned != null && owned.Value<bool?>(g) == true; string gg = g;
                    var r = new Rect(rx + 4, ry + 5, gW - 8, rowH - 12);
                    bool can = start != g && !busy;
                    var c = Box(sc.content, r, has ? new Color(.12f, .26f, .16f, .95f) : new Color(.08f, .08f, .1f, .9f), has ? Theme.Good : new Color(1, 1, 1, .18f));
                    Txt(c.transform, new Rect(0, 0, r.width, r.height), has ? "보유" : "미보유", 11, has ? Theme.Good : Theme.Muted, TextAlignmentOptions.Center);
                    if (start == g) c.color = new Color(c.color.r, c.color.g, c.color.b, .5f);
                    if (can) HotAdd("tog:" + uid + ":" + g, r, () => _ = Toggle(uid, gg), sc);
                    rx += gW;
                }
                Txt(sc.content, new Rect(rx, ry, restW, rowH - 2), CountMap(u["collection"] as JObject) + "장", 12, Theme.Ink2, TextAlignmentOptions.Center); rx += restW;
                long xp = u["xp"] != null && u["xp"].Type == JTokenType.Integer ? (long)u["xp"] : 0;
                Txt(sc.content, new Rect(rx, ry, restW, rowH - 2), "Lv " + JournalData.LevelOf(xp), 12, Theme.Ink2, TextAlignmentOptions.Center); rx += restW;
                var st = u["stats"] as JObject;
                Txt(sc.content, new Rect(rx, ry, restW, rowH - 2), (st?.Value<int?>("w") ?? 0) + "승 " + (st?.Value<int?>("l") ?? 0) + "패", 12, Theme.Ink2, TextAlignmentOptions.Center); rx += restW;
                Btn(sc.content, new Rect(rx + 4, ry + 4, 122, rowH - 10), "모든 카드 지급", false, !busy, "all:" + uid, () => _ = GrantAll(uid), sc, 12);
            }
            Txt(page, new Rect(x, b.yMax - 38, b.width - 40, 30), Net != null && Net.Token != null ? "서버에 등록된 모든 모험가입니다. 지급 · 회수는 서버에 바로 반영됩니다." : "서버에 연결되어 있지 않습니다.", 12, Theme.Muted);
        }
        static int CountMap(JObject m) { int n = 0; if (m != null) foreach (var p in m.Properties()) if (p.Value.Type == JTokenType.Integer) n += (int)p.Value; return n; }

        async Task Toggle(string uid, string g)
        {
            var u = Users.FirstOrDefault(x => (string)x["id"] == uid); if (u == null || Net == null || busy) return;
            bool has = (u["owned"] as JObject)?.Value<bool?>(g) == true;
            busy = true; JToken r;
            try { r = await Net.RunFor(uid, has ? "revokeGroup" : "grantGroup", g); } finally { busy = false; }
            if (r is JObject o && o.Value<bool?>("ok") == false) { Toast?.Invoke((string)o["msg"] ?? "바꾸지 못했습니다."); Draw(); return; }
            Toast?.Invoke(uid + ": " + D.T.GROUPS[g].name + " 덱 " + (has ? "회수" : "지급"));
            Draw(); Act?.Invoke("changed");
        }
        async Task GrantAll(string uid)
        {
            if (Net == null || busy) return;
            busy = true; JToken r;
            try { r = await Net.RunFor(uid, "grantAllCards"); } finally { busy = false; }
            if (r is JObject o && o.Value<bool?>("ok") == false) { Toast?.Invoke((string)o["msg"] ?? "지급하지 못했습니다."); Draw(); return; }
            Toast?.Invoke(uid + ": 보유 단체의 모든 카드를 " + D.RULES.maxCopies + "장씩 지급");
            Draw(); Act?.Invoke("changed");
        }

        // ── 공지 ──
        void Say(string t, string cls) { NoticeState = t; nCls = cls; if (Open && Tab == "notice") DrawNoticeState(); }
        TMP_Text stateT;
        void DrawNoticeState() { if (stateT != null) { stateT.text = NoticeState; stateT.color = nCls == "warn" ? Theme.Warn : nCls == "bad" ? Theme.Bad : nCls == "good" ? Theme.Good : Theme.Muted; } }

        public async Task LoadNotices()
        {
            if (Net == null) { Say("서버에 연결되어 있지 않습니다.", "bad"); return; }
            Say("불러오는 중…", "muted");
            var r = await Net.Req("POST", "/api/lobby", new JObject { ["a"] = "notices" });
            if (!r.ok || !(r.j?["list"] is JArray l)) { Say(r.msg ?? "공지를 받지 못했습니다.", "bad"); return; }
            Rows = l.OfType<JObject>().Select(x => (string)x["text"] ?? "").ToList(); nLoaded = true;
            Draw();
            Say(Rows.Count > 0 ? "저장된 공지 " + Rows.Count + "개" : "저장된 공지가 없습니다.", "muted");
        }

        void DrawNotice(Rect b)
        {
            float x = b.x + 20, y = b.y + 14;
            Txt(page, new Rect(x, y, b.width - 40, 30), "공지  <size=62%><color=#8a8577>대기실 채팅창 위 · 대전 화면에 뜹니다 · 여러 개면 돌아가며 · 한 공지에 여러 줄(4줄 · " + NoticeLen + "자까지) · " + NoticeMax + "개까지</color></size>", 20, Theme.GoldHi);
            y += 44;
            if (Net == null || Net.Token == null)
            {
                Txt(page, new Rect(x, y + 20, b.width - 40, 60), "공지는 서버(ETHERION 서버)로 연 게임에서 씁니다. 지금은 서버에 연결되어 있지 않습니다.", 15, Theme.Muted, TextAlignmentOptions.Center, true);
                return;
            }
            float tw = Mathf.Min(820, b.width - 40 - 40 - 170);
            for (int i = 0; i < Rows.Count && i < NoticeMax; i++)
            {
                float ry = y + i * 54; int k = i;
                Txt(page, new Rect(x, ry, 30, 46), (i + 1).ToString(), 16, Theme.Gold, TextAlignmentOptions.Center);
                var t = nBoxes[i]; t.Show(true); t.Place(new Rect(x + 36, ry, tw, 46)); if (t.Value != Rows[i]) t.field.SetTextWithoutNotify(Rows[i]);
                float bx = x + 36 + tw + 10;
                Btn(page, new Rect(bx, ry + 6, 44, 34), "▲", false, i > 0, "up:" + i, () => Move(k, k - 1), null, 13);
                Btn(page, new Rect(bx + 50, ry + 6, 44, 34), "▼", false, i < Rows.Count - 1, "dn:" + i, () => Move(k, k + 1), null, 13);
                Btn(page, new Rect(bx + 100, ry + 6, 60, 34), "빼기", false, true, "del:" + i, () => { Rows.RemoveAt(k); Say("저장하지 않은 변경이 있습니다.", "warn"); Draw(); }, null, 13);
            }
            if (Rows.Count == 0) Txt(page, new Rect(x, y, b.width - 40, 30), "공지가 없습니다. \"+ 공지 더하기\"를 누르세요.", 14, Theme.Muted);
            y += Mathf.Max(1, Rows.Count) * 54 + 6;
            Btn(page, new Rect(x, y, 150, 36), "+ 공지 더하기", false, Rows.Count < NoticeMax, "add", () => { if (Rows.Count >= NoticeMax) return; Rows.Add(""); Draw(); nBoxes[Rows.Count - 1].Focus(); }, null, 14);
            Btn(page, new Rect(x + 160, y, 110, 36), "저장", true, !busy, "save", () => _ = SaveNotices(), null, 14);
            stateT = Txt(page, new Rect(x + 284, y, 500, 36), "", 13, Theme.Muted); DrawNoticeState();
            y += 52;
            // 미리 보기(저장 전 글) — 대기실 채팅창 머리의 공지 상자와 같은 모양
            var txt = Rows.Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
            Txt(page, new Rect(x, y, 300, 24), "미리 보기", 15, Theme.GoldHi); y += 28;
            float ph = Mathf.Max(60, Mathf.Min(b.yMax - y - 12, 40 + txt.Count * 22));
            var pv = Box(page, new Rect(x, y, Mathf.Min(720, b.width - 40), ph), new Color(.12f, .09f, .04f, .9f), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .6f));
            string body = txt.Count == 0 ? "<color=#8a8577>공지가 없으면 대기실 · 대전 화면에 공지 상자가 나오지 않습니다.</color>"
                : "<color=#f0b44c><b>공지</b></color>  " + string.Join("\n<color=#8a8577>·</color>  ", txt.Select(Esc));
            Txt(pv.transform, new Rect(14, 8, Mathf.Min(720, b.width - 40) - 28, ph - 16), body, 13, Theme.Ink, TextAlignmentOptions.TopLeft, true);
        }

        void Move(int i, int j)
        {
            if (j < 0 || j >= Rows.Count) return;
            var t = Rows[i]; Rows[i] = Rows[j]; Rows[j] = t;
            Say("저장하지 않은 변경이 있습니다.", "warn"); Draw();
        }

        public async Task SaveNotices()
        {
            if (Net == null || busy) return;
            busy = true; Say("저장하는 중…", "muted"); Draw();
            NetResult r;
            try { r = await Net.Req("POST", "/api/lobby", new JObject { ["a"] = "setNotices", ["list"] = new JArray(Rows.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray()) }); }
            finally { busy = false; }
            if (!r.ok || r.j == null || r.j.Value<bool?>("ok") == false) { Draw(); Say(r.msg ?? (string)r.j?["msg"] ?? "저장하지 못했습니다.", "bad"); return; }
            Rows = (r.j["list"] as JArray ?? new JArray()).OfType<JObject>().Select(x => (string)x["text"] ?? "").ToList();
            Draw();
            Say("저장했습니다 · 공지 " + Rows.Count + "개", "good"); Toast?.Invoke("공지를 저장했습니다.");
        }

        // ── 누르기 ──
        Scroller ScrollerAt(Vector2 p) { foreach (var s in (WinOpen ? winScr : scr)) if (s.clip.Contains(p)) return s; return null; }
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
            var l = WinOpen ? winHots : hots;
            for (int i = l.Count - 1; i >= 0; i--) if (In(l[i], p)) { l[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null) return false;
            if (WinOpen && kbd.escapeKey.wasPressedThisFrame) { ZoomId = null; Draw(); return true; }
            return false;
        }

        // 시험 · 그림 찍기
        public List<string> HotKeys { get { return (WinOpen ? winHots : hots).Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public bool Press(string key)
        {
            var h = (WinOpen ? winHots : hots).LastOrDefault(x => x.key == key); if (h == null) return false;
            var at = h.s == null ? h.r.center : new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll);
            Tap(at); return true;
        }
        public void FillNotice(int i, string v) { nBoxes[i].Value = v; }
        public string PageText { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
