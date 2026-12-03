using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/coin/test.js — 코인 다시 굴리기: 손해인 면에서만 묻는다 (js/game.js coinSwap · coinNeg · coinBad)
    // 2026-11-22 맞바꿈 코인(한 동전에 + · − 가 함께)은 공격할 때는 공격 몫, 방어할 때는 방어 · 체력 몫의 부호로 손해를 가린다
    public class CoinTests
    {
        static CoinPart Pt(string st, int v) { return new CoinPart { st = st, v = v }; }

        static CoinGroup G(bool heads, CoinPart[] parts, double p = 0.5, int g = 0) { return new CoinGroup { g = g, heads = heads, p = p, parts = parts.ToList() }; }

        // game.js decide()의 tails와 같은 셈 (who: "a" 공격하는 유닛 · "d" 방어하는 유닛)
        static List<int> Offered(IList<CoinGroup> groups, string who)
        {
            var r = new List<int>();
            for (int i = 0; i < groups.Count; i++) if (MatchFlow.CoinBad(groups[i], who) && groups[i].p > 0 && groups[i].p < 1) r.Add(i);
            return r;
        }

        static bool Asks(CoinPart[] parts, string who, bool heads) { return Offered(new[] { G(heads, parts) }, who).Count == 1; }

        static List<CoinGroup> GroupsOf(string id, bool heads)
        {
            var defs = Engine.CoinDefs(D, new CardInst { uid = 1, id = id });
            var cs = defs.Select(k => new ClashCoin { st = k.st, v = k.v, src = k.src, g = k.g, heads = heads, p = 0.5 }).ToList();
            return Engine.CoinGroups(null, cs);
        }

        static string Face(string id, string who)
        {
            var hs = Offered(GroupsOf(id, true), who); var ts = Offered(GroupsOf(id, false), who);
            return string.Concat(GroupsOf(id, true).Select((o, i) => MatchFlow.CoinSwap(o) ? (hs.Contains(i) == ts.Contains(i) ? "!" : hs.Contains(i) ? "앞" : "뒤") : ""));
        }

        [Fact]
        public void Run_Coin()
        {
            LegacyKit.Run("coin", () =>
            {
                // 순수 + · − 동전: 차례와 상관없이 + 동전은 뒷면, − 동전은 앞면에서만 묻는다 (예전 그대로)
                foreach (var who in new[] { "a", "d" })
                {
                    Ok(!Asks(new[] { Pt("a", 2) }, who, true) && Asks(new[] { Pt("a", 2) }, who, false), "pure + " + who);
                    Ok(Asks(new[] { Pt("h", -2) }, who, true) && !Asks(new[] { Pt("h", -2) }, who, false), "pure - " + who);
                }
                // 맞바꿈 코인: [이름, 묶인 값, 공격할 때 묻는 면, 방어할 때 묻는 면] (true = 앞면에서 묻는다)
                var SWAPS = new (string name, CoinPart[] parts, bool atkHeads, bool defHeads)[]
                {
                    ("드워프 방 +1 · 공 −1", new[] { Pt("d", 1), Pt("a", -1) }, true, false),
                    ("트롤 체 +2 · 공 −1", new[] { Pt("h", 2), Pt("a", -1) }, true, false),
                    ("고블린 공 +2 · 체 −1", new[] { Pt("a", 2), Pt("h", -1) }, false, true),
                    ("마족 공 +2 · 체 −2", new[] { Pt("a", 2), Pt("h", -2) }, false, true),
                    ("인어 방 +2 · 체 −1 (공격 몫 없음 → 합 +)", new[] { Pt("d", 2), Pt("h", -1) }, false, false),
                    ("방 +1 · 체 −1 (방어 몫 0 → 합 0 = + 동전처럼)", new[] { Pt("d", 1), Pt("h", -1) }, false, false),
                };
                foreach (var (name, parts, atkHeads, defHeads) in SWAPS)
                {
                    Ok(Asks(parts, "a", atkHeads) && !Asks(parts, "a", !atkHeads), name + " — 공격 차례");
                    Ok(Asks(parts, "d", defHeads) && !Asks(parts, "d", !defHeads), name + " — 방어 차례");
                }
                // 카드에 + 동전과 − 동전이 따로 있으면 동전마다 따로 본다 (이득인 면이 나온 동전은 묻지 않는다)
                Func<bool, bool, List<CoinGroup>> sep = (h0, h1) => new List<CoinGroup> { G(h0, new[] { Pt("a", 2) }), G(h1, new[] { Pt("d", -1) }, 0.5, 1) };
                Ok(Offered(sep(true, false), "a").Count == 0, "separate coins, both good");
                Ok(string.Join(",", Offered(sep(false, true), "d")) == "0,1", "separate coins, both bad");
                // 맞바꿈 동전 옆의 순수 동전: 공방 수호 골렘 꼴(방 +1 · 공 −1 / 공 +2 · 방 +1), 모두 앞면 → 공격 차례에는 맞바꿈 동전만
                var golem = new List<CoinGroup> { G(true, new[] { Pt("d", 1), Pt("a", -1) }), G(true, new[] { Pt("a", 2), Pt("d", 1) }, 0.5, 1) };
                Ok(string.Join(",", Offered(golem, "a")) == "0" && Offered(golem, "d").Count == 0, "swap coin next to pure coin");
                // 확률 0 · 100% 동전은 여전히 뺀다
                Ok(Offered(new[] { G(true, new[] { Pt("d", 1), Pt("a", -1) }, 1) }, "a").Count == 0, "fixed p");
                // 실제 카드: 맞바꿈 동전마다 차례별로 꼭 한 면에서만 묻는다
                var ids = AllCards.Where(c => c.co != null && c.co.Count > 0).Select(c => c.id).ToList();
                var rows = new List<string>();
                foreach (var id in ids)
                {
                    if (!GroupsOf(id, true).Any(MatchFlow.CoinSwap)) continue;
                    string a = Face(id, "a"), d = Face(id, "d");
                    Ok(a.Length == 1 && d.Length == 1 && a != "!" && d != "!", "card " + id);
                    rows.Add($"{id} {D.CARDS[id].name}: 공격 {a} · 방어 {d}");
                }
                // 강철 대장장이(방 +1 · 공 −1): 공격할 때는 앞면, 방어할 때는 뒷면에서 묻는다
                Ok(Face("B2-15", "a") == "앞" && Face("B2-15", "d") == "뒤", "강철 대장장이");
                Ok(rows.Count >= 16, "swap-coin cards " + rows.Count);
            });
        }
    }
}
