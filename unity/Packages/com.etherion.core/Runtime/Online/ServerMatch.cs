using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.Rng;
using Etherion.Core.State;

namespace Etherion.Core.Online
{
    // server/matchwork.js 1–137 (기준 커밋 b7deed93)의 규칙 부분 — 서버가 주인인 온라인 판 하나.
    //   판 열쇠(key)로 만든 HMAC 난수 · 두 덱 · 지금까지 둔 수(log)로 판을 처음부터 다시 두고(run), 수가 규칙에 맞는지 보고(bad),
    //   기록이 끝난 자리(누군가의 결정을 기다리는 곳 — wait)에서 멈춰 두 사람에게 보일 것(views)을 만든다.
    //   vm 안에 덧붙이는 EXTRA(23–99)의 replayMull · replayPrep · runCombat 감싸개 · mCoin* · mEye · mView · mCombat이 이 클래스의 메서드이고,
    //   그 밖의 판 규칙은 game.js를 옮긴 MatchFlow(Task 13)를 그대로 부른다. JS 문맥의 전역(G · UID · RNG · CRULES)은 이 인스턴스의 판(Match)에만 있다
    //   (JS 일꾼은 문맥 하나를 판마다 돌려 써서 판을 하나씩만 둔다 — 139 chain. C#은 판끼리 나누는 것이 없어 함께 둬도 된다).
    //   mLog(75 — G.log, 두 사람에게 보내는 판 기록 글)는 MatchFlow가 IMatchLog로 넘기는 줄을 모은 Log(서버 계획 Task 16).
    //   옮기지 않는 것: 일꾼 프로세스 · 메시지(138–143),
    //   ctx.seed(1)(115 — vm의 Math.random 씨앗: 이 길에서 Math.random을 쓰는 곳이 없다), 판 난수 stream(103–106 — Rng.HmacStream, Task 4).
    public sealed class ServerMatch
    {
        // run()이 돌려주는 out의 칸(머리 주석 10–11)
        public int? Bad { get; private set; }               // out.bad: 둘 수 없는 수의 줄 번호(또는 try)
        public string Why { get; private set; }             // out.why: try의 수를 두다 규칙 안에서 던진 까닭(120자까지)
        public string Error { get; private set; }           // out.error: try 없이 규칙 안에서 던진 까닭(200자까지)
        public string Wait { get; private set; }            // out.wait: "mull" | "prep" | "combat" | "over" — bad · error면 null
        public int? P { get; private set; }                 // out.p: 준비를 기다리는 사람(prep만, 아니면 null)
        public ServerCombat Combat { get; private set; }    // out.combat: 전투를 기다릴 때(mCombat)
        public MatchResult Result { get; private set; }     // out.result: 판이 끝났을 때
        public List<(string text, string cls)> Log { get; private set; }   // out.log: 판 기록 글 G.log(views와 같이 — bad · error면 null)

        Match m;               // G
        List<Line> L;          // G.cfg.replay — 아직 두지 않은 수(앞에서부터 먹는다)
        ServerView[] views;    // out.views

        // 111 log의 줄 하나 + 줄 번호 i
        readonly struct Line
        {
            public readonly int i;
            public readonly ServerMove e;
            public Line(int i, ServerMove e) { this.i = i; this.e = e; }
        }

        // JS가 던지는 { pause, p } · { bad } (규칙 안의 다른 오류와 가른다)
        sealed class Thrown : Exception
        {
            public readonly string pause;
            public readonly int? p, bad;
            Thrown(string pause, int? p, int? bad) : base(pause != null ? "pause " + pause : "bad " + bad) { this.pause = pause; this.p = p; this.bad = bad; }
            public static Thrown Pause(string pause, int? p) { return new Thrown(pause, p, null); }
            public static Thrown Bad(int i) { return new Thrown(null, null, i); }
        }

        // i번 사람에게 보일 판(out.views[i]). 수를 받지 않았으면(bad · error) null — JS out에 views가 없다
        public ServerView ViewFor(int who)
        {
            if (who != 0 && who != 1) throw new ArgumentOutOfRangeException(nameof(who), who, "out.views holds player 0 and 1 only");
            return views == null ? null : views[who];
        }

