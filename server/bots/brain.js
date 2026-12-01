/* ETHERION 서버 봇 — 생각하는 일꾼 (2026-12-01, server/bots/index.js가 봇마다 child_process.fork로 띄운다)

   왜 따로: 수읽기(전투를 수백 번 미리 굴리기)는 무겁다. 서버 본체나 판 일꾼(server/matchwork.js)에서 돌리면 다른 판이 느려진다.
   그래서 봇마다 이 일꾼을 하나씩 두고(우선순위를 낮춰), 본체는 결과(둘 수 목록)만 받는다.

   공정하게: 봇이 받는 것은 사람과 같은 "내가 볼 판"(matchwork.js mView)뿐이다 — 상대 손패 · 덱 · 뒷면 마법은 모른다.
   그 판으로 규칙 문맥(tools/balance/harness)에 G를 다시 세우고, 컴퓨터 '어려움'(js/aihard.js aiPrepHard)을 더 깊게(굴리는 횟수 · 짝 수) 돌린다.
   상대 손패 · 덱 자리에는 상대 깃발의 기본 덱에서 뽑은 카드를 채운다(장수만 맞춤 — 어려움은 상대 손패를 장수로만 본다).

   받는 일: { jid, kind: "prep", view, me, deck: {카드 ID: 장수}, deep: { HARD 덧값 } }
            { jid, kind: "mull", view, me }
            { jid, kind: "coin", view, me, combat: 판 소식의 combat, done: [이미 알린 열쇠…] }
   돌려주는 것: coin → { k, p, n, uid, idx: 코인 묶음 번호 | null(넘어가기) } | { none: true } — 전투 차례로 다음 결정 자리(p = 누구의 자리, 상대 자리면 상대 결정을 기다린다)
               prep → { jid, acts: [{ fn, v } | { fn, uid, host }], order: [uid…] | null, stop: bool, ms }
                       stop = 결과를 미리 알 수 없는 수(셔플 · 계략 마법)에서 멈췄다 → 그 수를 둔 뒤 새 판으로 다시 묻는다
               mull → { jid, back: [uid…] } */
"use strict";
const path = require("path");
const { load } = require("../../tools/balance/harness");

