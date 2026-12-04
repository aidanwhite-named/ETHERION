using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Etherion.Client.Tests
{
    // 6단계 Task 1: 통신 층 — 가짜 답으로 순서 · ack · 늦은 답 · soft 바뀐 칸만, 진짜 로컬 Node 서버로 가입 → 작업 → 다시 붙기
    public class NetTests
    {
        sealed class Fake : ITransport
        {
            public readonly List<(string method, string path, JObject body)> sent = new List<(string, string, JObject)>();
            public Func<string, JObject, (int, string)> answer;
            public Task<(int, string)> Send(string method, string url, string body, string token)
            {
                var path = url.Substring(url.IndexOf("/api", StringComparison.Ordinal));
                var b = body == null ? null : JObject.Parse(body);
                sent.Add((method, path, b));
                return Task.FromResult(answer(path, b));
            }
        }

        static (int, string) Ok(JObject j) { j["ok"] = true; return (200, j.ToString()); }
        static JObject MeSnap(int rev, int gold, JObject soft = null)
        {
            var me = new JObject { ["id"] = "가람", ["gold"] = gold, ["decks"] = new JObject() };
            if (soft != null) foreach (var p in soft.Properties()) me[p.Name] = p.Value;
            return new JObject { ["rev"] = rev, ["me"] = me };
        }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }
        static void Sync(Func<Task> f) { Task.Run(f).GetAwaiter().GetResult(); }

        [Test]
        public void Login_Applies_And_OpsCarrySeqAck()
        {
            var f = new Fake();
            int gold = 100;
            f.answer = (p, b) =>
            {
                if (p == "/api/login") { var j = MeSnap(1, gold, new JObject { ["opt"] = new JObject { ["x"] = 1 } }); j["token"] = "T"; return Ok(j); }
                if (p == "/api/ops")
                {
                    var ops = (JArray)b["ops"]; int last = (int)ops.Last["seq"];
                    var res = new JObject(); foreach (var o in ops) res[((int)o["seq"]).ToString()] = new JObject { ["ok"] = true, ["fn"] = o["fn"] };
                    gold += 10; var j = MeSnap(2 + last, gold); j["ack"] = last; j["results"] = res; return Ok(j);
                }
                return (404, "{\"ok\":false}");
            };
            var net = new Net(f, "http://x");
            string saved = null; net.TokenSaved = t => saved = t;
            var r = Sync(() => net.Login("가람", "pw"));
            Assert.IsTrue(r.ok); Assert.AreEqual("T", net.Token); Assert.AreEqual("T", saved);
            Assert.AreEqual(100, (int)net.Me["gold"]); Assert.AreEqual(1, (int)net.Me["opt"]["x"], "첫 스냅샷은 soft 칸도");
            var res = Sync(() => net.Run("buyCard", "C1", 1));
            Assert.AreEqual("buyCard", (string)res["fn"]);
            Assert.AreEqual(110, (int)net.Me["gold"], "서버 결과로만 바뀜");
            Assert.AreEqual(0, net.Pending);
            var body = f.sent.Last().body;
            Assert.AreEqual(net.Cid, (string)body["cid"]); Assert.AreEqual(1, (int)body["ops"][0]["seq"]); Assert.AreEqual("가람", (string)body["ops"][0]["target"]);
            Assert.IsNull(body["ops"][0]["sent"], "기기 표시는 보내지 않음");
        }

        [Test]
        public void Apply_IgnoresOldRev_And_KeepsLocalSoftEdits()
        {
            var net = new Net(new Fake { answer = (p, b) => (0, "") }, "http://x");
            Assert.IsTrue(net.Apply(MeSnap(5, 10, new JObject { ["a"] = 1, ["b"] = 1 }), true));
            Assert.IsFalse(net.Apply(MeSnap(4, 99)), "늦은 옛 답은 버림");
            Assert.AreEqual(10, (int)net.Me["gold"]);
            net.Me["a"] = 2;   // 이 기기에서 바꾼 칸
            Assert.IsTrue(net.Apply(MeSnap(6, 20, new JObject { ["a"] = 7, ["b"] = 3 })));
            Assert.AreEqual(2, (int)net.Me["a"], "기기에서 바꾼 칸은 그대로(곧 서버로)");
            Assert.AreEqual(3, (int)net.Me["b"], "다른 기기가 바꾼 칸은 받음");
            Assert.AreEqual(20, (int)net.Me["gold"]);
        }

        [Test]
        public void SoftFlush_SendsOnlyChangedFields_Merged()
        {
            var f = new Fake(); var got = new List<JObject>();
            f.answer = (p, b) =>
            {
                if (p == "/api/login") { var j = MeSnap(1, 0, new JObject { ["a"] = 1, ["b"] = 1, ["c"] = 1 }); j["token"] = "T"; return Ok(j); }
                got.Add(b); var ops = (JArray)b["ops"]; var k = MeSnap(9, 0, new JObject { ["a"] = 5, ["b"] = 1, ["c"] = 1 }); k["ack"] = ops.Last["seq"]; return Ok(k);
            };
            var net = new Net(f, "http://x"); net.FlushSoon = () => { };   // 줄만 세움
            Sync(() => net.Login("가람", "pw"));
            net.Me["a"] = 5; net.SoftFlush();
            net.Me.Remove("c"); net.SoftFlush();   // 같은 soft 작업에 합쳐짐
            Assert.AreEqual(1, net.Pending);
            Sync(() => net.Flush());
            var op = (JObject)got.Single()["ops"][0];
            Assert.AreEqual("soft", (string)op["fn"]);
            var patch = (JObject)op["args"][0];
            Assert.IsTrue((bool)patch["patch"]);
            CollectionAssert.AreEquivalent(new[] { "a" }, ((JObject)patch["fields"]).Properties().Select(x => x.Name).ToArray());
            CollectionAssert.AreEquivalent(new[] { "c" }, ((JArray)patch["drop"]).Select(x => (string)x).ToArray());
            Assert.AreEqual(0, net.Pending);
        }

        [Test]
        public void Unauthorized_LosesLogin()
        {
            var f = new Fake();
            f.answer = (p, b) => p == "/api/login" ? Ok(new JObject { ["token"] = "T", ["rev"] = 1, ["me"] = new JObject { ["id"] = "가" } }) : (401, "{\"ok\":false,\"auth\":false}");
            var net = new Net(f, "http://x"); int lost = 0; net.Lost += () => lost++;
            Sync(() => net.Login("가", "pw"));
            Sync(() => net.Sync());
            Assert.AreEqual(1, lost); Assert.IsNull(net.Token); Assert.IsNull(net.Me);
        }

        [Test]
        public void NoServer_IsNet()
        {
            var net = new Net(new Fake { answer = (p, b) => (0, "") }, "http://x");
            Assert.IsFalse(Sync(() => net.Hello()));
            var r = Sync(() => net.Login("a", "b")); Assert.IsFalse(r.ok); Assert.IsTrue(r.net);
        }

        // ── 진짜 서버 ──
        public sealed class LocalServer : IDisposable
        {
            public readonly string Url, Dir; Process p; readonly string node, root, args;
            public LocalServer()
            {
                Dir = Path.Combine(Path.GetTempPath(), "etherion-unity-net-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(Dir);
                int port; var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
                var cfg = new JObject { ["port"] = port, ["host"] = "127.0.0.1", ["adminPassword"] = Guid.NewGuid().ToString("N"), ["openBrowser"] = false, ["codeGapSec"] = 0 };
                File.WriteAllText(Path.Combine(Dir, "config.json"), cfg.ToString());
                root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ".."));
                node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
                args = "\"" + Path.Combine(root, "server", "server.js") + "\" --config \"" + Path.Combine(Dir, "config.json") + "\" --data \"" + Path.Combine(Dir, "db.json") + "\" --no-open";
                Url = "http://127.0.0.1:" + port;
                Start();
            }
            void Start()
            {
                p = Process.Start(new ProcessStartInfo(node, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = Dir });
                p.OutputDataReceived += (s, e) => { }; p.ErrorDataReceived += (s, e) => { }; p.BeginOutputReadLine(); p.BeginErrorReadLine();
                var sw = Stopwatch.StartNew();
                var probe = new Net(new HttpTransport(), Url);
                while (sw.ElapsedMilliseconds < 20000) { if (Task.Run(() => probe.Hello()).GetAwaiter().GetResult()) return; System.Threading.Thread.Sleep(200); }
                Dispose(); throw new Exception("로컬 서버가 켜지지 않음");
            }
            // 저장하고 끄기(SIGTERM — 서버가 db.json을 씀) → db.json 고치기 → 같은 주소 · 같은 자료로 다시 켜기. 토큰(sessions)은 남는다
            public void Restart(Action<JObject> edit)
            {
                using (var k = Process.Start(new ProcessStartInfo("/bin/kill", "-TERM " + p.Id) { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(5000);
                if (!p.WaitForExit(10000)) throw new Exception("로컬 서버가 꺼지지 않음");
                var path = Path.Combine(Dir, "db.json");
                var db = JObject.Parse(File.ReadAllText(path));
                edit?.Invoke(db);
                File.WriteAllText(path, db.ToString(Newtonsoft.Json.Formatting.None));
                Start();
            }
            // 거래 시험: 등록 이틀 전 · 대전 3판(서버 tradeBlock 통과)
            public static void Veteran(JObject db, string id) { var u = (JObject)db["users"][id]; u["created"] = (long)u["created"] - 3L * 86400000; u["stats"] = new JObject { ["w"] = 2, ["l"] = 1 }; }
            public void Dispose() { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } try { Directory.Delete(Dir, true); } catch (Exception) { } }
        }

        public static readonly JObject Agree = new JObject { ["agree"] = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true } };

        [Test, Timeout(90000)]
        public void LocalServer_Register_Op_Soft_Resume()
        {
            using (var srv = new LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => net.Hello())); Assert.GreaterOrEqual(net.PwMin, 6);
                var bad = Sync(() => net.Register("유니티시험", "longpassword", new[] { "B1" }));
                Assert.IsFalse(bad.ok, "동의 없이 가입 못 함"); StringAssert.Contains("동의", bad.msg);
                var r = Sync(() => net.Register("유니티시험", "longpassword", new[] { "B1" }, null, Agree));
                Assert.IsTrue(r.ok, r.msg); Assert.IsNotNull(net.Token);
                Assert.AreEqual("유니티시험", (string)net.Me["id"]);
                var deck = net.Me["decks"]["B1"]["cards"];
                var res = Sync(() => net.Run("saveDeck", "B1", deck, "유니티 덱"));
                Assert.IsTrue(res == null || res.Type != JTokenType.Object || res.Value<bool?>("ok") != false, "saveDeck: " + res);
                Assert.AreEqual("유니티 덱", (string)net.Me["decks"]["B1"]["name"]);
                net.Me["unityNote"] = "안녕"; Sync(() => net.Settle());
                Assert.AreEqual(0, net.Pending);
                var token = net.Token;
                var net2 = new Net(new HttpTransport(), srv.Url);
                var rs = Sync(() => net2.Resume(token));
                Assert.IsTrue(rs.ok, rs.msg);
                Assert.AreEqual("안녕", (string)net2.Me["unityNote"], "soft 칸이 서버에 남음");
                Assert.AreEqual("유니티 덱", (string)net2.Me["decks"]["B1"]["name"]);
                Sync(() => net2.Logout()); Assert.IsNull(net2.Token);
                var gone = Sync(() => new Net(new HttpTransport(), srv.Url).Resume(token));
                Assert.IsFalse(gone.ok, "로그아웃한 토큰은 끝");
                var again = Sync(() => net.Login("유니티시험", "longpassword"));
                Assert.IsTrue(again.ok, again.msg);
            }
        }
    }
}