        // 25–32 replayMull(p): 기록의 맨 앞이 이 사람의 멀리건이어야 한다. 기록이 끝났으면 멈춘다(멀리건을 기다림) —
        //   t "mull" · p가 이 사람 · u가 배열이 아니면 bad. 핸드에 있는 uid만 바꾼다(없으면 바꾸지 않는다)
        void ReplayMull(Player p)
        {
            if (L.Count == 0) throw Thrown.Pause("mull", null);
            var x = L[0]; var e = x.e;
            if (e.t != "mull" || e.p != p.idx || e.u == null) throw Thrown.Bad(x.i);
            L.RemoveAt(0);
            var u = e.u.FindAll(uid => p.hand.Exists(it => it.uid == uid));
            if (u.Count > 0) MatchFlow.Mulligan(m, p, u);
        }

        // 33–49 replayPrep(p): 이 사람의 준비 수를 준비 완료까지. 기록이 끝났으면 멈춘다(이 사람의 준비를 기다림).
        //   38 차례인 사람의 줄이 아니면(다른 사람의 수 · p 없는 cdone) bad — !e는 없다(111이 null 줄도 { i }로 만든다)
        //   40 act가 아니거나 a가 배열이 아니면 bad · 41–44 핸드 순서(order)는 핸드의 순열이어야 한다 · 46–47 REPLAY_ACTS의 본디 행동이 false면 bad
        void ReplayPrep(Player p)
        {
            for (;;)
            {
                if (L.Count == 0) throw Thrown.Pause("prep", p.idx);
                var x = L[0]; L.RemoveAt(0); var e = x.e;
                if (e.p != p.idx) throw Thrown.Bad(x.i);
                if (e.t == "ready") return;
                if (e.t != "act" || e.a == null) throw Thrown.Bad(x.i);
                if (e.fn == "order")
                {
                    // 42 by = Map(uid → 카드) · nh = (a[0]이 배열이면 a[0], 아니면 []).map(u => by.get(u)).filter(Boolean)
                    var by = new Dictionary<int, CardInst>();
                    foreach (var it in p.hand) by[it.uid] = it;
                    var nh = new List<CardInst>();
                    var arr = e.a.Count > 0 ? e.a[0] as IList : null;
                    if (arr != null) foreach (var u in arr) { int k; CardInst it; if (MatchFlow.IntOf(u, out k) && by.TryGetValue(k, out it)) nh.Add(it); }   // by.get(u): 수이고 정수 uid일 때만
                    // 43 장수가 다르거나 같은 카드가 두 번(new Set(nh).size — 카드 객체로)
                    if (nh.Count != p.hand.Count || new HashSet<CardInst>(nh).Count != nh.Count) throw Thrown.Bad(x.i);
                    p.hand = nh;
                    continue;
                }
                if (!MatchFlow.ReplayAct(m, p, e.fn, e.a)) throw Thrown.Bad(x.i);
            }
        }

        // 50–56 runCombat 감싸개: 기록에 이 전투를 마친 표시(cdone)가 없으면 멈춘다(전투를 기다림). 있으면 거기까지 지우고 본디 runCombat —
        //   이 전투의 코인 다시 던지기는 cfg.replayAll에서 replayCoins가 읽는다(MatchFlow.RunCombat의 기록 다시 두기 길).
        //   54 splice(0, k + 1)는 코인만이 아니라 cdone 앞의 모든 수(준비를 마친 뒤 보낸 act 등)를 보지 않고 버린다(QUIRKS)
        void RunCombat()
        {
            int k = L.FindIndex(x => x.e.t == "cdone");
            if (k < 0) throw Thrown.Pause("combat", null);
            L.RemoveRange(0, k + 1);
            MatchFlow.RunCombat(m, null, null);
        }

        // 58 mCoinSwap(o): 한 동전에 + · −가 함께(맞바꿈 코인) — game.js 1672 coinSwap과 글이 같다
        public static bool MCoinSwap(CoinGroup o) { return MatchFlow.CoinSwap(o); }

        // 59 mCoinNeg(o, who): − 동전인가 — game.js 1673 coinNeg와 글이 같다
        public static bool MCoinNeg(CoinGroup o, string who) { return MatchFlow.CoinNeg(o, who); }

        // 60 mCoinBad(o, who): 손해인 면(+ 동전은 뒷면, − 동전은 앞면) — game.js 1674 coinBad와 글이 같다
        public static bool MCoinBad(CoinGroup o, string who) { return MatchFlow.CoinBad(o, who); }

