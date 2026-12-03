using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // 한 쪽의 수를 두는 것(사람 화면 · 컴퓨터 · 기록 · 시험의 정답 수).
    //   Mulligan: 시작 핸드에서 바꿀 카드를 골라 MatchFlow.Mulligan을 부른다(바꾸지 않으면 부르지 않는다).
    //   Prep: 준비 단계의 수를 MatchFlow.Act*/Reorder로 둔다. 돌아오면 준비 완료(MatchFlow.Ready는 부르는 쪽이 부른다).
    //   Reflip: 맞붙음 코인 하나를 에테르 1로 다시 던질지(ask.idx = 그 동전 번호 g).
    public interface IMoveSource
    {
        void Mulligan(Match m, Player p);
        void Prep(Match m, Player p);
        bool Reflip(Match m, Player p, CoinAsk ask);
    }

    // 코인 다시 던지기를 묻는 자리. turn · n · uid · idx는 JS coin 기록({ t: "coin", turn, n, p, uid, idx })과 같은 열쇠.
    // who · groups · kept는 판단에 쓰는 것(game.js coinClash의 sd.who · sd.groups · sd.kept) — MatchFlow.AiWantsReflip이 이것만 보고 정한다.
    public sealed class CoinAsk
    {
        public int turn, n, uid, idx;
        public string who;                  // "a" 공격하는 유닛 · "d" 방어하는 유닛
        public List<CoinGroup> groups;      // 그 유닛의 이번 맞붙음 코인 묶음 전부(coinGroups(coins))
        public bool kept;                   // 이 전투에서 이미 정해진 방어 코인(1813 sides[1].kept) — 헤드리스(AskCoins)는 그런 코인을 묻지 않아 늘 거짓. 화면 쪽만 참으로 둔다
    }

    // runCombat 한 번의 결과: 마지막 기록(다시 던지기를 모두 넣은 뒤)과 전투 시드.
    // seed는 (GRand() * 2^32) >>> 0 — 32비트 부호 없는 수라 int에 들지 않아 long이다.
    // start는 전투를 시작한 판(game.js 459 start = G.players.map(cloneForCombat) — 전투마다 이것을 복제해 ctx에 넘긴다).
    //   기록기(tools/oracle/record.js)가 덮개로 세는 "전투가 시작될 때 전장에 있던 카드"가 이것이다 — 도구 parity가 다시 센다(R10). 고치지 않는다.
    public sealed class CombatResult
    {
        public List<Step> steps;
        public long seed;
        public Player[] start;
    }
}
