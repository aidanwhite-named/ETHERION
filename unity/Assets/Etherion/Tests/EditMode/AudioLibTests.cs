using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 4: 소리 찾기 (먼저 python3 tools/unity/sync.py). 효과음은 .mp3에서 옮긴다(.ogg는 Opus)
    public class AudioLibTests
    {
        static string Repo { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); } }

        [Test]
        public void EverySfxKey_Loads()
        {
            var keys = AudioLib.SfxKeys;
            Assert.Greater(keys.Count, 1000);
            var withOgg = keys.Where(k => File.Exists(Path.Combine(Repo, "audio", "sfx", k + ".mp3"))).ToList();
            Assert.Greater(withOgg.Count, 0);
            var miss = new List<string>();
            foreach (var k in withOgg) if (AudioLib.Sfx(k) == null) miss.Add(k);
            Assert.IsEmpty(miss, string.Join(", ", miss.Take(20)));
            Assert.IsNull(AudioLib.Sfx("no_such_sound"));
        }

        [Test]
        public void BattleBgm_15Tracks()
        {
            Assert.AreEqual(14, AudioLib.BattleBgm.Count);
            foreach (var n in AudioLib.BattleBgm.Concat(new[] { AudioLib.TitleBgm }))
            {
                var c = AudioLib.Bgm(n);
                Assert.IsNotNull(c, n);
                Assert.Greater(c.length, 10f, n);
            }
        }
    }
}
