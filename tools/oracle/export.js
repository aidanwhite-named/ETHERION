/* ETHERION 카드 데이터 내보내기 — node tools/oracle/export.js [--out <폴더>]
   기준 JS를 브라우저 차례 그대로(load.js wording 켬) 다 읽은 **마지막 결과**를 JSON으로 쓴다.
   기본 출력은 unity/Packages/com.etherion.core/Data/ — Unity 이전 뒤에는 사람이 고치는 원본이 된다.
   그래서 JSON은 2칸 들여쓰기 · 열쇠는 JS 차례 그대로(정렬하지 않는다) · 원시값만 든 배열은 한 줄(["B1-02", 2] · ["a", 1, 1]).

     manifest.json   { baseline, activeCount, totalCount, groups, functions, skipped, chainOnly }
     rules.json      RULES
     cards/<깃발>.json · cards/_misc.json(깃발 없는 카드 · 토큰)   카드 id → 카드(CARDS 차례, active = CARD_LIST 안)
     decks.json      { STARTER_DECKS, HARD_DECKS } — 덱은 [[id, n], …]
     keywords.json   { ITEM_KW, ITEM_KW_SHORT, SPELL_KW, SPELL_BRIEF, UNIQUE_ABIL, RARE_AURA, ABIL_WHEN, ON_EQUIP_KW }
     tables.json     데이터 파일(data.js ~ grades.js)이 만든 전역 중 함수가 아니고 위 파일에 들지 않은 것 가운데
                     옮길 코드(engine.js · game.js 화면 절 앞 · aihard.js · aideck.js · manifest.functions의 함수 소스)가
                     이름으로 부르는 것(선언 차례). 부르지 않는 것(덮어쓰기 사슬의 재료 SIM_UNITS · NAME_FIX …)은
                     값을 쓰지 않고 이름만 manifest.chainOnly에(정렬) — 사슬은 옮기지 않으므로 고쳐도 아무 일이 없다.

   JSON으로 옮길 수 없는 값(함수 · Map · Set · 순환 · NaN · 배열 안 undefined …)을 만나면 멈춘다(조용히 버리지 않는다).
   예외는 정해 둔 것뿐이다:
     - 정규식(어디에 있든)은 { "$regex": source, "flags": flags }로 쓴다(지금 ON_EQUIP_KW · COIN_NOTE).
     - SPLIT: 함수와 데이터가 섞인 묶음 객체 — 함수 칸은 manifest.functions에 "이름.칸"으로, 나머지는 위 규칙대로 tables 또는 chainOnly에.
     - SKIP: 데이터가 아닌 전역(값을 쓰지 않고 manifest.skipped에 까닭을 적는다).
   값이 undefined인 객체 속성은 JSON.stringify처럼 빠진다(설계 6.3 "깊은 복사는 JSON의 뜻 그대로") — 빠진 수를 화면에 적는다.

   기준 검사: 작업 폴더의 js/ · index.html이 기준 커밋(load.js BASELINE)과 다르면 돌지 않는다(git diff --quiet).
   이 내보내기와 test.js export의 "Data/가 지금 JS와 같은가" 검사는 Unity 이전 뒤 Data/를 처음 손으로 고치기 전까지만 뜻이 있다 —
   그 뒤에는 Data/가 원본이고 JS는 옛 기록이다(다시 내보내면 손으로 고친 것을 지운다). */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const { loadRules, dataGlobals, ROOT, JS, SCREEN_MARK, BASELINE, assertBaseline } = require("./load");
const read = f => fs.readFileSync(path.join(JS, f), "utf8");

const KEYWORDS = ["ITEM_KW", "ITEM_KW_SHORT", "SPELL_KW", "SPELL_BRIEF", "UNIQUE_ABIL", "RARE_AURA", "ABIL_WHEN", "ON_EQUIP_KW"];
const ELSEWHERE = ["RULES", "CARDS", "CARD_LIST", "STARTER_DECKS", "HARD_DECKS", "GROUP_IDS"].concat(KEYWORDS);   // tables 말고 다른 곳에 쓰는 것(GROUP_IDS = manifest.groups)
const SPLIT = ["WORDING"];   // js/wording.js: { changed(바꾼 글 기록), units · hp · brief · backN · nounEnd(함수) }
const SKIP = { ABIL_SLOT_CACHE: "WeakMap — js/cards.js abilSlotsOf의 메모(실행 중 상태, 데이터 아님)" };

