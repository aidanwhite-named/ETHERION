using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Parity
{
    // 정답 파일 하나를 돈 결과
    public sealed class Report
    {
        public const int Keep = 20;                // failed에 남기는(찍는) 수
        public string file;
        public string golden;                      // 쓴 정답 묶음 폴더와 어디서 정했는가(GoldenReader.Dir · Source)
        public int total, skipped, passed;
        public int failedCount;                    // 실패 전부의 수(failed는 앞의 Keep개만)
        public List<(string id, Divergence d)> failed = new List<(string id, Divergence d)>();

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append("golden ").Append(golden).Append(" · file ").Append(file).Append('\n');
            sb.Append("total ").Append(total).Append(" · skipped ").Append(skipped).Append(" · passed ").Append(passed).Append(" · failed ").Append(failedCount);
            foreach (var f in failed) sb.Append("\n  ").Append(f.id).Append(": ").Append(f.d);
            if (failedCount > failed.Count) sb.Append("\n  … ").Append(failedCount - failed.Count).Append(" more");
            return sb.ToString();
        }
    }

    // 걸음과 전투 뒤 플레이어를 함께 견줄 때 run이 돌려주는 것
    public sealed class FightOut
    {
        public IReadOnlyList<Step> steps;
        public IReadOnlyList<Player> after;
    }

    // fights 정답 줄마다 C# run을 돌려 걸음을 견준다.
    //   - run은 답 열쇠(steps · after — AnswerKeys)를 뺀 줄을 받는다. 답을 베껴서는 통과할 수 없다.
    //   - tags가 모두 옮긴 기능(ported)에 든 줄만 돈다. 아니면 skipped(FightsWithAfter의 gated: false면 ported를 보지 않는다 — 짠 전투).
    //   - run이 던지거나 null을 돌려주면 그 줄의 실패(예외 형 · 글 · 맨 위 틀) — 전체를 멈추지 않는다.
    //   - 정답 줄 자체가 canon이 아니면(정답 묶음이 망가짐) 던진다.
    public static class ParityRun
    {
        public static Report Fights(string file, Func<string, IReadOnlyList<Step>> run)
        {
            return Fights(file, run, ParityFeatures.Ported);
        }

        public static Report Fights(string file, Func<string, IReadOnlyList<Step>> run, ISet<string> ported)
        {
            return Go(file, ported, true, null, 1, (line, want, root) =>
            {
                var got = run(line);
                if (got == null) throw new InvalidOperationException("run returned null");
                return StepDiff.First(want, got.Select(s => Canon.Write(s)).ToList());
            });
        }

        // 걸음이 모두 같으면 전투 뒤 플레이어(줄의 after — 핸드 · 덱으로 돌아갈 카드 · 아이템까지)도 견준다.
        // 갈라진 자리의 step은 걸음 수(마지막 걸음 뒤), path는 after[i]….
        // pick: tags가 모두 ported인 줄 가운데 이것이 참인 줄만 돈다(나머지는 skipped) — Task마다 제 열쇠의 전투만 보는 시험
        // gated: false면 ported를 보지 않고 모든 줄(pick이 있으면 그것만)을 돈다 — 짠 전투(golden/crafted)는 줄마다 지금까지 옮긴 코드만 쓰게 짰다
        // threads > 1이면 줄 여럿을 함께 돈다(Par.Ordered — Report는 threads와 상관없이 같다)
        public static Report FightsWithAfter(string file, Func<string, FightOut> run, ISet<string> ported = null, Func<IReadOnlyList<string>, bool> pick = null, bool gated = true, int threads = 1)
        {
            return Go(file, ported ?? ParityFeatures.Ported, gated, pick, threads, (line, want, root) =>
            {
                var got = run(line);
                if (got == null || got.steps == null || got.after == null) throw new InvalidOperationException("run returned null (or null steps / after)");
                var d = StepDiff.First(want, got.steps.Select(s => Canon.Write(s)).ToList());
                if (d != null) return d;
                return StepDiff.Inside(want.Count, "after", Canon.WriteValue(root["after"]), Canon.WriteValue(got.after.ToList()));
            });
        }

        // 정답 줄의 걸음마다 canon 글. 줄 전체가 canon인지 먼저 본다(그래야 걸음의 canon = 기록된 원문 조각)
        public static List<string> ExpectedSteps(string line)
        {
            return ExpectedSteps(ParseCanon(line));
        }

        static List<string> ExpectedSteps(OrderedMap<string, object> root)
        {
            if (!root.ContainsKey("steps")) throw new InvalidDataException("golden line has no steps");
            return ((List<object>)root["steps"]).Select(Canon.WriteValue).ToList();
        }

        static OrderedMap<string, object> ParseCanon(string line)
        {
            var root = StrictJson.Parse(line) as OrderedMap<string, object>;
            if (root == null) throw new InvalidDataException("golden line is not a JSON object");
            if (!string.Equals(Canon.WriteValue(root), line, StringComparison.Ordinal)) throw new InvalidDataException("golden line is not canonical JSON");
            return root;
        }

        // 답 열쇠 — run에게 주는 줄에서 뺀다(R26: run은 sides · seed · ai · turn 같은 물음만 본다)
        public static readonly string[] AnswerKeys = { "steps", "after" };

        // 정답 줄에서 답 열쇠를 뺀 canon 글(나머지 열쇠 차례 그대로)
        public static string Question(string line)
        {
            return Question(ParseCanon(line));
        }

        static string Question(OrderedMap<string, object> root)
        {
            var q = new OrderedMap<string, object>();
            foreach (var kv in root) if (Array.IndexOf(AnswerKeys, kv.Key) < 0) q[kv.Key] = kv.Value;
            return Canon.WriteValue(q);
        }

        static Report Go(string file, ISet<string> ported, bool gated, Func<IReadOnlyList<string>, bool> pick, int threads, Func<string, List<string>, OrderedMap<string, object>, Divergence> compare)
        {
            // 문 없는 시험(짠 전투)은 제 파일의 폴더만 적는다 — GoldenReader.Dir(ETHERION_GOLDEN)에 기대지 않게
            var golden = gated ? GoldenReader.Dir + " (" + GoldenReader.Source + ")" : Path.GetDirectoryName(Path.GetFullPath(file)) + " (no Ported gate)";
            var r = new Report { file = file, golden = golden };
            Par.Ordered(GoldenReader.Fights(file), threads, g =>
            {
                if ((gated && !ParityFeatures.Covers(g.tags, ported)) || (pick != null && !pick(g.tags))) return (g.id, skipped: true, d: (Divergence)null);
                List<string> want; OrderedMap<string, object> root; string question;
                try { root = ParseCanon(g.json); want = ExpectedSteps(root); question = Question(root); }
                catch (Exception e) { throw new InvalidDataException(g + ": " + e.Message, e); }
                Divergence d;
                try { d = compare(question, want, root); }
                catch (Exception e) { d = new Divergence { step = -1, path = "(run threw)", expected = "(no exception)", actual = Describe(e) }; }
                return (g.id, skipped: false, d);
            }, x =>
            {
                r.total++;
                if (x.skipped) { r.skipped++; return; }
                if (x.d == null) { r.passed++; return; }
                r.failedCount++;
                if (r.failed.Count < Report.Keep) r.failed.Add((x.id, x.d));
            });
            return r;
        }

        // 예외 형 · 글 · 맨 위 틀
        static string Describe(Exception e)
        {
            var st = e.StackTrace;
            var top = string.IsNullOrEmpty(st) ? "(no stack)" : st.Split('\n')[0].Trim();
            return e.GetType().FullName + ": " + e.Message + " @ " + top;
        }
    }
}
