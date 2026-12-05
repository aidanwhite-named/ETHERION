using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 2: 로그인 화면(웹 showLogin) — "모험가의 첫 돌".
    //   로그인(이름 또는 이메일 + 암호) · 메일 코드 로그인(서버가 켠 경우 — 처음 오는 주소면 새 모험가로) ·
    //   새 모험가(메일 확인 · 이름 · 암호 · 초대 코드 · 깃발 1~3(진영마다 하나, 이야기 판) · 동의 셋).
    //   서버에 닿지 않으면: 다시 연결(서버 주소 고치기) · 연습 대전만(보상 없음, 6.4).
    //   필멸자(손님) 단추는 웹처럼 두지 않는다(2026-12-01 외부 공개 때 뺌 — 서버도 닫음).
    public sealed class LoginScreen
    {
        public enum Mode { Connecting, Login, Code, New, Offline }

        static readonly Dictionary<string, string> ElName = new Dictionary<string, string>
        {
            { "fire", "화염" }, { "metal", "금속" }, { "lightning", "번개" }, { "earth", "대지" }, { "forest", "숲" },
            { "water", "물" }, { "dark", "암흑" }, { "light", "빛" }, { "wind", "바람" }, { "steel", "아이템" },
        };

        readonly GameData D;
        readonly RectTransform root;
        readonly Image bg, gate;
        readonly TMP_Text eyebrow, title, lead, err, hint, okLine, pickLabel, sum, privacyNote, offMsg;
        readonly FlatButton tabLogin, tabNew, submit, sendCode, sendCodeNew, lorePick, retry, practice;
        readonly LinkButton toCode, toLogin, offline;
        readonly TextBox liId, liPw, lcMail, lcCode, nwMail, nwCode, nwId, nwPw, nwInv, server;
        readonly CheckBox agTerms, agPriv, agAge;
        readonly List<(string f, TMP_Text head)> facHeads = new List<(string, TMP_Text)>();
        readonly List<(string g, Image box, Image emb, TMP_Text name, TMP_Text role, Rect at)> tiles = new List<(string, Image, Image, TMP_Text, TMP_Text, Rect)>();
        readonly Image lore, loreEmb; readonly TMP_Text loreName, loreMeta, loreMotto, loreBlurb, loreEmpty, loreNow;
        Vector2 canvas;
        float codeWait, codeWaitNew;

        public Mode Now { get; private set; }
        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool Busy { get; private set; }
        public LoginFlow Flow { get; private set; }
        public FactionPicks Picks { get; private set; }
        public string Error { get { return err.text; } }

        public Action<string> Entered;          // 들어옴 — 환영 글
        public Action Practice;                 // 연습 대전만(오프라인)
        public Action<string> Reconnect;        // 다시 연결(서버 주소)

        public LoginScreen(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "Login"));
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .62f)); Gfx.Fill(shade.rectTransform);
            gate = Gfx.Image(root, "Gate", Gfx.Rounded(), new Color(.05f, .055f, .09f, .9f));
            Gfx.Outline(gate.rectTransform, Theme.LineGold);
            eyebrow = Gfx.Text(root, "Eyebrow", Theme.Number, 14, Theme.Gold, TextAlignmentOptions.Center); eyebrow.text = "The First Milestone";
            eyebrow.characterSpacing = 8;
            title = Gfx.Text(root, "Title", Theme.Body, 30, Theme.GoldHi, TextAlignmentOptions.Center); title.text = "모험가의 첫 돌"; title.fontStyle = FontStyles.Bold; title.characterSpacing = 6;
            lead = Gfx.Text(root, "Lead", Theme.Body, 16, Theme.Ink2, TextAlignmentOptions.Center); lead.text = "길의 첫 돌에 이름을 새기고 모험을 떠나세요.";
            tabLogin = new FlatButton(root, "TabLogin", "로그인", 17); tabNew = new FlatButton(root, "TabNew", "새 모험가", 17);

            liId = new TextBox(root, "LiId", "이름 또는 이메일", "", false, 254);
            liPw = new TextBox(root, "LiPw", "암호", "", true);
            toCode = new LinkButton(root, "ToCode", "암호 없이 · 암호를 잊었다면 — 메일 코드로 로그인");
            lcMail = new TextBox(root, "LcMail", "이메일", "", false, 254);
            sendCode = new FlatButton(root, "SendCode", "코드 받기", 15);
            lcCode = new TextBox(root, "LcCode", "코드 6자리", "메일로 온 숫자 6자리", false, 6);
            lcCode.field.contentType = TMP_InputField.ContentType.IntegerNumber;
            toLogin = new LinkButton(root, "ToLogin", "이름 · 암호로 로그인");

            nwMail = new TextBox(root, "NwMail", "이메일", "선택 — 코드 로그인 · 암호 찾기용", false, 254);
            sendCodeNew = new FlatButton(root, "SendCodeNew", "코드 받기", 15);
            nwCode = new TextBox(root, "NwCode", "코드", "6자리", false, 6);
            nwCode.field.contentType = TMP_InputField.ContentType.IntegerNumber;
            nwId = new TextBox(root, "NwId", "이름", "2~16자", false, 16);
            nwPw = new TextBox(root, "NwPw", "암호", "", true);
            nwInv = new TextBox(root, "NwInv", "초대 코드(선택)", "INV:친구이름:깃발", false, 200);
            agTerms = new CheckBox(root, "AgTerms", "이용약관 동의");
            agPriv = new CheckBox(root, "AgPriv", "개인정보 수집 · 이용 동의");
            agAge = new CheckBox(root, "AgAge", "만 14세 이상입니다");
            privacyNote = Gfx.Text(root, "PrivacyNote", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.TopLeft);
            privacyNote.textWrappingMode = TextWrappingModes.Normal;
            privacyNote.text = "수집: 이메일 · 모험가 이름 / 목적: 계정 만들기 · 로그인 · 꼭 필요한 알림 / 보유: 탈퇴할 때까지(2년 동안 들어오지 않으면 삭제). 동의하지 않으면 모험가로 등록할 수 없습니다.";
            okLine = Gfx.Text(root, "OkLine", Theme.Body, 15, Theme.Good, TextAlignmentOptions.MidlineLeft);

            pickLabel = Gfx.Text(root, "PickLabel", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.TopLeft);
            pickLabel.textWrappingMode = TextWrappingModes.Normal;
            pickLabel.text = "깃발을 최대 3개까지 무료로 고릅니다 — 진영마다 하나까지, 적어도 하나. 고른 깃발마다 기본 덱과 그 단체의 다른 카드를 1장씩 받습니다. 고르지 않은 깃발은 쓸 수 없습니다. (깃발을 누르면 이야기를 보고 고를 수 있습니다)";
            foreach (var kv in D.T.FACTIONS)
            {
                var F = kv.Value;
                var h = Gfx.Text(root, "Fac" + F.id, Theme.Body, 15, Theme.Faction(F.id), TextAlignmentOptions.Center);
                h.text = F.name + " <size=70%><color=#8a8577>" + F.en + "</color></size>";
                facHeads.Add((F.id, h));
                foreach (var g in F.groups)
                {
                    var G = D.T.GROUPS[g];
                    var box = Gfx.Image(root, "Flag" + g, Gfx.Rounded(), new Color(.06f, .07f, .11f, .92f));
                    Gfx.Outline(box.rectTransform, Theme.LineGold);
                    var emb = Gfx.Image(box.rectTransform, "Emb", ArtLib.Emblem(g), Color.white, true);
                    var nm = Gfx.Text(box.rectTransform, "Name", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.MidlineLeft); nm.text = G.name;
                    var rl = Gfx.Text(box.rectTransform, "Role", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.MidlineLeft);
                    rl.text = G.role + " · " + ElementName(G.el);
                    tiles.Add((g, box, emb, nm, rl, default(Rect)));
                }
            }
            lore = Gfx.Image(root, "Lore", Gfx.Rounded(), new Color(.04f, .045f, .075f, .95f));
            Gfx.Outline(lore.rectTransform, Theme.LineGold);
            loreEmb = Gfx.Image(lore.rectTransform, "Emb", null, Color.white, true);
            loreName = Gfx.Text(lore.rectTransform, "Name", Theme.Body, 22, Theme.GoldHi, TextAlignmentOptions.BottomLeft);
            loreMeta = Gfx.Text(lore.rectTransform, "Meta", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.TopLeft);
            loreMotto = Gfx.Text(lore.rectTransform, "Motto", Theme.Body, 15, Theme.Gold, TextAlignmentOptions.TopLeft);
            loreMotto.textWrappingMode = TextWrappingModes.Normal; loreMotto.fontStyle = FontStyles.Italic;
            loreBlurb = Gfx.Text(lore.rectTransform, "Blurb", Theme.Body, 13, Theme.Ink, TextAlignmentOptions.TopLeft);
            loreBlurb.textWrappingMode = TextWrappingModes.Normal; loreBlurb.overflowMode = TextOverflowModes.Ellipsis;
            loreEmpty = Gfx.Text(lore.rectTransform, "Empty", Theme.Body, 15, Theme.Muted, TextAlignmentOptions.Center);
            loreEmpty.text = "깃발을 누르면 그 깃발의 이야기가 여기에 펼쳐집니다."; Gfx.Fill(loreEmpty.rectTransform);
            loreNow = Gfx.Text(lore.rectTransform, "Now", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.MidlineRight);
            lorePick = new FlatButton(root, "LorePick", "이 깃발 선택", 15);
            sum = Gfx.Text(root, "Sum", Theme.Body, 14, Theme.Ink2, TextAlignmentOptions.TopLeft); sum.textWrappingMode = TextWrappingModes.Normal;

            offMsg = Gfx.Text(root, "OffMsg", Theme.Body, 17, Theme.Ink, TextAlignmentOptions.Top); offMsg.textWrappingMode = TextWrappingModes.Normal;
            server = new TextBox(root, "Server", "서버 주소", "https://…", false, 300);
            retry = new FlatButton(root, "Retry", "다시 연결", 17);
            practice = new FlatButton(root, "Practice", "연습 대전만 하기", 17);
            offline = new LinkButton(root, "Offline", "로그인하지 않고 연습 대전만 하기(보상 없음)", 14);

            hint = Gfx.Text(root, "Hint", Theme.Body, 14, Theme.Ink2, TextAlignmentOptions.TopLeft); hint.textWrappingMode = TextWrappingModes.Normal;
            err = Gfx.Text(root, "Err", Theme.Body, 15, Theme.Bad, TextAlignmentOptions.MidlineLeft); err.textWrappingMode = TextWrappingModes.Normal;
            submit = new FlatButton(root, "Submit", "관문 통과", 20);
            root.gameObject.SetActive(false);
        }

        static string ElementName(string el) { string n; return el != null && ElName.TryGetValue(el, out n) ? n : el; }

        // ── 열기 ──
        public void ShowConnecting(Vector2 size) { Begin(size); Go(Mode.Connecting); }
        public void ShowOffline(Vector2 size, string addr, string msg = null)
        {
            Begin(size);
            server.Value = addr ?? "";
            Go(Mode.Offline);
            if (msg != null) err.text = msg;
        }
        public void Show(Vector2 size, Net net, string msg = null)
        {
            Begin(size);
            Flow = new LoginFlow(net);
            Picks = new FactionPicks(D);
            foreach (var t in new[] { liPw, lcCode, nwCode, nwPw }) t.Value = "";
            agTerms.On = agPriv.On = agAge.On = false;
            Go(Mode.Login);
            if (msg != null) err.text = msg;
        }
        public void Hide() { root.gameObject.SetActive(false); }

        void Begin(Vector2 size)
        {
            canvas = size;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var s = bg.sprite;
            if (s != null)
            {
                float ar = s.rect.width / s.rect.height, w = size.x, h = w / ar;
                if (h < size.y) { h = size.y; w = h * ar; }
                Gfx.Place(bg.rectTransform, new Rect((size.x - w) / 2, (size.y - h) / 2, w, h));
            }
            Busy = false;
        }

        public void Go(Mode m)
        {
            Now = m; err.text = ""; hint.text = "";
            if (m == Mode.Code) hint.text = "이메일을 넣고 '코드 받기'를 누르면 6자리 코드가 메일로 갑니다(10분 동안). 처음 오는 주소면 새 모험가 등록으로 이어집니다.";
            Layout();
            var first = m == Mode.Login ? liId : m == Mode.Code ? lcMail : m == Mode.New ? (nwMail.Visible ? nwMail : nwId) : null;
            if (first != null && Application.isPlaying) first.Focus();
        }

        // ── 자리 ──
        void Layout()
        {
            float W = canvas.x, H = canvas.y, cx = W / 2;
            bool login = Now == Mode.Login, code = Now == Mode.Code, nw = Now == Mode.New, off = Now == Mode.Offline, conn = Now == Mode.Connecting;
            bool codeOn = Flow != null && Flow.CodeOn;
            bool hasTicket = Flow != null && Flow.Ticket != null;

            foreach (var t in new[] { liId, liPw }) t.Show(login);
            toCode.Show(login && codeOn);
            foreach (var t in new[] { lcMail, lcCode }) t.Show(code);
            sendCode.bg.gameObject.SetActive(code); toLogin.Show(code);
            nwMail.Show(nw && codeOn && !hasTicket); nwCode.Show(nw && codeOn && !hasTicket); sendCodeNew.bg.gameObject.SetActive(nw && codeOn && !hasTicket);
            foreach (var t in new[] { nwId, nwPw, nwInv }) t.Show(nw);
            foreach (var c in new[] { agTerms, agPriv, agAge }) c.Show(nw);
            privacyNote.gameObject.SetActive(nw); pickLabel.gameObject.SetActive(nw); sum.gameObject.SetActive(nw); lore.gameObject.SetActive(nw);
            okLine.gameObject.SetActive(nw && hasTicket);
            foreach (var h in facHeads) h.head.gameObject.SetActive(nw);
            foreach (var t in tiles) t.box.gameObject.SetActive(nw);
            lorePick.bg.gameObject.SetActive(nw && Picks != null && Picks.View != null);
            offMsg.gameObject.SetActive(off || conn); server.Show(off); retry.bg.gameObject.SetActive(off); practice.bg.gameObject.SetActive(off);
            offline.Show(login || code);
            tabLogin.bg.gameObject.SetActive(!off && !conn); tabNew.bg.gameObject.SetActive(!off && !conn);
            submit.bg.gameObject.SetActive(login || code || nw);
            hint.gameObject.SetActive(code); err.gameObject.SetActive(!conn);
            tabLogin.Style(login || code); tabNew.Style(nw);
            submit.label.text = code ? "코드로 관문 통과" : nw ? "모험가 등록" : "관문 통과";
            submit.Style(true);

            if (nw) { LayoutNew(W, H); return; }

            float gh = off ? 480 : conn ? 360 : login ? 580 : 620;
            float gw = 600, gx = cx - gw / 2, gy = Mathf.Max(16, (H - gh) / 2);
            Gfx.Place(gate.rectTransform, new Rect(gx, gy, gw, gh));
            Gfx.Place(eyebrow.rectTransform, new Rect(gx, gy + 26, gw, 22));
            Gfx.Place(title.rectTransform, new Rect(gx, gy + 50, gw, 52));
            Gfx.Place(lead.rectTransform, new Rect(gx, gy + 104, gw, 24));
            tabLogin.Place(new Rect(cx - 140, gy + 142, 136, 40)); tabNew.Place(new Rect(cx + 4, gy + 142, 136, 40));
            float fx = gx + 60, fw = gw - 120, y = gy + 222;
            if (conn)
            {
                offMsg.text = "서버에 닿는 중…";
                Gfx.Place(offMsg.rectTransform, new Rect(gx + 40, gy + 200, gw - 80, 60));
                return;
            }
            if (off)
            {
                offMsg.text = "서버에 닿지 않습니다.\n지금은 컴퓨터와 연습 대전만 할 수 있습니다(보상 · 기록 없음).";
                Gfx.Place(offMsg.rectTransform, new Rect(gx + 40, gy + 150, gw - 80, 70));
                server.Place(new Rect(fx, gy + 270, fw, 44));
                Gfx.Place(err.rectTransform, new Rect(fx, gy + 322, fw, 44));
                retry.Place(new Rect(fx, gy + 378, fw / 2 - 6, 52)); practice.Place(new Rect(fx + fw / 2 + 6, gy + 378, fw / 2 - 6, 52));
                retry.Style(true); practice.Style(false);
                return;
            }
            if (login)
            {
                liId.Place(new Rect(fx, y, fw, 46)); liPw.Place(new Rect(fx, y + 80, fw, 46));
                Gfx.Place(err.rectTransform, new Rect(fx, y + 132, fw, 44));
                submit.Place(new Rect(fx, y + 182, fw, 54));
                toCode.Place(new Rect(fx, y + 248, fw, 30));
                offline.Place(new Rect(fx, y + 300, fw, 30));
            }
            else
            {
                lcMail.Place(new Rect(fx, y, fw - 140, 46)); sendCode.Place(new Rect(fx + fw - 130, y, 130, 46));
                sendCode.Style(false);
                lcCode.Place(new Rect(fx, y + 80, fw, 46));
                Gfx.Place(hint.rectTransform, new Rect(fx, y + 132, fw, 44));
                Gfx.Place(err.rectTransform, new Rect(fx, y + 178, fw, 30));
                submit.Place(new Rect(fx, y + 212, fw, 54));
                toLogin.Place(new Rect(fx, y + 274, fw, 28));
                offline.Place(new Rect(fx, y + 310, fw, 28));
            }
        }

        // 새 모험가: 왼쪽 = 머리 · 칸 · 동의 · 등록, 오른쪽 = 깃발 9 · 이야기 판 · 고른 것
        void LayoutNew(float W, float H)
        {
            float lw = 500, rw = 780, gap = 44, total = lw + gap + rw;
            float x0 = (W - total) / 2, y0 = Mathf.Max(0, (H - 720) / 2);
            Gfx.Place(gate.rectTransform, new Rect(x0 - 30, y0 + 12, total + 60, 696));
            Gfx.Place(eyebrow.rectTransform, new Rect(x0, y0 + 28, lw, 20));
            Gfx.Place(title.rectTransform, new Rect(x0, y0 + 48, lw, 46));
            Gfx.Place(lead.rectTransform, new Rect(x0, y0 + 94, lw, 22));
            tabLogin.Place(new Rect(x0 + lw / 2 - 140, y0 + 124, 136, 36)); tabNew.Place(new Rect(x0 + lw / 2 + 4, y0 + 124, 136, 36));
            float y = y0 + 194;
            if (Flow.Ticket != null)
            {
                okLine.text = "이메일 확인됨 — " + (Flow.Mask ?? "") + " <size=80%>(" + Flow.Minutes + "분 안에 등록해 주세요)</size>";
                Gfx.Place(okLine.rectTransform, new Rect(x0, y - 20, lw, 40));
                y += 34;
            }
            else if (Flow.CodeOn)
            {
                nwMail.field.placeholder.GetComponent<TMP_Text>().text = Flow.EmailRequired ? "코드를 받을 주소" : "선택 — 코드 로그인 · 암호 찾기용";
                nwMail.Place(new Rect(x0, y, 250, 40)); sendCodeNew.Place(new Rect(x0 + 258, y, 104, 40)); sendCodeNew.Style(false);
                nwCode.Place(new Rect(x0 + 370, y, lw - 370, 40));
                y += 66;
            }
            nwPw.field.placeholder.GetComponent<TMP_Text>().text = Flow.PwMin + "자 이상" + (Flow.Ticket != null || Flow.EmailRequired ? " (비우면 메일 코드로만)" : "");
            nwId.Place(new Rect(x0, y, lw / 2 - 6, 40)); nwPw.Place(new Rect(x0 + lw / 2 + 6, y, lw / 2 - 6, 40));
            y += 66;
            nwInv.Place(new Rect(x0, y, lw, 40));
            y += 50;
            agTerms.Place(new Rect(x0, y, lw, 28)); agPriv.Place(new Rect(x0, y + 30, lw, 28)); agAge.Place(new Rect(x0, y + 60, lw, 28));
            Gfx.Place(privacyNote.rectTransform, new Rect(x0, y + 94, lw, 48));
            y += 146;
            Gfx.Place(err.rectTransform, new Rect(x0, y, lw, 40));
            float sy = Mathf.Min(y + 44, y0 + 640);
            submit.Place(new Rect(x0, sy, lw, 52));

            float rx = x0 + lw + gap;
            Gfx.Place(pickLabel.rectTransform, new Rect(rx, y0 + 30, rw, 54));
            float colW = (rw - 24) / 3, ty = y0 + 92;
            int fi = 0;
            foreach (var kv in D.T.FACTIONS)
            {
                var F = kv.Value; float colX = rx + fi * (colW + 12);
                Gfx.Place(facHeads[fi].head.rectTransform, new Rect(colX, ty, colW, 24));
                for (int i = 0; i < F.groups.Count; i++)
                {
                    int k = tiles.FindIndex(t => t.g == F.groups[i]);
                    var a = new Rect(colX, ty + 30 + i * 72, colW, 64);
                    var t = tiles[k]; t.at = a; tiles[k] = t;
                    Gfx.Place(t.box.rectTransform, a);
                    Gfx.Place(t.emb.rectTransform, new Rect(6, 4, 56, 56));
                    Gfx.Place(t.name.rectTransform, new Rect(68, 8, a.width - 74, 26));
                    Gfx.Place(t.role.rectTransform, new Rect(68, 34, a.width - 74, 20));
                }
                fi++;
            }
            float ly = ty + 30 + 3 * 72 + 6;
            Gfx.Place(lore.rectTransform, new Rect(rx, ly, rw, 200));
            Gfx.Place(sum.rectTransform, new Rect(rx, ly + 208, rw, 44));
            RefreshPicks();
        }

        void RefreshPicks()
        {
            if (Picks == null) return;
            foreach (var t in tiles)
            {
                bool on = Picks.IsPicked(t.g), view = Picks.View == t.g;
                var line = t.box.transform.Find("Line").GetComponent<Image>();
                line.color = on ? Theme.Group(t.g) : view ? Theme.GoldHi : Theme.LineGold;
                line.pixelsPerUnitMultiplier = on ? .75f : view ? .85f : 1;   // 고른 것: 조금만 굵게
                t.box.color = on ? new Color(.14f, .13f, .1f, .96f) : new Color(.06f, .07f, .11f, .92f);
                t.name.color = on ? Theme.GoldHi : Theme.Ink;
            }
            sum.text = Picks.Summary;
            var v = Picks.View;
            bool has = v != null;
            loreEmpty.gameObject.SetActive(!has);
            foreach (var x in new Component[] { loreEmb, loreName, loreMeta, loreMotto, loreBlurb, loreNow }) x.gameObject.SetActive(has);
            lorePick.bg.gameObject.SetActive(has && Now == Mode.New);
            if (!has) return;
            var G = D.T.GROUPS[v]; var F = D.T.FACTIONS[G.faction];
            var r = lore.rectTransform.sizeDelta; var lp = lore.rectTransform.anchoredPosition;
            loreEmb.sprite = ArtLib.Emblem(v);
            Gfx.Place(loreEmb.rectTransform, new Rect(14, 14, 84, 84));
            loreName.text = G.name + " <size=60%><color=#b9b2a0>" + G.en + "</color></size>";
            loreName.color = Color.Lerp(Theme.GoldHi, Theme.Group(v), .35f);
            Gfx.Place(loreName.rectTransform, new Rect(112, 12, r.x - 126, 34));
            loreMeta.text = F.name + " · " + G.role + " · " + ElementName(G.el);
            Gfx.Place(loreMeta.rectTransform, new Rect(112, 48, r.x - 126, 20));
            loreMotto.text = "“" + G.motto + "”";
            Gfx.Place(loreMotto.rectTransform, new Rect(112, 70, r.x - 126, 40));
            loreBlurb.text = G.blurb;
            Gfx.Place(loreBlurb.rectTransform, new Rect(14, 108, r.x - 28, r.y - 108 - 46));
            lorePick.label.text = Picks.ButtonLabel;
            var cur = Picks.CurrentOf(v);
            loreNow.text = cur != null && cur != v ? "지금 " + F.name + ": " + D.T.GROUPS[cur].name : "";
            Gfx.Place(loreNow.rectTransform, new Rect(14, r.y - 42, r.x - 214, 32));
            lorePick.Place(new Rect(lp.x + r.x - 186, -lp.y + r.y - 46, 172, 38));
            lorePick.Style(cur != v);
        }

        // ── 매 프레임: 코드 받기 쉼(60초) ──
        public void Tick(float dt)
        {
            if (!Open) return;
            if (codeWait > 0) { codeWait -= dt; sendCode.label.text = codeWait > 0 ? "다시 받기 " + Mathf.CeilToInt(codeWait) + "초" : "코드 받기"; sendCode.Enabled = codeWait <= 0; }
            if (codeWaitNew > 0) { codeWaitNew -= dt; sendCodeNew.label.text = codeWaitNew > 0 ? Mathf.CeilToInt(codeWaitNew) + "초" : "코드 받기"; sendCodeNew.Enabled = codeWaitNew <= 0; }
        }

        // Tab = 다음 칸 · Enter = 보내기 · Esc = 뒤로(메일 코드 → 로그인)
        public bool Keys(Keyboard kbd)
        {
            if (!Open || kbd == null) return false;
            if (kbd.tabKey.wasPressedThisFrame)
            {
                var order = new List<TextBox>();
                foreach (var t in new[] { liId, liPw, lcMail, lcCode, nwMail, nwCode, nwId, nwPw, nwInv, server }) if (t.Visible) order.Add(t);
                if (order.Count > 0)
                {
                    int i = order.FindIndex(t => t.Focused);
                    bool backTab = kbd.shiftKey.isPressed;
                    var next = order[(i < 0 ? 0 : i + (backTab ? order.Count - 1 : 1)) % order.Count];
                    next.Focus();
                }
                return true;
            }
            if (kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame)
            {
                if (Now == Mode.Offline) DoRetry(); else if (Now != Mode.Connecting) Submit();
                return true;
            }
            if (kbd.escapeKey.wasPressedThisFrame && Now == Mode.Code) { Go(Mode.Login); return true; }
            return false;
        }

        // ── 누르기 ──
        public void Tap(Vector2 p)
        {
            if (!Open || Busy) return;
            if (Now == Mode.Offline)
            {
                if (retry.Hit(p, Vector2.zero)) DoRetry();
                else if (practice.Hit(p, Vector2.zero) && Practice != null) Practice();
                return;
            }
            if (Now == Mode.Connecting) return;
            if (tabLogin.Hit(p, Vector2.zero)) { if (Now != Mode.Login) Go(Mode.Login); return; }
            if (tabNew.Hit(p, Vector2.zero)) { if (Now != Mode.New) Go(Mode.New); return; }
            if (offline.Hit(p) && Practice != null) { Practice(); return; }
            if (toCode.Hit(p)) { Go(Mode.Code); return; }
            if (toLogin.Hit(p)) { Go(Mode.Login); return; }
            if (sendCode.Hit(p, Vector2.zero)) { SendCode(false); return; }
            if (sendCodeNew.Hit(p, Vector2.zero)) { SendCode(true); return; }
            if (submit.Hit(p, Vector2.zero)) { Submit(); return; }
            if (Now == Mode.New)
            {
                foreach (var c in new[] { agTerms, agPriv, agAge }) if (c.Hit(p)) { c.Toggle(); Sfx.Play("ui_deck"); return; }
                foreach (var t in tiles) if (t.at.Contains(p)) { Picks.Look(t.g); RefreshPicks(); Sfx.Play("ui_deck"); return; }
                if (lorePick.Hit(p, Vector2.zero)) { Picks.Toggle(); RefreshPicks(); Sfx.Play("ui_deck"); return; }
            }
        }

        // 시험 손잡이: 이름표로 칸 채우기 · 동의 · 깃발 보기
        public TextBox Field(string name)
        {
            switch (name)
            {
                case "liId": return liId; case "liPw": return liPw; case "lcMail": return lcMail; case "lcCode": return lcCode;
                case "nwMail": return nwMail; case "nwCode": return nwCode; case "nwId": return nwId; case "nwPw": return nwPw; case "nwInv": return nwInv;
                case "server": return server;
            }
            return null;
        }
        public void AgreeAll() { agTerms.On = agPriv.On = agAge.On = true; foreach (var c in new[] { agTerms, agPriv, agAge }) c.Refresh(); }
        public Rect TileRect(string g) { var t = tiles.Find(x => x.g == g); return t.at; }
        public Rect SubmitRect { get { var a = submit.bg.rectTransform; return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y); } }

        void DoRetry() { if (Reconnect != null) Reconnect(server.Value.Trim()); }

        async void SendCode(bool forNew)
        {
            if (Flow == null) return;
            var r = await Run(() => Flow.SendCode((forNew ? nwMail : lcMail).Value));
            if (r == null) return;
            if (r.kind == FlowKind.Fail) { err.text = r.msg; return; }
            err.text = "";
            if (forNew) { codeWaitNew = 60; err.text = "<color=#7fd49a>" + r.msg + "</color>"; }
            else { codeWait = 60; hint.text = r.msg; }
            (forNew ? nwCode : lcCode).Focus();
        }

        public async void Submit() { await SubmitAsync(); }

        // 보내고 결과까지(시험은 이것을 기다린다)
        public async Task<FlowResult> SubmitAsync()
        {
            if (Flow == null || Busy) return null;
            FlowResult r;
            if (Now == Mode.Login) r = await Run(() => Flow.Login(liId.Value, liPw.Value));
            else if (Now == Mode.Code) r = await Run(() => Flow.VerifyCode(lcMail.Value, lcCode.Value));
            else if (Now == Mode.New)
            {
                var f = new LoginFlow.Form { mail = nwMail.Visible ? nwMail.Value : null, code = nwCode.Value, name = nwId.Value, pw = nwPw.Value, invite = nwInv.Value, groups = Picks.Chosen, terms = agTerms.On, privacy = agPriv.On, age14 = agAge.On };
                r = await Run(() => Flow.Register(f));
                if (r != null && r.kind == FlowKind.Fail && Flow.Ticket != null) Layout();   // 메일은 확인됨 → 줄을 바꿔 둔다
            }
            else return null;
            if (r == null) return null;
            if (r.kind == FlowKind.Fail) { err.text = r.msg; Sfx.Play("deny"); return r; }
            if (r.kind == FlowKind.NeedSignup) { Go(Mode.New); err.text = "<color=#7fd49a>" + r.msg + "</color>"; return r; }
            Sfx.Play("login_ok");
            Hide();
            if (Entered != null) Entered(r.msg);
            return r;
        }

        async Task<FlowResult> Run(Func<Task<FlowResult>> f)
        {
            Busy = true; submit.Enabled = false; submit.Style(true);
            try { return await f(); }
            catch (Exception e) { return FlowResult.Fail("오류: " + e.Message); }
            finally { Busy = false; submit.Enabled = true; if (Open) submit.Style(true); }
        }
    }
}
