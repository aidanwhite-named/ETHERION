/* ETHERION 기록기(oracle) 시험 — node tools/oracle/test.js <이름>
   이름마다 검사 묶음 하나. 모두 맞으면 "<이름>: all ok", 틀리면 틀린 것을 적고 끝 코드 1.
     export   카드 데이터 내보내기(export.js)와 로더(load.js)
   새 묶음은 SUITES에 더한다. */
"use strict";
const fs = require("fs");
const os = require("os");
const path = require("path");
const vm = require("vm");
const { execFileSync } = require("child_process");

const ROOT = path.resolve(__dirname, "..", "..");
const JS = path.join(ROOT, "js");
const DATA = path.join(ROOT, "unity", "Packages", "com.etherion.core", "Data");

/* ---------- 검사 도구 ---------- */
let fails = [];
function check(ok, msg) { if (!ok) fails.push(msg); return !!ok; }
function same(actual, expected, msg) {
  const a = JSON.stringify(actual), e = JSON.stringify(expected);
  return check(a === e, `${msg}: ${a} (기대 ${e})`);
}
/* 한 검사가 던져도 나머지는 돈다 */
async function step(name, fn) {
  try { await fn(); } catch (e) { fails.push(`${name}: ${e && e.message || e}`); }
}
/* 환경 변수 하나를 잠시 바꿔 fn을 돈다(undefined = 지움) */
function withEnv(key, value, fn) {
  const old = process.env[key];
  if (value === undefined) delete process.env[key]; else process.env[key] = value;
  try { return fn(); } finally { if (old === undefined) delete process.env[key]; else process.env[key] = old; }
}
const readJson = (dir, rel) => JSON.parse(fs.readFileSync(path.join(dir, rel), "utf8"));
/* dir 아래 모든 파일(하위 폴더 포함)의 상대 경로, 정렬 */
function listFiles(dir) {
  const out = [];
  (function walk(d, pre) {
    for (const n of fs.readdirSync(d).sort()) {
      const p = path.join(d, n), r = pre ? pre + "/" + n : n;
      if (fs.statSync(p).isDirectory()) walk(p, r); else out.push(r);
    }
  })(dir, "");
  return out;
}
/* fn이 도는 동안 vm.runInContext로 돌린 파일 이름(익명 조각은 뺌) */
function filesRunBy(fn) {
  const orig = vm.runInContext, seen = [];
  vm.runInContext = function (code, ctx, opts) {
    const f = typeof opts === "string" ? opts : opts && opts.filename;
    if (f) seen.push(f);
    return orig.apply(this, arguments);
  };
  try { return { ret: fn(), files: seen }; } finally { vm.runInContext = orig; }
}

