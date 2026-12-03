using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 327–432 (기준 커밋 b7deed93): hurt · 대기열 · 마법 범위 · 마법 코인 · grant 글 · [증폭] · lockBlocks
    public static partial class Engine
    {
        // 327–357 hurt(X, u, x, tag, nd): 피해 x를 준다(보호막 · 가호 · 사슬을 거쳐). 실제로 들어간 피해를 돌려준다
        //   tag: 떠오르는 글자 앞말(없으면 null = JS undefined) · nd: 방어를 무시한 피해
        //   src: [강철 사슬]이 피해를 가르는 출처(JS가 tag 글로 가르던 것을 부르는 자리가 정한다, 설계 6.2) — NoDef = JS LINK_NODEF(사격 · 가시 · 축전 · 불씨 · 화상 · 화약 · 되받기 · 뿌리 흡수 · 경계의 화살),
        //   Phys = 마법 중 "물리" · "환각", 그 밖은 Normal(기본). tag는 이제 떠오르는 글자 · 기록 글에만 쓴다
        public enum HitSrc { Normal, NoDef, Phys }

        public static int Hurt(CombatCtx X, CardInst u, int x, string tag, bool nd = false, HitSrc src = HitSrc.Normal)
        {
            if (!u.t.alive || x <= 0) return 0;
            if (X.castBy != null && X.P[1 - X.castBy.Value].field.Contains(u)) u.t.zap = true;
            { int cm = MrCalm(X, u); if (cm != 0) { x -= cm; if (x <= 0) { Fl(X, u.uid, "바다의 보호", "shield block"); return 0; } } }
            if (ShieldOn(u.t.shield))
            {
                bool coin = u.t.shield.IsString && u.t.shield.Str == "half";
                u.t.shield = false; int b = JsMath.ToInt32(Math.Ceiling(x / 2.0)); x -= b; A2Blk(X, u, b);
                Fl(X, u.uid, "보호막 −" + b, "shield block");
                Lg(X, coin ? "[보호막 코인] " + C(X.D, u).name + "이(가) 피해 " + b + "를 막았다" : "[보호막] " + C(X.D, u).name + "이(가) 피해 " + b + "를 막았다", "good");
                if (x <= 0) return 0;
            }
            if (u.t.ward != 0 && !u.t.wardUsed)
            {
                u.t.wardUsed = true;
                var ps = FitPieces(u.t.wardP ?? new List<int>(), u.t.ward);
                if (ps.Count > 1)
                {
                    foreach (var n in ps) { if (x <= 0) break; int r = Math.Min(x, n); x -= r; A2Blk(X, u, r); Fl(X, u.uid, "가호 −" + r, "shield block"); Step(X, new Fx { tgt = u.uid }, WARD_MS); }
                    if (x <= 0) return 0;
                }
                else
                {
                    int r = Math.Min(x, u.t.ward); x -= r; A2Blk(X, u, r);
                    if (x <= 0) { Fl(X, u.uid, "가호", "shield block"); return 0; }
                }
            }
            x = ULinkSplit(X, u, x, nd, src);
            if (x <= 0) return 0;
            A2WoundLight(X, u, Math.Min(x, HpLeft(u)));
            u.t.dmg += x;
            Fl(X, u.uid, (!string.IsNullOrEmpty(tag) ? tag + " " : "") + "−" + x, "dmg");
            if (HpLeft(u) <= 0 && u.t.endure == true) { u.t.endure = false; u.t.dmg = u.t.h - 1; Fl(X, u.uid, "불굴 ♥1", "shield"); Lg(X, "[불굴] " + C(X.D, u).name + "이(가) 체력 1로 버텼다", "good"); return x; }
            if (HpLeft(u) <= 0) { u.t.alive = false; LgDeath(X, u); }
            return x;
        }

        // 361 colOf(p, it)
        public static int ColOf(Player p, CardInst it) { return p.field.IndexOf(it) + 1; }

        // 362 liveUnits(p)
        public static List<CardInst> LiveUnits(GameData D, Player p)
        {
            var o = new List<CardInst>();
            foreach (var it in p.field) if (IsUnit(D, it) && it.t != null && it.t.alive) o.Add(it);
            return o;
        }

        // 363–365 queueOf(p): [수호] 먼저, 그다음 칸 번호 순
        public static List<CardInst> QueueOf(GameData D, Player p)
        {
            var L = LiveUnits(D, p);
            JsSort.Stable(L, (x, y) => { int t = B(y.t.taunt) - B(x.t.taunt); return t != 0 ? t : ColOf(p, x) - ColOf(p, y); });
            return L;
        }

        static int B(bool b) { return b ? 1 : 0; }

        // area.n이 없으면 slice(0, undefined) = 끝까지
        static List<CardInst> Take(List<CardInst> L, AreaDef area)
        {
            if (!area.Has("n")) return new List<CardInst>(L);
            int n = area.n; if (n < 0) n = Math.Max(0, L.Count + n);
            return L.GetRange(0, Math.Min(n, L.Count));
        }

        // 368–389 pickTargets(X, caster, side, area, k)
        public static List<CardInst> PickTargets(CombatCtx X, int caster, string side, AreaDef area, int k)
        {
            var D = X.D; var mine = X.P[caster]; var theirs = X.P[1 - caster];
            var pools = side == "foe" ? new[] { theirs } : side == "ally" ? new[] { mine } : new[] { mine, theirs };
            var o = new List<CardInst>();
            foreach (var P in pools)
            {
                var L = LiveUnits(D, P);
                if (area.t == "back")
                {
                    if (P == theirs) L = Take(QueueOf(D, P), area);
                    else { L = L.FindAll(u => ColOf(P, u) > k); JsSort.Stable(L, (x, y) => ColOf(P, x) - ColOf(P, y)); L = Take(L, area); }
                }
                else if (area.t == "front") L = Take(P == theirs ? QueueOf(D, P) : L, area);
                else if (area.t == "maxA")
                {
                    L = new List<CardInst>(L);
                    JsSort.Stable(L, (x, y) => { int c = y.t.a - x.t.a; if (c != 0) return c; c = C(D, y).lv - C(D, x).lv; if (c != 0) return c; return ColOf(P, x) - ColOf(P, y); });
                    L = Take(L, area);
                }
                else if (area.t == "minA")
                {
                    L = new List<CardInst>(L);
                    JsSort.Stable(L, (x, y) => { int c = x.t.a - y.t.a; if (c != 0) return c; c = C(D, x).lv - C(D, y).lv; if (c != 0) return c; return ColOf(P, x) - ColOf(P, y); });
                    L = Take(L, area);
                }
                else if (area.t == "minH")
                {
                    L = new List<CardInst>(L);
                    JsSort.Stable(L, (x, y) => { int c = HpLeft(x) - HpLeft(y); if (c != 0) return c; c = C(D, x).lv - C(D, y).lv; if (c != 0) return c; return ColOf(P, x) - ColOf(P, y); });
                    L = Take(L, area);
                }
                else if (area.t == "behind")
                {
                    L = L.FindAll(u => ColOf(P, u) > k); JsSort.Stable(L, (x, y) => ColOf(P, x) - ColOf(P, y));
                    if (L.Count > 1) L = L.GetRange(0, 1);
                }
                if (P == theirs) L = UEyeFilter(X, P, L);
                if (P == theirs && X.offerNow != null && X.offerNow.p == caster) foreach (var u in L) AbMark(X, u);
                o.AddRange(L);
            }
            return o;
        }

        // 391–395 coinX(op, faces): op.x + 앞면마다 op.coin[1]. faces가 없으면 여기서 던진다.
        //   글 op.x는 카드 데이터에 없는 꼴이다(JS는 글을 이어 붙인다) — 데이터가 바뀌어 들어오면 조용히 다르게 셈하지 않고 던진다
        public static int CoinX(CombatCtx X, OpDef op, List<bool> faces)
        {
            if (op.Has("x") && op.x.IsString) throw new InvalidOperationException("engine.js:392 coinX — string op.x (" + op.op + "): data shape not in card data");
            double x = op.Has("x") ? op.x.Number : 0; if (double.IsNaN(x)) x = 0;
            if (op.coin != null) for (int i = 0; i < (op.coin.Count > 0 ? op.coin[0] : 0); i++) if (faces != null ? (i < faces.Count && faces[i]) : Flip(X)) x += op.coin[1];
            return JsV.Int(x, "coinX");
        }

        // 397 GRANT_KO
        public static readonly IReadOnlyDictionary<string, string> GRANT_KO = new Dictionary<string, string>
        {
            { "crit", "치명" }, { "chain", "연쇄" }, { "shred", "관통" }, { "ranged", "원거리" }, { "magic", "방어무시" }, { "arcane", "방어 이용" }, { "heal", "치유" },
            { "rob", "강탈" }, { "leech", "흡혈" }, { "veil", "그림자 걸음" }, { "pact", "피의 계약" }, { "bleed", "출혈" }, { "ignite", "점화" }, { "farmor", "화염 갑주" },
            { "regen", "재생" }, { "bash", "방패 반격" }, { "taunt", "수호" }, { "purify", "정화" }, { "firm", "굳건" }, { "conduct", "전도" }, { "shock", "감전" },
            { "amp", "증폭" }, { "swell", "너울" }, { "tidal", "물때" },
        };

        // 398–402 grantLabel(op)
        public static string GrantLabel(OpDef op)
        {
            var xs = new List<string>();
            if (op.ab != null)
                foreach (var k in op.ab.KeyOrder)
                {
                    string ko; if (!GRANT_KO.TryGetValue(k, out ko)) ko = k;   // ko-display GrantLabel: 영어 데이터 열쇠 → 한글 글자 만들기(한글은 값)
                    var v = OpAbGet(op.ab, k);
                    xs.Add(ko + ((k == "heal" || k == "arcane" || k == "amp" || k == "tidal") && JsV.IsNumber(v) ? " " + JsV.Str(v) : ""));
                }
            if (op.ward != 0) xs.Add("가호 " + op.ward);
            return string.Join(" · ", xs);
        }

        // 404–410 spellCoinLabel(op): { label, gate? }
        public static FxSpellCoinSet SpellCoinLabel(CombatCtx X, OpDef op)
        {
            if (op.op == "dmg") return new FxSpellCoinSet { label = "피해" };
            if (op.op == "mod") return new FxSpellCoinSet { label = X.D.T.STAT_KO[!string.IsNullOrEmpty(op.cs) ? op.cs : "a"] };
            if (op.op == "thorns") return new FxSpellCoinSet { label = "가시" };
            string g = op.op == "shield" ? "보호막" : op.op == "destroy" ? "파괴" : op.op == "atk0" ? "공격 0" : null;
            return g != null ? new FxSpellCoinSet { label = g, gate = true } : new FxSpellCoinSet { label = "효과" };
        }

        // 413–415 AMP_KINDS · ampKind · amplify
        public static bool AmpKind(CardDef c) { return c != null && (c.type == "atk" || c.type == "any" || c.type == "def"); }
        public static int Amplify(GameData D, Player p) { int s = 0; foreach (var u in LiveUnits(D, p)) s += AbilOf(D, u).amp; return s; }

        // 419–428 ampHit(X, u, amp): [증폭] 몫은 먼저 방어를 깎고 넘긴 만큼만 피해에 더한다
        public static int AmpHit(CombatCtx X, CardInst u, int amp)
        {
            if (!(amp > 0)) return 0;
            int d = Math.Max(0, u.t.d), cut = Math.Min(amp, d);
            if (cut != 0 && !u.t.@lock)
            {
                u.t.d -= cut; ApplyFloor(u);
                int real = d - Math.Max(0, u.t.d);
                if (real != 0) Fl(X, u.uid, "증폭 ⛨−" + real, "debuff");
            }
            return amp - cut;
        }

        // 429 spellDmg(X, u, x, amp, phys)
        public static int SpellDmg(CombatCtx X, CardInst u, int x, int amp, bool phys) { int left = AmpHit(X, u, amp); return (phys ? Hit(x, u.t.d) : x) + left; }

        // 432 lockBlocks(X, u): [저주 면역]은 상대가 거는 약화만 막는다
        public static bool LockBlocks(CombatCtx X, CardInst u)
        {
            return u.t.@lock && !(X != null && X.castBy != null && USideOf(X, u) == X.P[X.castBy.Value]);
        }
    }
}
