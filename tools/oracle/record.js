/* ETHERION 정답 기록기 — 기준 JS(b7deed93)를 화면 없이 돌려 C#이 한 걸음씩 견줄 정답 묶음을 쓴다.
   node tools/oracle/record.js <rng|fights|matches|aideck|online|all> [--smoke] [--out <폴더>] [--jobs n] [--limit n]
     기본 출력 tools/oracle/golden/ · --smoke는 golden/smoke/(커밋하는 작은 묶음)
     --jobs n   경우를 n개의 자식 프로세스로 나눠 돌린다. 출력은 늘 정해진 차례(묶음 · id)라 --jobs 1과 바이트가 같다
     --limit n  묶음마다 앞의 n개만(명령이 끝까지 도는지 빨리 볼 때)
     시험용: --mathseed n(판마다 ctx.seed(n), 기본 1) · --wording off(판을 서버 검산의 파일 목록으로) · --fill-rounds n(덮개 채우기 상한)
   all = rng · fights · matches · aideck · online · coverage.json. --smoke · --limit 없는 all은 덮개 채우기까지(큰 묶음 전체는 --jobs 6에서 15~20분 — README).
   형식은 README "정답 묶음"과 .superpowers/sdd/…/golden-formats.md. 모든 줄은 canon.js의 정규 JSON.

   경우마다 vm 문맥을 새로 읽는다(판 · 전투 사이에 남는 전역이 없게 — --jobs로 경우가 다른 차례로 돌아도 같은 줄).
   기록 방법(게임 함수를 vm 안에서 감싼다 — js/는 고치지 않는다):
     actMulligan · aiPrep · aiPrepHard · runCombat → timeline 사건
     replayMull · replayPrep → 사람 쪽(봇)이 두는 곳. 봇(bot.js)이 고르고 REPLAY_ACTS · actMulligan으로 둔다
     replayCoins → 봇의 코인 다시 던지기(원래 replayCoins로 하나씩 적용) · 마지막 전투 기록(steps)
     ctx → 전투 시드 · 전투 시작 전장(덮개) · SPELL_OPS의 각 op → 발동 수(진짜 전투의 X만)
   require("./record")는 시험이 쓰는 다시 두기(replayMatch · replayFight · replayAideck)를 준다. */
"use strict";
const fs = require("fs");
const path = require("path");
const zlib = require("zlib");
const crypto = require("crypto");
const { fork } = require("child_process");
const { loadRules, ROOT, assertBaseline } = require("./load");
const { canon, raw } = require("./canon");
const { makeBot } = require("./bot");
const S = require("./scenarios");

const GOLDEN = path.join(__dirname, "golden");
const SETS = ["rng", "fights", "matches", "aideck", "online"];
const FILES = { rng: "rng.jsonl", fights: "fights.jsonl.gz", matches: "matches.jsonl.gz", aideck: "aideck.jsonl", online: "online.jsonl.gz" };
const GIFT_SKIP = new Set(["evName", "evText"]);
const ITEM_SKIP = new Set(["id", "n", "g", "lv", "cat", "cls", "icon", "a", "d", "h", "co", "desc", "prev", "ev9", "limit", "special"]);
const text = f => fs.readFileSync(f, "utf8").replace(/\r\n/g, "\n");   // 작업 폴더는 core.autocrlf로 CRLF일 수 있다
const GAME = text(path.join(ROOT, "js", "game.js"));
const MATCHWORK = path.join(ROOT, "server", "matchwork.js");

/* ---------- vm 문맥 ---------- */
/* 화면 절의 코인 손해 판정(coinSwap · coinNeg · coinBad, game.js 1672~1674)을 글 그대로 가져온다 — 로더가 화면 절을 잘라 없다 */
const COIN_SRC = ["coinSwap", "coinNeg", "coinBad"].map(n => {
  const m = GAME.match(new RegExp(`^function ${n}\\(.*$`, "m"));
  if (!m) throw new Error(`record.js: game.js에서 function ${n}을 찾지 못했다`);
  return m[0];
}).join("\n");
/* server/matchwork.js의 판 난수 stream(key)도 글 그대로 */
const STREAM_SRC = (() => {
  const m = text(MATCHWORK).match(/\nfunction stream\(key\) \{[\s\S]*?\n\}\n/);
  if (!m) throw new Error("record.js: server/matchwork.js에서 stream()을 찾지 못했다");
  return m[0];
})();
const stream = new Function("crypto", STREAM_SRC + "; return stream;")(crypto);
const reflipSeedOf = key => crypto.createHmac("sha256", key).update("reflip").digest().readUInt32BE(0);   // matchwork.js run()과 같다

