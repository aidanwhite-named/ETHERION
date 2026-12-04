using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 4: 색 · 글꼴 표
    public class ThemeTests
    {
        [Test]
        public void Colors_FromWebAndData()
        {
            Assert.AreEqual("F6E2A8", ColorUtility.ToHtmlStringRGB(Theme.GoldHi));
            Assert.AreEqual("4EA8FF", ColorUtility.ToHtmlStringRGB(Theme.Grade("rare")));
            Assert.AreEqual("F06A48", ColorUtility.ToHtmlStringRGB(Theme.Group("B1")));
            Assert.AreEqual("FF6B3D", ColorUtility.ToHtmlStringRGB(Theme.Element("fire")));
            Assert.AreEqual(0.86f, Theme.Panel.a, 1e-4);
        }

        [Test]
        public void Fonts_Load()
        {
            foreach (var f in new[] { Theme.Body, Theme.CardName, Theme.NameAlt, Theme.Number, Theme.Title })
            {
                Assert.IsNotNull(f);
                Assert.AreNotEqual(TMPro.TMP_Settings.defaultFontAsset, f);
            }
            Assert.IsTrue(Theme.Body.HasCharacters("에테리온", out _, false, true), "Hahmlet draws Korean");
        }
    }
}
