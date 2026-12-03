using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/quests.js (기준 커밋 b7deed93) — 오늘 · 주간 퀘스트, 별 자리, 업적 · 칭호, 도감, 온라인 등급(시즌), 친구 초대 체험 덱,
    //   그리고 quests.js가 감싼 Store 함수(upgradeCard · fuseRare · wheelSpin · pilgrimClaim — 성공이면 questEvent).
    //   QUEST · QUEST_DAILY · QUEST_WEEKLY · ACHIEVEMENTS · TITLES · TRIAL은 meta.json 표(수치 · 이름). 표의 함수(need · on · text · v)는
    //   JS 함수라 meta.json에 없다 — 여기 id마다 옮겼다(QuestNeed · QuestOn · QuestText · AchValue).
    //   BOOK_POOL(실행 중 메모)은 부를 때마다 새로 센다(같은 값).
    public static class Quests
    {
        // 일어난 일 하나: { k: "match", mode, won, turns, kills, group, ai, forest } · { k: "wheel" } · { k: "upgrade" } · { k: "pilFirst" }
        public sealed class Ev
        {
            public string K;
            public JToken Mode, Group, Ai;
            public bool Won, Forest;
            public double Turns, Kills;
        }

        static JToken Q(MetaCtx x) { return x.MD.T("QUEST"); }
        static JObject Fail(string m) { return new JObject { ["ok"] = false, ["msg"] = m }; }
        static bool IsStr(JToken t, string s) { return Js.IsString(t) && (string)t == s; }

        // questOk(u): 필멸자 · 관리자는 퀘스트 보상이 없다
        public static bool QuestOk(JObject u) { return u != null && !Js.Truthy(u["guest"]) && !Js.Truthy(u["admin"]); }

        // ---------- 표의 함수(id마다) ----------

        static bool QuestNeed(MetaCtx x, string id, JObject u)
        {
            switch (id)
            {
                case "pil":
                case "w_pil": return Js.Truthy(Pilgrim.P(x)["open"]);
                case "wheel": return false;
                case "w_flags":
                {
                    var o = Js.Get(u, "owned");
                    int n = 0;
                    foreach (var g in Store.KeysOf(Js.Truthy(o) ? o : new JObject())) if (Js.Truthy(Js.Get(o, g))) n++;
                    return n >= 2;
                }
                default: return true;
            }
        }

        static double QuestOn(string id, Ev ev, JObject q)
        {
            bool M = ev.K == "match";
            switch (id)
            {
                case "play": case "w_play": return M ? 1 : 0;
                case "win": case "w_win": return M && ev.Won ? 1 : 0;
                case "kill": case "w_kill": return M ? (ev.Kills != 0 && !double.IsNaN(ev.Kills) ? ev.Kills : 0) : 0;
                case "flag": return M && ev.Won && Store.StrictEq(ev.Group, q["flag"]) ? 1 : 0;
                case "pil": return M && IsStr(ev.Mode, "pil") && ev.Won ? 1 : 0;
                case "hard": case "w_hard": return M && IsStr(ev.Mode, "ai") && IsStr(ev.Ai, "hard") && ev.Won ? 1 : 0;
                case "quick": return M && ev.Won && ev.Turns <= 14 ? 1 : 0;
                case "long": return M && ev.Turns >= 20 ? 1 : 0;
                case "wheel": return ev.K == "wheel" ? 1 : 0;
                case "online": case "w_online": return M && IsStr(ev.Mode, "online") ? 1 : 0;
                case "w_pil": return ev.K == "pilFirst" ? 1 : 0;
                case "w_upgrade": return ev.K == "upgrade" ? 1 : 0;
                case "w_flags":
                {
                    if (!M || !ev.Won || !Js.Truthy(ev.Group)) return 0;
                    if (!Js.Truthy(q["seen"])) q["seen"] = new JArray();
                    var seen = (JArray)q["seen"];
                    foreach (var s in seen) if (Store.StrictEq(s, ev.Group)) return 0;
                    seen.Add(ev.Group.DeepClone());
                    return 1;
                }
                default: return 0;
            }
        }

        static string QuestTextOf(MetaCtx x, string id, JObject q)
        {
            switch (id)
            {
                case "play": return "대전 3판 마치기";
                case "win": return "대전에서 2번 이기기";
                case "kill": return "상대 유닛 15개 쓰러뜨리기";
                case "flag": { var g = x.MD.Group(Js.Str(q["flag"])); return "「" + (g != null ? g.name : Js.Str(q["flag"])) + "」 깃발로 이기기"; }
                case "pil": return "성로 순례의 관문 하나 이기기";
                case "hard": return "컴퓨터와 대전(어려움)에서 이기기";
                case "quick": return "14턴 안에 이기기";
                case "long": return "20턴 넘게 버틴 판 마치기";
                case "wheel": return "크로네아의 수레바퀴 2번 돌리기";
                case "online": return "온라인 대전 1판 마치기";
                case "w_win": return "이번 주 10번 이기기";
                case "w_play": return "이번 주 대전 20판 마치기";
                case "w_kill": return "이번 주 상대 유닛 100개 쓰러뜨리기";
                case "w_pil": return "성로 순례 첫 승 3일";
                case "w_hard": return "컴퓨터와 대전(어려움)에서 3번 이기기";
                case "w_flags": return "서로 다른 깃발 2개로 이기기";
                case "w_upgrade": return "강화 카드 1장 만들기";
                case "w_online": return "온라인 대전 3판 마치기";
                default: return null;
            }
        }

        // questDef(q): 오늘 표 → 주간 표에서 id가 같은 것
        static JObject QuestDef(MetaCtx x, JToken q)
        {
            var id = Js.Get(q, "id");
            foreach (var d in (JArray)x.MD.T("QUEST_DAILY")) if (Store.StrictEq(d["id"], id)) return (JObject)d;
            foreach (var d in (JArray)x.MD.T("QUEST_WEEKLY")) if (Store.StrictEq(d["id"], id)) return (JObject)d;
            return null;
        }

        static string QuestText(MetaCtx x, JObject q)
        {
            var d = QuestDef(x, q);
            return d != null ? QuestTextOf(x, (string)d["id"], q) : Js.Str(q["id"]);
        }

        // ---------- 업적 값 ----------

        static double AC(JObject u, string k)
        {
            var v = Js.Get(Js.Get(Js.Get(u, "ach"), "c"), k);
            var a = Js.Get(u, "ach");
            if (!Js.Truthy(a) || !Js.Truthy(Js.Get(a, "c"))) return 0;
            return Js.Truthy(v) ? Js.Num(v) : 0;
        }

        static double AchValue(MetaCtx x, string id, JObject u)
        {
            switch (id)
            {
                case "m1": case "m25": case "m100": case "m1000": return AC(u, "matches");
                case "w1": case "w10": case "w100": case "w500": return AC(u, "wins");
                case "k10": case "k200": case "k1000": case "k5000": return AC(u, "kills");
                case "quick": return AC(u, "quick");
                case "long": return AC(u, "long");
                case "h1": case "h25": case "h100": return AC(u, "hard");
                case "f2": { var a = Js.Get(u, "ach"); var f = Js.Truthy(a) ? Js.Get(a, "flags") : null; return Store.KeysOf(Js.Truthy(f) ? f : new JObject()).Count; }
                case "fac3":
                {
                    var a = Js.Get(u, "ach"); var f = Js.Truthy(a) ? Js.Get(a, "flags") : null;
                    var set = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var g in Store.KeysOf(Js.Truthy(f) ? f : new JObject())) { var gd = x.MD.Group(g); if (gd != null && !string.IsNullOrEmpty(gd.faction)) set.Add(gd.faction); }
                    return set.Count;
                }
                case "p1": case "p30": return AC(u, "pilFirst");
                case "pd1": case "pd20": return AC(u, "pilDone");
                case "u1": case "u10": return AC(u, "upgrade");
                case "c40": case "c60": case "c80": case "c100": return BookPct(x, u);
                case "o1": case "o25": return AC(u, "online");
                case "q10": case "q50": case "q200": return AC(u, "quests");
                case "s25": return AC(u, "weekFull");
                case "lv5": case "lv15": case "lv30": return Store.LevelOf(x, u);
                case "r2": case "r4": return BestTier(x, u);
                default: return double.NaN;
            }
        }

        static double TierOf(MetaCtx x, double pts)
        {
            int t = 0, i = 0;
            foreach (var tr in (JArray)Q(x)["tiers"]) { if (pts >= Js.Num(tr["pts"])) t = i; i++; }
            return t;
        }

        static double BestTier(MetaCtx x, JObject u)
        {
            var r = Js.Get(u, "rank");
            return Js.Truthy(r) ? Math.Max(Js.Num0(r, "bestTier"), TierOf(x, Js.Num0(r, "pts"))) : 0;
        }

        // ---------- 도감 ----------

        // questBookPool(g): 그 깃발의 모을 카드(강화 · 소환물 빼고), CARD_LIST 차례
        static List<CardDef> BookPool(MetaCtx x, string g)
        {
            var r = new List<CardDef>();
            foreach (var c in x.MD.CardListJs)
            {
                if (c.@base != null || c.id.StartsWith("TK-", StringComparison.Ordinal) || c.id.StartsWith("TS-", StringComparison.Ordinal) || x.MD.Group(c.group) == null) continue;
                if (c.group == g) r.Add(c);
            }
            return r;
        }

        // questBookOf(u, g) → got · max(장수, 최대 장수까지) · pct
        static void BookOf(MetaCtx x, JObject u, string g, out double got, out double max, out double pct)
        {
            var col = Js.Truthy(Js.Get(u, "collection")) ? Js.Get(u, "collection") : new JObject();
            got = 0; max = 0;
            foreach (var c in BookPool(x, g))
            {
                var kv = Js.Get(col, c.id);
                var k = Js.Truthy(kv) ? Js.Num(kv) : 0;
                int m = CardFns.MaxCopiesOf(x.D, c);
                got += Math.Min(k, m); max += m;
            }
            pct = max != 0 ? Math.Floor(got / max * 100) : 0;
        }

        static double BookPct(MetaCtx x, JObject u)
        {
            double h = 0, a = 0;
            var owned = Js.Get(u, "owned");
            foreach (var g in x.MD.GroupIds)
                if (Js.Truthy(owned) && Js.HasTruthy(owned, g)) { double got, max, pct; BookOf(x, u, g, out got, out max, out pct); h += got; a += max; }
            return a != 0 ? Math.Floor(h / a * 100) : 0;
        }

        // ---------- 고르기 ----------

        // questPick(pool, n, u, avoid): 무게대로 n개(겹치지 않게)
        static List<JObject> QuestPick(MetaCtx x, JArray pool, int n, JObject u, List<string> avoid)
        {
            var left = new List<JObject>();
            foreach (JObject d in pool)
            {
                var id = (string)d["id"];
                if (!QuestNeed(x, id, u)) continue;
                if (avoid != null && avoid.Contains(id)) continue;
                left.Add(d);
            }
            var out_ = new List<JObject>();
            while (out_.Count < n && left.Count > 0)
            {
                double tot = 0;
                foreach (var q in left) tot += Js.Num(q["w"]);
                double r = x.Random() * tot;
                int i = 0;
                for (; i < left.Count; i++) { r -= Js.Num(left[i]["w"]); if (r <= 0) break; }
                int k = Math.Min(i, left.Count - 1);
                out_.Add(left[k]); left.RemoveAt(k);
            }
            return out_;
        }

        static JObject QuestMake(MetaCtx x, JObject def, JObject u)
        {
            var q = new JObject { ["id"] = def["id"].DeepClone(), ["n"] = 0, ["goal"] = def["goal"].DeepClone(), ["gold"] = def["gold"].DeepClone(), ["done"] = false, ["got"] = false };
            if (Js.Truthy(def["flag"]))
            {
                var owned = Js.Get(u, "owned");
                var mine = new List<string>();
                foreach (var g in x.MD.GroupIds) if (Js.Truthy(owned) && Js.HasTruthy(owned, g)) mine.Add(g);
                var i = JsMath.ToInt32(Math.Floor(x.Random() * mine.Count));
                JToken f = i >= 0 && i < mine.Count ? (JToken)mine[i] : null;
                if (f == null) { var ug = u["group"]; f = Js.Truthy(ug) ? ug : (ug == null ? null : ug); }
                if (f != null) q["flag"] = f.DeepClone();
            }
            return q;
        }

        static JObject ObjOr(JObject u, string k)
        {
            var v = Js.Get(u, k);
            if (!(Js.Truthy(v) && Js.IsObjectLike(v))) u[k] = new JObject();
            return u[k] as JObject;
        }

        // questFresh(u, now): 오늘 · 이번 주 · 시즌이 바뀌었으면 새로. 칸(ach · titles · rank · book)을 채운다 → 바뀌었나
        public static bool QuestFresh(MetaCtx x, JObject u, double now = 0)
        {
            if (now == 0 || double.IsNaN(now)) now = x.Now();
            var day = Pilgrim.DayKey(x, now);
            var week = Pilgrim.WeekKey(x, now);
            var QQ = ObjOr(u, "quests");
            bool changed = false;
            var QT = Q(x);
            if (!IsStr(QQ["day"], day))
            {
                QQ["day"] = day;
                var arr = new JArray();
                foreach (var d in QuestPick(x, (JArray)x.MD.T("QUEST_DAILY"), JsMath.ToInt32(Js.Num(QT["daily"])), u, null)) arr.Add(QuestMake(x, d, u));
                QQ["daily"] = arr; QQ["reroll"] = 0; QQ["allBonus"] = false; changed = true;
            }
            if (!IsStr(QQ["week"], week))
            {
                QQ["week"] = week;
                var arr = new JArray();
                foreach (var d in QuestPick(x, (JArray)x.MD.T("QUEST_WEEKLY"), JsMath.ToInt32(Js.Num(QT["weekly"])), u, null)) arr.Add(QuestMake(x, d, u));
                QQ["weekly"] = arr; QQ["stars"] = 0; QQ["starGot"] = new JArray(); changed = true;
            }
            var A = ObjOr(u, "ach");
            if (!Js.Truthy(A["c"])) A["c"] = new JObject();
            if (!Js.Truthy(A["flags"])) A["flags"] = new JObject();
            if (!Js.Truthy(A["got"])) A["got"] = new JObject();
            if (!(Js.Get(u, "titles") is JArray)) u["titles"] = new JArray();
            var R = ObjOr(u, "rank");
            var season = Js.MonthKey(now, x.TzOffsetMs);
            if (!IsStr(R["season"], season))
            {
                if (Js.Truthy(R["season"]) && (Js.Truthy(R["w"]) || Js.Truthy(R["l"])))
                    R["prev"] = new JObject { ["season"] = R["season"].DeepClone(), ["best"] = Js.N(Math.Max(Js.Num0(R, "bestTier"), TierOf(x, Js.Num0(R, "pts")))), ["got"] = false };
                R["season"] = season; R["pts"] = 0; R["w"] = 0; R["l"] = 0; R["bestTier"] = 0;
                changed = true;
            }
            var B = ObjOr(u, "book");
            if (!(B["got"] is JArray)) B["got"] = new JArray();
            return changed;
        }

        static bool GiveTitle(JObject u, string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            var t = (JArray)u["titles"];
            foreach (var v in t) if (IsStr(v, id)) return false;
            t.Add(id);
            return true;
        }

        static JArray ListOf(JToken t) { return t as JArray ?? new JArray(); }

        // ---------- Store 함수 ----------

        // questEvent(u, ev): 퀘스트 진행 · 업적 카운터
        public static void QuestEvent(MetaCtx x, JObject u, Ev ev)
        {
            if (!QuestOk(u) || ev == null) return;
            QuestFresh(x, u);
            var QQ = (JObject)u["quests"]; var A = (JObject)u["ach"];
            var all = new List<JToken>();
            foreach (var q in ListOf(Js.Truthy(QQ["daily"]) ? QQ["daily"] : null)) all.Add(q);
            foreach (var q in ListOf(Js.Truthy(QQ["weekly"]) ? QQ["weekly"] : null)) all.Add(q);
            foreach (var qt in all)
            {
                var q = qt as JObject;
                if (q == null || Js.Truthy(q["done"])) continue;
                var d = QuestDef(x, q);
                if (d == null) continue;
                var add = QuestOn((string)d["id"], ev, q);
                if (!(add > 0)) continue;
                q["n"] = Js.N(Math.Min(Js.Num(q["goal"]), Js.Num(q["n"]) + add));
                if (Js.Num(q["n"]) >= Js.Num(q["goal"])) q["done"] = true;
            }
            var C = (JObject)A["c"];
            Action<string, double> inc = (k, n) => C[k] = Js.N(Js.Num0(C, k) + n);
            if (ev.K == "match")
            {
                inc("matches", 1);
                inc("kills", Math.Max(0, Math.Min(80, ev.Kills != 0 && !double.IsNaN(ev.Kills) ? ev.Kills : 0)));
                if (ev.Won)
                {
                    inc("wins", 1);
                    if (Js.Truthy(ev.Group) && x.MD.Group(Js.Str(ev.Group)) != null) { var F = (JObject)A["flags"]; var g = Js.Str(ev.Group); F[g] = Js.N(Js.Num0(F, g) + 1); }
                }
                if (ev.Won && IsStr(ev.Mode, "ai") && IsStr(ev.Ai, "hard")) inc("hard", 1);
                if (ev.Won && IsStr(ev.Mode, "online")) inc("online", 1);
                if (ev.Won && ev.Turns <= 12) inc("quick", 1);
                if (ev.Turns >= 30) inc("long", 1);
                if (ev.Won && IsStr(ev.Mode, "pil") && ev.Forest) inc("pilDone", 1);
            }
            if (ev.K == "upgrade") inc("upgrade", 1);
            if (ev.K == "pilFirst") inc("pilFirst", 1);
        }

        // questMatch(u, o): 판 하나 (rewards.js _settle — 서버가 확인한 판만)
        public static void QuestMatch(MetaCtx x, JObject u, JToken mode, bool won, double turns, JToken kills, JToken group, JToken ai, bool forest)
        {
            if (!QuestOk(u)) return;
            QuestEvent(x, u, new Ev { K = "match", Mode = mode, Won = won, Turns = Math.Max(0, Math.Floor(turns == 0 || double.IsNaN(turns) ? 0 : turns)), Kills = Math.Max(0, FloorOr0(kills)), Group = group, Ai = ai, Forest = forest });
        }

        static double FloorOr0(JToken t) { var v = Js.Num(t); return Math.Floor(double.IsNaN(v) ? 0 : v); }

        static JObject U(MetaCtx x, JObject u) { return u ?? x.Cur; }

        public static JObject QuestSync(MetaCtx x, JObject u)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("필멸자 · 관리자 계정은 퀘스트 보상이 없습니다.");
            QuestFresh(x, u);
            return new JObject { ["ok"] = true };
        }

        // questClaim(u, kind, i): kind "daily" | "weekly"
        public static JObject QuestClaim(MetaCtx x, JObject u, JToken kind, JToken iArg)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("받을 수 없는 계정입니다.");
            QuestFresh(x, u);
            var QQ = (JObject)u["quests"];
            bool weekly = IsStr(kind, "weekly");
            var list = weekly ? QQ["weekly"] : QQ["daily"];
            var q = Js.Truthy(list) ? Js.Get(list, JsMath.NumberToString(Math.Floor(Js.Num(iArg)))) as JObject : null;
            if (q == null) return Fail("없는 퀘스트입니다.");
            if (!Js.Truthy(q["done"])) return Fail("아직 끝내지 않은 퀘스트입니다.");
            if (Js.Truthy(q["got"])) return Fail("이미 받았습니다.");
            q["got"] = true;
            Store.AddGold(x, u, q["gold"], (JToken)("퀘스트: " + QuestText(x, q)));
            var QT = Q(x);
            var st = Js.Num(weekly ? QT["starWeekly"] : QT["starDaily"]);
            QQ["stars"] = Js.N(Js.Num0(QQ, "stars") + st);
            var C = (JObject)u["ach"]["c"];
            C["quests"] = Js.N(Js.Num0(C, "quests") + 1);
            var stars = (JArray)QT["stars"];
            if (Js.Num0(QQ, "stars") >= Js.Num(stars[stars.Count - 1]["n"]) && !Store.StrictEq(QQ["fullWeek"], QQ["week"]))
            {
                QQ["fullWeek"] = QQ["week"] == null ? null : QQ["week"].DeepClone();
                if (QQ["week"] == null) QQ.Remove("fullWeek");
                C["weekFull"] = Js.N(Js.Num0(C, "weekFull") + 1);
            }
            double spins = 0;
            if (!weekly && !Js.Truthy(QQ["allBonus"]))
            {
                bool every = true;
                foreach (var d in ListOf(QQ["daily"])) if (!Js.Truthy(Js.Get(d, "got"))) every = false;
                if (every)
                {
                    QQ["allBonus"] = true; spins = Js.Num(QT["allDailySpins"]);
                    u["spins"] = Js.N(Js.Num0(u, "spins") + spins);
                }
            }
            return new JObject { ["ok"] = true, ["gold"] = q["gold"]?.DeepClone(), ["stars"] = Js.N(st), ["spins"] = Js.N(spins) };
        }

        // questReroll(u, i): 오늘의 퀘스트 하나 바꾸기(하루 한 번, 끝내지 않은 것)
        public static JObject QuestReroll(MetaCtx x, JObject u, JToken iArg)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("바꿀 수 없는 계정입니다.");
            QuestFresh(x, u);
            var QQ = (JObject)u["quests"];
            var key = JsMath.NumberToString(Math.Floor(Js.Num(iArg)));
            var daily = QQ["daily"];
            var q = Js.Truthy(daily) ? Js.Get(daily, key) as JObject : null;
            if (q == null) return Fail("없는 퀘스트입니다.");
            if (Js.Truthy(q["done"])) return Fail("끝낸 퀘스트는 바꿀 수 없습니다.");
            if (Js.Num0(QQ, "reroll") >= Js.Num(Q(x)["rerollPerDay"])) return Fail("오늘은 이미 퀘스트를 바꿨습니다. 내일 다시 바꿀 수 있습니다.");
            var avoid = new List<string>();
            foreach (var d in (JArray)daily) avoid.Add(Js.Str(Js.Get(d, "id")));
            var picks = QuestPick(x, (JArray)x.MD.T("QUEST_DAILY"), 1, u, avoid);
            if (picks.Count == 0) return Fail("바꿀 퀘스트가 없습니다.");
            ((JArray)daily)[int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)] = QuestMake(x, picks[0], u);
            QQ["reroll"] = Js.N(Js.Num0(QQ, "reroll") + 1);
            return new JObject { ["ok"] = true };
        }

        // starClaim(u, i): 별 자리 상자
        public static JObject StarClaim(MetaCtx x, JObject u, JToken iArg)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("받을 수 없는 계정입니다.");
            QuestFresh(x, u);
            var i = Math.Floor(Js.Num(iArg));
            var QQ = (JObject)u["quests"];
            var stars = (JArray)Q(x)["stars"];
            var s = double.IsNaN(i) ? null : Js.Get(stars, JsMath.NumberToString(i)) as JObject;
            if (s == null) return Fail("없는 상자입니다.");
            var ng = new JArray();
            var seen = new List<double>();
            var sg = QQ["starGot"] as JArray;
            if (sg != null) foreach (var v in sg)
            {
                var f = Math.Floor(Js.Num(v));
                if (double.IsNaN(f) || seen.Contains(f)) continue;   // indexOf(NaN)은 −1이라 NaN은 빠진다
                seen.Add(f); ng.Add(Js.N(f));
            }
            QQ["starGot"] = ng;
            if (seen.Contains(i)) return Fail("이미 열었습니다.");
            if (Js.Num0(QQ, "stars") < Js.Num(s["n"])) return Fail("별이 " + Js.Str(s["n"]) + "개 있어야 엽니다.");
            ng.Add(Js.N(i));
            var out_ = new JObject { ["ok"] = true };
            if (Js.Truthy(s["gold"])) { Store.AddGold(x, u, s["gold"], (JToken)("별 자리 " + Js.Str(s["n"]))); out_["gold"] = s["gold"].DeepClone(); }
            if (Js.Truthy(s["spins"])) { u["spins"] = Js.N(Js.Num0(u, "spins") + Js.Num(s["spins"])); out_["spins"] = s["spins"].DeepClone(); }
            if (Js.Truthy(s["card"]))
            {
                var ct = (JObject)s["card"];
                var keys = Js.Keys(ct);
                var grade = Pilgrim.RollGrade(x, ct) ?? (keys.Count > 0 ? keys[keys.Count - 1] : null);
                var r = Pilgrim.PickCard(x, u, grade);
                out_["card"] = r["id"].DeepClone(); out_["grade"] = grade;
                if (Js.Truthy(r["gold"])) out_["gold"] = Js.N(Js.Num0(out_, "gold") + Js.Num(r["gold"]));
            }
            if (Js.Truthy(s["title"]) && GiveTitle(u, Js.Str(s["title"]))) out_["title"] = s["title"].DeepClone();
            return out_;
        }

        static JObject AchOf(MetaCtx x, string id)
        {
            foreach (JObject a in (JArray)x.MD.T("ACHIEVEMENTS")) if (IsStr(a["id"], id)) return a;
            return null;
        }

        // achClaim(u, id): 업적 받기
        public static JObject AchClaim(MetaCtx x, JObject u, JToken idArg)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("받을 수 없는 계정입니다.");
            QuestFresh(x, u);
            var id = Js.Str(idArg);
            var got = (JObject)u["ach"]["got"];
            if (Js.IsProtoName(id)) return Fail("이미 받았습니다.");   // ACH[id] · u.ach.got[id]가 물려받은 함수(참)
            var a = AchOf(x, id);
            if (a == null) return Fail("없는 업적입니다.");
            if (Js.Truthy(got[id])) return Fail("이미 받았습니다.");
            if (AchValue(x, id, u) < Js.Num(a["goal"])) return Fail("아직 이루지 못했습니다.");
            got[id] = Js.N(x.Now());
            Store.AddGold(x, u, a["gold"], (JToken)("업적: " + Js.Str(a["name"])));
            var out_ = new JObject { ["ok"] = true, ["gold"] = a["gold"].DeepClone() };
            if (Js.Truthy(a["title"]) && GiveTitle(u, Js.Str(a["title"]))) out_["title"] = a["title"].DeepClone();
            return out_;
        }

        // bookClaim(u, g, p): 도감 보상
        public static JObject BookClaim(MetaCtx x, JObject u, JToken gArg, JToken pArg)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("받을 수 없는 계정입니다.");
            QuestFresh(x, u);
            var p = Js.Num(pArg);
            JObject m = null;
            foreach (JObject b in (JArray)Q(x)["book"]) if (Js.Num(b["p"]) == p) { m = b; break; }
            var g = Js.Str(gArg);
            var gd = x.MD.Group(g);
            if (m == null || gd == null) return Fail("없는 보상입니다.");
            var key = g + ":" + Js.Str(m["p"]);
            var bg = (JArray)u["book"]["got"];
            foreach (var v in bg) if (IsStr(v, key)) return Fail("이미 받았습니다.");
            double got, max, pct;
            BookOf(x, u, g, out got, out max, out pct);
            if (pct < Js.Num(m["p"])) return Fail("아직 모으지 못했습니다.");
            bg.Add(key);
            Store.AddGold(x, u, m["gold"], (JToken)("도감: " + gd.name + " " + Js.Str(m["p"]) + "%"));
            var out_ = new JObject { ["ok"] = true, ["gold"] = m["gold"].DeepClone() };
            if (Js.Truthy(m["title"]) && GiveTitle(u, "flag:" + g)) out_["title"] = "flag:" + g;
            return out_;
        }

        // titleSet(u, id): 가진 칭호만, ""이면 떼기
        public static JObject TitleSet(MetaCtx x, JObject u, JToken idArg)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("칭호를 달 수 없는 계정입니다.");
            QuestFresh(x, u);
            var id = Js.Str(Js.Truthy(idArg) ? idArg : "");
            if (id != "")
            {
                bool has = false;
                foreach (var v in (JArray)u["titles"]) if (IsStr(v, id)) has = true;
                if (!has) return Fail("가지지 않은 칭호입니다.");
            }
            u["title"] = id != "" ? (JToken)id : JValue.CreateNull();
            return new JObject { ["ok"] = true };
        }

        // rankClaim(u): 지난 시즌 보상
        public static JObject RankClaim(MetaCtx x, JObject u)
        {
            u = U(x, u);
            if (!QuestOk(u)) return Fail("받을 수 없는 계정입니다.");
            QuestFresh(x, u);
            var P = u["rank"]["prev"] as JObject;
            if (P == null || Js.Truthy(P["got"])) return Fail("받을 시즌 보상이 없습니다.");
            var tiers = (JArray)Q(x)["tiers"];
            var T = Js.Get(tiers, Js.Str(P["best"])) as JObject ?? (JObject)tiers[0];
            P["got"] = true;
            var out_ = new JObject { ["ok"] = true, ["gold"] = T["gold"].DeepClone(), ["tier"] = T["name"].DeepClone() };
            if (Js.Truthy(T["gold"])) Store.AddGold(x, u, T["gold"], (JToken)("온라인 시즌 " + Js.Str(P["season"]) + ": " + Js.Str(T["name"])));
            if (Js.Truthy(T["title"]) && GiveTitle(u, Js.Str(T["title"]))) out_["title"] = T["title"].DeepClone();
            return out_;
        }

        // rankMatch(u, foe, won): 온라인 등급 점수 → { before, after, tier } | null
        public static JObject RankMatch(MetaCtx x, JObject u, JObject foe, bool won)
        {
            if (!QuestOk(u)) return null;
            QuestFresh(x, u);
            var R = (JObject)u["rank"];
            var fr = foe != null ? Js.Get(foe, "rank") : null;
            double F = Js.Truthy(fr) && Store.StrictEq(Js.Get(fr, "season"), R["season"]) ? Js.Num0(fr, "pts") : 0;
            double before = Js.Num0(R, "pts");
            double tB = TierOf(x, before);
            var rk = Q(x)["rank"];
            double d = won ? Js.Num(rk["win"]) + (TierOf(x, F) > tB ? Js.Num(rk["up"]) : 0) : -Js.Num(rk["lose"]);
            double after = Math.Max(0, before + d);
            if (!won && tB < Js.Num(rk["floorTiers"])) after = Math.Max(after, Js.Num(((JArray)Q(x)["tiers"])[JsMath.ToInt32(tB)]["pts"]));
            R["pts"] = Js.N(after);
            var wl = won ? "w" : "l";
            R[wl] = Js.N(Js.Num0(R, wl) + 1);
            R["bestTier"] = Js.N(Math.Max(Js.Num0(R, "bestTier"), TierOf(x, after)));
            return new JObject { ["before"] = Js.N(before), ["after"] = Js.N(after), ["tier"] = Js.N(TierOf(x, after)) };
        }

        // ---------- quests.js가 감싼 Store 함수 ----------

        static JObject Wrap(MetaCtx x, JObject u, JObject r, string k)
        {
            var xu = u ?? x.Cur;
            if (r != null && Js.Truthy(r["ok"])) QuestEvent(x, xu, new Ev { K = k });
            return r;
        }

        public static JObject UpgradeCard(MetaCtx x, JObject u, JToken up) { return Wrap(x, u, Store.UpgradeCard0(x, u, up), "upgrade"); }
        public static JObject FuseRare(MetaCtx x, JObject u, JToken baseId, JToken orb) { return Wrap(x, u, Store.FuseRare0(x, u, baseId, orb), "upgrade"); }
        public static JObject WheelSpin(MetaCtx x, JObject u) { return Wrap(x, u, Store.WheelSpin0(x, u), "wheel"); }
        public static JObject PilgrimClaim(MetaCtx x, JObject u, JToken choice, JToken day, JToken okDays) { return Wrap(x, u, Pilgrim.Claim0(x, u, choice, day, okDays), "pilFirst"); }

        // ---------- 친구 초대 ----------

        // inviteParse(s): "INV:이름:B1" · "…?invite=이름.B1" · "이름.B1" → { from, group } | null
        public static JToken InviteParse(MetaCtx x, JToken sArg)
        {
            var s = Js.TrimJs(Js.Str(Js.Truthy(sArg) ? sArg : ""));
            if (s == "") return JValue.CreateNull();
            // /[?&]invite=([^&#\s]+)/
            for (int i = 0; i + 8 <= s.Length; i++)
            {
                if ((s[i] != '?' && s[i] != '&') || string.CompareOrdinal(s, i + 1, "invite=", 0, 7) != 0) continue;
                int a = i + 8, b = a;
                while (b < s.Length && s[b] != '&' && s[b] != '#' && !Js.JsSpace(s[b])) b++;
                if (b == a) continue;
                var dec = Js.DecodeUriComponent(s.Substring(a, b - a));
                if (dec == null) return JValue.CreateNull();
                s = dec;
                break;
            }
            if (s.Length >= 4 && (s[0] == 'I' || s[0] == 'i') && (s[1] == 'N' || s[1] == 'n') && (s[2] == 'V' || s[2] == 'v') && s[3] == ':') s = s.Substring(4);
            int k = Math.Max(s.LastIndexOf(':'), s.LastIndexOf('.'));
            if (k < 1) return JValue.CreateNull();
            var from = Js.TrimJs(s.Substring(0, k));
            var group = Js.TrimJs(s.Substring(k + 1)).ToUpperInvariant();
            return from != "" && x.MD.Group(group) != null ? new JObject { ["from"] = from, ["group"] = group } : (JToken)JValue.CreateNull();
        }

        // inviteApply(u, inv): 등록할 때 친구가 저장한 덱을 체험 덱으로(TRIAL.days일)
        public static JObject InviteApply(MetaCtx x, JObject u, JToken inv)
        {
            if (u == null || Js.Truthy(u["guest"]) || Js.Truthy(u["admin"]) || !Js.Truthy(inv)) return new JObject { ["ok"] = false };
            var users = x.Users;
            var fk = Js.Str(Js.Get(inv, "from"));
            var f = Js.HasOwn(users, fk) ? users[fk] as JObject : null;
            if (f == null || Js.Truthy(f["guest"]) || Js.Truthy(f["admin"]) || Store.StrictEq(f["id"], u["id"])) return Fail("초대한 모험가를 찾지 못했습니다.");
            var ig = Js.Get(inv, "group");
            var g = Js.Str(ig);
            if (!Store.DeckPlayable(x, f, g)) return Fail("초대한 모험가의 그 깃발 덱이 저장되어 있지 않습니다.");
            var d = Store.Deck(x, f, g);
            var dn = Js.Get(d, "name");
            var name = Js.Truthy(dn) ? Js.Str(dn) : x.MD.Group(g).name;
            if (name.Length > 40) name = name.Substring(0, 40);
            var days = Js.Num(x.MD.T("TRIAL")["days"]);
            var t = new JObject();
            if (f["id"] != null) t["from"] = f["id"].DeepClone();
            if (ig != null) t["group"] = ig.DeepClone();
            t["name"] = name; t["cards"] = Store.CleanCards(x, Js.Get(d, "cards")); t["until"] = Js.N(x.Now() + days * 86400000.0);
            u["trial"] = t;
            if (f["id"] != null) u["invitedBy"] = f["id"].DeepClone();
            var o = new JObject { ["ok"] = true };
            if (f["id"] != null) o["from"] = f["id"].DeepClone();
            if (ig != null) o["group"] = ig.DeepClone();
            o["days"] = Js.N(days);
            return o;
        }
    }
}
