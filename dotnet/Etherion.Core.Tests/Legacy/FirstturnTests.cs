using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/firstturn/test.js — 2026-11-22 첫 턴 규칙 시험: 시작 에테르 0 · 첫 턴부터 결정화 · 결정 최대 13 · 턴 시간 46초
    //   - 판이 시작되면 양쪽 에테르 0 · 결정 0 · 결정화 한도 1
    //   - 결정화하면 바로 에테르 +1, 그 에테르로 Lv 1 카드를 낼 수 있다. 결정화 전에는 못 낸다(이유 글에 결정화 안내)
    //   - 컴퓨터(보통 · 어려움)는 선공이든 후공이든 첫 턴에 결정화한다. 판은 끝까지 간다(멈추지 않는다)
    public class FirstturnTests
    {
        // 어려움도 옛 시험과 같은 9판.
        const int HardGames = 9;

        static SideCfg AiSide(string name, string g, string ai)
        {
            return new SideCfg { name = name, group = g, cards = D.STARTER_DECKS[g], isAI = true, ai = JsNullable<string>.Of(ai) };
        }

        [Fact]
        public void Run_FirstTurn()
        {
            LegacyKit.Run("firstturn", () =>
            {
                // 규칙 값
                Ok(D.RULES.essence == 0, "RULES.essence = 0");
                Ok(D.RULES.maxCrystals == 13, "RULES.maxCrystals = 13 (에테르 최대 13 그대로)");
                Skip("턴 시간 46초", "source-text: js/game.js 의 const TURN_LIMIT_MS = 46000; (화면 칸 — Core에 없음)");
                Skip("설정 글에 30초가 남아 있지 않다", "source-text: js/game.js 설정 글의 정규식 검사");

                // 판 시작 상태 (멀리건 전 — startMatch 직후)
                var g = MatchFlow.Start(D, new MatchCfg { mode = "ai", speed = 0, headless = true, seed = 4242, p0 = AiSide("A", "B1", null), p1 = AiSide("B", "G1", null) });
                foreach (var p in g.players)
                {
                    Ok(p.crystals.Count == 0, $"P{p.idx} 시작 결정 0");
                    Ok(MatchFlow.EtherTotal(g, p) == 0, $"P{p.idx} 시작 에테르 0 (실제 {MatchFlow.EtherTotal(g, p)})");
                    Ok(MatchFlow.CrysLeft(p) == 1, $"P{p.idx} 첫 턴 결정화 한도 1 (실제 {MatchFlow.CrysLeft(p)})");
                }
                Ok(g.phase == "atkPrep" && g.turn == 1, "1턴 공격 준비로 시작");
                var A = g.players[g.attacker]; var Dn = g.players[1 - g.attacker];
                Ok(MatchFlow.CrysOpen(g, A) && !MatchFlow.CrysOpen(g, Dn), "공격 준비: 공격자만 결정화할 수 있다");
                // 결정화 전에는 아무 유닛도 못 내고, 이유 글이 결정화를 알려 준다
                var lv1 = A.hand.FirstOrDefault(it => { var c = Engine.C(D, it); return c.type == "unit" && c.lv == 1; });
                var any = A.hand.FirstOrDefault(it => Engine.C(D, it).type == "unit");
                if (any != null) { var why = MatchFlow.CanPlay(g, A, Engine.C(D, any)); Ok(new Regex("에테르가 부족").IsMatch(why ?? "") && new Regex("결정화하면").IsMatch(why ?? ""), "에테르 0: 낼 수 없고 결정화 안내가 붙는다 — " + why); }
                // 결정화 → 바로 에테르 1
                var burnIt = A.hand.Where(it => it != lv1).OrderByDescending(it => Engine.C(D, it).lv).First();
                Ok(MatchFlow.ActCrystal(g, A, burnIt.uid) == true, "첫 턴 결정화 성공");
                Ok(MatchFlow.EtherTotal(g, A) == 1 && MatchFlow.Ether(g, A) == 1, "결정화 뒤 바로 에테르 1");
                Ok(MatchFlow.CrysLeft(A) == 0 && !MatchFlow.CrysOpen(g, A), "한 턴 1장 — 한도 다 씀");
                Ok(A.burn.Count == 1 && A.hand.Count == D.RULES.handSize - 1, "바친 카드는 소각장으로");
                if (lv1 != null) Ok(MatchFlow.CanPlay(g, A, Engine.C(D, lv1)) == null, "에테르 1로 Lv 1 유닛을 낼 수 있다");
                Ok(MatchFlow.ActCrystal(g, A, A.hand[0].uid) == false, "같은 턴 두 번째 결정화는 안 됨");
            });
        }

        // 실제 대전은 오래 걸려 따로 뗀다(Category=Slow) — 검사 · 판 수는 그대로
        [Fact]
        [Trait("Category", "Slow")]
        public void Run_FirstTurn_Games()
        {
            LegacyKit.Run("firstturn-games", () =>
            {
                // 컴퓨터끼리 끝까지: 양쪽 다 첫 준비 차례(1턴)에 결정화한다 · 판이 끝난다
                int games = 0, bothFirst = 0, ended = 0;
                var GIDS = D.Manifest.groups;
                foreach (var ai in new[] { "normal", "hard" })
                    for (int i = 0; i < (ai == "hard" ? HardGames : 9); i++)
                    {
                        string a = GIDS[i], b = GIDS[(i * 4 + 3) % 9];
                        var first = new List<int>();   // 1턴에 결정화한 쪽(JS는 actCrystal을 감싸 모은다 — 준비를 마친 컴퓨터의 결정이 1 이상이면 같은 뜻)
                        var r = Headless.Play(D, new MatchCfg { mode = "ai", speed = 0, headless = true, seed = 9000 + i * 13, p0 = AiSide("A", a, ai), p1 = AiSide("B", b, ai) },
                            ai == "hard" ? (IMoveSource)new AiHard() : new AiNormal(), ai == "hard" ? (IMoveSource)new AiHard() : new AiNormal(),
                            (mm, ev) => { if (ev.t == "ai" && mm.turn == 1 && mm.players[ev.who].crystals.Count >= 1) first.Add(ev.who); });
                        games++;
                        if (first.Contains(0) && first.Contains(1)) bothFirst++;
                        if (r.phase == "over" && (r.winner == 0 || r.winner == 1)) ended++;
                        if (r.players.Any(p => p.crystals.Count > D.RULES.maxCrystals)) Ok(false, "결정이 최대를 넘음");
                    }
                Ok(bothFirst == games, $"컴퓨터가 1턴에 양쪽 다 결정화 {bothFirst}/{games}");
                Ok(ended == games, $"판이 끝까지 감 {ended}/{games}");
            });
        }
    }
}
