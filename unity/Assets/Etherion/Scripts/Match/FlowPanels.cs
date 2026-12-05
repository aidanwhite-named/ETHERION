using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.State;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 8: 판 흐름 화면 조각 — 단계 띠 · 멀리건 창 · 결과 창, 그리고 좌표 입력 도우미.
    //   단추는 모두 좌표로 찾는다(PrepInput과 같은 방식).

    // 마우스 · 손가락 한 프레임(Canvas 왼쪽 위 좌표)
    public struct PointerFrame
    {
        public Vector2 at; public bool down, up, held, touch, any;
        public static PointerFrame Read(RectTransform board)
        {
            var f = new PointerFrame();
            var t = Touchscreen.current;
            if (t != null && (t.primaryTouch.press.isPressed || t.primaryTouch.press.wasReleasedThisFrame))
            {
                var pt = t.primaryTouch;
                f.at = ToCanvas(board, pt.position.ReadValue()); f.touch = true; f.any = true;
                f.down = pt.press.wasPressedThisFrame; f.up = pt.press.wasReleasedThisFrame; f.held = pt.press.isPressed;
                return f;
            }
            var m = Mouse.current;
            if (m == null) return f;
            f.at = ToCanvas(board, m.position.ReadValue()); f.any = true;
            f.down = m.leftButton.wasPressedThisFrame; f.up = m.leftButton.wasReleasedThisFrame; f.held = m.leftButton.isPressed;
            return f;
        }

        public static Vector2 ToCanvas(RectTransform r, Vector2 screen)
        {
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(r, screen, null, out local);
            var size = r.rect.size;
            return new Vector2(local.x + size.x * r.pivot.x, size.y * (1 - r.pivot.y) - local.y);
        }
    }

    // 좌표로 누르는 단추
    public sealed class FlatButton
    {
        public readonly Image bg; public readonly TMP_Text label;
        public bool Enabled = true;
        public FlatButton(Transform parent, string name, string text, float size = 16)
        {
            bg = Gfx.Image(parent, name, Gfx.Bevel(), Secondary);
            line = Gfx.Outline(bg.rectTransform, Theme.Gold);
            label = Gfx.Text(bg.rectTransform, "T", Theme.Body, size, Theme.GoldHi, TextAlignmentOptions.Center);
            label.text = text; Gfx.Fill(label.rectTransform); Lang.Fit(label);
        }
        readonly Image line;
        // 6단계: 입체 단추(Gfx.Bevel) — 주 단추 = 밝은 금(위) → 짙은 금(아래) · 짙은 갈색 굵은 글, 보조 = 청동빛 밤색 · 금 테 · 밝은 금 글
        public static readonly Color Primary = new Color32(0xff, 0xcf, 0x6a, 0xff), Secondary = new Color32(0x5c, 0x45, 0x2a, 0xff);
        public static readonly Color PrimaryInk = new Color32(0x2e, 0x1b, 0x04, 0xff);
        public void Place(Rect a)
        {
            Gfx.Place(bg.rectTransform, a);
            float sh = a.height * Gfx.BevelShadow;   // 그림자 몫을 빼고 테 · 글을 몸통에
            Gfx.Fill(line.rectTransform, 0, sh, 0, 0);
            if (label.rectTransform.anchorMin == Vector2.zero && label.rectTransform.anchorMax == Vector2.one) Gfx.Fill(label.rectTransform, 0, sh + 1, 0, 0);
        }
        public void Style(bool primary)
        {
            bg.color = Enabled ? (primary ? Primary : Secondary) : (primary ? new Color(.55f, .48f, .36f, 1) : new Color(.26f, .23f, .2f, 1));
            line.color = primary ? new Color32(0xff, 0xec, 0xb0, 0xff) : new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .85f);
            label.color = primary ? PrimaryInk : Theme.GoldHi;
            label.fontStyle = primary ? FontStyles.Bold : FontStyles.Normal;
            label.alpha = Enabled ? 1 : .45f;
        }
        // 옅은 단추(위 띠의 설정 · 소리처럼 자주 안 누르는 것): 어두운 반투명 판 · 가는 금 테 · 금 글/그림
        public void Ghost()
        {
            bg.sprite = Gfx.Rounded(); bg.type = Image.Type.Sliced;
            bg.color = new Color(.05f, .055f, .085f, .55f);
            Gfx.Fill(line.rectTransform);
            line.color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .45f);
            label.color = Theme.Gold; label.fontStyle = FontStyles.Normal; label.alpha = 1;
        }
        public bool Visible { get { return bg.gameObject.activeInHierarchy; } }
        // 부모 기준 왼쪽 위 좌표로 맞았나(offset = 부모의 왼쪽 위 자리)
        public bool Hit(Vector2 p, Vector2 offset)
        {
            if (!Visible || !Enabled) return false;
            var a = bg.rectTransform.anchoredPosition; var s = bg.rectTransform.sizeDelta;
            return new Rect(offset.x + a.x, offset.y - a.y, s.x, s.y).Contains(p);
        }
    }

    // 단계 띠(phaseBanner GJ:1480): 가로로 펴지며 나옴(18%) · 머묾 · 커지며 사라짐(22%)
    public sealed class PhaseBanner
    {
        readonly RectTransform root; readonly Image band, icon; readonly TMP_Text title, sub;
        float t, total, tIn, tOut;
        public PhaseBanner(RectTransform parent)
        {
            root = Gfx.Node(parent, "Banner");
            band = Gfx.Image(root, "Band", null, new Color(.03f, .03f, .05f, .82f)); Gfx.Fill(band.rectTransform);
            var lt = Gfx.Image(root, "LineT", null, Theme.Gold); Gfx.Place(lt.rectTransform, new Rect(0, 0, 0, 0));
            lt.rectTransform.anchorMin = new Vector2(0, 1); lt.rectTransform.anchorMax = Vector2.one; lt.rectTransform.pivot = new Vector2(.5f, 1); lt.rectTransform.sizeDelta = new Vector2(0, 2); lt.rectTransform.anchoredPosition = Vector2.zero;
            var lb = Gfx.Image(root, "LineB", null, Theme.Gold);
            lb.rectTransform.anchorMin = Vector2.zero; lb.rectTransform.anchorMax = new Vector2(1, 0); lb.rectTransform.pivot = new Vector2(.5f, 0); lb.rectTransform.sizeDelta = new Vector2(0, 2); lb.rectTransform.anchoredPosition = Vector2.zero;
            icon = Gfx.Image(root, "Icon", null, Color.white, true);
            title = Gfx.Text(root, "Title", Theme.Title, 54, Theme.GoldHi, TextAlignmentOptions.Center);
            sub = Gfx.Text(root, "Sub", Theme.Body, 18, Theme.Ink, TextAlignmentOptions.Center);
            root.gameObject.SetActive(false);
        }
        public bool Active { get { return root.gameObject.activeSelf; } }
        public string Title { get { return Active ? title.text : null; } }
        public float Left { get { return Active ? total - t : 0; } }

        public void Show(Banner b, Vector2 canvas, float baseMs)
        {
            float ms = Pace.Banner(baseMs) * 1000;
            tIn = ms * .18f / 1000; tOut = ms * .22f / 1000; total = ms * Math.Max(1, b.hold) / 1000; t = 0;
            Color c = b.kind == "foe" ? new Color32(0xef, 0x8a, 0x7a, 0xff) : b.kind == "combat" ? new Color32(0xff, 0xb0, 0x5a, 0xff) : (Color)Theme.GoldHi;
            title.text = b.title; title.color = c;
            title.font = b.title.StartsWith("ROUND") ? Theme.Title : Theme.Body;
            title.fontStyle = b.title.StartsWith("ROUND") ? FontStyles.Normal : FontStyles.Bold;
            sub.text = b.sub ?? "";
            Gfx.Place(root, new Rect(0, canvas.y / 2 - 62, canvas.x, 124));
            root.pivot = new Vector2(.5f, .5f); root.anchoredPosition = new Vector2(canvas.x / 2, -canvas.y / 2);
            icon.sprite = b.icon == "atk" ? ArtLib.Ui("class/arms") : b.icon == "def" ? ArtLib.Ui("class/prayer") : null;
            icon.gameObject.SetActive(icon.sprite != null);
            float tw = title.Pref(b.title).x;
            Gfx.Center(title.rectTransform, canvas.x / 2 + (icon.sprite != null ? 30 : 0), 50, tw + 40, 70);
            Gfx.Center(icon.rectTransform, canvas.x / 2 - tw / 2 - 20, 50, 56, 56);
            Gfx.Center(sub.rectTransform, canvas.x / 2, 98, canvas.x * .8f, 24);
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            Apply();
        }

        public void Tick(float dt)
        {
            if (!Active) return;
            t += dt;
            if (t >= total) { root.gameObject.SetActive(false); return; }
            Apply();
        }

        void Apply()
        {
            float a, sx, s;
            if (t < tIn) { float k = t / Math.Max(.001f, tIn); a = k; sx = .2f + .8f * EaseOut(k); s = 1; }
            else if (t > total - tOut) { float k = (t - (total - tOut)) / Math.Max(.001f, tOut); a = 1 - k; sx = 1; s = 1 + .12f * k; }
            else { a = 1; sx = 1; s = 1; }
            root.localScale = new Vector3(sx * s, s, 1);
            band.color = new Color(.03f, .03f, .05f, .82f * a);
            title.alpha = a; sub.alpha = a; icon.color = new Color(1, 1, 1, a);
        }

        static float EaseOut(float k) { return 1 - (1 - k) * (1 - k); }
        public void Hide() { root.gameObject.SetActive(false); }
    }

    // 멀리건 창(mulliganUI GJ:918): 시작 핸드 · 누르면 "되돌림" · 그대로 시작 / N장 바꾸기 · 20초 시계
    public sealed class MulliganPanel
    {
        readonly RectTransform root, panel; readonly TMP_Text title, clock, desc, tip;
        readonly FlatButton keep, swap;
        readonly List<CardView> cards = new List<CardView>();
        readonly List<Image> tags = new List<Image>();
        readonly List<int> uids = new List<int>();
        readonly HashSet<int> picked = new HashSet<int>();
        public readonly Countdown Clock = Clocks.Mulligan();
        Rect pr;

        public MulliganPanel(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Mulligan"));
            var dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .6f)); Gfx.Fill(dim.rectTransform);
            var pi = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.07f, .08f, .12f, .98f)); panel = pi.rectTransform;
            Gfx.Outline(panel, Theme.Gold);
            title = Gfx.Text(panel, "Title", Theme.Body, 26, Theme.GoldHi, TextAlignmentOptions.Center); title.fontStyle = FontStyles.Bold; title.text = "시작 핸드";
            clock = Gfx.Text(panel, "Clock", Theme.Number, 20, Theme.Ink, TextAlignmentOptions.MidlineRight);
            desc = Gfx.Text(panel, "Desc", Theme.Body, 15, Theme.Ink2, TextAlignmentOptions.Center);
            desc.text = "마음에 들지 않는 카드를 눌러 고르면 덱에 되돌리고 같은 장수를 새로 뽑습니다. 한 번만 할 수 있고, 생명은 줄지 않습니다.";
            tip = Gfx.Text(panel, "Tip", Theme.Body, 13, Theme.Muted, TextAlignmentOptions.Center);
            tip.text = "기준: 1~3레벨 카드가 서너 장은 있어야 첫 턴부터 낼 수 있습니다. 에테르는 0에서 시작해 결정을 만들수록 늘어납니다.";
            keep = new FlatButton(panel, "Keep", "그대로 시작"); swap = new FlatButton(panel, "Swap", "바꾸기");
            root.gameObject.SetActive(false);
        }

        public bool Open { get { return root.gameObject.activeSelf; } }
        public IReadOnlyCollection<int> Picked { get { return picked; } }
        public string SwapLabel { get { return swap.label.text; } }

        public void Show(Match m, Player p, Vector2 canvas)
        {
            picked.Clear(); uids.Clear(); Clock.Reset();
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float w = Mathf.Min(canvas.x - 80, 1100), h = 470;
            pr = new Rect((canvas.x - w) / 2, (canvas.y - h) / 2, w, h);
            Gfx.Place(panel, pr);
            Gfx.Place(title.rectTransform, new Rect(0, 18, w, 34));
            Gfx.Place(clock.rectTransform, new Rect(w - 140, 20, 116, 30));
            Gfx.Place(desc.rectTransform, new Rect(30, 58, w - 60, 22));
            int n = p.hand.Count;
            float cw = Mathf.Min(150, (w - 60 - (n - 1) * 14) / Math.Max(1, n)), total = n * cw + (n - 1) * 14, x0 = (w - total) / 2;
            while (cards.Count < n)
            {
                cards.Add(CardView.Create(panel, CardSize.Mulligan));
                var tg = Gfx.Image(panel, "Tag" + tags.Count, Gfx.Rounded(), new Color32(0xc0, 0x45, 0x35, 0xf0));
                var tt = Gfx.Text(tg.rectTransform, "T", Theme.Body, 14, Color.white, TextAlignmentOptions.Center); tt.text = "되돌림"; tt.fontStyle = FontStyles.Bold; Gfx.Fill(tt.rectTransform);
                tags.Add(tg);
            }
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i < n;
                cards[i].gameObject.SetActive(on); tags[i].gameObject.SetActive(false);
                if (!on) continue;
                var it = p.hand[i]; uids.Add(it.uid);
                cards[i].Bind(CardFace.Of(m, it, p.idx, CardSize.Mulligan)); cards[i].SetWidth(cw);
                var r = (RectTransform)cards[i].transform;
                r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
                r.anchoredPosition = new Vector2(x0 + i * (cw + 14), -96);
                r.localScale = Vector3.one;
                Gfx.Place(tags[i].rectTransform, new Rect(x0 + i * (cw + 14) + cw / 2 - 34, 96 + cw * 1.4f - 30, 68, 24));
            }
            Gfx.Place(tip.rectTransform, new Rect(30, h - 104, w - 60, 20));
            keep.Place(new Rect(w / 2 - 210, h - 66, 200, 44)); swap.Place(new Rect(w / 2 + 10, h - 66, 200, 44));
            Update();
        }

        void Update()
        {
            swap.label.text = picked.Count > 0 ? picked.Count + "장 바꾸기" : "바꾸기";
            swap.Enabled = picked.Count > 0;
            keep.Style(false); swap.Style(true);
            for (int i = 0; i < uids.Count; i++)
            {
                bool on = picked.Contains(uids[i]);
                tags[i].gameObject.SetActive(on);
                ((RectTransform)cards[i].transform).localScale = on ? new Vector3(.94f, .94f, 1) : Vector3.one;
            }
            clock.text = Clock.Text;
            clock.color = Clock.Urgent ? Theme.Bad : Clock.Low ? Theme.Warn : Theme.Ink;
        }

        public void Toggle(int uid) { if (!picked.Remove(uid)) picked.Add(uid); Update(); }

        // 누름: 카드면 고르기 토글(null), 단추면 돌려보낼 uid 목록(그대로 시작 = 빈 목록)
        public List<int> Tap(Vector2 p)
        {
            if (!Open) return null;
            var off = new Vector2(pr.x, pr.y);
            if (keep.Hit(p, off)) return Close(false);
            if (swap.Hit(p, off)) return Close(true);
            for (int i = 0; i < uids.Count; i++)
            {
                var r = (RectTransform)cards[i].transform; var a = r.anchoredPosition;
                var rect = new Rect(off.x + a.x, off.y - a.y, cards[i].Width, cards[i].Width * 1.4f);
                if (rect.Contains(p)) { Toggle(uids[i]); return null; }
            }
            return null;
        }

        public List<int> Close(bool swapPicked)
        {
            root.gameObject.SetActive(false);
            return swapPicked ? picked.ToList() : new List<int>();
        }

        // 시계: 다른 창이 위에 있으면 멈춤. 다 되면 고른 것을 비우고 그대로 시작(빈 목록)
        public List<int> Tick(float dt, bool running)
        {
            if (!Open) return null;
            bool up = Clock.Tick(dt, running);
            Update();
            if (up) { picked.Clear(); return Close(false); }
            return null;
        }
    }

    // 결과 창(showResult): 승리 · 패배 · 까닭 · 다시 · 처음으로
    public sealed class ResultPanel
    {
        readonly RectTransform root, panel; readonly TMP_Text head, why, note;
        readonly FlatButton again, home; Rect pr;
        public ResultPanel(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Result"));
            var dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .62f)); Gfx.Fill(dim.rectTransform);
            var pi = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.07f, .08f, .12f, .98f)); panel = pi.rectTransform;
            Gfx.Outline(panel, Theme.Gold);
            head = Gfx.Text(panel, "Head", Theme.Title, 60, Theme.GoldHi, TextAlignmentOptions.Center);
            why = Gfx.Text(panel, "Why", Theme.Body, 17, Theme.Ink, TextAlignmentOptions.Center); why.textWrappingMode = TextWrappingModes.Normal;
            note = Gfx.Text(panel, "Note", Theme.Body, 15, Theme.GoldHi, TextAlignmentOptions.Center); note.textWrappingMode = TextWrappingModes.Normal;
            again = new FlatButton(panel, "Again", "다시"); home = new FlatButton(panel, "Home", "처음으로");
            root.gameObject.SetActive(false);
        }
        public bool Open { get { return root.gameObject.activeSelf; } }
        public string Head { get { return head.text; } }
        // 6단계 Task 9: 서버 보상 줄(확인 중 → 판 확인 완료 · 보상 없음 까닭). null이면 숨김
        public string Note { get { return note.gameObject.activeSelf ? note.text : null; } set { note.text = value ?? ""; note.gameObject.SetActive(!string.IsNullOrEmpty(value)); Layout(); } }
        public void Show(Match m, int me, Vector2 canvas, string againText = "다시", string homeText = "처음으로")
        {
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            again.label.text = againText; home.label.text = homeText;
            canvasSize = canvas; note.text = ""; note.gameObject.SetActive(false);
            Layout();
            bool win = m.winner.HasValue && m.winner.Value == me, draw = !m.winner.HasValue;
            head.text = draw ? "무승부" : win ? "승리" : "패배";
            head.font = draw ? Theme.Body : Theme.Title;
            head.color = draw ? Theme.Ink : win ? Theme.GoldHi : new Color32(0xef, 0x8a, 0x7a, 0xff);
            why.text = m.reason ?? "";
            again.Style(true); home.Style(false);
        }
        Vector2 canvasSize;
        void Layout()
        {
            bool n = note.gameObject.activeSelf;
            float w = 560, h = n ? 360 : 300; pr = new Rect((canvasSize.x - w) / 2, (canvasSize.y - h) / 2, w, h);
            Gfx.Place(panel, pr);
            Gfx.Place(head.rectTransform, new Rect(0, 34, w, 80));
            Gfx.Place(why.rectTransform, new Rect(40, 124, w - 80, 70));
            Gfx.Place(note.rectTransform, new Rect(30, 196, w - 60, 66));
            again.Place(new Rect(w / 2 - 210, h - 72, 200, 46)); home.Place(new Rect(w / 2 + 10, h - 72, 200, 46));
        }
        // "again" · "home" · null
        public string Tap(Vector2 p)
        {
            if (!Open) return null;
            var off = new Vector2(pr.x, pr.y);
            if (again.Hit(p, off)) { root.gameObject.SetActive(false); return "again"; }
            if (home.Hit(p, off)) { root.gameObject.SetActive(false); return "home"; }
            return null;
        }
        public void Hide() { root.gameObject.SetActive(false); }
    }
}
