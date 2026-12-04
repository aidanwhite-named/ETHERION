using UnityEngine;

namespace Etherion.Client
{
    // 4단계 Task 4: 공격 · 방어 연출 조각(js/impact.js · abilfx.js를 더 화려하게). 좌표는 판 왼쪽 위 기준, dir = 친 방향(단위 벡터).
    //   세기: amount = 피해량, rank = 친 카드 등급(GradeFx.Rank), big = 쓰러뜨림 · 생명 타격 · 센 피해.
    public static class AttackFx
    {
        public static readonly Color Spark = new Color32(0xff, 0xf2, 0xc8, 0xff), DarkBit = new Color32(0x2a, 0x21, 0x1c, 0xff);
        static Color A(Color c, float a) { c.a = a; return c; }
        static float Deg(Vector2 d) { return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; }

        // 맞는 순간: 흰 번쩍 + 원소색 번짐 · 흰 고리 + 원소 고리 · 친 방향 불꽃 줄기 · 둥근 불티 · (센 타격) 어두운 파편
        public static void Impact(FxKit k, Vector2 at, Vector2 dir, float size, int amount, float rank, Color ec, bool big, float delay)
        {
            if (k == null || !k.On) return;
            float p = Mathf.Clamp01(amount / 8f), g = Mathf.Clamp01((rank - 1) / 5f);
            float deg = Deg(dir);
            k.Glow(at, A(Color.white, .95f), size * .5f, size * (1.3f + .6f * p), .22f, delay, FxShape.Core);
            k.Glow(at, A(ec, .75f), size * .7f, size * (2.0f + 1f * p), .4f, delay);
            k.Ring(at, A(Color.white, .95f), size * .2f, size * (1.0f + .45f * p), .3f, delay);
            k.Ring(at, A(ec, .85f), size * .25f, size * (1.4f + .6f * p + .25f * g), .45f, delay + .03f);
            k.Sparks(at, Color.Lerp(ec, Color.white, .25f), 18 + amount * 3 + (int)(g * 10), 1300 + 400 * p, .36f, 54 + 22 * p, delay, deg, 85);
            k.Sparks(at, Color.white, 6 + amount, 900, .22f, 34, delay, deg + 180, 120);
            k.Burst(at, Spark, 14 + amount * 2 + (int)(g * 8), 620, .6f, 8, delay, 300, deg, 150);
            if (big)
            {
                k.Debris(at, DarkBit, 10 + amount, 700, .9f, 8, delay, deg - 30, 160);
                k.Ring(at, A(Color.Lerp(ec, Color.white, .5f), .5f), size * .5f, size * 2.2f, .5f, delay + .02f);
            }
        }

        // 베기 호: 대상 위를 친 방향과 엇갈리게 가르는 초승달(등급이 높으면 두 번 · 금빛)
        public static void Slash(FxKit k, Vector2 at, Vector2 dir, float size, float rank, Color tint, float delay)
        {
            if (k == null || !k.On) return;
            float deg = Deg(dir) + (dir.x >= 0 ? -55 : 55);
            k.Streak(at, A(Color.white, .95f), size * 1.7f, size * .55f, deg, .22f, delay, FxShape.Slash, 1.25f);
            k.Streak(at, A(tint, .7f), size * 1.9f, size * .75f, deg, .3f, delay, FxShape.Slash, 1.3f);
            if (rank >= 4) k.Streak(at, A(Theme.GoldHi, .85f), size * 1.6f, size * .5f, deg + 70, .26f, delay + .07f, FxShape.Slash, 1.25f);
        }

        // 돌진 잔상: 지나는 길에 남는 빛 줄
        public static void Trail(FxKit k, Vector2 from, Vector2 to, float width, Color tint, float delay, float life)
        {
            if (k == null || !k.On) return;
            var d = to - from;
            k.Streak((from + to) / 2, A(tint, .45f), d.magnitude, width, Deg(d), life, delay, FxShape.Spark, 1f);
            k.Streak((from + to) / 2, A(Color.white, .35f), d.magnitude * .9f, width * .35f, Deg(d), life * .8f, delay, FxShape.Spark, 1f);
        }

        // 사격: 총구 불꽃 + 탄 줄기
        public static void Shot(FxKit k, Vector2 from, Vector2 to, Color ec, float delay)
        {
            if (k == null || !k.On) return;
            var d = (to - from); var n = d.normalized; float deg = Deg(d);
            var muzzle = from + n * 40;
            k.Glow(muzzle, A(Theme.FxSpark, .95f), 20, 70, .12f, delay, FxShape.Star);
            k.Sparks(muzzle, Theme.FxSpark, 8, 700, .18f, 26, delay, deg, 40);
            k.Smoke(muzzle, new Color(.4f, .38f, .36f, .45f), 4, 10, .7f, 30, delay + .03f, -20);
            k.Streak((muzzle + to) / 2, A(Color.Lerp(ec, Color.white, .6f), .95f), (to - muzzle).magnitude, 7, deg, .12f, delay + .02f, FxShape.Spark, .5f);
        }