const EXTRA = `
  const BOT = { on: false, me: -1, acts: [], order: null, stop: false };
  /* 봇 쪽의 수를 적는다. 전장 자리는 둘 때마다 바뀌므로 칸 번호 대신 카드 번호(uid)로 적고, 보낼 때 그때의 칸으로 바꾼다 */
  for (const name of ["actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actShuffle", "actMove"]) {
    const f = globalThis[name];
    globalThis[name] = function (p, ...a) {
      if (!BOT.on || !p || p.idx !== BOT.me) return f(p, ...a);
      const host = (name === "actEquip" || name === "actBurnField") && p.field[a[name === "actEquip" ? 1 : 0]] ? p.field[a[name === "actEquip" ? 1 : 0]].uid : null;
      const hit = name === "actPlace" ? p.hand.find(x => x.uid === a[0]) : null;
      const r = f(p, ...a);
      if (!r) return r;
      if (name === "actEquip") BOT.acts.push({ fn: name, uid: a[0], host });
      else if (name === "actBurnField") BOT.acts.push({ fn: name, host });
      else if (name === "actPlace") BOT.acts.push({ fn: name, v: [a[0], null] });
      else if (name === "actShuffle") BOT.acts.push({ fn: name, v: [] });
      else if (name === "actMove") BOT.acts.push({ fn: name, v: [a[0], a[1]] });
      else BOT.acts.push({ fn: name, v: [a[0]] });
      if (name === "actShuffle" || (hit && C(hit).type === "hand")) { BOT.stop = true; throw { botStop: true }; }
      return r;
    };
  }
  { const su = settleUpkeep; settleUpkeep = function (p) { if (BOT.on && p && p.idx === BOT.me && !BOT.order) BOT.order = p.field.filter(Boolean).map(x => x.uid); return su(p); }; }
  function botSetup(v, me, myDeck, seed) {
    const rnd = mulberry32(seed >>> 0);
    const pickFrom = cards => { const xs = []; for (const id in cards) for (let k = 0; k < cards[id]; k++) xs.push(id); return xs.length ? xs : null; };
    const reg = {};
    const P = v.players.map(q => {
      const p = JSON.parse(JSON.stringify(q));
      const n = p.deckN || 0; delete p.deckN; delete p.ether;
      if (p.idx === me) {
        const pool = pickFrom(myDeck) || [];
        p.deck = Array.from({ length: n }, () => pool[Math.floor(rnd() * pool.length)]).filter(Boolean);
        p.isAI = true; p.ai = "hard";
      } else {
        const pool = pickFrom(STARTER_DECKS[p.group] || {}) || pickFrom(myDeck) || [];
        p.deck = Array.from({ length: n }, () => pool[Math.floor(rnd() * pool.length)]).filter(Boolean);
        p.hand = p.hand.map(x => (x && x.id ? x : { uid: x.uid, id: pool[Math.floor(rnd() * pool.length)] }));
        p.field = p.field.map(x => (!x || x.hid ? null : x));
        p.isAI = true; p.ai = "hard";
      }
      for (const it of p.hand.concat(p.field)) if (it && it.uid != null) reg[it.uid] = it;
      return p;
    });
    UID = v.uid || 0;
    G = { mode: "bot", turn: v.turn, attacker: v.attacker, rand: rnd, online: false, me, phase: v.phase, log: [], sel: null, reg, fx: { dying: [] }, viewer: me, control: null,
      speed: 0, winner: null, reason: "", cfg: { headless: true, mode: "bot" }, players: P, ready: null, handoff: false, leave: {}, inspect: null, showLog: false,
      econ: null, rules: v.rules || {}, vlog: null, broken: [], kills: (v.kills || [0, 0]).slice() };
    setCombatRules(G.rules);
    return G.players[me];
  }
  async function botPrep(v, me, myDeck, deep, seed) {
    const p = botSetup(v, me, myDeck, seed);
    if (prepIdx() !== me) return JSON.stringify({ acts: [], order: null, stop: false, why: "not my prep" });
    const base = Object.assign({}, HARD);
    Object.assign(HARD, deep || {});
    BOT.on = true; BOT.me = me; BOT.acts = []; BOT.order = null; BOT.stop = false;
    try { await aiPrepHard(p); }
    catch (e) { if (!(e && e.botStop)) throw e; }
    finally { BOT.on = false; Object.assign(HARD, base); resetRng(); }
    return JSON.stringify({ acts: BOT.acts, order: BOT.stop ? null : BOT.order, stop: BOT.stop });
  }
  /* ---------- 펼쳐 보기 (deep.roll = K) ----------
     어려움은 한 장씩 "지금 가장 좋은 수"를 고른다(욕심쟁이). 펼쳐 보기는 첫 수 후보 위쪽 K개를 하나씩 억지로 두고 나머지를 어려움대로 끝까지 둔 뒤,
     끝난 판을 더 많은 굴림(deep.rollSims)으로 같은 씨앗에 재어 가장 좋은 계획을 고른다. 값 = 전투 값 − 핸드를 쓴 값 + 에테르를 쓴 값(어려움의 수 값을 더한 것과 같은 꼴) */
  { const ho = hardOptions;
    hardOptions = function (p) {
      const out = ho(p);
      if (!BOT.on || !p || p.idx !== BOT.me) return out;
      if (!BOT.first) { BOT.first = out; if (BOT.force) { const f = out.filter(a => optKey(a) === BOT.force); BOT.mg = HARD.minGain; HARD.minGain = -1e9; BOT.forced = true; return f.length ? f : out; } }
      else if (BOT.forced) { HARD.minGain = BOT.mg; BOT.forced = false; }
      return out;
    }; }
  const optKey = a => a.kind + ":" + C(a.it).id + ":" + (a.at != null ? a.at : "") + ":" + (a.s != null ? a.s : "");
  async function botRun(v, me, myDeck, deep, seed, force) {
    const p = botSetup(v, me, myDeck, seed);
    const base = Object.assign({}, HARD);
    Object.assign(HARD, deep || {}); delete HARD.roll; delete HARD.rollSims;
    BOT.on = true; BOT.me = me; BOT.acts = []; BOT.order = null; BOT.stop = false; BOT.first = null; BOT.force = force || null; BOT.forced = false;
    try { await aiPrepHard(p); }
    catch (e) { if (!(e && e.botStop)) throw e; }
    finally { BOT.on = false; Object.assign(HARD, base); resetRng(); }
    return { acts: BOT.acts, order: BOT.stop ? null : BOT.order, stop: BOT.stop, first: (BOT.first || []).map(a => ({ k: optKey(a), v: a.v })) };
  }
  function botValue(v, me, myDeck, deep, seed, plan, sims) {
    const p = botSetup(v, me, myDeck, seed);
    const base = Object.assign({}, HARD); Object.assign(HARD, deep || {});
    let used = 0, cost = 0, spells = 0;
    try {
      for (const a of plan.acts) {
        const f = REPLAY_ACTS[a.fn]; if (!f) continue;
        let args;
        if (a.fn === "actEquip" || a.fn === "actBurnField") { const s = p.field.findIndex(x => x && x.uid === a.host); if (s < 0) continue; args = a.fn === "actEquip" ? [a.uid, s] : [s]; }
        else args = a.v;
        const it = (a.fn === "actPlace" || a.fn === "actEquip") ? p.hand.find(x => x.uid === (a.uid != null ? a.uid : a.v[0])) : null;
        if (!f(p, ...args)) continue;
        if (it) { used++; cost += costOf(C(it)); if (C(it).type !== "unit" && C(it).type !== "item") spells++; }
      }
      if (plan.order) { const xs = plan.order.map(u => p.field.find(x => x && x.uid === u)).filter(Boolean); const rest = p.field.filter(x => x && !xs.includes(x)); const f2 = xs.concat(rest); p.field = f2.concat(Array(RULES.slots - f2.length).fill(null)); }
      const base0 = (seed * 2654435761) >>> 0, S = Array.from({ length: sims }, (_, i) => (base0 + i * 7919) >>> 0);
      return hardEval(p, S) - HARD.handW * used + HARD.spendW * cost + HARD.spellBonus * spells * 0.5;
    } finally { Object.assign(HARD, base); resetRng(); }
  }
  async function botPrepRoll(v, me, myDeck, deep, seed) {
    const K = Math.max(0, Math.floor(deep.roll || 0)), sims = Math.max(8, Math.floor(deep.rollSims || 40));
    const g = await botRun(v, me, myDeck, deep, seed, null);
    if (!K || g.stop || !g.first.length) return JSON.stringify(g);
    let best = { plan: g, val: botValue(v, me, myDeck, deep, seed, g, sims) };
    const cands = g.first.filter(a => a.v != null).sort((x, y) => y.v - x.v).map(a => a.k).filter((k, i, xs) => xs.indexOf(k) === i).slice(0, K);
    for (const k of cands) {
      const r = await botRun(v, me, myDeck, deep, seed, k);
      if (r.stop) continue;
      const val = botValue(v, me, myDeck, deep, seed, r, sims);
      if (val > best.val + 0.05) best = { plan: r, val };
    }
    return JSON.stringify(best.plan);
  }
  function botMull(v, me) {
    const p = botSetup(v, me, {}, 1);
    const low = p.hand.filter(it => C(it).lv <= 3).length;
    let back = p.hand.filter(it => C(it).lv >= HARD.mullLv);
    if (low >= 4) back = p.hand.filter(it => C(it).lv >= 7);
    return JSON.stringify(back.map(it => it.uid));
  }
  /* 전투 중 코인 다시 던지기: 사람 기기는 상대가 손해 본 코인을 다시 던질 수 있을 때마다 상대의 결정(던지기 · 넘어가기)을 기다린다(js/game.js 코인 창 decide).
     그래서 봇도 그런 자리마다 하나씩 알려야 한다. 서버가 준 전투(시드 · 시작 판 · 지금까지 받은 다시 던지기)로 전투를 굴려, 아직 정하지 않은 다음 자리를 찾는다.
     고르는 법은 컴퓨터와 같다(값이 가장 큰 손해 코인, 값이 0 이하면 넘어가기). 아래 셋은 js/game.js 화면 절 · server/matchwork.js와 같다 */
  function bCoinSwap(o) { return o.parts.some(k => k.v > 0) && o.parts.some(k => k.v < 0); }
  function bCoinNeg(o, who) { const sum = f => o.parts.reduce((s, k) => s + (f(k) ? k.v : 0), 0); return ((bCoinSwap(o) && sum(k => (k.st === "a") === (who === "a"))) || sum(() => true)) < 0; }
  function bCoinBad(o, who) { return bCoinNeg(o, who) ? !!o.heads : !o.heads; }
  function botCoin(v, me, cb, done) {
    botSetup(v, me, {}, 1);
    const rec = [];
    runCombatCore(ctx(cb.start.map(cloneForCombat), cb.attacker, cb.turn, rec, { seed: cb.seed, over: cb.over || {}, rules: cb.rules || {} }));
    resetRng();
    for (const z of rec) {
      const c = z.fx && z.fx.coin; if (!c) continue;
      for (const who of ["a", "d"]) {
        const pi = who === "a" ? c.pa : c.pd, eth = v.players[pi] && v.players[pi].ether;   // 두 쪽 모두: 앞선 교전의 상대 결정을 기다려야 차례가 맞다
        if (pi == null || (who === "d" && c.keptD)) continue;
        const k = cb.turn + ":" + c.n + ":" + who; if (done.includes(k)) continue;
        const groups = coinGroups(who === "a" ? c.coinsA : c.coinsD);
        const tails = groups.map((o, i) => (bCoinBad(o, who) && o.p > 0 && o.p < 1 ? i : -1)).filter(i => i >= 0);
        if (!tails.length || !(eth >= 1)) continue;   // 사람 기기도 이 자리에서는 묻지 않는다
        const pref = who === "a" ? { a: 2, h: 1, d: 0 } : { d: 2, h: 2, a: 0 };
        const worth = i => { const o = groups[i], g = bCoinNeg(o, who) ? -1 : 1; return o.parts.reduce((s, q) => s + g * q.v + (g * q.v > 0 ? pref[q.st] : 0), 0); };
        const best = tails.slice().sort((x, y) => worth(y) - worth(x))[0];
        return JSON.stringify({ k, p: pi, n: c.n, uid: who === "a" ? c.a : c.d, idx: worth(best) > 0 ? groups[best].g : null });
      }
    }
    return "null";
  }
  this.botPrep = botPrep; this.botPrepRoll = botPrepRoll; this.botMull = botMull; this.botCoin = botCoin;
`;
const ctx = load(path.join(__dirname, "..", "..", "js"), EXTRA);

async function run(job) {
  const t0 = Date.now();
  if (job.kind === "coin") return Object.assign({ jid: job.jid }, JSON.parse(ctx.botCoin(job.view, job.me, job.combat, job.done || [])) || { none: true });
  if (job.kind === "mull") return { jid: job.jid, back: JSON.parse(ctx.botMull(job.view, job.me)) };
  if (job.kind === "prep") {
    ctx.seed((job.seed >>> 0) || 1);
    const r = JSON.parse(await (job.deep && job.deep.roll ? ctx.botPrepRoll : ctx.botPrep)(job.view, job.me, job.deck || {}, job.deep || {}, (job.seed >>> 0) || 1));
    delete r.first;
    return Object.assign({ jid: job.jid, ms: Date.now() - t0 }, r);
  }
  return { jid: job.jid, error: "모르는 일" };
}

let chain = Promise.resolve();
process.on("message", job => { chain = chain.then(() => run(job)).then(say, e => say({ jid: job && job.jid, error: String(e && e.stack || e).slice(0, 400) })); });
function say(msg) { if (process.connected) process.send(msg, e => { if (e) process.exit(0); }); else process.exit(0); }
process.on("disconnect", () => process.exit(0));
say({ ready: true });
