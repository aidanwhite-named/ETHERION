/* ETHERION 정답 묶음의 상태 열쇠 목록 — C# 상태 클래스(Task 6)가 빠뜨린 필드가 없는지 보는 표.
   node tools/oracle/fields.js [--smoke] [--dir <폴더>]   (기본 tools/oracle/golden/, --smoke는 golden/smoke/)
   matches의 state(start · mull · act · order · ai · combat · end) · combat steps, fights의 sides · steps · after를 훑어
   종류마다 나온 열쇠와 값 종류를 <폴더>/fields.json에 쓴다(canon 한 줄).
     종류: state · player(판의 플레이어) · combatPlayer(전투 복제 — fights의 sides · after) · inst(카드 인스턴스 — 핸드 · 전장)
           item(inst.item) · t(inst.t · snap.units의 값) · keep(t.keep) · step · fx · snap · snapPlayer
           그 밖의 안쪽 객체는 "<종류>.<열쇠>"(배열 안의 객체는 "<종류>.<열쇠>[]")
     값 종류: null · bool · int · num(정수 아닌 수) · str · arr · obj. 배열은 원소 종류를 elems에.
     열쇠가 모두 숫자인 객체(uid로 찾는 표 — snap.units · snap.toks …)는 열쇠 대신 "#" 하나로 적는다.
   열쇠마다 { types: [...], elems?: [...], n: 나온 수 }.
   파일은 한 줄씩 스트림으로 읽는다(큰 묶음의 matches는 풀면 수 GB). matches · fights 중 하나라도 없으면 멈춘다. */
"use strict";
const fs = require("fs");
const path = require("path");
const zlib = require("zlib");
const readline = require("readline");
const { canon } = require("./canon");

const kindOf = v => (v === null ? "null" : Array.isArray(v) ? "arr" : typeof v === "object" ? "obj" : typeof v === "boolean" ? "bool"
  : typeof v === "number" ? (Number.isInteger(v) ? "int" : "num") : typeof v === "string" ? "str" : typeof v);
const isObj = v => v && typeof v === "object" && !Array.isArray(v);
const isMap = o => { const ks = Object.keys(o); return ks.length > 0 && ks.every(k => /^-?\d+$/.test(k)); };

function collector() {
  const out = {};
  const note = (cat, key, v) => {
    const c = out[cat] = out[cat] || {}, e = c[key] = c[key] || { types: new Set(), elems: new Set(), n: 0 };
    e.types.add(kindOf(v)); e.n++;
    if (Array.isArray(v)) for (const x of v) e.elems.add(kindOf(x));
  };
  /* 객체 하나: 열쇠마다 값 종류를 적고, 안쪽 객체는 special[열쇠]가 있으면 그것으로, 없으면 "<cat>.<열쇠>"로 */
  const obj = (cat, o, special = {}) => {
    if (!isObj(o)) return;
    if (isMap(o)) { for (const k in o) { note(cat, "#", o[k]); inner(cat, "#", o[k], special); } return; }
    for (const k in o) { note(cat, k, o[k]); inner(cat, k, o[k], special); }
  };
  const inner = (cat, k, v, special) => {
    if (special[k]) { special[k](v); return; }
    if (isObj(v)) obj(`${cat}.${k}`, v);
    else if (Array.isArray(v)) for (const x of v) if (isObj(x)) obj(`${cat}.${k}[]`, x);
  };
  const t = v => obj("t", v, { keep: x => obj("keep", x) });
  const inst = v => obj("inst", v, { t, item: x => obj("item", x) });
  const insts = a => { if (Array.isArray(a)) for (const x of a) if (isObj(x)) inst(x); };
  const player = v => obj("player", v, { hand: insts, field: insts });
  const combatPlayer = v => obj("combatPlayer", v, { field: insts });
  const units = m => { if (isObj(m)) for (const k in m) t(m[k]); };
  const snap = v => obj("snap", v, { players: a => { for (const p of a || []) obj("snapPlayer", p); }, units });
  const step = s => obj("step", s, { fx: x => obj("fx", x), snap });
  const state = s => obj("state", s, { players: a => { for (const p of a || []) player(p); } });
  return { out, state, step, combatPlayer };
}

/* 정답 파일을 한 줄씩(풀면 수 GB인 큰 묶음도 — 파일 하나를 글 하나로 읽으면 Node 글 길이 상한 ~512MB에 걸린다). 파일이 없으면 던진다 */
async function eachLine(file, fn) {
  if (!fs.existsSync(file)) throw new Error(`fields.js: ${file}이 없다 — record.js를 먼저 돌린다(matches · fights 둘 다 있어야 한다)`);
  let src = fs.createReadStream(file);
  if (file.endsWith(".gz")) { const gz = zlib.createGunzip(); src.on("error", e => gz.destroy(e)); src = src.pipe(gz); }
  const rl = readline.createInterface({ input: src, crlfDelay: Infinity });
  let n = 0;
  for await (const l of rl) if (l) { fn(JSON.parse(l)); n++; }
  return n;
}

async function fields(dir) {
  const C = collector();
  await eachLine(path.join(dir, "matches.jsonl.gz"), m => { for (const e of m.timeline) {
    if (e.state) C.state(e.state);
    for (const s of e.steps || []) C.step(s);
  } });
  await eachLine(path.join(dir, "fights.jsonl.gz"), f => {
    for (const p of f.sides.concat(f.after)) C.combatPlayer(p);
    for (const s of f.steps) C.step(s);
  });
  const res = {};
  for (const cat of Object.keys(C.out).sort()) {
    res[cat] = {};
    for (const k of Object.keys(C.out[cat]).sort()) {
      const e = C.out[cat][k], r = { types: [...e.types].sort(), n: e.n };
      if (e.elems.size) r.elems = [...e.elems].sort();
      res[cat][k] = r;
    }
  }
  return res;
}

if (require.main === module) {
  const argv = process.argv.slice(2);
  let dir = path.join(__dirname, "golden");
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === "--smoke") dir = path.join(__dirname, "golden", "smoke");
    else if (argv[i] === "--dir") dir = path.resolve(argv[++i]);
    else { console.error("쓰는 법: node tools/oracle/fields.js [--smoke] [--dir <폴더>]"); process.exit(1); }
  }
  fields(dir).then(r => {
    fs.writeFileSync(path.join(dir, "fields.json"), canon(r) + "\n");
    console.log(`fields.json: 종류 ${Object.keys(r).length}개 · 열쇠 ${Object.values(r).reduce((s, o) => s + Object.keys(o).length, 0)}개 → ${path.join(dir, "fields.json")}`);
  }, e => { console.error(e && e.message || e); process.exit(1); });
}
module.exports = { fields };
