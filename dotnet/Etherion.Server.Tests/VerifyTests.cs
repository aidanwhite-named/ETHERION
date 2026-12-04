using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Core.Online;
using Etherion.Server.Core;
using Etherion.Server.Features;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 15: 컴퓨터 판 검산 + 보상 (server.js 462–501 · server/replay.js)
    public class VerifyTests
    {
        static readonly JObject Agree = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true };

        // tools/csharp_server/replay_vec.js: JS가 기록한 판 + replay.js 길로 다시 둔 정답
        static readonly Lazy<List<JObject>> Vec = new Lazy<List<JObject>>(() =>
        {
            var psi = new ProcessStartInfo("node") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add(Path.Combine(TestKit.Root, "tools", "csharp_server", "replay_vec.js")); psi.ArgumentList.Add("12");
            using var p = Process.Start(psi);
            string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd(); p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException(e);
            return o.Split('\n').Where(l => l.Trim().Length > 0).Select(l => (JObject)JsJson.Parse(l)).ToList();
        });

        sealed class Rig : IAsyncDisposable
        {
            public StringWriter Out = new StringWriter();
            public EtherionServer S;
            public string Dir = TestKit.TempDir();

            public async Task<Rig> Up(string db = null)
            {
                File.WriteAllText(Path.Combine(Dir, "config.json"), "{\"codeGapSec\":0}");
                if (db != null) File.WriteAllText(Path.Combine(Dir, "db.json"), db);
                S = await TestKit.Start(Dir, null, Out);
                return this;
            }

            public async Task<string> Reg(string id)
            {
                using var c = TestKit.Client(S);
                var r = await TestKit.Post(c, "/api/register", JsJson.Stringify(new JObject { ["id"] = id, ["pw"] = "longpassword", ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone() }));
                Assert.True((bool)r.body["ok"], (string)r.body["msg"]);
                return (string)r.body["token"];
            }

            // 판 기록 하나를 검산 대기로 (Store.matchEnd가 남기는 꼴)
            public Task Queue(string mid, string uid, JObject job, bool sent = false)
            {
                return S.Serial.Run(() =>
                {
                    var D = S.Db.Root["matches"] as JObject ?? (JObject)(S.Db.Root["matches"] = new JObject());
                    D[mid] = new JObject { ["uid"] = uid, ["mode"] = "ai", ["trial"] = false, ["group"] = "B1", ["stage"] = null, ["at"] = S.Now, ["slot"] = new JObject(), ["water"] = new JArray(), ["arcade"] = 0, ["seed"] = job["seed"], ["state"] = "queued", ["job"] = job, ["end"] = S.Now };
                    if (sent) D[mid]["sent"] = true;
                    S.Verify.Queue();
                });
            }

            public async Task<string> State(string mid, int ms = 20000)
            {
                var sw = Stopwatch.StartNew();
                while (true)
                {
                    var st = await S.Serial.Run(() => (string)S.Db.Root["matches"]?[mid]?["state"]);
                    if (st != "queued" || sw.ElapsedMilliseconds > ms) return st;
                    await Task.Delay(30);
                }
            }

            public async ValueTask DisposeAsync() { if (S != null) await S.DisposeAsync(); }
        }

        static void SameResult(JObject want, JObject got, string what)
        {
            Assert.True(got["error"] == null, what + ": " + got["error"]);
            Assert.True(JToken.DeepEquals(want["winner"], got["winner"]), what + " winner");
            Assert.Equal((int)want["turn"], (int)got["turn"]);
            Assert.Equal(want["broken"].Select(x => (string)x), got["broken"].Select(x => (string)x));
            Assert.Equal((int)want["kills"], (int)got["kills"]);
        }

        [Fact]
        public async Task Verify_QueuedMatch_SettlesWithCoreReplay()
        {
            // 일꾼 그대로: JS가 다시 둔 결과와 승패 · 턴 · 부서진 카드 · 처치가 같다 (보통 · 어려움 · 원정 규칙)
            foreach (var v in Vec.Value) SameResult((JObject)v["want"], ServerReplay.Run(TestKit.Data, v["job"]), (string)v["job"]["p0"]["group"] + " seed " + v["job"]["seed"]);
            Assert.Contains(Vec.Value, v => (string)v["job"]["p1"]["ai"] == "hard");

            // 서버 길: 대기열 → 일꾼 → matchSettle → 기록 줄
            await using var r = await new Rig().Up();
            await r.Reg("가람");
            var v0 = Vec.Value[0]; var job = (JObject)v0["job"].DeepClone(); var want = (JObject)v0["want"];
            ((JObject)job["p0"])["name"] = "가람";
            await r.Queue("R1", "가람", job);
            Assert.Equal("done", await r.State("R1"));
            var log = r.Out.ToString();
            bool won = (int)want["winner"] == 0;
            Assert.Contains("] 검산 가람 " + (won ? "승" : "패") + " " + want["turn"] + "턴 부서짐 " + ((JArray)want["broken"]).Count + (won != (bool)job["claim"]["won"] ? " (기기의 말과 다름)" : "") + " ", log);
            var m = await r.S.Serial.Run(() => (JObject)r.S.Db.Root["matches"]["R1"].DeepClone());
            Assert.Null(m["job"]);   // matchSettle이 지움
            var note = await r.S.Serial.Run(() => r.S.Db.Root["users"]["가람"]["rewardLog"]?.Last?.DeepClone());
            Assert.Equal("R1", (string)note["id"]);
            Assert.Equal(won, (bool)note["won"]);
        }

        [Fact]
        public async Task Verify_ClaimMismatch_Logged()
        {
            await using var r = await new Rig().Up();
            await r.Reg("가람");
            var v0 = Vec.Value[0]; var job = (JObject)v0["job"].DeepClone();
            bool won = (int)v0["want"]["winner"] == 0;
            job["claim"]["won"] = !won;   // 기기가 다르게 말함
            await r.Queue("R2", "가람", job);
            Assert.Equal("done", await r.State("R2"));
            Assert.Contains(" (기기의 말과 다름)", r.Out.ToString());
            // 일꾼이 못 둔 판: 실패 글 · 보상 없음
            var bad = (JObject)job.DeepClone(); bad["p1"] = "x";
            await r.Queue("R3", "가람", bad);
            Assert.Equal("done", await r.State("R3"));
            Assert.Matches(@"\] 검산 가람 실패: ", r.Out.ToString());
            var note = await r.S.Serial.Run(() => r.S.Db.Root["users"]["가람"]["rewardLog"].Last.DeepClone());
            Assert.False((bool)note["ok"]);
            Assert.StartsWith("판을 다시 두지 못했습니다 (", (string)note["msg"]);
        }

        [Fact]
        public async Task Verify_RestartRequeues()
        {
            // 보낸 채(sent) 꺼진 판은 다시 켜면 다시 검산한다
            var job = (JObject)Vec.Value[1]["job"].DeepClone();
            await using (var r1 = await new Rig().Up())
            {
                await r1.Reg("가람");
                r1.S.Verify.Work = (d, j) => { Thread.Sleep(Timeout.Infinite); return null; };   // 끝나지 않는 일꾼 = 꺼짐 흉내
                await r1.Queue("R4", "가람", job);
                Assert.True(await r1.S.Serial.Run(() => (bool)r1.S.Db.Root["matches"]["R4"]["sent"]));
                await r1.S.ShutdownAsync();
                var db = File.ReadAllText(Path.Combine(r1.Dir, "db.json"));
                Assert.Contains("\"sent\": true", db.Replace("\"sent\":true", "\"sent\": true"));
                await using var r2 = await new Rig { Dir = r1.Dir }.Up();
                Assert.Equal("done", await r2.State("R4"));
                Assert.Contains("] 검산 가람 ", r2.Out.ToString());
            }
        }

        [Fact]
        public async Task Verify_Timeout120_Error()
        {
            Assert.Equal(120000, Verify.TimeoutMsDefault);
            await using var r = await new Rig().Up();
            await r.Reg("가람");
            var gate = new ManualResetEventSlim(false);
            int calls = 0;
            r.S.Verify.TimeoutMs = 300;
            r.S.Verify.Work = (d, j) => { if (Interlocked.Increment(ref calls) == 1) gate.Wait(); return ServerReplay.Run(d, j); };
            await r.Queue("T1", "가람", (JObject)Vec.Value[0]["job"].DeepClone());
            await r.Queue("T2", "가람", (JObject)Vec.Value[1]["job"].DeepClone());
            Assert.Equal("done", await r.State("T1"));
            var log = r.Out.ToString();
            Assert.Contains("] 검산 시간 넘김 — 일꾼을 다시 띄움", log);
            Assert.Contains("] 검산 가람 실패: 일꾼이 멈췄습니다", log);
            // 1초 뒤 다시 받아 다음 판을 한다
            Assert.Equal("done", await r.State("T2"));
            Assert.Matches(@"\] 검산 가람 (승|패) \d+턴", r.Out.ToString());
            gate.Set();
        }

        [Fact]
        public void Verify_DragonRules()
        {
            var dr = Vec.Value.Where(v => v["job"]["rules"] != null && v["job"]["rules"].Type == JTokenType.Object).ToList();
            Assert.NotEmpty(dr);
            foreach (var v in dr) SameResult((JObject)v["want"], ServerReplay.Run(TestKit.Data, v["job"]), "rules " + v["job"]["rules"]);
            // 규칙이 판을 바꾼다(규칙을 빼고 두면 다른 판)
            var j = (JObject)dr[0]["job"].DeepClone(); j.Remove("rules");
            var plain = ServerReplay.Run(TestKit.Data, j);
            Assert.False(JToken.DeepEquals(plain, dr[0]["want"]));
        }
    }
}
