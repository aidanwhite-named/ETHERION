using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    public class MatchParityTests
    {
        readonly ITestOutputHelper _out;
        public MatchParityTests(ITestOutputHelper output) { _out = output; }

        static string MatchesFile { get { return GoldenReader.PathOf("matches.jsonl.gz"); } }

        Report RunMatches(Func<GoldenMatch, bool> pick)
        {
            var sw = Stopwatch.StartNew();
            var r = GoldenPlay.Run(TestData.Load(), MatchesFile, new[] { "botbot" }, pick, GoldenPlay.Play)[0];
            sw.Stop();
            _out.WriteLine(r + "\nruntime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            return r;
        }

        static bool HasCoin(GoldenMatch g) { return g.timeline.Any(e => e.t == "coin"); }

        // 짠 판(tools/oracle/crafted.js가 golden/crafted/match-specs.json을 기준 JS로 기록 — 커밋) — ETHERION_GOLDEN과 상관없이 늘 이 파일
        static string CraftedMatches { get { return System.IO.Path.Combine(RepoPaths.CraftedDir, "matches.jsonl.gz"); } }

        // R35: 무작위 정답 묶음이 닿지 못하는 판 갈래 — 원정 판 규칙 defAll · noHeal · lifeTide · handSize(어려움 컴퓨터) · coinMul · hpAll · freeItem ·
        //   noSpell(거절한 actPlace와 canPlay 글 · 보통 컴퓨터) · text, lifeTide의 상한(lifeTide 5 — 생명 + 5 > lifeCap 50), 나가기(surrender), 가린 마법(spellHidden · [폭풍의 눈] eyeOpen), 칸 밖 actMove(to ≥ 길이 · to < 0).
        //   crafted.js가 판마다 그 갈래에 닿았는지 확인하고 썼다(README "짠 판"). 사건마다 · 끝의 result(reason까지)를 견주고, 판 수를 정확히 단언한다
        [Fact]
        public void Matches_Crafted_MatchGolden()
        {
            var sw = Stopwatch.StartNew();
            var r = GoldenPlay.Run(TestData.Load(), CraftedMatches, new[] { "crafted" }, g => true, (D, g) => GoldenPlay.Play(D, g, GoldenPlay.Computer))[0];
            sw.Stop();
            _out.WriteLine(r + "\nruntime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            Assert.True(r.failedCount == 0, GoldenPlay.Why(r));
            Assert.Equal(15, r.total);
            Assert.Equal(15, r.passed);
        }

        // botbot 판 모두: 사건마다 state · 전투마다 steps · 끝의 result가 정답과 같다
        [Fact]
        public void Matches_BotVsBot_MatchGolden()
        {
            var r = RunMatches(g => true);
            Assert.True(r.failedCount == 0, GoldenPlay.Why(r));
            Assert.True(r.passed >= 1, GoldenPlay.Why(r));
        }

        // 그 가운데 코인 다시 던지기(coin 사건)가 있는 판만
        [Fact]
        public void Matches_WithReflip_MatchGolden()
        {
            var r = RunMatches(HasCoin);
            Assert.True(r.failedCount == 0, GoldenPlay.Why(r));
            Assert.True(r.passed >= 1, GoldenPlay.Why(r));
        }

        static SideCfg Cards(params (string id, int n)[] cs)
        {
            var o = new OrderedMap<string, int>();
            foreach (var (id, n) in cs) o[id] = n;
            return new SideCfg { name = "P", group = "B1", cards = o, isAI = false, ai = JsNullable<string>.Null };
        }

        static bool OrdinalSorted(OrderedMap<string, int> cards)
        {
            string last = null;
            foreach (var kv in cards) { if (last != null && string.CompareOrdinal(last, kv.Key) > 0) return false; last = kv.Key; }
            return true;
        }

        // mkPlayer(game.js 78): for (const id in cfg.cards) — 준 차례 그대로 쌓는다(R8)
        [Fact]
        public void Deck_BuiltInConfigOrder()
        {
            Assert.Equal(new[] { "B1-36", "B1-36", "B1-36", "B1-36", "B1-02", "B1-02" }, MatchFlow.BuildDeck(Cards(("B1-36", 4), ("B1-02", 2))));
            Assert.Equal(new[] { "B1-02", "B1-02", "B1-36", "B1-36", "B1-36", "B1-36" }, MatchFlow.BuildDeck(Cards(("B1-02", 2), ("B1-36", 4))));

            var D = TestData.Load();
            GoldenMatch found = null;
            foreach (var gl in GoldenReader.Matches(MatchesFile))
            {
                if (gl.set != "botbot") continue;
                var g = GoldenMatch.Read(gl.json);
                if (!OrdinalSorted(g.p0.cards) || !OrdinalSorted(g.p1.cards)) { found = g; break; }
            }
            Assert.True(found != null, "no golden botbot match with non-alphabetical cards");
            var m = MatchFlow.Start(D, found.Cfg());
            var st = (OrderedMap<string, object>)StrictJson.Parse(found.timeline[0].members["state"]);
            Assert.Equal("start", found.timeline[0].t);
            var players = (List<object>)st["players"];
            for (int i = 0; i < 2; i++)
            {
                var want = ((List<object>)((OrderedMap<string, object>)players[i])["deck"]).Cast<string>().ToList();
                Assert.Equal(want, m.players[i].deck);
            }
            _out.WriteLine(found.id + ": start decks equal (" + m.players[0].deck.Count + " · " + m.players[1].deck.Count + ")");
        }

        // 핸드 순서를 바꾼 botbot 판을 vlog만으로 다시 두면 마지막 판이 같다(order도 vlog에 남는다 — QUIRKS 의도한 차이)
        [Fact]
        public void Replay_WithHandReorder_SameResult()
        {
            var D = TestData.Load();
            GoldenMatch g = null;
            foreach (var gl in GoldenReader.Matches(MatchesFile))
            {
                if (gl.set != "botbot") continue;
                var x = GoldenMatch.Read(gl.json);
                if (x.timeline.Any(e => e.t == "order")) { g = x; break; }
            }
            Assert.True(g != null, "no golden botbot match with hand reorders");
            var m1 = GoldenPlay.Play(D, g);
            Assert.NotNull(m1.vlog);
            Assert.Contains(m1.vlog, e => e.t == "act" && e.fn == "order");

            var cfg = g.Cfg();
            cfg.replay = m1.vlog.Select(e => e.Clone()).ToList();
            cfg.replayAll = m1.vlog.Select(e => e.Clone()).ToList();
            var m2 = Headless.Play(D, cfg, null, null);
            Assert.Equal(Canon.Write(m1), Canon.Write(m2));
            Assert.Equal(m1.winner, m2.winner);
            Assert.Equal(m1.broken, m2.broken);
            Assert.Equal(m1.kills, m2.kills);
            // replayPrep은 준비 단계에서만 줄을 먹는다 — 마지막 전투의 coin 줄(그 뒤 준비 단계가 없다)만 남을 수 있다
            Assert.All(cfg.replay, e => Assert.Equal("coin", e.t));
            _out.WriteLine("left in replay: " + string.Join(" ", cfg.replay.Select(e => e.t + "@" + e.turn)) + " (last turn " + m2.turn + ")");

            // order 줄을 다시 두기가 먹는다: 빼고 다시 두면 마지막 판의 canon 글이 다르다.
            //   핸드 차례는 canon 상태에 들어 있어 이것만으로도 달라진다 — 핸드 차례가 승패 · 전투를 바꿨다는 뜻은 아니다
            //   (그 판에 맨 왼쪽 카드를 겨냥하는 계략 마법이 없을 수 있다).
            var cut = g.Cfg();
            cut.replay = m1.vlog.Where(e => e.fn != "order").Select(e => e.Clone()).ToList();
            cut.replayAll = m1.vlog.Where(e => e.fn != "order").Select(e => e.Clone()).ToList();
            var m3 = Headless.Play(D, cut, null, null);
            Assert.NotEqual(Canon.Write(m1), Canon.Write(m3));
            _out.WriteLine(g.id + ": vlog " + m1.vlog.Count + " entries (" + m1.vlog.Count(e => e.fn == "order") + " order) — replay equal");
        }

        // replayPrep(1126–1134)은 p가 다른 플레이어인 act · ready 줄을 먹지 않는다 — replayMull(1122)처럼, server/matchwork.js 38(e.p !== p.idx)
        [Fact]
        public void ReplayPrep_OtherPlayersLine_NotApplied()
        {
            var D = TestData.Load();
            var cfg = new MatchCfg { mode = "ai", seed = 12345, verify = true, p0 = Cards(("B1-02", 30)), p1 = Cards(("B1-02", 30)) };
            var m = MatchFlow.Start(D, cfg);
            var p = m.players[MatchFlow.PrepIdx(m)];
            int uid = p.hand[0].uid;   // 이 플레이어가 둘 수 있는 수 — 잘못 먹으면 결정이 생긴다
            Func<int?, string, VlogEntry> E = (who, t) => t == "act" ? new VlogEntry { t = t, p = who, fn = "actCrystal", a = new List<object> { uid } } : new VlogEntry { t = t, p = who };

            cfg.replay = new List<VlogEntry> { E(1 - p.idx, "act"), E(1 - p.idx, "ready") };
            var before = Canon.Write(m);
            Assert.False(MatchFlow.ReplayPrep(m, p));
            Assert.Equal(before, Canon.Write(m));
            Assert.Equal(2, cfg.replay.Count);   // 먹지 않았다 — 그 플레이어의 준비 때 둔다

            // 이 플레이어의 줄은 둔다
            cfg.replay = new List<VlogEntry> { E(p.idx, "act"), E(p.idx, "ready") };
            Assert.True(MatchFlow.ReplayPrep(m, p));
            Assert.Single(p.crystals);
            Assert.Empty(cfg.replay);

            // p가 없는 줄(JS 기록 — 0번 쪽뿐)도 이 플레이어의 것으로 둔다(ready만 — 결정은 이번 턴 한도를 썼다)
            cfg.replay = new List<VlogEntry> { E(null, "ready") };
            Assert.True(MatchFlow.ReplayPrep(m, p));
            Assert.Empty(cfg.replay);
        }

        // compactFields(681–690)의 moved = nf.some((x, i) => x !== p.field[i]) — 칸 수(RULES.slots)만큼만 견주고, 칸 밖의 p.field[i]는 undefined
        [Fact]
        public void CompactFields_MovedLikeJs()
        {
            var D = TestData.Load();
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 7, verify = true, p0 = Cards(("B1-02", 30)), p1 = Cards(("B1-02", 30)) });
            var p = m.players[0]; var a = p.hand[0]; var b = p.hand[1];
            Func<CardInst[], List<CardInst>> F = xs => new List<CardInst>(xs);
            Assert.Equal(5, D.RULES.slots);

            p.field = F(new[] { a, null, b, null, null });         // 사이의 빈 칸 → 당긴다
            Assert.True(MatchFlow.CompactFields(m));
            Assert.Equal(F(new[] { a, b, null, null, null }), p.field);

            Assert.False(MatchFlow.CompactFields(m));               // 이미 왼쪽부터 → 그대로

            p.field = F(new[] { a, b, null, null });                // 칸이 모자람: nf[4] = null !== undefined
            Assert.True(MatchFlow.CompactFields(m));
            Assert.Equal(5, p.field.Count);

            p.field = F(new[] { a, b, null, null, null, null });    // 칸이 넘침: 앞 5칸만 견주어 같다 → false(길이는 5로)
            Assert.False(MatchFlow.CompactFields(m));
            Assert.Equal(5, p.field.Count);
        }

        // 컴퓨터 다시 굴리기 판단(game.js coinClash decide 1977–2019) — 정답 묶음이 덮지 못해 코드에서 읽은 경우로
        [Fact]
        public void AiWantsReflip_Cases()
        {
            var D = TestData.Load();
            var cfg = new MatchCfg { mode = "ai", seed = 12345, verify = true, p0 = Cards(("B1-02", 30)), p1 = Cards(("B1-02", 30)) };
            var m = MatchFlow.Start(D, cfg);
            var p = m.players[0];
            p.crystals = new List<string> { "B1-02" };   // 에테르 1(etherTotal 93 = 결정 1 · 쓴 것 0)
            Func<int, bool, double, (string st, int v)[], CoinGroup> G = (g, heads, pr, parts) =>
                new CoinGroup { g = g, heads = heads, p = pr, parts = parts.Select(x => new CoinPart { st = x.st, v = x.v }).ToList() };
            Func<string, int, bool, CoinGroup[], CoinAsk> Ask = (who, idx, kept, gs) => new CoinAsk { turn = m.turn, n = 1, uid = 1, idx = idx, who = who, groups = gs.ToList(), kept = kept };

            // 손해인 면(1673–1674 coinNeg · coinBad, 1980 tails): + 동전은 뒷면이 손해 → 다시 굴린다(2017 worth 2 + pref 2 > 0)
            Assert.True(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, false, 0.5, new[] { ("a", 2) }) })));
            //   + 동전 앞면은 손해가 아니다 → tails 없음(1982)
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, true, 0.5, new[] { ("a", 2) }) })));
            //   − 동전(합 < 0)은 앞면이 손해 → 다시 굴린다(worth: g = −1 → 2 + pref 2)
            Assert.True(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, true, 0.5, new[] { ("a", -2) }) })));
            //   맞바꿈 코인(1672 coinSwap): 공격하는 쪽은 공격 몫(+1)으로 가린다 → 뒷면이 손해. worth = (1 + 2) + (−3 + 0) = 0 → 굴리지 않는다(2017 worth <= 0)
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, false, 0.5, new[] { ("a", 1), ("h", -3) }) })));
            //   손해인 동전이 여럿이면 worth가 가장 큰 것 하나만(1992 best): 방어 +1(worth 1 + 0) < 공격 +1(1 + 2)
            var two = new[] { G(0, false, 0.5, new[] { ("d", 1) }), G(1, false, 0.5, new[] { ("a", 1) }) };
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, two)));
            Assert.True(MatchFlow.AiWantsReflip(m, p, Ask("a", 1, false, two)));
            //   방어하는 쪽 pref(1990): 방어 +1(1 + 2) > 공격 +1(1 + 0)
            Assert.True(MatchFlow.AiWantsReflip(m, p, Ask("d", 0, false, two)));
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("d", 1, false, two)));

            // 확률 0 또는 1(1980 o.p > 0 && o.p < 1): 다시 던져도 같은 면이라 빼다
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, false, 0, new[] { ("a", 2) }) })));
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, false, 1, new[] { ("a", 2) }) })));

            // canReflip 거짓(1675 !!p): 판에 없는 플레이어 번호
            var ghost = new Player { idx = 2, crystals = new List<string> { "B1-02" } };
            Assert.False(MatchFlow.AiWantsReflip(m, ghost, Ask("a", 0, false, new[] { G(0, false, 0.5, new[] { ("a", 2) }) })));

            // 에테르 모자람(1675 ether(p) >= 1, 1982 !canReflip): 결정 1 · 1 씀 → 에테르 0
            p.spent = 1;
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("a", 0, false, new[] { G(0, false, 0.5, new[] { ("a", 2) }) })));
            p.spent = 0;

            // 이미 봉인(1813 sides[1].kept · 1977 if (sd.kept) continue): 정해진 방어 코인은 다시 던질 수 없다
            Assert.False(MatchFlow.AiWantsReflip(m, p, Ask("d", 0, true, new[] { G(0, false, 0.5, new[] { ("d", 2) }) })));
            Assert.True(MatchFlow.AiWantsReflip(m, p, Ask("d", 0, false, new[] { G(0, false, 0.5, new[] { ("d", 2) }) })));
        }
    }
}