function context({ wording = true, mathseed = 1 } = {}) {
  const V = loadRules({ wording });
  V.seed(mathseed);
  V.ev(COIN_SRC + `
    this.__st = () => ({ turn: G.turn, attacker: G.attacker, phase: G.phase, uid: UID, players: G.players });`);
  V.api = V.ev(`({ canPlay, crysOpen, equipHosts, shuffleBlock, ether, C, isUnit, coinGroups, coinBad, REPLAY_ACTS, CARDS, pinModesOf })`);
  /* SPELL_OPS의 op마다 발동 수: ops.get(X)가 있는 X(진짜 전투)만 센다 — 컴퓨터의 미리 셈(X.rec 없음)은 세지 않는다 */
  V.ops = new WeakMap();
  const SO = V.ev("SPELL_OPS");
  for (const k of Object.keys(SO)) {
    const f = SO[k];
    SO[k] = function (X, ...a) { const c = V.ops.get(X); if (c) c[k] = (c[k] || 0) + 1; return f.call(this, X, ...a); };
  }
  return V;
}
const stOf = V => raw(canon(V.__st()));
const bump = (o, k, n = 1) => { o[k] = (o[k] || 0) + n; };
function fieldIds(P) {
  const ids = [];
  for (const p of P) for (const it of p.field) if (it) { ids.push(it.id); if (it.item) ids.push(it.item.id); }
  return ids;
}

/* ---------- 판 ---------- */
/* spec: { seed, verify, p0, p1, rules? } (온라인이면 { key }) · deciders: [봇 | null(컴퓨터)] → { timeline, result, log?, cov, g }
   hooks(짠 판 — crafted.js만): 봇의 수 { look: true } → timeline에 hooks.look(p) · { quit: true } → hooks.quit(p) 뒤 { t: "surrender", who, state }(준비를 끝낸다)
     · hooks.refused가 있으면 둘 수 없는 수도 { t: "act", who, fn, a, ok: false, why?, state }로 남긴다(why = hooks.refused(p, 수)).
   spec.rules가 있으면 판 cfg.rules(원정 판 규칙 — startMatch 850 rules: cfg.rules || {}). 정답 묶음(scenarios.js)의 경우에는 없다 */
