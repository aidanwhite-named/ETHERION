using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 8: 퀘스트 수첩(js/journal.js showJournal · PC 배치) — 위 띠 아래 왼쪽 = 탭 다섯(받을 것의 수), 오른쪽 = 고른 탭(굴림).
    //   일일 · 주간(퀘스트 받기 · 바꾸기 · 별 자리 상자) / 업적 · 칭호(칭호 달기 · 분류별 업적 받기) / 카드 도감(깃발 고르기 · 장수 % · 단계 보상 · 카드 칸) /
    //   온라인 등급(이번 시즌 · 지난 시즌 보상 · 등급표) / 다시보기(이 기기에 남은 컴퓨터 판 5개 — 보기 · 지우기).
    //   받기는 모두 서버 op(Net.Run) — 답의 me로 다시 그린다. 필멸자 · 관리자는 보기만(웹과 같은 글).
    public sealed class JournalScreen : HotPanel
    {
        const float SideW = 260;
        readonly RectTransform root, side, page;
        readonly Image bg;
        readonly List<Hot> sideHots = new List<Hot>(), pageHots = new List<Hot>();
        readonly List<Scroller> pageScr = new List<Scroller>();
        Vector2 canvas; Rect mainR;
        public Net Net;
        public JObject Me;
        public string Tab = "quest", Flag;
        public Action<string> Toast;
        public Action<string> Act;    // "changed" · "replay:<번호>"
        public Func<List<ReplayRec>> Replays;   // 이 기기의 다시보기(없으면 빈 목록)
        public Action<int> RemoveReplay;
        bool busy;
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;

        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool Dragging { get { return downIn && moved; } }
        public JournalData J { get { return new JournalData(D, Me); } }

        public JournalScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Journal"));
            var night = Gfx.Image(root, "Night", null, Theme.Night); Gfx.Fill(night.rectTransform);
            bg = Gfx.Image(root, "Bg", ArtLib.Ui("shop/shop_lindear"), Color.white);
            var shade = Gfx.Image(root, "Shade", null, new Color(.02f, .02f, .04f, .8f)); Gfx.Fill(shade.rectTransform);
            side = Gfx.Fill(Gfx.Node(root, "Side")); page = Gfx.Fill(Gfx.Node(root, "Page"));
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, JObject me, Net net, string tab = null)
        {
            canvas = size; Me = me; Net = net; if (tab != null) Tab = tab;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float W = size.x, H = size.y;
            var s = bg.sprite;
            if (s != null) { float ar = s.rect.width / s.rect.height, w = W, h = w / ar; if (h < H) { h = H; w = h * ar; } Gfx.Place(bg.rectTransform, new Rect((W - w) / 2, (H - h) / 2, w, h)); }
            mainR = new Rect(14 + SideW + 12, TopBar.Height + 10, W - 14 - SideW - 12 - 14, H - TopBar.Height - 20);
            Draw();
            _ = Sync();
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; }
        public void Refresh(JObject me) { Me = me; if (Open) Draw(); }

        // 열 때 한 번: 오늘 · 이번 주가 바뀌었으면 서버가 새로 뽑는다(questSync)
        public async Task Sync()
        {
            if (Net == null || !J.Ok) return;
            await Net.Run("questSync");
            Me = Net.Me; if (Open) Draw();
            Act?.Invoke("changed");
        }

        public void Draw()
        {
            if (!Open) return;
            DrawSide(); DrawPage();
        }

        void DrawSide()
        {
            Kill(side); sideHots.Clear(); cur = sideHots; curScr = pageScr;
            float x = 14, y = TopBar.Height + 10, w = SideW;
            var plate = Box(side, new Rect(x, y, w, 70), new Color(.08f, .07f, .05f, .95f), Theme.Gold);
            Txt(plate.transform, new Rect(16, 8, w - 24, 26), "퀘스트 수첩", 20, Theme.GoldHi);
            var e = Txt(plate.transform, new Rect(16, 36, w - 24, 18), "Adventurer's Journal", 11, Theme.Ink2); e.font = Theme.Number;
            y += 80;
            var j = J;
            foreach (var (k, name) in new[] { ("quest", "일일 · 주간"), ("ach", "업적 · 칭호"), ("book", "카드 도감"), ("rank", "온라인 등급"), ("replay", "다시보기") })
            {
                bool on = Tab == k; var r = new Rect(x, y, w, 50);
                Box(side, r, on ? new Color(.22f, .17f, .08f, .96f) : new Color(.06f, .065f, .1f, .94f), on ? Theme.Gold : Theme.LineGold);
                Txt(side, new Rect(x + 16, y + 12, w - 70, 26), name, 17, on ? Theme.GoldHi : Theme.Ink);
                int n = j.Dot(k);
                if (n > 0) { var b = Box(side, new Rect(x + w - 50, y + 13, 36, 24), Theme.Bad); Txt(b.transform, new Rect(0, 0, 36, 24), n.ToString(), 13, Color.white, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold; }
                string kk = k; HotAdd("tab:" + k, r, () => SetTab(kk));
                y += 56;
            }
            if (!j.Ok) Txt(side, new Rect(x + 4, y + 6, w - 8, 120), "필멸자 · 관리자 계정은 퀘스트 · 업적 · 등급 보상이 없습니다. '새 모험가'로 등록하면 퀘스트를 쓸 수 있습니다.", 13, new Color(.94f, .62f, .5f), TextAlignmentOptions.TopLeft, true);
            else Txt(side, new Rect(x + 4, y + 6, w - 8, 120), "진행은 서버가 셉니다 — 로그인한 컴퓨터 판 · 온라인 판의 결과가 서버에서 검산되면 올라갑니다.", 12, Theme.Muted, TextAlignmentOptions.TopLeft, true);
        }
        public void SetTab(string k) { if (Tab != k) keepScroll.Remove("page"); Tab = k; Sfx.Play("ui_click", .5f); Draw(); }

        void DrawPage()
        {
            foreach (var s in pageScr) keepScroll[s.key] = s.scroll;
            Kill(page); pageHots.Clear(); pageScr.Clear(); cur = pageHots; curScr = pageScr;
            Box(page, mainR, new Color(.045f, .05f, .08f, .92f), Theme.LineGold);
            var j = J;
            string[] heads = { "quest", "LINDEAR JOURNAL · QUESTS", "ach", "LINDEAR JOURNAL · DEEDS", "book", "LINDEAR JOURNAL · CODEX", "rank", "LINDEAR JOURNAL · RANK", "replay", "LINDEAR JOURNAL · REPLAYS" };
            string eyebrow = heads[Array.IndexOf(heads, Tab) + 1];
            string title = Tab == "quest" ? "일일 · 주간 퀘스트" : Tab == "ach" ? "업적 · 칭호" : Tab == "book" ? "카드 도감" : Tab == "rank" ? "온라인 등급" : "다시보기";
            var e = Txt(page, new Rect(mainR.x + 18, mainR.y + 10, mainR.width - 36, 16), eyebrow, 12, Theme.Gold); e.font = Theme.Number; e.characterSpacing = 3;
            Txt(page, new Rect(mainR.x + 18, mainR.y + 28, mainR.width - 36, 36), title, 26, Theme.GoldHi);
            var clip = new Rect(mainR.x + 10, mainR.y + 72, mainR.width - 20, mainR.height - 80);
            if (!j.Ok && (Tab == "quest" || Tab == "ach" || Tab == "rank"))
            { Txt(page, new Rect(clip.x + 10, clip.y + 10, clip.width - 20, 60), "필멸자 · 관리자 계정은 퀘스트 · 업적 · 등급 보상이 없습니다. '새 모험가'로 등록하면 퀘스트를 쓸 수 있습니다.", 16, Theme.Ink, TextAlignmentOptions.TopLeft, true); return; }
            // 높이를 먼저 모르니 넉넉히 만든 뒤 실제 높이로 맞춘다
            var s0 = Scroll(page, "page", clip, 6000);
            float h = Tab == "quest" ? DrawQuest(s0, j) : Tab == "ach" ? DrawAch(s0, j) : Tab == "book" ? DrawBook(s0, j) : Tab == "rank" ? DrawRank(s0, j) : DrawReplays(s0);
            s0.height = h + 10; Gfx.Place(s0.content, new Rect(0, 0, clip.width, Mathf.Max(h + 10, clip.height))); s0.Clamp();
        }

        // 막대(웹 jr-bar)
        void Bar(Transform p, Rect r, double n, double goal, Color c)
        {
            Box(p, r, new Color(.02f, .02f, .03f, .9f), new Color(Theme.LineGold.r, Theme.LineGold.g, Theme.LineGold.b, .6f));
            float f = goal > 0 ? Mathf.Clamp01((float)(n / goal)) : 0;
            if (f > 0) Box(p, new Rect(r.x + 2, r.y + 2, Mathf.Max(4, (r.width - 4) * f), r.height - 4), c);
        }
        float Head(Transform p, float y, float w, string title, string sub)
        {
            Txt(p, new Rect(8, y + 6, w, 28), title, 19, Theme.GoldHi);
            if (!string.IsNullOrEmpty(sub)) { Txt(p, new Rect(8, y + 34, w - 16, 20), sub, 13, Theme.Muted); return y + 58; }
            return y + 40;
        }
        static string N(double n) { return Math.Round(n).ToString("N0", System.Globalization.CultureInfo.InvariantCulture); }

        // ── 일일 · 주간 ──
        float DrawQuest(Scroller s, JournalData j)
        {
            var p = s.content; float w = s.clip.width - 8, y = 0; var Q = j.Q; var JQ = JournalData.J["quest"];
            var now = DateTime.Now;
            int all = (int)JQ["allDailySpins"]; bool bonus = Q.Value<bool?>("allBonus") == true;
            y = Head(p, y, w, "오늘의 퀘스트", "새 퀘스트까지 " + JournalData.Left(JournalData.ToNextDay(now)) + " · 셋 모두 받으면 수레바퀴 표 " + all + "장" + (bonus ? " (받음)" : ""));
            var d = j.Daily; for (int i = 0; i < d.Count; i++) { QuestRow(s, j, d[i], "daily", i, y, w); y += 70; }
            if (d.Count == 0) { Txt(p, new Rect(16, y, w, 26), "퀘스트를 읽는 중…", 14, Theme.Muted); y += 40; }
            y += 10;
            y = Head(p, y, w, "주간 퀘스트", "새 주까지 " + JournalData.Left(JournalData.ToNextWeek(now)));
            var wk = j.Weekly; for (int i = 0; i < wk.Count; i++) { QuestRow(s, j, wk[i], "weekly", i, y, w); y += 70; }
            y += 10;
            // 별 자리
            var boxes = JournalData.StarBoxes; int top = (int)boxes[boxes.Count - 1]["n"], stars = j.Stars; var sg = j.StarGot;
            y = Head(p, y, w, "별 자리  <color=#f6e2a8>별 " + stars + "</color>", "퀘스트를 받을 때마다 별(오늘 별 " + (int)JQ["starDaily"] + " · 이번 주 별 " + (int)JQ["starWeekly"] + "). 별이 모이면 상자를 엽니다. 새 주에 처음부터.");
            float tx = 40, tw = w - 120, ty = y + 34;
            Bar(p, new Rect(tx, ty, tw, 14), stars, top, Theme.Gold);
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i]; int n = (int)b["n"]; bool got = sg.Contains(i), can = stars >= n && !got;
                float cx = tx + tw * n / top;
                var r = new Rect(cx - 24, ty - 17, 48, 48);
                var bx = Box(p, r, got ? new Color(.1f, .25f, .14f, .97f) : can ? new Color(.35f, .26f, .08f, .98f) : new Color(.08f, .08f, .11f, .96f), got ? Theme.Good : can ? Theme.GoldHi : Theme.LineGold);
                Txt(bx.transform, new Rect(0, 0, 48, 48), got ? "받음" : "◆", got ? 12 : 22, got ? Color.white : can ? Theme.GoldHi : Theme.Muted, TextAlignmentOptions.Center);
                Txt(p, new Rect(cx - 40, ty + 36, 80, 18), "별 " + n, 13, can ? Theme.GoldHi : Theme.Ink2, TextAlignmentOptions.Center);
                Txt(p, new Rect(cx - 80, ty + 54, 160, 40), j.StarWhat(b), 11, Theme.Muted, TextAlignmentOptions.Top, true);
                int ii = i; if (can) HotAdd("star:" + i, r, () => _ = Claim("starClaim", "별 자리", ii), s);
            }
            return ty + 104;
        }
        void QuestRow(Scroller s, JournalData j, JObject q, string kind, int i, float y, float w)
        {
            var p = s.content; bool done = q.Value<bool?>("done") == true, got = q.Value<bool?>("got") == true;
            int n = (int?)q["n"] ?? 0, goal = (int?)q["goal"] ?? 1, gold = (int?)q["gold"] ?? 0;
            Box(p, new Rect(4, y, w, 62), got ? new Color(.05f, .07f, .06f, .85f) : done ? new Color(.12f, .1f, .05f, .95f) : new Color(.06f, .065f, .1f, .94f), done && !got ? Theme.Gold : Theme.LineGold);
            Txt(p, new Rect(18, y + 6, w - 380, 26), "<b>" + Esc(j.QuestText(q)) + "</b>", 16, got ? Theme.Muted : Theme.Ink);
            Bar(p, new Rect(18, y + 38, Mathf.Min(420, w - 400), 12), n, goal, done ? Theme.Good : Theme.Gold);
            Txt(p, new Rect(18 + Mathf.Min(420, w - 400) + 12, y + 32, 140, 22), N(n) + " / " + N(goal), 13, Theme.Ink2);
            var JQ = JournalData.J["quest"];
            Txt(p, new Rect(w - 350, y + 18, 110, 26), "<b>" + N(gold) + "</b> <size=75%>조각</size>", 16, Theme.GoldHi, TextAlignmentOptions.MidlineRight);
            Txt(p, new Rect(w - 240, y + 18, 60, 26), "별 " + (kind == "weekly" ? (int)JQ["starWeekly"] : (int)JQ["starDaily"]), 15, Theme.GoldHi);
            var br = new Rect(w - 168, y + 12, 156, 38);
            if (got) Txt(p, br, "받음", 15, Theme.Good, TextAlignmentOptions.Center);
            else if (done) { string k = kind; int ii = i; Btn(p, br, "받기", true, !busy, "q:claim:" + kind + ":" + i, () => _ = Claim("questClaim", "퀘스트", k, ii), s); }
            else if (kind == "daily" && ((int?)j.Q["reroll"] ?? 0) < (int)JQ["rerollPerDay"]) { int ii = i; Btn(p, br, "바꾸기", false, !busy, "q:reroll:" + i, () => _ = Reroll(ii), s, 14); }
        }

        // ── 업적 · 칭호 ──
        static readonly Color[] TierCol = { Color.gray, new Color32(0xc0, 0x84, 0x5a, 0xff), new Color32(0xc8, 0xcf, 0xd8, 0xff), new Color32(0xf0, 0xc0, 0x50, 0xff), new Color32(0x9f, 0xe4, 0xe8, 0xff), new Color32(0xc9, 0xa0, 0xff, 0xff) };
        float DrawAch(Scroller s, JournalData j)
        {
            var p = s.content; float w = s.clip.width - 8, y = 0;
            y = Head(p, y, w, "칭호", "업적 · 별 자리 · 도감 · 시즌 보상으로 얻습니다. 단 칭호는 이름 옆에 보입니다.");
            var titles = j.Titles; float x = 8;
            if (titles.Count == 0) { Txt(p, new Rect(12, y, w, 26), "아직 얻은 칭호가 없습니다.", 14, Theme.Muted); y += 40; }
            else
            {
                var all = new List<string> { "" }; all.AddRange(titles);
                foreach (var t in all)
                {
                    string tt = t, label = t == "" ? "달지 않음" : j.TitleName(t);
                    var c = new FilterChip(p, "T", 14); float cw = c.Want(label);
                    if (x + cw > w) { x = 8; y += 36; }
                    var r = new Rect(x, y, cw, 30); c.Place(r); c.Style((j.Title ?? "") == t, Theme.Gold);
                    HotAdd("title:" + t, r, () => _ = SetTitle(tt), s); x += cw + 6;
                }
                y += 44;
            }
            var list = JournalData.AchList; int done = list.Count(a => j.AchGot((string)a["id"]));
            var tiers = (JournalData.J["achTier"] as JArray).Select(t => (string)t).ToList();
            Txt(p, new Rect(8, y, w, 24), "이룬 업적 <b>" + done + "</b> / " + list.Count + " · " + string.Join(" → ", tiers.Skip(1)) + " 순으로 어렵습니다", 14, Theme.Ink2); y += 34;
            foreach (var cat in j.AchCats)
            {
                y = Head(p, y, w, cat, null);
                foreach (var a in list.Where(a => (string)a["cat"] == cat).OrderBy(a => (int)a["tier"]).ThenBy(a => (int)a["goal"]))
                {
                    string id = (string)a["id"]; int v = j.AchValue(a), goal = (int)a["goal"], tier = (int)a["tier"]; bool got = j.AchGot(id), can = !got && v >= goal;
                    Box(p, new Rect(4, y, w, 58), got ? new Color(.05f, .07f, .06f, .85f) : can ? new Color(.12f, .1f, .05f, .95f) : new Color(.06f, .065f, .1f, .94f), can ? Theme.Gold : Theme.LineGold);
                    var tc = TierCol[Mathf.Clamp(tier, 0, TierCol.Length - 1)];
                    var m = Box(p, new Rect(14, y + 9, 48, 40), new Color(tc.r * .3f, tc.g * .3f, tc.b * .3f, .96f), tc); Txt(m.transform, new Rect(0, 0, 48, 40), tiers[Mathf.Clamp(tier, 0, tiers.Count - 1)], 13, tc, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
                    Txt(p, new Rect(74, y + 6, w - 520, 24), "<b>" + Esc((string)a["name"]) + "</b>", 16, got ? Theme.Muted : Theme.Ink);
                    var title = (string)a["title"];
                    Txt(p, new Rect(74, y + 30, w - 520, 20), Esc((string)a["text"]) + (title != null ? " · 칭호 “" + j.TitleName(title) + "”" : ""), 12, Theme.Muted);
                    if (!got) { Bar(p, new Rect(w - 440, y + 24, 160, 12), v, goal, can ? Theme.Good : Theme.Gold); Txt(p, new Rect(w - 272, y + 18, 90, 24), N(Math.Min(v, goal)) + " / " + N(goal), 12, Theme.Ink2); }
                    var gr = new Rect(w - 168, y + 10, 156, 38);
                    if (got) Txt(p, gr, "받음 · " + N((int)a["gold"]), 14, Theme.Good, TextAlignmentOptions.Center);
                    else if (can) { string aid = id; Btn(p, gr, "받기 · " + N((int)a["gold"]), true, !busy, "ach:" + id, () => _ = Claim("achClaim", "업적", aid), s, 14); }
                    else Txt(p, gr, N((int)a["gold"]) + " <size=75%>조각</size>", 14, Theme.GoldHi, TextAlignmentOptions.Center);
                    y += 64;
                }
                y += 8;
            }
            return y;
        }

        // ── 카드 도감 ──
        float DrawBook(Scroller s, JournalData j)
        {
            var p = s.content; float w = s.clip.width - 8, y = 0, x = 8;
            var groups = D.Manifest.groups; var mine = groups.Where(j.Owns).ToList();
            string g = Flag != null && D.T.GROUPS.ContainsKey(Flag) ? Flag : (mine.FirstOrDefault() ?? groups[0]);
            foreach (var x0 in groups)
            {
                var b0 = j.BookOf(x0); string gg = x0;
                var c = new FilterChip(p, "F", 13); float cw = c.Want(D.T.GROUPS[x0].name + "  " + b0.pct + "%");
                if (x + cw > w) { x = 8; y += 36; }
                var r = new Rect(x, y, cw, 30); c.Place(r); c.Style(x0 == g, Theme.Group(x0)); if (!j.Owns(x0)) c.label.alpha = .6f;
                HotAdd("flag:" + x0, r, () => { Flag = gg; keepScroll.Remove("page"); Draw(); }, s); x += cw + 6;
            }
            y += 44;
            var G = D.T.GROUPS[g]; var b = j.BookOf(g); bool ok = j.Ok; var bg = j.BookGot;
            var emb = Gfx.Image(p, "Emb", ArtLib.Emblem(g), Color.white, true); Gfx.Place(emb.rectTransform, new Rect(8, y + 4, 52, 52));
            Txt(p, new Rect(70, y + 4, w - 80, 30), G.name + "  <size=60%><color=#8a8577>" + G.en + "</color></size>", 22, Theme.GoldHi);
            Txt(p, new Rect(70, y + 34, w - 80, 20), "종류 " + b.have + " / " + b.all + " · 장수 " + N(b.got) + " / " + N(b.max) + " (최대 장수까지 센다) · <b>" + b.pct + "%</b>", 13, Theme.Ink2);
            y += 64;
            Bar(p, new Rect(8, y, w - 16, 14), b.got, b.max, Theme.Group(g)); y += 24;
            var ms = JournalData.BookMs; float mw = (w - 16 - 10 * (ms.Count - 1)) / ms.Count;
            for (int i = 0; i < ms.Count; i++)
            {
                var m = ms[i]; int pp = (int)m["p"]; string key = g + ":" + pp; bool got = ok && bg.Contains(key), can = ok && !got && b.pct >= pp;
                float mx = 8 + i * (mw + 10);
                Box(p, new Rect(mx, y, mw, 60), got ? new Color(.05f, .1f, .07f, .9f) : can ? new Color(.14f, .11f, .05f, .96f) : new Color(.06f, .065f, .1f, .94f), can ? Theme.Gold : Theme.LineGold);
                Txt(p, new Rect(mx + 12, y + 6, 70, 26), "<b>" + pp + "%</b>", 18, Theme.GoldHi);
                Txt(p, new Rect(mx + 12, y + 34, mw - 130, 20), N((int)m["gold"]) + " 조각" + (m["title"] != null ? " · 칭호 “" + j.TitleName("flag:" + g) + "”" : ""), 12, Theme.Muted);
                var br = new Rect(mx + mw - 110, y + 11, 98, 38);
                if (got) Txt(p, br, "받음", 14, Theme.Good, TextAlignmentOptions.Center);
                else if (can) { string gg = g; int p2 = pp; Btn(p, br, "받기", true, !busy, "book:" + key, () => _ = Claim("bookClaim", "도감", gg, p2), s, 14); }
            }
            y += 72;
            var col = Me?["collection"] as JObject; bool all = Me != null && (Me.Value<bool?>("admin") == true || Me.Value<bool?>("guest") == true);
            var cards = j.BookPool(g).Select(id => D.CARDS[id]).OrderBy(c => c.lv).ThenBy(c => c.type, StringComparer.Ordinal).ToList();
            float cw2 = 84, gap = 12; int cols = Mathf.Max(1, (int)((w + gap) / (cw2 + gap)));
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i]; int mx2 = CardFns.MaxCopiesOf(D, c), k = all ? mx2 : col?[c.id] != null ? (int)col[c.id] : 0;
                float cx = 8 + (i % cols) * (cw2 + gap), cy = y + (i / cols) * (cw2 * CardView.Ratio + 30);
                Card(p, cx, cy, cw2, c.id, 1, null, null, s, null, k > 0 ? 1 : .32f);
                Txt(p, new Rect(cx, cy + cw2 * CardView.Ratio + 4, cw2, 20), k + " / " + mx2, 12, k >= mx2 ? Theme.Good : k > 0 ? Theme.Ink : Theme.Muted, TextAlignmentOptions.Center);
            }
            return y + ((cards.Count + cols - 1) / cols) * (cw2 * CardView.Ratio + 30);
        }

        // ── 온라인 등급 ──
        float DrawRank(Scroller s, JournalData j)
        {
            var p = s.content; float w = s.clip.width - 8, y = 0; var R = j.Rank; var JQ = JournalData.J["quest"]; var tiers = JournalData.Tiers;
            int pts = (int?)R["pts"] ?? 0, t = JournalData.TierOf(pts); var T = tiers[t]; var Nx = t + 1 < tiers.Count ? tiers[t + 1] : null;
            y = Head(p, y, w, "이번 시즌  <size=70%><color=#8a8577>" + Esc((string)R["season"] ?? "") + "</color></size>", "온라인 대전만 셉니다 · 시즌은 달마다 · 같은 상대와는 하루 " + (int)JournalData.J["pairDaily"] + "판까지");
            var tc = TierCol[Mathf.Clamp(t, 0, TierCol.Length - 1)];
            var mk = Box(p, new Rect(8, y, 120, 96), new Color(tc.r * .28f, tc.g * .28f, tc.b * .28f, .96f), tc);
            Txt(mk.transform, new Rect(0, 0, 120, 96), "<b>" + (string)T["name"] + "</b>", 24, tc, TextAlignmentOptions.Center);
            Txt(p, new Rect(144, y + 4, w - 160, 32), "<b>" + N(pts) + "점</b>", 24, Theme.GoldHi);
            Txt(p, new Rect(144, y + 38, w - 160, 20), ((int?)R["w"] ?? 0) + "승 " + ((int?)R["l"] ?? 0) + "패 · 이번 시즌 최고 " + (string)tiers[(int?)R["bestTier"] ?? 0]["name"], 13, Theme.Ink2);
            if (Nx != null) { Bar(p, new Rect(144, y + 64, Mathf.Min(500, w - 160), 12), pts - (int)T["pts"], (int)Nx["pts"] - (int)T["pts"], tc); Txt(p, new Rect(144 + Mathf.Min(500, w - 160) + 12, y + 58, 260, 22), (string)Nx["name"] + "까지 " + N((int)Nx["pts"] - pts) + "점", 13, Theme.Ink2); }
            else Txt(p, new Rect(144, y + 60, 300, 22), "가장 높은 등급입니다", 13, Theme.Ink2);
            y += 108;
            var RK = JQ["rank"];
            Txt(p, new Rect(8, y, w, 22), "이기면 +" + (int)RK["win"] + "점(더 높은 등급을 이기면 +" + ((int)RK["win"] + (int)RK["up"]) + "), 지면 −" + (int)RK["lose"] + "점. 견습 · 기사는 등급 아래로 떨어지지 않습니다.", 13, Theme.Muted); y += 34;
            var P = R["prev"] as JObject;
            if (j.RankPrevReady)
            {
                var PT = tiers[(int)P["best"]];
                Box(p, new Rect(4, y, w, 70), new Color(.14f, .11f, .05f, .96f), Theme.Gold);
                Txt(p, new Rect(18, y + 8, w - 220, 24), "지난 시즌 " + Esc((string)P["season"]) + " 보상", 17, Theme.GoldHi);
                Txt(p, new Rect(18, y + 36, w - 220, 22), "최고 등급 <b>" + (string)PT["name"] + "</b> — " + N((int)PT["gold"]) + " 조각" + (PT["title"] != null ? " · 칭호 “" + j.TitleName((string)PT["title"]) + "”" : ""), 14, Theme.Ink);
                Btn(p, new Rect(w - 168, y + 16, 156, 38), "받기", true, !busy, "rank:claim", () => _ = Claim("rankClaim", "시즌 보상"), s);
                y += 80;
            }
            y = Head(p, y, w, "등급과 시즌 보상", "시즌이 끝나면 그 시즌 최고 등급의 보상을 받습니다");
            for (int i = 0; i < tiers.Count; i++)
            {
                var x = tiers[i]; bool on = i == t; var c = TierCol[Mathf.Clamp(i, 0, TierCol.Length - 1)];
                Box(p, new Rect(4, y, w, 44), on ? new Color(.14f, .11f, .05f, .96f) : new Color(.06f, .065f, .1f, .9f), on ? Theme.Gold : Theme.LineGold);
                Txt(p, new Rect(18, y + 8, 120, 28), "<b>" + (string)x["name"] + "</b>", 17, c);
                Txt(p, new Rect(150, y + 8, 160, 28), N((int)x["pts"]) + "점~", 15, Theme.Ink);
                Txt(p, new Rect(320, y + 8, w - 340, 28), ((int)x["gold"] > 0 ? N((int)x["gold"]) + " 조각" : "—") + (x["title"] != null ? " · 칭호 “" + j.TitleName((string)x["title"]) + "”" : ""), 14, Theme.Ink2);
                y += 50;
            }
            return y;
        }

        // ── 다시보기 ──
        float DrawReplays(Scroller s)
        {
            var p = s.content; float w = s.clip.width - 8, y = 0;
            var list = (Replays?.Invoke() ?? new List<ReplayRec>());
            string me = (string)Me?["id"];
            Txt(p, new Rect(8, y, w, 44), "이 기기에서 마친 컴퓨터와 대전 마지막 " + ReplayStore.Keep + "판을 처음부터 다시 봅니다(시드와 내 수로 똑같이 다시 둠). 기기마다 따로 남고, 온라인 대전은 남지 않습니다.", 13, Theme.Muted, TextAlignmentOptions.TopLeft, true);
            y += 50;
            int shown = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i]; if (!string.IsNullOrEmpty(r.who) && me != null && r.who != me) continue;
                shown++;
                Box(p, new Rect(4, y, w, 66), new Color(.06f, .065f, .1f, .94f), Theme.LineGold);
                var res = r.won ? "<color=#7fd49a><b>승리</b></color>" : "<color=#ef6a5c><b>패배</b></color>";
                string Gn(string g) { return g != null && D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name : "?"; }
                Txt(p, new Rect(18, y + 8, w - 360, 26), res + "  " + Gn(r.data?.g0) + " 대 " + Gn(r.data?.g1) + "  <size=80%><color=#8a8577>" + (r.data?.level == "hard" ? "어려움" : "보통") + "</color></size>", 17, Theme.Ink);
                Txt(p, new Rect(18, y + 36, w - 360, 20), "컴퓨터와 대전 · 라운드 " + BannerText.RoundOf(Math.Max(1, r.turn)) + " · " + DateTimeOffset.FromUnixTimeMilliseconds(r.at).ToLocalTime().ToString("M/d HH:mm"), 12, Theme.Muted);
                int ii = i;
                Btn(p, new Rect(w - 330, y + 14, 180, 38), "다시 보기", true, true, "replay:" + i, () => Act?.Invoke("replay:" + ii), s, 15);
                Btn(p, new Rect(w - 140, y + 14, 128, 38), "지우기", false, true, "rdel:" + i, () => { RemoveReplay?.Invoke(ii); Draw(); }, s, 14);
                y += 72;
            }
            if (shown == 0) { Txt(p, new Rect(16, y, w - 32, 50), "아직 남은 판이 없습니다. 컴퓨터와 대전을 마치면 여기 남습니다.", 15, Theme.Ink2, TextAlignmentOptions.TopLeft, true); y += 50; }
            return y;
        }

        // ── 받기 ──
        static string Got(GameData D, JournalData j, JObject r)
        {
            var parts = new List<string>();
            if ((int?)r["gold"] > 0) parts.Add("+" + N((int)r["gold"]) + " 조각");
            if ((int?)r["spins"] > 0) parts.Add("수레바퀴 표 " + (int)r["spins"] + "장");
            var card = (string)r["card"]; if (card != null && D.CARDS.ContainsKey(card)) parts.Add("카드 “" + D.CARDS[card].name + "”");
            var t = (string)r["title"]; if (t != null) parts.Add("칭호 “" + j.TitleName(t) + "”");
            return parts.Count > 0 ? string.Join(" · ", parts) : "받았습니다";
        }
        public async Task Claim(string fn, string what, params JToken[] args)
        {
            if (busy || Net == null) return;
            busy = true; JToken res;
            try { res = await Net.Run(fn, args); } finally { busy = false; }
            var o = res as JObject;
            if (o == null || o.Value<bool?>("ok") == false) Toast?.Invoke(o?.Value<string>("msg") ?? "받지 못했습니다.");
            else { Toast?.Invoke(what + ": " + Got(D, J, o)); Sfx.Play(what == "업적" || o["title"] != null ? "achievement" : what == "퀘스트" ? "quest_done" : "coinHeads", .8f); }
            Me = Net.Me; if (Open) Draw(); Act?.Invoke("changed");
        }
        public async Task Reroll(int i)
        {
            if (busy || Net == null) return;
            busy = true; JToken res;
            try { res = await Net.Run("questReroll", i); } finally { busy = false; }
            if (res is JObject o && o.Value<bool?>("ok") == false) Toast?.Invoke(o.Value<string>("msg"));
            Me = Net.Me; if (Open) Draw();
        }
        public async Task SetTitle(string id)
        {
            if (busy || Net == null) return;
            busy = true; JToken res;
            try { res = await Net.Run("titleSet", id); } finally { busy = false; }
            if (res is JObject o && o.Value<bool?>("ok") == false) Toast?.Invoke(o.Value<string>("msg"));
            Me = Net.Me; if (Open) Draw(); Act?.Invoke("changed");
        }

        // ── 누르기 · 굴리기 ──
        Scroller ScrollerAt(Vector2 p) { foreach (var s in pageScr) if (s.clip.Contains(p)) return s; return null; }
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0) { var ws = ScrollerAt(f.at); if (ws != null) { ws.scroll -= wheel * .5f; ws.Clamp(); } }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downS = ScrollerAt(f.at); downScroll = downS != null ? downS.scroll : 0; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up) { if (!moved && d.magnitude > 10 && downS != null) moved = true; if (moved && downS != null) { downS.scroll = downScroll - d.y; downS.Clamp(); } return; }
            if (!f.up) return;
            downIn = false; if (!moved) Tap(f.at); moved = false;
        }
        public void Tap(Vector2 p)
        {
            if (!Open) return;
            foreach (var l in new[] { sideHots, pageHots }) for (int i = l.Count - 1; i >= 0; i--) if (In(l[i], p)) { l[i].a(); return; }
        }
        public bool Keys(Keyboard kbd) { return false; }

        // 시험 · 그림 찍기
        public List<string> HotKeys { get { return sideHots.Concat(pageHots).Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public bool Press(string key)
        {
            var h = sideHots.Concat(pageHots).LastOrDefault(x => x.key == key); if (h == null) return false;
            if (h.s != null && (h.r.y - h.s.scroll < 0 || h.r.yMax - h.s.scroll > h.s.clip.height)) { h.s.scroll = h.r.y - 4; h.s.Clamp(); }
            var at = h.s == null ? h.r.center : new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll);
            Tap(at); return true;
        }
        public string PageText { get { return string.Join("\n", page.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public string SideText { get { return string.Join("\n", side.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
