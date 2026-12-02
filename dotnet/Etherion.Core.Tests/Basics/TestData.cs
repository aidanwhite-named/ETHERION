using System;
using System.IO;
using Etherion.Core.Data;

namespace Etherion.Core.Tests.Basics
{
    public static class TestData
    {
        public static string DataDir { get { return Path.Combine(RepoPaths.Root, "unity", "Packages", "com.etherion.core", "Data"); } }

        static GameData _shared;

        // 읽기 전용으로만 쓴다(정의는 고치지 않는다) — 시험끼리 나눠 쓴다
        public static GameData Load()
        {
            return _shared ?? (_shared = GameData.Load(DataDir));
        }

        public static string Read(string rel) { return File.ReadAllText(Path.Combine(DataDir, rel)); }

        // rel 파일만 고쳐 읽게 하는 readFile
        public static Func<string, string> Override(string rel, Func<string, string> edit)
        {
            return p => p == rel ? edit(Read(p)) : Read(p);
        }
    }
}
