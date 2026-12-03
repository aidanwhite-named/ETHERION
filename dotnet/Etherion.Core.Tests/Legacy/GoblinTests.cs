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
    // tools/goblin/test.js — v3.73 잿불 고블린 시험: [점화] · 화상 · [화염 갑주] · 도화선 · 기폭 · 불의 장막 · 연막탄 · 레어 오라
    public class GoblinTests
    {
        static int Hp(CardInst u) { return Engine.HpLeft(u); }
        static int Sc(CardInst u) { return u.t.keep != null && u.t.keep.scorch != null ? u.t.keep.scorch.Value : 0; }
        static string Bl(CardInst u) { return string.Join(",", Engine.GbBurns(u).Select(x => x.n)); }
        static string BlSorted(CardInst u) { return string.Join(",", Engine.GbBurns(u).Select(x => x.n.ToString()).OrderBy(s => s, StringComparer.Ordinal)); }
        static void Tick(CombatCtx X) { Engine.GbBurnTick(X, () => { }); }
        static CombatCtx X0(Player[] P, int ai, int turn, int? seed = null) { return Ctx(P, ai, turn, seed); }
        static Player Sd(int idx, params string[] ids) { return Side(idx, ids, 30); }

        [Fact]
        public void Run_Goblin()
        {
            LegacyKit.Run("goblin", () =>
            {
                /* 카드 데이터 */
                Ok(Card("B1-03").gift.ignite == 1 && Card("B1-03").a == 4 && Card("B1-03").h == 1, "포연 척후병 L1 [점화 1] 4/0/1");
                Ok(Card("B1-41").gift.farmor == 1 && Card("B1-03").gift.ignite == 1, "1레벨 [점화] · 2레벨 [화염 갑주]");
                Ok(Card("B1-42").gift.farmor == 1 && Card("B1-42").gift.thorns == 0 && Card("B1-43").gift.farmor == 1 && Card("B1-43").gift.thorns == 0, "고블린 가시 → 화염 갑주");
                Ok(Card("B1-22").gift.ignite == 2 && Card("B1-31").gift.ignite == 2 && !T(Card("B1-08").gift.ranged) && !T(Card("B1-02").gift.shred), "화염방사병 · 포병 원수 [점화 2], 일반으로 내린 카드는 능력 없음");
                Ok(new[] { "B1-04", "B1-09", "B1-20" }.All(id => Retired(id) && !D.CARD_LIST.Any(x => x.id == id)), "레거시 3장(장전 수습생 · 고블린 포수 · 작렬 척탄대)");
                Ok(new[] { "B1-04", "B1-09", "B1-20" }.All(id => !D.STARTER_DECKS["B1"].ContainsKey(id) && !D.HARD_DECKS["B1"].ContainsKey(id)), "기본 · 정예 덱에 레거시 없음");
                { /* 카드 풀: 다른 깃발처럼 고급 9장 이하 · 레벨마다 2장까지 · 일반 21~24 · 일반은 능력 없음 */
                    var us = AllCards.Where(x => x.type == "unit" && x.group == "B1" && !Retired(x.id) && string.IsNullOrEmpty(x.@base) && !Regex.IsMatch(x.id, "^TK-")).ToList();
                    var unc = us.Where(u => Grade(u) == "uncommon").ToList(); var com = us.Where(u => Grade(u) == "common").ToList(); var lv = new SortedDictionary<int, int>();
                    foreach (var u in unc) { int had; lv.TryGetValue(u.lv, out had); lv[u.lv] = had + 1; }
                    Ok(unc.Count >= 6 && unc.Count <= 9 && lv.Values.All(n => n <= 2) && lv.Count == 7, $"고급 {unc.Count}장 · 레벨마다 {{{string.Join(",", lv.Select(kv => "\"" + kv.Key + "\":" + kv.Value))}}}");
                    Ok(com.Count >= 21 && com.Count <= 24 && com.All(u => u.gift == null || u.gift.KeyOrder.Count(k => k != "slotKeys" && k != "evKind" && k != "evN") == 0), $"일반 {com.Count}장 · 능력 없음");
                    Ok(unc.Count(u => u.gift.ignite != 0) == 4 && unc.Count(u => u.gift.farmor != 0) == 3, "고급: [점화] 4 · [화염 갑주] 3");
                }
                Ok(Card("SP-B1").gift.ignite == 2 && Card("SP-B1").gift.@throw == 0 && Card("EP-B1-3").gift.ignite == 2 && Card("PN-B1-E").gift.ignite == 1, "고블린 [사격 N] → [점화 N]");
                Ok(Card("IR-B1").item.ignite == 1 && Card("IB1-5").item.@throw == 0 && T(Card("IB1-5").item.ranged) && Card("IB1-2").item.@throw == 2, "아이템 사격 → 점화, 투척은 그대로 (v3.80 화염포는 고급 서브 능력 [원거리])");
                Ok(CardFns.ItemAbilities(D, AbSrc.Of(Card("B1-42").gift)).Contains("[화염 갑주 1]") && CardFns.ItemAbilities(D, AbSrc.Of(Card("B1-13").gift)).Contains("[점화 1]"), "카드 글 [점화] · [화염 갑주]");
                // SIM_UNITS(js/cards.js 원표)는 Core에 내보내지 않았다 — 그 표로 만든 카드(CARDS)에서 같은 식을 본다
                Ok(!AllCards.Any(u => Regex.IsMatch(u.id, "B1") && u.gift != null && u.gift.@throw != 0 && u.gift.every != 0), "고블린 유닛에 [사격] 없음");
                Ok(Card("SP-A3").gift.@throw != 0 && Card("SP-A3").gift.every != 0, "다른 깃발 [사격]은 그대로");
                Ok(D.KW.RARE_AURA["B1"].eff.a == 1 && !D.KW.RARE_AURA["B1"].eff.Has("snipe"), "레어 오라 [포격 지휘] 공격 +1");
                Ok(Card("MB-04").name == "도화선" && Card("SB1-05").name == "기폭" && Card("SB1-05").type == "any" && Card("SB1-03").name == "불의 장막" && Card("SB1-03").type == "def" && Card("SB1-01").type == "def", "마법 4장 이름 · 종류");

                /* [점화] v3.92: 맞붙어 공격한 상대에 화상(붙은 그 자리 피해 없음) · 쓰러뜨린 상대에는 없음 */
                {
                    var P = new[] { Sd(0, "B1-03"), Sd(1, "B1-43", "G1-01") }; var X = Fight(P, 0, 1);
                    var big = P[1].field.FirstOrDefault(u => u != null && u.id == "B1-43"); var back = P[1].field.FirstOrDefault(u => u != null && u.id == "G1-01");
                    int d0 = big.t.dmg;
                    Ok(big != null && Sc(big) == 1 && !big.t.keep.scorchT.IsNullish && big.t.keep.scorchT.Value == 1 && Sc(back) == 0, "[점화 1] → 공격한 앞 유닛에 화상 1, 뒤 유닛은 없음");
                    // 같은 턴에는 터지지 않음
                    Tick(X); Ok(Sc(big) == 1 && big.t.dmg == d0, "붙은 턴에는 터지지 않음");
                    // 다음 턴 전투 시작: 한 번 터지고 꺼짐
                    Engine.ResetTurn(D, big, false, null); var X2 = X0(P, 1, 2); Tick(X2);
                    Ok(Sc(big) == 0 && big.t.dmg == 1, "다음 턴 시작 때 체력 −1 · 꺼짐 (" + big.t.dmg + ")");
                    Tick(X0(P, 0, 3)); Ok(big.t.dmg == 1, "한 번만 터짐");
                }
                {
                    var P = new[] { Sd(0, "B1-22"), Sd(1, "G1-01", "B1-43") }; Fight(P, 0, 1);
                    var f = P[1].field.FirstOrDefault(u => u != null && u.id == "G1-01"); var w = P[1].field.FirstOrDefault(u => u != null && u.id == "B1-43");
                    Ok((f == null || !f.t.alive) && Sc(w) == 0, "[점화] 공격으로 쓰러뜨리면 화상 없음 · 다른 유닛에도 안 옮김");
                }
                /* v3.92 [불씨 전염]은 한 턴에 한 번만 */
                {
                    var P = new[] { Sd(0, "UN-B1-7"), Sd(1, "G1-01", "G1-01") }; Prep(P);
                    var src = P[0].field[0]; var a = P[1].field[0]; var b = P[1].field[1]; var X = X0(P, 0, 5);
                    Engine.UOnHit(X, src, a, 3, false); Engine.UOnHit(X, src, b, 3, false);
                    Ok(!a.t.keep.ember.IsNullish && a.t.keep.ember.Value == 5 && (b.t.keep == null || b.t.keep.ember.IsNullish), "[불씨 전염] 같은 턴 두 번째 상대에는 안 붙음");
                    Engine.UOnHit(X0(P, 0, 6), src, b, 3, false); Ok(!b.t.keep.ember.IsNullish && b.t.keep.ember.Value == 6, "[불씨 전염] 다음 턴에는 다시 붙음");
                }
                /* 화상은 쌓인다 · 방어 무시 · 쓰러뜨리면 붙인 유닛 몫 */
                {
                    var P = new[] { Sd(0, "B1-22"), Sd(1, "B2-24") }; Prep(P); var f = P[1].field[0];
                    var X = X0(P, 0, 1); Engine.GbScorch(X, f, 2, P[0].field[0].uid); Engine.GbScorch(X, f, 2, P[0].field[0].uid);
                    Ok(Sc(f) == 4, "화상 쌓임 2+2=4");
                    var X2 = X0(P, 1, 2); Tick(X2);
                    Ok(!f.t.alive && !f.t.killer.IsNullish && f.t.killer.Value == P[0].field[0].uid, "방어 2 · 체력 3 유닛이 화상 4로 쓰러짐(방어 무시) · 붙인 유닛이 쓰러뜨림");
                }
                /* [화염 갑주] */
                {
                    var P = new[] { Sd(0, "B1-36"), Sd(1, "B1-42") }; Fight(P, 0, 1);
                    var a = P[0].field[0]; Ok(a != null && a.t.alive && Sc(a) == 1, "[화염 갑주 1] 공격해 온 유닛에 화상 1 (" + (a != null ? (int?)Sc(a) : null) + ")");
                }
                {
                    var P = new[] { Sd(0, "B1-36"), Sd(1, "B1-42") }; Prep(P);
                    var gm = new OrderedMap<string, JsNumBool>(); gm["ranged"] = JsNumBool.FromBool(true); P[0].field[0].t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(gm);
                    var X = X0(P, 0, 1, 3); Engine.RunCombatCore(X); Ok(Sc(P[0].field[0]) == 0, "원거리 공격자에게는 화상 없음(v3.88)");
                }
                /* 도화선: 맨 앞 피해 1 · 화상 3 */
                {
                    var P = new[] { Sd(0, "MB-04"), Sd(1, "B1-43", "G1-01") }; Prep(P);
                    var X = X0(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); var f = P[1].field[0];
                    Ok(f.t.dmg == 1 && Sc(f) == 3 && Sc(P[1].field[1]) == 0, "도화선: 맨 앞 피해 1 · 화상 3");
                }
                /* 기폭: 맨 앞 화상 2 → 모두 터뜨림 (+2) */
                {
                    var P = new[] { Sd(0, "SB1-05"), Sd(1, "B1-43", "UP-B1-24", "G1-01") }; Prep(P);
                    var X = X0(P, 0, 1); var f = P[1].field[0]; var s = P[1].field[1]; var t = P[1].field[2]; Engine.GbScorch(X, s, 1, null);
                    Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(f.t.dmg == 4 && s.t.dmg == 3 && t.t.dmg == 0 && Sc(f) == 0 && Sc(s) == 1 && Sc(t) == 0, $"기폭: 맨 앞 2+2=4 · 화상 1 유닛 1+2=3 · 화상 없는 유닛 그대로 · 맨 앞 [화상 2]가 옆에 1 번짐 ({f.t.dmg}/{s.t.dmg}/{t.t.dmg} · {Sc(s)})");
                }
                /* v3.88 [화상 N]은 따로따로 쌓이고, 터지면 양옆에 [화상 N−1] */
                {
                    var P = new[] { Sd(0, "B1-22"), Sd(1, "B1-43", "UP-B1-24", "B2-24", "G1-01") }; Prep(P);
                    var a = P[1].field[0]; var b = P[1].field[1]; var d = P[1].field[2]; var e = P[1].field[3]; int by = P[0].field[0].uid;
                    Engine.GbScorch(X0(P, 0, 1), b, 3, by); Engine.GbScorch(X0(P, 0, 1), b, 2, by);
                    Ok(Bl(b) == "3,2" && Sc(b) == 5, "[화상 3] [화상 2] 따로 쌓임 (" + Bl(b) + ")");
                    Tick(X0(P, 1, 2));
                    Ok(b.t.dmg == 5 && Sc(b) == 0 && Bl(a) == "2,1" && Bl(d) == "2,1" && Sc(e) == 0, $"터짐 3+2 · 양옆에 [화상 2] [화상 1] ({b.t.dmg} · {Bl(a)} · {Bl(d)} · {Bl(e)})");
                    Tick(X0(P, 1, 2)); Ok(a.t.dmg == 0, "옮겨붙은 턴에는 터지지 않음");
                    Tick(X0(P, 0, 3));
                    Ok(Bl(b) == "1,1" && Bl(e) == "1", $"다음 턴: 2는 양옆에 1, 1은 번지지 않음 (가운데 {Bl(b)} · 끝 {Bl(e)})");
                    a.t.keep.scorch = 0; Ok(Engine.GbBurns(a).Count == 0, "다른 규칙이 화상을 지우면(정화) 목록도 꺼짐");
                }
                /* v3.88 화약통 깔기: 이 마법 자리와 빈 칸마다 화약통 → 다음 턴 첫 공격 전 같은 칸 번호의 상대에 [화상 3] (2026-11-28) */
                {
                    var P = new[] { Sd(0, "B1-12", "RB1-1"), Sd(1, "B1-43", "UP-B1-24", "B2-24") }; Prep(P);
                    var X = X0(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[1], 1); Engine.PackField(D, P[0]);
                    var kegs = P[0].field.Where(u => u != null && u.id == "TK-U-BOMB").ToList();
                    Ok(kegs.Count == 4 && kegs.All(k => k.t.keep.face == 3), "화약통 깔기: 빈 칸 3 + 마법 자리 1 = 화약통 4개");
                    Engine.UBombs(X0(P, 0, 1), () => { }); Ok(P[0].field.Count(u => u != null && u.id == "TK-U-BOMB" && u.t.alive) == 4, "놓은 턴에는 터지지 않음");
                    var X2 = X0(P, 1, 2); Engine.UBombs(X2, () => { }); var F = P[1].field;
                    Ok(Sc(F[0]) == 0 && Sc(F[1]) == 3 && Sc(F[2]) == 3, $"다음 턴: 같은 칸 번호의 상대에만 [화상 3], 그 칸이 비면 불발 ({Sc(F[0])},{Sc(F[1])},{Sc(F[2])})");
                    Ok(Card("RB1-1").name == "화약통 깔기" && Card("RB1-1").comeback && Card("RB1-1").limit == 1 && Card("SB1-08").name == "화약고 폭파" && Card("SB1-08").type == "any", "역전 마법 화약통 깔기 · 짝 화약고 폭파(공용)");
                }
                /* v3.88 화약고 폭파: 화약통 N개를 터뜨려 부수고(화약통 저마다의 화상 없음), 상대 앞 N기 체력 −N² · [화상 2], 아군 전체 체력 −N */
                {
                    var P = new[] { Sd(0, "B1-43", "RB1-1", "SB1-08"), Sd(1, "B1-43", "UP-B1-24", "B2-24", "G1-01") }; Prep(P);
                    var X = X0(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[1], 1);
                    int n = P[0].field.Count(u => u != null && u.id == "TK-U-BOMB"); var F = P[1].field.Take(4).ToList(); var me = P[0].field[0];
                    Engine.CastSpell(X, 0, P[0].field.First(x => x != null && x.id == "SB1-08"), 1);
                    Ok(n == 3 && F[0].t.dmg == 9 && F[1].t.dmg == 9 && F[2].t.dmg == 9 && F[3].t.dmg == 0 && me.t.dmg == 3,
                        $"화약고 폭파: 화약통 {n}개 → 상대 앞 3기 체력 −9, 넷째 그대로, 아군 −3 ({string.Join(",", F.Select(u => u.t.dmg))} · 아군 {me.t.dmg})");
                    Ok(Bl(F[0]) == "2" && Bl(F[1]) == "2" && (!F[2].t.alive || Bl(F[2]) == "2") && Sc(F[3]) == 0 && Sc(me) == 0 && !P[0].field.Any(u => u != null && u.id == "TK-U-BOMB" && u.t.alive), $"맞고 살아남은 상대만 [화상 2] 하나씩(화약통 저마다의 화상 없음) · 화약통은 부서짐 ({string.Join(" / ", F.Select(Bl))})");
                }
                {
                    var P = new[] { Sd(0, "SB1-08", "B1-43"), Sd(1, "B1-43") }; Prep(P); var X = X0(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[1].field[0].t.dmg == 0 && P[0].field[1].t.dmg == 0, "화약통이 없으면 아무 일도 없음");
                }
                /* 불의 장막: 맨 앞 2기 체력 +1 · [화염 갑주 2] */
                {
                    var P = new[] { Sd(0, "SB1-03", "B1-02", "B1-12", "B1-13"), Sd(1, "G1-01") }; Prep(P);
                    var X = X0(P, 1, 1); int h0 = P[0].field[1].t.h; Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Func<CardInst, int> ab = u => Engine.AbilOf(D, u).farmor;
                    Ok(ab(P[0].field[1]) == 2 && ab(P[0].field[2]) == 2 && ab(P[0].field[3]) == 0 && P[0].field[1].t.h == h0 + 1, "불의 장막: 맨 앞 2기 체력 +1 · [화염 갑주 2]");
                }
                /* 연막탄: 뒤 3칸 공격 −2, 화상 있으면 −2 더 */
                {
                    var P = new[] { Sd(0, "SB1-01"), Sd(1, "B1-31", "B1-27", "B1-26") }; Prep(P);
                    var X = X0(P, 1, 1); var U = P[1].field.Where(u => u != null).ToList(); var a0 = U.Select(u => u.t.a).ToList(); Engine.GbScorch(X, U[1], 1, null);
                    Engine.CastSpell(X, 0, P[0].field[0], 1); var d = U.Select((u, i) => a0[i] - u.t.a).ToList();
                    Ok(d[0] == 2 && d[1] == 4 && d[2] == 2, "연막탄: 화상 있는 유닛만 공격 −4 (" + string.Join(",", d) + ")");
                }
                /* v3.95 불씨 뿌리기(MB-05) · 불바람(NB1-3): 뒤 칸 포격 → [화상] */
                // SPELLTUNE_GRADES(원표)는 Core에 없다 — 같은 값을 정하는 등급(Grade)으로 본다
                Ok(Card("MB-05").name == "불씨 뿌리기" && Card("MB-05").lv == 2 && Card("NB1-3").name == "불바람" && Card("NB1-3").lv == 3 && Grade("NB1-3") == "rare" && !Regex.IsMatch(Card("MB-05").name + Card("NB1-3").name, "고블린"), "불씨 뿌리기 L2 · 불바람 L3 레어, 이름에 고블린 없음");
                {
                    var P = new[] { Sd(0, "MB-05"), Sd(1, "B1-31", "B1-27", "B1-26") }; Prep(P);
                    var X = X0(P, 0, 1); var U = P[1].field.Where(u => u != null).ToList(); var d0 = U.Select(u => u.t.dmg).ToList(); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(Bl(U[0]) == "2" && Bl(U[1]) == "2" && Sc(U[2]) == 0 && U.Select((u, i) => u.t.dmg == d0[i]).All(x => x), "불씨 뿌리기: 맨 앞 2기 [화상 2], 바로 피해 없음");
                }
                {
                    var P = new[] { Sd(0, "NB1-3"), Sd(1, "B1-31", "B1-27", "B1-26") }; Prep(P);
                    var X = X0(P, 0, 1); var U = P[1].field.Where(u => u != null).ToList(); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(BlSorted(U[0]) == "1,3" && Sc(U[0]) == 4 && BlSorted(U[1]) == "1" && BlSorted(U[2]) == "1", "불바람: 전체 [화상 1] · 맨 앞은 [화상 3] 따로 (" + string.Join(" / ", U.Select(BlSorted)) + ")");
                }
                /* 레어 오라: 양옆 공격 +1 */
                {
                    var P = new[] { Sd(0, "B1-02", "PN-B1-R", "B1-12"), Sd(1, "G1-01") }; Prep(P);
                    var a0 = new[] { P[0].field[0].t.a, P[0].field[2].t.a }; var X = X0(P, 0, 1); Engine.RareAuraSync(X);
                    Ok(P[0].field[0].t.a == a0[0] + 1 && P[0].field[2].t.a == a0[1] + 1, "[포격 지휘 1] 양옆 공격 +1");
                }
            });
        }

        // 실제 대전은 오래 걸려 따로 뗀다(Category=Slow) — 검사 · 판 수는 그대로
        [Fact]
        [Trait("Category", "Slow")]
        public void Run_Goblin_Games()
        {
            LegacyKit.Run("goblin-games", () =>
            {
                /* 기본 덱 · 정예 덱 판 몇 개가 끝까지 돈다 — 고정 시드(500 + i)로 Headless.Play */
                {
                    int done = 0; var b4 = new[] { "B2", "G1", "A1", "G3" };
                    for (int i = 0; i < b4.Length; i++)
                    {
                        var b = b4[i];
                        var g = Headless.Play(D, new MatchCfg
                        {
                            mode = "ai", speed = 0, headless = true, seed = 500 + i,
                            p0 = new SideCfg { name = "A", group = "B1", cards = i % 2 != 0 ? D.HARD_DECKS["B1"] : D.STARTER_DECKS["B1"], isAI = true },
                            p1 = new SideCfg { name = "B", group = b, cards = D.STARTER_DECKS[b], isAI = true },
                        }, new AiNormal(), new AiNormal());
                        if (g.winner == 0 || g.winner == 1) done++;
                    }
                    Ok(done == 4, "고블린 덱 4판이 끝까지 돈다");
                }
            });
        }
    }
}
