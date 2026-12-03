/* server/match.js 대역 — tools/match/test.js처럼 makeMatches를 프로세스 안에서 부르는 시험을 C# 서버에 돌린다 (서버 계획 Task 21)
   run.js가 require("…/server/match.js")를 이 파일로 돌린다. makeMatches를 부르면 C# 서버를 --test-hooks로 띄우고
   같은 이름의 함수(create · handle · sweep · forget · stop · of · get · count · MATCH)를 POST /api/test/match로 옮긴다.

   get(id)이 돌려주는 판 객체는 match.js의 m과 같은 이름(wait · p · mull · first · at · log · st.combat.end · result)이고, 서버에 물을 때마다 그 자리에서 고친다.
   시험이 m.first · m.at을 고치면 다음 sweep() 앞에 서버로 보낸다. m.chain은 "앞선 일이 끝난 뒤 판을 다시 읽는" 약속이다.
   알려진 차이: C# 서버의 JSON은 열쇠를 정렬해 쓴다(Core Canon). st.combat.end는 시험이 기기 쪽 JS 전투의 끝 그림과 JSON.stringify로 견주므로,
   이 대역이 같은 전투를 JS로 셈한 그림의 열쇠 차례로 서버 값을 다시 늘어놓는다(값은 서버 것 그대로 — 열쇠가 다르면 그대로 남아 견줌이 틀린다). */
"use strict";
const path = require("path"), fs = require("fs"), os = require("os");
const cp = require("child_process");
const ROOT = path.join(__dirname, "..", "..");
const CONF = process.env.ETHERION_CS_CONFIG || "Debug";
const DLL = process.env.ETHERION_CS_DLL || path.join(ROOT, "dotnet", "Etherion.Server", "bin", CONF, "net10.0", "Etherion.Server.dll");

const MATCH = { max: 300, holdMs: 20000, goneMs: 90000, mullMs: 40000, cdoneMs: 600000, overMs: 600000, logMax: 4000, evKeep: 200 };
const MATCH_LIMITS = { matchAct: { n: 600, ms: 60e3 } };

/* JS 전투로 끝 그림의 열쇠 차례 얻기 (tools/match/test.js clientCombat과 같은 셈) */
let H = null;
function jsEnd(combat) {
  if (!H) {
    const { load } = require("../balance/harness");
    const C = load(path.join(ROOT, "js"));
    H = C.ev(`(function (js) { const pl = JSON.parse(js), rec = []; setCombatRules(pl.rules);
      const X = ctx(pl.start.map(cloneForCombat), pl.attacker, pl.turn, rec, { seed: pl.seed, over: pl.over, rules: pl.rules }); runCombatCore(X); resetRng();
      return JSON.stringify(rec.length ? rec[rec.length - 1].snap : null); })`);
  }
  return JSON.parse(H(JSON.stringify(combat)));
}
function orderLike(v, tpl) {
  if (Array.isArray(v)) return v.map((x, i) => orderLike(x, Array.isArray(tpl) ? tpl[i] : undefined));
  if (!v || typeof v !== "object") return v;
  const out = {}, t = tpl && typeof tpl === "object" && !Array.isArray(tpl) ? tpl : {};
  for (const k of Object.keys(t)) if (k in v) out[k] = orderLike(v[k], t[k]);
  for (const k of Object.keys(v)) if (!(k in out)) out[k] = orderLike(v[k], undefined);
  return out;
}

function makeMatches({ log } = {}) {
  const TMP = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-match-shim-"));
  const PORT = 23000 + Math.floor(Math.random() * 2000), BASE = `http://127.0.0.1:${PORT}`;
  fs.writeFileSync(path.join(TMP, "config.json"), JSON.stringify({ port: PORT, host: "127.0.0.1" }));
  const srv = cp.spawn("dotnet", [DLL, "--config", path.join(TMP, "config.json"), "--data", path.join(TMP, "db.json"), "--no-open", "--test-hooks"], { stdio: ["ignore", "pipe", "pipe"] });
  let out = "";
  srv.stdout.on("data", d => { out += d; }); srv.stderr.on("data", d => { out += d; process.stderr.write(d); });
  const sleep = ms => new Promise(r => setTimeout(r, ms));
  const up = (async () => {
    for (let i = 0; i < 200; i++) { await sleep(100); try { if ((await (await fetch(BASE + "/api/hello")).json()).ok) return; } catch (e) {} }
    throw new Error("C# 서버가 뜨지 않았습니다\n" + out);
  })();
  const post = async body => { await up; const r = await fetch(BASE + "/api/test/match", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) }); const t = await r.text(); return t ? JSON.parse(t) : null; };

  const cache = new Map();   // id → 판 객체(시험이 쥐고 있는 것)
  const where = new Map();   // uid → 판 id
  let pending = Promise.resolve();
  function take(d) {
    if (!d || !d.m) return null;
    const s = d.m;
    let m = cache.get(s.id);
    if (!m) {
      m = { id: s.id };
      Object.defineProperty(m, "chain", { enumerable: false, get: () => (pending = pending.then(() => post({ a: "chain", id: m.id }).then(take))).then(() => {}) });
      cache.set(s.id, m);
    }
    const end = s.st && s.st.combat && s.st.combat.end;
    if (end && s.st.combat.seed != null) s.st.combat.end = orderLike(end, jsEnd(s.st.combat));
    Object.assign(m, { uids: s.uids, wait: s.wait, p: s.p, ver: s.ver, evN: s.evN, first: s.first.slice(), seen: s.seen, at: s.at, mull: s.mull, cdone: s.cdone, cturn: s.cturn, log: s.log, st: s.st, result: s.result });
    m._sent = { first: s.first.slice(), at: s.at };
    s.uids.forEach((u, k) => { if (s.of[k] != null) where.set(u, s.of[k]); else if (where.get(u) === s.id) where.delete(u); });
    return m;
  }
  /* 시험이 고친 first · at을 서버로 */
  async function push() {
    for (const m of cache.values()) {
      if (!m._sent) continue;
      if (m.first[0] !== m._sent.first[0] || m.first[1] !== m._sent.first[1] || m.at !== m._sent.at) take(await post({ a: "set", id: m.id, first: m.first, at: m.at }));
    }
  }
  const refreshAll = async () => { for (const id of [...cache.keys()]) take(await post({ a: "get", id })); };

  async function create(a, b, info) {
    await pending;
    const r = await post({ a: "create", A: a, B: b, info: info || {} });
    if (r && r.id) take(await post({ a: "get", id: r.id }));
    for (const x of [a, b]) { const id = where.get(x.uid); if (id && id !== (r && r.id) && cache.has(id)) take(await post({ a: "get", id })); }
    return r;
  }
  async function handle(u, body) {
    await pending;
    const r = await post({ a: "handle", uid: u && u.id, body });
    const id = body && body.id && String(body.id);
    if (id) take(await post({ a: "get", id }));
    return r;
  }
  function sweep() { pending = pending.then(async () => { await push(); await post({ a: "sweep" }); await refreshAll(); }); }
  function forget(uid) { pending = pending.then(async () => { await post({ a: "forget", uid }); await refreshAll(); }); }
  function stop() { try { srv.kill(); } catch (e) {} }
  process.on("exit", stop);
  return { handle, create, sweep, forget, stop, of: uid => where.get(uid) || null, get: id => cache.get(id) || null, count: () => cache.size, MATCH };
}

module.exports = { makeMatches, MATCH, MATCH_LIMITS };
