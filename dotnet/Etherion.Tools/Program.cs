using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Parity;

namespace Etherion.Tools
{
    // dotnet run --project dotnet/Etherion.Tools -c Release -- <명령>
    //   parity  같음 문턱(Task 17): 정답 묶음 전체를 C#으로 돌려 묶음마다 total / passed / failed와 덮개(R10)를 찍는다 — 메타 규칙(서버 계획 Task 12)까지
    //   parity meta  메타 규칙만(meta.jsonl.gz)
    //   sim     두 덱 승률(tools/balance/rr.js의 기본 기능 — 컴퓨터끼리)
    public static class Program
    {
        public const string Usage =
@"쓰는 법: dotnet run --project dotnet/Etherion.Tools -c Release -- <명령>

  parity [--golden <폴더>] [--jobs n] [--no-threshold]
      정답 묶음을 C#으로 모두 돌려 묶음마다 total / passed / failed를 찍는다(사건 · 걸음마다 견줌 — 테스트와 같은 틀 Etherion.Parity).
        fights(전투) · matches(판: botbot · botnormal · normal · hard) · aideck(컴퓨터 덱 · 덱 점수) · online(서버 판)
        + 짠 전투 · 짠 판(tools/oracle/golden/crafted — --golden과 상관없이 늘)
      덮개(R10): C#이 실제로 둔 판(matches, 통과한 판만)에서 활성 카드 689장 · 활성 카드가 쓰는 SPELL_OPS op 68개를 다시 센다.
      문턱: 모든 묶음 failed 0, 판(matches) ≥ 10,000, 덮개 689 / 68(코드에 못 박은 수) — 넘으면 마지막 줄 PARITY OK(종료 코드 0), 아니면 PARITY FAILED(1).
        늘(--no-threshold여도): 짠 전투 · 짠 판의 줄 수 = spec 수(specs.json · match-specs.json), 활성 카드 689 · 부를 수 있는 op 68.
      기준 지킴(R47): js · index.html · server · tools/balance/harness.js가 기준 커밋(b7deed93)과 다르면 PARITY FAILED: js changed since baseline …(1). git · .git이 없으면 건너뜀(그 줄을 찍는다).
      --golden <폴더>  정답 묶음 폴더(상대 길은 저장소 뿌리에서). 없으면 환경 변수 ETHERION_GOLDEN, 그것도 없으면 tools/oracle/golden(큰 묶음)
      --jobs n         함께 돌릴 갈래 수(기본 CPU 수). 결과는 갈래 수와 상관없이 같다(줄 차례로 모은다)
      --no-threshold   판 수 · 덮개 문턱은 찍기만(smoke 같은 작은 묶음) — failed 0과 위의 '늘'은 본다
      메타(서버 계획 Task 12): 같은 폴더의 meta.jsonl.gz(없으면 이 저장소의 tools/oracle/golden/meta.jsonl.gz)를 C# 메타 규칙(Runtime/Meta · MetaApi)으로
        다시 불러 돌려준 값 · db · 난수 수를 견준다. 문턱: 줄 1개 이상 · 건너뜀(옮기지 않은 fn) 0 · 어긋남 0. 통과하면 PARITY OK (meta N줄).

  parity meta [--golden <폴더>]
      메타 규칙만 견준다(위의 메타 문턱). 마지막 줄 PARITY OK (meta N줄) 또는 PARITY FAILED.

