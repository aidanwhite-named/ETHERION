/* ETHERION 기록기(oracle) 시험 — node tools/oracle/test.js <이름>
   이름마다 검사 묶음 하나. 모두 맞으면 "<이름>: all ok", 틀리면 틀린 것을 적고 끝 코드 1.
     export   카드 데이터 내보내기(export.js)와 로더(load.js)
     record   정답 기록기(canon.js · record.js · fields.js)와 커밋한 golden/smoke/ (몇 분 걸린다 — smoke를 네 번 새로 기록한다)
     meta     메타 정답 기록기(meta_record.js · meta_scenarios.js)와 커밋한 golden/smoke/meta.jsonl.gz (1분 안팎 — 앞 시나리오 몇 개만 두 번 새로 기록)
   새 묶음은 SUITES에 더한다. */
"use strict";
const fs = require("fs");
const os = require("os");
const path = require("path");
const vm = require("vm");
const zlib = require("zlib");
const { execFileSync, fork } = require("child_process");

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
    same(c.gift, { ignite: 1, slotKeys: ["ignite"] }, "B1-03 gift");   // slotKeys: Task 19(설계 6.2) 내보낼 때 덧붙인 능력 칸 열쇠
    same(c.co, [["a", 1, 1], ["h", 1, 1]], "B1-03 co");
    same(c.active, true, "B1-03 active");
  });

  /* R17: C# CARD_LIST는 파일 차례(깃발 파일들 → _misc)로 만든다. JS의 전역 끼워 넣기 차례는 되살리지 않으므로, 쓰이는 모양
     (깃발별로 거른 CARD_LIST)이 파일의 active 차례와 같은지만 지킨다 */
  await step("CARD_LIST 깃발별 차례", () => {
    const { loadRules } = require("./load");
    const ctx = loadRules();
    for (const g of GROUP_IDS.concat("_misc")) {
      const test = g === "_misc" ? `!${JSON.stringify(GROUP_IDS)}.includes(c.group)` : `c.group === ${JSON.stringify(g)}`;
      const live = JSON.parse(ctx.ev(`JSON.stringify(CARD_LIST.filter(c => ${test}).map(c => c.id))`));
      const o = readJson(DATA, "cards/" + g + ".json");
      same(live, Object.keys(o).filter(id => o[id].active === true), `CARD_LIST(${g}) 차례 = cards/${g}.json의 active 차례`);
    }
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

  /* 서버 계획 Task 5: meta.json을 더해도 그 전의 Data/ 파일은 바이트 그대로(fixtures/data_sha256.json = meta.json을 더하기 전 커밋 e0981c6b의 해시).
     Data/를 손으로 고치기 시작하면(Unity 이전 뒤) 이 지킴이도 "두 번 내보내기"처럼 끈다 */
  await step("기존 Data/ 파일 바이트 그대로", () => {
    const want = JSON.parse(fs.readFileSync(path.join(__dirname, "fixtures", "data_sha256.json"), "utf8"));
    const sha = f => require("crypto").createHash("sha256").update(fs.readFileSync(path.join(DATA, f), "utf8").replace(/\r\n/g, "\n")).digest("hex");
    same(listFiles(DATA).filter(f => f.endsWith(".json")), Object.keys(want).concat("meta.json").sort(), "Data/ 파일 목록 = 예전 파일 + meta.json");
    for (const f in want) check(fs.existsSync(path.join(DATA, f)) && sha(f) === want[f], `Data/${f}가 meta.json을 더하기 전과 바이트가 다름`);
  });

  await step("meta.json", () => {
    const m = readJson(DATA, "meta.json");
    same(Object.keys(m), ["baseline", "files", "tables", "data", "cardFields", "cards", "functions", "code", "skipped"], "meta.json 열쇠");
    same(m.baseline, "b7deed93", "meta.baseline");
    same(m.files, ["store", "economy", "trade", "level", "pilgrim-rules", "expedition", "rewards", "fusion", "quests"].map(f => `js/${f}.js`), "meta.files(서버 차례)");
    for (const k of ["ECON", "PRICE_OVERRIDE", "SHOP_FLAT", "SHOP_GRADE_PRICE", "SHOP_VALUE", "SHOP_STOCK", "SHOP_SELL_RATE", "UPGRADE_COST", "UPGRADE_SEALS", "TRADE", "LEVEL", "PILGRIM",
      "REWARD", "RARE_FUSE", "ORB", "QUEST", "QUEST_DAILY", "QUEST_WEEKLY", "TITLES", "ACHIEVEMENTS", "ACH_TIER", "TRIAL", "DRAGONS", "VOID_SEAT", "EXP_LEN", "EXP_BONUS_GOLD",
      "ADMIN_ID", "GUEST_ID", "REG_MAX_FLAGS", "OPEN_PLAY"]) check(k in m.tables, `meta.tables에 ${k} 없음`);
    for (const k of ["UPGRADE_RETIRED", "GONE_SWAP", "DECK50_ADD", "DECK_LISTS"]) check(k in m.data, `meta.data에 ${k} 없음`);
    same(m.tables.LEVEL.noXp, { $regex: "^(판매|거래)", flags: "" }, "LEVEL.noXp");
    same(m.tables.LEVEL.table.length, 100, "LEVEL.table 길이");
    same(m.tables.QUEST_DAILY.map(q => q.id), ["play", "win", "kill", "flag", "pil", "hard", "quick", "long", "wheel", "online"], "QUEST_DAILY id");
    check(!("on" in m.tables.QUEST_DAILY[0]) && m.functions.includes("QUEST_DAILY[play].on") && m.functions.includes("ACHIEVEMENTS[m1].v") && m.functions.includes("LEVEL.of") && m.functions.includes("AC"), "함수 칸이 tables에서 빠지고 functions에 있어야 함");
    for (const [o, f] of [["Store", "register"], ["Store", "matchEnd"], ["Store", "questClaim"], ["TradeLocal", "livePair"], ["TA", "clean"]]) check((m.code[o] || []).includes(f), `meta.code.${o}에 ${f} 없음`);
    same(Object.keys(m.skipped).sort(), ["ACH", "BOOK_POOL"], "meta.skipped");
    same(m.cardFields, ["grade", "maxCopies", "cardPrice", "shopPriceBase", "stockMax", "tradable"], "meta.cardFields");
    const ids = [];
    for (const f of listFiles(path.join(DATA, "cards"))) ids.push(...Object.keys(readJson(DATA, "cards/" + f)));
    same(Object.keys(m.cards).sort(), ids.sort(), "meta.cards = 모든 카드");
    for (const id in m.cards) check(Array.isArray(m.cards[id]) && m.cards[id].length === m.cardFields.length, `meta.cards.${id}: 칸 수`);
    same(m.cards["B1-03"], ["uncommon", 4, 100, 200, 80, true], "meta.cards B1-03");
  });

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

/* ---------- record ---------- */
const SMOKE = path.join(__dirname, "golden", "smoke");
const META_FILES = ["meta.jsonl.gz", "meta_coverage.json"];   // meta_record.js가 쓴다(meta 묶음)
const RECORDED = ["rng.jsonl", "fights.jsonl.gz", "matches.jsonl.gz", "aideck.jsonl", "online.jsonl.gz", "coverage.json"];
const REPLAY_FNS = ["actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actMove", "actShuffle"];
const EV_KEYS = { start: ["state", "t"], mull: ["state", "t", "u", "who"], act: ["a", "fn", "state", "t", "who"], order: ["hand", "state", "t", "who"],
  ai: ["state", "t", "who"], ready: ["t", "who"], coin: ["idx", "n", "p", "t", "turn", "uid"], combat: ["seed", "state", "steps", "t", "turn"], end: ["state", "t"] };
/* 정답 파일의 줄(.gz는 풀어서, 줄 끝 CRLF는 LF로). 파일 하나를 글 하나로 읽으므로 smoke 크기만 — 이 시험은 golden/smoke/와
   시험이 --smoke로 새로 기록한 임시 폴더만 읽는다. 큰 묶음(풀면 수 GB, Node 글 상한 ~512MB)을 가리키면 바로 멈춘다 */
const SMOKE_MAX = 8 << 20;   // 압축된 smoke 파일은 0.4MB 안팎
function goldenText(file) {
  const size = fs.statSync(file).size;
  if (size > SMOKE_MAX) throw new Error(`test.js는 smoke 묶음만 읽는다 — ${file}(${size} B)는 큰 묶음이다. 큰 묶음은 fields.js처럼 한 줄씩 읽는다`);
  let b = fs.readFileSync(file);
  if (file.endsWith(".gz")) b = zlib.gunzipSync(b);
  return b.toString("utf8").replace(/\r\n/g, "\n");
}
const goldenLines = file => goldenText(file).split("\n").filter(Boolean);
const record = (args, opts) => execFileSync(process.execPath, [path.join(__dirname, "record.js")].concat(args), Object.assign({ stdio: "pipe", maxBuffer: 1 << 28 }, opts)).toString();
const keysOf = o => Object.keys(o).sort();
/* canon_cases.json의 표식: {"$num": "-0" | "NaN" | "Infinity" | "-Infinity" | "1e-7" …} → 수, {"$undefined": true} → undefined */
function decodeCase(v) {
  if (Array.isArray(v)) return v.map(decodeCase);
  if (v && typeof v === "object") {
    const ks = Object.keys(v);
    if (ks.length === 1 && ks[0] === "$num") return Number(v.$num);
    if (ks.length === 1 && ks[0] === "$undefined") return undefined;
    const o = {};
    for (const k of ks) o[k] = decodeCase(v[k]);
    return o;
  }
  return v;
}

async function testRecord() {
  const { canon, raw } = require("./canon");

  await step("canon_cases.json", () => {
    const cases = JSON.parse(fs.readFileSync(path.join(__dirname, "fixtures", "canon_cases.json"), "utf8"));
    check(cases.length >= 40, `canon_cases.json 경우가 ${cases.length}개뿐`);
    for (const [input, want] of cases) {
      let got, err = null;
      try { got = canon(decodeCase(input)); } catch (e) { err = e; }
      if (want === null) check(err, `canon(${JSON.stringify(input)})이 던지지 않음: ${got}`);
      else check(!err && got === want, `canon(${JSON.stringify(input)}) = ${err ? "던짐 " + err.message : got} (기대 ${want})`);
    }
    const has = (i, w) => cases.some(([a, b]) => JSON.stringify(a) === JSON.stringify(i) && b === w);
    check(has({ b: 1, a: [1, 0.25, { $num: "-0" }] }, '{"a":[1,0.25,0],"b":1}'), "필수 경우 {b,a:[1,0.25,-0]}");
    check(has({ x: { $undefined: true }, y: null }, '{"y":null}'), "필수 경우 {x:undefined,y:null}");
    check(has("불꽃", '"불꽃"'), "필수 경우 \"불꽃\"");
    check(has(0.3333333333333333, "0.3333333333333333") && 1 / 3 === 0.3333333333333333, "필수 경우 1/3");
    /* 표식으로 적을 수 없는 것: 미리 만든 정규 글(raw) · JSON이 아닌 값은 던진다 · vm 안의 값 */
    same(canon({ b: raw('{"y":1,"x":2}'), a: [raw("[3]")] }), '{"a":[[3]],"b":{"y":1,"x":2}}', "canon raw");
    for (const [name, bad] of [["Map", new Map()], ["Set", new Set()], ["Date", new Date(0)], ["함수 속성", { f() {} }], ["undefined", undefined], ["심볼", Symbol("s")], ["BigInt", 1n], ["클래스", new (class K {})()]]) {
      let threw = false; try { canon(bad); } catch (e) { threw = true; }
      check(threw, `canon(${name})이 던지지 않음`);
    }
    const inVm = vm.runInNewContext('({ b: [1, -0, NaN], a: { "가": "불꽃", c: undefined } })');
    same(canon(inVm), '{"a":{"가":"불꽃"},"b":[1,0,null]}', "canon(vm 안의 객체)");
  });

  /* 한 번 기록해 두고 여러 검사가 쓴다 */
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "oracle-record-"));
  const A = path.join(tmp, "a"), B = path.join(tmp, "b");
  try {
    await step("record.js all --smoke 두 번(--jobs 1 · --jobs 3) — 바이트가 같다", () => {
      record(["all", "--smoke", "--jobs", "1", "--out", A]);
      record(["all", "--smoke", "--jobs", "3", "--out", B]);
      for (const d of [A, B]) execFileSync(process.execPath, [path.join(__dirname, "fields.js"), "--dir", d], { stdio: "pipe" });
      const fa = listFiles(A), fb = listFiles(B);
      same(fa, RECORDED.concat("fields.json").sort(), "기록한 파일 목록");
      same(fb, fa, "두 번째 기록의 파일 목록");
      for (const f of fa) check(fs.readFileSync(path.join(A, f)).equals(fs.readFileSync(path.join(B, f))), `두 번 기록한 ${f}의 바이트가 다름`);
    });

    await step("커밋한 golden/smoke/ = 지금 기록", () => {
      same(listFiles(SMOKE).filter(f => !META_FILES.includes(f)).sort(), listFiles(A), "golden/smoke/ 파일 목록(메타 기록기 파일은 meta 묶음이 본다)");
      for (const f of listFiles(A)) {
        const p = path.join(SMOKE, f);
        check(fs.existsSync(p) && goldenText(p) === goldenText(path.join(A, f)), `golden/smoke/${f}가 지금 기록과 다름 — node tools/oracle/record.js all --smoke && node tools/oracle/fields.js --smoke`);
      }
    });

    await step("판 결과에 Math.random이 섞이지 않음(seed 1 · 99991)", () => {
      const C = path.join(tmp, "c");
      record(["matches", "--smoke", "--mathseed", "99991", "--out", C]);
      const a = goldenLines(path.join(A, "matches.jsonl.gz")), c = goldenLines(path.join(C, "matches.jsonl.gz"));
      same(c.length, a.length, "Math.random 시드를 바꾼 판 수");
      a.forEach((l, i) => check(c[i] === l, `Math.random 시드를 바꾸니 ${JSON.parse(l).id}가 달라짐`));
    });

    await step("wording 켬 · 끔 판 결과가 같다(서버 검산 = 화면)", () => {
      const D = path.join(tmp, "d");
      record(["matches", "--smoke", "--wording", "off", "--out", D]);
      const a = goldenLines(path.join(A, "matches.jsonl.gz")).map(l => JSON.parse(l)), d = goldenLines(path.join(D, "matches.jsonl.gz")).map(l => JSON.parse(l));
      same(d.map(x => x.id), a.map(x => x.id), "wording 끔 판 id");
      const diff = [];
      a.forEach((x, i) => { if (d[i] && JSON.stringify(d[i].result) !== JSON.stringify(x.result)) diff.push(`${x.id}: 켬 ${JSON.stringify(x.result)} · 끔 ${JSON.stringify(d[i].result)} — 처음 어긋난 사건 ${firstEventDiff(x, d[i])}`); });
      check(!diff.length, `멈춤 — 사용자에게 알릴 것: 서버 검산(wording 없음)과 화면(wording 있음)의 규칙이 이미 다르다\n    ${diff.join("\n    ")}`);
      const same2 = a.filter((x, i) => d[i] && canon(x) === canon(d[i])).length;
      if (same2 !== a.length) console.log(`  (참고) wording 켬 · 끔: 결과는 같고 판 줄 전체가 같은 판 ${same2} / ${a.length}`);
    });
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }

  /* ---- 커밋한 smoke 묶음의 모양 ---- */
  const L = f => goldenLines(path.join(SMOKE, f)).map(l => JSON.parse(l));
  const { loadRules } = require("./load");
  const lctx = loadRules();
  const CARDS = lctx.ev("CARDS"), OPS = Object.keys(lctx.ev("SPELL_OPS")), GIDS = lctx.ev("GROUP_IDS");

  await step("fights 모양", () => {
    const F = L("fights.jsonl.gz"), n = {};
    for (const x of F) n[x.set] = (n[x.set] || 0) + 1;
    same(n, { vanilla: 30, card: 50, mixed: 20 }, "fights 묶음 크기");
    same(F.map(x => x.id), F.map(x => x.id).slice().sort((p, q) => setRank(p, q, ["vanilla", "card", "mixed"], F)), "fights 차례(묶음 · id)");
    for (const x of F) {
      same(keysOf(x), ["after", "ai", "id", "seed", "set", "sides", "steps", "tags", "turn"], `${x.id} 열쇠`);
      check(x.tags.length && x.tags.every((t, i) => !i || x.tags[i - 1] < t), `${x.id} tags가 정렬 · 중복 없음이 아님: ${x.tags}`);
      if (x.set === "vanilla") same(x.tags, ["vanilla"], `${x.id} vanilla tags`);
      else check(!x.tags.includes("vanilla") || x.tags.length === 1, `${x.id} tags에 vanilla와 다른 열쇠가 함께`);
      for (const s of x.sides) {
        same(keysOf(s).filter(k => k !== "light"), ["bonus", "burn", "crystals", "field", "group", "idx", "life", "name", "reload"], `${x.id} side 열쇠`);
        check(("light" in s) === (s.group === "A2"), `${x.id} side ${s.idx}: light는 A2 깃발만(mkPlayer와 같게)`);
        same(s.field.length, 5, `${x.id} side 칸 수`);
        for (const u of s.field) if (u) check(CARDS[u.id] && Number.isInteger(u.uid) && (u.item === null || (CARDS[u.item.id] && Array.isArray(u.item.coins))), `${x.id} 칸 ${JSON.stringify(u)}`);
      }
      check(x.steps.length > 0 && x.steps.every(s => keysOf(s).join() === "dur,floats,fx,logs,snap"), `${x.id} steps 모양`);
      same(x.after.length, 2, `${x.id} after`);
    }
    check(F.some(x => x.set === "card" && x.tags.some(t => t.startsWith("flag:"))), "card 묶음에 flag: 열쇠가 하나도 없음");
  });

  /* R14: 규칙 코드가 evName 글에서 읽는 능력도 tags에 — [증폭 N](engine.js abilRaw) · 장착할 때 [생명 +N](game.js actEquip).
     B3-05는 gift가 { evName, evText }뿐인 유닛, IB3-1은 [증폭]만 있는 아이템, IG3-2는 [생명 +N] 아이템 */
  await step("tags: evName 능력(amp · lifeEquip) — evName만 가진 카드도 vanilla가 아니다", async () => {
    const S = require("./scenarios"), rec = require("./record");
    const D = S.dataOf(rec.context()), want = { "B3-05": "amp", "IB3-1": "amp", "IG3-2": "lifeEquip" };
    const cs = S.cases(D, { set: "fights" }).filter(x => x.set === "card" && Object.keys(want).some(id => x.id.startsWith(`card-${id}-`)));
    same(cs.length, 12, "B3-05 · IB3-1 · IG3-2의 card 전투 수");
    for (const spec of cs) {
      const x = JSON.parse((await rec.runCase(spec, {})).lines[0]), tag = want[spec.id.replace(/^card-|-\d$/g, "")];
      check(x.tags.includes(tag) && !x.tags.includes("vanilla"), `${spec.id} tags ${JSON.stringify(x.tags)}에 ${tag}가 없거나 vanilla가 있다`);
    }
  });

  await step("matches 모양", () => {
    const M = L("matches.jsonl.gz"), n = {};
    for (const x of M) n[x.set] = (n[x.set] || 0) + 1;
    same(n, { botbot: 8, botnormal: 6, normal: 4, hard: 2 }, "matches 묶음 크기");
    let coins = 0, orders = 0, nonAlpha = 0, mulls = 0, ais = 0;
    for (const x of M) {
      same(keysOf(x), ["id", "p0", "p1", "result", "seed", "set", "timeline", "verify"], `${x.id} 열쇠`);
      for (const c of [x.p0, x.p1]) {
        same(keysOf(c), ["ai", "cards", "group", "isAI", "name"], `${x.id} Cfg 열쇠`);
        check(c.cards.every(p => Array.isArray(p) && p.length === 2 && CARDS[p[0]] && Number.isInteger(p[1])), `${x.id} Cfg.cards는 [id, n] 쌍 목록`);
        if (x.set === "botbot") { const ids = c.cards.map(p => p[0]); if (ids.join() !== ids.slice().sort().join()) nonAlpha++; }
      }
      same([x.p0.isAI, x.p1.isAI], { botbot: [false, false], botnormal: [false, true], normal: [true, true], hard: [false, true] }[x.set], `${x.id} isAI`);
      if (x.set === "hard") same(x.p1.ai, "hard", `${x.id} p1.ai`);
      const tl = x.timeline;
      same([tl[0].t, tl[tl.length - 1].t], ["start", "end"], `${x.id} timeline 처음 · 끝`);
      for (const e of tl) {
        if (!check(EV_KEYS[e.t], `${x.id} 모르는 사건 ${e.t}`)) continue;
        same(keysOf(e), EV_KEYS[e.t], `${x.id} ${e.t} 사건 열쇠`);
        if (e.state) same(keysOf(e.state), ["attacker", "phase", "players", "turn", "uid"], `${x.id} ${e.t} state 열쇠`);
        if (e.t === "act") check(REPLAY_FNS.includes(e.fn), `${x.id} act fn ${e.fn}`);
        if ((e.t === "act" || e.t === "order" || e.t === "ready") && x[`p${e.who}`].isAI) fails.push(`${x.id}: 컴퓨터(${e.who}) 쪽 ${e.t} 사건`);
        coins += e.t === "coin"; orders += e.t === "order"; mulls += e.t === "mull"; ais += e.t === "ai";
      }
      same(keysOf(x.result), ["broken", "kills", "turn", "winner"], `${x.id} result 열쇠`);
      check(x.result.winner === 0 || x.result.winner === 1, `${x.id} winner ${x.result.winner}`);
      same(x.result.turn, tl[tl.length - 1].state.turn, `${x.id} result.turn = 끝 state.turn`);
      const cb = tl.filter(e => e.t === "combat");
      check(cb.length && cb.every(e => e.steps.length && Number.isInteger(e.seed) && e.seed >= 0), `${x.id} combat 사건`);
    }
    check(nonAlpha >= 1, "botbot에 덱 차례가 알파벳 순이 아닌 판이 없음(R8)");
    check(coins >= 1, "smoke 판에 코인 다시 굴리기(coin)가 하나도 없음");
    check(orders >= 1, "smoke 판에 핸드 순서 바꾸기(order)가 하나도 없음");
    check(mulls >= 1 && ais >= 1, `mull ${mulls} · ai ${ais}`);
  });

  await step("aideck · online · rng · coverage · fields 모양", () => {
    const AD = L("aideck.jsonl");
    same(AD[0].kind, "deckScore", "aideck.jsonl 첫 줄 kind");
    same(keysOf(AD[0].scores), GIDS.concat(GIDS.map(g => g + ":elite")).sort(), "aideck.jsonl 첫 줄 scores 열쇠");
    for (const k in AD[0].scores) same(keysOf(AD[0].scores[k]), ["grade", "lv", "n", "total"], `deckScore ${k}`);
    same(AD.length, 21, "aideck.jsonl 줄 수(머리 + 20)");
    for (const x of AD.slice(1)) same(keysOf(x), ["base", "group", "myGroup", "out", "player", "ratio", "scale", "score", "seed", "target"], `aideck ${x.seed} 열쇠`);
    const ON = L("online.jsonl.gz");
    same(ON.length, 5, "online 판 수");
    for (const x of ON) {
      same(keysOf(x), ["id", "key", "log", "p0", "p1", "result", "views"], `${x.id} 열쇠`);
      check(/^[0-9a-f]{64}$/.test(x.key), `${x.id} key`);
      check(x.views.length > 2 && x.views.every(v => keysOf(v).join() === "after,view,who" && (v.who === 0 || v.who === 1) && v.after >= -1 && v.after < x.log.length), `${x.id} views 모양`);
      check(x.log.some(e => e.t === "cdone") && x.log.slice(0, 2).every(e => e.t === "mull"), `${x.id} log 모양`);
    }
    const R = L("rng.jsonl"), kinds = {};
    for (const x of R) kinds[x.kind] = (kinds[x.kind] || 0) + 1;
    check(kinds.m32 >= 10 && kinds.reflip >= 20 && kinds.hmac >= 5, `rng.jsonl 종류 ${JSON.stringify(kinds)}`);
    for (const x of R) if (x.kind === "m32") same(x.out.length, 20, "m32 out 20개"); else if (x.kind === "hmac") same(x.out.length, 40, "hmac out 40개");
    const cov = JSON.parse(goldenText(path.join(SMOKE, "coverage.json")));
    check(cov.cards && cov.ops && Object.keys(cov.cards).every(id => CARDS[id]) && Object.keys(cov.ops).every(o => OPS.includes(o)), "coverage.json 모양");
    const fl = JSON.parse(goldenText(path.join(SMOKE, "fields.json")));
    for (const k of ["player", "inst", "item", "t", "keep", "fx", "snap"]) check(fl[k] && Object.keys(fl[k]).length, `fields.json ${k}`);
    for (const k of ["deck", "hand", "field", "burn", "fell", "crystals", "life"]) check(fl.player && fl.player[k], `fields.json player.${k}`);
    for (const k of ["a", "d", "h", "dmg", "keep", "rb"]) check(fl.t && fl.t[k], `fields.json t.${k}`);
    /* fields.js: matches · fights 중 하나라도 없으면 멈춘다(빈 목록으로 넘어가지 않는다) */
    const half = fs.mkdtempSync(path.join(os.tmpdir(), "oracle-fields-"));
    try {
      fs.copyFileSync(path.join(SMOKE, "matches.jsonl.gz"), path.join(half, "matches.jsonl.gz"));
      let threw = false;
      try { execFileSync(process.execPath, [path.join(__dirname, "fields.js"), "--dir", half], { stdio: "pipe" }); } catch (e) { threw = /fights\.jsonl\.gz/.test(String(e.stderr)); }
      check(threw && !fs.existsSync(path.join(half, "fields.json")), "fields.js가 fights.jsonl.gz 없이도 fields.json을 썼다");
    } finally { fs.rmSync(half, { recursive: true, force: true }); }
  });

  /* ---- 정답만으로 다시 둘 수 있는가 ---- */
  const rec = require("./record");
  await step("matches: timeline의 사람 쪽 수만으로 다시 두면 줄이 그대로", async () => {
    for (const l of goldenLines(path.join(SMOKE, "matches.jsonl.gz"))) {
      const again = await rec.replayMatch(l);
      if (again !== l) fails.push(`${JSON.parse(l).id}: 다시 둔 줄이 다름 — ${firstEventDiff(JSON.parse(l), JSON.parse(again))}`);
    }
  });
  await step("fights: sides만으로 다시 싸우면 steps · after가 그대로", () => {
    for (const l of goldenLines(path.join(SMOKE, "fights.jsonl.gz"))) { const again = rec.replayFight(l); if (again !== l) fails.push(`${JSON.parse(l).id}: 다시 싸운 줄이 다름`); }
  });
  await step("aideck · rng: 다시 셈", () => {
    for (const l of goldenLines(path.join(SMOKE, "aideck.jsonl")).slice(1)) { const again = rec.replayAideck(l); if (again !== l) fails.push(`aideck 다시 셈이 다름: ${l.slice(0, 120)}`); }
    /* m32 · reflip은 게임 안의 mulberry32 · reflipRand로, hmac은 server/matchwork.js의 stream()으로 */
    const ctx = loadRules({ wording: false });
    const mw = fs.readFileSync(path.join(ROOT, "server", "matchwork.js"), "utf8").replace(/\r\n/g, "\n");
    const sm = mw.match(/\nfunction stream\(key\) \{[\s\S]*?\n\}\n/);
    check(sm, "server/matchwork.js에서 stream()을 찾지 못함");
    const stream = sm && new Function("crypto", sm[0] + "; return stream;")(require("crypto"));
    for (const l of goldenLines(path.join(SMOKE, "rng.jsonl"))) {
      const x = JSON.parse(l);
      let out;
      if (x.kind === "m32") { const r = ctx.ev("mulberry32")(x.seed); out = Array.from({ length: 20 }, () => r()); }
      else if (x.kind === "hmac") { const r = stream(Buffer.from(x.key, "hex")); out = Array.from({ length: 40 }, () => r()); }
      else { ctx.ev(`G = { cfg: { seed: ${x.seed}, verify: true }, turn: ${x.turn} }`); out = ctx.ev(`reflipRand(${x.n}, ${x.uid}, ${x.idx})`); ctx.ev("G = null"); }
      check(canon(out) === canon(x.out), `rng ${l.slice(0, 80)}: 다시 셈 ${canon(out).slice(0, 60)}`);
    }
  });
  await step("online: 진짜 server/matchwork.js로 다시 두면 views · result가 그대로", async () => {
    const env = Object.assign({}, process.env); delete env.STATGUIDE_OFF;
    const w = fork(path.join(ROOT, "server", "matchwork.js"), [], { env, stdio: ["ignore", "ignore", "inherit", "ipc"] });
    const waiting = new Map(); let jid = 0, ready;
    const up = new Promise(r => { ready = r; });
    w.on("message", m => { if (m.ready) ready(); else if (waiting.has(m.jid)) { waiting.get(m.jid)(m); waiting.delete(m.jid); } });
    const ask = job => new Promise(r => { job.jid = ++jid; waiting.set(job.jid, r); w.send(job); });
    const deck = c => ({ name: c.name, group: c.group, cards: Object.fromEntries(c.cards) });
    try {
      await up;
      for (const x of L("online.jsonl.gz")) {
        const at = new Map();
        for (const v of x.views) { if (!at.has(v.after)) at.set(v.after, []); at.get(v.after).push(v); }
        for (const [after, vs] of at) {
          const r = await ask({ key: x.key, p0: deck(x.p0), p1: deck(x.p1), log: x.log.slice(0, after + 1), try: null });
          if (!check(r.views, `${x.id} after ${after}: matchwork 답 ${JSON.stringify(r).slice(0, 200)}`)) continue;
          for (const v of vs) check(canon(r.views[v.who]) === canon(v.view), `${x.id} after ${after} who ${v.who}: matchwork view가 다름`);
        }
        const r = await ask({ key: x.key, p0: deck(x.p0), p1: deck(x.p1), log: x.log, try: null });
        same(r.wait, "over", `${x.id} 전체 log의 끝`);
        check(r.result && canon(r.result) === canon(x.result), `${x.id} result: matchwork ${JSON.stringify(r.result)} · 정답 ${JSON.stringify(x.result)}`);
      }
    } finally { w.kill(); }
  });
}
/* 묶음 차례 다음 id 차례 */
function setRank(p, q, sets, xs) {
  const s = id => sets.indexOf(xs.find(x => x.id === id).set);
  return s(p) - s(q) || (p < q ? -1 : p > q ? 1 : 0);
}
/* 두 판 줄에서 처음 어긋난 사건(차례 · 종류 · 경로) */
function firstEventDiff(a, b) {
  const { canon } = require("./canon");
  const ta = a.timeline || [], tb = b.timeline || [];
  for (let i = 0; i < Math.max(ta.length, tb.length); i++) {
    if (!ta[i] || !tb[i] || canon(ta[i]) !== canon(tb[i])) return `#${i} ${ta[i] ? ta[i].t : "없음"} / ${tb[i] ? tb[i].t : "없음"} ${firstPath(ta[i], tb[i])}`;
  }
  return "timeline은 같음";
}
function firstPath(a, b, p = "") {
  if (a === b) return null;
  if (!a || !b || typeof a !== "object" || typeof b !== "object") return `${p}: ${JSON.stringify(a)} ≠ ${JSON.stringify(b)}`.slice(0, 300);
  for (const k of new Set(Object.keys(a).concat(Object.keys(b)))) {
    const r = firstPath(a[k], b[k], p + "." + k);
    if (r) return r;
  }
  return null;
}

