using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Features;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 14: /api/ops · soft · /api/trade · 정산 시계 (server.js 358–460)
    public class OpsTests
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

            public async Task<JObject> Post(string p, JToken b, string tok = null)
            {
                var r = await TestKit.Post(C, p, JsJson.Stringify(b), tok);
                var o = (JObject)r.body; o["status"] = r.status; return o;
            }

            public async Task<string> Reg(string id)
            {
                var r = await Post("/api/register", new JObject { ["id"] = id, ["pw"] = "longpassword", ["groups"] = new JArray("B1"), ["agree"] = Agree.DeepClone() });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                return (string)r["token"];
            }

            public async Task<string> Admin()
            {
                var r = await Post("/api/login", new JObject { ["id"] = "admin", ["pw"] = AdminPw });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                Assert.NotNull(r["me"]["seen"]);   // 응답의 me = db에 든 관리자(newSession이 적은 seen이 보인다 — dual.js가 찾은 차이)
                return (string)r["token"];
            }

            public Task<JObject> Ops(string tok, string cid, params JObject[] ops) { return Post("/api/ops", new JObject { ["cid"] = cid, ["ops"] = new JArray(ops) }, tok); }
            public Task<JObject> Trade(string tok, string fn, params JToken[] args) { return Post("/api/trade", new JObject { ["fn"] = fn, ["args"] = new JArray(args) }, tok); }

            public Task<JObject> User(string id) { return S.Serial.Run(() => (JObject)((JObject)S.Db.Root["users"])[id]); }
            public Task Edit(Action<JObject> f) { return S.Serial.Run(() => f(S.Db.Root)); }

            public async ValueTask DisposeAsync() { C?.Dispose(); if (S != null) await S.DisposeAsync(); }
        }

        static JObject Op(int seq, string fn, params JToken[] args) { return new JObject { ["seq"] = seq, ["fn"] = fn, ["args"] = new JArray(args) }; }
        static JObject Soft(int seq, JObject a) { return Op(seq, "soft", a); }
        static string Msg(JObject r, int seq)
        {
            var x = r["results"]?[seq.ToString()] as JObject;
            if (x == null) throw new Xunit.Sdk.XunitException("결과 " + seq + " 없음: " + JsJson.Stringify(new JObject { ["status"] = r["status"], ["results"] = r["results"], ["msg"] = r["msg"], ["ack"] = r["ack"] }));
            return (string)x["msg"];
        }

        [Fact]
        public async Task Ops_Whitelist_SameAsNode()
        {
            // server.js OPS 표를 읽어 이름 · 거름이 같은지
            var js = File.ReadAllText(Path.Combine(TestKit.Root, "server", "server.js"));
            var body = Regex.Match(js, @"const OPS = \{(.*?)\n\};", RegexOptions.Singleline).Groups[1].Value;
            var node = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(body, @"(\w+): \{([^}]*)\}")) node[m.Groups[1].Value] = m.Groups[2].Value;
            Assert.Equal(node.Keys.OrderBy(x => x, StringComparer.Ordinal), Ops.Table.Keys.OrderBy(x => x, StringComparer.Ordinal));
            foreach (var kv in node)
            {
                var sp = Ops.Table[kv.Key];
                Assert.Equal(Regex.IsMatch(kv.Value, @"\badmin: true"), sp.Admin);
                Assert.Equal(kv.Value.Contains("adminOrGuest: true"), sp.AdminOrGuest);
                Assert.Equal(kv.Value.Contains("noGuest: true"), sp.NoGuest);
                Assert.Equal(kv.Value.Contains("today: true"), sp.Today);
                Assert.Equal(kv.Value.Contains("noTarget: true"), sp.NoTarget);
                Assert.Equal(kv.Value.Contains("check:"), sp.Check != null);
                Assert.True(MetaApi.Has("Store." + kv.Key), kv.Key);
            }
            Assert.DoesNotContain("trust:", body);   // trust 거름은 지금 아무도 안 씀
            // PROTECTED · SOFT_BAD · 상한도 같은 값
            var prot = Regex.Match(js, @"const PROTECTED = new Set\(\[(.*?)\]\)").Groups[1].Value;
            Assert.Equal(Regex.Matches(prot, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal), Ops.Protected.OrderBy(x => x, StringComparer.Ordinal));
            var bad = Regex.Match(js, @"const SOFT_BAD = new Set\(\[(.*?)\]\)").Groups[1].Value;
            Assert.Equal(Regex.Matches(bad, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal), Ops.SoftBad.OrderBy(x => x, StringComparer.Ordinal));
            Assert.Contains("SOFT_MAX_KEYS = " + Ops.SoftMaxKeys + ", SOFT_MAX_BYTES = " + Ops.SoftMaxBytes, js);

            // 거름이 하는 일
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            var o = await r.Ops(t, "c1", Op(1, "grantGroup", "B2"), Op(2, "grantCard", "B1-U-01"), Op(3, "addGold", 50, "x"), Op(4, "restock"), Op(5, "shopSet", "x", true));
            Assert.Equal("관리자만 할 수 있습니다.", Msg(o, 1));
            Assert.Equal("보상은 서버가 정합니다.", Msg(o, 2));
            Assert.Equal("보상은 서버가 정합니다.", Msg(o, 3));
            Assert.Equal("관리자만 할 수 있습니다.", Msg(o, 4));
            Assert.Equal("관리자만 할 수 있습니다.", Msg(o, 5));
            // 필멸자(로그인은 닫혀 있다 — runOp를 바로): 상점 사고팔기 막음 · 보상(addGold)은 받되 check
            var g = await r.S.Serial.Run(() =>
            {
                var me = (JObject)r.S.Db.Root["users"]["가람"]; me["guest"] = true;
                var res = new[] { Op(6, "buyCard", "B1-U-01"), Op(7, "sellCard", "B1-U-01"), Op(8, "addGold", 0, "x"), Op(9, "addGold", 100001, "x"), Op(10, "addGold", "20", "판") }
                    .Select(x => r.S.Ops.RunOp(me, x)).ToArray();
                me.Remove("guest");
                return res;
            });
            Assert.Equal("필멸자 계정은 상점에서 사고팔 수 없습니다. '새 모험가'로 등록해 주세요.", (string)g[0]["msg"]);
            Assert.Equal("필멸자 계정은 상점에서 사고팔 수 없습니다. '새 모험가'로 등록해 주세요.", (string)g[1]["msg"]);
            Assert.Equal("보상으로 받을 수 있는 조각이 아닙니다.", (string)g[2]["msg"]);
            Assert.Equal("보상으로 받을 수 있는 조각이 아닙니다.", (string)g[3]["msg"]);
            Assert.Null((g[4] as JObject)?["msg"]);   // +"20" = 20 → 받음
            Assert.DoesNotContain("보상 가람 +20", r.Out.ToString());   // addGold는 기록 줄 없음(trust 거름이 빠져서 — Node와 같음)
            // today: 기기가 보낸 날짜 대신 서버의 오늘 · 어제 — 기록 줄이 남는다(순례)
            o = await r.Ops(t, "c1", Op(11, "pilgrimClaim", "take", "1999-01-01", new JArray("1999-01-01")));
            Assert.Matches(@"\] 순례 가람 첫 승 1999-01-01 받기 → 거절: ", r.Out.ToString());
            // 관리자: noTarget 함수는 대상 없이, 돌려준 것 없으면 결과 칸이 빠진다(undefined)
            var a = await r.Admin();
            o = await r.Ops(a, "c2", Op(1, "restock"), Op(2, "restock", 1));
            Assert.Equal(Ops.MsgError, Msg(o, 2));   // restock(1) = Node도 TypeError
            Assert.True((bool)o["ok"]);
            Assert.True(o["results"]["1"] == null, JsJson.Stringify(o["results"]));
            Assert.Equal(2, (int)o["ack"]);
        }

        [Fact]
        public async Task Ops_UnknownOrProtoName_Rejected()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            var names = new[] { "valueOf", "constructor", "__proto__", "hasOwnProperty", "toString", "matchSettle", "matchSrvEnd", "register", "data", "" };
            var o = await r.Ops(t, "c", names.Select((n, i) => Op(i + 1, n)).ToArray());
            for (int i = 0; i < names.Length; i++) Assert.Equal("모르는 작업입니다: " + names[i], Msg(o, i + 1));
            Assert.DoesNotContain("\"users\"", JsJson.Stringify(o["results"]));
            // fn이 글이 아니어도 String(fn || "")
            o = await r.Ops(t, "c", new JObject { ["seq"] = 20, ["fn"] = 5 }, new JObject { ["seq"] = 21 });
            Assert.Equal("모르는 작업입니다: 5", Msg(o, 20));
            Assert.Equal("모르는 작업입니다: ", Msg(o, 21));
            // op가 null이면 Node처럼 500
            var bad = await r.Post("/api/ops", JObject.Parse("{\"ops\":[null]}"), t);
            Assert.Equal(500, (int)bad["status"]);
        }

        [Fact]
        public async Task Ops_ResentSeq_AppliedOnce()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            var o = await r.Ops(t, "pc", Soft(1, new JObject { ["fields"] = new JObject { ["note"] = 1 } }), Soft(2, new JObject { ["fields"] = new JObject { ["n2"] = 1 } }));
            Assert.Equal(2, (int)o["ack"]); Assert.Equal(2, ((JObject)o["results"]).Count);
            Assert.Equal(1, (int)o["me"]["note"]);
            // 다시 보낸 1 · 2는 건너뛰고 3만
            o = await r.Ops(t, "pc", Soft(1, new JObject { ["fields"] = new JObject { ["note"] = 9 } }), Soft(2, new JObject { ["fields"] = new JObject { ["note"] = 9 } }), Soft(3, new JObject { ["fields"] = new JObject { ["n3"] = 1 } }));
            Assert.Equal(3, (int)o["ack"]); Assert.Equal(new[] { "3" }, ((JObject)o["results"]).Properties().Select(p => p.Name));
            Assert.Equal(1, (int)(await r.User("가람"))["note"]);
            // 작업 없이 = 지난 ack
            o = await r.Ops(t, "pc");
            Assert.Equal(3, (int)o["ack"]); Assert.Empty((JObject)o["results"]);
            // 다른 기기(cid)는 따로 센다 · cid는 40자까지 · 없으면 "x"
            o = await r.Ops(t, "phone", Soft(1, new JObject { ["fields"] = new JObject { ["note"] = 2 } }));
            Assert.Equal(1, (int)o["ack"]); Assert.Equal(2, (int)o["me"]["note"]);
            o = await r.Post("/api/ops", new JObject { ["cid"] = new string('c', 60), ["ops"] = new JArray(Soft(1, new JObject())) }, t);
            o = await r.Post("/api/ops", new JObject { ["ops"] = new JArray(Soft(4, new JObject())) }, t);
            var sess = await r.S.Serial.Run(() => r.S.Sessions.Of("Bearer " + t).S["clients"].DeepClone());
            Assert.Equal(new[] { "pc", "phone", new string('c', 40), "x" }, ((JObject)sess).Properties().Select(p => p.Name));
            Assert.Equal(4, (int)sess["x"]["seq"]);
            // 결과 + 스냅샷
            foreach (var k in new[] { "ok", "results", "ack", "me", "stock", "shop", "unread", "rev", "now" }) Assert.NotNull(o[k]);
        }

        [Fact]
        public async Task Ops_Max200()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            var o = await r.Ops(t, "c", Enumerable.Range(1, 250).Select(i => Soft(i, new JObject())).ToArray());
            Assert.Equal(200, ((JObject)o["results"]).Count);
            Assert.Equal(200, (int)o["ack"]);
        }

        [Fact]
        public async Task Ops_ClientsKeep12()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            for (int i = 0; i < 14; i++) { r.Clock.Advance(1000); await r.Ops(t, "d" + i); }
            var cl = await r.S.Serial.Run(() => (JObject)r.S.Sessions.Of("Bearer " + t).S["clients"].DeepClone());
            Assert.Equal(Enumerable.Range(2, 12).Select(i => "d" + i), cl.Properties().Select(p => p.Name));
            Assert.Equal(r.Clock.NowMs, (long)cl["d13"]["at"]);
        }

        [Fact]
        public async Task Soft_Patch_Drop_Limits()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            var before = (JObject)(await r.User("가람")).DeepClone();
            // PROTECTED · SOFT_BAD는 무시, 나머지는 덮어씀(patch 없이는 지우지 않음)
            var o = await r.Ops(t, "c", Soft(1, new JObject { ["fields"] = JObject.Parse("{\"gold\":999999,\"xp\":5,\"pw\":\"x\",\"__proto__\":{\"admin\":true},\"constructor\":1,\"prototype\":1,\"email\":\"a@b\",\"admin\":true,\"hand\":[1,2],\"opt\":{\"bgm\":\"off\"}}"), ["drop"] = new JArray("opt") }));
            Assert.True((bool)o["results"]["1"]["ok"]);
            var u = await r.User("가람");
            Assert.Equal(before["gold"], u["gold"]); Assert.Equal(before["pw"], u["pw"]); Assert.False(JsValue.Truthy(u["admin"])); Assert.Null(u["__proto__"]); Assert.Null(u["constructor"]);
            Assert.Equal("off", (string)u["opt"]["bgm"]); Assert.Equal(2, ((JArray)u["hand"]).Count);
            // patch + drop: 지운 칸만 지움(PROTECTED는 못 지움) · 배열 이름도 글로 바꿔 본다(["pw"])
            o = await r.Ops(t, "c", Soft(2, new JObject { ["patch"] = true, ["fields"] = new JObject { ["n"] = 1 }, ["drop"] = JArray.Parse("[\"hand\",\"gold\",\"id\",[\"pw\"],\"nothing\"]") }));
            u = await r.User("가람");
            Assert.Null(u["hand"]); Assert.Equal(before["gold"], u["gold"]); Assert.Equal("가람", (string)u["id"]); Assert.Equal(before["pw"], u["pw"]); Assert.Equal(1, (int)u["n"]);
            // freshDrop
            await r.Edit(db => db["users"]["가람"]["fresh"] = new JObject { ["A"] = 1, ["B"] = 2 });
            o = await r.Ops(t, "c", Soft(3, new JObject { ["freshDrop"] = new JArray("A", "Z") }));
            Assert.Equal(new[] { "B" }, ((JObject)(await r.User("가람"))["fresh"]).Properties().Select(p => p.Name));
            o = await r.Ops(t, "c", Soft(4, new JObject { ["freshDrop"] = 5 }));   // 돌 수 없는 값 = Node의 TypeError
            Assert.Equal(Ops.MsgError, Msg(o, 4));
            // 300KB · 200칸 · 1MB
            o = await r.Ops(t, "c", Soft(5, new JObject { ["fields"] = new JObject { ["big"] = new string('x', 300001) } }));
            Assert.Equal("너무 큽니다.", Msg(o, 5));
            var many = new JObject(); for (int i = 0; i < 200; i++) many["k" + i] = i;
            o = await r.Ops(t, "c", Soft(6, new JObject { ["fields"] = many }));
            Assert.Equal("저장할 칸이 너무 큽니다.", Msg(o, 6));
            Assert.Contains("막음 가람 soft 칸이 너무 큼", r.Out.ToString());
            Assert.Null((await r.User("가람"))["k0"]);   // 거절이면 아무것도 안 바뀜
            for (int i = 0; i < 3; i++)
            {
                o = await r.Ops(t, "c", Soft(7 + i, new JObject { ["fields"] = new JObject { ["blob" + i] = new string('y', 290000) } }));
                Assert.True((bool)o["results"][(7 + i).ToString()]["ok"]);
            }
            o = await r.Ops(t, "c", Soft(11, new JObject { ["fields"] = new JObject { ["blob3"] = new string('y', 290000) } }));
            Assert.Equal("저장할 칸이 너무 큽니다.", Msg(o, 11));
            // 지우면 다시 됨
            o = await r.Ops(t, "c", Soft(12, new JObject { ["patch"] = true, ["drop"] = new JArray("blob0"), ["fields"] = new JObject { ["blob3"] = new string('y', 290000) } }));
            Assert.True((bool)o["results"]["12"]["ok"]);
        }

        [Fact]
        public async Task Ops_TargetOtherUser_AdminOnly()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람"); await r.Reg("미라");
            var o = await r.Ops(t, "c", new JObject { ["seq"] = 1, ["fn"] = "clearDraft", ["target"] = "미라", ["args"] = new JArray("B1") },
                new JObject { ["seq"] = 2, ["fn"] = "clearDraft", ["target"] = "없는이", ["args"] = new JArray("B1") },
                new JObject { ["seq"] = 3, ["fn"] = "clearDraft", ["target"] = "__proto__" },
                new JObject { ["seq"] = 4, ["fn"] = "clearDraft", ["target"] = "가람", ["args"] = new JArray("B1") });
            Assert.Equal("다른 모험가의 데이터는 바꿀 수 없습니다.", Msg(o, 1));
            Assert.Equal("없는 모험가입니다.", Msg(o, 2));
            Assert.Equal("없는 모험가입니다.", Msg(o, 3));
            Assert.Equal(JTokenType.Null, o["results"]["4"].Type);   // 나를 적으면 됨 · undefined → null
            var a = await r.Admin();
            o = await r.Ops(a, "c", new JObject { ["seq"] = 1, ["fn"] = "grantGroup", ["target"] = "미라", ["args"] = new JArray("B2") });
            Assert.Equal(JTokenType.Null, o["results"]["1"].Type);
            Assert.Contains("B2", (await r.User("미라"))["owned"].ToString() + (await r.User("미라"))["group"]);
            // 기기가 보낸 { "$user": id }는 모험가로 바뀌지 않는다(그대로 인자)
            o = await r.Ops(t, "c", Op(5, "saveDeck", "B1", new JObject { ["$user"] = "미라" }, "x"));
            Assert.DoesNotContain("longpassword", JsJson.Stringify(o));
            Assert.Equal(JTokenType.Object, o["results"]["5"].Type);
        }

        [Fact]
        public async Task Trade_Fns_Whitelist()
        {
            await using var r = await new Rig().Up();
            var t = await r.Reg("가람");
            foreach (var fn in new[] { "liveResult", "sweep", "prune", "livePair", "constructor", "__proto__", "" })
            {
                var x = await r.Trade(t, fn);
                Assert.False((bool)x["ok"]); Assert.Equal("모르는 거래 요청입니다.", (string)x["msg"]);
                Assert.Null(x["me"]);
            }
            var b = await r.Trade(t, "board");
            Assert.True((bool)b["ok"]); Assert.True((bool)b["result"]["ok"]); Assert.NotNull(b["me"]); Assert.NotNull(b["rev"]);
            // 고치는 요청은 기록 줄 (새 모험가는 거래를 못 한다)
            var c = await r.Trade(t, "create", new JObject { ["give"] = new JObject { ["shards"] = 10 }, ["want"] = new JObject { ["cards"] = new JObject { ["B1-U-01"] = 1 } } });
            Assert.False((bool)c["result"]["ok"]);
            Assert.Contains("] 거래 가람 create → " + (string)c["result"]["msg"], r.Out.ToString());
            Assert.StartsWith("새 모험가는 등록하고 24시간이 지나고", (string)c["result"]["msg"]);
            // 읽는 요청은 기록하지 않는다
            Assert.DoesNotContain("거래 가람 board", r.Out.ToString());
        }

        async Task<(Rig r, string a, string b)> TwoTraders()
        {
            var r = await new Rig().Up();
            var a = await r.Reg("가람"); var b = await r.Reg("미라");
            r.Clock.Advance(25 * 3600000L);
            await r.Edit(db => { foreach (var id in new[] { "가람", "미라" }) db["users"][id]["stats"] = new JObject { ["w"] = 3, ["l"] = 0 }; });
            return (r, a, b);
        }

        [Fact]
        public async Task Trade_LiveSettle_WaitsForPeer()
        {
            var (r, a, b) = await TwoTraders();
            await using (r)
            {
                var waits = new List<int>();
                r.S.Trade.Delay = (ms, ct) => { lock (waits) waits.Add(ms); return Task.Delay(ms, ct); };
                var gold0 = (await r.Post("/api/me", new JObject(), b))["me"]["gold"];
                var empty = new JObject { ["cards"] = new JObject(), ["shards"] = 0 };
                var ten = new JObject { ["cards"] = new JObject(), ["shards"] = 10 };
                var ta = r.Trade(a, "liveSettle", ten, empty, "미라", "room-1");
                await Task.Delay(700);
                Assert.False(ta.IsCompleted);   // 먼저 온 쪽은 붙잡혀 있다
                var rb = await r.Trade(b, "liveSettle", empty, ten, "가람", "room-1");
                Assert.True((bool)rb["result"]["ok"]); Assert.Null(rb["result"]["pending"]);
                var done = await Task.WhenAny(ta, Task.Delay(3000));
                Assert.Same(ta, done);
                var ra = await ta;
                Assert.True((bool)ra["result"]["ok"]); Assert.Null(ra["result"]["pending"]);   // 상대 쪽 결과(liveResult)로 끝남
                Assert.Equal((string)rb["result"]["id"], (string)ra["result"]["id"]);
                Assert.NotNull(ra["me"]);
                lock (waits) { Assert.True(waits.Count >= 3); Assert.All(waits, ms => Assert.Equal(200, ms)); }
                Assert.Contains("] 거래 가람 liveSettle → 됨", r.Out.ToString());
                // 상대가 오지 않으면 100번(20초) 기다린 뒤 pending 그대로
                int n = 0;
                r.S.Trade.Delay = (ms, ct) => { n++; return Task.CompletedTask; };
                var lone = await r.Trade(a, "liveSettle", ten, empty, "미라", "room-2");
                Assert.True((bool)lone["result"]["pending"]);
                Assert.Equal(100, n);
            }
        }

        [Fact]
        public async Task Sweep_Every20s()
        {
            Assert.Equal(20000, Trade.SweepMs);
            await using var r = await new Rig().Up();
            await r.Edit(db =>
            {
                db["trade"] = JObject.Parse("{\"v\":1,\"seq\":5,\"listings\":{},\"notices\":{},\"live\":{},\"livePend\":{\"k|a|b\":{\"id\":\"L1\",\"uid\":\"없는이\",\"peer\":\"b\",\"key\":\"k\",\"give\":{\"cards\":{},\"shards\":5},\"get\":{\"cards\":{},\"shards\":0},\"at\":0}}}");
                db["matches"] = JObject.Parse("{\"M1\":{\"uid\":\"없는이\",\"mode\":\"online\",\"state\":\"pair\",\"end\":0,\"at\":1800000000000}}");
            });
            await r.S.Serial.Run(r.S.Trade.Sweep);
            var log = r.Out.ToString();
            Assert.True(log.Contains("기한 정산"), log);
            Assert.Matches(@"\[\d\d:\d\d:\d\d\] 거래 기한 정산 1건", log);
            Assert.Matches(@"\[\d\d:\d\d:\d\d\] 보상 상대 보고 없는 온라인 판 1개 닫음", log);
            Assert.Equal("done", await r.S.Serial.Run(() => (string)r.S.Db.Root["matches"]["M1"]["state"]));
            int lines = log.Split('\n').Length;
            await r.S.Serial.Run(r.S.Trade.Sweep);   // 할 일이 없으면 조용
            Assert.Equal(lines, r.Out.ToString().Split('\n').Length);
        }
    }
}
