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
    // 6단계 Task 11: 카일란 대륙 전도(js/kailan.js) — 바탕 그림(img/ui/map/kailan_base) 위에 장소 표(reading.json kailan.places, 좌표 1200×900)를 얹는다.
    //   지도 = 끌어서 이동 · 휠(또는 + −)로 확대 · 지점을 누르면 옆 칸에 설정 / 그림 지도 = 바탕 그림만. 칠룡의 고리는 용 자리를 잇는 점선(동쪽 빈 자리 포함).
    //   옆 칸 = 세계(웹 worldHTML 글 — VI장은 여덟 번째 자리를 찾은 뒤에만) · 장소(종류 · 이름 · 설명 · 사실 · 단체 · 진영 칩 · 이 이름이 새겨진 카드, 고른 곳이 없으면 지도 읽는 법).
    //   고리의 빈 자리(eighth)를 누르면 찾음(ReadState.FindEighth — 연대기 5장의 한 문단도 함께 열림).
    public sealed class MapScreen : HotPanel
    {
        const float SideW = 440, MW = 1200, MH = 900;
        readonly RectTransform root, frame, page;
        readonly List<Hot> pageHots = new List<Hot>();
        readonly List<Scroller> pageScr = new List<Scroller>();
        RectTransform clip, content, selRing;
        Rect mapR; Vector2 canvas;
        float s = 1, fitS = 1, ox, oy;
        Vector2 downAt, downO; float downScroll; bool downIn, moved, downMap; Scroller downS;
        public string Sel { get; private set; }
        public string Tab { get; private set; } = "world";
        public string View { get; private set; } = "map";
        public bool JustFound { get; private set; }
        public Action<string> Toast;
        public Action<string> Chronicle;   // 연대기 열기(장 id)

        public bool Open { get { return root != null && root.gameObject.activeSelf; } }
        public float Zoom { get { return s / fitS; } }
        public bool Dragging { get { return downIn && moved; } }
        JObject K { get { return Reading.Shared.Kailan; } }
        List<JObject> Places { get { return Reading.Shared.Places; } }
        JObject Place(string id) { return Places.FirstOrDefault(p => (string)p["id"] == id); }

        public MapScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Map")); root.gameObject.AddComponent<NoLangArea>();   // 카일란 지도 글은 웹처럼 한국어 그대로(kl-overlay)
            var night = Gfx.Image(root, "Night", null, new Color(.02f, .025f, .04f, 1)); Gfx.Fill(night.rectTransform);
            frame = Gfx.Fill(Gfx.Node(root, "Frame"));
            page = Gfx.Fill(Gfx.Node(root, "Page"));
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, string sel = null)
        {
            canvas = size;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float top = TopBar.Height + 10;
            mapR = new Rect(14, top, size.x - 14 - SideW - 12 - 14, size.y - top - 12);
            JustFound = false;
            BuildMap();
            Fit(); FlyTo(MW / 2, MH / 2, Mathf.Max(mapR.width / MW, mapR.height / MH) / fitS);   // 처음은 칸을 꽉 채워(전체 단추 = 대륙 전체)
            Sel = null; Tab = "world";
            if (sel != null) Select(sel, true); else Draw();
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; }

        static Color C(string hex) { Color c; return hex != null && ColorUtility.TryParseHtmlString(hex, out c) ? c : Theme.Gold; }
        Color ColOf(JObject p) { return C((string)p["c"]); }

        // ── 지도(한 번 짓고, 옮기기 · 확대는 자리와 크기만 바꾼다) ──
        void BuildMap()
        {
            Kill(frame);
            Box(frame, new Rect(mapR.x - 2, mapR.y - 2, mapR.width + 4, mapR.height + 4), new Color(0, 0, 0, 0), Theme.LineGold);
            clip = Gfx.Node(frame, "Clip"); Gfx.Place(clip, mapR); clip.gameObject.AddComponent<RectMask2D>();
            var hit = Gfx.Image(clip, "Hit", null, new Color(.03f, .035f, .05f, 1)); Gfx.Fill(hit.rectTransform);
            content = Gfx.Node(clip, "Content"); Gfx.Place(content, new Rect(0, 0, MW, MH));
            var img = Gfx.Image(content, "Base", ArtLib.Ui("map/kailan_base"), Color.white); Gfx.Place(img.rectTransform, new Rect(0, 0, MW, MH));
            if (View == "map") Overlay();
            selRing = Gfx.Node(content, "Sel");
            var ring = Gfx.Image(selRing, "Ring", Gfx.Circle(), new Color(1, .95f, .8f, .0f)); Gfx.Fill(ring.rectTransform);
            Gfx.Outline(ring.rectTransform, Theme.GoldHi);
            selRing.gameObject.SetActive(false);
            Apply();
        }

        void Overlay()
        {
            bool found = ReadState.EighthFound;
            // 칠룡의 고리: 용 자리를 차례로 잇는 점선(닫힌 고리)
            var ring = ((JArray)K["RING"]).Select(x => Place((string)x)).Where(p => p != null).ToList();
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % ring.Count];
                Vector2 pa = new Vector2((float)a["x"], (float)a["y"]), pb = new Vector2((float)b["x"], (float)b["y"]);
                float len = (pb - pa).magnitude; int n = Mathf.Max(2, (int)(len / 14));
                bool empty = (string)a["t"] == "eighth" || (string)b["t"] == "eighth";
                for (int k = 1; k < n; k++)
                {
                    var q = Vector2.Lerp(pa, pb, k / (float)n);
                    var dot = Gfx.Image(content, "R", Gfx.Circle(), new Color(.94f, .83f, .55f, empty && !found ? .25f : .7f));
                    Gfx.Place(dot.rectTransform, new Rect(q.x - 1.6f, q.y - 1.6f, 3.2f, 3.2f));
                }
            }
            // 이름(지형 · 진영 · 미지)은 먼저, 지점은 위에
            foreach (var p in Places.Where(p => (string)p["t"] == "label" || (string)p["t"] == "region")) Label(p);
            foreach (var p in Places.Where(p => (string)p["t"] != "label" && (string)p["t"] != "region")) Marker(p, found);
        }

        void Label(JObject p)
        {
            string t = (string)p["t"], f = (string)p["f"]; float x = (float)p["x"], y = (float)p["y"];
            bool region = t == "region";
            float size = region ? 22 : f == "unknown" ? 13 : f == "giant" ? 12 : 12;
            var col = region ? ColOf(p) : f == "unknown" ? new Color(.62f, .6f, .7f, .8f) : f == "giant" ? new Color(.65f, .62f, .55f, .85f) : new Color(.86f, .8f, .66f, .9f);
            var txt = Gfx.Text(content, "L", Theme.Body, size, col, TextAlignmentOptions.Center);
            txt.text = region ? "<b>" + (string)p["n"] + "</b>" : (string)p["n"];
            if (p["sea"] != null || f == "giant") txt.fontStyle = FontStyles.Italic;
            txt.characterSpacing = region ? 12 : 4;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.outlineWidth = .18f; txt.outlineColor = new Color32(6, 6, 10, 220);
            string anchor = (string)p["anchor"];
            var al = anchor == "start" ? TextAlignmentOptions.Left : anchor == "end" ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
            txt.alignment = al;
            float w = 260, h = size * 1.6f;
            var r = txt.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(anchor == "start" ? 0 : anchor == "end" ? 1 : .5f, .5f);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            if (p["rot"] != null) r.localRotation = Quaternion.Euler(0, 0, -(float)p["rot"]);
        }

        void Marker(JObject p, bool found)
        {
            string t = (string)p["t"]; float x = (float)p["x"], y = (float)p["y"]; var c = ColOf(p);
            var light = new Color(1, .95f, .81f, 1);
            Image Disc(float r, Color col) { var i = Gfx.Image(content, "M", Gfx.Circle(), col); Gfx.Place(i.rectTransform, new Rect(x - r, y - r, r * 2, r * 2)); return i; }
            Image Diamond(float r, Color col) { var i = Gfx.Image(content, "D", null, col); var rt = i.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(.5f, .5f); rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(r * 1.42f, r * 1.42f); rt.localRotation = Quaternion.Euler(0, 0, 45); return i; }
            switch (t)
            {
                case "capital": Disc(8, light); Disc(7, c); Disc(2.6f, new Color(.08f, .07f, .05f)); break;
                case "city": case "tower": Diamond(8, light); Diamond(6.6f, c); break;
                case "dragon": { var g = Disc(14, new Color(c.r, c.g, c.b, .28f)); Disc(6, light); Disc(5, c); break; }
                case "portal": Disc(7, Theme.Ether); Disc(5.4f, new Color(.02f, .035f, .07f)); Disc(2, Theme.Ether); break;
                case "realm": Diamond(8, C("#e8c46a")); Diamond(6.2f, new Color(.08f, .07f, .05f)); break;
                case "x": { var a = Gfx.Text(content, "X", Theme.Body, 15, c, TextAlignmentOptions.Center); a.text = "×"; Gfx.Place(a.rectTransform, new Rect(x - 10, y - 12, 20, 22)); break; }
                case "q": { Disc(9, new Color(.91f, .77f, .42f, .25f)); var a = Gfx.Text(content, "Q", Theme.Body, 14, C("#e8c46a"), TextAlignmentOptions.Center); a.text = "?"; a.fontStyle = FontStyles.Bold; Gfx.Place(a.rectTransform, new Rect(x - 10, y - 11, 20, 22)); break; }
                case "eighth":
                    if (found) { Disc(13, new Color(.54f, .53f, .6f, .25f)); Disc(5.5f, new Color(.54f, .53f, .6f, .9f)); Disc(3.6f, new Color(.03f, .03f, .06f)); }
                    else { Disc(5.5f, new Color(.54f, .53f, .6f, .35f)); Disc(4.2f, new Color(.03f, .03f, .06f)); }
                    break;
                default: Disc(5, c); break;
            }
            if (t == "eighth" && !found) return;   // 빈 자리는 이름이 없다
            var lab = p["lab"] as JArray;
            if (lab == null && t != "eighth") return;
            float dx = lab != null ? (float)lab[0] : 0, dy = lab != null ? (float)lab[1] : 20; string an = lab != null ? (string)lab[2] : "middle";
            var txt = Gfx.Text(content, "N", Theme.Body, t == "capital" ? 15 : t == "dragon" ? 14 : 12.5f, t == "dragon" ? c : t == "portal" ? Theme.Ether : light, TextAlignmentOptions.Center);
            txt.text = t == "capital" ? "<b>" + (string)p["n"] + "</b>" : (string)p["n"];
            txt.textWrappingMode = TextWrappingModes.NoWrap; txt.outlineWidth = .2f; txt.outlineColor = new Color32(6, 6, 10, 230);
            txt.alignment = an == "start" ? TextAlignmentOptions.Left : an == "end" ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
            var r = txt.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(an == "start" ? 0 : an == "end" ? 1 : .5f, .5f);
            r.anchoredPosition = new Vector2(x + dx, -(y + dy - 4)); r.sizeDelta = new Vector2(220, 22);
        }

        public void Fit()
        {
            fitS = Mathf.Min(mapR.width / MW, mapR.height / MH);
            s = fitS; ox = (mapR.width - MW * s) / 2; oy = (mapR.height - MH * s) / 2;
            Apply();
        }
        void Clamp()
        {
            s = Mathf.Clamp(s, fitS, fitS * 5);
            float w = MW * s, h = MH * s;
            ox = w <= mapR.width ? (mapR.width - w) / 2 : Mathf.Clamp(ox, mapR.width - w, 0);
            oy = h <= mapR.height ? (mapR.height - h) / 2 : Mathf.Clamp(oy, mapR.height - h, 0);
        }
        void Apply()
        {
            if (content == null) return;
            Clamp();
            content.anchoredPosition = new Vector2(ox, -oy); content.localScale = new Vector3(s, s, 1);
        }
        // 화면의 한 점(p, 지도 칸 안)을 고정한 채 확대
        public void ZoomBy(float f, Vector2? at = null)
        {
            var c = at ?? mapR.center; float px = c.x - mapR.x, py = c.y - mapR.y;
            float ns = Mathf.Clamp(s * f, fitS, fitS * 5);
            ox = px - (px - ox) * ns / s; oy = py - (py - oy) * ns / s; s = ns;
            Apply();
        }
        void FlyTo(float x, float y, float zoom)
        {
            s = Mathf.Clamp(fitS * zoom, fitS, fitS * 5);
            ox = mapR.width / 2 - x * s; oy = mapR.height / 2 - y * s;
            Apply();
        }
        Vector2 ToMap(Vector2 p) { return new Vector2((p.x - mapR.x - ox) / s, (p.y - mapR.y - oy) / s); }
        public Vector2 ToScreen(float x, float y) { return new Vector2(mapR.x + ox + x * s, mapR.y + oy + y * s); }

        // 누른 자리의 장소: 지점이 먼저(화면에서 18px 안), 그다음 이름(30px 안)
        public string PlaceAt(Vector2 p)
        {
            if (View != "map" || !mapR.Contains(p)) return null;
            var m = ToMap(p); bool found = ReadState.EighthFound;
            string best = null; float bd = float.MaxValue;
            foreach (var o in Places)
            {
                string t = (string)o["t"]; bool lbl = t == "label" || t == "region";
                float d = (new Vector2((float)o["x"], (float)o["y"]) - m).magnitude * s;
                float lim = lbl ? (t == "region" ? 46 : 30) : 18;
                if (d > lim) continue;
                float score = d + (lbl ? 40 : 0);
                if (score < bd) { bd = score; best = (string)o["id"]; }
            }
            return best;
        }

        public void Select(string id, bool fly = false)
        {
            var p = Place(id); if (p == null) return;
            Sel = id;
            if (id == "eighth" && !ReadState.EighthFound) { ReadState.FindEighth(); JustFound = true; Toast?.Invoke("지워진 장이 열렸습니다 · 세계 › VI. 여덟 번째 자리"); BuildMap(); }
            string t = (string)p["t"];
            if (t != "region" && t != "label")
            {
                float r = t == "dragon" ? 16 : 13;
                Gfx.Place(selRing, new Rect((float)p["x"] - r, (float)p["y"] - r, r * 2, r * 2));
                selRing.gameObject.SetActive(true); selRing.SetAsLastSibling();
            }
            else selRing.gameObject.SetActive(false);
            if (fly) FlyTo((float)p["x"], (float)p["y"], Mathf.Max(Zoom, 1.8f));
            Tab = "place"; keepScroll.Remove("side:place");
            Draw();
        }

        public void SetTab(string t) { Tab = t; Draw(); }
        public void SetView(string v)
        {
            if (View == v) return;
            View = v; float zs = s, zx = ox, zy = oy;
            BuildMap(); s = zs; ox = zx; oy = zy; Apply();
            if (Sel != null && v == "map") { var id = Sel; Sel = null; Select(id); } else Draw();
        }

        // ── 옆 칸 · 지도 위 단추 ──
        public void Draw()
        {
            if (!Open) return;
            foreach (var sc in pageScr) keepScroll[sc.key] = sc.scroll;
            Kill(page); pageHots.Clear(); pageScr.Clear(); cur = pageHots; curScr = pageScr;
            // 지도 위: 보기 · 확대
            float x = mapR.x + 12, y = mapR.y + 12;
            foreach (var (k, t) in new[] { ("map", "지도"), ("pic", "그림 지도") }) { string kk = k; x += Chip(page, x, y, t, View == k, Theme.Gold, "view:" + k, () => { Sfx.Play("ui_tab", .5f); SetView(kk); }) + 6; }
            float zx = mapR.xMax - 12 - 40;
            Btn(page, new Rect(zx, mapR.y + 12, 40, 36), "+", false, true, "zoom:in", () => ZoomBy(1 / .7f), null, 20);
            Btn(page, new Rect(zx, mapR.y + 52, 40, 36), "−", false, true, "zoom:out", () => ZoomBy(.7f), null, 20);
            Btn(page, new Rect(zx - 24, mapR.y + 92, 64, 30), "전체", false, true, "zoom:all", Fit, null, 13);
            var hint = Txt(page, new Rect(mapR.x + 12, mapR.yMax - 30, mapR.width - 24, 22), View == "map" ? "끌어서 이동 · 휠로 확대 · 지점을 누르면 설정" : "그림 지도 — 지점 · 이름 없이 바탕 그림만", 12, new Color(.85f, .8f, .7f, .8f));
            hint.outlineWidth = .2f; hint.outlineColor = new Color32(0, 0, 0, 200);
            DrawSide(new Rect(mapR.xMax + 12, mapR.y, SideW, mapR.height));
        }

        void DrawSide(Rect r)
        {
            Box(page, r, Theme.Panel, Theme.LineGold);
            Txt(page, new Rect(r.x + 18, r.y + 12, r.width - 36, 16), "SEALED RECORD · 봉인된 기록", 11, Theme.Gold);
            Txt(page, new Rect(r.x + 18, r.y + 30, r.width - 36, 32), "카일란 대륙 전도 <size=55%><color=#8a8577>Chronicles of the Continent</color></size>", 22, Theme.GoldHi).fontStyle = FontStyles.Bold;
            float x = r.x + 16, y = r.y + 70;
            foreach (var (k, t) in new[] { ("world", "세계"), ("place", "장소") }) { string kk = k; x += Chip(page, x, y, t, Tab == k, Theme.Gold, "tab:" + k, () => { Sfx.Play("ui_tab", .5f); SetTab(kk); }) + 6; }
            var clipR = new Rect(r.x + 6, y + 40, r.width - 12, r.yMax - y - 48);
            float w = clipR.width - 36; const float X = 14;
            var holder = Gfx.Node(page, "Measure"); Gfx.Place(holder, new Rect(-4000, 0, w, 10));
            var items = new List<(float y, Action<Transform, float> draw)>(); float yy = 8;
            var hots = new List<Hot>();
            void Add(float h, Action<Transform, float> draw, float gap) { items.Add((yy, draw)); yy += h + gap; }
            void Button(float h, string label, string key, Action a, bool primary = false)
            {
                Add(h, (p, y0) => { var rr = new Rect(X, y0, Mathf.Min(w, 9 * label.Length + 40), h); Box(p, rr, primary ? new Color(.3f, .23f, .1f, .95f) : new Color(.1f, .09f, .07f, .95f), primary ? Theme.Gold : Theme.LineGold); Txt(p, rr, label, 13, primary ? Theme.GoldHi : Theme.Ink, TextAlignmentOptions.Center); hots.Add(new Hot { key = key, r = rr, a = a }); }, 10);
            }

            if (Tab == "world")
            {
                bool found = ReadState.EighthFound;
                foreach (JObject b in (JArray)K["world"])
                {
                    var e = b.Value<bool?>("eighth"); if (e != null && e.Value != found) continue;
                    Block(b, holder, w, Add, X);
                }
                Button(34, "에테리온 연대기 읽기 →", "chronicle", () => Chronicle?.Invoke(null));
            }
            else
            {
                var p = Sel != null ? Place(Sel) : null;
                if (p == null) foreach (JObject b in (JArray)K["legend"]) Block(b, holder, w, Add, X);
                else PlaceBlocks(p, holder, w, X, Add, Button);
            }
            if (Application.isPlaying) UnityEngine.Object.Destroy(holder.gameObject); else UnityEngine.Object.DestroyImmediate(holder.gameObject);
            var sc = Scroll(page, "side:" + Tab, clipR, yy + 16);
            foreach (var it in items) it.draw(sc.content, it.y);
            foreach (var h in hots) HotAdd(h.key, h.r, h.a, sc);
        }

        void PlaceBlocks(JObject p, Transform holder, float w, float X, Action<float, Action<Transform, float>, float> add, Action<float, string, string, Action, bool> button)
        {
            string t = (string)p["t"]; var c = ColOf(p);
            button(28, "← 세계로", "tab:world", () => SetTab("world"), false);
            string kick = (string)p["k"] ?? "";
            add(24, (pp, y) => { var tg = Tag(pp, X, y, kick, c); }, 6);
            string name = (string)p["n"];
            add(34, (pp, y) => { var tx = Txt(pp, new Rect(X, y, w, 34), name, 24, t == "dragon" ? c : Theme.GoldHi); tx.fontStyle = FontStyles.Bold; }, 6);
            if (p["d"] != null) Block(new JObject { ["p"] = (string)p["d"] }, holder, w, add, X);
            if (t == "eighth")
            {
                if (JustFound) Block(new JObject { ["p"] = "지워진 장이 열렸습니다. <b><color=#f6e2a8>세계 › VI. 여덟 번째 자리</color></b>", ["k"] = "tip" }, holder, w, add, X);
                button(34, "VI. 여덟 번째 자리 읽기 →", "read6", () => { Tab = "world"; Draw(); var sc = pageScr.FirstOrDefault(z => z.key == "side:world"); if (sc != null) { sc.scroll = sc.height; sc.Clamp(); sc.content.anchoredPosition = new Vector2(0, sc.scroll); } }, true);
                return;
            }
            if (p["facts"] is JArray facts && facts.Count > 0) Block(new JObject { ["rows"] = facts }, holder, w, add, X);
            string g = (string)p["g"];
            if (g != null && D.T.GROUPS.ContainsKey(g))
            {
                var G = D.T.GROUPS[g]; var gc = C(G.color);
                string body = "<b>" + G.name + "</b>  <size=85%><color=#b9b2a0>" + G.en + " · " + G.role + "</color></size>\n" + (G.blurb ?? "");
                float h = Height(holder, body, 13, w - 70) + 16;
                add(Mathf.Max(64, h), (pp, y) =>
                {
                    float hh = Mathf.Max(64, h);
                    Box(pp, new Rect(X, y, w, hh), new Color(gc.r * .15f, gc.g * .15f, gc.b * .15f, .9f), new Color(gc.r, gc.g, gc.b, .6f));
                    var sp = ArtLib.Emblem(g); if (sp != null) { var im = Gfx.Image(pp, "E", sp, Color.white, true); Gfx.Place(im.rectTransform, new Rect(X + 8, y + 8, 48, 48)); }
                    Txt(pp, new Rect(X + 64, y + 8, w - 72, hh - 16), body, 13, Theme.Ink, TextAlignmentOptions.TopLeft, true);
                }, 10);
            }
            string fac = (string)p["fac"];
            if (fac != null)
            {
                var gs = D.T.GROUPS.Where(kv => kv.Value.faction == fac).Select(kv => kv.Key).ToList();
                var city = (JObject)K["GROUP_CITY"];
                add(32, (pp, y) =>
                {
                    float cx = X;
                    foreach (var gid in gs) { string to = (string)city[gid]; cx += Chip(pp, cx, y, D.T.GROUPS[gid].name, false, C(D.T.GROUPS[gid].color), "go:" + to, () => Select(to, true)) + 6; }
                }, 10);
            }
            if (p["kw"] is JArray kw && kw.Count > 0)
            {
                var ks = kw.Select(x => (string)x).ToList();
                var list = D.CARD_LIST.Where(cd => ks.Any(k => cd.name.Contains(k))).OrderBy(cd => cd.lv).ThenBy(cd => cd.name, StringComparer.Ordinal).Take(8).ToList();
                if (list.Count > 0)
                {
                    Block(new JObject { ["h"] = "이 이름이 새겨진 카드", ["lv"] = 4 }, holder, w, add, X);
                    float cw = 92, ch = cw * CardView.Ratio; int per = Mathf.Max(1, (int)((w + 8) / (cw + 8))); int rows = (list.Count + per - 1) / per;
                    add(rows * (ch + 8), (pp, y) => { for (int i = 0; i < list.Count; i++) Card(pp, X + (i % per) * (cw + 8), y + (i / per) * (ch + 8), cw, list[i].id); }, 10);
                }
            }
        }

        // ── 누르기 · 끌기 · 굴리기 ──
        Scroller ScrollerAt(Vector2 p) { foreach (var sc in pageScr) if (sc.clip.Contains(p)) return sc; return null; }
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0)
            {
                var ws = ScrollerAt(f.at);
                if (ws != null) { ws.scroll -= wheel * .5f; ws.Clamp(); }
                else if (mapR.Contains(f.at)) ZoomBy(wheel > 0 ? 1.15f : 1 / 1.15f, f.at);
            }
            if (f.down)
            {
                downIn = true; moved = false; downAt = f.at; downS = ScrollerAt(f.at); downScroll = downS != null ? downS.scroll : 0;
                downMap = downS == null && mapR.Contains(f.at) && !pageHots.Any(h => In(h, f.at)); downO = new Vector2(ox, oy);
                return;
            }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up)
            {
                if (!moved && d.magnitude > 8) moved = true;
                if (moved && downS != null) { downS.scroll = downScroll - d.y; downS.Clamp(); }
                else if (moved && downMap) { ox = downO.x + d.x; oy = downO.y + d.y; Apply(); }
                return;
            }
            if (!f.up) return;
            downIn = false; if (!moved) Tap(f.at); moved = false;
        }
        public void Tap(Vector2 p)
        {
            if (!Open) return;
            for (int i = pageHots.Count - 1; i >= 0; i--) if (In(pageHots[i], p)) { pageHots[i].a(); return; }
            var id = PlaceAt(p);
            if (id != null) { Sfx.Play("ui_click", .45f); Select(id); }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            if (kbd.equalsKey.wasPressedThisFrame || kbd.numpadPlusKey.wasPressedThisFrame) { ZoomBy(1 / .7f); return true; }
            if (kbd.minusKey.wasPressedThisFrame || kbd.numpadMinusKey.wasPressedThisFrame) { ZoomBy(.7f); return true; }
            return false;
        }

        // 시험 · 그림 찍기
        public List<string> HotKeys { get { return pageHots.Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public bool Press(string key)
        {
            var h = pageHots.LastOrDefault(x => x.key == key); if (h == null) return false;
            if (h.s != null && (h.r.y - h.s.scroll < 0 || h.r.yMax - h.s.scroll > h.s.clip.height)) { h.s.scroll = h.r.y - 4; h.s.Clamp(); }
            Tap(h.s == null ? h.r.center : new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll)); return true;
        }
        public string PageText { get { return string.Join("\n", page.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public string MapText { get { return content == null ? "" : string.Join("\n", content.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
