using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Etherion.Client.Tests
{
    // 3단계 Task 11: 효과음 · 배경음 고르기(순수)
    public class SoundPickTests
    {
        // FLOAT_SFX 줄마다 맞는 글 하나 → 같은 열쇠(앞 줄이 먼저 맞으면 그 열쇠 — 웹과 같은 차례)
        [Test]
        public void FloatSfx_Table()
        {
            var cases = new (string text, string key)[]
            {
                ("빗나감", "miss"), ("가시 −2", "thorns"), ("수호", "guard"), ("관통", "pierce"), ("꿰뚫기 −1", "pierce"), ("연쇄 −2", "chain"),
                ("무효", "negate"), ("빼앗김", "steal"), ("강화 해제", "cleanse"), ("충전 2", "charge"), ("플라즈마 1", "charge"), ("♥1 ⚔+1", "rage"), ("다시 자람", "regrow"), ("자람", "regrow"),
                ("출혈 −1", "bleed"), ("출혈 2", "debuff"), ("제물 증표", "mark"), ("흡혈 +2", "heal"), ("강탈 · 에테르", "ether_gain"),
                ("공포 1", "fear"), ("역병 2", "plague"),
                ("화상 −2", "burn_burst"), ("불씨 −1", "burn_burst"), ("화상 2", "scorch"), ("불씨", "scorch"), ("불씨 옮겨붙음", "scorch"), ("불길 · 재생 멈춤", "burn"),
                ("재생 +1", "regen"), ("치유 +2", "mend"), ("바다의 보호", "sea_guard"), ("가호", "ward"), ("정화", "purify"), ("굳건", "firm"), ("후퇴", "retreat"),
                ("마력 2", "charge"), ("오라 +1", "aura"),
                ("불꽃 사냥", "huntfire"), ("되받기 −2", "riposte"), ("과부하", "overload"), ("포식", "devour"), ("뿌리 흡수", "drain"), ("밀물", "flow"), ("썰물", "flow"), ("너울", "retreat"), ("심판", "judge"), ("경계의 화살 −1", "sentry"), ("표식", "mark"),
            };
            foreach (var (text, key) in cases) Assert.AreEqual(key, SfxPicker.ForFloat("7", text, "buff"), text);
            Assert.AreEqual(SfxPicker.FloatTable.Select(x => x.key).Distinct().Count(), cases.Select(c => c.key).Distinct().Count(), "every row key covered");
            Assert.IsNull(SfxPicker.ForFloat("7", "−3", "dmg"));
            Assert.IsNull(SfxPicker.ForFloat("7", "무효 2", ""), "anchored like the web regex");
        }

        [Test]
        public void FloatSfx_ClassRules()
        {
            Assert.AreEqual("life_heal", SfxPicker.ForFloat("life0", "+3", "heal"));
            Assert.AreEqual("shield_break", SfxPicker.ForFloat("7", "보호막 −1", "block"));
            Assert.AreEqual("ignite", SfxPicker.ForFloat("7", "불씨", "debuff ignite"));
            Assert.AreEqual("flame_armor", SfxPicker.ForFloat("7", "화상 1", "farmor"));
            Assert.AreEqual("snipe", SfxPicker.ForFloat("7", "−2", "dmg aim"));
            Assert.AreEqual("judge", SfxPicker.ForFloat("life1", "심판 −3", "heal"));
        }

        [Test]
        public void Alias_And_Banner()
        {
            Assert.AreEqual("life_hit", SfxPicker.Resolve("hitBig"));
            Assert.AreEqual("confirm_ready", SfxPicker.Resolve("confirm"));
            Assert.IsNull(SfxPicker.Resolve("banner_combat"));
            Assert.IsNull(SfxPicker.Resolve("crystal"));
            Assert.AreEqual("swing", SfxPicker.Resolve("swing"));
            Assert.AreEqual("banner_atk", SfxPicker.ForBanner("atkPrep", "me"));
            Assert.AreEqual("banner_def", SfxPicker.ForBanner("defPrep", "me"));
            Assert.AreEqual("banner_foe", SfxPicker.ForBanner("atkPrep", "foe"));
            Assert.AreEqual("banner_combat", SfxPicker.ForBanner("combat", "combat"));
            Assert.AreEqual(1f, SfxPicker.ChainRate(0)); Assert.AreEqual(1.12f, SfxPicker.ChainRate(9), 1e-6);
            Assert.AreEqual(.4f, SfxPicker.Volume("mid", 1), 1e-6); Assert.AreEqual(.18f, SfxPicker.Volume("low", 1), 1e-6); Assert.AreEqual(0, SfxPicker.Volume("off", 1));
            Assert.AreEqual(.6f, SfxPicker.Volume("mid", 3), 1e-6, "capped at 1.5");
        }

        // 화면 · 전투가 부르는 열쇠는 모두 소리 파일이 있다(별칭으로 끈 것은 빼고)
        [Test]
        public void UsedKeys_Exist()
        {
            var keys = new HashSet<string>(AudioLib.SfxKeys);
            Assert.Greater(keys.Count, 100);
            var used = new List<string> { "select", "unselect", "deny", "place", "swing", "equip", "burn", "shuffle", "confirm", "mulligan", "draw", "first_turn",
                "banner_atk", "banner_def", "ether_gain", "upkeep", "coin_flip", "coinHeads", "coinTails", "coin_reflip", "hit", "hitBig", "shatter", "sp_reveal",
                "life_heal", "shield_break", "ignite", "flame_armor", "snipe", "judge" };
            used.AddRange(SfxPicker.FloatTable.Select(x => x.key));
            var missing = used.Select(SfxPicker.Resolve).Where(k => k != null && !keys.Contains(k)).Distinct().ToList();
            CollectionAssert.IsEmpty(missing, "missing sfx: " + string.Join(", ", missing));
            Assert.IsNotNull(AudioLib.Sfx("coinHeads"), "clip loads");
            foreach (var b in AudioLib.BattleBgm.Concat(new[] { AudioLib.TitleBgm })) Assert.IsNotNull(AudioLib.Bgm(b), b);
        }

        [Test]
        public void Dedupe45ms()
        {
            var g = new SfxGate();
            Assert.IsTrue(g.Allow("hit", 1000));
            Assert.IsFalse(g.Allow("hit", 1044));
            Assert.IsTrue(g.Allow("block", 1044), "other keys are free");
            Assert.IsTrue(g.Allow("hit", 1044, force: true), "force skips the gate");
            Assert.IsFalse(g.Allow("hit", 1088));
            Assert.IsTrue(g.Allow("hit", 1089));
        }

        [Test]
        public void PickAvoidsRecent()
        {
            var all = AudioLib.BattleBgm; var rec = new List<string>();
            var rnd = new System.Random(7); var seq = new List<string>();
            for (int i = 0; i < 300; i++) seq.Add(BgmPicker.Pick(all, rec, rnd.NextDouble));
            for (int i = 3; i < seq.Count; i++) Assert.AreEqual(4, seq.Skip(i - 3).Take(4).Distinct().Count(), "no repeat within the last 3 at " + i);
            Assert.AreEqual(all.Count, seq.Distinct().Count(), "every track plays");
            var one = new List<string>();
            Assert.AreEqual("bgm_main", BgmPicker.Pick(new[] { "bgm_main" }, one, () => .9));
            Assert.AreEqual("bgm_main", BgmPicker.Pick(new[] { "bgm_main" }, one, () => .9), "a single title track repeats");
            Assert.AreEqual(0, one.Count);
        }

        [Test]
        public void CrossfadeStartsAt4s()
        {
            Assert.IsFalse(BgmPicker.ShouldAdvance(120, 115.9 - 0.0001 - 0.1));
            Assert.IsFalse(BgmPicker.ShouldAdvance(120, 116));
            Assert.IsTrue(BgmPicker.ShouldAdvance(120, 116.01));
            Assert.IsFalse(BgmPicker.ShouldAdvance(0, 0), "unknown length: wait");
            Assert.AreEqual(4000, BgmPicker.CrossfadeMs); Assert.AreEqual(.22f, BgmPicker.Levels["low"]); Assert.AreEqual(.5f, BgmPicker.Levels["mid"]);
        }
    }
}
