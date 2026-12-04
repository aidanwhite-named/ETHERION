using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Data;

namespace Etherion.Core.Battle
{
    /// <summary>
    /// JS mulberry32와 비트 단위로 호환되는 결정론적 시드 난수기.
    /// </summary>
    public struct Mulberry32
    {
        private uint _state;

        public Mulberry32(uint seed)
        {
            _state = seed;
        }

        public float NextFloat()
        {
            _state += 0x6D2B79F5u;
            uint t = _state;
            t = (t ^ (t >> 15)) * (1u | t);
            t = (t + ((t ^ (t >> 7)) * (61u | t))) ^ t;
            uint res = t ^ (t >> 14);
            return res / 4294967296f;
        }

        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            int idx = (int)(NextFloat() * maxExclusive);
            return idx >= maxExclusive ? maxExclusive - 1 : idx;
        }

        public bool Flip(float prob = 0.5f) => NextFloat() < prob;
    }

    [Serializable]
    public struct StatTriplet
    {
        public int a;
        public int d;
        public int h;

        public int Get(string st) => st == "a" ? a : st == "d" ? d : h;

        public void Set(string st, int val)
        {
            if (st == "a") a = val;
            else if (st == "d") d = val;
            else if (st == "h") h = val;
        }

        public void Add(string st, int delta) => Set(st, Get(st) + delta);
    }

    [Serializable]
    public struct PinBound
    {
        public bool active;
        public char mode; // 'L' 고정, 'U' 버팀, 'D' 눌림
        public int refVal;
        public int? lo;
        public int? hi;

        public static PinBound Create(char m, int v)
        {
            return new PinBound
            {
                active = true,
                mode = m,
                refVal = v,
                lo = (m == 'L' || m == 'U') ? v : null,
                hi = (m == 'L' || m == 'D') ? v : null
            };
        }

        public int Clamp(int val)
        {
            if (!active) return val;
            if (lo.HasValue && val < lo.Value) val = lo.Value;
            if (hi.HasValue && val > hi.Value) val = hi.Value;
            return val;
        }
    }

    [Serializable]
    public class RolledCoinPart
    {
        public string st; // "a" | "d" | "h"
        public int v;
        public int groupIndex;
        public bool? heads;
        public string src; // "u" | "i"

        public RolledCoinPart Clone() => new() { st = st, v = v, groupIndex = groupIndex, heads = heads, src = src };
    }

    [Serializable]
    public class CoinGroupResult
    {
        public int groupIndex;
        public bool heads;
        public List<(string st, int v)> parts = new();

        public bool IsTradeoff
        {
            get
            {
                bool pos = false, neg = false;
                foreach (var p in parts)
                {
                    if (p.v > 0) pos = true;
                    if (p.v < 0) neg = true;
                }
                return pos && neg;
            }
        }

        /// <summary>
        /// AGENTS.md 맞바꿈 코인 규칙:
        /// 공격 유닛은 공격(a) 몫의 부호, 방어 유닛은 방어·체력(d,h) 몫의 부호로 손해 면을 가린다.
        /// </summary>
        public bool IsNegativeCoinForRole(bool isAttacker)
        {
            int roleSum = 0;
            int totalSum = 0;
            foreach (var p in parts)
            {
                totalSum += p.v;
                bool match = isAttacker ? (p.st == "a") : (p.st != "a");
                if (match) roleSum += p.v;
            }
            int judge = (IsTradeoff && roleSum != 0) ? roleSum : totalSum;
            return judge < 0;
        }

        public bool IsBadOutcome(bool isAttacker)
        {
            return IsNegativeCoinForRole(isAttacker) ? heads : !heads;
        }
    }

    [Serializable]
    public class TimedStackEntry
    {
        public int n;
        public int turn;
        public int? byUid;

        public TimedStackEntry Clone() => new() { n = n, turn = turn, byUid = byUid };
    }

    [Serializable]
    public class UnitKeepState
    {
        public StatTriplet grow; // [전리품] · [포식] 영구 성장
        public int charge;       // [축전] 플라즈마
        public int mana;         // [마력 흡수]
        public int scrap;        // [고철 골렘]
        public int sang;         // [세이렌의 노래] 사용 횟수
        public bool brand;       // [계약의 낙인] 유지비 +1
        public bool bow;         // [궁사회 무기고] 활 부여
        public bool rooted;      // [다시 자라는 뿌리] 이미 부활함
        public bool hcImported;
        public int? emberTurn;
        public int? emberCastTurn;
        public int? soulTurn;
        public int? tideTurn;
        public int? judgeTurn;
        public int wingTurn = -1;
        public int wingUsed;
        public int eyeTurn = -1;
        public bool eyeHeads;
        public int? bornTurn;
        public string reviveCardId;
        public int? seedOwnerUid;
        public int? expireTurn;
        public int? fuseTurn;
        public int kegFaceBurn;
        public bool isTimebombKeg;
        public int shockTurn = -1;
        public int shockAmount;
        public int bloodTurn = -1;
        public List<(int a, string name)> bloodStored = new();
        public List<TimedStackEntry> burns = new();
        public List<TimedStackEntry> curseFear = new();
        public List<TimedStackEntry> cursePlague = new();

        public int ScorchSum => burns.Sum(b => b.n);

        public UnitKeepState Clone()
        {
            return new UnitKeepState
            {
                grow = grow,
                charge = charge,
                mana = mana,
                scrap = scrap,
                sang = sang,
                brand = brand,
                bow = bow,
                rooted = rooted,
                hcImported = hcImported,
                emberTurn = emberTurn,
                emberCastTurn = emberCastTurn,
                soulTurn = soulTurn,
                tideTurn = tideTurn,
                judgeTurn = judgeTurn,
                wingTurn = wingTurn,
                wingUsed = wingUsed,
                eyeTurn = eyeTurn,
                eyeHeads = eyeHeads,
                bornTurn = bornTurn,
                reviveCardId = reviveCardId,
                seedOwnerUid = seedOwnerUid,
                expireTurn = expireTurn,
                fuseTurn = fuseTurn,
                kegFaceBurn = kegFaceBurn,
                isTimebombKeg = isTimebombKeg,
                shockTurn = shockTurn,
                shockAmount = shockAmount,
                bloodTurn = bloodTurn,
                bloodStored = new List<(int a, string name)>(bloodStored),
                burns = burns.ConvertAll(x => x.Clone()),
                curseFear = curseFear.ConvertAll(x => x.Clone()),
                cursePlague = cursePlague.ConvertAll(x => x.Clone())
            };
        }
    }

    [Serializable]
    public class AbilitySheet
    {
        public bool shield;
        public int ward;
        public int thorns;
        public bool shred;
        public bool crit;
        public bool chain;
        public bool ranged;
        public bool magic;
        public int aura;
        public int arcane;
        public int heal;
        public int calm;
        public bool swell;
        public int tidal;
        public int ignite;
        public int farmor;
        public int shock;
        public bool conduct;
        public int regen;
        public bool bash;
        public bool taunt;
        public bool purify;
        public bool firm;
        public bool mesmer;
        public bool huntfire;
        public bool riposte;
        public bool overload;
        public bool devour;
        public bool drain;
        public bool flow;
        public bool judge;
        public bool sentry;
        public bool mark;
        public int snipe;
        public int throwDmg;
        public int amp;
        public bool rob;
        public bool leech;
        public bool veil;
        public int pact;
        public int bleed;
        public string uniqueKey;
    }

    [Serializable]
    public class UnitTurnState
    {
        public int a;
        public int d;
        public int h;
        public StatTriplet rb;
        public PinBound pinA;
        public PinBound pinD;
        public PinBound pinH;
        public int dmg;
        public bool alive = true;
        public bool shield;
        public bool shieldFromCoin;
        public int ward;
        public bool wardUsed;
        public int thorns;
        public bool taunt;
        public bool curseImmune; // t.lock (저주 면역)
        public bool rest;
        public bool thrown;
        public bool endure;
        public bool pierce;
        public bool noCoin;
        public bool fate;
        public bool jam;
        public bool zap;
        public bool marked;
        public bool noBleed;
        public bool regenHold;
        public bool stolen;
        public string mindControlTag;
        public string lookCardId;
        public int calmTemp;
        public int overloadCount;
        public int sap;
        public int bleed;
        public int? bleedByUid;
        public bool bledOut;
        public int? killerUid;
        public bool killedByCounter;
        public string killVia;
        public int? soulToPlayer;
        public int? sacToPlayer;
        public bool rootNow;
        public bool bombAt;
        public bool uDone;
        public bool martyrDone;
        public bool bloodGone;
        public int cursedFearThisTurn;
        public bool cursedPlagueThisTurn;
        public StatTriplet coinApplied;
        public List<RolledCoinPart> coins = new();
        public HashSet<string> disabledAbils = new();
        public Dictionary<string, int> grantedNum = new();
        public HashSet<string> grantedBool = new();
        public Dictionary<string, int> auraBonus = new();
        public List<int> sacOfferIds = new();
        public List<(int ownerUid, string name, int? atkSnap)> bloodTokens = new();

        public int HpLeft => h - dmg;

        public PinBound GetPin(string st) => st == "a" ? pinA : st == "d" ? pinD : pinH;

        public void SetPin(string st, PinBound b)
        {
            if (st == "a") pinA = b;
            else if (st == "d") pinD = b;
            else if (st == "h") pinH = b;
        }

        public void ApplyPins()
        {
            a = pinA.Clamp(a);
            d = pinD.Clamp(d);
            h = pinH.Clamp(h);
        }

        public UnitTurnState Clone()
        {
            return new UnitTurnState
            {
                a = a, d = d, h = h, rb = rb,
                pinA = pinA, pinD = pinD, pinH = pinH,
                dmg = dmg, alive = alive,
                shield = shield, shieldFromCoin = shieldFromCoin,
                ward = ward, wardUsed = wardUsed,
                thorns = thorns, taunt = taunt,
                curseImmune = curseImmune, rest = rest,
                thrown = thrown, endure = endure, pierce = pierce,
                noCoin = noCoin, fate = fate, jam = jam, zap = zap,
                marked = marked, noBleed = noBleed, regenHold = regenHold,
                stolen = stolen, mindControlTag = mindControlTag,
                lookCardId = lookCardId, calmTemp = calmTemp,
                overloadCount = overloadCount, sap = sap,
                bleed = bleed, bleedByUid = bleedByUid, bledOut = bledOut,
                killerUid = killerUid, killedByCounter = killedByCounter, killVia = killVia,
                soulToPlayer = soulToPlayer, sacToPlayer = sacToPlayer,
                rootNow = rootNow, bombAt = bombAt, uDone = uDone,
                martyrDone = martyrDone, bloodGone = bloodGone,
                cursedFearThisTurn = cursedFearThisTurn, cursedPlagueThisTurn = cursedPlagueThisTurn,
                coinApplied = coinApplied,
                coins = coins.ConvertAll(c => c.Clone()),
                disabledAbils = new HashSet<string>(disabledAbils),
                grantedNum = new Dictionary<string, int>(grantedNum),
                grantedBool = new HashSet<string>(grantedBool),
                auraBonus = new Dictionary<string, int>(auraBonus),
                sacOfferIds = new List<int>(sacOfferIds),
                bloodTokens = new List<(int, string, int?)>(bloodTokens)
            };
        }
    }

    [Serializable]
    public class BattleCardInstance
    {
        public int uid;
        public string id;
        public BattleCardInstance item;
        public int summonedTurn;
        public bool tokTemp;
        public bool phantom;
        public int? fromOwner;
        public StatTriplet permMod; // 핸드 스탯 변화
        public int handFear;
        public int handPlague;
        public UnitTurnState t;
        public UnitKeepState keep = new();

        public CardDef Def => EtherionDB.Get(t != null && !string.IsNullOrEmpty(t.lookCardId) ? t.lookCardId : id);
        public CardDef PrintedDef => EtherionDB.Get(id);

        public BattleCardInstance Clone()
        {
            return new BattleCardInstance
            {
                uid = uid,
                id = id,
                item = item?.Clone(),
                summonedTurn = summonedTurn,
                tokTemp = tokTemp,
                phantom = phantom,
                fromOwner = fromOwner,
                permMod = permMod,
                handFear = handFear,
                handPlague = handPlague,
                t = t?.Clone(),
                keep = keep?.Clone() ?? new UnitKeepState()
            };
        }
    }

    [Serializable]
    public class PlayerBattleState
    {
        public int idx;
        public string name;
        public string group;
        public bool isAI;
        public string aiDifficulty = "normal"; // "normal" | "hard"
        public int life;
        public int crystals;
        public int crysBank = 1;
        public int madeThisTurn;
        public int spent;
        public bool shuffled;
        public bool committed;
        public int reload;
        public int reloadNow;
        public int upkeepNow;
        public int bonus;
        public int bonusNow;
        public int? dawnLight; // A2 천족만 0으로 시작, 최대 37

        public List<string> deck = new();
        public List<BattleCardInstance> hand = new();
        public BattleCardInstance[] field = new BattleCardInstance[5];
        public List<string> burn = new();
        public List<string> fell = new();
        public List<string> pendingHandReturn = new();

        public int AvailableEther => Math.Max(0, EtherionDB.Rules.essence + crystals + bonusNow - reloadNow - upkeepNow - spent);
        public int CrystalsRemainingThisTurn => Math.Max(0, crysBank - madeThisTurn);

        public PlayerBattleState CloneForSim(bool hideFaceDownSpells)
        {
            var copy = new PlayerBattleState
            {
                idx = idx,
                name = name,
                group = group,
                isAI = isAI,
                aiDifficulty = aiDifficulty,
                life = life,
                crystals = crystals,
                crysBank = crysBank,
                madeThisTurn = madeThisTurn,
                spent = spent,
                shuffled = shuffled,
                committed = committed,
                reload = reload,
                reloadNow = reloadNow,
                upkeepNow = upkeepNow,
                bonus = bonus,
                bonusNow = bonusNow,
                dawnLight = dawnLight,
                burn = new List<string>(burn),
                fell = new List<string>(fell)
            };
            for (int i = 0; i < field.Length; i++)
            {
                var it = field[i];
                if (it == null) continue;
                if (hideFaceDownSpells && it.Def != null && it.Def.IsFieldSpell) continue;
                copy.field[i] = it.Clone();
            }
            return copy;
        }
    }

    [Serializable]
    public class BattleFloatText
    {
        public string targetKey; // 유닛 uid 문자열 또는 "life0", "life1", "crys0", "crys1"
        public string text;
        public string styleClass; // "dmg", "dmg big", "heal", "buff", "debuff", "shield", "shield block", "miss", "aura", "cpop up", "cpop down"
    }

    [Serializable]
    public class CoinClashRecord
    {
        public int clashNumber;
        public int attackerUid;
        public int defenderUid;
        public int attackerPlayerIdx;
        public int defenderPlayerIdx;
        public bool defenderKept;
        public List<CoinGroupResult> attackerGroups = new();
        public List<CoinGroupResult> defenderGroups = new();
    }

    [Serializable]
    public class BattleStep
    {
        public int? actUid;
        public string tgtKey;
        public int? counterUid;
        public int? revealSpellUid;
        public string castSpellId;
        public int? conjureUid;
        public int? fromPyreIdx;
        public List<int> shatterUids = new();
        public bool isHit;
        public bool isSnipe;
        public bool isCrit;
        public bool isDirectLife;
        public int? chainUid;
        public int? pierceUid;
        public int? swellPushUid;
        public CoinClashRecord coinClash;
        public int durationMs = 450;
        public List<BattleFloatText> floats = new();
        public List<(string text, string cls)> logs = new();
    }

    [Serializable]
    public class CombatRulesModifier
    {
        public int defAll;
        public int hpAll;
        public int coinMul = 1;
    }

    public enum MatchPhase
    {
        Mulligan,
        PrepAttack,
        PrepDefense,
        Combat,
        GameOver
    }

    [Serializable]
    public class BattleMatch
    {
        public uint masterSeed;
        public Mulberry32 rng;
        public int nextUid = 1;
        public int turn = 1;
        public int round = 1;
        public int attackerIdx;
        public int prepPlayerIdx;
        public MatchPhase phase = MatchPhase.Mulligan;
        public int? winnerIdx; // null 진행중, 0, 1
        public string endReason = "";
        public bool isPilgrimage;
        public float econRate = 0.005f;
        public CombatRulesModifier combatRules = new();
        public PlayerBattleState[] players = new PlayerBattleState[2];
        public List<(int ownerIdx, string cardId, string how)> brokenCards = new();
        public int playerKillCount;
    }
}
