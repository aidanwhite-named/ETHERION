using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 10: 코인 맞붙음 창(그림) — CoinFlow 상태를 매 프레임 그린다. 입력은 좌표(Tap)와 키(MatchScreen이 넘김).
    //   내 창 왼쪽 · 가운데 VS · 오른쪽 상대, × 닫기. 정해진 방어 코인(Solo)은 공격 쪽 창 하나만.
    //   코인 면: 앞 = 금빛 원 + 값(공+1 …), 뒤 = 어두운 청동 원. 돌기는 가로 폭(cos)으로 흉내 낸다(rotateY).
    public sealed class CoinClashPanel
    {
        public const float SideW = 470, SideH = 392, Gap = 110, CoinSize = 92;

        readonly RectTransform root;
        readonly CanvasGroup group;
        readonly Image dim;
        readonly RectTransform stage;
        readonly TMP_Text vs;
        readonly FlatButton close;
        readonly SideUi[] ui = new SideUi[2];
        Vector2 canvas;
        Rect stageRect;
        float openT;

        public CoinFlow Flow { get; private set; }
        public bool Open { get { return root.gameObject.activeSelf; } }
        public System.Action<bool> AutoChanged, NoFlipChanged;

        sealed class SideUi
        {
            public RectTransform r; public Image bg, banner, sandBg, sand;
            public TMP_Text name, who, prob, state, res, hint;
            public FlatButton seal, reflip, skip;
            public Toggle auto, noFlip;
            public readonly List<CoinUi> coins = new List<CoinUi>();
            public Rect rect;     // 무대 왼쪽 위 기준
        }

        sealed class CoinUi { public RectTransform r; public Image face, ring, ching; public TMP_Text t; public Vector2 c; }

        sealed class Toggle
        {
            public Image box, mark; public TMP_Text t; public Rect rect;
            public Toggle(RectTransform parent, string label)
            {
                box = Gfx.Image(parent, "Box", Gfx.Rounded(), new Color(.1f, .09f, .07f, 1)); Gfx.Outline(box.rectTransform, Theme.LineGold);
                mark = Gfx.Image(box.rectTransform, "Mark", Gfx.Rounded(), Theme.Gold); Gfx.Fill(mark.rectTransform, 4, 4, 4, 4);
                t = Gfx.Text(parent, "T", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.MidlineLeft); t.text = label;
            }
            public void Place(float x, float y, float w)
            {
                rect = new Rect(x, y, w, 20);
                Gfx.Place(box.rectTransform, new Rect(x, y + 2, 16, 16));
                Gfx.Place(t.rectTransform, new Rect(x + 22, y, w - 22, 20));
            }
            public void Set(bool on, bool show) { box.gameObject.SetActive(show); t.gameObject.SetActive(show); mark.gameObject.SetActive(on); }
        }

        public CoinClashPanel(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "CoinClash"));
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .5f)); Gfx.Fill(dim.rectTransform);
            stage = Gfx.Node(root, "Stage");
            vs = Gfx.Text(stage, "VS", Theme.Title, 44, Theme.GoldHi, TextAlignmentOptions.Center); vs.text = "VS";
            vs.outlineWidth = .15f; vs.outlineColor = new Color32(0, 0, 0, 200);
            for (int i = 0; i < 2; i++) ui[i] = MakeSide(i);
            close = new FlatButton(stage, "Close", "×", 22);
            root.gameObject.SetActive(false);
        }

        SideUi MakeSide(int i)
        {
            var s = new SideUi();
            s.r = Gfx.Node(stage, "Side" + i);
            s.bg = Gfx.Image(s.r, "Bg", Gfx.Rounded(), new Color(.07f, .07f, .1f, .96f)); Gfx.Fill(s.bg.rectTransform); Gfx.Outline(s.bg.rectTransform, Theme.Gold);
            s.banner = Gfx.Image(s.r, "Banner", Gfx.Rounded(), new Color(.2f, .15f, .07f, 1));
            s.name = Gfx.Text(s.banner.rectTransform, "Name", Theme.Body, 18, Theme.GoldHi, TextAlignmentOptions.Center); s.name.fontStyle = FontStyles.Bold; Gfx.Fill(s.name.rectTransform);
            s.who = Gfx.Text(s.r, "Who", Theme.CardName, 20, Theme.Ink, TextAlignmentOptions.Center);
            s.prob = Gfx.Text(s.r, "Prob", Theme.Body, 14, Theme.Ink2, TextAlignmentOptions.Center);
            s.state = Gfx.Text(s.r, "State", Theme.Body, 14, Theme.Ether, TextAlignmentOptions.Center);
            s.res = Gfx.Text(s.r, "Res", Theme.Body, 18, Theme.GoldHi, TextAlignmentOptions.Center); s.res.fontStyle = FontStyles.Bold;
            s.hint = Gfx.Text(s.r, "Hint", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.Top); s.hint.textWrappingMode = TextWrappingModes.Normal;
            s.seal = new FlatButton(s.r, "Seal", "운명 봉인  <size=12>Space · Enter</size>", 16);
            s.reflip = new FlatButton(s.r, "Reflip", "다시 굴리기  <size=12>에테르 1 · R</size>", 15);
            s.skip = new FlatButton(s.r, "Skip", "굴리지 않고 넘어가기  <size=12>Space · Enter</size>", 14);
            s.auto = new Toggle(s.r, "자동으로 봉인 [A]");
            s.noFlip = new Toggle(s.r, "다시 던지기 건너뛰기");
            s.sandBg = Gfx.Image(s.r, "SandBg", null, new Color(1, 1, 1, .08f));
            s.sand = Gfx.Image(s.sandBg.rectTransform, "Sand", null, Theme.Gold);
            return s;
        }

        static void PlaceC(RectTransform r, float cx, float cy, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(cx, -cy); r.sizeDelta = new Vector2(w, h);
        }

        public void Show(CoinFlow flow, Vector2 canvasSize)
        {
            Flow = flow; canvas = canvasSize; openT = 0;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            bool solo = flow.Solo;
            float w = solo ? SideW : SideW * 2 + Gap, h = SideH;
            stageRect = new Rect((canvas.x - w) / 2, (canvas.y - h) / 2, w, h);
            Gfx.Place(stage, stageRect);
            vs.gameObject.SetActive(!solo);
            PlaceC(vs.rectTransform, w / 2, h / 2, Gap, 60);
            close.Place(new Rect(w - 34, -40, 34, 34));
            for (int j = 0; j < 2; j++)
            {
                int si = flow.Order[j]; var s = ui[si]; var sd = flow.Sides[si];
                bool show = !(solo && si == 1);
                s.r.gameObject.SetActive(show);
                if (!show) continue;
                float x = solo ? 0 : j == 0 ? 0 : SideW + Gap;
                s.rect = new Rect(x, 0, SideW, SideH);
                Gfx.Place(s.r, s.rect);
                Layout(s, sd);
            }
        }

        void Layout(SideUi s, CoinSide sd)
        {
            float W = SideW;
            Gfx.Place(s.banner.rectTransform, new Rect(0, 0, W, 34));
            s.name.text = sd.In.name;
            Gfx.Place(s.who.rectTransform, new Rect(12, 40, W - 24, 28));
            s.who.text = (sd.Who == "a" ? "<color=#e0674f>공격</color>  " : "<color=#5aa2e6>방어</color>  ") + sd.In.unit;
            Gfx.Place(s.prob.rectTransform, new Rect(12, 68, W - 24, 20));
            Gfx.Place(s.state.rectTransform, new Rect(12, 88, W - 24, 20));
            foreach (var c in s.coins) Object.DestroyImmediate(c.r.gameObject);
            s.coins.Clear();
            int n = sd.coins.Count;
            float size = n > 3 ? 74 : CoinSize, step = size + 14, x0 = W / 2 - (n - 1) * step / 2;
            for (int i = 0; i < n; i++)
            {
                var c = new CoinUi();
                c.r = Gfx.Node(s.r, "Coin" + i);
                c.c = new Vector2(x0 + i * step, 160);
                PlaceC(c.r, c.c.x, c.c.y, size, size);
                c.ring = Gfx.Image(c.r, "Ring", Gfx.Circle(), new Color(1, .85f, .4f, 0)); Gfx.Fill(c.ring.rectTransform, -7, -7, -7, -7);
                c.face = Gfx.Image(c.r, "Face", Gfx.Circle(), Theme.Gold); Gfx.Fill(c.face.rectTransform);
                c.t = Gfx.Text(c.face.rectTransform, "T", Theme.Number, size * .2f, new Color32(0x2a, 0x1a, 0x06, 0xff), TextAlignmentOptions.Center);
                c.t.fontStyle = FontStyles.Bold; Gfx.Fill(c.t.rectTransform, 4, 4, 4, 4);
                c.t.text = string.Join("\n", sd.groups[i].parts.Select(q => CoinFlow.StatKo[q.st].Substring(0, 1) + CoinFlow.Sgn(q.v)));
                c.ching = Gfx.Image(c.r, "Ching", Gfx.Circle(), new Color(1, 1, 1, 0)); Gfx.Fill(c.ching.rectTransform);
                s.coins.Add(c);
            }
            if (n == 0) { }
            Gfx.Place(s.res.rectTransform, new Rect(12, 216, W - 24, 26));
            Gfx.Place(s.hint.rectTransform, new Rect(20, 244, W - 40, 44));
            s.seal.Place(new Rect(W / 2 - 130, 294, 260, 40));
            s.reflip.Place(new Rect(W / 2 - 215, 294, 190, 40)); s.reflip.Style(true);
            s.skip.Place(new Rect(W / 2 - 15, 294, 240, 40));
            s.auto.Place(30, 346, 190); s.noFlip.Place(W / 2 + 20, 346, 200);
            Gfx.Place(s.sandBg.rectTransform, new Rect(14, SideH - 12, W - 28, 5));
        }

        public void Hide() { root.gameObject.SetActive(false); Flow = null; }

        // 시간: 흐름을 굴리고 그린다. 닫히면 창을 내린다(돌려주는 값 = 이번에 닫힘)
        public bool Tick(float dt)
        {
            if (Flow == null) return false;
            openT += dt;
            Flow.Tick(dt * 1000);
            Draw();
            if (Flow.Closed) { root.gameObject.SetActive(false); return true; }
            return false;
        }

        void Draw()
        {
            var f = Flow; double now = f.Now; float k = (float)f.K;
            float a = Mathf.Clamp01(openT / (.2f * k));
            if (f.Phase == "closing") a = 1 - Mathf.Clamp01((float)((now - f.ClosingAt) / (240 * k)));
            group.alpha = f.Hidden ? 0 : a;
            var vsK = Mathf.Clamp01((openT - .12f * k) / (.36f * k));
            vs.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.8f, 1, Tweens.EaseOut(vsK)); vs.alpha = vsK;
            for (int si = 0; si < 2; si++)
            {
                var s = ui[si]; var sd = f.Sides[si];
                if (!s.r.gameObject.activeSelf) continue;
                int j = System.Array.IndexOf(f.Order, si);
                float slide = (1 - Tweens.EaseOut(Mathf.Clamp01(openT / (.3f * k)))) * (j == 0 ? -60 : 60);
                s.r.anchoredPosition = new Vector2(s.rect.x + slide, -s.rect.y);
                s.prob.text = CoinFlow.ProbText(sd);
                s.state.text = sd.Human ? "" : sd.cpuState;
                s.res.text = sd.res;
                s.hint.text = sd.HasCoins ? sd.hint : "코인 없음";
                s.hint.color = sd.hint.StartsWith("앞면!", System.StringComparison.Ordinal) || sd.hint.StartsWith("뒷면!", System.StringComparison.Ordinal) ? Theme.Good : Theme.Ink;
                bool human = sd.Human && sd.HasCoins && !sd.In.kept;
                s.seal.bg.gameObject.SetActive(human && f.Phase == "spin" && sd.sealButton);
                s.reflip.bg.gameObject.SetActive(human && sd.buttons);
                s.skip.bg.gameObject.SetActive(human && sd.buttons);
                s.auto.Set(f.Auto, human);
                s.noFlip.Set(f.NoFlip, human);
                bool sand = sd.HasCoins && !sd.In.kept;
                s.sandBg.gameObject.SetActive(sand);
                if (sand)
                {
                    float p = sd.sandAt >= 0 ? (float)((now - sd.sandAt) / sd.sandDur) : f.Phase == "spin" ? (float)(now / CoinFlow.CoinLimitMs) : 1;
                    var bar = s.sand.rectTransform; Gfx.Place(bar, new Rect(0, 0, (SideW - 28) * (1 - Mathf.Clamp01(p)), 5));
                }
                for (int i = 0; i < s.coins.Count && i < sd.coins.Count; i++) DrawCoin(s.coins[i], sd.coins[i], sd, i, now, k);
            }
        }

        void DrawCoin(CoinUi u, CoinView c, CoinSide sd, int i, double now, float k)
        {
            float t = (float)(now - c.animAt), angle = 0, scale = 1;
            switch (c.anim)
            {
                case CoinAnim.Spin: angle = t * .9f; break;
                case CoinAnim.Veiled: angle = t * .35f; break;
                case CoinAnim.Reflip: angle = t * 1.5f; scale = 1.1f; break;
                case CoinAnim.Land:
                    {
                        float q = Mathf.Clamp01(t / Mathf.Max(1, (float)c.animDur)), e = 1 - Mathf.Pow(1 - q, 3);
                        angle = (1080 + (c.heads ? 0 : 180)) * e; scale = Mathf.Lerp(1.15f, 1, e); break;
                    }
                case CoinAnim.Snap:
                    {
                        float q = Mathf.Clamp01(t / Mathf.Max(1, (float)c.animDur));
                        angle = c.heads ? 0 : 180; scale = Mathf.Lerp(1.2f, 1, 1 - Mathf.Pow(1 - q, 3)); break;
                    }
                default: angle = c.heads ? 0 : 180; break;
            }
            if (c.shown && c.anim != CoinAnim.Land && c.anim != CoinAnim.Snap) angle = c.heads ? 0 : 180;
            float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
            bool front = cos >= 0;
            u.r.localScale = new Vector3(Mathf.Max(.12f, Mathf.Abs(cos)) * scale, scale, 1);
            u.face.color = front ? new Color32(0xe8, 0xc0, 0x5a, 0xff) : new Color32(0x4a, 0x36, 0x1c, 0xff);
            u.t.color = front ? new Color32(0x2a, 0x1a, 0x06, 0xff) : new Color32(0xb0, 0x92, 0x5a, 0xb0);   // 뒷면에도 무슨 코인인지 흐리게
            bool veiled = c.anim == CoinAnim.Veiled;
            u.t.gameObject.SetActive(!veiled);
            if (veiled) u.face.color = new Color32(0x3a, 0x3a, 0x48, 0xff);
            // 고를 수 있음 · 고름
            float ringA = 0; Color rc = new Color(1, .85f, .4f, 1);
            if (sd.pick == i) ringA = .9f;
            else if (sd.canFlip.Contains(i)) ringA = .35f + .25f * Mathf.Sin((float)now * .008f);
            if (c.shown && !sd.canFlip.Contains(i) && sd.pick != i) { ringA = .0f; }
            rc.a = ringA; u.ring.color = rc;
            // 앞면 반짝임 120ms
            float ch = c.chingAt >= 0 ? (float)((now - c.chingAt) / 300) : 2;
            u.ching.color = new Color(1, 1, .9f, ch < 1 ? .7f * (1 - ch) : 0);
            u.ching.rectTransform.localScale = Vector3.one * (ch < 1 ? 1 + .3f * ch : 1);
            // 뒷면이 내려앉으면 흐리게
            if (c.shown && !c.heads) u.face.color = new Color32(0x3c, 0x2c, 0x18, 0xff);
        }

        // 좌표로 누름(캔버스 왼쪽 위). 받아들였으면 참
        public bool Tap(Vector2 p)
        {
            if (!Open || Flow == null || Flow.Hidden) return false;
            var f = Flow;
            var st = new Vector2(stageRect.x, stageRect.y);
            var off = new Vector2(st.x, st.y);
            if (close.Hit(p, new Vector2(off.x, off.y))) { f.Close(); return true; }
            for (int si = 0; si < 2; si++)
            {
                var s = ui[si]; var sd = f.Sides[si];
                if (!s.r.gameObject.activeSelf) continue;
                var o = new Vector2(st.x + s.rect.x, st.y + s.rect.y);
                if (s.seal.Hit(p, o)) { f.ClickSeal(si); return true; }
                if (s.reflip.Hit(p, o)) { f.ClickReflip(si); return true; }
                if (s.skip.Hit(p, o)) { f.ClickSkip(si); return true; }
                if (sd.Human && s.auto.box.gameObject.activeSelf && Hit(s.auto.rect, o, p)) { f.SetAuto(!f.Auto); if (AutoChanged != null) AutoChanged(f.Auto); return true; }
                if (sd.Human && s.noFlip.box.gameObject.activeSelf && Hit(s.noFlip.rect, o, p)) { f.SetNoFlip(!f.NoFlip); if (NoFlipChanged != null) NoFlipChanged(f.NoFlip); return true; }
                for (int i = 0; i < s.coins.Count; i++)
                {
                    var c = s.coins[i]; float half = c.r.sizeDelta.x / 2;
                    if (Vector2.Distance(p, o + c.c) <= half + 4) { f.ClickCoin(si, i); return true; }
                }
            }
            return true;   // 창 안팎 모두 판 입력을 막는다
        }

        static bool Hit(Rect r, Vector2 o, Vector2 p) { return new Rect(o.x + r.x, o.y + r.y, r.width, r.height).Contains(p); }

        // 키: Space · Enter → 봉인/넘김, R → 다시 굴리기, A → 자동 봉인
        public void KeySeal() { if (Flow != null) Flow.KeySeal(); }
        public void KeyReflip() { if (Flow != null) Flow.KeyReflip(); }
        public void KeyAuto() { if (Flow == null || Flow.Hidden) return; Flow.SetAuto(!Flow.Auto); if (AutoChanged != null) AutoChanged(Flow.Auto); }
    }

    // 마법 코인 창(입력 없음)
    public sealed class SpellCoinPanel
    {
        readonly RectTransform root, panel;
        readonly CanvasGroup group;
        readonly TMP_Text title;
        readonly List<(TMP_Text what, TMP_Text res, List<RectTransform> coins, List<Image> faces, List<bool> heads, FxSpellCoinSet set)> rows = new List<(TMP_Text, TMP_Text, List<RectTransform>, List<Image>, List<bool>, FxSpellCoinSet)>();
        public SpellCoinFlow Flow { get; private set; }
        public bool Open { get { return root.gameObject.activeSelf; } }

        public SpellCoinPanel(RectTransform parent)
        {
            root = Gfx.Fill(Gfx.Node(parent, "SpellCoin"));
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false;
            panel = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.07f, .07f, .1f, .96f)).rectTransform;
            Gfx.Outline(panel, Theme.Gold);
            title = Gfx.Text(panel, "Title", Theme.CardName, 22, Theme.GoldHi, TextAlignmentOptions.Center);
            root.gameObject.SetActive(false);
        }

        public void Show(FxSpellCoin info, string cardName, double k, Vector2 canvas)
        {
            foreach (var r in rows) { Object.DestroyImmediate(r.what.transform.parent.gameObject); }
            rows.Clear();
            var sets = info.sets ?? new List<FxSpellCoinSet>();
            int total = sets.Sum(o => o.faces.Count);
            Flow = new SpellCoinFlow(total, k);
            float w = 460, h = 64 + sets.Count * 120;
            Gfx.Place(panel, new Rect((canvas.x - w) / 2, (canvas.y - h) / 2, w, h));
            title.text = (cardName ?? "마법") + " <size=15>코인</size>"; Gfx.Place(title.rectTransform, new Rect(0, 12, w, 34));
            for (int ri = 0; ri < sets.Count; ri++)
            {
                var o = sets[ri];
                var row = Gfx.Node(panel, "Row" + ri); Gfx.Place(row, new Rect(0, 54 + ri * 120, w, 116));
                var what = Gfx.Text(row, "What", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.Center);
                what.text = o.label + " <b>" + (o.gate == true ? "앞면이면 발동" : CoinFlow.Sgn(o.v)) + "</b> <size=12>× " + o.faces.Count + "</size>";
                Gfx.Place(what.rectTransform, new Rect(0, 0, w, 22));
                var res = Gfx.Text(row, "Res", Theme.Body, 16, Theme.GoldHi, TextAlignmentOptions.Center); res.fontStyle = FontStyles.Bold;
                Gfx.Place(res.rectTransform, new Rect(0, 92, w, 22));
                var cs = new List<RectTransform>(); var fs = new List<Image>();
                float step = 70, x0 = w / 2 - (o.faces.Count - 1) * step / 2;
                for (int i = 0; i < o.faces.Count; i++)
                {
                    var c = Gfx.Node(row, "C" + i);
                    c.anchorMin = c.anchorMax = new Vector2(0, 1); c.pivot = new Vector2(.5f, .5f); c.anchoredPosition = new Vector2(x0 + i * step, -58); c.sizeDelta = new Vector2(58, 58);
                    var f = Gfx.Image(c, "F", Gfx.Circle(), Theme.Gold); Gfx.Fill(f.rectTransform);
                    cs.Add(c); fs.Add(f);
                }
                rows.Add((what, res, cs, fs, o.faces, o));
            }
            root.gameObject.SetActive(true); root.SetAsLastSibling();
        }

        // 돌려주는 값 = 이번에 끝남
        public bool Tick(float dt)
        {
            if (Flow == null || !Open) return false;
            Flow.Tick(dt * 1000);
            double now = Flow.Now, k = Flow.k;
            group.alpha = Flow.Closing ? 1 - Mathf.Clamp01((float)((now - Flow.CloseAt) / (240 * k))) : Mathf.Clamp01((float)(now / (220 * k)));
            int j = 0;
            foreach (var r in rows)
            {
                for (int i = 0; i < r.coins.Count; i++, j++)
                {
                    double ls = Flow.LandStart(j); bool heads = r.heads[i];
                    float angle, scale = 1;
                    if (now < ls) angle = (float)now * .9f;
                    else { float q = Mathf.Clamp01((float)((now - ls) / (SpellCoinFlow.Land * k))), e = 1 - Mathf.Pow(1 - q, 3); angle = (1080 + (heads ? 0 : 180)) * e; scale = Mathf.Lerp(1.15f, 1, e); }
                    float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
                    r.coins[i].localScale = new Vector3(Mathf.Max(.12f, Mathf.Abs(cos)) * scale, scale, 1);
                    bool landed = now >= ls + SpellCoinFlow.Land * k;
                    r.faces[i].color = cos >= 0 ? (landed && heads ? new Color32(0xf6, 0xd2, 0x6a, 0xff) : new Color32(0xe8, 0xc0, 0x5a, 0xff)) : new Color32(0x3c, 0x2c, 0x18, 0xff);
                }
                r.res.text = Flow.ShowResult ? SpellCoinFlow.RowText(r.set.label, r.set.v, r.set.gate == true, r.heads) : "";
            }
            if (Flow.Done) { root.gameObject.SetActive(false); Flow = null; return true; }
            return false;
        }

        public void Hide() { root.gameObject.SetActive(false); Flow = null; }
    }
}
