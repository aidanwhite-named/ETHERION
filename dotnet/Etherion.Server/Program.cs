using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Etherion.Server
{
    // dotnet Etherion.Server.dll admin set <이름> | show [--config …] [--data …]   (server/admin.js)
    // dotnet Etherion.Server.dll backup [--out 폴더] [--signing] | list <묶음> | restore <묶음>   (server/backup.js)
    // dotnet Etherion.Server.dll [serve] [--port N] [--data db.json] [--config config.json] [--no-open] [--host 127.0.0.1] [--gamedata Data/] [--web 폴더]
    //   환경 변수 PORT도 받는다(server.js와 같음).
    public static class Program
    {
        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            // 파일 도구(server/admin.js · server/backup.js와 같은 일 — 서버 계획 Task 23)
            if (args.Length > 0 && args[0] == "admin") return Tools.AdminCommand.Run(args.Skip(1).ToArray(), null, Console.Out, Console.Error);
            if (args.Length > 0 && args[0] == "backup") return Tools.BackupCommand.Run(args.Skip(1).ToArray(), Console.Out, Console.Error);
            if (args.Length > 0 && args[0] == "serve") { var a = new string[args.Length - 1]; Array.Copy(args, 1, a, 0, a.Length); args = a; }
            return Serve(args).GetAwaiter().GetResult();
        }

        static async Task<int> Serve(string[] args)
        {
            EtherionServer s;
            try { s = EtherionServer.Create(new ServerOptions { Args = args }); }
            catch (StartupException e) { Console.Error.WriteLine(e.Message); return 1; }
            try { await s.StartAsync(); }
            catch (IOException e) when (e.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase) || e.InnerException is System.Net.Sockets.SocketException)
            {
                Console.Error.WriteLine("\n!! " + s.Cfg.Port.ToString(CultureInfo.InvariantCulture) + "번 포트를 이미 쓰고 있습니다. 서버가 이미 켜져 있는지 보거나, server/config.json의 port를 바꾸세요.");
                return 1;
            }
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Console.CancelKeyPress += (o, e) => { e.Cancel = true; done.TrySetResult(true); };
            AppDomain.CurrentDomain.ProcessExit += (o, e) => { done.TrySetResult(true); };
            using (System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; done.TrySetResult(true); }))
            {
                await done.Task;
            }
            s.Log.Line("\n저장하고 끝냅니다…");
            await s.ShutdownAsync();
            return 0;
        }
    }

    // 켜기를 멈춰야 하는 문제(깨진 db.json 등) — 글은 Node와 같게 찍고 1로 끝낸다
    public sealed class StartupException : Exception
    {
        public StartupException(string msg) : base(msg) { }
    }
}
