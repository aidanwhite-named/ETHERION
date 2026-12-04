using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client.Tests
{
    // 4단계 Task 2: 등급 사다리 · 착지 · 결정화 연출이 판의 바뀜을 따라 걸린다(연출 끔이면 아무것도 없음)
    public sealed class CardFxTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) Object.DestroyImmediate(host); FxTier.Override(null); }

        (MatchSession s, BoardView b, PrepInput pi) Setup(long seed)
        {
            var s = InputRulesTests.MyPrep(seed, new InputRulesTests.FakeMain());
            host = new GameObject("Host", typeof(RectTransform));
            ((RectTransform)host.transform).sizeDelta = new Vector2(1600, 720);
            var b = BoardView.Create((RectTransform)host.transform);
            var pi = PrepInput.Attach(b, s);
            s.Changed += pi.Refresh;
            pi.Refresh();
            return (s, b, pi);
        }

        [Test]
        public void GradeLadder_Ordered()
        {
            var g = new[] { "common", "uncommon", "rare", "upgrade", "epic", "unique", "special" };
            for (int i = 1; i < g.Length; i++) Assert.Greater(GradeFx.Rank(g[i]), GradeFx.Rank(g[i - 1]), g[i]);
            Assert.AreEqual(0, GradeFx.Power("common")); Assert.AreEqual(1, GradeFx.Power("special"));
        }

        [Test]
        public void DropPose_TouchesAtContact_ThenSettles()
        {
            float lift, sx, sy;
            BoardView.DropPose(0, 100, out lift, out sx, out sy); Assert.AreEqual(90, lift, .01); Assert.AreEqual(1.12f, sx, .001);
            BoardView.DropPose(BoardView.DropContact, 100, out lift, out sx, out sy); Assert.AreEqual(0, lift, .01); Assert.AreEqual(1, sx, .01);
            BoardView.DropPose(.65f, 100, out lift, out sx, out sy); Assert.Greater(sx, 1.05f); Assert.Less(sy, .93f);
            BoardView.DropPose(1, 100, out lift, out sx, out sy); Assert.AreEqual(1, sx, .001); Assert.AreEqual(1, sy, .001);
        }

        [Test]
        public void Place_Drops_WithParticles()
        {
            FxTier.Override(FxLevel.Rich);
            BoardView b = null; int placed = -1;
            for (long seed = 1; seed < 40 && placed < 0; seed++)
            {
                if (host != null) Object.DestroyImmediate(host);
                var (s, bb, pi) = Setup(seed); b = bb;
                Assert.AreEqual(0, b.Fx.Live);
                var me = s.M.players[0];
                // 결정 둘: 비용 2짜리까지 낼 수 있게(웹 첫 준비처럼 결정화는 여러 번)
                Assert.IsTrue(pi.Execute(PrepCommand.Crystal(me.hand.First().uid)));
                Assert.Greater(b.Fx.Live, 0, "결정화 연출");
                pi.Execute(PrepCommand.Crystal(me.hand.First().uid));
                b.TickFx(3); Assert.AreEqual(0, b.Fx.Live);
                foreach (var h in me.hand.ToList()) if (InputRules.WhyRefused(s.M, me, PrepCommand.Place(h.uid, null)) == null && pi.Execute(PrepCommand.Place(h.uid, null))) { placed = h.uid; break; }
            }
            Assert.GreaterOrEqual(placed, 0, "낼 수 있는 카드가 있는 시드");
            Assert.IsTrue(b.Dropping, "새로 오른 카드는 내려앉는다");
            Assert.Greater(b.Fx.Live, 0, "착지 연출");
            var v = b.Cards[placed]; Rect home; b.HomeOf(placed, out home);
            Assert.Greater(((RectTransform)v.transform).localScale.x, 1.01f, "처음엔 1.12배로 위에");
            for (int i = 0; i < 40; i++) b.TickFx(.05f);
            Assert.IsFalse(b.Dropping);
            Assert.AreEqual(Vector3.one, ((RectTransform)v.transform).localScale);
            var a = ((RectTransform)v.transform).anchoredPosition;
            Assert.AreEqual(home.x, a.x, .5); Assert.AreEqual(-home.y, a.y, .5);
        }

        [Test]
        public void Off_NoDrop_NoParticles()
        {
            FxTier.Override(FxLevel.Off);
            var (s, b, pi) = Setup(4);
            var me = s.M.players[0];
            Assert.IsTrue(pi.Execute(PrepCommand.Crystal(me.hand.First().uid)));
            foreach (var h in me.hand.ToList()) if (pi.Execute(PrepCommand.Place(h.uid, null))) break;
            Assert.IsFalse(b.Dropping); Assert.AreEqual(0, b.Fx.Live);
        }

        [Test]
        public void Shatter_PiecesWaitThenFlyAndClear()
        {
            host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            var k = new FxKit((RectTransform)host.transform) { Level = FxLevel.Rich };
            var r = new Rect(100, 100, 120, 168);
            CardFx.Shatter(k, r, null, "epic", "fire", "B1", .3f);
            Assert.AreEqual(5 * 7, k.Pieces, "화려함 = 5×7 조각");
            var first = host.GetComponentInChildren<UnityEngine.UI.RawImage>().rectTransform.anchoredPosition;
            k.Tick(.2f);
            Assert.AreEqual(first, host.GetComponentInChildren<UnityEngine.UI.RawImage>().rectTransform.anchoredPosition, "깨지기 전엔 제자리");
            k.Tick(.2f);
            Assert.AreNotEqual(first, host.GetComponentInChildren<UnityEngine.UI.RawImage>().rectTransform.anchoredPosition, "깨진 뒤 날아감");
            for (int i = 0; i < 40; i++) k.Tick(.1f);
            Assert.AreEqual(0, k.Pieces); Assert.AreEqual(0, k.Live);
            Assert.AreEqual(0, host.GetComponentsInChildren<UnityEngine.UI.RawImage>().Length, "조각은 지워진다");
            k.Level = FxLevel.Low; CardFx.Shatter(k, r, null, "common", null, null, 0);
            Assert.AreEqual(3 * 4, k.Pieces, "낮음 = 3×4");
            k.Level = FxLevel.Off; k.Clear(); CardFx.Shatter(k, r, null, "common", null, null, 0);
            Assert.AreEqual(0, k.Pieces);
        }

        // 4단계 Task 4: 전투 재생에 공격 연출 · 히트 스톱이 걸리고, 그래도 걸음은 모두 끝난다
        [Test]
        public void Combat_AttackFx_HitStop_StillFinishes()
        {
            FxTier.Override(FxLevel.Rich);
            host = new GameObject("Host", typeof(RectTransform));
            ((RectTransform)host.transform).sizeDelta = new Vector2(1600, 720);
            var board = BoardView.Create((RectTransform)host.transform);
            var fm = new InputRulesTests.FakeMain();
            var g = D.Manifest.groups;
            Etherion.Core.State.SideCfg Sd(string n, string grp) => new Etherion.Core.State.SideCfg { name = n, group = grp, cards = Etherion.Core.State.JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = Etherion.Core.Js.JsNullable<string>.Of("normal") };
            var cfg = new Etherion.Core.State.MatchCfg { mode = "ai", speed = 0, headless = true, seed = 3, verify = true, p0 = Sd("A", g[3 % g.Count]), p1 = Sd("B", g[24 % g.Count]) };
            var s = new MatchSession(D, cfg, -1, w => new Etherion.Core.Ai.AiNormal(), fm.Post, aiReflips: false);
            CombatPlayer player = null;
            player = new CombatPlayer(s, board, () => board.Render(player != null && player.View != null ? player.View : s.M, 0));
            player.Clash += (run, c) => player.Resume();
            s.Start();
            int maxLive = 0, frozen = 0, attacks = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (s.Need.kind != NeedKind.Over && attacks < 6)
            {
                Assert.Less(sw.ElapsedMilliseconds, 120000);
                if (s.Combat != null)
                {
                    var run = s.Combat;
                    attacks += run.Steps.Count(st => st.fx != null && st.fx.act != null && st.fx.tgt != null);
                    player.Play(run);
                    int guard = 0;
                    while (player.Playing && guard++ < 100000)
                    {
                        if (board.Fx.Stop > 0) frozen++;
                        player.Tick(.01f); board.TickFx(.01f);
                        maxLive = Mathf.Max(maxLive, board.Fx.Live);
                    }
                    Assert.AreEqual(run.Steps.Count, player.StepsPlayed);
                    continue;
                }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                if (s.AiThinking || s.Paused) { Assert.IsTrue(fm.PumpOne()); continue; }
                Assert.Fail("stuck");
            }
            Assert.Greater(attacks, 0);
            Assert.Greater(maxLive, 30, "맞음 연출 입자");
            Assert.Greater(frozen, 0, "히트 스톱");
        }

        [Test]
        public void GradeShine_OnlyUniqueAndSpecial()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var c1 = CardView.Create(host.transform, CardSize.Field);
            GradeShine.Apply(c1.gameObject, "rare", "B1", 0);
            Assert.IsNull(c1.GetComponent<GradeShine>());
            GradeShine.Apply(c1.gameObject, "unique", "B1", 0);
            Assert.IsNotNull(c1.transform.Find("GradeShine"));
            GradeShine.Apply(c1.gameObject, "common", "B1", 0);
            Assert.IsFalse(c1.transform.Find("GradeShine").gameObject.activeSelf, "등급이 바뀌면 끈다");
        }
    
        // 4단계 Task 5: 마법 — 종류 가르기 · 원소마다 발사체가 입자를 내고 끝나면 비워짐 · 끔이면 없음
        [Test]
        public void Spell_KindsAndBolts()
        {
            Assert.AreEqual(SpellKind.Damage, SpellFx.KindOf("dmg", "−3"));
            Assert.AreEqual(SpellKind.Buff, SpellFx.KindOf("buff", "⚔+2"));
            Assert.AreEqual(SpellKind.Debuff, SpellFx.KindOf("debuff aura", "♥−1"));
            Assert.AreEqual(SpellKind.Heal, SpellFx.KindOf("heal", "♥+2"));
            Assert.AreEqual(SpellKind.Shield, SpellFx.KindOf("", "보호막"));
            Assert.AreEqual(SpellKind.Other, SpellFx.KindOf("", "반격"));
            host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            var k = new FxKit((RectTransform)host.transform) { Level = FxLevel.Rich };
            foreach (var el in new[] { "fire", "metal", "lightning", "earth", "forest", "water", "dark", "light", "wind", "steel", null })
            {
                int before = k.Live;
                SpellFx.Bolt(k, new Vector2(100, 600), new Vector2(500, 100), el, .3f, 90);
                SpellFx.Burst(k, new Vector2(500, 100), el, 90, 3, .3f);
                Assert.Greater(k.Live, before, "발사체 " + el);
            }
            var r = new Rect(300, 300, 100, 140);
            SpellFx.Reveal(k, r, "fire", 5, .6f); SpellFx.Buff(k, r, "light", 0); SpellFx.Debuff(k, r, 0); SpellFx.Heal(k, r, 0); SpellFx.Shield(k, r, 0);
            for (int i = 0; i < 300; i++) k.Tick(.02f);
            Assert.AreEqual(0, k.Live, "다 사라짐");
            k.Level = FxLevel.Off;
            SpellFx.Bolt(k, Vector2.zero, Vector2.one * 300, "fire", .3f, 90); SpellFx.Buff(k, r, "fire", 0);
            Assert.AreEqual(0, k.Live);
        }

        // 4단계 Task 6: 금화 — 돌면 옆면 띠가 보이고(두께) 앞면 폭이 준다 · 쿵 · 다시 던지기 연출은 입자를 내고 사라짐
        [Test]
        public void Coin_ThickFlip_AndSlam()
        {
            host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            var art = new CoinArt(host.transform, "C", 100, 20);
            var face = art.r.Find("Body/Face") as RectTransform; var edge = art.r.Find("Body/Edge") as RectTransform;
            art.Set(0, 1, 0, 1, Color.white, .02f);
            Assert.AreEqual(100, face.sizeDelta.x, .01f); Assert.AreEqual(0, edge.sizeDelta.x, .01f, "정면에선 옆면 없음");
            art.Set(60, 1, 0, 1, Color.white, .02f);
            Assert.AreEqual(50, face.sizeDelta.x, .5f); Assert.Greater(edge.sizeDelta.x, 5, "돌면 두께가 보인다");
            Assert.AreEqual(CoinTex.Front, face.GetComponent<Image>().sprite);
            art.Set(180, 1, 0, 1, Color.white, .02f);
            Assert.AreEqual(CoinTex.Back, face.GetComponent<Image>().sprite, "뒷면");
            var k = new FxKit((RectTransform)host.transform) { Level = FxLevel.Rich };
            CoinFx.Slam(k, new Vector2(300, 300), 90, true); int heads = k.Live;
            CoinFx.Slam(k, new Vector2(300, 300), 90, false); CoinFx.Reflip(k, new Vector2(300, 300), 90);
            Assert.Greater(heads, 20); Assert.Greater(k.Live, heads);
            for (int i = 0; i < 200; i++) k.Tick(.02f);
            Assert.AreEqual(0, k.Live);
        }

        // 4단계 Task 7: 에테르 구슬 — 액체 높이 = 남은 / 전체(미끄러짐) · 값이 바뀌면 출렁임 · 숫자 최소 크기 · 두 자리도 구슬 안
        [Test]
        public void EtherOrb_LevelSloshAndNumber()
        {
            host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            var alt = new EtherAltar(host.transform, "Alt");
            alt.Set(new Rect(0, 0, 91, 91), 3, 6);
            Assert.AreEqual(.5f, alt.Orb.Level, 1e-4); Assert.AreEqual(0, alt.Orb.Slosh);
            alt.Set(new Rect(0, 0, 91, 91), 6, 6);
            Assert.Greater(alt.Orb.Slosh, .5f, "바뀌면 출렁");
            for (int i = 0; i < 100; i++) alt.Orb.Step(.02f);
            Assert.AreEqual(1f, alt.Orb.Level, 1e-4); Assert.AreEqual(0, alt.Orb.Slosh, 1e-4);
            Assert.AreEqual("6/6", alt.Text);
            alt.Set(new Rect(0, 0, 91, 91), 12, 15);
            var num = host.transform.Find("Alt/Num").GetComponent<TMPro.TMP_Text>();
            Assert.GreaterOrEqual(num.fontSizeMin, 16, "너무 작지 않게");
            num.ForceMeshUpdate();
            Assert.LessOrEqual(num.textBounds.size.x, num.rectTransform.rect.width + .5f, "두 자리도 잘리지 않음");
        }

        // 4단계 Task 8: 원소 시연 — 원소 9개 모두 카드가 서고 한 바퀴(7.2초)를 돌며 연출이 나고, 되풀이되며, ← → 가 감긴다
        [Test]
        public void FxDemo_AllElementsLoop()
        {
            host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720);
            var demo = new FxDemo(r, DataBundle.Shared); demo.Kit.Level = FxLevel.Rich;
            demo.Show(new Vector2(1600, 720));
            Assert.IsTrue(demo.Open);
            for (int e = 0; e < FxDemo.Elements.Length; e++)
            {
                demo.Go(e);
                Assert.AreEqual(FxDemo.Elements[e], demo.Element);
                Assert.GreaterOrEqual(demo.Cards, 3, "등급 사다리 카드 " + demo.Element);
                int peak = 0;
                for (int i = 0; i < 380; i++) { demo.Tick(.02f); peak = Mathf.Max(peak, demo.Kit.Live); }
                Assert.Greater(peak, 50, "연출 " + demo.Element);
                Assert.Less(demo.T, 1.5f, "되풀이");
            }
            demo.Go(-1); Assert.AreEqual("dark", demo.Element);
            demo.Go(9); Assert.AreEqual("fire", demo.Element);
            Assert.IsFalse(demo.Tap(new Vector2(5, 700)));
            demo.Hide(); Assert.IsFalse(demo.Open); Assert.AreEqual(0, demo.Kit.Live);
        }
}
}