/* ---------- 실행 ---------- */
/* ---------- meta (서버 계획 Task 6) ---------- */
/* after 적용(README "meta.jsonl" — C#도 같게): 지우기 먼저, 그다음 차례대로 값 넣기 */
function applyAfter(db, after) {
  const get = p => p.reduce((o, k) => o[k], db);
  for (const [p, ...v] of after) if (!v.length) { const o = get(p.slice(0, -1)); delete o[p[p.length - 1]]; }
  for (const [p, ...v] of after) {
    if (!v.length) continue;
    if (!p.length) { db = JSON.parse(JSON.stringify(v[0])); continue; }
    get(p.slice(0, -1))[p[p.length - 1]] = JSON.parse(JSON.stringify(v[0]));   // 있던 열쇠는 그 자리, 새 열쇠는 끝에
  }
  return db;
}
async function testMeta() {
  const M = require("./meta_record"), { N_SMOKE, scenarioList } = require("./meta_scenarios");

  await step("diffDb → applyAfter = 뒤 DB(열쇠 차례까지)", () => {
    const cases = [
      [{ users: { a: { x: 1, y: [1] } }, stock: {} }, { users: { a: { x: 2, y: [1], z: 3 } }, stock: { c: 1 } }],
      [{ users: { a: { x: 1 }, b: { x: 1 } } }, { users: { b: { x: 1 }, a: { x: 1 } } }],             // 차례 바뀜 → 그 층 통째로
      [{ users: { a: { x: 1, y: 2 } } }, { users: { a: { y: 2 } } }],                                   // 지움
      [{ trade: null, shop: null }, { trade: { listings: { T1: { a: 1 } }, seq: 2 }, shop: null }],
      [{ trade: { listings: { T1: { a: 1, b: 1 } } } }, { trade: { listings: { T1: { b: 2, a: 1 } } } }],
      [{ v: 1 }, { v: 1 }]
    ];
    for (const [a, b] of cases) {
      const d = M.diffDb(JSON.parse(JSON.stringify(a)), b);
      same(applyAfter(JSON.parse(JSON.stringify(a)), d), b, `diffDb(${JSON.stringify(a)})`);
    }
    same(M.diffDb({ v: 1 }, { v: 1 }), [], "바뀐 것 없음 = []");
    same(M.diffDb(null, { v: 1 }), [[[], { v: 1 }]], "$init = [[[], db]]");
    same(M.diffDb({ users: { a: { q: { s: 1 } } } }, { users: { a: { q: { s: 2 } } } }), [[["users", "a"], { q: { s: 2 } }]], "users는 모험가마다 통째로(깊이 2)");
    same(M.diffDb({ trade: { listings: { T1: { a: 1 } }, seq: 1 } }, { trade: { listings: { T1: { a: 2 } }, seq: 1 } }), [[["trade", "listings", "T1"], { a: 2 }]], "trade는 거래마다(깊이 3)");
  });

  await step("outcome(성공 · 실패 · 없음)", () => {
    same(M.outcome("Store.buyCard", { ok: false, msg: "x" }), ["fail", "x"], "ok:false");
    same(M.outcome("Store.buyCard", { ok: true }), ["ok"], "ok:true");
    same(M.outcome("Store.register", null), ["ok"], "register null = 성공");
    same(M.outcome("Store.register", "이미 있는 이름"), ["fail", "이미 있는 이름"], "register 글 = 실패");
    same(M.outcome("TradeLocal.sweep", 0), ["fail", "0"], "sweep 0");
    same(M.outcome("TradeLocal.liveResult", null), ["fail", "null"], "liveResult null");
    same(M.outcome("Store.setDraft", undefined), ["void"], "undefined");
  });

  /* 커밋한 smoke: 모양 · 덮개 */
  const smokeText = goldenText(path.join(SMOKE, "meta.jsonl.gz")), lines = smokeText.split("\n").filter(Boolean).map(l => JSON.parse(l));
  await step("커밋한 golden/smoke/meta.jsonl.gz 모양", () => {
    const ids = scenarioList(N_SMOKE).map(x => x.id);
    same([...new Set(lines.map(l => l.scn))], ids, "시나리오 차례");
    const KEYS = ["scn", "i", "now", "fn", "target", "cur", "args", "rng", "result", "after"];
    let prev = null, db = null, okApply = true;
    for (const l of lines) {
      const ks = Object.keys(l);
      if (!check(JSON.stringify(ks) === JSON.stringify(KEYS.filter(k => k !== "result" || "result" in l)), `${l.scn}#${l.i} 열쇠 ${ks}`)) break;
      const first = !prev || prev.scn !== l.scn;
      if (!check(first ? l.i === 0 && l.fn === "$init" && l.rng === 0 : l.i === prev.i + 1 && l.now >= prev.now - 0 && l.rng >= prev.rng, `${l.scn}#${l.i} 번호 · 시계 · rng 차례`)) break;
      check(Array.isArray(l.args) && Array.isArray(l.after) && l.after.every(x => Array.isArray(x[0]) && x.length <= 2), `${l.scn}#${l.i} args · after 모양`);
      try { db = applyAfter(first ? null : db, l.after); } catch (e) { okApply = false; fails.push(`${l.scn}#${l.i} after 적용: ${e.message}`); break; }
      prev = l;
    }
    check(okApply && db && db.users, "after를 차례로 적용한 DB");
    check(fs.statSync(path.join(SMOKE, "meta.jsonl.gz")).size < 2 << 20, "meta.jsonl.gz < 2MB");
  });
  await step("커밋한 meta_coverage.json — 모든 함수 성공 · 실패", () => {
    const cov = readJson(SMOKE, "meta_coverage.json");
    same(cov.missing, [], "덮개 모자람");
    same([cov.scenarios, cov.lines, cov.tz], [N_SMOKE, lines.length, "Asia/Seoul"], "시나리오 · 줄 · 시간대");
    same(cov.cover, M.COVER, "COVER 목록");
    for (const fn of M.COVER) { const c = cov.fns[fn] || {}; check(c.ok + c.void > 0 && (c.fail > 0 || M.NO_FAIL[fn]), `${fn} 성공 ${c.ok} · 없음 ${c.void} · 실패 ${c.fail}`); }
  });

  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "oracle-meta-"));
  try {
    await step("meta_record.js --smoke --limit 3 두 번(--jobs 1 · --jobs 3) — 바이트가 같고 커밋한 smoke의 앞부분", () => {
      const run = (d, j) => execFileSync(process.execPath, [path.join(__dirname, "meta_record.js"), "--smoke", "--limit", "3", "--jobs", j, "--out", d], { stdio: "pipe" });
      const A = path.join(tmp, "a"), B = path.join(tmp, "b");
      run(A, "1"); run(B, "3");
      for (const f of ["meta.jsonl.gz", "meta_coverage.json"]) check(fs.readFileSync(path.join(A, f)).equals(fs.readFileSync(path.join(B, f))), `두 번 기록한 ${f}의 바이트가 다름`);
      const now = goldenText(path.join(A, "meta.jsonl.gz"));
      check(now.length > 0 && smokeText.startsWith(now), "golden/smoke/meta.jsonl.gz가 지금 기록과 다름 — node tools/oracle/meta_record.js --smoke");
    });
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
}

const SUITES = { export: testExport, record: testRecord, meta: testMeta };
(async () => {
  const name = process.argv[2];
  if (!SUITES[name]) { console.error(`쓰는 법: node tools/oracle/test.js <${Object.keys(SUITES).join("|")}>`); process.exit(2); }
  fails = [];
  await SUITES[name]();
  if (fails.length) { for (const f of fails) console.log("FAIL " + f); console.log(`${name}: ${fails.length} failed`); process.exit(1); }
  console.log(`${name}: all ok`);
})();
