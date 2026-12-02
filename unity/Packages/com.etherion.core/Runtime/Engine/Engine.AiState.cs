using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 831–862 (기준 커밋 b7deed93): 컴퓨터의 수 읽기 — cloneSide · unitWorth · gbFireSum · evalScore · simulate
    public static partial class Engine
    {
        // 832–835 cloneSide(p, hideSpells): 전투 복제(마법을 모르는 것으로 하면 그 칸은 빈 칸)
        public static Player CloneSide(GameData D, Player p, bool hideSpells)
        {
            var field = new List<CardInst>();
            foreach (var it in p.field) field.Add(it == null ? null : (hideSpells && IsSpell(D, it)) ? null : it.Clone());
            return new Player
            {
                idx = p.idx, name = p.name, life = p.life, crystals = new List<string>(p.crystals),
                burn = p.burn != null ? new List<string>(p.burn) : new List<string>(), fell = p.fell != null ? new List<string>(p.fell) : new List<string>(),
                reload = 0, bonus = p.bonus, light = p.light, field = field,
            };
        }

        // 837 unitWorth(it): 레벨 + 유지비 0.5 + 아이템 레벨 0.8
        public static double UnitWorth(GameData D, CardInst it)
        {
            var c = C(D, it);
            return c.lv + 0.5 * c.up + (it.item.HasValue && it.item.Value != null ? D.CARDS[it.item.Value.id].lv * 0.8 : 0);
        }

        // 839 gbFireSum(p, foe): 다음 턴 p의 유닛이 받을 화상(붙은 화상 + 상대가 깔아 둔 화약통)
        public static int GbFireSum(GameData D, Player p, Player foe)
        {
            int s = 0;
            foreach (var u in p.field) s += IsUnit(D, u) && u.t != null && u.t.alive && u.t.keep != null && u.t.keep.scorch > 0 ? u.t.keep.scorch.Value : 0;
            foreach (var u in foe.field) s += IsUnit(D, u) && u.t != null && u.t.alive && u.t.keep != null && u.t.keep.face > 0 ? u.t.keep.face.Value : 0;
            return s;
        }

        // 841–850 evalScore(before, after, me)
        public static double EvalScore(GameData D, IList<Player> before, IList<Player> after, int me)
        {
            Func<Player, Player, double> lost = (b, a) =>
            {
                double s = 0;
                foreach (var u in b.field)
                {
                    if (!IsUnit(D, u)) continue;
                    bool kept = false;
                    foreach (var v in a.field) if (v != null && v.uid == u.uid) { kept = true; break; }
                    s += kept ? 0 : UnitWorth(D, u);
                }
                return s;
            };
            int o = 1 - me;
            int bm = 0, bo = 0;
            foreach (var u in after[me].field) bm += G1BloodSum(u);
            foreach (var u in after[o].field) bo += G1BloodSum(u);
            return lost(before[o], after[o]) - lost(before[me], after[me])
                + 0.5 * ((after[me].life - before[me].life) - (after[o].life - before[o].life)) - 0.8 * (after[me].reload - before[me].reload)
                + 0.6 * (after[me].bonus - before[me].bonus - after[o].bonus + before[o].bonus)
                + 0.25 * (bm - bo)
                + 0.25 * (GbFireSum(D, after[o], after[me]) - GbFireSum(D, after[me], after[o]))
                + 0.25 * (A1CurseSum(D, after[o]) - A1CurseSum(D, after[me]));
        }

        // 852–862 simulate(players, attacker, turn, me, hideOf, n): 지금 배치로 전투를 n번 굴린 평균 점수.
        //   JS 전역 GRand(RNG_GAME — seed 없는 ctx의 난수)와 CRULES는 매개변수 gameRand · crules로 받는다
        public static double Simulate(GameData D, IList<Player> players, int attacker, int turn, int me, int? hideOf, int n, Func<double> gameRand, MatchRules crules)
        {
            double s = 0;
            for (int i = 0; i < n; i++)
            {
                var before = new List<Player>();
                foreach (var p in players) before.Add(CloneSide(D, p, hideOf.HasValue && p.idx == hideOf.Value));
                var P = new Player[before.Count];
                for (int j = 0; j < before.Count; j++) P[j] = before[j].Clone();
                RunCombatCore(Ctx(D, P, attacker, turn, null, new CtxOpts { gameRand = gameRand, crules = crules }));
                s += EvalScore(D, before, P, me);
            }
            return s / n;
        }
    }
}
