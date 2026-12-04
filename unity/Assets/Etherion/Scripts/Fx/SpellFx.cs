using System.Text.RegularExpressions;
using UnityEngine;

namespace Etherion.Client
{
    // 4단계 Task 5: 마법 연출(2.9 · spellfx.js · spellscene.js를 더 화려하게) — 공개 룬 고리 · 원소별 발사체 · 맞는 순간 원소 터짐 ·
    //   강화(금 기둥) · 약화(내려앉는 어둠) · 회복(초록 잎 · 꽃잎) · 보호막(육각 구). 숫자 · 체력은 원래 맞는 때(StepSchedule)에 바뀐다 — 발사체는 그때 닿게 쏜다.
    public enum SpellKind { Damage, Buff, Debuff, Heal, Shield, Other }

    public static class SpellFx
    {
        static Color A(Color c, float a) { c.a = a; return c; }
        static float Deg(Vector2 d) { return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; }

        public static SpellKind KindOf(string cls, string text)
        {
            var c = cls ?? ""; var t = text ?? "";
            if (Regex.IsMatch(c, @"\bshield\b") || t.Contains("보호막") || t.Contains("수호")) return SpellKind.Shield;
            if (Regex.IsMatch(c, @"\bdmg\b")) return SpellKind.Damage;
            if (Regex.IsMatch(c, @"\bheal\b")) return SpellKind.Heal;
            if (Regex.IsMatch(c, @"\bdebuff\b")) return SpellKind.Debuff;
            if (Regex.IsMatch(c, @"\bbuff\b")) return SpellKind.Buff;
            return SpellKind.Other;
        }

        // 마법이 뒤집힐 때: 카드 둘레 원소색 룬 고리(돌며 커졌다 사라짐) + 빨려 드는 원소 입자 14 + 안쪽 빛
        public static void Reveal(FxKit k, Rect card, string el, float rank, float dur)
        {
            if (k == null || !k.On) return;
            var c = card.center; var ec = Theme.Element(el); float big = Mathf.Max(card.width, card.height) * 1.55f * 1.12f / 2;
            k.Ground = true;
            k.Ring(c, A(Color.Lerp(ec, Color.white, .25f), .85f), big * .7f, big, dur * .9f, 0, FxShape.RuneRing, 90, 0, 1, .15f);
            k.Ring(c, A(ec, .5f), big * .9f, big * .55f, dur * .7f, .05f, FxShape.RuneRing, -140, 30, 1, .2f);
            k.Ground = false;
            k.Suck(c, ec, 14 + (int)(rank * 2), big * 1.1f, dur * .55f, 9);
            k.Glow(c, A(ec, .6f), card.width * .4f, card.width * 1.4f, dur * .7f, dur * .25f);
            if (rank >= 4) k.Burst(c, Theme.GoldHi, 12, 200, dur, 6, dur * .3f, -100, -90, 360, FxShape.Star, true, 1f);
        }

