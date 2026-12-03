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
    // tools/newabil/test.js — v3.74 새 능력: [재생 N] · [방패 반격] · [수호] · [정화] · [굳건] · [요격 → 2026-11-22 전도] · [감전] (js/newabil.js, engine "v3.74 새 능력")
    public class NewabilTests
    {
        static Player S(int idx, params object[] ids) { return Side(idx, ids, 40); }
        static CombatCtx XX(Player[] P, int ai) { Prep(P); return Ctx(P, ai, 1); }
        static Abil Ab(string id) { return Engine.AbilOf(D, new CardInst { id = id, item = JsNullable<ItemInst>.Null, t = null }); }
        static bool Has(string re, string s) { return Regex.IsMatch(s, re); }
        static JsNullable<OrderedMap<string, JsNumBool>> Gx(string k, JsNumBool v) { var m = new OrderedMap<string, JsNumBool>(); m[k] = v; return JsNullable<OrderedMap<string, JsNumBool>>.Of(m); }
        static string Kw(string raw)   // itemKwDesc(raw)의 글(ITEM_KW 열쇠를 이름 앞부분으로 찾아 {n}을 채운다 — js/cards.js 408)
        {
            var name = Regex.Replace(raw, "[\\[\\]]", "").Trim();
            foreach (var kv in D.KW.ITEM_KW)
                if (name == kv.Key || name.StartsWith(kv.Key + " ", StringComparison.Ordinal) || name.StartsWith(kv.Key + ":", StringComparison.Ordinal))
                {
                    var m = Regex.Match(name.Substring(kv.Key.Length), "\\d+");
                    return kv.Value.Replace("{n}", m.Success ? m.Value : "");
                }
            return "";
        }

        [Fact]
        public void Run_Newabil()
        {
            LegacyKit.Run("newabil", () =>
            {
                // 카드 데이터
                Ok(Ab("EP-G2-1").regen == 1 && Ab("EP-G2-1").ward == 0, "엉겅퀴 트렌트 [재생 1] (가호 뺌)");
                Ok(Card("IG2-3").item.regen == 1 && Card("IG2-3").item.ward == 0, "이끼 부적 [재생 1]");
                Ok(Ab("B2-05").bash && Ab("B2-05").thorns == 0, "두르크하임 견습공 [방패 반격] (가시 뺌)");
                Ok(Ab("EP-B2-1").thorns == 1 && Ab("EP-B2-1").taunt && Ab("EP-B2-1").ward == 0, "리벳 가시 골렘 [가시 1] [수호]");
                Ok(Ab("B2-15").firm && !Ab("B2-15").shred, "강철 대장장이 [굳건] (관통 뺌)"); Ok(Ab("B2-42").shred && !Ab("B2-42").firm, "과열 압착기는 [관통] 그대로");
                Ok(Ab("A2-13").purify && Ab("A2-13").thorns == 0, "성광 기사 [정화] (가시 뺌)");
                Ok(Ab("EP-B3-1").conduct && /* intercept: Abil에 그 열쇠가 없다(걷어낸 능력 — 늘 거짓) */ Ab("EP-B3-1").snipe == 0 && Ab("EP-B3-1").amp == 1, "볼타리움 방전수 [전도] [증폭 1] (사격 뺌, 요격 → 전도)");
                Ok(Ab("EP-B3-3").conduct && Card("IB3-3").item.conduct && Card("IR-B3").item.conduct, "피뢰탑 · 피뢰 지팡이 · 구리 피뢰봉 [전도]");
                Ok(Card("PI-B3").item.shock == 1 && !Card("PI-B3").item.Has("farmor"), "즈라크의 번개 병 [감전 1] (화염 갑주 뺌)");
                Ok(Has("\\[재생 2\\]", Card("NG2-3").text), "트롤의 재생 = 맨 앞 2기 [재생 2] (v3.94)");
                // itemKwDesc(k).length > 8 && itemKwCard(k) — 뜻 글(ITEM_KW)이 있고 8자를 넘는다(itemKwCard는 그 글로 만든 짝이라 늘 참)
                foreach (var k in new[] { "[재생 1]", "[방패 반격]", "[수호]", "[정화]", "[굳건]", "[전도]", "[감전 1]" }) Ok(Kw(k).Length > 8, k + " 뜻 글");
                Ok(CardFns.ItemAbilities(D, AbSrc.Of(Card("IR-B2").item)).Contains("[굳건]"), "아다만트 장갑판 칩 [굳건]");

                // [재생]: 맞붙음 시작마다 체력 · 깎인 방어
                {
                    var P = new[] { S(0, "G2-01"), S(1, "EP-G2-1", "G2-01") }; var X = XX(P, 0); var t = P[1].field[0];
                    t.t.dmg = 3; t.t.d = 0; Engine.NwRegenTick(X);
                    Ok(t.t.dmg == 2 && t.t.d == 1, "[재생 1] 체력 +1 · 방어 0 → 1 (" + t.t.dmg + "/" + t.t.d + ")");
                    Engine.NwRegenTick(X); Ok(t.t.dmg == 1 && t.t.d == 1, "방어는 카드 값(1)까지만 (" + t.t.d + ")");
                    t.t.keep = new Keep { scorch = 2, scorchT = JsNullable<int>.Of(1) }; Engine.NwRegenTick(X); Ok(t.t.dmg == 1, "화상이 붙으면 재생 멈춤");
                    t.t.keep = new Keep { ember = JsNullable<int>.Of(0) }; Engine.NwRegenTick(X); Ok(t.t.dmg == 1, "불씨가 붙으면 재생 멈춤");
                    t.t.keep = new Keep(); t.t.dmg = 0; Engine.NwRegenTick(X); Ok(t.t.dmg == 0, "다치지 않았으면 그대로");
                }
                // 전투에서: 방어 턴 트롤 맨 앞이 여러 번 맞으며 재생
                {
                    var P = new[] { S(0, "B2-07", "B2-07", "B2-07"), S(1, "EP-G2-1") }; Prep(P);
                    var X = Ctx(P, 0, 1, 7); Engine.RunCombatCore(X);   // 코인 운에 달린 장면: JS는 판 난수 열이 정해진 채 돌았고, 여기는 고정 시드 7(이 폴더의 기본)
                    Ok(X.rec.Any(r => r.logs.Any(l => Has("\\[재생 1\\]", l.text)) || r.floats.Any(f => Has("\\[재생 1\\]", f.text))), "전투 기록에 [재생]");
                }
                // 2026-11-22 [재생]: 마법으로 체력이 깎인 유닛은 그 마법 바로 다음 맞붙음의 재생을 한 번 쉰다
                {
                    var P = new[] { S(0, "MC-11", "G2-01"), S(1, "EP-G2-1", "G2-01") }; var X = XX(P, 0); var t = P[1].field[0]; var v = P[1].field[1];   // 상대 마법 침묵: 맨 앞 2기 피해 3
                    foreach (var u in new[] { t, v }) { u.t.h = 20; u.t.ward = 0; u.t.shield = false; }
                    Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(t.t.dmg == 3 && t.t.regenHold == true, "상대 마법에 체력이 깎이면 재생 쉼 표시 (" + t.t.dmg + ")");
                    Engine.NwRegenTick(X); Ok(t.t.dmg == 3 && t.t.regenHold == null && v.t.regenHold == null, "마법 바로 다음 맞붙음: 재생하지 않고 표시는 꺼짐 (" + t.t.dmg + ")");
                    Engine.NwRegenTick(X); Ok(t.t.dmg == 2, "그다음 맞붙음부터는 재생 (" + t.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "SG2-08", "EP-G2-1"), S(1, "G2-01") }; var X = XX(P, 0); var t = P[0].field[1]; var f = P[1].field[0];   // 내 마법 고목 내려찍기: 체력 절반
                    t.t.h = 10; f.t.h = 30; f.t.d = 1; f.t.ward = 0; f.t.shield = false;
                    Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(t.t.dmg == 5 && t.t.regenHold == true, "고목 내려찍기로 낸 체력도 재생 쉼 (" + t.t.dmg + ")");
                    Engine.NwRegenTick(X); Ok(t.t.dmg == 5, "내려찍기 바로 다음 맞붙음: 재생 없음 (" + t.t.dmg + ")");
                    Engine.NwRegenTick(X); Ok(t.t.dmg == 4, "그다음 맞붙음: 재생 (" + t.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "SG2-02", "EP-G2-1"), S(1, "G2-01") }; var X = XX(P, 0); var t = P[0].field[1];   // 체력을 깎지 않는 마법(새순 갑옷)
                    t.t.h = 20; t.t.dmg = 3; Engine.CastSpell(X, 0, P[0].field[0], 1);
                    Ok(t.t.regenHold != true, "체력을 깎지 않는 마법은 재생을 막지 않는다");
                    Engine.NwRegenTick(X); Ok(t.t.dmg < 3, "마법 전에 받은 피해는 바로 재생 (" + t.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "MC-11", "B2-07", "B2-07", "B2-07"), S(1, "EP-G2-1") }; Prep(P);   // 전투: 침묵 → 첫 맞붙음은 쉼 → 둘째부터 재생
                    P[1].field[0].t.h = 40; foreach (var u in P[0].field.Skip(1)) if (u != null) u.t.h = 40;
                    var X = Ctx(P, 0, 1); Engine.RunCombatCore(X);
                    var logs = X.rec.SelectMany(r => r.logs.Select(l => l.text)).ToList(); int i = logs.FindIndex(l => Has("직후라 이번 맞붙음은 쉰다", l)), j = logs.FindIndex(l => Has("^\\[재생 1\\]", l));
                    Ok(i >= 0 && j > i && logs.Count(l => Has("직후라 이번 맞붙음은 쉰다", l)) == 1, "전투: 마법 직후 첫 맞붙음만 쉬고 그 뒤 재생 (" + i + " · " + j + ")");
                }
                // [방패 반격]: 반격 피해 + 방어
                {
                    var P = new[] { S(0, "G2-01"), S(1, "B2-05") }; var X = XX(P, 0); var a = P[0].field[0]; var d = P[1].field[0];
                    a.t.h = 30; a.t.d = 0; a.t.noCoin = true; d.t.noCoin = true; d.t.h = 30; d.t.a = 1; d.t.d = 3; Engine.AttackOne(X, a);
                    Ok(a.t.dmg == 1 + 3, "[방패 반격] 공 1 + 방 3 = 반격 4 (" + a.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "G2-01"), S(1, "B2-05") }; var X = XX(P, 1); var a = P[1].field[0]; var d = P[0].field[0];
                    a.t.a = 1; a.t.d = 3; a.t.noCoin = true; d.t.noCoin = true; d.t.h = 30; d.t.d = 0; d.t.a = 0; Engine.AttackOne(X, a); Ok(d.t.dmg == 1, "공격할 때는 방어를 더하지 않음 (" + d.t.dmg + ")");
                }
                // [수호]: 맨 앞이 아니어도 먼저 맞는다
                {
                    var P = new[] { S(0, "G2-01"), S(1, "G2-01", "EP-B2-1") }; Prep(P);
                    Ok(Engine.QueueOf(D, P[1])[0] == P[1].field[1], "[수호] 유닛이 대기열 맨 앞");
                }
                // 2026-11-22 [요격]을 걷어냄: 원거리는 누구에게도 반격받지 않는다
                {
                    var P = new[] { S(0, "G2-01"), S(1, "EP-B3-1") }; var X = XX(P, 0); var a = P[0].field[0]; var d = P[1].field[0];
                    a.t.gx = Gx("ranged", JsNumBool.FromBool(true)); a.t.h = 30; a.t.d = 0; d.t.h = 30; Engine.AttackOne(X, a); Ok(a.t.dmg == 0, "원거리는 옛 요격 유닛에게도 반격받지 않음 (" + a.t.dmg + ")");
                }
                // [전도]: 이번 턴 내 마법에 맞은 상대와 맞붙으면 피해 +2 (공격 · 반격)
                {
                    var P = new[] { S(0, "EP-B3-1"), S(1, "G2-01") }; var X = XX(P, 0); var a = P[0].field[0]; var d = P[1].field[0];
                    a.t.a = 3; a.t.noCoin = true; d.t.noCoin = true; d.t.d = 0; d.t.h = 30; d.t.a = 0;
                    Engine.AttackOne(X, a); Ok(d.t.dmg == 3, "[전도] 마법에 안 맞은 상대에게는 그대로 3 (" + d.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "EP-B3-1"), S(1, "G2-01") }; var X = XX(P, 0); var a = P[0].field[0]; var d = P[1].field[0];
                    a.t.a = 3; a.t.noCoin = true; d.t.noCoin = true; d.t.d = 0; d.t.h = 30; d.t.a = 0;
                    X.castBy = 0; Engine.Hurt(X, d, 1, "마법"); X.castBy = null; Ok(d.t.zap == true, "내 마법이 상대를 맞히면 표시");
                    Engine.AttackOne(X, a); Ok(d.t.dmg == 1 + 3 + 2, "[전도] 마법에 맞은 상대에게 3 + 2 (" + d.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "G2-01"), S(1, "EP-B3-1") }; var X = XX(P, 0); var a = P[0].field[0]; var d = P[1].field[0];
                    a.t.a = 0; a.t.d = 0; a.t.h = 30; a.t.noCoin = true; d.t.noCoin = true; d.t.h = 30; d.t.a = 2;
                    X.castBy = 1; Engine.Hurt(X, a, 1, "마법"); X.castBy = null;
                    Engine.AttackOne(X, a); Ok(a.t.dmg == 1 + 2 + 2, "[전도] 반격에도 +2 (" + a.t.dmg + ")");
                }
                {
                    var P = new[] { S(0, "G2-01"), S(1, "G2-01") }; var X = XX(P, 0); var d = P[1].field[0];
                    X.castBy = 1; Engine.Hurt(X, d, 1, "마법"); X.castBy = null; Ok(d.t.zap != true, "내 마법이 내 유닛을 쳐도 표시 없음");
                }
                // [감전 N]: 맞붙어 공격한 상대는 다음 턴 공격 −N, 그 턴이 끝나면 사라짐
                {
                    var P = new[] { S(0, "G2-01"), S(1, With("G2-01", "PI-B3")) }; var X = XX(P, 0); var a = P[0].field[0]; var d = P[1].field[0];
                    a.t.a = 1; a.t.noCoin = true; d.t.noCoin = true; d.t.h = 30; d.t.d = 0;
                    int a0 = a.t.a; Engine.AttackOne(X, a);
                    Ok(a.t.keep.shock != null && a.t.keep.shock.n == 1 && a.t.keep.shock.turn == X.turn + 1 && a.t.a == a0, "[감전 1] 이번 턴 공격은 그대로, 다음 턴 −1을 남김");
                    Engine.KzShockEnd(X); Ok(a.t.keep.shock != null, "이번 전투가 끝나도 다음 턴 몫은 남음");
                    int bse = Engine.BaseStats(D, a, true, null).a; Engine.ResetTurn(D, a, false, null); Ok(a.t.a == Math.Max(0, bse - 1), "다음 턴 resetTurn이 공격 −1 (" + bse + " → " + a.t.a + ")");
                    var X2 = Ctx(P, 1, X.turn + 1); Engine.KzShockEnd(X2); Ok(a.t.keep.shock == null, "그 턴 전투가 끝나면 사라짐");
                }
                // [정화]: v3.90 자기만 씻는다(양옆은 그대로) · 출혈은 막지 않음 — 대신 천족 유닛 전체가 빛의 몸(출혈 −1)
                {
                    var P = new[] { S(0, "G2-01", "A2-13", "G2-01", "G2-01"), S(1, "G2-01") }; var X = XX(P, 1); var f = P[0].field;
                    f[0].t.keep = new Keep { scorch = 3, scorchT = JsNullable<int>.Of(0) }; f[1].t.keep = new Keep { scorch = 2, scorchT = JsNullable<int>.Of(0), ember = JsNullable<int>.Of(0), brand = true }; f[2].t.keep = new Keep { ember = JsNullable<int>.Of(0), brand = true };
                    Engine.NwPurify(X);
                    Ok(f[1].t.keep.scorch == 0 && f[1].t.keep.ember.IsNullish && f[1].t.keep.brand != true, "[정화] 자기의 화상 · 불씨 · 낙인을 지움");
                    Ok(f[0].t.keep.scorch == 3 && !f[2].t.keep.ember.IsNullish && f[2].t.keep.ember.Value == 0 && f[2].t.keep.brand == true, "[정화] 양옆은 그대로");
                    var src = Mk("G2-01"); Engine.ResetTurn(D, src, false, null); src.t.gx = Gx("bleed", JsNumBool.FromNumber(2)); Engine.AbBleedOn(X, src, f[1]); Ok(f[1].t.bleed == 1, "[정화] 천족 유닛에도 출혈이 붙되 빛의 몸으로 −1 (" + f[1].t.bleed + ")");
                    src.t.gx = Gx("bleed", JsNumBool.FromNumber(1)); Engine.AbBleedOn(X, src, f[1]); Ok(f[1].t.bleed == 1, "천족: [출혈 1]은 붙지 않음");
                    Engine.AbBleedOn(X, src, f[0]); Ok(f[0].t.bleed == 1, "천족이 아닌 유닛은 출혈 그대로 (" + f[0].t.bleed + ")");
                }
                // [굳건]: 빼앗기 · 자리 바꾸기 · 행동 불가
                {
                    var P = new[] { S(0, "G2-01"), S(1, "B2-15", "G2-01", "G2-02") }; var X = XX(P, 0); var o = P[1];
                    var firm = o.field[0]; Engine.StealCard(X, 0, null, firm); Ok(o.field.Contains(firm), "[굳건] 빼앗기지 않음");
                    Engine.SPELL_OPS["swapPos"](X, 0, null, 1, new OpDef()); Ok(o.field[0] == firm, "[굳건] 자리 바꾸기에도 제자리");
                    Engine.SPELL_OPS["mirror"](X, 0, null, 1, new OpDef()); Ok(o.field[0] == firm, "[굳건] 뒤집기에도 제자리");   // JS: SPELL_OPS_2.mirror가 있으면 그것, 없으면 SPELL_OPS.mirror — Core는 한 표에 합쳤다
                    Engine.SPELL_OPS["sortFoe"](X, 0, null, 1, new OpDef()); Ok(o.field[0] == firm, "[굳건] 다시 세우기에도 제자리");
                }
                {
                    var P = new[] { S(0, "G2-01"), S(1, "B2-15") }; Prep(P); var X = Ctx(P, 0, 1); var u = P[1].field[0];
                    var r = Engine.NwFirmVs(X, 0, u) ? "firm" : "no";
                    Ok(r == "firm", "[굳건] 상대 행동 불가를 막음");
                }
                // 2026-11-22 [수호]는 상대의 공격 · 상대 마법에만: 내 "아군 맨 앞 N기"는 칸 순서, 상대 "맨 앞"은 [수호] 먼저
                {
                    var P = new[] { S(0, "G2-01", "G2-01", "EP-B2-1"), S(1, "G2-01", "EP-B2-1") }; var X = XX(P, 0);
                    Func<int, string, CardInst> pick = (cs, side) => Engine.PickTargets(X, cs, side, new AreaDef { t = "front", n = 1 }, 0)[0];
                    Ok(pick(0, "ally") == P[0].field[0], "내 마법 아군 맨 앞 1기 = 1칸 ([수호] 무시)");
                    Ok(pick(0, "foe") == P[1].field[1], "내 마법 상대 맨 앞 1기 = 상대 [수호]");
                    Ok(Engine.PickTargets(X, 0, "ally", new AreaDef { t = "front", n = 2 }, 0).Select((u, i) => u == P[0].field[i]).All(b => b), "아군 맨 앞 2기 = 1 · 2칸");
                    var me = P[0].field[0]; int a0 = me.t.a; Engine.SPELL_OPS["drain"](X, 0, Fake(1), 0, DrainOp()); Ok(me.t.a > a0 || P[1].field[1].t.a <= 0, "착취: 아군 맨 앞(1칸)이 공격을 받음");
                }
            });
        }

        // JS 리터럴 { x: 1 }처럼 열쇠 x가 "있는" op(Core는 OpDef.Has로 가른다 — 읽기 밖에서 만들 땐 Seen으로 알린다)
        static OpDef DrainOp() { var o = new OpDef { x = JsNumStr.FromNumber(1) }; o.Seen("x"); return o; }

        static CardInst Fake(int uid) { return new CardInst { uid = uid, id = null, item = JsNullable<ItemInst>.Null }; }
    }
}
