using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Etherion.Client
{
    // 6단계 Task 12: 설정 창(웹 showSettings — Unity판에 맞는 칸만) + 계정 관리(js/account.js).
    //   설정: 연출 속도(×0.5~×3, etherion.pref.speed) · 연출(끔 · 낮음 · 보통 · 화려함 — F 키와 같은 값) · 효과음 · 배경음(끄기 · 작게 · 보통) ·
    //         계정 관리(로그인한 모험가 — 관리자 · 필멸자 빼고) · 관리자만: 턴 시간 제한(etherion.pref.turnLimitOff) · 서버 봇(POST /api/admin/bots).
    //   계정 관리: 본인 확인(지금 암호 · 메일 확인 코드) · 이메일 연결/바꾸기(코드) · 암호 정하기/바꾸기/없애기 · 다른 기기에서 모두 나가기 · 탈퇴 · 구매 내역.
    //   요청은 GET/POST /api/account…(server/auth.js), 답의 me.account로 다시 그린다. 이메일은 서버가 가린 모습만 준다.
    public sealed class SettingsPanel : HotPanel
    {
        public const string PrefSpeed = "etherion.pref.speed", PrefTurnLimitOff = "etherion.pref.turnLimitOff";
        readonly RectTransform root, draw, boxes;
        readonly List<Hot> hots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>();
        readonly TextBox inCur, inCcode, inMail, inLcode, inPw;
        Vector2 canvas; Rect box;
        public Net Net;
        public string Mode { get; private set; } = "settings";   // settings · account
        public Action<string> Toast;
        public Action<string, string, string, Action> Confirm;
        public Action Deleted;          // 탈퇴가 끝남 → 처음 화면
        public Action Changed;          // 소리 단계가 바뀜(위 띠)
        JObject acc; JArray orders; string msg; bool msgGood, busy;
        JObject bots; string botsMsg;
        bool inMatch;   // 판 위에서 연 설정 — 말은 판이 끝난 뒤에(다시 읽으면 판이 끊김, 웹과 같음)

        public bool Open { get { return root.gameObject.activeSelf; } }
        public static bool TurnLimitOff { get { return PlayerPrefs.GetInt(PrefTurnLimitOff, 0) == 1; } }
        public static float SavedSpeed { get { float s = PlayerPrefs.GetFloat(PrefSpeed, 1); return Pace.Speeds.Contains(s) ? s : 1; } }
        public static void SaveSpeed(float s) { PlayerPrefs.SetFloat(PrefSpeed, s); }
        bool Admin { get { return Net?.Me?.Value<bool?>("admin") == true; } }
        public bool AccountOk { get { var me = Net?.Me; return me != null && Net.Token != null && Net.AuthCodeOn && me.Value<bool?>("guest") != true && me.Value<bool?>("admin") != true; } }

        public SettingsPanel(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Settings"));
            draw = Gfx.Fill(Gfx.Node(root, "Draw")); boxes = Gfx.Fill(Gfx.Node(root, "Boxes"));
            inCur = new TextBox(boxes, "AcCur", "지금 암호", "", true, 128);
            inCcode = new TextBox(boxes, "AcCcode", "메일 확인 코드", "6자리", false, 6);
            inMail = new TextBox(boxes, "AcMail", "이메일", "", false, 254);
            inLcode = new TextBox(boxes, "AcLcode", "코드", "6자리", false, 6);
            inPw = new TextBox(boxes, "AcPw", "새 암호", "", true, 128);
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, Net net, bool inMatch = false)
        {
            canvas = size; Net = net; Mode = "settings"; msg = null; this.inMatch = inMatch; fullPick = null;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            Draw();
            if (Admin && Net != null && Net.Token != null) _ = Bots(null);
        }
        public void Hide() { root.gameObject.SetActive(false); }
        public void Raise() { if (Open) root.SetAsLastSibling(); }

        public void Draw()
        {
            if (!Open) return;
            Kill(draw); hots.Clear(); scr.Clear(); cur = hots; curScr = scr;
            foreach (var t in new[] { inCur, inCcode, inMail, inLcode, inPw }) t.Show(false);
            float W = canvas.x, H = canvas.y;
            var dim = Gfx.Image(draw, "Dim", null, new Color(0, 0, 0, .62f)); Gfx.Fill(dim.rectTransform);
            HotAdd("dim", new Rect(0, 0, W, H), Hide);
            if (Mode == "account") DrawAccount(W, H); else DrawSettings(W, H);
            boxes.SetAsLastSibling();
        }

        // ── 설정 ──
        void Row(float x, ref float y, float w, string label, string sub, IEnumerable<(string key, string text, bool on)> chips, Action<string> pick)
        {
            Txt(draw, new Rect(x, y, w, 22), label + (sub != null ? "  <size=78%><color=#8a8577>— " + sub + "</color></size>" : ""), 15, Theme.GoldHi);
            y += 26; float cx = x;
            foreach (var c in chips) { var k = c.key; cx += Chip(draw, cx, y, c.text, c.on, Theme.Gold, "set:" + label + ":" + k, () => { pick(k); Draw(); }) + 8; }
            y += 40;
        }
        static bool? fullPick;   // 방금 고른 화면 모드(Unity가 바꾸는 것은 다음 장면이라 그때까지 이것으로 그림)
        void DrawSettings(float W, float H)
        {
            bool admin = Admin;
            bool desk = !Application.isMobilePlatform;
            float w = 720, h = 426 + (desk ? 66 : 0) + (AccountOk ? 66 : 0) + (admin ? 150 : 0);
            box = new Rect((W - w) / 2, Mathf.Max(TopBar.Height + 8, (H - h) / 2), w, Mathf.Min(h, H - TopBar.Height - 16));
            Box(draw, box, Theme.PanelSolid, Theme.LineGold); HotAdd("box", box, () => { });
            float x = box.x + 28, y = box.y + 18, cw = w - 56;
            Txt(draw, new Rect(x, y, cw, 32), "설정", 24, Theme.GoldHi); y += 46;
            // 7단계 Task 1: 언어(웹 showSettings set-lang) — 말 이름은 늘 그 말로(바꾸지 않음)
            Txt(draw, new Rect(x, y, cw, 22), "언어  <size=78%><color=#8a8577>— " + Lang.Raw("Language · 言語 · 语言") + "</color></size>", 15, Theme.GoldHi);
            y += 26; { float cx = x; foreach (var l in Lang.Langs) { var k = l.code; cx += Chip(draw, cx, y, Lang.Raw(l.name), Lang.Code == k, Theme.Gold, "lang:" + k, () => PickLang(k)) + 8; } }
            y += 40;
            Row(x, ref y, cw, "연출 속도", "전투 장면 · 카드 이동 · 띠 모두 같이 (판에서도 바꿀 수 있음)", Pace.Speeds.Select(s => (s.ToString("0.#"), "×" + s.ToString("0.#"), Math.Abs(Pace.Speed - s) < .01f)),
                k => { var s = float.Parse(k, System.Globalization.CultureInfo.InvariantCulture); Pace.Speed = s; SaveSpeed(s); });
            Row(x, ref y, cw, "연출", "끔: 공격 · 마법 연출 없이 숫자만 바로 바뀌고 전투가 빨라집니다 (F 키)", new[] { FxLevel.Off, FxLevel.Low, FxLevel.Mid, FxLevel.Rich }.Select(l => (FxTier.Key(l), FxTier.Name(l) + (l == FxTier.Default ? " (기본)" : ""), FxTier.Current == l)),
                k => FxTier.Current = k == "off" ? FxLevel.Off : k == "low" ? FxLevel.Low : k == "mid" ? FxLevel.Mid : FxLevel.Rich);
            Row(x, ref y, cw, "효과음", "누르기 · 놓기 · 맞기 소리 (N 키 · 위 띠 소리 창에서 음량)", new[] { ("off", "끄기"), ("low", "작게"), ("mid", "보통") }.Select(c => (c.Item1, c.Item2, Sfx.Level == c.Item1)),
                k => { if (k == "off") { if (Sfx.Level != "off") SoundPrefs.ToggleSfx(); } else Sfx.Level = k; Changed?.Invoke(); });
            Row(x, ref y, cw, "배경음", "입장 화면은 타이틀 곡, 그 밖의 화면은 여러 곡을 무작위로 (M 키)", new[] { ("off", "끄기"), ("low", "작게"), ("mid", "보통") }.Select(c => (c.Item1, c.Item2, Bgm.Level == c.Item1)),
                k => { if (k == "off") { if (Bgm.Level != "off") SoundPrefs.ToggleMusic(); } else Bgm.SetLevel(k); Changed?.Invoke(); });
            if (desk)
            {
                // PC: 창 최대화는 윈도우 작업 표시줄을 남긴다 — 화면 전부를 쓰려면 전체 화면(F11 · Alt+Enter와 같음)
                bool full = fullPick ?? Screen.fullScreenMode != FullScreenMode.Windowed;
                Row(x, ref y, cw, "화면", "전체 화면은 작업 표시줄까지 덮습니다 (F11 · Alt+Enter)", new[] { ("win", "창", !full), ("full", "전체 화면", full) },
                    k => { bool f = k == "full"; fullPick = f; if (f != (Screen.fullScreenMode != FullScreenMode.Windowed)) AppBoot.ToggleFullscreen(); });
            }
            if (AccountOk)
            {
                Txt(draw, new Rect(x, y, cw, 22), "계정  <size=78%><color=#8a8577>— 이메일 · 암호 · 로그인한 기기 · 탈퇴</color></size>", 15, Theme.GoldHi); y += 26;
                Btn(draw, new Rect(x, y, 140, 34), "계정 관리", false, true, "account", () => OpenAccount(), null, 14); y += 46;
            }
            if (admin)
            {
                Row(x, ref y, cw, "턴 시간 제한", "관리자만: 준비 단계마다 " + Clocks.TurnLimit + "초. 끄면 시간이 다 되어도 턴이 넘어가지 않습니다", new[] { ("on", "켜기 (기본)", !TurnLimitOff), ("off", "끄기", TurnLimitOff) },
                    k => PlayerPrefs.SetInt(PrefTurnLimitOff, k == "off" ? 1 : 0));
                Txt(draw, new Rect(x, y, cw, 22), "서버 봇  <size=78%><color=#8a8577>— 관리자만: 온라인 대전에 사람처럼 방을 여는 상대 (0 = 끔, 최대 5)</color></size>", 15, Theme.GoldHi); y += 26;
                float cx = x; int count = bots?.Value<int?>("count") ?? -1; bool fixd = bots?.Value<bool?>("fixed") == true;
                for (int n = 0; n <= 5; n++) { int k = n; cx += Chip(draw, cx, y, n == 0 ? "끄기" : n + "명", count == n, Theme.Gold, "bots:" + n, () => _ = Bots(k), null, 28, bots != null && !fixd && !busy) + 8; }
                y += 34;
                Txt(draw, new Rect(x, y, cw, 36), Esc(botsMsg ?? "불러오는 중…"), 12, Theme.Muted, TextAlignmentOptions.TopLeft, true); y += 40;
            }
            Btn(draw, new Rect(box.xMax - 28 - 110, box.yMax - 54, 110, 38), "닫기", true, true, "close", Hide, null, 15);
        }

        // 말 바꾸기: 저장 → 글꼴 표를 비우고 장면을 다시 읽음(웹 location.reload — 저장 · 로그인은 그대로, 타이틀은 건너뜀)
        public static Action<string> Reload = c =>
        {
            Lang.Save(c); Theme.ResetFonts(); MenuHost.SkipTitle = true;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        };
        void PickLang(string c)
        {
            if (c == Lang.Code) return;
            if (inMatch) { Toast?.Invoke("대전이 끝난 뒤에 언어를 바꿀 수 있습니다."); return; }
            Reload(c);
        }

        // 서버 봇 상태 · 바꾸기
        static readonly Dictionary<string, string> BotKo = new Dictionary<string, string> { { "wait", "방에서 기다림" }, { "foe", "상대와 방에" }, { "play", "대전 중" }, { "rest", "쉬는 중" }, { "off", "꺼짐" } };
        async Task Bots(int? n)
        {
            if (Net == null || busy) return;
            busy = true; Draw();
            NetResult r = null;
            try { r = await Net.Req("POST", "/api/admin/bots", n == null ? new JObject() : new JObject { ["count"] = n.Value }); } catch (Exception e) { Debug.LogException(e); }
            busy = false;
            if (r == null || !r.ok) { botsMsg = r?.msg ?? "서버 봇 상태를 받지 못했습니다."; Draw(); return; }
            bots = r.j; int c = bots.Value<int?>("count") ?? 0;
            var list = (bots["bots"] as JArray ?? new JArray()).OfType<JObject>().Select(b => (string)b["id"] + " " + (BotKo.TryGetValue((string)b["state"] ?? "", out var ko) ? ko : (string)b["state"]) + " " + (b.Value<int?>("w") ?? 0) + "승 " + (b.Value<int?>("l") ?? 0) + "패");
            botsMsg = (c > 0 ? "켜짐 " + c + "명" : "꺼짐") + (bots.Value<bool?>("fixed") == true ? " (서버를 --bots로 켜서 고정)" : "") + (list.Any() ? " · " + string.Join(" · ", list) : "");
            Draw();
        }

        // ── 계정 관리 ──
        public async void OpenAccount()
        {
            if (!AccountOk || busy) return;
            busy = true;
            var r = await Net.Req("GET", "/api/account");
            busy = false;
            if (!r.ok) { Toast?.Invoke(r.msg ?? "계정 정보를 받지 못했습니다."); return; }
            acc = r.j["account"] as JObject ?? new JObject(); orders = r.j["orders"] as JArray ?? new JArray();
            foreach (var t in new[] { inCur, inCcode, inMail, inLcode, inPw }) t.Value = "";
            Mode = "account"; msg = null; Draw();
        }

        // 그림 · 시험: 서버 없이 받은 계정 정보로 계정 관리를 연다
        public void ShowAccountWith(JObject account, JArray ords)
        {
            acc = account; orders = ords ?? new JArray();
            foreach (var t in new[] { inCur, inCcode, inMail, inLcode, inPw }) t.Value = "";
            Mode = "account"; msg = null; Draw();
        }

        void Section(float x, float y, float w, float h, string head, string sub, bool danger = false)
        {
            Box(draw, new Rect(x, y, w, h), danger ? new Color(.16f, .06f, .05f, .9f) : new Color(.05f, .055f, .085f, .92f), danger ? new Color(Theme.Bad.r, Theme.Bad.g, Theme.Bad.b, .5f) : new Color(1, 1, 1, .1f));
            Txt(draw, new Rect(x + 14, y + 8, w - 28, 22), "<b>" + head + "</b>" + (sub != null ? "  <size=80%><color=#8a8577>— " + sub + "</color></size>" : ""), 14, danger ? Theme.Bad : Theme.GoldHi);
        }
        void DrawAccount(float W, float H)
        {
            bool hasPw = acc.Value<bool?>("hasPw") == true; string email = (string)acc["email"];
            float w = Mathf.Min(1060, W - 60), h = Mathf.Min(600, H - TopBar.Height - 20);
            box = new Rect((W - w) / 2, Mathf.Max(TopBar.Height + 8, (H - h) / 2), w, h);
            Box(draw, box, Theme.PanelSolid, Theme.LineGold); HotAdd("box", box, () => { });
            float x = box.x + 24, y = box.y + 14, cw = (w - 24 * 2 - 18) / 2, x2 = x + cw + 18;
            Txt(draw, new Rect(x, y, w - 200, 30), "계정 관리", 22, Theme.GoldHi);
            Txt(draw, new Rect(x + 140, y + 4, w - 360, 26), "모험가 <b>" + Esc((string)Net.Me["id"]) + "</b>  <size=85%><color=#8a8577>계정 번호 " + Esc((string)acc["uid"] ?? "-") + "</color></size>", 14, Theme.Ink);
            y += 44;
            // 왼쪽: 본인 확인 · 이메일
            float sy = y, sh = 54 + (hasPw ? 62 : 0) + (email != null ? 62 : 0);
            Section(x, sy, cw, sh, "본인 확인", "암호 바꾸기 · 탈퇴에 필요합니다");
            float iy = sy + 58;
            if (hasPw) { inCur.Show(true); inCur.Place(new Rect(x + 14, iy, cw - 28, 34)); iy += 62; }
            if (email != null) { inCcode.Show(true); inCcode.Place(new Rect(x + 14, iy, cw - 28 - 112, 34)); Btn(draw, new Rect(x + cw - 14 - 104, iy, 104, 34), "코드 받기", false, !busy, "confirm", () => _ = Do("confirm"), null, 13); }
            float ey = sy + sh + 12, eh = 54 + 62 + 62;
            Section(x, ey, cw, eh, "이메일", email != null ? Esc(email) : "연결되지 않음 (연결하면 메일 코드로 로그인하고 암호를 되찾을 수 있습니다)");
            inMail.Show(true); inMail.Place(new Rect(x + 14, ey + 58, cw - 28 - 112, 34)); Btn(draw, new Rect(x + cw - 14 - 104, ey + 58, 104, 34), "코드 받기", false, !busy, "link", () => _ = Do("link"), null, 13);
            inLcode.Show(true); inLcode.Place(new Rect(x + 14, ey + 120, cw - 28 - 132, 34)); Btn(draw, new Rect(x + cw - 14 - 124, ey + 120, 124, 34), email != null ? "이메일 바꾸기" : "이메일 연결", true, !busy, "email", () => _ = Do("email"), null, 13);
            // 오른쪽: 암호 · 기기 · 탈퇴 · 구매 내역
            float py = y, ph = 54 + 62 + (hasPw && email != null ? 44 : 0);
            Section(x2, py, cw, ph, "암호", hasPw ? "정해져 있음" : "없음 (메일 코드로만 로그인)");
            inPw.Show(true); inPw.Place(new Rect(x2 + 14, py + 58, cw - 28 - 132, 34)); Btn(draw, new Rect(x2 + cw - 14 - 124, py + 58, 124, 34), hasPw ? "암호 바꾸기" : "암호 정하기", true, !busy, "pw", () => _ = Do("pw"), null, 13);
            if (hasPw && email != null) Btn(draw, new Rect(x2 + 14, py + 102, 260, 32), "암호 없애기 (메일 코드로만 로그인)", false, !busy, "nopw", () => _ = Do("nopw"), null, 12);
            float dy = py + ph + 12;
            Section(x2, dy, cw, 92, "로그인한 기기", null);
            Btn(draw, new Rect(x2 + 14, dy + 42, 230, 34), "다른 기기에서 모두 나가기", false, !busy, "out", () => _ = Do("out"), null, 13);
            float ky = dy + 104;
            Section(x2, ky, cw, 112, "탈퇴", null, true);
            Txt(draw, new Rect(x2 + 14, ky + 32, cw - 28, 34), "모험가 · 보유 카드 · 조각 · 덱 · 이메일을 바로 지웁니다. 되돌릴 수 없습니다(백업에서는 14일 뒤 사라집니다).", 12, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            Btn(draw, new Rect(x2 + 14, ky + 66, 150, 34), "모험가 지우기", false, !busy, "del", () => _ = Do("del"), null, 13);
            float oy = ky + 124;
            if (orders.Count > 0)
            {
                var lines = orders.OfType<JObject>().Take(4).Select(o => DateTimeOffset.FromUnixTimeMilliseconds((long)o["at"]).ToLocalTime().ToString("yyyy. M. d.") + " · " + Esc((string)o["title"]) + " · " + ((long)o["amount"]).ToString("N0") + "원 · " + ((string)o["state"] == "refunded" ? "환불됨" : "결제됨"));
                Txt(draw, new Rect(x2, oy, cw, 80), "<b>구매 내역</b>\n" + string.Join("\n", lines), 12, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
            }
            // 아래: 알림 · 방침 · 닫기
            float by = box.yMax - 50;
            if (!string.IsNullOrEmpty(msg)) Txt(draw, new Rect(x, by - 34, w - 48, 26), Esc(msg), 14, msgGood ? Theme.Good : Theme.Warn);
            var agree = acc["agree"] as JObject;
            float lx = x;
            lx += Chip(draw, lx, by + 6, "개인정보 처리방침", false, Theme.Muted, "privacy", () => Application.OpenURL(Net.Base + "/privacy.html")) + 8;
            lx += Chip(draw, lx, by + 6, "이용약관", false, Theme.Muted, "terms", () => Application.OpenURL(Net.Base + "/terms.html")) + 8;
            if (agree != null && agree["at"] != null) Txt(draw, new Rect(lx, by + 6, 260, 28), DateTimeOffset.FromUnixTimeMilliseconds((long)agree["at"]).ToLocalTime().ToString("yyyy. M. d.") + " 동의", 12, Theme.Muted);
            Btn(draw, new Rect(box.xMax - 24 - 100, by, 100, 38), "닫기", true, true, "close", () => { Mode = "settings"; Draw(); }, null, 14);
        }

        JObject Who() { return inCur.Visible && inCur.Value.Length > 0 ? new JObject { ["cur"] = inCur.Value } : new JObject { ["code"] = inCcode.Value.Trim() }; }
        void Say(string m, bool good = false) { msg = m; msgGood = good; Draw(); }
        void Redraw(NetResult r, string m) { if (r.j["me"] is JObject me && me["account"] is JObject a) { acc = a; if (Net.Me != null) Net.Me["account"] = a.DeepClone(); } inPw.Value = ""; inLcode.Value = ""; inCcode.Value = ""; Say(m, true); }

        public async Task Do(string act)
        {
            if (busy) return;
            NetResult r;
            async Task<NetResult> Post(string path, JObject body) { busy = true; Draw(); try { return await Net.Req("POST", "/api/account" + path, body); } finally { busy = false; } }
            switch (act)
            {
                case "confirm": r = await Post("/code", new JObject { ["purpose"] = "confirm" }); Say(r.ok ? "확인 코드를 메일로 보냈습니다(10분)." : r.msg, r.ok); return;
                case "link": r = await Post("/code", new JObject { ["purpose"] = "link", ["email"] = inMail.Value.Trim() }); Say(r.ok ? "그 주소로 코드를 보냈습니다(10분). 메일함 · 스팸함을 확인해 주세요." : r.msg, r.ok); return;
                case "email": r = await Post("/email", new JObject { ["email"] = inMail.Value.Trim(), ["code"] = inLcode.Value.Trim() }); if (r.ok) Redraw(r, "이메일을 연결했습니다. 다른 기기의 로그인은 끊었습니다."); else Say(r.msg); return;
                case "pw":
                case "nopw":
                    {
                        if (act == "pw" && inPw.Value.Length == 0) { Say("새 암호를 넣어 주세요."); return; }
                        var b = Who(); b["pw"] = act == "pw" ? inPw.Value : "";
                        r = await Post("/password", b);
                        if (r.ok) Redraw(r, act == "pw" ? "암호를 바꿨습니다. 다른 기기의 로그인은 끊었습니다." : "암호를 없앴습니다. 이제 메일 코드로 로그인합니다."); else Say(r.msg);
                        return;
                    }
                case "out": r = await Post("/logoutAll", new JObject()); Say(r.ok ? "다른 기기의 로그인을 모두 끊었습니다." : r.msg, r.ok); return;
                case "del":
                    {
                        var w = Who(); if (w["cur"] == null && string.IsNullOrEmpty((string)w["code"])) { Say("위의 '본인 확인'에 지금 암호나 메일 확인 코드를 먼저 넣어 주세요."); return; }
                        var id = (string)Net.Me["id"];
                        Confirm?.Invoke("모험가 지우기", "“" + id + "”의 보유 카드 · 조각 · 덱 · 전적 · 이메일이 바로 지워지고 되돌릴 수 없습니다. 이 이름은 30일 동안 다시 쓸 수 없습니다.", "지우기", async () =>
                        {
                            var rr = await Post("/delete", w);
                            if (!rr.ok) { Say(rr.msg); return; }
                            Net.Forget(); Hide();
                            Toast?.Invoke("모험가를 지웠습니다. 그동안 고마웠습니다.");
                            Deleted?.Invoke();
                        });
                        return;
                    }
            }
        }

        public void Tap(Vector2 p)
        {
            if (!Open) return;
            foreach (var t in new[] { inCur, inCcode, inMail, inLcode, inPw }) if (t.Hit(p)) return;
            for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null) return true;
            if (kbd.escapeKey.wasPressedThisFrame) { if (Mode == "account") { Mode = "settings"; Draw(); } else Hide(); }
            return true;
        }
        public bool Typing { get { return Open && new[] { inCur, inCcode, inMail, inLcode, inPw }.Any(t => t.Focused); } }

        // 시험
        public bool Has(string key) { return hots.Any(h => h.key == key); }
        public bool Press(string key) { var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false; Tap(h.r.center); return true; }
        public void Fill(string which, string v) { var t = which == "cur" ? inCur : which == "ccode" ? inCcode : which == "mail" ? inMail : which == "lcode" ? inLcode : inPw; t.Value = v; }
        public string Text { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public string Message { get { return msg; } }
    }
}
