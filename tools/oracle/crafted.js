/* ETHERION 짠 전투 · 짠 판 기록 — golden/crafted/의 경우를 기준 JS(b7deed93)로 기록한다(둘 다 커밋).
   node tools/oracle/crafted.js
     specs.json       → fights.jsonl.gz   짠 전투(아래)
     match-specs.json → matches.jsonl.gz  짠 판(R35, 아래 "짠 판")
   무작위 정답 묶음(scenarios.js)에 나올 수 없는 갈래(지난 턴에서 넘어온 keep · 드문 짝)를 사람이 짠다. C# Fights_Crafted_MatchGolden이
   Ported 문 없이 모든 줄을 돌므로, 줄마다 그때까지 옮긴 코드만 쓰게 짠다(뒤 Task가 줄을 더하고 시험의 수를 고친다).

   specs.json = [{ id, task, why, seed, ai, turn, sides: [편 0, 편 1] }]. task · why는 사람이 읽는 것(줄에는 들지 않는다).
     편: { field: [유닛 …] } + 바꿀 Side 값(life · group · burn · fell · crystals · reload · bonus · light …).
         기본은 scenarios.js mkSide와 같게 { idx, name: "P"+idx, life: 30, crystals: [], burn: [], reload: 0, bonus: 0, group: "B1" }, 칸은 RULES.slots까지 null.
     유닛: "카드 id" | { id, item?: "아이템 id", keep?: { … }, summoned?: 턴, hc?: { fear|plague: n } }. uid는 7000001부터 편 0 → 편 1 차례(mkSide와 같음), 아이템은 { id, coins: [] }.
         keep이 있으면 기준 JS resetTurn으로 t를 만든 뒤 t.keep을 넣는다(기록기 fight()가 다시 resetTurn해도 keep은 남는다 — 지난 턴에서 넘어온 값).
         summoned가 있으면 it.summoned(전장에 오른 턴 — 이번 턴이면 [경계의 화살]이 본다, Task 12).
         hc가 있으면 it.hc(핸드에서 걸린 [저주] — 기록기 fight()의 resetTurn이 a1HandCurseIn으로 keep.curse에 옮긴다, Task 12).
   줄 꼴은 record.js fights와 같다(set "crafted") — 줄마다 replayFight(새 vm 문맥).

   짠 판(R35): 무작위 정답 묶음(scenarios.js — 판 규칙이 늘 {})이 닿지 못하는 판 갈래 — 원정 판 규칙(expedition.js DRAGONS[].rule · VOID_SEAT.rule을
   matchCfg처럼 { 규칙, name, text }로) · 나가기(surrender) · 가린 마법(spellHidden · eyeOpen) · 칸 밖 actMove(moveField).
   판은 record.js playMatch 그대로(사람 쪽 = bot.js 봇, cfg.rules만 더함). 봇에 끼워 넣는 수(inject)와 갈고리(hooks)만 여기 있다:
     look   그 쪽 준비를 시작할 때마다 { t: "look", who, eye: [보는 사람 0 · 1의 eyeOpen], hid: [[보는 사람 0에게 가린 uid …], [1 …]], spells: [[0번 전장의 마법 uid …], [1 …]] }
            — game.js 화면 절의 spellHidden(2271) · eyeOpen(2273)을 글 그대로 가져와(record.js COIN_SRC처럼) G.viewer만 바꿔 부른다
     quit   그 턴 이후 첫 준비에서 나가기 — game.js surrender(4995–5008)를 글 그대로 가져오되 묻는 창 한 줄(await modal)만 "나가기"(true)로 바꾼다.
            모드 ai의 나간 쪽은 늘 0번(5000)이라 who 0만 된다. { t: "surrender", who, state }
     tryPlace  손의 첫 마법(유닛 · 아이템이 아닌 카드)을 actPlace — 판 규칙 noSpell이면 둘 수 없다: { t: "act", …, ok: false, why: canPlay 글, state }
     moveOut   전장 카드가 둘 이상인 첫 준비에서 actMove(맨 앞 칸, 길이 + 2 | -1) — moveField의 칸 밖 대입(QUIRKS)
   match-specs.json = [{ id, why, branch, seed, rules?, p0, p1, bots: [봇 시드 | null], inject?: [{ kind, who, to?, turn? }] }]
     편: { group, deck?: "base"(기본, STARTER_DECKS) | "elite"(HARD_DECKS) | [[id, n] …], ai?: null | "normal" | "hard" }
     branch: 이 판이 닿아야 하는 갈래 — 기록한 뒤 아래 reached()가 확인하고, 닿지 않으면 멈춘다(조용히 쓰지 않는다).
       lifeCap = lifeTide의 상한(beginTurn 389 Math.min(RULES.lifeCap, …)) — 판마다 beginTurn · refill을 지켜보기만 하는 감싸개(TIDE_SRC)가
       "턴 시작 생명 + lifeTide > lifeCap"인 자리를 적는다. 감싸개는 원래 함수를 그대로 부르고 값을 바꾸지 않는다(다른 판의 줄이 바이트까지 그대로).
   줄 = record.js matches 꼴 + rules(있으면) · result.reason, set "crafted". C# Matches_Crafted_MatchGolden이 사건마다 견준다. */
