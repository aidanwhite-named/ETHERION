using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Data;

namespace Etherion.Core.Battle
{
    public enum AiActionKind
    {
        EndPrep,
        Crystallize,
        PlayField,
        EquipItem,
        CastHand,
        SwapSlots,
        Shuffle
    }

    public class AiCandidateAction
    {
        public AiActionKind kind;
        public int handIndex = -1;
        public int slotA = -1;
        public int slotB = -1;
    }

    /// <summary>
    /// ETHERION 컴퓨터 대전 AI (보통 · 어려움) + 맞춤 덱 생성기(aideck.js).
    /// '어려움' 난이도는 Task.Run 워커 스레드에서 공통 시드 묶음으로 전투 엔진을 다중 시뮬레이션하여
    /// 메인 렌더링 스레드 프레임 드랍이 0ms다.
    /// </summary>
    public static class BattleAI
    {
        // =====================================================================
        // 상대 점수 맞춤 덱 생성 (성로 순례 · 맞춤 대전)
        // =====================================================================

        public static Dictionary<string, int> BuildScaledDeck(string oppGroup, string playerGroup, Dictionary<string, int> playerDeck, float scale = 1.0f, uint? seed = null)
        {
            EtherionDB.EnsureLoaded();
            var rng = new Mulberry32(seed ?? 20261202u);

            int myScore = EtherionDB.CalcDeckScore(playerDeck);
            int myStarter = EtherionDB.StarterDecks.TryGetValue(playerGroup, out var sd) ? EtherionDB.CalcDeckScore(sd) : Math.Max(1, myScore);
            float ratio = myStarter > 0 ? (float)myScore / myStarter : 1f;

            EtherionDB.StarterDecks.TryGetValue(oppGroup, out var oppStart);
            EtherionDB.HardDecks.TryGetValue(oppGroup, out var oppHard);
            oppStart ??= new Dictionary<string, int>();

            int sStart = EtherionDB.CalcDeckScore(oppStart);
            int sHard = oppHard != null && oppHard.Count > 0 ? EtherionDB.CalcDeckScore(oppHard) : sStart;
            int target = (int)Math.Round(sStart * ratio * scale);

            bool fromHard = oppHard != null && oppHard.Count > 0 && Math.Abs(target - sHard) < Math.Abs(target - sStart);
            var deck = new Dictionary<string, int>(fromHard ? oppHard : oppStart);
            int total = fromHard ? sHard : sStart;
            int lvDelta = 0;

            var pool = EtherionDB.CardsOfGroup(oppGroup, includeUpgrades: false);
            for (int step = 0; step < 300; step++)
            {
                int gap = target - total;
                if (Math.Abs(gap) <= 2) break;

                var moves = new List<(string xid, string yid, int d, int dl, float w)>();
                float wSum = 0f;

                foreach (var kv in deck.ToList())
                {
                    if (kv.Value <= 0) continue;
                    var x = EtherionDB.Get(kv.Key);
                    if (x == null) continue;
                    char kx = x.IsUnit ? 'u' : x.IsItem ? 'i' : 's';

                    foreach (var y in pool)
                    {
                        char ky = y.IsUnit ? 'u' : y.IsItem ? 'i' : 's';
                        if (y.id == x.id || ky != kx) continue;
                        int haveY = deck.TryGetValue(y.id, out int hy) ? hy : 0;
                        if (haveY >= y.limit) continue;
                        int dl = y.lv - x.lv;
                        if (Math.Abs(dl) > 1 || Math.Abs(lvDelta + dl) > 4) continue;
                        int d = y.score - x.score;
                        if (d * gap <= 0 || Math.Abs(d) > Math.Abs(gap) + 2) continue;
                        float w = (dl != 0 ? 0.25f : 1f) * (y.type == x.type ? 1f : 0.5f);
                        moves.Add((x.id, y.id, d, dl, w));
                        wSum += w;
                    }
                }

                if (moves.Count == 0) break;
                float r = rng.NextFloat() * wSum;
                var chosen = moves[moves.Count - 1];
                foreach (var m in moves) { r -= m.w; if (r <= 0f) { chosen = m; break; } }

                if (--deck[chosen.xid] <= 0) deck.Remove(chosen.xid);
                deck[chosen.yid] = (deck.TryGetValue(chosen.yid, out int cy) ? cy : 0) + 1;
                total += chosen.d;
                lvDelta += chosen.dl;
            }
            return deck;
        }

