using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 7단계 Task 2: 데이터 묶음 · 최소 앱 버전 — 버전 셈이 서버와 같음 · 받은 묶음 넣기(버전 · 최소 앱 · 읽힘) · 기기에 둔 묶음을 먼저 읽음 ·
    //   hello로 확인 → 내려받기 → 바꾸기 · 옛 앱은 업데이트 · 진짜 로컬 서버(머리글 · 옛 데이터 거절 · 같은 버전이면 받지 않음)
    public class DataSyncTests
    {
        string dir;
        [SetUp] public void Up() { dir = Path.Combine(Path.GetTempPath(), "etherion-data-" + Guid.NewGuid().ToString("N").Substring(0, 8)); DataBundle.StoreDirOverride = dir; DataBundle.ResetForTests(); var _ = DataBundle.AppVersion + DataBundle.Version; }
        [TearDown] public void Down() { DataBundle.ResetForTests(); DataBundle.StoreDirOverride = null; DataBundle.ForgetLoaded(); try { Directory.Delete(dir, true); } catch (Exception) { } }

        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }

        // 묶음 하나를 조금 바꾼 꼴(app.json minApp) — 서버가 새 데이터를 낸 것처럼
        static string Variant(string minApp)
        {
            var files = DataBundle.Files();
            files["app.json"] = "{\n  \"minApp\": \"" + minApp + "\"\n}\n";
            var sorted = new System.Collections.Generic.SortedDictionary<string, string>(files, StringComparer.Ordinal);
            return JsonConvert.SerializeObject(sorted, Formatting.None) + "\n";
        }

        sealed class Fake : ITransport
        {
            public Func<string, (int, string)> answer; public int downloads;
            public Task<(int, string)> Send(string method, string url, string body, string token)
            {
                var path = url.Substring(url.IndexOf("/api", StringComparison.Ordinal));
                if (path.StartsWith("/api/data", StringComparison.Ordinal)) downloads++;
                return Task.FromResult(answer(path));
            }
        }
        static Fake Hello(string v, string minApp, string bundle)
        {
            var f = new Fake();
            f.answer = p => p == "/api/hello" ? (200, new JObject { ["ok"] = true, ["etherion"] = true, ["data"] = new JObject { ["v"] = v, ["minApp"] = minApp, ["update"] = "https://example.invalid/get" } }.ToString())
                : p == "/api/data?v=" + v ? (200, bundle) : (404, "{\"ok\":false}");
            return f;
        }

        [Test]
        public void Version_SameAsServer_And_CmpVer()
        {
            var text = DataBundle.EmbeddedText();
            var v = DataBundle.VersionOf(text);
            Assert.AreEqual(v, DataBundle.Version, "지금 쓰는 묶음 = 앱에 든 것(시험)");
            Assert.AreEqual(v, ClientStamp.Data); Assert.AreEqual(Application.version, ClientStamp.App);
            var r = LangTestsNode.Run("-e \"const B=require('./server/databundle.js');process.stdout.write(B.versionOf(B.bundleText(B.readDir('unity/Packages/com.etherion.core/Data'))))\"");
            Assert.AreEqual(0, r.code, r.output);
            Assert.AreEqual(v, r.output.Trim(), "서버가 셈한 데이터 버전과 같음(앱에 든 묶음 = Core Data)");
            Assert.AreEqual(0, DataBundle.CmpVer("0.1.0", "0.1")); Assert.Less(DataBundle.CmpVer("0.1.0", "0.2.0"), 0); Assert.Greater(DataBundle.CmpVer("1.10.0", "1.9.9"), 0);
        }

        [Test]
        public void Store_Checks_Then_Apply_And_LoadStored()
        {
            var cur = DataBundle.Version;
            var text = Variant("0.0.1"); var v = DataBundle.VersionOf(text);
            Assert.AreNotEqual(cur, v);
            Assert.IsNotNull(DataBundle.Store(text, "0000000000000000"), "버전이 맞지 않으면 거절");
            Assert.IsNotNull(DataBundle.Store(Variant("99.0.0"), DataBundle.VersionOf(Variant("99.0.0"))), "새 앱이 필요한 묶음 거절");
            Assert.IsNotNull(DataBundle.Store("{\"manifest.json\":\"{}\"}\n", DataBundle.VersionOf("{\"manifest.json\":\"{}\"}\n")), "읽히지 않는 묶음 거절");
            Assert.IsFalse(DataBundle.HasPending);
            Assert.IsNull(DataBundle.Store(text, v));
            Assert.IsTrue(DataBundle.HasPending); Assert.AreEqual(v, DataBundle.PendingVersion);
            Assert.AreEqual(cur, DataBundle.Version, "바꾸기 전에는 그대로");
            Assert.IsTrue(DataBundle.ApplyPending());
            Assert.AreEqual(v, DataBundle.Version); Assert.AreEqual(v, ClientStamp.Data, "머리글도 새 버전");
            Assert.Greater(DataBundle.Shared.CARD_LIST.Count, 100);
            // 다시 켠 것처럼: 기기에 둔 묶음을 먼저 읽음
            var keep = File.ReadAllText(Path.Combine(dir, "current.json"));
            DataBundle.ResetForTests(); File.WriteAllText(Path.Combine(dir, "current.json"), keep);
            Assert.AreEqual(v, DataBundle.Version, "기기에 둔 묶음");
            Assert.AreEqual(cur, DataBundle.Embedded);
            // 망가진 파일이면 앱에 든 것
            DataBundle.ResetForTests(); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "current.json"), "{깨짐");
            Assert.AreEqual(cur, DataBundle.Version, "망가지면 앱에 든 묶음");
        }

        [Test]
        public void Check_Downloads_Then_Update()
        {
            var text = Variant("0.0.1"); var v = DataBundle.VersionOf(text);
            var f = Hello(v, "0.0.1", text); var net = new Net(f, "http://x");
            Assert.IsTrue(Sync(() => net.Hello()));
            int changed = 0; Action on = () => changed++; DataSync.Changed += on;
            try
            {
                Assert.IsTrue(Sync(() => DataSync.Check(net)), "받아 둠");
                Assert.AreEqual(1, f.downloads); Assert.AreEqual(v, DataBundle.PendingVersion); Assert.IsNull(DataSync.UpdateNeeded); Assert.AreEqual(1, changed);
                Assert.IsTrue(Sync(() => DataSync.Check(net)), "다시 물어도 또 받지 않음"); Assert.AreEqual(1, f.downloads);
                DataBundle.ApplyPending();
                Assert.IsFalse(Sync(() => DataSync.Check(net)), "같은 버전이면 할 일 없음"); Assert.AreEqual(1, f.downloads);
                // 깨진 내려받기: 버전이 맞지 않으면 넣지 않음
                var bad = Hello(DataBundle.VersionOf(Variant("0.0.2")), "0.0.1", text); var nb = new Net(bad, "http://x"); Sync(() => nb.Hello());
                Assert.IsFalse(Sync(() => DataSync.Check(nb))); StringAssert.Contains("버전", DataSync.LastError);
                // 옛 앱: 받지 않고 업데이트 안내
                var up = Hello(DataBundle.VersionOf(Variant("99.0.0")), "99.0.0", Variant("99.0.0")); var nu = new Net(up, "http://x"); Sync(() => nu.Hello());
                Assert.IsFalse(Sync(() => DataSync.Check(nu)));
                Assert.AreEqual("99.0.0", DataSync.UpdateNeeded); Assert.AreEqual("https://example.invalid/get", DataSync.UpdateUrl); Assert.AreEqual(0, up.downloads);
                Sync(() => DataSync.Check(net)); Assert.IsNull(DataSync.UpdateNeeded, "앱이 맞는 서버면 풀림");
            }
            finally { DataSync.Changed -= on; }
        }

        [Test, Timeout(90000)]
        public void LocalServer_Headers_Stale_Rejected()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => net.Hello()));
                Assert.AreEqual(DataBundle.Version, (string)net.Info["data"]["v"], "서버의 지금 데이터 = 앱에 든 묶음");
                Assert.IsFalse(Sync(() => DataSync.Check(net)), "같으면 받지 않음");
                var reg = Sync(() => net.Register("묶음시험", "longpassword", new[] { "B1" }, null, NetTests.Agree));
                Assert.IsTrue(reg.ok, reg.msg);
                var (mid, _, msg) = Sync(() => MatchRewards.Start(net, "B1"));
                Assert.IsNotNull(mid, "지금 데이터: 판 번호 받음 " + msg);
                var real = ClientStamp.Data;
                try
                {
                    ClientStamp.Data = "0123456789abcdef";
                    var (mid2, _, msg2) = Sync(() => MatchRewards.Start(net, "B1"));
                    Assert.IsNull(mid2, "옛 데이터 머리글: 서버가 거절");
                    StringAssert.Contains("카드 데이터", msg2);
                    var room = Sync(() => net.Req("POST", "/api/room", new JObject { ["a"] = "create", ["title"] = "판", ["flag"] = "B1" }));
                    Assert.IsFalse(room.ok, "옛 데이터: 방 만들기 거절");
                }
                finally { ClientStamp.Data = real; }
            }
        }
    }

    // node 한 줄 돌리기(LangTests와 같은 길)
    static class LangTestsNode
    {
        public static (int code, string output) Run(string args)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = root, StandardOutputEncoding = System.Text.Encoding.UTF8 });
            var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
            p.WaitForExit();
            return (p.ExitCode, o.Result + e.Result);
        }
    }
}
