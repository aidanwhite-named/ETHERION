using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 4단계 Task 1: UI 메시 파티클 하나(질감 하나 · 섞기 하나 = 그리기 한 번). 좌표는 판 왼쪽 위 기준(y 아래로).
    public struct FxP
    {
        public Vector2 pos, vel;
        public float age, life;            // age < 0 = 아직 기다림(지연)
        public float size0, size1;         // 크기(px) 처음 → 끝(EaseOut)
        public float aspect;               // 가로/세로(불티 줄은 > 1, 속도 방향으로 눕힘)
        public float rot, spin;            // 도(°) · 도/초
        public float drag, grav;           // 1/초 · px/초²
        public Color c0, c1;               // 색 처음 → 끝(알파 포함)
        public float fadeIn;               // 앞쪽 몇 %에서 떠오름(0 = 바로)
        public bool align;                 // 속도 방향으로 돌림
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FxBatch : MaskableGraphic
    {
        readonly List<FxP> ps = new List<FxP>(64);
        Texture tex;
        public int Count { get { return ps.Count; } }
        public override Texture mainTexture { get { return tex != null ? tex : s_WhiteTexture; } }

        public static FxBatch Create(Transform parent, string name, Texture t, bool additive)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(FxBatch));
            go.transform.SetParent(parent, false);
            var b = go.GetComponent<FxBatch>();
            var r = b.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.pivot = new Vector2(0, 1);
            b.tex = t; b.raycastTarget = false;
            if (additive) b.material = FxTex.Additive;
            return b;
        }

        public void Add(FxP p) { ps.Add(p); SetVerticesDirty(); }
        public void Clear() { if (ps.Count == 0) return; ps.Clear(); SetVerticesDirty(); }

        public void Step(float dt)
        {
            if (ps.Count == 0) return;
            for (int i = ps.Count - 1; i >= 0; i--)
            {
                var p = ps[i];
                p.age += dt;
                if (p.age >= p.life) { ps.RemoveAt(i); continue; }
                if (p.age > 0)
                {
                    float d = Mathf.Min(dt, p.age);
                    p.vel.y += p.grav * d;
                    if (p.drag > 0) p.vel *= Mathf.Max(0, 1 - p.drag * d);
                    p.pos += p.vel * d;
                    p.rot += p.spin * d;
                }
                ps[i] = p;
            }
            SetVerticesDirty();
        }

        // 시험 · 그리기 공용: 살아 있는 입자를 사각형 넷으로
        public void Fill(VertexHelper vh)
        {
            vh.Clear();
            int n = 0;
            for (int i = 0; i < ps.Count; i++)
            {
                var p = ps[i];
                if (p.age < 0) continue;
                float t = Mathf.Clamp01(p.age / p.life);
                float e = 1 - (1 - t) * (1 - t);
                float size = Mathf.Lerp(p.size0, p.size1, e);
                var c = Color.Lerp(p.c0, p.c1, t);
                float a = (p.fadeIn > 0 ? Mathf.Clamp01(t / p.fadeIn) : 1) * (1 - t * t);
                c.a *= a;
                if (c.a <= .002f || size <= .01f) continue;
                float hw = size * Mathf.Max(.05f, p.aspect) / 2, hh = size / 2;
                float ang = p.align && p.vel.sqrMagnitude > 1 ? Mathf.Atan2(p.vel.y, p.vel.x) * Mathf.Rad2Deg : p.rot;
                float rad = -ang * Mathf.Deg2Rad;   // 판 좌표는 y 아래 → 화면 좌표로 뒤집음
                float cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
                var ctr = new Vector2(p.pos.x, -p.pos.y);
                Color32 c32 = c;
                int b = n * 4;
                Corner(vh, ctr, -hw, -hh, cs, sn, c32, new Vector2(0, 0));
                Corner(vh, ctr, -hw, hh, cs, sn, c32, new Vector2(0, 1));
                Corner(vh, ctr, hw, hh, cs, sn, c32, new Vector2(1, 1));
                Corner(vh, ctr, hw, -hh, cs, sn, c32, new Vector2(1, 0));
                vh.AddTriangle(b, b + 1, b + 2); vh.AddTriangle(b + 2, b + 3, b);
                n++;
            }
        }

        static void Corner(VertexHelper vh, Vector2 c, float x, float y, float cs, float sn, Color32 col, Vector2 uv)
        {
            vh.AddVert(new Vector3(c.x + x * cs - y * sn, c.y + x * sn + y * cs), col, uv);
        }

        protected override void OnPopulateMesh(VertexHelper vh) { Fill(vh); }
    }
}
