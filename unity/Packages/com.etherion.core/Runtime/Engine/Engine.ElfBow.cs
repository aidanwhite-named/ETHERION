using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2693–2731 (기준 커밋 b7deed93): v3.93 벨루미르의 별 — 활 · 별빛 연사: a3HasBow · SPELL_OPS(2704: a3Arm · a3Volley).
    public static partial class Engine
    {
        // 2697–2703 a3HasBow(u): 활 아이템(아이콘 bow)을 장착했거나, 활을 든 사수 유닛(ELF_BOW_UNITS), 또는 궁사회 무기고로 활을 받은 유닛(keep.bow)
        public static bool A3HasBow(GameData D, CardInst u)
        {
            if (!IsUnit(D, u) || u.t == null) return false;
            if (u.t.keep != null && u.t.keep.bow == true) return true;
            int bu; if (D.T.ELF_BOW_UNITS != null && D.T.ELF_BOW_UNITS.TryGetValue(u.id, out bu) && bu != 0) return true;   // typeof ELF_BOW_UNITS !== "undefined" && ELF_BOW_UNITS[u.id]
            CardDef ic0 = null;
            var ic = u.item.HasValue && u.item.Value != null && D.CARDS.TryGetValue(u.item.Value.id, out ic0) && ic0 != null ? ic0.item : null;
            return ic != null && ic.icon == "bow";
        }

        // ---------- SPELL_OPS (2704) ----------

        // 2705–2716 a3Arm { a }: 아이템을 장착하지 않은 아군 유닛 전체(마법이 부른 유닛 · 토큰 빼고)가 활을 받는다(keep.bow) + 이번 턴 공격 +a · [원거리]
        static void A3Arm(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            var L = LiveUnits(D, X.P[caster]).FindAll(u => !(u.item.HasValue && u.item.Value != null) && u.phantom != true && !C(D, u).tok);
            if (L.Count == 0) { Fl(X, it.uid, "활을 받을 아군 없음", "miss"); Lg(X, "[궁사회 무기고] 아이템이 없는 아군 유닛이 없어 활을 나눠 주지 못했다", "sys"); return; }
            int a = op.Has("a") ? op.a : 2;   // op.a == null ? 2 : op.a
            foreach (var u in L)
            {
                UK(u).bow = true;
                AddStat(X, u, "a", a);
                var gx = MergeAbil(u.t.gx.HasValue ? u.t.gx.Value : null, null); gx["ranged"] = JsNumBool.FromBool(true);   // mergeAbil(u.t.gx || {}, { ranged: true })
                u.t.gx = gx;
                Fl(X, u.uid, "활 · 원거리", "buff");
            }
            Lg(X, "[궁사회 무기고] " + string.Join(" · ", L.Select(u => C(D, u).name)) + "이(가) 활을 들었다 — 이번 턴 공격 +" + a + " · [원거리], 활은 판 내내", "spell");
            Step(X, new Fx(), 360);
        }

        // 2717–2729 a3Volley { per }: 살아 있는 아군 [활] 유닛 수 × per를 상대 유닛 전체에게 피해(방어를 보지 않음 · [증폭]은 맞는 유닛마다)
        static void A3Volley(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var me = X.P[caster]; var o = X.P[1 - caster];
            var B = LiveUnits(D, me).FindAll(u => A3HasBow(D, u)); int n = B.Count;
            if (n == 0) { Fl(X, it.uid, "활 든 아군 없음", "miss"); Lg(X, "[별빛 연사] 활을 든 아군이 없어 화살이 나가지 않았다", "sys"); return; }
            var L = UEyeFilter(X, o, QueueOf(D, o));
            if (L.Count == 0) { Lg(X, "[별빛 연사] 맞을 상대 유닛이 없다", "sys"); return; }
            int x = n * (op.Has("per") ? op.per : 2), amp = AmpKind(C(D, it)) ? Amplify(D, me) : 0;   // op.per == null ? 2 : op.per
            foreach (var u in B) Fl(X, u.uid, "활 시위", "buff");
            Lg(X, "[별빛 연사] 활을 든 아군 " + n + "기(" + string.Join(" · ", B.Select(u => C(D, u).name)) + ") → 상대 유닛 전체에게 피해 " + x + (amp != 0 ? " +증폭 " + amp : ""), "spell");
            Step(X, new Fx(), 300);
            foreach (var u in L) if (u.t.alive) Hurt(X, u, SpellDmg(X, u, x, amp, false), null);   // hurt(X, u, spellDmg(X, u, x, amp)) — 이름표 없음
            Step(X, new Fx(), 300);
        }
    }
}
