using System;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 11: 소리 창의 음량 — 웹 BGM(js/bgm.js setBgmVolume · setSfxVolume · toggleMusic · toggleSfx)과 같은 뜻.
    //   슬라이더 0~100(etherion.pref.bgmVol 기본 62 · sfxVol 기본 100)을 움직이면 그 소리의 단계가 "user"가 된다. 0이면 끔.
    //   끌 때는 그때 단계를 bgmKeep · sfxKeep에 남겨, 다시 켜면 그 단계로 돌아간다(M · N 키도 같은 길).
    public static class SoundPrefs
    {
        public const string BgmVolKey = "etherion.pref.bgmVol", SfxVolKey = "etherion.pref.sfxVol", BgmKeepKey = "etherion.pref.bgmKeep", SfxKeepKey = "etherion.pref.sfxKeep";
        static int JsRound(float x) { return Mathf.FloorToInt(x + .5f); }   // 웹 Math.round(.5는 올림)
        static int Clamp(int v) { return Math.Max(0, Math.Min(100, v)); }
        public static int BgmVol { get { return Clamp(PlayerPrefs.GetInt(BgmVolKey, 62)); } set { PlayerPrefs.SetInt(BgmVolKey, Clamp(value)); } }
        public static int SfxVol { get { return Clamp(PlayerPrefs.GetInt(SfxVolKey, 100)); } set { PlayerPrefs.SetInt(SfxVolKey, Clamp(value)); } }
        static bool On(string l) { return l == "low" || l == "mid" || l == "user"; }
        static string Keep(string key) { var v = PlayerPrefs.GetString(key, "mid"); return On(v) ? v : "mid"; }

        public static bool AllOff { get { return Bgm.Level == "off" && Sfx.Level == "off"; } }
        public static float BgmUser { get { return BgmVol / 100f * BgmPicker.MaxV; } }
        public static float SfxUser { get { return SfxVol / 100f; } }

        // 슬라이더 자리(0~100): 단계 음량을 슬라이더 값으로(꺼져 있으면 켤 때 돌아갈 단계)
        public static int BgmSlider()
        {
            var l = Bgm.Level == "off" ? Keep(BgmKeepKey) : Bgm.Level; float v;
            return l == "user" ? BgmVol : JsRound((BgmPicker.Levels.TryGetValue(l, out v) ? v : .5f) / BgmPicker.MaxV * 100);
        }
        public static int SfxSlider()
        {
            var l = Sfx.Level == "off" ? Keep(SfxKeepKey) : Sfx.Level; float v;
            return l == "user" ? SfxVol : JsRound((SfxPicker.Levels.TryGetValue(l, out v) ? v : 1) * 100);
        }

        public static void SetBgmVolume(int v)
        {
            v = Clamp(v);
            if (v == 0) { if (Bgm.Level != "off") { PlayerPrefs.SetString(BgmKeepKey, Bgm.Level); Bgm.SetLevel("off"); } return; }
            BgmVol = v; Bgm.SetLevel("user");
        }
        public static void SetSfxVolume(int v, bool preview = false)
        {
            v = Clamp(v);
            if (v == 0) { if (Sfx.Level != "off") { PlayerPrefs.SetString(SfxKeepKey, Sfx.Level); Sfx.Level = "off"; } return; }
            SfxVol = v; Sfx.Level = "user";
            if (preview) Sfx.Play("select");
        }

        // 돌려주는 값 = 켜짐
        public static bool ToggleMusic()
        {
            if (Bgm.Level != "off") { PlayerPrefs.SetString(BgmKeepKey, Bgm.Level); Bgm.SetLevel("off"); }
            else Bgm.SetLevel(Keep(BgmKeepKey));
            return Bgm.Level != "off";
        }
        public static bool ToggleSfx()
        {
            if (Sfx.Level != "off") { PlayerPrefs.SetString(SfxKeepKey, Sfx.Level); Sfx.Level = "off"; }
            else Sfx.Level = Keep(SfxKeepKey);
            return Sfx.Level != "off";
        }
    }
}