async function playMatch(V, spec, deciders, { online = false, hooks = null } = {}) {
  const A = V.api, tl = [], log = online ? [] : null, cov = { cards: {}, ops: {} };
  const O = { actMulligan: V.actMulligan, aiPrep: V.aiPrep, aiPrepHard: V.aiPrepHard, runCombat: V.runCombat, ctx: V.ctx, castHand: V.castHand, replayCoins: V.replayCoins };
  let cur = null;
  const st = () => stOf(V);
  V.actMulligan = function (p, uids) { const r = O.actMulligan(p, uids); tl.push({ t: "mull", who: p.idx, u: Array.from(uids), state: st() }); return r; };
  V.aiPrep = async function (p) { await O.aiPrep(p); tl.push({ t: "ai", who: p.idx, state: st() }); };
  V.aiPrepHard = async function (p) { await O.aiPrepHard(p); tl.push({ t: "ai", who: p.idx, state: st() }); };
  V.castHand = function (p, i) { const id = p.hand[i] && p.hand[i].id, r = O.castHand(p, i); if (r && id) bump(cov.cards, id); return r; };
  V.replayMull = function (p) {
    const u = deciders[p.idx].mulligan(p, A);
    if (log) log.push({ t: "mull", p: p.idx, u: u.slice() });
    if (u.length) V.actMulligan(p, u);
  };
  V.replayPrep = function (p) {
    const d = deciders[p.idx];
    for (let k = 0; ; k++) {
      const m = d.prep(p, A, k);
      if (m.ready) { tl.push({ t: "ready", who: p.idx }); if (log) log.push({ t: "ready", p: p.idx }); return true; }
      if (m.look || m.quit) {
        if (!hooks) throw new Error("봇이 look · quit을 냈는데 hooks가 없다(짠 판만)");
        if (m.look) { tl.push(hooks.look(p)); continue; }
        hooks.quit(p);
        tl.push({ t: "surrender", who: p.idx, state: st() });
        return true;   // loop가 G.phase === "over"를 보고 멈춘다(game.js 985)
      }
      if (m.order) {
        applyOrder(p, m.order);
        tl.push({ t: "order", who: p.idx, hand: m.order.slice(), state: st() });
        if (log) log.push({ t: "act", p: p.idx, fn: "order", a: [m.order.slice()] });
        continue;
      }
      if (!Object.prototype.hasOwnProperty.call(A.REPLAY_ACTS, m.fn)) throw new Error(`봇이 모르는 수 ${m.fn}`);
      const before = canon(V.__st());
      if (!A.REPLAY_ACTS[m.fn](p, ...m.a)) {
        if (canon(V.__st()) !== before) throw new Error(`${m.fn}(${JSON.stringify(m.a)})이 false를 돌려주고도 판을 바꿨다 — 실패한 수를 기록에서 뺄 수 없다`);
        if (hooks && hooks.refused) tl.push({ t: "act", who: p.idx, fn: m.fn, a: m.a.slice(), ok: false, why: hooks.refused(p, m), state: st() });
        continue;   // 둘 수 없는 수(판은 그대로) — 기록하지 않는다(짠 판은 위에서 ok: false로 남긴다)
      }
      tl.push({ t: "act", who: p.idx, fn: m.fn, a: m.a.slice(), state: st() });
      if (log) log.push({ t: "act", p: p.idx, fn: m.fn, a: m.a.slice() });
    }
  };
  V.ctx = function (P, ai, turn, rec, opts) {
    const X = O.ctx(P, ai, turn, rec, opts);
    if (cur && Array.isArray(rec)) {
      if (cur.seed == null) { cur.seed = opts.seed; cur.start = fieldIds(P); }
      V.ops.set(X, {});
    }
    return X;
  };
  V.replayCoins = function (rec, X, run, over) {
    const G = V.getG();
    for (let lastN = 0; ;) {
      const s0 = rec.find(z => z.fx.coin && z.fx.coin.n > lastN);
      if (!s0) break;
      const n = s0.fx.coin.n;
      for (const who of ["a", "d"]) {
        const c = rec.find(z => z.fx.coin && z.fx.coin.n === n).fx.coin;
        const pi = who === "a" ? c.pa : c.pd, d = deciders[pi], P = G.players[pi];
        if (!d || (who === "d" && c.keptD) || A.ether(P) < 1) continue;
        const uid = who === "a" ? c.a : c.d;
        const groups = A.coinGroups(who === "a" ? c.coinsA : c.coinsD).filter(o => o.p > 0 && o.p < 1 && A.coinBad(o, who));
        const gr = d.coin(P, who, groups, A, { turn: G.turn, n, uid });
        if (!gr) continue;
        const e = { t: "coin", turn: G.turn, n, p: pi, uid, idx: gr.g };
        tl.push(e);
        if (log) log.push({ t: "coin", p: pi, turn: e.turn, n, uid, idx: e.idx });
        const keep = G.cfg.replayAll, spent = P.spent;
        G.cfg.replayAll = [e];
        try { ({ rec, X } = O.replayCoins(rec, X, run, over)); } finally { G.cfg.replayAll = keep; }
        if (P.spent !== spent + 1) throw new Error(`코인 다시 던지기 ${JSON.stringify(e)}가 적용되지 않았다`);
      }
      lastN = n;
    }
    cur.steps = raw(canon(rec));
    for (const id of cur.start) bump(cov.cards, id);
    const oc = V.ops.get(X) || {};
    for (const k in oc) bump(cov.ops, k, oc[k]);
    return { rec, X };
  };
  V.runCombat = async function () {
    cur = { turn: V.getG().turn, seed: null, start: null, steps: null };
    await O.runCombat();
    if (cur.steps == null || cur.seed == null) throw new Error("runCombat이 replayCoins · ctx를 지나지 않았다");
    tl.push({ t: "combat", turn: cur.turn, seed: cur.seed, steps: cur.steps, state: st() });
    if (log) log.push({ t: "cdone" });
    cur = null;
  };
  const side = c => ({ name: c.name, group: c.group, cards: Object.fromEntries(c.cards), isAI: c.isAI, ai: c.ai });
  const cfg = { mode: "ai", speed: 0, headless: true, seed: spec.seed, verify: !!spec.verify, replay: [], replayAll: [], p0: side(spec.p0), p1: side(spec.p1) };
  if (spec.rules) cfg.rules = JSON.parse(JSON.stringify(spec.rules));
  if (online) { const key = Buffer.from(spec.key, "hex"); Object.assign(cfg, { rand: stream(key), seed: reflipSeedOf(key), verify: true }); }
  const g = V.startMatch(cfg);
  tl.push({ t: "start", state: st() });
  await V.loop(g);
  if (g.phase !== "over") throw new Error(`판이 끝나지 않았다(phase ${g.phase})`);
  tl.push({ t: "end", state: st() });
  const result = { winner: g.winner, turn: g.turn, broken: Array.from(g.broken), kills: Array.from(g.kills) };
  if (online) result.reason = g.reason;
  return { timeline: tl, result, log, cov, g };
}
function applyOrder(p, uids) {
  const by = new Map(p.hand.map(x => [x.uid, x])), nh = uids.map(u => by.get(u));
  if (nh.length !== p.hand.length || nh.some(x => !x) || new Set(uids).size !== uids.length) throw new Error(`핸드 순서 ${JSON.stringify(uids)}가 핸드의 순열이 아니다`);
  p.hand.splice(0, p.hand.length, ...nh);   // 화면 handReorder처럼 같은 배열을 다시 늘어놓는다
}
const randomDeciders = spec => spec.bots.map(s => (s == null ? null : makeBot(s)));
/* 정답 줄의 timeline에서 사람 쪽(봇) 수만 차례로 읽어 다시 둔다 */
function scriptDeciders(line) {
  const human = i => !line[`p${i}`].isAI;
  const q = line.timeline.filter(e => (["mull", "act", "order", "ready"].includes(e.t) && human(e.who)) || (e.t === "coin" && human(e.p)));
  let at = 0;
  const mk = i => ({
    mulligan() { const e = q[at]; if (e && e.t === "mull" && e.who === i) { at++; return e.u.slice(); } return []; },
    prep() {
      const e = q[at++];
      if (!e || e.who !== i || e.t === "mull") throw new Error(`다시 두기: ${i}번의 준비 수가 기록에 없다(${at - 1}번째 ${e ? e.t + "/" + e.who : "끝"})`);
      return e.t === "ready" ? { ready: true } : e.t === "order" ? { order: e.hand } : { fn: e.fn, a: e.a };
    },
    coin(P, who, groups, A, x) {
      const e = q[at];
      if (!(e && e.t === "coin" && e.p === P.idx && e.turn === x.turn && e.n === x.n && e.uid === x.uid)) return null;
      at++;
      const g = groups.find(o => o.g === e.idx);
      if (!g) throw new Error(`다시 두기: 코인 ${JSON.stringify(e)}를 다시 던질 수 없다`);
      return g;
    }
  });
  return { deciders: [0, 1].map(i => (human(i) ? mk(i) : null)), left: () => q.length - at };
}
const matchLine = (spec, r) => canon({ id: spec.id, set: spec.set, seed: spec.seed, verify: spec.verify, p0: spec.p0, p1: spec.p1, timeline: r.timeline, result: r.result });
async function runMatch(spec, opt) {
  const r = await playMatch(context({ wording: opt.wording, mathseed: opt.mathseed }), spec, randomDeciders(spec));
  return { lines: [matchLine(spec, r)], cov: r.cov };
}
async function replayMatch(text, opt = {}) {
  const line = JSON.parse(text), sc = scriptDeciders(line);
  const r = await playMatch(context({ wording: opt.wording !== false, mathseed: opt.mathseed || 1 }), line, sc.deciders);
  if (sc.left()) throw new Error(`다시 두기: 기록의 사람 쪽 수 ${sc.left()}개가 남았다`);
  return matchLine(line, r);
}

