/* ETHERION 카드 데이터 내보내기 — node tools/oracle/export.js [--out <폴더>]
   기준 JS를 브라우저 차례 그대로(load.js wording 켬) 다 읽은 **마지막 결과**를 JSON으로 쓴다.
   기본 출력은 unity/Packages/com.etherion.core/Data/ — Unity 이전 뒤에는 사람이 고치는 원본이 된다.
   그래서 JSON은 2칸 들여쓰기 · 열쇠는 JS 차례 그대로(정렬하지 않는다) · 원시값만 든 배열은 한 줄(["B1-02", 2] · ["a", 1, 1]).

     manifest.json   { baseline, activeCount, totalCount, groups, functions, skipped }
     rules.json      RULES
     cards/<깃발>.json · cards/_misc.json(깃발 없는 카드 · 토큰)   카드 id → 카드(CARDS 차례, active = CARD_LIST 안)
     decks.json      { STARTER_DECKS, HARD_DECKS } — 덱은 [[id, n], …]
     keywords.json   { ITEM_KW, ITEM_KW_SHORT, SPELL_KW, SPELL_BRIEF, UNIQUE_ABIL, RARE_AURA, ABIL_WHEN, ON_EQUIP_KW }
     tables.json     데이터 파일(data.js ~ grades.js)이 만든 전역 중 함수가 아니고 위 파일에 들지 않은 것 전부(선언 차례)

   JSON으로 옮길 수 없는 값(함수 · Map · Set · 순환 · NaN · 배열 안 undefined …)을 만나면 멈춘다(조용히 버리지 않는다).
   예외는 이름으로 정해 둔 것뿐이다:
     - 정규식은 { "$regex": source, "flags": flags }로 쓴다(ON_EQUIP_KW · COIN_NOTE).
     - SPLIT: 함수와 데이터가 섞인 묶음 객체 — 함수 칸은 manifest.functions에 "이름.칸"으로, 나머지는 tables에.
     - SKIP: 데이터가 아닌 전역(값을 쓰지 않고 manifest.skipped에 까닭을 적는다).
   값이 undefined인 객체 속성은 JSON.stringify처럼 빠진다(설계 6.3 "깊은 복사는 JSON의 뜻 그대로") — 빠진 수를 화면에 적는다. */
"use strict";
const fs = require("fs");
const path = require("path");
const { loadRules, dataGlobals, ROOT } = require("./load");

const BASELINE = "b7deed93";
const KEYWORDS = ["ITEM_KW", "ITEM_KW_SHORT", "SPELL_KW", "SPELL_BRIEF", "UNIQUE_ABIL", "RARE_AURA", "ABIL_WHEN", "ON_EQUIP_KW"];
const ELSEWHERE = ["RULES", "CARDS", "CARD_LIST", "STARTER_DECKS", "HARD_DECKS"].concat(KEYWORDS);   // tables 말고 다른 파일에 쓰는 것
const SPLIT = ["WORDING"];   // js/wording.js: { changed(바꾼 글 기록), units · hp · brief · backN · nounEnd(함수) }
const SKIP = { ABIL_SLOT_CACHE: "WeakMap — js/cards.js abilSlotsOf의 메모(실행 중 상태, 데이터 아님)" };

function main() {
  const args = process.argv.slice(2);
  const oi = args.indexOf("--out");
  const OUT = oi >= 0 && args[oi + 1] ? path.resolve(args[oi + 1]) : path.join(ROOT, "unity", "Packages", "com.etherion.core", "Data");

  const ctx = loadRules({ wording: true, trackGlobals: true });
  const ev = ctx.ev;
  const dropped = {};   // "파일: 열쇠" → undefined라 빠진 수
  const J = (v, where, file) => plain(v, where, file, dropped);

  /* 데이터 파일이 만든 전역을 나눈다 */
  const functions = [], tables = {}, skipped = {}, found = new Set();
  for (const { names } of dataGlobals(ctx)) for (const n of names) {
    found.add(n);
    const v = ev(n);
    if (typeof v === "function") functions.push(n);
    else if (ELSEWHERE.includes(n)) continue;
    else if (SKIP[n]) skipped[n] = SKIP[n];
    else if (SPLIT.includes(n)) {
      if (!isPlainObject(v)) throw new Error(`${n}: SPLIT인데 보통 객체가 아니다`);
      const rest = {};
      for (const k of Object.keys(v)) { if (typeof v[k] === "function") functions.push(`${n}.${k}`); else rest[k] = v[k]; }
      tables[n] = J(rest, n, "tables.json");
    } else tables[n] = J(v, n, "tables.json");
  }
  for (const n of ELSEWHERE.concat(SPLIT, Object.keys(SKIP))) if (!found.has(n)) throw new Error(`${n}: 데이터 파일이 만든 전역에 없다`);

  /* 카드 */
  const CARDS = ev("CARDS"), CARD_LIST = ev("CARD_LIST"), groups = J(ev("GROUP_IDS"), "GROUP_IDS");
  const active = new Set();
  for (const c of CARD_LIST) {
    if (CARDS[c.id] !== c) throw new Error(`CARD_LIST의 ${c.id}가 CARDS[${c.id}]와 같은 객체가 아니다`);
    active.add(c.id);
  }
  const cardFiles = {};
  for (const g of groups) cardFiles[g] = {};
  cardFiles._misc = {};
  for (const id of Object.keys(CARDS)) {
    const c = CARDS[id];
    if ("active" in c) throw new Error(`${id}: 카드에 이미 active가 있다`);
    const f = !c.tok && groups.includes(c.group) ? c.group : "_misc";
    cardFiles[f][id] = Object.assign(J(c, `CARDS[${id}]`, "cards"), { active: active.has(id) });
  }

  const files = {
    "manifest.json": { baseline: BASELINE, activeCount: CARD_LIST.length, totalCount: Object.keys(CARDS).length, groups, functions, skipped },
    "rules.json": J(ev("RULES"), "RULES", "rules.json"),
    "decks.json": J({ STARTER_DECKS: deckPairs(ev("STARTER_DECKS")), HARD_DECKS: deckPairs(ev("HARD_DECKS")) }, "decks", "decks.json"),
    "keywords.json": J(Object.fromEntries(KEYWORDS.map(k => [k, ev(k)])), "keywords", "keywords.json"),
    "tables.json": tables
  };
  for (const f in cardFiles) files[`cards/${f}.json`] = cardFiles[f];

  /* 쓰기 — cards/에 이번에 쓰지 않는 .json이 남아 있으면 지운다(없어진 깃발) */
  fs.mkdirSync(path.join(OUT, "cards"), { recursive: true });
  for (const f of fs.readdirSync(path.join(OUT, "cards")))
    if (f.endsWith(".json") && !files[`cards/${f}`]) fs.unlinkSync(path.join(OUT, "cards", f));
  for (const rel in files) {
    const s = format(files[rel]) + "\n";
    if (JSON.stringify(JSON.parse(s)) !== JSON.stringify(files[rel])) throw new Error(`${rel}: 쓴 글을 다시 읽으니 값이 다르다`);
    fs.writeFileSync(path.join(OUT, rel), s);
  }

  console.log(`export: ${Object.keys(files).length}개 파일 → ${path.relative(process.cwd(), OUT) || "."}`);
  console.log(`  카드 ${Object.keys(CARDS).length}장(active ${CARD_LIST.length}) · 함수 ${functions.length} · tables ${Object.keys(tables).length} · skipped ${Object.keys(skipped).join(", ") || "없음"}`);
  const d = Object.entries(dropped);
  if (d.length) console.log(`  undefined라 빠진 속성: ${d.map(([k, n]) => `${k} ×${n}`).join(" · ")}`);
}

