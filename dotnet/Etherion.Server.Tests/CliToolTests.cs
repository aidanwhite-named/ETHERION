using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Meta;
using Etherion.Server.Crypto;
using Etherion.Server.Tools;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 23: 관리자 명령 · 백업 (server/admin.js · server/backup.js와 같은 일). Node 도구와 서로 바꿔 써도 되는지 — 같은 config · 같은 묶음.
    //   tools/admin/test.js 전체는 run.js --cs-cli로 따로 돈다
    public class CliToolTests
    {
        static (int code, string o, string e) Admin(params string[] a) { return AdminEnv(null, a); }
        static (int code, string o, string e) AdminEnv(string pw, params string[] a)
        {
            var o = new StringWriter(); var e = new StringWriter();
            int c = AdminCommand.Run(a, k => k == "ETHERION_ADMIN_PW" ? pw : null, o, e);
            return (c, o.ToString(), e.ToString());
        }
        static (int code, string o, string e) Backup(params string[] a)
        {
            var o = new StringWriter(); var e = new StringWriter();
            int c = BackupCommand.Run(a, o, e);
            return (c, o.ToString(), e.ToString());
        }
        static (int code, string o, string e) Node(string script, string[] a, string pw = null)
        {
            var psi = new ProcessStartInfo("node") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add(Path.Combine(TestKit.Root, script)); foreach (var x in a) psi.ArgumentList.Add(x);
            if (pw != null) psi.Environment["ETHERION_ADMIN_PW"] = pw; else psi.Environment.Remove("ETHERION_ADMIN_PW");
            using var p = Process.Start(psi);
            string so = p.StandardOutput.ReadToEnd(), se = p.StandardError.ReadToEnd(); p.WaitForExit();
            return (p.ExitCode, so, se);
        }

        [Fact]
        public void Admin_SetShow_SameAsNodeTool()
        {
            var dir = TestKit.TempDir();
            string cfg = Path.Combine(dir, "config.json"), db = Path.Combine(dir, "db.json");
            File.WriteAllText(cfg, "{\"port\":8123,\"adminPassword\":\"old-secret-pw\",\"secret\":\"abc\",\"openBrowser\":false}");
            File.WriteAllText(db, "{\"users\":{\"가람\":{\"id\":\"가람\",\"admin\":false},\"Boss\":{\"id\":\"Boss\",\"admin\":true}}}");
            // 같은 검사 · 같은 글
            var r = AdminEnv("longpassword1", "set", "가람", "--config", cfg, "--data", db);
            Assert.Equal(1, r.code); Assert.Equal("!! 「가람」은 이미 있는 모험가 이름입니다. 다른 이름을 고르세요.\n", r.e.Replace("\r", ""));
            Assert.Equal(Node("server/admin.js", new[] { "set", "가람", "--config", cfg, "--data", db }, "longpassword1").e, r.e);
            foreach (var (id, pw) in new[] { ("aidan", "short"), ("a<b", "longpassword1"), ("aidan", "etherion"), ("aidanaidan", "AIDANAIDAN"), ("손님이", "longpassword1"), ("x", "longpassword1") })
            {
                var c = AdminEnv(pw, "set", id, "--config", cfg, "--data", db);
                var n = Node("server/admin.js", new[] { "set", id, "--config", cfg, "--data", db }, pw);
                Assert.Equal(1, c.code); Assert.Equal(n.code, c.code); Assert.Equal(n.e, c.e);
            }
            Assert.Contains("adminPassword", File.ReadAllText(cfg));   // 거절이면 바뀐 것 없음
            // 관리자 계정(admin: true)과 같은 이름은 된다 · 대소문자 무시
            var ok = AdminEnv("longpassword1", "set", "boss", "--config", cfg, "--data", db);
            Assert.Equal(0, ok.code);
            var raw = File.ReadAllText(cfg); var j = JObject.Parse(raw);
            Assert.Equal(new[] { "port", "secret", "openBrowser", "adminId", "adminHash" }, j.Properties().Select(p => p.Name).ToArray());   // Object.assign 차례 · adminPassword 지움
            Assert.Equal("boss", (string)j["adminId"]);
            Assert.Matches("^scrypt\\$[0-9a-f]{32}\\$[0-9a-f]{64}$", (string)j["adminHash"]);
            Assert.True(Passwords.CheckPw("longpassword1", (string)j["adminHash"]));
            Assert.EndsWith("}\n", raw); Assert.Contains("\n  \"port\": 8123,", raw);   // JSON.stringify(next, null, 2) + "\n"
            Assert.DoesNotContain("longpassword1", ok.o + ok.e + raw);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(cfg));
            Assert.Contains("관리자 「boss」의 암호 해시를 " + cfg + " 에 적었습니다 (adminId · adminHash).", ok.o);
            // C#이 만든 해시를 Node 서버 규칙(server.js checkPw와 같은 scrypt)이 받는다 · Node가 만든 해시를 C#이 받는다
            var chk = Node("tools/csharp_server/../../server/admin.js", new[] { "show", "--config", cfg });
            Assert.Equal(0, chk.code);
            var show = Admin("show", "--config", cfg);
            Assert.Equal(chk.o, show.o);
            Assert.Equal("관리자 이름: boss\n암호: 해시로 정해짐 (adminHash)\n들어올 수 있는 곳: 어디서나 (adminFrom: any)\n", show.o.Replace("\r", ""));
            var nset = Node("server/admin.js", new[] { "set", "other", "--config", cfg, "--data", db }, "nodepassword9");
            Assert.Equal(0, nset.code);
            Assert.True(Passwords.CheckPw("nodepassword9", (string)JObject.Parse(File.ReadAllText(cfg))["adminHash"]));
            // 없는 config · 쓰는 법
            var none = Admin("show", "--config", Path.Combine(dir, "nope.json"));
            Assert.Equal(1, none.code); Assert.Equal("!! " + Path.Combine(dir, "nope.json") + " 이 없습니다. 서버를 한 번 켜면 만들어집니다.\n", none.e.Replace("\r", ""));
            Assert.Equal(1, Admin("set").code); Assert.Equal(1, Admin("zzz").code); Assert.Equal(0, Admin().code);
        }

        [Fact]
        public void Backup_MakeListRestore_SwapsWithNodeTool()
        {
            var root = TestKit.TempDir(); var work = TestKit.TempDir();
            Directory.CreateDirectory(Path.Combine(root, "server", "data"));
            File.WriteAllText(Path.Combine(root, "server", "config.json"), "{\"port\":1}");
            File.WriteAllText(Path.Combine(root, "server", "data", "db.json"), "{\"users\":{}}");
            File.WriteAllText(Path.Combine(root, "server", "data", "db.json.tmp"), "x");
            string outDir = Path.Combine(work, "bk");
            var mk = Backup("--root", root, "--out", outDir);
            Assert.True(mk.code == 0, mk.e);
            var files = Directory.GetFiles(outDir).Select(Path.GetFileName).ToArray();
            Assert.Single(files); Assert.Matches("^etherion-server-[0-9]{8}-[0-9]{6}\\.tar\\.gz$", files[0]);
            string arc = Path.Combine(outDir, files[0]);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(arc));
            Assert.Contains("백업 묶음: " + arc, mk.o);
            Assert.Contains("  server/config.json · server/data  (파일 2개, ", mk.o);
            // 같은 목록 (Node list = C# list) · *.tmp는 빠짐
            var ls = Backup("list", arc); var nls = Node("server/backup.js", new[] { "list", arc });
            Assert.Equal(nls.o, ls.o);
            Assert.Contains("server/data/db.json", ls.o); Assert.DoesNotContain(".tmp", ls.o);
            // 게임 폴더 안에 두기는 거절 (_backup_ 폴더는 된다)
            var inside = Backup("--root", root, "--out", Path.Combine(root, "server", "x"));
            Assert.Equal(1, inside.code); Assert.Equal("!! 묶음을 게임 폴더 안에 두지 마세요(git에 딸려 올라갈 수 있습니다). --out 으로 바깥 폴더를 고르세요.\n", inside.e.Replace("\r", ""));
            Assert.False(Directory.Exists(Path.Combine(root, "server", "x")));
            // C# 묶음 → Node가 되살림 · Node 묶음 → C#이 되살림
            var moved1 = TestKit.TempDir(); var moved2 = TestKit.TempDir();
            var nr = Node("server/backup.js", new[] { "restore", arc, "--root", moved1, "--running" });
            Assert.True(nr.code == 0, nr.e);
            Assert.Equal("{\"port\":1}", File.ReadAllText(Path.Combine(moved1, "server", "config.json")));
            var nout = Path.Combine(work, "nbk");
            Assert.Equal(0, Node("server/backup.js", new[] { "--root", root, "--out", nout }).code);
            var narc = Directory.GetFiles(nout).Single();
            var cr = Backup("restore", narc, "--root", moved2, "--running");
            Assert.True(cr.code == 0, cr.e);
            Assert.Equal("{\"users\":{}}", File.ReadAllText(Path.Combine(moved2, "server", "data", "db.json")));
            Assert.Contains("되살렸습니다: server/config.json · server/data", cr.o);
            // 다시 되살리면 있던 것은 _backup_restore_<때>/로
            var cr2 = Backup("restore", narc, "--root", moved2, "--running");
            Assert.Equal(0, cr2.code);
            Assert.Contains(Directory.GetDirectories(moved2).Select(Path.GetFileName), x => Regex.IsMatch(x, "^_backup_restore_"));
            Assert.True(File.Exists(Path.Combine(moved2, "server", "config.json")));
            // 뜻밖의 파일이 든 묶음은 거절(Node와 같은 글)
            Directory.CreateDirectory(Path.Combine(work, "evil", "js")); File.WriteAllText(Path.Combine(work, "evil", "js", "x.js"), "x");
            string bad = Path.Combine(work, "bad.tar.gz");
            Process.Start(new ProcessStartInfo("tar", new[] { "-czf", bad, "-C", Path.Combine(work, "evil"), "js" })).WaitForExit();
            var rb = Backup("restore", bad, "--root", moved2, "--running");
            var nb = Node("server/backup.js", new[] { "restore", bad, "--root", moved2, "--running" });
            Assert.Equal(1, rb.code); Assert.Equal(nb.e, rb.e); Assert.False(Directory.Exists(Path.Combine(moved2, "js")));
            // 묶음 없음 · 쓰는 법
            Assert.Equal(1, Backup("restore").code); Assert.Equal(1, Backup("list").code); Assert.Equal(1, Backup("zzz").code);
            // 켜진 서버 위에는 되살리지 않는다(--running 없이) — 여기서는 포트 1이 닫혀 있으니 된다
            Assert.Equal(0, Backup("restore", narc, "--root", moved1).code);
        }
    }
}
