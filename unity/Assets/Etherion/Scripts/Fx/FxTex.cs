using System.Collections.Generic;
using UnityEngine;

namespace Etherion.Client
{
    // 4단계 Task 1: 연출 질감 — 코드로 그린다(흰색 + 알파, 색은 입자 색으로 곱한다). 그림 AI · 에셋 팩 질감으로 바꿀 때 여기만 고친다.
    public enum FxShape { Glow, Core, Spark, Ring, RuneRing, Hex, Smoke, Shard, Star, Slash, Ember }

    public static class FxTex
    {
        const int N = 128;
        static readonly Dictionary<FxShape, Texture2D> cache = new Dictionary<FxShape, Texture2D>();
        static Material add;

        public static Material Additive
        {
            get
            {
                if (add == null)
                {
                    var sh = Resources.Load<Shader>("Shaders/UIAdditive");
                    add = new Material(sh != null ? sh : Shader.Find("UI/Default")) { name = "FxAdditive" };
                }
                return add;
            }
        }

        public static Texture2D Get(FxShape s)
        {
            Texture2D t;
            if (cache.TryGetValue(s, out t) && t != null) return t;
            t = Make(s);
            cache[s] = t;
            return t;
        }

        static Texture2D Make(FxShape s)
        {
            int w = N, h = s == FxShape.Spark || s == FxShape.Slash ? N / 4 : N;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "fx_" + s };
            var px = new Color32[w * h];
            var rnd = new System.Random(7 + (int)s);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + .5f) / w * 2 - 1, v = (y + .5f) / h * 2 - 1;   // −1..1
                    float a = Alpha(s, u, v, rnd);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255), 0, 255);
                    px[y * w + x] = new Color32(255, 255, 255, b);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        static float Ring(float r, float at, float width) { float d = Mathf.Abs(r - at) / width; return Mathf.Clamp01(1 - d * d); }

        static float Alpha(FxShape s, float u, float v, System.Random rnd)
        {
            float r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Atan2(v, u);
            switch (s)
            {
                case FxShape.Glow: { float k = Mathf.Clamp01(1 - r); return k * k * k; }
                case FxShape.Core: { float k = Mathf.Clamp01(1 - r); return Mathf.Clamp01(k * k * 1.6f + (r < .25f ? .6f : 0) * (1 - r * 4)); }
                case FxShape.Ember: { float k = Mathf.Clamp01(1 - r); return Mathf.Clamp01(Mathf.Pow(k, 1.6f) * 1.4f); }
                case FxShape.Spark: { float k = Mathf.Clamp01(1 - Mathf.Abs(v)); float l = Mathf.Clamp01(1 - Mathf.Abs(u)); return Mathf.Pow(k, 2.5f) * Mathf.Pow(l, .7f) * (u > 0 ? 1 : .6f + .4f * (1 + u)); }
                case FxShape.Slash:
                    {
                        // 초승달 베기: 가운데가 두껍고 끝이 가늘다, 앞쪽(오른쪽)이 밝다
                        float c = v - .7f * (u * u - .35f); float th = .08f + .5f * (1 - u * u);
                        float k = Mathf.Clamp01(1 - Mathf.Abs(c) / th);
                        return Mathf.Clamp01(Mathf.Pow(k, 1.5f) * (.55f + .45f * (u + 1) / 2) * Mathf.Clamp01((1 - Mathf.Abs(u)) * 6));
                    }
                case FxShape.Ring: return Mathf.Clamp01((1 - r) * 10) * Mathf.Clamp01(Ring(r, .82f, .06f) + .3f * Ring(r, .82f, .16f));
                case FxShape.RuneRing:
                    {
                        float a = Ring(r, .93f, .035f) * .9f + Ring(r, .80f, .02f);
                        float dash = Mathf.Sin(ang * 24) > 0 ? 1 : 0;
                        a += Ring(r, .68f, .025f) * dash;
                        float tick = Mathf.Abs(Mathf.Sin(ang * 6)) > .985f ? 1 : 0;
                        a += tick * (r > .70f && r < .93f ? 1 : 0);
                        // 열두 점
                        for (int i = 0; i < 12; i++)
                        {
                            float ta = i * Mathf.PI / 6, px = Mathf.Cos(ta) * .865f, py = Mathf.Sin(ta) * .865f;
                            float d = Mathf.Sqrt((u - px) * (u - px) + (v - py) * (v - py));
                            a += Mathf.Clamp01(1 - d / .035f);
                        }
                        // 안쪽 마름모
                        float dm = Mathf.Abs(u) + Mathf.Abs(v);
                        a += Ring(dm, .5f, .02f) * .8f;
                        return Mathf.Clamp01(a);
                    }
                case FxShape.Hex:
                    {
                        float hx = Mathf.Max(Mathf.Abs(u) * .866f + Mathf.Abs(v) * .5f, Mathf.Abs(v));
                        return Mathf.Clamp01(Ring(hx, .82f, .06f) + Mathf.Clamp01(.82f - hx) * .28f);
                    }
                case FxShape.Smoke:
                    {
                        float n = 0, amp = 1, f = 3; for (int o = 0; o < 4; o++) { n += amp * Mathf.PerlinNoise(u * f + 13.1f * o + 5, v * f + 7.7f * o + 3); amp *= .5f; f *= 2; }
                        float k = Mathf.Clamp01(1 - r); return Mathf.Clamp01(k * k * (n * 1.1f - .15f));
                    }
                case FxShape.Shard:
                    {
                        // 뾰족한 삼각 조각
                        float y = (v + 1) / 2; float half = (1 - y) * .9f;
                        return Mathf.Abs(u) < half && y > .02f ? 1 : 0;
                    }
                case FxShape.Star:
                    {
                        float k = Mathf.Clamp01(1 - Mathf.Abs(u) * 8) * Mathf.Clamp01(1 - Mathf.Abs(v)) + Mathf.Clamp01(1 - Mathf.Abs(v) * 8) * Mathf.Clamp01(1 - Mathf.Abs(u));
                        float g = Mathf.Clamp01(1 - r); return Mathf.Clamp01(k * k + g * g * g * .8f);
                    }
            }
            return 0;
        }
    }
}
