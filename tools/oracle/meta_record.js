/* ETHERION 메타 정답 기록기(서버 계획 Task 6 · S8) — node tools/oracle/meta_record.js [--smoke] [--out <폴더>] [--limit n] [--jobs n]
   서버가 쓰는 규칙 문맥(server/rules.js load() — 읽어 부르기만 한다)을 시나리오마다 새로 만들고, 그 vm 문맥 안의
   Date.now를 시나리오 시계로 · Math.random을 시드 mulberry32로 바꿔 끼운 뒤(Store.data = 시나리오 DB, Store.user = 지금 사람,
   Store.save = 아무것도 안 함, TradeLocal.server = true — server.js와 같게) Store · TradeLocal 함수를 차례로 부른다(meta_scenarios.js).

   출력(기본 tools/oracle/golden/, --smoke는 golden/smoke/ — 커밋):
     meta.jsonl.gz       부른 것마다 한 줄(아래 "줄"). 시나리오 차례 · 그 안의 부른 차례.
     meta_coverage.json  함수마다 성공 · 실패 · 돌려준 값 없음 횟수, 실패 글마다 횟수, 문턱(모든 함수가 성공 · 실패 둘 다 — 실패 길이 없는 함수는 NO_FAIL에 까닭).

   줄 = { scn, i, now, fn, target, cur, args, rng, result?, after }   (JSON.stringify 그대로 = S2 JsJson 글자)
     scn · i    시나리오 id · 그 안의 번호(0부터)
     now        부를 때의 시계(ms) — 규칙 문맥의 Date.now()가 이 값을 낸다. 시간대는 Asia/Seoul(UTC+9, 서머타임 없음)로 못 박는다
     fn         "Store.<이름>" · "TradeLocal.<이름>" · 맨 위 함수 이름(inviteParse) · 기록기 줄 "$init" · "$guest" · "$admin" · "$set"
     target     Store: 첫 인자로 넘긴 모험가 id(없으면 null — restock · shopSet · shopStock · register · login · matchSweep · refundAllRetiredUpgrades · matchSrvEnd)
                TradeLocal: 첫 인자 uid(sweep · prune은 null)
     cur        그동안 Store.user()가 돌려준 모험가 id 또는 null(server.js의 current — 요청한 사람, 시계 작업 · matchSrvEnd는 null)
     args       target 뒤의 인자(JSON). 인자 자리의 { "$user": id }는 그 모험가 객체(matchSrvEnd의 두 사람)
     rng        이 호출 전에 규칙 문맥이 Math.random을 몇 번 불렀나(시나리오 처음 0). 다음 줄의 rng - 이 줄의 rng = 이 호출이 쓴 수
     result     돌려준 값(JSON). undefined면 열쇠가 없다
     after      이 호출이 바꾼 DB 조각: [[길, 값], …] 또는 지운 것 [[길]]. 길 = 열쇠 배열(DB 뿌리부터, [] = DB 전체).
                users · matches · stock는 항목(모험가 · 판 · 카드)마다, trade는 그 안의 listings · notices · live · livePend 항목마다,
                나머지 맨 위 열쇠는 통째로. 같은 층의 열쇠 차례가 "남은 것은 그대로 · 새 것은 끝에"로 설명되지 않으면 그 층을 통째로 적는다.
                적용(C#도 같게): 지우기 먼저, 그다음 차례대로 값 넣기(있던 열쇠는 그 자리, 새 열쇠는 끝에).
     "$" 줄은 규칙이 아니라 기록기(서버 바깥: 새 DB · 필멸자 만들기 · 관리자 계정 손질 · 운영 DB에서 읽어 온 상태)다 — C#은 after를 그대로 받는다.

   판(matchEnd → matchSettle)의 검산 결과는 진짜로 다시 둔다(tools/balance/harness.js를 읽기만):
     사람 쪽 판 = harness 문맥 + 무작위를 쓰지 않는 사람 흉내(tools/replay_check.js의 humanPrep을 넓힌 HUMAN_PREP)로 matchStart가 준 시드의 판을 두어
       기록(vlog) · 승패 · 턴 · 부서진 카드를 얻고 matchEnd에 넘긴다.
     검산 = server/replay.js와 똑같이(harness 문맥 · seed(1) · playHeadless({ seed, verify, replay, replayAll, p0, p1, rules })) db의 m.job을 다시 둬 matchSettle에 넘긴다.
     서버 판(matchSrvEnd)의 결과 = harness 문맥에서 두 사람의 저장한 덱을 컴퓨터(보통)끼리 둔 판.
   판 문맥도 시나리오마다 새로 읽는다 — 시나리오끼리 남는 전역이 없어 smoke = 큰 묶음의 앞부분(같은 id = 같은 줄). */
