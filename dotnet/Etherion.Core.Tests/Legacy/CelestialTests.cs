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
    // tools/celestial/test.js — v3.77 성광 천족: 침묵의 기도 · 구원의 빛 · 심판의 저울 · 응보의 빛 (engine 끝 "v3.77 성광 천족" 절) + 유닛 능력 손질
    public class CelestialTests
    {
        const int Slots = 6;

        static void PrepNc(Player[] P)
        {
            foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) { Engine.ResetTurn(D, it, false, null); it.t.noCoin = true; }
        }

        class R
        {
            public string id; public int a, d, h, hp; public bool crit, shred; public int bleed, ward; public bool shield; public string red;
        }

        class Foe
        {
            public string id; public OrderedMap<string, JsNumBool> gx; public Action<UnitTurn> t;
        }

        static Foe F(string id, string gxKey = null, double gxVal = 1, Action<UnitTurn> t = null)
        {
            var f = new Foe { id = id, t = t };
            if (gxKey != null)
            {
                f.gx = new OrderedMap<string, JsNumBool>();
                f.gx[gxKey] = (gxKey == "bleed") ? JsNumBool.FromNumber(gxVal) : JsNumBool.FromBool(true);
            }
            return f;
        }

        static List<R> Cast(string id, string[] mine, Foe[] foe)
        {
            var P = new[] { Side(0, new[] { id }.Concat(mine).ToArray()), Side(1, foe.Select(f => f.id).ToArray()) }; PrepNc(P);
            for (int i = 0; i < P[1].field.Count; i++)
            {
                var u = P[1].field[i]; if (u == null || i >= foe.Length) continue;
                if (foe[i].gx != null) { var m = new OrderedMap<string, JsNumBool>(); foreach (var kv in foe[i].gx) m[kv.Key] = kv.Value; u.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Of(m); }
                if (foe[i].t != null) foe[i].t(u.t);
            }
            var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
            return P[1].field.Where(u => u != null).Select(u =>
            {
                var ab = Engine.AbilOf(D, u);
                return new R { id = u.id, a = u.t.a, d = u.t.d, h = u.t.h, hp = Engine.HpLeft(u), crit = ab.crit, shred = ab.shred, bleed = ab.bleed, ward = u.t.ward, shield = u.t.shield.Truthy, red = string.IsNullOrEmpty(u.t.redeemed) ? null : u.t.redeemed };
            }).ToList();
        }

        class Fr { public int[] blk; public List<(string id, int dmg, bool alive)> atk; public List<(string id, int ward, int dmg)> def; public string logs; }

        static Fr FightR(string[] atk, string[] def)
        {
            var P = new[] { Side(0, atk), Side(1, def) }; PrepNc(P); var X = Ctx(P, 0, 1, 5); Engine.RunCombatCore(X);
            return new Fr
            {
                blk = X.a2Blk != null ? (int[])X.a2Blk.v.Clone() : new[] { 0, 0 },
                atk = P[0].field.Where(u => u != null).Select(u => (u.id, u.t.dmg, u.t.alive)).ToList(),
                def = P[1].field.Where(u => u != null).Select(u => (u.id, u.t.ward, u.t.dmg)).ToList(),
                logs = string.Join("\n", X.rec.SelectMany(r => r.logs.Select(l => l.text))),
            };
        }

        class Jr { public int[] ad; public string[] hp; }

        static Jr Judge(string[] mine, string[] foe, Action<UnitTurn>[] setA = null, Action<UnitTurn>[] setF = null)
        {
            var P = new[] { Side(0, new[] { "RS-A2-1" }.Concat(mine).ToArray()), Side(1, foe) }; PrepNc(P);
            var us = P[0].field.Where(u => u != null && Engine.IsUnit(D, u)).ToList();
            for (int i = 0; i < us.Count; i++) if (setA != null && i < setA.Length && setA[i] != null) setA[i](us[i].t);
            var fs = P[1].field.Where(u => u != null).ToList();
            for (int i = 0; i < fs.Count; i++) if (setF != null && i < setF.Length && setF[i] != null) setF[i](fs[i].t);
            var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
            return new Jr
            {
                ad = P[0].field.Where(u => u != null && Engine.IsUnit(D, u)).Select(u => u.t.d).ToArray(),
                hp = P[1].field.Where(u => u != null).Select(u => u.t.alive ? Engine.HpLeft(u).ToString() : "x").ToArray(),
            };
        }

        static string J(IEnumerable<int> a) { return "[" + string.Join(",", a) + "]"; }
        static string JS(IEnumerable<string> a) { return "[" + string.Join(",", a.Select(s => "\"" + s + "\"")) + "]"; }

        [Fact]
        public void Run_Celestial()
        {
            LegacyKit.Run("celestial", () =>
            {
                Action<string, string, string, int, string> card = (id, name, type, lv, gr) =>
                    Ok(Card(id).name == name && Card(id).type == type && Card(id).lv == lv && Card(id).group == "A2" && Grade(id) == gr, $"{id} {name} · {type} · L{lv} · {gr}");
                card("SA2-03", "침묵의 기도", "def", 2, "uncommon");
                card("NA2-1", "구원의 빛", "any", 3, "common");
                card("SA2-07", "심판의 저울", "any", 2, "common");
                card("RS-A2-2", "응보의 빛", "def", 3, "rare");
                // 카드마다 flavor(CardDef.flavor)의 낱말은 Core 데이터에 있다. js/celestial.js 소스의 `brief: "` 7개 세기만 소스 글이라 뺀다(not-in-core)
                Ok(new[] { ("SA2-03", "침묵"), ("NA2-1", "빛이 내려앉은"), ("SA2-07", "저울") }.All(t => (Card(t.Item1).flavor ?? "").Contains(t.Item2)) && (Card("RS-A2-2").flavor ?? "").Contains("칼날"), "짧은 문구 · 서사(lore.js · 카드 설명)");

                // ---------- 침묵의 기도 ----------
                {
                    var r = Cast("SA2-03", new[] { "A2-05" }, new[] { F("G2-30", "crit", 1, t => { t.shield = true; t.ward = 2; }), F("G2-30", "shred"), F("G2-30", "crit") });
                    Ok(!r[0].crit && !r[1].shred && r[2].crit, "침묵: 맨 앞 2기만 능력 꺼짐 (" + string.Join(",", r.Select(x => x.crit || x.shred)) + ")");
                    Ok(!r[0].shield && r[0].ward == 0, "걸린 보호막 · 가호도 꺼짐");
                }
                {
                    var r = Cast("SA2-03", new[] { "A2-01" }, new[] { F("G2-30", "crit"), F("G2-30", "shred"), F("G2-30", "crit") });
                    Ok(r.All(x => !x.crit && !x.shred), "아군에 [정화] 유닛(성광 견습생)이 있으면 상대 전체");
                }

                // ---------- 구원의 빛 ----------
                {
                    var r = Cast("NA2-1", new[] { "A2-36" }, new[] { F("G2-30"), F("A2-41"), F("A2-42") });   // 아군 맨 앞 L7 · 상대: 능력 없음 · 관통 L2 · 출혈 L4
                    Ok(r[0].red == null && r[1].red == "PN-A2-C1" && r[2].red == null, "구원: 능력 있는 맨 앞 1기(광신 돌격병)만 (" + string.Join(",", r.Select(x => x.red)) + ")");
                    Ok(r[1].a == 0 && r[1].d == 2 && r[1].h == 4 && !r[1].shred, "새벽성 작은 성상 0/2/4 · 능력 없음 (" + r[1].a + "," + r[1].d + "," + r[1].h + ")");
                }
                {
                    var r = Cast("NA2-1", new[] { "A2-41" }, new[] { F("A2-41"), F("A2-42") });   // 아군 맨 앞 L2 → L2 · L4 모두 낮지 않음
                    Ok(r.All(x => x.red == null), "아군 맨 앞보다 레벨이 낮아야 한다(같으면 안 됨)");
                }
                { var r = Cast("NA2-1", new[] { "A2-36" }, new[] { F("A2-42", null, 1, t => t.dmg = 0) }); Ok(r[0].hp == 4, "피해 없던 유닛은 체력 4"); }
                { var r = Cast("NA2-1", new[] { "A2-36" }, new[] { F("G2-30", "crit", 1, t => t.dmg = 9) }); Ok(r[0].red != null && r[0].hp == 1, "받은 피해가 많아도 체력 1은 남는다 (" + r[0].hp + ")"); }
                { var r = Cast("NA2-1", new[] { "A2-36" }, new[] { F("G2-30", "crit", 1, t => t.@lock = true) }); Ok(r[0].red == null && r[0].crit, "[저주 면역]이면 막힌다"); }

                // v3.90 카드 자체가 작은 성상이 된다(이름 · 레벨 · 능력) — 다음 턴엔 되돌아온다 · 쓰러지면 소각장엔 원래 카드
                {
                    var P = new[] { Side(0, new[] { "NA2-1", "A2-36" }), Side(1, new[] { "A2-41" }) }; PrepNc(P); var X = Ctx(P, 0, 1); Engine.CastSpell(X, 0, P[0].field[0], 1);
                    var u = P[1].field[0]; var c0 = Engine.C(D, u);
                    var now = new List<string> { c0.id, c0.name, c0.lv.ToString(), Engine.AbilOf(D, u).shred ? "true" : "false", u.id };
                    Engine.ResetTurn(D, u, false, null); now.Add(Engine.C(D, u).id); now.Add(Engine.AbilOf(D, u).shred ? "true" : "false");
                    Ok(string.Join("|", now) == "PN-A2-C1|새벽성 작은 성상|2|false|A2-41|A2-41|true", "구원: 카드가 이번 턴 작은 성상(이름 · 레벨 · 능력 없음), 다음 턴 원래대로 (" + string.Join(",", now) + ")");
                }
                // ---------- 심판의 저울 ----------
                {
                    var r = Cast("SA2-07", new string[0], new[] { F("A2-42"), F("A2-17", "bleed", 1), F("A2-41") });   // 출혈 9/1/1 L4 · 출혈(걸어 줌) 2/2/6 L3 · 관통 5/0/1 L2
                    Ok(r[0].a == 5 && r[1].a == 0 && r[2].a == 5, "저울: 같은 [출혈] 둘 → 집행자 공 9 − L4 = 5, 심문관 2 − L3 → 0(0 아래로 안 내려감), 혼자인 [관통]은 그대로 (" + string.Join(",", r.Select(x => x.a)) + ")");
                }
                { var r = Cast("SA2-07", new string[0], new[] { F("A2-41"), F("A2-42") }); Ok(r[0].a == 5 && r[1].a == 9, "같은 능력이 없으면 아무 일도 없다"); }

                // ---------- 응보의 빛 ----------
                {
                    var r = FightR(new[] { "A2-29", "A2-33" }, new[] { "RS-A2-2", "A2-33" });   // 방어 쪽 1번 칸 응보의 빛 → 아군 전체 가호 +1 (솔란테의 방패 가호 1 → 2)
                    var ret = new Regex(@"응보의 빛\] P1이\(가\) 이번 턴 막은 피해 (\d+)").Match(r.logs);
                    Ok(r.blk[1] >= 2, "가호로 막은 피해를 센다 (" + string.Join(",", r.blk) + ")");
                    Ok(ret.Success && int.Parse(ret.Groups[1].Value) == r.blk[1], "전투가 끝날 때 막은 피해만큼 되돌린다 (" + (ret.Success ? ret.Groups[1].Value : null) + ")");
                    Ok(ret.Success && r.atk.Any(u => u.dmg >= int.Parse(ret.Groups[1].Value)), "체력이 가장 높은 상대 유닛이 체력 −" + (ret.Success ? ret.Groups[1].Value : null));
                }
                {
                    var P = new[] { Side(0, new[] { "RS-A2-2", "A2-33" }), Side(1, new[] { "G2-30", "A2-42" }) }; PrepNc(P); var X = Ctx(P, 1, 1);
                    Engine.CastSpell(X, 0, P[0].field[0], 1); var u = P[0].field[1]; u.t.shield = true; Engine.Hurt(X, u, 20, null); Engine.Hurt(X, u, 5, null); Engine.A2RetribEnd(X, () => { });
                    int r0 = X.a2Blk.v[0]; var r1 = P[1].field.Select(x => x == null ? (int?)null : x.t.dmg).ToList();
                    Ok(r0 == 12 && r1[0] == 12, "v3.90 상한 없음: 보호막 10(20의 절반 — 2026-12-01) + 가호 2 = 막은 피해 12 → 12 그대로 (" + r0 + "," + r1[0] + ")");
                }

                // ---------- 유닛 능력 · 아이템 ----------
                Func<string, Gift> G = id => Card(id).gift ?? new Gift();
                Ok(T(G("A2-41").shred) && T(G("A2-36").magic), "남긴 공격 능력: 광신 돌격병 [관통] · 새벽의 천사장 [방어무시]");
                Ok(G("A2-42").bleed == 1 && !T(G("A2-42").shred) && G("A2-17").bleed == 0, "[출혈 1]: 천벌의 집행자만(빛의 심문관은 그대로)");
                Ok(G("A2-43").purify && !T(G("A2-43").shred) && G("PN-A2-U2").ward == 1 && !T(G("PN-A2-U2").magic) && G("A2-33").ward == 1, "[정화] 순교자 · [가호 1] 성가대 · 솔란테의 방패");
                Ok(Card("A2-43").a == 10 && Card("A2-33").h == 9 && G("A2-21").ward == 0, "스탯 맞춤: 순교자 공 10 · 솔란테의 방패 체력 9 · 맹세의 수호자 그대로");
                { var it = Card("IA2-1"); Ok(it.name == "압수한 흑요검" && it.item.bleed == 1 && it.a == 1 && it.d == 0 && it.h == 1 && it.cls.Contains("기도"), "압수한 흑요검 1/0/1 [출혈 1] · 무장 · 기도"); }
                {
                    Func<string, int> cnt = k => AllCards.Count(x => x.group == "A2" && x.type == "unit" && !x.retired && x.gift != null &&
                        (k == "shred" ? T(x.gift.shred) : k == "magic" ? T(x.gift.magic) : x.gift.bleed != 0));
                    Ok(cnt("shred") == 1 && cnt("magic") == 1 && cnt("bleed") == 1, $"천족 유닛 공격 능력: 관통 {cnt("shred")} · 방어무시 {cnt("magic")} · 출혈 {cnt("bleed")}");
                }

                // ---------- v3.95 빛의 심판 (RS-A2-1) · 성흔 (PS-A2-1, 전 대신 속죄) ----------
                card("RS-A2-1", "빛의 심판", "atk", 2, "rare");
                card("PS-A2-1", "성흔", "def", 2, "rare");
                {
                    var r = Judge(new[] { "A2-33", "A2-01", "A2-29" }, new[] { "A2-41", "A2-05", "G2-30" });   // 아군 방 2 · 2 · 1 → 합 4 / 상대 체 1 · 2 · 10
                    Ok(J(r.ad) == "[0,0,1]", "심판: 아군 맨 앞 2기만 방어 0 (" + string.Join(",", r.ad) + ")");
                    Ok(JS(r.hp) == "[\"x\",\"x\",\"9\"]", "방어 합 4 → 맨 앞 체1 쓰러뜨리고 남은 3 → 체2 쓰러뜨리고 남은 1 → 다음 체10 −1 (" + string.Join(",", r.hp) + ")");
                }
                {
                    var r = Judge(new[] { "A2-33", "A2-01" }, new[] { "A2-41", "A2-05" }, null, new Action<UnitTurn>[] { t => t.shield = true });
                    Ok(JS(r.hp) == "[\"x\",\"1\"]", "심판: 맨 앞 [보호막]은 절반(2)만 막는다 → 남은 2로 체1 쓰러뜨리고 1이 다음으로(2026-12-01) (" + string.Join(",", r.hp) + ")");
                }
                {
                    var r = Judge(new[] { "A2-33", "A2-01" }, new[] { "G2-30" }, new Action<UnitTurn>[] { t => t.@lock = true });
                    Ok(J(r.ad) == "[0,0]" && r.hp[0] == "6", "심판: [저주 면역]은 내 마법을 막지 않는다 — 깎이고 셈에 든다 (2026-11-29) (" + string.Join(",", r.ad) + " / " + string.Join(",", r.hp) + ")");
                }
                // 2026-11-29 사용자: [저주 면역]은 상대가 거는 약화만 막는다 (addStat — 마법을 쓴 쪽 X.castBy로 가름)
                {
                    var P = new[] { Side(0, new[] { "A2-33" }), Side(1, new[] { "A2-33" }) }; PrepNc(P); var X = Ctx(P, 0, 1);
                    var a = P[0].field[0]; var b = P[1].field[0]; a.t.@lock = b.t.@lock = true; X.castBy = 0; Engine.AddStat(X, a, "d", -1); Engine.AddStat(X, b, "d", -1); X.castBy = null; Engine.AddStat(X, a, "d", -1);
                    Ok(J(new[] { a.t.d, b.t.d }) == "[1,2]", "[저주 면역]: 내 마법의 방어 −1은 받고, 상대 마법 · 마법 밖의 −1은 막는다 (" + a.t.d + "," + b.t.d + ")");
                }
                // 2026-11-29 사용자: 고정 · 버팀 방어는 깎이지 않지만 합에는 든다 (새벽빛 방패사자 고정 방 2 · 황혼 장벽의 맹세자 버팀 방 2)
                {
                    var r = Judge(new[] { "PN-A2-R", "PN-A2-E" }, new[] { "G2-30" });
                    Ok(J(r.ad) == "[2,2]" && r.hp[0] == "6", "심판: 고정 · 버팀 방어는 그대로 두고 합 4만큼 깎는다 (" + string.Join(",", r.ad) + " / " + string.Join(",", r.hp) + ")");
                }
                {
                    var r = Judge(new[] { "PN-A2-E", "A2-33" }, new[] { "G2-30" }, new Action<UnitTurn>[] { t => t.d = 4 });
                    Ok(J(r.ad) == "[2,0]" && r.hp[0] == "4", "심판: 버팀 방 4(버프) → 2까지만 깎이고 합은 4 + 2 (" + string.Join(",", r.ad) + " / " + string.Join(",", r.hp) + ")");
                }
                // 2026-11-22 대신 속죄 → 성흔: 맨 앞 2기 [가호 1] + 이번 턴 아군이 잃은 체력만큼 새벽빛
                {
                    var P = new[] { Side(0, new[] { "PS-A2-1", "A2-29", "A2-33", "A2-13" }), Side(1, new[] { "G2-30" }) }; PrepNc(P); P[0].light = 0; var X = Ctx(P, 1, 1);
                    var w0 = P[0].field.Skip(1).Take(3).Select(u => u.t.ward).ToList(); Engine.CastSpell(X, 0, P[0].field[0], 1); var w1 = P[0].field.Skip(1).Take(3).Select(u => u.t.ward).ToList();
                    var u3 = P[0].field[3]; int hp = Engine.HpLeft(u3); u3.t.wardUsed = true; Engine.Hurt(X, u3, 3, null); int a = P[0].light.Value; Engine.Hurt(X, u3, 99, null); int b = P[0].light.Value;
                    Ok(w1[0] - w0[0] == 1 && w1[1] - w0[1] == 1 && w1[2] - w0[2] == 0, "성흔: 맨 앞 2기에게만 [가호 1] (" + (w1[0] - w0[0]) + "," + (w1[1] - w0[1]) + "," + (w1[2] - w0[2]) + ")");
                    Ok(a == 3 && b - a == hp - 3, "성흔: 잃은 체력 3 → 새벽빛 3 · 넘친 피해는 남은 체력까지만 (" + a + "," + (b - a) + "," + hp + ")");
                }
                {
                    var P = new[] { Side(0, new[] { "A2-29" }), Side(1, new[] { "PS-A2-1", "A2-29" }) }; PrepNc(P); P[0].light = 0; P[1].light = 0; var X = Ctx(P, 0, 1);
                    Engine.CastSpell(X, 1, P[1].field[0], 1); P[0].field[0].t.wardUsed = true; Engine.Hurt(X, P[0].field[0], 4, null); int mine = P[0].light.Value;
                    var Y = Ctx(P, 0, 1); P[1].field[1].t.ward = 0; Engine.Hurt(Y, P[1].field[1], 2, null);
                    Ok(mine == 0 && P[1].light.Value == 0, "성흔: 상대가 쓴 성흔은 내 빛이 아니고, 이번 전투에만 (" + mine + "," + P[1].light + ")");
                }
            });
        }
    }
}
