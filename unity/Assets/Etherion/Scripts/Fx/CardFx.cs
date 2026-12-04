using UnityEngine;

namespace Etherion.Client
{
    // 4단계 Task 2: 등급 사다리 — 등급이 높을수록 같은 연출에 겹이 하나씩 더 얹힌다(js/grades.js rank).
    //   일반 1 · 고급 2 · 레어 3 · 강화 3.5 · 에픽 4 · 유니크 5 · 스페셜 6.
    public static class GradeFx
    {
        public static float Rank(string grade)
        {
            switch (grade)
            {
                case "uncommon": return 2;
                case "rare": return 3;
                case "upgrade": return 3.5f;
                case "epic": return 4;
                case "unique": return 5;
                case "special": return 6;
                default: return 1;
            }
        }

        public static readonly Color Crimson = new Color32(0xff, 0x4d, 0x73, 0xff), Upgrade = new Color32(0x3f, 0xe0, 0xc0, 0xff);

        // 연출 색: 유니크 = 깃발 색(흰빛 반), 스페셜 = 금, 강화 = 청록, 그 밖 등급색(일반은 금)
        public static Color Tint(string grade, string group)
        {
            switch (grade)
            {
                case "unique": return Color.Lerp(Theme.Group(group), Color.white, .25f);
                case "special": return Theme.GoldHi;
                case "upgrade": return Upgrade;
                case "common": return Theme.GoldHi;
                default: return Theme.Grade(grade);
            }
        }

        // 세기 0..1(등급 1 → 0, 6 → 1)
        public static float Power(string grade) { return Mathf.Clamp01((Rank(grade) - 1) / 5f); }
    }

    // 4단계 Task 2: 카드 연출 — 올라가기(착지) · 결정화 · 소각 · 장착. 좌표는 판 왼쪽 위 기준.
    public static class CardFx
    {
        static Color A(Color c, float a) { c.a = a; return c; }

        // 착지(2.7 소환 · 2.8 착지): 빨려 드는 금 고리 → 닿는 순간 빛 · 바닥 고리 · 먼지, 등급마다 겹을 더한다.
        //   at = 닿는 때(초, 지금부터). 돌려주는 값 = 이 연출이 세게 끝나는 데 드는 시간(대략)
        public static void Land(FxKit k, Rect r, string grade, string el, string group, float at)
        {
            if (k == null || !k.On) return;
            float rank = GradeFx.Rank(grade);
            var gc = GradeFx.Tint(grade, group);
            var ec = Theme.Element(el);
            Vector2 c = r.center, foot = new Vector2(r.center.x, r.yMax - r.height * .06f);
            float w = r.width, h = r.height, big = Mathf.Max(w, h);

            // 모두: 빨려 드는 고리 · 닿는 빛 · 바닥 타원 고리 · 먼지
            k.Ring(c, A(Theme.GoldHi, .85f), big * .75f, big * .5f, .22f, Mathf.Max(0, at - .2f), FxShape.Ring, 0, 0, 1, .4f);
            k.Glow(c, A(new Color32(0xff, 0xf3, 0xc9, 0xff), .9f), w * .5f, w * 1.5f, .32f, at, FxShape.Core);
            k.Ground = true;
            k.Ring(foot, A(gc, .6f), w * .3f, w * (.75f + .1f * rank), .45f, at, FxShape.Ring, 0, 0, 2.6f);
            k.Smoke(foot, new Color(.55f, .5f, .45f, .28f), 6, w * .35f, .8f, w * .35f, at, -12);
            k.Ground = false;

            if (rank >= 2)
            {
                k.Sparks(foot + new Vector2(-w * .45f, 0), Theme.GoldHi, 5, 480, .32f, 24, at, 200, 50, 600);
                k.Sparks(foot + new Vector2(w * .45f, 0), Theme.GoldHi, 5, 480, .32f, 24, at, -20, 50, 600);
            }
            if (rank >= 3)
            {
                k.Ring(c, A(gc, .8f), w * .4f, big * 1.05f, .45f, at);
                k.Burst(c, gc, 18, 360, .9f, 9, at, -160, -90, 150, FxShape.Ember, true, 1.6f);
            }
            if (rank >= 3.5f && rank < 4)
                k.Ring(c, A(Theme.GoldHi, .7f), w * .3f, big * .85f, .4f, at + .06f);
            if (rank >= 4)
            {
                k.Ground = true;
                k.Ring(c, A(Color.Lerp(ec, Color.white, .2f), .6f), big * .66f, big * .72f, 1.3f, at - .05f, FxShape.RuneRing, 70, 0, 1, .2f);
                k.Ground = false;
                k.Streak(c + new Vector2(0, -h * .2f), A(gc, .55f), h * 2.4f, w * 1.1f, 90, .7f, at, FxShape.Spark, 1.4f);
                k.Burst(foot, gc, 22, 140, 1.4f, 7, at + .05f, -260, -90, 70, FxShape.Ember, true, .4f);
            }
            if (rank >= 5)
            {
                k.Ring(c, A(Color.Lerp(gc, Color.white, .4f), .7f), w * .5f, big * 1.6f, .5f, at, FxShape.Ring);
                k.Ground = true;
                k.Ring(c, A(rank >= 6 ? GradeFx.Crimson : Color.Lerp(gc, Color.white, .3f), .5f), big * .54f, big * .58f, 1.4f, at, FxShape.RuneRing, -45, 15, 1, .2f);
                k.Ground = false;
                k.Burst(c, Color.white, 10, 520, .5f, 26, at, 0, 0, 360, FxShape.Star, true, 3f, A(gc, 0));
                k.HitStop(.05f);
            }
            if (rank >= 6)
            {
                k.Glow(c, A(GradeFx.Crimson, .5f), w, big * 2.4f, .7f, at);
                k.Sparks(c, Theme.GoldHi, 30, 900, .45f, 46, at);
                k.Burst(new Vector2(c.x, r.y - h * .6f), Theme.GoldHi, 26, 120, 1.6f, 6, at + .1f, 240, 90, 120, FxShape.Ember, true, .3f);
                k.HitStop(.08f);
            }
        }

