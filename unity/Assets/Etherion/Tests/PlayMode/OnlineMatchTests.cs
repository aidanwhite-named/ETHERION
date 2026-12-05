using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Etherion.Client.PlayTests
{
    // 6단계 Task 10: 로그인 → 대기실 "온라인 대전" → 방 만들기(화면) → 다른 기기(머리 없는 봇)가 들어와 준비 → 방장이 시작 →
    //   두 기기가 같은 서버 판에 붙는다 → 이 기기는 판 화면(자동 입력 · 코인 자동)으로, 봇은 OnlineSession으로 끝까지 → 결과 창 "방으로" → 방이 다시 대기.
    //   서버 · 기기 저장 폴더는 모두 임시(로컬 Node 서버).
    public sealed class OnlineMatchTests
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
        static IEnumerator Until(Func<bool> ok, string what, Func<string> info = null, float sec = 30)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!ok()) { if (Time.realtimeSinceStartup - t0 > sec) Assert.Fail("기다림 끝: " + what + (info != null ? " — " + info() : "")); yield return null; }
        }

        static readonly JObject Agree = new JObject { ["agree"] = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true } };

        // 다른 기기: 멀리건 그대로 · 준비마다 결정화 한 장 + 낼 수 있는 카드 모두 · 코인은 상대(화면) 결정을 기다리고 내 것은 넘어감 · 전투 끝 알림
        sealed class FoeBot
        {
            public OnlineSession S; public int Fights;
            string readyKey; bool fighting;
            public void Step()
            {
                var s = S; if (s == null || s.M.phase == "over" || fighting) return;
                if (s.Combat != null) { Fight(); return; }
                var n = s.Need;
                if (n.kind == NeedKind.Mulligan && n.who == s.Me) { s.Mulligan(new List<int>()); return; }
                if (n.kind != NeedKind.Prep || n.who != s.Me || s.AiThinking) return;
                string key = s.M.turn + ":" + s.M.phase;
                if (readyKey == key) return;
                readyKey = key;
                var me = s.M.players[s.Me];
                var big = me.hand.OrderByDescending(x => MatchFlow.CostOf(s.M, Engine.C(DataBundle.Shared, x))).FirstOrDefault();
                if (big != null) { int bu = big.uid; s.Act((m, p) => MatchFlow.ActCrystal(m, p, bu)); }
                foreach (var it in me.hand.ToList()) { int uid = it.uid; s.Act((m, p) => MatchFlow.ActPlace(m, p, uid, null)); }
                s.Ready();
            }
            async void Fight()
            {
                var s = S; var c = s.Fight; fighting = true;
                try
                {
                    int lastN = -1;
                    for (;;)
                    {
                        var st = c.Steps.FirstOrDefault(z => z.fx != null && z.fx.coin != null && z.fx.coin.n > lastN);
                        if (st == null) break;
                        var fc = st.fx.coin; lastN = fc.n;
                        var oc = new OnlineCoins(s, c, fc, false);
                        for (int side = 0; side < 2; side++)
                        {
                            if (!oc.Asks(side)) continue;
                            if (oc.Sides[side].human) { oc.Skip(side); continue; }
                            string k = OnlineSession.CoinKey(c.Turn, fc.n, side == 0 ? "a" : "d");
                            var sw = Stopwatch.StartNew();
                            while (s.FoeCoin(k) == null && s.Live && sw.Elapsed.TotalSeconds < 60) await Task.Delay(30);
                        }
                    }
                    if (s.Combat != c || s.M.phase == "over") return;
                    Fights++;
                    s.CombatDone();
                }
                finally { fighting = false; }
            }
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Room_To_Online_Match_On_Screen()
        {
            string url = StartServer();
            var groups = DataBundle.Shared.Manifest.groups; string g0 = groups[2 % groups.Count], g1 = groups[3 % groups.Count];
            var net = new Net(new UnityTransport(), url);
            Task<bool> hello = null; float t0 = Time.realtimeSinceStartup;
            do { hello = net.Hello(); yield return Await(hello, "hello"); if (!hello.Result) yield return new WaitForSecondsRealtime(.3f); } while (!hello.Result && Time.realtimeSinceStartup - t0 < 20);
            Assert.IsTrue(hello.Result, "로컬 서버가 켜지지 않음");
            var reg = net.Register("온라인화면", "longpassword1", new[] { g0 }, null, Agree); yield return Await(reg, "가입");
            Assert.IsTrue(reg.Result.ok, reg.Result.msg);
            var nb = new Net(new UnityTransport(), url);
            yield return Await(nb.Hello(), "hello B");
            var regB = nb.Register("온라인봇", "longpassword1", new[] { g1 }, null, Agree); yield return Await(regB, "가입 B");
            Assert.IsTrue(regB.Result.ok, regB.Result.msg);
            devDir = Path.Combine(Path.GetTempPath(), "etherion-play-dev-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            DeviceStore.UseDir(devDir); DeviceStore.Set(Online.KeyServer, url); DeviceStore.Set(Online.KeyToken, net.Token);

            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            if (screen.TitleOpen) screen.Menus.Title.Go();
            yield return Until(() => screen.Menus.Lobby.Open && Online.LoggedIn, "대기실");
            // 화면: 온라인 대전 → 방 만들기
            screen.Menus.ShowRooms(g0);
            var R = screen.Menus.Rooms;
            yield return Until(() => R.Open && R.Has("create"), "방 목록", () => R.PageText);
            Assert.IsTrue(R.Press("create")); R.SetText("title", "화면 시험 방"); Assert.IsTrue(R.Press("w:ok"));
            yield return Until(() => R.C.InRoom, "방 열림");
            string rid = (string)R.C.Room["id"];
            // 봇: 들어와 준비
            var j = nb.Req("POST", "/api/room", new JObject { ["a"] = "join", ["id"] = rid, ["flag"] = g1 }); yield return Await(j, "봇 입장");
            Assert.IsTrue(j.Result.ok, j.Result.msg);
            var rd = nb.Req("POST", "/api/room", new JObject { ["a"] = "ready", ["v"] = true }); yield return Await(rd, "봇 준비");
            yield return Until(() => R.C.FoeM != null && R.C.FoeM.Value<bool?>("ready") == true, "상대 준비가 보임", () => R.PageText);
            Assert.IsTrue(R.Press("ready"));
            yield return Until(() => R.Has("start"), "시작 단추", () => R.PageText);
            Assert.IsTrue(R.Press("start"));
            // 두 기기가 같은 판에
            yield return Until(() => screen.OnlineMatch != null && screen.Session != null, "판 화면", () => R.PageText, 40);
            Assert.IsFalse(R.Open, "방 화면은 닫힘");
            string mid = (string)R.C.Room["match"];
            var join = OnlineSession.Join(DataBundle.Shared, nb, mid); yield return Await(join, "봇 붙음");
            var bot = new FoeBot { S = join.Result }; bot.S.Start();
            Assert.AreEqual(1 - screen.OnlineMatch.Me, bot.S.Me, "두 기기는 서로 다른 자리");
            Pace.Speed = 3;
            var pilot = new AutoPilot(screen);
            t0 = Time.realtimeSinceStartup;
            while (!screen.ResultOpen)
            {
                pilot.Step(); bot.Step(); MainThread.Drain();
                Assert.Less(Time.realtimeSinceStartup - t0, 900f, "판이 끝나지 않았다 — 턴 " + screen.Session.M.turn + " · " + screen.OnlineMatch.Wait);
                yield return null;
            }
            Debug.Log("Online: 판 " + (Time.realtimeSinceStartup - t0).ToString("0") + "초 · 턴 " + screen.Session.M.turn + " · " + screen.ResultHead + " · 화면 수 " + pilot.Acts + " · 봇 전투 " + bot.Fights);
            yield return Until(() => bot.S.Result != null, "봇도 결과");
            Assert.AreEqual((int?)screen.OnlineMatch.Result["winner"], (int?)bot.S.Result["winner"], "두 기기의 승자가 같다");
            Assert.Greater(pilot.Acts, 0); Assert.Greater(bot.Fights, 0);
            // 결과 창 "방으로" → 방이 다시 대기
            screen.OnlineExit(true);
            yield return Until(() => R.Open && R.C.InRoom && R.C.Status == "wait", "방으로 돌아옴", () => R.PageText + " / " + R.C.Status, 40);
        }
    }
}
