/* ETHERION 메타 정답 기록기의 시나리오(서버 계획 Task 6) — 무엇을 부를지를 시나리오 id에서 정한다.
   같은 id는 늘 같은 시나리오다(smoke = 큰 묶음의 앞 40개, 같은 id = 같은 줄). 시나리오마다 규칙 문맥 · 판 문맥을 새로 읽는다(meta_record.js).

   scenarioList(n) -> [{ id, k, seed, flavor, t0 }]
     seed  = FNV-1a(id) — 규칙 문맥의 Math.random(mulberry32) 시드. 고르기(이 파일의 난수)는 seed ^ GEN_SALT로 따로 돈다.
     t0    = 시작 시각(ms, 2026-11-20 00:00 KST부터 45일 안) — 하루 · 주(수요일) · 달(시즌) 경계를 넘나들게.
     flavor = 무게를 어디에 둘지(mixed · shop · match · trade · online · notebook · admin). 모든 맛이 모든 일을 조금씩은 한다.
   runScenario(w, scn) -> 그 시나리오의 호출을 w.call로 차례로 부른다(w = meta_record.js의 세계).

   고르기는 지금 DB를 읽어(w.db — 읽기만) 그럴듯한 인자를 만들고, 일정한 몫은 일부러 틀린 인자(실패 길)로 보낸다.
   규칙이 고치는 칸을 기록기가 직접 고치지 않는다 — 꼭 필요한 바탕(오래된 계정 · 인장 · 구슬 · 순례 확인 · 은퇴 카드)은
   "$set" 줄로 남긴다(운영 DB를 읽어 온 상태 · 관리자 도구와 같은 자리, C#은 그 줄의 after를 그대로 받는다). */
"use strict";
const { mulberry32 } = require("./bot");

const N_ALL = 2000, N_SMOKE = 40;
const GEN_SALT = 0x5bd1e995;
const FLAVORS = ["mixed", "shop", "match", "trade", "online", "notebook", "admin"];
const T_BASE = Date.UTC(2026, 10, 19, 15, 0, 0);   // 2026-11-20 00:00 KST
const DAY = 86400e3, HOUR = 3600e3, MIN = 60e3;
const MAX_LINES = 90;   // 시나리오 하나의 줄 상한(넘으면 그 자리에서 끝) — smoke 크기를 묶는다

function fnv(s) {
  let h = 0x811c9dc5;
  for (const b of Buffer.from(String(s), "utf8")) { h ^= b; h = Math.imul(h, 0x01000193) >>> 0; }
  return h >>> 0;
}
function scenarioList(n) {
  const out = [];
  for (let k = 0; k < n; k++) {
    const id = "meta-" + String(k).padStart(4, "0"), seed = fnv(id), r = mulberry32((seed ^ 0x9e3779b9) >>> 0);
    const t0 = T_BASE + Math.floor(r() * 45) * DAY + Math.floor(r() * DAY);
    out.push({ id, k, seed, flavor: FLAVORS[k % FLAVORS.length], t0 });
  }
  return out;
}

/* KST 달력(이 프로세스는 TZ=Asia/Seoul — meta_record.js가 맨 위에서 정함) */
const nextMidnight = t => { const d = new Date(t); d.setHours(24, 0, 0, 0); return d.getTime(); };
const nextWednesday = t => { const d = new Date(t); d.setHours(0, 0, 0, 0); d.setDate(d.getDate() + ((3 - d.getDay() + 7) % 7 || 7)); return d.getTime(); };
const nextMonth = t => { const d = new Date(t); d.setHours(0, 0, 0, 0); d.setDate(1); d.setMonth(d.getMonth() + 1); return d.getTime(); };

const clone = x => JSON.parse(JSON.stringify(x));
const NAMES = ["모험가", "Rin", "아린", "Kai", "솔", "Mira", "도윤", "Theo", "하늘", "Juno", "별빛", "Aster"];

/* 카드 정보(규칙 문맥에서 한 번) — 고르기용 */
function cardInfo(w) {
  if (w.cache.cards) return w.cache.cards;
  const list = JSON.parse(w.ev(`JSON.stringify(Object.keys(CARDS).map(id => { const c = CARDS[id];
    return [id, c.group || null, gradeOf(c), c.base || null, !!c.retired, c.type, c.lv || 0, !!c.tok, CARD_LIST.includes(c), maxCopiesOf(c)]; }))`));
  const C = { all: {}, groups: JSON.parse(w.ev("JSON.stringify(GROUP_IDS)")), faction: JSON.parse(w.ev("JSON.stringify(Object.fromEntries(GROUP_IDS.map(g => [g, GROUPS[g].faction])))")),
    starter: JSON.parse(w.ev("JSON.stringify(STARTER_DECKS)")), retiredUp: JSON.parse(w.ev("JSON.stringify(UPGRADE_RETIRED)")),
    gone: Object.keys(JSON.parse(w.ev("JSON.stringify(goneIds())"))), dragons: JSON.parse(w.ev("JSON.stringify(Object.values(DRAGONS).map(d => ({ rule: d.rule, name: d.ruleName, text: d.ruleText, who: d.name })).concat([{ rule: VOID_SEAT.rule, name: VOID_SEAT.ruleName, text: VOID_SEAT.ruleText, who: VOID_SEAT.name }]))")),
    ach: JSON.parse(w.ev("JSON.stringify(ACHIEVEMENTS.map(a => a.id))")), titles: JSON.parse(w.ev("JSON.stringify(Object.keys(TITLES))")) };
  for (const [id, group, grade, base, retired, type, lv, tok, active, max] of list) C.all[id] = { id, group, grade, base, retired, type, lv, tok, active, max };
  const act = Object.values(C.all).filter(c => c.active);
  C.of = (g, f) => act.filter(c => c.group === g && (!f || f(c))).map(c => c.id);
  C.upgrades = act.filter(c => c.base && !c.retired).map(c => c.id);
  C.specials = act.filter(c => c.grade === "special").map(c => c.id);
  C.retired = Object.values(C.all).filter(c => c.retired).map(c => c.id);
  return (w.cache.cards = C);
}

