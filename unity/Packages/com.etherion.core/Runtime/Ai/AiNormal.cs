using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Ai
{
    // game.js 15–16 · 703–834 · 936–940 (기준 커밋 b7deed93): 컴퓨터 '보통' — unitValue · bestHost · aiCrystalPlan · spellGain · negateHope ·
    // aiPrep(유닛 정렬 826–831까지) · aiMulligan.
    //   - 난수는 판 난수(m.GRand — JS GRand)만, JS와 같은 차례 · 횟수로 쓴다. 마법을 미리 굴리는 전투(spellGain)는 제 시드의 엔진 난수(X.RNG)만 쓴다.
    //   - aiPrep은 JS에서 async지만 기다림(render · T)은 연출뿐이다 — 헤드리스(speed 0)의 T는 곧 풀리고, 판이 하나라 G !== myG가 참일 일이 없다. C#은 동기식.
    //   - 계략 마법의 값(handSpellValue 380 · HAND_OPS의 ai)은 MatchFlow.HandSpellValue. 어려움(p.ai === "hard")은 AiHard(Task 15).
    public sealed class AiNormal : IMoveSource
    {
        // 15 AI_NOISE: 컴퓨터 판단의 흔들림('보통') · 16 AI_THRESHOLD: 이 값보다 낮은 수는 두지 않음
        public const double AI_NOISE = 0.9, AI_THRESHOLD = 0.8;
        // 741–743 AI_SPELL_SEEDS(마법 하나를 칸마다 굴려 보는 횟수) · AI_SPELL_BONUS · AI_SPELL_MIN
        public const int AI_SPELL_SEEDS = 4;
        public const double AI_SPELL_BONUS = 3, AI_SPELL_MIN = 0.1;
        // 776 AI_NEGATE { v, more, ahead }
        public const double AI_NEGATE_V = 0.9, AI_NEGATE_MORE = 0.25;
        public static readonly IReadOnlyList<double> AI_NEGATE_AHEAD = Array.AsReadOnly(new[] { 1, 0.55, 0.3, 0.15 });

        public void Mulligan(Match m, Player p) { AiMulligan(m, p); }
        public void Prep(Match m, Player p) { AiPrep(m, p); }
        // coinClash의 컴퓨터 판단(game.js 1977–2019). 헤드리스(Headless.Play)는 컴퓨터에게 묻지 않는다(R13) — 실제로 대전하는 화면만
        public bool Reflip(Match m, Player p, CoinAsk ask) { return MatchFlow.AiWantsReflip(m, p, ask); }

        // 비교값(실수)의 부호 — JS 정렬은 비교값 > 0이면 b가 앞, NaN은 0으로 본다(AiHard도 쓴다)
        internal static int Sign(double d) { return d > 0 ? 1 : d < 0 ? -1 : 0; }

        // 704–710 unitValue(p, c, r): 환산 레벨 + 1:1 승률 보정 + 역할 보정
        public static double UnitValue(Player p, CardDef c, string r)
        {
            double w = c.w.HasValue && c.w.Value != 0 ? c.w.Value : 50;   // (c.w || 50)
            double v = c.lv + 0.5 * c.up + (w - 50) / 25;
            if (r == "def") v += (c.d * 0.4 + c.h * 0.1) - c.a * 0.1;
            else v += c.a * 0.1;
            return v * 0.9;
        }

        // 711–718 bestHost(p, c): 아이템을 받을 유닛(칸 번호와 함께), 없으면 null
        //   세트 아이템(c.item.set)은 레벨 2 이하 가운데 가장 낮은 유닛. 아니면 레벨 + 공격 × 0.1 − 잘리는 아이템 능력 × 2가 가장 큰 유닛(v3.84)
        public static (CardInst it, int s)? BestHost(Match m, Player p, CardDef c)
        {
            var D = m.D;
            var hs = MatchFlow.EquipHosts(m, p, c); if (hs.Count == 0) return null;
            if (c.item.set != null)
            {
                var low = hs.FindAll(x => Engine.C(D, x.it).lv <= 2);
                JsSort.Stable(low, (a, b) => Engine.C(D, a.it).lv - Engine.C(D, b.it).lv);
                return low.Count > 0 ? low[0] : ((CardInst, int)?)null;
            }
            Func<CardInst, int> cutN = it => CardFns.UnitAbilSlots(D, Engine.C(D, it), c.item).cut.Count;
            Func<(CardInst it, int s), double> sc = x => Engine.C(D, x.it).lv + Engine.C(D, x.it).a * 0.1 - cutN(x.it) * 2;
            JsSort.Stable(hs, (a, b) => Sign(sc(b) - sc(a)));
            return hs[0];
        }

        // 719–737 aiCrystalPlan(p): 이번에 결정화할 핸드 카드(uid). 문턱은 턴 에테르 기준(판 난수로 — 서버 검산)
        public static List<int> AiCrystalPlan(Match m, Player p)
        {
            var R = m.D.RULES;
            int cr = p.crystals.Count;
            if (cr >= R.maxCrystals || p.hand.Count <= 2) return new List<int>();
            int up = MatchFlow.UpkeepOf(m, p);
            int @base = cr + R.essence - 1;
            int want = @base < 5 ? 1 : @base < 7 ? (m.GRand() < 0.7 ? 1 : 0) : (m.GRand() < 0.3 ? 1 : 0);
            if (MatchFlow.Ether(m, p) < 0 || up >= @base) want = 1;
            want = Math.Min(Math.Min(want, MatchFlow.CrysLeft(p)), Math.Min(R.maxCrystals - cr, p.hand.Count - 2));
            if (want <= 0) return new List<int>();
            int after = MatchFlow.Ether(m, p) + want;
            Func<CardInst, double> prio = it =>
            {
                var c = Engine.C(m.D, it); int cost = CardFns.CardCost(c);
                if (cost > after + 2) return 6 + cost;
                if (cost > after) return 2;
                return 3 - c.lv / 3.0;
            };
            var jit = new Dictionary<int, double>();   // 카드마다 한 번(핸드 차례로) — 정렬 비교마다 굴리지 않는다
            foreach (var it in p.hand) jit[it.uid] = m.GRand() - 0.5;
            var L = new List<CardInst>(p.hand);
            JsSort.Stable(L, (a, b) => Sign(prio(b) - prio(a) + jit[b.uid] - jit[a.uid]));
            var r = new List<int>();
            for (int i = 0; i < want && i < L.Count; i++) r.Add(L[i].uid);
            return r;
        }

        // 744–771 spellGain(p, hit): 마법(hit)을 내 전장의 카드 사이 자리(0 = 맨 앞 … 맨 뒤 다음)마다 끼워 전투를 미리 굴려,
        //   가장 이득인 자리와 이득(마법 없을 때와 같은 시드로 견준 점수 차 + [무효] 어림)을 구한다. 빈 칸이 없으면 null.
        //   시드: sb = (GRand() × 1e9) >>> 0, seeds[i] = (sb + i × 7919) >>> 0 — 판 난수는 sb 한 번만. 상대 마법은 모르는 것으로(cloneSide).
        //   JS는 끝에 resetRng() — C#의 엔진 난수는 굴린 전투(X)마다 따로라 되돌릴 전역이 없다.
        public static (double v, int s)? SpellGain(Match m, Player p, CardInst hit)
        {
            var D = m.D;
            int hide = MatchFlow.Opp(m, p).idx;   // 상대 마법은 뒷면이라 모른다
            uint sb = JsMath.ToUint32(m.GRand() * 1e9);
            var seeds = new uint[AI_SPELL_SEEDS];
            for (int i = 0; i < AI_SPELL_SEEDS; i++) seeds[i] = JsMath.ToUint32(sb + i * 7919.0);
            var crules = Engine.SetCombatRules(m.rules);
            Func<double> run = () =>
            {
                double s = 0;
                foreach (var seed in seeds)
                {
                    var before = new List<Player>();
                    foreach (var q in m.players) before.Add(Engine.CloneSide(D, q, q.idx == hide));
                    var P = new Player[before.Count];
                    for (int j = 0; j < P.Length; j++) P[j] = before[j].Clone();
                    Engine.RunCombatCore(Engine.Ctx(D, P, m.attacker, m.turn, null, new CtxOpts { seed = seed, rules = m.rules, crules = crules, gameRand = m.GRand }));
                    s += Engine.EvalScore(D, before, P, p.idx);
                }
                return s / seeds.Length;
            };
            double @base = run();
            (double v, int s)? best = null;
            var f0 = p.field; var xs = f0.FindAll(x => x != null);
            if (xs.Count < f0.Count)
                for (int s = 0; s <= xs.Count; s++)
                {
                    var f = new List<CardInst>(xs); f.Insert(s, hit);
                    while (f.Count < f0.Count) f.Add(null);
                    p.field = f;
                    int ahead = 0; for (int i = 0; i < s; i++) if (Engine.IsUnit(D, xs[i])) ahead++;
                    double v = run() - @base + NegateHope(m, p, Engine.C(D, hit), ahead);   // v3.32 [무효]는 미리 굴려서는 보이지 않는다
                    p.field = f0;
                    if (best == null || v > best.Value.v) best = (v, s);
                }
            return best;
        }

        // 777–785 negateHope(p, c, ahead): [무효] 마법(내 공격 턴)의 어림값 — 상대가 방어 마법을 낼 만한지(핸드 장수 · 에테르)와
        //   내 유닛 ahead기 뒤에 놓으면 그만큼 줄인다(docs/COUNTERSPELLS_v3.32.md)
        public static double NegateHope(Match m, Player p, CardDef c, int ahead)
        {
            OpDef ng = null;
            if (c.ops != null) foreach (var op in c.ops) if (op.op == "negate") { ng = op; break; }
            if (ng == null || m.attacker != p.idx) return 0;
            var o = MatchFlow.Opp(m, p);
            if (o.hand.Count == 0) return 0;
            int e = MatchFlow.Ether(m, o) + (MatchFlow.CrysLeft(o) > 0 && o.crystals.Count < m.D.RULES.maxCrystals ? 1 : 0);
            int n = ng.n != 0 ? ng.n : 1;
            double hope = AI_NEGATE_V * Math.Min(1, o.hand.Count / 4.0) * (e >= 2 ? 1 : 0.3);
            return hope * (1 + AI_NEGATE_MORE * (n - 1)) * AI_NEGATE_AHEAD[Math.Min(ahead, AI_NEGATE_AHEAD.Count - 1)];
        }

        // 786–834 aiPrep(p): 결정화 → (전장이 꽉 찼으면) 약한 유닛 소각 → 낼 수를 열 번까지 고른다 → 유닛 순서 → 유지비 정산.
        //   행동은 기록하는 감싸개(MatchFlow.Act* — JS 전역 actCrystal …)로 둔다. 기다림(render · T)은 옮기지 않는다.
        public static void AiPrep(Match m, Player p)
        {
            var D = m.D; string r = MatchFlow.Role(m, p);
            foreach (var uid in AiCrystalPlan(m, p)) MatchFlow.ActCrystal(m, p, uid);
            // 전장이 꽉 찼고 핸드에 훨씬 강한 유닛이 있으면 약한 유닛을 소각
            if (!p.field.Contains(null))
            {
                var ws = new List<(CardInst it, int s)>();
                for (int s = 0; s < p.field.Count; s++) if (Engine.IsUnit(D, p.field[s])) ws.Add((p.field[s], s));
                JsSort.Stable(ws, (a, b) => Sign(Engine.UnitWorth(D, a.it) - Engine.UnitWorth(D, b.it)));
                var bs = new List<CardDef>();
                foreach (var it in p.hand) { var c = Engine.C(D, it); if (c.type == "unit" && CardFns.CardCost(c) <= MatchFlow.Ether(m, p)) bs.Add(c); }
                JsSort.Stable(bs, (a, b) => b.lv - a.lv);
                if (ws.Count > 0 && bs.Count > 0 && bs[0].lv >= Engine.UnitWorth(D, ws[0].it) + 3) MatchFlow.ActBurnField(m, p, ws[0].s);
            }
            for (int n = 0; n < 10; n++)
            {
                var opts = new List<Opt>();
                foreach (var it in p.hand)
                {
                    var c = Engine.C(D, it);
                    if (MatchFlow.CanPlay(m, p, c) != null) continue;
                    if (c.type == "unit")
                    {
                        // 유지비를 감당할 수 있을 때만
                        if (c.up != 0 && MatchFlow.UpkeepOf(m, p) + c.up > MatchFlow.EtherTotal(m, p) - p.reload - 1) continue;
                        opts.Add(new Opt { it = it, kind = "unit", v = UnitValue(p, c, r) });
                    }
                    else if (c.type == "item")
                    {
                        var h = BestHost(m, p, c); if (h == null) continue;
                        opts.Add(new Opt { it = it, kind = "item", s = h.Value.s, v = c.lv * 1.05 + (Engine.C(D, h.Value.it).lv <= 2 && c.item.set == null ? 0.3 : 0) });
                    }
                    else if (c.type == "hand")
                    {
                        if (c.cost != null && c.cost.life != 0 && p.life <= c.cost.life + 4) continue;
                        double v = MatchFlow.HandSpellValue(m, p, c); if (v <= 0) continue;
                        opts.Add(new Opt { it = it, kind = "hand", v = Math.Min(v, c.lv + 1.5) });
                    }
                    else
                    {
                        var g = SpellGain(m, p, it); if (g == null || g.Value.v < AI_SPELL_MIN) continue;   // v3.24.4 헛마법은 내지 않는다
                        opts.Add(new Opt { it = it, kind = "spell", s = g.Value.s, v = g.Value.v * 1.1 + AI_SPELL_BONUS - (c.cost.life) * 0.15 });
                    }
                }
                foreach (var o in opts) o.score = o.v + (m.GRand() * 2 - 1) * AI_NOISE;   // v3.40 판 시드로
                JsSort.Stable(opts, (a, b) => Sign(b.score - a.score));
                var top = opts.Count > 0 ? opts[0] : null;
                if (top == null || top.score < AI_THRESHOLD) break;
                if (top.kind == "item") MatchFlow.ActEquip(m, p, top.it.uid, top.s.Value);
                else MatchFlow.ActPlace(m, p, top.it.uid, top.kind == "spell" ? top.s : (int?)null);
            }
            // 826–831 유닛 순서: 공격이면 강한 유닛을 앞으로, 방어면 단단한 유닛을 앞으로. 마법 칸은 그대로 둔다(오라는 다시 세지 않는다 — JS와 같음)
            var unitSlots = new List<int>();
            for (int s = 0; s < p.field.Count; s++) if (Engine.IsUnit(D, p.field[s])) unitSlots.Add(s);
            var us = unitSlots.ConvertAll(s => p.field[s]);
            Func<CardInst, double> key = it => r == "atk" ? it.t.a * 2 + Engine.HpLeft(it) * 0.3 : it.t.d * 2 + Engine.HpLeft(it);
            JsSort.Stable(us, (a, b) => Sign(key(b) - key(a)));
            for (int i = 0; i < unitSlots.Count; i++) p.field[unitSlots[i]] = us[i];
            MatchFlow.SettleUpkeep(m, p);
        }

        // aiPrep의 수 하나 { it, kind, s, v, score }
        sealed class Opt
        {
            public CardInst it;
            public string kind;   // "unit" · "item" · "hand" · "spell"
            public int? s;        // 아이템 = 받을 유닛 칸, 마법 = 끼울 자리
            public double v, score;
        }

        // 936–940 aiMulligan(p): 레벨 6 이상을 덱에 되돌린다(어려움은 aiMulliganHard — AiHard)
        public static void AiMulligan(Match m, Player p)
        {
            var back = new List<int>();
            foreach (var it in p.hand) if (Engine.C(m.D, it).lv >= 6) back.Add(it.uid);
            if (back.Count > 0) MatchFlow.Mulligan(m, p, back);
        }
    }
}
