using System;

namespace Etherion.Server.Config
{
    // process.argv.indexOf("--x") 처럼 — 깃발 다음 글이 값
    public sealed class Cli
    {
        readonly string[] _a;
        public Cli(string[] args) { _a = args ?? new string[0]; }
        public string[] Args { get { return _a; } }
        public int IndexOf(string flag) { return Array.IndexOf(_a, flag); }
        public bool Has(string flag) { return IndexOf(flag) >= 0; }
        // 깃발이 없으면 null, 깃발은 있는데 값이 없으면 ""(Node의 undefined 자리)
        public string Value(string flag)
        {
            int i = IndexOf(flag);
            if (i < 0) return null;
            return i + 1 < _a.Length ? _a[i + 1] : "";
        }
    }
}
