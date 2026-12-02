/* ETHERION 정답 기록기의 경우 목록 — 무엇을 기록할지(덱 · 전장 · 시드)를 id에서 정한다.
   같은 id는 늘 같은 경우다: smoke 묶음은 all 묶음의 부분 집합이고(같은 id = 같은 줄), --limit n은 묶음마다 앞의 n개.
   카드 데이터는 wording 켠 문맥(브라우저 그대로)에서 읽는다 — 경우 목록은 wording 켬 · 끔 기록이 같이 쓴다.

   cases(D, { set, smoke, limit }) -> [경우 …]  (set = rng | fights | matches | aideck | online)
     경우마다 { kind, id, set, … } — 묶음 안에서 id 차례(JS 문자열 비교)
   dataOf(ctx) -> D(카드 데이터 · 규칙 함수 묶음)
   fillCases(D, missingCards, round) -> 덮개 채우기 판(봇 대 봇) */
"use strict";
const crypto = require("crypto");
const { mulberry32 } = require("./bot");

const MATCH_SETS = ["botbot", "botnormal", "normal", "hard"];
const MATCH_PER_PAIR = { botbot: 40, botnormal: 40, normal: 42, hard: 2 };
const FIGHT_SETS = ["vanilla", "card", "mixed"];
const FIGHT_N = { vanilla: 400, mixed: 2000 };
const AIDECK_N = 500, ONLINE_N = 500;
const PASSIVE_FLAGS = ["A2", "G3", "B2"];   // 깃발 전체에 붙는 규칙이 있는 깃발(README "깃발 고유 규칙")
const SIDE_UID0 = 7e6;                      // 전투 경우의 카드 uid는 7000001부터(시험 도구 goblin과 같음)

/* FNV-1a 32비트(UTF-8) */
function fnv(s) {
  let h = 0x811c9dc5;
  for (const b of Buffer.from(String(s), "utf8")) { h ^= b; h = Math.imul(h, 0x01000193) >>> 0; }
  return h >>> 0;
}
const rngOf = id => { const r = mulberry32(fnv(id)); return { r, int: n => Math.floor(r() * n), pick: a => a[Math.floor(r() * a.length)] }; };
const pairsOf = deck => Object.keys(deck).map(id => [id, deck[id]]);

function dataOf(V) {
  const D = V.ev(`({ CARD_LIST, CARDS, GROUP_IDS, STARTER_DECKS, HARD_DECKS, RULES, maxCopiesOf, uniqueBlock, canEquip, pinModesOf, A2_LIGHT_CAP, SPELL_OPS })`);
  const active = D.CARD_LIST;
  D.ACTIVE = active.map(c => c.id);
  D.OPS = Object.keys(D.SPELL_OPS);
  D.byGroup = {};
  for (const g of D.GROUP_IDS) D.byGroup[g] = active.filter(c => c.group === g);
  /* 능력 없는 유닛: gift · 유니크 · 스페셜 · 전설 · 토큰 · 카드 표시(pin)가 없고, 깃발 고유 규칙이 없는 깃발의 것 */
  D.vanilla = active.filter(c => c.type === "unit" && (!c.gift || !Object.keys(c.gift).length) && !c.unique && !c.special && !c.legend && !c.tok
    && !Object.keys(D.pinModesOf(c) || {}).length && !PASSIVE_FLAGS.includes(c.group));
  D.vanillaGroups = D.GROUP_IDS.filter(g => D.vanilla.some(c => c.group === g));
  D.items = active.filter(c => c.type === "item");
  /* 활성 카드가 부를 수 있는 SPELL_OPS(카드의 ops에 이름이 나오는 것) — 나머지는 덮개 채우기로도 닿지 않는다 */
  const named = new Set(); for (const c of active) for (const o of c.ops || []) named.add(o.op);
  D.reachableOps = D.OPS.filter(o => named.has(o));
  return D;
}