async function runScenario(w, scn) {
  const r = mulberry32((scn.seed ^ GEN_SALT) >>> 0);
  const int = n => Math.floor(r() * n), chance = p => r() < p, pick = a => a[int(a.length)];
  const C = cardInfo(w);
  const fl = scn.flavor;
  const db = () => w.db, users = () => Object.keys(db().users), U = id => db().users[id];
  const normals = () => users().filter(id => !U(id).admin && !U(id).guest);
  const admins = () => users().filter(id => U(id).admin), guests = () => users().filter(id => U(id).guest);
  const anyUser = () => { const n = normals(); return n.length && chance(0.8) ? pick(n) : pick(users()); };
  const tradeOk = id => { const u = U(id); return u && !u.admin && !u.guest && (w.now() - (u.created || 0)) >= 24 * HOUR && (((u.stats || {}).w || 0) + ((u.stats || {}).l || 0)) >= 3; };
  const ownedGroups = id => { const u = U(id); return u.admin || u.guest ? C.groups : C.groups.filter(g => u.owned && u.owned[g]); };
  const call = spec => w.call(spec);
  const tick = ms => w.advance(ms);
  const full = () => w.lineCount() >= MAX_LINES;

  /* ---------- 사람 만들기 ---------- */
  let nameN = 0;
  const freshName = () => { let n; do n = pick(NAMES) + (++nameN); while (U(n)); return n; };
  const groupsPick = () => {   // 진영마다 하나, 1~3개 (가끔 틀린 고르기)
    const fs = [...new Set(C.groups.map(g => C.faction[g]))], out = [];
    const want = 1 + int(3);
    for (const f of fs) if (out.length < want && chance(0.8)) out.push(pick(C.groups.filter(g => C.faction[g] === f)));
    if (!out.length) out.push(pick(C.groups));
    return out;
  };
  const register = (opt = {}) => {
    const id = opt.id || freshName();
    const res = call({ fn: "Store.register", args: [id, "pw-" + int(1e6), opt.groups || groupsPick()] });
    if (res === null && opt.invite != null) {
      const inv = call({ fn: "inviteParse", args: [opt.invite] });
      if (inv) call({ fn: "Store.inviteApply", target: id, args: [inv] });
    }
    return res === null ? id : null;
  };
  const badRegister = () => {
    const ex = users()[0];
    const tries = [["a", ["B1"]], ["이름이너무길어서열여섯자를넘는모험가", ["B1"]], ["Admin", ["B1"]], ["필멸자", ["B1"]], ["손님", ["G1"]], [ex || "x1", ["B1"]],
      ["새사람", []], ["새사람", ["ZZ"]], ["새사람", ["B1", "G1", "A1", "B2"]], ["새사람", ["B1", "B2"]]];
    const [id, gs] = pick(tries);
    call({ fn: "Store.register", args: [id, chance(0.15) ? "" : "pw", gs] });
  };
  const makeAdmin = () => {
    if (chance(0.3)) call({ fn: "Store.login", args: ["admin", "wrong"] });
    if (call({ fn: "Store.login", args: ["Admin", "etherion"] }) === null) call({ fn: "$admin", target: "admin" });
  };
  const makeGuest = () => {
    const id = "필멸자·" + (int(0xffff) + 0x1000).toString(16).toUpperCase().slice(0, 4);
    if (!U(id)) call({ fn: "$guest", target: id });
  };
  const ageUser = id => {   // 오래된 계정(거래 조건) — 운영 DB에서 읽어 온 상태와 같은 자리
    call({ fn: "$set", target: id, args: [["created"], w.now() - (25 + int(500)) * HOUR] });
    if (chance(0.8)) call({ fn: "$set", target: id, args: [["stats"], { w: 1 + int(6), l: 2 + int(6) }] });
    for (let i = int(4); i > 0; i--) {   // 덱 밖에 남는 카드(거래에 걸 수 있는 장수)
      const g = pick(ownedGroups(id)), x = g && pick(C.of(g, c => !c.retired && !c.base && !c.tok && !useOf(id, c.id)));
      if (x) call({ fn: "$set", target: id, args: [["collection", x], 1 + int(2)] });
    }
  };
  const useOf = (id, x) => { const u = U(id); let n = 0; for (const k of ["decks", "drafts"]) for (const d of Object.values(u[k] || {})) if (d && d.cards) n = Math.max(n, d.cards[x] || 0); return n; };
  const spare = id => { const u = U(id); return Object.keys(u.collection || {}).filter(x => C.all[x] && u.collection[x] > useOf(id, x)); };

  /* ---------- 덱 ---------- */
  const savedDeck = (id, g) => { const u = U(id); return u.decks && u.decks[g] ? clone(u.decks[g].cards) : clone(C.starter[g]); };
  const swapOne = (id, g, cards) => {   // 같은 깃발 카드 한 장 바꾸기(가진 장수 · 최대 장수 안에서)
    const u = U(id), all = u.admin || u.guest;
    const outs = Object.keys(cards).filter(k => cards[k] > 0), x = pick(outs);
    const ins = C.of(g, c => !c.retired && !c.base && !c.tok && (cards[c.id] || 0) < Math.min(c.max, all ? c.max : ((u.collection || {})[c.id] || 0)));
    if (!x || !ins.length) return cards;
    const y = pick(ins);
    if (y === x) return cards;
    cards[x]--; if (!cards[x]) delete cards[x]; cards[y] = (cards[y] || 0) + 1;
    return cards;
  };
  const deckOps = id => {
    const gs = ownedGroups(id), g = chance(0.92) ? pick(gs) : pick(C.groups);
    const k = int(10);
    if (k < 4) {   // 덱 저장(맞음 · 틀림)
      let cards = savedDeck(id, g), name = chance(0.5) ? pick(["불꽃 덱", "", "  공백  ", "x".repeat(50)]) : undefined;
      if (chance(0.7)) cards = swapOne(id, g, cards);
      const bad = int(9);
      if (chance(0.45)) {
        const ks = Object.keys(cards);
        if (bad === 0) { const x = pick(ks); cards[x]--; if (!cards[x]) delete cards[x]; }
        else if (bad === 1) { const x = pick(ks); cards[x]++; }
        else if (bad === 2) { const o = pick(C.groups.filter(h => h !== g)); cards[pick(C.of(o))] = 1; const x = pick(ks); cards[x]--; if (!cards[x]) delete cards[x]; }
        else if (bad === 3) { const x = pick(ks); cards[x] = String(cards[x]); }
        else if (bad === 4) { const x = pick(ks); cards[x] = cards[x] + 0.5; }
        else if (bad === 5) { const own = C.of(g, c => !(U(id).collection || {})[c.id] && !c.retired && !c.base); if (own.length) { cards[pick(own)] = 1; const x = pick(ks); cards[x]--; if (!cards[x]) delete cards[x]; } }
        else if (bad === 6) { const ret = Object.values(C.all).filter(c => c.retired && c.group === g); if (ret.length) { cards[pick(ret).id] = 1; const x = pick(ks); cards[x]--; if (!cards[x]) delete cards[x]; } }
        else if (bad === 7) { const x = pick(ks); cards[x] = 9; }
        else cards.constructor = 1;
      }
      call({ fn: "Store.saveDeck", target: id, args: name === undefined ? [g, cards] : [g, cards, name] });
    } else if (k < 7) {
      let cards = savedDeck(id, g);
      if (chance(0.7)) cards = swapOne(id, g, cards);
      if (chance(0.1)) cards = { [pick(Object.keys(cards))]: "x" };
      call({ fn: "Store.setDraft", target: id, args: [g, cards, chance(0.5) ? (U(id).decks[g] || {}).name || "" : "초안"] });
    } else if (k < 8) call({ fn: "Store.clearDraft", target: id, args: [g] });
    else {
      if (chance(0.5) && U(id).decks && U(id).decks[g]) {   // 초안에 자리를 만든 뒤
        const cards = savedDeck(id, g), x = pick(Object.keys(cards)); cards[x]--; if (!cards[x]) delete cards[x];
        call({ fn: "Store.setDraft", target: id, args: [g, cards, "초안"] });
      }
      const c = chance(0.85) ? pick(C.of(g)) : pick(["ZZ-1", "constructor", pick(C.of(pick(C.groups)))]);
      call({ fn: "Store.draftAdd", target: id, args: [c, pick([1, 2, 3, "2", 0, -1, "x"])] });
    }
  };

  /* ---------- 상점 ---------- */
  const shopBuy = id => {
    const gs = ownedGroups(id), g = pick(gs);
    const k = int(12);
    let c;
    if (k < 7) c = pick(C.of(g, x => !x.base && !x.retired && x.grade !== "special"));
    else if (k === 7) c = pick(C.upgrades);
    else if (k === 8) c = pick(C.specials);
    else if (k === 9) c = pick(["ZZ-9", "__proto__", "toString"]);
    else c = pick(C.of(pick(C.groups)));
    const n = pick([1, 1, 1, 2, 3, 4, "2", "x", 0, 40]);
    const args = chance(0.3) ? [c, n, { toDeck: chance(0.7) }] : [c, n];
    call({ fn: "Store.buyCard", target: id, args });
  };
  const shopSell = id => {
    const u = U(id), col = Object.keys(u.collection || {});
    const k = int(10);
    let c;
    if (k < 6 && col.length) {   // 덱에 없는 것 먼저
      const free = col.filter(x => !Object.values(u.decks || {}).some(d => d && d.cards && d.cards[x]));
      c = pick(free.length && chance(0.7) ? free : col);
    } else if (k === 6) c = pick(C.upgrades);
    else if (k === 7) c = "ZZ-1";
    else c = pick(C.of(pick(C.groups)));
    call({ fn: "Store.sellCard", target: id, args: [c] });
  };
  const adminShop = () => {
    const a = admins()[0] || null;
    const g = pick(C.groups), ids = [];
    for (let i = 0; i < 1 + int(4); i++) ids.push(pick(C.of(g, c => !c.retired)));
    const k = int(6);
    if (k === 0) call({ fn: "Store.restock", cur: a, args: chance(0.5) ? [ids] : [] });
    else if (k <= 3) {
      const patches = [{ off: true }, { off: null }, { pub: 1 }, { from: w.now() + 2 * HOUR, until: w.now() + DAY }, { from: null, until: null }, { until: w.now() - MIN },
        { max: pick([0, 2, 7, "5"]) }, { max: null }, { price: pick([150, 0, "300", 12345678, -5]) }, { price: null }, { off: false, price: 999 }];
      call({ fn: "Store.shopSet", cur: a, args: [chance(0.2) ? ids[0] : ids.concat(chance(0.2) ? ["ZZ-1", pick(C.upgrades)] : []), pick(patches)] });
    } else call({ fn: "Store.shopStock", cur: a, args: chance(0.5) ? [ids, pick([0, 1, 3, "2", -1])] : [ids] });
  };

  /* ---------- 관리자 도구(대상 = 다른 모험가) ---------- */
  const grantOps = () => {
    const a = admins()[0] || null, t = anyUser();
    const k = int(7);
    if (k === 0) call({ fn: "Store.grantCard", target: t, cur: a, args: [chance(0.9) ? pick(C.of(pick(ownedGroups(t)))) : pick(C.of(pick(C.groups)))] });
    else if (k === 1) call({ fn: "Store.addGold", target: t, cur: a, args: [pick([100, 2500, 0, -50, 0.4, 99999, 333]), pick(["보상", "판매 시험", "거래 시험", "", "수레바퀴"])] });
    else if (k === 2) call({ fn: "Store.grantGroup", target: t, cur: a, args: [pick(C.groups)] });
    else if (k === 3) call({ fn: "Store.revokeGroup", target: t, cur: a, args: [chance(0.3) ? U(t).group : pick(C.groups)] });
    else if (k === 4) call({ fn: "Store.grantAllCards", target: t, cur: a, args: [] });
    else if (k === 5) call({ fn: "Store.grantCard", target: t, cur: a, args: [pick(C.upgrades)] });
    else call({ fn: "Store.addGold", target: t, cur: a, args: [pick([500, 1200]), "보상"] });
  };

  /* ---------- 판 ---------- */
  const open = {};   // uid → [{ id, mode, group, seed, verify, at, trial }]
  const DRAGON = () => { const d = pick(C.dragons); return Object.assign({}, d.rule, { name: d.name, text: d.text, who: d.who }); };
  const startMatch = (id, mode, extra = {}) => {
    const u = U(id), gs = ownedGroups(id);
    let group = extra.group || (u.trial && extra.trial ? u.trial.group : chance(0.9) ? pick(gs) : pick(C.groups));
    const info = { mode, group, stage: extra.stage != null ? extra.stage : (mode === "pil" ? int(3) : 0) };
    if (extra.trial) info.trial = true;
    if (chance(0.05)) info.group = "ZZ";
    const res = call({ fn: "Store.matchStart", target: id, args: [info] });
    if (res && res.ok) { (open[id] = open[id] || []).push({ id: res.id, mode, group: info.group === "ZZ" ? u.group : group, seed: res.seed, verify: res.verify, at: w.now(), trial: !!extra.trial, top: 0 }); return open[id][open[id].length - 1]; }
    return null;
  };
  const arcade = (id, m) => {
    const k = int(10);
    const elapsed = w.now() - m.at, maxRound = Math.floor(elapsed / 5000) + 1;
    let round = Math.max(1, Math.min(maxRound, 1 + int(maxRound)));
    if (k === 0) round = maxRound + 1 + int(5);     // 아직 그 라운드가 아님
    if (k === 1) round = pick([0, 81, "x", -3]);    // 틀린 라운드
    const kind = k === 2 ? "bogus" : chance(0.6) ? "slot" : "water";
    call({ fn: "Store.matchArcade", target: id, args: [k === 3 ? "nope" : m.id, kind, round] });
    if (kind === "water" && chance(0.6)) {   // 결정 키우기: 이어지는 라운드에 물
      for (let i = 1; i <= 4 && !full(); i++) { tick(5000 + int(3000)); call({ fn: "Store.matchArcade", target: id, args: [m.id, "water", (+round || 1) + i] }); }
    }
  };
  /* 사람 쪽 덱: 보통은 서버에 저장한 덱(검산 통과), 가끔 다른 덱(검산 거절) */
  const p0Cards = (id, m) => {
    const u = U(id);
    if (m.trial && u.trial && u.trial.cards) return clone(u.trial.cards);
    let cards = u.decks && u.decks[m.group] ? clone(u.decks[m.group].cards) : clone(C.starter[m.group] || C.starter.B1);
    if (m.mode === "exp") for (let i = 0; i < int(5); i++) { const x = pick(C.of(m.group, c => !c.retired && !c.base && !c.tok && (cards[c.id] || 0) < c.max)); if (x) cards[x] = (cards[x] || 0) + 1; }
    if (chance(0.06)) { const x = pick(Object.keys(cards)); cards[x]--; if (!cards[x]) delete cards[x]; }
    return cards;
  };
  const endMatch = async (id, m) => {
    const u = U(id);
    const opp = pick(C.groups);
    let p1cards = clone(C.starter[opp]);
    const bad = chance(0.08) ? int(4) : -1;
    if (bad === 0) { const x = Object.keys(p1cards)[0]; delete p1cards[x]; }                       // 덱 장수가 틀림
    if (bad === 1) { p1cards = {}; for (const c of C.of(opp, c => c.type !== "unit").slice(0, 50)) p1cards[c] = 1; }   // 짜임이 틀림
    const ai = m.mode === "exp" ? undefined : bad === 2 ? "easy" : chance(0.02) ? "hard" : "normal";
    const p0cards = p0Cards(id, m);
    const rules = m.mode === "exp" ? (bad === 3 ? { lifeTide: 9, name: "?" } : DRAGON()) : undefined;
    const g = await w.playClient({ seed: m.seed != null ? m.seed : int(4294967296), mseed: 1 + int(1e6), p0: { name: id, group: m.group, cards: p0cards, isAI: false },
      p1: { name: "AI", group: opp, cards: p1cards, isAI: true, ai: m.mode === "exp" ? undefined : ai === "easy" ? "normal" : ai }, rules: rules ? Object.assign({}, rules) : undefined });
    /* 판이 걸린 시간: 보통은 턴마다 2.5초 넘게(보상 받음), 가끔 너무 짧게 */
    const turns = g ? g.turns : 10 + int(20);
    tick(chance(0.1) ? 5000 + int(5000) : 15000 + turns * 2500 + int(120000));
    const rep = { won: g ? g.won : chance(0.5), turns, broken: g ? g.broken : [], kills: g ? g.kills : int(10),
      p0: { cards: p0cards }, p1: { group: opp, cards: p1cards, ai }, log: g ? g.log : [] };
    if (rules) rep.rules = rules;
    if (chance(0.05)) rep.turns = 999;
    const res = call({ fn: "Store.matchEnd", target: id, args: [m.id, rep] });
    open[id] = (open[id] || []).filter(x => x !== m);
    return res;
  };
  const settle = async (id, mid) => {
    const m = db().matches && db().matches[mid];
    if (!m || m.state !== "queued") { call({ fn: "Store.matchSettle", target: id, cur: id, args: [mid, { winner: 0, turn: 9, broken: [], kills: 0 }] }); return; }
    tick(500 + int(4000));
    let res = chance(0.05) ? { error: "일꾼이 멈췄습니다" } : await w.verify(clone(m.job));
    const who = chance(0.04) ? pick(users()) : id;
    call({ fn: "Store.matchSettle", target: who, cur: who, args: [mid, res] });
    if (who !== id) call({ fn: "Store.matchSettle", target: id, cur: id, args: [mid, res] });
    if (chance(0.15)) call({ fn: "Store.matchEnd", target: id, args: [mid, {}] });   // 끝난 판에 다시
  };
  const aiMatch = async id => {
    const u = U(id);
    const x = r(), mode = x < 0.65 ? "ai" : x < 0.8 ? "exp" : x < 0.92 ? "pil" : "bogus";
    const m = startMatch(id, mode, { trial: !!(u.trial && chance(0.5)) });
    if (!m) return;
    if (chance(0.1)) { call({ fn: "Store.matchEnd", target: id, args: ["nope", {}] }); }
    for (let i = int(4); i > 0 && !full(); i--) { tick(3000 + int(15000)); arcade(id, m); }
    if (chance(0.08)) return;   // 끝내지 않은 판(셋 넘게 열면 · 6시간 뒤에 지워짐)
    const res = await endMatch(id, m);
    if (res && res.pending && !full()) {
      if (chance(0.2)) await interleave();
      await settle(id, m.id);
    }
  };
  const onlineMatch = async () => {
    const ps = users().filter(x => !U(x).admin || chance(0.3));
    if (ps.length < 2) return;
    const a = pick(ps); let b = pick(ps.filter(x => x !== a));
    const ma = startMatch(a, "online"), mb = chance(0.9) ? startMatch(b, "online") : null;
    if (!ma) return;
    if (chance(0.3)) { tick(3000 + int(8000)); arcade(a, ma); }
    if (chance(0.12)) {   // 기기끼리 계산한 판(서버가 진행하지 않음) — 친선전 · 보상 없음
      tick(60000); call({ fn: "Store.matchEnd", target: a, args: [ma.id, { won: true, turns: 10, broken: [], room: { seed: 7, foe: b } }] });
      open[a] = (open[a] || []).filter(x => x !== ma);
      return;
    }
    const da = savedDeck(a, ma.group), dbk = mb ? savedDeck(b, mb.group) : clone(C.starter[pick(C.groups)]);
    const g = await w.playOnline({ seed: 1 + int(4294967290), mseed: 1 + int(1e6), p0: { name: a, group: ma.group, cards: da, isAI: true, ai: "normal" },
      p1: { name: b, group: mb ? mb.group : "B1", cards: dbk, isAI: true, ai: "normal" } });
    tick(chance(0.1) ? 4000 : 15000 + g.turn * 2500 + int(90000));
    const decks = [da, dbk];
    if (chance(0.1)) { const x = Object.keys(decks[1])[0]; decks[1] = Object.assign({}, decks[1], { [x]: (decks[1][x] || 0) + 1 }); }   // 한쪽이 저장한 덱과 다름 → 다른 쪽은 기다림(matchSweep)
    call({ fn: "Store.matchSrvEnd", cur: null, args: [{ $user: a }, { $user: b }, { winner: g.winner, turns: g.turn, broken: g.broken, kills: g.kills, decks, id: "srv-" + int(1e6) }] });
    for (const [x, m] of [[a, ma], [b, mb]]) if (m) { open[x] = (open[x] || []).filter(y => y !== m); if (chance(0.8)) call({ fn: "Store.matchEnd", target: x, args: [m.id, { won: false, turns: 1 }] }); }
  };

  /* ---------- 수레바퀴 · 순례 · 강화 · 합성 ---------- */
  const okDays = () => JSON.parse(w.ev(`JSON.stringify(pilOkDays(${w.now()}))`));
  const pilgrim = id => {
    const u = U(id), days = okDays();
    const k = int(10);
    let day = k < 6 ? days[0] : k < 8 ? days[1] : k === 8 ? "2026-1-1" : JSON.parse(w.ev(`JSON.stringify(pilDayKey(${w.now() - 3 * DAY}))`));
    if (!u.admin && !u.guest && chance(0.6)) call({ fn: "$set", target: id, args: [["pilSrv"], Object.assign({}, u.pilSrv, { days: [days[1], day].filter((x, i, a) => a.indexOf(x) === i) })] });
    call({ fn: "Store.pilgrimClaim", target: id, args: [chance(0.5) ? "gamble" : "keep", day, days] });
  };
  const upgrade = id => {
    const u = U(id);
    if (!u.admin && !u.guest && chance(0.6)) call({ fn: "$set", target: id, args: [["seals"], pick([3, 6, 2])] });
    const gs = ownedGroups(id), inDeck = x => Object.values(u.decks || {}).some(d => d && d.cards && d.cards[x]) || Object.values(u.drafts || {}).some(d => d && d.cards && d.cards[x]);
    const ups0 = C.upgrades.filter(x => gs.includes(C.all[x].group)), free = ups0.filter(x => !inDeck(C.all[x].base)), ups = free.length && chance(0.8) ? free : ups0;
    let up = chance(0.85) && ups.length ? pick(ups) : pick([pick(C.of(pick(C.groups))), "ZZ-1", pick(Object.keys(C.retiredUp))]);
    if (chance(0.6) && !u.admin && !u.guest && C.all[up] && C.all[up].base) {   // 재료 3장을 사 둔다
      const base = C.all[up].base;
      call({ fn: "Store.buyCard", target: id, args: [base, 3] });
    }
    call({ fn: "Store.upgradeCard", target: id, args: [up] });
  };
  const fuse = id => {
    const u = U(id), gs = ownedGroups(id);
    const base = chance(0.85) ? pick(C.of(pick(gs), c => c.grade === "uncommon" && !c.retired && !c.base)) : pick([pick(C.of(pick(C.groups))), "ZZ-1", pick(C.upgrades)]);
    if (!base) return;
    if (!u.admin && !u.guest && chance(0.7)) call({ fn: "Store.buyCard", target: id, args: [base, 3] });
    const orb = chance(0.3);
    if (orb && chance(0.6)) call({ fn: "$set", target: id, args: [["orbs"], 1] });
    call({ fn: "Store.fuseRare", target: id, args: orb ? [base, pick([true, 1, "orb"])] : [base] });
  };

  /* ---------- 수첩 ---------- */
  const notebook = id => {
    const u = U(id), Q = u.quests || {};
    const k = int(14);
    if (k < 2) call({ fn: "Store.questSync", target: id, args: [] });
    else if (k < 5) {
      const kind = chance(0.7) ? "daily" : chance(0.8) ? "weekly" : "monthly";
      const list = (kind === "weekly" ? Q.weekly : Q.daily) || [];
      let i = list.findIndex(q => q.done && !q.got); if (i < 0 || chance(0.3)) i = pick([0, 1, 2, 5, "1", 1.7]);
      call({ fn: "Store.questClaim", target: id, args: [kind, i] });
    } else if (k < 6) call({ fn: "Store.questReroll", target: id, args: [pick([0, 1, 2, 3, "0", 1.5])] });
    else if (k < 8) call({ fn: "Store.starClaim", target: id, args: [pick([0, 0, 1, 2, 3, 4, 5, 1.2, "0"])] });
    else if (k < 10) {
      const got = (u.ach && u.ach.got) || {};
      const easy = ["m1", "w1", "k10", "c40", "c60", "c80", "c100", "lv5", "u1", "q10", "r2", "f2"].filter(a => !got[a]);
      call({ fn: "Store.achClaim", target: id, args: [chance(0.75) && easy.length ? pick(easy) : pick(C.ach.concat(["zz", "constructor"]))] });
    } else if (k < 12) call({ fn: "Store.bookClaim", target: id, args: [chance(0.9) ? pick(ownedGroups(id)) : "ZZ", pick([40, 60, 80, 100, "40", 25, 50])] });
    else if (k < 13) call({ fn: "Store.titleSet", target: id, args: [chance(0.5) && (u.titles || []).length ? pick(u.titles) : pick(["", "hero", "collector", "flag:B1", null])] });
    else call({ fn: "Store.rankClaim", target: id, args: [] });
  };

  /* 시즌(달)이 바뀜 → 지난 시즌 보상 · 새 퀘스트 */
  const season = () => {
    w.setTime(nextMonth(w.now()) + int(3 * HOUR));
    for (const id of users()) if (chance(0.8)) call({ fn: "Store.rankClaim", target: id, args: [] });
    for (const id of normals()) if (chance(0.5)) call({ fn: "Store.titleSet", target: id, args: [pick((U(id).titles || []).concat([""]))] });
  };
  const stars = id => {   // 별을 모아 둔 계정(운영 DB 상태)
    call({ fn: "Store.questSync", target: id, args: [] });
    if (U(id).quests) { call({ fn: "$set", target: id, args: [["quests", "stars"], pick([3, 7, 12, 18, 25])] }); call({ fn: "Store.starClaim", target: id, args: [0] }); }
  };

  /* ---------- 교역 ---------- */
  const assets = (id, opt = {}) => {
    const u = U(id), sp = spare(id), col = sp.length && chance(0.85) ? sp : Object.keys(u.collection || {}).filter(x => C.all[x]);
    const cards = {};
    const n = opt.noCards ? 0 : int(3);
    for (let i = 0; i < n && col.length; i++) { const x = pick(col); if (col === sp && (cards[x] || 0) >= u.collection[x] - useOf(id, x)) continue; cards[x] = (cards[x] || 0) + 1; }
    if (chance(0.05)) cards[pick(col.length ? col : ["B1-02"])] = 7;      // 6장 넘김
    if (chance(0.05)) cards["ZZ-1"] = 1;
    const shards = opt.shards != null ? opt.shards : chance(0.5) ? pick([0, 10, 50, 120, 300, 5000]) : 0;
    return { cards, shards };
  };
  const openListings = () => Object.values((db().trade || { listings: {} }).listings || {}).filter(L => L.state === "open");
  const anyListing = () => { const all = Object.values((db().trade || { listings: {} }).listings || {}); return all.length ? pick(all) : null; };
  const trader = () => { const t = users().filter(tradeOk); return t.length && chance(0.85) ? pick(t) : anyUser(); };
  const tradeOps = () => {
    const id = trader(), k = int(20);
    if (k < 5) {   // 올리기
      const kind = chance(0.6) ? "offer" : "auction";
      const give = assets(id, { shards: kind === "auction" ? 0 : undefined });
      const want = kind === "auction" ? { cards: chance(0.3) ? { [pick(C.of(pick(C.groups)))]: 1 } : {}, shards: pick([10, 50, 5, 200]) } : assets(pick(users()), { shards: pick([0, 100]) });
      const spec = { kind, give, want, minutes: pick([60, 360, 1440, 1440, 4320, 10, 7, "60"]), note: pick(["", "급처", "  바꿔요  ", "x".repeat(80)]) };
      if (kind === "offer" && chance(0.2)) { spec.want = { cards: {}, shards: 0 }; spec.open = chance(0.7); }
      call({ fn: "TradeLocal.create", target: id, args: [spec] });
    } else if (k < 10) {   // 참여 · 입찰
      const others = openListings().filter(L => L.owner !== id), mine = openListings();
      const L = chance(0.9) ? (others.length && chance(0.85) ? pick(others) : mine.length ? pick(mine) : anyListing()) : null;
      const lid = L ? L.id : "T999";
      let a = assets(id);
      if (L && L.kind === "auction") {
        const best = L.offers.filter(o => o.state === "open").sort((x, y) => y.shards - x.shards)[0];
        const min = best ? best.shards + Math.max(10, Math.ceil(best.shards * 0.05 / 10) * 10) : L.want.shards;
        a = { cards: Object.assign({}, L.want.cards), shards: chance(0.8) ? min + int(3) * 10 : Math.max(0, min - 10) };
      } else if (L && chance(0.5)) a = { cards: Object.assign({}, L.want.cards), shards: L.want.shards };
      call({ fn: "TradeLocal.offer", target: id, args: [lid, a] });
    } else if (k < 11) {
      const withO = openListings().filter(L => L.offers.some(o => o.state === "open"));
      const L = withO.length && chance(0.7) ? pick(withO) : anyListing(); call({ fn: "TradeLocal.withdraw", target: id, args: [L ? L.id : "T0"] });
      if (L) { const o = L.offers.find(o => o.state === "open"); if (o && chance(0.8)) call({ fn: "TradeLocal.withdraw", target: o.by, args: [L.id] }); }
    } else if (k < 13) {
      const L = openListings().length ? pick(openListings()) : anyListing();
      if (!L) { call({ fn: "TradeLocal.accept", target: id, args: ["T1", "T1-1"] }); return; }
      const o = L.offers.find(o => o.state === "open");
      call({ fn: "TradeLocal.accept", target: chance(0.85) ? L.owner : id, args: [L.id, o ? (chance(0.8) ? o.id : L.id + "-9") : L.id + "-1"] });
    } else if (k < 14) { const L = openListings().length ? pick(openListings()) : anyListing(); call({ fn: "TradeLocal.cancel", target: L && chance(0.85) ? L.owner : id, args: [L ? L.id : "T0"] }); }
    else if (k < 15) { const L = openListings().length ? pick(openListings()) : anyListing(); call({ fn: "TradeLocal.forceEnd", target: chance(0.7) && admins().length ? admins()[0] : id, args: [L ? L.id : "T0"] }); }
    else if (k < 18) {
      const f = pick(["board", "board", "get", "mine", "held", "notices", "readAll"]);
      const args = f === "board" ? [pick([undefined, {}, { kind: "auction" }, { kind: "offer" }])].filter(x => x !== undefined) : f === "get" ? [(anyListing() || { id: "T0" }).id] : [];
      if (f === "get" && chance(0.2)) args[0] = "T999";
      call({ fn: "TradeLocal." + f, target: id, args });
    } else liveTrade();
  };
  /* 한 거래의 처음과 끝: 올림 → 참여 → (거둠 | 받음 | 둠) — 따로 고른 동작만으로는 열린 거래가 드물다 */
  const tradeStory = () => {
    const ts = users().filter(tradeOk); if (ts.length < 2) return tradeOps();
    const a = pick(ts), sa = spare(a); if (!sa.length) return tradeOps();
    const kind = chance(0.7) ? "offer" : "auction", x = pick(sa);
    const spec = kind === "offer" ? { kind, give: { cards: { [x]: 1 }, shards: 0 }, want: { cards: {}, shards: pick([10, 30, 60]) }, minutes: 1440, note: "" }
                                  : { kind, give: { cards: { [x]: 1 }, shards: 0 }, want: { cards: {}, shards: 10 }, minutes: 360, note: "" };
    const r1 = call({ fn: "TradeLocal.create", target: a, args: [spec] }); if (!r1 || !r1.ok) return;
    const lid = r1.listing.id;
    for (const b of ts.filter(y => y !== a).slice(0, 1 + int(2))) {
      tick(5000 + int(MIN));
      const L = db().trade.listings[lid], best = L.offers.filter(o => o.state === "open").sort((p, q) => q.shards - p.shards)[0];
      const sh = kind === "auction" ? (best ? best.shards + 10 + int(3) * 10 : 10 + int(3) * 10) : spec.want.shards;
      call({ fn: "TradeLocal.offer", target: b, args: [lid, { cards: {}, shards: sh }] });
    }
    tick(5000 + int(MIN));
    const L = db().trade.listings[lid], open = L.offers.filter(o => o.state === "open");
    const k = int(4);
    if (k === 0 && open.length && kind === "offer") call({ fn: "TradeLocal.withdraw", target: pick(open).by, args: [lid] });
    else if (k <= 1 && open.length) call({ fn: "TradeLocal.accept", target: a, args: [lid, (kind === "auction" ? open.sort((p, q) => q.shards - p.shards)[0] : pick(open)).id] });
    else if (k === 2) { w.setTime(L.ends + 1000 + int(MIN)); call({ fn: "TradeLocal.sweep", args: [] }); }
  };
  const liveTrade = () => {
    const ts = users().filter(tradeOk);
    const a = ts.length ? pick(ts) : anyUser(), tb = ts.filter(x => x !== a);
    const b = tb.length && chance(0.8) ? pick(tb) : pick(users().filter(x => x !== a).concat(["없는사람"]));
    if (chance(0.15)) call({ fn: "TradeLocal.liveResult", target: a, args: [b, "room-0"] });   // 아직 없는 방
    const key = "room-" + int(1e5);
    const give = assets(a, { shards: pick([0, 0, 40]) }), get = U(b) ? assets(b, { shards: pick([0, 30]) }) : { cards: {}, shards: 0 };
    const k = int(10);
    if (k === 0) { call({ fn: "TradeLocal.liveSettle", target: a, args: [give, get, b] }); return; }   // 열쇠 없음
    if (k === 1) { call({ fn: "TradeLocal.liveSettle", target: a, args: [{ cards: {}, shards: 0 }, { cards: {}, shards: 0 }, b, key] }); return; }
    const r1 = call({ fn: "TradeLocal.liveSettle", target: a, args: [give, get, b, key] });
    if (!r1 || !r1.ok) return;
    if (chance(0.15)) call({ fn: "TradeLocal.liveSettle", target: a, args: [give, chance(0.5) ? get : { cards: {}, shards: 1 }, b, key] });   // 같은 쪽이 다시
    if (chance(0.15)) { tick(TWO_MIN + int(60000)); call({ fn: "TradeLocal.sweep", args: [] }); return; }   // 상대가 오지 않음
    tick(1000 + int(8000));
    call({ fn: "TradeLocal.liveResult", target: a, args: [b, key] });
    const mism = chance(0.15);
    call({ fn: "TradeLocal.liveSettle", target: b, args: [mism ? { cards: {}, shards: 1 } : get, give, a, key] });
    call({ fn: "TradeLocal.liveResult", target: a, args: [b, key] });
    if (chance(0.3)) call({ fn: "TradeLocal.liveSettle", target: b, args: [get, give, a, key] });   // 끝난 거래를 다시
  };
  const TWO_MIN = 120000;

  /* ---------- 시계 작업 · 되돌림 · 초대 · 로그인 ---------- */
  const tickJob = () => {
    const L = openListings(); if (L.length && chance(0.5)) w.setTime(Math.max(w.now(), Math.min(...L.map(x => x.ends))) + 1000 + int(60000));   // 마감을 넘긴 뒤
    call({ fn: "TradeLocal.sweep", args: [] }); call({ fn: "Store.matchSweep", args: [] }); };
  const refund = () => {
    const t = anyUser(), u = U(t);
    const k = int(4);
    if (k === 0) { const up = pick(Object.keys(C.retiredUp)); call({ fn: "$set", target: t, args: [["collection", up], 1 + int(2)] }); const g = C.all[up] ? C.all[up].group : up.split("-")[0]; if (u.decks && u.decks[g] && chance(0.6)) call({ fn: "$set", target: t, args: [["decks", g, "cards", up], 1] }); }
    else if (k === 1) { const gone = pick(C.gone.filter(x => C.all[x])); call({ fn: "$set", target: t, args: [["collection", gone], 1 + int(3)] }); const g = C.all[gone].group; if (u.decks && u.decks[g] && chance(0.6)) call({ fn: "$set", target: t, args: [["decks", g, "cards", gone], 2] }); }
    else if (k === 2) {   // 40장 시절의 계정(deck50 없음)
      const g = pick(Object.keys(u.decks || {})); if (g) { const cards = clone(u.decks[g].cards); let n = Object.values(cards).reduce((s, x) => s + x, 0); for (const x of Object.keys(cards)) while (n > 40 && cards[x] > 0) { cards[x]--; n--; if (!cards[x]) delete cards[x]; } call({ fn: "$set", target: t, args: [["decks", g, "cards"], cards] }); }
      call({ fn: "$set", target: t, args: [["deck50"]] });
    } else { const x = pick(C.of(pick(C.groups))); if (u.decks) { const g = pick(Object.keys(u.decks)); if (g && C.all[x].group !== g) call({ fn: "$set", target: t, args: [["decks", g, "cards", x], 1] }); } }
    call({ fn: "Store.refundAllRetiredUpgrades", args: [] });
  };
  const invite = () => {
    const ns = normals();
    const from = ns.length ? pick(ns) : "아무개";
    const g = U(from) ? pick(ownedGroups(from)) : "B1";
    const text = pick([`INV:${from}:${g}`, `https://etherion.example/?invite=${encodeURIComponent(from)}.${g.toLowerCase()}`, `${from}.${g}`, "INV:", `INV:${from}:ZZ`, `?invite=%E0%A4%A`, `INV:없는사람:${g}`]);
    if (chance(0.7)) register({ invite: text });
    else { const inv = call({ fn: "inviteParse", args: [text] }); const t = pick(users()); if (inv) call({ fn: "Store.inviteApply", target: t, args: [inv] }); }
  };
  const loginOps = () => {
    const t = pick(users());
    const pw = U(t).pw;
    call({ fn: "Store.login", args: [pick([t, " " + t + " ", "없는이름"]), chance(0.6) && pw ? pw : "틀림"] });
  };

  /* 다른 일 하나(판 사이에 끼우기) */
  const interleave = async () => { const k = int(4); if (k === 0) deckOps(anyUser()); else if (k === 1) shopBuy(anyUser()); else if (k === 2) tradeOps(); else tickJob(); };

  /* ---------- 맛마다 무게 ---------- */
  const W = {
    mixed:    { season: 0, story: 1, deck: 3, buy: 3, sell: 2, adminShop: 1, grant: 1, ai: 3, online: 1, wheel: 2, pil: 1, upgrade: 1, fuse: 1, note: 3, trade: 3, tick: 2, refund: 1, invite: 1, login: 1, register: 1 },
    shop:     { season: 0, story: 0, deck: 4, buy: 6, sell: 4, adminShop: 3, grant: 1, ai: 1, online: 0, wheel: 1, pil: 1, upgrade: 3, fuse: 3, note: 1, trade: 1, tick: 1, refund: 2, invite: 0, login: 1, register: 1 },
    match:    { season: 0, story: 0, deck: 2, buy: 1, sell: 1, adminShop: 0, grant: 1, ai: 8, online: 2, wheel: 3, pil: 2, upgrade: 0, fuse: 0, note: 2, trade: 0, tick: 2, refund: 0, invite: 0, login: 0, register: 0 },
    trade:    { season: 0, story: 5, deck: 1, buy: 1, sell: 1, adminShop: 0, grant: 1, ai: 1, online: 0, wheel: 0, pil: 0, upgrade: 0, fuse: 0, note: 0, trade: 12, tick: 3, refund: 0, invite: 0, login: 0, register: 0 },
    online:   { season: 1, story: 0, deck: 1, buy: 1, sell: 0, adminShop: 0, grant: 0, ai: 1, online: 6, wheel: 1, pil: 0, upgrade: 0, fuse: 0, note: 3, trade: 1, tick: 2, refund: 0, invite: 1, login: 0, register: 0 },
    notebook: { season: 1, story: 0, deck: 1, buy: 1, sell: 0, adminShop: 0, grant: 3, ai: 4, online: 1, wheel: 2, pil: 2, upgrade: 2, fuse: 1, note: 8, trade: 0, tick: 1, refund: 0, invite: 1, login: 0, register: 0 },
    admin:    { season: 0, story: 1, deck: 2, buy: 2, sell: 2, adminShop: 5, grant: 5, ai: 1, online: 0, wheel: 1, pil: 2, upgrade: 1, fuse: 1, note: 1, trade: 2, tick: 1, refund: 3, invite: 1, login: 2, register: 2 }
  }[fl];
  const actions = {
    deck: () => deckOps(anyUser()), buy: () => shopBuy(anyUser()), sell: () => shopSell(anyUser()), adminShop, grant: grantOps,
    ai: () => aiMatch(anyUser()), online: onlineMatch, wheel: () => call({ fn: "Store.wheelSpin", target: anyUser(), args: [] }),
    pil: () => pilgrim(pick(users())), upgrade: () => upgrade(anyUser()), fuse: () => fuse(anyUser()), note: () => notebook(chance(0.75) ? (normals().length ? pick(normals()) : pick(users())) : pick(users())), season,
    trade: tradeOps, story: tradeStory, tick: tickJob, refund, invite, login: loginOps, register: () => chance(0.5) ? register() : badRegister()
  };
  const keys = Object.keys(W).filter(k => W[k] > 0), tot = keys.reduce((s, k) => s + W[k], 0);
  const choose = () => { let x = r() * tot; for (const k of keys) { x -= W[k]; if (x < 0) return k; } return keys[keys.length - 1]; };

  /* ---------- 시나리오 ---------- */
  call({ fn: "$init" });
  if (chance(0.3)) call({ fn: "Store.refundAllRetiredUpgrades", args: [] });
  if (fl === "admin" || fl === "trade" || chance(0.6)) makeAdmin();
  const nNormal = 2 + int(fl === "trade" || fl === "online" ? 4 : 3);
  for (let i = 0; i < nNormal; i++) { if (chance(0.15)) badRegister(); register(); tick(1000 + int(30000)); }
  if (chance(0.5)) makeGuest();
  if (fl === "trade" || (fl !== "match" && chance(0.3))) for (const id of normals().slice(0, 2 + int(3))) ageUser(id);
  if (fl === "notebook" && normals().length) {
    for (const id of normals().slice(0, 1 + int(2))) call({ fn: "Store.grantAllCards", target: id, cur: admins()[0] || null, args: [] });
    for (const id of normals()) if (chance(0.5)) stars(id);
  }
  if (fl === "notebook" || fl === "online") for (const id of normals()) if (chance(0.7)) call({ fn: "Store.questSync", target: id, args: [] });

  while (!full()) {
    /* 시계: 보통은 몇 초 ~ 몇 분, 가끔 경계를 넘는다 */
    const j = r();
    if (j < 0.03) w.setTime(nextMidnight(w.now()) + pick([-30e3, 5e3, 3 * HOUR]));
    else if (j < 0.045) w.setTime(nextWednesday(w.now()) + pick([-60e3, 10e3, 9 * HOUR]));
    else if (j < 0.055) w.setTime(nextMonth(w.now()) + pick([-60e3, 10e3, 2 * DAY]));
    else if (j < 0.075) tick(pick([HOUR, 6 * HOUR, 25 * HOUR, 7 * HOUR + 11 * MIN]));
    else tick(2000 + int(4 * MIN));
    await actions[choose()]();
  }
}

module.exports = { scenarioList, runScenario, N_ALL, N_SMOKE, MAX_LINES, fnv };