        // 61 mEye(vi): [폭풍의 눈] — 내 전장에 이 유닛이 있으면 상대 뒷면 마법이 보인다(game.js 2273 eyeOpen과 같다)
        public static bool MEye(Match g, int vi) { return MatchFlow.EyeOpen(g, vi); }

        // 63–74 mView(i): i번 사람에게 보일 판(cp = JSON 깊은 복사). 상대 손패는 uid만 · 두 덱은 장수만(deckN) ·
        //   상대가 뒷면으로 놓은 마법은 전투가 시작될 때까지 자리만 { uid, hid: 1 }(내 전장에 [폭풍의 눈]이 있으면 보인다 — spellHidden과 같은 규칙) ·
        //   ether는 그 사람의 에테르. 소각장 · 결정 · 전장의 유닛 · 생명은 원래 공개다
        public static ServerView MView(Match g, int i)
        {
            bool eye = MEye(g, i);
            var players = new List<ServerPlayerView>(g.players.Length);
            foreach (var p in g.players)
            {
                var o = p.Clone();
                var v = new ServerPlayerView { deckN = p.deck.Count, ether = MatchFlow.Ether(g, p) };
                v.hand = new List<ICanon>(p.hand.Count);
                for (int k = 0; k < p.hand.Count; k++) v.hand.Add(p.idx != i ? new HiddenCard { uid = p.hand[k].uid } : (ICanon)o.hand[k]);
                v.field = new List<ICanon>(p.field.Count);
                for (int k = 0; k < p.field.Count; k++)
                {
                    var it = p.field[k];
                    v.field.Add(it == null ? null : Engine.IsSpell(g.D, it) && p.idx != i && g.phase != "combat" && !eye ? new HiddenCard { uid = it.uid, hid = 1 } : (ICanon)o.field[k]);
                }
                o.deck = null; o.hand = null; o.field = null;   // delete o.deck — hand · field는 v의 칸이 쓴다
                v.o = o;
                players.Add(v);
            }
            return new ServerView
            {
                turn = g.turn, phase = g.phase, attacker = g.attacker, winner = g.winner, reason = g.reason, uid = g.uid,
                rules = (g.rules ?? new MatchRules()).Clone(), kills = g.kills == null ? null : (int[])g.kills.Clone(), leave = JsonCopy.Map(g.leave ?? new OrderedMap<int, string>(), x => x),
                players = players,
            };
        }

        // 75 mLog(): JSON.stringify(G.log) — 판을 다시 두는 동안 MatchLogList에 모은 줄(Replay가 out.log로)

