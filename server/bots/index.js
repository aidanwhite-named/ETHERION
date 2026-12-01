/* ETHERION 서버 봇 — 온라인 대전 방을 여는 상대 (2026-12-01, 사용자: "혼자 게임하면 심심하니까 꾸준히 하는 봇")

   - 봇은 서버 안쪽 계정이다(db.users의 보통 모험가 모양, 암호 · 이메일 없음 → 아무도 로그인할 수 없다). 어느 이름이 봇인지는 db.bots.ids에만 적는다
     (기기에 가는 데이터 · 방 · 판 · 기록 어디에도 봇 표시가 없다).
   - 봇은 HTTP를 거치지 않고 방(server/rooms.js handle) · 판(server/match.js handle)을 사람이 보내는 것과 같은 요청으로 직접 부른다.
     그래서 방 규칙 · 판 규칙 · 보상(Store.matchStart → matchSrvEnd)이 사람과 똑같다.
   - 생각은 봇마다 따로 띄운 일꾼(server/bots/brain.js, 우선순위 낮춤)이 한다 — 서버 본체 · 다른 판이 느려지지 않게.
   - 덱은 상대의 덱 점수(깃발 점수) 비율에 맞춰(js/aideck.js aiDeckBuild — 컴퓨터와 대전과 같은 방식) 그 자리에서 꾸며 저장하고,
     상대의 시즌 등급이 높을수록 조금 세게(RANK_SCALE).
   - 사람처럼: 방 제목 · 닉네임은 server/bots/names.js, 방을 여는 간격 · 수를 두는 시간 · 시작 핸드 고르는 시간은 아래 PACE에서 무작위로.

   켜기: config.json "bots": 2 (0~5, true면 2) 또는 `--bots N`. config.json은 1분마다 다시 읽어 봇 수를 바꾼다(--bots를 주면 그 값으로 고정).
   봇 수를 줄이면 넘친 봇은 지금 판 · 방을 끝낸 뒤 쉰다. 설명 docs/SERVER.md 5.6 */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const os = require("os");
const crypto = require("crypto");
const { fork } = require("child_process");
const { nickname, roomTitle, say } = require("./names.js");
const { resolveAct, nextMove } = require("./plan.js");

const BOTS = {
  max: 5, dflt: 2,
  /* 생각의 깊이: 어려움(js/aihard.js) + 펼쳐 보기(brain.js — 첫 수 후보 roll개를 끝까지 두어 보고 끝난 판을 rollSims번 굴려 고름). HARD 덧값도 넣을 수 있다.
     잰 값(docs/SERVER.md 5.6): 굴림 48번 · 짝 8 = 기본 어려움에 48.1% ± 7.7, 펼쳐 보기 4 · 40번 = 52.5% ± 7.7 — 둘 다 어려움과 차이가 오차 안이다 */
  deep: { roll: 4, rollSims: 40 },
  turnMs: 38000,       // 내 준비 단계를 이 안에 마친다(기기의 턴 시계는 46초)
  brainMs: 16000       // 생각 한 번이 이보다 길면 그만 기다리고 가진 수로
};
const PACE = {   // [최소, 최대] ms — 사람처럼 들쭉날쭉
  start: [8e3, 120e3],        // 서버를 켠 뒤 봇마다 처음 방을 열기까지
  open: [3 * 60e3, 13 * 60e3],// 아무도 안 들어오는 방을 열어 두는 시간
  rest: [40e3, 6 * 60e3],     // 판이 끝나거나 방을 닫은 뒤 쉬는 시간
  nightRest: [5 * 60e3, 40 * 60e3], // 새벽(2~8시)에 쉬는 시간
  greet: [1500, 6000],        // 상대가 들어온 뒤 덱을 맞추고 준비하기까지
  start2: [1200, 4500],       // 둘 다 준비한 뒤 시작을 누르기까지
  foeWait: [100e3, 200e3],    // 들어온 사람이 준비하지 않으면 이만큼 기다리다 나간다
  rematch: [25e3, 75e3],      // 판이 끝난 뒤 다시 하자는 걸 기다리는 시간
  mull: [3500, 13000],        // 시작 핸드 고르기
  look: [2200, 6500],         // 내 준비 단계가 오면 판을 보는 시간
  act: [700, 2600],           // 수 하나 두는 데
  actSlow: [2800, 6000],      // 가끔 오래 고민
  move: [350, 1100],          // 자리 옮기기
  ready: [500, 2400],         // 다 두고 준비 완료까지
  cdone: [300, 2500]          // 전투 재생 끝 알림
};
if (+process.env.ETHERION_BOT_FAST > 0) for (const k in PACE) if (!["act", "actSlow", "move", "ready", "cdone", "look", "mull"].includes(k)) PACE[k] = PACE[k].map(v => v * +process.env.ETHERION_BOT_FAST);   // 시험용: 방을 여는 · 쉬는 시간만 줄인다
const RANK_SCALE = [0.97, 1.05];  // 상대 시즌 등급이 가장 낮을 때 · 가장 높을 때의 덱 세기 배수

