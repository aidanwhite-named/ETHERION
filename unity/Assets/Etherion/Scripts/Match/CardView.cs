using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 5: 카드 한 장(UGUI). 웹 cardHTML(VJ:337) + css/frames.css의 그림 프레임 카드 자리를 옮긴다(STYLE_GUIDE 3.1 · 3.4).
    //   크기는 SetWidth(w) 하나로 — 카드 높이 = w × 1.4(5:7), 안의 자리는 카드 대비 %(앵커), 글 크기는 em = w × 0.1(설계 6.4).
    //   테두리 = 등급 색(카드 폭의 2.5%), 낼 수 있는 핸드 카드는 바깥에 #5fd17f 고리, 숨은 상대 마법은 카드 뒷면만.
    public sealed class CardView : MonoBehaviour
    {
        public static readonly Color OkRing = new Color32(0x5f, 0xd1, 0x7f, 0xff);   // --ok-ring
        static readonly Color StatA = new Color32(0xff, 0xd2, 0xbf, 0xff), StatD = new Color32(0xd3, 0xe6, 0xff, 0xff), StatH = new Color32(0xff, 0xc9, 0xd1, 0xff);   // STYLE 3.3 작은 카드 숫자 색
        static readonly Color PinLock = new Color32(0xff, 0xe0, 0x8a, 0xff), PinUp = new Color32(0x8f, 0xe3, 0xa0, 0xff), PinDown = new Color32(0xff, 0x9b, 0x86, 0xff);
        public const float Ratio = 1.4f;

        // frames.css 깃발별 글 상자 왼쪽(fl) · 스탯 열 오른쪽(fr) · 글 상자 아래(fb) · 스탯 열 아래(sb) · 스탯 글 크기(ss, em)
        struct FrameFit { public float fl, fr, fb, sb, ss, pipX; }
        static FrameFit Fit(string g)
        {
            var f = new FrameFit { fl = .066f, fr = .964f, fb = .966f, sb = .966f, ss = 1f, pipX = .048f };
            switch (g)
            {
                case "B1": f.fl = .10f; f.fr = .895f; break;
                case "B2": f.pipX = .046f; break;
                case "B3": f.fl = .105f; f.fr = .92f; break;
                case "G1": f.ss = .9f; f.fl = .085f; f.fr = .925f; f.fb = .905f; f.sb = .935f; break;
                case "G2": f.ss = .9f; f.fl = .08f; f.fr = .925f; f.fb = .905f; f.sb = .935f; break;
                case "G3": f.fl = .092f; f.fr = .94f; f.fb = .905f; break;
                case "A1": f.fl = .13f; f.fr = .915f; break;
                case "A2": f.fl = .085f; f.fr = .94f; f.pipX = .054f; break;
                case "A3": f.ss = .9f; f.fl = .075f; f.fr = .965f; f.fb = .905f; f.sb = .935f; f.pipX = .047f; break;
            }
            return f;
        }

        public CardSize Size { get; private set; }
        public CardFace Face { get; private set; }
        public float Width { get; private set; }

        RectTransform rt, inner, artBox, statBox, textBox, pipBox, emb, nameBox;
        Image ring, border, frame, back, embImg, orb;
        RawImage art;
        Image emblemImg;
        TMP_Text nameT, lvT, boxT, badgeT, kindT;
        RectTransform kindBand; Image kindIc, kindLine;
        readonly TMP_Text[] statT = new TMP_Text[3];
        readonly List<Image> pips = new List<Image>();
        CanvasGroup group;

        public static CardView Create(Transform parent, CardSize size)
        {
            var go = new GameObject("Card", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<CardView>();
            v.Size = size;
            v.Build();
            v.SetWidth(size == CardSize.Zoom ? 360 : size == CardSize.Mulligan ? 200 : 120);
            return v;
        }

        static RectTransform R(Transform parent, string name, Vector2 aMin, Vector2 aMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
            return r;
        }

        // 카드 대비 %: x0..x1(왼쪽부터), y0..y1(위부터)
        static RectTransform Box(Transform parent, string name, float x0, float y0, float x1, float y1) { return R(parent, name, new Vector2(x0, 1 - y1), new Vector2(x1, 1 - y0)); }

        static Image Img(Transform parent, string name, Color c)
        {
            var r = R(parent, name, Vector2.zero, Vector2.one);
            var i = r.gameObject.AddComponent<Image>();
            i.color = c; i.raycastTarget = false;
            return i;
        }

        static TMP_Text Txt(RectTransform r, TMP_FontAsset font, TextAlignmentOptions al)
        {
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font; t.alignment = al; t.raycastTarget = false; t.richText = true;
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Ellipsis;
            t.color = Theme.Ink;
            Lang.Attach(t);
            return t;
        }

        void Build()
        {
            rt = (RectTransform)transform;
            group = gameObject.AddComponent<CanvasGroup>();
            ring = Img(rt, "Ring", OkRing);
            border = Img(rt, "Border", Theme.Ink);
            inner = R(rt, "Inner", Vector2.zero, Vector2.one);
            frame = Img(inner, "Frame", new Color32(0x0b, 0x0c, 0x10, 0xff));

            artBox = Box(inner, "Art", .1052f, .1038f, .9708f, .636f);
            var artBg = Img(artBox, "ArtBg", Theme.Night2);
            art = R(artBox, "Pic", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            art.raycastTarget = false;
            var em = R(artBox, "Emblem", new Vector2(.2f, .15f), new Vector2(.8f, .85f));
            emblemImg = em.gameObject.AddComponent<Image>(); emblemImg.preserveAspect = true; emblemImg.raycastTarget = false;
            badgeT = Txt(R(artBox, "Badges", new Vector2(.62f, .55f), new Vector2(.98f, .98f)), Theme.Body, TextAlignmentOptions.TopRight);
            artBg.transform.SetAsFirstSibling();

            nameBox = Box(inner, "Name", .195f, .016f, .858f, .077f);
            nameT = Txt(nameBox, Theme.CardName, TextAlignmentOptions.MidlineLeft);
            nameT.color = new Color32(0xfb, 0xf3, 0xe2, 0xff);

            pipBox = Box(inner, "Pips", .022f, .136f, .074f, .70f);
            textBox = Box(inner, "TextBox", .066f, .684f, .81f, .966f);
            boxT = Txt(textBox, Theme.Body, TextAlignmentOptions.TopLeft);
            if (CoinGlyph.Asset != null) boxT.spriteAsset = CoinGlyph.Asset;   // 코인 줄의 코인 그림
            // 종류 띠(글 상자 맨 위): 종류 그림표(유닛 투구 · 마법 칼/방패/눈 · 아이템 보석) + 종류 · 단체 · 등급 — 밑의 가는 금선이 코인 · 능력 줄과 나눈다
            kindBand = R(textBox, "Kind", new Vector2(0, 1), new Vector2(1, 1)); kindBand.pivot = new Vector2(.5f, 1);
            kindIc = R(kindBand, "Ic", new Vector2(0, .5f), new Vector2(0, .5f)).gameObject.AddComponent<Image>();
            kindIc.preserveAspect = true; kindIc.raycastTarget = false;
            kindT = Txt(R(kindBand, "T", Vector2.zero, Vector2.one), Theme.Body, TextAlignmentOptions.MidlineLeft);
            kindT.textWrappingMode = TextWrappingModes.NoWrap;
            kindLine = R(kindBand, "Line", new Vector2(0, 0), new Vector2(1, 0)).gameObject.AddComponent<Image>();
            kindLine.sprite = Gfx.HFade(); kindLine.raycastTarget = false; kindLine.color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .55f);
            statBox = Box(inner, "Stats", .814f, .68f, .964f, .966f);
            for (int i = 0; i < 3; i++)
            {
                var r = R(statBox, "Stat" + i, new Vector2(0, 1 - (i + 1) / 3f), new Vector2(1, 1 - i / 3f));
                statT[i] = Txt(r, Theme.Number, TextAlignmentOptions.Center);
                statT[i].fontStyle = FontStyles.Bold;
                statT[i].textWrappingMode = TextWrappingModes.NoWrap; statT[i].overflowMode = TextOverflowModes.Overflow;
            }

            emb = R(inner, "LevelEmblem", new Vector2(0, 1), new Vector2(0, 1));
            embImg = R(emb, "Altar", new Vector2(.5f, .5f), new Vector2(.5f, .5f)).gameObject.AddComponent<Image>();
            embImg.raycastTarget = false; embImg.sprite = ArtLib.Ui("ether/ether_emb"); embImg.preserveAspect = true;
            orb = R(emb, "Orb", new Vector2(.5f, .5f), new Vector2(.5f, .5f)).gameObject.AddComponent<Image>();
            orb.raycastTarget = false; orb.sprite = Circle();
            lvT = Txt(R(emb, "Lv", new Vector2(.5f, .5f), new Vector2(.5f, .5f)), Theme.Number, TextAlignmentOptions.Center);
            lvT.fontStyle = FontStyles.Bold; lvT.textWrappingMode = TextWrappingModes.NoWrap; lvT.overflowMode = TextOverflowModes.Overflow;
            lvT.color = new Color32(0xff, 0xf6, 0xdd, 0xff);

            back = Img(rt, "Back", Color.white);
            back.sprite = ArtLib.CardBack(false);
            back.gameObject.SetActive(false);
        }

        static Sprite circle;
        static Sprite Circle()
        {
            if (circle != null) return circle;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n - .5f, dy = (y + .5f) / n - .5f, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((.5f - d) * n);
                    float shade = Mathf.Lerp(1.35f, .55f, Mathf.Clamp01((d + dy * .6f) * 1.4f));   // 위 왼쪽이 밝은 구슬
                    byte s = (byte)Mathf.Clamp(shade * 190, 0, 255);
                    px[y * n + x] = new Color32(s, s, s, (byte)(a * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
            return circle;
        }

        // 카드 폭(px, Canvas 기준). 높이 = 폭 × 1.4
        public void SetWidth(float w)
        {
            Width = w;
            rt.sizeDelta = new Vector2(w, w * Ratio);
            float emU = w * .1f;
            float bw = Mathf.Max(1.5f, w * .014f);   // 등급 색 테: 얇게(.025 → .014 — 상점 · 덱 칸에서 테가 굵어 보이던 것)
            inner.offsetMin = new Vector2(bw, bw); inner.offsetMax = new Vector2(-bw, -bw);
            float rw = emU * .3f;
            ring.rectTransform.offsetMin = new Vector2(-rw, -rw); ring.rectTransform.offsetMax = new Vector2(rw, rw);
            // 레벨 문장: 작은 카드는 가운데가 max(pip-x, .675em) · 위 .675em, 크게 보기는 .6em
            bool full = Size == CardSize.Zoom;
            var fit = Fit(Face != null ? Face.group : null);
            float iw = w - 2 * bw;
            float lvx = full ? Mathf.Max(fit.pipX * iw, .46f * emU) : Mathf.Max(fit.pipX * iw, .675f * emU);
            float lvy = full ? .6f * emU : .675f * emU;
            emb.anchoredPosition = new Vector2(lvx, -lvy);
            emb.sizeDelta = Vector2.zero;
            embImg.rectTransform.sizeDelta = Vector2.one * 2.3f * emU;
            // 작은 카드: 구슬은 1.18배만(1.5배는 문장 안쪽 고리를 덮어 문양이 가려졌다) · 숫자는 1.4배로 읽히게
            float orbK = full ? 1f : 1.18f, numK = full ? 1f : 1.4f;
            orb.rectTransform.sizeDelta = Vector2.one * .86f * emU * orbK;
            lvT.rectTransform.sizeDelta = Vector2.one * .86f * emU * numK;
            lvT.fontSize = .6f * emU * numK;
            // 작은 카드: 이름 줄은 문장 오른쪽 끝 뒤에서(웹 frames.css .c-head — 돌린 신탁 문장은 날개가 더 들어와 1.45em)
            bool faA = Face != null && !string.IsNullOrEmpty(Face.group) && Face.group[0] == 'A';
            float nameX = full ? .195f : Mathf.Max(.195f, (lvx + (faA ? 1.45f : 1.25f) * emU) / Mathf.Max(1, iw));
            nameBox.anchorMin = new Vector2(nameX, nameBox.anchorMin.y);
            nameT.fontSize = (full ? .6f : .7f) * emU;
            nameT.enableAutoSizing = true; nameT.fontSizeMax = nameT.fontSize; nameT.fontSizeMin = nameT.fontSize * .55f;
            for (int i = 0; i < 3; i++) { statT[i].fontSize = 1.12f * emU * fit.ss; }
            boxT.fontSize = (full ? .41f : .5f) * emU;
            boxT.enableAutoSizing = true; boxT.fontSizeMax = boxT.fontSize; boxT.fontSizeMin = boxT.fontSize * (full ? .7f : .6f);
            float kh = boxT.fontSize * 1.18f;   // 종류 띠 높이
            kindBand.sizeDelta = new Vector2(0, kh); kindBand.anchoredPosition = Vector2.zero;
            kindIc.rectTransform.sizeDelta = new Vector2(kh * .86f, kh * .86f); kindIc.rectTransform.anchoredPosition = new Vector2(kh * .43f, 0);
            var kr = kindT.rectTransform; kr.offsetMin = new Vector2(kh * 1.02f, 0); kr.offsetMax = Vector2.zero;
            kindT.fontSize = boxT.fontSize * .86f; kindT.enableAutoSizing = true; kindT.fontSizeMax = kindT.fontSize; kindT.fontSizeMin = kindT.fontSize * .6f;
            var lr = kindLine.rectTransform; lr.offsetMin = new Vector2(0, -.5f); lr.offsetMax = new Vector2(0, .5f);
            boxT.margin = new Vector4(0, kh + Mathf.Max(1.5f, kh * .18f), 0, 0);   // 크게 보기의 넘치는 문단을 카드 아래 판으로 옮기는 일(STYLE 3.4 v6.42)은 크게 보기 화면(Task 8)에서
            badgeT.fontSize = .7f * emU;
            LayoutPips(emU);
            if (art.texture != null) Cover();
        }

        public void Bind(CardFace f)
        {
            Face = f;
            bool hid = f.hidden;
            back.gameObject.SetActive(hid);
            inner.gameObject.SetActive(!hid);
            border.gameObject.SetActive(!hid);
            ring.gameObject.SetActive(!hid && f.playable);
            group.alpha = f.dying ? .45f : 1f;
            if (hid) { SetWidth(Width); GradeShine.Apply(gameObject, null, null, 0); return; }
            if (Size != CardSize.Mulligan) GradeShine.Apply(gameObject, f.grade, f.group, (GetInstanceID() & 7) * .9f);   // 4단계 Task 2: 유니크 · 스페셜 빛

            border.color = Theme.Grade(f.grade);
            if (f.grade == "common") border.color = Color.Lerp(border.color, Color.black, .22f);   // STYLE 3.4: 일반은 검정 22%
            var fs = ArtLib.Frame(f.group);
            frame.sprite = fs;
            frame.color = fs != null ? Color.white : Color.Lerp(Theme.Faction(f.faction), Color.black, .7f);

            var pic = ArtLib.CardArt(f.artId);
            art.texture = pic != null ? pic.texture : null;
            art.gameObject.SetActive(pic != null);
            emblemImg.sprite = pic == null ? ArtLib.Emblem(f.group) : null;
            emblemImg.gameObject.SetActive(pic == null && emblemImg.sprite != null);
            emblemImg.color = new Color(1, 1, 1, .85f);

            nameT.text = f.name;
            if (f.special) nameT.color = new Color32(0xff, 0xe9, 0xbf, 0xff);
            lvT.text = f.level.ToString(CultureInfo.InvariantCulture);
            var elc = Theme.Element(f.el ?? (f.type == "item" ? "steel" : null));
            orb.color = elc;
            lvT.color = elc.grayscale > .62f ? new Color32(0x22, 0x1a, 0x10, 0xff) : new Color32(0xff, 0xf6, 0xdd, 0xff);

            BuildPips(f);
            // 진영별 문장(웹 frames.css): 용맥 맹약(G)은 그대로 용, 신탁 성회(A)는 시계 방향 120° 돌려 신, 거골 연합(B)은 좌우로 뒤집어 거인 — 구멍이 정중앙이라 구슬은 그대로
            char fac = !string.IsNullOrEmpty(f.group) ? f.group[0] : ' ';
            embImg.rectTransform.localEulerAngles = new Vector3(0, 0, fac == 'A' ? -120 : 0);
            embImg.rectTransform.localScale = new Vector3(fac == 'B' ? -1 : 1, 1, 1);
            var fit = Fit(f.group);
            bool hasStats = f.stats != null;
            statBox.gameObject.SetActive(hasStats);
            statBox.anchorMin = new Vector2(fit.fr - .15f, 1 - fit.sb); statBox.anchorMax = new Vector2(fit.fr, 1 - .68f);
            textBox.anchorMin = new Vector2(fit.fl, 1 - fit.fb);
            textBox.anchorMax = new Vector2(hasStats ? fit.fr - .154f : fit.fr, 1 - .684f);   // 오른쪽 = 1.154 − fr(스탯 열 몫), 숫자 열이 없으면 스탯 열 끝까지(fr-wide)
            if (hasStats) for (int i = 0; i < 3; i++) statT[i].text = StatText(f.stats[i]);

            boxT.text = BoxText(f, Size);
            kindT.text = KindText(f);
            kindIc.sprite = ArtLib.Kind(f.type); kindIc.color = KindColor(f.type); kindIc.enabled = kindIc.sprite != null;
            badgeT.text = Badges(f);
            SetWidth(Width);
        }

        static string Hex(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }

        static string StatText(StatCell s)
        {
            Color c = s.key == "a" ? StatA : s.key == "d" ? StatD : StatH;
            if (s.state == StatState.Up) c = Theme.Good;
            else if (s.state == StatState.Down || s.state == StatState.Hurt) c = Theme.Bad;
            else if (s.state == StatState.Aura) c = Theme.Aura;
            if (s.pin == "L") c = PinLock;
            if (s.empty) c = new Color(c.r, c.g, c.b, .4f);
            var sb = new StringBuilder();
            sb.Append("<color=").Append(Hex(c)).Append(s.empty ? "66" : "").Append('>').Append(s.val).Append("</color>");
            if (s.pin == "U") sb.Append("<size=55%><color=").Append(Hex(PinUp)).Append(">▲</color></size>");
            else if (s.pin == "D") sb.Append("<size=55%><color=").Append(Hex(PinDown)).Append(">▼</color></size>");
            return sb.ToString();
        }

        // 글 상자: (틀 카드) 종류 띠 → 코인 줄 → 능력 칩 → 마법 짧은 문구. 크게 보기는 능력 뜻 · 분위기 글까지
        static string BoxText(CardFace f, CardSize size)
        {
            var sb = new StringBuilder();   // 종류 줄은 위 종류 띠(KindText)로 — 여기는 코인 줄부터
            var coin = CoinLine(f);
            if (coin.Length > 0) sb.Append(coin).Append('\n');
            if (f.chips.Count > 0)
            {
                foreach (var c in f.chips) sb.Append("<color=").Append(Hex(ChipColor(c.kind))).Append(">[").Append(c.text).Append("]</color> ");
                sb.Append('\n');
            }
            foreach (var b in f.brief)
            {
                if (b.target != null) sb.Append("<color=").Append(Hex(TargetColor(b.tone ?? b.target))).Append(">").Append(b.target).Append("</color> ");
                sb.Append(StatGlyphs(b.text)).Append('\n');
            }
            if (size == CardSize.Zoom)
            {
                if (!string.IsNullOrEmpty(f.text)) sb.Append(StatGlyphs(f.text)).Append('\n');
                if (!string.IsNullOrEmpty(f.flavor)) sb.Append("<i><color=").Append(Hex(Theme.Muted)).Append('>').Append(f.flavor).Append("</color></i>");
            }
            return sb.ToString().TrimEnd('\n');
        }

        // 카드에는 ⚔ ⛨ ♥ 글자를 보이지 않는다(STYLE 3.3) — 그림 문양이 생기기 전까지 색 글자 공 · 방 · 체로
        static readonly System.Text.RegularExpressions.Regex CoinInText = new System.Text.RegularExpressions.Regex(@"([+\-−])(\d+)C(?![0-9A-Za-z])");
        static string StatGlyphs(string s)
        {
            s = s.Replace("⚔", "<color=#ff9a7a>공</color>").Replace("⛨", "<color=#8fc0ff>방</color>").Replace("♥", "<color=#ff6f82>체</color>");
            // 카드 글의 코인 "+1C" · "−1C" · "+2C"도 코인 줄과 같은 꼴(부호 · 2 이상이면 값 · 코인 그림)로 — 글자 C와 코인 그림이 섞여 보이던 것
            return CoinInText.Replace(s, m =>
            {
                bool plus = m.Groups[1].Value == "+"; int v; int.TryParse(m.Groups[2].Value, out v);
                return "<color=" + (plus ? "#d9c07a>+" : "#ef6a5c>−") + (v > 1 ? v.ToString() : "") + (CoinGlyph.Asset != null ? CoinGlyph.Tag : "●") + "</color>";
            });
        }

        static string KindText(CardFace f)
        {
            var sb = new StringBuilder();
            sb.Append("<b><color=").Append(Hex(KindColor(f.type))).Append('>').Append(f.kindWord).Append("</color></b>");
            if (!string.IsNullOrEmpty(f.kindRest)) sb.Append(" · ").Append(f.kindRest);
            sb.Append("  <color=").Append(Hex(Theme.Grade(f.grade))).Append('>').Append(f.gradeName).Append("</color>");
            return sb.ToString();
        }

        static string CoinLine(CardFace f)
        {
            if (f.stats == null) return "";
            var sb = new StringBuilder();
            foreach (var s in f.stats)
            {
                if (s.coins.Count == 0) continue;
                sb.Append(s.key == "a" ? "<color=#ff9a7a>공</color>" : s.key == "d" ? "<color=#8fc0ff>방</color>" : "<color=#ff6f82>체</color>");
                foreach (var m in s.coins)
                {
                    sb.Append(m.v > 0 ? "<color=#d9c07a>+" : "<color=#ef6a5c>−");
                    if (Mathf.Abs(m.v) > 1) sb.Append(Mathf.Abs(m.v));
                    sb.Append(CoinGlyph.Asset != null ? CoinGlyph.Many(m.n) : new string('●', m.n)).Append("</color>");
                }
                sb.Append(' ');
            }
            return sb.ToString().TrimEnd();
        }

        static Color KindColor(string type)
        {
            switch (type)
            {
                case "unit": return Theme.Gold;
                case "atk": return Theme.RiteAtk;
                case "def": return Theme.RiteDef;
                case "any": return Theme.RiteAny;
                case "hand": return Theme.RiteHand;
                default: return new Color32(0xd8, 0xc4, 0x8e, 0xff);
            }
        }

        static Color ChipColor(ChipKind k)
        {
            switch (k)
            {
                case ChipKind.Plain: return Theme.Ink2;
                case ChipKind.Equip: return Theme.GoldHi;
                case ChipKind.Grant: return Theme.RiteHand;
                case ChipKind.Aura: return Theme.Aura;
                case ChipKind.Bleed: return Theme.FxBlood;
                case ChipKind.Off: return Theme.Bad;
                default: return Theme.GoldHi;
            }
        }

        // STYLE 3.4 대상 칩: 적 --bad · 아군/나 --ether · 양쪽 --gold · 대가 #ff8a7a · 핸드 --gold-hi
        static Color TargetColor(string t)
        {
            if (t.StartsWith("적")) return Theme.Bad;
            if (t.StartsWith("아군") || t.StartsWith("뒤") || t == "나") return Theme.Ether;
            if (t.StartsWith("양쪽")) return Theme.Gold;
            if (t.StartsWith("대가")) return new Color32(0xff, 0x8a, 0x7a, 0xff);
            if (t.StartsWith("핸드")) return Theme.GoldHi;
            return Theme.Ink;
        }

        static string Badges(CardFace f)
        {
            var sb = new StringBuilder();
            if (f.shield) sb.Append("<color=#dfe3ea>◈</color>");
            if (f.ward > 0) sb.Append("<color=#ffd76a>✺").Append(f.ward).Append("</color>");
            if (f.taunt) sb.Append("<color=#8fc0ff>⛉</color>");
            if (f.thorns > 0) sb.Append("<color=#ff9b86>✶").Append(f.thorns).Append("</color>");
            if (f.rest) sb.Append("<color=#ef6a5c>✖</color>");
            if (f.locked) sb.Append("<color=#ffd36b>⚓</color>");
            return sb.ToString();
        }

        void BuildPips(CardFace f)
        {
            var sp = ArtLib.Ui("pips/pip_" + f.group);
            while (pips.Count < f.level)
            {
                var i = R(pipBox, "Pip", new Vector2(.5f, 1), new Vector2(.5f, 1)).gameObject.AddComponent<Image>();
                i.raycastTarget = false; i.preserveAspect = true;
                pips.Add(i);
            }
            int full = f.level - f.upkeep;
            for (int k = 0; k < pips.Count; k++)
            {
                var p = pips[k];
                p.gameObject.SetActive(k < f.level);
                p.sprite = sp;
                // 유지비 칸은 에테르 색으로 흐리게(STYLE 3.3 — 속이 빈 칸은 그림 문양이 생기면)
                p.color = k < full ? Color.white : new Color(Theme.Ether.r, Theme.Ether.g, Theme.Ether.b, .45f);
            }
        }

        void LayoutPips(float emU)
        {
            float size = .5f * emU, gap = .08f * emU;
            var fit = Fit(Face != null ? Face.group : null);
            float x0 = fit.pipX - .026f;
            pipBox.anchorMin = new Vector2(x0, .30f); pipBox.anchorMax = new Vector2(x0 + .052f, 1 - .136f);
            for (int k = 0; k < pips.Count; k++)
            {
                var r = pips[k].rectTransform;
                r.sizeDelta = new Vector2(size, size);
                r.anchoredPosition = new Vector2(0, -(size / 2 + k * (size + gap)));
            }
        }

        // 그림은 자리를 꽉 채우고 넘치는 쪽을 자른다(cover)
        void Cover()
        {
            var tex = art.texture; if (tex == null) return;
            var r = artBox.rect;
            if (r.width <= 0 || r.height <= 0) { art.uvRect = new Rect(0, 0, 1, 1); return; }
            float boxA = r.width / r.height, texA = (float)tex.width / tex.height;
            art.uvRect = texA > boxA ? new Rect((1 - boxA / texA) / 2, 0, boxA / texA, 1) : new Rect(0, (1 - texA / boxA) / 2, 1, texA / boxA);
        }

        void OnRectTransformDimensionsChange() { if (art != null && art.texture != null) Cover(); }
    }
}
