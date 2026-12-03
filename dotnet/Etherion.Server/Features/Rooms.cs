using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Server.Api;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // 서버가 갖는 판(server/match.js)을 방이 여는 자리 — Task 18은 이 틀만, 진짜 판은 뒤 Task(서버 판)가 채운다.
    //   Create(a, c, opts) → { id } 또는 { msg } (match.js create와 같은 꼴) · Forget(uid): 그 사람의 판을 잊음
    public interface IMatchHost
    {
        Task<JObject> Create(JObject a, JObject c, JObject opts);
        void Forget(string uid);
    }

    // ※ 임시: 서버 판이 아직 없다 — 늘 Node match.create의 실패 꼴 { msg: "판을 시작하지 못했습니다." } (방은 "시작" 실패로 답함)
    public sealed class NoMatchHost : IMatchHost
    {
        public const string MsgFail = "판을 시작하지 못했습니다.";
        public Task<JObject> Create(JObject a, JObject c, JObject opts) { return Task.FromResult(new JObject { ["msg"] = MsgFail }); }
        public void Forget(string uid) { }
    }

    // server/rooms.js 그대로 — 온라인 대전 방: 목록 · 만들기 · 입장 · 준비 · 채팅 · 내보내기 · 시작 · 돌아오기 (메모리에만, long-poll)
    //   POST /api/room { a, … } — 로그인 뒤, api 한도 안
    public sealed class Rooms
    {
        // ROOM (rooms.js 26–37)
        public const int Max = 200, TitleMax = 24, PwMax = 32, ChatMax = 200, ChatKeep = 60, HoldMs = 20000, IdleMs = 45000, PlayMs = 90000, StartMs = 60000;
        public const long OldMs = 6 * 3600000L;

        public sealed class Member
        {
            public string Id, Flag;
            public int Lv, W, L, Score;
            public bool Admin, Guest, Trial, Ready, InGame;
            public long Seen;
        }
        public sealed class Room
        {
            public string Id, Title, Pw, Host, Status = "wait", Peer, Match;
            public bool ShowFlag, Busy;
            public List<Member> Members = new List<Member>();
            public List<JObject> Chat = new List<JObject>();
            public long ChatN, Ver = 1, At, StartAt;
            public HashSet<string> Banned = new HashSet<string>();
            public WaitList Waiters = new WaitList();
        }
        sealed class Gone { public string Why; public long At; }
        sealed class Flag { public string Msg, Id; public bool Trial; public int Score; }

        readonly EtherionServer _s;
        readonly Relay _relay;
        readonly IMatchHost _match;
        readonly OrderedMap<string, Room> _rooms = new OrderedMap<string, Room>();   // id → 방
        readonly Dictionary<string, string> _where = new Dictionary<string, string>();   // uid → 방 id
        readonly OrderedMap<string, Gone> _gone = new OrderedMap<string, Gone>();   // uid → 내보내진 까닭

        public Rooms(EtherionServer s, Relay relay, IMatchHost match) { _s = s; _relay = relay; _match = match; }

        long Now { get { return _s.Now; } }
        IMetaRules Meta { get { return _s.Meta; } }
        public int Count { get { return _rooms.Count; } }

        // ---------- 글 다듬기 ----------
        // [\u0000-\u001f\u007f\u200b-\u200f\u2028-\u202f\ufeff] — 제어 글자 · 보이지 않는 글자 · 글 방향 뒤집기
        public static bool IsCtrl(char c) { return c <= '\u001f' || c == '\u007f' || (c >= '\u200b' && c <= '\u200f') || (c >= '\u2028' && c <= '\u202f') || c == '\ufeff'; }

        public static string Clean(JToken s, int n)
        {
            string t = s == null || s.Type == JTokenType.Null || s.Type == JTokenType.Undefined ? "" : JsValue.Str(s);
            var a = t.ToCharArray();
            for (int i = 0; i < a.Length; i++) if (IsCtrl(a[i])) a[i] = ' ';
            return JsValue.Slice(JsValue.Trim(JsValue.Collapse(new string(a))), n);
        }

        string NewId() { string id; do id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)); while (_rooms.ContainsKey(id)); return id; }

        // ---------- 모험가 · 깃발 ----------
        static int Floor0(JToken t) { double d = Math.Floor(JsValue.NumOr0(t)); return (int)Math.Max(0, d); }

        Member Profile(JObject u)
        {
            var s = u["stats"] as JObject ?? new JObject();
            return new Member
            {
                Id = JsValue.Str(u["id"]), Lv = Meta.LevelOf(Math.Max(0, Math.Floor(JsValue.NumOr0(u["xp"])))),
                W = Floor0(s["w"]), L = Floor0(s["l"]), Admin = JsValue.Truthy(u["admin"]), Guest = JsValue.Truthy(u["guest"])
            };
        }

        static OrderedMap<string, int> CardsOf(JToken cards)
        {
            var m = new OrderedMap<string, int>();
            if (cards is JObject o) foreach (var p in JsJson.KeyOrder(o)) { double k = JsValue.Num(p.Value); if (!double.IsNaN(k)) m[p.Name] = (int)k; }
            return m;
        }

        int DeckScore(JToken cards) { return Grades.DeckScore(_s.Data, CardsOf(cards)).total; }

        // 고른 깃발: 가진 깃발이고 저장한 덱이 있어야 한다. trial = 친구 초대 체험 덱
        Flag FlagOf(JObject u, JToken flagTok, bool trial)
        {
            string flag = JsValue.Truthy(flagTok) ? JsValue.Str(flagTok) : "";
            if (!_s.Data.T.GROUPS.ContainsKey(flag)) return new Flag { Msg = "없는 깃발입니다." };
            if (trial)
            {
                var T = Meta.TrialDeckOf(u);
                if (T == null || JsValue.Str(T["group"]) != flag) return new Flag { Msg = "체험 기간이 끝났습니다." };
                return new Flag { Id = flag, Trial = true, Score = DeckScore(T["cards"]) };
            }
            if (!Meta.OwnsGroup(u, flag)) return new Flag { Msg = "보유하지 않은 깃발입니다." };
            if (!Meta.DeckPlayable(u, flag)) return new Flag { Msg = "저장된 덱이 있어야 대전할 수 있습니다." };
            return new Flag { Id = flag, Trial = false, Score = DeckScore(Meta.Deck(u, flag)["cards"]) };
        }

        Member NewMember(JObject u, Flag f)
        {
            var m = Profile(u);
            m.Flag = f.Id; m.Trial = f.Trial; m.Score = f.Score; m.Ready = false; m.InGame = false; m.Seen = Now;
            return m;
        }

        // ---------- 알림 ----------
        void Bump(Room room) { room.Ver++; room.Waiters.WakeAll(); }

        void Say(Room room, string text, string from = null)
        {
            room.Chat.Add(new JObject { ["n"] = ++room.ChatN, ["from"] = JsValue.S(from), ["text"] = text, ["at"] = Now });
            if (room.Chat.Count > ChatKeep) room.Chat.RemoveRange(0, room.Chat.Count - ChatKeep);
        }

        // 내가 보는 방: 깃발 비공개 방은 대전이 시작되기 전까지 상대의 깃발 · 덱 점수를 가린다. peer 코드는 대전 중에만
        public JObject View(Room room, string uid)
        {
            bool hide = !room.ShowFlag && room.Status == "wait";
            var members = new JArray();
            foreach (var m in room.Members)
            {
                bool other = hide && m.Id != uid;
                var o = new JObject
                {
                    ["id"] = m.Id, ["lv"] = m.Lv, ["w"] = m.W, ["l"] = m.L, ["admin"] = m.Admin, ["guest"] = m.Guest, ["ready"] = m.Ready, ["inGame"] = m.InGame,
                    ["host"] = m.Id == room.Host, ["flag"] = other ? JValue.CreateNull() : JsValue.S(m.Flag), ["score"] = other ? JValue.CreateNull() : new JValue(m.Score)
                };
                if (m.Id == uid) o["trial"] = m.Trial;
                members.Add(o);
            }
            var chat = new JArray();
            foreach (var c in room.Chat.Skip(Math.Max(0, room.Chat.Count - ChatKeep))) chat.Add(c.DeepClone());
            bool play = room.Status == "play";
            return new JObject
            {
                ["id"] = room.Id, ["title"] = room.Title, ["lock"] = room.Pw != null, ["showFlag"] = room.ShowFlag, ["status"] = room.Status, ["host"] = room.Host,
                ["ver"] = room.Ver, ["max"] = 2, ["members"] = members, ["chat"] = chat,
                ["peer"] = play ? JsValue.S(room.Peer) : JValue.CreateNull(), ["match"] = play ? JsValue.S(room.Match) : JValue.CreateNull(), ["startAt"] = room.StartAt
            };
        }

        JObject ListRow(Room room)
        {
            var h = room.Members.FirstOrDefault(m => m.Id == room.Host) ?? room.Members.FirstOrDefault();
            return new JObject
            {
                ["id"] = room.Id, ["title"] = room.Title, ["lock"] = room.Pw != null, ["status"] = room.Status, ["n"] = room.Members.Count, ["max"] = 2,
                ["showFlag"] = room.ShowFlag, ["host"] = h != null ? new JObject { ["id"] = h.Id, ["lv"] = h.Lv } : (JToken)JValue.CreateNull(),
                ["flag"] = room.ShowFlag && h != null ? JsValue.S(h.Flag) : JValue.CreateNull(), ["at"] = room.At
            };
        }

        // ---------- 방에서 빼기 ----------
        void Drop(Room room, string uid, string why)
        {
            int i = room.Members.FindIndex(m => m.Id == uid); if (i < 0) return;
            room.Members.RemoveAt(i); _where.Remove(uid);
            if (why != "left") _gone[uid] = new Gone { Why = why, At = Now };
            room.Waiters.WakeUid(uid);   // 그 사람의 long-poll은 바로 끝낸다
            if (room.Members.Count == 0) { _rooms.Remove(room.Id); room.Waiters.Clear(); _s.Log.Log("방", "닫힘 「" + room.Title + "」"); return; }
            Say(room, why == "kick" ? uid + " 님을 내보냈습니다." : why == "drop" ? uid + " 님의 연결이 끊어졌습니다." : uid + " 님이 나갔습니다.");
            if (room.Host == uid) { room.Host = room.Members[0].Id; Say(room, room.Host + " 님이 방장이 되었습니다."); }
            Settle(room);
            Bump(room);
        }

        // 대전 중이던 방: 남은 사람이 모두 방 화면으로 돌아왔으면 대기로
        static void Settle(Room room)
        {
            if (room.Status != "play" || room.Members.Any(m => m.InGame)) return;
            room.Status = "wait"; room.Peer = null; room.Match = null; room.StartAt = 0;
            foreach (var m in room.Members) m.Ready = false;
        }

        void LeaveAll(string uid)
        {
            string id; Room room = null;
            if (_where.TryGetValue(uid, out id)) _rooms.TryGetValue(id, out room);
            if (room != null) Drop(room, uid, "left"); else _where.Remove(uid);
        }

        // ---------- 요청 ----------
        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static JObject Ok(JObject room) { return new JObject { ["ok"] = true, ["room"] = room }; }

        Room RoomOf(string uid)
        {
            string id; Room room;
            if (!_where.TryGetValue(uid, out id) || !_rooms.TryGetValue(id, out room)) return null;
            return room.Members.Any(m => m.Id == uid) ? room : null;
        }

        // 그 사람이 든 방(날것, 읽기만) — 서버 봇이 쓴다
        public Room Peek(string uid) { return RoomOf(uid); }

        // 레벨 · 전적은 물을 때마다 서버 값으로 (판이 끝나면 바뀐다)
        void Refresh(Room room, JObject u)
        {
            string id = JsValue.Str(u["id"]);
            var m = room.Members.FirstOrDefault(x => x.Id == id); if (m == null) return;
            var p = Profile(u);
            m.Lv = p.Lv; m.W = p.W; m.L = p.L;
            m.Seen = Now;
        }

        bool Limited(string kind, string uid) { return _s.Limits.Limited(kind, uid); }
        void Hit(string kind, string uid) { _s.Limits.Hit(kind, uid); }

        JObject Create(JObject u, JObject b)
        {
            string uid = JsValue.Str(u["id"]);
            if (Limited("roomCreate", uid)) return Fail("방을 너무 자주 만들었습니다. 잠시 뒤에 다시 해 주세요.");
            string title = Clean(b["title"], TitleMax); if (title.Length == 0) title = JsValue.Slice(uid + "의 방", TitleMax);
            var pwT = b["pw"];
            string pw = pwT == null || pwT.Type == JTokenType.Null || pwT.Type == JTokenType.Undefined ? "" : JsValue.Str(pwT);
            if (pw.Length > PwMax) return Fail("비밀번호는 " + PwMax + "자까지입니다.");
            var f = FlagOf(u, b["flag"], JsValue.Truthy(b["trial"])); if (f.Msg != null) return Fail(f.Msg);
            LeaveAll(uid);
            if (_rooms.Count >= Max) return Fail("방이 가득 찼습니다. 잠시 뒤에 다시 해 주세요.");
            Hit("roomCreate", uid);
            var room = new Room
            {
                Id = NewId(), Title = title, Pw = pw.Length > 0 ? Passwords.HashPw(pw) : null,
                ShowFlag = !(b["showFlag"] != null && b["showFlag"].Type == JTokenType.Boolean && !(bool)b["showFlag"]),
                Host = uid, At = Now
            };
            room.Members.Add(NewMember(u, f));
            _rooms[room.Id] = room; _where[uid] = room.Id; _gone.Remove(uid);
            Say(room, "「" + title + "」 방이 열렸습니다. 도전자를 기다립니다.");
            _s.Log.Log("방", "열림 「" + title + "」", uid, room.Pw != null ? "(잠김)" : "", room.ShowFlag ? "" : "(깃발 비공개)");
            return Ok(View(room, uid));
        }

        JObject Enter(JObject u, Room room, Flag f)
        {
            string uid = JsValue.Str(u["id"]);
            LeaveAll(uid);
            if (!_rooms.ContainsKey(room.Id)) return Fail("방이 방금 닫혔습니다.");
            room.Members.Add(NewMember(u, f)); _where[uid] = room.Id; _gone.Remove(uid);
            Say(room, uid + " 님이 들어왔습니다.");
            Bump(room);
            return Ok(View(room, uid));
        }

        static string Joinable(string uid, Room room)
        {
            if (room == null) return "없는 방입니다. 목록을 새로 고쳐 주세요.";
            if (room.Members.Any(m => m.Id == uid)) return null;
            if (room.Banned.Contains(uid)) return "이 방에는 다시 들어갈 수 없습니다.";
            if (room.Status != "wait") return "대전 중인 방입니다.";
            if (room.Members.Count >= 2) return "방이 가득 찼습니다.";
            return null;
        }

        JObject Join(JObject u, JObject b)
        {
            string uid = JsValue.Str(u["id"]);
            if (Limited("roomJoin", uid)) return Fail("입장이 너무 잦습니다. 잠시 뒤에 다시 해 주세요.");
            Hit("roomJoin", uid);
            Room room; _rooms.TryGetValue(JsValue.Truthy(b["id"]) ? JsValue.Str(b["id"]) : "", out room);
            string bad = Joinable(uid, room); if (bad != null) return Fail(bad);
            if (room.Members.Any(m => m.Id == uid)) return Ok(View(room, uid));   // 이미 그 방에 있다(새로 고침)
            if (room.Pw != null)
            {
                if (Limited("roomPw", uid)) return Fail("비밀번호를 여러 번 틀렸습니다. 잠시 뒤에 다시 해 주세요.");
                var p = b["pw"];
                if (p == null || p.Type == JTokenType.Null || p.Type == JTokenType.Undefined || (p.Type == JTokenType.String && (string)p == ""))
                    return new JObject { ["ok"] = false, ["needPw"] = true, ["msg"] = "비밀번호가 필요한 방입니다." };
                if (!Passwords.CheckPw(JsValue.Slice(JsValue.Str(p), PwMax), room.Pw))
                {
                    Hit("roomPw", uid);
                    return new JObject { ["ok"] = false, ["needPw"] = true, ["wrongPw"] = true, ["msg"] = "비밀번호가 맞지 않습니다." };
                }
            }
            var f = FlagOf(u, b["flag"], JsValue.Truthy(b["trial"])); if (f.Msg != null) return Fail(f.Msg);
            return Enter(u, room, f);
        }

        JObject Quick(JObject u, JObject b)
        {
            string uid = JsValue.Str(u["id"]);
            if (Limited("roomJoin", uid)) return Fail("입장이 너무 잦습니다. 잠시 뒤에 다시 해 주세요.");
            Hit("roomJoin", uid);
            var f = FlagOf(u, b["flag"], JsValue.Truthy(b["trial"])); if (f.Msg != null) return Fail(f.Msg);
            var open = _rooms.Select(kv => kv.Value).Where(r => r.Pw == null && r.Status == "wait" && r.Members.Count == 1 && r.Host != uid && !r.Banned.Contains(uid)).ToList();
            JsSort.Stable(open, (x, y) => x.At.CompareTo(y.At));
            if (open.Count == 0) return new JObject { ["ok"] = true, ["none"] = true };
            return Enter(u, open[0], f);
        }

        JObject InRoom(JObject u, Func<Room, Member, JObject> fn)
        {
            string uid = JsValue.Str(u["id"]);
            var room = RoomOf(uid);
            if (room == null) return GoneAnswer(uid);
            Refresh(room, u);
            return fn(room, room.Members.First(m => m.Id == uid));
        }

        JObject GoneAnswer(string uid)
        {
            Gone g; _gone.TryGetValue(uid, out g); _gone.Remove(uid);
            return new JObject { ["ok"] = false, ["gone"] = g != null && !string.IsNullOrEmpty(g.Why) ? g.Why : "left", ["msg"] = "방에 있지 않습니다." };
        }

        ApiResult Act(string a, JObject u, JObject b)
        {
            string uid = JsValue.Str(u["id"]);
            switch (a)
            {
                case "flag":
                    return ApiResult.Ok(InRoom(u, (room, me) =>
                    {
                        if (room.Status != "wait") return Fail("대전 중에는 깃발을 바꿀 수 없습니다.");
                        var f = FlagOf(u, b["flag"], JsValue.Truthy(b["trial"])); if (f.Msg != null) return Fail(f.Msg);
                        me.Flag = f.Id; me.Trial = f.Trial; me.Score = f.Score; me.Ready = false;
                        Bump(room); return Ok(View(room, uid));
                    }));
                case "ready":
                    return ApiResult.Ok(InRoom(u, (room, me) =>
                    {
                        if (room.Status != "wait") return Fail("대전 중입니다.");
                        if (JsValue.Truthy(b["v"])) { var f = FlagOf(u, JsValue.S(me.Flag), me.Trial); if (f.Msg != null) return Fail(f.Msg); me.Score = f.Score; }   // 준비할 때 덱을 한 번 더 본다
                        me.Ready = JsValue.Truthy(b["v"]);
                        Bump(room); return Ok(View(room, uid));
                    }));
                case "chat":
                    return ApiResult.Ok(InRoom(u, (room, me) =>
                    {
                        string text = Clean(b["text"], ChatMax); if (text.Length == 0) return Fail("빈 글입니다.");
                        if (Limited("roomChat", uid)) return Fail("채팅이 너무 잦습니다. 잠깐 쉬었다가 보내 주세요.");
                        Hit("roomChat", uid);
                        Say(room, text, uid);
                        Bump(room); return Ok(View(room, uid));
                    }));
                case "kick":
                    return ApiResult.Ok(InRoom(u, (room, me) =>
                    {
                        if (room.Host != uid) return Fail("방장만 내보낼 수 있습니다.");
                        if (room.Status != "wait") return Fail("대전 중에는 내보낼 수 없습니다.");
                        var t = room.Members.FirstOrDefault(m => m.Id != uid); if (t == null) return Fail("내보낼 상대가 없습니다.");
                        room.Banned.Add(t.Id);
                        Drop(room, t.Id, "kick");
                        _s.Log.Log("방", "내보냄 「" + room.Title + "」", uid, "→", t.Id);
                        return Ok(View(room, uid));
                    }));
                case "leave":
                    LeaveAll(uid); _gone.Remove(uid);
                    return ApiResult.Ok(new JObject { ["ok"] = true });
                case "start":
                {
                    var room0 = RoomOf(uid);
                    if (room0 == null) return ApiResult.Ok(GoneAnswer(uid));
                    Refresh(room0, u);
                    var room = room0;
                    if (room.Host != uid) return ApiResult.Ok(Fail("방장만 시작할 수 있습니다."));
                    if (room.Status != "wait") return ApiResult.Ok(Fail("이미 대전 중입니다."));
                    if (room.Members.Count < 2) return ApiResult.Ok(Fail("상대가 아직 없습니다."));
                    if (room.Members.Any(m => !m.Ready)) return ApiResult.Ok(Fail("두 사람 모두 준비해야 시작할 수 있습니다."));
                    // 연결 번호 없이 시작하면 서버가 두 사람의 저장된 덱으로 판을 만든다. 연결 번호(peer)는 예전 방식(두 기기가 계산 — 시험용 · 보상 없음)
                    if (!JsValue.Truthy(b["peer"]) && _match != null) return StartSrv(uid, room);
                    string peer = JsValue.Truthy(b["peer"]) ? JsValue.Str(b["peer"]) : "";
                    if (!System.Text.RegularExpressions.Regex.IsMatch(peer, "^[A-Z0-9]{5}$")) return ApiResult.Ok(Fail("연결 번호가 올바르지 않습니다."));
                    if (_relay != null) _relay.Restrict(peer, uid, room.Members.First(m => m.Id != uid).Id);   // 그 중계 번호에는 이 방의 도전자만 들어온다
                    room.Status = "play"; room.Peer = peer; room.StartAt = Now;
                    foreach (var m in room.Members) { m.InGame = true; m.Seen = Now; }
                    Say(room, "대전을 시작합니다.");
                    _s.Log.Log("방", "대전 시작 「" + room.Title + "」", string.Join(" vs ", room.Members.Select(m => m.Id)));
                    Bump(room); return ApiResult.Ok(Ok(View(room, uid)));
                }
                case "back":
                    return ApiResult.Ok(InRoom(u, (room, me) =>
                    {
                        if (room.Status != "play") return Ok(View(room, uid));
                        if (JsValue.Truthy(b["fail"]))
                        {   // 연결하지 못함: 방 전체를 대기로 되돌린다
                            foreach (var m in room.Members) m.InGame = false;
                            Say(room, "두 기기를 잇지 못했습니다. 다시 준비해 주세요.");
                        }
                        else if (me.InGame) { me.InGame = false; Say(room, uid + " 님이 방으로 돌아왔습니다."); }
                        Settle(room);
                        Bump(room); return Ok(View(room, uid));
                    }));
                case "ping":
                    return ApiResult.Ok(InRoom(u, (room, me) => new JObject { ["ok"] = true, ["ver"] = room.Ver, ["status"] = room.Status }));
            }
            return null;
        }

        // rooms.js 257–274 startSrv: 서버가 갖는 판을 연다 (match.create는 큐 밖에서 기다린다)
        ApiResult StartSrv(string uid, Room room)
        {
            if (room.Busy) return ApiResult.Ok(Fail("대전을 여는 중입니다."));
            var users = _s.Db.Root["users"] as JObject;
            Func<Member, JObject> side = m =>
            {
                var x = users != null && JsValue.Own(users, m.Id) ? users[m.Id] as JObject : null; if (x == null) return null;
                var f = FlagOf(x, JsValue.S(m.Flag), m.Trial); if (f.Msg != null) return null;
                var T = m.Trial ? Meta.TrialDeckOf(x) : null;
                return new JObject
                {
                    ["uid"] = x["id"].DeepClone(),
                    ["deck"] = new JObject { ["name"] = x["id"].DeepClone(), ["group"] = m.Flag, ["cards"] = JsJson.Parse(JsJson.Stringify(T != null ? T["cards"] : Meta.Deck(x, m.Flag)["cards"])) }
                };
            };
            var host = room.Members.First(m => m.Id == room.Host);
            var foe = room.Members.First(m => m.Id != room.Host);
            var a = side(host); var c = side(foe);
            if (a == null || c == null) return ApiResult.Ok(Fail("저장된 덱을 읽지 못했습니다. 다시 준비해 주세요."));
            room.Busy = true;
            var opts = new JObject
            {
                ["room"] = room.Id, ["trial"] = new JArray(host.Trial, foe.Trial),
                ["rec"] = new JArray(new JObject { ["w"] = host.W, ["l"] = host.L }, new JObject { ["w"] = foe.W, ["l"] = foe.L })
            };
            Task<JObject> t;
            try { t = _match.Create(a, c, opts); }
            catch { room.Busy = false; throw; }
            Func<JObject, JObject> finish = r =>
            {
                room.Busy = false;
                if (r == null || !JsValue.Truthy(r["id"])) return Fail(r != null && JsValue.Truthy(r["msg"]) ? JsValue.Str(r["msg"]) : NoMatchHost.MsgFail);
                if (!_rooms.ContainsKey(room.Id) || room.Status != "wait" || room.Members.Count < 2) { _match.Forget(JsValue.Str(a["uid"])); return Fail("방이 바뀌어 시작하지 못했습니다."); }
                room.Status = "play"; room.Peer = null; room.Match = JsValue.Str(r["id"]); room.StartAt = Now;
                foreach (var m in room.Members) { m.InGame = true; m.Seen = Now; }
                Say(room, "대전을 시작합니다.");
                _s.Log.Log("방", "대전 시작 「" + room.Title + "」", string.Join(" vs ", room.Members.Select(m => m.Id)));
                Bump(room); return Ok(View(room, uid));
            };
            if (t.IsCompleted) { JObject r; try { r = t.Result; } catch { room.Busy = false; throw; } return ApiResult.Ok(finish(r)); }
            return ApiResult.Wait(async () =>
            {
                JObject r;
                try { r = await t.ConfigureAwait(false); }
                catch { await _s.Serial.Run(() => { room.Busy = false; }); throw; }
                return await _s.Serial.Run(() => ApiResult.Ok(finish(r)));
            });
        }

        // long-poll: 방이 바뀌었으면 바로, 아니면 바뀔 때까지(최대 HoldMs) 기다린다
        ApiResult Poll(JObject u, JObject b, CancellationToken aborted)
        {
            string uid = JsValue.Str(u["id"]);
            double ver = JsValue.NumOr0(b["ver"]);
            var first = InRoom(u, (r, me) => r.Ver != ver ? Ok(View(r, uid)) : null);
            if (first != null) return ApiResult.Ok(first);
            var room = RoomOf(uid);
            Hold h = null;
            h = _s.Streams.Begin(uid, () =>
            {
                var now = RoomOf(uid);
                if (now == null || now.Id != room.Id) return GoneAnswer(uid);
                var me = now.Members.FirstOrDefault(m => m.Id == uid); if (me != null) me.Seen = Now;
                return Ok(View(now, uid));
            });
            room.Waiters.Add(h);
            return _s.Streams.Wait(h, HoldMs, () => { room.Waiters.Remove(h); h.Done(); }, () => room.Waiters.Remove(h), aborted);
        }

        public ApiResult Handle(JObject u, JToken body, CancellationToken aborted)
        {
            if (u == null) return ApiResult.Ok(Fail("모험가가 없습니다."));
            var b = body as JObject ?? new JObject();
            string a = JsValue.Truthy(b["a"]) ? JsValue.Str(b["a"]) : "";
            string uid = JsValue.Str(u["id"]);
            if (a == "list")
            {
                var mine = RoomOf(uid);
                var all = _rooms.Select(kv => kv.Value).ToList();
                JsSort.Stable(all, (x, y) => x.Status == y.Status ? Math.Sign(y.At - x.At) : x.Status == "wait" ? -1 : 1);
                var arr = new JArray(); foreach (var r in all.Take(100)) arr.Add(ListRow(r));
                return ApiResult.Ok(new JObject { ["ok"] = true, ["rooms"] = arr, ["mine"] = mine != null ? new JValue(mine.Id) : JValue.CreateNull(), ["total"] = _rooms.Count });
            }
            if (a == "create") return ApiResult.Ok(Create(u, b));
            if (a == "join") return ApiResult.Ok(Join(u, b));
            if (a == "quick") return ApiResult.Ok(Quick(u, b));
            if (a == "poll") return Poll(u, b, aborted);
            var act = Act(a, u, b);
            if (act != null) return act;
            return ApiResult.Ok(Fail("모르는 방 요청입니다."));
        }

        // 응답 없는 사람 · 너무 오래된 방 정리 (5초마다)
        public void Sweep()
        {
            long now = Now;
            foreach (var room in _rooms.Select(kv => kv.Value).ToList())
            {
                if (now - room.At > OldMs && room.Status == "wait") { foreach (var m in room.Members.ToList()) Drop(room, m.Id, "drop"); continue; }
                foreach (var m in room.Members.ToList()) if (now - m.Seen > (m.InGame ? PlayMs : IdleMs)) Drop(room, m.Id, "drop");
            }
            foreach (var kv in _gone.ToList()) if (now - kv.Value.At > 10 * 60000) _gone.Remove(kv.Key);
        }

        // 계정을 지우거나 로그인이 모두 끊기면 방에서도 뺀다
        public void Forget(string uid) { LeaveAll(uid); _gone.Remove(uid); }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.Session, "/api/room", "POST", r => Handle(r.Sess.U, r.Body, r.Ctx.RequestAborted));
        }
    }
}
