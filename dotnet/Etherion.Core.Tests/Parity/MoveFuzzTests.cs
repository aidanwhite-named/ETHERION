using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Online;
using Etherion.Core.Tests.Basics;
using Etherion.Parity;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Parity
{
    // 서버 계획 Task 17: 받은 수(JSON) → ServerMove.FromJson → ServerMatch.Replay 가 진짜 server/matchwork.js와 같은 답(bad · wait · p · 오류)을 내는가.
    //   정답 = tools/csharp_server/movefuzz.jsonl.gz (node tools/csharp_server/movefuzz.js — smoke online 판의 log 앞부분 + 무작위 · 경계 값 수 1~2개, 1만 줄)
    //   알려진 차이 하나만 따로 센다(QUIRKS "수의 값" 행): 행동 인자 a에 정수 · null이 아닌 값(글 "0" · [0] 등)이 있으면 C#은 둘 수 없는 수,
    //   JS 행동 함수는 그 값을 배열 첨자로 그대로 써서 받기도 한다. 서버(server/match.js args — 정수 · null만)를 거친 수에는 이런 값이 없다.
    public class MoveFuzzTests
    {
        readonly ITestOutputHelper _out;
        public MoveFuzzTests(ITestOutputHelper output) { _out = output; }

        static JToken Parse(string text)
        {
            using (var r = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
                return JToken.ReadFrom(r);
        }

        [Fact]
        public void ServerMove_FromJson_SameAcceptAsMatchworkJs()
        {
            var file = Path.Combine(RepoPaths.Root, "tools", "csharp_server", "movefuzz.jsonl.gz");
            var smoke = Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "smoke", "online.jsonl.gz");
            var games = new Dictionary<string, GoldenOnline>();
            foreach (var (_, text) in GoldenReader.Lines(smoke)) { var g = GoldenOnline.Read(text); games[g.id] = g; }
            var cases = new List<JObject>();
            using (var gz = new GZipStream(File.OpenRead(file), CompressionMode.Decompress))
            using (var sr = new StreamReader(gz))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    var o = (JObject)Parse(line);
                    if (o["meta"] == null) cases.Add(o);
                }
            }
            Assert.True(cases.Count >= 10000, "movefuzz 줄이 모자람: " + cases.Count);
            var D = TestData.Load();
            var diffs = new ConcurrentBag<string>();
            int ok = 0, bad = 0, known = 0;
            Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, c =>
            {
                var g = games[(string)c["id"]];
                int cut = (int)c["cut"];
                var log = g.log.GetRange(0, cut);
                foreach (var x in (JArray)Parse((string)c["add"])) log.Add(ServerMove.FromJson(x));
                int @try = (int)c["try"];
                Assert.Equal(log.Count - 1, @try);
                var s = ServerMatch.Replay(D, g.Key, g.p0, g.p1, log, @try);
                int? wantBad = c["bad"].Type == JTokenType.Null ? (int?)null : (int)c["bad"];
                string wantWait = c["wait"].Type == JTokenType.Null ? null : (string)c["wait"];
                int? wantP = c["p"].Type == JTokenType.Null ? (int?)null : (int)c["p"];
                bool wantErr = (bool)c["err"];
                bool same = s.Bad == wantBad && s.Wait == wantWait && s.P == wantP && (s.Error != null) == wantErr;
                var last = log[log.Count - 1];
                if (!same && wantBad == null && s.Bad == @try && last.t == "act" && last.fn != "order" && last.a != null && last.a.Any(v => v != null && !(v is int)))
                    System.Threading.Interlocked.Increment(ref known);
                else if (!same)
                    diffs.Add($"{c["id"]} cut {cut} add {c["add"]} — js bad {wantBad?.ToString() ?? "-"} wait {wantWait ?? "-"} p {wantP?.ToString() ?? "-"} err {wantErr} / cs bad {s.Bad?.ToString() ?? "-"} wait {s.Wait ?? "-"} p {s.P?.ToString() ?? "-"} err {s.Error ?? "-"} why {s.Why ?? "-"}");
                if (wantBad == null) System.Threading.Interlocked.Increment(ref ok); else System.Threading.Interlocked.Increment(ref bad);
            });
            _out.WriteLine($"movefuzz {cases.Count}줄 (받음 {ok} · 거절 {bad}) — 다름 {diffs.Count} · 알려진 차이(정수 아닌 행동 인자) {known}");
            Assert.True(known < cases.Count / 100, "알려진 차이가 너무 많다: " + known);
            foreach (var d in diffs.Take(30)) _out.WriteLine(d);
            Assert.True(diffs.IsEmpty, diffs.Count + "줄 다름 — 처음: " + diffs.FirstOrDefault());
        }

        // FromJson의 값 읽기 — matchwork.js가 그 값을 쓰는 길(=== · Array.isArray · hasOwnProperty(String(fn)) · Object.assign 원형)
        [Fact]
        public void ServerMove_FromJson_Shapes()
        {
            var m = ServerMove.FromJson(Parse("{\"t\":\"act\",\"p\":1.0,\"fn\":[[\"actPlace\"]],\"a\":[3,null,1.5,\"2\"],\"turn\":\"1\",\"n\":-0,\"uid\":2147483648,\"idx\":1e300}"));
            Assert.Equal("act", m.t); Assert.Equal(1, m.p); Assert.Equal("actPlace", m.fn);
            Assert.Null(m.turn); Assert.Equal(0, m.n); Assert.Null(m.uid); Assert.Null(m.idx);
            Assert.Equal(new object[] { 3, null, 1.5, "2" }, m.a.ToArray());
            Assert.Null(ServerMove.FromJson(Parse("{\"fn\":[\"order\"]}")).fn);                 // e.fn === "order"는 글만
            Assert.Equal("order", ServerMove.FromJson(Parse("{\"fn\":\"order\"}")).fn);
            Assert.Null(ServerMove.FromJson(Parse("{\"fn\":[\"actPlace\",1]}")).fn);
            var u = ServerMove.FromJson(Parse("{\"t\":\"mull\",\"u\":[1,\"2\",3.0,4.5,null]}")).u;
            Assert.Equal(new[] { 1, 3 }, u.ToArray());
            Assert.Null(ServerMove.FromJson(Parse("{\"u\":{}}")).u);
            var pr = ServerMove.FromJson(Parse("{\"__proto__\":{\"t\":\"ready\",\"p\":0},\"p\":1}"));
            Assert.Equal("ready", pr.t); Assert.Equal(1, pr.p);                                     // 제 열쇠가 먼저, 없으면 원형
            Assert.Null(ServerMove.FromJson(Parse("[{\"t\":\"ready\"}]")).t);
            Assert.Null(ServerMove.FromJson(Parse("null")).t);
        }
    }
}
