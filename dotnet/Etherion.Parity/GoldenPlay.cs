using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Parity
{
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
        readonly bool withReason;
        int k;

        // 정답의 result에 reason 열쇠가 있으면(짠 판 — crafted.js가 나가기 · 생명 0 …의 글을 남긴다) C#의 result에도 reason을 넣어 견준다
        public Checker(GoldenMatch g) { this.g = g; withReason = g.result != null && RawJson.Members(g.result, 0).Any(x => x.key == "reason"); }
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
            if (withReason) r["reason"] = m.reason;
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
                if (e.t == "look") { Look(m, p); continue; }
                if (e.t == "surrender")
                {
                    MatchFlow.Surrender(m, p.idx);   // 모드 ai의 나간 쪽은 늘 0번(game.js 5000) — 정답이 그 자리를 주었다
                    chk.Emit("surrender", ("state", S(m)), ("who", Checker.N(p.idx)));
                    return;                          // Headless가 판이 끝난 것을 보고 멈춘다(game.js 985)
                }
                if (e.refused)
                {
                    // 둘 수 없는 수(짠 판): C#도 거절하고 판이 그대로여야 한다. why = canPlay 글(actPlace · actEquip이고 그 카드가 핸드에 있을 때)
                    var before = S(m);
                    if (Act(m, p, e.fn, e.a))
                        throw new DivergedException(new Divergence { step = chk.Next, path = "timeline[" + chk.Next + "]." + e.fn, expected = "false (JS refused the move)", actual = "true (C# accepted it)" });
                    var fields = new List<(string, string)> { ("a", Canon.WriteValue(e.a)), ("fn", Canon.WriteValue(e.fn)), ("ok", "false"), ("state", S(m)), ("who", Checker.N(p.idx)) };
                    var why = Why(m, p, e);
                    if (why.has) fields.Add(("why", Canon.WriteValue(why.text)));
                    if (!string.Equals(before, S(m), StringComparison.Ordinal))
                        throw new DivergedException(new Divergence { step = chk.Next, path = "timeline[" + chk.Next + "].state", expected = "(unchanged — the move was refused)", actual = "C# changed the match" });
                    chk.Emit("act", fields.ToArray());
                    continue;
                }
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

        // 짠 판 look: 보는 사람 v(0 · 1)마다 eyeOpen · 가린 마법(spellHidden — 두 전장, 칸 차례) · 전장의 마법(편마다) — crafted.js __look과 같은 꼴
        void Look(Match m, Player p)
        {
            var eye = new List<bool>(); var hid = new List<List<int>> { new List<int>(), new List<int>() };
            var spells = m.players.Select(pl => pl.field.Where(it => it != null && Engine.IsSpell(m.D, it)).Select(it => it.uid).ToList()).ToList();
            for (int v = 0; v < 2; v++)
            {
                eye.Add(MatchFlow.EyeOpen(m, v));
                foreach (var pl in m.players) foreach (var it in pl.field) if (it != null && MatchFlow.SpellHidden(m, it, pl, v)) hid[v].Add(it.uid);
            }
            chk.Emit("look", ("eye", Canon.WriteValue(eye)), ("hid", Canon.WriteValue(hid)), ("spells", Canon.WriteValue(spells)), ("who", Checker.N(p.idx)));
        }

        // crafted.js hooks.refused: actPlace · actEquip이고 a[0] uid가 핸드에 있으면 canPlay(p, C(카드)) — 아니면 열쇠 없음
        static (bool has, string text) Why(Match m, Player p, GoldenMove e)
        {
            if (e.fn != "actPlace" && e.fn != "actEquip") return (false, null);
            if (e.a.Count == 0 || e.a[0] == null) return (false, null);
            int uid = GoldenMatch.Int(e.a[0], e.fn);
            var it = p.hand.Find(x => x.uid == uid);
            if (it == null) return (false, null);
            return (true, MatchFlow.CanPlay(m, p, Engine.C(m.D, it)));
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

    // 컴퓨터 쪽 수를 지켜보는 감싸개: 멀리건을 두었으면 mull 사건을 Checker에 넘긴다.
    //   기록기는 actMulligan을 감싸 컴퓨터의 멀리건도 남긴다(tools/oracle/record.js 85 — u는 넘긴 uid, 핸드 차례).
    //   C#의 컴퓨터는 판만 받고(R29) 이것은 둔 뒤의 핸드만 본다: 핸드에서 빠진 uid(핸드 차례)가 u다 — 새로 뽑은 카드는 새 uid라 겹치지 않는다.
    public sealed class AiTap : IMoveSource
    {
        readonly IMoveSource ai;
        readonly Checker chk;

        public AiTap(IMoveSource ai, Checker chk) { this.ai = ai; this.chk = chk; }

        public void Mulligan(Match m, Player p)
        {
            var before = p.hand.Select(it => it.uid).ToList();
            ai.Mulligan(m, p);
            var left = new HashSet<int>(p.hand.Select(it => it.uid));
            var u = before.Where(x => !left.Contains(x)).ToList();
            if (u.Count > 0) chk.Emit("mull", ("state", Canon.Write(m)), ("u", Canon.WriteValue(u)), ("who", Checker.N(p.idx)));
        }

        public void Prep(Match m, Player p) { ai.Prep(m, p); }

        public bool Reflip(Match m, Player p, CoinAsk ask) { return ai.Reflip(m, p, ask); }
    }

    // 정답 판을 C#으로 둔다(판 시험 · 컴퓨터 시험 · 도구 parity가 같이 쓴다)
    public static class GoldenPlay
    {
        // 컴퓨터 쪽 수: game.js 937 · 978 `p.ai === "hard" ? …Hard : …` — mkPlayer(78) cfg.ai || "normal".
        //   어려움은 생성자 기본 횟수(HARD.sims 10 — 기록기의 헤드리스 · 검산 판과 같다)
        public static IMoveSource Computer(SideCfg s)
        {
            var ai = s.ai.HasValue && !string.IsNullOrEmpty(s.ai.Value) ? s.ai.Value : "normal";
            return ai == "hard" ? (IMoveSource)new AiHard() : new AiNormal();
        }

        // 정답 판 하나를 C#으로 둔다 — 사건마다 그 자리에서 견주고, 처음 갈라진 곳에서 DivergedException
        public static Match Play(GameData D, GoldenMatch g) { return Play(D, g, null); }

        // ai: 컴퓨터 쪽(isAI)의 수를 두는 것(그 쪽 설정 → IMoveSource). 사람 쪽은 정답의 수(GoldenMoves).
        //   컴퓨터 쪽은 AiTap으로 감싸 멀리건을 사건으로 넘긴다. 준비를 마친 판은 Headless가 알리는 "ai" 때 견준다.
        public static Match Play(GameData D, GoldenMatch g, Func<SideCfg, IMoveSource> ai) { return Play(D, g, ai, null); }

        // cov: 이 판의 덮개를 센다(전투마다 · 판이 끝난 뒤 계략 마법). 판이 갈라지면 던지므로 부르는 쪽은 통과한 판의 것만 더한다
        public static Match Play(GameData D, GoldenMatch g, Func<SideCfg, IMoveSource> ai, Coverage cov)
        {
            var chk = new Checker(g);
            var moves = new GoldenMoves(g.Moves(), chk);
            Func<SideCfg, IMoveSource> src = s =>
            {
                if (s.isAI != true) return moves;
                if (ai == null) throw new InvalidOperationException("golden match " + g.id + " has a computer side but no ai source was given");
                return new AiTap(ai(s), chk);
            };
            var m = Headless.Play(D, g.Cfg(), src(g.p0), src(g.p1), (mm, ev) =>
            {
                switch (ev.t)
                {
                    case "start": chk.Emit("start", ("state", Canon.Write(mm))); break;
                    case "ai": chk.Emit("ai", ("state", Canon.Write(mm)), ("who", Checker.N(ev.who))); break;
                    case "combat":
                        if (cov != null) cov.Combat(D, ev.combat);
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
            if (cov != null) cov.Hands(m);
            return m;
        }

        // matches 파일에서 set이 sets에 든 판 가운데 pick이 참인 것을 모두 play로 둔다 — set마다 Report(sets 차례). 파일은 한 번만 읽는다.
        //   판 하나가 던지면 그 판의 실패(DivergedException은 그 자리, 다른 예외는 형 · 글 · 맨 위 틀) — 전체를 멈추지 않는다.
        public static List<Report> Run(GameData D, string file, IReadOnlyList<string> sets, Func<GoldenMatch, bool> pick, Func<GameData, GoldenMatch, Match> play)
        {
            return Run(D, GoldenReader.Matches(file), file, sets, pick, (d, g, c) => play(d, g), 1, null);
        }

        // threads > 1이면 판 여럿을 함께 둔다(Par.Ordered — Report는 threads와 상관없이 같다).
        //   cov가 있으면 판마다 새 Coverage를 play에 넘기고, 통과한 판의 것만 cov에 더한다(도구 parity — R10)
        //   lines: 파일의 줄(GoldenReader.Matches(file)) — 부르는 쪽이 감싸 set마다 줄 수를 셀 수 있다(도구 parity: 모르는 set이 없는지)
        public static List<Report> Run(GameData D, IEnumerable<GoldenLine> lines, string file, IReadOnlyList<string> sets, Func<GoldenMatch, bool> pick, Func<GameData, GoldenMatch, Coverage, Match> play, int threads, Coverage cov)
        {
            var golden = GoldenReader.Dir + " (" + GoldenReader.Source + ")";
            var reports = sets.Select(s => new Report { file = file + " · set " + s, golden = golden }).ToList();
            Par.Ordered(lines, threads, gl =>
            {
                int i = -1;
                for (int k = 0; k < sets.Count; k++) if (sets[k] == gl.set) i = k;
                if (i < 0) return (i: -1, id: (string)null, d: (Divergence)null, c: (Coverage)null);
                var g = GoldenMatch.Read(gl.json);
                if (!pick(g)) return (i: -1, id: (string)null, d: (Divergence)null, c: (Coverage)null);
                var one = cov != null ? new Coverage() : null;
                Divergence d = null;
                try { play(D, g, one); }
                catch (DivergedException ex) { d = ex.d; }
                catch (Exception ex) { d = new Divergence { step = -1, path = "exception", expected = "", actual = ex.GetType().Name + ": " + ex.Message + " @ " + Top(ex) }; }
                return (i, id: g.id, d, c: one);
            }, x =>
            {
                if (x.i < 0) return;
                var r = reports[x.i];
                r.total++;
                if (x.d == null) { r.passed++; if (cov != null) cov.Add(x.c); return; }
                r.failedCount++;
                if (r.failed.Count < Report.Keep) r.failed.Add((x.id, x.d));
            });
            return reports;
        }

        static string Top(Exception ex)
        {
            var st = ex.StackTrace ?? "";
            var first = st.Split('\n').FirstOrDefault(l => l.Contains("Etherion.Core.") && !l.Contains("Tests.")) ?? st.Split('\n').FirstOrDefault() ?? "";
            return first.Trim();
        }

        // 실패 글: 처음 갈라진 판 · 자리 + Report
        public static string Why(Report r)
        {
            var head = r.failed.Count > 0 ? "first divergence: " + r.failed[0].id + " @ " + r.failed[0].d.path + "\n" : "";
            return head + r;
        }
    }
}
