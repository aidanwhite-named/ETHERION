using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Etherion.Client.PlayTests
{
    // 6단계 Task 9: 로그인 → 대기실에서 컴퓨터 판(서버 판 번호 · 시드, matchStart) → 사람 쪽 자동 입력으로 끝까지 → matchEnd(기록 · 두 덱) →
    //   로컬 서버 일꾼이 판을 다시 두어 확인 → 결과 창 줄이 "확인 중"에서 "판 확인 완료"로, 조각이 서버에서 늘어남. 기기 저장 폴더 · 서버 자료는 모두 임시.
    public sealed class RewardTests
    {
        float speed0; string devDir, srvDir; Process srv;

        [SetUp] public void Up() { speed0 = Pace.Speed; AutoPilot.Prefs(); }
        [TearDown]
        public void Down()
        {
            Pace.Speed = speed0; ResumeStore.Clear(); DeviceStore.UseDir(null);
            try { if (srv != null && !srv.HasExited) srv.Kill(); } catch (Exception) { }
            foreach (var d in new[] { devDir, srvDir }) try { if (d != null) Directory.Delete(d, true); } catch (Exception) { }
        }

        string StartServer()
        {
            srvDir = Path.Combine(Path.GetTempPath(), "etherion-play-srv-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(srvDir);
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            File.WriteAllText(Path.Combine(srvDir, "config.json"), new JObject { ["port"] = port, ["host"] = "127.0.0.1", ["adminPassword"] = Guid.NewGuid().ToString("N"), ["openBrowser"] = false, ["codeGapSec"] = 0 }.ToString());
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
            string args = "\"" + Path.Combine(root, "server", "server.js") + "\" --config \"" + Path.Combine(srvDir, "config.json") + "\" --data \"" + Path.Combine(srvDir, "db.json") + "\" --no-open";
            srv = Process.Start(new ProcessStartInfo(node, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = srvDir });
            srv.OutputDataReceived += (s, e) => { if (e.Data != null && (e.Data.Contains("검산") || e.Data.Contains("보상"))) Debug.Log("[server] " + e.Data); };
            srv.ErrorDataReceived += (s, e) => { if (e.Data != null) Debug.Log("[server err] " + e.Data); };
            srv.BeginOutputReadLine(); srv.BeginErrorReadLine();
            return "http://127.0.0.1:" + port;
        }

        static IEnumerator Await(Task t, string what, float sec = 30)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!t.IsCompleted) { Assert.Less(Time.realtimeSinceStartup - t0, sec, what); yield return null; }
            if (t.IsFaulted) throw t.Exception;
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Server_Match_Verified_Reward_On_Result()
        {
            string url = StartServer();
            var groups = DataBundle.Shared.Manifest.groups; string g0 = groups[2 % groups.Count], g1 = groups[3 % groups.Count];
            var net = new Net(new UnityTransport(), url);
            Task<bool> hello = null; float t0 = Time.realtimeSinceStartup;
            do { hello = net.Hello(); yield return Await(hello, "hello"); if (!hello.Result) yield return new WaitForSecondsRealtime(.3f); } while (!hello.Result && Time.realtimeSinceStartup - t0 < 20);
            Assert.IsTrue(hello.Result, "로컬 서버가 켜지지 않음");
            var agree = new JObject { ["agree"] = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true } };
            var reg = net.Register("보상시험", "longpassword1", new[] { g0 }, null, agree); yield return Await(reg, "가입");
            Assert.IsTrue(reg.Result.ok, reg.Result.msg);
            int gold0 = (int)net.Me["gold"];
            devDir = Path.Combine(Path.GetTempPath(), "etherion-play-dev-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            DeviceStore.UseDir(devDir); DeviceStore.Set(Online.KeyServer, url); DeviceStore.Set(Online.KeyToken, net.Token);

            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            if (screen.TitleOpen) screen.Menus.Title.Go();
            t0 = Time.realtimeSinceStartup;
            while (!(screen.Menus.Lobby.Open && Online.LoggedIn)) { Assert.Less(Time.realtimeSinceStartup - t0, 30f, "대기실에 들어가지 못함"); yield return null; }
            Pace.Speed = 3;
            screen.Menus.LaunchServerAi(g0, g1, "normal");
            t0 = Time.realtimeSinceStartup;
            while (screen.Session == null) { Assert.Less(Time.realtimeSinceStartup - t0, 30f, "판이 열리지 않음"); yield return null; }
            var pilot = new AutoPilot(screen);
            t0 = Time.realtimeSinceStartup;
            while (!screen.ResultOpen)
            {
                pilot.Step();
                Assert.Less(Time.realtimeSinceStartup - t0, 900f, "판이 끝나지 않았다 — 턴 " + screen.Session.M.turn);
                yield return null;
            }
            float t1 = Time.realtimeSinceStartup;
            Debug.Log("Reward: 판 " + (t1 - t0).ToString("0") + "초 · 턴 " + screen.Session.M.turn + " · " + screen.ResultHead + " · 줄: " + screen.RewardLine);
            while (screen.RewardLine == null || screen.RewardLine.StartsWith("판 끝을 서버에", StringComparison.Ordinal) || screen.RewardLine == MatchRewards.Checking)
            {
                Assert.Less(Time.realtimeSinceStartup - t1, 150f, "서버 확인이 오지 않음: " + screen.RewardLine);
                yield return null;
            }
            Debug.Log("Reward 줄: " + screen.RewardLine);
            StringAssert.StartsWith("판 확인 완료 (" + (screen.Session.M.winner == 0 ? "승리" : "패배") + ")", screen.RewardLine, "검산이 기기의 결과와 같고 보상이 들어옴");
            var me = Online.Net.Me;
            Assert.Greater((int)me["gold"], gold0, "서버가 조각을 넣음");
            var note = MatchRewards.Note(me, (string)(me["rewardLog"] as JArray).Last()["id"]);
            Assert.AreEqual(true, (bool)note["ok"]);
        }
    }
}
