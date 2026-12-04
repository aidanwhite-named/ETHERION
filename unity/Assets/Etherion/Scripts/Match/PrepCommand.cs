using System.Collections.Generic;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Client
{
    // 3단계 Task 7: 준비 단계에서 화면 입력이 낳는 일 하나(WEB_BATTLE.md 3절).
    //   판을 바꾸는 것(Place … Reorder)은 Run이 MatchFlow로 하고, 나머지(고르기 · 크게 보기 · 알림 · 준비 완료)는 화면이 맡는다.
    public enum CmdKind { None, Place, Equip, Crystal, BurnHand, BurnField, Move, Shuffle, Reorder, Ready, Select, Deselect, Inspect, Peek, Toast }

    public enum SelKind { None, Hand, Field }

    // 고른 것(G.sel): 핸드 카드(uid) 또는 내 전장 칸(slot)
    public struct Sel
    {
        public SelKind kind; public int uid, slot;
        public static readonly Sel None = new Sel();
        public static Sel Hand(int uid) { return new Sel { kind = SelKind.Hand, uid = uid, slot = -1 }; }
        public static Sel Field(int slot) { return new Sel { kind = SelKind.Field, uid = -1, slot = slot }; }
        public bool IsHand { get { return kind == SelKind.Hand; } }
        public bool IsField { get { return kind == SelKind.Field; } }
        public override string ToString() { return kind == SelKind.Hand ? "hand:" + uid : kind == SelKind.Field ? "field:" + slot : "none"; }
    }

    public sealed class PrepCommand
    {
        public CmdKind kind;
        public int uid = -1, from = -1, to = -1;
        public int? slot;
        public List<int> uids;
        public string text;       // Toast 글 · Peek 카드 id
        public Sel sel;           // Select가 고르는 것

        public static readonly PrepCommand Nothing = new PrepCommand { kind = CmdKind.None };
        public static PrepCommand Place(int uid, int? slot) { return new PrepCommand { kind = CmdKind.Place, uid = uid, slot = slot }; }
        public static PrepCommand Equip(int uid, int slot) { return new PrepCommand { kind = CmdKind.Equip, uid = uid, slot = slot }; }
        public static PrepCommand Crystal(int uid) { return new PrepCommand { kind = CmdKind.Crystal, uid = uid }; }
        public static PrepCommand BurnHand(int uid) { return new PrepCommand { kind = CmdKind.BurnHand, uid = uid }; }
        public static PrepCommand BurnField(int slot) { return new PrepCommand { kind = CmdKind.BurnField, slot = slot }; }
        public static PrepCommand Move(int from, int to) { return new PrepCommand { kind = CmdKind.Move, from = from, to = to }; }
        public static PrepCommand Shuffle() { return new PrepCommand { kind = CmdKind.Shuffle }; }
        public static PrepCommand Reorder(List<int> uids) { return new PrepCommand { kind = CmdKind.Reorder, uids = uids }; }
        public static PrepCommand Ready() { return new PrepCommand { kind = CmdKind.Ready }; }
        public static PrepCommand Select(Sel s) { return new PrepCommand { kind = CmdKind.Select, sel = s }; }
        public static PrepCommand Deselect() { return new PrepCommand { kind = CmdKind.Deselect }; }
        public static PrepCommand Inspect(int uid) { return new PrepCommand { kind = CmdKind.Inspect, uid = uid }; }
        public static PrepCommand Peek(string cardId) { return new PrepCommand { kind = CmdKind.Peek, text = cardId }; }
        public static PrepCommand Toast(string text) { return new PrepCommand { kind = CmdKind.Toast, text = text }; }

        // 판을 바꾸는 명령인가(MatchSession.Act로 보낼 것)
        public bool ChangesMatch { get { return kind >= CmdKind.Place && kind <= CmdKind.Reorder; } }

        // 판에 적용. 둘 수 없으면 거짓이고 판은 그대로(MatchFlow act*의 약속)
        public bool Run(Match m, Player p)
        {
            switch (kind)
            {
                case CmdKind.Place: return MatchFlow.ActPlace(m, p, uid, slot);
                case CmdKind.Equip: return MatchFlow.ActEquip(m, p, uid, slot.Value);
                case CmdKind.Crystal: return MatchFlow.ActCrystal(m, p, uid);
                case CmdKind.BurnHand: return MatchFlow.ActBurnHand(m, p, uid);
                case CmdKind.BurnField: return MatchFlow.ActBurnField(m, p, slot.Value);
                case CmdKind.Move: return MatchFlow.ActMove(m, p, from, to);
                case CmdKind.Shuffle: return MatchFlow.ActShuffle(m, p);
                case CmdKind.Reorder: MatchFlow.Reorder(m, p, uids); return true;
                default: return false;
            }
        }

        public override string ToString()
        {
            switch (kind)
            {
                case CmdKind.Place: return "Place(" + uid + "," + (slot.HasValue ? slot.Value.ToString() : "null") + ")";
                case CmdKind.Equip: return "Equip(" + uid + "," + slot + ")";
                case CmdKind.Crystal: return "Crystal(" + uid + ")";
                case CmdKind.BurnHand: return "BurnHand(" + uid + ")";
                case CmdKind.BurnField: return "BurnField(" + slot + ")";
                case CmdKind.Move: return "Move(" + from + "," + to + ")";
                case CmdKind.Reorder: return "Reorder(" + string.Join(",", uids) + ")";
                case CmdKind.Select: return "Select(" + sel + ")";
                case CmdKind.Inspect: return "Inspect(" + uid + ")";
                case CmdKind.Peek: return "Peek(" + text + ")";
                case CmdKind.Toast: return "Toast(" + text + ")";
                default: return kind.ToString();
            }
        }
    }
}
