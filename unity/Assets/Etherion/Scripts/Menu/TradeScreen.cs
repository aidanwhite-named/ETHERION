using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 7: 린데어 교역소(js/trade-ui.js showTrade · PC 배치) — 위 띠(TopBar) 아래
    //   왼쪽 = 교역소 명판 · 탭(거래 게시판 · 내 거래 · 실시간 거래 · 소식) · [거래 올리기] · 맡겨 둔 것(또는 거래 못 하는 까닭) · 안내,
    //   오른쪽 = 고른 탭. 거래 칸을 누르면 거래 창(내놓은 것 ⇄ 원하는 것 · 참여 목록 · 참여/거두기/성사/내리기),
    //   [거래 올리기] · [참여하기]는 거래 꾸리기 창(방식 · 기한 · 한마디 · 내놓을 것 ⇄ 받고 싶은 것 · 카드 고르기 · 조각).
    //   모든 거래는 서버(/api/trade의 TradeLocal)가 맡고 정산한다 — 기기는 보여 주고 미리 검사할 뿐. 실시간 거래는 TradeLive(서버 중계).
    //   화면은 그릴 때마다 조각을 새로 만들고(거래는 많지 않다), 누를 자리(Hot)를 함께 적어 둔다. 글 칸(TextBox)만 오래 산다.
    public sealed class TradeScreen
    {
        const float SideW = 300;
        readonly GameData D;
        readonly RectTransform root, side, page, win, inputs;
        readonly Image bg;
        readonly TextBox boardQ, noteBox, shGive, shWant, qGive, qWant, liveCode, liveSh, liveQ;
        readonly Dictionary<TextBox, string> seen = new Dictionary<TextBox, string>();
        public readonly TradeLive Live;

        sealed class Scroller { public string key; public Rect clip; public RectTransform content; public float scroll, height; public void Clamp() { scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, height - clip.height)); content.anchoredPosition = new Vector2(0, scroll); } }
        sealed class Hot { public string key; public Rect r; public Scroller s; public Action a; }
        readonly List<Hot> sideHots = new List<Hot>(), pageHots = new List<Hot>(), winHots = new List<Hot>();
        readonly List<Scroller> pageScr = new List<Scroller>(), winScr = new List<Scroller>();
        readonly Dictionary<string, float> keepScroll = new Dictionary<string, float>();
        readonly List<(TMP_Text t, double ends)> timers = new List<(TMP_Text, double)>();
        List<Hot> cur; List<Scroller> curScr;

        public sealed class Pick { public string type = "all", grade = ""; public int lim = 60; }
        public sealed class Comp
        {
            public string mode = "new", kind = "offer"; public int minutes; public bool open;
            public JObject give = TA.Blank(), want = TA.Blank(), L;
            public readonly Dictionary<string, int> lockCards = new Dictionary<string, int>();
            public readonly Pick pg = new Pick(), pw = new Pick();
        }

        Vector2 canvas; Rect mainR, winR;
        public Net Net;
        public JObject Me;
        public Action<string> Toast;
        public Action<string> Act;                              // "changed"(me가 바뀜 — 위 띠) · "lobby"
        public Action<string, string, string, Action> Confirm;  // 머리 · 글 · 예 단추 · 예
        public string Tab = "board";
        public string FKind = "", FGrade = "", FSort = "end";
        public JArray Board = new JArray(), MineOpen = new JArray(), MineClosed = new JArray(), Notices = new JArray();
        public JObject Held = TA.Blank();
        public long ServerOff;
        public string WinKind;          // null · "detail" · "compose"
        public JObject Detail;          // 거래 창의 거래(view)
        public Comp C;                  // 거래 꾸리기 창
        public readonly Pick LivePick = new Pick();
        bool busy; Task loadTask;
        float reloadIn, tickIn, readIn = -1;
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;

        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool WinOpen { get { return WinKind != null; } }
        public bool Dragging { get { return downIn && moved; } }
        public bool Typing { get { return Open && new[] { boardQ, noteBox, shGive, shWant, qGive, qWant, liveCode, liveSh, liveQ }.Any(t => t.Visible && t.Focused); } }
        public int Unread { get { return Notices.Count(n => n.Value<bool?>("read") != true); } }
        TradeData TD { get { return new TradeData(D, Me); } }
        ShopMeta.Trade T { get { return ShopMeta.Shared.trade; } }
        double Now { get { return ShopData.NowMs + ServerOff; } }

        public TradeScreen(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "Trade"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("shop/shop_lindear"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .76f)); Gfx.Fill(shade.rectTransform);
            side = Gfx.Fill(Gfx.Node(root, "Side"));
            page = Gfx.Fill(Gfx.Node(root, "Page"));
            win = Gfx.Fill(Gfx.Node(root, "Win"));
            inputs = Gfx.Fill(Gfx.Node(root, "Inputs"));
            boardQ = new TextBox(inputs, "BoardQ", "", "카드 이름 · 모험가 찾기", false, 40);
            noteBox = new TextBox(inputs, "Note", "", "예: 비술 덱 짜는 중, 레어 마법 구해요", false, 60);
            shGive = new TextBox(inputs, "ShGive", "", "0", false, 7); shWant = new TextBox(inputs, "ShWant", "", "0", false, 7);
            qGive = new TextBox(inputs, "QGive", "", "내 카드 찾기", false, 30); qWant = new TextBox(inputs, "QWant", "", "모든 카드에서 찾기", false, 30);
            liveCode = new TextBox(inputs, "LiveCode", "", "ABCDE", false, 5); liveSh = new TextBox(inputs, "LiveSh", "", "0", false, 7); liveQ = new TextBox(inputs, "LiveQ", "", "내 카드 찾기", false, 30);
            foreach (var t in new[] { shGive, shWant, liveSh }) t.field.contentType = TMP_InputField.ContentType.IntegerNumber;
            liveCode.field.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
            foreach (var t in new[] { boardQ, noteBox, shGive, shWant, qGive, qWant, liveCode, liveSh, liveQ }) { seen[t] = ""; t.Show(false); }
            Live = new TradeLive(D) { MeData = () => Me };
            Live.Changed = () => { if (!Open) return; if (Live.Last != null && Net != null) { Me = Net.Me; Act?.Invoke("changed"); } DrawSide(); if (Tab == "live" && !WinOpen) DrawPage(); };
            root.gameObject.SetActive(false);
        }

        // ── 열기 · 닫기 · 불러오기 ──
        public void Show(Vector2 size, JObject me, Net net, string tab = null)
        {
            canvas = size; Me = me; Net = net; Live.Net = net;
            if (tab != null) Tab = tab;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            WinKind = null; Kill(win);
            Layout(); Draw();
            _ = Load();
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; foreach (var t in seen.Keys) t.Show(false); }
        public void Refresh(JObject me) { Me = me; if (Open) { DrawSide(); if (!WinOpen) DrawPage(); } }

        static JObject Res(NetResult r) { return r.ok ? r.j?["result"] as JObject : null; }
        // 게시판 · 내 거래 · 맡긴 것 · 소식을 서버에서 다시 읽는다
        //   읽는 중에 또 부르면 앞의 것을 기다린 뒤 한 번 더 읽는다(올리기 · 성사 뒤의 값을 놓치지 않게)
        public Task Load()
        {
            if (Net == null) return Task.CompletedTask;
            if (loadTask != null && !loadTask.IsCompleted) { var prev = loadTask; return loadTask = Again(prev); }
            return loadTask = LoadNow();
        }
        async Task Again(Task prev) { try { await prev; } catch (Exception) { } await LoadNow(); }
        async Task LoadNow()
        {

            try
            {
                var b = Res(await Net.Trade("board", new JObject()));
                var m = Res(await Net.Trade("mine"));
                var h = Res(await Net.Trade("held"));
                var n = Res(await Net.Trade("notices"));
                if (b != null) { Board = b["list"] as JArray ?? new JArray(); if (b["now"] != null) ServerOff = (long)b["now"] - ShopData.NowMs; }
                if (m != null) { MineOpen = m["open"] as JArray ?? new JArray(); MineClosed = m["closed"] as JArray ?? new JArray(); }
                if (h != null) Held = h["held"] as JObject ?? TA.Blank();
                if (n != null) Notices = n["list"] as JArray ?? new JArray();
                Me = Net.Me;
            }
            finally { }
            reloadIn = 20;
            if (!Open) return;
            DrawSide(); if (!WinOpen) DrawPage();
            if (WinKind == "detail" && Detail != null) await OpenDetail((string)Detail["id"]);
        }
        // 그림 찍기 · 시험: 서버 없이 값 넣기
        public void SetData(JArray board, JArray mineOpen, JArray mineClosed, JObject held, JArray notices, long serverNow)
        {
            Board = board ?? new JArray(); MineOpen = mineOpen ?? new JArray(); MineClosed = mineClosed ?? new JArray(); Held = held ?? TA.Blank(); Notices = notices ?? new JArray();
            ServerOff = serverNow - ShopData.NowMs;
            if (Open) Draw();
        }

        void Layout()
        {
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 10;
            var s = bg.sprite;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            mainR = new Rect(14 + SideW + 12, top, W - 14 - SideW - 12 - 14, H - top - 10);
            float ww = Mathf.Min(1180, W - 60);
            winR = new Rect((W - ww) / 2, TopBar.Height + 8, ww, H - TopBar.Height - 16);
        }

        public void Draw() { if (!Open) return; DrawSide(); DrawPage(); DrawWin(); }

        // ── 그리는 조각 ──
        static void Kill(RectTransform r) { for (int i = r.childCount - 1; i >= 0; i--) { var g = r.GetChild(i).gameObject; if (Application.isPlaying) { g.SetActive(false); UnityEngine.Object.Destroy(g); } else UnityEngine.Object.DestroyImmediate(g); } }
        static string Esc(string s) { return LobbyChat.Plain(s ?? ""); }
        static string Hex(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }
        Color GradeColor(string g) { Color c; return g != null && D.T.GRADES.ContainsKey(g) && ColorUtility.TryParseHtmlString(D.T.GRADES[g].color ?? "", out c) ? c : Theme.Gold; }
        static Color KindColor(string k) { return k == "auction" ? Theme.Ether : k == "live" ? Theme.Good : Theme.Gold; }

        Image Box(Transform p, Rect r, Color c, Color? line = null)
        {
            var i = Gfx.Image(p, "Box", Gfx.Rounded(), c); Gfx.Place(i.rectTransform, r);
            if (line != null) Gfx.Outline(i.rectTransform, line.Value);
            return i;
        }
        TMP_Text Txt(Transform p, Rect r, string text, float size, Color c, TextAlignmentOptions al = TextAlignmentOptions.MidlineLeft, bool wrap = false)
        {
            // 한 줄 글은 넘치면 … — 단, 칸 높이가 줄 높이보다 작으면 TMP가 줄을 통째로 숨기므로 높이를 줄 높이까지 늘린다(가운데 맞춤)
            float need = size * 1.6f; if (!wrap && r.height < need) r = new Rect(r.x, r.y - (need - r.height) / 2, r.width, need);
            var t = Gfx.Text(p, "T", Theme.Body, size, c, al); Gfx.Place(t.rectTransform, r); t.text = text;
            if (wrap) t.textWrappingMode = TextWrappingModes.Normal; else t.overflowMode = TextOverflowModes.Ellipsis;
            return t;
        }
        void HotAdd(string key, Rect r, Action a, Scroller s = null) { cur.Add(new Hot { key = key, r = r, s = s, a = a }); }
        FlatButton Btn(Transform p, Rect r, string text, bool primary, bool enabled, string key, Action a, Scroller s = null, float size = 15)
        {
            var b = new FlatButton(p, "B_" + key, text, size); b.Place(r); b.Enabled = enabled; b.Style(primary);
            if (enabled) HotAdd(key, r, a, s);
            return b;
        }
        float Chip(Transform p, float x, float y, string text, bool on, Color accent, string key, Action a, Scroller s = null, float h = 28, bool enabled = true)
        {
            var c = new FilterChip(p, "C_" + key, 13); float w = c.Want(text); c.Enabled = enabled; c.Place(new Rect(x, y, w, h)); c.Style(on, accent);
            if (enabled) HotAdd(key, new Rect(x, y, w, h), a, s);
            return w;
        }
        TMP_Text Tag(Transform p, float x, float y, string text, Color c)
        {
            var t = Gfx.Text(p, "Tag", Theme.Body, 12, c, TextAlignmentOptions.Center); t.text = text;
            float w = t.GetPreferredValues(text).x + 16;
            var b = Box(p, new Rect(x, y, w, 22), new Color(c.r * .25f, c.g * .22f, c.b * .18f, .95f), new Color(c.r, c.g, c.b, .8f));
            t.transform.SetParent(b.transform, false); Gfx.Fill(t.rectTransform);
            return t;
        }
        TMP_Text Timer(Transform p, Rect r, double ends, float size = 14)
        {
            var t = Txt(p, r, "", size, Theme.Ink, TextAlignmentOptions.MidlineRight);
            timers.Add((t, ends)); SetTimer(t, ends);
            return t;
        }
        void SetTimer(TMP_Text t, double ends) { double ms = ends - Now; t.text = ms <= 0 ? "<color=#ef6a5c><b>마감</b></color>" : "<color=" + (ms < 600000 ? "#ef6a5c" : "#f6e2a8") + "><b>" + TradeData.Left(ms) + "</b></color> <size=80%><color=#8a8577>남음</color></size>"; }
        Scroller Scroll(Transform p, string key, Rect clip, float height)
        {
            var node = Gfx.Node(p, "Clip_" + key); Gfx.Place(node, clip); node.gameObject.AddComponent<RectMask2D>();
            var hit = Gfx.Image(node, "Hit", null, new Color(0, 0, 0, 0)); Gfx.Fill(hit.rectTransform);
            var content = Gfx.Node(node, "Content"); Gfx.Place(content, new Rect(0, 0, clip.width, Mathf.Max(height, clip.height)));
            var s = new Scroller { key = key, clip = clip, content = content, height = height };
            float k; if (keepScroll.TryGetValue(key, out k)) s.scroll = k;
            s.Clamp(); curScr.Add(s);
            return s;
        }
        // 카드 한 장(장수 · 빼기 단추 · 꼬리표)
        CardView Card(Transform p, float x, float y, float w, string id, int n = 1, string minusKey = null, Action minus = null, Scroller s = null, string tag = null, float alpha = 1)
        {
            var cv = CardView.Create(p, CardSize.Hand); cv.SetWidth(w);
            var r = new Rect(x, y, w, w * CardView.Ratio); Gfx.Place((RectTransform)cv.transform, r);
            if (D.CARDS.ContainsKey(id)) cv.Bind(CardFace.Of(D, D.CARDS[id]));
            cv.GetComponent<CanvasGroup>().alpha = alpha;
            if (n > 1) { var b = Box(p, new Rect(x + w - 34, y - 6, 38, 22), new Color(.1f, .08f, .04f, .96f), Theme.Gold); var t = Txt(b.transform, new Rect(0, 0, 38, 22), "×" + n, 13, Theme.GoldHi, TextAlignmentOptions.Center); t.fontStyle = FontStyles.Bold; }
            if (tag != null) { var b = Box(p, new Rect(x + 4, y + r.height - 24, w - 8, 20), new Color(.05f, .1f, .14f, .94f), Theme.Ether); Txt(b.transform, new Rect(0, 0, w - 8, 20), tag, 11, Theme.Ink, TextAlignmentOptions.Center); }
            if (minus != null) { var rr = new Rect(x - 6, y - 6, 26, 26); var b = Box(p, rr, new Color(.35f, .1f, .08f, .98f), Theme.Bad); Txt(b.transform, new Rect(0, 0, 26, 26), "−", 18, Color.white, TextAlignmentOptions.Center); HotAdd(minusKey, rr, minus, s); }
            return cv;
        }
        // 꾸러미: 카드들 + 조각 판. 돌려주는 값 = 쓴 폭
        float Assets(Transform p, float x, float y, JToken a, float w, float lead = 0, string none = "없음", float maxW = 9999)
        {
            float x0 = x; var ids = TA.Ids(a);
            for (int i = 0; i < ids.Count; i++)
            {
                float cw = i == 0 && lead > 0 ? lead : w;
                if (x - x0 + cw > maxW) { Txt(p, new Rect(x, y, 60, 30), "+" + (ids.Count - i), 15, Theme.Muted); x += 50; break; }
                Card(p, x, y + (lead > 0 && i > 0 ? (lead - w) * CardView.Ratio : 0), cw, ids[i], TA.Of(a, ids[i])); x += cw + 8;
            }
            if (TA.Shards(a) > 0) { Plate(p, x, y + (ids.Count > 0 ? 6 : 0), TA.Shards(a)); x += 130; }
            if (ids.Count == 0 && TA.Shards(a) == 0) { Txt(p, new Rect(x, y, 260, 30), none, 14, Theme.Muted); x += 200; }
            return x - x0;
        }
        void Plate(Transform p, float x, float y, int shards, string over = null)
        {
            var b = Box(p, new Rect(x, y, 122, 48), new Color(.12f, .09f, .04f, .94f), Theme.Gold);
            if (over != null) Txt(b.transform, new Rect(0, 3, 122, 14), over, 11, Theme.Muted, TextAlignmentOptions.Center);
            Txt(b.transform, new Rect(0, over != null ? 16 : 4, 122, 28), "<b>" + ShopData.Fmt(shards).Replace(" 조각", "") + "</b> <size=70%>조각</size>", 17, Theme.GoldHi, TextAlignmentOptions.Center);
        }

        // ── 왼쪽 ──
        void DrawSide()
        {
            if (!Open) return;
            Kill(side); sideHots.Clear(); cur = sideHots; curScr = pageScr;
            float x = 14, y = TopBar.Height + 10, w = SideW;
            var plate = Box(side, new Rect(x, y, w, 76), new Color(.08f, .07f, .05f, .95f), Theme.Gold);
            var emb = Gfx.Image(plate.transform, "Emb", ArtLib.Ui("emblem/shop_lindear"), Color.white, true); Gfx.Place(emb.rectTransform, new Rect(8, 8, 60, 60));
            Txt(plate.transform, new Rect(76, 8, w - 84, 24), "린데어 교역소", 19, Theme.GoldHi);
            Txt(plate.transform, new Rect(76, 32, w - 84, 16), "Lindear Exchange", 11, Theme.Ink2).font = Theme.Number;
            Txt(plate.transform, new Rect(76, 50, w - 84, 18), "모험가끼리 카드 · 조각 맞바꾸기", 12, Theme.Muted);
            y += 86;
            int mineN = MineOpen.Count;
            var tabs = new[] { ("board", "거래 게시판", "Board", Board.Count.ToString()), ("mine", "내 거래", "My Trades", mineN.ToString()), ("live", "실시간 거래", "Live Trade", Live.State == "open" ? "●" : Live.State == "wait" ? "…" : "0"), ("notices", "소식", "Notices", Unread.ToString()) };
            foreach (var (k, name, en, n) in tabs)
            {
                bool on = Tab == k; var r = new Rect(x, y, w, 50);
                Box(side, r, on ? new Color(.22f, .17f, .08f, .96f) : new Color(.06f, .065f, .1f, .94f), on ? Theme.Gold : Theme.LineGold);
                Txt(side, new Rect(x + 16, y + 6, w - 80, 22), name, 17, on ? Theme.GoldHi : Theme.Ink);
                Txt(side, new Rect(x + 16, y + 28, w - 80, 16), en, 11, Theme.Muted).font = Theme.Number;
                if (n != "0") { var bc = k == "notices" ? Theme.Bad : k == "live" ? Theme.Good : new Color(.4f, .34f, .22f); var b = Box(side, new Rect(x + w - 50, y + 13, 36, 24), bc); Txt(b.transform, new Rect(0, 0, 36, 24), n, 13, Color.white, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold; }
                string kk = k; HotAdd("tab:" + k, r, () => SetTab(kk));
                y += 56;
            }
            y += 4;
            var block = TD.Block((long)Now);
            Btn(side, new Rect(x, y, w, 46), "↔  거래 올리기", true, block == null, "new", () => OpenCompose("new", null), null, 17);
            y += 56;
            if (block != null) { var t = Txt(side, new Rect(x + 4, y, w - 8, 110), block, 13, new Color(.94f, .62f, .5f), TextAlignmentOptions.TopLeft, true); y += t.GetPreferredValues(block, w - 8, 0).y + 12; }
            else
            {
                var hb = Box(side, new Rect(x, y, w, 86), new Color(.05f, .055f, .085f, .92f), Theme.LineGold);
                Txt(hb.transform, new Rect(12, 6, w - 24, 16), "맡겨 둔 것", 12, Theme.Gold);
                Txt(hb.transform, new Rect(12, 24, w - 24, 22), "<b>카드 " + TA.N(Held) + "장 · " + ShopData.Fmt(TA.Shards(Held)) + "</b>", 16, Theme.Ink);
                var names = string.Join(" · ", TA.Ids(Held).Select(id => (D.CARDS.ContainsKey(id) ? D.CARDS[id].name : id) + (TA.Of(Held, id) > 1 ? " ×" + TA.Of(Held, id) : "")));
                Txt(hb.transform, new Rect(12, 48, w - 24, 34), names, 12, Theme.Muted, TextAlignmentOptions.TopLeft, true);
                y += 96;
            }
            Txt(side, new Rect(x + 4, y, w - 8, 120), "덱 조정실에 저장한 덱 · 초안에 든 장수는 걸 수 없습니다. 거래 게시판은 <b>이 서버의 모든 모험가</b>와 함께 씁니다. 실시간 거래는 <b>방 코드로 이은 친구와</b> 합니다(Unity판끼리).", 12, Theme.Muted, TextAlignmentOptions.TopLeft, true);
        }

        public void SetTab(string k)
        {
            if (Tab != k) { keepScroll.Remove("page"); }
            Tab = k; Sfx.Play("ui_click", .5f);
            if (k == "notices" && Unread > 0) readIn = 1.5f;
            DrawSide(); DrawPage();
            if (k != "live") _ = Load();
        }

        // ── 오른쪽 ──
        void Head(string eyebrow, string title, string sub = null)
        {
            var e = Txt(page, new Rect(mainR.x + 18, mainR.y + 10, mainR.width - 400, 16), eyebrow, 12, Theme.Gold); e.font = Theme.Number; e.characterSpacing = 3;
            Txt(page, new Rect(mainR.x + 18, mainR.y + 28, mainR.width - 400, 36), title + (sub != null ? "  <size=60%><color=#8a8577>" + sub + "</color></size>" : ""), 26, Theme.GoldHi);
        }
        void Wallet()
        {
            bool admin = Me != null && Me.Value<bool?>("admin") == true;
            var b = Box(page, new Rect(mainR.xMax - 18 - 250, mainR.y + 14, 250, 44), new Color(.12f, .09f, .04f, .94f), Theme.Gold);
            Txt(b.transform, new Rect(14, 0, 222, 44), "<size=75%><color=#b9b2a0>환석 조각</color></size>   <b>" + (admin ? "∞" : TD.Gold.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)) + "</b>", 16, Theme.GoldHi, TextAlignmentOptions.MidlineRight);
        }

        void DrawPage()
        {
            if (!Open) return;
            foreach (var s in pageScr) keepScroll[s.key] = s.scroll;
            Kill(page); pageHots.Clear(); pageScr.Clear(); timers.RemoveAll(t => t.t == null || !t.t);
            cur = pageHots; curScr = pageScr;
            foreach (var t in new[] { boardQ, liveCode, liveSh, liveQ }) t.Show(false);
            Box(page, mainR, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            if (Tab == "board") DrawBoard();
            else if (Tab == "mine") DrawMine();
            else if (Tab == "live") DrawLive();
            else DrawNotices();
            inputs.SetAsLastSibling();
        }

        // 거래 게시판
        public List<JObject> BoardList()
        {
            var q = (boardQ.Value ?? "").Trim().ToLowerInvariant();
            var list = Board.OfType<JObject>().Where(L => (FKind == "" || (string)L["kind"] == FKind) && (FGrade == "" || (string)L["top"] == FGrade || TA.TopGrade(D, L["give"]) == FGrade && L["top"] == null)
                && (q == "" || ((string)L["owner"] ?? "").ToLowerInvariant().Contains(q) || ((string)L["note"] ?? "").ToLowerInvariant().Contains(q)
                    || TA.Ids(L["give"]).Concat(TA.Ids(L["want"])).Any(id => D.CARDS.ContainsKey(id) && D.CARDS[id].name.ToLowerInvariant().Contains(q)))).ToList();
            if (FSort == "new") list = list.OrderByDescending(L => (double)L["created"]).ToList();
            else if (FSort == "hot") list = list.OrderByDescending(L => (int?)L["open"] ?? 0).ThenBy(L => (double)L["ends"]).ToList();
            else list = list.OrderBy(L => (double)L["ends"]).ToList();
            return list;
        }
        void DrawBoard()
        {
            Head("LINDEAR EXCHANGE · BOARD", "거래 게시판"); Wallet();
            float x0 = mainR.x + 18, y = mainR.y + 72, x;
            Txt(page, new Rect(x0, y, 40, 28), "방식", 13, Theme.Muted); x = x0 + 44;
            foreach (var (k, l) in new[] { ("", "모두"), ("offer", "교환 제안"), ("auction", "경매") }) { string kk = k; x += Chip(page, x, y, l, FKind == k, Theme.Gold, "fk:" + k, () => { FKind = kk; DrawPage(); }) + 5; }
            x += 20; Txt(page, new Rect(x, y, 40, 28), "정렬", 13, Theme.Muted); x += 44;
            foreach (var (k, l) in new[] { ("end", "마감 임박"), ("new", "새로 올라온"), ("hot", "참여 많은") }) { string kk = k; x += Chip(page, x, y, l, FSort == k, Theme.Gold, "fs:" + k, () => { FSort = kk; DrawPage(); }) + 5; }
            boardQ.Place(new Rect(mainR.xMax - 18 - 280, y - 2, 280, 32)); boardQ.Show(!WinOpen);
            y += 34; Txt(page, new Rect(x0, y, 40, 28), "등급", 13, Theme.Muted); x = x0 + 44;
            x += Chip(page, x, y, "모든 등급", FGrade == "", Theme.Gold, "fg:", () => { FGrade = ""; DrawPage(); }) + 5;
            foreach (var kv in D.T.GRADES) { string g = kv.Key; x += Chip(page, x, y, "<color=" + (kv.Value.color ?? "#ece6d6") + ">●</color> " + kv.Value.name, FGrade == g, GradeColor(g), "fg:" + g, () => { FGrade = g; DrawPage(); }) + 4; }
            y += 34;
            Txt(page, new Rect(x0, y, mainR.width - 36, 22), "거래 칸을 누르면 거래 창이 열립니다. <b>왼쪽 = 올린 사람이 주는 것</b>, <b>오른쪽 = 대신 원하는 것</b>(경매는 지금 입찰가)입니다.", 13, Theme.Ink2);
            y += 28;
            var list = BoardList();
            var clip = new Rect(mainR.x + 10, y, mainR.width - 20, mainR.yMax - y - 8);
            int cols = clip.width > 1100 ? 2 : 1; float gap = 12, tw = (clip.width - 8 - gap * (cols - 1)) / cols, th = 236;
            var s = Scroll(page, "page", clip, ((list.Count + cols - 1) / cols) * (th + gap));
            if (list.Count == 0)
            {
                Txt(s.content, new Rect(0, 40, clip.width, 30), Board.Count > 0 ? "조건에 맞는 거래가 없습니다." : "아직 올라온 거래가 없습니다.", 18, Theme.Ink, TextAlignmentOptions.Center);
                Txt(s.content, new Rect(40, 76, clip.width - 80, 50), "왼쪽 <b>거래 올리기</b>로 내 카드를 걸고 원하는 카드나 조각을 적어 보세요. 다른 모험가는 이 게시판에서 참여합니다.", 14, Theme.Muted, TextAlignmentOptions.Top, true);
            }
            for (int i = 0; i < list.Count; i++) Tile(s, list[i], 4 + (i % cols) * (tw + gap), (i / cols) * (th + gap), tw, th);
        }
        void Tile(Scroller s, JObject L, float x, float y, float w, float h)
        {
            var p = s.content; string kind = (string)L["kind"]; bool mine = L.Value<bool?>("mine") == true, joined = L["myOffer"] != null && L["myOffer"].Type == JTokenType.Object;
            var gc = GradeColor((string)L["top"] ?? TA.TopGrade(D, L["give"]));
            Box(p, new Rect(x, y, w, h), new Color(.06f, .065f, .1f, .95f), mine ? Theme.Gold : joined ? Theme.Good : new Color(gc.r, gc.g, gc.b, .7f));
            float tx = x + 12 + Tag(p, x + 12, y + 10, TradeData.KindName(kind), KindColor(kind)).GetPreferredValues().x + 24;
            Timer(p, new Rect(x + w - 330, y + 8, 190, 26), (double)L["ends"]);
            Txt(p, new Rect(x + w - 136, y + 8, 124, 26), mine ? "<b>내 거래</b>" : Esc((string)L["owner"]), 14, mine ? Theme.GoldHi : Theme.Ink, TextAlignmentOptions.MidlineRight);
            float by = y + 40, half = (w - 60) / 2;
            Txt(p, new Rect(x + 12, by, half, 16), mine ? "내가 주는 것" : "주는 것", 11, Theme.Gold);
            Assets(p, x + 12, by + 20, L["give"], 64, 104, "없음", half);
            Txt(p, new Rect(x + 12 + half, by + 50, 36, 40), "↔", 26, Theme.Gold, TextAlignmentOptions.Center);
            float wx = x + 48 + half;
            if (kind == "auction")
            {
                bool best = L["best"] != null && L["best"].Type == JTokenType.Object;
                Txt(p, new Rect(wx, by, half, 16), best ? "최고 입찰" : "시작가", 11, Theme.Gold);
                Plate(p, wx, by + 20, best ? TA.Shards(L["best"]) : TA.Shards(L["want"]));
                Txt(p, new Rect(wx, by + 74, half, 18), best ? Esc((string)L["best"]["by"]) + " · 입찰 " + ((JArray)L["offers"]).Count + "번" : "아직 입찰 없음", 13, Theme.Ink2);
                if (TA.N(L["want"]) > 0) Txt(p, new Rect(wx, by + 96, half, 40), "꼭 함께: " + string.Join(" · ", TA.Ids(L["want"]).Select(id => D.CARDS[id].name)), 12, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            }
            else if (L.Value<bool?>("openWant") == true) { Txt(p, new Rect(wx, by, half, 16), "원하는 것", 11, Theme.Gold); Txt(p, new Rect(wx, by + 24, half, 26), "<b>조건 없이 제안 받기</b>", 15, Theme.Ether); }
            else { Txt(p, new Rect(wx, by, half, 16), "대신 원하는 것", 11, Theme.Gold); Assets(p, wx, by + 20, L["want"], 64, 0, "없음", half); }
            float fy = y + h - 32;
            Gfx.Place(Gfx.Image(p, "Rule", null, Theme.LineGold).rectTransform, new Rect(x + 10, fy - 4, w - 20, 1));
            string note = (string)L["note"];
            Txt(p, new Rect(x + 12, fy, w * .5f, 26), string.IsNullOrEmpty(note) ? "<color=#8a8577>#" + (string)L["id"] + "</color>" : "“" + Esc(note) + "”", 13, Theme.Ink2);
            Txt(p, new Rect(x + w * .5f, fy, w * .5f - 12, 26), (joined ? "<color=#7fd49a><b>참여 중</b></color> · " : "") + "참여 " + ((int?)L["open"] ?? 0) + "   <color=#d9b46a>" + (mine ? "내 거래 보기" : kind == "auction" ? "보고 입찰하기" : "보고 참여하기") + " ›</color>", 13, Theme.Ink, TextAlignmentOptions.MidlineRight);
            string lid = (string)L["id"]; var LL = L;
            HotAdd("tile:" + lid, new Rect(x, y, w, h), () => { Detail = LL; WinKind = "detail"; DrawWin(); _ = OpenDetail(lid); }, s);
        }

        // 내 거래
        void DrawMine()
        {
            Head("LINDEAR EXCHANGE · MY TRADES", "내 거래");
            var clip = new Rect(mainR.x + 10, mainR.y + 72, mainR.width - 20, mainR.height - 80);
            var owned = MineOpen.OfType<JObject>().Where(L => L.Value<bool?>("mine") == true).ToList(); var joined = MineOpen.OfType<JObject>().Where(L => L.Value<bool?>("mine") != true).ToList();
            var closed = MineClosed.OfType<JObject>().ToList();
            float hgt = 3 * 40 + (Math.Max(1, owned.Count) + Math.Max(1, joined.Count) + Math.Max(1, closed.Count)) * 82 + (Live.History.Count > 0 ? 40 + Live.History.Count * 52 : 0) + 20;
            var s = Scroll(page, "page", clip, hgt);
            float y = 0, w = clip.width - 8;
            void Section(string title, string sub, List<JObject> rows, string none)
            {
                Txt(s.content, new Rect(8, y + 8, w, 26), title + "  <size=75%><color=#8a8577>" + sub + "</color></size>", 18, Theme.GoldHi); y += 40;
                if (rows.Count == 0) { Txt(s.content, new Rect(16, y, w, 30), none, 14, Theme.Muted); y += 82; return; }
                foreach (var L in rows) { Row(s, L, 4, y, w); y += 82; }
            }
            Section("올린 거래", owned.Count + " / " + T.maxOpen, owned, "올려 둔 거래가 없습니다.");
            Section("참여한 거래", joined.Count.ToString(), joined, "참여 중인 거래가 없습니다.");
            Section("지난 거래", "최근 " + closed.Count, closed, "아직 끝난 거래가 없습니다.");
            if (Live.History.Count > 0)
            {
                Txt(s.content, new Rect(8, y + 8, w, 26), "이번 접속의 실시간 거래", 18, Theme.GoldHi); y += 40;
                foreach (var x in Live.History)
                {
                    Box(s.content, new Rect(4, y, w, 46), new Color(.06f, .065f, .1f, .92f), Theme.LineGold);
                    Tag(s.content, 14, y + 12, "실시간", Theme.Good);
                    Txt(s.content, new Rect(90, y + 4, w - 100, 22), "<b>내줌 " + Esc(TA.Text(D, x.give)) + " / 받음 " + Esc(TA.Text(D, x.get)) + "</b>", 14, Theme.Ink);
                    Txt(s.content, new Rect(90, y + 24, w - 100, 18), Esc(x.peer) + "님과 · " + TradeData.Ago(x.at, (long)Now), 12, Theme.Muted);
                    y += 52;
                }
            }
        }
        void Row(Scroller s, JObject L, float x, float y, float w)
        {
            var p = s.content; string kind = (string)L["kind"], st = (string)L["state"]; bool mine = L.Value<bool?>("mine") == true;
            Box(p, new Rect(x, y, w, 74), new Color(.06f, .065f, .1f, .92f), Theme.LineGold);
            Tag(p, x + 10, y + 26, TradeData.KindName(kind), KindColor(kind));
            float cx = x + 96; var ids = TA.Ids(L["give"]);
            foreach (var id in ids.Take(3)) { Card(p, cx, y + 6, 44, id, TA.Of(L["give"], id)); cx += 50; }
            if (TA.Shards(L["give"]) > 0) { Txt(p, new Rect(cx, y + 22, 100, 30), "<b>" + ShopData.Fmt(TA.Shards(L["give"])) + "</b>", 14, Theme.GoldHi); cx += 100; }
            cx = Mathf.Max(cx + 10, x + 300);
            Txt(p, new Rect(cx, y + 12, w - (cx - x) - 220, 24), "<b>" + Esc(TA.Text(D, L["give"])) + "</b>", 15, Theme.Ink);
            Txt(p, new Rect(cx, y + 38, w - (cx - x) - 220, 20), (mine ? "내가 올림" : Esc((string)L["owner"]) + "님 거래") + " · #" + (string)L["id"] + (st == "open" ? " · 참여 " + ((int?)L["open"] ?? 0) : ""), 12, Theme.Muted);
            if (st == "open") Timer(p, new Rect(x + w - 200, y + 24, 186, 26), (double)L["ends"], 15);
            else
            {
                string res;
                if (st == "done") { var by = (string)L["result"]?["by"]; bool won = by == TD.Id; res = "<color=#7fd49a><b>성사</b></color> · " + (mine ? Esc(by) + "님과" : won ? "내가 가져감" : Esc(by) + "님이 가져감"); }
                else res = st == "cancelled" ? "<b>내림</b>" : "<color=#ef6a5c><b>닫힘</b></color> · 성사 안 됨";
                Txt(p, new Rect(x + w - 220, y + 14, 206, 24), res, 14, Theme.Ink, TextAlignmentOptions.MidlineRight);
                Txt(p, new Rect(x + w - 220, y + 38, 206, 20), L["closed"] != null && L["closed"].Type != JTokenType.Null ? TradeData.Ago((double)L["closed"], (long)Now) : "", 12, Theme.Muted, TextAlignmentOptions.MidlineRight);
            }
            string lid = (string)L["id"]; var LL = L;
            HotAdd("row:" + lid, new Rect(x, y, w, 74), () => { Detail = LL; WinKind = "detail"; DrawWin(); _ = OpenDetail(lid); }, s);
        }

        // 소식
        void DrawNotices()
        {
            Head("LINDEAR EXCHANGE · NOTICES", "소식");
            if (Unread > 0) Btn(page, new Rect(mainR.xMax - 18 - 130, mainR.y + 18, 130, 38), "모두 읽음", false, true, "readAll", () => _ = ReadAll());
            var clip = new Rect(mainR.x + 10, mainR.y + 72, mainR.width - 20, mainR.height - 80);
            float w = clip.width - 8, y = 0;
            var rows = new List<(JObject n, float h)>();
            var probe = Gfx.Text(page, "Probe", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.TopLeft); probe.textWrappingMode = TextWrappingModes.Normal;
            foreach (var n in Notices.OfType<JObject>()) rows.Add((n, Mathf.Max(54, probe.GetPreferredValues(Esc((string)n["text"]), w - 170, 0).y + 22)));
            probe.gameObject.SetActive(false);
            var s = Scroll(page, "page", clip, rows.Sum(r => r.h + 8) + 10);
            if (rows.Count == 0) Txt(s.content, new Rect(16, 20, w - 32, 50), "아직 소식이 없습니다. 거래가 성사되거나 누가 참여하면 여기 남습니다.", 15, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            var ico = new Dictionary<string, string> { ["done"] = "◆", ["join"] = "+", ["out"] = "←", ["lost"] = "←", ["expired"] = "◇", ["cancel"] = "×" };
            foreach (var (n, h) in rows)
            {
                bool unread = n.Value<bool?>("read") != true; string k = (string)n["kind"] ?? "";
                var c = k == "done" ? Theme.Good : k == "join" ? Theme.Ether : k == "expired" || k == "cancel" ? Theme.Muted : Theme.Warn;
                Box(s.content, new Rect(4, y, w, h), unread ? new Color(.1f, .09f, .06f, .95f) : new Color(.05f, .055f, .085f, .9f), unread ? Theme.Gold : Theme.LineGold);
                Txt(s.content, new Rect(16, y + 8, 36, 36), ico.ContainsKey(k) ? ico[k] : "◆", 22, c, TextAlignmentOptions.Center);
                Txt(s.content, new Rect(64, y + 10, w - 170, h - 16), Esc((string)n["text"]), 15, unread ? Theme.Ink : Theme.Ink2, TextAlignmentOptions.TopLeft, true);
                Txt(s.content, new Rect(w - 100, y + 10, 92, 20), n["at"] != null ? TradeData.Ago((double)n["at"], (long)Now) : "", 12, Theme.Muted, TextAlignmentOptions.TopRight);
                var lid = (string)n["lid"];
                if (!string.IsNullOrEmpty(lid)) HotAdd("notice:" + lid, new Rect(4, y, w, h), () => { WinKind = "detail"; Detail = null; DrawWin(); _ = OpenDetail(lid); }, s);
                y += h + 8;
            }
        }
        public async Task ReadAll()
        {
            readIn = -1;
            foreach (var n in Notices.OfType<JObject>()) n["read"] = true;
            if (Net != null) await Net.Trade("readAll");
            if (Open) { DrawSide(); if (Tab == "notices" && !WinOpen) DrawPage(); }
            Act?.Invoke("changed");
        }

        // ── 실시간 거래 ──
        void DrawLive()
        {
            var L = Live;
            string status = L.State == "open" ? (L.Foe.here ? "이어짐" : "기다리는 중") : L.State == "wait" ? "친구를 기다리는 중" : L.State == "connecting" ? "잇는 중…" : "";
            if (L.State != "open")
            {
                Head("LINDEAR EXCHANGE · LIVE", "실시간 거래", "친구와 한 창에서 바로 맞바꾸기");
                float y = mainR.y + 76, x0 = mainR.x + 18, dw = (mainR.width - 36 - 20) / 2;
                if (!string.IsNullOrEmpty(L.Err)) { Txt(page, new Rect(x0, y, mainR.width - 36, 26), Esc(L.Err), 15, new Color(.94f, .5f, .42f)); y += 32; }
                var d1 = Box(page, new Rect(x0, y, dw, 220), new Color(.06f, .065f, .1f, .94f), Theme.LineGold);
                Txt(d1.transform, new Rect(20, 14, dw - 40, 30), "방 만들기", 21, Theme.GoldHi);
                if (L.State == "wait")
                {
                    Txt(d1.transform, new Rect(20, 50, dw - 40, 22), "친구에게 이 코드를 알려 주세요.", 15, Theme.Ink);
                    var code = Txt(d1.transform, new Rect(20, 78, dw - 40, 60), "<b>" + L.Code + "</b>", 46, Theme.GoldHi, TextAlignmentOptions.Center); code.characterSpacing = 18;
                    Txt(d1.transform, new Rect(20, 140, dw - 40, 20), "친구가 들어오면 거래 창이 열립니다.", 13, Theme.Muted, TextAlignmentOptions.Center);
                    Btn(page, new Rect(x0 + 20, y + 168, 160, 40), "방 닫기", false, true, "live:leave", () => L.Leave());
                }
                else
                {
                    Txt(d1.transform, new Rect(20, 50, dw - 40, 40), "방을 열고 다섯 글자 코드를 친구에게 알려 줍니다.", 15, Theme.Ink, TextAlignmentOptions.TopLeft, true);
                    Btn(page, new Rect(x0 + 20, y + 160, 200, 44), "방 만들기", true, L.State != "connecting" && Net != null, "live:host", () => L.Host());
                }
                float x2 = x0 + dw + 20;
                var d2 = Box(page, new Rect(x2, y, dw, 220), new Color(.06f, .065f, .1f, .94f), Theme.LineGold);
                Txt(d2.transform, new Rect(20, 14, dw - 40, 30), "코드로 들어가기", 21, Theme.GoldHi);
                Txt(d2.transform, new Rect(20, 50, dw - 40, 22), "친구가 알려 준 다섯 글자", 15, Theme.Ink);
                liveCode.Place(new Rect(x2 + 20, y + 90, 200, 44)); liveCode.Show(!WinOpen && L.State != "wait");
                Btn(page, new Rect(x2 + 20, y + 160, 200, 44), "들어가기", true, L.State != "connecting" && L.State != "wait" && Net != null, "live:join", () => L.Join(liveCode.Value));
                y += 240;
                Txt(page, new Rect(x0, y, mainR.width - 36, 110), "1. 양쪽이 거래 창에 카드 · 조각을 놓습니다. 놓은 것은 상대 화면에 바로 보입니다.\n2. 둘 다 <b>확인</b>을 누르면 <b>교환</b> 단추가 열립니다. 어느 쪽이든 놓은 것을 바꾸면 확인이 풀립니다.\n3. 둘 다 <b>교환</b>을 누르면 서버가 두 쪽을 한 번에 맞바꿉니다. 받은 카드는 덱 조정실에 NEW로 나옵니다.", 15, Theme.Ink, TextAlignmentOptions.TopLeft, true);
                y += 116;
                Txt(page, new Rect(x0, y, mainR.width - 36, 50), "Unity판은 서버가 두 기기의 말을 건네 줍니다(서버 중계). 그래서 Unity판끼리만 이어지고, 웹판과는 거래 게시판으로 거래합니다.", 13, Theme.Muted, TextAlignmentOptions.TopLeft, true);
                return;
            }
            Head("LINDEAR EXCHANGE · LIVE", "실시간 거래", "방 " + L.Code + " · " + status);
            Btn(page, new Rect(mainR.xMax - 18 - 170, mainR.y + 18, 170, 38), "거래 방 나가기", false, true, "live:leave", () => L.Leave());
            float yy = mainR.y + 70, xx = mainR.x + 18, W = mainR.width - 36;
            if (!string.IsNullOrEmpty(L.Err)) { Txt(page, new Rect(xx, yy, W, 24), Esc(L.Err), 14, new Color(.94f, .5f, .42f)); yy += 26; }
            if (L.Last != null) { var fb = Box(page, new Rect(xx, yy, W, 30), new Color(.06f, .16f, .1f, .95f), Theme.Good); Txt(fb.transform, new Rect(12, 0, W - 24, 30), "<b>교환 완료</b>  내줌 " + Esc(TA.Text(D, L.Last.give)) + " · 받음 " + Esc(TA.Text(D, L.Last.get)) + (L.Last.over != null && L.Last.over.Count > 0 ? " (최대 장수를 넘은 카드는 " + ShopData.Fmt(L.Last.extra) + "으로)" : ""), 14, Theme.Ink); yy += 36; }
            bool myLock = L.MyLock, foeLock = L.FoeLock, myGo = L.MyGo, foeGo = L.FoeGo, both = myLock && foeLock;
            float sw = (W - 50) / 2, sh = 238;
            void Lamp(Transform p, float x, float y, bool on, string t) { var b = Box(p, new Rect(x, y, 96, 24), on ? new Color(.1f, .3f, .16f, .96f) : new Color(.12f, .12f, .14f, .9f), on ? Theme.Good : Theme.LineGold); Txt(b.transform, new Rect(0, 0, 96, 24), t, 12, on ? Color.white : Theme.Muted, TextAlignmentOptions.Center); }
            var ms = Box(page, new Rect(xx, yy, sw, sh), new Color(.06f, .065f, .1f, .94f), myLock ? Theme.Good : Theme.LineGold);
            Txt(ms.transform, new Rect(14, 8, sw - 240, 26), "나  <size=75%><color=#8a8577>" + Esc(TD.Id) + "</color></size>", 18, Theme.GoldHi);
            Lamp(ms.transform, sw - 214, 10, myLock, myLock ? "확인함" : "확인 전"); if (myGo) Lamp(ms.transform, sw - 112, 10, true, "교환 누름");
            float cx = xx + 14;
            foreach (var id in TA.Ids(L.Me.offer)) { string cid = id; Card(page, cx, yy + 44, 92, id, TA.Of(L.Me.offer, id), "live:minus:" + id, () => { var o = TA.Clean(D, L.Me.offer); TA.Add(o, cid, -1); L.Put(o); }); cx += 100; }
            if (TA.N(L.Me.offer) == 0) Txt(page, new Rect(xx + 14, yy + 60, sw - 28, 60), "아래 내 카드를 누르면 여기 놓입니다.", 14, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            float shy = yy + sh - 46;
            Txt(page, new Rect(xx + 14, shy, 40, 34), "조각", 13, Theme.Muted);
            liveSh.Place(new Rect(xx + 56, shy, 120, 34)); liveSh.Show(!WinOpen); SetBox(liveSh, TA.Shards(L.Me.offer) > 0 ? TA.Shards(L.Me.offer).ToString() : "");
            float bx = xx + 184;
            foreach (var n in new[] { 10, 100, 1000 }) { int nn = n; Btn(page, new Rect(bx, shy, 62, 34), "+" + n, false, true, "live:add:" + n, () => { var o = TA.Clean(D, L.Me.offer); o["shards"] = Math.Min(T.maxShards, TA.Shards(o) + nn); L.Put(o); }, null, 13); bx += 68; }
            Txt(page, new Rect(bx + 6, shy, sw - (bx - xx) - 10, 34), "지갑 " + ShopData.Fmt(TD.Gold), 12, Theme.Muted);
            Txt(page, new Rect(xx + sw, yy + sh / 2 - 20, 50, 40), "↔", 30, Theme.Gold, TextAlignmentOptions.Center);
            float fx = xx + sw + 50;
            var fs = Box(page, new Rect(fx, yy, sw, sh), new Color(.06f, .065f, .1f, .94f), foeLock ? Theme.Good : Theme.LineGold);
            Txt(fs.transform, new Rect(14, 8, sw - 240, 26), Esc(string.IsNullOrEmpty(L.Foe.name) ? "상대" : L.Foe.name), 18, Theme.GoldHi);
            Lamp(fs.transform, sw - 214, 10, foeLock, foeLock ? "확인함" : "확인 전"); if (foeGo) Lamp(fs.transform, sw - 112, 10, true, "교환 누름");
            Assets(page, fx + 14, yy + 44, L.Foe.offer, 92, 0, "상대가 아직 놓지 않았습니다.", sw - 28);
            yy += sh + 10;
            Btn(page, new Rect(xx + W / 2 - 290, yy, 280, 44), myLock ? "확인 풀기" : "확인 (이대로 좋음)", myLock, true, "live:lock", () => L.Lock(!L.MyLock));
            Btn(page, new Rect(xx + W / 2 + 10, yy, 280, 44), myGo ? "상대의 교환을 기다리는 중" : "교환", true, both && !myGo, "live:go", () => L.Go());
            yy += 54;
            Txt(page, new Rect(xx, yy, 300, 24), "내 카드  <size=75%><color=#8a8577>거래에 걸 수 있는 카드</color></size>", 16, Theme.GoldHi);
            float px = xx + 300;
            foreach (var (k, l) in new[] { ("all", "전체"), ("unit", "유닛"), ("spell", "마법"), ("item", "아이템") }) { string kk = k; px += Chip(page, px, yy - 2, l, LivePick.type == k, Theme.Gold, "lt:" + k, () => { LivePick.type = kk; DrawPage(); }) + 5; }
            liveQ.Place(new Rect(mainR.xMax - 18 - 240, yy - 4, 240, 30)); liveQ.Show(!WinOpen);
            yy += 32;
            var list = PickList("live", LivePick, liveQ.Value);
            Grid(page, "livepick", new Rect(mainR.x + 10, yy, mainR.width - 20, mainR.yMax - yy - 8), list, LivePick, 74, c =>
            {
                int r = TD.Tradeable(c.id) - TA.Of(L.Me.offer, c.id);
                return (r > 0, "거래 가능 <b>" + Math.Max(0, r) + "</b>");
            }, id =>
            {
                var o = TA.Clean(D, L.Me.offer);
                if (TA.N(o) >= T.maxCards) { Toast?.Invoke("카드는 " + T.maxCards + "장까지입니다."); return; }
                if (TD.Tradeable(id) - TA.Of(o, id) <= 0) return;
                TA.Add(o, id, 1); L.Put(o);
            }, "live");
        }

        // 카드 고르기 목록(js tradeCompose pick · tlPick)
        public List<CardDef> PickList(string side, Pick P, string q)
        {
            IEnumerable<CardDef> list;
            var col = Me?["collection"] as JObject;
            if (side == "want") list = D.CARD_LIST.Where(c => !c.retired);
            else list = (col == null ? Enumerable.Empty<string>() : col.Properties().Where(p => p.Value.Type == JTokenType.Integer && (int)p.Value > 0).Select(p => p.Name)).Where(id => D.CARDS.ContainsKey(id)).Select(id => D.CARDS[id]);
            if (side == "live") list = list.Where(c => TD.Tradeable(c.id) > 0);
            if (P.type == "unit") list = list.Where(c => c.type == "unit");
            else if (P.type == "spell") list = list.Where(c => c.type != "unit" && c.type != "item");
            else if (P.type == "item") list = list.Where(c => c.type == "item");
            if (P.grade != "") list = list.Where(c => Grades.GradeOf(D, c) == P.grade);
            q = (q ?? "").Trim().ToLowerInvariant();
            if (q != "") list = list.Where(c => c.name.ToLowerInvariant().Contains(q) || (D.T.GROUPS.ContainsKey(c.group) && D.T.GROUPS[c.group].name.Contains(q)));
            var td = TD; var groups = D.Manifest.groups;
            double Rank(CardDef c) { var g = Grades.GradeOf(D, c); return D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g].rank : 0; }
            int CanT(CardDef c) { return side == "give" ? (td.Tradeable(c.id) > 0 ? 0 : 1) : 0; }
            if (side == "live") return list.OrderByDescending(Rank).ThenBy(c => c.lv).ThenBy(c => c.id, StringComparer.Ordinal).ToList();
            return list.OrderBy(CanT).ThenByDescending(Rank).ThenBy(c => { int i = groups.IndexOf(c.group); return i < 0 ? 99 : i; }).ThenBy(c => c.lv).ThenBy(c => c.id, StringComparer.Ordinal).ToList();
        }
        void Grid(Transform p, string key, Rect clip, List<CardDef> list, Pick P, float cw, Func<CardDef, (bool on, string meta)> info, Action<string> tap, string side)
        {
            float gap = 10, tw = cw + gap, th = cw * CardView.Ratio + 26;
            int cols = Mathf.Max(1, (int)((clip.width - 8) / tw));
            var shown = list.Take(P.lim).ToList();
            bool more = list.Count > shown.Count;
            var s = Scroll(p, key, clip, ((shown.Count + cols - 1) / cols) * th + (more ? 50 : 0) + 6);
            if (shown.Count == 0) Txt(s.content, new Rect(10, 10, clip.width - 20, 40), side == "want" ? "찾는 카드가 없습니다." : "거래에 걸 수 있는 카드가 없습니다. 덱에 든 카드는 걸 수 없습니다.", 14, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            for (int i = 0; i < shown.Count; i++)
            {
                var c = shown[i]; var (on, meta) = info(c);
                float x = 4 + (i % cols) * tw, y = 4 + (i / cols) * th;
                Card(s.content, x, y, cw, c.id, 1, null, null, s, null, on ? 1 : .4f);
                Txt(s.content, new Rect(x - 4, y + cw * CardView.Ratio + 2, cw + 8, 18), meta, 10, on ? Theme.Ink2 : Theme.Muted, TextAlignmentOptions.Center);
                string id = c.id;
                if (on) HotAdd("pick:" + side + ":" + id, new Rect(x, y, cw, cw * CardView.Ratio), () => tap(id), s);
            }
            if (more) Btn(s.content, new Rect(clip.width / 2 - 90, ((shown.Count + cols - 1) / cols) * th + 8, 180, 36), (list.Count - shown.Count) + "장 더 보기", false, true, "more:" + side, () => { P.lim += 48; if (side == "live") DrawPage(); else DrawWin(); }, s, 13);
        }
        void SetBox(TextBox t, string v) { if (t.Focused) return; if (t.Value != v) t.Value = v; seen[t] = v; }

        // ── 거래 창 ──
        public async Task OpenDetail(string lid)
        {
            WinKind = "detail";
            if (Net != null)
            {
                var r = await Net.Trade("get", lid); var o = Res(r);
                if (WinKind != "detail") return;
                if (o == null || o.Value<bool?>("ok") == false) { Toast?.Invoke(o?.Value<string>("msg") ?? r.msg ?? "거래를 읽지 못했습니다."); CloseWin(); return; }
                Detail = o["listing"] as JObject; if (o["now"] != null) ServerOff = (long)o["now"] - ShopData.NowMs;
                Me = Net.Me;
            }
            if (Open) DrawWin();
        }
        public void CloseWin() { WinKind = null; Detail = null; C = null; Kill(win); winHots.Clear(); winScr.Clear(); foreach (var t in new[] { noteBox, shGive, shWant, qGive, qWant }) t.Show(false); DrawPage(); }

        void DrawWin()
        {
            foreach (var s in winScr) keepScroll[s.key] = s.scroll;
            Kill(win); winHots.Clear(); winScr.Clear();
            foreach (var t in new[] { noteBox, shGive, shWant, qGive, qWant }) t.Show(false);
            if (!Open || WinKind == null) return;
            foreach (var t in new[] { boardQ, liveCode, liveSh, liveQ }) t.Show(false);
            cur = winHots; curScr = winScr;
            var dim = Gfx.Image(win, "Dim", null, new Color(0, 0, 0, .74f)); Gfx.Fill(dim.rectTransform);
            Box(win, winR, new Color(.055f, .06f, .095f, .985f), Theme.Gold);
            if (WinKind == "detail") DrawDetail(); else DrawCompose();
            inputs.SetAsLastSibling();
        }

        void DrawDetail()
        {
            var L = Detail; float x0 = winR.x + 24, y = winR.y + 16, W = winR.width - 48;
            Btn(win, new Rect(winR.xMax - 62, winR.y + 12, 44, 40), "×", false, true, "d:close", CloseWin, null, 20);
            if (L == null) { Txt(win, new Rect(x0, y + 60, W, 30), "읽는 중…", 18, Theme.Muted, TextAlignmentOptions.Center); return; }
            string kind = (string)L["kind"], st = (string)L["state"]; bool open = st == "open", mine = L.Value<bool?>("mine") == true;
            bool admin = Me != null && Me.Value<bool?>("admin") == true; var block = TD.Block((long)Now);
            float hx = x0 + Tag(win, x0, y + 4, TradeData.KindName(kind), KindColor(kind)).GetPreferredValues().x + 28;
            Txt(win, new Rect(hx, y + 2, 80, 26), "#" + (string)L["id"], 14, Theme.Muted);
            if (open) Timer(win, new Rect(hx + 70, y + 2, 160, 26), (double)L["ends"], 17);
            else Txt(win, new Rect(hx + 70, y + 2, 200, 26), st == "done" ? "<color=#7fd49a>성사됨</color>" : st == "expired" ? "<color=#ef6a5c>성사 안 되고 닫힘</color>" : "내려짐", 16, Theme.Ink);
            Txt(win, new Rect(x0, y + 32, W - 80, 34), mine ? "내가 올린 거래" : Esc((string)L["owner"]) + "님의 거래", 24, Theme.GoldHi);
            if (!string.IsNullOrEmpty((string)L["note"])) Txt(win, new Rect(x0, y + 66, W - 80, 22), "“" + Esc((string)L["note"]) + "”", 14, Theme.Ink2);
            y += 96;
            float half = (W - 60) / 2;
            Txt(win, new Rect(x0, y, half, 22), "내놓은 것  <size=75%><color=#8a8577>교역소가 맡아 둠</color></size>", 16, Theme.Gold);
            Assets(win, x0, y + 28, L["give"], 112, 0, "없음", half);
            Txt(win, new Rect(x0 + half, y + 80, 60, 40), "↔", 30, Theme.Gold, TextAlignmentOptions.Center);
            float wx = x0 + half + 60;
            Txt(win, new Rect(wx, y, half, 22), kind == "auction" ? "경매" : "원하는 것", 16, Theme.Gold);
            if (kind == "auction")
            {
                bool best = L["best"] != null && L["best"].Type == JTokenType.Object;
                Plate(win, wx, y + 30, best ? TA.Shards(L["best"]) : TA.Shards(L["want"]), best ? "최고 입찰" : "시작가");
                if (best) Txt(win, new Rect(wx, y + 82, 160, 18), Esc((string)L["best"]["by"]) + " · " + TradeData.Ago((double)L["best"]["at"], (long)Now), 12, Theme.Ink2);
                if (open) { Plate(win, wx + 140, y + 30, (int?)L["minBid"] ?? 0, "다음 입찰"); Txt(win, new Rect(wx + 140, y + 82, 200, 18), "최고가 + " + Mathf.RoundToInt((float)T.stepRate * 100) + "% (최소 " + T.stepMin + ")", 12, Theme.Muted); }
                if (TA.N(L["want"]) > 0) { Txt(win, new Rect(wx, y + 106, half, 18), "꼭 함께 낼 카드", 12, Theme.Gold); Assets(win, wx, y + 126, new JObject { ["cards"] = TA.Cards(L["want"]), ["shards"] = 0 }, 64, 0, "", half); }
            }
            else if (L.Value<bool?>("openWant") == true) Txt(win, new Rect(wx, y + 30, half, 80), "조건 없이 제안을 받습니다. 올린 사람이 마음에 드는 제안을 골라 성사시킵니다. 기한까지 고르지 않으면 닫힙니다.", 14, Theme.Ink, TextAlignmentOptions.TopLeft, true);
            else
            {
                Assets(win, wx, y + 28, L["want"], 92, 0, "없음", half);
                Txt(win, new Rect(wx, y + 164, half, 44), "이 조건을 <b>모두</b> 채운 참여 중 <b>가장 먼저</b> 들어온 것이 기한에 성사됩니다. 올린 사람은 기한 전에 아무 참여나 골라 바로 성사시킬 수 있습니다.", 12, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            }
            y += 218;
            var offers = (L["offers"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            offers = kind == "auction" ? offers.OrderByDescending(o => TA.Shards(o)).ThenBy(o => (double)o["at"]).ToList() : offers.OrderBy(o => (double)o["at"]).ToList();
            Txt(win, new Rect(x0, y, W, 24), (kind == "auction" ? "입찰" : "참여") + "  <size=75%><color=#8a8577>" + offers.Count + "</color></size>", 17, Theme.GoldHi);
            y += 28;
            float foot = winR.yMax - 64 - (block != null && open && !mine ? 26 : 0);
            var s = Scroll(win, "offers", new Rect(x0 - 4, y, W + 8, foot - y - 6), Math.Max(1, offers.Count) * 82);
            if (offers.Count == 0) Txt(s.content, new Rect(8, 8, W, 26), "아직 " + (kind == "auction" ? "입찰이" : "참여가") + " 없습니다.", 14, Theme.Muted);
            var ost = new Dictionary<string, string> { ["out"] = "밀림", ["withdrawn"] = "거둠", ["won"] = "성사", ["lost"] = "돌려받음" };
            string bestId = L["best"] != null && L["best"].Type == JTokenType.Object ? (string)L["best"]["id"] : null;
            float oy = 0;
            foreach (var o in offers)
            {
                string os = (string)o["state"]; bool oOpen = os == "open", me = (string)o["by"] == TD.Id;
                Box(s.content, new Rect(4, oy, W, 74), os == "won" ? new Color(.07f, .16f, .1f, .95f) : new Color(.06f, .065f, .1f, oOpen ? .95f : .6f), me ? Theme.Gold : Theme.LineGold);
                Txt(s.content, new Rect(16, oy + 12, 150, 24), "<b>" + Esc((string)o["by"]) + "</b>", 15, Theme.Ink);
                Txt(s.content, new Rect(16, oy + 38, 150, 20), TradeData.Ago((double)o["at"], (long)Now), 12, Theme.Muted);
                float cx = 176;
                foreach (var id in TA.Ids(o)) { Card(s.content, cx, oy + 6, 44, id, TA.Of(o, id), null, null, s, null, oOpen ? 1 : .5f); cx += 50; }
                if (TA.Shards(o) > 0) { Txt(s.content, new Rect(cx + 4, oy + 22, 140, 30), "<b>" + ShopData.Fmt(TA.Shards(o)) + "</b>", 16, Theme.GoldHi); cx += 140; }
                string tags = "";
                if (kind == "offer" && L.Value<bool?>("openWant") != true) tags += o.Value<bool?>("meets") == true ? "<color=#7fd49a>조건 충족</color>  " : "<color=#e7b45a>다른 제안</color>  ";
                if (ost.ContainsKey(os)) tags += "<color=#b9b2a0>" + ost[os] + "</color>";
                Txt(s.content, new Rect(W - 380, oy + 24, 170, 26), tags, 13, Theme.Ink, TextAlignmentOptions.MidlineRight);
                if (open && mine && oOpen && (kind == "offer" || bestId == (string)o["id"]))
                {
                    var oo = o;
                    Btn(s.content, new Rect(W - 196, oy + 16, 186, 40), kind == "auction" ? "지금 낙찰" : "이 참여와 성사", true, true, "d:accept:" + (string)o["id"], () => AskAccept(L, oo), s, 14);
                }
                oy += 82;
            }
            if (block != null && open && !mine) Txt(win, new Rect(x0, foot - 2, W, 24), Esc(block), 13, new Color(.94f, .62f, .5f));
            float bx = winR.xMax - 24, by = winR.yMax - 58;
            var btns = new List<(string label, bool primary, string key, Action a)>();
            if (open && !mine && block == null)
            {
                bool myOffer = L["myOffer"] != null && L["myOffer"].Type == JTokenType.Object;
                if (myOffer && kind == "offer") btns.Add(("내 참여 거두기", false, "d:withdraw", () => _ = Do("withdraw", L)));
                bool topMe = kind == "auction" && L["best"] != null && L["best"].Type == JTokenType.Object && (string)L["best"]["by"] == TD.Id;
                if (!topMe) btns.Add((kind == "auction" ? "입찰하기" : myOffer ? "참여 바꾸기" : "참여하기", true, "d:join", () => OpenCompose("offer", L)));
            }
            if (open && mine && !(kind == "auction" && bestId != null)) btns.Add(("거래 내리기", false, "d:cancel", () => AskCancel(L)));
            if (open && admin) btns.Add(("지금 마감 (시험)", false, "d:force", () => _ = Do("forceEnd", L)));
            btns.Insert(0, ("닫기", false, "d:close2", CloseWin));   // 왼쪽부터: 닫기 · 보조 · 주 단추(맨 오른쪽)
            var ordered = btns.OrderBy(b => b.primary ? 1 : 0).ToList();
            float total = ordered.Sum(b => Mathf.Max(130, Measure(b.label) + 40) + 10);
            float bxx = bx - total;
            foreach (var b in ordered) { float w = Mathf.Max(130, Measure(b.label) + 40); Btn(win, new Rect(bxx, by, w, 44), b.label, b.primary, true, b.key, b.a); bxx += w + 10; }
        }
        float Measure(string s) { var t = Gfx.Text(win, "M", Theme.Body, 15, Color.white, TextAlignmentOptions.Center); float w = t.GetPreferredValues(s).x; if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject); else UnityEngine.Object.DestroyImmediate(t.gameObject); return w; }

        void AskAccept(JObject L, JObject o)
        {
            string text = "받음: " + TA.Text(D, TA.Clean(D, o)) + " (" + (string)o["by"] + "님)\n내줌: " + TA.Text(D, L["give"]) + "\n다른 참여는 모두 돌려받습니다. 되돌릴 수 없습니다.";
            if (Confirm == null) { _ = Do("accept", L, (string)o["id"]); return; }
            Confirm("이 참여와 맞바꿀까요?", text, "맞바꾸기", () => _ = Do("accept", L, (string)o["id"]));
        }
        void AskCancel(JObject L)
        {
            int n = (int?)L["open"] ?? 0;
            string text = "맡긴 것을 돌려받습니다: " + TA.Text(D, L["give"]) + (n > 0 ? "\n참여 " + n + "개도 모두 돌려줍니다." : "");
            if (Confirm == null) { _ = Do("cancel", L); return; }
            Confirm("거래를 내릴까요?", text, "내리기", () => _ = Do("cancel", L));
        }
        // 거두기 · 성사 · 내리기 · 지금 마감
        public async Task Do(string fn, JObject L, string oid = null)
        {
            if (busy || Net == null) return;
            busy = true; NetResult r;
            try { r = oid != null ? await Net.Trade(fn, (string)L["id"], oid) : await Net.Trade(fn, (string)L["id"]); }
            finally { busy = false; }
            var o = Res(r);
            if (o == null || o.Value<bool?>("ok") == false) { Toast?.Invoke(o?.Value<string>("msg") ?? r.msg ?? "반영하지 못했습니다."); }
            else
            {
                Toast?.Invoke(fn == "withdraw" ? "참여를 거두고 맡긴 것을 돌려받았습니다." : fn == "accept" ? "거래가 성사되었습니다." : fn == "cancel" ? "거래를 내렸습니다." : "지금 마감했습니다.");
                if (fn == "accept") Sfx.Play((string)L["kind"] == "auction" ? "auction_win" : "trade_done", .7f);
                if (o["listing"] is JObject nl) Detail = nl;
                Me = Net.Me; Act?.Invoke("changed");
            }
            await Load();
            if (Open && WinKind == "detail") DrawWin();
        }

        // ── 거래 꾸리기 창(올리기 · 참여하기) ──
        public void OpenCompose(string mode, JObject L)
        {
            var block = TD.Block((long)Now);
            if (block != null) { Toast?.Invoke(block); return; }
            var c = new Comp { mode = mode, minutes = T.defDur, L = L };
            if (mode == "offer" && L != null)
            {
                foreach (var id in TA.Ids(L["want"])) { int k = Math.Min(TA.Of(L["want"], id), TD.Tradeable(id)); if (k > 0) TA.Add(c.give, id, k); if ((string)L["kind"] == "auction") c.lockCards[id] = TA.Of(L["want"], id); }
                c.give["shards"] = (string)L["kind"] == "auction" ? (int?)L["minBid"] ?? 0 : L.Value<bool?>("openWant") == true ? 0 : TA.Shards(L["want"]);
                if (L["myOffer"] is JObject mo && (string)L["kind"] == "offer") c.give = TA.Clean(D, mo);
            }
            C = c; WinKind = "compose";
            noteBox.Value = ""; seen[noteBox] = ""; qGive.Value = ""; seen[qGive] = ""; qWant.Value = ""; seen[qWant] = "";
            keepScroll.Remove("pick:give"); keepScroll.Remove("pick:want");
            DrawWin();
        }
        public int Room(string side, string id) { return side == "give" ? TD.Tradeable(id) - TA.Of(C.give, id) : CardFns.MaxCopiesOf(D, D.CARDS[id]) - TA.Of(C.want, id); }
        public void PickAdd(string side, string id)
        {
            var a = side == "give" ? C.give : C.want;
            if (Room(side, id) <= 0) return;
            if (TA.N(a) >= T.maxCards) { Toast?.Invoke("한쪽에 카드는 " + T.maxCards + "장까지입니다."); return; }
            TA.Add(a, id, 1); Sfx.Play("ui_click", .4f); DrawWin();
        }
        public void PickRemove(string side, string id)
        {
            var a = side == "give" ? C.give : C.want;
            if (side == "give" && C.lockCards.ContainsKey(id) && TA.Of(a, id) <= C.lockCards[id]) return;
            TA.Add(a, id, -1); DrawWin();
        }
        // 아래 줄 글 · 올릴 수 있나(js tradeCompose sum)
        public (string msg, bool ok) Sum()
        {
            var c = C; string msg; bool ok = true;
            if (c.mode == "new")
            {
                string dn = T.durations.FirstOrDefault(d => d.min == c.minutes).name ?? "";
                msg = "내놓음 <b>" + Esc(TA.Text(D, c.give)) + "</b> ↔ " + (c.kind == "auction" ? "경매 시작가 <b>" + ShopData.Fmt(TA.Shards(c.want)) + "</b>" + (TA.N(c.want) > 0 ? " + 꼭 함께 " + Esc(TA.Text(D, new JObject { ["cards"] = TA.Cards(c.want), ["shards"] = 0 })) : "") : c.open ? "<b>조건 없이 제안 받기</b>" : "원함 <b>" + Esc(TA.Text(D, c.want)) + "</b>") + " · 기한 " + dn;
                if (TA.Empty(c.give)) ok = false;
                if (c.kind == "auction" && (TA.N(c.give) == 0 || TA.Shards(c.want) < T.minStart)) ok = false;
            }
            else
            {
                var L = c.L; bool cond = (string)L["kind"] == "offer" && L.Value<bool?>("openWant") != true;
                msg = "맡김 <b>" + Esc(TA.Text(D, c.give)) + "</b>" + (cond ? (TA.Covers(c.give, L["want"]) ? " · <color=#7fd49a><b>조건 충족</b></color>" : " · <color=#e7b45a><b>다른 제안</b></color>") : "");
                if (TA.Empty(c.give)) ok = false;
                if ((string)L["kind"] == "auction" && TA.Shards(c.give) < ((int?)L["minBid"] ?? 0)) ok = false;
            }
            return (msg, ok);
        }

        void DrawCompose()
        {
            var c = C; bool isNew = c.mode == "new"; var L = c.L;
            float x0 = winR.x + 24, y = winR.y + 14, W = winR.width - 48;
            string k = isNew ? c.kind : (string)L["kind"];
            float hx = x0 + Tag(win, x0, y + 6, isNew ? "거래 올리기" : k == "auction" ? "입찰" : "참여", KindColor(k)).GetPreferredValues().x + 30;
            Txt(win, new Rect(hx, y, W - 200, 34), isNew ? "거래 창" : Esc((string)L["owner"]) + "님의 거래에 " + (k == "auction" ? "입찰" : "참여"), 22, Theme.GoldHi);
            Btn(win, new Rect(winR.xMax - 62, winR.y + 12, 44, 40), "×", false, true, "c:close", CloseWin, null, 20);
            y += 44;
            if (isNew)
            {
                float x = x0;
                Txt(win, new Rect(x, y, 40, 28), "방식", 13, Theme.Muted); x += 42;
                x += Chip(win, x, y, "교환 제안", c.kind == "offer", Theme.Gold, "c:kind:offer", () => { c.kind = "offer"; DrawWin(); }) + 5;
                x += Chip(win, x, y, "경매", c.kind == "auction", Theme.Ether, "c:kind:auction", () => { c.kind = "auction"; c.open = false; DrawWin(); }) + 22;
                Txt(win, new Rect(x, y, 40, 28), "기한", 13, Theme.Muted); x += 42;
                foreach (var (m, n) in T.durations) { int mm = m; x += Chip(win, x, y, n, c.minutes == m, Theme.Gold, "c:min:" + m, () => { c.minutes = mm; DrawWin(); }) + 4; }
                x += 18;
                Txt(win, new Rect(x, y, 50, 28), "한마디", 13, Theme.Muted); x += 52;
                noteBox.Place(new Rect(x, y - 2, winR.xMax - 24 - x, 32)); noteBox.Show(true);
                y += 40;
            }
            else
            {
                Txt(win, new Rect(x0, y, 300, 18), Esc((string)L["owner"]) + "님이 내놓은 것", 12, Theme.Gold);
                Txt(win, new Rect(x0, y + 18, W * .5f, 24), "<b>" + Esc(TA.Text(D, L["give"])) + "</b>", 15, Theme.Ink);
                string cond;
                if (k == "auction") cond = "입찰 조건: 조각 <b>" + ShopData.Fmt((int?)L["minBid"] ?? 0) + "</b> 이상" + (TA.N(L["want"]) > 0 ? " + 꼭 함께: " + Esc(TA.Text(D, new JObject { ["cards"] = TA.Cards(L["want"]), ["shards"] = 0 })) : "") + "\n<size=85%><color=#8a8577>더 높은 입찰이 들어오면 맡긴 것을 바로 돌려받습니다.</color></size>";
                else if (L.Value<bool?>("openWant") == true) cond = "조건 없음 — 무엇이든 제안하세요. 올린 사람이 골라야 성사됩니다.";
                else
                {
                    var parts = TA.Ids(L["want"]).Select(id => { bool has = TA.Of(c.give, id) >= TA.Of(L["want"], id); return (has ? "<color=#7fd49a>◆" : "<color=#ef6a5c>×") + " “" + D.CARDS[id].name + "”" + (TA.Of(L["want"], id) > 1 ? " ×" + TA.Of(L["want"], id) : "") + "</color>"; }).ToList();
                    if (TA.Shards(L["want"]) > 0) parts.Add((TA.Shards(c.give) >= TA.Shards(L["want"]) ? "<color=#7fd49a>◆ " : "<color=#ef6a5c>× ") + ShopData.Fmt(TA.Shards(L["want"])) + "</color>");
                    cond = "원하는 것: " + string.Join("  ", parts) + "\n<size=85%><color=#8a8577>조건과 달라도 제안할 수 있습니다(올린 사람이 골라야 성사).</color></size>";
                }
                Txt(win, new Rect(x0 + W * .5f, y, W * .5f, 46), cond, 14, Theme.Ink, TextAlignmentOptions.TopLeft, true);
                y += 52;
            }
            float footY = winR.yMax - 60;
            if (isNew)
            {
                float sw = (W - 40) / 2;
                Side("give", x0, y, sw, footY - y - 6);
                Txt(win, new Rect(x0 + sw, y + 60, 40, 40), "↔", 28, Theme.Gold, TextAlignmentOptions.Center);
                Side("want", x0 + sw + 40, y, sw, footY - y - 6);
            }
            else Side("give", x0, y, W, footY - y - 6);
            var (msg, ok) = Sum();
            Txt(win, new Rect(x0, footY + 6, W - 360, 44), msg, 14, Theme.Ink, TextAlignmentOptions.MidlineLeft, true);
            Btn(win, new Rect(winR.xMax - 24 - 340, footY + 4, 150, 44), "취소", false, true, "c:cancel", CloseWin);
            Btn(win, new Rect(winR.xMax - 24 - 180, footY + 4, 180, 44), isNew ? "거래 올리기" : k == "auction" ? "입찰하기" : "참여하기", true, ok && !busy, "c:go", () => _ = Go());
        }
        void Side(string side, float x, float y, float w, float h)
        {
            var c = C; bool give = side == "give"; var a = give ? c.give : c.want; var L = c.L;
            Box(win, new Rect(x, y, w, h), new Color(.045f, .05f, .08f, .9f), Theme.LineGold);
            string name = give ? (c.mode == "offer" ? "내가 맡길 것" : "내가 내놓는 것") : c.kind == "auction" ? "꼭 함께 낼 카드 · 시작가" : "받고 싶은 것";
            Txt(win, new Rect(x + 12, y + 6, w - 24, 24), name + "  <size=75%><color=#8a8577>카드 " + TA.N(a) + " / " + T.maxCards + "</color></size>", 16, Theme.GoldHi);
            if (!give && c.kind == "offer")
            {
                var r = new Rect(x + w - 190, y + 6, 180, 24);
                var b = Box(win, new Rect(r.x, r.y + 2, 20, 20), new Color(.035f, .04f, .07f, .94f), Theme.Gold);
                if (c.open) Gfx.Place(Gfx.Image(b.transform, "On", Gfx.Rounded(), Theme.Gold).rectTransform, new Rect(4, 4, 12, 12));
                Txt(win, new Rect(r.x + 26, r.y, 160, 24), "조건 없이 제안 받기", 13, Theme.Ink);
                HotAdd("c:open", r, () => { c.open = !c.open; if (c.open) c.want = TA.Blank(); DrawWin(); });
            }
            // 놓인 카드
            float sy = y + 36, cw = 62, cx = x + 14;
            var ids = TA.Ids(a);
            foreach (var id in ids)
            {
                bool locked = give && c.lockCards.ContainsKey(id) && TA.Of(a, id) <= c.lockCards[id]; string cid = id;
                Card(win, cx, sy, cw, id, TA.Of(a, id), locked ? null : "c:minus:" + side + ":" + id, locked ? (Action)null : () => PickRemove(side, cid), null, give && c.lockCards.ContainsKey(id) ? "꼭 낼 카드" : null);
                cx += cw + 12;
            }
            if (ids.Count == 0)
                Txt(win, new Rect(x + 14, sy + 10, w - 28, 60), !give && c.open ? "조건 없이 제안을 받습니다. 참여한 제안 중 하나를 골라 성사시키세요." : give ? "아래에서 카드를 누르면 여기 들어옵니다. 놓인 카드의 − 로 뺍니다." : c.kind == "auction" ? "입찰자가 꼭 함께 내야 할 카드가 있으면 아래에서 고르세요(없어도 됩니다)." : "받고 싶은 카드를 아래에서 고르세요. 조각만 원해도 됩니다.", 13, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            float ry = sy + cw * CardView.Ratio + 10;
            // 조각
            string shName = !give && c.kind == "auction" ? "시작가" : c.mode == "offer" && (string)L["kind"] == "auction" ? "입찰가" : "조각";
            Txt(win, new Rect(x + 14, ry, 52, 32), shName, 13, Theme.Muted);
            var box = give ? shGive : shWant;
            bool shOn = give || !c.open;
            box.Place(new Rect(x + 68, ry, 110, 32)); box.Show(shOn); SetBox(box, TA.Shards(a) > 0 ? TA.Shards(a).ToString() : "");
            float bx = x + 186;
            if (shOn) foreach (var n in new[] { 10, 100, 1000 }) { int nn = n; Btn(win, new Rect(bx, ry, 58, 32), "+" + n, false, true, "c:add:" + side + ":" + n, () => { a["shards"] = Math.Min(T.maxShards, TA.Shards(a) + nn); DrawWin(); }, null, 13); bx += 64; }
            if (give) Txt(win, new Rect(bx + 4, ry, w - (bx - x) - 10, 32), "지갑 " + ShopData.Fmt(TD.Gold), 12, Theme.Muted);
            ry += 40;
            if (!give && c.open) return;
            // 카드 고르기
            var P = give ? c.pg : c.pw; float px = x + 14;
            foreach (var (k, l) in new[] { ("all", "전체"), ("unit", "유닛"), ("spell", "마법"), ("item", "아이템") }) { string kk = k; px += Chip(win, px, ry, l, P.type == k, Theme.Gold, "c:pt:" + side + ":" + k, () => { P.type = kk; P.lim = 60; DrawWin(); }, null, 26) + 4; }
            string gl = P.grade == "" ? "모든 등급" : D.T.GRADES[P.grade].name;
            px += Chip(win, px, ry, "등급: " + gl, P.grade != "", GradeColor(P.grade == "" ? null : P.grade), "c:pg:" + side, () => { var gs = new List<string> { "" }; foreach (var kv in D.T.GRADES) gs.Add(kv.Key); P.grade = gs[(gs.IndexOf(P.grade) + 1) % gs.Count]; P.lim = 60; DrawWin(); }, null, 26) + 6;
            var q = give ? qGive : qWant;
            q.Place(new Rect(px, ry - 2, Mathf.Max(120, x + w - 14 - px), 30)); q.Show(true);
            ry += 34;
            var list = PickList(side, P, q.Value);
            var td = TD;
            Grid(win, "pick:" + side, new Rect(x + 6, ry, w - 12, y + h - ry - 6), list, P, 66, cd =>
            {
                int r = Room(side, cd.id); int have = td.Have(cd.id);
                string meta = give ? (td.Tradeable(cd.id) > 0 ? "거래 가능 <b>" + Math.Max(0, r) + "</b>/" + have : "덱에 " + td.InDeck(cd.id) + " · 못 검") : "보유 " + have;
                return (r > 0, meta);
            }, id => PickAdd(side, id), side);
        }
        // 올리기 · 참여하기
        public async Task<bool> Go()
        {
            var c = C; if (c == null || busy) return false;
            var (_, ok) = Sum(); if (!ok) return false;
            var e = TD.EscrowCheck(c.give, (long)Now); if (e != null) { Toast?.Invoke(e); return false; }
            if (Net == null) return false;
            busy = true; NetResult r;
            try
            {
                if (c.mode == "new") r = await Net.Trade("create", new JObject { ["kind"] = c.kind, ["give"] = TA.Clean(D, c.give), ["want"] = c.open ? TA.Blank() : TA.Clean(D, c.want), ["minutes"] = c.minutes, ["note"] = (noteBox.Value ?? "").Trim(), ["open"] = c.open });
                else r = await Net.Trade("offer", (string)c.L["id"], TA.Clean(D, c.give));
            }
            finally { busy = false; }
            var o = Res(r);
            if (o == null || o.Value<bool?>("ok") == false) { Toast?.Invoke(o?.Value<string>("msg") ?? r.msg ?? "반영하지 못했습니다."); if (Open && WinKind == "compose") DrawWin(); return false; }
            Sfx.Play("trade_done", .5f);
            Toast?.Invoke(c.mode == "new" ? "거래를 올렸습니다. 내놓은 것은 교역소가 맡아 둡니다." : (string)c.L["kind"] == "auction" ? "입찰했습니다." : "참여했습니다. 맡긴 것은 교역소가 맡아 둡니다.");
            Me = Net.Me; Act?.Invoke("changed");
            if (c.mode == "new") { C = null; WinKind = null; Kill(win); winHots.Clear(); winScr.Clear(); foreach (var t in new[] { noteBox, shGive, shWant, qGive, qWant }) t.Show(false); Tab = "mine"; await Load(); }
            else { C = null; Detail = o["listing"] as JObject; WinKind = "detail"; await Load(); if (Open) DrawWin(); }
            return true;
        }

        // ── 매 프레임 ──
        public void Tick(float dt)
        {
            if (!Open) return;
            // 글 칸이 바뀌었나
            foreach (var t in seen.Keys.ToList())
            {
                if (!t.Visible) continue;
                var v = t.Value ?? ""; if (v == seen[t]) continue;
                seen[t] = v; OnText(t, v);
            }
            tickIn -= dt;
            if (tickIn <= 0)
            {
                tickIn = 1; bool due = false;
                foreach (var (t, ends) in timers) { if (t == null || !t) continue; SetTimer(t, ends); if (ends - Now <= 0 && ends - Now > -1500) due = true; }
                if (due) _ = Load();
            }
            if (readIn > 0) { readIn -= dt; if (readIn <= 0 && Tab == "notices") _ = ReadAll(); }
            if (Net != null && !WinOpen) { reloadIn -= dt; if (reloadIn <= 0) { reloadIn = 20; _ = Load(); } }
        }
        void OnText(TextBox t, string v)
        {
            int Num(string s) { int n; return int.TryParse(s, out n) ? Mathf.Clamp(n, 0, T.maxShards) : 0; }
            if (t == boardQ) { if (Tab == "board" && !WinOpen) DrawPage(); }
            else if (t == shGive && C != null) { C.give["shards"] = Num(v); RedrawSoon(); }
            else if (t == shWant && C != null) { C.want["shards"] = Num(v); RedrawSoon(); }
            else if ((t == qGive || t == qWant) && C != null) { (t == qGive ? C.pg : C.pw).lim = 60; keepScroll.Remove(t == qGive ? "pick:give" : "pick:want"); RedrawSoon(); }
            else if (t == liveSh) { var o = TA.Clean(D, Live.Me.offer); o["shards"] = Num(v); if (TA.Shards(o) != TA.Shards(Live.Me.offer)) Live.Put(o); }
            else if (t == liveQ) { LivePick.lim = 60; keepScroll.Remove("livepick"); DrawPage(); }
        }
        void RedrawSoon() { if (Open && WinKind == "compose") DrawWin(); }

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
            if (f.held && !f.up)
            {
                if (!moved && d.magnitude > 10 && downS != null) moved = true;
                if (moved && downS != null) { downS.scroll = downScroll - d.y; downS.Clamp(); }
                return;
            }
            if (!f.up) return;
            downIn = false;
            if (!moved) Tap(f.at);
            moved = false;
        }
        static bool In(Hot h, Vector2 p)
        {
            if (h.s == null) return h.r.Contains(p);
            if (!h.s.clip.Contains(p)) return false;
            return h.r.Contains(new Vector2(p.x - h.s.clip.x, p.y - h.s.clip.y + h.s.scroll));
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
            foreach (var l in new[] { sideHots, pageHots }) for (int i = l.Count - 1; i >= 0; i--) if (In(l[i], p)) { l[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            bool esc = kbd.escapeKey.wasPressedThisFrame, enter = kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame;
            if (WinOpen) { if (esc) CloseWin(); return true; }
            if (enter && liveCode.Visible && liveCode.Focused) { Live.Join(liveCode.Value); return true; }
            return Typing;
        }

        // 시험 · 그림 찍기: 누를 자리 찾기
        public List<string> HotKeys { get { return (WinOpen ? winHots : sideHots.Concat(pageHots)).Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public Vector2 At(string key)
        {
            var h = (WinOpen ? winHots : sideHots.Concat(pageHots)).LastOrDefault(x => x.key == key);
            if (h == null) return new Vector2(-1, -1);
            if (h.s == null) return h.r.center;
            // 굴림 칸 안이면 보이게 굴린 뒤
            if (h.r.y - h.s.scroll < 0 || h.r.yMax - h.s.scroll > h.s.clip.height) { h.s.scroll = h.r.y - 4; h.s.Clamp(); }
            return new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll);
        }
        public bool Press(string key) { var p = At(key); if (p.x < 0) return false; Tap(p); return true; }
        public void SetText(string box, string v)
        {
            var t = box == "boardQ" ? boardQ : box == "note" ? noteBox : box == "shGive" ? shGive : box == "shWant" ? shWant : box == "qGive" ? qGive : box == "qWant" ? qWant : box == "liveCode" ? liveCode : box == "liveSh" ? liveSh : liveQ;
            t.Value = v; Tick(0);
        }
        public string PageText { get { return string.Join("\n", page.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public string WinText { get { return string.Join("\n", win.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public string SideText { get { return string.Join("\n", side.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
