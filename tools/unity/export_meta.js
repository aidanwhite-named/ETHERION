/* ETHERION → Unity 상점 · 확률표 내보내기 (6단계 Task 5)   node tools/unity/export_meta.js [--check]
   서버와 같은 규칙 문맥(server/rules.js — 게임 js를 그대로 읽음)에 rulebook.js · odds.js를 더 읽어
   unity/Assets/Etherion/Resources/shopmeta.json 을 만든다(git에 넣는다 · 손으로 고치지 않는다):
     sellRate   SHOP_SELL_RATE (판매 = 상점 값 × 이 비율, 내림)
     grades     SHOP_GRADE_PRICE · SHOP_STOCK (등급별 값 · 처음 재고)
     cards      { id: [기본 값(shopPriceBase), 재고 최대(stockMax), 사고팔 수 있나(shopTradable) 1/0] } — 관리자가 정한 값 · 최대는 서버 스냅샷(shop.c)이 덮는다
     journal    수첩(js/quests.js · js/level.js): 퀘스트 · 별 자리 · 등급 · 도감 보상 · 칭호 · 업적(v 종류) · 레벨표
     trade      교역소(js/trade.js TRADE): 한쪽 카드 장수 · 조각 상한 · 올려 둘 수 · 경매 시작가 · 입찰 오름 · 한마디 길이 · 기한 · 새 모험가 제한
     fuse       합성소(js/fusion.js · economy.js): 재료 장수 · 인장 · 승화 등급 · 무게 · 운명의 구슬 · UPGRADE_OF(원래 → 강화)
     known      관리자 상점 설정이 처음 생길 때 있던 카드(Store.shopCfg().known — 서버 스냅샷에 known이 없을 때 쓰는 기본)
     rules      판 도구 칸 [규칙] — js/game.js showRules 글(TMP 서식) · emote — js/emote.js 한마디 열둘 · 다시 보낼 때까지 · 떠 있는 시간(ms)
     odds       확률 정보 창(js/odds.js)의 섹션 — [{ key, title, open, blocks: [{h}|{p, muted}|{cols, rows}] }]. 글은 TMP 서식(<b> · <color>)으로
   숫자는 게임 상수에서 읽은 그대로다(odds.js의 html을 돌려 표 · 글을 옮김). 상수를 바꾸면 이걸 다시 돌린다.
   --check: 쓰지 않고, 지금 파일과 다르면 종료 코드 1 */
"use strict";
const fs = require("fs"), path = require("path"), vm = require("vm");
const ROOT = path.join(__dirname, "../..");
const OUT = path.join(ROOT, "unity/Assets/Etherion/Resources/shopmeta.json");
const R = require(path.join(ROOT, "server/rules.js")).load();
const run = code => vm.runInContext(code, R.ctx, { filename: "export_meta" });
run("var modal = () => Promise.resolve(null); var esc = typeof esc === 'function' ? esc : (s => String(s).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;'));");
for (const f of ["js/rulebook.js", "js/odds.js"]) vm.runInContext(fs.readFileSync(path.join(ROOT, f), "utf8"), R.ctx, { filename: f });

const ent = s => s.replace(/&nbsp;/g, " ").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&amp;/g, "&");
// HTML 조각 → TMP 서식: 등급 칩 = 그 색 글, <b> 그대로, <small> = 85%, 나머지 꼬리표는 뗀다
function inline(h) {
  let s = String(h).replace(/\s+/g, " ");
  s = s.replace(/<span class="mn-grade" style="--gr:(#[0-9a-fA-F]{3,8})">(.*?)<\/span>/g, "<color=$1><b>$2</b></color>");
  s = s.replace(/<small[^>]*>/g, "<size=85%>").replace(/<\/small>/g, "</size>");
  s = s.replace(/<br\s*\/?>/g, "\n");
  s = s.replace(/<(?!\/?(b|color|size)\b)[^>]+>/g, "");
  s = s.replace(/<b [^>]*>/g, "<b>");
  return ent(s).replace(/「/g, "“").replace(/」/g, "”").trim();
}
function blocks(html) {
  const out = [], re = /<h4[^>]*>([\s\S]*?)<\/h4>|<p( class="([^"]*)")?[^>]*>([\s\S]*?)<\/p>|<table[^>]*>([\s\S]*?)<\/table>/g;
  let m;
  while ((m = re.exec(html))) {
    if (m[1] != null) out.push({ h: inline(m[1]) });
    else if (m[4] != null) { const t = inline(m[4]); if (t) out.push(/muted/.test(m[3] || "") ? { p: t, muted: true } : { p: t }); }
    else {
      const head = /<thead>([\s\S]*?)<\/thead>/.exec(m[5]), body = /<tbody>([\s\S]*?)<\/tbody>/.exec(m[5]);
      const cols = head ? [...head[1].matchAll(/<th[^>]*>([\s\S]*?)<\/th>/g)].map(x => inline(x[1])) : [];
      const rows = body ? [...body[1].matchAll(/<tr[^>]*>([\s\S]*?)<\/tr>/g)].map(r => [...r[1].matchAll(/<td[^>]*>([\s\S]*?)<\/td>/g)].map(x => inline(x[1]))) : [];
      out.push({ cols, rows });
    }
  }
  return out;
}