        // 77–97 mCombat(): 전투를 기다리는 자리 — 전투 시작 그림(start) · 전투 시드 · 지금까지 받은 코인 다시 던지기(하나씩 규칙을 보고, 결과는 서버가 정한다).
        //   전투는 공개된 전장만으로 계산된다(cloneForCombat에 손패 · 덱이 없다) — 기기는 start · seed · over로 같은 전투를 그린다.
        //   시드는 본디 runCombat(446–)의 첫 GRand와 같은 자리에서 뽑아 다음 replay의 진짜 전투와 같다. 받은 코인마다 실제 판의 spent += 1(views에 보인다).
        //   코인 판정: 이 전투에 그 맞붙음(n)이 있고 · 그 유닛이 그 주인의 공격(a) 또는 방어(d) 유닛이고 · 이번 턴이고 · 맞붙음 차례가 앞으로만(maxN) ·
        //   정해진 방어 코인이 아니고 · 같은 맞붙음의 같은 유닛은 한 번 · 그 동전이 있고 · 주인이 있고 에테르 1 이상 · 확률이 0과 1 사이 · 손해인 면
        ServerCombat MCombat()
        {
            var g = m;
            long seed = JsMath.ToUint32(g.GRand() * 4294967296.0);
            var over = new OrderedMap<string, bool>();
            var start = new Player[g.players.Length];
            for (int k = 0; k < start.Length; k++) start[k] = MatchFlow.CloneForCombat(g.players[k]);
            var crules = Engine.SetCombatRules(g.rules);   // JS 전역 CRULES — startMatch(853)가 한 번 정하고 run마다 같다
            Func<(List<Step> rec, CombatCtx X)> run = () =>
            {
                var rec0 = new List<Step>();
                var P = new Player[start.Length];
                for (int k = 0; k < P.Length; k++) P[k] = MatchFlow.CloneForCombat(start[k]);
                var X0 = Engine.Ctx(g.D, P, g.attacker, g.turn, rec0, new CtxOpts { seed = seed, over = over, rules = g.rules, crules = crules, gameRand = g.GRand });
                Engine.RunCombatCore(X0);
                Engine.ResetRng(X0);   // resetRng(): C#의 RNG는 이 X0에만 있다
                return (rec0, X0);
            };
            var (rec, X) = run();
            int maxN = -1;
            var done = new HashSet<string>(StringComparer.Ordinal);
            var coins = new List<ServerCoin>();
            foreach (var x in L)
            {
                var e = x.e;
                if (e.t != "coin") continue;
                bool ok = false; bool? heads = null;
                var st = rec.Find(z => z.fx.coin != null && z.fx.coin.n == e.n); var c = st != null ? st.fx.coin : null;
                string who = c == null ? null : e.uid == c.a && e.p == c.pa ? "a" : e.uid == c.d && e.p == c.pd ? "d" : null;
                if (who != null && e.turn == g.turn && e.n >= maxN && !(who == "d" && c.keptD) && !done.Contains(e.n + ":" + e.uid))
                {
                    var gr = Engine.CoinGroups(X, who == "a" ? c.coinsA : c.coinsD).Find(o => o.g == e.idx); var P = Pl(g, e.p.Value);
                    if (gr != null && P != null && MatchFlow.Ether(g, P) >= 1 && gr.p > 0 && gr.p < 1 && MCoinBad(gr, who))
                    {
                        done.Add(e.n + ":" + e.uid); maxN = e.n.Value;
                        heads = MatchFlow.ReflipRand(g, e.n.Value, e.uid.Value, e.idx.Value) < gr.p; over[e.n + ":" + e.uid + ":" + e.idx] = heads.Value; P.spent = P.spent.Value + 1;   // 판의 플레이어는 mkPlayer가 spent: 0으로 만든다
                        (rec, X) = run(); ok = true;
                    }
                }
                coins.Add(new ServerCoin { i = x.i, ok = ok, heads = heads });
            }
            return new ServerCombat
            {
                seed = seed, start = start, over = over, coins = coins, attacker = g.attacker, turn = g.turn, rules = g.rules ?? new MatchRules(),
                end = rec.Count > 0 ? rec[rec.Count - 1].snap : null,
            };
        }

        // 103–106 stream(key): 판 난수(HMAC-SHA256(key, "r" + i)의 4바이트씩) — Rng.HmacStream(Task 4)을 쓴다

        // G.players[i] — 없으면 undefined(null)
        static Player Pl(Match g, int i) { return i >= 0 && i < g.players.Length ? g.players[i] : null; }

        // 112 side(d): { name: String(d.name), group, cards, isAI: false } — 두 사람 모두 사람(컴퓨터 설정 ai는 받지 않는다). name이 없으면 String(undefined)
        static SideCfg Side(SideCfg d) { return new SideCfg { name = d.name ?? "undefined", group = d.group, cards = d.cards, isAI = false }; }

        // 116 seed: HMAC-SHA256(key, "reflip")의 앞 4바이트(큰 쪽 먼저 — readUInt32BE(0)). 코인 다시 던지기 값(reflipRand)의 판 시드
        internal static long ReflipSeed(byte[] key)
        {
            using (var h = new HMACSHA256(key))
            {
                var d = h.ComputeHash(Encoding.ASCII.GetBytes("reflip"));
                return ((long)d[0] << 24) | ((long)d[1] << 16) | ((long)d[2] << 8) | d[3];
            }
        }

        // game.js 951–999 loop(g)의 헤드리스 길(116 playHeadless — mode "ai" · speed 0 · headless). 두 사람 모두 사람이고 cfg.replay가 있어
        //   멀리건 · 준비 · 전투가 matchwork.js가 덮어쓴 replayMull · replayPrep · runCombat으로 간다(Headless.Play와 같은 차례)
        void Loop()
        {
            foreach (var p in m.players) ReplayMull(p);
            while (m.phase != "over")
            {
                if (m.phase == "atkPrep" || m.phase == "defPrep")
                {
                    var p = m.players[MatchFlow.PrepIdx(m)];
                    ReplayPrep(p);
                    if (m.phase == "over") break;
                    MatchFlow.Ready(m, p);   // 984–986 settleUpkeep · 다음 단계
                }
                else if (m.phase == "combat") RunCombat();
                else break;
            }
        }

