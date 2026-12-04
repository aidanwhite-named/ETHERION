using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 3: 타이틀(웹 showTitle) — 그림(title_art_m, 가리개 맞춤 · 초점 .5/.52) · 위 글 · ETHERION · 아래 글 · "Press to Begin".
    //   Begin(또는 Enter)을 누르면 들어가는 연출: 그림이 초점(고리) 쪽으로 다가가며 밝아졌다가 어두워진다(0.9초) → Entered.
    //   (웹 portal.js의 지도 내려앉기는 4단계 연출 판에서 따로 — 여기서는 짧은 다가감만)
    public sealed class TitleScreen
    {
        const float EnterTime = .9f;
        readonly RectTransform root;
        readonly Image art, shade, flash;
        readonly TMP_Text eyebrow, logo, sub, subKo, begin, foot;
        readonly Image beginBox;
        Vector2 canvas; Rect artRect, beginRect;
        float t, leaving = -1;

        public System.Action Entered;
        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool Leaving { get { return leaving >= 0; } }

        public TitleScreen(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Title"));
            var bg = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(bg.rectTransform);
            art = Gfx.Image(root, "Art", ArtLib.Title(), Color.white);
            shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .25f)); Gfx.Fill(shade.rectTransform);
            eyebrow = Gfx.Text(root, "Eyebrow", Theme.Number, 15, Theme.Gold, TextAlignmentOptions.Center); eyebrow.text = "Chronicles of the Seven-Dragon Ring"; eyebrow.characterSpacing = 10;
            logo = Gfx.Text(root, "Logo", Theme.Title, 92, Theme.GoldHi, TextAlignmentOptions.Center); logo.text = "ETHERION"; logo.characterSpacing = 6;
            sub = Gfx.Text(root, "Sub", Theme.Number, 16, Theme.Ink2, TextAlignmentOptions.Center); sub.text = "The Land Where Ether Flows"; sub.characterSpacing = 6;
            subKo = Gfx.Text(root, "SubKo", Theme.Body, 16, Theme.Ink2, TextAlignmentOptions.Center); subKo.text = "에테르가 흐르는 땅, 카일란";
            beginBox = Gfx.Image(root, "BeginBox", Gfx.Rounded(), new Color(.05f, .045f, .04f, .7f));
            Gfx.Outline(beginBox.rectTransform, Theme.Gold);
            begin = Gfx.Text(beginBox.rectTransform, "Begin", Theme.Number, 20, Theme.GoldHi, TextAlignmentOptions.Center); begin.text = "Press to Begin"; begin.characterSpacing = 8;
            Gfx.Fill(begin.rectTransform);
            foot = Gfx.Text(root, "Foot", Theme.Body, 13, Theme.Muted, TextAlignmentOptions.Center);
            flash = Gfx.Image(root, "Flash", null, new Color(1, .95f, .85f, 0)); Gfx.Fill(flash.rectTransform);
            root.gameObject.SetActive(false);
        }

        public string Foot { set { foot.text = value ?? ""; } }

        public void Show(Vector2 size)
        {
            canvas = size; t = 0; leaving = -1;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = art.sprite;
            float ar = s != null ? s.rect.width / s.rect.height : 16f / 9, w = size.x, h = w / ar;
            if (h < size.y) { h = size.y; w = h * ar; }
            artRect = new Rect((size.x - w) * .5f, (size.y - h) * .52f, w, h);
            Gfx.Place(art.rectTransform, artRect);
            float W = size.x, H = size.y, cy = H * .5f;
            // 그림이 로고를 담고 있으면(title-art.css) 코드 로고 · 윗줄은 숨기고 부제와 시작 단추만 아래에(바닥에서 15vh)
            bool hasArt = s != null;
            eyebrow.gameObject.SetActive(!hasArt); logo.gameObject.SetActive(!hasArt);
            float bottom = hasArt ? H - Mathf.Max(96, H * .15f) : cy + 158;
            beginRect = new Rect(W / 2 - 150, bottom - 54, 300, 54);
            Gfx.Place(eyebrow.rectTransform, new Rect(0, cy - 120, W, 24));
            Gfx.Place(logo.rectTransform, new Rect(0, cy - 96, W, 110));
            Gfx.Place(sub.rectTransform, new Rect(0, beginRect.y - 14 - 50, W, 24));
            Gfx.Place(subKo.rectTransform, new Rect(0, beginRect.y - 14 - 26, W, 24));
            Gfx.Place(beginBox.rectTransform, beginRect);
            Gfx.Place(foot.rectTransform, new Rect(0, H - 34, W, 22));
            Tick(0);
        }
        public void Hide() { root.gameObject.SetActive(false); leaving = -1; }

        public void Go()
        {
            if (!Open || Leaving) return;
            leaving = 0;
            Sfx.Play("portal_open");
        }

        public void Tap(Vector2 p) { if (beginRect.Contains(p)) Go(); }

        public void Tick(float dt)
        {
            if (!Open) return;
            t += dt;
            // Begin 숨쉬기
            float br = .65f + .35f * Mathf.Sin(t * 2.4f);
            begin.alpha = Leaving ? 0 : br;
            if (!Leaving) { flash.color = new Color(1, .95f, .85f, 0); return; }
            leaving += dt;
            float k = Mathf.Clamp01(leaving / EnterTime);
            float zoom = 1 + .55f * k * k;
            var c = new Vector2(artRect.x + artRect.width * .5f, artRect.y + artRect.height * .52f);   // 초점(고리)
            var r = new Rect(c.x - (c.x - artRect.x) * zoom, c.y - (c.y - artRect.y) * zoom, artRect.width * zoom, artRect.height * zoom);
            Gfx.Place(art.rectTransform, r);
            float textA = 1 - Mathf.Clamp01(k * 3);
            foreach (var x in new[] { eyebrow, logo, sub, subKo, foot }) x.alpha = textA;
            beginBox.color = new Color(.05f, .045f, .04f, .7f * textA);
            float fl = k < .6f ? k / .6f * .55f : .55f * (1 - (k - .6f) / .4f);
            flash.color = new Color(1, .95f, .85f, fl);
            shade.color = new Color(.02f, .02f, .04f, .25f + .75f * Mathf.Clamp01((k - .7f) / .3f));
            if (k >= 1)
            {
                leaving = -1;
                Hide();
                foreach (var x in new[] { eyebrow, logo, sub, subKo, foot }) x.alpha = 1;
                shade.color = new Color(.02f, .02f, .04f, .25f); flash.color = new Color(1, .95f, .85f, 0);
                if (Entered != null) Entered();
            }
        }
    }
}
