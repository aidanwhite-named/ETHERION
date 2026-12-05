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
        readonly Image art, shade, flash, low, lineL, lineR;
        readonly TMP_Text eyebrow, logo, sub, subKo, begin, foot;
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
            // 아래 그늘: 부제 · 시작 글이 밝은 그림 위에서도 읽히게(아래가 진하고 위로 사라짐)
            low = Gfx.Image(root, "Low", Gfx.VFade(), new Color(.01f, .01f, .03f, .88f));
            eyebrow = Gfx.Text(root, "Eyebrow", Theme.Number, 15, Theme.Gold, TextAlignmentOptions.Center); eyebrow.text = "Chronicles of the Seven-Dragon Ring"; eyebrow.characterSpacing = 10;
            logo = Gfx.Text(root, "Logo", Theme.Title, 92, Theme.GoldHi, TextAlignmentOptions.Center); logo.text = "ETHERION"; logo.characterSpacing = 6;
            sub = Gfx.Text(root, "Sub", Theme.Number, 16, Theme.GoldHi, TextAlignmentOptions.Center); sub.text = "The Land Where Ether Flows"; sub.characterSpacing = 8;
            subKo = Gfx.Text(root, "SubKo", Theme.Body, 21, new Color(.96f, .93f, .86f), TextAlignmentOptions.Center); subKo.text = "에테르가 흐르는 땅, 카일란"; subKo.characterSpacing = 4;
            // 시작 글: 상자 없이 글과 양옆 가는 금선(가운데가 밝고 끝이 사라짐)
            lineL = Gfx.Image(root, "LineL", Gfx.HFade(), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .8f));
            lineR = Gfx.Image(root, "LineR", Gfx.HFade(), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .8f));
            begin = Gfx.Text(root, "Begin", Theme.Number, 16, Theme.GoldHi, TextAlignmentOptions.Center); begin.text = "Press to Begin"; begin.characterSpacing = 10;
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
            float bottom = hasArt ? H - Mathf.Max(80, H * .11f) : cy + 158;
            beginRect = new Rect(W / 2 - 160, bottom - 40, 320, 40);   // 누르는 자리(보이는 글보다 넉넉히)
            Gfx.Place(eyebrow.rectTransform, new Rect(0, cy - 120, W, 24));
            Gfx.Place(logo.rectTransform, new Rect(0, cy - 96, W, 110));
            Gfx.Place(sub.rectTransform, new Rect(0, beginRect.y - 92, W, 22));
            Gfx.Place(subKo.rectTransform, new Rect(0, beginRect.y - 68, W, 30));
            Gfx.Place(begin.rectTransform, beginRect);
            Gfx.Place(lineL.rectTransform, new Rect(W / 2 - 150 - 120, beginRect.center.y - .75f, 120, 1.5f));
            Gfx.Place(lineR.rectTransform, new Rect(W / 2 + 150, beginRect.center.y - .75f, 120, 1.5f));
            float lowTop = beginRect.y - 150;
            Gfx.Place(low.rectTransform, new Rect(0, lowTop, W, H - lowTop));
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
            float la = Leaving ? 0 : .45f + .4f * br;
            lineL.color = lineR.color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, la);
            if (!Leaving) { flash.color = new Color(1, .95f, .85f, 0); return; }
            leaving += dt;
            float k = Mathf.Clamp01(leaving / EnterTime);
            float zoom = 1 + .55f * k * k;
            var c = new Vector2(artRect.x + artRect.width * .5f, artRect.y + artRect.height * .52f);   // 초점(고리)
            var r = new Rect(c.x - (c.x - artRect.x) * zoom, c.y - (c.y - artRect.y) * zoom, artRect.width * zoom, artRect.height * zoom);
            Gfx.Place(art.rectTransform, r);
            float textA = 1 - Mathf.Clamp01(k * 3);
            foreach (var x in new[] { eyebrow, logo, sub, subKo, foot }) x.alpha = textA;
            low.color = new Color(.01f, .01f, .03f, .88f * textA);
            float fl = k < .6f ? k / .6f * .55f : .55f * (1 - (k - .6f) / .4f);
            flash.color = new Color(1, .95f, .85f, fl);
            shade.color = new Color(.02f, .02f, .04f, .25f + .75f * Mathf.Clamp01((k - .7f) / .3f));
            if (k >= 1)
            {
                leaving = -1;
                Hide();
                foreach (var x in new[] { eyebrow, logo, sub, subKo, foot }) x.alpha = 1;
                low.color = new Color(.01f, .01f, .03f, .88f);
                shade.color = new Color(.02f, .02f, .04f, .25f); flash.color = new Color(1, .95f, .85f, 0);
                if (Entered != null) Entered();
            }
        }
    }
}
