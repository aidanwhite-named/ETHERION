using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Online;
using Etherion.Core.State;

namespace Etherion.Parity
{
    // 정답 묶음 online 한 줄(tools/oracle/record.js runOnline):
    //   { id, key: "<hex>", p0, p1, log: [수], views: [{ after, who, view }], result }
    //   views는 진짜 server/matchwork.js에 log.slice(0, after + 1)을 주고(try: null) 받은 mView(0) · mView(1) — after는 -1, 1, 2, …, log 길이 − 1
    //   (0은 없다 — 두 멀리건은 함께 들어간다). result는 마지막 after의 out.result.
    //   R29: C#에는 물음(key · p0 · p1 · log)만 주고 views · result는 뒤에 견준다.
    //   logs(서버 계획 Task 16 — smoke만 다시 뽑음, 큰 묶음에는 없을 수 있다): [{ after, log }] — 같은 자리의 out.log(G.log 판 기록 글 [{ text, cls }])
    public sealed class GoldenOnline
    {
        public string id, key;
        public SideCfg p0, p1;
        public List<ServerMove> log = new List<ServerMove>();
        public List<(int after, int who, string view)> views = new List<(int, int, string)>();   // view = 원문(canon)
        public string result;                                                                    // 답(원문)
        public List<(int after, string log)> logs;                                               // 판 기록 글(원문) — 없으면 null
        // 판 기록 글에 나온 카드 가운데 진짜 서버(wording 끔)와 C# 데이터(wording 켬)의 글(c.text)이 다른 것 { id: wording 끔 글 }
        public OrderedMap<string, string> textOff = new OrderedMap<string, string>();

        public byte[] Key { get { return Convert.FromHexString(key); } }

        public static GoldenOnline Read(string line)
        {
            var g = new GoldenOnline();
            foreach (var (k, s, e) in RawJson.Members(line, 0))
            {
                var raw = line.Substring(s, e - s);
                switch (k)
                {
                    case "id": g.id = (string)StrictJson.Parse(raw); break;
                    case "key": g.key = (string)StrictJson.Parse(raw); break;
                    case "p0": g.p0 = GoldenMatch.Side((OrderedMap<string, object>)StrictJson.Parse(raw)); break;
                    case "p1": g.p1 = GoldenMatch.Side((OrderedMap<string, object>)StrictJson.Parse(raw)); break;
                    case "log": foreach (var x in (List<object>)StrictJson.Parse(raw)) g.log.Add(Move((OrderedMap<string, object>)x)); break;
                    case "result": g.result = raw; break;
                    case "textOff":
                        foreach (var kv in (OrderedMap<string, object>)StrictJson.Parse(raw)) g.textOff[kv.Key] = (string)kv.Value;
                        break;
                    case "logs":
                        g.logs = new List<(int, string)>();
                        foreach (var (ls, le) in RawJson.Elements(line, s))
                        {
                            int after = int.MinValue; string lg = null;
                            foreach (var (lk, a, b) in RawJson.Members(line, ls))
                            {
                                var lr = line.Substring(a, b - a);
                                if (lk == "after") after = GoldenMatch.Int(StrictJson.Parse(lr), "after");
                                else if (lk == "log") lg = lr;
                                else throw new InvalidDataException("online logs: unknown key " + lk);
                            }
                            if (after == int.MinValue || lg == null) throw new InvalidDataException("online logs: missing after/log");
                            g.logs.Add((after, lg));
                        }
                        break;
                    case "views":
                        foreach (var (vs, ve) in RawJson.Elements(line, s))
                        {
                            int after = int.MinValue, who = -1; string view = null;
                            foreach (var (vk, a, b) in RawJson.Members(line, vs))
                            {
                                var vr = line.Substring(a, b - a);
                                if (vk == "after") after = GoldenMatch.Int(StrictJson.Parse(vr), "after");
                                else if (vk == "who") who = GoldenMatch.Int(StrictJson.Parse(vr), "who");
                                else if (vk == "view") view = vr;
                                else throw new InvalidDataException("online views: unknown key " + vk);
                            }
                            if (after == int.MinValue || who < 0 || view == null) throw new InvalidDataException("online views: missing after/who/view");
                            g.views.Add((after, who, view));
                        }
                        break;
                    default: throw new InvalidDataException("online line: unknown key " + k);
                }
            }
            if (g.id == null || g.key == null || g.p0 == null || g.p1 == null || g.result == null) throw new InvalidDataException("online line: missing id/key/p0/p1/result");
            return g;
        }

        // 정답 log의 수 하나(기록기 playMatch가 쌓은 꼴 — t · p · u · fn · a · turn · n · uid · idx). 모르는 열쇠는 던진다(정답 묶음이 망가짐)
        public static ServerMove Move(OrderedMap<string, object> o)
        {
            var m = new ServerMove();
            foreach (var kv in o)
            {
                switch (kv.Key)
                {
                    case "t": m.t = (string)kv.Value; break;
                    case "fn": m.fn = (string)kv.Value; break;
                    case "p": m.p = GoldenMatch.Int(kv.Value, "p"); break;
                    case "turn": m.turn = GoldenMatch.Int(kv.Value, "turn"); break;
                    case "n": m.n = GoldenMatch.Int(kv.Value, "n"); break;
                    case "uid": m.uid = GoldenMatch.Int(kv.Value, "uid"); break;
                    case "idx": m.idx = GoldenMatch.Int(kv.Value, "idx"); break;
                    case "u": m.u = ((List<object>)kv.Value).Select(x => GoldenMatch.Int(x, "u")).ToList(); break;
                    case "a": m.a = ((List<object>)kv.Value).Select(Arg).ToList(); break;
                    default: throw new InvalidDataException("online log: unknown key " + kv.Key);
                }
            }
            return m;
        }