/* ---------- 덱 ---------- */
/* kind 0 기본 덱 · 1 정예 덱 · 2 그 깃발 카드로 무작위 50장(같은 카드 장수 · 유니크 종수 지킴) */
function deckOf(D, g, kind, rr, must) {
  if (kind === 0 && !must) return pairsOf(D.STARTER_DECKS[g]);
  if (kind === 1 && !must) return pairsOf(D.HARD_DECKS[g]);
  const deck = {}, pool = D.byGroup[g], size = D.RULES.deckSize;
  let n = 0;
  const add = c => { if (n >= size || (deck[c.id] || 0) >= D.maxCopiesOf(c) || D.uniqueBlock(deck, c.id)) return false; deck[c.id] = (deck[c.id] || 0) + 1; n++; return true; };
  for (const id of must || []) for (let k = 0; k < 4; k++) add(D.CARDS[id]);
  for (let t = 0; n < size && t < 5000; t++) add(rr.pick(pool));
  if (n < size) throw new Error(`scenarios: ${g} 덱을 ${size}장으로 채우지 못했다`);
  return pairsOf(deck);
}
const cfgOf = (name, g, cards, ai) => ({ name, group: g, cards, isAI: !!ai, ai: ai || null });

/* ---------- 판 ---------- */
function matchCase(D, set, pi, k) {
  const G = D.GROUP_IDS, g0 = G[Math.floor(pi / 9)], g1 = G[pi % 9];
  const id = `${set}-${g0}${g1}-${String(k).padStart(2, "0")}`, rr = rngOf(id);
  let c0 = deckOf(D, g0, k % 3, rr), c1 = deckOf(D, g1, (k + 1) % 3, rr);
  if (set === "botbot" && k % 5 === 4) { c0 = c0.slice().reverse(); c1 = c1.slice().reverse(); }   // R8: 덱 열쇠 차례를 뒤집어 넘긴다
  const ai = { botbot: [null, null], botnormal: [null, "normal"], normal: ["normal", "normal"], hard: [null, "hard"] }[set];
  return { kind: "match", id, set, seed: fnv(id + "|seed"), verify: true, p0: cfgOf("P0", g0, c0, ai[0]), p1: cfgOf("P1", g1, c1, ai[1]),
    bots: ai.map((a, i) => (a ? null : fnv(id + "|bot" + i))) };
}
/* smoke: [깃발 쌍 번호(p0 깃발 = GROUP_IDS[번호 / 9], p1 = [번호 % 9]), k] — 아홉 깃발이 고루 양쪽에 나오게 골랐다. k % 5 = 4인 botbot은 덱 차례가 뒤집힌다 */
const SMOKE_MATCH = { botbot: [[1, 0], [15, 1], [22, 2], [32, 3], [43, 4], [53, 5], [66, 9], [72, 14]], botnormal: [[5, 0], [19, 1], [34, 2], [38, 3], [60, 4], [79, 5]],
  normal: [[8, 0], [26, 1], [48, 2], [69, 3]], hard: [[12, 0], [74, 1]] };
function matchCases(D, set, smoke) {
  if (smoke) return SMOKE_MATCH[set].map(([pi, k]) => matchCase(D, set, pi, k));
  const out = [];
  for (let pi = 0; pi < 81; pi++) for (let k = 0; k < MATCH_PER_PAIR[set]; k++) out.push(matchCase(D, set, pi, k));
  return out;
}
/* 덮개 채우기: 아직 안 나온 카드를 깃발마다 4장씩 넣은 덱으로 봇 대 봇(덱마다 유니크 종수 제한이 있어 몇 덱으로 나눈다) */
function fillCases(D, missing, round) {
  const out = [], byG = {};
  for (const id of missing) { const g = D.CARDS[id].group; (byG[g] = byG[g] || []).push(id); }
  let k = 0;
  for (const g of D.GROUP_IDS) {
    const ids = byG[g] || [];
    const chunks = [];
    for (let i = 0; i < ids.length;) {
      const ch = [], uq = new Set();
      while (i < ids.length && ch.length < 10) { const c = D.CARDS[ids[i]]; if (c.gift && c.gift.u) { if (uq.size >= 2) break; uq.add(c.id); } ch.push(ids[i++]); }
      if (!ch.length) { chunks.push([ids[i++]]); continue; }
      chunks.push(ch);
    }
    for (const ch of chunks) for (let rep = 0; rep < 3; rep++) {
      const id = `fill-r${String(round).padStart(2, "0")}-${String(k++).padStart(4, "0")}`, rr = rngOf(id), og = rr.pick(D.GROUP_IDS);
      out.push({ kind: "match", id, set: "botbot", seed: fnv(id + "|seed"), verify: true, p0: cfgOf("P0", g, deckOf(D, g, 2, rr, ch), null),
        p1: cfgOf("P1", og, deckOf(D, og, rr.int(3), rr), null), bots: [fnv(id + "|bot0"), fnv(id + "|bot1")] });
    }
  }
  return out;
}

