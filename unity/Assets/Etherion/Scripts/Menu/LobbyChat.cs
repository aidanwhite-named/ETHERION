using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 3: 대기실 채팅 · 공지(웹 js/lobbychat.js · server/lobby.js) — POST /api/lobby
    //   poll { n, nv } → { msgs(n 다음 줄), n, notices?(nv가 다를 때만), nv, online } — 새 줄 · 공지가 없으면 서버가 20초 붙잡는다(롱폴)
    //   say { text } → { ok, n }. 글은 서버가 다듬지만 화면에는 리치 글 태그를 막아 넣는다(Plain).
    public sealed class LobbyChat
    {
        public sealed class Line { public int n; public string from, text; public bool admin, guest; public long at; }
        public sealed class Notice { public string id, text; public long at; }

        public const int Keep = 100;
        readonly Net net;
        public readonly List<Line> Lines = new List<Line>();
        public List<Notice> Notices = new List<Notice>();
        public int N { get; private set; }
        public int Nv { get; private set; }
        public int Online { get; private set; }
        public bool Running { get; private set; }
        public bool Reached { get; private set; }   // 마지막 물음이 서버에 닿았나
        public event Action Changed;
        public Func<int, Task> Wait = ms => Task.Delay(ms);   // 실패 뒤 쉼(시험은 바로)
        int gen;

        public LobbyChat(Net n) { net = n; }

        // 한 번 묻기(시험 · 첫 그리기). 돌려주는 값 = 바뀐 것이 있었나
        public async Task<bool> PollOnce()
        {
            var r = await net.Req("POST", "/api/lobby", new JObject { ["a"] = "poll", ["n"] = N, ["nv"] = Nv });
            Reached = !r.net;
            if (!r.ok || r.j == null) return false;
            return Take(r.j);
        }

        public bool Take(JObject j)
        {
            bool changed = false;
            int n = j.Value<int?>("n") ?? N;
            if (n < N) { Lines.Clear(); changed = true; }   // 서버를 다시 켬
            var msgs = j["msgs"] as JArray;
            if (msgs != null)
                foreach (var m in msgs)
                {
                    int k = m.Value<int?>("n") ?? 0;
                    if (Lines.Count > 0 && k <= Lines[Lines.Count - 1].n) continue;
                    Lines.Add(new Line { n = k, from = m.Value<string>("from"), text = m.Value<string>("text"), admin = m.Value<bool?>("admin") == true, guest = m.Value<bool?>("guest") == true, at = m.Value<long?>("at") ?? 0 });
                    changed = true;
                }
            if (Lines.Count > Keep) Lines.RemoveRange(0, Lines.Count - Keep);
            N = n;
            if (j["notices"] is JArray ns)
            {
                Notices = new List<Notice>();
                foreach (var x in ns) Notices.Add(new Notice { id = x.Value<string>("id"), text = x.Value<string>("text"), at = x.Value<long?>("at") ?? 0 });
                changed = true;
            }
            Nv = j.Value<int?>("nv") ?? Nv;
            int on = j.Value<int?>("online") ?? Online;
            if (on != Online) { Online = on; changed = true; }
            if (changed && Changed != null) Changed();
            return changed;
        }

        // 대기실에 있는 동안 계속 묻는다(롱폴). Stop하면 다음 답은 버린다
        public void Start()
        {
            if (Running) return;
            Running = true;
            int my = ++gen;
            Loop(my);
        }
        public void Stop() { Running = false; gen++; }

        async void Loop(int my)
        {
            while (Running && my == gen && net.Token != null)
            {
                bool ok;
                try { await PollOnce(); ok = Reached; }
                catch (Exception) { ok = false; }
                if (!Running || my != gen) return;
                if (!ok) await Wait(3000);
            }
        }

        public async Task<NetResult> Say(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return NetResult.Fail("빈 글입니다.");
            return await net.Req("POST", "/api/lobby", new JObject { ["a"] = "say", ["text"] = text });
        }

        // 화면에 넣을 때: TMP 리치 글 태그가 먹지 않게
        public static string Plain(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"</\s*noparse\s*>", "</ noparse >", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return "<noparse>" + s + "</noparse>";
        }
    }
}
