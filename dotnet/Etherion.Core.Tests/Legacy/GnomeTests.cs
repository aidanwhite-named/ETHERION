using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/gnome/test.js — v3.72 번개 노움 시험. 대표 능력 [증폭]: 공격 · 공용 · 방어 마법 피해에 붙고 핸드 마법엔 안 붙는다 · 노움에 [방어무시]가 남지 않았다(엘프 것).
    public class GnomeTests
    {
        static object[] Cat(object[] a, params object[] b) { return a.Concat(b).ToArray(); }

        // 내 전장 [ally..., 마법], 상대 전장 foe — 마법을 한 번 쓰고 상대가 잃은 체력 합
        static int Lost(string spell, object[] ally, object[] foe, int seed = 7)
        {
            var sp = Mk(spell); var P = new[] { FSide(0, Cat(ally, sp)), FSide(1, foe) };
            var X = Ctx(P, 0, 2, seed);
            int before = P[1].field.Where(u => u != null && Engine.IsUnit(D, u)).Sum(u => Engine.HpLeft(u));
            Engine.CastSpell(X, 0, sp, ally.Length + 1); Engine.ResetRng(X);
            int after = P[1].field.Where(u => u != null && Engine.IsUnit(D, u)).Sum(u => Math.Max(0, Engine.HpLeft(u)));
            return before - after;
        }

        static object[] A(params object[] a) { return a; }

        static object[] Foe(params string[] ids) { return ids.Cast<object>().ToArray(); }

        static JsNullable<OrderedMap<string, JsNumBool>> Gx(string k, double v) { var m = new OrderedMap<string, JsNumBool>(); m[k] = JsNumBool.FromNumber(v); return JsNullable<OrderedMap<string, JsNumBool>>.Of(m); }

        [Fact]
        public void Run_Gnome()
        {
            LegacyKit.Run("gnome", () =>
            {
                // 카드
                {
                    // JS 원문은 c.g === "B3"(카드에 g 열쇠가 없어 늘 빈 목록)이었다 — 뜻대로 깃발(group) B3로 건다
                    var B3 = D.CARD_LIST.Where(c => c.group == "B3" && (c.type == "unit" || c.type == "item")).ToList();
                    var left = B3.Where(c => (c.gift != null && T(c.gift.magic)) || (c.item != null && T(c.item.magic))).Select(c => c.id).ToList();
                    Ok(left.Count == 0, "노움 유닛 · 아이템에 [방어무시]가 없다: " + string.Join(",", left));
                    Ok(Engine.AbilRaw(D, Mk("PN-B3-U1")).amp == 1 && Engine.AbilRaw(D, Mk("SP-B3")).amp == 2 && Engine.AbilRaw(D, Mk("EP-B3-2")).chain, "증폭으로 바뀐 유닛");
                    Ok(Grade("B3-04") == "common" && Grade("B3-33") == "common" && Card("B3-33").a == 8, "스탯으로 돌린 유닛은 일반");
                    Ok(new Regex("공용").IsMatch(D.KW.ITEM_KW["증폭"]) && new Regex("상대 유닛에게 주는 피해").IsMatch(Card("B3-29").gift.evText), "증폭 글");
                }
                // 규칙: 증폭 1 유닛이 있으면 맞는 유닛마다 +1 (같은 씨앗끼리 견줌)
                {
                    Func<object[]> foe = () => Foe("B3-23", "B3-23", "B3-23");   // 3/0/8 셋
                    Func<string, int> d = id => Lost(id, A("B3-29"), foe()) - Lost(id, A("B3-02"), foe());
                    Ok(Card("SB3-01").type == "atk" && d("SB3-01") == 2, "공격 마법(정전기, 적 유닛 2) +1 × 2: " + d("SB3-01"));
                    Ok(Card("SB3-06").type == "any" && d("SB3-06") == 3, "공용 마법(뇌운 소환, 전체) +1 × 3: " + d("SB3-06"));
                    Ok(Card("SB3-04").type == "def" && d("SB3-04") == 2, "방어 마법(전격 장막, 적 유닛 2) +1 × 2: " + d("SB3-04"));
                    Ok(Engine.AmpKind(Card("HB3-1")) == false, "핸드 마법은 증폭 없음");
                    Ok(Lost("SB3-06", A("B3-29", "B3-34"), foe()) - Lost("SB3-06", A("B3-02", "B3-02"), foe()) == 9, "증폭 1 + 2 = 맞는 유닛마다 +3");
                }
                // v3.95 증폭 회로(PS-B3-1): 아군 맨 앞 2기에게 이번 턴 [증폭 1] — 뒤에 쓰는 내 마법 피해가 맞는 유닛마다 +2
                {
                    var c = Card("PS-B3-1");
                    Ok(c.name == "증폭 회로" && c.name.Length <= 6 && c.lv == 2 && Grade("PS-B3-1") == "rare", "이름 · L2 · 레어: " + c.name + " L" + c.lv + " " + Grade("PS-B3-1"));
                    // JS 원문의 짧은 문구 칸은 `typeof SPELL_BRIEF === "undefined" ||` 뒤에 있어 이 시험 틀(view.js 없음)에서는 늘 참이었고,
                    // 거기 적힌 옛 글("{아군 앞2} …")은 지금 데이터(SPELL_BRIEF)와 다르다 — 지금 데이터의 짧은 문구가 [증폭 1]을 말하는지로 건다
                    Ok(new Regex("\\[증폭 1\\]").IsMatch(c.text) && D.KW.SPELL_BRIEF["PS-B3-1"].Contains("[증폭 1]"), "글 · 짧은 문구");
                    Func<string, object[], bool, (int lost, List<CardInst> a)> two = (first, ally, strip) =>
                    {
                        var a = ally.Select(x => Mk((string)x)).ToList(); var s1 = Mk(first); var s2 = Mk("SB3-06");
                        var foe = new List<CardInst> { Mk("B3-23"), Mk("B3-23"), Mk("B3-23") };
                        var P = new[] { FSide(0, a.Cast<object>().Concat(new object[] { s1, s2 }).ToArray()), FSide(1, foe.Cast<object>().ToArray()) };
                        var X = Ctx(P, 0, 2, 7);
                        Func<int> hp = () => foe.Sum(u => Math.Max(0, Engine.HpLeft(u))); int b = hp();
                        Engine.CastSpell(X, 0, s1, a.Count + 1); if (strip) a.ForEach(u => { u.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Null; }); Engine.CastSpell(X, 0, s2, a.Count + 2); Engine.ResetRng(X);
                        return (b - hp(), a);
                    };
                    var on = two("PS-B3-1", A("B3-02", "B3-02", "B3-02"), false); var off = two("PS-B3-1", A("B3-02", "B3-02", "B3-02"), true);   // 같은 씨앗, 증폭만 지움
                    Ok(Engine.AbilOf(D, on.a[0]).amp == 1 && Engine.AbilOf(D, on.a[1]).amp == 1 && Engine.AbilOf(D, on.a[2]).amp == 0, "맨 앞 2기만 증폭 1");
                    Ok(on.lost - off.lost == 6, "뒤에 쓴 뇌운 소환(전체 3기) +2 × 3: " + (on.lost - off.lost));
                    Ok(Engine.GrantLabel(c.ops[0]) == "증폭 1", "떠오르는 글: " + Engine.GrantLabel(c.ops[0]));
                    Engine.ResetTurn(D, on.a[0], false, null); Ok(Engine.AbilOf(D, on.a[0]).amp == 0, "턴이 바뀌면 사라진다");
                    var u = Mk("B3-29"); u.t.gx = Gx("amp", 1); Ok(Engine.AbilOf(D, u).amp == 2, "타고난 증폭 1과 더해진다");
                    u.t.off = JsNullable<List<string>>.Of(new List<string> { "증폭" }); Ok(Engine.AbilOf(D, u).amp == 0, "능력 끄기에 함께 꺼진다");
                }
                // 2026-11-22(사용자) 증폭 몫은 물리: 방어를 이번 턴 먼저 깎고, 넘긴 만큼만 체력에. 기본 피해는 그대로 방어 무시
                {
                    Func<object[]> foe = () => Foe("A1-43", "A1-43", "A1-43");   // 0/2/13 셋
                    int d1 = Lost("SB3-06", A("B3-29"), foe()) - Lost("SB3-06", A("B3-02"), foe());
                    Ok(d1 == 0, "증폭 1은 방어 2에 다 들어감(체력 그대로): " + d1);
                    int d3 = Lost("SB3-06", A("B3-29", "B3-34"), foe()) - Lost("SB3-06", A("B3-02", "B3-02"), foe());
                    Ok(d3 == 3, "증폭 3 − 방어 2 = 맞는 유닛마다 +1: " + d3);
                    int bs = Lost("SB3-06", A("B3-02"), foe()) - Lost("SB3-06", A("B3-02"), A(Mk("B3-23"), Mk("B3-23"), Mk("B3-23")));
                    Ok(bs == 0, "기본 피해는 여전히 방어 무시: " + bs);
                    Func<object[], List<CardInst>, List<CardInst>> cast = (ally, F) =>
                    {
                        var sp = Mk("SB3-06"); var P = new[] { FSide(0, Cat(ally, sp)), FSide(1, F.Cast<object>().ToArray()) };
                        var X = Ctx(P, 0, 2, 7); Engine.CastSpell(X, 0, sp, ally.Length + 1); Engine.ResetRng(X); return F;
                    };
                    var F2 = cast(A("B3-29"), foe().Select(x => Mk((string)x)).ToList());
                    Ok(F2.All(u => u.t.d == 1), "증폭 1만큼 방어 2 → 1: " + string.Join(",", F2.Select(u => u.t.d)));
                    Engine.ResetTurn(D, F2[0], false, null); Ok(F2[0].t.d == 2, "턴이 바뀌면 방어가 돌아온다: " + F2[0].t.d);
                    var L = foe().Select(x => Mk((string)x, u => { })).ToList(); foreach (var u in L) u.t.@lock = true;
                    int hp0 = L.Sum(u => Engine.HpLeft(u));
                    cast(A("B3-29", "B3-34"), L);
                    Ok(L.All(u => u.t.d == 2), "[저주 면역]은 방어가 안 깎인다: " + string.Join(",", L.Select(u => u.t.d)));
                    Ok(hp0 - L.Sum(u => Engine.HpLeft(u)) == Lost("SB3-06", A("B3-02", "B3-02"), foe()) + 3, "그래도 넘긴 몫(3 − 2)은 들어간다");
                    var ph = Mk("A1-43"); ph.t.d = 2; var Xe = Ctx(new[] { FSide(0), FSide(1) }, 0, 1, 7);
                    Ok(Engine.SpellDmg(Xe, ph, 3, 3, true) == 4 && ph.t.d == 0, "물리 마법: (3 + 3) − 2 = 4, 방어는 0으로");
                }
            });
        }
    }
}
