using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Rng;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // ctx(P, ai, turn, rec, opts)의 opts. JS 전역으로 들어오던 것(판 난수 GRand · 판 규칙 CRULES)도 여기로 받는다.
    public sealed class CtxOpts
    {
        public double? seed;                         // opts.seed — JS 수(기록기의 seed는 2^32 아래 양수). mulberry32가 ToInt32로 받는다
        public OrderedMap<string, bool> over;        // opts.over — 다시 던진 코인 면("교전:uid:동전" → 앞면?)
        public MatchRules rules;                     // opts.rules(G.rules) → X.rules
        public MatchRules crules;                    // JS 전역 CRULES(setCombatRules) → X.CRULES. null이면 {}
        public Func<double> gameRand;                // JS 전역 RNG_GAME(GRand) → X.RNG_GAME(seed가 없으면 X.RNG)
    }

    // engine.js 281–326 (기준 커밋 b7deed93): ctx · brokeCard · fl · lg · lgDeath · step · recPush
    //   + 93–102 난수 · 판 규칙: RNG_GAME · RNG · CRULES · setCombatRules · mulberry32 · flip · resetRng
    public static partial class Engine
    {
        // 99 setCombatRules(r): CRULES = r || {} — C#에서는 전역이 없으므로 정한 값을 돌려주고, 부르는 곳이 CtxOpts.crules · ResetTurn에 넘긴다
        public static MatchRules SetCombatRules(MatchRules r) { return r ?? new MatchRules(); }

        // 100 mulberry32(a)
        public static Func<double> Mulberry32Of(double a) { return new Mulberry32(JsMath.ToInt32(a)).Next; }

        // 101 flip()
        public static bool Flip(CombatCtx X) { return X.RNG() < X.D.RULES.coinP; }

        // 102 resetRng(): RNG = RNG_GAME
        public static void ResetRng(CombatCtx X) { X.RNG = X.RNG_GAME; }

        // 282–286 ctx(P, ai, turn, rec, opts)
        public static CombatCtx Ctx(GameData D, Player[] P, int ai, int turn, List<Step> rec, CtxOpts opts)
        {
            opts = opts ?? new CtxOpts();
            var X = new CombatCtx { D = D, RNG_GAME = opts.gameRand, CRULES = opts.crules ?? new MatchRules() };
            X.RNG = opts.seed != null ? Mulberry32Of(opts.seed.Value) : X.RNG_GAME;
            X.P = P; X.ai = ai; X.turn = turn; X.rec = rec;
            X.floats = new List<(JsIntStr target, string text, string cls)>();
            X.logs = new List<(string text, string cls)>();
            X.direct = 0; X.broke = new[] { false, false }; X.broken = new List<BrokenCard>(); X.clashN = 0;
            X.defFix = new OrderedMap<int, List<ClashCoin>>();
            X.over = opts.over;
            X.rules = opts.rules ?? new MatchRules();
            X.toks = new OrderedMap<string, string>(); X.tokN = 0;
            X.deaths = new List<(string text, string cls)>();
            return X;
        }

        // 288 brokeCard(X, p, id, how)
        public static void BrokeCard(CombatCtx X, Player p, string id, string how) { if (X.rec != null) X.broken.Add(new BrokenCard { p = p.idx, id = id, how = how }); }

        // 289 fl(X, target, text, cls)
        public static void Fl(CombatCtx X, JsIntStr target, string text, string cls) { if (X.rec != null) X.floats.Add((target, text, cls)); }

        // 290 lg(X, text, cls)
        public static void Lg(CombatCtx X, string text, string cls = null) { if (X.rec != null) X.logs.Add((text, string.IsNullOrEmpty(cls) ? "" : cls)); }

        // 293 lgDeath(X, u)
        public static void LgDeath(CombatCtx X, CardInst u) { if (X.rec != null) X.deaths.Add((C(X.D, u).name + " 쓰러짐", "bad")); }

        // 294–314 step(X, fx, dur): 오라를 다시 세고(기록이 없어도), 기록이 있으면 한 수 남긴다
        public static void Step(CombatCtx X, Fx fx, int dur)
        {
            RareAuraSync(X);
            if (X.rec == null) return;
            var pend = X.auraFx != null && X.auraFx.Count > 0 ? X.auraFx : null;
            if (pend == null) { RecPush(X, fx, dur, null); return; }
            bool now = X.casting == 0 && fx.reveal == null && string.IsNullOrEmpty(fx.spell) && fx.spellCoin == null;
            var live = new HashSet<int>();
            foreach (var p in X.P) foreach (var it in p.field) if (IsUnit(X.D, it) && it.t != null && it.t.alive) live.Add(it.uid);
            var show = new List<AuraNote>();
            if (now) foreach (var n in pend) if (live.Contains(n.uid) && n.d != null && n.d.Count > 0) show.Add(n);
            RecPush(X, fx, dur, now && show.Count == 0 ? null : pend);
            if (!now) return;
            X.auraFx = new List<AuraNote>();
            if (show.Count == 0) return;
            foreach (var n in show) Fl(X, n.uid, AuraFloatText(n.d), "aura");
            var parts = new List<string>();
            foreach (var n in show)
            {
                var names = new List<string>();
                foreach (var b in n.by) { var x = "[" + b.nm + "]"; if (!names.Contains(x)) names.Add(x); }
                var by = string.Join(" ", names);
                var ft = AuraFloatText(n.d);
                if (ft.StartsWith("오라 ", StringComparison.Ordinal)) ft = ft.Substring(3); else if (ft.StartsWith("오라", StringComparison.Ordinal)) ft = ft.Substring(2);   // ko-display 기록 글에서 떠오르는 글자의 "오라" 앞머리를 떼어 낸다(글 다듬기 — 규칙 값 아님)
                parts.Add("◎ " + (by.Length > 0 ? by : "오라") + " → " + n.name + " " + ft);
            }
            Lg(X, string.Join(" · ", parts), "good");
            var src = new List<int>();
            foreach (var n in show) foreach (var b in n.by) if (!src.Contains(b.u)) src.Add(b.u);
            var uids = new List<int>(); foreach (var n in show) uids.Add(n.uid);
            RecPush(X, new Fx { aura = uids, auraSrc = src }, 620, null);
        }

        // 316–323 recPush(X, fx, dur, sub): 기록 한 수. sub: 아직 보이지 않을 오라 몫(그 유닛 그림에서 t 차이를 빼고 t.au를 앞 값으로)
        public static void RecPush(CombatCtx X, Fx fx, int dur, List<AuraNote> sub)
        {
            var units = new OrderedMap<string, UnitTurn>();
            foreach (var p in X.P) foreach (var it in p.field) if (it != null && it.t != null) units[it.uid.ToString(System.Globalization.CultureInfo.InvariantCulture)] = it.t.Clone();
            if (sub != null) foreach (var n in sub)
            {
                UnitTurn t;
                if (!units.TryGetValue(n.uid.ToString(System.Globalization.CultureInfo.InvariantCulture), out t)) continue;
                if (n.tv != null) foreach (var kv in n.tv) SetSt(t, kv.Key, St(t, kv.Key) - kv.Value);
                t.au = n.prev != null ? JsNullable<Aura>.Of(n.prev.Clone()) : JsNullable<Aura>.Null;
            }
            var logs = new List<(string text, string cls)>(X.logs); logs.AddRange(X.deaths);
            var players = new List<SnapPlayer>();
            foreach (var p in X.P)
            {
                var field = new List<int?>();
                foreach (var i in p.field) field.Add(i != null ? i.uid : (int?)null);
                players.Add(new SnapPlayer
                {
                    field = field, life = p.life, crystals = new List<string>(p.crystals), burn = new List<string>(p.burn),
                    fell = p.fell != null ? new List<string>(p.fell) : new List<string>(), reload = p.reload, bonus = p.bonus, light = p.light,
                });
            }
            var toks = new OrderedMap<string, string>(); foreach (var kv in X.toks) toks[kv.Key] = kv.Value;
            X.rec.Add(new Step { fx = fx.Copy(), dur = dur != 0 ? dur : 450, floats = X.floats, logs = logs, snap = new Snap { players = players, units = units, toks = toks } });
            X.floats = new List<(JsIntStr target, string text, string cls)>(); X.logs = new List<(string text, string cls)>(); X.deaths = new List<(string text, string cls)>();
        }
    }
}
