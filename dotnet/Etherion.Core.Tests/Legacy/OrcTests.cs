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
    // tools/orc/test.js — v3.67 바위주먹 오크 [관통] · [치명] 연계 마법 시험 (숨통 끊기 · 송곳니 반격 · 뼈 부수기 · 오크의 문신)
    public class OrcTests
    {
        static Player Sd(int idx, params string[] ids) { return Side(idx, ids, 30); }
        static CombatCtx X0(Player[] P, int ai, int turn = 1) { return Ctx(P, ai, turn); }
        static int Hp(CardInst u) { return Engine.HpLeft(u); }
        static bool Has(string re, string s) { return Regex.IsMatch(s, re); }
        /* 유닛 스탯을 정해 둔다: [공, 방, 체] */
        static void SetU(CardInst u, int a, int d, int h) { u.t.a = a; u.t.d = d; u.t.h = h; u.t.dmg = 0; u.t.noCoin = true; u.t.shield = false; u.t.taunt = false; u.t.ward = 0; u.t.thorns = 0; }

        [Fact]
        public void Run_Orc()
        {
            LegacyKit.Run("orc", () =>
            {
                Ok(Card("SG1-02").name == "숨통 끊기" && Card("SG1-02").type == "def" && Card("SG1-02").lv == 1, "숨통 끊기 L1 방어");
                Ok(Card("SG1-08").name == "송곳니 반격" && Card("SG1-08").type == "def" && Card("SG1-08").lv == 3, "송곳니 반격 L3 방어");
                Ok(Card("MG-13").name == "뼈 부수기" && Card("MG-13").type == "atk" && Card("MG-13").lv == 2, "뼈 부수기 L2 공격 (v3.95)");
                Ok(T(Card("M2-1").item.shred) && CardFns.ItemAbilities(D, AbSrc.Of(Card("M2-1").item)).Contains("[관통]"), "오크의 문신 [관통]");
                // 뼈 부수기: 방어 0인 유닛 중 공격이 가장 높은 1기만 쓰러짐, 방어가 있는 유닛은 건너뜀
                {
                    var P = new[] { Sd(0, "MG-13"), Sd(1, "G1-01", "G1-25", "B2-24") }; Prep(P);
                    var big = P[1].field[1]; var low = P[1].field[0]; P[1].field[2].t.a = 99;   // 방어 있는 유닛은 공격이 높아도 대상 아님
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(!big.t.alive && low.t.alive && P[1].field[2].t.alive, "뼈 부수기: 방어 0 최강 1기만 쓰러짐 (" + low.t.alive + "," + big.t.alive + "," + P[1].field[2].t.alive + ")");
                }
                // 방어가 있으면 [관통]으로 0이 된 다음에야 대상
                {
                    var P = new[] { Sd(0, "MG-13"), Sd(1, "B2-24") }; Prep(P); var f = P[1].field[0]; int d0 = f.t.d;
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(d0 > 0 && f.t.alive && f.t.d == d0, "뼈 부수기: 방어 " + d0 + "인 유닛은 그대로");
                }
                { var P = new[] { Sd(0, "G1-14", "MG-13"), Sd(1, "B2-32") }; Fight(P, 0, 1, 3); Ok(!P[1].field.Any(u => u != null && u.t.alive), "[관통] 돌격대가 방어 2를 0으로 깎은 뒤 뼈 부수기로 쓰러뜨림"); }
                { var P = new[] { Sd(0, "G1-15", "MG-13"), Sd(1, "B2-32") }; Fight(P, 0, 1, 3); Ok(P[1].field.Any(u => u != null && u.t.alive), "[관통] 없으면 방어 2가 남아 뼈 부수기 빗나감"); }
                // 송곳니 반격 + 숨통 끊기: 방어 턴에 반격 [치명]으로 체력 1 → 전투가 끝날 때 숨통 끊기로 쓰러짐
                {
                    var P = new[] { Sd(0, "G1-35"), Sd(1, "SG1-08", "G1-42", "SG1-02") }; Fight(P, 0, 1, 5);
                    var att = P[0].field.FirstOrDefault(u => u != null && u.id == "G1-35");
                    Ok(att == null, "송곳니 반격 + 숨통 끊기: 바위껍질 곰(공 1)의 반격 [치명] → 숨통 끊기로 7레벨 거수 쓰러짐");
                }
                {
                    var P = new[] { Sd(0, "G1-35"), Sd(1, "SG1-08", "G1-42") }; Fight(P, 0, 1, 5);
                    var att = P[0].field.FirstOrDefault(u => u != null && u.id == "G1-35");
                    Ok(att != null && Hp(att) == 1, "송곳니 반격만: 거수는 체력 1로 남음 (" + (att != null ? (int?)Hp(att) : null) + ")");
                }
                {
                    var P = new[] { Sd(0, "G1-01", "G1-03"), Sd(1, "SG1-02") }; Prep(P);
                    var X = X0(P, 1); Engine.CastSpell(X, 1, P[1].field[0], 1);
                    Ok(P[0].field.All(u => u == null || !u.t.alive), "숨통 끊기: 체력 1 상대 전체 쓰러짐");
                }
                // ---------- v3.82 고르바스의 발톱: 기존 카드 5장을 바꿈 (궁지의 송곳니 · 승전의 함성 · 몸통 박치기 · 사냥감 몰이) ----------
                {
                    var want = new[] { ("SG1-03", "궁지의 송곳니", "atk", 3, "rare"), ("PS-G1-1", "승전의 함성", "atk", 1, "common"), ("SG1-09", "몸통 박치기", "atk", 2, "uncommon"), ("SG1-01", "사냥감 몰이", "any", 1, "common") };
                    foreach (var w in want) { var x = Card(w.Item1); Ok(x.name == w.Item2 && x.type == w.Item3 && x.lv == w.Item4 && Grade(w.Item1) == w.Item5 && x.group == "G1", $"{w.Item1} {w.Item2} · {w.Item3} · L{w.Item4} · {w.Item5} ({x.name} {x.type} L{x.lv} {Grade(w.Item1)})"); }
                }
                // 궁지의 송곳니(v3.95): 아군 공격의 합을 몫으로 상대 맨 앞부터 공 → 방 → 체를 깎고, 쓰러뜨리면 남은 몫은 다음 유닛에게
                {
                    var P = new[] { Sd(0, "SG1-03", "G1-01", "G1-03"), Sd(1, "G1-01", "G1-03") }; Prep(P);
                    SetU(P[0].field[1], 3, 0, 2); SetU(P[0].field[2], 4, 0, 9); SetU(P[1].field[0], 2, 1, 3); SetU(P[1].field[1], 5, 2, 9);
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    var e1 = P[1].field[0]; var e2 = P[1].field[1];
                    Ok(!e1.t.alive, "궁지의 송곳니: 몫 7 → 1번 공 2 · 방 1 · 체 3을 깎아 쓰러뜨림");
                    Ok(e2.t.a == 4 && e2.t.d == 2 && Hp(e2) == 9, "남은 몫 1 → 2번 공격 5 → 4 (" + e2.t.a + "/" + e2.t.d + "/" + Hp(e2) + ")");
                    Ok(P[0].field[1].t.a == 3 && Hp(P[0].field[1]) == 2, "아군 스탯은 그대로 (몫으로 쓰기만)");
                }
                { var x = Card("SG1-03"); Ok(x.name == "궁지의 송곳니" && x.type == "atk" && x.lv == 3 && Grade("SG1-03") == "rare" && Has("공격을 모두 더한", x.text), "궁지의 송곳니: 공격 L3 레어 · 새 글"); }
                // 웅크린 늑대(MC-01, 전 각성): 아군 공격 1로 고정 → 줄어든 합만큼 상대 전체 공격 −
                { var x = Card("MC-01"); Ok(x.name == "웅크린 늑대" && x.type == "def" && x.lv == 2 && Grade("MC-01") == "uncommon", "웅크린 늑대: 방어 L2 고급 (" + x.name + " " + x.type + " L" + x.lv + " " + Grade("MC-01") + ")"); }
                {
                    var P = new[] { Sd(0, "MC-01", "G1-01", "G1-03", "G1-04"), Sd(1, "G1-01", "G1-03") }; Prep(P);
                    var A = P[0].field.Skip(1).Take(3).ToList(); SetU(A[0], 5, 0, 5); SetU(A[1], 3, 0, 5); SetU(A[2], 1, 0, 5);
                    SetU(P[1].field[0], 8, 0, 5); SetU(P[1].field[1], 4, 0, 5);
                    var X = X0(P, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(A.All(u => u.t.a == 1), "아군 공격 모두 1 (" + string.Join("/", A.Select(u => u.t.a)) + ")");
                    Ok(P[1].field[0].t.a == 2 && P[1].field[1].t.a == 0, "줄어든 4 + 2 = 6 → 상대 공격 8 → 2, 4 → 0 (0 아래로 안 내려감) (" + P[1].field[0].t.a + "/" + P[1].field[1].t.a + ")");
                    Engine.AddStat(X, A[0], "a", 3); Ok(A[0].t.a == 1, "이번 턴 고정: 뒤에 공격 +3이 와도 1");
                }
                // (무한한 격노 MG-04는 v3.87에 원한의 일격으로 바뀜 — 아래 v3.87 시험)
                // 승전의 함성: 전투가 끝날 때 살아남은 아군 수만큼 상대 생명 −
                {
                    var P = new[] { Sd(0, "PS-G1-1", "G1-01", "G1-01", "G1-03"), Sd(1) }; Prep(P);
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1); P[0].field[2].t.alive = false; Engine.G1VictoryEnd(X);
                    Ok(P[1].life == 28, "승전의 함성: 살아남은 2기 → 상대 생명 30 → 28 (" + P[1].life + ")");
                }
                // 몸통 박치기: 아군 3기 → 상대 전체 체력 −6(방어 무시), 아군마다 체력 −3
                {
                    var P = new[] { Sd(0, "SG1-09", "G1-01", "G1-01", "G1-03"), Sd(1, "G1-01", "G1-03") }; Prep(P);
                    foreach (var u in P[0].field.Skip(1).Take(3)) SetU(u, 1, 0, 10); SetU(P[0].field[3], 1, 0, 3);
                    foreach (var u in P[1].field.Take(2)) SetU(u, 1, 5, 20);
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[1].field[0].t.dmg == 6 && P[1].field[1].t.dmg == 6, "몸통 박치기: 상대마다 체력 −6 (방어 5 무시) (" + P[1].field[0].t.dmg + ")");
                    Ok(Hp(P[0].field[1]) == 7 && !P[0].field[3].t.alive, "아군마다 체력 −3: 10 → 7, 체력 3인 유닛은 쓰러짐");
                }
                // 사냥감 몰이(v3.95): 방어는 빼고 남은 체력이 낮은 순으로 맨 앞부터
                {
                    var P = new[] { Sd(0, "SG1-01"), Sd(1, "G1-01", "G1-03", "G1-04") }; Prep(P);
                    var a = P[1].field[0]; var b = P[1].field[1]; var d = P[1].field[2]; SetU(a, 1, 0, 6); SetU(b, 1, 9, 3); SetU(d, 1, 0, 5); d.t.dmg = 1;
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[1].field[0] == b && P[1].field[1] == d && P[1].field[2] == a, "사냥감 몰이: 남은 체력 3(방어 9) → 4 → 6 순 — 방어는 보지 않는다");
                }
                {
                    var P = new[] { Sd(0, "MC-03"), Sd(1, "G1-01", "G1-03") }; Prep(P);
                    var a = P[1].field[0]; var b = P[1].field[1]; SetU(a, 1, 0, 3); SetU(b, 1, 2, 10);
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[1].field[0] == b, "뒤바뀐 물길(인어)은 그대로: 높은 순 · 2026-11-24부터 홀림 없음");   // JS의 `!b.t.charm`은 열쇠 charm이 없어 늘 참 — Core에는 그 열쇠가 없다
                }
                // ---------- v3.95 오크 마법 손질: 늑대 기습 · 대지 가르기 고급, 효과 그대로 ----------
                {
                    Ok(Grade("RS-G1-1") == "uncommon" && Card("RS-G1-1").name == "늑대 기습" && Card("RS-G1-1").lv == 1, "늑대 기습: 고급 L1 (" + Grade("RS-G1-1") + ")");
                    Ok(Grade("RS-G1-3") == "uncommon" && Card("RS-G1-3").name == "대지 가르기" && Card("RS-G1-3").lv == 3, "대지 가르기: 고급 L3 (" + Grade("RS-G1-3") + ")");
                    Ok(Has("아군 전체 공격 \\+1", Card("RS-G1-3").text), "대지 가르기: 아군 전체 공격 +1은 그대로");
                    Ok(Has("남은 체력이 낮은 순", Card("SG1-01").text), "사냥감 몰이 글: 남은 체력이 낮은 순");
                }
                // ---------- v3.87 원한의 일격(MG-04) · 피의 맹세(RS-G1-2) ----------
                {
                    Ok(Card("MG-04").name == "원한의 일격" && Card("MG-04").type == "atk" && Card("MG-04").lv == 2, "원한의 일격 L2 공격");
                    Ok(Card("RS-G1-2").name == "피의 맹세" && Card("RS-G1-2").type == "def" && Card("RS-G1-2").lv == 2 && Grade("RS-G1-2") == "rare", "피의 맹세 L2 방어 · 레어");
                    Ok(Card("NG1-1").name == "격노", "격노는 그대로");
                }
                // 원한의 일격: 소각장의 유닛 카드 수만큼 뒤 1칸 유닛 공격 + (마법 · 아이템은 세지 않음)
                {
                    var P = new[] { Sd(0, "MG-04", "G1-01", "G1-03"), Sd(1, "G1-01") }; Prep(P);
                    P[0].burn = new List<string> { "G1-01", "G1-03", "G1-04", "SG1-02", "M2-1" }; SetU(P[0].field[1], 2, 0, 5); SetU(P[0].field[2], 2, 0, 5);
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[0].field[1].t.a == 5 && P[0].field[2].t.a == 2, "원한의 일격: 소각장 유닛 3장 → 뒤 1칸 공 2 → 5, 그 뒤는 그대로 (" + P[0].field[1].t.a + " / " + P[0].field[2].t.a + ")");
                }
                {
                    var P = new[] { Sd(0, "MG-04", "G1-01"), Sd(1, "G1-01") }; Prep(P); P[0].burn = new List<string> { "SG1-02" };
                    SetU(P[0].field[1], 2, 0, 5); var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[0].field[1].t.a == 2, "원한의 일격: 소각장에 유닛이 없으면 그대로");
                }
                // 피의 맹세: 결속 → 쓰러지면 피가 뒤로(이어서) → 살아남은 유닛이 다음 턴 쓰러진 유닛 공격의 합만큼 +
                {
                    var P = new[] { Sd(0, "RS-G1-2", "G1-01", "G1-03", "G1-04", "G1-01"), Sd(1) }; Prep(P);
                    var a = P[0].field[1]; var b = P[0].field[2]; var d = P[0].field[3]; var e = P[0].field[4]; SetU(a, 2, 0, 5); SetU(b, 4, 0, 5); SetU(d, 0, 0, 5); SetU(e, 1, 0, 5);
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(new[] { a, b, d, e }.All(u => u.t.blood != null && u.t.blood.Count == 1), "피의 맹세: 아군마다 피 1개");
                    a.t.alive = false; Engine.G1OathSweep(X);
                    Ok(b.t.blood.Count == 2 && a.t.blood.Count == 0, "앞 유닛이 쓰러지면 피가 바로 뒤로: 2개 (" + b.t.blood.Count + ")");
                    b.t.alive = false; d.t.alive = false; Engine.G1OathSweep(X);
                    Ok(e.t.blood.Count == 4, "뒤 유닛도 쓰러지면 받은 피까지 다시 뒤로(둘이 같이 쓰러져도 이어짐): 4개 (" + e.t.blood.Count + ")");
                    Engine.G1OathEnd(X); var kb = e.t.keep != null ? e.t.keep.blood : null;
                    Ok(kb != null && kb.turn == 2 && kb.v.Sum(x => x.a) == 6 && kb.v.Count == 3, "살아남은 유닛: 받은 피 3개(2 + 4 + 0) → 다음 턴 공격 +6, 자기 피는 값 없음 (" + (kb != null ? string.Join(",", kb.v.Select(x => x.a)) : "") + ")");
                    Engine.ResetTurn(D, e, false, null); int bse = Engine.BaseStats(D, e, true, null).a;
                    Ok(e.t.a == bse + 6, "다음 턴 준비(resetTurn): 공격 " + bse + " + 6 = " + e.t.a);
                    Engine.ResetTurn(D, e, false, null); Ok(e.t.a == bse + 6, "준비 중 다시 세워도(장착 등) 한 번만 더해짐");
                    var X2 = X0(P, 1, 2); Engine.G1OathEnd(X2); Engine.ResetTurn(D, e, false, null);
                    Ok(e.t.keep.blood == null && e.t.a == bse, "그 다음 턴 전투가 끝나면 지워진다 (" + e.t.a + ")");
                }
                {
                    var P = new[] { Sd(0, "G1-01", "RS-G1-2"), Sd(1) }; Prep(P); var a = P[0].field[0];
                    var X = X0(P, 0); Engine.CastSpell(X, 0, P[0].field[1], 2); a.t.alive = false; Engine.G1OathSweep(X); Engine.G1OathEnd(X);
                    Ok(a.t.blood.Count == 0 && !(a.t.keep != null && a.t.keep.blood != null), "뒤에 아군이 없으면 피는 흩어진다");
                }
                // 실제 전투: 방어 턴에 앞 유닛이 쓰러지고 뒤 유닛이 피를 받아 살아남음
                {
                    var P = new[] { Sd(0, "G1-01", "G1-01", "G1-01"), Sd(1, "RS-G1-2", "G1-01", "G1-03") }; Prep(P);
                    SetU(P[0].field[0], 6, 0, 30); SetU(P[0].field[1], 0, 0, 30); SetU(P[0].field[2], 0, 0, 30);
                    var a = P[1].field[1]; var b = P[1].field[2]; SetU(a, 3, 0, 4); SetU(b, 1, 0, 30);
                    Engine.RunCombatCore(Ctx(P, 0, 1, 3));
                    var kb = b.t.keep != null ? b.t.keep.blood : null;
                    Ok(!a.t.alive && b.t.alive && kb != null && kb.v.Count == 1 && kb.v[0].a == 3, "전투: 맨 앞(공 3)이 쓰러져 피가 뒤로 → 다음 턴 +3 (" + (kb != null ? string.Join(",", kb.v.Select(x => x.a)) : "") + ")");
                }
            });
        }
    }
}