"use strict";
process.env.TZ = "Asia/Seoul";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const { fork } = require("child_process");
const { ROOT, assertBaseline } = require("./load");
const { mulberry32 } = require("./bot");
const { scenarioList, runScenario, N_ALL, N_SMOKE } = require("./meta_scenarios");

const GOLDEN = path.join(__dirname, "golden");
const JSDIR = path.join(ROOT, "js");
/* 사람 흉내(무작위 없음) — tools/replay_check.js의 humanPrep을 넓힌 것: 결정화는 가장 낮은 레벨 한 장, 그다음 높은 레벨부터
   낼 수 있는 유닛 · 마법(actPlace) · 아이템(actEquip — 아이템 없는 첫 유닛)을 세 바퀴. 둔 수는 모두 G.vlog에 남아 검산이 그대로 다시 둔다
   (replay_check처럼 사람 판과 검산 판의 승패 · 턴 · 부서진 카드가 같음 — 컴퓨터 보통을 상대로 반쯤 이긴다) */
const HUMAN_PREP = `
  humanPrep = async function (p) {
    if (crysLeft(p) > 0 && p.hand.length > 3) { const c = p.hand.slice().sort((x, y) => C(x).lv - C(y).lv)[0]; actCrystal(p, c.uid); }
    for (let k = 0; k < 3; k++) for (const it of p.hand.slice().sort((x, y) => C(y).lv - C(x).lv)) {
      const c = C(it); if (canPlay(p, c)) continue;
      if (c.type === "item") { const s = p.field.findIndex(u => u && C(u).type === "unit" && !u.item); if (s >= 0) actEquip(p, it.uid, s); }
      else actPlace(p, it.uid, null);
    }
  };`;
/* 실패 길이 없는 함수(돌려주는 값으로 실패를 알리지 않음) — 덮개 문턱에서 성공만 본다 */
const NO_FAIL = {
  "Store.setDraft": "undefined만 돌려준다(없는 깃발 · 안 가진 깃발이면 아무것도 안 함)",
  "Store.clearDraft": "undefined만",
  "Store.grantGroup": "undefined만(이미 가진 깃발이면 아무것도 안 함)",
  "Store.revokeGroup": "undefined만(처음 깃발이면 아무것도 안 함)",
  "Store.grantAllCards": "undefined만",
  "Store.restock": "undefined만",
  "Store.addGold": "지갑 값(수)만 — 0이면 그대로",
  "Store.shopSet": "늘 { ok: true }",
  "Store.shopStock": "늘 { ok: true }",
  "Store.matchSrvEnd": "undefined만 — 결과는 판 기록의 srvOut(뒤의 matchEnd가 돌려줌)",
  "TradeLocal.board": "늘 { ok: true }", "TradeLocal.mine": "늘 { ok: true }", "TradeLocal.held": "늘 { ok: true }",
  "TradeLocal.notices": "늘 { ok: true }", "TradeLocal.readAll": "늘 { ok: true }", "TradeLocal.prune": "undefined만"
};
/* 덮개가 보는 함수(계획 Task 6 — OPS · TRADE_FNS + liveResult · sweep · prune · 판 길 · 그 밖) */
const COVER = ["saveDeck", "setDraft", "clearDraft", "draftAdd", "buyCard", "sellCard", "grantCard", "addGold", "matchStart", "matchArcade", "matchEnd", "wheelSpin",
  "pilgrimClaim", "upgradeCard", "fuseRare", "questSync", "questClaim", "questReroll", "starClaim", "achClaim", "bookClaim", "titleSet", "rankClaim",
  "grantGroup", "revokeGroup", "grantAllCards", "restock", "shopSet", "shopStock", "matchSettle", "matchSrvEnd", "matchSweep", "refundAllRetiredUpgrades",
  "inviteApply", "register", "login"].map(f => "Store." + f)
  .concat(["board", "get", "mine", "held", "notices", "readAll", "create", "offer", "withdraw", "accept", "cancel", "forceEnd", "liveSettle", "liveResult", "sweep"].map(f => "TradeLocal." + f))
  .concat(["inviteParse"]);
