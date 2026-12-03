using System;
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
    // tools/counter/test.js — v3.32 무효 마법 시험. 장면마다 전장을 직접 만들어 엔진(runCombatCore)을 돌리고 [무효]가 맞게 도는지 본다.
    // 마지막에 무효 마법을 넣은 덱으로 실제 대전(보통 · 어려움) — 고정 시드로 Headless.Play.
    public class CounterTests
    {
        // 어려움도 옛 시험과 같은 9판.
        const int HardGames = 9;

        static CombatCtx Fight(Player[] P, int att, int turn = 2, int seed = 7)
        {
            var X = Ctx(P, att, turn, seed); Engine.RunCombatCore(X); Engine.ResetRng(X); return X;
        }

        static string Logs(CombatCtx X) { return string.Join("\n", X.rec.SelectMany(s => s.logs.Select(l => l.text))); }

        static bool Has(string re, string s) { return new Regex(re).IsMatch(s); }

        static bool FloatIs(CombatCtx X, int uid, Func<string, bool> f) { return X.rec.Any(s => s.floats.Any(z => z.target == uid && f(z.text))); }

        static OrderedMap<string, int> DeckWith(string g)
        {
            var d = new OrderedMap<string, int>(); foreach (var kv in D.STARTER_DECKS[g]) d[kv.Key] = kv.Value;
            var id = "CS-" + g;
            var cut = d.Select(kv => kv.Key).Where(k => Card(k).type != "unit" && Card(k).lv <= 4).OrderBy(k => Card(k).lv).ToList();   // OrderBy는 안정 정렬(JS sort와 같다)
            int k4 = 4;
            foreach (var c in cut) { while (k4 > 0 && d[c] > 0) { d[c]--; k4--; } if (d[c] == 0) d.Remove(c); }
            d[id] = 4 - k4;
            return d;
        }

        [Fact]
        public void Run_Counter()
        {
            LegacyKit.Run("counter", () =>
            {
                var IDS = new[] { "CS-B1", "CS-B2", "CS-B3", "CS-G1", "CS-G2", "CS-G3", "CS-A1", "CS-A2", "CS-A3" };
                var GROUP_IDS = D.Manifest.groups;

                // 카드 · 등급 · 글
                // COUNTER_SPELLS 표(js/counterspells.js)는 Core에 내보내지 않았다(not-in-core: COUNTER_SPELLS) — 표가 만든 CS-* 카드로 같은 것을 센다: 9장 · 깃발마다 1장
                Ok(IDS.Length == 9 && D.CARDS.Count(kv => kv.Key.StartsWith("CS-", StringComparison.Ordinal)) == 9 && GROUP_IDS.All(g => IDS.Count(id => Card(id).group == g) == 1), "깃발마다 1장 · 9장");
                Ok(IDS.All(id => Card(id) != null && Card(id).type == "atk" && Grade(id) == "uncommon"), "모두 공격 마법 · 고급");
                Ok(IDS.All(id => Card(id).lv == (new[] { "CS-G2", "CS-B1", "CS-A1", "CS-A2" }.Contains(id) ? 2 : 1) && Card(id).ops[0].op == "negate"), "모두 1레벨(v3.64: 마법 레벨 −2, v3.85 이끼 덮기 · v3.94 덫 태우기 · 피의 침묵 · 정화의 빛은 2레벨), 첫 효과가 [무효]");
                Ok(IDS.Count(id => Card(id).ops.Count == 1) == 4, "[무효]만 4장(옛 2레벨) · [무효] + 효과 5장(옛 3레벨) — v3.64부터 모두 1레벨");
                // 짧은 문구(COUNTER_SPELLS의 brief)는 SPELL_BRIEF로 들어간다
                Ok(IDS.All(id => Regex.Replace(Card(id).name, "\\s", "").Length <= 6 && !string.IsNullOrEmpty(D.KW.SPELL_BRIEF[id]) && Has("\\[무효\\]", Card(id).text)), "이름 6글자 이하 · 짧은 문구 · 글에 [무효]");
                Ok(D.CARD_LIST.Select(c => c.name).Distinct().Count() == D.CARD_LIST.Select(c => c.id).Distinct().Count() || IDS.All(id => D.CARD_LIST.Count(c => c.name == Card(id).name) == 1), "이름이 다른 카드와 겹치지 않음");
                // R45: JS는 wording 없이 읽어 "부서진다", Core 데이터(wording 적용)는 "부서짐" — 같은 뜻 검사(발동하지 않고 + 부서짐)를 Core 글꼴로 건다
                Ok(Has("발동하지 않고 부서짐", D.KW.SPELL_KW["무효"].Replace("{n}", "")), "[무효] 말풍선 뜻");
                Skip("씻김의 노래: 해제 키워드는 빨간 칩, [무효]는 아님", "screen: js/view.js spellKwOff(키워드 칩 화면 함수)");

                // 1 맨 앞 마법을 무효 — 발동하지 않고 상대 소각장으로
                {
                    var P = new[] { FSide(0, "CS-B2", "A1-30"), FSide(1, "SB1-03", "B1-01", "SB1-01") };
                    var X = Fight(P, 0); var L = Logs(X);
                    Ok(Has("불의 장막.*무효", L) && !Has("불의 장막 발동", L), "무효: 상대 1번 칸 방어 마법이 발동하지 않음");
                    Ok(Has("연막탄 발동", L), "무효: 1장만 — 뒤의 마법은 그대로 발동");
                    Ok(P[1].burn.Contains("SB1-03") && !P[0].burn.Contains("SB1-03"), "무효로 부서진 마법은 원래 주인의 소각장으로");
                    Ok(X.broken.Any(b => b.p == 1 && b.id == "SB1-03" && b.how == "spell"), "부서진 카드 기록(조각 정산)");
                }
                // 2 공격 마법이 먼저 — 상대 1번 칸 방어 마법보다 앞
                {
                    var P = new[] { FSide(0, "CS-A3", "A1-30"), FSide(1, "SB1-01", "B1-01") };
                    var X = Fight(P, 0); var L = Logs(X);
                    Ok(L.IndexOf("주문 끊기 발동", StringComparison.Ordinal) >= 0 && !Has("연막탄 발동", L), "1번 칸 [무효]가 상대 1번 칸 마법보다 먼저");
                }
                // 3 뒤 칸에 두면 이미 풀린 마법은 겨누지 않고 다음 마법
                {
                    var a = Mk("A1-30"); a.t.a = 30; var P = new[] { FSide(0, a, "CS-B3"), FSide(1, "SB1-03", "B1-01", "SB1-01") };
                    var X = Fight(P, 0); var L = Logs(X);
                    Ok(Has("불의 장막 발동", L) && Has("연막탄.*무효", L), "뒤 칸: 앞 유닛이 싸우는 동안 풀린 마법은 두고 남은 맨 앞 마법을 무효");
                }
                // 4 대상이 없을 때 — 3레벨의 다른 효과는 그대로
                {
                    var P = new[] { FSide(0, "CS-A2", "A1-30"), FSide(1, "B1-01") };
                    var X = Fight(P, 0); var L = Logs(X);
                    Ok(Has("무효로 할 마법이 없다", L), "대상 없음: 헛것");
                    Ok(X.rec.Any(s => s.floats.Any(f => f.text == "보호막")) && X.rec.Any(s => s.floats.Any(f => f.text == "⚔+2")), "대상 없음: 3레벨의 다른 효과(보호막)는 남");
                }
                // 5 3레벨 효과
                {
                    var P = new[] { FSide(0, "CS-B1", "A1-30"), FSide(1, "SB1-03", "B1-01", "B1-02") }; var u2 = P[1].field[2];
                    var X = Fight(P, 0, 2, 3); Ok(Has("불의 장막.*무효", Logs(X)) && FloatIs(X, u2.uid, t => Has("−1|1$", t)), "덫 태우기: 무효 + 맨 앞 2기 피해 1");
                }
                {
                    var d = Mk("A2-01"); d.t.shield = true; d.t.taunt = true; var P = new[] { FSide(0, "CS-G3", "A1-30"), FSide(1, "SB1-03", d) };
                    var X = Fight(P, 0); Ok(Has("불의 장막.*무효", Logs(X)) && FloatIs(X, d.uid, t => t == "강화 해제"), "씻김의 노래: 무효 + 맨 앞 유닛 강화 해제");
                }
                {
                    var P = new[] { FSide(0, "CS-A1", "A1-30"), FSide(1, "SB1-03", "B1-01", "B1-30") };
                    var X = Fight(P, 0); Ok(Has("불의 장막.*무효", Logs(X)) && Has("\\[빙의\\]", Logs(X)) && !(X.paid != null && X.paid[0] != 0), "침묵의 빙의(v3.95, 전 피의 침묵): 제물 없이 무효 · 빙의");
                }
                {
                    var a = Mk("A1-30"); var P = new[] { FSide(0, "CS-G2", a), FSide(1, "SB1-03", "B1-01") };
                    var X = Fight(P, 0); Ok(Has("불의 장막.*무효", Logs(X)) && FloatIs(X, a.uid, t => t == "⚔+1 ♥+2"), "이끼 덮기: 무효 + 아군 맨 앞 체력 +2");
                }
                // 6 빼앗긴 마법 · opening 마법 · 소환 마법
                {
                    var op = D.CARD_LIST.FirstOrDefault(c => c.opening && c.group == "B2");
                    if (op != null)
                    {
                        var P = new[] { FSide(0, "CS-G1", "A1-30"), FSide(1, "B2-01", op.id) };
                        var X = Fight(P, 0); Ok(Has(op.name + ".*무효", Logs(X)), "opening 마법도 무효 (" + op.name + ")");
                    }
                    else Ok(true, "");
                }
                {
                    var sm = D.CARD_LIST.Where(c => c.type == "def" && c.lv >= 3 && !c.unique).OrderByDescending(c => c.lv).First(); var P = new[] { FSide(0, "CS-B2", "A1-30"), FSide(1, sm.id, "B1-01") };
                    var X = Fight(P, 0); Ok(!Has(sm.name + " 발동", Logs(X)) && P[1].burn.Contains(sm.id), "높은 레벨 방어 마법(" + sm.name + " " + sm.lv + "레벨)도 무효");
                }
                // 7 방어 턴에는 낼 수 없음 (공격 마법)
                Ok(Card("CS-B2").type == "atk", "방어 턴에는 낼 수 없는 공격 마법");
            });
        }

        // 실제 대전은 오래 걸려 따로 뗀다(Category=Slow) — 검사 · 판 수는 그대로
        [Fact]
        [Trait("Category", "Slow")]
        public void Run_Counter_Games()
        {
            LegacyKit.Run("counter-games", () =>
            {
                // 8 실제 대전 — 무효 마법 4장을 넣은 덱, 보통 · 어려움, 오류 없이 끝나고 실제로 무효가 일어남
                var Gs = new[] { "B1", "B2", "B3", "G1", "G2", "G3", "A1", "A2", "A3" };
                int games = 0, errs = 0, cast = 0, hit = 0;
                foreach (var ai in new[] { "normal", "hard" })
                    for (int i = 0; i < (ai == "hard" ? HardGames : 36); i++)
                    {
                        string a = Gs[i % 9], b = Gs[(i * 4 + 1) % 9];
                        try
                        {
                            Func<IMoveSource> src = () => ai == "hard" ? (IMoveSource)new AiHard() : new AiNormal();
                            var g = Headless.Play(D, new MatchCfg
                            {
                                mode = "ai", speed = 0, headless = true, seed = 100 + i,
                                p0 = new SideCfg { name = "A", group = a, cards = DeckWith(a), isAI = true, ai = JsNullable<string>.Of(ai) },
                                p1 = new SideCfg { name = "B", group = b, cards = DeckWith(b), isAI = true, ai = JsNullable<string>.Of(ai) },
                            }, src(), src(), (mm, ev) =>
                            {
                                if (ev.t != "combat" || ev.combat == null) return;
                                foreach (var s in ev.combat.steps) foreach (var l in s.logs)
                                {
                                    if (l.text.Contains("무효로 했다")) { cast++; hit++; }   // negate 효과 하나가 상대 마법 한 장을 무효로 함(X.negated 늘어남)
                                    else if (l.text.Contains("무효로 할 마법이 없다")) cast++;   // 겨눌 마법이 없는 헛것
                                }
                            });
                            games++; if (g.winner == null) errs++;
                        }
                        catch (Exception e) { errs++; Console.WriteLine("  ✗ 대전 오류 " + a + " vs " + b + " " + ai + ": " + e.Message); }
                    }
                Ok(errs == 0, $"무효 마법 덱 실제 대전 {games}판 오류 없음");
                Ok(cast > 0, $"컴퓨터가 무효 마법을 냄 (발동 {cast}번 · 실제로 무효 {hit}번)");
            });
        }
    }
}
