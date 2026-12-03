using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Parity
{
    // 기록기 fight()(tools/oracle/record.js 251-259 · tools/goblin/test.js)와 같은 순서로 전투 하나를 돈다:
    //   정답의 sides를 복사 → 전장 유닛마다 resetTurn(atk 없음) → ctx(P, ai, turn, [], { seed }) → runCombatCore → resetRng.
    //   기록기는 전투마다 새 JS 맥락이라 CRULES = {}(setCombatRules를 부르지 않음) · IM_KEPT도 비어 있다.
    public static class FightCase
    {
        public static List<Step> Run(GameData D, string json) { return (List<Step>)RunWithAfter(D, json).steps; }

        public static FightOut RunWithAfter(GameData D, string json)
        {
            var root = (OrderedMap<string, object>)StrictJson.Parse(json);
            var P = StepJson.ReadSides(json).ToArray();
            int ai = Num(root, "ai"), turn = Num(root, "turn");
            double seed = (double)root["seed"];
            var crules = new MatchRules();
            foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) Engine.ResetTurn(D, it, false, crules);
            var X = Engine.Ctx(D, P, ai, turn, new List<Step>(), new CtxOpts { seed = seed, crules = crules });
            Engine.RunCombatCore(X);
            Engine.ResetRng(X);
            return new FightOut { steps = X.rec, after = X.P };
        }

        static int Num(OrderedMap<string, object> o, string k)
        {
            var v = (double)o[k];
            if (v != Math.Floor(v)) throw new InvalidDataException(k + " is not an integer");
            return JsMath.ToInt32(v);
        }
    }
}
