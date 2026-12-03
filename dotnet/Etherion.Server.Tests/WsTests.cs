using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 22: /ws — 첫 메시지 auth · req(HTTP와 같은 처리) · sub(옛 롱폴과 같은 몸, 커서부터 이어 받기)
    public class WsTests
    {
        static readonly JObject Agree = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true };
        const string AdminPw = "test-admin-password";

        sealed class Rig : IAsyncDisposable
        {
            public StringWriter Out = new StringWriter();
            public EtherionServer S;
            public HttpClient C;

            public async Task<Rig> Up(string cfg = null)
            {
                var dir = TestKit.TempDir();
                File.WriteAllText(Path.Combine(dir, "config.json"), cfg ?? "{\"adminPassword\":\"" + AdminPw + "\",\"codeGapSec\":0}");
                S = await TestKit.Start(dir, new SystemClock(), Out);
                C = TestKit.Client(S);
                S.Streams.Delay = (ms, ct) => Task.Delay(Math.Min(ms, 300), ct);
                return this;
            }

            public async Task<JObject> Post(string p, JObject b, string tok = null)
            {
                var r = await TestKit.Post(C, p, JsJson.Stringify(b), tok);
                return r.body as JObject;
            }

            public async Task<string> Reg(string id)
            {
                var r = await Post("/api/register", new JObject { ["id"] = id, ["pw"] = "longpassword", ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone() });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                return (string)r["token"];
            }

            public async Task<Ws> Open(string forwardedFor = null)
            {
                var w = new ClientWebSocket();
                if (forwardedFor != null) w.Options.SetRequestHeader("X-Forwarded-For", forwardedFor);
                await w.ConnectAsync(new Uri(S.BaseUrl.Replace("http://", "ws://") + "/ws"), CancellationToken.None);
                return new Ws { W = w };
            }

            public async ValueTask DisposeAsync() { C?.Dispose(); if (S != null) await S.DisposeAsync(); }
        }

        sealed class Ws : IDisposable
        {
            public ClientWebSocket W;
            readonly System.Threading.Channels.Channel<JObject> _q = System.Threading.Channels.Channel.CreateUnbounded<JObject>();
            Task _reader;
            public Task Send(JObject o) { return W.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(o.ToString(Newtonsoft.Json.Formatting.None))), WebSocketMessageType.Text, true, CancellationToken.None); }
            // 받기는 한 곳에서 계속(받기를 취소하면 ClientWebSocket이 끊기므로) — 받은 것은 줄에 쌓고, 닫히면 null
            void Start()
            {
                if (_reader != null) return;
                _reader = Task.Run(async () =>
                {
                    var buf = new byte[1 << 16];
                    try
                    {
                        for (;;)
                        {
                            var sb = new MemoryStream(); WebSocketReceiveResult r;
                            do
                            {
                                r = await W.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                                if (r.MessageType == WebSocketMessageType.Close) { _q.Writer.TryWrite(null); return; }
                                sb.Write(buf, 0, r.Count);
                            } while (!r.EndOfMessage);
                            _q.Writer.TryWrite(JObject.Parse(Encoding.UTF8.GetString(sb.ToArray())));
                        }
                    }
                    catch (Exception) { _q.Writer.TryWrite(null); }
                });
            }
            public async Task<JObject> Recv(int ms = 5000)
            {
                Start();
                using var cts = new CancellationTokenSource(ms);
                try { return await _q.Reader.ReadAsync(cts.Token); }
                catch (OperationCanceledException) { throw new TimeoutException(); }
            }
            // t가 맞는 다음 메시지(다른 것은 건너뜀)
            public async Task<JObject> Next(string t, int ms = 5000)
            {
                var end = DateTime.UtcNow.AddMilliseconds(ms);
                for (;;)
                {
                    var left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) throw new TimeoutException(t);
                    var m = await Recv(left);
                    if (m == null) throw new IOException("closed waiting " + t);
                    if ((string)m["t"] == t) return m;
                }
            }
            public async Task<JObject> Auth(string tok) { await Send(new JObject { ["t"] = "auth", ["token"] = tok }); return await Next("auth"); }
            public async Task<JObject> Req(int id, string path, JObject body, string method = "POST")
            {
                await Send(new JObject { ["t"] = "req", ["id"] = id, ["path"] = path, ["method"] = method, ["body"] = body });
                for (;;) { var m = await Next("res"); if ((int)m["id"] == id) return m; }
            }
            public void Dispose() { W.Dispose(); }
        }

        // 다른 곳의 경로들(시험 실패 글)
        static string Diff(JToken a, JToken b, string at)
        {
            if (a is JObject oa && b is JObject ob)
            {
                var sb = new StringBuilder();
                foreach (var p in oa.Properties()) sb.Append(Diff(p.Value, ob[p.Name], at + "." + p.Name));
                foreach (var p in ob.Properties()) if (oa[p.Name] == null) sb.Append(at + "." + p.Name + " (ws만) ");
                return sb.ToString();
            }
            return JToken.DeepEquals(a, b) ? "" : at + ": " + (a?.ToString(Newtonsoft.Json.Formatting.None) ?? "없음") + " / " + (b?.ToString(Newtonsoft.Json.Formatting.None) ?? "없음") + " ";
        }

        static JObject Strip(JObject push) { var o = (JObject)push.DeepClone(); o.Remove("t"); o.Remove("status"); return o; }

        [Fact]
        public async Task Ws_AuthRequired()
        {
            await using var r = await new Rig().Up();
            using (var w = await r.Open())
            {
                await w.Send(new JObject { ["t"] = "req", ["id"] = 1, ["path"] = "/api/me" });
                var a = await w.Next("auth");
                Assert.False((bool)a["ok"]); Assert.Equal("먼저 로그인 토큰을 보내 주세요.", (string)a["msg"]);
                Assert.Null(await w.Recv());   // 닫힘
            }
            using (var w = await r.Open())
            {
                var a = await w.Auth("없는토큰");
                Assert.False((bool)a["ok"]); Assert.False((bool)a["auth"]); Assert.Equal("로그인이 필요합니다. (서버의 세션이 끝났습니다)", (string)a["msg"]);
            }
            var tok = await r.Reg("가람");
            using (var w = await r.Open())
            {
                var a = await w.Auth(tok);
                Assert.True((bool)a["ok"]); Assert.Equal("가람", (string)a["id"]);
                await w.Send(new JObject { ["t"] = "dance" });
                Assert.Equal("모르는 메시지입니다.", (string)(await w.Next("error"))["msg"]);
            }
        }

        [Fact]
        public async Task Ws_Req_SameAsHttp()
        {
            await using var r = await new Rig().Up();
            var tok = await r.Reg("가람");
            using var w = await r.Open();
            await w.Auth(tok);
            var me = await w.Req(1, "/api/me", null, "GET");
            var http = await TestKit.Get(r.C, "/api/me", tok);
            Assert.Equal(200, (int)me["status"]);
            ((JObject)http.body["me"]).Remove("seen"); ((JObject)me["body"]["me"]).Remove("seen"); ((JObject)http.body).Remove("now"); ((JObject)me["body"]).Remove("now");   // 묻는 때마다 바뀌는 값
            Assert.True(JToken.DeepEquals(http.body, me["body"]), Diff(http.body, me["body"], ""));
            var list = await w.Req(2, "/api/room", new JObject { ["a"] = "list" });
            Assert.True(JToken.DeepEquals(await r.Post("/api/room", new JObject { ["a"] = "list" }, tok), list["body"]));
            var nf = await w.Req(3, "/api/없음", new JObject());
            Assert.Equal(404, (int)nf["status"]); Assert.Equal("없는 주소입니다.", (string)nf["body"]["msg"]);
            Assert.Equal(404, (int)(await w.Req(4, "/index.html", null))["status"]);
            var bad = await w.Req(5, "/api/room", new JObject { ["a"] = "dance" });
            Assert.Equal("모르는 방 요청입니다.", (string)bad["body"]["msg"]);
        }

        [Fact]
        public async Task Ws_LimitsApply()
        {
            await using var r = await new Rig().Up();
            var tok = await r.Reg("가람");
            using var w = await r.Open();
            await w.Auth(tok);
            for (int i = 0; i < 5; i++) Assert.True((bool)(await w.Req(i, "/api/lobby", new JObject { ["a"] = "say", ["text"] = "글 " + i }))["body"]["ok"]);
            var lim = await w.Req(9, "/api/lobby", new JObject { ["a"] = "say", ["text"] = "글 9" });
            Assert.False((bool)lim["body"]["ok"]); Assert.Equal("채팅이 너무 잦습니다. 잠깐 쉬었다가 보내 주세요.", (string)lim["body"]["msg"]);
            // HTTP와 한도를 함께 센다
            var h = await r.Post("/api/lobby", new JObject { ["a"] = "say", ["text"] = "HTTP" }, tok);
            Assert.False((bool)h["ok"]);
        }

        [Fact]
        public async Task Ws_SubMatch_PushesSameNewsAsPoll()
        {
            await using var r = await new Rig().Up();
            var ta = await r.Reg("가람"); var tb = await r.Reg("미라");
            Func<string, JObject> side = uid =>
            {
                var cards = new JObject(); foreach (var g in new[] { ("B1-02", 3), ("B1-05", 3), ("B1-10", 3), ("B1-12", 3), ("B1-16", 3), ("B1-17", 3), ("B1-18", 3), ("B1-24", 3), ("B1-27", 3), ("B1-32", 3), ("B1-34", 3), ("B1-36", 3), ("MC-02", 3), ("MB-01", 3), ("MB-04", 3) }) cards[g.Item1] = g.Item2;
                return new JObject { ["uid"] = uid, ["deck"] = new JObject { ["name"] = uid, ["group"] = "B1", ["cards"] = cards } };
            };
            var t = await r.S.Serial.Run(() => r.S.Matches.Create(side("가람"), side("미라"), new JObject()));
            string id = (string)(await t)["id"]; Assert.NotNull(id);
            using var w = await r.Open();
            await w.Auth(ta);
            await w.Send(new JObject { ["t"] = "sub", ["ch"] = "match", ["id"] = id, ["ver"] = -1 });
            var p0 = await w.Next("match");
            Assert.Equal(200, (int)p0["status"]);
            var poll = await r.Post("/api/match", new JObject { ["a"] = "poll", ["id"] = id, ["ver"] = -1 }, ta);
            Assert.True(JToken.DeepEquals(poll, Strip(p0)), "첫 소식이 롱폴 답과 다름");
            // 상대가 이모티콘 → 소식(ev)
            await r.Post("/api/match", new JObject { ["a"] = "emote", ["id"] = id, ["i"] = 5 }, tb);
            var p1 = await w.Next("match");
            Assert.Equal((int)p0["ver"] + 1, (int)p1["ver"]);
            Assert.Equal(5, (int)p1["ev"][0]["i"]);
            var poll1 = await r.Post("/api/match", new JObject { ["a"] = "poll", ["id"] = id, ["ver"] = -1, ["ln"] = p0["ln"], ["en"] = 0 }, ta);
            Assert.True(JToken.DeepEquals(poll1, Strip(p1)));
            // 바뀐 것이 없으면(붙잡는 시간이 끝나도) 보내지 않는다
            await Assert.ThrowsAsync<TimeoutException>(() => w.Next("match", 900));
            // 구독을 끝내면 더 받지 않는다
            await w.Send(new JObject { ["t"] = "unsub", ["ch"] = "match" });
            await Task.Delay(100);
            await r.Post("/api/match", new JObject { ["a"] = "emote", ["id"] = id, ["i"] = 6 }, tb);
            await Assert.ThrowsAsync<TimeoutException>(() => w.Next("match", 600));
            // 없는 판: gone을 보내고 끝
            await w.Send(new JObject { ["t"] = "sub", ["ch"] = "match", ["id"] = "없음" });
            var g = await w.Next("match");
            Assert.True((bool)g["gone"]);
        }

        [Fact]
        public async Task Ws_Reconnect_ResumesFromCursor()
        {
            await using var r = await new Rig().Up();
            var ta = await r.Reg("가람"); var tb = await r.Reg("미라");
            int n;
            using (var w = await r.Open())
            {
                await w.Auth(ta);
                await w.Send(new JObject { ["t"] = "sub", ["ch"] = "lobby", ["n"] = 0 });
                var first = await w.Next("lobby");
                Assert.Empty((JArray)first["msgs"]);
                await r.Post("/api/lobby", new JObject { ["a"] = "say", ["text"] = "하나" }, tb);
                var m1 = await w.Next("lobby");
                Assert.Equal("하나", (string)m1["msgs"][0]["text"]);
                n = (int)m1["n"];
            }   // 폰 앱 전환 — 연결이 끊김
            await r.Post("/api/lobby", new JObject { ["a"] = "say", ["text"] = "둘" }, tb);
            await Task.Delay(50);
            await r.Post("/api/lobby", new JObject { ["a"] = "say", ["text"] = "셋" }, tb);
            using (var w = await r.Open())
            {
                await w.Auth(ta);
                var nv = (await r.Post("/api/lobby", new JObject { ["a"] = "notices" }, ta))["nv"];
                await w.Send(new JObject { ["t"] = "sub", ["ch"] = "lobby", ["n"] = n, ["nv"] = nv });
                var m = await w.Next("lobby");
                var msgs = (JArray)m["msgs"];
                Assert.Equal(2, msgs.Count); Assert.Equal("둘", (string)msgs[0]["text"]); Assert.Equal("셋", (string)msgs[1]["text"]);
            }
        }

        [Fact]
        public async Task Ws_AdminFromTailnet()
        {
            await using var r = await new Rig().Up("{\"adminPassword\":\"" + AdminPw + "\",\"codeGapSec\":0,\"adminFrom\":\"tailnet\"}");
            var lg = await r.Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = AdminPw });
            Assert.True((bool)lg["ok"], (string)lg["msg"]);
            string tok = (string)lg["token"];
            using (var w = await r.Open("8.8.8.8"))
            {
                var a = await w.Auth(tok);
                Assert.False((bool)a["ok"]); Assert.Equal("관리자는 이 주소에서 쓸 수 없습니다.", (string)a["msg"]);
            }
            using (var w = await r.Open("100.70.1.2"))
                Assert.True((bool)(await w.Auth(tok))["ok"]);
            using (var w = await r.Open())
                Assert.True((bool)(await w.Auth(tok))["ok"]);
        }
    }
}