        // 108–137 run(job): 판을 처음부터 기록대로 다시 두고 멈춘 자리의 out — try 없이(새로 넣어 본 수가 없다)
        public static ServerMatch Replay(GameData D, byte[] key, SideCfg p0, SideCfg p1, IReadOnlyList<ServerMove> log) { return Replay(D, key, p0, p1, log, null); }

        // try: 새로 넣어 본 수의 줄 번호(server/match.js replay(m, tryIdx)) — 규칙 안에서 던지면 bad = try(122), 전투를 기다리는 자리 뒤에 코인이 아닌 수가 남으면 bad = try(132)
        public static ServerMatch Replay(GameData D, byte[] key, SideCfg p0, SideCfg p1, IReadOnlyList<ServerMove> log, int? @try)
        {
            var s = new ServerMatch();
            key = key ?? Array.Empty<byte>();                                       // 110 Buffer.from(String(job.key || ""), "hex") — 16진 글은 부르는 쪽이 바이트로
            var lines = new List<Line>();                                   // 111 줄마다 i(번호)를 붙인 복사본 — null 줄도 { i }
            if (log != null) for (int i = 0; i < log.Count; i++) lines.Add(new Line(i, log[i] ?? new ServerMove()));
            Thrown paused;
            var mlog = new MatchLogList();
            try
            {
                var cfg = new MatchCfg
                {
                    mode = "ai", speed = 0, headless = true,                  // harness playHeadless의 기본
                    seed = ReflipSeed(key), verify = true,
                    replay = new List<VlogEntry>(),                             // G.cfg.replay는 s.L이 맡는다(MatchFlow는 cfg.replay가 있다는 것과 replayAll만 본다)
                    replayAll = lines.ConvertAll(x => x.e.ToVlog()),
                    p0 = Side(p0), p1 = Side(p1),
                };
                s.L = new List<Line>(lines);                                // G.cfg.replay — 아직 두지 않은 수(줄 번호와 함께)
                s.m = MatchFlow.Start(D, cfg, new HmacStream(key).Next, mlog);    // rand: stream(key) · 기록 글은 mlog로
                s.Loop();
                paused = Thrown.Pause("over", null);
            }
            catch (Thrown e) when (e.pause != null) { paused = e; }
            catch (Thrown e) { s.Bad = e.bad; return s; }
            catch (Exception e)
            {
                if (@try != null) { s.Bad = @try; s.Why = Cut(e, 120); return s; }   // 이상한 값으로 규칙 안에서 오류가 난 수
                s.Error = Cut(e, 200);
                return s;
            }
            try
            {
                s.Wait = paused.pause; s.P = paused.p;
                if (paused.pause == "combat")
                {
                    s.Combat = s.MCombat();
                    var badCoin = s.Combat.coins.Find(c => !c.ok);
                    if (badCoin != null) { s.Bad = badCoin.i; s.Wait = null; return s; }
                }
                if (paused.pause != "over" && @try != null && s.L.Exists(x => x.e.t != "coin")) { s.Bad = @try; s.Wait = null; return s; }   // 멈춘 자리 뒤에 남은 수 = 차례가 아닌 수
                s.views = new[] { MView(s.m, 0), MView(s.m, 1) };
                s.Log = mlog.Lines;   // 134 out.log = mLog()
                if (paused.pause == "over")
                    s.Result = new MatchResult
                    {
                        winner = s.m.winner, reason = s.m.reason, turn = s.m.turn,
                        broken = new List<string>(s.m.broken ?? new List<string>()), kills = s.m.kills != null ? (int[])s.m.kills.Clone() : new[] { 0, 0 },
                    };
                return s;
            }
            catch (Exception e)
            {
                // 139 run() 밖으로 나온 오류(mCombat · mView) — 일꾼은 { jid, error }만 보낸다(try와 상관없이)
                return new ServerMatch { Error = Cut(e, 200) };
            }
        }

        // String(e && e.message || e).slice(0, n) — .NET 예외의 Message는 비지 않는다(기본 글이 있다)
        static string Cut(Exception e, int n)
        {
            var t = e.Message ?? "";
            return t.Length <= n ? t : t.Substring(0, n);
        }
    }
}
