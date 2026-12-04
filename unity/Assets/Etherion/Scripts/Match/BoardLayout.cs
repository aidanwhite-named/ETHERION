using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 6: 화면 크기 → 구역 사각형(순수 계산). 웹판 넓은 배치(wideBoard, swap.css)를 헤드리스 Chrome으로 1600×720 · 1280×720에서 잰 값이다(2026-12-04):
    //   좌우 여백 m = 폭 × 0.026. 왼쪽 기둥(소각장 · 깃발 명판 · 에테르 제단)은 m에서, 덱 · 더미 · 생명은 오른쪽 끝(폭 − m)에서, 전장 5칸 · 핸드는 가운데에.
    //   세로 자리는 높이 720 기준 그대로(Canvas가 높이 맞춤이라 늘 720).
    //   사각형은 Canvas 왼쪽 위 기준(x 오른쪽 · y 아래로). RectTransform에 놓을 때는 BoardView가 뒤집는다.
    public struct BoardRects
    {
        public Vector2 canvas;
        public float margin;
        public Rect midbar, readyBox, toolBar;
        public Rect[] slotsTop, slotsBot;        // 상대 전장 · 내 전장 칸(앞 칸 = 0)
        public Rect handOpp, handMe;
        public Rect pyreOpp, pyreMe, plateOpp, plateMe, altarOpp, altarMe;
        public Rect deckOpp, deckMe, lifeOpp, lifeMe;
        public Rect zoom;                        // 크게 보기: 상대 줄 오른쪽 빈 자리(최대 폭 520)
    }

    public static class BoardLayout
    {
        public const float RefH = 720;
        public const float SlotW = 114, SlotH = 159, SlotStep = 121.5f;
        public const float RowTopY = 92, RowBotY = 353;

        public static BoardRects Compute(Vector2 canvas)
        {
            float W = canvas.x;
            float m = Mathf.Round(W * .026f);
            var r = new BoardRects { canvas = canvas, margin = m };
            float cx = W / 2;
            r.slotsTop = new Rect[5]; r.slotsBot = new Rect[5];
            for (int i = 0; i < 5; i++)
            {
                float x = cx - 300 + i * SlotStep;
                r.slotsTop[i] = new Rect(x, RowTopY, SlotW, SlotH);
                r.slotsBot[i] = new Rect(x, RowBotY, SlotW, SlotH);
            }
            r.midbar = new Rect(m, 273, W - 2 * m, 58);
            r.toolBar = new Rect(W - m - 355, 278, 355, 48);
            r.readyBox = new Rect(r.toolBar.x - 12 - 250, 278, 250, 48);
            r.handOpp = new Rect(m + 301, 6, Mathf.Max(200, W - 2 * (m + 301)), 80);
            r.handMe = new Rect(m + 170, 535, Mathf.Max(300, W - 2 * (m + 170)), 185);
            r.pyreOpp = new Rect(m + 52, 6, 57, 80);
            r.pyreMe = new Rect(m + 35, 564, 91, 127);
            r.plateOpp = new Rect(m, 134, 178, 75);
            r.plateMe = new Rect(m, 379, 178, 108);
            r.altarOpp = new Rect(m + 170, 126, 91, 91);
            r.altarMe = new Rect(m + 170, 353, 123, 159);
            r.deckOpp = new Rect(W - m - 102, 100, 102, 143);
            r.deckMe = new Rect(W - m - 102, 353, 102, 143);
            r.lifeOpp = new Rect(W - m - 238, 6, 238, 70);
            r.lifeMe = new Rect(W - m - 163, 597, 163, 111);
            // 크게 보기(SG 3.4): 상대 전장 줄 오른쪽 끝 + 14 ~ 화면 오른쪽 − 10, 위 8 ~ 내 전장 줄 아래. 300보다 좁으면 왼쪽으로 넓힌다
            float zx0 = r.slotsTop[4].xMax + 14, zx1 = W - 10;
            if (zx1 - zx0 < 300) zx0 = zx1 - 300;
            float zw = Mathf.Min(520, zx1 - zx0);
            r.zoom = new Rect(zx1 - zw, 8, zw, RowBotY + SlotH - 8);
            return r;
        }
    }
}
