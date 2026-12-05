using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 11: 튜토리얼 — 웹 js/manual.js Tutorial · Tour · Lesson + js/intro.js Intro. 글은 Resources/reading.json의 tutorial(export_read.js).
    //   menu   = 장 목록 0~3(마친 장 ◆ — PlayerPrefs etherion.pref.tut {intro,tour,lesson,practice}) · 연 적 있음 etherion.pref.tutSeen(위 띠 "!" 점)
    //   intro  = 1분 만에 알기: 다섯 장면 — 무대(640×330, 실제 카드 그림) + 자막 세 줄이 시간표대로. 첫 컴퓨터 대전 앞에 한 번 저절로(etherion.pref.introSeen)
    //   tour   = 대기실 둘러보기: 대기실 · 위 띠의 칸을 밝혀 짚는다(어두운 막 + 구멍 + 말풍선). 칸 자리는 SpotOf(웹 선택자 → Unity 칸)
    //   lesson = 전투 배우기 열한 쪽(본문은 매뉴얼과 같은 블록 그리기)
    //   practice = 연습 대전(MenuHost가 컴퓨터 대전을 연다)
    public sealed class TutorialScreen : HotPanel
    {
        public const string PrefTut = "etherion.pref.tut", PrefSeen = "etherion.pref.tutSeen", PrefIntro = "etherion.pref.introSeen";
        const float SW = 640, SH = 330;
        readonly RectTransform root, page;
        readonly List<Hot> hots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>();
        Vector2 canvas;
        Vector2 downAt; float downScroll; bool downIn, moved; Scroller downS;
        public string Mode { get; private set; }      // null · menu · intro · tour · lesson
        public int Index { get; private set; }        // 장면 · 쪽 · 둘러보기 차례
        float introT; string introKey; Action introDone; bool introLast;
        List<JObject> tourList = new List<JObject>();
        public Action<string> Act;                    // manual · practice · tour(대기실을 띄우고 StartTour)
        public Func<string, Rect?> SpotOf;            // 둘러보기 칸(웹 선택자) → 화면 사각형(없으면 null = 건너뜀)
        public Func<string> GroupOf;                  // 1분 만에 알기의 카드 그림을 고를 깃발
        public Action Seen;                           // 목록을 처음 열었다(위 띠 점 지우기)

        public bool Open { get { return root != null && root.gameObject.activeSelf; } }
        static JObject T { get { return Reading.Shared.Tutorial; } }
        static List<JObject> L(string k) { return ((JArray)T[k]).OfType<JObject>().ToList(); }
        public static int Pages { get { return ((JArray)T["lesson"]).Count; } }
        public static int Scenes { get { return ((JArray)T["intro"]).Count; } }

        public TutorialScreen(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Tutorial"));
            page = Gfx.Fill(Gfx.Node(root, "Page"));
            root.gameObject.SetActive(false);
        }

        // ── 진행 ──
        static JObject Prog() { try { return JObject.Parse(PlayerPrefs.GetString(PrefTut, "{}")); } catch (Exception) { return new JObject(); } }
        public static bool Done(string k) { return Prog().Value<int?>(k) == 1; }
        public static void Mark(string k) { var o = Prog(); o[k] = 1; PlayerPrefs.SetString(PrefTut, o.ToString(Newtonsoft.Json.Formatting.None)); }
        public static bool SeenMenu { get { return PlayerPrefs.GetInt(PrefSeen, 0) == 1; } }
        public static bool NeedIntro { get { return PlayerPrefs.GetInt(PrefIntro, 0) != 1; } }

        void Begin(Vector2 size, string mode, int i)
        {
            canvas = size; Mode = mode; Index = i; downIn = false; keepScroll.Clear();
            root.gameObject.SetActive(true); root.SetAsLastSibling();
        }
        public void ShowMenu(Vector2 size)
        {
            Begin(size, "menu", 0);
            if (!SeenMenu) { PlayerPrefs.SetInt(PrefSeen, 1); Seen?.Invoke(); }
            Draw();
        }
        public void ShowLesson(Vector2 size, int i = 0) { Begin(size, "lesson", Mathf.Clamp(i, 0, Pages - 1)); Draw(); }
        // done이 있으면 닫을 때(건너뛰기 · 전투 시작 · Esc) 부른다 — 첫 대전 앞
        public void ShowIntro(Vector2 size, Action done = null) { Begin(size, "intro", 0); introDone = done; introLast = false; Scene(0); }
        public bool StartTour(Vector2 size)
        {
            tourList = L("tour").Where(s => SpotOf != null && SpotOf((string)s["sel"]) != null).ToList();
            if (tourList.Count == 0) return false;
            Begin(size, "tour", 0); Draw(); return true;
        }
        public void Hide() { root.gameObject.SetActive(false); Mode = null; downIn = false; introDone = null; }
        // 다른 화면이 위로 올라왔을 때 다시 맨 위로
        public void Raise()
        {
            if (!Open) return;
            var p = root.parent; bool need = false;
            for (int k = root.GetSiblingIndex() + 1; k < p.childCount; k++) { var c = p.GetChild(k); if (c.gameObject.activeSelf && c.name != "Toast") { need = true; break; } }
            if (!need) return;
            root.SetAsLastSibling();
            for (int k = p.childCount - 2; k >= 0; k--) { var c = p.GetChild(k); if (c.name == "Toast" && c.gameObject.activeSelf) { c.SetAsLastSibling(); break; } }   // 알림은 그 위에
        }

        public void Close()
        {
            if (Mode == "intro")
            {
                PlayerPrefs.SetInt(PrefIntro, 1);
                if (introLast) Mark("intro");
                var cb = introDone; Hide(); cb?.Invoke(); return;
            }
            Hide();
        }

        public void Tick(float dt)
        {
            if (!Open || Mode != "intro") return;
            introT += dt * 1000;
            var S = L("intro")[Index];
            string k = Reached(S, introT);
            if (k != introKey) Draw();
            if (Index < Scenes - 1 && introT >= (int)S["dur"] + 900) Scene(Index + 1);
        }
        void Scene(int i)
        {
            Index = Mathf.Clamp(i, 0, Scenes - 1); introT = 0; introKey = null;
            if (Index == Scenes - 1) introLast = true;
            Draw();
        }
        // 지난 단계의 꼬리표(t1 · c2 …)와 함수 단계 수
        static string Reached(JObject S, float t)
        {
            var on = new List<string>(); int fn = 0;
            foreach (JArray st in (JArray)S["steps"]) if ((int)st[0] <= t) { on.AddRange(((string)st[1]).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)); fn += (int)st[2]; }
            return string.Join(" ", on) + "|" + fn;
        }
        public void SeekIntro(float ms) { if (Mode != "intro") return; introT = ms; Draw(); }

        public void Draw()
        {
            if (!Open) return;
            foreach (var sc in scr) keepScroll[sc.key] = sc.scroll;
            Kill(page); hots.Clear(); scr.Clear(); cur = hots; curScr = scr;
            if (Mode == "tour") { DrawTour(); return; }
            Plain(new Rect(-4, -4, canvas.x + 8, canvas.y + 8), new Color(.01f, .01f, .03f, .78f));
            if (Mode == "menu") DrawMenu(); else if (Mode == "lesson") DrawLesson(); else if (Mode == "intro") DrawIntro();
        }

        void Plain(Rect r, Color c) { var i = Gfx.Image(page, "Shade", null, c); Gfx.Place(i.rectTransform, r); }
        Rect Win(float w, float h) { w = Mathf.Min(w, canvas.x - 24); h = Mathf.Min(h, canvas.y - 24); var r = new Rect((canvas.x - w) / 2, (canvas.y - h) / 2, w, h); Box(page, r, Theme.PanelSolid, Theme.Gold); return r; }
        void Head(Rect w, string brow, string title, string closeKey = "close", string closeText = "✕")
        {
            Txt(page, new Rect(w.x + 28, w.y + 14, w.width - 200, 18), brow, 12, Theme.Gold);
            Txt(page, new Rect(w.x + 28, w.y + 34, w.width - 220, 36), title, 26, Theme.GoldHi).fontStyle = FontStyles.Bold;
            var cr = closeText == "✕" ? new Rect(w.xMax - 52, w.y + 14, 38, 38) : new Rect(w.xMax - 190, w.y + 16, 174, 34);
            Box(page, cr, new Color(.1f, .09f, .07f, .95f), Theme.LineGold);
            Txt(page, cr, closeText == "✕" ? "×" : closeText, closeText == "✕" ? 24 : 14, Theme.Ink, TextAlignmentOptions.Center);
            HotAdd(closeKey, cr, () => { Sfx.Play("ui_click", .5f); Close(); });
        }

        // ── 장 목록 ──
        void DrawMenu()
        {
            var w = Win(820, 590);
            Head(w, "FIRST STEPS IN ETHERION", "튜토리얼");
            float x = w.x + 28, y = w.y + 80, cw = w.width - 56;
            string lead = (string)T["lead"];
            var lt = Txt(page, new Rect(x, y, cw, 24), lead.Replace("매뉴얼", "<color=#f6e2a8><u>매뉴얼</u></color>"), 15, Theme.Ink2);
            float mx = x + lt.GetPreferredValues(lead.Substring(0, Math.Max(0, lead.IndexOf("매뉴얼")))).x;
            HotAdd("manual", new Rect(mx - 4, y - 4, 64, 32), () => { Sfx.Play("ui_click", .5f); Act?.Invoke("manual"); });
            y += 40;
            var p = Prog();
            foreach (var c in L("chapters"))
            {
                string id = (string)c["id"]; bool done = p.Value<int?>(id) == 1;
                var r = new Rect(x, y, cw, 102);
                Box(page, r, done ? new Color(.1f, .12f, .09f, .95f) : new Color(.08f, .085f, .12f, .95f), done ? new Color(Theme.Good.r, Theme.Good.g, Theme.Good.b, .5f) : Theme.LineGold);
                var no = Gfx.Image(page, "No", Gfx.Circle(), done ? new Color(.16f, .28f, .18f, 1) : new Color(.26f, .2f, .08f, 1)); Gfx.Center(no.rectTransform, r.x + 44, r.center.y, 54, 54);
                Txt(page, new Rect(r.x + 17, r.center.y - 27, 54, 54), (string)c["no"], 24, done ? Theme.Good : Theme.GoldHi, TextAlignmentOptions.Center).font = Theme.Number;
                Txt(page, new Rect(r.x + 90, r.y + 10, 460, 28), (string)c["t"] + "  <size=60%><color=#8a8577>" + (string)c["en"] + "</color></size>", 19, Theme.GoldHi);
                Txt(page, new Rect(r.x + 90, r.y + 38, r.width - 260, 40), (string)c["x"], 13, Theme.Ink2, TextAlignmentOptions.TopLeft, true);
                Txt(page, new Rect(r.x + 90, r.y + 76, 200, 20), done ? "◆ 마침" : (string)c["tm"], 12, done ? Theme.Good : Theme.Muted);
                var go = new Rect(r.xMax - 150, r.center.y - 20, 132, 40);
                Box(page, go, done ? new Color(.1f, .09f, .07f, .95f) : new Color(.42f, .31f, .1f, 1), Theme.Gold);
                Txt(page, go, (done ? "다시 보기" : "시작") + " ›", 15, done ? Theme.Ink : Theme.GoldHi, TextAlignmentOptions.Center);
                HotAdd("ch:" + id, r, () => { Sfx.Play("ui_tab", .55f); Pick(id); });
                y += 112;
            }
        }
        public void Pick(string id)
        {
            if (id == "intro") ShowIntro(canvas);
            else if (id == "lesson") ShowLesson(canvas);
            else if (id == "tour") { Hide(); Act?.Invoke("tour"); }
            else if (id == "practice") { Mark("practice"); Hide(); Act?.Invoke("practice"); }
        }

        // ── 전투 배우기 ──
        void DrawLesson()
        {
            var w = Win(980, 650);
            var P = L("lesson")[Index]; bool last = Index == Pages - 1;
            if (last) Mark("lesson");
            Head(w, "튜토리얼 · 전투 배우기", "<color=#d9b46a>" + (Index + 1) + "</color>  " + (string)P["t"]);
            var clip = new Rect(w.x + 8, w.y + 80, w.width - 16, w.height - 80 - 70);
            float bw = clip.width - 64;
            var holder = Gfx.Node(page, "Measure"); Gfx.Place(holder, new Rect(-4000, 0, bw, 10));
            float y = 8; var items = new List<(float y, Action<Transform, float> draw)>();
            void Add(float h, Action<Transform, float> draw, float gap = 10) { items.Add((y, draw)); y += h + gap; }
            foreach (JObject b in (JArray)P["blocks"]) Block(b, holder, bw, Add);
            if (Application.isPlaying) UnityEngine.Object.Destroy(holder.gameObject); else UnityEngine.Object.DestroyImmediate(holder.gameObject);
            var sc = Scroll(page, "lesson:" + Index, clip, y + 16);
            foreach (var it in items) it.draw(sc.content, it.y);
            lessonScroller = sc;
            // 아래: 쪽 점 · 단추
            float fy = w.yMax - 58;
            Box(page, new Rect(w.x + 20, fy - 8, w.width - 40, 1), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .3f));
            for (int k = 0; k < Pages; k++)
            {
                int kk = k; var dr = new Rect(w.x + 28 + k * 26, fy + 10, 20, 20);
                var d = Gfx.Image(page, "Dot", Gfx.Circle(), k == Index ? Theme.GoldHi : k < Index ? Theme.GoldDeep : new Color(1, 1, 1, .15f)); Gfx.Center(d.rectTransform, dr.center.x, dr.center.y, k == Index ? 14 : 10, k == Index ? 14 : 10);
                HotAdd("pg:" + k, dr, () => { if (Index != kk) { Index = kk; Sfx.Play("page_turn", .6f); Draw(); } });
            }
            float bx = w.xMax - 24;
            if (last)
            {
                bx -= 170; Btn(page, new Rect(bx, fy, 170, 44), "연습 대전 시작", true, true, "practice", () => { Mark("practice"); Hide(); Act?.Invoke("practice"); });
                bx -= 130; Btn(page, new Rect(bx, fy, 120, 44), "매뉴얼", false, true, "manual", () => Act?.Invoke("manual"));
            }
            else { bx -= 130; Btn(page, new Rect(bx, fy, 130, 44), "다음", true, true, "next", () => Turn(1)); }
            if (Index > 0) { bx -= 130; Btn(page, new Rect(bx, fy, 120, 44), "이전", false, true, "prev", () => Turn(-1)); }
            else { bx -= 170; Btn(page, new Rect(bx, fy, 160, 44), "튜토리얼 목록", false, true, "menu", () => ShowMenu(canvas)); }
        }
        Scroller lessonScroller;
        void Turn(int d)
        {
            if (Mode == "lesson") { int j = Index + d; if (j < 0 || j >= Pages) return; Index = j; Sfx.Play("page_turn", .6f); Draw(); }
            else if (Mode == "intro") { if (d > 0 && Index == Scenes - 1) { Close(); return; } if (Index + d < 0) return; Sfx.Play("page_turn", .5f); Scene(Index + d); }
            else if (Mode == "tour")
            {
                int j = Index + d; if (j < 0) return;
                if (j >= tourList.Count) { Mark("tour"); ShowMenu(canvas); return; }
                Index = j; Draw();
            }
        }

        // ── 1분 만에 알기 ──
        void DrawIntro()
        {
            var S = L("intro")[Index]; bool last = Index == Scenes - 1;
            introKey = Reached(S, introT);
            var parts = introKey.Split('|'); var on = new HashSet<string>(parts[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)); int fn = int.Parse(parts[1]);
            var w = Win(SW + 80, 640);
            Head(w, "HOW TO PLAY · 1분 만에 알기", "<color=#d9b46a>" + (Index + 1) + "</color>  " + (string)S["t"], "skip", introDone != null ? "건너뛰고 시작 ›" : "닫기 ›");
            var st = new Rect(w.x + 40, w.y + 78, SW, SH);
            Box(page, st, new Color(.03f, .035f, .06f, 1), new Color(1, 1, 1, .08f));
            Stage(st, Index, on, fn);
            float y = st.yMax + 12; var cap = (JArray)S["cap"];
            for (int k = 0; k < cap.Count; k++)
            {
                bool lit = on.Contains("c" + (k + 1));
                var nb = Gfx.Image(page, "Cn", Gfx.Circle(), lit ? Theme.Gold : new Color(1, 1, 1, .12f)); Gfx.Center(nb.rectTransform, w.x + 52, y + 13, 22, 22);
                Txt(page, new Rect(w.x + 41, y, 22, 26), (k + 1).ToString(), 12, lit ? Theme.Night : Theme.Muted, TextAlignmentOptions.Center);
                Txt(page, new Rect(w.x + 72, y, w.width - 110, 26), (string)cap[k], 15, lit ? Theme.Ink : new Color(Theme.Ink.r, Theme.Ink.g, Theme.Ink.b, .22f));
                y += 28;
            }
            string note = (string)S["note"];
            if (!string.IsNullOrEmpty(note)) Txt(page, new Rect(w.x + 40, y + 2, w.width - 80, 20), note, 12, Theme.Muted);
            float fy = w.yMax - 56;
            for (int k = 0; k < Scenes; k++)
            {
                int kk = k; var dr = new Rect(w.x + 28 + k * 28, fy + 10, 22, 22);
                var d = Gfx.Image(page, "Dot", Gfx.Circle(), k == Index ? Theme.GoldHi : k < Index ? Theme.GoldDeep : new Color(1, 1, 1, .15f)); Gfx.Center(d.rectTransform, dr.center.x, dr.center.y, k == Index ? 14 : 10, k == Index ? 14 : 10);
                HotAdd("sc:" + k, dr, () => { Sfx.Play("page_turn", .5f); Scene(kk); });
            }
            float bx = w.xMax - 24;
            bx -= 140; Btn(page, new Rect(bx, fy, 140, 44), last ? (introDone != null ? "전투 시작" : "닫기") : "다음", last, true, "next", () => Turn(1));
            bx -= 110; Btn(page, new Rect(bx, fy, 100, 44), "이전", false, Index > 0, "prev", () => Turn(-1));
            bx -= 86; Btn(page, new Rect(bx, fy, 76, 44), "다시", false, true, "again", () => Scene(Index));
        }

        // 무대: 지금 깃발의 그림 있는 유닛을 레벨별로(웹 pickCards)
        Dictionary<string, CardDef> Picks()
        {
            string g = GroupOf != null ? GroupOf() : null;
            bool Ok(CardDef c) { return c.type == "unit" && !c.special && !c.unique && string.IsNullOrEmpty(c.@base) && !c.retired && ArtLib.CardArt(c.id) != null; }
            var all = D.CARD_LIST.Where(Ok).ToList(); var own = all.Where(c => c.group == g).ToList();
            var used = new HashSet<string>();
            CardDef By(int lv)
            {
                CardDef F(List<CardDef> l) { return l.FirstOrDefault(c => c.lv == lv && !used.Contains(c.id)) ?? l.FirstOrDefault(c => !used.Contains(c.id)); }
                var c0 = F(own) ?? F(all); if (c0 != null) used.Add(c0.id); return c0;
            }
            var r = new Dictionary<string, CardDef>();
            foreach (var (k, lv) in new[] { ("l1", 1), ("l2", 2), ("l3", 3), ("l5", 5), ("x1", 2), ("x2", 4), ("x3", 1), ("x4", 3), ("me", 4), ("foe", 3) }) r[k] = By(lv);
            return r;
        }
        Dictionary<string, CardDef> picks; string picksFor;

        void Stage(Rect st, int scene, HashSet<string> on, int fn)
        {
            string g = GroupOf != null ? GroupOf() : null;
            if (picks == null || picksFor != g) { picks = Picks(); picksFor = g; }
            var K = picks; int S0 = D.RULES.startLife;
            Rect P(float x, float y, float w, float h) { return new Rect(st.x + x, st.y + y, w, h); }
            float HX(int k) { return 250 + k * 96; }
            switch (scene)
            {
                case 0:
                    {
                        int n = on.Contains("t3") ? 1 : 0;
                        Orb(P(40, 80, 160, 160), n, n);
                        for (int k = 0; k < 3; k++) Mc(P(HX(k), 180, 84, 112), K[new[] { "l1", "l2", "l3" }[k]]);
                        if (!on.Contains("t2")) Mc(P(HX(3), on.Contains("t1") ? 160 : 180, 84, 112), K["l5"], glow: on.Contains("t1") ? Theme.GoldHi : (Color?)null);
                        else if (!on.Contains("t3")) Mc(P(78, 110, 84, 112), K["l5"], alpha: .55f);
                        if (on.Contains("t3")) Txt(page, P(170, 70, 80, 40), "+1", 30, Theme.Ether, TextAlignmentOptions.Center).font = Theme.Number;
                        break;
                    }
                case 1:
                    {
                        int n = on.Contains("t4") ? 0 : 3;
                        Orb(P(40, 80, 160, 160), n, n);
                        bool t2 = on.Contains("t2"), t3 = on.Contains("t3"), t4 = on.Contains("t4");
                        Mc(P(HX(0), 180, 84, 112), K["l1"], glow: t2 ? Theme.Good : (Color?)null);
                        Mc(P(HX(1), 180, 84, 112), K["l2"], glow: t2 ? Theme.Good : (Color?)null);
                        Mc(P(HX(2), t4 ? 40 : t3 ? 160 : 180, 84, 112), K["l3"], glow: t3 ? Theme.GoldHi : t2 ? Theme.Good : (Color?)null);
                        Mc(P(HX(3), 180, 84, 112), K["l5"], tag: t2 ? "에테르 부족" : null, alpha: t2 ? .45f : 1);
                        if (on.Contains("t1")) { var lr = P(470, 30, 120, 70); Box(page, lr, new Color(.2f, .15f, .06f, .95f), Theme.Gold); Txt(page, new Rect(lr.x, lr.y + 4, lr.width, 40), "3", 34, Theme.GoldHi, TextAlignmentOptions.Center).font = Theme.Number; Txt(page, new Rect(lr.x, lr.y + 44, lr.width, 20), "LEVEL", 11, Theme.Gold, TextAlignmentOptions.Center).font = Theme.Number; }
                        if (t3 && !t4) Txt(page, P(220, 60, 240, 30), "에테르 3 = Lv 3까지", 18, Theme.GoldHi, TextAlignmentOptions.Center);
                        break;
                    }
                case 2:
                    {
                        int foe = S0, me = S0; var seq = new[] { ("foe", S0 - 14), ("me", S0 - 6), ("foe", S0 - 33), ("me", S0 - 10), ("foe", 0) };
                        for (int k = 0; k < Mathf.Min(fn, seq.Length); k++) { if (seq[k].Item1 == "foe") foe = seq[k].Item2; else me = seq[k].Item2; }
                        Life(P(90, 40, 460, 90), "상대", foe, S0, Theme.Bad);
                        Life(P(90, 190, 460, 90), "나", me, S0, Theme.Good);
                        if (on.Contains("t1")) Txt(page, P(330, 290, 220, 26), "카드 4장 뽑음 −4", 14, Theme.Bad, TextAlignmentOptions.MidlineRight);
                        if (on.Contains("t2")) { var wr = P(400, 46, 140, 60); Box(page, wr, new Color(.3f, .22f, .06f, .96f), Theme.GoldHi); Txt(page, wr, "승리", 30, Theme.GoldHi, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold; }
                        break;
                    }
                case 3:
                    {
                        bool t1 = on.Contains("t1"), t2 = on.Contains("t2"), t3 = on.Contains("t3"), t4 = on.Contains("t4"), t5 = on.Contains("t5");
                        var burn = P(40, 160, 120, 140); Box(page, burn, new Color(.22f, .07f, .04f, .95f), t1 && !t3 ? Theme.Bad : new Color(Theme.Bad.r, Theme.Bad.g, Theme.Bad.b, .5f));
                        Txt(page, new Rect(burn.x, burn.y + 30, burn.width, 50), "◆", 40, new Color(1, .55f, .25f, 1), TextAlignmentOptions.Center);
                        Txt(page, new Rect(burn.x, burn.yMax - 30, burn.width, 24), "소각장", 13, Theme.Ink2, TextAlignmentOptions.Center);
                        var deck = P(510, 160, 96, 140);
                        for (int k = 2; k >= 0; k--) Box(page, new Rect(deck.x + k * 4, deck.y + k * 4, 84, 112), new Color(.14f, .1f, .06f, 1), t3 && !t5 ? Theme.GoldHi : Theme.GoldDeep);
                        Txt(page, new Rect(deck.x, deck.yMax - 18, deck.width, 20), "덱", 13, Theme.Ink2, TextAlignmentOptions.Center);
                        var lc = P(470, 30, 140, 44); Box(page, lc, new Color(.08f, .09f, .13f, .95f), Theme.LineGold);
                        Txt(page, lc, "생명 <b>" + (t4 ? S0 - 1 : S0) + "</b>", 16, Theme.Ink, TextAlignmentOptions.Center);
                        if (t4) Txt(page, P(610, 30, 30, 44), "−1", 18, Theme.Bad, TextAlignmentOptions.Center);
                        if (!t2) Mc(P(200, t1 ? 150 : 175, 84, 112), K["x1"], glow: t1 ? Theme.Bad : (Color?)null);
                        else if (!t3) Mc(P(58, 175, 84, 112), K["x1"], alpha: .35f);
                        if (!t3) { Mc(P(296, 175, 84, 112), K["x2"]); Mc(P(392, 175, 84, 112), K["x3"]); }
                        if (t5) { Mc(P(296, 175, 84, 112), K["x4"], glow: Theme.Ether); Mc(P(392, 175, 84, 112), K["l5"], glow: Theme.Ether); }
                        break;
                    }
                case 4:
                    {
                        bool t1 = on.Contains("t1"), t2 = on.Contains("t2"), t3 = on.Contains("t3"), t4 = on.Contains("t4");
                        if (!t3) Mc(P(200, 14, 84, 112), K["foe"], stats: new[] { 3, 2, 4 }, glow: t2 ? Theme.Bad : (Color?)null);
                        else
                        {
                            Mc(P(200, 14, 84, 112), K["foe"], alpha: .28f);
                            Txt(page, P(172, 50, 140, 40), "부서짐", 22, Theme.Bad, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
                        }
                        Mc(P(200, t1 && !t3 ? 150 : 186, 84, 112), K["me"], stats: new[] { 7, 1, 5 }, glow: t1 ? Theme.GoldHi : (Color?)null);
                        var cb = P(340, 70, 270, 150); Box(page, cb, new Color(.06f, .065f, .1f, .95f), Theme.LineGold);
                        if (t2 || t3 || t4) Txt(page, new Rect(cb.x + 16, cb.y + 12, cb.width - 32, 30), "<color=#ef6a5c>공격 7</color>", 18, Theme.Ink);
                        if (t3 || t4) Txt(page, new Rect(cb.x + 16, cb.y + 52, cb.width - 32, 30), "<color=#8fdcff>방어 2</color> + <color=#7fd49a>체력 4</color> = 6", 18, Theme.Ink);
                        if (t4) Txt(page, new Rect(cb.x + 16, cb.y + 96, cb.width - 32, 34), "7 ≥ 6 → 부서짐", 20, Theme.GoldHi).fontStyle = FontStyles.Bold;
                        break;
                    }
            }
        }
        void Orb(Rect r, int lit, int n)
        {
            int max = D.RULES.maxCrystals;
            var rim = Gfx.Image(page, "Rim", Gfx.Circle(), new Color(Theme.Ether.r, Theme.Ether.g, Theme.Ether.b, lit > 0 ? .7f : .35f)); Gfx.Center(rim.rectTransform, r.center.x, r.center.y, r.width * .76f, r.height * .76f);
            var core = Gfx.Image(page, "Orb", Gfx.Circle(), new Color(.06f, .13f, .2f, 1)); Gfx.Center(core.rectTransform, r.center.x, r.center.y, r.width * .72f, r.height * .72f);
            for (int k = 0; k < max; k++)
            {
                float a = Mathf.PI / 2 - k * Mathf.PI * 2 / max;
                var d = Gfx.Image(page, "Gem", Gfx.Circle(), k < lit ? Theme.Ether : new Color(1, 1, 1, .12f));
                Gfx.Center(d.rectTransform, r.center.x + Mathf.Cos(a) * r.width * .46f, r.center.y - Mathf.Sin(a) * r.height * .46f, 14, 14);
            }
            Txt(page, new Rect(r.x, r.center.y - 30, r.width, 44), n.ToString(), 38, Theme.Ether, TextAlignmentOptions.Center).font = Theme.Number;
            Txt(page, new Rect(r.x, r.center.y + 12, r.width, 20), "에테르", 12, Theme.Ink2, TextAlignmentOptions.Center);
        }
        void Life(Rect r, string who, int v, int max, Color c)
        {
            Box(page, r, new Color(.07f, .075f, .11f, .95f), Theme.LineGold);
            Txt(page, new Rect(r.x + 18, r.y + 10, 80, 26), who, 15, Theme.Ink2);
            Txt(page, new Rect(r.x + 18, r.y + 34, 120, 44), v.ToString(), 36, Theme.GoldHi).font = Theme.Number;
            var bar = new Rect(r.x + 140, r.y + 50, r.width - 160, 14);
            Box(page, bar, new Color(0, 0, 0, .5f), new Color(1, 1, 1, .1f));
            float fw = bar.width * Mathf.Clamp01((float)v / max); if (fw > 1) Box(page, new Rect(bar.x, bar.y, fw, bar.height), c);
        }
        // 작은 카드: 그림 · 레벨 구슬 · 이름 (+ 공 · 방 · 체)
        void Mc(Rect r, CardDef c, int[] stats = null, string tag = null, Color? glow = null, float alpha = 1)
        {
            if (c == null) return;
            var fc = Theme.Group(c.group);
            if (glow != null) { var g = Box(page, new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), new Color(glow.Value.r, glow.Value.g, glow.Value.b, .35f * alpha)); }
            var b = Box(page, r, new Color(.08f, .07f, .06f, alpha), new Color(fc.r, fc.g, fc.b, alpha));
            var art = Gfx.Image(page, "Art", ArtLib.CardArt(c.id), new Color(1, 1, 1, alpha)); art.preserveAspect = false; Gfx.Place(art.rectTransform, new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 30));
            var lr = Gfx.Image(page, "LvRim", Gfx.Circle(), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, alpha)); Gfx.Center(lr.rectTransform, r.x + 14, r.y + 14, 26, 26);
            var lv = Gfx.Image(page, "Lv", Gfx.Circle(), new Color(.18f, .13f, .05f, alpha)); Gfx.Center(lv.rectTransform, r.x + 14, r.y + 14, 22, 22);
            Txt(page, new Rect(r.x + 2, r.y + 2, 24, 24), c.lv.ToString(), 13, new Color(Theme.GoldHi.r, Theme.GoldHi.g, Theme.GoldHi.b, alpha), TextAlignmentOptions.Center).font = Theme.Number;
            var nm = Txt(page, new Rect(r.x + 4, r.yMax - 26, r.width - 8, 22), c.name, 12, new Color(Theme.Ink.r, Theme.Ink.g, Theme.Ink.b, alpha), TextAlignmentOptions.Center); nm.font = Theme.CardName;
            if (stats != null)
            {
                var cols = new[] { Theme.Bad, Theme.Ether, Theme.Good };
                for (int k = 0; k < 3; k++) { var sr = new Rect(r.xMax + 4, r.y + 8 + k * 30, 30, 26); Box(page, sr, new Color(.06f, .06f, .09f, alpha), new Color(cols[k].r, cols[k].g, cols[k].b, alpha)); Txt(page, sr, stats[k].ToString(), 15, new Color(cols[k].r, cols[k].g, cols[k].b, alpha), TextAlignmentOptions.Center).font = Theme.Number; }
            }
            if (tag != null) { var tr = new Rect(r.x - 6, r.y - 26, r.width + 12, 22); Box(page, tr, new Color(.3f, .08f, .06f, .95f), Theme.Bad); Txt(page, tr, tag, 11, Theme.Ink, TextAlignmentOptions.Center); }
        }

        // ── 대기실 둘러보기 ──
        public Rect HoleRect { get; private set; }
        public Rect TipRect { get; private set; }
        void DrawTour()
        {
            var s = tourList[Index]; bool last = Index == tourList.Count - 1;
            var at = SpotOf((string)s["sel"]) ?? new Rect(canvas.x / 2 - 40, canvas.y / 2 - 40, 80, 80);
            const float m = 8;
            float Lx = Mathf.Max(4, at.x - m), Ty = Mathf.Max(4, at.y - m), Rx = Mathf.Min(canvas.x - 4, at.xMax + m), By = Mathf.Min(canvas.y - 4, at.yMax + m);
            var hole = Rect.MinMaxRect(Lx, Ty, Rx, By); HoleRect = hole;
            var dark = new Color(.01f, .01f, .03f, .74f);
            foreach (var r in new[] { new Rect(0, 0, canvas.x, hole.y), new Rect(0, hole.yMax, canvas.x, canvas.y - hole.yMax), new Rect(0, hole.y, hole.x, hole.height), new Rect(hole.xMax, hole.y, canvas.x - hole.xMax, hole.height) })
                if (r.width > 0 && r.height > 0) Plain(r, dark);
            var ring = Box(page, hole, new Color(0, 0, 0, 0), Theme.GoldHi);
            // 말풍선: 오른쪽 → 왼쪽 → 아래 → 위 → 가운데 중 들어가는 곳
            const float tw = 380, g = 16;
            var holder = Gfx.Node(page, "Measure"); Gfx.Place(holder, new Rect(-4000, 0, tw - 40, 10));
            float xh = Height(holder, (string)s["x"], 15, tw - 40);
            if (Application.isPlaying) UnityEngine.Object.Destroy(holder.gameObject); else UnityEngine.Object.DestroyImmediate(holder.gameObject);
            float th = 96 + xh + 60;
            var opts = new[] { (hole.xMax + g, hole.center.y - th / 2, hole.xMax + g + tw <= canvas.x - 8), (hole.x - g - tw, hole.center.y - th / 2, hole.x - g - tw >= 8),
                (hole.center.x - tw / 2, hole.yMax + g, hole.yMax + g + th <= canvas.y - 8), (hole.center.x - tw / 2, hole.y - g - th, hole.y - g - th >= 8) };
            var o = opts.FirstOrDefault(q => q.Item3); if (!o.Item3) o = (canvas.x / 2 - tw / 2, canvas.y / 2 - th / 2, true);
            var tip = new Rect(Mathf.Clamp(o.Item1, 8, canvas.x - tw - 8), Mathf.Clamp(o.Item2, 8, canvas.y - th - 8), tw, th); TipRect = tip;
            Box(page, tip, Theme.PanelSolid, Theme.Gold);
            Txt(page, new Rect(tip.x + 20, tip.y + 14, tw - 40, 18), "대기실 둘러보기 · " + (Index + 1) + " / " + tourList.Count, 12, Theme.Gold);
            Txt(page, new Rect(tip.x + 20, tip.y + 36, tw - 40, 32), (string)s["t"], 21, Theme.GoldHi).fontStyle = FontStyles.Bold;
            Txt(page, new Rect(tip.x + 20, tip.y + 78, tw - 40, xh + 4), (string)s["x"], 15, Theme.Ink, TextAlignmentOptions.TopLeft, true);
            float by = tip.yMax - 52, bx = tip.xMax - 16;
            bx -= 110; Btn(page, new Rect(bx, by, 110, 38), last ? "다 봤어요" : "다음", true, true, "next", () => { Sfx.Play("ui_tab", .5f); Turn(1); }, null, 14);
            if (Index > 0) { bx -= 90; Btn(page, new Rect(bx, by, 82, 38), "이전", false, true, "prev", () => Turn(-1), null, 14); }
            Btn(page, new Rect(tip.x + 16, by, 90, 38), "끝내기", false, true, "end", () => { Sfx.Play("ui_click", .5f); Close(); }, null, 14);
        }

        // ── 누르기 · 굴리기 · 키 ──
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0) { var ws = scr.FirstOrDefault(s => s.clip.Contains(f.at)); if (ws != null) { ws.scroll -= wheel * .5f; ws.Clamp(); } }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downS = scr.FirstOrDefault(s => s.clip.Contains(f.at)); downScroll = downS != null ? downS.scroll : 0; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up) { if (!moved && d.magnitude > 10 && downS != null) moved = true; if (moved && downS != null) { downS.scroll = downScroll - d.y; downS.Clamp(); } return; }
            if (!f.up) return;
            downIn = false; if (!moved) Tap(f.at); moved = false;
        }
        public void Tap(Vector2 p)
        {
            if (!Open) return;
            for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return; }
        }
        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            if (kbd.escapeKey.wasPressedThisFrame) { Close(); return true; }
            bool enter = kbd.enterKey.wasPressedThisFrame || kbd.numpadEnterKey.wasPressedThisFrame;
            if (kbd.rightArrowKey.wasPressedThisFrame || (enter && Mode != "menu")) { Turn(1); return true; }
            if (kbd.leftArrowKey.wasPressedThisFrame) { Turn(-1); return true; }
            if (Mode == "lesson" && lessonScroller != null)
            {
                float step = 0;
                if (kbd.pageDownKey.wasPressedThisFrame || kbd.spaceKey.wasPressedThisFrame) step = lessonScroller.clip.height * .85f;
                if (kbd.pageUpKey.wasPressedThisFrame) step = -lessonScroller.clip.height * .85f;
                if (kbd.downArrowKey.wasPressedThisFrame) step = 60; if (kbd.upArrowKey.wasPressedThisFrame) step = -60;
                if (step != 0) { lessonScroller.scroll += step; lessonScroller.Clamp(); }
            }
            return false;   // 그 밖의 키는 쓰지 않음(MenuHost가 아래 화면으로 넘기지 않는다 — M · N은 밖에서)
        }

        // 시험 · 그림 찍기
        public List<string> HotKeys { get { return hots.Select(h => h.key).ToList(); } }
        public bool Has(string key) { return HotKeys.Contains(key); }
        public bool Press(string key)
        {
            var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false;
            Tap(h.s == null ? h.r.center : new Vector2(h.s.clip.x + h.r.center.x, h.s.clip.y + h.r.center.y - h.s.scroll)); return true;
        }
        public string PageText { get { return string.Join("\n", page.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public int TourCount { get { return tourList.Count; } }
        public string TourSel { get { return Mode == "tour" ? (string)tourList[Index]["sel"] : null; } }
        public float LessonHeight { get { return lessonScroller != null ? lessonScroller.height : 0; } }
    }
}