/* ---------- export ---------- */
const GROUP_IDS = ["B1", "B2", "B3", "G1", "G2", "G3", "A1", "A2", "A3"];
const RULES = { deckSize: 50, maxCopies: 4, startLife: 50, lifeCap: 50, handSize: 6, slots: 5, essence: 0, maxCrystals: 13, crystalsPerTurn: 1, coinP: 0.5 };
const KEYWORDS = ["ITEM_KW", "ITEM_KW_SHORT", "SPELL_KW", "SPELL_BRIEF", "UNIQUE_ABIL", "RARE_AURA", "ABIL_WHEN", "ON_EQUIP_KW"];
/* JSON 글 안에 남은 JS 흔적: 함수 소스 · undefined · NaN · 객체를 글로 바꾼 것 */
const TRACES = [/\bundefined\b/, /\bNaN\b/, /\bInfinity\b/, /\[object \w+\]/, /\bfunction\s*[\w$]*\s*\(/, /=>/, /\[native code\]/];

async function testExport() {
  let manifest, cards = {};
  await step("manifest.json", () => {
    manifest = readJson(DATA, "manifest.json");
    same(manifest.baseline, "b7deed93", "manifest.baseline");
    same(manifest.activeCount, 689, "manifest.activeCount");
    same(manifest.totalCount, 924, "manifest.totalCount");
    same(manifest.groups, GROUP_IDS, "manifest.groups");
    same(Object.keys(manifest), ["baseline", "activeCount", "totalCount", "groups", "functions", "skipped", "chainOnly"], "manifest 열쇠");
    check(Array.isArray(manifest.functions), "manifest.functions가 배열이 아님");
    for (const f of ["itemAbilities", "unitAbilSlots", "pinModesOf", "gradeOf", "deckScore"])
      check(manifest.functions.includes(f), `manifest.functions에 ${f} 없음`);
  });

  await step("cards/*.json", () => {
    const files = fs.readdirSync(path.join(DATA, "cards")).filter(f => f.endsWith(".json")).sort();
    same(files, GROUP_IDS.map(g => g + ".json").concat("_misc.json").sort(), "cards/ 파일");
    let total = 0, active = 0;
    for (const f of files) {
      const o = readJson(DATA, "cards/" + f);
      for (const id in o) {
        const c = o[id];
        check(!cards[id], `카드 ${id}가 두 파일에 있음`);
        cards[id] = c; total++;
        if (c.active === true) active++; else check(c.active === false, `${f} ${id}: active가 true/false가 아님`);
        check(c.id === id, `${f} ${id}: 열쇠와 id가 다름`);
        const g = f.slice(0, -5);
        if (g === "_misc") check(c.tok === true || !GROUP_IDS.includes(c.group), `_misc.json ${id}: 깃발 있는 토큰 아닌 카드`);
        else check(c.group === g && !c.tok, `${f} ${id}: 깃발 ${c.group} · tok ${c.tok}`);
      }
    }
    same(total, 924, "cards/ 카드 수");
    same(active, 689, "cards/ active 카드 수");
    const c = readJson(DATA, "cards/B1.json")["B1-03"] || {};
    same(c.a, 4, "B1-03 a"); same(c.d, 0, "B1-03 d"); same(c.h, 1, "B1-03 h"); same(c.lv, 1, "B1-03 lv");
    same(c.gift, { ignite: 1 }, "B1-03 gift");
    same(c.co, [["a", 1, 1], ["h", 1, 1]], "B1-03 co");
    same(c.active, true, "B1-03 active");
  });

  await step("rules.json", () => same(readJson(DATA, "rules.json"), RULES, "rules.json"));

  await step("decks.json", () => {
    const d = readJson(DATA, "decks.json");
    same(Object.keys(d), ["STARTER_DECKS", "HARD_DECKS"], "decks.json 열쇠");
    same(d.STARTER_DECKS.B1.slice(0, 3), [["B1-02", 2], ["B1-05", 3], ["B1-08", 1]], "STARTER_DECKS.B1 앞 세 쌍");
    for (const k of ["STARTER_DECKS", "HARD_DECKS"]) {
      same(Object.keys(d[k]), GROUP_IDS, k + " 깃발");
      for (const g in d[k]) for (const p of d[k][g])
        check(Array.isArray(p) && p.length === 2 && typeof p[0] === "string" && Number.isInteger(p[1]) && cards[p[0]], `${k}.${g}: 이상한 쌍 ${JSON.stringify(p)}`);
    }
  });

  await step("keywords.json", () => same(Object.keys(readJson(DATA, "keywords.json")), KEYWORDS, "keywords.json 열쇠"));

  await step("tables.json · chainOnly", () => {
    const t = readJson(DATA, "tables.json"), keys = Object.keys(t);
    for (const k of ["GROUPS", "FACTIONS", "ABYSS", "ELF_BOW_UNITS", "RETIRED_CARDS"]) check(k in t, `tables.json에 ${k} 없음`);
    const chain = manifest.chainOnly;
    check(Array.isArray(chain) && chain.every(x => typeof x === "string"), "manifest.chainOnly가 이름 배열이 아님");
    same(chain, chain.slice().sort(), "manifest.chainOnly 정렬");
    for (const k of ["SIM_UNITS", "SIM_SPELLS", "SIM_ITEMS", "SIM_TOKENS"]) {
      check(!(k in t), `tables.json에 덮어쓰기 사슬 재료 ${k}`);
      check(chain.includes(k), `manifest.chainOnly에 ${k} 없음`);
    }
    /* 데이터 파일이 만든 전역은 모두 한 곳에만: 함수 · 다른 파일 · skipped · tables · chainOnly */
    const { loadRules, dataGlobals } = require("./load");
    const ctx = loadRules({ trackGlobals: true });
    const globals = [].concat(...dataGlobals(ctx).map(x => x.names));
    const elsewhere = KEYWORDS.concat("RULES", "CARDS", "CARD_LIST", "STARTER_DECKS", "HARD_DECKS", "GROUP_IDS");   // GROUP_IDS = manifest.groups
    check(!chain.includes("GROUP_IDS"), "GROUP_IDS는 manifest.groups에 값이 쓰인다 — chainOnly에 있으면 안 됨");
    same(require("./export").ELSEWHERE.slice().sort(), elsewhere.slice().sort(), "export.js ELSEWHERE");
    const fnTop = manifest.functions.filter(f => !f.includes("."));
    const places = n => [fnTop.includes(n), elsewhere.includes(n), n in manifest.skipped, n in t, chain.includes(n)].filter(Boolean).length;
    for (const n of globals) {
      const k = places(n), split = manifest.functions.some(f => f.startsWith(n + "."));
      check(k === 1, `전역 ${n}이(가) ${k}곳에 있음(함수 · 다른 파일 · skipped · tables · chainOnly 중 하나여야 함)`);
      if (split) check(typeof ctx.ev(n) === "object", `${n}: 함수 칸이 있는데 객체가 아님`);
    }
    for (const n of keys.concat(chain, fnTop, Object.keys(manifest.skipped))) check(globals.includes(n), `${n}: 데이터 파일이 만든 전역이 아님`);
    /* tables는 옮길 코드가 부르는 것만, chainOnly는 부르지 않는 것만(같은 셈 — 주석 뺀 글에서 낱말) */
    const { portedSources, usedBy } = require("./export");
    const used = usedBy(portedSources(ctx, manifest.functions));
    for (const k of keys) check(used(k), `tables.json ${k}: 옮길 코드가 부르지 않음`);
    for (const k of chain) check(!used(k), `chainOnly ${k}: 옮길 코드가 부름 — tables에 있어야 함`);
  });

  await step("stripComments", () => {
    const { stripComments } = require("./export");
    const cases = [
      ["a(); // X\nb();", "a();  \nb();"],
      ["a(/* X */1)", "a( 1)"],
      ["/* X\nY */a", "\na"],
      ["s = 'http://X'; t = \"/* X */\";", "s = 'http://X'; t = \"/* X */\";"],
      ["r = /['\"\\/]X/g; y = 2 // X", "r = /['\"\\/]X/g; y = 2  "],
      ["f(x) / 2 / X", "f(x) / 2 / X"],
      ["t = `a ${ {k: '}'}.k /* c */ } // X ${`n${X}`}`; // c", "t = `a ${ {k: '}'}.k   } // X ${`n${X}`}`;  "],
      ["return /X\\//.test(s)", "return /X\\//.test(s)"]
    ];
    for (const [src, want] of cases) same(stripComments(src), want, `stripComments(${JSON.stringify(src)})`);
  });

  await step("JS 흔적", () => {
    for (const f of listFiles(DATA).filter(f => f.endsWith(".json"))) {
      const s = fs.readFileSync(path.join(DATA, f), "utf8");
      JSON.parse(s);
      for (const re of TRACES) { const m = s.match(re); check(!m, `${f}: JS 흔적 ${re} — …${m && s.slice(Math.max(0, m.index - 60), m.index + 40)}…`); }
    }
  });

  await step("두 번 내보내기", () => {
    const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "oracle-export-"));
    try {
      const a = path.join(tmp, "a"), b = path.join(tmp, "b");
      for (const out of [a, b]) execFileSync(process.execPath, [path.join(__dirname, "export.js"), "--out", out], { stdio: "pipe" });
      const fa = listFiles(a), fb = listFiles(b);
      same(fb, fa, "두 번 내보낸 파일 목록");
      for (const f of fa) check(fs.readFileSync(path.join(a, f)).equals(fs.readFileSync(path.join(b, f))), `두 번 내보낸 ${f}의 바이트가 다름`);
      /* 커밋한 Data/가 지금 JS와 같은지(git이 줄 끝을 CRLF로 바꿨을 수 있어 그것만 맞춘다) */
      same(listFiles(DATA).filter(f => f.endsWith(".json")), fa, "Data/ 파일 목록(내보내기와 견줌)");
      for (const f of fa) {
        const p = path.join(DATA, f);
        check(fs.existsSync(p) && fs.readFileSync(p, "utf8").replace(/\r\n/g, "\n") === fs.readFileSync(path.join(a, f), "utf8"), `Data/${f}가 지금 내보낸 것과 다름 — node tools/oracle/export.js (이 검사와 내보내기는 Unity 이전 뒤 Data/를 처음 손으로 고치기 전까지만 뜻이 있다. 그 뒤에는 Data/가 원본이니 이 검사를 끈다)`);
      }
    } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
  });

  await step("기준 커밋 검사", () => {
    const { assertBaseline, BASELINE } = require("./load");
    same(manifest && manifest.baseline, BASELINE, "manifest.baseline = load.js BASELINE");
    assertBaseline(["js", "index.html"], "test");   // 지금 작업 폴더는 기준 JS 그대로여야 한다
    let threw = null;
    try { assertBaseline(["tools/oracle/load.js"], "test"); } catch (e) { threw = e.message; }   // 기준 커밋 뒤에 생긴 파일 → 다름
    check(threw && threw.includes(BASELINE), `기준과 다른 경로에서 assertBaseline이 던지지 않음: ${threw}`);
  });

  await step("loadRules 파일 순서", () => {
    const { loadRules, scriptList } = require("./load");
    const html = fs.readFileSync(path.join(ROOT, "index.html"), "utf8");
    const all = [...html.matchAll(/<script[^>]*\ssrc="js\/([^"?]+)(?:\?[^"]*)?"/g)].map(m => m[1]);
    const browser = all.slice(all.indexOf("data.js"), all.indexOf("grades.js") + 1);
    same(scriptList({ wording: true }), browser.concat("engine.js", "game.js", "aihard.js", "aideck.js"), "scriptList wording 켬");
    /* 서버가 쓰는 그대로(STATGUIDE_OFF 없음 = statguide.js 읽음) harness.js가 실제로 돌리는 파일 */
    const h = withEnv("STATGUIDE_OFF", undefined, () => filesRunBy(() => require(path.join(ROOT, "tools", "balance", "harness.js")).load(JS)));
    same(scriptList({ wording: false }), h.files, "scriptList wording 끔 = tools/balance/harness.js");
    for (const wording of [true, false]) {
      const r = withEnv("STATGUIDE_OFF", "1", () => filesRunBy(() => loadRules({ wording })));   // loadRules는 이 값을 보지 않는다
      same(r.files, scriptList({ wording }), `loadRules({wording:${wording}})가 읽은 파일`);
      const ctx = r.ret;
      for (const f of ["ev", "seed", "playHeadless"]) check(typeof ctx[f] === "function", `wording ${wording}: ctx.${f} 없음`);
      same(ctx.ev("CARD_LIST.length"), 689, `wording ${wording}: CARD_LIST.length`);
      same(ctx.ev("Object.keys(SPELL_OPS).length"), 74, `wording ${wording}: SPELL_OPS 수`);
      check(ctx.ev("typeof STATGUIDE") === "object", `wording ${wording}: statguide.js를 안 읽음`);
      if (!wording) {   // Math.random 대역이 harness와 같은 수를 낸다
        ctx.seed(7); h.ret.seed(7);
        same(ctx.ev("[Math.random(), Math.random(), Math.random()]"), h.ret.ev("[Math.random(), Math.random(), Math.random()]"), "seed(7) 뒤 Math.random");
      }
    }
  });

  await step("playHeadless 한 판", async () => {
    const ctx = require("./load").loadRules();
    ctx.seed(1);
    const deck = g => ctx.ev(`STARTER_DECKS.${g}`);
    const g = await ctx.playHeadless({ seed: 12345, p0: { name: "A", group: "B1", cards: deck("B1"), isAI: true, ai: "normal" }, p1: { name: "B", group: "G3", cards: deck("G3"), isAI: true, ai: "normal" } });
    check(g.winner === 0 || g.winner === 1, `판이 끝나지 않음: winner ${g.winner}`);
  });
}

/* ---------- 실행 ---------- */
const SUITES = { export: testExport };
(async () => {
  const name = process.argv[2];
  if (!SUITES[name]) { console.error(`쓰는 법: node tools/oracle/test.js <${Object.keys(SUITES).join("|")}>`); process.exit(2); }
  fails = [];
  await SUITES[name]();
  if (fails.length) { for (const f of fails) console.log("FAIL " + f); console.log(`${name}: ${fails.length} failed`); process.exit(1); }
  console.log(`${name}: all ok`);
})();