        // 행동 인자: 정수 · null · 정수 목록(order)
        static object Arg(object x)
        {
            if (x == null) return null;
            if (x is List<object> l) return l.Select(Arg).ToList();
            return GoldenMatch.Int(x, "a");
        }

        // after마다(views 차례) 그 앞부분의 수
        public List<ServerMove> Prefix(int after) { return log.GetRange(0, after + 1); }
    }

    // online 정답을 ServerMatch로 견준다
    public static class GoldenServer
    {
        // 판 하나: views의 after마다 ServerMatch.Replay(log 앞부분)을 한 번 — 받았는가(bad · error 없음) · 그 after의 views(0 · 1)가 같은가 ·
        //   마지막 after(= log 끝)에서 wait "over"와 result가 같은가. 처음 다른 곳의 Divergence(같으면 null)
        public static Divergence Check(GameData D, GoldenOnline g)
        {
            var key = g.Key;
            if (g.views.Count == 0) return new Divergence { step = -1, path = "views", expected = "views", actual = StepDiff.None };
            int k = 0, last = int.MinValue;
            while (k < g.views.Count)
            {
                int after = g.views[k].after;
                if (after <= last) return new Divergence { step = after, path = "views[" + k + "].after", expected = "> " + last, actual = after.ToString() };
                last = after;
                var sm = ServerMatch.Replay(D, key, g.p0, g.p1, g.Prefix(after));
                if (sm.Bad != null || sm.Error != null)
                    return new Divergence { step = after, path = "after " + after, expected = "accepted (views)", actual = "bad " + sm.Bad + " · why " + sm.Why + " · error " + sm.Error };
                for (; k < g.views.Count && g.views[k].after == after; k++)
                {
                    var (_, who, want) = g.views[k];
                    var got = Canon.Write(sm.ViewFor(who));
                    var d = StepDiff.Inside(after, "after " + after + " · who " + who + " · view", want, got);
                    if (d != null) return d;
                }
                if (g.logs != null)
                {
                    int li = g.logs.FindIndex(x => x.after == after);
                    if (li < 0) return new Divergence { step = after, path = "logs", expected = "log at after " + after, actual = StepDiff.None };
                    var d = StepDiff.Inside(after, "after " + after + " · log", g.logs[li].log, LogCanon(WordingOff(D, g, sm.Log)));
                    if (d != null) return d;
                }
                if (after == g.log.Count - 1)
                {
                    if (sm.Wait != "over") return new Divergence { step = after, path = "after " + after + " · wait", expected = "over", actual = sm.Wait ?? "<null>" };
                    var d = StepDiff.Inside(after, "result", g.result, sm.Result == null ? "null" : Canon.Write(sm.Result));
                    if (d != null) return d;
                }
            }
            if (last != g.log.Count - 1) return new Divergence { step = last, path = "views", expected = "last after " + (g.log.Count - 1), actual = last.ToString() };
            return null;
        }

        // C# 데이터의 카드 글(wording 켬)을 진짜 서버의 글(wording 끔 — textOff)로 바꿔 읽는다(QUIRKS 서버 절: C# 서버는 화면과 같은 글을 보낸다)
        public static List<(string text, string cls)> WordingOff(GameData D, GoldenOnline g, List<(string text, string cls)> log)
        {
            if (log == null || g.textOff.Count == 0) return log;
            var pairs = new List<(string on, string off)>();
            foreach (var kv in g.textOff) { CardDef c; if (D.CARDS.TryGetValue(kv.Key, out c) && !string.IsNullOrEmpty(c.text)) pairs.Add((c.text, kv.Value)); }
            pairs.Sort((x, y) => y.on.Length.CompareTo(x.on.Length));
            var r = new List<(string text, string cls)>(log.Count);
            foreach (var (text, cls) in log) { var t = text; foreach (var (on, off) in pairs) t = t.Replace(on, off); r.Add((t, cls)); }
            return r;
        }

        // out.log의 원문(canon): [{ cls, text }]
        public static string LogCanon(List<(string text, string cls)> log)
        {
            if (log == null) return "null";
            var l = new List<ICanon>(log.Count);
            foreach (var (text, cls) in log) l.Add(new LogLine { text = text, cls = cls });
            return Canon.WriteValue(l);
        }

        sealed class LogLine : ICanon
        {
            public string text, cls;
            public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("cls", cls); w.Prop("text", text); w.EndObject(); }
        }

        // 파일의 모든 판(threads > 1이면 판 여럿을 함께 — 판끼리 나누는 상태가 없다). 실패는 id 차례로
        public static Report Run(GameData D, string file, int threads)
        {
            var r = new Report { file = file, golden = GoldenReader.Dir + " (" + GoldenReader.Source + ")" };
            var fails = new List<(int line, string id, Divergence d)>();
            var gate = new object();
            Parallel.ForEach(GoldenReader.Lines(file), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, threads) }, x =>
            {
                var (n, text) = x;
                string id = "line " + n; Divergence d;
                try
                {
                    var g = GoldenOnline.Read(text);
                    id = g.id;
                    d = Check(D, g);
                }
                catch (Exception ex) { d = new Divergence { step = -1, path = "exception", expected = "", actual = ex.GetType().Name + ": " + ex.Message + " @ " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault(l => l.Contains("Etherion.Core.") && !l.Contains("Tests.")) }; }
                lock (gate)
                {
                    r.total++;
                    if (d == null) r.passed++;
                    else { r.failedCount++; fails.Add((n, id, d)); }
                }
            });
            foreach (var f in fails.OrderBy(f => f.line).Take(Report.Keep)) r.failed.Add((f.id, f.d));
            return r;
        }
    }
}
