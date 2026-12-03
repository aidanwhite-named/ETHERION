using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    // Task 19(설계 6.2): 규칙이 읽는 미리 계산한 필드(slotKeys · evKind · evN)가 옛 한국어 글 읽기와 모든 카드에서 같다.
    public class RuleFieldsTests
    {
        static IEnumerable<(string where, AbSrc src, string evName, string evKind, int evN)> Sources(GameData d)
        {
            foreach (var kv in d.CARDS)
            {
                var c = kv.Value;
                if (c.gift != null) yield return (kv.Key + ".gift", AbSrc.Of(c.gift), c.gift.evName, c.gift.evKind, c.gift.evN);
                if (c.item != null) yield return (kv.Key + ".item", AbSrc.Of(c.item), c.item.evName, c.item.evKind, c.item.evN);
            }
        }

        [Fact]
        public void SlotKeys_EqualOldTextOrder_ForEveryGiftAndItem()
        {
            var d = TestData.Load(); int n = 0, nonEmpty = 0;
            foreach (var s in Sources(d))
            {
                var old = OldTextRules.AbilSlots(d, s.src);
                var now = CardFns.AbilSlotsOf(d, s.src);
                Assert.True(old.Select(x => x.k).SequenceEqual(now.Select(x => x.k)), s.where + ": old " + string.Join(",", old.Select(x => x.k)) + " / now " + string.Join(",", now.Select(x => x.k)));
                for (int i = 0; i < old.Count; i++) Assert.Equal(old[i].v, now[i].v);
                n++; if (old.Count > 0) nonEmpty++;
            }
            Assert.True(n > 250 && nonEmpty > 200, "견본이 너무 적다: " + n + " · " + nonEmpty);
        }

        [Fact]
        public void EvFields_EqualOldTextReading_ForEveryGiftAndItem()
        {
            var d = TestData.Load(); int amps = 0, lifes = 0;
            foreach (var s in Sources(d))
            {
                double amp = s.evKind == "amp" ? s.evN : 0;
                Assert.True(OldTextRules.Amp(s.evName) == amp, s.where + ": amp " + s.evName);
                var life = OldTextRules.LifeOnEquip(s.evName);
                Assert.True(life == (s.evKind == "life" ? (int?)s.evN : null), s.where + ": life " + s.evName);
                Assert.True(s.evKind == null ? s.evN == 0 : s.evKind == "amp" || s.evKind == "life", s.where + ": evKind " + s.evKind);
                if (s.evKind == null) Assert.True(string.IsNullOrEmpty(s.evName) || (OldTextRules.Amp(s.evName) == 0 && life == null), s.where + ": 글이 있는데 evKind가 없다");
                if (s.evKind == "amp") amps++; if (s.evKind == "life") lifes++;
            }
            Assert.True(amps >= 10 && lifes >= 2, "증폭 " + amps + " · 생명 " + lifes);
        }

        static GameData LoadEdited(string rel, Action<JObject> edit)
        {
            return GameData.Load(f =>
            {
                var text = TestData.Read(f);
                if (f != rel) return text;
                var o = JObject.Parse(text); edit(o); return o.ToString(Newtonsoft.Json.Formatting.None);
            });
        }

        [Fact]
        public void Load_RequiresSlotKeys_AndChecksThemAgainstTheAbilities()
        {
            var e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => ((JObject)o["B1-03"]["gift"]).Remove("slotKeys")));
            Assert.Contains("slotKeys", e.Message);
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => ((JObject)o["I2-1"]["item"]).Remove("slotKeys")));
            Assert.Contains("slotKeys", e.Message);
            // 능력을 고치고 slotKeys를 잊으면: 없는 열쇠 · 겹침 · 설정되지 않은 능력
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => o["B1-03"]["gift"]["slotKeys"] = new JArray("zzz")));
            Assert.Contains("unknown slot key", e.Message);
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => o["B1-03"]["gift"]["slotKeys"] = new JArray("ignite", "ignite")));
            Assert.Contains("repeats", e.Message);
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => o["B1-03"]["gift"]["slotKeys"] = new JArray("ignite", "thorns")));
            Assert.Contains("not set", e.Message);
        }

        [Fact]
        public void Load_RejectsAnAbilityMissingFromSlotKeys()
        {
            // 능력을 더하고 slotKeys를 그대로 두면(가장 흔한 손 편집 실수) 카드와 열쇠를 대며 멈춘다
            var e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => o["B1-03"]["gift"]["thorns"] = 1));
            Assert.Contains("B1-03.gift", e.Message); Assert.Contains("'thorns'", e.Message); Assert.Contains("missing from slotKeys", e.Message);
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => o["I2-1"]["item"]["shred"] = true));
            Assert.Contains("I2-1.item", e.Message); Assert.Contains("'shred'", e.Message);
            // 목록에 더하면 받는다
            LoadEdited("cards/B1.json", o => { o["B1-03"]["gift"]["thorns"] = 1; o["B1-03"]["gift"]["slotKeys"] = new JArray("thorns", "ignite"); });
            // 글을 읽지 않고 가려낼 수 있는 칸 아닌 것은 목록 없이 받는다: 장착 생명(evKind life) · UNIQUE_ABIL에 없는 u · auraG 없는 aura
            LoadEdited("cards/B1.json", o => o["B1-03"]["gift"]["u"] = "no-such-unique");
            LoadEdited("cards/B1.json", o => o["B1-03"]["gift"]["aura"] = 1);
            LoadEdited("cards/B1.json", o => { var g = (JObject)o["B1-03"]["gift"]; g["evName"] = "생명 +2"; g["evKind"] = "life"; g["evN"] = 2; });
            // evName이 증폭이면 칸이다 — 목록에 없으면 멈춘다
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => { var g = (JObject)o["B1-03"]["gift"]; g["evName"] = "증폭 1"; g["evKind"] = "amp"; g["evN"] = 1; }));
            Assert.Contains("'evName'", e.Message);
        }

        [Fact]
        public void Load_ChecksEvKind()
        {
            var e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => { var g = (JObject)o["B1-03"]["gift"]; g["evName"] = "증폭 1"; g["evKind"] = "zzz"; }));
            Assert.Contains("evKind", e.Message);
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => ((JObject)o["B1-03"]["gift"])["evKind"] = "amp"));
            Assert.Contains("needs evName", e.Message);
            e = Assert.Throws<DataException>(() => LoadEdited("cards/B1.json", o => ((JObject)o["I2-1"]["item"])["evKind"] = "life"));
            Assert.Contains("needs evName", e.Message);
        }
    }
}
