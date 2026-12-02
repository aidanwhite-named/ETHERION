using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Etherion.Core.Tests.ParityKit;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    // canon JSON 글을 나무로 만들지 않고 값의 경계만 찾는다 — 큰 matches 줄의 state · steps는 원문 조각 그대로 견준다
    // (정답 줄은 canon이라 조각 = 그 값의 canon 글).
    public static class RawJson
    {
        // s[i]에서 시작하는 값 하나의 끝(바로 다음 글자 자리)
        public static int Skip(string s, int i)
        {
            char c = s[i];
            if (c == '"')
            {
                for (i++; s[i] != '"'; i++) if (s[i] == '\\') i++;
                return i + 1;
            }
            if (c == '{' || c == '[')
            {
                int depth = 0;
                for (; i < s.Length; i++)
                {
                    char x = s[i];
                    if (x == '"') { i = Skip(s, i) - 1; continue; }
                    if (x == '{' || x == '[') depth++;
                    else if (x == '}' || x == ']') { depth--; if (depth == 0) return i + 1; }
                }
                throw new InvalidDataException("unterminated JSON value");
            }
            while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']') i++;
            return i;
        }

        // s[at] == '{' — 열쇠마다 값의 [시작, 끝)
        public static List<(string key, int start, int end)> Members(string s, int at)
        {
            var r = new List<(string, int, int)>();
            if (s[at] != '{') throw new InvalidDataException("not a JSON object at " + at);
            int i = at + 1;
            if (s[i] == '}') return r;
            for (;;)
            {
                int k0 = i; i = Skip(s, i);
                var key = (string)TestJson.Parse(s.Substring(k0, i - k0));
                if (s[i] != ':') throw new InvalidDataException("':' expected at " + i);
                int v0 = ++i; i = Skip(s, i);
                r.Add((key, v0, i));
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') return r;
                throw new InvalidDataException("',' or '}' expected at " + i);
            }
        }

        // s[at] == '[' — 원소마다 [시작, 끝)
        public static List<(int start, int end)> Elements(string s, int at)
        {
            var r = new List<(int, int)>();
            if (s[at] != '[') throw new InvalidDataException("not a JSON array at " + at);
            int i = at + 1;
            if (s[i] == ']') return r;
            for (;;)
            {
                int v0 = i; i = Skip(s, i);
                r.Add((v0, i));
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') return r;
                throw new InvalidDataException("',' or ']' expected at " + i);
            }
        }
    }

    // 정답 사건 하나: 열쇠 → 원문 값(state · steps는 답, 나머지는 물음)
    public sealed class GoldenEv
    {
        public string raw;
        public OrderedMap<string, string> members = new OrderedMap<string, string>();
        public string t;

        public object Q(string k) { return members.ContainsKey(k) ? TestJson.Parse(members[k]) : null; }
    }

    // 물음만 남긴 사람 쪽 수(R29: GoldenMoves는 state · steps · result를 보지 않는다)
    public sealed class GoldenMove
    {
        public string t, fn;
        public int who = -1, p = -1, turn, n, uid, idx;
        public List<object> a;
        public List<int> u, hand;
    }

    public sealed class GoldenMatch
    {
        public string id, set;
        public long seed;
        public bool verify;
        public SideCfg p0, p1;
        public List<GoldenEv> timeline = new List<GoldenEv>();
        public string result;       // 답(원문)

        public static GoldenMatch Read(string line)
        {
            var g = new GoldenMatch();
            foreach (var (k, s, e) in RawJson.Members(line, 0))
            {
                var raw = line.Substring(s, e - s);
                switch (k)
                {
                    case "id": g.id = (string)TestJson.Parse(raw); break;
                    case "set": g.set = (string)TestJson.Parse(raw); break;
                    case "seed": g.seed = Long((double)TestJson.Parse(raw), "seed"); break;
                    case "verify": g.verify = (bool)TestJson.Parse(raw); break;
                    case "p0": g.p0 = Side((OrderedMap<string, object>)TestJson.Parse(raw)); break;
                    case "p1": g.p1 = Side((OrderedMap<string, object>)TestJson.Parse(raw)); break;
                    case "result": g.result = raw; break;
                    case "timeline":
                        foreach (var (es, ee) in RawJson.Elements(line, s))
                        {
                            var ev = new GoldenEv { raw = line.Substring(es, ee - es) };
                            foreach (var (ek, vs, ve) in RawJson.Members(line, es)) ev.members[ek] = line.Substring(vs, ve - vs);
                            ev.t = (string)ev.Q("t");
                            g.timeline.Add(ev);
                        }
                        break;
                    default: throw new InvalidDataException("matches line: unknown key " + k);
                }
            }
            return g;
        }

        static SideCfg Side(OrderedMap<string, object> o)
        {
            var cards = new OrderedMap<string, int>();
            foreach (List<object> pair in (List<object>)o["cards"]) cards[(string)pair[0]] = Int(pair[1], "cards");
            return new SideCfg
            {
                name = (string)o["name"], group = (string)o["group"], cards = cards, isAI = (bool)o["isAI"],
                ai = o["ai"] == null ? JsNullable<string>.Null : JsNullable<string>.Of((string)o["ai"]),
            };
        }

        public static int Int(object v, string what)
        {
            var d = (double)v;
            if (d != Math.Floor(d)) throw new InvalidDataException(what + " is not an integer");
            return JsMath.ToInt32(d);
        }

        static long Long(double d, string what)
        {
            if (d != Math.Floor(d) || d < 0 || d > 4294967295.0) throw new InvalidDataException(what + " is not a uint32");
            return (long)d;   // js-ok: 위에서 정수 · 범위를 보았다
        }

        // 기록기 playMatch의 cfg(tools/oracle/record.js 161) — replay · replayAll은 JS가 [](봇이 사람 쪽을 둔다)이지만 C#은 GoldenMoves가 둔다
        public MatchCfg Cfg()
        {
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = verify, p0 = p0.Clone(), p1 = p1.Clone() };
        }

        // 사람 쪽 수만(record.js scriptDeciders와 같은 거름)
        public List<GoldenMove> Moves()
        {
            Func<int, bool> human = i => (i == 0 ? p0 : p1).isAI != true;
            var q = new List<GoldenMove>();
            foreach (var e in timeline)
            {
                var m = new GoldenMove { t = e.t };
                if (e.t == "mull" || e.t == "act" || e.t == "order" || e.t == "ready")
                {
                    m.who = Int(e.Q("who"), "who");
                    if (!human(m.who)) continue;
                    if (e.t == "mull") m.u = ((List<object>)e.Q("u")).Select(x => Int(x, "u")).ToList();
                    if (e.t == "order") m.hand = ((List<object>)e.Q("hand")).Select(x => Int(x, "hand")).ToList();
                    if (e.t == "act") { m.fn = (string)e.Q("fn"); m.a = (List<object>)e.Q("a"); }
                    q.Add(m);
                }
                else if (e.t == "coin")
                {
                    m.p = Int(e.Q("p"), "p");
                    if (!human(m.p)) continue;
                    m.turn = Int(e.Q("turn"), "turn"); m.n = Int(e.Q("n"), "n"); m.uid = Int(e.Q("uid"), "uid"); m.idx = Int(e.Q("idx"), "idx");
                    q.Add(m);
                }
            }
            return q;
        }
    }

    // 정답과 처음 갈라진 자리를 들고 판을 멈춘다
    public sealed class DivergedException : Exception
    {
        public readonly Divergence d;
        public DivergedException(Divergence d) : base(d.ToString()) { this.d = d; }
    }

    // C#이 낸 사건을 정답 timeline과 차례로 견준다(사건마다 그 자리에서 — 처음 다른 곳에서 던진다)
    public sealed class Checker
    {
        readonly GoldenMatch g;
        int k;

        public Checker(GoldenMatch g) { this.g = g; }
        public int Next { get { return k; } }

        public static string N(int v) { return Canon.WriteValue(v); }

        public void Emit(string t, params (string key, string raw)[] fields)
        {
            if (k >= g.timeline.Count)
                throw new DivergedException(new Divergence { step = k, path = "timeline[" + k + "]", expected = StepDiff.None, actual = t });
            var e = g.timeline[k];
            var all = fields.Concat(new[] { ("t", Canon.WriteValue(t)) }).ToList();
            JsSort.Stable(all, (x, y) => string.CompareOrdinal(x.Item1, y.Item1));
            var sb = new StringBuilder("{");
            for (int i = 0; i < all.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Canon.WriteValue(all[i].Item1)).Append(':').Append(all[i].Item2); }
            sb.Append('}');
            if (!string.Equals(sb.ToString(), e.raw, StringComparison.Ordinal)) throw new DivergedException(Diff(k, e, all));
            k++;
        }

        static Divergence Diff(int k, GoldenEv e, List<(string key, string raw)> act)
        {
            var root = "timeline[" + k + "]";
            var am = new OrderedMap<string, string>();
            foreach (var (key, raw) in act) am[key] = raw;
            // t부터 — 사건 종류가 다르면 나머지는 견줄 뜻이 없다
            if (!am.ContainsKey("t") || !e.members.ContainsKey("t") || am["t"] != e.members["t"])
                return new Divergence { step = k, path = root + ".t", expected = e.members.ContainsKey("t") ? e.members["t"] : StepDiff.Absent, actual = am.ContainsKey("t") ? am["t"] : StepDiff.Absent };
            var keys = e.members.Select(x => x.Key).Union(am.Select(x => x.Key)).OrderBy(x => x, StringComparer.Ordinal);
            foreach (var key in keys)
            {
                var path = root + "." + key;
                bool he = e.members.ContainsKey(key), ha = am.ContainsKey(key);
                if (!he || !ha) return new Divergence { step = k, path = path, expected = he ? e.members[key] : StepDiff.Absent, actual = ha ? am[key] : StepDiff.Absent };
                string ex = e.members[key], ac = am[key];
                if (string.Equals(ex, ac, StringComparison.Ordinal)) continue;
                if (key == "state") return StepDiff.Inside(k, path, ex, ac);
                if (key == "steps")
                {
                    var d = StepDiff.First(Split(ex), Split(ac));
                    if (d != null) { d.path = root + "." + d.path; d.step = k; return d; }
                }
                return new Divergence { step = k, path = path, expected = ex, actual = ac };
            }
            return new Divergence { step = k, path = root, expected = e.raw, actual = "(same members, different text)" };
        }

        static List<string> Split(string arr) { return RawJson.Elements(arr, 0).Select(x => arr.Substring(x.start, x.end - x.start)).ToList(); }

        // 판이 끝난 뒤: 사건 수 · result
        public void Done(Match m)
        {
            if (k != g.timeline.Count)
                throw new DivergedException(new Divergence { step = k, path = "timeline[" + k + "]", expected = g.timeline[k].raw.Length > 300 ? g.timeline[k].t : g.timeline[k].raw, actual = StepDiff.None });
            var r = new OrderedMap<string, object>();
            r["winner"] = m.winner; r["turn"] = m.turn; r["broken"] = m.broken; r["kills"] = m.kills.ToList();
            var got = Canon.WriteValue(r);
            if (!string.Equals(got, g.result, StringComparison.Ordinal))
                throw new DivergedException(StepDiff.Inside(k, "result", g.result, got) ?? new Divergence { step = k, path = "result", expected = g.result, actual = got });
        }
    }

    // 시험용 수: 정답 timeline의 사람 쪽 수를 그대로 둔다(record.js scriptDeciders와 같음 — 두 쪽이 한 줄을 차례로 읽는다).
    // 둔 수는 그 자리에서 Checker에 사건으로 넘긴다(state = 그 수를 둔 뒤의 판).
    public sealed class GoldenMoves : IMoveSource
    {
        readonly List<GoldenMove> q;
        readonly Checker chk;
        int at;

        public GoldenMoves(List<GoldenMove> q, Checker chk) { this.q = q; this.chk = chk; }
        public int Left { get { return q.Count - at; } }

        static string S(Match m) { return Canon.Write(m); }

        public void Mulligan(Match m, Player p)
        {
            var e = at < q.Count ? q[at] : null;
            if (e == null || e.t != "mull" || e.who != p.idx) return;
            at++;
            MatchFlow.Mulligan(m, p, e.u);
            chk.Emit("mull", ("state", S(m)), ("u", Canon.WriteValue(e.u)), ("who", Checker.N(p.idx)));
        }

        public void Prep(Match m, Player p)
        {
            for (;;)
            {
                var e = at < q.Count ? q[at] : null;
                at++;
                if (e == null || e.who != p.idx || e.t == "mull" || e.t == "coin")
                    throw new DivergedException(new Divergence { step = chk.Next, path = "timeline[" + chk.Next + "]", expected = e == null ? StepDiff.None : e.t + "/" + (e.who >= 0 ? e.who : e.p), actual = "prep of player " + p.idx });
                if (e.t == "ready") { chk.Emit("ready", ("who", Checker.N(p.idx))); return; }
                if (e.t == "order")
                {
                    MatchFlow.Reorder(m, p, e.hand);
                    chk.Emit("order", ("hand", Canon.WriteValue(e.hand)), ("state", S(m)), ("who", Checker.N(p.idx)));
                    continue;
                }
                if (!Act(m, p, e.fn, e.a))
                    throw new DivergedException(new Divergence { step = chk.Next, path = "timeline[" + chk.Next + "]." + e.fn, expected = "true", actual = "false (C# refused the move)" });
                chk.Emit("act", ("a", Canon.WriteValue(e.a)), ("fn", Canon.WriteValue(e.fn)), ("state", S(m)), ("who", Checker.N(p.idx)));
            }
        }

        public bool Reflip(Match m, Player p, CoinAsk ask)
        {
            var e = at < q.Count ? q[at] : null;
            if (e == null || e.t != "coin" || e.p != p.idx || e.turn != ask.turn || e.n != ask.n || e.uid != ask.uid || e.idx != ask.idx) return false;
            at++;
            chk.Emit("coin", ("idx", Checker.N(e.idx)), ("n", Checker.N(e.n)), ("p", Checker.N(e.p)), ("turn", Checker.N(e.turn)), ("uid", Checker.N(e.uid)));
            return true;
        }

        // REPLAY_ACTS[fn](p, ...a) — 정답의 a는 정수 · null
        public static bool Act(Match m, Player p, string fn, List<object> a)
        {
            Func<int, int?> o = i => i < a.Count && a[i] != null ? GoldenMatch.Int(a[i], fn) : (int?)null;
            Func<int, int> n = i => o(i) ?? throw new InvalidDataException(fn + " argument " + i + " is missing");
            switch (fn)
            {
                case "actPlace": return MatchFlow.ActPlace(m, p, n(0), o(1));
                case "actEquip": return MatchFlow.ActEquip(m, p, n(0), n(1));
                case "actCrystal": return MatchFlow.ActCrystal(m, p, n(0));
                case "actBurnHand": return MatchFlow.ActBurnHand(m, p, n(0));
                case "actBurnField": return MatchFlow.ActBurnField(m, p, n(0));
                case "actMove": return MatchFlow.ActMove(m, p, n(0), n(1));
                case "actShuffle": return MatchFlow.ActShuffle(m, p);
            }
            throw new InvalidDataException("unknown act " + fn);
        }
    }

    public class MatchParityTests
    {
        readonly ITestOutputHelper _out;
        public MatchParityTests(ITestOutputHelper output) { _out = output; }

        static string MatchesFile { get { return GoldenReader.PathOf("matches.jsonl.gz"); } }

        // 정답 판 하나를 C#으로 둔다 — 사건마다 그 자리에서 견주고, 처음 갈라진 곳에서 DivergedException
        public static Match Play(GameData D, GoldenMatch g)
        {
            var chk = new Checker(g);
            var moves = new GoldenMoves(g.Moves(), chk);
            var m = Headless.Play(D, g.Cfg(), moves, moves, (mm, ev) =>
            {
                switch (ev.t)
                {
                    case "start": chk.Emit("start", ("state", Canon.Write(mm))); break;
                    case "ai": chk.Emit("ai", ("state", Canon.Write(mm)), ("who", Checker.N(ev.who))); break;
                    case "combat":
                        chk.Emit("combat", ("seed", Canon.WriteValue(ev.combat.seed)), ("state", Canon.Write(mm)),
                            ("steps", "[" + string.Join(",", ev.combat.steps.Select(s => Canon.Write(s))) + "]"), ("turn", Checker.N(ev.turn)));
                        break;
                    case "end": chk.Emit("end", ("state", Canon.Write(mm))); break;
                    default: throw new InvalidOperationException("unknown headless event " + ev.t);
                }
            });
            if (moves.Left != 0)
                throw new DivergedException(new Divergence { step = chk.Next, path = "moves", expected = "0 left", actual = moves.Left + " human moves left" });
            chk.Done(m);
            return m;
        }

        Report RunMatches(Func<GoldenMatch, bool> pick)
        {
            var D = TestData.Load();
            var r = new Report { file = MatchesFile, golden = GoldenReader.Dir + " (" + GoldenReader.Source + ")" };
            var sw = Stopwatch.StartNew();
            foreach (var gl in GoldenReader.Matches(MatchesFile))
            {
                if (gl.set != "botbot") continue;
                var g = GoldenMatch.Read(gl.json);
                if (!pick(g)) continue;
                r.total++;
                Divergence d = null;
                try { Play(D, g); }
                catch (DivergedException ex) { d = ex.d; }
                catch (Exception ex) { d = new Divergence { step = -1, path = "exception", expected = "", actual = ex.GetType().Name + ": " + ex.Message + " @ " + Top(ex) }; }
                if (d == null) { r.passed++; continue; }
                r.failedCount++;
                if (r.failed.Count < Report.Keep) r.failed.Add((g.id, d));
            }
            sw.Stop();
            _out.WriteLine(r + "\nruntime " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            return r;
        }

        static string Top(Exception ex)
        {
            var st = ex.StackTrace ?? "";
            var first = st.Split('\n').FirstOrDefault(l => l.Contains("Etherion.Core.") && !l.Contains("Tests.")) ?? st.Split('\n').FirstOrDefault() ?? "";
            return first.Trim();
        }

        static string Why(Report r)
        {
            var head = r.failed.Count > 0 ? "first divergence: " + r.failed[0].id + " @ " + r.failed[0].d.path + "\n" : "";
            return head + r;
        }

        static bool HasCoin(GoldenMatch g) { return g.timeline.Any(e => e.t == "coin"); }

        // botbot 판 모두: 사건마다 state · 전투마다 steps · 끝의 result가 정답과 같다
        [Fact]
        public void Matches_BotVsBot_MatchGolden()
        {
            var r = RunMatches(g => true);
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
        }

        // 그 가운데 코인 다시 던지기(coin 사건)가 있는 판만
        [Fact]
        public void Matches_WithReflip_MatchGolden()
        {
            var r = RunMatches(HasCoin);
            Assert.True(r.failedCount == 0, Why(r));
            Assert.True(r.passed >= 1, Why(r));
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
            var st = (OrderedMap<string, object>)TestJson.Parse(found.timeline[0].members["state"]);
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
            var m1 = Play(D, g);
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

            // order 줄이 실제로 쓰였다: 빼고 다시 두면 마지막 판이 다르다
            var cut = g.Cfg();
            cut.replay = m1.vlog.Where(e => e.fn != "order").Select(e => e.Clone()).ToList();
            cut.replayAll = m1.vlog.Where(e => e.fn != "order").Select(e => e.Clone()).ToList();
            var m3 = Headless.Play(D, cut, null, null);
            Assert.NotEqual(Canon.Write(m1), Canon.Write(m3));
            _out.WriteLine(g.id + ": vlog " + m1.vlog.Count + " entries (" + m1.vlog.Count(e => e.fn == "order") + " order) — replay equal");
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
