using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Meta;
using Etherion.Core.Online;
using Etherion.Server.Core;
using Etherion.Server.Features;
using Etherion.Server.Features.Bots;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 19: 서버 봇(server/bots) — 수(관리자 > config > --bots) · 숨은 계정 · 상대에 맞춘 덱 · 판 소식만 보는 생각 · 코인 차례 · 시험용 빠르기.
    //   한 판 끝까지(봇 방에 사람 손이 들어가 둔다)는 Bots_PlaysWholeGame_WithHuman. tools/bots/e2e.js(진짜 화면)는 Task 21에서 run.js로 돈다
    public class BotTests
    {
        static readonly JObject Agree = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true };

        sealed class Rig : IAsyncDisposable
        {
            public EtherionServer S;
            public HttpClient C;
            public StringWriter Out = new StringWriter();
            public string Dir;

            // 봇이 바로 방을 열도록 시간은 짧게(start · open · 수 두는 시간 모두 1~5ms)
            public async Task<Rig> Up(string cfg, bool fast = true, params string[] extra)
            {
                Dir = TestKit.TempDir();
                File.WriteAllText(Path.Combine(Dir, "config.json"), cfg);
                S = TestKit.Make(Dir, null, Out, extra);
                if (fast) foreach (var k in S.Bots.Pace.Keys.ToList()) S.Bots.Pace[k] = k == "open" || k == "foeWait" || k == "rematch" ? new[] { 600e3, 600e3 } : new[] { 1.0, 5.0 };
                else foreach (var k in S.Bots.Pace.Keys.ToList()) S.Bots.Pace[k] = new[] { 3600e3, 3600e3 };   // 시험 동안 방을 열지 않는다
                await S.StartAsync();
                C = TestKit.Client(S);
                S.Streams.Delay = (ms, ct) => Task.Delay(Math.Min(ms, 300), ct);
                return this;
            }

            public async Task<JObject> Post(string p, JObject b, string tok = null)
            {
                var r = await TestKit.Post(C, p, JsJson.Stringify(b), tok);
                return r.body as JObject;
            }

            public async Task<string> Reg(string id, string g = "B1")
            {
                var r = await Post("/api/register", new JObject { ["id"] = id, ["pw"] = "longpassword", ["groups"] = new JArray(g), ["agree"] = Agree.DeepClone() });
                Assert.True((bool)r["ok"], (string)r["msg"]);
                return (string)r["token"];
            }

            public JArray Ids { get { return (JArray)S.Db.Root["bots"]["ids"]; } }

            public async ValueTask DisposeAsync() { C?.Dispose(); if (S != null) await S.DisposeAsync(); }
        }

        [Fact]
        public async Task Bots_Count_FromAdminOrConfigOrCli()
        {
            // config "bots": 2 → 계정 둘 · 1분마다 다시 읽음(여기서는 ReadCfg를 바로)
            await using (var r = await new Rig().Up("{\"codeGapSec\":0,\"bots\":2}", fast: false))
            {
                Assert.Equal(2, r.S.Bots.Count);
                Assert.Equal(2, r.Ids.Count);
                File.WriteAllText(Path.Combine(r.Dir, "config.json"), "{\"codeGapSec\":0,\"bots\":true}");
                await r.S.Serial.Run(r.S.Bots.ReadCfg);
                Assert.Equal(2, r.S.Bots.Count);
                File.WriteAllText(Path.Combine(r.Dir, "config.json"), "{\"codeGapSec\":0,\"bots\":9}");
                await r.S.Serial.Run(r.S.Bots.ReadCfg);
                Assert.Equal(5, r.S.Bots.Count);
                Assert.Equal(5, r.Ids.Count);
                // 관리자 설정(db.bots.want)이 config보다 먼저 — 그 뒤로 config를 바꿔도 그대로
                var a = await r.S.Serial.Run(() => r.S.Bots.Admin(new JObject { ["count"] = 1 }, "admin"));
                Assert.True((bool)a["ok"]);
                Assert.Equal(1, (int)a["count"]); Assert.Equal(5, (int)a["max"]); Assert.False((bool)a["fixed"]);
                Assert.Equal(5, ((JArray)a["bots"]).Count);
                Assert.Equal(new[] { true, false, false, false, false }, ((JArray)a["bots"]).Select(x => (bool)x["on"]).ToArray());
                Assert.Equal("rest", (string)a["bots"][0]["state"]); Assert.Equal("off", (string)a["bots"][1]["state"]);
                Assert.Equal(1, (int)r.S.Db.Root["bots"]["want"]);
                File.WriteAllText(Path.Combine(r.Dir, "config.json"), "{\"codeGapSec\":0,\"bots\":3}");
                await r.S.Serial.Run(r.S.Bots.ReadCfg);
                Assert.Equal(1, r.S.Bots.Count);
                // count 없이 부르면 보기만
                var show = await r.S.Serial.Run(() => r.S.Bots.Admin(new JObject(), "admin"));
                Assert.Equal(1, (int)show["count"]);
                // 관리자가 아니면 거절
                var tok = await r.Reg("보통사람");
                var no = await r.Post("/api/admin/bots", new JObject { ["count"] = 3 }, tok);
                Assert.False((bool)no["ok"]); Assert.Equal("관리자만 할 수 있습니다.", (string)no["msg"]);
            }
            // --bots N이면 그 수로 고정 — config · 관리자 설정 모두 무시
            await using (var r = await new Rig().Up("{\"codeGapSec\":0,\"bots\":1}", false, "--bots", "3"))
            {
                Assert.Equal(3, r.S.Bots.Count);
                Assert.True(r.S.Bots.Fixed);
                await r.S.Serial.Run(r.S.Bots.ReadCfg);
                Assert.Equal(3, r.S.Bots.Count);
                var a = await r.S.Serial.Run(() => r.S.Bots.Admin(new JObject { ["count"] = 0 }, "admin"));
                Assert.False((bool)a["ok"]); Assert.Equal("서버를 --bots로 켜서 수가 고정되어 있습니다.", (string)a["msg"]);
            }
            // clampN
            Assert.Equal(2, Bots.ClampN(new JValue(true)));
            Assert.Equal(0, Bots.ClampN(new JValue(false)));
            Assert.Equal(4, Bots.ClampN(new JObject { ["count"] = 4.9 }));
            Assert.Equal(3, Bots.ClampN(new JValue("3")));
            Assert.Equal(0, Bots.ClampN(new JValue(-2)));
            Assert.Equal(0, Bots.ClampN(new JValue("x")));
            Assert.Equal(0, Bots.ClampN(null));
        }

        [Fact]
        public async Task Bots_AccountsHidden()
        {
            await using var r = await new Rig().Up("{\"codeGapSec\":0,\"bots\":1}", fast: false);
            var id = (string)r.Ids[0];
            var u = (JObject)r.S.Db.Root["users"][id];
            // 보통 모험가 모양 · 암호 · 이메일 없음 → 아무도 로그인할 수 없다. 봇 표시는 db.bots.ids에만
            Assert.Equal(JTokenType.Null, u["pw"].Type);
            Assert.Null(u["email"]);
            Assert.Equal(new[] { "id", "pw", "admin", "created", "group", "owned", "collection", "decks", "stats", "gold", "deck50", "uid", "agree" }, u.Properties().Select(p => p.Name).ToArray());
            Assert.DoesNotContain(u.Properties(), p => p.Name.Contains("bot", StringComparison.OrdinalIgnoreCase));
            Assert.Matches("^A[0-9A-F]{12}$", (string)u["uid"]);
            Assert.True(Names.NameOk(id) && id.Length >= 2 && id.Length <= 16);
            foreach (var g in ((JObject)u["owned"]).Properties().Select(p => p.Name)) Assert.True(r.S.Meta.DeckPlayable(u, g), g);
            var login = await r.Post("/api/login", new JObject { ["id"] = id, ["pw"] = "" });
            Assert.False((bool)login["ok"]);
            Assert.True(r.S.Bots.IsBot(id)); Assert.False(r.S.Bots.IsBot("남"));
            // 다시 켜면 지워진 계정은 ids에서 빠진다
            await r.S.Serial.Run(() => { ((JObject)r.S.Db.Root["users"]).Remove(id); });
            var b2 = new Bots(r.S, null, Path.Combine(r.Dir, "config.json"), _ => null);
            Assert.Empty(r.Ids);
        }

        [Fact]
        public async Task Bots_DeckScaledToFoe()
        {
            await using var r = await new Rig().Up("{\"codeGapSec\":0,\"bots\":1}", fast: false);
            var id = (string)r.Ids[0];
            var D = TestKit.Data;
            var u = (JObject)r.S.Db.Root["users"][id];
            string g = ((JObject)u["owned"]).Properties().First().Name;
            int baseScore = Grades.DeckScore(D, D.STARTER_DECKS[g]).total;
            int foeBase = Grades.DeckScore(D, D.STARTER_DECKS["B1"]).total;
            await r.Reg("상대");
            var got = new List<(double ratio, int score)>();
            foreach (var ratio in new[] { 0.85, 1.0, 1.2 })
            {
                bool ok = await r.S.Serial.Run(() => r.S.Bots.DeckForTest(id, g, "상대", "B1", (int)Math.Round(foeBase * ratio)));
                Assert.True(ok);
                var d = (JObject)r.S.Db.Root["users"][id]["decks"][g];
                var cards = new Etherion.Core.Js.OrderedMap<string, int>();
                foreach (var p in ((JObject)d["cards"]).Properties()) cards[p.Name] = (int)p.Value;
                Assert.Equal(D.RULES.deckSize, cards.Sum(kv => kv.Value));
                Assert.True(r.S.Meta.DeckPlayable(u, g));   // 봇은 그 덱의 카드를 가진 것으로(collection)
                got.Add((ratio, Grades.DeckScore(D, cards).total));
            }
            // 목표 = 내 깃발 기본 덱 점수 × 상대 비율 — 꾸민 덱은 기본 덱보다 목표에 가깝고(같은 목표의 AiDeck과 같은 덱), 비율이 클수록 센 덱
            foreach (var (ratio, score) in got)
            {
                double target = Math.Round(baseScore * ratio);
                Assert.True(Math.Abs(score - target) <= Math.Abs(baseScore - target) + AiDeck.AIDECK.tol, ratio + ": " + score + " / " + target + " (기본 " + baseScore + ")");
            }
            Assert.True(got[0].score < got[2].score, string.Join(",", got));
            // 상대 시즌 등급이 높으면 조금 세게(RANK_SCALE 0.97~1.05)
            await r.S.Serial.Run(() => { r.S.Db.Root["users"]["상대"]["rank"] = new JObject { ["pts"] = 0 }; });
            await r.S.Serial.Run(() => r.S.Bots.DeckForTest(id, g, "상대", "B1", foeBase));
            int low = Score(r, id, g);
            await r.S.Serial.Run(() => { r.S.Db.Root["users"]["상대"]["rank"] = new JObject { ["pts"] = 1e9 }; });
            await r.S.Serial.Run(() => r.S.Bots.DeckForTest(id, g, "상대", "B1", foeBase));
            int high = Score(r, id, g);
            Assert.True(high > low, low + " < " + high);
        }

        static int Score(Rig r, string id, string g)
        {
            var cards = new Etherion.Core.Js.OrderedMap<string, int>();
            foreach (var p in ((JObject)r.S.Db.Root["users"][id]["decks"][g]["cards"]).Properties()) cards[p.Name] = (int)p.Value;
            return Grades.DeckScore(TestKit.Data, cards).total;
        }

        // 판 하나를 사람 둘이 시작한 뒤 판 소식(view)만으로 봇 생각을 부른다: 숨은 것이 없는 판으로 Core 상태를 세우고, 그 수는 서버가 받는다
        [Fact]
        public async Task Bots_SeesOnlyView()
        {
            await using var r = await new Rig().Up("{\"codeGapSec\":0}", fast: false);
            var t0 = await r.Reg("가람"); var t1 = await r.Reg("미라");
            var deck = (JObject)r.S.Db.Root["users"]["가람"]["decks"]["B1"]["cards"];
            var made = await (await r.S.Serial.Run(() => r.S.Matches.Create(
                new JObject { ["uid"] = "가람", ["deck"] = new JObject { ["name"] = "가람", ["group"] = "B1", ["cards"] = deck.DeepClone() } },
                new JObject { ["uid"] = "미라", ["deck"] = new JObject { ["name"] = "미라", ["group"] = "B1", ["cards"] = deck.DeepClone() } }, new JObject())));
            string mid = (string)made["id"];
            var tok = new[] { t0, t1 };
            Func<int, Task<JObject>> poll = i => r.Post("/api/match", new JObject { ["a"] = "poll", ["id"] = mid, ["ver"] = -1 }, tok[i]);
            var s0 = await poll(0);
            Assert.Equal("mull", (string)s0["wait"]);
            var D = TestKit.Data;
            // 멀리건: 판 소식으로만
            foreach (var i in new[] { 0, 1 })
            {
                var v = (JObject)(await poll(i))["view"];
                var back = ServerBot.Mull(D, v, i);
                var mine = ((JArray)v["players"][i]["hand"]).Select(x => (int)x["uid"]).ToList();
                Assert.All(back, u => Assert.Contains(u, mine));
                var mr = await r.Post("/api/match", new JObject { ["a"] = "mull", ["id"] = mid, ["u"] = new JArray(back) }, tok[i]);
                Assert.True((bool)mr["ok"], mr.ToString());
            }
            var s = await poll(0);
            Assert.Equal("prep", (string)s["wait"]);
            int p = (int)s["p"];
            var view = (JObject)(await poll(p))["view"];
            var foe = (JObject)view["players"][1 - p];
            Assert.Null(foe["deck"]); Assert.All((JArray)foe["hand"], h => Assert.Equal(new[] { "uid" }, ((JObject)h).Properties().Select(x => x.Name).ToArray()));
            // Core 상태: 상대 덱 장수 = deckN · 손패 uid는 그대로 · id는 상대 깃발 기본 덱에서
            var m = ServerBot.Setup(D, view, p, deck.Properties().ToDictionary(x => x.Name, x => (int)x.Value), 77);
            Assert.Equal((int)foe["deckN"], m.players[1 - p].deck.Count);
            Assert.Equal(((JArray)foe["hand"]).Select(x => (int)x["uid"]), m.players[1 - p].hand.Select(x => x.uid));
            Assert.All(m.players[1 - p].hand, it => Assert.True(D.STARTER_DECKS["B1"].ContainsKey(it.id)));
            Assert.Equal(((JArray)view["players"][p]["hand"]).Select(x => (string)x["id"]), m.players[p].hand.Select(x => x.id));
            // 같은 판 소식 · 같은 씨앗 → 같은 생각(판의 숨은 것에 기대지 않는다)
            var plan = ServerBot.Prep(D, view, p, deck.Properties().ToDictionary(x => x.Name, x => (int)x.Value), 12345);
            var again = ServerBot.Prep(D, (JObject)view.DeepClone(), p, deck.Properties().ToDictionary(x => x.Name, x => (int)x.Value), 12345);
            Assert.Equal(JsJson.Stringify(new JArray(plan.acts.Select(a => a.ToJson()))), JsJson.Stringify(new JArray(again.acts.Select(a => a.ToJson()))));
            Assert.NotEmpty(plan.acts);
            // 그 수를 그때 칸으로 바꿔 보내면 서버가 받는다
            int okN = 0;
            foreach (var a in plan.acts)
            {
                var x = BotPlan.ResolveAct(view, p, a); if (x == null) continue;
                var o = await r.Post("/api/match", new JObject { ["a"] = "act", ["id"] = mid, ["fn"] = x["fn"], ["v"] = x["v"] }, tok[p]);
                if ((bool)o["ok"]) { okN++; view = (JObject)o["view"]; }
            }
            Assert.True(okN > 0);
            if (!plan.stop) for (int k = 0; k < 8; k++)
            {
                var mv = BotPlan.NextMove(view, p, plan.order); if (mv == null) break;
                var o = await r.Post("/api/match", new JObject { ["a"] = "act", ["id"] = mid, ["fn"] = mv["fn"], ["v"] = mv["v"] }, tok[p]);
                Assert.True((bool)o["ok"], o.ToString()); view = (JObject)o["view"];
            }
            if (!plan.stop && plan.order != null)
                Assert.Equal(plan.order.Where(u => view["players"][p]["field"].Any(f => f.Type != JTokenType.Null && (int)f["uid"] == u)), view["players"][p]["field"].Where(f => f.Type != JTokenType.Null).Select(f => (int)f["uid"]).Take(plan.order.Count(u => view["players"][p]["field"].Any(f => f.Type != JTokenType.Null && (int)f["uid"] == u))));
            // 내 차례가 아니면 아무 수도 없다
            var other = ServerBot.Prep(D, (JObject)(await poll(1 - p))["view"], 1 - p, null, 1);
            Assert.Empty(other.acts); Assert.Equal("not my prep", other.why);
        }

        [Fact]
        public void Bots_Pace_Fast()
        {
            var dir = TestKit.TempDir();
            File.WriteAllText(Path.Combine(dir, "config.json"), "{\"codeGapSec\":0}");
            var s = EtherionServer.Create(new ServerOptions
            {
                Args = new[] { "--config", Path.Combine(dir, "config.json"), "--data", Path.Combine(dir, "db.json"), "--no-open", "--host", "127.0.0.1", "--port", "0" },
                Env = k => k == "ETHERION_BOT_FAST" ? "0.02" : null, Out = new StringWriter(), Err = new StringWriter(), GameData = TestKit.Data
            });
            var plain = TestKit.Make(dir);
            // 방을 여는 · 쉬는 시간만 줄인다 — 수를 두는 시간(act · actSlow · move · ready · cdone · look · mull)은 그대로
            foreach (var k in new[] { "start", "open", "rest", "nightRest", "greet", "start2", "foeWait", "rematch" })
                Assert.Equal(plain.Bots.Pace[k].Select(v => v * 0.02), s.Bots.Pace[k]);
            foreach (var k in new[] { "act", "actSlow", "move", "ready", "cdone", "look", "mull" })
                Assert.Equal(plain.Bots.Pace[k], s.Bots.Pace[k]);
            Assert.Equal(new[] { 8e3, 120e3 }, plain.Bots.Pace["start"]);
            Assert.Equal(new[] { 700.0, 2600 }, plain.Bots.Pace["act"]);
        }

        // 사람 손 하나가 봇 방에 들어가 한 판 끝까지: 봇이 방을 열고 → 덱을 맞추고 준비 → 시작 → 멀리건 · 준비 · 전투 · 코인 다시 던지기 → 판 끝(보상 자리 = MatchSrvEnd)
        //   코인: 봇이 알린 결정(소식 ev의 coin)은 전투마다 교전 차례대로 · 같은 열쇠 두 번 없음. 받은 전투마다 NextCoin을 되풀이해도 차례가 앞으로만
        [Fact]
        public async Task Bots_PlaysWholeGame_CoinDecisionsInOrder()
        {
            await using var r = await new Rig().Up("{\"codeGapSec\":0}", true, "--bots", "1");
            var tok = await r.Reg("시험하는사람");
            var D = TestKit.Data;
            string rid = null;
            for (int i = 0; i < 200 && rid == null; i++)
            {
                var L = await r.Post("/api/room", new JObject { ["a"] = "list" }, tok);
                rid = ((JArray)L["rooms"]).Where(x => (string)x["status"] == "wait" && (int)x["n"] == 1).Select(x => (string)x["id"]).FirstOrDefault();
                if (rid == null) await Task.Delay(50);
            }
            Assert.NotNull(rid);
            Assert.True((bool)(await r.Post("/api/room", new JObject { ["a"] = "join", ["id"] = rid, ["flag"] = "B1" }, tok))["ok"]);
            string mid = null;
            for (int i = 0; i < 400 && mid == null; i++)
            {
                var room = await r.S.Serial.Run(() => r.S.Rooms.Peek("시험하는사람"));
                var snap = await r.S.Serial.Run(() => room == null ? null : new { room.Status, room.Match, Ready = room.Members.Find(m => m.Id == "시험하는사람")?.Ready ?? false });
                if (snap != null && snap.Match != null) { mid = snap.Match; break; }
                if (snap != null && !snap.Ready) await r.Post("/api/room", new JObject { ["a"] = "ready", ["v"] = true }, tok);
                else await r.Post("/api/room", new JObject { ["a"] = "ping" }, tok);
                await Task.Delay(50);
            }
            Assert.NotNull(mid);
            var M = await r.S.Serial.Run(() => r.S.Matches.Get(mid));
            int me = Array.IndexOf(M.Uids, "시험하는사람"), bot = 1 - me;
            Assert.True(r.S.Bots.IsBot(M.Uids[bot]));

            JToken ver = -1, ln = 0, en = 0;
            var coinEv = new List<string>(); var doneKeys = new HashSet<string>(); var combats = new List<(JObject v, JObject c)>();
            int lastCombat = -1, botField = 0, botCrys = 0; string lastPrep = null; JObject result = null;
            var t0 = DateTime.UtcNow;
            while (result == null && DateTime.UtcNow - t0 < TimeSpan.FromMinutes(4))
            {
                var s = await r.Post("/api/match", new JObject { ["a"] = "poll", ["id"] = mid, ["ver"] = ver, ["ln"] = ln, ["en"] = en }, tok);
                Assert.True((bool)s["ok"], s.ToString());
                ver = s["ver"]; ln = s["ln"]; en = s["en"];
                if (s["ev"] is JArray ev) foreach (var e in ev) if ((string)e["t"] == "coin" && e["p"] != null && (int)e["p"] == bot) coinEv.Add((string)e["k"]);
                if (s["result"] is JObject res) { result = res; break; }
                string wait = (string)s["wait"];
                var view = (JObject)s["view"];
                botField = Math.Max(botField, ((JArray)view["players"][bot]["field"]).Count(x => x.Type != JTokenType.Null));
                botCrys = Math.Max(botCrys, ((JArray)view["players"][bot]["crystals"]).Count);
                if (wait == "mull" && !(bool)s["mull"][me]) { await r.Post("/api/match", new JObject { ["a"] = "mull", ["id"] = mid, ["u"] = new JArray() }, tok); continue; }
                if (wait == "prep" && (int)s["p"] == me && lastPrep != view["turn"] + ":" + view["phase"])
                {
                    lastPrep = view["turn"] + ":" + view["phase"];
                    var hand = (JArray)view["players"][me]["hand"];
                    if (hand.Count > 0) await r.Post("/api/match", new JObject { ["a"] = "act", ["id"] = mid, ["fn"] = "actCrystal", ["v"] = new JArray((int)hand.Last["uid"]) }, tok);
                    for (int k = 0; k < 6; k++)
                    {
                        var v = (JObject)(await r.Post("/api/match", new JObject { ["a"] = "poll", ["id"] = mid, ["ver"] = -1 }, tok))["view"]["players"][me];
                        int slot = ((JArray)v["field"]).ToList().FindIndex(x => x.Type == JTokenType.Null);
                        if (slot < 0 || ((JArray)v["hand"]).Count == 0) break;
                        bool placed = false;
                        foreach (var h in (JArray)v["hand"])
                            if ((bool)(await r.Post("/api/match", new JObject { ["a"] = "act", ["id"] = mid, ["fn"] = "actPlace", ["v"] = new JArray((int)h["uid"], slot) }, tok))["ok"]) { placed = true; break; }
                        if (!placed) break;
                    }
                    await r.Post("/api/match", new JObject { ["a"] = "ready", ["id"] = mid }, tok);
                    continue;
                }
                if (wait == "combat" && s["combat"] is JObject cb && !(bool)s["cdone"][me] && (int)cb["turn"] != lastCombat)
                {
                    lastCombat = (int)cb["turn"];
                    combats.Add((view, cb));
                    // 사람 쪽 결정 자리는 모두 넘어가기(기기의 cs-pass와 같다)
                    var done = new List<string>();
                    for (int q = 0; q < 80; q++)
                    {
                        var d = ServerBot.NextCoin(D, view, me, cb, done);
                        if (d == null) break;
                        done.Add(d.k);
                        if (d.p == me) await r.Post("/api/match", new JObject { ["a"] = "coin", ["id"] = mid, ["idx"] = null, ["k"] = d.k }, tok);
                    }
                    await r.Post("/api/match", new JObject { ["a"] = "cdone", ["id"] = mid, ["turn"] = cb["turn"] }, tok);
                }
            }
            Assert.NotNull(result);
            Assert.True(result["winner"] != null, result.ToString());
            Assert.True(botField > 0 && botCrys > 0, "봇이 수를 두었다(전장 " + botField + " · 결정 " + botCrys + ")");
            // 봇이 알린 코인 결정: 같은 열쇠 두 번 없음 · 한 턴 안에서는 교전 번호가 앞으로만
            Assert.Equal(coinEv.Count, coinEv.Distinct().Count());
            foreach (var turn in coinEv.GroupBy(k => k.Split(':')[0]))
            {
                var ns = turn.Select(k => int.Parse(k.Split(':')[1])).ToList();
                for (int i = 1; i < ns.Count; i++) Assert.True(ns[i] >= ns[i - 1], string.Join(",", turn));
            }
            // 받은 전투마다: NextCoin을 되풀이하면 (교전, 쪽) 차례가 앞으로만 · 끝이 있다
            foreach (var (v, c) in combats)
            {
                var done = new List<string>(); int lastN = -1;
                for (int q = 0; q < 200; q++)
                {
                    var d = ServerBot.NextCoin(D, v, bot, c, done);
                    if (d == null) break;
                    Assert.True(d.n >= lastN); lastN = d.n;
                    Assert.DoesNotContain(d.k, done);
                    Assert.True(d.p == 0 || d.p == 1);
                    done.Add(d.k);
                    Assert.True(q < 199);
                }
            }
            // 보상 자리: 판 끝(MatchSrvEnd) 한 번 · 봇도 사람 기기처럼 matchStart를 불렀다
            await Task.Delay(300);
            var meta = (TempMetaRules)r.S.Meta;
            Assert.Equal(1, meta.MatchSrvEnds);
            Assert.True(meta.MatchStarts >= 1);
            Assert.DoesNotContain("Exception", r.Out.ToString());
        }
    }
}
