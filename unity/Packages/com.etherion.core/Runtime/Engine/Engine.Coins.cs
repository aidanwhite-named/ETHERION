using System;
using System.Collections.Generic;
using System.Text;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 205–280 (기준 커밋 b7deed93): 맞붙을 때 던지는 코인 — coinDefs · applyCoins · clashCoins · coinGroups · coinLogText
    public static partial class Engine
    {
        // 207
        public const int COIN_MAX = 5;

        // 208–221 coinDefs(it): 카드 코인 + 아이템 코인(heads null = 아직 안 던짐). g = 동전 번호
        public static List<CoinState> CoinDefs(GameData D, CardInst it)
        {
            var c = C(D, it); var im = ItemOf(D, it); var o = new List<CoinState>();
            var pm = PinModesOf(D, it); var to = im != null ? im.to : null;
            if (!(im != null && im.set != null) && c.co != null)
                foreach (var cd in c.co)
                    if (pm.Get(cd.stat) != "L" && !(to != null && to.Has(cd.stat)))
                        for (int i = 0; i < cd.n; i++) o.Add(new CoinState { st = cd.stat, v = cd.v, heads = JsNullable<bool>.Null, src = "u" });
            if (it.item.HasValue && it.item.Value != null)
            {
                var ico = D.CARDS[it.item.Value.id].co;   // 아이템 카드의 co(아이템 정의 item.co가 아니다)
                if (ico != null) foreach (var cd in ico) if (pm.Get(cd.stat) != "L") for (int i = 0; i < cd.n; i++) o.Add(new CoinState { st = cd.stat, v = cd.v, heads = JsNullable<bool>.Null, src = "i" });
            }
            var nth = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var k in o) { int n; nth.TryGetValue(k.st, out n); n++; nth[k.st] = n; k.g = (n - 1) % COIN_MAX; }
            return o;
        }

        // 223–242 applyCoins(u, coins): 이전 코인 몫을 빼고 이번 몫을 더한다. 실제로 붙은 몫을 돌려준다
        public static Stats ApplyCoins(CombatCtx X, CardInst u, List<ClashCoin> coins)
        {
            var old = u.t.cb ?? new Stats(); var nb = new Stats();
            int mul = X.CRULES != null && X.CRULES.coinMul.HasValue && X.CRULES.coinMul.Value != 0 ? X.CRULES.coinMul.Value : 1;
            foreach (var k in coins) if (k.heads) SetSt(nb, k.st, St(nb, k.st) + k.v * mul);
            var delta = new Stats { a = nb.a - old.a, d = nb.d - old.d, h = nb.h - old.h };
            var b = new Stats { a = u.t.a, d = u.t.d, h = u.t.h };
            u.t.a = u.t.a + delta.a;
            if (u.t.@lock && delta.d < 0) delta.d = Math.Max(delta.d, -Math.Max(0, old.d));
            u.t.d += delta.d;
            u.t.h = u.t.h + delta.h;
            ApplyFloor(u);
            var got = new Stats { a = u.t.a - b.a, d = u.t.d - b.d, h = u.t.h - b.h };
            u.t.cb = new Stats { a = old.a + got.a, d = old.d + got.d, h = old.h + got.h };
            u.t.coins = CoinsOf(coins);
            if (u.t.alive && HpLeft(u) <= 0) { u.t.alive = false; u.t.coinDeath = true; }
            return got;
        }

        // t.coins = coins — JS는 같은 객체를 넣는다. 그 뒤로 이 객체들은 바뀌지 않으므로(engine.js 1–863) 같은 값의 상태 코인으로 옮긴다
        static List<CoinState> CoinsOf(List<ClashCoin> coins)
        {
            var o = new List<CoinState>();
            foreach (var k in coins)
            {
                if (k.kept.HasValue) throw new InvalidOperationException("engine.js:239 applyCoins — kept coin applied (t.coins would carry 'kept')");
                o.Add(new CoinState { st = k.st, v = k.v, src = k.src, g = k.g, heads = k.heads, p = k.p, clean = k.clean, fate = k.fate, jam = k.jam });
            }
            return o;
        }

        // 247–267 clashCoins(X, u, keep): 동전(g)마다 한 번 던진다. keep(방어 쪽)이면 이 전투에서 정해진 코인 그대로
        public static List<ClashCoin> ClashCoins(CombatCtx X, CardInst u, bool keep)
        {
            var fix = keep && X.defFix != null ? X.defFix : null;
            List<ClashCoin> fixed_;
            if (fix != null && fix.TryGetValue(u.uid, out fixed_) && fixed_ != null)
            {
                var r = new List<ClashCoin>();
                foreach (var k in fixed_) { var c = k.Copy(); c.kept = true; r.Add(c); }
                return r;
            }
            var defs = CoinDefs(X.D, u);
            var face = new Dictionary<int, bool>(); var sum = new Dictionary<int, int>();
            foreach (var k in defs) { int s; sum.TryGetValue(k.g, out s); sum[k.g] = s + k.v; }
            var o = new List<ClashCoin>();
            bool noCoin = u.t.noCoin, fate = u.t.fate == true, jam = u.t.jam == true;
            foreach (var k in defs)
            {
                if (!face.ContainsKey(k.g))
                {
                    bool heads = noCoin ? false : Flip(X);
                    var key = X.clashN + ":" + u.uid + ":" + k.g;
                    bool ov;
                    if (X.over != null && X.over.TryGetValue(key, out ov) && !noCoin) heads = ov;
                    if (fate && !noCoin) heads = sum[k.g] > 0;
                    if (jam && !noCoin) heads = sum[k.g] < 0;
                    face[k.g] = heads;
                }
                double p = noCoin ? 0 : jam ? (sum[k.g] < 0 ? 1 : 0) : fate ? (sum[k.g] > 0 ? 1 : 0) : X.D.RULES.coinP;
                o.Add(new ClashCoin { st = k.st, v = k.v, src = k.src, g = k.g, heads = face[k.g], p = p, clean = noCoin, fate = (fate || jam) && !noCoin, jam = jam && !noCoin });
            }
            if (fix != null && o.Count > 0)
            {
                var cp = new List<ClashCoin>();
                foreach (var k in o) cp.Add(k.Copy());
                fix[u.uid] = cp;
            }
            return o;
        }

        // 270–275 coinGroups(cs): 동전 단위 [{ g, heads, p, parts: [{ st, v }] }]
        public static List<CoinGroup> CoinGroups(CombatCtx X, List<ClashCoin> cs)
        {
            var o = new List<CoinGroup>(); var at = new Dictionary<int, int>();
            if (cs != null) foreach (var k in cs)
            {
                int g = k.g;   // k.g != null ? k.g : out.length — 맞붙음 코인에는 g가 늘 있다
                int i;
                if (!at.TryGetValue(g, out i)) { i = o.Count; at[g] = i; o.Add(new CoinGroup { g = g, heads = k.heads, p = k.p, parts = new List<CoinPart>() }); }
                var ps = o[i].parts; CoinPart same = null;
                foreach (var x in ps) if (x.st == k.st) { same = x; break; }
                if (same != null) same.v += k.v; else ps.Add(new CoinPart { st = k.st, v = k.v });
            }
            JsSort.Stable(o, (x, y) => x.g - y.g);
            return o;
        }

        // 276–279 coinLogText(cs)
        public static string CoinLogText(CombatCtx X, List<ClashCoin> cs)
        {
            if (cs.Count == 0) return "없음";
            var parts = new List<string>();
            foreach (var o in CoinGroups(X, cs))
            {
                if (!o.heads) { parts.Add("뒷면"); continue; }
                var sb = new StringBuilder();
                foreach (var k in o.parts) sb.Append(X.D.T.STAT_KO[k.st].Substring(0, 1)).Append(CardFns.SgnNum(k.v));
                parts.Add(sb.ToString());
            }
            return string.Join(" ", parts);
        }
    }

    // coinGroups의 동전 하나
    public sealed class CoinGroup
    {
        public int g;
        public bool heads;
        public double p;
        public List<CoinPart> parts;
    }

    public sealed class CoinPart
    {
        public string st;
        public int v;
    }
}
