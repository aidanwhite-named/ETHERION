using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Parity
{
    // 정답 사건 하나: 열쇠 → 원문 값(state · steps는 답, 나머지는 물음)
    public sealed class GoldenEv
    {
        public string raw;
        public OrderedMap<string, string> members = new OrderedMap<string, string>();
        public string t;

        public object Q(string k) { return members.ContainsKey(k) ? StrictJson.Parse(members[k]) : null; }
    }

    // 물음만 남긴 사람 쪽 수(R29: GoldenMoves는 state · steps · result를 보지 않는다)
    //   짠 판(set crafted — tools/oracle/crafted.js)만: act의 ok: false(둘 수 없는 수 — refused) · look(가린 마법을 묻는 자리) · surrender(나가기)
    public sealed class GoldenMove
    {
        public string t, fn;
        public int who = -1, p = -1, turn, n, uid, idx;
        public List<object> a;
        public List<int> u, hand;
        public bool refused;
    }

    public sealed class GoldenMatch
    {
        public string id, set;
        public long seed;
        public bool verify;
        public SideCfg p0, p1;
        public MatchRules rules;    // 판 규칙(짠 판만 — 정답 묶음의 판은 늘 없다: startMatch 850 rules: cfg.rules || {})
        public List<GoldenEv> timeline = new List<GoldenEv>();
        public string result;       // 답(원문)

        public static GoldenMatch Read(string line)
        {
            var g = new GoldenMatch();
            foreach (var (k, s, e) in RawJson.Members(line, 0))
            {
                var raw = line.Substring(s, e - s);
                switch (k)
                {
                    case "id": g.id = (string)StrictJson.Parse(raw); break;
                    case "set": g.set = (string)StrictJson.Parse(raw); break;
                    case "seed": g.seed = Long((double)StrictJson.Parse(raw), "seed"); break;
                    case "verify": g.verify = (bool)StrictJson.Parse(raw); break;
                    case "p0": g.p0 = Side((OrderedMap<string, object>)StrictJson.Parse(raw)); break;
                    case "p1": g.p1 = Side((OrderedMap<string, object>)StrictJson.Parse(raw)); break;
                    case "rules": g.rules = Rules((OrderedMap<string, object>)StrictJson.Parse(raw)); break;
                    case "result": g.result = raw; break;
                    case "timeline":
                        foreach (var (es, ee) in RawJson.Elements(line, s))
                        {
                            var ev = new GoldenEv { raw = line.Substring(es, ee - es) };
                            foreach (var (ek, vs, ve) in RawJson.Members(line, es)) ev.members[ek] = line.Substring(vs, ve - vs);
                            ev.t = (string)ev.Q("t");
                            g.timeline.Add(ev);
                        }
                        break;
                    default: throw new InvalidDataException("matches line: unknown key " + k);
                }
            }
            return g;
        }

        public static SideCfg Side(OrderedMap<string, object> o)
        {
            var cards = new OrderedMap<string, int>();
            foreach (List<object> pair in (List<object>)o["cards"]) cards[(string)pair[0]] = Int(pair[1], "cards");
            return new SideCfg
            {
                name = (string)o["name"], group = (string)o["group"], cards = cards, isAI = (bool)o["isAI"],
                ai = o["ai"] == null ? JsNullable<string>.Null : JsNullable<string>.Of((string)o["ai"]),
            };
        }

        // 원정 판 규칙(expedition.js matchCfg — { 규칙, name, text }). 모르는 열쇠는 던진다
        public static MatchRules Rules(OrderedMap<string, object> o)
        {
            var r = new MatchRules();
            foreach (var kv in o)
            {
                switch (kv.Key)
                {
                    case "defAll": r.defAll = Int(kv.Value, "rules.defAll"); break;
                    case "hpAll": r.hpAll = Int(kv.Value, "rules.hpAll"); break;
                    case "coinMul": r.coinMul = Int(kv.Value, "rules.coinMul"); break;
                    case "lifeTide": r.lifeTide = Int(kv.Value, "rules.lifeTide"); break;
                    case "handSize": r.handSize = Int(kv.Value, "rules.handSize"); break;
                    case "noHeal": r.noHeal = (bool)kv.Value; break;
                    case "freeItem": r.freeItem = (bool)kv.Value; break;
                    case "noSpell": r.noSpell = (bool)kv.Value; break;
                    case "name": r.name = (string)kv.Value; break;
                    case "text": r.text = (string)kv.Value; break;
                    default: throw new InvalidDataException("matches line: unknown rules key " + kv.Key);
                }
            }
            return r;
        }

        public static int Int(object v, string what)
        {
            var d = (double)v;
            if (d != Math.Floor(d)) throw new InvalidDataException(what + " is not an integer");
            return JsMath.ToInt32(d);
        }

        static long Long(double d, string what)
        {
            if (d != Math.Floor(d) || d < 0 || d > 4294967295.0) throw new InvalidDataException(what + " is not a uint32");
            return (long)d;   // js-ok: 위에서 정수 · 범위를 보았다
        }

        // 기록기 playMatch의 cfg(tools/oracle/record.js 161) — replay · replayAll은 JS가 [](봇이 사람 쪽을 둔다)이지만 C#은 GoldenMoves가 둔다
        public MatchCfg Cfg()
        {
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = verify, p0 = p0.Clone(), p1 = p1.Clone(), rules = rules?.Clone() };
        }

        // 사람 쪽 수만(record.js scriptDeciders와 같은 거름)
        public List<GoldenMove> Moves()
        {
            Func<int, bool> human = i => (i == 0 ? p0 : p1).isAI != true;
            var q = new List<GoldenMove>();
            foreach (var e in timeline)
            {
                var m = new GoldenMove { t = e.t };
                if (e.t == "mull" || e.t == "act" || e.t == "order" || e.t == "ready" || e.t == "look" || e.t == "surrender")
                {
                    m.who = Int(e.Q("who"), "who");
                    if (!human(m.who)) continue;
                    if (e.t == "mull") m.u = ((List<object>)e.Q("u")).Select(x => Int(x, "u")).ToList();
                    if (e.t == "order") m.hand = ((List<object>)e.Q("hand")).Select(x => Int(x, "hand")).ToList();
                    if (e.t == "act")
                    {
                        m.fn = (string)e.Q("fn"); m.a = (List<object>)e.Q("a");
                        if (e.members.ContainsKey("ok")) { if ((bool)e.Q("ok")) throw new InvalidDataException("act ok: true is never written"); m.refused = true; }
                    }
                    q.Add(m);
                }
                else if (e.t == "coin")
                {
                    m.p = Int(e.Q("p"), "p");
                    if (!human(m.p)) continue;
                    m.turn = Int(e.Q("turn"), "turn"); m.n = Int(e.Q("n"), "n"); m.uid = Int(e.Q("uid"), "uid"); m.idx = Int(e.Q("idx"), "idx");
                    q.Add(m);
                }
            }
            return q;
        }
    }
}
