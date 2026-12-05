using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 11: 읽을거리 — Resources/reading.json(tools/unity/export_read.js가 js/manual.js · rulebook.js · chronicle.js의 글을 그대로 뽑음).
    //   책 셋: manual(매뉴얼 장) · rulebook(룰북 섹션) · chronicle(연대기 제1부 + 봉인된 부). 블록 꼴은 export_read.js 머리 주석.
    public sealed class Reading
    {
        public sealed class Chapter { public string id, t, en, n, sum, tease; public bool sealedPart; public List<JObject> blocks = new List<JObject>(); public string plain; }
        public readonly List<Chapter> manual = new List<Chapter>(), rulebook = new List<Chapter>(), chronicle = new List<Chapter>();
        static Reading shared;
        public static Reading Shared { get { if (shared == null) { var t = Resources.Load<TextAsset>("reading"); if (t == null) throw new Exception("Resources/reading.json 없음 — node tools/unity/export_read.js"); shared = Parse(t.text); } return shared; } }
        static readonly Regex Tags = new Regex("<[^>]+>");
        public static string Plain(string s) { return Tags.Replace(s ?? "", ""); }

        public static Reading Parse(string json)
        {
            var j = JObject.Parse(json); var r = new Reading();
            Chapter Ch(JObject o)
            {
                var c = new Chapter { id = (string)o["id"], t = (string)o["t"], en = (string)o["en"], n = (string)o["n"], sum = (string)o["sum"], tease = (string)o["tease"] };
                if (o["blocks"] is JArray a) c.blocks = a.OfType<JObject>().ToList();
                c.plain = Plain(c.t + "\n" + string.Join("\n", c.blocks.Select(b => b.ToString())));
                return c;
            }
            foreach (JObject o in (JArray)j["manual"]) r.manual.Add(Ch(o));
            foreach (JObject o in (JArray)j["rulebook"]) r.rulebook.Add(Ch(o));
            foreach (JObject o in (JArray)j["chronicle"]["chapters"]) r.chronicle.Add(Ch(o));
            foreach (JObject o in (JArray)j["chronicle"]["sealed"]) { var c = Ch(o); c.sealedPart = true; r.chronicle.Add(c); }
            return r;
        }
        public List<Chapter> Book(string k) { return k == "rulebook" ? rulebook : k == "chronicle" ? chronicle : manual; }
    }

    // 기기에 남는 읽기 상태(웹 localStorage etherion.chronicle · etherion.kailan과 같은 뜻)
    public static class ReadState
    {
        const string Cr = "etherion.chronicle", Ka = "etherion.kailan";
        static JObject Get(string k) { try { return JObject.Parse(PlayerPrefs.GetString(k, "{}")); } catch (Exception) { return new JObject(); } }
        public static HashSet<string> Read() { var o = Get(Cr); return new HashSet<string>(o["read"] is JArray a ? a.Select(x => (string)x) : Enumerable.Empty<string>()); }
        public static string Last() { return (string)Get(Cr)["at"]; }
        public static void Mark(string id)
        {
            var o = Get(Cr); var a = o["read"] as JArray ?? new JArray();
            if (!a.Any(x => (string)x == id)) a.Add(id);
            o["read"] = a; o["at"] = id; PlayerPrefs.SetString(Cr, o.ToString(Newtonsoft.Json.Formatting.None));
        }
        public static bool EighthFound { get { return Get(Ka).Value<bool?>("eighth") == true; } }
        public static void FindEighth() { var o = Get(Ka); o["eighth"] = true; PlayerPrefs.SetString(Ka, o.ToString(Newtonsoft.Json.Formatting.None)); }
    }

    // 매뉴얼 · 룰북 · 연대기 — 웹판(js/manual.js man · js/rulebook.js RulebookUI · js/chronicle.js Chronicle)의 PC 배치.
    //   왼쪽 = 책 이름 · 책 고르기(매뉴얼 · 룰북 · 연대기) · 찾기(매뉴얼 · 룰북) · 목차(연대기는 읽은 장 ✓ · 봉인된 부 자물쇠) / 오른쪽 = 장 머리 · 본문 블록 · 앞 장 · 다음 장.
    //   본문은 웹이 그린 글 그대로(숫자는 게임 상수에서). 카드 그림 · 전장 그림은 글 줄로(fig). 위 띠 아래에 그린다.
    public sealed class BookScreen : HotPanel
    {
        const float TocW = 300;
        readonly RectTransform root, page;
        readonly Image bg;
        readonly List<Hot> pageHots = new List<Hot>();
        readonly List<Scroller> pageScr = new List<Scroller>();
        readonly TextBox find;
        Vector2 canvas;
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;
        public string Kind { get; private set; } = "manual";
        public string At { get; private set; }
        string lastFind = "";
        public Action<string> Toast;

        public bool Open { get { return root != null && root.gameObject.activeSelf; } }
        public bool Typing { get { return Open && find.Visible && find.Focused; } }
        Reading R { get { return Reading.Shared; } }
        List<Reading.Chapter> Book { get { return R.Book(Kind); } }

        public BookScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Book"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .82f)); Gfx.Fill(shade.rectTransform);
            page = Gfx.Fill(Gfx.Node(root, "Page"));
            var inputs = Gfx.Fill(Gfx.Node(root, "Inputs"));
            find = new TextBox(inputs, "Find", "", "찾기 — 예: 유지비, 코인", false, 30);
            find.Show(false);
            root.gameObject.SetActive(false);
        }

        public static string Title(string k) { return k == "rulebook" ? "룰북" : k == "chronicle" ? "에테리온 연대기" : "매뉴얼"; }
        static string Eyebrow(string k) { return k == "rulebook" ? "THE RULEBOOK" : k == "chronicle" ? "CHRONICLE OF ETHERION · PART ONE" : "THE ADVENTURER'S CODEX"; }

        // kind = manual · rulebook · chronicle, at = 장 id(없으면 첫 장 · 연대기는 마지막으로 읽던 장)
        public void Show(Vector2 size, string kind, string at = null)
        {
            canvas = size;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float W = size.x, H = size.y; var s = bg.sprite;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            Go(kind, at);
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; find.Show(false); }

        public void Go(string kind, string at = null)
        {
            if (kind != Kind) { find.Value = ""; lastFind = ""; }
            Kind = kind ?? "manual";
            var L = Book;
            if (at == null && Kind == "chronicle") at = ReadState.Last();
            var c = L.FirstOrDefault(x => x.id == at) ?? L[0];
            At = c.id;
            keepScroll.Remove("body");
            if (Kind == "chronicle" && !c.sealedPart) ReadState.Mark(c.id);
            Draw();
        }

        public void Tick(float dt)
        {
            if (!Open) return;
            if (find.Visible && (find.Value ?? "") != lastFind) { lastFind = find.Value ?? ""; Draw(); }
        }

        List<Reading.Chapter> Toc()
        {
            var q = (find.Value ?? "").Trim();
            if (Kind == "chronicle" || q == "") return Book;
            return Book.Where(c => c.plain.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        public void Draw()
        {
            if (!Open) return;
            foreach (var sc in pageScr) keepScroll[sc.key] = sc.scroll;
            Kill(page); pageHots.Clear(); pageScr.Clear(); cur = pageHots; curScr = pageScr;
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 10;
            DrawToc(new Rect(14, top, TocW, H - top - 12));
            DrawPage(new Rect(14 + TocW + 12, top, W - 14 - TocW - 12 - 14, H - top - 12));
        }

        void DrawToc(Rect r)
        {
            Box(page, r, Theme.Panel, Theme.LineGold);
            Txt(page, new Rect(r.x + 18, r.y + 12, r.width - 36, 18), Eyebrow(Kind), 11, Theme.Gold);
            Txt(page, new Rect(r.x + 18, r.y + 32, r.width - 36, 34), Title(Kind), 24, Theme.GoldHi).fontStyle = FontStyles.Bold;
            float x = r.x + 16, y = r.y + 74;
            foreach (var (k, t) in new[] { ("manual", "매뉴얼"), ("rulebook", "룰북"), ("chronicle", "연대기") })
            { string kk = k; x += Chip(page, x, y, t, Kind == k, Theme.Gold, "book:" + k, () => { if (Kind != kk) { Sfx.Play("ui_click", .5f); Go(kk); } }) + 6; }
            y += 40;
            bool search = Kind != "chronicle";
            find.Show(search);
            if (search) { find.Place(new Rect(r.x + 14, y, r.width - 28, 36)); y += 46; }
            var L = Toc();
            var clip = new Rect(r.x + 8, y, r.width - 16, r.yMax - y - 10);
            if (L.Count == 0) { Txt(page, new Rect(clip.x, clip.y + 20, clip.width, 24), "찾는 말이 없습니다.", 14, Theme.Muted, TextAlignmentOptions.Center); return; }
            var read = Kind == "chronicle" ? ReadState.Read() : null;
            const float rowH = 46;
            var sc = Scroll(page, "toc:" + Kind, clip, L.Count * rowH + 6);
            float ry = 2; int i = 0;
            foreach (var c in L)
            {
                var rr = new Rect(4, ry, clip.width - 8, rowH - 4);
                bool on = c.id == At;
                Box(sc.content, rr, on ? new Color(.26f, .2f, .1f, .95f) : new Color(.06f, .07f, .1f, .7f), on ? Theme.Gold : new Color(1, 1, 1, .06f));
                string no = Kind == "chronicle" ? (c.sealedPart ? "■" : c.id == "pro" ? "서" : c.n) : (Book.IndexOf(c) + 1).ToString("00");
                Txt(sc.content, new Rect(rr.x + 8, rr.y, 40, rr.height), no, Kind == "chronicle" ? 15 : 14, c.sealedPart ? Theme.Muted : Theme.Gold, TextAlignmentOptions.Center).font = Theme.Number;
                string tt = c.sealedPart ? c.n + " <size=75%><color=#8a8577>봉인됨</color></size>" : c.t;
                Txt(sc.content, new Rect(rr.x + 52, rr.y + 4, rr.width - 80, 22), tt, 15, c.sealedPart ? Theme.Muted : on ? Theme.GoldHi : Theme.Ink);
                Txt(sc.content, new Rect(rr.x + 52, rr.y + 23, rr.width - 80, 16), c.sealedPart ? (c.en ?? "") + " · Sealed" : c.en ?? "", 11, Theme.Muted);
                if (read != null && read.Contains(c.id)) Txt(sc.content, new Rect(rr.xMax - 28, rr.y, 24, rr.height), "◆", 12, Theme.Good, TextAlignmentOptions.Center);
                string id = c.id; HotAdd("ch:" + c.id, rr, () => { if (At != id) { Sfx.Play("ui_click", .45f); Go(Kind, id); } }, sc);
                ry += rowH; i++;
            }
        }

        // ── 본문 ──
        void DrawPage(Rect r)
        {
            Box(page, r, new Color(.05f, .055f, .08f, .9f), Theme.LineGold);
            var L = Book; var c = L.FirstOrDefault(x => x.id == At) ?? L[0];
            var clip = new Rect(r.x + 8, r.y + 8, r.width - 16, r.height - 16);
            float w = clip.width - 64;
            var holder = Gfx.Node(page, "Measure"); Gfx.Place(holder, new Rect(-4000, 0, w, 10));
            float y = 26;
            var items = new List<(float y, Action<Transform, float> draw)>();
            void Add(float h, Action<Transform, float> draw, float gapAfter = 10) { items.Add((y, draw)); y += h + gapAfter; }

            if (c.sealedPart) SealedPage(c, w, Add);
            else
            {
                string brow = Kind == "chronicle" ? (c.id == "pro" ? "PROLOGUE" : "CHAPTER " + c.n + " · " + (c.en ?? "").ToUpperInvariant())
                    : (Kind == "manual" ? (L.IndexOf(c) + 1).ToString("00") + " · " : "") + (c.en ?? "").ToUpperInvariant();
                Add(18, (p, yy) => Txt(p, new Rect(32, yy, w, 18), brow, 12, Theme.Gold), 4);
                string head = Kind == "chronicle" && c.id != "pro" ? "<color=#d9b46a>" + c.n + "</color>  " + c.t : c.t;
                Add(40, (p, yy) => { var t = Txt(p, new Rect(32, yy, w, 40), head, 30, Theme.GoldHi); t.fontStyle = FontStyles.Bold; }, 4);
                Add(2, (p, yy) => Box(p, new Rect(32, yy, Mathf.Min(w, 360), 2), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .5f)), 16);
                if (Kind == "rulebook" && !string.IsNullOrEmpty(c.sum)) { float h = Height(holder, c.sum, 14, w); Add(h, (p, yy) => Txt(p, new Rect(32, yy, w, h), c.sum, 14, Theme.Ink2, TextAlignmentOptions.TopLeft, true), 14); }
                bool eighth = ReadState.EighthFound;
                foreach (var b in c.blocks)
                {
                    if (b.Value<bool?>("eighth") == true && !eighth) continue;
                    Block(b, holder, w, Add);
                }
                y += 16;
                Pager(c, L, w, Add);
            }
            if (Application.isPlaying) UnityEngine.Object.Destroy(holder.gameObject); else UnityEngine.Object.DestroyImmediate(holder.gameObject);
            var sc = Scroll(page, "body", clip, y + 20);
            foreach (var it in items) it.draw(sc.content, it.y);
            bodyScroller = sc;
            foreach (var h in pendingHots) HotAdd(h.key, h.r, h.a, sc);
            pendingHots.Clear();
        }
        Scroller bodyScroller;
        readonly List<Hot> pendingHots = new List<Hot>();

        static float Height(Transform holder, string s, float size, float w)
        {
            var t = Gfx.Text(holder, "M", Theme.Body, size, Color.white, TextAlignmentOptions.TopLeft);
            t.textWrappingMode = TextWrappingModes.Normal;
            float h = t.GetPreferredValues(s, w, 0).y;
            if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject); else UnityEngine.Object.DestroyImmediate(t.gameObject);
            return Mathf.Ceil(h) + 2;
        }
        static Color Col(string hex, Color d) { Color c; return hex != null && ColorUtility.TryParseHtmlString(hex, out c) ? c : d; }

        void Block(JObject b, Transform holder, float w, Action<float, Action<Transform, float>, float> add)
        {
            const float X = 32;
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
                float size = k == "lead" ? 17 : k == "cap" || k == "muted" ? 13 : 15;
                var c = k == "cap" || k == "muted" ? Theme.Ink2 : Theme.Ink;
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

        void Pager(Reading.Chapter c, List<Reading.Chapter> L, float w, Action<float, Action<Transform, float>, float> add)
        {
            int i = L.IndexOf(c); var prev = i > 0 ? L[i - 1] : null; var next = i + 1 < L.Count ? L[i + 1] : null;
            float bw = Mathf.Min(320, (w - 20) / 2);
            add(58, (p, yy) =>
            {
                if (prev != null) { var r = new Rect(32, yy, bw, 54); PageBtn(p, r, "← 앞 장", prev.sealedPart ? prev.n : prev.t, "prev", () => Go(Kind, prev.id), false); }
                if (next != null) { var r = new Rect(32 + w - bw, yy, bw, 54); PageBtn(p, r, (next.sealedPart ? "다음 부" : "다음 장") + " →", next.sealedPart ? next.n + " · 봉인됨" : next.t, "next", () => Go(Kind, next.id), true); }
            }, 10);
            if (Kind == "manual" || Kind == "chronicle")
                add(24, (p, yy) => Txt(p, new Rect(32, yy, w, 22), Kind == "manual" ? "— 끝 —  <size=80%><color=#8a8577>모든 이름은 가칭입니다.</color></size>" : "", 13, Theme.Muted, TextAlignmentOptions.Center), 0);
        }
        void PageBtn(Transform p, Rect r, string small, string big, string key, Action a, bool right)
        {
            Box(p, r, new Color(.1f, .09f, .07f, .95f), Theme.LineGold);
            var al = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            Txt(p, new Rect(r.x + 14, r.y + 6, r.width - 28, 18), small, 12, Theme.Gold, al);
            Txt(p, new Rect(r.x + 14, r.y + 24, r.width - 28, 24), big, 16, Theme.Ink, al);
            pendingHots.Add(new Hot { key = key, r = r, a = () => { Sfx.Play("ui_tab", .5f); a(); } });
        }

        float SealedPage(Reading.Chapter c, float w, Action<float, Action<Transform, float>, float> add)
        {
            float y0 = 0;
            add(60, (p, yy) => { }, 0);
            add(20, (p, yy) => Txt(p, new Rect(32, yy, w, 20), (c.en ?? "").ToUpperInvariant() + " · SEALED", 12, Theme.Gold, TextAlignmentOptions.Center), 6);
            add(48, (p, yy) => { var t = Txt(p, new Rect(32, yy, w, 48), c.n, 36, Theme.GoldHi, TextAlignmentOptions.Center); t.fontStyle = FontStyles.Bold; }, 4);
            add(30, (p, yy) => Txt(p, new Rect(32, yy, w, 30), "<color=#3a3a44>■■■ ■■</color>", 26, Theme.Muted, TextAlignmentOptions.Center), 18);
            add(110, (p, yy) =>
            {
                var r = new Rect(32 + w / 2 - 46, yy, 92, 104);
                Box(p, new Rect(r.x + 18, r.y, 56, 50), new Color(0, 0, 0, 0), Theme.GoldDeep);
                Box(p, new Rect(r.x, r.y + 36, 92, 68), new Color(.24f, .18f, .08f, .98f), Theme.Gold);
                Txt(p, new Rect(r.x, r.y + 50, 92, 40), "◆", 26, Theme.GoldHi, TextAlignmentOptions.Center);
                pendingHots.Add(new Hot { key = "lock", r = r, a = () => { Sfx.Play("ui_toggle", .6f); Toast?.Invoke("이 기록은 아직 봉인되어 있습니다."); } });
            }, 18);
            add(26, (p, yy) => { var t = Txt(p, new Rect(32, yy, w, 26), "“" + c.tease + "”", 18, Theme.GoldHi, TextAlignmentOptions.Center); t.fontStyle = FontStyles.Italic; }, 12);
            add(44, (p, yy) => Txt(p, new Rect(32, yy, w, 44), "이 기록은 아직 봉인되어 있다.\n다음 이야기가 열리는 날, 이 자물쇠가 풀린다.", 14, Theme.Ink2, TextAlignmentOptions.Center, true), 8);
            add(20, (p, yy) => Txt(p, new Rect(32, yy, w, 20), "To be continued", 13, Theme.Muted, TextAlignmentOptions.Center).font = Theme.Number, 20);
            var last = R.chronicle.LastOrDefault(x => !x.sealedPart);
            add(44, (p, yy) =>
            {
                var r = new Rect(32 + w / 2 - 140, yy, 280, 42);
                Box(p, r, new Color(.1f, .09f, .07f, .95f), Theme.LineGold);
                Txt(p, r, "← 제1부의 마지막 장으로", 15, Theme.Ink, TextAlignmentOptions.Center);
                if (last != null) pendingHots.Add(new Hot { key = "back", r = r, a = () => Go("chronicle", last.id) });
            }, 10);
            return y0;
        }

        // ── 누르기 · 굴리기 ──
        Scroller ScrollerAt(Vector2 p) { foreach (var s in pageScr) if (s.clip.Contains(p)) return s; return null; }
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
            for (int i = pageHots.Count - 1; i >= 0; i--) if (In(pageHots[i], p)) { pageHots[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            if (Typing) return true;
            var L = Book; int i = L.FindIndex(x => x.id == At);
            if (kbd.rightArrowKey.wasPressedThisFrame && i + 1 < L.Count) { Go(Kind, L[i + 1].id); return true; }
            if (kbd.leftArrowKey.wasPressedThisFrame && i > 0) { Go(Kind, L[i - 1].id); return true; }
            if (bodyScroller != null)
            {
                float step = 0;
                if (kbd.pageDownKey.wasPressedThisFrame || kbd.spaceKey.wasPressedThisFrame) step = bodyScroller.clip.height * .85f;
                if (kbd.pageUpKey.wasPressedThisFrame) step = -bodyScroller.clip.height * .85f;
                if (kbd.downArrowKey.wasPressedThisFrame) step = 60; if (kbd.upArrowKey.wasPressedThisFrame) step = -60;
                if (kbd.homeKey.wasPressedThisFrame) step = -1e6f; if (kbd.endKey.wasPressedThisFrame) step = 1e6f;
                if (step != 0) { bodyScroller.scroll += step; bodyScroller.Clamp(); return true; }
            }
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
        public void SetFind(string q) { find.Value = q; lastFind = q; Draw(); }
        public string PageText { get { return string.Join("\n", page.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public float BodyHeight { get { return bodyScroller != null ? bodyScroller.height : 0; } }
    }
}
