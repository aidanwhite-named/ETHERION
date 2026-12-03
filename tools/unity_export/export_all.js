#!/usr/bin/env node
/* ETHERION → Unity 6 데이터 자동 추출기 (tools/unity_export/export_all.js)
   index.html에 등록된 실제 게임 데이터 스크립트 체인을 Node vm 샌드박스에서 그대로 실행해
   Unity 프로젝트(unity/EtherionUnity/Assets/StreamingAssets/Data/)로 정제된 JSON 번들을 내보낸다.
   원본 웹 프로젝트 파일은 일절 수정하지 않는다. */
"use strict";

const fs = require("fs");
const path = require("path");
const vm = require("vm");

const ROOT = path.resolve(__dirname, "../..");
const OUT_DIR = path.join(ROOT, "unity", "EtherionUnity", "Assets", "StreamingAssets", "Data");

function ensureDir(dir) {
  fs.mkdirSync(dir, { recursive: true });
}

function scriptChainFromIndex() {
  const html = fs.readFileSync(path.join(ROOT, "index.html"), "utf8");
  const all = [...html.matchAll(/<script[^>]*\ssrc="([^"?]+)(?:\?[^"]*)?"/g)].map(m => m[1]);
  const a = all.indexOf("js/data.js");
  const b = all.indexOf("img/cards/art_index.js");
  if (a < 0 || b < a) throw new Error("index.html에서 js/data.js ~ img/cards/art_index.js 구간을 찾지 못했습니다.");
  const extra = [
    "js/trade.js",
    "js/level.js",
    "js/quests.js",
    "js/expedition.js",
    "js/pilgrimtext.js",
    "js/bgm.js",
    "js/odds.js"
  ];
  const list = all.slice(a, b + 1);
  for (const f of extra) {
    if (all.includes(f) && !list.includes(f)) list.push(f);
  }
  return list;
}

function makeSandbox() {
  const noop = () => {};
  const makeEl = () => ({
    style: { setProperty: noop },
    dataset: {},
    classList: { add: noop, remove: noop, toggle: noop, contains: () => false },
    addEventListener: noop,
    removeEventListener: noop,
    appendChild: noop,
    insertBefore: noop,
    remove: noop,
    setAttribute: noop,
    getAttribute: () => null,
    querySelector: () => null,
    querySelectorAll: () => [],
    closest: () => null,
    getBoundingClientRect: () => ({ left: 0, top: 0, width: 100, height: 100 })
  });
  const storage = new Map();
  const sandbox = {
    console,
    Math,
    Date,
    JSON,
    Object,
    Array,
    String,
    Number,
    Boolean,
    RegExp,
    Map,
    Set,
    Error,
    parseInt,
    parseFloat,
    isNaN,
    isFinite,
    setTimeout: () => 0,
    clearTimeout: noop,
    setInterval: () => 0,
    clearInterval: noop,
    requestAnimationFrame: () => 0,
    performance: { now: () => 0 },
    matchMedia: () => ({ matches: false, addEventListener: noop }),
    addEventListener: noop,
    removeEventListener: noop,
    innerWidth: 1920,
    innerHeight: 1080,
    devicePixelRatio: 2,
    navigator: { userAgent: "EtherionUnityExporter" },
    location: { href: "http://localhost/", protocol: "http:", hash: "", search: "" },
    localStorage: {
      getItem: k => (storage.has(k) ? storage.get(k) : null),
      setItem: (k, v) => storage.set(k, String(v)),
      removeItem: k => storage.delete(k)
    },
    document: {
      readyState: "complete",
      fonts: { ready: Promise.resolve() },
      addEventListener: noop,
      querySelector: () => null,
      querySelectorAll: () => [],
      getElementById: () => null,
      createElement: makeEl,
      body: makeEl(),
      documentElement: makeEl(),
      contains: () => false
    }
  };
  sandbox.window = sandbox;
  sandbox.self = sandbox;
  sandbox.$ = () => makeEl();
  sandbox.$$ = () => [];
  sandbox.pick = arr => arr[0];
  return sandbox;
}

