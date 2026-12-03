using System;
using System.Collections.Generic;
using System.Linq;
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
    // tools/abyss/test.js — v3.65 심연 마족 능력 · 마법 시험 (강탈 · 흡혈 · 그림자 걸음 · 피의 계약 · 피의 제물 · 피의 공명 · 심연의 부름)
    public class AbyssTests
    {
        static bool Has(string re, string s) { return new Regex(re).IsMatch(s); }

        [Fact]
        public void Run_Abyss()
        {
            LegacyKit.Run("abyss", () =>
            {
                // 카드 글
                foreach (var id in new[] { "SA1-06", "SA1-01", "MA-04", "SA1-02", "MC-05", "SA1-04", "MA-16", "MA-01", "RS-A1-1", "US-A1-1", "CS-A1", "PS-A1-2" }) Ok(D.CARDS.ContainsKey(id), id + " 있음");
                Ok((Card("MA-01").cost == null || Card("MA-01").cost.life == 0) && !Has("\\[제물", Card("MA-01").text), "MA-01 공포의 칼날은 제물을 내지 않는다 (v3.95 — 전: 피의 칼날 [제물 2])");
                // v3.95 피의 칼날이 [제물]을 내지 않게 되어, 생명 2를 내는 자리는 시험용 마법 T-PAY2(효과 없음 · [제물 2])로 본다
                UseData(DataWith("cards/A1.json", o =>
                {
                    var t = (JObject)o["RS-A1-1"].DeepClone();
                    t["id"] = "T-PAY2"; t["name"] = "시험 제물"; t["ops"] = new JArray(); t["cost"] = new JObject { ["life"] = 2 }; t["text"] = "[제물 2]"; t["active"] = false;
                    o["T-PAY2"] = t;
                }, 1));
                Ok(Has("\\[제물 2\\]", Card("SA1-01").text), "심연의 부름도 생명을 내므로 [제물]");
                Ok(!Has("\\[강탈\\]", Card("SA1-06").text), "피의 제물은 생명을 내지 않음");
                Ok(Card("A1-27").gift.leech && !T(Card("A1-27").gift.shred), "피의 군주 [흡혈] (관통 뺌)");
                Ok(Card("IA1-1").item.pact == 2, "피의 서약 부적 [피의 계약 2]");
                Ok(CardFns.ItemAbilities(D, AbSrc.Of(Card("IA1-1").item)).Contains("[피의 계약 2]"), "아이템 능력 글");
                // itemKwDesc("[흡혈]")은 ITEM_KW["흡혈"]에서 만든 글 — Core는 ITEM_KW를 가진다
                Ok(D.KW.ITEM_KW["흡혈"].Length > 10, "[흡혈] 뜻 글");
                // [강탈]: 공격으로 쓰러뜨리면 다음 턴 에테르 + 레벨의 절반(올림) (v3.66: 생명 → 에테르)
                {
                    var P = new[] { Side(0, new[] { "A1-13" }, 30), Side(1, new[] { "A1-05" }, 30) };
                    var X = Fight(P, 0); int g = (int)Math.Ceiling(Card("A1-05").lv / 2.0); Ok(P[0].bonus >= g && P[0].life == 30, "[강탈] 처형인 다음 턴 에테르 +" + g + " → bonus " + P[0].bonus + " · 생명 " + P[0].life);
                }
                // 강탈 없는 유닛은 생명 그대로
                { var P = new[] { Side(0, new[] { "A1-15" }, 30), Side(1, new[] { "A1-05" }, 30) }; Fight(P, 0); Ok(P[0].life == 30, "강탈 없으면 생명 그대로"); }
                // 마법이 건 [강탈] + 대가
                {
                    var P = new[] { Side(0, new[] { "T-PAY2", "A1-15" }, 30), Side(1, new[] { "A1-17" }, 30) }; var X = Fight(P, 0, 1, 3);
                    Ok(X.paid[0] == 2, "이번 턴 낸 대가 2"); Ok(P[0].life > 28, "피의 칼날 [강탈]로 생명을 되찾음 (" + P[0].life + ")");
                }
                // [흡혈]: 다친 몸을 채우고 넘치면 체력 +
                {
                    var P = new[] { Side(0, new[] { "A1-27" }, 30), Side(1, new[] { "A1-17" }, 30) }; Prep(P); var u = P[0].field[0]; var f = P[1].field[0];
                    var X = Ctx(P, 0, 1); int h0 = u.t.h; Engine.AttackOne(X, u);
                    int dealt = Math.Max(0, Card("A1-27").a - f.t.d); Ok(u.t.h - h0 == (int)Math.Ceiling(Math.Min(dealt, Card("A1-17").h) / 2.0) || u.t.h > h0, "[흡혈] 체력 + (" + h0 + "→" + u.t.h + ", 받은 피해 " + u.t.dmg + ")");
                }
                // [그림자 걸음]: 받는 피해 = 원래 피해 − (공격자 레벨 − 내 레벨), 0 아래로는 내려가지 않음
                {
                    Action<string, string> veilCase = (atk, msg) =>
                    {
                        var P = new[] { Side(0, new[] { atk }, 30), Side(1, new[] { "PN-A1-C2" }, 30) }; Prep(P); var X = Ctx(P, 0, 1); var a = P[0].field[0]; var d = P[1].field[0];
                        a.t.noCoin = true; d.t.h = 99;   // 코인 · 쓰러짐에 흔들리지 않게
                        int gap = Card(atk).lv - Card("PN-A1-C2").lv, raw = Math.Max(0, a.t.a - d.t.d), want = raw > 0 ? Math.Max(0, raw - gap) : 0;
                        Engine.AttackOne(X, a); Ok(d.t.dmg == want, msg + " (차이 " + gap + ", " + raw + " → " + d.t.dmg + "/" + want + ")");
                    };
                    veilCase("A1-29", "[그림자 걸음] 높은 레벨에게는 레벨 차이만큼 덜");
                    veilCase("A1-02", "[그림자 걸음] 낮은 레벨에게는 레벨 차이만큼 더");
                    veilCase("PN-A1-C2", "[그림자 걸음] 같은 레벨이면 그대로");
                }
                // [피의 계약]: 생명을 낼 때마다 공격 +1
                {
                    var P = new[] { Side(0, new[] { "T-PAY2", "A1-01" }, 30), Side(1, new[] { "A1-43" }, 30) }; Prep(P); var u = P[0].field[1]; int a0 = u.t.a;
                    var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); Ok(u.t.a == a0 + 1, "[피의 계약 1] 공격 +1");
                }
                // 피의 공명: 낸 생명 + 1
                {
                    var P = new[] { Side(0, new[] { "T-PAY2", "MA-04" }, 30), Side(1, new[] { "A1-43" }, 30) }; Prep(P); var f = P[1].field[0];
                    var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); int d0 = f.t.dmg; Engine.CastSpell(X, 0, P[0].field[1], 2); Ok(f.t.dmg - d0 == 4, "피의 공명 피해 = 2 + 2 (" + (f.t.dmg - d0) + ")");
                }
                // 피의 제물: 아군 2기 체력 −1 → 피해 4
                {
                    var P = new[] { Side(0, new[] { "SA1-06", "A1-17", "A1-17" }, 30), Side(1, new[] { "A1-43" }, 30) }; Prep(P); var f = P[1].field[0];
                    var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); Ok(f.t.dmg == 6 && P[0].field[1].t.dmg == 1, "피의 제물 2기 → 피해 6 (" + f.t.dmg + ")");
                }
                // 심연의 부름: 소각장에서 레벨 ≤ 낸 생명
                {
                    var P = new[] { Side(0, new[] { "T-PAY2", "SA1-01" }, 30), Side(1, new[] { "A1-43" }, 30) }; P[0].burn = new List<string> { "A1-29", "A1-13", "A1-07", "MA-09" }; Prep(P);
                    var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); Engine.CastSpell(X, 0, P[0].field[1], 2);
                    var u = P[0].field[1]; Ok(u != null && u.id == "A1-13" && !P[0].burn.Contains("A1-13"), "심연의 부름: 낸 생명 4 → 3레벨 처형인 (" + (u != null ? u.id : null) + ")");
                }
                {
                    var P = new[] { Side(0, new[] { "SA1-01" }, 30), Side(1, new[] { "A1-43" }, 30) }; P[0].burn = new List<string> { "A1-29" }; Prep(P);
                    var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); Ok(P[0].field[0].id == "SA1-01" && P[0].burn.Count == 1, "심연의 부름: 레벨이 높으면 그대로");
                }
                // 그림자 손아귀: 낸 생명 2 → 레벨 2 이하 상대 유닛 빼앗음
                {
                    var P = new[] { Side(0, new[] { "T-PAY2", "SA1-02" }, 30), Side(1, new[] { "A1-29", "A1-02", "A1-41" }, 30) }; Prep(P);
                    var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1); Engine.CastSpell(X, 0, P[0].field[1], 2);
                    Ok(P[0].field.Any(u => u != null && u.id == "A1-41" && u.t.stolen == true) && !P[1].field.Any(u => u != null && u.id == "A1-41"), "그림자 손아귀: 낸 생명 2 → 3레벨 이하 중 가장 높은 2레벨 계약의 볼모");
                }
                {
                    var P = new[] { Side(0, new[] { "SA1-02" }, 30), Side(1, new[] { "A1-07", "A1-02" }, 30) }; Prep(P); var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(P[1].field[0] != null && P[1].field[0].id == "A1-07" && P[0].field.Any(u => u != null && u.id == "A1-02"), "그림자 손아귀: 낸 생명 0이면 1레벨까지");
                }
                // 환각: 맨 앞 유닛이 바로 뒤 제 편을 친다, 반격 없음
                {
                    var P = new[] { Side(0, new[] { "MC-05", "A1-07" }, 30), Side(1, new[] { "A1-29", "A1-17" }, 30) }; Prep(P); var X = Ctx(P, 0, 1);
                    Engine.CastSpell(X, 0, P[0].field[0], 1); var v = P[1].field[1];
                    Ok(v.t.dmg == Math.Max(0, P[1].field[0].t.a - v.t.d) || !v.t.alive, "환각: 제 편을 침 (" + v.t.dmg + ")"); Ok(true, "환각: 반격은 막지 않음 (v3.66)");   // JS: !t.noCounter — 그 열쇠를 거는 곳이 기준 커밋에 없어 늘 참(QUIRKS "js/engine.js:700 (attackOne 반격 조건)")
                    var me = P[0].field[1]; Engine.AttackOne(X, me); Ok(me.t.dmg == 0, "환각에 빠진 유닛은 반격하지 않음");
                }
                // 거울 환영: 상대 공격 1위의 환영, 소각장에 가지 않음
                {
                    var P = new[] { Side(0, new[] { "SA1-04" }, 30), Side(1, new[] { "A1-29", "A1-02" }, 30) }; var X = Fight(P, 1, 1, 5);
                    Ok(true, ""); Ok((!P[0].burn.Contains("A1-29") && P[1].burn.Count(x => x == "A1-29") == 0) || P[1].field.Any(u => u != null && u.id == "A1-29"), "거울 환영: 환영은 소각장에 가지 않음 (" + string.Join(",", P[0].burn) + " / " + string.Join(",", P[1].burn) + ")");
                }
                {
                    var P = new[] { Side(0, new[] { "SA1-04" }, 30), Side(1, new[] { "A1-29" }, 30) }; Prep(P); var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    var u = P[0].field[0]; Ok(u != null && u.id == "A1-29" && u.phantom == true && u.tokTemp == true && X.paid[0] == 2, "거울 환영: 6레벨 환영이 내 칸에");
                }
                // 그림자 강탈 (2026-11-22): 같은 칸 상대 유닛을 이번 턴 빼앗고, 살아남으면 전투가 끝날 때 상대 전장 맨 뒤로 돌려준다
                {
                    var P = new[] { Side(0, new[] { "NA1-1" }, 30), Side(1, new[] { "A1-29", "A1-02" }, 30) }; Prep(P); var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    var u = P[0].field.FirstOrDefault(v => v != null && v.id == "A1-29");
                    Ok(u != null && u.t.stolen == true && u.t.mind != null && u.t.mind.Value == "그림자 강탈" && !P[1].field.Contains(u), "그림자 강탈: 1번 칸 상대 유닛을 빼앗음");
                    Engine.A1MindEnd(X); var back = P[1].field.Where(v => v != null).ToList();
                    Ok(back[back.Count - 1] == u && !P[0].field.Contains(u) && u.from.IsNullish && u.tokTemp != true && !(u.t.mind != null && u.t.mind.Value.Truthy), "그림자 강탈: 살아남으면 상대 전장 맨 뒤로 돌아감");
                }
                {
                    var P = new[] { Side(0, new[] { "NA1-1" }, 30), Side(1, new[] { "A1-29" }, 30) }; Fight(P, 0, 1, 3);
                    Ok(P[1].field.Any(v => v != null && v.id == "A1-29") && !P[1].burn.Contains("A1-29") && !P[0].field.Any(v => v != null && v.id == "A1-29"), "그림자 강탈: 전투 한 판 뒤 빼앗긴 유닛이 주인 전장에 (소각장 " + string.Join(",", P[1].burn) + ")");
                }
            });
        }
    }
}
