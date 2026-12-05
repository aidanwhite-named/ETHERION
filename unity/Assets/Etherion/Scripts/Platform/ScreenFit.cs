using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 12: 화면 맞춤 — 안전 영역(Screen.safeArea) 안에 높이 720 단위의 판(Frame)을 놓는다.
    //   폭이 MinW(1280)보다 좁아질 화면비(4:3 · 1:1 · 세로로 줄인 창)는 폭을 MinW에 맞추고 위아래를 비운다(가운데).
    //   넓은 화면(20:9 · 21:9)은 폭이 늘어난다 — BoardLayout이 여백 · 가운데 정렬로 받는다.
    //   Canvas는 ConstantPixelSize(배율 = s)로 두고 Frame이 판 자리. 모든 화면 조각은 Frame 아래에 둔다(좌표 = Frame 왼쪽 위 기준).
    public sealed class ScreenFit : MonoBehaviour
    {
        public const float RefH = 720, MinW = 1280;

        public struct Fit { public float scale; public Rect frame; public Vector2 canvas; }

        // screen: 화면 픽셀, safe: 안전 영역(픽셀, 왼쪽 아래 기준 — Unity Screen.safeArea). 돌려주는 frame은 Canvas 단위 · 왼쪽 위 기준
        //   넓은 판(roomy · PC 메뉴): 폭을 RoomyW(1600) 이상으로 잡고 높이는 안전 영역 전부 — 1920×1080이면 1600×900 단위(배율 1.2).
        //   폰 기준(1280~1600 × 720)으로 짠 메뉴가 PC 16:9 창에서 1.5배로 커져 붐비고 굵어 보이던 것을 막는다. 판(전장)은 720 높이 그대로.
        public const float RoomyW = 1600;
        public static Fit Compute(Vector2 screen, Rect safe) { return Compute(screen, safe, false); }
        public static Fit Compute(Vector2 screen, Rect safe, bool roomy)
        {
            if (safe.width < 1 || safe.height < 1) safe = new Rect(0, 0, screen.x, screen.y);
            float s = Mathf.Min(safe.height / RefH, safe.width / (roomy ? RoomyW : MinW));
            s = Mathf.Max(.01f, s);
            var canvas = screen / s;
            float sx = safe.x / s, sw = safe.width / s, sh = safe.height / s;
            float sTop = (screen.y - (safe.y + safe.height)) / s;
            // s를 그렇게 골랐으니 sw ≥ MinW · sh ≥ 720: 폭은 안전 영역 전부, 높이 720을 위아래 가운데에
            var frame = roomy ? new Rect(sx, sTop, sw, sh) : new Rect(sx, sTop + (sh - RefH) / 2, sw, RefH);
            return new Fit { scale = s, frame = frame, canvas = canvas };
        }

        Canvas canvas;
        CanvasScaler scaler;
        RectTransform frame;
        Vector2 lastScreen; Rect lastSafe;
        public RectTransform Frame { get { return frame; } }
        public Fit Current { get; private set; }
        public bool Roomy { get; private set; }

        public static ScreenFit Attach(Canvas c, bool roomy = false)
        {
            var f = c.gameObject.AddComponent<ScreenFit>();
            f.Roomy = roomy;
            f.canvas = c; f.scaler = c.GetComponent<CanvasScaler>();
            f.scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var go = new GameObject("Frame", typeof(RectTransform));
            f.frame = (RectTransform)go.transform; f.frame.SetParent(c.transform, false);
            f.Apply(true);
            return f;
        }

        void Update() { Apply(false); }

        public void Apply(bool force)
        {
            var scr = new Vector2(Screen.width, Screen.height); var safe = Screen.safeArea;
            if (!force && scr == lastScreen && safe == lastSafe) return;
            lastScreen = scr; lastSafe = safe;
            var fit = Compute(scr, safe, Roomy);
            Current = fit;
            scaler.scaleFactor = fit.scale;
            Gfx.Place(frame, fit.frame);
        }
    }

    // 세로 덮개: 화면이 세로면(창을 세로로 줄였을 때도) "가로로 돌려 주세요" — 판 입력을 막는다
    // 세로 덮개: 폰은 가로로 돌려 달라고만 한다. PC(맥 · 윈도우)는 세로 모니터로도 둘 수 있어
    //   "세로로 계속하기" 단추(누름 · Enter · Space)로 넘기고, 넘긴 것은 기억한다(etherion.pref.portraitOk).
    public sealed class RotateOverlay
    {
        public const string PrefOk = "etherion.pref.portraitOk";
        readonly RectTransform root;
        readonly TMPro.TMP_Text text;
        readonly FlatButton ok;
        readonly bool desktop;
        public static bool ShouldShow(float w, float h) { return w > 0 && h > 0 && w < h; }
        public bool Visible { get { return root.gameObject.activeSelf; } }
        public bool Dismissed { get; private set; }

        public RotateOverlay(Transform canvas) : this(canvas, !Application.isMobilePlatform) { }

        public RotateOverlay(Transform canvas, bool desktop)
        {
            this.desktop = desktop;
            root = Gfx.Fill(Gfx.Node(canvas, "Rotate"));
            var dim = Gfx.Image(root, "Dim", null, new Color(.02f, .02f, .04f, .97f)); Gfx.Fill(dim.rectTransform);
            text = Gfx.Text(root, "T", Theme.Body, 26, Theme.GoldHi, TMPro.TextAlignmentOptions.Center);
            text.text = desktop
                ? "세로 화면입니다\n<size=16><color=#b9b2a0>창을 가로로 넓히면 판이 크게 보입니다.\n세로 그대로 두려면 아래 단추를 누르세요.</color></size>"
                : "화면을 가로로 돌려 주세요\n<size=16><color=#b9b2a0>창이면 가로로 넓혀 주세요</color></size>";
            text.textWrappingMode = TMPro.TextWrappingModes.Normal;
            Gfx.Fill(text.rectTransform, 20, 0, 20, 0);
            if (desktop)
            {
                ok = new FlatButton(root, "Ok", "세로로 계속하기", 18);
                ok.Style(true);
                Dismissed = PlayerPrefs.GetString(PrefOk, "") == "on";
            }
            root.gameObject.SetActive(false);
        }

        public void Dismiss()
        {
            Dismissed = true;
            PlayerPrefs.SetString(PrefOk, "on"); PlayerPrefs.Save();
            root.gameObject.SetActive(false);
        }

        public void Tick()
        {
            bool on = ShouldShow(Screen.width, Screen.height) && !Dismissed;
            if (on != root.gameObject.activeSelf) root.gameObject.SetActive(on);
            if (!on) return;
            root.SetAsLastSibling();
            if (ok == null) return;
            var sz = root.rect.size;
            Gfx.Place(text.rectTransform, new Rect(20, sz.y / 2 - 130, sz.x - 40, 120));
            ok.Place(new Rect((sz.x - 240) / 2, sz.y / 2 + 10, 240, 52));
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) { Dismiss(); return; }
            Vector2? up = null;
            var t = UnityEngine.InputSystem.Touchscreen.current;
            if (t != null && t.primaryTouch.press.wasReleasedThisFrame) up = t.primaryTouch.position.ReadValue();
            var m = UnityEngine.InputSystem.Mouse.current;
            if (up == null && m != null && m.leftButton.wasReleasedThisFrame) up = m.position.ReadValue();
            if (up.HasValue && RectTransformUtility.RectangleContainsScreenPoint(ok.bg.rectTransform, up.Value, null)) Dismiss();
        }
    }
}
