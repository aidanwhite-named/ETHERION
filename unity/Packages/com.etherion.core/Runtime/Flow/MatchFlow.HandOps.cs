using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 280–379 (기준 커밋 b7deed93): 계략 마법(핸드를 겨냥하는 마법) — lvOf · handUnits · modCard · backSlot · HAND_OPS의 run · castHand.
    //   준비 단계에서 내는 즉시 발동하고 소각장으로 간다(actPlace가 부른다). run이 돌려주는 글(기록 · 알림)은 만들지 않는다.
    //   handName(285)은 글만 만들어 옮기지 않는다.
    public static partial class MatchFlow
    {
        // 283 lvOf(it)
        static int LvOf(Match m, CardInst it) { return Engine.C(m.D, it).lv; }

        // 284 handUnits(p)
        static List<CardInst> HandUnits(Match m, Player p) { return p.hand.FindAll(it => Engine.C(m.D, it).type == "unit"); }

        // 286–294 modCard(it, ch, src): 카드에 남는 스탯 변화(it.mod). 새겨진 표시(고정 · 버팀 · 눌림)가 막는 몫은 빼고, 바뀐 몫은 modBy에
        static void ModCard(Match m, CardInst it, OrderedMap<string, int> ch, string src)
        {
            var c = Engine.C(m.D, it);
            var got = new OrderedMap<string, int>();
            if (it.mod == null) it.mod = new OrderedMap<string, int>();
            var pm = CardFns.PinModesOf(c);
            foreach (var kv in ch)
            {
                var k = kv.Key; var mo = pm.Get(k);
                if (mo == "L" || (mo == "U" && kv.Value < 0) || (mo == "D" && kv.Value > 0)) continue;
                int had;
                it.mod[k] = (it.mod.TryGetValue(k, out had) ? had : 0) + kv.Value;
                got[k] = kv.Value;
            }
            if (got.Count > 0)
            {
                if (it.modBy == null) it.modBy = new List<ModBy>();
                it.modBy.Add(new ModBy { src = src ?? "", ch = got });
            }
        }

        // 296 backSlot(p): 마지막 카드 바로 다음 칸. 마지막 칸까지 차 있으면 가장 뒤의 빈 칸, 빈 칸이 없으면 −1
        static int BackSlot(Player p)
        {
            int s = -1;
            for (int i = 0; i < p.field.Count; i++) if (p.field[i] != null) s = i;
            s += 1;
            if (s >= p.field.Count) s = p.field.LastIndexOf(null);
            return s;
        }

        // 297–365 HAND_OPS[op.op].run(p, o, op, sp) — 있으면 true(돌려주는 글은 기록 · 알림이라 만들지 않는다)
        static bool HandOpRun(Match m, Player p, Player o, OpDef op, CardInst sp)
        {
            switch (op.op)
            {
                case "swapLowHigh":   // 299–308 내 핸드에서 가장 낮은 레벨 ↔ 상대 핸드에서 가장 높은 레벨
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return true;
                        int i = 0; for (int j = 0; j < p.hand.Count; j++) if (LvOf(m, p.hand[j]) < LvOf(m, p.hand[i])) i = j;
                        int k = 0; for (int j = 0; j < o.hand.Count; j++) if (LvOf(m, o.hand[j]) > LvOf(m, o.hand[k])) k = j;
                        var a = p.hand[i]; var b = o.hand[k]; p.hand[i] = b; o.hand[k] = a;
                        return true;
                    }
                case "swapLeft":   // 310–313 내 핸드 맨 왼쪽 ↔ 상대 핸드 맨 왼쪽
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return true;
                        var a = p.hand[0]; var b = o.hand[0]; p.hand[0] = b; o.hand[0] = a;
                        return true;
                    }
                case "draw":   // 315 카드 n장 뽑기(생명 소모 없음)
                    Draw(m, p, op.n != 0 ? op.n : 1, true);
                    return true;
                case "leftToBottom":   // 317 내 핸드 맨 왼쪽 카드 → 덱 맨 아래
                    {
                        if (p.hand.Count == 0) return true;
                        var it = p.hand[0]; p.hand.RemoveAt(0); p.deck.Insert(0, it.id);
                        return true;
                    }
                case "mirrorTwin":   // 319–332 상대 핸드에 이름이 같은 카드 2장 → 1장을 가져와 내 전장 맨 뒤에. 없으면 1장 뽑기
                    {
                        var it = MirrorPair(m, o);
                        if (it == null) { Draw(m, p, 1, true); return true; }
                        o.hand.RemoveAt(o.hand.IndexOf(it));
                        var c = Engine.C(m.D, it); int s = BackSlot(p);
                        if (c.type == "item" || c.type == "hand" || s < 0) { p.hand.Add(it); return true; }
                        it.summoned = m.turn; p.field[s] = it;
                        if (c.type == "unit") { it.item = JsNullable<ItemInst>.Null; Engine.ResetTurn(m.D, it, false, Crules(m)); }
                        return true;
                    }
                case "handMod":   // 334–348 상대 핸드 유닛의 스탯을 이 판 내내 바꾼다 { which: first|all, a, d, h }
                    {
                        var L = HandUnits(m, o); if (op.which != "all" && L.Count > 1) L = L.GetRange(0, 1);
                        if (L.Count == 0) return true;
                        var ch = new OrderedMap<string, int>();
                        if (op.a != 0) ch["a"] = op.a;
                        if (op.d != 0) ch["d"] = op.d;
                        if (op.h != 0) ch["h"] = op.h;
                        foreach (var it in L)
                        {
                            ModCard(m, it, ch, sp != null ? Engine.C(m.D, sp).name : "");
                            if (Engine.PrintedStats(m.D, it).h <= 0) { o.hand.RemoveAt(o.hand.IndexOf(it)); o.burn.Add(it.id); }
                        }
                        return true;
                    }
                case "handCurse":   // 350–359 상대 핸드 유닛에 [저주] { which: first|all, k, kind: fear|plague, n } — 전장에 오르면 resetTurn이 옮긴다
                    {
                        var all = HandUnits(m, o); var L = op.which == "all" ? all : all.GetRange(0, Math.Min(all.Count, op.k != 0 ? op.k : 1));
                        if (L.Count == 0) return true;
                        if (Engine.A1CurseOf(op.kind) == null) throw new InvalidOperationException("game.js:354 handCurse: unknown kind " + op.kind);
                        foreach (var it in L)
                        {
                            if (it.hc == null) it.hc = new OrderedMap<string, int>();
                            int had;
                            it.hc[op.kind] = (it.hc.TryGetValue(op.kind, out had) ? had : 0) + op.n;
                        }
                        return true;
                    }
                case "handBurn":   // 361–364 상대 핸드 무작위 n장 소각(판 난수)
                    {
                        int n = op.n != 0 ? op.n : 1;
                        for (int i = 0; i < n && o.hand.Count > 0; i++)
                        {
                            int j = JsMath.FloorInt(m.GRand() * o.hand.Count);
                            var it = o.hand[j]; o.hand.RemoveAt(j); o.burn.Add(it.id);
                        }
                        return true;
                    }
            }
            return false;
        }

        // 320 mirrorTwin.pair(o): 이름이 둘 이상인 상대 핸드 카드 가운데 레벨이 가장 높은 것(같으면 앞의 것)
        static CardInst MirrorPair(Match m, Player o)
        {
            var cnt = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var it in o.hand) { var nm = Engine.C(m.D, it).name; int had; cnt[nm] = (cnt.TryGetValue(nm, out had) ? had : 0) + 1; }
            var L = o.hand.FindAll(it => cnt[Engine.C(m.D, it).name] >= 2);
            JsSort.Stable(L, (a, b) => LvOf(m, b) - LvOf(m, a));
            return L.Count > 0 ? L[0] : null;
        }

        // 366–379 castHand(p, i): 계략 마법 — 내는 즉시 발동하고 소각장으로
        static bool CastHand(Match m, Player p, int i)
        {
            var it = p.hand[i]; var c = Engine.C(m.D, it); var o = Opp(m, p);
            p.hand.RemoveAt(i);
            p.spent = P0(p.spent) + CostOf(m, c); p.committed = true;
            if (c.cost != null && c.cost.life != 0) p.life -= c.cost.life;
            if (c.cost != null && c.cost.ether != 0) p.reload += c.cost.ether;
            if (c.ops == null) throw new InvalidOperationException("game.js:372 castHand: card " + c.id + " has no ops (JS TypeError)");
            foreach (var op in c.ops) HandOpRun(m, p, o, op, it);
            p.burn.Add(it.id);
            if (m.leave != null) m.leave[it.uid] = "burn" + p.idx;
            return true;
        }
    }
}
