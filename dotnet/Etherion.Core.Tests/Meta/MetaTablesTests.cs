using System;
using System.IO;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Meta;
using Etherion.Core.Tests.Basics;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Core.Tests.Meta
{
    // 서버 계획 Task 5 — Data/meta.json(메타 규칙 표) 읽기
    public class MetaTablesTests
    {
        [Fact]
        public void MetaTables_Load()
        {
            var d = TestData.Load();
            var m = d.Meta;
            Assert.NotNull(m);
            Assert.Equal(CoreInfo.BaselineCommit, m.Baseline);
            Assert.Equal(new[] { "store", "economy", "trade", "level", "pilgrim-rules", "expedition", "rewards", "fusion", "quests" }.Select(f => "js/" + f + ".js"), m.Files);
            foreach (var k in new[] { "ECON", "PRICE_OVERRIDE", "SHOP_FLAT", "SHOP_GRADE_PRICE", "SHOP_VALUE", "SHOP_STOCK", "SHOP_SELL_RATE", "UPGRADE_COST", "UPGRADE_SEALS",
                "TRADE", "LEVEL", "PILGRIM", "REWARD", "RARE_FUSE", "ORB", "QUEST", "QUEST_DAILY", "QUEST_WEEKLY", "TITLES", "ACHIEVEMENTS", "ACH_TIER", "TRIAL",
                "DRAGONS", "VOID_SEAT", "EXP_LEN", "EXP_BONUS_GOLD", "ADMIN_ID", "GUEST_ID", "REG_MAX_FLAGS", "OPEN_PLAY" })
                Assert.NotNull(m.Table(k));
            foreach (var k in new[] { "UPGRADE_RETIRED", "GONE_SWAP", "DECK50_ADD", "DECK_LISTS" }) Assert.NotNull(m.DataTable(k));

            Assert.Equal(1000, (int)m.Table("ECON")["startGold"]);
            Assert.Equal(0.005, (double)m.Table("ECON")["rate"]["ai"]);
            Assert.Equal(100, ((JArray)m.Table("LEVEL")["table"]).Count);
            Assert.Equal(180000, (int)m.Table("LEVEL")["table"][2]);
            Assert.Equal("^(판매|거래)", (string)m.Table("LEVEL")["noXp"]["$regex"]);
            Assert.Equal(10, ((JArray)m.Table("QUEST_DAILY")).Count);
            Assert.Null(m.Table("QUEST_DAILY")[0]["on"]);   // 함수 칸은 빠지고 이름만 Functions에
            Assert.Contains("QUEST_DAILY[play].on", m.Functions);
            Assert.Contains("register", m.Code["Store"]);
            Assert.Contains("livePair", m.Code["TradeLocal"]);
            Assert.Throws<DataException>(() => m.Table("ZZZ"));

            Assert.Equal(d.CARDS.Count, m.Cards.Count);
            var c = m.Card("B1-03");
            Assert.Equal("uncommon", c.grade); Assert.Equal(4, c.maxCopies); Assert.Equal(100, c.cardPrice);
            Assert.Equal(200, c.shopPriceBase); Assert.Equal(80, c.stockMax); Assert.True(c.tradable);
            Assert.Null(m.Card("ZZZ")); Assert.Null(m.Card(null));
            foreach (var kv in d.CARDS)
            {
                var mc = m.Card(kv.Key);
                Assert.Equal(CardFns.MaxCopiesOf(d, kv.Value), mc.maxCopies);
                Assert.Equal(Etherion.Core.Ai.Grades.GradeOf(d, kv.Value), mc.grade);
            }
        }

        [Fact]
        public void MetaTables_MissingFile_IsNull()
        {
            var d = GameData.Load(f => f == "meta.json" ? throw new FileNotFoundException(f) : TestData.Read(f));
            Assert.Null(d.Meta);
            Assert.Equal(924, d.CARDS.Count);
            d = GameData.Load(f => f == "meta.json" ? null : TestData.Read(f));
            Assert.Null(d.Meta);
        }

        static Func<string, string> Edit(Action<JObject> f)
        {
            return TestData.Override("meta.json", s => { var o = JObject.Parse(s); f(o); return o.ToString(Newtonsoft.Json.Formatting.None); });
        }

        [Fact]
        public void MetaTables_RejectsBadShape()
        {
            Assert.Contains("unknown key", Assert.Throws<DataException>(() => GameData.Load(Edit(o => o["zzz"] = 1))).Message);
            Assert.Contains("missing key 'tables'", Assert.Throws<DataException>(() => GameData.Load(Edit(o => o.Remove("tables")))).Message);
            Assert.Contains("baseline", Assert.Throws<DataException>(() => GameData.Load(Edit(o => o["baseline"] = "deadbeef"))).Message);
            Assert.Contains("unknown card", Assert.Throws<DataException>(() => GameData.Load(Edit(o => { var c = (JObject)o["cards"]; var v = c["B1-03"]; c.Remove("B1-03"); c["ZZ-1"] = v; }))).Message);
            Assert.Contains("missing active card 'B1-03'", Assert.Throws<DataException>(() => GameData.Load(Edit(o => ((JObject)o["cards"]).Remove("B1-03")))).Message);
            Assert.Contains("must have 6 values", Assert.Throws<DataException>(() => GameData.Load(Edit(o => ((JArray)o["cards"]["B1-03"]).RemoveAt(5)))).Message);
            Assert.Contains("must be integer", Assert.Throws<DataException>(() => GameData.Load(Edit(o => o["cards"]["B1-03"][1] = 1.5))).Message);
        }
    }
}
