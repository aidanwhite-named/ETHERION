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
    // tools/rares/test.js — v3.69 레어 오라 시험 (전장을 손으로 꾸려 rareAuraSync 결과 확인)
    // JS의 uid는 "u1" · "s1" 같은 글자였다. Core의 uid는 정수라 같은 구실의 수로 바꿨다.
    public class RaresTests
    {
        int uid = 1;

        // JS mk(id): { uid, id } + resetTurn(it, true)
        CardInst Mk2(string id) { var it = new CardInst { uid = uid++, id = id }; Engine.ResetTurn(D, it, true, null); return it; }
        CardInst Sp() { return new CardInst { uid = 100000 + uid++, id = "MB-01" }; }
        static Player Pl(int idx, params CardInst[] f) { return new Player { idx = idx, field = f.ToList() }; }
        static CombatCtx XP(params Player[] P) { return new CombatCtx { D = D, P = P, CRULES = new MatchRules() }; }
        static JsNullable<OrderedMap<string, JsNumBool>> Gx(string k) { var m = new OrderedMap<string, JsNumBool>(); m[k] = JsNumBool.FromBool(true); return JsNullable<OrderedMap<string, JsNumBool>>.Of(m); }
        static bool NoAu(CardInst u) { return u.t.au.IsNullish; }

        [Fact]
        public void Run_Rares()
        {
            LegacyKit.Run("rares", () =>
            {
                // 드워프: 일반 B2-01 · 레어 · B2-02 · 마법 · B2-05 — 마법 칸은 세지 않으므로 B2-05도 이웃
                {
                    var a = Mk2("B2-01"); var r = Mk2("PN-B2-R"); var b = Mk2("B2-02"); var c = Mk2("B2-05"); var d0 = new[] { a.t.d, b.t.d, c.t.d, r.t.d };
                    var X = XP(Pl(0, a, r, b, Sp(), c), Pl(1)); Engine.RareAuraSync(X);
                    Ok(a.t.d == d0[0] + 1, "드워프 앞 +1"); Ok(b.t.d == d0[1] + 1, "드워프 뒤 +1"); Ok(c.t.d == d0[2], "2칸 밖 그대로"); Ok(r.t.d == d0[3], "레어 자신 그대로");
                    Engine.RareAuraSync(X); Ok(a.t.d == d0[0] + 1, "두 번 세도 +1");
                    r.t.alive = false; X.P[0].field = new List<CardInst> { a, b, null, c }; Engine.RareAuraSync(X); Ok(a.t.d == d0[0] + 1 && b.t.d == d0[1] + 1 && c.t.d == d0[2], "레어가 쓰러져도 이 턴은 남음");
                    Ok(!a.t.au.IsNullish && a.t.au.Value.src != null && a.t.au.Value.src.Contains("B2"), "받은 오라 이름이 남음");
                    Engine.RareAuraSync(X, true); Ok(a.t.d == d0[0] && b.t.d == d0[1] && NoAu(a), "준비 단계(live)는 지금 칸 그대로 — 레어가 없으면 빠짐");
                    Engine.ResetTurn(D, a, true, null); Engine.RareAuraSync(X); Ok(a.t.d == d0[0] && NoAu(a), "다음 턴(resetTurn)엔 처음부터");
                }
                // 준비 단계(live): 칸을 옮기면 오라도 옮겨 간다
                {
                    var a = Mk2("B2-01"); var r = Mk2("PN-B2-R"); var b = Mk2("B2-02"); var c = Mk2("B2-05"); var d0 = new[] { a.t.d, b.t.d, c.t.d };
                    var X = XP(Pl(0, a, r, b, c), Pl(1)); Engine.RareAuraSync(X, true); Ok(a.t.d == d0[0] + 1 && b.t.d == d0[1] + 1 && c.t.d == d0[2], "live 처음");
                    X.P[0].field = new List<CardInst> { a, b, r, c }; Engine.RareAuraSync(X, true); Ok(a.t.d == d0[0] && b.t.d == d0[1] + 1 && c.t.d == d0[2] + 1, "live 옮기면 옮겨 감");
                    Engine.RareAuraSync(X); X.P[0].field = new List<CardInst> { r, a, b, c }; Engine.RareAuraSync(X); Ok(a.t.d == d0[0] + 1 && b.t.d == d0[1] + 1 && c.t.d == d0[2] + 1, "전투 중엔 받은 몫이 남고 새로 받은 몫이 더해짐");
                }
                // 인어 [바다의 보호]: 인어 레어가 쓰러져도 이 턴은 받는 피해 −1
                {
                    var a = Mk2("G3-01"); var r = Mk2("PN-G3-R"); var X = XP(Pl(0, a, r), Pl(1));
                    Ok(Engine.MrCalm(X, a) == Engine.MR_CALM_CUT, "인어 calm 오라"); Engine.RareAuraSync(X); r.t.alive = false; X.P[0].field = new List<CardInst> { a, null };
                    Ok(Engine.MrCalm(X, a) == Engine.MR_CALM_CUT && a.t.au.Value.src.Contains("calm"), "인어 레어가 쓰러져도 calm 남음");
                }
                // 오크: 치명 없음 → 그대로, 멀리 치명 유닛 → +2
                {
                    var a = Mk2("G1-01"); var r = Mk2("PN-G1-R"); var b = Mk2("G1-03"); var far = Mk2("G1-04"); int a0 = a.t.a;
                    var X = XP(Pl(0, a, r, b, far), Pl(1)); Engine.RareAuraSync(X); Ok(a.t.a == a0, "오크 치명 없으면 0");
                    var cr = Mk2("EP-G1-1"); X.P[0].field.Add(cr); Engine.RareAuraSync(X); Ok(a.t.a == a0 + 2 && b.t.a > 0, "오크 치명 유닛이 범위 밖이어도 +2");
                    Engine.ResetTurn(D, far, true, null); Ok(true, "범위 밖 유닛은 그대로");   // JS: far.t.a === resetTurn(far, true) || true — 늘 참
                }
                // 2026-11-16 오크: [관통]만 있어도 켜짐 · 마법이 건 관통도 셈
                {
                    var a = Mk2("G1-01"); var r = Mk2("PN-G1-R"); int a0 = a.t.a; var X = XP(Pl(0, a, r), Pl(1));
                    Engine.RareAuraSync(X); Ok(a.t.a == a0, "오크 치명 · 관통 없으면 0");
                    var sh = AllCards.FirstOrDefault(c => c.type == "unit" && c.group == "G1" && c.gift != null && T(c.gift.shred) && !T(c.gift.crit));
                    if (sh != null) { var u = Mk2(sh.id); X.P[0].field.Add(u); Engine.RareAuraSync(X); Ok(a.t.a == a0 + 2, "오크 관통 유닛만 있어도 +2 (" + sh.id + ")"); X.P[0].field.RemoveAt(X.P[0].field.Count - 1); }
                    var b = Mk2("G1-01"); var r2 = Mk2("PN-G1-R"); var g = Mk2("G1-03"); int b0 = b.t.a; var Y = XP(Pl(0, b, r2, g), Pl(1));
                    Engine.RareAuraSync(Y); Ok(b.t.a == b0, "관통 걸기 전 0");
                    var gm = new OrderedMap<string, JsNumBool>(); if (g.t.gx.HasValue && !g.t.gx.IsNullish) foreach (var kv in g.t.gx.Value) gm[kv.Key] = kv.Value; gm["shred"] = JsNumBool.FromBool(true); g.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(gm);
                    Engine.RareAuraSync(Y); Ok(b.t.a == b0 + 2, "마법이 건 관통도 셈 +2");
                }
                // 고블린: v3.73 양옆 공격 +1 (js/goblin.js)
                {
                    var a = Mk2("B1-01"); var r = Mk2("PN-B1-R"); int a0 = a.t.a; var X = XP(Pl(0, a, r), Pl(1)); Engine.RareAuraSync(X);
                    Ok(a.t.a == a0 + 1, "B1 공격 +1"); Ok(Engine.AbilOf(D, r).snipe == 0 && Engine.AbilOf(D, r).ignite == 0 && !Engine.AbilOf(D, r).ranged, "B1 레어 자신 능력 없음");
                }
                // 노움 증폭 · 엘프 방어무시 · 마족 흡혈 · 천족 가호 · 트롤 가시
                foreach (var gk in new[] { ("B3", "amp"), ("A3", "magic"), ("A1", "leech"), ("A2", "ward"), ("G2", "thorns") })
                {
                    string g = gk.Item1, k = gk.Item2;
                    var a = Mk2(k == "magic" ? "G2-02" : g + "-01"); var r = Mk2("PN-" + g + "-R");   // v3.75 [방어무시]는 수치 없음 — 방어무시 없는 유닛이 얻는지 본다
                    bool b0 = k == "leech" ? Engine.AbilOf(D, a).leech : k == "magic" ? Engine.AbilOf(D, a).magic : false; int n0 = k == "amp" ? Engine.AbilOf(D, a).amp : 0;
                    int t0 = k == "ward" ? a.t.ward : k == "thorns" ? a.t.thorns : 0;
                    var X = XP(Pl(0, a, r), Pl(1)); Engine.RareAuraSync(X);
                    bool vb = false; int vn = 0; string vs;
                    if (k == "leech") { vb = Engine.AbilOf(D, a).leech; vs = vb ? "true" : "false"; }
                    else if (k == "magic") { vb = Engine.AbilOf(D, a).magic; vs = vb ? "true" : "false"; }
                    else { vn = k == "ward" ? a.t.ward - t0 : k == "thorns" ? a.t.thorns - t0 : Engine.AbilOf(D, a).amp - n0; vs = vn.ToString(); }
                    Ok(k == "leech" || k == "magic" ? vb == true && !b0 : vn == 1, g + " " + k + " " + vs);
                    var ar = Engine.AbilOf(D, r);
                    Ok(ar.snipe == 0 && ar.ward == 0 && !ar.crit && ar.thorns == 0 && !ar.ranged && ar.amp == 0, g + " 레어 자신 능력 없음");
                }
                // 2026-11-16 전투 중 마법이 [치명]을 걸면 오라가 그 뒤에 켜지고, 기록 순서가 발동(✦ 치명) → 마법 부서짐 → "오라 ⚔+2"
                {
                    var b = Mk2("G1-01"); var r = Mk2("PN-G1-R"); var g = Mk2("G1-03"); var sp1 = new CardInst { uid = 900001, id = "SG1-08" }; var f = Mk2("G1-04"); int b0 = b.t.a;
                    var P = new[]
                    {
                        new Player { idx = 0, name = "A", life = 20, crystals = new List<string>(), burn = new List<string>(), reload = 0, field = new List<CardInst> { b, r, g, sp1, null } },
                        new Player { idx = 1, name = "B", life = 20, crystals = new List<string>(), burn = new List<string>(), reload = 0, field = new List<CardInst> { f, null, null, null, null } },
                    };
                    var rec = new List<Step>(); var X = Ctx(P, 0, 1, 7, rec); Engine.RareAuraSync(X); Ok(b.t.a == b0 && !(!b.t.au.IsNullish && b.t.au.Value.a != null && b.t.au.Value.a != 0), "전투 시작: 치명 없으면 오라 꺼짐");
                    Engine.Step(X, new Fx { act = sp1.uid, reveal = sp1.uid }, 950); Engine.CastSpell(X, 0, sp1, 4); Engine.Step(X, new Fx { spell = "SG1-08", shown = sp1.uid }, 800);
                    Ok(b.t.a == b0 + 2 && !b.t.au.IsNullish && b.t.au.Value.a == 2, "셈은 바로: 치명을 받자마자 +2");
                    P[0].field[3] = null; Engine.Step(X, new Fx { shatter = new List<int> { sp1.uid } }, 560); Engine.ResetRng(X);
                    int iG = rec.FindIndex(s => s.floats.Any(z => z.target == b.uid && Regex.IsMatch(z.text, "치명"))), iS = rec.FindIndex(s => s.fx.shatter != null), iA = rec.FindIndex(s => s.fx.aura != null);
                    Ok(iG >= 0 && iG < iS && iS < iA, "순서: 능력 부여 < 마법 부서짐 < 오라 (" + iG + "," + iS + "," + iA + ")");
                    string bk = b.uid.ToString();
                    Ok(rec[iG].snap.units[bk].a == b0 && rec[iS].snap.units[bk].a == b0 && rec[iS].snap.units[bk].au.IsNullish, "부여 · 부서짐 수의 그림엔 아직 오라 없음");
                    int fi = iA >= 0 ? rec[iA].floats.FindIndex(z => z.target == b.uid) : -1;
                    Ok(fi >= 0 && rec[iA].floats[fi].text == "오라 ⚔+2" && rec[iA].floats[fi].cls == "aura" && rec[iA].snap.units[bk].a == b0 + 2, "오라 수: '오라 ⚔+2' (cls aura) · 수치 오름");
                    Ok(rec[iA].fx.aura.Contains(b.uid) && rec[iA].fx.auraSrc.Contains(r.uid) && !rec[iA].fx.aura.Contains(r.uid), "오라 수: 받은 유닛 · 준 레어 표시");
                    Ok(b.t.au.Value.by != null && b.t.au.Value.by[0].g == "G1" && b.t.au.Value.by[0].n == Engine.C(D, r).name, "오라 출처(by): 이름 · 깃발");
                    Engine.Step(X, new Fx(), 300); Ok(rec.Count(s => s.fx.aura != null) == 1, "한 번만 뜸");
                    Ok(rec[rec.Count - 1].snap.units[bk].a == b.t.a, "마지막 수는 참값");
                }
                // 기록 없는 셈(컴퓨터 미리 굴리기)은 연출을 쌓지 않는다
                {
                    var b = Mk2("G1-01"); var r = Mk2("PN-G1-R"); var c = Mk2("EP-G1-1"); var X = XP(Pl(0, b, r, c), Pl(1)); Engine.RareAuraSync(X);
                    Ok(X.auraFx == null && !b.t.au.IsNullish && b.t.au.Value.a == 2, "기록 없으면 auraFx 없음");
                }
                // 쓰러져 이웃이 바뀌어 새로 받은 오라(sweep → step)도 그 수 뒤에 따로 보인다
                {
                    var a = Mk2("B2-01"); var x = Mk2("B2-02"); var r = Mk2("PN-B2-R"); var c = Mk2("B2-05"); int d0 = c.t.d;
                    var P = new[]
                    {
                        new Player { idx = 0, name = "A", life = 20, crystals = new List<string>(), burn = new List<string>(), reload = 0, field = new List<CardInst> { a, x, r, null, null } },
                        new Player { idx = 1, name = "B", life = 20, crystals = new List<string>(), burn = new List<string>(), reload = 0, field = new List<CardInst> { null, null, null, null, null } },
                    };
                    P[0].field[3] = c; var rec = new List<Step>(); var X = Ctx(P, 0, 1, 3, rec); Engine.RareAuraSync(X); Engine.Step(X, new Fx(), 100); Ok(c.t.d == d0 + 1, "c는 처음 범위 안");
                    x.t.alive = false; P[0].field = new List<CardInst> { a, r, c, null, null }; Engine.RareAuraSync(X); Engine.Step(X, new Fx { shatter = new List<int> { x.uid } }, 500); Engine.ResetRng(X);
                    int iA = rec.FindIndex(s => s.fx.aura != null && s.fx.aura.Contains(a.uid));
                    Ok(iA > 0 && rec[iA].fx.aura.Contains(a.uid) && rec[iA - 1].fx.shatter != null && rec[iA - 1].snap.units[a.uid.ToString()].d == rec[iA].snap.units[a.uid.ToString()].d - 1, "당겨져 새로 받은 a에 오라 수");
                }
            });
        }
    }
}
