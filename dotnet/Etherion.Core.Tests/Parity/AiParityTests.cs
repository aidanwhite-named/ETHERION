using System;
using System.Collections.Generic;
using System.Diagnostics;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Core.Tests.ParityKit;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    // 컴퓨터 판(정답 묶음 matches의 set botnormal · normal · hard)을 C#으로 두어 사건마다 견준다.
    // 컴퓨터 덱(aideck.jsonl — aiDeckFor)과 덱 점수(aideck.jsonl 첫 줄 — deckScore)도 여기서 견준다.
    public class AiParityTests
    {
        readonly ITestOutputHelper _out;
        public AiParityTests(ITestOutputHelper output) { _out = output; }

        static string MatchesFile { get { return GoldenReader.PathOf("matches.jsonl.gz"); } }
        static string AideckFile { get { return GoldenReader.PathOf("aideck.jsonl"); } }

        // 컴퓨터 쪽 수: game.js 937 · 978 `p.ai === "hard" ? …Hard : …` — mkPlayer(78) cfg.ai || "normal".
        //   어려움은 생성자 기본 횟수(HARD.sims 10 — 기록기의 헤드리스 · 검산 판과 같다)
        static IMoveSource Computer(SideCfg s)
        {
            var ai = s.ai.HasValue && !string.IsNullOrEmpty(s.ai.Value) ? s.ai.Value : "normal";
            return ai == "hard" ? (IMoveSource)new AiHard() : new AiNormal();
        }

        static void AssertAll(List<Report> rs, Stopwatch sw, ITestOutputHelper output)
        {
            foreach (var r in rs) output.WriteLine(r.ToString());
            output.WriteLine("runtime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            foreach (var r in rs)
            {
                Assert.True(r.failedCount == 0, GoldenPlay.Why(r));
                Assert.True(r.passed >= 1, GoldenPlay.Why(r));
            }
        }

        // set botnormal(0번 = 사람 쪽 봇 · 1번 = 보통) · normal(둘 다 보통): 멀리건 · 준비를 마친 판(ai 사건) · 전투 · 끝이 정답과 같다
        [Fact]
        public void Matches_Normal_MatchGolden()
        {
            var sw = Stopwatch.StartNew();
            var rs = GoldenPlay.Run(TestData.Load(), MatchesFile, new[] { "botnormal", "normal" }, g => true, (D, g) => GoldenPlay.Play(D, g, Computer));
            sw.Stop();
            AssertAll(rs, sw, _out);
        }

        // set hard(0번 = 사람 쪽 봇 · 1번 = 어려움): 멀리건(aiMulliganHard) · 준비를 마친 판(ai 사건 — aiPrepHard 뒤) · 전투 · 끝이 정답과 같다
        [Fact]
        public void Matches_Hard_MatchGolden()
        {
            var sw = Stopwatch.StartNew();
            var rs = GoldenPlay.Run(TestData.Load(), MatchesFile, new[] { "hard" }, g => true, (D, g) => GoldenPlay.Play(D, g, Computer));
            sw.Stop();
            AssertAll(rs, sw, _out);
        }

        // aideck.jsonl 첫 줄(record.js deckScoreLine): 깃발마다 deckScore(STARTER_DECKS[g]) · "g:elite" = deckScore(HARD_DECKS[g]) — { total, grade, lv, n } 모두
        [Fact]
        public void Grades_DeckScore_StarterDecks()
        {
            var D = TestData.Load();
            string head = null;
            foreach (var (_, text) in GoldenReader.Lines(AideckFile)) { head = text; break; }
            Assert.NotNull(head);
            var top = Raw(head);
            Assert.Equal("\"deckScore\"", top["kind"]);
            var scores = Raw(top["scores"]);
            var want = new List<string>();
            foreach (var g in D.Manifest.groups) { want.Add(g); want.Add(g + ":elite"); }
            JsSort.Stable(want, string.CompareOrdinal);
            var keys = new List<string>(); foreach (var kv in scores) keys.Add(kv.Key);
            Assert.Equal(want, keys);                                              // 아홉 깃발 × (기본 · 정예) — 빠지거나 더 있지 않다(canon 열쇠 차례)
            foreach (var g in D.Manifest.groups)
            {
                // 깃발 이름을 앞에 붙여 견준다 — 틀리면 xUnit이 정답과 C# 점수를 둘 다 찍는다
                Assert.Equal(g + " " + scores[g], g + " " + Canon.WriteValue(Grades.DeckScore(D, D.STARTER_DECKS[g])));
                Assert.Equal(g + ":elite " + scores[g + ":elite"], g + ":elite " + Canon.WriteValue(Grades.DeckScore(D, D.HARD_DECKS[g])));
            }
        }

        // aideck.jsonl 나머지 줄(record.js aideckLine): aiDeckFor(group, myGroup, player, { scale, seed }) — 입력만 C#에 주고(R29) 답 out · score · target · ratio · base를 견준다
        [Fact]
        public void AiDeck_MatchesGolden()
        {
            var D = TestData.Load();
            int total = 0, passed = 0;
            var fails = new List<string>();
            bool head = true;
            foreach (var (line, text) in GoldenReader.Lines(AideckFile))
            {
                if (head) { head = false; continue; }   // 첫 줄은 덱 점수(Grades_DeckScore_StarterDecks)
                total++;
                var x = Raw(text);
                var player = new OrderedMap<string, int>();   // record.js Object.fromEntries(x.player) — 쌍 차례 그대로
                foreach (List<object> pr in (List<object>)TestJson.Parse(x["player"])) player[(string)pr[0]] = JsMath.ToInt32((double)pr[1]);
                var r = AiDeck.AiDeckFor(D, (string)TestJson.Parse(x["group"]), (string)TestJson.Parse(x["myGroup"]), player,
                    (double)TestJson.Parse(x["scale"]), (double)TestJson.Parse(x["seed"]));
                var outPairs = new List<object>();
                foreach (var kv in r.cards) outPairs.Add(new List<object> { kv.Key, kv.Value });
                var got = new OrderedMap<string, string>
                {
                    ["out"] = Canon.WriteValue(outPairs), ["score"] = Canon.WriteValue(r.score), ["target"] = Canon.WriteValue(r.target),
                    ["ratio"] = Canon.WriteValue(r.ratio), ["base"] = Canon.WriteValue(r.@base),
                };
                string bad = null;
                foreach (var kv in got) if (bad == null && !string.Equals(kv.Value, x[kv.Key], StringComparison.Ordinal)) bad = kv.Key + ": expected " + Divergence.Short(x[kv.Key]) + " · actual " + Divergence.Short(kv.Value);
                if (bad == null) passed++;
                else if (fails.Count < 5) fails.Add("line " + line + " (" + x["group"] + " ← " + x["myGroup"] + ", seed " + x["seed"] + ") " + bad);
            }
            _out.WriteLine(AideckFile + " (" + GoldenReader.Source + "): total " + total + " · passed " + passed + " · failed " + (total - passed));
            Assert.True(total >= 1, "no aideck lines in " + AideckFile);
            Assert.True(passed == total, string.Join("\n", fails));
        }

        // aiDeckFor의 opt.scale || 1(aideck.js 61) — 정답 묶음의 줄은 모두 scale이 있어 손으로 짠 경우로.
        //   target = Math.round(deckScore(STARTER_DECKS.B2).total × ratio × (opt.scale || 1)), ratio = deckScore(HARD_DECKS.B1) / deckScore(STARTER_DECKS.B1)(60)
        //          = round(469 × 729 / 479 × 1) = round(713.77…) = 714 · scale 1.15면 round(820.83…) = 821.
        //   기준 JS(node, tools/oracle/load.js loadRules)의 aiDeckFor("B2", "B1", HARD_DECKS.B1, { scale, seed: 5 })도 scale undefined · 0 · 1에 target 714 ·
        //   score 712 · base "hard"와 같은 덱, 1.15에 target 821. seed가 없으면(62 null → 23 Math.random) C#은 던진다(QUIRKS)
        [Fact]
        public void AiDeckFor_ScaleMissingOrZero_IsOne()
        {
            var D = TestData.Load();
            var my = D.HARD_DECKS["B1"];
            Assert.Equal(469, Grades.DeckScore(D, D.STARTER_DECKS["B2"]).total);
            Assert.Equal(729, Grades.DeckScore(D, my).total);
            Assert.Equal(479, Grades.DeckScore(D, D.STARTER_DECKS["B1"]).total);

            var one = AiDeck.AiDeckFor(D, "B2", "B1", my, 1, 5);
            Assert.Equal(714, one.target);
            Assert.Equal(712, one.score);
            Assert.Equal("hard", one.@base);
            Assert.Equal(729.0 / 479, one.ratio);
            foreach (var scale in new double?[] { null, 0 })
            {
                var r = AiDeck.AiDeckFor(D, "B2", "B1", my, scale, 5);
                Assert.Equal(one.target, r.target);
                Assert.Equal(Pairs(one.cards), Pairs(r.cards));   // 열쇠 차례까지(JS 객체 차례)
            }
            Assert.Equal(821, AiDeck.AiDeckFor(D, "B2", "B1", my, 1.15, 5).target);
            Assert.Throws<ArgumentException>(() => AiDeck.AiDeckFor(D, "B2", "B1", my, 1, null));
        }

        static List<string> Pairs(OrderedMap<string, int> cards)
        {
            var r = new List<string>();
            foreach (var kv in cards) r.Add(kv.Key + "×" + kv.Value);
            return r;
        }

        // JSON 객체 글의 맨 위 열쇠 → 원문 값(canon 글 — 차례는 원문 그대로)
        static OrderedMap<string, string> Raw(string json)
        {
            var d = new OrderedMap<string, string>();
            foreach (var (key, s, e) in RawJson.Members(json, 0)) d[key] = json.Substring(s, e - s);
            return d;
        }

        // bestHost(711–718)의 세트 아이템 갈래 — 세트 아이템(I4-2, 레벨 2 이하 유닛에게)은 정답 묶음의 컴퓨터 덱에 없어 코드에서 읽은 경우로
        [Fact]
        public void BestHost_SetItem_LowestLevelUpTo2()
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "B1", cards = new OrderedMap<string, int> { ["B1-02"] = 30 }, isAI = true, ai = JsNullable<string>.Of("normal") };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 1, verify = true, p0 = side, p1 = side.Clone() });
            var p = m.players[0];
            var c = D.CARDS["I4-2"];
            Assert.NotNull(c.item.set);
            Func<string, CardInst> U = id => MatchFlow.MkInst(m, id);
            var lv2a = U("B1-08"); var lv1 = U("B1-02"); var lv2b = U("B1-10");
            p.field = new List<CardInst> { U("B1-13"), lv2a, lv1, lv2b, null };   // 레벨 3 · 2 · 1 · 2

            var h = AiNormal.BestHost(m, p, c);
            Assert.True(h.HasValue);
            Assert.Same(lv1, h.Value.it); Assert.Equal(2, h.Value.s);           // 레벨 2 이하 가운데 가장 낮은 유닛

            lv1.item = JsNullable<ItemInst>.Of(new ItemInst { id = "I4-2" });     // 아이템이 있는 유닛은 받지 못한다(equipHosts 113)
            h = AiNormal.BestHost(m, p, c);
            Assert.Same(lv2a, h.Value.it); Assert.Equal(1, h.Value.s);          // 같은 레벨이면 앞 칸(안정 정렬)

            p.field = new List<CardInst> { U("B1-13"), U("B1-16"), null, null, null };
            Assert.Null(AiNormal.BestHost(m, p, c));                             // 레벨 2 이하가 없으면 null(… || null)
        }

        // aiPrep의 유닛 유지비 거름 — game.js 803 `if (c.up && upkeepOf(p) + c.up > etherTotal(p) - p.reload - 1) continue;`.
        //   정답 판(큰 묶음 앞 1000판 계측)이 닿지 않아 손으로 짠 판으로. 에테르 총량 5(결정 5 · essence 0 · bonusNow 0),
        //   전장에 지난 턴(2) 나온 A1-21(유지비 1 → upkeepOf 1), 핸드에 A1-21(레벨 4 · 유지비 1).
        //   거름: 1 + 1 > 5 − reload − 1 ⇔ reload ≥ 3. reloadNow는 0이라 이번 턴 에테르(4)와 canPlay는 reload와 상관없다 — 거름만 p.reload를 본다.
        //   핸드가 1장이라 결정화(aiCrystalPlan — 핸드 2장 이하)는 없고, 남은 수가 그 유닛 하나라 점수(약 4.7 ± 0.9)가 문턱 0.8을 늘 넘는다.
        [Theory]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void AiPrep_UnitUpkeepFilter_UsesReload(int reload, bool placed)
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "A1", cards = new OrderedMap<string, int> { ["A1-21"] = 30 }, isAI = true, ai = JsNullable<string>.Of("normal") };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 7, verify = true, p0 = side, p1 = side.Clone() });
            m.turn = 3; m.attacker = 0; m.phase = "atkPrep";
            var p = m.players[0];
            var old = MatchFlow.MkInst(m, "A1-21");
            old.item = JsNullable<ItemInst>.Null; old.summoned = 2; Engine.ResetTurn(D, old, true, new MatchRules());
            p.field = new List<CardInst> { old, null, null, null, null };
            var card = MatchFlow.MkInst(m, "A1-21");
            p.hand = new List<CardInst> { card };
            p.crystals = new List<string> { "A1-21", "A1-21", "A1-21", "A1-21", "A1-21" };
            p.crysBank = 0; p.reloadNow = 0; p.bonusNow = 0; p.upkeepNow = 1; p.spent = 0; p.reload = reload;
            Assert.Equal(1, MatchFlow.UpkeepOf(m, p));
            Assert.Equal(4, MatchFlow.Ether(m, p));
            Assert.Null(MatchFlow.CanPlay(m, p, D.CARDS["A1-21"]));   // 거름 말고는 낼 수 있다

            AiNormal.AiPrep(m, p);

            if (placed) { Assert.Empty(p.hand); Assert.Contains(card, p.field); }
            else { Assert.Single(p.hand); Assert.DoesNotContain(card, p.field); }
        }

        // hardInsert(f, it, at) — aihard.js 160 `const xs = f.filter(Boolean); xs.splice(at, 0, it); return xs.concat(Array(RULES.slots - xs.length).fill(null));`
        //   카드만 모아 at번째에 끼우고 빈 칸은 뒤로(새 배열). splice는 at이 길이를 넘으면 맨 뒤에 넣는다. 카드가 칸보다 많으면 Array(음수) — RangeError.
        //   정답 판에서는 at ≤ 카드 수이고 canPlay가 빈 칸을 보아 넘칠 일이 없어, 그 두 갈래는 코드에서 읽은 경우로
        [Fact]
        public void HardInsert_PacksInsertsAndPads()
        {
            var D = TestData.Load();
            Func<int, CardInst> U = n => new CardInst { uid = n, id = "B1-02" };
            CardInst a = U(1), b = U(2), x = U(9);
            var f = new List<CardInst> { a, null, b, null, null };
            var r = AiHard.HardInsert(D, f, x, 1);
            Assert.Equal(new[] { a, x, b, null, null }, r);
            Assert.NotSame(f, r);
            Assert.Equal(new[] { a, null, b, null, null }, f);                               // 받은 전장은 그대로
            Assert.Equal(new[] { x, a, b, null, null }, AiHard.HardInsert(D, f, x, 0));
            Assert.Equal(new[] { a, b, x, null, null }, AiHard.HardInsert(D, f, x, 7));     // splice(7, 0, x) — 길이를 넘으면 맨 뒤
            var full = new List<CardInst> { U(1), U(2), U(3), U(4), U(5) };
            Assert.Throws<InvalidOperationException>(() => AiHard.HardInsert(D, full, x, 2)); // 여섯 장 — JS RangeError
        }

        // hardApply의 "move"(aihard.js 152–155: `const f = p.field; p.field = moveField(f, a.from, a.to); return () => { p.field = f; };`) —
        //   hardOptions(172–190)는 move 수를 만들지 않아 정답 판이 닿지 않는다. 되돌리면 같은 배열(참조)로 돌아온다. 모르는 kind는 아무것도 하지 않는다(156)
        [Fact]
        public void HardApply_Move_UsesMoveFieldAndRestoresArray()
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "B1", cards = new OrderedMap<string, int> { ["B1-02"] = 30 }, isAI = true, ai = JsNullable<string>.Of("hard") };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 3, verify = true, p0 = side, p1 = side.Clone() });
            var p = m.players[0];
            CardInst a = MatchFlow.MkInst(m, "B1-02"), b = MatchFlow.MkInst(m, "B1-05"), c = MatchFlow.MkInst(m, "B1-08");
            var f0 = new List<CardInst> { a, b, c, null, null };
            p.field = f0;
            var undo = AiHard.HardApply(m, p, new HardOpt { kind = "move", from = 0, to = 2 }, m.rules);
            Assert.Equal(new[] { b, c, a, null, null }, p.field);                           // 카드가 있는 칸이면 끼워 넣고 사이가 밀린다(moveField 256–262)
            Assert.Equal(new[] { a, b, c, null, null }, f0);
            undo();
            Assert.Same(f0, p.field);
            AiHard.HardApply(m, p, new HardOpt { kind = "other" }, m.rules)();
            Assert.Same(f0, p.field);
        }

        // AiNormal · AiHard의 Reflip = MatchFlow.AiWantsReflip(game.js coinClash 1977–2019 — 컴퓨터의 다시 던지기 판단은 '보통' · '어려움'이 같다,
        //   aihard.js에는 따로 없다) — 헤드리스는 컴퓨터에게 묻지 않아(R13) 정답 판이 덮지 못한다
        [Theory]
        [InlineData("normal")]
        [InlineData("hard")]
        public void Reflip_IsAiWantsReflip(string level)
        {
            var D = TestData.Load();
            var side = new SideCfg { name = "P", group = "B1", cards = new OrderedMap<string, int> { ["B1-02"] = 30 }, isAI = true, ai = JsNullable<string>.Of(level) };
            var m = MatchFlow.Start(D, new MatchCfg { mode = "ai", seed = 12345, verify = true, p0 = side, p1 = side.Clone() });
            var p = m.players[0];
            p.crystals = new List<string> { "B1-02" };   // 에테르 1
            var tails = new CoinGroup { g = 0, heads = false, p = 0.5, parts = new List<CoinPart> { new CoinPart { st = "a", v = 2 } } };
            var ask = new CoinAsk { turn = m.turn, n = 1, uid = 1, idx = 0, who = "a", groups = new List<CoinGroup> { tails }, kept = false };
            var ai = Computer(side);
            Assert.IsType(level == "hard" ? typeof(AiHard) : typeof(AiNormal), ai);
            Assert.True(ai.Reflip(m, p, ask));            // + 동전 뒷면(손해) · 확률 0.5 · 에테르 1
            ask.kept = true;
            Assert.False(ai.Reflip(m, p, ask));           // 정해진 방어 코인은 다시 던질 수 없다(1977)
            ask.kept = false; p.crystals.Clear();
            Assert.False(ai.Reflip(m, p, ask));           // 에테르 0(1675 canReflip)
        }
    }
}
