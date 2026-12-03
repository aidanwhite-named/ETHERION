using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 1122–1134 · 1151–1164 (기준 커밋 b7deed93): 기록 다시 두기(서버 검산 · 다시보기) — replayMull · replayPrep · replayCoins.
    //   기록(cfg.replay · cfg.replayAll)의 줄을 REPLAY_ACTS(본디 행동 — 다시 기록하지 않는다)로 그대로 둔다.
    //   C# vlog는 줄마다 p(누구의 수인가)를 붙인다(QUIRKS 의도한 차이) — 멀리건 · 준비의 줄은 p가 이 플레이어일 때만 먹는다.
    public static partial class MatchFlow
    {
        // 1122–1125 replayMull(p): 기록의 맨 앞이 멀리건이면 그대로(핸드에 있는 uid만)
        //   C#은 그 줄의 p가 이 플레이어일 때만(두 사람 기록 — JS 기록은 0번뿐이라 p가 없다)
        public static void ReplayMull(Match m, Player p)
        {
            var L = m.cfg.replay;
            if (L == null || L.Count == 0) return;
            var e = L[0];
            if (e != null && e.t == "mull" && (e.p == null || e.p == p.idx))
            {
                L.RemoveAt(0);
                if (e.u != null && e.u.Count > 0) Mulligan(m, p, e.u.FindAll(x => p.hand.Exists(it => it.uid == x)));
            }
        }

        // 1126–1134 replayPrep(p): 기록한 수를 준비 완료까지 그대로(REPLAY_ACTS — 다시 기록하지 않는다). 기록이 끝나면 false.
        //   C#은 { fn: "order" }(핸드 순서)도 둔다 — JS game.js는 모르는 fn이라 건너뛰고 server/matchwork.js가 둔다(QUIRKS 의도한 차이).
        //   C#은 p가 다른 플레이어인 act · ready 줄을 먹지 않고 멈춘다(false) — 어긋난 기록을 남의 수로 두지 않는다(replayMull과 같고,
        //   server/matchwork.js 38의 e.p !== p.idx). p가 없는 줄(JS 기록 — 0번뿐)은 이 플레이어의 것으로 본다.
        public static bool ReplayPrep(Match m, Player p)
        {
            var L = m.cfg.replay;
            while (L != null && L.Count > 0)
            {
                var e = L[0];
                if (e != null && (e.t == "act" || e.t == "ready") && e.p != null && e.p != p.idx) return false;
                L.RemoveAt(0);
                if (e == null) continue;
                if (e.t == "ready") return true;
                if (e.t != "act" || e.a == null) continue;
                if (e.fn == "order") { var hand = e.a.Count > 0 ? IntList(e.a[0]) : null; if (hand != null) ReorderRaw(m, p, hand); continue; }
                ReplayAct(m, p, e.fn, e.a);
            }
            return false;
        }

        // REPLAY_ACTS[fn](p, ...a.slice(0, 3)) — 정수가 아닌 값은 둘 수 없는 수로 본다(C#의 행동은 정수 · null만 받는다).
        //   server/matchwork.js 46–47(Online.ServerMatch.ReplayPrep)도 이것으로 둔다
        internal static bool ReplayAct(Match m, Player p, string fn, List<object> a)
        {
            int?[] x = new int?[3]; bool[] ok = new bool[3];
            for (int i = 0; i < 3; i++) ok[i] = ArgOf(a, i, out x[i]);
            switch (fn)
            {
                case "actPlace": return ok[0] && ok[1] && x[0] != null && ActPlaceRaw(m, p, x[0].Value, x[1]);
                case "actEquip": return ok[0] && ok[1] && x[0] != null && x[1] != null && ActEquipRaw(m, p, x[0].Value, x[1].Value);
                case "actCrystal": return ok[0] && x[0] != null && ActCrystalRaw(m, p, x[0].Value);
                case "actBurnHand": return ok[0] && x[0] != null && ActBurnHandRaw(m, p, x[0].Value);
                case "actBurnField": return ok[0] && x[0] != null && ActBurnFieldRaw(m, p, x[0].Value);
                case "actMove": return ok[0] && ok[1] && x[0] != null && x[1] != null && ActMoveRaw(m, p, x[0].Value, x[1].Value);
                case "actShuffle": return ActShuffleRaw(m, p);
            }
            return false;   // REPLAY_ACTS에 없는 fn
        }

        // a[i]: 없으면 · null이면 null(참), 정수면 그 값(참), 그 밖은 거짓
        static bool ArgOf(List<object> a, int i, out int? v)
        {
            v = null;
            if (i >= a.Count || a[i] == null) return true;
            int n;
            if (!IntOf(a[i], out n)) return false;
            v = n;
            return true;
        }

        // 값 x가 정수 n인 JS 수인가(=== · SameValueZero로 정수와 같을 수 있는 값) — int · long · 정수 값 double. 글 · 참거짓 · 소수 · null은 아니다
        internal static bool IntOf(object x, out int n)
        {
            n = 0;
            switch (x)
            {
                case int i: n = i; return true;
                case long l when l >= int.MinValue && l <= int.MaxValue: n = JsMath.ToInt32(l); return true;
                case double d when d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue: n = JsMath.ToInt32(d); return true;
            }
            return false;
        }

        // 정수 목록(order의 a[0]) — 아니면 null
        static List<int> IntList(object o)
        {
            if (o is List<int> li) return new List<int>(li);
            if (!(o is System.Collections.IList xs)) return null;
            var r = new List<int>();
            foreach (var x in xs)
            {
                int? v;
                if (x == null || !ArgOf(new List<object> { x }, 0, out v) || v == null) return null;
                r.Add(v.Value);
            }
            return r;
        }

        // 1151–1164 replayCoins(rec, X, run, over): 기록한 코인 다시 던지기(이번 턴 것)를 같은 결과로 — 한 줄마다 전투를 다시 돌린다.
        //   같은 맞붙음 · 같은 유닛은 한 번만(done). 에테르가 1 아래면 건너뛴다.
        internal static (List<Step> rec, CombatCtx X) ReplayCoins(Match m, List<VlogEntry> entries, List<Step> rec, CombatCtx X, Func<(List<Step> rec, CombatCtx X)> run, OrderedMap<string, bool> over)
        {
            var done = new HashSet<string>(StringComparer.Ordinal);
            if (entries == null) return (rec, X);
            foreach (var e in entries)
            {
                if (e == null || e.t != "coin" || e.turn != m.turn) continue;
                var st = rec.Find(z => z.fx.coin != null && z.fx.coin.n == e.n); if (st == null) continue;
                var c = st.fx.coin;
                var side = e.uid == c.a && e.p == c.pa ? c.coinsA : e.uid == c.d && e.p == c.pd ? c.coinsD : null; if (side == null) continue;
                var k = e.n + ":" + e.uid; if (done.Contains(k)) continue;
                var gr = Engine.CoinGroups(X, side).Find(o => o.g == e.idx); var P = e.p != null ? Pl(m, e.p.Value) : null;
                if (gr == null || P == null || Ether(m, P) < 1) continue;
                done.Add(k);
                over[e.n + ":" + e.uid + ":" + e.idx] = ReflipRand(m, e.n.Value, e.uid.Value, e.idx.Value) < gr.p; P.spent = P0(P.spent) + 1;
                (rec, X) = run();
            }
            return (rec, X);
        }
    }
}
