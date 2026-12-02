using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Canonical;
using Etherion.Core.Js;
using Etherion.Core.Tests.Basics;

namespace Etherion.Core.Tests.ParityKit
{
    // 정답과 C#이 처음 갈라진 자리
    public sealed class Divergence
    {
        public int step;          // 걸음 번호(steps[i]). 던진 run은 -1, 전투 뒤 플레이어(after)는 걸음 수
        public string path;       // 예: steps[12].snap.units.7000003.dmg — 객체 열쇠는 canon 차례, 배열은 [i]
        public string expected;   // 그 자리의 정답 값(canon 글). 없으면 "<none>"(걸음 · 배열 원소) · "<absent>"(객체 열쇠)
        public string actual;     // 그 자리의 C# 값(같은 꼴)

        public override string ToString() { return "step " + step + " · " + path + " · expected " + Short(expected) + " · actual " + Short(actual); }

        public static string Short(string s, int max = 200)
        {
            if (s == null) return "<null>";
            return s.Length <= max ? s : s.Substring(0, max) + "… (" + s.Length + " chars)";
        }
    }

    // 걸음마다 canon 글을 견주고, 처음 다른 걸음은 둘 다 읽어 처음 다른 잎까지 내려간다.
    public static class StepDiff
    {
        public const string None = "<none>";       // 그 걸음 · 배열 원소가 없다
        public const string Absent = "<absent>";   // 그 객체 열쇠가 없다(JS undefined)

        public static Divergence First(IReadOnlyList<string> expectedCanon, IReadOnlyList<string> actualCanon)
        {
            int n = Math.Min(expectedCanon.Count, actualCanon.Count);
            for (int i = 0; i < n; i++)
                if (!string.Equals(expectedCanon[i], actualCanon[i], StringComparison.Ordinal))
                    return Inside(i, "steps[" + i + "]", expectedCanon[i], actualCanon[i]);
            if (expectedCanon.Count != actualCanon.Count)
                return new Divergence
                {
                    step = n, path = "steps[" + n + "]",
                    expected = n < expectedCanon.Count ? expectedCanon[n] : None,
                    actual = n < actualCanon.Count ? actualCanon[n] : None,
                };
            return null;
        }

        // 두 canon 글 가운데 처음 다른 잎(root = 그 글의 길). 글이 같으면 null.
        // 읽을 수 없거나 잎까지 내려가도 차이가 안 보이면(canon이 아닌 글) 글 전체를 낸다 — 차이를 숨기지 않는다.
        public static Divergence Inside(int step, string root, string expected, string actual)
        {
            if (string.Equals(expected, actual, StringComparison.Ordinal)) return null;
            object e, a;
            try { e = TestJson.Parse(expected); a = TestJson.Parse(actual); }
            catch (Exception) { return new Divergence { step = step, path = root, expected = expected, actual = actual }; }
            return Walk(e, a, root, step) ?? new Divergence { step = step, path = root, expected = expected, actual = actual };
        }

        static Divergence Walk(object e, object a, string path, int step)
        {
            var me = e as OrderedMap<string, object>; var ma = a as OrderedMap<string, object>;
            if (me != null && ma != null)
            {
                var keys = me.Select(kv => kv.Key).Union(ma.Select(kv => kv.Key)).OrderBy(k => k, StringComparer.Ordinal);
                foreach (var k in keys)
                {
                    var p = path + "." + k;
                    bool he = me.ContainsKey(k), ha = ma.ContainsKey(k);
                    if (!he || !ha) return new Divergence { step = step, path = p, expected = he ? Text(me[k]) : Absent, actual = ha ? Text(ma[k]) : Absent };
                    var d = Walk(me[k], ma[k], p, step);
                    if (d != null) return d;
                }
                return null;
            }
            var le = e as List<object>; var la = a as List<object>;
            if (le != null && la != null)
            {
                int n = Math.Min(le.Count, la.Count);
                for (int i = 0; i < n; i++)
                {
                    var d = Walk(le[i], la[i], path + "[" + i + "]", step);
                    if (d != null) return d;
                }
                if (le.Count != la.Count)
                    return new Divergence { step = step, path = path + "[" + n + "]", expected = n < le.Count ? Text(le[n]) : None, actual = n < la.Count ? Text(la[n]) : None };
                return null;
            }
            // 잎이거나 종류가 다르다(객체 ↔ 배열 ↔ 원시값): canon 글로 견준다
            string te = Text(e), ta = Text(a);
            return string.Equals(te, ta, StringComparison.Ordinal) ? null : new Divergence { step = step, path = path, expected = te, actual = ta };
        }

        static string Text(object v) { return Canon.WriteValue(v); }
    }
}