const rnd = Math.random;   // 꾸밈(시간 · 이름 · 제목)이라 판 결과와 상관없다
const between = ([a, b]) => a + (b - a) * rnd();
const sleep = ms => new Promise(r => { const t = setTimeout(r, Math.max(0, ms)); if (t.unref) t.unref(); });
const chance = p => rnd() < p;

function makeBots({ R, db, ROOMS, MATCHES, log, markDirty, cfgPath, fixed }) {
  const Store = R.Store, X = R.ctx;
  /* 덱 꾸미기(js/aideck.js)는 화면 쪽 파일이라 규칙 문맥에 없다 — 한 번 읽어 넣는다(필요한 deckScore · cardScore · HARD_DECKS는 이미 있다) */
  if (vm.runInContext("typeof aiDeckBuild", X) !== "function")
    vm.runInContext(fs.readFileSync(path.join(__dirname, "..", "..", "js", "aideck.js"), "utf8"), X, { filename: "aideck.js" });
  const aiDeckBuild = vm.runInContext("aiDeckBuild", X), deckScore = vm.runInContext("deckScore", X), STARTER = vm.runInContext("STARTER_DECKS", X);
  const questTierOf = vm.runInContext("typeof questTierOf === 'function' ? questTierOf : null", X), QUEST = vm.runInContext("typeof QUEST !== 'undefined' ? QUEST : null", X);
  const starterCollection = vm.runInContext("starterCollection", X), freshDeck = R.freshDeck;
  const LEGAL = require("../auth.js").LEGAL;

  db.bots = db.bots && typeof db.bots === "object" ? db.bots : { ids: [] };
  if (!Array.isArray(db.bots.ids)) db.bots.ids = [];
  db.bots.ids = db.bots.ids.filter(id => db.users[id]);   // 지워진 계정은 뺀다
  const isBot = id => db.bots.ids.includes(id);

  /* ---------- 봇 수 ---------- */
  const clampN = v => { if (v === true) return BOTS.dflt; if (v && typeof v === "object") v = v.count; v = Math.floor(+v || 0); return Math.max(0, Math.min(BOTS.max, v)); };
  let want = fixed != null ? clampN(fixed) : Number.isInteger(db.bots.want) ? clampN(db.bots.want) : 0;
  function readCfg() {
    if (fixed != null || Number.isInteger(db.bots.want)) return;   // 관리자 설정에서 정한 수(db.bots.want)가 있으면 그것이 먼저
    try { const c = JSON.parse(fs.readFileSync(cfgPath, "utf8")); const n = clampN(c.bots); if (n !== want) { log("봇", `봇 수 ${want} → ${n}`); want = n; tick(); } } catch (e) {}
  }

  /* ---------- 계정 ---------- */
  function newAccount() {
    const taken = s => Object.keys(db.users).some(k => k.toLowerCase() === s.toLowerCase());
    const id = nickname(taken); if (!id) return null;
    const G = R.GROUP_IDS.slice(), F = {};
    for (const g of G) (F[R.GROUPS[g].faction] = F[R.GROUPS[g].faction] || []).push(g);
    /* 처음 고르는 깃발은 진영마다 하나(가입과 같은 규칙), 몇은 나중에 하나 더 산 사람처럼 */
    let groups = Object.values(F).map(xs => xs[Math.floor(rnd() * xs.length)]).filter(() => chance(0.8));
    if (!groups.length) groups = [G[Math.floor(rnd() * G.length)]];
    if (chance(0.35)) { const g = G[Math.floor(rnd() * G.length)]; if (!groups.includes(g)) groups.push(g); }
    const owned = {}, collection = {}, decks = {};
    for (const g of groups) { owned[g] = true; const sc = starterCollection(g); for (const k in sc) collection[k] = Math.max(collection[k] || 0, sc[k]); decks[g] = freshDeck(g); }
    const used = new Set(Object.values(db.users).map(x => x.uid));
    let uid; do uid = "A" + crypto.randomBytes(8).toString("hex").toUpperCase().slice(0, 12); while (used.has(uid));   // server/auth.js newUid와 같은 모양
    const at = Date.now();
    db.users[id] = { id, pw: null, admin: false, created: at, group: groups[0], owned, collection, decks, stats: { w: 0, l: 0 }, gold: R.ECON.startGold, deck50: 1,
      uid, agree: { terms: LEGAL.terms, privacy: LEGAL.privacy, age14: true, at } };
    db.bots.ids.push(id);
    markDirty();
    log("봇", `계정 만듦 ${id}`, groups.join(" · "));
    return id;
  }

  /* ---------- 덱: 상대 점수에 맞춘다 ---------- */
  function rankScale(u) {
    if (!u || !u.rank || !questTierOf || !QUEST || !QUEST.tiers) return 1;
    const t = questTierOf(u.rank.pts || 0), top = Math.max(1, QUEST.tiers.length - 1);
    return RANK_SCALE[0] + (RANK_SCALE[1] - RANK_SCALE[0]) * Math.min(1, t / top);
  }
  function deckFor(u, g, foe) {
    const fu = db.users[foe.id];
    const fs0 = foe.flag && STARTER[foe.flag] ? deckScore(STARTER[foe.flag]).total : 0;
    const ratio = fs0 && foe.score ? foe.score / fs0 : 1;
    const target = Math.round(deckScore(STARTER[g]).total * ratio * rankScale(fu));
    const b = aiDeckBuild(g, target, rnd);
    for (const id in b.cards) u.collection[id] = Math.max(u.collection[id] || 0, b.cards[id]);   // 봇은 그 덱의 카드를 가진 것으로
    const name = chance(0.5) ? (u.decks[g] && u.decks[g].name) || "" : ["내 덱", "메인", "주력", "실험", "연습용", R.GROUPS[g].name][Math.floor(rnd() * 6)];
    const r = Store.saveDeck(u, g, b.cards, name);
    return r && r.ok ? { score: b.score, target } : null;
  }

  /* ---------- 생각하는 일꾼 (봇마다 하나, 쓰지 않으면 내린다) ---------- */
  function brain() {
    const W = { w: null, ready: null, n: 0, pend: new Map(), idle: null };
    function up() {
      if (W.w) return;
      let res; W.ready = new Promise(r => (res = r));
      W.w = fork(path.join(__dirname, "brain.js"), [], { stdio: ["ignore", "inherit", "inherit", "ipc"] });
      try { os.setPriority(W.w.pid, 10); } catch (e) {}   // 사람의 판 일꾼보다 뒤로
      W.w.on("message", m => { if (m && m.ready) return res(); const f = m && W.pend.get(m.jid); if (f) { W.pend.delete(m.jid); f(m); } });
      W.w.on("exit", () => { W.w = null; for (const f of W.pend.values()) f({ error: "일꾼이 멈췄습니다" }); W.pend.clear(); });
    }
    async function call(job, ms) {
      up(); clearTimeout(W.idle);
      await W.ready;
      job.jid = ++W.n;
      const out = await new Promise(r => { W.pend.set(job.jid, r); try { W.w.send(job); } catch (e) { W.pend.delete(job.jid); r({ error: String(e) }); } if (ms) { const t = setTimeout(() => { if (W.pend.delete(job.jid)) { r({ error: "시간 넘김" }); try { W.w.kill(); } catch (e) {} } }, ms); if (t.unref) t.unref(); } });
      W.idle = setTimeout(down, 180e3); if (W.idle.unref) W.idle.unref();
      return out;
    }
    function down() { clearTimeout(W.idle); if (W.w) try { W.w.kill(); } catch (e) {} W.w = null; }
    return { call, down };
  }

  /* ---------- 봇 하나 ---------- */
  function makeBot(slot) {
    const B = { slot, id: null, busy: false, stop: false, brain: brain(), games: 0 };
    const U = () => db.users[B.id];
    const room = (a, x) => { try { return ROOMS.handle(U(), Object.assign({ a }, x || {})); } catch (e) { console.error(e); return { ok: false }; } };
    const active = () => !B.stop && slot < want && U();

    async function life() {
      await sleep(between(PACE.start));
      while (!B.stop) {
        if (!active()) { await sleep(20e3); continue; }
        try { await host(); } catch (e) { console.error("[봇]", e); room("leave"); }
        const h = new Date().getHours();
        await sleep(between(h >= 2 && h < 8 ? PACE.nightRest : PACE.rest));
      }
    }

    /* 방 하나: 열고 → 기다리고 → 들어온 사람과 둔다 → 다시 하거나 닫는다 */
    async function host() {
      const u = U(); if (!u) return;
      const flags = Object.keys(u.owned || {}).filter(g => Store.deckPlayable(u, g));
      if (!flags.length) return;
      const g = flags[Math.floor(rnd() * flags.length)];
      const r = room("create", { title: roomTitle(R.GROUPS[g].name), pw: "", showFlag: chance(0.85), flag: g });
      if (!r || !r.ok) { log("봇", B.id, "방을 열지 못함", r && r.msg); return; }
      let until = Date.now() + between(PACE.open), foeId = null, foeAt = 0, foeLimit = 0, readyAt = 0, played = 0, after = 0;
      while (active()) {
        await sleep(1500 + rnd() * 1500);
        room("ping");
        const R0 = ROOMS.peek(B.id); if (!R0) return;
        const me = R0.members.find(m => m.id === B.id), foe = R0.members.find(m => m.id !== B.id);
        if (R0.host !== B.id && !foe) { room("leave"); return; }
        if (!foe) {
          if (foeId) { foeId = null; if (played) { room("leave"); return; } until = Math.max(until, Date.now() + 60e3); }
          if (Date.now() > until) { room("leave"); return; }
          continue;
        }
        if (foe.id !== foeId) {   // 새 사람
          foeId = foe.id; foeAt = Date.now(); foeLimit = foeAt + between(PACE.foeWait); readyAt = foeAt + between(PACE.greet); after = 0; played = 0;
          if (chance(0.22)) setTimeout(() => { if (ROOMS.peek(B.id)) room("chat", { text: say("hello") }); }, 800 + rnd() * 3000);
          if (me.ready) room("ready", { v: false });
        }
        if (R0.status !== "wait") continue;
        if (!me.ready && Date.now() >= readyAt) {
          if (!deckFor(U(), me.flag, foe)) { room("leave"); return; }
          room("flag", { flag: me.flag });
          room("ready", { v: true });
          continue;
        }
        if (!after && !foe.ready && Date.now() > foeLimit) { room("leave"); return; }
        if (after && !foe.ready && Date.now() > after) { if (chance(0.3)) room("chat", { text: say("bye") }); await sleep(600 + rnd() * 1500); room("leave"); return; }
        if (me.ready && foe.ready && R0.host === B.id) {
          await sleep(between(PACE.start2));
          const R1 = ROOMS.peek(B.id); if (!R1 || R1.status !== "wait" || R1.members.length < 2 || R1.members.some(m => !m.ready)) continue;
          const s = await room("start");
          if (!s || !s.ok || !s.room || !s.room.match) { log("봇", B.id, "시작 못함", s && s.msg); continue; }
          const g0 = me.flag;
          await play(s.room.match, g0);
          played++; B.games++;
          room("back");
          if (chance(0.35)) setTimeout(() => { if (ROOMS.peek(B.id)) room("chat", { text: say("gg") }); }, 1000 + rnd() * 2500);
          if (played >= 2 + Math.floor(rnd() * 3) || !active()) { await sleep(2000 + rnd() * 5000); room("leave"); return; }
          after = Date.now() + between(PACE.rematch); readyAt = Date.now() + between(PACE.greet) + 4000;
        }
      }
      room("leave");
    }

    /* 판 하나 (server/match.js) */
    async function play(mid, g) {
      const u = U(), M = MATCHES.get(mid); if (!M) return;
      const me = M.uids.indexOf(u.id); if (me < 0) return;
      try { Store.matchStart(u, { mode: "online", group: g }); } catch (e) { console.error(e); }   // 사람 기기가 판을 시작할 때 하는 일과 같다(보상 · 전적이 맞물리게)
      const deck = (Store.deck(u, g) || {}).cards || {};
      let ver = 0, ln = 1e9, en = 0, mullDone = false, cturn = -1, pturn = -1;
      const send = (a, x) => MATCHES.handle(u, Object.assign({ a, id: mid }, x || {}));
      for (let guard = 0; guard < 5000; guard++) {
        room("ping");
        const r = await send("poll", { ver, ln, en });
        if (!r || !r.ok) return;
        ver = r.ver; en = r.en; ln = r.ln;
        if (r.wait === "over" || r.result) return;
        if (r.wait === "mull" && !r.mull[me] && !mullDone) {
          mullDone = true;
          const t = Date.now(), b = await B.brain.call({ kind: "mull", view: r.view, me }, 8000);
          await sleep(between(PACE.mull) - (Date.now() - t));
          await send("mull", { u: (b && b.back) || [] });
          continue;
        }
        if (r.wait === "prep" && r.p === me) {
          const key = r.view.turn + ":" + r.view.phase;
          if (key === pturn) { await sleep(500); continue; }   // 같은 단계를 두 번 두지 않는다(준비 완료가 막 들어간 때)
          pturn = key;
          await prep(r, me, deck, send);
          continue;
        }
        if (r.wait === "combat" && r.combat && !r.cdone[me] && cturn !== r.combat.turn) {
          cturn = r.combat.turn;
          /* 코인 다시 던지기: 상대 기기가 기다리는 자리마다 하나씩(던지기 · 넘어가기) — 안 알리면 상대 화면의 전투가 멈춘다 */
          /* 서버는 교전 차례대로만 받으므로, 앞선 교전에 상대가 정할 자리가 있으면 그 결정(소식 ev)이 올 때까지 기다린다 */
          let cr = r; const done = [], seen = new Set(r.ev.filter(e => e.t === "coin").map(e => e.k));
          for (let q = 0; q < 80; q++) {
            const d = await B.brain.call({ kind: "coin", view: cr.view, me, combat: cr.combat, done }, 8000);
            if (!d || d.none || !d.k) break;
            done.push(d.k);
            if (d.p !== me) {
              const until = Date.now() + 40e3;
              while (!seen.has(d.k) && Date.now() < until) {
                const w = await send("poll", { ver, ln, en });
                if (!w || !w.ok || w.result) return;
                ver = w.ver; en = w.en; ln = w.ln;
                for (const e of w.ev || []) if (e.t === "coin") seen.add(e.k);
                if (w.combat && w.view) cr = w;
                if (w.wait !== "combat") break;
              }
              if (cr.wait && cr.wait !== "combat") break;
              continue;
            }
            await sleep(d.idx == null ? 150 + rnd() * 400 : 400 + rnd() * 900);
            const out = await send("coin", d.idx == null ? { idx: null, k: d.k } : { n: d.n, uid: d.uid, idx: d.idx, k: d.k });
            if (out && out.ok === false && out.bad && d.idx != null) await send("coin", { idx: null, k: d.k });   // 받지 않은 던지기 → 넘어가기로 알린다
            if (out && out.combat && out.view) cr = out;
          }
          await sleep(between(PACE.cdone));
          await send("cdone", { turn: r.combat.turn });
          continue;
        }
      }
    }
    async function prep(r, me, deck, send) {
      const t0 = Date.now(), deadline = t0 + BOTS.turnMs;
      let view = r.view;
      const look = sleep(between(PACE.look));
      const act = async x => { const out = await send("act", { fn: x.fn, v: x.v }); if (out && out.view) view = out.view; return out && out.ok; };
      for (let round = 0; round < 5 && Date.now() < deadline - 4000; round++) {
        const left = Math.max(3000, Math.min(BOTS.brainMs, deadline - Date.now() - 6000));
        const b = await B.brain.call({ kind: "prep", view, me, deck, deep: BOTS.deep, seed: (rnd() * 4294967296) >>> 0 }, left);
        if (round === 0) await look;
        if (!b || b.error) { if (b && b.error) log("봇", B.id, "생각 실패", String(b.error).split("\n")[0]); break; }
        for (const a of b.acts || []) {
          if (Date.now() > deadline) break;
          const x = resolveAct(view, me, a); if (!x) continue;
          await sleep(between(chance(0.12) ? PACE.actSlow : PACE.act));
          if (!(await act(x))) continue;
          if (view.phase !== r.view.phase || view.turn !== r.view.turn) return;   // 내 단계가 끝났다(생명이 다함 등)
        }
        if (b.stop) continue;
        for (let k = 0; k < 8 && Date.now() < deadline; k++) {
          const mv = nextMove(view, me, b.order); if (!mv) break;
          await sleep(between(PACE.move));
          if (!(await act(mv))) break;
        }
        break;
      }
      await sleep(Math.min(between(PACE.ready), Math.max(0, deadline + 4000 - Date.now())));
      await send("ready");
    }

    function begin() { if (B.running) return; B.running = true; life().catch(e => console.error("[봇]", e)).finally(() => { B.running = false; }); }
    return { B, begin, end() { B.stop = true; B.brain.down(); } };
  }

  /* ---------- 돌리기 ---------- */
  const bots = [];
  function tick() {
    while (db.bots.ids.length < want) if (!newAccount()) break;
    for (let k = 0; k < want; k++) {
      if (!bots[k]) bots[k] = makeBot(k);
      bots[k].B.id = db.bots.ids[k];
      bots[k].begin();
    }
  }
  readCfg(); tick();
  const timer = setInterval(readCfg, 60e3); if (timer.unref) timer.unref();
  if (want) log("봇", `봇 ${want}명 켬`);
  /* 관리자 설정(POST /api/admin/bots { count? }): count를 주면 그 수로(0 = 끔) 바꾸고 db에 남긴다(재시작해도 그대로). 답 = 지금 수 · 봇마다 상태 */
  function admin(b, who) {
    b = b && typeof b === "object" ? b : {};
    if (b.count != null) {
      if (fixed != null) return { ok: false, msg: "서버를 --bots로 켜서 수가 고정되어 있습니다." };
      const n = clampN(b.count);
      if (n !== want) { log("봇", `관리자 ${who}: 봇 수 ${want} → ${n}`); }
      db.bots.want = n; want = n; markDirty(); tick();
    }
    const state = k => { const x = bots[k]; if (!x || !x.B.id) return "off"; const r = ROOMS.peek(x.B.id); return r ? (r.status === "play" ? "play" : r.members.length > 1 ? "foe" : "wait") : k < want ? "rest" : "off"; };
    return { ok: true, count: want, max: BOTS.max, fixed: fixed != null,
      bots: db.bots.ids.map((id, k) => { const u = db.users[id] || {}, s = u.stats || {}; return { id, on: k < want, state: state(k), w: s.w || 0, l: s.l || 0 }; }) };
  }
  return { isBot, admin, count: () => want, stop() { clearInterval(timer); for (const b of bots) if (b) b.end(); }, BOTS, PACE };
}

module.exports = { makeBots, BOTS, PACE };
