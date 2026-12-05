using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 8: 시작 화면 — 내 깃발(9) · 상대(무작위 또는 고르기) · 컴퓨터 보통/어려움 · 대전 시작 · 컴퓨터끼리 보기 · 자체 검사 줄.
    public sealed class StartScreen
    {
        public enum Pick { None, Start, Watch, Resume, FxDemo, Account }

        readonly RectTransform root;
        readonly Image bg;
        readonly TMP_Text title, mineHead, oppHead, levelHead, check;
        readonly List<(string g, Image box, Image emb, TMP_Text name)> mine = new List<(string, Image, Image, TMP_Text)>();
        readonly List<(string g, Image box, Image emb, TMP_Text name)> opp = new List<(string, Image, Image, TMP_Text)>();
        readonly FlatButton normal, hard, start, watch, resume, demo;
        public string ResumeLabel;   // 이어할 판이 있으면 단추 글(없으면 null — 단추를 숨김)
        // 6단계 Task 2: 오른쪽 위 계정 줄(로그인한 이름 · 금화 / 오프라인) + 단추(로그아웃 · 로그인) — 둘 다 null이면 숨김
        public string AccountLine, AccountButton;
        readonly TMP_Text account;
        readonly FlatButton accountBtn;
        Vector2 canvas;

        public string MyGroup { get; private set; }
        public string OppGroup { get; private set; }   // null = 무작위
        public string Level { get; private set; } = "normal";

        public StartScreen(RectTransform parent, GameData D)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Start"));
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("menu/menu_bg"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .55f)); Gfx.Fill(shade.rectTransform);
            title = Gfx.Text(root, "Title", Theme.Title, 64, Theme.GoldHi, TextAlignmentOptions.Center); title.text = "ETHERION";
            mineHead = Gfx.Text(root, "MineHead", Theme.Body, 18, Theme.Ink, TextAlignmentOptions.MidlineLeft); mineHead.text = "내 깃발";
            oppHead = Gfx.Text(root, "OppHead", Theme.Body, 18, Theme.Ink, TextAlignmentOptions.MidlineLeft); oppHead.text = "상대";
            levelHead = Gfx.Text(root, "LevelHead", Theme.Body, 18, Theme.Ink, TextAlignmentOptions.MidlineLeft); levelHead.text = "컴퓨터";
            foreach (var g in D.Manifest.groups) { mine.Add(Tile(g, D, "M")); }
            opp.Add(Tile(null, D, "O"));
            foreach (var g in D.Manifest.groups) { opp.Add(Tile(g, D, "O")); }
            normal = new FlatButton(root, "Normal", "보통"); hard = new FlatButton(root, "Hard", "어려움");
            start = new FlatButton(root, "Start", "대전 시작", 20); watch = new FlatButton(root, "Watch", "컴퓨터끼리 보기");
            resume = new FlatButton(root, "Resume", "이어하기", 17);
            demo = new FlatButton(root, "FxDemo", "연출 시연", 16);   // 4단계 Task 8
            account = Gfx.Text(root, "Account", Theme.Body, 15, Theme.Ink2, TextAlignmentOptions.MidlineRight);
            accountBtn = new FlatButton(root, "AccountBtn", "로그아웃", 14);
            check = Gfx.Text(root, "Check", Theme.Body, 14, Theme.Muted, TextAlignmentOptions.Center);
            MyGroup = D.Manifest.groups[0];
            OppGroup = null;
        }

        (string, Image, Image, TMP_Text) Tile(string g, GameData D, string side)
        {
            var box = Gfx.Image(root, side + "Tile" + (g ?? "Rand"), Gfx.Rounded(), new Color(.06f, .07f, .11f, .9f));
            Gfx.Outline(box.rectTransform, Theme.LineGold);
            var emb = Gfx.Image(box.rectTransform, "Emb", g != null ? ArtLib.Emblem(g) : null, Color.white, true);
            string nm = g == null ? "무작위" : D.T.GROUPS != null && D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name : g;
            var t = Gfx.Text(box.rectTransform, "Name", Theme.Body, 13, Theme.Ink, TextAlignmentOptions.Center); t.text = nm;
            t.textWrappingMode = TextWrappingModes.Normal;
            if (side == "O") t.fontSize = 11;
            if (g == null) { emb.gameObject.SetActive(false); t.fontSize = 18; }
            return (g, box, emb, t);
        }

        public bool Open { get { return root.gameObject.activeSelf; } }
        public void Hide() { root.gameObject.SetActive(false); }

        public void Show(Vector2 size)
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
            float W = size.x, cx = W / 2;
            Gfx.Place(title.rectTransform, new Rect(0, 26, W, 80));
            float tw = 112, gap = 10, rowW = 9 * tw + 8 * gap, x0 = cx - rowW / 2;
            Gfx.Place(mineHead.rectTransform, new Rect(x0, 118, 300, 26));
            for (int i = 0; i < mine.Count; i++) PlaceTile(mine[i], new Rect(x0 + i * (tw + gap), 148, tw, 128));
            float ow = 92, orow = 10 * ow + 9 * 8, ox0 = cx - orow / 2;
            Gfx.Place(oppHead.rectTransform, new Rect(ox0, 298, 300, 26));
            for (int i = 0; i < opp.Count; i++) PlaceTile(opp[i], new Rect(ox0 + i * (ow + 8), 328, ow, 104));
            Gfx.Place(levelHead.rectTransform, new Rect(cx - 220, 456, 100, 40));
            normal.Place(new Rect(cx - 110, 456, 110, 40)); hard.Place(new Rect(cx + 10, 456, 110, 40));
            start.Place(new Rect(cx - 230, 530, 220, 56)); watch.Place(new Rect(cx + 10, 530, 220, 56));
            demo.Place(new Rect(cx + 250, 530, 150, 56));
            resume.Place(new Rect(cx - 230, 598, 460, 40));
            resume.bg.gameObject.SetActive(ResumeLabel != null);
            if (ResumeLabel != null) resume.label.text = ResumeLabel;
            Gfx.Place(check.rectTransform, new Rect(0, size.y - 40, W, 24));
            account.gameObject.SetActive(AccountLine != null); account.text = AccountLine ?? "";
            Gfx.Place(account.rectTransform, new Rect(W - 560, 20, 420, 36));
            accountBtn.bg.gameObject.SetActive(AccountButton != null);
            if (AccountButton != null) accountBtn.label.text = AccountButton;
            accountBtn.Place(new Rect(W - 128, 20, 108, 36));
            Restyle();
        }

        static void PlaceTile((string g, Image box, Image emb, TMP_Text name) t, Rect a)
        {
            Gfx.Place(t.box.rectTransform, a);
            Gfx.Place(t.emb.rectTransform, new Rect(a.width * .14f, 8, a.width * .72f, a.height - 44));
            Gfx.Place(t.name.rectTransform, t.g == null ? new Rect(4, 0, a.width - 8, a.height) : new Rect(4, a.height - 38, a.width - 8, 34));
        }

        void Restyle()
        {
            foreach (var t in mine) Mark(t.box, t.g == MyGroup, t.g);
            foreach (var t in opp) Mark(t.box, t.g == OppGroup, t.g);
            normal.Style(Level == "normal"); hard.Style(Level == "hard");
            start.Style(true); watch.Style(false); demo.Style(false); accountBtn.Style(false);
        }

        static void Mark(Image box, bool on, string g)
        {
            var line = box.transform.Find("Line").GetComponent<Image>();
            line.color = on ? (g != null ? Theme.Group(g) : Theme.GoldHi) : Theme.LineGold;
            line.pixelsPerUnitMultiplier = on ? .75f : 1;   // 고른 것: 조금만 굵게(두꺼운 둥근 테가 타원처럼 보이던 것)
            box.color = on ? new Color(.13f, .12f, .1f, .95f) : new Color(.06f, .07f, .11f, .9f);
        }

        static bool Hit(Image im, Vector2 p)
        {
            var a = im.rectTransform.anchoredPosition; var s = im.rectTransform.sizeDelta;
            return new Rect(a.x, -a.y, s.x, s.y).Contains(p);
        }

        public Pick Tap(Vector2 p)
        {
            if (!Open) return Pick.None;
            foreach (var t in mine) if (Hit(t.box, p)) { MyGroup = t.g; Restyle(); return Pick.None; }
            foreach (var t in opp) if (Hit(t.box, p)) { OppGroup = t.g; Restyle(); return Pick.None; }
            if (normal.Hit(p, Vector2.zero)) { Level = "normal"; Restyle(); return Pick.None; }
            if (hard.Hit(p, Vector2.zero)) { Level = "hard"; Restyle(); return Pick.None; }
            if (start.Hit(p, Vector2.zero)) return Pick.Start;
            if (watch.Hit(p, Vector2.zero)) return Pick.Watch;
            if (resume.Hit(p, Vector2.zero)) return Pick.Resume;
            if (demo.Hit(p, Vector2.zero)) return Pick.FxDemo;
            if (accountBtn.Hit(p, Vector2.zero)) return Pick.Account;
            return Pick.None;
        }

        // 자체 검사(작업 스레드) — 결과를 아래 줄에
        public void RunSelfCheck(GameData D)
        {
            SelfCheckFile cases;
            try { cases = DataBundle.SelfCheckCases(); }
            catch (Exception e) { check.text = "자체 검사 데이터 오류: " + e.Message; return; }
            check.text = "자체 검사 중…";
            var t = check;
            Task.Run(() =>
            {
                try
                {
                    var r = SelfCheck.Run(D, cases, null);
                    MainThread.Post(() => { if (t != null) t.text = (r.Ok ? "<color=#8fd18f>자체 검사 통과 " : "<color=#ff7a6a>자체 검사 실패 ") + r.Line + "</color> · " + Application.version; });
                }
                catch (Exception e) { MainThread.Post(() => { if (t != null) t.text = "자체 검사 오류: " + e.Message; }); }
            });
        }
    }
}
