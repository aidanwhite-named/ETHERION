using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // 마법 효과 하나: function (X, 시전자 번호, 마법 카드, 놓인 칸 번호 k, op)
    public delegate void SpellOp(CombatCtx X, int caster, CardInst it, int k, OpDef op);

    // engine.js 864–1343 절의 일부(기준 커밋 b7deed93) — Task 9가 채운다.
    //   SPELL_OPS(923 · 1089 · 뒤 절의 Object.assign)의 이름은 74개 모두 여기 있다: castSpellCore가 SPELL_OPS[op.op]를 먼저 보고
    //   (있으면 switch로 가지 않는다), 마법 코인을 미리 던질 때도 SPELL_OPS의 op는 건너뛰기 때문이다.
    //   Task 8은 chain(936–939)만 옮겼다 — 기능 열쇠 "chain"(gift · 아이템 [연쇄])이 op chain과 같은 열쇠라 그 마법이 든 전투가 돈다.
    //   addStat(899–908)도 전부 옮겼다 — castSpellCore의 d2a가 부른다.
    //   나머지는 부르면 던진다(engine.js:<줄> <이름> — Task N).
    public static partial class Engine
    {
        public static readonly IReadOnlyDictionary<string, SpellOp> SPELL_OPS = BuildSpellOps();

        static IReadOnlyDictionary<string, SpellOp> BuildSpellOps()
        {
            var m = new Dictionary<string, SpellOp>(StringComparer.Ordinal);
            // 이름 · 정의 줄 · 옮길 Task (Object.keys(SPELL_OPS) 차례)
            var todo = new (string name, int line, int task)[]
            {
                ("multi", 925, 9), ("chain", 936, 9), ("echo", 941, 9), ("conjure", 950, 9), ("summon", 967, 9), ("swapPos", 993, 9), ("guard", 1002, 9),
                ("perAlly", 1009, 9), ("steal", 1021, 9), ("paidSteal", 1030, 9), ("confuse", 1038, 9), ("phantom", 1052, 9), ("mirror", 1091, 9),
                ("blast", 1104, 9), ("sumDef", 1114, 9), ("rally", 1128, 9), ("hp2a", 1135, 9), ("duel", 1142, 9), ("dsumA", 1161, 9), ("rot", 1166, 9),
                ("swapSt", 1173, 9), ("d0Swap", 1183, 9), ("pin", 1190, 9), ("selfHit", 1206, 9), ("xchg", 1214, 9), ("matchA", 1223, 9), ("move", 1228, 9),
                ("drain", 1237, 9), ("levelA", 1245, 9), ("avg", 1252, 9), ("mimic", 1259, 9), ("fate", 1271, 9), ("tithe", 1276, 9), ("paidHit", 1296, 9),
                ("rebirth", 1302, 9), ("negate", 1324, 9), ("randSwap", 1847, 11), ("mindCapture", 1853, 11), ("mrPurge", 1867, 11), ("mrVeil", 1885, 11),
                ("sortFoe", 1892, 11), ("retreat", 1993, 11), ("volley", 2005, 11), ("scorch", 2114, 11), ("detonate", 2119, 11), ("gbKegs", 2127, 11),
                ("gbBlast", 2143, 11), ("scorchMod", 2155, 11), ("armorCrush", 2236, 12), ("hpGather", 2265, 12), ("hpSlam", 2280, 12), ("a2Hush", 2343, 12),
                ("a2Redeem", 2352, 12), ("a2Scale", 2370, 12), ("a2Retrib", 2387, 12), ("a2Dawn", 2446, 12), ("a2Martyr", 2464, 12), ("g1Crouch", 2573, 12),
                ("g1Victory", 2585, 12), ("g1Ram", 2590, 12), ("g2Weight", 2599, 12), ("negBuff", 2623, 12), ("g1Oath", 2676, 12), ("g1Grudge", 2683, 12),
                ("a3Arm", 2705, 12), ("a3Volley", 2717, 12), ("a2Judge", 2745, 12), ("a2Wound", 2772, 12), ("a3Confuse", 2785, 12), ("curse", 2927, 12),
                ("a1Hellfire", 2932, 12), ("a1Possess", 2944, 12), ("a1Dominate", 2958, 12), ("mrTideNow", 3041, 12),
            };
            foreach (var t in todo) m[t.name] = TodoOp(t.name, t.line, t.task);
            m["chain"] = Chain;
            return m;
        }

        static SpellOp TodoOp(string name, int line, int task)
        {
            return (X, caster, it, k, op) => throw new NotImplementedException("engine.js:" + line + " SPELL_OPS." + name + " — Task " + task);
        }

        // 899–908 addStat(X, u, k, v): 스탯 하나에 v를 더하고 표시를 지킨다. 실제로 바뀐 값을 띄우고 돌려준다(castSpellCore d2a가 부른다)
        public static int AddStat(CombatCtx X, CardInst u, string k, int v)
        {
            int b = St(u.t, k);
            if (k == "d" && LockBlocks(X, u) && v < 0) { Fl(X, u.uid, "저주 면역", "miss"); return 0; }
            SetSt(u.t, k, b + v);
            ApplyFloor(u);
            int r = St(u.t, k) - b;
            var fk = u.t.floor != null ? FloorAt(u.t.floor, k) : null;
            if (r != 0) Fl(X, u.uid, X.D.T.STAT_ICON[k] + CardFns.SgnNum(r), r > 0 ? "buff" : "debuff");
            else if (v != 0 && fk != null) Fl(X, u.uid, X.D.T.PIN_KO[fk.m] + " " + X.D.T.STAT_KO[k], "miss");
            return r;
        }

        // 936–939 chain { xs: [3, 2, 1], phys }: 상대 대기열 맨 앞부터 차례로. [증폭]은 맞는 유닛마다
        static void Chain(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var Q = QueueOf(X.D, X.P[1 - caster]);
            int amp = AmpKind(C(X.D, it)) ? Amplify(X.D, X.P[caster]) : 0;
            for (int i = 0; i < op.xs.Count; i++)
            {
                int v = op.xs[i];
                var u = i < Q.Count ? Q[i] : null;
                if (u == null || !u.t.alive) continue;
                int r = SpellDmg(X, u, v, amp, op.phys);
                if (r > 0) Hurt(X, u, r, "연쇄");
                Step(X, new Fx(), 240);
            }
        }
    }
}
