using System;
using System.Linq;
using Etherion.Core.Meta;
using Etherion.Core.Tests.Basics;
using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Meta
{
    // 서버 계획 Task 7~12 — 메타 규칙(Runtime/Meta)을 메타 정답(meta.jsonl.gz)과 견준다
    public class MetaParityTests
    {
        readonly ITestOutputHelper _out;
        public MetaParityTests(ITestOutputHelper o) { _out = o; }

        static readonly Lazy<MetaData> _md = new Lazy<MetaData>(() => new MetaData(TestData.Load()));

        GoldenMeta.Report Run(Func<string, bool> ported)
        {
            var rep = GoldenMeta.Run(_md.Value, MetaFeatures.Lines(MetaFeatures.GoldenFile), ported);
            _out.WriteLine(MetaFeatures.GoldenFile);
            _out.WriteLine(rep.ToString());
            return rep;
        }

        static void Check(GoldenMeta.Report rep, params string[] mustSee)
        {
            Assert.True(rep.FailCount == 0, rep.ToString());
            foreach (var fn in mustSee) Assert.True(rep.SameByFn.ContainsKey(fn), fn + " never compared:\n" + rep);
        }

        // Task 7: store.js 함수 줄
        [Fact]
        public void Meta_Store_MatchesGolden()
        {
            var rep = Run(MetaFeatures.Only(MetaFeatures.Store7));
            Check(rep, MetaFeatures.Store7.ToArray());
        }

        // 옮긴 함수 전부(MetaApi.Functions) — 아직 안 옮긴 fn의 줄은 건너뛰고 수를 보고한다(Ported 틀)
        [Fact]
        public void Meta_PortedSet()
        {
            var rep = Run(MetaApi.Has);
            Assert.True(rep.FailCount == 0, rep.ToString());
            Assert.True(rep.Compared > 0);
            foreach (var fn in MetaApi.Functions) Assert.True(rep.SameByFn.ContainsKey(fn), fn + " is ported but never compared:\n" + rep);
        }

        [Fact]
        public void Meta_ApplyAfter_And_Fnv()
        {
            Assert.Equal(0x811c9dc5u, GoldenMeta.Fnv(""));
            var db = Newtonsoft.Json.Linq.JToken.Parse("{\"users\":{\"a\":{\"x\":1}},\"stock\":{}}");
            var after = (Newtonsoft.Json.Linq.JArray)JsJson.Parse("[[[\"users\",\"a\",\"x\"]],[[\"users\",\"b\"],{\"y\":2}],[[\"stock\",\"c\"],1]]");
            Assert.Equal("{\"users\":{\"a\":{},\"b\":{\"y\":2}},\"stock\":{\"c\":1}}", JsJson.Stringify(GoldenMeta.ApplyAfter(db, after)));
        }
    }
}
