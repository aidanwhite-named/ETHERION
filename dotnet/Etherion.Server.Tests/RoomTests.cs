using System;
using System.IO;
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
    // Task 18: 방(rooms.js) · 대기실(lobby.js) · 중계(relay.js) — 손 시계로 정리 시간까지 (tools/rooms/test.js와 겹치지 않는 곳 위주)
    public class RoomTests
    {
        static readonly JObject Agree = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true };
        const string AdminPw = "test-admin-password";

        sealed class Rig : IAsyncDisposable
        {
            public ManualClock Clock = new ManualClock(1800000000000L);
            public StringWriter Out = new StringWriter();
            public EtherionServer S;
            public HttpClient C;

            public async Task<Rig> Up()
            {
                var dir = TestKit.TempDir();
                File.WriteAllText(Path.Combine(dir, "config.json"), "{\"adminPassword\":\"" + AdminPw + "\",\"codeGapSec\":0}");
                S = await TestKit.Start(dir, Clock, Out);
                C = TestKit.Client(S);
                return this;
            }

            public async Task<JObject> Post(string p, JObject b, string tok = null)
            {
                var r = await TestKit.Post(C, p, JsJson.Stringify(b), tok);
                if (r.body == null) return null;
                var o = (JObject)r.body; o["status"] = r.status; return o;
            }

            public async Task<string> Reg(string id, params string[] groups)
            {
                var r = await Post("/api/register", new JObject { ["id"] = id, ["pw"] = "longpassword", ["groups"] = new JArray(groups), ["agree"] = Agree.DeepClone() });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                return (string)r["token"];
            }

            public async Task<string> Admin()
            {
                var r = await Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = AdminPw });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                return (string)r["token"];
            }

            public Task<JObject> Room(string t, JObject b) { return Post("/api/room", b, t); }
            public Task<JObject> Lobby(string t, JObject b) { return Post("/api/lobby", b, t); }
            public Task<JObject> Relay(string t, JObject b) { return Post("/api/relay", b, t); }

            public async ValueTask DisposeAsync() { C?.Dispose(); if (S != null) await S.DisposeAsync(); }
        }

        static JObject B(string a, object extra = null)
        {
            var o = new JObject { ["a"] = a };
            if (extra != null) foreach (var p in JObject.FromObject(extra).Properties()) o[p.Name] = p.Value;
            return o;
        }

        [Fact]
        public void Clean_SameAsNode()
        {
            Assert.Equal("a b c", Rooms.Clean(new JValue(" a\u0000​ b　 c "), 24));
            Assert.Equal("", Rooms.Clean(JValue.CreateNull(), 24));
            Assert.Equal("12", Rooms.Clean(new JValue(12), 24));
            Assert.Equal("ab", Rooms.Clean(new JValue("abc"), 2));
            Assert.Equal("가 나", Lobby.Clean(new JValue("가\r\n나"), 200));
            Assert.Equal("한 줄\n둘\n셋\n넷", Lobby.CleanNotice(new JValue("  한   줄 \r\n\r\n둘\r셋\n넷\n다섯")));
            Assert.Equal(300, Lobby.CleanNotice(new JValue(new string('가', 400))).Length);
        }

        [Fact]
        public async Task Room_Limits_HiddenFlags_StartServerMatch()
        {
            await using var r = await new Rig().Up();
            string A = await r.Reg("가람", "B1"), Bt = await r.Reg("미라", "A1");
            var bad = await r.Room(A, B("create", new { title = "x", pw = new string('p', 33), flag = "B1" }));
            Assert.Equal("비밀번호는 32자까지입니다.", (string)bad["msg"]);
            var c = await r.Room(A, B("create", new { title = new string('가', 30), pw = "열쇠", showFlag = false, flag = "B1" }));
            Assert.Equal(24, ((string)c["room"]["title"]).Length);
            var m0 = (JObject)c["room"]["members"][0];
            Assert.Equal(new[] { "id", "lv", "w", "l", "admin", "guest", "ready", "inGame", "host", "flag", "score", "trial" }, m0.Properties().Select(p => p.Name).ToArray());
            Assert.Equal(new[] { "id", "title", "lock", "showFlag", "status", "host", "ver", "max", "members", "chat", "peer", "match", "startAt" }, ((JObject)c["room"]).Properties().Select(p => p.Name).ToArray());
            string rid = (string)c["room"]["id"];
            Assert.Matches("^[0-9a-f]{8}$", rid);
            var j = await r.Room(Bt, B("join", new { id = rid, pw = "열쇠", flag = "A1" }));
            Assert.True((bool)j["ok"]);
            Assert.Equal(JTokenType.Null, j["room"]["members"][0]["flag"].Type);
            Assert.Equal(JTokenType.Null, j["room"]["members"][0]["score"].Type);
            Assert.Null(j["room"]["members"][0]["trial"]);
            Assert.False((bool)j["room"]["members"][1]["trial"]);
            // 채팅 200자 · 60줄만
            for (int i = 0; i < 64; i++)
            {
                r.Clock.Advance(1300);
                var ch = await r.Room(A, B("chat", new { text = i == 0 ? new string('ㅋ', 300) : "줄 " + i }));
                Assert.True((bool)ch["ok"], (string)ch["msg"]);
                if (i % 5 == 0) await r.Room(Bt, B("ping"));
            }
            var p = await r.Room(A, B("poll", new { ver = 0 }));
            var chat = (JArray)p["room"]["chat"];
            Assert.Equal(60, chat.Count);
            Assert.Equal("줄 63", (string)chat.Last["text"]);
            // 서버 판으로 시작(연결 번호 없음) — Task 17부터 진짜 서버 판(Matches)이 열린다
            await r.Room(A, B("ready", new { v = true })); await r.Room(Bt, B("ready", new { v = true }));
            var st = await r.Room(A, B("start"));
            Assert.True((bool)st["ok"], (string)st["msg"]);
            Assert.Equal("play", r.S.Rooms.Peek("가람").Status);   // (ping의 status는 Rig가 HTTP 상태로 덮으므로 날것으로 본다)
            Assert.Equal(r.S.Rooms.Peek("가람").Match, await r.S.Serial.Run(() => r.S.Matches.Of("가람")));
            Assert.Equal("모르는 방 요청입니다.", (string)(await r.Room(A, B("constructor")))["msg"]);
        }

        [Fact]
        public async Task Room_Sweep_Idle_HostPasses_PollTimeout()
        {
            await using var r = await new Rig().Up();
            r.S.Streams.Delay = (ms, ct) => Task.Delay(Math.Min(ms, 200), ct);
            string A = await r.Reg("가람", "B1"), Bt = await r.Reg("미라", "A1");
            var c = await r.Room(A, B("create", new { title = "방", flag = "B1" }));
            string rid = (string)c["room"]["id"];
            await r.Room(Bt, B("join", new { id = rid, flag = "A1" }));
            // 바뀐 것이 없으면 붙잡았다가 시간이 다 되면 같은 방을 돌려준다
            long ver = (long)(await r.Room(Bt, B("ping")))["ver"];
            var lp = await r.Room(Bt, B("poll", new { ver }));
            Assert.True((bool)lp["ok"]); Assert.Equal(ver, (long)lp["room"]["ver"]);
            // 45초 넘게 소식 없는 방장은 나가고, 남은 사람이 방장
            r.Clock.Advance(30000);
            await r.Room(Bt, B("ping"));
            r.Clock.Advance(16000);
            await r.S.Serial.Run(r.S.Rooms.Sweep);
            var g = await r.Room(A, B("poll", new { ver = 0 }));
            Assert.False((bool)g["ok"]); Assert.Equal("drop", (string)g["gone"]);
            var p = await r.Room(Bt, B("poll", new { ver = 0 }));
            Assert.Equal("미라", (string)p["room"]["host"]);
            Assert.Contains(((JArray)p["room"]["chat"]).Select(x => (string)x["text"]), t => t == "가람 님의 연결이 끊어졌습니다.");
            Assert.Contains(((JArray)p["room"]["chat"]).Select(x => (string)x["text"]), t => t == "미라 님이 방장이 되었습니다.");
            // 대전 중은 90초
            await r.Room(A, B("join", new { id = rid, flag = "B1" }));
            await r.Room(A, B("ready", new { v = true })); await r.Room(Bt, B("ready", new { v = true }));
            Assert.Equal("play", (string)(await r.Room(Bt, B("start", new { peer = "ABCDE" })))["room"]["status"]);
            r.Clock.Advance(60000);
            await r.S.Serial.Run(r.S.Rooms.Sweep);
            Assert.Equal(2, r.S.Rooms.Peek("미라").Members.Count);
            r.Clock.Advance(31000);
            await r.S.Serial.Run(r.S.Rooms.Sweep);
            Assert.Equal(0, r.S.Rooms.Count);
            // 내보내진 까닭은 10분 뒤 잊는다
            r.Clock.Advance(11 * 60000);
            await r.S.Serial.Run(r.S.Rooms.Sweep);
            Assert.Equal("left", (string)(await r.Room(A, B("ping")))["gone"]);
        }

        [Fact]
        public async Task Room_Logout_Leaves_Room()
        {
            await using var r = await new Rig().Up();
            string A = await r.Reg("가람", "B1"), Bt = await r.Reg("미라", "A1");
            string rid = (string)(await r.Room(A, B("create", new { flag = "B1" })))["room"]["id"];
            await r.Room(Bt, B("join", new { id = rid, flag = "A1" }));
            Assert.True((bool)(await r.Post("/api/logout", new JObject(), A))["ok"]);
            var p = await r.Room(Bt, B("poll", new { ver = 0 }));
            Assert.Equal("미라", (string)p["room"]["host"]);
            Assert.Single((JArray)p["room"]["members"]);
        }

        [Fact]
        public async Task Lobby_Chat_Notices_Online()
        {
            await using var r = await new Rig().Up();
            r.S.Streams.Delay = (ms, ct) => Task.Delay(Math.Min(ms, 200), ct);
            string A = await r.Reg("가람", "B1"), Bt = await r.Reg("미라", "A1"), Adm = await r.Admin();
            var p0 = await r.Lobby(A, B("poll", new { n = 0, nv = 0 }));
            Assert.Equal(new[] { "ok", "msgs", "n", "nv", "online", "notices", "status" }, p0.Properties().Select(x => x.Name).ToArray());
            Assert.Equal(1, (int)p0["nv"]); Assert.Equal(1, (int)p0["online"]);
            // 붙잡기: 새 줄이 없으면 시간 끝에 빈 답
            var w = await r.Lobby(A, B("poll", new { n = 0, nv = 1 }));
            Assert.Empty((JArray)w["msgs"]); Assert.Null(w["notices"]);
            Assert.Equal("빈 글입니다.", (string)(await r.Lobby(A, B("say", new { text = " ​ " })))["msg"]);
            Assert.True((bool)(await r.Lobby(A, B("say", new { text = "안녕" })))["ok"]);
            Assert.Equal("같은 글을 잇달아 보낼 수 없습니다.", (string)(await r.Lobby(A, B("say", new { text = "안녕" })))["msg"]);
            r.Clock.Advance(31000);
            Assert.True((bool)(await r.Lobby(A, B("say", new { text = "안녕" })))["ok"]);
            // 120줄 → 서버는 100줄, 처음 온 기기는 50줄
            for (int i = 0; i < 118; i++) { r.Clock.Advance(3000); Assert.True((bool)(await r.Lobby(i % 2 == 0 ? A : Bt, B("say", new { text = "말 " + i })))["ok"]); }
            var f = await r.Lobby(Bt, B("poll", new { n = 0, nv = 1 }));
            Assert.Equal(50, ((JArray)f["msgs"]).Count); Assert.Equal(120, (int)f["n"]);
            Assert.Equal(120, (int)f["msgs"].Last["n"]);
            var since = await r.Lobby(Bt, B("poll", new { n = 115, nv = 1 }));
            Assert.Equal(5, ((JArray)since["msgs"]).Count);
            Assert.Equal(new[] { "n", "from", "admin", "guest", "text", "at" }, ((JObject)since["msgs"][0]).Properties().Select(x => x.Name).ToArray());
            // 접속 수: 45초 넘게 묻지 않으면 빠짐
            r.Clock.Advance(46000);
            Assert.Equal(1, (int)(await r.Lobby(A, B("poll", new { n = 0, nv = 1 })))["online"]);
            // 공지: 관리자만 · 8개 · 4줄 · 300자 · 같은 글은 id를 지킨다
            Assert.Equal("관리자만 공지를 고칠 수 있습니다.", (string)(await r.Lobby(A, B("setNotices", new { list = new[] { "x" } })))["msg"]);
            Assert.Equal("공지 목록이 없습니다.", (string)(await r.Lobby(Adm, B("setNotices", new { list = "x" })))["msg"]);
            var list = Enumerable.Range(0, 10).Select(i => i == 0 ? "1\n2\n3\n4\n5" : i == 1 ? new string('가', 400) : i == 2 ? "  " : "공지 " + i).ToArray();
            var s1 = await r.Lobby(Adm, B("setNotices", new { list }));
            Assert.True((bool)s1["ok"]); Assert.Equal(2, (int)s1["nv"]);
            var L = (JArray)s1["list"];
            Assert.Equal(7, L.Count);
            Assert.Equal("1\n2\n3\n4", (string)L[0]["text"]); Assert.Equal(300, ((string)L[1]["text"]).Length);
            Assert.Equal(new[] { "id", "text", "at" }, ((JObject)L[0]).Properties().Select(x => x.Name).ToArray());
            r.Clock.Advance(1000);
            var s2 = await r.Lobby(Adm, B("setNotices", new { list = new[] { "공지 3", "새 공지" } }));
            Assert.Equal((string)L[2]["id"], (string)s2["list"][0]["id"]);
            Assert.Equal(3, (int)s2["nv"]);
            var n = await r.Lobby(A, B("notices"));
            Assert.Equal(2, ((JArray)n["list"]).Count);
            Assert.Equal(3, (int)((JObject)r.S.Db.Root["notices"])["ver"]);
            Assert.Equal("모르는 대기실 요청입니다.", (string)(await r.Lobby(A, B("x")))["msg"]);
        }

        [Fact]
        public async Task Relay_Order_Kick_PerUser_Restrict()
        {
            await using var r = await new Rig().Up();
            string A = await r.Reg("가람", "B1"), Bt = await r.Reg("미라", "A1"), Cc = await r.Reg("도윤", "B2");
            var o1 = await r.Relay(A, B("open"));
            Assert.Matches("^[ABCDEFGHJKMNPQRSTUVWXYZ2-9]{5}$", (string)o1["code"]);
            Assert.Matches("^[0-9a-f]{32}$", (string)o1["key"]);
            // 한 사람이 열어 둘 번호는 2개 — 셋째를 열면 가장 오래된 것이 닫힌다
            r.Clock.Advance(1); var o2 = await r.Relay(A, B("open"));
            r.Clock.Advance(1); var o3 = await r.Relay(A, B("open"));
            Assert.Equal(2, r.S.Relay.Count);
            Assert.True((bool)(await r.Relay(Bt, B("join", new { code = (string)o1["code"] })))["none"]);
            // 방에서 연 번호: 그 방의 도전자만
            Assert.True(await r.S.Serial.Run(() => r.S.Relay.Restrict((string)o3["code"], "가람", "미라")));
            var bad = await r.Relay(Cc, B("join", new { code = (string)o3["code"] }));
            Assert.Equal("이 방의 도전자가 아닙니다.", (string)bad["msg"]); Assert.True((bool)bad["none"]);
            var j = await r.Relay(Bt, B("join", new { code = (string)o3["code"] }));
            Assert.True((bool)j["ok"]);
            var H = new { code = (string)o3["code"], key = (string)o3["key"] };
            var G = new { code = (string)o3["code"], key = (string)j["key"] };
            Assert.Equal("보낼 수 없는 메시지입니다.", (string)(await r.Relay(Bt, B("send", new { G.code, G.key, s = 1, m = "글" })))["msg"]);
            await r.Relay(Bt, B("send", new { G.code, G.key, s = 1, m = new { t = "a" } }));
            await r.Relay(Bt, B("send", new { G.code, G.key, s = 1, m = new { t = "a" } }));
            await r.Relay(Bt, B("send", new { G.code, G.key, s = 2, m = new[] { 1, 2 } }));
            var rv = await r.Relay(A, B("recv", new { H.code, H.key, n = 0 }));
            Assert.Equal(2, ((JArray)rv["ms"]).Count); Assert.False((bool)rv["gone"]);
            Assert.Equal(new[] { "ok", "ms", "gone", "status" }, rv.Properties().Select(x => x.Name).ToArray());
            Assert.Equal("[1,2]", JsJson.Stringify(rv["ms"][1]["m"]));
            // 받았다고 알린 것은 버린다 — 쌓인 크기가 줄어든다
            Assert.True(r.S.Relay.TotalBytes > 0);
            var w = r.Relay(A, B("recv", new { H.code, H.key, n = 2 }));
            await Task.Delay(150);
            await r.Relay(Bt, B("send", new { G.code, G.key, s = 3, m = new { t = "b" } }));
            var got = await w;
            Assert.Equal(3, (int)got["ms"][0]["n"]);
            // 상대가 60초 넘게 묻지 않으면 끊김
            r.Clock.Advance(61000);
            Assert.True((bool)(await r.Relay(Bt, B("recv", new { G.code, G.key, n = 0 })))["gone"]);
            // 둘 다 120초 넘게 소식이 없으면 정리
            r.Clock.Advance(121000);
            await r.S.Serial.Run(r.S.Relay.Sweep);
            Assert.Equal(0, r.S.Relay.Count);
            Assert.Equal(0, r.S.Relay.TotalBytes);
            Assert.Equal("모르는 중계 요청입니다.", (string)(await r.Relay(A, B("x")))["msg"]);
        }
    }
}
