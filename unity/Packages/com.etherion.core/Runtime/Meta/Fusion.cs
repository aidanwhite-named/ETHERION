using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/fusion.js (기준 커밋 b7deed93) — 승화(고급 3장 → 레어) · 운명의 구슬(orbs · addOrbs).
    //   RARE_FUSE · ORB는 meta.json 표. fuseRare는 quests.js가 감싼다(성공이면 questEvent { k: "upgrade" }) — 감싼 것은 Quests.cs FuseRare.
    public static partial class Store
    {
        // orbs(u): 유한한 양수면 내림, 아니면 0
        public static double Orbs(MetaCtx x, JObject u)
        {
            u = U(x, u);
            var n = u == null ? double.NaN : Js.Num(Js.Get(u, "orbs"));
            return !double.IsNaN(n) && !double.IsInfinity(n) && n > 0 ? Math.Floor(n) : 0;
        }

        // addOrbs(u, n, why): 장부에 { at, n: 0, orbs: n, why }
        public static double AddOrbs(MetaCtx x, JObject u, double nArg, string why)
        {
            u = U(x, u);
            var n = Math.Truncate(double.IsNaN(nArg) ? 0 : nArg);
            if (u == null || n == 0) return Orbs(x, u);
            u["orbs"] = Js.N(Math.Max(0, Orbs(x, u) + n));
            LedgerOf(u).Add(new JObject { ["at"] = Js.N(x.Now()), ["n"] = 0, ["orbs"] = Js.N(n), ["why"] = string.IsNullOrEmpty(why) ? Js.Str(x.MD.T("ORB")["name"]) : why });
            return Js.NumOf(u["orbs"]);
        }

        sealed class Odd
        {
            public string id, grade;
            public double w, p, score;
            public bool full;
            public JObject ToJ() { return new JObject { ["id"] = id, ["grade"] = grade, ["w"] = Js.N(w), ["full"] = full, ["score"] = Js.N(score), ["p"] = Js.N(p) }; }
        }

        // rareFuseOdds(baseId, u, orb) → [{ id, grade, w, full, score, p }] (p 큰 차례 · 점수 낮은 차례 · id 차례)
        static List<Odd> RareFuseOdds(MetaCtx x, string baseId, JObject u, bool orb)
        {
            var res = new List<Odd>();
            var b = x.MD.Card(baseId);
            if (b == null) return res;
            var RF = x.MD.T("RARE_FUSE");
            string to = Js.Str(RF["to"]);
            bool all = u != null && AllCards(x, u);
            Func<CardDef, bool> full = c => u != null && !all && OwnedCount(x, u, c.id) >= CardFns.MaxCopiesOf(x.D, c);
            Func<CardDef, double> score = c => Etherion.Core.Ai.Grades.CardScore(x.D, c);
            var rares = new List<CardDef>();
            var uniq = new List<CardDef>();
            foreach (var c in x.MD.CardListJs)
            {
                if (c.group != b.group || c.retired || c.@base != null) continue;
                var g = Pilgrim.GradeOf(x, c);
                if (g == to) rares.Add(c);
                if (g == "unique") uniq.Add(c);
            }
            if (!orb)
            {
                double bse = Js.Num(RF["base"]), pw = Js.Num(RF["power"]);
                var adj = RF["adj"];
                foreach (var c in rares)
                {
                    var s = Math.Max(1, score(c) - bse);
                    bool f = full(c);
                    var a = Js.Num(Js.Get(adj, c.id));
                    res.Add(new Odd { id = c.id, grade = to, w = f ? 0 : Math.Pow(s, -pw) * (a != 0 && !double.IsNaN(a) ? a : 1), full = f, score = score(c) });
                }
            }
            else
            {
                var sc = new List<double>();
                foreach (var c in rares) sc.Add(score(c));
                JsSort.Stable(sc, (p, q) => p < q ? -1 : p > q ? 1 : 0);
                double mid = sc.Count > 0 ? sc[(sc.Count - 1) / 2] : 0;
                var good = new List<CardDef>();
                foreach (var c in rares) if ((score(c) >= mid && score(c) > sc[0]) || sc[0] == sc[sc.Count - 1]) good.Add(c);
                int gA = 0, uA = 0;
                foreach (var c in good) if (!full(c)) gA++;
                foreach (var c in uniq) if (!full(c)) uA++;
                double ou = Js.Num(x.MD.T("ORB")["unique"]);
                double pu = uA > 0 ? (gA > 0 ? ou : 1) : 0;
                foreach (var c in good) { bool f = full(c); res.Add(new Odd { id = c.id, grade = to, w = f ? 0 : (1 - pu) / gA, full = f, score = score(c) }); }
                foreach (var c in uniq) { bool f = full(c); res.Add(new Odd { id = c.id, grade = "unique", w = f ? 0 : pu / uA, full = f, score = score(c) }); }
            }
            double sum = 0;
            foreach (var o in res) sum += o.w;
            foreach (var o in res) o.p = sum != 0 && !double.IsNaN(sum) ? o.w / sum : 0;
            // localeCompare: 카드 id는 모두 대문자 ASCII · 숫자 · '-'라 ICU 차례 = 글자 번호 차례(QUIRKS)
            JsSort.Stable(res, (a, c) =>
            {
                var d = c.p - a.p;
                if (d != 0 && !double.IsNaN(d)) return d < 0 ? -1 : 1;
                d = a.score - c.score;
                if (d != 0 && !double.IsNaN(d)) return d < 0 ? -1 : 1;
                return string.CompareOrdinal(a.id, c.id);
            });
            return res;
        }

        // fuseCheck(u, baseId, orb) → { base, free, orb, odds?, ok, msg?, needOrb? } (odds는 C# 목록으로 따로)
        static JObject FuseCheck(MetaCtx x, JObject u, JToken baseArg, bool orb, out List<Odd> odds)
        {
            odds = null;
            u = U(x, u);
            var RF = x.MD.T("RARE_FUSE");
            var b = IsCardId(x, baseArg) ? x.MD.Card((string)baseArg) : null;
            if (u == null || b == null || b.@base != null || Pilgrim.GradeOf(x, b) != Js.Str(RF["from"])) return Fail("승화는 고급 카드 3장으로 합니다.");
            if (b.retired) return Fail("「" + b.name + "」은 레거시 카드라 승화할 수 없습니다.");
            var free = UpgradeFree(x, u, b.id);
            var r = new JObject { ["base"] = b.id, ["free"] = Js.N(free), ["orb"] = orb };
            Func<string, JObject> no = m => { r["ok"] = false; r["msg"] = m; return r; };
            if (AllCards(x, u)) return no("관리자 · 필멸자는 모든 카드를 이미 쓸 수 있습니다.");
            if (!OwnsGroup(x, u, b.group)) return no(x.MD.Group(b.group).name + " 깃발이 없습니다.");
            odds = RareFuseOdds(x, b.id, u, orb);
            r["odds"] = new JArray();   // 자리만(돌려줄 때 지운다)
            if (odds.Count == 0) return no("이 깃발에는 나올 카드가 없습니다.");
            bool any = false;
            foreach (var o in odds) if (o.w > 0) any = true;
            if (!any) return no(orb ? "운명의 구슬로 나올 카드를 모두 최대 장수만큼 가지고 있습니다." : "이 깃발의 레어 카드를 모두 최대 장수만큼 가지고 있습니다.");
            var cost = Js.Num(RF["cost"]);
            if (free < cost)
            {
                var have = ColNum(u, b.id);
                return no("「" + b.name + "」 " + JsMath.NumberToString(cost) + "장이 필요합니다. (가진 " + JsMath.NumberToString(have) + "장"
                    + (have > free ? " 가운데 덱 · 초안에 든 " + JsMath.NumberToString(have - free) + "장은 쓸 수 없음" : "") + ")");
            }
            if (orb && Orbs(x, u) < 1)
            {
                r["ok"] = false; r["needOrb"] = true;
                r["msg"] = Js.Str(x.MD.T("ORB")["name"]) + "이 없습니다. (문양 맞추기에서 낮은 확률로 얻습니다)";
                return r;
            }
            r["ok"] = true;
            return r;
        }

        // fuseRare(u, baseId, orb) — 감싸기 전
        internal static JObject FuseRare0(MetaCtx x, JObject u, JToken baseArg, JToken orbArg)
        {
            u = U(x, u);
            bool orb = Js.IsTrue(orbArg) || (Js.IsNumber(orbArg) && Js.NumOf(orbArg) == 1) || (Js.IsString(orbArg) && (string)orbArg == "orb");
            List<Odd> odds;
            var r = FuseCheck(x, u, baseArg, orb, out odds);
            r.Remove("odds");
            if (!Js.Truthy(r["ok"])) return r;
            double tot = 0;
            foreach (var o in odds) tot += o.w;
            double xr = x.Random() * tot;
            Odd got = null;
            foreach (var o in odds) { if (o.w <= 0) continue; got = o; xr -= o.w; if (xr < 0) break; }
            var cost = Js.Num(x.MD.T("RARE_FUSE")["cost"]);
            var bid = (string)r["base"];
            var col = (JObject)u["collection"];
            var left = ColNum(u, bid) - cost;
            if (left > 0) col[bid] = Js.N(left); else col.Remove(bid);
            col[got.id] = Js.N(ColNum(u, got.id) + 1);
            if (!Js.Truthy(Js.Get(u, "fresh"))) u["fresh"] = new JObject();
            ((JObject)u["fresh"])[got.id] = Js.N(x.Now());
            if (orb) AddOrbs(x, u, -1, "승화: " + x.MD.Card(got.id).name);
            return new JObject { ["ok"] = true, ["base"] = bid, ["got"] = got.id, ["grade"] = got.grade, ["p"] = Js.N(got.p), ["orb"] = orb, ["used"] = Js.N(cost) };
        }
    }
}
