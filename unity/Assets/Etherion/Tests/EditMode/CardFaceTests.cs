using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;

namespace Etherion.Client.Tests
{
    // 3단계 Task 5: 카드에 보일 값(CardFace)
    public class CardFaceTests
    {
        static GameData D { get { return DataBundle.Shared; } }

        static MatchCfg Cfg(long seed)
        {
            var g = D.Manifest.groups;
            string g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 7 + 3) % g.Count)];
            SideCfg S(string name, string grp) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = JsNullable<string>.Of("normal") };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = S("A", g0), p1 = S("B", g1) };
        }

        [Test]
        public void Face_EveryActiveCard_MatchesDef()
        {
            int units = 0, spellsWithBrief = 0, framed = 0;
            foreach (var c in D.CARD_LIST)
            {
                var f = CardFace.Of(D, c);
                Assert.AreEqual(c.name, f.name, c.id);
                Assert.AreEqual(c.lv, f.level, c.id);
                Assert.IsFalse(f.hidden);
                Assert.IsNotEmpty(f.gradeName, c.id + " grade");
                Assert.IsNotEmpty(f.kindWord, c.id);
                if (f.framed) framed++;
                if (c.type == "unit")
                {
                    units++;
                    Assert.AreEqual(3, f.stats.Length);
                    Assert.AreEqual(c.a, f.stats[0].num, c.id); Assert.AreEqual(c.d, f.stats[1].num, c.id); Assert.AreEqual(c.h, f.stats[2].num, c.id);
                    Assert.IsTrue(f.stats.All(s => s.state == StatState.Base));
                    Assert.Greater(f.chips.Count, 0, c.id + ": a unit always has an ability chip or 일반공격");
                    int coins = c.co == null ? 0 : c.co.Sum(x => x.n);
                    Assert.AreEqual(coins, f.stats.Sum(s => s.coins.Sum(m => m.n)), c.id + " coins");
                }
                else if (c.type != "item")
                {
                    Assert.IsNull(f.stats);
                    if (f.brief.Count > 0) spellsWithBrief++;
                }
            }
            Assert.Greater(units, 300);
            Assert.Greater(spellsWithBrief, 50);
            Assert.AreEqual(D.CARD_LIST.Count(c => CardFace.FrameGroups.Contains(c.group)), framed);
        }

        // 판을 돌리며 준비 단계마다(컴퓨터가 준비를 마친 때) 전장 유닛을 살핀다
        static void EachPrep(int seeds, Action<Match, int> look)
        {
            for (long seed = 1; seed <= seeds; seed++)
                Headless.Play(D, Cfg(seed), new AiNormal(), new AiNormal(), (m, ev) => { if (ev.t == "ai") look(m, ev.who); });
        }

        [Test]
        public void Face_FieldUnit_StatStates()
        {
            int seen = 0, up = 0, down = 0, hurt = 0;
            EachPrep(8, (m, who) =>
            {
                foreach (var p in m.players)
                    foreach (var it in p.field)
                    {
                        if (it == null || !Engine.IsUnit(D, it) || it.t == null) continue;
                        var c = Engine.C(D, it);
                        var f = CardFace.Of(m, it, p.idx, CardSize.Field);
                        seen++;
                        int[] now = { it.t.a, it.t.d, Math.Max(0, Engine.HpLeft(it)) };
                        int[] bas = { c.a, c.d, c.h };
                        for (int i = 0; i < 3; i++)
                        {
                            var s = f.stats[i];
                            Assert.AreEqual(now[i], s.num, c.id + " " + s.key);
                            var au = it.t.au.HasValue ? it.t.au.Value : null;
                            int? auk = au == null ? null : i == 0 ? au.a : i == 1 ? au.d : null;
                            StatState want = now[i] > bas[i] ? StatState.Up : now[i] < bas[i] ? StatState.Down : StatState.Base;
                            if (i == 2 && Engine.HpLeft(it) < it.t.h) want = StatState.Hurt;
                            if (auk.HasValue && auk.Value != 0) want = StatState.Aura;
                            Assert.AreEqual(want, s.state, c.id + " " + s.key + " now " + now[i] + " base " + bas[i]);
                            if (s.state == StatState.Up) up++; else if (s.state == StatState.Down) down++; else if (s.state == StatState.Hurt) hurt++;
                        }
                    }
            });
            Assert.Greater(seen, 50);
            Assert.Greater(up + down + hurt, 0, "some unit should be buffed, debuffed or hurt");
        }

        [Test]
        public void Face_HiddenEnemySpell_HasNoName()
        {
            int hidden = 0, shown = 0;
            EachPrep(12, (m, who) =>
            {
                var p = m.players[who];
                foreach (var it in p.field)
                {
                    if (it == null || Engine.IsUnit(D, it)) continue;
                    var foe = CardFace.Of(m, it, 1 - who, CardSize.Field);
                    var mine = CardFace.Of(m, it, who, CardSize.Field);
                    Assert.AreEqual(MatchFlow.SpellHidden(m, it, p, 1 - who), foe.hidden);
                    if (foe.hidden) { hidden++; Assert.IsEmpty(foe.name); Assert.IsEmpty(foe.text); Assert.IsNull(foe.id); }
                    Assert.IsFalse(mine.hidden);
                    Assert.IsNotEmpty(mine.name); shown++;
                }
            });
            Assert.Greater(hidden, 0, "no face-down enemy spell seen");
            Assert.Greater(shown, 0);
        }

        [Test]
        public void Face_HandCard_PlayableFollowsCore()
        {
            int ok = 0, no = 0;
            EachPrep(6, (m, who) =>
            {
                var p = m.players[who];
                foreach (var it in p.hand)
                {
                    var c = Engine.C(D, it);
                    var f = CardFace.Of(m, it, p.idx, CardSize.Hand);
                    Assert.AreEqual(MatchFlow.CanPlay(m, p, c) == null, f.playable, c.id);
                    if (f.playable) ok++; else no++;
                    Assert.IsFalse(CardFace.Of(m, it, 1 - p.idx, CardSize.Hand).playable, "not playable for the other side");
                    Assert.IsFalse(CardFace.Of(m, it, p.idx, CardSize.Zoom).playable, "only hand cards show the ring");
                }
            });
            Assert.Greater(ok, 0, "playable"); Assert.Greater(no, 0, "unplayable");
        }
    }
}
