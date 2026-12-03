using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/upkeep/test.js — 2026-11-29 유지비는 턴 시작에 낸다: 그 턴에 유닛이 사라져도(소각 · 쓰러짐) 에테르가 돌아오지 않는다
    public class UpkeepTests
    {
        [Fact]
        public void Run_Upkeep()
        {
            LegacyKit.Run("upkeep", () =>
            {
                var gs = D.STARTER_DECKS.Select(kv => kv.Key).ToList();
                var m = MatchFlow.Start(D, new MatchCfg
                {
                    mode = "ai", speed = 0, headless = true, seed = 7,
                    p0 = new SideCfg { name = "A", group = gs[0], cards = D.STARTER_DECKS[gs[0]] },
                    p1 = new SideCfg { name = "B", group = gs[1], cards = D.STARTER_DECKS[gs[1]] },
                });
                var upId = AllCards.FirstOrDefault(c => c.type == "unit" && c.up == 1 && c.lv == 2)?.id;
                var p = m.players[m.attacker];
                for (int i = 0; i < 6; i++) p.crystals.Add("x");
                System.Func<CardInst> put = () => { var it = MatchFlow.MkInst(m, upId); p.hand.Add(it); MatchFlow.ActPlace(m, p, it.uid, null); return it; };
                var a = put(); var b = put();
                int t1 = MatchFlow.Ether(m, p);
                // 다음 턴(내가 또 준비하도록 공격자를 그대로 두고 턴만 넘김)
                m.turn += 2; MatchFlow.BeginTurn(m); m.phase = m.attacker == p.idx ? "atkPrep" : "defPrep";
                int start = MatchFlow.Ether(m, p), upNow = p.upkeepNow ?? 0;
                // 1) 내가 소각 → 에테르 그대로
                MatchFlow.ActBurnField(m, p, p.field.IndexOf(a)); int afterBurn = MatchFlow.Ether(m, p);
                // 2) 쓰러짐(전장에서 빠짐) → 그대로
                p.field[p.field.IndexOf(b)] = null; int afterDie = MatchFlow.Ether(m, p);
                // 3) 준비 마침: 이미 낸 몫이라 다른 유닛이 타지 않음
                MatchFlow.SettleUpkeep(m, p); int afterSettle = MatchFlow.Ether(m, p);
                // 4) 다음 턴은 남은 유닛(없음) 기준
                m.turn += 2; MatchFlow.BeginTurn(m); int next = MatchFlow.Ether(m, p), nextUp = p.upkeepNow ?? 0, total = MatchFlow.EtherTotal(m, p);
                // 5) 못 내는 빚: 에테르 1에 유지비 2(빚 1)인데 유지비 유닛 하나가 사라지면 빚만 지우고(0까지, 돌려주지는 않음) 남은 유닛은 타지 않음
                p.crystals.Clear(); p.crystals.Add("x"); m.turn += 2;   // 에테르 1 · 유지비 2
                var c1 = MatchFlow.MkInst(m, upId); c1.summoned = 0; var c2 = MatchFlow.MkInst(m, upId); c2.summoned = 0;
                for (int i = 0; i < p.field.Count; i++) p.field[i] = null;
                p.field[0] = c1; p.field[1] = c2;
                foreach (var it in new[] { c1, c2 }) Engine.ResetTurn(D, it, true, null);
                MatchFlow.BeginTurn(m); int debt = MatchFlow.Ether(m, p);
                p.field[0] = null; MatchFlow.SettleUpkeep(m, p); int debtSettle = MatchFlow.Ether(m, p); bool c2Alive = p.field.Contains(c2);

                Ok(upId != null, "유지비 1 · 2레벨 유닛 " + upId);
                Ok(upNow == 2, "턴 시작 유지비 2를 정함");
                Ok(afterBurn == start, $"소각해도 에테르 그대로 ({start} → {afterBurn})");
                Ok(afterDie == start, $"쓰러져도 에테르 그대로 ({start} → {afterDie})");
                Ok(afterSettle == start, "준비 마칠 때 바뀌지 않음");
                Ok(nextUp == 0 && next == total, $"다음 턴은 남은 유닛 기준 (유지비 {nextUp}, 에테르 {next}/{total})");
                Ok(debt < 0 && debtSettle == 0 && c2Alive, $"못 낸 몫은 빚으로 안 남음 ({debt} → {debtSettle}, 남은 유닛 살아 있음 {(c2Alive ? "true" : "false")})");
            });
        }
    }
}
