/* 서버가 갖는 온라인 판 시험 (server/match.js · server/matchwork.js) — node tools/match/test.js [판 수]
   두 사람(시험용 손)이 서버가 준 "내가 볼 판"만 보고 한 판을 끝까지 둔다. 보는 것:
   - 받은 판 소식 어디에도 상대 손패 · 덱 · 뒷면 마법의 카드가 없는가
   - 기기가 받은 전투 시작 그림 · 시드만으로 서버와 같은 전투가 나오는가(다른 규칙 판에서 다시 계산)
   - 차례가 아닌 수 · 남의 카드 · 틀린 코인은 거절되는가 */
"use strict";
const path = require("path");
const { makeMatches } = require("../../server/match.js");
const { load } = require("../balance/harness");
const C = load(path.join(__dirname, "..", "..", "js"));   // 기기 쪽 규칙(전투만 다시 계산)
const CARD_IDS = Object.keys(C.ev("CARDS")), S = C.ev("STARTER_DECKS"), GROUPS = Object.keys(S);
const idRe = new RegExp('"(' + CARD_IDS.map(x => x.replace(/[^\w-]/g, "\\$&")).join("|") + ')"');
const clientCombat = C.ev(`(function (js) { const pl = JSON.parse(js), rec = []; setCombatRules(pl.rules);
  const X = ctx(pl.start.map(cloneForCombat), pl.attacker, pl.turn, rec, { seed: pl.seed, over: pl.over, rules: pl.rules }); runCombatCore(X); resetRng();
  const neg = (o, who) => { const sw = o.parts.some(k => k.v > 0) && o.parts.some(k => k.v < 0), sum = f => o.parts.reduce((s, k) => s + (f(k) ? k.v : 0), 0); return ((sw && sum(k => (k.st === "a") === (who === "a"))) || sum(() => true)) < 0; };
  const coins = []; for (const z of rec) { const c = z.fx.coin; if (!c) continue; for (const who of ["a", "d"]) { if (who === "d" && c.keptD) continue;
    for (const o of coinGroups(who === "a" ? c.coinsA : c.coinsD)) if (o.p > 0 && o.p < 1 && (neg(o, who) ? !!o.heads : !o.heads)) coins.push({ n: c.n, p: who === "a" ? c.pa : c.pd, uid: who === "a" ? c.a : c.d, idx: o.g }); } }
  return JSON.stringify({ end: rec.length ? rec[rec.length - 1].snap : null, coins }); })`);

let pass = 0, failN = 0;
const ok = (c, name) => { if (c) pass++; else { failN++; console.log("  ✗ " + name); } };
const logs = [];
const M = makeMatches({ log: (...a) => logs.push(a.join(" ")), limited: () => false, hit: () => {}, onEnd: () => {} });

/* 받은 소식에 봐서는 안 되는 카드가 없는가: 공개된 곳(내 손패 · 전장 · 소각장 · 결정 · 쓰러진 유닛 · 전투 시작 그림 · 기록)을 뺀 나머지에 카드 ID가 하나도 없어야 한다 */
function leak(nw, me) {
  const v = JSON.parse(JSON.stringify(nw.view)), bad = [];
  for (const p of v.players) {
    if (p.idx !== me) { if (p.hand.some(h => Object.keys(h).join() !== "uid")) bad.push("상대 손패"); }
    if ("deck" in p) bad.push("덱");
    for (const it of p.field) if (it && it.hid && Object.keys(it).sort().join() !== "hid,uid") bad.push("뒷면 마법");
    if (p.idx === me) delete p.hand;
    delete p.field; delete p.burn; delete p.crystals; delete p.fell;
  }
  delete v.leave;
  const rest = JSON.stringify(v), m = idRe.exec(rest);
  if (m) bad.push("남은 곳에 카드 " + m[1] + " …" + rest.slice(Math.max(0, m.index - 60), m.index + 20));
  return bad;
}
const user = id => ({ id });
const send = (u, id, b) => M.handle(user(u), Object.assign({ id }, b));

