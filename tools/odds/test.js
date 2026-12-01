/* ETHERION — 확률 보기 · 관리자 상점 값 시험 (2026-12-01)   node tools/odds/test.js
   서버와 같은 규칙 문맥(server/rules.js)에 rulebook.js · odds.js를 읽어
   ① 섹션마다 HTML이 나오고 undefined · NaN이 없는가  ② 표의 확률 합이 1인가  ③ 순례는 PILGRIM.open일 때만 보이는가
   ④ 파친코 카드 등급 비율이 pachinkoRoll과 같은 셈인가  ⑤ 관리자가 정한 값이 shopPrice · 구매 · 판매(60%)에 쓰이고, 비우면 기본 값으로 돌아오는가 */
"use strict";
const fs = require("fs"), path = require("path"), vm = require("vm");
const ROOT = path.join(__dirname, "../..");
const R = require(path.join(ROOT, "server/rules.js")).load();
const run = (code, f) => vm.runInContext(code, R.ctx, { filename: f || "test" });
run("var modal = () => Promise.resolve(null); var esc = typeof esc === 'function' ? esc : (s => String(s));");
for (const f of ["js/rulebook.js", "js/odds.js"]) run(fs.readFileSync(path.join(ROOT, f), "utf8"), f);
let fail = 0, n = 0;
const ok = (c, m) => { n++; if (!c) { fail++; console.log("  ✗ " + m); } };
const near = (a, b) => Math.abs(a - b) < 1e-9;

/* ① · ③ */
const live0 = run("Odds.live()");
ok(live0.includes("pachinko") && live0.includes("lucky") && live0.includes("fuse"), "파친코 · 행운 · 승화 섹션이 보여야 함");
const open0 = run("PILGRIM.open");
ok(live0.includes("pilgrim") === !!open0, "순례 섹션은 PILGRIM.open일 때만");
run("PILGRIM.open = true");
ok(run("Odds.live()").includes("pilgrim"), "순례를 열면 순례 섹션이 보여야 함");
for (const k of run("Odds.ORDER")) {
  const h = run(`Odds.SECTIONS.${k}.html(null)`);
  ok(h && h.length > 50, `${k}: HTML이 비었음`);
  ok(!/undefined|NaN|확률표를 읽지 못했습니다/.test(h), `${k}: undefined · NaN`);
}
const full = run("Odds.html('pilgrim')");
ok(full.indexOf('data-od="pilgrim"') < full.indexOf('data-od="pachinko"'), "고른 섹션이 맨 위");
run(`PILGRIM.open = ${JSON.stringify(open0)}`);
ok(!/data-od="pilgrim"/.test(run("Odds.html()")) || open0, "닫힌 순례는 창에 없어야 함");

/* ② */
const E = run("ECON");
ok(E.pachinko.group.p + E.pachinko.faction.p + E.pachinko.card.p < 1, "파친코 당첨 합 < 1");
const G = run("PILGRIM.gamble"); ok(near(Object.values(G).reduce((a, b) => a + b, 0), 1), "순례 뽑기 등급 합 = 1");

/* ④ */
const pool = run("Odds.pachPool(null)"), by = run("Odds.poolByGrade(Odds.pachPool(null))");
ok(pool.length === run("CARD_LIST.filter(c => !c.base).length"), "로그인 없으면 모든 카드(강화 빼고)");
ok(near(Object.values(by).reduce((a, g) => a + g.share, 0), 1), "등급 비율 합 = 1");

/* ⑤ */
run("Store.data = Store.data || {}; Store.data.users = Store.data.users || {}; Store.data.shop = null; Store.save = () => {};");
const id = run("CARD_LIST.find(c => !c.base && gradeOf(c) === 'rare').id");
const base = run(`shopPrice("${id}")`);
ok(base === run("SHOP_GRADE_PRICE.rare"), "기본은 등급 값");
run(`Store.shopSet(["${id}"], { price: 1234 })`);
ok(run(`shopPrice("${id}")`) === 1234, "관리자 값이 shopPrice에");
ok(run(`shopPriceBase("${id}")`) === base, "shopPriceBase는 기본 값 그대로");
run(`Store.shopSet(["${id}"], { price: 0 })`);
ok(run(`shopPrice("${id}")`) === base, "0은 지움 → 기본 값");
run(`Store.shopSet(["${id}"], { price: 777 }); Store.shopSet(["${id}"], { max: 3 })`);
ok(run(`shopPrice("${id}")`) === 777, "다른 칸을 저장해도 값은 남음");
run(`Store.shopSet(["${id}"], { price: null })`);
ok(run(`shopPrice("${id}")`) === base, "비우면 기본 값");
ok(run(`Store.shopCfg().c["${id}"].price`) === undefined, "비우면 칸이 지워짐");
/* 구매 · 판매가 그 값을 쓰는가 */
run(`Store.shopSet(["${id}"], { price: 333 }); Store.data.stock = {};
  var U = { id: "t1", name: "t1", gold: 5000, collection: {}, owned: {}, decks: {}, ledger: [] };
  Store.data.users.t1 = U; Store.user = () => U; Store.isAdmin = () => false; Store.isGuest = () => false;`);
const buy = run(`Store.buyCard(U, "${id}", 1)`);
ok(buy && buy.ok && buy.price === 333, "구매가 관리자 값으로: " + JSON.stringify(buy));
const sell = run(`Store.sellCard(U, "${id}")`);
ok(sell && sell.ok && sell.price === Math.floor(333 * 0.6), "판매 = 관리자 값의 60%(내림): " + JSON.stringify(sell));
ok(run(`shopSellPrice(CARD_LIST.find(c => !c.base && gradeOf(c) === "common"))`) === 60, "일반 100 → 팔면 60");
ok(run("U.gold") === 5000 - 333 + 199, "지갑: 사고 판 뒤 " + run("U.gold"));

console.log(fail ? `확률 보기 · 상점 값: ${fail}/${n} 실패` : `확률 보기 · 상점 값: ${n}개 모두 통과`);
process.exit(fail ? 1 : 0);