"use strict";
const fs = require("fs");
const path = require("path");
const zlib = require("zlib");
const { assertBaseline, ROOT } = require("./load");
const { canon } = require("./canon");
const { makeBot } = require("./bot");
const R = require("./record");

const DIR = path.join(__dirname, "golden", "crafted");
const SIDE_UID0 = 7e6;
const SIDE_KEYS = new Set(["field", "life", "group", "burn", "fell", "crystals", "reload", "bonus", "light"]);
const UNIT_KEYS = new Set(["id", "item", "keep", "summoned", "hc"]);

function sidesOf(V, spec) {
  if (!Array.isArray(spec.sides) || spec.sides.length !== 2) throw new Error(`${spec.id}: sides는 둘`);
  const slots = V.ev("RULES.slots"), tu = { n: SIDE_UID0 };
  return spec.sides.map((o, idx) => {
    for (const k in o) if (!SIDE_KEYS.has(k)) throw new Error(`${spec.id}: 편 ${idx}의 모르는 열쇠 ${k}`);
    const s = Object.assign({ idx, name: "P" + idx, life: 30, crystals: [], burn: [], reload: 0, bonus: 0, group: "B1" }, o, { field: [] });
    if (o.field.length > slots) throw new Error(`${spec.id}: 편 ${idx}의 칸이 ${slots}보다 많다`);
    for (const x of o.field) {
      if (x == null) { s.field.push(null); continue; }
      const u = typeof x === "string" ? { id: x } : x;
      for (const k in u) if (!UNIT_KEYS.has(k)) throw new Error(`${spec.id}: ${u.id}의 모르는 열쇠 ${k}`);
      if (!V.api.CARDS[u.id] || (u.item && !V.api.CARDS[u.item])) throw new Error(`${spec.id}: 모르는 카드 ${u.id} / ${u.item}`);
      const it = { uid: ++tu.n, id: u.id, item: u.item ? { id: u.item, coins: [] } : null };
      if (u.summoned != null) it.summoned = u.summoned;
      if (u.hc) it.hc = u.hc;
      if (u.keep) { V.resetTurn(it); it.t.keep = JSON.parse(JSON.stringify(u.keep)); }
      s.field.push(it);
    }
    while (s.field.length < slots) s.field.push(null);
    return s;
  });
}

