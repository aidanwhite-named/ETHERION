using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 11: 소리 창 — 웹 BGM.openPanel(js/bgm.js): 위 띠의 소리 단추 아래에 뜨는 작은 창.
    //   배경음 · 효과음마다 켜짐/꺼짐 단추 · 0~100 음량 슬라이더(끌기 · 누르기) · 값. 효과음은 손을 떼면 한 번 들려준다.
    //   창 밖을 누르거나 Esc면 닫힌다. M · N 키로 바뀌면 다시 그린다.
    public sealed class SoundPanel : HotPanel
    {
        const float W = 352, H = 150;
        readonly RectTransform root;
        readonly List<Hot> hots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>();
        readonly Dictionary<string, Rect> tracks = new Dictionary<string, Rect>();
        Vector2 canvas; Rect anchor, box;
        string drag, painted; float sndAt;
        public Action Changed;   // 켜짐/꺼짐이 바뀜(위 띠 단추 글)

        public bool Open { get { return root != null && root.gameObject.activeSelf; } }
        public bool Dragging { get { return drag != null; } }
        public Rect BoxRect { get { return box; } }

        public SoundPanel(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Sound"));
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, Rect at) { canvas = size; anchor = at; root.gameObject.SetActive(true); root.SetAsLastSibling(); Draw(); }
        public void Hide() { root.gameObject.SetActive(false); drag = null; }
        public bool Contains(Vector2 p) { return Open && box.Contains(p); }
        static string State { get { return Bgm.Level + "|" + Sfx.Level + "|" + SoundPrefs.BgmVol + "|" + SoundPrefs.SfxVol; } }

        public void Tick() { if (Open && drag == null && painted != State) Draw(); }

        public void Draw()
        {
            if (!Open) return;
            Kill(root); hots.Clear(); scr.Clear(); cur = hots; curScr = scr; tracks.Clear();
            painted = State;
            float x = Mathf.Clamp(anchor.center.x - W / 2, 8, canvas.x - W - 8), y = anchor.yMax + 8;
            box = new Rect(x, y, W, H);
            // 단추를 가리키는 작은 꼭지
            var tip = Box(root, new Rect(anchor.center.x - 7, y - 6, 14, 14), Theme.PanelSolid, Theme.LineGold); tip.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            Box(root, box, Theme.PanelSolid, Theme.LineGold);
            Txt(root, new Rect(x + 18, y + 12, W - 36, 24), "소리  <size=70%><color=#8a8577>M 배경음 · N 효과음</color></size>", 17, Theme.GoldHi);
            Row("bgm", "배경음", x, y + 52);
            Row("sfx", "효과음", x, y + 98);
        }

        void Row(string k, string label, float x, float y)
        {
            bool off = k == "bgm" ? Bgm.Level == "off" : Sfx.Level == "off";
            int v = off ? 0 : k == "bgm" ? SoundPrefs.BgmSlider() : SoundPrefs.SfxSlider();
            var tr = new Rect(x + 14, y, 66, 34);
            Box(root, tr, off ? new Color(.12f, .1f, .1f, .95f) : new Color(.26f, .2f, .08f, .98f), off ? new Color(1, 1, 1, .12f) : Theme.Gold);
            Txt(root, tr, off ? "꺼짐" : "켜짐", 14, off ? Theme.Muted : Theme.GoldHi, TextAlignmentOptions.Center);
            HotAdd("tog:" + k, tr, () =>
            {
                bool on = k == "bgm" ? SoundPrefs.ToggleMusic() : SoundPrefs.ToggleSfx();
                if (on) Sfx.Play("ui_toggle", .5f);
                Draw(); Changed?.Invoke();
            });
            Txt(root, new Rect(x + 90, y, 62, 34), label, 15, off ? Theme.Muted : Theme.Ink);
            var t = new Rect(x + 156, y + 13, 136, 8);
            tracks[k] = t;
            Box(root, t, new Color(.04f, .045f, .07f, 1), new Color(1, 1, 1, .1f));
            float fw = t.width * v / 100f;
            if (fw > 1) Box(root, new Rect(t.x, t.y, fw, t.height), off ? Theme.Muted : Theme.Gold);
            var knob = Gfx.Image(root, "Knob", Gfx.Circle(), off ? Theme.Muted : Theme.GoldHi); Gfx.Center(knob.rectTransform, t.x + fw, t.center.y, 18, 18);
            Txt(root, new Rect(x + 300, y, 40, 34), off ? "—" : v.ToString(), 15, off ? Theme.Muted : Theme.Ink, TextAlignmentOptions.Center).font = Theme.Number;
            HotAdd("vol:" + k, new Rect(t.x - 8, y, t.width + 16, 34), () => { });
        }

        // 음량 정하기(슬라이더 · 시험)
        public void SetVolume(string k, int v, bool release = false)
        {
            if (k == "bgm") SoundPrefs.SetBgmVolume(v); else SoundPrefs.SetSfxVolume(v, release && v > 0);
            Draw(); Changed?.Invoke();
        }
        int ValueAt(string k, Vector2 p) { var t = tracks[k]; return Mathf.RoundToInt(Mathf.Clamp01((p.x - t.x) / t.width) * 100); }

        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            if (f.down)
            {
                drag = tracks.Keys.FirstOrDefault(k => new Rect(tracks[k].x - 8, tracks[k].y - 14, tracks[k].width + 16, 36).Contains(f.at));
                if (drag != null) { SetVolume(drag, ValueAt(drag, f.at)); return; }
                return;
            }
            if (drag != null)
            {
                if (f.held && !f.up)
                {
                    int v = ValueAt(drag, f.at);
                    if (v != (drag == "bgm" ? SoundPrefs.BgmVol : SoundPrefs.SfxVol)) { SetVolume(drag, v); if (Time.unscaledTime - sndAt > .06f) { sndAt = Time.unscaledTime; Sfx.Play("ui_slider", .3f); } }
                    return;
                }
                if (f.up) { var k = drag; drag = null; SetVolume(k, ValueAt(k, f.at), true); }
                return;
            }
            if (f.up) Tap(f.at);
        }
        public void Tap(Vector2 p)
        {
            if (!Open) return;
            for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return; }
        }

        // 시험
        public bool Press(string key) { var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false; Tap(h.r.center); return true; }
        public Rect Track(string k) { return tracks[k]; }
        public string PanelText { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
