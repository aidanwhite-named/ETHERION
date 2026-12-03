using System;
using System.Globalization;
using System.IO;
using System.Text;
using Etherion.Core.Js;

namespace Etherion.Server.Core
{
    // server.js 504–505 log(): console.log(`[hh:mm:ss]`, ...a) — 옛 시험이 서버 출력을 읽으므로 줄 모양을 같게.
    //   console.log처럼 인자 사이에 빈칸 하나(빈 글도 자리를 차지한다), 숫자는 JS 글, null은 "null".
    public sealed class ServerLog
    {
        readonly IClock _clock;
        readonly TextWriter _out, _err;
        readonly object _lock = new object();

        public ServerLog(IClock clock, TextWriter output, TextWriter error)
        {
            _clock = clock; _out = output ?? Console.Out; _err = error ?? Console.Error;
        }

        public TextWriter Out { get { return _out; } }
        public TextWriter Err { get { return _err; } }

        public string Stamp()
        {
            var d = _clock.Local();
            return "[" + d.Hour.ToString("00", CultureInfo.InvariantCulture) + ":" + d.Minute.ToString("00", CultureInfo.InvariantCulture) + ":" + d.Second.ToString("00", CultureInfo.InvariantCulture) + "]";
        }

        public static string Format(params object[] a)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < a.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(Text(a[i]));
            }
            return sb.ToString();
        }

        public static string Text(object x)
        {
            switch (x)
            {
                case null: return "null";
                case string s: return s;
                case bool b: return b ? "true" : "false";
                case double d: return JsMath.NumberToString(d);
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case long l: return JsMath.NumberToString(l);
                default: return Convert.ToString(x, CultureInfo.InvariantCulture);
            }
        }

        // log(...a)
        public void Log(params object[] a) { Line(Stamp() + " " + Format(a)); }

        // console.log(…) — 머리 글처럼 시각 없이
        public void Line(string s) { lock (_lock) { _out.WriteLine(s); _out.Flush(); } }

        // console.error(…)
        public void Error(string s) { lock (_lock) { _err.WriteLine(s); _err.Flush(); } }
        public void Error(Exception e) { Error(e.ToString()); }
    }
}
