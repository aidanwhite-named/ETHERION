using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 10: 서버가 갖는 판(server/match.js) — 웹 js/online.js srvJoin · srvTake · srvAct · srvLoop를 옮겼다.
    //   시드 · 두 덱 · 판정은 서버만 갖는다. 이 기기는 서버가 준 "내가 볼 판"을 M(OnlineView)으로 그리고 수만 보낸다.
    //   준비 수는 M에 먼저 두고(낙관) vlog에 생긴 줄을 그대로 { a: "act", fn, v } 로 차례대로 보낸다 — 둘 수 없다는 답이면 서버 판으로 되돌린다.
    //   판은 보낸 수가 다 판정된 뒤(pend 0) · 전투를 그리는 중이 아닐 때만 서버 것으로 덮는다. 상대 수는 하나씩 보이지 않고 판이 바뀐다(웹과 같다).
    //   전투는 서버가 준 시작 그림 · 시드로 이 기기가 그린다(OnlineCombat). 다 그리면 cdone — 두 기기가 다 그리면 서버가 다음 턴으로.
    //   전투를 다 그린 뒤 상대를 기다리는 동안 서버의 판은 "전투 전" 그림이다 — 덮지 않고 내가 그린 끝 그림을 둔다(웹 srvStale).
    //   코인 다시 던지기: 내 것은 coin 요청(결과는 서버가 정한 heads) · 상대 것은 소식(ev)으로 — 둘 다 전투에 넣고 다시 돈다. 넘어가기도 알린다(웹과 같은 열쇠 "턴:맞붙음:a|d").
    //   판 소식은 long-poll(poll)로 받는다. 연결이 8번 끊기거나 서버가 판을 모르면(gone) 판을 끝낸다.
    public sealed class OnlineSession : IMatchSession
    {
        readonly GameData D;
        readonly Net net;
        public readonly string Id;
        int ver = -1, ln, en, pend, doneTurn = -1;
        JObject nw;
        bool live = true, started, overSent, mullSent, readying;
        Task chain = Task.CompletedTask;
        OnlineCombat combat;
        readonly Dictionary<string, JObject> coinEv = new Dictionary<string, JObject>(StringComparer.Ordinal);

        public Match M { get; private set; }
        public int Me { get; private set; }
        public string[] Names { get; private set; }
        public string[] Groups { get; private set; }
        public JObject Info { get; private set; }
        public JObject Result { get; private set; }
        public string FoeName { get { return Names[1 - Me]; } }
        public bool Live { get { return live; } }
        public readonly List<JObject> Log = new List<JObject>();   // 서버 판의 글 기록(text · cls)
        public JObject News { get { return nw; } }   // 마지막 판 소식(시험 · 살펴보기)
        public string Wait { get { return nw == null ? null : (string)nw["wait"]; } }
        public int Pending { get { return pend; } }

        public bool Paused { get { return false; } }
        public ICombat Combat { get { return combat; } }
        public OnlineCombat Fight { get { return combat; } }
        public IReadOnlyCollection<VlogEntry> PendingAiActs { get { return null; } }
        public VlogEntry LastAiAct { get { return null; } }
        public Exception Error { get; private set; }

        public event Action Changed;
        public event Action AiReady { add { } remove { } }
        public event Action<ICombat> CombatStarted;
        public event Action Over;
        public event Action<Exception> Failed;
        public event Action<string> Say;      // 알림 글(둘 수 없는 수 · 연결)
        public event Action<int> Emote;       // 상대 이모티콘

        OnlineSession(GameData D, Net net, string id) { this.D = D; this.net = net; Id = id; }

        // 판에 들어간다(첫 소식 — 시작 핸드 · 선공까지). 실패면 예외(까닭)
        public static async Task<OnlineSession> Join(GameData D, Net net, string id)
        {
            var s = new OnlineSession(D, net, id);
            var r = await s.Post(new JObject { ["a"] = "poll", ["ver"] = -1 });
            if (!r.ok || r.j == null || r.j["view"] == null) throw new InvalidOperationException(r.msg ?? "판에 들어가지 못했습니다.");
            var j = r.j;
            s.Me = (int)j["you"];
            s.Names = ((JArray)j["names"]).Select(x => (string)x ?? "").ToArray();
            s.Groups = ((JArray)j["groups"]).Select(x => (string)x).ToArray();
            s.Info = j["info"] as JObject;
            s.M = OnlineView.Read(D, (JObject)j["view"], s.Names, s.Groups);
            s.Take(j, true);
            return s;
        }

        Task<NetResult> Post(JObject b)
        {
            b["id"] = Id; b["ln"] = ln; b["en"] = en;
            return net.Req("POST", "/api/match", b);
        }

        public void Start()
        {
            if (started) throw new InvalidOperationException("OnlineSession.Start: already started");
            started = true;
            Begin();
            Fire(Changed);
            if (Result != null) FinishOver();
            else PollLoop();
        }

        // ── 무엇을 기다리나 ──
        public DriverNeed Need
        {
            get
            {
                if (M.phase == "over") return new DriverNeed(NeedKind.Over, -1);
                if (combat != null || nw == null) return new DriverNeed(NeedKind.Combat, -1);
                switch (Wait)
                {
                    case "mull":
                        {
                            var sent = nw["mull"] as JArray;
                            bool mine = !mullSent && !(sent != null && sent.Count > Me && sent[Me].Type == JTokenType.Boolean && (bool)sent[Me]);
                            return new DriverNeed(NeedKind.Mulligan, mine ? Me : 1 - Me);
                        }
                    case "prep":
                        {
                            int p = nw["p"] != null && nw["p"].Type == JTokenType.Integer ? (int)nw["p"] : -1;
                            if (p == Me && readying) return new DriverNeed(NeedKind.Prep, -1);
                            return new DriverNeed(NeedKind.Prep, p);
                        }
                    case "over": return new DriverNeed(NeedKind.Over, -1);
                    default: return new DriverNeed(NeedKind.Combat, -1);
                }
            }
        }

        // 상대를 기다리는 중(시작 핸드 · 상대 준비 · 내 전투를 다 그리고 상대를 기다림 · 수가 판정되는 중)
        public bool AiThinking
        {
            get
            {
                var n = Need;
                if (n.kind == NeedKind.Over) return false;
                if (n.kind == NeedKind.Combat) return combat == null;
                return n.who != Me;
            }
        }

        bool Mine(NeedKind k) { var n = Need; return live && n.kind == k && n.who == Me && combat == null; }

        // ── 내 수 ──
        public bool Act(Func<Match, Player, bool> act)
        {
            if (!Mine(NeedKind.Prep)) return false;
            int before = M.vlog.Count;
            bool ok = act(M, M.players[Me]);
            if (!ok) return false;
            for (int i = before; i < M.vlog.Count; i++)
            {
                var e = M.vlog[i];
                if (e.t != "act" || string.IsNullOrEmpty(e.fn)) continue;
                SendAct(e.fn, ArgsOf(e));
            }
            Fire(Changed);
            return true;
        }

        static JArray ArgsOf(VlogEntry e)
        {
            var v = new JArray();
            if (e.a == null) return v;
            foreach (var x in e.a)
            {
                if (x == null) v.Add(JValue.CreateNull());
                else if (x is IEnumerable<int> li) v.Add(new JArray(li.Select(u => (object)u).ToArray()));
                else v.Add(JToken.FromObject(x));
            }
            return v;
        }

        void SendAct(string fn, JArray v)
        {
            pend++;
            chain = Then(chain, async () =>
            {
                NetResult r;
                try { r = await Post(new JObject { ["a"] = "act", ["fn"] = fn, ["v"] = v }); }
                catch (Exception e) { r = NetResult.Fail(e.Message, true); }
                pend = Math.Max(0, pend - 1);
                if (!live) return;
                if (r.j != null && r.j.Value<bool?>("bad") == true) { Tell(r.msg ?? "둘 수 없는 수입니다."); Take(r.j, true); }
                else if (r.ok) Take(r.j);
                else { Tell(r.msg ?? "수를 보내지 못했습니다."); if (pend == 0 && nw != null && combat == null && !Stale(nw)) { ApplyView(nw); Fire(Changed); } }
            });
        }

        static async Task Then(Task prev, Func<Task> next)
        {
            try { await prev; } catch (Exception) { }
            await next();
        }

        public void Mulligan(IReadOnlyList<int> uids)
        {
            if (!Mine(NeedKind.Mulligan)) return;   // 서버가 시한으로 먼저 넘겼다
            mullSent = true;
            Fire(Changed);
            var u = new JArray(); foreach (var x in uids) u.Add(x);
            Go(async () =>
            {
                var r = await Post(new JObject { ["a"] = "mull", ["u"] = u });
                if (r.j != null && r.j["view"] != null) Take(r.j, true);
                if (live && Wait == "mull") Tell("상대가 시작 핸드를 고르는 중…");
            });
        }

        public void Ready()
        {
            if (!Mine(NeedKind.Prep)) return;
            readying = true;
            Fire(Changed);
            Go(async () =>
            {
                await Then(chain, () => Task.CompletedTask);   // 보낸 수가 다 판정된 뒤에 준비 완료
                var r = await Post(new JObject { ["a"] = "ready" });
                readying = false;
                if (r.ok) Take(r.j, true);
                else { if (r.j != null && r.j["view"] != null) Take(r.j, true); Tell(r.msg ?? "준비 완료를 보내지 못했습니다. 다시 눌러 주세요."); Fire(Changed); }
            });
        }

        // 나가기: 서버에 알리고(그 판은 상대가 이긴다) 이 기기에서도 판을 끝낸다
        public void Surrender()
        {
            if (M.phase == "over") return;
            if (live) { var b = new JObject { ["a"] = "quit" }; Go(async () => { await Post(b); }); }
            MatchFlow.Surrender(M, Me);
            combat = null; live = false;
            Fire(Changed);
            FireOver();
        }

        public void AnswerCoin(bool reflip) { throw new InvalidOperationException("OnlineSession.AnswerCoin: coin choices go to the server (OnlineCoins)"); }
        public bool ApplyNextAiAct() { return false; }
        public void Pause() { }
        // 화면이 사라질 때(장면 내림): 서버에 알리지 않고 소식 받기만 멈춘다
        public void Stop() { live = false; }
        public void Resume() { }

        // 화면이 전투 재생을 마쳤다: 내가 그린 끝 그림을 두고 cdone(두 기기가 다 그리면 서버가 다음 턴)
        public void CombatDone()
        {
            if (combat == null) throw new InvalidOperationException("OnlineSession.CombatDone: no combat");
            var c = combat; combat = null; doneTurn = c.Turn;
            if (c.End != null) { MatchFlow.ApplySnap(M, c.End); MatchFlow.CompactFields(M); }
            Fire(Changed);
            if (Result != null) { FinishOver(); return; }
            if (!live) return;
            Go(async () =>
            {
                var r = await Post(new JObject { ["a"] = "cdone", ["turn"] = c.Turn });
                if (r.ok) Take(r.j, true);
                else if (nw != null && !Stale(nw)) { ApplyView(nw); Fire(Changed); }
            });
        }

        // ── 코인(OnlineCoins가 부른다) ──
        public static string CoinKey(int turn, int n, string who) { return turn + ":" + n + ":" + who; }

        // 내 다시 던지기: 서버가 정한 면(못 던지는 코인이면 null)
        public async Task<bool?> Reflip(int n, int uid, int g, string k)
        {
            if (!live) return null;
            var r = await Post(new JObject { ["a"] = "coin", ["n"] = n, ["uid"] = uid, ["idx"] = g, ["k"] = k });
            if (r.ok && r.j != null && r.j["heads"] != null && r.j["heads"].Type == JTokenType.Boolean)
            {
                bool h = (bool)r.j["heads"];
                if (combat != null) combat.Apply(n, uid, g, h);
                Take(r.j);
                return h;
            }
            if (r.j != null && r.j["view"] != null) Take(r.j);
            return null;
        }

        public void SkipCoin(string k) { if (!live) return; var b = new JObject { ["a"] = "coin", ["idx"] = null, ["k"] = k }; Go(async () => { await Post(b); }); }

        // 상대의 결정(없으면 null): flip = 동전 묶음 번호(g) 또는 null(넘어가기) · heads
        public JObject FoeCoin(string k) { JObject e; return coinEv.TryGetValue(k, out e) ? e : null; }

        public void SendEmote(int i) { if (!live || Result != null) return; var b = new JObject { ["a"] = "emote", ["i"] = i }; Go(async () => { await Post(b); }); }

        // ── 판 소식 받기 ──
        // 기록 · 소식은 겹치지 않게 잇고, 판은 보낸 수가 다 판정된 뒤 · 전투를 그리는 중이 아닐 때만 덮는다
        void Take(JObject j, bool force = false)
        {
            if (j == null || j["view"] == null) return;
            var log = j["log"] as JArray; int jl = j.Value<int?>("ln") ?? ln;
            if (log != null)
            {
                int from = jl - log.Count;
                for (int k = Math.Max(0, ln - from); k < log.Count; k++) if (log[k] is JObject x) Log.Add(x);
                ln = Math.Max(ln, jl);
            }
            if (j["ev"] is JArray evs)
                foreach (var t in evs.OfType<JObject>())
                {
                    int n = t.Value<int?>("n") ?? 0;
                    if (n <= en) continue;
                    en = n;
                    if (t.Value<int?>("p") == Me) continue;
                    string ty = (string)t["t"];
                    if (ty == "emote") { int i = t.Value<int?>("i") ?? 0; if (Emote != null) Emote(i); }
                    else if (ty == "coin") FoeCoinIn(t);
                }
            int v = j.Value<int?>("ver") ?? ver;
            if (v < ver && !force) { Fire(Changed); return; }
            ver = v; nw = j;
            if (j["result"] is JObject res && Result == null) Result = res;
            if (Result != null) { if (combat == null && started) FinishOver(); Fire(Changed); return; }
            if (!Stale(j) && combat == null && (pend == 0 || force) && M.phase != "over") ApplyView(j);
            if (Wait != "mull") mullSent = false;
            Begin();
            Fire(Changed);
        }

        void FoeCoinIn(JObject t)
        {
            string k = (string)t["k"];
            if (string.IsNullOrEmpty(k)) return;
            coinEv[k] = t;
            if (combat != null && t["flip"] != null && t["flip"].Type == JTokenType.Integer && t.Value<int?>("turn") == combat.Turn)
                combat.Apply(t.Value<int?>("cn") ?? -1, t.Value<int?>("uid") ?? -1, (int)t["flip"], t.Value<bool?>("heads") == true);
        }

        bool Stale(JObject j) { return j["result"] == null && (string)j["wait"] == "combat" && j["combat"] is JObject c && (int)c["turn"] == doneTurn; }

        void ApplyView(JObject j)
        {
            var m = OnlineView.Read(D, (JObject)j["view"], Names, Groups);
            M = m;
        }

        // 전투를 기다리는 소식이 왔다: 서버의 시작 그림 · 시드로 전투를 세우고(이미 온 상대 다시 던지기를 넣고) 화면에 알린다
        void Begin()
        {
            if (combat != null || !started || Result != null || M.phase == "over") return;
            if (Wait != "combat" || !(nw["combat"] is JObject c) || (int)c["turn"] == doneTurn) return;
            if (M.phase != "combat") { M.phase = "combat"; }
            var oc = new OnlineCombat(D, c);
            foreach (var t in coinEv.Values)
                if (t["flip"] != null && t["flip"].Type == JTokenType.Integer && t.Value<int?>("turn") == oc.Turn)
                    oc.Apply(t.Value<int?>("cn") ?? -1, t.Value<int?>("uid") ?? -1, (int)t["flip"], t.Value<bool?>("heads") == true);
            combat = oc;
            if (CombatStarted != null) CombatStarted(oc);
        }

        // 판 끝(서버 결과): 마지막 판을 덮고 승패를 적는다
        void FinishOver()
        {
            if (Result == null || overSent) return;
            if (nw != null && nw["view"] != null) { try { ApplyView(nw); } catch (Exception e) { UnityEngine.Debug.LogException(e); } }
            M.winner = Result["winner"] == null || Result["winner"].Type == JTokenType.Null ? (int?)null : (int)Result["winner"];
            M.reason = (string)Result["reason"] ?? "";
            M.phase = "over";
            live = false;
            Fire(Changed);
            FireOver();
        }

        void FireOver() { if (overSent) return; overSent = true; if (Over != null) Over(); }

        async void PollLoop()
        {
            int fails = 0;
            while (live && Result == null)
            {
                NetResult r;
                try { r = await Post(new JObject { ["a"] = "poll", ["ver"] = ver }); }
                catch (Exception e) { r = NetResult.Fail(e.Message, true); }
                if (!live) return;
                if (r.ok) { fails = 0; Take(r.j); continue; }
                if ((r.j != null && r.j.Value<bool?>("gone") == true) || ++fails >= 8) { Lose("서버와 연결이 끊어졌습니다."); return; }
                await Task.Delay(1500);
            }
        }

        void Lose(string why)
        {
            if (!live) return;
            live = false;
            Tell(why);
            if (M.phase != "over") { M.phase = "over"; M.winner = null; M.reason = why; }
            Error = new InvalidOperationException(why);
            if (Failed != null) Failed(Error);
            combat = null;
            Fire(Changed);
            FireOver();
        }

        void Tell(string s) { if (Say != null && !string.IsNullOrEmpty(s)) Say(s); }

        async void Go(Func<Task> f)
        {
            try { await f(); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }

        static void Fire(Action a) { if (a != null) a(); }
    }
}
