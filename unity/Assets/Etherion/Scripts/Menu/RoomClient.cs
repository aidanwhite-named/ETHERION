using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 10: 온라인 대전 방(js/rooms.js Rooms의 화면 아닌 쪽) — 방 목록 · 만들기 · 들어가기(비밀번호) · 빠른 입장 · 방 소식(long-poll) ·
    //   깃발 · 준비 · 채팅 · 내보내기 · 나가기 · 시작. 모두 서버 /api/room(server/rooms.js).
    //   방이 대전 중이 되면(room.match) 두 사람 모두 그 서버 판에 붙는다(MatchReady) — 덱 · 시드는 서버에만 있다.
    //   대전 화면에서 돌아오면 Back(). 체험 덱(친구 초대)은 아직 Unity판에 없다.
    public sealed class RoomClient
    {
        readonly GameData D;
        public Net Net;
        public JObject Room { get; private set; }
        public List<JObject> List { get; private set; } = new List<JObject>();
        public int Total { get; private set; }
        public string ListErr { get; private set; }
        public string Flag;
        public bool Trial;   // v3.48 고른 깃발이 친구 초대 체험 덱(js Rooms.trial)
        public bool Busy { get; private set; }
        public bool Starting { get; private set; }
        int gen; string lastMatch;

        public event Action Changed;
        public Action<string> Toast;
        public Action<string> MatchReady;   // 서버 판 번호
        public Action<string> Out;          // 방에서 빠짐(까닭 글 — 빈 글이면 스스로 나감)

        public RoomClient(GameData d) { D = d; }

        string MyId { get { return Net != null && Net.Me != null ? (string)Net.Me["id"] : null; } }
        public JObject MeM { get { return Members.FirstOrDefault(m => (string)m["id"] == MyId); } }
        public JObject FoeM { get { return Members.FirstOrDefault(m => (string)m["id"] != MyId); } }
        public bool AmHost { get { return Room != null && (string)Room["host"] == MyId; } }
        public bool InRoom { get { return Room != null; } }
        public string Status { get { return Room == null ? null : (string)Room["status"]; } }
        IEnumerable<JObject> Members { get { return Room != null && Room["members"] is JArray a ? a.OfType<JObject>() : Enumerable.Empty<JObject>(); } }

        // 고를 수 있는 깃발: 가진 깃발 가운데 덱이 맞는 것
        public List<string> Options()
        {
            var me = Net != null ? Net.Me : null;
            return D.Manifest.groups.Where(g => LobbyData.Playable(D, me, g)).ToList();
        }
        // 체험 덱 깃발(기한 안일 때만 — 고르는 줄의 맨 끝에 "체험 덱 · 이름")
        public string TrialGroup { get { var T = LobbyData.Trial(D, Net != null ? Net.Me : null); return T != null ? (string)T["group"] : null; } }
        public string TrialName { get { var T = LobbyData.Trial(D, Net != null ? Net.Me : null); return T != null ? (string)T["name"] : null; } }
        public bool PickDefault(string want, bool trial = false)
        {
            var ops = Options(); string tg = TrialGroup;
            if (trial && tg != null && (want == null || want == tg)) { Flag = tg; Trial = true; return true; }
            if (Trial && tg != null && tg == Flag && (want == null || want == Flag)) return true;
            var g = ops.Contains(want) ? want : ops.Contains(Flag) ? Flag : ops.FirstOrDefault();
            if (g == null) { if (tg != null) { Flag = tg; Trial = true; return true; } return false; }
            Flag = g; Trial = false; return true;
        }
        public bool HasPick { get { return Options().Count > 0 || TrialGroup != null; } }

        // 덱 점수와 평가(S~D) — 그 깃발 기본 덱에 견준 세기(js Rooms.tier)
        static readonly (double r, string t)[] Tiers = { (1.25, "S"), (1.12, "A"), (0.95, "B"), (0.8, "C"), (0, "D") };
        public int Score(string g, bool trial = false) { return Grades.DeckScore(D, trial ? LobbyData.TrialCards(D, Net.Me) : LobbyData.Cards(D, Net.Me, g)).total; }
        public string Tier(string g, int? score)
        {
            if (g == null || score == null || !D.STARTER_DECKS.ContainsKey(g)) return "";
            double r = score.Value / (double)Math.Max(1, Grades.DeckScore(D, D.STARTER_DECKS[g]).total);
            return Tiers.First(t => r >= t.r).t;
        }

        Task<NetResult> Api(string a, JObject b = null)
        {
            b = b ?? new JObject(); b["a"] = a;
            return Net.Req("POST", "/api/room", b);
        }

        // ── 방 목록 ──
        public async Task Refresh()
        {
            var r = await Api("list");
            if (!r.ok) { ListErr = r.msg ?? "방 목록을 받지 못했습니다."; Fire(); return; }
            ListErr = null;
            List = r.j["rooms"] is JArray a ? a.OfType<JObject>().ToList() : new List<JObject>();
            Total = r.j.Value<int?>("total") ?? List.Count;
            var mine = (string)r.j["mine"];
            if (mine != null && Room == null && !Busy)
            {
                // 다른 화면에 다녀온 뒤 · 다시 켠 뒤: 있던 방으로 돌아간다(대전 중이면 그 판에 다시 붙는다)
                var j = await Api("join", new JObject { ["id"] = mine, ["flag"] = Flag, ["trial"] = Trial });
                if (j.ok && j.j["room"] is JObject room) { Enter(room); return; }
            }
            Fire();
        }

        public async Task<string> Create(string title, string pw, bool showFlag)
        {
            if (Busy) return null;
            Busy = true;
            var r = await Api("create", new JObject { ["title"] = title, ["pw"] = pw ?? "", ["showFlag"] = showFlag, ["flag"] = Flag, ["trial"] = Trial });
            Busy = false;
            if (!r.ok || !(r.j["room"] is JObject room)) return r.msg ?? "방을 만들지 못했습니다.";
            Enter(room); return null;
        }

        // 들어가기: 성공이면 null · 비밀번호가 필요하면 needPw
        public async Task<(string msg, bool needPw)> Join(string id, string pw = null)
        {
            var row = List.FirstOrDefault(x => (string)x["id"] == id);
            if (row != null && (string)row["status"] == "play") return ("대전 중인 방입니다.", false);
            if (row != null && (int)row["n"] >= (int)row["max"]) return ("방이 가득 찼습니다.", false);
            if (Busy) return ("", false);
            Busy = true;
            var b = new JObject { ["id"] = id, ["flag"] = Flag, ["trial"] = Trial }; if (pw != null) b["pw"] = pw;
            var r = await Api("join", b);
            Busy = false;
            if (r.ok && r.j["room"] is JObject room) { Enter(room); return (null, false); }
            bool need = r.j != null && r.j.Value<bool?>("needPw") == true;
            if (!need) _ = Refresh();
            return (r.msg ?? "들어가지 못했습니다.", need);
        }

        // 빠른 입장: 들어갔으면 null · 열린 방이 없으면 "none"
        public async Task<string> Quick()
        {
            if (Busy) return "";
            Busy = true;
            var r = await Api("quick", new JObject { ["flag"] = Flag, ["trial"] = Trial });
            Busy = false;
            if (r.ok && r.j["room"] is JObject room) { Enter(room); return null; }
            if (r.ok && r.j.Value<bool?>("none") == true) return "none";
            return r.msg ?? "들어가지 못했습니다.";
        }

        void Enter(JObject room)
        {
            Room = room; Starting = false; lastMatch = null;
            var me = MeM; if (me != null && me["flag"] != null && me["flag"].Type == JTokenType.String) { Flag = (string)me["flag"]; Trial = me.Value<bool?>("trial") == true; }
            Loop();
            Check();
            Fire();
        }

        // ── 방 소식 ──
        async void Loop()
        {
            int g = ++gen, fails = 0;
            while (g == gen && Room != null)
            {
                NetResult r;
                try { r = await Api("poll", new JObject { ["ver"] = (int?)Room["ver"] ?? 0 }); }
                catch (Exception e) { r = NetResult.Fail(e.Message, true); }
                if (g != gen || Room == null) return;
                if (r.ok && r.j["room"] is JObject room) { fails = 0; Apply(room); continue; }
                if (r.j != null && r.j["gone"] != null) { Gone((string)r.j["gone"]); return; }
                if (++fails >= 10) { Gone("net"); return; }
                await Task.Delay(1500);
            }
        }

        void Apply(JObject room)
        {
            if (room == null || Room == null || (string)room["id"] != (string)Room["id"] || ((int?)room["ver"] ?? 0) < ((int?)Room["ver"] ?? 0)) return;
            Room = room;
            var me = MeM; if (me != null && me["flag"] != null && me["flag"].Type == JTokenType.String) { Flag = (string)me["flag"]; Trial = me.Value<bool?>("trial") == true; }
            Check();
            Fire();
        }

        // 방이 대전 중이 되면 두 사람 모두 그 판에 붙는다
        void Check()
        {
            var me = MeM;
            string m = Room != null && Room["match"] != null && Room["match"].Type == JTokenType.String ? (string)Room["match"] : null;
            if (Status == "play" && m != null && me != null && me.Value<bool?>("inGame") == true && m != lastMatch)
            {
                lastMatch = m; Starting = false;
                MatchReady?.Invoke(m);
            }
            if (Status == "wait") Starting = false;
        }

        void Gone(string why)
        {
            gen++; Room = null; Starting = false;
            string msg = why == "kick" ? "방장이 내보냈습니다." : why == "drop" ? "오래 응답이 없어 방에서 나왔습니다." : why == "net" ? "서버에 닿지 않아 방에서 나왔습니다." : "";
            Out?.Invoke(msg);
            Fire();
        }

        public async Task Act(string a, JObject b = null)
        {
            var r = await Api(a, b);
            if (r.ok && r.j["room"] is JObject room) Apply(room);
            else if (r.j != null && r.j["gone"] != null) Gone((string)r.j["gone"]);
            else if (!r.ok && !string.IsNullOrEmpty(r.msg)) Toast?.Invoke(r.msg);
        }

        public Task SetFlag(string g, bool trial = false) { Flag = g; Trial = trial; Fire(); return Act("flag", new JObject { ["flag"] = g, ["trial"] = trial }); }
        public Task Ready(bool v) { return Act("ready", new JObject { ["v"] = v }); }
        public Task Chat(string text) { return string.IsNullOrWhiteSpace(text) ? Task.CompletedTask : Act("chat", new JObject { ["text"] = text }); }
        public Task Kick() { return Act("kick"); }
        public async Task Start()
        {
            if (Starting || !AmHost) return;
            Starting = true; Fire();
            await Act("start");
            if (Status != "play") Starting = false;
            Fire();
        }

        public async Task Leave()
        {
            gen++;
            bool had = Room != null; Room = null; Starting = false;
            if (had) await Api("leave");
            Fire();
        }

        // 화면이 사라질 때(장면 내림): 서버에 알리지 않고 방 소식만 멈춘다
        public void Stop() { gen++; Room = null; Starting = false; }

        // 대전 화면에서 돌아왔다(fail = 판을 열지 못함 — 방 전체를 대기로)
        public async Task Back(bool fail = false)
        {
            if (Room == null) return;
            var r = await Api("back", fail ? new JObject { ["fail"] = true } : null);
            if (r.ok && r.j["room"] is JObject room) Apply(room);
            else if (r.j != null && r.j["gone"] != null) Gone((string)r.j["gone"]);
        }

        // 채팅 줄(새것부터 마지막 n줄)
        public List<JObject> ChatLines(int n) { var a = Room != null ? Room["chat"] as JArray : null; return a == null ? new List<JObject>() : a.OfType<JObject>().Skip(Math.Max(0, a.Count - n)).ToList(); }

        void Fire() { Changed?.Invoke(); }
    }
}