/* ---------- 온라인(서버가 갖는 판) ---------- */
/* online 줄: { id, key, p0, p1, log, views: [{ after, who, view }], logs: [{ after, log: G.log }], textOff: { 카드 id: wording 끔 글 }, result }
   살아 있는 판: wording 끔 문맥에서 server/matchwork.js와 같은 cfg(HMAC 판 난수 · reflip 시드 · verify · 둘 다 사람)로 봇 둘이 두고
   match.js가 쌓는 것과 같은 수 기록(log)을 만든다. 보일 판(views)과 결과는 진짜 server/matchwork.js를 띄워 log 앞부분마다 물어 얻는다. */
let MW = null;
function matchwork() {
  if (MW) return MW;
  const env = Object.assign({}, process.env); delete env.STATGUIDE_OFF;
  const w = fork(MATCHWORK, [], { env, stdio: ["ignore", "ignore", "inherit", "ipc"] });
  const waiting = new Map(); let jid = 0, ready;
  const up = new Promise(r => { ready = r; });
  w.on("message", m => { if (m.ready) ready(); else if (waiting.has(m.jid)) { waiting.get(m.jid)(m); waiting.delete(m.jid); } });
  w.on("exit", () => { for (const r of waiting.values()) r({ error: "matchwork.js가 끝났다" }); waiting.clear(); MW = null; });
  MW = { w, ask: async job => { await up; return new Promise(r => { job.jid = ++jid; waiting.set(job.jid, r); w.send(job); }); } };
  return MW;
}
function stopMatchwork() { if (MW) { MW.w.kill(); MW = null; } }
/* 판 기록 글의 카드 글(c.text): 진짜 서버(matchwork.js — harness, wording 끔)와 C#의 데이터(wording 켬, export.js)가 다른 카드가 있다(js/wording.js).
   logs가 있는 줄에 그 판의 글에 나온 카드만 { id: wording 끔 글 }로 남긴다(textOff) — C# 견줌이 제 데이터 글을 이 글로 바꿔 읽는다 */