/* 돌려준 값 → "ok" | "fail" | "void" (+ 실패 글) */
function outcome(fn, r) {
  if (r === undefined) return ["void"];
  if (fn === "Store.register" || fn === "Store.login") return r === null ? ["ok"] : ["fail", String(r)];
  if (r === null) return ["fail", "null"];
  if (typeof r === "boolean") return r ? ["ok"] : ["fail", "false"];
  if (typeof r === "number") return /sweep|Sweep|refundAll/.test(fn) ? (r > 0 ? ["ok"] : ["fail", "0"]) : ["ok"];
  if (typeof r === "object") {
    if (r.ok === false) return ["fail", String(r.msg || "")];
    if (r.skip) return ["fail", String(r.skip)];
    if (fn === "Store.draftAdd") return r.added > 0 ? ["ok"] : ["fail", "why:" + r.why];
    return ["ok"];
  }
  return ["ok"];
}

/* ---------- DB 조각 비교(after) ---------- */
const DEPTH = { users: 2, matches: 2, stock: 2, trade: 3 };
function diffDb(a, b) {
  const out = [], s = JSON.stringify;
  const plainObj = x => x !== null && typeof x === "object" && !Array.isArray(x);
  function walk(x, y, p, depth) {
    if (depth === 0 || !plainObj(x) || !plainObj(y)) { if (s(x) !== s(y)) out.push(y === undefined ? [p] : [p, y]); return; }
    const kx = Object.keys(x), ky = Object.keys(y), sx = new Set(kx), sy = new Set(ky);
    const kept = kx.filter(k => sy.has(k)), added = ky.filter(k => !sx.has(k));
    if (s(kept.concat(added)) !== s(ky)) { out.push([p, y]); return; }   // 차례가 바뀜 → 이 층 통째로
    for (const k of kx) if (!sy.has(k)) out.push([p.concat(k)]);
    for (const k of ky) {
      if (!sx.has(k)) out.push([p.concat(k), y[k]]);
      else walk(x[k], y[k], p.concat(k), p.length === 0 ? (DEPTH[k] || 1) - 1 : depth - 1);
    }
  }
  if (a === null) out.push([[], b]); else walk(a, b, [], Infinity);
  return out;
}

