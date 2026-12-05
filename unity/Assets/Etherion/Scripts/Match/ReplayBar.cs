using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 8: 다시보기 띠(js/replays.js view #replay-tag) — 판 위 가운데에 "다시보기 · 이긴 판 · n턴", 속도 ×1 ~ ×4(이 판에서만), 나가기.
    //   6단계 Task 12: 라운드 고르기(웹 2026-12-01) — "라운드 − n / N +": 고르면 처음부터 그 라운드 첫 턴까지 단숨에 두고 거기서부터(MatchScreen.PlayReplay).
    public sealed class ReplayBar : HotPanel
    {
        public static readonly float[] Speeds = { 1, 2, 3, 4 };
        readonly RectTransform root;
        readonly List<Hot> hots = new List<Hot>();
        public Action<float> SpeedPicked;
        public Action Exit;
        public Action<int> RoundPicked;
        public int Round = 1;
        public static int Rounds(ReplayRec r) { return Mathf.Max(1, Mathf.CeilToInt((r != null ? Mathf.Max(1, r.turn) : 1) / 2f)); }
        public float Speed = 1;
        ReplayRec rec; Vector2 canvas; Rect? tools, mid;

        public ReplayBar(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "ReplayBar"));
            root.gameObject.SetActive(false);
        }
        public bool Open { get { return root.gameObject.activeSelf; } }
        public Vector2 Canvas { get { return canvas; } }

        // tools · midbar · readyBox(판 배치): 있으면 판 도구 칸(속도 · 나가기 — 보기 모드엔 쓰지 않음)을 이 단추로 덮고 제목은 가운데 띠 빈 자리에. 없으면 위 가운데 한 줄
        public void Show(Vector2 size, ReplayRec r, float speed, Rect? toolBar = null, Rect? midbar = null, Rect? readyBox = null, int round = 1)
        {
            canvas = size; rec = r; Speed = speed; tools = toolBar; Round = round;
            mid = midbar.HasValue && readyBox.HasValue ? new Rect(readyBox.Value.x - 14 - 250, midbar.Value.y, 250, midbar.Value.height) : (Rect?)null;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            Draw();
        }
        public void Hide() { root.gameObject.SetActive(false); }

        void Draw()
        {
            Kill(root); hots.Clear(); cur = hots;
            string head = "<b><color=#f6e2a8>다시보기</color></b>  <size=80%><color=#a9a294>" + (rec != null && rec.won ? "이긴 판" : "진 판") + " · " + (rec != null ? rec.turn : 0) + "턴</color></size>";
            if (tools.HasValue)
            {
                var t = tools.Value;
                Box(root, t, new Color(.05f, .05f, .08f, 1f), Theme.LineGold);
                if (mid.HasValue) Txt(root, mid.Value, head, 16, Theme.Ink, TextAlignmentOptions.MidlineRight);
                float cx = t.x + 10, cy = t.y + (t.height - 28) / 2;
                foreach (var s in Speeds)
                {
                    float sp = s;
                    cx += Chip(root, cx, cy, "×" + s, Mathf.Approximately(Speed, s), Theme.Gold, "speed:" + s, () => { Speed = sp; SpeedPicked?.Invoke(sp); Draw(); }) + 5;
                }
                Btn(root, new Rect(t.xMax - 92, t.y + (t.height - 32) / 2, 82, 32), "나가기", false, true, "exit", () => Exit?.Invoke(), null, 14);
                if (mid.HasValue) RoundBox(new Rect(mid.Value.x - 210, mid.Value.y + (mid.Value.height - 32) / 2, 200, 32));
                else RoundBox(new Rect(t.x, t.yMax + 6, Mathf.Min(220, t.width), 32));
                return;
            }
            float w = 600, h = 44, x0 = (canvas.x - w) / 2, y0 = 6;
            Box(root, new Rect(x0, y0, w, h), new Color(.05f, .05f, .08f, .92f), Theme.LineGold);
            Txt(root, new Rect(x0 + 14, y0, 220, h), head, 16, Theme.Ink);
            float x = x0 + 240;
            foreach (var s in Speeds)
            {
                float sp = s;
                x += Chip(root, x, y0 + 8, "×" + s, Mathf.Approximately(Speed, s), Theme.Gold, "speed:" + s, () => { Speed = sp; SpeedPicked?.Invoke(sp); Draw(); }) + 6;
            }
            Btn(root, new Rect(x0 + w - 96, y0 + 6, 84, 32), "나가기", false, true, "exit", () => Exit?.Invoke(), null, 14);
            RoundBox(new Rect(x0 + (w - 220) / 2, y0 + h + 6, 220, 32));
        }

        // 라운드 − n / N + (누르면 그 라운드로 — 처음부터 다시 둔다)
        void RoundBox(Rect r)
        {
            int n = Rounds(rec);
            Box(root, r, new Color(.05f, .05f, .08f, .94f), Theme.LineGold);
            Btn(root, new Rect(r.x + 4, r.y + 3, 30, r.height - 6), "−", false, Round > 1, "round:-", () => Pick(Round - 1), null, 15);
            Txt(root, new Rect(r.x + 38, r.y, r.width - 76, r.height), "라운드 <b>" + Round + "</b> <size=80%><color=#a9a294>/ " + n + "</color></size>", 14, Theme.Ink, TextAlignmentOptions.Center);
            Btn(root, new Rect(r.xMax - 34, r.y + 3, 30, r.height - 6), "+", false, Round < n, "round:+", () => Pick(Round + 1), null, 15);
        }
        void Pick(int rd) { int n = Rounds(rec); rd = Mathf.Clamp(rd, 1, n); if (rd == Round) return; Round = rd; Draw(); RoundPicked?.Invoke(rd); }

        public bool Tap(Vector2 p)
        {
            if (!Open) return false;
            for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return true; }
            return false;
        }
        public bool Press(string key) { var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false; h.a(); return true; }
        public string Text { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
