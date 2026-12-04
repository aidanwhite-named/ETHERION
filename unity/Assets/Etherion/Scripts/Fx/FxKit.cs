using System.Collections.Generic;
using UnityEngine;

namespace Etherion.Client
{
    // 4단계 Task 1: 연출 도구 상자 — 판 위 층 하나에 질감 · 섞기별 FxBatch를 두고 빛 · 고리 · 터짐 · 불티 줄 · 파편 · 연기를 내보낸다.
    //   좌표는 판 왼쪽 위 기준(y 아래). 입자 수는 연출 단계(FxTier)를 따르고, 끔이면 아무것도 만들지 않는다.
    //   시간은 Tick을 부르는 쪽이 쥔다. HitStop(s): 그동안 Frozen이 참 — 재생 쪽이 걸음 시계를 멈춘다(입자는 계속 산다).
    public sealed class FxKit
    {
        readonly RectTransform under, over;
        readonly Dictionary<long, FxBatch> batches = new Dictionary<long, FxBatch>();
        public FxLevel? Level;                  // null = FxTier.Current
        public float Stop { get; private set; }

        // underParent: 카드 밑(바닥 고리 · 그림자), overParent: 카드 위(빛 · 불티). 하나만 주면 같은 곳에 둘 다
        public FxKit(RectTransform underParent, RectTransform overParent = null)
        {
            under = Gfx.Fill(Gfx.Node(underParent, "FxUnder"));
            over = Gfx.Fill(Gfx.Node(overParent ?? underParent, "FxOver"));
        }

        public RectTransform Over { get { return over; } }
        public RectTransform Under { get { return under; } }
        public FxLevel Lv { get { return Level ?? FxTier.Current; } }
        public bool On { get { return Lv != FxLevel.Off; } }
        public bool Rich { get { return Lv == FxLevel.Rich; } }
        public int N(int n) { return FxTier.Count(n, Lv); }

        public int Live { get { int s = 0; foreach (var b in batches.Values) if (b != null) s += b.Count; return s; } }

        public void HitStop(float s) { if (On) Stop = Mathf.Max(Stop, s); }

        // 재생 쪽: 이번 프레임이 멈춤 안이면 참(남은 dt를 0으로)
        public bool Frozen(ref float dt)
        {
            if (Stop <= 0) return false;
            float used = Mathf.Min(Stop, dt);
            Stop -= used; dt -= used;
            return dt <= 0;
        }

        public void Tick(float dt) { foreach (var b in batches.Values) if (b != null) b.Step(dt); TickPieces(dt); }

        public void Clear() { Stop = 0; foreach (var b in batches.Values) if (b != null) b.Clear(); foreach (var p in pieces) if (p.img != null) Kill(p.img.gameObject); pieces.Clear(); }

        // ── 그림 조각(부서짐): 그림 질감의 한 부분을 들고 날아가는 사각 ──
        //   지연(delay) 동안은 제자리에 가만히 보인다(아직 깨지지 않은 카드), 그 뒤 vel로 날고 돌며 사라진다.
        sealed class Bit { public UnityEngine.UI.RawImage img; public Vector2 pos, vel, size; public float rot, spin, age, life, grav; public Color tint; }
        readonly List<Bit> pieces = new List<Bit>();
        public int Pieces { get { return pieces.Count; } }

        static void Kill(GameObject g) { if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g); }

