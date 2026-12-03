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
    // tools/itemrework/test.js — v3.80 아이템 등급 규칙 · v3.81 스페셜 아이템 능력 9가지
    public class ItemreworkTests
    {
        int TU = 8000000;

        // JS side(idx, ids, life): ids의 원소는 카드 id · { id, item, summoned } — itemrework의 side는 summoned도 받는다
        Player ISide(int idx, params (string id, string item, int? summoned)[] ids)
        {
            var f = new List<CardInst>();
            foreach (var o in ids)
                f.Add(o.id == null ? null : new CardInst { uid = ++TU, id = o.id, summoned = o.summoned, item = o.item != null ? JsNullable<ItemInst>.Of(new ItemInst { id = o.item, coins = new List<CoinState>() }) : JsNullable<ItemInst>.Null });
            while (f.Count < D.RULES.slots) f.Add(null);
            return new Player { idx = idx, name = "P" + idx, life = 40, crystals = new List<string>(), burn = new List<string>(), reload = 0, bonus = 0, field = f };
        }

        static (string, string, int?) S(string id, string item = null, int? summoned = null) { return (id, item, summoned); }

        static List<string> AbKeys(ItemDef it) { return CardFns.ItemAbilities(D, AbSrc.Of(it)); }

        static CardInst Unit(Player[] P, int i) { return P[i].field[0]; }

        static CombatCtx X0(Player[] P, int ai, int turn = 1) { return Ctx(P, ai, turn, 5); }

        // JS는 CARD_LIST를 훑지만 여기는 AllCards(D.CARDS 차례)를 훑는다 — 조건(레벨 · 특수 · 고유 아님 등)에 맞는 체력 최대 카드를 .First()로 고르므로 같은 id가 나온다(체력 최대 동률이면 차례가 갈릴 수 있음)
        string Plain(int min)
        {
            return AllCards.Where(x => x.type == "unit" && (x.co == null || x.co.Count == 0) && x.gift == null && x.pin == null && x.@lock == null && !x.special && !x.unique && x.h >= min)
                .OrderByDescending(x => x.h).First().id;
        }

        [Fact]
        public void Run_ItemRework()
        {
            LegacyKit.Run("itemrework", () =>
            {
                var LIST = D.CARD_LIST;
                /* ---------- v3.80 등급 규칙 ---------- */
                {
                    var items = LIST.Where(x => x.type == "item").ToList();
                    var bad = items.Where(x => Grade(x) != "special" && (x.lv > 3 || AbKeys(x.item).Count(s => !new Regex("^\\[(버팀|고정|눌림)").IsMatch(s)) > 1)).ToList();
                    Ok(bad.Count == 0, "스페셜 말고는 3레벨까지 · 능력 1개까지 " + string.Join(" ", bad.Select(x => x.id)));
                    Ok(items.Where(x => Grade(x) == "epic").All(x => x.lv == 2 || x.lv == 3), "에픽은 2 · 3레벨만");
                    Ok(items.Where(x => x.lv == 4).All(x => Grade(x) == "special"), "4레벨 아이템은 스페셜만");
                    Ok(Grade("PI-G3") == "epic" && Card("PI-G3").item.mesmer && Card("PI-G3").limit == 1, "노래 에픽 마렌시아의 비늘 [매혹] · 덱에 1장");
                }

                /* ---------- v3.81 스페셜 9장 ---------- */
                var SP = new Dictionary<string, string[]>
                {
                    ["SR-B1"] = new[] { "불꽃 사냥", "점화 2" }, ["SR-B2"] = new[] { "되받기", "방패 반격" }, ["SR-B3"] = new[] { "과부하", "증폭 1" }, ["SR-G1"] = new[] { "포식", "관통" },
                    ["SR-G2"] = new[] { "뿌리 흡수", "가시 2" }, ["SR-G3"] = new[] { "밀물", "방어 이용 2" }, ["SR-A1"] = new[] { "심판", "방어무시" }, ["SR-A2"] = new[] { "경계의 화살", "원거리" },
                    ["SR-A3"] = new[] { "표식", "사격 1" },
                };
                foreach (var id in SP.Keys)
                {
                    var C = Card(id); var a = AbKeys(C.item);
                    Ok(C != null && C.lv == 4 && Grade(id) == "special" && C.limit == 1 && LIST.Any(x => x.id == id), id + " 4레벨 스페셜 · 덱에 1장 · 카드 목록에 있음");
                    Ok(a.Count == 2 && a[0] == "[" + SP[id][0] + "]" && a[1] == "[" + SP[id][1] + "]", id + " 능력 차례 " + string.Join(" ", a));
                }
                var five = new[] { "I4-2", "IB3-7", "IG1-5", "IG2-4", "IG3-7" };
                Ok(five.All(id => Retired(id) && !LIST.Any(x => x.id == id)), "바탕 일반 5장은 레거시");
                Ok(five.All(id => D.STARTER_DECKS.All(kv => !kv.Value.ContainsKey(id)) && D.HARD_DECKS.All(kv => !kv.Value.ContainsKey(id))), "기본 · 정예 덱에 바탕 카드 없음");

                /* 능력 없는 보통 유닛 (코인 · 능력 · 표시 없음) */
                string TANK = Plain(8), U = Plain(3);

                /* [불꽃 사냥]: 화상 붙은 상대에게 피해 + 화상 */
                {
                    Func<int, int> run = s =>
                    {
                        var P = new[] { ISide(0, S(U, "SR-B1")), ISide(1, S(TANK)) }; Prep(P); var d = Unit(P, 1);
                        if (s != 0) { d.t.keep.scorch = s; d.t.keep.scorchT = 1; }
                        var X = X0(P, 0); Engine.AttackOne(X, Unit(P, 0)); return d.t.dmg;
                    };
                    Ok(run(2) - run(0) == 2, "[불꽃 사냥] 화상 2 → 피해 +2 (" + run(0) + " → " + run(2) + ")");
                }
                /* [되받기]: 방어가 막은 만큼 공격자 체력 − (2026-11-22 상한 없음) */
                {
                    var P = new[] { ISide(0, S(U)), ISide(1, S(TANK, "SR-B2")) }; Prep(P); var a = Unit(P, 0); var d = Unit(P, 1);
                    d.t.d = 2; a.t.a = 5; var X = X0(P, 0); int h0 = a.t.dmg; Engine.AttackOne(X, a);
                    int back = Math.Max(0, d.t.a + d.t.d - a.t.d);   // [방패 반격] 반격 = 공 + 방
                    Ok(a.t.dmg - h0 >= 2 + Math.Min(back, 99) - 0 && a.t.dmg - h0 <= 2 + back, "[되받기] 방어 2가 막은 2를 되돌림 (받은 피해 " + (a.t.dmg - h0) + ")");
                }
                {
                    var P = new[] { ISide(0, S(U)), ISide(1, S(TANK, "SR-B2")) }; Prep(P); var a = Unit(P, 0); var d = Unit(P, 1);
                    d.t.d = 9; a.t.a = 6; a.t.h = 99; var X = X0(P, 0); Engine.SpRiposte(X, a, d, 6); Ok(a.t.dmg == 6, "[되받기] 상한 없음 — 막은 6을 모두 (" + a.t.dmg + ")");
                }
                /* [과부하]: 내 마법마다 공격 +1, +3까지 */
                {
                    var P = new[] { ISide(0, S(U, "SR-B3")), ISide(1, S(TANK)) }; Prep(P); var u = Unit(P, 0); int a0 = u.t.a; var X = X0(P, 0);
                    for (int i = 0; i < 5; i++) Engine.UOnCast(X, 0, new CardInst { uid = 1, id = "MB-04" });
                    Ok(u.t.a == a0 + 3, "[과부하] 마법 5번 → 공격 +3 (" + a0 + " → " + u.t.a + ")");
                    Engine.UOnCast(X, 1, new CardInst { uid = 2, id = "MB-04" }); Ok(u.t.a == a0 + 3, "[과부하] 상대 마법에는 오르지 않음");
                }
                /* [포식] · [심판]: 쓰러뜨리면 */
                {
                    var P = new[] { ISide(0, S(U, "SR-G1")), ISide(1, S(U)) }; Prep(P); var k = Unit(P, 0); var v = Unit(P, 1); var X = X0(P, 0);
                    int a0 = k.t.a, h0 = k.t.h; v.t.alive = false; v.t.killer = k.uid; Engine.SpOnKill(X, P[0], k, v);
                    Ok(k.t.a == a0 + 1 && k.t.h == h0 + 1 && k.t.keep.grow["a"] == 1 && k.t.keep.grow["h"] == 1, "[포식] 공 +1 · 체 +1, 판 끝까지(keep.grow)");
                    for (int i = 0; i < 4; i++) Engine.SpOnKill(X, P[0], k, v); Ok(k.t.keep.grow["a"] == 3 && k.t.keep.grow["h"] == 3, "[포식] 각 +3까지");
                    Engine.ResetTurn(D, k, false, null); Ok(k.t.a == Card(U).a + Card("SR-G1").a + 3, "[포식] 다음 턴에도 남음");
                }
                {
                    var P = new[] { ISide(0, S(U, "SR-A1")), ISide(1, S(U)) }; P[0].life = 30; P[1].life = 30; Prep(P); var k = Unit(P, 0); var v = Unit(P, 1); var X = X0(P, 0);
                    v.t.alive = false; Engine.SpOnKill(X, P[0], k, v); Ok(P[0].life == 31, "[심판] 쓰러뜨리면 생명 +1 (" + P[0].life + ")");
                    Engine.SpOnKill(X, P[0], k, v); Ok(P[0].life == 31, "[심판] 턴에 한 번"); v.t.killVia = "chain"; X.turn = 2; Engine.SpOnKill(X, P[0], k, v); Ok(P[0].life == 31, "[심판] 연쇄로 쓰러뜨린 것은 세지 않음");
                }
                /* [뿌리 흡수] */
                {
                    var P = new[] { ISide(0, S(U)), ISide(1, S(TANK, "SR-G2")) }; Prep(P); var a = Unit(P, 0); var d = Unit(P, 1); a.t.h = 99; d.t.dmg = 3; var X = X0(P, 0);
                    Engine.SpDrain(X, a, d); Ok(a.t.dmg == 1 && d.t.dmg == 2, "[뿌리 흡수] 공격자 체력 −1 · 이 유닛 +1");
                }
                /* [밀물] · [경계의 화살]: 전투가 시작될 때 */
                {
                    var P = new[] { ISide(0, S(U, "SR-G3"), S(TANK)), ISide(1, S(U)) }; Prep(P); P[0].field[1].t.dmg = 3; P[0].field[0].t.dmg = 1; var X = X0(P, 0);
                    Engine.SpCombatStart(X); Ok(P[0].field[1].t.dmg == 1 && P[0].field[0].t.dmg == 1, "[밀물] 가장 다친 아군 체력 +2");
                }
                {
                    var P = new[] { ISide(0, S(TANK, "SR-A2")), ISide(1, S(TANK, null, 3), S(TANK, null, 2)) }; Prep(P); var X = X0(P, 1, 3);
                    Engine.SpCombatStart(X); Ok(P[1].field[0].t.dmg == 3 && P[1].field[1].t.dmg == 0, "[경계의 화살] 이번 턴 새로 놓인 상대만 체력 −3");
                }
                /* [표식]: 피해를 준 상대 방어 −2, 턴에 한 번 */
                {
                    var P = new[] { ISide(0, S(U, "SR-A3")), ISide(1, S(TANK)) }; Prep(P); var s = Unit(P, 0); var d = Unit(P, 1); d.t.d = 3; var X = X0(P, 0);
                    Engine.SpMark(X, s, d); Engine.SpMark(X, s, d); Ok(d.t.d == 1, "[표식] 방어 −2, 턴에 한 번 (" + d.t.d + ")");
                }
            });
        }

        // 실제 대전은 오래 걸려 따로 뗀다(Category=Slow) — 검사 · 판 수는 그대로
        [Fact]
        [Trait("Category", "Slow")]
        public void Run_ItemRework_Games()
        {
            LegacyKit.Run("itemrework-games", () =>
            {
                /* 실제 판이 돌아가는지 (스페셜을 낀 덱 대전) */
                {
                    var errs = new List<string>();
                    foreach (var g in new[] { "B1", "B2", "B3", "G1", "G2", "G3", "A1", "A2", "A3" })
                    {
                        var d = new OrderedMap<string, int>(); foreach (var kv in D.STARTER_DECKS[g]) d[kv.Key] = kv.Value; d["SR-" + g] = 1;
                        var og = g == "B2" ? "G1" : "B2";
                        for (int i = 0; i < 4; i++)
                        {
                            try
                            {
                                Headless.Play(D, new MatchCfg
                                {
                                    mode = "ai", speed = 0, headless = true, seed = i + 11,
                                    p0 = new SideCfg { name = "A", group = g, cards = d, isAI = true },
                                    p1 = new SideCfg { name = "B", group = og, cards = D.STARTER_DECKS[og], isAI = true },
                                }, new AiNormal(), new AiNormal());
                            }
                            catch (Exception e) { errs.Add(g + ": " + e.Message); }
                        }
                    }
                    Ok(errs.Count == 0, "스페셜을 넣은 덱 대전 36판 오류 없음 " + string.Join(" / ", errs.Take(2)));
                }
            });
        }
    }
}
