using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Etherion.Parity
{
    // 기준 지킴(R47): Unity 이전 동안 JS 규칙 · 카드 수치는 기준 커밋(CoreInfo.BaselineCommit)에서 얼어 있다.
    //   정답 묶음 · C# 포팅이 모두 그 JS에 기대므로, js/ · index.html · server/ · tools/balance/harness.js가 기준과 달라지면
    //   같음이 무엇을 증명하는지 흐려진다. 시험(Baseline_JsUnchanged)과 도구(parity)가 이 한 곳을 같이 쓴다.
    public static class BaselineGuard
    {
        public enum Outcome { Same, Changed, Skipped }

        public sealed class Result
        {
            public Outcome outcome;
            public string baseline;
            public string detail;   // Changed: 달라진 파일 줄들 · Skipped: 건너뛴 까닭
        }

        // 기준과 견줄 길(저장소 뿌리 기준)
        public static readonly string[] Paths = { "js", "index.html", "server", "tools/balance/harness.js" };

        // 규칙 · 카드 수치와 무관한 운영 도구 — 기준 견줌에서 뺀다(2026-12-03: 오라클 월 트래픽 차단기, 서버 규칙 파일이 읽지 않음)
        public static readonly string[] Excluded = { "server/traffic_guard.js" };
        static IEnumerable<string> Spec() { foreach (var p in Paths) yield return p; foreach (var x in Excluded) yield return ":(exclude)" + x; }

        public const string Procedure = "기준이 움직이면 — docs/superpowers/specs/2026-12-02-unity-migration-design.md §7 \"기준이 움직이면\"의 절차를 따른다(AGENTS.md 'Unity 이전 중의 JS 규칙' 참고).";

        public static Result Check() { return Check(RepoPaths.Root, Etherion.Core.CoreInfo.BaselineCommit); }

        public static Result Check(string root, string baseline)
        {
            var r = new Result { baseline = baseline };
            if (!Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git")))
            { r.outcome = Outcome.Skipped; r.detail = ".git 이 없다(내보낸 소스 폴더?)"; return r; }

            string o;
            int code;
            if (!Git(root, out o, out code, "cat-file", "-e", baseline + "^{commit}"))
            { r.outcome = Outcome.Skipped; r.detail = "git 을 실행하지 못함"; return r; }
            if (code != 0)
            { r.outcome = Outcome.Skipped; r.detail = "기준 커밋 " + baseline + " 이 이 저장소에 없다(얕은 복제?)"; return r; }

            var args = new List<string> { "diff", "--name-status", baseline, "--" };
            args.AddRange(Spec());
            if (!Git(root, out o, out code, args.ToArray()) || code != 0)
            { r.outcome = Outcome.Skipped; r.detail = "git diff 가 실패함(종료 코드 " + code + ")"; return r; }
            var changed = o.Trim();

            var un = new List<string> { "ls-files", "--others", "--exclude-standard", "--" };
            un.AddRange(Spec());
            string o2;
            if (Git(root, out o2, out code, un.ToArray()) && code == 0 && o2.Trim().Length > 0)
                changed += (changed.Length > 0 ? "\n" : "") + "?\t" + o2.Trim().Replace("\n", "\n?\t");   // 새 파일(추적 안 함)도 달라진 것

            r.outcome = changed.Length == 0 ? Outcome.Same : Outcome.Changed;
            r.detail = changed.Length == 0 ? null : changed;
            return r;
        }

        // 한 줄 요약(도구가 찍는다)
        public static string Describe(Result r)
        {
            switch (r.outcome)
            {
                case Outcome.Same: return "baseline check: js · index.html · server · tools/balance/harness.js = " + r.baseline;
                case Outcome.Skipped: return "baseline check: skipped (" + r.detail + ")";
                default: return "baseline check: js changed since baseline " + r.baseline;
            }
        }

        static bool Git(string root, out string stdout, out int code, params string[] args)
        {
            stdout = ""; code = -1;
            try
            {
                var psi = new ProcessStartInfo("git")
                {
                    WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true,
                    UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8,
                };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using (var p = Process.Start(psi))
                {
                    var err = p.StandardError.ReadToEndAsync();
                    stdout = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    code = p.ExitCode;
                    return true;
                }
            }
            catch (Exception) { return false; }   // git 이 없다
        }
    }
}
