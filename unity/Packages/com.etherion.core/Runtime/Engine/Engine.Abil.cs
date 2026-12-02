using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1–164 (기준 커밋 b7deed93): 카드 · 능력 · 표시(pin) · 바탕 스탯.
    // 난수 · 판 규칙(93–102: RNG_GAME · RNG · CRULES · setCombatRules · mulberry32 · flip · resetRng)은 Engine.Ctx.cs.
    public static partial class Engine
    {
        // 13 C(it): 이번 턴 다른 카드(t.look)면 그 카드
        public static CardDef C(GameData D, CardInst it)
        {
            var look = it.t != null && it.t.look.HasValue ? it.t.look.Value : null;
            return D.CARDS[!string.IsNullOrEmpty(look) ? look : it.id];
        }

        // 14 itemOf(it)
        public static ItemDef ItemOf(GameData D, CardInst it)
        {
            return it != null && it.item.HasValue && it.item.Value != null ? D.CARDS[it.item.Value.id].item : null;
        }

        // 18–22 mergeAbil(a, b) — t.gx(이번 턴 grant) 쪽: a는 지금 gx(없으면 {}), b는 op.ab
        public static OrderedMap<string, JsNumBool> MergeAbil(OrderedMap<string, JsNumBool> a, OpAbDef b)
        {
            var o = new OrderedMap<string, JsNumBool>();
            if (a != null) foreach (var kv in a) o[kv.Key] = kv.Value;
            if (b == null) return o;
            foreach (var k in b.KeyOrder)
            {
                var v = OpAbGet(b, k);
                JsNumBool cur; bool has = o.TryGetValue(k, out cur);
                object ov = has ? JsV.Box(cur) : null;
                if (JsV.IsTrue(v) || JsV.IsTrue(ov)) o[k] = JsNumBool.FromBool(true);
                else if (JsV.IsNumber(v)) o[k] = JsNumBool.FromNumber(JsV.NumOr0(ov) + (double)v);
                else if (JsV.Truthy(v)) o[k] = v is bool bv ? JsNumBool.FromBool(bv) : JsNumBool.FromNumber(JsV.Num(v));
            }
            return o;
        }

        // mergeAbil(g0, gx)의 한 열쇠 값(abilRaw의 g[k])
        static object MergeVal(object o, JsNumBool vv)
        {
            object v = JsV.Box(vv);
            if (JsV.IsTrue(v) || JsV.IsTrue(o)) return true;
            if (JsV.IsNumber(v)) return JsV.NumOr0(o) + (double)v;
            if (JsV.Truthy(v)) return v;
            return o;
        }

        static object OpAbGet(OpAbDef ab, string k)
        {
            if (!ab.Has(k)) return null;
            switch (k)
            {
                case "amp": return (double)ab.amp;
                case "chain": return (double)ab.chain;
                case "farmor": return (double)ab.farmor;
                case "heal": return (double)ab.heal;
                case "leech": return (double)ab.leech;
                case "regen": return (double)ab.regen;
                case "crit": return JsV.Box(ab.crit);
                case "magic": return JsV.Box(ab.magic);
                case "ranged": return JsV.Box(ab.ranged);
                case "shred": return JsV.Box(ab.shred);
                case "swell": return ab.swell;
            }
            throw new InvalidOperationException("op.ab key " + k + " has no reader");
        }

        // 26 STRIP_DEF
        public static readonly IReadOnlyList<string> STRIP_DEF = new[] { "보호막", "가시", "저주 면역", "수호" };
        // 27–31 ABIL_KEY: 능력 이름 → abilOf 열쇠. JS 객체 글자의 차례 그대로 — Object.keys(ABIL_KEY)(천족 A2_ALL_ABS)와
        //   Object.values(ABIL_KEY)(a2HasAbil · a2Scale — "arcane"이 두 번 나온다)가 이 차례를 따른다
        static readonly (string name, string key)[] ABIL_KEY_LIST =
        {
            ("보호막", "shield"), ("가시", "thorns"), ("가호", "ward"), ("관통", "shred"), ("치명", "crit"), ("연쇄", "chain"), ("원거리", "ranged"),
            ("방어무시", "magic"), ("방어 이용", "arcane"), ("마력 공격", "arcane"), ("치유", "heal"), ("바다의 보호", "calm"), ("사격", "snipe"), ("증폭", "amp"),
            ("강탈", "rob"), ("흡혈", "leech"), ("그림자 걸음", "veil"), ("피의 계약", "pact"), ("출혈", "bleed"), ("점화", "ignite"), ("화염 갑주", "farmor"),
            ("재생", "regen"), ("방패 반격", "bash"), ("수호", "taunt"), ("정화", "purify"), ("굳건", "firm"), ("매혹", "mesmer"), ("전도", "conduct"), ("감전", "shock"),
            ("불꽃 사냥", "huntfire"), ("되받기", "riposte"), ("과부하", "overload"), ("포식", "devour"), ("뿌리 흡수", "drain"), ("밀물", "flow"), ("심판", "judge"),
            ("경계의 화살", "sentry"), ("표식", "mark"), ("너울", "swell"), ("물때", "tidal"),
        };
        public static readonly IReadOnlyDictionary<string, string> ABIL_KEY = AbilKeyMap();
        public static readonly IReadOnlyList<string> ABIL_KEY_NAMES = Array.ConvertAll(ABIL_KEY_LIST, e => e.name);    // Object.keys(ABIL_KEY)
        public static readonly IReadOnlyList<string> ABIL_KEY_VALUES = Array.ConvertAll(ABIL_KEY_LIST, e => e.key);    // Object.values(ABIL_KEY)

        static IReadOnlyDictionary<string, string> AbilKeyMap()
        {
            var m = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var e in ABIL_KEY_LIST) m.Add(e.name, e.key);
            return m;
        }

        // 32–36 abilOf(it): abilRaw에서 꺼진 능력(t.off)을 0 · false로
        public static Abil AbilOf(GameData D, CardInst it)
        {
            var ab = AbilRaw(D, it);
            var off = it != null && it.t != null && it.t.off.HasValue ? it.t.off.Value : null;
            if (off != null) foreach (var n in off) { string k; if (ABIL_KEY.TryGetValue(n, out k)) ab.Off(k); }
            return ab;
        }

        // 37–53 abilRaw(it)
        public static Abil AbilRaw(GameData D, CardInst it)
        {
            var im = (it != null ? ItemKept(D, it) : null) ?? AbSrc.Of(new OrderedMap<string, object>());
            var g0 = it != null ? AbSrc.Of(C(D, it).gift) : null;
            var gx = it != null && it.t != null && it.t.gx.HasValue ? it.t.gx.Value : null;
            Func<string, object> g = k =>
            {
                var o = g0 != null ? g0[k] : null;
                JsNumBool v;
                return gx != null && gx.TryGetValue(k, out v) ? MergeVal(o, v) : o;
            };
            Func<string, double> num = k => JsV.NumOr0(im[k]) + JsV.NumOr0(g(k));
            Func<string, bool> any = k => JsV.Truthy(im[k]) || JsV.Truthy(g(k));
            Func<object, double> amp = evName =>
            {
                var s = evName as string;
                if (!JsV.Truthy(evName) || s == null || !s.StartsWith("증폭", StringComparison.Ordinal)) return 0;
                var digits = new System.Text.StringBuilder();
                foreach (var ch in s) if (ch >= '0' && ch <= '9') digits.Append(ch);
                return ParseIntOr0(digits.ToString());
            };
            var au = it != null && it.t != null && it.t.au.HasValue ? it.t.au.Value : null;
            Func<string, int> I = k => JsV.Int(num(k), "abilRaw." + k);
            var r = new Abil
            {
                shield = any("shield"), ward = I("ward"), thorns = I("thorns"), shred = any("shred"), crit = any("crit"), chain = any("chain"), ranged = any("ranged"),
                magic = any("magic") || (au != null && au.magic.HasValue && au.magic.Value != 0), aura = I("aura"),
                arcane = I("arcane"), heal = I("heal"), calm = I("calm"), swell = any("swell"), tidal = I("tidal"),
                ignite = I("ignite"), farmor = I("farmor"), shock = I("shock"), conduct = any("conduct"),
                regen = I("regen"), bash = any("bash"), taunt = any("taunt"), purify = any("purify"), firm = any("firm"), mesmer = any("mesmer"),
                huntfire = any("huntfire"), riposte = any("riposte"), overload = any("overload"), devour = any("devour"), drain = any("drain"), flow = any("flow"),
                judge = any("judge"), sentry = any("sentry"), mark = any("mark"),
            };
            // au.snipe: 오라 eff에 snipe 열쇠가 없어(RARE_AURA · Aura) 늘 0
            double snipe = (JsV.Truthy(im["every"]) ? JsV.NumOr0(im["throw"]) : 0) + (JsV.Truthy(g("every")) ? JsV.NumOr0(g("throw")) : 0) + 0;
            JsNumBool gxAmp;
            double ampSum = amp(im["evName"]) + amp(g("evName")) + (au != null && au.amp.HasValue ? au.amp.Value : 0)
                + (gx != null ? (gx.TryGetValue("amp", out gxAmp) ? JsV.NumOr0(JsV.Box(gxAmp)) : 0) : 0);
            r.snipe = JsV.Int(snipe, "abilRaw.snipe");
            r.amp = JsV.Int(ampSum, "abilRaw.amp");
            var gu = g0 != null ? g0["u"] : null;
            r.u = JsV.Truthy(gu) ? gu as string : null;
            r.rob = AbOn(D, "rob") && any("rob");
            r.leech = AbOn(D, "leech") && (any("leech") || (au != null && au.leech == true));
            r.veil = AbOn(D, "veil") && any("veil");
            r.pact = AbOn(D, "pact") ? I("pact") : 0;
            r.bleed = AbOn(D, "bleed") ? I("bleed") : 0;
            return r;
        }

        // parseInt(숫자만 남긴 글) || 0
        static double ParseIntOr0(string digits)
        {
            if (digits.Length == 0) return 0;
            double v = 0;
            foreach (var ch in digits) v = v * 10 + (ch - '0');
            return v;
        }

        // 56–69 itemKept(it): 장착 아이템에서 잘린 능력 열쇠를 뺀 모습.
        //   JS는 IM_KEPT(모듈 전역 Map — JS 문맥이 사는 동안 비우지 않는다, 열쇠 it.id + "|" + it.item.id)에 처음 셈한 값을 두고 그 뒤로는 그것을 쓴다.
        //   셈은 C(it)(t.look을 따름)로 하지만, 열쇠마다 처음 셈하는 때는 늘 t.look이 없을 때다 — 아이템이 붙은 유닛은 resetTurn(look을 지우고 abilOf를 부름)을
        //   먼저 거치고(판 시작 · 턴마다 · 장착 · 기록기의 전투 앞), t.look을 거는 것은 전투 중 a2Redeem뿐이며 전투 중에 아이템을 새로 받는 [전리품]은
        //   look이 걸린 유닛(성상 — gift 없음)이 쓸 수 없다. 그래서 캐시 값 = 유닛 자기 카드 CARDS[it.id]로 셈한 값이고, 캐시가 얼마나 살든 같다.
        //   C#은 캐시를 두지 않고 그 값을 바로 셈한다(docs/unity/QUIRKS.md IM_KEPT 행 — 구원받은 유닛의 아이템 [투척]이 성상이 아니라 제 카드의 능력 칸을 따른다).
        public static AbSrc ItemKept(GameData D, CardInst it)
        {
            var im = ItemOf(D, it); if (im == null) return null;
            var cut = CardFns.UnitAbilSlots(D, D.CARDS[it.id], im).cut;
            if (cut.Count == 0) return AbSrc.Of(im);
            var gone = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sl in cut)
            {
                gone.Add(sl.k);
                if (sl.k == "throw") gone.Add("every");
                if (sl.k == "aura") gone.Add("auraG");
                if (sl.k == "evName") gone.Add("evText");
            }
            return AbSrc.Of(im, gone);
        }

        // 72
        public const int PIECE_MS = 460, WARD_MS = 300;

        // 74–79 fitPieces(list, tot)
        public static List<int> FitPieces(List<int> list, int tot)
        {
            var o = new List<int>(); int left = tot > 0 ? tot : 0;
            foreach (var v in list) { if (left <= 0) break; int x = Math.Min(v, left); if (x > 0) { o.Add(x); left -= x; } }
            if (left > 0) o.Add(left);
            return o;
        }

        // 73 · 80–85 abilPieceList(it, k): [유닛, 아이템, 마법(✦), 오라(◎)] 칸별 수치(0은 뺀다)
        public static List<int> AbilPieceList(GameData D, CardInst it, string k)
        {
            Func<AbSrc, double> val = k == "snipe"
                ? (Func<AbSrc, double>)(o => o != null && JsV.Truthy(o["every"]) ? JsV.NumOr0(o["throw"]) : 0)
                : (o => o != null ? JsV.NumOr0(o[k]) : 0);
            var t = it.t;
            var gx = t != null && t.gx.HasValue ? AbSrc.OfGx(t.gx.Value) : null;
            var list = new List<double> { val(AbSrc.Of(C(D, it).gift)), val(ItemKept(D, it)), val(gx) };
            if (k == "snipe" && t != null && t.au.HasValue && t.au.Value != null) list.Add(0);   // +t.au.snipe || 0 — Aura에 snipe 없음
            var o_ = new List<int>();
            foreach (var v in list) if (v > 0) o_.Add(JsV.Int(v, "abilPieceList." + k));
            return o_;
        }

        // 86–89 abilPieces(it, k, tot)
        public static List<int> AbilPieces(GameData D, CardInst it, string k, int? tot)
        {
            int n = tot ?? AbilOf(D, it).Num(k);
            return n > 0 ? FitPieces(AbilPieceList(D, it, k), n) : new List<int>();
        }

        // 90–92
        public static bool IsUnit(GameData D, CardInst it) { return it != null && C(D, it).type == "unit"; }
        public static bool IsSpell(GameData D, CardInst it) { return it != null && !IsUnit(D, it); }
        public static int Hit(int a, int d) { if (a < 0) a = 0; return a > d ? a - d : 0; }

        // 105–109 rollCoins(co) — 기준 커밋에서 부르는 곳 없음(옮겨만 둔다)
        public static List<CoinState> RollCoins(CombatCtx X, List<CoinDef> co)
        {
            var o = new List<CoinState>();
            if (co != null) foreach (var c in co) for (int i = 0; i < c.n; i++) o.Add(new CoinState { st = c.stat, v = c.v, heads = Flip(X) });
            return o;
        }

        // 112 pinModes(it): 유닛 카드 + 장착 아이템(겹치면 아이템)
        public static PinModes PinModesOf(GameData D, CardInst it)
        {
            var im = ItemOf(D, it);
            var pm = CardFns.PinModesOf(C(D, it));
            return im != null ? pm.Assign(CardFns.PinModesOf(im)) : pm;
        }

        // 114 pinBlocks(m, v)
        public static bool PinBlocks(string m, int v) { return m == "L" || (m == "U" && v < 0) || (m == "D" && v > 0); }

        // 116–124 printedStats(it)
        public static Stats PrintedStats(GameData D, CardInst it)
        {
            var c = C(D, it); var im = ItemOf(D, it);
            if (im != null && im.set != null) return new Stats { a = im.set.a, d = im.set.d, h = im.set.h };
            var s = new Stats { a = c.a + (im != null ? im.a : 0), d = c.d + (im != null ? im.d : 0), h = c.h + (im != null ? im.h : 0) };
            if (im != null && im.to != null) foreach (var k in im.to.KeyOrder) SetSt(s, k, CardFns.StatOf(im.to, k));
            if (it.mod != null)
            {
                var pm = PinModesOf(D, it);
                foreach (var kv in it.mod) if (!PinBlocks(pm.Get(kv.Key), kv.Value)) SetSt(s, kv.Key, St(s, kv.Key) + kv.Value);
            }
            return s;
        }

        // 125–137 baseStats(it, clean) — CRULES(JS 전역)는 매개변수로
        public static Stats BaseStats(GameData D, CardInst it, bool clean, MatchRules crules)
        {
            var im = ItemOf(D, it);
            var s = PrintedStats(D, it);
            if (crules != null && crules.defAll.HasValue && crules.defAll.Value != 0) s.d += crules.defAll.Value;
            if (crules != null && crules.hpAll.HasValue && crules.hpAll.Value != 0) s.h += crules.hpAll.Value;
            if (!clean)
            {
                // it.coins: 카드 인스턴스에 코인 칸이 없다(CardInst) — 늘 []
                if (it.item.HasValue && it.item.Value != null && it.item.Value.coins != null)
                    foreach (var k in it.item.Value.coins) if (k.heads.HasValue && k.heads.Value) SetSt(s, k.st, St(s, k.st) + k.v);
            }
            ClampPins(s, FloorOf(D, it));
            s.h = Math.Max(1, s.h);
            return s;
        }

        // 140–146 floorOf(it)
        public static Floor FloorOf(GameData D, CardInst it)
        {
            var pm = PinModesOf(D, it);
            var o = new Floor();
            if (!pm.Any) return o;
            var pr = PrintedStats(D, it);
            if (pm.a != null) o.a = PinBound(pm.a, pr.a);
            if (pm.d != null) o.d = PinBound(pm.d, pr.d);
            if (pm.h != null) o.h = PinBound(pm.h, pr.h);
            return o;
        }

        // 148 pinBound(m, v)
        public static FloorStat PinBound(string m, int v)
        {
            return new FloorStat
            {
                m = m, v = v,
                lo = m == "L" || m == "U" ? JsNullable<int>.Of(v) : JsNullable<int>.Null,
                hi = m == "L" || m == "D" ? JsNullable<int>.Of(v) : JsNullable<int>.Null,
            };
        }

        // 149–151 clampPins(s, P)
        public static void ClampPins(Stats s, Floor P)
        {
            if (P == null) return;
            foreach (var k in StatKeys) { var f = FloorAt(P, k); if (f == null) continue; SetSt(s, k, Clamp(St(s, k), f)); }
        }

        public static void ClampPins(UnitTurn t, Floor P)
        {
            if (P == null) return;
            foreach (var k in StatKeys) { var f = FloorAt(P, k); if (f == null) continue; SetSt(t, k, Clamp(St(t, k), f)); }
        }

        static int Clamp(int v, FloorStat f)
        {
            if (f.lo.HasValue && v < f.lo.Value) v = f.lo.Value;
            if (f.hi.HasValue && v > f.hi.Value) v = f.hi.Value;
            return v;
        }

        // 152 applyFloor(u)
        public static void ApplyFloor(CardInst u) { ClampPins(u.t, u.t.floor ?? new Floor()); }

        // 154–159 pinPass(X)
        public static void PinPass(CombatCtx X)
        {
            foreach (var p in X.P) foreach (var u in p.field)
                if (IsUnit(X.D, u) && u.t != null && u.t.alive)
                {
                    ApplyFloor(u);
                    if (HpLeft(u) <= 0) { u.t.alive = false; LgDeath(X, u); }
                }
        }

        // ---------- 스탯 열쇠(a · d · h …)로 읽고 쓰기 ----------
        static readonly string[] StatKeys = { "a", "d", "h" };

        static FloorStat FloorAt(Floor f, string k)
        {
            switch (k) { case "a": return f.a; case "d": return f.d; case "h": return f.h; }
            return null;
        }

        static void SetFloorAt(Floor f, string k, FloorStat v)
        {
            switch (k) { case "a": f.a = v; return; case "d": f.d = v; return; case "h": f.h = v; return; }
            throw new ArgumentException("floor stat " + k);
        }

        public static int St(Stats s, string k)
        {
            switch (k) { case "a": return s.a; case "d": return s.d; case "h": return s.h; }
            throw new ArgumentException("stat " + k);
        }

        public static void SetSt(Stats s, string k, int v)
        {
            switch (k) { case "a": s.a = v; return; case "d": s.d = v; return; case "h": s.h = v; return; }
            throw new ArgumentException("stat " + k);
        }

        public static int St(UnitTurn t, string k)
        {
            switch (k) { case "a": return t.a; case "d": return t.d; case "h": return t.h; case "ward": return t.ward; case "thorns": return t.thorns; }
            throw new ArgumentException("t stat " + k);
        }

        public static void SetSt(UnitTurn t, string k, int v)
        {
            switch (k) { case "a": t.a = v; return; case "d": t.d = v; return; case "h": t.h = v; return; case "ward": t.ward = v; return; case "thorns": t.thorns = v; return; }
            throw new ArgumentException("t stat " + k);
        }
    }

    // abilOf(it)의 결과(engine.js 44–52 객체). 수치 능력은 int(정수가 아니면 abilRaw가 던진다), 있음/없음은 bool, u는 유니크 열쇠(없으면 null)
    public sealed class Abil
    {
        public bool shield, shred, crit, chain, ranged, magic, swell, conduct, bash, taunt, purify, firm, mesmer;
        public bool huntfire, riposte, overload, devour, drain, flow, judge, sentry, mark, rob, leech, veil;
        public int ward, thorns, aura, arcane, heal, calm, tidal, ignite, farmor, shock, regen, snipe, amp, pact, bleed;
        public string u;

        // abilOf 34: ab[k] = typeof ab[k] === "number" ? 0 : false
        public void Off(string k)
        {
            switch (k)
            {
                case "shield": shield = false; break; case "shred": shred = false; break; case "crit": crit = false; break;
                case "chain": chain = false; break; case "ranged": ranged = false; break; case "magic": magic = false; break;
                case "swell": swell = false; break; case "conduct": conduct = false; break; case "bash": bash = false; break;
                case "taunt": taunt = false; break; case "purify": purify = false; break; case "firm": firm = false; break;
                case "mesmer": mesmer = false; break; case "huntfire": huntfire = false; break; case "riposte": riposte = false; break;
                case "overload": overload = false; break; case "devour": devour = false; break; case "drain": drain = false; break;
                case "flow": flow = false; break; case "judge": judge = false; break; case "sentry": sentry = false; break;
                case "mark": mark = false; break; case "rob": rob = false; break; case "leech": leech = false; break; case "veil": veil = false; break;
                case "ward": ward = 0; break; case "thorns": thorns = 0; break; case "aura": aura = 0; break; case "arcane": arcane = 0; break;
                case "heal": heal = 0; break; case "calm": calm = 0; break; case "tidal": tidal = 0; break; case "ignite": ignite = 0; break;
                case "farmor": farmor = 0; break; case "shock": shock = 0; break; case "regen": regen = 0; break; case "snipe": snipe = 0; break;
                case "amp": amp = 0; break; case "pact": pact = 0; break; case "bleed": bleed = 0; break;
                default: throw new ArgumentException("abil key " + k);
            }
        }

        // ab[k] === true || ab[k] > 0 — ABIL_KEY 열쇠 하나가 켜져 있나(천족 a2HasAbil · a2Scale)
        public bool On(string k)
        {
            switch (k)
            {
                case "shield": return shield; case "shred": return shred; case "crit": return crit; case "chain": return chain;
                case "ranged": return ranged; case "magic": return magic; case "swell": return swell; case "conduct": return conduct;
                case "bash": return bash; case "taunt": return taunt; case "purify": return purify; case "firm": return firm;
                case "mesmer": return mesmer; case "huntfire": return huntfire; case "riposte": return riposte; case "overload": return overload;
                case "devour": return devour; case "drain": return drain; case "flow": return flow; case "judge": return judge;
                case "sentry": return sentry; case "mark": return mark; case "rob": return rob; case "leech": return leech; case "veil": return veil;
            }
            return Num(k) > 0;
        }

        // 수치 능력 하나(abilPieces의 abilOf(it)[k])
        public int Num(string k)
        {
            switch (k)
            {
                case "ward": return ward; case "thorns": return thorns; case "aura": return aura; case "arcane": return arcane;
                case "heal": return heal; case "calm": return calm; case "tidal": return tidal; case "ignite": return ignite;
                case "farmor": return farmor; case "shock": return shock; case "regen": return regen; case "snipe": return snipe;
                case "amp": return amp; case "pact": return pact; case "bleed": return bleed;
            }
            throw new ArgumentException("numeric abil key " + k);
        }
    }
}