let TEXT_DIFF = null;
function textDiff() {
  if (TEXT_DIFF) return TEXT_DIFF;
  const A = loadRules({ wording: true }).ev("CARDS"), B = loadRules({ wording: false }).ev("CARDS");
  TEXT_DIFF = [];
  for (const id of Object.keys(A)) if (B[id] && A[id].text !== B[id].text && B[id].text) TEXT_DIFF.push([id, B[id].text]);
  return TEXT_DIFF;
}
const mwDeck = c => ({ name: c.name, group: c.group, cards: Object.fromEntries(c.cards) });
async function runOnline(spec, opt) {
  const r = await playMatch(context({ wording: false, mathseed: opt.mathseed }), spec, randomDeciders(spec), { online: true });
  const mw = matchwork(), views = [], logs = [];
  for (let after = -1; after < r.log.length; after++) {
    if (after === 0) continue;   // 두 멀리건은 함께 들어간다(server/match.js mullGo) — 하나만 든 자리는 서버에 없다
    const a = await mw.ask({ key: spec.key, p0: mwDeck(spec.p0), p1: mwDeck(spec.p1), log: r.log.slice(0, after + 1), try: null });
    if (!a.views || a.bad != null || a.error) throw new Error(`${spec.id}: matchwork가 log ${after}까지를 받지 않았다 ${JSON.stringify({ bad: a.bad, error: a.error, why: a.why })}`);
    for (const who of [0, 1]) views.push({ after, who, view: a.views[who] });
    logs.push({ after, log: a.log });   // 서버 계획 Task 16: 판 기록 글(mLog — G.log)도 멈춘 자리마다
    if (after === r.log.length - 1) {
      if (a.wait !== "over") throw new Error(`${spec.id}: 끝난 판의 log를 matchwork가 끝나지 않았다고 한다(${a.wait})`);
      const want = Object.assign({ reason: a.result.reason }, r.result);
      if (canon(a.result) !== canon(want)) throw new Error(`${spec.id}: 살아 있는 판과 matchwork의 결과가 다르다 ${canon(r.result)} / ${canon(a.result)}`);
      r.result = a.result;
    }
  }
  const p = c => ({ name: c.name, group: c.group, cards: c.cards, isAI: false, ai: null });
  const said = logs.map(x => x.log.map(l => l.text).join("\n")).join("\n"), textOff = {};
  for (const [id, t] of textDiff()) if (said.includes(t)) textOff[id] = t;
  return { lines: [canon({ id: spec.id, key: spec.key, p0: p(spec.p0), p1: p(spec.p1), log: r.log, views, logs, textOff, result: r.result })], cov: r.cov };
}

/* ---------- 전투 ---------- */
/* 시험 도구(tools/goblin/test.js)의 prep · fight와 같다: 유닛마다 resetTurn → ctx(P, ai, turn, [], { seed }) → runCombatCore */
function fight(V, sides, ai, turn, seed) {
  const P = JSON.parse(JSON.stringify(sides));
  for (const p of P) for (const it of p.field) if (it && V.api.isUnit(it)) V.resetTurn(it);
  const X = V.ctx(P, ai, turn, [], { seed });
  V.ops.set(X, {});
  V.runCombatCore(X);
  V.resetRng();
  return X;
}
const A2_RE = /(^|-)A2(-|$)/, G3_RE = /(^|-)G3(-|$)/;
/* R14: 규칙 코드가 evName 글에서 읽는 능력 — 기준 커밋에서 evName/evText를 정규식으로 읽는 규칙 자리는 이 둘뿐이다
   (engine.js · game.js 규칙 절 · aihard.js · aideck.js · 옮길 데이터 함수. cards.js abilSlotsOf의 "evName" 칸은 이 능력 자체의 칸이다).
     amp       [증폭 N]: engine.js 42 abilRaw — gift · 아이템 evName이 /^증폭/
     lifeEquip 장착할 때 [생명 +N]: game.js 189 actEquip — 아이템 evName이 /^생명 \+/
   그 밖의 evName이 나오면 열쇠를 정하지 못하므로 멈춘다(조용히 vanilla로 두지 않는다) */
const EV_TAGS = { gift: [[/^증폭/, "amp"]], item: [[/^증폭/, "amp"], [/^생명 \+/, "lifeEquip"]] };
function evTag(id, where, o) {
  if (!o || !o.evName) { if (o && o.evText) throw new Error(`fightTags: ${id}의 ${where}에 evName 없는 evText — 규칙에 어떤 능력인지 정하지 않았다`); return null; }
  const hit = EV_TAGS[where].find(([re]) => re.test(o.evName));
  if (!hit) throw new Error(`fightTags: ${id}의 ${where}.evName "${o.evName}"이 어떤 규칙 능력인지 모른다(EV_TAGS에 더한다)`);
  return hit[1];
}
/* 기능 열쇠: 전투에 나온 카드(시작 전장 · 아이템 · 전투가 부른 토큰 · 끝 전장)의 gift 열쇠 · 아이템 능력 열쇠 · evName 능력(amp · lifeEquip)
   · op 이름 · u:<유니크> · aura · pin · flag:<깃발> */
