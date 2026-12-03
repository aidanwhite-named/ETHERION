using System.IO;
using Etherion.Core.Flow;
using Etherion.Parity;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    // Unity 자체 검사 파일(unity/Assets/Etherion/Resources/selfcheck.json, 커밋)이 지금 Core · 데이터와 맞는가.
    //   어긋나면: dotnet run --project dotnet/Etherion.Tools -c Release -- selfcheck 로 다시 만든다
    public class SelfCheckFileTests
    {
        static string FilePath { get { return Path.Combine(RepoPaths.Root, "unity", "Assets", "Etherion", "Resources", "selfcheck.json"); } }

        [Fact]
        public void Committed_SelfCheck_MatchesCore()
        {
            Assert.True(File.Exists(FilePath), "selfcheck.json 없음 — dotnet run --project dotnet/Etherion.Tools -c Release -- selfcheck");
            var f = SelfCheck.FromJson(File.ReadAllText(FilePath));
            Assert.Equal(10, f.cases.Count);
            Assert.True(f.numbers.Count >= 20);
            var r = SelfCheck.Run(TestData.Load(), f, null);
            Assert.True(r.Ok, r.Line + " — Core · 데이터가 바뀌었으면 selfcheck 명령으로 다시 만든다");
        }

        [Fact]
        public void Make_IsDeterministic()
        {
            var a = SelfCheck.ToJson(SelfCheck.Make(TestData.Load()));
            var b = SelfCheck.ToJson(SelfCheck.Make(TestData.Load()));
            Assert.Equal(a, b);
        }
    }
}