  sim <판 수> <A> <B> [normal|hard] [--seed s] [--jobs n]
      덱 A(0번)와 덱 B(1번)를 컴퓨터끼리(기본 normal — 둘 다 같은 수준) 판 수만큼 두고 승수를 찍는다(tools/balance/rr.js · tools/*/sim.js의 기본 기능).
        <A> · <B>: 깃발(B1 … A3 — 기본 덱 STARTER_DECKS) · 깃발:elite(정예 덱 HARD_DECKS) · 덱 JSON 파일 길([[id, n], …] — 깃발은 카드가 가장 많은 깃발)
      판 시드: 판 k(0부터)의 시드 = s + k(--seed 기본 1). 같은 인자면 늘 같은 판 · 같은 결과(--jobs와 상관없이).
        JS 도구(Math.random)와 달리 시드가 정해져 있다. 판 cfg = { mode: ""ai"", headless, seed, verify: true } — 어려움은 HARD.sims 10번 고정(정답 묶음과 같다).
      출력: wins A <a> · B <b> · draw <d> · games <n> …
";

        public static int Main(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);   // 한글 출력(Windows 콘솔 기본 코드 페이지가 아니게)
            return Run(args, Console.Out);
        }

        public static int Run(string[] args, TextWriter o)
        {
            try
            {
                if (args.Length == 0 || args[0] == "--help" || args[0] == "-h" || args[0] == "help") { o.Write(Usage); return args.Length == 0 ? 2 : 0; }
                switch (args[0])
                {
                    case "parity":
                        try { return Parity(args.Skip(1).ToArray(), o); }
                        catch (UsageException) { throw; }
                        catch (Exception e) { o.WriteLine(e.ToString()); o.WriteLine("PARITY FAILED: " + e.GetType().Name + ": " + e.Message); return 1; }   // 정답 줄을 읽지 못함 등 — 실패는 늘 1
                    case "sim": return Sim.Run(args.Skip(1).ToArray(), o);
                }
                throw new UsageException("모르는 명령 " + args[0]);
            }
            catch (UsageException e) { o.WriteLine(e.Message); o.WriteLine(); o.Write(Usage); return 2; }
        }

        public sealed class UsageException : Exception { public UsageException(string m) : base(m) { } }

        public static int IntArg(string[] a, ref int i, string name, int min)
        {
            if (i + 1 >= a.Length) throw new UsageException(name + " 뒤에 값이 없다");
            int v;
            if (!int.TryParse(a[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < min) throw new UsageException(name + " " + a[i] + ": " + min + " 이상의 정수가 아니다");
            return v;
        }

        static readonly string[] MatchSets = { "botbot", "botnormal", "normal", "hard" };
        const int MinMatches = 10000;
        // 덮개의 과녁(R10) — 데이터에서 다시 뽑기만 하지 않고 수를 못 박는다: 활성 카드(CARD_LIST) 689 · 활성 카드가 쓰는 SPELL_OPS 68(74 − 부를 수 없는 6).
        //   카드 데이터가 바뀌어 이 수가 달라지면 parity가 실패하고, 사람이 이 수와 README를 함께 고친다
        const int ActiveCardsWant = 689, ReachableOpsWant = 68;

        static int Parity(string[] a, TextWriter o)
        {
            string golden = null; int jobs = Environment.ProcessorCount; bool threshold = true; bool metaOnly = false;
            for (int i = 0; i < a.Length; i++)
            {
                if (i == 0 && a[i] == "meta") { metaOnly = true; continue; }
                if (a[i] == "--golden") { if (i + 1 >= a.Length) throw new UsageException("--golden 뒤에 폴더가 없다"); golden = a[++i]; }
                else if (a[i] == "--jobs") jobs = IntArg(a, ref i, "--jobs", 1);
                else if (a[i] == "--no-threshold") threshold = false;
                else throw new UsageException("parity: 모르는 인자 " + a[i]);
            }
            var root = RepoPaths.Root;
            string dir, source;
            if (golden != null) { (dir, _) = GoldenReader.Resolve(golden, root); source = "--golden"; }
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(GoldenReader.EnvVar))) (dir, source) = GoldenReader.Resolve(Environment.GetEnvironmentVariable(GoldenReader.EnvVar), root);
            else { dir = Path.Combine(root, "tools", "oracle", "golden"); source = "full"; }
            if (metaOnly)
            {
                var mwhy = new List<string>();
                int n = Meta(dir, o, mwhy);
                if (mwhy.Count > 0) { o.WriteLine("PARITY FAILED: " + string.Join(" · ", mwhy)); return 1; }
                o.WriteLine("PARITY OK (meta " + n + "줄)");
                return 0;
            }
            var need = new[] { "fights.jsonl.gz", "matches.jsonl.gz", "aideck.jsonl", "online.jsonl.gz" };
            foreach (var f in need)
                if (!File.Exists(Path.Combine(dir, f))) throw new UsageException("정답 묶음에 " + f + "가 없다: " + dir + " (큰 묶음은 node tools/oracle/record.js all --jobs 6 — tools/oracle/README.md)");

            var wall = Stopwatch.StartNew();
            var D = GameData.Load(RepoPaths.DataDir);
            string label = dir + " (" + source + ")";
            o.WriteLine("parity: golden " + label + " · jobs " + jobs);
            var baseline = BaselineGuard.Check();   // R47: 같음이 기댄 JS가 기준 그대로인가(시험 Baseline_JsUnchanged와 같은 검사)
            o.WriteLine(BaselineGuard.Describe(baseline));
            if (baseline.outcome == BaselineGuard.Outcome.Changed) o.WriteLine("  " + baseline.detail.Replace("\n", "\n  ") + "\n  " + BaselineGuard.Procedure);
            var rows = new List<(string name, Report r)>();
            void Row(string name, Func<Report> run)
            {
                var sw = Stopwatch.StartNew();
                var r = run();
                sw.Stop();
                rows.Add((name, r));
                o.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,-18} total {1,6} · passed {2,6} · failed {3,4} · skipped {4,3} · {5,7:0.0} s",
                    name, r.total, r.passed, r.failedCount, r.skipped, sw.Elapsed.TotalSeconds));
                foreach (var f in r.failed) o.WriteLine("    " + f.id + ": " + f.d);
                if (r.failedCount > r.failed.Count) o.WriteLine("    … " + (r.failedCount - r.failed.Count) + " more");
            }

            var crafted = RepoPaths.CraftedDir;
            Row("fights", () => ParityRun.FightsWithAfter(Path.Combine(dir, "fights.jsonl.gz"), line => FightCase.RunWithAfter(D, line), null, null, false, jobs));
            Row("fights:crafted", () => ParityRun.FightsWithAfter(Path.Combine(crafted, "fights.jsonl.gz"), line => FightCase.RunWithAfter(D, line), null, null, false, jobs));

            var cov = new Coverage();
            var seen = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var mfile = Path.Combine(dir, "matches.jsonl.gz");
            var sw0 = Stopwatch.StartNew();
            var lines = GoldenReader.Matches(mfile).Select(gl => { seen.TryGetValue(gl.set, out var n); seen[gl.set] = n + 1; return gl; });   // Par.Ordered가 한 갈래에서만 꺼낸다
            var mr = GoldenPlay.Run(D, lines, mfile, MatchSets, g => true, (d, g, c) => GoldenPlay.Play(d, g, GoldenPlay.Computer, c), jobs, cov);
            sw0.Stop();
            o.WriteLine(string.Format(CultureInfo.InvariantCulture, "(matches: {0} 판 · {1:0.0} s)", mr.Sum(r => r.total), sw0.Elapsed.TotalSeconds));
            for (int k = 0; k < MatchSets.Length; k++) { int k0 = k; Row("matches:" + MatchSets[k0], () => mr[k0]); }
            var unknown = seen.Where(kv => !MatchSets.Contains(kv.Key)).Select(kv => kv.Key + " " + kv.Value).ToList();
            if (unknown.Count > 0) o.WriteLine("matches: 모르는 set " + string.Join(" · ", unknown) + " — 돌지 않았다");
            Row("matches:crafted", () => GoldenPlay.Run(D, GoldenReader.Matches(Path.Combine(crafted, "matches.jsonl.gz")), Path.Combine(crafted, "matches.jsonl.gz"),
                new[] { "crafted" }, g => true, (d, g, c) => GoldenPlay.Play(d, g, GoldenPlay.Computer), jobs, null)[0]);
            Row("aideck", () => GoldenAideck.Run(D, Path.Combine(dir, "aideck.jsonl"), jobs));
            Row("online", () => GoldenServer.Run(D, Path.Combine(dir, "online.jsonl.gz"), jobs));
            var metaWhy = new List<string>();
            int metaLines = Meta(dir, o, metaWhy);

            // 덮개(R10)
            var cards = Coverage.ActiveCards(D); var ops = Coverage.ReachableOps(D); var dead = Coverage.UnreachableOps(D);
            int coveredC = cards.Count(cov.cards.ContainsKey), coveredO = ops.Count(cov.ops.ContainsKey);
            var missC = cards.Where(id => !cov.cards.ContainsKey(id)).ToList();
            var missO = ops.Where(op => !cov.ops.ContainsKey(op)).ToList();
            o.WriteLine("coverage (matches · passed only — R10): cards " + (cards.Count - missC.Count) + " / " + cards.Count + " · ops " + (ops.Count - missO.Count) + " / " + ops.Count
                + " (SPELL_OPS " + (ops.Count + dead.Count) + " — no active card names " + dead.Count + ": " + string.Join(" ", dead) + ")");
            if (missC.Count > 0) o.WriteLine("  cards never in a C# match: " + string.Join(" ", missC));
            if (missO.Count > 0) o.WriteLine("  ops never cast in a C# match: " + string.Join(" ", missO));
            var recFile = Path.Combine(dir, "coverage.json");   // 기록기가 센 덮개(record.js all) — 같은 정의로 센 C#의 수와 견준다(알림만, 문턱은 아니다)
            if (File.Exists(recFile))
            {
                var diff = cov.DiffRecorder(D, File.ReadAllText(recFile));
                o.WriteLine(diff.Count == 0 ? "coverage = recorder coverage.json (every active card · op count; pin within the g1Crouch bound)"
                    : "coverage ≠ recorder coverage.json (" + diff.Count + "): " + string.Join(" · ", diff.Take(10)) + (diff.Count > 10 ? " …" : ""));
            }
            int matches = mr.Sum(r => r.total);
            wall.Stop();
            o.WriteLine(string.Format(CultureInfo.InvariantCulture, "total {0} · failed {1} · matches {2} · wall {3:0.0} s", rows.Sum(x => x.r.total), rows.Sum(x => x.r.failedCount), matches, wall.Elapsed.TotalSeconds));

            var why = new List<string>();
            if (baseline.outcome == BaselineGuard.Outcome.Changed) why.Add("js changed since baseline " + baseline.baseline);
            if (rows.Any(x => x.r.failedCount > 0)) why.Add("failed " + rows.Sum(x => x.r.failedCount));
            if (rows.Any(x => x.r.total == 0)) why.Add("empty set " + string.Join(" ", rows.Where(x => x.r.total == 0).Select(x => x.name)));
            // 짠 전투 · 짠 판은 spec 수와 꼭 같아야 한다(crafted.js가 spec마다 한 줄 — 빠진 줄이 없다)
            foreach (var (name, specs) in new[] { ("fights:crafted", "specs.json"), ("matches:crafted", "match-specs.json") })
            {
                int want = Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText(Path.Combine(crafted, specs))).Count, got = rows.First(x => x.name == name).r.total;
                if (got != want) why.Add(name + " " + got + " ≠ " + specs + " " + want);
            }
            if (cards.Count != ActiveCardsWant) why.Add("active cards " + cards.Count + " ≠ " + ActiveCardsWant);
            if (ops.Count != ReachableOpsWant) why.Add("reachable ops " + ops.Count + " ≠ " + ReachableOpsWant);
            if (threshold)
            {
                if (rows.Any(x => x.r.skipped > 0)) why.Add("skipped " + rows.Sum(x => x.r.skipped));
                if (unknown.Count > 0) why.Add("unknown match set");
                if (matches < MinMatches) why.Add("matches " + matches + " < " + MinMatches);
                if (missC.Count > 0 || missO.Count > 0 || coveredC != ActiveCardsWant || coveredO != ReachableOpsWant)
                    why.Add("coverage " + coveredC + " / " + coveredO + " (want " + ActiveCardsWant + " / " + ReachableOpsWant + ")");
            }
            why.AddRange(metaWhy);
            if (why.Count > 0) { o.WriteLine("PARITY FAILED: " + string.Join(" · ", why)); return 1; }
            o.WriteLine("PARITY OK (meta " + metaLines + "줄)");
            return 0;
        }

        // 메타 규칙(서버 계획 Task 12): meta.jsonl.gz를 C# 메타 규칙으로 다시 불러 견준다 → 줄 수. 문턱에 걸리면 why에 까닭
        static int Meta(string dir, TextWriter o, List<string> why)
        {
            var file = Path.Combine(dir, "meta.jsonl.gz");
            if (!File.Exists(file)) file = Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "meta.jsonl.gz");   // 큰 메타 묶음은 따로 기록한다(node tools/oracle/meta_record.js)
            if (!File.Exists(file)) { why.Add("meta.jsonl.gz missing (node tools/oracle/meta_record.js)"); return 0; }
            var sw = Stopwatch.StartNew();
            var md = new Etherion.Core.Meta.MetaData(GameData.Load(RepoPaths.DataDir));
            var rep = GoldenMeta.Run(md, GoldenReader.Lines(file).Select(l => l.text), Etherion.Core.Meta.MetaApi.Has);
            sw.Stop();
            o.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,-18} lines {1,6} · compared {2,6} · same {3,6} · failed {4,4} · skipped {5,3} · {6,7:0.0} s  ({7})",
                "meta", rep.Lines, rep.Compared, rep.Same, rep.FailCount, rep.Skipped, sw.Elapsed.TotalSeconds, file));
            foreach (var f in rep.Fails) o.WriteLine("    " + f.Replace("\n", "\n    "));
            foreach (var kv in rep.SkippedByFn) o.WriteLine("    skipped " + kv.Key + " " + kv.Value);
            if (rep.Lines == 0) why.Add("meta empty");
            if (rep.FailCount > 0) why.Add("meta failed " + rep.FailCount);
            if (rep.Skipped > 0) why.Add("meta skipped " + rep.Skipped);
            return rep.Lines;
        }
    }
}