function fightTags(V, sides, X) {
  const CARDS = V.api.CARDS, ids = new Set(fieldIds(sides).concat(fieldIds(X.P)));
  for (const k in X.toks) ids.add(X.toks[k]);
  const tags = new Set();
  for (const id of ids) {
    const c = CARDS[id];
    if (!c) throw new Error(`fightTags: 모르는 카드 ${id}`);
    for (const k in c.gift || {}) if (!GIFT_SKIP.has(k)) tags.add(k === "u" ? "u:" + c.gift.u : k);
    if (c.gift && (c.gift.aura || c.gift.auraG)) tags.add("aura");
    if (c.type === "item" && c.item) for (const k in c.item) if (!ITEM_SKIP.has(k)) tags.add(k);
    for (const t of [evTag(id, "gift", c.gift), c.type === "item" ? evTag(id, "item", c.item) : null]) if (t) tags.add(t);
    for (const o of c.ops || []) tags.add(o.op);
    if (Object.keys(V.api.pinModesOf(c) || {}).length) tags.add("pin");
    if (c.type === "unit") {   // engine.js a2Holy · mrWet(id 꼴로 본다) · A1_DWARF(group)
      if (c.g === "A2" || A2_RE.test(id)) tags.add("flag:A2");
      if (c.g === "G3" || G3_RE.test(id)) tags.add("flag:G3");
      if (c.group === "B2") tags.add("flag:B2");
    }
  }
  for (const s of sides) if (s.light != null) tags.add("flag:A2");   // [새벽빛]: 천족 깃발 플레이어 몫
  return tags.size ? [...tags].sort() : ["vanilla"];
}
function fightOut(V, spec) {
  const X = fight(V, spec.sides, spec.ai, spec.turn, spec.seed);
  const cov = { cards: {}, ops: {} };
  for (const id of fieldIds(spec.sides)) bump(cov.cards, id);
  const oc = V.ops.get(X); for (const k in oc) bump(cov.ops, k, oc[k]);
  const line = canon({ id: spec.id, set: spec.set, tags: fightTags(V, spec.sides, X), seed: spec.seed, ai: spec.ai, turn: spec.turn, sides: spec.sides, steps: X.rec, after: X.P });
  return { lines: [line], cov };
}
const runFight = spec => fightOut(context(), spec);
const replayFight = text => fightOut(context(), JSON.parse(text)).lines[0];

/* ---------- aideck ---------- */
function aideckLine(V, x) {
  const r = V.aiDeckFor(x.group, x.myGroup, Object.fromEntries(x.player), { scale: x.scale, seed: x.seed });
  return canon({ group: x.group, myGroup: x.myGroup, player: x.player, seed: x.seed, scale: x.scale, out: S.pairsOf(r.cards), score: r.score, target: r.target, ratio: r.ratio, base: r.base });
}
const runAideck = spec => ({ lines: [aideckLine(context(), spec)], cov: null });
const replayAideck = text => aideckLine(context(), JSON.parse(text));
function deckScoreLine(V) {
  const ds = V.ev("deckScore"), G = V.ev("GROUP_IDS"), SD = V.ev("STARTER_DECKS"), HD = V.ev("HARD_DECKS"), scores = {};
  for (const g of G) { scores[g] = ds(SD[g]); scores[g + ":elite"] = ds(HD[g]); }
  return canon({ kind: "deckScore", scores });
}

/* ---------- 난수 ---------- */
const M32_SEEDS = [0, 1, 2, 3, 7, 42, 777, 12345, 65535, 65536, 2147483647, 2147483648, 2654435761, 3735928559, 4294967295];
function runRng() {
  const V = context(), lines = [], m32 = V.ev("mulberry32");
  for (const seed of M32_SEEDS) { const r = m32(seed); lines.push(canon({ kind: "m32", seed, out: Array.from({ length: 20 }, () => r()) })); }
  const R = require("./bot").mulberry32(S.fnv("rng|reflip"));
  for (let i = 0; i < 24; i++) {
    const seed = i < 4 ? [0, 1, 4294967295, 2147483648][i] : Math.floor(R() * 4294967296);
    const turn = 1 + Math.floor(R() * 30), n = 1 + Math.floor(R() * 40), uid = 1 + Math.floor(R() * 120), idx = Math.floor(R() * 4);
    V.ev(`G = { cfg: { seed: ${seed}, verify: true }, turn: ${turn} }`);
    const out = V.ev(`reflipRand(${n}, ${uid}, ${idx})`);
    lines.push(canon({ kind: "reflip", seed, turn, n, uid, idx, out }));
  }
  V.ev("G = null");
  for (let i = 0; i < 6; i++) {
    const key = i === 0 ? "00".repeat(32) : crypto.createHash("sha256").update("etherion-oracle|rng|" + i).digest("hex");
    const r = stream(Buffer.from(key, "hex"));
    lines.push(canon({ kind: "hmac", key, out: Array.from({ length: 40 }, () => r()) }));
  }
  return { lines, cov: null };
}

/* ---------- 경우 하나 ---------- */
async function runCase(spec, opt) {
  switch (spec.kind) {
    case "rng": return runRng();
    case "fight": return runFight(spec);
    case "match": return runMatch(spec, opt);
    case "online": return runOnline(spec, opt);
    case "aideck": return runAideck(spec);
  }
  throw new Error("모르는 경우 " + spec.kind);
}

