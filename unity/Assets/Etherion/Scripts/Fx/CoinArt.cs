using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 4단계 Task 6: 두께가 보이는 금화 — 앞면(볼록한 테 · 홈 · 구슬 고리 · 은은한 별 문양) · 뒷면(청동 · 초승달) 질감은 코드로 만든다.
    //   돌 때(y축) 앞면 폭 = 지름 × |cos|, 옆면 띠 = 두께 × |sin| — 뒤 테 · 옆면 · 앞면 세 겹으로 입체를 흉내 낸다. 앞면 위로 광택 띠가 지나간다(동그라미 Mask).
    // 카드 글 속 코인 그림(TMP 스프라이트 "coin") — 글 색으로 물든다(tint): +는 금, −는 붉게. 작은 점(●)이 코인처럼 보이지 않던 것.
    //   스프라이트 셰이더는 TMP 기본 EmojiOne 자산(Resources)의 것을 빌린다(빌드에 늘 들어 있음).
    public static class CoinGlyph
    {
        public const string Tag = "<sprite name=\"coin\" tint=1>";
        static TMP_SpriteAsset asset; static bool failed;
        public static TMP_SpriteAsset Asset { get { if (asset == null && !failed) { try { asset = Make(); } catch (System.Exception e) { Debug.LogWarning("CoinGlyph: " + e.Message); asset = null; } failed = asset == null; } return asset; } }

        static TMP_SpriteAsset Make()
        {
            var emoji = Resources.Load<TMP_SpriteAsset>("Sprite Assets/EmojiOne");
            var shader = emoji != null && emoji.material != null ? emoji.material.shader : Shader.Find("TextMeshPro/Sprite");
            if (shader == null) return null;
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "CoinGlyph" };
            var px = new Color32[N * N];
            var L = new Vector2(-.6f, .8f).normalized;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((.96f - r) * N * .5f);
                    // 밝은 면 · 볼록한 테(빛 쪽 밝고 반대 어둡게) · 안쪽 홈 · 가운데 작은 별빛
                    float lit = .78f + .22f * Vector2.Dot(new Vector2(u, v), L);
                    float b = lit;
                    if (r > .74f) b = .62f + .38f * Mathf.Clamp01(.5f + Vector2.Dot(new Vector2(u, v) / Mathf.Max(r, .001f), L) * .6f);
                    else if (r > .64f) b *= .7f;
                    float star = Mathf.Max(0, 1 - (Mathf.Abs(u) * 5 + Mathf.Abs(v) * 1.6f)) + Mathf.Max(0, 1 - (Mathf.Abs(v) * 5 + Mathf.Abs(u) * 1.6f));
                    b = Mathf.Clamp01(b + star * .35f);
                    byte c = (byte)(b * 255);
                    px[y * N + x] = new Color32(c, c, c, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            var sa = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            sa.name = "EtherionCoin"; sa.hideFlags = HideFlags.DontUnloadUnusedAsset;
            // 판 번호가 비면 TMP가 옛 자산으로 보고 고치려다(UpgradeSpriteAsset) 멈춘다 — 지금 판(1.1.0)이라 적어 둔다
            var vf = typeof(TMP_SpriteAsset).GetField("m_Version", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (vf != null) vf.SetValue(sa, "1.1.0");
            sa.spriteSheet = t;
            var m = new Material(shader) { name = "EtherionCoin", hideFlags = HideFlags.DontUnloadUnusedAsset }; m.mainTexture = t; sa.material = m;
            var g = new TMP_SpriteGlyph(0, new UnityEngine.TextCore.GlyphMetrics(N, N, N * .02f, N * .84f, N * 1.06f), new UnityEngine.TextCore.GlyphRect(0, 0, N, N), 1, 0);
            sa.spriteGlyphTable.Add(g);
            sa.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xE0C0, g) { name = "coin" });
            sa.UpdateLookupTables();
            return sa;
        }
        public static string Many(int n) { var sb = new System.Text.StringBuilder(); for (int i = 0; i < n; i++) sb.Append(Tag); return sb.ToString(); }
    }

    public static class CoinTex
    {
        static Sprite front, back, shine;
        public static Sprite Front { get { if (front == null) front = Make(true); return front; } }
        public static Sprite Back { get { if (back == null) back = Make(false); return back; } }
        public static Sprite Shine { get { if (shine == null) shine = MakeShine(); return shine; } }

        static float Ring(float r, float at, float w) { float d = (r - at) / w; return Mathf.Exp(-d * d); }

        static Sprite Make(bool heads)
        {
            const int N = 256; var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = heads ? "CoinFront" : "CoinBack" };
            var px = new Color32[N * N];
            Color baseC = heads ? new Color(.93f, .74f, .33f) : new Color(.5f, .36f, .18f);
            Color hi = heads ? new Color(1f, .95f, .72f) : new Color(.78f, .6f, .36f);
            Color lo = heads ? new Color(.52f, .34f, .1f) : new Color(.22f, .14f, .06f);
            var L = new Vector2(-.6f, .8f).normalized;   // 빛: 왼쪽 위(텍스처 y 위)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((1 - r) * N * .5f);
                    if (a <= 0) { px[y * N + x] = new Color32(0, 0, 0, 0); continue; }
                    var n = r > 1e-4f ? new Vector2(u, v) / r : Vector2.zero;
                    float lit = Vector2.Dot(n, L);
                    Color c;
                    if (r > .86f)
                    {   // 볼록한 테: 바깥 반은 빛을 받고 안쪽 반은 반대
                        float side = r > .93f ? lit : -lit;
                        c = Color.Lerp(baseC, side > 0 ? hi : lo, Mathf.Abs(side) * .75f);
                    }
                    else
                    {
                        // 바닥: 왼쪽 위가 밝은 판 + 가운데 살짝 볼록
                        float g = .5f + .5f * (-u * .45f + v * .55f);
                        c = Color.Lerp(Color.Lerp(baseC, lo, .25f), Color.Lerp(baseC, hi, .35f), g);
                        // 홈(테 안쪽 어두운 줄)
                        c = Color.Lerp(c, lo, Ring(r, .845f, .018f) * .85f);
                        // 구슬 고리
                        float ang = Mathf.Atan2(v, u); float bead = Mathf.Cos(ang * 36) * .5f + .5f;
                        c = Color.Lerp(c, bead > .6f ? hi : lo, Ring(r, .75f, .022f) * .55f);
                        // 문양(옅게 — 위에 글씨가 올라간다)
                        float emb = 0;
                        if (heads)
                        {   // 여덟 꼭지 별
                            float star = .42f + .18f * Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 4)), 6);
                            emb = Mathf.Clamp01((star - r) * 40) * .22f;
                        }
                        else
                        {   // 초승달
                            float d1 = new Vector2(u, v).magnitude, d2 = new Vector2(u - .16f, v - .1f).magnitude;
                            emb = Mathf.Clamp01((.42f - d1) * 40) * Mathf.Clamp01((d2 - .36f) * 40) * .3f;
                        }
                        c = Color.Lerp(c, hi, emb);
                    }
                    c.a = a; px[y * N + x] = c;
                }
            t.SetPixels32(px); t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100);
        }

        static Sprite MakeShine()
        {
            const int N = 64; var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CoinShine" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float u = (x + .5f) / N * 2 - 1; float a = Mathf.Exp(-u * u * 9); px[y * N + x] = new Color(1, 1, .92f, a); }
            t.SetPixels32(px); t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100);
        }
    }

    public sealed class CoinArt
    {
        public readonly RectTransform r;          // 자리 · 크기(밀림 · 튐은 여기)
        readonly RectTransform body;               // 눌림 · 크기
        readonly Image rim, edge, face, shine;
        readonly RectTransform labelBox;
        public readonly TMP_Text label;
        readonly float size;
        float shineT;

        public CoinArt(Transform parent, string name, float size, float labelSize = 0)
        {
            this.size = size;
            r = Gfx.Node(parent, name); r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f); r.sizeDelta = new Vector2(size, size);
            body = Gfx.Node(r, "Body"); Center(body, size, size);
            rim = Gfx.Image(body, "Rim", CoinTex.Back, new Color(.42f, .28f, .1f, 1)); Center(rim.rectTransform, size, size);
            edge = Gfx.Image(body, "Edge", null, new Color(.62f, .45f, .17f, 1)); Center(edge.rectTransform, 0, size * .94f);
            face = Gfx.Image(body, "Face", CoinTex.Front, Color.white); Center(face.rectTransform, size, size);
            face.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            shine = Gfx.Image(face.rectTransform, "Shine", CoinTex.Shine, new Color(1, 1, 1, .5f)); Center(shine.rectTransform, size * .3f, size * 1.6f);
            shine.rectTransform.localRotation = Quaternion.Euler(0, 0, -24);
            labelBox = Gfx.Node(face.rectTransform, "LabelBox"); Center(labelBox, size, size);
            if (labelSize > 0)
            {
                label = Gfx.Text(labelBox, "T", Theme.Number, labelSize, new Color32(0x2a, 0x1a, 0x06, 0xff), TextAlignmentOptions.Center);
                label.fontStyle = FontStyles.Bold; Gfx.Fill(label.rectTransform, 4, 4, 4, 4);
            }
        }

        static void Center(RectTransform t, float w, float h)
        {
            t.anchorMin = t.anchorMax = new Vector2(.5f, .5f); t.pivot = new Vector2(.5f, .5f); t.anchoredPosition = Vector2.zero; t.sizeDelta = new Vector2(w, h);
        }

        // angle: y축으로 돈 각(도), lift: 위로 뜬 높이, squash: 눌림(1 = 없음, >1 납작), tint: 앞면 색 곱(어둡게 · 잿빛)
        public void Set(float angle, float scale, float lift, float squash, Color tint, float dt)
        {
            float rad = angle * Mathf.Deg2Rad, c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            bool front = c >= 0;
            float T = size * .12f, w = size * Mathf.Max(.04f, Mathf.Abs(c));
            float off = T * s * .5f;
            body.localScale = new Vector3(scale * squash, scale / squash, 1);
            body.anchoredPosition = new Vector2(0, lift);
            face.sprite = front ? CoinTex.Front : CoinTex.Back;
            face.color = tint;
            face.rectTransform.sizeDelta = new Vector2(w, size); face.rectTransform.anchoredPosition = new Vector2(off, 0);
            rim.rectTransform.sizeDelta = new Vector2(w, size); rim.rectTransform.anchoredPosition = new Vector2(-off, 0);
            edge.rectTransform.sizeDelta = new Vector2(Mathf.Abs(T * s), size * .94f); edge.rectTransform.anchoredPosition = Vector2.zero;
            var ec = front ? new Color(.66f, .48f, .18f, 1) : new Color(.36f, .25f, .1f, 1);
            edge.color = ec * new Color(tint.r, tint.g, tint.b, 1); rim.color = new Color(.4f, .27f, .1f, 1) * new Color(tint.r, tint.g, tint.b, 1);
            labelBox.sizeDelta = new Vector2(size, size); labelBox.localScale = new Vector3(Mathf.Max(.04f, Mathf.Abs(c)), 1, 1);
            if (label != null) label.gameObject.SetActive(front || Mathf.Abs(c) > .2f);
            // 광택: 1.8초마다 왼쪽 → 오른쪽(앞면일 때만)
            shineT = (shineT + dt) % 1.8f;
            float p = shineT / .7f;
            bool sh = front && p < 1;
            shine.gameObject.SetActive(sh);
            if (sh) { shine.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-size * .8f, size * .8f, p) * Mathf.Abs(c), 0); shine.color = new Color(1, 1, .95f, .55f * Mathf.Sin(p * Mathf.PI) * tint.a); }
        }
    }

    // 코인 연출: 내려앉는 쿵(먼지 고리 · 앞면 금빛 고리 조각 · 뒷면 잿빛 연기) · 다시 던지기 에테르 줄기
    public static class CoinFx
    {
        static Color A(Color c, float a) { c.a = a; return c; }

        public static void Slam(FxKit k, Vector2 at, float size, bool heads)
        {
            if (k == null || !k.On) return;
            var foot = at + new Vector2(0, size * .45f);
            k.Ring(foot, A(heads ? new Color(.85f, .72f, .45f) : new Color(.55f, .52f, .5f), .7f), size * .3f, size * 1.1f, .5f, 0, FxShape.Ring, 0, 0, 3.2f);
            k.Smoke(foot, heads ? new Color(.5f, .42f, .3f, .35f) : new Color(.35f, .35f, .38f, .55f), heads ? 5 : 10, size * .4f, heads ? .7f : 1.1f, size * .5f, 0, heads ? -20 : -45);
            if (heads)
            {
                k.Glow(at, A(Theme.GoldHi, .9f), size * .4f, size * 1.9f, .45f);
                k.Ring(at, A(Theme.GoldHi, .95f), size * .45f, size * 1.25f, .45f);
                k.Ring(at, A(Theme.Gold, .7f), size * .5f, size * .9f, .7f, .05f, FxShape.RuneRing, 120);
                k.Burst(at, Theme.Gold, 16, 380, .8f, size * .1f, 0, 700, -90, 160, FxShape.Shard, false);
                k.Sparks(at, Theme.GoldHi, 18, 800, .35f, size * .3f);
                k.Burst(at, Color.white, 6, 120, .7f, size * .14f, .05f, -60, -90, 360, FxShape.Star, true, 1.2f, A(Theme.GoldHi, 0));
            }
            else
            {
                k.Glow(at, new Color(.2f, .18f, .22f, .6f), size * .5f, size * 1.4f, .5f, 0, FxShape.Glow, false);
                k.Debris(at, new Color(.35f, .32f, .3f, 1), 8, 300, .7f, size * .07f);
            }
        }

        // 다시 던지기: 아래에서 에테르 줄기가 솟아 코인을 감싼다
        public static void Reflip(FxKit k, Vector2 at, float size)
        {
            if (k == null || !k.On) return;
            var e = Theme.Ether;
            k.Streak(at + new Vector2(0, size * 1.2f), A(e, .8f), size * 2.6f, size * .35f, 90, .45f, 0, FxShape.Spark, 1.4f);
            k.Suck(at, e, 18, size * 1.2f, .45f, size * .1f);
            k.Ring(at, A(e, .85f), size * .7f, size * .45f, .4f, 0, FxShape.RuneRing, -200);
            k.Glow(at, A(e, .6f), size * .4f, size * 1.3f, .5f);
        }
    }
}
