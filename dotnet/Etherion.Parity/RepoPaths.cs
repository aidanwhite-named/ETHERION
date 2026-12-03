using System;
using System.IO;

namespace Etherion.Parity
{
    // 저장소 안의 자리 — 시험(bin/…)과 도구(dotnet run)가 모두 실행 파일 폴더에서 위로 찾는다
    public static class RepoPaths
    {
        static string _root;

        // Core가 읽는 카드 데이터(GameData.Load)
        public static string DataDir { get { return Path.Combine(Root, "unity", "Packages", "com.etherion.core", "Data"); } }

        // 짠 전투 · 짠 판(tools/oracle/crafted.js가 기록, 커밋) — ETHERION_GOLDEN과 상관없이 늘 이 폴더
        public static string CraftedDir { get { return Path.Combine(Root, "tools", "oracle", "golden", "crafted"); } }

        // tools/oracle 가 들어 있는 가장 가까운 윗 폴더
        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                var d = new DirectoryInfo(AppContext.BaseDirectory);
                while (d != null)
                {
                    if (Directory.Exists(Path.Combine(d.FullName, "tools", "oracle"))) return _root = d.FullName;
                    d = d.Parent;
                }
                throw new DirectoryNotFoundException("tools/oracle 가 있는 저장소 뿌리를 찾지 못함: " + AppContext.BaseDirectory);
            }
        }
    }
}
