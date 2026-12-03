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
    //   주석 · 글 조각은 빼고 코드만 본다. 꼭 필요한 줄은 줄 끝 주석에 "// js-ok <이유>"를 단다.
    public class SourceRulesTests
    {
        static string RuntimeDir { get { return Path.Combine(RepoPaths.Root, "unity", "Packages", "com.etherion.core", "Runtime"); } }

        const string JsOk = "// js-ok";

        // 코드 줄(주석 · 글 조각을 빈칸으로 바꾼 것)과 원래 줄. 여러 줄 /* */ 주석을 따라간다
        sealed class SrcLine { public string file; public int no; public string raw, code; }

        static IEnumerable<SrcLine> Lines(string file, string rel)
        {
            bool inBlock = false;
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var code = StripLine(lines[i], ref inBlock);
                yield return new SrcLine { file = rel, no = i + 1, raw = lines[i], code = code };
            }
        }

        static IEnumerable<SrcLine> RuntimeLines()
        {
            Assert.True(Directory.Exists(RuntimeDir), RuntimeDir);
            foreach (var f in Directory.GetFiles(RuntimeDir, "*.cs", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                foreach (var l in Lines(f, Path.GetRelativePath(RuntimeDir, f).Replace('\\', '/'))) yield return l;
        }

        // 한 줄에서 // 주석 · /* */ 주석 · "글" · '글자' · @"글"을 빈칸으로(C# 9 — 줄을 넘는 @"글"은 Runtime에 없다)
        static string StripLine(string s, ref bool inBlock)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inBlock)
                {
                    if (c == '*' && i + 1 < s.Length && s[i + 1] == '/') { inBlock = false; i++; }
                    sb.Append(' ');
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') break;
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') { inBlock = true; i++; sb.Append(' '); continue; }
                if (c == '"' || c == '\'')
                {
                    bool verbatim = c == '"' && i > 0 && s[i - 1] == '@';
                    char q = c; sb.Append(q); i++;
                    while (i < s.Length)
                    {
                        if (!verbatim && s[i] == '\\') { i += 2; continue; }
                        if (s[i] == q) { if (verbatim && i + 1 < s.Length && s[i + 1] == q) { i += 2; continue; } break; }
                        i++;
                    }
                    sb.Append(q);
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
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
        };

        // static 가변 필드: static이면서 readonly · const가 아닌 필드, 또는 set이 있는 static 속성
        static string StaticMutable(string code)
        {
            var m = Regex.Match(code, @"\bstatic\b");
            if (!m.Success) return null;
            int stop = code.IndexOfAny(new[] { '=', ';', '(', '{' }, m.Index);
            if (stop < 0) return null;                                       // 선언이 다음 줄로 이어짐 — 아래 줄에서 보지 않는다(Runtime에 없다)
            var head = code.Substring(0, stop);
            if (Regex.IsMatch(head, @"\b(readonly|const|class|struct|interface|enum|delegate|event|operator|extern|using)\b")) return null;
            char t = code[stop];
            if (t == '(') return null;                                       // 메서드 · 로컬 함수
            if (t == '{')                                                    // 속성: set이 있으면 가변
                return Regex.IsMatch(code.Substring(stop), @"\bset\b") ? "static 속성에 set — 가변 전역 상태" : null;
            if (t == '=' && stop + 1 < code.Length && code[stop + 1] == '>') return null;   // static X P => …(읽기 전용 속성)
            return "static 가변 필드 — readonly/const로(전역 가변 상태 금지)";
        }

        static List<string> ForbiddenIn(IEnumerable<SrcLine> lines)
        {
            var bad = new List<string>();
            foreach (var l in lines)
            {
                if (l.raw.Contains(JsOk)) continue;
                foreach (var (re, why) in Forbidden)
                    if (re.IsMatch(l.code)) bad.Add(l.file + ":" + l.no + ": " + why + "\n    " + l.raw.Trim());
                var sm = StaticMutable(l.code);
                if (sm != null) bad.Add(l.file + ":" + l.no + ": " + sm + "\n    " + l.raw.Trim());
            }
            return bad;
        }

        static IEnumerable<SrcLine> Sample(params string[] src)
        {
            bool inBlock = false;
            for (int i = 0; i < src.Length; i++) yield return new SrcLine { file = "sample", no = i + 1, raw = src[i], code = StripLine(src[i], ref inBlock) };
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
            Assert.Single(ForbiddenIn(Sample("static int counter;")));
            Assert.Single(ForbiddenIn(Sample("public static List<int> Cache = new List<int>();")));
            Assert.Single(ForbiddenIn(Sample("public static int Hits { get; set; }")));
            Assert.Empty(ForbiddenIn(Sample("static readonly int[] T = { 1 };", "const int K = 3;", "public static int F(int x) { return x; }",
                "public static JsNullable<T> Null { get { return default; } }", "static int G => 1;", "static class S {", "using static System.Math;")));
            Assert.Empty(ForbiddenIn(Sample("// (int) 캐스트를 쓰지 않는다", "var s = \"(int) static x;\";", "/* Math.Round(", "  .Sort( */ int a = 1;")));
            Assert.Empty(ForbiddenIn(Sample("return (int)l;   // js-ok: 범위를 확인한 정수")));

            var bad = ForbiddenIn(RuntimeLines());
            Assert.True(bad.Count == 0, bad.Count + " forbidden line(s) in Runtime (fix with JsMath/JsSort, or end the line with // js-ok <reason>):\n" + string.Join("\n", bad));
        }

        // ---------- Core_NoWholeCardListIteration (R17) ----------

        // R17: C#의 CARD_LIST · CARDS 차례는 깃발 파일 차례(manifest.groups)라 JS 전체 차례(판 갱신 물결)와 다르다.
        //   그래서 Runtime은 이 둘을 깃발로 거르지 않고 통째로 돌면 안 된다. 코드에서 CARD_LIST · CARDS가 나오는 자리는
        //   [id] · TryGetValue · ContainsKey · .Count(속성) · 대입 왼쪽 · 필드 선언만 된다. 그 밖(foreach · LINQ · 다른 이름에 담기 · 함수에 넘기기)은
        //   같은 줄에서 .group == 으로 거르거나 // js-ok <이유>를 단다.
        static readonly Regex CardsUse = new Regex(@"\b(CARD_LIST|CARDS)\b");

        static bool SafeUse(string code, Match m)
        {
            var rest = code.Substring(m.Index + m.Length);
            if (Regex.IsMatch(rest, @"^\s*\[")) return true;                                     // CARDS[id]
            if (Regex.IsMatch(rest, @"^\s*\.\s*(TryGetValue|ContainsKey)\s*\(")) return true;     // 찾기
            if (Regex.IsMatch(rest, @"^\s*\.\s*Count\b(?!\s*\()")) return true;                   // 수
            if (Regex.IsMatch(rest, @"^\s*=(?![=>])")) return true;                               // d.CARDS = … (대입 왼쪽)
            if (Regex.IsMatch(code, @"^\s*public\s+[\w<>,\s.]+\s+" + m.Value + @"\s*;")) return true; // 필드 선언
            return false;
        }

        static List<string> WholeListIn(IEnumerable<SrcLine> lines)
        {
            var bad = new List<string>();
            foreach (var l in lines)
            {
                if (l.raw.Contains(JsOk)) continue;
                if (Regex.IsMatch(l.code, @"\.group\s*==")) continue;                              // 같은 줄에서 깃발로 거른다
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
                "// foreach (var c in CARD_LIST)", "Pick(D.CARD_LIST, rnd);   // js-ok: 이유")));

            var bad = WholeListIn(RuntimeLines());
            Assert.True(bad.Count == 0, bad.Count + " line(s) use CARD_LIST/CARDS as a whole (R17 — filter by .group == on the line, or end it with // js-ok <reason>):\n" + string.Join("\n", bad));
        }
    }
}
