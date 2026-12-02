using System;
using System.IO;

namespace Etherion.Core.Tests.Basics
{
    public static class RepoPaths
    {
        static string _root;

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
