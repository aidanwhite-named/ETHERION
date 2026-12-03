using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    public class DataTests
    {
        [Fact] public void Load_CountsMatchManifest() { var d = TestData.Load(); Assert.Equal(689, d.CARD_LIST.Count); Assert.Equal(924, d.CARDS.Count); }

        [Fact] public void Load_B1_03()
        {
            var c = TestData.Load().CARDS["B1-03"];
            Assert.Equal(4, c.a); Assert.Equal(0, c.d); Assert.Equal(1, c.h); Assert.Equal(1, c.lv); Assert.Equal(1, c.gift.ignite); Assert.Equal("B1", c.group);
        }

        [Fact] public void Load_StarterDeckOrderPreserved()
        {
            var k = TestData.Load().STARTER_DECKS["B1"].Select(p => p.Key).Take(3);
            Assert.Equal(new[] { "B1-02", "B1-05", "B1-08" }, k);
        }

        [Fact] public void Load_RulesExact()
        {
            var r = TestData.Load().RULES;
            Assert.Equal(50, r.deckSize); Assert.Equal(5, r.slots); Assert.Equal(13, r.maxCrystals); Assert.Equal(0.5, r.coinP);
        }

        static Func<string, string> Edit(string rel, Action<JObject> f)
        {
            return TestData.Override(rel, s => { var o = JObject.Parse(s); f(o); return o.ToString(Newtonsoft.Json.Formatting.None); });
        }

        [Fact] public void Load_RejectsUnknownKey()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => ((JObject)o["B1-03"])["zzz"] = 1)));
            Assert.Contains("B1-03", e.Message); Assert.Contains("zzz", e.Message);
            Assert.Equal("B1-03: unknown key 'zzz'", e.Message);
        }

        [Fact] public void Load_RejectsUnknownKeyInGift()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => ((JObject)o["B1-03"]["gift"])["zzz"] = true)));
            Assert.Equal("B1-03: unknown key 'gift.zzz'", e.Message);
        }

        [Fact] public void Load_RejectsUnknownKeyNestedInOps()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => ((JObject)o["CS-B1"]["ops"][1]["area"])["zzz"] = 1)));
            Assert.Equal("CS-B1: unknown key 'ops[1].area.zzz'", e.Message);
        }

        [Fact] public void Load_RejectsUnknownKeyInItemPrev()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => ((JObject)o["I2-1"]["item"]["prev"])["zzz"] = 1)));
            Assert.Equal("I2-1: unknown key 'item.prev.zzz'", e.Message);
        }

        [Fact] public void Load_RejectsUnknownKeyInOtherFiles()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("rules.json", o => o["zzz"] = 1)));
            Assert.Contains("rules.json", e.Message); Assert.Contains("zzz", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("tables.json", o => ((JObject)o["GROUPS"]["B1"])["zzz"] = "x")));
            Assert.Equal("tables.json: unknown key 'GROUPS.B1.zzz'", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("tables.json", o => o["ZZZ"] = 1)));
            Assert.Equal("tables.json: unknown key 'ZZZ'", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("keywords.json", o => ((JObject)o["RARE_AURA"]["B1"]["eff"])["zzz"] = 1)));
            Assert.Equal("keywords.json: unknown key 'RARE_AURA.B1.eff.zzz'", e.Message);
        }

        [Fact] public void Load_RejectsWrongType()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => o["B1-03"]["a"] = "x")));
            Assert.StartsWith("B1-03: ", e.Message); Assert.Contains("'a'", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => o["B1-03"]["a"] = 1.5)));
            Assert.Contains("'a'", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("cards/B1.json", o => o["B1-03"]["gift"]["ignite"] = true)));
            Assert.Contains("gift.ignite", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("rules.json", o => o["slots"] = "5")));
            Assert.Contains("slots", e.Message);
        }

        [Fact] public void Load_RejectsBaselineMismatch()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("manifest.json", o => o["baseline"] = "deadbeef")));
            Assert.Contains("baseline", e.Message); Assert.Contains("b7deed93", e.Message);
        }

        [Fact] public void Load_RejectsCountMismatch()
        {
            var e = Assert.Throws<DataException>(() => GameData.Load(Edit("manifest.json", o => o["activeCount"] = 688)));
            Assert.Contains("activeCount", e.Message);
            e = Assert.Throws<DataException>(() => GameData.Load(Edit("manifest.json", o => o["totalCount"] = 925)));
            Assert.Contains("totalCount", e.Message);
        }

        // R15: boolean | number 은 JS 형을 지킨다
        [Fact] public void MixedBoolNumber_KeepsJsType()
        {
            var d = TestData.Load();
            var b = d.CARDS["SP-A1"].gift.magic;
            Assert.True(b.IsBool); Assert.True(b.Bool); Assert.True(b.Truthy); Assert.Equal(1.0, b.ToNumber());
            var n = d.CARDS["G1-29"].gift.magic;
            Assert.False(n.IsBool); Assert.Equal(1.0, n.Number); Assert.True(n.Truthy);
            Assert.NotEqual(b, n);   // true !== 1
            Assert.True(d.CARDS["B2-42"].gift.shred.IsBool);
            Assert.True(d.CARDS["IA3-5"].item.prev.magic.IsBool);
        }

        [Fact] public void JsNumBool_Semantics()
        {
            Assert.False(JsNumBool.FromBool(false).Truthy); Assert.False(JsNumBool.FromNumber(0).Truthy); Assert.False(JsNumBool.FromNumber(double.NaN).Truthy);
            Assert.True(JsNumBool.FromNumber(-1).Truthy);
            Assert.Equal(0.0, JsNumBool.FromBool(false).ToNumber());
            Assert.Equal(JsNumBool.FromBool(true), JsNumBool.FromBool(true));
            Assert.True(JsNumBool.FromNumber(2) == JsNumBool.FromNumber(2));
            Assert.True(JsNumBool.FromNumber(1) != JsNumBool.FromBool(true));
        }

        // R16: null 과 없음을 가른다
        [Fact] public void NullVersusAbsent_Preserved()
        {
            var d = TestData.Load();
            var withNull = d.CARDS["SP-B1"]; var absent = d.CARDS["MB-01"];
            Assert.True(withNull.Has("w")); Assert.Null(withNull.w);
            Assert.False(absent.Has("w")); Assert.Null(absent.w);
            Assert.True(d.CARDS["B1-03"].Has("lock")); Assert.False(d.CARDS["MB-01"].Has("lock"));
            Assert.True(d.CARDS["B1-03"].Has("v12")); Assert.Null(d.CARDS["B1-03"].v12);
        }

        [Fact] public void KeyOrder_FollowsJson()
        {
            var c = TestData.Load().CARDS["B1-03"];
            Assert.Equal(new[] { "id", "type", "name", "group", "faction" }, c.KeyOrder.Take(5));
            Assert.Equal("active", c.KeyOrder[c.KeyOrder.Count - 1]);
            Assert.Equal(new[] { "ignite", "slotKeys" }, c.gift.KeyOrder);   // slotKeys = Task 19가 내보낼 때 덧붙인 열쇠(맨 끝)
            var op = TestData.Load().CARDS["MB-01"].ops[0];
            Assert.Equal(new[] { "op", "side", "area", "x", "coin" }, op.KeyOrder);
            Assert.Equal(new[] { "t", "n" }, op.area.KeyOrder);
        }

        [Fact] public void OpArgs_MixedTypes()
        {
            var d = TestData.Load();
            Assert.Contains(d.CARDS["PS-G3-1"].ops, o => o.x.IsString && o.x.Str == "a");
            Assert.Contains(d.CARDS["PS-B1-2"].ops, o => o.st != null && o.st.IsList);
            Assert.Contains(d.CARDS["PS-B3-2"].ops, o => o.st != null && !o.st.IsList);
        }

        [Fact] public void Regex_LoadedAsDefNotRegex()
        {
            var d = TestData.Load();
            Assert.Equal("^\\[생명 \\+", d.KW.ON_EQUIP_KW.Source); Assert.Equal("", d.KW.ON_EQUIP_KW.Flags);
            Assert.Equal("g", d.T.COIN_NOTE.Flags);
        }

        // R17
        [Fact] public void CardList_GroupOrderEqualsFileOrder()
        {
            var d = TestData.Load();
            foreach (var g in d.Manifest.groups.Concat(new[] { "_misc" }))
            {
                var fileActive = JObject.Parse(TestData.Read("cards/" + g + ".json")).Properties()
                    .Where(p => (bool)p.Value["active"]).Select(p => p.Name).ToList();
                var inList = d.CARD_LIST.Where(c => g == "_misc" ? !d.Manifest.groups.Contains(c.group) : c.group == g).Select(c => c.id).ToList();
                Assert.Equal(fileActive, inList);
            }
            var b1 = JObject.Parse(TestData.Read("cards/B1.json")).Properties().Where(p => (bool)p.Value["active"]).Select(p => p.Name).ToList();
            Assert.Equal(b1, d.CARD_LIST.Where(c => c.group == "B1").Select(c => c.id).ToList());
        }

        [Fact] public void Cards_InsertionOrderedFileOrder()
        {
            var d = TestData.Load();
            var ids = d.CARDS.Select(p => p.Key).ToList();
            Assert.Equal("B1-01", ids[0]);
            var all = new List<string>();
            foreach (var g in d.Manifest.groups.Concat(new[] { "_misc" })) all.AddRange(JObject.Parse(TestData.Read("cards/" + g + ".json")).Properties().Select(p => p.Name));
            Assert.Equal(all, ids);
        }

        [Fact] public void Tables_AndKeywords_Typed()
        {
            var d = TestData.Load();
            Assert.Equal(218, d.T.RETIRED_CARDS.Count);
            Assert.Equal("common", d.T.GRADES["common"].id);
            Assert.Equal(3.5, d.T.GRADES["upgrade"].rank);
            Assert.Equal(0.5, d.T.ABYSS.leech);
            Assert.Equal(new[] { "B1", "B2", "B3" }, d.T.FACTIONS["brass"].groups);
            Assert.Equal(18, d.KW.UNIQUE_ABIL.Count);
            Assert.Equal(1, d.KW.RARE_AURA["B1"].eff.a);
            Assert.Equal("방어무시", d.KW.ABIL_WHEN.both[0]);
            Assert.Equal(9, d.STARTER_DECKS.Count); Assert.Equal(9, d.HARD_DECKS.Count);
        }
    }
}