function htmlToTmpRichText(html) {
  if (!html) return "";
  let s = String(html);
  // 장식 SVG 제거 및 구분선 치환
  s = s.replace(/<svg[^>]*class="cr-div"[\s\S]*?<\/svg>/gi, "\n<color=#d9b46a88>────────── ◆ ──────────</color>\n");
  s = s.replace(/<svg[\s\S]*?<\/svg>/gi, "");
  // 인용문
  s = s.replace(/<blockquote[^>]*>\s*<p>([\s\S]*?)<\/p>(?:\s*<cite>([\s\S]*?)<\/cite>)?\s*<\/blockquote>/gi,
    (_, p, cite) => `\n<i><color=#e9d7a8>“${p.trim()}”</color></i>${cite ? `\n<size=85%><color=#a89c84>— ${cite.trim()}</color></size>` : ""}\n`);
  // 진영 섹션 헤더
  s = s.replace(/<header>\s*<b>([\s\S]*?)<\/b>\s*<span class="en">([\s\S]*?)<\/span>\s*<em>([\s\S]*?)<\/em>\s*<\/header>/gi,
    "\n<size=118%><b><color=#f2d58c>$1</color></b></size> <size=85%><color=#9e9589>$2 · $3</color></size>\n");
  // 목록 항목(row / flag)
  s = s.replace(/<li[^>]*>\s*(?:<i[^>]*><\/i>)?\s*<div>\s*<b>([\s\S]*?)<\/b>(?:<small>([\s\S]*?)<\/small>)?\s*<p>([\s\S]*?)<\/p>([\s\S]*?)<\/div>\s*<\/li>/gi,
    (_, b, sm, p, ex) => `\n• <b><color=#f3dfb2>${b.trim()}</color></b>${sm ? ` <size=85%><color=#b5ab99>(${sm.trim()})</color></size>` : ""}\n  ${p.trim()}${ex ? " " + ex.trim() : ""}\n`);
  s = s.replace(/<h4[^>]*>([\s\S]*?)<\/h4>/gi, "\n\n<size=115%><b><color=#e9c87a>$1</color></b></size>\n");
  s = s.replace(/<h3[^>]*>([\s\S]*?)<\/h3>/gi, "\n\n<size=122%><b><color=#f0d48a>$1</color></b></size>\n");
  s = s.replace(/<p[^>]*>([\s\S]*?)<\/p>/gi, "$1\n\n");
  s = s.replace(/<br\s*\/?>/gi, "\n");
  s = s.replace(/<em>([\s\S]*?)<\/em>/gi, "<i><color=#dfd3b8>$1</color></i>");
  s = s.replace(/<small[^>]*>([\s\S]*?)<\/small>/gi, "<size=85%><color=#a8a095>$1</color></size>");
  s = s.replace(/<span[^>]*>([\s\S]*?)<\/span>/gi, "$1");
  s = s.replace(/<\/?(?:ul|ol|section|article|div|nav|cite)[^>]*>/gi, "");
  s = s.replace(/&ldquo;|&rdquo;/g, '"').replace(/&lsquo;|&rsquo;|&#39;/g, "'")
       .replace(/&amp;/g, "&").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&nbsp;/g, " ");
  s = s.replace(/\n{3,}/g, "\n\n").trim();
  return s;
}

function loadChronicle(ctx) {
  let src = fs.readFileSync(path.join(ROOT, "js/chronicle.js"), "utf8");
  // Chronicle IIFE 내부의 CH · SEALED 데이터를 내보내기 위해 반환 직전에 노출
  src = src.replace(
    /return\s*\{\s*open,\s*close/,
    "window.__CHRONICLE_RAW = { CH, SEALED, eighthSet: v => { localStorage.setItem('etherion.kailan', JSON.stringify({ eighth: !!v })); } }; return { open, close"
  );
  vm.runInContext(src, ctx, { filename: "js/chronicle.js" });
  const raw = ctx.__CHRONICLE_RAW;
  if (!raw) throw new Error("Chronicle 데이터 추출 실패");

  raw.eighthSet(false);
  const chaptersBase = raw.CH.map(c => {
    const html = typeof c.body === "function" ? c.body() : String(c.body || "");
    return {
      id: c.id,
      num: c.n,
      en: c.en || "",
      title: c.t,
      richText: htmlToTmpRichText(html)
    };
  });
  raw.eighthSet(true);
  const chaptersEighth = raw.CH.map(c => {
    const html = typeof c.body === "function" ? c.body() : String(c.body || "");
    return { id: c.id, richText: htmlToTmpRichText(html) };
  });
  const eighthMap = new Map(chaptersEighth.map(x => [x.id, x.richText]));
  for (const ch of chaptersBase) {
    const eText = eighthMap.get(ch.id);
    ch.richTextEighth = eText && eText !== ch.richText ? eText : "";
  }
  const sealed = (raw.SEALED || []).map(s => ({
    id: s.id,
    num: s.n,
    en: s.en || "",
    tease: s.tease || ""
  }));
  return { chapters: chaptersBase, sealed };
}

function loadKailan(ctx) {
  let src = fs.readFileSync(path.join(ROOT, "js/kailan.js"), "utf8");
  vm.runInContext(src, ctx, { filename: "js/kailan.js" });
  const K = vm.runInContext("Kailan", ctx);
  return {
    width: 1200,
    height: 900,
    baseMap: "Art/ui/map/kailan_base.jpg",
    baseMapMobile: "Art/ui/map/kailan_base_m.jpg",
    places: (K && K.places ? K.places : []).map(p => ({
      id: p.id,
      type: p.t || "point",
      factionColorKey: p.f || "neutral",
      x: p.x,
      y: p.y,
      rot: p.rot || 0,
      labelOffset: p.lab || null,
      name: p.n,
      kind: p.k || "",
      desc: p.d || "",
      facts: p.facts || [],
      group: p.g || "",
      faction: p.fac || "",
      keywords: p.kw || [],
      element: p.el || ""
    }))
  };
}

function loadI18nBundle() {
  const ctx = vm.createContext(makeSandbox());
  vm.runInContext(fs.readFileSync(path.join(ROOT, "js/i18n/glossary.js"), "utf8"), ctx, { filename: "glossary.js" });
  const glossary = vm.runInContext("I18N_GLOSSARY", ctx);

  const langs = {};
  for (const code of ["en", "ja", "zh"]) {
    const lctx = vm.createContext(makeSandbox());
    vm.runInContext(fs.readFileSync(path.join(ROOT, `js/i18n/ui.${code}.js`), "utf8"), lctx, { filename: `ui.${code}.js` });
    vm.runInContext(fs.readFileSync(path.join(ROOT, `js/i18n/cards.${code}.js`), "utf8"), lctx, { filename: `cards.${code}.js` });
    langs[code] = {
      ui: vm.runInContext("I18N_UI", lctx),
      cards: vm.runInContext("I18N_CARDS", lctx)
    };
  }
  return { glossary, langs };
}

function main() {
  ensureDir(OUT_DIR);
  const sandbox = makeSandbox();
  const ctx = vm.createContext(sandbox);

  const files = scriptChainFromIndex();
  for (const f of files) {
    const full = path.join(ROOT, f);
    if (!fs.existsSync(full)) {
      console.warn("[건너뜀] 파일 없음:", f);
      continue;
    }
    vm.runInContext(fs.readFileSync(full, "utf8"), ctx, { filename: f });
  }

  // 전역 상수/함수 추출
  const G = vm.runInContext(`({
    RULES, FACTIONS, GROUPS, GROUP_IDS, ELEMENTS, TYPES,
    GRADES, GRADE_IDS, DECK_GRADE_PT,
    CARDS, CARD_LIST, STARTER_DECKS,
    HARD_DECKS: typeof HARD_DECKS !== "undefined" ? HARD_DECKS : {},
    RARE_AURA: typeof RARE_AURA !== "undefined" ? RARE_AURA : {},
    ELF_BOW_UNITS: typeof ELF_BOW_UNITS !== "undefined" ? ELF_BOW_UNITS : {},
    DECK_LISTS: typeof DECK_LISTS !== "undefined" ? DECK_LISTS : {},
    ITEM_KW: typeof ITEM_KW !== "undefined" ? ITEM_KW : {},
    ABIL_CAP: typeof ABIL_CAP !== "undefined" ? ABIL_CAP : null,
    KINDS: typeof KINDS !== "undefined" ? KINDS : {},
    ECON, SHOP_GRADE_PRICE, SHOP_VALUE, SHOP_STOCK, SHOP_SELL_RATE,
    RARE_FUSE: typeof RARE_FUSE !== "undefined" ? RARE_FUSE : null,
    ORB: typeof ORB !== "undefined" ? ORB : null,
    LEVEL: typeof LEVEL !== "undefined" ? { max: LEVEL.max, table: LEVEL.table } : null,
    PILGRIM: typeof PILGRIM !== "undefined" ? PILGRIM : null,
    PILGRIM_TEXT: typeof PILGRIM_TEXT !== "undefined" ? PILGRIM_TEXT : null,
    DRAGONS: typeof DRAGONS !== "undefined" ? DRAGONS : [],
    QUEST: typeof QUEST !== "undefined" ? QUEST : null,
    QUEST_DAILY: typeof QUEST_DAILY !== "undefined" ? QUEST_DAILY : [],
    QUEST_WEEKLY: typeof QUEST_WEEKLY !== "undefined" ? QUEST_WEEKLY : [],
    ACHIEVEMENTS: typeof ACHIEVEMENTS !== "undefined" ? ACHIEVEMENTS : [],
    TITLES: typeof TITLES !== "undefined" ? TITLES : {},
    BGM_TRACKS: typeof BGM !== "undefined" ? BGM.tracks : {},
    ART_INDEX: window.ART_INDEX || {},
    SFX_KEYS: window.SFX_KEYS || [],
    gradeOf, cardScore, maxCopiesOf, shopPriceBase, shopSellPrice, shopTradable, cardPrice
  })`, ctx);

  const sfxSet = new Set(G.SFX_KEYS);
  const poolSet = new Set(G.CARD_LIST.map(x => x.id));
  const cards = Object.values(G.CARDS).map(c => {
    const id = c.id;
    const sfx = [];
    for (const suffix of ["atk", "def", "cast", "equip"]) {
      const k = `${id}.${suffix}`;
      if (sfxSet.has(k)) sfx.push(k);
    }
    const isToken = !!c.tok || /^T[KS]-/.test(c.id);
    return {
      id: c.id,
      type: c.type,               // unit | atk | def | any | hand | item
      name: c.name,
      group: c.group,             // B1..A3
      faction: c.faction,         // brass | verdant | arcane
      el: c.el,
      grade: G.gradeOf(c),
      lv: c.lv || 1,
      up: c.up || 0,
      a: c.a || 0,
      d: c.d || 0,
      h: c.h || 0,
      co: (c.co || []).map(x => Array.isArray(x) ? ({ st: x[0], n: x[1], v: x[2] }) : x),
      cl: c.cl || "",             // 유닛 클래스
      cls: c.cls || [],           // 아이템 장착 가능 클래스
      anyItem: !!c.anyItem,
      kin: c.kin || "",
      special: !!c.special,
      unique: !!c.unique,
      retired: !!c.retired,
      token: isToken,
      inPool: poolSet.has(id) && !isToken && !c.retired,
      still: !!c.still,           // 공격/반격하지 않는 소환물(화약통·뿌리·묘목)
      baseId: c.base || "",       // 강화 카드일 경우 원본 카드 ID
      limit: G.maxCopiesOf(c),
      score: G.cardScore(c),
      shopPrice: G.shopPriceBase(c),
      sellPrice: G.shopSellPrice(c),
      combatValue: G.cardPrice(c),
      tradable: !isToken && !!G.shopTradable(c),
      lock: c.lock || null,
      pin: c.pin || null,
      gift: c.gift || null,       // 유닛 타고난 능력
      item: c.item || null,       // 아이템 능력 객체
      ops: c.ops || null,         // 마법 효과 연산 목록
      hc: c.hc || null,           // 계략/핸드 저주 연산
      cost: c.cost || null,       // 생명 대가 등
      gain: c.gain || null,
      comeback: !!c.comeback,
      opening: !!c.opening,
      text: c.text || "",
      flavor: c.flavor || "",
      art: G.ART_INDEX[id] ? `Art/cards/${G.ART_INDEX[id]}` : "",
      sfx
    };
  });

  // 퀘스트 및 업적 선언형 직렬화
  const serializeQuest = q => ({
    id: q.id,
    weight: q.w || 1,
    goal: q.goal || 1,
    gold: q.gold || 0,
    needsFlag: !!q.flag,
    disabled: q.id === "wheel" || q.id === "online" || q.id === "w_online",
    sampleText: typeof q.text === "function" ? q.text({ flag: "B1" }) : String(q.text || "")
  });

  const achievements = G.ACHIEVEMENTS.map(a => ({
    id: a.id,
    cat: a.cat || "",
    tier: a.tier || 1,
    name: a.name,
    text: a.text,
    goal: a.goal || 1,
    gold: a.gold || 0,
    title: a.title || ""
  }));

  const chronicle = loadChronicle(ctx);
  const kailan = loadKailan(ctx);
  const i18n = loadI18nBundle();

  // JSON 파일 저장
  const writeJson = (name, obj) => {
    const p = path.join(OUT_DIR, name);
    fs.writeFileSync(p, JSON.stringify(obj, null, 2), "utf8");
    const kb = (fs.statSync(p).size / 1024).toFixed(1);
    console.log(`  ✔ ${name.padEnd(22)} (${kb} KB)`);
  };

  console.log("=== ETHERION → Unity 데이터 추출 시작 ===");
  writeJson("rules.json", {
    rules: G.RULES,
    factions: G.FACTIONS,
    groups: G.GROUPS,
    groupIds: G.GROUP_IDS,
    elements: G.ELEMENTS,
    types: G.TYPES,
    grades: G.GRADES,
    gradeIds: G.GRADE_IDS,
    deckGradePt: G.DECK_GRADE_PT,
    itemKeywords: G.ITEM_KW,
    abilCap: G.ABIL_CAP,
    kinds: G.KINDS,
    econ: G.ECON,
    shopGradePrice: G.SHOP_GRADE_PRICE,
    shopValue: G.SHOP_VALUE,
    shopStock: G.SHOP_STOCK,
    shopSellRate: G.SHOP_SELL_RATE,
    rareFuse: G.RARE_FUSE,
    orb: G.ORB,
    level: G.LEVEL,
    pilgrim: G.PILGRIM,
    rareAura: G.RARE_AURA,
    elfBowUnits: G.ELF_BOW_UNITS
  });

  writeJson("cards.json", { count: cards.length, cards });
  writeJson("decks.json", {
    starterDecks: G.STARTER_DECKS,
    hardDecks: G.HARD_DECKS,
    deckLists: G.DECK_LISTS,
    dragons: G.DRAGONS
  });
  writeJson("quests.json", {
    config: G.QUEST,
    daily: G.QUEST_DAILY.map(serializeQuest),
    weekly: G.QUEST_WEEKLY.map(serializeQuest),
    achievements,
    titles: G.TITLES
  });
  writeJson("world.json", {
    pilgrimText: G.PILGRIM_TEXT,
    kailan,
    chronicle
  });
  writeJson("audio_manifest.json", {
    bgm: G.BGM_TRACKS,
    sfxKeys: G.SFX_KEYS
  });
  writeJson("i18n_glossary.json", i18n.glossary);
  for (const code of ["en", "ja", "zh"]) {
    writeJson(`i18n_${code}.json`, i18n.langs[code]);
  }
  console.log(`=== 완료: 카드 총 ${cards.length}장, 지명 ${kailan.places.length}곳, 연대기 ${chronicle.chapters.length}장 추출됨 ===`);
}

main();