        // 방어가 피해를 일부 막음(dg): 하늘빛 육각 방패가 서고 불꽃이 튕겨 나간다
        public static void Guard(FxKit k, Vector2 at, Vector2 dir, float size, float delay)
        {
            if (k == null || !k.On) return;
            k.Ring(at, A(Theme.FxShield, .9f), size * .5f, size * .62f, .45f, delay, FxShape.Hex, 0, 0, 1, .1f);
            k.Glow(at, A(Theme.FxShield, .5f), size * .5f, size * 1.2f, .35f, delay);
            k.Sparks(at - dir * size * .3f, Color.white, 10, 800, .3f, 30, delay, Deg(-dir), 120);
        }

        // 반격: 금빛 사선이 −14°로 베고 지나간다
        public static void Counter(FxKit k, Vector2 at, float size, float delay)
        {
            if (k == null || !k.On) return;
            k.Streak(at, A(Theme.GoldHi, .95f), size * 2.2f, size * .4f, -14, .3f, delay, FxShape.Slash, 1.2f);
            k.Streak(at, A(new Color32(0xf2, 0xc6, 0x6a, 0xff), .6f), size * 2.6f, size * .7f, -14, .38f, delay, FxShape.Spark, 1.1f);
            k.Burst(at, Theme.GoldHi, 14, 500, .5f, 6, delay, 200, -14, 90);
        }

        // 생명 타격: 심장석에 붉은 균열 빛 · 핏빛 불티
        public static void Life(FxKit k, Vector2 at, float size, int amount, float delay)
        {
            if (k == null || !k.On) return;
            var b = Theme.FxBlood;
            k.Glow(at, A(b, .85f), size * .5f, size * (2f + amount * .12f), .5f, delay);
            k.Ring(at, A(new Color(1, .5f, .45f, 1), .85f), size * .3f, size * (1.6f + amount * .08f), .45f, delay);
            for (int i = 0; i < 5; i++) k.Streak(at, A(new Color(1, .75f, .7f, 1), .9f), size * Random.Range(.6f, 1.1f), 4, Random.Range(0, 360), .25f, delay, FxShape.Spark, .7f);
            k.Burst(at, b, 18 + amount * 2, 600, .8f, 8, delay, 700, -90, 300);
        }

        // [연쇄]: 쓰러진 유닛에서 다음 유닛으로 튀는 갈지자 번개
        public static void Chain(FxKit k, Vector2 from, Vector2 to, Color ec, float delay)
        {
            if (k == null || !k.On) return;
            var pts = new Vector2[7];
            var n = (to - from); var perp = new Vector2(-n.y, n.x).normalized;
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / (float)(pts.Length - 1);
                float arc = -Mathf.Sin(t * Mathf.PI) * n.magnitude * .25f;
                pts[i] = Vector2.Lerp(from, to, t) + new Vector2(0, arc) + (i > 0 && i < pts.Length - 1 ? perp * Random.Range(-22f, 22f) : Vector2.zero);
            }
            var c = Color.Lerp(ec, Color.white, .4f);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = pts[i]; var b = pts[i + 1]; var d = b - a;
                k.Streak((a + b) / 2, A(Color.white, .95f), d.magnitude * 1.1f, 6, Deg(d), .25f, delay + i * .015f, FxShape.Spark, .8f);
                k.Streak((a + b) / 2, A(c, .7f), d.magnitude * 1.15f, 18, Deg(d), .3f, delay + i * .015f, FxShape.Spark, 1f);
            }
            k.Glow(to, A(c, .9f), 30, 120, .3f, delay + .1f, FxShape.Core);
        }

        // [꿰뚫기]: 앞 유닛에서 뒤 유닛까지 늘어나는 빛의 창
        public static void Pierce(FxKit k, Vector2 from, Vector2 to, Color ec, float delay)
        {
            if (k == null || !k.On) return;
            var d = to - from;
            k.Streak((from + to) / 2, A(Color.white, .95f), d.magnitude, 10, Deg(d), .3f, delay, FxShape.Spark, .6f);
            k.Streak((from + to) / 2, A(ec, .7f), d.magnitude * 1.05f, 30, Deg(d), .4f, delay, FxShape.Spark, .8f);
            for (int i = 1; i <= 3; i++) k.Ring(Vector2.Lerp(from, to, i / 4f), A(ec, .6f), 6, 40, .3f, delay + i * .03f);
        }
    }
}
