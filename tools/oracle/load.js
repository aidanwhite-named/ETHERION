/* ETHERION 기록기 로더 — 기준 JS(js/)를 화면 없이 vm 문맥 하나에 읽는다.
   방법은 tools/balance/harness.js(서버 server/replay.js · matchwork.js가 쓰는 것)와 같다:
   DOM 대역 · Math.random 시드 교체(xorshift) · game.js는 "화면" 절 앞까지 · playHeadless / getG · ev / seed.
   다른 것은 읽는 파일 목록뿐이다.
     wording 켬(기본) = 브라우저 그대로 — index.html의 js/data.js ~ js/grades.js 차례(briefs · wording · lore · grades 포함),
                       그다음 engine · game · aihard · aideck
     wording 끔      = harness.js의 목록 그대로(서버 검산의 규칙) — briefs · wording · lore · grades · aideck 없음
   STATGUIDE_OFF 환경 변수는 보지 않는다(statguide.js는 늘 읽는다).

   require('./load').loadRules({ wording = true, trackGlobals = false } = {}) -> vm 문맥
     trackGlobals: 데이터 파일(data.js ~ grades.js)이 하나씩 읽힐 때마다 새로 생긴 전역 이름을 적어 둔다 → dataGlobals(ctx)
   scriptList({ wording }) -> 읽는 파일 이름 차례 */
"use strict";
const fs = require("fs");
const vm = require("vm");
const path = require("path");

const ROOT = path.resolve(__dirname, "..", "..");
const JS = path.join(ROOT, "js");
/* 기준 커밋 — 이 값 하나만 쓴다(export.js manifest.baseline · 기준 검사). 정답지는 이 커밋의 JS다 */
const BASELINE = "b7deed93";
/* 작업 폴더의 paths가 기준 커밋과 같은지(git diff --quiet). 다르거나 git이 답하지 못하면 던진다 —
   내보내기 · 정답 기록은 기준 JS로만 한다(js/ · server/를 고친 채 돌리면 정답지가 바뀐다) */
/* 규칙과 무관한 운영 도구 — 기준 견줌에서 뺀다(dotnet BaselineGuard.Excluded와 같게. 2026-12-03 오라클 월 트래픽 차단기) */
const BASELINE_EXCLUDED = ["server/traffic_guard.js"];
function assertBaseline(paths, who) {
  const { spawnSync } = require("child_process");
  const r = spawnSync("git", ["diff", "--quiet", BASELINE, "--"].concat(paths, BASELINE_EXCLUDED.map(x => ":(exclude)" + x)), { cwd: ROOT, stdio: ["ignore", "ignore", "pipe"] });
  if (r.status === 0) return;
  const why = r.status === 1 ? `작업 폴더의 ${paths.join(" · ")}가 기준 커밋 ${BASELINE}과 다르다`
    : `git diff ${BASELINE}를 확인하지 못했다(${r.error ? r.error.message : String(r.stderr || "").trim() || "끝 코드 " + r.status})`;
  throw new Error(`${who}: ${why} — 기준 JS로만 돌린다. 고친 것을 되돌리거나(git diff ${BASELINE} -- ${paths.join(" ")}) 기준 커밋을 바꾸는 계획부터 세운다`);
}
const FIRST = "data.js", LAST = "grades.js";
const SERVER_SKIPS = ["briefs.js", "wording.js", "lore.js", "grades.js"];   // harness.js가 읽지 않는 데이터 파일
const SCREEN_MARK = "/* ---------- 화면 ----------";

/* 데이터 파일 차례: index.html의 js/data.js ~ js/grades.js (wording 끔이면 harness.js처럼 넷을 뺌) */
function dataFiles({ wording = true } = {}) {
  const html = fs.readFileSync(path.join(ROOT, "index.html"), "utf8");
  const all = [...html.matchAll(/<script[^>]*\ssrc="js\/([^"?]+)(?:\?[^"]*)?"/g)].map(m => m[1]);
  const a = all.indexOf(FIRST), b = all.indexOf(LAST);
  if (a < 0 || b < a) throw new Error(`index.html에서 js/${FIRST} ~ js/${LAST}를 찾지 못했다`);
  const files = all.slice(a, b + 1);
  return wording ? files : files.filter(f => !SERVER_SKIPS.includes(f));
}
function scriptList({ wording = true } = {}) {
  return dataFiles({ wording }).concat("engine.js", "game.js", "aihard.js", wording ? ["aideck.js"] : []);
}

const read = f => fs.readFileSync(path.join(JS, f), "utf8");
let contexts = 0;
const TRACKED = new WeakMap();