function main() {
  assertBaseline(["js", "index.html"], "export.js");
  const args = process.argv.slice(2);
  const oi = args.indexOf("--out");
  const OUT = oi >= 0 && args[oi + 1] ? path.resolve(args[oi + 1]) : path.join(ROOT, "unity", "Packages", "com.etherion.core", "Data");

  const ctx = loadRules({ wording: true, trackGlobals: true });
  const ev = ctx.ev;
  const dropped = {};   // "파일: 열쇠" → undefined라 빠진 수
  const J = (v, where, file) => plain(v, where, file, dropped);

  /* 데이터 파일이 만든 전역을 나눈다 — 먼저 함수(SPLIT 객체의 함수 칸 포함) */
  const globals = [].concat(...dataGlobals(ctx).map(x => x.names));
  const functions = [];
  for (const n of globals) {
    const v = ev(n);
    if (typeof v === "function") functions.push(n);
    else if (SPLIT.includes(n)) {
      if (!isPlainObject(v)) throw new Error(`${n}: SPLIT인데 보통 객체가 아니다`);
      for (const k of Object.keys(v)) if (typeof v[k] === "function") functions.push(`${n}.${k}`);
    }
  }
  for (const n of ELSEWHERE.concat(SPLIT, Object.keys(SKIP))) if (!globals.includes(n)) throw new Error(`${n}: 데이터 파일이 만든 전역에 없다`);
  /* 나머지 데이터 중 옮길 코드가 이름으로 부르는 것만 tables에, 덮어쓰기 사슬에서만 쓰이는 것은 이름만 chainOnly에 */
  const used = usedBy(portedSources(ctx, functions));
  const tables = {}, skipped = {}, chainOnly = [];
  for (const n of globals) {
    const v = ev(n);
    if (typeof v === "function" || ELSEWHERE.includes(n)) continue;
    if (SKIP[n]) skipped[n] = SKIP[n];
    else if (!used(n)) chainOnly.push(n);
    else if (SPLIT.includes(n)) {
      const rest = {};
      for (const k of Object.keys(v)) if (typeof v[k] !== "function") rest[k] = v[k];
      tables[n] = J(rest, n, "tables.json");
    } else tables[n] = J(v, n, "tables.json");
  }
  chainOnly.sort();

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
    const out = Object.assign(J(c, `CARDS[${id}]`, "cards"), { active: active.has(id) });
    for (const k of ["gift", "item"]) if (c[k] && out[k]) Object.assign(out[k], ruleFields(c[k], ev("abilSlotsOf")));
    cardFiles[f][id] = out;
  }

  const files = {
    "manifest.json": { baseline: BASELINE, activeCount: CARD_LIST.length, totalCount: Object.keys(CARDS).length, groups, functions, skipped, chainOnly },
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
  console.log(`  카드 ${Object.keys(CARDS).length}장(active ${CARD_LIST.length}) · 함수 ${functions.length} · tables ${Object.keys(tables).length} · chainOnly ${chainOnly.length} · skipped ${Object.keys(skipped).join(", ") || "없음"}`);
  const d = Object.entries(dropped);
  if (d.length) console.log(`  undefined라 빠진 속성: ${d.map(([k, n]) => `${k} ×${n}`).join(" · ")}`);
}

/* 설계 6.2 — 규칙이 한국어 글을 읽지 않도록, 글을 읽던 세 자리가 고르던 값을 gift · item 객체마다 미리 계산해 붙인다(열쇠는 맨 끝에).
   글(itemAbilities의 raw · evName)은 화면용으로 그대로 남는다. 값은 기준 JS의 식을 그대로 돌려 얻으므로 같음이 구성으로 지켜진다.
     slotKeys  능력 칸 열쇠를 카드에 보이는 차례로(cards.js abilSlotsOf(src).map(s => s.k) — raw 글 위치로 정렬하고 ON_EQUIP_KW(장착할 때 한 번) 칸은 뺀 것). 모든 gift · item에 있다(빈 배열 가능).
   evKind · evN  evName이 있는 것만. evKind "amp"(engine.js:42 /^증폭/) | "life"(game.js:189 /^생명 \+/), evN = parseInt(evName.replace(/\D/g, "")) || 0(숫자를 모두 이어 붙임).
                 둘 다 아니면 두 열쇠 모두 없다(그 evName은 규칙이 읽지 않는다). */
function ruleFields(src, abilSlotsOf) {
  const out = { slotKeys: abilSlotsOf(src).map(s => s.k) };
  const n = src.evName;
  if (n) {
    const kind = /^증폭/.test(n) ? "amp" : /^생명 \+/.test(n) ? "life" : null;
    if (kind) { out.evKind = kind; out.evN = parseInt(n.replace(/\D/g, "")) || 0; }
  }
  return out;
}

