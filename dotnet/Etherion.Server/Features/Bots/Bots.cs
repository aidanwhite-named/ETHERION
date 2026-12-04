using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Core.Online;
using Etherion.Server.Api;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features.Bots
{
    // server/bots/index.js (2026-12-01) — 온라인 대전 방을 여는 상대.
    //   - 봇은 서버 안쪽 계정이다(db.users의 보통 모험가 모양, 암호 · 이메일 없음 → 아무도 로그인할 수 없다). 어느 이름이 봇인지는 db.bots.ids에만 적는다
    //     (기기에 가는 데이터 · 방 · 판 · 기록 어디에도 봇 표시가 없다).
    //   - 봇은 HTTP를 거치지 않고 방(Rooms.Handle) · 판(Matches.Handle)을 사람이 보내는 것과 같은 요청으로 직접 부른다 — 방 규칙 · 판 규칙 · 보상이 사람과 같다.
    //   - 생각(Core Online.ServerBot)은 봇마다 따로 둔 작업 스레드(우선순위 낮음)가 한다 — 큐(Serial) · 다른 판이 느려지지 않게.
    //     Node는 봇마다 일꾼 프로세스(brain.js)를 띄우고 시간을 넘기면 죽였다. C#은 스레드를 죽일 수 없어, 시간을 넘긴 스레드는 버리고(그 일이 끝나면 스스로 멈춤) 새로 띄운다.
    //   - 덱은 상대의 덱 점수(깃발 점수) 비율에 맞춰(Core AiDeck.AiDeckBuild — 컴퓨터와 대전과 같은 방식) 그 자리에서 꾸며 저장하고, 상대 시즌 등급이 높을수록 조금 세게(RankScale).
    //   - 사람처럼: 방 제목 · 닉네임은 BotNames, 방을 여는 간격 · 수를 두는 시간 · 시작 핸드 고르는 시간은 Pace에서 무작위로.
    //   켜기: config.json "bots": 2 (0~5, true면 2) 또는 `--bots N`. config.json은 1분마다 다시 읽어 봇 수를 바꾼다(--bots를 주면 그 값으로 고정).
    //   관리자 설정(POST /api/admin/bots { count })이 정한 수(db.bots.want)가 있으면 그것이 config보다 먼저. 봇 수를 줄이면 넘친 봇은 지금 판 · 방을 끝낸 뒤 쉰다.
    public sealed class Bots
    {
        // BOTS (index.js 23–30). deep(펼쳐 보기 roll 4 · rollSims 40)은 옮기지 않았다 — Core ServerBot 머리글 · QUIRKS
        public const int Max = 5, Dflt = 2;
        public const int TurnMs = 38000;   // 내 준비 단계를 이 안에 마친다(기기의 턴 시계는 46초)
        public const int BrainMs = 16000;  // 생각 한 번이 이보다 길면 그만 기다리고 가진 수로
        public static readonly double[] RankScale = { 0.97, 1.05 };   // 상대 시즌 등급이 가장 낮을 때 · 가장 높을 때의 덱 세기 배수
        static readonly string[] PlayPaces = { "act", "actSlow", "move", "ready", "cdone", "look", "mull" };

        // PACE (index.js 31–48) — [최소, 최대] ms. 사람처럼 들쭉날쭉. ETHERION_BOT_FAST > 0이면 방을 여는 · 쉬는 시간만 그 배수로(시험용)
        public readonly Dictionary<string, double[]> Pace = new Dictionary<string, double[]>(StringComparer.Ordinal)
        {
            ["start"] = new[] { 8e3, 120e3 },            // 서버를 켠 뒤 봇마다 처음 방을 열기까지
            ["open"] = new[] { 3 * 60e3, 13 * 60e3 },    // 아무도 안 들어오는 방을 열어 두는 시간
            ["rest"] = new[] { 40e3, 6 * 60e3 },         // 판이 끝나거나 방을 닫은 뒤 쉬는 시간
            ["nightRest"] = new[] { 5 * 60e3, 40 * 60e3 }, // 새벽(2~8시)에 쉬는 시간
            ["greet"] = new[] { 1500.0, 6000 },          // 상대가 들어온 뒤 덱을 맞추고 준비하기까지
            ["start2"] = new[] { 1200.0, 4500 },         // 둘 다 준비한 뒤 시작을 누르기까지
            ["foeWait"] = new[] { 100e3, 200e3 },        // 들어온 사람이 준비하지 않으면 이만큼 기다리다 나간다
            ["rematch"] = new[] { 25e3, 75e3 },          // 판이 끝난 뒤 다시 하자는 걸 기다리는 시간
            ["mull"] = new[] { 3500.0, 13000 },          // 시작 핸드 고르기
            ["look"] = new[] { 2200.0, 6500 },           // 내 준비 단계가 오면 판을 보는 시간
            ["act"] = new[] { 700.0, 2600 },             // 수 하나 두는 데
            ["actSlow"] = new[] { 2800.0, 6000 },        // 가끔 오래 고민
            ["move"] = new[] { 350.0, 1100 },            // 자리 옮기기
            ["ready"] = new[] { 500.0, 2400 },           // 다 두고 준비 완료까지
            ["cdone"] = new[] { 300.0, 2500 },           // 전투 재생 끝 알림
        };

        // 꾸밈(시간 · 이름 · 제목 · 덱)의 난수 — 판 결과와 상관없다. 시험이 바꿔 끼운다
        public Func<double> Rnd = () => Random.Shared.NextDouble();
        // 지역 시각의 시(새벽 쉬기)
        public Func<int> Hour = () => DateTime.Now.Hour;

        readonly EtherionServer _s;
        readonly string _fixed;        // --bots 값(없으면 null)
        readonly string _cfgPath;
        readonly CancellationTokenSource _cts = new CancellationTokenSource();
        readonly List<Bot> _bots = new List<Bot>();
        Timer _timer;
        int _want;

        sealed class Bot
        {
            public int Slot;
            public string Id;
            public bool Stop, Running;
            public Brain Brain;
            public int Games;
        }

        public Bots(EtherionServer s, string fixedArg, string cfgPath, Func<string, string> env)
        {
            _s = s; _fixed = fixedArg; _cfgPath = cfgPath;
            double fast = JsValue.Num(env == null ? null : env("ETHERION_BOT_FAST"));
            if (fast > 0) foreach (var k in Pace.Keys.ToList()) if (!PlayPaces.Contains(k)) Pace[k] = Pace[k].Select(v => v * fast).ToArray();
            // db.bots = { ids: [...] } — 지워진 계정은 뺀다 (index.js 63–66)
            var db = _s.Db.Root;
            if (!(db["bots"] is JObject)) db["bots"] = new JObject { ["ids"] = new JArray() };
            var bo = (JObject)db["bots"];
            if (!(bo["ids"] is JArray)) bo["ids"] = new JArray();
            var users = db["users"] as JObject;
            bo["ids"] = new JArray(((JArray)bo["ids"]).Where(id => users != null && id.Type == JTokenType.String && JsValue.Own(users, (string)id) && JsValue.Truthy(users[(string)id])).Select(t => t.DeepClone()));
            _want = _fixed != null ? ClampN(new JValue(_fixed)) : IsInt(bo["want"]) ? ClampN(bo["want"]) : 0;
        }

        JObject Db { get { return _s.Db.Root; } }
        JObject BotsDb { get { return (JObject)Db["bots"]; } }
        JArray Ids { get { return (JArray)BotsDb["ids"]; } }
        JObject Users { get { var u = Db["users"] as JObject; if (u == null) { u = new JObject(); Db["users"] = u; } return u; } }
        GameData D { get { return _s.Data; } }
        long Now { get { return _s.Now; } }

        public bool IsBot(string id) { return Ids.Any(x => x.Type == JTokenType.String && (string)x == id); }
        public int Count { get { return _want; } }
        public bool Fixed { get { return _fixed != null; } }

        static bool IsInt(JToken t)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return false;
            double d = JsValue.Num(t); return !double.IsNaN(d) && !double.IsInfinity(d) && Math.Floor(d) == d;
        }

        // clampN(v): true → 2 · { count } → count · Math.floor(+v || 0)을 0~5로
        public static int ClampN(JToken v)
        {
            if (v != null && v.Type == JTokenType.Boolean && (bool)v) return Dflt;
            if (v is JObject o) v = o["count"];
            else if (v is JArray) v = null;   // 배열의 .count는 undefined
            double d = JsValue.Num(v);
            if (double.IsNaN(d) || d == 0) d = 0;
            d = Math.Floor(d);
            return (int)Math.Max(0, Math.Min(Max, d));
        }

        // ---------- 켜기 · 끄기 ----------
        // index.js 302–304: readCfg() · tick() · 1분마다 readCfg. 서버가 켜질 때(StartAsync) 부른다
        public async Task Start()
        {
            await _s.Serial.Run(() => { ReadCfg(); Tick(); if (_want > 0) _s.Log.Log("봇", "봇 " + _want + "명 켬"); });
            _timer = new Timer(_ => _s.Serial.Post(ReadCfg), null, 60000, 60000);
        }

        public void Stop()
        {
            if (_timer != null) _timer.Dispose();
            _cts.Cancel();
            foreach (var b in _bots) if (b != null) { b.Stop = true; if (b.Brain != null) b.Brain.Down(); }
        }

        // 큐 안: config.json의 bots를 다시 읽는다(--bots · 관리자 설정이 있으면 그것이 먼저)
        internal void ReadCfg()
        {
            if (_fixed != null || IsInt(BotsDb["want"])) return;
            try
            {
                var c = JsJson.Parse(File.ReadAllText(_cfgPath));
                if (c == null || c.Type == JTokenType.Null) return;
                int n = ClampN(c is JObject co ? co["bots"] : null);
                if (n != _want) { _s.Log.Log("봇", "봇 수 " + _want + " → " + n); _want = n; Tick(); }
            }
            catch (Exception) { }
        }

        // 큐 안: 모자란 계정을 만들고 봇마다 삶을 띄운다
        void Tick()
        {
            while (Ids.Count < _want) if (NewAccount() == null) break;
            for (int k = 0; k < _want; k++)
            {
                while (_bots.Count <= k) _bots.Add(null);
                if (_bots[k] == null) _bots[k] = new Bot { Slot = k, Brain = new Brain() };
                _bots[k].Id = k < Ids.Count ? JsValue.Str(Ids[k]) : null;
                Begin(_bots[k]);
            }
        }

        void Begin(Bot B)
        {
            if (B.Running) return;
            B.Running = true;
            Detached(async () =>
            {
                try { await Life(B); }
                catch (OperationCanceledException) { }
                catch (Exception e) { _s.Log.Error("[봇] " + e); }
                finally { B.Running = false; }
                return true;
            });
        }

        // 관리자 설정(POST /api/admin/bots { count? }): count를 주면 그 수로(0 = 끔) 바꾸고 db에 남긴다(재시작해도 그대로). 답 = 지금 수 · 봇마다 상태
        public JObject Admin(JToken body, string who)
        {
            var b = body as JObject ?? new JObject();
            var cnt = b["count"];
            if (cnt != null && cnt.Type != JTokenType.Null && cnt.Type != JTokenType.Undefined)
            {
                if (_fixed != null) return new JObject { ["ok"] = false, ["msg"] = "서버를 --bots로 켜서 수가 고정되어 있습니다." };
                int n = ClampN(cnt);
                if (n != _want) _s.Log.Log("봇", "관리자 " + who + ": 봇 수 " + _want + " → " + n);
                BotsDb["want"] = n; _want = n; _s.Db.MarkDirty(); Tick();
            }
            var arr = new JArray();
            for (int k = 0; k < Ids.Count; k++)
            {
                string id = JsValue.Str(Ids[k]);
                var u = JsValue.Own(Users, id) ? Users[id] as JObject : null;
                var st = u?["stats"] as JObject;
                arr.Add(new JObject
                {
                    ["id"] = Ids[k].DeepClone(), ["on"] = k < _want, ["state"] = State(k),
                    ["w"] = JsValue.Truthy(st?["w"]) ? st["w"].DeepClone() : 0, ["l"] = JsValue.Truthy(st?["l"]) ? st["l"].DeepClone() : 0,
                });
            }
            return new JObject { ["ok"] = true, ["count"] = _want, ["max"] = Max, ["fixed"] = _fixed != null, ["bots"] = arr };
        }

        string State(int k)
        {
            var x = k < _bots.Count ? _bots[k] : null;
            if (x == null || string.IsNullOrEmpty(x.Id)) return "off";
            var r = _s.Rooms.Peek(x.Id);
            return r != null ? (r.Status == "play" ? "play" : r.Members.Count > 1 ? "foe" : "wait") : k < _want ? "rest" : "off";
        }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.Session, "/api/admin/bots", "POST", r => ApiResult.Ok(JsValue.Truthy(r.Sess.U["admin"]) ? Admin(r.Body, JsValue.Str(r.Sess.U["id"])) : new JObject { ["ok"] = false, ["msg"] = "관리자만 할 수 있습니다." }));
        }

        // ---------- 계정 ----------
        // 큐 안 (index.js 77–99)
        string NewAccount()
        {
            var users = Users;
            Func<string, bool> taken = s => users.Properties().Any(p => EmailCrypto.JsLower(p.Name) == EmailCrypto.JsLower(s));
            string id = BotNames.Nickname(taken, Rnd);
            if (id == null) return null;
            var G = D.T.GROUPS.Select(kv => kv.Key).ToList();
            var F = new List<KeyValuePair<string, List<string>>>();   // 진영 → 깃발(처음 나온 차례)
            foreach (var g in G)
            {
                string f = D.T.GROUPS[g].faction;
                int i = F.FindIndex(x => x.Key == f);
                if (i < 0) { F.Add(new KeyValuePair<string, List<string>>(f, new List<string>())); i = F.Count - 1; }
                F[i].Value.Add(g);
            }
            // 처음 고르는 깃발은 진영마다 하나(가입과 같은 규칙), 몇은 나중에 하나 더 산 사람처럼
            var picked = F.Select(x => x.Value[(int)Math.Floor(Rnd() * x.Value.Count)]).ToList();
            var groups = picked.Where(_ => Chance(0.8)).ToList();
            if (groups.Count == 0) groups = new List<string> { G[(int)Math.Floor(Rnd() * G.Count)] };
            if (Chance(0.35)) { var g = G[(int)Math.Floor(Rnd() * G.Count)]; if (!groups.Contains(g)) groups.Add(g); }
            var owned = new JObject(); var collection = new JObject(); var decks = new JObject();
            foreach (var g in groups)
            {
                owned[g] = true;
                foreach (var p in _s.Meta.StarterCollection(g).Properties())
                    collection[p.Name] = Math.Max(collection[p.Name] == null ? 0 : JsValue.Num(collection[p.Name]), JsValue.Num(p.Value));
                decks[g] = _s.Meta.FreshDeck(g);
            }
            var used = new HashSet<string>(users.Properties().Select(p => p.Value is JObject o && o["uid"] != null ? JsValue.Str(o["uid"]) : null).Where(x => x != null), StringComparer.Ordinal);
            string uid;
            do uid = "A" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).Substring(0, 12); while (used.Contains(uid));   // server/auth.js newUid와 같은 모양
            long at = Now;
            var econ = D.Meta.Tables["ECON"] as JObject;
            users[id] = new JObject
            {
                ["id"] = id, ["pw"] = null, ["admin"] = false, ["created"] = at, ["group"] = groups[0], ["owned"] = owned, ["collection"] = collection, ["decks"] = decks,
                ["stats"] = new JObject { ["w"] = 0, ["l"] = 0 }, ["gold"] = econ != null && econ["startGold"] != null ? econ["startGold"].DeepClone() : 0, ["deck50"] = 1,
                ["uid"] = uid, ["agree"] = new JObject { ["terms"] = EtherionServer.LegalTerms, ["privacy"] = EtherionServer.LegalPrivacy, ["age14"] = true, ["at"] = at },
            };
            Ids.Add(id);
            _s.Db.MarkDirty();
            _s.Log.Log("봇", "계정 만듦 " + id, string.Join(" · ", groups));
            return id;
        }

        // ---------- 덱: 상대 점수에 맞춘다 ----------
        double RankScaleOf(JObject u)
        {
            var rank = u?["rank"] as JObject;
            var tiers = (D.Meta.Tables["QUEST"] as JObject)?["tiers"] as JArray;
            if (rank == null || tiers == null) return 1;
            double pts = JsValue.Truthy(rank["pts"]) ? JsValue.Num(rank["pts"]) : 0;
            int t = 0; for (int i = 0; i < tiers.Count; i++) if (pts >= JsValue.Num(tiers[i]["pts"])) t = i;   // quests.js questTierOf
            int top = Math.Max(1, tiers.Count - 1);
            return RankScale[0] + (RankScale[1] - RankScale[0]) * Math.Min(1, (double)t / top);
        }

        // 큐 안 (index.js 108–118): 상대 깃발 점수 / 그 깃발 기본 덱 점수 비율 × 내 깃발 기본 덱 점수 × 등급 배수로 덱을 꾸며 저장
        bool DeckFor(Bot B, string g, MemSnap foe)
        {
            var u = U(B); if (u == null || g == null || !D.STARTER_DECKS.ContainsKey(g)) return false;
            var fu = JsValue.Own(Users, foe.Id) ? Users[foe.Id] as JObject : null;
            double fs0 = foe.Flag != null && D.STARTER_DECKS.ContainsKey(foe.Flag) ? Grades.DeckScore(D, D.STARTER_DECKS[foe.Flag]).total : 0;
            double ratio = fs0 != 0 && foe.Score != 0 ? foe.Score / fs0 : 1;
            double target = JsMath.Round(Grades.DeckScore(D, D.STARTER_DECKS[g]).total * ratio * RankScaleOf(fu));
            var b = AiDeck.AiDeckBuild(D, g, target, Rnd);
            var col = u["collection"] as JObject; if (col == null) { col = new JObject(); u["collection"] = col; }
            var cards = new JObject();
            foreach (var kv in b.cards)
            {
                cards[kv.Key] = kv.Value;
                col[kv.Key] = Math.Max(JsValue.Truthy(col[kv.Key]) ? JsValue.Num(col[kv.Key]) : 0, kv.Value);   // 봇은 그 덱의 카드를 가진 것으로
            }
            var dg = (u["decks"] as JObject)?[g] as JObject;
            string name = Chance(0.5) ? (dg != null && JsValue.Truthy(dg["name"]) ? JsValue.Str(dg["name"]) : "")
                : new[] { "내 덱", "메인", "주력", "실험", "연습용", D.T.GROUPS[g].name }[(int)Math.Floor(Rnd() * 6)];
            var r = _s.Meta.SaveDeck(u, g, cards, name);
            return r != null && JsValue.Truthy(r["ok"]);
        }

        // 시험 고리(큐 안): 봇 botId가 상대(foeId · foeFlag · foeScore)에 맞춰 깃발 g의 덱을 꾸며 저장
        internal bool DeckForTest(string botId, string g, string foeId, string foeFlag, int foeScore)
        {
            return DeckFor(new Bot { Id = botId }, g, new MemSnap { Id = foeId, Flag = foeFlag, Score = foeScore });
        }

        // ---------- 봇 하나 ----------
        JObject U(Bot B) { return B.Id != null && JsValue.Own(Users, B.Id) ? Users[B.Id] as JObject : null; }
        bool Active(Bot B) { return !B.Stop && B.Slot < _want && U(B) != null; }

        double Between(string k) { var p = Pace[k]; return p[0] + (p[1] - p[0]) * Rnd(); }
        bool Chance(double p) { return Rnd() < p; }
        Task Sleep(double ms) { return Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, ms)), _cts.Token); }
        void Later(double ms, Func<Task> f)
        {
            Detached(async () => { try { await Sleep(ms); await f(); } catch (OperationCanceledException) { } catch (Exception e) { _s.Log.Error(e); } return true; });
        }

        // 큐(Serial)에서 f — 부르는 곳의 실행 문맥을 넘기지 않는다(Matches.Q와 같은 까닭)
        Task<T> Q<T>(Func<T> f)
        {
            if (ExecutionContext.IsFlowSuppressed()) return Task.Run(() => _s.Serial.Run(f));
            using (ExecutionContext.SuppressFlow()) return Task.Run(() => _s.Serial.Run(f));
        }
        static Task<T> Detached<T>(Func<Task<T>> f)
        {
            if (ExecutionContext.IsFlowSuppressed()) return Task.Run(f);
            using (ExecutionContext.SuppressFlow()) return Task.Run(f);
        }

        static JObject NotOk() { return new JObject { ["ok"] = false }; }

        // room(a, x): ROOMS.handle(봇, { a, …x }) — 기다리는 답(poll · start)은 큐 밖에서 기다린다
        async Task<JObject> Room(Bot B, string a, JObject x = null)
        {
            try
            {
                var res = await Q(() =>
                {
                    var b = new JObject { ["a"] = a };
                    if (x != null) foreach (var p in x.Properties()) b[p.Name] = p.Value.DeepClone();
                    return _s.Rooms.Handle(U(B), b, CancellationToken.None);
                });
                while (res.Later != null) res = await res.Later();
                return res.Body as JObject ?? NotOk();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { _s.Log.Error(e); return NotOk(); }
        }

        // send(a, x): MATCHES.handle(봇, { a, id, …x })
        async Task<JObject> Send(Bot B, string mid, string a, JObject x = null)
        {
            var res = await Q(() =>
            {
                var b = new JObject { ["a"] = a, ["id"] = mid };
                if (x != null) foreach (var p in x.Properties()) b[p.Name] = p.Value.DeepClone();
                return _s.Matches.Handle(U(B), b, CancellationToken.None);
            });
            while (res.Later != null) res = await res.Later();
            return res.Body as JObject;
        }

        sealed class MemSnap { public string Id, Flag; public bool Ready; public int Score; }
        sealed class RoomSnap { public string Host, Status; public List<MemSnap> Members; }

        // ROOMS.peek(봇): 봇이 든 방(읽기만) — 큐 안에서 떠 둔다
        Task<RoomSnap> Peek(Bot B)
        {
            return Q(() =>
            {
                var r = B.Id == null ? null : _s.Rooms.Peek(B.Id);
                if (r == null) return null;
                return new RoomSnap { Host = r.Host, Status = r.Status, Members = r.Members.Select(m => new MemSnap { Id = m.Id, Flag = m.Flag, Ready = m.Ready, Score = m.Score }).ToList() };
            });
        }

        async Task Life(Bot B)
        {
            await Sleep(Between("start"));
            while (!B.Stop)
            {
                if (!await Q(() => Active(B))) { await Sleep(20e3); continue; }
                try { await Host(B); }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { _s.Log.Error("[봇] " + e); await Room(B, "leave"); }
                int h = Hour();
                await Sleep(Between(h >= 2 && h < 8 ? "nightRest" : "rest"));
            }
        }

        // 방 하나: 열고 → 기다리고 → 들어온 사람과 둔다 → 다시 하거나 닫는다 (index.js 172–223)
        async Task Host(Bot B)
        {
            var flags = await Q(() =>
            {
                var u = U(B); if (u == null) return null;
                var owned = u["owned"] as JObject;
                return owned == null ? new List<string>() : owned.Properties().Select(p => p.Name).Where(g => _s.Meta.DeckPlayable(u, g)).ToList();
            });
            if (flags == null || flags.Count == 0) return;
            string g0 = flags[(int)Math.Floor(Rnd() * flags.Count)];
            var r = await Room(B, "create", new JObject { ["title"] = BotNames.RoomTitle(D.T.GROUPS[g0].name, Rnd), ["pw"] = "", ["showFlag"] = Chance(0.85), ["flag"] = g0 });
            if (!JsValue.Truthy(r["ok"])) { _s.Log.Log("봇", B.Id, "방을 열지 못함", r["msg"] == null ? "undefined" : JsValue.Str(r["msg"])); return; }
            double until = Now + Between("open"), foeLimit = 0, readyAt = 0, after = 0;
            string foeId = null; int played = 0;
            while (await Q(() => Active(B)))
            {
                await Sleep(1500 + Rnd() * 1500);
                await Room(B, "ping");
                var R0 = await Peek(B); if (R0 == null) return;
                var me = R0.Members.Find(m => m.Id == B.Id); var foe = R0.Members.Find(m => m.Id != B.Id);
                if (me == null) return;
                if (R0.Host != B.Id && foe == null) { await Room(B, "leave"); return; }
                if (foe == null)
                {
                    if (foeId != null) { foeId = null; if (played > 0) { await Room(B, "leave"); return; } until = Math.Max(until, Now + 60e3); }
                    if (Now > until) { await Room(B, "leave"); return; }
                    continue;
                }
                if (foe.Id != foeId)   // 새 사람
                {
                    foeId = foe.Id; double foeAt = Now; foeLimit = foeAt + Between("foeWait"); readyAt = foeAt + Between("greet"); after = 0; played = 0;
                    if (Chance(0.22)) Later(800 + Rnd() * 3000, async () => { if (await Peek(B) != null) await Room(B, "chat", new JObject { ["text"] = BotNames.Say("hello", Rnd) }); });
                    if (me.Ready) await Room(B, "ready", new JObject { ["v"] = false });
                }
                if (R0.Status != "wait") continue;
                if (!me.Ready && Now >= readyAt)
                {
                    var foe0 = foe;
                    if (!await Q(() => DeckFor(B, me.Flag, foe0))) { await Room(B, "leave"); return; }
                    await Room(B, "flag", new JObject { ["flag"] = me.Flag });
                    await Room(B, "ready", new JObject { ["v"] = true });
                    continue;
                }
                if (after == 0 && !foe.Ready && Now > foeLimit) { await Room(B, "leave"); return; }
                if (after != 0 && !foe.Ready && Now > after)
                {
                    if (Chance(0.3)) await Room(B, "chat", new JObject { ["text"] = BotNames.Say("bye", Rnd) });
                    await Sleep(600 + Rnd() * 1500); await Room(B, "leave"); return;
                }
                if (me.Ready && foe.Ready && R0.Host == B.Id)
                {
                    await Sleep(Between("start2"));
                    var R1 = await Peek(B); if (R1 == null || R1.Status != "wait" || R1.Members.Count < 2 || R1.Members.Any(m => !m.Ready)) continue;
                    var s = await Room(B, "start");
                    var mid = s["room"] is JObject sr ? sr["match"] : null;
                    if (!JsValue.Truthy(s["ok"]) || !JsValue.Truthy(mid)) { _s.Log.Log("봇", B.Id, "시작 못함", s["msg"] == null ? "undefined" : JsValue.Str(s["msg"])); continue; }
                    await Play(B, JsValue.Str(mid), me.Flag);
                    played++; B.Games++;
                    await Room(B, "back");
                    if (Chance(0.35)) Later(1000 + Rnd() * 2500, async () => { if (await Peek(B) != null) await Room(B, "chat", new JObject { ["text"] = BotNames.Say("gg", Rnd) }); });
                    if (played >= 2 + (int)Math.Floor(Rnd() * 3) || !await Q(() => Active(B))) { await Sleep(2000 + Rnd() * 5000); await Room(B, "leave"); return; }
                    after = Now + Between("rematch"); readyAt = Now + Between("greet") + 4000;
                }
            }
            await Room(B, "leave");
        }

        // 판 하나 (index.js 226–288)
        async Task Play(Bot B, string mid, string g)
        {
            var init = await Q(() =>
            {
                var u = U(B); var M = _s.Matches.Get(mid); if (u == null || M == null) return null;
                int me0 = Array.IndexOf(M.Uids, B.Id); if (me0 < 0) return null;
                try { _s.Meta.MatchStart(u, new JObject { ["mode"] = "online", ["group"] = g }); } catch (Exception e) { _s.Log.Error(e); }   // 사람 기기가 판을 시작할 때 하는 일과 같다(보상 · 전적이 맞물리게)
                var deck0 = new Dictionary<string, int>(StringComparer.Ordinal);
                if (_s.Meta.Deck(u, g)?["cards"] is JObject cs) foreach (var p in JsJson.KeyOrder(cs)) { double n = JsValue.Num(p.Value); if (n > 0) deck0[p.Name] = (int)n; }
                return Tuple.Create(me0, deck0);
            });
            if (init == null) return;
            int me = init.Item1; var deck = init.Item2;
            JToken ver = 0, ln = 1000000000, en = 0;
            bool mullDone = false; long cturn = -1; string pturn = null;
            Func<string, JObject, Task<JObject>> send = (a, x) => Send(B, mid, a, x);
            for (int guard = 0; guard < 5000; guard++)
            {
                await Room(B, "ping");
                var r = await send("poll", new JObject { ["ver"] = ver, ["ln"] = ln, ["en"] = en });
                if (r == null || !JsValue.Truthy(r["ok"])) return;
                ver = r["ver"]; en = r["en"]; ln = r["ln"];
                string wait = r["wait"] == null ? null : JsValue.Str(r["wait"]);
                if (wait == "over" || JsValue.Truthy(r["result"])) return;
                var view = r["view"] as JObject;
                if (wait == "mull" && !JsValue.Truthy((r["mull"] as JArray)?[me]) && !mullDone)
                {
                    mullDone = true;
                    long t = Now; var v0 = view;
                    var b = await B.Brain.Call(() => ServerBot.Mull(D, v0, me), 8000, _cts.Token);
                    await Sleep(Between("mull") - (Now - t));
                    var u = new JArray(); if (b.Ok) foreach (var x in b.Value) u.Add(x);
                    await send("mull", new JObject { ["u"] = u });
                    continue;
                }
                if (wait == "prep" && r["p"] != null && r["p"].Type == JTokenType.Integer && (int)r["p"] == me && view != null)
                {
                    string key = JsValue.Str(view["turn"]) + ":" + JsValue.Str(view["phase"]);
                    if (key == pturn) { await Sleep(500); continue; }   // 같은 단계를 두 번 두지 않는다(준비 완료가 막 들어간 때)
                    pturn = key;
                    await Prep(B, r, me, deck, send);
                    continue;
                }
                var combat = r["combat"] as JObject;
                if (wait == "combat" && combat != null && !JsValue.Truthy((r["cdone"] as JArray)?[me]) && cturn != (long)JsValue.Num(combat["turn"]))
                {
                    cturn = (long)JsValue.Num(combat["turn"]);
                    // 코인 다시 던지기: 상대 기기가 기다리는 자리마다 하나씩(던지기 · 넘어가기) — 안 알리면 상대 화면의 전투가 멈춘다.
                    // 서버는 교전 차례대로만 받으므로, 앞선 교전에 상대가 정할 자리가 있으면 그 결정(소식 ev)이 올 때까지 기다린다
                    var cr = r; var done = new List<string>();
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    if (r["ev"] is JArray ev0) foreach (var e in ev0) if (e is JObject eo && JsValue.Str(eo["t"]) == "coin") seen.Add(JsValue.Str(eo["k"]));
                    for (int q = 0; q < 80; q++)
                    {
                        var crv = cr["view"] as JObject; var crc = cr["combat"] as JObject; var dn = done.ToArray();
                        var dr = await B.Brain.Call(() => ServerBot.NextCoin(D, crv, me, crc, dn), 8000, _cts.Token);
                        CoinDump(crv, me, crc, dn, dr.Ok ? dr.Value : null);
                        if (!dr.Ok || dr.Value == null || string.IsNullOrEmpty(dr.Value.k)) break;
                        var d = dr.Value;
                        done.Add(d.k);
                        if (d.p != me)
                        {
                            long untilW = Now + 40000;
                            while (!seen.Contains(d.k) && Now < untilW)
                            {
                                var w = await send("poll", new JObject { ["ver"] = ver, ["ln"] = ln, ["en"] = en });
                                if (w == null || !JsValue.Truthy(w["ok"]) || JsValue.Truthy(w["result"])) return;
                                ver = w["ver"]; en = w["en"]; ln = w["ln"];
                                if (w["ev"] is JArray ev) foreach (var e in ev) if (e is JObject eo && JsValue.Str(eo["t"]) == "coin") seen.Add(JsValue.Str(eo["k"]));
                                if (JsValue.Truthy(w["combat"]) && JsValue.Truthy(w["view"])) cr = w;
                                if (JsValue.Str(w["wait"]) != "combat") break;
                            }
                            if (JsValue.Truthy(cr["wait"]) && JsValue.Str(cr["wait"]) != "combat") break;
                            continue;
                        }
                        await Sleep(d.idx == null ? 150 + Rnd() * 400 : 400 + Rnd() * 900);
                        var o = await send("coin", d.idx == null ? new JObject { ["idx"] = null, ["k"] = d.k } : new JObject { ["n"] = d.n, ["uid"] = d.uid, ["idx"] = d.idx.Value, ["k"] = d.k });
                        if (o != null && o["ok"] != null && o["ok"].Type == JTokenType.Boolean && !(bool)o["ok"] && JsValue.Truthy(o["bad"]) && d.idx != null)
                            await send("coin", new JObject { ["idx"] = null, ["k"] = d.k });   // 받지 않은 던지기 → 넘어가기로 알린다
                        if (o != null && JsValue.Truthy(o["combat"]) && JsValue.Truthy(o["view"])) cr = o;
                    }
                    await Sleep(Between("cdone"));
                    await send("cdone", new JObject { ["turn"] = combat["turn"].DeepClone() });
                    continue;
                }
            }
        }

        // 시험용: ETHERION_BOT_COIN_DUMP=파일 이면 NextCoin의 입력 · 답을 한 줄씩 적는다(tools/csharp_server/coin_parity.js가 JS botCoin과 견줌)
        static readonly string CoinDumpFile = Environment.GetEnvironmentVariable("ETHERION_BOT_COIN_DUMP");
        static readonly object CoinDumpLock = new object();
        static void CoinDump(JObject view, int me, JObject combat, string[] done, ServerBot.Coin d)
        {
            if (string.IsNullOrEmpty(CoinDumpFile)) return;
            var o = new JObject { ["view"] = view, ["me"] = me, ["combat"] = combat, ["done"] = new JArray(done),
                ["out"] = d == null ? (JToken)JValue.CreateNull() : new JObject { ["k"] = d.k, ["p"] = d.p, ["n"] = d.n, ["uid"] = d.uid, ["idx"] = d.idx == null ? (JToken)JValue.CreateNull() : d.idx.Value } };
            lock (CoinDumpLock) File.AppendAllText(CoinDumpFile, o.ToString(Newtonsoft.Json.Formatting.None) + "\n");
        }

        // 내 준비 단계 (index.js 289–317): 생각 → 수를 그때 칸으로 바꿔 하나씩 → 전장 순서 맞추기 → 준비 완료
        async Task Prep(Bot B, JObject r, int me, Dictionary<string, int> deck, Func<string, JObject, Task<JObject>> send)
        {
            long t0 = Now, deadline = t0 + TurnMs;
            var view = (JObject)r["view"];
            var rv = view;
            var look = Sleep(Between("look"));
            Func<JObject, Task<bool>> act = async x =>
            {
                var o = await send("act", new JObject { ["fn"] = x["fn"], ["v"] = x["v"] });
                if (o != null && o["view"] is JObject ov) view = ov;
                return o != null && JsValue.Truthy(o["ok"]);
            };
            for (int round = 0; round < 5 && Now < deadline - 4000; round++)
            {
                int left = (int)Math.Max(3000, Math.Min(BrainMs, deadline - Now - 6000));
                long seed = (long)Math.Floor(Rnd() * 4294967296.0);
                var v0 = view;
                var b = await B.Brain.Call(() => ServerBot.Prep(D, v0, me, deck, seed), left, _cts.Token);
                if (round == 0) await look;
                if (!b.Ok) { if (b.Error != null) _s.Log.Log("봇", B.Id, "생각 실패", b.Error.Split('\n')[0]); break; }
                foreach (var a in b.Value.acts)
                {
                    if (Now > deadline) break;
                    var x = BotPlan.ResolveAct(view, me, a); if (x == null) continue;
                    await Sleep(Between(Chance(0.12) ? "actSlow" : "act"));
                    if (!await act(x)) continue;
                    if (!JToken.DeepEquals(view["phase"], rv["phase"]) || !JToken.DeepEquals(view["turn"], rv["turn"])) return;   // 내 단계가 끝났다(생명이 다함 등)
                }
                if (b.Value.stop) continue;
                for (int k = 0; k < 8 && Now < deadline; k++)
                {
                    var mv = BotPlan.NextMove(view, me, b.Value.order); if (mv == null) break;
                    await Sleep(Between("move"));
                    if (!await act(mv)) break;
                }
                break;
            }
            await Sleep(Math.Min(Between("ready"), Math.Max(0, deadline + 4000 - Now)));
            await send("ready", null);
        }

        // ---------- 생각하는 작업 스레드 (봇마다 하나, 3분 쓰지 않으면 내린다) ----------
        public sealed class BrainOut<T> { public bool Ok; public T Value; public string Error; }

        sealed class Brain
        {
            sealed class Worker
            {
                public readonly BlockingCollection<Action> Jobs = new BlockingCollection<Action>();
                public Worker()
                {
                    var t = new Thread(() => { foreach (var job in Jobs.GetConsumingEnumerable()) job(); })
                    { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "etherion-bot-brain" };   // 사람의 판보다 뒤로
                    t.Start();
                }
                public void Down() { Jobs.CompleteAdding(); }
            }

            readonly object _lock = new object();
            Worker _w;
            Timer _idle;

            public async Task<BrainOut<T>> Call<T>(Func<T> f, int ms, CancellationToken stop)
            {
                Worker w;
                lock (_lock)
                {
                    if (_w == null) _w = new Worker();
                    w = _w;
                    if (_idle != null) { _idle.Dispose(); _idle = null; }
                }
                var tcs = new TaskCompletionSource<BrainOut<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    w.Jobs.Add(() =>
                    {
                        try { tcs.TrySetResult(new BrainOut<T> { Ok = true, Value = f() }); }
                        catch (Exception e) { tcs.TrySetResult(new BrainOut<T> { Error = (e.ToString().Length > 400 ? e.ToString().Substring(0, 400) : e.ToString()) }); }
                    });
                }
                catch (InvalidOperationException) { return new BrainOut<T> { Error = "일꾼이 멈췄습니다" }; }
                var done = await Task.WhenAny(tcs.Task, Task.Delay(ms, stop)).ConfigureAwait(false);
                if (done != tcs.Task)
                {
                    lock (_lock) { if (_w == w) { w.Down(); _w = null; } }   // 시간을 넘긴 스레드는 버린다(지금 일이 끝나면 멈춘다)
                    stop.ThrowIfCancellationRequested();
                    return new BrainOut<T> { Error = "시간 넘김" };
                }
                lock (_lock)
                {
                    if (_idle != null) _idle.Dispose();
                    _idle = new Timer(_ => Down(), null, 180000, Timeout.Infinite);
                }
                return tcs.Task.Result;
            }

            public void Down()
            {
                lock (_lock)
                {
                    if (_idle != null) { _idle.Dispose(); _idle = null; }
                    if (_w != null) { _w.Down(); _w = null; }
                }
            }
        }
    }
}
