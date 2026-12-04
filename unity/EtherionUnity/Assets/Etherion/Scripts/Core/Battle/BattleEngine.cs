using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Core.Battle
{
    /// <summary>
    /// ETHERION 순수 C# 전투 엔진.
    /// UI 의존성이 전혀 없으며, 메인 스레드에서는 연출용 BattleStep 시퀀스를 기록하고
    /// 백그라운드 워커 스레드에서는 AI 시뮬레이션(record=false)을 초고속으로 수행한다.
    /// </summary>
    public static class BattleEngine
    {
        private static readonly string[] DefaultStripAbs = { "보호막", "가시", "저주 면역", "수호" };

        private static readonly Dictionary<string, string> AbilKoToKey = new()
        {
            ["보호막"] = "shield", ["가시"] = "thorns", ["가호"] = "ward", ["관통"] = "shred",
            ["치명"] = "crit", ["연쇄"] = "chain", ["원거리"] = "ranged", ["방어무시"] = "magic",
            ["방어 이용"] = "arcane", ["마력 공격"] = "arcane", ["치유"] = "heal", ["바다의 보호"] = "calm",
            ["사격"] = "snipe", ["증폭"] = "amp", ["강탈"] = "rob", ["흡혈"] = "leech",
            ["그림자 걸음"] = "veil", ["피의 계약"] = "pact", ["출혈"] = "bleed", ["점화"] = "ignite",
            ["화염 갑주"] = "farmor", ["재생"] = "regen", ["방패 반격"] = "bash", ["수호"] = "taunt",
            ["정화"] = "purify", ["굳건"] = "firm", ["매혹"] = "mesmer", ["전도"] = "conduct",
            ["감전"] = "shock", ["불꽃 사냥"] = "huntfire", ["되받기"] = "riposte", ["과부하"] = "overload",
            ["포식"] = "devour", ["뿌리 흡수"] = "drain", ["밀물"] = "flow", ["심판"] = "judge",
            ["경계의 화살"] = "sentry", ["표식"] = "mark", ["너울"] = "swell", ["물때"] = "tidal"
        };

        private class SacrificeOffer
        {
            public int id;
            public int casterIdx;
            public int lifePaid;
            public List<int> markedUids = new();
            public bool done;
        }

        private class PendingSpell
        {
            public PlayerBattleState owner;
            public BattleCardInstance card;
            public string who; // "atk" | "def"
            public int slot1Based;
        }

        private class PostSweepSpawn
        {
            public PlayerBattleState owner;
            public string cardId;
            public BattleCardInstance afterUnit;
            public UnitKeepState keep;
            public string reason;
            public bool fillKegs;
            public string dawnPriestId;
        }

        private class CombatCtx
        {
            public PlayerBattleState[] P;
            public int ai; // 공격자 인덱스
            public int turn;
            public bool rec;
            public Mulberry32 rng;
            public CombatRulesModifier rules;
            public Dictionary<string, bool> coinOverrides;
            public Dictionary<int, List<RolledCoinPart>> defFix = new();
            public List<BattleStep> steps = new();
            public List<BattleFloatText> curFloats = new();
            public List<(string text, string cls)> curLogs = new();
            public List<(string text, string cls)> curDeaths = new();
            public List<(int ownerIdx, string cardId, string how)> broken = new();
            public int clashN;
            public int tokSeq;
            public int directLifeDealt;
            public int[] directHitReceived = new int[2];
            public int[] paidLife = new int[2];
            public List<SacrificeOffer> offers = new();
            public SacrificeOffer currentOffer;
            public int? castBy;
            public int lastOpHits;
            public int negatedTotal;
            public Dictionary<int, int> negatedBySpellUid = new();
            public Dictionary<string, bool> eyeCast = new();
            public BattleCardInstance[] currentClash;
            public List<PendingSpell> pend = new();
            public List<PostSweepSpawn> uAfter = new();
            public Dictionary<int, BattleCardInstance> bleedSources = new();
            public int[] a2BlockedThisTurn = new int[2];
            public List<int>[] a2RetribQueue = { new(), new() };
            public bool[] a2MartyrActive = new bool[2];
            public bool[] a2WoundActive = new bool[2];
            public int?[] a2LifeStart = new int?[2];
            public List<int>[] g1VictoryQueue = { new(), new() };
            public bool g1OathActive;
            public bool linkSolo;
            public int castingDepth;

            public int NextTokenUid() => 900000 + (turn % 1000) * 100 + (++tokSeq);
        }

        // =====================================================================
        // 대전 생성 · 멀리건 · 턴 시작 · 준비 단계 조작
        // =====================================================================

        public static BattleMatch CreateMatch(
            string p0Name, string p0Group, Dictionary<string, int> p0Deck,
            string p1Name, string p1Group, Dictionary<string, int> p1Deck,
            bool p1IsAi = true, string aiDiff = "normal", uint? seed = null)
        {
            EtherionDB.EnsureLoaded();
            uint s = seed ?? (uint)(Environment.TickCount & 0x7FFFFFFF) ^ (uint)DateTime.UtcNow.Ticks;
            if (s == 0) s = 1337u;

            var match = new BattleMatch
            {
                masterSeed = s,
                rng = new Mulberry32(s),
                turn = 1,
                round = 1
            };
            match.attackerIdx = match.rng.Flip() ? 0 : 1;
            match.prepPlayerIdx = match.attackerIdx;

            match.players[0] = CreatePlayer(match, 0, p0Name, p0Group, p0Deck, false, "normal");
            match.players[1] = CreatePlayer(match, 1, p1Name, p1Group, p1Deck, p1IsAi, aiDiff);

            // 시작 드로우 6장 (생명 50 → 44, 최소 1 소모 규칙 동일)
            for (int i = 0; i < 2; i++)
                DrawCards(match, match.players[i], EtherionDB.Rules.handSize, free: false);

            match.phase = MatchPhase.Mulligan;
            return match;
        }

        private static PlayerBattleState CreatePlayer(
            BattleMatch m, int idx, string name, string group, Dictionary<string, int> deckMap, bool isAi, string aiDiff)
        {
            var p = new PlayerBattleState
            {
                idx = idx,
                name = name,
                group = group,
                isAI = isAi,
                aiDifficulty = aiDiff,
                life = EtherionDB.Rules.startLife,
                crystals = 0,
                crysBank = 1, // AGENTS.md: 시작 에테르 0 · 첫 턴부터 결정화 1장 가능
                dawnLight = group == "A2" ? 0 : null
            };

            if (deckMap == null || deckMap.Count == 0)
            {
                EtherionDB.StarterDecks.TryGetValue(group, out deckMap);
            }
            if (deckMap != null)
            {
                foreach (var kv in deckMap)
                {
                    for (int k = 0; k < kv.Value; k++)
                        p.deck.Add(kv.Key);
                }
            }
            ShuffleList(p.deck, ref m.rng);
            return p;
        }

        public static void ApplyMulligan(BattleMatch m, int playerIdx, IList<int> handIndicesToReplace)
        {
            var p = m.players[playerIdx];
            if (handIndicesToReplace != null && handIndicesToReplace.Count > 0)
            {
                var sorted = handIndicesToReplace.Distinct().Where(i => i >= 0 && i < p.hand.Count).OrderByDescending(i => i).ToList();
                var returned = new List<string>();
                foreach (int idx in sorted)
                {
                    returned.Add(p.hand[idx].id);
                    p.hand.RemoveAt(idx);
                }
                DrawCards(m, p, returned.Count, free: true);
                p.deck.AddRange(returned);
                ShuffleList(p.deck, ref m.rng);
            }
        }

        public static void FinishMulliganPhase(BattleMatch m)
        {
            BeginTurn(m, firstTurn: true);
        }

        public static void BeginTurn(BattleMatch m, bool firstTurn = false)
        {
            m.round = (m.turn + 1) / 2;
            for (int i = 0; i < 2; i++)
            {
                var p = m.players[i];
                if (!firstTurn)
                {
                    p.crysBank = p.CrystalsRemainingThisTurn + EtherionDB.Rules.crystalsPerTurn;
                    int need = Math.Max(0, EtherionDB.Rules.handSize - p.hand.Count);
                    int drawn = DrawCards(m, p, need, free: false);
                    int lifeCost = Math.Max(1, drawn);
                    p.life -= lifeCost;
                }
                else
                {
                    p.crysBank = 1;
                }

                p.madeThisTurn = 0;
                p.spent = 0;
                p.shuffled = false;
                p.committed = false;
                p.reloadNow = p.reload;
                p.reload = 0;
                p.bonusNow = p.bonus;
                p.bonus = 0;
                p.upkeepNow = 0;

                // 전장 유닛 턴 리셋 및 유지비 정산
                for (int s = 0; s < p.field.Length; s++)
                {
                    var u = p.field[s];
                    if (u != null && u.Def.IsUnit)
                        ResetUnitTurn(u, m.combatRules);
                }
                ProcessUpkeep(p);
                SyncPrepAuras(p);
            }

            if (CheckGameOver(m)) return;
            m.prepPlayerIdx = m.attackerIdx;
            m.phase = MatchPhase.PrepAttack;
        }

        private static void ProcessUpkeep(PlayerBattleState p)
        {
            int rawEther = Math.Max(0, EtherionDB.Rules.essence + p.crystals + p.bonusNow - p.reloadNow);
            int totalUpkeep = 0;
            var units = new List<(int slot, BattleCardInstance u, int up)>();
            for (int s = 0; s < p.field.Length; s++)
            {
                var u = p.field[s];
                if (u == null || !u.Def.IsUnit) continue;
                int up = GetUnitUpkeep(u);
                totalUpkeep += up;
                if (up > 0) units.Add((s, u, up));
            }

            // 모자라면 유지비가 큰 유닛부터 소각
            units.Sort((x, y) => y.up.CompareTo(x.up) != 0 ? y.up.CompareTo(x.up) : y.slot.CompareTo(x.slot));
            int idx = 0;
            while (totalUpkeep > rawEther && idx < units.Count)
            {
                var victim = units[idx++];
                totalUpkeep -= victim.up;
                p.field[victim.slot] = null;
                if (!victim.u.Def.token && !victim.u.phantom)
                    p.burn.Add(victim.u.id);
                if (victim.u.item != null)
                    p.burn.Add(victim.u.item.id);
            }
            PackField(p);
            p.upkeepNow = Math.Max(0, totalUpkeep);
        }

        public static int GetUnitUpkeep(BattleCardInstance u)
        {
            if (u?.Def == null) return 0;
            return u.Def.up + (u.keep != null && u.keep.brand ? 1 : 0);
        }

        public static int DrawCards(BattleMatch m, PlayerBattleState p, int count, bool free)
        {
            int drawn = 0;
            for (int i = 0; i < count && p.deck.Count > 0; i++)
            {
                string id = p.deck[p.deck.Count - 1];
                p.deck.RemoveAt(p.deck.Count - 1);
                p.hand.Add(new BattleCardInstance
                {
                    uid = m.nextUid++,
                    id = id
                });
                drawn++;
            }
            return drawn;
        }

        public static bool CrystallizeCard(BattleMatch m, int playerIdx, int handIndex, out string reason)
        {
            var p = m.players[playerIdx];
            if (handIndex < 0 || handIndex >= p.hand.Count) { reason = "잘못된 핸드 카드입니다."; return false; }
            if (p.crystals >= EtherionDB.Rules.maxCrystals) { reason = "에테르 결정이 이미 최대(13)입니다."; return false; }
            if (p.CrystalsRemainingThisTurn <= 0) { reason = "이번 턴 결정화 한도를 모두 썼습니다."; return false; }

            var card = p.hand[handIndex];
            p.hand.RemoveAt(handIndex);
            p.crystals++;
            p.madeThisTurn++;
            p.committed = true;
            p.burn.Add(card.id); // AGENTS.md: 결정화한 카드는 소각장(p.burn)에 들어가고 결정은 p.crystals에 따로 남음
            reason = null;
            return true;
        }

        public static bool CanPlayCard(BattleMatch m, int playerIdx, BattleCardInstance card, out string reason)
        {
            var p = m.players[playerIdx];
            var def = card?.Def;
            if (def == null) { reason = "없는 카드입니다."; return false; }

            if (p.AvailableEther < def.lv)
            {
                string tail = (p.CrystalsRemainingThisTurn > 0 && p.crystals < EtherionDB.Rules.maxCrystals && p.hand.Count > 1)
                    ? " (결정화하면 에테르 +1)"
                    : "";
                reason = $"에테르가 부족합니다 (필요 {def.lv} / 보유 {p.AvailableEther}){tail}";
                return false;
            }

            bool isAtkTurn = m.attackerIdx == playerIdx;
            if (def.type == "atk" && !isAtkTurn) { reason = "공격 마법은 내 공격 차례에만 놓을 수 있습니다."; return false; }
            if (def.type == "def" && isAtkTurn) { reason = "방어 마법은 내 방어 차례에만 놓을 수 있습니다."; return false; }

            if (def.IsUnit || def.IsFieldSpell)
            {
                if (!p.field.Any(x => x == null)) { reason = "전장에 빈 칸이 없습니다."; return false; }
            }
            else if (def.IsItem)
            {
                if (!p.field.Any(u => CanEquipItemToUnit(def, u)))
                {
                    reason = "장착할 수 있는 아군 유닛이 전장에 없습니다.";
                    return false;
                }
            }

            if (def.cost != null && def.cost["life"] != null)
            {
                int lifeCost = def.cost["life"].Value<int>();
                if (def.type == "hand" && p.life - lifeCost < 0)
                {
                    reason = "생명이 부족해 대가를 치를 수 없습니다.";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        public static bool CanEquipItemToUnit(CardDef itemDef, BattleCardInstance unit)
        {
            if (itemDef == null || !itemDef.IsItem || unit == null || !unit.Def.IsUnit) return false;
            if (unit.item != null) return false; // 이미 장착한 유닛
            if (unit.Def.group != itemDef.group) return false;
            if (unit.Def.anyItem || itemDef.cls == null || itemDef.cls.Count == 0 || itemDef.cls.Contains("공용"))
                return true;
            return itemDef.cls.Contains(unit.Def.cl);
        }

        public static bool PlayFieldCard(BattleMatch m, int playerIdx, int handIndex, int targetSlot, out string reason)
        {
            var p = m.players[playerIdx];
            if (handIndex < 0 || handIndex >= p.hand.Count) { reason = "잘못된 카드입니다."; return false; }
            var card = p.hand[handIndex];
            if (!CanPlayCard(m, playerIdx, card, out reason)) return false;
            if (!card.Def.IsUnit && !card.Def.IsFieldSpell) { reason = "전장 칸에 놓는 카드가 아닙니다."; return false; }

            int slot = (targetSlot >= 0 && targetSlot < p.field.Length && p.field[targetSlot] == null)
                ? targetSlot
                : Array.IndexOf(p.field, null);
            if (slot < 0) { reason = "전장이 가득 찼습니다."; return false; }

            p.hand.RemoveAt(handIndex);
            p.spent += card.Def.lv;
            p.committed = true;
            card.summonedTurn = m.turn;
            if (card.Def.IsUnit) ResetUnitTurn(card, m.combatRules);
            p.field[slot] = card;
            PackField(p);
            SyncPrepAuras(p);
            return true;
        }

        public static bool EquipItemFromHand(BattleMatch m, int playerIdx, int handIndex, int fieldSlot, out string reason)
        {
            var p = m.players[playerIdx];
            if (handIndex < 0 || handIndex >= p.hand.Count) { reason = "잘못된 카드입니다."; return false; }
            var itemCard = p.hand[handIndex];
            if (!CanPlayCard(m, playerIdx, itemCard, out reason)) return false;
            if (fieldSlot < 0 || fieldSlot >= p.field.Length) { reason = "잘못된 유닛 칸입니다."; return false; }
            var unit = p.field[fieldSlot];
            if (!CanEquipItemToUnit(itemCard.Def, unit)) { reason = "이 유닛에는 장착할 수 없습니다."; return false; }

            p.hand.RemoveAt(handIndex);
            p.spent += itemCard.Def.lv;
            p.committed = true;
            unit.item = itemCard;

            // 장착 즉시 생명 회복 아이템 ([생명 +N])
            var evName = itemCard.Def.item?["evName"]?.ToString() ?? "";
            if (evName.StartsWith("생명"))
            {
                string digits = new string(evName.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int healLife) && healLife > 0)
                    p.life = Math.Min(EtherionDB.Rules.lifeCap, p.life + healLife);
            }

            ResetUnitTurn(unit, m.combatRules);
            SyncPrepAuras(p);
            return true;
        }

        public static bool CastHandSpell(BattleMatch m, int playerIdx, int handIndex, out string summary)
        {
            var p = m.players[playerIdx];
            var o = m.players[1 - playerIdx];
            if (handIndex < 0 || handIndex >= p.hand.Count) { summary = "잘못된 카드입니다."; return false; }
            var card = p.hand[handIndex];
            if (!CanPlayCard(m, playerIdx, card, out summary) || card.Def.type != "hand") return false;

            p.hand.RemoveAt(handIndex);
            p.spent += card.Def.lv;
            p.committed = true;

            if (card.Def.cost?["life"] != null) p.life -= card.Def.cost["life"].Value<int>();
            if (card.Def.cost?["ether"] != null) p.reload += card.Def.cost["ether"].Value<int>();

            var logs = new List<string>();
            if (card.Def.ops != null)
            {
                foreach (var opTok in card.Def.ops)
                {
                    if (opTok is not JObject op) continue;
                    string opName = op["op"]?.ToString();
                    switch (opName)
                    {
                        case "swapLowHigh":
                            if (p.hand.Count > 0 && o.hand.Count > 0)
                            {
                                int i = 0, j = 0;
                                for (int k = 1; k < p.hand.Count; k++) if (p.hand[k].Def.lv < p.hand[i].Def.lv) i = k;
                                for (int k = 1; k < o.hand.Count; k++) if (o.hand[k].Def.lv > o.hand[j].Def.lv) j = k;
                                (p.hand[i], o.hand[j]) = (o.hand[j], p.hand[i]);
                                logs.Add($"{p.hand[i].Def.name} ↔ {o.hand[j].Def.name}");
                            }
                            break;
                        case "swapLeft":
                            if (p.hand.Count > 0 && o.hand.Count > 0)
                            {
                                (p.hand[0], o.hand[0]) = (o.hand[0], p.hand[0]);
                                logs.Add($"{p.hand[0].Def.name} ↔ {o.hand[0].Def.name}");
                            }
                            break;
                        case "draw":
                            int dn = op["n"]?.Value<int>() ?? 1;
                            int got = DrawCards(m, p, dn, free: true);
                            logs.Add($"카드 {got}장 뽑음");
                            break;
                        case "leftToBottom":
                            if (p.hand.Count > 0)
                            {
                                var left = p.hand[0];
                                p.hand.RemoveAt(0);
                                p.deck.Insert(0, left.id);
                                logs.Add($"{left.Def.name} 덱 맨 아래로");
                            }
                            break;
                        case "mirrorTwin":
                            var twin = o.hand.GroupBy(x => x.Def.name).Where(g => g.Count() >= 2)
                                .SelectMany(g => g).OrderByDescending(x => x.Def.lv).FirstOrDefault();
                            if (twin == null)
                            {
                                int d1 = DrawCards(m, p, 1, free: true);
                                logs.Add($"짝 없음 — 카드 {d1}장 뽑음");
                            }
                            else
                            {
                                o.hand.Remove(twin);
                                int slot = Array.IndexOf(p.field, null);
                                if (twin.Def.IsItem || twin.Def.type == "hand" || slot < 0)
                                    p.hand.Add(twin);
                                else
                                {
                                    twin.summonedTurn = m.turn;
                                    if (twin.Def.IsUnit) ResetUnitTurn(twin, m.combatRules);
                                    p.field[slot] = twin;
                                }
                                logs.Add($"{twin.Def.name} 탈취");
                            }
                            break;
                        case "handMod":
                            var hUnits = o.hand.Where(x => x.Def.IsUnit).ToList();
                            if (op["which"]?.ToString() != "all" && hUnits.Count > 1) hUnits = hUnits.Take(1).ToList();
                            foreach (var hu in hUnits)
                            {
                                hu.permMod.a += op["a"]?.Value<int>() ?? 0;
                                hu.permMod.d += op["d"]?.Value<int>() ?? 0;
                                hu.permMod.h += op["h"]?.Value<int>() ?? 0;
                                if (PrintedStats(hu).h <= 0)
                                {
                                    o.hand.Remove(hu);
                                    o.burn.Add(hu.id);
                                    logs.Add($"{hu.Def.name} 소각");
                                }
                                else logs.Add($"{hu.Def.name} 약화");
                            }
                            break;
                        case "handCurse":
                            var cUnits = o.hand.Where(x => x.Def.IsUnit).ToList();
                            int take = op["which"]?.ToString() == "all" ? cUnits.Count : (op["k"]?.Value<int>() ?? 1);
                            string cKind = op["kind"]?.ToString() ?? "fear";
                            int cn = op["n"]?.Value<int>() ?? 1;
                            foreach (var cu in cUnits.Take(take))
                            {
                                if (cKind == "plague") cu.handPlague += cn;
                                else cu.handFear += cn;
                                logs.Add($"{cu.Def.name} [{(cKind == "plague" ? "역병" : "공포")} {cn}]");
                            }
                            break;
                        case "handBurn":
                            int bn = op["n"]?.Value<int>() ?? 1;
                            for (int b = 0; b < bn && o.hand.Count > 0; b++)
                            {
                                int rIdx = m.rng.NextInt(o.hand.Count);
                                var burned = o.hand[rIdx];
                                o.hand.RemoveAt(rIdx);
                                o.burn.Add(burned.id);
                                logs.Add($"{burned.Def.name} 소각");
                            }
                            break;
                    }
                }
            }

            p.burn.Add(card.id);
            summary = logs.Count > 0 ? string.Join(" · ", logs) : card.Def.text;
            CheckGameOver(m);
            return true;
        }

        public static bool SwapFieldSlots(PlayerBattleState p, int slotA, int slotB)
        {
            if (slotA < 0 || slotA >= p.field.Length || slotB < 0 || slotB >= p.field.Length || slotA == slotB)
                return false;
            if (p.field[slotA] == null || p.field[slotB] == null) return false;
            (p.field[slotA], p.field[slotB]) = (p.field[slotB], p.field[slotA]);
            SyncPrepAuras(p);
            return true;
        }

        public static bool ShuffleHand(BattleMatch m, int playerIdx, out string reason)
        {
            var p = m.players[playerIdx];
            if (p.shuffled) { reason = "한 턴에 한 번만 셔플할 수 있습니다."; return false; }
            if (p.committed) { reason = "이미 카드를 내거나 결정화한 뒤에는 셔플할 수 없습니다."; return false; }
            if (p.hand.Count == 0 || p.deck.Count == 0) { reason = "셔플할 카드가 없습니다."; return false; }

            int cnt = p.hand.Count;
            foreach (var it in p.hand) p.deck.Add(it.id);
            p.hand.Clear();
            ShuffleList(p.deck, ref m.rng);
            DrawCards(m, p, cnt, free: true);
            p.shuffled = true;
            reason = null;
            return true;
        }

        public static List<BattleStep> EndPrepStep(BattleMatch m)
        {
            if (m.phase == MatchPhase.PrepAttack)
            {
                m.prepPlayerIdx = 1 - m.attackerIdx;
                m.phase = MatchPhase.PrepDefense;
                return null;
            }
            if (m.phase == MatchPhase.PrepDefense)
            {
                m.phase = MatchPhase.Combat;
                uint combatSeed = (uint)(m.rng.NextFloat() * uint.MaxValue);
                var steps = ResolveCombatOnMatch(m, combatSeed, null);
                return steps;
            }
            return null;
        }

        public static List<BattleStep> ResolveCombatOnMatch(BattleMatch m, uint combatSeed, Dictionary<string, bool> coinOverrides)
        {
            var steps = RunCombatCore(m.players, m.attackerIdx, m.turn, record: true, combatSeed, m.combatRules, coinOverrides, out var broken);
            foreach (var br in broken)
            {
                m.brokenCards.Add(br);
                if (br.ownerIdx == 1 && br.how == "unit") m.playerKillCount++;
            }

            // 전투 후 돌아오는 물결 / 영혼 강탈 핸드 회수 및 다음 턴 전환
            foreach (var p in m.players)
            {
                foreach (string retId in p.pendingHandReturn)
                {
                    p.hand.Add(new BattleCardInstance { uid = m.nextUid++, id = retId });
                }
                p.pendingHandReturn.Clear();
            }

            if (!CheckGameOver(m))
            {
                m.turn++;
                m.attackerIdx = 1 - m.attackerIdx;
                BeginTurn(m, firstTurn: false);
            }
            return steps;
        }

        public static bool CheckGameOver(BattleMatch m)
        {
            bool d0 = m.players[0].life < 0 || m.players[0].deck.Count == 0;
            bool d1 = m.players[1].life < 0 || m.players[1].deck.Count == 0;
            if (!d0 && !d1) return false;

            m.phase = MatchPhase.GameOver;
            if (d0 && d1)
            {
                int nextAtk = 1 - m.attackerIdx;
                m.winnerIdx = 1 - nextAtk;
                m.endReason = "동시 소진";
            }
            else if (d0)
            {
                m.winnerIdx = 1;
                m.endReason = m.players[0].life < 0 ? "생명 소진" : "덱 소진";
            }
            else
            {
                m.winnerIdx = 0;
                m.endReason = m.players[1].life < 0 ? "상대 생명 격파" : "상대 덱 소진";
            }
            return true;
        }

        // =====================================================================
        // 스탯 · 핀(고정/버팀/눌림) · 능력 · 코인 계산
        // =====================================================================

        public static Dictionary<string, char> GetPinModes(BattleCardInstance it)
        {
            var res = new Dictionary<string, char>();
            if (it?.Def == null) return res;

            void ApplyFrom(JObject lockObj, JObject pinObj, bool isItem, JObject itemRaw)
            {
                if (isItem && itemRaw?["set"] != null)
                {
                    res["a"] = 'U'; res["d"] = 'U'; res["h"] = 'U';
                }
                if (lockObj != null)
                {
                    foreach (var p in lockObj.Properties())
                        if (p.Value.Type == JTokenType.Boolean && p.Value.Value<bool>()) res[p.Name] = 'U';
                }
                if (pinObj != null)
                {
                    foreach (var p in pinObj.Properties())
                    {
                        string s = p.Value.ToString();
                        if (!string.IsNullOrEmpty(s)) res[p.Name] = s[0];
                    }
                }
            }

            ApplyFrom(it.Def.lockObj, it.Def.pin, false, null);
            if (it.item?.Def != null)
                ApplyFrom(it.item.Def.lockObj, it.item.Def.pin, true, it.item.Def.item);
            if (res.TryGetValue("h", out char hm) && hm == 'L') res["h"] = 'U';
            return res;
        }

        private static bool PinBlocksMod(char mode, int val)
            => mode == 'L' || (mode == 'U' && val < 0) || (mode == 'D' && val > 0);

        public static StatTriplet PrintedStats(BattleCardInstance it)
        {
            var c = it.Def;
            var im = it.item?.Def?.item;
            if (im?["set"] is JObject setObj)
            {
                return new StatTriplet
                {
                    a = setObj["a"]?.Value<int>() ?? 0,
                    d = setObj["d"]?.Value<int>() ?? 0,
                    h = setObj["h"]?.Value<int>() ?? 1
                };
            }
            var s = new StatTriplet
            {
                a = c.a + (it.item?.Def?.a ?? 0),
                d = c.d + (it.item?.Def?.d ?? 0),
                h = c.h + (it.item?.Def?.h ?? 0)
            };
            if (im?["to"] is JObject toObj)
            {
                foreach (var p in toObj.Properties())
                    s.Set(p.Name, p.Value.Value<int>());
            }
            var pm = GetPinModes(it);
            foreach (var st in new[] { "a", "d", "h" })
            {
                int mod = it.permMod.Get(st);
                if (mod != 0 && (!pm.TryGetValue(st, out char m) || !PinBlocksMod(m, mod)))
                    s.Add(st, mod);
            }
            return s;
        }

        public static void ResetUnitTurn(BattleCardInstance it, CombatRulesModifier rules = null)
        {
            var keep = it.keep ?? new UnitKeepState();
            it.keep = keep;
            if (it.t != null)
            {
                it.t.lookCardId = null;
                it.t.disabledAbils.Clear();
                it.t.grantedNum.Clear();
                it.t.grantedBool.Clear();
            }

            var pr = PrintedStats(it);
            var b = pr;
            if (rules != null)
            {
                b.d += rules.defAll;
                b.h += rules.hpAll;
            }
            b.a += keep.grow.a;
            b.d += keep.grow.d;
            b.h += keep.grow.h;

            var pm = GetPinModes(it);
            var pinA = pm.TryGetValue("a", out char ma) ? PinBound.Create(ma, pr.a) : default;
            var pinD = pm.TryGetValue("d", out char md) ? PinBound.Create(md, pr.d) : default;
            var pinH = pm.TryGetValue("h", out char mh) ? PinBound.Create(mh, pr.h) : default;

            b.a = pinA.Clamp(b.a);
            b.d = pinD.Clamp(b.d);
            b.h = Math.Max(1, pinH.Clamp(b.h));

            it.t = new UnitTurnState
            {
                a = b.a, d = b.d, h = b.h,
                rb = b,
                pinA = pinA, pinD = pinD, pinH = pinH,
                alive = true
            };

            var ab = GetAbilities(it);
            it.t.ward = ab.ward;
            it.t.thorns = ab.thorns;
            it.t.taunt = ab.taunt;
            it.t.coins = BuildCoinDefs(it);

            // 피의 맹세 머금은 피
            if (keep.bloodStored.Count > 0)
            {
                it.t.a += keep.bloodStored.Sum(x => x.a);
                it.t.ApplyPins();
            }
            // 감전
            if (keep.shockAmount > 0)
            {
                it.t.a = Math.Max(0, it.t.a - keep.shockAmount);
                it.t.ApplyPins();
            }
            // 핸드 저주 전장 유입
            if (!keep.hcImported && (it.handFear > 0 || it.handPlague > 0))
            {
                keep.hcImported = true;
                if (it.handFear > 0) keep.curseFear.Add(new TimedStackEntry { n = it.handFear, turn = -1 });
                if (it.handPlague > 0) keep.cursePlague.Add(new TimedStackEntry { n = it.handPlague, turn = -1 });
            }
        }

        public static AbilitySheet GetAbilities(BattleCardInstance it)
        {
            var s = new AbilitySheet();
            if (it?.Def == null) return s;

            var g = it.Def.gift;
            var im = it.item?.Def?.item;
            var t = it.t;

            int Num(string k)
            {
                int v = 0;
                if (g?[k] != null && g[k].Type == JTokenType.Integer) v += g[k].Value<int>();
                if (im?[k] != null && im[k].Type == JTokenType.Integer) v += im[k].Value<int>();
                if (t != null && t.grantedNum.TryGetValue(k, out int gv)) v += gv;
                if (t != null && t.auraBonus.TryGetValue(k, out int av)) v += av;
                return v;
            }

            bool Any(string k)
            {
                bool b = (g?[k] != null && (g[k].Type == JTokenType.Boolean ? g[k].Value<bool>() : g[k].Value<int>() > 0))
                      || (im?[k] != null && (im[k].Type == JTokenType.Boolean ? im[k].Value<bool>() : im[k].Value<int>() > 0))
                      || (t != null && (t.grantedBool.Contains(k) || (t.grantedNum.TryGetValue(k, out int gv) && gv > 0)))
                      || (t != null && t.auraBonus.TryGetValue(k, out int av) && av > 0);
                return b;
            }

            static int ParseAmp(JObject obj)
            {
                string ev = obj?["evName"]?.ToString();
                if (string.IsNullOrEmpty(ev) || !ev.StartsWith("증폭")) return 0;
                string digits = new string(ev.Where(char.IsDigit).ToArray());
                return int.TryParse(digits, out int n) ? n : 0;
            }

            s.shield = Any("shield");
            s.ward = Num("ward");
            s.thorns = Num("thorns");
            s.shred = Any("shred");
            s.crit = Any("crit");
            s.chain = Any("chain");
            s.ranged = Any("ranged");
            s.magic = Any("magic");
            s.aura = Num("aura");
            s.arcane = Num("arcane");
            s.heal = Num("heal");
            s.calm = Num("calm");
            s.swell = Any("swell");
            s.tidal = Num("tidal");
            s.ignite = Num("ignite");
            s.farmor = Num("farmor");
            s.shock = Num("shock");
            s.conduct = Any("conduct");
            s.regen = Num("regen");
            s.bash = Any("bash");
            s.taunt = Any("taunt");
            s.purify = Any("purify");
            s.firm = Any("firm");
            s.mesmer = Any("mesmer");
            s.huntfire = Any("huntfire");
            s.riposte = Any("riposte");
            s.overload = Any("overload");
            s.devour = Any("devour");
            s.drain = Any("drain");
            s.flow = Any("flow");
            s.judge = Any("judge");
            s.sentry = Any("sentry");
            s.mark = Any("mark");
            s.rob = Any("rob");
            s.leech = Any("leech");
            s.veil = Any("veil");
            s.pact = Num("pact");
            s.bleed = Num("bleed");
            s.uniqueKey = g?["u"]?.ToString();

            int snG = (g?["every"]?.Value<bool>() == true) ? (g["throw"]?.Value<int>() ?? 0) : 0;
            int snI = (im?["every"]?.Value<bool>() == true) ? (im["throw"]?.Value<int>() ?? 0) : 0;
            int snAu = t != null && t.auraBonus.TryGetValue("snipe", out int sa) ? sa : 0;
            s.snipe = snG + snI + snAu;
            s.throwDmg = (im?["every"]?.Value<bool>() != true) ? (im?["throw"]?.Value<int>() ?? 0) : 0;
            s.amp = ParseAmp(g) + ParseAmp(im) + Num("amp");

            if (t != null && t.disabledAbils.Count > 0)
            {
                foreach (string ko in t.disabledAbils)
                {
                    if (!AbilKoToKey.TryGetValue(ko, out string key)) continue;
                    switch (key)
                    {
                        case "shield": s.shield = false; break;
                        case "ward": s.ward = 0; break;
                        case "thorns": s.thorns = 0; break;
                        case "shred": s.shred = false; break;
                        case "crit": s.crit = false; break;
                        case "chain": s.chain = false; break;
                        case "ranged": s.ranged = false; break;
                        case "magic": s.magic = false; break;
                        case "arcane": s.arcane = 0; break;
                        case "heal": s.heal = 0; break;
                        case "calm": s.calm = 0; break;
                        case "swell": s.swell = false; break;
                        case "tidal": s.tidal = 0; break;
                        case "snipe": s.snipe = 0; break;
                        case "amp": s.amp = 0; break;
                        case "rob": s.rob = false; break;
                        case "leech": s.leech = false; break;
                        case "veil": s.veil = false; break;
                        case "pact": s.pact = 0; break;
                        case "bleed": s.bleed = 0; break;
                        case "ignite": s.ignite = 0; break;
                        case "farmor": s.farmor = 0; break;
                        case "regen": s.regen = 0; break;
                        case "bash": s.bash = false; break;
                        case "taunt": s.taunt = false; break;
                        case "purify": s.purify = false; break;
                        case "firm": s.firm = false; break;
                        case "mesmer": s.mesmer = false; break;
                        case "conduct": s.conduct = false; break;
                        case "shock": s.shock = 0; break;
                    }
                }
            }
            return s;
        }

        public static List<RolledCoinPart> BuildCoinDefs(BattleCardInstance it)
        {
            var list = new List<RolledCoinPart>();
            var c = it.Def;
            var imRaw = it.item?.Def?.item;
            var pm = GetPinModes(it);
            var toObj = imRaw?["to"] as JObject;

            if (imRaw?["set"] == null && c.co != null)
            {
                foreach (var cd in c.co)
                {
                    if (pm.TryGetValue(cd.st, out char m) && m == 'L') continue;
                    if (toObj != null && toObj[cd.st] != null) continue;
                    for (int i = 0; i < cd.n; i++)
                        list.Add(new RolledCoinPart { st = cd.st, v = cd.v, src = "u" });
                }
            }
            if (it.item?.Def?.co != null)
            {
                foreach (var cd in it.item.Def.co)
                {
                    if (pm.TryGetValue(cd.st, out char m) && m == 'L') continue;
                    for (int i = 0; i < cd.n; i++)
                        list.Add(new RolledCoinPart { st = cd.st, v = cd.v, src = "i" });
                }
            }

            var nth = new Dictionary<string, int>();
            foreach (var p in list)
            {
                nth.TryGetValue(p.st, out int cur);
                cur++;
                nth[p.st] = cur;
                p.groupIndex = (cur - 1) % 5;
            }
            return list;
        }

        public static List<CoinGroupResult> GroupCoins(List<RolledCoinPart> parts)
        {
            var map = new Dictionary<int, CoinGroupResult>();
            foreach (var p in parts)
            {
                if (!map.TryGetValue(p.groupIndex, out var g))
                {
                    g = new CoinGroupResult { groupIndex = p.groupIndex, heads = p.heads == true };
                    map[p.groupIndex] = g;
                }
                int idx = g.parts.FindIndex(x => x.st == p.st);
                if (idx >= 0) g.parts[idx] = (p.st, g.parts[idx].v + p.v);
                else g.parts.Add((p.st, p.v));
            }
            return map.Values.OrderBy(x => x.groupIndex).ToList();
        }

        // =====================================================================
        // 전투 본체 (RunCombatCore)
        // =====================================================================

        public static List<BattleStep> RunCombatCore(
            PlayerBattleState[] players,
            int attackerIdx,
            int turn,
            bool record,
            uint seed,
            CombatRulesModifier rules,
            Dictionary<string, bool> coinOverrides,
            out List<(int ownerIdx, string cardId, string how)> brokenOut)
        {
            var X = new CombatCtx
            {
                P = players,
                ai = attackerIdx,
                turn = turn,
                rec = record,
                rng = new Mulberry32(seed),
                rules = rules ?? new CombatRulesModifier(),
                coinOverrides = coinOverrides
            };

            var A = X.P[X.ai];
            var D = X.P[1 - X.ai];

            for (int s = 0; s < A.field.Length; s++)
                if (A.field[s] != null && A.field[s].Def.IsFieldSpell)
                    X.pend.Add(new PendingSpell { owner = A, card = A.field[s], who = "atk", slot1Based = s + 1 });
            for (int s = 0; s < D.field.Length; s++)
                if (D.field[s] != null && D.field[s].Def.IsFieldSpell)
                    X.pend.Add(new PendingSpell { owner = D, card = D.field[s], who = "def", slot1Based = s + 1 });

            var acted = new HashSet<BattleCardInstance>();

            bool IsAnyoneDead()
            {
                for (int i = 0; i < 2; i++)
                {
                    int owed = GetSacrificeOwed(X, i);
                    if (X.P[i].life + owed < 0) return true;
                }
                return false;
            }

            bool IsSpellReady(PendingSpell q)
            {
                if (q.card.Def.opening) return true;
                if (q.who == "atk")
                {
                    for (int i = 0; i < A.field.Length; i++)
                    {
                        var u = A.field[i];
                        if (u != null && u.Def.IsUnit && i + 1 < q.slot1Based && !acted.Contains(u) && u.t.alive)
                            return false;
                    }
                    return true;
                }
                else
                {
                    for (int i = 0; i < D.field.Length; i++)
                    {
                        var u = D.field[i];
                        if (u != null && u.Def.IsUnit && u.t.alive && i + 1 < q.slot1Based)
                            return false;
                    }
                    return true;
                }
            }

            void Sweep(List<int> extraUids = null, int dur = 500)
            {
                var gone = extraUids != null ? new List<int>(extraUids) : new List<int>();
                PreSweepHooks(X);
                MartyrSweep(X);
                OathSweep(X);

                foreach (var p in X.P)
                {
                    for (int s = 0; s < p.field.Length; s++)
                    {
                        var it = p.field[s];
                        if (it != null && it.Def.IsUnit && !it.t.alive)
                        {
                            gone.Add(it.uid);
                            p.field[s] = it.t.bombAt ? SpawnTimebombKeg(X) : null;
                            var origOwner = it.fromOwner.HasValue ? X.P[it.fromOwner.Value] : p;

                            if (!it.phantom)
                            {
                                if (!it.Def.token)
                                    BuryDeadUnit(X, it, p, origOwner);
                                else if (!string.IsNullOrEmpty(it.keep.reviveCardId))
                                {
                                    origOwner.burn.Add(it.keep.reviveCardId);
                                    if (X.rec) X.broken.Add((origOwner.idx, it.keep.reviveCardId, "unit"));
                                }
                            }
                            if (it.item != null)
                            {
                                var itemOwner = it.item.fromOwner.HasValue ? X.P[it.item.fromOwner.Value] : origOwner;
                                itemOwner.burn.Add(it.item.id);
                                if (X.rec) X.broken.Add((itemOwner.idx, it.item.id, "item"));
                            }
                        }
                    }
                    PackField(p);
                }

                foreach (var q in X.pend) q.slot1Based = Array.IndexOf(q.owner.field, q.card) + 1;
                SyncCombatAuras(X);
                if (gone.Count > 0) PushStep(X, new BattleStep { shatterUids = gone, durationMs = dur });
                if (PostSweepSpawns(X))
                    foreach (var q in X.pend) q.slot1Based = Array.IndexOf(q.owner.field, q.card) + 1;
            }

            void FireSpells(bool fireAll)
            {
                string lastWho = null;
                while (true)
                {
                    var la = X.pend.Where(z => z.who == "atk" && (fireAll || IsSpellReady(z))).OrderBy(z => z.slot1Based).ToList();
                    var ld = X.pend.Where(z => z.who == "def" && (fireAll || IsSpellReady(z))).OrderBy(z => z.slot1Based).ToList();
                    PendingSpell q = null;
                    if (la.Count > 0 && ld.Count > 0) q = lastWho == "atk" ? ld[0] : la[0];
                    else q = la.FirstOrDefault() ?? ld.FirstOrDefault();

                    if (q == null || IsAnyoneDead()) return;
                    lastWho = q.who;
                    X.pend.Remove(q);

                    PushStep(X, new BattleStep { actUid = q.card.uid, revealSpellUid = q.card.uid, durationMs = 750 });
                    CastFieldSpell(X, q.owner.idx, q.card, q.slot1Based);
                    PushStep(X, new BattleStep { castSpellId = q.card.id, actUid = q.card.uid, durationMs = 680 });

                    int idx = Array.IndexOf(q.owner.field, q.card);
                    if (idx >= 0) q.owner.field[idx] = null;
                    var origOwner = q.card.fromOwner.HasValue ? X.P[q.card.fromOwner.Value] : q.owner;
                    origOwner.burn.Add(q.card.id);
                    if (X.rec) X.broken.Add((origOwner.idx, q.card.id, "spell"));
                    Sweep(new List<int> { q.card.uid }, 460);
                }
            }

            // 1. 전투 시작 처리
            SyncCombatAuras(X);
            for (int i = 0; i < 2; i++) X.a2LifeStart[i] = X.P[i].dawnLight.HasValue ? X.P[i].life : null;
            RollShieldAndEyeCoins(X);
            RunStartPurify(X);
            RunCurseTick(X, () => Sweep());
            RunSpecialCombatStart(X);
            RunMermaidTideStart(X);
            RunUniqueCombatStart(X, () => Sweep());
            RunGoblinBurnTick(X, () => Sweep());
            FireSpells(false);
            if (!IsAnyoneDead() && DetonateScheduledBombs(X, () => Sweep()))
                FireSpells(false);

            // 2. 공격 대기열 순차 교전
            while (!IsAnyoneDead())
            {
                var au = A.field.FirstOrDefault(u => u != null && u.Def.IsUnit && u.t.alive && !acted.Contains(u));
                if (au == null) break;
                acted.Add(au);

                if (!au.t.rest && !au.Def.still)
                {
                    var ab = GetAbilities(au);
                    if (ab.snipe > 0)
                    {
                        ExecuteSnipe(X, au, ab.snipe);
                        Sweep();
                        if (IsAnyoneDead()) break;
                    }
                    if (au.t.alive && QueueOf(D).Count > 0)
                        RunRegenTick(X);

                    if (au.t.alive)
                    {
                        bool hasClash = QueueOf(D).Count > 0;
                        X.currentClash = null;
                        AttackOne(X, au);
                        RunMermaidSwell(X);
                        RunMermaidHeal(X);
                        Sweep();
                        if (IsAnyoneDead()) break;
                        if (hasClash && RunBleedTick(X))
                        {
                            Sweep();
                            if (IsAnyoneDead()) break;
                        }
                    }
                }
                FireSpells(false);
            }

            if (IsAnyoneDead())
            {
                Log(X, "생명이 다해 전투가 즉시 종료되었습니다.", "bad");
                PushStep(X, new BattleStep { durationMs = 300 });
                brokenOut = X.broken;
                return X.steps;
            }

            // 3. 전투 종료 마법 · 여진 정리
            FireSpells(true);
            Sweep();
            RunVictoryRoarEnd(X);
            RunRetributionEnd(X, () => Sweep());
            RunDawnLightEnd(X);
            RunUniqueCombatEnd(X, () => Sweep());

            foreach (var p in X.P)
            {
                foreach (var u in p.field)
                {
                    if (u != null && u.Def.IsUnit && u.keep.shockTurn <= X.turn)
                    {
                        u.keep.shockTurn = -1;
                        u.keep.shockAmount = 0;
                    }
                }
            }
            RunOathEnd(X);
            ReturnMindControlledUnits(X);

            bool anyTempFaded = false;
            foreach (var p in X.P)
            {
                foreach (var u in p.field)
                {
                    if (u != null && u.Def.IsUnit && u.tokTemp && u.t.alive)
                    {
                        u.t.alive = false;
                        anyTempFaded = true;
                    }
                }
            }
            if (anyTempFaded) Sweep();

            PushStep(X, new BattleStep { durationMs = 260 });
            brokenOut = X.broken;
            return X.steps;
        }

        // =====================================================================
        // 교전(AttackOne) · 피해(Hurt) · 마법 발동(CastFieldSpell)
        // =====================================================================

        private static int HitCalc(int a, int d)
        {
            if (a < 0) a = 0;
            return a > d ? a - d : 0;
        }

        private static int HurtUnit(CombatCtx X, BattleCardInstance u, int dmg, string tag = null, bool ignoreLinkDef = false)
        {
            if (u == null || !u.t.alive || dmg <= 0) return 0;

            if (X.castBy.HasValue && X.P[1 - X.castBy.Value].field.Contains(u))
                u.t.zap = true; // [전도] 표식

            int calmCut = GetMermaidCalmCut(X, u);
            if (calmCut > 0)
            {
                dmg -= calmCut;
                if (dmg <= 0) { Float(X, u.uid.ToString(), "바다의 보호", "shield block"); return 0; }
            }

            if (u.t.shield)
            {
                u.t.shield = false;
                int blocked = (dmg + 1) / 2;
                dmg -= blocked;
                RecordCelestialBlock(X, u, blocked);
                Float(X, u.uid.ToString(), $"보호막 −{blocked}", "shield block");
                if (dmg <= 0) return 0;
            }

            if (u.t.ward > 0 && !u.t.wardUsed)
            {
                u.t.wardUsed = true;
                int red = Math.Min(dmg, u.t.ward);
                dmg -= red;
                RecordCelestialBlock(X, u, red);
                Float(X, u.uid.ToString(), red >= dmg + red ? "가호" : $"가호 −{red}", "shield block");
                if (dmg <= 0) return 0;
            }

            dmg = ApplySteelLinkSplit(X, u, dmg, tag, ignoreLinkDef);
            if (dmg <= 0) return 0;

            int actualLost = Math.Min(dmg, u.t.HpLeft);
            int ownerIdx = Array.FindIndex(X.P, p => p.field.Contains(u));
            if (ownerIdx >= 0 && X.a2WoundActive[ownerIdx] && actualLost > 0)
                AddDawnLight(X, ownerIdx, actualLost, u.uid.ToString());

            u.t.dmg += dmg;
            Float(X, u.uid.ToString(), string.IsNullOrEmpty(tag) ? $"−{dmg}" : $"{tag} −{dmg}", "dmg");

            if (u.t.HpLeft <= 0 && u.t.endure)
            {
                u.t.endure = false;
                u.t.dmg = u.t.h - 1;
                Float(X, u.uid.ToString(), "불굴 ♥1", "shield");
                return dmg;
            }
            if (u.t.HpLeft <= 0)
            {
                u.t.alive = false;
                if (X.rec) X.curDeaths.Add(($"{u.Def.name} 쓰러짐", "bad"));
            }
            return dmg;
        }

        private static void ExecuteSnipe(CombatCtx X, BattleCardInstance u, int totalSnipe)
        {
            var D = X.P[1 - X.ai];
            // 칸별 발동 지원 (최대 3발 분리)
            int rem = totalSnipe;
            var pieces = new List<int>();
            int gSnipe = (u.Def.gift?["every"]?.Value<bool>() == true) ? (u.Def.gift["throw"]?.Value<int>() ?? 0) : 0;
            int iSnipe = (u.item?.Def?.item?["every"]?.Value<bool>() == true) ? (u.item.Def.item["throw"]?.Value<int>() ?? 0) : 0;
            if (gSnipe > 0 && rem > 0) { int x = Math.Min(rem, gSnipe); pieces.Add(x); rem -= x; }
            if (iSnipe > 0 && rem > 0) { int x = Math.Min(rem, iSnipe); pieces.Add(x); rem -= x; }
            if (rem > 0) pieces.Add(rem);

            foreach (int shot in pieces)
            {
                var foes = QueueOf(D);
                if (foes.Count == 0 || !u.t.alive) break;
                var tg = foes.OrderBy(f => f.t.HpLeft).First();
                Float(X, tg.uid.ToString(), "◎ " + tg.Def.name, "aim");
                PushStep(X, new BattleStep { actUid = u.uid, tgtKey = tg.uid.ToString(), isSnipe = true, durationMs = 340 });

                if (!TryWingBlock(X, D, tg, "사격") && !TryEyeDodge(X, tg))
                {
                    HurtUnit(X, tg, shot, "사격", true);
                    ApplySpecialMark(X, u, tg);
                }
                if (!tg.t.alive) tg.t.killerUid = u.uid;
                PushStep(X, new BattleStep { actUid = u.uid, tgtKey = tg.uid.ToString(), isHit = true, isSnipe = true, durationMs = 460 });
            }
        }

        private static void AttackOne(CombatCtx X, BattleCardInstance Au)
        {
            var A = X.P[X.ai];
            var D = X.P[1 - X.ai];
            var Du = QueueOf(D).FirstOrDefault();

            if (Du == null)
            {
                int dmg = Au.Def.lv;
                PushStep(X, new BattleStep { actUid = Au.uid, tgtKey = "life" + D.idx, isDirectLife = true, durationMs = 360 });
                D.life -= dmg;
                X.directLifeDealt += dmg;
                Float(X, "life" + D.idx, $"−{dmg}", "dmg big");
                if (X.directHitReceived[D.idx] == 0)
                {
                    X.directHitReceived[D.idx] = 1;
                    D.bonus += 1;
                    Float(X, "crys" + D.idx, "다음 턴 에테르 +1", "heal");
                }
                Log(X, $"{Au.Def.name} 직접 공격 → {D.name} 생명 −{dmg}", "bad");
                PushStep(X, new BattleStep { actUid = Au.uid, tgtKey = "life" + D.idx, isHit = true, isDirectLife = true, durationMs = 520 });
                return;
            }

            var ab = GetAbilities(Au);
            var abD = GetAbilities(Du);
            var behind = Au.t.pierce ? QueueOf(D).FirstOrDefault(f => f != Du) : null;

            X.clashN++;
            Au.t.jam = abD.uniqueKey == "jam";
            Du.t.jam = ab.uniqueKey == "jam";

            var coinsA = RollClashCoins(X, Au, keepDef: false);
            var coinsD = RollClashCoins(X, Du, keepDef: true, out bool keptD);

            if (coinsA.Count > 0 || (coinsD.Count > 0 && !keptD))
            {
                var clashRec = new CoinClashRecord
                {
                    clashNumber = X.clashN,
                    attackerUid = Au.uid,
                    defenderUid = Du.uid,
                    attackerPlayerIdx = A.idx,
                    defenderPlayerIdx = D.idx,
                    defenderKept = keptD,
                    attackerGroups = GroupCoins(coinsA),
                    defenderGroups = GroupCoins(coinsD)
                };
                PushStep(X, new BattleStep { coinClash = clashRec, durationMs = 0 });

                if (coinsA.Count > 0) ApplyRolledCoinsToUnit(X, Au, coinsA);
                if (coinsD.Count > 0 && !keptD) ApplyRolledCoinsToUnit(X, Du, coinsD);
            }

            if (!Au.t.alive || !Du.t.alive) return;

            // [투척] 장착 턴 1회
            if (ab.throwDmg > 0 && !Au.t.thrown && Au.item != null && Au.item.summonedTurn == X.turn)
            {
                Au.t.thrown = true;
                int slotDu = Array.IndexOf(D.field, Du);
                var thrTgt = LiveUnits(D).Where(f => f != Du)
                    .OrderByDescending(f => Math.Abs(Array.IndexOf(D.field, f) - slotDu))
                    .ThenByDescending(f => Array.IndexOf(D.field, f))
                    .FirstOrDefault();
                if (thrTgt != null && !TryWingBlock(X, D, thrTgt, "투척") && !TryEyeDodge(X, thrTgt))
                {
                    HurtUnit(X, thrTgt, ab.throwDmg, "투척", true);
                    if (!thrTgt.t.alive) thrTgt.t.killerUid = Au.uid;
                }
            }

            int aA = Au.t.a;
            int dd = ab.magic ? 0 : Du.t.d;
            int mesA = ab.mesmer ? CountTotalCoinsOnUnit(Du) : 0;
            if (mesA > 0) Float(X, Au.uid.ToString(), $"매혹 +{mesA}", "buff");

            int baseClashDmg = (ab.arcane > 0 && aA > 0)
                ? aA + Math.Min(ab.arcane, Math.Max(0, Du.t.d))
                : HitCalc(aA, dd);

            int dealt = baseClashDmg + mesA + GetSpecialHuntBonus(X, Au, Du) + GetConductBonus(X, Au, Du);
            int blocked = (ab.arcane > 0 && aA > 0) ? 0 : Math.Min(Math.Max(0, aA), Math.Max(0, dd));
            X.currentClash = new[] { Au, Du };

            if (dealt > 0 && Du.t.alive && TryEyeDodge(X, Du))
                dealt = 0;
            dealt = ApplyAbyssVeil(X, Au, Du, dealt);

            bool isCrit = false;
            int? chainUid = null, pierceUid = null;

            if (Du.t.alive)
            {
                int hpBefore = Du.t.HpLeft;
                int got = dealt > 0 ? HurtUnit(X, Du, dealt, null, ab.magic) : 0;
                if (dealt <= 0) Float(X, Du.uid.ToString(), "0", "miss");

                ApplyAbyssLeech(X, Au, got, hpBefore);

                if (ab.crit && got > 0 && Du.t.alive && Du.t.HpLeft > 1)
                {
                    int cut = Du.t.HpLeft - 1;
                    Du.t.dmg += cut;
                    got += cut;
                    isCrit = true;
                    Float(X, Du.uid.ToString(), "치명 ♥1", "dmg big");
                }
                if (ab.shred && Du.t.d > 0 && aA > 0)
                {
                    int red = Math.Min(aA, Du.t.d);
                    Du.t.d -= red;
                    Du.t.ApplyPins();
                    Float(X, Du.uid.ToString(), $"관통 ⛨−{red}", "debuff");
                }

                // [연쇄]
                if (ab.chain && !Du.t.alive && got > hpBefore)
                {
                    var nx = QueueOf(D).FirstOrDefault();
                    if (nx != null)
                    {
                        int nd = ab.magic ? 0 : nx.t.d;
                        int ch = HitCalc(got - hpBefore, nd);
                        chainUid = nx.uid;
                        if (ch > 0)
                        {
                            HurtUnit(X, nx, ch, "연쇄", ab.magic);
                            if (!nx.t.alive) { nx.t.killerUid = Au.uid; nx.t.killVia = "chain"; }
                        }
                        else Float(X, nx.uid.ToString(), "연쇄 막음", "miss");
                    }
                }

                // [꿰뚫기]
                if (behind != null && behind.t.alive)
                {
                    int pr = HitCalc(aA, behind.t.d);
                    pierceUid = behind.uid;
                    if (pr > 0)
                    {
                        HurtUnit(X, behind, pr, "꿰뚫기");
                        if (!behind.t.alive) { behind.t.killerUid = Au.uid; behind.t.killVia = "pierce"; }
                    }
                    else Float(X, behind.uid.ToString(), "막음", "miss");
                }

                OnClashHitEffects(X, Au, Du, got, isCounter: false);
                if (Du.t.thorns > 0 && Au.t.alive && got > 0)
                    HurtUnit(X, Au, Du.t.thorns, "가시", true);

                ApplySpecialRiposteAndDrain(X, Au, Du, blocked);
                if (got > 0) ApplySpecialMark(X, Au, Du);
                ApplyGoblinIgniteAndArmor(X, Au, Du);
                ApplyKeraunShock(X, Au, Du);
            }

            PushStep(X, new BattleStep
            {
                actUid = Au.uid,
                tgtKey = Du.uid.ToString(),
                isHit = true,
                isCrit = isCrit,
                chainUid = chainUid,
                pierceUid = pierceUid,
                durationMs = 500
            });

            // 반격 (원거리면 반격 없음, [방어무시]는 반격에도 적용!)
            if (Du.t.alive && Au.t.alive && !Du.t.rest && !Du.Def.still)
            {
                if (ab.ranged) return;
                abD = GetAbilities(Du);
                int mesD = abD.mesmer ? CountTotalCoinsOnUnit(Au) : 0;
                int bash = abD.bash ? Math.Max(0, Du.t.d) : 0;
                bool cMagic = abD.magic;
                int backRaw = HitCalc(Du.t.a + bash, cMagic ? 0 : Au.t.d) + mesD + GetSpecialHuntBonus(X, Du, Au) + GetConductBonus(X, Du, Au);
                int back = ApplyAbyssVeil(X, Du, Au, backRaw);
                int auHpBefore = Au.t.HpLeft;
                int g = back > 0 ? HurtUnit(X, Au, back, "반격", cMagic) : 0;
                if (back <= 0) Float(X, Au.uid.ToString(), "반격 0", "miss");

                ApplyAbyssLeech(X, Du, g, auHpBefore);
                if (g > 0) ApplySpecialMark(X, Du, Au);

                bool cCrit = false;
                if (abD.crit && g > 0 && Au.t.alive && Au.t.HpLeft > 1)
                {
                    int cut = Au.t.HpLeft - 1;
                    Au.t.dmg += cut;
                    g += cut;
                    cCrit = true;
                    Float(X, Au.uid.ToString(), "치명 ♥1", "dmg big");
                }
                OnClashHitEffects(X, Du, Au, g, isCounter: true);
                if (Au.t.thorns > 0 && Du.t.alive && g > 0)
                    HurtUnit(X, Du, Au.t.thorns, "가시", true);

                PushStep(X, new BattleStep
                {
                    actUid = Au.uid,
                    counterUid = Du.uid,
                    tgtKey = Au.uid.ToString(),
                    isHit = g > 0,
                    isCrit = cCrit,
                    durationMs = 440
                });
            }
        }

        // =====================================================================
        // 마법 실행기 (78개 전체 연산 지원)
        // =====================================================================

        private static void CastFieldSpell(CombatCtx X, int caster, BattleCardInstance it, int k)
        {
            X.castingDepth++;
            var prevOffer = X.currentOffer;
            var prevCastBy = X.castBy;
            X.currentOffer = null;
            X.castBy = caster;
            X.eyeCast.Clear();

            var hpMarks = new Dictionary<BattleCardInstance, int>();
            foreach (var p in X.P) foreach (var u in LiveUnits(p)) hpMarks[u] = u.t.HpLeft;

            try
            {
                var c = it.Def;
                var p = X.P[caster];
                var o = X.P[1 - caster];
                OnSpellCastHooks(X, caster, it);
                Log(X, $"✦ {p.name}: {c.name} 발동 — {c.text}", "spell");

                if (c.cost?["life"] != null)
                {
                    int lifeCost = c.cost["life"].Value<int>();
                    p.life -= lifeCost;
                    Float(X, "life" + p.idx, $"제물 −{lifeCost}", "dmg");
                    X.paidLife[caster] += lifeCost;
                    foreach (var u in LiveUnits(p))
                    {
                        int pact = GetAbilities(u).pact;
                        if (pact > 0) AddUnitStat(X, u, "a", pact, caster);
                    }
                    var offer = new SacrificeOffer { id = X.offers.Count, casterIdx = caster, lifePaid = lifeCost };
                    X.offers.Add(offer);
                    X.currentOffer = offer;
                }
                if (c.cost?["ether"] != null) p.reload += c.cost["ether"].Value<int>();
                if (c.gain?["life"] != null)
                {
                    int gl = c.gain["life"].Value<int>();
                    int before = p.life;
                    p.life = Math.Min(EtherionDB.Rules.lifeCap, p.life + gl);
                    if (p.life > before) Float(X, "life" + p.idx, $"+{p.life - before}", "heal");
                }

                int amp = (c.type == "atk" || c.type == "def" || c.type == "any")
                    ? LiveUnits(p).Sum(u => GetAbilities(u).amp)
                    : 0;

                if (c.ops == null) return;
                int negBefore = X.negatedTotal;

                // lock 연산은 맨 뒤에 실행 (engine.js 규칙)
                var orderedOps = c.ops.OfType<JObject>()
                    .OrderBy(op => op["op"]?.ToString() == "lock" ? 1 : 0)
                    .ToList();

                for (int i = 0; i < orderedOps.Count; i++)
                {
                    var op = orderedOps[i];
                    if (op["ifNeg"]?.Value<bool>() == true && X.negatedTotal <= negBefore) continue;
                    if (op["ifPrev"]?.Value<bool>() == true && X.lastOpHits <= 0) continue;
                    X.lastOpHits = 0;

                    var area = op["area"] as JObject;
                    string opName = op["op"]?.ToString() ?? "";
                    X.linkSolo = area != null
                        ? ((area["n"]?.Value<int>() ?? 0) == 1 || area["t"]?.ToString() == "behind")
                        : (opName == "duel" || opName == "confuse" || opName == "a1Hellfire");

                    ExecuteSingleSpellOp(X, caster, it, k, op, opName, amp);
                    EnforceAllPins(X);
                }
            }
            finally
            {
                X.castingDepth--;
                X.castBy = prevCastBy;
                if (X.currentOffer != null && X.currentOffer.markedUids.Count == 0)
                {
                    var frontFoe = QueueOf(X.P[1 - caster]).FirstOrDefault();
                    if (frontFoe != null) MarkSacrificeTarget(X, frontFoe);
                }
                X.currentOffer = prevOffer;
                foreach (var kv in hpMarks)
                    if (kv.Key.t != null && kv.Key.t.alive && kv.Key.t.HpLeft < kv.Value)
                        kv.Key.t.regenHold = true;
            }
        }

        private static int RollSpellOpValue(CombatCtx X, JObject op)
        {
            int val = op["x"]?.Value<int>() ?? 0;
            if (op["coin"] is JArray coinArr && coinArr.Count >= 2)
            {
                int cnt = coinArr[0].Value<int>();
                int cv = coinArr[1].Value<int>();
                for (int i = 0; i < cnt; i++)
                    if (X.rng.Flip(EtherionDB.Rules.coinP)) val += cv;
            }
            return val;
        }

        private static int CalcSpellDmgWithAmp(CombatCtx X, BattleCardInstance u, int baseDmg, int amp, bool phys)
        {
            int leftAmp = 0;
            if (amp > 0)
            {
                int d = Math.Max(0, u.t.d);
                int cut = Math.Min(amp, d);
                if (cut > 0 && !u.t.curseImmune)
                {
                    u.t.d -= cut;
                    u.t.ApplyPins();
                }
                leftAmp = amp - cut;
            }
            return (phys ? HitCalc(baseDmg, u.t.d) : baseDmg) + leftAmp;
        }

        private static void ExecuteSingleSpellOp(CombatCtx X, int caster, BattleCardInstance it, int k, JObject op, string opName, int amp)
        {
            var P = X.P[caster];
            var O = X.P[1 - caster];

            switch (opName)
            {
                case "dmg":
                case "mod":
                case "atk0":
                case "def0":
                case "d2a":
                case "swap":
                case "shield":
                case "thorns":
                case "taunt":
                case "lock":
                case "destroy":
                case "clean":
                case "rest":
                case "strip":
                case "endure":
                case "pierce":
                case "grant":
                case "rage":
                {
                    var targets = PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k);
                    X.lastOpHits = targets.Count;
                    int x = RollSpellOpValue(X, op);
                    int ax = (opName == "dmg" && (op["side"]?.ToString() ?? "foe") == "foe") ? amp : 0;
                    bool phys = op["phys"]?.Value<bool>() == true;
                    foreach (var u in targets)
                    {
                        switch (opName)
                        {
                            case "dmg":
                                int dm = CalcSpellDmgWithAmp(X, u, x, ax, phys);
                                if (phys && dm <= 0) Float(X, u.uid.ToString(), "막음", "miss");
                                else HurtUnit(X, u, dm, phys ? "물리" : null);
                                break;
                            case "mod":
                                int ma = op["a"]?.Value<int>() ?? 0;
                                int md = op["d"]?.Value<int>() ?? 0;
                                int mh = op["h"]?.Value<int>() ?? 0;
                                if (op["coin"] != null)
                                {
                                    int cx = x - (op["x"]?.Value<int>() ?? 0);
                                    string cs = op["cs"]?.ToString() ?? "a";
                                    if (cs == "d") md += cx; else if (cs == "h") mh += cx; else ma += cx;
                                }
                                if (ma != 0) AddUnitStat(X, u, "a", ma, caster);
                                if (md != 0) AddUnitStat(X, u, "d", md, caster);
                                if (mh != 0) AddUnitStat(X, u, "h", mh, caster);
                                break;
                            case "atk0":
                                if (op["coin"] == null || x > 0) { u.t.a = 0; u.t.ApplyPins(); Float(X, u.uid.ToString(), "공격 0", "debuff"); }
                                break;
                            case "def0":
                                if (!LockBlocks(X, caster, u)) { u.t.d = 0; u.t.ApplyPins(); Float(X, u.uid.ToString(), "방어 0", "debuff"); }
                                break;
                            case "d2a":
                                if (u.t.d > 0) AddUnitStat(X, u, "a", u.t.d, caster);
                                break;
                            case "swap":
                                if (!LockBlocks(X, caster, u))
                                {
                                    int tmp = u.t.a;
                                    u.t.a = Math.Max(0, u.t.d);
                                    u.t.d = tmp;
                                    u.t.ApplyPins();
                                    Float(X, u.uid.ToString(), "공방 교환", "debuff");
                                }
                                break;
                            case "shield":
                                if (op["coin"] == null || x > 0) { u.t.shield = true; u.t.shieldFromCoin = false; Float(X, u.uid.ToString(), "보호막", "shield"); }
                                break;
                            case "thorns":
                                u.t.thorns += x;
                                Float(X, u.uid.ToString(), $"가시 +{x}", "buff");
                                break;
                            case "taunt":
                                u.t.taunt = true;
                                Float(X, u.uid.ToString(), "수호", "shield");
                                break;
                            case "lock":
                                u.t.curseImmune = true;
                                if (u.t.d < u.t.rb.d) u.t.d = u.t.rb.d;
                                u.keep.curseFear.Clear();
                                u.keep.cursePlague.Clear();
                                Float(X, u.uid.ToString(), "저주 면역", "shield");
                                break;
                            case "destroy":
                                if (op["coin"] == null || x > 0) { u.t.alive = false; u.t.dmg = u.t.h; Float(X, u.uid.ToString(), "파괴", "dmg big"); }
                                break;
                            case "clean":
                                if (!u.t.coins.Any(c => c.heads.HasValue)) { u.t.noCoin = true; Float(X, u.uid.ToString(), "코인 뒷면", "debuff"); }
                                break;
                            case "rest":
                                if (!(GetAbilities(u).firm && !P.field.Contains(u))) { u.t.rest = true; Float(X, u.uid.ToString(), "행동 불가", "debuff"); }
                                break;
                            case "strip":
                                var abs = op["abs"]?.ToObject<List<string>>() ?? DefaultStripAbs.ToList();
                                foreach (string a in abs) u.t.disabledAbils.Add(a);
                                if (abs.Contains("보호막")) u.t.shield = false;
                                if (abs.Contains("가시")) u.t.thorns = 0;
                                if (abs.Contains("가호")) u.t.ward = 0;
                                if (abs.Contains("저주 면역")) u.t.curseImmune = false;
                                if (abs.Contains("수호")) u.t.taunt = false;
                                Float(X, u.uid.ToString(), "강화 해제", "debuff");
                                break;
                            case "endure":
                                u.t.endure = true; Float(X, u.uid.ToString(), "불굴", "shield");
                                break;
                            case "pierce":
                                u.t.pierce = true; Float(X, u.uid.ToString(), "꿰뚫기", "buff");
                                break;
                            case "grant":
                                GrantAbilitiesToUnit(u, op["ab"] as JObject, op["ward"]?.Value<int>() ?? 0);
                                Float(X, u.uid.ToString(), "강화 부여", "buff");
                                break;
                            case "rage":
                                int cut = u.t.HpLeft - 1;
                                if (cut > 0) { u.t.dmg += cut; AddUnitStat(X, u, "a", cut, caster); }
                                break;
                        }
                    }
                    break;
                }
                case "copy":
                {
                    var src = PickTargets(X, caster, "ally", JObject.Parse("{\"t\":\"behind\"}"), k).FirstOrDefault();
                    if (src == null) break;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "both", JObject.Parse("{\"t\":\"all\"}"), k))
                        SetUnitStats(X, caster, u, src.t.a, src.t.d, src.t.h, "복제");
                    break;
                }
                case "multi":
                {
                    int n = op["n"]?.Value<int>() ?? 1;
                    int x = op["x"]?.Value<int>() ?? 1;
                    bool phys = op["phys"]?.Value<bool>() == true;
                    string side = op["side"]?.ToString() ?? "foe";
                    for (int i = 0; i < n; i++)
                    {
                        var pool = side == "ally" ? LiveUnits(P) : LiveUnits(O);
                        if (pool.Count == 0) break;
                        var u = pool[X.rng.NextInt(pool.Count)];
                        int dm = CalcSpellDmgWithAmp(X, u, x, side == "foe" ? amp : 0, phys);
                        if (dm > 0) HurtUnit(X, u, dm, phys ? "물리" : null);
                        else Float(X, u.uid.ToString(), "막음", "miss");
                    }
                    break;
                }
                case "chain":
                {
                    var q = QueueOf(O);
                    var xs = op["xs"]?.ToObject<List<int>>() ?? new List<int>();
                    for (int i = 0; i < xs.Count && i < q.Count; i++)
                        if (q[i].t.alive) HurtUnit(X, q[i], CalcSpellDmgWithAmp(X, q[i], xs[i], amp, op["phys"]?.Value<bool>() == true), "연쇄");
                    break;
                }
                case "echo":
                {
                    string id = op["id"]?.ToString();
                    int cnt = op["k"]?.Value<int>() ?? 1;
                    if (!string.IsNullOrEmpty(id) && EtherionDB.Get(id) != null)
                    {
                        for (int i = 0; i < cnt; i++)
                            CastFieldSpell(X, caster, new BattleCardInstance { uid = it.uid, id = id }, k);
                    }
                    break;
                }
                case "conjure":
                {
                    string id = op["id"]?.ToString();
                    int cnt = op["k"]?.Value<int>() ?? 1;
                    for (int i = 0; i < cnt; i++)
                    {
                        int at = LandSlot(P, it);
                        if (at < 0) continue;
                        var conj = new BattleCardInstance { uid = X.NextTokenUid(), id = id };
                        LandAt(P, at, conj);
                        CastFieldSpell(X, caster, conj, Array.IndexOf(P.field, conj) + 1);
                        int sIdx = Array.IndexOf(P.field, conj);
                        if (sIdx >= 0) P.field[sIdx] = null;
                        PackField(P);
                    }
                    break;
                }
                case "summon":
                {
                    string tokId = op["tok"]?.ToString();
                    bool stay = op["stay"]?.Value<bool>() == true;
                    bool free = op["free"]?.Value<bool>() == true;
                    if (string.IsNullOrEmpty(tokId) || EtherionDB.Get(tokId) == null) break;
                    var u = new BattleCardInstance { uid = X.NextTokenUid(), id = tokId, summonedTurn = X.turn, tokTemp = !stay };
                    ResetUnitTurn(u, X.rules);
                    if (free)
                    {
                        int at = LandSlot(P, it);
                        if (at < 0) break;
                        LandAt(P, at, u);
                    }
                    else
                    {
                        int sIdx = Array.IndexOf(P.field, it);
                        if (sIdx < 0) sIdx = Array.IndexOf(P.field, null);
                        if (sIdx < 0) break;
                        P.field[sIdx] = u;
                    }
                    Float(X, u.uid.ToString(), stay ? "소환" : "소환 · 이번 턴", "buff");
                    PushStep(X, new BattleStep { conjureUid = u.uid, durationMs = 520 });
                    break;
                }
                case "swapPos":
                {
                    var mov = O.field.Select((u, idx) => (u, idx)).Where(x => x.u != null && x.u.Def.IsUnit && x.u.t.alive && !GetAbilities(x.u).firm).ToList();
                    if (mov.Count >= 2)
                    {
                        int ia = mov[0].idx, ib = mov[mov.Count - 1].idx;
                        (O.field[ia], O.field[ib]) = (O.field[ib], O.field[ia]);
                    }
                    break;
                }
                case "guard":
                {
                    var u = LiveUnits(P).OrderByDescending(x => x.t.d * 3 + x.t.HpLeft).FirstOrDefault();
                    if (u != null) { u.t.taunt = true; int dAdd = op["d"]?.Value<int>() ?? 0; if (dAdd != 0) AddUnitStat(X, u, "d", dAdd, caster); }
                    break;
                }
                case "perAlly":
                {
                    int n = LiveUnits(P).Count;
                    int x = n * (op["per"]?.Value<int>() ?? 1);
                    if (x > 0 || amp > 0)
                    {
                        var tgts = op["front"]?.Value<bool>() == true ? QueueOf(O).Take(n).ToList() : LiveUnits(O);
                        foreach (var u in FilterEyeTargets(X, tgts)) HurtUnit(X, u, CalcSpellDmgWithAmp(X, u, x, amp, false));
                    }
                    break;
                }
                case "steal":
                {
                    int col = Array.IndexOf(P.field, it);
                    if (col < 0) col = k - 1;
                    if (col >= 0 && col < O.field.Length && O.field[col] != null)
                    {
                        var tg = O.field[col];
                        if (StealCardToBack(X, caster, it, tg) && tg.Def.IsUnit) tg.t.mindControlTag = "그림자 강탈";
                    }
                    break;
                }
                case "paidSteal":
                {
                    int cap = X.paidLife[caster] + (op["plus"]?.Value<int>() ?? 0);
                    var tg = QueueOf(O).Where(u => !u.t.stolen && !GetAbilities(u).firm && u.Def.lv <= cap)
                        .OrderByDescending(u => u.Def.lv).ThenByDescending(u => u.t.a).FirstOrDefault();
                    if (tg != null) StealCardToBack(X, caster, it, tg);
                    break;
                }
                case "confuse":
                {
                    var q = QueueOf(O);
                    if (q.Count >= 2)
                    {
                        int x = HitCalc(q[0].t.a, q[1].t.d);
                        if (x > 0) HurtUnit(X, q[1], x, "환각");
                    }
                    break;
                }
                case "phantom":
                {
                    var src = LiveUnits(O).OrderByDescending(u => u.t.a).FirstOrDefault();
                    if (src != null)
                    {
                        int sIdx = Array.IndexOf(P.field, it);
                        if (sIdx < 0) sIdx = Array.IndexOf(P.field, null);
                        if (sIdx >= 0)
                        {
                            var ph = new BattleCardInstance { uid = X.NextTokenUid(), id = src.id, summonedTurn = X.turn, tokTemp = true, phantom = true };
                            ResetUnitTurn(ph, X.rules);
                            P.field[sIdx] = ph;
                            Float(X, ph.uid.ToString(), "환영", "buff");
                        }
                    }
                    break;
                }
                case "mirror":
                {
                    var nonNull = O.field.Where(x => x != null && !GetAbilities(x).firm).Reverse().ToList();
                    int ptr = 0;
                    for (int s = 0; s < O.field.Length; s++)
                    {
                        if (O.field[s] != null && GetAbilities(O.field[s]).firm) continue;
                        O.field[s] = ptr < nonNull.Count ? nonNull[ptr++] : null;
                    }
                    PackField(O);
                    foreach (var q in X.pend) q.slot1Based = Array.IndexOf(q.owner.field, q.card) + 1;
                    break;
                }
                case "blast":
                {
                    var front = QueueOf(O).FirstOrDefault();
                    if (front != null)
                    {
                        HurtUnit(X, front, CalcSpellDmgWithAmp(X, front, op["x"]?.Value<int>() ?? 2, amp, false));
                        if (!front.t.alive)
                        {
                            int sp = op["splash"]?.Value<int>() ?? 1;
                            foreach (var v in LiveUnits(O)) HurtUnit(X, v, CalcSpellDmgWithAmp(X, v, sp, amp, false), "유폭");
                        }
                    }
                    break;
                }
                case "sumDef":
                {
                    int x = LiveUnits(P).Sum(u => Math.Max(0, u.t.d)) * (op["mul"]?.Value<int>() ?? 1) + amp;
                    foreach (var u in QueueOf(O))
                    {
                        if (x <= 0) break;
                        int need = u.t.HpLeft + (u.t.ward > 0 && !u.t.wardUsed ? u.t.ward : 0) + (u.t.shield ? (x + 1) / 2 : 0);
                        HurtUnit(X, u, x, "강철");
                        if (u.t.alive) break;
                        x -= need;
                    }
                    break;
                }
                case "rally":
                {
                    int add = LiveUnits(P).Count * (op["a"]?.Value<int>() ?? 1);
                    if (add > 0)
                        foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "ally", op["area"] as JObject, k))
                            AddUnitStat(X, u, "a", add, caster);
                    break;
                }
                case "hp2a":
                {
                    int div = Math.Max(1, op["div"]?.Value<int>() ?? 2);
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "ally", op["area"] as JObject, k))
                    {
                        int add = (Math.Max(0, u.t.HpLeft) + div - 1) / div;
                        if (add > 0) AddUnitStat(X, u, "a", add, caster);
                    }
                    break;
                }
                case "duel":
                {
                    var me = LiveUnits(P).FirstOrDefault();
                    var foe = LiveUnits(O).OrderByDescending(x => x.t.a).FirstOrDefault();
                    if (me != null)
                    {
                        int aPlus = op["a"]?.Value<int>() ?? 0;
                        if (aPlus != 0) AddUnitStat(X, me, "a", aPlus, caster);
                        if (foe != null)
                        {
                            int x1 = HitCalc(me.t.a, foe.t.d);
                            if (x1 > 0) HurtUnit(X, foe, x1, "결투");
                            if (foe.t.alive && !foe.t.rest)
                            {
                                int x2 = HitCalc(foe.t.a, me.t.d);
                                if (x2 > 0) HurtUnit(X, me, x2, "결투");
                            }
                        }
                    }
                    break;
                }
                case "dsumA":
                {
                    var allies = LiveUnits(P);
                    int sumD = allies.Sum(u => Math.Max(0, u.t.d));
                    int step = op["step"]?.Value<int>() ?? 1;
                    for (int i = 0; i < allies.Count; i++)
                    {
                        int v = sumD - i * step;
                        if (v > 0) AddUnitStat(X, allies[i], "a", v, caster);
                    }
                    break;
                }
                case "rot":
                {
                    int dir = op["dir"]?.Value<int>() ?? 1;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                    {
                        int a = u.t.a, d = u.t.d, h = u.t.HpLeft;
                        if (dir == -1) SetUnitStats(X, caster, u, Math.Max(0, d), h, a, "역순환");
                        else SetUnitStats(X, caster, u, h, a, d, "순환");
                    }
                    break;
                }
                case "swapSt":
                {
                    string sx = op["x"]?.ToString() ?? "a", sy = op["y"]?.ToString() ?? "h";
                    bool gt = op["gt"]?.Value<bool>() == true;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                    {
                        int vx = GetCurStat(u, sx), vy = GetCurStat(u, sy);
                        if (gt && vx <= vy) continue;
                        int? na = null, nd = null, nh = null;
                        void Assign(string s, int v) { if (s == "a") na = Math.Max(0, v); else if (s == "d") nd = v; else nh = v; }
                        Assign(sx, vy); Assign(sy, vx);
                        SetUnitStats(X, caster, u, na, nd, nh, "교환");
                    }
                    break;
                }
                case "d0Swap":
                {
                    int n = op["n"]?.Value<int>() ?? 1;
                    foreach (var u in LiveUnits(O).Where(x => x.t.d <= 0).OrderByDescending(x => x.t.a).Take(n))
                        SetUnitStats(X, caster, u, null, u.t.HpLeft, Math.Max(0, u.t.d), "방체 교환");
                    break;
                }
                case "pin":
                {
                    char mode = (op["m"]?.ToString() ?? "L")[0];
                    int? setV = op["v"]?.Type == JTokenType.Integer ? op["v"].Value<int>() : null;
                    var sts = op["st"] is JArray arr ? arr.Select(t => t.ToString()).ToList() : new List<string> { op["st"]?.ToString() ?? "a" };
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "ally", op["area"] as JObject, k))
                    {
                        foreach (string st in sts)
                        {
                            char m = (st == "h" && mode == 'L') ? 'U' : mode;
                            if (setV.HasValue && st != "h" && !(st == "d" && LockBlocks(X, caster, u)))
                            {
                                if (st == "a") u.t.a = setV.Value; else if (st == "d") u.t.d = setV.Value;
                                u.t.ApplyPins();
                            }
                            int curVal = GetCurStat(u, st);
                            u.t.SetPin(st, PinBound.Create(m, curVal));
                        }
                    }
                    break;
                }
                case "selfHit":
                {
                    bool phys = op["phys"]?.Value<bool>() == true;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                    {
                        int x = Math.Max(0, u.t.a);
                        int r = phys ? HitCalc(x, u.t.d) : x;
                        if (r > 0) HurtUnit(X, u, r, "역화");
                    }
                    break;
                }
                case "xchg":
                {
                    var me = LiveUnits(P).FirstOrDefault();
                    var foe = PickTargets(X, caster, "foe", op["area"] as JObject, k).FirstOrDefault();
                    string st = op["st"]?.ToString() ?? "a";
                    if (me != null && foe != null)
                    {
                        int vm = GetCurStat(me, st), vf = GetCurStat(foe, st);
                        SetSingleStat(X, caster, me, st, vf);
                        SetSingleStat(X, caster, foe, st, vm);
                    }
                    break;
                }
                case "matchA":
                {
                    var lead = LiveUnits(P).OrderByDescending(u => u.t.a).FirstOrDefault();
                    if (lead != null)
                        foreach (var u in PickTargets(X, caster, "ally", op["area"] as JObject, k))
                            if (u != lead && u.t.a < lead.t.a) AddUnitStat(X, u, "a", lead.t.a - u.t.a, caster);
                    break;
                }
                case "move":
                {
                    string fr = op["from"]?.ToString() ?? "a", to = op["to"]?.ToString() ?? "h";
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "ally", op["area"] as JObject, k))
                    {
                        int v = Math.Max(0, GetCurStat(u, fr));
                        if (v <= 0) continue;
                        SetSingleStat(X, caster, u, fr, 0);
                        AddUnitStat(X, u, to, v, caster);
                    }
                    break;
                }
                case "drain":
                {
                    var me = LiveUnits(P).FirstOrDefault();
                    int cutAmt = op["x"]?.Value<int>() ?? 1, got = 0;
                    foreach (var u in PickTargets(X, caster, "foe", op["area"] as JObject, k))
                    {
                        int c = Math.Min(cutAmt, Math.Max(0, u.t.a));
                        if (c > 0) got += -AddUnitStat(X, u, "a", -c, caster);
                    }
                    if (me != null && got > 0) AddUnitStat(X, me, "a", got, caster);
                    break;
                }
                case "levelA":
                {
                    var tgts = PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k);
                    if (tgts.Count >= 2)
                    {
                        int lo = tgts.Min(u => u.t.a);
                        foreach (var u in tgts) if (u.t.a > lo) AddUnitStat(X, u, "a", lo - u.t.a, caster);
                    }
                    break;
                }
                case "avg":
                {
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                    {
                        int v = (u.t.a + Math.Max(0, u.t.d) + Math.Max(0, u.t.HpLeft)) / 3;
                        SetUnitStats(X, caster, u, v, v, v, "평균");
                    }
                    break;
                }
                case "mimic":
                {
                    var src = PickTargets(X, caster, "foe", op["area"] as JObject, k).FirstOrDefault();
                    if (src != null)
                    {
                        foreach (var me in LiveUnits(P).Take(op["n"]?.Value<int>() ?? 1))
                        {
                            int? na = src.t.a > me.t.a ? src.t.a : null;
                            int? nd = src.t.d > me.t.d ? src.t.d : null;
                            int? nh = src.t.HpLeft > me.t.HpLeft ? src.t.HpLeft : null;
                            if (na.HasValue || nd.HasValue || nh.HasValue)
                                SetUnitStats(X, caster, me, na, nd, nh, "본뜨기");
                        }
                    }
                    break;
                }
                case "fate":
                    foreach (var u in LiveUnits(P)) { u.t.fate = true; Float(X, u.uid.ToString(), "운명", "buff"); }
                    break;
                case "tithe":
                {
                    int per = op["per"]?.Value<int>() ?? 1, sum = 0;
                    foreach (var u in LiveUnits(P))
                    {
                        int cut = Math.Min(per, Math.Max(0, u.t.HpLeft));
                        if (cut <= 0) continue;
                        u.t.dmg += cut; sum += cut;
                        if (u.t.HpLeft <= 0) u.t.alive = false;
                    }
                    int x = sum * (op["mul"]?.Value<int>() ?? 2) + (sum > 0 ? amp : 0);
                    foreach (var u in QueueOf(O))
                    {
                        if (x <= 0) break;
                        int need = u.t.HpLeft + (u.t.ward > 0 && !u.t.wardUsed ? u.t.ward : 0) + (u.t.shield ? (x + 1) / 2 : 0);
                        HurtUnit(X, u, x, "제물");
                        if (u.t.alive) break;
                        x -= need;
                    }
                    break;
                }
                case "paidHit":
                {
                    int x = X.paidLife[caster] * (op["mul"]?.Value<int>() ?? 1) + (op["plus"]?.Value<int>() ?? 0);
                    if (x > 0 || amp > 0)
                        foreach (var u in PickTargets(X, caster, "foe", op["area"] as JObject, k))
                            HurtUnit(X, u, CalcSpellDmgWithAmp(X, u, x, amp, false), "공명");
                    break;
                }
                case "rebirth":
                {
                    int cap = X.paidLife[caster];
                    string bestId = P.burn.Where(id => EtherionDB.Get(id) is CardDef cd && cd.IsUnit && !cd.token && cd.lv <= cap)
                        .OrderByDescending(id => EtherionDB.Get(id).lv).FirstOrDefault();
                    if (!string.IsNullOrEmpty(bestId))
                    {
                        int sIdx = Array.IndexOf(P.field, it);
                        if (sIdx < 0) sIdx = Array.IndexOf(P.field, null);
                        if (sIdx >= 0)
                        {
                            RemoveLast(P.burn, bestId);
                            RemoveLast(P.fell, bestId);
                            var u = new BattleCardInstance { uid = X.NextTokenUid(), id = bestId, summonedTurn = X.turn };
                            ResetUnitTurn(u, X.rules);
                            P.field[sIdx] = u;
                            Float(X, u.uid.ToString(), "심연의 부름", "buff");
                            PushStep(X, new BattleStep { conjureUid = u.uid, fromPyreIdx = P.idx, durationMs = 680 });
                        }
                    }
                    break;
                }
                case "negate":
                {
                    int n = op["n"]?.Value<int>() ?? 1;
                    var targets = X.pend.Where(q => q.owner == O && q.card != it).OrderBy(q => q.slot1Based).Take(n).ToList();
                    foreach (var q in targets)
                    {
                        X.pend.Remove(q);
                        Float(X, q.card.uid.ToString(), "무효", "debuff");
                        int sIdx = Array.IndexOf(q.owner.field, q.card);
                        if (sIdx >= 0) q.owner.field[sIdx] = null;
                        var orig = q.card.fromOwner.HasValue ? X.P[q.card.fromOwner.Value] : q.owner;
                        orig.burn.Add(q.card.id);
                        PushStep(X, new BattleStep { shatterUids = new List<int> { q.card.uid }, durationMs = 450 });
                        X.negatedTotal++;
                        X.negatedBySpellUid[it.uid] = (X.negatedBySpellUid.TryGetValue(it.uid, out int c) ? c : 0) + 1;
                    }
                    break;
                }
                case "negBuff":
                {
                    if (X.negatedBySpellUid.TryGetValue(it.uid, out int cnt) && cnt > 0)
                    {
                        foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "ally", op["area"] as JObject, k))
                        {
                            if (op["a"] != null) AddUnitStat(X, u, "a", op["a"].Value<int>(), caster);
                            if (op["d"] != null) AddUnitStat(X, u, "d", op["d"].Value<int>(), caster);
                            if (op["h"] != null) AddUnitStat(X, u, "h", op["h"].Value<int>(), caster);
                        }
                    }
                    break;
                }
                case "randSwap":
                {
                    var pool = LiveUnits(O);
                    int n = op["n"]?.Value<int>() ?? 1;
                    for (int i = 0; i < n && pool.Count > 0; i++)
                    {
                        int rIdx = X.rng.NextInt(pool.Count);
                        var u = pool[rIdx];
                        pool.RemoveAt(rIdx);
                        SetUnitStats(X, caster, u, Math.Max(0, u.t.HpLeft), null, Math.Max(0, u.t.a), "공체 교환");
                    }
                    break;
                }
                case "mindCapture":
                {
                    int sIdx = Array.IndexOf(P.field, it);
                    var behindCard = (sIdx >= 0 && sIdx + 1 < P.field.Length) ? P.field[sIdx + 1] : null;
                    if (behindCard != null)
                    {
                        int targetLen = behindCard.Def.name.Replace(" ", "").Length;
                        var tg = O.field.FirstOrDefault(c => c != null
                            && (c.Def.IsUnit ? (c.t.alive && !GetAbilities(c).firm) : X.pend.Any(q => q.card == c))
                            && c.Def.name.Replace(" ", "").Length == targetLen);
                        if (tg != null && StealCardToBack(X, caster, it, tg) && tg.Def.IsUnit)
                        {
                            tg.tokTemp = false;
                            tg.t.stolen = false;
                        }
                    }
                    break;
                }
                case "mrPurge":
                {
                    foreach (var u in PickTargets(X, caster, "ally", op["area"] as JObject, k))
                    {
                        u.t.grantedBool.Add("purify");
                        u.t.noBleed = true;
                        u.keep.burns.Clear();
                        u.keep.emberTurn = null;
                        u.keep.brand = false;
                        u.keep.curseFear.Clear();
                        u.keep.cursePlague.Clear();
                        Float(X, u.uid.ToString(), "정화", "heal");
                    }
                    break;
                }
                case "mrVeil":
                {
                    int n = op["n"]?.Value<int>() ?? 1;
                    foreach (var u in PickTargets(X, caster, "ally", op["area"] as JObject, k))
                    {
                        u.t.calmTemp += n;
                        Float(X, u.uid.ToString(), $"바다의 보호 −{n}", "shield");
                    }
                    break;
                }
                case "sortFoe":
                {
                    var slots = new List<int>();
                    var us = new List<BattleCardInstance>();
                    for (int s = 0; s < O.field.Length; s++)
                        if (O.field[s] != null && O.field[s].Def.IsUnit && O.field[s].t.alive && !GetAbilities(O.field[s]).firm)
                        { slots.Add(s); us.Add(O.field[s]); }
                    if (us.Count >= 2)
                    {
                        bool byHp = op["by"]?.ToString() == "hp";
                        bool asc = op["asc"]?.Value<bool>() == true;
                        int Weight(BattleCardInstance u) => byHp ? u.t.HpLeft : (u.t.d + u.t.HpLeft);
                        var sorted = asc ? us.OrderBy(Weight).ToList() : us.OrderByDescending(Weight).ToList();
                        for (int i = 0; i < slots.Count; i++) O.field[slots[i]] = sorted[i];
                    }
                    break;
                }
                case "mrTideNow":
                {
                    bool atk = caster == X.ai;
                    int baseN = op["n"]?.Value<int>() ?? 1;
                    int more = op["more"]?.Value<int>() ?? 0;
                    foreach (var u in LiveUnits(P))
                    {
                        int amt = baseN + (GetAbilities(u).tidal > 0 ? more : 0);
                        AddUnitStat(X, u, atk ? "a" : "d", amt, caster);
                    }
                    break;
                }
                case "retreat":
                {
                    var front = LiveUnits(P).FirstOrDefault();
                    if (front != null)
                    {
                        if (op["ab"] is JObject abObj) GrantAbilitiesToUnit(front, abObj, 0);
                        if (LiveUnits(P).Count >= 2)
                        {
                            var xs = P.field.Where(c => c != null && c != front).ToList();
                            xs.Add(front);
                            for (int s = 0; s < P.field.Length; s++) P.field[s] = s < xs.Count ? xs[s] : null;
                            foreach (var q in X.pend) q.slot1Based = Array.IndexOf(q.owner.field, q.card) + 1;
                        }
                    }
                    break;
                }
                case "volley":
                {
                    int skip = op["skip"]?.Value<int>() ?? 1;
                    int x = op["x"]?.Value<int>() ?? 1;
                    foreach (var u in FilterEyeTargets(X, QueueOf(O).Skip(skip).ToList()))
                        if (u.t.alive) HurtUnit(X, u, CalcSpellDmgWithAmp(X, u, x, amp, false));
                    break;
                }
                case "scorch":
                {
                    int n = op["n"]?.Value<int>() ?? 1;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                        ApplyGoblinScorch(X, u, n, null);
                    break;
                }
                case "detonate":
                {
                    var targets = LiveUnits(O).Where(u => u.keep.ScorchSum > 0).ToList();
                    TriggerBurnsOnUnits(X, O, targets, _ => true, op["bonus"]?.Value<int>() ?? 0);
                    break;
                }
                case "gbKegs":
                {
                    int ownSlot = Array.IndexOf(P.field, it);
                    int face = op["n"]?.Value<int>() ?? 3;
                    for (int s = 0; s < P.field.Length; s++)
                    {
                        if (P.field[s] != null && s != ownSlot) continue;
                        var keg = new BattleCardInstance { uid = X.NextTokenUid(), id = "TK-U-BOMB", summonedTurn = X.turn };
                        ResetUnitTurn(keg, X.rules);
                        keg.keep.fuseTurn = X.turn;
                        keg.keep.kegFaceBurn = face;
                        P.field[s] = keg;
                    }
                    break;
                }
                case "gbBlast":
                {
                    var kegs = LiveUnits(P).Where(u => u.id == "TK-U-BOMB").ToList();
                    int n = kegs.Count;
                    if (n > 0)
                    {
                        foreach (var kg in kegs) kg.t.alive = false;
                        foreach (var tg in FilterEyeTargets(X, QueueOf(O).Take(n).ToList()))
                        {
                            HurtUnit(X, tg, n * n, "화약");
                            ApplyGoblinScorch(X, tg, op["n"]?.Value<int>() ?? 2, null);
                        }
                        foreach (var mu in LiveUnits(P)) HurtUnit(X, mu, n, "화약");
                    }
                    break;
                }
                case "scorchMod":
                {
                    int aAdd = op["a"]?.Value<int>() ?? 0;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                        if (u.keep.ScorchSum > 0) AddUnitStat(X, u, "a", aAdd, caster);
                    break;
                }
                case "armorCrush":
                {
                    int need = op["need"]?.Value<int>() ?? 0;
                    var list = LiveUnits(O).Where(u => Math.Max(0, u.t.d) >= need).ToList();
                    var ar = op["area"] as JObject;
                    if (ar?["t"]?.ToString() == "maxD")
                        list = list.OrderByDescending(u => u.t.d).Take(ar["n"]?.Value<int>() ?? 1).ToList();
                    foreach (var u in FilterEyeTargets(X, list))
                    {
                        int d = Math.Max(0, u.t.d);
                        int dm = Math.Max(op["min"]?.Value<int>() ?? 0, (op["base"]?.Value<int>() ?? 0) + (op["mul"]?.Value<int>() ?? 1) * d);
                        if (dm > 0) HurtUnit(X, u, dm, "조이기");
                        if (op["zero"]?.Value<bool>() == true && u.t.alive && d > 0 && !u.t.curseImmune)
                        {
                            u.t.d = 0; u.t.ApplyPins();
                        }
                    }
                    break;
                }
                case "hpGather":
                {
                    var top = LiveUnits(P).OrderByDescending(u => u.t.HpLeft).FirstOrDefault();
                    if (top != null)
                    {
                        int sum = 0, cnt = 0;
                        foreach (var u in LiveUnits(P))
                        {
                            if (u == top) continue;
                            int cut = u.t.HpLeft - 1;
                            if (cut <= 0) continue;
                            u.t.dmg += cut; sum += cut; cnt++;
                        }
                        int add = sum + cnt * (op["bonus"]?.Value<int>() ?? 0);
                        if (add > 0) { top.t.h += add; top.t.sap += add; top.t.ApplyPins(); }
                        if (op["taunt"]?.Value<bool>() == true) top.t.taunt = true;
                    }
                    break;
                }
                case "hpSlam":
                {
                    var me = LiveUnits(P).OrderByDescending(u => u.t.HpLeft).FirstOrDefault();
                    int need = op["need"]?.Value<int>() ?? 0;
                    var tgts = FilterEyeTargets(X, LiveUnits(O).Where(u => Math.Max(0, u.t.d) >= need).ToList());
                    if (me != null && tgts.Count > 0)
                    {
                        int hp = me.t.HpLeft;
                        if (op["half"]?.Value<bool>() == true)
                        {
                            int y = hp - hp / 2;
                            me.t.sap = 0;
                            if (y > 0) { me.t.dmg += y; foreach (var u in tgts) HurtUnit(X, u, y, "내려찍기"); }
                        }
                        else
                        {
                            int sap = Math.Min(hp, me.t.sap) * ((op["sapMul"]?.Value<int>() ?? 1) - 1);
                            int dm = (hp + sap) / tgts.Count;
                            me.t.sap = 0;
                            if (hp > 1) me.t.dmg += hp - 1;
                            if (dm > 0) foreach (var u in tgts) HurtUnit(X, u, dm, "내려찍기");
                        }
                    }
                    break;
                }
                case "a2Hush":
                {
                    bool hasPurify = LiveUnits(P).Any(u => GetAbilities(u).purify);
                    var tgts = LiveUnits(O);
                    if (!hasPurify) tgts = tgts.Take(op["n"]?.Value<int>() ?? 2).ToList();
                    foreach (var u in FilterEyeTargets(X, tgts)) SilenceUnit(u);
                    break;
                }
                case "a2Redeem":
                {
                    var me = LiveUnits(P).FirstOrDefault();
                    var into = EtherionDB.Get(op["into"]?.ToString());
                    if (me != null && into != null)
                    {
                        var tg = FilterEyeTargets(X, LiveUnits(O).Where(u => u.Def.lv < me.Def.lv).ToList()).FirstOrDefault();
                        if (tg != null && !tg.t.curseImmune)
                        {
                            tg.t.lookCardId = into.id;
                            tg.t.a = into.a; tg.t.d = into.d; tg.t.h = into.h;
                            if (tg.t.dmg > tg.t.h - 1) tg.t.dmg = Math.Max(0, tg.t.h - 1);
                            SilenceUnit(tg);
                        }
                    }
                    break;
                }
                case "a2Scale":
                {
                    foreach (var u in FilterEyeTargets(X, LiveUnits(O)))
                        if (u.t.a > 0) AddUnitStat(X, u, "a", -Math.Min(u.t.a, u.Def.lv), caster);
                    break;
                }
                case "a2Retrib":
                    X.a2RetribQueue[caster].Add(1);
                    break;
                case "a2Dawn":
                {
                    int l0 = P.dawnLight ?? 0;
                    int behind = P.dawnLight.HasValue ? Math.Max(0, O.life - P.life) : 0;
                    int rem = l0 + behind;
                    if (rem > 0)
                    {
                        P.dawnLight = 0;
                        foreach (var tg in FilterEyeTargets(X, LiveUnits(O)))
                        {
                            if (rem <= 0) break;
                            int x = Math.Min(rem, tg.t.HpLeft);
                            rem -= x; tg.t.dmg += x;
                            Float(X, tg.uid.ToString(), $"새벽빛 −{x}", "dmg big");
                            if (tg.t.HpLeft <= 0) tg.t.alive = false;
                        }
                        if (rem > 0) AddDawnLight(X, caster, rem, it.uid.ToString());
                    }
                    break;
                }
                case "a2Martyr":
                    X.a2MartyrActive[caster] = true;
                    break;
                case "a2Judge":
                {
                    int pool = 0;
                    foreach (var u in LiveUnits(P).Take(op["n"]?.Value<int>() ?? 2))
                    {
                        int b = Math.Max(0, u.t.d);
                        u.t.d = 0; u.t.ApplyPins();
                        pool += b;
                    }
                    int left = pool + (pool > 0 ? amp : 0);
                    foreach (var u in FilterEyeTargets(X, QueueOf(O)))
                    {
                        if (left <= 0) break;
                        int hp = u.t.HpLeft;
                        int got = HurtUnit(X, u, left, "심판");
                        if (u.t.alive) break;
                        left = Math.Max(0, got - hp);
                    }
                    break;
                }
                case "a2Wound":
                    X.a2WoundActive[caster] = true;
                    break;
                case "g1Crouch":
                {
                    var allies = LiveUnits(P);
                    int reduced = 0;
                    foreach (var u in allies)
                    {
                        int b = u.t.a;
                        u.t.a = 1; u.t.ApplyPins();
                        u.t.SetPin("a", PinBound.Create('L', u.t.a));
                        reduced += Math.Max(0, b - u.t.a);
                    }
                    if (reduced > 0)
                        foreach (var v in FilterEyeTargets(X, LiveUnits(O)))
                            if (v.t.a > 0) AddUnitStat(X, v, "a", -Math.Min(reduced, v.t.a), caster);
                    break;
                }
                case "g1Victory":
                    X.g1VictoryQueue[caster].Add(op["per"]?.Value<int>() ?? 1);
                    break;
                case "g1Ram":
                {
                    var allies = LiveUnits(P);
                    int n = allies.Count;
                    if (n > 0)
                    {
                        int x = n * (op["mul"]?.Value<int>() ?? 2);
                        foreach (var v in FilterEyeTargets(X, LiveUnits(O)))
                            HurtUnit(X, v, CalcSpellDmgWithAmp(X, v, x, amp, false), "박치기");
                        foreach (var u in allies)
                        {
                            u.t.dmg += n;
                            if (u.t.HpLeft <= 0) u.t.alive = false;
                        }
                    }
                    break;
                }
                case "g2Weight":
                {
                    bool byA = op["pool"]?.ToString() == "a";
                    string tag = op["tag"]?.ToString() ?? "숲의 무게";
                    int x = LiveUnits(P).Sum(u => Math.Max(0, byA ? u.t.a : u.t.HpLeft));
                    foreach (var u in QueueOf(O))
                    {
                        if (x <= 0) break;
                        int cutA = Math.Min(x, Math.Max(0, u.t.a));
                        if (cutA > 0) { AddUnitStat(X, u, "a", -cutA, caster); x -= cutA; }
                        int cutD = Math.Min(x, Math.Max(0, u.t.d));
                        if (cutD > 0) { AddUnitStat(X, u, "d", -cutD, caster); x -= cutD; }
                        if (x <= 0) break;
                        int need = u.t.HpLeft + (u.t.ward > 0 && !u.t.wardUsed ? u.t.ward : 0) + (u.t.shield ? (x + 1) / 2 : 0);
                        HurtUnit(X, u, x, tag);
                        if (u.t.alive) break;
                        x -= need;
                    }
                    break;
                }
                case "g1Oath":
                {
                    X.g1OathActive = true;
                    foreach (var u in LiveUnits(P).Where(u => !u.phantom))
                    {
                        u.t.bloodTokens.Add((u.uid, u.Def.name, null));
                        Float(X, u.uid.ToString(), "🩸 피의 결속", "buff");
                    }
                    break;
                }
                case "g1Grudge":
                {
                    int deadUnits = P.burn.Count(id => EtherionDB.Get(id) is CardDef cd && cd.IsUnit);
                    if (deadUnits > 0)
                        foreach (var u in PickTargets(X, caster, "ally", op["area"] as JObject, k))
                            AddUnitStat(X, u, "a", deadUnits, caster);
                    break;
                }
                case "a3Arm":
                {
                    int aAdd = op["a"]?.Value<int>() ?? 2;
                    foreach (var u in LiveUnits(P).Where(u => u.item == null && !u.phantom && !u.Def.token))
                    {
                        u.keep.bow = true;
                        AddUnitStat(X, u, "a", aAdd, caster);
                        u.t.grantedBool.Add("ranged");
                        Float(X, u.uid.ToString(), "활 · 원거리", "buff");
                    }
                    break;
                }
                case "a3Volley":
                {
                    int bowCount = LiveUnits(P).Count(HasElfBow);
                    if (bowCount > 0)
                    {
                        int dm = bowCount * (op["per"]?.Value<int>() ?? 2);
                        foreach (var u in FilterEyeTargets(X, QueueOf(O)))
                            HurtUnit(X, u, CalcSpellDmgWithAmp(X, u, dm, amp, false));
                    }
                    break;
                }
                case "a3Confuse":
                {
                    foreach (var u in PickTargets(X, caster, "foe", JObject.Parse($"{{\"t\":\"front\",\"n\":{op["n"]?.Value<int>() ?? 1}}}"), k))
                    {
                        int d = u.t.d, h = u.t.HpLeft;
                        if (u.t.curseImmune && h < d) continue;
                        SetUnitStats(X, caster, u, null, h, Math.Max(0, d), "혼란");
                    }
                    break;
                }
                case "curse":
                {
                    string kind = op["kind"]?.ToString() ?? "fear";
                    int n = op["n"]?.Value<int>() ?? 1;
                    foreach (var u in PickTargets(X, caster, op["side"]?.ToString() ?? "foe", op["area"] as JObject, k))
                        ApplyCurse(X, u, kind, n, caster);
                    break;
                }
                case "a1Hellfire":
                {
                    var u = FilterEyeTargets(X, LiveUnits(O).OrderByDescending(x => x.t.d).ToList()).FirstOrDefault();
                    if (u != null && u.t.d > 0)
                    {
                        int D = u.t.d;
                        if (!u.t.curseImmune) { u.t.d = -D; u.t.ApplyPins(); }
                        HurtUnit(X, u, CalcSpellDmgWithAmp(X, u, D, amp, false), "지옥불");
                    }
                    break;
                }
                case "a1Possess":
                {
                    var u = FilterEyeTargets(X, LiveUnits(O).OrderByDescending(x => x.t.HpLeft).ToList()).FirstOrDefault();
                    var refU = X.P.SelectMany(LiveUnits).Where(v => v != u).OrderBy(v => v.Def.lv).ThenBy(v => v.t.HpLeft).FirstOrDefault();
                    if (u != null && refU != null && !u.t.curseImmune && u.t.HpLeft > refU.t.HpLeft)
                        SetUnitStats(X, caster, u, null, null, refU.t.HpLeft, "빙의");
                    break;
                }
                case "a1Dominate":
                {
                    int lvCap = op["lv"]?.Value<int>() ?? 3;
                    var u = FilterEyeTargets(X, LiveUnits(O).Where(x => IsUnitCursed(x) || x.Def.lv <= lvCap)
                        .OrderByDescending(x => x.t.a).ToList()).FirstOrDefault();
                    if (u != null && !u.t.curseImmune && StealCardToBack(X, caster, it, u))
                        u.t.mindControlTag = "정신 지배";
                    break;
                }
            }
        }

        // =====================================================================
        // 보조 규칙 함수들 (오라 · 저주 · 화상 · 소환 · 피의 맹세 · 코인 등)
        // =====================================================================

        public static List<BattleCardInstance> LiveUnits(PlayerBattleState p)
            => p.field.Where(it => it != null && it.Def != null && it.Def.IsUnit && it.t != null && it.t.alive).ToList();

        public static List<BattleCardInstance> QueueOf(PlayerBattleState p)
        {
            return p.field
                .Select((it, idx) => (it, idx))
                .Where(x => x.it != null && x.it.Def != null && x.it.Def.IsUnit && x.it.t != null && x.it.t.alive)
                .OrderByDescending(x => x.it.t.taunt ? 1 : 0)
                .ThenBy(x => x.idx)
                .Select(x => x.it)
                .ToList();
        }

        private static void PackField(PlayerBattleState p)
        {
            var nonNull = p.field.Where(x => x != null).ToList();
            for (int i = 0; i < p.field.Length; i++)
                p.field[i] = i < nonNull.Count ? nonNull[i] : null;
        }

        private static int LandSlot(PlayerBattleState p, BattleCardInstance from)
        {
            if (!p.field.Any(x => x == null)) return -1;
            int s = from != null ? Array.IndexOf(p.field, from) : -1;
            return s >= 0 ? s + 1 : Array.IndexOf(p.field, null);
        }

        private static void LandAt(PlayerBattleState p, int at, BattleCardInstance card)
        {
            var list = p.field.ToList();
            at = Mathf.Clamp(at, 0, list.Count);
            list.Insert(at, card);
            int nullIdx = list.FindIndex(at + 1, x => x == null);
            if (nullIdx < 0) nullIdx = list.FindLastIndex(x => x == null);
            if (nullIdx >= 0) list.RemoveAt(nullIdx);
            for (int i = 0; i < p.field.Length; i++) p.field[i] = list[i];
        }

        private static List<BattleCardInstance> PickTargets(CombatCtx X, int caster, string side, JObject area, int k)
        {
            var mine = X.P[caster];
            var theirs = X.P[1 - caster];
            var pools = side == "foe" ? new[] { theirs } : side == "ally" ? new[] { mine } : new[] { mine, theirs };
            var outList = new List<BattleCardInstance>();
            string t = area?["t"]?.ToString() ?? "all";
            int n = area?["n"]?.Value<int>() ?? 1;

            foreach (var P in pools)
            {
                var L = LiveUnits(P);
                if (t == "back")
                {
                    L = P == theirs
                        ? QueueOf(P).Take(n).ToList()
                        : L.Where(u => Array.IndexOf(P.field, u) + 1 > k).Take(n).ToList();
                }
                else if (t == "front") L = (P == theirs ? QueueOf(P) : L).Take(n).ToList();
                else if (t == "maxA") L = L.OrderByDescending(u => u.t.a).ThenByDescending(u => u.Def.lv).Take(n).ToList();
                else if (t == "minA") L = L.OrderBy(u => u.t.a).ThenBy(u => u.Def.lv).Take(n).ToList();
                else if (t == "minH") L = L.OrderBy(u => u.t.HpLeft).ThenBy(u => u.Def.lv).Take(n).ToList();
                else if (t == "behind") L = L.Where(u => Array.IndexOf(P.field, u) + 1 > k).Take(1).ToList();

                if (P == theirs)
                {
                    L = FilterEyeTargets(X, L);
                    if (X.currentOffer != null && X.currentOffer.casterIdx == caster)
                        foreach (var u in L) MarkSacrificeTarget(X, u);
                }
                outList.AddRange(L);
            }
            return outList;
        }

        private static bool LockBlocks(CombatCtx X, int caster, BattleCardInstance u)
            => u.t.curseImmune && !X.P[caster].field.Contains(u);

        private static int AddUnitStat(CombatCtx X, BattleCardInstance u, string st, int delta, int caster)
        {
            if (st == "d" && LockBlocks(X, caster, u) && delta < 0)
            {
                Float(X, u.uid.ToString(), "저주 면역", "miss");
                return 0;
            }
            int before = st == "a" ? u.t.a : st == "d" ? u.t.d : u.t.h;
            if (st == "a") u.t.a += delta;
            else if (st == "d") u.t.d += delta;
            else u.t.h += delta;
            u.t.ApplyPins();
            if (u.t.HpLeft <= 0) u.t.alive = false;
            int real = (st == "a" ? u.t.a : st == "d" ? u.t.d : u.t.h) - before;
            if (real != 0)
            {
                string sym = st == "a" ? "⚔" : st == "d" ? "⛨" : "♥";
                Float(X, u.uid.ToString(), $"{sym}{(real > 0 ? "+" : "−")}{Math.Abs(real)}", real > 0 ? "buff" : "debuff");
            }
            return real;
        }

        private static int GetCurStat(BattleCardInstance u, string st)
            => st == "h" ? u.t.HpLeft : st == "d" ? u.t.d : u.t.a;

        private static void SetSingleStat(CombatCtx X, int caster, BattleCardInstance u, string st, int val)
        {
            if (st == "a") SetUnitStats(X, caster, u, val, null, null, null);
            else if (st == "d") SetUnitStats(X, caster, u, null, val, null, null);
            else SetUnitStats(X, caster, u, null, null, val, null);
        }

        private static void SetUnitStats(CombatCtx X, int caster, BattleCardInstance u, int? na, int? nd, int? nh, string tag)
        {
            if (na.HasValue) u.t.a = Math.Max(0, na.Value);
            if (nd.HasValue && !(LockBlocks(X, caster, u) && nd.Value < u.t.d)) u.t.d = nd.Value;
            if (nh.HasValue) { u.t.h = nh.Value; u.t.dmg = 0; }
            u.t.ApplyPins();
            if (u.t.alive && u.t.HpLeft <= 0) u.t.alive = false;
            else if (!string.IsNullOrEmpty(tag)) Float(X, u.uid.ToString(), $"{tag} {u.t.a}/{u.t.d}/{Math.Max(0, u.t.HpLeft)}", "buff");
        }

        private static void EnforceAllPins(CombatCtx X)
        {
            foreach (var p in X.P)
                foreach (var u in LiveUnits(p))
                {
                    u.t.ApplyPins();
                    if (u.t.HpLeft <= 0) u.t.alive = false;
                }
        }

        private static void GrantAbilitiesToUnit(BattleCardInstance u, JObject abObj, int ward)
        {
            if (abObj != null)
            {
                foreach (var prop in abObj.Properties())
                {
                    if (prop.Value.Type == JTokenType.Boolean && prop.Value.Value<bool>())
                        u.t.grantedBool.Add(prop.Name);
                    else if (prop.Value.Type == JTokenType.Integer)
                        u.t.grantedNum[prop.Name] = (u.t.grantedNum.TryGetValue(prop.Name, out int cur) ? cur : 0) + prop.Value.Value<int>();
                }
            }
            if (ward > 0) u.t.ward += ward;
        }

        private static void SilenceUnit(BattleCardInstance u)
        {
            foreach (string ko in AbilKoToKey.Keys) u.t.disabledAbils.Add(ko);
            u.t.shield = false;
            u.t.thorns = 0;
            u.t.ward = 0;
            u.t.taunt = false;
        }

        private static List<RolledCoinPart> RollClashCoins(CombatCtx X, BattleCardInstance u, bool keepDef)
            => RollClashCoins(X, u, keepDef, out _);

        private static List<RolledCoinPart> RollClashCoins(CombatCtx X, BattleCardInstance u, bool keepDef, out bool kept)
        {
            if (keepDef && X.defFix.TryGetValue(u.uid, out var saved))
            {
                kept = true;
                return saved.ConvertAll(c => c.Clone());
            }
            kept = false;
            var defs = BuildCoinDefs(u);
            var sums = new Dictionary<int, int>();
            foreach (var k in defs) sums[k.groupIndex] = (sums.TryGetValue(k.groupIndex, out int s) ? s : 0) + k.v;

            var faceByGroup = new Dictionary<int, bool>();
            foreach (var k in defs)
            {
                if (!faceByGroup.TryGetValue(k.groupIndex, out bool heads))
                {
                    heads = !u.t.noCoin && X.rng.Flip(EtherionDB.Rules.coinP);
                    string key = $"{X.clashN}:{u.uid}:{k.groupIndex}";
                    if (X.coinOverrides != null && X.coinOverrides.TryGetValue(key, out bool ov) && !u.t.noCoin)
                        heads = ov;
                    if (u.t.fate && !u.t.noCoin) heads = sums[k.groupIndex] > 0;
                    if (u.t.jam && !u.t.noCoin) heads = sums[k.groupIndex] < 0;
                    faceByGroup[k.groupIndex] = heads;
                }
                k.heads = faceByGroup[k.groupIndex];
            }
            if (keepDef && defs.Count > 0)
                X.defFix[u.uid] = defs.ConvertAll(c => c.Clone());
            return defs;
        }

        private static void ApplyRolledCoinsToUnit(CombatCtx X, BattleCardInstance u, List<RolledCoinPart> coins)
        {
            var old = u.t.coinApplied;
            var nb = new StatTriplet();
            int mul = X.rules.coinMul;
            foreach (var k in coins) if (k.heads == true) nb.Add(k.st, k.v * mul);

            int da = nb.a - old.a, dd = nb.d - old.d, dh = nb.h - old.h;
            if (u.t.curseImmune && dd < 0) dd = Math.Max(dd, -Math.Max(0, old.d));

            int ba = u.t.a, bd = u.t.d, bh = u.t.h;
            u.t.a += da; u.t.d += dd; u.t.h += dh;
            u.t.ApplyPins();

            var got = new StatTriplet { a = u.t.a - ba, d = u.t.d - bd, h = u.t.h - bh };
            u.t.coinApplied = new StatTriplet { a = old.a + got.a, d = old.d + got.d, h = old.h + got.h };
            u.t.coins = coins;

            if (got.a != 0) Float(X, u.uid.ToString(), $"⚔{(got.a > 0 ? "+" : "−")}{Math.Abs(got.a)}", got.a > 0 ? "cpop up" : "cpop down");
            if (got.d != 0) Float(X, u.uid.ToString(), $"⛨{(got.d > 0 ? "+" : "−")}{Math.Abs(got.d)}", got.d > 0 ? "cpop up" : "cpop down");
            if (got.h != 0) Float(X, u.uid.ToString(), $"♥{(got.h > 0 ? "+" : "−")}{Math.Abs(got.h)}", got.h > 0 ? "cpop up" : "cpop down");

            if (u.t.alive && u.t.HpLeft <= 0) u.t.alive = false;
        }

        public static void SyncPrepAuras(PlayerBattleState p)
        {
            var dummy = new CombatCtx { P = new[] { p, p }, rec = false };
            SyncAurasInternal(dummy, livePrep: true);
        }

        private static void SyncCombatAuras(CombatCtx X) => SyncAurasInternal(X, livePrep: false);

        private static void SyncAurasInternal(CombatCtx X, bool livePrep)
        {
            foreach (var p in X.P.Distinct())
            {
                var us = LiveUnits(p);
                var wants = us.Select(_ => new Dictionary<string, int>()).ToList();
                bool hasCritOrShred = us.Any(v => { var b = GetAbilities(v); return b.crit || b.shred; });

                for (int i = 0; i < us.Count; i++)
                {
                    var r = us[i];
                    int calmRange = r.Def.gift?["calm"]?.Value<int>() ?? 0;
                    if (calmRange > 0)
                    {
                        for (int j = 0; j < us.Count; j++)
                            if (i != j && Math.Abs(i - j) <= calmRange)
                                wants[j]["calm"] = (wants[j].TryGetValue("calm", out int cv) ? cv : 0) + 1;
                    }
                    int auraRange = r.Def.gift?["aura"]?.Value<int>() ?? 0;
                    if (auraRange <= 0) continue;
                    var auraDef = EtherionDB.RareAura[r.Def.group] as JObject;
                    if (auraDef == null) continue;
                    if (auraDef["need"]?.ToString() == "crit" && !hasCritOrShred) continue;

                    if (auraDef["eff"] is JObject eff)
                    {
                        for (int j = 0; j < us.Count; j++)
                        {
                            if (i == j || Math.Abs(i - j) > auraRange) continue;
                            foreach (var prop in eff.Properties())
                            {
                                int add = prop.Value.Type == JTokenType.Boolean ? (prop.Value.Value<bool>() ? 1 : 0) : prop.Value.Value<int>();
                                wants[j][prop.Name] = (wants[j].TryGetValue(prop.Name, out int wv) ? wv : 0) + add;
                            }
                        }
                    }
                }

                for (int j = 0; j < us.Count; j++)
                {
                    var u = us[j];
                    var old = u.t.auraBonus;
                    var w = wants[j];
                    if (!livePrep)
                    {
                        foreach (var kv in old)
                            w[kv.Key] = Math.Max(w.TryGetValue(kv.Key, out int wv) ? wv : 0, kv.Value);
                    }

                    var pm = GetPinModes(u);
                    foreach (string st in new[] { "a", "d" })
                    {
                        bool blocked = pm.TryGetValue(st, out char m) && (m == 'L' || m == 'D');
                        int nv = blocked ? 0 : (w.TryGetValue(st, out int wv) ? wv : 0);
                        int ov = old.TryGetValue(st, out int oldV) ? oldV : 0;
                        int dv = nv - ov;
                        if (dv != 0)
                        {
                            if (st == "a") u.t.a += dv; else u.t.d += dv;
                        }
                        if (nv > 0) w[st] = nv; else w.Remove(st);
                    }
                    foreach (string abk in new[] { "ward", "thorns" })
                    {
                        int nv = w.TryGetValue(abk, out int wv) ? wv : 0;
                        int ov = old.TryGetValue(abk, out int oldV) ? oldV : 0;
                        int dv = nv - ov;
                        if (dv != 0)
                        {
                            if (abk == "ward") u.t.ward = Math.Max(0, u.t.ward + dv);
                            else u.t.thorns = Math.Max(0, u.t.thorns + dv);
                        }
                    }
                    u.t.auraBonus = w;
                }
            }
        }

        private static void RollShieldAndEyeCoins(CombatCtx X)
        {
            bool any = false;
            foreach (var p in X.P)
            {
                foreach (var u in LiveUnits(p))
                {
                    var ab = GetAbilities(u);
                    if (ab.shield)
                    {
                        bool h = X.rng.Flip(EtherionDB.Rules.coinP);
                        if (h && !u.t.shield) { u.t.shield = true; u.t.shieldFromCoin = true; }
                        Float(X, u.uid.ToString(), h ? "보호막 앞면" : "보호막 뒷면", h ? "shield" : "miss");
                        any = true;
                    }
                    if (ab.uniqueKey == "eye")
                    {
                        u.keep.eyeTurn = X.turn;
                        u.keep.eyeHeads = X.rng.Flip(EtherionDB.Rules.coinP);
                        Float(X, u.uid.ToString(), u.keep.eyeHeads ? "폭풍의 눈 앞면" : "폭풍의 눈 뒷면", u.keep.eyeHeads ? "shield" : "miss");
                        any = true;
                    }
                }
            }
            if (any) PushStep(X, new BattleStep { durationMs = 520 });
        }

        private static bool TryWingBlock(CombatCtx X, PlayerBattleState D, BattleCardInstance tg, string tag)
        {
            var list = LiveUnits(D);
            int at = list.IndexOf(tg);
            var wing = list.Take(Math.Max(0, at)).FirstOrDefault(f => GetAbilities(f).uniqueKey == "wings");
            if (wing == null) return false;
            if (wing.keep.wingTurn != X.turn) { wing.keep.wingTurn = X.turn; wing.keep.wingUsed = 0; }
            if (wing.keep.wingUsed >= 2) return false;
            wing.keep.wingUsed++;
            Float(X, tg.uid.ToString(), "날개 그늘", "shield block");
            return true;
        }

        private static bool TryEyeDodge(CombatCtx X, BattleCardInstance u)
        {
            if (GetAbilities(u).uniqueKey != "eye") return false;
            if (u.keep.eyeTurn != X.turn || !u.keep.eyeHeads) return false;
            u.keep.eyeHeads = false;
            Float(X, u.uid.ToString(), "빗나감", "miss");
            return true;
        }

        private static List<BattleCardInstance> FilterEyeTargets(CombatCtx X, List<BattleCardInstance> list)
        {
            var res = new List<BattleCardInstance>();
            foreach (var u in list)
            {
                string uk = GetAbilities(u).uniqueKey;
                if (uk == "absorb") { Float(X, u.uid.ToString(), "흡수", "miss"); continue; }
                if (uk == "eye")
                {
                    string key = u.uid.ToString();
                    if (!X.eyeCast.TryGetValue(key, out bool dodged))
                    {
                        dodged = TryEyeDodge(X, u);
                        X.eyeCast[key] = dodged;
                    }
                    if (dodged) continue;
                }
                res.Add(u);
            }
            return res;
        }

        private static int ApplySteelLinkSplit(CombatCtx X, BattleCardInstance u, int dmg, string tag, bool ignoreDef)
        {
            if (dmg < 2 || (X.castingDepth > 0 && !X.linkSolo)) return dmg;
            var owner = X.P.FirstOrDefault(p => p.field.Contains(u));
            if (owner == null) return dmg;
            var live = LiveUnits(owner);
            int idx = live.IndexOf(u);
            if (idx < 0 || idx + 1 >= live.Count || GetAbilities(live[idx + 1]).uniqueKey != "link") return dmg;

            var chainUnit = live[idx + 1];
            int share = (dmg + 1) / 2;
            bool raw = X.castingDepth > 0 ? (tag != "물리" && tag != "환각") : ignoreDef;
            int give = raw ? share : HitCalc(share, chainUnit.t.d);
            if (give > 0)
            {
                chainUnit.t.dmg += give;
                Float(X, chainUnit.uid.ToString(), $"사슬 −{give}", "dmg");
                if (chainUnit.t.HpLeft <= 0) chainUnit.t.alive = false;
            }
            else Float(X, chainUnit.uid.ToString(), "사슬 막음", "shield block");
            return dmg - share;
        }

        private static int GetMermaidCalmCut(CombatCtx X, BattleCardInstance u)
        {
            var p = X.P.FirstOrDefault(q => q.field.Contains(u));
            if (p == null) return 0;
            var us = LiveUnits(p);
            int idx = us.IndexOf(u);
            int cut = 0;
            if (idx >= 0)
            {
                for (int j = 0; j < us.Count; j++)
                    if (idx != j && Math.Abs(idx - j) <= GetAbilities(us[j]).calm) cut++;
            }
            int auCalm = u.t.auraBonus.TryGetValue("calm", out int ac) ? ac : 0;
            return Math.Max(cut, auCalm) + u.t.calmTemp;
        }

        private static int CountTotalCoinsOnUnit(BattleCardInstance u)
        {
            int c1 = u.Def.co?.Sum(x => x.n) ?? 0;
            int c2 = u.item?.Def?.co?.Sum(x => x.n) ?? 0;
            return c1 + c2;
        }

        private static int GetSpecialHuntBonus(CombatCtx X, BattleCardInstance src, BattleCardInstance tgt)
            => (GetAbilities(src).huntfire && tgt.keep.ScorchSum > 0) ? tgt.keep.ScorchSum : 0;

        private static int GetConductBonus(CombatCtx X, BattleCardInstance src, BattleCardInstance tgt)
            => (GetAbilities(src).conduct && tgt.t.zap) ? 2 : 0;

        private static int ApplyAbyssVeil(CombatCtx X, BattleCardInstance src, BattleCardInstance tgt, int dmg)
        {
            if (dmg <= 0 || !tgt.t.alive || !GetAbilities(tgt).veil) return dmg;
            int gap = src.Def.lv - tgt.Def.lv;
            return gap == 0 ? dmg : Math.Max(0, dmg - gap);
        }

        private static void ApplyAbyssLeech(CombatCtx X, BattleCardInstance u, int got, int foeHpBefore)
        {
            if (got <= 0 || !u.t.alive || !GetAbilities(u).leech) return;
            if (u.t.pinH.active && u.t.pinH.hi.HasValue) return;
            int amt = Math.Min((got + 1) / 2, Math.Max(0, foeHpBefore));
            int heal = Math.Min(amt, u.t.dmg);
            u.t.dmg -= heal;
            int over = amt - heal;
            if (over > 0) u.t.h += over;
            if (amt > 0) Float(X, u.uid.ToString(), $"흡혈 ♥+{amt}", "heal");
        }

        private static void ApplySpecialRiposteAndDrain(CombatCtx X, BattleCardInstance atk, BattleCardInstance def, int blocked)
        {
            var ab = GetAbilities(def);
            if (ab.riposte && atk.t.alive && blocked > 0)
            {
                HurtUnit(X, atk, blocked, "되받기", true);
                if (!atk.t.alive) atk.t.killerUid = def.uid;
            }
            if (ab.drain && atk.t.alive)
            {
                HurtUnit(X, atk, 1, "뿌리 흡수", true);
                if (!atk.t.alive) atk.t.killerUid = def.uid;
                if (def.t.alive && def.t.dmg > 0) { def.t.dmg -= 1; Float(X, def.uid.ToString(), "뿌리 흡수 ♥+1", "heal"); }
            }
        }

        private static void ApplySpecialMark(CombatCtx X, BattleCardInstance src, BattleCardInstance tgt)
        {
            if (!GetAbilities(src).mark || !tgt.t.alive || tgt.t.marked) return;
            tgt.t.marked = true;
            int before = tgt.t.d;
            tgt.t.d -= 2;
            tgt.t.ApplyPins();
            if (before - tgt.t.d > 0) Float(X, tgt.uid.ToString(), $"표식 ⛨−{before - tgt.t.d}", "debuff");
        }

        private static void ApplyGoblinIgniteAndArmor(CombatCtx X, BattleCardInstance Au, BattleCardInstance Du)
        {
            int ig = GetAbilities(Au).ignite;
            if (ig > 0 && Du.t.alive) ApplyGoblinScorch(X, Du, ig, Au.uid);

            int fa = GetAbilities(Du).farmor;
            if (fa > 0 && Au.t.alive && !GetAbilities(Au).ranged) ApplyGoblinScorch(X, Au, fa, Du.uid);
        }

        private static void ApplyGoblinScorch(CombatCtx X, BattleCardInstance u, int n, int? byUid)
        {
            if (u == null || !u.t.alive || n <= 0) return;
            if (u.Def.group == "G3") { n -= 1; if (n <= 0) { Float(X, u.uid.ToString(), "물에 꺼짐", "miss"); return; } }
            u.keep.burns.Add(new TimedStackEntry { n = n, turn = X.turn, byUid = byUid });
            Float(X, u.uid.ToString(), $"화상 {n}", "debuff");
        }

        private static bool TriggerBurnsOnUnits(CombatCtx X, PlayerBattleState p, List<BattleCardInstance> units, Func<TimedStackEntry, bool> predicate, int extra)
        {
            var q = QueueOf(p);
            var spreads = new List<(BattleCardInstance target, int n, int? by)>();
            bool any = false;

            foreach (var u in units)
            {
                if (!u.t.alive) continue;
                var due = u.keep.burns.Where(predicate).ToList();
                if (due.Count == 0 && extra <= 0) continue;
                u.keep.burns.RemoveAll(b => due.Contains(b));
                any = true;
                int idx = q.IndexOf(u);
                foreach (var b in due)
                {
                    if (!u.t.alive) break;
                    HurtUnit(X, u, b.n, "화상", true);
                    if (b.n >= 2)
                    {
                        if (idx > 0) spreads.Add((q[idx - 1], b.n - 1, b.byUid));
                        if (idx + 1 < q.Count) spreads.Add((q[idx + 1], b.n - 1, b.byUid));
                    }
                }
                if (extra > 0 && u.t.alive) HurtUnit(X, u, extra, "기폭", true);
            }
            foreach (var sp in spreads) ApplyGoblinScorch(X, sp.target, sp.n, sp.by);
            return any;
        }

        private static void ApplyKeraunShock(CombatCtx X, BattleCardInstance Au, BattleCardInstance Du)
        {
            int sh = GetAbilities(Du).shock;
            if (sh <= 0 || !Au.t.alive) return;
            int prev = Au.keep.shockTurn > X.turn ? Au.keep.shockAmount : 0;
            Au.keep.shockTurn = X.turn + 1;
            Au.keep.shockAmount = Math.Max(prev, sh);
            Float(X, Au.uid.ToString(), $"감전 {sh}", "debuff");
        }

        private static void OnClashHitEffects(CombatCtx X, BattleCardInstance src, BattleCardInstance tgt, int got, bool isCounter)
        {
            if (got > 0 && tgt.t.alive && !tgt.Def.token)
            {
                string uk = GetAbilities(src).uniqueKey;
                if (uk == "ember" && !tgt.keep.emberTurn.HasValue && src.keep.emberCastTurn != X.turn)
                {
                    src.keep.emberCastTurn = X.turn;
                    tgt.keep.emberTurn = X.turn;
                    Float(X, tgt.uid.ToString(), "불씨", "debuff");
                }
                int bl = GetAbilities(src).bleed;
                if (bl > 0 && !tgt.t.noBleed)
                {
                    int add = tgt.Def.group == "A2" ? bl - 1 : bl;
                    if (add > 0)
                    {
                        tgt.t.bleed += add;
                        tgt.t.bleedByUid = src.uid;
                        X.bleedSources[src.uid] = src;
                        Float(X, tgt.uid.ToString(), $"출혈 {tgt.t.bleed}", "debuff");
                    }
                }
                if (uk == "brand" && !tgt.keep.brand)
                {
                    tgt.keep.brand = true;
                    Float(X, tgt.uid.ToString(), "낙인 · 유지비 +1", "debuff");
                }
            }
            if (!tgt.t.alive && src.t.alive)
            {
                tgt.t.killerUid = src.uid;
                tgt.t.killedByCounter = isCounter;
            }
        }

        private static bool RunBleedTick(CombatCtx X)
        {
            bool died = false;
            foreach (var p in X.P)
            {
                foreach (var u in LiveUnits(p))
                {
                    if (u.t.bleed <= 0) continue;
                    int wardCut = Math.Min(u.t.bleed, Math.Max(0, u.t.ward));
                    int n = u.t.bleed - wardCut;
                    if (n <= 0) { Float(X, u.uid.ToString(), "가호 · 출혈 막음", "shield block"); continue; }
                    u.t.dmg += n;
                    Float(X, u.uid.ToString(), $"출혈 −{n}", "dmg");
                    if (u.t.HpLeft <= 0 && u.t.endure) { u.t.endure = false; u.t.dmg = u.t.h - 1; continue; }
                    if (u.t.HpLeft <= 0) { u.t.alive = false; u.t.killerUid = u.t.bleedByUid; u.t.bledOut = true; died = true; }
                }
            }
            return died;
        }

        private static void RunMermaidSwell(CombatCtx X)
        {
            if (X.currentClash == null) return;
            var au = X.currentClash[0];
            var du = X.currentClash[1];
            if (!du.t.alive || !GetAbilities(au).swell || GetAbilities(du).firm) return;
            var D = X.P.FirstOrDefault(p => p.field.Contains(du));
            if (D == null) return;
            int i = Array.IndexOf(D.field, du);
            int j = i + 1;
            while (j < D.field.Length && !(D.field[j] != null && D.field[j].Def.IsUnit && D.field[j].t.alive && !GetAbilities(D.field[j]).firm))
                j++;
            if (j >= D.field.Length) return;
            (D.field[i], D.field[j]) = (D.field[j], D.field[i]);
            Float(X, du.uid.ToString(), "너울 · 밀려남", "debuff");
            SyncCombatAuras(X);
            PushStep(X, new BattleStep { swellPushUid = du.uid, durationMs = 420 });
        }

        private static void RunMermaidHeal(CombatCtx X)
        {
            var xs = X.currentClash;
            X.currentClash = null;
            if (xs == null) return;
            foreach (var u in xs)
            {
                if (u == null || !u.t.alive || u.t.dmg <= 0) continue;
                int hl = GetAbilities(u).heal;
                if (hl <= 0) continue;
                int rec = Math.Min(hl, u.t.dmg);
                u.t.dmg -= rec;
                Float(X, u.uid.ToString(), $"치유 +{rec}", "heal");
            }
        }

        private static void RunRegenTick(CombatCtx X)
        {
            foreach (var p in X.P)
            {
                foreach (var u in LiveUnits(p))
                {
                    if (u.t.regenHold) { u.t.regenHold = false; continue; }
                    int rg = GetAbilities(u).regen;
                    if (rg <= 0 || u.keep.ScorchSum > 0 || u.keep.emberTurn.HasValue) continue;
                    bool canHeal = !(u.t.pinH.active && u.t.pinH.hi.HasValue);
                    int h = canHeal ? Math.Min(rg, u.t.dmg) : 0;
                    int d = Math.Max(0, Math.Min(rg, u.t.rb.d - u.t.d));
                    if (h == 0 && d == 0) continue;
                    u.t.dmg -= h;
                    u.t.d += d;
                    u.t.ApplyPins();
                    Float(X, u.uid.ToString(), $"재생{(h > 0 ? $" ♥+{h}" : "")}{(d > 0 ? $" ⛨+{d}" : "")}", "heal");
                }
            }
        }

        private static void RunStartPurify(CombatCtx X)
        {
            for (int i = 0; i < 2; i++)
            {
                var p = X.P[i];
                foreach (var u in LiveUnits(p))
                {
                    if (!GetAbilities(u).purify) continue;
                    AddDawnLight(X, i, 1, u.uid.ToString());
                    int washed = (u.keep.ScorchSum > 0 ? 1 : 0) + (u.keep.emberTurn.HasValue ? 1 : 0) + (u.keep.brand ? 1 : 0)
                               + u.keep.curseFear.Count + u.keep.cursePlague.Count;
                    u.keep.burns.Clear();
                    u.keep.emberTurn = null;
                    u.keep.brand = false;
                    u.keep.curseFear.Clear();
                    u.keep.cursePlague.Clear();
                    if (washed > 0)
                    {
                        AddDawnLight(X, i, washed, u.uid.ToString());
                        Float(X, u.uid.ToString(), "정화", "heal");
                    }
                }
            }
        }

        private static void ApplyCurse(CombatCtx X, BattleCardInstance u, string kind, int n, int caster)
        {
            if (u == null || !u.t.alive || n <= 0) return;
            if (u.t.curseImmune && !X.P[caster].field.Contains(u))
            {
                Float(X, u.uid.ToString(), "저주 면역", "miss");
                return;
            }
            var entry = new TimedStackEntry { n = n, turn = X.turn, byUid = caster };
            if (kind == "plague") u.keep.cursePlague.Add(entry);
            else u.keep.curseFear.Add(entry);
            Float(X, u.uid.ToString(), $"{(kind == "plague" ? "역병" : "공포")} {n}", "debuff");
        }

        private static bool IsUnitCursed(BattleCardInstance u)
            => u.keep.curseFear.Count > 0 || u.keep.cursePlague.Count > 0 || u.t.cursedFearThisTurn > 0 || u.t.cursedPlagueThisTurn;

        private static void RunCurseTick(CombatCtx X, Action sweep)
        {
            bool any = false;
            var plagueSpreads = new List<(BattleCardInstance u, int n, int caster)>();
            foreach (var p in X.P)
            {
                var q = QueueOf(p);
                foreach (var u in LiveUnits(p))
                {
                    var dueFear = u.keep.curseFear.Where(e => e.turn < X.turn).ToList();
                    var duePlague = u.keep.cursePlague.Where(e => e.turn < X.turn).ToList();
                    if (dueFear.Count == 0 && duePlague.Count == 0) continue;

                    u.keep.curseFear.RemoveAll(e => dueFear.Contains(e));
                    u.keep.cursePlague.RemoveAll(e => duePlague.Contains(e));
                    any = true;

                    int fearSum = dueFear.Sum(e => e.n);
                    if (fearSum > 0)
                    {
                        int da = Math.Min(fearSum, Math.Max(0, u.t.a));
                        int dd = (fearSum + 2) / 3 + (u.Def.group == "B2" ? 1 : 0);
                        if (da > 0) AddUnitStat(X, u, "a", -da, 1 - p.idx);
                        AddUnitStat(X, u, "d", -dd, 1 - p.idx);
                        u.t.cursedFearThisTurn = fearSum;
                    }
                    if (duePlague.Count > 0)
                    {
                        SilenceUnit(u);
                        u.t.cursedPlagueThisTurn = true;
                        Float(X, u.uid.ToString(), "역병 · 능력 꺼짐", "debuff");
                        int idx = q.IndexOf(u);
                        foreach (var e in duePlague)
                        {
                            if (e.n >= 2)
                            {
                                if (idx > 0) plagueSpreads.Add((q[idx - 1], e.n - 1, e.byUid ?? (1 - p.idx)));
                                if (idx + 1 < q.Count) plagueSpreads.Add((q[idx + 1], e.n - 1, e.byUid ?? (1 - p.idx)));
                            }
                        }
                    }
                }
            }
            foreach (var sp in plagueSpreads) ApplyCurse(X, sp.u, "plague", sp.n, sp.caster);
            if (any) sweep();
        }

        private static void RunSpecialCombatStart(CombatCtx X)
        {
            foreach (var p in X.P)
            {
                var o = X.P[1 - p.idx];
                foreach (var f in LiveUnits(p).Where(u => GetAbilities(u).flow))
                {
                    var hurtAlly = LiveUnits(p).Where(u => u.t.dmg > 0).OrderByDescending(u => u.t.dmg).FirstOrDefault();
                    if (hurtAlly == null) break;
                    int heal = Math.Min(2, hurtAlly.t.dmg);
                    hurtAlly.t.dmg -= heal;
                    Float(X, hurtAlly.uid.ToString(), $"밀물 ♥+{heal}", "heal");
                }
                foreach (var s in LiveUnits(p).Where(u => GetAbilities(u).sentry))
                {
                    foreach (var foe in LiveUnits(o).Where(u => u.summonedTurn == X.turn))
                    {
                        HurtUnit(X, foe, 3, "경계의 화살", true);
                        if (!foe.t.alive) foe.t.killerUid = s.uid;
                    }
                }
            }
        }

        private static void RunMermaidTideStart(CombatCtx X)
        {
            for (int i = 0; i < 2; i++)
            {
                bool atk = i == X.ai;
                foreach (var u in LiveUnits(X.P[i]))
                {
                    int td = GetAbilities(u).tidal;
                    if (td > 0) AddUnitStat(X, u, atk ? "a" : "d", td, i);
                }
            }
        }

        private static void RunUniqueCombatStart(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P)
            {
                var o = X.P[1 - p.idx];
                foreach (var u in LiveUnits(p))
                {
                    if (u.id == "TK-U-ROOT" && u.keep.bornTurn.HasValue && u.keep.bornTurn.Value < X.turn && !string.IsNullOrEmpty(u.keep.reviveCardId))
                    {
                        int sIdx = Array.IndexOf(p.field, u);
                        var nu = new BattleCardInstance { uid = X.NextTokenUid(), id = u.keep.reviveCardId, summonedTurn = X.turn };
                        ResetUnitTurn(nu, X.rules);
                        nu.keep.rooted = true;
                        p.field[sIdx] = nu;
                        Float(X, nu.uid.ToString(), "다시 자람", "heal");
                    }
                    if (GetAbilities(u).uniqueKey == "charge" && u.keep.charge >= 2)
                    {
                        u.keep.charge = 0;
                        foreach (var foe in LiveUnits(o)) HurtUnit(X, foe, 2, "축전", true);
                        any = true;
                    }
                }
                foreach (var u in LiveUnits(p))
                {
                    if (u.keep.emberTurn.HasValue && u.keep.emberTurn.Value < X.turn)
                    {
                        HurtUnit(X, u, 2, "불씨", true);
                        any = true;
                        if (!u.t.alive)
                        {
                            var nx = QueueOf(p).FirstOrDefault(x => x != u && !x.Def.token && !x.keep.emberTurn.HasValue);
                            if (nx != null) nx.keep.emberTurn = X.turn;
                        }
                    }
                }
            }
            if (any) sweep();
        }

        private static void RunGoblinBurnTick(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P)
                any = TriggerBurnsOnUnits(X, p, LiveUnits(p), b => b.turn < X.turn, 0) || any;
            if (any) sweep();
        }

        private static bool DetonateScheduledBombs(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P)
            {
                var o = X.P[1 - p.idx];
                for (int s = 0; s < p.field.Length; s++)
                {
                    var u = p.field[s];
                    if (u == null || !u.Def.IsUnit || !u.t.alive || u.id != "TK-U-BOMB") continue;
                    if (!u.keep.fuseTurn.HasValue || u.keep.fuseTurn.Value >= X.turn) continue;
                    var opp = o.field[s];
                    if (opp != null && opp.Def.IsUnit && opp.t.alive && !TryEyeDodge(X, opp))
                        ApplyGoblinScorch(X, opp, u.keep.kegFaceBurn > 0 ? u.keep.kegFaceBurn : 3, null);
                    u.t.alive = false;
                    any = true;
                }
            }
            if (any) sweep();
            return any;
        }

        private static void OnSpellCastHooks(CombatCtx X, int caster, BattleCardInstance it)
        {
            var p = X.P[caster];
            var o = X.P[1 - caster];
            foreach (var u in LiveUnits(p))
            {
                var ab = GetAbilities(u);
                if (ab.overload && u.t.overloadCount < 3) { u.t.overloadCount++; u.t.a++; Float(X, u.uid.ToString(), "과부하 ⚔+1", "buff"); }
                if (ab.uniqueKey == "charge") { u.keep.charge = Math.Min(2, u.keep.charge + 1); Float(X, u.uid.ToString(), $"플라즈마 {u.keep.charge}", "buff"); }
                if (ab.uniqueKey == "tide" && u.keep.tideTurn != X.turn)
                {
                    string recId = p.fell.LastOrDefault(id => p.burn.Contains(id));
                    if (!string.IsNullOrEmpty(recId))
                    {
                        u.keep.tideTurn = X.turn;
                        RemoveLast(p.fell, recId);
                        RemoveLast(p.burn, recId);
                        p.pendingHandReturn.Add(recId);
                        Float(X, u.uid.ToString(), "돌아오는 물결", "heal");
                    }
                }
            }
            foreach (var u in LiveUnits(o).Where(u => GetAbilities(u).uniqueKey == "absorb"))
                u.keep.mana = Math.Min(4, u.keep.mana + 1);
        }

        private static bool StealCardToBack(CombatCtx X, int caster, BattleCardInstance spellCard, BattleCardInstance tg)
        {
            var p = X.P[caster];
            var o = X.P[1 - caster];
            if (tg.Def.IsUnit && GetAbilities(tg).firm)
            {
                Float(X, tg.uid.ToString(), "굳건", "shield block");
                return false;
            }
            var xs = p.field.Where(u => u != null && u != spellCard).ToList();
            if (xs.Count >= EtherionDB.Rules.slots) return false;
            int col = Array.IndexOf(o.field, tg);
            if (col >= 0) o.field[col] = null;
            PackField(o);

            xs.Add(tg);
            for (int s = 0; s < p.field.Length; s++) p.field[s] = s < xs.Count ? xs[s] : null;
            if (!tg.fromOwner.HasValue) tg.fromOwner = o.idx;
            if (tg.Def.IsUnit) { tg.tokTemp = true; tg.t.stolen = true; }
            else
            {
                var q = X.pend.FirstOrDefault(z => z.card == tg);
                if (q != null) { q.owner = p; q.who = caster == X.ai ? "atk" : "def"; }
            }
            foreach (var q in X.pend) q.slot1Based = Array.IndexOf(q.owner.field, q.card) + 1;
            Float(X, tg.uid.ToString(), "빼앗김", "debuff");
            return true;
        }

        private static BattleCardInstance SpawnTimebombKeg(CombatCtx X)
        {
            var u = new BattleCardInstance { uid = X.NextTokenUid(), id = "TK-U-BOMB", summonedTurn = X.turn };
            ResetUnitTurn(u, X.rules);
            u.keep.fuseTurn = X.turn;
            u.keep.kegFaceBurn = 3;
            u.keep.isTimebombKeg = true;
            return u;
        }

        private static void MarkSacrificeTarget(CombatCtx X, BattleCardInstance u)
        {
            if (X.currentOffer == null || !u.t.alive || X.currentOffer.markedUids.Contains(u.uid)) return;
            X.currentOffer.markedUids.Add(u.uid);
            u.t.sacOfferIds.Add(X.currentOffer.id);
            Float(X, u.uid.ToString(), "제물 증표", "debuff");
        }

        private static int GetSacrificeOwed(CombatCtx X, int playerIdx)
        {
            int n = 0;
            foreach (var off in X.offers)
            {
                if (off.casterIdx == playerIdx && !off.done && LiveUnits(X.P[1 - playerIdx]).Any(u => off.markedUids.Contains(u.uid)))
                    n += off.lifePaid;
            }
            return n;
        }

        private static void PreSweepHooks(CombatCtx X)
        {
            foreach (var p in X.P)
            {
                var o = X.P[1 - p.idx];
                for (int s = 0; s < p.field.Length; s++)
                {
                    var v = p.field[s];
                    if (v == null || !v.Def.IsUnit || v.t.alive || v.t.uDone) continue;
                    v.t.uDone = true;
                    if (v.phantom) continue;

                    BattleCardInstance killer = null;
                    if (v.t.killerUid.HasValue)
                    {
                        killer = o.field.FirstOrDefault(x => x != null && x.uid == v.t.killerUid.Value)
                              ?? (v.t.bledOut && X.bleedSources.TryGetValue(v.t.killerUid.Value, out var bs) ? bs : null);
                    }

                    // [세이렌의 노래]
                    if (killer != null && killer.t.alive && GetAbilities(killer).uniqueKey == "siren"
                        && killer.keep.sang < 1 && o.field.Any(x => x == null) && !v.Def.token && !GetAbilities(v).firm)
                    {
                        killer.keep.sang++;
                        v.t.alive = true;
                        v.t.dmg = v.t.h - 1;
                        v.t.killerUid = null;
                        v.t.uDone = false;
                        v.tokTemp = false;
                        if (!v.fromOwner.HasValue) v.fromOwner = p.idx;
                        p.field[s] = null;
                        int dst = Array.IndexOf(o.field, null);
                        if (dst >= 0) o.field[dst] = v;
                        PackField(p);
                        Float(X, v.uid.ToString(), "세이렌의 노래", "debuff");
                        continue;
                    }

                    // [제물 증표] 회수
                    if (v.t.sacOfferIds.Count > 0)
                    {
                        int back = 0;
                        foreach (int id in v.t.sacOfferIds)
                        {
                            var off = X.offers[id];
                            if (!off.done && off.casterIdx == o.idx) { off.done = true; back += off.lifePaid; v.t.sacToPlayer = o.idx; }
                        }
                        if (back > 0)
                        {
                            o.life = Math.Min(EtherionDB.Rules.lifeCap, o.life + back);
                            Float(X, "life" + o.idx, $"제물 +{back}", "heal");
                        }
                    }

                    // [강탈] · [심판] · [포식]
                    if (killer != null && string.IsNullOrEmpty(v.t.killVia))
                    {
                        var kab = GetAbilities(killer);
                        if (kab.rob)
                        {
                            o.bonus += v.Def.lv;
                            Float(X, "crys" + o.idx, $"강탈 +{v.Def.lv}", "heal");
                        }
                        if (kab.judge && killer.keep.judgeTurn != X.turn)
                        {
                            killer.keep.judgeTurn = X.turn;
                            o.life = Math.Min(EtherionDB.Rules.lifeCap, o.life + 1);
                            Float(X, "life" + o.idx, "심판 +1", "heal");
                        }
                        if (kab.devour && killer.t.alive)
                        {
                            if (killer.keep.grow.a < 3) { killer.keep.grow.a++; killer.t.a++; }
                            if (killer.keep.grow.h < 3) { killer.keep.grow.h++; killer.t.h++; }
                            Float(X, killer.uid.ToString(), "포식 ⚔+1 ♥+1", "buff");
                        }
                        if (killer.t.alive)
                        {
                            if (kab.uniqueKey == "loot" && v.item == null && !v.Def.token && killer.keep.grow.a < 3)
                            {
                                killer.keep.grow.a++; killer.t.a++;
                                Float(X, killer.uid.ToString(), "전리품 ⚔+1", "buff");
                            }
                            if (kab.uniqueKey == "soul" && v.t.killedByCounter && !v.Def.token && killer.keep.soulTurn != X.turn)
                            {
                                killer.keep.soulTurn = X.turn;
                                v.t.soulToPlayer = o.idx;
                            }
                            if (kab.uniqueKey == "wolves")
                            {
                                var wk = new UnitKeepState { expireTurn = X.turn + 1 };
                                X.uAfter.Add(new PostSweepSpawn { owner = o, cardId = "TK-U-WOLF", afterUnit = killer, keep = wk, reason = "먼지 짐승" });
                            }
                        }
                    }

                    string vUk = GetAbilities(v).uniqueKey;
                    if (vUk == "timebomb") { v.t.bombAt = true; X.uAfter.Add(new PostSweepSpawn { owner = p, fillKegs = true }); }
                    if (vUk == "dawn") X.uAfter.Add(new PostSweepSpawn { owner = v.fromOwner.HasValue ? X.P[v.fromOwner.Value] : p, dawnPriestId = v.id, reason = "새벽의 부활" });
                    if (vUk == "root" && !v.keep.rooted && !v.t.soulToPlayer.HasValue)
                    {
                        v.t.rootNow = true;
                        X.uAfter.Add(new PostSweepSpawn { owner = p, cardId = "TK-U-ROOT", keep = new UnitKeepState { bornTurn = X.turn, reviveCardId = v.id }, reason = "다시 자라는 뿌리" });
                    }

                    if (!v.Def.token)
                    {
                        foreach (var sc in LiveUnits(p).Where(u => GetAbilities(u).uniqueKey == "scrap"))
                            sc.keep.scrap++;
                    }
                }
            }
        }

        private static void BuryDeadUnit(CombatCtx X, BattleCardInstance v, PlayerBattleState p, PlayerBattleState origOwner)
        {
            if (v.t.soulToPlayer.HasValue)
            {
                X.P[v.t.soulToPlayer.Value].pendingHandReturn.Add(v.id);
                if (X.rec) X.broken.Add((origOwner.idx, v.id, "unit"));
                return;
            }
            if (v.t.rootNow) return;
            if (v.t.sacToPlayer.HasValue)
            {
                X.P[v.t.sacToPlayer.Value].burn.Add(v.id);
                if (X.rec) X.broken.Add((origOwner.idx, v.id, "unit"));
                return;
            }
            origOwner.burn.Add(v.id);
            origOwner.fell.Add(v.id);
            if (X.rec) X.broken.Add((origOwner.idx, v.id, "unit"));
        }

        private static bool PostSweepSpawns(CombatCtx X)
        {
            if (X.uAfter.Count == 0) return false;
            var jobs = new List<PostSweepSpawn>(X.uAfter);
            X.uAfter.Clear();
            foreach (var q in jobs)
            {
                if (!string.IsNullOrEmpty(q.dawnPriestId))
                {
                    string reviveId = q.owner.fell.Where(id => id != q.dawnPriestId && q.owner.burn.Contains(id) && EtherionDB.Get(id) != null)
                        .OrderByDescending(id => EtherionDB.Get(id).lv).FirstOrDefault();
                    if (!string.IsNullOrEmpty(reviveId))
                    {
                        RemoveLast(q.owner.burn, reviveId);
                        RemoveLast(q.owner.fell, reviveId);
                        SpawnUnitAtFreeSlot(X, q.owner, reviveId, null, new UnitKeepState(), q.reason);
                    }
                    continue;
                }
                if (q.fillKegs)
                {
                    for (int s = 0; s < q.owner.field.Length; s++)
                        if (q.owner.field[s] == null) q.owner.field[s] = SpawnTimebombKeg(X);
                    continue;
                }
                var after = q.afterUnit != null && q.owner.field.Contains(q.afterUnit) && q.afterUnit.t.alive ? q.afterUnit : null;
                SpawnUnitAtFreeSlot(X, q.owner, q.cardId, after, q.keep, q.reason);
            }
            return true;
        }

        private static BattleCardInstance SpawnUnitAtFreeSlot(CombatCtx X, PlayerBattleState p, string id, BattleCardInstance after, UnitKeepState keep, string why)
        {
            int at = LandSlot(p, after);
            if (at < 0 || EtherionDB.Get(id) == null) return null;
            var u = new BattleCardInstance { uid = X.NextTokenUid(), id = id, summonedTurn = X.turn, keep = keep ?? new UnitKeepState() };
            ResetUnitTurn(u, X.rules);
            LandAt(p, at, u);
            if (!string.IsNullOrEmpty(why)) Float(X, u.uid.ToString(), why, "buff");
            PushStep(X, new BattleStep { conjureUid = u.uid, durationMs = 460 });
            return u;
        }

        private static void MartyrSweep(CombatCtx X)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!X.a2MartyrActive[i]) continue;
                var us = X.P[i].field.Where(it => it != null && it.Def.IsUnit && it.t != null).ToList();
                for (int k = 0; k < us.Count; k++)
                {
                    var v = us[k];
                    if (v.t.alive || v.t.martyrDone || v.phantom) continue;
                    v.t.martyrDone = true;
                    foreach (int dir in new[] { -1, 1 })
                    {
                        int j = k + dir;
                        while (j >= 0 && j < us.Count && !us[j].t.alive) j += dir;
                        if (j >= 0 && j < us.Count && !us[j].t.shield)
                        {
                            us[j].t.shield = true;
                            Float(X, us[j].uid.ToString(), "순교 · 보호막", "shield");
                        }
                    }
                }
            }
        }

        private static void OathSweep(CombatCtx X)
        {
            if (!X.g1OathActive) return;
            foreach (var p in X.P)
            {
                for (int s = 0; s < p.field.Length; s++)
                {
                    var v = p.field[s];
                    if (v == null || !v.Def.IsUnit || v.t.alive || v.phantom || v.t.bloodGone || v.t.bloodTokens.Count == 0) continue;
                    v.t.bloodGone = true;
                    for (int bi = 0; bi < v.t.bloodTokens.Count; bi++)
                    {
                        var bt = v.t.bloodTokens[bi];
                        if (bt.ownerUid == v.uid && !bt.atkSnap.HasValue)
                            v.t.bloodTokens[bi] = (bt.ownerUid, bt.name, Math.Max(0, v.t.a - v.t.coinApplied.a));
                    }
                    BattleCardInstance nextAlly = null;
                    for (int j = s + 1; j < p.field.Length; j++)
                        if (p.field[j] != null && p.field[j].Def.IsUnit && !p.field[j].phantom && !p.field[j].tokTemp && !p.field[j].t.bloodGone)
                        { nextAlly = p.field[j]; break; }
                    if (nextAlly != null)
                    {
                        nextAlly.t.bloodTokens.AddRange(v.t.bloodTokens);
                        Float(X, nextAlly.uid.ToString(), $"🩸+{v.t.bloodTokens.Count}", "buff");
                    }
                    v.t.bloodTokens.Clear();
                }
            }
        }

        private static void RunOathEnd(CombatCtx X)
        {
            foreach (var p in X.P)
            {
                foreach (var u in p.field)
                {
                    if (u == null || !u.Def.IsUnit || u.t == null) continue;
                    if (u.keep.bloodTurn <= X.turn) { u.keep.bloodStored.Clear(); u.keep.bloodTurn = -1; }
                    if (!u.t.alive || u.tokTemp || u.t.bloodTokens.Count == 0) continue;
                    var inherited = u.t.bloodTokens.Where(b => b.atkSnap.HasValue).Select(b => (b.atkSnap.Value, b.name)).ToList();
                    if (inherited.Count > 0)
                    {
                        u.keep.bloodTurn = X.turn + 1;
                        u.keep.bloodStored = inherited;
                    }
                }
            }
        }

        private static void ReturnMindControlledUnits(CombatCtx X)
        {
            foreach (var p in X.P)
            {
                for (int s = 0; s < p.field.Length; s++)
                {
                    var u = p.field[s];
                    if (u == null || !u.Def.IsUnit || !u.t.alive || string.IsNullOrEmpty(u.t.mindControlTag) || !u.fromOwner.HasValue)
                        continue;
                    var orig = X.P[u.fromOwner.Value];
                    if (orig == p) continue;
                    int dst = Array.IndexOf(orig.field, null);
                    if (dst < 0) continue;
                    p.field[s] = null;
                    PackField(p);
                    orig.field[dst] = u;
                    u.fromOwner = null;
                    u.tokTemp = false;
                    u.t.stolen = false;
                    u.t.mindControlTag = null;
                }
            }
        }

        private static void RunVictoryRoarEnd(CombatCtx X)
        {
            for (int i = 0; i < 2; i++)
            {
                foreach (int per in X.g1VictoryQueue[i])
                {
                    int n = LiveUnits(X.P[i]).Count * per;
                    if (n > 0)
                    {
                        X.P[1 - i].life -= n;
                        Float(X, "life" + (1 - i), $"함성 −{n}", "dmg big");
                    }
                }
            }
        }

        private static void RecordCelestialBlock(CombatCtx X, BattleCardInstance u, int blocked)
        {
            if (blocked <= 0) return;
            int idx = Array.FindIndex(X.P, p => p.field.Contains(u));
            if (idx < 0) return;
            X.a2BlockedThisTurn[idx] += blocked;
            AddDawnLight(X, idx, blocked, u.uid.ToString());
        }

        private static int AddDawnLight(CombatCtx X, int playerIdx, int val, string srcKey)
        {
            var p = X.P[playerIdx];
            if (!p.dawnLight.HasValue || val <= 0) return 0;
            int before = p.dawnLight.Value;
            p.dawnLight = Math.Min(37, before + val);
            int got = p.dawnLight.Value - before;
            if (got > 0 && !string.IsNullOrEmpty(srcKey))
                Float(X, srcKey, $"새벽빛 +{got}", "buff");
            return got;
        }

        private static void RunRetributionEnd(CombatCtx X, Action sweep)
        {
            bool any = false;
            for (int i = 0; i < 2; i++)
            {
                foreach (int _ in X.a2RetribQueue[i])
                {
                    int dmg = X.a2BlockedThisTurn[i];
                    var tg = LiveUnits(X.P[1 - i]).OrderByDescending(u => u.t.HpLeft).FirstOrDefault();
                    if (dmg > 0 && tg != null)
                    {
                        tg.t.dmg += dmg;
                        Float(X, tg.uid.ToString(), $"응보 −{dmg}", "dmg big");
                        if (tg.t.HpLeft <= 0) tg.t.alive = false;
                        any = true;
                    }
                }
            }
            if (any) sweep();
        }

        private static void RunDawnLightEnd(CombatCtx X)
        {
            for (int i = 0; i < 2; i++)
            {
                if (X.P[i].dawnLight.HasValue && X.a2LifeStart[i].HasValue)
                {
                    int lost = X.a2LifeStart[i].Value - X.P[i].life;
                    if (lost >= 2) AddDawnLight(X, i, lost / 2, "life" + i);
                }
            }
        }

        private static void RunUniqueCombatEnd(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P)
            {
                foreach (var u in LiveUnits(p))
                {
                    if (u.id == "TK-U-WOLF" && (u.keep.expireTurn ?? 0) <= X.turn)
                    {
                        u.t.alive = false;
                        any = true;
                    }
                }
                foreach (var sc in LiveUnits(p).Where(u => GetAbilities(u).uniqueKey == "scrap"))
                {
                    while (sc.keep.scrap >= 3)
                    {
                        sc.keep.scrap -= 3;
                        if (SpawnUnitAtFreeSlot(X, p, "TK-U-SCRAP", sc, new UnitKeepState(), "고철 골렘") == null) break;
                    }
                }
                foreach (var sd in LiveUnits(p).Where(u => GetAbilities(u).uniqueKey == "seed"))
                {
                    for (int s = 0; s < p.field.Length; s++)
                    {
                        var u = p.field[s];
                        if (u != null && u.t.alive && u.id == "TK-U-SAPLING" && u.keep.seedOwnerUid == sd.uid && u.keep.bornTurn < X.turn)
                        {
                            var tree = new BattleCardInstance { uid = X.NextTokenUid(), id = "TK-U-TREE", summonedTurn = X.turn };
                            ResetUnitTurn(tree, X.rules);
                            p.field[s] = tree;
                        }
                    }
                    SpawnUnitAtFreeSlot(X, p, "TK-U-SAPLING", sd, new UnitKeepState { seedOwnerUid = sd.uid, bornTurn = X.turn }, "씨앗");
                }
            }
            if (any) sweep();
        }

        private static bool HasElfBow(BattleCardInstance u)
        {
            if (u.keep.bow || EtherionDB.ElfBowUnits.Contains(u.id)) return true;
            return u.item?.Def?.item?["icon"]?.ToString() == "bow";
        }

        private static void Float(CombatCtx X, string targetKey, string text, string cls)
        {
            if (X.rec) X.curFloats.Add(new BattleFloatText { targetKey = targetKey, text = text, styleClass = cls });
        }

        private static void Log(CombatCtx X, string text, string cls)
        {
            if (X.rec) X.curLogs.Add((text, cls));
        }

        private static void PushStep(CombatCtx X, BattleStep step)
        {
            SyncCombatAuras(X);
            if (!X.rec) return;
            step.floats = new List<BattleFloatText>(X.curFloats);
            step.logs = new List<(string, string)>(X.curLogs);
            step.logs.AddRange(X.curDeaths);
            X.curFloats.Clear();
            X.curLogs.Clear();
            X.curDeaths.Clear();
            X.steps.Add(step);
        }

        private static void RemoveLast(List<string> list, string item)
        {
            int idx = list.LastIndexOf(item);
            if (idx >= 0) list.RemoveAt(idx);
        }

        public static void ShuffleList<T>(IList<T> list, ref Mulberry32 rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
