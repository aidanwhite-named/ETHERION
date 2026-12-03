using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/curse/test.js — v3.95 마족 [저주] 시험: [공포] · [역병](번짐) · [저주 면역] · [정화] · 핸드 저주 · 지옥불 · 빙의 · 정신 지배 · 컴퓨터 판단
    public class CurseTests
    {
        static Player Sd(int idx, params string[] ids) { var p = Side(idx, ids); p.hand = new List<CardInst>(); return p; }
        static CombatCtx X0(Player[] P, int turn) { return Ctx(P, 0, turn); }
        static void Cast(CombatCtx X, int caster, CardInst it, int k) { Engine.CastSpell(X, caster, it, k); }
        static void Tick(CombatCtx X) { Engine.A1CurseTick(X, () => { }); }
        static int Hp(CardInst u) { return Engine.HpLeft(u); }
        static int Cur(CardInst u, string kind)
        {
            var k = u.t.keep; if (k == null || k.curse.IsNullish) return 0;
            List<KeepMark> L; if (!k.curse.Value.TryGetValue(kind, out L) || L == null) return 0;
            return L.Sum(e => e.n);
        }
        static CardInst Fake(int uid, string id) { return new CardInst { uid = uid, id = id, item = JsNullable<ItemInst>.Null }; }

        // spellKwDesc(inner)의 [키워드 뜻] 부분(js/cards.js 612): SPELL_KW 열쇠를 이름 앞부분으로 찾고 {n}에 수치를 넣는다
        static string KwDesc(string inner)
        {
            var name = inner.Trim();
            foreach (var kv in D.KW.SPELL_KW)
            {
                if (name == kv.Key || name.StartsWith(kv.Key + " ", StringComparison.Ordinal))
                {
                    var m = Regex.Match(name.Substring(kv.Key.Length), "\\d+");
                    return kv.Value.Replace("{n}", m.Success ? m.Value : "");
                }
            }
            return "";
        }

        [Fact]
        public void Run_Curse()
        {
            LegacyKit.Run("curse", () =>
            {
                /* 카드: 5장이 [제물]을 내지 않음 · 이름 6글자 이하 · 레벨 L5 이하 */
                var IDS = new[] { "MA-01", "PS-A1-2", "MA-09", "CS-A1", "RS-A1-3", "HA1-2", "HA1-3" };
                foreach (var id in IDS) { var x = Card(id); Ok(x != null && !(x.cost != null && x.cost.life != 0) && x.name.Replace(" ", "").Length <= 6 && x.lv <= 5, $"{id} {(x != null ? x.name : null)}: 제물 없음 · 이름 6글자 이하 · L{(x != null ? (int?)x.lv : null)}"); }
                Ok(Card("MA-01").name == "공포의 칼날" && Card("PS-A1-2").name == "역병의 족쇄" && Card("MA-09").name == "지옥불" && Card("CS-A1").name == "침묵의 빙의" && Card("RS-A1-3").name == "정신 지배", "새 이름");
                Ok(Card("CS-A1").ops[0].op == "negate", "침묵의 빙의는 [무효]를 남긴다");
                Ok(Grade("RS-A1-3") == "rare" && Grade("US-A1-2") == "rare" && Grade("MA-09") == "common", "정신 지배 · 그림자 계약 레어 그대로");
                Ok(Card("US-A1-2").ops.Any(o => o.op == "grant" && o.ab != null && T(o.ab.crit) && o.ab.chain != 0), "그림자 계약 [치명] · [연쇄] 그대로");
                {
                    var pay = AllCards.Where(x => x.group == "A1" && x.type != "unit" && x.type != "item" && x.cost != null && x.cost.life != 0 && !Retired(x.id)).Select(x => x.name).ToList();
                    Ok(pay.Count <= 8, $"마족 [제물] 마법 {pay.Count}장: {string.Join(" · ", pay)}");
                }
                Ok(KwDesc("공포 3").Contains("공격 −3") && KwDesc("역병 2").Contains("특수능력") && KwDesc("저주").Contains("정화"), "능력 글 [공포] · [역병] · [저주]");

                /* [공포 3]: 걸린 턴에는 그대로, 다음 턴 전투 시작에 공격 −3 · 방어 −1 (드워프 방어 −2) */
                {
                    var P = new[] { Sd(0, "MA-01"), Sd(1, "B3-42", "B2-06") }; Prep(P);
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    var g = P[1].field[0]; var d = P[1].field[1];
                    Ok(Cur(g, "fear") == 3 && Cur(d, "fear") == 3 && g.t.a == Card("B3-42").a, "공포의 칼날: 맨 앞 2기 [공포 3], 걸린 턴은 그대로");
                    Prep(P); var X2 = X0(P, 2); Tick(X2);
                    Ok(g.t.a == Math.Max(0, Card("B3-42").a - 3) && g.t.d == Card("B3-42").d - 1, $"공포 3: 공격 −3(0까지) · 방어 −1 ({g.t.a}/{g.t.d})");
                    Ok(d.t.d == Card("B2-06").d - 2, $"드워프는 방어 −1 더 ({d.t.d})");
                    Ok(Cur(g, "fear") == 0 && g.t.cursed != null && g.t.cursed.fear == 3, "발동한 공포는 꺼지고 이번 턴 t.cursed에 남음");
                    Prep(P); Ok(g.t.d == Card("B3-42").d && g.t.cursed == null, "그다음 턴은 원래대로");
                }
                /* 같은 턴 다시 tick해도 이번 턴 걸린 저주는 발동하지 않음 */
                {
                    var P = new[] { Sd(0, "MA-01"), Sd(1, "B3-42") }; Prep(P); var X = X0(P, 4); Cast(X, 0, P[0].field[0], 1); Tick(X);
                    Ok(Cur(P[1].field[0], "fear") == 3, "걸린 그 턴에는 발동하지 않음");
                }

                /* [역병 2]: 다음 턴 특수능력 꺼짐, 양옆에 [역병 1] → 그다음 턴 이웃이 꺼지고 더 번지지 않음 */
                {
                    var P = new[] { Sd(0, "PS-A1-2"), Sd(1, "G2-04", "G3-34", "B3-42") }; Prep(P);
                    var a = P[1].field[0]; var m = P[1].field[1]; var b = P[1].field[2]; var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(Cur(m, "plague") == 2 && m.t.a == Card("G3-34").a - 2, "역병의 족쇄: 공격 최강 1기 공격 −2 · [역병 2]");
                    Prep(P); var X2 = X0(P, 2); Tick(X2);
                    Ok(Engine.AbilOf(D, m).thorns == 0 && m.t.thorns == 0 && m.t.cursed.plague == true, "역병: 이번 턴 특수능력([가시]) 꺼짐");
                    Ok(Cur(a, "plague") == 1 && Cur(b, "plague") == 1 && Cur(m, "plague") == 0, "역병 2 → 양옆에 [역병 1]");
                    Ok(Engine.AbilOf(D, a).thorns == 1, "옮은 역병은 그 턴에 발동하지 않음");
                    Prep(P); Ok(Engine.AbilOf(D, m).thorns == 1, "그다음 턴 원래 유닛은 능력이 돌아옴");
                    var X3 = X0(P, 3); Tick(X3);
                    Ok(Engine.AbilOf(D, a).thorns == 0 && Engine.AbilOf(D, b).thorns == 0 && Cur(m, "plague") == 0, "역병 1: 이웃 능력 꺼짐 · 더 번지지 않음");
                }

                /* [저주 면역]: 걸리지 않음 · 받으면 걸린 저주가 사라짐 */
                {
                    var P = new[] { Sd(0, "MA-01"), Sd(1, "B3-42", "B2-06") }; Prep(P); P[1].field[0].t.@lock = true;
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(Cur(P[1].field[0], "fear") == 0 && Cur(P[1].field[1], "fear") == 3, "[저주 면역] 유닛에는 공포가 걸리지 않음");
                    var u = P[1].field[1]; Engine.CastSpell(X, 1, Fake(9000000, "MA-08"), 1);   // 맹세의 고정: 아군 맨 앞 2기 [저주 면역]
                    Ok(Cur(u, "fear") == 0, "[저주 면역]을 받으면 걸려 있던 공포가 사라짐");
                }

                /* [정화]: 유닛의 [정화]는 전투 시작에 자기 저주를 씻음 · 마법 [정화](mrPurge)도 씻음 */
                {
                    var P = new[] { Sd(0, "MA-01"), Sd(1, "A2-01", "B3-42") }; Prep(P); var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    var pu = P[1].field[0]; Ok(Cur(pu, "fear") == 3, "정화 유닛에도 걸림");
                    Prep(P); var X2 = X0(P, 2); Engine.NwPurify(X2); Tick(X2);
                    Ok(Cur(pu, "fear") == 0 && pu.t.d == Card("A2-01").d && pu.t.cursed == null, "[정화] 유닛: 전투 시작에 공포를 씻어 발동하지 않음");
                    Ok(P[1].field[1].t.cursed != null && P[1].field[1].t.cursed.fear == 3, "정화 없는 유닛은 발동");
                }
                {
                    var P = new[] { Sd(0, "PS-A1-2"), Sd(1, "G3-34") }; Prep(P); var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    var u = P[1].field[0]; Engine.SPELL_OPS["mrPurge"](X, 1, Fake(9000001, "SG3-03"), 1, new OpDef { area = new AreaDef { t = "front", n = 1 } });
                    Ok(Cur(u, "plague") == 0, "마법 [정화](mrPurge)는 역병을 씻음");
                }

                /* 핸드 저주: 손끝 저주 [공포 3] → 전장에 오르면 첫 전투에 발동 · 저주 전염 [역병 2] 앞 2장 */
                {
                    // JS는 HAND_OPS.handCurse.run을 바로 부른다. Core는 그것을 계략 마법 내기(ActPlace → CastHand)로만 부르므로 실제 판에서 카드를 낸다.
                    var m = MatchFlow.Start(D, new MatchCfg
                    {
                        mode = "ai", speed = 0, headless = true, seed = 7,
                        p0 = new SideCfg { name = "A", group = "A1", cards = D.STARTER_DECKS["A1"] },
                        p1 = new SideCfg { name = "B", group = "A1", cards = D.STARTER_DECKS["A1"] },
                    });
                    var p = m.players[m.attacker]; var o = m.players[1 - m.attacker];
                    for (int i = 0; i < 12; i++) p.crystals.Add("x");
                    o.hand = new List<CardInst> { MatchFlow.MkInst(m, "B2-06"), MatchFlow.MkInst(m, "MA-01"), MatchFlow.MkInst(m, "B3-42"), MatchFlow.MkInst(m, "G3-34") };
                    for (int i = 0; i < o.field.Count; i++) o.field[i] = null;
                    var h1 = MatchFlow.MkInst(m, "HA1-2"); var h2 = MatchFlow.MkInst(m, "HA1-3"); p.hand.Add(h1); p.hand.Add(h2);
                    Assert.True(MatchFlow.ActPlace(m, p, h1.uid, null), "HA1-2 계략 마법을 낼 수 있어야 한다(시험 준비)");
                    Ok(o.hand[0].hc != null && o.hand[0].hc.TryGetValue("fear", out var f0) && f0 == 3 && o.hand[2].hc == null, "손끝 저주: 첫 유닛에 [공포 3]");
                    Assert.True(MatchFlow.ActPlace(m, p, h2.uid, null), "HA1-3 계략 마법을 낼 수 있어야 한다(시험 준비)");
                    Ok(o.hand[0].hc["plague"] == 2 && o.hand[2].hc != null && o.hand[2].hc["plague"] == 2 && o.hand[3].hc == null, "저주 전염: 앞 유닛 2장에 [역병 2]");
                    Ok(MatchFlow.HandSpellValue(m, p, Card("HA1-2")) > 0, "컴퓨터가 손끝 저주의 값을 본다");
                    var u = o.hand[0]; o.field[0] = u; Engine.ResetTurn(D, u, false, null);
                    Ok(Cur(u, "fear") == 3 && Cur(u, "plague") == 2, "전장에 오르면 저주가 유닛으로 옮음");
                    Engine.ResetTurn(D, u, false, null); Ok(Cur(u, "fear") == 3, "다음 턴 resetTurn에 두 번 옮지 않음");
                    { var h = o.hand[2]; var t0 = h.t; Engine.ResetTurn(D, h, false, null); h.t = t0; Ok(h.hc != null && h.hc["plague"] == 2, "컴퓨터가 미리 놓아 보고 되돌려도 핸드 저주가 남음"); }
                    var X = Ctx(m.players, 0, 5); Tick(X);
                    Ok(u.t.cursed != null && u.t.cursed.fear == 3 && u.t.cursed.plague != null && u.t.d == Card("B2-06").d - 2, "오른 그 턴 첫 전투에 발동(드워프 방어 −2)");
                }

                /* 지옥불: 방어가 가장 높은 1기 방어 D → −D · 체력 −D */
                {
                    var P = new[] { Sd(0, "MA-09"), Sd(1, "B3-42", "B2-06") }; Prep(P); var u = P[1].field[0]; u.t.d = 3; u.t.h = 20;
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(u.t.d == -3 && u.t.dmg == 3, $"지옥불: 방어 3 → −3 · 피해 3 ({u.t.d} · {u.t.dmg})");
                    Ok(Engine.Hit(4, u.t.d) == 7, "음수 방어는 맞붙음 피해를 늘린다(공 4 → 7)");
                }
                {
                    var P = new[] { Sd(0, "MA-09"), Sd(1, "G2-04") }; Prep(P); var u = P[1].field[0]; var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(u.t.dmg == 0 && u.t.d == 0, "방어 0이면 불이 붙지 않음");
                }
                {
                    var P = new[] { Sd(0, "MA-09"), Sd(1, "B3-42") }; Prep(P); var u = P[1].field[0]; u.t.@lock = true; var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(u.t.d == 2 && u.t.dmg == 2, "[저주 면역]: 방어는 그대로 · 피해는 들어감");
                }

                /* 빙의: 남은 체력이 가장 높은 상대 → 전장 최저 레벨 다른 유닛의 남은 체력 */
                {
                    var P = new[] { Sd(0, "CS-A1", "B2-01"), Sd(1, "B3-42", "G3-34") }; Prep(P); var big = P[1].field[0]; var low = P[0].field[1];
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(Hp(big) == Hp(low) && big.t.alive, $"빙의: 체력 11 → 리벳 일꾼(L1)의 {Hp(low)} ({Hp(big)})");
                }
                {
                    var P = new[] { Sd(0, "CS-A1", "B2-01"), Sd(1, "B3-42") }; Prep(P); P[1].field[0].t.@lock = true; var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(Hp(P[1].field[0]) == Card("B3-42").h, "[저주 면역]이면 빙의되지 않음");
                }

                /* 정신 지배: [저주]가 들었거나 L3 이하 · 공격 최강 → 이번 턴 내 편, 살아남으면 상대 맨 뒤로 */
                {
                    var P = new[] { Sd(0, "RS-A1-3", "B3-42"), Sd(1, "B2-34", "B1-02", "B2-06") }; Prep(P);
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    var g = P[0].field.FirstOrDefault(u => u != null && u.id == "B1-02");
                    Ok(g != null && g.t.mind != null && g.t.mind.Value.Truthy && !P[1].field.Any(u => u != null && u.id == "B1-02"), "정신 지배: L3 이하 중 공격 최강(화약 짐꾼 4)을 데려옴 — L7 거상은 아님");
                    Engine.A1MindEnd(X);
                    var back = P[1].field.Where(u => u != null).ToList();
                    Ok(back[back.Count - 1].id == "B1-02" && !P[0].field.Any(u => u != null && u.id == "B1-02") && g.from.IsNullish && !(g.t.mind != null && g.t.mind.Value.Truthy), "살아남으면 상대 전장 맨 뒤로 돌아감");
                }
                {
                    var P = new[] { Sd(0, "RS-A1-3", "B3-42"), Sd(1, "B2-34", "B1-02") }; Prep(P); var ti = P[1].field[0];
                    var cm = new OrderedMap<string, List<KeepMark>>(); cm["fear"] = new List<KeepMark> { new KeepMark { n = 3, t = 0, by = JsNullable<int>.Of(0) } };
                    ti.t.keep.curse = JsNullable<OrderedMap<string, List<KeepMark>>>.Of(cm);
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(P[0].field.Any(u => u == ti), "[저주]가 든 유닛은 레벨이 높아도 지배(거대 증기 거상 L7)");
                }
                {
                    var P = new[] { Sd(0, "RS-A1-3", "B3-42"), Sd(1, "B2-34") }; Prep(P); var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    Ok(P[1].field[0].id == "B2-34", "조건에 맞는 유닛이 없으면 아무 일 없음");
                }
                /* 전투째: 정신 지배한 유닛이 내 편으로 싸우고 살아남으면 돌아감(runCombatCore 끝) */
                {
                    var P = new[] { Sd(0, "RS-A1-3", "B2-32"), Sd(1, "B2-06", "B3-42") }; Prep(P);
                    var X = Ctx(P, 0, 1, 3); Engine.RunCombatCore(X);
                    Ok((!P[0].field.Any(u => u != null && u.id == "B2-06") && P[1].field.Any(u => u != null && u.id == "B2-06" && u.t.alive)) || P[1].burn.Contains("B2-06"), "전투가 끝나면 지배 유닛은 상대 쪽(전장 또는 쓰러져 소각장)");
                }

                /* 전투째: 1턴에 건 공포가 2턴 전투가 시작될 때 발동(runCombatCore 흐름) */
                {
                    var P = new[] { Sd(0, "MA-01"), Sd(1, "B3-42", "B2-06") }; Prep(P);
                    var X = Ctx(P, 0, 1, 5); Engine.RunCombatCore(X);
                    var g = P[1].field.FirstOrDefault(u => u != null && u.id == "B3-42"); Ok(g != null && Cur(g, "fear") == 3, "1턴 전투: 공포가 걸림");
                    Prep(P); X = Ctx(P, 1, 2, 5);
                    Engine.RunCombatCore(X); Ok(g.t.cursed != null && g.t.cursed.fear == 3 && Cur(g, "fear") == 0, "2턴 전투가 시작될 때 발동하고 꺼짐");
                }
                /* 컴퓨터 판단: 상태 복제에 저주가 실리고 점수에 들어감 */
                {
                    var P = new[] { Sd(0, "MA-01"), Sd(1, "B3-42", "B2-06") }; Prep(P);
                    var before = new List<Player> { Engine.CloneSide(D, P[0], false), Engine.CloneSide(D, P[1], false) };
                    var X = X0(P, 1); Cast(X, 0, P[0].field[0], 1);
                    var after = new List<Player> { Engine.CloneSide(D, P[0], false), Engine.CloneSide(D, P[1], false) };
                    Ok(after[1].field[0].t.keep.curse.Value["fear"][0].n == 3, "cloneSide에 keep.curse");
                    Ok(Engine.A1CurseSum(D, after[1]) == 3 && Engine.EvalScore(D, before, after, 0) > Engine.EvalScore(D, before, before, 0), $"점수에 저주 무게 ({Engine.A1CurseSum(D, after[1])})");
                }
            });
        }
    }
}
