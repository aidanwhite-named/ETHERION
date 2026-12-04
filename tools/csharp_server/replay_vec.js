/* C# 서버 계획 Task 15: 판 검산 일꾼(server/replay.js)의 정답 줄을 만든다.
   tools/replay_check.js처럼 0번(무작위 없는 단순한 사람 흉내)과 컴퓨터가 한 판을 기록하며 두고(G.vlog), 그 기록을 replay.js가 받는 일
   { seed, p0, p1, log, rules } 꼴로 적은 뒤, replay.js와 같은 길(ctx.seed(1) + playHeadless replay)로 다시 둔 결과 { winner, turn, broken, kills }를 붙인다.
   node tools/csharp_server/replay_vec.js [판 수=12]  →  한 줄에 하나 { job, want } (JSON) */
"use strict";
const path = require("path");
const { load } = require("../balance/harness");
const N = +(process.argv[2] || 12);
const ctx = load(path.join(__dirname, "..", "..", "js"), `
  humanPrep = async function (p) {
    if (crysLeft(p) > 0 && p.hand.length > 3) { const c = p.hand.slice().sort((x, y) => C(y).lv - C(x).lv)[0]; actCrystal(p, c.uid); }
    for (const it of p.hand.slice()) {
      const c = C(it); if (canPlay(p, c)) continue;
      if (c.type === "unit") actPlace(p, it.uid, null);
      else if (c.type === "item") { const s = p.field.findIndex(u => u && C(u).type === "unit" && !u.item); if (s >= 0) actEquip(p, it.uid, s); }
    }
  };`);
const D = ctx.ev("STARTER_DECKS"), GIDS = ctx.ev("GROUP_IDS");
/* 원정 용의 판 규칙(js/expedition.js DRAGONS[*].rule — 균형 도구 문맥에는 expedition.js가 없어 그 파일에서 읽는다) */
const DR = [...require("fs").readFileSync(path.join(__dirname, "..", "..", "js", "expedition.js"), "utf8").matchAll(/ rule: (\{[^}]*\})/g)].map(m => Function("return " + m[1])());
(async () => {
  for (let i = 0; i < N; i++) {
    const a = GIDS[i % 9], b = GIDS[(i * 4 + 3) % 9], seed = (424243 + i * 7919) >>> 0;
    const ai = i % 3 === 2 ? "hard" : i % 3 === 1 ? "normal" : undefined;
    const rules = i % 4 === 3 && DR.length ? Object.assign({}, DR[i % DR.length], { name: "용", text: "시험", who: "x" }) : undefined;
    const p0 = { name: "가람", group: a, cards: D[a], isAI: false }, p1 = { name: "AI", group: b, cards: D[b], isAI: true, ai };
    ctx.seed(1000 + i);
    const g1 = await ctx.playHeadless({ seed, verify: true, p0, p1, rules });
    const job = { seed, p0, p1, rules, log: JSON.parse(JSON.stringify(g1.vlog)), claim: { won: g1.winner === 0, turns: g1.turn } };
    ctx.seed(1);   // replay.js와 같게
    const log = job.log;
    const g = await ctx.playHeadless({ seed: job.seed >>> 0, verify: true, replay: log.slice(), replayAll: log.slice(), p0: job.p0, p1: job.p1, rules: job.rules || undefined });
    const want = { winner: g.winner, turn: g.turn, broken: (g.broken || []).slice(), kills: g.kills ? g.kills[0] : 0 };
    process.stdout.write(JSON.stringify({ job, want }) + "\n");
  }
})();
