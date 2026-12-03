using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.Online;
using Etherion.Core.Rng;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    // 서버가 주인인 대전 규칙(server/matchwork.js → ServerMatch).
    //   정답: online 묶음(진짜 matchwork.js가 log 앞부분마다 낸 views · result). 거절(bad · error)은 정답 묶음에 없어(기록기는 받은 수만 쌓는다)
    //   matchwork.js 줄을 읽고 손으로 짠 경우로 — 바탕은 smoke online 판(online-0000 · online-0100)의 진짜 log 앞부분.
    public class ServerParityTests
    {
        readonly ITestOutputHelper _out;
        public ServerParityTests(ITestOutputHelper output) { _out = output; }

        static string OnlineFile { get { return GoldenReader.PathOf("online.jsonl.gz"); } }
        static string SmokeDir { get { return Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "smoke"); } }

        // smoke online 판(id로)
        static GoldenOnline Smoke(string id)
        {
            foreach (var (_, text) in GoldenReader.Lines(Path.Combine(SmokeDir, "online.jsonl.gz")))
            {
                var g = GoldenOnline.Read(text);
                if (g.id == id) return g;
            }
            throw new InvalidDataException("no smoke online match " + id);
        }

        static ServerMatch Replay(GoldenOnline g, IEnumerable<ServerMove> log, int? @try = null)
        {
            return ServerMatch.Replay(TestData.Load(), g.Key, g.p0, g.p1, log.ToList(), @try);
        }

        static ServerMove Act(int p, string fn, params object[] a) { return new ServerMove { t = "act", p = p, fn = fn, a = a.ToList() }; }

        // ---------- 정답 ----------

        // online 판 모두: log 앞부분마다 views(0 · 1)가 같고, 끝에서 wait "over" · result가 같다
        [Fact]
        public void ServerMatches_MatchGolden()
        {
            var sw = Stopwatch.StartNew();
            var r = GoldenServer.Run(TestData.Load(), OnlineFile, Environment.ProcessorCount);
            sw.Stop();
            _out.WriteLine(r + "\nruntime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            Assert.True(r.failedCount == 0, GoldenPlay.Why(r));
            Assert.True(r.passed >= 1, GoldenPlay.Why(r));
        }

        // R6: Core에 나눠 쓰는 가변 static 상태가 없다 — 한 GameData를 나눠 쓰는 두 스레드가 함께 돈다(서버와 같게).
        //   A: smoke online 판 하나를 ServerMatch.Replay로(멀리건 · 준비 · 코인을 받은 전투 · 끝 자리의 views와 result) · B: smoke botbot 판 하나를 Headless.Play로(사건마다 견줌).
        //   둘 다 50번 되풀이하고 매번 정답과 같아야 한다
        [Fact]
        public void TwoMatchesInParallel_EachMatchesGolden()
        {
            var online = Smoke("online-0100");
            GoldenMatch botbot = null;
            foreach (var gl in GoldenReader.Matches(Path.Combine(SmokeDir, "matches.jsonl.gz"))) if (gl.set == "botbot") { botbot = GoldenMatch.Read(gl.json); break; }
            Assert.NotNull(botbot);
            // A가 볼 자리: 처음(멀리건) · 첫 준비 · 코인을 받은 전투 자리마다 · 끝
            var coinAt = online.log.Select((e, i) => (e, i)).Where(x => x.e.t == "coin").Select(x => x.i).ToList();
            var afters = new SortedSet<int> { -1, 1, online.log.Count - 1 };
            foreach (var i in coinAt) afters.Add(i);
            Assert.True(coinAt.Count >= 2, "online-0100 has coin reflips");

            const int N = 50;
            var errs = new List<string>();
            var start = new Barrier(2);
            var span = new (DateTime a, DateTime b)[2];
            var D = GameData.Load(TestData.DataDir);   // 서버처럼 한 GameData를 두 스레드가 함께 쓴다(읽기 전용이어야 한다)
            ThreadStart A = () =>
            {
                start.SignalAndWait();
                span[0].a = DateTime.UtcNow;
                for (int k = 0; k < N; k++)
                {
                    var one = new GoldenOnline { id = online.id, key = online.key, p0 = online.p0, p1 = online.p1, log = online.log, result = online.result };
                    one.views = online.views.Where(v => afters.Contains(v.after)).ToList();
                    var d = GoldenServer.Check(D, one);   // 고른 after의 views(0 · 1) · 끝 after의 wait · result
                    if (d != null) { lock (errs) errs.Add("A#" + k + ": " + d); break; }
                }
                span[0].b = DateTime.UtcNow;
            };
            ThreadStart B = () =>
            {
                start.SignalAndWait();
                span[1].a = DateTime.UtcNow;
                for (int k = 0; k < N; k++)
                {
                    try { GoldenPlay.Play(D, botbot); }
                    catch (Exception ex) { lock (errs) errs.Add("B#" + k + ": " + ex.Message); break; }
                }
                span[1].b = DateTime.UtcNow;
            };
            var ta = new Thread(Guard(A, errs, "A")); var tb = new Thread(Guard(B, errs, "B"));
            ta.Start(); tb.Start(); ta.Join(); tb.Join();
            _out.WriteLine("A " + online.id + " (" + afters.Count + " points) " + (span[0].b - span[0].a).TotalSeconds.ToString("0.0") + " s · B " + botbot.id + " " + (span[1].b - span[1].a).TotalSeconds.ToString("0.0") + " s");
            Assert.True(errs.Count == 0, string.Join("\n", errs));
            Assert.True(span[0].a < span[1].b && span[1].a < span[0].b, "the two threads did not overlap");
        }

        static ThreadStart Guard(ThreadStart f, List<string> errs, string who)
        {
            return () => { try { f(); } catch (Exception ex) { lock (errs) errs.Add(who + ": " + ex); } };
        }

        // mCombat(77–97)이 낸 전투(시드 · 마지막 그림 · 코인)가 다음 replay의 진짜 runCombat(game.js 446–565 — botbot 정답이 지키는 MatchFlow.RunCombat)과 같다.
        //   전투를 기다리는 자리(cdone 바로 앞)마다: 같은 log를 MatchFlow(Headless — 기록 다시 두기)로 끝까지 둔 판의 그 턴 전투와 견준다.
        //   online 정답은 views · result만 담아 combat(seed · start · over · end · coins)은 이렇게만 지킨다
        [Fact]
        public void Combat_SameAsTheCombatThatRuns()
        {
            var D = TestData.Load();
            var g = Smoke("online-0100");
            var key = g.Key;
            var flow = new Dictionary<int, CombatResult>();
            var cfg = new MatchCfg
            {
                mode = "ai", speed = 0, headless = true, verify = true, seed = ServerMatch.ReflipSeed(key),
                p0 = new SideCfg { name = g.p0.name, group = g.p0.group, cards = g.p0.cards, isAI = false },
                p1 = new SideCfg { name = g.p1.name, group = g.p1.group, cards = g.p1.cards, isAI = false },
                replay = g.log.Select(e => e.ToVlog()).ToList(), replayAll = g.log.Select(e => e.ToVlog()).ToList(),
            };
            var hs = new HmacStream(key);
            var m = Headless.Play(D, cfg, null, null, (mm, ev) => { if (ev.t == "combat") flow[ev.turn] = ev.combat; }, hs.Next);
            Assert.Equal("over", m.phase);

            int checkedN = 0, coinsN = 0;
            for (int k = 0; k < g.log.Count; k++)
            {
                if (g.log[k].t != "cdone") continue;
                var sm = Replay(g, g.log.Take(k));
                Assert.Equal("combat", sm.Wait);
                Assert.Null(sm.Bad);
                var c = sm.Combat;
                var want = flow[c.turn];
                Assert.Equal(want.seed, c.seed);
                Assert.Equal(Canon.Write(want.steps[want.steps.Count - 1].snap), Canon.Write(c.end));
                // 이 전투의 코인 줄(앞선 준비 완료 뒤 · cdone 앞) = coins, 모두 받았고 over에 하나씩
                int from = g.log.FindLastIndex(k, e => e.t == "ready") + 1;
                var mine = Enumerable.Range(from, k - from).Where(i => g.log[i].t == "coin").ToList();
                Assert.Equal(mine, c.coins.Select(x => x.i).ToList());
                Assert.All(c.coins, x => Assert.True(x.ok));
                Assert.Equal(mine.Count, c.over.Count);
                foreach (var i in mine)
                {
                    var e = g.log[i]; var x = c.coins.Find(y => y.i == i);
                    Assert.Equal(x.heads, c.over[e.n + ":" + e.uid + ":" + e.idx]);
                }
                coinsN += mine.Count; checkedN++;
            }
            _out.WriteLine(g.id + ": " + checkedN + " combats · " + coinsN + " coin reflips");
            Assert.True(coinsN >= 2);
        }

        // ---------- 멈추는 자리(run 125–126 · 135) ----------

        [Fact]
        public void Replay_PausesWhereTheLogEnds()
        {
            var g = Smoke("online-0000");
            var L = g.log;
            var s = Replay(g, L.Take(0));                          // 27 기록이 없다 → 멀리건을 기다린다
            Assert.Equal("mull", s.Wait); Assert.Null(s.P); Assert.Null(s.Bad); Assert.Null(s.Result); Assert.Null(s.Combat);
            Assert.NotNull(s.ViewFor(0)); Assert.NotNull(s.ViewFor(1));
            s = Replay(g, L.Take(1));                              // 0번만 → 1번 멀리건을 기다린다
            Assert.Equal("mull", s.Wait);
            s = Replay(g, L.Take(2));                              // 36 공격자(1번)의 준비를 기다린다
            Assert.Equal("prep", s.Wait); Assert.Equal(1, s.P); Assert.Equal(1, s.ViewFor(0).attacker);
            s = Replay(g, L.Take(6));                              // 53 cdone이 없다 → 전투를 기다린다
            Assert.Equal("combat", s.Wait); Assert.Null(s.P); Assert.NotNull(s.Combat); Assert.Equal(1, s.Combat.turn);
            Assert.Equal("combat", s.ViewFor(0).phase);
            s = Replay(g, L);                                      // 판이 끝났다
            Assert.Equal("over", s.Wait); Assert.NotNull(s.Result); Assert.Equal(0, s.Result.winner);
            Assert.Throws<ArgumentOutOfRangeException>(() => s.ViewFor(2));
        }

        // ---------- 거절: { bad: 번호 } (matchwork.js 28 · 38 · 40 · 43 · 47 · 129–130 · 132) · { error } (123) ----------

        // 28 replayMull: 맨 앞 줄이 그 사람의 멀리건(t "mull" · p · u 배열)이 아니면 bad
        [Fact]
        public void Replay_BadMulligan_IsBad()
        {
            var g = Smoke("online-0000");
            var m0 = g.log[0]; var m1 = g.log[1];
            Assert.Equal(0, Replay(g, new[] { m1 }).Bad);                                                        // 1번 것이 먼저
            Assert.Equal(0, Replay(g, new[] { new ServerMove { t = "mull", p = 0 } }).Bad);                        // u가 배열이 아님
            Assert.Equal(1, Replay(g, new[] { m0, new ServerMove { t = "ready", p = 1 } }).Bad);                  // 멀리건이 아닌 줄
            Assert.Equal(1, Replay(g, new[] { m0, null }).Bad);                                                   // 111 null 줄도 { i } — t가 없다
            // 29–31 핸드에 없는 uid는 거른다(받는다) · 빈 u는 바꾸지 않는다
            var s = Replay(g, new[] { new ServerMove { t = "mull", p = 0, u = new List<int> { 999 } }, new ServerMove { t = "mull", p = 1, u = new List<int>() } });
            Assert.Null(s.Bad); Assert.Equal("prep", s.Wait);
            Assert.Equal(Canon.WriteValue(new List<int> { 1, 2, 3, 4, 5, 6 }), Canon.WriteValue(s.ViewFor(0).players[0].hand.Select(h => ((CardInst)h).uid).ToList()));
        }

        // 38 replayPrep: 차례인 사람의 줄이 아니면 bad(다른 사람의 act · ready · p 없는 cdone) · 40 act가 아니거나 a가 배열이 아니면 bad
        [Fact]
        public void Replay_MoveNotByThePlayerInTurn_IsBad()
        {
            var g = Smoke("online-0000");
            var head = g.log.Take(2).ToList();                     // 멀리건 둘 → 1번(공격자)의 준비
            Func<ServerMove, ServerMatch> at2 = e => Replay(g, head.Concat(new[] { e }));
            Assert.Equal(2, at2(Act(0, "actCrystal", 1)).Bad);                                                 // 0번의 행동
            Assert.Equal(2, at2(new ServerMove { t = "ready", p = 0 }).Bad);                                   // 0번의 준비 완료
            Assert.Equal(2, at2(new ServerMove { t = "cdone" }).Bad);                                          // p 없음
            Assert.Equal(2, at2(new ServerMove { t = "coin", p = 1, turn = 1, n = 1, uid = 7, idx = 0 }).Bad); // 준비 중 코인
            Assert.Equal(2, at2(new ServerMove { t = "act", p = 1, fn = "actCrystal" }).Bad);                  // a 없음
            Assert.Equal(2, at2(new ServerMove { t = "mull", p = 1, u = new List<int>() }).Bad);               // 멀리건은 이미 지났다
            var ok = at2(Act(1, "actCrystal", 7));                                                            // 1번의 결정화(정답 log[2]와 같음)
            Assert.Null(ok.Bad); Assert.Equal("prep", ok.Wait); Assert.Equal(1, ok.P);
        }

        // 46–47 REPLAY_ACTS에 없는 fn(hasOwnProperty — 프로토타입 이름도 없음)이거나 행동이 false면 bad. 정수 · null이 아닌 인자도(QUIRKS)
        [Fact]
        public void Replay_UnknownOrRefusedAct_IsBad()
        {
            var g = Smoke("online-0000");
            var head = g.log.Take(2).ToList();
            Func<ServerMove, int?> bad = e => Replay(g, head.Concat(new[] { e })).Bad;
            Assert.Equal(2, bad(Act(1, "actNope", 7)));
            Assert.Equal(2, bad(Act(1, "constructor", 7)));
            Assert.Equal(2, bad(Act(1, "actCrystal", 1)));        // 0번 핸드의 카드
            Assert.Equal(2, bad(Act(1, "actCrystal", "7")));      // 글
            Assert.Equal(2, bad(Act(1, "actMove", 0, 1)));        // 빈 칸
            Assert.Null(bad(Act(1, "actCrystal", 7, "ignored", "ignored", "ignored")));   // a.slice(0, 3) — 행동이 받지 않는 인자는 보지 않는다
        }

        // 41–44 핸드 순서: 핸드의 순열이어야 한다(모르는 uid는 거른다 — .filter(Boolean)). 받으면 그 차례로
        [Fact]
        public void Replay_HandOrder_MustBeAPermutation()
        {
            var g = Smoke("online-0000");
            var head = g.log.Take(2).ToList();
            var hand = Replay(g, head).ViewFor(1).players[1].hand.Select(h => ((CardInst)h).uid).ToList();
            Assert.Equal(6, hand.Count);
            Func<object, ServerMatch> order = a0 => Replay(g, head.Concat(new[] { new ServerMove { t = "act", p = 1, fn = "order", a = new List<object> { a0 } } }));
            Func<IEnumerable<int>, List<object>> L = xs => xs.Select(x => (object)x).ToList();

            var rev = Enumerable.Reverse(hand).ToList();
            var s = order(L(rev));
            Assert.Null(s.Bad);
            Assert.Equal(rev, s.ViewFor(1).players[1].hand.Select(h => ((CardInst)h).uid).ToList());
            Assert.Equal(rev, s.ViewFor(0).players[1].hand.Select(h => ((HiddenCard)h).uid).ToList());   // 상대에게도 uid 차례는 보인다

            Assert.Null(order(L(rev.Concat(new[] { 999 }))).Bad);                       // 모르는 uid는 거른다
            Assert.Null(order(L(rev).Concat(new object[] { "x", 1.5, null }).ToList()).Bad);   // 수가 아닌 것 · 정수가 아닌 수도 어느 uid와도 같지 않다
            Assert.Equal(2, order(L(rev.Take(5))).Bad);                                 // 한 장 모자람
            Assert.Equal(2, order(L(rev.Take(5).Concat(new[] { rev[0] }))).Bad);        // 같은 카드 두 번
            Assert.Equal(2, order(7).Bad);                                              // a[0]이 배열이 아니면 [] — 핸드가 있으면 모자람
            Assert.Equal(2, Replay(g, head.Concat(new[] { new ServerMove { t = "act", p = 1, fn = "order", a = new List<object>() } })).Bad);
        }

        // 132 멈춘 자리(전투를 기다림) 뒤에 코인이 아닌 수가 남았다: try가 있으면 bad = try, 없으면 그 수를 보지 않고 멈춘 자리의 views
        [Fact]
        public void Replay_LeftoverMoveAtCombatPause_BadOnlyWithTry()
        {
            var g = Smoke("online-0000");
            var log = g.log.Take(6).Concat(new[] { Act(0, "actCrystal", 1) }).ToList();   // 둘 다 준비를 마쳤는데 행동
            var s = Replay(g, log);
            Assert.Null(s.Bad); Assert.Equal("combat", s.Wait); Assert.NotNull(s.ViewFor(0));
            s = Replay(g, log, 6);
            Assert.Equal(6, s.Bad); Assert.Null(s.Wait); Assert.Null(s.ViewFor(0));
            // 판이 끝난 뒤에 남은 수는 try가 있어도 보지 않는다(132 paused.pause !== "over")
            s = Replay(g, g.log.Concat(new[] { Act(0, "actCrystal", 1) }), g.log.Count);
            Assert.Null(s.Bad); Assert.Equal("over", s.Wait);
        }

        // 52–54 runCombat 감싸개: cdone이 오면 L.splice(0, k + 1)이 그 앞의 수를 코인만이 아니라 모두 버린다(QUIRKS) —
        //   두 사람이 준비를 마친 뒤(전투를 기다리는 자리) 보낸 act는 bad 없이 사라지고, 판은 그 act가 없던 것과 같다(try가 cdone이어도)
        [Fact]
        public void Replay_MoveBeforeCdone_DroppedSilently()
        {
            var g = Smoke("online-0000");
            var L = g.log;
            Assert.Equal(new[] { "mull", "mull", "act", "ready", "act", "ready", "cdone" }, L.Take(7).Select(e => e.t));
            var at = Replay(g, L.Take(6));
            Assert.Equal("combat", at.Wait);
            int uid = ((CardInst)at.ViewFor(0).players[0].hand[0]).uid;
            Assert.Equal(6, Replay(g, L.Take(6).Concat(new[] { Act(0, "actCrystal", uid) }), 6).Bad);  // 그 act를 try로 넣으면 bad(132 — 차례가 아닌 수)
            var log = L.Take(6).Concat(new[] { Act(0, "actCrystal", uid), L[6] }).ToList();                 // …ready, act, cdone
            var want = Replay(g, L.Take(7));                                                                // …ready, cdone
            foreach (var @try in new int?[] { null, 7 })
            {
                var s = Replay(g, log, @try);
                Assert.Null(s.Bad); Assert.Null(s.Error);
                Assert.Equal(want.Wait, s.Wait); Assert.Equal(want.P, s.P);
                Assert.Equal(Canon.Write(want.ViewFor(0)), Canon.Write(s.ViewFor(0)));
                Assert.Equal(Canon.Write(want.ViewFor(1)), Canon.Write(s.ViewFor(1)));
            }
            Assert.Contains(uid, want.ViewFor(0).players[0].hand.Select(h => ((CardInst)h).uid));       // 결정화되지 않았다
        }

        // 84–94 · 129–130 코인 다시 던지기: 이 전투에 없는 맞붙음 · 그 유닛 · 주인이 아님 · 다른 턴 · 없는 동전 · 같은 맞붙음 두 번 → bad = 그 줄 번호(try와 상관없이)
        [Fact]
        public void Replay_BadCoin_IsBad()
        {
            var g = Smoke("online-0100");
            int ci = g.log.FindIndex(e => e.t == "coin");
            var good = g.log[ci];
            var head = g.log.Take(ci).ToList();
            Func<ServerMove, ServerMatch> with = e => Replay(g, head.Concat(new[] { e }));
            var s = with(good);
            Assert.Null(s.Bad); Assert.Equal("combat", s.Wait); Assert.True(s.Combat.coins.Single().ok);
            Func<Action<ServerMove>, ServerMove> edit = f => { var e = Coin(good.p.Value, good.turn.Value, good.n.Value, good.uid.Value, good.idx.Value); f(e); return e; };
            Assert.Equal(ci, with(edit(e => e.n = 99)).Bad);                     // 없는 맞붙음
            Assert.Equal(ci, with(edit(e => e.uid = 9999)).Bad);                 // 그 맞붙음의 유닛이 아님
            Assert.Equal(ci, with(edit(e => e.p = 1 - good.p.Value)).Bad);       // 주인이 아님
            Assert.Equal(ci, with(edit(e => e.turn = good.turn + 1)).Bad);       // 다른 턴
            Assert.Equal(ci, with(edit(e => e.idx = 77)).Bad);                   // 없는 동전
            Assert.Equal(ci, with(edit(e => e.n = null)).Bad);                   // 열쇠 없음
            var twice = Replay(g, head.Concat(new[] { good, good }));             // 같은 맞붙음 · 같은 유닛 두 번(86 done)
            Assert.Equal(ci + 1, twice.Bad); Assert.Null(twice.Wait); Assert.NotNull(twice.Combat);
            Assert.Equal(ci + 1, Replay(g, head.Concat(new[] { good, good }), ci + 1).Bad);
        }

        static ServerMove Coin(int p, int turn, int n, int uid, int idx) { return new ServerMove { t = "coin", p = p, turn = turn, n = n, uid = uid, idx = idx }; }

        // 전투를 기다리는 자리(smoke online 판의 cdone 앞) 하나에서 다시 던질 수 있을지 볼 동전 하나 — mCombat(77–97)의 첫 run()과 같은 전투에서 센다
        sealed class Chance
        {
            public GoldenOnline g;
            public List<ServerMove> head;   // cdone 바로 앞까지의 log(전투를 기다리는 자리)
            public int turn, n, uid, p, idx, ether;
            public string who;
            public double prob;
            public bool bad, keptD;
            public ServerMove Move { get { return Coin(p, turn, n, uid, idx); } }
            public override string ToString() { return g.id + " @" + head.Count + " n" + n + " " + who + " uid" + uid + " p" + p + " g" + idx + " prob " + prob + " bad " + bad + " keptD " + keptD + " ether " + ether; }
        }

        // smoke online 판마다 전투를 기다리는 자리(cdone 앞, 그 전투에 받은 코인 줄은 뺀다)에서: 시작 그림 · 시드로 전투를 다시 돌려(85 rec.find — 맞붙음마다 처음 fx.coin)
        //   공격 · 방어 유닛의 동전 묶음(coinGroups)마다 확률 · 손해인 면(mCoinBad) · 고정된 방어(keptD) · 주인의 에테르(views의 ether)
        static List<Chance> Chances()
        {
            var D = TestData.Load();
            var all = new List<Chance>();
            foreach (var (_, text) in GoldenReader.Lines(Path.Combine(SmokeDir, "online.jsonl.gz")))
            {
                var g = GoldenOnline.Read(text);
                for (int k = 0; k < g.log.Count; k++)
                {
                    if (g.log[k].t != "cdone") continue;
                    int from = g.log.FindLastIndex(k, e => e.t == "ready") + 1;
                    var head = g.log.Take(from).ToList();   // 이 전투의 코인 줄(앞선 준비 완료 뒤 · cdone 앞)은 뺀다
                    var sm = Replay(g, head);
                    Assert.Equal("combat", sm.Wait);
                    var c = sm.Combat;
                    var rec = new List<Step>();
                    var X = Engine.Ctx(D, c.start.Select(MatchFlow.CloneForCombat).ToArray(), c.attacker, c.turn, rec,
                        new CtxOpts { seed = c.seed, over = new OrderedMap<string, bool>(), rules = c.rules, crules = Engine.SetCombatRules(c.rules) });
                    Engine.RunCombatCore(X);
                    var seen = new HashSet<int>();
                    foreach (var st in rec)
                    {
                        var fc = st.fx.coin;
                        if (fc == null || !seen.Add(fc.n)) continue;   // 85 rec.find — 그 맞붙음의 처음 fx.coin
                        foreach (var who in new[] { "a", "d" })
                        {
                            int owner = who == "a" ? fc.pa : fc.pd;
                            foreach (var gr in Engine.CoinGroups(X, who == "a" ? fc.coinsA : fc.coinsD))
                                all.Add(new Chance
                                {
                                    g = g, head = head, turn = c.turn, n = fc.n, uid = who == "a" ? fc.a : fc.d, p = owner, idx = gr.g, who = who,
                                    prob = gr.p, bad = MatchFlow.CoinBad(gr, who), keptD = who == "d" && fc.keptD, ether = sm.ViewFor(owner).players[owner].ether,
                                });
                        }
                    }
                }
            }
            return all;
        }

        // 86–88 코인 판정의 나머지 갈래(server/matchwork.js):
        //   86 `e.n >= maxN` — 받은 코인보다 앞 맞붙음(n이 작음)은 받지 않는다(맞붙음 차례가 앞으로만) · 86 `!(who === "d" && c.keptD)` — 정해진 방어 코인은 다시 던질 수 없다
        //   88 `ether(P) >= 1` — 에테르가 없으면 · 88 `mCoinBad(gr, who)` — 손해가 아닌 면(+ 동전 앞면 · − 동전 뒷면)은 다시 던질 수 없다
        //   (88 `gr.p > 0 && gr.p < 1`은 smoke 전투에 늘 같은 면인 동전이 없어 닿지 않는다).
        //   받지 않은 코인 = { ok: false } → 129–130 bad = 그 줄 번호. smoke online 판의 전투를 다시 돌려 그런 동전을 찾는다(정답 log의 코인은 모두 받은 것)
        [Fact]
        public void Replay_CoinGuards_IsBad()
        {
            var all = Chances();
            Func<Chance, bool> open = x => x.prob > 0 && x.prob < 1 && !x.keptD;
            Func<Chance, IEnumerable<ServerMove>, ServerMatch> at = (x, coins) => Replay(x.g, x.head.Concat(coins));
            _out.WriteLine(all.Count + " coin groups at " + all.Select(x => x.g.id + "@" + x.head.Count).Distinct().Count() + " combat pauses");

            // 손해가 아닌 면(88 mCoinBad false) — 다른 조건은 모두 받는 것
            var fine = all.First(x => open(x) && !x.bad && x.ether >= 1);
            Assert.Equal(fine.head.Count, at(fine, new[] { fine.Move }).Bad);
            var bad1 = all.First(x => open(x) && x.bad && x.ether >= 1);   // 대조: 손해인 면이면 받는다
            var ok = at(bad1, new[] { bad1.Move });
            Assert.Null(ok.Bad); Assert.True(ok.Combat.coins.Single().ok);
            _out.WriteLine("not bad: " + fine + " · bad: " + bad1);

            // 에테르 0(88 ether(P) >= 1) — 손해인 면 · 확률 0~1 · 고정 아님
            var poor = all.First(x => open(x) && x.bad && x.ether == 0);
            Assert.Equal(poor.head.Count, at(poor, new[] { poor.Move }).Bad);
            _out.WriteLine("ether 0: " + poor);

            // 앞 맞붙음을 뒤에(86 e.n >= maxN): 같은 전투에서 받을 수 있는 두 동전(주인이 다르거나 에테르 2 이상) — n 차례면 둘 다 받고, 거꾸로면 둘째가 bad
            var pair = all.Where(x => open(x) && x.bad && x.ether >= 1)
                .SelectMany(x => all.Where(y => y.g == x.g && y.head.Count == x.head.Count && open(y) && y.bad && y.n > x.n && (y.p != x.p || x.ether >= 2)).Select(y => (lo: x, hi: y)))
                .First();
            var fwd = at(pair.lo, new[] { pair.lo.Move, pair.hi.Move });
            Assert.Null(fwd.Bad); Assert.True(fwd.Combat.coins.All(c => c.ok));
            Assert.Equal(pair.lo.head.Count + 1, at(pair.lo, new[] { pair.hi.Move, pair.lo.Move }).Bad);
            _out.WriteLine("n order: " + pair.lo + " → " + pair.hi);

            // 정해진 방어 코인(86 who === "d" && c.keptD) — 손해인 면 · 확률 0~1 · 에테르 1 이상
            var kept = all.First(x => x.keptD && x.prob > 0 && x.prob < 1 && x.bad && x.ether >= 1);
            Assert.Equal(kept.head.Count, at(kept, new[] { kept.Move }).Bad);
            _out.WriteLine("keptD: " + kept);
            // 88 gr.p ∉ (0, 1)(늘 같은 면)은 smoke online 전투의 동전 묶음에 없다(모두 0 < p < 1) — 시험하지 못한다
            Assert.DoesNotContain(all, x => !(x.prob > 0 && x.prob < 1));
        }

        // 122–123 규칙 안에서 던진 수(JS TypeError): try가 있으면 bad = try(+ why), 없으면 error.
        //   아이템이 아닌 카드를 장착(actEquip — game.js 189 c.item.evName, QUIRKS)하는 자리를 정답 판에서 찾는다
        [Fact]
        public void Replay_RuleThrows_BadWithTry_ErrorWithout()
        {
            var D = TestData.Load();
            var g = Smoke("online-0000");
            for (int k = 2; k < g.log.Count; k++)
            {
                var head = g.log.Take(k).ToList();
                var s = Replay(g, head);
                if (s.Wait != "prep") continue;
                var me = s.ViewFor(s.P.Value).players[s.P.Value];
                var host = me.field.FindIndex(f => f is CardInst it && D.CARDS[it.id].type == "unit" && !it.item.HasValue);
                var unit = me.hand.Cast<CardInst>().FirstOrDefault(it => D.CARDS[it.id].type == "unit" && CardFns.CardCost(D.CARDS[it.id]) <= me.ether);
                if (host < 0 || unit == null || !me.field.Contains(null)) continue;
                var log = head.Concat(new[] { Act(s.P.Value, "actEquip", unit.uid, host) }).ToList();
                var e = Replay(g, log);
                Assert.Null(e.Bad); Assert.Null(e.Wait); Assert.Contains("189", e.Error);
                var t = Replay(g, log, k);
                Assert.Equal(k, t.Bad); Assert.Contains("189", t.Why); Assert.Null(t.Error); Assert.Null(t.ViewFor(0));
                _out.WriteLine("log " + k + ": player " + s.P + " equips unit " + unit.id + " on slot " + host + " → " + e.Error);
                return;
            }
            Assert.Fail("no prep pause with a unit in hand and an equippable unit on the field");
        }

        // ---------- 보일 것(mView 63–74) ----------

        // 61 mEye · 70: 상대 뒷면 마법은 준비 단계 동안 { uid, hid: 1 } — 내 전장에 [폭풍의 눈](gift.u "eye") 유닛이 있으면 보인다 · 전투 중이면 보인다.
        //   상대 손패는 uid만 · 덱은 장수만(deckN) · ether는 그 사람의 에테르
        [Fact]
        public void View_HidesWhatTheOtherSideCannotSee()
        {
            var D = TestData.Load();
            Func<string, SideCfg> side = gr => new SideCfg { name = "P", group = gr, cards = new OrderedMap<string, int> { [gr + "-02"] = 30 }, isAI = false };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 9, verify = true, p0 = side("A3"), p1 = side("B1") });
            var spell = D.CARD_LIST.First(c => c.type == "atk");
            var eye = MatchFlow.MkInst(m, "UN-A3"); eye.item = JsNullable<ItemInst>.Null; eye.summoned = 1; Engine.ResetTurn(D, eye, false, m.rules);
            var sp = MatchFlow.MkInst(m, spell.id); sp.summoned = 1;
            m.players[1].field[0] = sp;
            m.phase = "atkPrep";

            var v0 = ServerMatch.MView(m, 0); var v1 = ServerMatch.MView(m, 1);
            Assert.Equal("{\"hid\":1,\"uid\":" + sp.uid + "}", Canon.WriteValue(v0.players[1].field[0]));   // 0번에게는 뒷면
            Assert.Equal(Canon.Write(sp), Canon.WriteValue(v1.players[1].field[0]));                          // 1번 자기 것은 보인다
            Assert.Equal(m.players[1].hand.Select(it => "{\"uid\":" + it.uid + "}"), v0.players[1].hand.Select(Canon.WriteValue));
            Assert.Equal(m.players[0].hand.Select(it => Canon.Write(it)), v0.players[0].hand.Select(Canon.WriteValue));
            Assert.DoesNotContain("\"deck\"", Canon.Write(v0));
            Assert.Equal(m.players[0].deck.Count, v0.players[0].deckN);
            Assert.Equal(MatchFlow.Ether(m, m.players[1]), v0.players[1].ether);

            m.players[0].field[0] = eye;                                                                            // [폭풍의 눈]
            Assert.Equal(Canon.Write(sp), Canon.WriteValue(ServerMatch.MView(m, 0).players[1].field[0]));
            m.players[0].field[0] = null; m.phase = "combat";                                                       // 전투 중
            Assert.Equal(Canon.Write(sp), Canon.WriteValue(ServerMatch.MView(m, 0).players[1].field[0]));
            Assert.Equal("eye", D.CARDS["UN-A3"].gift.u);
        }
    
        // ---------- 판 기록 글(서버 계획 Task 16 — mLog) ----------

        // smoke online 판 모두: 멈춘 자리마다 out.log(G.log 판 기록 글 [{ text, cls }])가 진짜 matchwork.js의 것과 같다(views · result도 함께)
        [Fact]
        public void Online_LogText_MatchesGolden()
        {
            var D = TestData.Load();
            int n = 0, lines = 0;
            foreach (var (_, text) in GoldenReader.Lines(Path.Combine(SmokeDir, "online.jsonl.gz")))
            {
                var g = GoldenOnline.Read(text);
                Assert.True(g.logs != null, g.id + ": smoke online has no logs (node tools/oracle/record.js online --smoke)");
                var d = GoldenServer.Check(D, g);
                Assert.True(d == null, g.id + ": " + d);
                n++; lines += g.logs.Count;
            }
            Assert.True(n >= 5 && lines > 100, n + " matches · " + lines + " log points");
        }

        // 받는 곳이 없으면(null — 기본) 판은 받는 곳이 있을 때와 한 걸음도 다르지 않다(글은 판을 바꾸지 않는다)
        [Fact]
        public void Parity_UnchangedWithNullSink()
        {
            var D = TestData.Load();
            foreach (var id in new[] { "online-0000", "online-0100" })
            {
                var g = Smoke(id);
                Func<MatchLogList, List<string>> play = sink =>
                {
                    var cfg = new MatchCfg
                    {
                        mode = "ai", speed = 0, headless = true, verify = true, seed = ServerMatch.ReflipSeed(g.Key),
                        p0 = new SideCfg { name = g.p0.name, group = g.p0.group, cards = g.p0.cards, isAI = false },
                        p1 = new SideCfg { name = g.p1.name, group = g.p1.group, cards = g.p1.cards, isAI = false },
                        replay = g.log.Select(e => e.ToVlog()).ToList(), replayAll = g.log.Select(e => e.ToVlog()).ToList(),
                    };
                    var snaps = new List<string>();
                    var m = Headless.Play(D, cfg, null, null, (mm, ev) =>
                    {
                        if (ev.t == "start") { mm.mlog = sink; Assert.Null(mm.Clone().mlog); }
                        snaps.Add(ev.t + " " + Canon.Write(mm));
                    }, new HmacStream(g.Key).Next);
                    snaps.Add(m.winner + " " + m.reason);
                    return snaps;
                };
                var sink = new MatchLogList();
                var a = play(null); var b = play(sink);
                Assert.Equal(a, b);
                Assert.True(sink.Lines.Count > 50, id + " log lines " + sink.Lines.Count);
            }
        }
}
}
