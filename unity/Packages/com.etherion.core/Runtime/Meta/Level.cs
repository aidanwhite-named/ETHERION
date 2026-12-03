using System;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/level.js (기준 커밋 b7deed93) — LEVEL 표 셈 · 경험치(Store.xp · level · addXp) · addGold 감싸기(조각 수입 = 경험치).
    //   LEVEL.table은 meta.json(LEVEL.build()가 만든 값). 화면 LevelUI · fmtNum은 옮기지 않는다(서버에서는 아무 일도 안 함).
    public static class Level
    {
        // LEVEL.noXp = /^(판매|거래)/ — 이 이유로 들어온 조각은 경험치가 아니다
        public static bool NoXp(string why) { return why.StartsWith("판매", StringComparison.Ordinal) || why.StartsWith("거래", StringComparison.Ordinal); }

        // LEVEL.noXp.test(why || "")
        public static bool NoXp(JToken why) { return NoXp(Js.Truthy(why) ? Js.Str(why) : ""); }

        // LEVEL.of(xp): 누적 경험치 → 레벨(1 ~ max)
        public static int Of(MetaData md, double xp)
        {
            var t = md.LevelTable;
            int lo = 1, hi = md.LevelMax;
            while (lo < hi) { int m = (lo + hi + 1) >> 1; if (xp >= t[m]) lo = m; else hi = m - 1; }
            return lo;
        }

        // LEVEL.need(L)
        public static double Need(MetaData md, int L) { return L >= md.LevelMax ? 0 : md.LevelTable[L + 1] - md.LevelTable[L]; }

        // LEVEL.info(xp) → { xp, lv, top, need, into, left, p }
        public static JObject Info(MetaData md, double xpArg)
        {
            var xp = Math.Max(0, Math.Floor(double.IsNaN(xpArg) ? 0 : xpArg));
            int lv = Of(md, xp);
            bool top = lv >= md.LevelMax;
            var need = top ? 0 : Need(md, lv);
            var into = xp - md.LevelTable[lv];
            return new JObject { ["xp"] = Js.N(xp), ["lv"] = lv, ["top"] = top, ["need"] = Js.N(need), ["into"] = Js.N(into), ["left"] = Js.N(top ? 0 : need - into), ["p"] = Js.N(top ? 1 : into / need) };
        }
    }

    public static partial class Store
    {
        // xp(u): 레벨 전 계정은 장부의 수입으로 처음 값을 채운다
        public static double Xp(MetaCtx x, JObject u)
        {
            u = U(x, u);
            if (u == null) return 0;
            if (Js.IsNullish(Js.Get(u, "xp")))
            {
                JToken s = Js.N(0);
                var ledger = Js.Get(u, "ledger");
                var arr = Js.Truthy(ledger) ? ledger as JArray : new JArray();
                if (arr == null) throw new JsError("TypeError: (u.ledger || []).reduce is not a function");
                double sum = 0;
                foreach (var r in arr)
                {
                    var rn = Js.Get(r, "n");
                    if (Js.Num(rn) > 0 && !Level.NoXp(Js.Get(r, "why"))) sum += Js.Num(rn);
                }
                u["xp"] = Js.N(sum);
            }
            return Js.Num(u["xp"]);
        }

        public static int LevelOf(MetaCtx x, JObject u) { return Level.Of(x.MD, Xp(x, u)); }

        // addXp(u, n, why) → { n, why, before, after, lvBefore, lv, up } | null
        public static JObject AddXp(MetaCtx x, JObject u, double nArg, JToken why)
        {
            u = U(x, u);
            var n = JsMath.Round(nArg);
            if (u == null || !(n > 0)) return null;
            var before = Xp(x, u);
            int lvBefore = Level.Of(x.MD, before);
            u["xp"] = Js.N(before + n);
            int lv = Level.Of(x.MD, before + n);
            return new JObject { ["n"] = Js.N(n), ["why"] = Js.Truthy(why) ? why.DeepClone() : "", ["before"] = Js.N(before), ["after"] = Js.N(before + n), ["lvBefore"] = lvBefore, ["lv"] = lv, ["up"] = lv - lvBefore };
        }

        // Store.addGold(level.js가 감싼 것): 수입(+)이고 noXp가 아니면 경험치를 먼저 더한 뒤 지갑 · 장부
        public static JToken AddGold(MetaCtx x, JObject u, JToken n, JToken why)
        {
            u = U(x, u);
            if (u != null && Js.Num(n) > 0 && !Level.NoXp(why)) AddXp(x, u, Js.Num(n), why);
            return AddGold0(x, u, n, why);
        }

        public static JToken AddGold(MetaCtx x, JObject u, double n, string why) { return AddGold(x, u, Js.N(n), (JToken)why); }
    }
}
