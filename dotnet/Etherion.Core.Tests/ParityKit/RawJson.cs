using System.Collections.Generic;
using System.IO;
using Etherion.Core.Tests.Basics;

namespace Etherion.Core.Tests.ParityKit
{
    // canon JSON 글을 나무로 만들지 않고 값의 경계만 찾는다 — 큰 matches 줄의 state · steps는 원문 조각 그대로 견준다
    // (정답 줄은 canon이라 조각 = 그 값의 canon 글).
    public static class RawJson
    {
        // s[i]에서 시작하는 값 하나의 끝(바로 다음 글자 자리)
        public static int Skip(string s, int i)
        {
            char c = s[i];
            if (c == '"')
            {
                for (i++; s[i] != '"'; i++) if (s[i] == '\\') i++;
                return i + 1;
            }
            if (c == '{' || c == '[')
            {
                int depth = 0;
                for (; i < s.Length; i++)
                {
                    char x = s[i];
                    if (x == '"') { i = Skip(s, i) - 1; continue; }
                    if (x == '{' || x == '[') depth++;
                    else if (x == '}' || x == ']') { depth--; if (depth == 0) return i + 1; }
                }
                throw new InvalidDataException("unterminated JSON value");
            }
            while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']') i++;
            return i;
        }

        // s[at] == '{' — 열쇠마다 값의 [시작, 끝)
        public static List<(string key, int start, int end)> Members(string s, int at)
        {
            var r = new List<(string, int, int)>();
            if (s[at] != '{') throw new InvalidDataException("not a JSON object at " + at);
            int i = at + 1;
            if (s[i] == '}') return r;
            for (;;)
            {
                int k0 = i; i = Skip(s, i);
                var key = (string)TestJson.Parse(s.Substring(k0, i - k0));
                if (s[i] != ':') throw new InvalidDataException("':' expected at " + i);
                int v0 = ++i; i = Skip(s, i);
                r.Add((key, v0, i));
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') return r;
                throw new InvalidDataException("',' or '}' expected at " + i);
            }
        }

        // s[at] == '[' — 원소마다 [시작, 끝)
        public static List<(int start, int end)> Elements(string s, int at)
        {
            var r = new List<(int, int)>();
            if (s[at] != '[') throw new InvalidDataException("not a JSON array at " + at);
            int i = at + 1;
            if (s[i] == ']') return r;
            for (;;)
            {
                int v0 = i; i = Skip(s, i);
                r.Add((v0, i));
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') return r;
                throw new InvalidDataException("',' or ']' expected at " + i);
            }
        }
    }
}
