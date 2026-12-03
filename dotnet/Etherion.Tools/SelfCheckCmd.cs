using System.IO;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Parity;

namespace Etherion.Tools
{
    // selfcheck [--out <파일>] — Unity 자체 검사 파일(selfcheck.json)을 .NET 해시로 쓴다(계획 3단계 Task 1)
    public static class SelfCheckCmd
    {
        public static string DefaultPath { get { return Path.Combine(RepoPaths.Root, "unity", "Assets", "Etherion", "Resources", "selfcheck.json"); } }

        public static int Run(string[] a, TextWriter o)
        {
            string outPath = DefaultPath;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == "--out") { if (i + 1 >= a.Length) throw new Program.UsageException("--out 뒤에 파일이 없다"); outPath = a[++i]; }
                else throw new Program.UsageException("selfcheck: 모르는 인자 " + a[i]);
            }
            var D = GameData.Load(RepoPaths.DataDir);
            var f = SelfCheck.Make(D);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllText(outPath, SelfCheck.ToJson(f), new System.Text.UTF8Encoding(false));
            o.WriteLine("selfcheck: " + f.cases.Count + " 판 · " + f.numbers.Count + " 숫자 → " + outPath);
            foreach (var c in f.cases) o.WriteLine("  " + c.Name + "  " + c.hash);
            return 0;
        }
    }
}
