using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 6: 판 → 전장 그림(BoardView)
    public class BoardViewTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;

        [TearDown] public void Down() { if (host != null) Object.DestroyImmediate(host); }

        BoardView NewBoard()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var r = (RectTransform)host.transform;
            r.sizeDelta = new Vector2(1600, 720);
            return BoardView.Create(r);
        }

        static MatchCfg Cfg(long seed)
        {
            var g = D.Manifest.groups;
            string g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 7 + 3) % g.Count)];
            SideCfg S(string name, string grp) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = JsNullable<string>.Of("normal") };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = S("A", g0), p1 = S("B", g1) };
        }

        // 컴퓨터끼리 판을 돌려 턴 k마다(그 턴 첫 준비가 끝난 때) 복제본을 뜬다
        static List<Match> Snaps(long seed, params int[] turns)
        {
            var want = new HashSet<int>(turns); var got = new List<Match>();
            Headless.Play(D, Cfg(seed), new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (ev.t == "ai" && want.Remove(m.turn)) got.Add(m.CloneLive(() => .5));
            });
            return got;
        }

        static void Check(BoardView b, Match m, int viewer)
        {
            var me = m.players[viewer]; var op = m.players[1 - viewer];
            int fieldUnits = m.players.Sum(p => p.field.Count(u => u != null));
            var fieldUids = new HashSet<int>(m.players.SelectMany(p => p.field).Where(u => u != null).Select(u => u.uid));
            Assert.AreEqual(fieldUnits, b.Cards.Values.Count(v => v.Size == CardSize.Field), "field cards");
            Assert.IsTrue(fieldUids.All(u => b.Cards.ContainsKey(u) && b.Cards[u].Size == CardSize.Field));
            Assert.AreEqual(me.hand.Count, b.Cards.Values.Count(v => v.Size == CardSize.Hand), "my hand");
            Assert.IsTrue(me.hand.All(it => b.Cards.ContainsKey(it.uid)));
            Assert.IsFalse(op.hand.Any(it => b.Cards.ContainsKey(it.uid)), "opponent hand is never face-up");
            Assert.AreEqual(op.hand.Count, b.OppHandBacks, "opponent backs");
            Assert.AreEqual(fieldUnits + me.hand.Count, b.Cards.Count, "no stray cards");
            Assert.AreEqual(Gfx.N(me.life), b.LifeMe.Text); Assert.AreEqual(Gfx.N(op.life), b.LifeOpp.Text);
            Assert.AreEqual(MatchFlow.Ether(m, me) + "/" + MatchFlow.EtherTotal(m, me), b.AltarMe.Text);
            Assert.AreEqual(MatchFlow.Ether(m, op) + "/" + MatchFlow.EtherTotal(m, op), b.AltarOpp.Text);
            Assert.AreEqual(me.burn.Count, b.PyreMe.Count); Assert.AreEqual(op.deck.Count, b.DeckOpp.Count);
        }

        [Test]
        public void Render_ShowsEveryCardOnce()
        {
            var b = NewBoard();
            int checkedN = 0;
            foreach (var seed in new long[] { 2, 5 })
                foreach (var m in Snaps(seed, 1, 5, 10))
                    foreach (var viewer in new[] { 0, 1 })
                    {
                        b.Render(m, viewer);   // 같은 보드를 계속 다시 쓴다 — 지난 판의 카드가 남으면 안 된다
                        Check(b, m, viewer);
                        checkedN++;
                    }
            Assert.GreaterOrEqual(checkedN, 8);
        }

        [Test]
        public void Render_Twice_SameTree()
        {
            var b = NewBoard();
            var m = Snaps(3, 6).Single();
            b.Render(m, 0);
            var first = b.Cards.ToDictionary(kv => kv.Key, kv => kv.Value);
            int nodes = b.GetComponentsInChildren<Transform>(true).Length;
            b.Render(m, 0);
            Assert.AreEqual(first.Count, b.Cards.Count);
            foreach (var kv in first) Assert.AreSame(kv.Value, b.Cards[kv.Key], "card " + kv.Key + " was rebuilt");
            Assert.AreEqual(nodes, b.GetComponentsInChildren<Transform>(true).Length, "tree grew");
        }

        [Test]
        public void Layout_FitsCanvas()
        {
            foreach (var w in new[] { 1280f, 1440f, 1600f, 1920f })
            {
                var L = BoardLayout.Compute(new Vector2(w, 720));
                var all = new List<Rect> { L.midbar, L.handMe, L.handOpp, L.pyreMe, L.pyreOpp, L.plateMe, L.plateOpp, L.altarMe, L.altarOpp, L.deckMe, L.deckOpp, L.lifeMe, L.lifeOpp, L.zoom };
                all.AddRange(L.slotsTop); all.AddRange(L.slotsBot);
                foreach (var r in all) Assert.IsTrue(r.xMin >= 0 && r.xMax <= w && r.yMin >= 0 && r.yMax <= 720, w + ": " + r);
                // 왼쪽 기둥 · 오른쪽 덱이 전장 칸과 겹치지 않는다
                Assert.Less(L.altarMe.xMax, L.slotsBot[0].xMin, w + " altar");
                Assert.Less(L.slotsBot[4].xMax, L.deckMe.xMin, w + " deck");
            }
        }
    }
}
