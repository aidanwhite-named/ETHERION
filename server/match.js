/* ETHERION 서버 — 서버가 갖는 온라인 판 (2026-11-29)
   판의 시드(열쇠) · 두 덱 · 둔 수의 기록은 서버만 갖는다. 기기는 수만 보내고, 서버가 판정해 각자 봐도 되는 것만 돌려준다(server/matchwork.js가 판을 다시 둔다).
   메모리에만 둔다(서버를 다시 켜면 판은 사라진다 — 방 · 중계와 같다).

   요청: POST /api/match { a, id, … }   (로그인 필요 — 그 판의 두 사람만)
     poll  { ver, ln, en }        → 판이 바뀌면 바로, 아니면 holdMs 뒤 (long-poll). 답은 아래 "판 소식"
     mull  { u: [uid…] }          시작 핸드 바꾸기(안 바꾸면 빈 목록) — 두 사람 것이 모이면 0번 → 1번 차례로 바꾼다
     act   { fn, v: [값…] }        준비 단계의 수: actPlace · actEquip · actCrystal · actBurnHand · actBurnField · actMove · actShuffle · order
     ready                        준비 완료
     coin  { n, uid, idx, k }     전투 중 코인 다시 던지기(결과는 서버가 정해 두 사람에게 알린다) · idx: null = 넘어가기 · k = 기기끼리 맞추는 교전 열쇠("턴:교전:a|d", 그대로 건넴)
     cdone { turn }               내 화면의 전투 재생이 끝났다 — 두 사람 모두 끝나면 다음 턴으로
     emote { i } · quit           이모티콘 · 항복(나가기)
   판 소식: { ok, ver, you, wait: "mull" | "prep" | "combat" | "over", p: 기다리는 사람, view: 내가 볼 판, log: ln 다음 줄들, ln,
             ev: en 다음 소식들([{ n, t: "coin" | "emote", … }]), combat: { seed, start, over, turn, attacker, rules }, mull: [냈나, 냈나], cdone: [끝났나, 끝났나],
             names, groups, result: { winner, reason, turn } } */
"use strict";
const path = require("path");
const crypto = require("crypto");
const { fork } = require("child_process");

const MATCH = {
  max: 300,          // 서버 전체 판 수
  holdMs: 20000,     // poll을 붙잡는 시간
  goneMs: 90000,     // 이만큼 묻지 않으면 끊긴 것으로 — 남은 사람이 이긴다
  mullMs: 40000,     // 2026-11-29 60 → 40초(기기 20초 + 여유) — 시작 핸드를 이만큼 안 고르면 그대로 시작 — 사람마다 그 사람이 처음 판을 물은 때부터(못 물었으면 판을 만든 때부터). 2026-11-29 120초 → 60초: 기기 창이 40초에 "그대로 시작"으로 닫으니(js/game.js MULL_LIMIT_MS) 첫 패 돌리기 · 늦은 망을 셈한 여유 20초
  cdoneMs: 600000,   // 전투 재생이 이만큼 지나도 안 끝났다고 하면 넘어간다
  overMs: 600000,    // 끝난 판을 남겨 두는 시간(결과를 다시 물을 수 있게)
  logMax: 4000,      // 한 판에 둘 수 있는 수
  evKeep: 200        // 남겨 두는 소식 수
};
const MATCH_LIMITS = { matchAct: { n: 600, ms: 60e3 } };   // 한 사람 1분에 수 600번 (poll은 세지 않는다 — 한 번에 하나만 붙잡는다)
const ACTS = new Set(["actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actMove", "actShuffle", "order"]);

