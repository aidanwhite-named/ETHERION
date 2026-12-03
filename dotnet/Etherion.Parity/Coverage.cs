using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Parity
{
    // R10 덮개: C#이 실제로 둔 판에서 센다 — 기록기 tools/oracle/record.js playMatch의 cov와 같은 정의(coverage.json cards · ops).
    //   cards: 진짜 전투가 시작될 때 전장에 있던 카드(유닛 · 마법 · 아이템 — CombatResult.start, record.js fieldIds)
    //          + castHand로 낸 계략 마법(record.js castHand 감싸개 — 참을 돌려준 것)
    //   ops:   전투에서 낸 마법의 op 가운데 SPELL_OPS인 것, 낼 때마다 op마다 1. 낸 마법 = castSpell 바로 뒤의 걸음 { spell, shown }:
    //          CombatCore(engine.js 778, dur 800) · echo(945, dur 420). 같은 꼴의 opBeat(548 — 한 마법의 op 사이, dur OP_BEAT_MS 650)는 낸 것이 아니라 뺀다.
    //          SPELL_OPS 밖에서 SPELL_OPS를 부르는 곳은 castSpellCore 한 곳(engine.js 466)이고, SPELL_OPS op에는 ifNeg · ifPrev가 없어 낸 마법의 SPELL_OPS op는 모두 불린다.
    //          conjure(960)도 dur 650이라 세지 않는다 — conjure는 활성 카드가 쓰지 않는 op라(R10) 판에 나오지 않는다.
    //          SPELL_OPS 함수가 다른 SPELL_OPS를 부르는 곳(g1Crouch → SPELL_OPS.pin, engine.js 2577 — 하나뿐)은 세지 않는다 — 기록기보다 적게 셀 수만 있다
    //   castHand: 판이 끝난 뒤 m.leave에서 "burn<편>"으로 떠난 계략 마법(type hand) — 그렇게 떠나는 길은 castHand와 actBurnHand뿐이다(MatchFlow).
    //          사람 쪽은 검산 기록(m.vlog — 둔 수만)에서 그 uid의 actPlace가 있으면 castHand, 컴퓨터는 actBurnHand를 부르지 않으므로 모두 castHand
    public sealed class Coverage
    {
        public readonly SortedDictionary<string, long> cards = new SortedDictionary<string, long>(StringComparer.Ordinal);
        public readonly SortedDictionary<string, long> ops = new SortedDictionary<string, long>(StringComparer.Ordinal);

        static void Bump(SortedDictionary<string, long> d, string k) { d.TryGetValue(k, out var n); d[k] = n + 1; }

        public void Combat(GameData D, CombatResult r)
        {
            if (r.start == null) throw new InvalidOperationException("CombatResult.start is null");
            foreach (var p in r.start)
                foreach (var it in p.field)
                    if (it != null) { Bump(cards, it.id); if (it.item.HasValue) Bump(cards, it.item.Value.id); }
            foreach (var s in r.steps)
            {
                if (s.fx == null || s.fx.spell == null || s.dur == Engine.OP_BEAT_MS) continue;
                var c = D.CARDS[s.fx.spell];
                if (c.ops != null) foreach (var op in c.ops) if (Engine.SPELL_OPS.ContainsKey(op.op)) Bump(ops, op.op);
            }
        }

        public void Hands(Match m)
        {
            foreach (var kv in m.leave)
            {
                if (kv.Value != "burn0" && kv.Value != "burn1") continue;
                var it = m.reg[kv.Key];
                if (m.D.CARDS[it.id].type != "hand") continue;
                var p = m.players[kv.Value == "burn0" ? 0 : 1];
                if (p.isAI != true)
                {
                    if (m.vlog == null) throw new InvalidOperationException("coverage needs the verify log (cfg.verify) to tell castHand from actBurnHand");
                    if (!m.vlog.Any(e => e.t == "act" && e.fn == "actPlace" && e.p == p.idx && e.a.Count > 0 && e.a[0] is int u && u == kv.Key)) continue;
                }
                Bump(cards, it.id);
            }
        }

        public void Add(Coverage o)
        {
            foreach (var kv in o.cards) { cards.TryGetValue(kv.Key, out var n); cards[kv.Key] = n + kv.Value; }
            foreach (var kv in o.ops) { ops.TryGetValue(kv.Key, out var n); ops[kv.Key] = n + kv.Value; }
        }

        // 덮개의 과녁: 활성 카드(CARD_LIST — 689) · 활성 카드의 ops에 이름이 있는 SPELL_OPS(68 — 나머지는 어떤 판으로도 부를 수 없다, R10)
        public static List<string> ActiveCards(GameData D) { return D.CARD_LIST.Select(c => c.id).OrderBy(x => x, StringComparer.Ordinal).ToList(); }

        public static List<string> ReachableOps(GameData D)
        {
            var named = new HashSet<string>(D.CARD_LIST.Where(c => c.ops != null).SelectMany(c => c.ops).Select(o => o.op));
            return Engine.SPELL_OPS.Keys.Where(named.Contains).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        public static List<string> UnreachableOps(GameData D)
        {
            var r = new HashSet<string>(ReachableOps(D));
            return Engine.SPELL_OPS.Keys.Where(k => !r.Contains(k)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        // 기록기의 coverage.json(record.js all — 맨 위 cards · ops = matches 묶음의 셈)과 견준다: 다른 곳의 글(같으면 빈 목록).
        //   열쇠(활성 카드 · SPELL_OPS · unreachableOps)가 같아야 하고 그 수는 꼭 같아야 한다. 활성 카드가 아닌 것(토큰 TK-… 등)은 기록기 addCov(421)가
        //   버리므로 견주지 않는다(C#의 cards에는 남는다 — 덮개의 과녁은 ActiveCards만 본다). 하나 다른 것: 기록기는 SPELL_OPS 함수를 감싸 세므로
        //   g1Crouch 안의 SPELL_OPS.pin(engine.js 2577)도 pin으로 센다 — C#의 pin은 기록기 − (g1Crouch 낸 수) 이상 · 기록기 이하면 같다고 본다
        public List<string> DiffRecorder(GameData D, string coverageJson)
        {
            var js = (OrderedMap<string, object>)StrictJson.Parse(coverageJson);
            var jc = (OrderedMap<string, object>)js["cards"]; var jo = (OrderedMap<string, object>)js["ops"];
            var diff = new List<string>();
            List<string> Keys(OrderedMap<string, object> m) { return m.Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal).ToList(); }
            if (!ActiveCards(D).SequenceEqual(Keys(jc))) diff.Add("cards keys ≠ active cards");
            if (!Engine.SPELL_OPS.Keys.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(Keys(jo))) diff.Add("ops keys ≠ SPELL_OPS");
            if (!((List<object>)js["unreachableOps"]).Cast<string>().OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(UnreachableOps(D))) diff.Add("unreachableOps ≠ C#");
            foreach (var kv in jc) { cards.TryGetValue(kv.Key, out var c); if (c != (long)(double)kv.Value) diff.Add("card " + kv.Key + ": recorder " + kv.Value + " · C# " + c); }
            ops.TryGetValue("g1Crouch", out var crouch);
            foreach (var kv in jo)
            {
                ops.TryGetValue(kv.Key, out var c); long want = (long)(double)kv.Value;
                bool ok = kv.Key == "pin" ? c <= want && c >= want - crouch : c == want;
                if (!ok) diff.Add("op " + kv.Key + ": recorder " + kv.Value + " · C# " + c);
            }
            return diff;
        }
    }
}