/* ---------- 쓰기 ---------- */
/* 줄을 1MiB 덩어리로 모아 쓴다(.gz는 Node zlib) — 덩어리 경계가 내용으로만 정해져 같은 줄이면 같은 바이트 */
class Out {
  constructor(file) {
    this.fd = fs.openSync(file, "w"); this.parts = []; this.n = 0;
    if (file.endsWith(".gz")) { this.gz = zlib.createGzip({ level: 9 }); this.gz.on("data", b => fs.writeSync(this.fd, b)); this.done = new Promise((res, rej) => { this.gz.on("end", res); this.gz.on("error", rej); }); }
  }
  line(s) { this.parts.push(s, "\n"); this.n += s.length + 1; if (this.n >= 1 << 20) this.flush(); }
  flush() { if (!this.parts.length) return; const b = Buffer.from(this.parts.join(""), "utf8"); this.parts = []; this.n = 0; if (this.gz) this.gz.write(b); else fs.writeSync(this.fd, b); }
  async close() { this.flush(); if (this.gz) { this.gz.end(); await this.done; } fs.closeSync(this.fd); }
}

/* ---------- 일꾼 ---------- */
/* 경우 목록을 차례로(jobs 1) 또는 자식 프로세스 n개로 돌리고, 결과는 목록 차례대로 onOut에 넘긴다 */
async function runAll(list, opt, onOut) {
  if (opt.jobs <= 1) { for (const spec of list) onOut(spec, await runCase(spec, opt)); return; }
  const kids = [], done = new Map(), WINDOW = opt.jobs * 8;
  let next = 0, flushed = 0, fail = null, finish;
  const all = new Promise(r => { finish = r; });
  const flush = () => { while (done.has(flushed)) { onOut(list[flushed], done.get(flushed)); done.delete(flushed); flushed++; } };
  const feed = k => {
    if (fail) return;
    if (next >= list.length || next - flushed >= WINDOW) { k.idle = true; return; }
    k.idle = false; k.at = next; k.c.send({ i: next, spec: list[next] }); next++;
  };
  const wake = () => { for (const k of kids) if (k.idle) feed(k); };
  for (let j = 0; j < Math.min(opt.jobs, list.length); j++) {
    const k = { c: fork(__filename, ["--worker", JSON.stringify({ wording: opt.wording, mathseed: opt.mathseed })], { stdio: ["ignore", "inherit", "inherit", "ipc"] }), idle: true };
    k.c.on("message", m => {
      if (m.error) { fail = new Error(`${list[m.i].id}: ${m.error}`); finish(); return; }
      done.set(m.i, m.out);
      try { flush(); } catch (e) { fail = e; finish(); return; }
      if (flushed >= list.length) finish(); else { feed(k); wake(); }
    });
    k.c.on("exit", code => { if (!fail && flushed < list.length) { fail = new Error(`일꾼이 끝났다(끝 코드 ${code}, 경우 ${list[k.at] ? list[k.at].id : "?"})`); finish(); } });
    kids.push(k);
  }
  if (!list.length) finish();
  wake();
  await all;
  for (const k of kids) { k.c.removeAllListeners("exit"); k.c.kill(); }
  if (fail) throw fail;
}
function worker(opt) {
  let chain = Promise.resolve();
  process.on("message", m => { chain = chain.then(async () => {
    try { process.send({ i: m.i, out: await runCase(m.spec, opt) }); }
    catch (e) { process.send({ i: m.i, error: String(e && e.stack || e) }); }
  }); });
  process.on("disconnect", () => { stopMatchwork(); process.exit(0); });
}

/* ---------- 덮개 ---------- */
function newCov(D) { const z = ks => Object.fromEntries(ks.map(k => [k, 0])); return { cards: z(D.ACTIVE), ops: z(D.OPS) }; }
function addCov(into, c) {
  if (!c) return;
  for (const k in c.cards) if (k in into.cards) into.cards[k] += c.cards[k];
  for (const k in c.ops) if (k in into.ops) into.ops[k] += c.ops[k];
}
function missingOf(D, cov) {
  const cards = new Set(D.ACTIVE.filter(id => !cov.cards[id]));
  for (const op of D.reachableOps) if (!cov.ops[op]) for (const c of D.CARD_LIST) if ((c.ops || []).some(o => o.op === op)) cards.add(c.id);
  return [...cards].sort();
}

