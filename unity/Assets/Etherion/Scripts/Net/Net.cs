using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    public sealed class NetResult
    {
        public bool ok, net;
        public string msg;
        public JObject j;
        public static NetResult Fail(string msg, bool net = false) { return new NetResult { ok = false, net = net, msg = msg }; }
    }

    // 6단계 Task 1: 서버와 말하기 — js/net.js의 Net을 옮김(같은 길 · 같은 몸 · 같은 순서).
    //   · 작업(Store 함수 이름 fn + args)은 cid · seq를 붙여 /api/ops로. 답의 ack까지 줄에서 지우고, me 사본을 맞춘다(apply).
    //   · 서버가 정본인 칸(Protected)은 서버 값 그대로, 기기가 정하는 칸(soft)은 바뀐 칸만 patch로 보낸다.
    //   · 401 + auth:false = 로그인이 끝남 → Lost.
    //   기기에서 규칙을 다시 돌리지 않는다: 결과는 서버 답의 results[seq]와 새 me.
    public sealed class Net
    {
        public const string NoServer = "서버에 닿지 않습니다. 서버 창이 켜져 있는지 확인해 주세요.";
        public static readonly string[] Protected = { "uid", "agree", "account", "seen", "adult", "id", "admin", "guest", "created", "group", "owned", "collection", "gold", "ledger", "decks", "drafts", "fresh", "pilClaim", "spins", "pilSrv", "rewardDay", "rewardLog", "xp", "stats", "quests", "ach", "titles", "title", "book", "rank", "trial", "invitedBy", "seals", "orbs", "deck50" };
        static readonly HashSet<string> Prot = new HashSet<string>(Protected);

        readonly ITransport tr;
        public string Base { get; private set; }
        public string Token { get; private set; }
        public JObject Info { get; private set; }          // /api/hello
        public bool On { get { return Info != null; } }
        public string Cid { get; private set; }
        int seq;
        readonly List<JObject> pending = new List<JObject>();
        bool inflight;
        int rev = -1;
        public int Unread { get; private set; }
        JObject freshBase = new JObject();
        readonly Dictionary<string, string> softBase = new Dictionary<string, string>();

        public JObject Me { get; private set; }            // 내 모험가(서버 사본 + 기기 soft 칸)
        public JObject Stock { get; private set; } = new JObject();
        public JObject Shop { get; private set; }
        public JArray Others { get; private set; } = new JArray();
        public int Pending { get { return pending.Count; } }

        public event Action Changed;   // 다른 데서 바뀜(교역 성사 · 관리자 지급 …) → 화면 다시 그리기
        public event Action Lost;      // 로그인이 끝남 → 로그인 화면

        public Net(ITransport tr, string baseUrl)
        {
            this.tr = tr; Base = (baseUrl ?? "").TrimEnd('/');
            NewCid();
        }

        void NewCid() { Cid = Guid.NewGuid().ToString("N").Substring(0, 8) + DateTime.UtcNow.Ticks.ToString("x"); }

        // ── 요청 ──
        public async Task<NetResult> Req(string method, string path, JToken body = null)
        {
            var (st, text) = await tr.Send(method, Base + path, body == null ? null : body.ToString(Formatting.None), Token);
            if (st == 0) return NetResult.Fail(NoServer, true);
            JObject j;
            try { j = JObject.Parse(text); }
            catch (Exception) { return NetResult.Fail("서버 응답을 읽지 못했습니다. (" + st + ")", true); }
            if (j.Value<bool?>("stale") == true || j.Value<bool?>("update") == true) DataSync.Flag(this, j);   // 옛 데이터 · 옛 앱이라 거절(방) → 다시 확인
            if (st == 401 && j["auth"] != null && j["auth"].Type == JTokenType.Boolean && !(bool)j["auth"]) LoseLogin();
            return new NetResult { ok = j.Value<bool?>("ok") == true, msg = j.Value<string>("msg"), j = j };
        }

        // 묶음 같은 큰 글을 그대로(JSON으로 읽지 않음) — 7단계 Task 2 데이터 묶음
        public Task<(int status, string text)> Raw(string method, string path) { return tr.Send(method, Base + path, null, null); }

        // 서버인지 확인(켜질 때). 맞으면 On
        public async Task<bool> Hello()
        {
            var r = await Req("GET", "/api/hello");
            Info = r.ok && r.j.Value<bool?>("etherion") == true ? r.j : null;
            return On;
        }

        public bool AuthCodeOn { get { var a = Info == null ? null : Info["auth"] as JObject; return a != null && a.Value<bool?>("code") == true; } }
        public int PwMin { get { var a = Info == null ? null : Info["auth"] as JObject; return a != null && a["pwMin"] != null ? (int)a["pwMin"] : 6; } }

        // ── 로그인 · 가입 ──
        async Task<NetResult> Auth(string path, JObject body)
        {
            var r = await Req("POST", path, body);
            if (!r.ok) return r.msg == null ? NetResult.Fail("서버가 답하지 않습니다.", r.net) : r;
            SetToken(r.j.Value<string>("token"));
            Reset();
            Apply(r.j, true);
            return r;
        }

        public Task<NetResult> Login(string id, string pw) { return Auth("/api/login", new JObject { ["id"] = id, ["pw"] = pw }); }

        // more = { ticket, agree, adult … }(메일 코드 가입 · 동의)
        public Task<NetResult> Register(string id, string pw, IEnumerable<string> groups, string invite = null, JObject more = null)
        {
            var b = new JObject { ["id"] = id, ["pw"] = pw, ["groups"] = new JArray(groups.ToArray()) };
            if (invite != null) b["invite"] = invite;
            if (more != null) foreach (var p in more.Properties()) b[p.Name] = p.Value;
            return Auth("/api/register", b);
        }

        public Task<NetResult> Guest() { return Auth("/api/guest", new JObject()); }

        public async Task<NetResult> AuthCode(string email) { return await Req("POST", "/api/auth/code", new JObject { ["email"] = email }); }

        // 가입한 주소면 로그인까지, 아니면 { need: "signup", ticket }
        public async Task<NetResult> AuthVerify(string email, string code)
        {
            var r = await Req("POST", "/api/auth/verify", new JObject { ["email"] = email, ["code"] = code });
            if (r.ok && r.j.Value<string>("token") != null) { SetToken(r.j.Value<string>("token")); Reset(); Apply(r.j, true); }
            return r;
        }

        // 저장해 둔 토큰으로 다시 붙기(켜질 때)
        public async Task<NetResult> Resume(string token)
        {
            if (string.IsNullOrEmpty(token)) return NetResult.Fail("토큰 없음");
            Token = token;
            var r = await Req("GET", "/api/me");
            if (r.ok) { Reset(); Apply(r.j, true); }
            else if (r.net) Token = null;
            return r;
        }

        public async Task Logout()
        {
            SoftFlush();
            if (pending.Count > 0) await Req("POST", "/api/ops", OpsBody(pending));
            if (Token != null) await Req("POST", "/api/logout");
            SetToken(null); Reset();
        }

        // 6단계 Task 12: 탈퇴한 뒤처럼 서버에 알리지 않고 이 기기의 로그인만 지운다(js Net.setToken(null) · reset)
        public void Forget() { pending.Clear(); SetToken(null); Reset(); }

        public Action<string> TokenSaved;   // 기기에 저장(DeviceStore)
        void SetToken(string t) { Token = string.IsNullOrEmpty(t) ? null : t; if (TokenSaved != null) TokenSaved(Token); }

        void Reset()
        {
            seq = 0; pending.Clear(); rev = -1; Unread = 0; freshBase = new JObject(); softBase.Clear(); NewCid();
            Me = null; Stock = new JObject(); Shop = null; Others = new JArray();
        }

        void LoseLogin()
        {
            if (Token == null) return;
            SetToken(null); Reset();
            if (Lost != null) Lost();
        }

        // ── 서버 스냅샷 → 기기 사본(js apply) ──
        public bool Apply(JObject r, bool first = false)
        {
            if (r == null || !(r["me"] is JObject me)) return false;
            if (r["unread"] != null && r["unread"].Type == JTokenType.Integer) Unread = (int)r["unread"];
            int rv = r["rev"] != null && r["rev"].Type == JTokenType.Integer ? (int)r["rev"] : rev;
            if (rv < rev) return false;                       // 늦게 도착한 옛 응답
            if (pending.Count > 0 && !first) return false;    // 아직 보내지 않은 작업이 있으면 다음 응답에
            rev = rv;
            if (Me == null) Me = new JObject();
            string before = ProtKey(Me);
            var dropped = freshBase.Properties().Select(p => p.Name).Where(k => !(Me["fresh"] is JObject f && f[k] != null)).ToList();
            foreach (var k in Protected) { if (me[k] != null) Me[k] = me[k].DeepClone(); else Me.Remove(k); }
            bool softChanged = false;
            if (first)
            {
                softBase.Clear();
                foreach (var p in me.Properties()) if (!Prot.Contains(p.Name)) { Me[p.Name] = p.Value.DeepClone(); softBase[p.Name] = J(p.Value); }
            }
            else
            {
                var keys = new HashSet<string>(me.Properties().Select(p => p.Name).Concat(softBase.Keys));
                foreach (var k in keys)
                {
                    if (Prot.Contains(k) || k == "pw") continue;
                    string bs; softBase.TryGetValue(k, out bs);
                    string mine = Me[k] != null ? J(Me[k]) : null;
                    if (mine != bs) continue;                  // 이 기기에서 바뀐 칸 — 곧 서버로 간다
                    string srv = me[k] != null ? J(me[k]) : null;
                    if (srv == bs) continue;
                    if (srv == null) { Me.Remove(k); softBase.Remove(k); }
                    else { Me[k] = me[k].DeepClone(); softBase[k] = srv; }
                    softChanged = true;
                }
            }
            freshBase = me["fresh"] is JObject fr ? (JObject)fr.DeepClone() : new JObject();
            if (dropped.Count > 0 && Me["fresh"] is JObject mf) foreach (var k in dropped) mf.Remove(k);
            Others = r["others"] as JArray ?? new JArray();
            Stock = r["stock"] as JObject ?? new JObject();
            if (r["shop"] is JObject sh) Shop = sh;
            if (first) return true;
            if ((softChanged || before != ProtKey(Me)) && Changed != null) Changed();
            return true;
        }

        static string J(JToken t) { return t == null ? null : t.ToString(Formatting.None); }
        static string ProtKey(JObject u) { return string.Join("\u0001", Protected.Select(k => J(u[k]) ?? "")); }

        // ── 작업 ──
        JObject OpsBody(IEnumerable<JObject> ops) { return new JObject { ["cid"] = Cid, ["ops"] = new JArray(ops.Select(o => { var c = (JObject)o.DeepClone(); c.Remove("sent"); return c; })) }; }

        JObject Op(string fn, string target, JArray args) { return new JObject { ["fn"] = fn, ["target"] = target, ["args"] = args ?? new JArray() }; }
        string MyId { get { return Me != null ? Me.Value<string>("id") : null; } }

        // 동기 작업(서버 결과가 곧 답): 밀린 작업까지 한꺼번에 보내고 이 작업의 결과(results[seq])를 돌려준다
        public async Task<JToken> Run(string fn, params JToken[] args) { return await RunFor(MyId, fn, args); }
        public async Task<JToken> RunFor(string target, string fn, params JToken[] args)
        {
            SoftFlush();
            var op = Op(fn, target, new JArray(args)); op["seq"] = ++seq; pending.Add(op);
            int s = seq;
            var r = await Req("POST", "/api/ops", OpsBody(pending));
            if (!r.ok) { pending.Remove(op); return new JObject { ["ok"] = false, ["msg"] = r.msg ?? "서버가 답하지 않습니다." }; }
            Ack(r.j["ack"]);
            Apply(r.j);
            var res = r.j["results"] is JObject rs ? rs[s.ToString()] : null;
            return res == null || res.Type == JTokenType.Null ? null : res;
        }

        // 비동기 작업: 줄을 세워 두었다가 보낸다(setDraft · soft는 같은 것끼리 마지막 것만)
        public void Queue(string fn, params JToken[] args)
        {
            var op = Op(fn, MyId, new JArray(args));
            var last = pending.Count > 0 ? pending[pending.Count - 1] : null;
            if (last != null && last.Value<bool?>("sent") != true && last.Value<string>("fn") == fn && (fn == "setDraft" || fn == "soft") && (fn == "soft" || J(((JArray)last["args"])[0]) == J(((JArray)op["args"])[0])))
            { last["args"] = op["args"]; last["target"] = op["target"]; }
            else { op["seq"] = ++seq; pending.Add(op); }
            if (FlushSoon != null) FlushSoon(); else { var _ = Flush(); }
        }
        public Action FlushSoon;   // 앱: 60ms 뒤 Flush(MainThread). null이면 곧바로

        void Ack(JToken a)
        {
            if (a == null || a.Type != JTokenType.Integer) return;
            int n = (int)a; pending.RemoveAll(x => (int)x["seq"] <= n);
        }

        public Action<string> Toast;

        public async Task Flush()
        {
            if (inflight || pending.Count == 0 || Token == null) return;
            inflight = true;
            var ops = pending.ToList(); foreach (var o in ops) o["sent"] = true;
            var r = await Req("POST", "/api/ops", OpsBody(ops));
            inflight = false;
            if (r.ok)
            {
                Ack(r.j["ack"]);
                foreach (var o in ops)
                {
                    var x = r.j["results"] is JObject rs ? rs[((int)o["seq"]).ToString()] as JObject : null;
                    if (x != null && x.Value<bool?>("ok") == false && x.Value<string>("msg") != null && Toast != null) Toast("서버: " + x.Value<string>("msg"));
                }
                Apply(r.j);
                if (pending.Count > 0) await Flush();
            }
            else if (r.net) { foreach (var o in ops) o.Remove("sent"); RetryLater?.Invoke(); }
            else Ack(new JValue(ops.Max(o => (int)o["seq"])));
        }
        public Action RetryLater;   // 앱: 3초 뒤 Flush

        // 모든 작업이 서버에 닿을 때까지(교역 요청 전에)
        public async Task Settle()
        {
            SoftFlush();
            for (int i = 0; i < 50 && pending.Count > 0; i++) { if (!inflight) await Flush(); else await Task.Delay(60); }
        }

        // 기기가 정하는 칸(soft): Me의 그 칸을 바꾸고 이걸 부르면, 바뀐 칸만 patch로 줄에 넣는다
        public void SoftFlush()
        {
            if (Me == null || Token == null) return;
            var fields = new JObject(); var drop = new List<string>();
            foreach (var p in Me.Properties())
            {
                if (Prot.Contains(p.Name) || p.Name == "pw") continue;
                var j = J(p.Value); string bs; softBase.TryGetValue(p.Name, out bs);
                if (j != bs) { fields[p.Name] = p.Value.DeepClone(); softBase[p.Name] = j; }
            }
            foreach (var k in softBase.Keys.ToList()) if (Me[k] == null) { drop.Add(k); softBase.Remove(k); }
            var freshDrop = freshBase.Properties().Select(p => p.Name).Where(k => !(Me["fresh"] is JObject f && f[k] != null)).ToList();
            foreach (var k in freshDrop) freshBase.Remove(k);
            var last = pending.Count > 0 ? pending[pending.Count - 1] : null;
            if (last != null && last.Value<bool?>("sent") != true && last.Value<string>("fn") == "soft" && ((JArray)last["args"])[0] is JObject lp && lp.Value<bool?>("patch") == true)
            {
                var lf = (JObject)lp["fields"]; foreach (var k in drop) lf.Remove(k);
                foreach (var p in fields.Properties()) lf[p.Name] = p.Value;
                var ld = ((JArray)lp["drop"]).Select(x => (string)x).Where(k => fields[k] == null).Concat(drop).Distinct();
                lp["drop"] = new JArray(ld.ToArray());
                lp["freshDrop"] = new JArray(((JArray)lp["freshDrop"]).Select(x => (string)x).Concat(freshDrop).Distinct().ToArray());
                return;
            }
            if (!fields.HasValues && drop.Count == 0 && freshDrop.Count == 0) return;
            Queue("soft", new JObject { ["patch"] = true, ["fields"] = fields, ["drop"] = new JArray(drop.ToArray()), ["freshDrop"] = new JArray(freshDrop.ToArray()) });
        }

        // 가끔 서버에서 새로(교역 성사 · 소식 · 재고)
        public async Task Sync()
        {
            if (Token == null || pending.Count > 0 || inflight) return;
            var r = await Req("GET", "/api/me");
            if (r.ok) Apply(r.j);
        }

        // 교역(js Net.trade)
        public async Task<NetResult> Trade(string fn, params JToken[] args)
        {
            await Settle();
            var r = await Req("POST", "/api/trade", new JObject { ["fn"] = fn, ["args"] = new JArray(args) });
            if (!r.ok) return r.msg == null ? NetResult.Fail("서버가 답하지 않습니다.", r.net) : r;
            Apply(r.j);
            return r;
        }
    }
}
