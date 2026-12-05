using System.Collections.Generic;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 11: 배경음 — 웹 BGM(bgm.js): 시작 화면 bgm_main, 대전은 14곡 중 최근 min(3, n−1)곡을 피해 고른다.
    //   곡이 끝나기 4초 전부터 다음 곡으로 4000ms 교차 페이드, 장면이 바뀌면 1800ms. 크기 low .22 / mid .5. 큰 타격 때 잠깐 낮춤(Duck).
    //   마스터링(EQ · 포화 · 잔향 · 압축 · 리미터)은 옮기지 않았다 — 계획의 믹서 자리(Task 11 실제 진행 참고). 설정 PlayerPrefs etherion.pref.bgm.
    public sealed class Bgm : MonoBehaviour
    {
        const string Pref = "etherion.pref.bgm";
        static Bgm inst;

        sealed class Item { public AudioSource src; public string scene; public float vol, from, to, t, dur; public bool leaving, end; }
        readonly List<Item> items = new List<Item>();
        readonly Dictionary<string, List<string>> recent = new Dictionary<string, List<string>>();
        Item cur;
        string want;
        float duckT = -1, duckMs, duckDepth;

        public static string Level
        {
            get { return PlayerPrefs.GetString(Pref, "mid"); }
            set { PlayerPrefs.SetString(Pref, value); }
        }

        static Bgm I
        {
            get
            {
                if (!Application.isPlaying) return null;
                if (inst == null) { AppBoot.EnsureListener(); var go = new GameObject("Bgm"); DontDestroyOnLoad(go); inst = go.AddComponent<Bgm>(); }
                return inst;
            }
        }

        static float Base { get { float v; return Level == "user" ? SoundPrefs.BgmUser : BgmPicker.Levels.TryGetValue(Level, out v) ? v : .5f; } }

        // 단계 바꾸기(소리 창 · M 키): 끄면 멈추고, 켜거나 음량을 바꾸면 지금 곡을 새 크기로(400ms)
        public static void SetLevel(string level)
        {
            bool was = Level != "off";
            Level = level;
            var b = I; if (b == null) return;
            if (level == "off") { b.StopAll(); return; }
            if (b.cur != null && !b.cur.leaving) Fade(b.cur, Base, was ? 120 : 400, false);
            else if (b.want != null) b.StartScene(b.want);
        }

        // "title" · "play" · null(끄기)
        public static void Scene(string scene)
        {
            var b = I; if (b == null) return;
            if (scene == b.want) return;
            b.want = scene;
            if (scene == null) { b.StopAll(); return; }
            if (b.cur != null && b.cur.scene == scene) return;
            b.StartScene(scene);
        }

        void StartScene(string scene)
        {
            if (Level == "off") { StopAll(); return; }
            List<string> rec; if (!recent.TryGetValue(scene, out rec)) recent[scene] = rec = new List<string>();
            var all = scene == "title" ? (IReadOnlyList<string>)new[] { AudioLib.TitleBgm } : AudioLib.BattleBgm;
            var name = BgmPicker.Pick(all, rec, () => Random.value);
            var clip = AudioLib.Bgm(name);
            if (clip == null) return;
            if (cur != null) Fade(cur, 0, (float)(cur.scene == scene ? BgmPicker.CrossfadeMs : BgmPicker.FadeMs), true);
            var src = gameObject.AddComponent<AudioSource>();
            src.clip = clip; src.loop = false; src.playOnAwake = false; src.volume = 0; src.spatialBlend = 0;
            src.Play();
            cur = new Item { src = src, scene = scene };
            items.Add(cur);
            Fade(cur, Base, (float)BgmPicker.FadeMs, false);
        }

        static void Fade(Item it, float to, float ms, bool end) { it.from = it.vol; it.to = to; it.t = 0; it.dur = Mathf.Max(1, ms) / 1000f; it.end = end; if (end) it.leaving = true; }

        void StopAll() { foreach (var it in items) Fade(it, 0, (float)BgmPicker.FadeMs, true); cur = null; }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (cur != null && !cur.leaving && cur.src.clip != null && BgmPicker.ShouldAdvance(cur.src.clip.length, cur.src.time)) StartScene(cur.scene);
            if (cur != null && !cur.leaving && !cur.src.isPlaying && cur.src.time <= 0 && want != null) StartScene(want);
            float duck = 1;
            if (duckT >= 0)
            {
                duckT += dt * 1000;
                float k = Mathf.Clamp01(duckT / Mathf.Max(120, duckMs));
                duck = 1 - duckDepth * (1 - k);
                if (k >= 1) duckT = -1;
            }
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i];
                if (it.t < it.dur) { it.t += dt; it.vol = Mathf.Lerp(it.from, it.to, Mathf.Clamp01(it.t / it.dur)); }
                else if (it.end) { Destroy(it.src); items.RemoveAt(i); continue; }
                it.src.volume = Mathf.Min(BgmPicker.MaxV, it.vol * (it == cur ? duck : 1));
            }
        }

        // 센 타격 순간 depth(0~0.9)만큼 낮췄다가 ms 동안 되돌린다
        public static void Duck(float depth = BgmPicker.Duck, float ms = 300)
        {
            var b = I; if (b == null || b.cur == null) return;
            b.duckDepth = Mathf.Clamp(depth, 0, .9f); b.duckMs = ms; b.duckT = 0;
        }

        // M 키: 음악 끄고 켜기(끌 때 단계를 남겨 다시 켜면 그 단계로 — SoundPrefs). 돌려주는 값 = 켜짐
        public static bool Toggle() { return SoundPrefs.ToggleMusic(); }
    }
}
