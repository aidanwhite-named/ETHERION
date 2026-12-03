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
    // tools/troll/test.js — v3.75 이끼 트롤: 갑옷째 조이기 (덩굴 조이기 · 뿌리 파고들기 · 갑옷째 휘감기, engine SPELL_OPS.armorCrush)
    public class TrollTests
    {
        static bool Has(string re, string s) { return Regex.IsMatch(s, re); }
        static Player Sd(int idx, params string[] ids) { return Side(idx, ids, 40); }
        static void PrepAll(Player[] P) { foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) Engine.ResetTurn(D, it, false, null); }
        static string J(IEnumerable<object> a) { return string.Join(",", a); }

        /* 상대 유닛의 방어 · 체력을 정해 두고 마법 하나를 바로 쓴다. defs = [[방어, 체력, 저주 면역?] ...] */
        static List<(int dmg, int d, bool alive)> Cast(string id, params (int d, int h, bool lk)[] defs)
        {
            var P = new[] { Sd(0, id), Sd(1, defs.Select(_ => "G2-30").ToArray()) }; PrepAll(P);
            for (int i = 0; i < P[1].field.Count; i++)
            {
                var u = P[1].field[i]; if (u == null) continue;
                u.t.d = defs[i].d; u.t.h = defs[i].h; u.t.dmg = 0; u.t.ward = 0; u.t.shield = false; u.t.@lock = defs[i].lk;
            }
            var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
            return P[1].field.Where(u => u != null).Select(u => (u.t.dmg, u.t.d, u.t.alive)).ToList();
        }

        /* 아군 유닛 [체력…]과 상대 유닛 수를 정하고 마법들을 칸 순서대로 바로 쓴다 */
        static (List<(int hp, int h, bool taunt, bool alive)> ally, List<int> foe) Combo(string[] ids, int[] allyH, int foeN, int[] foeD = null)
        {
            var P = new[] { Sd(0, ids.Concat(allyH.Select(_ => "G2-30")).ToArray()), Sd(1, Enumerable.Repeat("G2-30", foeN).ToArray()) };
            foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) { Engine.ResetTurn(D, it, false, null); it.t.dmg = 0; it.t.ward = 0; it.t.shield = false; it.t.taunt = false; }
            var al = P[0].field.Skip(ids.Length).ToList();
            for (int i = 0; i < al.Count; i++) if (al[i] != null && i < allyH.Length) al[i].t.h = allyH[i];
            for (int i = 0; i < P[1].field.Count; i++) { var u = P[1].field[i]; if (u != null) { u.t.h = 30; u.t.d = foeD != null ? foeD[i] : 1; } }
            var X = Ctx(P, 0, 1); for (int i = 0; i < ids.Length; i++) Engine.CastSpell(X, 0, P[0].field[i], i + 1);
            return (P[0].field.Skip(ids.Length).Where(u => u != null).Select(u => (Engine.HpLeft(u), u.t.h, u.t.taunt, u.t.alive)).ToList(), P[1].field.Where(u => u != null).Select(u => u.t.dmg).ToList());
        }

        /* foes = [[공, 방, 체, 보호막?, 저주 면역?] ...] → 상대마다 'x'(쓰러짐) 또는 'a/d/h'(남은 공 · 방 · 체) */
        static List<string> Weight(int[] allyH, params (int a, int d, int h, bool sh, bool lk)[] foes)
        {
            var P = new[] { Sd(0, new[] { "MG-14" }.Concat(allyH.Select(_ => "G2-30")).ToArray()), Sd(1, foes.Select(_ => "G2-30").ToArray()) };
            foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) { Engine.ResetTurn(D, it, false, null); it.t.dmg = 0; it.t.ward = 0; it.t.shield = false; it.t.taunt = false; }
            var al = P[0].field.Skip(1).ToList(); for (int i = 0; i < al.Count; i++) if (al[i] != null && i < allyH.Length) al[i].t.h = allyH[i];
            for (int i = 0; i < P[1].field.Count; i++) { var u = P[1].field[i]; if (u == null) continue; var f = foes[i]; u.t.a = f.a; u.t.d = f.d; u.t.h = f.h; u.t.shield = f.sh; u.t.@lock = f.lk; }
            var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
            return P[1].field.Where(u => u != null).Select(u => u.t.alive ? u.t.a + "/" + u.t.d + "/" + Engine.HpLeft(u) : "x").ToList();
        }

        static int[] Clash(int a, int th, bool ranged, int a2, int th2)
        {
            var P = new[] { Sd(0, "G2-30"), Sd(1, "G2-30") };
            Action<CardInst, int, int, bool> set = (u, aa, tt, rg) =>
            {
                Engine.ResetTurn(D, u, false, null); u.t.a = aa; u.t.d = 0; u.t.h = 20; u.t.dmg = 0; u.t.ward = 0; u.t.shield = false; u.t.thorns = tt; u.t.thornsP = new List<int>(); u.t.noCoin = true; u.t.taunt = false;
                if (rg) { var m = new OrderedMap<string, JsNumBool>(); m["ranged"] = JsNumBool.FromNumber(1); u.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(m); } else u.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Null;
            };
            set(P[0].field[0], a, th, ranged); set(P[1].field[0], a2, th2, false);
            var X = Ctx(P, 0, 1); Engine.AttackOne(X, P[0].field[0]); return new[] { P[0].field[0].t.dmg, P[1].field[0].t.dmg };
        }

        [Fact]
        public void Run_Troll()
        {
            LegacyKit.Run("troll", () =>
            {
                Action<string, string, string, int> card = (id, name, type, lv) => Ok(Card(id).name == name && Card(id).type == type && Card(id).lv == lv && Card(id).group == "G2", $"{id} {name} · {type} · L{lv}");
                card("SG2-01", "덩굴 조이기", "atk", 1);
                card("NG2-1", "뿌리 파고들기", "atk", 2);
                card("MC-14", "갑옷째 휘감기", "any", 3);
                Ok(Grade("SG2-01") == "common" && Grade("NG2-1") == "common" && Grade("MC-14") == "common", "등급 그대로(일반)");
                // DECK_LISTS.G2.cards(js/decks.js 원표)는 Core에 내보내지 않았다 — 그 표에서 만든 STARTER_DECKS.G2가 같은 수를 가진다(cards.js 706: Object.assign({}, DECK_LISTS[g].cards))
                {
                    var dk = D.STARTER_DECKS["G2"]; Func<string, int> n = id => { int v; return dk.TryGetValue(id, out v) ? v : 0; };
                    Ok(n("SG2-01") == 1 && n("MC-14") == 2 && n("SG2-05") == 2 && n("SG2-08") == 0, "기본 덱: 덩굴 조이기 1 · 갑옷째 휘감기 2 · 수액 몰아주기 2 (2026-11-23 기본 덱 규칙: 레어 마법은 숲의 무게 1장 — 고목 내려찍기 없음)");   // v3.82 시뮬레이션 재구성: 덩굴 조이기 2 → 1 · v3.83 혼자 쓰는 고목 내려찍기가 세져 2 → 1
                    Ok(dk.Sum(kv => kv.Value) == 50, "기본 덱 50장");
                }

                // 덩굴 조이기: 방어가 가장 높은 1기에게 방어 ×2 (v3.85 최소 2 없음)
                {
                    var r = Cast("SG2-01", (1, 20, false), (4, 20, false), (2, 20, false));
                    Ok(r[0].dmg == 0 && r[1].dmg == 8 && r[2].dmg == 0, "덩굴 조이기: 방어 4인 1기만 피해 8 (" + string.Join(",", r.Select(x => x.dmg)) + ")");
                    Ok(r[1].d == 4, "덩굴 조이기는 방어를 깎지 않는다");
                }
                { var r = Cast("SG2-01", (0, 20, false), (0, 20, false)); Ok(r.All(x => x.dmg == 0), "모두 방어 0이면 헛됨(최소 피해 없음) (" + string.Join(",", r.Select(x => x.dmg)) + ")"); }
                { var r = Cast("SG2-01", (5, 9, false)); Ok(!r[0].alive, "방어 5 · 체력 9 → 피해 10에 쓰러짐"); }

                // 뿌리 파고들기: 방어 1 이상인 유닛 전체에 방어 +1
                {
                    var r = Cast("NG2-1", (0, 20, false), (3, 20, false), (1, 20, false));
                    Ok(r[0].dmg == 0 && r[1].dmg == 4 && r[2].dmg == 2, "뿌리 파고들기: 방 0 → 0 · 방 3 → 4 · 방 1 → 2 (" + string.Join(",", r.Select(x => x.dmg)) + ")");
                }
                { var r = Cast("NG2-1", (0, 20, false), (0, 20, false)); Ok(r.All(x => x.dmg == 0), "방어가 모두 0이면 헛됨"); }

                // 갑옷째 휘감기: 방어만큼 피해 + 방어 0
                {
                    var r = Cast("MC-14", (3, 20, false), (0, 20, false), (2, 20, true));
                    Ok(r[0].dmg == 3 && r[0].d == 0, "갑옷째 휘감기: 방 3 → 피해 3 · 방어 0 (" + r[0].dmg + ", " + r[0].d + ")");
                    Ok(r[1].dmg == 0 && r[1].d == 0, "방어 0인 유닛은 그대로");
                    Ok(r[2].dmg == 2 && r[2].d == 2, "[저주 면역]이면 피해는 들어가고 방어는 그대로 (" + r[2].dmg + ", " + r[2].d + ")");
                }

                // 글 · 짧은 문구
                Ok(Has("방어가 가장 높은", Card("SG2-01").text) && Has("방어만큼 피해", Card("MC-14").text), "카드 글");

                // 실제 전투: 공격 턴 1번 칸 갑옷째 휘감기 → 뒤에 오는 트롤 유닛이 방어 0이 된 드워프를 친다
                {
                    var P = new[] { Sd(0, "MC-14", "G2-15"), Sd(1, "B2-32") }; foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) { Engine.ResetTurn(D, it, false, null); it.t.noCoin = true; }
                    var d = P[1].field[0]; int d0 = d.t.d; var X = Ctx(P, 0, 1, 3); Engine.RunCombatCore(X);
                    Ok(d0 > 0 && (d.t.dmg >= d0 + 4 || !d.t.alive), $"전투: 방 {d0} 드워프가 휘감기 피해 + 맨몸으로 공격 4를 받음 (피해 {d.t.dmg})");
                }

                // ---------- v3.76 콤보: 수액 몰아주기 · 고목 내려찍기 ----------
                card("SG2-05", "수액 몰아주기", "any", 2);
                card("SG2-08", "고목 내려찍기", "any", 4);
                {
                    var r = Combo(new[] { "SG2-05" }, new[] { 5, 9, 3 }, 2);
                    Ok(string.Join(",", r.ally.Select(u => u.hp)) == "1,17,1", "수액 몰아주기: 체력 5 · 9 · 3 → 1 · 17(9 + 4 + 2 + 내준 2기 × 1) · 1 (" + string.Join(",", r.ally.Select(u => u.hp)) + ")");
                    Ok(r.ally[1].taunt && !r.ally[0].taunt, "받는 쪽만 [수호]");
                    Ok(r.foe.All(x => x == 0), "수액 몰아주기는 상대를 치지 않는다");
                }
                // v3.84.1 그 아군의 체력은 절반(내림), 줄어든 만큼 방어 1 이상인 상대마다 피해
                {
                    var r = Combo(new[] { "SG2-08" }, new[] { 4, 12 }, 3, new[] { 1, 2, 0 });
                    Ok(string.Join(",", r.foe) == "6,6,0" && string.Join(",", r.ally.Select(u => u.hp)) == "4,6", "고목 내려찍기: 체력 12 → 6, 줄어든 6을 방어 있는 상대에게만 (" + string.Join(",", r.foe) + " / " + string.Join(",", r.ally.Select(u => u.hp)) + ")");
                }
                { var r = Combo(new[] { "SG2-08" }, new[] { 11 }, 2, new[] { 1, 1 }); Ok(string.Join(",", r.foe) == "6,6" && r.ally[0].hp == 5, "체력 11 → 5(내림), 줄어든 6만큼 피해 (" + string.Join(",", r.foe) + " / " + r.ally[0].hp + ")"); }
                {
                    var r = Combo(new[] { "SG2-05", "SG2-08" }, new[] { 6, 8, 9 }, 3, new[] { 1, 3, 1 });
                    // 몰아주기: 9 + 5 + 7 + 내준 2기 = 23 → 내려찍기 23 → 11, 줄어든 12씩
                    Ok(string.Join(",", r.foe) == "12,12,12", "콤보: 몰아 받은 체력 23 → 11, 상대마다 12 (" + string.Join(",", r.foe) + ")");
                    Ok(string.Join(",", r.ally.Select(u => u.hp)) == "1,1,11" && r.ally.All(u => u.alive), "콤보 뒤 내준 아군 1 · 받은 아군 11 (" + string.Join(",", r.ally.Select(u => u.hp)) + ")");
                }
                { var r = Combo(new[] { "SG2-08" }, new[] { 9 }, 2, new[] { 0, 0 }); Ok(string.Join(",", r.foe) == "0,0" && r.ally[0].hp == 9, "방어 있는 상대가 없으면 헛되고 체력도 그대로"); }
                { var r = Combo(new[] { "SG2-08" }, new[] { 9 }, 0); Ok(r.ally[0].hp == 9, "상대 유닛이 없으면 체력을 잃지 않는다"); }
                // [재생]이 몰아주며 줄어든 체력을 도로 채운다(받은 피해로 친다)
                {
                    var P = new[] { Sd(0, "G2-30", "G2-30"), Sd(1) }; PrepAll(P);
                    var u = P[0].field[1]; u.t.h = 6; u.t.dmg = 0; P[0].field[0].t.h = 20; var X = Ctx(P, 0, 1);
                    var op = new OpDef { bonus = 1 }; op.Seen("bonus");
                    Engine.SPELL_OPS["hpGather"](X, 0, new CardInst { uid = 1, id = "SG2-05" }, 1, op); int a = Engine.HpLeft(u);
                    var gm = new OrderedMap<string, JsNumBool>(); if (!u.t.gx.IsNullish) foreach (var kv in u.t.gx.Value) gm[kv.Key] = kv.Value; gm["regen"] = JsNumBool.FromNumber(2); u.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(gm);
                    Engine.NwRegenTick(X); var r = new[] { a, Engine.HpLeft(u) };
                    Ok(r[0] == 1 && r[1] == 3, "[재생 2]가 체력 1 → 3으로 채운다 (" + string.Join(",", r) + ")");
                }
                // R45: NG2-1은 JS "피해를 입는다" ↔ Core 데이터(wording 적용) "피해를 입음" — 그 한 조각만 Core 글꼴로 건다
                Ok(Has("1만 남기고", Card("SG2-05").text) && Has("절반이 되고\\(내림\\), 감소한 만큼 방어력이 1 이상인", Card("SG2-08").text) && Has("각자의 방어 \\+1의 피해를 입음", Card("NG2-1").text), "카드 글(고목 내려찍기 · 뿌리 파고들기)");

                // ---------- v3.82 숲의 무게(MG-14): 아군 체력 합을 몫으로 맨 앞부터 공격 → 방어 → 체력 (v3.83), 남은 몫은 다음으로 ----------
                card("MG-14", "숲의 무게", "any", 3);
                Ok(Grade("MG-14") == "rare", "숲의 무게 등급 레어(2026-11-22)");
                {
                    var r = Weight(new[] { 10, 8 }, (2, 2, 5, false, false), (1, 1, 6, false, false), (3, 0, 20, false, false));   // 몫 18: 공2 방2 체5 → 9 남음 · 공1 방1 체6 → 1 남음 · 공 3에서 1 깎고 끝
                    Ok(string.Join(",", r) == "x,x,2/0/20", "몫 18: 둘째까지 공 → 방 → 체로 쓰러뜨리고 남은 1은 셋째 공격에 (" + string.Join(",", r) + ")");
                }
                { var r = Weight(new[] { 3 }, (5, 2, 10, false, false)); Ok(string.Join(",", r) == "2/2/10", "몫이 공격보다 작으면 공격만 깎인다 (" + string.Join(",", r) + ")"); }
                { var r = Weight(new[] { 20 }, (0, 0, 5, true, false), (0, 0, 5, false, false)); Ok(string.Join(",", r) == "x,x", "보호막은 절반(10)만 막는다 — 남은 10으로 쓰러뜨리고 5가 다음으로(2026-12-01) (" + string.Join(",", r) + ")"); }
                { var r = Weight(new[] { 10 }, (0, 3, 5, false, true), (0, 0, 9, false, false)); Ok(string.Join(",", r) == "x,0/0/7", "저주 면역은 방어가 그대로지만 그 몫(3)은 쓰인다: 10 − 3 − 5 = 2가 다음 유닛에게 (" + string.Join(",", r) + ")"); }
                // ---------- v3.84.3 [가시]는 반격도 공격으로 친다 ----------
                { var r = Clash(1, 2, false, 1, 0); Ok(r[0] == 1 && r[1] == 3, "공격한 유닛의 [가시 2]: 반격한 상대가 반격 뒤 가시 2를 받는다 (공격자 " + r[0] + " · 상대 " + r[1] + ")"); }
                { var r = Clash(1, 0, false, 1, 2); Ok(r[0] == 3 && r[1] == 1, "맞은 유닛의 [가시 2]는 그대로 (공격자 " + r[0] + " · 상대 " + r[1] + ")"); }
                { var r = Clash(1, 2, false, 1, 2); Ok(r[0] == 3 && r[1] == 3, "양쪽 가시: 둘 다 1 + 2 (" + string.Join(",", r) + ")"); }
                { var r = Clash(1, 2, true, 1, 0); Ok(r[0] == 0 && r[1] == 1, "[원거리]는 반격이 없으니 가시도 없다 (" + string.Join(",", r) + ")"); }
                Ok(Has("공격 당해 체력이 깎이면", D.KW.ITEM_KW["가시"] ?? ""), "가시 말풍선: 공격 당해 체력이 깎이면 (2026-11-24 사용자 문구)");

                // ---------- v3.85 트롤 마법 손질 ----------
                {
                    Func<string, int> L = id => Card(id).lv;
                    Ok(L("US-G2-2") == 2 && Card("US-G2-2").opening && !Has("먼저 발동", Card("US-G2-2").text), "고목의 분노 L2 · 전투 시작에 먼저(글에서는 뺌)");
                    Ok(L("SG2-09") == 3 && L("RG2-1") == 3 && L("CS-G2") == 2 && L("PS-G2-1") == 1, "베르단의 고목 L3 · 숲의 정적 L3 · 이끼 덮기 L2 · 나이테 L1");
                    Ok(Grade("US-G2-1") == "uncommon" && Grade("SG2-08") == "epic" && Card("SG2-08").limit == 1, "재생의 숲 고급 · 고목 내려찍기 에픽(1장)");
                    Ok(Card("MC-11").ops.First(o => o.op == "dmg").x.Number == 3, "침묵 피해 3");
                    Ok(!Card("RS-G2-3").ops.Any(o => o.op == "dmg"), "끈질긴 이끼: 상대 피해 없음");
                    foreach (var id in new[] { "PS-G2-1", "US-G2-1" }) Ok(Card(id).ops.All(o => o.area != null && o.area.t == "back" && o.area.n == 1), id + ": 아군 유닛 1");
                    Ok(Card("RS-G2-2").ops.All(o => o.area != null && o.area.t == "all") && Card("RS-G2-2").text == "아군 전체 체력 +3, [가시 2].", "가시 덤불: 아군 전체");
                }
                // 이끼 덮기: 무효로 했을 때만 맨 앞 2기 ⚔+1 ♥+2
                Func<bool, int[]> moss = foeSpell =>
                {
                    var P = new[] { Sd(0, "CS-G2", "G2-30", "G2-30"), Sd(1, foeSpell ? new[] { "SG2-04", "G2-30" } : new[] { "G2-30" }) };
                    foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) { Engine.ResetTurn(D, it, false, null); it.t.noCoin = true; }
                    var u = P[0].field[1]; int a0 = u.t.a, h0 = u.t.h; var X = Ctx(P, 0, 1, 1);
                    X.pend = foeSpell ? new List<PendSpell> { new PendSpell { p = P[1], it = P[1].field[0], k = 1, who = "def" } } : new List<PendSpell>();
                    Engine.CastSpell(X, 0, P[0].field[0], 1); return new[] { u.t.a - a0, u.t.h - h0, X.negated };
                };
                { var r = moss(true); Ok(r[2] == 1 && r[0] == 1 && r[1] == 2, "이끼 덮기: 무효로 했으면 ⚔+1 ♥+2 (" + string.Join(",", r) + ")"); }
                { var r = moss(false); Ok(r[2] == 0 && r[0] == 0 && r[1] == 0, "이끼 덮기: 무효로 한 마법이 없으면 강화 없음 (" + string.Join(",", r) + ")"); }

                // v3.95 새순 갑옷(SG2-02, 전 나무껍질 갑옷): 아군 맨 앞 1기 방어 +1과 [재생 2]
                Ok(Card("SG2-02").name == "새순 갑옷" && Card("SG2-02").lv == 1 && Grade("SG2-02") == "common", "새순 갑옷: 이름 · L1 · 일반 그대로");
                {
                    var P = new[] { Sd(0, "SG2-02", "G2-30", "G2-30"), Sd(1, "G2-30") };
                    foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) { Engine.ResetTurn(D, it, false, null); it.t.noCoin = true; }
                    var f = P[0].field[1]; var b = P[0].field[2]; int d0 = f.t.d, bd0 = b.t.d; var X = Ctx(P, 0, 1, 1);
                    Engine.CastSpell(X, 0, P[0].field[0], 1);
                    var r = new List<int> { f.t.d - d0, Engine.AbilOf(D, f).regen, b.t.d - bd0, Engine.AbilOf(D, b).regen };
                    f.t.dmg = 3; Engine.NwRegenTick(X); r.Add(f.t.dmg);
                    Ok(r[0] == 1 && r[1] == 2 && r[2] == 0 && r[3] == 0 && r[4] == 1, "새순 갑옷: 맨 앞만 ⛨+1 [재생 2], 피해 3 → 재생 뒤 1 (" + string.Join(",", r) + ")");
                }
            });
        }
    }
}