        public void Piece(Texture tex, Rect uv, Vector2 center, Vector2 size, Vector2 vel, float spin, float life, float delay, Color tint, float grav = 1100)
        {
            if (!On) return;
            var go = new GameObject("Piece", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.RawImage));
            go.transform.SetParent(over, false);
            go.transform.SetAsFirstSibling();
            var ri = go.GetComponent<UnityEngine.UI.RawImage>();
            ri.texture = tex; ri.uvRect = uv; ri.color = tint; ri.raycastTarget = false;
            var r = ri.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f); r.sizeDelta = size;
            r.anchoredPosition = new Vector2(center.x, -center.y);
            pieces.Add(new Bit { img = ri, pos = center, vel = vel, size = size, spin = spin, age = -delay, life = life, grav = grav, tint = tint });
        }

        void TickPieces(float dt)
        {
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var p = pieces[i];
                p.age += dt;
                if (p.img == null || p.age >= p.life) { if (p.img != null) Kill(p.img.gameObject); pieces.RemoveAt(i); continue; }
                if (p.age > 0)
                {
                    float d = Mathf.Min(dt, p.age);
                    p.vel.y += p.grav * d; p.vel *= Mathf.Max(0, 1 - .6f * d);
                    p.pos += p.vel * d; p.rot += p.spin * d;
                    float k = p.age / p.life;
                    var c = p.tint; c.a *= 1 - k * k; p.img.color = c;
                    p.img.rectTransform.localScale = Vector3.one * (1 - .35f * k);
                }
                var r = p.img.rectTransform;
                r.anchoredPosition = new Vector2(p.pos.x, -p.pos.y);
                r.localRotation = Quaternion.Euler(0, 0, -p.rot);
            }
        }

        // 층: ground = 카드 밑, 아니면 카드 위. 위층은 보통 섞기를 먼저(아래), 가산을 나중(위)에 만든다
        FxBatch Batch(FxShape s, bool add, bool ground)
        {
            long k = ((long)s * 2 + (add ? 1 : 0)) * 2 + (ground ? 1 : 0);
            FxBatch b;
            if (batches.TryGetValue(k, out b) && b != null) return b;
            var parent = ground ? under : over;
            b = FxBatch.Create(parent, "Fx_" + s + (add ? "+" : "") + (ground ? "_g" : ""), FxTex.Get(s), add);
            if (!add) b.transform.SetAsFirstSibling();
            batches[k] = b;
            return b;
        }

        public bool Ground;   // 참이면 이어지는 내보내기를 카드 밑 층에(using 대신: k.Ground = true; …; k.Ground = false;)

        public void Emit(FxShape s, bool add, FxP p) { if (On) Batch(s, add, Ground).Add(p); }

        static Color A(Color c, float a) { c.a = a; return c; }
        static Vector2 Dir(float deg) { float r = deg * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(r), Mathf.Sin(r)); }
        static float R(float a, float b) { return Random.Range(a, b); }

        // ── 한 개짜리 ──
        public void Glow(Vector2 at, Color c, float size0, float size1, float life, float delay = 0, FxShape shape = FxShape.Glow, bool add = true)
        {
            Emit(shape, add, new FxP { pos = at, age = -delay, life = life, size0 = size0, size1 = size1, aspect = 1, c0 = c, c1 = c });
        }

        // aspect > 1 = 가로로 납작한 고리(바닥에 깔린 고리)
        public void Ring(Vector2 at, Color c, float r0, float r1, float life, float delay = 0, FxShape shape = FxShape.Ring, float spin = 0, float rot = 0, float aspect = 1, float fadeIn = 0)
        {
            Emit(shape, true, new FxP { pos = at, age = -delay, life = life, size0 = r0 * 2 / aspect, size1 = r1 * 2 / aspect, aspect = aspect, c0 = c, c1 = A(c, 0), spin = spin, rot = rot, fadeIn = fadeIn });
        }

        // 길게 누운 빛(베기 · 사선 · 탄 줄기): 길이 len, 굵기 thick, 각도 deg(판 좌표, y 아래로 +)
        public void Streak(Vector2 at, Color c, float len, float thick, float deg, float life, float delay = 0, FxShape shape = FxShape.Spark, float grow = 1.1f)
        {
            Emit(shape, true, new FxP { pos = at, age = -delay, life = life, size0 = thick, size1 = thick * grow, aspect = len / Mathf.Max(1, thick), rot = deg, c0 = c, c1 = c });
        }

        // ── 여러 개 ──
        // 둥근 불티 터짐: dir(각도) 둘레 spread도 안으로 speed 근처
        public void Burst(Vector2 at, Color c, int n, float speed, float life, float size, float delay = 0, float grav = 0, float dirDeg = 0, float spread = 360, FxShape shape = FxShape.Ember, bool add = true, float drag = 2.2f, Color? end = null)
        {
            int k = N(n);
            for (int i = 0; i < k; i++)
            {
                var v = Dir(dirDeg + R(-spread / 2, spread / 2)) * speed * R(.35f, 1.1f);
                float s = size * R(.55f, 1.25f);
                Emit(shape, add, new FxP
                {
                    pos = at + Random.insideUnitCircle * size * .3f, vel = v, age = -delay - R(0, .04f), life = life * R(.6f, 1.15f),
                    size0 = s, size1 = s * .35f, aspect = 1, drag = drag, grav = grav, c0 = c, c1 = end ?? A(c, 0), rot = R(0, 360), spin = R(-200, 200),
                });
            }
        }

        // 불꽃 줄기: 속도 방향으로 누운 가는 빛
        public void Sparks(Vector2 at, Color c, int n, float speed, float life, float len, float delay = 0, float dirDeg = 0, float spread = 360, float grav = 0)
        {
            int k = N(n);
            for (int i = 0; i < k; i++)
            {
                var v = Dir(dirDeg + R(-spread / 2, spread / 2)) * speed * R(.45f, 1.15f);
                float th = len * R(.12f, .2f);
                Emit(FxShape.Spark, true, new FxP
                {
                    pos = at, vel = v, age = -delay - R(0, .03f), life = life * R(.55f, 1.1f), size0 = th, size1 = th * .5f,
                    aspect = len / th * R(.7f, 1.3f), drag = 3.5f, grav = grav, c0 = Color.Lerp(c, Color.white, .45f), c1 = A(c, 0), align = true,
                });
            }
        }

        // 어두운 파편 · 조각(보통 섞기, 무게)
        public void Debris(Vector2 at, Color c, int n, float speed, float life, float size, float delay = 0, float dirDeg = -90, float spread = 200, float grav = 900)
        {
            int k = N(n);
            for (int i = 0; i < k; i++)
            {
                var v = Dir(dirDeg + R(-spread / 2, spread / 2)) * speed * R(.4f, 1.1f);
                float s = size * R(.5f, 1.3f);
                Emit(FxShape.Shard, false, new FxP
                {
                    pos = at + Random.insideUnitCircle * size, vel = v, age = -delay, life = life * R(.7f, 1.2f), size0 = s, size1 = s * .8f, aspect = R(.5f, .9f),
                    drag = .6f, grav = grav, c0 = c, c1 = A(c, 0), rot = R(0, 360), spin = R(-540, 540),
                });
            }
        }

        // 연기 · 먼지(보통 섞기, 천천히 퍼짐)
        public void Smoke(Vector2 at, Color c, int n, float radius, float life, float size, float delay = 0, float rise = -30)
        {
            int k = N(n);
            for (int i = 0; i < k; i++)
            {
                var off = Random.insideUnitCircle * radius;
                Emit(FxShape.Smoke, false, new FxP
                {
                    pos = at + off, vel = off.normalized * R(10, 40) + new Vector2(0, rise), age = -delay - R(0, .08f), life = life * R(.7f, 1.2f),
                    size0 = size * R(.6f, .9f), size1 = size * R(1.4f, 2.0f), aspect = 1, drag = .8f, c0 = c, c1 = A(c, 0), rot = R(0, 360), spin = R(-40, 40), fadeIn = .15f,
                });
            }
        }

        // 빨려 드는 입자: 둘레 radius에서 at으로 모인다(마법 공개 · 소환)
        public void Suck(Vector2 at, Color c, int n, float radius, float life, float size, float delay = 0)
        {
            int k = N(n);
            for (int i = 0; i < k; i++)
            {
                var d = Dir(R(0, 360));
                float rr = radius * R(.8f, 1.2f);
                Emit(FxShape.Ember, true, new FxP
                {
                    pos = at + d * rr, vel = -d * rr / life * 1.2f, age = -delay - R(0, life * .3f), life = life, size0 = size * .6f, size1 = size * 1.2f, aspect = 1,
                    c0 = A(c, 0), c1 = Color.Lerp(c, Color.white, .5f), fadeIn = .3f,
                });
            }
        }
    }
}