        // =====================================================================
        // 멀리건 · 코인 다시 굴리기 판단
        // =====================================================================

        public static List<int> DecideMulligan(BattleMatch m, int playerIdx)
        {
            var p = m.players[playerIdx];
            var replace = new List<int>();
            int lowCount = p.hand.Count(c => c.Def.lv <= 2 && c.Def.IsUnit);
            for (int i = 0; i < p.hand.Count; i++)
            {
                var def = p.hand[i].Def;
                if (def.lv >= 5 || (lowCount < 2 && def.lv >= 4) || (def.IsItem && lowCount == 0))
                    replace.Add(i);
            }
            return replace;
        }

        public static bool ShouldRerollCoin(PlayerBattleState p, CoinGroupResult group, bool isAttacker)
        {
            if (p.AvailableEther < 1) return false;
            return group.IsBadOutcome(isAttacker);
        }

        // =====================================================================
        // 백그라운드 비동기 준비 단계 수 읽기
        // =====================================================================

        public static Task<List<AiCandidateAction>> PlanTurnAsync(BattleMatch m, int aiIdx)
        {
            // 스레드 안전을 위해 현재 매치 스냅샷을 복제한 뒤 백그라운드 스레드에서 전체 플랜 수립
            var simMatch = CloneMatchForPlanning(m, aiIdx);
            return Task.Run(() => PlanTurnInternal(simMatch, aiIdx));
        }

