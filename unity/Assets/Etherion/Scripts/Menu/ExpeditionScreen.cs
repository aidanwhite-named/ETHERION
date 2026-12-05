using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 12: 칠룡의 고리 원정 화면(웹 showExpedition) — 이어하기만.
    //   머리(문장 · EXPEDITION · 진영 · ○○의 원정 · 안내 · 지도에서 보기) / 성로 여섯 칸(지난 칸 · 지금 칸 · 멈춘 칸) /
    //   본문: 보상 고르기(카드 3장 중 1장) · 끝(얻은 카드 · 대기실로 · 원정 마치기) · 다음 관문(장소 · 이름 · 판 규칙 또는 단체 소개 · 원정 덱 장수 · 덱 보기 · 원정 포기 · 대기실로 · 전투).
    //   새 원정 출발은 웹 v3.26처럼 열지 않는다 — 끝난 원정은 "원정 마치기"로 지운다(웹의 "새 원정" 자리).
    public sealed class ExpeditionScreen : HotPanel
    {
        readonly RectTransform root, page, win;
        readonly Image bg;
        readonly List<Hot> hots = new List<Hot>(), winHots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>(), winScr = new List<Scroller>();
        Vector2 canvas;
        public JObject Me;
        public Action<string> Act;        // "lobby" · "fight" · "map" · "changed"
        public Action<string> Toast;
        public Action<string, string, string, Action> Confirm;   // 머리 · 글 · 예 단추 · 예
        public bool DeckOpen { get; private set; }
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;

        public bool Open { get { return root.gameObject.activeSelf; } }
        public ExpData X { get { return new ExpData(D, Me); } }

        public ExpeditionScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Expedition"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .78f)); Gfx.Fill(shade.rectTransform);
            page = Gfx.Fill(Gfx.Node(root, "Page")); win = Gfx.Fill(Gfx.Node(root, "Win"));
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, JObject me)
        {
            canvas = size; Me = me; DeckOpen = false;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = bg.sprite; float W = size.x, H = size.y;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            Draw();
        }
        public void Hide() { root.gameObject.SetActive(false); DeckOpen = false; }

        public void Draw()
        {
            if (!Open) return;
            Kill(page); hots.Clear(); scr.Clear(); cur = hots; curScr = scr;
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 12;
            var x = X; string f = x.Group ?? LobbyData.FirstGroup(D, Me);
            var G = f != null && D.T.GROUPS.ContainsKey(f) ? D.T.GROUPS[f] : null;
            var gc = Col(G?.color, Theme.Gold);
            float cw = Mathf.Min(1180, W - 60), cx = (W - cw) / 2;
            // 머리
            var head = new Rect(cx, top, cw, 112);
            Box(page, head, new Color(gc.r * .16f, gc.g * .14f, gc.b * .14f, .94f), new Color(gc.r, gc.g, gc.b, .7f));
            var emb = ArtLib.Emblem(f); if (emb != null) { var im = Gfx.Image(page, "Emb", emb, Color.white, true); Gfx.Place(im.rectTransform, new Rect(cx + 16, top + 12, 88, 88)); }
            var F = G != null && D.T.FACTIONS.ContainsKey(G.faction) ? D.T.FACTIONS[G.faction] : null;
            Txt(page, new Rect(cx + 120, top + 10, cw - 300, 20), "EXPEDITION · " + (F?.name ?? ""), 12, Theme.Muted);
            Txt(page, new Rect(cx + 120, top + 30, cw - 300, 34), Esc(G?.name ?? "") + "의 원정", 24, Theme.GoldHi);
            Txt(page, new Rect(cx + 120, top + 64, cw - 300, 44), "내 단체의 도시에서 출발해 성로를 따라 <b>여섯 번</b> 싸웁니다. 이웃 단체 둘 → 용 → 단체 → 용 → 동쪽의 <b>빈 자리</b>. 한 판 이길 때마다 카드 3장 중 1장을 골라 덱에 더하고, 지면 거기서 끝납니다 (얻은 카드는 남습니다).", 13, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
            Btn(page, new Rect(cx + cw - 156, top + 38, 140, 36), "지도에서 보기", false, true, "map", () => Act?.Invoke("map"), null, 14);
            // 성로
            float ry = top + 126; var route = x.Route;
            if (route.Count > 0)
            {
                float nw = (cw - 5 * 18) / 6f;
                for (int i = 0; i < route.Count && i < 6; i++)
                {
                    var info = x.InfoOf(route[i]); var c = Col(info.color, Theme.Gold);
                    string st = i < x.Stage ? "done" : i == x.Stage && !x.Over ? "cur" : i == x.Stage && x.Over && !x.Won ? "lost" : "";
                    float nx = cx + i * (nw + 18);
                    var r = new Rect(nx, ry, nw, 84);
                    Box(page, r, st == "cur" ? new Color(c.r * .3f, c.g * .26f, c.b * .22f, .97f) : new Color(.05f, .055f, .08f, .92f), st == "cur" ? c : st == "lost" ? Theme.Bad : st == "done" ? new Color(c.r, c.g, c.b, .55f) : new Color(1, 1, 1, .12f));
                    if (info.kind == "group" && ArtLib.Emblem(info.group) != null) { var im = Gfx.Image(page, "E", ArtLib.Emblem(info.group), st == "" ? new Color(1, 1, 1, .55f) : Color.white, true); Gfx.Place(im.rectTransform, new Rect(nx + 8, ry + 14, 56, 56)); }
                    else { var o = Gfx.Image(page, "O", Gfx.Circle(), new Color(c.r * .5f, c.g * .5f, c.b * .5f, .95f)); Gfx.Place(o.rectTransform, new Rect(nx + 10, ry + 16, 52, 52)); if (info.kind == "dragon") { var d = Gfx.Image(o.transform, "Drg", DragonSprite(), c); Gfx.Place(d.rectTransform, new Rect(6, 6, 40, 40)); } else Txt(o.transform, new Rect(0, 0, 52, 52), "?", 22, c, TextAlignmentOptions.Center); }
                    Txt(page, new Rect(nx + 70, ry + 14, nw - 76, 26), Esc(info.name), 16, st == "" ? Theme.Muted : Theme.Ink);
                    Txt(page, new Rect(nx + 70, ry + 42, nw - 76, 22), info.kind == "group" ? "단체" : info.kind == "dragon" ? Esc(info.sub) : "빈 자리", 12, Theme.Muted);
                    if (st == "done") Txt(page, new Rect(nx + nw - 50, ry + 58, 44, 20), "통과", 11, Theme.Good, TextAlignmentOptions.Right);
                    if (st == "lost") Txt(page, new Rect(nx + nw - 50, ry + 58, 44, 20), "멈춤", 11, Theme.Bad, TextAlignmentOptions.Right);
                    if (i < 5) Box(page, new Rect(nx + nw + 2, ry + 40, 14, 3), new Color(c.r, c.g, c.b, .5f));
                }
            }
            // 본문
            var body = new Rect(cx, ry + 100, cw, H - (ry + 100) - 14);
            Box(page, body, new Color(.045f, .05f, .075f, .95f), Theme.LineGold);
            if (!x.Has) Empty(body);
            else if (x.Pending != null) Reward(x, body);
            else if (x.Over) Ended(x, body);
            else Next(x, body);
            if (DeckOpen) DrawDeck(); else { Kill(win); winHots.Clear(); winScr.Clear(); }
        }

        void Empty(Rect b)
        {
            Txt(page, new Rect(b.x + 24, b.y + 22, b.width - 48, 30), "하던 원정이 없습니다", 20, Theme.GoldHi);
            Txt(page, new Rect(b.x + 24, b.y + 58, b.width - 48, 50), "칠룡의 고리 원정은 하던 것을 마칠 때만 열립니다. 새 원정은 열리지 않습니다.", 14, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
            Btn(page, new Rect(b.x + 24, b.y + 112, 140, 40), "대기실로", true, true, "lobby", () => Act?.Invoke("lobby"));
        }

        void Reward(ExpData x, Rect b)
        {
            Txt(page, new Rect(b.x + 24, b.y + 16, b.width - 48, 30), x.Won ? "원정 완주!" : x.Stage + "번째 관문 통과", 20, Theme.GoldHi);
            Txt(page, new Rect(b.x + 24, b.y + 48, b.width - 48, 40), "카드 3장 중 <b>1장</b>을 골라 원정 덱에 더하세요." + (x.Won ? " 완주 보상으로 <b>" + ShopData.Fmt(ExpData.Bonus) + "</b>도 받습니다." : ""), 14, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
            var picks = x.Pending; float cwid = Mathf.Min(170, (b.height - 140) / CardView.Ratio), gap = 40;
            float total = picks.Count * cwid + (picks.Count - 1) * gap, px = b.x + (b.width - total) / 2, py = b.y + 92;
            foreach (var id in picks)
            {
                Card(page, px, py, cwid, id);
                var id2 = id;
                Btn(page, new Rect(px, py + cwid * CardView.Ratio + 8, cwid, 34), "이 카드", true, true, "pick:" + id, () => Choose(id2), null, 14);
                HotAdd("card:" + id, new Rect(px, py, cwid, cwid * CardView.Ratio), () => Choose(id2));
                px += cwid + gap;
            }
            if (picks.Count == 0) Btn(page, new Rect(b.x + 24, b.y + 100, 180, 40), "넘어가기", true, true, "skip", () => { var e = X.E; if (e != null) { e["pending"] = JValue.CreateNull(); Act?.Invoke("changed"); Draw(); } });
        }

        void Choose(string id)
        {
            var x = X; var p = x.Pending; if (p == null || !p.Contains(id)) return;
            bool bonus = x.Choose(id);   // 참이면 이번에 완주 보상(웹 addGold — 로그인한 모험가는 서버가 정본이라 기기에서 주지 않음)
            Sfx.Play(bonus ? "quest_done" : "select", .7f);
            Toast?.Invoke("“" + (D.CARDS.ContainsKey(id) ? D.CARDS[id].name : id) + "”을(를) 원정 덱에 더했습니다.");
            Act?.Invoke("changed"); Draw();
        }

        void Ended(ExpData x, Rect b)
        {
            var got = x.Got;
            Txt(page, new Rect(b.x + 24, b.y + 16, b.width - 48, 30), x.Won ? "칠룡의 고리를 한 바퀴 돌았습니다" : "원정이 끝났습니다", 20, x.Won ? Theme.GoldHi : Theme.Ink);
            Txt(page, new Rect(b.x + 24, b.y + 48, b.width - 48, 40), x.Won ? "동쪽의 빈 자리까지 닿았습니다. 얻은 카드 " + got.Count + "장은 그대로 남습니다." : (x.Stage + 1) + "번째 관문에서 멈췄습니다. 그래도 얻은 카드 " + got.Count + "장은 그대로 남습니다.", 14, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
            float cwid = 96, px = b.x + 24;
            foreach (var id in got) { if (px + cwid > b.xMax - 24) break; Card(page, px, b.y + 94, cwid, id); px += cwid + 10; }
            float by = b.yMax - 56;
            Btn(page, new Rect(b.xMax - 24 - 150, by, 150, 40), "원정 마치기", true, true, "finish", () => Confirm?.Invoke("원정을 마칠까요?", "원정 기록이 지워집니다. 얻은 카드는 남습니다. 새 원정은 열리지 않습니다.", "마치기", () => { X.Abandon(); Act?.Invoke("changed"); Act?.Invoke("lobby"); }));
            Btn(page, new Rect(b.xMax - 24 - 150 - 12 - 130, by, 130, 40), "대기실로", false, true, "lobby", () => Act?.Invoke("lobby"));
        }

        void Next(ExpData x, Rect b)
        {
            var n = x.Node; var info = x.InfoOf(n); var c = Col(info.color, Theme.Gold);
            Box(page, new Rect(b.x, b.y, 6, b.height), c);
            Txt(page, new Rect(b.x + 24, b.y + 14, b.width - 48, 20), (x.Stage + 1) + " / " + ExpData.Len + " · " + Esc(info.place), 12, Theme.Muted);
            Txt(page, new Rect(b.x + 24, b.y + 36, b.width - 48, 34), Esc(info.name) + "  <size=60%><color=#8a8577>" + Esc(info.sub) + "</color></size>", 26, c);
            float y = b.y + 80;
            if (info.rule != null)
            {
                var rr = new Rect(b.x + 24, y, b.width - 48, 92);
                Box(page, rr, new Color(c.r * .16f, c.g * .14f, c.b * .12f, .95f), new Color(c.r, c.g, c.b, .6f));
                Txt(page, new Rect(rr.x + 16, rr.y + 10, rr.width - 32, 24), "<b>판 규칙 · " + Esc((string)info.rule["ruleName"]) + "</b>", 16, Theme.GoldHi);
                Txt(page, new Rect(rr.x + 16, rr.y + 36, rr.width - 32, 22), Esc((string)info.rule["ruleText"]), 14, Theme.Ink);
                Txt(page, new Rect(rr.x + 16, rr.y + 62, rr.width - 32, 20), "용은 카드가 아니라 그 땅의 법칙으로 나타납니다. 규칙은 양쪽 모두에게 적용됩니다.", 12, Theme.Muted);
                y += 106;
            }
            else
            {
                var G = info.group != null && D.T.GROUPS.ContainsKey(info.group) ? D.T.GROUPS[info.group] : null;
                var t = Txt(page, new Rect(b.x + 24, y, b.width - 48, 60), Esc(G?.blurb ?? ""), 14, Theme.Muted, TextAlignmentOptions.TopLeft, true);
                y += 70;
            }
            int nd = LobbyData.Count(x.Deck), ng = x.Got.Count;
            Txt(page, new Rect(b.x + 24, y, 360, 34), "원정 덱 <b>" + nd + "</b>장" + (ng > 0 ? " · 얻은 카드 " + ng + "장" : ""), 15, Theme.Ink);
            Btn(page, new Rect(b.x + 24 + 250, y, 100, 34), "덱 보기", false, true, "deck", () => { DeckOpen = true; Draw(); }, null, 13);
            float by = b.yMax - 56;
            Btn(page, new Rect(b.xMax - 24 - 150, by, 150, 40), "전투", true, true, "fight", () => Act?.Invoke("fight"));
            Btn(page, new Rect(b.xMax - 24 - 150 - 12 - 130, by, 130, 40), "대기실로", false, true, "lobby", () => Act?.Invoke("lobby"));
            Btn(page, new Rect(b.x + 24, by, 130, 40), "원정 포기", false, true, "abandon", () => Confirm?.Invoke("원정을 포기할까요?", "지금까지 얻은 카드는 남고, 경로는 사라집니다. 새 원정은 열리지 않습니다.", "포기", () => { X.Abandon(); Act?.Invoke("changed"); Act?.Invoke("lobby"); }));
        }

        // 원정 덱 창
        void DrawDeck()
        {
            Kill(win); winHots.Clear(); winScr.Clear(); cur = winHots; curScr = winScr;
            float W = canvas.x, H = canvas.y;
            var dim = Gfx.Image(win, "Dim", null, new Color(0, 0, 0, .6f)); Gfx.Fill(dim.rectTransform);
            HotAdd("dim", new Rect(0, 0, W, H), () => { DeckOpen = false; Draw(); });
            float ww = Mathf.Min(1100, W - 80), wh = H - 120; var r = new Rect((W - ww) / 2, 70, ww, wh);
            Box(win, r, Theme.PanelSolid, Theme.LineGold);
            HotAdd("box", r, () => { });
            var deck = X.Deck; var ids = new List<string>(); foreach (var kv in deck) for (int i = 0; i < kv.Value; i++) ids.Add(kv.Key);
            ids = ids.OrderBy(id => D.CARDS[id].type == "unit" ? 0 : D.CARDS[id].type == "item" ? 2 : 1).ThenBy(id => D.CARDS[id].lv).ToList();
            Txt(win, new Rect(r.x + 20, r.y + 12, ww - 200, 30), "원정 덱 " + ids.Count + "장", 20, Theme.GoldHi);
            Btn(win, new Rect(r.xMax - 20 - 100, r.y + 10, 100, 34), "닫기", true, true, "close", () => { DeckOpen = false; Draw(); }, null, 14);
            float cwid = 92, gap = 8; int per = Mathf.Max(1, (int)((ww - 40 + gap) / (cwid + gap)));
            float ch = cwid * CardView.Ratio, rows = Mathf.Ceil(ids.Count / (float)per);
            var s = Scroll(win, "deck", new Rect(r.x + 20, r.y + 56, ww - 40, wh - 72), rows * (ch + gap));
            for (int i = 0; i < ids.Count; i++) Card(s.content, (i % per) * (cwid + gap), (i / per) * (ch + gap), cwid, ids[i], 1, null, null, s);
        }

        Scroller ScrollerAt(Vector2 p) { foreach (var s in (DeckOpen ? winScr : scr)) if (s.clip.Contains(p)) return s; return null; }
        // 웹 dragonSVG(js/expedition.js)의 같은 모양 — 64칸 판의 다각형을 4배로 표본 내어 그린다(눈은 비움)
        static Sprite dragon;
        static Sprite DragonSprite()
        {
            if (dragon != null) return dragon;
            var pts = new List<Vector2>();
            Vector2 p0 = new Vector2(8, 40), c1 = new Vector2(14, 26), c2 = new Vector2(24, 18), p3 = new Vector2(38, 16);
            for (int i = 0; i <= 12; i++) { float t = i / 12f, u = 1 - t; pts.Add(u * u * u * p0 + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * p3); }
            var cur = p3;
            foreach (var d in new[] { new Vector2(-4, 8), new Vector2(12, -2), new Vector2(-6, 7), new Vector2(10, 2), new Vector2(-8, 5), new Vector2(6, 6), new Vector2(-10, -1), new Vector2(2, 9), new Vector2(-8, -5), new Vector2(-2, 9), new Vector2(-5, -8), new Vector2(-7, 6), new Vector2(1, -9) })
            { cur += d; pts.Add(cur); }
            bool Inside(float x, float y)
            {
                bool c = false;
                for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                    if ((pts[i].y > y) != (pts[j].y > y) && x < (pts[j].x - pts[i].x) * (y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x) c = !c;
                return c && (x - 36) * (x - 36) + (y - 28) * (y - 28) > 2.4f * 2.4f;
            }
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int k = 0; for (int sy = 0; sy < 4; sy++) for (int sx = 0; sx < 4; sx++) if (Inside(x + (sx + .5f) / 4, (n - 1 - y) + (sy + .5f) / 4)) k++;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(k * 255 / 16));
                }
            tex.SetPixels32(px); tex.Apply();
            dragon = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
            return dragon;
        }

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
            var l = DeckOpen ? winHots : hots;
            for (int i = l.Count - 1; i >= 0; i--) if (In(l[i], p)) { l[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null) return false;
            if (DeckOpen && kbd.escapeKey.wasPressedThisFrame) { DeckOpen = false; Draw(); return true; }
            return false;
        }

        // 시험 · 그림 찍기
        public List<string> HotKeys { get { return (DeckOpen ? winHots : hots).Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public bool Press(string key)
        {
            var h = (DeckOpen ? winHots : hots).LastOrDefault(x => x.key == key); if (h == null) return false;
            var at = h.s == null ? h.r.center : new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll);
            Tap(at); return true;
        }
        public string PageText { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