function loadRules({ wording = true, trackGlobals = false } = {}) {
  /* ↓ tools/balance/harness.js 4–7행과 같다 */
  const M2 = Object.create(Math); let _s = 1; M2.random = () => { _s ^= _s << 13; _s >>>= 0; _s ^= _s >>> 17; _s ^= _s << 5; _s >>>= 0; return _s / 4294967296; };
  const ctx = { console, Math: M2, JSON, setTimeout: (f)=>0, clearTimeout(){}, Promise, Date, Object, Array, Set, Map, parseInt, parseFloat, isNaN };
  ctx.window = ctx; ctx.document = { querySelector(){return null}, querySelectorAll(){return []}, addEventListener(){} };
  const name = `oracle-${process.pid}-${++contexts}`;   // 이름은 inspector가 문맥을 찾는 데만 쓴다
  vm.createContext(ctx, { name });
  const run = (f, src) => vm.runInContext(src === undefined ? read(f) : src, ctx, { filename: f });

  const track = trackGlobals ? globalTracker(ctx, name) : null;
  for (const f of dataFiles({ wording })) { run(f); if (track) track.after(f); }
  if (track) TRACKED.set(ctx, track.done());

  /* ↓ harness.js 12–25행과 같다 */
  vm.runInContext(`
    const $=()=>null,$$=()=>[],esc=s=>String(s),wait=()=>Promise.resolve();
    function shuffle(a){for(let i=a.length-1;i>0;i--){const j=Math.floor(Math.random()*(i+1));[a[i],a[j]]=[a[j],a[i]];}return a;}
    function pick(a){return a[Math.floor(Math.random()*a.length)];}
    function toast(){} `, ctx);
  run("engine.js");
  let g = read("game.js");
  const cut = g.indexOf(SCREEN_MARK);
  if (cut < 0) throw new Error(`game.js에 "${SCREEN_MARK}"가 없다`);
  g = g.slice(0, cut);
  run("game.js", g + `
    function render(){} function floatAt(){} function queueCurse(){} function mountBoard(){} function showResult(){}
    async function playHeadless(cfg){ const g=startMatch(Object.assign({mode:"ai",speed:0,headless:true},cfg)); await loop(g); return g; }
    this.playHeadless=playHeadless; this.getG=()=>G;`);
  run("aihard.js");
  if (wording) run("aideck.js");
  ctx.ev = s => vm.runInContext(s, ctx);
  ctx.seed = v => { _s = (v * 2654435761) >>> 0 || 1; };
  return ctx;
}

/* loadRules({ trackGlobals: true })가 적은 것: [{ file, names: [그 파일이 새로 만든 전역 이름 — 파일 안 선언 차례] }] */
function dataGlobals(ctx) {
  const r = TRACKED.get(ctx);
  if (!r) throw new Error("dataGlobals: loadRules({ trackGlobals: true })로 읽은 문맥이 아니다");
  return r;
}

/* 전역 이름 = 전역 객체의 속성(var · function · window.x) + 전역 lexical 선언(const · let · class — 전역 객체에 붙지 않는다).
   lexical 이름은 V8 inspector의 Runtime.globalLexicalScopeNames로만 셀 수 있다(같은 스레드 세션이라 바로 답한다). */
function globalTracker(ctx, name) {
  const inspector = require("inspector");
  const s = new inspector.Session();
  s.connect();
  const found = [];
  s.on("Runtime.executionContextCreated", m => found.push(m.params.context));
  s.post("Runtime.enable");
  const c = found.find(x => x.name === name);
  if (!c) { s.disconnect(); throw new Error(`inspector에서 vm 문맥 ${name}을 찾지 못했다`); }
  const names = () => {
    let lex = null, err = null;
    s.post("Runtime.globalLexicalScopeNames", { executionContextId: c.id }, (e, r) => { err = e; lex = r && r.names; });
    if (err || !lex) throw new Error(`Runtime.globalLexicalScopeNames 실패: ${err ? err.message : "답이 없다"}`);
    return vm.runInContext("Object.getOwnPropertyNames(globalThis)", ctx).concat(lex);
  };
  let seen = new Set(names());
  const out = [];
  return {
    after(file) {
      const now = names(), src = read(file);
      const fresh = now.filter(n => !seen.has(n));
      const at = new Map(fresh.map(n => [n, declPos(src, n)]));
      fresh.sort((x, y) => at.get(x) - at.get(y));   // 안정 정렬 — 못 찾은 이름은 맨 뒤, 원래 차례
      out.push({ file, names: fresh });
      seen = new Set(now);
    },
    done() { s.post("Runtime.disable"); s.disconnect(); return out; }
  };
}
/* 이름이 파일에서 선언된 자리(없으면 처음 나온 자리, 그것도 없으면 맨 뒤) */
function declPos(src, n) {
  const e = n.replace(/[$]/g, "\\$");
  let i = src.search(new RegExp(`(?:\\b(?:const|let|var|class)\\s+|\\bfunction\\s*\\*?\\s*)${e}(?![\\w$])`));
  if (i < 0) i = src.search(new RegExp(`(?<![\\w$.])${e}(?![\\w$])`));
  return i < 0 ? Infinity : i;
}

module.exports = { loadRules, dataGlobals, scriptList, dataFiles, ROOT, JS, SCREEN_MARK, BASELINE, assertBaseline };