/* ---------- 세계: 시나리오 하나의 규칙 문맥 · 시계 · 난수 · 판 문맥 ---------- */
function makeWorld(scn, sink, cov) {
  const R = require(path.join(ROOT, "server", "rules.js")).load();
  const ctx = R.ctx, S = R.Store, T = R.TradeLocal;
  const clock = { t: scn.t0 }, rand = mulberry32(scn.seed);
  let draws = 0, db = null, cur = null, n = 0;
  ctx.__metaNow = () => clock.t;
  ctx.__metaRand = () => { draws++; return rand(); };
  vm.runInContext("Date.now = function now() { return __metaNow(); }; Math.random = function random() { return __metaRand(); };", ctx);
  S.data = null; S.user = () => cur; S.save = () => {}; S.load = () => {}; T.server = true;
  const ev = s => vm.runInContext(s, ctx);
  let H = null;
  const harness = () => {
    if (!H) { const h = require(path.join(ROOT, "tools", "balance", "harness.js")); H = { client: h.load(JSDIR, HUMAN_PREP), verify: h.load(JSDIR), online: h.load(JSDIR) }; }
    return H;
  };
  const harnessOps = {
    $init() { db = { v: 1, created: clock.t, users: {}, session: null, chat: [], stock: {}, shop: null, trade: null, sessions: {}, rev: 0 }; S.data = db; },   // server.js emptyDB()
    $guest(id) {   // server.js guest() 그대로(id는 기록기가 정함)
      const decks = {}, owned = {};
      for (const g of R.GROUP_IDS) { decks[g] = R.freshDeck(g); owned[g] = true; }
      db.users[id] = { id, pw: null, admin: false, guest: true, created: clock.t, group: "B1", owned, collection: {}, decks, stats: { w: 0, l: 0 }, gold: R.ECON.startGold };
    },
    $admin(id) { const u = db.users[id]; delete u.pw; db.session = null; },   // server.js adminUser(): Store.login 뒤 세션을 비우고 암호를 지움
    $set(id, p, ...v) {   // 모험가 칸 하나(길)를 값으로, 값이 없으면 지움
      let o = db.users[id];
      for (const k of p.slice(0, -1)) o = o[k] = o[k] && typeof o[k] === "object" ? o[k] : {};
      if (v.length) o[p[p.length - 1]] = v[0]; else delete o[p[p.length - 1]];
    }
  };
  const resolve = a => a && typeof a === "object" && !Array.isArray(a) && Object.keys(a).length === 1 && typeof a.$user === "string" ? db.users[a.$user] : a;
  const w = {
    cache: {}, ev,
    get db() { return db; },
    now: () => clock.t, advance(ms) { clock.t += Math.max(0, Math.round(ms)); }, setTime(t) { clock.t = Math.max(clock.t, Math.round(t)); },
    lineCount: () => n,
    call(spec) {
      const fn = spec.fn, target = spec.target == null ? null : spec.target;
      const argsJson = JSON.stringify(spec.args || []);
      const before = db ? JSON.parse(JSON.stringify(db)) : null, rng = draws;
      const curId = spec.cur !== undefined ? spec.cur : (fn.startsWith("$") ? null : target);
      cur = curId != null ? db.users[curId] || null : null;
      const args = JSON.parse(argsJson).map(resolve);
      let result;
      try {
        if (fn.startsWith("$")) result = harnessOps[fn](target, ...args);
        else if (fn.startsWith("Store.")) { const f = S[fn.slice(6)]; result = target != null ? f.call(S, db.users[target], ...args) : f.call(S, ...args); }
        else if (fn.startsWith("TradeLocal.")) { const f = T[fn.slice(11)]; result = target != null ? f.call(T, target, ...args) : f.call(T, ...args); }
        else result = ev(fn)(...args);
      } finally { cur = null; }
      const line = { scn: scn.id, i: n++, now: clock.t, fn, target, cur: curId == null ? null : curId, args: JSON.parse(argsJson), rng };
      const rj = result === undefined ? undefined : JSON.stringify(result);
      if (rj !== undefined) line.result = JSON.parse(rj);
      line.after = diffDb(before, JSON.parse(JSON.stringify(db)));
      sink(JSON.stringify(line));
      if (!fn.startsWith("$")) {
        const [o, msg] = outcome(fn, result), c = cov[fn] = cov[fn] || { ok: 0, fail: 0, void: 0, msgs: {} };
        c[o]++; if (msg !== undefined) c.msgs[msg] = (c.msgs[msg] || 0) + 1;
      }
      return result;
    },
    /* 사람 쪽 판(기기) — 기록 · 결과 */
    async playClient({ seed, mseed, p0, p1, rules }) {
      const c = harness().client;
      try {
        c.seed(mseed);
        const g = await c.playHeadless({ seed: seed >>> 0, verify: true, p0, p1, rules });
        return { won: g.winner === 0, turns: g.turn, broken: (g.broken || []).slice(), kills: g.kills ? g.kills[0] : 0, log: g.vlog ? g.vlog.slice() : [] };
      } catch (e) { return null; }
    },
    /* server/replay.js와 같게 */
    async verify(job) {
      const c = harness().verify, out = {};
      try {
        c.seed(1);
        const log = Array.isArray(job.log) ? job.log : [];
        const g = await c.playHeadless({ seed: job.seed >>> 0, verify: true, replay: log.slice(), replayAll: log.slice(), p0: job.p0, p1: job.p1, rules: job.rules || undefined });
        Object.assign(out, { winner: g.winner, turn: g.turn, broken: (g.broken || []).slice(), kills: g.kills ? g.kills[0] : 0 });
      } catch (e) { out.error = String(e && e.message || e).slice(0, 200); }
      return JSON.parse(JSON.stringify(out));
    },
    async playOnline({ seed, mseed, p0, p1 }) {
      const c = harness().online;
      c.seed(mseed);
      const g = await c.playHeadless({ seed: seed >>> 0, verify: true, p0, p1 });
      return { winner: g.winner, turn: g.turn, broken: (g.broken || []).slice(), kills: g.kills ? g.kills.slice() : [0, 0] };
    }
  };
  return w;
}

async function recordScenarios(list, sink, cov) {
  for (const scn of list) await runScenario(makeWorld(scn, sink, cov), scn);
}

function mergeCov(into, c) {
  for (const fn in c) {
    const t = into[fn] = into[fn] || { ok: 0, fail: 0, void: 0, msgs: {} };
    t.ok += c[fn].ok; t.fail += c[fn].fail; t.void += c[fn].void;
    for (const m in c[fn].msgs) t.msgs[m] = (t.msgs[m] || 0) + c[fn].msgs[m];
  }
  return into;
}
/* 문턱: COVER의 함수마다 성공 1번 이상(void도 성공으로 셈), NO_FAIL이 아니면 실패 1번 이상 */
function coverageReport(cov, scenarios, lines) {
  const fns = {};
  for (const fn of Object.keys(cov).sort()) fns[fn] = { ok: cov[fn].ok, fail: cov[fn].fail, void: cov[fn].void, msgs: Object.fromEntries(Object.keys(cov[fn].msgs).sort().map(m => [m, cov[fn].msgs[m]])) };
  const missing = [];
  for (const fn of COVER) {
    const c = cov[fn] || { ok: 0, fail: 0, void: 0 };
    if (c.ok + c.void < 1) missing.push(fn + " 성공");
    if (!NO_FAIL[fn] && c.fail < 1) missing.push(fn + " 실패");
  }
  return { scenarios, lines, tz: "Asia/Seoul", cover: COVER, noFail: NO_FAIL, missing, fns };
}

