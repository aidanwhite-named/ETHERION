using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 165–204 (기준 커밋 b7deed93): resetTurn · hpLeft · shieldCoinsAtCombat
    public static partial class Engine
    {
        // 165–177 resetTurn(it, atk) — 전투 맥락을 만들기 전에 불린다.
        //   crules: JS 전역 CRULES(baseStats가 읽는 판 규칙 defAll · hpAll). null이면 {}.
        //   atk: JS처럼 받기만 하고 쓰지 않는다(보호막 코인은 전투가 시작될 때 — shieldCoinsAtCombat).
        public static void ResetTurn(GameData D, CardInst it, bool atk, MatchRules crules)
        {
            var keep = (it.t != null && it.t.keep != null) ? it.t.keep : new Keep();
            if (it.t != null) { it.t.gx = JsNullable<OrderedMap<string, JsNumBool>>.Null; it.t.off = JsNullable<List<string>>.Null; it.t.look = JsNullable<string>.Null; }
            var b = BaseStats(D, it, true, crules ?? new MatchRules()); var ab = AbilOf(D, it);
            if (keep.grow != null) foreach (var kv in keep.grow) SetSt(b, kv.Key, St(b, kv.Key) + kv.Value);
            // 새 t의 열쇠들은 옛 t(gx · off · look을 지운 것)를 보고 만든다 — JS 객체 글자 안에서 it.t를 바꾸기 전에 부른다
            var floor = FloorOf(D, it);
            var wardP = AbilPieceList(D, it, "ward");
            var thornsP = AbilPieceList(D, it, "thorns");
            var coins = CoinDefs(D, it);
            it.t = new UnitTurn
            {
                a = b.a, d = b.d, h = b.h, rb = b, floor = floor, dmg = 0, alive = true,
                shield = false, sroll = JsNullable<SRoll>.Null, ward = ab.ward, wardUsed = false, wardP = wardP, thornsP = thornsP,
                thorns = ab.thorns, taunt = ab.taunt, @lock = false, rest = false, thrown = false,
                cb = new Stats { a = 0, d = 0, h = 0 }, coins = coins, noCoin = false, keep = keep,
            };
            if (keep.blood != null && keep.blood.v != null) it.t.a += G1BloodSum(it);
            if (keep.shock != null && keep.shock.n > 0) { it.t.a = Math.Max(0, it.t.a - keep.shock.n); ClampPins(it.t, it.t.floor); }
            if (it.hc != null) A1HandCurseIn(it);
        }

        // 178 hpLeft(u)
        public static int HpLeft(CardInst u) { return u.t.h - u.t.dmg; }

        // 183–204 shieldCoinsAtCombat(X): 전투가 시작될 때 보호막 유닛마다 코인 한 번 · [폭풍의 눈] 코인
        public static void ShieldCoinsAtCombat(CombatCtx X)
        {
            bool any = false;
            foreach (var p in X.P) foreach (var u in p.field)
            {
                if (!IsUnit(X.D, u) || u.t == null || !u.t.alive || !AbilOf(X.D, u).shield) continue;
                bool h = Flip(X);
                if (h && !ShieldOn(u.t.shield)) u.t.shield = "half";
                u.t.sroll = new SRoll { h = h, n = "c" + X.turn + ":" + u.uid };
                Lg(X, "[보호막 코인] " + p.name + "의 " + C(X.D, u).name + ": " + (h ? "앞면 — 이번 전투 처음 받는 피해 절반을 막음" : "뒷면 — 이번 전투는 보호막 없음"), h ? "good" : "sys");
                any = true;
            }
            foreach (var p in X.P) foreach (var u in p.field)
            {
                if (!UHas(X, u, "eye")) continue;
                var k = UK(u); k.eyeT = X.turn; k.eyeH = Flip(X);
                Fl(X, u.uid, k.eyeH == true ? "폭풍의 눈 앞면" : "폭풍의 눈 뒷면", k.eyeH == true ? "shield" : "miss");
                Lg(X, "[폭풍의 눈] " + p.name + "의 " + C(X.D, u).name + ": " + (k.eyeH == true ? "앞면 — 이번 턴 이 유닛을 노린 첫 공격 하나가 빗나간다" : "뒷면"), k.eyeH == true ? "good" : "sys");
                any = true;
            }
            if (any) Step(X, new Fx(), 700);
        }

        // t.shield(false · true · "half")의 JS 참 거짓
        public static bool ShieldOn(JsBoolStr s) { return s.IsString ? s.Str.Length > 0 : s.Bool; }
    }
}
