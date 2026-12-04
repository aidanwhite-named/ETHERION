using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 4단계 Task 7: 에테르 유리구슬 — 구 음영 바탕(Mask) 안에 출렁이는 에테르 액체(남은 / 전체 높이) · 도는 소용돌이,
    //   위에 왼쪽 위 반사광 · 작은 반짝 · 테 빛, 밑에 그림자. 에테르가 오르내리면 액체가 출렁이고 구슬이 잠깐 빛난다.
    //   질감은 코드로(128px). 움직임은 Step(dt) — 플레이 중에는 OrbDriver(Update)가 부른다.
    public sealed class EtherOrb
    {
        static Texture2D baseT, liquidT, swirlT, hiT, rimT;
        static Sprite baseS;

        public readonly RectTransform r;
        readonly Image shadow, bas, glint, hi, rim, pulse;
        readonly RawImage liquid, swirl, swirl2;
        float level = -1, target, slosh, t, flash;
        int lastEther = int.MinValue;
        public float Level { get { return level; } }
        public float Slosh { get { return slosh; } }

        public EtherOrb(Transform parent)
        {
            r = Gfx.Node(parent, "EtherOrb");
            shadow = Gfx.Image(r, "Shadow", Sprite.Create(FxTex.Get(FxShape.Glow), new Rect(0, 0, 128, 128), new Vector2(.5f, .5f)), new Color(0, 0, .02f, .7f));
            bas = Gfx.Image(r, "Base", BaseS, Color.white);
            bas.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            liquid = Raw(bas.rectTransform, "Liquid", LiquidT, new Color(1, 1, 1, .9f), false);
            swirl = Raw(bas.rectTransform, "Swirl", SwirlT, new Color(.55f, .9f, 1f, .55f), true);
            swirl2 = Raw(bas.rectTransform, "Swirl2", SwirlT, new Color(.7f, .55f, 1f, .2f), true);
            pulse = Gfx.Image(r, "Pulse", Sprite.Create(FxTex.Get(FxShape.Glow), new Rect(0, 0, 128, 128), new Vector2(.5f, .5f)), new Color(.6f, .95f, 1, 0));
            pulse.material = FxTex.Additive;
            rim = Gfx.Image(r, "Rim", Sprite.Create(RimT, new Rect(0, 0, 128, 128), new Vector2(.5f, .5f)), new Color(.75f, .95f, 1, .9f)); rim.material = FxTex.Additive;
            hi = Gfx.Image(r, "Hi", Sprite.Create(HiT, new Rect(0, 0, 64, 64), new Vector2(.5f, .5f)), new Color(1, 1, 1, .75f));
            glint = Gfx.Image(r, "Glint", Sprite.Create(FxTex.Get(FxShape.Star), new Rect(0, 0, 128, 128), new Vector2(.5f, .5f)), new Color(1, 1, 1, .9f)); glint.material = FxTex.Additive;
            foreach (var g in new Graphic[] { shadow, bas, liquid, swirl, swirl2, pulse, rim, hi, glint }) g.raycastTarget = false;
        }

        static RawImage Raw(Transform p, string name, Texture tex, Color c, bool add)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage)); go.transform.SetParent(p, false);
            var im = go.GetComponent<RawImage>(); im.texture = tex; im.color = c; if (add) im.material = FxTex.Additive;
            return im;
        }

        static void Ctr(RectTransform t, Vector2 c, float w, float h) { t.anchorMin = t.anchorMax = new Vector2(.5f, .5f); t.pivot = new Vector2(.5f, .5f); t.anchoredPosition = c; t.sizeDelta = new Vector2(w, h); }

        float D { get { return r.sizeDelta.x; } }

        // 자리(부모 왼쪽 위 기준 가운데 · 지름)와 값
        public void Set(float cx, float cy, float d, int ether, int total)
        {
            Gfx.Center(r, cx, cy, d, d);
            Ctr(shadow.rectTransform, new Vector2(0, -d * .42f), d * 1.1f, d * .38f);
            Ctr(bas.rectTransform, Vector2.zero, d, d);
            Ctr(pulse.rectTransform, Vector2.zero, d * 1.7f, d * 1.7f);
            Ctr(rim.rectTransform, Vector2.zero, d * 1.02f, d * 1.02f);
            Ctr(hi.rectTransform, new Vector2(-d * .17f, d * .22f), d * .52f, d * .32f); hi.rectTransform.localRotation = Quaternion.Euler(0, 0, 28);
            Ctr(glint.rectTransform, new Vector2(-d * .27f, d * .29f), d * .2f, d * .2f);
            Ctr(swirl.rectTransform, Vector2.zero, d * .95f, d * .95f); Ctr(swirl2.rectTransform, Vector2.zero, d * .8f, d * .8f);
            float tg = total > 0 ? Mathf.Clamp01(ether / (float)total) : 0;
            if (level < 0) level = tg;
            if (lastEther != int.MinValue && ether != lastEther) { slosh = Mathf.Min(1, slosh + .6f + .1f * Mathf.Abs(ether - lastEther)); flash = 1; }
            lastEther = ether; target = tg;
            swirl.color = new Color(.55f, .9f, 1f, ether > 0 ? .4f : .15f);
            Draw();
        }

        // 시간: 액체 높이는 목표로 미끄러지고, 출렁임은 줄어든다
        public void Step(float dt)
        {
            t += dt;
            if (level < 0) return;
            level = Mathf.MoveTowards(level, target, dt * 1.2f) ;
            slosh = Mathf.Max(0, slosh - dt * .9f);
            flash = Mathf.Max(0, flash - dt * 2.2f);
            Draw();
        }

        void Draw()
        {
            float d = D; if (d <= 0) return;
            // 액체: 질감 위쪽 1/4에 물결 줄 — 물결 줄이 높이(level)에 오도록 내린다. 빈 구슬은 바닥에 얇게
            float lv = Mathf.Lerp(.04f, .96f, level);
            float tilt = Mathf.Sin(t * 7.5f) * 9 * slosh;
            var lr = liquid.rectTransform; Ctr(lr, Vector2.zero, d * 1.6f, d * 1.6f);
            float surfY = -d / 2 + d * lv;                 // 구슬 가운데 기준 수면 높이
            lr.anchoredPosition = new Vector2(0, surfY - d * 1.6f * (.75f - .5f) + Mathf.Sin(t * 5.3f) * d * .03f * slosh);
            lr.localRotation = Quaternion.Euler(0, 0, tilt);
            liquid.uvRect = new Rect(t * (.08f + .5f * slosh), 0, 1, 1);
            liquid.color = new Color(1, 1, 1, level > 0 ? .9f : .35f);
            swirl.rectTransform.localRotation = Quaternion.Euler(0, 0, -t * 26);
            swirl2.rectTransform.localRotation = Quaternion.Euler(0, 0, t * 41 + 60);
            pulse.color = new Color(.6f, .95f, 1, .55f * flash);
            float tw = .75f + .25f * Mathf.Sin(t * 2.3f);
            glint.color = new Color(1, 1, 1, .85f * tw);
            glint.rectTransform.localRotation = Quaternion.Euler(0, 0, t * 20);
        }

        // ── 질감 ──
        static Sprite BaseS { get { if (baseS == null) baseS = Sprite.Create(BaseT, new Rect(0, 0, 128, 128), new Vector2(.5f, .5f)); return baseS; } }

        static Texture2D New(int n, string name, TextureWrapMode wrap = TextureWrapMode.Clamp) { return new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = wrap, filterMode = FilterMode.Bilinear, name = name }; }

        static Texture2D BaseT
        {
            get
            {
                if (baseT != null) return baseT;
                const int N = 128; var tx = New(N, "OrbBase"); var px = new Color32[N * N];
                Color deep = new Color(.02f, .05f, .16f), mid = new Color(.1f, .3f, .62f), lit = new Color(.35f, .7f, 1f);
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                        float a = Mathf.Clamp01((1 - r) * N * .5f);
                        float l = Mathf.Clamp01(1 - new Vector2(u + .35f, v - .4f).magnitude / 1.5f);
                        var c = Color.Lerp(deep, Color.Lerp(mid, lit, l * l), l);
                        c *= 1 - .55f * Mathf.Pow(r, 4);
                        // 아래쪽 안으로 되비침(유리 밑에 고이는 빛)
                        c += new Color(.1f, .35f, .55f) * Mathf.Clamp01(1 - new Vector2(u * 1.2f, v + .78f).magnitude / .45f) * .7f;
                        c.a = a; px[y * N + x] = c;
                    }
                tx.SetPixels32(px); tx.Apply(false, true); return baseT = tx;
            }
        }

        static Texture2D LiquidT
        {
            get
            {
                if (liquidT != null) return liquidT;
                const int N = 128; var tx = New(N, "OrbLiquid", TextureWrapMode.Repeat); tx.wrapModeV = TextureWrapMode.Clamp; var px = new Color32[N * N];
                for (int x = 0; x < N; x++)
                {
                    float fx = x / (float)N * Mathf.PI * 2;
                    float h = .75f + .035f * Mathf.Sin(fx * 2) + .015f * Mathf.Sin(fx * 5 + 1);   // 수면(텍스처 아래 0 → 위 1)
                    for (int y = 0; y < N; y++)
                    {
                        float fy = (y + .5f) / N, dd = h - fy;
                        Color c;
                        if (dd < 0) c = new Color(0, 0, 0, 0);
                        else
                        {
                            float depth = Mathf.Clamp01(dd / .7f);
                            c = Color.Lerp(new Color(.3f, .78f, 1f, .92f), new Color(.03f, .16f, .5f, .92f), Mathf.Pow(depth, .6f));
                            float foam = Mathf.Exp(-dd * dd / (.012f * .012f));
                            c = Color.Lerp(c, new Color(.85f, 1, 1, 1), foam * .8f);
                            c.a *= Mathf.Clamp01(dd * N * .6f);
                        }
                        px[y * N + x] = c;
                    }
                }
                tx.SetPixels32(px); tx.Apply(false, true); return liquidT = tx;
            }
        }

        static Texture2D SwirlT
        {
            get
            {
                if (swirlT != null) return swirlT;
                const int N = 128; var tx = New(N, "OrbSwirl"); var px = new Color32[N * N];
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
                        float arm = Mathf.Pow(.5f + .5f * Mathf.Sin(3 * ang + r * 9), 5);
                        float a = arm * Mathf.Clamp01((1 - r) * 4) * Mathf.Clamp01(r * 3) * .9f;
                        px[y * N + x] = new Color(1, 1, 1, a);
                    }
                tx.SetPixels32(px); tx.Apply(false, true); return swirlT = tx;
            }
        }

        static Texture2D HiT
        {
            get
            {
                if (hiT != null) return hiT;
                const int N = 64; var tx = New(N, "OrbHi"); var px = new Color32[N * N];
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                        float a = Mathf.Clamp01(1 - r) ; a = a * a * (3 - 2 * a) * Mathf.Clamp01(.6f + v * .6f);
                        px[y * N + x] = new Color(1, 1, 1, a);
                    }
                tx.SetPixels32(px); tx.Apply(false, true); return hiT = tx;
            }
        }

        static Texture2D RimT
        {
            get
            {
                if (rimT != null) return rimT;
                const int N = 128; var tx = New(N, "OrbRim"); var px = new Color32[N * N];
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                        float d = (r - .94f) / .05f; float a = Mathf.Exp(-d * d) * (.55f + .45f * Mathf.Clamp01(-v * .8f + .4f));
                        a += Mathf.Exp(-((r - .8f) / .18f) * ((r - .8f) / .18f)) * .12f;
                        px[y * N + x] = new Color(1, 1, 1, Mathf.Clamp01(a) * (r < 1.02f ? 1 : 0));
                    }
                tx.SetPixels32(px); tx.Apply(false, true); return rimT = tx;
            }
        }
    }

    // 플레이 중 구슬을 움직인다(편집기 · 시험에선 Step을 직접)
    public sealed class OrbDriver : MonoBehaviour
    {
        public EtherOrb Orb;
        void Update() { if (Orb != null) Orb.Step(Time.unscaledDeltaTime); }
    }
}
