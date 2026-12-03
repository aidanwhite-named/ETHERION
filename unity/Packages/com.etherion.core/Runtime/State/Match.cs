using System;
using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.State
{
    // 판 하나(JS 전역 G의 판 부분 + 전역 UID · 데이터 · 난수). game.js startMatch 846-852.
    // 화면 · 연출 칸(log · sel · fx · viewer · speed · econ …)은 옮기지 않는다.
    // canon(WriteCanon)은 정답 묶음의 state와 같은 다섯 열쇠 { turn, attacker, phase, uid, players }만 쓴다
    // (기록기 record.js __st — reg은 뺀다).
    public sealed class Match : ICanon
    {
        public GameData D;                  // 읽기 전용 데이터(JS 전역 CARDS · RULES …)
        public Func<double> rand;           // 판 난수(cfg.rand 또는 mulberry32(cfg.seed))
        public string mode;
        public int turn, attacker;
        public string phase;
        public int uid;                     // JS 전역 UID(마지막으로 준 카드 uid)
        // uid → 카드(mkInst가 넣는다). JS 객체의 정수 열쇠는 for…in이 오름차순으로 돈다 — 돌 때는 열쇠 차례를 정렬해서 쓴다
        public OrderedMap<int, CardInst> reg;
        public Player[] players;
        public MatchRules rules;            // G.rules = cfg.rules || {}
        public MatchCfg cfg;
        public List<VlogEntry> vlog;        // 검산 기록(cfg.verify · keepLog일 때만, 아니면 null)
        public List<string> broken;         // 부서진 카드 id(서버 검산이 센다)
        public int[] kills;                 // 쓰러뜨린 상대 유닛 수 [0번, 1번]
        public OrderedMap<int, string> leave;   // uid → 떠난 곳("deck0" · "burn1" · "uid:7" …). 정수 열쇠 — reg과 같은 주의
        public int? winner;                 // 판이 끝나기 전 null
        public string reason;

        // JS GRand(): 판 결과를 바꾸는 난수는 모두 이것만 쓴다
        public double GRand() { return rand(); }

        // JSON 글자 그대로의 복사본이다 — 바로 둘 수 있는 판이 아니다(rand가 null이고 JS에서 JSON을 거치면 사라지는 것은 사라진다).
        //   AI 모의 · 전투 모의는 JS가 Player · CardInst · UnitTurn을 복사하는 자리에서 그것들만 복사한다(Match.Clone이 아니다).
        // JSON.parse(JSON.stringify(G))와 같게: reg의 카드도 players와 따로 복사된다(같은 객체를 가리키던 것이 갈라짐).
        // 함수(rand)는 JSON에서 빠지므로 복사본의 rand는 null. 데이터 D는 JSON 밖의 읽기 전용 값이라 함께 쓴다.
        public Match Clone()
        {
            var c = (Match)MemberwiseClone();
            c.rand = null;
            c.reg = JsonCopy.Map(reg, x => x == null ? null : x.Clone());
            if (players != null)
            {
                c.players = new Player[players.Length];
                for (int i = 0; i < players.Length; i++) c.players[i] = players[i] == null ? null : players[i].Clone();
            }
            c.rules = rules == null ? null : rules.Clone();
            c.cfg = cfg == null ? null : cfg.Clone();
            c.vlog = JsonCopy.List(vlog, x => x.Clone());
            c.broken = JsonCopy.Strs(broken);
            c.kills = kills == null ? null : (int[])kills.Clone();
            c.leave = JsonCopy.Map(leave, x => x);
            return c;
        }

        // 살아 있는 복제(Unity MatchDriver.Snapshot): 바로 이어 둘 수 있는 판. Clone(JSON 뜻)과 달리 같은 카드 객체를 가리키던 곳
        //   (reg · 핸드 · 전장)이 복제본에서도 하나의 복제 카드를 가리킨다. rand는 부른 쪽이 준 것(복제한 난수 상태), cfg는 깊은 복사.
        public Match CloneLive(Func<double> newRand)
        {
            var map = new Dictionary<CardInst, CardInst>(RefEq.Instance);
            Func<CardInst, CardInst> one = x =>
            {
                CardInst y;
                if (!map.TryGetValue(x, out y)) { y = x.Clone(); map[x] = y; }
                return y;
            };
            var c = (Match)MemberwiseClone();
            c.rand = newRand;
            c.reg = JsonCopy.Map(reg, x => x == null ? null : one(x));
            if (players != null)
            {
                c.players = new Player[players.Length];
                for (int i = 0; i < players.Length; i++) c.players[i] = players[i] == null ? null : players[i].CloneMapped(one);
            }
            c.rules = rules == null ? null : rules.Clone();
            c.cfg = cfg == null ? null : cfg.Clone();
            c.vlog = JsonCopy.List(vlog, x => x.Clone());
            c.broken = JsonCopy.Strs(broken);
            c.kills = kills == null ? null : (int[])kills.Clone();
            c.leave = JsonCopy.Map(leave, x => x);
            return c;
        }

        sealed class RefEq : IEqualityComparer<CardInst>
        {
            public static readonly RefEq Instance = new RefEq();
            public bool Equals(CardInst a, CardInst b) { return ReferenceEquals(a, b); }
            public int GetHashCode(CardInst o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("attacker", attacker); w.Prop("phase", phase); w.Prop("players", players); w.Prop("turn", turn); w.Prop("uid", uid);
            w.EndObject();
        }

        // 정답 묶음의 state { turn, attacker, phase, uid, players } → 판. 나머지 칸은 startMatch의 처음 값,
        // reg은 state에 없으므로 핸드 · 전장의 카드로 다시 세운다(uid 오름차순 — 떠난 카드는 없다).
        internal static Match ReadState(JToken t, At at, GameData d)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "turn", "attacker", "phase", "uid", "players");
            var m = new Match
            {
                D = d, rules = new MatchRules(), broken = new List<string>(), kills = new int[] { 0, 0 },
                leave = new OrderedMap<int, string>(), reason = "", reg = new OrderedMap<int, CardInst>(),
            };
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "turn": m.turn = R.Int(v, x); break;
                    case "attacker": m.attacker = R.Int(v, x); break;
                    case "phase": m.phase = R.Str(v, x); break;
                    case "uid": m.uid = R.Int(v, x); break;
                    case "players": m.players = R.List(v, x, Player.Read).ToArray(); break;
                    default: throw at.Unknown(k);
                }
            }
            var all = new List<CardInst>();
            foreach (var p in m.players)
            {
                if (p.hand != null) foreach (var it in p.hand) all.Add(it);
                if (p.field != null) foreach (var it in p.field) if (it != null) all.Add(it);
            }
            JsSort.Stable(all, (a, b) => a.uid.CompareTo(b.uid));
            foreach (var it in all)
            {
                if (m.reg.ContainsKey(it.uid)) throw at.Fail("card uid " + it.uid + " appears twice in hand/field");
                m.reg[it.uid] = it;
            }
            return m;
        }
    }

    // 판 규칙(원정의 용 · 오블리온 — expedition.js DRAGONS[].rule · VOID_SEAT.rule). 엔진은 CRULES로 본다(setCombatRules).
    public sealed class MatchRules : ICanon
    {
        public int? defAll, hpAll, coinMul, lifeTide, handSize;
        public bool? noHeal, freeItem, noSpell;
        public string name, text;

        public MatchRules Clone() { return (MatchRules)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("coinMul", coinMul); w.Prop("defAll", defAll); w.Prop("freeItem", freeItem); w.Prop("handSize", handSize); w.Prop("hpAll", hpAll);
            w.Prop("lifeTide", lifeTide); w.Prop("name", name); w.Prop("noHeal", noHeal); w.Prop("noSpell", noSpell); w.Prop("text", text);
            w.EndObject();
        }
    }

    // startMatch(cfg)의 cfg 가운데 규칙이 읽는 것. 정답 기록기의 판 cfg = { mode: "ai", speed: 0, headless: true, seed, verify, replay: [], replayAll: [], p0, p1 }.
    // (Task 13 MatchFlow.Start가 이것을 받는다 — 화면 칸 onExit · me · srv · resume · rand 함수는 옮기지 않는다)
    public sealed class MatchCfg : ICanon
    {
        public string mode;
        public double? speed;
        public bool? headless, verify, keepLog, vlogAI;
        public long? seed;                  // 판 시드(32비트 부호 없는 정수까지)
        public List<VlogEntry> replay, replayAll;
        public SideCfg p0, p1;
        public MatchRules rules;

        public MatchCfg Clone()
        {
            var c = (MatchCfg)MemberwiseClone();
            c.speed = JsonCopy.Num(speed, "cfg.speed");
            c.replay = JsonCopy.List(replay, x => x.Clone());
            c.replayAll = JsonCopy.List(replayAll, x => x.Clone());
            c.p0 = p0 == null ? null : p0.Clone();
            c.p1 = p1 == null ? null : p1.Clone();
            c.rules = rules == null ? null : rules.Clone();
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("headless", headless); w.Prop("keepLog", keepLog); w.Prop("mode", mode); w.Prop("p0", p0); w.Prop("p1", p1);
            w.Prop("replay", replay); w.Prop("replayAll", replayAll); w.Prop("rules", rules); w.Prop("seed", seed); w.Prop("speed", speed);
            w.Prop("verify", verify); w.Prop("vlogAI", vlogAI);
            w.EndObject();
        }
    }

    // 한쪽 플레이어 설정 cfg.p0 · cfg.p1 (정답 묶음 matches의 p0 · p1 — 거기서는 cards가 [[id, n], …] 쌍 목록)
    public sealed class SideCfg : ICanon
    {
        public string name, group;
        public OrderedMap<string, int> cards;   // 카드 id → 장수. 덱은 이 차례로 쌓는다(mkPlayer for…in)
        public bool? isAI;
        public JsNullable<string> ai;

        public SideCfg Clone()
        {
            var c = (SideCfg)MemberwiseClone();
            c.cards = JsonCopy.IntMap(cards);
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject(); w.Prop("ai", ai); w.Prop("cards", cards); w.Prop("group", group); w.Prop("isAI", isAI); w.Prop("name", name); w.EndObject();
        }
    }

    // G.vlog · cfg.replay 의 한 줄: { t: "act", fn, a } · { t: "mull", u } · { t: "ready" } · { t: "coin", turn, n, p, uid, idx }
    public sealed class VlogEntry : ICanon
    {
        public string t, fn;
        public List<object> a;              // 행동 인자(JS 그대로 — 정수 · null · 정수 목록)
        public List<int> u;
        public int? turn, n, p, uid, idx;

        public VlogEntry Clone()
        {
            var c = (VlogEntry)MemberwiseClone();
            c.a = a == null ? null : (List<object>)JsonCopy.Boxed(a);
            c.u = JsonCopy.Ints(u);
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("a", a); w.Prop("fn", fn); w.Prop("idx", idx); w.Prop("n", n); w.Prop("p", p); w.Prop("t", t); w.Prop("turn", turn);
            w.Prop("u", u); w.Prop("uid", uid);
            w.EndObject();
        }
    }
}