/* ---------- 온라인 ---------- */
function onlineCase(D, k) {
  const G = D.GROUP_IDS, id = `online-${String(k).padStart(4, "0")}`, rr = rngOf(id);
  const g0 = G[k % 9], g1 = G[Math.floor(k / 9) % 9];
  return { kind: "online", id, set: "online", key: crypto.createHash("sha256").update("etherion-oracle|" + id).digest("hex"),
    p0: cfgOf("P0", g0, deckOf(D, g0, k % 3, rr), null), p1: cfgOf("P1", g1, deckOf(D, g1, (k + 2) % 3, rr), null),
    bots: [fnv(id + "|bot0"), fnv(id + "|bot1")] };
}

/* ---------- aideck ---------- */
const SCALES = [1, 0.9, 1.05, 1.1, 0.95];
function aideckCase(D, k) {
  const G = D.GROUP_IDS, id = `aideck-${String(k).padStart(4, "0")}`, rr = rngOf(id);
  const group = G[k % 9], myGroup = G[Math.floor(k / 9) % 9];
  return { kind: "aideck", id, set: "aideck", group, myGroup, player: deckOf(D, myGroup, k % 3, rr), seed: fnv(id + "|seed"), scale: SCALES[k % SCALES.length] };
}

/* ---------- 전투 ---------- */
function mkSide(D, idx, group, cards, o) {
  const s = { idx, name: "P" + idx, life: o.life, crystals: o.crystals || [], burn: o.burn || [], reload: o.reload || 0, bonus: o.bonus || 0, group, field: [] };
  if (group === "A2") s.light = o.light || 0;   // mkPlayer처럼 천족 깃발만 [새벽빛]을 가진다
  for (const x of cards) s.field.push(x ? { uid: ++o.tu.n, id: x.id, item: x.item ? { id: x.item, coins: [] } : null } : null);
  while (s.field.length < D.RULES.slots) s.field.push(null);
  return s;
}
const vanOf = (D, g) => D.vanilla.filter(c => c.group === g);
function vanillaFight(D, k) {
  const id = `vanilla-${String(k).padStart(4, "0")}`, rr = rngOf(id), tu = { n: SIDE_UID0 };
  const sides = [0, 1].map(idx => {
    const g = rr.pick(D.vanillaGroups), n = 1 + rr.int(5), cards = [];
    for (let i = 0; i < n; i++) cards.push({ id: rr.pick(rr.r() < 0.7 ? vanOf(D, g) : D.vanilla).id });
    return mkSide(D, idx, g, cards, { life: 10 + rr.int(31), tu });
  });
  return { kind: "fight", id, set: "vanilla", seed: fnv(id + "|seed"), ai: rr.int(2), turn: 1 + rr.int(10), sides };
}
/* 활성 카드 하나 · 변형 v(0~3): 공격 / 방어 × 자리 두 가지. 공격 마법은 늘 공격, 방어 마법은 늘 방어 */
function cardFight(D, c, v) {
  const id = `card-${c.id}-${v}`, rr = rngOf(id), tu = { n: SIDE_UID0 };
  const atk = c.type === "atk" ? true : c.type === "def" ? false : v % 2 === 0;
  const own = D.vanillaGroups.includes(c.group) ? vanOf(D, c.group) : D.vanilla;
  const me = c.type === "item" ? { id: rr.pick(D.vanilla.filter(u => D.canEquip(c, u))).id, item: c.id } : { id: c.id };
  const cards = [{ id: rr.pick(own).id }, { id: rr.pick(own).id }];
  cards.splice([0, 0, 1, 2][v], 0, me);
  const og = rr.pick(D.vanillaGroups), foe = [0, 1, 2].map(() => ({ id: rr.pick(vanOf(D, og)).id }));
  const sides = [mkSide(D, 0, c.group, cards, { life: 30, tu }), mkSide(D, 1, og, foe, { life: 30, tu })];
  return { kind: "fight", id, set: "card", seed: fnv(id + "|seed"), ai: atk ? 0 : 1, turn: 3, sides };
}
function mixedFight(D, k) {
  const id = `mixed-${String(k).padStart(4, "0")}`, rr = rngOf(id), tu = { n: SIDE_UID0 };
  const ai = rr.int(2), all = D.CARD_LIST.filter(c => c.type !== "hand");
  const sides = [0, 1].map(idx => {
    const g = rr.pick(D.GROUP_IDS), n = 1 + rr.int(5), cards = [];
    const ok = c => c.type !== "item" && (c.type !== "atk" || idx === ai) && (c.type !== "def" || idx !== ai);
    const mine = D.byGroup[g].filter(c => c.type !== "hand" && ok(c)), any = all.filter(ok);
    for (let i = 0; i < n; i++) {
      const c = rr.pick(rr.r() < 0.7 ? mine : any), x = { id: c.id };
      if (c.type === "unit" && rr.r() < 0.35) { const its = D.items.filter(it => D.canEquip(it, c)); if (its.length) x.item = rr.pick(its).id; }
      cards.push(x);
    }
    const pool = D.byGroup[g];
    return mkSide(D, idx, g, cards, { life: 5 + rr.int(36), crystals: Array.from({ length: rr.int(7) }, () => rr.pick(pool).id), burn: Array.from({ length: rr.int(9) }, () => rr.pick(pool).id),
      reload: rr.int(3), bonus: rr.int(2), light: rr.int(D.A2_LIGHT_CAP + 1), tu });
  });
  return { kind: "fight", id, set: "mixed", seed: fnv(id + "|seed"), ai, turn: 1 + rr.int(15), sides };
}
function fightCases(D, set, smoke) {
  if (set === "vanilla") return Array.from({ length: smoke ? 30 : FIGHT_N.vanilla }, (_, k) => vanillaFight(D, k));
  if (set === "mixed") return Array.from({ length: smoke ? 20 : FIGHT_N.mixed }, (_, k) => mixedFight(D, k));
  const cs = D.CARD_LIST.filter(c => c.type !== "hand").map(c => c.id).sort();   // 계략 마법(hand)은 전투에 나오지 않는다
  if (!smoke) return cs.flatMap(cid => [0, 1, 2, 3].map(v => cardFight(D, D.CARDS[cid], v)));
  const step = cs.length / 50;
  return Array.from({ length: 50 }, (_, i) => cardFight(D, D.CARDS[cs[Math.floor(i * step)]], i % 4));
}