        // 부서짐: 금이 가며 번쩍(흰 금 줄기) → 그림이 조각나 바깥으로 튀고 떨어진다 + 원소 불티 · 등급색 파편 · 연기.
        //   at = 깨지는 때. 그 전까지 조각이 제자리에서 카드처럼 보인다. gray = 불발(빈 칸 없음) — 잿빛, 불티 없음.
        public static void Shatter(FxKit k, Rect r, Sprite art, string grade, string el, string group, float at, bool gray = false)
        {
            if (k == null || !k.On) return;
            float rank = GradeFx.Rank(grade);
            var gc = gray ? new Color(.6f, .6f, .62f, 1) : GradeFx.Tint(grade, group);
            var ec = gray ? new Color(.55f, .55f, .58f, 1) : Theme.Element(el);
            Vector2 c = r.center; float w = r.width, h = r.height;

            // 조각: 격자를 흔들어 나눈 사각들(단계가 낮으면 굵게)
            int cols = k.Lv == FxLevel.Low ? 3 : k.Lv == FxLevel.Mid ? 4 : 5, rows = Mathf.RoundToInt(cols * 1.4f);
            var tint = gray ? new Color(.55f, .55f, .58f, 1) : Color.white;
            Texture tex = art != null ? art.texture : (Texture)FxTex.Get(FxShape.Shard);
            var baseUv = new Rect(0, 0, 1, 1);
            if (art != null)
            {
                var tr = art.textureRect;
                // 카드 비율에 맞게 가운데를 잘라 쓴다(그림이 늘어나지 않게)
                float want = w / h, have = tr.width / tr.height;
                if (have > want) { float nw = tr.height * want; tr.x += (tr.width - nw) / 2; tr.width = nw; }
                else { float nh = tr.width / want; tr.y += (tr.height - nh) / 2; tr.height = nh; }
                baseUv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            }
            else tint = Color.Lerp(gc, Color.black, .45f);
            float pw = w / cols, ph = h / rows;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    var pc = new Vector2(r.x + (x + .5f) * pw, r.y + (y + .5f) * ph);
                    var away = (pc - c); away.x /= w; away.y /= h;
                    var v = new Vector2(away.x * Random.Range(260, 520) + Random.Range(-40, 40), away.y * Random.Range(160, 340) - Random.Range(120, 280)) * (1 + .06f * rank);
                    var uv = new Rect(baseUv.x + baseUv.width * x / cols, baseUv.y + baseUv.height * (1 - (float)(y + 1) / rows), baseUv.width / cols, baseUv.height / rows);
                    k.Piece(tex, uv, pc, new Vector2(pw * 1.02f, ph * 1.02f), v, Random.Range(-360, 360), Random.Range(.5f, .78f), at, tint, 1500);
                }

