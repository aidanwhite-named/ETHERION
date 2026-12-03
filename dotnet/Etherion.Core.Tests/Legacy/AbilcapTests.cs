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
    // tools/abilcap/test.js — v3.84 유닛 특수능력 상한 3개 · 같은 능력은 칸마다 따로 (js/cards.js ABIL_CAP · engine itemKept / abilPieces)
    public class AbilcapTests
    {
        static Abil Ab(string id, string item = null)
        {
            return Engine.AbilOf(D, new CardInst { id = id, item = item != null ? JsNullable<ItemInst>.Of(new ItemInst { id = item, coins = new List<CoinState>() }) : JsNullable<ItemInst>.Null });
        }

        static (List<string> own, List<string> keep, List<string> cut) Slots(string id, string item)
        {
            // 칸의 순서 · 자름은 내보낸 slotKeys가 정한다. 화면 글(raw)은 옛 글 읽기 셈(OldTextRules — 시험에만 남음)으로 열쇠마다 붙여 JS 시험과 같은 글로 견준다
            var c = D.CARDS[id]; var im = item != null ? D.CARDS[item].item : null;
            var s = CardFns.UnitAbilSlots(D, c, im);
            var ownRaw = Etherion.Core.Tests.Basics.OldTextRules.AbilSlots(D, AbSrc.Of(c.gift)).ToDictionary(x => x.k, x => x.raw);
            var itemRaw = Etherion.Core.Tests.Basics.OldTextRules.AbilSlots(D, AbSrc.Of(im)).ToDictionary(x => x.k, x => x.raw);
            return (s.own.Select(x => ownRaw[x.k]).ToList(), s.keep.Select(x => itemRaw[x.k]).ToList(), s.cut.Select(x => itemRaw[x.k]).ToList());
        }

        static string J(IEnumerable<string> l) { return string.Join(",", l); }

        static string JsonInts(List<int> l) { return "[" + string.Join(",", l) + "]"; }

        static List<(string text, string cls)> Floats(CombatCtx X, int uid)
        {
            return X.rec.SelectMany(r => r.floats).Concat(X.floats).Where(f => f.target == uid).Select(f => (f.text, f.cls)).ToList();
        }

        [Fact]
        public void Run_AbilCap()
        {
            LegacyKit.Run("abilcap", () =>
            {
                // v3.93 이사크가 [사격 2] 하나가 되어, 능력 3개 유닛은 옛 이사크 능력으로 만든 시험용 카드로 본다
                UseData(DataWith("cards/A3.json", o =>
                {
                    var t = (JObject)o["SP-A3"].DeepClone();
                    t["id"] = "T-3AB"; t["active"] = false;
                    t["gift"] = new JObject { ["throw"] = 1, ["every"] = 1, ["ranged"] = 1, ["magic"] = 2, ["slotKeys"] = new JArray("magic", "throw", "ranged") };   // slotKeys = JS abilSlotsOf 순서([방어무시] [사격 1] [원거리])
                    o["T-3AB"] = t;
                }, 1));

                // 1. 칸 세기
                Ok(D.T.ABIL_CAP == 3, "상한 3");
                { var s = Slots("T-3AB", "SR-G1"); Ok(s.own.Count == 3 && s.keep.Count == 0 && J(s.cut) == "[포식],[관통]", "능력 3칸 유닛 + 아이템 → 아이템 능력 모두 잘림 " + Show(s)); }
                { Abil a0 = Ab("T-3AB"), a1 = Ab("T-3AB", "SR-G1"); Ok(!a1.devour && !a1.shred && a1.snipe == a0.snipe && a1.magic, "3칸 유닛: 능력은 그대로(포식 · 관통 없음)"); }
                { var s = Slots("PN-G2-E", "SR-G2"); Ok(J(s.keep) == "[뿌리 흡수]" && J(s.cut) == "[가시 2]", "2칸 유닛 + 2칸 아이템 → 앞 능력만 " + Show(s)); }
                { var a = Ab("PN-G2-E", "SR-G2"); Ok(a.drain && a.thorns == 2, "이끼뿔 사슴: 뿌리 흡수 붙음 · 가시는 자기 2만 (" + a.thorns + ")"); }
                { var s = Slots("G2-04", "IG2-1"); Ok(J(s.own) == "[가시 1]" && J(s.keep) == "[가시 1]", "같은 능력도 두 칸 " + Show(s)); }
                { var s = Slots("G2-01", "SR-G2"); Ok(s.keep.Count == 2 && s.cut.Count == 0, "능력 없는 유닛은 아이템 2칸 모두"); }
                { var s = Slots("PN-G2-U2", "IG2-1"); Ok(J(s.own) == "[가시 1]" && s.keep.Count == 1, "표시(고정 · 버팀)는 칸으로 세지 않음 " + Show(s)); }
                // 투척도 칸 안에서만
                {
                    var it = AllCards.FirstOrDefault(x => x.type == "item" && x.item.@throw != 0 && x.item.every == 0);
                    if (it != null)
                    {
                        var s = Slots("T-3AB", it.id);
                        var kept = Engine.ItemKept(D, new CardInst { id = "T-3AB", item = JsNullable<ItemInst>.Of(new ItemInst { id = it.id }) });
                        Ok(s.cut.Any(r => new Regex("투척").IsMatch(r)) && !JsV.Truthy(kept["throw"]), "3칸 유닛에게 [투척] 아이템 → 투척 잘림 (" + it.id + ")");
                    }
                }

                // 2. 가시 [1][1]: 피해 1이 두 번
                {
                    var P = new[] { Side(0, new[] { "G2-01" }), Side(1, new object[] { With("G2-04", "IG2-1") }) }; Prep(P);
                    var d = P[1].field[0]; var a = P[0].field[0];
                    Ok(d.t.thorns == 2 && JsonInts(Engine.FitPieces(d.t.thornsP, d.t.thorns)) == "[1,1]", "가시 칸 [1,1] (합 2)");
                    var X = Ctx(P, 0, 1); a.t.h = 30; a.t.d = 0; a.t.noCoin = true; d.t.noCoin = true; d.t.h = 30; d.t.d = 0; d.t.ward = 0;
                    int h0 = a.t.dmg; Engine.AttackOne(X, a);
                    var th = X.rec.SelectMany(r => r.floats).Where(f => f.target == a.uid && f.text.StartsWith("가시")).ToList();
                    Ok(th.Count == 2 && th.All(f => f.text.EndsWith("−1")), "가시 피해 숫자가 두 번 −1 " + JsonStrs(th.Select(f => f.text)));
                    var fr = X.rec.Select(r => r.floats.Count(f => f.target == a.uid && f.text.StartsWith("가시"))).ToList();
                    Ok(fr.Count(x => x != 0) == 2, "가시 두 번은 다른 수(차례로 보임) " + JsonInts(fr));
                }
                // 가시 한 칸이면 예전과 같은 한 번
                {
                    var P = new[] { Side(0, new[] { "G2-01" }), Side(1, new[] { "G2-01" }) }; P[1].field[0].item = JsNullable<ItemInst>.Of(new ItemInst { id = "IG2-4", coins = new List<CoinState>() }); Prep(P);
                    var d = P[1].field[0]; var a = P[0].field[0]; var X = Ctx(P, 0, 1); a.t.h = 30; d.t.h = 30; a.t.noCoin = d.t.noCoin = true; d.t.ward = 0; d.t.d = 0; a.t.a = System.Math.Max(1, a.t.a);   // 2026-11-24 가시는 체력이 깎일 때만
                    Engine.AttackOne(X, a); var th = X.rec.SelectMany(r => r.floats).Where(f => f.target == a.uid && f.text.StartsWith("가시")).ToList();
                    Ok(th.Count == 1 && th[0].text.EndsWith("−2"), "[가시 2] 한 칸은 한 번 −2 " + JsonStrs(th.Select(f => f.text)));
                }

                // 3. 가호 [1][1]: 첫 피해를 1 줄이고 곧바로 또 1
                {
                    var wu = AllCards.First(c => c.type == "unit" && c.gift != null && CardFns.AbilSlotsOf(D, AbSrc.Of(c.gift)).Count == 1 && c.gift.ward == 1).id;
                    var P = new[] { Side(0, new[] { "G2-01" }), Side(1, new object[] { With(wu, "S2-1") }) }; Prep(P);
                    var u = P[1].field[0]; u.t.h = 30;
                    Ok(u.t.ward == 2 && JsonInts(Engine.FitPieces(u.t.wardP, u.t.ward)) == "[1,1]", "가호 칸 [1,1] (" + wu + ")");
                    var X = Ctx(P, 0, 1); int got = Engine.Hurt(X, u, 5, null);
                    var fl = Floats(X, u.uid).Select(f => f.text).ToList();
                    Ok(got == 3 && u.t.dmg == 3, "피해 5 − 가호 1 − 가호 1 = 3 (" + got + ")");
                    Ok(fl.Count(x => x == "가호 −1") == 2 && X.rec.Count >= 2, "\"가호 −1\"이 두 번, 수마다 " + JsonStrs(fl));
                    int got2 = Engine.Hurt(X, u, 2, null); Ok(got2 == 2, "가호는 첫 피해에만 (" + got2 + ")");
                }
                {
                    var P = new[] { Side(0, new[] { "G2-01" }), Side(1, new object[] { With("G2-01", "S2-1") }) }; Prep(P); var u = P[1].field[0]; u.t.h = 30;
                    var X = Ctx(P, 0, 1); Engine.Hurt(X, u, 1, null); Ok(X.rec.Count == 0 && X.floats.Any(f => f.text == "가호"), "가호 한 칸은 예전과 같음");
                }

                // 4. 사격 [1][1]: 두 발, 첫 발에 쓰러지면 다음 유닛
                {
                    var P = new[] { Side(0, new object[] { With("EP-A3-1", "IA3-1") }), Side(1, new[] { "G2-01", "G2-01" }) }; Prep(P);
                    var s = P[0].field[0]; var f1 = P[1].field[0]; var f2 = P[1].field[1];
                    Ok(Engine.AbilOf(D, s).snipe == 2 && JsonInts(Engine.AbilPieces(D, s, "snipe", null)) == "[1,1]", "사격 칸 [1,1]");
                    f1.t.dmg = f1.t.h - 1; f2.t.dmg = f2.t.h - 2;   // 앞 유닛 남은 체력 1 · 뒤 유닛 2
                    var X = Ctx(P, 0, 1); Engine.SnipeOne(X, s);
                    Ok(!f1.t.alive && f2.t.dmg == f2.t.h - 1, "첫 발이 남은 체력 1을 쓰러뜨리고 둘째 발은 다음 유닛 (" + (f1.t.alive ? "true" : "false") + ", 남은 " + (f2.t.h - f2.t.dmg) + ")");
                    int shots = X.rec.Count(r => (r.fx.sn ?? 0) != 0 && r.fx.hit != true); Ok(shots == 2, "쏘는 연출 두 번 (" + shots + ")");
                }
                {
                    var P = new[] { Side(0, new[] { "EP-A3-3" }), Side(1, new[] { "G2-01", "G2-01" }) }; Prep(P); var s = P[0].field[0];
                    var X = Ctx(P, 0, 1); Engine.SnipeOne(X, s); Ok(X.rec.Count(r => (r.fx.sn ?? 0) != 0 && r.fx.hit != true) == 1, "[사격 2] 한 칸은 한 발");
                }
            });
        }

        static string Show((List<string> own, List<string> keep, List<string> cut) s)
        {
            return "{\"own\":" + JsonStrs(s.own) + ",\"keep\":" + JsonStrs(s.keep) + ",\"cut\":" + JsonStrs(s.cut) + "}";
        }

        static string JsonStrs(IEnumerable<string> l) { return "[" + string.Join(",", l.Select(x => "\"" + x + "\"")) + "]"; }
    }
}
