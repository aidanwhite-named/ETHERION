using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Features;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 17: 서버가 갖는 온라인 판(match.js) — POST /api/match. 손 시계로 시한까지 (tools/match/test.js는 run.js + match_shim.js로 따로 돈다)
    public class MatchTests
    {
        static readonly JObject Agree = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true };

        sealed class Rig : IAsyncDisposable
        {
            public ManualClock Clock = new ManualClock(1800000000000L);
            public StringWriter Out = new StringWriter();
            public EtherionServer S;
            public HttpClient C;
            public Matches M { get { return S.Matches; } }

            public async Task<Rig> Up()
            {
                var dir = TestKit.TempDir();
                File.WriteAllText(Path.Combine(dir, "config.json"), "{\"codeGapSec\":0}");
                S = await TestKit.Start(dir, Clock, Out);
                C = TestKit.Client(S);
                S.Streams.Delay = (ms, ct) => Task.Delay(Math.Min(ms, 200), ct);
                return this;
            }

            public async Task<JObject> Post(string p, JObject b, string tok = null)
            {
                var r = await TestKit.Post(C, p, JsJson.Stringify(b), tok);
                if (r.body == null) return null;
                var o = (JObject)r.body; o["status"] = r.status; return o;
            }

            public async Task<string> Reg(string id)
            {
                var r = await Post("/api/register", new JObject { ["id"] = id, ["pw"] = "longpassword", ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone() });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                return (string)r["token"];
            }

            public Task<JObject> Match(string t, JObject b) { return Post("/api/match", b, t); }

            // 큐 안에서 판 만들기 (방 start와 같은 자리)
            public async Task<JObject> Create(JObject a, JObject b)
            {
                var t = await S.Serial.Run(() => M.Create(a, b, new JObject { ["room"] = "R" }));
                return await t;
            }

            public async Task Sweep(string id)
            {
                await S.Serial.Run(M.Sweep);
                var m = await S.Serial.Run(() => M.Get(id));
                if (m != null) await m.Chain;
                await Task.Delay(20);
                if (m != null) await m.Chain;
            }

            public async ValueTask DisposeAsync() { C?.Dispose(); if (S != null) await S.DisposeAsync(); }
        }

        static JObject B(string a, object extra = null)
        {
            var o = new JObject { ["a"] = a };
            if (extra != null) foreach (var p in JObject.FromObject(extra).Properties()) o[p.Name] = p.Value;
            return o;
        }

        // smoke online 판 하나 (정답: 진짜 matchwork.js가 낸 views · result)
        static JObject Smoke(string id)
        {
            var file = Path.Combine(TestKit.Root, "tools", "oracle", "golden", "smoke", "online.jsonl.gz");
            using (var gz = new GZipStream(File.OpenRead(file), CompressionMode.Decompress))
            using (var sr = new StreamReader(gz))
            {
                string line;
                while ((line = sr.ReadLine()) != null) if (line.Length > 0) { var o = JObject.Parse(line); if ((string)o["id"] == id) return o; }
            }
            throw new InvalidDataException(id);
        }

        static JObject Deck(JObject side)
        {
            var cards = new JObject();
            foreach (JArray p in (JArray)side["cards"]) cards[(string)p[0]] = p[1];
            return new JObject { ["name"] = side["name"], ["group"] = side["group"], ["cards"] = cards };
        }

        static JObject StarterSide(string uid)
        {
            var g = Smoke("online-0000");
            var d = Deck((JObject)g["p0"]); d["name"] = uid;
            return new JObject { ["uid"] = uid, ["deck"] = d };
        }

        // 정답 판(online-0100 — 코인 다시 던지기가 있다)을 그 열쇠로 열고 기록의 수를 두 사람이 /api/match로 보낸다
        //   → 끝 결과 · 마지막 view = 정답, 코인은 두 사람에게 같은 소식(heads), 판 끝에 MatchSrvEnd
        [Fact]
        public async Task Match_GoldenGame_ThroughApi_CoinEventsAndHeads_OnEnd()
        {
            await using var r = await new Rig().Up();
            var g = Smoke("online-0100");
            string[] who = { "가람", "미라" }; var tok = new[] { await r.Reg(who[0]), await r.Reg(who[1]) };
            r.M.NewKey = () => Convert.FromHexString((string)g["key"]);
            var cr = await r.Create(new JObject { ["uid"] = who[0], ["deck"] = Deck((JObject)g["p0"]) }, new JObject { ["uid"] = who[1], ["deck"] = Deck((JObject)g["p1"]) });
            string id = (string)cr["id"]; Assert.NotNull(id);
            var first = await r.Match(tok[0], B("poll", new { id, ver = -1 }));
            Assert.Equal("mull", (string)first["wait"]);
            Assert.Equal(new JArray(who[0], who[1]), first["names"]);
            Assert.Equal("R", (string)first["info"]["room"]);
            int coins = 0; int cturn = 0;
            foreach (JObject e in (JArray)g["log"])
            {
                string t = (string)e["t"];
                if (t == "cdone")
                {
                    var a0 = await r.Match(tok[0], B("cdone", new { id, turn = cturn }));
                    Assert.Equal("combat", (string)a0["wait"]); Assert.Equal(new JArray(true, false), a0["cdone"]);
                    await r.Match(tok[1], B("cdone", new { id, turn = cturn }));
                    continue;
                }
                int p = (int)e["p"];
                JObject res;
                if (t == "mull") res = await r.Match(tok[p], B("mull", new { id, u = e["u"] }));
                else if (t == "ready") res = await r.Match(tok[p], B("ready", new { id }));
                else if (t == "act") res = await r.Match(tok[p], B("act", new { id, fn = e["fn"], v = e["a"] }));
                else
                {
                    var key = cturn + ":" + (int)e["n"] + ":a";
                    res = await r.Match(tok[p], B("coin", new { id, n = e["n"], uid = e["uid"], idx = e["idx"], k = key }));
                    Assert.True((bool)res["ok"], res.ToString());
                    Assert.Equal(JTokenType.Boolean, res["heads"].Type);
                    var foe = await r.Match(tok[1 - p], B("poll", new { id, ver = -1, en = 0 }));
                    var ev = foe["ev"].Last;
                    Assert.Equal("coin", (string)ev["t"]); Assert.Equal((int)e["n"], (int)ev["cn"]); Assert.Equal((bool)res["heads"], (bool)ev["heads"]); Assert.Equal(key, (string)ev["k"]);
                    Assert.True((bool)res["combat"]["over"][e["n"] + ":" + e["uid"] + ":" + e["idx"]] == (bool)res["heads"]);
                    // S17: 상대 기기의 combat.over에는 이 다시 던지기가 없다(상대는 ev로 받는다 — 전투 그리기 전에 받으면 그 자리를 묻지 않게 되는 경합)
                    Assert.Null(foe["combat"]["over"][e["n"] + ":" + e["uid"] + ":" + e["idx"]]);
                    Assert.True((int)foe["view"]["players"][p]["spent"] < (int)res["view"]["players"][p]["spent"], "상대에게는 다시 던지며 쓴 에테르도 아직 안 보인다");
                    var again = await r.Match(tok[p], B("coin", new { id, n = e["n"], uid = e["uid"], idx = e["idx"] }));
                    Assert.False((bool)again["ok"]); Assert.True((bool)again["bad"]); Assert.Equal("다시 던질 수 없는 코인입니다.", (string)again["msg"]);
                    coins++;
                }
                Assert.True((bool)res["ok"], t + " " + res);
                if ((string)res["wait"] == "combat") cturn = (int)res["combat"]["turn"];
            }
            Assert.True(coins >= 2);
            var end = await r.Match(tok[1], B("poll", new { id, ver = -1 }));
            Assert.Equal("over", (string)end["wait"]);
            var gr = (JObject)g["result"];
            Assert.Equal((int?)gr["winner"], (int?)end["result"]["winner"]); Assert.Equal((int)gr["turn"], (int)end["result"]["turn"]);
            Assert.Equal((string)gr["reason"], (string)end["result"]["reason"]); Assert.Equal("play", (string)end["result"]["how"]);
            var lastView = ((JArray)g["views"]).Last(v => (int)v["who"] == 1)["view"];
            Assert.True(JToken.DeepEquals(lastView, end["view"]), "마지막 view가 정답과 다름");
            Assert.Null(await r.S.Serial.Run(() => r.M.Of(who[0])));
            var meta = (CoreMetaRules)r.S.Meta;
            Assert.Equal(1, meta.MatchSrvEnds);
            Assert.Equal(who[0], (string)meta.LastMatchSrvEnd.u0["id"]); Assert.Equal(who[1], (string)meta.LastMatchSrvEnd.u1["id"]);
            Assert.Equal(id, (string)meta.LastMatchSrvEnd.r["id"]); Assert.Equal((int)gr["turn"], (int)meta.LastMatchSrvEnd.r["turns"]);
            Assert.Equal(2, ((JArray)meta.LastMatchSrvEnd.r["decks"]).Count);
            Assert.Contains("판 끝 가람 vs 미라", r.Out.ToString());
        }

        [Fact]
        public async Task Match_Limits()
        {
            await using var r = await new Rig().Up();
            var tok = new[] { await r.Reg("가람"), await r.Reg("미라") };
            var cr = await r.Create(StarterSide("가람"), StarterSide("미라")); string id = (string)cr["id"];
            // 남의 판 · 없는 판
            Assert.True((bool)(await r.Match(tok[0], B("poll", new { id = "없음" })))["gone"]);
            Assert.Equal(401, (int)(await r.Match(null, B("poll", new { id })))["status"]);
            // 수 600번/분 (poll은 세지 않는다)
            for (int k = 0; k < 600; k++) Assert.True((bool)(await r.Match(tok[0], B("emote", new { id, i = k % 64 })))["ok"]);
            var lim = await r.Match(tok[0], B("emote", new { id, i = 1 }));
            Assert.False((bool)lim["ok"]); Assert.True((bool)lim["retry"]); Assert.Equal("요청이 너무 잦습니다.", (string)lim["msg"]);
            Assert.True((bool)(await r.Match(tok[0], B("poll", new { id, ver = -1 })))["ok"]);
            var pl = await r.Match(tok[1], B("poll", new { id, ver = -1, en = 0 }));
            Assert.Equal(200, ((JArray)pl["ev"]).Count);   // 소식은 200개만
            Assert.Equal(600, (int)pl["en"]);
            r.Clock.Advance(60001);
            Assert.True((bool)(await r.Match(tok[0], B("emote", new { id, i = 64 })))["ok"]);   // i가 64면 아무 일 없음
            Assert.Equal(600, (int)(await r.Match(tok[1], B("poll", new { id, ver = -1 })))["en"]);
            // 한 판의 수 4000
            await r.S.Serial.Run(() => { var m = r.M.Get(id); while (m.Log.Count < Matches.LogMax) m.Log.Add(new Etherion.Core.Online.ServerMove { t = "x" }); });
            Assert.Equal("이 판에서 둘 수 있는 수를 다 썼습니다.", (string)(await r.Match(tok[1], B("mull", new { id, u = new int[0] })))["msg"]);
            // 서버 전체 300판
            var made = new List<Task<JObject>>();
            for (int k = 0; k < Matches.Max - 1; k++) made.Add(r.Create(StarterSide("a" + k), StarterSide("b" + k)));
            await Task.WhenAll(made);
            Assert.Equal(Matches.Max, await r.S.Serial.Run(() => r.M.Count));
            var full = await r.Create(StarterSide("c"), StarterSide("d"));
            Assert.Equal("서버가 붐빕니다. 잠시 뒤에 다시 해 주세요.", (string)full["msg"]);
        }

        [Fact]
        public async Task Match_BadMoves()
        {
            await using var r = await new Rig().Up();
            var tok = new[] { await r.Reg("가람"), await r.Reg("미라") };
            string id = (string)(await r.Create(StarterSide("가람"), StarterSide("미라")))["id"];
            var s0 = await r.Match(tok[0], B("poll", new { id, ver = -1 }));
            int h0 = (int)s0["view"]["players"][0]["hand"][0]["uid"];
            Assert.Equal("지금은 내 차례가 아닙니다.", (string)(await r.Match(tok[0], B("act", new { id, fn = "actPlace", v = new[] { h0, 0 } })))["msg"]);
            Assert.Equal("올바르지 않은 요청입니다.", (string)(await r.Match(tok[0], B("mull", new { id, u = new object[] { "1" } })))["msg"]);
            Assert.Equal("올바르지 않은 요청입니다.", (string)(await r.Match(tok[0], B("mull", new { id, u = Enumerable.Range(0, 21).ToArray() })))["msg"]);
            Assert.Equal("지금은 코인을 다시 던질 수 없습니다.", (string)(await r.Match(tok[0], B("coin", new { id, n = 1, uid = 1, idx = 0 })))["msg"]);
            Assert.Equal("모르는 요청입니다.", (string)(await r.Match(tok[0], B("dance", new { id })))["msg"]);
            Assert.True((bool)(await r.Match(tok[0], B("mull", new { id, u = new[] { h0 } })))["ok"]);
            Assert.Equal("지금은 시작 핸드를 바꿀 수 없습니다.", (string)(await r.Match(tok[0], B("mull", new { id, u = new int[0] })))["msg"]);
            var s1 = await r.Match(tok[1], B("mull", new { id, u = new int[0] }));
            Assert.Equal("prep", (string)s1["wait"]);
            int p = (int)s1["p"]; var tp = tok[p];
            var mine = await r.Match(tp, B("poll", new { id, ver = -1 }));
            int foeCard = (int)mine["view"]["players"][1 - p]["hand"][0]["uid"];
            Assert.Equal("모르는 수입니다.", (string)(await r.Match(tp, B("act", new { id, fn = "constructor", v = new int[0] })))["msg"]);
            Assert.Equal("올바르지 않은 수입니다.", (string)(await r.Match(tp, B("act", new { id, fn = "actPlace", v = new object[] { "x", 0 } })))["msg"]);
            Assert.Equal("올바르지 않은 수입니다.", (string)(await r.Match(tp, B("act", new { id, fn = "actPlace", v = new[] { 1, 2, 3, 4 } })))["msg"]);
            Assert.Equal("올바르지 않은 수입니다.", (string)(await r.Match(tp, B("act", new { id, fn = "order", v = new[] { 1 } })))["msg"]);
            var bad = await r.Match(tp, B("act", new { id, fn = "actPlace", v = new[] { foeCard, 0 } }));
            Assert.False((bool)bad["ok"]); Assert.True((bool)bad["bad"]); Assert.Equal("둘 수 없는 수입니다.", (string)bad["msg"]); Assert.Equal("prep", (string)bad["wait"]);
            var log = await r.S.Serial.Run(() => r.M.Get(id).Log.Count);
            Assert.Equal(2, log);   // 둘 수 없는 수는 기록에서 뺀다
        }

        [Fact]
        public async Task Match_PollCursor()
        {
            await using var r = await new Rig().Up();
            var tok = new[] { await r.Reg("가람"), await r.Reg("미라") };
            string id = (string)(await r.Create(StarterSide("가람"), StarterSide("미라")))["id"];
            var s = await r.Match(tok[0], B("poll", new { id, ver = -1 }));
            int ver = (int)s["ver"], ln = (int)s["ln"];
            Assert.True(ln > 0); Assert.Equal(ln, ((JArray)s["log"]).Count);
            Assert.Equal("sys", (string)s["log"][0]["cls"]);
            Assert.Empty((JArray)(await r.Match(tok[0], B("poll", new { id, ver = -1, ln })))["log"]);
            Assert.Single((JArray)(await r.Match(tok[0], B("poll", new { id, ver = -1, ln = ln - 1 })))["log"]);
            Assert.Equal(ln, ((JArray)(await r.Match(tok[0], B("poll", new { id, ver = -1, ln = -5 })))["log"]).Count);
            // 바뀐 것이 없으면 붙잡는다 — 상대의 이모티콘이 깨운다
            var held = r.Match(tok[0], B("poll", new { id, ver, ln, en = 0 }));
            await Task.Delay(50);
            Assert.False(held.IsCompleted);
            Assert.True((bool)(await r.Match(tok[1], B("emote", new { id, i = 3 })))["ok"]);
            var woke = await held;
            Assert.Equal(ver + 1, (int)woke["ver"]);
            var ev = (JArray)woke["ev"];
            Assert.Single(ev); Assert.Equal(new JObject { ["n"] = 1, ["t"] = "emote", ["p"] = 1, ["i"] = 3 }, ev[0]);
            // en이 뒤처져 있으면 바로
            var quick = await r.Match(tok[0], B("poll", new { id, ver = ver + 1, en = 0 }));
            Assert.Single((JArray)quick["ev"]);
            Assert.Empty((JArray)(await r.Match(tok[0], B("poll", new { id, ver = -1, en = 1 })))["ev"]);
            // 시간 끝(붙잡는 시간은 시험이 줄임): 같은 소식
            var t0 = DateTime.UtcNow;
            var same = await r.Match(tok[0], B("poll", new { id, ver = ver + 1, en = 1 }));
            Assert.True((DateTime.UtcNow - t0).TotalMilliseconds >= 150);
            Assert.Equal(ver + 1, (int)same["ver"]); Assert.Empty((JArray)same["ev"]);
        }

        [Fact]
        public async Task Match_Timers()
        {
            await using var r = await new Rig().Up();
            var tok = new[] { await r.Reg("가람"), await r.Reg("미라") };
            // 시작 핸드 40초: 사람마다 처음 물은 때부터(못 물었으면 판을 만든 때부터)
            string id = (string)(await r.Create(StarterSide("가람"), StarterSide("미라")))["id"];
            r.Clock.Advance(10000);
            await r.Match(tok[0], B("poll", new { id, ver = -1 }));
            r.Clock.Advance(31000);   // 판을 만든 뒤 41초 · 가람이 물은 뒤 31초
            await r.Sweep(id);
            var m = await r.S.Serial.Run(() => r.M.Get(id));
            await r.S.Serial.Run(() => { Assert.Equal("mull", m.Wait); Assert.Null(m.Mull[0]); Assert.NotNull(m.Mull[1]); Assert.Empty(m.Mull[1]); });
            Assert.Equal("지금은 시작 핸드를 바꿀 수 없습니다.", (string)(await r.Match(tok[1], B("mull", new { id, u = new int[0] })))["msg"]);
            r.Clock.Advance(10000);
            await r.Sweep(id);
            Assert.Equal("prep", await r.S.Serial.Run(() => m.Wait));
            var log = await r.S.Serial.Run(() => m.Log.Select(e => e.t + e.p).ToList());
            Assert.Equal(new[] { "mull0", "mull1" }, log);
            // 전투 재생 600초: 끝났다고 하지 않아도 넘어간다
            for (int k = 0; k < 2; k++)
            {
                int p = await r.S.Serial.Run(() => m.P.Value);
                Assert.True((bool)(await r.Match(tok[p], B("ready", new { id })))["ok"]);
            }
            Assert.Equal("combat", await r.S.Serial.Run(() => m.Wait));
            int turn = await r.S.Serial.Run(() => m.Cturn);
            r.Clock.Advance(Matches.CdoneMs - 1000);
            await r.Match(tok[0], B("poll", new { id, ver = -1 })); await r.Match(tok[1], B("poll", new { id, ver = -1 }));
            await r.Sweep(id);
            Assert.Equal("combat", await r.S.Serial.Run(() => m.Wait));
            r.Clock.Advance(2000);
            await r.Sweep(id);
            Assert.Equal("prep", await r.S.Serial.Run(() => m.Wait));
            Assert.Equal("cdone", await r.S.Serial.Run(() => m.Log.Last().t));
            // 자리 비움 90초: 묻지 않은 사람이 진다
            r.Clock.Advance(Matches.GoneMs - 1000);
            await r.Match(tok[1], B("poll", new { id, ver = -1 }));
            r.Clock.Advance(2000);
            await r.Sweep(id);
            var over = await r.Match(tok[1], B("poll", new { id, ver = -1 }));
            Assert.Equal("over", (string)over["wait"]);
            Assert.Equal(1, (int)over["result"]["winner"]); Assert.Equal("gone", (string)over["result"]["how"]);
            Assert.Equal("상대와 연결이 끊어졌습니다.", (string)over["result"]["reason"]);
            // 끝난 판 600초 뒤 지움
            r.Clock.Advance(Matches.OverMs - 1000);
            await r.Sweep(id);
            Assert.NotNull(await r.S.Serial.Run(() => r.M.Get(id)));
            r.Clock.Advance(2000);
            await r.Sweep(id);
            Assert.Null(await r.S.Serial.Run(() => r.M.Get(id)));
            Assert.True((bool)(await r.Match(tok[0], B("poll", new { id })))["gone"]);
            // 둘 다 끊기면 공격하는 사람이 진다
            string id2 = (string)(await r.Create(StarterSide("가람"), StarterSide("미라")))["id"];
            int atk = await r.S.Serial.Run(() => r.M.Get(id2).St.ViewFor(0).attacker);
            r.Clock.Advance(Matches.GoneMs + 1000);
            await r.Sweep(id2);
            Assert.Equal(1 - atk, await r.S.Serial.Run(() => (int)r.M.Get(id2).Result["winner"]));
        }

        [Fact]
        public async Task Match_QuitAndForget()
        {
            await using var r = await new Rig().Up();
            var tok = new[] { await r.Reg("가람"), await r.Reg("미라") };
            string id = (string)(await r.Create(StarterSide("가람"), StarterSide("미라")))["id"];
            var q = await r.Match(tok[0], B("quit", new { id }));
            Assert.Equal("over", (string)q["wait"]);
            Assert.Equal(new JObject { ["winner"] = 1, ["reason"] = "가람이(가) 나갔습니다.", ["turn"] = 1, ["how"] = "quit" }, q["result"]);
            Assert.Null(await r.S.Serial.Run(() => r.M.Of("가람")));
            Assert.Equal("over", (string)(await r.Match(tok[1], B("act", new { id, fn = "actShuffle", v = new int[0] })))["wait"]);   // 끝난 판은 소식만
            // 판 중에 새 판을 열면 앞 판은 떠난 것으로
            string id2 = (string)(await r.Create(StarterSide("가람"), StarterSide("미라")))["id"];
            string id3 = (string)(await r.Create(StarterSide("미라"), StarterSide("누리")))["id"];
            var left = await r.S.Serial.Run(() => r.M.Get(id2).Result);
            Assert.Equal("left", (string)left["how"]); Assert.Equal(0, (int)left["winner"]); Assert.Equal("미라이(가) 경기를 떠났습니다.", (string)left["reason"]);
            Assert.Equal(id3, await r.S.Serial.Run(() => r.M.Of("미라")));
            // 탈퇴(forget)
            await r.S.Serial.Run(() => r.M.Forget("누리"));
            var f = await r.S.Serial.Run(() => r.M.Get(id3).Result);
            Assert.Equal("quit", (string)f["how"]); Assert.Equal(0, (int)f["winner"]);
            Assert.Equal(3, ((CoreMetaRules)r.S.Meta).MatchSrvEnds);
        }
    }
}
