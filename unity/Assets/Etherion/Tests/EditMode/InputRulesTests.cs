using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;

namespace Etherion.Client.Tests
{
    // 3단계 Task 7: 준비 단계 입력 규칙(WEB_BATTLE.md 3절 표 · 누르기 · 키)
    public class InputRulesTests
    {
        static GameData D { get { return DataBundle.Shared; } }

        internal sealed class FakeMain
        {
            readonly BlockingCollection<System.Action> q = new BlockingCollection<System.Action>();
            public void Post(System.Action a) { q.Add(a); }
            public bool PumpOne(int ms = 30000) { System.Action a; if (!q.TryTake(out a, ms)) return false; a(); return true; }
        }

        static MatchCfg Cfg(long seed)
        {
            var g = D.Manifest.groups;
            string g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 7 + 3) % g.Count)];
            SideCfg S(string name, string grp, bool ai) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of("normal") : JsNullable<string>.Null };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = S("A", g0, false), p1 = S("B", g1, true) };
        }

        // 사람(0번) 대 컴퓨터 판을 내 첫 준비 단계까지(멀리건 그대로, 코인은 "아니요", 전투는 바로 끝)
        internal static MatchSession MyPrep(long seed, FakeMain fm)
        {
            var s = new MatchSession(D, Cfg(seed), 0, who => new AiNormal(), fm.Post);
            s.Start();
            var sw = Stopwatch.StartNew();
            while (true)
            {
                Assert.Less(sw.ElapsedMilliseconds, 60000, "never reached my prep");
                var n = s.Need;
                if (n.kind == NeedKind.Prep && n.who == 0 && !s.AiThinking && s.PendingAiActs == null && s.Combat == null) return s;
                if (n.kind == NeedKind.Over) Assert.Fail("match ended before my prep");
                if (n.kind == NeedKind.Mulligan && n.who == 0) { s.Mulligan(new List<int>()); continue; }
                if (s.Combat != null) { while (s.Combat.Pending != null && s.Combat.PendingPlayer == 0) s.AnswerCoin(false); s.CombatDone(); continue; }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                if (s.AiThinking) { Assert.IsTrue(fm.PumpOne(), "think result never came"); continue; }
                Assert.Fail("stuck at " + n);
            }
        }

        Match m; Player me, op;
        int nextUid = 90000;

        [SetUp]
        public void Up()
        {
            var fm = new FakeMain();
            var s = MyPrep(4, fm);
            m = s.M.CloneLive(() => .5);    // 규칙만 본다 — 복제본을 마음대로 고쳐 경우를 만든다
            me = m.players[0]; op = m.players[1];
            Assert.AreEqual(0, MatchFlow.PrepIdx(m));
        }

        // 핸드에 카드 한 장(종류로 고름)을 넣고 돌려준다
        CardInst Give(string type)
        {
            var c = D.CARD_LIST.First(z => z.type == type);
            var it = new CardInst { uid = nextUid++, id = c.id };
            me.hand.Add(it);
            return it;
        }
        CardInst OnField(Player p, int slot, string type = "unit")
        {
            var c = D.CARD_LIST.First(z => z.type == type);
            var it = new CardInst { uid = nextUid++, id = c.id };
            p.field[slot] = it;
            return it;
        }
        static string S(PrepCommand c) { return c.ToString(); }

        // ── 끌어 놓기(3절 표) ──
        [Test]
        public void Drop_HandItem_OnSlot_Equips()
        {
            var it = Give("item"); OnField(me, 1);
            Assert.AreEqual("Equip(" + it.uid + ",1)", S(InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Slot(0, 1))));
        }

        [Test]
        public void Drop_HandUnit_OnFullSlot_Toasts()
        {
            var it = Give("unit"); OnField(me, 2);
            var c = InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Slot(0, 2));
            Assert.AreEqual(CmdKind.Toast, c.kind); Assert.AreEqual(InputRules.MsgNeedEmpty, c.text);
        }

        [Test]
        public void Drop_HandUnit_OnEmptySlot_Places_AndHandSpellOnFullSlot_Places()
        {
            var u = Give("unit"); me.field[3] = null;
            Assert.AreEqual("Place(" + u.uid + ",3)", S(InputRules.Drop(m, me, DragSrc.Hand(u.uid), Zone.Slot(0, 3))));
            var h = Give("hand"); OnField(me, 0);
            Assert.AreEqual("Place(" + h.uid + ",0)", S(InputRules.Drop(m, me, DragSrc.Hand(h.uid), Zone.Slot(0, 0))));
        }

        [Test]
        public void Drop_Hand_OnAltar_Crystal_OnPyre_Burn_OnEnemyZone_Nothing()
        {
            var it = Give("unit");
            Assert.AreEqual("Crystal(" + it.uid + ")", S(InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Altar(0))));
            Assert.AreEqual("BurnHand(" + it.uid + ")", S(InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Pyre(0))));
            Assert.AreEqual(CmdKind.None, InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Altar(1)).kind);
            Assert.AreEqual(CmdKind.None, InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Slot(1, 0)).kind);
            Assert.AreEqual(CmdKind.None, InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.None).kind);
            Assert.AreEqual(CmdKind.None, InputRules.Drop(m, me, DragSrc.Hand(it.uid), Zone.Hand(0)).kind, "reorder is PrepInput's job");
        }

        [Test]
        public void Drop_Field_OnOtherSlot_Moves_OnPyre_Burns()
        {
            var f = OnField(me, 0);
            Assert.AreEqual("Move(0,4)", S(InputRules.Drop(m, me, DragSrc.Field(0, f.uid), Zone.Slot(0, 4))));
            Assert.AreEqual(CmdKind.None, InputRules.Drop(m, me, DragSrc.Field(0, f.uid), Zone.Slot(0, 0)).kind, "same slot");
            Assert.AreEqual("BurnField(0)", S(InputRules.Drop(m, me, DragSrc.Field(0, f.uid), Zone.Pyre(0))));
            Assert.AreEqual(CmdKind.None, InputRules.Drop(m, me, DragSrc.Field(0, f.uid), Zone.Altar(0)).kind);
        }

        // ── 두 번 누르기(placeSelected) ──
        [Test]
        public void PlaceSelected_Item_Unit_FullField()
        {
            var item = Give("item");
            var c = InputRules.PlaceSelected(m, me, item.uid);
            Assert.AreEqual(CmdKind.Toast, c.kind);
            Assert.AreEqual(MatchFlow.CanPlay(m, me, Engine.C(D, item)) ?? InputRules.MsgItemPick, c.text);
            var u = Give("unit");
            for (int s = 0; s < me.field.Count; s++) me.field[s] = null;
            Assert.AreEqual("Place(" + u.uid + ",null)", S(InputRules.PlaceSelected(m, me, u.uid)));
            for (int s = 0; s < me.field.Count; s++) OnField(me, s);
            Assert.AreEqual(InputRules.MsgNoEmpty, InputRules.PlaceSelected(m, me, u.uid).text);
            var h = Give("hand");
            Assert.AreEqual("Place(" + h.uid + ",null)", S(InputRules.PlaceSelected(m, me, h.uid)), "hand spells need no empty slot");
        }

        // ── 한 번 누르기 ──
        [Test]
        public void Click_HandCard_TogglesSelect()
        {
            var it = Give("unit");
            Assert.AreEqual("Select(hand:" + it.uid + ")", S(InputRules.Click(m, me, true, Sel.None, Tap.HandCard, default(Zone), it.uid)));
            Assert.AreEqual(CmdKind.Deselect, InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.HandCard, default(Zone), it.uid).kind);
            Assert.AreEqual("Inspect(" + it.uid + ")", S(InputRules.Click(m, me, false, Sel.None, Tap.HandCard, default(Zone), it.uid)), "not my turn: look");
        }

        [Test]
        public void Click_SelectedHand_ThenMySlot()
        {
            var item = Give("item"); var unit = Give("unit");
            OnField(me, 0); me.field[1] = null;
            Assert.AreEqual("Equip(" + item.uid + ",0)", S(InputRules.Click(m, me, true, Sel.Hand(item.uid), Tap.Slot, Zone.Slot(0, 0))));
            Assert.AreEqual("Select(field:0)", S(InputRules.Click(m, me, true, Sel.Hand(unit.uid), Tap.Slot, Zone.Slot(0, 0))));
            Assert.AreEqual("Place(" + unit.uid + ",1)", S(InputRules.Click(m, me, true, Sel.Hand(unit.uid), Tap.Slot, Zone.Slot(0, 1))));
        }

        [Test]
        public void Click_SelectedField_NoClickMove()
        {
            OnField(me, 0); OnField(me, 2); me.field[1] = null;
            Assert.AreEqual(CmdKind.Deselect, InputRules.Click(m, me, true, Sel.Field(0), Tap.Slot, Zone.Slot(0, 0)).kind, "same slot");
            Assert.AreEqual(CmdKind.Deselect, InputRules.Click(m, me, true, Sel.Field(0), Tap.Slot, Zone.Slot(0, 1)).kind, "empty slot: no move");
            Assert.AreEqual("Select(field:2)", S(InputRules.Click(m, me, true, Sel.Field(0), Tap.Slot, Zone.Slot(0, 2))));
            Assert.AreEqual("Select(field:0)", S(InputRules.Click(m, me, true, Sel.None, Tap.Slot, Zone.Slot(0, 0))));
            Assert.AreEqual(CmdKind.None, InputRules.Click(m, me, true, Sel.None, Tap.Slot, Zone.Slot(0, 1)).kind);
        }

        [Test]
        public void Click_Targets_AltarPyre()
        {
            var it = Give("unit"); OnField(me, 0);
            Assert.AreEqual("Crystal(" + it.uid + ")", S(InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.Altar, Zone.Altar(0))));
            Assert.AreEqual(CmdKind.None, InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.Altar, Zone.Altar(1)).kind);
            Assert.AreEqual("BurnHand(" + it.uid + ")", S(InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.Pyre, Zone.Pyre(0))));
            Assert.AreEqual("BurnField(0)", S(InputRules.Click(m, me, true, Sel.Field(0), Tap.Pyre, Zone.Pyre(0))));
        }

        [Test]
        public void Click_Look_EnemySlot_Pyre_Empty()
        {
            var f = OnField(op, 1, "unit");
            Assert.AreEqual("Inspect(" + f.uid + ")", S(InputRules.Click(m, me, true, Sel.None, Tap.Slot, Zone.Slot(1, 1))));
            var mine = OnField(me, 3);
            Assert.AreEqual("Inspect(" + mine.uid + ")", S(InputRules.Click(m, me, false, Sel.None, Tap.Slot, Zone.Slot(0, 3))), "not my turn: look");
            op.burn.Add(D.CARD_LIST[0].id);
            Assert.AreEqual("Peek(" + D.CARD_LIST[0].id + ")", S(InputRules.Click(m, me, true, Sel.None, Tap.Pyre, Zone.Pyre(1))));
            Assert.AreEqual(CmdKind.Deselect, InputRules.Click(m, me, true, Sel.Field(3), Tap.Empty).kind);
            Assert.AreEqual(CmdKind.None, InputRules.Click(m, me, true, Sel.None, Tap.Empty).kind);
            // 숨은 상대 마법은 크게 보지 않는다(SpellHidden 그대로)
            var sp = OnField(op, 2, "atk");
            var c = InputRules.Click(m, me, true, Sel.None, Tap.Slot, Zone.Slot(1, 2));
            Assert.AreEqual(MatchFlow.SpellHidden(m, sp, op, 0) ? CmdKind.None : CmdKind.Inspect, c.kind);
        }

        [Test]
        public void Click_Buttons()
        {
            var it = Give("unit"); OnField(me, 0);
            Assert.AreEqual(CmdKind.Ready, InputRules.Click(m, me, true, Sel.None, Tap.Ready).kind);
            Assert.AreEqual(CmdKind.None, InputRules.Click(m, me, false, Sel.None, Tap.Ready).kind);
            Assert.AreEqual(CmdKind.Shuffle, InputRules.Click(m, me, true, Sel.None, Tap.Shuffle).kind);
            Assert.AreEqual("Place(" + it.uid + ",null)", S(InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.DoPlace)));
            Assert.AreEqual("Crystal(" + it.uid + ")", S(InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.DoCrystal)));
            Assert.AreEqual("BurnHand(" + it.uid + ")", S(InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.DoBurn)));
            Assert.AreEqual("BurnField(0)", S(InputRules.Click(m, me, true, Sel.Field(0), Tap.DoBurnField)));
            Assert.AreEqual(CmdKind.None, InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.DoBurnField).kind);
            Assert.AreEqual(CmdKind.Deselect, InputRules.Click(m, me, true, Sel.Hand(it.uid), Tap.DoCancel).kind);
        }

        // ── 키 ──
        [Test]
        public void Keys_NumberSelectsThenPlaces()
        {
            for (int s = 0; s < me.field.Count; s++) me.field[s] = null;
            var first = me.hand[0];
            Assert.AreEqual("Select(hand:" + first.uid + ")", S(InputRules.Key(m, me, true, Sel.None, "1", false)));
            Assert.AreEqual(S(InputRules.PlaceSelected(m, me, first.uid)), S(InputRules.Key(m, me, true, Sel.Hand(first.uid), "1", false)));
            if (me.hand.Count < 9) Assert.AreEqual(CmdKind.None, InputRules.Key(m, me, true, Sel.None, "9", false).kind, "no 9th card");
            Assert.AreEqual(CmdKind.None, InputRules.Key(m, me, false, Sel.None, "1", false).kind, "not my turn");
            Assert.AreEqual(CmdKind.None, InputRules.Key(m, me, true, Sel.None, "1", true).kind, "drawing");
        }

        [Test]
        public void Keys_SlotLetters_And_Actions()
        {
            var it = Give("unit"); OnField(me, 0); me.field[1] = null;
            Assert.AreEqual("Select(field:0)", S(InputRules.Key(m, me, true, Sel.None, "q", false)));
            Assert.AreEqual("Place(" + it.uid + ",1)", S(InputRules.Key(m, me, true, Sel.Hand(it.uid), "w", false)));
            Assert.AreEqual("Crystal(" + it.uid + ")", S(InputRules.Key(m, me, true, Sel.Hand(it.uid), "c", false)));
            Assert.AreEqual("BurnHand(" + it.uid + ")", S(InputRules.Key(m, me, true, Sel.Hand(it.uid), "x", false)));
            Assert.AreEqual("BurnField(0)", S(InputRules.Key(m, me, true, Sel.Field(0), "x", false)));
            Assert.AreEqual(CmdKind.Shuffle, InputRules.Key(m, me, true, Sel.None, "s", false).kind);
            Assert.AreEqual(CmdKind.Ready, InputRules.Key(m, me, true, Sel.None, "enter", false).kind);
            Assert.AreEqual(CmdKind.Deselect, InputRules.Key(m, me, false, Sel.Field(0), "escape", false).kind, "Esc works any time");
            Assert.AreEqual(CmdKind.None, InputRules.Key(m, me, true, Sel.None, "s", true).kind, "drawing blocks S");
        }

        // ── 준비 완료 확인 · 빛낼 곳 ──
        [Test]
        public void ReadyCheck_FollowsFinishPrep()
        {
            var want = MatchFlow.EtherTotal(m, me) <= 0 && me.crystals.Count == 0 && MatchFlow.CrysOpen(m, me) ? InputRules.ReadyAsk.NoCrystal
                : MatchFlow.Ether(m, me) < 0 ? InputRules.ReadyAsk.Upkeep : InputRules.ReadyAsk.None;
            Assert.AreEqual(want, InputRules.ReadyCheck(m, me));
            Assert.AreEqual(InputRules.ReadyAsk.NoCrystal, InputRules.ReadyCheck(m, me), "turn 1, essence 0, no crystal yet");
            me.crystals.Add(D.CARD_LIST[0].id);
            me.spent = MatchFlow.EtherTotal(m, me) + 2;
            Assert.AreEqual(InputRules.ReadyAsk.Upkeep, InputRules.ReadyCheck(m, me));
            me.spent = 0;
            Assert.AreEqual(InputRules.ReadyAsk.None, InputRules.ReadyCheck(m, me));
        }

        [Test]
        public void DropTargets_FollowCanPlay()
        {
            for (int k = 0; k < 6; k++) me.crystals.Add(D.CARD_LIST[0].id);   // 에테르 6
            var unit = me.hand.Select(h => h).FirstOrDefault(h => Engine.C(D, h).type == "unit" && MatchFlow.CanPlay(m, me, Engine.C(D, h)) == null) ?? Give("unit");
            for (int s = 0; s < me.field.Count; s++) me.field[s] = null;
            OnField(me, 2);
            var t = InputRules.DropTargets(m, me, DragSrc.Hand(unit.uid));
            bool can = MatchFlow.CanPlay(m, me, Engine.C(D, unit)) == null;
            CollectionAssert.AreEquivalent(can ? new[] { 0, 1, 3, 4 } : new int[0], t.slots.ToArray());
            Assert.IsTrue(t.pyre);
            Assert.AreEqual(MatchFlow.CrysOpen(m, me), t.altar);
            var f = InputRules.DropTargets(m, me, DragSrc.Field(2, me.field[2].uid));
            CollectionAssert.AreEquivalent(new[] { 0, 1, 3, 4 }, f.slots.ToArray());
            var item = Give("item");
            var it = InputRules.DropTargets(m, me, DragSrc.Hand(item.uid));
            var c = Engine.C(D, item);
            var hosts = MatchFlow.CanPlay(m, me, c) == null ? MatchFlow.EquipHosts(m, me, c).Select(h => h.s).ToArray() : new int[0];
            CollectionAssert.AreEquivalent(hosts, it.slots.ToArray());
        }
    }
}
