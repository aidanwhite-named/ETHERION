using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 메뉴 화면 조각: 글 넣는 칸(TMP_InputField — 한글 입력기 · 붙여넣기) · 동의 상자 · 글 단추(링크).
    //   좌표는 모두 부모 왼쪽 위 기준(Gfx.Place) — 누르기는 화면이 PointerFrame으로 Hit를 묻는다. 글 칸만 EventSystem이 직접 받는다.
    public sealed class TextBox
    {
        public readonly Image bg; public readonly TMP_InputField field; readonly TMP_Text label;
        Rect at;

        public TextBox(Transform parent, string name, string caption, string placeholder, bool password = false, int max = 0)
        {
            bg = Gfx.Image(parent, name, Gfx.Rounded(), new Color(.035f, .04f, .07f, .94f));
            bg.raycastTarget = true;
            var line = Gfx.Outline(bg.rectTransform, Theme.LineGold);
            label = Gfx.Text(parent, name + "Cap", Theme.Body, 14, Theme.Ink2, TextAlignmentOptions.BottomLeft); label.text = caption ?? "";
            var area = Gfx.Node(bg.rectTransform, "Area"); Gfx.Fill(area, 12, 2, 12, 2);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = Gfx.Text(area, "Ph", Theme.Body, 16, Theme.Muted, TextAlignmentOptions.MidlineLeft); Gfx.Fill(ph.rectTransform); ph.text = placeholder ?? "";
            var tx = Lang.Skip(Gfx.Text(area, "Tx", Theme.Body, 17, Theme.Ink, TextAlignmentOptions.MidlineLeft));   // 넣은 글은 바꾸지 않음
            Gfx.Fill(tx.rectTransform);   // 글이 칸 왼쪽 끝에서 시작(이 줄이 주석에 묻혀 글이 칸 가운데쯤에서 찍히던 것 고침)
            bg.gameObject.SetActive(false);   // 다 이은 뒤 켠다(TMP_InputField.OnEnable)
            field = bg.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area; field.textComponent = tx; field.placeholder = ph;
            field.fontAsset = Theme.Body; field.pointSize = 17; field.targetGraphic = bg;
            field.lineType = TMP_InputField.LineType.SingleLine; field.characterLimit = max;
            field.customCaretColor = true; field.caretColor = Theme.GoldHi; field.caretWidth = 2;
            field.selectionColor = new Color(.85f, .7f, .4f, .35f);
            field.richText = false;
            if (password) { field.contentType = TMP_InputField.ContentType.Password; field.asteriskChar = '*'; }
            var cb = field.colors; cb.normalColor = Color.white; cb.highlightedColor = new Color(1, 1, 1, 1); cb.selectedColor = Color.white; field.colors = cb;
            bg.gameObject.AddComponent<PlaceholderHide>().Use(field, ph, line);
            bg.gameObject.SetActive(true);
        }

        public string Value { get { return field.text; } set { field.text = value ?? ""; } }
        public bool Focused { get { return field.isFocused; } }
        public bool Visible { get { return bg.gameObject.activeSelf; } }
        public void Focus() { field.Select(); field.ActivateInputField(); }

        // 칸 사각형(글 칸) — 이름표는 그 위 20
        public void Place(Rect a)
        {
            at = a;
            Gfx.Place(bg.rectTransform, a);
            Gfx.Place(label.rectTransform, new Rect(a.x + 2, a.y - 22, a.width, 20));
        }
        public void Show(bool on) { bg.gameObject.SetActive(on); label.gameObject.SetActive(on); }
        public bool Hit(Vector2 p) { return Visible && at.Contains(p); }
    }

    // 칸을 누르면(글을 치기 시작하면) 안내 글을 감춘다 — 한글은 조합 중인 글자가 아직 text에 없어 TMP가 안내 글을 그대로 두므로
    public sealed class PlaceholderHide : MonoBehaviour
    {
        TMP_InputField f; TMP_Text ph; Image line;
        public void Use(TMP_InputField field, TMP_Text placeholder, Image outline) { f = field; ph = placeholder; line = outline; }
        void LateUpdate()
        {
            if (f == null || ph == null) return;
            bool show = !f.isFocused && string.IsNullOrEmpty(f.text);
            if (ph.enabled != show) ph.enabled = show;
            if (line != null) line.color = f.isFocused ? Theme.GoldHi : Theme.LineGold;   // 치는 칸은 테가 밝아진다
        }
    }

    public sealed class CheckBox
    {
        readonly Image box, fill; public readonly TMP_Text label; Rect at;
        public bool On;
        public CheckBox(Transform parent, string name, string text)
        {
            box = Gfx.Image(parent, name, Gfx.Rounded(), new Color(.035f, .04f, .07f, .94f));
            Gfx.Outline(box.rectTransform, Theme.Gold);
            fill = Gfx.Image(box.rectTransform, "Fill", Gfx.Rounded(), Theme.Gold); Gfx.Fill(fill.rectTransform, 5, 5, 5, 5);
            label = Gfx.Text(parent, name + "T", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.MidlineLeft); label.text = text;
            Refresh();
        }
        public void Place(Rect a)
        {
            at = a;
            Gfx.Place(box.rectTransform, new Rect(a.x, a.y + (a.height - 22) / 2, 22, 22));
            Gfx.Place(label.rectTransform, new Rect(a.x + 32, a.y, a.width - 32, a.height));
        }
        public void Show(bool on) { box.gameObject.SetActive(on); label.gameObject.SetActive(on); }
        public bool Hit(Vector2 p) { return box.gameObject.activeSelf && at.Contains(p); }
        public void Toggle() { On = !On; Refresh(); }
        public void Refresh() { fill.gameObject.SetActive(On); }
    }

    // 글만 있는 단추(웹 .gate-link)
    public sealed class LinkButton
    {
        public readonly TMP_Text label; Rect at;
        public LinkButton(Transform parent, string name, string text, float size = 15)
        {
            label = Gfx.Text(parent, name, Theme.Body, size, Theme.Gold, TextAlignmentOptions.Center); label.text = "<u>" + text + "</u>";
        }
        public void Place(Rect a) { at = a; Gfx.Place(label.rectTransform, a); }
        public void Show(bool on) { label.gameObject.SetActive(on); }
        public bool Hit(Vector2 p)
        {
            if (!label.gameObject.activeSelf) return false;
            float w = Mathf.Min(at.width, label.preferredWidth + 16);
            return new Rect(at.center.x - w / 2, at.y, w, at.height).Contains(p);
        }
    }
    // 작은 거르기 칸(웹 .chip) — 덱 조정실 · 상점이 함께 쓴다. at = 화면 좌표(부모가 화면을 꽉 채운다고 보고 Place한 사각형)
    public sealed class FilterChip
    {
        public readonly Image bg, line; public readonly TMP_Text label; public Rect at; public string key; public bool Enabled = true;
        public FilterChip(Transform parent, string name, float size = 13)
        {
            bg = Gfx.Image(parent, name, Gfx.Rounded(), new Color(.06f, .065f, .1f, .92f));
            line = Gfx.Outline(bg.rectTransform, Theme.LineGold);
            label = Gfx.Text(bg.rectTransform, "T", Theme.Body, size, Theme.Ink, TextAlignmentOptions.Center); Gfx.Fill(label.rectTransform);
        }
        public float Want(string text) { label.text = text; return label.Pref(text).x + 22; }
        public void Place(Rect a) { at = a; Gfx.Place(bg.rectTransform, a); bg.gameObject.SetActive(true); }
        public void Hide() { bg.gameObject.SetActive(false); }
        public void Style(bool on, Color accent)
        {
            bg.color = on ? new Color(accent.r * .55f, accent.g * .5f, accent.b * .4f, .96f) : new Color(.06f, .065f, .1f, .92f);
            line.color = on ? accent : new Color(accent.r, accent.g, accent.b, .45f);
            label.color = !Enabled ? Theme.Muted : on ? Theme.GoldHi : Theme.Ink;
            label.alpha = Enabled ? 1 : .5f;
        }
        public bool Hit(Vector2 p) { return bg.gameObject.activeSelf && Enabled && at.Contains(p); }
    }
}
