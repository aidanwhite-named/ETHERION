using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 13: 판 도구 칸 [규칙] — 웹 js/game.js showRules(전투 규칙 요약 창). 글은 export_meta.js가 game.js에서 뽑아 shopmeta.json rules에 둔다.
    //   번호 목록 · 굴림(휠 · 끌기) · [닫기] · 바깥 · Esc로 닫힘.
    public sealed class RulesPanel
    {
        readonly RectTransform root, view, content;
        readonly TMP_Text body, title;
        readonly FlatButton close;
        Rect box, viewR; float scroll, height;
        public bool Open { get { return root.gameObject.activeSelf; } }
        public string Text { get { return title.text + "\n" + body.text; } }
        public float Scroll { get { return scroll; } }
        public float MaxScroll { get { return Mathf.Max(0, height - viewR.height); } }

        public RulesPanel(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Rules"));
            var dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .66f)); Gfx.Fill(dim.rectTransform);
            var bg = Gfx.Image(root, "Box", Gfx.Rounded(), Theme.PanelSolid); bg.name = "Box";
            title = Gfx.Text(root, "Title", Theme.Body, 24, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            view = Gfx.Node(root, "View"); view.gameObject.AddComponent<RectMask2D>();
            content = Gfx.Node(view, "Content");
            body = Gfx.Text(content, "Body", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.TopLeft);
            body.enableWordWrapping = true; body.lineSpacing = 6; body.paragraphSpacing = 12;
            close = new FlatButton(root, "Close", "닫기", 15);
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size)
        {
            var r = ShopMeta.Shared.rules;
            title.text = r != null ? (string)r["title"] : "전투 규칙 요약";
            var items = r != null && r["items"] is JArray a ? a.Select(x => (string)x).ToList() : new List<string>();
            body.text = string.Join("\n", items.Select((t, i) => "<color=#d9b46a>" + (i + 1) + ".</color>  " + t));
            float w = Mathf.Min(1000, size.x - 80), h = Mathf.Min(640, size.y - 40);
            box = new Rect((size.x - w) / 2, (size.y - h) / 2, w, h);
            var bg = root.Find("Box") as RectTransform; Gfx.Place(bg, box);
            Gfx.Place(title.rectTransform, new Rect(box.x + 32, box.y + 16, w - 64, 36));
            viewR = new Rect(box.x + 32, box.y + 60, w - 64, h - 60 - 70);
            Gfx.Place(view, viewR);
            height = body.GetPreferredValues(body.text, viewR.width - 8, 0).y + 12;
            Gfx.Place(content, new Rect(0, 0, viewR.width, Mathf.Max(height, viewR.height)));
            Gfx.Place(body.rectTransform, new Rect(0, 0, viewR.width - 8, height));
            close.Place(new Rect(box.xMax - 32 - 120, box.yMax - 20 - 42, 120, 42)); close.Style(true);
            scroll = 0; Apply();
            root.gameObject.SetActive(true); root.SetAsLastSibling();
        }
        public void Hide() { root.gameObject.SetActive(false); drag = false; }
        void Apply() { scroll = Mathf.Clamp(scroll, 0, MaxScroll); content.anchoredPosition = new Vector2(0, scroll); }
        public void Wheel(float dy) { if (!Open) return; scroll -= dy; Apply(); }

        bool drag, moved; float dragY, dragS;
        // 한 프레임 포인터(판 화면 좌표): 끌기 = 굴림, 놓을 때 움직이지 않았으면 누르기
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            if (f.down) { drag = viewR.Contains(f.at); moved = false; dragY = f.at.y; dragS = scroll; }
            if (f.held && drag) { if (Mathf.Abs(f.at.y - dragY) > 6) moved = true; if (moved) { scroll = dragS - (f.at.y - dragY); Apply(); } }
            if (f.up) { bool tap = !moved; drag = false; moved = false; if (tap) Tap(f.at); }
        }
        public void Tap(Vector2 p)
        {
            if (!Open) return;
            if (close.Hit(p, Vector2.zero) || !box.Contains(p)) Hide();
        }
    }

    // 6단계 Task 13: 판 이모티콘 — 웹 js/emote.js(2026-11-28). 도구 칸 단추 → 열둘 고르는 판(단추 위) → 고르면 내 깃발에 그림 + 한마디(2.8초),
    //   온라인이면 상대에게도(OnlineSession.SendEmote). 다시 보낼 때까지 2.5초(판이 흐려짐), 상대 것은 1초보다 잦으면 버린다.
    public sealed class EmoteBox
    {
        readonly RectTransform root, pick, pops;
        readonly List<Image> btns = new List<Image>();
        readonly List<Rect> btnR = new List<Rect>();
        readonly List<string> words;
        readonly float cool, show;
        Rect pickR;
        float sentAt = -1e9f, gotAt = -1e9f;
        sealed class Pop { public RectTransform node; public float until; public int who; }
        readonly List<Pop> live = new List<Pop>();
        public Action<int> Send;   // 온라인 판이면 상대에게
        public bool PickOpen { get { return pick.gameObject.activeSelf; } }
        public int Count { get { return words.Count; } }
        public IEnumerable<string> Shown { get { return live.Select(p => p.who + ":" + p.node.GetComponentInChildren<TMP_Text>().text); } }

        public EmoteBox(RectTransform parent)
        {
            var m = ShopMeta.Shared.emote;
            words = m != null && m["list"] is JArray a ? a.Select(x => (string)x).ToList() : new List<string>();
            cool = m != null ? (float)m["cool"] / 1000f : 2.5f; show = m != null ? (float)m["show"] / 1000f : 2.8f;
            root = Gfx.Fill(Gfx.Node(parent, "Emote"));
            pops = Gfx.Fill(Gfx.Node(root, "Pops"));
            pick = Gfx.Node(root, "Pick");
            var bg = Gfx.Image(pick, "Bg", Gfx.Rounded(), new Color(.06f, .06f, .1f, .96f)); Gfx.Fill(bg.rectTransform);
            Gfx.Outline(bg.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .5f));
            for (int i = 0; i < words.Count; i++) btns.Add(Gfx.Image(pick, "E" + i, ArtLib.Emote(i), Color.white, true));
            pick.gameObject.SetActive(false);
        }

        // 고르는 판: 단추(at) 위 — 6 × 2칸
        public void Toggle(Rect at, Vector2 canvas, float now)
        {
            if (PickOpen) { Close(); return; }
            float c = 58, g = 6, cols = 6, rows = Mathf.Ceil(words.Count / cols);
            float w = cols * c + (cols + 1) * g, h = rows * c + (rows + 1) * g;
            float x = Mathf.Clamp(at.center.x - w / 2, 8, canvas.x - w - 8), y = at.y - h - 10 >= 8 ? at.y - h - 10 : at.yMax + 10;
            pickR = new Rect(x, y, w, h); Gfx.Place(pick, pickR);
            btnR.Clear();
            for (int i = 0; i < btns.Count; i++)
            {
                var r = new Rect(g + (i % (int)cols) * (c + g), g + (i / (int)cols) * (c + g), c, c);
                Gfx.Place(btns[i].rectTransform, r); btnR.Add(new Rect(x + r.x, y + r.y, c, c));
            }
            pick.gameObject.SetActive(true); root.SetAsLastSibling();
            Tick(now);
        }
        public void Close() { pick.gameObject.SetActive(false); }
        public bool PickContains(Vector2 p) { return PickOpen && pickR.Contains(p); }

        // 판 위 누르기: 판 안이면 고름(쉬는 중이면 아무 일 없음), 판 밖이면 닫음. 받았으면 참
        public bool Tap(Vector2 p, int me, BoardRects L, float now)
        {
            if (!PickOpen) return false;
            if (!pickR.Contains(p)) { Close(); return false; }
            int i = btnR.FindIndex(r => r.Contains(p));
            if (i >= 0) Choose(i, me, L, now);
            return true;
        }
        public bool Choose(int i, int me, BoardRects L, float now)
        {
            if (i < 0 || i >= words.Count || now - sentAt < cool) return false;
            sentAt = now; Close();
            ShowPop(me, true, i, L, now);
            Send?.Invoke(i);
            return true;
        }
        // 상대 기기에서 온 것: 번호만 믿고, 너무 잦으면 버린다
        public bool Recv(int i, int foe, BoardRects L, float now)
        {
            if (i < 0 || i >= words.Count || now - gotAt < 1f) return false;
            gotAt = now; ShowPop(foe, false, i, L, now);
            return true;
        }

        // 그 사람의 깃발 가운데, 가운데 띠 쪽으로 반쯤 걸쳐(띠의 한가운데는 넘지 않음). 같은 사람의 앞 것은 바로 바꾼다
        void ShowPop(int who, bool bottom, int i, BoardRects L, float now)
        {
            foreach (var p in live.Where(p => p.who == who).ToList()) { Kill(p.node.gameObject); live.Remove(p); }
            var plate = bottom ? L.plateMe : L.plateOpp;
            float w = 150, h = 118, mid = L.midbar.center.y;
            float x = Mathf.Clamp(plate.center.x - w / 2, 8, L.canvas.x - w - 8);
            float y = bottom ? Mathf.Max(plate.y - h * .55f, mid) : Mathf.Min(plate.yMax - h * .45f, mid - h);
            var node = Gfx.Node(pops, "Pop" + who); Gfx.Place(node, new Rect(x, y, w, h));
            var bg = Gfx.Image(node, "Bg", Gfx.Rounded(), new Color(.05f, .05f, .09f, .92f)); Gfx.Fill(bg.rectTransform);
            Gfx.Outline(bg.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .55f));
            var img = Gfx.Image(node, "Art", ArtLib.Emote(i), Color.white, true); Gfx.Place(img.rectTransform, new Rect((w - 76) / 2, 6, 76, 76));
            var t = Gfx.Text(node, "Word", Theme.Body, 16, Theme.GoldHi, TextAlignmentOptions.Center); t.text = words[i]; t.fontStyle = FontStyles.Bold;
            Gfx.Place(t.rectTransform, new Rect(4, h - 32, w - 8, 26));
            live.Add(new Pop { node = node, until = now + show, who = who });
            Sfx.Play("pick");
        }

        public void Tick(float now)
        {
            for (int k = live.Count - 1; k >= 0; k--)
            {
                var p = live[k]; float left = p.until - now;
                if (left <= 0) { Kill(p.node.gameObject); live.RemoveAt(k); continue; }
                float a = Mathf.Clamp01(left / .35f) * Mathf.Clamp01((show - left) / .2f);
                var cg = p.node.GetComponent<CanvasGroup>(); if (cg == null) cg = p.node.gameObject.AddComponent<CanvasGroup>(); cg.alpha = a; cg.blocksRaycasts = false;
            }
            if (PickOpen) { bool ok = now - sentAt >= cool; foreach (var b in btns) b.color = new Color(1, 1, 1, ok ? 1 : .35f); }
        }
        static void Kill(GameObject g) { if (Application.isPlaying) UnityEngine.Object.Destroy(g); else UnityEngine.Object.DestroyImmediate(g); }
        public void Clear() { Close(); foreach (var p in live) if (p.node != null) Kill(p.node.gameObject); live.Clear(); }
    }
}
