using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 서버 중계(server/relay.js · POST /api/relay) — 두 기기가 주고받는 말을 서버가 차례대로 건넨다(메모리에만, long-poll).
    //   open → {code, key} · join {code} → {key} · send {code, key, s, m} · recv {code, key, n} → {ms:[{n,m}], gone} · close.
    //   6단계 Task 7 실시간 거래가 처음 쓰고, Task 10 온라인 대전도 같은 것을 쓴다.
    public sealed class RelayLink
    {
        readonly Net net;
        public string Code { get; private set; }
        public string Key { get; private set; }
        public bool Host { get; private set; }
        public bool Open { get; private set; }
        int sent, got;
        public event Action<JObject> Msg;     // 받은 말(차례대로)
        public event Action Gone;             // 상대가 닫음 · 오래 소식 없음 · 내보내짐
        public RelayLink(Net n) { net = n; }

        // 방 열기: 다섯 글자 번호(실패면 null과 까닭)
        public async Task<(string code, string msg)> OpenRoom()
        {
            var r = await net.Req("POST", "/api/relay", new JObject { ["a"] = "open" });
            if (!r.ok) return (null, r.msg ?? Net.NoServer);
            Code = (string)r.j["code"]; Key = (string)r.j["key"]; Host = true; Open = true;
            Loop();
            return (Code, null);
        }
        public async Task<string> JoinRoom(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            var r = await net.Req("POST", "/api/relay", new JObject { ["a"] = "join", ["code"] = code });
            if (!r.ok) return r.msg ?? Net.NoServer;
            Code = code; Key = (string)r.j["key"]; Host = false; Open = true;
            Loop();
            return null;
        }
        public async Task<bool> Send(JObject m)
        {
            if (!Open) return false;
            int s = ++sent;
            for (int tries = 0; tries < 3 && Open; tries++)
            {
                var r = await net.Req("POST", "/api/relay", new JObject { ["a"] = "send", ["code"] = Code, ["key"] = Key, ["s"] = s, ["m"] = m });
                if (r.ok) return true;
                if (r.j != null && r.j.Value<bool?>("gone") == true) { Lost(); return false; }
                if (r.j == null || r.j.Value<bool?>("retry") != true) { if (!r.net) return false; }
                await Task.Delay(400 * (tries + 1));
            }
            return false;
        }
        public async void Close()
        {
            if (!Open) return;
            Open = false;
            try { await net.Req("POST", "/api/relay", new JObject { ["a"] = "close", ["code"] = Code, ["key"] = Key }); } catch (Exception) { }
        }
        void Lost() { if (!Open) return; Open = false; Gone?.Invoke(); }

        async void Loop()
        {
            int fails = 0;
            while (Open)
            {
                NetResult r;
                try { r = await net.Req("POST", "/api/relay", new JObject { ["a"] = "recv", ["code"] = Code, ["key"] = Key, ["n"] = got }); }
                catch (Exception) { r = NetResult.Fail("중계", true); }
                if (!Open) return;
                if (!r.ok) { if (++fails > 8) { Lost(); return; } await Task.Delay(Math.Min(4000, 300 * fails)); continue; }
                fails = 0;
                if (r.j["ms"] is JArray ms)
                    foreach (JObject x in ms)
                    {
                        int n = x.Value<int>("n"); if (n <= got) continue;
                        got = n;
                        if (x["m"] is JObject m) try { Msg?.Invoke(m); } catch (Exception e) { UnityEngine.Debug.LogException(e); }
                    }
                if (r.j.Value<bool?>("gone") == true) { Lost(); return; }
            }
        }
    }
}
