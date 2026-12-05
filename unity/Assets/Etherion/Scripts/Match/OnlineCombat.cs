using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 10: 서버가 갖는 판의 전투 — 서버가 준 전투 시작 그림(start) · 전투 시드 · 정해진 다시 던지기(over)로 이 기기가 같은 전투를 그린다
    //   (웹 runCombat의 G.cfg.srv 길 · server/matchwork.js mCombat과 같은 셈 — 공개된 전장만으로 계산된다).
    //   다시 던지기의 결과(앞면인가)는 서버가 정한다: 내 것은 coin 요청의 답, 상대 것은 판 소식(ev)으로 와서 Apply로 넣고 다시 돈다.
    //   묻지 않는다(Pending 늘 null) — 코인 창이 OnlineSession에 직접 보낸다(OnlineCoins).
    public sealed class OnlineCombat : ICombat
    {
        readonly GameData D;
        readonly Player[] start;
        readonly long seed;
        readonly MatchRules rules;
        readonly OrderedMap<string, bool> over = new OrderedMap<string, bool>();
        readonly List<VlogEntry> flips = new List<VlogEntry>();
        List<Step> rec;

        public readonly int Turn, Attacker;
        public IReadOnlyList<Step> Steps { get { return rec; } }
        public IReadOnlyList<VlogEntry> Flips { get { return flips; } }
        public CoinAsk Pending { get { return null; } }
        public int PendingPlayer { get { return -1; } }
        public Player PendingP { get { return null; } }
        public Snap End { get { return rec.Count > 0 ? rec[rec.Count - 1].snap : null; } }

        // c: 판 소식의 combat { seed, start, over, turn, attacker, rules }
        public OnlineCombat(GameData D, JObject c)
        {
            this.D = D;
            seed = (long)(double)c["seed"];
            Turn = (int)c["turn"]; Attacker = (int)c["attacker"];
            rules = OnlineView.Rules(c["rules"] as JObject);
            start = OnlineView.Players(D, (JArray)c["start"]);
            if (c["over"] is JObject o) foreach (var p in o.Properties()) over[p.Name] = (bool)p.Value;
            Run();
        }

        // 다시 던진 동전 하나(n번 맞붙음 · 그 유닛 · 동전 묶음 g)와 서버가 정한 면. 이미 넣은 것이면 거짓
        public bool Apply(int n, int uid, int g, bool heads)
        {
            string key = n + ":" + uid + ":" + g;
            if (over.ContainsKey(key)) return false;
            int p = -1;
            var st = rec.Find(z => z.fx != null && z.fx.coin != null && z.fx.coin.n == n);
            if (st != null) p = st.fx.coin.a == uid ? st.fx.coin.pa : st.fx.coin.d == uid ? st.fx.coin.pd : -1;
            over[key] = heads;
            flips.Add(new VlogEntry { t = "coin", turn = Turn, n = n, p = p, uid = uid, idx = g });
            Run();
            return true;
        }

        void Run()
        {
            var r = new List<Step>();
            var P = new Player[start.Length];
            for (int i = 0; i < P.Length; i++) P[i] = MatchFlow.CloneForCombat(start[i]);
            var X = Engine.Ctx(D, P, Attacker, Turn, r, new CtxOpts { seed = seed, over = over, rules = rules, crules = Engine.SetCombatRules(rules), gameRand = () => .5 });
            Engine.RunCombatCore(X);
            Engine.ResetRng(X);
            rec = r;
        }
    }
}
