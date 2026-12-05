using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 2: 로그인 화면의 일(화면 없이) — 웹 showLogin(js/screens.js)의 확인 순서 · 글을 그대로 옮김.
    //   결과는 서버가 정한다(이름 규칙 · 암호 길이 · 깃발 수 …). 기기는 빈 칸 · 동의 · 메일 코드 순서만 먼저 본다.
    public enum FlowKind { Fail, In, NeedSignup, Sent }

    public sealed class FlowResult
    {
        public FlowKind kind; public string msg;
        public static FlowResult Fail(string m) { return new FlowResult { kind = FlowKind.Fail, msg = m }; }
    }

    // 새 모험가의 깃발: 진영마다 하나까지(최대 3) — 누르면 먼저 그 깃발의 이야기(View), 이야기 판의 단추로 고름 / 바꿈 / 풂(bindFactionPicks)
    public sealed class FactionPicks
    {
        readonly GameData D;
        readonly Dictionary<string, string> pick = new Dictionary<string, string>();
        public string View { get; private set; }
        public FactionPicks(GameData d) { D = d; }

        string FactionOf(string g) { return D.T.GROUPS[g].faction; }
        public void Look(string g) { View = g; }
        public bool IsPicked(string g) { string cur; return pick.TryGetValue(FactionOf(g), out cur) && cur == g; }
        public string CurrentOf(string g) { string cur; return pick.TryGetValue(FactionOf(g), out cur) ? cur : null; }

        public string ButtonLabel
        {
            get
            {
                if (View == null) return null;
                var cur = CurrentOf(View);
                return cur == View ? "선택 풀기" : cur != null ? "이 깃발로 바꾸기" : "이 깃발 선택";
            }
        }

        public void Toggle()
        {
            if (View == null) return;
            var f = FactionOf(View);
            if (CurrentOf(View) == View) pick.Remove(f); else pick[f] = View;
        }

        // 진영 차례(FACTIONS)대로
        public List<string> Chosen { get { return D.T.FACTIONS.Select(kv => kv.Key).Where(pick.ContainsKey).Select(f => pick[f]).ToList(); } }

        public string Summary
        {
            get
            {
                var parts = D.T.FACTIONS.Select(kv => kv.Value).Select(F => (pick.ContainsKey(F.id) ? "<color=#7fd49a>" : "") + F.name + ": <b>" + (pick.ContainsKey(F.id) ? D.T.GROUPS[pick[F.id]].name : "고르지 않음") + "</b>" + (pick.ContainsKey(F.id) ? "</color>" : ""));
                return string.Join(" · ", parts) + " <size=80%>(" + pick.Count + "/3 · 무료)</size>";
            }
        }
    }

    public sealed class LoginFlow
    {
        readonly Net net;
        public string Ticket, Mask; public int Minutes;   // 메일 코드로 확인한 새 주소(가입 표)
        public LoginFlow(Net n) { net = n; }

        public bool CodeOn { get { return net.AuthCodeOn; } }
        public bool EmailRequired { get { var a = net.Info == null ? null : net.Info["auth"] as JObject; return a != null && a.Value<bool?>("emailRequired") == true; } }
        public int PwMin { get { return net.PwMin; } }
        public string MyId { get { return net.Me == null ? null : (string)net.Me["id"]; } }

        public async Task<FlowResult> Login(string id, string pw)
        {
            id = (id ?? "").Trim();
            if (id.Length == 0 || string.IsNullOrEmpty(pw)) return FlowResult.Fail("이름(또는 이메일)과 암호를 넣어 주세요.");
            var r = await net.Login(id, pw);
            if (!r.ok) return FlowResult.Fail(r.msg ?? "들어가지 못했습니다.");
            return new FlowResult { kind = FlowKind.In, msg = "환영합니다, " + MyId + "." };
        }

        // 코드 받기(10분 동안 쓰는 6자리)
        public async Task<FlowResult> SendCode(string mail)
        {
            mail = (mail ?? "").Trim();
            if (mail.Length == 0) return FlowResult.Fail("이메일을 넣어 주세요.");
            var r = await net.AuthCode(mail);
            if (!r.ok) return FlowResult.Fail(r.msg ?? "코드를 보내지 못했습니다.");
            int min = r.j != null && r.j["minutes"] != null ? (int)r.j["minutes"] : 10;
            return new FlowResult { kind = FlowKind.Sent, msg = "코드를 보냈습니다. 메일함(스팸함도)을 확인해 " + min + "분 안에 넣어 주세요." };
        }

        // 코드로 들어가기: 가입한 주소면 로그인, 처음 오는 주소면 가입 표(Ticket)를 들고 새 모험가로
        public async Task<FlowResult> VerifyCode(string mail, string code)
        {
            mail = (mail ?? "").Trim(); code = (code ?? "").Trim();
            if (mail.Length == 0 || code.Length == 0) return FlowResult.Fail("이메일과 메일로 온 6자리 코드를 넣어 주세요.");
            var r = await net.AuthVerify(mail, code);
            if (!r.ok) return FlowResult.Fail(r.msg ?? "들어가지 못했습니다.");
            if (r.j.Value<string>("need") == "signup")
            {
                Ticket = r.j.Value<string>("ticket"); Mask = r.j.Value<string>("email") ?? mail; Minutes = r.j["minutes"] != null ? (int)r.j["minutes"] : 30;
                return new FlowResult { kind = FlowKind.NeedSignup, msg = "처음 오신 주소입니다. 이름과 깃발을 골라 등록해 주세요." };
            }
            return new FlowResult { kind = FlowKind.In, msg = "환영합니다, " + MyId + "." };
        }

        public sealed class Form
        {
            public string mail, code, name, pw, invite;
            public List<string> groups = new List<string>();
            public bool terms, privacy, age14;
        }

        public async Task<FlowResult> Register(Form f)
        {
            if (!f.terms || !f.privacy || !f.age14) return FlowResult.Fail("이용약관 · 개인정보 수집 · 이용에 동의하고 만 14세 이상임을 확인해 주세요.");
            var name = (f.name ?? "").Trim();
            if (name.Length == 0) return FlowResult.Fail("이름을 넣어 주세요.");
            if (f.groups.Count == 0) return FlowResult.Fail("깃발을 적어도 하나 골라 주세요.");
            var mail = (f.mail ?? "").Trim();
            if (Ticket == null && mail.Length > 0)   // 이메일을 넣었으면 코드를 먼저 확인한다
            {
                if (string.IsNullOrEmpty((f.code ?? "").Trim())) return FlowResult.Fail("'코드 받기'를 누르고 메일로 온 6자리 코드를 넣어 주세요.");
                var r = await net.AuthVerify(mail, f.code.Trim());
                if (!r.ok) return FlowResult.Fail(r.msg ?? "이메일을 확인하지 못했습니다.");
                if (r.j.Value<string>("token") != null) return new FlowResult { kind = FlowKind.In, msg = "이미 모험가가 있는 이메일입니다. " + MyId + "(으)로 들어왔습니다." };
                Ticket = r.j.Value<string>("ticket"); Mask = r.j.Value<string>("email") ?? mail; Minutes = r.j["minutes"] != null ? (int)r.j["minutes"] : 30;
            }
            else if (Ticket == null && EmailRequired) return FlowResult.Fail("이메일을 넣고 '코드 받기'로 확인해 주세요.");
            var more = new JObject { ["agree"] = new JObject { ["terms"] = true, ["privacy"] = true, ["age14"] = true } };
            if (Ticket != null) more["ticket"] = Ticket;
            var inv = (f.invite ?? "").Trim();
            var reg = await net.Register(name, f.pw ?? "", f.groups, inv.Length > 0 ? inv : null, more);
            if (!reg.ok) return FlowResult.Fail(reg.msg ?? "등록하지 못했습니다.");
            Ticket = null;
            string msg = string.Join(" · ", f.groups.Select(g => DataBundle.Shared.T.GROUPS.ContainsKey(g) ? DataBundle.Shared.T.GROUPS[g].name : g)) + "의 깃발로 등록되었습니다.";
            // v3.48 친구 초대 결과(서버 inviteApply): 됐으면 체험 덱 안내, 안 됐으면 까닭
            if (inv.Length > 0 && reg.j != null && reg.j["invite"] is JObject ir)
            {
                var G = DataBundle.Shared.T.GROUPS; string ig = (string)ir["group"];
                if (ir.Value<bool?>("ok") == true) msg += " " + (string)ir["from"] + "님의 " + (ig != null && G.ContainsKey(ig) ? G[ig].name : ig) + " 덱을 " + (ir.Value<int?>("days") ?? 7) + "일 동안 써 볼 수 있습니다 — 대기실 위의 체험 덱.";
                else msg += " 초대 코드를 쓰지 못했습니다: " + ((string)ir["msg"] ?? "다시 확인해 주세요");
            }
            else if (inv.Length > 0) msg += " 초대 코드를 쓰지 못했습니다: 초대 코드를 읽지 못했습니다";
            return new FlowResult { kind = FlowKind.In, msg = msg };
        }
    }
}
