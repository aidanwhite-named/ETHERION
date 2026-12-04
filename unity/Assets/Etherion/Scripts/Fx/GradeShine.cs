using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 4단계 Task 2 (3.1 등급 빛, css/gradefx.css): 유니크 · 스페셜 카드에 테두리 안쪽 빛 + 지나가는 광택.
    //   유니크 = 깃발 색(흰빛 반) 한 줄 · 10초에 한 번 1.3초 / 스페셜 = 넓은 금 띠 + 뒤따르는 가는 금 줄 · 7초에 한 번 0.9초.
    //   자리마다 시작을 어긋나게(phase). 연출 끔이면 광택은 멈추고 안쪽 빛만.
    public sealed class GradeShine : MonoBehaviour
    {
        RectTransform clip; RawImage band, band2; Image inner;
        float period, dur, t; bool special;

        public static void Apply(GameObject card, string grade, string group, float phase)
        {
            var g = card.GetComponent<GradeShine>();
            bool want = grade == "unique" || grade == "special";
            if (!want) { if (g != null) g.enabled = false; if (g != null) g.Show(false); return; }
            if (g == null) g = card.AddComponent<GradeShine>();
            g.enabled = true;
            g.Setup(grade == "special", group, phase);
        }

        void Show(bool on) { if (clip != null) clip.gameObject.SetActive(on); if (inner != null) inner.gameObject.SetActive(on); }

        void Setup(bool sp, string group, float phase)
        {
            if (clip == null)
            {
                inner = Gfx.Image(transform, "GradeInner", Gfx.RoundedLine(), Color.white);
                Gfx.Fill(inner.rectTransform, 3, 3, 3, 3);
                inner.raycastTarget = false; inner.pixelsPerUnitMultiplier = .7f;
                clip = Gfx.Fill(Gfx.Node(transform, "GradeShine"), 2, 2, 2, 2);
                clip.gameObject.AddComponent<RectMask2D>();
                band = Band("Band"); band2 = Band("Band2");
                t = phase;
            }
            special = sp;
            Show(true);
            var flag = Theme.Group(group);
            inner.color = sp ? new Color(1f, .9f, .68f, .75f) : Color.Lerp(flag, Color.white, .3f) * new Color(1, 1, 1, .7f);
            band.color = sp ? new Color(1f, .88f, .55f, .55f) : Color.Lerp(flag, Color.white, .5f) * new Color(1, 1, 1, .45f);
            band2.color = new Color(1f, .92f, .7f, .5f);
            band2.gameObject.SetActive(sp);
            period = sp ? 7 : 10; dur = sp ? .9f : 1.3f;
            transform.Find("GradeInner").SetAsLastSibling(); clip.SetAsLastSibling();
        }

        RawImage Band(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(clip, false);
            var ri = go.GetComponent<RawImage>();
            ri.texture = FxTex.Get(FxShape.Glow); ri.material = FxTex.Additive; ri.raycastTarget = false;
            var r = ri.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0, .5f); r.pivot = new Vector2(.5f, .5f);
            r.localRotation = Quaternion.Euler(0, 0, 16);
            return ri;
        }

        void Update()
        {
            if (clip == null) return;
            bool on = FxTier.On;
            band.gameObject.SetActive(on); band2.gameObject.SetActive(on && special);
            if (!on) return;
            t += Time.unscaledDeltaTime;
            float k = (t % period) / dur;
            var size = clip.rect.size;
            float w = size.x * (special ? .62f : .5f), h = size.y * 1.7f;
            Place(band.rectTransform, k, size, w, h);
            if (special) Place(band2.rectTransform, k - .25f, size, w * .22f, h);
        }

        static void Place(RectTransform r, float k, Vector2 size, float w, float h)
        {
            bool vis = k >= 0 && k <= 1;
            r.gameObject.SetActive(vis);
            if (!vis) return;
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition = new Vector2(Mathf.Lerp(-w, size.x + w, k), 0);
        }
    }
}
