using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Parity;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Core.Tests.Legacy
{
    // 옛 규칙 시험(tools/*/test.js)의 검사 수 = 옮긴 C# 시험의 검사 수. 둘 다 "호출 자리"를 정적으로 센다(R42):
    //   JS  — tools/oracle/count_asserts.js 가 \bok\( 를 센 것(tools/oracle/legacy_counts.json)
    //   C#  — Legacy/<폴더>Tests.cs 소스에서 Ok( + Skip( 호출 자리(LegacyKit 자신은 빼고, 맨 이름만 — `using static LegacyKit`)
    // 미룬 파일(deferred)은 C# 클래스가 없다는 것도 확인한다.
    public class LegacyCountsTests
    {
        static readonly Regex CallRe = new Regex(@"(?<![\w.])(?:Ok|Skip)\(");

        static string LegacyDir { get { return Path.Combine(RepoPaths.Root, "dotnet", "Etherion.Core.Tests", "Legacy"); } }

        static JObject Counts { get { return JObject.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "oracle", "legacy_counts.json"))); } }

        static string ClassFile(string dir) { return Path.Combine(LegacyDir, char.ToUpperInvariant(dir[0]) + dir.Substring(1) + "Tests.cs"); }

        // 주석 · 글 조각($"…" · @"…" 포함) 안의 Ok( · Skip(은 세지 않는다 — Basics.SourceRulesTests.StripFile(Core 소스 검사와 같은 읽기)을 나눠 쓴다
        static int CountCalls(string src) { return CallRe.Matches(Basics.SourceRulesTests.StripFile(src).code).Count; }

        [Fact]
        public void Legacy_CountSkipsCommentsAndStrings()
        {
            // 견본의 ' 는 " 로 바꿔 읽는다(따옴표 이스케이프를 피함)
            Func<string, int> n = sample => CountCalls(sample.Replace('\'', '"'));
            Assert.Equal(2, n("Ok(a, 'm'); Skip('m', 'r');"));
            Assert.Equal(1, n("// Ok(x, 'm');" + Environment.NewLine + "Ok(a, 'm');"));
            Assert.Equal(1, n("/* Skip(x) */ Ok(a, 'm');"));
            Assert.Equal(1, n("var s = 'Ok('; Ok(a, 'm');"));
            Assert.Equal(1, n("var s = $'Ok( {1}'; var t = @'Skip('; Ok(a, 'm');"));
            Assert.Equal(1, n("var s = $@'Ok(' + @$'Skip('; Ok(a, 'm');"));
        }

        [Fact]
        public void Legacy_AssertCountsMatch()
        {
            var bad = new List<string>();
            foreach (var kv in (JObject)Counts["counts"])
            {
                var f = ClassFile(kv.Key);
                if (!File.Exists(f)) continue;   // 클래스가 있는지는 Legacy_EveryInScopeFileHasClass가 본다
                var src = File.ReadAllText(f);
                var n = CountCalls(src);
                if (n != (int)kv.Value) bad.Add(kv.Key + ": JS " + (int)kv.Value + " · C# " + n);
                if (src.Contains("LegacyKit.Ok(") || src.Contains("LegacyKit.Skip(")) bad.Add(kv.Key + ": LegacyKit.Ok/Skip는 `using static`으로 맨 이름만 쓴다(세는 규칙)");
            }
            Assert.True(bad.Count == 0, string.Join("\n", bad));
        }

        [Fact]
        public void Legacy_EveryInScopeFileHasClass()
        {
            var missing = ((JObject)Counts["counts"]).Properties().Select(p => p.Name).Where(d => !File.Exists(ClassFile(d))).ToList();
            Assert.True(missing.Count == 0, "C# 시험 클래스가 없는 파일: " + string.Join(" ", missing));
        }

        [Fact]
        public void Legacy_DeferredFilesHaveNoClass()
        {
            foreach (var p in ((JObject)Counts["deferred"]).Properties())
            {
                Assert.True(File.Exists(Path.Combine(RepoPaths.Root, "tools", p.Name, "test.js")), p.Name + ": 미룬 파일의 JS가 없다");
                Assert.False(File.Exists(ClassFile(p.Name)), p.Name + ": 미룬 파일인데 C# 클래스가 있다");
                Assert.False(string.IsNullOrEmpty((string)p.Value["reason"]), p.Name + ": 까닭이 없다");
            }
        }
    }
}
