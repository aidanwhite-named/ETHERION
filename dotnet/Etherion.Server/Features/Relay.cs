using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Server.Api;
using Etherion.Server.Core;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/relay.js 그대로 — 온라인 대전 중계: 두 기기가 둔 수를 차례대로 상대에게 건넨다. 메모리에만(서버를 다시 켜면 사라진다).
    //   POST /api/relay { a: open · join · send · recv(롱폴) · kick · close } — 로그인 뒤, api 한도 밖(relayOpen · relayJoin · relayMsg 한도)
    public sealed class Relay
    {
        // RELAY (relay.js 17–27)
        public const int Max = 500, HoldMs = 20000, GoneMs = 60000, Keep = 400, Bytes = 64000, SideBytes = 300000, PerUser = 2;
        public const double AllBytes = 48e6;
        public const string Abc = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";   // js/online.js ROOM_ABC와 같다

        sealed class Msg { public long N; public JToken M; public int Z; }
        sealed class Side
        {
            public string Uid, Key;
            public List<Msg> Q = new List<Msg>();
            public long Qb, N, S, Seen;
            public bool Closed, Kicked;
            public Hold Wait;
        }
        sealed class Chan { public long At; public Side[] Sides = new Side[2]; public List<Side> Out = new List<Side>(); public string Only; }

        readonly EtherionServer _s;
        readonly OrderedMap<string, Chan> _chans = new OrderedMap<string, Chan>();   // code → 중계
        long _total;   // 서버 전체에 쌓인 크기

        public Relay(EtherionServer s) { _s = s; }

        long Now { get { return _s.Now; } }
        public int Count { get { return _chans.Count; } }
        public long TotalBytes { get { return _total; } }

        Side NewSide(string uid) { return new Side { Uid = uid, Key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), Seen = Now }; }
        void ShiftQ(Side S) { var x = S.Q[0]; S.Q.RemoveAt(0); S.Qb -= x.Z; _total -= x.Z; }
        void Empty(Side S) { while (S.Q.Count > 0) ShiftQ(S); }
        static void Wake(Side S) { if (S.Wait != null) { var w = S.Wait; S.Wait = null; w.Done(); } }

        void Drop(string code)
        {
            Chan ch; if (!_chans.TryGetValue(code, out ch)) return;
            foreach (var x in ch.Sides.Concat(ch.Out)) if (x != null) { x.Closed = true; Empty(x); Wake(x); }
            _chans.Remove(code);
        }

        static JObject Fail(string msg, string flag = null)
        {
            var o = new JObject { ["ok"] = false, ["msg"] = msg };
            if (flag != null) o[flag] = true;
            return o;
        }

        string NewCode()
        {
            for (;;)
            {
                var sb = new System.Text.StringBuilder(5);
                foreach (var b in RandomNumberGenerator.GetBytes(5)) sb.Append(Abc[b % Abc.Length]);
                var c = sb.ToString();
                if (!_chans.ContainsKey(c)) return c;
            }
        }

        static string StrOr(JObject b, string k) { var t = b[k]; return JsValue.Truthy(t) ? JsValue.Str(t) : ""; }

        void Find(JObject b, out Chan ch, out int i, out Side S)
        {
            ch = null; i = -1; S = null;
            Chan c; string key = StrOr(b, "key");
            if (!_chans.TryGetValue(StrOr(b, "code"), out c) || key.Length == 0) return;
            for (int k = 0; k < 2; k++) if (c.Sides[k] != null && c.Sides[k].Key == key) { ch = c; i = k; S = c.Sides[k]; return; }
            var o = c.Out.FirstOrDefault(x => x.Key == key);
            if (o != null) { ch = c; i = -1; S = o; }
        }

        // 상대가 끊겼나: 닫음 · 내보내짐 · 오래 소식 없음 (아직 들어오지 않은 상대는 끊긴 것이 아니다)
        bool GoneFor(Chan ch, int i, Side S)
        {
            if (S.Kicked || S.Closed) return true;
            var o = i >= 0 ? ch.Sides[1 - i] : null;
            return o != null && (o.Closed || Now - o.Seen > GoneMs);
        }

        JArray Take(Side S, double n)
        {
            while (S.Q.Count > 0 && S.Q[0].N <= n) ShiftQ(S);   // 받았다고 알린 것은 버린다
            var a = new JArray();
            foreach (var x in S.Q) a.Add(new JObject { ["n"] = x.N, ["m"] = x.M });
            return a;
        }

        ApiResult Recv(JObject b, CancellationToken aborted)
        {
            Chan ch; int i; Side S; Find(b, out ch, out i, out S);
            if (S == null) return ApiResult.Ok(new JObject { ["ok"] = true, ["ms"] = new JArray(), ["gone"] = true });
            double n = JsValue.NumOr0(b["n"]);
            S.Seen = Now;
            var now = Take(S, n);
            if (now.Count > 0 || GoneFor(ch, i, S)) return ApiResult.Ok(new JObject { ["ok"] = true, ["ms"] = now, ["gone"] = GoneFor(ch, i, S) && now.Count == 0 });
            Wake(S);   // 앞서 붙잡힌 recv가 있으면 먼저 돌려보낸다
            Hold h = null;
            h = _s.Streams.Begin(S.Uid, () =>
            {
                S.Seen = Now; if (S.Wait == h) S.Wait = null;
                var ms = Take(S, n);
                return new JObject { ["ok"] = true, ["ms"] = ms, ["gone"] = ms.Count == 0 && GoneFor(ch, i, S) };
            });
            S.Wait = h;
            return _s.Streams.Wait(h, HoldMs, () => h.Done(), () => { if (S.Wait == h) S.Wait = null; }, aborted);
        }

        public ApiResult Handle(JObject u, JToken body, CancellationToken aborted)
        {
            if (u == null) return ApiResult.Ok(Fail("모험가가 없습니다."));
            var b = body as JObject ?? new JObject();
            string a = StrOr(b, "a"), uid = JsValue.Str(u["id"]);
            var L = _s.Limits;
            if (a == "open")
            {
                if (L.Limited("relayOpen", uid)) return ApiResult.Ok(Fail("대전을 너무 자주 열었습니다. 잠시 뒤에 다시 해 주세요."));
                if (_chans.Count >= Max) return ApiResult.Ok(Fail("서버가 붐빕니다. 잠시 뒤에 다시 해 주세요."));
                L.Hit("relayOpen", uid);
                {   // 한 사람이 열어 둘 번호는 perUser개 — 오래된 것부터 닫는다
                    var mine = _chans.Where(kv => kv.Value.Sides[0].Uid == uid).ToList();
                    JsSort.Stable(mine, (x, y) => x.Value.At.CompareTo(y.Value.At));
                    foreach (var kv in mine.Take(Math.Max(0, mine.Count - PerUser + 1)).ToList()) Drop(kv.Key);
                }
                string code = NewCode(); var S = NewSide(uid);
                var ch = new Chan { At = Now }; ch.Sides[0] = S;
                _chans[code] = ch;
                return ApiResult.Ok(new JObject { ["ok"] = true, ["code"] = code, ["key"] = S.Key });
            }
            if (a == "join")
            {
                if (L.Limited("relayJoin", uid)) return ApiResult.Ok(Fail("너무 자주 들어가려 했습니다. 잠시 뒤에 다시 해 주세요."));
                L.Hit("relayJoin", uid);
                Chan ch;
                if (!_chans.TryGetValue(JsValue.Upper(StrOr(b, "code")), out ch) || ch.Sides[0].Closed) return ApiResult.Ok(Fail("그 번호의 방이 없습니다.", "none"));
                if (ch.Only != null && ch.Only != uid) return ApiResult.Ok(Fail("이 방의 도전자가 아닙니다.", "none"));   // 방에서 연 대전: 그 방의 도전자만 (Restrict)
                if (ch.Sides[1] != null) return ApiResult.Ok(Fail("이 방에는 이미 상대가 있습니다.", "full"));
                var S = NewSide(uid); ch.Sides[1] = S;
                return ApiResult.Ok(new JObject { ["ok"] = true, ["key"] = S.Key });
            }
            if (L.Limited("relayMsg", uid)) return ApiResult.Ok(Fail("요청이 너무 잦습니다.", "retry"));
            L.Hit("relayMsg", uid);
            if (a == "recv") return Recv(b, aborted);
            {
                Chan ch; int i; Side S; Find(b, out ch, out i, out S);
                if (a == "send")
                {
                    if (S == null || i < 0 || GoneFor(ch, i, S)) return ApiResult.Ok(Fail("상대와 연결이 끊어졌습니다.", "gone"));
                    var o = ch.Sides[1 - i]; if (o == null) return ApiResult.Ok(Fail("상대가 아직 없습니다.", "gone"));
                    double s = Math.Floor(JsValue.NumOr0(b["s"]));
                    S.Seen = Now;
                    if (s <= S.S) return ApiResult.Ok(new JObject { ["ok"] = true });   // 이미 받은 것(다시 보냄)
                    var m = b["m"];
                    int size;
                    if (m == null || m.Type == JTokenType.Undefined) size = int.MaxValue;   // JSON.stringify(undefined).length → TypeError → Infinity
                    else size = JsJson.Stringify(m).Length;
                    if (!JsValue.Truthy(m) || !(m is JObject || m is JArray) || size > Bytes) return ApiResult.Ok(Fail("보낼 수 없는 메시지입니다."));
                    if (o.Q.Count >= Keep || o.Qb + size > SideBytes) return ApiResult.Ok(Fail("상대가 받지 않고 있습니다.", "retry"));
                    if (_total + size > AllBytes) return ApiResult.Ok(Fail("서버가 붐빕니다. 잠시 뒤에 다시 해 주세요.", "retry"));
                    S.S = (long)s; o.Q.Add(new Msg { N = ++o.N, M = m, Z = size }); o.Qb += size; _total += size; Wake(o);
                    return ApiResult.Ok(new JObject { ["ok"] = true });
                }
                if (a == "kick")
                {
                    if (S == null || i != 0) return ApiResult.Ok(new JObject { ["ok"] = true });
                    var o = ch.Sides[1];
                    if (o != null) { o.Kicked = true; ch.Sides[1] = null; ch.Out.Add(o); Wake(o); }
                    return ApiResult.Ok(new JObject { ["ok"] = true });
                }
                if (a == "close")
                {
                    if (S == null) return ApiResult.Ok(new JObject { ["ok"] = true });
                    S.Closed = true; Wake(S);
                    var o = i >= 0 ? ch.Sides[1 - i] : null; if (o != null) Wake(o);
                    return ApiResult.Ok(new JObject { ["ok"] = true });
                }
            }
            return ApiResult.Ok(Fail("모르는 중계 요청입니다."));
        }

        // 둘 다 닫았거나 · 둘 다 오래 소식이 없는 중계는 지운다 (10초마다)
        public void Sweep()
        {
            long now = Now;
            foreach (var kv in _chans.ToList())
            {
                var ch = kv.Value;
                if (!_chans.ContainsKey(kv.Key)) continue;
                bool live = ch.Sides.Any(x => x != null && !x.Closed && now - x.Seen < GoneMs * 2);
                if (!live) { Drop(kv.Key); continue; }
                ch.Out = ch.Out.Where(x => { if (now - x.Seen < GoneMs) return true; Empty(x); return false; }).ToList();
            }
        }

        // 방(Rooms start)에서 연 대전: 그 번호에는 그 방의 도전자만 들어온다. 방장이 연 번호가 아니면 false. 먼저 끼어든 다른 사람은 내보낸다
        public bool Restrict(string code, string hostUid, string foeUid)
        {
            Chan ch;
            if (!_chans.TryGetValue(code ?? "", out ch) || ch.Sides[0].Uid != hostUid || ch.Sides[0].Closed) return false;
            ch.Only = foeUid;
            var o = ch.Sides[1];
            if (o != null && o.Uid != foeUid) { o.Kicked = true; ch.Sides[1] = null; ch.Out.Add(o); Wake(o); }
            return true;
        }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.NoApiLimit, "/api/relay", "POST", r => Handle(r.Sess.U, r.Body, r.Ctx.RequestAborted));
        }
    }
}
