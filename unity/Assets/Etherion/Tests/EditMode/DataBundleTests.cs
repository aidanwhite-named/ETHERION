using System.IO;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    public class DataBundleTests
    {
        static string DataDir { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "com.etherion.core", "Data")); } }

        [Test]
        public void Bundle_LoadsSameDataAsDataDir()
        {
            var a = DataBundle.Load();
            var b = GameData.Load(DataDir);
            Assert.AreEqual(b.CARD_LIST.Count, a.CARD_LIST.Count);
            CollectionAssert.AreEqual(b.Manifest.groups, a.Manifest.groups);
            CollectionAssert.AreEqual(b.STARTER_DECKS.Select(kv => kv.Key).ToList(), a.STARTER_DECKS.Select(kv => kv.Key).ToList());
            foreach (var g in b.STARTER_DECKS.Select(kv => kv.Key))
                CollectionAssert.AreEqual(b.STARTER_DECKS[g].Select(kv => kv.Key + ":" + kv.Value).ToList(), a.STARTER_DECKS[g].Select(kv => kv.Key + ":" + kv.Value).ToList(), g);
        }
    }

    public class SelfCheckTests
    {
        [Test]
        public void AllCasesPass_InEditor()
        {
            var r = SelfCheck.Run(DataBundle.Shared, DataBundle.SelfCheckCases(), null);
            Assert.IsTrue(r.Ok, r.Line);
            Assert.AreEqual(36, r.total);
        }
    }
}