            // 금 가는 번쩍(깨지기 직전)
            float crack = Mathf.Max(0, at - .12f);
            for (int i = 0; i < 4; i++) k.Streak(c + Random.insideUnitCircle * w * .2f, A(Color.white, .9f), h * Random.Range(.5f, .9f), 5, Random.Range(0, 180), .18f, crack, FxShape.Spark, .6f);
            k.Glow(c, A(gray ? Color.white : Color.Lerp(gc, Color.white, .6f), .8f), w * .6f, w * 1.6f, .3f, at, FxShape.Core);
            k.Ring(c, A(gc, .6f), w * .3f, Mathf.Max(w, h) * (.7f + .06f * rank), .35f, at);
            if (!gray)
            {
                k.Burst(c, ec, 26 + (int)(rank * 6), 520, .9f, 9, at, 500, -90, 360, FxShape.Ember, true, 1.4f);
                k.Sparks(c, Color.Lerp(ec, Color.white, .3f), 14 + (int)(rank * 4), 900, .45f, 40, at);
            }
            k.Debris(c, Color.Lerp(gc, Color.black, .55f), 10 + (int)(rank * 3), 650, 1.1f, 9, at);
            k.Smoke(c, gray ? new Color(.35f, .35f, .38f, .6f) : new Color(.18f, .15f, .14f, .55f), 8, w * .4f, 1.3f, w * .6f, at + .05f, -40);
            if (rank >= 4 && !gray) k.Ring(c, A(Color.Lerp(ec, Color.white, .3f), .4f), w * .4f, Mathf.Max(w, h) * .75f, .6f, at, FxShape.RuneRing, -120);
            if (rank >= 5 && !gray) { k.Burst(c, Theme.GoldHi, 20, 200, 1.6f, 6, at + .1f, -120, -90, 360, FxShape.Star, true, 1f); k.HitStop(.06f); }
        }

        // 결정화: 카드 → 제단, 하늘빛 소용돌이
        public static void Crystal(FxKit k, Rect altar, float at = 0)
        {
            if (k == null || !k.On) return;
            var c = altar.center; var e = Theme.Ether; float w = altar.width;
            k.Suck(c, e, 16, w * 1.3f, .45f, 8, at);
            k.Glow(c, A(e, .9f), w * .4f, w * 1.6f, .45f, at + .35f, FxShape.Core);
            k.Ring(c, A(e, .8f), w * .3f, w * 1.1f, .5f, at + .35f);
            k.Burst(c, Color.Lerp(e, Color.white, .4f), 14, 300, .7f, 7, at + .35f, -120);
        }

        // 소각: 소각장 불길이 솟는다
        public static void Burn(FxKit k, Rect pyre, float at = 0)
        {
            if (k == null || !k.On) return;
            var c = pyre.center; float w = pyre.width; var f = Theme.Element("fire");
            k.Glow(c, A(f, .8f), w * .4f, w * 1.4f, .5f, at, FxShape.Core);
            k.Burst(c, f, 22, 260, .9f, 9, at, -420, -90, 70, FxShape.Ember, true, 1f, A(Theme.FxSpark, 0));
            k.Smoke(new Vector2(c.x, c.y - w * .3f), new Color(.25f, .22f, .22f, .5f), 6, w * .3f, 1.2f, w * .5f, at + .1f, -60);
        }

        // 장착: 아이템이 유닛에 붙는 순간 — 휘두르는 금 호 · 불꽃
        public static void Equip(FxKit k, Rect unit, string grade, string group, float at = 0)
        {
            if (k == null || !k.On) return;
            var c = unit.center; float w = unit.width; var gc = GradeFx.Tint(grade, group);
            k.Streak(c, A(Theme.GoldHi, .9f), w * 1.5f, w * .55f, -30, .35f, at, FxShape.Slash);
            k.Sparks(c + new Vector2(w * .3f, -w * .2f), gc, 12, 600, .35f, 30, at + .05f, -30, 120);
            k.Glow(c, A(gc, .5f), w * .5f, w * 1.3f, .35f, at);
            if (GradeFx.Rank(grade) >= 4) k.Ring(c, A(gc, .7f), w * .4f, w * 1.2f, .4f, at + .05f);
        }
    }
}
