using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Tests
{
    // 시험 도우미: 빈 임시 폴더 · 한 번만 읽는 게임 데이터 · 127.0.0.1 빈 포트에 띄운 서버
    public static class TestKit
    {
        static readonly Lazy<GameData> _data = new Lazy<GameData>(() => GameData.Load(ServerPaths.DefaultGameData(ServerPaths.RepoRoot())));
        public static GameData Data { get { return _data.Value; } }
        public static string Root { get { return ServerPaths.RepoRoot(); } }

        public static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "etherion-cs-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        public static string Fixture(string name) { return Path.Combine(AppContext.BaseDirectory, "Fixtures", name); }

        // 서버 하나 (config.json · db.json은 임시 폴더에)
        public static EtherionServer Make(string dir, IClock clock = null, StringWriter output = null, params string[] extra)
        {
            var args = new List<string> { "--config", Path.Combine(dir, "config.json"), "--data", Path.Combine(dir, "db.json"), "--no-open", "--host", "127.0.0.1", "--port", "0" };
            args.AddRange(extra);
            return EtherionServer.Create(new ServerOptions
            {
                Args = args.ToArray(), Env = _ => null, Clock = clock ?? new SystemClock(),
                Out = output ?? new StringWriter(), Err = output ?? new StringWriter(), GameData = Data
            });
        }

        public static async Task<EtherionServer> Start(string dir, IClock clock = null, StringWriter output = null, params string[] extra)
        {
            var s = Make(dir, clock, output, extra);
            await s.StartAsync();
            return s;
        }

        public static HttpClient Client(EtherionServer s) { return new HttpClient { BaseAddress = new Uri(s.BaseUrl), Timeout = TimeSpan.FromSeconds(30) }; }

        public static async Task<(int status, JToken body, HttpResponseMessage res)> Post(HttpClient c, string path, string json, string token = null, IDictionary<string, string> headers = null)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            if (token != null) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            if (headers != null) foreach (var kv in headers) req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
            var res = await c.SendAsync(req);
            var text = await res.Content.ReadAsStringAsync();
            return ((int)res.StatusCode, text.Length > 0 ? JsJson.Parse(text) : null, res);
        }

        public static async Task<(int status, JToken body, HttpResponseMessage res)> Get(HttpClient c, string path, string token = null)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, path);
            if (token != null) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            var res = await c.SendAsync(req);
            var text = await res.Content.ReadAsStringAsync();
            return ((int)res.StatusCode, text.Length > 0 ? JsJson.Parse(text) : null, res);
        }
    }
}