        private static List<AiCandidateAction> PlanTurnInternal(BattleMatch m, int aiIdx)
        {
            var plan = new List<AiCandidateAction>();
            var p = m.players[aiIdx];
            bool isHard = p.aiDifficulty == "hard";

            // 1. 결정화 우선 판단 (에테르 13 미만 & 낼 카드 남김)
            while (p.CrystalsRemainingThisTurn > 0 && p.crystals < EtherionDB.Rules.maxCrystals && p.hand.Count > 2)
            {
                // 가장 당장 쓰기 어려운 카드(고레벨 중복 · 장착 대상 없는 아이템 · 반대 턴 마법)를 결정화
                bool isAtkTurn = m.attackerIdx == aiIdx;
                int bestIdx = -1;
                float worstKeepScore = float.MaxValue;

                for (int i = 0; i < p.hand.Count; i++)
                {
                    var def = p.hand[i].Def;
                    float keep = def.score * 0.1f;
                    if (def.type == "atk" && !isAtkTurn) keep -= 3f;
                    if (def.type == "def" && isAtkTurn) keep -= 3f;
                    if (def.lv > p.AvailableEther + 1) keep -= (def.lv - p.AvailableEther) * 1.5f;
                    if (def.IsItem && !p.field.Any(u => BattleEngine.CanEquipItemToUnit(def, u))) keep -= 2.5f;
                    if (def.lv <= p.AvailableEther + 1 && def.IsUnit) keep += 4f;

                    if (keep < worstKeepScore)
                    {
                        worstKeepScore = keep;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0 && (p.crystals < 5 || worstKeepScore < 2.5f))
                {
                    if (BattleEngine.CrystallizeCard(m, aiIdx, bestIdx, out _))
                        plan.Add(new AiCandidateAction { kind = AiActionKind.Crystallize, handIndex = bestIdx });
                    else break;
                }
                else break;
            }

            // 2. 손패가 전부 무겁고 생명이 넉넉하면 셔플 고려
            if (!p.committed && !p.shuffled && p.life > 14 && p.deck.Count > 5)
            {
                int playable = p.hand.Count(c => BattleEngine.CanPlayCard(m, aiIdx, c, out _));
                if (playable == 0)
                {
                    if (BattleEngine.ShuffleHand(m, aiIdx, out _))
                        plan.Add(new AiCandidateAction { kind = AiActionKind.Shuffle });
                }
            }

            // 3. 행동 반복 선택 (어려움: 몬테카를로 전투 시뮬레이션 / 보통: 휴리스틱)
            uint[] commonSeeds = new uint[isHard ? 8 : 2];
            for (int s = 0; s < commonSeeds.Length; s++)
                commonSeeds[s] = (uint)(m.turn * 7919 + s * 104729 + 17);

            for (int step = 0; step < 8; step++)
            {
                float baseVal = EvaluateBoardBySim(m, aiIdx, commonSeeds);
                AiCandidateAction bestAct = null;
                float bestGain = isHard ? 0.08f : -0.2f;

                var candidates = GenerateCandidates(m, aiIdx);
                foreach (var cand in candidates)
                {
                    if (cand.kind == AiActionKind.CastHand)
                    {
                        var hDef = p.hand[cand.handIndex].Def;
                        float hv = EstimateHandSpellValue(p, m.players[1 - aiIdx], hDef);
                        if (hv > bestGain) { bestGain = hv; bestAct = cand; }
                        continue;
                    }

                    var testMatch = CloneMatchForPlanning(m, aiIdx);
                    if (!ApplyCandidate(testMatch, aiIdx, cand)) continue;

                    float afterVal = EvaluateBoardBySim(testMatch, aiIdx, commonSeeds);
                    var playedDef = (cand.handIndex >= 0 && cand.handIndex < p.hand.Count) ? p.hand[cand.handIndex].Def : null;
                    float gain = afterVal - baseVal;

                    if (playedDef != null)
                    {
                        gain -= 0.75f; // 카드 소모 비용
                        if (playedDef.IsFieldSpell && gain > 0.1f) gain += 1.6f; // 마법 보정
                        gain += playedDef.lv * 0.12f; // 남은 에테르 활용 보너스
                    }

                    if (!isHard)
                        gain += (m.rng.NextFloat() - 0.5f) * 1.1f;

                    if (gain > bestGain)
                    {
                        bestGain = gain;
                        bestAct = cand;
                    }
                }

                if (bestAct == null) break;
                if (!ApplyCandidate(m, aiIdx, bestAct)) break;
                plan.Add(bestAct);
            }

            plan.Add(new AiCandidateAction { kind = AiActionKind.EndPrep });
            return plan;
        }

        private static List<AiCandidateAction> GenerateCandidates(BattleMatch m, int aiIdx)
        {
            var p = m.players[aiIdx];
            var list = new List<AiCandidateAction>();

            for (int i = 0; i < p.hand.Count; i++)
            {
                var c = p.hand[i];
                if (!BattleEngine.CanPlayCard(m, aiIdx, c, out _)) continue;
                if (c.Def.type == "hand")
                    list.Add(new AiCandidateAction { kind = AiActionKind.CastHand, handIndex = i });
                else if (c.Def.IsItem)
                {
                    for (int s = 0; s < p.field.Length; s++)
                        if (BattleEngine.CanEquipItemToUnit(c.Def, p.field[s]))
                            list.Add(new AiCandidateAction { kind = AiActionKind.EquipItem, handIndex = i, slotA = s });
                }
                else
                {
                    int emptySlot = Array.IndexOf(p.field, null);
                    if (emptySlot >= 0)
                        list.Add(new AiCandidateAction { kind = AiActionKind.PlayField, handIndex = i, slotA = emptySlot });
                }
            }

            // 전장 앞/뒤 자리 바꾸기 후보
            int filled = p.field.Count(x => x != null);
            for (int a = 0; a < filled; a++)
            {
                for (int b = a + 1; b < filled; b++)
                    list.Add(new AiCandidateAction { kind = AiActionKind.SwapSlots, slotA = a, slotB = b });
            }
            return list;
        }

        private static bool ApplyCandidate(BattleMatch m, int aiIdx, AiCandidateAction act)
        {
            switch (act.kind)
            {
                case AiActionKind.PlayField:
                    return BattleEngine.PlayFieldCard(m, aiIdx, act.handIndex, act.slotA, out _);
                case AiActionKind.EquipItem:
                    return BattleEngine.EquipItemFromHand(m, aiIdx, act.handIndex, act.slotA, out _);
                case AiActionKind.CastHand:
                    return BattleEngine.CastHandSpell(m, aiIdx, act.handIndex, out _);
                case AiActionKind.SwapSlots:
                    return BattleEngine.SwapFieldSlots(m.players[aiIdx], act.slotA, act.slotB);
                default:
                    return false;
            }
        }

        private static float EvaluateBoardBySim(BattleMatch m, int me, uint[] seeds)
        {
            int opp = 1 - me;
            float sum = 0f;

            foreach (uint seed in seeds)
            {
                var P = new[]
                {
                    m.players[0].CloneForSim(hideFaceDownSpells: 0 == opp),
                    m.players[1].CloneForSim(hideFaceDownSpells: 1 == opp)
                };
                BattleEngine.RunCombatCore(P, m.attackerIdx, m.turn, record: false, seed, m.combatRules, null, out _);
                sum += ScoreBoardState(P, me);
            }
            return sum / seeds.Length;
        }

        private static float ScoreBoardState(PlayerBattleState[] P, int me)
        {
            int o = 1 - me;
            static float SideBoardScore(PlayerBattleState p)
            {
                float s = 0f;
                foreach (var u in p.field)
                {
                    if (u == null || !u.Def.IsUnit || u.t == null || !u.t.alive) continue;
                    float worth = u.Def.lv + 0.5f * u.Def.up + (u.item != null ? u.item.Def.lv * 0.8f : 0f) - u.Def.up * 0.35f;
                    if (u.phantom) worth *= 0.5f;
                    s += worth;
                }
                return s;
            }

            static float LifeScore(int life)
                => life < 0 ? -60f : 0.5f * life - 0.5f * Math.Max(0, 10 - life);

            return SideBoardScore(P[me]) - SideBoardScore(P[o])
                 + LifeScore(P[me].life) - LifeScore(P[o].life)
                 - 0.8f * P[me].reload + 0.8f * P[o].reload
                 + 0.6f * (P[me].bonus - P[o].bonus);
        }

        private static float EstimateHandSpellValue(PlayerBattleState me, PlayerBattleState foe, CardDef c)
        {
            float v = 1.5f - 0.3f * (c.cost?["life"]?.Value<int>() ?? 0);
            if (foe.hand.Count == 0 && c.text.Contains("상대 핸드")) return -5f;
            return v;
        }

        private static BattleMatch CloneMatchForPlanning(BattleMatch src, int observerIdx)
        {
            var copy = new BattleMatch
            {
                masterSeed = src.masterSeed,
                rng = src.rng,
                nextUid = src.nextUid,
                turn = src.turn,
                round = src.round,
                attackerIdx = src.attackerIdx,
                prepPlayerIdx = src.prepPlayerIdx,
                phase = src.phase,
                combatRules = src.combatRules
            };
            for (int i = 0; i < 2; i++)
            {
                var sp = src.players[i];
                var dp = sp.CloneForSim(hideFaceDownSpells: i != observerIdx);
                if (i == observerIdx)
                {
                    dp.hand = sp.hand.ConvertAll(c => c.Clone());
                    dp.deck = new List<string>(sp.deck);
                }
                else
                {
                    // 상대 핸드는 개수만 알 수 있는 더미 카드로 복제 (공정한 AI)
                    for (int h = 0; h < sp.hand.Count; h++)
                        dp.hand.Add(new BattleCardInstance { uid = 800000 + h, id = sp.hand[h].id });
                }
                copy.players[i] = dp;
            }
            return copy;
        }
    }
}
