using System;
using System.Collections.Generic;
using System.IO;
using Etherion.Core.Canonical;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Parity;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    public class CanonTests
    {
        static string Oracle(params string[] rel) { return Path.Combine(RepoPaths.Root, "tools", "oracle", Path.Combine(rel)); }
        public static string SmokeMatches { get { return Oracle("golden", "smoke", "matches.jsonl.gz"); } }

        [Fact]
        public void Canon_Fixtures_MatchJs()
        {
            var cases = (List<object>)StrictJson.Parse(File.ReadAllText(Oracle("fixtures", "canon_cases.json")));
            Assert.True(cases.Count >= 50, "canon_cases.json has " + cases.Count + " cases");
            int thrown = 0;
            for (int i = 0; i < cases.Count; i++)
            {
                var c = (List<object>)cases[i];
                var input = StrictJson.Markers(c[0]);
                var want = (string)c[1];
                if (want == null)
                {
                    Assert.Throws<CanonException>(() => Canon.WriteValue(input));
                    thrown++;
                    continue;
                }
                string got;
                try { got = Canon.WriteValue(input); }
                catch (Exception e) { throw new Xunit.Sdk.XunitException("case " + i + " threw " + e.Message); }
                Assert.True(want == got, "case " + i + ": want " + want + " got " + got);
            }
            Assert.True(thrown >= 5);
        }

        [Fact]
        public void Canon_RejectsNonJson()
        {
            Assert.Throws<CanonException>(() => Canon.WriteValue(JsUndefined.Value));            // 맨 위 undefined
            Assert.Throws<CanonException>(() => Canon.WriteValue(JsNullable<int>.Undefined));
            Assert.Throws<CanonException>(() => Canon.WriteValue(new object()));
            Assert.Throws<CanonException>(() => Canon.WriteValue(1.5f));                          // JS에 없는 float
            var loop = new List<object>(); loop.Add(loop);
            Assert.Throws<CanonException>(() => Canon.WriteValue(loop));                           // 순환
            var m = new OrderedMap<string, object>(); m["a"] = JsNullable<int>.Null; m["b"] = JsNullable<int>.Undefined; m["c"] = JsNullable<int>.Of(3);
            Assert.Equal("{\"a\":null,\"c\":3}", Canon.WriteValue(m));
            Assert.Equal("[null,null,3]", Canon.WriteValue(new List<object> { JsNullable<int>.Null, JsNullable<int>.Undefined, 3 }));
            Assert.Equal("[true,1,\"half\",false]", Canon.WriteValue(new List<object> { JsNumBool.FromBool(true), JsNumBool.FromNumber(1), (JsBoolStr)"half", (JsBoolStr)false }));
            var im = new OrderedMap<int, string>(); im[10] = "x"; im[9] = "y";
            Assert.Equal("{\"10\":\"x\",\"9\":\"y\"}", Canon.WriteValue(im));
        }

        // node -e 'for (const x of [0.1, 0.1+0.2, 1/3, 5e-7, 1e-6, 123456789012345680000, 1e21, 2**53, -1.5, 0.000001234, 100, 1e20, 5e-324,
        //   1.7976931348623157e308, 2**-1074*3, 1e-7, 123e-20, 1.5e300, 2**-1022, 4.35, 0.011704753153026104]) console.log(JSON.stringify(String(x)))'
        // (node v22.15.0)
        [Theory]
        [InlineData(0.1, "0.1")]
        [InlineData(0.1 + 0.2, "0.30000000000000004")]
        [InlineData(1.0 / 3, "0.3333333333333333")]
        [InlineData(5e-7, "5e-7")]
        [InlineData(1e-6, "0.000001")]
        [InlineData(123456789012345680000.0, "123456789012345680000")]
        [InlineData(1e21, "1e+21")]
        [InlineData(9007199254740992.0, "9007199254740992")]
        [InlineData(-1.5, "-1.5")]
        [InlineData(0.000001234, "0.000001234")]
        [InlineData(100.0, "100")]
        [InlineData(1e20, "100000000000000000000")]
        [InlineData(5e-324, "5e-324")]
        [InlineData(1.7976931348623157e308, "1.7976931348623157e+308")]
        [InlineData(1.5e-323, "1.5e-323")]
        [InlineData(1e-7, "1e-7")]
        [InlineData(1.23e-18, "1.23e-18")]
        [InlineData(1.5e300, "1.5e+300")]
        [InlineData(2.2250738585072014e-308, "2.2250738585072014e-308")]
        [InlineData(4.35, "4.35")]
        [InlineData(0.011704753153026104, "0.011704753153026104")]
        [InlineData(0.0, "0")]
        [InlineData(double.NaN, "NaN")]
        [InlineData(double.PositiveInfinity, "Infinity")]
        [InlineData(double.NegativeInfinity, "-Infinity")]
        public void NumberToString_MatchesNode(double x, string js)
        {
            Assert.Equal(js, JsMath.NumberToString(x));
        }

        // xUnit은 InlineData의 0.0과 -0.0을 같은 것으로 보아 하나를 버린다 — 따로 (node: String(-0) → "0")
        [Fact]
        public void NumberToString_NegativeZero()
        {
            var negZero = -0.0;
            Assert.True(double.IsNegative(negZero));
            Assert.Equal("0", JsMath.NumberToString(negZero));
            Assert.Equal("0", Canon.WriteValue(negZero));
        }

        // smoke matches의 모든 state: 읽어서 다시 쓰면 원문 그대로. 복사본도 같은 글.
        [Fact]
        public void Canon_RoundTrip_GoldenStates()
        {
            var D = TestData.Load();
            int lines = 0, states = 0, itemAbsent = 0, itemNull = 0, scorchTNull = 0, scorchTInt = 0, burnsByNull = 0, burnsByInt = 0;
            foreach (var line in StrictJson.GzLines(SmokeMatches))
            {
                lines++;
                var root = (OrderedMap<string, object>)StrictJson.Parse(line);
                // 줄 전체가 canon(JS 기록기 출력)과 같다 → 줄 안 state의 canon = 그 state의 원문 조각
                Assert.True(line == Canon.WriteValue(root), "line " + lines + ": generic canon differs from recorded line");
                foreach (var ev in (List<object>)root["timeline"])
                {
                    var e = (OrderedMap<string, object>)ev;
                    if (!e.ContainsKey("state")) continue;
                    states++;
                    var want = Canon.WriteValue(e["state"]);
                    var m = StateJson.ReadMatchState(want, D);
                    var got = Canon.Write(m);
                    if (got != want) Assert.Fail("line " + lines + " " + e["t"] + ": " + FirstDiff(want, got));
                    var c = m.Clone();
                    Assert.True(want == Canon.Write(c), "line " + lines + ": clone canon differs — " + FirstDiff(want, Canon.Write(c)));
                    foreach (var p in m.players)
                    {
                        foreach (var it in p.hand) { if (it.item.IsUndefined) itemAbsent++; }
                        foreach (var it in p.field)
                        {
                            if (it == null) continue;
                            if (it.item.IsNull) itemNull++;
                            if (it.t == null || it.t.keep == null) continue;
                            if (it.t.keep.scorchT.IsNull) scorchTNull++; else if (it.t.keep.scorchT.HasValue) scorchTInt++;
                            foreach (var b in it.t.keep.burns ?? new List<KeepMark>()) { if (b.by.IsNull) burnsByNull++; else burnsByInt++; }
                        }
                    }
                }
            }
            Assert.Equal(20, lines);
            Assert.Equal(1307, states);
            // 없음(undefined)과 null이 둘 다 나왔고 둘 다 그대로 돌아왔다
            Assert.True(itemAbsent > 0 && itemNull > 0, "item absent " + itemAbsent + " null " + itemNull);
            Assert.True(scorchTNull > 0 && scorchTInt > 0, "scorchT null " + scorchTNull + " int " + scorchTInt);
            Assert.True(burnsByNull > 0 && burnsByInt > 0, "burns.by null " + burnsByNull + " int " + burnsByInt);
        }

        public static string FirstDiff(string a, string b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            int s = Math.Max(0, i - 120);
            return "at " + i + "\n want …" + a.Substring(s, Math.Min(a.Length - s, 240)) + "\n got  …" + b.Substring(s, Math.Min(b.Length - s, 240));
        }
    }
}
