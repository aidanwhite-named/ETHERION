using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/mermaid/test.js — v3.68 푸른비늘 인어 시험 — 화면 없이.
    // [마력 공격 N] · [치유 N] · 오라 [바다의 보호] · 환상 마법(물빛 신기루 · 환각의 통제 · 뒤바뀐 물길 · 씻김의 노래)을 전장을 직접 만들어 본다.
    public class MermaidTests
    {
        static Player S(int idx, params object[] ids) { var p = FSide(idx, ids); p.hand = new List<CardInst>(); return p; }

        // JS fight(P, att, turn, seed): prep 없이 ctx → runCombatCore → resetRng
        static CombatCtx Fight(Player[] P, int att, int turn = 2, int seed = 7)
        {
            var X = Ctx(P, att, turn, seed); Engine.RunCombatCore(X); Engine.ResetRng(X); return X;
        }

        static string Logs(CombatCtx X) { return string.Join("\n", X.rec.SelectMany(s => s.logs.Select(l => l.text))); }
        static CardInst SetT(CardInst u, int a, int d, int h) { u.t.a = a; u.t.d = d; u.t.h = h; u.t.dmg = 0; return u; }
        static bool Has(string re, string s) { return Regex.IsMatch(s, re); }
        static int Len(string name) { return Regex.Replace(name, "\\s", "").Length; }
        static int Coins(CardDef c) { return (c.co ?? new List<CoinDef>()).Sum(x => x.n); }
        static JsNullable<OrderedMap<string, JsNumBool>> Gx(string k) { var m = new OrderedMap<string, JsNumBool>(); m[k] = JsNumBool.FromBool(true); return JsNullable<OrderedMap<string, JsNumBool>>.Of(m); }
        static JsNullable<ItemInst> Itm(string id) { return JsNullable<ItemInst>.Of(new ItemInst { id = id, coins = new List<CoinState>() }); }
        static void Op(string name, CombatCtx X, int caster, CardInst it, OpDef op) { Engine.SPELL_OPS[name](X, caster, it, 0, op); }

        // abilWhen(name) (js/cards.js 509): ABIL_WHEN 표에서 이름(앞부분)으로 시점을 찾는다 — 표는 Core가 가진다
        static string AbilWhen(string name)
        {
            name = Regex.Replace(name ?? "", "[\\[\\]]", "").Trim();
            foreach (var w in new[] { "both", "atk", "def" })
            {
                var L = w == "both" ? D.KW.ABIL_WHEN.both : w == "atk" ? D.KW.ABIL_WHEN.atk : D.KW.ABIL_WHEN.def;
                foreach (var k in L) if (name == k || name.StartsWith(k + " ", StringComparison.Ordinal) || name.StartsWith(k + ":", StringComparison.Ordinal)) return w;
            }
            return "";
        }

        [Fact]
        public void Run_Mermaid()
        {
            LegacyKit.Run("mermaid", () =>
            {
                // 카드 · 글
                Ok(Card("G3-01").gift.arcane == 1 && !T(Card("G3-01").gift.magic), "인어 유닛: 옛 마력 공격 → 새 마력 공격");
                Ok(Card("G3-19").gift.arcane == 1 && Card("G3-32").gift.arcane == 3 && Card("PN-G3-C3").gift.arcane == 2, "v3.78 핵심 유닛 마력 공격 2~3");
                Ok(Card("A3-01").gift.magic == JsNumBool.FromNumber(1) && Card("A3-01").gift.arcane == 0, "엘프 유닛: 방어무시(magic) 그대로");   // v3.72 노움은 방어무시를 걷었다(js/gnome.js)
                Ok(Card("PN-G3-R").gift.calm == 1 && Card("PN-G3-R").gift.ward == 0, "레어: [바다의 보호 1]");
                Ok(Card("IG3-2").item.evName == "생명 +3", "장착 생명: [생명 +3]");
                Ok(Grade("SG3-01") == "rare" && Card("SG3-01").lv == 3 && Grade("SG3-02") == "uncommon" && Grade("CS-G3") == "uncommon", "마법 등급 · 레벨");
                Ok(new[] { "SG3-01", "SG3-02", "MC-03", "CS-G3" }.All(id => Len(Card(id).name) <= 6), "마법 이름 6글자 이하");

                // 마력 공격: 공 4 → 방 3 = 7 (N ≥ 3). v3.95(사용자) 반격에는 없다
                {
                    // JS는 CARDS["G3-19"].gift.arcane를 3으로 바꿨다가 되돌린다 — 데이터를 고친 별도 사본으로 이 장면만 돌린다
                    var orig = D;
                    UseData(DataWith("cards/G3.json", o => { o["G3-19"]["gift"]["arcane"] = 3; }));
                    var a = SetT(Mk("G3-19"), 4, 0, 20); a.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Null;
                    var d = SetT(Mk("B2-01"), 0, 3, 7); var X = Fight(new[] { S(0, a), S(1, d) }, 0);
                    UseData(orig); Ok(!d.t.alive || d.t.dmg == 7, "공 4 · 방 3 · 마력 공격 3 → 피해 7 (" + d.t.dmg + ")");
                    var a2 = SetT(Mk("B1-01"), 3, 2, 20); var d2 = SetT(Mk("G3-19"), 4, 0, 20); var X2 = Fight(new[] { S(0, a2), S(1, d2) }, 0);
                    Ok(a2.t.dmg == 4 - 2, "v3.95 반격엔 마력 공격 없음: 공 4 · 방 2 → 2 (" + a2.t.dmg + ")");
                }
                // 치유: 맞붙음에서 살아남으면 +2, 수비 쪽이 여러 번
                {
                    var d = SetT(Mk("PN-G3-E"), 0, 0, 10); var a1 = SetT(Mk("B1-01"), 3, 0, 9); var a2 = SetT(Mk("B1-01"), 3, 0, 9);
                    var X = Fight(new[] { S(0, a1, a2), S(1, d) }, 0); int got = Regex.Matches(Logs(X), "→ 우르보아 비늘 기사.방 0.: 피해 ([0-9]+)").Cast<System.Text.RegularExpressions.Match>().Sum(m => int.Parse(m.Groups[1].Value));
                    Ok(d.t.alive && got > 0 && d.t.dmg == got - 4, "두 번 맞고(" + got + ") 두 번 치유(2+2) → 피해 " + d.t.dmg);
                    Ok(Has("\\[치유\\]", Logs(X)), "치유 로그");
                }
                // 오라: 양옆 1칸(마법 칸은 세지 않음), 2칸 밖은 아님
                {
                    var u1 = SetT(Mk("G3-01"), 0, 0, 10); var r = SetT(Mk("PN-G3-R"), 0, 0, 10); var u2 = SetT(Mk("G3-08"), 0, 0, 10); var u3 = SetT(Mk("G3-03"), 0, 0, 10);
                    var P = new[] { S(0, "NG3-1"), S(1, u1, "SG3-03", r, u2, u3) }; P[1].field[1] = null;
                    var f = new List<CardInst> { u1, Mk("SG3-09"), r, u2, u3, null, null }; while (f.Count < D.RULES.slots) f.Add(null); P[1].field = f;
                    var X = Fight(P, 0); Ok(u1.t.dmg == 2 && u2.t.dmg == 2 && u3.t.dmg == 3 && r.t.dmg == 3, "거센 파도 3: 양옆 2 · 2칸 밖 3 · 레어 자신 3 (" + u1.t.dmg + "," + u2.t.dmg + "," + u3.t.dmg + "," + r.t.dmg + ")");
                }
                // 물빛 신기루: 무작위 2기 공 ↔ 체
                {
                    var fs = new[] { 0, 1, 2 }.Select(i => (object)SetT(Mk("B1-0" + (i + 1)), 2 + i, 0, 9)).ToArray(); var X = Fight(new[] { S(0, "SG3-02"), S(1, fs) }, 0);
                    Ok(fs.Cast<CardInst>().Count(u => u.t.a == 9 || u.t.h <= 4) >= 2 && Has("공체 교환", string.Join(" ", X.rec.SelectMany(s => s.floats.Select(f => f.text)))), "무작위 2기 공체 교환");
                }
                // 환각의 통제: 뒤 카드 글자 수가 같으면 빼앗아 판 끝까지
                // JS의 `c.g !== "G3"`는 카드에 g가 없어 늘 참(QUIRKS "C(u).g")이라 조건에서 뺐다
                {
                    var bk = Mk("G3-01"); int n = Len(Card("G3-01").name);
                    var same = AllCards.First(c => c.type == "unit" && !c.special && Len(c.name) == n);
                    var other = AllCards.First(c => c.type == "unit" && Len(c.name) != n);
                    var o1 = Mk(other.id); var o2 = Mk(same.id); var P = new[] { S(0, "SG3-01", bk), S(1, o1, o2) };
                    var X = Fight(P, 1); Ok(P[0].field.Contains(o2) && !P[1].field.Contains(o2) && o2.tokTemp != true, "같은 글자 수(" + n + ") 상대 유닛을 빼앗아 판 끝까지");
                    var P2 = new[] { S(0, "SG3-01"), S(1, Mk(same.id)) }; var X2 = Fight(P2, 1); Ok(Has("뒤에 카드가 없어", Logs(X2)), "뒤에 카드 없으면 헛것");
                }
                {
                    var bk = Mk("G3-01"); int n = Len(Card("G3-01").name);
                    var sp = AllCards.FirstOrDefault(c => c.type == "def" && Len(c.name) == n && c.ops.All(o => o.op == "mod" || o.op == "dmg"));
                    if (sp != null)
                    {
                        var s = Mk(sp.id); var P = new[] { S(0, "SG3-01", bk), S(1, Mk("B1-01"), s) }; var X = Fight(P, 0);
                        Ok(P[1].burn.Contains(sp.id) && Has("P0: " + Regex.Escape(sp.name) + " 발동", Logs(X)), "마법도 빼앗아 내 마법으로 발동 (" + sp.name + ")");
                    }
                    else Ok(true, "");
                }
                // 뒤바뀐 물길: 방+체 높은 순
                {
                    var a = SetT(Mk("B1-01"), 5, 0, 2); var b = SetT(Mk("B1-02"), 1, 3, 8); var c = SetT(Mk("B1-03"), 2, 1, 4);
                    var P = new[] { S(0, "MC-03"), S(1, a, b, c) }; Fight(P, 1);
                    var L = P[1].field.Where(u => u != null && Engine.IsUnit(D, u)).ToList(); Ok(L[0] == b && L[1] == c && L[2] == a, "방+체 순: " + string.Join(",", L.Select(u => u.t.d + Engine.HpLeft(u))));
                }
                // 씻김의 노래: 무효로 했을 때만 전체 해제 · 공격 −1
                {
                    var d1 = Mk("A2-01"); var d2 = Mk("A2-01"); d1.t.shield = true; d2.t.shield = true; int a0 = d2.t.a;
                    var P = new[] { S(0, "CS-G3", "A1-30"), S(1, "SB1-03", d1, d2) }; var X = Fight(P, 0, 2);
                    Ok(Has("불의 장막.*무효", Logs(X)) && !d2.t.shield.Truthy && d2.t.a == a0 - 1, "무효 → 상대 전체 해제 · 공격 −1");
                    var e = Mk("A2-01"); e.t.shield = true; int e0 = e.t.a; var P2 = new[] { S(0, "CS-G3", "A1-30"), S(1, "B1-01", e) }; Fight(P2, 0, 2);
                    Ok(e.t.a == e0, "무효로 할 마법이 없으면 디버프 없음");
                }

                // 2026-11-24 [홀림]을 걷어냈다: 코인 뒷면 · 공방 교환 · 다시 세우기는 원래 효과만, [마력 공격]은 늘 N까지
                {
                    var a = SetT(Mk("G3-19"), 4, 0, 20); var d = SetT(Mk("B2-01"), 0, 5, 30);
                    var X = Fight(new[] { S(0, "MG-07", a), S(1, d) }, 0);
                    Ok(Has("\\[방어 이용 \\+1\\]", Logs(X)) && !Has("홀림", Logs(X)), "코인 뒷면에 걸린 방 5 상대 → 마력 공격 +1(N)까지");   // JS의 `!d.t.charm`은 t.charm이 없어 늘 참 — 열쇠 자체가 Core에 없다
                    Ok(!Has("홀림", Card("MG-07").text + Card("NG3-2").text + Card("SG3-02").text + Card("MC-03").text + Card("MG-11").text + Card("RS-G3-3").text), "마법 글에 [홀림] 없음");
                    Ok(D.KW.SPELL_BRIEF.All(kv => !Has("홀림", kv.Value)) && !D.KW.SPELL_KW.ContainsKey("홀림") && !Has("홀림", D.KW.ITEM_KW["방어 이용"]), "핸드 글 · 키워드 뜻에 홀림 없음");
                    Ok(typeof(Engine).GetMethod("MrCharm", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) == null, "엔진 mrCharm 없음");
                }
                // 뒤집힌 물거울: 상대 앞 2기 공 ↔ 방
                {
                    var a = SetT(Mk("G3-19"), 4, 0, 30); var e1 = SetT(Mk("B1-01"), 5, 1, 30); var e2 = SetT(Mk("B1-02"), 3, 0, 30); var e3 = SetT(Mk("B1-03"), 2, 0, 30);
                    var X = Fight(new[] { S(0, "MG-11", a), S(1, e1, e2, e3) }, 0);
                    Ok(e2.t.d == 3 && e2.t.a == 0 && e3.t.a == 2, "앞 2기 공방 교환 (" + e1.t.a + "," + e1.t.d + "," + e2.t.a + "," + e2.t.d + ")");
                    Ok(Has("\\[방어 이용 \\+1\\]", Logs(X)), "바뀐 방어 5에도 마력 공격은 N(1)까지");
                }
                // 2026-11-24 [매혹]: 맞붙은 상대 카드의 코인 개수만큼 추가 피해(상한 없음), 공격 · 반격 모두
                {
                    var id = AllCards.First(c => c.type == "unit" && c.gift == null && Coins(c) == 2).id;
                    var a = SetT(Mk("G3-01"), 3, 0, 30); a.item = Itm("PI-G3"); a.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Null; a.t.noCoin = true;
                    var d = SetT(Mk(id), 0, 1, 30); d.t.noCoin = true;
                    var X = Fight(new[] { S(0, a), S(1, d) }, 0);
                    Ok(Coins(Card(d.id)) == 2 && Has("\\[매혹 \\+2\\]", Logs(X)), "상대 코인 2개 → 이 맞붙음 공격 +2 (" + string.Join(" / ", Logs(X).Split('\n').Where(l => Has("매혹", l))) + ")");
                    Ok(a.t.a == 3, "스탯은 그대로(맞붙음 계산에만)");
                    var b = SetT(Mk(id), 2, 0, 30); b.t.noCoin = true; var e = SetT(Mk("G3-01"), 1, 0, 30); e.item = Itm("PI-G3"); e.t.noCoin = true;
                    var X2 = Fight(new[] { S(0, b), S(1, e) }, 0);
                    Ok(b.t.dmg == 1 + 2, "반격도: 공 1 + 추가 피해 2 → 3 (" + b.t.dmg + ")");
                    var big = AllCards.First(c => c.type == "unit" && Coins(c) >= 5).id;
                    Ok(Engine.MrMesmerN(D, Mk(big)) >= 5, "코인 5개 상대면 +5(상한 없음)");
                    Ok(Has("코인 개수만큼 추가 데미지", D.KW.ITEM_KW["매혹"]) && !Has("홀림", D.KW.ITEM_KW["매혹"]), "매혹 글");
                }
                // 2026-11-24 말풍선 시점 라벨: 공격 · 방어 · 공방 (js/cards.js ABIL_WHEN)
                Ok(AbilWhen("[방어 이용 2]") == "atk" && AbilWhen("매혹") == "both" && AbilWhen("가시 1 +1C") == "both" && AbilWhen("방패 반격") == "def" && AbilWhen("영혼 강탈") == "both" && AbilWhen("강탈") == "both" && AbilWhen("가호 2") == "" && AbilWhen("수호") == "", "능력 시점 분류");
                Ok(D.KW.ABIL_WHEN.both.Concat(D.KW.ABIL_WHEN.atk).Concat(D.KW.ABIL_WHEN.def).All(k => D.KW.ITEM_KW.ContainsKey(k) || D.KW.SPELL_KW.ContainsKey(k)), "시점 표의 능력 이름은 모두 뜻이 있는 능력");
                // 치유를 걸어 주는 마법
                {
                    var d = SetT(Mk("G3-03"), 0, 0, 30); var a1 = SetT(Mk("B1-01"), 3, 0, 9); var a2 = SetT(Mk("B1-02"), 3, 0, 9);
                    var X = Fight(new[] { S(0, a1, a2), S(1, "MG-03", d) }, 0);
                    Ok(Engine.AbilOf(D, d).heal == 2 && Has("\\[치유\\] 석호의 새끼 돌고래", Logs(X)), "맨 앞 유닛 이번 턴 [치유 2]");
                }
                {
                    var u1 = SetT(Mk("G3-03"), 0, 0, 30); var u2 = SetT(Mk("G3-04"), 0, 0, 30);
                    var X = Fight(new[] { S(0, Mk("B1-01")), S(1, "MG-15", u1, u2) }, 0);
                    Ok(Engine.AbilOf(D, u1).heal == 1 && Engine.AbilOf(D, u2).heal == 1, "아군 전체 [치유 1]");
                }

                // v3.79 · v3.89 인어 마법은 생명을 주지 않는다 · 대해류 L3 · 대해일 L4 장전 없음
                Ok(AllCards.Where(c => c.type != "unit" && c.type != "item" && (c.@base == "G3" || Regex.IsMatch(c.id, "G3"))).All(c => !(c.gain != null && c.gain.life != 0) && !Has("내 생명 \\+", c.text ?? "")), "인어 마법에 생명 회복 없음");
                Ok(Card("SG3-09").lv == 3 && Card("RG3-1").lv == 4 && !(Card("RG3-1").cost != null && Card("RG3-1").cost.ether != 0) && !Has("장전", Card("RG3-1").text), "대해류 L3 · 대해일 L4 · 장전 없음");
                // v3.89 물의 몸: 인어 유닛은 화상 −1
                {
                    var m = Mk("G3-03"); var m2 = Mk("G3-04"); var o = Mk("B1-02"); var X = Ctx(new[] { S(0, m, m2), S(1, o) }, 0, 2, 3);
                    Engine.GbScorch(X, m, 2, null); Engine.GbScorch(X, m2, 1, null); Engine.GbScorch(X, o, 2, null);
                    Ok(m.t.keep.scorch == 1 && !(m2.t.keep.scorch > 0) && o.t.keep.scorch == 2, "화상 2 → 1 · 화상 1 → 안 붙음 · 다른 깃발 2 (" + m.t.keep.scorch + "," + m2.t.keep.scorch + "," + o.t.keep.scorch + ")");
                }
                // v3.89 마법 [정화]: 지금 붙은 화상 · 낙인을 지우고 이번 턴 정화
                {
                    var u = Mk("G3-03"); var v = Mk("G3-04"); var X = Ctx(new[] { S(0, u, v), S(1, Mk("B1-02")) }, 0, 2, 3);
                    u.t.keep.scorch = 3; u.t.keep.scorchT = JsNullable<int>.Of(1); v.t.keep.brand = true;
                    Op("mrPurge", X, 0, Mk("MG-07"), new OpDef { area = new AreaDef { t = "all" } });
                    Ok(!(u.t.keep.scorch > 0) && v.t.keep.brand != true && Engine.AbilOf(D, u).purify && Engine.AbilOf(D, v).purify, "화상 · 낙인 지움 · 이번 턴 [정화]");
                }
                // v3.95 물의 장막(SG3-03): [보호막] 없이 이번 턴 맨 앞 2기 받는 피해 −1 · 맨 앞 1기 [정화]
                Ok(Card("SG3-03").name == "물의 장막" && !Card("SG3-03").ops.Any(o => o.op == "shield" || o.op == "mod") && Card("SG3-03").ops.Any(o => o.op == "mrVeil" && o.area.n == 2) && Card("SG3-03").ops.Any(o => o.op == "mrPurge" && o.area.n == 1) && !Has("보호막|생명", Card("SG3-03").text), "v3.95 물의 장막: 보호막 · 공격 −2 없음, 앞 2기 피해 −1 · 앞 1기 정화");
                Ok(Card("RS-G3-2").ops.Any(o => o.op == "shield"), "포말 장막은 [보호막] 그대로");
                {
                    var u1 = SetT(Mk("G3-03"), 0, 0, 10); var u2 = SetT(Mk("G3-04"), 0, 0, 10); var u3 = SetT(Mk("G3-08"), 0, 0, 10);
                    var X = Ctx(new[] { S(0, u1, u2, u3), S(1, Mk("B1-02")) }, 0, 2, 3);
                    u1.t.keep.scorch = 2; u1.t.keep.scorchT = JsNullable<int>.Of(1);
                    foreach (var o in Card("SG3-03").ops) Op(o.op, X, 0, Mk("SG3-03"), o);
                    Engine.Hurt(X, u1, 3, null); Engine.Hurt(X, u2, 3, null); Engine.Hurt(X, u3, 3, null);
                    Ok(u1.t.dmg == 2 && u2.t.dmg == 2 && u3.t.dmg == 3, "앞 2기 피해 3 → 2 · 셋째 3 (" + u1.t.dmg + "," + u2.t.dmg + "," + u3.t.dmg + ")");
                    Ok(!(u1.t.keep.scorch > 0) && Engine.AbilOf(D, u1).purify && !Engine.AbilOf(D, u2).purify, "맨 앞 1기만 [정화]");
                    Ok(Engine.AbilOf(D, u1).calm == 0, "오라가 아니라 옆으로 번지지 않음");
                    Engine.ResetTurn(D, u1, false, null); Ok((u1.t.calmT ?? 0) == 0, "다음 턴엔 사라짐");
                }
                {
                    var u = SetT(Mk("G3-33"), 0, 0, 30); var X = Fight(new[] { S(0, Mk("B1-02")), S(1, "RG3-1", u) }, 0);
                    Ok(Engine.AbilOf(D, u).heal == 1, "대해일 뒤 아군 [치유 1]");
                }

                // 2026-11-24 [너울] · [물때 N]
                Ok(Card("G3-41").gift.swell && Card("EP-G3-2").gift.swell && Card("G3-30").gift.tidal == 2 && Card("G3-04").gift.tidal == 1, "[너울] · [물때] 카드");
                Ok(D.STARTER_DECKS["G3"].All(kv => Card(kv.Key).gift == null || (!Card(kv.Key).gift.swell && Card(kv.Key).gift.tidal == 0)), "기본 덱(바닐라) 유닛엔 안 붙음");
                // itemKwDesc("[너울]")는 ITEM_KW 글을 찾는 화면 함수 — 글이 있는지(ITEM_KW 열쇠)로 본다
                Ok(CardFns.ItemAbilities(D, AbSrc.Of(Card("G3-30").gift)).Contains("[물때 2]") && CardFns.ItemAbilities(D, AbSrc.Of(Card("G3-07").gift)).Contains("[너울]") && !string.IsNullOrEmpty(D.KW.ITEM_KW["너울"]) && !string.IsNullOrEmpty(D.KW.ITEM_KW["물때"]), "능력 칩 · 뜻");
                {
                    var a = SetT(Mk("G3-07"), 3, 0, 20); var a2 = SetT(Mk("B1-01"), 2, 0, 20);
                    var t1 = SetT(Mk("B2-01"), 0, 0, 10); var t2 = SetT(Mk("B2-02"), 0, 0, 2);
                    var P = new[] { S(0, a, a2), S(1, t1, t2) }; var X = Fight(P, 0); var L = Logs(X).Split('\n'); var n2 = Engine.C(D, t2).name; var n1 = Engine.C(D, t1).name;
                    Ok(P[1].field.IndexOf(t2) < P[1].field.IndexOf(t1) || !t2.t.alive, "살아남은 맨 앞이 뒤로 밀려남");
                    int k = Array.FindIndex(L, l => Has("^\\[너울\\]", l)); Ok(k > 0 && L.Skip(k).Any(l => l.StartsWith(Engine.C(D, a2).name + "(", StringComparison.Ordinal) && l.Contains("→ " + n2 + "(")), "둘째 공격은 뒤에 있던 유닛과 맞붙음");
                    var f = SetT(Mk("B2-01"), 0, 0, 10); var g = SetT(Mk("B2-02"), 0, 0, 10); f.t.gx = Gx("firm");
                    var P2 = new[] { S(0, SetT(Mk("G3-07"), 3, 0, 20)), S(1, f, g) }; Fight(P2, 0);
                    Ok(P2[1].field.IndexOf(f) == 0, "[굳건]은 밀리지 않음");
                    var h = SetT(Mk("B2-01"), 1, 0, 10); var i = SetT(Mk("B2-02"), 0, 0, 10);
                    var x1 = SetT(Mk("B1-01"), 1, 0, 20); var x2 = SetT(Mk("B1-02"), 0, 0, 20);
                    var P3 = new[] { S(0, x1, x2), S(1, SetT(Mk("G3-07"), 3, 0, 20), h) }; var X3 = Fight(P3, 0);
                    Ok(P3[0].field.IndexOf(x1) == 0 && !Has("\\[너울\\]", Logs(X3)), "반격엔 너울 없음");
                }
                {
                    var u = Mk("G3-30"); var v = Mk("G3-30"); int a0 = u.t.a, d0 = v.t.d;
                    var X = Ctx(new[] { S(0, u), S(1, v) }, 0, 2, 3); Engine.MrTideStart(X);
                    Ok(u.t.a == a0 + 2 && v.t.d == d0 + 2 && u.t.tide == "in" && v.t.tide == "out", "공격 쪽 ⚔+2 · 방어 쪽 ⛨+2 (" + (u.t.a - a0) + "," + (v.t.d - d0) + ")");
                    Engine.ResetTurn(D, u, false, null); Ok(u.t.a == a0 && string.IsNullOrEmpty(u.t.tide), "다음 턴엔 사라짐");
                }
                {
                    var u = Mk("G3-30"); var w = Mk("G3-03"); int a0 = u.t.a, b0 = w.t.a, d0 = w.t.d;
                    var X = Ctx(new[] { S(0, u, w), S(1, Mk("B1-02")) }, 0, 2, 3);
                    Op("mrTideNow", X, 0, Mk("SG3-08"), Card("SG3-08").ops[0]);
                    Ok(u.t.a == a0 + 2 && w.t.a == b0 + 1, "공격 턴: 물때 유닛 ⚔+2 · 나머지 ⚔+1");
                    var X2 = Ctx(new[] { S(0, Mk("B1-02")), S(1, w) }, 0, 2, 3); Engine.ResetTurn(D, w, false, null);
                    Op("mrTideNow", X2, 1, Mk("SG3-08"), Card("SG3-08").ops[0]);
                    Ok(w.t.d == d0 + 1 && w.t.a == b0, "방어 턴: ⛨+1");
                }
                {
                    var a = SetT(Mk("B1-01"), 3, 0, 20); var a2 = SetT(Mk("B1-01"), 2, 0, 20);
                    var t1 = SetT(Mk("B2-01"), 0, 0, 10); var t2 = SetT(Mk("B2-02"), 0, 0, 2);
                    var P = new[] { S(0, "SG3-07", a, a2), S(1, t1, t2) }; var X = Fight(P, 0);
                    Ok(Has("\\[너울\\] 심지 당번", Logs(X)) && Engine.AbilOf(D, a2).swell, "마법이 건 [너울]로 맨 앞을 밀어냄");
                }

                // 2026-11-24 [가시]: 공격 당해 체력이 깎일 때만 (사용자 문구)
                {
                    var a = SetT(Mk("B1-01"), 2, 0, 20); var d = SetT(Mk("G3-01"), 0, 5, 20); d.t.thorns = 2; d.t.thornsP = new List<int> { 2 }; d.t.noCoin = true; a.t.noCoin = true;
                    Fight(new[] { S(0, a), S(1, d) }, 0); Ok(d.t.dmg == 0 && a.t.dmg == 0, "방어 5에 막혀 체력이 안 깎이면 가시 없음 (" + a.t.dmg + ")");
                    var a2 = SetT(Mk("B1-01"), 4, 0, 20); var d2 = SetT(Mk("G3-01"), 0, 1, 20); d2.t.thorns = 2; d2.t.thornsP = new List<int> { 2 }; d2.t.noCoin = true; a2.t.noCoin = true;
                    Fight(new[] { S(0, a2), S(1, d2) }, 0); Ok(d2.t.dmg == 3 && a2.t.dmg == 2, "깎이면 가시 2 (" + a2.t.dmg + ")");
                }
                // R45: WHEN_KO(js/cards.js 화면 글표, manifest chainOnly)는 Core에 없어 `WHEN_KO.both === "공/방"` 한 조각만 뺀다. "방어 이용"은 JS "깎는다" ↔ Core 데이터 "깎음"(wording 적용)
                {
                    var ik = D.KW.ITEM_KW;
                    Ok((ik["방패 반격"] ?? "").StartsWith("방어/반격 시") && Has("^유닛에게 공격 당해 체력이 깎이면", ik["가시"] ?? "") && !ik.ContainsKey("마력 공격") && ik["방어 이용"] == "공격할 때 상대 방어를 더해서 체력을 깎음(최대 {n}).", "2026-11-24 사용자 문구");
                }
            });
        }
    }
}
