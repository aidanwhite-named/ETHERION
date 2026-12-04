using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Client
{
    // 3단계 Task 7: 준비 단계 입력 규칙(순수) — 끌어 놓기 · 누르기 · 두 번 누르기 · 키 → PrepCommand.
    //   웹 onPointerUp GJ:4782 · onBoardClick GJ:4863 · placeSelected GJ:1326 · keydown GJ:1450 그대로(WEB_BATTLE.md 3절).
    //   ctrl = 지금 내 준비 차례이고 입력을 받을 때(G.control === me.idx && !G.handoff).
    public enum ZoneKind { None, Slot, Altar, Pyre, Hand }

    // 놓는 곳 · 누른 곳: 칸(owner · slot) · 에테르 제단(owner) · 소각장(owner) · 핸드 안
    public struct Zone
    {
        public ZoneKind kind; public int owner, slot;
        public static readonly Zone None = new Zone { kind = ZoneKind.None, owner = -1, slot = -1 };
        public static Zone Slot(int owner, int slot) { return new Zone { kind = ZoneKind.Slot, owner = owner, slot = slot }; }
        public static Zone Altar(int owner) { return new Zone { kind = ZoneKind.Altar, owner = owner, slot = -1 }; }
        public static Zone Pyre(int owner) { return new Zone { kind = ZoneKind.Pyre, owner = owner, slot = -1 }; }
        public static Zone Hand(int owner) { return new Zone { kind = ZoneKind.Hand, owner = owner, slot = -1 }; }
        public override string ToString() { return kind + (owner >= 0 ? ":" + owner : "") + (slot >= 0 ? "/" + slot : ""); }
    }

    // 끄는 것: 핸드 카드(uid) 또는 내 전장 카드(slot)
    public struct DragSrc
    {
        public bool fromHand; public int uid, slot;
        public static DragSrc Hand(int uid) { return new DragSrc { fromHand = true, uid = uid, slot = -1 }; }
        public static DragSrc Field(int slot, int uid) { return new DragSrc { fromHand = false, uid = uid, slot = slot }; }
    }

    // 누른 것(data-act)
    public enum Tap { HandCard, Slot, Altar, Pyre, Empty, Ready, Shuffle, DoPlace, DoCrystal, DoBurn, DoBurnField, DoCancel }

    public static class InputRules
    {
        public const float DragThreshold = 6;             // 1600×720 단위(onPointerMove 6px)
        public const int DblMouseMs = 420, DblTouchMs = 300;
        public const int ReadyGuardZoomMs = 650, ReadyGuardCtrlMs = 450;
        public const int BackMs = 300;                    // 놓을 수 없을 때 카드가 돌아가는 시간(FT.back)
        public static readonly string[] SlotKeys = { "q", "w", "e", "r", "t" };

        public const string MsgNeedEmpty = "빈 칸에 올려 주세요.";
        public const string MsgNoEmpty = "빈 전장이 없습니다.";
        public const string MsgItemPick = "아이템은 장착할 유닛을 골라야 합니다. 빛나는 유닛 위로 끌어다 놓거나 칸 단축키(Q~T)로 고르세요.";

        static CardDef Def(Match m, CardInst it) { return Engine.C(m.D, it); }
        static CardInst InHand(Player me, int uid) { return me.hand.FirstOrDefault(x => x.uid == uid); }

        // 끌어 놓기(onPointerUp GJ:4800-4818). 다른 사람의 구역 · 구역 없음은 None(카드가 돌아간다)
        public static PrepCommand Drop(Match m, Player me, DragSrc src, Zone dst)
        {
            if (dst.kind == ZoneKind.None) return PrepCommand.Nothing;
            if (src.fromHand)
            {
                var it = InHand(me, src.uid); if (it == null) return PrepCommand.Nothing;
                if (dst.kind == ZoneKind.Hand) return PrepCommand.Nothing;   // 핸드 안 순서 바꾸기는 PrepInput이 Reorder로(놓은 자리 계산이 화면 몫)
                if (dst.owner != me.idx) return PrepCommand.Nothing;
                var c = Def(m, it);
                switch (dst.kind)
                {
                    case ZoneKind.Slot:
                        if (c.type == "item") return PrepCommand.Equip(it.uid, dst.slot);
                        if (me.field[dst.slot] != null && c.type != "hand") return PrepCommand.Toast(MsgNeedEmpty);
                        return PrepCommand.Place(it.uid, dst.slot);
                    case ZoneKind.Altar: return PrepCommand.Crystal(it.uid);
                    case ZoneKind.Pyre: return PrepCommand.BurnHand(it.uid);
                }
                return PrepCommand.Nothing;
            }
            if (dst.owner != me.idx) return PrepCommand.Nothing;
            if (dst.kind == ZoneKind.Slot && dst.slot != src.slot) return PrepCommand.Move(src.slot, dst.slot);
            if (dst.kind == ZoneKind.Pyre) return PrepCommand.BurnField(src.slot);
            return PrepCommand.Nothing;
        }

        // 두 번 누르기 · 같은 숫자 키 두 번(placeSelected GJ:1326)
        public static PrepCommand PlaceSelected(Match m, Player me, int uid)
        {
            var it = InHand(me, uid); if (it == null) return PrepCommand.Nothing;
            var c = Def(m, it);
            if (c.type == "item")
            {
                var why = MatchFlow.CanPlay(m, me, c);
                return PrepCommand.Toast(why ?? MsgItemPick);
            }
            if (c.type != "hand" && !me.field.Contains(null)) return PrepCommand.Toast(MsgNoEmpty);
            return PrepCommand.Place(uid, null);
        }

        // 한 번 누르기(onBoardClick GJ:4863-4962). 두 번 누르기 판단(시간)은 PrepInput이 하고 PlaceSelected를 부른다.
        //   zone: Slot · Altar · Pyre일 때 누른 구역, uid: HandCard일 때 누른 카드
        public static PrepCommand Click(Match m, Player me, bool ctrl, Sel sel, Tap tap, Zone zone = default(Zone), int uid = -1)
        {
            switch (tap)
            {
                case Tap.DoCancel: return PrepCommand.Deselect();
                case Tap.Empty: return sel.kind != SelKind.None ? PrepCommand.Deselect() : PrepCommand.Nothing;
            }
            // 상대 칸이나 내 차례가 아닐 때의 칸: 크게 보기(숨은 마법은 아님)
            if (tap == Tap.Slot && (!ctrl || zone.owner != me.idx))
            {
                var p = m.players[zone.owner]; var it = p.field[zone.slot];
                if (it != null && !MatchFlow.SpellHidden(m, it, p, me.idx)) return PrepCommand.Inspect(it.uid);
                return PrepCommand.Nothing;
            }
            // 소각장 맨 위 크게 보기(내가 버릴 것을 고르지 않았을 때)
            if (tap == Tap.Pyre && !(ctrl && sel.kind != SelKind.None && zone.owner == me.idx))
            {
                var bp = m.players[zone.owner];
                return bp.burn.Count > 0 ? PrepCommand.Peek(bp.burn[bp.burn.Count - 1]) : PrepCommand.Nothing;
            }
            if (tap == Tap.HandCard && !ctrl) return InHand(me, uid) != null ? PrepCommand.Inspect(uid) : PrepCommand.Nothing;
            if (!ctrl) return PrepCommand.Nothing;

            switch (tap)
            {
                case Tap.Ready: return PrepCommand.Ready();
                case Tap.Shuffle: return PrepCommand.Shuffle();
                case Tap.HandCard:
                    if (InHand(me, uid) == null) return PrepCommand.Nothing;
                    return sel.IsHand && sel.uid == uid ? PrepCommand.Deselect() : PrepCommand.Select(Sel.Hand(uid));   // pickHand 토글
                case Tap.DoPlace: return sel.IsHand ? PrepCommand.Place(sel.uid, null) : PrepCommand.Nothing;
                case Tap.DoCrystal: return sel.IsHand ? PrepCommand.Crystal(sel.uid) : PrepCommand.Nothing;
                case Tap.DoBurn: return sel.IsHand ? PrepCommand.BurnHand(sel.uid) : PrepCommand.Nothing;
                case Tap.DoBurnField: return sel.IsField ? PrepCommand.BurnField(sel.slot) : PrepCommand.Nothing;
                case Tap.Slot:
                {
                    int s = zone.slot;
                    if (sel.IsHand)
                    {
                        var hc = InHand(me, sel.uid);
                        if (hc != null && Def(m, hc).type == "item") return PrepCommand.Equip(sel.uid, s);
                        if (me.field[s] != null) return PrepCommand.Select(Sel.Field(s));
                        return PrepCommand.Place(sel.uid, s);
                    }
                    if (sel.IsField)
                    {
                        // 눌러서 옮기기는 없다(GJ:4949) — 같은 칸 · 빈 칸이면 풀리고, 다른 찬 칸이면 그것을 고른다
                        if (sel.slot == s || me.field[s] == null) return PrepCommand.Deselect();
                        return PrepCommand.Select(Sel.Field(s));
                    }
                    return me.field[s] != null ? PrepCommand.Select(Sel.Field(s)) : PrepCommand.Nothing;
                }
                case Tap.Altar:
                    return zone.owner == me.idx && sel.IsHand ? PrepCommand.Crystal(sel.uid) : PrepCommand.Nothing;
                case Tap.Pyre:
                    if (zone.owner != me.idx) return PrepCommand.Nothing;
                    if (sel.IsHand) return PrepCommand.BurnHand(sel.uid);
                    if (sel.IsField) return PrepCommand.BurnField(sel.slot);
                    return PrepCommand.Nothing;
            }
            return PrepCommand.Nothing;
        }

        // 키(keydown GJ:1450-1476). key는 소문자 한 글자 또는 "enter" · "escape". handLocked = 드로우 연출 중
        //   숫자 키는 핸드 자리 번호(Unity 핸드는 p.hand 차례로 놓으므로 p.hand[k−1])
        public static PrepCommand Key(Match m, Player me, bool ctrl, Sel sel, string key, bool handLocked)
        {
            if (key == "escape") return PrepCommand.Deselect();
            if (!ctrl) return PrepCommand.Nothing;
            if (handLocked && key.Length == 1 && ("123456789sxc".IndexOf(key[0]) >= 0)) return PrepCommand.Nothing;
            if (key.Length == 1 && key[0] >= '1' && key[0] <= '9')
            {
                int i = key[0] - '1';
                if (i >= me.hand.Count) return PrepCommand.Nothing;
                var it = me.hand[i];
                if (sel.IsHand && sel.uid == it.uid) return PlaceSelected(m, me, it.uid);
                return PrepCommand.Select(Sel.Hand(it.uid));
            }
            int si = System.Array.IndexOf(SlotKeys, key);
            if (si >= 0) return si < me.field.Count ? Click(m, me, ctrl, sel, Tap.Slot, Zone.Slot(me.idx, si)) : PrepCommand.Nothing;
            if (key == "c") return sel.IsHand ? PrepCommand.Crystal(sel.uid) : PrepCommand.Nothing;
            if (key == "x") return sel.IsHand ? PrepCommand.BurnHand(sel.uid) : sel.IsField ? PrepCommand.BurnField(sel.slot) : PrepCommand.Nothing;
            if (key == "s") return PrepCommand.Shuffle();
            if (key == "enter") return PrepCommand.Ready();
            return PrepCommand.Nothing;
        }

        // 준비 완료 전에 물을 것(finishPrep GJ:4978-4992): null = 바로 마침
        public enum ReadyAsk { None, NoCrystal, Upkeep }
        public static ReadyAsk ReadyCheck(Match m, Player me)
        {
            if (MatchFlow.EtherTotal(m, me) <= 0 && me.crystals.Count == 0 && MatchFlow.CrysOpen(m, me)) return ReadyAsk.NoCrystal;
            if (MatchFlow.Ether(m, me) < 0) return ReadyAsk.Upkeep;
            return ReadyAsk.None;
        }

        // 끄는 동안 빛낼 곳(.valid · .valid-equip · .valid-move): 칸 번호 · 제단 · 소각장
        public struct Targets { public HashSet<int> slots; public bool altar, pyre; }
        public static Targets DropTargets(Match m, Player me, DragSrc src)
        {
            var t = new Targets { slots = new HashSet<int>() };
            int n = me.field.Count;
            if (src.fromHand)
            {
                var it = InHand(me, src.uid); if (it == null) return t;
                var c = Def(m, it);
                bool can = MatchFlow.CanPlay(m, me, c) == null;
                if (c.type == "item") { if (can) foreach (var h in MatchFlow.EquipHosts(m, me, c)) t.slots.Add(h.s); }
                else if (can) for (int s = 0; s < n; s++) if (me.field[s] == null || c.type == "hand") t.slots.Add(s);
                t.altar = MatchFlow.CrysOpen(m, me);
                t.pyre = true;
            }
            else
            {
                for (int s = 0; s < n; s++) if (s != src.slot) t.slots.Add(s);
                t.pyre = true;
            }
            return t;
        }

        // 막는 까닭 글(알림): 판이 거절한 행동에 붙인다. 모르면 null
        public static string WhyRefused(Match m, Player me, PrepCommand c)
        {
            switch (c.kind)
            {
                case CmdKind.Place:
                case CmdKind.Equip:
                {
                    var it = InHand(me, c.uid); return it == null ? null : MatchFlow.CanPlay(m, me, Def(m, it));
                }
                case CmdKind.Shuffle: return MatchFlow.ShuffleBlock(me);
                case CmdKind.Crystal:
                    if (MatchFlow.CrysLeft(me) <= 0) return "이번 턴에는 더 결정화할 수 없습니다.";
                    if (me.crystals.Count >= m.D.RULES.maxCrystals) return "결정이 최대입니다.";
                    return null;
            }
            return null;
        }
    }
}
