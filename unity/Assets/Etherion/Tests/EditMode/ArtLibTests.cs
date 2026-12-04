using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Etherion.Client.Tests
{
    // 3단계 Task 4: 그림 찾기 (먼저 python3 tools/unity/sync.py)
    public class ArtLibTests
    {
        [Test]
        public void EveryActiveCard_HasArtOrEmblem()
        {
            var D = DataBundle.Shared;
            var miss = new List<string>();
            int art = 0;
            foreach (var c in D.CARD_LIST)
            {
                if (ArtLib.CardArt(c.id) != null) { art++; continue; }
                if (ArtLib.Emblem(c.group) == null) miss.Add(c.id + "(" + c.group + ")");
            }
            Assert.IsEmpty(miss, "no art and no emblem: " + string.Join(", ", miss.Take(20)));
            Assert.Greater(art, D.CARD_LIST.Count / 2, "most active cards have art");
        }

        [Test]
        public void EveryGroup_HasFrameAndEmblem()
        {
            var groups = DataBundle.Shared.Manifest.groups;
            Assert.AreEqual(9, groups.Count);
            foreach (var g in groups)
            {
                Assert.IsNotNull(ArtLib.Frame(g), "frame " + g);
                Assert.IsNotNull(ArtLib.Emblem(g), "emblem " + g);
                Assert.IsNotNull(ArtLib.Ui("banner/" + g + ".png?v=1"), "banner " + g);
                Assert.IsNotNull(ArtLib.Ui("pips/pip_" + g), "pip " + g);
            }
        }

        [Test]
        public void BattleRelics_Load()
        {
            Assert.IsNotNull(ArtLib.CardBack(false)); Assert.IsNotNull(ArtLib.CardBack(true));
            Assert.IsNotNull(ArtLib.BattleBg(false)); Assert.IsNotNull(ArtLib.BattleBg(true)); Assert.IsNotNull(ArtLib.BattleBg(false, true));
            foreach (var p in new[] { "pyre/pyre_back", "pyre/pyre_fire", "pyre/pyre_front", "ether/ether_back", "ether/ether_front", "ether/ether_emb", "life/heart_glass", "life/heart_blood", "life/heart_top" })
                Assert.IsNotNull(ArtLib.Ui(p), p);
            Assert.IsNull(ArtLib.CardArt("NO-SUCH-CARD"));
            Assert.IsNull(ArtLib.Frame("item"));
        }
    }
}
