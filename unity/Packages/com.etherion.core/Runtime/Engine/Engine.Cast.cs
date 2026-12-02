using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 433–565 (기준 커밋 b7deed93): castSpell · castSpellCore(효과 switch) · opBeat · snipeTarget · throwTarget
    public static partial class Engine
    {
        // 433–439 castSpell(X, caster, it, k)
        public static void CastSpell(CombatCtx X, int caster, CardInst it, int k)
        {
            X.casting = X.casting + 1;
            var prevOffer = X.offerNow; X.offerNow = null;
            var prevBy = X.castBy; X.castBy = caster;
            var hp0 = NwHpMark(X);
            try { CastSpellCore(X, caster, it, k); }
            finally { X.casting--; X.castBy = prevBy; AbOfferClose(X, caster); X.offerNow = prevOffer; NwRegenHold(hp0); }
        }

        // 440–542 castSpellCore(X, caster, it, k)
        static void CastSpellCore(CombatCtx X, int caster, CardInst it, int k)
        {
            var D = X.D; var c = C(D, it); var p = X.P[caster]; var o = X.P[1 - caster];
            X.eyeCast = new OrderedMap<string, JsNumBool>(); UOnCast(X, caster, it);
            Lg(X, "✦ " + p.name + ": " + c.name + " 발동 (" + k + "번 칸) — " + JsV.Str(c.text), "spell");
            var ops = c.ops.Where(op => op.op != "lock").Concat(c.ops.Where(op => op.op == "lock")).ToList();
            // 마법 코인: 효과마다 한 번, 효과를 내기 전에 먼저 던진다(SPELL_OPS · copy는 빼고)
            var faces = new Dictionary<OpDef, List<bool>>(ReferenceEqualityComparer<OpDef>.Instance);
            var sets = new List<FxSpellCoinSet>();
            foreach (var op in ops)
            {
                if (op.coin == null || SPELL_OPS.ContainsKey(op.op) || op.op == "copy") continue;
                var fs = new List<bool>();
                for (int i = 0; i < (op.coin.Count > 0 ? op.coin[0] : 0); i++) fs.Add(Flip(X));
                faces[op] = fs;
                if (PickTargets(X, caster, op.side, op.area, k).Count > 0)
                {
                    var set = SpellCoinLabel(X, op); set.v = op.coin[1]; set.faces = fs;
                    sets.Add(set);
                }
            }
            if (sets.Count > 0)
            {
                Lg(X, "코인: " + string.Join(" · ", sets.Select(s =>
                {
                    int h = s.faces.Count(f => f);
                    return s.label + " " + (s.gate == true ? "" : CardFns.SgnNum(s.v) + " ") + "× " + s.faces.Count + " → " + (h != 0 ? "앞면 " + h : "모두 뒷면");
                })), "sys");
                Step(X, new Fx { spellCoin = new FxSpellCoin { uid = it.uid, id = it.id, sets = sets } }, 1400);
            }
            if (c.cost.life != 0) { p.life -= c.cost.life; Fl(X, "life" + p.idx, "제물 −" + c.cost.life, "dmg"); AbPaid(X, caster, c.cost.life); AbOfferOpen(X, caster, c.cost.life, c.name); }
            if (c.cost.ether != 0) { p.reload += c.cost.ether; Lg(X, "[장전 " + c.cost.ether + "] " + p.name + "의 다음 턴 에테르 −" + c.cost.ether, "sys"); }
            if (c.gain.life != 0) { int b = p.life; p.life = Math.Min(D.RULES.lifeCap, p.life + c.gain.life); if (p.life > b) Fl(X, "life" + p.idx, "+" + (p.life - b), "heal"); }
            int amp = AmpKind(c) ? Amplify(D, p) : 0;
            Action<OpDef> castOp = op =>
            {
                SpellOp so;
                if (SPELL_OPS.TryGetValue(op.op, out so)) { so(X, caster, it, k, op); return; }
                if (op.op == "copy")
                {
                    var srcL = PickTargets(X, caster, "ally", new AreaDef { t = "behind" }, k);
                    var src = srcL.Count > 0 ? srcL[0] : null;
                    if (src == null) { Lg(X, "바로 뒤에 아군 유닛이 없어 효과가 없다", "sys"); return; }
                    int sa = src.t.a, sd = src.t.d, sh = src.t.h;
                    foreach (var u in PickTargets(X, caster, !string.IsNullOrEmpty(op.side) ? op.side : "both", new AreaDef { t = "all" }, k))
                    {
                        u.t.a = sa; if (!LockBlocks(X, u)) u.t.d = sd; u.t.h = sh; ApplyFloor(u);
                        if (HpLeft(u) <= 0) u.t.alive = false;
                        Fl(X, u.uid, sa + "/" + sd + "/" + sh, "buff");
                    }
                    return;
                }
                var T = PickTargets(X, caster, op.side, op.area, k);
                X.opHit = T.Count;
                List<bool> fc; faces.TryGetValue(op, out fc);
                int x = CoinX(X, op, fc), ax = op.op == "dmg" && op.side == "foe" ? amp : 0;
                foreach (var u in T) CastOpOn(X, caster, op, u, x, ax);
            };
            int neg0 = X.negated;
            for (int i = 0; i < ops.Count; i++)
            {
                var op = ops[i];
                if (op.ifNeg && !(X.negated > neg0)) continue;
                if (op.ifPrev && X.opHit == 0) continue;
                X.opHit = 0;
                bool solo0 = X.linkSolo; X.linkSolo = LinkSoloOp(op);
                castOp(op);
                X.linkSolo = solo0;
                PinPass(X);
                if (i < ops.Count - 1) OpBeat(X, it);
            }
        }

        // 481–536 castOp의 효과 switch(대상 하나)
        static void CastOpOn(CombatCtx X, int caster, OpDef op, CardInst u, int x, int ax)
        {
            var D = X.D;
            switch (op.op)
            {
                case "dmg":
                {
                    int r = SpellDmg(X, u, x, ax, op.phys);
                    if (op.phys) { if (r > 0) Hurt(X, u, r, "물리"); else Fl(X, u.uid, "막음", "miss"); }
                    else Hurt(X, u, r, null);
                    break;
                }
                case "mod":
                {
                    int ma = op.a, md = op.d, mh = op.h;
                    if (op.coin != null) { int cx = x - (op.Has("x") ? JsV.Int(op.x.Number, "op.x") : 0); if (op.cs == "d") md += cx; else if (op.cs == "h") mh += cx; else ma += cx; }
                    var b0 = new Stats { a = u.t.a, d = u.t.d, h = u.t.h };
                    if (ma != 0) u.t.a = u.t.a + ma;
                    if (md != 0 && !(LockBlocks(X, u) && md < 0)) u.t.d += md;
                    if (mh != 0) u.t.h += mh;
                    ApplyFloor(u);
                    if (HpLeft(u) <= 0) { u.t.alive = false; LgDeath(X, u); }
                    int ra = u.t.a - b0.a, rd = u.t.d - b0.d, rh = u.t.h - b0.h;
                    var tx = string.Join(" ", new[] { ra != 0 ? "⚔" + CardFns.SgnNum(ra) : "", rd != 0 ? "⛨" + CardFns.SgnNum(rd) : "", rh != 0 ? "♥" + CardFns.SgnNum(rh) : "" }.Where(s => s.Length > 0));
                    if (tx.Length > 0) Fl(X, u.uid, tx, ra < 0 || rd < 0 || rh < 0 ? "debuff" : "buff");
                    var blk = new[] { ("a", ma, ra), ("d", md, rd), ("h", mh, rh) };
                    foreach (var (s, want, got) in blk)
                        if (want != 0 && got != want && FloorAtT(u.t, s) != null) { Fl(X, u.uid, D.T.PIN_KO[FloorAtT(u.t, s).m] + " " + D.T.STAT_KO[s], "miss"); break; }
                    break;
                }
                case "atk0":
                    if (op.coin == null || x > 0) { u.t.a = 0; ApplyFloor(u); Fl(X, u.uid, u.t.a != 0 ? D.T.PIN_KO[u.t.floor.a.m] : "공격 0", u.t.a != 0 ? "miss" : "debuff"); }
                    break;
                case "swap":
                    if (!LockBlocks(X, u)) { int t = u.t.a; u.t.a = Math.Max(0, u.t.d); u.t.d = t; ApplyFloor(u); Fl(X, u.uid, "공방 교환", "debuff"); }
                    break;
                case "shield":
                    if (op.coin == null || x > 0) { u.t.shield = true; Fl(X, u.uid, "보호막", "shield"); }
                    break;
                case "thorns": u.t.thorns += x; Fl(X, u.uid, "가시 +" + x, "buff"); break;
                case "taunt": u.t.taunt = true; break;
                case "lock":
                {
                    u.t.@lock = true; if (u.t.d < u.t.rb.d) u.t.d = u.t.rb.d;
                    var cw = A1CurseWash(u);
                    Fl(X, u.uid, cw.Count > 0 ? "저주 면역 · " + string.Join(" · ", cw) + " 사라짐" : "저주 면역", "shield");
                    break;
                }
                case "destroy":
                    if (op.coin == null || x > 0) { u.t.alive = false; u.t.dmg = u.t.h; Fl(X, u.uid, "파괴", "dmg big"); Lg(X, C(D, u).name + " 파괴", "bad"); }
                    break;
                case "clean":
                {
                    bool fixedCoin = false;
                    if (u.t.coins != null) foreach (var cc in u.t.coins) if (!cc.heads.IsNullish) { fixedCoin = true; break; }
                    if (fixedCoin) { Fl(X, u.uid, "코인 고정", "miss"); break; }
                    u.t.noCoin = true;
                    Fl(X, u.uid, "코인 뒷면", "debuff"); break;
                }
                case "rest": if (NwFirmVs(X, caster, u)) break; u.t.rest = true; Fl(X, u.uid, "행동 불가", "debuff"); break;
                case "strip":
                {
                    var abs = STRIP_DEF;   // op.abs가 없다(데이터) — 늘 STRIP_DEF
                    var off = new List<string>();
                    if (u.t.off.HasValue && u.t.off.Value != null) foreach (var n in u.t.off.Value) if (!off.Contains(n)) off.Add(n);
                    foreach (var n in abs) if (!off.Contains(n)) off.Add(n);
                    u.t.off = off;
                    if (abs.Contains("보호막")) u.t.shield = false;
                    if (abs.Contains("가시")) u.t.thorns = 0;
                    if (abs.Contains("가호")) u.t.ward = 0;
                    if (abs.Contains("저주 면역")) u.t.@lock = false;
                    if (abs.Contains("수호")) u.t.taunt = false;
                    Fl(X, u.uid, "강화 해제", "debuff"); break;
                }
                case "def0":
                    if (!LockBlocks(X, u)) { u.t.d = 0; ApplyFloor(u); Fl(X, u.uid, u.t.d > 0 ? D.T.PIN_KO[u.t.floor.d.m] : "방어 0", u.t.d > 0 ? "miss" : "debuff"); }
                    else Fl(X, u.uid, "저주 면역", "miss");
                    break;
                case "d2a": { int v = Math.Max(0, u.t.d); if (v != 0) AddStat(X, u, "a", v); break; }
                case "endure": u.t.endure = true; Fl(X, u.uid, "불굴", "shield"); break;
                case "pierce": u.t.pierce = true; Fl(X, u.uid, "꿰뚫기", "buff"); break;
                case "grant":
                {
                    if (op.ab != null) u.t.gx = MergeAbil(u.t.gx.HasValue ? u.t.gx.Value : null, op.ab);
                    if (op.ward != 0) u.t.ward = u.t.ward + op.ward;
                    Fl(X, u.uid, GrantLabel(op), "buff"); break;
                }
                case "rage":
                {
                    int cut = HpLeft(u) - 1;
                    if (cut > 0) { u.t.dmg += cut; int b = u.t.a; u.t.a += cut; ApplyFloor(u); Fl(X, u.uid, "♥1 ⚔" + CardFns.SgnNum(u.t.a - b), "buff"); }
                    break;
                }
            }
        }

        static FloorStat FloorAtT(UnitTurn t, string k) { return t.floor == null ? null : FloorAt(t.floor, k); }

        // 545–549 opBeat(X, it): 효과 하나가 끝날 때 기록만 한 수 끊는다(띄울 글자가 있을 때)
        public const int OP_BEAT_MS = 650;
        public static void OpBeat(CombatCtx X, CardInst it)
        {
            if (X.rec == null || X.floats.Count == 0) return;
            RecPush(X, new Fx { spell = it.id, shown = it.uid }, OP_BEAT_MS, X.auraFx != null && X.auraFx.Count > 0 ? X.auraFx : null);
        }

        // 553–556 snipeTarget(D, foes): 남은 체력이 가장 낮은 유닛, 같으면 대기열 앞
        public static CardInst SnipeTarget(GameData Dd, Player D, List<CardInst> foes)
        {
            CardInst b = null;
            foreach (var f in QueueOf(Dd, D)) if (foes.Contains(f) && (b == null || HpLeft(f) < HpLeft(b))) b = f;
            return b;
        }

        // 558–562 throwTarget(D, Du): 맞선 유닛에서 칸이 가장 먼 상대 유닛(같으면 번호가 큰 쪽)
        public static CardInst ThrowTarget(GameData Dd, Player D, CardInst Du)
        {
            int c0 = ColOf(D, Du);
            Func<CardInst, int> far = f => Math.Abs(ColOf(D, f) - c0);
            CardInst b = null;
            foreach (var f in LiveUnits(Dd, D))
                if (f != Du && (b == null || far(f) > far(b) || (far(f) == far(b) && ColOf(D, f) > ColOf(D, b)))) b = f;
            return b;
        }
    }

    // Dictionary 열쇠를 참조로 견준다(JS Map의 객체 열쇠)
    sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();
        public bool Equals(T a, T b) { return ReferenceEquals(a, b); }
        public int GetHashCode(T o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
    }
}