/* ---------- 짠 판 ---------- */
const GAME = fs.readFileSync(path.join(ROOT, "js", "game.js"), "utf8").replace(/\r\n/g, "\n");
const lift = (re, what) => { const m = GAME.match(re); if (!m) throw new Error(`crafted.js: game.js에서 ${what}을 찾지 못했다`); return m[0]; };
const LOOK_SRC = lift(/^const spellHidden = .*$/m, "spellHidden") + "\n" + lift(/^function eyeOpen\(.*$/m, "eyeOpen");
const QUIT_SRC = (() => {
  const lines = lift(/^async function surrender\(\) \{[\s\S]*?\n\}$/m, "surrender").split("\n");
  const at = lines.findIndex(l => /^\s*const v = await modal\(/.test(l));
  if (at < 0 || lines.filter(l => l.includes("await")).length !== 1) throw new Error("crafted.js: surrender의 묻는 창(await modal) 줄이 하나가 아니다");
  lines[at] = "  const v = true;   // crafted.js: 묻는 창에서 \"나가기\"를 고른 것";
  return lines.join("\n").replace(/^async function surrender\(\)/, "function surrender()");
})();
const NO_SPELL = "이 땅에서는 마법이 지워집니다. (판 규칙 · 오블리온)";   // game.js 119
/* beginTurn(383) 지켜보기: 규칙 lifeTide가 있고 턴 2부터(389와 같은 조건) 턴 시작 생명 + lifeTide가 RULES.lifeCap을 넘은 편을 __tideCaps에 적는다.
   tided = 389 바로 뒤의 생명 — 395 refill이 보충한 장수만큼 생명을 깎으므로(141) beginTurn이 끝난 뒤가 아니라 그 편의 refill에 들어설 때 읽는다.
   원래 beginTurn · refill을 그대로 부르고 돌려준다 — 판은 바뀌지 않는다 */
const TIDE_SRC = `{
  const OB = beginTurn, OR = refill;
  let mid = null;
  this.__tideCaps = [];
  refill = function (p) { if (mid && !(p.idx in mid)) mid[p.idx] = p.life; return OR.apply(this, arguments); };
  beginTurn = function () {
    const before = G.players.map(p => p.life);
    mid = {};
    try { return OB.apply(this, arguments); }
    finally {
      const tide = G.rules && G.rules.lifeTide;
      if (tide && G.turn > 1) G.players.forEach((p, i) => { if (before[i] + tide > RULES.lifeCap) __tideCaps.push({ turn: G.turn, who: i, before: before[i], tided: i in mid ? mid[i] : null }); });
      mid = null;
    }
  };
}`;
const MATCH_KEYS = new Set(["id", "why", "branch", "seed", "rules", "p0", "p1", "bots", "inject"]);
const RULE_KEYS = new Set(["defAll", "hpAll", "coinMul", "lifeTide", "handSize", "noHeal", "freeItem", "noSpell", "name", "text"]);

function sideCfg(V, spec, i) {
  const o = spec["p" + i], A = V.ev("({ STARTER_DECKS, HARD_DECKS })"), pairs = d => Object.keys(d).map(id => [id, d[id]]);
  if (!o || !A.STARTER_DECKS[o.group]) throw new Error(`${spec.id}: p${i}의 깃발이 없다`);
  const cards = Array.isArray(o.deck) ? o.deck.map(x => x.slice()) : o.deck === "elite" ? pairs(A.HARD_DECKS[o.group]) : pairs(A.STARTER_DECKS[o.group]);
  for (const [id] of cards) if (!V.api.CARDS[id]) throw new Error(`${spec.id}: 모르는 카드 ${id}`);
  return { name: "P" + i, group: o.group, cards, isAI: !!o.ai, ai: o.ai || null };
}

/* 판 vm에 가린 마법 · 나가기를 넣는다(화면 절 — 로더가 잘라 없다) */
function craftedHooks(V) {
  V.ev(LOOK_SRC + `
    this.__look = function () {
      const v0 = G.viewer, out = { eye: [], hid: [[], []], spells: G.players.map(p => p.field.filter(it => it && isSpell(it)).map(it => it.uid)) };
      for (const v of [0, 1]) {
        G.viewer = v;
        out.eye.push(eyeOpen(v));
        for (const p of G.players) for (const it of p.field) if (it && spellHidden(it, p)) out.hid[v].push(it.uid);
      }
      G.viewer = v0;
      return out;
    };`);
  const quit = V.ev(`(function () {
    const sfx = () => {}, FX = {}, modal = () => { throw new Error("modal"); }, exitMatch = () => { throw new Error("surrender: 판이 이미 끝났다"); },
      Online = { send() { throw new Error("online"); }, flush() {} };
    ${QUIT_SRC}
    return surrender; })()`);
  const A = V.api;
  return {
    look: p => Object.assign({ t: "look", who: p.idx }, V.__look()),
    quit: p => {
      quit();
      const G = V.getG();
      if (G.phase !== "over" || G.winner !== 1 - p.idx) throw new Error(`surrender가 ${p.idx}번을 진 쪽으로 하지 않았다(모드 ai는 늘 0번 — game.js 5000)`);
    },
    refused: (p, m) => {
      if (m.fn !== "actPlace" && m.fn !== "actEquip") return undefined;
      const it = p.hand.find(x => x.uid === m.a[0]);
      return it ? A.canPlay(p, A.C(it)) : undefined;
    }
  };
}

/* 사람 쪽: bot.js 봇에 inject 수를 끼운다 */
function craftedDecider(V, spec, i) {
  const bot = makeBot(spec.bots[i]), todo = (spec.inject || []).filter(x => x.who === i).map(x => Object.assign({ done: false }, x));
  const pick = (x, p, A, k) => {
    switch (x.kind) {
      case "look": return k === 0 ? { look: true } : null;
      case "quit": return V.getG().turn >= x.turn ? { quit: true } : null;
      case "tryPlace": { const it = p.hand.find(h => !["unit", "item"].includes(A.C(h).type)); return it ? { fn: "actPlace", a: [it.uid, null] } : null; }
      case "moveOut": {
        const at = p.field.map((u, s) => (u ? s : -1)).filter(s => s >= 0);
        if (at.length < 2) return null;
        if (x.to !== "past" && x.to !== "neg") throw new Error(`${spec.id}: moveOut.to는 past | neg`);
        return { fn: "actMove", a: [at[0], x.to === "past" ? p.field.length + 2 : -1] };
      }
    }
    throw new Error(`${spec.id}: 모르는 inject ${x.kind}`);
  };
  return {
    mulligan: (p, A) => bot.mulligan(p, A),
    coin: (P, who, groups, A, x) => bot.coin(P, who, groups, A, x),
    prep(p, A, k) {
      for (const x of todo) {
        if (x.done) continue;
        const m = pick(x, p, A, k);
        if (m) { if (x.kind !== "look") x.done = true; return m; }
      }
      return bot.prep(p, A, k);
    }
  };
}

/* 판 규칙을 뺀 같은 줄(사람 쪽 수 그대로)을 다시 둔다 — 규칙이 판을 바꿨으면 다시 두기가 멈추거나 state가 다르다.
   대조: 규칙을 둔 채 다시 두면 state가 모두 같아야 한다(아니면 이 비교는 증거가 아니다 — 멈춘다) */
async function ruleMattered(line) {
  const L = JSON.parse(line), states = tl => JSON.stringify(tl.filter(e => e.ok !== false).map(e => e.state || null));
  const again = async x => JSON.parse(await R.replayMatch(JSON.stringify(x))).timeline;
  if (states(await again(L)) !== states(L.timeline)) throw new Error(`${L.id}: 규칙을 둔 채 다시 둔 판이 기록과 다르다 — 갈래 증거로 쓸 수 없다`);
  delete L.rules;
  try { return states(await again(L)) !== states(L.timeline); }
  catch (e) { return true; }
}

/* 기록한 판이 spec.branch 갈래에 닿았나 — 닿았다는 증거 글(없으면 null) */
async function reached(spec, line, G, V) {
  const L = JSON.parse(line), tl = L.timeline, ev = t => tl.filter(e => e.t === t);
  const ruleLine = spec.rules && spec.rules.text ? `판 규칙 · ${spec.rules.name}: ${spec.rules.text}` : null;
  if (ruleLine && !G.log.some(x => x.text === ruleLine)) return null;   // 863 — 규칙 글은 G.log에만(state에 없다)
  switch (spec.branch) {
    case "text": return ruleLine ? `G.log에 "${ruleLine}"(game.js 863)` : null;
    case "defAll": case "hpAll": case "coinMul": case "lifeTide": case "handSize": case "noHeal": case "freeItem":
      return (await ruleMattered(line)) ? `rules.${spec.branch}를 빼고 같은 수로 다시 두면 판이 갈라진다` : null;
    case "lifeCap": {
      const cap = V.ev("RULES.lifeCap"), tide = spec.rules && spec.rules.lifeTide;
      const c = V.__tideCaps.find(x => x.tided === cap && x.before + tide > cap);
      return c && (await ruleMattered(line))
        ? `턴 ${c.turn} ${c.who}번 생명 ${c.before} + ${tide} → ${c.tided}(상한 RULES.lifeCap ${cap} · game.js 389) — 상한에 걸린 자리 ${V.__tideCaps.length}곳 · 규칙을 빼면 판이 갈라진다` : null;
    }
    case "noSpell": {
      const r = tl.find(e => e.t === "act" && e.ok === false && e.why === NO_SPELL);
      return r && (await ruleMattered(line)) ? `actPlace(${r.a[0]}) 거절 · why "${NO_SPELL}"(game.js 119) · 규칙을 빼면 판이 갈라진다` : null;
    }
    case "surrender": {
      const q = ev("surrender")[0];
      return q && L.result.winner === 1 - q.who && /나갔습니다/.test(L.result.reason) && tl[tl.length - 1].t === "end" && tl[tl.length - 2] === q
        ? `턴 ${q.state.turn}에 ${q.who}번이 나감 → winner ${L.result.winner} · reason "${L.result.reason}"` : null;
    }
    case "spellHidden": case "eyeOpen": {
      const looks = ev("look");
      const hid = looks.find(e => e.hid.some(h => h.length));
      const eye = looks.find(e => [0, 1].some(v => e.eye[v] && e.spells[1 - v].length && e.spells[1 - v].every(u => !e.hid[v].includes(u))));
      if (!hid) return null;
      if (spec.branch === "eyeOpen" && !eye) return null;
      return `look ${looks.length}개 · 가린 마법이 있는 것 ${looks.filter(e => e.hid.some(h => h.length)).length}개` + (eye ? ` · [폭풍의 눈]으로 상대 마법 ${eye.spells[eye.eye[0] ? 1 : 0].length}장이 보인 것이 있다` : "");
    }
    case "movePast": case "moveNeg": {
      const m = tl.find(e => e.t === "act" && e.fn === "actMove" && e.ok !== false && (spec.branch === "movePast" ? e.a[1] >= 5 : e.a[1] < 0));
      return m ? `actMove(${m.a.join(", ")}) 받음(game.js 258 f[to] 칸 밖 대입)` : null;
    }
  }
  throw new Error(`${spec.id}: 모르는 branch ${spec.branch}`);
}

async function craftedMatch(spec) {
  for (const k in spec) if (!MATCH_KEYS.has(k)) throw new Error(`${spec.id}: 모르는 열쇠 ${k}`);
  for (const k in spec.rules || {}) if (!RULE_KEYS.has(k)) throw new Error(`${spec.id}: 모르는 판 규칙 ${k}`);
  const V = R.context(), hooks = craftedHooks(V);
  V.ev(TIDE_SRC);
  const q = { id: spec.id, set: "crafted", seed: spec.seed, verify: true, rules: spec.rules, p0: sideCfg(V, spec, 0), p1: sideCfg(V, spec, 1) };
  const deciders = [0, 1].map(i => (q["p" + i].isAI ? null : craftedDecider(V, spec, i)));
  const r = await R.playMatch(V, q, deciders, { hooks });
  const line = canon({ id: q.id, set: q.set, seed: q.seed, verify: q.verify, rules: q.rules, p0: q.p0, p1: q.p1, timeline: r.timeline, result: Object.assign({}, r.result, { reason: r.g.reason }) });
  return { line, proof: await reached(spec, line, r.g, V) };
}

async function main() {
  assertBaseline(["js", "index.html", "server", "tools/balance/harness.js"], "crafted.js");
  const specs = JSON.parse(fs.readFileSync(path.join(DIR, "specs.json"), "utf8"));
  const seen = new Set(), lines = [];
  for (const spec of specs) {
    if (seen.has(spec.id)) throw new Error(`${spec.id}: id가 겹친다`);
    seen.add(spec.id);
    const V = R.context();
    const q = { id: spec.id, set: "crafted", seed: spec.seed, ai: spec.ai, turn: spec.turn, sides: sidesOf(V, spec) };
    const line = R.replayFight(JSON.stringify(q));
    lines.push(line);
    console.log(spec.id + "  " + JSON.parse(line).tags.join(" "));
  }
  const out = path.join(DIR, "fights.jsonl.gz");
  fs.writeFileSync(out, zlib.gzipSync(Buffer.from(lines.join("\n") + "\n", "utf8"), { level: 9 }));
  console.log(`crafted: ${lines.length}줄 → ${path.relative(process.cwd(), out)}`);

  const mspecs = JSON.parse(fs.readFileSync(path.join(DIR, "match-specs.json"), "utf8")), mlines = [], missed = [];
  for (const spec of mspecs) {
    if (seen.has(spec.id)) throw new Error(`${spec.id}: id가 겹친다`);
    seen.add(spec.id);
    const { line, proof } = await craftedMatch(spec);
    if (!proof) { missed.push(spec.id + " (" + spec.branch + ")"); continue; }
    mlines.push(line);
    const L = JSON.parse(line);
    console.log(`${spec.id}  [${spec.branch}] 턴 ${L.result.turn} · 사건 ${L.timeline.length} — ${proof}`);
  }
  if (missed.length) throw new Error(`갈래에 닿지 않은 짠 판: ${missed.join(", ")} — spec을 고치거나 빼고 알린다`);
  const mout = path.join(DIR, "matches.jsonl.gz");
  fs.writeFileSync(mout, zlib.gzipSync(Buffer.from(mlines.join("\n") + "\n", "utf8"), { level: 9 }));
  console.log(`crafted: 판 ${mlines.length}줄 → ${path.relative(process.cwd(), mout)}`);
  R.stopMatchwork();
}

module.exports = { craftedMatch };
if (require.main === module) main().then(() => process.exit(0), e => { console.error(e && e.stack || e); process.exit(1); });
