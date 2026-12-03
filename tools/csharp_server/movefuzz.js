/* 받은 수 퍼징 정답 만들기 (서버 계획 Task 17 — docs/superpowers/plans/2026-12-03-unity-server.md)
   node tools/csharp_server/movefuzz.js [수 개수=10000] [--seed n]
     → tools/csharp_server/movefuzz.jsonl.gz

   진짜 server/matchwork.js(일꾼 여럿을 fork)에 smoke online 판(tools/oracle/golden/smoke/online.jsonl.gz)의 log 앞부분 + 무작위 · 경계 값 수 1~2개를 넣고
   그 답(bad · wait · p · error)을 적는다. C# 시험 ServerMove_FromJson_SameAcceptAsMatchworkJs가 같은 JSON 글을 ServerMove.FromJson → ServerMatch.Replay로 두어 견준다.
   수는 JSON 글 그대로 적는다(1.0 · -0 · "__proto__" 열쇠 같은 글 모양까지 — 일꾼도 그 글을 JSON.parse한 값을 받는다).
   줄: 첫 줄 { meta } · 그다음 { id, cut, add: "JSON 글(배열)", try, bad, wait, p, err } — cut = 바탕 log에서 쓴 앞부분 수 */
"use strict";
const path = require("path"), fs = require("fs"), zlib = require("zlib");
const { fork } = require("child_process");
const ROOT = path.join(__dirname, "..", "..");
const MATCHWORK = path.join(ROOT, "server", "matchwork.js");
const SMOKE = path.join(ROOT, "tools", "oracle", "golden", "smoke", "online.jsonl.gz");
const OUT = path.join(__dirname, "movefuzz.jsonl.gz");

const argv = process.argv.slice(2);
const N = +argv.find(a => /^\d+$/.test(a)) || 10000;
const SEED = argv.includes("--seed") ? +argv[argv.indexOf("--seed") + 1] : 20261204;

