using System;
using System.Collections.Generic;
using System.Text;
using Etherion.Core.Meta;
using Etherion.Core.Rng;
using Newtonsoft.Json.Linq;

namespace Etherion.Parity
{
    // 메타 정답 한 줄(tools/oracle/meta_record.js 머리 주석): { scn, i, now, fn, target, cur, args, rng, result?, after }
    public sealed class MetaLine
    {
        public string scn, fn, raw;
        public int i;
        public double now;
        public JToken target, cur;
        public JArray args, after;
        public long rng;
        public bool hasResult;
        public JToken result;

        public static MetaLine Parse(string text)
        {
            var o = (JObject)JsJson.Parse(text);
            var l = new MetaLine
            {
                raw = text, scn = (string)o["scn"], i = (int)(long)o["i"], now = Js.Num(o["now"]), fn = (string)o["fn"],
                target = o["target"], cur = o["cur"], args = (JArray)o["args"], rng = (long)Js.Num(o["rng"]), after = (JArray)o["after"]
            };
            JToken r;
            if (o.TryGetValue("result", out r)) { l.hasResult = true; l.result = r; }
            return l;
        }
    }

    // 메타 정답 묶음(meta.jsonl.gz)을 C# 메타 규칙(MetaApi)으로 다시 부르고 견준다(서버 계획 Task 7 · S2 · S8).
    //   시나리오마다 db = null에서 시작해 "$" 줄(기록기 자신)은 after를 그대로 받는다.
    //   규칙 줄: 시계 = now, 난수 = mulberry32(FNV-1a(scn)) 를 rng 번째부터(앞 줄들이 쓴 만큼 건너뜀), Store.user() = cur.
    //   견줌 = 돌려준 값의 JsJson 글 + (부르기 전 db에 정답 after를 적용한 것)과 C#이 고친 db의 JsJson 글 + 이 호출이 쓴 난수 수(다음 줄 rng).
    //   옮기지 않은 fn(ported가 거짓)의 줄은 건너뛰고(after만 적용) 수를 센다. 어긋나면 그 줄을 실패로 적고 정답 db로 이어 간다.
    public static class GoldenMeta
    {
        public sealed class Report
        {
            public int Lines, Harness, Compared, Same, Skipped;
            public readonly SortedDictionary<string, int> SkippedByFn = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public readonly SortedDictionary<string, int> SameByFn = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public readonly List<string> Fails = new List<string>();
            public int FailCount;

            public override string ToString()
            {
                var sb = new StringBuilder();
                sb.Append("meta: lines " + Lines + " · harness " + Harness + " · compared " + Compared + " · same " + Same + " · fail " + FailCount + " · skipped " + Skipped);
                if (SkippedByFn.Count > 0)
                {
                    sb.Append("\n  skipped by fn:");
                    foreach (var kv in SkippedByFn) sb.Append(" " + kv.Key + "=" + kv.Value);
                }
                foreach (var f in Fails) sb.Append("\n  FAIL ").Append(f);
                return sb.ToString();
            }
        }

        public static uint Fnv(string s)
        {
            uint h = 0x811c9dc5;
            foreach (var b in Encoding.UTF8.GetBytes(s)) { h ^= b; h = unchecked(h * 0x01000193); }
            return h;
        }

        // test.js applyAfter: 지우기 먼저, 그다음 차례대로 넣기(있던 열쇠는 그 자리, 새 열쇠는 끝). [] = db 전체
        public static JToken ApplyAfter(JToken db, JArray after)
        {
            foreach (JArray e in after)
            {
                if (e.Count != 1) continue;
                var p = (JArray)e[0];
                var o = Walk(db, p, p.Count - 1);
                ((JObject)o).Remove((string)p[p.Count - 1]);
            }
            foreach (JArray e in after)
            {
                if (e.Count == 1) continue;
                var p = (JArray)e[0];
                var v = e[1].DeepClone();
                if (p.Count == 0) { db = v; continue; }
                ((JObject)Walk(db, p, p.Count - 1))[(string)p[p.Count - 1]] = v;
            }
            return db;
        }

        static JToken Walk(JToken db, JArray p, int n)
        {
            var o = db;
            for (int k = 0; k < n; k++) o = o[(string)p[k]];
            return o;
        }

