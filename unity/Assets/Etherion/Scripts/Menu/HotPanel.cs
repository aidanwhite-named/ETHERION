using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 메뉴 화면 바탕(교역소 · 수첩): 그릴 때마다 조각을 새로 만들고, 누를 자리(Hot)를 함께 적어 둔다.
    //   좌표는 모두 부모 왼쪽 위 기준(Gfx.Place). 굴림 칸(Scroller) 안의 자리는 칸 안 좌표 + 굴린 양으로 맞춘다.
    public abstract class HotPanel
    {
        protected readonly GameData D;
        protected List<Hot> cur; protected List<Scroller> curScr;
        protected readonly Dictionary<string, float> keepScroll = new Dictionary<string, float>();
        protected HotPanel(GameData d) { D = d; }

        protected sealed class Scroller { public string key; public Rect clip; public RectTransform content; public float scroll, height; public void Clamp() { scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, height - clip.height)); content.anchoredPosition = new Vector2(0, scroll); } }
        protected sealed class Hot { public string key; public Rect r; public Scroller s; public Action a; }
        protected static void Kill(RectTransform r) { for (int i = r.childCount - 1; i >= 0; i--) { var g = r.GetChild(i).gameObject; if (Application.isPlaying) { g.SetActive(false); UnityEngine.Object.Destroy(g); } else UnityEngine.Object.DestroyImmediate(g); } }
        protected static string Esc(string s) { return LobbyChat.Plain(s ?? ""); }
        protected static string Hex(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }
        protected Color GradeColor(string g) { Color c; return g != null && D.T.GRADES.ContainsKey(g) && ColorUtility.TryParseHtmlString(D.T.GRADES[g].color ?? "", out c) ? c : Theme.Gold; }
        protected Image Box(Transform p, Rect r, Color c, Color? line = null)
        {
            var i = Gfx.Image(p, "Box", Gfx.Rounded(), c); Gfx.Place(i.rectTransform, r);
            if (line != null) Gfx.Outline(i.rectTransform, line.Value);
            return i;
        }
        protected TMP_Text Txt(Transform p, Rect r, string text, float size, Color c, TextAlignmentOptions al = TextAlignmentOptions.MidlineLeft, bool wrap = false)
        {
            // 한 줄 글은 넘치면 … — 단, 칸 높이가 줄 높이보다 작으면 TMP가 줄을 통째로 숨기므로 높이를 줄 높이까지 늘린다(가운데 맞춤)
            float need = size * 1.6f; if (!wrap && r.height < need) r = new Rect(r.x, r.y - (need - r.height) / 2, r.width, need);
            var t = Gfx.Text(p, "T", Theme.Body, size, c, al); Gfx.Place(t.rectTransform, r); t.text = text;
            if (wrap) t.textWrappingMode = TextWrappingModes.Normal; else t.overflowMode = TextOverflowModes.Ellipsis;
            return t;
        }
        protected void HotAdd(string key, Rect r, Action a, Scroller s = null) { cur.Add(new Hot { key = key, r = r, s = s, a = a }); }
        protected FlatButton Btn(Transform p, Rect r, string text, bool primary, bool enabled, string key, Action a, Scroller s = null, float size = 15)
        {
            var b = new FlatButton(p, "B_" + key, text, size); b.Place(r); b.Enabled = enabled; b.Style(primary);
            if (enabled) HotAdd(key, r, a, s);
            return b;
        }
        protected float Chip(Transform p, float x, float y, string text, bool on, Color accent, string key, Action a, Scroller s = null, float h = 28, bool enabled = true)
        {
            var c = new FilterChip(p, "C_" + key, 13); float w = c.Want(text); c.Enabled = enabled; c.Place(new Rect(x, y, w, h)); c.Style(on, accent);
            if (enabled) HotAdd(key, new Rect(x, y, w, h), a, s);
            return w;
        }
        protected TMP_Text Tag(Transform p, float x, float y, string text, Color c)
        {
            var t = Gfx.Text(p, "Tag", Theme.Body, 12, c, TextAlignmentOptions.Center); t.text = text;
            float w = t.GetPreferredValues(text).x + 16;
            var b = Box(p, new Rect(x, y, w, 22), new Color(c.r * .25f, c.g * .22f, c.b * .18f, .95f), new Color(c.r, c.g, c.b, .8f));
            t.transform.SetParent(b.transform, false); Gfx.Fill(t.rectTransform);
            return t;
        }
        protected Scroller Scroll(Transform p, string key, Rect clip, float height)
        {
            var node = Gfx.Node(p, "Clip_" + key); Gfx.Place(node, clip); node.gameObject.AddComponent<RectMask2D>();
            var hit = Gfx.Image(node, "Hit", null, new Color(0, 0, 0, 0)); Gfx.Fill(hit.rectTransform);
            var content = Gfx.Node(node, "Content"); Gfx.Place(content, new Rect(0, 0, clip.width, Mathf.Max(height, clip.height)));
            var s = new Scroller { key = key, clip = clip, content = content, height = height };
            float k; if (keepScroll.TryGetValue(key, out k)) s.scroll = k;
            s.Clamp(); curScr.Add(s);
            return s;
        }
        protected CardView Card(Transform p, float x, float y, float w, string id, int n = 1, string minusKey = null, Action minus = null, Scroller s = null, string tag = null, float alpha = 1)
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
        protected static float Measure(Transform win, string s) { var t = Gfx.Text(win, "M", Theme.Body, 15, Color.white, TextAlignmentOptions.Center); float w = t.GetPreferredValues(s).x; if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject); else UnityEngine.Object.DestroyImmediate(t.gameObject); return w; }
        protected static bool In(Hot h, Vector2 p)
        {
            if (h.s == null) return h.r.Contains(p);
            if (!h.s.clip.Contains(p)) return false;
            return h.r.Contains(new Vector2(p.x - h.s.clip.x, p.y - h.s.clip.y + h.s.scroll));
        }
    }
}
