/* ETHERION → Unity 말 바꾸기 사전 내보내기 (7단계 Task 1)   node tools/unity/export_i18n.js [--check]
   웹의 사전을 그대로 쓴다(js/i18n.js가 읽는 것과 같은 파일):
     js/i18n/glossary.js  KW(키워드) · TERM(게임 낱말)  — 한국어 → [en, ja, zh]
     js/i18n/ui.<말>.js   화면 글  { "한국어": "번역" } — 열쇠의 {0} {1} … 는 끼우는 자리
     js/i18n/cards.<말>.js 카드 ID → n 이름 · t 마법 글 · f 서사 · k 종류 · b 핸드 짧은 문구
   카드는 웹 initCards처럼 카드 데이터(server/rules.js 문맥의 CARDS)의 한국어 글을 열쇠로 바꿔 둔다.
   Unity 화면은 글꼴에 없는 「」를 “”로 그리므로(export_meta · export_read), 「」가 든 열쇠는 “” 꼴도 함께 넣는다.
   결과: unity/Assets/Etherion/Resources/i18n/<말>.json = { lang, kw: {ko: 번역}, exact: {ko: 번역}, pat: [[ko, 번역]…], brief: {id: b} }
     exact = TERM → KW → 화면 글 → Unity 보충(i18n_extra.js · 웹에 없는 열쇠만) → 카드 차례로 덮어 쓴 표(웹 init 다음 initCards와 같은 차례 — 같은 열쇠면 카드 글이 이긴다)
   --check: 쓰지 않고, 지금 파일과 다르면 종료 코드 1 */
"use strict";
const fs = require("fs"), path = require("path"), vm = require("vm");
const ROOT = path.join(__dirname, "../..");
const OUT = path.join(ROOT, "unity/Assets/Etherion/Resources/i18n");
const R = require(path.join(ROOT, "server/rules.js")).load();
const CARDS = vm.runInContext("CARDS", R.ctx), GROUPS = vm.runInContext("GROUPS", R.ctx);
const { extra } = require("./i18n_extra.js");
const LANGS = { en: 0, ja: 1, zh: 2 };

function load(file) {
  const ctx = vm.createContext({});
  vm.runInContext(fs.readFileSync(path.join(ROOT, "js/i18n", file), "utf8") +
    ";this.__v = typeof I18N_GLOSSARY !== 'undefined' ? I18N_GLOSSARY : typeof I18N_UI !== 'undefined' ? I18N_UI : I18N_CARDS;", ctx, { filename: file });
  return ctx.__v;
}
const G = load("glossary.js");
const quoteAlt = s => s.replace(/「/g, "“").replace(/」/g, "”");

function build(lang) {
  const li = LANGS[lang];
  const exact = new Map(), kw = {}, pat = [], brief = {};
  const put = (k, v) => { exact.set(k, v); const q = quoteAlt(k); if (q !== k) exact.set(q, v); };
  for (const [k, arr] of Object.entries(G.TERM)) if (arr[li]) put(k, arr[li]);
  for (const [k, arr] of Object.entries(G.KW)) if (arr[li]) { kw[k] = arr[li]; put(k, arr[li]); }
  const U = load(`ui.${lang}.js`);
  for (const [k, v] of Object.entries(U)) {
    if (v == null) continue;
    if (/\{\d+\}/.test(k)) { pat.push([k, v]); const q = quoteAlt(k); if (q !== k) pat.push([q, v]); }
    else put(k, v);
  }
  // Unity에만 있는 화면 글(tools/unity/i18n_extra.js) — 웹 화면 글 사전 뒤에 이어 붙인 것과 같음(웹에 같은 열쇠가 있으면 웹 것)
  for (const [k, v] of Object.entries(extra(lang, G, GROUPS))) {
    if (Object.prototype.hasOwnProperty.call(U, k)) continue;
    if (/\{\d+\}/.test(k)) { pat.push([k, v]); const q = quoteAlt(k); if (q !== k) pat.push([q, v]); }
    else put(k, v);
  }
  const C = load(`cards.${lang}.js`);
  for (const id of Object.keys(C).sort()) {
    const c = CARDS[id], t = C[id];
    if (!c || !t) continue;
    if (t.n && c.name) put(c.name, t.n);
    if (t.f && c.flavor) put(c.flavor, t.f);
    if (t.k && c.kin) put(c.kin, t.k);
    if (t.t && c.text) put(c.text, t.t);
    if (t.b) brief[id] = t.b;
  }
  return { lang, kw, exact: Object.fromEntries(exact), pat, brief };
}

let bad = false;
if (!process.argv.includes("--check")) fs.mkdirSync(OUT, { recursive: true });
for (const lang of Object.keys(LANGS)) {
  const file = path.join(OUT, lang + ".json"), text = JSON.stringify(build(lang)) + "\n";
  if (process.argv.includes("--check")) {
    const cur = fs.existsSync(file) ? fs.readFileSync(file, "utf8") : "";
    if (cur !== text) { console.log(`i18n/${lang}.json이 js/i18n 사전과 다릅니다 — node tools/unity/export_i18n.js`); bad = true; }
  } else {
    fs.writeFileSync(file, text);
    console.log(`${lang}: ${(text.length / 1024).toFixed(0)} KB`);
  }
}
if (bad) process.exit(1);
