using System.Collections.Generic;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 11: 효과음 내기 — 웹 FEEL.out(FJ:146): 같은 열쇠 45ms 안 겹침 막기 · 크기 off 0 / low .45 / mid 1 × 전체 .4.
    //   AudioSource 16개를 돌려 쓴다. 플레이 중이 아니면(에디터 시험) 아무것도 하지 않는다. 설정 PlayerPrefs etherion.pref.sfx.
    public sealed class Sfx : MonoBehaviour
    {
        const string Pref = "etherion.pref.sfx";
        static Sfx inst;
        readonly List<AudioSource> pool = new List<AudioSource>();
        readonly SfxGate gate = new SfxGate();
        readonly List<(float at, string key, float v, float rate, bool force)> later = new List<(float, string, float, float, bool)>();
        int next;

        public static string Level
        {
            get { return PlayerPrefs.GetString(Pref, "mid"); }
            set { PlayerPrefs.SetString(Pref, value); }
        }

        static Sfx I
        {
            get
            {
                if (!Application.isPlaying) return null;
                if (inst == null)
                {
                    var go = new GameObject("Sfx"); DontDestroyOnLoad(go);
                    inst = go.AddComponent<Sfx>();
                    for (int i = 0; i < 16; i++) { var a = go.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = 0; inst.pool.Add(a); }
                }
                return inst;
            }
        }

        // name: 열쇠 또는 예전 이름(SfxPicker.Alias). v: 세기(1 = 보통). rate: 재생 빠르기(음 높이)
        public static void Play(string name, float v = 1, float rate = 1, bool force = false)
        {
            var key = SfxPicker.Resolve(name);
            if (key == null) return;
            var s = I; if (s == null) return;
            s.Out(key, v, rate, force);
        }

        // delay초 뒤
        public static void At(float delay, string name, float v = 1, float rate = 1, bool force = false)
        {
            if (delay <= 0) { Play(name, v, rate, force); return; }
            var s = I; if (s == null) return;
            s.later.Add((Time.unscaledTime + delay, name, v, rate, force));
        }

        // 카드마다 다른 소리(<id>.atk · .def · .cast · .equip). 없으면 fb
        public static void Card(string id, string part, float v = 1, string fb = null, float rate = 1, float delay = 0)
        {
            if (!Application.isPlaying) return;
            string key = id != null ? id + "." + part : null;
            string use = key != null && AudioLib.Sfx(key) != null ? key : fb;
            if (use != null) At(delay, use, v, rate, use == fb);
        }

        void Out(string key, float v, float rate, bool force)
        {
            float vol = SfxPicker.Volume(Level, v);
            if (vol <= 0) return;
            if (!gate.Allow(key, Time.unscaledTimeAsDouble * 1000, force)) return;
            var clip = AudioLib.Sfx(key);
            if (clip == null) return;
            var a = pool[next]; next = (next + 1) % pool.Count;
            a.pitch = rate <= 0 ? 1 : rate;
            a.PlayOneShot(clip, Mathf.Min(1, vol));
        }

        void Update()
        {
            float t = Time.unscaledTime;
            for (int i = later.Count - 1; i >= 0; i--)
            {
                var x = later[i];
                if (x.at > t) continue;
                later.RemoveAt(i);
                Play(x.key, x.v, x.rate, x.force);
            }
        }

        // N 키: 효과음 끄고 켜기. 돌려주는 값 = 켜짐
        public static bool Toggle()
        {
            Level = Level == "off" ? "mid" : "off";
            return Level != "off";
        }
    }
}
