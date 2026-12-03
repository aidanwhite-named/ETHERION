using System.Collections.Generic;
using Etherion.Core.Online;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features.Bots
{
    // server/bots/plan.js (2026-12-01) — 생각한 수를 서버가 받는 수로.
    //   생각(Core Online.ServerBot)은 전장 자리를 카드 번호(uid)로 적는다(둘 때마다 칸이 밀리므로). 보낼 때 그때 판(view)의 칸 번호로 바꾼다.
    public static class BotPlan
    {
        static JArray Field(JObject view, int me) { return (view["players"] as JArray)?[me]?["field"] as JArray ?? new JArray(); }
        static JArray Hand(JObject view, int me) { return (view["players"] as JArray)?[me]?["hand"] as JArray ?? new JArray(); }
        static bool UidIs(JToken x, int? uid) { return uid.HasValue && x is JObject o && o["uid"] != null && o["uid"].Type == JTokenType.Integer && (long)o["uid"] == uid.Value; }

        public static int SlotOf(JObject view, int me, int? uid)
        {
            var f = Field(view, me);
            for (int s = 0; s < f.Count; s++) if (UidIs(f[s], uid)) return s;
            return -1;
        }

        static bool InHand(JObject view, int me, int? uid) { foreach (var x in Hand(view, me)) if (UidIs(x, uid)) return true; return false; }

        static JArray Arr(params int?[] xs) { var a = new JArray(); foreach (var x in xs) a.Add(x.HasValue ? new JValue(x.Value) : JValue.CreateNull()); return a; }

        // 적은 수 하나 → { fn, v } (보낼 수) · null(지금 판에서는 둘 수 없음 — 건너뜀)
        public static JObject ResolveAct(JObject view, int me, ServerBot.Act a)
        {
            if (a == null || string.IsNullOrEmpty(a.fn)) return null;
            if (a.fn == "actEquip") { int s = SlotOf(view, me, a.host); return s >= 0 && InHand(view, me, a.uid) ? new JObject { ["fn"] = a.fn, ["v"] = Arr(a.uid, s) } : null; }
            if (a.fn == "actBurnField") { int s = SlotOf(view, me, a.host); return s >= 0 ? new JObject { ["fn"] = a.fn, ["v"] = Arr(s) } : null; }
            if (a.fn == "actShuffle") return new JObject { ["fn"] = a.fn, ["v"] = new JArray() };
            if (a.fn == "actMove") return null;   // 자리는 끝에 order로 맞춘다
            if (a.v == null || a.v.Count == 0 || !InHand(view, me, a.v[0])) return null;
            var v = new JArray(); for (int i = 0; i < a.v.Count && i < 3; i++) v.Add(a.v[i].HasValue ? new JValue(a.v[i].Value) : JValue.CreateNull());
            return new JObject { ["fn"] = a.fn, ["v"] = v };
        }

        // 전장 순서를 order(uid 목록)로 맞출 다음 한 수(자리 옮기기) — 다 맞았으면 null.
        //   actMove(from, to): to 칸에 카드가 있으면 그 자리에 끼우고 사이가 한 칸씩 밀린다
        public static JObject NextMove(JObject view, int me, IList<int> order)
        {
            if (order == null) return null;
            var cur = new List<int>();
            foreach (var x in Field(view, me)) if (x is JObject o && o["uid"] != null && o["uid"].Type == JTokenType.Integer) cur.Add((int)o["uid"]);
            var want = new List<int>();
            foreach (var u in order) if (cur.Contains(u)) want.Add(u);
            foreach (var u in cur) if (!order.Contains(u)) want.Add(u);
            for (int i = 0; i < want.Count; i++)
            {
                if (i < cur.Count && cur[i] == want[i]) continue;
                int from = SlotOf(view, me, want[i]), to = i < cur.Count ? SlotOf(view, me, cur[i]) : -1;
                if (from < 0 || to < 0 || from == to) return null;
                return new JObject { ["fn"] = "actMove", ["v"] = Arr(from, to) };
            }
            return null;
        }
    }
}
