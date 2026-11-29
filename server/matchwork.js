/* ETHERION 서버 일꾼 — 서버가 갖는 온라인 판 (2026-11-29, server/match.js가 child_process.fork로 띄운다)

   왜: 예전 온라인 대전은 두 기기가 시드와 두 덱을 다 갖고 같은 판을 계산했다 — 고친 기기는 상대 손패 · 덱 순서를 볼 수 있었고 방장이 시드를 골랐다.
   이제 판은 서버만 갖는다. 서버가 가진 것은 판 열쇠(난수) · 두 덱 · 지금까지 둔 수의 기록(log)뿐이고,
   수가 하나 들어올 때마다 이 일꾼이 판을 처음부터 기록대로 다시 둬서(검산 일꾼 server/replay.js와 같은 길) 그 수가 규칙에 맞는지 보고,
   기록이 끝난 자리(누군가의 결정을 기다리는 곳)에서 멈춰 두 사람에게 보일 것만 돌려준다.

   받는 일: { jid, key, p0: {name, group, cards}, p1, log: [...] , try: 새로 넣어 본 수의 번호 | null }
     log의 수: { t: "mull", p, u: [uid…] } · { t: "act", p, fn, a } · { t: "ready", p } · { t: "coin", p, turn, n, uid, idx } · { t: "cdone" }
   돌려주는 것: { jid, bad: 번호 }                         그 수는 둘 수 없다(규칙에 어긋남 · 내 차례가 아님)
               { jid, wait: "mull" | "prep" | "combat" | "over", p, views: [0번이 볼 것, 1번이 볼 것], log: [...], combat?, result? }

   무엇을 가리나 (views): 상대 손패는 장수(uid)만 · 두 덱은 장수만(내 덱의 순서도 모른다) · 상대가 뒷면으로 놓은 마법은 전투가 시작될 때까지 자리만
   (내 전장에 [폭풍의 눈]이 있으면 보인다 — js/game.js spellHidden과 같은 규칙). 소각장 · 결정 · 전장의 유닛 · 생명은 원래 공개다.
   전투는 공개된 전장만으로 계산되므로(js/game.js cloneForCombat에 손패 · 덱이 없다) 전투 시작 그림과 전투 시드를 두 기기에 주고 기기가 같은 전투를 그린다.
   전투 시드는 판 난수에서 뽑은 값 하나라 판 난수를 거꾸로 알아낼 수 없다(판 난수는 HMAC 흐름). 코인 다시 던지기의 결과는 서버가 정한다. */
"use strict";
const path = require("path");
const crypto = require("crypto");
const { load } = require("../tools/balance/harness");

