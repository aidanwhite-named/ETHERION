using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.ParityKit
{
    // 도구(dotnet/Etherion.Tools)를 프로그램 그대로(Program.Run) 부른다 — 시험이 도구에 기대고, 도구는 시험 어셈블리에 기대지 않는다(R40)
    public class ToolsTests
    {
        readonly ITestOutputHelper _out;
        public ToolsTests(ITestOutputHelper o) { _out = o; }

        static (int code, string[] lines) Run(params string[] args)
        {
            var w = new StringWriter();
            int code = Etherion.Tools.Program.Run(args, w);
            return (code, w.ToString().Replace("\r", "").TrimEnd('\n').Split('\n'));
        }

        // sim 2 B1 B2: 승수의 합이 판 수(2). 같은 인자면 같은 결과(시드 = 1 + k) — 갈래 수와 상관없이
        [Fact]
        public void Sim_TwoGames_WinsSumToTwo()
        {
            var (code, lines) = Run("sim", "2", "B1", "B2", "--jobs", "1");
            foreach (var l in lines) _out.WriteLine(l);
            Assert.Equal(0, code);
            var m = Regex.Match(lines.Last(), @"^wins A (\d+) · B (\d+) · draw (\d+) · games 2 ");
            Assert.True(m.Success, lines.Last());
            Assert.Equal(2, int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) + int.Parse(m.Groups[3].Value));
            var (code2, again) = Run("sim", "2", "B1", "B2", "--jobs", "2");
            Assert.Equal(0, code2);
            Assert.Equal(Regex.Replace(lines.Last(), @" · [\d.]+ s$", ""), Regex.Replace(again.Last(), @" · [\d.]+ s$", ""));
        }

        [Fact]
        public void Sim_BadArgs_Usage()
        {
            Assert.Equal(2, Run("sim", "2", "B1").code);
            Assert.Equal(2, Run("sim", "0", "B1", "B2").code);
            Assert.Equal(2, Run("sim", "2", "B1", "ZZ").code);
            Assert.Equal(2, Run("sim", "2", "B1", "B2", "easy").code);
            Assert.Equal(2, Run("bogus").code);
        }

        // 덱 JSON의 장수: int를 넘는 수 · 0 이하는 쓰는 법(종료 코드 2) — 던지지 않는다
        [Fact]
        public void Sim_DeckJson_BadCount_Usage()
        {
            var dir = Path.Combine(Path.GetTempPath(), "etherion-sim-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var oldCulture = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                // 마이너스가 U+2212인 문화권에서도 메시지의 수가 JSON 글자 그대로여야 한다
                var minus = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
                minus.NumberFormat.NegativeSign = "−";
                System.Globalization.CultureInfo.CurrentCulture = minus;
                foreach (var (name, n) in new[] { ("huge", "99999999999"), ("bigint", "123456789012345678901234567890"), ("zero", "0"), ("neg", "-3") })
                {
                    var f = Path.Combine(dir, name + ".json");
                    File.WriteAllText(f, "[[\"B1-01\", " + n + "]]");
                    var (code, lines) = Run("sim", "1", f, "B2");
                    Assert.True(code == 2, name + ": exit " + code + "\n" + string.Join("\n", lines));
                    Assert.Contains(lines, l => l.Contains("장수 " + n));
                }
                var ok = Path.Combine(dir, "ok.json");
                File.WriteAllText(ok, "[[\"B1-01\", 4]]");
                Assert.Equal(0, Run("sim", "1", ok, "B2", "--jobs", "1").code);
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = oldCulture; Directory.Delete(dir, true); }
        }

        // parity를 smoke에: 문턱 없이(--no-threshold)는 PARITY OK(0). 문턱을 두면 판 20 < 10,000 · 덮개 미달로 PARITY FAILED(1) — 실패한 판 때문은 아니다
        [Fact]
        public void Parity_Smoke_OkWithoutThreshold_FailsThreshold()
        {
            var (code, lines) = Run("parity", "--golden", "tools/oracle/golden/smoke", "--no-threshold", "--jobs", "4");
            foreach (var l in lines) _out.WriteLine(l);
            Assert.Equal("PARITY OK (meta 3628줄)", lines.Last());   // 서버 계획 Task 12: 메타 규칙(smoke meta.jsonl.gz)까지
            Assert.Equal(0, code);
            Assert.Contains(lines, l => Regex.IsMatch(l, @"^meta\s+lines\s+3628 · compared\s+3311 · same\s+3311 · failed\s+0 · skipped\s+0 "));
            var rows = lines.Where(l => Regex.IsMatch(l, @"^\S+\s+total ")).ToList();
            Assert.Equal(new[] { "fights", "fights:crafted", "matches:botbot", "matches:botnormal", "matches:normal", "matches:hard", "matches:crafted", "aideck", "online" },
                rows.Select(l => l.Split(' ')[0]).ToArray());
            Assert.All(rows, l => Assert.Matches(@"failed\s+0 ", l));
            Assert.Contains(rows, l => l.StartsWith("matches:crafted") && Regex.IsMatch(l, @"total\s+15 · passed\s+15 "));

            var (code2, lines2) = Run("parity", "--golden", "tools/oracle/golden/smoke", "--jobs", "4");
            Assert.Equal(1, code2);
            Assert.StartsWith("PARITY FAILED: matches 20 < 10000 · coverage ", lines2.Last());
        }

        // Par.Ordered: 몇 갈래로 돌든 sink는 원래 차례로
        [Fact]
        public void Par_Ordered_KeepsOrder()
        {
            var got = new List<int>();
            Par.Ordered(Enumerable.Range(0, 500), 8, i => { if (i % 7 == 0) System.Threading.Thread.Sleep(1); return i * 3; }, got.Add);
            Assert.Equal(Enumerable.Range(0, 500).Select(i => i * 3), got);
        }
    }
}
