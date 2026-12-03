using System;
using Etherion.Core.Data;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // Headless.Play가 지켜보는 쪽에 알리는 때(기록기 tools/oracle/record.js playMatch의 timeline과 같은 자리):
    //   "start"(startMatch 뒤 · 멀리건 전) · "ai"(컴퓨터가 준비를 마친 뒤 — who) · "combat"(runCombat 뒤 — turn = 그 전투의 턴, combat) · "end"(loop가 끝난 뒤)
    public sealed class HeadlessEv
    {
        public string t;
        public int who = -1;
        public int turn;
        public CombatResult combat;
    }

    // game.js 951–999 loop(g)의 헤드리스 길(cfg.headless · speed 0)을 동기식으로 (기준 커밋 b7deed93).
    //   멀리건: 컴퓨터 → 그 쪽 수(aiMulligan — Task 14/15), 사람 → 기록(cfg.replay가 있으면 replayMull) 또는 그 쪽 수.
    //   준비: 컴퓨터 → 그 쪽 수 · 사람 → 기록(replayPrep) 또는 그 쪽 수. 그 뒤 판이 끝났으면 멈추고, 아니면 MatchFlow.Ready(유지비 · 다음 단계).
    //   전투: MatchFlow.RunCombat — 코인 다시 던지기는 사람 쪽에만 묻는다(JS 헤드리스는 coinClash를 부르지 않아 컴퓨터가 다시 굴리지 않는다).
    //   cfg.replay가 있으면 사람 쪽의 수는 모두 기록에서 온다(s0 · s1은 컴퓨터 쪽에만 쓰인다 — 둘 다 사람이면 null이어도 된다).
    public static class Headless
    {
        // 주의: cfg.replay는 이 안에서 소비된다(MatchFlow.ReplayMull · ReplayPrep가 줄을 꺼낸다). ReplayPrep의 false(기록이 끝났거나 다음 줄이 다른 사람의 것)는 여기서 버려진다 — 그대로 다음 단계로 간다(남은 줄은 cfg.replay에 남는다).
        //   기록이 남김없이 쓰였는지는 부른 쪽이 남은 줄을 직접 확인해야 한다(MatchParityTests가 그렇게 한다).
        public static Match Play(GameData D, MatchCfg cfg, IMoveSource s0, IMoveSource s1) { return Play(D, cfg, s0, s1, null); }

        public static Match Play(GameData D, MatchCfg cfg, IMoveSource s0, IMoveSource s1, Action<Match, HeadlessEv> watch) { return Play(D, cfg, s0, s1, watch, null); }

        // rand: JS cfg.rand(판 난수 — playHeadless가 startMatch에 그대로 넘긴다. server/matchwork.js는 HMAC 흐름). null이면 mulberry32(cfg.seed)
        public static Match Play(GameData D, MatchCfg cfg, IMoveSource s0, IMoveSource s1, Action<Match, HeadlessEv> watch, Func<double> rand)
        {
            var m = MatchFlow.Start(D, cfg, rand);
            Func<Player, IMoveSource> src = p => p.idx == 0 ? s0 : s1;
            Func<Player, IMoveSource> need = p => src(p) ?? throw new ArgumentNullException(p.idx == 0 ? "s0" : "s1", "no move source for player " + p.idx);
            if (watch != null) watch(m, new HeadlessEv { t = "start" });
            foreach (var p in m.players)
            {
                if (p.isAI == true) need(p).Mulligan(m, p);
                else if (cfg.replay != null) MatchFlow.ReplayMull(m, p);
                else need(p).Mulligan(m, p);
            }
            while (m.phase != "over")
            {
                if (m.phase == "atkPrep" || m.phase == "defPrep")
                {
                    var p = m.players[MatchFlow.PrepIdx(m)];
                    if (p.isAI == true) { need(p).Prep(m, p); if (watch != null) watch(m, new HeadlessEv { t = "ai", who = p.idx }); }
                    else if (cfg.replay != null) MatchFlow.ReplayPrep(m, p);
                    else need(p).Prep(m, p);
                    if (m.phase == "over") break;
                    MatchFlow.Ready(m, p);
                }
                else if (m.phase == "combat")
                {
                    int turn = m.turn;
                    var r = MatchFlow.RunCombat(m, m.players[0].isAI == true ? null : s0, m.players[1].isAI == true ? null : s1);
                    if (watch != null) watch(m, new HeadlessEv { t = "combat", turn = turn, combat = r });
                }
                else break;
            }
            if (watch != null) watch(m, new HeadlessEv { t = "end" });
            return m;
        }
    }
}
