using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Combat;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/spellorder/test.js — 같은 때 발동하는 마법은 공격 → 방어 → 공격 … 번갈아 (engine runCombatCore fire)
    public class SpellorderTests
    {
        static string Pick(string kind)
        {
            return AllCards.First(x => x.type == kind && !x.opening && (x.ops ?? new List<Data.OpDef>()).All(o => o.op == "mod" || o.op == "dmg")).id;
        }

        static List<string> Order(string[] aIds, string[] dIds)
        {
            var P = new[] { Side(0, aIds), Side(1, dIds) }; Prep(P);
            var uidOf = new Dictionary<int, string>();
            foreach (var p in P) foreach (var it in p.field) if (it != null) uidOf[it.uid] = (p.idx != 0 ? "D" : "A") + (p.field.IndexOf(it) + 1);
            var X = Ctx(P, 0, 1); Engine.RunCombatCore(X);
            return X.rec.Where(r => r.fx.reveal != null).Select(r => uidOf[r.fx.reveal.Value]).ToList();
        }

        [Fact]
        public void Run_SpellOrder()
        {
            LegacyKit.Run("spellorder", () =>
            {
                string A = Pick("atk"), Dd = Pick("def");
                Ok(A != null && Dd != null, $"공격 마법 {A} · 방어 마법 {Dd}");
                { var o = Order(new[] { A, A, "G2-01" }, new[] { Dd, "G2-01" }); Ok(string.Join(",", o) == "A1,D1,A2", "상대(공격) 마법 2 · 내(방어) 마법 1 → 공격 → 방어 → 공격: " + string.Join(",", o)); }
                { var o = Order(new[] { A, A, A, "G2-01" }, new[] { Dd, Dd, "G2-01" }); Ok(string.Join(",", o) == "A1,D1,A2,D2,A3", "공 3 · 방 2 → 번갈아: " + string.Join(",", o)); }
                { var o = Order(new[] { A, "G2-01" }, new[] { Dd, Dd, "G2-01" }); Ok(string.Join(",", o) == "A1,D1,D2", "공 1 · 방 2 → 공 · 방 · 방: " + string.Join(",", o)); }
                // 2026-11-22 효과가 여럿인 마법은 효과마다 기록이 한 수씩: 철골 해머 = 아군 방어 +1이 보인 수 다음에 상대 체력 −
                {
                    var P = new[] { Side(0, new[] { "US-B2-1", "B2-06", "B2-05" }), Side(1, new[] { "B3-42", "G3-34" }) }; Prep(P);
                    var rec = new List<Step>(); var X = Ctx(P, 0, 1, null, rec); var sp = P[0].field[0];
                    Engine.CastSpell(X, 0, sp, 1); Engine.Step(X, new Fx { spell = sp.id, shown = sp.uid }, 800);
                    System.Func<Regex, int> at = re => rec.FindIndex(r => r.floats.Any(f => re.IsMatch(f.text)));
                    int iBuff = at(new Regex(@"⛨\+1")), iHit = at(new Regex(@"^강철 −\d"));
                    Ok(iBuff >= 0 && iHit > iBuff && !rec[iBuff].floats.Any(f => new Regex("강철").IsMatch(f.text)), $"철골 해머: 방어 +1(수 {iBuff}) 다음 수에 강철 피해(수 {iHit})");
                }
            });
        }
    }
}
