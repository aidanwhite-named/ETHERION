using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Flow;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 11: 첫 판 안내 · 처음 안내 · 결정화 손짓 — 웹 js/game.js Guide · GUIDE_TIPS · CrysHint(글은 reading.json tutorial.guide, export_read.js가 game.js에서 뽑음).
    //   첫 판 안내(guideDone 전): 내 준비 단계마다 말풍선 — 에테르 · 결정화(구슬이 빛남) → 핸드 → 처음 안내 → 준비 완료. 다 보거나 "안내 끄기"면 다시 없음.
    //   처음 안내(tipSeen · guideOff가 아니면): 그 상황이 처음 올 때 한 번씩 — 어떤 카드를 결정화할까 · 에테르만큼 레벨 · 공격 턴 · 방어 턴 · 이기는 법.
    //   말풍선이 떠 있는 동안 컴퓨터 판의 턴 시계는 멈춘다(온라인은 그대로). 연습 대전(튜토리얼 ③)이 모두 처음으로 되돌린다.
    //   결정화 손짓(crysTeach < 3 · 안내 끄기 아님): 결정화할 수 있으면 핸드 맨 왼쪽에서 카드 뒷면이 구슬로 날아드는 모습을 되풀이, 결정화하면 구슬 위에 "Lv N".
    public sealed class FirstGuide
    {
        public const string PrefDone = "etherion.pref.guideDone", PrefOff = "etherion.pref.guideOff", PrefTips = "etherion.pref.tipSeen", PrefTeach = "etherion.pref.crysTeach";
        public const int CrysTeach = 3, CrysNudge = 4;
        public sealed class Step { public string key, target, side, title, text; public bool tip, pulse; }

        public static readonly FirstGuide Shared = new FirstGuide();   // 웹 Guide처럼 앱이 켜져 있는 동안 본 것(seen)을 기억
        readonly HashSet<string> seen = new HashSet<string>();
        readonly Queue<Step> queue = new Queue<Step>();
        object tailMatch;
        public Step Cur { get; private set; }
        public int Left { get { return queue.Count; } }

        static JObject T { get { return (JObject)Reading.Shared.Tutorial["guide"]; } }
        public static bool On { get { return PlayerPrefs.GetInt(PrefDone, 0) != 1; } }
        public static bool TipsOn { get { return PlayerPrefs.GetInt(PrefOff, 0) != 1; } }
        static JObject TipsSeen() { try { return JObject.Parse(PlayerPrefs.GetString(PrefTips, "{}")); } catch (Exception) { return new JObject(); } }
        public static bool TipSeen(string k) { return TipsSeen().Value<int?>(k) == 1; }
        static void TipMark(string k) { var o = TipsSeen(); if (o.Value<int?>(k) == 1) return; o[k] = 1; PlayerPrefs.SetString(PrefTips, o.ToString(Newtonsoft.Json.Formatting.None)); }
        bool Tail(Match m) { return m != null && ReferenceEquals(tailMatch, m) && !seen.Contains("crys"); }

        // 튜토리얼 ③ 연습 대전: 첫 판 안내 · 처음 안내 · 결정화 손짓을 처음부터
        public static void ResetForPractice()
        {
            PlayerPrefs.SetInt(PrefDone, 0); PlayerPrefs.SetInt(PrefTeach, 0); PlayerPrefs.SetInt(PrefOff, 0); PlayerPrefs.SetString(PrefTips, "{}");
            Shared.seen.Clear(); Shared.queue.Clear(); Shared.Cur = null; Shared.tailMatch = null;
        }

        static string Pick(string k, int i) { var v = T[k]; return v is JArray a ? (string)a[Mathf.Clamp(i, 0, a.Count - 1)] : (string)v; }
        static Step Crys() { return new Step { key = "crys", target = "crys", side = "right", pulse = true, title = "결정화", text = (string)T["crys"] }; }
        static bool IsUnit(Match m, CardInst c) { return c != null && m.D.CARDS.TryGetValue(c.id, out var d) && d.type == "unit"; }

        void Tips(Match m, Player p, List<Step> L)
        {
            if (!TipsOn) return;
            int me = p.idx, foe = 1 - me; var tips = (JObject)T["tips"];
            bool Has(string k) { return TipSeen(k) || L.Any(x => x.key == k); }
            void Add(string k, string target, string side) { if (Has(k)) return; var o = (JObject)tips[k]; L.Add(new Step { key = k, tip = true, target = target, side = side, title = (string)o["title"], text = (string)o["text"] }); }
            bool canC = MatchFlow.CrysLeft(p) > 0 && p.crystals.Count < m.D.RULES.maxCrystals && p.hand.Count > 0;
            if (canC && p.crystals.Count < CrysNudge) Add("tCrys", "crys", "right");
            if (p.crystals.Count >= 2) Add("tLevel", "crys", "right");
            if (m.phase == "atkPrep" && m.attacker == me && (p.hand.Any(c => IsUnit(m, c)) || p.field.Any(c => IsUnit(m, c)))) Add("tAtk", "slots", "top");
            if (m.phase == "defPrep" && m.attacker != me) Add("tDef", "slot0", "top");
            if (m.phase == "atkPrep" && m.attacker == me && m.turn >= 3 && TipSeen("tAtk")) Add("tWin", "lifeFoe", "bottom");
        }

        public List<Step> Steps(Match m, Player p, bool phone)
        {
            var L = new List<Step>();
            if (m.phase != "atkPrep" && m.phase != "defPrep") return L;
            int max = m.D.RULES.maxCrystals;
            if (!On) { if (Tail(m) && MatchFlow.CrysLeft(p) > 0 && p.crystals.Count < max && p.hand.Count > 0) L.Add(Crys()); Tips(m, p, L); return L; }
            bool canC = MatchFlow.CrysLeft(p) > 0 && p.crystals.Count < max;
            if (!seen.Contains("ether")) { L.Add(new Step { key = "ether", target = "crys", side = "right", pulse = true, title = "에테르 · 결정화", text = Pick("ether", canC ? 1 : 0) }); if (canC) seen.Add("crys"); }
            else if (!seen.Contains("crys") && canC && p.hand.Count > 0) L.Add(Crys());
            int crysAt = L.Count;
            if (!seen.Contains("hand")) L.Add(new Step { key = "hand", target = "hand", side = "top", title = "핸드", text = Pick("hand", phone ? 1 : 0) });
            var T2 = new List<Step>(); Tips(m, p, T2);
            var tc = T2.Where(x => x.key == "tCrys" || x.key == "tLevel").ToList();
            L.InsertRange(crysAt, tc); L.AddRange(T2.Where(x => !tc.Contains(x)));
            if (m.phase == "defPrep") seen.Add("def");
            if (!seen.Contains("ready")) L.Add(new Step { key = "ready", target = "ready", side = "left", title = "준비 완료", text = Pick("ready", phone ? 1 : 0) });
            return L;
        }

        // 내 준비 단계가 시작될 때(웹 humanPrep → Guide.maybe)
        public void Maybe(Match m, Player p, bool phone)
        {
            Hide();
            if (!On && !Tail(m) && !TipsOn) return;
            var L = Steps(m, p, phone);
            if (L.Count == 0) return;
            foreach (var s in L) queue.Enqueue(s);
            Next(m);
        }
        public void Next(Match m = null)
        {
            Cur = null;
            if (queue.Count == 0) { if (seen.Contains("ready") && seen.Contains("def") && On) { PlayerPrefs.SetInt(PrefDone, 1); if (!seen.Contains("crys")) tailMatch = m; } return; }
            Cur = queue.Dequeue(); seen.Add(Cur.key);
            if (Cur.tip) TipMark(Cur.key);
        }
        public void Off() { PlayerPrefs.SetInt(PrefDone, 1); PlayerPrefs.SetInt(PrefOff, 1); tailMatch = null; queue.Clear(); Cur = null; }
        public void Hide() { queue.Clear(); Cur = null; }
        public void Crystallized() { if (Cur != null) Cur.pulse = false; seen.Add("crys"); }
        public bool Seen(string k) { return seen.Contains(k); }

        // 결정화 손짓
        public static bool HintOff { get { return !TipsOn; } }
        public static bool HintOn { get { return !HintOff && PlayerPrefs.GetInt(PrefTeach, 0) < CrysTeach; } }
        public static void Learn() { if (HintOn) PlayerPrefs.SetInt(PrefTeach, PlayerPrefs.GetInt(PrefTeach, 0) + 1); }
    }

    // 말풍선 · 짚는 테 · 결정화 손짓 · "Lv N" 글자 — 판의 위 층(OverLayer)에 그린다
    public sealed class GuideView
    {
        readonly RectTransform root, tipBox, ring, ghost, lvBox;
        readonly TMP_Text brow, text, lvBig, lvSmall;
        readonly FlatButton offBtn, nextBtn;
        readonly Image ringImg;
        float t, ghostT, lvT = -1;
        public Rect BoxRect { get; private set; }
        public bool Visible { get { return tipBox.gameObject.activeSelf; } }
        public Action OnNext, OnOff;

        public GuideView(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Guide"));
            ringImg = Gfx.Image(root, "Ring", Gfx.RoundedLine(), Theme.GoldHi); ring = ringImg.rectTransform; ringImg.raycastTarget = false;
            var g = Gfx.Image(root, "Ghost", ArtLib.CardBack(false), new Color(1, 1, 1, .9f), true); ghost = g.rectTransform; g.raycastTarget = false;
            var tb = Gfx.Image(root, "Tip", Gfx.Rounded(), Theme.PanelSolid); Gfx.Outline(tb.rectTransform, Theme.Gold); tipBox = tb.rectTransform;
            brow = Gfx.Text(tipBox, "Brow", Theme.Body, 12, Theme.Gold, TextAlignmentOptions.TopLeft);
            text = Gfx.Text(tipBox, "Text", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.TopLeft); text.textWrappingMode = TextWrappingModes.Normal;
            offBtn = new FlatButton(tipBox, "Off", "안내 끄기", 13); nextBtn = new FlatButton(tipBox, "Next", "다음", 13);
            var lb = Gfx.Image(root, "Lv", Gfx.Rounded(), new Color(.06f, .1f, .16f, .95f)); Gfx.Outline(lb.rectTransform, Theme.Ether); lvBox = lb.rectTransform; lb.raycastTarget = false;
            lvBig = Gfx.Text(lvBox, "Big", Theme.Number, 26, Theme.Ether, TextAlignmentOptions.Center);
            lvSmall = Gfx.Text(lvBox, "Small", Theme.Body, 12, Theme.Ink, TextAlignmentOptions.Center);
            tipBox.gameObject.SetActive(false); ring.gameObject.SetActive(false); ghost.gameObject.SetActive(false); lvBox.gameObject.SetActive(false);
        }

        // 말풍선(s가 null이면 숨김) — 짚는 칸 at, 화면 canvas
        public void Show(FirstGuide.Step s, Rect at, Vector2 canvas, bool more)
        {
            if (s == null) { tipBox.gameObject.SetActive(false); ring.gameObject.SetActive(false); return; }
            root.SetAsLastSibling();
            const float w = 380, m = 14;
            brow.text = (s.tip ? "처음 안내 · " : "첫 판 안내 · ") + s.title;
            text.text = s.text;
            float th = text.GetPreferredValues(s.text, w - 36, 0).y;
            float h = 40 + th + 62;
            Rect At(string side)
            {
                float x, y;
                if (side == "top") { x = at.center.x - w / 2; y = at.y - h - m; }
                else if (side == "bottom") { x = at.center.x - w / 2; y = at.yMax + m; }
                else if (side == "left") { x = at.x - w - m; y = at.center.y - h / 2; }
                else { x = at.xMax + m; y = at.center.y - h / 2; }
                x = Mathf.Clamp(x, 8, canvas.x - w - 8); y = Mathf.Clamp(y, 8, canvas.y - h - 8);
                return new Rect(x, y, w, h);
            }
            bool Cover(Rect r) { return r.x < at.xMax - 4 && r.xMax > at.x + 4 && r.y < at.yMax - 4 && r.yMax > at.y + 4; }
            var pos = At(s.side);
            if (Cover(pos)) { foreach (var sd in new[] { "top", "bottom", "left", "right" }.Where(x => x != s.side)) { var o = At(sd); if (!Cover(o)) { pos = o; break; } } }
            BoxRect = pos;
            Gfx.Place(tipBox, pos);
            Gfx.Place(brow.rectTransform, new Rect(18, 12, w - 36, 20));
            Gfx.Place(text.rectTransform, new Rect(18, 36, w - 36, th + 4));
            offBtn.Place(new Rect(14, h - 50, 110, 36)); offBtn.Style(false);
            nextBtn.label.text = more ? "다음" : "알겠어요";
            nextBtn.Place(new Rect(w - 14 - 120, h - 50, 120, 36)); nextBtn.Style(true);
            tipBox.gameObject.SetActive(true);
            Gfx.Place(ring, new Rect(at.x - 6, at.y - 6, at.width + 12, at.height + 12));
            ring.gameObject.SetActive(true);
            pulse = s.pulse;
        }
        bool pulse;
        public void NoPulse() { pulse = false; }
        public bool Contains(Vector2 p) { return Visible && BoxRect.Contains(p); }
        public Rect NextRect { get { return new Rect(BoxRect.xMax - 134, BoxRect.yMax - 50, 120, 36); } }
        public Rect OffRect { get { return new Rect(BoxRect.x + 14, BoxRect.yMax - 50, 110, 36); } }
        public string Text { get { return Visible ? brow.text + "\n" + text.text + "\n" + nextBtn.label.text : null; } }
        // 말풍선 안을 눌렀다(떼었을 때)
        public void Tap(Vector2 p)
        {
            if (!Visible) return;
            if (NextRect.Contains(p)) { Sfx.Play("ui_click", .5f); OnNext?.Invoke(); }
            else if (OffRect.Contains(p)) { Sfx.Play("ui_toggle", .5f); OnOff?.Invoke(); }
        }

        // 결정화 손짓: from(핸드 맨 왼쪽 카드) → to(구슬 가운데). null이면 숨김
        public void Ghost(Rect? from, Rect? to)
        {
            if (from == null || to == null) { ghost.gameObject.SetActive(false); ghostT = 0; return; }
            if (!ghost.gameObject.activeSelf) { ghost.gameObject.SetActive(true); ghostT = 0; }
            ghostFrom = from.Value; ghostTo = to.Value;
        }
        Rect ghostFrom, ghostTo;
        public bool GhostOn { get { return ghost.gameObject.activeSelf; } }

        // 결정화로 에테르가 오르면 구슬 위에 "Lv N"(2.6초)
        public void LevelUp(int n, Rect orb)
        {
            if (n <= 0) return;
            lvBig.text = "Lv " + n; lvSmall.text = "에테르 " + n + " · Lv " + n + " 카드까지 낼 수 있어요";
            float w = Mathf.Max(220, lvSmall.GetPreferredValues(lvSmall.text).x + 28);
            Gfx.Place(lvBox, new Rect(orb.center.x - w / 2, orb.y - 78, w, 64));
            Gfx.Place(lvBig.rectTransform, new Rect(0, 4, w, 34)); Gfx.Place(lvSmall.rectTransform, new Rect(0, 38, w, 20));
            lvBox.gameObject.SetActive(true); lvBox.SetAsLastSibling(); lvT = 0;
        }
        public string LevelText { get { return lvBox.gameObject.activeSelf ? lvBig.text + " " + lvSmall.text : null; } }

        public void Tick(float dt)
        {
            t += dt;
            if (ring.gameObject.activeSelf) { var c = Theme.GoldHi; c.a = pulse ? .55f + .45f * Mathf.Sin(t * 6) : .9f; ringImg.color = c; }
            if (ghost.gameObject.activeSelf)
            {
                ghostT = (ghostT + dt / 1.6f) % 1;
                float k = Mathf.Clamp01(ghostT / .7f), e = 1 - (1 - k) * (1 - k);
                float gw = ghostFrom.width * .62f, gh = gw * 1.4f;
                var c0 = ghostFrom.center; var c1 = ghostTo.center;
                var at = Vector2.Lerp(c0, c1, e) + new Vector2(0, -Mathf.Sin(e * Mathf.PI) * 60);
                float s = Mathf.Lerp(1, .45f, e);
                Gfx.Center(ghost, at.x, at.y, gw * s, gh * s);
                var img = ghost.GetComponent<Image>(); img.color = new Color(1, 1, 1, ghostT < .7f ? .85f : Mathf.Clamp01(1 - (ghostT - .7f) / .3f) * .85f);
            }
            if (lvT >= 0)
            {
                lvT += dt;
                var g = lvBox.GetComponent<Image>(); float a = lvT < 2.0f ? 1 : Mathf.Clamp01(1 - (lvT - 2.0f) / .6f);
                g.color = new Color(g.color.r, g.color.g, g.color.b, .95f * a); lvBig.alpha = lvSmall.alpha = a;
                var p = lvBox.anchoredPosition; lvBox.anchoredPosition = new Vector2(p.x, p.y + dt * 12);
                if (lvT >= 2.6f) { lvBox.gameObject.SetActive(false); lvT = -1; }
            }
        }
        public void HideAll() { tipBox.gameObject.SetActive(false); ring.gameObject.SetActive(false); ghost.gameObject.SetActive(false); lvBox.gameObject.SetActive(false); lvT = -1; }
    }
}
