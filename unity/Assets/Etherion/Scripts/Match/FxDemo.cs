using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 4단계 Task 8: 원소 시연 장면 9 — 시작 화면 "연출 시연". 원소마다 한 화면에서 7초를 되풀이한다:
    //   등급별 카드가 차례로 내려앉고(등급 사다리) → 가장 센 카드 · 가장 약한 카드가 적을 친다(등급에 따라 세기) →
    //   그 원소 마법(공개 → 발사체 → 원소 터짐) → 강화 · 회복 · 보호막 → 적 카드가 부서진다.
    //   ← → (또는 단추)로 원소를 바꾸고 Esc · "닫기"로 나간다. 판과 상관없는 그림만(판 규칙 · 결과에 닿지 않음).
    public sealed class FxDemo
    {
        public static readonly string[] Elements = { "fire", "water", "earth", "wind", "lightning", "forest", "metal", "light", "dark" };
        public static readonly Dictionary<string, string> Ko = new Dictionary<string, string>
        { { "fire", "불" }, { "water", "물" }, { "earth", "땅" }, { "wind", "바람" }, { "lightning", "번개" }, { "forest", "숲" }, { "metal", "쇠" }, { "light", "빛" }, { "dark", "어둠" } };
        public const float Loop = 7.2f;

        readonly GameData D;
        readonly RectTransform root, cardsLayer, labels;
        readonly Image bg;
        readonly TMP_Text title, hint;
        readonly FlatButton prev, next, close;
        public readonly FxKit Kit;
        Vector2 size;

        sealed class Slot { public CardView v; public CardDef c; public Rect home; public float landAt; public bool landed; public TMP_Text lab; }
        readonly List<Slot> mine = new List<Slot>();
        Slot foe, spell;
        readonly List<(float at, Action a)> events = new List<(float, Action)>();
        int fired;
        float t;
        public int Index { get; private set; }
        public string Element { get { return Elements[Index]; } }
        public float T { get { return t; } }
        public bool Open { get { return root.gameObject.activeSelf; } }
        public int Cards { get { return mine.Count; } }

        public FxDemo(RectTransform parent, GameData D)
        {
            this.D = D;
            root = Gfx.Fill(Gfx.Node(parent, "FxDemo"));
            bg = Gfx.Image(root, "Bg", ArtLib.BattleBg(false), new Color(1, 1, 1, .85f));
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .05f, .35f)); Gfx.Fill(shade.rectTransform);
            var under = Gfx.Fill(Gfx.Node(root, "FxUnder"));
            cardsLayer = Gfx.Fill(Gfx.Node(root, "Cards"));
            var over = Gfx.Fill(Gfx.Node(root, "FxOver"));
            labels = Gfx.Fill(Gfx.Node(root, "Labels"));
            Kit = new FxKit(under, over);
            title = Gfx.Text(root, "Title", Theme.Title, 34, Theme.GoldHi, TextAlignmentOptions.Center);
            hint = Gfx.Text(root, "Hint", Theme.Body, 14, Theme.Ink2, TextAlignmentOptions.Center);
            prev = new FlatButton(root, "Prev", "◀  이전", 16); next = new FlatButton(root, "Next", "다음  ▶", 16);
            close = new FlatButton(root, "Close", "닫기  <size=12>Esc</size>", 16);
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 canvas, int index = 0)
        {
            size = canvas;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = bg.sprite;
            if (s != null)
            {
                float ar = s.rect.width / s.rect.height, w = size.x, h = w / ar;
                if (h < size.y) { h = size.y; w = h * ar; }
                Gfx.Place(bg.rectTransform, new Rect((size.x - w) / 2, (size.y - h) / 2, w, h));
            }
            else Gfx.Fill(bg.rectTransform);
            float cx = size.x / 2;
            Gfx.Place(title.rectTransform, new Rect(0, 14, size.x, 46));
            Gfx.Place(hint.rectTransform, new Rect(0, size.y - 30, size.x, 22));
            prev.Place(new Rect(cx - 330, 18, 120, 38)); next.Place(new Rect(cx + 210, 18, 120, 38));
            close.Place(new Rect(size.x - 150, 18, 130, 38));
            Go(index);
        }

        public void Hide() { root.gameObject.SetActive(false); Kit.Clear(); }

        public void Go(int index)
        {
            Index = ((index % Elements.Length) + Elements.Length) % Elements.Length;
            Build();
            Restart();
            title.text = "연출 시연 — <color=#" + ColorUtility.ToHtmlStringRGB(Theme.Element(Element)) + ">" + Ko[Element] + "</color>  <size=18>" + (Index + 1) + " / " + Elements.Length + "</size>";
            hint.text = "← → 원소 바꾸기 · Esc 닫기 · 연출 단계 " + FxTier.Name(Kit.Lv) + " (F)";
        }

        static int GradeIx(GameData D, CardDef c) { var g = Grades.GradeOf(D, c); int i = Array.IndexOf(new[] { "common", "uncommon", "rare", "upgrade", "epic", "unique", "special" }, g); return i < 0 ? 0 : i; }

        // 이 원소 유닛을 등급마다 하나씩(최대 5, 낮은 등급 → 높은 등급), 적 하나(다른 원소), 이 원소 마법 하나
        void Build()
        {
            foreach (var layer in new[] { cardsLayer, labels })
                for (int i = layer.childCount - 1; i >= 0; i--)
                {
                    var g = layer.GetChild(i).gameObject;
                    if (Application.isPlaying) { g.SetActive(false); UnityEngine.Object.Destroy(g); } else UnityEngine.Object.DestroyImmediate(g);
                }
            mine.Clear(); foe = null; spell = null;
            var all = D.CARDS.Select(kv => kv.Value).ToList();
            var units = all.Where(c => c.type == "unit" && c.el == Element).GroupBy(c => GradeIx(D, c)).OrderBy(g => g.Key)
                           .Select(g => g.OrderByDescending(c => ArtLib.CardArt(c.id) != null).First()).ToList();
            if (units.Count > 5) units = new[] { 0, 1, units.Count / 2, units.Count - 2, units.Count - 1 }.Distinct().Select(i => units[i]).ToList();
            var foeDef = all.FirstOrDefault(c => c.type == "unit" && c.el != Element && ArtLib.CardArt(c.id) != null) ?? all.First(c => c.type == "unit");
            // 마법 = 판에 놓인 유닛 아닌 카드(Engine.IsSpell). 그 원소 것이 없으면 그림 있는 아무 것(연출은 이 원소로)
            var spellDef = all.FirstOrDefault(c => c.type != "unit" && c.el == Element && ArtLib.CardArt(c.id) != null) ?? all.FirstOrDefault(c => c.type != "unit" && ArtLib.CardArt(c.id) != null);
            float w = Mathf.Min(150, size.x / 9), h = w * 1.4f, gap = w * .35f;
            float x0 = (size.x - (w * units.Count + gap * (units.Count - 1))) / 2, y = size.y - h - 70;
            for (int i = 0; i < units.Count; i++)
            {
                var sl = new Slot { c = units[i], home = new Rect(x0 + i * (w + gap), y, w, h), landAt = .2f + i * .26f };
                sl.v = CardView.Create(cardsLayer, CardSize.Field); sl.v.SetWidth(w); sl.v.Bind(CardFace.Of(D, units[i]));
                sl.lab = Gfx.Text(labels, "L", Theme.Body, 15, Theme.Grade(Grades.GradeOf(D, units[i])), TextAlignmentOptions.Center);
                sl.lab.text = GradeKo(Grades.GradeOf(D, units[i])); Gfx.Place(sl.lab.rectTransform, new Rect(sl.home.x - 20, sl.home.yMax + 6, w + 40, 22));
                mine.Add(sl);
            }
            foe = new Slot { c = foeDef, home = new Rect(size.x / 2 - w / 2, 92, w, h) };
            foe.v = CardView.Create(cardsLayer, CardSize.Field); foe.v.SetWidth(w); foe.v.Bind(CardFace.Of(D, foeDef));
            if (spellDef != null)
            {
                spell = new Slot { c = spellDef, home = new Rect(Mathf.Max(20, x0 - w * 1.9f), 92, w, h) };
                spell.v = CardView.Create(cardsLayer, CardSize.Field); spell.v.SetWidth(w); spell.v.Bind(CardFace.Of(D, spellDef));
            }
        }

        static string GradeKo(string g)
        {
            switch (g) { case "common": return "일반"; case "uncommon": return "고급"; case "rare": return "레어"; case "upgrade": return "강화"; case "epic": return "에픽"; case "unique": return "유니크"; case "special": return "스페셜"; }
            return g ?? "";
        }

        void Restart()
        {
            t = 0; fired = 0; Kit.Clear(); events.Clear();
            foreach (var s in mine) s.landed = false;
            string el = Element;
            foreach (var s in mine)
            {
                var sl = s;
                events.Add((sl.landAt + BoardView.DropT * BoardView.DropContact - .001f, () => CardFx.Land(Kit, sl.home, Grades.GradeOf(D, sl.c), sl.c.el, sl.c.group, 0)));
            }
            if (mine.Count > 0)
            {
                var strong = mine[mine.Count - 1]; var weak = mine[0];
                Blow(strong, 2.0f, 6); Blow(weak, 2.9f, 2);
            }
            float sp = 3.7f;
            if (spell != null) events.Add((sp, () => SpellFx.Reveal(Kit, spell.home, el, GradeFx.Rank(Grades.GradeOf(D, spell.c)), .6f)));
            events.Add((sp + .45f, () =>
            {
                var from = spell != null ? spell.home.center : new Vector2(size.x / 2, size.y);
                SpellFx.Bolt(Kit, from, foe.home.center, el, .22f, foe.home.width);
                SpellFx.Burst(Kit, foe.home.center, el, foe.home.width, 4, .22f);
            }));
            if (mine.Count > 0) events.Add((5.0f, () => SpellFx.Buff(Kit, mine[0].home, el, 0)));
            if (mine.Count > 1) events.Add((5.15f, () => SpellFx.Heal(Kit, mine[1].home, 0)));
            if (mine.Count > 2) events.Add((5.3f, () => SpellFx.Shield(Kit, mine[2].home, 0)));
            if (mine.Count > 3) events.Add((5.45f, () => SpellFx.Debuff(Kit, foe.home, 0)));
            events.Add((6.0f, () => CardFx.Shatter(Kit, foe.home, ArtLib.CardArt(foe.c.id), Grades.GradeOf(D, foe.c), foe.c.el, foe.c.group, 0)));
            events.Sort((a, b) => a.at.CompareTo(b.at));
        }

        // 돌진: start에 움츠림 → 0.22초 뒤 박힘 → 돌아옴
        const float Wind = .14f, Strike = .22f, BackT = .5f;
        readonly List<(Slot s, float at)> blows = new List<(Slot, float)>();
        void Blow(Slot s, float at, int amount)
        {
            blows.Add((s, at));
            events.Add((at + Strike, () =>
            {
                string g = Grades.GradeOf(D, s.c); float rank = GradeFx.Rank(g);
                var dir = (foe.home.center - s.home.center).normalized;
                var hit = foe.home.center - dir * foe.home.height * .25f;
                AttackFx.Slash(Kit, foe.home.center, dir, foe.home.width, rank, GradeFx.Tint(g, s.c.group), 0);
                AttackFx.Impact(Kit, hit, dir, foe.home.width, amount, rank, Theme.Element(s.c.el), amount >= 5, 0);
                Kit.HitStop(.04f + rank * .012f);
            }));
        }

        public void Tick(float dt)
        {
            if (!Open) return;
            if (Kit.Frozen(ref dt)) { Kit.Tick(0); return; }
            t += dt;
            while (fired < events.Count && events[fired].at <= t) { events[fired].a(); fired++; }
            Kit.Tick(dt);
            Pose();
            if (t >= Loop) { blows.Clear(); Restart(); }
        }

        void Pose()
        {
            foreach (var s in mine)
            {
                float k = Mathf.Clamp01((t - s.landAt) / BoardView.DropT);
                float lift, sx, sy; BoardView.DropPose(k, s.home.height, out lift, out sx, out sy);
                var off = Vector2.zero;
                foreach (var b in blows)
                {
                    if (b.s != s) continue;
                    float q = t - b.at; if (q < 0 || q > Strike + BackT) continue;
                    var to = foe.home.center - s.home.center; to -= to.normalized * s.home.height * .8f;
                    if (q < Wind) off = -to.normalized * 14 * (q / Wind);
                    else if (q < Strike) { float e = (q - Wind) / (Strike - Wind); off = Vector2.Lerp(-to.normalized * 14, to, e * e); }
                    else { float e = (q - Strike) / BackT; off = Vector2.Lerp(to, Vector2.zero, 1 - (1 - e) * (1 - e)); }
                }
                bool vis = t >= s.landAt;
                s.v.gameObject.SetActive(vis);
                Put(s, lift, sx, sy, off);
            }
            if (foe != null)
            {
                foe.v.gameObject.SetActive(t < 6.0f + .02f);
                Put(foe, 0, 1, 1, Vector2.zero);
            }
            if (spell != null)
            {
                float rk = Mathf.Clamp01((t - 3.7f) / .6f);
                float sc = t >= 3.7f && t < 4.3f ? 1 + .35f * Mathf.Sin(rk * Mathf.PI) : 1;
                spell.v.gameObject.SetActive(t >= 3.3f && t < 4.9f);
                Put(spell, 0, sc, sc, Vector2.zero);
            }
        }

        static void Put(Slot s, float lift, float sx, float sy, Vector2 off)
        {
            var rt = (RectTransform)s.v.transform; var r = s.home;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(r.center.x - r.width * sx / 2 + off.x, -(r.yMax - r.height * sy - lift + off.y));
            rt.localScale = new Vector3(sx, sy, 1);
        }

        // 좌표 누름: 참 = 닫힘
        public bool Tap(Vector2 p)
        {
            if (!Open) return false;
            if (close.Hit(p, Vector2.zero)) { Hide(); return true; }
            if (prev.Hit(p, Vector2.zero)) Go(Index - 1);
            else if (next.Hit(p, Vector2.zero)) Go(Index + 1);
            return false;
        }

        public void CycleLevel()
        {
            FxTier.Current = FxTier.Next(FxTier.Current);
            Go(Index);
        }

        // 시험 · 갤러리: 정해진 때까지 굴림
        public void RunTo(float at, float step = .02f) { while (t + step <= at) Tick(step); }
    }
}
