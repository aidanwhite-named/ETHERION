using System.Collections.Generic;
using Etherion.Core.Js;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    public class JsMathTests
    {
        [Fact]
        public void JsMath_RoundFloorTrunc_MatchJs()
        {
            Assert.Equal(0.0, JsMath.Round(-0.5)); Assert.Equal(3.0, JsMath.Round(2.5)); Assert.Equal(-2.0, JsMath.Round(-2.5));
            Assert.Equal(-2, JsMath.FloorInt(-1.5)); Assert.Equal(-1.0, JsMath.Trunc(-1.5));
            Assert.Equal(-1, JsMath.ToInt32(4294967295.0)); Assert.Equal(4294967295u, JsMath.ToUint32(-1));
        }

        [Fact]
        public void Round_EdgeCases()
        {
            Assert.Equal(0.0, JsMath.Round(0.49999999999999994));
            Assert.Equal(1.0, JsMath.Round(0.5));
            Assert.True(double.IsNegative(JsMath.Round(-0.5)));   // JS: -0
            Assert.True(double.IsNegative(JsMath.Round(-0.2)));
            Assert.Equal(-3.0, JsMath.Round(-3.5));
            Assert.Equal(4503599627370497.0, JsMath.Round(4503599627370497.0));
            Assert.Equal(9007199254740992.0, JsMath.Round(9007199254740992.0));
            Assert.Equal(1e300, JsMath.Round(1e300));
            Assert.True(double.IsNaN(JsMath.Round(double.NaN)));
            Assert.Equal(double.PositiveInfinity, JsMath.Round(double.PositiveInfinity));
            Assert.Equal(3, JsMath.RoundInt(2.5));
        }

        [Fact]
        public void ToInt32_AnyDouble()
        {
            Assert.Equal(0, JsMath.ToInt32(double.NaN));
            Assert.Equal(0, JsMath.ToInt32(double.PositiveInfinity));
            Assert.Equal(0, JsMath.ToInt32(double.NegativeInfinity));
            Assert.Equal(1, JsMath.ToInt32(4294967297.0));
            Assert.Equal(int.MinValue, JsMath.ToInt32(2147483648.0));
            Assert.Equal(-1, JsMath.ToInt32(-1.9));
            Assert.Equal(1, JsMath.ToInt32(1.9));
            Assert.Equal(0, JsMath.ToInt32(4294967296.0));
            Assert.Equal(0, JsMath.ToInt32(1e300));            // 2^32의 배수
            Assert.Equal(-1294967296, JsMath.ToInt32(3000000000.0));
            Assert.Equal(1294967296u + 2000000000u, JsMath.ToUint32(3294967296.0));
            Assert.Equal(0u, JsMath.ToUint32(double.NaN));
            Assert.Equal(4294967295u, JsMath.ToUint32(-4294967297.0));
        }

        [Fact]
        public void Imul_Wraps()
        {
            Assert.Equal(-1, JsMath.Imul(65535, 65537));
            Assert.Equal(-5, JsMath.Imul(-1, 5));
            Assert.Equal(5, JsMath.Imul(5, 1));
            Assert.Equal(unchecked(65536 * 65536), JsMath.Imul(65536, 65536));
        }

        [Fact]
        public void JsSort_Stable_KeepsTieOrder()
        {
            var l = new List<(int k, char t)> { (1, 'a'), (0, 'b'), (1, 'c'), (0, 'd') };
            JsSort.Stable(l, (x, y) => x.k - y.k);
            Assert.Equal("bdac", new string(l.ConvertAll(e => e.t).ToArray()));
        }

        [Fact]
        public void JsSort_Stable_ManyTies_AndZeroComparator()
        {
            var l = new List<(int k, int i)>();
            for (int i = 0; i < 200; i++) l.Add((i % 3, i));
            JsSort.Stable(l, (x, y) => x.k - y.k);
            for (int i = 1; i < l.Count; i++)
                Assert.True(l[i - 1].k < l[i].k || (l[i - 1].k == l[i].k && l[i - 1].i < l[i].i));
            // 비교가 늘 0(같음)이면 순서 그대로(비교 함수가 int라 NaN은 나오지 않는다 — JS의 NaN 비교는 호출하는 쪽이 0으로 바꾸는 자리)
            var m = new List<int> { 3, 1, 2 };
            JsSort.Stable(m, (x, y) => 0);
            Assert.Equal(new[] { 3, 1, 2 }, m);
        }

        [Fact]
        public void OrderedMap_ReinsertGoesLast()
        {
            var m = new OrderedMap<string, int>();
            m["a"] = 1; m["b"] = 2; m["c"] = 3;
            Assert.True(m.Remove("a"));
            m["a"] = 4;
            var keys = new List<string>();
            foreach (var kv in m) keys.Add(kv.Key);
            Assert.Equal(new[] { "b", "c", "a" }, keys);
            m["b"] = 9;   // 덮어쓰기는 자리 그대로
            keys.Clear();
            foreach (var kv in m) keys.Add(kv.Key);
            Assert.Equal(new[] { "b", "c", "a" }, keys);
            Assert.Equal(3, m.Count);
            Assert.False(m.ContainsKey("zz"));
            Assert.True(m.TryGetValue("b", out var v) && v == 9);
        }
    }
}
