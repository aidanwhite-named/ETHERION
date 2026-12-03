using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 280–380 (기준 커밋 b7deed93): 계략 마법(핸드를 겨냥하는 마법) — lvOf · handUnits · modCard · backSlot · HAND_OPS의 run · ai ·
    // castHand · handSpellValue.
    //   준비 단계에서 내는 즉시 발동하고 소각장으로 간다(actPlace가 부른다). run이 돌려주는 글은 판 기록 글(m.mlog)이 있을 때만 만든다.
    //   ai(컴퓨터가 보는 값 — 레벨 단위, 0 이하면 쓰지 않음)와 handSpellValue는 컴퓨터(AiNormal · AiHard)가 쓴다.
    public static partial class MatchFlow
    {
        // 283 lvOf(it)
        static int LvOf(Match m, CardInst it) { return Engine.C(m.D, it).lv; }

        // 284 handUnits(p)
        static List<CardInst> HandUnits(Match m, Player p) { return p.hand.FindAll(it => Engine.C(m.D, it).type == "unit"); }

        // 285 handName(it): 「이름」(N레벨)
        static string HandName(Match m, CardInst it) { return "「" + Engine.C(m.D, it).name + "」(" + LvOf(m, it) + "레벨)"; }

        // 286–294 modCard(it, ch, src): 카드에 남는 스탯 변화(it.mod). 새겨진 표시(고정 · 버팀 · 눌림)가 막는 몫은 빼고, 바뀐 몫은 modBy에.
        //   돌려주는 글(기록 줄)은 "공격+1 방어 고정" 꼴
        static string ModCard(Match m, CardInst it, OrderedMap<string, int> ch, string src)
        {
            var c = Engine.C(m.D, it);
            var got = new OrderedMap<string, int>();
            var outs = new List<string>();
            if (it.mod == null) it.mod = new OrderedMap<string, int>();
            var pm = CardFns.PinModesOf(c);
            foreach (var kv in ch)
            {
                var k = kv.Key; var mo = pm.Get(k);
                if (mo == "L" || (mo == "U" && kv.Value < 0) || (mo == "D" && kv.Value > 0)) { outs.Add(m.D.T.STAT_KO[k] + " " + m.D.T.PIN_KO[mo]); continue; }
                int had;
                it.mod[k] = (it.mod.TryGetValue(k, out had) ? had : 0) + kv.Value;
                got[k] = kv.Value;
                outs.Add(m.D.T.STAT_KO[k] + CardFns.SgnNum(kv.Value));
            }
            if (got.Count > 0)
            {
                if (it.modBy == null) it.modBy = new List<ModBy>();
                it.modBy.Add(new ModBy { src = src ?? "", ch = got });
            }
            return string.Join(" ", outs);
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

        // 297–365 HAND_OPS[op.op].run(p, o, op, sp) — 결과 글(기록 줄 375). HAND_OPS에 없는 op는 null(372의 "" — 거른다).
        //   글은 판 기록을 받는 곳(m.mlog)이 있을 때만 만든다(없으면 ""가 아닌 아무 글 — 쓰이지 않는다)
        static string HandOpRun(Match m, Player p, Player o, OpDef op, CardInst sp)
        {
            bool say = m.mlog != null;
            switch (op.op)
            {
                case "swapLowHigh":   // 299–308 내 핸드에서 가장 낮은 레벨 ↔ 상대 핸드에서 가장 높은 레벨
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return "맞바꿀 카드가 없다";
                        int i = 0; for (int j = 0; j < p.hand.Count; j++) if (LvOf(m, p.hand[j]) < LvOf(m, p.hand[i])) i = j;
                        int k = 0; for (int j = 0; j < o.hand.Count; j++) if (LvOf(m, o.hand[j]) > LvOf(m, o.hand[k])) k = j;
                        var a = p.hand[i]; var b = o.hand[k]; p.hand[i] = b; o.hand[k] = a;
                        return say ? HandName(m, a) + " ↔ " + HandName(m, b) : "x";
                    }
                case "swapLeft":   // 310–313 내 핸드 맨 왼쪽 ↔ 상대 핸드 맨 왼쪽
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return "맞바꿀 카드가 없다";
                        var a = p.hand[0]; var b = o.hand[0]; p.hand[0] = b; o.hand[0] = a;
                        return say ? HandName(m, a) + " ↔ " + HandName(m, b) : "x";
                    }
                case "draw":   // 315 카드 n장 뽑기(생명 소모 없음)
                    {
                        int k = Draw(m, p, op.n != 0 ? op.n : 1, true);
                        return "카드 " + k + "장 뽑음";
                    }
                case "leftToBottom":   // 317 내 핸드 맨 왼쪽 카드 → 덱 맨 아래
                    {
                        if (p.hand.Count == 0) return "";
                        var it = p.hand[0]; p.hand.RemoveAt(0); p.deck.Insert(0, it.id);
                        return say ? HandName(m, it) + "을(를) 덱 맨 아래로" : "x";
                    }
                case "mirrorTwin":   // 319–332 상대 핸드에 이름이 같은 카드 2장 → 1장을 가져와 내 전장 맨 뒤에. 없으면 1장 뽑기
                    {
                        var it = MirrorPair(m, o);
                        if (it == null) { int k = Draw(m, p, 1, true); return "상대 핸드에 짝이 없다 — 카드 " + k + "장 뽑음"; }
                        o.hand.RemoveAt(o.hand.IndexOf(it));
                        var c = Engine.C(m.D, it); int s = BackSlot(p);
                        if (c.type == "item" || c.type == "hand" || s < 0) { p.hand.Add(it); return say ? HandName(m, it) + "을(를) 가져와 핸드에" : "x"; }
                        it.summoned = m.turn; p.field[s] = it;
                        if (c.type == "unit") { it.item = JsNullable<ItemInst>.Null; Engine.ResetTurn(m.D, it, false, Crules(m)); return say ? HandName(m, it) + "을(를) 가져와 " + (s + 1) + "번 칸에 소환" : "x"; }
                        return say ? HandName(m, it) + "을(를) 가져와 " + (s + 1) + "번 칸에 놓음 (이번 전투에 발동)" : "x";
                    }
                case "handMod":   // 334–348 상대 핸드 유닛의 스탯을 이 판 내내 바꾼다 { which: first|all, a, d, h }
                    {
                        var L = HandUnits(m, o); if (op.which != "all" && L.Count > 1) L = L.GetRange(0, 1);
                        if (L.Count == 0) return "상대 핸드에 유닛이 없다";
                        var ch = new OrderedMap<string, int>();
                        if (op.a != 0) ch["a"] = op.a;
                        if (op.d != 0) ch["d"] = op.d;
                        if (op.h != 0) ch["h"] = op.h;
                        var outs = new List<string>();
                        foreach (var it in L)
                        {
                            var t = ModCard(m, it, ch, sp != null ? Engine.C(m.D, sp).name : "");
                            if (Engine.PrintedStats(m.D, it).h <= 0) { o.hand.RemoveAt(o.hand.IndexOf(it)); o.burn.Add(it.id); if (say) outs.Add(HandName(m, it) + " 소각"); }
                            else if (say) outs.Add(HandName(m, it) + " " + t);
                        }
                        return say ? string.Join(", ", outs) : "x";
                    }
                case "handCurse":   // 350–359 상대 핸드 유닛에 [저주] { which: first|all, k, kind: fear|plague, n } — 전장에 오르면 resetTurn이 옮긴다
                    {
                        var all = HandUnits(m, o); var L = op.which == "all" ? all : all.GetRange(0, Math.Min(all.Count, op.k != 0 ? op.k : 1));
                        if (L.Count == 0) return "상대 핸드에 유닛이 없다";
                        var kd = Engine.A1CurseOf(op.kind);
                        if (kd == null) throw new InvalidOperationException("game.js:354 handCurse: unknown kind " + op.kind);
                        foreach (var it in L)
                        {
                            if (it.hc == null) it.hc = new OrderedMap<string, int>();
                            int had;
                            it.hc[op.kind] = (it.hc.TryGetValue(op.kind, out had) ? had : 0) + op.n;
                        }
                        if (!say) return "x";
                        var outs = new List<string>();
                        foreach (var it in L) outs.Add(HandName(m, it) + " [" + kd.ko + " " + it.hc[op.kind] + "]");
                        return string.Join(", ", outs);
                    }
                case "handBurn":   // 361–364 상대 핸드 무작위 n장 소각(판 난수)
                    {
                        int n = op.n != 0 ? op.n : 1;
                        var outs = new List<string>();
                        for (int i = 0; i < n && o.hand.Count > 0; i++)
                        {
                            int j = JsMath.FloorInt(m.GRand() * o.hand.Count);
                            var it = o.hand[j]; o.hand.RemoveAt(j); o.burn.Add(it.id);
                            if (say) outs.Add(HandName(m, it));
                        }
                        return say ? (outs.Count > 0 ? string.Join(", ", outs) + " 소각" : "상대 핸드가 비었다") : "x";
                    }
            }
            return null;
        }

        // 297–365 HAND_OPS[op.op].ai(p, o, op): 컴퓨터가 보는 값. HAND_OPS에 없는 op는 0(handSpellValue 380)
        static double HandOpAi(Match m, Player p, Player o, OpDef op)
        {
            switch (op.op)
            {
                case "swapLowHigh":   // 307 (상대 핸드 가장 높은 레벨 − 내 핸드 가장 낮은 레벨) × 0.8 − 0.8
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return 0;
                        int hi = LvOf(m, o.hand[0]); foreach (var it in o.hand) hi = Math.Max(hi, LvOf(m, it));
                        int lo = LvOf(m, p.hand[0]); foreach (var it in p.hand) lo = Math.Min(lo, LvOf(m, it));
                        return (hi - lo) * 0.8 - 0.8;
                    }
                case "swapLeft":   // 312
                    if (p.hand.Count == 0 || o.hand.Count == 0) return 0;
                    return (LvOf(m, o.hand[0]) - LvOf(m, p.hand[0])) * 0.4;
                case "draw":   // 315 덱이 3장 넘게 남았을 때만
                    return p.deck.Count > 3 ? 1.5 * (op.n != 0 ? op.n : 1) : -5;
                case "leftToBottom":   // 317 맨 왼쪽 카드가 지금 에테르 + 2보다 비쌀 때
                    return p.hand.Count > 0 && LvOf(m, p.hand[0]) > Ether(m, p) + 2 ? 0.4 : 0;
                case "mirrorTwin":   // 331 짝이 있으면 그 레벨 + 0.3, 없으면 1장 뽑기의 값
                    {
                        var it = MirrorPair(m, o);
                        return it != null ? LvOf(m, it) + 0.3 : (p.deck.Count > 3 ? 1.4 : -5);
                    }
                case "handMod":   // 347 모두면 장수 × 0.6, 하나면 그 유닛이 소각되는가
                    {
                        var L = HandUnits(m, o); if (L.Count == 0) return 0;
                        if (op.which == "all") return L.Count * 0.6;
                        var it = L[0];
                        return Engine.PrintedStats(m.D, it).h + op.h <= 0 ? LvOf(m, it) * 0.6 + 0.5 : 1.2;
                    }
                case "handCurse":   // 358 걸릴 장수 × (공포 n × 0.35 · 역병 0.9 + (n − 1) × 0.4)
                    {
                        int k = Math.Min(HandUnits(m, o).Count, op.which == "all" ? 99 : (op.k != 0 ? op.k : 1));
                        return k * (op.kind == "fear" ? op.n * 0.35 : 0.9 + (op.n - 1) * 0.4);
                    }
                case "handBurn":   // 363 2 + 상대 핸드 평균 레벨 × 0.15, 상대 핸드가 비면 −5
                    {
                        if (o.hand.Count == 0) return -5;
                        double sum = 0; foreach (var it in o.hand) sum += LvOf(m, it);
                        return 2 + sum / o.hand.Count * 0.15;
                    }
            }
            return 0;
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
            var res = new List<string>();
            foreach (var op in c.ops) { var r = HandOpRun(m, p, o, op, it); if (!string.IsNullOrEmpty(r)) res.Add(r); }
            p.burn.Add(it.id);
            if (m.leave != null) m.leave[it.uid] = "burn" + p.idx;
            if (m.mlog != null) Log(m, "✦ " + p.name + ": 「" + c.name + "」 — " + (res.Count > 0 ? string.Join(" · ", res) : JsStr(c.text)), "spell");   // 375
            return true;
        }

        // 380 handSpellValue(p, c): 계략 마법 하나의 값 = op마다 ai 값의 합 − 0.3 × 대가로 낼 생명
        public static double HandSpellValue(Match m, Player p, CardDef c)
        {
            var o = Opp(m, p);
            if (c.ops == null) throw new InvalidOperationException("game.js:380 handSpellValue: card " + c.id + " has no ops (JS TypeError)");
            double s = 0;
            foreach (var op in c.ops) s += HandOpAi(m, p, o, op);
            return s - 0.3 * (c.cost != null ? c.cost.life : 0);
        }
    }
}
