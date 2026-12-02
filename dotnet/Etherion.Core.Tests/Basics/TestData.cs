using System;
using System.IO;
using Etherion.Core.Data;

namespace Etherion.Core.Tests.Basics
{
    public static class TestData
    {
        public static string DataDir { get { return Path.Combine(RepoPaths.Root, "unity", "Packages", "com.etherion.core", "Data"); } }

        // 시험 클래스들이 나란히 돌므로 한 번만 읽게 잠근다(?? 대입은 둘이 함께 읽어 다른 인스턴스를 낼 수 있었다 — StateTests.ReadMatchState_RebuildsReg가 가끔 깨짐)
        static readonly Lazy<GameData> _shared = new Lazy<GameData>(() => GameData.Load(DataDir));

        // 읽기 전용으로만 쓴다(정의는 고치지 않는다) — 시험끼리 나눠 쓴다
        public static GameData Load()
        {
            return _shared.Value;
        }

        public static string Read(string rel) { return File.ReadAllText(Path.Combine(DataDir, rel)); }

        // rel 파일만 고쳐 읽게 하는 readFile
        public static Func<string, string> Override(string rel, Func<string, string> edit)
        {
            return p => p == rel ? edit(Read(p)) : Read(p);
        }
    }
}