async function game(n, ga, gb) {
  const A = "가람" + n, B = "미라" + n;
  const cr = await M.create({ uid: A, deck: { name: A, group: ga, cards: S[ga] } }, { uid: B, deck: { name: B, group: gb, cards: S[gb] } });
  ok(cr.id, "판 만들기"); const id = cr.id, who = [A, B];
  let st = [await send(A, id, { a: "poll", ver: -1 }), await send(B, id, { a: "poll", ver: -1 })];
  const see = async () => { st = [await send(A, id, { a: "poll", ver: -1 }), await send(B, id, { a: "poll", ver: -1 })]; for (const i of [0, 1]) { const L = leak(st[i], i); if (L.length) { ok(false, `새는 곳 없음(${who[i]}): ` + L.join(" / ")); } else pass++; } };
  await see();
  ok(st[0].wait === "mull" && st[0].view.players[0].hand.every(h => h.id) && st[0].view.players[1].hand.every(h => !h.id), "처음: 내 손패만 보인다");
  if (n === 0) {
    ok((await send("남", id, { a: "poll" })).gone === true, "남의 판은 못 본다");
    ok((await send(A, id, { a: "act", fn: "actPlace", v: [st[0].view.players[0].hand[0].uid, 0] })).ok === false, "멀리건 전에는 수를 못 둔다");
  }
  await send(A, id, { a: "mull", u: [st[0].view.players[0].hand[0].uid] });
  await send(B, id, { a: "mull", u: [] });
  await see();
  ok(st[0].wait === "prep", "멀리건 뒤 준비 단계");
  let combats = 0, flips = 0, badCoinTried = false, turnsOut = false, wrongTried = n !== 0;
  for (let guard = 0; guard < 400 && st[0].wait !== "over"; guard++) {
    if (st[0].wait === "prep") {
      const i = st[0].p, me = st[i].view.players[i], foe = 1 - i;
      if (!wrongTried) {
        wrongTried = true;
        ok((await send(who[foe], id, { a: "ready" })).ok === false, "차례가 아닌 사람의 준비 완료 거절");
        ok((await send(who[foe], id, { a: "act", fn: "actPlace", v: [st[foe].view.players[foe].hand[0].uid, 0] })).ok === false, "차례가 아닌 사람의 수 거절");
        const r = await send(who[i], id, { a: "act", fn: "actPlace", v: [st[i].view.players[foe].hand[0].uid, 0] });
        ok(r.ok === false && r.bad === true, "상대 손패의 카드는 낼 수 없다");
        ok((await send(who[i], id, { a: "act", fn: "constructor", v: [] })).ok === false, "모르는 수 거절");
        ok((await send(who[i], id, { a: "act", fn: "actPlace", v: ["x", {}] })).ok === false, "이상한 값 거절");
      }
      if (me.hand.length) await send(who[i], id, { a: "act", fn: "actCrystal", v: [me.hand[me.hand.length - 1].uid] });
      for (let k = 0; k < 6; k++) {
        const v = (await send(who[i], id, { a: "poll", ver: -1 })).view.players[i];
        const slot = v.field.indexOf(null); if (slot < 0 || !v.hand.length) break;
        let placed = false;
        for (const h of v.hand) { const r = await send(who[i], id, { a: "act", fn: "actPlace", v: [h.uid, slot] }); if (r.ok) { placed = true; break; } }
        if (!placed) break;
      }
      ok((await send(who[i], id, { a: "ready" })).ok, "준비 완료");
      await see();
    } else if (st[0].wait === "combat") {
      combats++;
      ok(JSON.stringify(st[0].combat) === JSON.stringify(st[1].combat), "두 사람이 같은 전투 그림을 받는다");
      let cc = JSON.parse(clientCombat(JSON.stringify(st[0].combat)));
      ok(JSON.stringify(cc.end) === JSON.stringify(M.get(id).st.combat.end), "기기가 다시 계산한 전투 = 서버의 전투");
      if (!badCoinTried && cc.coins.length) {
        badCoinTried = true; const c = cc.coins[0];
        ok((await send(who[1 - c.p], id, { a: "coin", n: c.n, uid: c.uid, idx: c.idx })).ok === false, "남의 코인은 다시 던질 수 없다");
        ok((await send(who[c.p], id, { a: "coin", n: c.n, uid: c.uid, idx: 99 })).ok === false, "없는 코인 거절");
      }
      const c = cc.coins.find(x => st[x.p].view.players[x.p].ether >= 1);
      if (c && flips < 6) {
        const r = await send(who[c.p], id, { a: "coin", n: c.n, uid: c.uid, idx: c.idx });
        if (r.ok) { flips++;
          ok(typeof r.heads === "boolean" && r.combat.over[`${c.n}:${c.uid}:${c.idx}`] === r.heads, "다시 던진 결과는 서버가 정한다");
          ok((await send(who[c.p], id, { a: "coin", n: c.n, uid: c.uid, idx: c.idx })).ok === false, "같은 유닛은 교전마다 한 번만");
          const f = await send(who[1 - c.p], id, { a: "poll", ver: -1, en: 0 });
          ok(f.ev.some(e => e.t === "coin" && e.cn === c.n && e.heads === r.heads), "상대도 그 결과를 받는다");
          cc = JSON.parse(clientCombat(JSON.stringify(r.combat)));
          ok(JSON.stringify(cc.end) === JSON.stringify(M.get(id).st.combat.end), "다시 던진 뒤에도 기기의 전투 = 서버의 전투");
        } else ok(false, "코인 다시 던지기: " + r.msg);
      }
      const t = st[0].combat.turn;
      await send(A, id, { a: "cdone", turn: t });
      ok((await send(A, id, { a: "poll", ver: -1 })).wait === "combat", "한 사람만 끝나면 기다린다");
      await send(B, id, { a: "cdone", turn: t });
      await see();
    } else { ok(false, "모르는 단계 " + st[0].wait); break; }
    if (st[0].view.turn > 60) { turnsOut = true; break; }
  }
  if (!turnsOut) {
    ok(st[0].wait === "over" && st[0].result && st[0].result.winner === st[1].result.winner, `판이 끝남 (${ga} vs ${gb} · ${st[0].view.turn}턴 · 전투 ${combats} · 다시 던지기 ${flips})`);
    ok(M.of(A) == null, "끝난 판에서는 풀려난다");
  }
  return { turns: st[0].view.turn, combats, flips, logN: M.get(id).log.length };
}

