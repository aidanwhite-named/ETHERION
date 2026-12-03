using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/elf/test.js — v3.70 바람 궁수 엘프 시험 — 화면 없이. 후퇴(retreat) · 빗발치는 화살(volley) · 새 마법 8장 · 유닛 · 아이템 이름을 전장을 직접 만들어 본다.
    public class ElfTests
    {
        static Player S(int idx, params object[] ids) { var p = FSide(idx, ids); p.hand = new List<CardInst>(); p.deck = new List<string>(); return p; }

        // JS fight(P, att, turn, seed): prep 없이(시험이 setT로 만진 수치를 지킨다) ctx → runCombatCore → resetRng
        static CombatCtx Fight(Player[] P, int att, int turn = 2, int seed = 7)
        {
            var X = Ctx(P, att, turn, seed); Engine.RunCombatCore(X); Engine.ResetRng(X); return X;
        }

        static string Logs(CombatCtx X) { return string.Join("\n", X.rec.SelectMany(s => s.logs.Select(l => l.text))); }

        static CardInst SetT(CardInst u, int a, int d, int h) { u.t.a = a; u.t.d = d; u.t.h = h; u.t.dmg = 0; return u; }

        static CardInst WithItem(string id, string item) { return Mk(id, u => u.item = JsNullable<ItemInst>.Of(new ItemInst { id = item, coins = new List<CoinState>() })); }

        static OrderedMap<string, JsNumBool> Gx(string k, int n) { var m = new OrderedMap<string, JsNumBool>(); m[k] = JsNumBool.FromNumber(n); return m; }

        [Fact]
        public void Run_Elf()
        {
            LegacyKit.Run("elf", () =>
            {
                // 카드 · 이름 · 등급
                Ok(Card("SA3-04").name == "시위 당기기" && Card("MA-07").name == "치고 빠지기" && Card("NA3-4").name == "바람의 사냥", "마법 이름");
                Ok(Grade("NA3-4") == "epic" && Grade("HA3-2") == "uncommon" && Grade("MA-07") == "common", "마법 등급 (에픽 1장)");
                Ok(Card("HA3-1").type == "def" && Card("MA-07").type == "any" && Card("HA3-2").type == "hand", "마법 종류");
                Ok(new[] { "SA3-04", "MA-11", "SA3-06", "NA3-3", "NA3-2", "NA3-4", "MA-07", "HA3-1", "HA3-2" }.All(id => !string.IsNullOrEmpty(D.KW.SPELL_BRIEF[id]) && !string.IsNullOrEmpty(Card(id).flavor)), "짧은 문구 · 서사");
                Ok(Card("A3-01").name == "바늘탑 견습 사수" && Card("C2-1").name == "견습 단궁" && Card("C2-1").item.icon == "bow", "유닛 · 아이템 이름");
                Ok(Card("A3-01").cl == "마도" && Card("A3-01").gift.magic == JsNumBool.FromNumber(1) && Card("C2-1").item.magic == JsNumBool.FromNumber(3), "클래스 · 능력 그대로");
                {
                    var seen = new Dictionary<string, string>(); bool good = true;
                    foreach (var c in AllCards)
                    {
                        if (Retired(c.id) || Regex.IsMatch(c.id, "^T[KS]-")) continue;
                        string sid; if (seen.TryGetValue(c.name, out sid) && (c.group == "A3" || Card(sid).group == "A3")) { good = false; break; }
                        seen[c.name] = c.id;
                    }
                    Ok(good, "엘프 카드 이름이 다른 카드와 겹치지 않음");
                }
                Ok(AllCards.Where(c => c.group == "A3" && c.type == "unit" && !Retired(c.id)).All(c => !Regex.IsMatch(c.name, "마도사|마법사|술사|서생|서기|학자|현자|결계사")), "엘프 유닛 이름에 마법사 낱말 없음");
                Ok(D.STARTER_DECKS["A3"].Count() > 0 && D.STARTER_DECKS["A3"].All(kv => D.CARDS.ContainsKey(kv.Key) && !Retired(kv.Key)), "기본 덱 카드");

                // 후퇴: 공격 턴 — 맨 앞 유닛이 맨 뒤로, 나중 차례에 [원거리]로 공격
                {
                    var a1 = SetT(Mk("A3-01"), 3, 0, 1); var a2 = SetT(Mk("A3-04"), 1, 0, 9); var d = SetT(Mk("B2-01"), 2, 0, 30);
                    var P = new[] { S(0, "MA-07", a1, a2), S(1, d) }; var X = Fight(P, 0);
                    var L = P[0].field.Where(u => u != null && Engine.IsUnit(D, u)).ToList(); Ok(L[L.Count - 1] == a1, "맨 앞 유닛이 맨 뒤로");
                    Ok(a1.t.alive && a1.t.dmg == 0, "[원거리]로 반격을 받지 않음 (피해 " + a1.t.dmg + ")");
                    Ok(Regex.IsMatch(Logs(X), "\\[후퇴\\]"), "후퇴 로그");
                }
                // 후퇴: 방어 턴 — 엄호 후퇴로 맨 앞이 물러서면 다음 유닛이 맞는다
                {
                    var f1 = SetT(Mk("A3-15"), 7, 0, 1); var f2 = SetT(Mk("A3-41"), 0, 2, 20); var a = SetT(Mk("B2-26"), 6, 0, 9);   // 코인 없는 유닛
                    var P = new[] { S(0, a), S(1, "HA3-1", f1, f2) }; Fight(P, 0);
                    Ok(f1.t.alive && f1.t.dmg == 0, "물러선 저격수는 맞지 않음");
                    Ok(f2.t.dmg > 0 && a.t.a == 6 - 2, "다음 유닛이 맞고, 상대 공격 −2 (" + a.t.a + ")");
                }
                // 유닛 하나뿐이면 물러서지 않고 능력만
                {
                    var a1 = SetT(Mk("A3-01"), 3, 0, 5); var d = SetT(Mk("B2-01"), 2, 0, 30);
                    var P = new[] { S(0, "MA-07", a1), S(1, d) }; var X = Fight(P, 0); Ok(Regex.IsMatch(Logs(X), "물러서지 않았다") && a1.t.dmg == 0, "혼자면 제자리 · [원거리]");
                }
                // 빗발치는 화살: 맨 앞은 맞지 않고 뒤는 모두 −3
                {
                    var fs = new[] { 0, 1, 2 }.Select(i => SetT(Mk("B1-0" + (i + 1)), 0, 1, 9)).ToArray(); var P = new[] { S(0, "NA3-2"), S(1, fs) }; Fight(P, 0);
                    Ok(fs[0].t.dmg == 0 && fs[1].t.dmg == 3 && fs[2].t.dmg == 3, "맨 앞 0 · 뒤 3 · 3 (" + string.Join(",", fs.Select(u => u.t.dmg)) + ")");
                }
                // 마무리 화살: 남은 체력이 낮은 2기
                {
                    var fs = new[] { SetT(Mk("B1-01"), 0, 0, 9), SetT(Mk("B1-02"), 0, 0, 2), SetT(Mk("B1-03"), 0, 0, 3) }; var P = new[] { S(0, "MA-11"), S(1, fs) }; Fight(P, 0);
                    Ok(fs[0].t.dmg == 0 && !fs[1].t.alive && !fs[2].t.alive, "체력 2 · 3인 둘을 쓰러뜨림");
                }
                // 꿰뚫는 화살 · 시위 당기기 · 바람의 사냥: 능력 부여
                // v3.93 활 콤보: 궁사회 무기고(SA3-06) · 별빛 연사(NA3-3)
                Ok(Card("SA3-06").name == "궁사회 무기고" && Card("SA3-06").lv == 2 && Card("SA3-06").type == "atk" && Card("NA3-3").name == "별빛 연사" && Card("NA3-3").lv == 3, "활 마법 이름 · 레벨 · 종류");
                Ok(!string.IsNullOrEmpty(D.KW.SPELL_BRIEF["SA3-06"]) && !string.IsNullOrEmpty(D.KW.SPELL_BRIEF["NA3-3"]) && !string.IsNullOrEmpty(Card("SA3-06").flavor) && D.KW.SPELL_KW.ContainsKey("활"), "활 마법 짧은 문구 · 서사 · [활] 뜻");
                Ok(Engine.A3HasBow(D, Mk("A3-01")) && !Engine.A3HasBow(D, Mk("A3-04")) && Engine.A3HasBow(D, WithItem("A3-04", "C2-1")) && !Engine.A3HasBow(D, WithItem("A3-04", "IA3-3")), "[활]: 사수 유닛 · 활 아이템 (망토는 아님)");
                {
                    var a = SetT(Mk("A3-04"), 1, 0, 9); var b = WithItem("A3-05", "IA3-3"); var d = SetT(Mk("B2-01"), 5, 0, 30);
                    int a0 = a.t.a, b0 = b.t.a; var P = new[] { S(0, "SA3-06", a, b), S(1, d) }; Fight(P, 0);
                    Ok(a.t.keep != null && a.t.keep.bow == true && Engine.AbilOf(D, a).ranged && a.t.a == a0 + 2, "아이템 없는 유닛: 활 · [원거리] · 공 +2 (" + a.t.a + "," + a0 + ")");
                    Ok(a.t.alive && a.t.dmg == 0, "[원거리]로 반격 없음");
                    Ok(!(b.t.keep != null && b.t.keep.bow == true) && b.t.a == b0, "아이템 든 유닛은 그대로");
                    Engine.ResetTurn(D, a, false, null); Ok(Engine.A3HasBow(D, a) && !Engine.AbilOf(D, a).ranged, "다음 턴: 활은 남고 [원거리]는 꺼짐");
                }
                {
                    var a = SetT(Mk("A3-01"), 0, 0, 9); var b = SetT(WithItem("A3-04", "C2-1"), 0, 0, 9); var c = SetT(Mk("A3-05"), 0, 0, 9);
                    var d1 = SetT(Mk("B2-01"), 0, 3, 30); var d2 = SetT(Mk("B2-02"), 0, 5, 30); var P = new[] { S(0, "NA3-3", a, b, c), S(1, d1, d2) }; Fight(P, 0);
                    Ok(d2.t.dmg == 4, "활 2기 × 2 = 상대 전체 피해 4, 방어 무시 (" + d2.t.dmg + ")");
                }
                {
                    var c = SetT(Mk("A3-05"), 0, 0, 9); var d2 = SetT(Mk("B2-02"), 0, 0, 30); var d1 = SetT(Mk("B2-01"), 0, 0, 30);
                    var P = new[] { S(0, "NA3-3", c), S(1, d1, d2) }; Fight(P, 0); Ok(d2.t.dmg == 0, "활이 없으면 헛것");
                }
                {
                    var a = SetT(Mk("A3-04"), 0, 0, 9); var b = SetT(Mk("A3-05"), 0, 0, 9); var c = SetT(WithItem("A3-01", "IA3-3"), 0, 0, 9);
                    var d1 = SetT(Mk("B2-01"), 0, 0, 40); var d2 = SetT(Mk("B2-02"), 0, 0, 40); var P = new[] { S(0, "SA3-06", "NA3-3", a, b, c), S(1, d1, d2) }; Fight(P, 0);
                    Ok(d2.t.dmg == 6, "활 받은 2기 + 사수 1기 = 3 × 2 = 6 (" + d2.t.dmg + ")");
                }
                {
                    var a = SetT(Mk("A3-04"), 3, 0, 1); var d = SetT(Mk("B2-01"), 5, 0, 30); var P = new[] { S(0, "SA3-04", a), S(1, d) }; Fight(P, 0);
                    Ok(a.t.alive && a.t.dmg == 0 && Engine.AbilOf(D, a).ranged, "[원거리]로 반격 없음");
                }
                {
                    var a = SetT(Mk("A3-04"), 3, 0, 1); var d1 = SetT(Mk("B2-01"), 5, 0, 30); var d2 = SetT(Mk("B2-02"), 1, 0, 9);
                    var P = new[] { S(0, "NA3-4", a), S(1, d1, d2) }; Fight(P, 0);
                    Ok(a.t.alive && a.t.dmg == 0 && d2.t.dmg == 3, "상대 전체 −3 · [원거리] (" + a.t.dmg + "," + d2.t.dmg + ")");
                }

                // v3.95 혼란의 바람(SA3-02, 전 바람 장벽): 상대 맨 앞 1기 방어 ↔ 남은 체력(방어 0이면 쓰러짐), 공격 L2
                Ok(Card("SA3-02").name == "혼란의 바람" && Card("SA3-02").lv == 2 && Card("SA3-02").type == "atk" && Grade("SA3-02") == "uncommon" && !string.IsNullOrEmpty(Card("SA3-02").flavor) && !string.IsNullOrEmpty(D.KW.SPELL_BRIEF["SA3-02"]), "혼란의 바람 이름 · 레벨 · 공격 · 고급");
                {
                    var f1 = SetT(Mk("B2-01"), 0, 3, 7); var f2 = SetT(Mk("B2-02"), 0, 2, 9);
                    var P = new[] { S(0, "SA3-02"), S(1, f1, f2) }; Fight(P, 0);
                    Ok(f1.t.d == 7 && Engine.HpLeft(f1) == 3, "3/7 → 방 7 · 체 3 (" + f1.t.d + "," + Engine.HpLeft(f1) + ")");
                    Ok(f2.t.d == 2 && Engine.HpLeft(f2) == 9, "둘째는 그대로 (1기만)");
                }
                { var f1 = SetT(Mk("B2-01"), 0, 0, 5); var P = new[] { S(0, "SA3-02"), S(1, f1) }; Fight(P, 0); Ok(!f1.t.alive, "방어 0이면 체력 0이 되어 쓰러짐"); }
                {
                    var f1 = SetT(Mk("B2-01"), 0, 6, 2); f1.t.@lock = true;
                    var P = new[] { S(0, "SA3-02"), S(1, f1) }; Fight(P, 0);
                    Ok(f1.t.d == 6 && Engine.HpLeft(f1) == 2, "방어가 내려갈 저주 면역 유닛은 그대로 (" + f1.t.d + "," + Engine.HpLeft(f1) + ")");
                    var g1 = SetT(Mk("B2-02"), 0, 1, 5); g1.t.@lock = true; var Q = new[] { S(0, "SA3-02"), S(1, g1) }; Fight(Q, 0);
                    Ok(g1.t.d == 5 && Engine.HpLeft(g1) == 1, "방어가 오르는 쪽은 맞바꿈 (" + g1.t.d + "," + Engine.HpLeft(g1) + ")");
                }
                {
                    var f1 = SetT(Mk("B2-01"), 0, 3, 9); var f2 = SetT(Mk("B2-02"), 0, 3, 9);
                    var P = new[] { S(0, "NA3-1", "SA3-02"), S(1, f1, f2) }; Fight(P, 0);
                    Ok(!f1.t.alive && f2.t.alive, "방어 0이 된 맨 앞 유닛이 맞바꿈으로 쓰러짐");
                }
                {
                    var a = SetT(Mk("A3-01"), 4, 0, 5); var d = SetT(Mk("B2-01"), 0, 4, 9);
                    var P = new[] { S(0, "SA3-02", a), S(1, d) }; Fight(P, 0);
                    Ok(Engine.AbilOf(D, a).magic && !d.t.alive, "방 9 · 체 4가 된 상대를 [방어무시] 공격 4로 쓰러뜨림");
                }
                // v3.95 되쏘는 바람(SA3-05, 전 회오리 방벽): 아군 맨 앞 2기 방어 +2 · 체력 +2 · [방어무시] — 반격에도
                Ok(Card("SA3-05").name == "되쏘는 바람" && Card("SA3-05").lv == 2 && Card("SA3-05").type == "def" && Grade("SA3-05") == "uncommon" && !string.IsNullOrEmpty(Card("SA3-05").flavor), "되쏘는 바람 이름 · 레벨 · 방어 · 고급");
                {
                    var f1 = SetT(Mk("B2-26"), 3, 0, 5); var f2 = SetT(Mk("B2-26"), 1, 0, 5); var a = SetT(Mk("B2-26"), 2, 4, 9);   // 코인 없는 유닛
                    var P = new[] { S(0, a), S(1, "SA3-05", f1, f2) }; Fight(P, 0);
                    Ok(f1.t.d == 2 && f2.t.d == 2, "아군 맨 앞 2기 방어 +2");
                    Ok(f1.t.dmg == 0, "공 2를 방어 2로 막음 (" + f1.t.dmg + ")");
                    Ok(a.t.dmg == 3, "반격 [방어무시]: 방 4를 무시하고 피해 3 (" + a.t.dmg + ")");
                }
                // v3.95 규칙: [방어무시]는 반격에도, [마력 공격]은 공격 + 상대 방어(N까지) · 반격엔 없음
                {
                    var d = SetT(Mk("A3-01"), 3, 0, 9); var a = SetT(Mk("B2-26"), 1, 2, 9);
                    var P = new[] { S(0, a), S(1, d) }; Fight(P, 0);
                    Ok(Engine.AbilOf(D, d).magic && a.t.dmg == 3, "반격이 방 2를 무시 (" + a.t.dmg + ")");
                }
                {
                    Ok(Engine.MrArc(5, 2, 2).dmg == 7 && Engine.MrArc(5, 4, 2).dmg == 7 && Engine.MrArc(5, 3, 0).dmg == 2, "공 5 · 방 2 → 7, 방 4(N 2) → 7, 없으면 2");
                    var a = SetT(Mk("B2-26"), 5, 0, 9); var d = SetT(Mk("B2-26"), 4, 2, 9); a.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(Gx("arcane", 2));
                    var P = new[] { S(0, a), S(1, d) }; Fight(P, 0);
                    Ok(d.t.dmg == 7, "공격: 5 + 방 2 = 7 (" + d.t.dmg + ")");
                    var b = SetT(Mk("B2-26"), 3, 1, 9); var e = SetT(Mk("B2-26"), 5, 2, 9); e.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(Gx("arcane", 2));
                    var Q = new[] { S(0, b), S(1, e) }; Fight(Q, 0);
                    Ok(b.t.dmg == 4, "반격엔 마력 공격 없음: 5 − 방 1 = 4 (" + b.t.dmg + ")");
                }

                // v3.95 별의 문자(US-A3-1) → 마족 그믐의 계약서: 깃발 · 이름 · 효과 · 저장 덱 정리
                Ok(Card("US-A3-1").group == "A1" && Card("US-A3-1").name == "그믐의 계약서" && Grade("US-A3-1") == "epic" && Card("US-A3-1").type == "hand" && Card("US-A3-1").lv == 1, "그믐의 계약서: 마족 · 에픽 핸드 L1");
                {
                    // deckable(c, g) = !!c && c.group === g && !c.retired (js/cards.js 672) — 식 그대로
                    Func<CardDef, string, bool> deckable = (c, g) => c != null && c.group == g && !c.retired;
                    var us = Card("US-A3-1");
                    Ok(deckable(us, "A1") && !deckable(us, "A3") && CardFns.CardsOfGroup(D, "A1").Contains(us) && !CardFns.CardsOfGroup(D, "A3").Contains(us), "그믐의 계약서: 마족 덱에만");
                }
                // JS는 DECK_LISTS · HARD_DECK_LISTS(js/decks.js) 원표를 본다 — Core는 그것을 만든 STARTER_DECKS · HARD_DECKS를 가진다(표에 있으면 여기에도 있다)
                Ok(D.STARTER_DECKS.All(kv => !kv.Value.ContainsKey("US-A3-1")) && D.HARD_DECKS.All(kv => !kv.Value.ContainsKey("US-A3-1")), "기본 · 정예 덱에 없음");
                Skip("저장한 엘프 덱에서 빼고 같은 장수로 채움 · 보유는 그대로", "economy: Store.fixMovedCards(js/store.js 저장 덱 정리)");
            });
        }
    }
}