function makeMatches({ log, limited, hit, onEnd }) {
  const matches = new Map();   // id → 판
  const where = new Map();     // uid → 판 id (한 사람은 한 판에만)
  const fail = (msg, x) => Object.assign({ ok: false, msg }, x);

  /* ---------- 일꾼 ---------- */
  const W = { w: null, ready: false, q: [], busy: null, timer: null, n: 0 };
  function wStart() {
    W.ready = false;
    W.w = fork(path.join(__dirname, "matchwork.js"), [], { stdio: ["ignore", "inherit", "inherit", "ipc"] });
    W.w.on("message", msg => {
      if (msg && msg.ready) { W.ready = true; return wNext(); }
      if (!W.busy || !msg || msg.jid !== W.busy.jid) return;
      clearTimeout(W.timer); const j = W.busy; W.busy = null; j.res(msg); wNext();
    });
    W.w.on("exit", () => { const j = W.busy; W.busy = null; W.ready = false; clearTimeout(W.timer); if (j) j.res({ error: "일꾼이 멈췄습니다" }); if (!W.stopped) setTimeout(wStart, 500); });
  }
  function wNext() {
    if (!W.ready || W.busy || !W.q.length) return;
    const j = W.busy = W.q.shift();
    W.w.send(j.job);
    W.timer = setTimeout(() => { log("판", "일꾼 시간 넘김 — 다시 띄움"); try { W.w.kill(); } catch (e) {} }, 20000);
  }
  const work = job => new Promise(res => { job.jid = ++W.n; W.q.push({ jid: job.jid, job, res }); wNext(); });
  wStart();

  /* ---------- 판 ---------- */
  function bump(m) { m.ver++; const ws = m.waiters; m.waiters = []; for (const w of ws) w(); }
  function event(m, e) { m.ev.push(Object.assign({ n: ++m.evN }, e)); if (m.ev.length > MATCH.evKeep) m.ev.splice(0, m.ev.length - MATCH.evKeep); }
  /* 기록대로 다시 둔다. tryIdx = 방금 넣어 본 수(틀리면 뺀다). 판마다 차례로 */
  function replay(m, tryIdx) {
    const p = m.chain.then(async () => {
      if (m.result) return { over: true };
      const r = await work({ key: m.key, p0: m.decks[0], p1: m.decks[1], log: m.log, try: tryIdx == null ? null : tryIdx });
      if (r.error) { log("판", "다시 두지 못함", r.error); if (tryIdx != null) m.log.splice(tryIdx, 1); return { bad: true, error: r.error }; }
      if (r.bad != null) { if (tryIdx != null) m.log.splice(tryIdx, 1); return { bad: true }; }
      m.st = r; m.wait = r.wait; m.p = r.p;
      if (r.wait === "combat") { if (m.cturn !== r.combat.turn) { m.cturn = r.combat.turn; m.cdone = [false, false]; m.cAt = Date.now(); } }
      else m.cdone = [false, false];
      if (r.wait === "over") finish(m, r.result);
      return r;
    });
    m.chain = p.catch(() => {});
    return p;
  }
  function finish(m, result, how) {
    if (m.result) return;
    m.result = Object.assign({ how: how || "play" }, result); m.wait = "over"; m.p = null; m.endAt = Date.now();
    for (const u of m.uids) if (where.get(u) === m.id) where.delete(u);
    log("판", `끝 ${m.uids[0]} vs ${m.uids[1]}`, `${m.uids[result.winner] || "?"} 승 · ${result.turn}턴${how ? " (" + how + ")" : ""}`);
    try { if (onEnd) onEnd(m, m.result); } catch (e) { console.error(e); }
    bump(m);
  }
  /* 판 만들기: 두 사람 · 두 덱({ name, group, cards } — 부르는 쪽이 서버에 저장된 덱으로 넣는다). 돌려주는 값: 판 id 또는 { msg } */
  async function create(a, b, info) {
    if (matches.size >= MATCH.max) return { msg: "서버가 붐빕니다. 잠시 뒤에 다시 해 주세요." };
    for (const x of [a, b]) { const old = matches.get(where.get(x.uid)); if (old && !old.result) finish(old, { winner: 1 - old.uids.indexOf(x.uid), reason: `${x.uid}이(가) 경기를 떠났습니다.`, turn: (old.st && old.st.views[0].turn) || 0, broken: [], kills: [0, 0] }, "left"); }
    const id = crypto.randomBytes(8).toString("hex");
    const m = { id, key: crypto.randomBytes(32).toString("hex"), uids: [a.uid, b.uid], decks: [a.deck, b.deck], info: info || {}, log: [], st: null, wait: null, p: null,
      ver: 0, waiters: [], ev: [], evN: 0, mull: [null, null], cdone: [false, false], cturn: 0, cAt: 0, seen: [Date.now(), Date.now()], first: [0, 0], at: Date.now(), result: null, chain: Promise.resolve() };
    matches.set(id, m); where.set(a.uid, id); where.set(b.uid, id);
    const r = await replay(m);
    if (!r || r.bad || !m.st) { matches.delete(id); where.delete(a.uid); where.delete(b.uid); return { msg: "판을 시작하지 못했습니다." }; }
    log("판", `시작 ${a.uid} vs ${b.uid}`);
    bump(m);
    return { id };
  }

  function news(m, i, b) {
    const st = m.st, ln = Math.max(0, Math.floor(+b.ln || 0)), en = Math.max(0, Math.floor(+b.en || 0));
    const out = { ok: true, id: m.id, ver: m.ver, you: i, wait: m.wait, p: m.p, view: st.views[i], log: st.log.slice(ln), ln: st.log.length, ev: m.ev.filter(e => e.n > en), en: m.evN,
      mull: [m.mull[0] != null, m.mull[1] != null], cdone: m.cdone.slice(), names: m.uids.slice(), groups: m.decks.map(d => d.group), info: m.info };
    if (m.wait === "combat" && st.combat) out.combat = { seed: st.combat.seed, start: st.combat.start, over: st.combat.over, turn: st.combat.turn, attacker: st.combat.attacker, rules: st.combat.rules };
    if (m.result) out.result = { winner: m.result.winner, reason: m.result.reason, turn: m.result.turn, how: m.result.how };
    return out;
  }
  function poll(m, i, b, req) {
    if (m.ver !== (+b.ver || 0) || m.evN > (+b.en || 0)) return news(m, i, b);
    return new Promise(res => {
      let ended = false;
      const done = () => { if (ended) return; ended = true; clearTimeout(timer); m.seen[i] = Date.now(); res(news(m, i, b)); };
      const timer = setTimeout(() => { const k = m.waiters.indexOf(done); if (k >= 0) m.waiters.splice(k, 1); done(); }, MATCH.holdMs);
      m.waiters.push(done);
      if (req) req.on("close", () => { if (ended) return; ended = true; clearTimeout(timer); const k = m.waiters.indexOf(done); if (k >= 0) m.waiters.splice(k, 1); res(null); });
    });
  }
  const ints = (a, n) => Array.isArray(a) && a.length <= n && a.every(x => Number.isInteger(x) && x >= 0 && x < 1e7);
  const args = a => Array.isArray(a) && a.length <= 3 && a.every(x => x == null || (Number.isInteger(x) && x >= 0 && x < 1e7));   // 수의 값: 정수 또는 빈 값(자리를 안 정함 = 첫 빈 칸)

  async function handle(u, body, req) {
    if (!u) return fail("모험가가 없습니다.");
    const b = body && typeof body === "object" ? body : {}, a = String(b.a || "");
    const m = matches.get(String(b.id || "")), i = m ? m.uids.indexOf(u.id) : -1;
    if (!m || i < 0 || !m.st) return fail("없는 판입니다.", { gone: true });
    m.seen[i] = Date.now();
    if (!m.first[i]) m.first[i] = m.seen[i];
    if (a === "poll") return poll(m, i, b, req);
    if (limited("matchAct", u.id)) return fail("요청이 너무 잦습니다.", { retry: true });
    hit("matchAct", u.id);
    if (a === "emote") { if (Number.isInteger(b.i) && b.i >= 0 && b.i < 64 && !m.result) { event(m, { t: "emote", p: i, i: b.i }); bump(m); } return { ok: true }; }
    if (a === "quit") { finish(m, { winner: 1 - i, reason: `${u.id}이(가) 나갔습니다.`, turn: m.st.views[0].turn, broken: [], kills: [0, 0] }, "quit"); return news(m, i, b); }
    if (m.result) return news(m, i, b);
    if (m.log.length >= MATCH.logMax) return fail("이 판에서 둘 수 있는 수를 다 썼습니다.");
    await m.chain;   // 앞선 수의 판정이 끝난 뒤의 판을 보고 받는다
    if (m.result) return news(m, i, b);
    if (a === "mull") {
      if (m.wait !== "mull" || m.mull[i] != null || m.mullBusy) return fail("지금은 시작 핸드를 바꿀 수 없습니다.");
      if (!ints(b.u, 20)) return fail("올바르지 않은 요청입니다.");
      m.mull[i] = b.u.slice();
      if (m.mull[0] != null && m.mull[1] != null) return mullGo(m, i, b);
      bump(m); return news(m, i, b);
    }
    if (a === "act" || a === "ready") {
      if (m.wait !== "prep" || m.p !== i) return fail("지금은 내 차례가 아닙니다.");
      let e;
      if (a === "ready") e = { t: "ready", p: i };
      else {
        const fn = String(b.fn || "");
        if (!ACTS.has(fn)) return fail("모르는 수입니다.");
        if (fn === "order" ? !(Array.isArray(b.v) && b.v.length === 1 && ints(b.v[0], 40)) : !args(b.v)) return fail("올바르지 않은 수입니다.");
        e = { t: "act", p: i, fn, a: fn === "order" ? b.v : b.v.map(x => (x == null ? null : x)) };
      }
      m.log.push(e);
      const r = await replay(m, m.log.length - 1);
      if (r.bad) return Object.assign(news(m, i, b), { ok: false, bad: true, msg: "둘 수 없는 수입니다." });
      bump(m); return news(m, i, b);
    }
    if (a === "coin") {
      if (m.wait !== "combat") return fail("지금은 코인을 다시 던질 수 없습니다.");
      const k = /^\d{1,4}:\d{1,5}:[ad]$/.test(String(b.k || "")) ? String(b.k) : "";
      if (b.idx == null) { if (k) { event(m, { t: "coin", turn: m.cturn, p: i, k, flip: null }); bump(m); } return news(m, i, b); }   // 넘어가기
      if (!Number.isInteger(b.n) || !Number.isInteger(b.uid)) return fail("올바르지 않은 요청입니다.");
      if (!Number.isInteger(b.idx)) return fail("올바르지 않은 요청입니다.");
      m.log.push({ t: "coin", p: i, turn: m.cturn, n: b.n, uid: b.uid, idx: b.idx });
      const r = await replay(m, m.log.length - 1);
      if (r.bad) return Object.assign(news(m, i, b), { ok: false, bad: true, msg: "다시 던질 수 없는 코인입니다." });
      const c = r.combat.coins[r.combat.coins.length - 1];
      event(m, { t: "coin", turn: m.cturn, p: i, k, cn: b.n, uid: b.uid, flip: b.idx, heads: !!c.heads });
      bump(m); return Object.assign(news(m, i, b), { heads: !!c.heads });
    }
    if (a === "cdone") {
      if (m.wait !== "combat" || +b.turn !== m.cturn) return news(m, i, b);
      m.cdone[i] = true;
      if (m.cdone[0] && m.cdone[1]) return combatGo(m, i, b);
      bump(m); return news(m, i, b);
    }
    return fail("모르는 요청입니다.");
  }
  async function mullGo(m, i, b) {
    m.mullBusy = true;   // 두 번 바꾸지 않게(sweep · 수가 겹칠 때)
    m.log.push({ t: "mull", p: 0, u: m.mull[0] || [] }, { t: "mull", p: 1, u: m.mull[1] || [] });
    const r = await replay(m);
    if (r.bad) { m.log.splice(m.log.length - 2, 2); m.log.push({ t: "mull", p: 0, u: [] }, { t: "mull", p: 1, u: [] }); await replay(m); }
    bump(m); return i == null ? null : news(m, i, b);
  }
  async function combatGo(m, i, b) {
    m.log.push({ t: "cdone" });
    await replay(m);
    bump(m); return i == null ? null : news(m, i, b);
  }

  /* 끊긴 사람 · 너무 오래 끄는 단계 · 끝난 지 오래된 판 (5초마다) */
  function sweep() {
    const now = Date.now();
    for (const m of [...matches.values()]) {
      if (m.result) { if (now - m.endAt > MATCH.overMs) matches.delete(m.id); continue; }
      if (!m.st) continue;
      const gone = [0, 1].filter(i => now - m.seen[i] > MATCH.goneMs);
      if (gone.length) { const loser = gone.length === 2 ? m.st.views[0].attacker : gone[0]; finish(m, { winner: 1 - loser, reason: "상대와 연결이 끊어졌습니다.", turn: m.st.views[0].turn, broken: [], kills: [0, 0] }, "gone"); continue; }
      if (m.wait === "mull" && !m.mullBusy) {
        for (const i of [0, 1]) if (m.mull[i] == null && now - (m.first[i] || m.at) > MATCH.mullMs) m.mull[i] = [];   // 시간이 다 된 사람은 그대로 시작
        if (m.mull[0] != null && m.mull[1] != null) { mullGo(m, null).catch(e => console.error(e)); }
      }
      if (m.wait === "combat" && now - m.cAt > MATCH.cdoneMs && !(m.cdone[0] && m.cdone[1])) { m.cdone = [true, true]; combatGo(m, null).catch(e => console.error(e)); }
    }
  }
  const timer = setInterval(sweep, 5000); if (timer.unref) timer.unref();
  function forget(uid) { const m = matches.get(where.get(uid)); if (m && !m.result) finish(m, { winner: 1 - m.uids.indexOf(uid), reason: `${uid}이(가) 나갔습니다.`, turn: (m.st && m.st.views[0].turn) || 0, broken: [], kills: [0, 0] }, "quit"); }
  function stop() { W.stopped = true; clearInterval(timer); try { W.w.kill(); } catch (e) {} }

  return { handle, create, sweep, forget, stop, of: uid => where.get(uid) || null, get: id => matches.get(id) || null, count: () => matches.size, MATCH };
}

module.exports = { makeMatches, MATCH, MATCH_LIMITS };
