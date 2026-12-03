using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/abilfx/test.js — 2026-11-24 능력 전용 연출 · 연출 끄기 시험
    // 1) 엔진이 맞는 수에 [연쇄] fx.chain · [꿰뚫기] fx.pierce, [너울] 수에 fx.swell 표시를 남기는지(판 셈은 그대로) — Core 규칙이라 그대로 옮김
    // 2) js/abilfx.js 가 연출 3단계에서 오류 없이 조각을 만들고, 연출 끄기(RM) · 배속 0 · 화면 없는 대전이면 아무것도 만들지 않는지 — 화면(DOM · 연출 조각): screen 갈래로 건너뜀
    // 3) 연출 끄기 설정이 js/impact.js applyFx · js/game.js RM · 설정 창에 이어져 있는지(글 검사) — 건너뜀(source-text)
    public class AbilfxTests
    {
        static int UIDN = 1000;   // JS var UIDN = 1000 — 이 시험 하나가 쓰는 번호(시험 클래스는 한 번에 하나만 돈다)

        static CardInst Mk(string id, bool unitTurn = true)
        {
            var it = new CardInst { uid = ++UIDN, id = id, item = JsNullable<ItemInst>.Null, summoned = 0 };
            if (Engine.IsUnit(D, it) && unitTurn) Engine.ResetTurn(D, it, false, null);
            return it;
        }

        static Player FxSide(int idx, params CardInst[] f)
        {
            var field = new List<CardInst>(f);
            while (field.Count < D.RULES.slots) field.Add(null);
            return new Player { idx = idx, name = "P" + idx, life = 30, crystals = new List<string>(), burn = new List<string>(), reload = 0, bonus = 0, field = field };
        }

        static CombatCtx Fight(Player[] P, int att)
        {
            var X = Ctx(P, att, 2, 7); Engine.RunCombatCore(X); return X;
        }

        static CardInst SetT(CardInst u, int a, int d, int h) { u.t.a = a; u.t.d = d; u.t.h = h; u.t.dmg = 0; u.t.noCoin = true; return u; }

        static Step HitOf(CombatCtx X, System.Func<Fx, bool> has) { return X.rec.FirstOrDefault(s => s.fx.hit == true && has(s.fx)); }

        static JsNullable<OrderedMap<string, JsNumBool>> Gx(string k) { var m = new OrderedMap<string, JsNumBool>(); m[k] = JsNumBool.FromBool(true); return JsNullable<OrderedMap<string, JsNumBool>>.Of(m); }

        [Fact]
        public void Run_AbilFx()
        {
            LegacyKit.Run("abilfx", () =>
            {
                // 연쇄 표시
                {
                    var a = SetT(Mk("B1-01"), 8, 0, 20); a.t.gx = Gx("chain");
                    CardInst d1 = SetT(Mk("B2-01"), 0, 0, 2), d2 = SetT(Mk("B2-02"), 0, 1, 20);
                    var X = Fight(new[] { FxSide(0, a), FxSide(1, d1, d2) }, 0); var s = HitOf(X, fx => fx.chain != null);
                    Ok(s != null && s.fx.chain == d2.uid && s.fx.tgt == (JsIntStr?)d1.uid && s.fx.act == a.uid, "맞는 수 fx.chain = 다음 유닛");
                    Ok(s != null && s.floats.Any(f => f.target == d2.uid && f.text.Contains("연쇄")), "같은 수에 연쇄 피해 글자");
                    Ok(d2.t.dmg == 5, "연쇄 피해 8 − 2 − 방 1 = 5 (" + d2.t.dmg + ")");
                }
                // 꿰뚫기 표시
                {
                    var a = SetT(Mk("B1-01"), 4, 0, 20); a.t.pierce = true;
                    CardInst d1 = SetT(Mk("B2-01"), 0, 0, 20), d2 = SetT(Mk("B2-02"), 0, 1, 20);
                    var X = Fight(new[] { FxSide(0, a), FxSide(1, d1, d2) }, 0); var s = HitOf(X, fx => fx.pierce != null);
                    Ok(s != null && s.fx.pierce == d2.uid && s.fx.tgt == (JsIntStr?)d1.uid, "맞는 수 fx.pierce = 바로 뒤 유닛");
                    Ok(d2.t.dmg == 3, "꿰뚫기 피해 4 − 방 1 = 3 (" + d2.t.dmg + ")");
                }
                // 보통 공격엔 표시 없음
                {
                    CardInst a = SetT(Mk("B1-01"), 4, 0, 20), d1 = SetT(Mk("B2-01"), 0, 0, 20), d2 = SetT(Mk("B2-02"), 0, 1, 20);
                    var X = Fight(new[] { FxSide(0, a), FxSide(1, d1, d2) }, 0); Ok(!X.rec.Any(s => s.fx.chain != null || s.fx.pierce != null || s.fx.swell != null), "chain · pierce · swell 없음");
                }
                // 너울 표시
                {
                    var a = SetT(Mk("B1-01"), 3, 0, 20); a.t.gx = Gx("swell");
                    CardInst d1 = SetT(Mk("B2-01"), 0, 0, 20), d2 = SetT(Mk("B2-02"), 0, 0, 20);
                    var P = new[] { FxSide(0, a), FxSide(1, d1, d2) }; var X = Fight(P, 0); var s = X.rec.FirstOrDefault(z => z.fx.swell != null);
                    Ok(s != null && s.fx.swell.u == d1.uid && s.fx.swell.w == d2.uid && s.fx.swell.by == a.uid, "fx.swell = { by, u, w }");
                    Ok(s != null && s.snap.players[1].field[0] == d2.uid && s.snap.players[1].field[1] == d1.uid, "그 수의 그림에서 자리가 바뀜");
                    Ok(P[1].field[1] == d1, "판에서도 밀려남");
                }

                /* 2) js/abilfx.js 를 가짜 화면에서 — 연출 조각(DOM)은 Core에 없다 */
                Skip("AbilFX 닿는 때 비율", "screen: js/abilfx.js AbilFX.CHAIN_AT · PIERCE_AT (화면 연출 상수)");
                foreach (var tier in new[] { "저사양", "중간", "고사양" })
                    foreach (var nm in new[] { "연쇄", "꿰뚫기", "너울" })
                    {
                        Skip(nm + " [" + tier + "] 오류 없음", "screen: js/abilfx.js 가짜 DOM에서 연출 조각 만들기");
                        Skip(nm + " [" + tier + "] 조각을 만듦", "screen: js/abilfx.js 가짜 DOM에서 연출 조각 만들기");
                    }
                Skip("고사양 연쇄가 조각을 더 만듦", "screen: js/abilfx.js 연출 조각 수");
                foreach (var why in new[] { "연출 끄기 · 움직임 줄이기", "배속 0", "화면 없는 대전" })
                    Skip(why + "이면 아무것도 그리지 않음", "screen: js/abilfx.js 연출 끄기 · 배속 0 · 헤드리스에서 조각을 만들지 않음");

                /* 3) 연출 끄기 설정이 이어져 있는지 — js · html 소스 글 검사 */
                Skip("applyFx: off → html.fx-off, 폰도 끄기 가능", "source-text: js/impact.js 정규식 검사");
                Skip("RM()이 연출 끄기도 참", "source-text: js/game.js 정규식 검사");
                Skip("설정 창 끄기 단추(PC · 폰 · 효과음)", "screen: js/game.js 설정 창 · source-text");
                Skip("연출 끄기면 한 수가 짧아짐", "source-text: js/game.js FX_OFF_PACE 정규식 검사");
                Skip("index.html 이 abilfx 를 game.js 뒤에 부름", "source-text: index.html 스크립트 차례 검사");
            });
        }
    }
}