const byId = (a, b) => (a.id < b.id ? -1 : a.id > b.id ? 1 : 0);
/* set의 경우 목록(묶음 차례, 묶음 안은 id 차례) */
function cases(D, { set, smoke = false, limit = null }) {
  const cut = xs => { xs.sort(byId); return limit != null ? xs.slice(0, limit) : xs; };
  if (set === "rng") return [{ kind: "rng", id: "rng", set: "rng" }];
  if (set === "fights") return FIGHT_SETS.flatMap(s => cut(fightCases(D, s, smoke)));
  if (set === "matches") return MATCH_SETS.flatMap(s => cut(matchCases(D, s, smoke)));
  if (set === "aideck") return cut(smoke ? Array.from({ length: 20 }, (_, i) => aideckCase(D, i * 25)) : Array.from({ length: AIDECK_N }, (_, k) => aideckCase(D, k)));
  if (set === "online") return cut(smoke ? Array.from({ length: 5 }, (_, i) => onlineCase(D, i * 100)) : Array.from({ length: ONLINE_N }, (_, k) => onlineCase(D, k)));
  throw new Error("scenarios: 모르는 묶음 " + set);
}

module.exports = { cases, fillCases, dataOf, fnv, pairsOf, PASSIVE_FLAGS, MATCH_SETS, FIGHT_SETS, SIDE_UID0 };
