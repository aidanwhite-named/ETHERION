using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Config
{
    // server.js 54–96 loadConfig()와 같은 일:
    //   1) config.json을 읽는다(없으면 {} · 깨졌으면 알리고 {})  2) DEFAULT_CONFIG 위에 덮는다(모르는 키도 그대로)
    //   3) 파일이 없었으면 아무도 모르는 adminPassword를 만들어 파일을 쓴다(600)
    //   4) secret · emailEncKey(64자 hex)가 없으면 만들어 파일에 덧붙인다(파일의 다른 키는 그대로)
    //   5) 환경 변수 PORT · --no-open · --port · --data 로 덮는다 (C#만: --host)
    //   cfg는 JObject 그대로(Raw) — 모르는 키를 지키고 Node와 같은 파일 모양으로 다시 쓰기 위해. 읽기 도우미는 그 위에서 JS 뜻으로 읽는다.
    public sealed class ServerConfig
    {
        public const string DefaultsJson = "{\"port\":8787,\"host\":\"0.0.0.0\",\"adminPassword\":\"\",\"openBrowser\":true,\"backupKeep\":14,\"adminFrom\":\"any\",\"adminHours\":720,\"adminId\":\"admin\",\"adminHash\":\"\"}";

        public JObject Raw;
        public string ConfigPath;
        public string DefaultDataFile;

        static bool Hex64(JToken t) { return Regex.IsMatch(JsValue.Truthy(t) ? JsValue.Str(t) : "", "^[0-9a-f]{64}\\z"); }

        public static ServerConfig Load(string configPath, string defaultDataFile, string[] args, Func<string, string> env, ServerLog log)
        {
            var cli = new Cli(args);
            JObject c = new JObject();
            try
            {
                var parsed = JsJson.Parse(File.ReadAllText(configPath, Encoding.UTF8));
                if (parsed is JObject o) c = o;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception e) { log.Error("config.json을 읽지 못했습니다: " + e.Message); }

            var cfg = (JObject)JsJson.Parse(DefaultsJson);
            foreach (var p in c.Properties()) cfg[p.Name] = p.Value.DeepClone();

            if (!File.Exists(configPath))
            {
                cfg["adminPassword"] = Tokens.Base64Url(RandomNumberGenerator.GetBytes(12));
                WriteFile(configPath, JsJson.Stringify(cfg, "  ") + "\n");
                log.Line("  관리자 암호를 새로 만들어 " + configPath + " 의 adminPassword에 적었습니다. 그 파일을 열어 확인하세요.");
            }
            if (!Hex64(cfg["secret"]) || !Hex64(cfg["emailEncKey"]))
            {
                if (!Hex64(cfg["secret"])) cfg["secret"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                if (!Hex64(cfg["emailEncKey"])) cfg["emailEncKey"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                JObject cur = new JObject();
                try { if (JsJson.Parse(File.ReadAllText(configPath, Encoding.UTF8)) is JObject o2) cur = o2; } catch (Exception) { }
                cur["secret"] = cfg["secret"].DeepClone();
                cur["emailEncKey"] = cfg["emailEncKey"].DeepClone();
                try
                {
                    WriteFile(configPath, JsJson.Stringify(cur, "  ") + "\n");
                    log.Line("  계정 열쇠를 새로 만들어 " + configPath + " 에 적었습니다(secret · emailEncKey). 이 파일을 따로 안전하게 보관하세요.");
                }
                catch (Exception e) { log.Error("config.json에 계정 열쇠를 적지 못했습니다: " + e.Message); }
            }
            string port = env("PORT");
            if (!string.IsNullOrEmpty(port)) cfg["port"] = JsValue.NumToken(JsValue.Num(port));
            if (cli.Has("--no-open")) cfg["openBrowser"] = false;
            if (cli.Has("--port")) cfg["port"] = JsValue.NumToken(JsValue.Num(cli.Value("--port")));
            if (cli.Has("--data")) cfg["dataFile"] = Path.GetFullPath(cli.Value("--data"));
            if (cli.Has("--host")) cfg["host"] = cli.Value("--host");   // C#만 (시험 · 옆 포트 서버를 127.0.0.1에)
            return new ServerConfig { Raw = cfg, ConfigPath = configPath, DefaultDataFile = defaultDataFile };
        }

        // fs.writeFileSync(path, text, { mode: 0o600 }) — 새로 만들 때만 600 (있는 파일의 권한은 그대로, Node와 같음)
        public static void WriteFile(string path, string text)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            var opt = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.Read };
            if (!OperatingSystem.IsWindows()) opt.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var fs = new FileStream(path, opt))
            {
                var b = new UTF8Encoding(false).GetBytes(text);
                fs.Write(b, 0, b.Length);
            }
        }

        // ---------- 읽기 도우미 (JS 뜻) ----------
        public JToken this[string k] { get { return Raw[k]; } }
        public int Port { get { double d = JsValue.Num(Raw["port"]); return double.IsNaN(d) ? -1 : Convert.ToInt32(Math.Truncate(d)); } }
        public string Host { get { return JsValue.Str(Raw["host"]); } }
        public bool OpenBrowser { get { return JsValue.Truthy(Raw["openBrowser"]); } }
        public double BackupKeep { get { return JsValue.Num(Raw["backupKeep"]); } }
        public string AdminFrom { get { return Raw["adminFrom"] == null ? null : JsValue.Str(Raw["adminFrom"]); } }
        public double AdminHours { get { return JsValue.Num(Raw["adminHours"]); } }
        public string AdminHash { get { return JsValue.Truthy(Raw["adminHash"]) ? JsValue.Str(Raw["adminHash"]) : ""; } }
        public string AdminPassword { get { return JsValue.Truthy(Raw["adminPassword"]) ? JsValue.Str(Raw["adminPassword"]) : ""; } }
        public string Secret { get { return JsValue.Str(Raw["secret"]); } }
        public string EmailEncKey { get { return JsValue.Str(Raw["emailEncKey"]); } }
        // String(CFG.adminId || "admin").trim()
        public string AdminName { get { return JsValue.Trim(JsValue.Truthy(Raw["adminId"]) ? JsValue.Str(Raw["adminId"]) : "admin"); } }
        // CFG.dataFile || DB_FILE
        public string DataFile { get { return JsValue.Truthy(Raw["dataFile"]) ? JsValue.Str(Raw["dataFile"]) : DefaultDataFile; } }
        // Math.max(50, +CFG.maxConnections || 1000)
        public int MaxConnections { get { double d = JsValue.Num(Raw["maxConnections"]); if (d == 0 || double.IsNaN(d)) d = 1000; return Convert.ToInt32(Math.Min(int.MaxValue, Math.Max(50, d))); } }
    }
}