/* ---------- 명령 ---------- */
function parseArgs(argv) {
  const o = { what: null, smoke: false, out: null, jobs: 1, limit: null, mathseed: 1, wording: true, fillRounds: null };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i], v = () => { if (i + 1 >= argv.length) throw new Error(`${a} 뒤에 값이 없다`); return argv[++i]; };
    const int = (s, min) => { const n = Number(s); if (!Number.isInteger(n) || n < min) throw new Error(`${a} ${s}: ${min} 이상의 정수가 아니다`); return n; };
    if (a === "--smoke") o.smoke = true;
    else if (a === "--out") o.out = path.resolve(v());
    else if (a === "--jobs") o.jobs = int(v(), 1);
    else if (a === "--limit") o.limit = int(v(), 0);
    else if (a === "--mathseed") o.mathseed = int(v(), 1);
    else if (a === "--fill-rounds") o.fillRounds = int(v(), 0);
    else if (a === "--wording") { const w = v(); if (w !== "on" && w !== "off") throw new Error("--wording on|off"); o.wording = w === "on"; }
    else if (!a.startsWith("-") && !o.what) o.what = a;
    else throw new Error("모르는 인자 " + a);
  }
  if (!o.what || !(o.what === "all" || SETS.includes(o.what))) throw new Error("쓰는 법: node tools/oracle/record.js <rng|fights|matches|aideck|online|all> [--smoke] [--out <폴더>] [--jobs n] [--limit n]");
  if (!o.out) o.out = o.smoke ? path.join(GOLDEN, "smoke") : GOLDEN;
  if (o.fillRounds == null) o.fillRounds = o.what === "all" && !o.smoke && o.limit == null ? 40 : 0;
  return o;
}
async function main(argv) {
  const opt = parseArgs(argv);
  assertBaseline(["js", "index.html", "server", "tools/balance/harness.js"], "record.js");
  const t0 = Date.now();
  const D = S.dataOf(context());
  const sets = opt.what === "all" ? SETS : [opt.what];
  fs.mkdirSync(opt.out, { recursive: true });
  const outs = {}, covs = { fights: newCov(D), matches: newCov(D), online: newCov(D) }, count = {};
  for (const s of sets) outs[s] = new Out(path.join(opt.out, FILES[s]));
  if (outs.aideck) outs.aideck.line(deckScoreLine(context()));
  const fileOf = spec => (spec.kind === "fight" ? "fights" : spec.kind === "match" ? "matches" : spec.kind);
  const onOut = (spec, r) => {
    const s = fileOf(spec);
    for (const l of r.lines) outs[s].line(l);
    if (covs[s]) addCov(covs[s], r.cov);
    count[s] = (count[s] || 0) + 1;
  };
  const list = sets.flatMap(set => S.cases(D, { set, smoke: opt.smoke, limit: opt.limit }));
  console.log(`record.js ${opt.what}${opt.smoke ? " --smoke" : ""}: 경우 ${list.length}개 · 일꾼 ${opt.jobs} → ${path.relative(ROOT, opt.out) || "."}`);
  try {
    await runAll(list, opt, onOut);
    /* 덮개 채우기: 판(matches)에서 아직 안 나온 활성 카드 · 닿을 수 있는 op가 있으면 그 카드를 넣은 봇 대 봇 판을 더 둔다.
       바퀴마다 경우 id가 정해져 있어(fill-r<바퀴>-<번호>) --jobs와 상관없이 같은 판이 나온다. 다섯 바퀴 잇달아 줄지 않으면 멈춘다 */
    if (outs.matches) {
      let best = Infinity, stale = 0;
      for (let round = 1; round <= opt.fillRounds; round++) {
        const miss = missingOf(D, covs.matches);
        if (!miss.length) break;
        if (miss.length < best) { best = miss.length; stale = 0; } else if (++stale >= 5) { console.log(`덮개 채우기: ${stale}바퀴 잇달아 줄지 않아 멈춘다(남은 카드 ${miss.length}장: ${miss.join(" ")})`); break; }
        const fill = S.fillCases(D, miss, round);
        console.log(`덮개 채우기 ${round}바퀴: 남은 카드 ${miss.length}장 → 판 ${fill.length}개`);
        await runAll(fill, opt, onOut);
      }
    }
  } finally {
    stopMatchwork();
    for (const s in outs) await outs[s].close();
  }
  if (opt.what === "all") {
    const unreachable = D.OPS.filter(o => !D.reachableOps.includes(o));
    fs.writeFileSync(path.join(opt.out, "coverage.json"), canon({ cards: covs.matches.cards, ops: covs.matches.ops, byset: covs, unreachableOps: unreachable }) + "\n");
    const m = covs.matches, zc = D.ACTIVE.filter(id => !m.cards[id]).length, zo = D.reachableOps.filter(o => !m.ops[o]).length;
    console.log(`덮개(판): 카드 ${D.ACTIVE.length - zc} / ${D.ACTIVE.length} · op ${D.OPS.length - unreachable.length - zo} / ${D.OPS.length - unreachable.length}(활성 카드가 부를 수 없는 op ${unreachable.length}개: ${unreachable.join(" ")})`);
  }
  console.log(`끝: ${Object.keys(count).map(s => `${s} ${count[s]}`).join(" · ")} · ${((Date.now() - t0) / 1000).toFixed(1)}초`);
}

if (require.main === module) {
  const argv = process.argv.slice(2);
  if (argv[0] === "--worker") worker(JSON.parse(argv[1]));
  else main(argv).then(() => process.exit(0), e => { console.error(e && e.stack || e); process.exit(1); });
}
module.exports = { replayMatch, replayFight, replayAideck, runCase, context, playMatch, fightTags, stream, COIN_SRC, stopMatchwork };