(async () => {
  const N = +process.argv[2] || 4; const t0 = Date.now(); let acts = 0;
  for (let n = 0; n < N; n++) { const r = await game(n, GROUPS[n % GROUPS.length], GROUPS[(n * 3 + 1) % GROUPS.length]); acts += r.logN; console.log(`  판 ${n + 1}: ${r.turns}턴 · 전투 ${r.combats} · 다시 던지기 ${r.flips} · 수 ${r.logN}`); }
  /* 항복 */
  { const cr = await M.create({ uid: "하나", deck: { name: "하나", group: "B1", cards: S.B1 } }, { uid: "두리", deck: { name: "두리", group: "A1", cards: S.A1 } });
    const r = await send("하나", cr.id, { a: "quit" });
    ok(r.result && r.result.winner === 1 && (await send("두리", cr.id, { a: "poll", ver: -1 })).wait === "over", "항복하면 상대가 이긴다"); }
  /* 2026-11-29 시작 핸드 시한(MATCH.mullMs, 사람마다 처음 물은 때부터): 시간이 다 된 사람은 그대로 시작, 남은 사람은 제 시간까지 기다린다 */
  { const cr = await M.create({ uid: "세나", deck: { name: "세나", group: "B1", cards: S.B1 } }, { uid: "네오", deck: { name: "네오", group: "A1", cards: S.A1 } }), id = cr.id, m = M.get(id);
    const a0 = await send("세나", id, { a: "poll", ver: -1 }), b0 = await send("네오", id, { a: "poll", ver: -1 });
    ok(m.first[0] > 0 && m.first[1] > 0, "시작 핸드 시한: 처음 물은 때를 적는다");
    m.first[0] = Date.now() - M.MATCH.mullMs - 1000;   // 세나만 시간이 다 됨
    M.sweep(); await m.chain;
    ok(m.wait === "mull" && Array.isArray(m.mull[0]) && m.mull[0].length === 0 && m.mull[1] == null, "시간이 다 된 사람만 그대로 시작 · 판은 남은 사람을 기다린다");
    ok((await send("세나", id, { a: "mull", u: [a0.view.players[0].hand[0].uid] })).ok === false, "시간이 지난 뒤의 바꾸기는 거절");
    const bu = b0.view.players[1].hand[0].uid, r = await send("네오", id, { a: "mull", u: [bu] });
    ok(r.ok && r.wait === "prep", "남은 사람이 고르면 준비 단계");
    ok(JSON.stringify(r.view.players[0].hand.map(h => h.uid)) === JSON.stringify(a0.view.players[0].hand.map(h => h.uid)) && !r.view.players[1].hand.some(h => h.uid === bu), "시간이 다 된 사람의 손패는 그대로 · 고른 사람만 바뀜");
    M.sweep(); ok(m.log.filter(e => e.t === "mull").length === 2, "시작 핸드는 한 번만 바꾼다");
    await send("세나", id, { a: "quit" }); }
  { const cr = await M.create({ uid: "루미", deck: { name: "루미", group: GROUPS[2], cards: S[GROUPS[2]] } }, { uid: "카이", deck: { name: "카이", group: "A1", cards: S.A1 } }), id = cr.id, m = M.get(id);
    await send("루미", id, { a: "poll", ver: -1 });   // 카이는 한 번도 묻지 않음 → 판을 만든 때부터 잰다
    m.first[0] = Date.now() - M.MATCH.mullMs - 1000; m.at = Date.now() - M.MATCH.mullMs - 1000;
    M.sweep(); await new Promise(r => setTimeout(r, 0)); await m.chain;
    ok(m.wait === "prep", "둘 다 시간이 다 되면 그대로 시작해 준비 단계로");
    await send("루미", id, { a: "quit" }); }
  console.log(`서버 판 시험: ${pass}개 통과${failN ? " · " + failN + "개 실패" : ""} · ${N}판 ${Date.now() - t0}ms (수 ${acts}개)`);
  M.stop(); process.exit(failN ? 1 : 0);
})().catch(e => { console.error(e); M.stop(); process.exit(1); });
