using System;
using System.Collections.Generic;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.Rng;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Online
{
    // server/bots/brain.js (2026-12-01) — 서버 봇의 생각. Node는 봇마다 일꾼 프로세스를 띄워 vm 문맥에 G를 다시 세웠다.
    //   C#은 판(Match)이 인스턴스라 나누는 것이 없어, 서버가 작업 스레드(우선순위 낮음)에서 이 함수를 바로 부른다.
    //   공정하게: 받는 것은 사람과 같은 "내가 볼 판"(ServerMatch.MView의 JSON — 판 소식의 view)뿐이다. 상대 손패 · 덱 · 뒷면 마법은 모른다.
    //   그 판으로 Core 상태(Match)를 세우고 컴퓨터 '어려움'(AiHard.AiPrepHard)을 돌린다.
    //   상대 손패 · 덱 자리에는 상대 깃발의 기본 덱에서 뽑은 카드를 채운다(장수만 맞춤 — 어려움은 상대 손패를 장수로만 본다).
    //   옮기지 않은 것: 펼쳐 보기(brain.js botPrepRoll — BOTS.deep.roll · rollSims). 어려움 그대로 둔다(QUIRKS 서버 절 — Node의 잰 값도 어려움과 차이가 오차 안).
    public static class ServerBot
    {
        // brain.js가 적는 수 하나: { fn, v } 또는 { fn, uid, host }(장착) · { fn, host }(전장 소각) — 전장 자리는 둘 때마다 바뀌므로 카드 uid로
        public sealed class Act
        {
            public string fn;
            public List<int?> v;     // actPlace [uid, null] · actCrystal · actBurnHand [uid] · actMove [from, to] · actShuffle []
            public int? uid, host;

            public JObject ToJson()
            {
                var o = new JObject { ["fn"] = fn };
                if (v != null) { var a = new JArray(); foreach (var x in v) a.Add(x.HasValue ? new JValue(x.Value) : JValue.CreateNull()); o["v"] = a; }
                if (fn == "actEquip") o["uid"] = uid.HasValue ? new JValue(uid.Value) : JValue.CreateNull();
                if (fn == "actEquip" || fn == "actBurnField") o["host"] = host.HasValue ? new JValue(host.Value) : JValue.CreateNull();
                return o;
            }
        }

        // botPrep의 답 { acts, order, stop } — stop: 결과를 미리 알 수 없는 수(셔플 · 계략 마법)에서 멈췄다 → 그 수를 둔 뒤 새 판으로 다시 묻는다
        public sealed class Plan
        {
            public List<Act> acts = new List<Act>();
            public List<int> order;
            public bool stop;
            public string why;
        }

        // botCoin의 답 { k, p, n, uid, idx } — idx null = 넘어가기
        public sealed class Coin
        {
            public string k;
            public int p, n, uid;
            public int? idx;
        }

        sealed class Stop : Exception { public Stop() : base("bot stop") { } }

        // botSetup(v, me, myDeck, seed): 판 소식의 view로 Core 판을 세운다. me의 덱은 내 덱의 카드에서, 상대 덱 · 손패는 상대 깃발 기본 덱에서 뽑아 채운다
        public static Match Setup(GameData D, JObject v, int me, IDictionary<string, int> myDeck, long seed)
        {
            Func<double> rnd = new Mulberry32(JsMath.ToInt32(seed)).Next;
            var reg = new OrderedMap<int, CardInst>();
            var vp = v["players"] as JArray ?? new JArray();
            var P = new Player[vp.Count];
            for (int i = 0; i < vp.Count; i++)
            {
                var q = (JObject)vp[i].DeepClone();
                int n = q["deckN"] != null && q["deckN"].Type == JTokenType.Integer ? (int)q["deckN"] : 0;   // js-ok: JSON 정수 칸
                q.Remove("deckN"); q.Remove("ether");
                int idx = q["idx"] != null && q["idx"].Type == JTokenType.Integer ? (int)q["idx"] : i;   // js-ok: JSON 정수 칸
                List<string> pool;
                if (idx == me) pool = PickFrom(myDeck) ?? new List<string>();
                else
                {
                    string g = q["group"] != null && q["group"].Type == JTokenType.String ? (string)q["group"] : null;
                    OrderedMap<string, int> st = null;
                    if (g != null) D.STARTER_DECKS.TryGetValue(g, out st);
                    pool = PickFrom(st) ?? PickFrom(myDeck) ?? new List<string>();
                }
                var deck = new JArray();
                for (int k = 0; k < n; k++) { int j = JsMath.FloorInt(rnd() * pool.Count); if (j < pool.Count) deck.Add(pool[j]); }   // .filter(Boolean) — 빈 pool이면 undefined가 빠진다
                q["deck"] = deck;
                if (idx != me)
                {
                    var hand = q["hand"] as JArray ?? new JArray();
                    var nh = new JArray();
                    foreach (var x in hand)
                    {
                        if (x is JObject xo && xo["id"] != null && xo["id"].Type == JTokenType.String && ((string)xo["id"]).Length > 0) { nh.Add(xo); continue; }
                        int j = JsMath.FloorInt(rnd() * pool.Count);
                        var o = new JObject { ["uid"] = x is JObject xu ? xu["uid"] : null };
                        if (j < pool.Count) o["id"] = pool[j];
                        nh.Add(o);
                    }
                    q["hand"] = nh;
                    var field = q["field"] as JArray ?? new JArray();
                    var nf = new JArray();
                    foreach (var x in field) nf.Add(x == null || x.Type == JTokenType.Null || (x is JObject fo && JsTruthy(fo["hid"])) ? JValue.CreateNull() : x);
                    q["field"] = nf;
                }
                q["isAI"] = true; q["ai"] = "hard";
                var p = Player.Read(q, new At("bot view", "players[" + i + "]"));
                if (p.hand == null) p.hand = new List<CardInst>();
                if (p.field == null) p.field = new List<CardInst>();
                foreach (var it in p.hand) if (it != null) reg[it.uid] = it;
                foreach (var it in p.field) if (it != null) reg[it.uid] = it;
                P[i] = p;
            }
            var kills = new[] { 0, 0 };
            if (v["kills"] is JArray ka) for (int i = 0; i < 2 && i < ka.Count; i++) kills[i] = ka[i].Type == JTokenType.Integer ? (int)ka[i] : 0;   // js-ok: JSON 정수 칸
            var rules = ReadRules(v["rules"]);
            return new Match
            {
                D = D, rand = rnd, mode = "bot", turn = Int(v["turn"]), attacker = Int(v["attacker"]), phase = v["phase"] != null && v["phase"].Type == JTokenType.String ? (string)v["phase"] : null,
                uid = Int(v["uid"]), reg = reg, players = P, rules = rules, cfg = new MatchCfg { mode = "bot", headless = true, rules = rules },
                broken = new List<string>(), kills = kills, leave = new OrderedMap<int, string>(), reason = "", winner = null,
            };
        }

        // botPrep(v, me, myDeck, deep, seed): 어려움으로 이번 준비 단계의 수를 생각한다(판은 버린다)
        public static Plan Prep(GameData D, JObject v, int me, IDictionary<string, int> myDeck, long seed)
        {
            var m = Setup(D, v, me, myDeck, seed);
            var plan = new Plan();
            if (MatchFlow.PrepIdx(m) != me) { plan.why = "not my prep"; return plan; }
            var p = m.players[me];
            m.actTap = (q, fn, a, host) =>
            {
                if (q == null || q.idx != me) return;
                if (fn == "settleUpkeep") { if (plan.order == null) plan.order = q.field.FindAll(x => x != null).ConvertAll(x => x.uid); return; }   // 유지비 정산 전 전장 순서
                CardInst hit = null;
                if (fn == "actPlace") m.reg.TryGetValue(IntArg(a, 0), out hit);
                var act = new Act { fn = fn };
                if (fn == "actEquip") { act.uid = IntArg(a, 0); act.host = host; }
                else if (fn == "actBurnField") act.host = host;
                else if (fn == "actPlace") act.v = new List<int?> { IntArg(a, 0), null };
                else if (fn == "actShuffle") act.v = new List<int?>();
                else if (fn == "actMove") act.v = new List<int?> { IntArg(a, 0), IntArg(a, 1) };
                else act.v = new List<int?> { IntArg(a, 0) };
                plan.acts.Add(act);
                if (fn == "actShuffle" || (hit != null && Engine.C(D, hit).type == "hand")) { plan.stop = true; throw new Stop(); }
            };
            try { AiHard.AiPrepHard(m, p, AiHard.HARD.sims); }
            catch (Stop) { }
            finally { m.actTap = null; }
            if (plan.stop) plan.order = null;
            return plan;
        }

        // botMull(v, me): 돌려보낼 손패 uid — aiMulliganHard와 같은 기준(판은 바꾸지 않는다)
        public static List<int> Mull(GameData D, JObject v, int me)
        {
            var m = Setup(D, v, me, null, 1);
            var p = m.players[me];
            int low = 0; foreach (var it in p.hand) if (Engine.C(D, it).lv <= 3) low++;
            var back = p.hand.FindAll(it => Engine.C(D, it).lv >= AiHard.HARD.mullLv);
            if (low >= 4) back = p.hand.FindAll(it => Engine.C(D, it).lv >= 7);
            return back.ConvertAll(it => it.uid);
        }

        // botCoin(v, me, cb, done): 전투 중 코인 다시 던지기 — 판 소식의 전투(시드 · 시작 판 · 지금까지 받은 다시 던지기)로 전투를 굴려
        //   아직 정하지 않은 다음 결정 자리를 찾는다(두 쪽 모두 — 앞선 교전의 상대 결정을 기다려야 차례가 맞다). 없으면 null.
        //   고르는 법은 컴퓨터와 같다(값이 가장 큰 손해 코인, 값이 0 이하면 넘어가기)
        public static Coin NextCoin(GameData D, JObject v, int me, JObject cb, ICollection<string> done)
        {
            var g = Setup(D, v, me, null, 1);
            var startJ = cb["start"] as JArray ?? new JArray();
            var P = new Player[startJ.Count];
            for (int i = 0; i < P.Length; i++) P[i] = MatchFlow.CloneForCombat(Player.Read(startJ[i], new At("bot combat", "start[" + i + "]")));
            var over = new OrderedMap<string, bool>();
            if (cb["over"] is JObject ov) foreach (var pr in ov.Properties()) over[pr.Name] = pr.Value.Type == JTokenType.Boolean && (bool)pr.Value;
            var rules = ReadRules(cb["rules"]);
            int turn = Int(cb["turn"]);
            var rec = new List<Step>();
            var X = Engine.Ctx(D, P, Int(cb["attacker"]), turn, rec, new CtxOpts { seed = Num(cb["seed"]), over = over, rules = rules, crules = Engine.SetCombatRules(g.rules), gameRand = g.GRand });
            Engine.RunCombatCore(X);
            Engine.ResetRng(X);
            var vp = v["players"] as JArray;
            foreach (var z in rec)
            {
                var c = z.fx != null ? z.fx.coin : null; if (c == null) continue;
                foreach (var who in new[] { "a", "d" })
                {
                    int pi = who == "a" ? c.pa : c.pd;
                    if (who == "d" && c.keptD) continue;
                    double eth = vp != null && pi >= 0 && pi < vp.Count && vp[pi] is JObject pv && pv["ether"] != null ? Num(pv["ether"]) : double.NaN;
                    string k = turn + ":" + c.n + ":" + who;
                    if (done != null && done.Contains(k)) continue;
                    var groups = Engine.CoinGroups(X, who == "a" ? c.coinsA : c.coinsD);
                    var tails = new List<int>();
                    for (int i = 0; i < groups.Count; i++) if (MatchFlow.CoinBad(groups[i], who) && groups[i].p > 0 && groups[i].p < 1) tails.Add(i);
                    if (tails.Count == 0 || !(eth >= 1)) continue;   // 사람 기기도 이 자리에서는 묻지 않는다
                    Func<int, double> worth = i =>
                    {
                        var o = groups[i]; int sg = MatchFlow.CoinNeg(o, who) ? -1 : 1; double s = 0;
                        foreach (var q in o.parts) s += sg * q.v + (sg * q.v > 0 ? Pref(who, q.st) : 0);
                        return s;
                    };
                    var sorted = new List<int>(tails);
                    JsSort.Stable(sorted, (x, y) => Math.Sign(worth(y) - worth(x)));
                    int best = sorted[0];
                    return new Coin { k = k, p = pi, n = c.n, uid = who == "a" ? c.a : c.d, idx = worth(best) > 0 ? groups[best].g : (int?)null };
                }
            }
            return null;
        }

        // 고르는 값에 더하는 몫: 공격 쪽은 공격 > 체력, 방어 쪽은 방어 = 체력
        static double Pref(string who, string st)
        {
            if (who == "a") return st == "a" ? 2 : st == "h" ? 1 : 0;
            return st == "d" ? 2 : st == "h" ? 2 : 0;
        }

        // pickFrom(cards): 장수만큼 펼친 카드 id(for…in 차례) — 비면 null
        static List<string> PickFrom(IEnumerable<KeyValuePair<string, int>> cards)
        {
            if (cards == null) return null;
            var xs = new List<string>();
            foreach (var kv in cards) for (int k = 0; k < kv.Value; k++) xs.Add(kv.Key);
            return xs.Count > 0 ? xs : null;
        }

        // 판 규칙 JSON(MatchRules canon) → MatchRules
        public static MatchRules ReadRules(JToken t)
        {
            var r = new MatchRules();
            var o = t as JObject; if (o == null) return r;
            r.defAll = OptInt(o["defAll"]); r.hpAll = OptInt(o["hpAll"]); r.coinMul = OptInt(o["coinMul"]); r.lifeTide = OptInt(o["lifeTide"]); r.handSize = OptInt(o["handSize"]);
            r.noHeal = OptBool(o["noHeal"]); r.freeItem = OptBool(o["freeItem"]); r.noSpell = OptBool(o["noSpell"]);
            r.name = o["name"] != null && o["name"].Type == JTokenType.String ? (string)o["name"] : null;
            r.text = o["text"] != null && o["text"].Type == JTokenType.String ? (string)o["text"] : null;
            return r;
        }

        static int? OptInt(JToken t) { return t != null && t.Type == JTokenType.Integer ? (int)t : (int?)null; }   // js-ok: JSON 정수 칸
        static bool? OptBool(JToken t) { return t != null && t.Type == JTokenType.Boolean ? (bool)t : (bool?)null; }
        static int Int(JToken t) { return t != null && t.Type == JTokenType.Integer ? (int)t : 0; }   // js-ok: JSON 정수 칸
        static double Num(JToken t) { return t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double)t : double.NaN; }
        static bool JsTruthy(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined) return false;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) { double d = (double)t; return d != 0 && !double.IsNaN(d); }
            if (t.Type == JTokenType.String) return ((string)t).Length > 0;
            return true;
        }
        static int IntArg(object[] a, int i) { return a != null && i < a.Length && a[i] is int x ? x : -1; }
    }
}
