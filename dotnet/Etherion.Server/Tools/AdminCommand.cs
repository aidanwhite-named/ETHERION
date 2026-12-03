using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Core.Meta;
using Etherion.Server.Crypto;
using Etherion.Server.Features;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Tools
{
    // server/admin.js (2026-11-27) — 관리자 계정 정하기. server/admin.js와 같은 config 모양 · 같은 검사 · 같은 글.
    //   dotnet Etherion.Server.dll admin set <이름>   관리자 이름 · 암호를 정한다(암호는 물어본다 — 화면에 보이지 않음, 두 번)
    //   dotnet Etherion.Server.dll admin show         지금 관리자 이름 · 암호가 정해졌는지
    //   덧붙임: --config 다른곳/config.json (기본 server/config.json) · --data 다른곳/db.json (같은 이름의 모험가가 이미 있는지 볼 db, 기본 server/data/db.json)
    //   암호를 물어볼 수 없는 곳(스크립트)에서는 환경 변수 ETHERION_ADMIN_PW로 준다.
    //   적는 곳은 config.json 한 파일뿐(adminId = 이름, adminHash = scrypt 해시 — server.js hashPw와 같은 모양). 옛 방식의 adminPassword(원문)는 지운다.
    //   Node 도구와 서로 바꿔 써도 된다(같은 파일 · 같은 해시 모양).
    public static class AdminCommand
    {
        const int PwMin = 8;

        sealed class Die : Exception { public Die(string m) : base(m) { } }

        // args = admin 다음 인자들(server/admin.js의 process.argv.slice(2)와 같은 자리)
        public static int Run(string[] args, Func<string, string> env, TextWriter stdout, TextWriter stderr)
        {
            try { return Main(args, env ?? Environment.GetEnvironmentVariable, stdout, stderr); }
            catch (Die e) { stderr.WriteLine("!! " + e.Message); return 1; }
            catch (Exception e) { stderr.WriteLine("!! " + e.Message); return 1; }
        }

        static string Arg(string[] a, string k) { int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        static JToken ReadJson(string f)
        {
            if (!File.Exists(f)) return null;
            return JsJson.Parse(File.ReadAllText(f, Encoding.UTF8));
        }

        static int Main(string[] a, Func<string, string> env, TextWriter stdout, TextWriter stderr)
        {
            string root = ServerPaths.RepoRoot();
            string config = Path.GetFullPath(Arg(a, "--config") ?? ServerPaths.DefaultConfig(root));
            string db = Path.GetFullPath(Arg(a, "--data") ?? ServerPaths.DefaultDataFile(root));
            string cmd = a.Length > 0 ? a[0] : null;
            var cfg = ReadJson(config) as JObject;
            if (cmd == "show")
            {
                if (cfg == null) throw new Die(config + " 이 없습니다. 서버를 한 번 켜면 만들어집니다.");
                stdout.WriteLine("관리자 이름: " + (JsValue.Truthy(cfg["adminId"]) ? JsValue.Str(cfg["adminId"]) : "admin"));
                stdout.WriteLine("암호: " + (JsValue.Truthy(cfg["adminHash"]) ? "해시로 정해짐 (adminHash)" : JsValue.Truthy(cfg["adminPassword"]) ? "옛 방식 — config.json의 adminPassword(원문)" : "정해지지 않음"));
                stdout.WriteLine("들어올 수 있는 곳: " + (cfg["adminFrom"] != null && cfg["adminFrom"].Type == JTokenType.String && (string)cfg["adminFrom"] == "tailnet" ? "이 컴퓨터와 Tailscale 안에서만" : "어디서나 (adminFrom: any)"));
                return 0;
            }
            if (cmd != "set" || a.Length < 2 || string.IsNullOrEmpty(a[1]) || a[1].StartsWith("--", StringComparison.Ordinal))
            {
                stdout.WriteLine("쓰는 법:\n  dotnet Etherion.Server.dll admin set <이름>   관리자 이름 · 암호 정하기\n  dotnet Etherion.Server.dll admin show         지금 설정 보기");
                return cmd != null ? 1 : 0;
            }
            string id = JsValue.Trim(a[1]);
            if (id.Length < 2 || id.Length > 16 || !Names.NameOk(id) || Regex.IsMatch(id, "^(손님|필멸자)")) throw new Die("이름은 2~16자, 글자 · 숫자 · 띄어쓰기와 _ - · . 만 쓸 수 있습니다.");
            if (ReadJson(db) is JObject dbo && dbo["users"] is JObject users)
            {
                var hit = users.Properties().FirstOrDefault(p => EmailCrypto.JsLower(p.Name) == EmailCrypto.JsLower(id) && !(p.Value is JObject u && JsValue.Truthy(u["admin"])));
                if (hit != null) throw new Die("「" + hit.Name + "」은 이미 있는 모험가 이름입니다. 다른 이름을 고르세요.");
            }
            string pw = env("ETHERION_ADMIN_PW");
            if (pw == null)
            {
                if (Console.IsInputRedirected) throw new Die("암호를 물어볼 수 없습니다. 터미널에서 실행하거나 환경 변수 ETHERION_ADMIN_PW 로 주세요.");
                pw = Ask(stdout, "관리자 「" + id + "」의 새 암호 (" + PwMin + "자 이상, 화면에 보이지 않습니다): ");
                if (Ask(stdout, "한 번 더: ") != pw) throw new Die("두 암호가 다릅니다. 바뀐 것은 없습니다.");
            }
            if (pw.Length < PwMin) throw new Die("암호는 " + PwMin + "자 이상으로 정해 주세요.");
            if (pw == "etherion" || EmailCrypto.JsLower(pw) == EmailCrypto.JsLower(id)) throw new Die("너무 쉬운 암호입니다.");
            // Object.assign({}, cfg || {}, { adminId, adminHash }) — 있던 열쇠는 제자리, 새 열쇠는 뒤에. 옛 방식의 원문 암호는 남기지 않는다
            var next = cfg != null ? (JObject)cfg.DeepClone() : new JObject();
            next["adminId"] = id; next["adminHash"] = Passwords.HashPw(pw);
            next.Remove("adminPassword");
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            string tmp = config + ".tmp";
            File.WriteAllText(tmp, JsJson.Stringify(next, "  ") + "\n", new UTF8Encoding(false));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(tmp, config, true);
            try { if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(config, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch (Exception) { }
            stdout.WriteLine("관리자 「" + id + "」의 암호 해시를 " + config + " 에 적었습니다 (adminId · adminHash).");
            if (pw.Length < 12) stdout.WriteLine("  알림: 암호가 짧은 편입니다. 바깥에 연 서버라면 12자 이상이나 config.json의 \"adminFrom\": \"tailnet\"(이 컴퓨터 · Tailscale 안에서만 관리자)을 권합니다.");
            stdout.WriteLine("  서버를 껐다 켜면 반영됩니다. 예전 관리자 로그인은 그때 모두 끊깁니다.");
            return 0;
        }

        // 암호를 화면에 찍지 않고 한 줄 받는다
        static string Ask(TextWriter stdout, string q)
        {
            stdout.Write(q); stdout.Flush();
            var sb = new StringBuilder();
            for (;;)
            {
                var k = Console.ReadKey(true);
                if (k.Key == ConsoleKey.Enter || (k.Modifiers.HasFlag(ConsoleModifiers.Control) && k.Key == ConsoleKey.D)) { stdout.WriteLine(); return sb.ToString(); }
                if (k.Modifiers.HasFlag(ConsoleModifiers.Control) && k.Key == ConsoleKey.C) { stdout.WriteLine(); Environment.Exit(130); }
                if (k.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; }
                else if (k.KeyChar != '\0') sb.Append(k.KeyChar);
            }
        }
    }
}
