using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 코드로 화면 조각을 만드는 작은 도구(시험 화면용). 기준 해상도 1600×720 · 높이 맞춤(Global Constraints).
    public static class Ui
    {
        static TMP_FontAsset _font;

        // 앱에 든 Hahmlet(Imported/Resources/Fonts)을 동적 TMP 글꼴로 — 없으면 TMP 기본 글꼴
        public static TMP_FontAsset Font()
        {
            if (_font != null) return _font;
            var f = Resources.Load<Font>("Fonts/Hahmlet-Variable");
            if (f != null) _font = TMP_FontAsset.CreateFontAsset(f);
            if (_font == null) { Debug.LogWarning("Hahmlet 글꼴 없음 — python3 tools/unity/sync.py"); _font = TMP_Settings.defaultFontAsset; }
            return _font;
        }

        public static Canvas Canvas(string name, float w, float h)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(w, h);
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            s.matchWidthOrHeight = 1;
            EnsureEventSystem();
            return c;
        }

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        static RectTransform Rect(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = oMin; r.offsetMax = oMax;
            return r;
        }

        public static Image Panel(Transform parent, Color c)
        {
            var r = Rect(parent, "Panel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var img = r.gameObject.AddComponent<Image>();
            img.color = c;
            return img;
        }

        public static TMP_Text Text(Transform parent, TMP_FontAsset font, float size, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, TextAlignmentOptions align)
        {
            var r = Rect(parent, "Text", aMin, aMax, oMin, oMax);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font; t.fontSize = size; t.alignment = align; t.color = new Color(0.93f, 0.9f, 0.84f);
            t.richText = true; t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        public static Button Button(Transform parent, TMP_FontAsset font, string label, Vector2 anchor, Vector2 oMin, Vector2 oMax, Action onClick)
        {
            var r = Rect(parent, "Button", anchor, anchor, oMin, oMax);
            var img = r.gameObject.AddComponent<Image>();
            img.color = new Color(0.32f, 0.24f, 0.12f);
            var b = r.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => onClick());
            var t = Text(r, font, 22, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            t.text = label;
            return b;
        }
    }
}
