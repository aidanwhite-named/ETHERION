using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Etherion.Client
{
    // 6단계 Task 13: 친구 초대 체험 덱의 카드 보기 창(웹 js/deckcode.js [data-trial="view"] — "체험 덱 — 이름" · 친구가 저장한 덱 카드 격자 · ×장수).
    //   덱 차례는 대기실 덱 보기와 같음(유닛 · 마법 · 아이템, 레벨 · 등급). 굴림(휠 · 끌기) · 닫기 · 바깥 · Esc.
    public sealed class TrialPanel : HotPanel
    {
        readonly RectTransform root, draw;
        readonly List<Hot> hots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>();
        Vector2 canvas; JObject me;
        bool downIn, moved; Vector2 downAt; Scroller downS; float downScroll;
        public bool Open { get { return root.gameObject.activeSelf; } }

        public TrialPanel(RectTransform parent, Etherion.Core.Data.GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "TrialWin")); draw = Gfx.Fill(Gfx.Node(root, "Draw"));
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, JObject me)
        {
            canvas = size; this.me = me; keepScroll.Clear();
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            Draw();
        }
        public void Hide() { root.gameObject.SetActive(false); downIn = false; }

        void Draw()
        {
            Kill(draw); hots.Clear(); scr.Clear(); cur = hots; curScr = scr;
            var T = LobbyData.Trial(D, me); if (T == null) { Hide(); return; }
            float W = canvas.x, H = canvas.y;
            Box(draw, new Rect(0, 0, W, H), new Color(0, 0, 0, .72f)); HotAdd("dim", new Rect(0, 0, W, H), Hide);
            float w = Mathf.Min(1120, W - 60), h = Mathf.Min(640, H - 40); var b = new Rect((W - w) / 2, (H - h) / 2, w, h);
            Box(draw, b, Theme.PanelSolid, Theme.LineGold); HotAdd("box", b, () => { });
            string g = (string)T["group"]; var cards = LobbyData.TrialCards(D, me);
            Txt(draw, new Rect(b.x + 28, b.y + 16, w - 56, 32), "체험 덱 — " + Esc((string)T["name"]), 22, Theme.GoldHi);
            Txt(draw, new Rect(b.x + 28, b.y + 50, w - 56, 22), Esc((string)T["from"]) + "님이 저장한 " + D.T.GROUPS[g].name + " 덱 " + LobbyData.Count(cards) + "장 · " + LobbyData.TrialLeft(T) + ". 마음에 드는 카드는 상점에서 사서 내 덱을 꾸려 보세요.", 13, Theme.Muted);
            var clip = new Rect(b.x + 20, b.y + 82, w - 40, h - 82 - 70);
            float cw = 96, ch = cw * CardView.Ratio, gap = 14; int cols = Mathf.Max(1, (int)((clip.width - 8 + gap) / (cw + gap)));
            var secs = LobbyData.Sections(D, cards);
            float total = 0; foreach (var s in secs) total += 30 + Mathf.Ceil(s.rows.Count / (float)cols) * (ch + gap + 6);
            var sc = Scroll(draw, "cards", clip, total + 8);
            float y = 4;
            foreach (var s in secs)
            {
                Txt(sc.content, new Rect(8, y, clip.width - 16, 24), s.label + " <size=80%><color=#8a8577>" + s.total + "장</color></size>", 16, Theme.Gold); y += 30;
                for (int i = 0; i < s.rows.Count; i++)
                {
                    float x = 8 + (i % cols) * (cw + gap);
                    Card(sc.content, x, y + 6 + (i / cols) * (ch + gap + 6), cw, s.rows[i].id, s.rows[i].n, null, null, sc);
                }
                y += Mathf.Ceil(s.rows.Count / (float)cols) * (ch + gap + 6);
            }
            Btn(draw, new Rect(b.xMax - 28 - 120, b.yMax - 20 - 42, 120, 42), "닫기", true, true, "close", Hide, null, 15);
        }

        Scroller ScrollerAt(Vector2 p) { foreach (var s in scr) if (s.clip.Contains(p)) return s; return null; }
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0) { var ws = ScrollerAt(f.at); if (ws != null) { ws.scroll -= wheel * .5f; ws.Clamp(); keepScroll[ws.key] = ws.scroll; } }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downS = ScrollerAt(f.at); downScroll = downS != null ? downS.scroll : 0; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up) { if (!moved && d.magnitude > 10 && downS != null) moved = true; if (moved && downS != null) { downS.scroll = downScroll - d.y; downS.Clamp(); keepScroll[downS.key] = downS.scroll; } return; }
            if (!f.up) return;
            downIn = false; if (!moved) Tap(f.at); moved = false;
        }
        public void Tap(Vector2 p) { if (!Open) return; for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return; } }
        public bool Keys(Keyboard kbd) { if (kbd == null || !Open) return false; if (kbd.escapeKey.wasPressedThisFrame) { Hide(); return true; } return false; }
        public bool Has(string key) { return hots.Any(h => h.key == key); }
        public bool Press(string key) { var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false; Tap(h.r.center); return true; }
        public string PageText { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public int CardCount { get { return root.GetComponentsInChildren<CardView>(true).Length; } }
    }
}