/* 게임 규칙 안(vm)에 덧붙이는 것: 기록이 끝난 곳에서 멈추기 · 보일 것만 떠 주기 · 전투 미리 셈 */
const EXTRA = `
  /* 기록대로 두다가 기록이 끝나면 멈춘다(던진다) — 틀린 수도 던진다 */
  replayMull = function (p) {
    const L = G.cfg.replay, e = L[0];
    if (!e) throw { pause: "mull" };
    if (e.t !== "mull" || e.p !== p.idx || !Array.isArray(e.u)) throw { bad: e.i };
    L.shift();
    const u = e.u.filter(x => p.hand.some(it => it.uid === x));
    if (u.length) actMulligan(p, u);
  };
  replayPrep = function (p) {
    const L = G.cfg.replay;
    for (;;) {
      if (!L.length) throw { pause: "prep", p: p.idx };
      const e = L.shift();
      if (!e || e.p !== p.idx) throw { bad: e ? e.i : -1 };
      if (e.t === "ready") return;
      if (e.t !== "act" || !Array.isArray(e.a)) throw { bad: e.i };
      if (e.fn === "order") {   // 핸드 순서 바꾸기(맨 왼쪽 카드를 겨냥하는 마법이 있어 판에 영향)
        const by = new Map(p.hand.map(x => [x.uid, x])), nh = (Array.isArray(e.a[0]) ? e.a[0] : []).map(u => by.get(u)).filter(Boolean);
        if (nh.length !== p.hand.length || new Set(nh).size !== nh.length) throw { bad: e.i };
        p.hand = nh; continue;
      }
      const f = Object.prototype.hasOwnProperty.call(REPLAY_ACTS, e.fn) ? REPLAY_ACTS[e.fn] : null;
      if (!f || !f(p, ...e.a.slice(0, 3))) throw { bad: e.i };
    }
  };
  { const rc = runCombat;
    runCombat = async function () {
      const L = G.cfg.replay, k = L.findIndex(e => e.t === "cdone");
      if (k < 0) throw { pause: "combat" };
      L.splice(0, k + 1);   // 이 전투의 코인 기록은 cfg.replayAll로 읽는다(replayCoins)
      return rc();
    }; }
  /* js/game.js 화면 절의 것과 같다(코인의 손해인 면 · 폭풍의 눈) */
  function mCoinSwap(o) { return o.parts.some(k => k.v > 0) && o.parts.some(k => k.v < 0); }
  function mCoinNeg(o, who) { const sum = f => o.parts.reduce((s, k) => s + (f(k) ? k.v : 0), 0); return ((mCoinSwap(o) && sum(k => (k.st === "a") === (who === "a"))) || sum(() => true)) < 0; }
  function mCoinBad(o, who) { return mCoinNeg(o, who) ? !!o.heads : !o.heads; }
  function mEye(vi) { const me = G.players[vi]; return !!(me && me.field.some(it => isUnit(it) && C(it).gift && C(it).gift.u === "eye")); }
  /* i번 사람에게 보일 판 */
  function mView(i) {
    const g = G, eye = mEye(i), cp = x => JSON.parse(JSON.stringify(x));
    return JSON.stringify({ turn: g.turn, phase: g.phase, attacker: g.attacker, winner: g.winner, reason: g.reason, uid: UID, rules: g.rules || {}, kills: g.kills, leave: g.leave || {},
      players: g.players.map(p => {
        const o = cp(p);
        delete o.deck; o.deckN = p.deck.length;
        if (p.idx !== i) o.hand = p.hand.map(it => ({ uid: it.uid }));
        o.field = p.field.map(it => (!it ? null : (isSpell(it) && p.idx !== i && g.phase !== "combat" && !eye) ? { uid: it.uid, hid: 1 } : cp(it)));
        o.ether = ether(p);
        return o;
      }) });
  }
  function mLog() { return JSON.stringify(G.log); }
  /* 전투를 기다리는 자리: 전투 시작 그림 · 전투 시드 · 지금까지 받은 코인 다시 던지기(하나씩 규칙을 보고, 결과는 서버가 정한다) */
  function mCombat() {
    const seed = (GRand() * 4294967296) >>> 0, over = {}, start = G.players.map(cloneForCombat);
    const run = () => { const rec = []; const X = ctx(start.map(cloneForCombat), G.attacker, G.turn, rec, { seed, over, rules: G.rules }); runCombatCore(X); resetRng(); return rec; };
    let rec = run(), maxN = -1; const done = new Set(), coins = [];
    for (const e of G.cfg.replay) {
      if (!e || e.t !== "coin") continue;
      let ok = false, heads = null;
      const st = rec.find(z => z.fx.coin && z.fx.coin.n === e.n), c = st && st.fx.coin;
      const who = !c ? null : e.uid === c.a && e.p === c.pa ? "a" : e.uid === c.d && e.p === c.pd ? "d" : null;
      if (who && e.turn === G.turn && e.n >= maxN && !(who === "d" && c.keptD) && !done.has(e.n + ":" + e.uid)) {
        const gr = coinGroups(who === "a" ? c.coinsA : c.coinsD).find(o => o.g === e.idx), P = G.players[e.p];
        if (gr && P && ether(P) >= 1 && gr.p > 0 && gr.p < 1 && mCoinBad(gr, who)) {
          done.add(e.n + ":" + e.uid); maxN = e.n;
          heads = reflipRand(e.n, e.uid, e.idx) < gr.p; over[e.n + ":" + e.uid + ":" + e.idx] = heads; P.spent += 1;
          rec = run(); ok = true;
        }
      }
      coins.push({ i: e.i, ok, heads });
    }
    return JSON.stringify({ seed, start, over, coins, attacker: G.attacker, turn: G.turn, rules: G.rules || {}, end: rec.length ? rec[rec.length - 1].snap : null });
  }
  this.mView = mView; this.mLog = mLog; this.mCombat = mCombat;
`;
const ctx = load(path.join(__dirname, "..", "js"), EXTRA);

