using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 9: 컴퓨터 판 검산 · 보상(js/net.js startMatch · endOf · rewardLog 알림, js/rewards.js matchStart · matchEnd).
    //   로그인한 모험가(필멸자 빼고)가 대기실에서 연 판은 서버가 판 번호와 시드를 준다(matchStart) → 그 시드로 두고 사람 쪽 수를 기록 →
    //   끝나면 기록 · 두 덱 · 결과를 보낸다(matchEnd). 서버 일꾼이 판을 다시 두어 확인한 뒤 보상을 넣고 me.rewardLog에 소식을 남긴다.
    //   보상은 서버만 정한다 — 이 기기는 결과 창에 "확인 중" → 소식을 보일 뿐. 연습 대전 · 필멸자 · 오프라인은 보상 없음.
    public static class MatchRewards
    {
        public const string Checking = "서버가 판을 다시 두어 확인하고 있습니다 — 보상은 확인이 끝나면 들어옵니다.";

        public static bool Eligible { get { return Online.LoggedIn && Online.Net.Me.Value<bool?>("guest") != true; } }

        // 판 시작: (판 번호, 서버 시드 — 검산하지 않는 판이면 null, 거절 글)
        public static async Task<(string mid, long? seed, string msg)> Start(Net net, string group, string mode = "ai", int stage = 0, bool trial = false)
        {
            var info = new JObject { ["mode"] = mode, ["group"] = group, ["stage"] = stage };
            if (trial) info["trial"] = true;   // v3.48 친구 초대 체험 덱 — 서버 검산이 저장한 덱 대신 체험 덱과 맞춰 봄
            var r = await net.Run("matchStart", info) as JObject;
            if (r == null || r.Value<bool?>("ok") != true) { DataSync.Flag(net, r); return (null, null, r?.Value<string>("msg") ?? "서버가 판 번호를 주지 않았습니다."); }
            long? seed = r.Value<bool?>("verify") == true && r["seed"] != null && r["seed"].Type != JTokenType.Null ? (long?)(long)r["seed"] : null;
            return ((string)r["id"], seed, null);
        }

        static JObject Cards(OrderedMap<string, int> m) { var o = new JObject(); if (m != null) foreach (var kv in m) if (kv.Value > 0) o[kv.Key] = kv.Value; return o; }

        // 판 끝 보고(endOf): 결과 · 턴 · 부서진 카드 · 쓰러뜨린 수 · 사람 쪽 기록 · 두 덱
        public static JObject Report(Match m, int me, string level, bool exp = false)
        {
            var ser = JsonSerializer.Create(new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
            var log = JArray.FromObject(ResumeStore.From(m.cfg, level, m.vlog, 0).log.Take(ReplayStore.MaxLog), ser);
            var foe = m.cfg.p1;
            var o = new JObject
            {
                ["won"] = m.winner == me, ["turns"] = m.turn,
                ["broken"] = new JArray((m.broken ?? new List<string>()).Take(80)),
                ["kills"] = m.kills != null ? m.kills[me] : 0, ["killsFoe"] = m.kills != null ? m.kills[1 - me] : 0,
                ["log"] = log,
                ["p0"] = new JObject { ["cards"] = Cards(m.cfg.p0.cards) },
                ["p1"] = exp ? new JObject { ["group"] = foe.group, ["cards"] = Cards(foe.cards) } : new JObject { ["group"] = foe.group, ["cards"] = Cards(foe.cards), ["ai"] = level },
            };
            // 6단계 Task 12: 원정 판은 판 규칙을 함께(js endOf rules: c.exp ? c.rules — 서버 rewardExpRule이 용 · 빈 자리 규칙과 맞춰 봄) · 상대 ai는 보내지 않음
            if (exp && m.cfg.rules != null) o["rules"] = ExpData.RulesJson(m.cfg.rules, m.cfg.p1.name);
            return o;
        }

        public static async Task<JObject> End(Net net, string mid, Match m, int me, string level, bool exp = false)
        {
            return await net.Run("matchEnd", mid, Report(m, me, level, exp)) as JObject;
        }

        // 결과 창에 쓸 한 줄(matchEnd의 답)
        public static string Line(JObject r)
        {
            if (r == null) return "서버에 판 끝을 알리지 못했습니다 — 보상이 없습니다.";
            if (r.Value<bool?>("ok") == false) return "판 끝: " + (r.Value<string>("msg") ?? "보상 없음");
            if (r.Value<bool?>("pending") == true) return Checking;
            if (r["skip"] != null && r["skip"].Type == JTokenType.String) return (string)r["skip"];
            return "+" + ShopData.Fmt(r.Value<int?>("gold") ?? 0);
        }

        // me.rewardLog에서 이 판의 소식
        public static JObject Note(JObject me, string mid)
        {
            return (me?["rewardLog"] as JArray ?? new JArray()).OfType<JObject>().LastOrDefault(x => (string)x["id"] == mid);
        }
        public static string NoteLine(GameData D, JObject x)
        {
            if (x.Value<bool?>("ok") != true) return "판 확인: " + (x.Value<string>("msg") is string s && s.Length > 0 ? s : "보상 없음");
            string Nm(string id) { return id != null && D.CARDS.ContainsKey(id) ? D.CARDS[id].name : null; }
            var parts = new List<string> { "+" + ShopData.Fmt(x.Value<int?>("gold") ?? 0) };
            var wc = Nm((string)x["winCard"]); if (wc != null) parts.Add("카드 “" + wc + "”");
            if (x["lucky"] is JObject lk && (string)lk["k"] == "card" && Nm((string)lk["id"]) != null) parts.Add("행운 “" + Nm((string)lk["id"]) + "”");
            foreach (var mi in (x["mile"] as JArray ?? new JArray()).OfType<JObject>()) if (Nm((string)mi["card"]) != null) parts.Add("이정표 “" + Nm((string)mi["card"]) + "”");
            return "판 확인 완료 (" + (x.Value<bool?>("won") == true ? "승리" : "패배") + ") · " + string.Join(" · ", parts);
        }
        public static string Key(JObject x) { return (string)x["id"] + ":" + (string)x["at"]; }
    }
}
