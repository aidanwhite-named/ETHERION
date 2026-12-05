using System.Linq;
using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using TMPro;
using Newtonsoft.Json.Linq;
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
        protected bool NoLang;   // 7단계: 이 판의 Txt 글은 말을 바꾸지 않음(연대기 · 카일란 — 웹 cr-overlay · kl-overlay data-i18n-skip)
        protected TMP_Text Txt(Transform p, Rect r, string text, float size, Color c, TextAlignmentOptions al = TextAlignmentOptions.MidlineLeft, bool wrap = false)
        {
            // 한 줄 글은 넘치면 … — 단, 칸 높이가 줄 높이보다 작으면 TMP가 줄을 통째로 숨기므로 높이를 줄 높이까지 늘린다(가운데 맞춤)
            float need = size * 1.6f; if (!wrap && r.height < need) r = new Rect(r.x, r.y - (need - r.height) / 2, r.width, need);
            var t = Gfx.Text(p, "T", Theme.Body, size, c, al); Gfx.Place(t.rectTransform, r); if (NoLang) Lang.Skip(t); t.text = text;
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
            float w = t.Pref(text).x + 16;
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
        protected static float Measure(Transform win, string s) { var t = Gfx.Text(win, "M", Theme.Body, 15, Color.white, TextAlignmentOptions.Center); float w = t.Pref(s).x; if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject); else UnityEngine.Object.DestroyImmediate(t.gameObject); return w; }
        protected static float Height(Transform holder, string s, float size, float w)
        {
            var t = Gfx.Text(holder, "M", Theme.Body, size, Color.white, TextAlignmentOptions.TopLeft);
            t.textWrappingMode = TextWrappingModes.Normal;
            float h = t.Pref(s, w, 0).y;
            if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject); else UnityEngine.Object.DestroyImmediate(t.gameObject);
            return Mathf.Ceil(h) + 2;
        }
        protected static Color Col(string hex, Color d) { Color c; return hex != null && ColorUtility.TryParseHtmlString(hex, out c) ? c : d; }

        // 읽을거리 블록 한 줄(tools/unity/export_read.js 꼴) — add(높이, 그리기, 뒤 간격)로 쌓는다. 책 · 지도 옆 칸이 함께 쓴다
        protected void Block(JObject b, Transform holder, float w, Action<float, Action<Transform, float>, float> add, float X = 32)
        {
            if (b["h"] != null)
            {
                int lv = b.Value<int?>("lv") ?? 3; string s = (string)b["h"]; float size = lv <= 3 ? 20 : 17;
                var col = Col((string)b["color"], lv <= 3 ? Theme.GoldHi : Theme.Gold);
                float h = Height(holder, s, size, w);
                add(6, (p, yy) => { }, 0);
                add(h, (p, yy) => { var t = Txt(p, new Rect(X, yy, w, h), s, size, col, TextAlignmentOptions.TopLeft, true); t.fontStyle = FontStyles.Bold; }, 8);
                return;
            }
            if (b["p"] != null)
            {
                string s = (string)b["p"], k = (string)b["k"];
                if (k == "tip" || k == "note")
                {
                    var accent = k == "tip" ? Theme.Ether : Theme.Warn; float h = Height(holder, s, 14, w - 36) + 18;
                    add(h, (p, yy) => { Box(p, new Rect(X, yy, w, h), new Color(accent.r * .12f, accent.g * .12f, accent.b * .14f, .9f), new Color(accent.r, accent.g, accent.b, .45f)); Box(p, new Rect(X, yy, 4, h), accent); Txt(p, new Rect(X + 22, yy + 9, w - 36, h - 18), s, 14, Theme.Ink, TextAlignmentOptions.TopLeft, true); }, 12);
                    return;
                }
                float size = k == "lead" ? 17 : k == "cap" || k == "muted" ? 13 : k == "num" ? 13 : 15;
                var c = k == "num" ? Theme.Gold : k == "cap" || k == "muted" ? Theme.Ink2 : Theme.Ink;
                float hh = Height(holder, s, size, w);
                add(hh, (p, yy) => { var t = Txt(p, new Rect(X, yy, w, hh), s, size, c, TextAlignmentOptions.TopLeft, true); t.lineSpacing = 8; if (k == "cap") t.fontStyle = FontStyles.Italic; }, k == "lead" ? 14 : 10);
                return;
            }
            if (b["li"] is JArray li)
            {
                bool ol = b.Value<bool?>("ol") == true; int n = 0;
                foreach (var it in li)
                {
                    string s = (string)it; n++; string mark = ol ? n + "." : "•"; float h = Height(holder, s, 15, w - 30);
                    add(h, (p, yy) => { Txt(p, new Rect(X, yy, 24, 22), mark, 15, Theme.Gold, TextAlignmentOptions.TopRight); var t = Txt(p, new Rect(X + 30, yy, w - 30, h), s, 15, Theme.Ink, TextAlignmentOptions.TopLeft, true); t.lineSpacing = 6; }, 6);
                }
                add(0, (p, yy) => { }, 6);
                return;
            }
            if (b["rows"] is JArray rows)
            {
                var R = rows.OfType<JArray>().Select(a => a.Select(x => (string)x).ToList()).ToList();
                bool colored = R.All(a => a.Count == 3 && a[2] != null && a[2].StartsWith("#"));
                bool grid = !colored && R.Any(a => a.Count >= 3);
                if (grid)
                {
                    int cols = R.Max(a => a.Count); float cw = w / cols;
                    for (int ri = 0; ri < R.Count; ri++)
                    {
                        var a = R[ri]; bool head = ri == 0; float h = Mathf.Max(28, a.Select((s, ci) => Height(holder, s ?? "", 14, cw - 16)).Max() + 10);
                        add(h, (p, yy) =>
                        {
                            Box(p, new Rect(X, yy, w, h), head ? new Color(.2f, .16f, .08f, .9f) : ri % 2 == 0 ? new Color(.08f, .09f, .12f, .8f) : new Color(.06f, .065f, .09f, .8f));
                            for (int ci = 0; ci < a.Count; ci++) { var t = Txt(p, new Rect(X + ci * cw + 8, yy + 5, cw - 16, h - 10), a[ci] ?? "", 14, head ? Theme.GoldHi : Theme.Ink, TextAlignmentOptions.MidlineLeft, true); if (head) t.fontStyle = FontStyles.Bold; }
                        }, 2);
                    }
                    add(0, (p, yy) => { }, 10);
                    return;
                }
                float hw = Mathf.Min(220, w * .3f);
                for (int ri = 0; ri < R.Count; ri++)
                {
                    var a = R[ri]; string hd = a.Count > 0 ? a[0] : "", bd = a.Count > 1 ? a[1] : ""; var col = colored ? Col(a[2], Theme.Gold) : Theme.Gold;
                    float h = Mathf.Max(Height(holder, hd, 14, hw - 24), Height(holder, bd, 14, w - hw - 20)) + 14;
                    add(h, (p, yy) =>
                    {
                        Box(p, new Rect(X, yy, w, h), ri % 2 == 0 ? new Color(.08f, .09f, .12f, .82f) : new Color(.06f, .065f, .09f, .82f));
                        Box(p, new Rect(X, yy, 3, h), new Color(col.r, col.g, col.b, colored ? 1 : .55f));
                        var t = Txt(p, new Rect(X + 14, yy + 7, hw - 24, h - 14), hd, 14, colored ? col : Theme.GoldHi, TextAlignmentOptions.TopLeft, true); if (!hd.Contains("<b>")) t.fontStyle = FontStyles.Bold;
                        Txt(p, new Rect(X + hw, yy + 7, w - hw - 12, h - 14), bd, 14, Theme.Ink, TextAlignmentOptions.TopLeft, true).lineSpacing = 6;
                    }, 2);
                }
                add(0, (p, yy) => { }, 10);
                return;
            }
            if (b["quote"] != null)
            {
                string s = (string)b["quote"], who = (string)b["who"]; float h = Height(holder, s, 16, w - 120) + (who != null ? 28 : 6) + 16;
                add(h, (p, yy) =>
                {
                    Box(p, new Rect(X + 40, yy, 2, h), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .6f));
                    var t = Txt(p, new Rect(X + 60, yy + 8, w - 120, h - 36), s, 16, Theme.GoldHi, TextAlignmentOptions.TopLeft, true); t.fontStyle = FontStyles.Italic; t.lineSpacing = 8;
                    if (who != null) Txt(p, new Rect(X + 60, yy + h - 26, w - 120, 20), "— " + who, 13, Theme.Ink2, TextAlignmentOptions.MidlineRight);
                }, 14);
                return;
            }
            if (b["fig"] is JArray fig)
            {
                var lines = fig.Select(x => (string)x).ToList(); float lh = lines.Sum(s => Height(holder, s, 14, w - 40) + 4) + 20;
                add(lh, (p, yy) =>
                {
                    Box(p, new Rect(X, yy, w, lh), new Color(.04f, .05f, .08f, .95f), Theme.LineGold);
                    float ly = yy + 10; foreach (var s in lines) { float h = Height(p, s, 14, w - 40); Txt(p, new Rect(X + 20, ly, w - 40, h), s, 14, Theme.Ink2, TextAlignmentOptions.TopLeft, true); ly += h + 4; }
                }, 12);
            }
        }

        protected static bool In(Hot h, Vector2 p)
        {
            if (h.s == null) return h.r.Contains(p);
            if (!h.s.clip.Contains(p)) return false;
            return h.r.Contains(new Vector2(p.x - h.s.clip.x, p.y - h.s.clip.y + h.s.scroll));
        }
    }
}