/* 판 난수: 열쇠로 만든 흐름(HMAC-SHA256) — 내놓은 값 몇 개로 다음 값을 알 수 없다 */
function stream(key) {
  let i = 0, buf = null, o = 32;
  return () => { if (o >= 32) { buf = crypto.createHmac("sha256", key).update("r" + i++).digest(); o = 0; } const v = buf.readUInt32BE(o); o += 4; return v / 4294967296; };
}

async function run(job) {
  const out = { jid: job.jid };
  const key = Buffer.from(String(job.key || ""), "hex");
  const log = (Array.isArray(job.log) ? job.log : []).map((e, i) => Object.assign({}, e, { i }));
  const side = d => ({ name: String(d.name), group: d.group, cards: d.cards, isAI: false });
  let paused = null;
  try {
    ctx.seed(1);
    await ctx.playHeadless({ rand: stream(key), seed: crypto.createHmac("sha256", key).update("reflip").digest().readUInt32BE(0), verify: true,
      replay: log.slice(), replayAll: log.slice(), p0: side(job.p0), p1: side(job.p1) });
    paused = { pause: "over" };
  } catch (e) {
    if (e && e.pause) paused = e;
    else if (e && e.bad != null) { out.bad = e.bad; return out; }
    else if (job.try != null) { out.bad = job.try; out.why = String(e && e.message || e).slice(0, 120); return out; }   // 이상한 값으로 규칙 안에서 오류가 난 수
    else { out.error = String(e && e.message || e).slice(0, 200); return out; }
  }
  const G = ctx.getG();
  out.wait = paused.pause; out.p = paused.p == null ? null : paused.p;
  if (paused.pause === "combat") {
    out.combat = JSON.parse(ctx.mCombat());
    const badCoin = out.combat.coins.find(c => !c.ok);
    if (badCoin) { out.bad = badCoin.i; delete out.wait; return out; }
  }
  if (paused.pause !== "over" && job.try != null && G.cfg.replay.some(e => e && e.t !== "coin")) { out.bad = job.try; delete out.wait; return out; }   // 멈춘 자리 뒤에 남은 수 = 차례가 아닌 수
  out.views = [JSON.parse(ctx.mView(0)), JSON.parse(ctx.mView(1))];
  out.log = JSON.parse(ctx.mLog());
  if (paused.pause === "over") out.result = { winner: G.winner, reason: G.reason, turn: G.turn, broken: (G.broken || []).slice(), kills: (G.kills || [0, 0]).slice() };
  return out;
}

let chain = Promise.resolve();   // 판은 하나씩 (규칙 안의 G가 하나뿐이다)
process.on("message", job => { chain = chain.then(() => run(job)).then(say, e => say({ jid: job && job.jid, error: String(e && e.message || e).slice(0, 200) })); });
function say(msg) { if (process.connected) process.send(msg, e => { if (e) process.exit(0); }); else process.exit(0); }
process.on("disconnect", () => process.exit(0));
say({ ready: true });