/* 정해진 난수(mulberry32) — 같은 씨면 같은 수 */
let rs = SEED >>> 0;
const rnd = () => { rs = (rs + 0x6D2B79F5) >>> 0; let t = rs; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
const ri = n => Math.floor(rnd() * n);
const pick = a => a[ri(a.length)];
const chance = p => rnd() < p;

/* ---------- 일꾼 ---------- */
function worker() {
  const env = Object.assign({}, process.env); delete env.STATGUIDE_OFF;
  const w = fork(MATCHWORK, [], { env, stdio: ["ignore", "ignore", "inherit", "ipc"] });
  const waiting = new Map(); let jid = 0, ready;
  const up = new Promise(r => { ready = r; });
  w.on("message", m => { if (m.ready) ready(); else if (waiting.has(m.jid)) { waiting.get(m.jid)(m); waiting.delete(m.jid); } });
  return { w, ask: async job => { await up; return new Promise(r => { job.jid = ++jid; waiting.set(job.jid, r); w.send(job); }); } };
}

/* ---------- 바탕 판 ---------- */
const games = zlib.gunzipSync(fs.readFileSync(SMOKE)).toString("utf8").split("\n").filter(Boolean).map(l => JSON.parse(l));
const mwDeck = c => ({ name: c.name, group: c.group, cards: Object.fromEntries(c.cards) });
const CUTS = [0, 1, 2, 3, 4, 5, 7, 9, 12, 16, 21, 28, 36, 47, 60, 80];

/* ---------- 값 고르기 ---------- */
/* 글 그대로 넣을 경계 값(JSON.stringify로는 못 만드는 모양 포함) */
const WEIRD_INT = ["-1", "1e7", "10000000", "2147483648", "-2147483649", "9007199254740993", "1e300", "-0", "-0.0", "0.5", "1.5", "1e-7", "\"0\"", "\"1\"", "true", "false", "null", "[]", "[0]", "{}", "\"\""];
const intText = (good) => {   // good: 쓸 만한 정수 후보
  const r = rnd();
  if (r < 0.7 && good.length) { const v = pick(good); return chance(0.1) ? v + ".0" : String(v); }
  if (r < 0.8) return String(ri(40));
  return pick(WEIRD_INT);
};
const FNS = ["actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actMove", "actShuffle", "order"];
const FN_WEIRD = ["\"constructor\"", "\"__proto__\"", "\"toString\"", "\"hasOwnProperty\"", "\"ActPlace\"", "\"\"", "5", "null", "true", "[\"actPlace\"]", "[[\"actCrystal\"]]", "[\"order\"]", "[\"actPlace\",\"x\"]", "{}", "\"actPlace \""];

function moveText(st, base) {
  const v0 = st.views[0], pl = v0.players.map((p, i) => st.views[i].players[i]);
  const handU = i => pl[i].hand.map(h => h.uid), fieldU = i => pl[i].field.filter(Boolean).map(x => x.uid);
  const anyU = [...handU(0), ...handU(1), ...fieldU(0), ...fieldU(1)];
  const who = st.p != null ? st.p : ri(2);
  const pText = () => chance(0.85) ? (chance(0.8) ? String(who) : String(1 - who)) : pick(["2", "-1", "\"0\"", "\"1\"", "1.0", "-0", "0.5", "null", "true", "[0]", "1e10"]);
  const kv = [];
  const r = rnd();
  let t;
  if (r < 0.42) t = "act"; else if (r < 0.52) t = "ready"; else if (r < 0.62) t = "mull"; else if (r < 0.82) t = "coin"; else if (r < 0.88) t = "cdone";
  else t = null;
  const tText = t == null ? pick(["\"x\"", "1", "null", "[\"act\"]", "\"ACT\"", "\"ready \""]) : JSON.stringify(t);
  if (!(t == null && chance(0.3))) kv.push(["t", tText]);
  if (t !== "cdone" || chance(0.3)) { if (chance(0.95)) kv.push(["p", pText()]); }
  if (t === "act" || (t == null && chance(0.4))) {
    const fn = chance(0.9) ? pick(FNS) : null;
    kv.push(["fn", fn ? JSON.stringify(fn) : pick(FN_WEIRD)]);
    if (chance(0.95)) {
      if (fn === "order" && chance(0.8)) {
        let h = handU(who).slice();
        for (let i = h.length - 1; i > 0; i--) { const j = ri(i + 1); [h[i], h[j]] = [h[j], h[i]]; }
        const k = rnd();
        if (k < 0.15 && h.length) h.pop(); else if (k < 0.25 && h.length) h.push(h[0]); else if (k < 0.32) h.push(pick(anyU.concat([999]))); else if (k < 0.37 && h.length) h[0] = h[0] + 0.5;
        const inner = chance(0.08) ? pick(["null", "5", "\"1,2\"", "{}"]) : "[" + h.map(String).join(",") + "]";
        kv.push(["a", chance(0.9) ? "[" + inner + "]" : pick(["[]", "[" + inner + ",1]", inner])]);
      } else {
        const n = pick([0, 1, 1, 2, 2, 2, 3, 4]);
        const els = [];
        for (let i = 0; i < n; i++) {
          if (i === 0) els.push(intText(handU(who).concat(fieldU(who))));
          else els.push(chance(0.25) ? "null" : intText([0, 1, 2, 3, 4, 5, ...fieldU(who), ...handU(who)]));
        }
        kv.push(["a", chance(0.93) ? "[" + els.join(",") + "]" : pick(["null", "{}", "\"[1]\"", "1", "{\"0\":1,\"length\":1}"])]);
      }
    }
  } else if (t === "mull") {
    const h = handU(who), u = h.filter(() => chance(0.35));
    if (chance(0.15)) u.push(pick(anyU.concat([999, 0])));
    const els = u.map(x => chance(0.05) ? pick(["\"" + x + "\"", x + ".5", x + ".0", "null"]) : String(x));
    kv.push(["u", chance(0.92) ? "[" + els.join(",") + "]" : pick(["null", "{}", "\"1\"", "3", "[[1]]"])]);
  } else if (t === "coin") {
    const turn = v0.turn;
    const cands = st.coins || [];
    const c = cands.length && chance(0.6) ? pick(cands) : null;
    kv.push(["turn", chance(0.9) ? String(turn) : intText([turn - 1, turn + 1, 0])]);
    kv.push(["n", c && chance(0.85) ? String(c.n) : intText([0, 1, 2, 3, 5, 8])]);
    kv.push(["uid", c && chance(0.85) ? String(c.uid) : intText(fieldU(0).concat(fieldU(1)))]);
    kv.push(["idx", c && chance(0.85) ? String(c.idx) : intText([0, 1, 2, 3])]);
    if (c && chance(0.85)) { const k = kv.findIndex(x => x[0] === "p"); if (k >= 0) kv[k][1] = String(c.p); }
  }
  /* 덤 열쇠 · 섞기 */
  if (chance(0.05)) kv.push(["i", String(ri(5))]);
  if (chance(0.04)) kv.push(["x", "1"]);
  for (let i = kv.length - 1; i > 0; i--) { const j = ri(i + 1); [kv[i], kv[j]] = [kv[j], kv[i]]; }
  let text = "{" + kv.map(([k, x]) => JSON.stringify(k) + ":" + x).join(",") + "}";
  const z = rnd();
  if (z < 0.02) text = pick(["null", "5", "\"act\"", "[]", "[{\"t\":\"ready\",\"p\":" + who + "}]", "true"]);
  else if (z < 0.035) text = "{\"__proto__\":" + text + "}";                                     // 원형으로 물려받기
  else if (z < 0.045) text = "{\"__proto__\":" + text + ",\"p\":" + pText() + "}";
  else if (z < 0.05) text = "{\"__proto__\":[1,2]," + text.slice(1);
  else if (z < 0.055 && kv.length) text = text.slice(0, -1) + "," + JSON.stringify(kv[0][0]) + ":" + pick(["null", "1", "\"x\""]) + "}";   // 같은 열쇠 두 번(뒤의 것)
  return text;
}

/* 전투를 기다리는 자리의 다시 던질 수 있는 코인 후보(tools/match/test.js clientCombat과 같은 셈) */
const { load } = require("../balance/harness");
const H = load(path.join(ROOT, "js"));
const coinsOf = H.ev(`(function (js) { const pl = JSON.parse(js), rec = []; setCombatRules(pl.rules);
  const X = ctx(pl.start.map(cloneForCombat), pl.attacker, pl.turn, rec, { seed: pl.seed, over: pl.over, rules: pl.rules }); runCombatCore(X); resetRng();
  const neg = (o, who) => { const sw = o.parts.some(k => k.v > 0) && o.parts.some(k => k.v < 0), sum = f => o.parts.reduce((s, k) => s + (f(k) ? k.v : 0), 0); return ((sw && sum(k => (k.st === "a") === (who === "a"))) || sum(() => true)) < 0; };
  const coins = []; for (const z of rec) { const c = z.fx.coin; if (!c) continue; for (const who of ["a", "d"]) { if (who === "d" && c.keptD) continue;
    for (const o of coinGroups(who === "a" ? c.coinsA : c.coinsD)) if (o.p > 0 && o.p < 1) coins.push({ n: c.n, p: who === "a" ? c.pa : c.pd, uid: who === "a" ? c.a : c.d, idx: o.g, bad: neg(o, who) ? !!o.heads : !o.heads }); } }
  return JSON.stringify(coins); })`);

(async () => {
  const t0 = Date.now();
  const W = Array.from({ length: Math.max(1, Math.min(8, require("os").cpus().length - 1)) }, worker);
  let wi = 0; const ask = job => W[wi++ % W.length].ask(job);
  /* 바탕: 판마다 앞부분 */
  const bases = [];
  for (const g of games) for (const cut of CUTS) {
    if (cut > g.log.length) continue;
    const job = { key: g.key, p0: mwDeck(g.p0), p1: mwDeck(g.p1), log: g.log.slice(0, cut), try: null };
    const st = await W[0].ask(job);
    if (!st.views || st.bad != null || st.error) continue;
    if (st.wait === "combat") st.coins = JSON.parse(coinsOf(JSON.stringify({ seed: st.combat.seed, start: st.combat.start, over: st.combat.over, turn: st.combat.turn, attacker: st.combat.attacker, rules: st.combat.rules })));
    bases.push({ g, cut, job, st });
  }
  const per = Math.ceil(N / bases.length);
  const cases = [];
  for (const b of bases) for (let k = 0; k < per && cases.length < N; k++) {
    const adds = [moveText(b.st, b)];
    if (chance(0.15)) adds.unshift(moveText(b.st, b));
    cases.push({ b, add: "[" + adds.join(",") + "]" });
  }
  const res = await Promise.all(cases.map(c => {
    const add = JSON.parse(c.add);
    const log = c.b.job.log.concat(add);
    return ask({ key: c.b.job.key, p0: c.b.job.p0, p1: c.b.job.p1, log, try: log.length - 1 });
  }));
  const lines = [JSON.stringify({ meta: { n: cases.length, seed: SEED, bases: bases.length, smoke: "tools/oracle/golden/smoke/online.jsonl.gz", made: "node tools/csharp_server/movefuzz.js" } })];
  const tally = { ok: 0, bad: 0, err: 0, wait: {} };
  cases.forEach((c, i) => {
    const r = res[i], o = { id: c.b.g.id, cut: c.b.cut, add: c.add, try: c.b.cut + JSON.parse(c.add).length - 1, bad: r.bad == null ? null : r.bad, wait: r.wait || null, p: r.p == null ? null : r.p, err: !!r.error };
    if (o.err) tally.err++; else if (o.bad != null) tally.bad++; else { tally.ok++; tally.wait[o.wait] = (tally.wait[o.wait] || 0) + 1; }
    lines.push(JSON.stringify(o));
  });
  fs.writeFileSync(OUT, zlib.gzipSync(lines.join("\n") + "\n", { level: 9 }));
  for (const w of W) w.w.kill();
  console.log(`movefuzz: 바탕 ${bases.length} · 수 ${cases.length} — 받음 ${tally.ok} ${JSON.stringify(tally.wait)} · 거절 ${tally.bad} · 오류 ${tally.err} · ${Date.now() - t0}ms → ${path.relative(ROOT, OUT)}`);
})().catch(e => { console.error(e); process.exit(1); });