        sealed class Scn
        {
            public string id;
            public JToken db;
            public Mulberry32 rand;
            public long draws;
            public MetaLine pending;   // 바로 앞의 같았던 규칙 줄(다음 줄의 rng로 쓴 수를 견줌)
            public long pendingDraws;
        }

        public static Report Run(MetaData md, IEnumerable<string> lines, Func<string, bool> ported, int maxFails = 30)
        {
            var rep = new Report();
            Scn s = null;
            foreach (var text in lines)
            {
                var L = MetaLine.Parse(text);
                rep.Lines++;
                if (s == null || s.id != L.scn)
                {
                    s = new Scn { id = L.scn, rand = new Mulberry32(unchecked((int)Fnv(L.scn))) };
                }
                if (s.pending != null)
                {
                    if (s.pendingDraws != L.rng)
                        Fail(rep, maxFails, s.pending, "Math.random 쓴 수: C# " + (s.pendingDraws - s.pending.rng) + " · JS " + (L.rng - s.pending.rng));
                    s.pending = null;
                }
                if (L.fn.StartsWith("$", StringComparison.Ordinal)) { rep.Harness++; s.db = ApplyAfter(s.db, L.after); continue; }
                if (!ported(L.fn))
                {
                    rep.Skipped++;
                    int c; rep.SkippedByFn.TryGetValue(L.fn, out c); rep.SkippedByFn[L.fn] = c + 1;
                    s.db = ApplyAfter(s.db, L.after);
                    continue;
                }
                rep.Compared++;
                // 난수 자리 맞추기
                if (s.draws > L.rng) { s.rand = new Mulberry32(unchecked((int)Fnv(L.scn))); s.draws = 0; }
                while (s.draws < L.rng) { s.rand.Next(); s.draws++; }
                var before = s.db.DeepClone();
                var now = L.now;
                var sc = s;
                var x = new MetaCtx(md, (JObject)s.db, () => now, () => { sc.draws++; return sc.rand.Next(); });
                var curId = L.cur == null || L.cur.Type == JTokenType.Null ? null : (string)L.cur;
                x.Cur = x.UserById(curId);
                string got, err = null;
                try
                {
                    var r = MetaApi.Call(x, L.fn, L.target, (JArray)L.args.DeepClone());
                    got = r == null || r.Type == JTokenType.Undefined ? null : JsJson.Stringify(r);
                }
                catch (Exception e) { got = null; err = e.GetType().Name + ": " + e.Message; }
                var want = L.hasResult ? JsJson.Stringify(L.result) : null;
                var wantDb = ApplyAfter(before, L.after);
                string why = null;
                if (err != null) why = "threw " + err;
                else if (got != want) why = "result\n    C#: " + Cut(got) + "\n    JS: " + Cut(want);
                else
                {
                    var a = JsJson.Stringify(x.Db);
                    var b = JsJson.Stringify(wantDb);
                    if (a != b) why = "db\n    " + FirstDiff(a, b);
                }
                if (why != null) { Fail(rep, maxFails, L, why); s.db = wantDb; continue; }
                s.db = x.Db;
                rep.Same++;
                int k; rep.SameByFn.TryGetValue(L.fn, out k); rep.SameByFn[L.fn] = k + 1;
                s.pending = L; s.pendingDraws = s.draws;
            }
            return rep;
        }

        static void Fail(Report rep, int maxFails, MetaLine L, string why)
        {
            rep.FailCount++;
            if (rep.Same > 0 && rep.Fails.Count >= maxFails) return;
            if (rep.Fails.Count >= maxFails) return;
            rep.Fails.Add(L.scn + " #" + L.i + " " + L.fn + " target=" + L.target + " args=" + Cut(JsJson.Stringify(L.args)) + ": " + why);
        }

        static string Cut(string s) { return s == null ? "(undefined)" : s.Length > 400 ? s.Substring(0, 400) + "…" : s; }

        static string FirstDiff(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length), i = 0;
            while (i < n && a[i] == b[i]) i++;
            int from = Math.Max(0, i - 160);
            return "at " + i + "\n    C#: …" + a.Substring(from, Math.Min(320, a.Length - from)) + "\n    JS: …" + b.Substring(from, Math.Min(320, b.Length - from));
        }
    }
}
