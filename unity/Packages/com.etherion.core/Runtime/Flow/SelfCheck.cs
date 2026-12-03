using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json;

namespace Etherion.Core.Flow
{
    // 자체 검사(Unity 3단계 계획 Task 1 · Review Focus 2): .NET이 정한 판 해시 · 숫자 글을 기기(Mono · IL2CPP)에서 다시 내어 같은지 본다.
    //   판 = 둘 다 컴퓨터 · verify · headless · 덱 = STARTER_DECKS. 해시 = Canon.Write(match)의 UTF-8 SHA-256 소문자 16진.
    //   만들기(Make)는 dotnet 도구(`selfcheck` 명령)만, 돌리기(Run)는 dotnet 시험 · Unity 에디터 · 기기가 같은 코드로.
    //   규칙을 바꾸지 않는다 — Headless.Play를 부르기만 한다(parity와 무관).
    public sealed class SelfCheckCase
    {
        public int seed;
        public string p0, p1, ai;
        public int sims;
        public string hash;
        [JsonIgnore] public string Name { get { return p0 + "-" + p1 + " s" + seed + " " + ai + (ai == "hard" ? "(" + sims + ")" : ""); } }
    }

    public sealed class SelfCheckNumber
    {
        public string bits;   // double 비트 16진(BitConverter.DoubleToInt64Bits, 16자리)
        public string want;   // node String(x)
    }

    public sealed class SelfCheckFile
    {
        public List<SelfCheckCase> cases = new List<SelfCheckCase>();
        public List<SelfCheckNumber> numbers = new List<SelfCheckNumber>();
        [JsonIgnore] public int Total { get { return cases.Count + numbers.Count; } }
    }

    public sealed class SelfCheckResult
    {
        public int pass, total;
        public List<string> failures = new List<string>();
        [JsonIgnore] public bool Ok { get { return pass == total && failures.Count == 0; } }
        [JsonIgnore] public string Line { get { return (Ok ? "PASS " : "FAIL ") + pass + "/" + total + (failures.Count > 0 ? " — " + string.Join(" · ", failures) : ""); } }
    }

    public static class SelfCheck
    {
        // node v22 String(x) — dotnet CanonTests.NumberToString_MatchesNode와 같은 경우(동점 · 지수 경계 · −0 · 아주 작은/큰 수)
        static readonly (double x, string js)[] Numbers =
        {
            (0.1, "0.1"), (0.1 + 0.2, "0.30000000000000004"), (1.0 / 3, "0.3333333333333333"), (5e-7, "5e-7"), (1e-6, "0.000001"),
            (123456789012345680000.0, "123456789012345680000"), (1e21, "1e+21"), (9007199254740992.0, "9007199254740992"), (-1.5, "-1.5"),
            (0.000001234, "0.000001234"), (100.0, "100"), (1e20, "100000000000000000000"), (5e-324, "5e-324"),
            (1.7976931348623157e308, "1.7976931348623157e+308"), (1.5e-323, "1.5e-323"), (1e-7, "1e-7"), (1.23e-18, "1.23e-18"),
            (1.5e300, "1.5e+300"), (2.2250738585072014e-308, "2.2250738585072014e-308"), (4.35, "4.35"),
            (0.011704753153026104, "0.011704753153026104"), (0.0, "0"), (-0.0, "0"),
            (double.NaN, "NaN"), (double.PositiveInfinity, "Infinity"), (double.NegativeInfinity, "-Infinity"),
        };

        // 깃발 9개를 manifest 차례로 k 대 k+1(마지막은 첫째와) · 시드 1..9 · normal + hard(sims 2) 한 판(시드 10, 첫째 대 둘째)
        public static SelfCheckFile Make(GameData D)
        {
            var f = new SelfCheckFile();
            var g = D.Manifest.groups;
            for (int k = 0; k < g.Count; k++) f.cases.Add(new SelfCheckCase { seed = k + 1, p0 = g[k], p1 = g[(k + 1) % g.Count], ai = "normal", sims = 0 });
            f.cases.Add(new SelfCheckCase { seed = 10, p0 = g[0], p1 = g[1 % g.Count], ai = "hard", sims = 2 });
            foreach (var c in f.cases) c.hash = MatchHash(D, c);
            foreach (var n in Numbers)
                f.numbers.Add(new SelfCheckNumber { bits = BitConverter.DoubleToInt64Bits(n.x).ToString("x16", CultureInfo.InvariantCulture), want = n.js });
            return f;
        }

        public static string MatchHash(GameData D, SelfCheckCase c)
        {
            var cfg = new MatchCfg
            {
                mode = "ai", speed = 0, headless = true, seed = c.seed, verify = true,
                p0 = Side(D, "A", c.p0, c.ai), p1 = Side(D, "B", c.p1, c.ai),
            };
            var m = Headless.Play(D, cfg, Ai(c), Ai(c));
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(new UTF8Encoding(false).GetBytes(Canon.Write(m)));
                var sb = new StringBuilder(h.Length * 2);
                foreach (var b in h) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        static IMoveSource Ai(SelfCheckCase c) { return c.ai == "hard" ? (IMoveSource)new AiHard(c.sims) : new AiNormal(); }

        static SideCfg Side(GameData D, string name, string group, string level)
        {
            if (!D.STARTER_DECKS.ContainsKey(group)) throw new ArgumentException("selfcheck: 모르는 깃발 " + group);
            return new SideCfg { name = name, group = group, cards = JsonCopy.IntMap(D.STARTER_DECKS[group]), isAI = true, ai = JsNullable<string>.Of(level) };
        }

        // progress(지금까지 끝난 경우 수) — 판 하나 · 숫자 하나마다
        public static SelfCheckResult Run(GameData D, SelfCheckFile f, Action<int> progress)
        {
            var r = new SelfCheckResult { total = f.Total };
            int done = 0;
            foreach (var c in f.cases)
            {
                string got;
                try { got = MatchHash(D, c); }
                catch (Exception e) { got = "threw " + e.GetType().Name + ": " + e.Message; }
                if (got == c.hash) r.pass++; else r.failures.Add(c.Name + " (" + Short(got) + " ≠ " + Short(c.hash) + ")");
                progress?.Invoke(++done);
            }
            foreach (var n in f.numbers)
            {
                var x = BitConverter.Int64BitsToDouble(long.Parse(n.bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                string got;
                try { got = JsMath.NumberToString(x); }
                catch (Exception e) { got = "threw " + e.Message; }
                if (got == n.want) r.pass++; else r.failures.Add("number " + n.bits + " (" + got + " ≠ " + n.want + ")");
                progress?.Invoke(++done);
            }
            return r;
        }

        static string Short(string s) { return s != null && s.Length > 12 ? s.Substring(0, 12) : s; }

        public static string ToJson(SelfCheckFile f) { return JsonConvert.SerializeObject(f, Formatting.Indented) + "\n"; }
        public static SelfCheckFile FromJson(string json) { return JsonConvert.DeserializeObject<SelfCheckFile>(json); }
    }
}
