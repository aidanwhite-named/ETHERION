using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using MJs = Etherion.Core.Meta.Js;

namespace Etherion.Core.Online
{
    // server/replay.js (v3.40, 기준 커밋 b7deed93) — 컴퓨터와 대전 · 순례 · 원정 판을 화면 없이 다시 둬서 검산한다.
    //   받는 일: { seed, p0, p1, log, rules } → { winner, turn, broken: [카드 ID …], kills } 또는 { error }
    //   playHeadless({ mode: "ai", speed: 0, headless: true, seed: seed >>> 0, verify: true, replay: log, replayAll: log, p0, p1, rules }) 그대로 —
    //   사람 쪽(0번)의 수는 모두 기록에서, 컴퓨터 쪽은 p.ai === "hard"면 AiHard, 아니면 AiNormal. 판의 무작위는 모두 판 시드라 같은 기록이면 같은 판.
    //   JS의 ctx.seed(1)(판과 상관없는 Math.random)은 C#에 없다 — Core는 Math.random을 쓰지 않는다.
    public static class ServerReplay
    {
        public static JObject Run(GameData D, JToken job)
        {
            var out_ = new JObject();
            try
            {
                var j = job as JObject ?? throw new InvalidOperationException("Cannot read properties of " + (job == null ? "undefined" : "null") + " (reading 'log')");
                var log = j["log"] as JArray ?? new JArray();
                var a = new List<VlogEntry>(); var b = new List<VlogEntry>();
                foreach (var e in log) { var mv = ServerMove.FromJson(e); a.Add(mv.ToVlog()); b.Add(mv.ToVlog()); }
                var cfg = new MatchCfg
                {
                    mode = "ai", speed = 0, headless = true, verify = true,
                    seed = JsMath.ToUint32(MJs.Num(j["seed"])),
                    replay = a, replayAll = b,
                    p0 = Side(j["p0"]), p1 = Side(j["p1"]),
                    rules = MJs.Truthy(j["rules"]) ? Rules(j["rules"] as JObject) : null,
                };
                var m = Headless.Play(D, cfg, Src(cfg.p0), Src(cfg.p1));
                out_["winner"] = m.winner == null ? JValue.CreateNull() : new JValue(m.winner.Value);
                out_["turn"] = m.turn;
                var br = new JArray(); if (m.broken != null) foreach (var x in m.broken) br.Add(x);
                out_["broken"] = br;
                out_["kills"] = m.kills != null ? m.kills[0] : 0;   // v3.46 사람 쪽이 쓰러뜨린 상대 유닛
            }
            catch (Exception e)
            {
                var msg = e.Message ?? "";
                out_ = new JObject { ["error"] = msg.Length > 200 ? msg.Substring(0, 200) : msg };
            }
            return out_;
        }

        static IMoveSource Src(SideCfg s)
        {
            if (s == null || s.isAI != true) return null;
            return s.ai.HasValue && s.ai.Value == "hard" ? (IMoveSource)new AiHard() : new AiNormal();
        }

        // 판의 한 쪽 { name, group, cards: {id: 장수}, isAI, ai }
        static SideCfg Side(JToken t)
        {
            var o = t as JObject;
            if (o == null) throw new InvalidOperationException("Cannot read properties of undefined (reading 'cards')");
            var cards = new OrderedMap<string, int>();   // 덱 = cards의 for…in 차례
            if (o["cards"] is JObject c) foreach (var p in Etherion.Core.Meta.JsJson.KeyOrder(c)) { double k = MJs.Num(p.Value); cards[p.Name] = double.IsNaN(k) ? 0 : JsMath.ToInt32(Math.Floor(k)); }
            var ai = o["ai"];
            return new SideCfg
            {
                name = o["name"] == null ? "undefined" : MJs.Str(o["name"]),
                group = o["group"] == null || o["group"].Type == JTokenType.Null ? null : MJs.Str(o["group"]),
                cards = cards, isAI = MJs.Truthy(o["isAI"]),
                ai = ai == null || ai.Type == JTokenType.Undefined ? JsNullable<string>.Undefined : ai.Type == JTokenType.Null ? JsNullable<string>.Null : JsNullable<string>.Of(MJs.Str(ai)),
            };
        }

        // 원정 판 규칙(rewardExpRule이 거른 것 — 용 · 공허의 자리 규칙 + name · text · who). 모르는 열쇠는 쓰지 않는다
        static MatchRules Rules(JObject o)
        {
            if (o == null) return null;
            var r = new MatchRules();
            Func<string, int?> I = k => o[k] == null || o[k].Type == JTokenType.Null ? (int?)null : JsMath.ToInt32(MJs.Num(o[k]));
            Func<string, bool?> B = k => o[k] == null || o[k].Type == JTokenType.Null ? (bool?)null : MJs.Truthy(o[k]);
            r.defAll = I("defAll"); r.hpAll = I("hpAll"); r.coinMul = I("coinMul"); r.lifeTide = I("lifeTide"); r.handSize = I("handSize");
            r.noHeal = B("noHeal"); r.freeItem = B("freeItem"); r.noSpell = B("noSpell");
            r.name = o["name"] == null ? null : MJs.Str(o["name"]); r.text = o["text"] == null ? null : MJs.Str(o["text"]);
            return r;
        }
    }
}
