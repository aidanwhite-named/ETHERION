using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 2732–2970 (기준 커밋 b7deed93): v3.95 천족 빛의 심판 · 성흔 — a2WoundLight · SPELL_OPS(2744: a2Judge · a2Wound) ·
    //   v3.95 엘프 혼란의 바람 — SPELL_OPS(2784: a3Confuse) ·
    //   v3.95 마족 [저주] — A1_CURSE · A1_DWARF · a1Curses · a1CurseList · a1Cursed · a1CurseOn · a1CurseWash · a1CurseTick · a1HandCurseIn · a1CurseSum ·
    //   a1MindEnd(Task 9가 먼저 옮김) · SPELL_OPS(2926: curse · a1Hellfire · a1Possess · a1Dominate).
    public static partial class Engine
    {
        // 2739–2743 a2WoundLight(X, u, v): [성흔] — hurt가 부른다. 이번 턴 성흔이 켜진 쪽 유닛이 실제로 잃은 체력만큼 [새벽빛]
        public static void A2WoundLight(CombatCtx X, CardInst u, int v)
        {
            if (X.a2Wound == null || !(v > 0)) return;
            var p = USideOf(X, u); int i = p != null ? Array.IndexOf(X.P, p) : -1;
            if (i >= 0 && X.a2Wound[i]) A2LightAdd(X, i, v, "성흔", u.uid);
        }

        // ---------- SPELL_OPS (2744) ----------

        // 2745–2771 a2Judge { n }: 아군 맨 앞 n기의 방어가 이번 턴 0이 되고, 깎기 전 방어의 합만큼 상대 대기열 맨 앞부터 체력을 깎는다
        //   (쓰러뜨리고 남은 몫은 다음 유닛에게, 보호막 · 가호에 막힌 몫은 사라진다). [저주 면역] 유닛은 깎이지 않고 셈에서도 빠진다
        static void A2Judge(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var me = X.P[caster]; var o = X.P[1 - caster];
            var A = Head(LiveUnits(D, me), op.n != 0 ? op.n : 2);
            if (A.Count == 0) { Fl(X, it.uid, "아군 없음", "miss"); Lg(X, "[빛의 심판] 방어를 바칠 아군이 없다", "sys"); return; }
            int pool = 0;
            foreach (var u in A)
            {
                int b = Math.Max(0, u.t.d);
                if (LockBlocks(X, u)) { Fl(X, u.uid, "저주 면역", "miss"); continue; }
                u.t.d = 0; ApplyFloor(u);
                int cut = b - Math.Max(0, u.t.d); pool += b;
                Fl(X, u.uid, cut != 0 ? "방어 0" : (u.t.floor.d != null ? D.T.PIN_KO[u.t.floor.d.m] + " 방어" : "방어 0"), cut != 0 ? "debuff" : b != 0 ? "shield" : "miss");
            }
            int amp = pool > 0 && AmpKind(C(D, it)) ? Amplify(D, me) : 0;
            int left = pool, ampLeft = amp;
            Lg(X, "[빛의 심판] 아군 " + string.Join(" · ", A.Select(u => C(D, u).name)) + "의 방어 " + pool + (amp != 0 ? " +증폭 " + amp : "") + " → 상대 맨 앞부터 체력 −" + left, "spell");
            if (left <= 0) return;
            Step(X, new Fx(), 300);
            foreach (var u in UEyeFilter(X, o, QueueOf(D, o)))
            {
                if (left <= 0) break;
                if (!u.t.alive) continue;
                if (ampLeft != 0) { left += AmpHit(X, u, ampLeft); ampLeft = 0; }
                int hp = HpLeft(u), got = Hurt(X, u, left, "심판");
                if (u.t.alive) break;
                left = Math.Max(0, got - hp);
            }
            Step(X, new Fx(), 300);
        }

        // 2772–2776 a2Wound: [성흔] 켬 — 이번 턴 이 마법 주인 쪽 아군 유닛이 실제로 잃은 체력만큼 [새벽빛](a2WoundLight)
        static void A2Wound(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            if (X.a2Wound == null) X.a2Wound = new[] { false, false };
            X.a2Wound[caster] = true;
            Fl(X, it.uid, "성흔", "buff");
            Lg(X, "[성흔] 이번 턴 아군 유닛이 잃은 체력만큼 새벽빛이 모인다", "sys");
        }

        // ---------- SPELL_OPS (2784) ----------

        // 2785–2794 a3Confuse { n }: 상대 맨 앞 n기의 방어와 남은 체력을 맞바꾼다(방어가 0이던 유닛은 쓰러진다).
        //   [저주 면역]은 방어가 내려갈 때(남은 체력 < 방어)만 막는다
        static void A3Confuse(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            var L = PickTargets(X, caster, "foe", Area("front", op.n != 0 ? op.n : 1), k);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            foreach (var u in L)
            {
                int d = u.t.d, h = HpLeft(u);
                if (u.t.@lock && h < d) { Fl(X, u.uid, "저주 면역", "miss"); continue; }
                SetStats(X, u, new StatNv { d = h, h = Math.Max(0, d) }, "혼란");
            }
            Lg(X, "[혼란의 바람] " + string.Join(" · ", L.Select(u => C(D, u).name + "(방 " + u.t.d + " · 체 " + Math.Max(0, HpLeft(u)) + ")")), "spell");
        }

        // 2820–2823 A1_CURSE: [저주] 아래 능력 — 이름(ko)과 칩 설명(tip). 차례 = JS 객체 글자 차례(for…in)
        public sealed class A1CurseKind
        {
            public readonly string kind, ko;
            public readonly Func<int, string> tip;
            public A1CurseKind(string kind, string ko, Func<int, string> tip) { this.kind = kind; this.ko = ko; this.tip = tip; }
        }
        public static readonly IReadOnlyList<A1CurseKind> A1_CURSE = Array.AsReadOnly(new[]
        {
            new A1CurseKind("fear", "공포", n => "공포 " + n + "\n다음 턴 전투가 시작될 때 공격 −" + n + " · 방어 −" + JsV.Int(Math.Ceiling(n / 3.0), "A1_CURSE.fear tip")
                + " (드워프는 방어 −1 더). 그 뒤 꺼진다.\n[저주] — [저주 면역]이면 걸리지 않고 [정화]로 씻긴다."),
            new A1CurseKind("plague", "역병", n => "역병 " + n + "\n다음 턴 전투가 시작될 때 이번 턴 특수능력이 모두 꺼진다." + (n >= 2 ? "\n꺼지면서 양옆 유닛에게 [역병 " + (n - 1) + "]이 옮는다." : "")
                + "\n[저주] — [저주 면역]이면 걸리지 않고 [정화]로 씻긴다."),
        });
        // A1_CURSE[kind] — 없으면 null
        public static A1CurseKind A1CurseOf(string kind)
        {
            foreach (var c in A1_CURSE) if (c.kind == kind) return c;
            return null;
        }

        // 2824 A1_DWARF
        public const string A1_DWARF = "B2";

        // 2825–2828 a1Curses(u): 걸린 저주 { kind: [{n, t, by}] } (없으면 빈 것)
        public static OrderedMap<string, List<KeepMark>> A1Curses(CardInst u)
        {
            var k = u != null && u.t != null ? u.t.keep : null;
            return k != null && k.curse.HasValue && k.curse.Value != null ? k.curse.Value : new OrderedMap<string, List<KeepMark>>();
        }

        // 2829–2833 a1CurseList(u): 칩 · 글 — 저주마다 { kind, n, ko } (A1_CURSE 차례)
        public sealed class A1CurseEntry { public string kind, ko; public int n; }
        public static List<A1CurseEntry> A1CurseList(CardInst u)
        {
            var c = A1Curses(u); var o = new List<A1CurseEntry>();
            foreach (var kd in A1_CURSE)
            {
                List<KeepMark> L; if (!c.TryGetValue(kd.kind, out L) || L == null) continue;
                foreach (var e in L) o.Add(new A1CurseEntry { kind = kd.kind, n = e.n, ko = kd.ko });
            }
            return o;
        }

        // 2834 a1Cursed(u): 저주가 걸려 있거나 이번 턴 발동했나
        public static bool A1Cursed(CardInst u) { return A1CurseList(u).Count > 0 || (u != null && u.t != null && u.t.cursed != null); }

        // 2835–2845 a1CurseOn(X, u, kind, n, by, cls): 저주 하나를 건다(keep.curse[kind]에 { n, t: 이번 턴, by }). [저주 면역]이면(내 쪽이 건 것 빼고) 막힌다
        public static bool A1CurseOn(CombatCtx X, CardInst u, string kind, int n, int? by, string cls)
        {
            var kd = kind != null ? A1CurseOf(kind) : null;
            if (u == null || u.t == null || !u.t.alive || !(n > 0) || kd == null) return false;
            string ko = kd.ko;
            if (u.t.@lock && !(by != null && X.P[by.Value] == USideOf(X, u)))
            {
                Fl(X, u.uid, "저주 면역", "miss"); Lg(X, "[저주 면역] " + C(X.D, u).name + "에게 [" + ko + " " + n + "]이 걸리지 않았다", "good"); return false;
            }
            var k = UK(u);
            if (!(k.curse.HasValue && k.curse.Value != null)) k.curse = new OrderedMap<string, List<KeepMark>>();   // k.curse = k.curse || {}
            var c = k.curse.Value;
            List<KeepMark> L; if (!c.TryGetValue(kind, out L) || L == null) { L = new List<KeepMark>(); c[kind] = L; }
            L.Add(new KeepMark { n = n, t = X.turn, by = by == null ? JsNullable<int>.Null : JsNullable<int>.Of(by.Value) });
            Fl(X, u.uid, ko + " " + n, "debuff curse" + (!string.IsNullOrEmpty(cls) ? " " + cls : ""));
            Lg(X, "[" + ko + " " + n + "] " + C(X.D, u).name + (cls == "spread" ? "에 역병이 옮았다" : "에게 저주가 걸렸다") + " — 다음 턴 전투가 시작될 때 발동", "sys");
            return true;
        }

        // 2846–2852 a1CurseWash(u): [정화] · [저주 면역] — 걸린 저주를 모두 지우고 지운 이름 목록을 돌려준다(빈 {}도 참이라 null로 바뀐다)
        public static List<string> A1CurseWash(CardInst u)
        {
            var k = u != null && u.t != null ? u.t.keep : null;
            if (k == null || !(k.curse.HasValue && k.curse.Value != null)) return new List<string>();
            var had = A1CurseList(u).ConvertAll(e => e.ko + " " + e.n);
            k.curse = JsNullable<OrderedMap<string, List<KeepMark>>>.Null;
            return had;
        }

        // 2853–2888 a1CurseTick(X, sweep): 전투가 시작될 때 — 지난 턴까지 걸린 저주가 발동하고 꺼진다(이번 턴 걸린 것은 남는다 — 빈 종류도 열쇠로 남는다).
        //   [공포 N] 공격 −N · 방어 −⌈N/3⌉(드워프 −1 더), [역병 N] 능력 끔 + N ≥ 2면 대기열 양옆에 [역병 N−1]
        public static void A1CurseTick(CombatCtx X, Action sweep)
        {
            var D = X.D;
            bool any = false;
            var spread = new List<(CardInst v, int n, int? by)>();
            foreach (var p in X.P)
            {
                var Q = QueueOf(D, p);
                foreach (var u in LiveUnits(D, p))
                {
                    var c = A1Curses(u); if (u.t.keep == null || !(u.t.keep.curse.HasValue && u.t.keep.curse.Value != null)) continue;
                    var due = new OrderedMap<string, List<KeepMark>>(); var left = new OrderedMap<string, List<KeepMark>>();
                    foreach (var kv in c)
                    {
                        var L = kv.Value ?? new List<KeepMark>();
                        due[kv.Key] = L.FindAll(e => e.t < X.turn); left[kv.Key] = L.FindAll(e => e.t >= X.turn);
                    }
                    bool has = false; foreach (var kv in due) if (kv.Value.Count > 0) { has = true; break; }
                    if (!has) continue;
                    bool anyLeft = false; foreach (var kv in left) if (kv.Value.Count > 0) { anyLeft = true; break; }
                    u.t.keep.curse = anyLeft ? JsNullable<OrderedMap<string, List<KeepMark>>>.Of(left) : JsNullable<OrderedMap<string, List<KeepMark>>>.Null;
                    if (u.t.cursed == null) u.t.cursed = new Cursed();
                    any = true;
                    List<KeepMark> dFear; due.TryGetValue("fear", out dFear);
                    int fear = 0; if (dFear != null) foreach (var e in dFear) fear += e.n;
                    if (fear > 0)
                    {
                        bool dwarf = C(D, u).group == A1_DWARF;
                        int da = Math.Min(fear, Math.Max(0, u.t.a)), dd = JsV.Int(Math.Ceiling(fear / 3.0), "a1CurseTick fear") + (dwarf ? 1 : 0);
                        Step(X, new Fx { tgt = u.uid }, 260);
                        Lg(X, "[공포 " + fear + "] " + C(D, u).name + "이(가) 공포에 질렸다 — 공격 −" + fear + " · 방어 −" + dd + (dwarf ? " (드워프 −1 더)" : ""), "bad");
                        if (da != 0) AddStat(X, u, "a", -da);
                        AddStat(X, u, "d", -dd);
                        u.t.cursed.fear = fear;
                    }
                    List<KeepMark> dPlague; due.TryGetValue("plague", out dPlague);
                    if (dPlague != null && dPlague.Count > 0)
                    {
                        A2Silence(X, u); u.t.cursed.plague = true;
                        Fl(X, u.uid, "역병 · 능력 꺼짐", "debuff curse");
                        Lg(X, "[역병] " + C(D, u).name + "의 특수능력이 이번 턴 꺼졌다", "bad");
                        int i = Q.IndexOf(u);
                        var nb = new List<CardInst>();   // [Q[i - 1], Q[i + 1]].filter(Boolean)
                        if (i - 1 >= 0 && i - 1 < Q.Count) nb.Add(Q[i - 1]);
                        if (i + 1 >= 0 && i + 1 < Q.Count) nb.Add(Q[i + 1]);
                        foreach (var e in dPlague) if (e.n >= 2) foreach (var v in nb) spread.Add((v, e.n - 1, e.by.IsNullish ? (int?)null : e.by.Value));
                    }
                }
            }
            foreach (var s in spread) A1CurseOn(X, s.v, "plague", s.n, s.by, "spread");
            if (any) { RareAuraSync(X); Step(X, new Fx(), 380); sweep(); }
        }

        // 2890–2897 a1HandCurseIn(it): 핸드에서 걸린 저주(it.hc)를 전장에 오른 유닛의 keep.curse로(t: −1 = 첫 전투에 발동, resetTurn이 부른다).
        //   keep.hcIn으로 한 번만. it.hc가 있으면(빈 것이어도) keep.curse는 적어도 {}가 된다
        public static void A1HandCurseIn(CardInst it)
        {
            if (it == null || it.hc == null || it.t == null) return;
            var k = UK(it);   // it.t.keep = it.t.keep || {}
            if (k.hcIn == true) return;
            k.hcIn = true;
            if (!(k.curse.HasValue && k.curse.Value != null)) k.curse = new OrderedMap<string, List<KeepMark>>();   // k.curse = k.curse || {}
            var c = k.curse.Value;
            foreach (var kv in it.hc)
            {
                if (A1CurseOf(kv.Key) == null || !(kv.Value > 0)) continue;
                List<KeepMark> L; if (!c.TryGetValue(kv.Key, out L) || L == null) { L = new List<KeepMark>(); c[kv.Key] = L; }
                L.Add(new KeepMark { n = kv.Value, t = -1, by = JsNullable<int>.Null });
            }
        }

        // 2899–2904 a1CurseSum(p): 컴퓨터 판단 — p의 유닛에 걸린 저주의 무게(공포 N × 0.5 · 역병 1 + (N−1) × 0.5)
        public static double A1CurseSum(GameData D, Player p)
        {
            double s = 0;
            foreach (var u in p.field)
            {
                if (!IsUnit(D, u) || u.t == null || !u.t.alive) continue;
                double t = 0; foreach (var e in A1CurseList(u)) t += e.kind == "fear" ? e.n * 0.5 : 1 + (e.n - 1) * 0.5;
                s += t;
            }
            return s;
        }

        // 2907–2925 a1MindEnd(X): 정신 지배 · 그림자 강탈로 데려온 유닛 — 살아남았으면 원래 주인의 전장 맨 뒤로(칸이 없으면 그대로 두어 흩어지게)
        public static void A1MindEnd(CombatCtx X)
        {
            var D = X.D;
            bool any = false;
            foreach (var p in X.P)
                foreach (var u in new List<CardInst>(p.field))   // p.field.slice()
                {
                    if (!IsUnit(D, u) || u.t == null || !u.t.alive || !(u.t.mind.HasValue && u.t.mind.Value.Truthy)) continue;
                    Player o = null;
                    if (u.from.HasValue) foreach (var q in X.P) if (q.idx == u.from.Value) { o = q; break; }
                    if (o == null || o == p) continue;
                    string nm = u.t.mind.Value.IsString ? u.t.mind.Value.Str : "정신 지배";
                    var xs = o.field.FindAll(c => c != null);
                    if (xs.Count >= D.RULES.slots) { Lg(X, "[" + nm + "] " + C(D, u).name + "이(가) 돌아갈 칸이 없어 흩어졌다", "sys"); continue; }
                    int at = p.field.IndexOf(u); if (at >= 0) p.field[at] = null;
                    var mine = p.field.FindAll(c => c != null); while (mine.Count < D.RULES.slots) mine.Add(null); p.field = mine;
                    xs.Add(u); while (xs.Count < D.RULES.slots) xs.Add(null); o.field = xs;
                    u.from = JsNullable<int>.Null; u.tokTemp = false; u.t.stolen = false; u.t.mind = false;
                    Fl(X, u.uid, nm == "정신 지배" ? "정신 돌아옴" : "돌아감", "heal");
                    Lg(X, nm == "정신 지배" ? "[정신 지배] " + C(D, u).name + "이(가) 정신을 차리고 " + o.name + "의 전장 맨 뒤로 돌아갔다" : "[" + nm + "] " + C(D, u).name + "이(가) " + o.name + "의 전장 맨 뒤로 돌아갔다", "sys");
                    any = true;
                }
            if (any) Step(X, new Fx(), 420);
        }

        // ---------- SPELL_OPS (2926) ----------

        // 2927–2931 curse { side, area, kind, n }: 그 범위에 [공포 n] / [역병 n]
        static void Curse(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = PickTargets(X, caster, Or(op.side, "foe"), op.area ?? Area("front", 1), k);
            if (L.Count == 0) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            foreach (var u in L) A1CurseOn(X, u, op.kind, op.n, caster, null);
        }

        // 2932–2943 a1Hellfire: 방어가 가장 높은 상대 유닛 1기(같으면 앞)의 방어 D가 −D가 되고 체력 −D(방어 무시 · 증폭 더함).
        //   [저주 면역]이면 방어는 그대로 · 피해는 들어간다. D가 0 이하면 불이 붙지 않는다
        static void A1Hellfire(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var Dd = X.D; var F = X.P[1 - caster];
            var S = LiveUnits(Dd, F); JsSort.Stable(S, (a, b) => { int c = b.t.d - a.t.d; return c != 0 ? c : ColOf(F, a) - ColOf(F, b); });
            var u = First(UEyeFilter(X, F, S));
            if (u == null) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            int D = u.t.d;
            if (!(D > 0)) { Fl(X, u.uid, "불이 붙지 않음", "miss"); Lg(X, "[지옥불] " + C(Dd, u).name + "은(는) 방어가 없어 지옥불이 붙지 않았다", "sys"); return; }
            int amp = AmpKind(C(Dd, it)) ? Amplify(Dd, X.P[caster]) : 0;
            Lg(X, "[지옥불] " + C(Dd, u).name + "의 방어 " + D + "가 불길이 되었다 — 방어 " + D + " → −" + D + ", 체력 −" + D + (amp != 0 ? " +증폭 " + amp : ""), "spell");
            if (u.t.@lock) Fl(X, u.uid, "저주 면역", "miss"); else { u.t.d = -D; ApplyFloor(u); Fl(X, u.uid, "⛨ " + u.t.d, "debuff"); }
            Hurt(X, u, D + AmpHit(X, u, amp), "지옥불");
        }

        // 2944–2957 a1Possess: 남은 체력이 가장 높은 상대 유닛 1기의 남은 체력이, 전장(양쪽)에서 레벨이 가장 낮은 다른 유닛의 남은 체력이 된다(더 낮을 때만).
        //   [저주 면역]이면 막힌다
        static void A1Possess(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var F = X.P[1 - caster];
            var S = LiveUnits(D, F); JsSort.Stable(S, (a, b) => { int c = HpLeft(b) - HpLeft(a); return c != 0 ? c : ColOf(F, a) - ColOf(F, b); });
            var u = First(UEyeFilter(X, F, S));
            if (u == null) { Fl(X, it.uid, "대상 없음", "miss"); return; }
            var all = new List<CardInst>(); foreach (var p in X.P) all.AddRange(LiveUnits(D, p));
            all = all.FindAll(v0 => v0 != u);
            JsSort.Stable(all, (a, b) => { int c = C(D, a).lv - C(D, b).lv; return c != 0 ? c : HpLeft(a) - HpLeft(b); });
            var rf = First(all);
            if (rf == null) { Fl(X, u.uid, "빙의할 혼 없음", "miss"); return; }
            if (u.t.@lock) { Fl(X, u.uid, "저주 면역", "miss"); Lg(X, "[저주 면역] " + C(D, u).name + "은(는) 빙의되지 않았다", "good"); return; }
            int v = HpLeft(rf);
            if (HpLeft(u) <= v) { Fl(X, u.uid, "빙의 · 그대로", "miss"); Lg(X, "[빙의] " + C(D, u).name + "의 체력이 이미 " + C(D, rf).name + "(L" + C(D, rf).lv + ")의 체력 " + v + " 이하다", "sys"); return; }
            Lg(X, "[빙의] " + C(D, rf).name + "(L" + C(D, rf).lv + ")의 혼이 " + C(D, u).name + "에 깃들었다 — 남은 체력 " + HpLeft(u) + " → " + v, "spell");
            SetStats(X, u, new StatNv { h = v }, "빙의");
        }

        // 2958–2968 a1Dominate { lv }: [저주]가 든(걸려 있거나 이번 턴 발동한) 상대 유닛, 또는 레벨 lv 이하인 상대 유닛 가운데 공격이 가장 높은 1기를
        //   이번 턴 내 전장 맨 뒤로 데려온다(stealCard — 살아남으면 a1MindEnd가 돌려보낸다). [굳건] · [저주 면역]은 막는다
        static void A1Dominate(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var F = X.P[1 - caster]; int lv = op.Has("lv") ? op.lv : 3;   // op.lv == null ? 3 : op.lv
            var S = LiveUnits(D, F).FindAll(u0 => A1Cursed(u0) || C(D, u0).lv <= lv);
            JsSort.Stable(S, (a, b) => { int c = b.t.a - a.t.a; if (c != 0) return c; c = C(D, b).lv - C(D, a).lv; return c != 0 ? c : ColOf(F, a) - ColOf(F, b); });
            var u = First(UEyeFilter(X, F, S));
            if (u == null) { Fl(X, it.uid, "대상 없음", "miss"); Lg(X, "[정신 지배] [저주]가 들었거나 레벨 " + lv + " 이하인 상대 유닛이 없다", "sys"); return; }
            if (u.t.@lock) { Fl(X, u.uid, "저주 면역", "miss"); Lg(X, "[저주 면역] " + C(D, u).name + "은(는) 지배되지 않았다", "good"); return; }
            bool before = F.field.Contains(u);
            StealCard(X, caster, it, u);
            if (before && !F.field.Contains(u)) { u.t.mind = true; Fl(X, u.uid, "정신 지배", "debuff curse"); }
        }
    }
}