        // 발사체 하나: from에서 쏘아 at(맞는 때)에 to에 닿는다. 원소마다 모양이 다르다(KIND_OF_EL).
        public static void Bolt(FxKit k, Vector2 from, Vector2 to, string el, float at, float size)
        {
            if (k == null || !k.On) return;
            var ec = Theme.Element(el); var d = to - from; float dist = d.magnitude; var n = dist > 1 ? d / dist : Vector2.down;
            float travel = Mathf.Clamp(dist / 1400f, .14f, .32f), start = Mathf.Max(0, at - travel);
            switch (el)
            {
                case "lightning":
                    {
                        // 하늘에서 갈지자로 내리꽂힘
                        // 하늘에서 갈지자 번개(굵은 흰 심 + 원소색 번짐) · 가지 둘
                        var top = new Vector2(to.x + Random.Range(-60, 60), to.y - 360);
                        float t0 = Mathf.Max(0, at - .07f);
                        Zig(k, top, to, ec, 8, size * .09f, t0, .3f);
                        for (int b = 0; b < 2; b++) { var mid = Vector2.Lerp(top, to, Random.Range(.35f, .6f)); Zig(k, mid, mid + new Vector2(Random.Range(-90, 90), Random.Range(50, 110)), ec, 3, size * .05f, t0 + .03f, .22f); }
                        k.Sparks(to, Color.white, 14, 900, .3f, 30, at);
                        k.Glow(to, A(Color.white, .9f), size * .3f, size * 1.4f, .2f, at, FxShape.Core);
                        return;
                    }
                case "light":
                    k.Streak(new Vector2(to.x, to.y - 260), A(Color.Lerp(ec, Color.white, .5f), .9f), 560, size * .55f, 90, .4f, Mathf.Max(0, at - .1f), FxShape.Spark, .4f);
                    k.Streak(new Vector2(to.x, to.y - 260), A(Color.white, .9f), 560, size * .18f, 90, .3f, Mathf.Max(0, at - .1f), FxShape.Spark, .3f);
                    return;
                case "forest":
                    for (int i = 0; i < 5; i++)
                    {
                        var p = to + new Vector2((i - 2) * size * .18f, size * .55f);
                        k.Streak(p + new Vector2(0, -size * .3f), A(Color.Lerp(ec, Color.white, .15f), .95f), size * .9f, size * .14f, -90 + (i - 2) * 9, .35f, Mathf.Max(0, at - .05f + i * .02f), FxShape.Spark, .7f);
                    }
                    k.Burst(to + new Vector2(0, size * .4f), new Color32(0x5a, 0x42, 0x2a, 0xff), 10, 300, .7f, 7, at, 600, -90, 120, FxShape.Shard, false);
                    return;
            }
            // 날아가는 머리 + 꼬리(원소마다 머리 모양 · 꼬리 입자)
            FxShape head = FxShape.Core; Color hc = Color.Lerp(ec, Color.white, .35f); float hs = size * .45f; bool smoke = false; FxShape tail = FxShape.Ember;
            switch (el)
            {
                case "fire": head = FxShape.Core; hc = new Color(1, .75f, .45f, 1); smoke = true; break;
                case "metal": case "steel": head = FxShape.Spark; hs = size * .25f; tail = FxShape.Spark; break;
                case "earth": head = FxShape.Shard; hc = new Color32(0x9a, 0x70, 0x48, 0xff); hs = size * .5f; smoke = true; break;
                case "water": head = FxShape.Glow; hs = size * .6f; break;
                case "dark": head = FxShape.Glow; hc = ec; hs = size * .7f; tail = FxShape.Smoke; break;
                case "wind": head = FxShape.Slash; hc = Color.Lerp(ec, Color.white, .5f); hs = size * .5f; break;
            }
            bool add = head != FxShape.Shard;
            var hp = new FxP { pos = from, vel = d / travel, age = -start, life = travel, size0 = hs, size1 = hs * 1.15f, aspect = head == FxShape.Spark ? 5 : head == FxShape.Slash ? 2.4f : 1, c0 = hc, c1 = hc, align = head == FxShape.Spark || head == FxShape.Slash, spin = head == FxShape.Shard ? 600 : 0 };
            k.Emit(head, add, hp);
            k.Emit(FxShape.Glow, true, new FxP { pos = from, vel = d / travel, age = -start, life = travel, size0 = hs * 2.2f, size1 = hs * 2.4f, aspect = 1, c0 = A(ec, .5f), c1 = A(ec, .6f) });
            int steps = Mathf.Max(4, k.N(12));
            for (int i = 0; i < steps; i++)
            {
                float t = (i + .5f) / steps; var p = Vector2.Lerp(from, to, t);
                if (tail == FxShape.Smoke) k.Smoke(p, new Color(.12f, .06f, .18f, .5f), 1, 6, .5f, hs * .9f, start + travel * t, -10);
                else k.Emit(tail, true, new FxP { pos = p + Random.insideUnitCircle * hs * .2f, vel = -n * 60 + Random.insideUnitCircle * 40, age = -(start + travel * t), life = .3f, size0 = hs * .5f, size1 = hs * .15f, aspect = tail == FxShape.Spark ? 3 : 1, c0 = A(hc, .8f), c1 = A(ec, 0), align = tail == FxShape.Spark });
                if (smoke && i % 2 == 0) k.Smoke(p, new Color(.25f, .22f, .2f, .35f), 1, 4, .6f, hs * .8f, start + travel * t, -20);
            }
        }

        static void Zig(FxKit k, Vector2 a, Vector2 b, Color ec, int segs, float thick, float delay, float life)
        {
            var d = b - a; var perp = new Vector2(-d.y, d.x).normalized; var prev = a;
            for (int i = 1; i <= segs; i++)
            {
                float t = i / (float)segs;
                var p = i == segs ? b : Vector2.Lerp(a, b, t) + perp * Random.Range(-1f, 1f) * d.magnitude * .07f;
                var s = p - prev; float deg = Deg(s), len = s.magnitude * 1.08f;
                k.Streak((prev + p) / 2, A(Color.white, .95f), len, thick, deg, life, delay + t * .04f, FxShape.Spark, .8f);
                k.Streak((prev + p) / 2, A(ec, .6f), len, thick * 4, deg, life * 1.2f, delay + t * .04f, FxShape.Spark, 1.2f);
                prev = p;
            }
        }

