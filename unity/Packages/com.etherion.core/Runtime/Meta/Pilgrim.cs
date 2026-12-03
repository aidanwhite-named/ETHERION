using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/pilgrim-rules.js (기준 커밋 b7deed93) — 날짜 열쇠(pilDayKey · pilWeekKey) · 확률표(pilRollGrade) · 카드 한 장(pilPickCard) · Store.pilgrimClaim.
    //   PILGRIM은 meta.json 표. 날짜는 MetaCtx.TzOffsetMs의 지역 날짜(운영 · 정답 = Asia/Seoul).
    //   pilgrimClaim은 quests.js가 감싼다(성공이면 questEvent { k: "pilFirst" }) — 감싼 것은 Quests.cs PilgrimClaim.
    public static class Pilgrim
    {
        public static JToken P(MetaCtx x) { return x.MD.T("PILGRIM"); }

        public static string DayKey(MetaCtx x, double t) { return Js.DayKey(t, x.TzOffsetMs); }

        public static string WeekKey(MetaCtx x, double t) { return Js.WeekKey(t, x.TzOffsetMs, JsMath.ToInt32(Js.Num(P(x)["resetDow"]))); }

        // pilRollGrade(table, r): 차례대로 빼다가 0 아래면 그 등급. 아무것도 아니면 null (r이 없으면 Math.random 한 번)
        public static string RollGrade(MetaCtx x, JToken table, double? r0 = null)
        {
            double r = r0 ?? x.Random();
            var t = table as JObject;
            if (t != null) foreach (var g in Js.Keys(t)) { r -= Js.Num(t[g]); if (r < 0) return g; }
            return null;
        }

        // gradeOf(c) — 서버 문맥의 등급(meta.json 카드 등급)
        public static string GradeOf(MetaCtx x, CardDef c)
        {
            var mc = x.MD.MC(c.id);
            return mc != null && !string.IsNullOrEmpty(mc.grade) ? mc.grade : Etherion.Core.Ai.Grades.GradeOf(x.D, c);
        }

        // pilPickCard(u, grade) → { id, gold }: 가진 깃발의 덜 가진 카드 먼저 · 다 가졌으면 상점 값만큼 조각
        public static JObject PickCard(MetaCtx x, JObject u, string grade)
        {
            bool all = Store.AllCards(x, u);
            Func<CardDef, bool> room = c => all || Store.ColNum(u, c.id) < CardFns.MaxCopiesOf(x.D, c);
            var pool0 = new List<CardDef>();
            foreach (var c in x.MD.CardListJs) if (GradeOf(x, c) == grade) pool0.Add(c);
            var owned = Js.Get(u, "owned");
            var p1 = new List<CardDef>();
            var p2 = new List<CardDef>();
            foreach (var c in pool0) { if ((all || Js.HasTruthy(owned, c.group)) && room(c)) p1.Add(c); if (room(c)) p2.Add(c); }
            var pool = p1.Count > 0 ? p1 : p2.Count > 0 ? p2 : pool0;
            if (pool.Count == 0) return new JObject { ["id"] = null, ["gold"] = 0 };
            var pick = pool[JsMath.ToInt32(Math.Floor(x.Random() * pool.Count))];
            double gold = 0;
            if (!all && !Store.GrantCard(x, u, pick.id)) { gold = Store.ShopPrice(x, pick.id); Store.AddGold(x, u, gold, "순례: 이미 다 가진 카드"); }
            return new JObject { ["id"] = pick.id, ["gold"] = Js.N(gold) };
        }

        // /^\d{4}-\d\d-\d\d$/
        static bool DayShape(string d)
        {
            if (d.Length != 10 || d[4] != '-' || d[7] != '-') return false;
            for (int i = 0; i < 10; i++) if (i != 4 && i != 7 && (d[i] < '0' || d[i] > '9')) return false;
            return true;
        }

        static bool Includes(JArray a, string s)
        {
            foreach (var v in a) if (Js.IsString(v) && (string)v == s) return true;
            return false;
        }

        // Store.pilgrimClaim(u, choice, day, okDays) — 감싸기 전
        internal static JObject Claim0(MetaCtx x, JObject u, JToken choice, JToken dayArg, JToken okDays)
        {
            u = u ?? x.Cur;
            if (u == null) return new JObject { ["ok"] = false, ["msg"] = "모험가가 없습니다." };
            var day = Js.Truthy(dayArg) ? Js.Str(dayArg) : "";
            if (!DayShape(day)) return new JObject { ["ok"] = false, ["msg"] = "날짜가 올바르지 않습니다." };
            var ok = okDays as JArray;
            if (ok != null && !Includes(ok, day))
                return new JObject { ["ok"] = false, ["clock"] = true, ["msg"] = "이 기기의 날짜(" + day + ")가 서버의 날짜(" + Js.Str(ok.Count > 0 ? ok[0] : null) + ")와 다릅니다. 기기 시계를 맞춰 주세요." };
            if (ok != null && !Js.Truthy(u["guest"]) && !Js.Truthy(u["admin"]))
            {
                var ps = Js.Get(u, "pilSrv");
                var days = Js.Truthy(ps) ? Js.Get(ps, "days") as JArray : null;
                if (days == null || !Includes(days, day)) return new JObject { ["ok"] = false, ["wait"] = true, ["msg"] = "서버가 아직 오늘의 순례 승리를 확인하지 못했습니다. 잠시 뒤 다시 눌러 주세요." };
            }
            if (!Js.Truthy(Js.Get(u, "pilClaim"))) u["pilClaim"] = new JObject { ["days"] = new JArray() };
            var c = (JObject)u["pilClaim"];
            if (!(Js.Get(c, "days") is JArray)) c["days"] = new JArray();
            var cd = (JArray)c["days"];
            if (Includes(cd, day)) return new JObject { ["ok"] = false, ["dup"] = true, ["msg"] = day + "의 첫 승 보상은 이미 받았습니다." };
            cd.Add(day);
            var list = new List<JToken>(cd);
            JsSort.Stable(list, (a, b) => string.CompareOrdinal(Js.Str(a), Js.Str(b)));
            var keep = JsMath.ToInt32(Js.Num(P(x)["claimKeep"]));
            if (list.Count > keep) list = list.GetRange(list.Count - keep, keep);
            var nd = new JArray();
            foreach (var v in list) nd.Add(v.DeepClone());
            c["days"] = nd;
            bool gamble = Js.IsString(choice) && (string)choice == "gamble";
            var last = new JObject { ["day"] = day, ["k"] = gamble ? "gamble" : "keep", ["at"] = Js.N(x.Now()) };
            c["last"] = last;
            var first = Js.Num(P(x)["first"]);
            if (!gamble)
            {
                Store.AddGold(x, u, first, "순례 첫 승");
                return new JObject { ["ok"] = true, ["k"] = "gold", ["gold"] = Js.N(first), ["day"] = day };
            }
            var grade = RollGrade(x, P(x)["gamble"]) ?? "common";
            var r = PickCard(x, u, grade);
            last = (JObject)c["last"];
            last["card"] = r["id"].DeepClone(); last["grade"] = grade;
            return new JObject { ["ok"] = true, ["k"] = "card", ["id"] = r["id"].DeepClone(), ["grade"] = grade, ["gold"] = r["gold"].DeepClone(), ["stake"] = Js.N(first), ["day"] = day };
        }
    }
}
