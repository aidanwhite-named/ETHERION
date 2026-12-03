using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Core.Meta;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Tools
{
    // server/backup.js (2026-11-27) — 서버 백업 · 되살리기(서버를 다른 컴퓨터로 옮길 때도). server/backup.js와 같은 묶음 · 같은 tar 길 · 같은 안전 검사 · 같은 글.
    //   dotnet Etherion.Server.dll backup                   묶음 만들기 → ~/ETHERION-backup/etherion-server-YYYYMMDD-HHMMSS.tar.gz
    //   dotnet Etherion.Server.dll backup --out 다른폴더      다른 곳에
    //   dotnet Etherion.Server.dll backup --signing          안드로이드 서명 열쇠(android/signing/)도 함께
    //   dotnet Etherion.Server.dll backup list <묶음>        묶음 안의 파일 보기
    //   dotnet Etherion.Server.dll backup restore <묶음>     이 폴더에 되살리기(서버를 끈 뒤에. 있던 것은 _backup_restore_<때>/로 옮겨 둠)
    //   묶음에 든 것: server/config.json · server/data/ (· android/signing/). 컴퓨터의 tar만 쓴다 — Node 도구가 만든 묶음과 서로 바꿔 쓴다.
    public static class BackupCommand
    {
        static readonly string[] Allowed = { "server/config.json", "server/data", "android/signing" };

        sealed class Die : Exception { public Die(string m) : base(m) { } }

        public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
        {
            try { return Main(args, stdout, stderr); }
            catch (Exception e) { stderr.WriteLine("!! " + e.Message); return 1; }
        }

        static string Opt(string[] a, string k) { int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        static string Stamp()
        {
            var d = DateTime.Now;
            return d.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        }

        // tar 하나 — 실패면 Die(글은 tar의 오류)
        static string Tar(bool capture, params string[] args)
        {
            var psi = new ProcessStartInfo("tar") { UseShellExecute = false, RedirectStandardOutput = capture, RedirectStandardError = capture };
            foreach (var x in args) psi.ArgumentList.Add(x);
            using var p = Process.Start(psi);
            string o = capture ? p.StandardOutput.ReadToEnd() : null;
            string e = capture ? p.StandardError.ReadToEnd() : null;
            p.WaitForExit();
            if (p.ExitCode != 0) throw new Die("Command failed: tar " + string.Join(" ", args) + (string.IsNullOrEmpty(e) ? "" : "\n" + e.TrimEnd()));
            return o;
        }

        static List<string> ListOf(string file)
        {
            return Tar(true, "-tzf", file).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        // 묶음 안의 길은 server/config.json · server/data/ · android/signing/ 아래여야 한다(.. · 절대 길은 거절)
        static void Safe(List<string> names)
        {
            foreach (var n in names)
            {
                var c = Regex.Replace(n.Replace('\\', '/'), "/+$", "");
                if (c.StartsWith("/", StringComparison.Ordinal) || c.Split('/').Contains("..") || !Allowed.Any(a => c == a || c.StartsWith(a + "/", StringComparison.Ordinal)))
                    throw new Die("묶음에 뜻밖의 파일이 있습니다: " + n);
            }
        }

        static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }

        static void SetMine(string file)
        {
            try { if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch (Exception) { }
        }

        static int Main(string[] args, TextWriter stdout, TextWriter stderr)
        {
            string root = Path.GetFullPath(Opt(args, "--root") ?? ServerPaths.RepoRoot()).TrimEnd(Path.DirectorySeparatorChar);   // --root: 시험용
            string keepArg = Opt(args, "--keep");
            double kn = string.IsNullOrEmpty(keepArg) ? 30 : JsValue.Num(keepArg);
            double keep = double.IsNaN(kn) ? double.NaN : Math.Max(1, kn);   // Math.max(1, +(… || 30)) — NaN이면 지우지 않는다(slice(0, NaN))
            string cmd = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "make";
            if (cmd == "make") Make(args, root, keep, stdout);
            else if (cmd == "list")
            {
                if (args.Length < 2) throw new Die("묶음 파일을 주세요.");
                foreach (var n in ListOf(Path.GetFullPath(args[1]))) stdout.WriteLine(n);
            }
            else if (cmd == "restore") Restore(args, root, args.Length > 1 ? args[1] : null, stdout);
            else throw new Die("쓰는 법: dotnet Etherion.Server.dll backup [--out 폴더] [--signing]  ·  list <묶음>  ·  restore <묶음>");
            return 0;
        }

        static void Make(string[] args, string root, double keep, TextWriter stdout)
        {
            string outDir = Path.GetFullPath(Opt(args, "--out") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ETHERION-backup")).TrimEnd(Path.DirectorySeparatorChar);
            if (outDir == root || outDir.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                string rel = Path.GetRelativePath(root, outDir).Split(Path.DirectorySeparatorChar)[0];
                if (!rel.StartsWith("_backup_", StringComparison.Ordinal)) throw new Die("묶음을 게임 폴더 안에 두지 마세요(git에 딸려 올라갈 수 있습니다). --out 으로 바깥 폴더를 고르세요.");
            }
            var what = new List<string> { "server/config.json", "server/data" };
            if (args.Contains("--signing")) what.Add("android/signing");
            what = what.Where(p => Exists(Path.Combine(root, p))).ToList();
            if (!what.Contains("server/config.json")) throw new Die("server/config.json 이 없습니다. 서버를 한 번 켠 뒤에 백업하세요.");
            if (!what.Contains("server/data")) stdout.WriteLine("  알림: server/data/ 가 아직 없습니다. 설정만 묶습니다.");
            Directory.CreateDirectory(outDir);
            try { if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(outDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch (Exception) { }
            string file = Path.Combine(outDir, "etherion-server-" + Stamp() + ".tar.gz");
            // db.json은 서버가 새 파일을 쓰고 이름을 바꾸는 식으로 저장하므로, 켜진 채로 묶어도 반쯤 쓰인 파일이 들어가지 않는다
            Tar(false, new[] { "-czf", file, "--exclude", "*.tmp", "-C", root }.Concat(what).ToArray());
            SetMine(file);
            var names = ListOf(file); Safe(names);
            var all = Directory.GetFiles(outDir).Select(Path.GetFileName).Where(x => Regex.IsMatch(x, "^etherion-server-[0-9]{8}-[0-9]{6}\\.tar\\.gz\\z")).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (!double.IsNaN(keep)) foreach (var x in all.Take((int)Math.Max(0, all.Count - keep))) File.Delete(Path.Combine(outDir, x));
            stdout.WriteLine("백업 묶음: " + file);
            stdout.WriteLine("  " + string.Join(" · ", what) + "  (파일 " + names.Count(n => !n.EndsWith("/", StringComparison.Ordinal)) + "개, " + (new FileInfo(file).Length / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " KB)");
            stdout.WriteLine("  이 파일은 비밀입니다(계정 열쇠 · 관리자 암호 해시 · 모험가 데이터). 다른 디스크나 암호가 걸린 저장소에도 한 벌 두세요.");
        }

        static void Restore(string[] args, string root, string file, TextWriter stdout)
        {
            if (string.IsNullOrEmpty(file) || !Exists(file)) throw new Die("되살릴 묶음 파일을 주세요: dotnet Etherion.Server.dll backup restore <묶음.tar.gz>");
            file = Path.GetFullPath(file);
            var names = ListOf(file); Safe(names);
            if (!names.Any(n => Regex.Replace(n, "/+$", "") == "server/config.json")) throw new Die("이 묶음에는 server/config.json 이 없습니다.");
            // 켜져 있는 서버 위에 되살리면 서버가 곧 옛 데이터로 덮어쓴다 — 먼저 끈다
            double port = 8787;
            try { var c = JsJson.Parse(File.ReadAllText(Path.Combine(root, "server/config.json"))) as JObject; double pn = JsValue.Num(c?["port"]); port = double.IsNaN(pn) || pn == 0 ? 8787 : pn; } catch (Exception) { }
            bool up = false;
            try
            {
                using var h = new HttpClient { Timeout = TimeSpan.FromMilliseconds(1500) };
                up = (int)h.GetAsync("http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/api/hello").GetAwaiter().GetResult().StatusCode == 200;
            }
            catch (Exception) { up = false; }
            if (up && !args.Contains("--running")) throw new Die("이 컴퓨터의 " + port.ToString(CultureInfo.InvariantCulture) + "번 포트에 서버가 켜져 있습니다. 서버를 끈 뒤에 되살리세요.");
            var tops = Allowed.Where(a => names.Any(n => { var c = Regex.Replace(n, "/+$", ""); return c == a || c.StartsWith(a + "/", StringComparison.Ordinal); })).ToList();
            var had = tops.Where(p => Exists(Path.Combine(root, p))).ToList();
            if (had.Count > 0)
            {
                string keepDir = Path.Combine(root, "_backup_restore_" + Stamp());   // .gitignore의 _backup_*/
                foreach (var p in had)
                {
                    string to = Path.Combine(keepDir, p), from = Path.Combine(root, p);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
                }
                stdout.WriteLine("있던 " + string.Join(" · ", had) + " 은(는) " + keepDir + " 로 옮겨 두었습니다.");
            }
            Tar(false, "-xzf", file, "-C", root);
            SetMine(Path.Combine(root, "server/config.json"));
            stdout.WriteLine("되살렸습니다: " + string.Join(" · ", tops));
            stdout.WriteLine("  이제 서버를 켜세요. 관리자 이름 · 암호, 모험가 계정이 예전 그대로입니다.");
        }
    }
}