/* JSON.stringify(v, null, 2)와 같되 원시값만 든 배열은 한 줄로 — 사람이 고치기 쉽게(값은 plain()을 거친 것) */
function format(v, ind = "") {
  const i2 = ind + "  ";
  if (Array.isArray(v)) {
    if (!v.length) return "[]";
    if (v.every(x => x === null || typeof x !== "object")) return "[" + v.map(x => JSON.stringify(x)).join(", ") + "]";
    return "[\n" + v.map(x => i2 + format(x, i2)).join(",\n") + "\n" + ind + "]";
  }
  if (v !== null && typeof v === "object") {
    const ks = Object.keys(v);
    if (!ks.length) return "{}";
    return "{\n" + ks.map(k => i2 + JSON.stringify(k) + ": " + format(v[k], i2)).join(",\n") + "\n" + ind + "}";
  }
  return JSON.stringify(v);
}

/* 덱 { id: n } → [[id, n], …] (JS 열쇠 차례) */
function deckPairs(decks) {
  const out = {};
  for (const g of Object.keys(decks)) out[g] = Object.keys(decks[g]).map(id => {
    const n = decks[g][id];
    if (!Number.isInteger(n)) throw new Error(`덱 ${g}의 ${id}: 장수 ${n}`);
    return [id, n];
  });
  return out;
}

/* vm 안의 값은 다른 realm이라 instanceof 대신 내부 태그 · 프로토타입 사슬로 본다 */
const tag = v => Object.prototype.toString.call(v);
function isPlainObject(v) {
  if (tag(v) !== "[object Object]") return false;
  const p = Object.getPrototypeOf(v);
  return p === null || Object.getPrototypeOf(p) === null;
}

/* JSON으로 그대로 옮길 수 있는 값으로 바꾼다(열쇠 차례 유지). 옮길 수 없으면 던진다. */
function plain(v, where, file, dropped, stack = []) {
  const bad = why => { throw new Error(`${where}: JSON으로 옮길 수 없다 — ${why}`); };
  if (v === null) return null;
  switch (typeof v) {
    case "string": case "boolean": return v;
    case "number": if (!Number.isFinite(v)) bad(String(v)); return v;
    case "undefined": bad("undefined"); break;
    case "function": bad("함수"); break;
    case "object": break;
    default: bad(typeof v);
  }
  if (stack.includes(v)) bad("순환 참조");
  if (tag(v) === "[object RegExp]") return { $regex: v.source, flags: v.flags };
  if (Object.getOwnPropertySymbols(v).length) bad("심볼 열쇠");
  stack.push(v);
  let out;
  if (Array.isArray(v)) {
    if (Object.keys(v).length !== v.length) bad("빈 칸이 있거나 숫자 아닌 열쇠가 붙은 배열");
    out = v.map((x, i) => plain(x, `${where}[${i}]`, file, dropped, stack));
  } else {
    if (!isPlainObject(v)) bad(tag(v) + " (보통 객체가 아님)");
    out = {};
    for (const k of Object.keys(v)) {
      if (v[k] === undefined) { const d = `${file}: ${k}`; dropped[d] = (dropped[d] || 0) + 1; continue; }
      out[k] = plain(v[k], `${where}.${k}`, file, dropped, stack);
    }
  }
  stack.pop();
  return out;
}

main();
