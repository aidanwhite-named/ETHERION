/* 웹 번역기(js/i18n.js)로 글을 바꿔 보이기 — Unity Lang이 웹과 같은지 견주는 시험(EditMode LangTests)이 부른다.
   node tools/unity/i18n_web.js <en|ja|zh> < 글.json   → 표준 출력: { out: [번역…], miss: n }
   글.json = ["한국어 글", …]. 화면(document)이 없으니 DOM 갈고리는 걸리지 않고 I18N.tr만 쓴다. */
"use strict";
const fs = require("fs"), path = require("path"), vm = require("vm");
const ROOT = path.join(__dirname, "../..");
const lang = process.argv[2];
if (!["en", "ja", "zh"].includes(lang)) { console.error("말: en | ja | zh"); process.exit(2); }
const R = require(path.join(ROOT, "server/rules.js")).load();
const ctx = vm.createContext({ console, localStorage: { getItem: k => k === "etherion.pref.lang" ? JSON.stringify(lang) : null, setItem() {} } });
ctx.CARDS = vm.runInContext("CARDS", R.ctx);
const run = (file, tail) => vm.runInContext(fs.readFileSync(path.join(ROOT, file), "utf8") + (tail || ""), ctx, { filename: file });
run("js/i18n/glossary.js", ";this.I18N_GLOSSARY = I18N_GLOSSARY;");
run(`js/i18n/ui.${lang}.js`, ";this.I18N_UI = I18N_UI;");
// Unity 보충 사전(i18n_extra.js)을 웹 화면 글 사전 뒤에 이어 붙임(웹에 없는 열쇠만) — Unity 사전과 같은 내용으로 견준다
ctx.__extra = require("./i18n_extra.js").extra(lang, vm.runInContext("I18N_GLOSSARY", ctx), vm.runInContext("GROUPS", R.ctx));
vm.runInContext("for (const k in __extra) if (!Object.prototype.hasOwnProperty.call(I18N_UI, k)) I18N_UI[k] = __extra[k];", ctx);
run(`js/i18n/cards.${lang}.js`, ";this.I18N_CARDS = I18N_CARDS;");
run("js/i18n.js", ";this.I18N = I18N;");
const input = JSON.parse(fs.readFileSync(0, "utf8"));
const out = input.map(s => ctx.I18N.tr(s));
process.stdout.write(JSON.stringify({ out, miss: ctx.I18N.miss.size }));
