using System;
using System.Collections.Generic;
using System.IO;
using Etherion.Parity;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    // Core 소스(unity/Packages/com.etherion.core/Runtime/**)를 글로 읽어 보는 시험
    public class EngineSourceTests
    {
        static string RuntimeDir { get { return Path.Combine(RepoPaths.Root, "unity", "Packages", "com.etherion.core", "Runtime"); } }

        // Task 12 끝: 옮기지 않은 갈래의 자리(Todo · TodoOp · NotImplementedException)가 Runtime 어디에도 없다 — 임시 본체 파일도 없다
        [Fact]
        public void Engine_NoTodoLeft()
        {
            Assert.True(Directory.Exists(RuntimeDir), RuntimeDir);
            var bad = new List<string>();
            foreach (var f in Directory.GetFiles(RuntimeDir, "*.cs", SearchOption.AllDirectories))
            {
                var lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                {
                    var s = lines[i];
                    if (s.Contains("Todo(") || s.Contains("TodoOp(") || s.Contains("NotImplementedException"))
                        bad.Add(Path.GetRelativePath(RuntimeDir, f) + ":" + (i + 1) + ": " + s.Trim());
                }
            }
            Assert.True(bad.Count == 0, bad.Count + " line(s) left:\n" + string.Join("\n", bad));
            Assert.False(File.Exists(Path.Combine(RuntimeDir, "Engine", "Engine.Stubs.cs")), "Engine.Stubs.cs still exists");
        }
    }
}