        // 맞는 순간(피해): 원소 터짐 · 고리 · 원소 입자
        public static void Burst(FxKit k, Vector2 at, string el, float size, int amount, float delay)
        {
            if (k == null || !k.On) return;
            var ec = Theme.Element(el); var spark = Color.Lerp(ec, Color.white, .35f);
            k.Glow(at, A(ec, .85f), size * .5f, size * (1.8f + amount * .1f), .4f, delay);
            k.Ring(at, A(spark, .9f), size * .2f, size * 1.3f, .4f, delay);
            switch (el)
            {
                case "fire": k.Burst(at, Theme.FxSpark, 26, 520, .8f, 9, delay, -200); k.Smoke(at, new Color(.2f, .16f, .14f, .5f), 6, size * .3f, 1f, size * .6f, delay + .05f, -50); break;
                case "water": k.Burst(at, ec, 24, 420, .8f, 8, delay, 900, -90, 200); k.Ring(at, A(Color.white, .6f), size * .3f, size * 1.1f, .5f, delay + .05f, FxShape.Ring, 0, 0, 2.4f); break;
                case "dark": k.Smoke(at, new Color(.1f, .04f, .16f, .7f), 10, size * .3f, 1f, size * .6f, delay, -20); k.Burst(at, ec, 16, 300, .7f, 7, delay); break;
                case "earth": k.Debris(at, new Color32(0x5a, 0x42, 0x2a, 0xff), 16, 600, 1f, 10, delay); k.Smoke(at, new Color(.4f, .32f, .22f, .5f), 6, size * .4f, 1f, size * .6f, delay, -15); break;
                case "metal": case "steel": k.Sparks(at, Color.white, 22, 1200, .35f, 46, delay); k.Debris(at, new Color(.6f, .62f, .66f, 1), 10, 600, .8f, 6, delay); break;
                case "wind": for (int i = 0; i < 3; i++) k.Streak(at, A(spark, .8f), size * 1.4f, size * .3f, -40 + i * 40, .3f, delay + i * .04f, FxShape.Slash); break;
                default: k.Burst(at, spark, 22, 480, .7f, 8, delay); k.Sparks(at, spark, 12, 900, .3f, 36, delay); break;
            }
        }

        // 강화: 아래에서 위로 원소색 기둥 + 바닥 타원 고리 + 떠오르는 입자(금 후광)
        public static void Buff(FxKit k, Rect card, string el, float delay)
        {
            if (k == null || !k.On) return;
            var c = card.center; var foot = new Vector2(c.x, card.yMax); var col = Color.Lerp(Theme.GoldHi, Theme.Element(el), .25f);
            k.Ground = true; k.Ring(foot, A(col, .8f), card.width * .3f, card.width * .8f, .6f, delay, FxShape.Ring, 0, 0, 2.6f); k.Ground = false;
            k.Streak(new Vector2(c.x, c.y - card.height * .2f), A(col, .5f), card.height * 1.9f, card.width * .9f, 90, .7f, delay, FxShape.Spark, 1.2f);
            k.Burst(foot, col, 18, 120, 1.1f, 7, delay, -320, -90, 50, FxShape.Ember, true, .3f);
            k.Glow(c, A(Theme.GoldHi, .45f), card.width * .6f, card.width * 1.5f, .6f, delay);
        }

        // 약화: 위에서 내려앉는 어둠 + 좁아지는 어둠 고리 + 가라앉는 보라 연기
        public static void Debuff(FxKit k, Rect card, float delay)
        {
            if (k == null || !k.On) return;
            var c = card.center; var hex = Theme.Element("dark");
            k.Ring(c, A(hex, .85f), card.height * .9f, card.width * .35f, .6f, delay, FxShape.RuneRing, -60);
            k.Smoke(new Vector2(c.x, card.y), new Color(.12f, .05f, .2f, .65f), 8, card.width * .4f, 1.1f, card.width * .55f, delay, 60);
            k.Burst(new Vector2(c.x, card.y - 20), hex, 12, 80, .9f, 6, delay, 260, 90, 60);
        }

        // 회복: 초록 꽃잎 · 빛이 감싸 오른다
        public static void Heal(FxKit k, Rect card, float delay)
        {
            if (k == null || !k.On) return;
            var c = card.center; var g = Theme.FxHeal;
            k.Glow(c, A(g, .6f), card.width * .5f, card.width * 1.5f, .7f, delay);
            k.Ring(c, A(g, .7f), card.width * .3f, card.width * .9f, .55f, delay);
            k.Burst(new Vector2(c.x, card.yMax), g, 18, 140, 1.2f, 8, delay, -260, -90, 80, FxShape.Ember, true, .4f);
            k.Burst(c, Color.white, 6, 160, .8f, 14, delay + .1f, -80, -90, 360, FxShape.Star, true, 1.2f, A(g, 0));
        }

        // 보호막: 하늘빛 육각 구가 둘러섰다 옅어진다
        public static void Shield(FxKit k, Rect card, float delay)
        {
            if (k == null || !k.On) return;
            var c = card.center; var s = Theme.FxShield;
            k.Ring(c, A(s, .9f), card.height * .45f, card.height * .62f, .7f, delay, FxShape.Hex, 20, 0, 1, .15f);
            k.Glow(c, A(s, .4f), card.width * .6f, card.width * 1.6f, .6f, delay);
            k.Burst(c, Color.white, 10, 200, .6f, 6, delay, 0, 0, 360, FxShape.Star, true, 2f, A(s, 0));
        }
    }
}
