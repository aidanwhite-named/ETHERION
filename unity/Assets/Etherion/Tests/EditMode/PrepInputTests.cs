using System.Linq;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 7: PrepInput — 좌표로 끌고 놓으면 판에 들어가거나(MatchSession.Act), 거절되면 판은 그대로이고 카드가 돌아간다
    public class PrepInputTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) Object.DestroyImmediate(host); }

        (MatchSession s, BoardView b, PrepInput pi) Setup(long seed)
        {
            var s = InputRulesTests.MyPrep(seed, new InputRulesTests.FakeMain());
            host = new GameObject("Host", typeof(RectTransform));
            ((RectTransform)host.transform).sizeDelta = new Vector2(1600, 720);
            var b = BoardView.Create((RectTransform)host.transform);
            var pi = PrepInput.Attach(b, s);
            s.Changed += pi.Refresh;
            pi.Refresh();
            Assert.IsTrue(pi.Ctrl);
            return (s, b, pi);
        }

        static Vector2 Pos(CardView v) { var a = ((RectTransform)v.transform).anchoredPosition; return new Vector2(a.x, -a.y); }

        void Drag(PrepInput pi, Vector2 from, Vector2 to)
        {
            pi.PointerDown(from, false);
            pi.PointerMove(from + new Vector2(3, -2));
            pi.PointerMove((from + to) / 2);
            pi.PointerMove(to);
            pi.PointerUp(to);
        }

        [Test]
        public void Drop_RejectedAction_StateUnchanged()
        {
            var (s, b, pi) = Setup(4);
            var me = s.M.players[0];
            // 내 첫 준비: 정수 0 · 결정 0 → 비용이 있는 유닛은 낼 수 없다
            var it = me.hand.First(h => { var c = Engine.C(D, h); return c.type == "unit" && MatchFlow.CanPlay(s.M, me, c) != null; });
            Assert.IsNull(me.field[0]);
            var before = Canon.Write(s.M);
            Rect home; Assert.IsTrue(b.HomeOf(it.uid, out home));
            var to = b.Layout.slotsBot[0].center;
            Drag(pi, home.center, to);

            Assert.AreEqual(before, Canon.Write(s.M), "rejected drop must not touch the match");
            Assert.AreEqual(MatchFlow.CanPlay(s.M, me, Engine.C(D, it)), pi.LastToast, "why it was refused");
            Assert.IsTrue(pi.Returning);
            var v = b.Cards[it.uid];
            Assert.Greater((Pos(v) - home.position).magnitude, 20, "card starts where it was dropped");
            pi.Tick(InputRules.BackMs / 2000f);
            Assert.IsTrue(pi.Returning);
            pi.Tick(1);
            Assert.IsFalse(pi.Returning);
            Assert.Less((Pos(v) - home.position).magnitude, .01f, "card is back in the hand");
        }

        [Test]
        public void Drop_OnAltar_Crystallizes_ThenPlace()
        {
            // 비용 1 유닛이 든 첫 핸드를 찾는다(결정화 한 번 = 에테르 1)
            for (long seed = 1; seed <= 16; seed++)
            {
                var (s, b, pi) = Setup(seed);
                var me = s.M.players[0];
                var cheap = me.hand.FirstOrDefault(h => { var c = Engine.C(D, h); return c.type == "unit" && CardFns.CardCost(c) == 1; });
                if (cheap == null) { Object.DestroyImmediate(host); host = null; continue; }
                var burnt = me.hand.First(h => h.uid != cheap.uid);
                Rect home; Assert.IsTrue(b.HomeOf(burnt.uid, out home));
                int n0 = me.crystals.Count, h0 = me.hand.Count;
                Assert.IsNotNull(MatchFlow.CanPlay(s.M, me, Engine.C(D, cheap)), "no ether yet");
                Drag(pi, home.center, b.Layout.altarMe.center);
                Assert.AreEqual(n0 + 1, me.crystals.Count, "crystal");
                Assert.AreEqual(h0 - 1, me.hand.Count);
                Assert.IsFalse(b.Cards.ContainsKey(burnt.uid), "the card left the board");
                Assert.IsFalse(pi.Returning);
                Assert.IsNull(MatchFlow.CanPlay(s.M, me, Engine.C(D, cheap)), "1 ether now");
                Assert.IsTrue(b.HomeOf(cheap.uid, out home));
                Drag(pi, home.center, b.Layout.slotsBot[2].center);
                Assert.AreEqual(cheap.uid, me.field[0] != null ? me.field[0].uid : -1, "the field fills from the left (ActPlace packs)");
                Assert.AreEqual(CardSize.Field, b.Cards[cheap.uid].Size);
                Assert.IsFalse(pi.Returning);
                return;
            }
            Assert.Fail("no seed with a 1-cost unit in the first hand");
        }

        [Test]
        public void Click_SelectThenKeys_AndReadyAsks()
        {
            var (s, b, pi) = Setup(4);
            var me = s.M.players[0];
            var first = me.hand[0];
            Rect home; b.HomeOf(first.uid, out home);
            pi.PointerDown(home.center, false); pi.PointerUp(home.center);
            Assert.AreEqual(Sel.Hand(first.uid).ToString(), pi.Selected.ToString());
            Assert.IsTrue(pi.Focus.Visible, "selected card is shown large");
            Assert.AreEqual(first.id, pi.Focus.CardId);
            Rect raised; b.HomeOf(first.uid, out raised);
            Assert.AreEqual(home.y - BoardView.RaiseSel, raised.y, .01f, "selected card rises");
            pi.Key("escape");
            Assert.AreEqual(SelKind.None, pi.Selected.kind);
            Assert.IsFalse(pi.Focus.Visible);
            // 준비 완료: 결정이 없으면 먼저 묻는다(finishPrep). "돌아가서 결정화"면 판은 그대로
            pi.Tick(1);
            pi.Key("enter");
            Assert.IsTrue(pi.Ask.Open);
            Assert.AreEqual("아직 결정화하지 않았습니다", pi.Ask.Title);
            pi.Key("escape");
            Assert.IsFalse(pi.Ask.Open);
            Assert.AreEqual(NeedKind.Prep, s.Need.kind); Assert.AreEqual(0, s.Need.who);
            // "그대로 마치기"면 내 차례가 끝난다
            pi.Key("enter");
            pi.Ask.Choose(1);
            Assert.IsFalse(pi.Ctrl, "prep finished");
        }
    }
}
