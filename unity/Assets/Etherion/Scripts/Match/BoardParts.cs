using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 6: 전장 조각에 쓰는 작은 도구 — 코드로 만든 그림(둥근 네모 · 동그라미)과 놓기
    public static class Gfx
    {
        static Sprite rounded, circle, ring;

        // 코드로 만든 판 그림은 K배 해상도로 그리고 pixelsPerUnit도 K배 — 화면 크기는 그대로, 큰 화면(1080p · 4K)에서도 모서리 · 선이 흐리지 않다
        const int K = 4;
        const float PPU = 100 * K;
        static float Edge(float v) { return Mathf.Clamp01(v / (K * .8f) + .5f); }   // 경계 부드러움 ≈ 0.8 화면 단위

        // 둥근 네모 테두리만(두께 1.5) — 9칸 늘림
        public static Sprite RoundedLine()
        {
            if (ring != null) return ring;
            const int n = 32 * K, rad = 10 * K; const float th = 1.5f * K;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + .5f, rad, n - rad), cy = Mathf.Clamp(y + .5f, rad, n - rad);
                    float d = Mathf.Sqrt((x + .5f - cx) * (x + .5f - cx) + (y + .5f - cy) * (y + .5f - cy));
                    float outer = Edge(rad - d), inner = Edge(rad - th - d);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)((outer - inner) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            float b = rad + K;
            ring = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f), PPU, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            return ring;
        }

        public static Image Outline(RectTransform parent, Color c)
        {
            var i = Image(parent, "Line", RoundedLine(), c);
            Fill(i.rectTransform);
            return i;
        }

        // 입체 단추 판(6단계): 위는 밝고 아래로 어두워지는 둥근 네모 + 위 테 빛 · 아래 안쪽 그늘 + 바닥 그림자(아래 4/48).
        //   9칸 늘림은 좌우만(위아래는 통째로 늘어 그러데이션이 살아 있음). 색(Image.color)을 곱해 금 · 청동 단추를 만든다.
        static Sprite bevel;
        public const float BevelShadow = 4f / 48f;   // 판 높이 중 그림자 몫
        public static Sprite Bevel()
        {
            if (bevel != null) return bevel;
            const int w = 32 * K, h = 48 * K, rad = 10 * K, sh = 4 * K;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float fx = x + .5f, fy = y + .5f;
                    // 몸통(y ≥ sh)
                    float cx = Mathf.Clamp(fx, rad, w - rad), cy = Mathf.Clamp(fy, sh + rad, h - rad);
                    float d = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
                    float body = Edge(rad - d);
                    float t = Mathf.Clamp01((fy - sh) / (h - sh));
                    float b = Mathf.Lerp(.55f, 1f, Mathf.Pow(t, .7f));
                    if (fy > h - 3.2f * K) b = 1f;                              // 위 테 빛
                    else if (fy > h - 6f * K) b = Mathf.Max(b, .97f);
                    if (fy < sh + 3.5f * K) b *= .72f;                          // 아래 안쪽 그늘
                    // 그림자: 몸통을 아래로 3px 옮긴 모양, 부드럽게
                    float sy = Mathf.Clamp(fy + 3f * K, sh + rad, h - rad);
                    float sd = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy + 3f * K - sy) * (fy + 3f * K - sy));
                    float shadow = Mathf.Clamp01((rad + 1.5f * K - sd) / (3f * K)) * .6f;
                    float a = body + shadow * (1 - body);
                    float rgb = a > 0 ? b * body / a : 0;
                    byte v = (byte)(Mathf.Clamp01(rgb) * 255);
                    px[y * w + x] = new Color32(v, v, v, (byte)(Mathf.Clamp01(a) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            bevel = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), PPU, 0, SpriteMeshType.FullRect, new Vector4(rad + K, 0, rad + K, 0));
            return bevel;
        }

        // 둥근 네모(9칸 늘림) — 모서리 반지름 10px 판
        public static Sprite Rounded()
        {
            if (rounded != null) return rounded;
            const int n = 32 * K, rad = 10 * K;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + .5f, rad, n - rad), cy = Mathf.Clamp(y + .5f, rad, n - rad);
                    float d = Mathf.Sqrt((x + .5f - cx) * (x + .5f - cx) + (y + .5f - cy) * (y + .5f - cy));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Edge(rad - d) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            float b = rad + K;
            rounded = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f), PPU, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            return rounded;
        }

        // 아래에서 위로 옅어지는 그늘(세로 256) · 가운데가 진하고 양끝이 사라지는 가는 선(가로 256)
        static Sprite vfade, hfade;
        public static Sprite VFade()
        {
            if (vfade != null) return vfade;
            const int n = 256;
            var tex = new Texture2D(1, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n];
            for (int y = 0; y < n; y++) { float t = 1 - (y + .5f) / n; px[y] = new Color32(255, 255, 255, (byte)(Mathf.SmoothStep(0, 1, t) * 255)); }
            tex.SetPixels32(px); tex.Apply();
            vfade = Sprite.Create(tex, new Rect(0, 0, 1, n), new Vector2(.5f, .5f));
            return vfade;
        }
        public static Sprite HFade()
        {
            if (hfade != null) return hfade;
            const int n = 256;
            var tex = new Texture2D(n, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n];
            for (int x = 0; x < n; x++) { float t = 1 - Mathf.Abs((x + .5f) / n * 2 - 1); px[x] = new Color32(255, 255, 255, (byte)(Mathf.SmoothStep(0, 1, t) * 255)); }
            tex.SetPixels32(px); tex.Apply();
            hfade = Sprite.Create(tex, new Rect(0, 0, n, 1), new Vector2(.5f, .5f));
            return hfade;
        }

        // 작은 그림표(128px, 흰색 — Image.color로 물들임): 톱니바퀴(설정) · 스피커(소리 켬/끔)
        static Sprite gear, spkOn, spkOff;
        delegate float Cover(float x, float y);   // x · y = -1..1(위가 +), 1 = 안
        static Sprite Icon(Cover f)
        {
            const int n = 128; const int ss = 3;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float a = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                            a += f((x + (sx + .5f) / ss) / n * 2 - 1, (y + (sy + .5f) / ss) / n * 2 - 1);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a / (ss * ss)) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
        }
        public static Sprite Gear()
        {
            if (gear != null) return gear;
            gear = Icon((x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y), th = Mathf.Atan2(y, x);
                float tooth = Mathf.Cos(th * 8) > .25f ? .86f : .68f;   // 이 8개
                return r < tooth && r > .3f ? 1 : 0;
            });
            return gear;
        }
        public static Sprite Speaker(bool on)
        {
            if (on ? spkOn != null : spkOff != null) return on ? spkOn : spkOff;
            var sp = Icon((x, y) =>
            {
                // 몸통(네모) + 나팔(사다리꼴)
                if (x > -.8f && x < -.42f && Mathf.Abs(y) < .26f) return 1;
                if (x >= -.42f && x < .02f && Mathf.Abs(y) < .26f + (x + .42f) * 1.25f) return 1;
                if (on)
                {
                    float r = Mathf.Sqrt((x - .02f) * (x - .02f) + y * y), ang = Mathf.Abs(Mathf.Atan2(y, x - .02f));
                    if (ang < .8f && ((r > .3f && r < .42f) || (r > .58f && r < .7f))) return 1;   // 소리 물결 두 줄
                }
                else
                {
                    float u = x - .52f, v = y;   // X
                    if (Mathf.Abs(u) < .3f && Mathf.Abs(v) < .3f && (Mathf.Abs(u - v) < .09f || Mathf.Abs(u + v) < .09f)) return 1;
                }
                return 0;
            });
            if (on) spkOn = sp; else spkOff = sp;
            return sp;
        }

        // 부드러운 빛 점(가운데 진하고 바깥으로 사라짐) — 고른 것 뒤 은은한 빛
        static Sprite softDot;
        public static Sprite SoftDot()
        {
            if (softDot != null) return softDot;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1, d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = (1 - d) * (1 - d);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            softDot = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
            return softDot;
        }

        public static Sprite Circle()
        {
            if (circle != null) return circle;
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n - .5f, dy = (y + .5f) / n - .5f, d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01((.5f - d) * n / 1.5f) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
            return circle;
        }

        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            return r;
        }

        // 왼쪽 위 기준 사각형(x 오른쪽 · y 아래로)에 놓는다
        public static void Place(RectTransform r, Rect a)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(a.x, -a.y); r.sizeDelta = new Vector2(a.width, a.height);
        }

        // 부모를 꽉 채우고 안쪽 여백(왼 · 아래 · 오른 · 위)
        public static RectTransform Fill(RectTransform r, float l = 0, float b = 0, float rr = 0, float t = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
            r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rr, -t);
            return r;
        }

        public static Image Image(Transform parent, string name, Sprite s, Color c, bool aspect = false)
        {
            var r = Node(parent, name);
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = s; i.color = c; i.raycastTarget = false; i.preserveAspect = aspect;
            if (s != null && s.border != Vector4.zero) i.type = UnityEngine.UI.Image.Type.Sliced;
            return i;
        }

        public static TMP_Text Text(Transform parent, string name, TMP_FontAsset font, float size, Color c, TextAlignmentOptions al)
        {
            var r = Node(parent, name);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font; t.fontSize = size; t.color = c; t.alignment = al; t.raycastTarget = false; t.richText = true;
            t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow;
            Lang.Attach(t);
            return t;
        }

        // 가운데 (cx, cy)에 w × h — 부모 왼쪽 위 기준
        public static void Center(RectTransform r, float cx, float cy, float w, float h) { Place(r, new Rect(cx - w / 2, cy - h / 2, w, h)); }

        public static string N(int v) { return v.ToString(CultureInfo.InvariantCulture); }
    }

    // 깃발 명판(nameplateHTML GJ:2591): 깃발 그림 위에 이름 · 단체 · 컴퓨터 · 공격/방어 꼬리표
    public sealed class Nameplate
    {
        readonly RectTransform root; readonly Image banner, roleBg; readonly TMP_Text name, sub, role;
        public Nameplate(Transform parent, string id)
        {
            root = Gfx.Node(parent, id);
            banner = Gfx.Image(root, "Banner", null, Color.white);
            Gfx.Fill(banner.rectTransform);
            name = Gfx.Text(root, "Name", Theme.Body, 17, Theme.GoldHi, TextAlignmentOptions.Center); name.fontStyle = FontStyles.Bold;
            sub = Gfx.Text(root, "Sub", Theme.Body, 10.5f, Theme.Ink2, TextAlignmentOptions.Center);
            roleBg = Gfx.Image(root, "RoleBg", Gfx.Rounded(), Theme.RiteAtk);
            role = Gfx.Text(roleBg.rectTransform, "Role", Theme.Body, 10.5f, Color.white, TextAlignmentOptions.Center); role.fontStyle = FontStyles.Bold;
            Gfx.Fill(role.rectTransform);
        }
        public void Set(Rect a, string playerName, string groupName, bool ai, bool attacker, Sprite flag)
        {
            Gfx.Place(root, a);
            banner.sprite = flag; banner.color = flag != null ? Color.white : Theme.PanelSolid;
            name.text = playerName;
            sub.text = groupName + (ai ? " · 컴퓨터" : "");
            role.text = attacker ? "공격" : "방어";
            roleBg.color = attacker ? Theme.RiteAtk : Theme.RiteDef;
            float h = a.height, cx = a.width * .42f;
            Gfx.Center(name.rectTransform, cx, h * .40f, a.width * .8f, 20);
            Gfx.Center(sub.rectTransform, cx, h * .60f, a.width * .84f, 14);
            Gfx.Center(roleBg.rectTransform, cx, h * .80f, 32, 15);
        }
    }

    // 에테르 제단(etherHTML GJ:2490): 뒤판 · 구슬(4단계 Task 7: 유리구슬 EtherOrb) · 숫자(쓸 수 있는 에테르) · /전체 · 앞판
    //   숫자는 구슬 지름에 맞춰 자동 크기(최소 크기 보장 · 두 자리도 잘리지 않음) + 짙은 테두리로 액체 위에서도 읽힌다.
    public sealed class EtherAltar
    {
        readonly RectTransform root; readonly Image back, front, shade; readonly TMP_Text num, tot;
        public readonly EtherOrb Orb;
        public EtherAltar(Transform parent, string id)
        {
            root = Gfx.Node(parent, id);
            back = Gfx.Image(root, "Back", ArtLib.Ui("ether/ether_back"), Color.white, true);
            Orb = new EtherOrb(root);
            if (Application.isPlaying) root.gameObject.AddComponent<OrbDriver>().Orb = Orb;
            front = Gfx.Image(root, "Front", ArtLib.Ui("ether/ether_front"), Color.white, true);
            shade = Gfx.Image(root, "NumShade", Sprite.Create(FxTex.Get(FxShape.Glow), new Rect(0, 0, 128, 128), new Vector2(.5f, .5f)), new Color(0, .02f, .1f, .55f)); shade.raycastTarget = false;
            num = Gfx.Text(root, "Num", Theme.Number, 30, Color.white, TextAlignmentOptions.Center); num.fontStyle = FontStyles.Bold;
            num.enableAutoSizing = true; num.textWrappingMode = TextWrappingModes.NoWrap; num.overflowMode = TextOverflowModes.Overflow;
            Underlay(num);
            tot = Gfx.Text(root, "Tot", Theme.Number, 12, new Color(.85f, .93f, 1f, .95f), TextAlignmentOptions.Center); tot.fontStyle = FontStyles.Bold;
            tot.enableAutoSizing = true; tot.textWrappingMode = TextWrappingModes.NoWrap;
            Underlay(tot);
        }
        // 짙은 그림자 테(밝은 액체 위에서도 읽히게)
        static void Underlay(TMP_Text t)
        {
            var m = t.fontMaterial;
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0, .03f, .12f, .95f));
            m.SetFloat("_UnderlaySoftness", .35f); m.SetFloat("_UnderlayDilate", .6f);
            m.SetFloat("_UnderlayOffsetX", 0); m.SetFloat("_UnderlayOffsetY", -.15f);
        }
        public string Text { get { return num.text + tot.text; } }
        public float NumSize { get { return num.fontSize; } }
        public void Set(Rect a, int ether, int total)
        {
            Gfx.Place(root, new Rect(a.x, a.y, a.width, a.height));
            float s = a.width * 1.55f, cx = a.width / 2, cy = a.width * .44f, d = a.width * .62f;
            Gfx.Center(back.rectTransform, cx, cy, s, s);
            Gfx.Center(front.rectTransform, cx, cy, s, s);
            Orb.Set(cx, cy, d, ether, total);
            num.fontSizeMax = Mathf.Max(22, d * .62f); num.fontSizeMin = Mathf.Max(16, d * .34f);
            Gfx.Center(num.rectTransform, cx, cy - d * .07f, d * .92f, d * .58f);
            Gfx.Center(shade.rectTransform, cx, cy - d * .02f, d * .95f, d * .9f);
            tot.fontSizeMax = Mathf.Max(14, d * .24f); tot.fontSizeMin = 12;
            Gfx.Center(tot.rectTransform, cx, cy + d * .3f, d * .8f, Mathf.Max(15, d * .24f));
            num.text = Gfx.N(ether); tot.text = "/" + Gfx.N(total);
            num.color = ether > 0 ? Color.white : new Color(.8f, .85f, .95f, 1);
        }
    }

    // 소각장(pyreHTML GJ:1198): 뒤판 · 불 · 앞판 + 장수 인장 + "소각장"
    public sealed class PyreView
    {
        readonly RectTransform root; readonly Image back, fire, front, seal; readonly TMP_Text count, label;
        public PyreView(Transform parent, string id)
        {
            root = Gfx.Node(parent, id);
            back = Gfx.Image(root, "Back", ArtLib.Ui("pyre/pyre_back"), Color.white, true);
            fire = Gfx.Image(root, "Fire", ArtLib.Ui("pyre/pyre_fire"), Color.white, true);
            front = Gfx.Image(root, "Front", ArtLib.Ui("pyre/pyre_front"), Color.white, true);
            seal = Gfx.Image(root, "Seal", Gfx.Circle(), new Color(.08f, .07f, .06f, .95f));
            count = Gfx.Text(seal.rectTransform, "Count", Theme.Number, 14, Theme.GoldHi, TextAlignmentOptions.Center); count.fontStyle = FontStyles.Bold;
            Gfx.Fill(count.rectTransform);
            var lb = Gfx.Image(root, "LabelBg", Gfx.Rounded(), new Color(.05f, .05f, .08f, .8f));
            label = Gfx.Text(lb.rectTransform, "Label", Theme.Body, 10.5f, Theme.Ink, TextAlignmentOptions.Center);
            label.text = "소각장"; Gfx.Fill(label.rectTransform);
        }
        public int Count { get; private set; }
        public void Set(Rect a, int n, bool labelAbove)
        {
            Count = n;
            Gfx.Place(root, a);
            foreach (var i in new[] { back, fire, front }) Gfx.Fill(i.rectTransform);
            fire.gameObject.SetActive(n > 0);
            float d = Mathf.Max(20, a.width * .3f);
            Gfx.Center(seal.rectTransform, a.width * .82f, a.height * .82f, d, d);
            count.fontSize = d * .55f; count.text = Gfx.N(n);
            var lb = (RectTransform)label.transform.parent;
            Gfx.Center(lb, a.width / 2, labelAbove ? -9 : a.height + 9, 52, 16);
        }
    }

    // 덱: 카드 뒷면 더미 + 남은 장수 + "덱"
    public sealed class DeckView
    {
        readonly RectTransform root; readonly Image edge, back, seal, tab; readonly TMP_Text count, label;
        public DeckView(Transform parent, string id)
        {
            root = Gfx.Node(parent, id);
            edge = Gfx.Image(root, "Edge", Gfx.Rounded(), new Color32(0x8a, 0x6a, 0x2a, 0xff));
            back = Gfx.Image(root, "Back", ArtLib.CardBack(false), Color.white);
            seal = Gfx.Image(root, "Seal", Gfx.Circle(), new Color(.05f, .05f, .09f, .9f));
            count = Gfx.Text(seal.rectTransform, "Count", Theme.Number, 18, Color.white, TextAlignmentOptions.Center); count.fontStyle = FontStyles.Bold;
            Gfx.Fill(count.rectTransform);
            tab = Gfx.Image(root, "Tab", Gfx.Rounded(), new Color(.05f, .05f, .09f, .85f));
            label = Gfx.Text(tab.rectTransform, "Label", Theme.Body, 10.5f, Theme.Ink, TextAlignmentOptions.Center); label.text = "덱";
            Gfx.Fill(label.rectTransform);
        }
        public int Count { get; private set; }
        public void Set(Rect a, int n)
        {
            Count = n;
            Gfx.Place(root, a);
            Gfx.Place(edge.rectTransform, new Rect(4, 4, a.width, a.height));
            Gfx.Place(back.rectTransform, new Rect(0, 0, a.width, a.height));
            back.gameObject.SetActive(n > 0); edge.gameObject.SetActive(n > 1);
            Gfx.Center(seal.rectTransform, a.width / 2, a.height / 2, 40, 40);
            count.text = Gfx.N(n);
            Gfx.Center(tab.rectTransform, a.width / 2, 14, 30, 16);
        }
    }

    // 생명(infoHTML GJ:2681): 심장석(유리 · 피 · 덮개) + 큰 숫자 + /최대, 상대 쪽은 핸드 장수
    public sealed class LifeGem
    {
        readonly RectTransform root; readonly Image panel, glass, blood, top; readonly TMP_Text num, cap, label, hand;
        public LifeGem(Transform parent, string id)
        {
            root = Gfx.Node(parent, id);
            panel = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.06f, .07f, .11f, .88f));
            Gfx.Fill(panel.rectTransform);
            Gfx.Outline(root, Theme.LineGold);
            glass = Gfx.Image(root, "Glass", ArtLib.Ui("life/heart_glass"), Color.white, true);
            blood = Gfx.Image(root, "Blood", ArtLib.Ui("life/heart_blood"), Color.white, true);
            blood.type = UnityEngine.UI.Image.Type.Filled; blood.fillMethod = UnityEngine.UI.Image.FillMethod.Vertical; blood.fillOrigin = 0;
            top = Gfx.Image(root, "Top", ArtLib.Ui("life/heart_top"), Color.white, true);
            num = Gfx.Text(root, "Num", Theme.Number, 34, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); num.fontStyle = FontStyles.Bold;
            cap = Gfx.Text(root, "Cap", Theme.Number, 12, Theme.Ink2, TextAlignmentOptions.MidlineLeft);
            label = Gfx.Text(root, "Label", Theme.Number, 10, Theme.Ink2, TextAlignmentOptions.Center); label.text = "LIFE";
            hand = Gfx.Text(root, "Hand", Theme.Body, 12, Theme.Ink, TextAlignmentOptions.Center);
        }
        public string Text { get { return num.text; } }
        public void Set(Rect a, int life, int lifeCap, int handCount, bool foe)
        {
            Gfx.Place(root, a);
            float gh = a.height * (foe ? .82f : .62f), gx = foe ? 16 + gh * .4f : 14 + gh * .45f, gy = foe ? a.height / 2 : a.height * .52f;
            foreach (var i in new[] { glass, blood, top }) Gfx.Center(i.rectTransform, gx, gy, gh * .8f, gh);
            blood.fillAmount = lifeCap > 0 ? Mathf.Clamp01((float)life / lifeCap) : 1;
            num.fontSize = foe ? 30 : 40;
            num.text = Gfx.N(life); cap.text = "/" + Gfx.N(lifeCap);
            float nx = gx + gh * .5f + 6;
            Gfx.Place(num.rectTransform, new Rect(nx, gy - 22, 70, 40));
            Gfx.Place(cap.rectTransform, new Rect(nx + num.preferredWidth + 2, gy - 4, 40, 18));
            label.gameObject.SetActive(!foe);
            Gfx.Place(label.rectTransform, new Rect(nx, 10, 60, 14));
            hand.gameObject.SetActive(foe);
            hand.text = "<size=22><b>" + Gfx.N(handCount) + "</b></size>\n핸드";
            Gfx.Place(hand.rectTransform, new Rect(a.width - 62, 8, 52, a.height - 16));
        }
    }

    // 가운데 띠(phaseText GJ:2778 · actionBarHTML GJ:2806): ROUND n · 단계 · 준비 완료 자리 · 도구 줄 자리
    public sealed class MidBar
    {
        readonly RectTransform root; readonly Image band, ready, tools, readyEdge; readonly TMP_Text round, phase, readyT, clock;
        public MidBar(Transform parent, string id)
        {
            root = Gfx.Node(parent, id);
            band = Gfx.Image(root, "Band", null, new Color(.04f, .045f, .07f, .78f));
            var lt = Gfx.Image(root, "LineTop", null, Theme.LineGold); var lb = Gfx.Image(root, "LineBot", null, Theme.LineGold);
            lt.rectTransform.anchorMin = new Vector2(0, 1); lt.rectTransform.anchorMax = Vector2.one; lt.rectTransform.sizeDelta = new Vector2(0, 1); lt.rectTransform.anchoredPosition = Vector2.zero; lt.rectTransform.pivot = new Vector2(.5f, 1);
            lb.rectTransform.anchorMin = Vector2.zero; lb.rectTransform.anchorMax = new Vector2(1, 0); lb.rectTransform.sizeDelta = new Vector2(0, 1); lb.rectTransform.anchoredPosition = Vector2.zero; lb.rectTransform.pivot = new Vector2(.5f, 0);
            round = Gfx.Text(root, "Round", Theme.Number, 26, Theme.GoldHi, TextAlignmentOptions.MidlineRight);
            phase = Gfx.Text(root, "Phase", Theme.Body, 17, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); phase.fontStyle = FontStyles.Bold;
            clock = Gfx.Text(root, "Clock", Theme.Number, 20, Theme.Ink, TextAlignmentOptions.MidlineRight);
            ready = Gfx.Image(parent, "Ready", Gfx.Bevel(), new Color(.05f, .06f, .1f, .9f));
            readyEdge = Gfx.Outline(ready.rectTransform, Theme.LineGold);
            readyT = Gfx.Text(ready.rectTransform, "ReadyText", Theme.Body, 15, Theme.Ink2, TextAlignmentOptions.Center); Gfx.Fill(readyT.rectTransform);
            tools = Gfx.Image(parent, "Tools", Gfx.Rounded(), new Color(.05f, .06f, .1f, .9f));
            Gfx.Outline(tools.rectTransform, Theme.LineGold);
        }
        public string PhaseText { get { return phase.text; } }
        public string ClockText { get { return clock.gameObject.activeSelf ? clock.text : null; } }
        public void Set(BoardRects L, int turn, string phaseLine, string readyLine, bool readyHot, string clockText = null, bool clockLow = false)
        {
            var a = L.midbar;
            Gfx.Place(root, a);
            Gfx.Fill(band.rectTransform);
            round.text = "<size=12>ROUND</size>  " + Gfx.N(BannerText.RoundOf(turn));
            Gfx.Place(round.rectTransform, new Rect(160, 0, 160, a.height));
            phase.text = phaseLine;
            Gfx.Place(phase.rectTransform, new Rect(340, 0, Mathf.Max(100, L.readyBox.x - a.x - 360), a.height));
            // 준비 완료: 누를 때만 작은 금빛 입체 단추(가운데 · 196×40), 기다릴 때는 판 없이 글만(누르는 자리는 그대로 readyBox)
            var rb = L.readyBox;
            float bw = Mathf.Min(196, rb.width), bh = Mathf.Min(40, rb.height);
            Gfx.Place(ready.rectTransform, new Rect(rb.x + (rb.width - bw) / 2, rb.y + (rb.height - bh) / 2, bw, bh));
            readyT.text = readyLine;
            ready.sprite = readyHot ? Gfx.Bevel() : Gfx.Rounded(); ready.type = Image.Type.Sliced;
            ready.color = readyHot ? FlatButton.Primary : new Color(0, 0, 0, 0);
            readyEdge.gameObject.SetActive(readyHot);
            readyEdge.color = new Color32(0xff, 0xec, 0xb0, 0xcc);
            Gfx.Fill(readyEdge.rectTransform, 0, readyHot ? bh * Gfx.BevelShadow : 0, 0, 0);
            Gfx.Fill(readyT.rectTransform, 0, readyHot ? bh * Gfx.BevelShadow + 1 : 0, 0, 0);
            readyT.color = readyHot ? FlatButton.PrimaryInk : Theme.Ink2;
            readyT.fontStyle = readyHot ? FontStyles.Bold : FontStyles.Italic;
            readyT.fontSize = readyHot ? 16 : 14; readyT.characterSpacing = readyHot ? 3 : 0;
            Gfx.Place(tools.rectTransform, L.toolBar);
            clock.gameObject.SetActive(clockText != null);
            clock.text = "<size=14>⧗</size> " + clockText;
            clock.color = clockLow ? Theme.Bad : Theme.Ink;
            Gfx.Place(clock.rectTransform, new Rect(L.readyBox.x - a.x - 112, 0, 100, a.height));
        }
    }
}
