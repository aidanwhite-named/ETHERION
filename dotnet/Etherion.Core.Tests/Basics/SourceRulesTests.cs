using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Parity;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    // Core 소스(unity/Packages/com.etherion.core/Runtime/**)의 금지 규칙을 글로 읽어 본다(Task 17).
    //   주석 · 글 조각은 빼고 코드만 본다. 꼭 필요한 줄은 그 줄 끝 // 주석에 "// js-ok <이유>"를 단다(이유가 없으면 받지 않는다).
    public class SourceRulesTests
    {
        static string RuntimeDir { get { return Path.Combine(RepoPaths.Root, "unity", "Packages", "com.etherion.core", "Runtime"); } }

        // 줄 끝 // 주석(/// 아님)의 "js-ok"(js-okay 같은 꼴은 받지 않음) 뒤에 이유(빈칸 뒤 글자)가 있어야 한다 — 글 조각 · /* */ 안의 js-ok는 줄 끝 주석이 아니라 받지 않는다
        static readonly Regex JsOkRe = new Regex(@"(?<!/)//\s*js-ok\b(?!-):?\s+\S");

        // code: 주석 · 글 · 글자 조각을 빈칸으로 바꾼 줄(따옴표는 남김, 보간 글의 {구멍}은 코드 그대로). comment: 그 줄 끝의 // 주석(없으면 null)
        sealed class SrcLine { public string file; public int no; public string raw, code, comment; }

        static bool JsOk(SrcLine l) { return l.comment != null && JsOkRe.IsMatch(l.comment); }

        static List<SrcLine> Lines(string text, string rel)
        {
            var (code, comments) = StripFile(text);
            var raw = text.Replace("\r", "").Split('\n');
            var cl = code.Replace("\r", "").Split('\n');
            var r = new List<SrcLine>();
            for (int i = 0; i < raw.Length; i++)
            {
                comments.TryGetValue(i + 1, out var c);
                r.Add(new SrcLine { file = rel, no = i + 1, raw = raw[i], code = cl[i], comment = c });
            }
            return r;
        }

        static List<(string rel, string text)> RuntimeFiles()
        {
            Assert.True(Directory.Exists(RuntimeDir), RuntimeDir);
            return Directory.GetFiles(RuntimeDir, "*.cs", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal)
                .Select(f => (Path.GetRelativePath(RuntimeDir, f).Replace('\\', '/'), File.ReadAllText(f))).ToList();
        }

        static List<SrcLine> RuntimeLines()
        {
            var r = new List<SrcLine>();
            foreach (var (rel, text) in RuntimeFiles()) r.AddRange(Lines(text, rel));
            return r;
        }

        static List<SrcLine> Sample(params string[] src) { return Lines(string.Join("\n", src), "sample"); }

        // ---------- 파일 글 → 코드만 ----------
        // 파일 전체를 한 번에 읽는다 — 줄을 넘는 /* */ · @"…" · 보간 구멍을 따라가므로 여러 줄 글 뒤의 코드도 코드로 본다.
        //   글: "…" · @"…" · $"…" · $@"…" · @$"…" · '…'. 보간 글의 {구멍}은 코드(같은 규칙으로 다시 읽음 — 구멍 안의 글 · 보간도), {{ · }}는 글,
        //   구멍의 괄호 깊이 0인 : 뒤(형식 지정)는 글. Core는 C# 9(LangVersion 9.0)라 원시 글("""…""")은 없다.
        internal static (string code, Dictionary<int, string> comments) StripFile(string s)
        {
            var o = s.ToCharArray();
            var at = new Dictionary<int, string>();   // 주석 시작 자리 → 주석 글
            int i = 0;
            Code(s, o, ref i, false, at);
            var comments = new Dictionary<int, string>();
            int line = 1, upto = 0;
            foreach (var kv in at.OrderBy(x => x.Key))                        // 줄 번호는 앞에서부터 한 번만 센다
            {
                for (; upto < kv.Key; upto++) if (s[upto] == '\n') line++;
                comments[line] = kv.Value;
            }
            return (new string(o), comments);
        }

        static void Blank(char[] o, int k) { if (k < o.Length && o[k] != '\n' && o[k] != '\r') o[k] = ' '; }

        // 코드를 읽는다. hole이면 보간 구멍 — 깊이 0의 } 자리에서 멈춘다(i는 그 }), 깊이 0의 : 부터 } 앞까지는 형식 지정이라 글
        static void Code(string s, char[] o, ref int i, bool hole, Dictionary<int, string> comments)
        {
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i], n = i + 1 < s.Length ? s[i + 1] : '\0', n2 = i + 2 < s.Length ? s[i + 2] : '\0';
                if (c == '/' && n == '/')
                {
                    int e = s.IndexOf('\n', i); if (e < 0) e = s.Length;
                    comments[i] = s.Substring(i, e - i).TrimEnd('\r');
                    for (int k = i; k < e; k++) Blank(o, k);
                    i = e; continue;
                }
                if (c == '/' && n == '*')
                {
                    int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal); e = e < 0 ? s.Length : e + 2;
                    for (int k = i; k < e; k++) Blank(o, k);
                    i = e; continue;
                }
                if (c == '\'') { CharLit(s, o, ref i); continue; }
                if (c == '"') { Str(s, o, ref i, false, false, comments); continue; }
                if (c == '@' && n == '"') { i++; Str(s, o, ref i, true, false, comments); continue; }
                if (c == '$' && n == '"') { i++; Str(s, o, ref i, false, true, comments); continue; }
                if ((c == '$' && n == '@' || c == '@' && n == '$') && n2 == '"') { i += 2; Str(s, o, ref i, true, true, comments); continue; }
                if (hole)
                {
                    if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']') depth--;
                    else if (c == '}') { if (depth == 0) return; depth--; }
                    else if (c == ':' && depth == 0)
                    {
                        while (i < s.Length && s[i] != '}') { Blank(o, i); i++; }
                        return;
                    }
                }
                i++;
            }
        }

        // i는 여는 " — 끝나면 닫는 " 다음. 따옴표는 남기고 안은 빈칸(보간 구멍은 Code로)
        static void Str(string s, char[] o, ref int i, bool verbatim, bool interp, Dictionary<int, string> comments)
        {
            i++;
            while (i < s.Length)
            {
                char c = s[i], n = i + 1 < s.Length ? s[i + 1] : '\0';
                if (!verbatim && c == '\\') { Blank(o, i); Blank(o, i + 1); i += 2; continue; }
                if (!verbatim && c == '\n') return;   // 보통 글은 줄을 넘지 않는다
                if (c == '"')
                {
                    if (verbatim && n == '"') { Blank(o, i); Blank(o, i + 1); i += 2; continue; }
                    i++; return;
                }
                if (interp && (c == '{' && n == '{' || c == '}' && n == '}')) { Blank(o, i); Blank(o, i + 1); i += 2; continue; }
                if (interp && c == '{')
                {
                    i++;
                    Code(s, o, ref i, true, comments);
                    if (i < s.Length) i++;            // 구멍을 닫는 }
                    continue;
                }
                Blank(o, i); i++;
            }
        }

        static void CharLit(string s, char[] o, ref int i)
        {
            i++;
            while (i < s.Length && s[i] != '\'' && s[i] != '\n')
            {
                if (s[i] == '\\') { Blank(o, i); i++; }
                if (i < s.Length) { Blank(o, i); i++; }
            }
            if (i < s.Length && s[i] == '\'') i++;
        }

        // ---------- Core_HasNoForbiddenCalls ----------

        // 금지 꼴(코드에서만): JS 셈과 다르게 자르거나 · 반올림하거나 · 불안정하게 정렬하거나 · Unity · 리플렉션에 기댄다
        static readonly (Regex re, string why)[] Forbidden =
        {
            (new Regex(@"\(int\)"), "(int) 캐스트 — JsMath.ToInt32 · JsV.Int"),
            (new Regex(@"\bMath\.Round\("), "Math.Round — JsMath.Round(JS Math.round는 .5를 위로)"),
            (new Regex(@"\.(Sort|OrderBy|OrderByDescending|ThenBy|ThenByDescending)\("), "정렬 — JsSort.Stable만"),
            (new Regex(@"\bConvert\.ToInt(16|32|64)\("), "Convert.ToInt — 은행가 반올림, JsMath를 쓴다"),
            (new Regex(@"\bUnityEngine\b"), "UnityEngine — Core는 Unity 없이 돈다"),
            (new Regex(@"\bSystem\.Reflection\b"), "리플렉션 — Core 금지"),
            (new Regex(@"\bnew\s+Random\s*\("), "new Random( — 난수는 판의 Rng(mulberry32 · HMAC)만(R47)"),
            (new Regex(@"\bDateTime\.(Now|UtcNow)\b"), "DateTime.Now · UtcNow — 규칙은 시계에 기대지 않는다(R47)"),
            (new Regex(@"\bEnvironment\.TickCount"), "Environment.TickCount — 규칙은 시계에 기대지 않는다(R47)"),
            (new Regex(@"\bGuid\.NewGuid\b"), "Guid.NewGuid — 규칙은 무작위 값에 기대지 않는다(R47)"),
            (new Regex(@"\bStopwatch\b"), "Stopwatch — 규칙은 시계에 기대지 않는다(R47)"),
        };

        const int DeclLines = 60;   // static 선언을 따라 읽는 줄 수(Allman — { get; set; } · = … 이 다음 줄에)

        static readonly HashSet<string> Modifiers = new HashSet<string>(StringComparer.Ordinal)
            { "static", "public", "private", "internal", "protected", "new", "unsafe", "volatile", "readonly", "extern", "ref" };

        // ( 가 튜플 형식을 여는가: 바로 앞 낱말이 한정자(static · public …)이거나 바로 앞이 < · , (형식 인자 안) — 아니면 메서드 · 호출의 (
        static bool TupleType(string d, int p)
        {
            int k = p - 1;
            while (k >= 0 && char.IsWhiteSpace(d[k])) k--;
            if (k < 0) return false;
            if (d[k] == '<' || d[k] == ',') return true;
            int e = k;
            while (k >= 0 && (char.IsLetterOrDigit(d[k]) || d[k] == '_')) k--;
            return e > k && Modifiers.Contains(d.Substring(k + 1, e - k));
        }

        static int Close(string d, int p, char open, char close)
        {
            int depth = 0;
            for (int k = p; k < d.Length; k++)
            {
                if (d[k] == open) depth++;
                else if (d[k] == close && --depth == 0) return k;
            }
            return -1;
        }

        // static 가변 전역: static이면서 readonly · const가 아닌 필드(튜플 형식 포함), set이 있는 static 속성, static event.
        //   선언은 static이 있는 줄부터 같은 파일의 다음 줄들까지 이어 읽는다(Allman). 찾은 것은 static이 있는 줄에 단다
        static string StaticMutable(IReadOnlyList<SrcLine> L, int at)
        {
            var m = Regex.Match(L[at].code, @"\bstatic\b");
            if (!m.Success) return null;
            var sb = new StringBuilder(L[at].code);
            for (int k = at + 1; k < L.Count && k <= at + DeclLines && L[k].file == L[at].file; k++) sb.Append('\n').Append(L[k].code);
            var d = sb.ToString();
            int hs = d.LastIndexOfAny(new[] { ';', '{', '}' }, m.Index) + 1;   // 이 선언의 머리(앞 선언 · 블록 뒤부터)
            int pos = m.Index, stop;
            while (true)
            {
                stop = d.IndexOfAny(new[] { '=', ';', '(', '{' }, pos);
                if (stop < 0) return "static 선언의 끝을 " + DeclLines + "줄 안에서 찾지 못함 — 검사기가 읽지 못한 꼴";
                if (d[stop] != '(' || !TupleType(d, stop)) break;
                int close = Close(d, stop, '(', ')');
                if (close < 0) return "static 선언의 튜플 형식이 닫히지 않음 — 검사기가 읽지 못한 꼴";
                pos = close + 1;                                               // static (int, int) X … — 튜플 형식을 건너 다음을 본다
            }
            var head = d.Substring(hs, stop - hs);
            if (Regex.IsMatch(head, @"\bevent\b")) return "static event — 구독자 목록이 가변 전역 상태";
            if (Regex.IsMatch(head, @"\b(readonly|const|class|struct|interface|enum|delegate|operator|extern|using)\b")) return null;
            char t = d[stop];
            if (t == '(') return null;                                       // 메서드 · 로컬 함수 · 정적 생성자
            if (t == '{')                                                    // 속성: set이 있으면 가변
            {
                int end = Close(d, stop, '{', '}');
                if (end < 0) return "static 속성의 끝을 " + DeclLines + "줄 안에서 찾지 못함 — 검사기가 읽지 못한 꼴";
                return Regex.IsMatch(d.Substring(stop, end - stop + 1), @"\bset\b") ? "static 속성에 set — 가변 전역 상태" : null;
            }
            if (t == '=' && stop + 1 < d.Length && d[stop + 1] == '>') return null;   // static X P => …(읽기 전용 속성)
            return "static 가변 필드 — readonly/const로(전역 가변 상태 금지)";
        }

        static List<string> ForbiddenIn(IReadOnlyList<SrcLine> lines)
        {
            var bad = new List<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (JsOk(l)) continue;
                foreach (var (re, why) in Forbidden)
                    if (re.IsMatch(l.code)) bad.Add(l.file + ":" + l.no + ": " + why + "\n    " + l.raw.Trim());
                var sm = StaticMutable(lines, i);
                if (sm != null) bad.Add(l.file + ":" + l.no + ": " + sm + "\n    " + l.raw.Trim());
            }
            return bad;
        }

        static void One(List<string> found, string where)
        {
            Assert.True(found.Count == 1 && found[0].StartsWith(where, StringComparison.Ordinal), "expected one finding at " + where + ", got:\n" + string.Join("\n", found));
        }

        // Step 1: Runtime의 어느 코드 줄도 금지 꼴을 쓰지 않는다(줄 끝 // js-ok <이유>만 빼고)
        [Fact]
        public void Core_HasNoForbiddenCalls()
        {
            // 검사기 스스로: 잡아야 할 것을 잡고 · 주석 · 글 · js-ok · 읽기 전용은 넘긴다
            Assert.Single(ForbiddenIn(Sample("int x = (int)y;")));
            Assert.Single(ForbiddenIn(Sample("var r = System.Math.Round(x);")));
            Assert.Empty(ForbiddenIn(Sample("var r = JsMath.Round(x);")));
            Assert.Single(ForbiddenIn(Sample("list.Sort((a, b) => a - b);")));
            Assert.Single(ForbiddenIn(Sample("var n = Convert.ToInt32(s);")));
            Assert.Single(ForbiddenIn(Sample("using UnityEngine;")));
            Assert.Single(ForbiddenIn(Sample("var r = new Random(5);")));
            Assert.Single(ForbiddenIn(Sample("var t = DateTime.Now;")));
            Assert.Single(ForbiddenIn(Sample("var t = System.DateTime.UtcNow;")));
            Assert.Single(ForbiddenIn(Sample("var t = Environment.TickCount;")));
            Assert.Single(ForbiddenIn(Sample("var g = Guid.NewGuid();")));
            Assert.Single(ForbiddenIn(Sample("var w = Stopwatch.StartNew();")));
            Assert.Empty(ForbiddenIn(Sample("var r = new Rng(5);", "var d = DateTime.MinValue;", "// new Random(5)", "var s = \"DateTime.Now\";")));
            Assert.Single(ForbiddenIn(Sample("static int counter;")));
            Assert.Single(ForbiddenIn(Sample("public static List<int> Cache = new List<int>();")));
            Assert.Single(ForbiddenIn(Sample("public static int Hits { get; set; }")));
            Assert.Empty(ForbiddenIn(Sample("static readonly int[] T = { 1 };", "const int K = 3;", "public static int F(int x) { return x; }",
                "public static JsNullable<T> Null { get { return default; } }", "static int G => 1;", "static class S {", "using static System.Math;")));
            Assert.Empty(ForbiddenIn(Sample("// (int) 캐스트를 쓰지 않는다", "var s = \"(int) static x;\";", "/* Math.Round(", "  .Sort( */ int a = 1;")));
            Assert.Empty(ForbiddenIn(Sample("return (int)l;   // js-ok: 범위를 확인한 정수")));
            // js-ok: 줄 끝 // 주석에서 이유와 함께만
            One(ForbiddenIn(Sample("return (int)l;   // js-ok")), "sample:1:");
            One(ForbiddenIn(Sample("return (int)l;   // js-ok:")), "sample:1:");
            One(ForbiddenIn(Sample("return (int)l;   // js-okay 이유")), "sample:1:");
            One(ForbiddenIn(Sample("return (int)l;   /// js-ok 이유")), "sample:1:");
            One(ForbiddenIn(Sample("var s = \"// js-ok: 글 안\"; int a = (int)b;")), "sample:1:");
            One(ForbiddenIn(Sample("int a = (int)b; /* // js-ok: 막힌 주석 */ int c = 1;")), "sample:1:");
            // 보간 글의 {구멍}은 코드 · 글 · 형식 지정은 글
            One(ForbiddenIn(Sample("var t = $\"{(int)x} 개\";")), "sample:1:");
            One(ForbiddenIn(Sample("var t = $@\"줄 {Math.Round(x)}\";")), "sample:1:");
            One(ForbiddenIn(Sample("var t = $\"{f($\"{(int)x}\")}\";")), "sample:1:");
            Assert.Empty(ForbiddenIn(Sample("var t = $\"(int) {x:0.0} {{(int)}} 개\";", "var u = @$\"{y,5} .Sort(\";")));
            // 여러 줄 @"…" 뒤의 코드도 본다(글 안의 꼴은 보지 않는다)
            One(ForbiddenIn(Sample("var s = @\"첫 줄", "둘째 줄 \"\" 따옴표\"; int k = (int)z;")), "sample:2:");
            Assert.Empty(ForbiddenIn(Sample("var s = @\"첫 줄", "(int) 둘째 줄 .Sort(\";")));
            // Allman: 다음 줄의 { get; set; } · = …
            One(ForbiddenIn(Sample("public static int Hits", "{", "    get; set;", "}")), "sample:1:");
            One(ForbiddenIn(Sample("public static List<int> Cache", "    = new List<int>();")), "sample:1:");
            Assert.Empty(ForbiddenIn(Sample("public static int Hits", "{", "    get { return 1; }", "}", "static void M()", "{", "    set = 1;", "}")));
            // 튜플 형식 static 필드는 필드(메서드가 아니다)
            One(ForbiddenIn(Sample("static (int, int) Pair;")), "sample:1:");
            One(ForbiddenIn(Sample("static List<(int, int)> L = new List<(int, int)>();")), "sample:1:");
            Assert.Empty(ForbiddenIn(Sample("public static (CardInst it, int s)? BestHost(Match m) { return null; }", "static readonly (int, int) P = (1, 2);")));
            // static event는 가변 전역 상태
            One(ForbiddenIn(Sample("public static event Action Changed;")), "sample:1:");

            // 읽기가 파일 끝까지 코드로 돌아오는가: Runtime 파일마다 끝에 금지 줄을 붙이면 꼭 그 줄 하나만 잡힌다(닫히지 않은 글 · 주석이 뒤를 가리지 않는다)
            foreach (var (rel, text) in RuntimeFiles())
            {
                var L = Lines(text.TrimEnd() + "\nint probe = (int)x;", rel);
                One(ForbiddenIn(L), rel + ":" + L.Count + ":");
            }

            Assert.Contains(RuntimeFiles(), f => f.rel.StartsWith("Meta/", StringComparison.Ordinal));   // 서버 계획 Task 12: 메타 규칙(Runtime/Meta)도 본다
            var bad = ForbiddenIn(RuntimeLines());
            Assert.True(bad.Count == 0, bad.Count + " forbidden line(s) in Runtime (fix with JsMath/JsSort, or end the line with // js-ok <reason>):\n" + string.Join("\n", bad));
        }

        // ---------- Core_NoWholeCardListIteration (R17) ----------

        // R17: C#의 CARD_LIST · CARDS 차례는 깃발 파일 차례(manifest.groups)라 JS 전체 차례(판 갱신 물결)와 다르다.
        //   그래서 Runtime은 이 둘을 깃발로 거르지 않고 통째로 돌면 안 된다. 코드에서 CARD_LIST · CARDS가 나오는 자리는
        //   [id] · TryGetValue · ContainsKey · .Count(속성) · 대입 왼쪽 · 필드 선언, 그리고 그 쓰임을 바로 깃발로 거르는 꼴만 된다:
        //     foreach (var c in D.CARD_LIST) if (c.group == g …) — 그 고리의 변수를 거르고, 조건은 .group == 하나(&& 더하기만, || 없음)
        //     D.CARD_LIST.Where(c => c.group == g …) — 같은 조건
        //   같은 줄의 다른 자리에 .group ==이 있어도 이 쓰임을 거르지 않으면 받지 않는다. 그 밖은 // js-ok <이유>.
        static readonly Regex CardsUse = new Regex(@"\b(CARD_LIST|CARDS)\b");
        const string GroupCond = @"\.group\s*==\s*(?:""[^""]*""|[\w.]+)\s*(?:&&[^|()]*)?\)";

        static bool SafeUse(string code, Match m)
        {
            var rest = code.Substring(m.Index + m.Length);
            if (Regex.IsMatch(rest, @"^\s*\[")) return true;                                     // CARDS[id]
            if (Regex.IsMatch(rest, @"^\s*\.\s*(TryGetValue|ContainsKey)\s*\(")) return true;     // 찾기
            if (Regex.IsMatch(rest, @"^\s*\.\s*Count\b(?!\s*\()")) return true;                   // 수
            if (Regex.IsMatch(rest, @"^\s*=(?![=>])")) return true;                               // d.CARDS = … (대입 왼쪽)
            if (Regex.IsMatch(code, @"^\s*public\s+[\w<>,\s.]+\s+" + m.Value + @"\s*;")) return true; // 필드 선언
            if (Regex.IsMatch(rest, @"^\s*\.\s*Where\s*\(\s*(\w+)\s*=>\s*\1" + GroupCond)) return true;   // .Where(c => c.group == g)
            foreach (Match f in Regex.Matches(code, @"foreach\s*\(\s*var\s+(\w+)\s+in\s+[\w.]*\b" + m.Value + @"\s*\)\s*if\s*\(\s*\1" + GroupCond))
                if (f.Index <= m.Index && m.Index < f.Index + f.Length) return true;          // foreach … if (c.group == g) — 이 쓰임이 그 고리의 것
            return false;
        }

        static List<string> WholeListIn(IEnumerable<SrcLine> lines)
        {
            var bad = new List<string>();
            foreach (var l in lines)
            {
                if (JsOk(l)) continue;
                foreach (Match m in CardsUse.Matches(l.code))
                    if (!SafeUse(l.code, m)) { bad.Add(l.file + ":" + l.no + ": " + l.raw.Trim()); break; }
            }
            return bad;
        }

        [Fact]
        public void Core_NoWholeCardListIteration()
        {
            // 검사기 스스로
            Assert.Single(WholeListIn(Sample("foreach (var c in D.CARD_LIST) r.Add(c);")));
            Assert.Single(WholeListIn(Sample("var all = D.CARDS.Values.ToList();")));
            Assert.Single(WholeListIn(Sample("var L = D.CARD_LIST;")));
            Assert.Single(WholeListIn(Sample("Pick(D.CARD_LIST, rnd);")));
            Assert.Single(WholeListIn(Sample("if (D.CARD_LIST.Count() > 0) x = 1;")));
            Assert.Empty(WholeListIn(Sample("foreach (var c in D.CARD_LIST) if (c.group == g) r.Add(c);", "var c = D.CARDS[id];", "D.CARDS.TryGetValue(id, out c);",
                "if (!D.CARDS.ContainsKey(id)) return;", "int n = d.CARDS.Count;", "d.CARDS = new OrderedMap<string, CardDef>();", "public IReadOnlyList<CardDef> CARD_LIST;",
                "// foreach (var c in CARD_LIST)", "Pick(D.CARD_LIST, rnd);   // js-ok: 이유", "var r = D.CARD_LIST.Where(c => c.group == g && c.lv > 1).ToList();",
                "foreach (var c in D.CARD_LIST) if (c.group == \"B1\") r.Add(c);")));
            // .group ==은 그것이 거르는 쓰임만 받는다
            Assert.Single(WholeListIn(Sample("var all = D.CARDS.Values.ToList(); if (x.group == g) y();")));
            Assert.Single(WholeListIn(Sample("foreach (var c in D.CARD_LIST) if (c.group == g || all) r.Add(c);")));
            Assert.Single(WholeListIn(Sample("foreach (var c in D.CARD_LIST) if (d.group == g) r.Add(c);")));
            Assert.Single(WholeListIn(Sample("foreach (var c in D.CARD_LIST) if (c.group == g) r.Add(D.CARD_LIST);")));
            Assert.Single(WholeListIn(Sample("Pick(D.CARD_LIST, rnd);   // js-ok")));

            var bad = WholeListIn(RuntimeLines());
            Assert.True(bad.Count == 0, bad.Count + " line(s) use CARD_LIST/CARDS as a whole (R17 — filter that use with .group ==, or end the line with // js-ok <reason>):\n" + string.Join("\n", bad));
        }

        // ---------- Core_RulesDoNotReadKoreanText (Task 19 · 설계 6.2) ----------

        // 규칙(엔진 · 판 진행 · 카드 함수)은 한국어 글을 읽어 갈리지 않는다 — 번역가가 글을 바꿔도 규칙이 그대로여야 한다.
        //   대상: Runtime/Engine/** · Runtime/Data/CardFns.cs · Runtime/Flow/**. 한글이 든 글 상수가
        //     StartsWith( · EndsWith( · Contains( · IndexOf( · LastIndexOf( · CompareOrdinal( · Equals( · IsMatch( · Regex…( 의 인자이거나,
        //     == · != 의 한쪽이거나, case 뒤에 오면 걸린다(한 줄 안에서 본다).
        //   (한 줄 안의 보간 글 $"…{ x.Contains(\"한글\") }…" 속 따옴표는 읽지 못한다 — Runtime에는 그런 줄이 없다.)
        //   걸리지 않는 것(R44):
        //     ① 떠오르는 글자 · 기록 글을 만드는 자리 — Fl( · Lg( · LgDeath( 의 괄호 안(구조로 가른다), 그리고 그런 글을 다듬는 줄은 끝에 "// ko-display <이유>".
        //     ② 한국어가 식별자인 자리(정답 판 상태 · 데이터 모양) — 줄 끝에 "// ko-key <이유>"(docs/unity/QUIRKS.md "한국어 식별자 유지" 행에 적는다).
        //   두 표지 모두 이유가 있어야 받고, 걸릴 것이 없는 줄에 단 표지는 거짓 표지라 받지 않는다.
        static readonly Regex Hangul = new Regex(@"[\u3131-\u318E\uAC00-\uD7A3]");
        static readonly Regex KoKeyRe = new Regex(@"(?<!/)//\s*ko-key\b(?!-):?\s+\S");
        static readonly Regex KoDisplayRe = new Regex(@"(?<!/)//\s*ko-display\b(?!-):?\s+\S");
        static readonly Regex KoMarkerAny = new Regex(@"(?<!/)//\s*ko-(key|display)\b(?!-)");
        static readonly Regex KoCall = new Regex(@"\b(StartsWith|EndsWith|Contains|IndexOf|LastIndexOf|CompareOrdinal|Equals|IsMatch|TryGetValue|ContainsKey|Regex\w*)\s*\(|\bRegex\s*\.\s*(Match|Matches|Replace|Split|Escape)\s*\(|\.\s*(Match|Matches)\s*\(");
        static readonly Regex KoDisplayCall = new Regex(@"\b(Fl|Lg|LgDeath)\s*\(");
        // == · != · case · is [not] · or · and 패턴 · switch 식 갈래("…" =>) · when
        static readonly Regex KoCompare = new Regex("\u0001\\s*[=!]=|[=!]=\\s*\u0001|\\bcase\\s+\u0001|\\b(is(\\s+not)?|or|and)\\s+\u0001|\u0001\\s*(=>|when\\b)");

        static readonly Regex KoRecv = new Regex("\u0001" + @"\s*\.\s*(Contains|ContainsKey|IndexOf|LastIndexOf|StartsWith|EndsWith|Equals|TryGetValue|IsMatch|Match|Matches)\s*\(");   // 한글 상수(목록 · 글)를 받는 쪽으로 쓴 것

        static bool InKoScope(string rel)
        {
            return rel.StartsWith("Engine/", StringComparison.Ordinal) || rel.StartsWith("Flow/", StringComparison.Ordinal) || rel == "Data/CardFns.cs";
        }

        // 한글이 든 "…" 상수(와 한글 글을 담은 const · static readonly 이름)를 \u0001 한 글자로 바꾼 코드 줄(code와 raw는 글자 자리가 같다)
        static string MaskKo(SrcLine l, Regex names)
        {
            var m = Regex.Replace(l.code, "\"[^\"]*\"", x => x.Index + x.Length <= l.raw.Length && Hangul.IsMatch(l.raw.Substring(x.Index, x.Length)) ? "\u0001" : x.Value);
            return names == null ? m : names.Replace(m, "\u0001");
        }

        // 한글 글을 담은 이름: const · static readonly 선언(첫 ;까지 읽는다 — 글 상수가 몇 줄에 걸쳐도 됨)에 한글 글 상수가 있으면 그 이름. 이름이 글 상수처럼 읽히게 한다
        static readonly Regex KoConstDecl = new Regex(@"\b(?:const|static\s+readonly)\s+[^=;]*?\b(\w+)\s*=(?!=|>)");
        static readonly Regex KoInitCall = new Regex(@"=\s*(\w+)\s*\(\s*\)\s*;");

        static Regex NamesRegex(HashSet<string> names) { return names.Count == 0 ? null : new Regex(@"\b(?:" + string.Join("|", names.Select(Regex.Escape)) + @")\b"); }

        // 이미 알려진 한글 이름을 쓰는 선언도 한글 이름이다(ABIL_KEY_NAMES = ABIL_KEY_LIST에서 만듦). 초기값이 같은 파일의 메서드 호출(= M();)이면 그 메서드 몸(다음 12줄)도 읽는다
        //   (ABIL_KEY = AbilKeyMap() — 몸이 한글 표 ABIL_KEY_LIST를 돈다). 새 이름이 안 나올 때까지 되풀이한다
        static Regex KoNames(IReadOnlyList<SrcLine> lines)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int pass = 0; pass < 6; pass++)
            {
                int before = names.Count; var rx = NamesRegex(names);
                for (int i = 0; i < lines.Count; i++)
                {
                    var d = KoConstDecl.Match(lines[i].code);
                    if (!d.Success || names.Contains(d.Groups[1].Value)) continue;
                    string init = null; bool ko = false;
                    for (int k = i; k < lines.Count && k < i + DeclLines && lines[k].file == lines[i].file; k++)
                    {
                        if (MaskKo(lines[k], rx).IndexOf('\u0001') >= 0) { ko = true; break; }
                        if (lines[k].code.Contains(";")) { var mm = KoInitCall.Match(lines[k].code); if (mm.Success) init = mm.Groups[1].Value; break; }
                    }
                    if (!ko && init != null)
                        for (int j = 0; j < lines.Count && !ko; j++)
                        {
                            if (lines[j].file != lines[i].file || !Regex.IsMatch(lines[j].code, @"\bstatic\b[^=;(]*\b" + init + @"\s*\(")) continue;
                            for (int k = j + 1; k < lines.Count && k < j + 12 && lines[k].file == lines[j].file; k++) if (MaskKo(lines[k], rx).IndexOf('\u0001') >= 0) { ko = true; break; }
                        }
                    if (ko) names.Add(d.Groups[1].Value);
                }
                if (names.Count == before) break;
            }
            return NamesRegex(names);
        }

        static List<string> KoReadsIn(IReadOnlyList<SrcLine> lines)
        {
            var bad = new List<string>();
            var names = KoNames(lines);
            foreach (var l in lines)
            {
                var m = MaskKo(l, names);
                bool hasKo = m.IndexOf('\u0001') >= 0;
                bool key = l.comment != null && KoKeyRe.IsMatch(l.comment), disp = l.comment != null && KoDisplayRe.IsMatch(l.comment);
                bool anyMarker = l.comment != null && KoMarkerAny.IsMatch(l.comment);
                if (anyMarker && !key && !disp) { bad.Add(l.file + ":" + l.no + ": ko-key / ko-display 표지에 이유가 없다\n    " + l.raw.Trim()); continue; }
                int hits = 0;
                if (hasKo)
                {
                    var shown = new List<(int s, int e)>();   // 글을 만드는 호출의 괄호 안
                    foreach (Match d in KoDisplayCall.Matches(m)) { int o = d.Index + d.Length - 1, c = Close(m, o, '(', ')'); shown.Add((o, c < 0 ? m.Length : c)); }
                    Func<int, bool> inShown = at => shown.Any(r => at > r.s && at < r.e);
                    foreach (Match c in KoCall.Matches(m))
                    {
                        int o = c.Index + c.Length - 1, e = Close(m, o, '(', ')'); if (e < 0) e = m.Length;
                        if (m.IndexOf('\u0001', o, e - o) >= 0 && !inShown(c.Index)) hits++;
                    }
                    foreach (Match c in KoCompare.Matches(m)) if (!inShown(c.Index)) hits++;
                    foreach (Match c in KoRecv.Matches(m)) if (!inShown(c.Index)) hits++;
                }
                if (hits == 0) { if (key || disp) bad.Add(l.file + ":" + l.no + ": 걸릴 것이 없는 줄에 ko-key / ko-display 표지\n    " + l.raw.Trim()); continue; }
                if (key || disp) continue;
                bad.Add(l.file + ":" + l.no + ": 한국어 글 상수를 읽어 갈림 — 내보낸 필드를 읽거나(설계 6.2), 식별자면 // ko-key <이유>, 글 다듬기면 // ko-display <이유>\n    " + l.raw.Trim());
            }
            return bad;
        }

        [Fact]
        public void Core_RulesDoNotReadKoreanText()
        {
            // 검사기 스스로: 잡아야 할 것
            Assert.Single(KoReadsIn(Sample("if (s.StartsWith(\"증폭\", StringComparison.Ordinal)) n = 1;")));
            Assert.Single(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) u.t.shield = false;")));
            Assert.Single(KoReadsIn(Sample("if (string.CompareOrdinal(a, \"가시\") == 0) x();")));
            Assert.Single(KoReadsIn(Sample("var re = new Regex(\"^생명 \\\\+\");")));
            Assert.Single(KoReadsIn(Sample("if (Regex.IsMatch(s, \"^증폭\")) x();")));
            Assert.Single(KoReadsIn(Sample("if (tag == \"물리\") x();")));
            Assert.Single(KoReadsIn(Sample("if (\"물리\" != tag) x();")));
            Assert.Single(KoReadsIn(Sample("switch (k) { case \"물리\": x(); break; }")));
            Assert.Single(KoReadsIn(Sample("if (list.Contains(a) && s.EndsWith(\"다\")) x();")));
            Assert.Single(KoReadsIn(Sample("var n = s.IndexOf(\"장착\");")));
            // 한글 글을 담은 const · static readonly 이름도 글 상수로 본다(선언 줄은 걸리지 않고 쓰는 줄이 걸린다)
            One(KoReadsIn(Sample("const string P = \"[생명 +\";", "if (s.StartsWith(P, StringComparison.Ordinal)) x();")), "sample:2:");
            One(KoReadsIn(Sample("static readonly HashSet<string> S = new HashSet<string> {", "    \"사격\", \"가시\" };", "bool b = S.Contains(tag);")), "sample:3:");
            Assert.Empty(KoReadsIn(Sample("const string P = \"abc\";", "static readonly string Q = \"한글\";", "if (s.StartsWith(P)) x();", "return Q + \" 끝\";")));
            // 정규식 · 사전 · 패턴 · switch 갈래도 같은 읽기다
            Assert.Single(KoReadsIn(Sample("var m = Regex.Match(s, \"^증폭\");")));
            Assert.Single(KoReadsIn(Sample("var m = Regex.Matches(s, \"증폭\");")));
            Assert.Single(KoReadsIn(Sample("var t = Regex.Replace(s, \"증폭\", \"\");")));
            Assert.Single(KoReadsIn(Sample("var t = Regex.Split(s, \"증폭\");")));
            Assert.Single(KoReadsIn(Sample("var m = rx.Match(\"증폭 1\");")));
            Assert.Single(KoReadsIn(Sample("if (d.TryGetValue(\"가시\", out v)) x();")));
            Assert.Equal(2, KoReadsIn(Sample("static readonly Regex R = new Regex(\"^증폭\");", "if (R.IsMatch(s)) x();")).Count);   // 선언(new Regex("한글"))과 그 이름의 IsMatch 둘 다 읽기
            Assert.Single(KoReadsIn(Sample("static readonly Dictionary<string, int> M = new Dictionary<string, int> { [\"가시\"] = 1 };", "if (M.TryGetValue(k, out v)) x();")));
            Assert.Single(KoReadsIn(Sample("if (s is \"증폭\") x();")));
            Assert.Single(KoReadsIn(Sample("if (s is not \"증폭\") x();")));
            Assert.Single(KoReadsIn(Sample("if (s is \"가시\" or \"가호\") x();")));
            Assert.Single(KoReadsIn(Sample("var r = s switch { \"증폭\" => 1, _ => 0 };")));
            // 한글 표에서 만든 이름 · 표를 만드는 메서드를 부르는 이름도 한글 이름이다
            Assert.Single(KoReadsIn(Sample("static readonly (string n, string k)[] L = { (\"가시\", \"thorns\") };", "static readonly IReadOnlyList<string> N = Array.ConvertAll(L, e => e.n);", "bool b = N.Contains(x);")));
            Assert.Single(KoReadsIn(Sample("static readonly (string n, string k)[] L = { (\"가시\", \"thorns\") };", "static readonly IReadOnlyDictionary<string, string> K = Mk();", "static IReadOnlyDictionary<string, string> Mk()", "{", "    foreach (var e in L) m.Add(e.n, e.k);", "}", "bool b = K.TryGetValue(x, out v);")));
            Assert.Empty(KoReadsIn(Sample("var r = s switch { \"abc\" => 1, _ => 0 };", "if (s is \"abc\" or \"def\") x();", "if (d.TryGetValue(\"abc\", out v)) x();", "var m = Regex.Match(s, \"^abc\");")));
            // 호출 밖의 한글 · 한글 아닌 글 · 주석 · 글 조각은 넘긴다
            Assert.Empty(KoReadsIn(Sample("if (!p.field.Contains(null)) return \"빈 전장이 없습니다.\";")));
            Assert.Empty(KoReadsIn(Sample("if (o.field.Contains(tg)) Foo(\"포획\");")));
            Assert.Empty(KoReadsIn(Sample("if (s.StartsWith(\"abs\", StringComparison.Ordinal)) x();", "if (k == \"rest\") y();")));
            Assert.Empty(KoReadsIn(Sample("// if (s.StartsWith(\"증폭\")) x();", "var t = \"x.Contains(\\\"증폭\\\")\";", "/* tag == \"물리\" */ int a = 1;")));
            Assert.Empty(KoReadsIn(Sample("var s = \"증폭 \" + n;", "x.Add(\"증폭\");", "return a == b ? \"증폭\" : \"없음\";")));
            // ① 글을 만드는 호출(Fl · Lg · LgDeath)의 괄호 안은 글 짓기
            Assert.Empty(KoReadsIn(Sample("Fl(X, u.uid, nm == \"정신 지배\" ? \"정신 돌아옴\" : \"돌아감\", \"heal\");")));
            Assert.Empty(KoReadsIn(Sample("Lg(X, x.Contains(\"가시\") ? \"가시 해제\" : \"끝\", \"sys\");")));
            Assert.Single(KoReadsIn(Sample("Fl(X, u.uid, \"끝\", \"heal\"); if (nm == \"정신 지배\") x();")));   // 괄호 밖은 그대로 읽는다
            Assert.Single(KoReadsIn(Sample("x = Lg2(a == \"끝\");")));                                           // 글을 만드는 호출 이름이 아니다
            // 글 다듬는 줄은 표지로
            Assert.Empty(KoReadsIn(Sample("if (ft.StartsWith(\"오라 \")) ft = ft.Substring(3);   // ko-display 떠오르는 글자 앞머리 떼기")));
            // ② 식별자는 표지로
            Assert.Empty(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) u.t.shield = false;   // ko-key: 정답 판 t.off 이름")));
            // 표지는 이유와 함께만 · 줄 끝 주석에서만 · 걸릴 것이 있는 줄에서만
            One(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) x();   // ko-key")), "sample:1:");
            One(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) x();   // ko-key:")), "sample:1:");
            One(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) x();   // ko-display")), "sample:1:");
            One(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) x();   // ko-keys 이유")), "sample:1:");
            One(KoReadsIn(Sample("if (abs.Contains(\"보호막\")) x();   /// ko-key 이유")), "sample:1:");
            One(KoReadsIn(Sample("var t = \"// ko-key 이유\"; if (abs.Contains(\"보호막\")) x();")), "sample:1:");
            One(KoReadsIn(Sample("int a = 1;   // ko-key 이유")), "sample:1:");
            One(KoReadsIn(Sample("Fl(X, u.uid, a == \"끝\" ? \"x\" : \"y\", \"heal\");   // ko-display 이유")), "sample:1:");
            // 줄 하나씩 읽으므로 여러 줄 @"…" 글은 읽지 못한다 — 대상 파일에 그런 글이 없다는 것을 아래에서 지킨다

            // 대상 파일이 실제로 있다(경로가 어긋나 아무것도 안 읽는 일을 막는다)
            var scope = RuntimeLines().Where(l => InKoScope(l.file)).ToList();
            var files = scope.Select(l => l.file).Distinct().ToList();
            Assert.Contains("Engine/Engine.Abil.cs", files); Assert.Contains("Data/CardFns.cs", files); Assert.Contains("Flow/MatchFlow.Prep.cs", files);
            Assert.DoesNotContain("Data/GameData.cs", files);

            Assert.True(!scope.Any(l => l.code.Contains("@\"") || l.code.Contains("@$\"")), "여러 줄 @\"…\" 글이 있으면 이 검사기는 그 줄을 읽지 못한다");
            var bad = KoReadsIn(scope);
            Assert.True(bad.Count == 0, bad.Count + " place(s) where a rule reads Korean text (use an exported field — see Data/ docs):\n" + string.Join("\n", bad));

            // ko-key 자리는 QUIRKS.md의 한 행에 적혀 있다
            var quirks = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "unity", "QUIRKS.md"));
            Assert.Contains("한국어 식별자 유지", quirks);
        }
    }
}
