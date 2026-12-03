using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Etherion.Server.Json;

namespace Etherion.Server.Core
{
    // 요청 횟수 제한 (server.js 155–195): LIMITS + AUTH_LIMITS(auth.js) + ROOM_LIMITS(rooms.js) + MATCH_LIMITS(match.js) + LOBBY_LIMITS(lobby.js) + RELAY_LIMITS(relay.js)
    //   미끄러지는 창: 종류:열쇠마다 친 때 목록, ms 안의 것이 n개 이상이면 막힘. 열쇠가 "local"(프록시 없이 이 컴퓨터)이고 local이 있으면 그 수.
    public sealed class Limits
    {
        public sealed class Rule
        {
            public int N; public double Ms; public int? Local;
            public Rule(int n, double ms, int? local = null) { N = n; Ms = ms; Local = local; }
        }

        // 숫자 · 차례 모두 Node 그대로 (Object.assign 차례)
        public static List<KeyValuePair<string, Rule>> NodeTable()
        {
            var t = new List<KeyValuePair<string, Rule>>();
            void A(string k, int n, double ms, int? local = null) { t.Add(new KeyValuePair<string, Rule>(k, new Rule(n, ms, local))); }
            // server.js LIMITS
            A("loginFail", 10, 15 * 60e3);
            A("loginFailId", 20, 15 * 60e3);
            A("register", 3, 24 * 3600e3, 30);
            A("guest", 10, 3600e3, 60);
            A("api", 300, 60e3);
            // auth.js AUTH_LIMITS
            A("codeGap", 1, 60e3);
            A("codeHour", 5, 3600e3);
            A("codeDay", 10, 24 * 3600e3);
            A("codeIp", 10, 3600e3, 300);
            A("codeFail", 30, 15 * 60e3, 300);
            // rooms.js ROOM_LIMITS
            A("roomCreate", 6, 60e3);
            A("roomChat", 8, 10e3);
            A("roomPw", 8, 60e3);
            A("roomJoin", 20, 60e3);
            // match.js MATCH_LIMITS
            A("matchAct", 600, 60e3);
            // lobby.js LOBBY_LIMITS
            A("lobbyChat", 5, 10e3);
            A("lobbyChatMin", 20, 60e3);
            A("lobbyNotice", 30, 60e3);
            // relay.js RELAY_LIMITS
            A("relayOpen", 20, 60e3);
            A("relayJoin", 30, 60e3);
            A("relayMsg", 900, 60e3);
            return t;
        }

        readonly IClock _clock;
        readonly Dictionary<string, Rule> _rules = new Dictionary<string, Rule>(StringComparer.Ordinal);
        readonly List<string> _order = new List<string>();
        readonly Dictionary<string, List<long>> _hits = new Dictionary<string, List<long>>(StringComparer.Ordinal);
        readonly object _lock = new object();

        // codeGapSec: config.json codeGapSec가 있으면 codeGap.ms = max(0, +codeGapSec || 0) * 1000 (시험용)
        public Limits(IClock clock, double? codeGapSec = null)
        {
            _clock = clock;
            foreach (var kv in NodeTable()) { _rules[kv.Key] = kv.Value; _order.Add(kv.Key); }
            if (codeGapSec.HasValue)
            {
                double v = codeGapSec.Value;
                _rules["codeGap"].Ms = Math.Max(0, double.IsNaN(v) || v == 0 ? 0 : v) * 1000;
            }
        }

        public Rule this[string kind] { get { return _rules[kind]; } }
        public IReadOnlyList<string> Kinds { get { return _order; } }

        // limited(kind, key): ms 지난 것을 버리고 남은 수가 한도 이상인가 (모르는 종류면 예외 — Node도 TypeError)
        public bool Limited(string kind, string key)
        {
            var L = _rules[kind];
            string k = kind + ":" + key;
            long now = _clock.NowMs;
            lock (_lock)
            {
                List<long> arr;
                if (!_hits.TryGetValue(k, out arr)) arr = new List<long>();
                arr = arr.FindAll(t => now - t < L.Ms);
                _hits[k] = arr;
                return arr.Count >= (key == "local" && L.Local.HasValue && L.Local.Value != 0 ? L.Local.Value : L.N);
            }
        }

        public void Hit(string kind, string key)
        {
            string k = kind + ":" + key;
            lock (_lock)
            {
                List<long> arr;
                if (!_hits.TryGetValue(k, out arr)) { arr = new List<long>(); _hits[k] = arr; }
                arr.Add(_clock.NowMs);
            }
        }

        // 10분마다: ms 안에 친 것이 하나도 없는 열쇠를 지운다
        public void Sweep()
        {
            long now = _clock.NowMs;
            lock (_lock)
            {
                var drop = new List<string>();
                foreach (var kv in _hits)
                {
                    var L = _rules[kv.Key.Split(':')[0]];
                    if (!kv.Value.Exists(t => now - t < L.Ms)) drop.Add(kv.Key);
                }
                foreach (var k in drop) _hits.Remove(k);
            }
        }

        public int KeyCount { get { lock (_lock) return _hits.Count; } }

        // ---------- 주소 ----------

        // ipOf(req): 이 컴퓨터(127.0.0.1 · ::1)에서 온 요청이면 X-Forwarded-For의 맨 끝(프록시가 직접 본 주소), 없으면 "local". 아니면 접속 주소("?" — 모름)
        public static string IpOf(string remoteAddress, string forwardedFor)
        {
            string ra = Regex.Replace(remoteAddress ?? "", "^::ffff:", "");
            bool loop = ra == "127.0.0.1" || ra == "::1";
            string xf = "";
            foreach (var part in (forwardedFor ?? "").Split(','))
            {
                var p = JsValue.Trim(part);
                if (p.Length > 0) xf = p;
            }
            if (loop) { var x = Regex.Replace(xf, "^::ffff:", ""); return x.Length > 0 ? x : "local"; }
            return ra.Length > 0 ? ra : "?";
        }

        // insideIp(ip): "local" · ::1 · 127.x · Tailscale(100.64.0.0/10 · fd7a:115c:a1e0::/48)
        public static bool InsideIp(string ip)
        {
            if (ip == "local" || ip == "::1" || ip.StartsWith("127.", StringComparison.Ordinal)) return true;
            var m = Regex.Match(ip, "^100\\.([0-9]+)\\.");
            if (m.Success)
            {
                double n = JsValue.Num(m.Groups[1].Value);
                if (n >= 64 && n <= 127) return true;
            }
            return Regex.IsMatch(ip, "^fd7a:115c:a1e0:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // adminPlaceOk(req): adminFrom이 "tailnet"이 아니면 어디서나, 맞으면 안쪽 주소에서만
        public static bool AdminPlaceOk(string adminFrom, string ip) { return adminFrom != "tailnet" || InsideIp(ip); }
    }
}
