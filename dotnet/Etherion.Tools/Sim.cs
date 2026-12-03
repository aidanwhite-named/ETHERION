using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Parity;
using Newtonsoft.Json.Linq;

namespace Etherion.Tools
{
    // sim <판 수> <A> <B> [normal|hard] [--seed s] [--jobs n] — tools/balance/rr.js(기준 커밋 b7deed93)의 기본 기능을 옮긴 것:
    //   두 덱을 컴퓨터끼리 playHeadless로 두고 A(0번)의 승수를 센다(rr.js worker: p0 = A, p1 = B, 둘 다 isAI · 같은 수준).
    //   rr.js는 깃발 81쌍을 다 돌고 Math.random 판이지만, 여기는 두 덱 하나 · 판마다 정해진 시드(판 k = s + k)다.
    public static class Sim
    {
        sealed class Deck { public string name, group; public OrderedMap<string, int> cards; }

        public static int Run(string[] a, TextWriter o)
        {
            var pos = new List<string>(); int seed0 = 1, jobs = Environment.ProcessorCount;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == "--seed") seed0 = Program.IntArg(a, ref i, "--seed", 0);
                else if (a[i] == "--jobs") jobs = Program.IntArg(a, ref i, "--jobs", 1);
                else if (a[i].StartsWith("--", StringComparison.Ordinal)) throw new Program.UsageException("sim: 모르는 인자 " + a[i]);
                else pos.Add(a[i]);
            }
            if (pos.Count < 3 || pos.Count > 4) throw new Program.UsageException("sim: <판 수> <A> <B> [normal|hard]");
            int n;
            if (!int.TryParse(pos[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 1) throw new Program.UsageException("sim: 판 수 " + pos[0] + "가 1 이상의 정수가 아니다");
            var level = pos.Count == 4 ? pos[3] : "normal";
            if (level != "normal" && level != "hard") throw new Program.UsageException("sim: 수준은 normal | hard (" + level + ")");

            var D = GameData.Load(RepoPaths.DataDir);
            var A = DeckOf(D, pos[1]); var B = DeckOf(D, pos[2]);
            o.WriteLine(string.Format(CultureInfo.InvariantCulture, "sim {0} · A = {1} ({2} {3}장) · B = {4} ({5} {6}장) · 둘 다 {7} · seeds {8}..{9} · jobs {10}",
                n, A.name, A.group, A.cards.Sum(kv => kv.Value), B.name, B.group, B.cards.Sum(kv => kv.Value), level, seed0, (long)seed0 + n - 1, jobs));
            var sw = Stopwatch.StartNew();
            int wa = 0, wb = 0, draw = 0; long turns = 0;
            Par.Ordered(Enumerable.Range(0, n), jobs, k =>
            {
                var cfg = new MatchCfg
                {
                    mode = "ai", speed = 0, headless = true, seed = (long)seed0 + k, verify = true,
                    p0 = Side("A", A, level), p1 = Side("B", B, level),
                };
                var m = Headless.Play(D, cfg, Ai(level), Ai(level));
                return (m.winner, m.turn);
            }, r =>
            {
                if (r.winner == 0) wa++; else if (r.winner == 1) wb++; else draw++;
                turns += r.turn;
            });
            sw.Stop();
            o.WriteLine(string.Format(CultureInfo.InvariantCulture, "wins A {0} · B {1} · draw {2} · games {3} · A {4:0.0}% · avg turns {5:0.0} · {6:0.0} s",
                wa, wb, draw, n, 100.0 * wa / n, (double)turns / n, sw.Elapsed.TotalSeconds));
            return 0;
        }

        static IMoveSource Ai(string level) { return level == "hard" ? (IMoveSource)new AiHard() : new AiNormal(); }

        static SideCfg Side(string name, Deck d, string level)
        {
            return new SideCfg { name = name, group = d.group, cards = JsonCopy.IntMap(d.cards), isAI = true, ai = JsNullable<string>.Of(level) };
        }

        // 깃발 → STARTER_DECKS · 깃발:elite → HARD_DECKS · 그 밖 → 덱 JSON 파일([[id, n], …]) — 깃발은 장수가 가장 많은 깃발(같으면 manifest 차례로 앞)
        static Deck DeckOf(GameData D, string arg)
        {
            var groups = D.Manifest.groups;
            if (groups.Contains(arg)) return new Deck { name = arg, group = arg, cards = D.STARTER_DECKS[arg] };
            if (arg.EndsWith(":elite", StringComparison.Ordinal) && groups.Contains(arg.Substring(0, arg.Length - 6)))
            {
                var g = arg.Substring(0, arg.Length - 6);
                return new Deck { name = arg, group = g, cards = D.HARD_DECKS[g] };
            }
            if (!File.Exists(arg)) throw new Program.UsageException("sim: " + arg + "는 깃발(" + string.Join(" ", groups) + ") · 깃발:elite · 덱 JSON 파일이 아니다");
            var cards = new OrderedMap<string, int>();
            JArray arr;
            try { arr = JArray.Parse(File.ReadAllText(arg)); }
            catch (Exception e) { throw new Program.UsageException("sim: " + arg + ": 덱 JSON([[id, n], …])이 아니다 — " + e.Message); }
            foreach (var t in arr)
            {
                if (!(t is JArray p) || p.Count != 2 || p[0].Type != JTokenType.String || p[1].Type != JTokenType.Integer) throw new Program.UsageException("sim: " + arg + ": 덱의 원소는 [id, n]");
                var id = (string)p[0]; int c;
                var raw = ((IFormattable)p[1]).ToString(null, CultureInfo.InvariantCulture);   // 현재 문화권의 마이너스 기호(U+2212 등)를 타지 않게
                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out c) || c <= 0)   // int를 넘는 수(OverflowException 대신) · 0 이하
                    throw new Program.UsageException("sim: " + arg + ": 카드 " + id + "의 장수 " + raw + "가 1 이상의 int가 아니다");
                if (!D.CARDS.ContainsKey(id)) throw new Program.UsageException("sim: " + arg + ": 모르는 카드 " + id);
                if (cards.ContainsKey(id)) throw new Program.UsageException("sim: " + arg + ": 카드 " + id + "가 두 번 나온다");
                cards[id] = c;
            }
            var by = groups.Select(g => (g, n: cards.Where(kv => D.CARDS[kv.Key].group == g).Sum(kv => kv.Value))).ToList();
            var best = by.OrderByDescending(x => x.n).First();   // OrderBy는 안정 정렬 — 같으면 manifest 차례
            if (best.n == 0) throw new Program.UsageException("sim: " + arg + ": 깃발 카드가 없어 깃발을 정할 수 없다");
            return new Deck { name = Path.GetFileName(arg), group = best.g, cards = cards };
        }
    }
}
