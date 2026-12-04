using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client.Tests
{
    // 4단계 Task 1: 연출 바탕 — 단계별 입자 수 · 수명 끝 정리 · 끔 · 히트 스톱 · 질감 · 메시
    public sealed class FxKitTests
    {
        GameObject root;
        FxKit Kit(FxLevel l)
        {
            root = new GameObject("fx", typeof(RectTransform), typeof(Canvas));
            return new FxKit((RectTransform)root.transform) { Level = l };
        }
        [TearDown] public void Down() { if (root != null) Object.DestroyImmediate(root); FxTier.Override(null); }

        [Test]
        public void Count_ScalesWithTier_OffIsZero()
        {
            Assert.AreEqual(0, FxTier.Count(40, FxLevel.Off));
            Assert.AreEqual(14, FxTier.Count(40, FxLevel.Low));
            Assert.AreEqual(28, FxTier.Count(40, FxLevel.Mid));
            Assert.AreEqual(40, FxTier.Count(40, FxLevel.Rich));
            Assert.AreEqual(1, FxTier.Count(1, FxLevel.Low), "켜져 있으면 최소 하나");
        }

        [Test]
        public void Burst_LivesThenClears()
        {
            var k = Kit(FxLevel.Rich);
            k.Burst(new Vector2(100, 100), Color.red, 30, 300, .5f, 10);
            k.Ring(new Vector2(100, 100), Color.white, 10, 60, .4f);
            Assert.AreEqual(31, k.Live);
            k.Tick(.1f);
            Assert.Greater(k.Live, 0);
            for (int i = 0; i < 20; i++) k.Tick(.1f);
            Assert.AreEqual(0, k.Live, "수명이 다하면 사라진다");
        }

        [Test]
        public void Off_MakesNothing_And_NoHitStop()
        {
            var k = Kit(FxLevel.Off);
            k.Burst(Vector2.zero, Color.red, 30, 300, .5f, 10); k.Glow(Vector2.zero, Color.white, 10, 20, .3f); k.Sparks(Vector2.zero, Color.white, 10, 100, .3f, 30);
            k.HitStop(.1f);
            Assert.AreEqual(0, k.Live); Assert.AreEqual(0, k.Stop);
        }

        [Test]
        public void HitStop_FreezesThenReleases()
        {
            var k = Kit(FxLevel.Mid);
            k.HitStop(.055f);
            float dt = .02f; Assert.IsTrue(k.Frozen(ref dt));
            dt = .02f; Assert.IsTrue(k.Frozen(ref dt));
            dt = .02f; Assert.IsFalse(k.Frozen(ref dt)); Assert.AreEqual(.005f, dt, 1e-4, "남은 시간은 넘겨준다");
            dt = .02f; Assert.IsFalse(k.Frozen(ref dt)); Assert.AreEqual(.02f, dt, 1e-6);
        }

        [Test]
        public void Delay_WaitsInvisible_ThenDraws()
        {
            var k = Kit(FxLevel.Rich);
            k.Glow(new Vector2(50, 50), Color.white, 20, 40, .5f, .2f);
            var b = root.GetComponentInChildren<FxBatch>();
            var vh = new VertexHelper();
            b.Fill(vh); Assert.AreEqual(0, vh.currentVertCount, "지연 중엔 그리지 않음");
            k.Tick(.25f);
            b.Fill(vh); Assert.AreEqual(4, vh.currentVertCount);
            vh.Dispose();
        }

        [Test]
        public void Textures_AllShapes()
        {
            foreach (FxShape s in System.Enum.GetValues(typeof(FxShape)))
            {
                var t = FxTex.Get(s);
                Assert.IsNotNull(t, s.ToString());
                Assert.AreSame(t, FxTex.Get(s), "캐시");
            }
            Assert.IsNotNull(FxTex.Additive);
            StringAssert.Contains("UIAdditive", FxTex.Additive.shader.name);
        }
    }
}
