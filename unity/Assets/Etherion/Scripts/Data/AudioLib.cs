using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace Etherion.Client
{
    // 소리 찾기(3단계 Task 4). Imported/Resources/Audio — 효과음 열쇠는 audio/sfx/index.json(웹판 FEEL과 같은 목록), 음악은 audio/bgm/<이름>.ogg.
    //   없으면 null. 메인 스레드에서만.
    public static class AudioLib
    {
        public const string TitleBgm = "bgm_main";
        // bgm.js:24-28 대전 14곡(WEB_BATTLE.md 8절)
        public static readonly IReadOnlyList<string> BattleBgm = new[]
        {
            "bgm_lantern", "bgm_library", "bgm_anvil", "bgm_clockwork", "bgm_moss", "bgm_tide", "bgm_halo",
            "bgm_field", "bgm_oath", "bgm_cinder", "bgm_stonedrum", "bgm_abyss", "bgm_gale", "bgm_lastcard",
        };

        static readonly Dictionary<string, AudioClip> sfx = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, AudioClip> bgm = new Dictionary<string, AudioClip>();
        static List<string> keys;

        public static IReadOnlyList<string> SfxKeys
        {
            get
            {
                if (keys != null) return keys;
                var ta = Resources.Load<TextAsset>("Audio/sfx/index.json");
                keys = ta != null ? JsonConvert.DeserializeObject<List<string>>(ta.text) : new List<string>();
                return keys;
            }
        }

        public static AudioClip Sfx(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            AudioClip c;
            if (!sfx.TryGetValue(key, out c)) sfx[key] = c = Resources.Load<AudioClip>("Audio/sfx/" + key.Replace(".", "__"));   // sync.py: 이름 속 점은 "__"
            return c;
        }

        public static AudioClip Bgm(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            AudioClip c;
            if (!bgm.TryGetValue(name, out c)) bgm[name] = c = Resources.Load<AudioClip>("Audio/bgm/" + name);
            return c;
        }
    }
}