const meta = run(`(() => {
  const cards = {};
  for (const c of CARD_LIST) cards[c.id] = [shopPriceBase(c), stockMax(c), shopTradable(c) ? 1 : 0];
  const fuse = { cost: UPGRADE_COST, seals: UPGRADE_SEALS, from: RARE_FUSE.from, to: RARE_FUSE.to, base: RARE_FUSE.base, power: RARE_FUSE.power, adj: RARE_FUSE.adj,
    orb: { name: ORB.name, unique: ORB.unique, daily: ORB.daily }, up: UPGRADE_OF };
  const trade = { maxCards: TRADE.maxCards, maxShards: TRADE.maxShards, maxOpen: TRADE.maxOpen, minStart: TRADE.minStart, stepRate: TRADE.stepRate, stepMin: TRADE.stepMin,
    noteMax: TRADE.noteMax, durations: TRADE.durations, defDur: TRADE.defDur, newHours: TRADE.newHours, newMatches: TRADE.newMatches, livePendMs: TRADE.livePendMs };
  return { trade, fuse, sellRate: SHOP_SELL_RATE, grades: { price: SHOP_GRADE_PRICE, stock: SHOP_STOCK }, cards, known: CARD_LIST.filter(c => !c.base).map(c => c.id) };
})()`);
const pilOpen = run("typeof PILGRIM !== 'undefined' && !!PILGRIM.open");
/* 6단계 Task 8: 수첩(js/quests.js QUEST · 퀘스트 글 · 칭호 · 업적, js/level.js 레벨표). 업적의 v(u)는 함수라 quests.js 글에서 종류를 읽는다:
   AC("키") → "c:키"(서버가 세는 카운터) · 깃발 수 "flags" · 진영 수 "fac" · 도감 % "book" · 레벨 "level" · 최고 등급 "tier" */
{
  const src = fs.readFileSync(path.join(ROOT, "js/quests.js"), "utf8"), kinds = {};
  for (const m of src.matchAll(/\{ id: "(\w+)", cat:[\s\S]*?\bv: ([^\n]*?) \}/g)) {
    const v = m[2], ac = /AC\("(\w+)"\)/.exec(v);
    kinds[m[1]] = ac ? "c:" + ac[1] : /faction/.test(v) ? "fac" : /flags/.test(v) ? "flags" : /questBookPct/.test(v) ? "book" : /questLevel/.test(v) ? "level" : /questBestTier/.test(v) ? "tier" : null;
    if (!kinds[m[1]]) throw new Error("업적 " + m[1] + ": v 종류를 모름 — " + v);
  }
  meta.journal = run(`(() => {
    const q = d => ({ id: d.id, goal: d.goal, gold: d.gold, flag: !!d.flag, text: d.text({ flag: "@" }).replace("「" + "@" + "」", "{flag}").replace("@", "{flag}") });
    return { quest: QUEST, daily: QUEST_DAILY.map(q), weekly: QUEST_WEEKLY.map(q), titles: TITLES, achTier: ACH_TIER, pairDaily: typeof REWARD !== "undefined" ? REWARD.pairDaily : 5,
      ach: ACHIEVEMENTS.map(a => ({ id: a.id, cat: a.cat, tier: a.tier, name: a.name, text: a.text, goal: a.goal, gold: a.gold, title: a.title || null })),
      level: { max: LEVEL.max, table: LEVEL.table }, resetDow: PILGRIM.resetDow };
  })()`);
  for (const a of meta.journal.ach) { a.v = kinds[a.id]; if (!a.v) throw new Error("업적 " + a.id + ": v를 quests.js에서 찾지 못함"); }
  meta.journal.pilOpen = pilOpen;
}
/* 6단계 Task 12: 원정(js/expedition.js — 이어하기만) 용 · 빈 자리 · 길이 · 완주 보상, 전장의 작은 게임(js/rewards.js REWARD — 서버가 정함, js/minigames.js ARCADE_PRIZE와 같은 값) */
meta.exp = run(`(() => {
  const one = (d, group) => ({ id: d.id, name: d.name, title: d.title, el: d.el, color: ELEMENTS[d.el] ? ELEMENTS[d.el].color : "#7c7889", group: group || null, place: d.place, rule: d.rule, ruleName: d.ruleName, ruleText: d.ruleText });
  const dragons = {}; for (const k of Object.keys(DRAGONS)) dragons[k] = one(DRAGONS[k], DRAGONS[k].group);
  return { len: EXP_LEN, bonus: EXP_BONUS_GOLD, dragons, void: one(VOID_SEAT, null) };
})()`);
meta.trial = run("({ days: TRIAL.days })");   // 6단계 Task 13: 친구 초대 체험 덱 기간(js/quests.js TRIAL)
meta.arcade = run(`({ crystal: REWARD.crystal, crystalTurns: REWARD.crystalTurns, roundMs: REWARD.roundMs, maxTurns: REWARD.maxTurns })`);
/* 6단계 Task 13: 판 도구 칸 — 전투 규칙 요약(js/game.js showRules의 글 · 숫자는 게임 상수로 계산) · 이모티콘(js/emote.js EMOTES · COOL · SHOW) */
{
  const g = fs.readFileSync(path.join(ROOT, "js/game.js"), "utf8");
  const m = /function showRules\(\) \{\s*modal\(`([\s\S]*?)`, \[/.exec(g);
  if (!m) throw new Error("game.js showRules를 찾지 못함");
  const html = run("`" + m[1] + "`");
  if (/undefined|NaN/.test(html)) throw new Error("규칙 요약에 undefined · NaN");
  const title = ent(inline((/<h3>([\s\S]*?)<\/h3>/.exec(html) || [])[1] || "전투 규칙 요약")).trim();
  const items = [...html.matchAll(/<li>([\s\S]*?)<\/li>/g)].map(x => ent(inline(x[1])).trim().replace(/🔒 ?/gu, ""));   // 글꼴에 없는 자물쇠는 뗌("고정" 글이 뒤따름)
  if (items.length < 10) throw new Error("규칙 요약 항목이 너무 적음: " + items.length);
  meta.rules = { title, items };
  const e = fs.readFileSync(path.join(ROOT, "js/emote.js"), "utf8");
  const list = /const EMOTES = (\[[^\]]*\]);/.exec(e), cool = /COOL: (\d+)/.exec(e), show = /SHOW: (\d+)/.exec(e);
  if (!list || !cool || !show) throw new Error("emote.js EMOTES · COOL · SHOW를 찾지 못함");
  meta.emote = { list: JSON.parse(list[1]), cool: +cool[1], show: +show[1] };
}
run("if (typeof PILGRIM !== 'undefined') PILGRIM.open = true");   // 섹션 글은 모두 뽑아 두고, 보일지는 open으로
meta.odds = run("Odds.ORDER").map(k => {
  const html = run(`Odds.SECTIONS.${k}.html(null)`);
  if (/undefined|NaN|확률표를 읽지 못했습니다/.test(html)) throw new Error(k + ": 확률표에 undefined · NaN");
  return { key: k, title: run(`Odds.SECTIONS.${k}.t`), open: k === "pilgrim" ? pilOpen : true, blocks: blocks(html) };
});
meta.lead = "무작위로 무언가를 얻는 곳의 확률입니다. 값은 게임이 실제로 쓰는 수에서 바로 읽어 옵니다.";

const text = JSON.stringify(meta, null, 0) + "\n";
if (process.argv.includes("--check")) {
  const cur = fs.existsSync(OUT) ? fs.readFileSync(OUT, "utf8") : "";
  if (cur !== text) { console.log("shopmeta.json이 게임 상수와 다릅니다 — node tools/unity/export_meta.js"); process.exit(1); }
  console.log("shopmeta.json 같음");
} else {
  fs.writeFileSync(OUT, text);
  console.log("썼다: " + path.relative(ROOT, OUT) + " · 카드 " + Object.keys(meta.cards).length + " · 확률 섹션 " + meta.odds.length);
}