/* 옮길 코드의 글(주석을 뺀 것): engine.js · game.js(화면 절 앞까지) · aihard.js · aideck.js · manifest.functions 함수마다의 소스.
   주석을 잘못 지우면(코드를 지우면) 더 적게 세게 되므로, 지운 글이 그대로 컴파일되는지 보고 아니면 멈춘다. */
function portedSources(ctx, functions) {
  const g = read("game.js");
  const files = [["engine.js", read("engine.js")], ["game.js", g.slice(0, g.indexOf(SCREEN_MARK))], ["aihard.js", read("aihard.js")], ["aideck.js", read("aideck.js")]];
  const fns = functions.map(n => [n, "(" + String(ctx.ev(n)) + ")"]);
  return files.concat(fns).map(([name, src]) => {
    const s = stripComments(src);
    try { new vm.Script(s); } catch (e) { throw new Error(`${name}: 주석을 뺀 글이 컴파일되지 않는다(stripComments 잘못) — ${e.message}`); }
    return s;
  });
}
/* 이름이 그 글 어딘가에 낱말로 나오는가(문자열 안도 셈 — 더 넣는 쪽으로 틀린다) */
function usedBy(srcs) {
  const all = srcs.join("\n");
  return n => new RegExp(`(?<![\\w$])${n.replace(/[$]/g, "\\$")}(?![\\w$])`).test(all);
}
/* JS 글에서 주석만 지운다. 문자열 · 템플릿(${} 안의 코드 포함) · 정규식 안은 그대로 둔다. 지운 주석의 줄 바꿈은 남긴다.
   정규식인지 나눗셈인지는 앞의 의미 있는 글자로 가린다(흔한 방법 — 틀리면 위의 컴파일 검사가 잡는다). */
function stripComments(src) {
  const n = src.length;
  let i = 0, out = "";
  const KW = /(?:^|[^\w$.])(?:return|typeof|case|do|else|in|of|new|delete|void|throw|instanceof|yield|await)$/;
  const regexHere = () => {
    const t = out.replace(/\s+$/, "");
    return !t || "(,=:[!&|?{};+-*%<>~^".includes(t[t.length - 1]) || KW.test(t.slice(-12));
  };
  const comment = () => {
    if (src[i + 1] === "/") { const j = src.indexOf("\n", i); out += " "; i = j < 0 ? n : j; return; }
    const j = src.indexOf("*/", i + 2);
    if (j < 0) throw new Error("닫히지 않은 /* 주석");
    out += src.slice(i, j + 2).replace(/[^\n]/g, "") || " ";
    i = j + 2;
  };
  const quoted = q => {
    let j = i + 1;
    while (j < n && src[j] !== q && src[j] !== "\n") j += src[j] === "\\" ? 2 : 1;
    out += src.slice(i, j + 1); i = j + 1;
  };
  const regex = () => {
    let j = i + 1, cls = false;
    for (; j < n && src[j] !== "\n"; j++) {
      const c = src[j];
      if (c === "\\") { j++; continue; }
      if (cls) { if (c === "]") cls = false; } else if (c === "[") cls = true; else if (c === "/") break;
    }
    j++;
    while (j < n && /[a-z]/i.test(src[j])) j++;
    out += src.slice(i, j); i = j;
  };
  const template = () => {
    out += "`"; i++;
    while (i < n && src[i] !== "`") {
      if (src[i] === "\\") { out += src.slice(i, i + 2); i += 2; }
      else if (src[i] === "$" && src[i + 1] === "{") { out += "${"; i += 2; code(true); out += "}"; i++; }
      else out += src[i++];
    }
    out += "`"; i++;
  };
  function code(inExpr) {
    let depth = 0;
    while (i < n) {
      const c = src[i];
      if (c === "/" && (src[i + 1] === "/" || src[i + 1] === "*")) comment();
      else if (c === "'" || c === '"') quoted(c);
      else if (c === "`") template();
      else if (c === "/" && regexHere()) regex();
      else {
        if (inExpr && c === "{") depth++;
        else if (inExpr && c === "}") { if (!depth) return; depth--; }
        out += c; i++;
      }
    }
  }
  code(false);
  return out;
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

if (require.main === module) main();
module.exports = { portedSources, usedBy, stripComments, ELSEWHERE };   // test.js가 같은 셈으로 tables · chainOnly를 검사한다
