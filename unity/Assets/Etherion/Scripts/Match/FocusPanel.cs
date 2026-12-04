using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 7: 크게 보기 + 고른 카드 단추(내기 · 결정화 · 소각 · 취소). 자리는 BoardRects.zoom(상대 줄 오른쪽).
    //   단추는 UGUI Button이 아니라 PrepInput이 좌표로 찾는다(TapAt) — 보드 누르기와 한 곳에서 처리하려고.
    public sealed class FocusPanel
    {
        readonly RectTransform root, btnRow;
        CardView card;
        readonly List<(Tap tap, Image bg, TMP_Text t)> buttons = new List<(Tap, Image, TMP_Text)>();
        Rect area;

        public FocusPanel(RectTransform parent)
        {
            root = Gfx.Node(parent, "Focus");
            btnRow = Gfx.Node(root, "Buttons");
            root.gameObject.SetActive(false);
        }

        public bool Visible { get { return root.gameObject.activeSelf; } }
        public string CardId { get { return card != null && Visible && card.Face != null ? card.Face.id : null; } }
        public IEnumerable<Tap> Buttons { get { foreach (var b in buttons) if (b.bg.gameObject.activeSelf) yield return b.tap; } }

        public void Hide() { root.gameObject.SetActive(false); }

        // face를 크게, taps는 아래 단추(없으면 보기만)
        public void Show(Rect zoom, CardFace face, IList<(Tap tap, string label, bool on)> taps)
        {
            root.gameObject.SetActive(true);
            float w = Mathf.Min(300, zoom.width * .62f), h = w * 1.4f;
            area = new Rect(zoom.xMax - w - 8, zoom.y + 4, w, h);
            if (card == null) card = CardView.Create(root, CardSize.Zoom);
            card.Bind(face); card.SetWidth(w);
            var r = (RectTransform)card.transform;
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(area.x, -area.y);
            Gfx.Fill(root);
            Gfx.Fill(btnRow);
            while (buttons.Count < 4)
            {
                var bg = Gfx.Image(btnRow, "Btn" + buttons.Count, Gfx.Rounded(), new Color(.1f, .09f, .07f, .96f));
                Gfx.Outline(bg.rectTransform, Theme.LineGold);
                var t = Gfx.Text(bg.rectTransform, "T", Theme.Body, 14, Theme.GoldHi, TextAlignmentOptions.Center); Gfx.Fill(t.rectTransform);
                buttons.Add((Tap.DoCancel, bg, t));
            }
            int n = taps == null ? 0 : taps.Count;
            float bw = n == 0 ? 0 : Mathf.Min(96, (w - 6 * (n - 1)) / n), total = n * bw + Mathf.Max(0, n - 1) * 6, x = area.x + (w - total) / 2;
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                bool on = i < n;
                b.bg.gameObject.SetActive(on);
                if (!on) continue;
                Gfx.Place(b.bg.rectTransform, new Rect(x + i * (bw + 6), area.yMax + 10, bw, 34));
                b.t.text = taps[i].label;
                b.t.alpha = taps[i].on ? 1 : .4f;
                buttons[i] = (taps[i].tap, b.bg, b.t);
            }
        }

        public bool Contains(Vector2 p) { return Visible && (area.Contains(p) || TapAt(p).HasValue); }

        public Tap? TapAt(Vector2 p)
        {
            if (!Visible) return null;
            foreach (var b in buttons)
            {
                if (!b.bg.gameObject.activeSelf) continue;
                var a = b.bg.rectTransform.anchoredPosition; var s = b.bg.rectTransform.sizeDelta;
                if (new Rect(a.x, -a.y, s.x, s.y).Contains(p)) return b.tap;
            }
            return null;
        }
    }

    // 알림 한 줄(toast): 가운데 띠 위에 2.4초
    public sealed class ToastView
    {
        const float Life = 2.4f, Fade = .4f;
        readonly Image bg; readonly TMP_Text text; float left;
        public ToastView(RectTransform parent)
        {
            bg = Gfx.Image(parent, "Toast", Gfx.Rounded(), new Color(.08f, .06f, .05f, .95f));
            Gfx.Outline(bg.rectTransform, Theme.Warn);
            text = Gfx.Text(bg.rectTransform, "T", Theme.Body, 16, Theme.Ink, TextAlignmentOptions.Center);
            Gfx.Fill(text.rectTransform, 16, 0, 16, 0);
            bg.gameObject.SetActive(false);
        }
        public string Text { get { return bg.gameObject.activeSelf ? text.text : null; } }
        public void Show(string s, Vector2 canvas)
        {
            text.text = s;
            float w = Mathf.Min(canvas.x - 80, text.GetPreferredValues(s).x + 48);
            Gfx.Place(bg.rectTransform, new Rect((canvas.x - w) / 2, 222, w, 42));
            bg.gameObject.SetActive(true); bg.transform.SetAsLastSibling();
            left = Life; Alpha(1);
        }
        public void Tick(float dt)
        {
            if (!bg.gameObject.activeSelf) return;
            left -= dt;
            if (left <= 0) { bg.gameObject.SetActive(false); return; }
            Alpha(Mathf.Clamp01(left / Fade));
        }
        void Alpha(float a) { var c = bg.color; c.a = .95f * a; bg.color = c; text.alpha = a; }
    }

    // 묻는 창(modal): 제목 · 글 · 단추 둘. 열려 있으면 PrepInput이 다른 입력을 받지 않는다
    public sealed class AskModal
    {
        readonly RectTransform root; readonly Image dim, panel; readonly TMP_Text title, body;
        readonly Image[] btn = new Image[2]; readonly TMP_Text[] btnT = new TMP_Text[2];
        Action<bool> done; bool[] values = new bool[2];

        public AskModal(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Ask"));
            dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .55f)); Gfx.Fill(dim.rectTransform);
            panel = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.07f, .08f, .12f, .98f));
            Gfx.Outline(panel.rectTransform, Theme.Gold);
            title = Gfx.Text(panel.rectTransform, "Title", Theme.Body, 22, Theme.GoldHi, TextAlignmentOptions.Top); title.fontStyle = FontStyles.Bold;
            body = Gfx.Text(panel.rectTransform, "Body", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.TopLeft);
            body.textWrappingMode = TextWrappingModes.Normal;
            for (int i = 0; i < 2; i++)
            {
                btn[i] = Gfx.Image(panel.rectTransform, "B" + i, Gfx.Bevel(), FlatButton.Secondary);
                Gfx.Fill(Gfx.Outline(btn[i].rectTransform, Theme.Gold).rectTransform, 0, 40 * Gfx.BevelShadow, 0, 0);
                btnT[i] = Gfx.Text(btn[i].rectTransform, "T", Theme.Body, 16, Theme.GoldHi, TextAlignmentOptions.Center); Gfx.Fill(btnT[i].rectTransform, 0, 40 * Gfx.BevelShadow + 1, 0, 0);
            }
            root.gameObject.SetActive(false);
        }

        public bool Open { get { return root.gameObject.activeSelf; } }
        public string Title { get { return title.text; } }

        // labels[i] → values[i]. primary = 강조할 단추 번호
        public void Ask(Vector2 canvas, string head, string text, string label0, bool value0, string label1, bool value1, int primary, bool danger, Action<bool> onDone)
        {
            done = onDone; values[0] = value0; values[1] = value1;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float w = 560, h = 250;
            Gfx.Place(panel.rectTransform, new Rect((canvas.x - w) / 2, (canvas.y - h) / 2, w, h));
            title.text = head; Gfx.Place(title.rectTransform, new Rect(24, 20, w - 48, 30));
            body.text = text; Gfx.Place(body.rectTransform, new Rect(28, 62, w - 56, 120));
            string[] labels = { label0, label1 };
            for (int i = 0; i < 2; i++)
            {
                Gfx.Place(btn[i].rectTransform, new Rect(w / 2 - 200 + i * 210, h - 58, 190, 40));
                btnT[i].text = labels[i];
                btn[i].color = i == primary ? FlatButton.Primary : danger && i != primary ? new Color32(0xa8, 0x34, 0x2a, 0xff) : FlatButton.Secondary;
                btnT[i].color = i == primary ? FlatButton.PrimaryInk : Theme.GoldHi;
                btnT[i].fontStyle = i == primary ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        // 좌표로 누름: 단추면 닫고 값을 돌려준다. 창 밖은 무시
        public void TapAt(Vector2 p)
        {
            if (!Open) return;
            var pa = panel.rectTransform.anchoredPosition;
            for (int i = 0; i < 2; i++)
            {
                var a = btn[i].rectTransform.anchoredPosition; var s = btn[i].rectTransform.sizeDelta;
                if (new Rect(pa.x + a.x, -pa.y - a.y, s.x, s.y).Contains(p)) { Choose(i); return; }
            }
        }

        public void Choose(int i)
        {
            if (!Open) return;
            root.gameObject.SetActive(false);
            var d = done; done = null;
            if (d != null) d(values[i]);
        }

        public void Close() { root.gameObject.SetActive(false); done = null; }
    }
}
