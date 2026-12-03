using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Server.Api;
using Etherion.Server.Config;
using Etherion.Server.Core;
using Etherion.Server.Features;
using Etherion.Server.Json;
using Etherion.Server.Store;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Etherion.Server
{
    // 서버 하나 = 이 객체 하나. server.js의 맨 위 전역(CFG · db · R · LIMITS …)이 여기 필드가 된다.
    public sealed class EtherionServer : IAsyncDisposable
    {
        public const string Version = "3.27";   // server.js VERSION
        // auth.js LEGAL · PW_MIN
        public const string LegalTerms = "2026-11-24", LegalPrivacy = "2026-11-24";
        public const int PwMin = 8;

        public readonly ServerOptions Opt;
        public readonly IClock Clock;
        public readonly ServerLog Log;
        public readonly Cli Cli;
        public readonly ServerConfig Cfg;
        public readonly GameData Data;
        public readonly string GameDataDir, WebRoot;
        public readonly MailSettings Mail;
        public readonly JsonDb Db;
        public readonly HttpApi Api;
        public readonly Serial Serial;
        public readonly Limits Limits;
        public readonly Sessions Sessions;
        System.Threading.Timer _sweep;
        WebApplication _app;

        EtherionServer(ServerOptions o)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;   // RULINGS "문화권"
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Opt = o;
            Clock = o.Clock ?? new SystemClock();
            Log = new ServerLog(Clock, o.Out, o.Err);
            Cli = new Cli(o.Args);
            string cfgPath = Cli.Has("--config") ? Path.GetFullPath(Cli.Value("--config")) : ServerPaths.DefaultConfig(o.RepoRoot);
            Cfg = ServerConfig.Load(cfgPath, ServerPaths.DefaultDataFile(o.RepoRoot), o.Args, o.Env ?? (_ => null), Log);
            GameDataDir = Cli.Has("--gamedata") ? Path.GetFullPath(Cli.Value("--gamedata")) : ServerPaths.DefaultGameData(o.RepoRoot);
            WebRoot = Cli.Has("--web") ? Path.GetFullPath(Cli.Value("--web")) : ServerPaths.DefaultWeb(o.RepoRoot);
            Data = o.GameData ?? GameData.Load(GameDataDir);
            Db = JsonDb.Open(Cfg.DataFile, Clock, Log, () => Cfg.BackupKeep);   // 못 읽으면 StartupException (Node처럼 켜기를 멈춤)
            Mail = MailSettings.Of(Cfg["mail"]);
            Serial = new Serial(e => Log.Error("[놓친 오류] " + e));
            Db.UseRunner(a => Serial.Post(a));   // 300ms 쓰기도 큐 안에서
            var gap = Cfg["codeGapSec"];
            Limits = new Limits(Clock, gap == null || gap.Type == JTokenType.Null || gap.Type == JTokenType.Undefined ? (double?)null : JsValue.Num(gap));
            Sessions = new Sessions(this);
            Api = new HttpApi(this);
        }

        public static EtherionServer Create(ServerOptions o) { return new EtherionServer(o ?? new ServerOptions()); }

        public long Now { get { return Clock.NowMs; } }

        // auth.js emailRequired(): CFG.requireEmail == null ? mailer.real : !!CFG.requireEmail
        public bool EmailRequired
        {
            get
            {
                var t = Cfg["requireEmail"];
                return t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined ? Mail.Real : JsValue.Truthy(t);
            }
        }

        public JObject Legal() { return new JObject { ["terms"] = LegalTerms, ["privacy"] = LegalPrivacy }; }

        // GET /api/hello (server.js 717)
        public JObject Hello()
        {
            return new JObject
            {
                ["ok"] = true, ["etherion"] = true, ["version"] = Version, ["now"] = Now,
                ["auth"] = new JObject { ["code"] = true, ["mail"] = Mail.Real, ["emailRequired"] = EmailRequired, ["pwMin"] = PwMin },
                ["legal"] = Legal()
            };
        }

        // ---------- 켜기 · 끄기 ----------

        public WebApplication BuildApp()
        {
            var b = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = new string[0], ContentRootPath = AppContext.BaseDirectory });
            b.Logging.ClearProviders();
            b.WebHost.ConfigureKestrel(k =>
            {
                k.AddServerHeader = false;
                k.Limits.MaxConcurrentConnections = Cfg.MaxConnections;
                k.Limits.MaxRequestBodySize = null;   // 1e6 넘는 몸은 HttpApi가 400으로 (server.js readBody)
                var host = Cfg.Host;
                IPAddress ip;
                if (host == "0.0.0.0" || host == "" ) k.ListenAnyIP(Cfg.Port);
                else if (host == "localhost") k.ListenLocalhost(Cfg.Port);
                else if (IPAddress.TryParse(host, out ip)) k.Listen(ip, Cfg.Port);
                else k.ListenAnyIP(Cfg.Port);
            });
            var app = b.Build();
            app.Run(ctx => Api.Handle(ctx));
            return app;
        }

        public async Task StartAsync()
        {
            _app = BuildApp();
            await _app.StartAsync();
            Db.BackupDaily();
            _sweep = new System.Threading.Timer(_ => Serial.Post(Limits.Sweep), null, 10 * 60000, 10 * 60000);   // 10분마다 묵은 제한 기록 지우기
            PrintHeader();
            if (Cfg.OpenBrowser) OpenBrowser("http://localhost:" + BoundPort.ToString(CultureInfo.InvariantCulture));
        }

        // 실제로 붙은 포트 (--port 0이면 운영체제가 고른 것)
        public int BoundPort
        {
            get
            {
                var addrs = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
                var a = addrs.Addresses.First();
                return new Uri(a.Replace("://+", "://localhost").Replace("://*", "://localhost").Replace("[::]", "localhost")).Port;
            }
        }

        public string BaseUrl { get { return "http://127.0.0.1:" + BoundPort.ToString(CultureInfo.InvariantCulture); } }

        public async Task StopAsync()
        {
            if (_sweep != null) { _sweep.Dispose(); _sweep = null; }
            if (_app == null) return;
            var a = _app; _app = null;
            await a.StopAsync();
            await a.DisposeAsync();
        }

        // SIGINT · SIGTERM: 저장하고 끝냄 (server.js shutdown)
        public async Task ShutdownAsync()
        {
            await StopAsync();
            try { await Serial.Run(Db.ForceWrite); } catch (Exception e) { Log.Error(e); }
        }

        public async ValueTask DisposeAsync() { await StopAsync(); }

        void PrintHeader()
        {
            int port = BoundPort;
            Log.Line("\n  ETHERION 서버 v" + Version + " (C#)");
            Log.Line("  게임 주소   http://localhost:" + port.ToString(CultureInfo.InvariantCulture));
            foreach (var ip in LanAddrs()) Log.Line("  같은 와이파이  http://" + ip + ":" + port.ToString(CultureInfo.InvariantCulture));
            Log.Line("  데이터      " + Db.DbPath + "  (모험가 " + ((IUsers)Db).Count.ToString(CultureInfo.InvariantCulture) + "명)");
            Log.Line("  규칙        게임 데이터 " + GameDataDir + " · 카드 " + Data.CARD_LIST.Count.ToString(CultureInfo.InvariantCulture) + "종");
            Log.Line("  메일        " + (Mail.Real ? Mail.Provider + " — 인증 코드를 메일로 보냄" : "시험(코드를 이 창에 찍음) — 바깥에 열 때는 config.json의 mail을 채우세요") + (EmailRequired ? " · 가입에 이메일 필수" : ""));
            Log.Line("  끄기        이 창에서 Ctrl + C\n");
        }

        static string[] LanAddrs()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                    .Select(a => a.Address.ToString()).ToArray();
            }
            catch (Exception) { return new string[0]; }
        }

        static void OpenBrowser(string url)
        {
            try
            {
                if (OperatingSystem.IsMacOS()) Process.Start("open", url);
                else if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception) { }
        }
    }
}
