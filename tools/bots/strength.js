/* 서버 봇 실력 재기 (2026-12-01) — 깊게 생각하는 봇(A) vs 기본 어려움(B, js/aihard.js 그대로의 횟수)
   진짜 서버 판과 같은 길로 둔다: 판 일꾼 server/matchwork.js가 판을 갖고, 두 쪽 모두 server/bots/brain.js가 "내가 볼 판"만 보고 생각한다.
   두 쪽은 같은 깃발 쌍의 기본 덱, 선후공을 바꿔 한 번씩. 서버 · db는 쓰지 않는다.
   node tools/bots/strength.js [쌍마다 판 수=1] [A 덧값 JSON=server/bots BOTS.deep] [B 덧값 JSON={}] [깃발들] [동시 판 수=4] */
"use strict";
const { fork } = require("child_process");
const crypto = require("crypto");
const path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const { resolveAct, nextMove } = require(path.join(ROOT, "server/bots/plan.js"));
const { BOTS } = require(path.join(ROOT, "server/bots/index.js"));

function proc(file) {
  const w = fork(file, [], { stdio: ["ignore", "inherit", "inherit", "ipc"] }); let n = 0, ready; const rp = new Promise(r => (ready = r)); const pend = new Map();
  w.on("message", m => { if (m.ready) return ready(); const f = pend.get(m.jid); if (f) { pend.delete(m.jid); f(m); } });
  return { call: async job => { await rp; job.jid = ++n; return new Promise(r => { pend.set(job.jid, r); w.send(job); }); }, kill: () => w.kill() };
}
async function game(S, ga, gb, swap, A, Bd) {
  const MW = proc(path.join(ROOT, "server/matchwork.js")), BR = [proc(path.join(ROOT, "server/bots/brain.js")), proc(path.join(ROOT, "server/bots/brain.js"))];
  try {
    const side = swap ? [{ g: gb, deep: Bd }, { g: ga, deep: A }] : [{ g: ga, deep: A }, { g: gb, deep: Bd }];   // A = "a" 쪽
    const decks = side.map((s, i) => ({ name: i ? "b" : "a", group: s.g, cards: S[s.g] }));
    const key = crypto.randomBytes(32).toString("hex"), log = [], ms = [0, 0], turns = [0, 0]; let flips = 0, badCoin = 0;
    const rep = tr => MW.call({ key, p0: decks[0], p1: decks[1], log, try: tr == null ? null : tr });
    let st = await rep();
    for (let guard = 0; st.wait !== "over" && guard < 4000; guard++) {
      if (st.error) throw new Error(st.error);
      if (st.wait === "mull") { for (const p of [0, 1]) { const r = await BR[p].call({ kind: "mull", view: st.views[p], me: p }); log.push({ t: "mull", p, u: r.back }); } st = await rep(); continue; }
      if (st.wait === "combat") {   // 코인 다시 던지기(봇과 같은 길) — 서버가 받지 않으면 badCoin을 센다
        { const done = []; for (let q = 0; q < 120; q++) {
          const d0 = await BR[0].call({ kind: "coin", view: st.views[0], me: 0, combat: st.combat, done }); if (!d0 || d0.none || !d0.k) break;
          const p = d0.p, d = p === 0 ? d0 : await BR[1].call({ kind: "coin", view: st.views[1], me: 1, combat: st.combat, done }); done.push(d.k);   // 그 자리 주인의 일꾼이 정한다
          if (d.idx == null) continue;
          log.push({ t: "coin", p, turn: st.combat.turn, n: d.n, uid: d.uid, idx: d.idx }); const s2 = await rep(log.length - 1);
          if (s2.bad != null) { log.pop(); badCoin++; } else { st = s2; flips++; } } }
        log.push({ t: "cdone" }); st = await rep(); continue; }
      const p = st.p; turns[p]++;
      for (let round = 0; round < 5; round++) {
        const r = await BR[p].call({ kind: "prep", view: st.views[p], me: p, deck: decks[p].cards, deep: side[p].deep, seed: (Math.random() * 4294967296) >>> 0 });
        if (r.error) throw new Error(r.error);
        ms[p] += r.ms;
        for (const a of r.acts) { const x = resolveAct(st.views[p], p, a); if (!x) continue; log.push({ t: "act", p, fn: x.fn, a: x.v }); const s2 = await rep(log.length - 1); if (s2.bad != null) { log.pop(); continue; } st = s2; }
        if (r.stop) continue;
        for (let k = 0; k < 8; k++) { const mv = nextMove(st.views[p], p, r.order); if (!mv) break; log.push({ t: "act", p, fn: mv.fn, a: mv.v }); const s2 = await rep(log.length - 1); if (s2.bad != null) { log.pop(); break; } st = s2; }
        break;
      }
      log.push({ t: "ready", p }); st = await rep();
    }
    const a = swap ? 1 : 0;
    return { flips, badCoin, aWin: st.result.winner === a, turn: st.result.turn, msA: ms[a] / Math.max(1, turns[a]), msB: ms[1 - a] / Math.max(1, turns[1 - a]) };
  } finally { MW.kill(); BR.forEach(b => b.kill()); }
}
(async () => {
  const N = +process.argv[2] || 1, A = JSON.parse(process.argv[3] || JSON.stringify(BOTS.deep)), Bd = JSON.parse(process.argv[4] || "{}");
  const GS = (process.argv[5] || "B1,B2,B3,G1,G2,G3,A1,A2,A3").split(","), W = +process.argv[6] || 4;
  const S = require(path.join(ROOT, "tools/balance/harness")).load(path.join(ROOT, "js")).ev("STARTER_DECKS");
  const jobs = []; for (const ga of GS) for (const gb of GS) for (let i = 0; i < N; i++) for (const swap of [false, true]) jobs.push([ga, gb, swap]);
  for (let i = jobs.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [jobs[i], jobs[j]] = [jobs[j], jobs[i]]; }
  const out = [], t0 = Date.now(); let k = 0;
  await Promise.all(Array.from({ length: W }, async () => { while (k < jobs.length) { const j = jobs[k++]; try { out.push(await game(S, ...j, A, Bd)); } catch (e) { console.error("판 오류", j, e.message); } } }));
  const n = out.length, w = out.filter(x => x.aWin).length, p = w / n, se = Math.sqrt(p * (1 - p) / n);
  const avg = f => (out.reduce((s, x) => s + f(x), 0) / n);
  console.log(`A ${JSON.stringify(A)} vs B ${JSON.stringify(Bd)}: A 승률 ${(p * 100).toFixed(1)}% ± ${(se * 196).toFixed(1)} (${w}/${n}) · 평균 ${avg(x => x.turn).toFixed(1)}턴 · 생각(한 준비 단계) A ${Math.round(avg(x => x.msA))}ms · B ${Math.round(avg(x => x.msB))}ms · 다시 던지기 ${out.reduce((s, x) => s + x.flips, 0)}번 (안 받힘 ${out.reduce((s, x) => s + x.badCoin, 0)}) · ${((Date.now() - t0) / 1000).toFixed(0)}s`);
})();
