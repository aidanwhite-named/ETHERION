using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Canonical;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Core.Online;
using Etherion.Core.State;
using Etherion.Server.Api;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/match.js 그대로 — 서버가 갖는 온라인 판. 판의 열쇠 · 두 덱 · 둔 수의 기록은 서버만 갖고, 수가 들어올 때마다
    //   Core ServerMatch(server/matchwork.js 옮김)로 처음부터 다시 둬 판정한다. 메모리에만(서버를 다시 켜면 판은 사라진다).
    //   POST /api/match { a: poll · mull · act · ready · coin · cdone · emote · quit, id, … } — 로그인 뒤, api 한도 밖(matchAct 한도)
    //   다시 두기는 큐(Serial) 밖 작업 스레드에서 — 판 하나 안에서는 앞선 다시 두기가 끝난 뒤(Chain), 판끼리는 나란히(S4).
    //   Node의 일꾼 프로세스(fork · 20초 시간 넘김 · 다시 띄움)는 없다 — 같은 프로세스 안에서 부른다.
    public sealed class Matches : IMatchHost
    {
        // MATCH (match.js 23–32)
        public const int Max = 300, HoldMs = 20000, GoneMs = 90000, MullMs = 40000, CdoneMs = 600000, OverMs = 600000, LogMax = 4000, EvKeep = 200;
        static readonly HashSet<string> Acts = new HashSet<string>(StringComparer.Ordinal) { "actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actMove", "actShuffle", "order" };
        static readonly Regex CoinKey = new Regex(@"^[0-9]{1,4}:[0-9]{1,5}:[ad]\z", RegexOptions.CultureInvariant);

        // 판 하나 (match.js 103–104의 m)
        public sealed class M
        {
            public string Id, KeyHex;
            public byte[] Key;
            public string[] Uids = new string[2];
            public JObject[] Decks = new JObject[2];
            public SideCfg[] Sides = new SideCfg[2];
            public JObject Info;
            public List<ServerMove> Log = new List<ServerMove>();
            public ServerMatch St;
            public string Wait;
            public int? P;
            public long Ver;
            public WaitList Waiters = new WaitList();
            public List<JObject> Ev = new List<JObject>();
            public long EvN;
            public List<int>[] Mull = new List<int>[2];
            public bool[] Cdone = new bool[2];
            public int Cturn;
            public long CAt;
            public long[] Seen = new long[2], First = new long[2];
            public long At, EndAt;
            public JObject Result;
            public bool MullBusy;
            public Task Chain = Task.CompletedTask;
            // 지금 판(St)의 JSON — 판이 바뀔 때만 새로 만든다
            internal JToken[] ViewsJ;
            internal JToken[] CombatStartViewsJ;   // S17: 이 전투가 시작될 때의 판(사람에게 상대 쪽은 이것으로 보인다)
            internal JArray LogJ;
            internal JObject CombatJ;
        }

        // replay(m, tryIdx)의 답: { over } · { bad, error } · r(판)
        sealed class Rr { public bool Over, Bad; public string Error; public ServerMatch R; public JObject Out; }

        readonly EtherionServer _s;
        readonly OrderedMap<string, M> _matches = new OrderedMap<string, M>();   // id → 판
        readonly Dictionary<string, string> _where = new Dictionary<string, string>(StringComparer.Ordinal);   // uid → 판 id (한 사람은 한 판에만)

        public Matches(EtherionServer s) { _s = s; }

        // 판 열쇠(match.js 101 randomBytes(32)) — 시험이 정답 판의 열쇠로 바꿔 끼운다
        public Func<byte[]> NewKey = () => RandomNumberGenerator.GetBytes(32);

        long Now { get { return _s.Now; } }
        public int Count { get { return _matches.Count; } }
        public string Of(string uid) { string id; return _where.TryGetValue(uid ?? "", out id) ? id : null; }
        public M Get(string id) { M m; return _matches.TryGetValue(id ?? "", out m) ? m : null; }

        static JObject Fail(string msg, string flag = null)
        {
            var o = new JObject { ["ok"] = false, ["msg"] = msg };
            if (flag != null) o[flag] = true;
            return o;
        }

        // 큐(Serial)에서 f — 부르는 곳의 실행 문맥(큐 안이라는 표시)을 넘기지 않는다(넘기면 큐를 잡지 않고 돈다)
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

        // ---------- 판 ----------
        void Bump(M m) { m.Ver++; m.Waiters.WakeAll(); }

        void Event(M m, JObject e)
        {
            var o = new JObject { ["n"] = ++m.EvN };
            foreach (var p in e.Properties()) o[p.Name] = p.Value;
            m.Ev.Add(o);
            if (m.Ev.Count > EvKeep) m.Ev.RemoveRange(0, m.Ev.Count - EvKeep);
        }

        // 기록대로 다시 둔다. tryIdx = 방금 넣어 본 수(틀리면 뺀다). 판마다 차례로 (match.js 70–84)
        // then: 다시 둔 결과를 넣은 바로 그 큐 차례 안에서 부른다(소식 · 깨우기). Node는 replay가 풀린 뒤 같은 틱(마이크로태스크)에서
        //   event · bump를 하므로 그사이 다른 요청이 끼지 못한다 — 큐 차례를 나누면 그사이 다른 요청이 "판은 새것 · ver · 소식은 옛것"을 본다.
        //   (tools/bots/e2e.js 가끔 실패를 쫓다 맞춘 것 — 그 실패는 이것으로 없어지지 않았다: docs/SERVER_CS.md "알려진 문제")
        Task<Rr> Replay(M m, int? tryIdx, Func<Rr, JObject> then = null)
        {
            var prev = m.Chain;
            var t = Detached(async () =>
            {
                await prev.ConfigureAwait(false);
                var job = await Q(() => m.Result != null ? null : new List<ServerMove>(m.Log)).ConfigureAwait(false);
                if (job == null) return await Q(() => { var ov = new Rr { Over = true }; if (then != null) ov.Out = then(ov); return ov; }).ConfigureAwait(false);
                ServerMatch r;
                try { r = ServerMatch.Replay(_s.Data, m.Key, m.Sides[0], m.Sides[1], job, tryIdx); }
                catch (Exception e) { r = null; job = null; _s.Log.Error(e); }
                return await Q(() => { var rr = Apply(m, r, tryIdx); if (then != null) rr.Out = then(rr); return rr; }).ConfigureAwait(false);
            });
            m.Chain = t.ContinueWith(_ => { }, TaskScheduler.Default);
            return t;
        }

        Rr Apply(M m, ServerMatch r, int? tryIdx)
        {
            if (r == null || r.Error != null)
            {
                string err = r == null ? "일꾼이 멈췄습니다" : r.Error;
                _s.Log.Log("판", "다시 두지 못함", err);
                if (tryIdx != null && tryIdx.Value < m.Log.Count) m.Log.RemoveAt(tryIdx.Value);
                return new Rr { Bad = true, Error = err };
            }
            if (r.Bad != null) { if (tryIdx != null && tryIdx.Value < m.Log.Count) m.Log.RemoveAt(tryIdx.Value); return new Rr { Bad = true }; }
            m.St = r; m.Wait = r.Wait; m.P = r.P;
            m.ViewsJ = new JToken[] { JsJson.Parse(Canon.Write(r.ViewFor(0))), JsJson.Parse(Canon.Write(r.ViewFor(1))) };
            var lj = new JArray(); foreach (var (text, cls) in r.Log) lj.Add(new JObject { ["text"] = text, ["cls"] = cls }); m.LogJ = lj;
            m.CombatJ = null;
            if (r.Wait == "combat")
            {
                var c = (JObject)JsJson.Parse(Canon.Write(r.Combat));
                m.CombatJ = new JObject { ["seed"] = c["seed"], ["start"] = c["start"], ["over"] = c["over"], ["turn"] = c["turn"], ["attacker"] = c["attacker"], ["rules"] = c["rules"] };
                if (m.Cturn != r.Combat.turn) { m.Cturn = r.Combat.turn; m.Cdone = new bool[2]; m.CAt = Now; m.CombatStartViewsJ = m.ViewsJ; }
            }
            else m.Cdone = new bool[2];
            if (r.Wait == "over") Finish(m, ResultOf(r.Result), null);
            return new Rr { R = r };
        }

        static JObject ResultOf(MatchResult r)
        {
            return new JObject
            {
                ["winner"] = r.winner == null ? JValue.CreateNull() : new JValue(r.winner.Value), ["reason"] = JsValue.S(r.reason), ["turn"] = r.turn,
                ["broken"] = new JArray(r.broken.Select(x => (object)x)), ["kills"] = new JArray(r.kills.Select(x => (object)x))
            };
        }

        int Turn0(M m) { return m.St != null ? m.St.ViewFor(0).turn : 0; }

        static JObject Ended(int winner, string reason, int turn)
        {
            return new JObject { ["winner"] = winner, ["reason"] = reason, ["turn"] = turn, ["broken"] = new JArray(), ["kills"] = new JArray(0, 0) };
        }

        // match.js 85–92 finish
        void Finish(M m, JObject result, string how)
        {
            if (m.Result != null) return;
            var res = new JObject { ["how"] = how ?? "play" };
            foreach (var p in result.Properties()) res[p.Name] = p.Value;
            m.Result = res; m.Wait = "over"; m.P = null; m.EndAt = Now;
            foreach (var u in m.Uids) { string id; if (_where.TryGetValue(u, out id) && id == m.Id) _where.Remove(u); }
            var w = result["winner"];
            string wn = w != null && w.Type == JTokenType.Integer && (int)w >= 0 && (int)w < 2 ? m.Uids[(int)w] : "?";
            _s.Log.Log("판", "끝 " + m.Uids[0] + " vs " + m.Uids[1], wn + " 승 · " + JsJson.Stringify(result["turn"]) + "턴" + (how != null ? " (" + how + ")" : ""));
            try { OnEnd(m, m.Result); } catch (Exception e) { _s.Log.Error(e); }
            Bump(m);
        }

        // server.js 533–538 onEnd: Store.matchSrvEnd(두 사람, { winner, turns, broken, kills, decks, id }) · markDirty
        void OnEnd(M m, JObject res)
        {
            var users = _s.Db.Root["users"] as JObject;
            Func<string, JObject> user = id => users != null && JsValue.Own(users, id) ? users[id] as JObject : null;
            var info = new JObject
            {
                ["winner"] = res["winner"], ["turns"] = res["turn"],
                ["broken"] = JsValue.Truthy(res["broken"]) ? res["broken"] : new JArray(), ["kills"] = JsValue.Truthy(res["kills"]) ? res["kills"] : new JArray(0, 0),
                ["decks"] = new JArray(m.Decks.Select(d => d["cards"])), ["id"] = m.Id
            };
            try { _s.Meta.MatchSrvEnd(user(m.Uids[0]), user(m.Uids[1]), info); }
            catch (Exception e) { _s.Log.Error(e); }
            _s.Db.MarkDirty();
        }

        // 덱 { name, group, cards } → matchwork.js 112 side(d): { name: String(d.name), group, cards, isAI: false }
        static SideCfg SideOf(JObject d)
        {
            var cards = new OrderedMap<string, int>();
            if (d["cards"] is JObject cj) foreach (var p in JsJson.KeyOrder(cj)) cards[p.Name] = (int)JsValue.NumOr0(p.Value);
            var name = d["name"];
            return new SideCfg { name = name == null ? "undefined" : JsValue.Str(name), group = d["group"] == null || d["group"].Type == JTokenType.Null ? null : JsValue.Str(d["group"]), cards = cards, isAI = false };
        }

        // 판 만들기: 두 사람 · 두 덱 → { id } 또는 { msg } (match.js 94–110). 큐 안에서 부른다
        public Task<JObject> Create(JObject a, JObject c, JObject info)
        {
            if (_matches.Count >= Max) return Task.FromResult(new JObject { ["msg"] = "서버가 붐빕니다. 잠시 뒤에 다시 해 주세요." });
            foreach (var x in new[] { a, c })
            {
                string uid = JsValue.Str(x["uid"]);
                var old = Get(Of(uid));
                if (old != null && old.Result == null) Finish(old, Ended(1 - Array.IndexOf(old.Uids, uid), uid + "이(가) 경기를 떠났습니다.", Turn0(old)), "left");
            }
            var key = NewKey();
            var m = new M
            {
                Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)), Key = key, KeyHex = Convert.ToHexStringLower(key),
                Uids = new[] { JsValue.Str(a["uid"]), JsValue.Str(c["uid"]) }, Decks = new[] { (JObject)a["deck"], (JObject)c["deck"] }, Info = info ?? new JObject(),
                Seen = new[] { Now, Now }, At = Now
            };
            m.Sides = new[] { SideOf(m.Decks[0]), SideOf(m.Decks[1]) };
            _matches[m.Id] = m; _where[m.Uids[0]] = m.Id; _where[m.Uids[1]] = m.Id;
            var t = Replay(m, null);
            return t.ContinueWith(tt => Q(() =>
            {
                var r = tt.IsFaulted ? null : tt.Result;
                if (r == null || r.Bad || m.St == null)
                {
                    _matches.Remove(m.Id);
                    foreach (var u in m.Uids) _where.Remove(u);
                    return new JObject { ["msg"] = NoMatchHost.MsgFail };
                }
                _s.Log.Log("판", "시작 " + m.Uids[0] + " vs " + m.Uids[1]);
                Bump(m);
                return new JObject { ["id"] = m.Id };
            }), TaskScheduler.Default).Unwrap();
        }

        // ---------- 판 소식 ----------
        static JToken Prop(JToken b, string k) { return b is JObject o ? o[k] : null; }

        static int Floor0(JToken t)
        {
            double d = Math.Floor(JsValue.NumOr0(t));
            if (double.IsNaN(d) || d < 0) return 0;
            return d > int.MaxValue ? int.MaxValue : (int)d;
        }

        // 사람 기기에게 주는 전투의 over에는 그 사람이 다시 던진 것만 둔다 (Node match.js와 다른 점 — 서버 계획 S17). 판(view)의 상대 쪽도 전투 시작 때 그대로(News).
        //   기기(js/online.js)는 전투 그림을 그리기 시작하기 전까지 받은 combat을 시작 그림으로 쓴다. 상대의 다시 던지기 결과가 over에 이미 들어 있으면
        //   그 교전의 코인은 처음부터 앞면이라 기기는 상대의 결정을 묻지 않고, 소식(ev)으로 온 그 결정은 줄에 남아 다음 전투에서 "판이 어긋남"이 된다
        //   (빠르게 정하는 봇과 '전투' 배너를 띄우는 기기 사이의 경합 — Node 서버에서도 난다). 상대의 결정은 ev로 오므로 기기는 그것만으로 같은 전투를 그린다.
        //   봇은 전투를 다시 굴려 다음 자리를 찾으므로(ServerBot.NextCoin) 모두 받는다.
        JToken CombatFor(M m, int i)
        {
            if (!(m.CombatJ["over"] is JObject over) || over.Count == 0) return m.CombatJ;
            if (_s.Bots != null && _s.Bots.IsBot(m.Uids[i])) return m.CombatJ;
            var mine = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in m.Log)
                if (e.t == "coin" && e.p == i && e.turn == m.Cturn && e.n != null && e.uid != null && e.idx != null) mine.Add(e.n + ":" + e.uid + ":" + e.idx);
            var keep = new JObject();
            foreach (var pr in over.Properties()) if (mine.Contains(pr.Name)) keep[pr.Name] = pr.Value;
            if (keep.Count == over.Count) return m.CombatJ;
            var c = (JObject)m.CombatJ.DeepClone(); c["over"] = keep; return c;
        }

        // match.js 112–119 news
        public JObject News(M m, int i, JToken b)
        {
            int ln = Floor0(Prop(b, "ln"));
            double en = Math.Max(0, Math.Floor(JsValue.NumOr0(Prop(b, "en"))));
            var log = new JArray(); for (int k = ln; k < m.LogJ.Count; k++) log.Add(m.LogJ[k]);
            var ev = new JArray(); foreach (var e in m.Ev) if ((long)e["n"] > en) ev.Add(e);
            var o = new JObject
            {
                ["ok"] = true, ["id"] = m.Id, ["ver"] = m.Ver, ["you"] = i, ["wait"] = JsValue.S(m.Wait), ["p"] = m.P == null ? JValue.CreateNull() : new JValue(m.P.Value),
                ["view"] = m.ViewsJ[i], ["log"] = log, ["ln"] = m.LogJ.Count, ["ev"] = ev, ["en"] = m.EvN,
                ["mull"] = new JArray(m.Mull[0] != null, m.Mull[1] != null), ["cdone"] = new JArray(m.Cdone[0], m.Cdone[1]),
                ["names"] = new JArray(m.Uids[0], m.Uids[1]), ["groups"] = new JArray(m.Decks.Select(d => d["group"])), ["info"] = m.Info
            };
            if (m.Wait == "combat" && m.CombatJ != null)
            {
                var cj = CombatFor(m, i); o["combat"] = cj;
                // 상대가 다시 던지며 쓴 에테르(spent)도 아직 보이지 않게 — 기기는 그 판으로 상대가 다시 던질 수 있는지(에테르 1)를 본다
                if (!ReferenceEquals(cj, m.CombatJ) && m.CombatStartViewsJ != null && m.CombatStartViewsJ[i]["players"] is JArray sp && sp.Count == 2)
                {
                    var v = (JObject)m.ViewsJ[i].DeepClone(); ((JArray)v["players"])[1 - i] = sp[1 - i].DeepClone(); o["view"] = v;
                }
            }
            if (m.Result != null) o["result"] = new JObject { ["winner"] = m.Result["winner"], ["reason"] = m.Result["reason"], ["turn"] = m.Result["turn"], ["how"] = m.Result["how"] };
            return (JObject)o.DeepClone();
        }

        ApiResult Poll(M m, int i, JToken b, CancellationToken aborted)
        {
            if (m.Ver != JsValue.NumOr0(Prop(b, "ver")) || m.EvN > JsValue.NumOr0(Prop(b, "en"))) return ApiResult.Ok(News(m, i, b));
            Hold h = null;
            h = _s.Streams.Begin(m.Uids[i], () => { m.Seen[i] = Now; return News(m, i, b); });
            m.Waiters.Add(h);
            return _s.Streams.Wait(h, HoldMs, () => { m.Waiters.Remove(h); h.Done(); }, () => m.Waiters.Remove(h), aborted);
        }

        // ints(a, n) · args(a) (match.js 132–133)
        static bool IsInt(JToken x, out int v)
        {
            v = 0;
            if (x == null || (x.Type != JTokenType.Integer && x.Type != JTokenType.Float)) return false;
            double d = JsValue.Num(x);
            if (double.IsNaN(d) || double.IsInfinity(d) || d != Math.Floor(d)) return false;
            if (d >= int.MinValue && d <= int.MaxValue) v = (int)d; else v = d < 0 ? int.MinValue : int.MaxValue;
            return true;
        }
        // 정수인 수 → int (int 밖이면 null — 어느 번호 · uid와도 같지 않다)
        static int? IntArg(JToken x)
        {
            if (x == null || (x.Type != JTokenType.Integer && x.Type != JTokenType.Float)) return null;
            double d = JsValue.Num(x);
            return d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue ? (int?)(int)d : null;
        }
        static bool Small(JToken x, out int v) { return IsInt(x, out v) && v >= 0 && v < 1e7; }
        static bool Ints(JToken a, int n, out List<int> l)
        {
            l = null;
            var arr = a as JArray; if (arr == null || arr.Count > n) return false;
            var r = new List<int>();
            foreach (var x in arr) { int v; if (!Small(x, out v)) return false; r.Add(v); }
            l = r; return true;
        }
        static bool Args(JToken a, out List<object> l)
        {
            l = null;
            var arr = a as JArray; if (arr == null || arr.Count > 3) return false;
            var r = new List<object>();
            foreach (var x in arr)
            {
                if (x == null || x.Type == JTokenType.Null || x.Type == JTokenType.Undefined) { r.Add(null); continue; }
                int v; if (!Small(x, out v)) return false; r.Add(v);
            }
            l = r; return true;
        }

        // match.js 135–193 handle. noLimit: 시험 고리(Node 시험의 limited: () => false)
        public ApiResult Handle(JObject u, JToken body, CancellationToken aborted, bool noLimit = false)
        {
            if (u == null) return ApiResult.Ok(Fail("모험가가 없습니다."));
            JToken b = body is JObject ? body : (body is JArray ? body : new JObject());
            string a = JsValue.Truthy(Prop(b, "a")) ? JsValue.Str(Prop(b, "a")) : "";
            string uid = JsValue.Str(u["id"]);
            var m = Get(JsValue.Truthy(Prop(b, "id")) ? JsValue.Str(Prop(b, "id")) : "");
            int i = m != null ? Array.IndexOf(m.Uids, uid) : -1;
            if (m == null || i < 0 || m.St == null) return ApiResult.Ok(Fail("없는 판입니다.", "gone"));
            m.Seen[i] = Now;
            if (m.First[i] == 0) m.First[i] = m.Seen[i];
            if (a == "poll") return Poll(m, i, b, aborted);
            if (!noLimit)
            {
                if (_s.Limits.Limited("matchAct", uid)) return ApiResult.Ok(Fail("요청이 너무 잦습니다.", "retry"));
                _s.Limits.Hit("matchAct", uid);
            }
            if (a == "emote")
            {
                int ei;
                if (IsInt(Prop(b, "i"), out ei) && ei >= 0 && ei < 64 && m.Result == null) { Event(m, new JObject { ["t"] = "emote", ["p"] = i, ["i"] = ei }); Bump(m); }
                return ApiResult.Ok(new JObject { ["ok"] = true });
            }
            if (a == "quit") { Finish(m, Ended(1 - i, uid + "이(가) 나갔습니다.", Turn0(m)), "quit"); return ApiResult.Ok(News(m, i, b)); }
            if (m.Result != null) return ApiResult.Ok(News(m, i, b));
            if (m.Log.Count >= LogMax) return ApiResult.Ok(Fail("이 판에서 둘 수 있는 수를 다 썼습니다."));
            // await m.chain — 앞선 수의 판정이 끝난 뒤의 판을 보고 받는다
            if (m.Chain.IsCompleted) return After(m, i, a, b);
            var chain = m.Chain;
            return ApiResult.Wait(async () =>
            {
                await chain.ConfigureAwait(false);
                var r = await Q(() => After(m, i, a, b)).ConfigureAwait(false);
                return r;
            });
        }

        // 큐 안: m.chain 뒤의 처리 — 기다릴 것이 있으면 ApiResult.Wait
        ApiResult After(M m, int i, string a, JToken b)
        {
            if (m.Result != null) return ApiResult.Ok(News(m, i, b));
            if (a == "mull")
            {
                if (m.Wait != "mull" || m.Mull[i] != null || m.MullBusy) return ApiResult.Ok(Fail("지금은 시작 핸드를 바꿀 수 없습니다."));
                List<int> u;
                if (!Ints(Prop(b, "u"), 20, out u)) return ApiResult.Ok(Fail("올바르지 않은 요청입니다."));
                m.Mull[i] = u;
                if (m.Mull[0] != null && m.Mull[1] != null) return Later(MullGo(m, i, b));
                Bump(m); return ApiResult.Ok(News(m, i, b));
            }
            if (a == "act" || a == "ready")
            {
                if (m.Wait != "prep" || m.P != i) return ApiResult.Ok(Fail("지금은 내 차례가 아닙니다."));
                ServerMove e;
                if (a == "ready") e = new ServerMove { t = "ready", p = i };
                else
                {
                    string fn = JsValue.Truthy(Prop(b, "fn")) ? JsValue.Str(Prop(b, "fn")) : "";
                    if (!Acts.Contains(fn)) return ApiResult.Ok(Fail("모르는 수입니다."));
                    var v = Prop(b, "v");
                    List<object> args;
                    if (fn == "order")
                    {
                        List<int> hand;
                        var va = v as JArray;
                        if (!(va != null && va.Count == 1 && Ints(va[0], 40, out hand))) return ApiResult.Ok(Fail("올바르지 않은 수입니다."));
                        args = new List<object> { hand.Cast<object>().ToList() };
                    }
                    else if (!Args(v, out args)) return ApiResult.Ok(Fail("올바르지 않은 수입니다."));
                    e = new ServerMove { t = "act", p = i, fn = fn, a = args };
                }
                m.Log.Add(e);
                var t = Replay(m, m.Log.Count - 1, r =>
                {
                    if (r.Bad) { var o = News(m, i, b); o["ok"] = false; o["bad"] = true; o["msg"] = "둘 수 없는 수입니다."; return o; }
                    Bump(m); return News(m, i, b);
                });
                return Later(Detached(async () => (await t.ConfigureAwait(false)).Out));
            }
            if (a == "coin")
            {
                if (m.Wait != "combat") return ApiResult.Ok(Fail("지금은 코인을 다시 던질 수 없습니다."));
                string ks = JsValue.Truthy(Prop(b, "k")) ? JsValue.Str(Prop(b, "k")) : "";
                string k = CoinKey.IsMatch(ks) ? ks : "";
                var idxT = Prop(b, "idx");
                if (idxT == null || idxT.Type == JTokenType.Null || idxT.Type == JTokenType.Undefined)   // 넘어가기
                {
                    if (k.Length > 0) { Event(m, new JObject { ["t"] = "coin", ["turn"] = m.Cturn, ["p"] = i, ["k"] = k, ["flip"] = null }); Bump(m); }
                    return ApiResult.Ok(News(m, i, b));
                }
                int? n = IntArg(Prop(b, "n")), cu = IntArg(Prop(b, "uid")), idx = IntArg(idxT);
                if (!IsInt(Prop(b, "n"), out _) || !IsInt(Prop(b, "uid"), out _)) return ApiResult.Ok(Fail("올바르지 않은 요청입니다."));
                if (!IsInt(idxT, out _)) return ApiResult.Ok(Fail("올바르지 않은 요청입니다."));
                m.Log.Add(new ServerMove { t = "coin", p = i, turn = m.Cturn, n = n, uid = cu, idx = idx });
                var t = Replay(m, m.Log.Count - 1, r =>
                {
                    if (r.Bad) { var o = News(m, i, b); o["ok"] = false; o["bad"] = true; o["msg"] = "다시 던질 수 없는 코인입니다."; return o; }
                    if (r.Over) return News(m, i, b);   // 그새 끝난 판(Node는 r.combat이 없어 오류)
                    var cs = r.R.Combat.coins; bool heads = cs[cs.Count - 1].heads == true;
                    Event(m, new JObject { ["t"] = "coin", ["turn"] = m.Cturn, ["p"] = i, ["k"] = k, ["cn"] = n, ["uid"] = cu, ["flip"] = idx, ["heads"] = heads });
                    Bump(m); var nw = News(m, i, b); nw["heads"] = heads; return nw;
                });
                return Later(Detached(async () => (await t.ConfigureAwait(false)).Out));
            }
            if (a == "cdone")
            {
                if (m.Wait != "combat" || JsValue.Num(Prop(b, "turn")) != m.Cturn) return ApiResult.Ok(News(m, i, b));
                m.Cdone[i] = true;
                if (m.Cdone[0] && m.Cdone[1]) return Later(CombatGo(m, i, b));
                Bump(m); return ApiResult.Ok(News(m, i, b));
            }
            return ApiResult.Ok(Fail("모르는 요청입니다."));
        }

        static ApiResult Later(Task<JObject> t)
        {
            return ApiResult.Wait(async () => ApiResult.Ok(await t.ConfigureAwait(false)));
        }

        // match.js 195–201 mullGo (큐 안에서 부른다)
        Task<JObject> MullGo(M m, int? i, JToken b)
        {
            m.MullBusy = true;   // 두 번 바꾸지 않게(sweep · 수가 겹칠 때)
            m.Log.Add(new ServerMove { t = "mull", p = 0, u = m.Mull[0] ?? new List<int>() });
            m.Log.Add(new ServerMove { t = "mull", p = 1, u = m.Mull[1] ?? new List<int>() });
            Func<Rr, JObject> wake = r => { Bump(m); return i == null ? null : News(m, i.Value, b); };   // 넣은 차례 안에서 깨움(Replay 주석)
            var first = Replay(m, null, r => r.Bad ? null : wake(r));
            return Detached(async () =>
            {
                var r = await first.ConfigureAwait(false);
                if (!r.Bad) return r.Out;
                var again = await Q(() =>
                {
                    m.Log.RemoveRange(m.Log.Count - 2, 2);
                    m.Log.Add(new ServerMove { t = "mull", p = 0, u = new List<int>() });
                    m.Log.Add(new ServerMove { t = "mull", p = 1, u = new List<int>() });
                    return Replay(m, null, wake);
                }).ConfigureAwait(false);
                return (await again.ConfigureAwait(false)).Out;
            });
        }

        // match.js 202–206 combatGo
        Task<JObject> CombatGo(M m, int? i, JToken b)
        {
            m.Log.Add(new ServerMove { t = "cdone" });
            var t = Replay(m, null, r => { Bump(m); return i == null ? null : News(m, i.Value, b); });   // 넣은 차례 안에서 깨움(Replay 주석)
            return Detached(async () => (await t.ConfigureAwait(false)).Out);
        }

        void Background(Task t)
        {
            t.ContinueWith(x => _s.Log.Error(x.Exception.GetBaseException()), TaskContinuationOptions.OnlyOnFaulted);
        }

        // 끊긴 사람 · 너무 오래 끄는 단계 · 끝난 지 오래된 판 (5초마다 — match.js 209–222). 큐 안에서
        public void Sweep()
        {
            long now = Now;
            foreach (var m in _matches.Select(kv => kv.Value).ToList())
            {
                if (m.Result != null) { if (now - m.EndAt > OverMs) _matches.Remove(m.Id); continue; }
                if (m.St == null) continue;
                var gone = new[] { 0, 1 }.Where(k => now - m.Seen[k] > GoneMs).ToList();
                if (gone.Count > 0)
                {
                    int loser = gone.Count == 2 ? m.St.ViewFor(0).attacker : gone[0];
                    Finish(m, Ended(1 - loser, "상대와 연결이 끊어졌습니다.", Turn0(m)), "gone");
                    continue;
                }
                if (m.Wait == "mull" && !m.MullBusy)
                {
                    for (int k = 0; k < 2; k++) if (m.Mull[k] == null && now - (m.First[k] != 0 ? m.First[k] : m.At) > MullMs) m.Mull[k] = new List<int>();   // 시간이 다 된 사람은 그대로 시작
                    if (m.Mull[0] != null && m.Mull[1] != null) Background(MullGo(m, null, null));
                }
                if (m.Wait == "combat" && now - m.CAt > CdoneMs && !(m.Cdone[0] && m.Cdone[1])) { m.Cdone = new[] { true, true }; Background(CombatGo(m, null, null)); }
            }
        }

        // 탈퇴 · 방 실패: 그 사람의 판을 진 것으로 끝낸다 (match.js 224)
        public void Forget(string uid)
        {
            var m = Get(Of(uid));
            if (m != null && m.Result == null) Finish(m, Ended(1 - Array.IndexOf(m.Uids, uid), uid + "이(가) 나갔습니다.", Turn0(m)), "quit");
        }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.NoApiLimit, "/api/match", "POST", r => Handle(r.Sess.U, r.Body, r.Aborted));
        }

        // ---------- 시험 고리 (--test-hooks에서만 — tools/csharp_server/match_shim.js) ----------
        //   POST /api/test/match { a: create · handle · get · set · sweep · forget · chain · of · count }
        public ApiResult TestHook(JToken body, CancellationToken aborted)
        {
            var b = body as JObject ?? new JObject();
            string a = JsValue.Str(b["a"] ?? "");
            if (a == "create")
            {
                var t = Create((JObject)b["A"], (JObject)b["B"], b["info"] as JObject);
                return ApiResult.Wait(async () => ApiResult.Ok(await t.ConfigureAwait(false)));
            }
            if (a == "handle") return Handle(new JObject { ["id"] = b["uid"] }, b["body"], aborted, true);
            if (a == "of") return ApiResult.Ok(new JObject { ["id"] = JsValue.S(Of(JsValue.Str(b["uid"]))) });
            if (a == "count") return ApiResult.Ok(new JObject { ["n"] = Count });
            if (a == "sweep") { Sweep(); return ApiResult.Ok(new JObject { ["ok"] = true }); }
            if (a == "forget") { Forget(JsValue.Str(b["uid"])); return ApiResult.Ok(new JObject { ["ok"] = true }); }
            var m = Get(JsValue.Str(b["id"] ?? ""));
            if (a == "set" && m != null)
            {
                if (b["first"] is JArray f) for (int k = 0; k < 2 && k < f.Count; k++) if (f[k].Type != JTokenType.Null) m.First[k] = (long)JsValue.Num(f[k]);
                if (b["at"] != null && b["at"].Type != JTokenType.Null) m.At = (long)JsValue.Num(b["at"]);
                if (b["seen"] is JArray s) for (int k = 0; k < 2 && k < s.Count; k++) if (s[k].Type != JTokenType.Null) m.Seen[k] = (long)JsValue.Num(s[k]);
                if (b["cAt"] != null && b["cAt"].Type != JTokenType.Null) m.CAt = (long)JsValue.Num(b["cAt"]);
                if (b["endAt"] != null && b["endAt"].Type != JTokenType.Null) m.EndAt = (long)JsValue.Num(b["endAt"]);
                return ApiResult.Ok(Dump(m));
            }
            if (a == "get") return ApiResult.Ok(m == null ? new JObject { ["m"] = null } : Dump(m));
            if (a == "chain")
            {
                if (m == null) return ApiResult.Ok(new JObject { ["m"] = null });
                var chain = m.Chain;
                return ApiResult.Wait(async () => { await chain.ConfigureAwait(false); return await Q(() => ApiResult.Ok(Dump(m))).ConfigureAwait(false); });
            }
            return ApiResult.Ok(Fail("모르는 시험 요청입니다."));
        }

        // 시험이 보는 판 속(match.js의 m 그대로의 이름)
        JObject Dump(M m)
        {
            var log = new JArray(); foreach (var e in m.Log) log.Add(JsJson.Parse(Canon.Write(e)));
            var st = new JObject();
            if (m.St != null && m.St.Combat != null)
            {
                var c = (JObject)JsJson.Parse(Canon.Write(m.St.Combat));   // { seed, start, over, coins, attacker, turn, rules, end }
                st["combat"] = c;
            }
            return new JObject
            {
                ["m"] = new JObject
                {
                    ["id"] = m.Id, ["uids"] = new JArray(m.Uids[0], m.Uids[1]), ["wait"] = JsValue.S(m.Wait), ["p"] = m.P == null ? JValue.CreateNull() : new JValue(m.P.Value),
                    ["ver"] = m.Ver, ["evN"] = m.EvN, ["first"] = new JArray(m.First[0], m.First[1]), ["seen"] = new JArray(m.Seen[0], m.Seen[1]), ["at"] = m.At,
                    ["mull"] = new JArray(m.Mull.Select(x => x == null ? JValue.CreateNull() : (JToken)new JArray(x.Cast<object>()))),
                    ["cdone"] = new JArray(m.Cdone[0], m.Cdone[1]), ["cturn"] = m.Cturn, ["mullBusy"] = m.MullBusy,
                    ["log"] = log, ["st"] = st, ["result"] = m.Result == null ? null : m.Result.DeepClone(),
                    ["of"] = new JArray(JsValue.S(Of(m.Uids[0])), JsValue.S(Of(m.Uids[1])))
                }
            };
        }

        public void MountTestHooks(HttpApi api)
        {
            api.AddExact(Phase.Open, "/api/test/match", "POST", r => TestHook(r.Body, r.Aborted));
        }
    }
}
