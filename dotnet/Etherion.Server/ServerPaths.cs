using System;
using System.IO;

namespace Etherion.Server
{
    // 기본 경로: 저장소 안에서 돌면 Node와 같은 자리(server/config.json · server/data/db.json · 저장소 뿌리의 웹 파일),
    // 배포본(저장소 밖)이면 지금 폴더의 config.json · data/db.json. 게임 데이터는 출력 폴더의 Data/가 먼저.
    public static class ServerPaths
    {
        // server/server.js 가 있는 가장 가까운 윗 폴더 (없으면 null)
        public static string RepoRoot()
        {
            foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                var d = new DirectoryInfo(start);
                while (d != null)
                {
                    if (File.Exists(Path.Combine(d.FullName, "server", "server.js"))) return d.FullName;
                    d = d.Parent;
                }
            }
            return null;
        }

        public static string DefaultConfig(string root) { return root != null ? Path.Combine(root, "server", "config.json") : Path.Combine(Directory.GetCurrentDirectory(), "config.json"); }
        public static string DefaultDataFile(string root) { return root != null ? Path.Combine(root, "server", "data", "db.json") : Path.Combine(Directory.GetCurrentDirectory(), "data", "db.json"); }
        public static string DefaultWeb(string root) { return root ?? Directory.GetCurrentDirectory(); }

        public static string DefaultGameData(string root)
        {
            var outDir = Path.Combine(AppContext.BaseDirectory, "Data");
            if (File.Exists(Path.Combine(outDir, "manifest.json"))) return outDir;
            if (root != null) return Path.Combine(root, "unity", "Packages", "com.etherion.core", "Data");
            return outDir;
        }
    }
}