async function main() {
  assertBaseline(["js", "index.html", "server/rules.js", "tools/balance/harness.js"], "meta_record.js");
  const args = process.argv.slice(2), opt = n => { const i = args.indexOf(n); return i >= 0 ? args[i + 1] : null; };
  if (new Date(Date.UTC(2026, 0, 1, 15, 0, 0)).getDate() !== 2) throw new Error("meta_record: 시간대를 Asia/Seoul로 정하지 못했다(process.env.TZ)");
  const smoke = args.includes("--smoke");
  let list = scenarioList(smoke ? N_SMOKE : N_ALL);
  if (opt("--limit")) list = list.slice(0, +opt("--limit"));
  if (opt("--child")) {   // --jobs의 자식: 맡은 범위만 기록해 파일로
    const [a, b] = opt("--child").split(":").map(Number), out = opt("--child-out");
    const lines = [], cov = {};
    await recordScenarios(list.slice(a, b), l => lines.push(l), cov);
    fs.writeFileSync(out, lines.join("\n") + (lines.length ? "\n" : ""));
    fs.writeFileSync(out + ".cov", JSON.stringify(cov));
    return;
  }
  const OUT = opt("--out") ? path.resolve(opt("--out")) : smoke ? path.join(GOLDEN, "smoke") : GOLDEN;
  fs.mkdirSync(OUT, { recursive: true });
  const jobs = Math.max(1, Math.min(+opt("--jobs") || 1, list.length));
  const t0 = Date.now();
  let text = "", cov = {}, lines = 0;
  if (jobs === 1) {
    const L = [];
    await recordScenarios(list, l => L.push(l), cov);
    text = L.join("\n") + (L.length ? "\n" : ""); lines = L.length;
  } else {
    const tmp = fs.mkdtempSync(path.join(require("os").tmpdir(), "meta-rec-"));
    try {
      const per = Math.ceil(list.length / jobs), parts = [];
      for (let j = 0; j < jobs; j++) {
        const a = j * per, b = Math.min(list.length, a + per); if (a >= b) break;
        const f = path.join(tmp, `part${j}.jsonl`);
        parts.push({ f, p: new Promise((res, rej) => fork(__filename, args.filter((x, i) => x !== "--jobs" && args[i - 1] !== "--jobs").concat(["--child", `${a}:${b}`, "--child-out", f]), { stdio: "inherit" }).on("exit", c => c === 0 ? res() : rej(new Error(`자식 ${j} 끝 코드 ${c}`)))) });
      }
      await Promise.all(parts.map(x => x.p));
      for (const { f } of parts) { const s = fs.readFileSync(f, "utf8"); text += s; lines += s ? s.split("\n").length - 1 : 0; mergeCov(cov, JSON.parse(fs.readFileSync(f + ".cov", "utf8"))); }
    } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
  }
  fs.writeFileSync(path.join(OUT, "meta.jsonl.gz"), require("zlib").gzipSync(Buffer.from(text, "utf8"), { level: 9 }));   // 줄이 같으면 같은 바이트(머리의 시각은 0)
  const rep = coverageReport(cov, list.length, lines);
  fs.writeFileSync(path.join(OUT, "meta_coverage.json"), JSON.stringify(rep, null, 2) + "\n");
  console.log(`meta: 시나리오 ${list.length} · 줄 ${lines} · ${(Buffer.byteLength(text) / 1048576).toFixed(2)} MB → ${path.relative(process.cwd(), OUT) || "."} (${((Date.now() - t0) / 1000).toFixed(1)}초)`);
  console.log(rep.missing.length ? `  덮개 모자람: ${rep.missing.join(" · ")}` : `  덮개: 함수 ${COVER.length}개 모두 성공 · 실패(실패 길 없는 ${Object.keys(NO_FAIL).length}개는 성공만)`);
}

if (require.main === module) main().catch(e => { console.error(e && e.stack || e); process.exit(1); });
module.exports = { diffDb, outcome, coverageReport, COVER, NO_FAIL, HUMAN_PREP };
