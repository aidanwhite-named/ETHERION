using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Ai
{
    // aihard.js의 수 하나 { kind, it, at | s } (+ 짝지어 본 값 pv). 열쇠 이름 = JS 그대로.
    //   kind "unit" · "spell": 손의 카드 it를 전장 카드 사이 at번째(0 = 맨 앞)에 · "item": 아이템 카드 it를 s칸 유닛에게 ·
    //   "move": s가 아니라 from → to(hardApply 152–155만 안다 — hardOptions는 만들지 않는다)
    public sealed class HardOpt
    {
        public string kind;
        public CardInst it;
        public int at, s, from, to;
        public double v;
        public double? pv;   // 짝지어 본 값(304–320). 혼자 굴린 수는 없음(undefined)

        // Object.assign({}, a1, …)
        public HardOpt Copy() { return (HardOpt)MemberwiseClone(); }
    }

    // aihard.js 13–38 · 79–337 (기준 커밋 b7deed93): 컴퓨터 '어려움' — 둘 수 있는 수를 하나하나 실제 판에 잠깐 두고 전투 엔진으로
    // 여러 번(같은 시드 묶음) 미리 굴려, 전투 뒤 판 값(hardState)이 가장 커지는 수를 고른다.
    //   - 굴리는 횟수는 생성자 값(sims, 기본 HARD.sims 10)만 쓴다. 생각 시간(40 hardYield · 42–76 THINK · HT · hardNow · hardLive · hardTimed ·
    //     hardSims · hardOver · hardBreath)은 옮기지 않는다: 헤드리스 · 검산 판(cfg.headless · speed 0 · verify)에서 hardTimed()는 거짓이라
    //     hardSims(K)는 늘 HARD.sims, hardOver()는 늘 거짓이고, 시각(hardNow)은 재기만 할 뿐 판단에 쓰이지 않는다.
    //   - 판 난수(m.GRand — JS GRand)는 준비 처음의 시드 한 번(258)과 둔 행동(셔플 · 계략 마법)이 JS와 같은 차례로 쓴다. 미리 굴리는 전투는
    //     제 시드의 엔진 난수(X.RNG = mulberry32)만 쓴다 — JS hardEval 끝의 resetRng()(109)는 되돌릴 전역이 C#에 없어 옮기지 않는다.
    //   - 미리 두기(hardApply)는 실제 판의 플레이어 · 카드를 바꿨다가 같은 참조 · 같은 값으로 되돌린다(Match.Clone이 아니다).
    //     굴리는 복제는 Engine.CloneSide → Player.Clone(JSON 왕복)으로 JS와 같은 자리에서.
    //   - aiPrepHard는 JS에서 async지만 기다림(render · T · hardYield)은 연출뿐이라 C#은 동기식(AiNormal과 같음).
    public sealed class AiHard : IMoveSource
    {
        // 13–38 HARD — 수 하나를 굴리는 횟수 · 판 값의 무게 · 문턱
        public static class HARD
        {
            public const int sims = 10;          // 수 하나를 굴려 보는 횟수
            public const double unitW = 1.0;     // 전투 뒤 남은 유닛 값(unitWorth)의 무게
            public const double lifeW = 0.5;     // 생명 1의 값
            public const int lowLife = 10;       // 생명이 이 아래로 내려가면 생명 값이 커진다
            public const double lowW = 0.5;      // 그 아래 생명 1당 더하는 값
            public const int win = 60;           // 이번 전투에서 상대 생명이 다하면 / 내가 다하면
            public const double handW = 0.9;     // 핸드 카드 한 장을 쓰는 값
            public const double upW = 0.35;      // 전장에 남는 유닛의 유지비 1당 깎는 값
            public const double reloadW = 0.8;   // 장전(다음 턴 에테르 −) 1
            public const double bonusW = 0.6;    // 직접 공격 보너스(맞은 쪽 다음 턴 에테르 +1)
            public const double spellBonus = 2;  // 쓸 만한 마법(굴려 본 이득 spellMin 이상)에 더해 주는 값
            public const double spellMin = 0.1;
            public const double minGain = 0.05;  // 이보다 덜 좋아지면 두지 않는다
            public const int upSlack = 1;        // 다음 턴 에테르 − 유지비가 이만큼은 남게
            public const int crysTo = 13;        // 결정 목표
            public const int keepHand = 2;       // 결정화하고도 핸드에 남길 장수
            public const int mullLv = 5;         // 멀리건: 이 레벨 이상은 되돌린다
            public const double spendW = 0.15;   // 에테르를 쓰는 값
            public static readonly double? handOpt = null;   // 핸드 카드를 남겨 둘 값(null이면 handW 하나로)
            public const double phantom = 0.5;   // 공격할 때 상대가 더 낼 '그림자' 유닛(값의 무게, 0 = 안 씀)
            public const int pairs = 5;          // 혼자서 이득인 수가 없을 때 짝지어 볼 위쪽 수의 개수(0 = 안 함)
            public const int shuf = 2;           // 지금 낼 만한 카드가 이 장수보다 적으면 셔플(0 = 안 함)
            public const int shufLife = 10;      // 셔플은 생명이 이보다 많을 때만
            public const double look2 = 0.4;     // 다음 턴 전투까지 한 번 더 굴려 섞는 비율
        }

        readonly int sims;

        // sims: 수 하나를 굴리는 횟수(JS HARD.sims — 헤드리스 · 서버 검산이 쓰는 고정 횟수). 실제 시간은 보지 않는다
        public AiHard(int sims = HARD.sims)
        {
            if (sims < 1) throw new ArgumentOutOfRangeException("sims", sims, "AiHard needs at least one simulation per move");
            this.sims = sims;
        }

        public void Mulligan(Match m, Player p) { AiMulliganHard(m, p); }
        public void Prep(Match m, Player p) { AiPrepHard(m, p, sims); }
        // 다시 던지기 판단은 '보통'과 같은 coinClash의 컴퓨터 쪽(game.js 1977–2019) — aihard.js에는 따로 없다. 헤드리스는 컴퓨터에게 묻지 않는다(R13)
        public bool Reflip(Match m, Player p, CoinAsk ask) { return MatchFlow.AiWantsReflip(m, p, ask); }

        // 79 hardLife(x): 생명의 값 — 낮을수록 1이 더 귀하고, 0 아래면 진 것
        public static double HardLife(int x) { return x < 0 ? -HARD.win : HARD.lifeW * x - HARD.lowW * Math.Max(0, HARD.lowLife - x); }

        // 81–87 hardState(P, me): 전투가 끝난 판의 값(me 기준) — 남은 유닛(그림자는 무게 phantom) · 생명 · 장전 · 보너스
        public static double HardState(GameData D, IList<Player> P, int me)
        {
            int o = 1 - me;
            Func<Player, double> board = q =>
            {
                double s = 0;
                foreach (var u in q.field)
                    s = s + (Engine.IsUnit(D, u) && u.t != null && u.t.alive
                        ? (Engine.UnitWorth(D, u) * HARD.unitW - Engine.C(D, u).up * HARD.upW) * (u.phantom == true ? HARD.phantom : 1) : 0);
                return s;
            };
            return board(P[me]) - board(P[o]) + HardLife(P[me].life) - HardLife(P[o].life)
                - HARD.reloadW * P[me].reload + HARD.reloadW * P[o].reload
                + HARD.bonusW * (P[me].bonus - P[o].bonus);
        }

        // 89–113 hardEval(p, seeds): 지금 판으로 이번 전투를 seeds마다 굴린 평균(상대 뒷면 마법은 모름). 굴림마다 다음 턴 전투도 한 번 —
        //   공수가 바뀌고 남은 유닛은 회복한 채로(look2). 짝수 시드에는 내 공격 턴에 상대 '그림자' 유닛을 빈 칸에 세운다(hardPhantom).
        //   시각 재기(94 · 110–111 — HT.used · HT.c)는 옮기지 않는다(생각 시간 — 헤드리스에서는 판단에 쓰이지 않는다).
        //   crules: JS 전역 CRULES(startMatch의 setCombatRules(G.rules)) — aiPrepHard가 한 번 정해 hardTry · hardApply · hardPhantom까지 넘긴다
        public static double HardEval(Match m, Player p, IReadOnlyList<uint> seeds, MatchRules crules)
        {
            var D = m.D;
            int me = p.idx, hide = 1 - me;
            // 내 마법은 아직 뒷면이지만 나는 안다. 상대 마법은 준비 단계 동안 뒷면이라 빼고 굴린다
            var @base = new List<Player>();
            foreach (var q in m.players) @base.Add(Engine.CloneSide(D, q, q.idx == hide && MatchFlow.PrepIdx(m) == me));
            var ph = HARD.phantom != 0 ? HardPhantom(m, p, crules) : null;
            double s = 0;
            foreach (var seed in seeds)
            {
                var P = new Player[@base.Count];
                for (int j = 0; j < P.Length; j++) P[j] = @base[j].Clone();
                if (ph != null && seed % 2 == 0) { var f = P[hide].field; int k = f.IndexOf(null); if (k >= 0) f[k] = ph.Clone(); }
                Engine.RunCombatCore(Engine.Ctx(D, P, m.attacker, m.turn, null, new CtxOpts { seed = seed, rules = m.rules, crules = crules, gameRand = m.GRand }));
                double v = HardState(D, P, me);
                // 다음 턴도 한 번: 공수가 바뀌고, 남은 유닛은 회복한 채로(양쪽이 새로 낼 카드는 모른다)
                if (HARD.look2 != 0 && P[0].life >= 0 && P[1].life >= 0)
                {
                    foreach (var q in P)
                    {
                        q.field = q.field.FindAll(u => u != null && Engine.IsUnit(D, u) && u.t != null && u.t.alive && u.tokTemp != true);
                        foreach (var u in q.field) Engine.ResetTurn(D, u, q.idx == 1 - m.attacker, crules);
                        while (q.field.Count < D.RULES.slots) q.field.Add(null);
                        q.bonus = 0;
                    }
                    // seed ^ 0x5bd1e995 — JS ^는 ToInt32(seed)와의 32비트 xor(음수가 될 수 있다 — mulberry32가 |0로 받는다)
                    Engine.RunCombatCore(Engine.Ctx(D, P, 1 - m.attacker, m.turn + 1, null, new CtxOpts { seed = JsMath.ToInt32(seed) ^ 0x5bd1e995, rules = m.rules, crules = crules, gameRand = m.GRand }));
                    v = v * (1 - HARD.look2) + HardState(D, P, me) * HARD.look2;
                }
                s += v;
            }
            return s / seeds.Count;
        }

        // 117–130 hardPhantom(p): 내가 공격할 때 상대는 내 배치를 본 뒤 막을 유닛을 더 낸다 — 상대 깃발 유닛(토큰 · 능력 없는 것) 가운데
        //   상대가 낼 만한 레벨(에테르 + 결정화 한 번, 6까지)의 가장 높은 레벨에서 스탯 합 · id 차례 가운데 것을 '그림자'로(uid 990001).
        //   상대 깃발 · 에테르 · 핸드 장수는 사람도 보는 것. 없으면 null
        public static CardInst HardPhantom(Match m, Player p, MatchRules crules)
        {
            var D = m.D; var o = MatchFlow.Opp(m, p);
            if (m.attacker != p.idx || MatchFlow.PrepIdx(m) != p.idx || string.IsNullOrEmpty(o.group) || o.hand.Count == 0 || !o.field.Contains(null)) return null;
            int est = MatchFlow.Ether(m, o) + (MatchFlow.CrysLeft(o) > 0 && o.crystals.Count < D.RULES.maxCrystals ? 1 : 0);
            int L = Math.Min(est, 6); if (L < 1) return null;
            var pool = CardFns.CardsOfGroup(D, o.group).FindAll(c => c.type == "unit" && !c.tok && c.lv <= L && c.gift == null);
            if (pool.Count == 0) return null;
            int top = pool[0].lv; foreach (var c in pool) top = Math.Max(top, c.lv);
            var xs = pool.FindAll(c => c.lv == top);
            // (a.a + a.d + a.h) − (b.a + b.d + b.h) || (a.id < b.id ? −1 : 1) — id가 모두 달라 어느 정렬이든 같은 차례(같은 원소끼리는 견주지 않는다)
            JsSort.Stable(xs, (a, b) => { int d = (a.a + a.d + a.h) - (b.a + b.d + b.h); return d != 0 ? d : string.CompareOrdinal(a.id, b.id) < 0 ? -1 : 1; });
            var pick = xs[xs.Count / 2];   // Math.floor(xs.length / 2)
            var it = new CardInst { uid = 990001, id = pick.id, item = JsNullable<ItemInst>.Null, summoned = m.turn, phantom = true };
            Engine.ResetTurn(D, it, false, crules);
            return it;
        }

        // 133–138 hardTry(p, a, seeds): 수 a를 실제 판에 잠깐 두고 굴려 본 뒤 되돌린다
        public static double HardTry(Match m, Player p, HardOpt a, IReadOnlyList<uint> seeds, MatchRules crules)
        {
            var undo = HardApply(m, p, a, crules);
            double v = HardEval(m, p, seeds, crules);
            undo();
            return v;
        }

        // 139–157 hardApply(p, a): 수를 판에 두고, 되돌리는 함수를 돌려준다.
        //   유닛 · 마법: 전장을 hardInsert한 새 배열로(유닛은 이번 턴 소환 · 아이템 없음 · resetTurn — 마법은 summoned를 붙이지 않는다).
        //   아이템: 받는 유닛의 item · t를 바꾸고(받은 피해는 그대로) 되돌릴 때 옛 t · item 그대로. 되돌림은 옛 값(열쇠 없음 포함)을 그대로 넣는다
        public static Action HardApply(Match m, Player p, HardOpt a, MatchRules crules)
        {
            var D = m.D;
            if (a.kind == "unit" || a.kind == "spell")
            {
                var it = a.it; var keepT = it.t; var keepSummoned = it.summoned; var keepItem = it.item; var f0 = p.field;
                p.field = HardInsert(D, f0, it, a.at);
                if (a.kind == "unit") { it.summoned = m.turn; it.item = JsNullable<ItemInst>.Null; Engine.ResetTurn(D, it, false, crules); }
                return () => { p.field = f0; it.t = keepT; it.summoned = keepSummoned; it.item = keepItem; };
            }
            if (a.kind == "item")
            {
                var host = p.field[a.s]; var keepT = host.t; var keepItem = host.item;
                host.item = JsNullable<ItemInst>.Of(new ItemInst { id = a.it.id, equipped = m.turn });
                int dmg = host.t != null ? host.t.dmg : 0; Engine.ResetTurn(D, host, p.idx == m.attacker, crules); host.t.dmg = dmg;
                return () => { host.t = keepT; host.item = keepItem; };
            }
            if (a.kind == "move")
            {
                var f = p.field; p.field = MatchFlow.MoveField(f, a.from, a.to);
                return () => { p.field = f; };
            }
            return () => { };
        }

        // 160 hardInsert(f, it, at): 전장 카드 사이 at번째(0 = 맨 앞)에 끼운 새 전장(빈 칸은 뒤로 — RULES.slots칸).
        //   splice는 at이 길이를 넘으면 맨 뒤에. 카드가 slots보다 많아지면 JS Array(음수)가 RangeError — 같이 던진다(canPlay가 빈 칸을 보아 닿지 않는다)
        public static List<CardInst> HardInsert(GameData D, List<CardInst> f, CardInst it, int at)
        {
            var xs = f.FindAll(x => x != null);
            xs.Insert(Math.Min(at, xs.Count), it);
            if (xs.Count > D.RULES.slots) throw new InvalidOperationException("aihard.js:160 hardInsert: " + xs.Count + " cards for " + D.RULES.slots + " slots (JS RangeError: Invalid array length)");
            while (xs.Count < D.RULES.slots) xs.Add(null);
            return xs;
        }

        // 162–166 hardHandCost(p): 핸드 한 장을 쓰는 값. handOpt가 null이면(지금 값) handW 하나로.
        //   아니면 다음 보충이 모자란 만큼 뽑고 생명이 그만큼(최소 1) 준다 — 핸드가 꽉 차 있으면 첫 장은 생명이 들지 않는다
        public static double HardHandCost(Match m, Player p)
        {
            if (HARD.handOpt == null) return HARD.handW;
            int size = m.rules != null && m.rules.handSize.HasValue && m.rules.handSize.Value != 0 ? m.rules.handSize.Value : m.D.RULES.handSize;   // (G.rules && G.rules.handSize) || RULES.handSize
            return (size - p.hand.Count + 1 > 1 ? HARD.lifeW : 0) + HARD.handOpt.Value;
        }

        // 168 hardNextEther(p): 다음 턴에 낼 수 있는 에테르(결정 하나 더 · 장전 빼고)
        public static int HardNextEther(Match m, Player p)
        {
            var R = m.D.RULES;
            return R.essence + Math.Min(R.maxCrystals, p.crystals.Count + 1) - p.reload;
        }

        // 169 hardFieldUp(p): 전장 유닛의 유지비 합(카드에 적힌 값 — C(u).up)
        public static int HardFieldUp(GameData D, Player p)
        {
            int s = 0;
            foreach (var u in p.field) s += Engine.IsUnit(D, u) ? Engine.C(D, u).up : 0;
            return s;
        }

        // 172–190 hardOptions(p): 둘 수 있는 수 모두(같은 카드는 한 번만 — 유지비를 못 대는 카드도 seen에 남는다.
        //   낼 수 없는 카드(canPlay가 까닭을 돌려줌)는 178의 continue가 179 seen.add보다 먼저라 seen에 남지 않는다).
        //   계략 마법(hand)은 빼고, 유닛은 다음 턴 에테르 − upSlack 안의 유지비일 때만. 유닛 · 마법은 자리 0..n마다, 아이템은 받을 유닛마다
        public static List<HardOpt> HardOptions(Match m, Player p)
        {
            var D = m.D;
            var @out = new List<HardOpt>(); var seen = new HashSet<string>(StringComparer.Ordinal);
            int n = 0; foreach (var x in p.field) if (x != null) n++;
            foreach (var it in p.hand)
            {
                var c = Engine.C(D, it);
                if (c.type == "hand" || seen.Contains(c.id)) continue;
                if (MatchFlow.CanPlay(m, p, c) != null) continue;
                seen.Add(c.id);
                if (c.type == "unit")
                {
                    if (c.up != 0 && HardFieldUp(D, p) + c.up > HardNextEther(m, p) - HARD.upSlack) continue;
                    for (int at = 0; at <= n; at++) @out.Add(new HardOpt { kind = "unit", it = it, at = at });
                }
                else if (c.type == "item")
                {
                    foreach (var h in MatchFlow.EquipHosts(m, p, c)) @out.Add(new HardOpt { kind = "item", it = it, s = h.s });
                }
                else
                {
                    for (int at = 0; at <= n; at++) @out.Add(new HardOpt { kind = "spell", it = it, at = at });
                }
            }
            return @out;
        }

        // 193–201 hardPerms(xs): 모든 순서(최대 5! = 120). 같은 카드 · 같은 아이템인 카드는 맨 앞에 한 번만 세운다. 처음 것이 지금 순서
        public static List<List<CardInst>> HardPerms(List<CardInst> xs)
        {
            if (xs.Count <= 1) return new List<List<CardInst>> { xs };
            var @out = new List<List<CardInst>>(); var used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < xs.Count; i++)
            {
                var x = xs[i];
                var key = x.id + ":" + (x.item.HasValue ? x.item.Value.id : ""); if (used.Contains(key)) continue; used.Add(key);
                var rest = new List<CardInst>(xs); rest.RemoveAt(i);
                foreach (var r in HardPerms(rest)) { var o = new List<CardInst> { x }; o.AddRange(r); @out.Add(o); }
            }
            return @out;
        }

        // 202–218 hardBestOrder(p, seeds, cur, curN, myG): 전장 카드의 모든 순서를 굴려 보고 가장 좋은 순서(빈 칸은 뒤로) — 지금(cur)보다
        //   minGain 이상 나을 때만, 아니면 null. 생각 시간 부분(207의 hardSims · 208의 앞쪽 순서만 보기 · 215의 hardBreath)은 옮기지 않는다:
        //   헤드리스에서 n = hardSims(…) = HARD.sims = curN이라 S는 aiPrepHard의 S 그대로이고 cur를 다시 재지 않는다(209)
        public static List<CardInst> HardBestOrder(Match m, Player p, IReadOnlyList<uint> S, double cur, MatchRules crules)
        {
            var xs = p.field.FindAll(x => x != null); if (xs.Count < 2) return null;
            var f0 = p.field;
            List<CardInst> bestF = null; double bestV = 0;
            foreach (var ord in HardPerms(xs))
            {
                var f = new List<CardInst>(ord);
                if (f.Count > m.D.RULES.slots) throw new InvalidOperationException("aihard.js:211 hardBestOrder: " + f.Count + " cards for " + m.D.RULES.slots + " slots (JS RangeError: Invalid array length)");
                while (f.Count < m.D.RULES.slots) f.Add(null);
                p.field = f;
                double v = HardEval(m, p, S, crules);
                if (bestF == null || v > bestV) { bestV = v; bestF = f; }
                p.field = f0;
            }
            return bestF != null && bestV - cur >= HARD.minGain ? bestF : null;
        }

        // 221–244 hardCrystalPlan(p): 이번에 결정화할 핸드 카드(uid). 결정 목표(crysTo)까지, 핸드를 keepHand장 남기고.
        //   한참 못 낼 카드부터(keepV가 작은 것), 두 번째부터는 버려도 되는 카드(keepV ≤ 1.5)일 때만
        public static List<int> HardCrystalPlan(Match m, Player p)
        {
            var D = m.D; var R = D.RULES;
            int cr = p.crystals.Count, cap = Math.Min(HARD.crysTo, R.maxCrystals);
            if (cr >= cap || p.hand.Count <= HARD.keepHand) return new List<int>();
            int want = Math.Min(Math.Min(MatchFlow.CrysLeft(p), cap - cr), p.hand.Count - HARD.keepHand);
            if (want <= 0) return new List<int>();
            // 쌓인 한도가 여럿이어도, 핸드에 지금 낼 만한 카드가 많으면 하나만
            int eth = MatchFlow.Ether(m, p);
            Func<CardInst, int, double> keepV = (it, after) =>
            {
                var c = Engine.C(D, it); int cost = MatchFlow.CostOf(m, c);
                if (c.type == "hand") return 1.5;
                if (cost <= after) return 2 + c.lv * 0.5;
                if (cost <= after + 2) return 1 + c.lv * 0.2;
                return 0.3 - cost * 0.05;   // 한참 못 낼 카드부터 결정으로
            };
            var @out = new List<int>(); var hand = new List<CardInst>(p.hand);
            for (int k = 0; k < want; k++)
            {
                int after = eth + k + 1;
                JsSort.Stable(hand, (a, b) => AiNormal.Sign(keepV(a, after) - keepV(b, after)));
                var x = hand[0];
                if (k > 0 && keepV(x, after) > 1.5) break;   // 두 번째부터는 버려도 되는 카드일 때만
                @out.Add(x.uid); hand.RemoveAt(0);
            }
            return @out;
        }

        // 247–252 aiMulliganHard(p): 레벨 mullLv(5) 이상을 덱에 되돌린다 — 레벨 3 이하가 4장 이상이면 레벨 7 이상만
        public static void AiMulliganHard(Match m, Player p)
        {
            var D = m.D;
            int low = 0; foreach (var it in p.hand) if (Engine.C(D, it).lv <= 3) low++;
            var back = p.hand.FindAll(it => Engine.C(D, it).lv >= HARD.mullLv);
            if (low >= 4) back = p.hand.FindAll(it => Engine.C(D, it).lv >= 7);
            if (back.Count > 0) MatchFlow.Mulligan(m, p, back.ConvertAll(it => it.uid));
        }

        // 255–337 aiPrepHard(p): 셔플 → 결정화 → 계략 마법 → (전장이 꽉 찼으면) 약한 유닛 소각 → 수를 굴려 열 번까지 고른다 → 자리 바꾸기 → 유지비 정산.
        //   sims: 수 하나를 굴리는 횟수(JS HARD.sims). 행동은 기록하는 감싸개(MatchFlow.Act* — JS 전역 act*)로 둔다.
        public static void AiPrepHard(Match m, Player p, int sims)
        {
            var D = m.D;
            var crules = Engine.SetCombatRules(m.rules);   // JS 전역 CRULES — 준비 동안 m.rules는 바뀌지 않아 한 번만 정한다
            uint seedBase = JsMath.ToUint32(m.GRand() * 1e9);   // v3.40 판 시드로
            // JS는 Math.max(HARD.sims, THINK.maxSims)개를 만들고 앞에서부터 hardSims(…)개만 쓴다 — 시계 없는 길은 늘 HARD.sims개라 그만큼만
            var S = new uint[sims];
            for (int i = 0; i < sims; i++) S[i] = JsMath.ToUint32(seedBase + i * 7919.0);

            // 핸드에 이번 턴 · 다음 턴에 낼 카드가 거의 없으면 셔플(생명 −1)
            if (HARD.shuf != 0 && MatchFlow.ShuffleBlock(p) == null && p.life > HARD.shufLife)
            {
                int e = MatchFlow.Ether(m, p) + Math.Min(MatchFlow.CrysLeft(p), 1);
                int live = 0; foreach (var it in p.hand) if (MatchFlow.CostOf(m, Engine.C(D, it)) <= e + 1) live++;
                if (live <= HARD.shuf - 1 && p.hand.Count >= 4) MatchFlow.ActShuffle(m, p);
            }
            foreach (var uid in HardCrystalPlan(m, p)) MatchFlow.ActCrystal(m, p, uid);

            // 계략 마법: 보통과 같은 값 매김(handSpellValue). 이득이 분명할 때만
            for (int n = 0; n < 4; n++)
            {
                var hs = new List<HardOpt>();
                foreach (var it in p.hand)
                {
                    var c = Engine.C(D, it);
                    if (c.type == "hand" && MatchFlow.CanPlay(m, p, c) == null && !(c.cost != null && c.cost.life != 0 && p.life <= c.cost.life + 6)) hs.Add(new HardOpt { it = it });
                }
                foreach (var h in hs) h.v = MatchFlow.HandSpellValue(m, p, Engine.C(D, h.it)) - HARD.handW;
                JsSort.Stable(hs, (a, b) => AiNormal.Sign(b.v - a.v));
                if (hs.Count == 0 || hs[0].v <= 0.3) break;
                MatchFlow.ActPlace(m, p, hs[0].it.uid, null);
            }

            // 전장이 꽉 찼고 핸드에 훨씬 강한 유닛이 있으면 약한 유닛을 소각(보통과 같은 기준)
            if (!p.field.Contains(null))
            {
                var ws = new List<(CardInst it, int s)>();
                for (int s = 0; s < p.field.Count; s++) if (Engine.IsUnit(D, p.field[s])) ws.Add((p.field[s], s));
                JsSort.Stable(ws, (a, b) => AiNormal.Sign(Engine.UnitWorth(D, a.it) - Engine.UnitWorth(D, b.it)));
                var bs = new List<CardDef>();
                foreach (var it in p.hand) { var c = Engine.C(D, it); if (c.type == "unit" && CardFns.CardCost(c) <= MatchFlow.Ether(m, p)) bs.Add(c); }
                JsSort.Stable(bs, (a, b) => b.lv - a.lv);
                if (ws.Count > 0 && bs.Count > 0 && bs[0].lv >= Engine.UnitWorth(D, ws[0].it) + 3) MatchFlow.ActBurnField(m, p, ws[0].s);
            }

            // 견주는 값(cur)은 늘 같은 씨앗 묶음(S)으로 잰 것. 시계 없는 길에서 nS는 늘 HARD.sims라 293(k !== nS)은 일어나지 않는다
            double cur = HardEval(m, p, S, crules);
            for (int n = 0; n < 10; n++)
            {
                var opts = HardOptions(m, p);
                HardOpt best = null;
                foreach (var a in opts)
                {
                    double raw = HardTry(m, p, a, S, crules);
                    a.v = raw - HardHandCost(m, p) + HARD.spendW * MatchFlow.CostOf(m, Engine.C(D, a.it));
                    if (a.kind == "spell" && raw >= HARD.spellMin) a.v += HARD.spellBonus;
                    if (a.kind == "spell") a.v += AiNormal.NegateHope(m, p, Engine.C(D, a.it), UnitsAhead(D, p, a.at));   // v3.32 [무효]는 미리 굴려서는 보이지 않는다
                    if (best == null || a.v > best.v) best = a;
                }
                // 혼자서는 손해인 카드도 다른 카드와 함께면 이득일 수 있다(마법 + 유닛, 아이템 + 유닛): 위쪽 몇 수와 그 다음 수를 짝지어 본다
                if (HARD.pairs != 0 && (best == null || best.v - cur < HARD.minGain) && opts.Count > 1)
                {
                    var top = new List<HardOpt>(opts);
                    JsSort.Stable(top, (a, b) => AiNormal.Sign(b.v - a.v));
                    if (top.Count > HARD.pairs) top.RemoveRange(HARD.pairs, top.Count - HARD.pairs);
                    foreach (var a1 in top)
                    {
                        var undo = HardApply(m, p, a1, crules); int hi = p.hand.IndexOf(a1.it); int c1 = MatchFlow.CostOf(m, Engine.C(D, a1.it));
                        p.hand.RemoveAt(hi); p.spent += c1;
                        double hc = HardHandCost(m, p);
                        double b2 = double.NegativeInfinity;
                        foreach (var a2 in HardOptions(m, p)) b2 = Math.Max(b2, HardTry(m, p, a2, S, crules) - hc);
                        p.spent -= c1; p.hand.Insert(hi, a1.it); undo();
                        double v = b2 - HardHandCost(m, p);
                        if (v - cur >= HARD.minGain && (best == null || best.pv == null || v > best.pv.Value)) { best = a1.Copy(); best.pv = v; best.v = v; }
                    }
                }
                if (best == null || best.v - cur < HARD.minGain) break;
                bool ok;
                if (best.kind == "item") ok = MatchFlow.ActEquip(m, p, best.it.uid, best.s);
                else
                {
                    // 자리는 actPlace가 아니라 미리 만든 hardInsert 전장으로(actPlace는 맨 왼쪽 빈 칸에 놓고 오라를 센다 — QUIRKS)
                    var f = HardInsert(D, p.field, best.it, best.at);
                    ok = MatchFlow.ActPlace(m, p, best.it.uid, null);
                    if (ok) p.field = f;
                }
                if (!ok) break;
                cur = HardEval(m, p, S, crules);
            }

            // 자리 바꾸기: 전장 카드의 모든 순서를 굴려 보고 가장 좋은 순서로(빈 칸은 뒤로 — 오라는 다시 세지 않는다, QUIRKS)
            var order = HardBestOrder(m, p, S, cur, crules);
            if (order != null) p.field = order;
            MatchFlow.SettleUpkeep(m, p);
        }

        // 299 p.field.filter(Boolean).slice(0, a.at).filter(isUnit).length — 마법을 끼울 자리 앞의 유닛 수
        static int UnitsAhead(GameData D, Player p, int at)
        {
            var xs = p.field.FindAll(x => x != null);
            int k = 0;
            for (int i = 0; i < at && i < xs.Count; i++) if (Engine.IsUnit(D, xs[i])) k++;
            return k;
        }
    }
}
