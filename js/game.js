/* ETHERION — 대전 흐름, 전장 화면, 컴퓨터 인공지능
   - 생명·덱 50(v3.56, 예전 40), 시작 핸드 6장(생명 44). 매 턴 두 플레이어 모두 6장까지 보충(뽑은 장수만큼, 최소 1 생명 감소)
   - 공격 준비 → 방어 준비 → 전투 → 정리
   - 에테르 = 결정 수(2026-11-22 시작 0 — 위대한 정수 1을 없앰, 첫 턴부터 결정화 1장 · 결정 최대 13). 결정화한 카드는 소각장으로(v3.19.2). 결정화는 턴마다 1장씩 쌓이는 한도 안에서(안 쓰면 다음 턴으로 넘어감), 결정 최대 12(v3.64). Lv N 카드 비용은 에테르 N (규칙 문서 6)
   - 유지비: 레벨 아이콘 중 빈 칸(하늘빛 테두리)의 수, 최대 레벨 − 1. 소환할 때는 레벨만큼 내고, 살아남으면 다음 턴부터 에테르가 유지비만큼 빠진다.
     준비를 마칠 때 에테르가 모자라면 유지비가 큰 유닛부터 소각된다. 유지비는 턴 시작에 낸다 — 그 턴에 유닛이 사라져도 돌아오지 않는다(2026-11-29, upkeepDue)
   - 아이템: 공격·방어 준비 때 전장의 내 유닛 하나에 장착 (유닛 하나에 하나)
   - 마법은 뒷면으로 놓여 상대에게 보이지 않는다 (v3.11: 준비 단계에서만. 전투가 시작되면 앞면으로 보인다)
   - 직접 공격을 받으면 다음 턴 에테르 +1 (일시). 결정은 깨지지 않는다
   - 생명 0 또는 덱 0이면 패배. 양쪽 동시면 다음 턴에 공격하는 쪽이 패배 (문서 06) */
"use strict";

let G = null;
let UID = 0;
const AI_NOISE = 0.9;      // 컴퓨터 판단의 흔들림. '보통' 수준
const AI_THRESHOLD = 0.8;  // 이 값보다 낮은 수는 두지 않음
const PACE = 1.75;         // 전투 한 수의 기본 길이 배율 (엔진이 적은 ms × PACE). 배속(×0.5~×3)은 그 위에 곱한다
const SPEEDS = [0.5, 1, 1.5, 2, 3];
const Prefs = {
  get(k, d) { try { const v = localStorage.getItem("etherion.pref." + k); return v == null ? d : JSON.parse(v); } catch (e) { return d; } },
  set(k, v) { try { localStorage.setItem("etherion.pref." + k, JSON.stringify(v)); } catch (e) {} }
};

const opp = p => G.players[1 - p.idx];
const T = ms => (G && G.speed === 0) ? Promise.resolve() : wait(ms / (G ? G.speed : 1));
/* 손맛 (js/feel.js). 균형 도구처럼 feel.js 없이 돌 때는 기본값과 무음 */
const FT = typeof FEEL !== "undefined" ? FEEL.t : { press: 70, pick: 140, place: 350, riseK: 1.8, move: 260, handMove: 300, swap: 300, draw: 480, drawGap: 95, away: 460, back: 300, select: 220, hitStop: 65 };
const sfx = (name, v) => { if (typeof FEEL !== "undefined" && G && !G.cfg.headless && G.speed !== 0) FEEL.play(name, v); };
/* v3.7.1 공격 소리: 친 유닛의 클래스·단체·이름·무기 아이템으로 종류를 정한다(찢기·베기·때리기 … — js/feel.js ATK_SND).
   snipe = [사격]: 몸으로 치는 종류면 날아가는 찌르기 소리로 바꾼다 */
const atkKindOf = (uid, snipe) => {
  const it = G && G.reg && G.reg[uid]; if (!it || typeof FEEL === "undefined" || !FEEL.atkKind) return "punch";
  const k = FEEL.atkKind(C(it), it.item ? CARDS[it.item.id] : null);
  // v3.62.1 ATK_SND는 v3.61.0에 feel.js에서 빠졌다 — 없으면 건너뛴다 (예전에는 [사격] 연출에서 오류가 나 전투 재생이 멈췄다)
  const ranged = typeof ATK_SND !== "undefined" && ATK_SND.RANGED ? ATK_SND.RANGED : [];
  return snipe && !ranged.includes(k) ? "pierce" : k;
};
const atkSfx = (uid, phase, v, kind) => {
  if (typeof FEEL === "undefined" || !FEEL.atk || !G || G.cfg.headless || G.speed === 0) return;
  const it = G.reg && G.reg[uid];
  FEEL.atk(kind || atkKindOf(uid), phase, v, it ? C(it).lv : 3, it ? it.id : null);
};
/* 2026-11-15 맞붙는 순간 능력 소리 (떠오르는 글자가 없는 능력): [마력 공격](방어가 있는 상대를 칠 때) · 반격 때 [방패 반격]. (2026-11-22 [요격]을 걷어내 그 소리 "intercept"는 쓰지 않음)
   abilOf는 엔진 것 — 재생 중인 판의 카드 상태로 본다. 카드 소리 뒤에 살짝 늦게 겹친다 */
const abilSfx = (actUid, tgtUid, counter) => {
  if (typeof abilOf !== "function" || !G || G.cfg.headless || G.speed === 0) return;
  const a = G.reg && G.reg[actUid], t = G.reg && G.reg[tgtUid];
  if (!a || !a.t) return;
  let ab; try { ab = abilOf(a); } catch (e) { return; }
  const k = counter && ab.bash ? "shield_bash" : !counter && ab.arcane > 0 && t && t.t && t.t.d > 0 ? "arcane" : null;
  if (k) setTimeout(() => sfx(k, 0.75), 110);
};
/* 2026-11-15 카드마다 다른 효과음 (audio/sfx/<카드ID>.atk · def · cast · equip, js/feel.js FEEL.card). 그 카드 소리가 없으면 fb */
const cardSfx = (uid, part, v, fb, rate) => {
  if (typeof FEEL === "undefined" || !FEEL.card || !G || G.cfg.headless || G.speed === 0) return;
  const it = G.reg && G.reg[uid];
  FEEL.card(it ? it.id : null, part, v, fb, rate);
};

/* v3.10 온라인 대전: 두 기기가 같은 시드로 같은 계산을 한다(js/online.js). 판의 결과를 바꾸는 난수는 모두 GRand · shuffleG를 쓴다.
   화면 연출의 흔들림은 Math.random 그대로(기기마다 달라도 됨) */
const GRand = () => (G && G.rand ? G.rand() : Math.random());
/* v3.40 서버가 검산하는 판(cfg.verify, js/rewards.js · server/replay.js): 코인 다시 던지기의 결과는 판 시드 · 턴 · 코인 자리로 정한다(서버가 같은 값을 다시 낸다).
   사람 쪽(0번)이 둔 수는 G.vlog에 남는다: act(행동) · mull(멀리건) · ready(준비 완료) · coin(코인 다시 던지기, 양쪽). 서버는 cfg.replay로 이 기록을 그대로 둔다 */
function reflipRand(n, uid, idx) {
  if (!G || !G.cfg || !(G.cfg.verify || G.cfg.keepLog || G.cfg.replayView) || G.cfg.seed == null) return Math.random();   // 2026-12-01 기록을 남기는 컴퓨터 판(keepLog)도 — 이어하기 · 다시보기가 같은 코인을 다시 낸다
  const h = (G.cfg.seed ^ Math.imul(G.turn + 1, 2654435761) ^ Math.imul(n + 7, 40503) ^ Math.imul(uid + 13, 69069) ^ Math.imul(idx + 3, 1103515245)) >>> 0;
  return mulberry32(h)();
}
const vrec = e => { if (G && G.vlog) G.vlog.push(e); };
function shuffleG(a) { for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(GRand() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; } return a; }
const isOnline = () => !!(G && G.online);
const isRemote = p => !!(G && G.online && p && p.idx !== G.me);

function mkInst(id) { const it = { uid: ++UID, id }; if (G && G.reg) G.reg[it.uid] = it; return it; }
function mkPlayer(idx, cfg) {
  const deck = [];
  for (const id in cfg.cards) for (let i = 0; i < cfg.cards[id]; i++) deck.push(id);
  shuffleG(deck);
  const group = cfg.group || null;
  return { idx, name: cfg.name, group, faction: group ? GROUPS[group].faction : cfg.faction, isAI: !!cfg.isAI, ai: cfg.isAI ? (cfg.ai || "normal") : null, deck, hand: [], field: Array(RULES.slots).fill(null),
    burn: [], fell: [], crystals: [], life: RULES.startLife, made: 0, crysBank: RULES.crystalsPerTurn /* 2026-11-22 첫 턴부터 1장 결정화(예전 0 — 2턴부터). 시작 에테르가 0이라 첫 턴에 결정화해야 카드를 낸다 */, spent: 0, reload: 0, reloadNow: 0, bonus: 0, bonusNow: 0, rec: recOf(cfg.rec), ...(group === "A2" ? { light: 0 } : {}) };   // 2026-11-22 천족(솔란테의 새벽) 깃발은 판 처음부터 [새벽빛]이 모인다(전: 인내의 기도로 켬)
}
/* v3.47 깃발 명판의 전적 {w, l}: 화면에만 쓰는 값(판 결과 · 무작위와 상관없음). 이상한 값이면 없음 */
function recOf(r) {
  if (!r || typeof r !== "object") return null;
  const w = Math.floor(+r.w), l = Math.floor(+r.l);
  return w >= 0 && l >= 0 && w < 1e9 && l < 1e9 ? { w, l } : null;
}

/* ---------- 에테르 ---------- */
function upkeepOf(p) { return p.field.filter(it => isUnit(it) && it.summoned < G.turn).reduce((s, it) => s + uUpkeepOf(it), 0); }
function etherTotal(p) { return RULES.essence + p.crystals.length + (p.bonusNow || 0); }
/* 2026-11-29 유지비는 턴 시작에 낸다: 그 턴에 유닛이 사라져도(쓰러짐 · 소각 · 빼앗김) 낸 몫은 돌아오지 않는다(p.upkeepNow = 턴 시작에 센 값).
   사라진 유닛의 몫은 낼 수 있는 만큼만 낸 것으로 친다 — 에테르가 모자라 못 낸 몫은 빚으로 남지 않는다(에테르가 0 위로 돌아오지는 않음).
   턴 중에 늘어난 유지비(낙인 · 빼앗아 온 유닛)는 그대로 더 낸다 */
function upkeepDue(p) {
  const live = upkeepOf(p), gone = Math.max(0, (p.upkeepNow || 0) - live);
  return live + Math.min(gone, Math.max(0, etherTotal(p) - p.reloadNow - p.spent - live));
}
function ether(p) { return etherTotal(p) - p.reloadNow - upkeepDue(p) - p.spent; }
/* v1.8 라운드: 공격 턴과 방어 턴이 한 번씩 지나가면 한 라운드 (두 플레이어가 한 번씩 공격) */
const roundOf = t => Math.ceil(t / 2);
const roundStep = t => ((t - 1) % 2) + 1;   // 이 라운드의 몇 번째 턴인가 (1 또는 2)
function role(p) { return p.idx === G.attacker ? "atk" : "def"; }
function prepIdx() { return G.phase === "atkPrep" ? G.attacker : G.phase === "defPrep" ? 1 - G.attacker : -1; }

function log(text, cls) { G.log.push({ text, cls: cls || "" }); if (G.log.length > 5000) G.log.shift(); if (typeof BLog !== "undefined") BLog.line(text, cls); }   // v3.20.1 개발용 전투 로그 (js/battlelog.js)

/* ---------- 행동 ---------- */
/* 비용: 레벨. 판 규칙(원정의 용 페로스)이 있으면 아이템은 0 */
function costOf(c) { return c.type === "item" && G && G.rules && G.rules.freeItem ? 0 : cardCost(c); }
function equipHosts(p, c) { return p.field.map((it, s) => ({ it, s })).filter(x => isUnit(x.it) && !x.it.item && canEquip(c, C(x.it))); }
function canPlay(p, c) {
  if (prepIdx() !== p.idx) return "지금은 카드를 낼 수 없습니다.";
  const r = role(p);
  if (c.type === "atk" && r !== "atk") return "공격 마법은 내 공격 턴에만 쓸 수 있습니다.";
  if (c.type === "def" && r !== "def") return "방어 마법은 내 방어 턴에만 쓸 수 있습니다.";
  if (G.rules && G.rules.noSpell && c.type !== "unit" && c.type !== "item") return "이 땅에서는 마법이 지워집니다. (판 규칙 · 오블리온)";
  const cost = costOf(c), e = ether(p);
  if (cost > e) return `에테르가 부족합니다. (필요 ${cost}, 남은 에테르 ${Math.max(0, e)})` + (crysOpen(p) && p.hand.length > 1 ? " 다른 카드 1장을 결정화하면 에테르 +1." : "");   // 2026-11-22 처음 하는 사람에게 길을 알려 준다

  if (c.type === "item") { if (!equipHosts(p, c).length) return `장착할 유닛이 없습니다. (${classTagText(c).replace(/[\[\]]/g, "")} · 아이템이 없는 내 유닛)`; return null; }
  if (c.cost && c.cost.life && p.life < c.cost.life) return "대가로 낼 생명이 부족합니다.";
  if (c.type === "hand") return null;   // 계략 마법: 칸 없이 바로 발동
  if (!p.field.includes(null)) return "빈 전장이 없습니다.";
  if (c.cost && c.cost.life && p.life < c.cost.life) return "대가로 낼 생명이 부족합니다.";
  return null;
}
function draw(p, n, free) {
  let k = 0;
  for (let i = 0; i < n; i++) { if (!p.deck.length) break; p.hand.push(mkInst(p.deck.pop())); k++; }
  if (!free) p.life -= k;
  return k;
}
function refill(p) {
  const need = Math.max(0, ((G.rules && G.rules.handSize) || RULES.handSize) - p.hand.length);
  const k = draw(p, need, true);
  const loss = Math.max(1, k);
  if (k > 0 && G.cfg && !G.cfg.headless && G.speed !== 0) LIFE_SHOW[p.idx] = { g: G, v: p.life, on: false };   // v3.62.1 화면만: 뽑힌 카드가 한 장씩 앉을 때 생명이 1씩 준다 (lifeTicks)
  p.life -= loss;
  log(`${p.name}: ${k}장 보충 · 생명 −${loss}`, "sys");
}
/* 2026-11-15 레어 오라를 준비 단계에도 센다(전장이 바뀔 때마다). 예전엔 전투가 시작될 때만 세서, 턴이 시작되면(resetTurn) 지워진 채
   준비하는 동안 카드 숫자 · 표시에 오라가 없었다. 화면이 아니라 판 상태를 고치는 곳(act*)에서 불러 서버 검산 · 컴퓨터도 같은 값을 본다 */
function prepAura() { if (G && typeof rareAuraSync === "function") rareAuraSync({ P: G.players }, true); }
function actPlace(p, uid, slot) {
  const i = p.hand.findIndex(x => x.uid === uid); if (i < 0) return false;
  const it = p.hand[i], c = C(it);
  if (c.type === "item") return false;
  const why = canPlay(p, c); if (why) { if (!p.isAI) toast(why, "warn"); return false; }
  if (c.type === "hand") { const r = castHand(p, i); prepAura(); return r; }
  // v3.62 전장은 늘 왼쪽부터 빈틈없이 찬다: 새 카드는 맨 왼쪽 빈 칸(= 마지막 카드 바로 다음)에 놓인다.
  // slot이 그보다 앞이면 그 자리에 끼워 넣고 뒤 카드가 한 칸씩 밀린다(컴퓨터가 마법을 유닛 사이에 둘 때). 빈 칸 너머는 고를 수 없다
  packField(p);
  const free = p.field.indexOf(null);
  if (free < 0) return false;
  p.hand.splice(i, 1);
  p.spent += costOf(c);
  p.committed = true;   // 전장에 카드를 올렸으면 이번 턴 셔플은 막힌다
  it.summoned = G.turn;
  p.field[free] = it;
  if (slot != null && slot >= 0 && slot < free) p.field = moveField(p.field, free, slot);
  slot = p.field.indexOf(it);
  if (c.type === "unit") {
    it.item = null; resetTurn(it);
    queueCurse(it);   // v3.9.10 핸드에서 저주가 걸린 카드: 내려앉은 뒤 저주 발동 연출
    log(`${p.name}: ${c.name} 소환 (${slot + 1}번 전장)${c.co.length ? " · 코인 " + coinList(c.co) + " (맞붙을 때 던짐 · 방어할 때는 전투마다 한 번)" : ""}`);
  } else {
    log(`${p.name}: 마법 카드를 ${slot + 1}번 전장에 뒷면으로 놓음`);
  }
  prepAura();
  return true;
}
function actEquip(p, uid, slot) {
  const i = p.hand.findIndex(x => x.uid === uid); if (i < 0) return false;
  const card = p.hand[i], c = C(card);
  const why = canPlay(p, c); if (why) { if (!p.isAI) toast(why, "warn"); return false; }
  const host = p.field[slot];
  if (!isUnit(host) || host.item || !canEquip(c, C(host))) {
    if (!p.isAI) toast(!isUnit(host) ? "유닛에만 장착할 수 있습니다." : host.item ? "이 유닛에는 장착할 수 없습니다. (이미 아이템이 있음)" : `이 유닛에는 장착할 수 없습니다. (${C(host).cl} 유닛 · 이 아이템은 ${classTagText(c).replace(/[\[\]]/g, "")})`, "warn");
    return false;
  }
  p.hand.splice(i, 1); p.spent += costOf(c); p.committed = true;
  if (G.leave) G.leave[card.uid] = "uid:" + host.uid;
  host.item = { id: c.id, equipped: G.turn };
  const dmg = host.t ? host.t.dmg : 0; resetTurn(host, p.idx === G.attacker); host.t.dmg = dmg; prepAura();
  log(`${p.name}: ${C(host).name}에게 「${c.name}」 장착`);
  if (c.item.evName && /^생명 \+/.test(c.item.evName)) { const n = parseInt(c.item.evName.replace(/\D/g, "")) || 0; const b = p.life; p.life = Math.min(RULES.lifeCap, p.life + n); if (p.life > b) { log(`[${c.item.evName}] ${p.name} 생명 +${p.life - b}`, "good"); floatAt("life" + p.idx, "+" + (p.life - b), "heal"); } }
  return true;
}
/* v1.9.1: 결정화 한도는 턴마다 RULES.crystalsPerTurn(1)장씩 쌓인다. 3턴 동안 하지 않았으면 한 번에 3장까지 */
function crysLeft(p) { return p.crysBank || 0; }
/* 2026-11-22 지금 결정화할 수 있나(한도 · 최대 · 자기 준비 단계). 안내(구슬 반짝임 · 문구 · 준비 완료 확인)가 함께 쓴다 */
function crysOpen(p) { return prepIdx() === p.idx && crysLeft(p) > 0 && p.crystals.length < RULES.maxCrystals && p.hand.length > 0; }
function actCrystal(p, uid) {
  if (prepIdx() !== p.idx) return false;
  if (crysLeft(p) <= 0) { if (!p.isAI) toast(`지금은 결정화할 수 있는 장수가 없습니다. (한 턴에 ${RULES.crystalsPerTurn}장씩 쌓입니다)`, "warn"); return false; }
  if (p.crystals.length >= RULES.maxCrystals) { if (!p.isAI) toast(`결정은 최대 ${RULES.maxCrystals}개입니다.`, "warn"); return false; }
  const i = p.hand.findIndex(x => x.uid === uid); if (i < 0) return false;
  const it = p.hand.splice(i, 1)[0];
  // v3.19.2: 결정화한 카드 자체는 소각장으로 간다(결정은 남는다). 나중에 소각장에서 핸드로 되살리는 마법이 이 카드도 고를 수 있다
  p.crystals.push(it.id); p.burn.push(it.id); p.made++; p.crysBank = crysLeft(p) - 1;
  if (!G.cfg.headless && p.idx === G.viewer && !p.isAI && typeof CrysHint !== "undefined") { CrysHint.learn(); CrysHint.levelUp(p); }   // v3.19.8 결정화 손짓은 몇 번 해 보면 그만 · 2026-11-22 레벨 글자
  if (!G.cfg.headless && p.idx === G.viewer && !p.isAI && typeof Guide !== "undefined") Guide.crystallized();   // v3.61.1 첫 판 안내의 구슬 깜빡임 끄기 (화면 연출만)
  if (G.leave) G.leave[it.uid] = "crys" + p.idx;
  log(`${p.name}: 「${C(it).name}」 결정화 (결정 ${p.crystals.length}) — 카드는 소각장으로`);
  return true;
}
function actBurnHand(p, uid) {
  if (prepIdx() !== p.idx) return false;
  const i = p.hand.findIndex(x => x.uid === uid); if (i < 0) return false;
  const it = p.hand.splice(i, 1)[0]; p.burn.push(it.id); p.committed = true;
  if (G.leave) G.leave[it.uid] = "burn" + p.idx;
  log(`${p.name}: 핸드 「${C(it).name}」 소각`);
  return true;
}
/* 셔플: 핸드를 모두 덱에 넣고 섞어 같은 장수를 다시 뽑는다. 한 턴에 한 번, 생명 −1.
   v1.4.1: 이번 턴에 카드를 전장에 올렸거나(소환·마법·장착·계략) 소각했으면 셔플할 수 없다 */
function shuffleBlock(p) {
  if (p.shuffled) return "셔플은 한 턴에 한 번만 할 수 있습니다.";
  if (p.committed) return "이번 턴에 카드를 전장에 올리거나 소각해서 셔플할 수 없습니다.";
  if (!p.hand.length) return "핸드가 없습니다.";
  if (p.life <= 0) return "생명이 0이면 셔플할 수 없습니다.";
  return null;
}
function actShuffle(p) {
  if (prepIdx() !== p.idx) return false;
  if (p.shuffled) { if (!p.isAI) toast("셔플은 한 턴에 한 번만 할 수 있습니다.", "warn"); return false; }
  if (p.committed) { if (!p.isAI) toast("이번 턴에 카드를 전장에 올리거나 소각해서 셔플할 수 없습니다.", "warn"); return false; }
  if (!p.hand.length) { if (!p.isAI) toast("핸드가 없습니다.", "warn"); return false; }
  if (p.life <= 0) { if (!p.isAI) toast("생명이 0이면 셔플할 수 없습니다.", "warn"); return false; }
  const n = p.hand.length;
  for (const it of p.hand) { p.deck.push(it.id); if (G.leave) G.leave[it.uid] = "deck" + p.idx; }
  p.hand = [];
  shuffleG(p.deck);
  draw(p, n, true);
  p.life -= 1; p.shuffled = true;
  if (!p.isAI && typeof FX !== "undefined") FX.shuffled = p.idx;   // v1.9: 섞는 연출 뒤에 뽑기
  log(`${p.name}: 셔플 — 핸드 ${n}장을 덱에 섞고 ${p.hand.length}장 다시 뽑음 · 생명 −1`, "sys");
  if (!p.isAI) floatAt("life" + p.idx, "−1", "dmg");
  return true;
}
function burnFieldAt(p, slot, why) {
  const it = p.field[slot]; if (!it) return false;
  p.field[slot] = null; if (!C(it).tok) (it.from != null && G.players[it.from] ? G.players[it.from] : p).burn.push(it.id); if (it.item) (it.item.from != null && G.players[it.item.from] ? G.players[it.item.from] : p).burn.push(it.item.id);   // v3.31 넘어온 유닛 · 빼앗은 아이템은 원래 주인의 소각장
  log(`${p.name}: 전장의 「${isUnit(it) ? C(it).name : "마법 카드"}」 소각${why ? " — " + why : ""}`);
  packField(p);   // v3.62 빈 칸은 남기지 않고 왼쪽으로 당긴다
  prepAura();
  return true;
}
function actBurnField(p, slot) { if (prepIdx() !== p.idx) return false; const ok = burnFieldAt(p, slot); if (ok) p.committed = true; return ok; }
/* v1.9 자리 옮기기: 카드가 있는 칸이면 그 칸에 끼워 넣고 사이의 카드가 한 칸씩 밀린다
   (2번 → 4번: 3번은 2번으로, 4번은 3번으로). 예전에는 두 카드를 맞바꿨다.
   v3.62 빈 칸으로 옮기면 맨 뒤 카드 다음으로 간다 — 전장은 늘 왼쪽부터 빈틈없이 찬다 */
function moveField(field, from, to) {
  let f = field.slice();
  if (!f[to]) { f[to] = f[from]; f[from] = null; }
  else { const [it] = f.splice(from, 1); f.splice(to, 0, it); }
  const xs = f.filter(Boolean);
  return xs.concat(Array(field.length - xs.length).fill(null));
}
function actMove(p, from, to) {
  if (prepIdx() !== p.idx || from === to || !p.field[from]) return false;
  p.field = moveField(p.field, from, to);
  prepAura();
  return true;
}
/* 준비를 마칠 때 유지비를 낼 수 없으면 유지비가 큰 유닛부터 소각 */
function settleUpkeep(p) {
  while (ether(p) < 0) {
    let best = -1, up = 0;
    p.field.forEach((it, s) => { if (isUnit(it) && it.summoned < G.turn && uUpkeepOf(it) > up) { up = uUpkeepOf(it); best = s; } });   // v3.31 낙인 유지비 포함
    if (best < 0) break;
    burnFieldAt(p, best, `유지비 ${up}를 낼 에테르가 없음`);
    sfx("upkeep_burn");
  }
}

/* ---------- v1.4 계략 마법 (핸드를 겨냥하는 마법) ----------
   준비 단계에서 내는 즉시 발동하고 소각 더미로 간다. 새 효과는 HAND_OPS에 이름: { run(나, 상대, op, 카드), ai(나, 상대, op) } 를 더한다.
   run은 결과 문구를 돌려준다. ai는 컴퓨터가 보는 값(레벨 단위, 0 이하면 쓰지 않음). 카드에 남는 스탯 변화는 it.mod (engine.js printedStats) */
const lvOf = it => C(it).lv;
const handUnits = p => p.hand.filter(it => C(it).type === "unit");
function handName(it) { return `「${C(it).name}」(${lvOf(it)}레벨)`; }
function modCard(it, ch, src) {
  const c = C(it), out = [], got = {};
  it.mod = it.mod || {};
  const pm = pinModesOf(c);   // v3.20 카드에 새겨진 표시: 고정은 모두, 버팀은 깎기, 눌림은 올리기를 막는다
  for (const k in ch) { const m = pm[k]; if (m === "L" || (m === "U" && ch[k] < 0) || (m === "D" && ch[k] > 0)) { out.push(STAT_KO[k] + " " + PIN_KO[m]); continue; } it.mod[k] = (it.mod[k] || 0) + ch[k]; got[k] = ch[k]; out.push(STAT_KO[k] + sgnNum(ch[k])); }
  // v3.9.9 누가 바꿨는지 남긴다(v3.63.1부터 크게 보기에는 보이지 않음 — 원래 카드만)
  if (Object.keys(got).length) (it.modBy = it.modBy || []).push({ src: src || "", ch: got });
  return out.join(" ");
}
/* v3.19.7 내 전장 맨 뒤 칸: 마지막 카드 바로 다음 칸. 마지막 칸까지 차 있으면 가장 뒤의 빈 칸, 빈 칸이 없으면 −1 */
function backSlot(p) { let s = p.field.reduce((m, x, i) => (x ? i : m), -1) + 1; if (s >= p.field.length) s = p.field.lastIndexOf(null); return s; }
const HAND_OPS = {
  /* 내 핸드에서 가장 낮은 레벨 ↔ 상대 핸드에서 가장 높은 레벨 */
  swapLowHigh: {
    run(p, o) {
      if (!p.hand.length || !o.hand.length) return "맞바꿀 카드가 없다";
      const i = p.hand.reduce((b, it, j) => (lvOf(it) < lvOf(p.hand[b]) ? j : b), 0);
      const j = o.hand.reduce((b, it, k) => (lvOf(it) > lvOf(o.hand[b]) ? k : b), 0);
      const a = p.hand[i], b = o.hand[j]; p.hand[i] = b; o.hand[j] = a;
      return `${handName(a)} ↔ ${handName(b)}`;
    },
    ai(p, o) { if (!p.hand.length || !o.hand.length) return 0; return (Math.max(...o.hand.map(lvOf)) - Math.min(...p.hand.map(lvOf))) * 0.8 - 0.8; }
  },
  /* 내 핸드 맨 왼쪽 ↔ 상대 핸드 맨 왼쪽 */
  swapLeft: {
    run(p, o) { if (!p.hand.length || !o.hand.length) return "맞바꿀 카드가 없다"; const a = p.hand[0], b = o.hand[0]; p.hand[0] = b; o.hand[0] = a; return `${handName(a)} ↔ ${handName(b)}`; },
    ai(p, o) { if (!p.hand.length || !o.hand.length) return 0; return (lvOf(o.hand[0]) - lvOf(p.hand[0])) * 0.4; }
  },
  /* 카드 n장 뽑기 (생명 소모 없음) */
  draw: { run(p, o, op) { const k = draw(p, op.n || 1, true); return `카드 ${k}장 뽑음`; }, ai(p, o, op) { return p.deck.length > 3 ? 1.5 * (op.n || 1) : -5; } },
  /* 내 핸드 맨 왼쪽 카드 → 덱 맨 아래 */
  leftToBottom: { run(p) { if (!p.hand.length) return ""; const it = p.hand.shift(); p.deck.unshift(it.id); return `${handName(it)}을(를) 덱 맨 아래로`; }, ai(p) { return p.hand.length && lvOf(p.hand[0]) > ether(p) + 2 ? 0.4 : 0; } },
  /* 상대 핸드에 이름이 같은 카드 2장 → 1장을 가져와 내 전장 맨 뒤에(v3.19.7). 없으면 1장 뽑기 */
  mirrorTwin: {
    pair(o) { const cnt = {}; for (const it of o.hand) cnt[C(it).name] = (cnt[C(it).name] || 0) + 1; return o.hand.filter(it => cnt[C(it).name] >= 2).sort((a, b) => lvOf(b) - lvOf(a))[0] || null; },
    run(p, o) {
      const it = this.pair(o);
      if (!it) { const k = draw(p, 1, true); return `상대 핸드에 짝이 없다 — 카드 ${k}장 뽑음`; }
      o.hand.splice(o.hand.indexOf(it), 1);
      const c = C(it), s = backSlot(p);   // v3.19.7 가져온 카드는 내 전장 맨 뒤
      if (c.type === "item" || c.type === "hand" || s < 0) { p.hand.push(it); return `${handName(it)}을(를) 가져와 핸드에`; }
      it.summoned = G.turn; p.field[s] = it;
      if (c.type === "unit") { it.item = null; resetTurn(it); return `${handName(it)}을(를) 가져와 ${s + 1}번 칸에 소환`; }
      return `${handName(it)}을(를) 가져와 ${s + 1}번 칸에 놓음 (이번 전투에 발동)`;
    },
    ai(p, o) { const it = this.pair(o); return it ? lvOf(it) + 0.3 : (p.deck.length > 3 ? 1.4 : -5); }
  },
  /* 상대 핸드 유닛의 스탯을 이 판 내내 바꾼다: { which: first|all, a, d, h } */
  handMod: {
    run(p, o, op, sp) {
      const L = op.which === "all" ? handUnits(o) : handUnits(o).slice(0, 1);
      if (!L.length) return "상대 핸드에 유닛이 없다";
      const ch = {}; for (const k of ["a", "d", "h"]) if (op[k]) ch[k] = op[k];
      const out = [];
      for (const it of L) {
        const t = modCard(it, ch, sp ? C(sp).name : "");
        if (printedStats(it).h <= 0) { o.hand.splice(o.hand.indexOf(it), 1); o.burn.push(it.id); out.push(`${handName(it)} 소각`); }
        else out.push(`${handName(it)} ${t}`);
      }
      return out.join(", ");
    },
    ai(p, o, op) { const L = handUnits(o); if (!L.length) return 0; if (op.which === "all") return L.length * 0.6; const it = L[0]; return printedStats(it).h + (op.h || 0) <= 0 ? lvOf(it) * 0.6 + 0.5 : 1.2; }
  },
  /* v3.95 상대 핸드 유닛에 [저주]: { which: first|all, k: 앞에서 몇 장, kind: fear|plague, n } — 전장에 오르면 첫 전투가 시작될 때 발동(engine a1HandCurseIn) */
  handCurse: {
    run(p, o, op) {
      const all = handUnits(o), L = op.which === "all" ? all : all.slice(0, op.k || 1);
      if (!L.length) return "상대 핸드에 유닛이 없다";
      const ko = A1_CURSE[op.kind].ko;
      for (const it of L) { it.hc = it.hc || {}; it.hc[op.kind] = (it.hc[op.kind] || 0) + op.n; }
      return L.map(it => `${handName(it)} [${ko} ${it.hc[op.kind]}]`).join(", ");
    },
    ai(p, o, op) { const L = handUnits(o).slice(0, op.which === "all" ? 99 : (op.k || 1)); return L.length * (op.kind === "fear" ? op.n * 0.35 : 0.9 + (op.n - 1) * 0.4); }
  },
  /* 상대 핸드 무작위 n장 소각 */
  handBurn: {
    run(p, o, op) { const out = []; for (let i = 0; i < (op.n || 1) && o.hand.length; i++) { const it = o.hand.splice(Math.floor(GRand() * o.hand.length), 1)[0]; o.burn.push(it.id); out.push(handName(it)); } return out.length ? out.join(", ") + " 소각" : "상대 핸드가 비었다"; },
    ai(p, o) { return o.hand.length ? 2 + o.hand.reduce((s, it) => s + lvOf(it), 0) / o.hand.length * 0.15 : -5; }
  }
};
function castHand(p, i) {
  const it = p.hand[i], c = C(it), o = opp(p);
  p.hand.splice(i, 1);
  p.spent += costOf(c); p.committed = true;
  if (c.cost && c.cost.life) { p.life -= c.cost.life; if (!p.isAI) floatAt("life" + p.idx, "대가 −" + c.cost.life, "dmg"); }
  if (c.cost && c.cost.ether) p.reload += c.cost.ether;
  const res = c.ops.map(op => (HAND_OPS[op.op] ? HAND_OPS[op.op].run(p, o, op, it) : "")).filter(Boolean);
  p.burn.push(it.id);
  if (G.leave) G.leave[it.uid] = "burn" + p.idx;
  log(`✦ ${p.name}: 「${c.name}」 — ${res.join(" · ") || c.text}`, "spell");
  if (G.cfg && !G.cfg.headless && G.speed !== 0 && typeof FEEL !== "undefined" && FEEL.card) FEEL.card(c.id, "cast", 1, "sp_reveal");   // 2026-11-24 계략 마법도 발동 소리(예전엔 소리 없이 지나갔다)
  if (!p.isAI) toast(`${c.name}: ${res.join(" · ")}`, "good");
  return true;
}
function handSpellValue(p, c) { const o = opp(p); return c.ops.reduce((s, op) => s + (HAND_OPS[op.op] ? HAND_OPS[op.op].ai(p, o, op) : 0), 0) - 0.3 * ((c.cost && c.cost.life) || 0); }

/* ---------- 턴 진행 ---------- */
function beginTurn() {
  for (const p of G.players) {
    p.made = 0; p.crysBank = crysLeft(p) + RULES.crystalsPerTurn; p.spent = 0; p.shuffled = false; p.committed = false; p.reloadNow = p.reload; p.reload = 0; p.upkeepNow = 0; p.bonusNow = p.bonus || 0; p.bonus = 0;
    for (const it of p.field) if (isUnit(it)) { const dmg = it.t ? it.t.dmg : 0; resetTurn(it, p.idx === G.attacker); if (G.rules && G.rules.noHeal && dmg) it.t.dmg = Math.min(dmg, it.t.h - 1); }
    prepAura();   // 2026-11-15 턴이 시작되면 레어 오라를 바로 다시 센다
    // v3.61.1 보호막 코인은 턴 시작이 아니라 전투가 시작될 때 던진다(js/engine.js shieldCoinsAtCombat, 기록도 엔진이 남김)
    if (G.rules && G.rules.lifeTide && G.turn > 1) p.life = Math.min(RULES.lifeCap, p.life + G.rules.lifeTide);
    // v3.31 [마력 흡수]: 모은 마력이 이번 턴 에테르가 된다
    for (const it of p.field) if (isUnit(it) && it.t && it.t.keep && it.t.keep.mana) { p.bonusNow += it.t.keep.mana; log(`${p.name}: [마력 흡수] ${C(it).name}이(가) 모은 마력 ${it.t.keep.mana} → 이번 턴 에테르 +${it.t.keep.mana}`, "good"); it.t.keep.mana = 0; }
  }
  const A = G.players[G.attacker], D = opp(A);
  log(`── 라운드 ${roundOf(G.turn)} · 턴 ${G.turn} · ${A.name}의 공격 ──`, "turn");
  if (G.turn > 1) { refill(A); refill(D); }
  for (const p of G.players) {
    const up = p.upkeepNow = upkeepOf(p);   // 이번 턴 유지비를 여기서 정한다(그 턴 동안 줄지 않음)
    if (up || p.reloadNow || p.bonusNow) log(`${p.name}: 이번 턴 에테르 ${etherTotal(p)}${p.bonusNow ? ` (보너스 +${p.bonusNow} 포함 · 직접 공격 · 강탈)` : ""}${up ? ` − 유지비 ${up}` : ""}${p.reloadNow ? ` − 장전 ${p.reloadNow}` : ""}`, "sys");
  }
  if (typeof BLog !== "undefined") BLog.turnStart();   // v3.20.1 전투 로그: 보충한 뒤의 핸드
  if (checkEnd()) return;
  G.phase = "atkPrep";
  bloodRiseFx();   // v3.87 [피의 맹세]: 지난 턴 받은 피가 하나씩 사라지며 공격이 오른다(값은 resetTurn이 이미 더함)
}
/* v3.87 [피의 맹세] 다음 턴 준비: 피 하나가 사라질 때마다 그 피 주인의 공격만큼 공격 숫자가 오른다(연출만 — 값은 이미 들어 있다) */
function bloodRiseFx() {
  const L = [], H = {};
  for (const p of G.players) for (const it of p.field) { const b = isUnit(it) && it.t && it.t.keep && it.t.keep.blood; if (b && b.turn === G.turn && b.v && b.v.length) { L.push(it); H[it.uid] = { v: b.v.slice() }; log(`${p.name}: [피의 맹세] ${C(it).name}이(가) 머금은 피 ${b.v.length}개 → 이번 턴 공격 +${g1BloodSum(it)}`, "good"); } }
  if (G.cfg.headless || G.speed === 0 || typeof document === "undefined" || typeof FX === "undefined") return;   // 서버 검산 · 균형 도구는 화면 쪽(FX)을 읽지 않는다
  FX.blood = H;
  if (!L.length) return;
  const redraw = it => { const el = uidEl(it.uid), p = G.players.find(q => q.field.includes(it)); if (!el || !p) return; const tmp = document.createElement("div"); tmp.innerHTML = fieldCardHTML(it, p, p.field.indexOf(it)); const n = tmp.firstElementChild; if (n) { el.className = n.className; el.innerHTML = n.innerHTML; } };
  (async () => {
    await T(500); render();
    for (;;) {
      let any = false;
      for (const it of L) { const f = FX.blood[it.uid]; if (!f || !f.v.length) continue; const e = f.v.shift(); any = true; redraw(it); floatAt(it.uid, `🩸 ⚔+${e.a}`, "buff blood"); }
      if (!any) break;
      await T(520);
    }
    FX.blood = {}; render();
  })();
}
function checkEnd() {
  if (G.phase === "over") return true;
  // v3.19.6: 생명은 0이어도 살아 있고, 0 아래로 깎이면 패배
  const lost = G.players.map(p => p.life < 0 || p.deck.length === 0);
  if (!lost[0] && !lost[1]) return false;
  // 양쪽이 동시에 다하면 다음 턴에 공격하는 쪽(지금의 방어자)이 진다
  const loser = lost[0] && lost[1] ? 1 - G.attacker : (lost[0] ? 0 : 1);
  const L = G.players[loser];
  G.reason = L.life < 0 ? `${L.name}의 생명이 다했습니다.` : `${L.name}의 덱이 바닥났습니다.`;
  if (lost[0] && lost[1]) G.reason += " (동시 소진 — 다음 턴 공격자가 패배)";
  G.winner = 1 - loser; G.phase = "over";
  log(`◆ ${G.players[G.winner].name} 승리 — ${G.reason}`, "turn");
  return true;
}

/* 전투: 엔진으로 끝까지 계산하면서 단계마다 기록하고, 기록을 차례로 보여 준다.
   v1.0 코인 뒤집기: 맞붙을 때 코인이 멈춘 뒤, 그 유닛의 주인은 에테르 1을 내고 손해 본 코인(뒷면 + 코인 · 앞면 − 코인) 하나를 다시 던질 수 있다(교전마다 한 번).
   엔진은 실제 상태의 복제본 위에서 시드 난수로 돌므로, 뒤집은 뒤 같은 시드로 처음부터 다시 굴리면 그 교전까지는 똑같이 흘러가고
   그 코인만 바뀐 채 이어진다. 화면은 새 기록의 그 지점부터 이어서 보여 준다. */
function cloneForCombat(p) {
  return JSON.parse(JSON.stringify({ idx: p.idx, name: p.name, life: p.life, crystals: p.crystals, burn: p.burn, fell: p.fell || [], reload: p.reload, bonus: p.bonus || 0, light: p.light, field: p.field }));   // v3.86 light = 천족 [새벽빛]
}
async function runCombat() {
  const myG = G;
  G.sel = null;
  log("⚔ 전투 개시", "sys");
  if (G.players.some(p => p.field.some(isSpell))) log("뒷면 마법 공개: 전투가 시작되어 양쪽 전장의 마법이 모두 앞면으로 드러났다", "sys");   // v3.11
  if (typeof BLog !== "undefined") BLog.board("전투 전");   // v3.20.1 전투 로그
  const SC = G.cfg.srv ? Online.srv.combat : null;   // 2026-11-29 서버가 갖는 판: 전투 시드 · 전투 시작 그림은 서버가 준다(공개된 전장뿐이라 기기가 같은 전투를 그린다). 코인 다시 던지기의 결과도 서버가 정한다
  const seed = SC ? SC.seed >>> 0 : (GRand() * 4294967296) >>> 0, over = SC ? Object.assign({}, SC.over) : {};
  // v3.9.5 전투 시작 상태를 따로 떠 둔다. 재생하는 동안 applySnap이 G.players · 카드의 t를 전투 중간 상태로 바꾸므로,
  // 코인을 다시 던진 뒤 G.players에서 새로 복제하면 이미 공격한 유닛이 처음부터 또 공격했다 (보이지 않는 앞부분에서)
  const start = SC ? SC.start.map(cloneForCombat) : G.players.map(cloneForCombat);
  const run = () => {
    const rec = [];
    const X = ctx(start.map(cloneForCombat), G.attacker, G.turn, rec, { seed, over, rules: G.rules });
    runCombatCore(X);
    resetRng();
    return { rec, X };
  };
  let { rec, X } = run();
  if (G.cfg.replay) ({ rec, X } = replayCoins(rec, X, run, over));   // v3.40 서버 검산: 기록한 코인 다시 던지기를 같은 결과로
  if (!G.cfg.headless && G.speed !== 0) {
    // 기록을 처음 상태부터 다시 보여 준다 (한 수의 길이 = 엔진 ms × PACE ÷ 배속)
    let i = 0, casting = null;   // v1.9.5 casting: 지금 발동 중인 마법 (뒤집힐 때부터 부서질 때까지) — js/spellfx.js 연출에 쓴다
    let spellRun = 0;   // 2026-11-24 공격 · 반격 · 코인 없이 잇달아 발동한 마법 수 (소리: 차례마다 오르고 끝에 마무리 — js/feel.js spellChain · spellFinale)
    while (i < rec.length) {
      if (G !== myG || G.phase === "over") return;   // 2026-11-17 전투 재생 중에 항복하면 바로 멈춘다
      const s = rec[i];
      const rawFloats = s.rawFloats || (s.rawFloats = s.floats); s.floats = normFloats(rawFloats);   // 2026-12-01 연출 통일: 체력 깎임 = 피해 · 체력 오름 = 회복으로 읽는다
      s.dur = Math.round(s.dur * PACE * (fxOff() ? FX_OFF_PACE : 1));   // 2026-11-24 연출 끄기면 한 수를 짧게
      const prevSnap = i > 0 ? rec[i - 1].snap : null;
      applySnap(s.snap);
      G.fx = Object.assign({ dying: [] }, s.fx, { dur: s.dur, imp: impOf(s) });   // v3.14 imp: 대상마다 받은 피해 · 쓰러짐 (js/impact.js 세기)
      for (const [t, c] of s.logs) log(t, c);
      if (typeof BLog !== "undefined") BLog.step(Object.assign({}, s, { floats: rawFloats }));   // v3.20.1 전투 로그: 이 수의 칸 위치 · 수치 (글자는 엔진이 남긴 그대로)
      // v1.9.5 마법 연출: 원소에 맞는 효과가 날아가 맞는 순간에 숫자가 뜬다 (js/spellfx.js)
      if (s.fx.reveal) { const sp = G.reg[s.fx.reveal]; casting = sp ? { uid: sp.uid, id: sp.id } : null; }
      if (s.fx.reveal) { spellRun++; G.fx.chain = spellRun - 1; } else if (spellBreak(s.fx)) spellRun = 0;
      const fxSpell = typeof SpellFX !== "undefined" && casting && !s.fx.reveal && !s.fx.coin && !s.fx.spellCoin && !s.fx.shatter && !s.fx.conjure && !s.fx.fizzle;
      /* v3.10.3 서순: 스탯은 연출이 맞는 순간에 바뀐다. 마법(날아가 맞는 때 · 대상마다)과 반격(되받아 치는 때)은
         바뀐 카드 · 생명을 바로 앞 수의 값으로 그려 두었다가, 맞는 순간에 그 카드만 새 값으로 바꾼다 (공격은 맞는 수에 이미 맞춰져 있다) */
      const counterHit = s.fx.counter != null && !RM();
      /* 2026-11-24 [연쇄] · [꿰뚫기]: 튀어 간 불꽃 · 창이 닿는 때(js/abilfx.js CHAIN_AT · PIERCE_AT)에 그 유닛의 숫자 · 글자를 바꾼다. 맞선 유닛은 바로 */
      const xAt = {};
      if (s.fx.hit && !RM() && typeof AbilFX !== "undefined") { if (s.fx.chain) xAt[s.fx.chain] = s.dur * kSpeed() * AbilFX.CHAIN_AT; if (s.fx.pierce) xAt[s.fx.pierce] = Math.max(xAt[s.fx.pierce] || 0, s.dur * kSpeed() * AbilFX.PIERCE_AT); }
      const xHit = Object.keys(xAt).length > 0;
      const held = (fxSpell || counterHit || xHit) && prevSnap && G.speed !== 0 ? holdStats(prevSnap, s.snap) : null;
      lightHoldFrame(s.floats);   // v3.90 이 수에서 모인 새벽빛은 빛 알갱이가 닿을 때 보인다
      render();
      const delays = fxSpell ? SpellFX.cast(s, casting) : null;
      const cd = counterHit ? s.dur * kSpeed() * 0.45 : 0;   // counterStrike가 상대를 치는 때 (dur × 0.45)
      const hitAt = key => counterHit ? cd : xHit ? (xAt[key] || 0) : ((delays && delays.get(key)) || 0);
      let maxD = 0;
      // 2026-11-16 이펙트 서순: 마법이 한 유닛에 해로운 효과를 여럿 주면 공격 ↓ → 방어 ↓ → 체력 ↓ 차례로 띄우고 숫자도 그때그때 바꾼다 (보이는 것만, 판 셈은 그대로)
      const stg = fxSpell && held && held.size ? harmStages(s.floats) : null, GAP = HARM_GAP * kSpeed();
      if (held && held.size) {
        const tok = ++HOLD.tok;
        for (const key of held) {
          const d0 = hitAt(key), rk = stg && stg.ranks.get(key), last = rk ? rk.length - 1 : 0;
          for (let r = 0; r < last; r++) {   // 앞 차례: 그 차례까지의 스탯만 새 값으로
            const keys = rk.slice(0, r + 1).flatMap(st => HARM_KEYS[st]);
            setTimeout(() => { if (HOLD.tok === tok && G === myG) revealPart(key, s.snap, prevSnap, keys); }, d0 + r * GAP);
          }
          const d = d0 + last * GAP; maxD = Math.max(maxD, d);
          if (d > 30) setTimeout(() => { if (HOLD.tok === tok && G === myG) revealStat(key, s.snap); }, d); else revealStat(key, s.snap);
        }
      }
      for (const f of stg ? stg.list : s.floats) {
        const d = hitAt(String(f[0])) + (f[3] || 0) * GAP;
        if (d > 30) setTimeout(() => { if (G === myG) floatAt(f[0], f[1], f[2], f[3]); }, d); else floatAt(f[0], f[1], f[2], f[3]);
      }
      if (!fxSpell && !RM()) sameFx(s, hitAt, myG);   // 2026-12-01 연출 통일: 능력 · 오라가 깎거나 올린 것도 공격 · 마법과 같은 카드 반응 · 후광
      if (casting && s.fx.shatter && s.fx.shatter.includes(casting.uid) && spellRun >= 2 && !spellNext(rec, i + 1)) {   // 2026-11-24 잇단 마법의 마지막이 부서질 때 마무리 타격
        const n = spellRun; setTimeout(() => { if (G === myG && typeof FEEL !== "undefined" && FEEL.spellFinale && G.speed !== 0) FEEL.spellFinale(n); }, s.dur * kSpeed() * 0.3);
      }
      if (casting && s.fx.shatter && s.fx.shatter.includes(casting.uid)) casting = null;
      if (s.fx.spellCoin) { await spellCoinFx(s.fx.spellCoin); if (G !== myG || G.phase === "over") return; i++; continue; }   // v3.9.2 마법 코인
      if (s.fx.coin) {
        const flips = await coinClash(s.fx.coin);
        if (G !== myG || G.phase === "over") return;   // 2026-11-17 코인 창에서 항복
        if (flips && flips.length) {
          for (const f of flips) {
            over[`${s.fx.coin.n}:${f.uid}:${f.idx}`] = f.heads;
            G.players[f.p].spent += 1;
            vrec({ t: "coin", turn: G.turn, n: s.fx.coin.n, p: f.p, uid: f.uid, idx: f.idx });   // v3.40
            log(`${G.players[f.p].name}: 에테르 1로 코인을 다시 던짐 → ${f.heads ? "앞면" : "뒷면"}`, "sys");
          }
          ({ rec, X } = run());
          const j = rec.findIndex(z => z.fx.coin && z.fx.coin.n === s.fx.coin.n);
          i = j >= 0 ? j : i;
        }
        i++; continue;
      }
      await T(s.dur);
      // 맞는 때가 이 수보다 늦으면 숫자가 바뀌는 것을 보고 넘어간다
      if (maxD && G === myG) { const rest = maxD + 180 - s.dur * kSpeed(); if (rest > 0) await wait(rest); }
      HOLD.tok++; i++;
    }
    G.fx = { dying: [] };
  } else {
    for (const s of rec) { for (const [t, c] of s.logs) log(t, c); if (typeof BLog !== "undefined") BLog.step(s); }
    if (rec.length) applySnap(rec[rec.length - 1].snap);
  }
  // v3.31 [영혼 강탈] 빼앗은 카드 · [돌아오는 물결] 소각장에서 꺼낸 카드는 핸드로 (전투 복제본에 모아 둔 것)
  if (!G.cfg.srv) X.P.forEach((q, i) => { const p = G.players[i];
    for (const id of q.gain || []) { p.hand.push(mkInst(id)); log(`${p.name}: [영혼 강탈] 「${CARDS[id].name}」을(를) 핸드에 넣었다`, "good"); }
    for (const id of q.back || []) { p.hand.push(mkInst(id)); log(`${p.name}: [돌아오는 물결] 「${CARDS[id].name}」을(를) 핸드에 넣었다`, "good"); } });
  if (G.broken) for (const b of X.broken || []) G.broken.push(b.id);   // v3.40 서버 검산이 세는 부서진 카드
  if (G.kills) for (const b of X.broken || []) if (b.how === "unit" && (b.p === 0 || b.p === 1)) G.kills[1 - b.p]++;   // v3.46 쓰러뜨린 상대 유닛 수 (퀘스트 · 업적)
  // 부서진 카드 → 가격의 2% (economy.js). 소각은 포함되지 않는다
  const gotGold = typeof econBreak === "function" ? econBreak(G, X.broken) : 0;
  if (gotGold) log(`부서진 카드 ${X.broken.length}장 · +${fmtGold(gotGold)}`, "sys");
  if (G.cfg.srv) { render(); return; }   // 2026-11-29 서버가 갖는 판: 전투 뒤의 판(핸드로 온 카드 · 정렬 · 승패 · 다음 턴 뽑기)은 서버가 준다 — Online.srvLoop
  // 턴이 끝나면 전장을 항상 좌측부터 정렬한다
  if (compactFields()) log("전장 정렬: 남은 카드를 좌측부터 채움", "sys");
  if (typeof BLog !== "undefined") { BLog.board("전투 후"); BLog.saveCur(); }   // v3.20.1 전투 로그 (창을 닫아도 남게 턴마다 저장)
  if (checkEnd()) { render(); return; }
  render(); await T(700);
  G.turn++; G.attacker = 1 - G.attacker;
  beginTurn();
}
/* 2026-11-24 마법 연쇄 소리: 유닛이 공격 · 반격하거나 코인을 던지는 수가 끼면 연쇄가 끊긴다. spellNext = 끊기기 전에 다음 마법이 또 뒤집히는가 */
const spellBreak = f => f.act != null || f.counter != null || !!f.coin;
function spellNext(rec, j) { for (; j < rec.length; j++) { const f = rec[j].fx || {}; if (f.reveal) return true; if (spellBreak(f)) return false; } return false; }
/* v3.10.3 서순: 연출이 맞기 전까지 바뀐 스탯을 앞 수의 값으로 붙잡아 둔다 (runCombat).
   holdStats: 바뀐 유닛 · 생명을 앞 수 값으로 되돌려 두고 그 열쇠(uid 글자 · "life0")를 돌려준다.
   revealStat: 그 하나만 새 값으로 — 판 전체를 다시 그리지 않고 그 카드(생명판)만 바꿔 끼운다. 날아가는 다른 연출이 끊기지 않게 */
const HOLD = { tok: 0 };
function holdStats(prev, sn) {
  const keys = new Set();
  for (const uid in sn.units) {
    const was = prev.units[uid], it = G.reg[uid];
    if (!was || !it || JSON.stringify(was) === JSON.stringify(sn.units[uid])) continue;
    it.t = JSON.parse(JSON.stringify(was)); keys.add(String(uid));
  }
  sn.players.forEach((s, i) => { const pv = prev.players[i]; if (pv && pv.life !== s.life) { G.players[i].life = pv.life; keys.add("life" + i); } });
  return keys;
}
function revealStat(key, sn) {
  if (key.startsWith("life")) {
    const i = +key.slice(4), p = G.players[i]; if (!p) return;
    p.life = sn.players[i].life;
    const el = document.getElementById("pinfo" + i); if (el && !G.cfg.headless) el.outerHTML = infoHTML(p);
    return;
  }
  const uid = +key, it = G.reg[uid]; if (!it || !sn.units[uid]) return;
  it.t = JSON.parse(JSON.stringify(sn.units[uid]));
  const el = uidEl(uid), p = G.players.find(q => q.field.includes(it)); if (!el || !p) return;
  const tmp = document.createElement("div"); tmp.innerHTML = fieldCardHTML(it, p, p.field.indexOf(it));
  const n = tmp.firstElementChild; if (!n) return;
  el.className = n.className; el.innerHTML = n.innerHTML;
  if (typeof fitDescs === "function") fitDescs(el);
}
/* 2026-11-16 이펙트 서순: 마법 한 수의 떠오르는 글자를 해로운 효과의 차례(0 공격 · 1 방어 · 2 체력)로 나눈다.
   이로운 글자(buff · heal · shield …)와 차례를 알 수 없는 글자는 예전처럼 맞는 순간에 한꺼번에. 한 유닛에 차례가 하나뿐이면 예전과 같다.
   돌려주는 값: list = [대상, 글자, cls, 몇 번째 차례], ranks = 대상 → 그 대상에게 있는 차례들(오름차순) */
const HARM_GAP = 280;   // 차례 사이 ms (배속을 곱한다). 효과 셋이면 0.56초 늘고, 마법 효과 수(800 × PACE) 안에서 대개 끝난다
const HARM_KEYS = [["a"], ["d"], []];
function harmStage(text, cls) {
  const t = String(text).trim();
  if (t[0] === "⚔" || /^공격/.test(t)) return 0;
  if (t[0] === "⛨" || /^(방어|관통)/.test(t)) return 1;
  if (t[0] === "♥" || /\bdmg\b/.test(cls)) return 2;
  return -1;
}
function harmStages(floats) {
  const out = [], seen = new Map(), pass = new Set();   // pass: 차례를 매기지 않는 글자(이로운 글자 등) — 제 줄(f[3], normFloats가 나눈 것)을 그대로 둔다
  for (const f of floats) {
    const cls = f[2] || "";
    if (!/\b(debuff|dmg)\b/.test(cls) || /\b(aim|cpop)\b/.test(cls)) { const g = [f[0], f[1], cls, f[3] != null ? f[3] : null]; pass.add(g); out.push(g); continue; }
    const parts = String(f[1]).trim().split(/\s+/);
    const split = parts.length > 1 && parts.every(x => /^[⚔⛨♥]/.test(x));
    for (const x of split ? parts : [String(f[1])]) {
      const st = harmStage(x, cls);
      out.push([f[0], x, cls, st < 0 ? null : st]);
      if (st >= 0) { const k = String(f[0]); if (!seen.has(k)) seen.set(k, new Set()); seen.get(k).add(st); }
    }
  }
  const ranks = new Map();
  for (const [k, s] of seen) ranks.set(k, [...s].sort());
  // 대상마다 차례 번호(0 공격 · 1 방어 · 2 체력)를 그 대상에게 있는 차례 안의 순번으로 바꾼다 — 방어 · 체력만 깎이면 0 · 1
  for (const f of out) if (f[3] != null && !pass.has(f)) f[3] = ranks.get(String(f[0])).indexOf(f[3]);
  return { list: out, ranks };
}
/* 2026-12-01 연출 통일(사용자 — "피해 입을 때 마법이든 공격이든 같은 피해 애니메이션, 증가도 같게"):
   엔진은 스탯으로 체력을 깎으면 "♥−2"(debuff), 올리면 "♥+2"(buff)로 남긴다. 화면은 체력이 깎이면 원인과 상관없이 피해(dmg) "−2",
   체력이 오르면 회복(heal) "♥+2"로 읽는다 — impOf · harmStages · SpellFX.cast · floatAt이 모두 이 고른 글자를 본다.
   "⚔+2 ♥+1"처럼 묶인 글자는 스탯마다 나눈다(둘째부터는 한 줄 아래 · 조금 뒤). 판 셈 · 기록(rec)의 원문은 그대로(s.rawFloats) */
function normFloats(floats) {
  const out = [];
  for (const f of floats || []) {
    const cls = f[2] || "", t = String(f[1]).trim();
    if (!/\b(buff|debuff)\b/.test(cls) || /\b(aim|cpop|aura|lightmote|plasma)\b/.test(cls) || !/♥[+−-]\d/.test(t)) { out.push(f); continue; }
    const parts = t.split(/\s+/), each = parts.every(x => /^[⚔⛨♥][+−-]\d+$/.test(x));
    if (!each) { out.push(f); continue; }
    parts.forEach((x, i) => {
      const m = /^♥([+−-])(\d+)$/.exec(x), row = parts.length > 1 ? i : f[3];
      if (!m) out.push([f[0], x, cls, row]);
      else if (m[1] === "+") out.push([f[0], x, cls.replace(/\bbuff\b/, "heal"), row]);
      else out.push([f[0], "−" + m[2], cls.replace(/\bdebuff\b/, "dmg"), row]);
    });
  }
  return out;
}
/* 2026-12-01 연출 통일: 공격(strikeHit · counterStrike · throwHit) · 마법(SpellFX.cast)이 맡지 않은 수에서
   체력이 깎인 유닛(가시 · 출혈 · 화상 · 사슬 …)은 IMPACT.hurt(번쩍 · 밀려남 · 고리, 세기 = 피해량),
   수치가 오른 유닛(오라 · 능력의 ⚔+ ⛨+ = 금 / 흡혈 · 치유 · 재생 ♥+ = 초록)은 마법과 같은 후광(SpellFX.kit.aura). 생명 · 에테르 칸은 그대로 */
function sameFx(s, hitAt, myG) {
  const fx = s.fx || {}, took = new Set();
  if (fx.hit) [fx.tgt, fx.thr, fx.chain, fx.pierce].forEach(k => { if (k != null) took.add(String(k)); });
  if (fx.counter != null) took.add(String(fx.act));
  const imp = (G.fx && G.fx.imp) || {}, gain = new Map();
  for (const f of s.floats || []) {
    const key = String(f[0]), c = f[2] || "";
    if (!/^\d+$/.test(key) || /\b(cpop|aim|aura|lightmote|miss)\b/.test(c) || !/\+\d/.test(String(f[1]))) continue;
    if (/\bheal\b/.test(c)) gain.set(key, "heal"); else if (/\bbuff\b/.test(c) && !gain.has(key)) gain.set(key, "buff");
  }
  const at = (key, fn) => { const d = hitAt(key); if (d > 30) setTimeout(() => { if (G === myG) fn(); }, d); else fn(); };
  for (const key in imp) {
    const o = imp[key];
    if (!/^\d+$/.test(key) || !(o.dmg > 0) || took.has(key) || typeof IMPACT === "undefined" || !IMPACT.hurt) continue;
    at(key, () => { const el = uidEl(+key); if (el) IMPACT.hurt(el, o); });
  }
  if (typeof SpellFX === "undefined" || !SpellFX.kit) return;
  for (const [key, kind] of gain) at(key, () => { const el = uidEl(+key); if (!el) return; const r = el.getBoundingClientRect(); if (r.width < 2) return;
    SpellFX.kit.aura(el, r, { col: kind === "heal" ? SpellFX.kit.FXC.heal : SpellFX.kit.FXC.spark, el: "light" }); });
}
/* 앞 수의 카드 값에 keys 스탯만 새 값으로 얹어 그린다 (harmStages의 앞 차례) */
function revealPart(key, sn, prev, keys) {
  const was = prev && prev.units[key], now = sn.units[key];
  if (!was || !now) return;
  const t = JSON.parse(JSON.stringify(was));
  for (const k of keys) t[k] = now[k];
  if (now.floor) t.floor = JSON.parse(JSON.stringify(now.floor));
  revealStat(key, { units: { [key]: t } });
}
function compactFields() {
  let moved = false;
  for (const p of G.players) {
    const xs = p.field.filter(Boolean);
    const nf = xs.concat(Array(RULES.slots - xs.length).fill(null));
    if (nf.some((x, i) => x !== p.field[i])) moved = true;
    p.field = nf;
  }
  return moved;
}
function applySnap(sn) {
  // v1.4: 전투 중 마법이 부른 유닛은 엔진 복제본에서 태어나므로 여기서 실제 카드로 만든다
  for (const uid in sn.toks || {}) if (!G.reg[uid]) G.reg[uid] = { uid: +uid, id: sn.toks[uid], item: null, summoned: G.turn };
  sn.players.forEach((s, i) => {
    const p = G.players[i];
    p.field = s.field.map(uid => (uid ? G.reg[uid] : null));
    p.life = s.life; p.crystals = s.crystals.slice(); p.burn = s.burn.slice(); p.fell = (s.fell || []).slice(); p.reload = s.reload; p.bonus = s.bonus || 0;
    if (s.light != null) p.light = s.light;   // v3.86 천족 [새벽빛] (판 내내 남음)
  });
  for (const uid in sn.units) if (G.reg[uid]) G.reg[uid].t = JSON.parse(JSON.stringify(sn.units[uid]));
}

/* ---------- 컴퓨터 ---------- */
function unitValue(p, c, r) {
  // 환산 레벨 + 1:1 승률 보정 + 역할 보정
  let v = c.lv + 0.5 * c.up + ((c.w || 50) - 50) / 25;
  if (r === "def") v += (c.d * 0.4 + c.h * 0.1) - c.a * 0.1;
  else v += c.a * 0.1;
  return v * 0.9;
}
function bestHost(p, c) {
  const hs = equipHosts(p, c); if (!hs.length) return null;
  if (c.item.set) return hs.filter(x => C(x.it).lv <= 2).sort((a, b) => C(a.it).lv - C(b.it).lv)[0] || null;
  // v3.84 능력 상한: 유닛 능력이 칸을 차지해 잘리는 아이템 능력 하나마다 −2 (능력 3개인 유닛에게 능력 아이템을 버리지 않게)
  const cutN = it => (typeof unitAbilSlots === "function" ? unitAbilSlots(C(it), c.item).cut.length : 0);
  const sc = x => C(x.it).lv + C(x.it).a * 0.1 - cutN(x.it) * 2;
  return hs.sort((a, b) => sc(b) - sc(a))[0];
}
function aiCrystalPlan(p) {
  const cr = p.crystals.length;
  if (cr >= RULES.maxCrystals || p.hand.length <= 2) return [];
  const up = upkeepOf(p);
  const base = cr + RULES.essence - 1;   // 2026-11-22 거저 받는 에테르가 없어져(essence 0) 문턱을 턴 에테르 기준으로 — 에테르 6 · 8까지는 예전과 같은 속도로 모은다
  let want = base < 5 ? 1 : base < 7 ? (GRand() < 0.7 ? 1 : 0) : (GRand() < 0.3 ? 1 : 0);   // v3.40 판 시드로 (서버 검산)
  if (ether(p) < 0 || up >= base) want = 1;
  want = Math.min(want, crysLeft(p), RULES.maxCrystals - cr, p.hand.length - 2);
  if (want <= 0) return [];
  const after = ether(p) + want;
  const prio = it => {
    const c = C(it), cost = cardCost(c);
    if (cost > after + 2) return 6 + cost;
    if (cost > after) return 2;
    return 3 - c.lv / 3;
  };
  const jit = new Map(p.hand.map(it => [it.uid, GRand() - 0.5]));   // v3.40 정렬 비교마다 굴리지 않고 카드마다 한 번 (판 시드로 같은 순서)
  return p.hand.slice().sort((a, b) => prio(b) - prio(a) + jit.get(b.uid) - jit.get(a.uid)).slice(0, want).map(it => it.uid);
}
/* 마법을 각 빈 칸에 놓아 보고 전투를 미리 굴려, 가장 이득인 칸과 이득을 구한다
   v3.24.4: 마법이 없을 때와 있을 때를 **같은 씨앗**으로 굴려 견준다. 예전에는 따로 굴려(2번 · 3번) 코인 운의 차이가
   이득처럼 보였고, 그래서 아군 유닛이 없는 빈 전장에도 강화 마법을 놓았다. 이제 아무 일도 하지 않는 마법의 이득은 정확히 0이다 */
const AI_SPELL_SEEDS = 4;     // 마법 하나를 굴려 보는 횟수 (칸마다)
const AI_SPELL_BONUS = 3;   // v3.66 마법은 한 번 쓰면 사라지고 굴려 본 이득은 이번 전투 하나뿐이라 유닛보다 낮게 나온다 — 쓸 만한 마법(이득 AI_SPELL_MIN 이상)에 더해 주는 값
const AI_SPELL_MIN = 0.1;    // 굴려 본 이득이 이보다 작으면 그 마법은 내지 않는다
function spellGain(p, hit) {
  const hide = opp(p).idx; // 상대 마법은 뒷면이라 모른다
  const sb = (GRand() * 1e9) >>> 0;   // v3.40 판 시드로
  const seeds = Array.from({ length: AI_SPELL_SEEDS }, (_, i) => (sb + i * 7919) >>> 0);
  const run = () => {
    let s = 0;
    for (const seed of seeds) {
      const before = G.players.map(q => cloneSide(q, q.idx === hide));
      const P = before.map(q => JSON.parse(JSON.stringify(q)));
      runCombatCore(ctx(P, G.attacker, G.turn, null, { seed, rules: G.rules }));
      s += evalScore(before, P, p.idx);
    }
    return s / seeds.length;
  };
  const base = run();
  let best = null;
  // v3.62 전장은 왼쪽부터 빈틈없이 찬다: 빈 칸 대신 카드 사이 자리(0 = 맨 앞 … 맨 뒤 다음)에 끼워 보고 고른다 (actPlace가 그 자리에 끼움)
  const f0 = p.field, xs = f0.filter(Boolean);
  if (xs.length < f0.length) for (let s = 0; s <= xs.length; s++) {
    const f = xs.slice(); f.splice(s, 0, hit);
    p.field = f.concat(Array(f0.length - f.length).fill(null));
    const v = run() - base + negateHope(p, C(hit), xs.slice(0, s).filter(isUnit).length);   // v3.32 [무효]는 미리 굴려서는 보이지 않는다
    p.field = f0;
    if (!best || v > best.v) best = { v, s };
  }
  resetRng();
  return best;
}
/* v3.32 [무효](js/counterspells.js)의 어림값. 상대 마법은 내 준비가 끝난 뒤에 놓이므로 미리 굴리기(spellGain · hardEval)로는 늘 0이다.
   사람도 보는 것(상대 핸드 장수 · 에테르)으로 상대가 방어 마법을 낼 만한지 어림하고, 내 유닛 ahead기 뒤에 놓으면
   그 유닛들이 싸우는 동안 상대 마법이 먼저 풀릴 수 있어 값을 줄인다. 컴퓨터끼리 대전에서 방어 턴에 마법이 놓이는 비율은
   보통 약 8% · 어려움 약 19%(평균 4레벨) — 값은 docs/COUNTERSPELLS_v3.32.md */
const AI_NEGATE = { v: 0.9, more: 0.25, ahead: [1, 0.55, 0.3, 0.15] };
function negateHope(p, c, ahead) {
  const ng = (c.ops || []).find(op => op.op === "negate");
  if (!ng || G.attacker !== p.idx) return 0;
  const o = opp(p);
  if (!o.hand.length) return 0;
  const e = ether(o) + (crysLeft(o) > 0 && o.crystals.length < RULES.maxCrystals ? 1 : 0);
  const n = ng.n || 1, hope = AI_NEGATE.v * Math.min(1, o.hand.length / 4) * (e >= 2 ? 1 : 0.3);
  return hope * (1 + AI_NEGATE.more * (n - 1)) * AI_NEGATE.ahead[Math.min(ahead, AI_NEGATE.ahead.length - 1)];
}
async function aiPrep(p) {
  const myG = G, r = role(p);
  render(); await T(500); if (G !== myG) return;
  for (const uid of aiCrystalPlan(p)) { actCrystal(p, uid); render(); await T(320); if (G !== myG) return; }
  // 전장이 꽉 찼고 핸드에 훨씬 강한 유닛이 있으면 약한 유닛을 소각
  if (!p.field.includes(null)) {
    const weakest = p.field.map((it, s) => ({ it, s })).filter(x => isUnit(x.it)).sort((a, b) => unitWorth(a.it) - unitWorth(b.it))[0];
    const best = p.hand.map(it => C(it)).filter(c => c.type === "unit" && cardCost(c) <= ether(p)).sort((a, b) => b.lv - a.lv)[0];
    if (weakest && best && best.lv >= unitWorth(weakest.it) + 3) { actBurnField(p, weakest.s); render(); await T(320); }
  }
  for (let n = 0; n < 10; n++) {
    if (G !== myG) return;
    const opts = [];
    for (const it of p.hand) {
      const c = C(it);
      if (canPlay(p, c)) continue;
      if (c.type === "unit") {
        // 유지비를 감당할 수 있을 때만
        if (c.up && upkeepOf(p) + c.up > etherTotal(p) - p.reload - 1) continue;
        opts.push({ it, kind: "unit", v: unitValue(p, c, r) });
      } else if (c.type === "item") {
        const h = bestHost(p, c); if (!h) continue;
        opts.push({ it, kind: "item", s: h.s, v: c.lv * 1.05 + (C(h.it).lv <= 2 && !c.item.set ? 0.3 : 0) });
      } else if (c.type === "hand") {
        if (c.cost && c.cost.life && p.life <= c.cost.life + 4) continue;
        const v = handSpellValue(p, c); if (v <= 0) continue;
        opts.push({ it, kind: "hand", v: Math.min(v, c.lv + 1.5) });
      } else {
        const g = spellGain(p, it); if (!g || g.v < AI_SPELL_MIN) continue;   // v3.24.4 헛마법은 내지 않는다
        opts.push({ it, kind: "spell", s: g.s, v: g.v * 1.1 + AI_SPELL_BONUS - (c.cost.life || 0) * 0.15 });
      }
    }
    for (const o of opts) o.score = o.v + (GRand() * 2 - 1) * AI_NOISE;   // v3.40 판 시드로
    opts.sort((a, b) => b.score - a.score);
    const o = opts[0];
    if (!o || o.score < AI_THRESHOLD) break;
    if (o.kind === "item") actEquip(p, o.it.uid, o.s);
    else actPlace(p, o.it.uid, o.kind === "spell" ? o.s : null);
    render(); await T(420);
  }
  // 유닛 순서: 공격이면 강한 유닛을 앞으로, 방어면 단단한 유닛을 앞으로. 마법 칸은 그대로 둔다
  const unitSlots = p.field.map((it, s) => (isUnit(it) ? s : -1)).filter(s => s >= 0);
  const us = unitSlots.map(s => p.field[s]);
  const key = it => (r === "atk" ? it.t.a * 2 + hpLeft(it) * 0.3 : it.t.d * 2 + hpLeft(it));
  us.sort((a, b) => key(b) - key(a));
  unitSlots.forEach((s, i) => { p.field[s] = us[i]; });
  settleUpkeep(p);
  render(); await T(350);
}

/* 어려움(p.ai === "hard")은 js/aihard.js — aiPrepHard · aiMulliganHard (v3.16) */

/* ---------- 경기 시작/흐름 ---------- */
function startMatch(cfg) {
  if (!cfg.headless && !cfg.replayView && !cfg.replay && cfg.mode !== "online" && typeof Intro !== "undefined" && Intro.need()) { Intro.open(() => startMatch(cfg)); return; }   // 2026-11-28 첫 대전 앞 한눈에 보기(js/intro.js)
  if (typeof FEEL !== "undefined" && !cfg.headless && !cfg.replayView) FEEL.play("sortie", .9);
  if (!cfg.headless && typeof LobbyChat !== "undefined") LobbyChat.fetchNotices();   // 2026-12-01 대전 공지(예전 전투 기록 자리) — 받으면 다시 그린다
  UID = 0;
  const rand = cfg.rand || (cfg.seed != null ? mulberry32(cfg.seed) : null);   // v3.10 온라인: 두 기기가 같은 시드 · 2026-11-29 cfg.rand: 서버가 갖는 판(server/matchwork.js)의 난수 — 기기는 알 수 없다
  if (typeof FX !== "undefined") { FX.itemFront.clear(); FX.peek = null; if (FX.curse) FX.curse.clear(); if (FX.scrap) { FX.scrap.clear(); FX.scrapNew.clear(); } }
  G = {
    mode: cfg.mode, turn: 1, attacker: (rand || Math.random)() < 0.5 ? 0 : 1, rand, online: cfg.mode === "online", me: cfg.me || 0, phase: "setup", log: [], sel: null, reg: {},
    fx: { dying: [] }, viewer: 0, control: null, speed: cfg.speed != null ? cfg.speed : cfg.mode === "online" ? 1 : Prefs.get("speed", 1) /* 2026-11-29 온라인 대전은 늘 ×1 — 두 사람의 화면이 같은 빠르기로 흐른다(설정에 저장된 배속은 그대로 두고 이 판에서만) */, winner: null, reason: "",
    onExit: cfg.onExit, cfg, players: null, ready: null, handoff: false, leave: {}, inspect: null, showLog: Prefs.get("logOpen", false) === true && !(typeof document !== "undefined" && isPhone()),   /* 2026-11-25 폰은 늘 닫힌 채 시작 — 폰의 기록은 서랍이라, 연 채로 끝낸 다음 판에 준비 완료 단추 · 시계 · 메뉴를 덮고 시작했다 */
    econ: typeof newEcon === "function" ? newEcon() : null, rules: cfg.rules || {},
    vlog: cfg.resume ? cfg.replay.slice() : (cfg.verify || cfg.keepLog) && !cfg.replay ? [] : null, ffwd: !!cfg.resume, broken: [], kills: [0, 0]   // v3.40 검산 기록 · 부서진 카드(서버 검산이 센다) · v3.46 keepLog: 다시보기 기록 · kills: 쓰러뜨린 유닛
  };
  setCombatRules(G.rules);
  if (G.online) G.viewer = G.me;
  G.players = [mkPlayer(0, cfg.p0), mkPlayer(1, cfg.p1)];
  if (typeof FXArt !== "undefined" && !cfg.headless) FXArt.warm();   // 2026-11-24 두 깃발의 효과 그림을 쉬는 틈에 불러 둠
  if (cfg.srv) Online.srvInit();   // 2026-11-29 서버가 갖는 판: 손패 · 선공은 서버가 준 것으로 (덱은 기기에 없다)
  else for (const p of G.players) draw(p, RULES.handSize);
  if (typeof BLog !== "undefined") BLog.begin(G);   // v3.20.1 전투 로그: 판 머리(모드 · 덱 목록)
  const gname = p => (p.group ? GROUPS[p.group].name : FACTIONS[p.faction].name);
  log(`${G.players[0].name}(${gname(G.players[0])}) vs ${G.players[1].name}(${gname(G.players[1])})`, "sys");
  log(`선공: ${G.players[G.attacker].name} (무작위)`, "sys");
  if (G.rules.text) log(`판 규칙 · ${G.rules.name}: ${G.rules.text}`, "turn");
  log(`── 라운드 1 · 턴 1 · ${G.players[G.attacker].name}의 공격 ──`, "turn");
  G.phase = "atkPrep";
  if (cfg.headless) return G;
  // v3.47 깃발 명판 전적: 이 기기 모험가 쪽은 판을 시작할 때의 전적(온라인 상대는 상대가 보낸 값 — js/online.js)
  try {
    const u = typeof Store !== "undefined" && Store.user ? Store.user() : null;
    if (u && u.stats) for (const p of G.players) if (!p.rec && !p.isAI && !isRemote(p) && (G.online ? p.idx === G.me : p.name === u.id)) p.rec = recOf(u.stats);
  } catch (e) { /* 전적은 꾸밈이라 없어도 판은 그대로 */ }
  // v3.7.2 첫 손패를 보여 주며 뽑는다: 잠깐 빈 손(카드는 덱에)으로 그린 뒤 loop가 되돌려 덱에서 한 장씩 날아오게 한다
  const deal = G.speed !== 0 && !RM() ? G.players.map(p => { const k = { hand: p.hand, deck: p.deck }; p.deck = p.deck.concat(p.hand.map(it => it.id)); p.hand = []; return k; }) : null;
  mountBoard();
  if (cfg.srv) Online.srvLoop(G, deal); else loop(G, deal);
  return G;
}
/* 멀리건: 시작 핸드 중 고른 카드를 덱에 되돌리고 같은 장수를 다시 뽑는다 (한 번, 생명 소모 없음) */
function actMulligan(p, uids) {
  const back = p.hand.filter(it => uids.includes(it.uid));
  if (!back.length) return 0;
  if (G && G.vlog && !G.ffwd && p.idx === 0 && (!p.isAI || G.cfg.vlogAI)) G.vlog.push({ t: "mull", u: back.map(it => it.uid) });   // v3.40 서버 검산 기록
  p.hand = p.hand.filter(it => !uids.includes(it.uid));
  for (const it of back) { p.deck.push(it.id); if (G.leave) G.leave[it.uid] = "deck" + p.idx; }   // v3.10.4 되돌린 카드는 소각장이 아니라 덱으로 날아간다
  shuffleG(p.deck);
  draw(p, back.length, true);
  log(`${p.name}: 멀리건 — ${back.length}장을 바꿈`, "sys");
  return back.length;
}
/* 2026-11-29 시작 핸드 시간 제한(사용자): 창이 뜨면 20초를 거꾸로 세고(턴 시계와 같은 모래시계 · 남은 초, 마지막 10초는 붉게),
   0이 되면 고른 카드와 상관없이 '그대로 시작'으로 닫는다 — 바꾸기는 사람이 직접 눌렀을 때만. 화면에만 있는 제한이라 판 규칙 · 기록은 그대로.
   핫시트는 사람마다 20초. 컴퓨터 대전 · 핫시트는 다른 창(설정 · 규칙)이 위에 떠 있는 동안 멈춘다(턴 시계와 같음). 온라인은 서버도 따로 기다림을 끊는다(server/match.js mullMs).
   관리자 설정 '턴 시간 제한 끔'이면 시계를 띄우지 않는다. 시험이 줄일 수 있게 let */
let MULL_LIMIT_MS = 20000;   // 2026-11-29 40 → 20초 (사용자)
function mullClockHTML() {
  return `<span class="turn-clock mull-clock" data-tip="${esc("시작 핸드를 고를 남은 시간 (" + MULL_LIMIT_MS / 1000 + "초)\n0이 되면 고른 카드와 상관없이 그대로 시작합니다.")}" style="--tc-period:${MULL_LIMIT_MS / 1000}s;--tc-delay:0s">${HOURGLASS_SVG}<b class="tc-num">${mullClockText(0)}</b><span class="tc-state">멈춤</span></span>`;
}
const mullClockText = ms => { const t = Math.ceil(Math.max(0, MULL_LIMIT_MS - ms) / 1000); return Math.floor(t / 60) + ":" + String(t % 60).padStart(2, "0"); };
function mullClockStart(w, onUp) {
  const el = w.querySelector(".mull-clock"); if (!el) return;
  const num = el.querySelector(".tc-num");
  let ms = 0, last = performance.now(), fired = false;
  const iv = setInterval(() => {
    if (!w.isConnected || fired) { clearInterval(iv); return; }
    const now = performance.now();
    /* 컴퓨터 대전 · 핫시트: 이 창 위에 다른 창이 열려 있으면 멈춤. 온라인은 상대가 기다리므로 그대로 흐른다 */
    const run = !!(G && G.online) || [...document.querySelectorAll(".modal-wrap")].pop() === w;
    if (run) ms += Math.min(1100, now - last);   // 뒤 탭(1초 간격)에서도 제대로 흐르게
    last = now;
    const txt = mullClockText(ms); if (num.textContent !== txt) num.textContent = txt;
    const left = MULL_LIMIT_MS - ms;
    el.classList.toggle("low", left <= 10000);
    el.classList.toggle("urgent", left <= 5000);
    if (el.classList.contains("paused") === run) { el.classList.toggle("paused", !run); el.style.setProperty("--tc-delay", (-(ms / 1000)).toFixed(2) + "s"); }
    if (left <= 0) { fired = true; clearInterval(iv); onUp(); }
  }, 100);
}
async function mulliganUI(p) {
  const picked = new Set();
  const limit = turnLimitOn();
  const html = `<h3>시작 핸드</h3>${limit ? mullClockHTML() : ""}<p class="muted">마음에 들지 않는 카드를 눌러 고르면 덱에 되돌리고 같은 장수를 새로 뽑습니다. 한 번만 할 수 있고, 생명은 줄지 않습니다.</p>
    <div class="mull-cards">${p.hand.map(it => `<button type="button" class="mull-card" data-uid="${it.uid}">${cardHTML(C(it), { size: "md" })}<span class="mull-tag">되돌림</span></button>`).join("")}</div>
    <p class="mull-tip">기준: 1~3레벨 카드가 서너 장은 있어야 첫 턴부터 낼 수 있습니다. 에테르는 0에서 시작해 결정을 만들수록 늘어납니다.</p>`;
  let btnEl = null;
  const r = await modal(html, [{ label: "그대로 시작", value: "keep" }, { label: "바꾸기", value: "swap", cls: "primary" }], { cls: "wide-modal mull-modal", dismiss: false, onOpen: w => {
    btnEl = w.querySelectorAll(".modal-btns .btn")[1];
    const upd = () => { btnEl.textContent = picked.size ? `${picked.size}장 바꾸기` : "바꾸기"; btnEl.disabled = !picked.size; };
    upd();
    w.addEventListener("click", e => { const b = e.target.closest(".mull-card"); if (!b) return; const id = +b.dataset.uid; if (picked.has(id)) picked.delete(id); else picked.add(id); b.classList.toggle("on", picked.has(id)); upd(); });
    if (limit) mullClockStart(w, () => { picked.clear(); toast("시간이 다 되어 그대로 시작합니다.", "warn"); const k = w.querySelector(".modal-btns .btn"); if (k) k.click(); });
  } });
  if (r === "swap" && picked.size) sfx("mulligan");
  if (G && G.online) return r === "swap" ? [...picked] : [];   // v3.10 온라인: 고른 것만 돌려주고, 두 사람 것이 모이면 차례대로 바꾼다
  if (r === "swap" && picked.size) { actMulligan(p, [...picked]); toast(`${picked.size}장을 새로 뽑았습니다.`, "good"); }
}
function aiMulligan(p) {
  if (p.ai === "hard") return aiMulliganHard(p);
  const back = p.hand.filter(it => C(it).lv >= 6).map(it => it.uid);
  if (back.length) actMulligan(p, back);
}
/* v3.7.2 첫 손패 드로우: 덱이 한 번 섞이고(촤라락) 내 카드가 한 장씩 덱에서 날아와 뒤집히며 앉는다(장마다 draw 소리).
   상대 손패도 덱에서 날아간다. 다 앉은 뒤에 멀리건 창이 뜬다 */
async function openingDeal(myG, deal) {
  await wait(380);
  if (G !== myG) return;
  G.players.forEach((p, i) => { p.hand = deal[i].hand; p.deck = deal[i].deck; });
  FX.shuffled = G.viewer;
  render();
  await wait(Math.max(0, FX.handHold - DRAW_T.handAfter - performance.now()) + 260);
}
async function loop(myG, deal) {
  let shown = null;
  if (deal) await openingDeal(myG, deal);
  if (G !== myG) return;
  if (!G.cfg.headless && G.speed !== 0) {
    // 멀리건 (사람 플레이어마다 한 번)
    if (G.online) await Online.mulligan(myG);
    else for (const p of G.players) {
      if (G !== myG) return;
      if (p.isAI) { aiMulligan(p); continue; }
      if (G.cfg.replay) { replayMull(p); render(); continue; }   // v3.46 다시보기: 멀리건도 기록대로
      if (G.mode === "hotseat" && G.players.indexOf(p) === 1) await modal(`<h3>${esc(p.name)}의 시작 핸드</h3><p>${esc(p.name)}이(가) 화면을 볼 차례입니다.</p>`, [{ label: "보기", value: 1, cls: "primary" }], { dismiss: false });
      G.viewer = p.idx; render();
      await mulliganUI(p);
    }
    if (G !== myG) return;
    G.viewer = G.mode === "ai" ? 0 : G.online ? G.me : G.attacker; render();
    const first = G.players[G.attacker];
    sfx("first_turn");
    await phaseBanner(G.mode === "ai" || G.online ? (G.attacker === G.viewer ? "선공" : "후공") : "선공", `동전 던지기 결과: ${first.name}이(가) 먼저 공격합니다`, "coin", 1500);
  } else for (const p of G.players) { if (p.isAI) aiMulligan(p); else if (G.cfg.replay) replayMull(p); }   // v3.40 서버 검산: 사람 쪽 멀리건은 기록대로
  while (G === myG && G.phase !== "over") {
    if (G.cfg.seekTurn && G.turn >= G.cfg.seekTurn) { G.speed = G.cfg.seekSpeed || 1; G.cfg.seekTurn = 0; render(); }   // 2026-12-01 다시보기 라운드 고르기(js/replays.js): 그 라운드 첫 턴까지 단숨에 두고 여기서부터 보여 준다
    const bk = G.turn + ":" + G.phase;
    if (!G.cfg.headless && G.speed !== 0 && bk !== shown && G.phase !== "over") { shown = bk; const b = bannerFor(G.phase); if (b) { bannerSfx(b); await phaseBanner(b[0], b[1], b[2], 0, G.phase === "atkPrep" || G.phase === "defPrep" ? 3 : 1, b[3]); }   /* 2026-11-15 공격 준비 · 방어 준비 띠에 그림(b[3]). 길이는 그대로 3배 */ if (G !== myG) break; }
    if (G.phase === "atkPrep" || G.phase === "defPrep") {
      const p = G.players[prepIdx()];
      if (p.isAI) { G.control = null; await (p.ai === "hard" ? aiPrepHard(p) : aiPrep(p)); }
      else if (isRemote(p)) await Online.remotePrep(p);   // v3.10 상대 기기에서 온 수를 차례로 둔다
      else if (G.cfg.replay && !G.ffwd) { if (G.cfg.replayView && !G.cfg.headless) await replayPrepView(p); else replayPrep(p); }   // v3.40 서버 검산: 기록한 수를 그대로 둔다 · v3.46 다시보기는 천천히
      else if (!(G.ffwd && replayPrep(p))) {   // 2026-12-01 이어하기(js/resume.js): 기록한 준비 단계는 그대로 두고, 기록이 끝난 자리부터 사람이 둔다
        if (G.ffwd) Resume.live(myG);
        await humanPrep(p); if (G === myG && G.online && G.phase !== "over") Online.send({ t: "ready" }); vrec({ t: "ready" });
      }
      if (G !== myG || G.phase === "over") break;
      settleUpkeep(p);
      if (G.phase === "atkPrep") { log(`${p.name} 공격 준비 완료`, "sys"); G.phase = "defPrep"; }   // v3.20.1 기록을 먼저(전투 로그의 단계 머리표가 맞게)
      else { log(`${p.name} 방어 준비 완료`, "sys"); G.phase = "combat"; }
    } else if (G.phase === "combat") {
      G.control = null;
      // 2026-11-30 연출을 보이는 전투는 runCombat의 첫 수가 같은 순간(같은 작업 안)에 다시 그린다 — 여기서 먼저 그린 판은 화면에 한 번도 안 보이고
      // 25~50ms만 먹었다(전투를 여는 마법이 뒤집힐 때 끊기던 몫). 연출 없이 바로 끝나는 전투(속도 0)만 여기서 그린다
      if (G.speed === 0) render();
      await runCombat();
    } else break;
  }
  if (G === myG && G.ffwd) Resume.live(myG);   // 2026-12-01 이어하기: 마지막 전투 중에 떠났던 판
  if (G === myG) { render(); await T(500); if (G === myG && !G.cfg.headless) showResult(); }
}
function humanPrep(p) {
  return new Promise(res => {
    G.control = p.idx; G.sel = null; FX.ctrlAt = performance.now();
    if (G.mode === "hotseat" && G.viewer !== p.idx) { G.handoff = true; G.viewer = p.idx; }
    else G.viewer = p.idx;
    G.ready = res;
    render();
    Guide.maybe(G.phase, p);
  });
}

/* ---------- 첫 판 안내 ----------
   처음 하는 사람에게 단계마다 말풍선 하나씩. 다 보거나 "안내 끄기"를 누르면 다시 보이지 않는다 (Prefs guideDone).
   안내는 화면 요소에 붙어 따라다니고(place), 사람의 조작을 막지 않는다. */
const CRYS_GUIDE_TEXT = "에테르는 <b>결정화</b>로 법니다. 핸드에서 <b>지금 안 쓸 카드 1장을 누른 뒤 빛나는 구슬을 누르세요</b>(끌어다 놓아도 됩니다). 결정이 되어 <b>바로, 그리고 매 턴</b> 에테르가 1 늘어납니다. 카드를 고른 뒤 <b>결정화</b> 단추나 <b>C</b> 키를 눌러도 됩니다.";
const GUIDE_TIPS = {
  tCrys: { title: "어떤 카드를 결정화할까", text: "<b>당분간 낼 수 없는 카드</b>를 바치세요 — 지금 에테르보다 레벨이 한참 높은 카드, 겹친 카드, 맞는 유닛이 없는 아이템. <b>Lv 1~3 카드는 남겨</b> 다음 몇 턴에 냅니다. 결정은 판 끝까지 매 턴 에테르 1을 주니, 초반에 한 장씩 꾸준히 바칠수록 큰 카드가 빨리 옵니다." },
  tLevel: { title: "에테르만큼 레벨", text: "결정 수가 곧 매 턴 에테르입니다. 에테르 N이면 <b>레벨 합이 N까지</b> 낼 수 있습니다 — 에테르 3이면 Lv 3 한 장, 또는 Lv 1 + Lv 2. 살아남은 유닛의 <b>유지비</b>가 먼저 빠지고, 남은 에테르는 전투 때 코인을 다시 굴리는 데 씁니다." },
  tAtk: { title: "공격 턴 — 맨 앞부터 부수기", text: "내 유닛은 <b>1번 칸부터</b> 차례로 상대의 <b>맨 앞 유닛</b>을 칩니다(같은 번호끼리가 아닙니다). 피해 = 공격 − 방어, 한 턴에 받은 피해는 쌓여 <b>체력이 0이 되면 쓰러집니다</b> — 단단한 적은 여러 유닛으로 이어 치세요. 맨 앞이 쓰러지면 다음 유닛이 앞으로 오고, 막을 유닛이 없으면 남은 공격이 <b>상대 생명을 레벨만큼</b> 깎습니다." },
  tDef: { title: "방어 턴 — 한 자리로 막기", text: "상대 공격 유닛은 모두 <b>내 맨 앞 유닛 하나와 차례로</b> 맞붙습니다. 단단한 유닛 <b>하나만 1번 칸에 세워도</b> 쓰러질 때까지 공격을 다 받아 내고, 살아 있으면 맞받아칩니다(반격). 받은 피해는 턴이 끝나면 낫습니다. 칸을 비우면 공격마다 레벨만큼 생명이 줄지만 다음 턴 에테르 +1을 받습니다." },
  tWin: { title: "이기는 법", text: "상대 생명을 <b>먼저 0으로</b> 만들면 이깁니다. 생명은 막지 못한 공격과 매 턴 카드를 뽑을 때 줄어듭니다. <b>공격 턴</b>에는 상대 맨 앞을 부숴 생명까지 길을 열고, <b>방어 턴</b>에는 맨 앞을 지켜 내 생명을 아끼세요. 내 덱이 먼저 떨어져도 집니다." }
};
const Guide = {
  el: null, queue: [], seen: {}, cur: null, tailG: null,
  on() { return !Prefs.get("guideDone", false); },
  // v3.61.1 나머지 안내를 첫 턴에 다 봤어도 결정화 안내(crys)는 결정화할 수 있게 된 턴에 한 번 더 — 그 판(tailG)에서만
  tail() { return !!G && this.tailG === G && !this.seen.crys; },
  /* 2026-12-01 처음 하는 사람이 모르던 다섯 가지(사용자): 어떤 카드를 결정화하나 · 에테르와 레벨 · 공격 턴 · 방어 턴(한 자리로 막기) · 이기는 법.
     "처음 안내"는 그 상황이 처음 올 때 한 번씩(Prefs tipSeen — 첫 판 안내를 이미 마친 사람에게도 한 번). "안내 끄기"(guideOff)면 나오지 않는다.
     글은 GUIDE_TIPS 한곳. 튜토리얼 ② 전투 배우기(js/manual.js PAGES "처음 판의 길잡이")와 같은 내용을 짧게 */
  tipsOn() { return !Prefs.get("guideOff", false); },
  tipSeen(k) { const o = Prefs.get("tipSeen", {}); return !!(o && o[k]); },
  tipMark(k) { const o = Prefs.get("tipSeen", {}) || {}; if (o[k]) return; o[k] = 1; Prefs.set("tipSeen", o); },
  tips(phase, p, L) {
    if (!this.tipsOn() || G.cfg.replayView) return;
    const me = p.idx, foe = 1 - me, has = k => this.tipSeen(k) || L.some(x => x.key === k);
    const add = (k, o) => { if (!has(k)) L.push(Object.assign({ key: k, tip: true }, GUIDE_TIPS[k], o)); };
    const canC = crysLeft(p) > 0 && p.crystals.length < RULES.maxCrystals && p.hand.length > 0;
    if (canC && p.crystals.length < CRYS_NUDGE) add("tCrys", { sel: "#crys" + me, side: "right" });
    if (p.crystals.length >= 2) add("tLevel", { sel: "#crys" + me, side: "right" });
    if (phase === "atkPrep" && G.attacker === me && (p.hand.some(isUnit) || p.field.some(isUnit))) add("tAtk", { sel: ".frow-bot .slots", side: "top" });
    if (phase === "defPrep" && G.attacker !== me) add("tDef", { sel: `.frow-bot .slot[data-s="0"]`, side: "top" });
    if (phase === "atkPrep" && G.attacker === me && G.turn >= 3 && this.tipSeen("tAtk")) add("tWin", { sel: "#life" + foe, side: "bottom" });
  },
  steps(phase, p) {
    const me = p.idx;
    if (phase === "atkPrep" || phase === "defPrep") {
      const L = [];
      if (!this.on()) { if (this.tail() && crysLeft(p) > 0 && p.crystals.length < RULES.maxCrystals && p.hand.length) L.push({ key: "crys", sel: "#crys" + me, side: "right", pulse: true, title: "결정화", text: CRYS_GUIDE_TEXT }); this.tips(phase, p, L); return L; }
      // 결정화 한도(crysBank)는 beginTurn에서 쌓여 첫 턴부터 1장(2026-11-22 시작 에테르 0 — 첫 턴에 결정화해야 카드를 낸다). 빛나는 구슬(pulse → .tut-pulse)로 놓을 곳을 보여 준다
      const canC = crysLeft(p) > 0 && p.crystals.length < RULES.maxCrystals;
      if (!this.seen.ether) { L.push({ key: "ether", sel: "#crys" + me, side: "right", pulse: true, title: "에테르 · 결정화", text: "카드를 내는 힘입니다. <b>레벨 N 카드 = 에테르 N</b>. 처음에는 <b>0</b>이라 아무것도 낼 수 없습니다 — 핸드에서 <b>지금 안 쓸 카드 1장을 누른 뒤 빛나는 이 구슬을 누르세요</b>(끌어다 놓아도 됩니다). <b>결정</b>이 되어 바로, 그리고 매 턴 에테르가 1 늘어납니다. 바친 카드는 소각장으로 갑니다. " + (canC ? "<b>지금 먼저 해 보세요.</b>" : "") + " 결정화는 턴마다 1장씩(안 하면 쌓여서 나중에 한꺼번에 해도 됩니다). 쓰지 않은 에테르는 다음 턴으로 넘어가지 않으니, 전투 때 <b>코인 뒤집기</b>에 쓰세요." }); if (canC) this.seen.crys = true; }
      else if (!this.seen.crys && canC && p.hand.length) L.push({ key: "crys", sel: "#crys" + me, side: "right", pulse: true, title: "결정화", text: CRYS_GUIDE_TEXT });
      const crysAt = L.length;   // 처음 안내(결정화할 카드)를 결정화 말풍선 바로 뒤에
      if (!this.seen.hand) L.push({ key: "hand", sel: ".hand-me", side: "top", title: "핸드", text: "카드를 <b>누르면</b> 상대 전장 오른쪽에 크게(설명까지) 보이고, " + (isPhone() ? "<b>두 번 누르면</b>" : "<b>더블클릭</b>하면") + " 전장에 올라갑니다. 카드 오른쪽 아래 세로 숫자는 위부터 공격 · 방어 · 체력. 그림 아래 글 상자 맨 위 줄의 <b>+</b>와 겹친 동전은 맞붙을 때마다 던지는 코인 — 동전 하나에 앞면이면 +1, <b>+2●</b>처럼 앞에 숫자가 있으면 앞면마다 그 값입니다(동전 수가 곧 코인 수). 공격·방어·체력에 동전이 하나씩 있으면 <b>동전 하나</b>를 던져 셋에 함께 붙습니다." });
      /* 2026-12-01 예전 "맞붙는 순서" · "방어" 말풍선은 처음 안내(공격 턴 · 방어 턴 — GUIDE_TIPS)가 맡는다 */
      const T = []; this.tips(phase, p, T);
      const tc = T.filter(x => x.key === "tCrys" || x.key === "tLevel");
      L.splice(crysAt, 0, ...tc); L.push(...T.filter(x => !tc.includes(x)));
      if (phase === "defPrep") this.seen.def = true;
      if (!this.seen.ready) L.push({ key: "ready", sel: ".ready-btn", side: "left", title: "준비 완료", text: "다 놓았으면 누르세요" + (isPhone() ? "" : " (Enter)") + ". 양쪽이 준비를 마치면 전투가 자동으로 진행됩니다." });
      return L;
    }
    return [];
  },
  maybe(phase, p) {
    if (!this.on() && !this.tail() && !this.tipsOn() || G.cfg.headless || G.cfg.replayView || G.mode === "hotseat" && p.idx !== 0) return;   // 2026-11-28 다시보기에는 첫 판 안내를 띄우지 않는다
    const L = this.steps(phase, p);
    if (!L.length) return;
    this.queue = L; this.next();
  },
  next() {
    this.hide();
    const st = this.queue.shift();
    if (!st) { if (this.seen.ready && this.seen.def && this.on()) { Prefs.set("guideDone", true); if (!this.seen.crys) this.tailG = G; } return; }
    this.seen[st.key] = true; this.cur = st;
    if (st.tip) this.tipMark(st.key);
    const el = document.createElement("div");
    el.className = "guide gd-" + st.side + (st.tip ? " gd-tip" : "");
    el.innerHTML = `<p class="gd-eyebrow">${st.tip ? `처음 안내 · ${esc(st.title)}` : `첫 판 안내 · ${esc(st.title)}`}</p><p class="gd-text">${st.text}</p><div class="gd-btns"><button type="button" class="btn xs ghost" data-g="off">안내 끄기</button><button type="button" class="btn xs primary" data-g="next">${this.queue.length ? "다음" : "알겠어요"}</button></div><i class="gd-arrow"></i>`;
    el.addEventListener("click", e => { const b = e.target.closest("[data-g]"); if (!b) return; if (b.dataset.g === "off") { Prefs.set("guideDone", true); Prefs.set("guideOff", true); this.tailG = null; CrysHint.hide(); render();   /* 2026-11-22 안내를 끄면 결정화 손짓 · 레벨 글자(CrysHint)도 끈다 — 연습 대전이 guideOff를 되돌린다 */ this.queue = []; this.hide(); } else this.next(); });
    document.body.appendChild(el); this.el = el;
    this.place();
  },
  hide() { if (this.el) { this.el.remove(); this.el = null; } this.cur = null; document.querySelectorAll(".guide-target").forEach(x => x.classList.remove("guide-target")); document.querySelectorAll(".tut-pulse").forEach(x => x.classList.remove("tut-pulse")); },
  // v3.61.1 실제로 결정화하면 구슬 깜빡임은 끈다(말풍선은 그대로 — 다음 · 알겠어요로 닫는다)
  crystallized() { if (this.cur && this.cur.pulse) { this.cur.pulse = false; document.querySelectorAll(".tut-pulse").forEach(x => x.classList.remove("tut-pulse")); } this.seen.crys = true; },
  place() {
    if (!this.el || !this.cur || !boardEl) return;
    const t = boardEl.querySelector(this.cur.sel);
    if (!t) { this.el.style.visibility = "hidden"; return; }
    document.querySelectorAll(".guide-target").forEach(x => x.classList.remove("guide-target"));
    t.classList.add("guide-target");
    document.querySelectorAll(".tut-pulse").forEach(x => { if (x !== t || !this.cur.pulse) x.classList.remove("tut-pulse"); });
    if (this.cur.pulse) t.classList.add("tut-pulse");   // 화면을 다시 그려도(render → place) 깜빡임이 이어진다
    const r = t.getBoundingClientRect(), w = this.el.offsetWidth, h = this.el.offsetHeight, m = 14;
    const at = side => {
      let x, y;
      if (side === "top") { x = r.left + r.width / 2 - w / 2; y = r.top - h - m; }
      else if (side === "bottom") { x = r.left + r.width / 2 - w / 2; y = r.bottom + m; }
      else if (side === "left") { x = r.left - w - m; y = r.top + r.height / 2 - h / 2; }
      else { x = r.right + m; y = r.top + r.height / 2 - h / 2; }
      x = Math.max(8, Math.min(innerWidth - w - 8, x)); y = Math.max(8, Math.min(innerHeight - h - 8, y));
      const cover = x < r.right - 4 && x + w > r.left + 4 && y < r.bottom - 4 && y + h > r.top + 4;
      return { side, x, y, cover };
    };
    // v3.61.1 폰처럼 좁은 화면에서 정한 쪽에 자리가 없어 말풍선이 짚는 곳(빛나는 구슬)을 덮으면, 덮지 않는 다른 쪽으로
    let pos = at(this.cur.side);
    if (pos.cover) pos = ["top", "bottom", "left", "right"].filter(sd => sd !== this.cur.side).map(at).find(o => !o.cover) || pos;
    this.el.className = "guide gd-" + pos.side;
    this.el.style.left = pos.x + "px"; this.el.style.top = pos.y + "px"; this.el.style.visibility = "";
  }
};
if (typeof addEventListener === "function") addEventListener("resize", () => Guide.place());

/* ---------- v3.40 서버 검산: 기록한 판을 그대로 다시 둔다 (server/replay.js가 화면 없이 부른다) ---------- */
const REPLAY_ACTS = {};
for (const name of ["actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actMove", "actShuffle"]) {
  const f = typeof globalThis !== "undefined" ? globalThis[name] : null; if (typeof f !== "function") continue;
  REPLAY_ACTS[name] = f;
  globalThis[name] = function (p, ...a) { const r = f(p, ...a); if (r && G && G.vlog && p && p.idx === 0 && (!p.isAI || G.cfg.vlogAI)) G.vlog.push({ t: "act", fn: name, a }); return r; };   // vlogAI: 시험 도구(tools/replay_check.js)만
}
function replayMull(p) {
  const L = G.cfg.replay, e = L[0];
  if (e && e.t === "mull") { L.shift(); if (Array.isArray(e.u) && e.u.length) actMulligan(p, e.u.filter(x => p.hand.some(it => it.uid === x))); }
}
function replayPrep(p) {
  const L = G.cfg.replay;
  while (L.length) {
    const e = L.shift(); if (!e) continue;
    if (e.t === "ready") return true;
    if (e.t === "act" && REPLAY_ACTS[e.fn] && Array.isArray(e.a)) REPLAY_ACTS[e.fn](p, ...e.a.slice(0, 3));
  }
  return false;   // 준비 완료 전에 기록이 끝났다(이어하기 — 여기부터 사람이 둔다)
}
/* v3.46 다시보기 끝: 기록과 같게 흘렀는지 알려 주고 퀘스트로 */
async function replayResult() {
  const myG = G, x = G.cfg.expect || {}, won = G.winner === 0, same = x.won == null || (x.won === won && x.turn === G.turn);
  await modal(`<h3>다시보기 끝</h3><p>${won ? "이긴 판" : "진 판"} · ${G.turn}턴</p>${same ? "" : '<p class="muted small">게임이 바뀌어(카드 · 규칙 고침) 기록과 다르게 흘렀습니다.</p>'}`, [{ label: G.cfg.replayBack || "퀘스트로", value: 1, cls: "primary" }], { dismiss: false });
  if (G === myG) exitMatch();
}
/* v3.46 다시보기: 기록한 수를 하나씩, 사이를 두고 보여 준다 */
async function replayPrepView(p) {
  const L = G.cfg.replay, myG = G;
  await T(400);
  while (L.length && G === myG) {
    const e = L.shift(); if (!e) continue;
    if (e.t === "ready") { await T(350); return; }
    if (e.t === "act" && REPLAY_ACTS[e.fn] && Array.isArray(e.a)) { REPLAY_ACTS[e.fn](p, ...e.a.slice(0, 3)); render(); await T(700); }
  }
}
function replayCoins(rec, X, run, over) {
  const done = new Set();
  for (const e of G.cfg.replayAll || []) {
    if (!e || e.t !== "coin" || e.turn !== G.turn) continue;
    const st = rec.find(z => z.fx.coin && z.fx.coin.n === e.n); if (!st) continue;
    const c = st.fx.coin, side = e.uid === c.a && e.p === c.pa ? c.coinsA : e.uid === c.d && e.p === c.pd ? c.coinsD : null; if (!side) continue;
    const k = e.n + ":" + e.uid; if (done.has(k)) continue;
    const gr = coinGroups(side).find(o => o.g === e.idx), P = G.players[e.p]; if (!gr || !P || ether(P) < 1) continue;
    done.add(k);
    over[`${e.n}:${e.uid}:${e.idx}`] = reflipRand(e.n, e.uid, e.idx) < gr.p; P.spent += 1;
    ({ rec, X } = run());
  }
  return { rec, X };
}
/* ---------- 화면 ----------
   배치 (내 시점, 아래쪽이 나)
     상단 줄: 상대 에테르 · 상대 핸드(뒷면) · 상대 정보
     상대 전장: 소각장(맨 왼쪽) · 칸 1~5 · 덱(오른쪽)
     가운데 띠: 단계 · 안내 · 준비 완료 · 메뉴
     내 전장: 소각장(맨 왼쪽) · 칸 1~5 · 덱(오른쪽)
     하단 줄: 내 에테르(좌측 하단) · 내 핸드(한 줄) · 내 정보
   연출: 화면을 다시 그릴 때 카드 위치를 기억했다가(FLIP) 이전 자리에서 새 자리로 부드럽게 옮긴다.
         덱에서 뽑힌 카드는 덱에서 날아오고, 소각·결정화된 카드는 그 자리로 날아간다. */
let boardEl = null;
const FX = { itemFront: new Set(), last: null, pd: null, drag: null, suppress: false, from: {}, sprite: null, charOut: new Set(), focusKey: null, zoomEl: null, zoomT: 0, arena: null, coinStop: null,
  drawing: new Set(), handHold: 0, handT: 0, clockHold: 0, shuffled: null, pin: null,
  hov: null, mx: -1, my: -1, selSeen: null, blood: {} };   // v2.6 올린 핸드 카드(uid)와 마지막 마우스 자리 (setHov·syncHov), 마지막으로 그린 고른 카드
const RM = () => document.documentElement.classList.contains("fx-off") || !!(window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches);   // 2026-11-24 설정 연출 '끄기'(html.fx-off, js/impact.js applyFx)도 움직임 줄이기와 같은 길
const fxOff = () => document.documentElement.classList.contains("fx-off");
const FX_OFF_PACE = 0.55;   // 연출 끄기: 전투 한 수의 길이 (숫자를 읽을 틈만 남긴다)
const kSpeed = () => 1 / ((G && G.speed) || 1);
const uidEl = uid => (boardEl ? boardEl.querySelector(`[data-uid="${uid}"]`) : null);
const fxLayer = () => $("#fx-layer");
const ctrOf = r => ({ x: r.left + r.width / 2, y: r.top + r.height / 2 });

/* ───────── v2.4 전장의 네 성물 (css/relics.css) ─────────
   세계관(docs/WORLD.md): 근원신 아르케가 에테르를 몸(거인)·뜻(신)·힘(용) 세 갈래로 나눴다.
   · 에테르  = 힘. 가운데 구슬 둘레에 결정 12칸, 맨 위 금 보석이 위대한 정수. 둘레 그림은 이미지 한 장(etherAltarSVG).
   · 소각장  = 귀환의 불. 쓰레기를 태우는 곳이 아니라 카드를 에테르로 되돌려 보내는 성화대.
               불은 아래가 금빛, 끝이 에테르의 하늘빛으로 바뀌며 불티가 하늘빛으로 떠오른다.
   · 덱      = 아직 오지 않은 운명. 뾰족 아치 감실(龕室) 안에 쌓여 있고, 쐐기돌 아래 룬 고리가 천천히 돈다.
   · 생명    = 심장석. 금 발톱에 물린 깎은 루비. 보석 속 핏빛이 생명만큼 차 있다. */

/* 소각장: 성화대(聖火臺) + 불꽃 + 타들어 가는 마지막 카드. v3.7.6: 불꽃은 멈춘 그림, 떠오르는 불티(PYRE_SPARKS)는 붙이지 않는다(GPU 부담) */
const PYRE_SPARKS = [[44, 3.1, 0, 8], [58, 3.8, 1.1, -7], [50, 2.7, .6, 4], [40, 4.3, 2, -5], [62, 3.4, 1.7, 9], [53, 4.9, .3, -9], [47, 3.6, 2.6, -3]].map(([x, t, d, dx]) => `<i class="py-spark" style="--x:${x}%;--t:${t}s;--d:-${d}s;--dx:${dx}px"></i>`).join("");
/* v3.9.14: 성화대를 그림 세 층으로(img/ui/pyre — 원본 pyre.svg). 뒤(받침 · 그릇 · 잔불) → 타는 카드 → 불꽃 → 앞 금 테두리.
   후광 · 불 크기 · 테두리 빛은 css/relic-art.css가 상태(.lit · .valid)에 따라 얹는다(가이드 0.2). 예전 SVG 성화대는 _backup_v3.9.14_relicart */
const PYRE_IMG = n => `<img class="py-img py-${n}" src="img/ui/pyre/pyre_${n}.png" alt="" draggable="false">`;
function pyreHTML(top, n) {
  const lit = n > 0;
  return `<div class="pyre pyre-art${lit ? " lit" : ""}">
    <i class="py-glow"></i>${PYRE_IMG("back")}
    ${top ? `<div class="burn-top">${cardHTML(top, { size: "md", cls: "ashen", slim: true })}</div>` : ""}
    ${PYRE_IMG("fire")}${PYRE_IMG("front")}
  </div>`;
}

/* 덱: 뾰족 아치 감실. 기둥 둘, 쐐기돌, 양쪽 등불, 더미 뒤에서 도는 룬 고리, 아래 단 */
const SHRINE_SVG = `<svg class="shrine" viewBox="-16 -26 132 174" aria-hidden="true">
  <defs><radialGradient id="sh-glow" cx="50%" cy="50%" r="50%"><stop offset="0" stop-color="#8f6fd6" stop-opacity=".38"/><stop offset=".6" stop-color="#3b2b63" stop-opacity=".16"/><stop offset="1" stop-color="#000" stop-opacity="0"/></radialGradient>
  <linearGradient id="sh-niche" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#151226"/><stop offset="1" stop-color="#07070d"/></linearGradient></defs>
  <path class="sh-niche" d="M-4 46 C-4 14 22 -7 50 -11 C78 -7 104 14 104 46 V131 H-4Z" fill="url(#sh-niche)"/>
  <ellipse cx="50" cy="78" rx="52" ry="48" fill="url(#sh-glow)"/>
  <circle class="sh-rune" cx="50" cy="76" r="37" fill="none" stroke="rgba(217,180,106,.5)" stroke-width=".8" stroke-dasharray="1.4 2.6"/>
  <circle cx="50" cy="76" r="31" fill="none" stroke="rgba(143,220,255,.22)" stroke-width=".6"/>
  <path class="sh-arch" d="M-10 44 C-10 8 20 -14 50 -18 C80 -14 110 8 110 44 V132" fill="none" stroke="rgba(217,180,106,.7)" stroke-width="1.1"/>
  <path class="sh-arch" d="M-10 44 V132" fill="none" stroke="rgba(217,180,106,.7)" stroke-width="1.1"/>
  <path d="M-4 46 C-4 14 22 -7 50 -11 C78 -7 104 14 104 46 V131 M-4 46 V131" fill="none" stroke="rgba(246,226,168,.3)" stroke-width=".6"/>
  <path d="M-7 45 C-7 11 21 -10 50 -14.5 C79 -10 107 11 107 45" fill="none" stroke="rgba(217,180,106,.28)" stroke-width=".5" stroke-dasharray="2 2"/>
  <path d="M-15 44 H-2 M102 44 H115 M-15 40 H-5 M105 40 H115" stroke="rgba(217,180,106,.7)" stroke-width="1"/>
  <path d="M-16 132 H116 M-12 136 H112 M-8 140 H108" stroke="rgba(217,180,106,.55)" stroke-width=".9"/>
  <path d="M-16 132 H116" stroke="rgba(246,226,168,.35)" stroke-width=".5" transform="translate(0 -1.2)"/>
  <path class="sh-key" d="M50 -25 56 -18 50 -11 44 -18Z" fill="#d9b46a" stroke="#f6e2a8" stroke-width=".7"/>
  <path d="M50 -21.5 52.6 -18 50 -14.5 47.4 -18Z" fill="#7a5418"/>
  <path d="M50 -6 53 -2 50 2 47 -2Z M42 1 44.5 4 42 7 39.5 4Z M58 1 60.5 4 58 7 55.5 4Z" fill="none" stroke="rgba(217,180,106,.5)" stroke-width=".6"/>
  <circle class="sh-lamp" cx="-10" cy="36" r="2.4"/><circle class="sh-lamp" cx="110" cy="36" r="2.4"/>
  <path d="M-10 38.5 V44 M110 38.5 V44" stroke="rgba(217,180,106,.6)" stroke-width=".8"/>
</svg>`;

/* 에테르 제단 (v3.10.2). 그림과 코드를 떼어 놓았다 — 그림은 코드 모양에 맞출 필요가 없다.
   그림: img/ui/ether/ether_back.png(구슬 뒤) · ether_front.png(구슬 앞, 없어도 됨). 정사각 투명 PNG(720×720 권장).
         SVG viewBox 0..200 위에 ETHER_ART.size(지금 253) 정사각으로 깔린다. 그림 가운데 = 구슬 가운데 (100, 100).
         구슬 = 지름 100. 그림의 가운데 구멍은 104 안팎이 되게 size를 고른다(구멍 px × size ÷ 그림 px ≈ 104).
         v3.19.8 그림: 720px 중 구멍 296px → size 253. 결정 · 정수는 반지름 65 둘레(룬 고리 위).
         파일이 있으면 저절로 쓰고, 없으면 그림 없이 구슬 · 결정 · 금빛 고리만 보인다.
   코드: 가운데 구슬과 숫자, 결정 12칸, 위대한 정수 1칸. 자리는 아래 ETHER_SLOTS 표 하나 — 새 그림에 맞춰 옮길 때는 이 표만 고친다. */
const ETHER_ART = { size: 287, back: "img/ui/ether/ether_back.png?v=5",   /* v3.42 새 그림(1024px 중 구멍 372px → 287, 룬 고리 반지름 52~66 · 결정은 58.8 둘레) */ front: "img/ui/ether/ether_front.png", has: { back: false, front: false } };
/* 2026-12-01 제단 그림(1.9MB)은 첫 화면에 쓰지 않는다 — 타이틀 그림을 다 받은 뒤에 받는다(index.html afterTitle). 먼저 받으면 느린 망에서 타이틀 그림이 몇 초 늦게 떴다 */
(typeof afterTitle === "function" ? afterTitle : f => f())(function probeEtherArt() {
  for (const k of ["back", "front"]) {
    const im = new Image();
    im.onload = () => { ETHER_ART.has[k] = true; if (document.querySelector(".ether.altar")) try { render(); } catch (e) {} };
    im.src = ETHER_ART[k];
  }
});
/* [x, y, 돌림(도)] — viewBox 0..200, 구슬 가운데 (100, 100) 반지름 50. 돌림 0 = 뾰족한 끝이 위.
   0번 = 위대한 정수(금 마름모), 1~12번 = 결정(차례대로 채워진다). 12시에 정수, 시계 방향으로 고르게(360 / 13도씩).
   v3.64: 결정 9 → 12칸. 칸 수는 RULES.essence + RULES.maxCrystals 를 따른다 */
const ETHER_SLOTS = (() => {   // v3.42 반지름 58.8 둘레 (새 그림의 룬 고리 가운데). 예전 그림(v3.19.8)은 65
  const n = RULES.essence + RULES.maxCrystals, r = 58.8, out = [];
  for (let i = 0; i < n; i++) { const deg = 360 * i / n, rad = deg * Math.PI / 180;
    out.push([+(100 + r * Math.sin(rad)).toFixed(1), +(100 - r * Math.cos(rad)).toFixed(1), +deg.toFixed(1)]); }
  return out;
})();
function etherAltarSVG(idx, slots) {
  const id = "et" + idx, S = ETHER_SLOTS, art = ETHER_ART.has.back || ETHER_ART.has.front;
  const at = s => `transform="translate(${s[0]} ${s[1]}) rotate(${s[2]})"`;
  const st = k => { const o = slots[k] || {}; return (o.has ? " on" : "") + (o.used ? " used" : ""); };
  const E = RULES.essence;   // 2026-11-22 정수 0: 12시 자리부터 모두 결정
  const crystals = S.slice(E).map((s, i) => `<g class="et-cr${st(i + E)}" ${at(s)}><path class="cr-body" d="M0 -9 4 -4 4 5 0 8.5 -4 5 -4 -4Z"/><path class="cr-edge" d="M0 -9V8.5M-4 -4 0 -1.5 4 -4"/></g>`).join("");
  const img = k => ETHER_ART.has[k] ? `<image class="et-art et-art-${k}" href="${ETHER_ART[k]}" x="${100 - ETHER_ART.size / 2}" y="${100 - ETHER_ART.size / 2}" width="${ETHER_ART.size}" height="${ETHER_ART.size}"/>` : "";
  return `<svg class="et-svg" viewBox="0 0 200 200" aria-hidden="true">
    <defs>
      <radialGradient id="${id}-orb" cx="36%" cy="28%" r="70%"><stop offset="0" stop-color="#f2fcff"/><stop offset=".32" stop-color="#6cc9f2"/><stop offset=".72" stop-color="#1c6a99"/><stop offset="1" stop-color="#0a2236"/></radialGradient>
      <radialGradient id="${id}-orbred" cx="36%" cy="28%" r="70%"><stop offset="0" stop-color="#ffe7e2"/><stop offset=".32" stop-color="#f07a6a"/><stop offset=".72" stop-color="#8a2418"/><stop offset="1" stop-color="#2a0a06"/></radialGradient>
      <linearGradient id="${id}-gem" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#fff3c9"/><stop offset=".5" stop-color="#d6aa52"/><stop offset="1" stop-color="#7d5a1c"/></linearGradient>
    </defs>
    ${img("back")}
    ${art ? "" : `<circle class="et-rim" cx="100" cy="100" r="62"/><circle class="et-rim et-rim-in" cx="100" cy="100" r="49"/>`}
    <circle class="et-orb" cx="100" cy="100" r="50" fill="url(#${id}-orb)"/>
    <ellipse class="et-orb-hi" cx="84" cy="79" rx="10.5" ry="5.2" transform="rotate(-35 84 79)"/>
    ${img("front")}
    <g class="et-crystals">${crystals}</g>
    ${E ? `<g class="et-ess${st(0)}" ${at(S[0])}><path class="ess-body" d="M0 -9 7 0 0 9 -7 0Z" fill="url(#${id}-gem)"/><path class="ess-edge" d="M0 -9V9M-7 0H7"/></g>` : ""}
  </svg>`;
}

/* 생명: 심장석. 금 발톱 넷에 물린 깎은 루비, 속의 핏빛이 생명 비율만큼 차 있다 */
function heartGemSVG(pct, idx) {
  // v3.9.14: 심장석을 그림 세 장으로(img/ui/life — 원본 img/ui/src/heart.js). 빈 유리 위에 핏빛 루비를 생명 비율만큼 아래부터 잘라 보이고, 금 물림 · 광택을 덮는다.
  // 그림은 보석(40×52) 둘레로 4씩 여유를 둔 48×60. 핏빛 높이(보석 좌표 top)를 그림 좌표 %로 바꿔 자른다(가이드 0.2: 차오름은 코드로)
  const top = 2 + 48 * (1 - pct / 100), cut = (top + 4) / 60 * 100, lvl = top / 52 * 100;
  const surf = pct > 0 && pct < 100;
  return `<span class="hgem hg-art" style="--cut:${cut.toFixed(2)}%;--lvl:${lvl.toFixed(2)}%" aria-hidden="true">
    <img class="hg-img hg-glass" src="img/ui/life/heart_glass.png" alt="" draggable="false">
    <img class="hg-img hg-blood" src="img/ui/life/heart_blood.png" alt="" draggable="false">
    ${surf ? '<i class="hg-surf"></i>' : ""}
    <img class="hg-img hg-top" src="img/ui/life/heart_top.png" alt="" draggable="false">
    <svg class="hg-crack-svg" viewBox="0 0 40 52"><path class="hg-crack" d="M22 20 26 27 23 33 27 41 M15 24 12 31 16 36" fill="none" stroke="#fff" stroke-width=".7"/></svg>
  </span>`;
}

function applyBattleBg() {
  const gArt = document.querySelector(".screen-game > .g-art");
  if (!gArt) return;
  const choice = Prefs.get("battle_bg", "default");
  let useWar = false;
  if (choice === "war") useWar = true;
  else if (choice === "random") useWar = (typeof GRand === "function" && G && G.seed ? GRand() : Math.random()) < 0.5;
  gArt.classList.toggle("bg-war", useWar);
}

function mountBoard() {
  $("#app").innerHTML = `<section class="screen screen-game" id="game"><div class="g-art" aria-hidden="true"></div><div id="board"></div><div id="fx-layer" aria-hidden="true"></div><div id="zoom" class="zoom" hidden></div></section>`;
  boardEl = $("#board");
  applyBattleBg();
  FX.last = null; FX.sprite = null; FX.charOut.clear(); FX.drag = null; FX.pd = null; FX.focusKey = null; FX.hov = null; FX.mx = FX.my = -1;
  boardEl.addEventListener("click", onBoardClick);
  boardEl.addEventListener("dblclick", onDblClick);
  boardEl.addEventListener("pointerdown", onPointerDown);
  boardEl.addEventListener("mouseover", onHover);
  // v2.6: 마지막 마우스 자리 — 화면을 다시 그린 뒤 그 자리의 핸드 카드를 다시 올린다(syncHov)
  boardEl.addEventListener("pointermove", e => { FX.touch = e.pointerType === "touch"; if (!FX.touch) { FX.mx = e.clientX; FX.my = e.clientY; } }, { passive: true });
  boardEl.addEventListener("pointerdown", e => { FX.touch = e.pointerType === "touch"; }, { capture: true, passive: true });   // 2026-11-17 손가락인지(더블탭 대기 · 올림 없음)
  boardEl.addEventListener("mouseleave", () => { FX.inHand = false; FX.mx = FX.my = -1; setHov(null); });
  applyFont();
  render();
}
/* 핸드 더블클릭(또는 번호 키 두 번): 유닛·마법은 왼쪽부터 첫 빈 칸에 올라간다.
   아이템은 장착할 유닛을 골라야 하므로 안내만 (2026-11-22 사용자: 장착할 수 있는 유닛이 하나뿐이어도 바로 장착하지 않는다 — 실수로 붙는다) */
/* v1.8: 더블클릭은 onBoardClick에서 같은 카드를 두 번 누른 간격으로 알아낸다.
   첫 클릭에 화면을 다시 그려 카드 요소가 바뀌므로, 브라우저의 dblclick은 떨어지지 않거나 옆으로 밀려 온 카드에 떨어진다 */
const DBL_MS = 420;
const DBL_TOUCH_MS = 300;   // 2026-11-17 손가락 더블탭 간격 = 한 번 탭이 큰 카드를 띄우기까지 기다리는 시간(안드로이드 기본 더블탭 간격)
function onDblClick(e) { if (e.target.closest(".hand-me")) e.preventDefault(); }
function placeSelected(me, it) {
  const c = C(it);
  if (c.type === "item") {
    const why = canPlay(me, c); if (why) { toast(why, "warn"); return; }
    toast("아이템은 장착할 유닛을 골라야 합니다. 빛나는 유닛 위로 끌어다 놓거나 칸 단축키(Q~T)로 고르세요.", "warn"); return;
  }
  if (c.type !== "hand" && !me.field.includes(null)) { toast("빈 전장이 없습니다.", "warn"); return; }
  if (actPlace(me, it.uid, null)) { G.sel = null; G.inspect = null; }
  render();
}
/* 글꼴 선택 (설정): 한글 후보 글꼴은 Google Fonts에서 받아오고, 인터넷이 없으면 기기 바탕체로 돌아간다 */
const FONTS = [
  { id: "hahmlet", name: "함렛 (Hahmlet)", desc: "획이 또렷한 옛 명조. 기본값", family: '"Hahmlet"' },
  { id: "songmyung", name: "송명 (Song Myung)", desc: "납활자 느낌의 고전 명조", family: '"Song Myung"' },
  { id: "gowun", name: "고운바탕 (Gowun Batang)", desc: "부드럽고 읽기 편한 바탕", family: '"Gowun Batang"' },
  { id: "notoserif", name: "본명조 (Noto Serif KR)", desc: "단정한 현대 명조", family: '"Noto Serif KR"' },
  { id: "system", name: "기기 바탕체", desc: "인터넷 없이도 보이는 기본 글꼴", family: '"Batang", "바탕", "AppleMyungjo"' }
];
/* v3.20.3 카드 이름 글꼴 (설정): 셋 다 게임 폴더에 들어 있어 인터넷 없이(PC · 안드로이드 앱) 나온다 — css/fonts-names.css · fonts/songmyung · fonts/gugi.
   weight는 카드 이름 굵기(예전 이름은 Hahmlet 800이라 너무 굵었다) */
const NAME_FONTS = [
  { id: "songmyung", name: "송명 (Song Myung)", desc: "납활자 느낌의 고전 명조. 기본값", family: '"Song Myung"', weight: 400 },
  { id: "gugi", name: "구기 (Gugi)", desc: "각지고 끝이 갈라진 룬 느낌", family: '"Gugi"', weight: 400 },
  { id: "hahmlet", name: "함렛 얇게 (Hahmlet 600)", desc: "예전 이름 글꼴을 한 단계 얇게", family: '"Hahmlet"', weight: 600 }
];
function applyFont(id, nid) {
  id = id || Prefs.get("font", "hahmlet");
  const f = FONTS.find(x => x.id === id) || FONTS[0];
  document.documentElement.dataset.font = f.id;
  document.documentElement.style.setProperty("--kfont", f.family);
  nid = nid || Prefs.get("namefont", "songmyung");
  const n = NAME_FONTS.find(x => x.id === nid) || NAME_FONTS[0];
  document.documentElement.dataset.namefont = n.id;
  document.documentElement.style.setProperty("--nfont", n.family);
  document.documentElement.style.setProperty("--nweight", String(n.weight));
}
async function showSettings() {
  /* v3.32.4 글꼴 고르기(한글 글꼴 · 카드 이름 글꼴)는 설정 창에서 뺐다. 저장된 값은 그대로 쓰인다(applyFont) */
  const curBg = Prefs.get("battle_bg", "default");
  /* v3.20.4 폰 · 앱에서만: 화면을 얼마나 줄여 보일지(js/mobile.js MobileFit) */
  const mt = typeof MobileFit !== "undefined" ? `<p class="pick-label">폰 글자 크기 <small class="muted">— 화면을 덜 줄여 글자 · 단추를 키웁니다. 크게 할수록 한 화면에 보이는 것은 조금 줄어듭니다</small></p>
    <div class="speed set-mtext">${[["m", "보통"], ["l", "크게 (기본)"], ["xl", "아주 크게"]].map(([v, n]) => `<button type="button" class="btn xs ${MobileFit.level === v ? "on" : ""}" data-mt="${v}">${n}</button>`).join("")}</div>` : "";
  /* v3.32.3 PC에서만: 화면 배치(js/mobile.js AppUI). 폰 · 앱은 늘 앱식 */
  const lay = typeof AppUI !== "undefined" && !document.documentElement.classList.contains("mobile") ? `<p class="pick-label">화면 배치 <small class="muted">— PC 배치: 준비 완료는 가운데 띠, 큰 생명, 대기실에 덱 카드 목록. 앱식: 폰 · 앱과 같은 배치(대기실은 깃발만, 깃발을 누르면 출정 창)</small></p>
    <div class="speed set-layout">${[["classic", "PC 배치 (기본)"], ["app", "앱식"]].map(([v, n]) => `<button type="button" class="btn xs ${AppUI.pref === v ? "on" : ""}" data-lay="${v}">${n}</button>`).join("")}</div>` : "";
  /* 2026-11-27 언어(js/i18n.js): 고르면 그 말로 다시 읽는다(저장 · 판은 그대로). 말 이름은 늘 그 말로 적는다(번역하지 않음) */
  const langs = typeof I18N !== "undefined" ? `<p class="pick-label">언어 <small class="muted" data-i18n-skip>Language · 言語 · 语言</small></p>
    <div class="speed set-lang" data-i18n-skip>${I18N.LANGS.map(([v, n]) => `<button type="button" class="btn xs ${I18N.lang === v ? "on" : ""}" data-lang="${v}" lang="${v}">${n}</button>`).join("")}</div>` : "";
  const html = `<h3>설정</h3>${langs}${mt}${lay}
    <p class="pick-label">연출 속도 <small class="muted">— 전투 장면·카드 이동·띠 모두 같이 빨라지거나 느려집니다 (전투 중에도 바꿀 수 있음)</small></p>
    ${G && G.online ? `<p class="muted small">온라인 대전 중에는 배속을 바꿀 수 없습니다 (늘 ×1).</p>` : `<div class="speed set-speed">${SPEEDS.map(s => `<button type="button" class="btn xs ${(G ? G.speed : Prefs.get("speed", 1)) === s ? "on" : ""}" data-sp="${s}">×${s}</button>`).join("")}</div>`}
    ${document.documentElement.classList.contains("mobile")
      ? `<p class="pick-label">연출 <small class="muted">— 폰 · 앱은 저사양(가장 가벼운 연출)으로 돌아갑니다. 끄기: 공격 · 마법 연출 없이 숫자만 바로 바뀌고 전투가 빨라집니다</small></p>
    <div class="speed set-fx">${[["off", "끄기"], ["low", "저사양 (기본)"]].map(([v, n]) => `<button type="button" class="btn xs ${(Prefs.get("fx", "lite") === "off" ? "off" : "low") === v ? "on" : ""}" data-fx="${v}">${n}</button>`).join("")}</div>`
      : `<p class="pick-label">연출 <small class="muted">— 끄기: 공격 · 마법 연출 없이 피해 숫자 · 체력만 바로 바뀌고 전투가 빨라집니다. 저사양: 가장 간소하게(그림자 · 흐림 최소, 되풀이 빛 멈춤, 불꽃 · 파편 캔버스 없음, 입자 절반). 중간: 부담을 줄인 기본 연출.</small></p>
    <div class="speed set-fx">${[["off", "끄기"], ["low", "저사양"], ["lite", "중간 (기본)"]].map(([v, n]) => `<button type="button" class="btn xs ${Prefs.get("fx", "lite") === v ? "on" : ""}" data-fx="${v}">${n}</button>`).join("")}</div>`}
    <p class="pick-label">전장 배경 <small class="muted">— 대전 화면의 배경 일러스트</small></p>
    <div class="speed set-battle-bg">${[["default", "칠룡환 (기본)"], ["war", "3파전 (거인·용·신)"], ["random", "무작위"]].map(([v, n]) => `<button type="button" class="btn xs ${curBg === v ? "on" : ""}" data-bbg="${v}">${n}</button>`).join("")}</div>
    <p class="pick-label">효과음 <small class="muted">— 누르기·놓기·맞기 소리 (파일 없이 합성, 터치 기기에서는 짧은 진동)</small></p>
    <div class="speed set-sfx">${[["off", "끄기"], ["low", "작게"], ["mid", "보통"]].map(([v, n]) => `<button type="button" class="btn xs ${typeof FEEL !== "undefined" && FEEL.level === v ? "on" : ""}" data-sfx="${v}">${n}</button>`).join("")}</div>
    <p class="pick-label">배경음 <small class="muted">— 입장 화면은 타이틀 곡, 그 밖의 화면(대전 포함)은 열네 곡을 무작위로 이어 틂</small></p>
    <div class="speed set-bgm">${[["off", "끄기"], ["low", "작게"], ["mid", "보통"]].map(([v, n]) => `<button type="button" class="btn xs ${typeof BGM !== "undefined" && BGM.level === v ? "on" : ""}" data-bgm="${v}">${n}</button>`).join("")}</div>${Store.isAdmin() ? `
    <p class="pick-label">턴 시간 제한 <small class="muted">— 관리자만: 준비 단계마다 ${TURN_LIMIT_MS / 1000}초. 끄면 시간이 다 되어도 턴이 넘어가지 않습니다 (지금 판에도 바로 적용)</small></p>
    <div class="speed set-tlimit">${[["on", "켜기 (기본)"], ["off", "끄기"]].map(([v, n]) => `<button type="button" class="btn xs ${(Prefs.get("turnLimitOff", false) === true ? "off" : "on") === v ? "on" : ""}" data-tl="${v}">${n}</button>`).join("")}</div>${typeof Net !== "undefined" && Net.on && Net.token ? `
    <p class="pick-label" data-i18n-skip>서버 봇 <small class="muted">— 관리자만: 온라인 대전에 사람처럼 방을 여는 상대 (0 = 끔, 최대 5). 서버를 다시 켜도 그대로</small></p>
    <div class="speed set-bots" data-i18n-skip>${[0, 1, 2, 3, 4, 5].map(n => `<button type="button" class="btn xs" data-bots="${n}" disabled>${n ? n + "명" : "끄기"}</button>`).join("")}</div>
    <p class="muted small set-bots-st" data-i18n-skip>불러오는 중…</p>` : ""}` : ""}`;
  await modal(html, [{ label: "닫기", value: true, cls: "primary" }], { cls: "wide set-modal", onOpen: w => {
    if (w.querySelector(".set-bots")) botsAdmin(w, null);
    w.addEventListener("click", e => {
      const lg = e.target.closest("[data-lang]");
      if (lg && typeof I18N !== "undefined" && lg.dataset.lang !== I18N.lang) {
        if (G && App.screen === "game") { toast("대전이 끝난 뒤에 언어를 바꿀 수 있습니다.", "warn"); return; }   // 다시 읽으면 판이 끊긴다
        I18N.set(lg.dataset.lang); return;
      }
      const b = e.target.closest("[data-sp]");
      if (b) { if (G) setSpeed(+b.dataset.sp); else Prefs.set("speed", +b.dataset.sp); const sp = G ? G.speed : Prefs.get("speed", 1); w.querySelectorAll("[data-sp]").forEach(x => x.classList.toggle("on", +x.dataset.sp === sp)); }
      const mtb = e.target.closest("[data-mt]");
      if (mtb && typeof MobileFit !== "undefined") { MobileFit.set(mtb.dataset.mt); w.querySelectorAll("[data-mt]").forEach(x => x.classList.toggle("on", x.dataset.mt === MobileFit.level)); }
      const lyb = e.target.closest("[data-lay]");
      if (lyb && typeof AppUI !== "undefined") {
        AppUI.set(lyb.dataset.lay); w.querySelectorAll("[data-lay]").forEach(x => x.classList.toggle("on", x.dataset.lay === AppUI.pref));
        if (App.screen === "lobby" && typeof showLobby === "function") showLobby();   /* 대기실은 바로 다시 그린다. 덱 조정실 · 전장은 다음에 그릴 때 */
      }
      const bbg = e.target.closest("[data-bbg]");
      if (bbg) {
        Prefs.set("battle_bg", bbg.dataset.bbg);
        w.querySelectorAll("[data-bbg]").forEach(x => x.classList.toggle("on", x.dataset.bbg === bbg.dataset.bbg));
        applyBattleBg();
      }
      const fx = e.target.closest("[data-fx]");
      if (fx) { Prefs.set("fx", fx.dataset.fx); if (typeof applyFx === "function") applyFx(fx.dataset.fx); if (typeof Titans !== "undefined" && Titans.lite) Titans.lite(fx.dataset.fx !== "rich"); w.querySelectorAll("[data-fx]").forEach(x => x.classList.toggle("on", x.dataset.fx === fx.dataset.fx)); }
      const f = e.target.closest("[data-sfx]");
      if (f && typeof FEEL !== "undefined") { FEEL.setLevel(f.dataset.sfx); w.querySelectorAll("[data-sfx]").forEach(x => x.classList.toggle("on", x.dataset.sfx === FEEL.level)); }
      const tl = e.target.closest("[data-tl]");
      if (tl && Store.isAdmin()) { Prefs.set("turnLimitOff", tl.dataset.tl === "off"); w.querySelectorAll("[data-tl]").forEach(x => x.classList.toggle("on", x === tl)); }
      const bt = e.target.closest("[data-bots]");
      if (bt && Store.isAdmin()) botsAdmin(w, +bt.dataset.bots);
      const m = e.target.closest("[data-bgm]");
      if (m && typeof BGM !== "undefined") { BGM.setLevel(m.dataset.bgm); w.querySelectorAll("[data-bgm]").forEach(x => x.classList.toggle("on", x.dataset.bgm === BGM.level)); }
    });
  } });
}
/* 2026-12-01 관리자 설정 · 서버 봇(server/bots): 지금 수 · 봇마다 상태를 받아 그리고, n을 주면 그 수로 바꾼다 (POST /api/admin/bots) */
async function botsAdmin(w, n) {
  const st = w.querySelector(".set-bots-st"), btns = w.querySelectorAll("[data-bots]");
  btns.forEach(b => (b.disabled = true));
  let r = null; try { r = await Net.fetch("POST", "/api/admin/bots", n == null ? {} : { count: n }); } catch (e) {}
  if (!w.isConnected) return;
  if (!r || !r.ok) { st.textContent = (r && r.msg) || "서버 봇 상태를 받지 못했습니다."; btns.forEach(b => (b.disabled = false)); return; }
  btns.forEach(b => { b.disabled = !!r.fixed; b.classList.toggle("on", +b.dataset.bots === r.count); });
  const ko = { wait: "방에서 기다림", foe: "상대와 방에", play: "대전 중", rest: "쉬는 중", off: "꺼짐" };
  st.textContent = (r.count ? `켜짐 ${r.count}명` : "꺼짐") + (r.fixed ? " (서버를 --bots로 켜서 고정)" : "") + (r.bots.length ? " · " + r.bots.map(b => `${b.id} ${ko[b.state] || b.state} ${b.w}승 ${b.l}패`).join(" · ") : "");
}
function setSpeed(s) { if (!G) return; if (G.online) return;   /* 2026-11-29 온라인 대전은 배속을 바꿀 수 없다(단추 · 단축키 · 설정 어느 길로도) */ G.speed = s; Prefs.set("speed", s); render(); }
/* v3.32.4 코인 '자동으로 봉인' 단축키(A). 코인 창의 상자가 있으면 그것을 눌러(그 창의 change 처리로 바로 봉인까지), 없으면 설정만 바꾼다 */
function toggleCoinAuto() {
  const box = document.querySelector(".coinstage .cs-auto:not(.cs-noflip) input");
  const on = !Prefs.get("coinAuto", false);
  if (box) { box.checked = on; box.dispatchEvent(new Event("change", { bubbles: true })); } else Prefs.set("coinAuto", on);
  toast(on ? "코인 자동으로 봉인: 켬 (A)" : "코인 자동으로 봉인: 끔 (A)");
}
/* 단축키 (AETHELGARD 참고): 1~9 핸드 고르기 · Q W E R T 칸에 놓기/장착/자리 바꾸기 · C 결정화 · X 소각 · Enter 준비 완료 · Esc 취소 */
const SLOT_KEYS = ["q", "w", "e", "r", "t"];   // v3.32.4 A = 코인 자동으로 봉인 켜고 끄기(toggleCoinAuto)
document.addEventListener("keydown", e => {
  if (!G || !boardEl || !document.body.contains(boardEl)) return;
  if (e.target && /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName)) return;
  if (document.querySelector(".modal-wrap")) return;
  // v1.9: 키를 누르고 있어 자동 반복된 입력(준비 완료 Enter를 길게 누른 것 등)은 코인을 세우지 않는다
  if (FX.coinStop && (e.key === " " || e.key === "Enter")) { e.preventDefault(); if (!e.repeat) FX.coinStop(); return; }
  if (FX.coinReflip && (e.key === "r" || e.key === "R" || e.key === "ㄱ")) { e.preventDefault(); if (!e.repeat) FX.coinReflip(); return; }
  // v3.32.4 A: 코인 '자동으로 봉인' 켜고 끄기 (한글 자판이면 ㅁ). 코인 창이 떠 있으면 그 상자를 바로 바꾼다
  if ((e.key === "a" || e.key === "A" || e.key === "ㅁ") && !e.ctrlKey && !e.metaKey && !e.altKey) { e.preventDefault(); if (!e.repeat) toggleCoinAuto(); return; }
  if (e.key === "Escape") { if (G.sel || G.inspect || FX.peek) { G.sel = null; G.inspect = null; FX.peek = null; render(); } return; }
  const me = G.players[G.viewer];
  if (G.control !== me.idx || G.handoff) return;
  const k = e.key.toLowerCase();
  if (handLocked() && /^[1-9sxc]$/.test(k)) return;   // v1.9: 카드를 뽑는 동안
  // 숫자 키: 처음 누르면 고르기, 고른 카드의 번호를 한 번 더 누르면(더블클릭처럼) 왼쪽부터 빈 칸에 올린다
  if (/^[1-9]$/.test(k)) {
    const it = me.hand[handSlots(me).s.indexOf(+k - 1)]; if (!it) return; e.preventDefault(); G.inspect = null;   // v3.19.4 숫자 = 핸드 자리 번호
    if (G.sel && G.sel.kind === "hand" && G.sel.uid === it.uid) { placeSelected(me, it); return; }
    G.sel = { kind: "hand", uid: it.uid }; sfx("select"); render(); return;
  }
  const si = SLOT_KEYS.indexOf(k);
  if (si >= 0) { e.preventDefault(); const el = boardEl.querySelector(`.frow-bot .slot[data-s="${si}"]`); if (el) onBoardClick({ target: el }); return; }
  if (k === "c" && G.sel && G.sel.kind === "hand") { if (actCrystal(me, G.sel.uid)) G.sel = null; render(); return; }
  if (k === "x" && G.sel) { if (G.sel.kind === "hand" ? actBurnHand(me, G.sel.uid) : actBurnField(me, G.sel.slot)) G.sel = null; render(); return; }
  if (k === "s") { if (actShuffle(me)) { G.sel = null; G.inspect = null; } render(); return; }
  if (k === "enter") { e.preventDefault(); finishPrep(me); }
});

/* 단계가 바뀔 때 가운데에 크게 뜨는 띠 (AETHELGARD의 "내 턴" 띠를 참고)
   hold: 띠 전체 길이를 몇 배로 할지(나타나고 사라지는 빠르기는 그대로). v3.9.2 공격 준비 · 방어 준비 띠는 3배. icon: RITE_ICON 열쇠(atk · def) */
async function phaseBanner(title, sub, cls, ms, hold, icon) {
  if (!G || G.cfg.headless || G.speed === 0 || !fxLayer()) return;
  ms = (ms || 1150) / Math.max(1, G.speed * 0.75);
  const tIn = ms * 0.18, tOut = ms * 0.22;
  ms *= Math.max(1, hold || 1);
  const d = document.createElement("div");
  d.className = "pbanner " + (cls || "");
  // 2026-11-15 공격 준비 = 칼 · 방어 준비 = 방패 그림을 글자 앞에. 그림도 글자와 같은 흰빛 → 띠 색(--bc) 그러데이션 · 같은 빛번짐(b의 drop-shadow)
  const gid = "pbg" + (++phaseBanner.n || (phaseBanner.n = 1));
  const ico = icon && RITE_ICON[icon] ? `<svg class="pb-ico" viewBox="0 0 64 64" aria-hidden="true"><defs><linearGradient id="${gid}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#fff"/><stop offset="1" style="stop-color:var(--bc, #ffd166)"/></linearGradient></defs><g fill="url(#${gid})">${RITE_ICON[icon]}</g></svg>` : "";
  d.innerHTML = `<b>${ico}${esc(title)}</b><small>${esc(sub || "")}</small>`;
  fxLayer().appendChild(d);
  if (RM()) { await wait(Math.min(ms, 600)); d.remove(); return; }
  const a = d.animate([
    { opacity: 0, transform: "translate(-50%, -50%) scaleX(.2)" },
    { opacity: 1, transform: "translate(-50%, -50%) scaleX(1)", offset: tIn / ms },
    { opacity: 1, transform: "translate(-50%, -50%) scaleX(1)", offset: 1 - tOut / ms },
    { opacity: 0, transform: "translate(-50%, -50%) scale(1.12)" }
  ], { duration: ms, easing: "cubic-bezier(.2,.8,.2,1)" });
  await a.finished.catch(() => {}); d.remove();
}
/* 2026-11-15 단계 띠 소리. 공격 준비 띠에 맞춰 에테르 차오름 · 유지비 (따로 보이는 연출이 없어서 띠에 붙임) */
function bannerSfx(b) {
  sfx(G.phase === "combat" ? "banner_combat" : b[2] === "foe" ? "banner_foe" : G.phase === "atkPrep" ? "banner_atk" : "banner_def");
  // 2026-11-15 v3.69 [레어 오라]: 전투가 시작될 때 전장에 오라를 가진 레어 유닛이 있으면 한 번
  if (G.phase === "combat" && G.players.some(p => p.field.some(it => it && it.t && it.t.alive !== false && C(it).gift && C(it).gift.aura > 0))) setTimeout(() => sfx("aura", 0.7), 450);
  if (G.phase === "atkPrep" && b[2] !== "foe") { setTimeout(() => sfx("ether_gain", 0.7), 300); if (upkeepOf(G.players[G.viewer]) > 0) setTimeout(() => sfx("upkeep", 0.7), 750); }
}
function bannerFor(phase) {
  const A = G.players[G.attacker], D = opp(A), me = G.players[G.viewer];
  const mine = p => G.mode === "ai" ? p.idx === 0 : true;
  /* AI 대전: 내 화면에는 내 단계만. 상대가 준비하는 동안은 "상대 차례"로만 보인다 */
  const pi = phase === "atkPrep" ? G.attacker : phase === "defPrep" ? 1 - G.attacker : -1;
  if (G.mode === "ai" && pi >= 0 && pi !== 0) return [phase === "atkPrep" ? `라운드 ${roundOf(G.turn)} · 상대 차례` : "상대 차례", `${G.players[pi].name}이(가) 준비하고 있습니다`, "foe"];
  if (G.online && pi >= 0 && pi !== G.me) return phase === "atkPrep" ? [`라운드 ${roundOf(G.turn)} · 상대 공격`, `${A.name}이(가) 준비하고 있습니다`, "foe", "atk"] : null;   // 2026-11-30 온라인: 공격 준비 띠는 공격하는 사람만 · 방어 준비 띠는 방어하는 사람만. 상대가 공격하는 턴은 "상대 공격" 띠로 알린다(사용자)
  /* 2026-12-01 내 공격 · 방어 준비 띠 = 라운드를 크게(사용자 — "공격 준비" · "방어 준비" 글은 뺌). 칼 · 방패 그림이 공격 · 방어를 알린다 */
  if (phase === "atkPrep") return [`ROUND ${roundOf(G.turn)}`, `${A.name}${A.group ? " · " + GROUPS[A.group].name : ""}`, mine(A) && G.mode === "ai" ? "me" : G.mode === "ai" ? "foe" : "atk", "atk"];   // [3] 띠 그림(RITE_ICON)
  if (phase === "defPrep") return [`ROUND ${roundOf(G.turn)}`, `${D.name}${D.group ? " · " + GROUPS[D.group].name : ""}`, mine(D) && G.mode === "ai" ? "me" : G.mode === "ai" ? "foe" : "def", "def"];
  if (phase === "combat") return ["전투", `${A.name} → ${D.name}`, "combat"];
  return null;
}
function instOfEl(el) { const u = el.closest("[data-uid]"); return u && G ? G.reg[+u.dataset.uid] : null; }
function statGlyphs(text) { return esc(String(text)).replace(/⚔/g, statIco("a")).replace(/⛨/g, statIco("d")).replace(/♥/g, statIco("h")); }
/* v3.14 타격감: 이 수에서 대상마다 받은 것 { dmg, kill, crit, blocked, life } — 숫자(floats)와 이 수의 상태(snap)로 센다. 연출에만 쓴다 */
function impOf(s) {
  const m = {};
  for (const [tg, text, cls] of s.floats || []) {
    if (/\blightmote\b/.test(cls || "")) continue;   // v3.90 새벽빛 빛 알갱이는 타격이 아님
    const k = String(tg), c = cls || "", o = m[k] || (m[k] = { dmg: 0 });
    if (/\bdmg\b/.test(c)) { if (/치명/.test(text)) o.crit = true; else { const n = String(text).match(/(\d+)\s*$/); if (n) o.dmg += +n[1]; } }
    else if (/\b(miss|shield)\b/.test(c)) o.stopped = true;
    if (/\bblock\b/.test(c)) o.guard = true;   // v3.62.1 보호막 · 가호가 막음(일부만 막혀 피해가 남아도 막는 빛을 보인다, js/impact.js guard)
  }
  const U = (s.snap && s.snap.units) || {};
  for (const k in m) {
    const o = m[k];
    if (U[k] && U[k].alive === false) o.kill = true;
    if (!o.dmg && !o.crit && o.stopped) o.blocked = true;
    if (/^life/.test(k)) o.life = true;
  }
  return m;
}
const impInfo = key => (G && G.fx && G.fx.imp && G.fx.imp[String(key)]) || {};
/* v3.18.1 떠오르는 글자를 명판으로 띄울지와 그 모양. 한글이 없거나(숫자 · 기호뿐) 코인 수치(cpop) · 겨눔(aim)이면 null.
   "수호 ⛨+2" → 명판 "수호" + 숫자 "⛨+2". "소환 · 이번 턴"처럼 숫자가 없으면 명판만.
   빛깔: 반격 = 금(피해여도), 대가 = 핏빛, 그 밖은 cls — dmg 핏빛 · heal 초록 · shield 하늘 · debuff 보라 · miss 은 · buff와 나머지 금 */
function plateParts(text, cls) {
  const s = String(text), c = cls || "";
  if (!/[가-힣]/.test(s) || /\b(cpop|aim)\b/.test(c)) return null;
  const m = /^([가-힣][가-힣\s·]*?)\s*([^가-힣\s·][^가-힣]*)?$/.exec(s);
  const tag = m ? m[1].trim() : s.trim(), num = m && m[2] ? m[2].trim() : "";
  const tone = /\baura\b/.test(c) ? "t-aura" : tag === "반격" ? "t-gold" : tag === "대가" ? "t-blood"
    : /\bdmg\b/.test(c) ? "t-blood" : /\bheal\b/.test(c) ? "t-heal" : /\bshield\b/.test(c) ? "t-ice"
    : /\bdebuff\b/.test(c) ? "t-hex" : /\bmiss\b/.test(c) ? "t-silver" : "t-gold";
  return { tag, num, tone };
}
/* 2026-11-15 떠오르는 효과 글자 → 효과음 (엔진의 fl(...) 은 모두 여기로 온다). 겹치는 block · crit · buff 등은 다른 곳에서 이미 남 */
const FLOAT_SFX = [
  [/^빗나감/, "miss"], [/^가시 −/, "thorns"], [/^수호/, "guard"], [/^(관통|꿰뚫기 −)/, "pierce"], [/^연쇄/, "chain"],
  [/^무효$/, "negate"], [/^빼앗김/, "steal"], [/^강화 해제/, "cleanse"], [/^(충전|플라즈마) \d/, "charge"], [/^♥1 ⚔/, "rage"], [/^(다시 )?자람/, "regrow"],
  // v3.65 마족: [출혈] 걸림 = 약화, [흡혈] = 치유, [강탈] 다음 턴 에테르 = 에테르 얻음. 출혈 깎임은 2026-11-15부터 전용 소리 bleed
  [/^출혈 −/, "bleed"], [/^출혈 \d/, "debuff"], [/^제물 증표/, "mark"], [/^흡혈/, "heal"], [/^강탈 ·/, "ether_gain"],
  [/^공포 \d/, "fear"], [/^역병/, "plague"],   // v3.95 마족 [저주]: 공포 N 걸림 · 역병 N 걸림 · 발동 · 옮음 (engine a1Curse)
  // 2026-11-15 v3.68~v3.74 새 능력 전용 소리 (audio/sfx/<키>, tools/sfx/sfx_common.json combat)
  [/^화상 −/, "burn_burst"], [/^불씨 −/, "burn_burst"], [/^화상 \d/, "scorch"], [/^불씨( 옮겨붙음)?$/, "scorch"], [/^불길 · 재생 멈춤/, "burn"],
  [/^재생/, "regen"], [/^치유 \+/, "mend"], [/^바다의 보호/, "sea_guard"], [/^가호/, "ward"], [/^정화/, "purify"], [/^굳건/, "firm"], [/^후퇴$/, "retreat"],
  [/^마력 \d/, "charge"], [/^오라/, "aura"],   // 2026-11-16 레어 오라가 켜지거나 커짐 (engine step · 준비 단계 auraPrepPulse)
  // v3.81 스페셜 아이템 능력 전용 소리
  [/^불꽃 사냥/, "huntfire"], [/^되받기 −/, "riposte"], [/^과부하/, "overload"], [/^포식/, "devour"], [/^뿌리 흡수/, "drain"], [/^밀물/, "flow"], [/^썰물/, "flow"], [/^너울/, "retreat"], [/^심판/, "judge"], [/^경계의 화살 −/, "sentry"], [/^표식/, "mark"]
];
function floatSfx(target, s, c) {
  if (/^심판/.test(s)) return "judge";
  if (/^life\d$/.test(String(target)) && /\bheal\b/.test(c)) return "life_heal";
  if (/^보호막/.test(s) && /\bblock\b/.test(c)) return "shield_break";
  if (/\bignite\b/.test(c)) return "ignite";   // v3.73 [점화] 불씨 (엔진 gbIgnite → gbScorch cls "ignite")
  if (/\bfarmor\b/.test(c)) return "flame_armor";   // v3.73 [화염 갑주]가 붙인 화상 (엔진 gbArmor)
  if (/\baim\b/.test(c)) return "snipe";
  for (const [re, k] of FLOAT_SFX) if (re.test(s)) return k;
  return null;
}
/* v3.66.2 [축전] 플라즈마: 발동한 마법 카드가 깨지며 그 빛이 [축전] 유닛으로 빨려 든다 (엔진 uOnCast의 float cls "plasma from-<마법 uid>").
   transform · opacity만 움직인다(폰 가볍게). 마법 카드가 이미 없으면 유닛만 번쩍인다 */
function plasmaDrain(fromUid, el, layer) {
  if (RM()) return;
  const src = uidEl(fromUid), tr = el.getBoundingClientRect(), tx = tr.left + tr.width / 2, ty = tr.top + tr.height * 0.42;
  if (src && src !== el) {
    const sr = src.getBoundingClientRect(), sx = sr.left + sr.width / 2, sy = sr.top + sr.height / 2;
    src.animate([{ filter: "none", transform: "none" }, { filter: "brightness(1.8) drop-shadow(0 0 10px #8fdcff)", transform: "scale(1.04) rotate(-1deg)", offset: 0.35 }, { filter: "none", transform: "none" }], { duration: 520, easing: "ease-out" });
    const nS = fxLow() ? 7 : 14;   // 폰 · 저사양은 반만
    for (let i = 0; i < nS; i++) {
      const d = document.createElement("i"); d.className = "plasma-spark" + (i % 3 ? "" : " big");
      const ox = (Math.random() - 0.5) * sr.width * 0.8, oy = (Math.random() - 0.5) * sr.height * 0.7;
      d.style.left = (sx + ox) + "px"; d.style.top = (sy + oy) + "px"; layer.appendChild(d);
      const mx = (sx + ox + tx) / 2 + (Math.random() - 0.5) * 120, my = Math.min(sy + oy, ty) - 40 - Math.random() * 60;
      const a = d.animate([
        { transform: "translate(-50%,-50%) scale(.4)", opacity: 0 },
        { transform: "translate(-50%,-50%) scale(1.3)", opacity: 1, offset: 0.18 },
        { transform: `translate(calc(-50% + ${mx - sx - ox}px), calc(-50% + ${my - sy - oy}px)) scale(1)`, opacity: 1, offset: 0.55 },
        { transform: `translate(calc(-50% + ${tx - sx - ox}px), calc(-50% + ${ty - sy - oy}px)) scale(.3)`, opacity: 0.2 }
      ], { duration: 620 + i * 25, delay: i * 18, easing: "cubic-bezier(.5,0,.75,.4)", fill: "both" });
      a.onfinish = () => d.remove(); setTimeout(() => d.remove(), 1500);
    }
  }
  setTimeout(() => { if (el.isConnected) el.animate([{ filter: "none" }, { filter: "brightness(1.6) drop-shadow(0 0 14px #7fd6ff)", offset: 0.3 }, { filter: "none" }], { duration: 560, easing: "ease-out" }); }, src ? 640 : 0);
}
function floatAt(target, text, cls, row) {   // row: 해로운 효과 차례(harmStages) — 뒤 차례일수록 조금 아래에서 떠올라 앞 글자와 겹치지 않게
  if (!G || G.cfg.headless || G.speed === 0) return;
  if (/\blightmote\b/.test(cls || "")) { lightMote(target, String(text), cls); return; }   // v3.90 새벽빛 빛 알갱이 (글자 명판 없이)
  const el = typeof target === "number" ? uidEl(target) : $("#" + target);
  const layer = fxLayer();
  if (!el || !layer) return;
  { const fm = /\bfrom-(\d+)\b/.exec(cls || ""); if (fm && /\bplasma\b/.test(cls)) plasmaDrain(+fm[1], el, layer); }
  { const fk = floatSfx(target, String(text), cls || ""); if (fk) sfx(fk, 0.8); }
  const r = el.getBoundingClientRect();
  const f = document.createElement("div");
  f.className = "float " + (cls || "");
  // v1.4.4: 떠오르는 글자 속 ⚔ ⛨ ♥ 기호는 카드와 같은 아이콘(칼 · 음영 방패 · 핏방울)으로
  f.innerHTML = statGlyphs(text);
  // v3.18.1 효과 명판: 한글 낱말이 든 떠오르는 글자는 모두 명판(Hahmlet 800 금속 광택 · 양옆 선과 마름모 · 찍히는 움직임 · 베는 사선) 위에,
  //   뒤따르는 숫자 · 스탯 기호는 그 아래에 띄운다. 빛깔은 plateParts가 cls로 고른다(v3.12.3 "반격" · v3.12.7 "대가" 명판을 모든 효과로 넓힘).
  //   새 효과 글자도 따로 할 일 없이 여기서 명판이 된다 — 한글을 Cinzel · 바탕체 맨 글씨로 띄우지 않는다 (스타일 가이드 2.9)
  const pm = plateParts(text, cls);
  if (pm) {
    f.classList.add("plate", pm.tone); if (pm.tag.length > 4) f.classList.add("long");
    f.innerHTML = `<span class="fl-tag"><i></i><b>${esc(pm.tag)}</b><i></i></span>` + (pm.num ? `<span class="fl-num">${statGlyphs(pm.num)}</span>` : "");
  }
  if (/\bcpop\b/.test(cls || "")) {
    // v1.9.5 코인으로 바뀐 값: 캐릭터 위에 +N(연두) / −N(빨강). 같은 카드에 여러 개면 아래로 쌓고 0.12초씩 늦게
    const now = performance.now(), st = FX.popStack || (FX.popStack = {}), key = String(target);
    if (!st[key] || now - st[key].t > 400) st[key] = { n: 0, t: now };
    const n = st[key].n++; st[key].t = now;
    const art = el.querySelector(".c-art") || el, ar = art.getBoundingClientRect();
    f.style.left = (ar.left + ar.width / 2) + "px";
    f.style.top = (ar.top + ar.height * 0.4) + "px";
    f.style.setProperty("--pi", n);
    layer.appendChild(f);
    const sk = { "⚔": "a", "⛨": "d", "♥": "h" }[String(text).trim()[0]], up = !/\bdown\b/.test(cls), sb = sk && el.querySelector(".st-" + sk);
    if (sb && !RM()) setTimeout(() => sb.isConnected && sb.animate([{ scale: "1", filter: "none" }, { scale: "1.5", filter: `drop-shadow(0 0 8px ${up ? "#a6f04a" : "#ff4b3e"}) brightness(1.4)`, offset: 0.3 }, { scale: "1", filter: "none" }], { duration: 650, easing: "cubic-bezier(.2,.8,.3,1)" }), n * 120 + 120);
    setTimeout(() => f.remove(), 2400 + n * 120);
    return;
  }
  if (/\baim\b/.test(cls || "")) {
    // v3.9.11 [사격] 겨눔: 대상 이름을 카드 위쪽에 흔들림 없이 (곧 뜰 피해 숫자와 겹치지 않게)
    f.style.left = (r.left + r.width / 2) + "px";
    f.style.top = (r.top + r.height * 0.1) + "px";
    layer.appendChild(f);
    setTimeout(() => f.remove(), 1700);
    return;
  }
  // v3.14 피해 숫자는 크게 찍혔다 눌리고 튄다(css/impact.css). 피해가 클수록 크게
  // 2026-12-01 연출 통일: 원인 이름이 붙은 피해("가시 −2" · "반격 −5" · "출혈 −1")도 같은 숫자 · 같은 움직임 — 이름은 그 위 작은 명판(imp-plate)
  if (/\bdmg\b/.test(cls || "")) { const n = +((String(text).match(/(\d+)\s*$/) || [])[1] || 0);
    if (!pm) { f.classList.add("imp-num"); f.style.setProperty("--pw", Math.min(1, n / 8).toFixed(2)); f.style.setProperty("--rz", (Math.random() * 16 - 8).toFixed(1) + "deg"); }
    else if (/[−-]\d+\s*$/.test(String(text))) { f.classList.add("imp-plate"); f.style.setProperty("--pw", Math.min(1, n / 8).toFixed(2)); } }
  f.style.left = (r.left + r.width / 2 + (Math.random() * 20 - 10)) + "px";
  f.style.top = (r.top + r.height * 0.42 + (row ? row * 18 : Math.random() * 20 - 10)) + "px";
  layer.appendChild(f);
  setTimeout(() => f.remove(), 1700);
}

/* ---------- 코인 던지기 화면 (유닛과 유닛이 맞붙을 때) ----------
   v1.6.1: 내 코인 창과 상대 코인 창이 따로 마주 선다 (내 창은 왼쪽, 상대 창은 오른쪽).
   결과는 엔진이 이미 정했다. 각 창의 코인은 그 주인이 세운다: 사람은 "운명 봉인"을 누르고(Space · Enter),
   컴퓨터는 스스로 잠시 뒤에 세운다. 누구든 6.5초가 지나면 저절로 멈춘다(창 아래 모래띠가 줄어든다, v1.9: 5초 → 8초, v1.9.1: 6.5초).
   양쪽이 다 멈추면 "코인 뒤집기": 손해 본 코인(+ 코인은 뒷면, v3.12.5 − 코인은 앞면)을 그 유닛의 주인이 누르면 에테르 1을 내고 그 코인만 다시 던진다 (교전마다 한 번).
   뒤집지 않으려면 "운명 수락". 컴퓨터도 같은 규칙으로 뒤집는다. 돌려주는 값: 뒤집은 코인 목록 [{p, uid, idx, heads}] */
const COIN_LIMIT_MS = 6500;   // v1.9: 5초 → 8초, v1.9.1: 8초 → 6.5초
const COIN_CARD_REF = 252;   // 2026-12-01 코인 창 크기의 기준 — 1920×1080 PC 전장 칸(카드) 높이. 이 높이에서 창이 1.25배(coinClash fitStage)
const REFLIP_LIMIT_MS = 8000;   // 2026-11-17 다시 굴릴지 고르는 시간 — 지나면 "굴리지 않고 넘어가기"(에테르 안 씀). 전에는 고르는 단계에 시간제한이 없어 안 누르면 판이 멈췄다
/* v3.12.5 − 동전: 같은 동전에 묶인 공·방·체 값의 합이 − 이면 앞면이 손해다 → 다시 굴릴 수 있는 면이 앞면.
   2026-11-22 맞바꿈 코인(한 동전에 + · − 가 함께, 예: 방어 +1 · 공격 −1)은 그 맞붙음에서 쓰는 값으로 가린다(who: "a" 공격하는 유닛 · "d" 방어하는 유닛) —
   공격할 때는 공격 몫, 방어할 때는 방어 · 체력 몫의 부호. 그 몫이 없거나 0이면 합의 부호. 사람 · 컴퓨터 모두 이 셈으로 손해인 면에서만 다시 굴린다 */
function coinSwap(o) { return o.parts.some(k => k.v > 0) && o.parts.some(k => k.v < 0); }
function coinNeg(o, who) { const sum = f => o.parts.reduce((s, k) => s + (f(k) ? k.v : 0), 0); return ((coinSwap(o) && sum(k => (k.st === "a") === (who === "a"))) || sum(() => true)) < 0; }
function coinBad(o, who) { return coinNeg(o, who) ? !!o.heads : !o.heads; }
function canReflip(pIdx) { const p = G.players[pIdx]; return !!p && ether(p) >= 1; }
/* v2.7 코인 앞면: 에테리온 문장(SIGIL과 같은 짜임). 바깥 구슬 테에 거인의 돌 일곱 · 고리에 용의 보석 일곱(동쪽은 빈 홈에 ?) · 가운데 신의 다섯 꼭짓점 별 · 한가운데 아르케(빈 원).
   금화(.cs-heads) 위에 판 무늬(어두운 홈 + 오른쪽 아래 밝은 턱), 색은 보석에만. viewBox -50..50 */
const COIN_CREST = (() => {
  let svg = "";
  return () => {
    if (svg) return svg;
    const S = SIGIL, f = S.f, pt = (d, r) => S.pt(d, r);
    const seats = typeof SEATS !== "undefined" ? SEATS : [{ ang: 0, el: "earth" }, { ang: 45, el: "wind" }, { ang: 90, el: null }, { ang: 135, el: "fire" }, { ang: 180, el: "water" }, { ang: 225, el: "forest" }, { ang: 270, el: "metal" }, { ang: 315, el: "lightning" }];
    const INK = "#2a1c04", HI = "#fff3c9", DEEP = "#8a6220";   // 금화(.cs-heads)의 글자색 · 밝은 끝 · 어두운 끝
    const cut = (d, w, k = 1) => `<g fill="none" stroke-linecap="round" stroke-linejoin="round" stroke-width="${w}"><g stroke="${HI}" stroke-opacity="${f(.6 * k)}" transform="translate(.55 .7)">${d}</g><g stroke="${INK}" stroke-opacity="${f(.5 * k)}">${d}</g></g>`;
    const raise = (d, k = 1) => `<g fill="${INK}" fill-opacity="${f(.45 * k)}" transform="translate(.5 .65)">${d}</g><g fill="${HI}" fill-opacity="${f(.6 * k)}" transform="translate(-.35 -.45)">${d}</g><g fill="${DEEP}" fill-opacity="${f(.35 * k)}">${d}</g>`;
    const R = 28.5;
    // 거인 일곱: 테의 돌 (돌 사이에만 구슬)
    const GA = S.GIANTS.map((_, k) => k * 360 / 7);
    const nearStone = a => GA.some(g => { const d = Math.abs(((a - g) % 360 + 540) % 360 - 180); return d < 9.5; });
    const beads = Array.from({ length: 56 }, (_, i) => i * 360 / 56).filter(a => !nearStone(a)).map(a => { const [x, y] = pt(a, 42); return `<circle cx="${x}" cy="${y}" r="1.15"/>`; }).join("");
    const stones = GA.map(a => `<path d="${S.stone(a, 38.6, 45.6, 6.6, 6)}"/>`).join("");
    const stoneLines = GA.map(a => `<path d="M${pt(a - 3, 42.1).join(",")}L${pt(a + 3, 42.1).join(",")}"/>`).join("");
    // 용 일곱: 고리(동쪽 양옆은 끊긴 점선) + 보석
    const ring = `<path d="${S.arc(142, 398, R)}"/><path d="${S.arc(52, 128, R)}" stroke-dasharray=".1 2.4" stroke-width="1.7"/>`;
    const studs = [0, 3, 4, 5, 6, 7].map(k => { const a = 22.5 + k * 45, [x, y] = pt(a, R); return `<path d="M${x},${f(y - 1.7)}L${f(x + 1.3)},${y}L${x},${f(y + 1.7)}L${f(x - 1.3)},${y}Z" transform="rotate(${a} ${x} ${y})"/>`; }).join("");
    const gems = seats.map(s => {
      const [x, y] = pt(s.ang, R);
      if (!s.el) return `<circle cx="${x}" cy="${y}" r="4.6" fill="${INK}" fill-opacity=".38"/><circle cx="${x}" cy="${y}" r="4.6" fill="none" stroke="${INK}" stroke-opacity=".55" stroke-width=".7" stroke-dasharray="1.2 1.1"/><text x="${x}" y="${f(y + 2.3)}" text-anchor="middle" font-family="Cinzel, Georgia, serif" font-weight="900" font-size="6.6" fill="${HI}" fill-opacity=".85">?</text>`;
      return `<circle cx="${f(x + .5)}" cy="${f(y + .6)}" r="5" fill="${HI}" fill-opacity=".5"/><circle cx="${x}" cy="${y}" r="5" fill="${INK}" fill-opacity=".6"/><circle cx="${x}" cy="${y}" r="3.5" fill="${ELEMENTS[s.el].color}"/><circle cx="${x}" cy="${y}" r="3.5" fill="url(#csGemShade)"/><circle cx="${f(x - 1.2)}" cy="${f(y - 1.3)}" r=".95" fill="#fff" fill-opacity=".85"/>`;
    }).join("");
    // 신 다섯: 꼭짓점 별. 꼭짓점마다 한쪽은 밝고 한쪽은 그늘
    const st = S.star(20, 6.3);
    const facets = st.out.map((t, k) => { const l = st.inn[(k + 4) % 5], r = st.inn[k]; return `<path d="M0,0L${l.join(",")}L${t.join(",")}Z" fill="${HI}" fill-opacity=".72"/><path d="M0,0L${t.join(",")}L${r.join(",")}Z" fill="${INK}" fill-opacity=".42"/>`; }).join("");
    const tips = "";
    svg = `<svg class="cs-crest" viewBox="-50 -50 100 100" aria-hidden="true"><defs><radialGradient id="csGemShade" cx=".35" cy=".3" r=".75"><stop offset="0" stop-color="#fff" stop-opacity=".35"/><stop offset=".55" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".45"/></radialGradient></defs>`
      + cut(`<circle r="46"/><circle r="38"/>`, 1)
      + `<g fill="${HI}" fill-opacity=".55" transform="translate(-.35 -.45)">${beads}</g><g fill="${INK}" fill-opacity=".45" transform="translate(.4 .5)">${beads}</g>`
      + raise(stones) + cut(stoneLines, .7)
      + cut(`<circle r="22.5"/>`, .6, .55) + cut(ring, 1.5) + `<g fill="${INK}" fill-opacity=".5">${studs}</g>`
      + facets + tips
      + `<circle r="3.6" fill="#e0b34f"/><circle r="3.6" fill="none" stroke="${HI}" stroke-opacity=".7" stroke-width=".9" transform="translate(.5 .6)"/><circle r="3.6" fill="none" stroke="${INK}" stroke-opacity=".6" stroke-width=".9"/>` + gems   /* 아르케: 빈 원 — 별의 꼭짓점이 모이는 한가운데를 아무것도 없는 금 바탕으로 덮고 테만 판다 */ + `</svg>`;
    return svg;
  };
})();
/* v2.4.6 코인 뒷면: 빈 자리 — 에테리온 문장의 뒷면(v2.7부터 테에 거인의 돌 일곱: 용이 떠나도 몸은 남는다). 보석이 빠진 일곱 홈과 끊긴 고리, 가운데는 여덟 번째 자리(오블리온이 남긴 빈 땅)의 갈라진 구멍.
   "빈 땅의 관문에서 가끔 빛이 새어 나온다"(지도 세계 탭 VI장) — 구멍 한가운데 에테르 하늘빛 한 점. 다시 던지기(에테르 1)와 같은 색.
   잿빛 뒷면(.cs-tails) 위에 판다. 앞면을 세로축으로 뒤집은 자리라 방위는 좌우가 바뀐다. viewBox -50..50 */
const COIN_BACK = (() => {
  let svg = "";
  return () => {
    if (svg) return svg;
    const seats = typeof SEATS !== "undefined" ? SEATS : [{ ang: 0, el: "earth" }, { ang: 45, el: "wind" }, { ang: 90, el: null }, { ang: 135, el: "fire" }, { ang: 180, el: "water" }, { ang: 225, el: "forest" }, { ang: 270, el: "metal" }, { ang: 315, el: "lightning" }];
    const f = n => +n.toFixed(2);
    const pt = (deg, r) => { const a = (deg - 90) * Math.PI / 180; return [f(Math.cos(a) * r), f(Math.sin(a) * r)]; };
    const HI = "#b9b9c8", INK = "#000", ETH = "#8fdcff";   // 뒷면(.cs-tails)의 글자색 · 판 홈 · 에테르(--ether)
    const cut = (d, w, k = 1) => `<g fill="none" stroke-linecap="round" stroke-linejoin="round" stroke-width="${w}"><g stroke="${HI}" stroke-opacity="${f(.42 * k)}" transform="translate(.55 .7)">${d}</g><g stroke="${INK}" stroke-opacity="${f(.5 * k)}">${d}</g></g>`;
    const R = 28.5;
    const GA = typeof SIGIL !== "undefined" ? SIGIL.GIANTS.map((_, k) => k * 360 / 7) : [];
    const nearStone = a => GA.some(g => Math.abs(((a - g) % 360 + 540) % 360 - 180) < 9.5);
    const beads = Array.from({ length: 56 }, (_, i) => i * 360 / 56).filter(a => !nearStone(a)).map(a => { const [x, y] = pt(a, 42); return `<circle cx="${x}" cy="${y}" r="1.15"/>`; }).join("");
    const stones = GA.map(a => `<path d="${SIGIL.stone(a, 38.6, 45.6, 6.6, 6)}"/>`).join(""), stoneLines = GA.map(a => `<path d="M${pt(a - 3, 42.1).join(",")}L${pt(a + 3, 42.1).join(",")}"/>`).join("");
    // 보석이 빠진 일곱 홈 (앞면의 좌우 거울)
    const sockets = seats.filter(s => s.el).map(s => { const [x, y] = pt(360 - s.ang, R); return `<circle cx="${f(x + .5)}" cy="${f(y + .6)}" r="4.3" fill="${HI}" fill-opacity=".3"/><circle cx="${x}" cy="${y}" r="4.3" fill="${INK}" fill-opacity=".5"/><circle cx="${f(x + .6)}" cy="${f(y + .7)}" r="2.2" fill="${HI}" fill-opacity=".12"/>`; }).join("");
    // 고리: 홈 사이마다 끊긴 점선
    const ring = `<circle r="${R}" stroke-dasharray=".1 2.5"/>`;
    // 가운데 여덟 번째 자리: 점선 테 + 갈라진 구멍
    const C = 13;
    const cracks = [[12, [[C, 0], [17, 3], [20, -2], [24, 2]]], [80, [[C, 0], [16, -3], [19.5, 1]]], [148, [[C, 0], [18, 2], [21, -1.5], [25.5, 1]]], [205, [[C, 0], [16.5, -2], [19, 2.5]]], [262, [[C, 0], [17.5, 2], [22, -1]]], [318, [[C, 0], [15.5, 2.5], [18.5, -1]]]]
      .map(([a, ps]) => "M" + ps.map(([r, da]) => pt(a + da * 1.6, r).join(",")).join("L")).map(d => `<path d="${d}"/>`).join("");
    const hole = `<circle r="${C + 2.4}" fill="none" stroke="${HI}" stroke-opacity=".5" stroke-width=".9" stroke-dasharray="1.6 1.4"/>`
      + `<circle r="${C}" fill="url(#csVoid)"/>`
      + `<circle r="${C}" fill="none" stroke="${INK}" stroke-opacity=".6" stroke-width="1"/><circle r="${C}" fill="none" stroke="${HI}" stroke-opacity=".35" stroke-width=".7" transform="translate(.5 .6)"/>`
      + `<circle r="6.5" fill="none" stroke="${HI}" stroke-opacity=".16" stroke-width=".6" stroke-dasharray=".8 1.6"/>`
      + `<circle r="5" fill="url(#csLeak)"/><path d="M0,-3.6L.7,-.7L3.6,0L.7,.7L0,3.6L-.7,.7L-3.6,0L-.7,-.7Z" fill="${ETH}" fill-opacity=".9"/><circle r=".9" fill="#fff"/>`;
    svg = `<svg class="cs-crest cs-back" viewBox="-50 -50 100 100" aria-hidden="true"><defs>`
      + `<radialGradient id="csVoid"><stop offset="0" stop-color="#000" stop-opacity=".75"/><stop offset=".7" stop-color="#000" stop-opacity=".55"/><stop offset="1" stop-color="#000" stop-opacity=".3"/></radialGradient>`
      + `<radialGradient id="csLeak"><stop offset="0" stop-color="${ETH}" stop-opacity=".55"/><stop offset="1" stop-color="${ETH}" stop-opacity="0"/></radialGradient></defs>`
      + cut(`<circle r="46"/><circle r="38"/>`, 1)
      + `<g fill="${HI}" fill-opacity=".4" transform="translate(-.35 -.45)">${beads}</g><g fill="${INK}" fill-opacity=".5" transform="translate(.4 .5)">${beads}</g>`
      + `<g fill="${INK}" fill-opacity=".45" transform="translate(.5 .65)">${stones}</g><g fill="${HI}" fill-opacity=".35" transform="translate(-.35 -.45)">${stones}</g><g fill="#2a2a36" fill-opacity=".55">${stones}</g>` + cut(stoneLines, .7)
      + cut(ring, 1.5, .8) + sockets + cut(cracks, .8) + hole + `</svg>`;
    return svg;
  };
})();
/* v3.9.2 마법 코인: 마법이 발동할 때 효과마다 던진 코인을 돌렸다가 세워 보인다.
   면은 엔진(castSpell)이 이미 정했다. 유닛 코인과 달리 봉인·다시 던지기는 없다 */
function spellCoinFx(info) {
  return new Promise(res => {
    const myG = G, layer = fxLayer();
    if (!layer || G.speed === 0 || !info.sets || !info.sets.length) { res(); return; }
    const k = kSpeed(), c = CARDS[info.id];
    const coinHTML = () => `<div class="cs-coin spinning"><div class="cs-face cs-heads">${COIN_CREST()}</div><div class="cs-face cs-tails">${COIN_BACK()}</div></div>`;
    const st = document.createElement("div");
    st.className = "spellcoin";
    st.innerHTML = `<div class="sc-title">${esc(c ? c.name : "마법")}<small>코인</small></div>`
      + info.sets.map(o => `<div class="sc-row"><div class="sc-what">${esc(o.label)} <b>${o.gate ? "앞면이면 발동" : sgnNum(o.v)}</b><small>× ${o.faces.length}</small></div><div class="cs-coins">${o.faces.map(coinHTML).join("")}</div><div class="sc-res"></div></div>`).join("");
    layer.appendChild(st);
    st.animate([{ opacity: 0, transform: "translate(-50%, -46%) scale(.9)" }, { opacity: 1, transform: "translate(-50%, -50%) scale(1)" }], { duration: 220 * k, easing: "cubic-bezier(.2,.8,.2,1)" });
    const alive = () => G === myG && st.isConnected;
    const end = () => { if (st.isConnected) st.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 240 * k, fill: "forwards" }).onfinish = () => st.remove(); res(); };
    const rows = Array.from(st.querySelectorAll(".sc-row"));
    const all = [];
    rows.forEach((r, ri) => r.querySelectorAll(".cs-coin").forEach((el, ci) => all.push({ el, heads: info.sets[ri].faces[ci] })));
    const SPIN = 650, GAP = 170, LAND = 560;
    sfx("coin_flip");
    all.forEach((o, j) => setTimeout(() => {
      if (!alive()) return;
      o.el.classList.remove("spinning");
      o.el.animate([{ transform: "rotateY(0deg) scale(1.15)" }, { transform: `rotateY(${1080 + (o.heads ? 0 : 180)}deg) scale(1)` }], { duration: LAND * k, easing: "cubic-bezier(.2,.7,.2,1)", fill: "forwards" });
      setTimeout(() => {
        if (!alive()) return;
        o.el.classList.add(o.heads ? "is-heads" : "is-tails");
        if (o.heads) { sfx("coinHeads"); o.el.classList.remove("ching"); void o.el.offsetWidth; o.el.classList.add("ching"); } else sfx("coinTails");
      }, LAND * k);
    }, (SPIN + j * GAP) * k));
    const landed = (SPIN + (all.length - 1) * GAP + LAND + 60) * k;
    setTimeout(() => {
      if (!alive()) { if (st.isConnected) st.remove(); res(); return; }
      rows.forEach((r, ri) => {
        const o = info.sets[ri], h = o.faces.filter(Boolean).length, el = r.querySelector(".sc-res");
        el.textContent = o.gate ? (h ? "앞면 — 발동" : "뒷면 — 발동 안 함") : h ? `앞면 ${h} — ${o.label} ${sgnNum(o.v * h)}` : (o.faces.length > 1 ? "모두 뒷면" : "뒷면");
        el.classList.add("on");
      });
      const r = st.getBoundingClientRect(); burst(r.left + r.width / 2, r.top + r.height / 2, "slam", 200);
      setTimeout(end, 1100 * k);
    }, landed);
  });
}
function coinClash(info) {
  return new Promise(res => {
    const myG = G, layer = fxLayer();
    if (!layer || G.speed === 0) { res([]); return; }
    const k = kSpeed();
    const A = G.reg[info.a], D = G.reg[info.d];
    const human = pi => { const p = G.players[pi]; return !G.cfg.replayView && !!p && !p.isAI && (G.online ? p.idx === G.me : G.mode !== "ai" || p.idx === 0); };   // v3.46 다시보기는 누를 사람이 없다
    const sides = [{ who: "a", u: A, coins: info.coinsA, p: info.pa }, { who: "d", u: D, coins: info.coinsD, p: info.pd }];
    // v1.6.1: 공·방·체 코인 중 같은 동전에 묶인 것은 동전 하나로 보인다 (engine.js coinGroups)
    sides.forEach(sd => { sd.human = human(sd.p); sd.stopped = false; sd.landed = false; sd.groups = coinGroups(sd.coins); });
    // v3.5.6 방어 쪽 코인이 이 전투에서 이미 정해졌으면 돌리지 않는다 (다시 던지기도 없음).
    // 2026-11-15 정해진 방어 코인은 처음 던질 때 한 번만 보이고, 그 뒤 교전에서는 동전을 다시 그리지 않는다 — 방어 창에는 "코인 고정"과 결과 글만
    //   (공격 쪽에 코인이 없으면 코인 창 자체가 뜨지 않는다: engine.js 코인 단계 조건)
    sides[1].kept = !!info.keptD && sides[1].coins.length > 0;
    /* v3.12.6 같이 굴리는 상대 코인은 가린다: 내가 다시 굴릴지 정하기 전에 상대 결과를 보고 고르면 반칙이다.
       사람 창에 이번에 굴리는 코인이 있으면, 상대(사람이 아닌 창)의 이번 코인은 멈춰도 결과를 숨기고(천천히 돌며),
       상대의 다시 굴리기도 조용히 한 뒤, 모두 정하고 나서 한꺼번에 보여 준다. 이미 정해진 방어 코인(kept)은 그대로 보인다.
       한 화면에서 둘이 하는 대전(둘 다 사람)은 가리지 않는다 */
    const humanRolls = sides.some(sd => sd.human && sd.coins.length && !sd.kept);
    sides.forEach(sd => { sd.hide = humanRolls && !sd.human && !sd.kept && sd.coins.length > 0; });
    // 내 창이 왼쪽: 컴퓨터전이면 나(0번), 둘이 하면 지금 화면을 보는 사람
    const meIdx = G.mode === "ai" ? 0 : G.online ? G.me : (G.viewer != null ? G.viewer : 0);
    const ckey = sd => `${G.turn}:${info.n}:${sd.who}`;   // v3.10 온라인: 이 교전의 다시 던지기 결정을 주고받는 열쇠
    const order = sides[1].p === meIdx ? [sides[1], sides[0]] : [sides[0], sides[1]];
    const auto = !!Prefs.get("coinAuto", false);
    let noFlip = !!Prefs.get("coinNoFlip", false);   // v1.9.1: 켜면 에테르로 다시 던지는 단계를 통째로 건너뛴다
    const autoBox = order.find(sd => sd.human && sd.coins.length);
    const partsHTML = o => o.parts.map(k => `<span class="cs-part st-${k.st}"><i>${statIco(k.st)}</i><b>${sgnNum(k.v)}</b></span>`).join("");
    const coinHTML = (sd, o, i) => `<div class="cs-coin ${sd.kept ? (o.heads ? "is-heads" : "is-tails") : "spinning"}${o.parts.length > 1 ? " multi" : ""}" data-side="${sd.who}" data-i="${i}"${sd.kept && !o.heads ? ' style="transform:rotateY(180deg)"' : ""}><div class="cs-face cs-heads">${COIN_CREST()}</div><div class="cs-face cs-tails">${COIN_BACK()}</div></div>`;
    /* 2026-11-22 사람 창은 돌 때도 멈춘 뒤(다시 굴리기)와 같은 틀: 안내 한 줄 + 단추 줄은 .cs-flip, 체크는 .cs-opts (두 단계 내내 그대로) */
    const ctlHTML = sd => !sd.coins.length ? "" : sd.kept ? `<div class="cs-cpu-state">운명이 봉인되어 있다</div>` : sd.human ? ""
      : `<div class="cs-cpu-state">${G.online ? "상대가 운명을 가늠하는 중…" : "운명을 가늠하는 중…"}</div>`;
    const rolls = sd => sd.human && sd.coins.length && !sd.kept;
    const flipHTML = sd => rolls(sd) ? `<span class="cf-hint">운명 봉인을 누르면 코인이 멈춥니다</span><div class="cs-choice"><button type="button" class="btn primary cs-stop" data-side="${sd.who}">운명 봉인${isPhone() ? "" : "<small>Space · Enter</small>"}</button></div>` : "";
    const optsHTML = sd => rolls(sd) && sd === autoBox ? `<div class="cs-opts"><label class="cs-auto"><input type="checkbox" ${auto ? "checked" : ""}> 자동으로 봉인${isPhone() ? "" : " <kbd>A</kbd>"}</label><label class="cs-auto cs-noflip"><input type="checkbox" ${noFlip ? "checked" : ""}> 다시 던지기 건너뛰기</label></div>` : "";
    /* v2.4.4 코인 창에 앞면 확률을 적는다. 코인 뒷면 마법(정화의 물결·대해류 등)은 −50%라 0% */
    const pct = p => Math.round(p * 100) + "%";
    const probHTML = sd => {
      if (!sd.coins.length) return "";
      if (sd.kept) return `<div class="cs-prob" title="방어하는 쪽 코인은 한 전투에서 한 번만 던진다">코인 고정 <small>이번 전투가 끝날 때까지</small></div>`;
      const base = RULES.coinP, c0 = sd.coins[0];
      let body;
      if (c0.clean) body = `${pct(base)} <em class="down">−${pct(base)}</em> = <b class="zero">0%</b>`;
      else if (c0.fate) { const ps = [...new Set(sd.groups.map(o => o.p))].sort((x, y) => y - x); body = ps.map(p => c0.jam ? `${p ? "− 동전" : "+ 동전"} <b>${pct(p)}</b>` : `${p ? "+ 동전" : "− 동전"} <b>${pct(p)}</b>`).join(" · ") + ` <small>${c0.jam ? "자기장 교란" : "운명"}</small>`; }
      else body = `<b>${pct(base)}</b>`;
      return `<div class="cs-prob${c0.clean ? " is-zero" : ""}" title="코인이 앞면으로 나올 확률">코인 확률 ${body}</div>`;
    };
    const sideHTML = (sd, pos) => `<div class="cs-side cs-${sd.who} cs-${pos} ${sd.human ? "cs-human" : "cs-cpu"}${sd.coins.length ? "" : " no-coin"}" style="--cs-limit:${COIN_LIMIT_MS}ms">
      <div class="cs-info"><div class="cs-banner">${esc(G.players[sd.p].name)}</div>
      <div class="cs-who"><i>${statIco(sd.who === "a" ? "a" : "d")}</i>${esc(C(sd.u).name)}<small>${sd.who === "a" ? "공격" : "방어"}</small></div>
      ${probHTML(sd)}
      <div class="cs-ctl">${ctlHTML(sd)}</div></div>
      <div class="cs-roll"><div class="cs-coins">${sd.kept ? "" : sd.groups.length ? sd.groups.map((o, i) => coinHTML(sd, o, i)).join("") : `<div class="cs-none">코인 없음</div>`}</div>
      <div class="cs-res"></div></div><div class="cs-flip${rolls(sd) ? " cs-rolls" : ""}">${flipHTML(sd)}</div>${optsHTML(sd)}
      ${sd.coins.length && !sd.kept ? `<div class="cs-sand"><i></i></div>` : ""}</div>`;
    const st = document.createElement("div");
    st.className = "coinstage" + (sides[1].kept ? " cs-solo" : "");   // 2026-11-29 이미 정해진 방어 코인은 창을 그리지 않고 공격 쪽 창 하나만 (공격 코인은 교전마다 새로 던진다 — 11-28에 창을 통째로 빼서 공격 코인이 안 보였다)
    st.innerHTML = `${sideHTML(order[0], "left")}<div class="cs-mid"><div class="cs-vs">VS</div></div>${sideHTML(order[1], "right")}<button type="button" class="cs-close" aria-label="코인 창 닫기" data-tip="코인 창 닫기\n코인 결과와 판 진행은 그대로입니다 — 다시 굴리기 없이 넘어갑니다.">×</button>`;
    layer.appendChild(st);
    // v1.9.5 코인 창 1.5배. 화면이 작아 넘치면 들어갈 만큼만 키운다 (폭 760px 이하는 1배)
    // v2.4.2: 너무 커서 전체를 1.2배 줄임 (1.5배 → 1.25배)
    // v3.16.2 폰 · 앱(html.mobile): 창은 css/mobile.css에서 좁고 납작하게, 배율도 1.25배 → 1배 (코인은 조금만 작아진다)
    /* 2026-12-01 PC는 전장 카드 크기에 맞춘다(사용자): 낮은 해상도(1366×768 · 1280×720)에서 카드는 작아지는데 창은 1.25배 그대로라 판을 거의 덮었다.
       1080p 전장 칸(카드 높이 COIN_CARD_REF px)에서 지금 크기(1.25배)가 되도록 칸 높이에 비례해 줄인다(가장 작게 0.72배). 폰 · 앱은 예전 그대로 */
    const mob = document.documentElement.classList.contains("mobile");
    const slotH = () => { const e = !mob && boardEl && boardEl.querySelector(".frow-bot .slot"); return e ? e.getBoundingClientRect().height : 0; };
    const fitStage = () => { const cap = innerWidth <= 760 ? 1 : mob ? 1.2 : 1.5, sh = slotH(); let z = Math.max(0.5, Math.min(cap, innerWidth * 0.97 / st.offsetWidth, innerHeight * 0.95 / st.offsetHeight) / 1.2); if (sh > 0) z = Math.min(z, Math.max(0.72, 1.25 * sh / COIN_CARD_REF)); st.style.setProperty("--csz", z.toFixed(3)); };
    fitStage();
    const panel = sd => st.querySelector(`.cs-side.cs-${sd.who}`);
    st.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 200 * k, easing: "ease-out" });
    order.forEach((sd, j) => panel(sd).animate([{ opacity: 0, transform: `translateX(${j ? 60 : -60}px)` }, { opacity: 1, transform: "none" }], { duration: 300 * k, easing: "cubic-bezier(.2,.8,.2,1)" }));
    sfx("coin_flip");
    st.querySelector(".cs-vs").animate([{ opacity: 0, transform: "scale(1.8)" }, { opacity: 1, transform: "scale(1)" }], { duration: 360 * k, delay: 120 * k, easing: "cubic-bezier(.2,.8,.2,1)", fill: "backwards" });
    let finished = false, phase = "spin", hidden = false;
    const timers = new Set();
    const later = (fn, ms) => { const t = setTimeout(() => { timers.delete(t); fn(); }, ms); timers.add(t); return t; };
    const clearAll = () => { timers.forEach(clearTimeout); timers.clear(); };
    const flips = [];
    const finish = () => {
      if (finished) return; finished = true; clearAll();
      st.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 240 * k, fill: "forwards" }).onfinish = () => st.remove();
      FX.coinStop = null; FX.coinReflip = null; FX.coinAbort = null; res(flips);
    };
    /* 2026-11-17 항복하면 코인 창을 바로 닫는다(다시 던지기 없이) */
    FX.coinAbort = () => { if (finished) return; finished = true; clearAll(); if (st.isConnected) st.remove(); FX.coinStop = null; FX.coinReflip = null; FX.coinAbort = null; res([]); };
    const burstOn = (sd, kind, size) => { if (hidden) return; const r = panel(sd).querySelector(".cs-coins").getBoundingClientRect(); burst(r.left + r.width / 2, r.top + r.height / 2, kind, size); };
    const landAnim = (el, heads, dur) => {
      el.classList.remove("spinning", "is-heads", "is-tails", "can-flip");
      const end = 1080 + (heads ? 0 : 180);
      el.animate([{ transform: "rotateY(0deg) scale(1.15)" }, { transform: `rotateY(${end}deg) scale(1)` }], { duration: dur, easing: "cubic-bezier(.2,.7,.2,1)", fill: "forwards" });
    };
    const resText = sd => {
      const r = panel(sd).querySelector(".cs-res"); if (!r) return;
      const hg = sd.groups.filter(o => o.heads), h = sd.coins.filter(x => x.heads);
      r.innerHTML = sd.groups.length ? (hg.length ? `앞면 ${hg.length} — ${h.map(x => STAT_KO[x.st] + " " + sgnNum(x.v)).join(" · ")}` : (sd.groups.length > 1 ? "모두 뒷면" : "뒷면")) : "";
    };
    /* v1.9.5 코인이 앞면이 되는 순간 "차창"(앞면이 여럿이면 0.12초씩 이어서), 뒷면이면 무딘 톡 */
    const coinRing = (el, faces, els) => {
      if (hidden) return;   // 2026-12-01 닫은 창은 소리 · 반짝임 없이
      const cs = els || Array.from(el.querySelectorAll(".cs-coin"));
      let j = 0;
      faces.forEach((h, i) => { if (!h) return; const c = cs[i]; later(() => { sfx("coinHeads"); if (c) { c.classList.remove("ching"); void c.offsetWidth; c.classList.add("ching"); } }, j++ * 120); });
      if (!j && faces.length) sfx("coinTails");
    };
    /* v3.10.3 바로 세우기: 돌던 코인을 그 자리에서 결과 면으로 세우고 살짝 튀기기만 한다 (0.18초, 결과는 누르는 순간 보인다) */
    const snapAnim = (el, heads) => {
      el.classList.remove("spinning", "is-heads", "is-tails", "can-flip");
      const end = heads ? 0 : 180;
      el.animate([{ transform: `rotateY(${end}deg) scale(1.2)` }, { transform: `rotateY(${end}deg) scale(1)` }], { duration: 180 * k, easing: "cubic-bezier(.2,.7,.2,1)", fill: "forwards" });
    };
    /* 한쪽 창의 코인을 세운다. quick = 사람이 "운명 봉인"을 눌렀을 때: 기다림 없이 바로 결과 (v3.10.3) */
    const landSide = (sd, quick) => {
      if (sd.stopped || finished) return; sd.stopped = true;
      const el = panel(sd);
      if (sd.hide) {   // v3.12.6 결과는 가린 채 봉인만 (코인은 천천히 계속 돈다)
        el.querySelectorAll(".cs-coin").forEach(c => c.classList.add("veiled"));
        later(() => {
          if (!st.isConnected) return;
          el.classList.add("done", "cs-veiled");
          const cs = el.querySelector(".cs-cpu-state"); if (cs) cs.textContent = "운명이 봉인되었다 — 결과는 가려져 있다";
          el.querySelector(".cs-res").textContent = "?";
          sd.landed = true;
          if (sides.every(s => s.landed)) { st.classList.add("done"); decide(); }
        }, quick ? 0 : 640 * k);
        return;
      }
      el.classList.add("stopping");
      Array.from(el.querySelectorAll(".cs-coin")).forEach((c, i) => quick ? snapAnim(c, sd.groups[i].heads) : landAnim(c, sd.groups[i].heads, 620 * k));
      const settle = () => {
        if (!st.isConnected) return;
        Array.from(el.querySelectorAll(".cs-coin")).forEach((c, i) => c.classList.add(sd.groups[i].heads ? "is-heads" : "is-tails"));
        coinRing(el, sd.groups.map(o => o.heads));
        resText(sd); el.classList.add("done"); fitStage();
        const cs = el.querySelector(".cs-cpu-state"); if (cs) cs.textContent = "운명이 봉인되었다";
        if (sd.human) { const h = el.querySelector(".cs-flip .cf-hint"), b = el.querySelector(".cs-flip .cs-stop"); if (h) h.textContent = "운명이 봉인되었다"; if (b) b.disabled = true; }
        burstOn(sd, "slam", 220);
        sd.landed = true;
        if (sides.every(s => s.landed)) { st.classList.add("done"); decide(); }
      };
      if (quick) settle(); else later(settle, 640 * k);
    };
    // 코인이 없는 창은 처음부터 멈춘 것으로 친다
    sides.forEach(sd => { if (!sd.coins.length) { sd.stopped = sd.landed = true; panel(sd).classList.add("done"); } });
    // 고정된 방어 코인도 처음부터 멈춘 것으로 친다
    sides.forEach(sd => { if (sd.kept) { sd.stopped = sd.landed = true; panel(sd).classList.add("done", "cs-kept"); resText(sd); } });
    /* 뒤집기 단계: 뒷면 코인을 누를 수 있는 쪽을 표시한다 */
    let left = new Set(), skipSide = () => {}, doFlip = () => {};
    /* v3.9.3 다시 굴릴 코인 고르기 (사람 창) */
    const pickCoin = (sd, i) => {
      sd.pick = i;
      panel(sd).querySelectorAll(".cs-coin").forEach(c => c.classList.toggle("picked", +c.dataset.i === i));
    };
    /* v3.12.6 가린 창을 연다: 코인을 마지막 면(다시 굴린 결과 포함)으로 세운다 */
    const revealSide = sd => {
      if (!sd.hide) return 0;
      sd.hide = false;
      const el = panel(sd); el.classList.remove("cs-veiled"); el.classList.add("revealed");
      const cs = Array.from(el.querySelectorAll(".cs-coin"));
      cs.forEach((c, i) => { c.classList.remove("veiled"); landAnim(c, sd.groups[i].heads, 620 * k); });
      later(() => {
        if (!st.isConnected) return;
        cs.forEach((c, i) => c.classList.add(sd.groups[i].heads ? "is-heads" : "is-tails"));
        coinRing(el, sd.groups.map(o => o.heads)); resText(sd); fitStage();
        const s2 = el.querySelector(".cs-cpu-state"); if (s2) s2.textContent = "운명이 드러났다";
        if (sd.reflipped) { floatAt("crys" + sd.p, "에테르 −1", "debuff"); el.querySelector(".cs-flip").innerHTML = `<span class="cf-hint ai">에테르 1로 코인 하나를 다시 던졌다</span>`; }
        burstOn(sd, "slam", 220);
      }, 640 * k);
      return 640 + 200;
    };
    const revealAll = () => sides.reduce((m, sd) => Math.max(m, revealSide(sd)), 0);
    const decide = () => {
      phase = "decide";
      const pending = [];
      for (const sd of sides) {
        const p = G.players[sd.p], el = panel(sd);
        el.classList.remove("stopping");
        const ctl = el.querySelector(".cs-ctl");
        if (sd.kept) continue;   // v3.5.6 고정된 방어 코인은 다시 던질 수 없다
        /* v3.12.5 손해 본 동전만 다시 굴린다: + 동전은 뒷면, − 동전(공·방·체 합이 −)은 앞면이 손해 (심연 마족의 − 코인 등).
           v2.4.4 확률 0% · 100%인 동전은 다시 던져도 같은 면이라 빼다 */
        const tails = sd.groups.map((o, i) => (coinBad(o, sd.who) && o.p > 0 && o.p < 1 ? i : -1)).filter(i => i >= 0);
        const mixed = tails.some(i => coinSwap(sd.groups[i]));   // 2026-11-22 맞바꿈 코인은 공격 · 방어 차례에 따라 손해인 면이 다르다 (coinNeg)
        if (G.cfg.replayView || !tails.length || !canReflip(sd.p) || (noFlip && sd.human)) {   // v3.46 다시보기: 다시 던지기는 기록대로 이미 들어가 있다
          if (sd.human) el.querySelector(".cs-flip").innerHTML = "";
          if (G.online && sd.human && tails.length && canReflip(sd.p)) Online.send({ t: "coin", k: ckey(sd), flip: null });   // 건너뛰기도 알린다
          continue;
        }
        const box = el.querySelector(".cs-flip");
        pending.push(sd);
        // 값이 가장 큰 뒷면 코인 (공격 때는 공격 코인, 방어 때는 방어·체력 코인을 먼저)
        const pref = sd.who === "a" ? { a: 2, h: 1, d: 0 } : { d: 2, h: 2, a: 0 };
        const worth = i => { const o = sd.groups[i], g = coinNeg(o, sd.who) ? -1 : 1; return o.parts.reduce((s, k) => s + g * k.v + (g * k.v > 0 ? pref[k.st] : 0), 0); };
        const best = tails.slice().sort((x, y) => worth(y) - worth(x))[0], aiPick = best;
        if (sd.human) {
          /* v3.9.3 "다시 굴리기"와 "굴리지 않고 넘어가기" 두 단추. 다시 굴릴 코인은 값이 가장 큰 뒷면 코인을 먼저 골라 두고,
             뒷면 코인이 여럿이면 코인을 눌러 바꾼다. 고른 코인을 한 번 더 누르면 바로 다시 굴린다(예전처럼) */
          tails.forEach(i => el.querySelector(`.cs-coin[data-i="${i}"]`).classList.add("can-flip"));
          pickCoin(sd, best);
          const negs = tails.filter(i => coinNeg(sd.groups[i], sd.who)).length;
          const what = mixed ? (sd.who === "a" ? "공격하는 차례라 <b>공격</b> 값으로 따져 손해인 코인을" : "방어하는 차례라 <b>방어 · 체력</b> 값으로 따져 손해인 코인을") : !negs ? "뒷면 코인을" : negs === tails.length ? "앞면이 나온 <b class=\"neg\">− 코인</b>을" : "뒷면 + 코인 · 앞면 − 코인을";
          /* v3.17.4 안내 · 두 단추 · 체크는 .cs-flip 한 칸에 (창 폭 전체를 쓰는 줄). 예전처럼 .cs-ctl에 넣으면 v3.17.2의 좁은 글 칸에서 단추가 잘렸다 */
          ctl.innerHTML = "";
          box.innerHTML = (tails.length > 1
            ? `<span class="cf-hint"><i class="cf-eth"></i>${what} <b>에테르 1</b>로 다시 굴릴 수 있습니다. 굴릴 코인은 눌러서 바꿉니다 <small>(남은 에테르 ${ether(p)} · 한 번)</small></span>`
            : `<span class="cf-hint"><i class="cf-eth"></i>${what} <b>에테르 1</b>로 다시 굴릴 수 있습니다 <small>(남은 에테르 ${ether(p)} · 한 번)</small></span>`)
            + `<div class="cs-choice"><button type="button" class="btn primary cs-stop cs-reflip" data-side="${sd.who}"><span><i class="cf-eth"></i>다시 굴리기</span><small>에테르 1 · R</small></button>`
            + `<button type="button" class="btn ghost cs-stop cs-pass" data-side="${sd.who}">굴리지 않고 넘어가기<small>에테르 안 씀${isPhone() ? "" : " · Space · Enter"}</small></button></div>`;
        } else if (G.online) {
          // v3.10 상대 기기의 결정을 기다린다 (다시 굴린 결과도 그쪽에서 정해 보낸다)
          if (!sd.hide) box.innerHTML = `<span class="cf-hint ai">${esc(p.name)}이(가) 다시 굴릴지 정하는 중…</span>`;   // v3.12.6 가린 창은 아무 말 없이
          Online.next("coin").then(m => {
            if (finished || !st.isConnected) return;
            if (m && m.k !== ckey(sd)) Online.desync("coin " + m.k + " ≠ " + ckey(sd));
            if (m && m.flip != null) doFlip(sd, G.cfg.srv ? sd.groups.findIndex(o => o.g === m.flip) : m.flip, m.heads);   // 서버가 갖는 판: 서버는 코인 묶음 번호(g)로 알려 준다
            else { panel(sd).querySelector(".cs-flip").innerHTML = ""; done(sd.who, 900); }
          });
        } else {
          if (aiPick == null || worth(aiPick) <= 0) { pending.pop(); box.innerHTML = ""; continue; }   // 손해 본 동전이 없으면 다시 던지지 않는다
          if (!sd.hide) box.innerHTML = `<span class="cf-hint ai">${esc(p.name)}이(가) 코인을 다시 던집니다…</span>`;
          later(() => { if (!finished && st.isConnected) doFlip(sd, aiPick); }, 650 * k);
        }
      }
      // v1.9.5 결과를 보여 주는 시간 2배: 1.1초 → 2.2초
      if (!pending.length) { const rv = revealAll(); later(() => { if (G === myG) finish(); else { st.remove(); res(flips); } }, hidden ? 300 : (2200 + rv) * k); return; }
      st.classList.add("deciding");
      left = new Set(pending.map(sd => sd.who));
      /* 2026-11-17 다시 굴릴지 고르는 시간제한: 사람 창마다 모래띠를 다시 채우고, REFLIP_LIMIT_MS가 지나면 넘어가기(skipSide).
         온라인에서 상대 창은 상대 기기가 같은 시간에 넘어가기를 보낸다 */
      const mine = pending.filter(sd => sd.human);
      if (mine.length) {
        mine.forEach(sd => {
          const el = panel(sd), bar = el.querySelector(".cs-sand i"); el.classList.add("cs-deciding");
          if (bar) { bar.style.animation = "none"; void bar.offsetWidth; bar.style.animation = `csSand ${REFLIP_LIMIT_MS}ms linear forwards`; }
        });
        later(() => mine.forEach(sd => skipSide(sd)), REFLIP_LIMIT_MS);
        if (hidden) later(() => mine.forEach(sd => skipSide(sd)), 0);   // 2026-12-01 닫은 창: 묻지 않고 넘어가기
      }
      // v1.9.5 다시 던진 결과도 2배(0.9 → 1.8초). 사람이 "넘기기"를 누른 것은 그대로 0.9초
      const done = (who, ms) => {
        left.delete(who);
        if (!left.size) {
          const rv = revealAll();   // v3.12.6 모두 정한 뒤에 가린 상대 코인을 연다
          later(() => { if (G === myG) finish(); else { st.remove(); res(flips); } }, hidden ? 300 : ((rv ? Math.max(ms || 1800, 2200) : (ms || 1800)) + rv) * k);
        } else if (sides.some(s => s.hide) && !order.some(s => s.human && left.has(s.who))) {
          const me = order.find(s => s.human && s.coins.length); if (me) { const b = panel(me).querySelector(".cs-flip"); if (b && !b.innerHTML) b.innerHTML = `<span class="cf-hint ai">상대의 결정을 기다리는 중…</span>`; }
        }
      };
      skipSide = sd => {
        if (!sd.human || !left.has(sd.who) || sd.decided || sd.asking) return;
        sd.decided = true;   // v3.10 다시 굴리는 연출 중에 '넘기기'가 한 번 더 들어오지 않게
        panel(sd).classList.remove("cs-deciding");
        if (G.online) Online.send({ t: "coin", k: ckey(sd), flip: null });
        const el = panel(sd);
        el.querySelectorAll(".can-flip, .picked").forEach(e => e.classList.remove("can-flip", "picked"));
        el.querySelector(".cs-flip").innerHTML = ""; el.querySelector(".cs-ctl").innerHTML = "";
        done(sd.who, 900);
      };
      doFlip = (sd, i, forced) => {
        if (!left.has(sd.who) || sd.decided) return;
        if (G.cfg.srv && sd.human && forced == null) {   // 2026-11-29 서버가 갖는 판: 다시 던진 결과는 서버가 정한다 — 물어보고 받은 값으로 돌린다(못 던지는 코인이면 넘어가기)
          if (sd.asking) return; sd.asking = true;
          Online.srvCoin(info.n, sd.u.uid, sd.groups[i].g, ckey(sd)).then(h => { sd.asking = false; if (finished || !st.isConnected) return; if (h == null) skipSide(sd); else doFlip(sd, i, h); });
          return;
        }
        const el = panel(sd), c = el.querySelector(`.cs-coin[data-i="${i}"]`); if (!c) return;
        sd.decided = true; el.classList.remove("cs-deciding");
        if (sd.hide) {   // v3.12.6 가린 상대는 조용히 다시 던진다 (결과와 에테르는 창을 열 때 보인다)
          const o = sd.groups[i], heads = forced != null ? !!forced : reflipRand(info.n, sd.u.uid, o.g) < o.p; o.heads = heads;
          sd.coins = sd.coins.map(x => x.g === o.g ? Object.assign({}, x, { heads }) : x);
          flips.push({ p: sd.p, uid: sd.u.uid, idx: o.g, heads }); sd.reflipped = true;
          done(sd.who, 900); return;
        }
        el.querySelectorAll(".can-flip, .picked").forEach(e => e.classList.remove("can-flip", "picked"));
        if (sd.human) el.querySelector(".cs-ctl").innerHTML = "";
        const o = sd.groups[i], heads = forced != null ? !!forced : reflipRand(info.n, sd.u.uid, o.g) < o.p; o.heads = heads;
        if (G.online && sd.human) Online.send({ t: "coin", k: ckey(sd), flip: i, heads });
        sd.coins = sd.coins.map(x => x.g === o.g ? Object.assign({}, x, { heads }) : x);
        flips.push({ p: sd.p, uid: sd.u.uid, idx: o.g, heads });
        floatAt("crys" + sd.p, "에테르 −1", "debuff");
        c.classList.add("spinning", "reflip");
        sfx("coin_reflip");
        el.querySelector(".cs-flip").innerHTML = `<span class="cf-hint"><i class="cf-eth"></i>에테르 1 — 다시 던지는 중…</span>`;
        later(() => {
          if (!st.isConnected) return;
          landAnim(c, heads, 620 * k);
          const good = coinNeg(o, sd.who) ? !heads : heads;   // v3.12.5 − 동전은 뒷면이 좋은 결과
          later(() => { c.classList.add(heads ? "is-heads" : "is-tails"); c.classList.remove("reflip"); resText(sd); coinRing(null, [heads], [c]);
            el.querySelector(".cs-flip").innerHTML = `<span class="cf-hint ${good ? "ok" : ""}">${o.parts.some(x => x.v > 0) && o.parts.some(x => x.v < 0) ? (heads ? "앞면 — " + o.parts.map(x => STAT_KO[x.st] + " " + sgnNum(x.v)).join(" · ") : "뒷면 — 코인 값이 붙지 않습니다") : coinNeg(o) ? (heads ? "또 앞면… 그대로 깎입니다" : "뒷면! 깎이지 않습니다") : (heads ? "앞면! 값이 붙습니다" : "또 뒷면…")}</span>`;
            burstOn(sd, good ? "slam" : "hit", 200); done(sd.who); }, 640 * k);
        }, 520 * k);
      };
      if (auto && pending.some(sd => sd.human)) later(() => pending.forEach(sd => skipSide(sd)), 3000 * k);
    };
    /* 2026-12-01 닫기(×): 창만 감춘다. 면은 엔진이 이미 정했으므로 내 코인은 바로 봉인하고(운명 봉인을 누른 것과 같음),
       다시 굴릴지 묻는 단계는 시간이 다 된 것처럼 넘어간다(에테르 안 씀). 상대 쪽 · 온라인 주고받기는 그대로 돈다 — 판 진행 · 코인 결과는 같다 */
    const closeStage = () => {
      if (hidden || finished) return; hidden = true;
      st.classList.add("cs-hidden");
      sides.forEach(sd => { if (sd.human && !sd.stopped) landSide(sd, true); });
      if (phase === "decide") sides.forEach(sd => skipSide(sd));
    };
    // 단추 · 코인 누르기
    st.addEventListener("click", e => {
      if (e.target.closest(".cs-close")) { closeStage(); return; }
      const b = e.target.closest(".cs-stop");
      if (b) {
        const sd = sides.find(x => x.who === b.dataset.side); if (!sd) return;
        if (phase === "spin") landSide(sd, true); else if (b.classList.contains("cs-reflip")) { if (sd.pick != null) doFlip(sd, sd.pick); } else skipSide(sd);
        return;
      }
      const c = e.target.closest(".cs-coin.can-flip"); if (!c) return;
      const sd = sides.find(x => x.who === c.dataset.side); if (!sd || !sd.human) return;
      // v3.9.3 고른 코인을 누르면 다시 굴리고, 다른 뒷면 코인을 누르면 그 코인을 고른다
      if (sd.pick === +c.dataset.i) doFlip(sd, sd.pick); else pickCoin(sd, +c.dataset.i);
    });
    // Space · Enter: 아직 남은 사람 창 중 왼쪽 것부터
    const opened = performance.now();
    FX.coinStop = () => {
      // v1.9: 창이 막 뜬 0.4초 안의 키 입력은 앞 단계에서 넘어온 것으로 보고 무시한다
      if (phase === "spin" && performance.now() - opened < 400) return;
      if (phase === "spin") { const sd = order.find(s => s.human && !s.stopped); if (sd) landSide(sd, true); }
      else { const sd = order.find(s => s.human && left.has(s.who)); if (sd) skipSide(sd); }
    };
    // v3.9.3 R: 고른 코인을 다시 굴린다
    FX.coinReflip = () => {
      if (phase !== "decide") return;
      const sd = order.find(s => s.human && left.has(s.who) && s.pick != null && panel(s).querySelector(".cs-reflip"));
      if (sd) doFlip(sd, sd.pick);
    };
    // 컴퓨터는 스스로 세운다 (조금씩 다른 때에)
    sides.forEach(sd => { if (!sd.human && !sd.stopped) later(() => landSide(sd), Math.min((900 + Math.random() * 1400) * k, COIN_LIMIT_MS - 300)); });
    // 사람이 자동을 켰으면 잠시 뒤에
    if (auto) later(() => sides.forEach(sd => { if (sd.human) landSide(sd); }), 1000 * k);
    // 누구든 6.5초가 지나면 저절로 멈춘다
    later(() => sides.forEach(landSide), COIN_LIMIT_MS);
    if (sides.every(s => s.landed)) later(() => { st.classList.add("done"); decide(); }, 400 * k);
    st.addEventListener("change", e => {
      if (!e.target.closest(".cs-noflip")) return;
      noFlip = e.target.checked; Prefs.set("coinNoFlip", noFlip);
      if (noFlip && phase === "decide") sides.forEach(sd => skipSide(sd));
    });
    const ab = st.querySelector(".cs-auto:not(.cs-noflip) input");
    if (ab) ab.addEventListener("change", e => { Prefs.set("coinAuto", e.target.checked); if (e.target.checked && phase === "spin") later(() => sides.forEach(sd => { if (sd.human) landSide(sd); }), 500 * k); });
    // 경기가 끝나거나 나가면 그냥 닫는다
    const guard = setInterval(() => { if (G !== myG) { clearInterval(guard); clearAll(); st.remove(); FX.coinStop = null; FX.coinReflip = null; if (!finished) { finished = true; res([]); } } else if (finished) clearInterval(guard); }, 200);
  });
}
/* 부서지는 카드: 조각으로 갈라져 흩어진다 (쓰러진 유닛, 쓴 마법)
   v3.16.3 더 실감나게: 맞은 자리에서 금이 방사형으로 번지고(선이 자라남) → 그 금을 따라 모양이 제각각인 조각(방사 쐐기 + 안쪽 고리)으로
   갈라져 → 바깥으로 튀었다가 무게로 떨어지며 3D로 뒤집힌다. 조각마다 빛 받는 면이 달라 명암이 다르다. 폰(html.mobile)은 조각 수를 줄임 */
/* 2026-11-17 폰이 버벅이던 까닭: 부서지는 카드 한 장이 조각 12개로 갈라지는데, 조각마다 카드 전체(그림 · 글 · 틀 HTML)를
   통째로 복사해 clip-path + 3D 회전 레이어로 굴렸다 — 상대 유닛 셋이 한꺼번에 부서지면 카드 36장을 한 프레임에 새로 그렸다.
   폰(html.mobile)은 조각에 카드 그림 한 장만 깔고(sh-lite), 같은 때 부서지는 카드는 조금씩(SH_STAGGER) 늦춰 나눠 그리고,
   둘째 장부터는 캔버스 불꽃 · 가루와 DOM 불티(burst)를 가볍게 한다. 모양(금 → 조각이 튀어 떨어짐)은 그대로 */
const SH_STAGGER = 70;
function shatterCard(b) {
  const layer = fxLayer(); if (!layer) return;
  const phone = fxLow();   // 2026-11-22 폰 · 앱 + 연출 저사양(PC)
  let crowd = false;   // 폰: 바로 앞에 다른 카드가 부서졌다(한꺼번에 여럿)
  if (phone) {
    const now = performance.now(), next = FX.shNext || 0;
    crowd = next > now - SH_STAGGER;
    FX.shNext = Math.max(now, next) + SH_STAGGER;
    if (!b.late && next > now + 1) { b.late = true; setTimeout(() => { if (G && boardEl) shatterCard(b); }, next - now); return; }
  }
  const r = b.r, k = kSpeed(), W = r.width, H = r.height;
  const g = document.createElement("div");
  g.className = "shatter sh3";
  Object.assign(g.style, { left: r.left + "px", top: r.top + "px", width: W + "px", height: H + "px" });
  const c = ctrOf(r);
  const strip = el => el.querySelectorAll(".card, .card-back").forEach(cd => { cd.removeAttribute("data-uid"); ["acting", "targeted", "countering", "revealing", "selected", "flying", "drag-src", "fresh", "char-out", "struck", "dying"].forEach(x => cd.classList.remove(x)); cd.style.setProperty("--cw", W + "px"); });
  /* 2026-11-21 유닛과 마법 · 아이템을 다르게 부순다.
     유닛(unit) = 무게가 있다: 금이 가고(0.11초) → 조각이 튀어 떨어진다(예전 그대로, 끝에서 조금 작아짐).
     마법 · 아이템 = 힘을 다 쓴 카드: 금이 그 카드의 원소색으로 짧게 번지고(0.08초) → 조각이 떨어지지 않고 느리게 떠오르며 흩어져 사라진다(덜 돌고, 일찍 옅어짐).
     한 화면에서 "유닛이 쓰러졌다"와 "마법이 다 쓰였다"가 모양만으로 갈린다 */
  const unit = /\btype-unit\b/.test(b.html || "");
  const elc = unit ? null : (/--el:\s*([^;"]+)/.exec(b.html || "") || [])[1] || null;
  if (typeof IMPACT !== "undefined") IMPACT.shatter(c, W, elc, !crowd && unit); else shakeScreen(4);   // v3.13 · 폰에서 한꺼번에 여럿이면 둘째 장부터 가벼운 불꽃
  sfx("shatter"); // v3.5.5 부서지는 소리 (여러 장이 한꺼번에 부서지면 한 번만 난다)
  if (RM()) {   // 움직임 줄이기: 조각 없이 흐려지기만
    g.innerHTML = `<div class="sh-shard">${b.html}</div>`; strip(g); layer.appendChild(g);
    g.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 400, fill: "forwards" }).onfinish = () => g.remove();
    return;
  }
  if (!(phone && typeof IMPACT !== "undefined")) burst(c.x, c.y, "burn", W * 1.2, elc);   // 폰은 캔버스 불꽃(IMPACT)만 — 그림자 달린 DOM 불티 10개를 더 띄우지 않는다. 마법 · 아이템은 원소색
  const lite = fxLite();   // v3.17 가볍게(PC 포함)도 조각 수를 줄임
  // 2026-11-30 PC도 폰처럼 조각 안은 그 카드의 일러스트 한 장(사용자: "부서진 카드를 일러스트로"). 예전 PC는 조각 12~16개마다 카드 HTML 전체를 복사해
  // 한 번 부서질 때 메인 스레드가 40~60ms 멈췄다 — 마법 카드가 다 쓰여 부서지는 순간 마법 연출이 끊겨 보이던 까닭. 그림이 없는 카드만 카드 HTML 그대로
  const art = /<img class="c-img" src="([^"]+)"/.exec(b.html || "");
  const inner = art ? `<div class="sh-lite" style="background-image:url('${art[1]}')"></div>` : b.html;
  const TAU = Math.PI * 2, rnd = (a, z) => a + Math.random() * (z - a);
  // 맞은 자리(금의 중심): 가운데 근처에서 조금씩 다르게
  const P = { x: W * rnd(0.36, 0.64), y: H * rnd(0.34, 0.62) };
  const nR = lite ? 6 : 8, base = Math.random() * TAU;
  const angs = Array.from({ length: nR }, (_, i) => base + (i + rnd(-0.28, 0.28)) * TAU / nR);
  const hit = a => { const dx = Math.cos(a), dy = Math.sin(a); let t = 1e9;
    if (dx > 1e-6) t = Math.min(t, (W - P.x) / dx); if (dx < -1e-6) t = Math.min(t, -P.x / dx);
    if (dy > 1e-6) t = Math.min(t, (H - P.y) / dy); if (dy < -1e-6) t = Math.min(t, -P.y / dy);
    return { x: P.x + dx * t, y: P.y + dy * t }; };
  const E = angs.map(hit);
  const R = angs.map((a, i) => { const f = rnd(0.3, 0.52); return { x: P.x + (E[i].x - P.x) * f, y: P.y + (E[i].y - P.y) * f }; });
  const norm = (a, from) => { while (a < from) a += TAU; while (a >= from + TAU) a -= TAU; return a; };
  const corners = [[0, 0], [W, 0], [W, H], [0, H]].map(([x, y]) => ({ x, y, a: Math.atan2(y - P.y, x - P.x) }));
  const polys = [];
  for (let i = 0; i < nR; i++) {
    const j = (i + 1) % nR, a0 = angs[i], a1 = norm(angs[j], a0);
    const cs = corners.filter(q => { const qa = norm(q.a, a0); return qa > a0 && qa < a1; }).sort((p, q) => norm(p.a, a0) - norm(q.a, a0));
    polys.push({ pts: [P, R[i], R[j]], inner: true });
    polys.push({ pts: [R[i], E[i], ...cs, E[j], R[j]], inner: false });
  }
  // 금(선): 중심 → 테두리 방사선 + 안쪽 고리. 조각이 갈라지기 전에 자라난다
  const ring = R.map((q, i) => `${i ? "L" : "M"}${q.x.toFixed(1)} ${q.y.toFixed(1)}`).join("") + "Z";
  const rays = E.map(q => `M${P.x.toFixed(1)} ${P.y.toFixed(1)}L${q.x.toFixed(1)} ${q.y.toFixed(1)}`).join("");
  const light = rnd(110, 160);   // 빛이 오는 방향(도) — 조각마다 면 기울기에 따라 밝기가 다르다
  let h = "";
  polys.forEach((pl, n) => {
    const cl = pl.pts.map(q => `${(q.x / W * 100).toFixed(2)}% ${(q.y / H * 100).toFixed(2)}%`).join(", ");
    const cx = pl.pts.reduce((s, q) => s + q.x, 0) / pl.pts.length, cy = pl.pts.reduce((s, q) => s + q.y, 0) / pl.pts.length;
    pl.c = { x: cx, y: cy };
    const sh = rnd(0.05, 0.42).toFixed(2), hi = rnd(0, 0.22).toFixed(2);
    h += `<div class="sh-shard" style="clip-path:polygon(${cl});transform-origin:${cx.toFixed(1)}px ${cy.toFixed(1)}px;--sh:${sh};--hi:${hi};--la:${(light + rnd(-40, 40)).toFixed(0)}deg">${inner}</div>`;
  });
  h += `<svg class="sh-crack" viewBox="0 0 ${W.toFixed(1)} ${H.toFixed(1)}" aria-hidden="true"><path class="sh-cg" d="${rays}${ring}"/><path class="sh-cl" d="${rays}${ring}"/></svg><div class="sh-flash"></div>`;
  g.innerHTML = h;
  strip(g);
  if (!unit) { g.classList.add("sh-soft"); if (elc) g.style.setProperty("--shc", elc); }
  layer.appendChild(g);
  // 1) 금이 번짐 (0 → crackMs): 선이 중심에서 바깥으로 자란다, 카드가 한 번 하얗게. 그동안 카드가 아주 조금 부풀어 터지기 직전의 긴장을 만든다
  const crackMs = (unit ? 110 : 80) * k;
  g.animate([{ scale: "1" }, { scale: unit ? "1.03" : "1.02" }], { duration: crackMs, easing: "cubic-bezier(.2,.8,.3,1)", fill: "forwards" });
  g.querySelectorAll(".sh-crack path").forEach(pa => {
    const L = pa.getTotalLength ? pa.getTotalLength() : 600;
    pa.style.strokeDasharray = L; pa.style.strokeDashoffset = L;
    pa.animate([{ strokeDashoffset: L, opacity: 1 }, { strokeDashoffset: 0, opacity: 1, offset: 0.55 }, { strokeDashoffset: 0, opacity: 0 }], { duration: crackMs * 2.6, easing: "ease-out", fill: "forwards" });
  });
  g.querySelector(".sh-flash").animate([{ opacity: 0 }, { opacity: 0.55, offset: 0.25 }, { opacity: 0 }], { duration: crackMs * 1.6, easing: "ease-out", fill: "forwards" });
  // 2) 조각이 갈라져 튄다: 중심에서 바깥으로 + 위로 살짝 → 무게로 떨어지며 돈다
  // 유닛: 무게로 떨어진다(중력 1700). 마법 · 아이템: 거의 떨어지지 않고(중력 −160 = 조금 떠오름) 느리게 퍼지며 일찍 옅어진다
  const gpx = unit ? 1700 : -160, steps = lite ? 6 : 10, spin = unit ? 1 : 0.4, fadeAt = unit ? 0.58 : 0.22, shrink = unit ? 0.12 : 0.4;
  let end = 0;
  g.querySelectorAll(".sh-shard").forEach((el, n) => {
    const pl = polys[n], dx = pl.c.x - P.x, dy = pl.c.y - P.y, d = Math.hypot(dx, dy) || 1, ux = dx / d, uy = dy / d;
    const sp = (pl.inner ? rnd(70, 150) : rnd(130, 260)) * (0.8 + d / W * 0.9) * (unit ? 1.08 : 0.5);
    const vx = ux * sp + rnd(-30, 30) * (unit ? 1 : 0.5), vy = unit ? uy * sp * 0.75 - rnd(120, 230) : uy * sp * 0.7 - rnd(30, 80);
    const T = unit ? rnd(0.62, 0.88) : rnd(0.55, 0.75), rz = rnd(-260, 260) * spin, rx = rnd(-320, 320) * spin, ry = rnd(-320, 320) * spin;
    const gap = pl.inner ? 1.2 : 2.4;   // 금이 갈라질 때 벌어지는 틈
    const fr = [];
    for (let s = 0; s <= steps; s++) {
      const u = s / steps, t = T * u;
      // 마법 · 아이템 조각은 처음에 빠르게 벌어지고 곧 느려진다(공기 속에 뜬 듯) — 유닛 조각은 포물선
      const tt = unit ? t : T * (1 - Math.pow(1 - u, 2.2)) * 0.62;
      const x = ux * gap + vx * tt, y = uy * gap + vy * tt + 0.5 * gpx * t * t;
      fr.push({ transform: `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px) rotateX(${(rx * t).toFixed(0)}deg) rotateY(${(ry * t).toFixed(0)}deg) rotate(${(rz * t).toFixed(0)}deg) scale(${(1 - shrink * u * u).toFixed(3)})`, opacity: u < fadeAt ? 1 : Math.max(0, 1 - (u - fadeAt) / (1 - fadeAt)) });
    }
    const delay = crackMs + (pl.inner ? 0 : rnd(0, 40) * k);
    el.style.transform = fr[0].transform;
    el.animate(fr, { duration: T * 1000 * k, delay, easing: "linear", fill: "both" });
    end = Math.max(end, delay + T * 1000 * k);
  });
  // 3) 금 사이로 날리는 가루 (IMPACT 캔버스)
  if (typeof IMPACT !== "undefined") {
    const px = r.left + P.x, py = r.top + P.y;
    if (!crowd) setTimeout(() => unit
      ? IMPACT.sparks(px, py, { n: phone ? 6 : lite ? 10 : 18, speed: 260, size: 1.6, col: "#d9c9a8", kind: "chunk", g: 1300, drag: 0.93, life: 0.7 })
      : IMPACT.sparks(px, py, { n: phone ? 5 : lite ? 9 : 14, speed: 150, size: 2.2, col: elc || "#d9c2ff", kind: "ember", g: -90, drag: 0.9, life: 0.75, a: 0.85 }), crackMs);   // 마법 · 아이템: 원소색 빛 알갱이가 천천히 떠오른다
  }
  setTimeout(() => g.remove(), end + 120);
}

/* ---------- 조각별 HTML ---------- */
/* v3.11 상대가 뒷면으로 놓은 마법은 준비 단계에서만 가린다. 전투가 시작되면 양쪽 마법이 모두 앞면으로 보인다 */
const spellHidden = (it, p) => isSpell(it) && p && p.idx !== G.viewer && G.phase !== "combat" && !eyeOpen(G.viewer);
/* v3.31 [폭풍의 눈]: 내 전장에 이 유닛이 있으면 상대 뒷면 마법이 보인다 */
function eyeOpen(vi) { const me = G && G.players[vi]; return !!(me && me.field.some(it => isUnit(it) && C(it).gift && C(it).gift.u === "eye")); }
/* v3.61.1 보호막 표시: 은빛 방패 + 가운데 십자 + 위로 번지는 빛줄기 셋. 파랑은 레어 등급 색, 금은 성광 천족 색이라 쓰지 않는다.
   검은 칩 대신 어두운 외곽선으로 그림 위에서 읽히게 한다(움직임 · 필터 없음) */
const HOLY_SHIELD_ICO = '<svg class="hs-ico" viewBox="0 0 24 24" aria-hidden="true"><defs><linearGradient id="hsG" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset=".55" stop-color="#dfe3ea"/><stop offset="1" stop-color="#9aa3b0"/></linearGradient></defs>'
  + '<path d="M12 .9v1.9M4.9 3l1.2 1.3M19.1 3l-1.2 1.3" stroke="#15181f" stroke-width="2.6" stroke-linecap="round"/><path d="M12 .9v1.9M4.9 3l1.2 1.3M19.1 3l-1.2 1.3" stroke="#f4f6fa" stroke-width="1.2" stroke-linecap="round"/>'
  + '<path d="M12 4l7.2 2.6v5.2c0 5-3.1 8.5-7.2 10.1-4.1-1.6-7.2-5.1-7.2-10.1V6.6z" fill="url(#hsG)" stroke="#15181f" stroke-width="1.5" stroke-linejoin="round"/>'
  + '<path d="M12 6l5.3 1.9v3.9c0 3.8-2.3 6.5-5.3 7.8-3-1.3-5.3-4-5.3-7.8V7.9z" fill="none" stroke="#7d8694" stroke-width=".8"/>'
  + '<path d="M12 8.4v8.2M8.8 11.3h6.4" stroke="#4a5260" stroke-width="1.8" stroke-linecap="round"/></svg>';
/* 2026-11-28 [가호] 표시(.bd-ward): 금빛 후광 고리 + 빛살 — 은빛 보호막 방패와 갈라 읽히게. 이번 턴 가호를 쓰면 사라진다 */
const WARD_ICO = '<svg class="hs-ico" viewBox="0 0 24 24" aria-hidden="true"><defs><radialGradient id="wdG" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#fff6d0"/><stop offset=".6" stop-color="#ffd76a"/><stop offset="1" stop-color="#c8901e"/></radialGradient></defs>'
  + '<path d="M12 1.5v3M12 19.5v3M1.5 12h3M19.5 12h3M4.6 4.6l2.1 2.1M17.3 17.3l2.1 2.1M4.6 19.4l2.1-2.1M17.3 6.7l2.1-2.1" stroke="#15181f" stroke-width="2.8" stroke-linecap="round"/>'
  + '<path d="M12 1.5v3M12 19.5v3M1.5 12h3M19.5 12h3M4.6 4.6l2.1 2.1M17.3 17.3l2.1 2.1M4.6 19.4l2.1-2.1M17.3 6.7l2.1-2.1" stroke="#ffe39a" stroke-width="1.3" stroke-linecap="round"/>'
  + '<circle cx="12" cy="12" r="5.6" fill="url(#wdG)" stroke="#15181f" stroke-width="1.5"/><circle cx="12" cy="12" r="3.3" fill="none" stroke="#9a6a10" stroke-width=".9"/></svg>';
function fieldCardHTML(it, p, s) {
  const c = C(it);
  const hidden = spellHidden(it, p);
  const cls = [];
  if (G.fx.act === it.uid) cls.push("acting");
  if (G.fx.tgt === it.uid || G.fx.thr === it.uid) cls.push("targeted");
  if (G.fx.counter === it.uid) cls.push("countering");
  if (G.fx.reveal === it.uid) cls.push("revealing");
  if (isUnit(it) && it.t && G.fx.aura && G.fx.aura.includes(it.uid)) cls.push("aura-hit");   // 2026-11-16 전투 중 오라가 켜지거나 커진 수 (engine step → fx.aura)
  if (isUnit(it) && G.fx.auraSrc && G.fx.auraSrc.includes(it.uid)) cls.push("aura-src");
  if (isUnit(it) && it.t && G.phase !== "combat" && auraPrepPulse(it)) cls.push("aura-hit");   // 준비 단계: 놓고 옮길 때 오라가 오르면 바로 빛남
  if ((G.sel && G.sel.kind === "field" && G.sel.p === p.idx && G.sel.slot === s) || G.inspect === it.uid) cls.push("selected");
  if (it.summoned === G.turn && G.phase !== "combat") cls.push("fresh");
  if ((FX.drag && FX.drag.uid === it.uid) || FX.returning === it.uid) cls.push("drag-src");
  if (FX.charOut.has(it.uid)) cls.push("char-out");
  if (it.item) cls.push("equipped");
  const attrs = `data-uid="${it.uid}" data-zone="field" data-p="${p.idx}" data-s="${s}"`;
  if (hidden && G.fx.reveal !== it.uid && G.fx.shown !== it.uid) return `<div class="card-back field-back ${cls.join(" ")}" ${attrs} title="상대가 뒷면으로 놓은 마법"></div>`;
  if (isUnit(it) && it.t && !it.t.alive) cls.push("dying");
  let badges = "";
  if (isUnit(it) && it.t) {
    if (it.t.shield) badges += `<span class="bd bd-sh" data-tip="◈ 보호막${it.t.shield === "half" ? " 코인" : ""}\n${esc(it.t.shield === "half" ? "이번 전투에서 처음 받는 피해의 절반(올림)을 막는다." : SPELL_KW["보호막"])}">${HOLY_SHIELD_ICO}</span>`;   // v3.57.5 코인 보호막은 절반 · v3.61.1 bd-sh: 검은 칩 없이 성스러운 방패 그림, 다른 표시보다 크게(css/battle-v19.css)
    if (it.t.ward > 0 && !it.t.wardUsed) badges += `<span class="bd bd-ward" data-tip="${esc(`가호 ${it.t.ward}\n${itemKwDesc("[가호 " + it.t.ward + "]")}`)}">${WARD_ICO}<b>${it.t.ward}</b></span>`;   // 2026-11-28 가호가 남아 있는 동안(이번 턴 아직 안 씀)
    if (it.t.taunt) badges += `<span class="bd bd-guard" data-tip="수호\n${esc(SPELL_KW["수호"])}">${statIco("d")}</span>`;
    if (it.t.lock) badges += '<span class="bd bd-lock" data-tip="⚓ 저주 면역\n이번 턴 방어가 깎이지 않는다 (올리는 것은 붙음 · 피해는 받는다)">⚓</span>';
    { const pz = abilOf(it).u === "charge" ? Math.max(0, Math.min(2, (it.t.keep && it.t.keep.charge) || 0)) : 0;   // v3.66.2 [축전] 쌓인 플라즈마: 글자 없이 ⚡만(쌓인 만큼), 마우스를 올리면 뜻
      if (pz) badges += `<span class="bd bd-plasma" data-tip="${esc(`플라즈마: ${pz} / 2\n내 마법이 발동할 때마다 1씩 쌓인다(턴이 지나도 남음). 2가 되면 다음 전투가 시작될 때 상대 유닛 모두 체력 −2, 플라즈마는 0이 된다.`)}">${"⚡".repeat(pz)}</span>`; }
    { const mn = abilOf(it).u === "absorb" ? Math.max(0, Math.min(4, (it.t.keep && it.t.keep.mana) || 0)) : 0;   // 2026-11-28 [마력 흡수] 쌓인 마력: 🔮 + 숫자
      if (mn) badges += `<span class="bd bd-mana" data-tip="${esc(`마력: ${mn} / 4\n상대 마법이 발동할 때마다 1씩 쌓인다(턴이 지나도 남음). 다음 턴이 시작될 때 모은 마력이 그 턴의 에테르가 된다.`)}">🔮<b>${mn}</b></span>`; }
    if (it.t.thorns) { const ps = typeof fitPieces === "function" ? fitPieces(it.t.thornsP || [], it.t.thorns) : [it.t.thorns];   // v3.84 같은 능력은 칸마다 따로 — 칸이 여럿이면 "✶1+1"
      badges += `<span class="bd bd-thorn" data-tip="${esc(`✶${ps.join("+")} ${ps.map(n => "가시 " + n).join(" · ")}\n${itemKwDesc("[가시 " + ps[0] + "]")}${ps.length > 1 ? "\n칸마다 따로 — 공격해 온 유닛이 가시 피해를 하나씩 차례로 받는다" : ""}`)}">✶${ps.join("+")}</span>`; }
    { const fb = FX.blood[it.uid], nb = G.phase === "combat" || !fb ? (it.t.blood ? it.t.blood.length : 0) : fb.v.length;   // v3.87 [피의 맹세] 피(🩸): 전투 중엔 결속 · 옮겨 받은 피, 다음 턴 준비 때는 사라지며 공격이 오르는 동안(bloodRiseFx)
      if (nb) badges += `<span class="bd bd-blood" data-tip="${esc(`피 ${nb}개 (피의 맹세)\n결속한 아군이 쓰러지면 가진 피가 모두 바로 뒤 아군에게 옮겨 간다. 남의 피를 머금고 전투에서 살아남으면 다음 턴 준비 때 그 피 주인들이 쓰러질 때의 공격만큼 공격이 오른다(그 턴만).`)}">${nb > 3 ? "🩸×" + nb : "🩸".repeat(nb)}</span>`; }
    if (it.t.rest) badges += '<span class="bd bd-rest" data-tip="✖ 행동 불가\n이번 턴에는 공격하지 못한다">✖</span>';
    if (it.t.tide) badges += `<span class="bd bd-tide" data-tip="${esc(it.t.tide === "in" ? "≋ 밀물\n물때를 받아 이번 턴 공격이 올랐다." : "≋ 썰물\n물때를 받아 이번 턴 방어가 올랐다.")}">≋</span>`;   // 2026-11-24 인어 [물때] (engine mrTideOne)
    if (typeof a3HasBow === "function" && a3HasBow(it)) badges += `<span class="bd bd-bow" data-tip="🏹 활\n${esc(SPELL_KW["활"])}">🏹</span>`;   // v3.93 벨루미르의 별 [활] (engine a3HasBow)
    if (c.tok) badges += `<span class="bd bd-tok" data-tip="✧ 마법이 부른 유닛${it.tokTemp ? "\n이번 턴만 전장에 있다" : ""}">✧</span>`;
    if (it.t.endure) badges += `<span class="bd bd-shield" data-tip="✚ 불굴\n${esc(SPELL_KW["불굴"])}">✚</span>`;   // v3.11
    if (it.t.pierce) badges += `<span class="bd bd-thorn" data-tip="➶ 꿰뚫기\n${esc(SPELL_KW["꿰뚫기"])}">➶</span>`;   // v3.11
    if (it.t.stolen) badges += '<span class="bd bd-tok" data-tip="☾ 빼앗은 유닛\n전투가 끝나면 흩어져 원래 주인의 소각장으로 간다">☾</span>';   // v3.11
    if (it.mod && !(FX.curse && FX.curse.has(it.uid))) badges += `<span class="bd bd-mod" data-tip="이 카드에 걸린 변화\n이 판 내내 남는다${(it.modBy || []).filter(m => m.src).map(m => "\n「" + esc(m.src) + "」").join("")}">${Object.keys(it.mod).filter(k => it.mod[k]).map(k => STAT_KO[k][0] + sgnNum(it.mod[k])).join(" ")}</span>`;
  }
  const live = isUnit(it) && it.t ? { a: it.t.a, d: it.t.d, h: Math.max(0, hpLeft(it)), max: it.t.h, pins: livePins(it), off: it.t.off || null, au: it.t.au || null } : null;   // au: 레어 오라 몫 — 그 스탯은 오라 색(js/view.js statCellHTML)
  if (live && FX.blood[it.uid] && G.phase !== "combat") live.a -= FX.blood[it.uid].v.reduce((s, e) => s + e.a, 0);   // v3.87 피가 사라지며 하나씩 오르는 동안: 아직 오르지 않은 몫을 뺀다
  const cq = live && FX.curse && FX.curse.get(it.uid);   // v3.9.10 저주 발동 연출 전: 아직 깎이지 않은 값
  if (cq) for (const k of ["a", "d", "h"]) if (cq.rem[k]) { live[k] -= cq.rem[k]; if (k === "h") live.max -= cq.rem[k]; }
  // v1.9.3: 장착한 아이템의 특수 능력을 캐릭터 그림 아래에 띠로 보인다(마우스를 올리면 뜻).
  //         아래에 겹쳐 깔린 아이템 카드(.c-under)는 진짜 카드 조각이라, 삐져나온 부분에 마우스를 올리거나 누르면 그 아이템이 보인다
  let item = "", under = "";
  if (it.item) {
    const ic = CARDS[it.item.id];
    // v1.9.4: 아래 카드 안에 진짜 아이템 카드를 그린다. 누르면 아이템이 앞으로, 유닛이 뒤로 (FX.itemFront, 전투 중에는 늘 유닛이 앞)
    under = `<div class="c-under" data-under="1">${cardHTML(ic, { size: "md", cls: "under-card", slim: true })}<span class="u-name">◆ ${esc(ic.name)}</span></div>`;
    if (FX.itemFront.has(it.uid) && G.phase !== "combat") cls.push("item-front");
    const chips = equipChipsHTML(ic, it.t && it.t.off, it);
    item = chips ? `<div class="c-equip">${chips}</div>` : "";
  }
  // v3.65 마법이 이번 턴 걸어 준 능력(t.gx: 치명 · 연쇄 · 흡혈 …)도 같은 띠에 보랏빛 ✦ 칩으로 (css/cardtext.css .c-gx)
  let gxc = isUnit(it) && it.t ? grantChipsHTML(it.t.gx, it.t.off) + auraChipsHTML(it.t.au) : "";   // 2026-11-15 받은 레어 오라 ◎ 칩
  // v3.65 [출혈]: 걸린 출혈(t.bleed, 이번 전투만)을 붉은 칩으로 — 맞붙음이 끝날 때마다 그만큼 체력이 깎인다
  if (isUnit(it) && it.t && it.t.keep && it.t.keep.scorch > 0) for (const b of gbBurns(it)) gxc += `<span class="c-eq-ab c-scorch" data-tip="${esc(`화상 ${b.n}\n붙은 그 자리에서는 피해가 없다.\n다음 턴 전투가 시작될 때 체력 −${b.n} (방어 무시), 그 뒤 꺼진다.${b.n >= 2 ? `\n꺼지면서 양옆 유닛에게 [화상 ${b.n - 1}]이 옮겨붙는다.` : ""}`)}">화상 ${b.n}</span>`;   // v3.88 [화상 N]은 가시처럼 따로따로 (engine gbScorch · gbBurns)
  if (isUnit(it) && it.t && it.t.sac && it.t.sac.length) gxc += `<span class="c-eq-ab c-sac" data-tip="${esc("제물 증표\n이번 전투에서 쓰러지면 제물을 바친 쪽의 생명이 돌아오고, 이 카드는 그쪽 소각장으로 간다")}">제물</span>`;   // 2026-11-17 [제물 증표] (engine abMark)
  if (isUnit(it) && it.t) for (const e of a1CurseList(it)) gxc += `<span class="c-eq-ab c-curse" data-tip="${esc(A1_CURSE[e.kind].tip(e.n))}">${e.ko} ${e.n}</span>`;   // v3.95 [저주]: 걸린 공포 · 역병 (engine "v3.95 마족" 절)
  if (isUnit(it) && it.t && it.t.bleed > 0) gxc +=`<span class="c-eq-ab c-bleed" data-tip="${esc(`출혈 ${it.t.bleed}\n맞붙음이 끝날 때마다 체력 −${it.t.bleed} (이번 전투)`)}">출혈 ${it.t.bleed}</span>`;
  if (gxc) item = item ? item.replace(/<\/div>$/, gxc + "</div>") : `<div class="c-equip">${gxc}</div>`;
  const artx = isUnit(it) && it.t && abilOf(it).u === "scrap" ? scrapPileHTML(it) : "";   // v3.31.1 [고철 골렘] 고철 더미
  return cardHTML(c, { size: "md", live, badges, extra: item, under, cls: cls.join(" "), attrs, slim: true, artx });
}
/* ---------- v3.31.1 [고철 골렘] 고철 더미 (css/fmcard.css 맨 아래) ----------
   브론의 첫 골렘 그림 왼쪽 아래에 모은 고철(0~3)이 조각으로 쌓인다: 톱니 · 철판 · 볼트 순서로 아래 둘 → 가운데.
   빈 자리는 흐린 윤곽. 고철이 늘면 새 조각이 위에서 떨어져 앉는다 — 화면을 다시 그려도 끊기지 않게 음수 animation-delay로 이어 간다 */
const SCRAP_SVG = [
  (() => { let d = ""; for (let i = 0; i < 16; i++) { const a = i * Math.PI / 8 - Math.PI / 16, r = i % 2 ? 7.4 : 10.2; d += (i ? "L" : "M") + (12 + r * Math.cos(a)).toFixed(1) + " " + (12 + r * Math.sin(a)).toFixed(1) + (i % 2 ? "" : "L" + (12 + r * Math.cos(a + Math.PI / 8 * .55)).toFixed(1) + " " + (12 + r * Math.sin(a + Math.PI / 8 * .55)).toFixed(1)); } return `<path d="${d}Z"/><circle cx="12" cy="12" r="3" fill="#000" fill-opacity=".55"/>`; })(),
  '<path d="M2.6 8.4 19.8 4.6l1.6 9.6-6 .4-1 4.8-11.4 1.4z"/><circle cx="6" cy="10.4" r="1.2" fill="#000" fill-opacity=".5"/><circle cx="16.8" cy="8.2" r="1.2" fill="#000" fill-opacity=".5"/><circle cx="7" cy="17" r="1.2" fill="#000" fill-opacity=".5"/>',
  '<path d="M8.4 2.6h7.2l3.6 5.2-3.6 5.2H8.4L4.8 7.8z"/><path d="M10 13h4v8.4h-4z"/><path d="M10 15.2h4M10 17.6h4M10 20h4" stroke="#000" stroke-opacity=".45" stroke-width="1"/>'
];
function scrapPileHTML(it) {
  if (!FX.scrap) { FX.scrap = new Map(); FX.scrapNew = new Map(); }
  const n = Math.max(0, Math.min(3, (it.t.keep && it.t.keep.scrap) || 0)), seen = FX.scrap.get(it.uid), now = performance.now();
  if (seen != null && n > seen) FX.scrapNew.set(it.uid, { from: seen, t0: now });
  FX.scrap.set(it.uid, n);
  const fr = FX.scrapNew.get(it.uid), age = fr ? now - fr.t0 : Infinity;
  const bits = SCRAP_SVG.map((svg, i) => {
    const on = i < n, drop = on && fr && i >= fr.from && age < 1400;
    const st = drop ? ` style="animation-delay:${Math.round((i - fr.from) * 160 - age)}ms"` : "";
    return `<i class="sp sp-${i}${on ? " on" : ""}${drop ? " drop" : ""}"${st}><svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">${svg}</svg></i>`;
  }).join("");
  const tip = `고철 ${n} / 3\n[고철 골렘] 이 유닛이 전장에 있는 동안 내 유닛(소환물 빼고)이 쓰러질 때마다 고철 1.\n3이 되면 전투가 끝날 때 빈 칸에 '고철 골렘'(3/2/5)을 세우고 고철 −3. 턴이 지나도 남는다.`;
  return `<div class="scrap-pile${n >= 3 ? " full" : ""}" data-tip="${esc(tip)}">${bits}<b class="sp-n">${n}<small>/3</small></b></div>`;
}
/* v3.20 전장 유닛의 이번 턴 표시 { 스탯: "L"|"U"|"D" } — 유닛 · 아이템 · 마법이 건 것(t.floor) */
function livePins(it) { const f = (it.t && it.t.floor) || {}, o = {}; for (const k in f) if (f[k] && f[k].m) o[k] = f[k].m; return o; }
/* v1.9.3: 장착 아이템의 특수 능력 띠. 능력마다 한 칸, 마우스를 올리면 이름과 뜻. 능력이 없는 아이템(스탯만 올림)은 띠 없음 — 이름은 아래 카드에 보인다 */
/* v3.65 마법이 이번 턴 걸어 준 능력 칩 { crit: true, magic: 2, … } → 「✦ 치명」. 턴이 바뀌면 resetTurn이 t.gx를 지워 저절로 사라진다 */
function grantChipsHTML(gx, off) {
  if (!gx) return "";
  return Object.keys(gx).filter(k => gx[k] && !chipOff((typeof GRANT_KO !== "undefined" && GRANT_KO[k]) || k, off)).map(k => {   // v3.65.2 꺼진 능력은 감춘다
    const n = (typeof GRANT_KO !== "undefined" && GRANT_KO[k]) || k, v = gx[k], name = typeof v === "number" && v > 0 && k !== "crit" && k !== "chain" && k !== "magic" ? `${n} ${v}` : n;   // 2026-11-16 [방어무시]는 수치 없음
    const d = typeof itemKwDesc === "function" ? itemKwDesc(`[${name}]`) : "";
    return `<span class="c-eq-ab c-gx" data-tip="${esc(`[${name}] · 이번 턴\n${d ? d + "\n" : ""}— 마법이 걸어 준 능력`)}">${esc(name)}</span>`;
  }).join("");
}
/* 2026-11-15 레어 오라를 받은 유닛 · 2026-11-16 오라 색(호박, css/cardtext.css .c-aura · --aura): t.au = engine rareAuraSync가 적은 몫
   (src = 준 오라 깃발, by = 준 레어 [{ u, g, n: 이름, e: 준 것 }]). 오라가 준 능력(사격 · 증폭 · 방어무시 · 흡혈 · 가호 · 가시 · 바다의 보호)은
   능력마다 ◎ 칩, 스탯만 올린 오라(공격 · 방어)는 오라 이름 칩 하나 — 스탯 숫자도 오라 색이 된다. 마우스를 올리면 "오라 [격노의 함성] +2 (카르노를 쫓는 자)".
   전투가 시작된 뒤 받은 오라는 레어가 쓰러져도 그 턴 끝까지 남는다 — 칩도 그동안 남는다 */
const AURA_EFF_KO = { a: "공격 +", d: "방어 +", ward: "[가호] +", thorns: "[가시] +", snipe: "[사격] +", amp: "[증폭] +", magic: "[방어무시]", leech: "[흡혈]", calm: "받는 피해 −" };
const AURA_AB_KO = { snipe: "사격", amp: "증폭", magic: "방어무시", leech: "흡혈", ward: "가호", thorns: "가시", calm: "바다의 보호" };
function auraName(g) { return g === "calm" ? "바다의 보호" : (typeof RARE_AURA !== "undefined" && RARE_AURA[g] ? RARE_AURA[g].n : "오라"); }
/* 이 열쇠(a · d · snipe …)를 준 레어마다 한 줄: "오라 [격노의 함성] 공격 +2 (카르노를 쫓는 자)" */
function auraWhy(au, k) {
  if (!au) return [];
  const by = (au.by || []).filter(b => b.e && b.e[k] != null);
  const fmt = (g, v, n) => `오라 [${auraName(g)}] ${v === true || k === "magic" ? (AURA_EFF_KO[k] || "").replace(/ [+−]$/, "") : (AURA_EFF_KO[k] || k + " +") + v}${n ? ` (${n})` : ""}`;
  if (by.length) return by.map(b => fmt(b.g, b.e[k], b.n));
  return au[k] ? [fmt((au.src || [])[0], au[k], "")] : [];
}
function auraChipsHTML(au) {
  if (!au || !au.src || !au.src.length) return "";
  const tail = "\n— 레어 유닛의 오라. 전투가 시작된 뒤 받은 오라는 레어가 쓰러져도 이 턴이 끝날 때까지 남는다";
  const abs = Object.keys(AURA_AB_KO).filter(k => au[k]);
  const chips = abs.map(k => {
    const v = au[k], name = v === true || k === "magic" ? AURA_AB_KO[k] : k === "calm" ? `${AURA_AB_KO[k]} ${v}` : `${AURA_AB_KO[k]} +${v}`;
    const d = typeof itemKwDesc === "function" ? itemKwDesc(`[${k === "magic" || v === true ? AURA_AB_KO[k] : AURA_AB_KO[k] + " " + v}]`) : "";
    return `<span class="c-eq-ab c-aura" data-tip="${esc(`◎ [${name}] · 오라 · 이번 턴\n${auraWhy(au, k).join("\n")}${d ? "\n" + d : ""}${tail}`)}">${esc(name)}</span>`;
  });
  // 스탯만 준 오라(능력 칩이 없는 깃발)는 이름 칩 하나 — 숫자가 오라 색이라 무엇을 받았는지 보인다
  const statSrc = au.src.filter(g => g !== "calm" && typeof RARE_AURA !== "undefined" && RARE_AURA[g] && !Object.keys(RARE_AURA[g].eff).some(k => AURA_AB_KO[k]));
  for (const g of statSrc) {
    const lines = []; for (const k of ["a", "d"]) for (const l of auraWhy(au, k)) if (l.includes(`[${auraName(g)}]`)) lines.push(l);
    chips.push(`<span class="c-eq-ab c-aura" data-tip="${esc(`◎ [${auraName(g)}] · 오라 · 이번 턴\n${lines.join("\n") || RARE_AURA[g].text.replace("{n}", "1")}${tail}`)}">${esc(auraName(g))}</span>`);
  }
  return chips.join("");
}
/* 준비 단계: 오라 몫이 오르면(놓기 · 옮기기 · 소각으로) 그 카드가 잠깐 오라 색으로 빛나고 "오라 ⚔+2"가 뜬다. 화면만 — 판 상태와 무관 */
function auraPrepPulse(it) {
  const m = FX.auraSeen || (FX.auraSeen = new Map()), pz = FX.auraPz || (FX.auraPz = new Map());
  const au = it.t.au || null, now = performance.now();
  const was = m.has(it.uid) ? m.get(it.uid) : it.summoned === G.turn ? null : undefined;   // 방금 낸 유닛은 처음부터 오라 옆에 놓여도 빛난다
  m.set(it.uid, au ? JSON.parse(JSON.stringify(au)) : null);
  if (was !== undefined && au && typeof auraFloatText === "function") {
    const d = {}, o = was || {};
    for (const k in au) { if (k === "src" || k === "by") continue; if (typeof au[k] === "number") { const dv = au[k] - (typeof o[k] === "number" ? o[k] : 0); if (dv > 0) d[k] = dv; } else if (au[k] === true && !o[k]) d[k] = true; }
    if (Object.keys(d).length) { pz.set(it.uid, now); const uid = it.uid, tx = auraFloatText(d); setTimeout(() => floatAt(uid, tx, "aura"), 60); }
  }
  const t0 = pz.get(it.uid);
  return t0 != null && now - t0 < 900;
}
function equipChipsHTML(ic, off, host) {   // v3.65.2 off: 능력 끄기에 꺼진 능력 이름들 — 그 칩은 감춘다 (js/view.js chipOff)
  const list = itemKwList(ic.item).filter(([k]) => k && !isPinAb(k));   // v3.33 표시(고정 · 버팀 · 눌림) 칩은 빼고 — 스탯 옆 기호로 보이고, 누르면 설명 패널에 나온다
  // v3.84 능력 상한: 유닛 능력이 칸을 다 차지해 붙지 않는 아이템 능력은 흐리게 긋는다(js/cards.js ABIL_CAP)
  const cut = host && typeof unitAbilSlots === "function" ? new Set(unitAbilSlots(C(host), ic.item).cut.map(x => x.raw)) : null;
  const chips = list.filter(([k]) => !chipOff(k, off)).map(([k, v]) => {
    const x = cut && cut.has(k);
    return `<span class="c-eq-ab${x ? " c-cut" : ""}" data-tip="${esc(k + (x ? `\n붙지 않음 — 유닛 특수능력은 ${ABIL_CAP}개까지(유닛 능력이 먼저)` : "") + "\n" + (v || ic.item.evText || "") + "\n— " + ic.name)}">${esc(k.replace(/^\[|\]$/g, ""))}</span>`;
  });
  return chips.join("");
}
function selHandCard(p, ctrl) {
  const sel = G.sel;
  const it = ctrl && sel && sel.kind === "hand" ? p.hand.find(x => x.uid === sel.uid) : null;
  return it ? C(it) : null;
}
/* 소각장 = 성화대(pyreHTML) + 이름표 + 장수.
   v3.9.3: 넓은 화면에서는 전장 줄이 아니라 핸드 줄 왼쪽 칸(render의 .p-well)에 놓인다 */
function burnHTML(p, ctrl) {
  const top = p.burn.length ? CARDS[p.burn[p.burn.length - 1]] : null;
  return `<div class="zone burn${ctrl && G.sel ? " valid" : ""}" id="burn${p.idx}" data-act="burn" data-p="${p.idx}" title="소각장 ${p.burn.length}장 — 카드를 에테르로 되돌려 보내는 불">
      ${pyreHTML(top, p.burn.length)}
      <div class="zone-label">소각장</div><div class="zone-count">${p.burn.length}</div></div>`;
}
/* side(v3.9.3): 넓은 화면에서 전장 줄 왼쪽 칸에 놓을 깃발 + 에테르(.f-flag). 없으면 예전처럼 소각장(.f-well) */
function fieldRowHTML(p, isMe, ctrlAll, side) {
  const ctrl = ctrlAll && isMe;
  const sel = G.sel, selC = selHandCard(p, ctrl);
  const slots = p.field.map((it, s) => {
    let cls = "slot";
    if (ctrl) {
      if (selC && selC.type !== "item" && !it && !canPlay(p, selC)) cls += " valid";
      if (selC && selC.type === "item" && isUnit(it) && !it.item && canEquip(selC, C(it)) && !canPlay(p, selC)) cls += " valid-equip";
      // 2026-11-16 전장 카드를 끄는 동안에만 다른 칸이 받을 수 있다(누르기로 옮기기는 뺐지만 끌어서 옮기기는 이 표시가 있어야 놓인다)
      if (FX.drag && FX.drag.kind === "field" && sel && sel.kind === "field" && sel.p === p.idx && s !== sel.slot) cls += " valid-move";
    }
    if (s === 0) cls += " front";
    return `<div class="${cls}" data-act="slot" data-p="${p.idx}" data-s="${s}"><span class="slot-n">${s + 1}</span>${it ? PATCH.cut("u" + it.uid, fieldCardHTML(it, p, s)) : ""}</div>`;
  }).join("");
  const burn = side ? "" : PATCH.cut("#burn" + p.idx, burnHTML(p, ctrl));
  // v3.7.6: 덱은 정면을 본 네모난 카드 더미. 맨 위 카드 뒷면 아래로 옆면 몇 장(최대 4)만 비친다. 기울기·아치 감실(SHRINE_SVG)은 뺐다
  const n = p.deck.length, layers = n ? Math.min(5, 1 + Math.ceil(n / 10)) : 0;
  if (n > 0 && n <= 5 && p.idx === G.viewer && FX.deckLowG !== G) { FX.deckLowG = G; sfx("deck_low"); }   // 2026-11-15 한 판에 한 번
  const deck = PATCH.cut("#deck" + p.idx, `<div class="zone deck${n ? "" : " empty"}" id="deck${p.idx}" title="덱 ${n}장">
      <div class="deck-stack" style="--n:${layers}">${Array.from({ length: layers }, (_, i) => `<div class="deck-card" style="--i:${i}"></div>`).join("")}</div>
      <div class="zone-label">덱</div><div class="deck-n">${n}</div></div>`);
  // v1.4.1: 소각장은 왼쪽 열(상대 것은 위 끝, 내 것은 아래 끝), 오른쪽 열은 덱. 내 덱 왼쪽은 작은 게임(파친코·결정) 자리. v3.7.7: 셔플 명판은 내 덱 바로 아래
  return `<div class="frow ${isMe ? "frow-bot" : "frow-top"}" data-p="${p.idx}">${side ? `<div class="f-flag">${side}</div>` : `<div class="f-well">${burn}</div>`}<div class="slots">${slots}</div><div class="f-piles${isMe && !Prefs.get("arcOpen", false) ? " arc-shut" : ""}">${isMe ? '<div class="arc-host"></div>' : ""}${deck}${isMe && ctrl ? shuffleBtnHTML(p) : ""}</div></div>`;
}
/* 셔플: 준비 완료 버튼 바로 아래의 작은 명판 (v1.4.1, 전에는 덱 더미 가운데).
   이번 턴에 카드를 전장에 올렸거나 소각했으면 흐려진다 */
function shuffleBtnHTML(p) {
  const why = shuffleBlock(p), off = !!why;
  // v1.9: 크게, 룬 인장 + 양 끝이 뾰족한 문양 명판 (css/battle-v19.css)
  const label = p.shuffled ? "셔플 사용함" : "셔플";
  return `<button type="button" class="shuffle-btn v19${off ? " used" : ""}" data-act="shuffle" ${off ? "disabled" : ""} data-tip="${esc("셔플 (S)\n핸드를 덱에 섞고 같은 장수를 다시 뽑습니다.\n한 턴에 한 번 · 생명 −1\n카드를 전장에 올리거나 소각한 턴에는 할 수 없습니다." + (why ? "\n\n지금: " + why : ""))}"><span class="sh-seal"><i class="sh-ring"></i>${uiIcon("shuffle")}</span><span class="sh-txt"><span class="sh-t">${label}</span><small>RESHUFFLE</small></span>${p.shuffled ? "" : `<span class="sh-cost">생명 −1</span>`}<kbd>S</kbd></button>`;
}
function etherHTML(p, isMe, ctrlAll) {
  const ctrl = ctrlAll && isMe;
  const selC = selHandCard(p, ctrl);
  const up = upkeepDue(p), left = ether(p), tot = etherTotal(p);
  // v2.4: 칸 0 = 위대한 정수(맨 위 금 보석), 1~12 = 결정(구슬 둘레). 밝음 = 쓸 수 있음, 어두움 = 이번 턴에 씀, 비어 있음 = 아직 결정이 없음
  const usedN = Math.min(tot, tot - Math.max(0, left));
  const slotsN = RULES.essence + RULES.maxCrystals, slots = [];
  for (let i = 0; i < slotsN; i++) { const has = i < tot; slots.push({ ess: i < RULES.essence, has, used: has && i >= tot - usedN }); }
  const canCrys = ctrl && selC && crysLeft(p) > 0 && p.crystals.length < RULES.maxCrystals;
  const sub = [p.bonusNow ? `보너스 +${p.bonusNow}` : "", p.bonus ? `다음 턴 +${p.bonus}` : "", up ? `유지비 −${up}` : "", p.reloadNow ? `장전 −${p.reloadNow}` : ""].filter(Boolean).join(" · ");
  // 결정화 가능 여부: 이번 턴에 핸드를 결정으로 바칠 수 있는지 한눈에
  const maxed = p.crystals.length >= RULES.maxCrystals, done = crysLeft(p) <= 0;
  const myTurn = prepIdx() === p.idx;
  // v3.19.8 결정화 손짓: 처음 하는 사람에게 핸드 → 이 구슬로 날아드는 유령 카드 + 두 줄 명판 (css/crys-hint.css, CrysHint)
  const teach = ctrl && myTurn && !maxed && !done && p.hand.length > 0 && !FX.drag && CrysHint.on();
  // 2026-11-22 결정화 재촉: 판 초반(결정 CRYS_NUDGE개 미만)이나 에테르가 0일 때, 이번 턴에 아직 결정화하지 않았으면 구슬이 반짝이고(.nudge) 명판이 두 줄로 방법을 알려 준다.
  // 카드를 골랐으면 "여기를 눌러 결정화"로 바뀐다(폰: 카드 누르기 → 구슬 누르기). 결정화하면 그 턴에는 꺼진다. 화면 연출만 — 판 상태와 상관없음
  const nudge = ctrl && crysOpen(p) && !FX.drag && (p.crystals.length < CRYS_NUDGE || tot <= 0);
  const plate = canCrys ? `<b>여기를 눌러 결정화</b><small>고른 카드를 바치고 바로 에테르 +1</small>` : `<b>결정화 · 카드 1장을 여기로</b><small>카드를 누른 뒤 이 구슬 누르기 · 에테르 +1</small>`;
  const crys = maxed ? `<span class="cry-state max" title="결정이 최대(${RULES.maxCrystals})입니다">결정 최대</span>`
    : done ? `<span class="cry-state done" title="결정화할 수 있는 장수를 다 썼습니다. 한 턴에 ${RULES.crystalsPerTurn}장씩 쌓입니다">결정화 완료</span>`
    : myTurn && (teach || nudge) ? `<span class="cry-state ok cry-teach" title="카드를 누른 뒤 이 구슬을 누르거나, 구슬로 끌어 놓거나, C 키로 결정화. 바로 에테르 +1. 한 턴에 ${RULES.crystalsPerTurn}장씩 쌓이고, 안 쓰면 다음 턴으로 넘어갑니다">${plate}</span>`
    : myTurn ? `<span class="cry-state ok" title="핸드를 에테르로 끌어 놓거나 C 키로 결정화. 한 턴에 ${RULES.crystalsPerTurn}장씩 쌓이고, 안 쓰면 다음 턴으로 넘어갑니다">결정화 가능 ${crysLeft(p)}</span>`
    : `<span class="cry-state" title="자기 준비 단계에만 결정화할 수 있습니다. 한 턴에 ${RULES.crystalsPerTurn}장씩 쌓입니다">결정화 ${crysLeft(p)}</span>`;
  // 에테르 제단: 가운데 정수 구슬(남은/이번 턴 에테르), 둘레의 마법진에 정수 1 + 결정 12칸이 박힌다
  return `<div class="ether altar${teach ? " teach" : ""}${nudge ? " nudge" : ""}${canCrys ? " valid" : ""}${left < 0 ? " short" : ""}${p.bonusNow ? " boosted" : ""}" data-act="ether" data-p="${p.idx}" id="crys${p.idx}" data-tip="${esc(`에테르 ${left} / ${tot}\n가운데 = 이번 턴 남은 에테르 / 이번 턴 에테르\n둘레 = 결정 ${p.crystals.length}/${RULES.maxCrystals} (결정 하나 = 매 턴 에테르 1)\n빛나는 결정 = 쓸 수 있음 · 어두운 결정 = 이번 턴에 씀\n결정화: 핸드 1장을 누른 뒤 여기를 누르기 · 여기로 끌어 놓기 (한 턴 ${RULES.crystalsPerTurn}장, 카드는 소각장으로)`)}">
      <div class="eth-ring">
        ${etherAltarSVG(p.idx, slots)}
        <div class="eth-orb"><b>${left}</b><span>/${tot}</span></div>
      </div>
      <div class="eth-foot">${crys}${sub ? `<span class="ether-sub">${sub}</span>` : ""}</div></div>`;
}
/* v3.19.8 결정화 손짓 (css/crys-hint.css): 결정화를 모르는 사람이 많아서, 내 준비 단계에 결정화할 수 있으면
   핸드 맨 왼쪽 카드 자리에서 카드 한 장(뒷면)이 에테르 구슬로 날아드는 모습을 되풀이해 보이고, 구슬 아래 명판을 두 줄로 키운다.
   결정화를 CRYS_TEACH번 해 보면 다시 나오지 않는다 (Prefs crysTeach, 연습 대전을 다시 켜면 0으로). 판 상태 · 온라인 동기화와는 상관없는 화면 연출
   v3.24.3: 튜토리얼 ③ 연습 대전(cfg.practice)에서만. 컴퓨터 · 원정 · 대전 · 온라인에서는 나오지 않는다(작은 "결정화 가능 N" 명판은 그대로)
   2026-11-22: 시작 에테르가 0이 되어 결정화를 모르면 첫 턴부터 막힌다 — 어느 판에서든, 결정화를 CRYS_TEACH번 해 볼 때까지 나온다 */
const CRYS_TEACH = 3;
const CRYS_NUDGE = 4;   // 2026-11-22 결정이 이보다 적으면(판 초반) 결정화하지 않은 턴마다 구슬이 반짝인다 (etherHTML nudge)
const CrysHint = {
  el: null,
  off() { return typeof Prefs === "undefined" || !!Prefs.get("guideOff", false); },   // 2026-11-22 첫 판 안내에서 "안내 끄기"를 눌렀으면 손짓 · 레벨 글자 모두 끔
  on() { return !!(G && G.cfg && !G.cfg.headless) && !this.off() && (+Prefs.get("crysTeach", 0) || 0) < CRYS_TEACH; },
  // 2026-11-22 결정화로 에테르가 오르면 구슬 위에 "Lv N" 글자가 떠올라 사라진다 — 이제 몇 레벨 카드까지 낼 수 있는지. 화면 연출만
  levelUp(p) {
    if (this.off() || !G || G.cfg.headless) return;
    const myG = G;
    setTimeout(() => {
      const n = G === myG ? ether(p) : 0, ring = n > 0 && boardEl && boardEl.querySelector("#crys" + p.idx + " .eth-ring");
      if (!ring) return;
      const r = ring.getBoundingClientRect(), el = document.createElement("div");
      el.className = "crys-lv"; el.setAttribute("aria-hidden", "true");
      el.innerHTML = `<b>Lv ${n}</b><small>에테르 ${n} · Lv ${n} 카드까지 낼 수 있어요</small>`;
      el.style.left = (r.left + r.width / 2).toFixed(1) + "px"; el.style.top = r.top.toFixed(1) + "px";
      document.body.appendChild(el);
      setTimeout(() => el.remove(), 2600);
    }, 60);   // 결정화 뒤 render가 구슬을 다시 그린 다음에 자리를 잰다
  },
  learn() { if (this.on()) Prefs.set("crysTeach", (+Prefs.get("crysTeach", 0) || 0) + 1); },
  hide() { if (this.el) { this.el.remove(); this.el = null; } },
  // 날아가는 카드는 화면 맨 위 연출 층(#fx-layer)에 한 번만 만들어 두고(다시 그려도 움직임이 끊기지 않게) 자리만 고친다.
  // 도착점 = 에테르 구슬 가운데, 출발점 = 핸드 맨 왼쪽 카드 가운데. 화면을 다시 그릴 때 · 창 크기가 바뀔 때
  place() {
    const ring = boardEl && boardEl.querySelector(".ether.altar.teach .eth-ring");
    const card = ring && boardEl.querySelector(".hand-me .hand-slot:not(.drag-src) .hand-card");
    const layer = card && (fxLayer() || document.body);
    if (!ring || !card || !layer) { this.hide(); return; }
    const o = ring.getBoundingClientRect(), c = card.getBoundingClientRect();
    if (!o.width || !c.width) { this.hide(); return; }
    if (!this.el || !this.el.isConnected) {
      this.hide();
      const g = document.createElement("div"); g.className = "crys-ghost"; g.setAttribute("aria-hidden", "true");
      g.innerHTML = `<i class="ch-ring"></i><span class="ch-x"><span class="ch-y"><img class="ch-card" src="img/ui/deck/card_back.png?v=3" alt="" draggable="false"></span></span>`;
      layer.appendChild(g); this.el = g;
    }
    const s = this.el.style, ox = o.left + o.width / 2, oy = o.top + o.height / 2;
    s.left = ox.toFixed(1) + "px"; s.top = oy.toFixed(1) + "px";
    s.setProperty("--dx", (c.left + c.width / 2 - ox).toFixed(1) + "px");
    s.setProperty("--dy", (c.top + c.height / 2 - oy).toFixed(1) + "px");
    s.setProperty("--gw", (c.width * .62).toFixed(1) + "px");
    s.setProperty("--rw", (o.width * .62).toFixed(1) + "px");
  }
};
if (typeof addEventListener === "function") addEventListener("resize", () => CrysHint.place());

/* v3.47 깃발 그림 자리: 그림 파일이 들어오면 여기 경로만 채운다. {id} = 단체 ID(A1 … G3). 프롬프트 tools/art/prompts/flags.md
   emblem = 단체 대표 문장(정사각, 투명) — 명판의 문장 방패 자리에 코드 방패 대신 들어간다
   plate  = 명판 천(가로 4:1, 투명) — 코드로 그린 천 · 장대 대신 바탕에 깔린다. 아이디 · 전적은 그 위에 글자로
   v3.48.1 받은 그림만 쓴다 — has에 적힌 깃발만 그림, 나머지는 지금처럼 코드 그림. 새 그림을 받으면 파일을 넣고(문장 320×320 · 천 1200×300 PNG, 원본은 tools/art/out/raw/ui/) has에 ID를 더한다 */
const FLAG_ART = { emblem: "img/ui/emblem/{id}.png?v=2", plate: "img/ui/banner/{id}.png?v=1",
  has: { emblem: ["A1", "A2", "A3", "B1", "B2", "B3", "G1", "G2", "G3"], plate: ["A1", "A2", "A3", "B1", "B2", "B3", "G1", "G2", "G3"] } };
const flagArt = (k, g) => (FLAG_ART[k] && g && FLAG_ART.has[k].includes(g) ? FLAG_ART[k].replace("{id}", g) : "");
/* 명판 둘째 줄: 사람은 "12승 8패 · 승률 60%", 컴퓨터는 단체 이름 · 컴퓨터 */
function npRecHTML(p, gr) {
  const R = !p.isAI && p.rec;
  if (!R) return `<small class="np-sub">${gr ? gr.name : FACTIONS[p.faction].name}${p.isAI ? (p.ai === "hard" ? " · 컴퓨터 (어려움)" : " · 컴퓨터") : ""}</small>`;
  const n = R.w + R.l, rate = n ? Math.round(R.w / n * 100) : null, num = x => x.toLocaleString("ko-KR");
  /* 2026-12-01 대전 중 명판 둘째 줄 = 깃발 이름(컴퓨터 명판과 같은 꼴, 사용자 — "0승 0패 | 승률"은 판 중에 덜 중요). 전적 · 승률은 말풍선에만 */
  return `<small class="np-sub" data-tip="${esc(`전적 ${num(R.w)}승 ${num(R.l)}패 · 승률 ${rate == null ? "— (아직 대전 기록 없음)" : rate + "%"}\n이 판을 시작할 때의 기록입니다.`)}">${gr ? gr.name : FACTIONS[p.faction].name}</small>`;
}
/* 명판: 아이디(온라인 대전에서 상대 아이디가 들어갈 자리) · 전적과 승률 · 역할. 에테르 왼쪽에 놓인다 */
function nameplateHTML(p) {
  const gr = p.group ? GROUPS[p.group] : null, isAtk = p.idx === G.attacker;
  // 군기(軍旗): 장대에 걸린 단체의 깃발과 문장 방패. v3.7.9부터 내 깃발도 상대처럼 가로로 펄럭인다(긴 아이디가 한 줄에 다 보이게)
  const mine = p.idx === G.viewer;
  const cloth = "M4 6H96L86 50 96 94H4Z", trim = "M8.5 12H88L80 50 88 88H8.5Z", rod = "M2 0V100";
  // 아이디가 깃발 글자 칸보다 길면 render 끝에서 fitNameIds가 글씨만 줄인다(말줄임 없이 다 보이게)
  // v3.47 그림이 있으면(FLAG_ART) 문장 = 그림, 천 = 그림. 없으면 지금처럼 코드 방패 + 임시 문양(glyphSVG)과 코드 천
  const embArt = gr && flagArt("emblem", p.group), plateArt = gr && flagArt("plate", p.group);
  const emb = gr ? `<span class="np-shield${embArt ? " has-art" : ""}" data-tip="${esc(`${gr.name} · ${gr.role}\n${gr.motto}`)}">${embArt ? `<img class="np-emb" src="${esc(embArt)}" alt="" draggable="false">` : `<svg class="np-sh" viewBox="0 0 64 72" aria-hidden="true"><path d="M32 3 59 12v22c0 17-11 29-27 35C16 63 5 51 5 34V12z"/></svg>${glyphSVG(gr.glyph)}`}</span>` : "";
  return `<div class="nameplate banner bn-h ${mine ? "bn-me" : "bn-foe"} fac-${p.faction}${p.isAI ? " ai" : ""}${plateArt ? " has-plate" : ""}" id="np${p.idx}" style="${gr ? `--gc:${gr.color};` : ""}${plateArt ? `--plate:url('${esc(new URL(plateArt, location.href).href)}')` : ""}">
      <svg class="np-frame" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true"><path class="np-cloth" d="${cloth}"/><path class="np-trim" d="${trim}"/><path class="np-rod" d="${rod}"/></svg>
      ${emb}<div class="np-meta">
        <b class="np-id">${esc(p.name)}</b>
        ${npRecHTML(p, gr)}
        <span class="pi-role ${isAtk ? "r-atk" : "r-def"}">${isAtk ? "공격" : "방어"}</span>
      </div></div>`;
}
/* 값이 바뀐 순간에만 붙는 클래스: 숫자가 한 번 튀어 오른다 (줄면 붉게, 늘면 금빛) */
const BUMP = {};
function bumpCls(key, v) { const was = BUMP[key]; BUMP[key] = v; return was != null && was !== v ? (v < was ? " bump dn" : " bump up") : ""; }
/* v3.62.1 보충 드로우의 생명: 판 상태(p.life)는 refill에서 한 번에 줄지만, 화면에서는 덱에서 뽑힌 카드가 핸드에 한 장 앉을 때마다
   1씩 줄어드는 게 보이게 한다(3장이면 50 → 49 → 48 → 47). LIFE_SHOW[p.idx] = 아직 보여 줄 생명. 판이 바뀌거나 다 줄면 지운다 */
const LIFE_SHOW = {};
/* v3.90 새벽빛 빛 알갱이: 이 수에서 모인 새벽빛(floats의 "lightmote to-i")은 알갱이가 칸에 닿을 때 숫자에 더해 보인다.
   LIGHT_HOLD.v[i] = 아직 날아가는 중인 몫. 판 셈(p.light)은 그대로 — 보이는 값만 lightShown */
const LIGHT_HOLD = { g: null, v: [0, 0] };
function lightShown(p) { return LIGHT_HOLD.g === G ? Math.max(0, p.light - (LIGHT_HOLD.v[p.idx] || 0)) : p.light; }
function lightHoldFrame(floats) {
  if (!G || G.cfg.headless || G.speed === 0 || RM()) return;
  for (const f of floats || []) {
    const m = /\blightmote to-(\d)\b/.exec(f[2] || ""); if (!m) continue;
    if (LIGHT_HOLD.g !== G) { LIGHT_HOLD.g = G; LIGHT_HOLD.v = [0, 0]; }
    const n = +(/\+(\d+)/.exec(f[1]) || [0, 0])[1]; LIGHT_HOLD.v[+m[1]] += n;
  }
}
function lightRelease(i, n) {
  if (LIGHT_HOLD.g !== G) return;
  LIGHT_HOLD.v[i] = Math.max(0, (LIGHT_HOLD.v[i] || 0) - n);
  const chip = document.querySelector(`#pinfo${i} .ps-light`), p = G.players[i]; if (!chip || !p) return;
  const b = chip.querySelector("b"), v = lightShown(p);
  if (b) { b.textContent = v; BUMP["light" + i] = v; b.classList.remove("bump", "up", "dn"); void b.offsetWidth; b.classList.add("bump", "up"); }
  if (!RM()) chip.animate([{ filter: "none" }, { filter: "brightness(1.7) drop-shadow(0 0 10px #ffd86b)", offset: 0.3 }, { filter: "none" }], { duration: 520, easing: "ease-out" });
  const layer = fxLayer(); if (!layer) return;
  const r = chip.getBoundingClientRect(), f = document.createElement("div");
  f.className = "light-pop"; f.textContent = "+" + n;
  f.style.left = (r.left + r.width / 2) + "px"; f.style.top = r.top + "px";
  layer.appendChild(f); setTimeout(() => f.remove(), 1100);
}
/* 빛이 난 곳(막은 유닛 · 정화 유닛 · 생명판)에서 금빛 알갱이가 떠올라 그 편의 새벽빛 칸으로 날아간다. 마지막 알갱이가 닿으면 +N */
function lightMote(target, text, cls) {
  const to = +(/\bto-(\d)\b/.exec(cls) || [0, 0])[1], n = +(/\+(\d+)/.exec(text) || [0, 0])[1];
  if (LIGHT_HOLD.g !== G || !(LIGHT_HOLD.v[to] > 0)) return;   // 붙잡아 둔 몫이 없으면(배속 0 · 줄인 움직임) 그릴 것도 없다
  let done = false; const land = () => { if (!done && G) { done = true; lightRelease(to, n); } };
  const el = typeof target === "number" ? uidEl(target) : $("#" + target), chip = document.querySelector(`#pinfo${to} .ps-light`), layer = fxLayer();
  if (!el || !chip || !layer || RM()) { land(); return; }
  const sr = el.getBoundingClientRect(), cr = chip.getBoundingClientRect();
  const sx = sr.left + sr.width / 2, sy = sr.top + sr.height * 0.45, tx = cr.left + Math.min(cr.width / 2, 16), ty = cr.top + cr.height / 2;
  const k = Math.min(4, Math.max(1, n)), D = 720;
  for (let j = 0; j < k; j++) {
    const d = document.createElement("i"); d.className = "light-mote" + (j ? "" : " big");
    const ox = (Math.random() - 0.5) * sr.width * 0.5, oy = (Math.random() - 0.5) * sr.height * 0.3;
    d.style.left = (sx + ox) + "px"; d.style.top = (sy + oy) + "px"; layer.appendChild(d);
    const mx = (sx + ox + tx) / 2 + (Math.random() - 0.5) * 80, my = Math.min(sy + oy, ty) - 50 - Math.random() * 40;
    const a = d.animate([
      { transform: "translate(-50%,-50%) scale(.3)", opacity: 0 },
      { transform: "translate(-50%,-50%) scale(1.25)", opacity: 1, offset: 0.2 },
      { transform: `translate(calc(-50% + ${mx - sx - ox}px), calc(-50% + ${my - sy - oy}px)) scale(1)`, opacity: 1, offset: 0.55 },
      { transform: `translate(calc(-50% + ${tx - sx - ox}px), calc(-50% + ${ty - sy - oy}px)) scale(.45)`, opacity: 0.9 }
    ], { duration: D, delay: j * 90, easing: "cubic-bezier(.45,0,.7,.45)", fill: "both" });
    a.onfinish = () => { d.remove(); if (j === k - 1) land(); };
  }
  setTimeout(land, D + k * 90 + 400);   // 애니메이션이 끊겨도 숫자는 맞게
}
function lifeShown(p) { const s = LIFE_SHOW[p.idx]; return s && s.g === G && s.v > p.life ? s.v : p.life; }
function lifeTicks(pi, delays) {
  const s = LIFE_SHOW[pi], myG = G; if (!s || s.g !== G || s.on) return;
  s.on = true;
  const show = () => { const el = document.getElementById("pinfo" + pi); if (el && G === myG) el.outerHTML = infoHTML(G.players[pi]); };
  const done = () => { if (LIFE_SHOW[pi] === s) { delete LIFE_SHOW[pi]; show(); } };
  delays.forEach(d => setTimeout(() => {
    if (G !== myG || LIFE_SHOW[pi] !== s) return;
    const p = G.players[pi]; if (s.v <= p.life) return done();
    s.v--; show(); floatAt("life" + pi, "−1", "dmg");
    if (s.v <= p.life) done();
  }, d));
  setTimeout(done, (delays.length ? Math.max(...delays) : 0) + 600);   // 카드 수와 어긋나도 끝에는 실제 값으로
}
/* 생명 보석(v2.3까지): 깎은 루비 아이콘. v2.4부터 심장석(heartGemSVG)으로 바뀌어 지금은 쓰지 않는다 */
const RUBY_SVG = `<svg class="ruby" viewBox="0 0 24 24" aria-hidden="true"><path class="rb1" d="M12 1.5 17 9 12 12 7 9Z"/><path class="rb2" d="M12 1.5 7 9 3 12Z"/><path class="rb3" d="M12 1.5 17 9 21 12Z"/><path class="rb4" d="M3 12 7 9 12 12 12 22.5Z"/><path class="rb5" d="M21 12 17 9 12 12 12 22.5Z"/></svg>`;
/* 생명·장수: 위는 생명(루비 + 큰 숫자 + 눈금 막대), 아래는 덱·핸드·소각 */
function infoHTML(p) {
  const gr = p.group ? GROUPS[p.group] : null, top = p.idx !== G.viewer;
  if (p.life > 0 && p.life <= 10 && p.idx === G.viewer && FX.lifeLowG !== G) { FX.lifeLowG = G; sfx("life_low"); }   // 2026-11-15 한 판에 한 번
  const shown = lifeShown(p), life = Math.max(0, shown), pct = Math.min(100, life / RULES.lifeCap * 100);
  const stat = (k, ico, label, v, tip) => `<div class="ps ps-${k}" data-tip="${esc(tip)}">${uiIcon(ico)}<b class="${bumpCls(k + p.idx, v).trim()}">${v}</b><span>${label}</span></div>`;
  /* 2026-12-01 내 생명 판에서 "핸드 N"은 뺐다(사용자 — 핸드가 바로 옆에 보인다). 천족은 새벽빛만 남고, 그 밖의 깃발은 생명만(no-stats: 판을 낮게) */
  return `<div class="pinfo pv7 ${top ? "pv-top" : "pv-bot"}${!top && p.light == null ? " no-stats" : ""} fac-${p.faction}${G.fx.tgt === "life" + p.idx ? " hit" : ""}${life <= 10 ? " low" : ""}" id="pinfo${p.idx}" style="${gr ? `--gc:${gr.color}` : ""}">
      <div class="pl" data-tip="${esc(`생명 ${life} / ${RULES.lifeCap}\n심장석 속 핏빛이 남은 생명입니다. 0이어도 싸울 수 있고, 0에서 더 깎이면 패배합니다.\n카드를 뽑을 때마다 생명이 줄어듭니다 — 덱과 생명은 한 몸입니다.`)}">
        ${heartGemSVG(pct, p.idx)}
        <div class="pl-head"><span>LIFE</span></div>
        <div class="pl-val"><b class="pl-num${bumpCls("life" + p.idx, shown)}" id="life${p.idx}">${shown}</b><small>/${RULES.lifeCap}</small></div>
        <div class="pl-ticks">${Array.from({ length: 8 }, (_, i) => `<i class="${life > i * 5 ? (life >= (i + 1) * 5 ? "on" : "half") : ""}"></i>`).join("")}</div>
      </div>
      ${top || p.light != null ? `<div class="pstats">` : ""}${top ? stat("hand", "hand", "핸드", p.hand.length, `핸드 ${p.hand.length}장`) : ""}${p.light != null ? stat("light", "dawn", "새벽빛", lightShown(p), `새벽빛 ${lightShown(p)} / ${typeof A2_LIGHT_CAP !== "undefined" ? A2_LIGHT_CAP : 37}\n천족 깃발은 판 처음부터 모읍니다. 아군이 보호막 · 가호로 막은 피해, 전투가 시작될 때 [정화] 유닛 하나마다 1, [정화]로 씻은 것 하나마다 1, 깎인 생명의 절반만큼 모입니다.\n[새벽의 해방]이 모두 풀어(내 생명이 상대보다 적으면 그만큼 더) 공격이 높은 상대부터 체력을 깎고, 남은 빛은 생명으로 돌아옵니다.`) : ""}${top || p.light != null ? "</div>" : ""}
    </div>`;
}
/* v3.19.4 핸드 자리: 카드는 번호 자리에 붙박이로 앉는다(내 핸드 · 상대 핸드 모두).
   - 자리 수 S = 보충 장수(6)와 지금 장수 중 큰 쪽. 카드 폭과 자리 위치는 S로만 정해져, 카드를 내도 남은 카드가 가운데로 모이거나 커지지 않는다.
   - 카드를 내면 그 자리는 빈 채로 남는다. 새 카드는 마지막 카드 뒤 빈자리에 앉고, 자리가 모자랄 때만 뒤에서부터 왼쪽으로 당겨 빈자리를 메운다(보충 때).
   - 핸드 배열 순서 = 자리 순서 (맨 왼쪽 카드를 겨냥하는 마법과 화면이 어긋나지 않게). 판 상태는 건드리지 않는 화면 쪽 기억이다.
   - 카드 위 숫자 = 자리 번호(1부터), 숫자 키도 그 자리의 카드를 고른다. */
const HSLOT = { g: null, m: [] };
function handSlots(p) {
  if (HSLOT.g !== G) { HSLOT.g = G; HSLOT.m = []; }
  const prev = HSLOT.m[p.idx] || new Map();
  const n = p.hand.length, S = Math.max((G.rules && G.rules.handSize) || RULES.handSize, n);
  const s = []; let last = -1;
  p.hand.forEach((it, i) => { const o = prev.get(it.uid); last = o != null && o > last ? o : last + 1; s[i] = last; });
  for (let i = n - 1; i >= 0; i--) s[i] = Math.min(s[i], S - n + i);
  HSLOT.m[p.idx] = new Map(p.hand.map((it, i) => [it.uid, s[i]]));
  return { s, S };
}
function handHTML(p, hidden, ctrl) {
  const n = p.hand.length, { s: hs, S } = handSlots(p), mid = (S - 1) / 2, d = Math.max(S - 1, 1);
  if (hidden) {
    return `<div class="hand hand-opp" data-p="${p.idx}">${p.hand.map((it, i) => {
      const k = hs[i] - mid;
      return `<div class="opp-back" data-uid="${it.uid}" data-zone="hand" data-p="${p.idx}" data-rot="0" style="--k:${k}"><div class="card-back"><span>◈</span></div></div>`;
    }).join("")}</div>`;
  }
  const sel = G.sel;
  // v2.6: 올린 카드(.hov)와 고른 카드가 이웃을 미는 양(--pk)·펴기 보정(--sk)을 처음 그릴 때부터 넣는다 (applyHov 와 같은 계산)
  const selI = sel && sel.kind === "hand" && !FX.drag ? p.hand.findIndex(x => x.uid === sel.uid) : -1;
  const hovI = FX.hov != null && !FX.drag && !handLocked() ? p.hand.findIndex(x => x.uid === FX.hov) : -1;
  const act = hovI >= 0 ? hovI : selI, pw = hovI >= 0 ? 1 : 0.55;
  return `<div class="hand hand-me${hovI >= 0 ? " has-hov" : ""}" data-p="${p.idx}">${p.hand.map((it, i) => {
    const c = C(it), why = ctrl ? canPlay(p, c) : "x";
    const si = hs[i], k = si - mid, rot = +(k * 4.2).toFixed(2), y = +(k * k * 1.1).toFixed(2);
    const cls = ["hand-slot"];
    if (why) cls.push("unplayable");
    if (i === selI) { cls.push("selected"); if (FX.selSeen !== it.uid) cls.push("fresh-sel"); }   // fresh-sel: 막 고른 카드 — 금 테가 떠오른다 (css/hand.css handSelIn)
    if (i === hovI) cls.push("hov");
    if ((FX.drag && FX.drag.uid === it.uid) || FX.returning === it.uid) cls.push("drag-src");
    if (FX.drawing.has(it.uid)) cls.push("drawing");
    const modTag = (it.mod ? `<span class="hand-mod" title="이 카드에 걸린 변화 (이 판 내내)">${Object.keys(it.mod).filter(k => it.mod[k]).map(k => statIco(k) + sgnNum(it.mod[k])).join(" ")}</span>` : "")
      + (it.hc ? `<span class="hand-mod hand-curse" title="이 카드에 걸린 [저주] — 전장에 오르면 첫 전투가 시작될 때 발동">${Object.keys(it.hc).filter(k => it.hc[k] > 0 && A1_CURSE[k]).map(k => A1_CURSE[k].ko + " " + it.hc[k]).join(" · ")}</span>` : "");   // v3.95 핸드의 [저주] (engine A1_CURSE)
    return PATCH.cut("u" + it.uid, `<div class="${cls.join(" ")}" data-act="hand" data-uid="${it.uid}" data-zone="hand" data-p="${p.idx}" data-rot="${rot}" style="--i:${si};--n:${S};--k:${k};--d:${d};--r:${rot}deg;--y:${y}%;--sk:${straightK(rot)};--pk:${pushK(i, act, pw)};z-index:${si + 1}" title="${why && ctrl ? esc(why) : "누르면 크게 보기 · 끌어서 내기"}"><div class="hand-card">${cardHTML(c, { size: "md", slim: true, live: handLive(it) })}${modTag}</div></div>`);
  }).join("") || '<div class="hand-empty">핸드 없음</div>'}</div>`;
}
/* ---------- v2.6 묵직한 핸드 (css/hand.css) ----------
   올린 상태는 브라우저 :hover 가 아니라 JS 가 붙이는 .hov 다. 화면을 다시 그릴 때(handHTML)도 같은 자세로 그려서,
   누를 때마다 :hover 가 한 프레임 늦게 붙어 생기던 들썩임이 없다.
   --sk: 기울어진 카드(rot)를 0°로 펼 때 카드 가운데가 제자리에 있도록 옆으로 되돌리는 양 (카드 폭의 배수. 회전축이 아래 가운데, 높이 = 폭 × 1.4)
   --pk: 올린(또는 고른) 카드의 이웃이 바깥으로 밀려나는 양 (카드 폭의 배수). 바로 옆 1 · 둘째 .45 · 셋째 .2 · 그 밖 .1, × 0.11. 고른 카드만 있으면 × .55 */
const HAND_PUSH = [0, 1, 0.45, 0.2, 0.1], HAND_PUSH_W = 0.11;
const straightK = rot => (Math.sin(rot * Math.PI / 180) * 0.7).toFixed(4);
function pushK(i, act, w) {
  if (act < 0 || i === act) return "0";
  const d = Math.abs(i - act);
  return (Math.sign(i - act) * HAND_PUSH[Math.min(d, 4)] * HAND_PUSH_W * w).toFixed(4);
}
/* 올린 카드를 바꾼다 (uid 또는 null). 화면을 다시 그리지 않고 클래스와 --pk 만 고친다 */
function setHov(uid) {
  if (uid === FX.hov) return;
  FX.hov = uid;
  if (uid != null && !FX.drag) sfx("handHover", 0.9);   // v3.7.2 카드 위로 오르면 스윽 — 핸드를 훑으면 장마다 난다
  applyHov();
}
function applyHov() {
  const hand = boardEl && boardEl.querySelector(".hand-me"); if (!hand) return;
  const slots = Array.from(hand.querySelectorAll(".hand-slot"));
  let hovI = -1, selI = -1;
  slots.forEach((el, i) => { if (FX.hov != null && +el.dataset.uid === FX.hov) hovI = i; if (el.classList.contains("selected")) selI = i; });
  if (FX.drag) hovI = -1;
  const act = hovI >= 0 ? hovI : selI, pw = hovI >= 0 ? 1 : 0.55;
  slots.forEach((el, i) => { el.classList.toggle("hov", i === hovI); el.style.setProperty("--pk", pushK(i, act, pw)); });
  hand.classList.toggle("has-hov", hovI >= 0);
}
/* 마지막 마우스 자리 아래의 핸드 카드를 올린다. 화면을 다시 그린 뒤·드로우 잠금이 풀린 뒤에 부른다.
   (v3.19.4부터 카드가 나가도 자리는 그대로지만, 보충 · 순서 바꾸기로 마우스 아래 카드가 바뀔 수 있다) */
function syncHov() {
  if (!boardEl) return;
  if (FX.drag || FX.mx < 0 || handLocked()) { setHov(null); return; }
  const el = document.elementFromPoint(FX.mx, FX.my);
  const hs = el && el.closest(".hand-me .hand-slot");
  setHov(hs ? +hs.dataset.uid : null);
}
function phaseText() {
  const A = G.players[G.attacker], D = opp(A);
  /* AI 대전: 상대가 준비하는 단계는 "상대 차례"로 (내 단계만 공격·방어 준비로 보인다) */
  const pi = prepIdx();
  if (G.mode === "ai" && pi >= 0 && pi !== G.viewer) return { t: "상대 차례", who: `${G.players[pi].name} 준비 중`, icon: "◇", foe: true };
  if (G.online && G.phase === "atkPrep" && G.attacker !== G.viewer) return { t: "상대 공격", who: `${A.name} 준비 중`, icon: "⚔", foe: true };   // 2026-11-30 온라인: 상대가 공격하는 턴임을 가운데 띠에도(사용자)
  /* 2026-12-01 내 준비 단계(mine)는 phaseNowHTML이 "내 공격 준비 · 할 일"로 크게 쓴다(사용자: 가운데 띠 빈자리에 지금 할 일 — 같은 날 앞서 "라운드만 크게"로 뺐던 글을 할 일과 함께 되살림) */
  if (G.phase === "atkPrep") return { t: "공격 준비", who: A.name, icon: "⚔", mine: true };
  if (G.phase === "defPrep") return { t: "방어 준비", who: D.name, icon: "⛨", mine: true };
  if (G.phase === "combat") return { t: "전투", who: `${A.name} → ${D.name}`, icon: "✦" };
  return { t: "경기 종료", who: G.winner != null ? G.players[G.winner].name + " 승리" : "", icon: "◆" };
}
/* 2026-12-01 놀이 상자 접기(사용자): 내 덱 왼쪽의 작은 게임 상자 둘(파친코 · 결정, js/minigames.js Arcade)은 기본으로 접고 "놀이 상자" 단추 하나만.
   펴고 접은 것은 Prefs arcOpen에 남는다. 단추는 arc-host(PATCH.OPAQUE — render가 속을 건드리지 않음) 안에 한 번만 넣는다. 돌릴 수 있으면 단추에 점(css/arcade.css) */
function arcToggleMount(board) {
  const host = board.querySelector(".frow-bot .arc-host"); if (!host || host.querySelector(":scope > .arc-tog")) return;
  host.insertAdjacentHTML("afterbegin", `<button type="button" class="arc-tog" data-act="arc-toggle" data-tip="놀이 상자 (문양 맞추기 · 결정 키우기)\n누르면 펴고 접습니다"><span class="at-open">놀이 상자</span><span class="at-close" aria-label="접기">✕</span></button>`);
}
/* 2026-12-01 가운데 띠 "지금 할 일"(사용자): 내 준비 단계에 ROUND 옆 빈자리에 방향 화살표 · 단계 · 할 일 한 줄. 예전 작은 ▲ 상자(ph-dir)를 대신한다.
   할 일 글(pn-tip)은 좁은 PC(1600px 아래)에서 뺀다(css/midbar.css) */
function phaseNowHTML(atkDown) {
  const atk = G.phase === "atkPrep", hot = G.mode === "hotseat";
  const who = hot ? G.players[prepIdx()].name + " · " : "내 ";
  const tip = atk ? "유닛 · 공격 마법을 칸에 놓고 준비 완료" : "막을 유닛 · 방어 마법을 놓고 준비 완료";
  return `<span class="ph-now ${atk ? "pn-atk" : "pn-def"}"><i class="pn-dir" data-tip="공격 방향: ${atkDown ? "상대 → 나" : "나 → 상대"}">${atkDown ? "▼" : "▲"}</i><b class="pn-t">${esc(who)}${atk ? "공격 준비" : "방어 준비"}</b><span class="pn-tip">${tip}</span></span>`;
}
const isPhone = () => document.documentElement.classList.contains("mobile");   // 폰 · 앱(js/mobile.js) — 손가락 말투 · 한 줄 패널
/* 가운데 띠 안내 글. 2026-12-01 준비 단계의 안내 글(상대 배치를 보고 막기 · 끌어서 올리기 …)은 뺐다(사용자) — 유지비 경고 · 전투 중 줄 · 경기 끝 까닭만 */
function actionBarHTML(me) {
  if (G.phase === "combat") { const l = G.log[G.log.length - 1]; return `<div class="hint live">${l ? esc(l.text) : "전투가 진행 중입니다…"}</div>`; }
  if (G.phase === "over") return G.reason ? `<div class="hint">${esc(G.reason)}</div>` : "";
  if (G.control !== me.idx || G.handoff) return "";
  return ether(me) < 0 ? `<div class="hint"><b class="bad">유지비가 모자랍니다: 결정화하거나 유닛을 소각하세요.</b></div>` : "";
}
function onField(uid) { return G.players.some(p => p.field.some(x => x && x.uid === uid)); }
/* ---------- 판 위 버튼 문양 (viewBox 0 0 24 24) ---------- */
const UI_ICON = {
  dawn: '<path d="M3 17.5h18" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/><path d="M6.5 17.5a5.5 5.5 0 0111 0z"/><path d="M12 4.5v3M5.2 7.6l2 2M18.8 7.6l-2 2M2.8 13h2.4M18.8 13h2.4" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/><path d="M8 20.5h8" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" opacity=".6"/>',   // v3.86 천족 [새벽빛]
  settings: '<circle cx="12" cy="12" r="7.6" fill="none" stroke="currentColor" stroke-width="3.6" stroke-dasharray="2.98 2.99"/><circle cx="12" cy="12" r="5.6" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="12" cy="12" r="1.8"/>',
  log: '<path d="M5.5 4.5H18v13.2a2.3 2.3 0 01-2.3 2.3H6.8a2.3 2.3 0 01-2.3-2.3V16H14" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/><path d="M18 4.5a2 2 0 012 2V8h-2" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/><path d="M8.5 8.5h6M8.5 11.5h6" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/>',
  rules: '<path d="M12 6.2C9.5 4.6 6.6 4.2 3.8 4.6v13.2c2.8-.4 5.7 0 8.2 1.6 2.5-1.6 5.4-2 8.2-1.6V4.6c-2.8-.4-5.7 0-8.2 1.6z" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/><path d="M12 6.4v12.8" stroke="currentColor" stroke-width="1.6"/>',
  flag: '<path d="M6 21V3.5" stroke="currentColor" stroke-width="2" stroke-linecap="round"/><path d="M6.6 4.6c3-1.8 5.4 1.7 8.4 0 2.2-1.2 4-.7 4-.7v8.4s-1.8-.5-4 .7c-3 1.7-5.4-1.8-8.4 0z"/>',
  emote: '<path d="M12 3.6c5 0 9 3.3 9 7.5s-4 7.5-9 7.5c-.9 0-1.8-.1-2.6-.3L5 20.6l.9-3.9C4.1 15.3 3 13.3 3 11.1c0-4.2 4-7.5 9-7.5z" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/><circle cx="9" cy="9.8" r="1.2"/><circle cx="15" cy="9.8" r="1.2"/><path d="M8.6 13c.9 1.2 2 1.8 3.4 1.8s2.5-.6 3.4-1.8" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/>',
  exit: '<path d="M10 4H5.5v16H10" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/><path d="M9.5 12h10M15.5 8l4 4-4 4" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>',
  hourglass: '<path d="M6 3h12M6 21h12M7.5 3c0 5 9 5 9 9s-9 4-9 9M16.5 3c0 5-9 5-9 9s9 4 9 9" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/><path d="M9.5 18.5h5l-2.5-2.2z"/>',
  shuffle: '<path d="M3 7h3.2c4.3 0 6.3 10 10.6 10H20M3 17h3.2c1.7 0 2.9-1.5 3.9-3.4M13.9 10.4C15 8.4 16.1 7 17.8 7H20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"/><path d="M17.6 4.2 20.6 7l-3 2.8M17.6 14.2l3 2.8-3 2.8" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>',
  crystal: '<path d="M12 2.5 18.5 9 12 21.5 5.5 9z"/><path d="M5.5 9h13M12 2.5 9 9l3 12.5L15 9z" fill="none" stroke="#000" stroke-opacity=".38" stroke-width="1.2" stroke-linejoin="round"/>',
  burn: '<path d="M12 2c.8 3.6 6 5.8 6 11.6a6 6 0 01-12 0c0-2.8 1.4-4.4 2.9-5.4-.1 2 .9 3.4 2.4 3.6C10.4 8.5 11.3 5 12 2z"/><path d="M12 21c-1.8 0-3-1.2-3-3 0-1.6 1.2-2.6 2-3.4.1 1.2.7 2 1.6 2.1-.3-1.3.1-2.6.6-3.4 1 1.3 1.8 2.6 1.8 4.7 0 1.8-1.2 3-3 3z" fill="#000" fill-opacity=".3"/>',
  close: '<path d="M6 6l12 12M18 6 6 18" stroke="currentColor" stroke-width="2.6" stroke-linecap="round"/>',
  deck: '<rect x="8" y="2.8" width="11.5" height="15.5" rx="2" fill="none" stroke="currentColor" stroke-width="1.8"/><path d="M5.2 6.2v12.4a2.6 2.6 0 002.6 2.6h8.4" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/><path d="M13.75 7.2l2.2 3.3-2.2 3.3-2.2-3.3z"/>',
  hand: '<rect x="7.5" y="4" width="9" height="14" rx="1.6" transform="rotate(-22 12 21)" opacity=".42"/><rect x="7.5" y="4" width="9" height="14" rx="1.6" transform="rotate(22 12 21)" opacity=".42"/><rect x="7.5" y="3.2" width="9" height="14.8" rx="1.6" stroke="#0b0b12" stroke-width="1.1"/>',
  place: '<path d="M12 3v10.5M7.5 9 12 13.5 16.5 9" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/><path d="M4 15.5V20h16v-4.5" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/>'
};
const uiIcon = (k, cls) => `<svg class="ui-ico${cls ? " " + cls : ""}" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">${UI_ICON[k]}</svg>`;

/* 고른 카드 패널: 위에 카드, 아래에 따로 떨어진 동작 상자(상태 한 줄 · 버튼 · 키워드 뜻) */
/* 낼 수 없는 이유를 [제목, 자세히] 두 조각으로 */
function shortWhy(why, brief) {   // brief: 고른 카드 패널(폰 .f-strip · PC .f-tight) — 꼬리말을 뺀다(결정화 단추가 바로 옆에 있고, 구슬 명판도 "여기를 눌러 결정화"로 바뀐다)
  let m;
  if ((m = why.match(/필요 (\d+), 남은 에테르 (\d+)/))) return ["에테르 부족", `필요 ${m[1]} · 남음 ${m[2]}` + (!brief && /결정화하면/.test(why) ? " · 다른 카드를 결정화하면 +1" : "")];
  if (why.startsWith("지금은")) return ["지금은 낼 수 없음", ""];
  if (why.startsWith("공격 마법")) return ["공격 턴 전용", "내 공격 턴에만 사용"];
  if (why.startsWith("방어 마법")) return ["방어 턴 전용", "내 방어 턴에만 사용"];
  if (why.startsWith("장착할 수 있는")) return ["장착할 유닛 없음", ""];
  if (why.startsWith("빈 전장")) return ["빈 칸 없음", ""];
  if (why.startsWith("대가로")) return ["생명 부족", ""];
  return [why, ""];
}
function focusKws(c) {
  if (c.type === "item") return cardKwList(c).map(([k, v]) => [k.replace(/[\[\]]/g, ""), v]);   // v3.57.0 손의 아이템 = 그 카드의 숫자를 넣은 짧은 뜻 (예전 v2.2: N)
  if (c.type !== "unit" && c.cost && c.cost.ether) return [[`장전 ${c.cost.ether}`, `다음 턴 에테르 −${c.cost.ether}.`]];
  return [];
}
function focusInst(inst) {
  if (!inst || !inst.t) return [];
  const out = [];
  if (inst.item) {
    const ic = CARDS[inst.item.id];
    out.push(["장착", ic.name]);
    // v1.6.2: 장착한 아이템의 능력과 뜻을 유닛 설명 아래에 그대로 보여 준다
    for (const [k, v] of itemKwList(ic.item)) out.push([k.replace(/[\[\]]/g, ""), v]);
  }
  const cs = inst.t.coins || [];
  if (cs.length && cs[0].heads != null) out.push(["최근 코인", coinGroups(cs).map(o => `${o.parts.map(k => STAT_KO[k.st][0] + sgnNum(k.v)).join("")} ${o.heads ? "앞" : "뒤"}`).join(" · ")]);
  return out;
}
/* 고른 카드 패널 (v0.7)
   머리줄: 어디서 고른 카드인지 + 닫기(×, Esc) · 카드 · 상태 한 줄 · 주 버튼(전장에 올리기) · 보조 버튼 두 칸(결정화 · 소각) · 키워드 뜻 */
const fSub = (act, label, key, cls, off, ico, tip) => `<button type="button" class="f-sub ${cls}" data-act="${act}"${off ? " disabled" : ""}${tip ? ` data-tip="${esc(tip + (isPhone() ? "" : `\n단축키 ${key}`))}"` : ""}>${uiIcon(ico)}<span>${label}</span><kbd>${key}</kbd></button>`;
function focusHTML(me, ctrl) {
  let c = null, inst = null, main = "", btns = [], state = null, bad = false, key = null, head = "";
  if (ctrl && G.sel && G.sel.kind === "hand") {
    const it = me.hand.find(x => x.uid === G.sel.uid);
    if (it) {
      c = C(it); key = "h" + it.uid; head = `핸드 · ${me.hand.indexOf(it) + 1}번째`;
      const why = canPlay(me, c);
      const maxed = me.crystals.length >= RULES.maxCrystals, done = crysLeft(me) <= 0;
      if (c.type !== "item") main = `<button type="button" class="f-cta" data-act="do-place"${why ? " disabled" : ""}>${uiIcon("place")}<span>${isPhone() ? "" : '<i class="f-cta-pre">전장에 </i>'}올리기</span><em class="f-cost" title="에테르 ${costOf(c)}"><i></i>${costOf(c)}</em></button>`;
      btns = [
        fSub("do-crystal", "결정화", "C", "f-cry", maxed || done, "crystal", maxed ? "결정이 최대입니다." : done ? `결정화할 수 있는 장수를 다 썼습니다.\n한 턴에 ${RULES.crystalsPerTurn}장씩 쌓입니다.` : `이 카드를 결정으로 바칩니다.\n바로 에테르 +1(매 턴) · 카드는 소각장으로\n(지금 ${crysLeft(me)}장 더 할 수 있음)`),
        fSub("do-burn", "소각", "X", "f-burn", false, "burn", "이 카드를 소각장에 버립니다.")
      ];
      bad = !!why;
      state = why ? shortWhy(why, true) : c.type === "item" ? ["장착 가능", "내 유닛 위로 끌어 놓기"] : c.type === "unit" ? ["낼 수 있음", "빈 칸으로 끌어 놓기"] : ["낼 수 있음", "앞 칸 유닛이 끝나면 발동"];
    }
  } else if (ctrl && G.sel && G.sel.kind === "field") {
    inst = me.field[G.sel.slot];
    if (inst) {
      c = C(inst); key = "f" + inst.uid; head = `내 전장 · ${G.sel.slot + 1}번 칸`;
      btns = [fSub("do-burnfield", "소각", "X", "f-burn", false, "burn", "이 카드를 소각장에 버립니다.")];
      state = ["자리 바꾸기", "다른 칸으로 끌어 놓기"];
    }
  } else if (G.inspect) {
    inst = G.reg[G.inspect];
    const owner = inst && G.players.find(p => p.field.includes(inst));
    if (inst && owner && !spellHidden(inst, owner)) {
      c = C(inst); key = "i" + inst.uid;
      head = `${owner.idx === G.viewer ? "내 전장" : "상대 전장"} · ${owner.field.indexOf(inst) + 1}번 칸`;
    }
  }
  if (!c) { FX.focusKey = null; return focusIdleHTML(ctrl); }
  const enter = FX.focusKey !== key; FX.focusKey = key;
  const info = focusInst(inst).concat(focusKws(c));
  const box = state || main || btns.length || info.length;
  return `<aside class="focus v7${enter ? " enter" : ""}${state ? " f-st" : ""}" data-focus>
    <div class="f-head"><span>${esc(head)}</span><button type="button" class="f-x" data-act="do-cancel" aria-label="닫기" data-tip="닫기 · Esc">${uiIcon("close")}<kbd>Esc</kbd></button></div>
    <div class="f-name"><span class="f-lv">${c.lv}</span><b>${esc(c.name)}</b></div>
    ${cardHTML(c, { size: "lg", cls: "f-card" })}
    ${box ? `<div class="f-box">
      ${state ? `<p class="f-state${bad ? " bad" : " ok"}"><i></i><b>${esc(state[0])}</b>${state[1] ? `<span>${esc(state[1])}</span>` : ""}</p>` : ""}
      ${main}
      ${btns.length ? `<div class="f-subs" style="--n:${btns.length}">${btns.join("")}</div>` : ""}
      ${info.length ? `<dl class="f-info">${info.map(([k, v]) => `${k ? `<dt>${esc(k)}</dt>` : ""}<dd${k ? "" : ' class="wide"'}>${esc(v)}</dd>`).join("")}</dl>` : ""}
    </div>` : ""}</aside>`;
}
/* 아무 카드도 고르지 않았을 때 왼쪽 열: (접힌) 단축키. v3.64.1 "최근 기록"은 뺐다(2026-12-01 전투 기록 창도 뺌 — 그 자리는 공지) */
function focusIdleHTML(ctrl) {
  const keys = [["1–9", "핸드 고르기"], ["Q–T", "칸에 놓기 · 장착"], ["C", "결정화"], ["X", "소각"], ["S", "셔플"], ["Enter", "준비 완료"], ["A", "코인 자동 봉인 켜고 끄기"], ["Esc", "선택 풀기"]];
  return `<aside class="focus-idle${ctrl ? " live" : ""}" aria-hidden="true">
    <details class="fi-keys-wrap"><summary>단축키</summary><dl class="fi-keys">${keys.map(([k, v]) => `<dt><kbd>${k}</kbd></dt><dd>${v}</dd>`).join("")}</dl></details></aside>`;
}
/* 고른 카드 패널은 왼쪽 열, 상대 소각장(위)과 내 소각장(아래) 사이에 맞춘다 (v1.4.1).
   카드 그림은 넣지 않는다: 누른 카드는 상대 전장 오른쪽에 원본이 크게 뜬다(v3.9.8 syncZoom) */
function placeFocus() {
  const fo = boardEl && boardEl.querySelector(".focus.v7, .focus-idle");
  if (!fo) return;
  if (!matchMedia("(min-width: 761px)").matches) { fo.removeAttribute("style"); return; }
  const b = boardEl.getBoundingClientRect();
  /* 2026-11-25 폰(html.mobile): 왼쪽 열의 두 깃발 사이는 82px뿐이라 낼 수 없는 이유와 [전장에 올리기 · 결정화 · 소각] 단추가 가려졌다(내용 260px).
     폰에서는 고른 카드 패널을 가운데 띠의 빈 가운데에 한 줄로 놓는다(.f-strip, css/mobile.css): 상태 · 단추 · 닫기.
     단계 글(ROUND · 공격 준비) 오른쪽에서 시작하고, 자리가 모자라면(16:9 폰) 왼쪽으로 넘어가 단계 글을 덮는다 */
  if (isPhone() && !fo.classList.contains("v7")) return;   // 폰은 단축키 판(.focus-idle)을 그리지 않는다 — 자리를 재지 않는다
  const mid = isPhone() ? boardEl.querySelector(".midbar") : null, tb = mid && mid.querySelector(".toolbar");
  if (mid && tb) {
    const m = mid.getBoundingClientRect(), ph = mid.querySelector(".phase"), right = tb.getBoundingClientRect().left - 8, min = m.left + 6;
    fo.classList.add("f-strip");
    fo.style.cssText = `top:${m.top - b.top + 2}px;height:${m.height - 4}px;max-height:none;width:max-content;max-width:${right - min}px;left:0`;
    const w = fo.offsetWidth;
    fo.style.left = (Math.max(min, Math.min(ph ? ph.getBoundingClientRect().right + 10 : min, right - w)) - b.left) + "px";
    return;
  }
  // v3.9.3: 왼쪽 열이 위에서부터 상대 소각장 · 상대 깃발/에테르 · (이 패널) · 내 깃발/에테르 · 내 소각장. 두 깃발 칸 사이에 맞춘다
  const ft = boardEl.querySelector(".frow-top .f-flag"), fb = boardEl.querySelector(".frow-bot .f-flag");
  if (ft && fb) {
    // 깃발 칸 안의 빈 자리까지 쓴다: 위 = 상대 깃발 · 에테르의 아래 끝, 아래 = 내 깃발 · 에테르의 위 끝
    const mw = boardEl.querySelector(".mb-well"), t = ft.getBoundingClientRect();
    const kids = el => Array.from(el.querySelectorAll(".nameplate, .eth-ring")).map(k => k.getBoundingClientRect());
    const kt = kids(ft), kb = kids(fb);
    const y0 = (kt.length ? Math.max(...kt.map(r => r.bottom)) : t.bottom) + 8, y1 = (kb.length ? Math.min(...kb.map(r => r.top)) : fb.getBoundingClientRect().top) - 8;   // 2026-11-25 위아래 틈 14 → 8px (1280×720에서 단추 줄이 13px 잘렸다)
    fo.style.left = (t.left - b.left) + "px"; fo.style.top = (y0 - b.top) + "px";
    fo.style.width = Math.max(mw ? mw.getBoundingClientRect().width : t.width, 220) + "px";
    fo.style.height = ""; fo.style.maxHeight = Math.max(80, y1 - y0) + "px";
    focusTight(fo);
    return;
  }
  const top = boardEl.querySelector(".frow-top .f-well"), bot = boardEl.querySelector(".frow-bot .f-well");
  if (!top || !bot) return;
  const w = top.getBoundingClientRect();
  const bt = top.querySelector(".burn"), bb = bot.querySelector(".burn");
  const y0 = (bt ? bt.getBoundingClientRect().bottom + bt.getBoundingClientRect().width * .1 : top.parentElement.getBoundingClientRect().top) + 10; // v2.4: 성화대 받침이 칸 아래로 조금 나온다
  const y1 = (bb ? bb.getBoundingClientRect().top - 4 : bot.parentElement.getBoundingClientRect().bottom) - 10;
  const W = Math.max(w.width, 220);
  fo.style.left = (w.left - b.left) + "px"; fo.style.top = (y0 - b.top) + "px";
  fo.style.width = W + "px";
  fo.style.height = ""; fo.style.maxHeight = Math.max(80, y1 - y0) + "px";
  focusTight(fo);
}
/* 2026-11-25 PC: 고른 카드 패널의 내용이 두 깃발 사이 높이를 넘으면(거의 모든 PC 화면 — 내용 260px, 자리 132~175px) 촘촘한 배치(.f-tight, css/battle-v19.css)로:
   이름 줄을 빼고 상태 + 단추 한 줄. 예전에는 [전장에 올리기 · 결정화 · 소각]이 잘려 패널 안을 스크롤해야 보였다 */
const FOCUS_FULL_H = 270;   // 넓은 배치에서 핸드 카드 패널의 높이(이름 · 상태 두 줄 · 주 단추 · 보조 단추) — 자리가 이보다 낮은 화면은 어떤 카드를 고르든 촘촘한 배치(카드마다 모양이 바뀌지 않게)
function focusTight(fo) {
  if (!fo.classList.contains("v7")) return;
  fo.classList.remove("f-tight");
  if ((parseFloat(fo.style.maxHeight) || 0) < FOCUS_FULL_H || fo.scrollHeight > fo.clientHeight + 1) fo.classList.add("f-tight");
}
/* 2026-11-25 PC: 두 줄 결정화 명판(.cry-teach)은 구슬 칸보다 넓어 내 1번 칸 카드의 왼쪽 아래를 덮었다(1366 · 1440 폭에서 11~15px).
   덮는 만큼만 왼쪽으로 민다(css/crys-hint.css --cry-dx, 꼭지는 그대로 구슬 가운데). 폰은 명판이 구슬 오른쪽 아래 깃발 밑이라 해당 없음(css/mobile.css) */
function placeCry() {
  if (!boardEl || isPhone() || !wideBoard()) return;
  const pl = boardEl.querySelector(".frow-bot .ether.altar .cry-state.cry-teach"), s0 = pl && boardEl.querySelector('.frow-bot .slot[data-s="0"]');
  if (!s0) return;
  pl.style.removeProperty("--cry-dx");
  const over = pl.getBoundingClientRect().right + 4 - s0.getBoundingClientRect().left;
  if (over > 0) pl.style.setProperty("--cry-dx", -Math.ceil(over) + "px");
}
addEventListener("resize", () => {
  if (!(G && boardEl && document.body.contains(boardEl))) return;
  if (FX.swap != null && FX.swap !== wideBoard()) { render(); return; }   // v3.9.3: 760px 경계를 넘으면 왼쪽 열 배치가 바뀐다
  syncBoxVars();
  placeFocus(); placeLog(); placeCry();
  const z = $("#zoom"); if (z && !z.hidden) placeZoom(z);   // v3.9.8
});
/* 2026-11-28 대전 부드럽게: 핸드 줄 폭 · 에테르 제단 폭/높이 · 소각장 폭을 재서 #board의 변수로 준다.
   예전에는 이 셋이 CSS 크기 기준 상자(container-type)였고 그 안의 크기를 cqw · cqh로 썼다 — 크기 기준 상자는 속이 조금만 바뀌어도
   브라우저가 배치 도중에 그 안의 스타일을 다시 계산해서, 핸드에 카드 한 장이 들고 날 때마다 · 전장을 다시 그릴 때마다 수십 ms씩 멈칫했다
   (4턴에 다시 그리기 합 2.4초 → 1.2초). 값은 창 크기 · 배치가 바뀔 때만 달라지므로 다시 그릴 때마다 재되 달라졌을 때만 쓴다.
   CSS 쪽: --hand-w(css/hand-row.css) · --alt-bw/bh/tw/th(css/style.css .ether.altar → --aw · --ah → .eth-ring --rw) · --burn-bw/tw(css/relics.css).
   이 상자들의 크기는 속과 상관없이 정해진다(contain: size · inline-size) — 그래서 한 번 재면 맞는다. 카드(.card.fm)는 그대로 크기 기준 상자다 */
function syncBoxVars() {
  if (!boardEl) return;
  const box = el => {   // 안쪽 상자(content box) 크기 — cqw · cqh가 재던 것과 같게, 소수점까지
    const cs = getComputedStyle(el), w = parseFloat(cs.width), h = parseFloat(cs.height);
    if (!(w > 0) && !(h > 0)) return null;
    if (cs.boxSizing !== "border-box") return [w, h];
    const f = k => parseFloat(cs[k]) || 0;
    return [w - f("paddingLeft") - f("paddingRight") - f("borderLeftWidth") - f("borderRightWidth"), h - f("paddingTop") - f("paddingBottom") - f("borderTopWidth") - f("borderBottomWidth")];
  };
  const v = {}, top = el => el.closest(".prow-top, .frow-top") ? "t" : "b";
  const hand = boardEl.querySelector(".prow-bot .hand-me"), hb = hand && box(hand);
  if (hb) v["--hand-w"] = hb[0];
  for (const a of boardEl.querySelectorAll(".ether.altar")) { const b = box(a); if (b) { v["--alt-" + top(a) + "w"] = b[0]; v["--alt-" + top(a) + "h"] = b[1]; } }
  for (const z of boardEl.querySelectorAll(".zone.burn")) { const b = box(z); if (b) v["--burn-" + top(z) + "w"] = b[0]; }
  for (const k in v) { const px = (Math.round(v[k] * 100) / 100) + "px"; if (v[k] > 0 && boardEl.style.getPropertyValue(k) !== px) boardEl.style.setProperty(k, px); }
}
/* v3.9.3: 넓은 화면이면 깃발 · 에테르를 전장 줄로, 소각장을 핸드 줄로 */
function wideBoard() { return !window.matchMedia || matchMedia("(min-width: 761px)").matches; }

/* 2026-12-01 대전 공지(관리자 공지, js/lobbychat.js Notice) — 예전 전투 기록 자리(사용자). 전투 기록 서랍(v3.62.1)은 뺐다 — 판의 기록은 G.log · 개발용 로그(BLog, 결과 창 단추)에 그대로 남는다.
   PC(넓은 화면 · 폰 아님)에서는 상대 핸드 오른쪽 ~ 상대 덱(과 생명) 왼쪽 틈에 붙인다(.docked, css/notice.css). 틈이 좁거나 폰 · 앱이면 상대 줄 위 가운데에 얇게 */
const LOGDOCK = { g: null, hr: null };
function placeLog() {
  const d = boardEl && boardEl.querySelector("#bnotice"); if (!d) return;
  const off = () => { if (d.classList.contains("docked")) { d.classList.remove("docked"); d.removeAttribute("style"); } };
  if (isPhone()) return off();   // 2026-11-25 폰은 자리를 재지 않는다(재면 방금 그린 화면의 배치를 그 자리에서 계산하게 된다)
  const hand = boardEl.querySelector(".prow-top .hand-opp"), deck = boardEl.querySelector(".frow-top .zone.deck"),
    info = boardEl.querySelector(".prow-top .pinfo"), mid = boardEl.querySelector(".midbar"), pb = d.offsetParent;
  if (document.documentElement.classList.contains("mobile") || !wideBoard() || !hand || !deck || !mid || !pb) return off();
  const hrc = hand.getBoundingClientRect(), wk = Math.round(hrc.left) + ":" + Math.round(hrc.width);
  if (LOGDOCK.g !== G || LOGDOCK.wk !== wk) { LOGDOCK.g = G; LOGDOCK.wk = wk; LOGDOCK.hr = LOGDOCK.hl = null; }   // 판이 바뀌거나 창 크기가 바뀌면 다시 잰다
  const hc = [...hand.children].map(e => e.getBoundingClientRect()).filter(r => r.width > 0 && r.left >= hrc.left - 1 && r.right <= hrc.right + 1);   // 2026-12-01 덱에서 날아오는 중인 카드(핸드 칸 밖)는 세지 않는다
  // 상대 핸드 양 끝: 이 판에서 본 가장 먼 끝을 쓴다(카드를 낼 때마다 공지 상자가 들썩이지 않게). 아직 못 봤으면 핸드 칸의 10% · 80% 자리
  if (hc.length) { LOGDOCK.hr = Math.max(LOGDOCK.hr || 0, ...hc.map(r => r.right)); LOGDOCK.hl = Math.min(LOGDOCK.hl == null ? Infinity : LOGDOCK.hl, ...hc.map(r => r.left)); }
  const hr = LOGDOCK.hr != null ? LOGDOCK.hr : hrc.left + hrc.width * .8, hl = LOGDOCK.hl != null ? LOGDOCK.hl : hrc.left + hrc.width * .1;
  const o = pb.getBoundingClientRect();
  const right = Math.min(deck.getBoundingClientRect().left, info ? info.getBoundingClientRect().left : Infinity) - 12;
  const top = hrc.top + 2, bottom = mid.getBoundingClientRect().top - 8;
  /* 핸드 오른쪽 틈(~ 상대 덱 · 생명)과 왼쪽 틈(핸드 칸 왼쪽 끝 ~ 첫 카드) 가운데 넓은 쪽. 둘 다 좁으면 상대 줄 위 가운데 */
  const gaps = [[hr + 14, right], [hrc.left + 4, hl - 14]].sort((x, y) => (y[1] - y[0]) - (x[1] - x[0]));
  const [left, rgt] = gaps[0];
  if (rgt - left < 200 || bottom - top < 60) return off();
  const was = d.classList.contains("docked") && d.style.width;
  d.classList.add("docked");
  d.style.left = (left - o.left) + "px"; d.style.top = (top - o.top) + "px"; d.style.width = Math.min(rgt - left, 460) + "px";
  d.style.setProperty("--ld-h", (bottom - top) + "px");
  if (was !== d.style.width && typeof Notice !== "undefined") { const el = d.querySelector(".ntc"); if (el) Notice.fitVp(el); }   // 폭이 바뀌면 줄 수가 바뀐다
}
/* ---------- 바뀐 곳만 갈아 끼우기 (2026-11-27, 사용자 — 카드를 옮길 때 · 마법을 쓸 때 버벅임) ----------
   예전 render()는 전장 HTML을 통째로 갈아 끼웠다(boardEl.innerHTML). 카드 한 장을 옮겨도 요소 1,500여 개(그중 파친코 판이 690개)를
   새로 만들고, 브라우저가 스타일 · 배치 · 그리기를 처음부터 다시 했다 — 보통 PC에서 한 번에 0.1~0.25초씩 멈칫.
   이제 HTML은 예전 그대로 만들되 화면 밖(template)에서 읽고, 지난번과 견줘 바뀐 조각만 갈아 끼운다.
     뼈대(SKEL)  줄 · 칸 · 핸드처럼 조각을 담는 틀 — 그대로 두고 속성만 맞춘 뒤 자식을 차례로 견준다
     조각        뼈대의 자식(카드 · 명판 · 에테르 · 소각장 · 덱 · 단추 묶음 …) — 속 HTML이 지난번과 같고 그 뒤 아무도 손대지 않았으면 그대로 둔다(속성만 맞춤).
                 다르면 조각째 새것으로 바꾼다(예전과 같은 새 요소 — 등장 애니메이션도 예전처럼 처음부터)
   "손댔는지"는 MutationObserver가 본다: 그린 뒤에 스크립트가 조각 속을 고치면(revealStat · 생명 숫자 · 연출이 붙인 요소 …) 다음에 새것으로 바꾼다.
   다시 그릴 때마다 똑같이 되풀이하는 자리 맞춤 · 글 맞춤(placeLog · fitDescs · Guide.place …)은 손댄 것으로 치지 않는다(render가 drop()).
   전투 연출 클래스가 붙은 카드(FXCLS)와 끝 모습에 멈춰 있는 스크립트 애니메이션이 걸린 조각은 늘 새것으로(같은 연출이 잇달아 와도 다시 돌게).
   끄기: localStorage etherion.pref.patch = false (예전처럼 통째로). 문제가 생기면 그 판은 저절로 통째로 그린다 */
const PATCH = {
  on: Prefs.get("patch", true) !== false && typeof MutationObserver !== "undefined" && typeof WeakMap !== "undefined" && typeof document !== "undefined" && !!document.createElement && "content" in document.createElement("template"),
  SKEL: ".b-main, .prow, .frow, .slots, .slot, .f-piles, .f-flag, .f-well, .pside, .hand, .p-well, .midbar, .mb-center, .mb-right",
  OPAQUE: "arc-host",   // 파친코 · 결정 상자 자리: 속은 Arcade가 맡는다(render가 건드리지 않고, 속이 바뀌어도 그대로 둔다)
  // 2026-11-30 CSS 애니메이션이 걸린 연출 클래스만 — acting · targeted · countering은 테두리 빛뿐(css/style.css)이라 클래스만 맞추면 된다.
  // 예전엔 이 셋도 붙을 때마다 카드를 새것으로 갈아 끼워, 전투의 수마다 새 카드의 배치 · 글 맞춤(fitDescs)이 다시 돌았다(한 번에 20~50ms)
  FXCLS: /(?:^|\s)(?:revealing|aura-hit|aura-src|dying|hit)(?:\s|$)/,
  FLYCLS: ["flying", "under", "lift"],   // animFrom이 날아가는 동안 붙이는 클래스 — 다시 그려도 끝날 때까지 남긴다
  meta: typeof WeakMap !== "undefined" ? new WeakMap() : null,   // 요소 → { k 열쇠, skel 뼈대인지, inner 넣을 때의 속 HTML, dirty 손댐, opaque }
  mo: null, root: null, key: null, full: true, refit: true, all: true, fresh: [], tpl: null, warned: false,
  stat: { renders: 0, full: 0, kept: 0, swapped: 0, skipped: 0 },
  /* 2026-11-30 조각 꼬리표(사용자 — "판 HTML을 통째로 만들어 견주는 값을 더 줄여라"): render()가 큰 조각의 HTML을 cut(열쇠, html)로 감싼다.
     apply()는 그 조각을 문자열째 떼어 두고 뼈대만 읽는다(자리에는 <i data-ph>). 지난번과 문자열이 같고 그 뒤 아무도 손대지 않은 조각은
     HTML을 읽지도(파싱) 견주지도 않고 그대로 둔다 — 달라진 조각만 하나씩 읽어 예전처럼 견준다.
     지킬 것: 꼬리표 조각은 요소 하나, 뼈대(SKEL)의 바로 아래 자식. 열쇠는 keyOf와 같게("u"+uid · "#"+id) 또는 "k:이름"(겹치지 않게).
     어기면 그 판은 저절로 꼬리표 없이 그린다(cutBad, 콘솔에 한 번 알림) */
  cutOn: false, cutBad: false, parts: null, used: 0, tpl2: null,
  cut(k, html) { return this.cutOn && !this.cutBad && html ? "\u0001" + k + "\u0002" + html + "\u0003" : html; },
  split(html) {
    const parts = []; let out = "", pos = 0;
    for (;;) {
      const a = html.indexOf("\u0001", pos); if (a < 0) break;
      const b = html.indexOf("\u0002", a), c = b < 0 ? -1 : html.indexOf("\u0003", b), nx = html.indexOf("\u0001", a + 1);
      if (c < 0 || (nx >= 0 && nx < c)) throw new Error("cut: 꼬리표가 겹쳤다");
      out += html.slice(pos, a) + '<i data-ph="' + parts.length + '"></i>';
      parts.push({ k: html.slice(a + 1, b), src: html.slice(b + 1, c) });
      pos = c + 1;
    }
    return { skel: out + html.slice(pos), parts };
  },
  strip(html) { return html.indexOf("\u0001") < 0 ? html : html.replace(/\u0001[^\u0002]*\u0002|\u0003/g, ""); },
  piece(part) {   // 꼬리표 조각의 HTML → 요소 하나
    const t = this.tpl2 || (this.tpl2 = document.createElement("template")); t.innerHTML = part.src;
    const n = t.content.firstElementChild;
    if (!n || n.nextElementSibling) throw new Error("cut: 조각은 요소 하나여야 한다 — " + part.k);
    return n;
  },
  tag(n, part) { const m = this.meta.get(n); if (m && !m.skel) { m.src = part.src; m.attr = false; m.fx = this.FXCLS.test(n.getAttribute("class") || ""); } },
  keyOf(n, cnt) {
    if (n.dataset && n.dataset.uid) return "u" + n.dataset.uid;
    if (n.id) return "#" + n.id;
    const sig = n.tagName + "." + (n.classList[0] || "");
    cnt[sig] = (cnt[sig] || 0) + 1;
    return sig + "|" + cnt[sig];
  },
  isSkel(n) {
    if (!n.matches(this.SKEL)) return false;
    for (let c = n.firstChild; c; c = c.nextSibling) if (c.nodeType === 3 && c.nodeValue.trim()) return false;   // 글자가 바로 든 것은 조각으로
    return true;
  },
  /* 새 요소를 화면에 넣은 뒤: 열쇠 · 속 HTML을 적어 둔다(뼈대면 그 안의 조각까지) */
  adopt(n, k, inner) {
    if (this.isSkel(n)) {
      this.meta.set(n, { k, skel: true });
      const cnt = {};
      for (let c = n.firstElementChild; c; c = c.nextElementSibling) this.adopt(c, this.keyOf(c, cnt));
    } else { this.meta.set(n, { k, skel: false, inner: inner != null ? inner : n.innerHTML, dirty: false, opaque: n.classList.contains(this.OPAQUE) }); this.fresh.push(n); }
  },
  attrs(o, n) {
    const oa = o.attributes, na = n.attributes;
    for (let i = oa.length - 1; i >= 0; i--) if (!n.hasAttribute(oa[i].name)) o.removeAttribute(oa[i].name);
    for (let i = 0; i < na.length; i++) {
      let v = na[i].value; const a = na[i].name;
      if (a === "class") for (const c of this.FLYCLS) if (o.classList.contains(c) && !n.classList.contains(c)) v += " " + c;
      if (o.getAttribute(a) !== v) o.setAttribute(a, v);
    }
  },
  node(o, n, k) {   // 화면의 o와 새 n을 견준다 → 화면에 남는 쪽을 돌려준다
    const m = this.meta.get(o);
    let inner = null;
    if (o.tagName === n.tagName) {
      if (m.skel && this.isSkel(n)) { m.k = k; this.attrs(o, n); this.kids(o, n); return o; }
      if (!m.skel && !m.dirty && !this.FXCLS.test(n.getAttribute("class") || "")) {
        if (m.opaque ? n.classList.contains(this.OPAQUE) : m.inner === (inner = n.innerHTML)) { m.k = k; this.attrs(o, n); this.stat.kept++; return o; }
      }
    }
    o.parentNode.replaceChild(n, o); this.adopt(n, k, inner); this.stat.swapped++;
    return n;
  },
  kids(live, fresh) {
    const old = new Map(), junk = [], list = [], cnt = {};
    for (let c = live.firstElementChild; c; c = c.nextElementSibling) { const m = this.meta.get(c); if (m && !old.has(m.k)) old.set(m.k, c); else junk.push(c); }
    for (const c of junk) c.remove();   // 그린 뒤에 스크립트가 끼워 넣은 것(예전에도 다시 그리면 사라졌다)
    for (let c = fresh.firstElementChild; c; c = c.nextElementSibling) list.push(c);
    let cur = live.firstElementChild;
    for (const n of list) {
      const ph = this.parts && n.tagName === "I" && n.hasAttribute("data-ph") ? this.parts[+n.getAttribute("data-ph")] : null;
      if (ph) {   // 꼬리표 조각: 문자열이 같고 손대지 않았으면 읽지 않고 그대로
        this.used++;
        const o = old.get(ph.k);
        if (o) {
          old.delete(ph.k);
          const m = this.meta.get(o), at = o === cur;
          let r = o;
          if (!m.skel && !m.dirty && !m.attr && !m.fx && m.src === ph.src) { this.stat.kept++; this.stat.skipped++; }
          else { r = this.node(o, this.piece(ph), ph.k); this.tag(r, ph); }
          if (at) cur = r.nextElementSibling; else live.insertBefore(r, cur);
        } else { const n2 = this.piece(ph); live.insertBefore(n2, cur); this.adopt(n2, ph.k); this.tag(n2, ph); this.stat.swapped++; }
        continue;
      }
      const k = this.keyOf(n, cnt), o = old.get(k);
      if (o) {
        old.delete(k);
        const at = o === cur, r = this.node(o, n, k);
        if (at) cur = r.nextElementSibling; else live.insertBefore(r, cur);
      } else { live.insertBefore(n, cur); this.adopt(n, k); this.stat.swapped++; }
    }
    for (const o of old.values()) o.remove();
  },
  /* 그린 뒤에 스크립트가 고친 조각을 표시한다 */
  mark(recs) {
    for (const r of recs) {
      const t = r.target;
      for (let e = t.nodeType === 1 ? t : t.parentNode; e && e !== this.root; e = e.parentNode) {
        const m = this.meta.get(e);
        if (!m) continue;
        if (!m.skel && !m.opaque && !(r.type === "attributes" && e === t)) m.dirty = true;   // 조각 자신의 속성은 다시 그릴 때 맞춘다
        else if (!m.skel) m.attr = true;   // 2026-11-30 꼬리표 조각: 속성을 맞춰야 하니 다음에는 읽는다
        break;
      }
    }
  },
  flush() { if (this.mo) this.mark(this.mo.takeRecords()); },
  drop() { if (this.mo) this.mo.takeRecords(); },
  /* 끝 모습에 멈춰 있는(fill forwards · both) 스크립트 애니메이션이 걸린 조각은 새것으로 — 예전에는 다시 그리면 사라지던 상태 */
  busy() {
    if (!document.getAnimations || typeof CSSAnimation === "undefined") return;
    for (const a of document.getAnimations()) {
      if (a instanceof CSSAnimation || (typeof CSSTransition !== "undefined" && a instanceof CSSTransition)) continue;
      const ef = a.effect, t = ef && ef.target;
      if (!t || !this.root.contains(t)) continue;
      const f = ef.getTiming().fill;
      if (f !== "forwards" && f !== "both") continue;
      for (let e = t; e && e !== this.root; e = e.parentNode) { const m = this.meta.get(e); if (m) { if (!m.skel && !m.opaque) m.dirty = true; break; } }
    }
  },
  watch() {
    if (this.root === boardEl && this.mo) return;
    if (this.mo) this.mo.disconnect();
    this.mo = new MutationObserver(recs => this.mark(recs));
    this.mo.observe(boardEl, { subtree: true, childList: true, attributes: true, characterData: true });
    this.root = boardEl;
  },
  /* render()가 부른다: html = 전장 전체, key = 보는 쪽(바뀌면 통째로) */
  apply(html, key) {
    this.stat.renders++;
    if (!this.on) { boardEl.innerHTML = this.strip(html); this.all = true; return; }
    let full = this.full || this.root !== boardEl || this.key !== key || !boardEl.firstElementChild;
    const tpl = this.tpl || (this.tpl = document.createElement("template"));
    this.fresh = [];
    if (!full) {
      try {
        this.flush(); this.busy();
        const sp = this.split(html);
        this.parts = sp.parts; this.used = 0; tpl.innerHTML = sp.skel; this.kids(boardEl, tpl.content);
        if (this.used !== sp.parts.length) throw new Error("cut: 꼬리표 조각이 뼈대 밖에 있다");
      }
      catch (e) {
        full = true;
        if (/^cut:/.test(e && e.message)) { if (!this.cutBad) console.warn("render: 조각 꼬리표를 끈다", e); this.cutBad = true; }
        else if (!this.warned) { this.warned = true; console.warn("render: 바뀐 곳만 갈아 끼우기 실패 — 통째로 그린다", e); }
      }
    }
    if (full) {
      this.stat.full++;
      const made = [];
      let sp = null;
      if (!this.cutBad) try { sp = this.split(html); } catch (e) { this.cutBad = true; console.warn("render: 조각 꼬리표를 끈다", e); }
      if (sp) {
        try {
          tpl.innerHTML = sp.skel;
          for (const h of [...tpl.content.querySelectorAll("i[data-ph]")]) { const part = sp.parts[+h.getAttribute("data-ph")], n = this.piece(part); h.replaceWith(n); made.push([n, part]); }
          if (made.length !== sp.parts.length) throw new Error("cut: 자리표 수가 다르다");
        } catch (e) { this.cutBad = true; made.length = 0; sp = null; console.warn("render: 조각 꼬리표를 끈다", e); }
      }
      if (!sp) tpl.innerHTML = this.strip(html);
      boardEl.textContent = ""; this.fresh = [];
      const cnt = {}, list = [];
      for (let c = tpl.content.firstElementChild; c; c = c.nextElementSibling) list.push(c);
      for (const n of list) { boardEl.appendChild(n); this.adopt(n, this.keyOf(n, cnt)); }
      for (const [n, part] of made) { const m = this.meta.get(n); if (m) { m.k = part.k; this.tag(n, part); } }   // 뼈대 바로 아래가 아니면 meta가 없다 → 다음 번에 cutBad
    }
    this.parts = null;
    this.all = full || this.refit; this.full = false; this.refit = false; this.key = key;
    this.watch(); this.drop();
    // 예전에는 다시 그리면 누른 단추가 사라져 초점도 풀렸다 — 남아 있는 단추에 초점이 남아 Enter가 두 번 먹지 않게
    const ae = document.activeElement; if (ae && ae !== document.body && boardEl.contains(ae) && ae.blur) ae.blur();
  },
  /* 글 맞춤: 새로 들어온 조각만(그대로 둔 카드는 지난번에 맞춘 그대로). 통째로 그렸거나 창 크기 · 글꼴이 바뀐 뒤에는 모두 */
  fit() {
    if (typeof fitDescs !== "function") return;
    if (this.all || !this.on) { fitDescs(boardEl); return; }
    // 예전 셈과 같게: 전장에 마법 문구(.c-brief)가 하나라도 있으면 카드 이름도 맞춘다(fitBriefs는 문구가 든 묶음만 이름을 맞춘다 — js/view.js)
    const names = typeof fitCardNames === "function" && !!boardEl.querySelector(".card.fm .c-box .c-brief");
    for (const el of this.fresh) {
      if (!el.isConnected || !(el.classList.contains("card") || el.querySelector(".card"))) continue;
      fitDescs(el);
      if (names && !el.querySelector(".c-box .c-brief")) fitCardNames(el);
    }
  }
};
/* ---------- 곧 나올 카드 미리 그려 두기 (2026-11-30, 사용자 — "다시 그리기의 배치 값을 더 줄여라") ----------
   잰 것: 카드가 전장 · 소각장에 "처음" 나오는 render는 배치가 20~50ms(느린 PC 기준)인데, 같은 카드를 두 번째로 넣으면 3~7ms다.
   처음 한 번만 드는 값 = 그 카드의 요소 70~130개 스타일을 처음 계산하는 값 + 처음 보는 글자의 글꼴 조각(한글 웹폰트는 수백 조각)을 찾아 모양을 잡는 값.
   그래서 준비 단계의 쉬는 틈(requestIdleCallback)에, 곧 나올 수 있는 카드를 제자리와 같은 틀 안에 보이지 않게 한 번 넣었다가 뺀다:
     F 전장 앞면  두 사람의 핸드 · 덱 맨 위 3장 · 전장의 뒤집힌 마법 → 그쪽 전장 줄(.slots)의 숨은 칸
     B 소각장 맨 위  두 사람의 핸드 · 전장 카드 → 그쪽 소각장(#burnN)의 숨은 더미
     U 장착된 아이템  두 사람 핸드의 아이템 → 그쪽 유닛 카드 밑에 깔린 모습(.c-under, 유닛이 하나도 없으면 다음에)
     H 내 핸드 앞면  내 덱 맨 위 3장 → 내 핸드 줄의 숨은 칸
   판 상태는 건드리지 않는다(화면 밖 요소를 넣었다 빼기만). 넣고 빼는 것은 PATCH가 "손댄 것"으로 치지 않는다(flush → drop).
   전투 중 · 끄는 중 · 창이 가려진 동안에는 쉬고, 한 번에 한 장. 끄기: localStorage etherion.pref.warm = false */
const WARM = {
  on: Prefs.get("warm", true) !== false, g: null, done: new Set(), q: [], timer: 0, last: 0, input: 0, stat: { jobs: 0, ms: 0 },
  HIDE: "position:absolute;left:0;top:0;visibility:hidden;pointer-events:none;animation:none;",
  /* render() 끝에서: 아직 안 데운 카드를 줄 세운다(값싼 셈 — 카드 ID × 종류 × 쪽마다 한 번) */
  plan() {
    if (!this.on || !PATCH.on || !G || G.cfg.headless) return;
    if (this.g !== G) { this.g = G; this.done.clear(); this.q.length = 0; }
    this.last = performance.now();
    const add = (v, pi, id, first) => {
      if (!id || !CARDS[id]) return;
      const k = v + pi + ":" + id; if (this.done.has(k)) return;
      this.done.add(k); const j = { v, pi, id }; if (first) this.q.unshift(j); else this.q.push(j);
    };
    const prep = typeof prepIdx === "function" ? prepIdx() : null;
    for (const pl of G.players) {
      const first = pl.idx === prep;   // 지금 준비하는 쪽의 핸드가 먼저(곧 낸다)
      for (const it of pl.hand) { add("F", pl.idx, it.id, first); add("B", pl.idx, it.id, false); if (CARDS[it.id] && CARDS[it.id].type === "item") add("U", pl.idx, it.id, false); }
      for (const it of pl.field) if (it) { add("B", pl.idx, it.id, false); if (!isUnit(it)) add("F", pl.idx, it.id, first); if (it.item) add("B", pl.idx, it.item.id, false); }
      const dk = pl.deck || [];
      for (let i = dk.length - 1; i >= Math.max(0, dk.length - 3); i--) { const id = typeof dk[i] === "string" ? dk[i] : dk[i] && dk[i].id; add("F", pl.idx, id, false); if (pl.idx === G.viewer) add("H", pl.idx, id, false); }
    }
    this.kick();
  },
  kick(gap) {
    if (this.timer || !this.q.length) return;
    const go = dl => { this.timer = 0; this.step(dl); };
    const idle = () => { this.timer = typeof requestIdleCallback === "function" ? requestIdleCallback(go, { timeout: 4000 }) : setTimeout(go, 250); };
    if (gap > 0) this.timer = setTimeout(idle, gap); else idle();
  },
  step(dl) {
    if (!G || G !== this.g || !this.q.length) return;
    const now = performance.now();
    const busy = G.phase === "combat" || FX.drag || (typeof document !== "undefined" && document.hidden) || now - this.input < 300   // 누르거나 끄는 중에는 쉰다
      || (dl && dl.timeRemaining ? !dl.didTimeout && dl.timeRemaining() < 8 : now - this.last < 200);   // rIC가 없으면(사파리) 마지막 render 뒤 0.2초 쉰 다음에
    let took = 0;
    if (!busy) {
      const t = performance.now(), j = this.q.shift();
      try { if (this.one(j) === false) this.done.delete(j.v + j.pi + ":" + j.id); } catch (e) {}   // 아직 데울 자리가 없으면 다음 plan()이 다시 줄 세운다
      took = performance.now() - t; this.stat.jobs++; this.stat.ms += took;
    }
    if (G.phase !== "combat") this.kick(busy ? 150 : Math.max(40, took * 2));   // 한 장 데운 뒤에는 그 두 배만큼 쉰다(화면이 먼저) · 전투가 끝나면 다음 render의 plan()이 다시 깨운다
  },
  one(j) {
    const c = CARDS[j.id]; let parent = null, host = document.createElement("div"), css = this.HIDE;
    const liveOf = u => ({ a: u.a, d: u.d, h: u.h, max: u.h, pins: {}, off: null, au: null });
    if (j.v === "F" || j.v === "U") {
      parent = boardEl.querySelector(`.frow[data-p="${j.pi}"] .slots`); if (!parent) return false;
      const sl = parent.querySelector(".slot"); if (!sl) return false;
      host.className = "slot"; css += `width:${sl.offsetWidth}px;height:${sl.offsetHeight}px;`;
      if (j.v === "F") host.innerHTML = cardHTML(c, { size: "md", slim: true, live: c.type === "unit" ? liveOf(c) : null });
      else {
        const pl = G.players[j.pi], ui = pl.field.find(x => x && isUnit(x)) || pl.hand.find(x => isUnit(x)); if (!ui) return false;
        const u = C(ui);
        host.innerHTML = cardHTML(u, { size: "md", slim: true, live: liveOf(u), cls: "equipped",
          under: `<div class="c-under" data-under="1">${cardHTML(c, { size: "md", cls: "under-card", slim: true })}<span class="u-name">◆ ${esc(c.name)}</span></div>` });
      }
    } else if (j.v === "B") {
      parent = document.getElementById("burn" + j.pi); if (!parent || !boardEl.contains(parent)) return false;
      host.className = "pyre pyre-art lit"; css += "width:100%;";
      host.innerHTML = `<div class="burn-top">${cardHTML(c, { size: "md", cls: "ashen", slim: true })}</div>`;
    } else {
      parent = boardEl.querySelector(".hand.hand-me"); if (!parent) return;   // 내 핸드가 가려진 판(AI끼리 · 넘겨주기)에서는 건너뛴다
      host.className = "hand-slot"; css += "--i:0;--n:1;--k:0;--d:1;--r:0deg;--y:0%;--sk:0;--pk:0;";
      host.innerHTML = `<div class="hand-card">${cardHTML(c, { size: "md", slim: true })}</div>`;
    }
    host.setAttribute("aria-hidden", "true"); host.style.cssText = css;
    PATCH.flush();   // 남이 손댄 기록은 먼저 받아 적고
    try {
      parent.appendChild(host);
      void host.offsetWidth;   // 스타일 · 배치 · 글자 모양을 지금 치른다
      if (typeof fitDescs === "function") fitDescs(host);
    } finally { host.remove(); PATCH.drop(); }   // 내가 넣었다 뺀 것은 손댄 것으로 치지 않는다
  }
};
if (typeof addEventListener === "function") for (const ev of ["pointerdown", "pointermove", "touchstart", "touchmove", "keydown"]) addEventListener(ev, () => { WARM.input = performance.now(); }, { passive: true, capture: true });
if (typeof addEventListener === "function") addEventListener("resize", () => { PATCH.refit = true; });
if (typeof document !== "undefined" && document.fonts && document.fonts.ready) document.fonts.ready.then(() => { PATCH.refit = true; });

function render() {
  if (!G || G.cfg.headless || !boardEl) return;
  const me = G.players[G.viewer], them = opp(me);
  const key = G.viewer + "|" + (G.handoff ? 1 : 0);
  const animOK = !!(FX.last && FX.last.g === G && FX.last.key === key && G.speed !== 0 && !RM());
  const before = animOK ? capture() : null;
  if (!animOK) for (const pi in LIFE_SHOW) delete LIFE_SHOW[pi];   // v3.62.1 날아오는 카드 연출이 없으면 생명도 바로 실제 값
  const ctrl = G.control === me.idx && !G.handoff;
  if (G.inspect && !onField(G.inspect)) G.inspect = null;
  const ph = phaseText();
  const atkDown = G.attacker !== me.idx;
  const hideMine = G.handoff || (G.mode === "ai" && me.isAI);
  // v3.9.3 넓은 화면(761px~): 깃발 + 에테르는 전장 줄 왼쪽 칸, 소각장은 핸드 줄 왼쪽 칸(css/swap.css). 좁은 화면은 예전 그대로
  const swap = wideBoard(); FX.swap = swap;
  // 2026-11-30 큰 조각은 PATCH.cut(열쇠, html)로 감싼다 — 안 바뀐 조각은 읽지도 견주지도 않는다(PATCH "조각 꼬리표")
  const X = (k, h) => PATCH.cut(k, h);
  let html;
  PATCH.cutOn = PATCH.on;
  try {
  const sideTop = `<div class="pside">${X("k:np" + them.idx, nameplateHTML(them))}${X("k:eth" + them.idx, etherHTML(them, false, ctrl))}</div>`;
  const sideBot = `<div class="pside">${X("k:np" + me.idx, nameplateHTML(me))}${X("k:eth" + me.idx, etherHTML(me, true, ctrl))}</div>`;
  html = `
  <div class="b-main${swap ? " lay-swap" : ""}">
    <div class="prow prow-top">${swap ? `<div class="p-well">${X("#burn" + them.idx, burnHTML(them, false))}</div>` : sideTop}${handHTML(them, true, false)}${X("#pinfo" + them.idx, infoHTML(them))}</div>
    ${fieldRowHTML(them, false, ctrl, swap ? sideTop : null)}
    <div class="midbar v7">
      <div class="mb-well"></div>
      <div class="mb-center">
        <div class="phase ${ph.foe ? "ph-etc" : G.phase === "atkPrep" ? "ph-atk" : G.phase === "defPrep" ? "ph-def" : "ph-etc"}"><span class="ph-turn ph-round" data-tip="${esc(`라운드 ${roundOf(G.turn)} · 이 라운드의 ${roundStep(G.turn)}번째 턴\n라운드 = 공격 턴과 방어 턴이 한 번씩 지나가는 것\n(전체 턴 ${G.turn})`)}"><span class="rd-lbl">ROUND</span><b>${roundOf(G.turn)}</b><span class="rd-steps">${[1, 2].map(i => `<i class="${i < roundStep(G.turn) ? "done" : i === roundStep(G.turn) ? "now" : ""}"></i>`).join("")}</span></span>${ph.mine ? phaseNowHTML(atkDown) : `<span class="ph-t">${ph.t}</span><span class="ph-who">${esc(ph.who)}</span>
          <span class="ph-dir ${atkDown ? "down" : "up"}" data-tip="공격 방향: ${atkDown ? "상대 → 나" : "나 → 상대"}">${atkDown ? "▼" : "▲"}</span>`}</div>
        <div class="actionbar">${actionBarHTML(me)}</div>
      </div>
      <div class="mb-right">
        <!-- v3.7.7: 준비 완료가 왼쪽 · 설정칸이 오른쪽. 셔플은 내 덱 아래(fieldRowHTML의 f-piles) -->
        <div class="rd-wrap">${ctrl ? `${clockHTML()}<button type="button" class="ready-btn ${G.phase === "atkPrep" ? "rd-atk" : "rd-def"}" data-act="ready"><svg class="rd-ico" viewBox="0 0 64 64" fill="currentColor" aria-hidden="true">${G.phase === "atkPrep" ? RITE_ICON.atk : RITE_ICON.def}</svg><span class="rd-t">${G.phase === "atkPrep" ? "공격 준비 완료" : "방어 준비 완료"}</span><kbd>Enter</kbd></button>`
          : `<div class="ready-btn rd-wait" aria-hidden="true"><span class="rd-t">${G.phase === "combat" ? "전투 중" : G.phase === "over" ? "경기 종료" : "상대 준비 중"}</span></div>`}</div>
        ${X("k:toolbar", `<div class="toolbar" role="toolbar" aria-label="메뉴">
          ${G.online ? "" : `<button type="button" class="tb-btn tb-speed" data-act="speed-cycle" aria-label="연출 속도" data-tip="연출 속도 ×${G.speed}\n누를 때마다 ${SPEEDS.join(" → ")}">${uiIcon("hourglass")}<span>×${G.speed}</span></button>
          <i class="tb-sep"></i>`}
          <button type="button" class="tb-btn" data-act="rules" aria-label="규칙" data-tip="규칙">${uiIcon("rules")}</button>
          ${typeof Emote !== "undefined" ? `<button type="button" class="tb-btn" data-act="emote" aria-label="이모티콘" data-tip="이모티콘">${uiIcon("emote")}</button>` : ""}<!-- 2026-11-28 대전 중 이모티콘(js/emote.js) -->
          ${typeof BGM !== "undefined" && BGM.tbHTML && !isPhone() ? `<i class="tb-sep"></i>${BGM.tbHTML()}` : ""}<!-- 2026-11-25 폰: 소리 단추 둘은 뺀다(설정 창에 있다) — 남은 단추를 키운다(css/mobile.css) -->
          <i class="tb-sep"></i>
          <button type="button" class="tb-btn tb-danger" data-act="surrender" aria-label="나가기" data-tip="나가기">${uiIcon("exit")}</button>
          <i class="tb-sep"></i>
          <button type="button" class="tb-btn" data-act="settings" aria-label="설정" data-tip="설정\n속도·연출·소리">${uiIcon("settings")}</button><!-- 2026-11-22 톱니는 맨 오른쪽(상단 띠와 같은 자리) -->
        </div>`)}
      </div>
    </div>
    ${fieldRowHTML(me, true, ctrl, swap ? sideBot : null)}
    <div class="prow prow-bot">${swap ? `<div class="p-well">${X("#burn" + me.idx, burnHTML(me, ctrl))}</div>` : sideBot}${handHTML(me, hideMine, ctrl)}${X("#pinfo" + me.idx, infoHTML(me))}</div>
  </div>
  ${G.rules.text ? `<div class="rule-chip" data-tip="${esc(`판 규칙 · ${G.rules.who || ""}\n${G.rules.text}`)}"><i>◆</i><b>${esc(G.rules.name)}</b><span>${esc(G.rules.text)}</span></div>` : ""}
  ${X("k:focus", focusHTML(me, ctrl))}
  ${typeof Notice !== "undefined" && Notice.list.length ? X("#bnotice", `<div class="bnotice arc-host" id="bnotice">${Notice.html("ntc-battle")}</div>`) : ""}<!-- 2026-12-01 전투 기록 자리 = 관리자 공지(js/lobbychat.js Notice, 사용자 — 전투 기록 서랍은 뺐다. 개발용 로그는 결과 창 단추). arc-host = 속은 Notice가 굴린다(PATCH.OPAQUE) -->
  ${G.handoff ? `<div class="handoff" data-act="handoff"><div><p class="ho-eyebrow">PASS THE SCROLL</p><h2>${esc(me.name)}의 차례</h2><p>${G.phase === "atkPrep" ? "공격 준비" : "방어 준비"}를 할 차례입니다. 상대가 화면을 보지 않을 때 눌러 주세요.</p><button class="btn primary">핸드 펼치기</button></div></div>` : ""}`;
  } finally { PATCH.cutOn = false; }
  PATCH.apply(html, key);   // 2026-11-27 바뀐 조각만 갈아 끼운다(예전: boardEl.innerHTML = …)
  syncBoxVars();   // 2026-11-28 핸드 줄 · 제단 · 소각장 크기 → #board 변수 (자리 맞춤 · 글 맞춤보다 먼저)
  { const nb = boardEl.querySelector(".ntc-battle"); if (nb && typeof Notice !== "undefined" && !Notice.els.has(nb)) Notice.mount(nb); }
  placeLog();
  /* v3.32.1 폰 · 앱: 준비 완료 단추(+모래시계)를 가운데 띠에서 내 덱 왼쪽(f-piles)으로 옮긴다. 가운데 띠를 얇게 하고 그만큼 상대 전장 카드를 키운다(css/mobile.css) */
  if (swap && document.documentElement.classList.contains("appui")) { const rw = boardEl.querySelector(".mb-right .rd-wrap"), pl = boardEl.querySelector(".frow-bot .f-piles"); if (rw && pl) { rw.classList.add("rd-pile"); pl.prepend(rw); } }
  if (typeof Arcade !== "undefined" && !document.documentElement.classList.contains("mobile")) { Arcade.mount(boardEl); Arcade.place(boardEl); arcToggleMount(boardEl); }   /* v3.20.5 폰 · 앱에서는 파친코 · 결정 상자를 두지 않는다 */
  placeFocus(); placeCry();
  PATCH.fit();   // 2026-11-27 글 맞춤은 새로 들어온 카드만
  fitNameIds(boardEl);
  syncZoom();   // v3.9.8 누른 카드를 상대 전장 옆에 크게
  Guide.place();
  CrysHint.place();   // v3.19.8 결정화 손짓의 출발점
  PATCH.drop();   // 여기까지의 자리 맞춤 · 글 맞춤은 다시 그릴 때마다 되풀이하는 것 — 조각을 "손댄 것"으로 치지 않는다
  FX.last = { g: G, key };
  if (before) flipAll(before);
  boardEl.classList.toggle("hand-locked", handLocked());
  syncHov();   // v2.6: 마우스 아래 핸드 카드를 다시 올린다 (다시 그리면 요소가 새것이라)
  FX.selSeen = G.sel && G.sel.kind === "hand" ? G.sel.uid : null;
  FX.from = {}; G.leave = {};
  if (animOK || (fxOff() && G.phase === "combat")) combatFx();   // 2026-11-24 연출 끄기는 combatFx가 소리만
  shieldCoinFx();   // v3.32.4 보호막 코인 던지기
  WARM.plan();   // 2026-11-30 곧 나올 카드를 쉬는 틈에 미리 그려 둔다
}

/* ---------- v3.32.4 보호막 코인 (아이템 능력 [보호막 코인]) ----------
   엔진은 전투가 시작될 때 이 동전을 따로 던진다(v3.61.1 js/engine.js shieldCoinsAtCombat, 유닛 코인이 없어도. 예전엔 턴 시작 · 장착 때). 예전에는 화면에 아무것도 없어
   앞면이면 ◈ 표시만 생기고 뒷면이면 던졌는지조차 알 수 없었다. 이제 그 카드 위에 동전이 떠올라 돌다가 앞 · 뒤로 멈추고,
   앞면이면 "보호막", 뒷면이면 "보호막 실패"가 떠오른다. 던질 때마다 번호(t.sroll.n)가 붙어 같은 던짐은 한 번만 보인다 */
function shieldCoinFx() {
  if (!G || G.cfg.headless) return;
  if (!FX.shieldSeen || FX.shieldSeenG !== G) { FX.shieldSeen = new Set(); FX.shieldSeenG = G; }
  let j = 0;
  for (const p of G.players) for (const u of p.field) {
    const r = isUnit(u) && u.t && u.t.sroll; if (!r || FX.shieldSeen.has(r.n)) continue;
    FX.shieldSeen.add(r.n);
    if (G.speed === 0) continue;
    const delay = (u.item && u.item.equipped === G.turn && G.phase !== "combat" ? 420 : 260) + j++ * 220;
    setTimeout(() => flipShieldCoin(u, r.h), delay * kSpeed());
  }
}
function flipShieldCoin(u, heads) {
  const el = uidEl(u.uid), layer = fxLayer();
  if (!el || !layer || !G) return;
  if (RM()) { floatAt(u.uid, heads ? "보호막" : "보호막 실패", heads ? "shield" : "miss"); return; }
  const k = kSpeed(), r = el.getBoundingClientRect(), size = Math.max(40, Math.min(110, r.width * 0.46));
  const w = document.createElement("div");
  w.className = "shield-flip";
  Object.assign(w.style, { left: (r.left + r.width / 2) + "px", top: (r.top + r.height * 0.36) + "px", "--sz": size + "px" });
  w.innerHTML = `<div class="sf-coin"><div class="cs-face cs-heads">${COIN_CREST()}</div><div class="cs-face cs-tails">${COIN_BACK()}</div></div><b class="sf-tag">보호막 코인</b>`;
  layer.appendChild(w);
  // v3.57.3 동전이 그 카드를 따라간다: 던지는 동안 상대가 유닛을 올리거나 자리를 옮겨 카드가 움직이면(다시 그리면 요소도 새것) 매 프레임 그 카드 위로.
  //   예전에는 던질 때 한 번 잰 자리(처음 칸)에 그대로 남아, 카드가 옮겨 간 뒤에도 빈 자리에서 동전이 돌았다
  const follow = () => {
    if (!w.isConnected) return;
    const e = uidEl(u.uid);
    if (e) { const q = e.getBoundingClientRect(); if (q.width) { w.style.left = (q.left + q.width / 2) + "px"; w.style.top = (q.top + q.height * 0.36) + "px"; } }
    requestAnimationFrame(follow);
  };
  requestAnimationFrame(follow);
  const coin = w.firstElementChild;
  w.animate([{ opacity: 0, transform: "translate(-50%, -30%) scale(.6)" }, { opacity: 1, transform: "translate(-50%, -50%) scale(1)" }], { duration: 220 * k, easing: "cubic-bezier(.2,.8,.3,1.2)", fill: "forwards" });
  coin.animate([{ transform: "rotateY(0deg) translateY(0)" }, { offset: .45, transform: `rotateY(${900 + (heads ? 0 : 90)}deg) translateY(-${size * .35}px)` }, { transform: `rotateY(${1440 + (heads ? 0 : 180)}deg) translateY(0)` }],
    { duration: 900 * k, easing: "cubic-bezier(.25,.6,.35,1)", fill: "forwards" });
  sfx("shield_coin", 0.8);
  setTimeout(() => {
    if (!w.isConnected) return;
    w.classList.add(heads ? "is-heads" : "is-tails");
    w.querySelector(".sf-tag").textContent = heads ? "앞면 · 보호막" : "뒷면 · 보호막 없음";
    sfx(heads ? "coinHeads" : "coinTails");
  }, 900 * k);
  // 동전이 걷히면서 결과 명판이 뜬다(동전에 가려지지 않게)
  setTimeout(() => { const a = w.animate([{ opacity: 1 }, { opacity: 0, transform: "translate(-50%, -60%) scale(.85)" }], { duration: 260 * k, fill: "forwards" }); a.onfinish = () => w.remove(); floatAt(u.uid, heads ? "보호막" : "보호막 실패", heads ? "shield" : "miss"); }, 1750 * k);
}

/* v3.7.9 깃발 아이디 맞추기: 아이디가 글자 칸보다 길면 넘치는 비율만큼 글씨를 줄여 한 줄에 다 보이게 한다(최소 11px, 그래도 넘치는 아주 좁은 화면에서만 말줄임).
   글꼴이 늦게 들어오면 폭이 바뀌므로 글꼴이 다 들어온 뒤에도 한 번 더 맞춘다 */
function fitNameIds(root) {
  // v3.55.6 둘째 줄(전적 · 승률)도 같은 방법으로 맞춘다(최소 10px). 그래도 넘치면 "12승 8패" / "승률 60%" 두 줄로(np-wrap) — 폰에서 "승률 …"로 잘리던 것.
  //   폭은 소수점까지 잰다(scrollWidth는 정수로 반올림돼 0.3px 넘침을 놓치고, 그만큼 말줄임이 생겼다)
  const rg = document.createRange();
  const widths = el => { rg.selectNodeContents(el); const cs = getComputedStyle(el); return [el.getBoundingClientRect().width - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight), rg.getBoundingClientRect().width]; };
  const over = el => { const [box, full] = widths(el); return full > box + .2; };
  for (const el of (root || document).querySelectorAll(".nameplate.banner .np-id, .nameplate.banner .np-sub")) {
    const min = el.classList.contains("np-sub") ? 10 : 11;
    el.style.fontSize = ""; el.classList.remove("np-wrap");
    const [box, full] = widths(el);
    if (!(box > 0) || !over(el)) continue;
    el.style.fontSize = Math.max(min, parseFloat(getComputedStyle(el).fontSize) * box / full * .98).toFixed(1) + "px";
    // v3.9.3: 글씨 크기가 반올림되어 조금 넘치면(말줄임이 생김) 조금씩 더 줄인다
    for (let k = 0; k < 4 && over(el); k++) { const fs = parseFloat(getComputedStyle(el).fontSize); if (fs <= min) break; el.style.fontSize = Math.max(min, fs * .97).toFixed(1) + "px"; }
    if (el.classList.contains("np-rec") && over(el)) { el.style.fontSize = ""; el.classList.add("np-wrap"); }
  }
}
if (document.fonts && document.fonts.ready) document.fonts.ready.then(() => { if (boardEl) fitNameIds(boardEl); });
window.addEventListener("resize", () => { if (boardEl) fitNameIds(boardEl); });

/* ---------- 움직임: FLIP ---------- */
function capture() {
  const m = new Map();
  if (!boardEl) return m;
  boardEl.querySelectorAll("[data-uid]").forEach(el => {
    const vis = el.matches(".card,.card-back") ? el : el.querySelector(".card,.card-back") || el;
    const hc = el.querySelector(".hand-card");
    // v2.6: 핸드 카드는 지금 보이는 변환(matrix, 움직이는 중이면 그 순간 값)도 기억한다 → settleHand 가 그 자세에서 새 자세로 잇는다
    // 2026-11-27 html은 사라지는 카드(vanish)에만 쓰인다 — 다시 그릴 때마다 모든 카드를 글로 바꾸지 않고, 쓸 때 만든다(떼어 낸 요소도 그대로 읽힌다)
    m.set(el.dataset.uid, { r: el.getBoundingClientRect(), hc: hc ? hc.getBoundingClientRect() : null, hm: hc ? getComputedStyle(hc).transform : null, zone: el.dataset.zone, p: +el.dataset.p, s: el.dataset.s, rot: +el.dataset.rot || 0, _h: null, get html() { return this._h != null ? this._h : (this._h = vis.outerHTML); } });
  });
  return m;
}
/* 내 준비 단계에서 내가 한 일인지: 그렇다면 손맛 리듬(kSpeedUI)을 쓴다 */
const kAct = () => (G && G.phase !== "combat" && G.control != null && G.control === G.viewer) ? kSpeedUI() : kSpeed();
/* v3.9.4 내 핸드 카드가 전장으로 올라가는 동안(rise · slam)은 마우스 오버로 카드 설명(크게 보기 · 말풍선)을 띄우지 않는다.
   움직이는 카드가 멈춰 있는 마우스 밑을 지나가며 설명이 튀어나오던 것을 막는다. 착지가 끝나면(+80ms) 다시 반응한다 */
const hoverHeld = () => performance.now() < (FX.hoverHold || 0);
function holdHover(ms) {
  const until = performance.now() + ms;
  if (until <= (FX.hoverHold || 0)) return;
  FX.hoverHold = until;
  hideZoom();
  if (typeof Tip !== "undefined" && Tip.el) Tip.el.hidden = true;
  document.body.classList.add("hover-hold");
  clearTimeout(FX.hoverHoldT);
  FX.hoverHoldT = setTimeout(() => {
    FX.hoverHold = 0; document.body.classList.remove("hover-hold");
    // 마우스가 착지한 카드 위에 그대로 있으면 mouseover 가 다시 오지 않으므로, 다음에 마우스를 움직일 때 한 번 다시 알려 준다
    document.addEventListener("mousemove", ev => {
      if (hoverHeld() || !ev.target || !ev.target.isConnected) return;
      ev.target.dispatchEvent(new MouseEvent("mouseover", { bubbles: true, clientX: ev.clientX, clientY: ev.clientY }));
    }, { once: true });
  }, ms);
}
/* 2026-11-15 칸에 내려앉는 카드가 유닛이 아니면(뒷면 마법) spell_set */
const placeKey = el => { const it = G && G.reg && el && el.dataset && G.reg[+el.dataset.uid]; return it && !isUnit(it) ? "spell_set" : "place"; };
const RISE_K = FT.riseK || 1.8;   // 더블클릭 · 단추로 올릴 때의 길이 = FT.place × RISE_K (js/feel.js)
/* 카드가 칸에 닿는 순간 (2026-11-21 한곳으로 모음): 소리 + 발밑 먼지(IMPACT.land) + 납작한 빛 고리 하나(burst slam).
   예전에는 둥근 고리 · 가운데 번쩍임 · 납작한 고리 · 조여드는 고리가 한꺼번에 겹쳐 뿌옇게 보였다 — 고리는 하나만, 가늘고 짧게 */
function landFx(el, size) {
  if (!el || !el.isConnected) return;
  sfx(placeKey(el));
  if (typeof IMPACT !== "undefined") IMPACT.land(el);
  const r = el.getBoundingClientRect(), c = ctrOf(r);
  burst(c.x, r.bottom - r.height * 0.05, "slam", r.width * (size || 1.5));
}
function animFrom(el, from, to, rotDeg, kind, delay) {
  const k = kAct();
  const a = ctrOf(from), b = ctrOf(to);
  const dx = a.x - b.x, dy = a.y - b.y, sx = from.width / to.width, sy = from.height / to.height;
  const start = { translate: `${dx}px ${dy}px`, scale: `${sx} ${sy}`, rotate: `${rotDeg}deg` };
  const end = { translate: "0px 0px", scale: "1 1", rotate: "0deg" };
  let kf, dur, ease = "linear";
  if (kind === "rise") {
    // v1.8 올라가기: 손에서 들어 올려(빛나며 커짐) 칸 위로 떠올랐다가, v1.7 착지처럼 칸에 빨려 들어가 눌렸다 튀어 붙는다
    /* 2026-11-21 다듬기: 길이 0.88초 → 0.63초(FT.riseK), 떠오르는 높이 · 크기를 줄이고(1.3배 → 1.2배),
       닿을 때의 찌그러짐을 고무처럼 크게(7% · 10%) 하지 않고 단단한 판처럼 아주 조금만(3% · 4%) — 대신 닿는 순간 카드가 한 번 환해진다 */
    const lift = Math.max(56, to.height * 0.42), hit = 0.72, apex = 0.48;
    kf = [Object.assign({ filter: "brightness(1)", easing: "cubic-bezier(.3,.7,.3,1)" }, start),
      { offset: 0.16, translate: `${dx * 0.9}px ${dy * 0.9 - lift * 0.3}px`, scale: `${sx * 1.06} ${sy * 1.06}`, rotate: `${rotDeg * 0.4}deg`, filter: "brightness(1.18)", easing: "cubic-bezier(.3,.6,.35,1)" },
      { offset: apex, translate: `${dx * 0.12}px ${-lift}px`, scale: "1.2 1.2", rotate: `${rotDeg > 0 ? -2.5 : 2.5}deg`, filter: "brightness(1.32) drop-shadow(0 0 14px rgba(246,226,168,.8))", easing: "cubic-bezier(.6,.02,.9,.5)" },
      { offset: hit, translate: `0px ${to.height * 0.012}px`, scale: "1.03 0.96", rotate: "0deg", filter: "brightness(1.32)", easing: "cubic-bezier(.2,.8,.3,1)" },
      { offset: 0.86, translate: `0px ${-to.height * 0.006}px`, scale: "0.992 1.012", rotate: "0deg", filter: "brightness(1)", easing: "ease-out" },
      Object.assign({ filter: "brightness(1)" }, end)];
    dur = Math.round(FT.place * RISE_K);
    sfx("pick", 0.5);   // 2026-11-15 휙(swing) 대신 카드를 드는 작은 소리 — 상대가 유닛을 올릴 때 휙 소리가 거슬렸다
    setTimeout(() => sfx("suck"), (delay || 0) * k + dur * apex * k);
    if (typeof suckRing === "function") suckRing(el, ((delay || 0) + dur * apex) * k, dur * (hit - apex) * k);
    setTimeout(() => landFx(el, 1.6), ((delay || 0) + dur * hit) * k);
  } else if (kind === "slam") {
    // v1.7 착지: 칸이 카드를 빨아들인다. 처음엔 머뭇거리다 점점 빨라져 들어오고(가속),
    // 닿는 순간 판에 눌렸다가 튀어 올라 붙는다. 칸 둘레 빛 고리가 안으로 조여든다
    // 2026-11-21 찌그러짐은 아주 조금만(3% · 4%), 되튐은 한 번만 — 닿는 순간 카드가 한 번 환해진다
    const hit = 0.56;
    kf = [Object.assign({ filter: "brightness(1)", easing: "cubic-bezier(.55,.02,.85,.45)" }, start),
      { offset: hit, translate: `0px ${to.height * 0.012}px`, scale: "1.03 0.96", rotate: "0deg", filter: "brightness(1.32)", easing: "cubic-bezier(.2,.8,.3,1)" },
      { offset: 0.8, translate: `0px ${-to.height * 0.006}px`, scale: "0.992 1.012", rotate: "0deg", filter: "brightness(1)", easing: "ease-out" },
      Object.assign({ filter: "brightness(1)" }, end)];
    dur = FT.place;
    sfx("suck");
    suckRing(el, (delay || 0) * k, dur * hit * k);
    setTimeout(() => landFx(el, 1.5), ((delay || 0) + dur * hit) * k);
  } else if (kind === "draw") {
    kf = [Object.assign({ opacity: 0.4, easing: "cubic-bezier(.3,.6,.4,1)" }, start), { offset: 0.55, translate: `${dx * 0.35}px ${dy * 0.35 - 48}px`, scale: "1.12 1.12", rotate: "0deg", opacity: 1, easing: "cubic-bezier(.3,0,.25,1)" }, Object.assign({ opacity: 1 }, end)];
    dur = FT.draw;
  } else if (kind === "under") {
    // v1.7 밀려나는 카드: 옮기는 카드의 뒤로 넘어간다. 가운데에서 작아지고 어두워져 아래로 가라앉았다가 제자리에서 떠오른다
    kf = [Object.assign({ filter: "brightness(1)" }, start),
      { offset: 0.5, translate: `${dx * 0.5}px ${dy * 0.5 + to.height * 0.05}px`, scale: `${(sx + 1) * 0.43} ${(sy + 1) * 0.43}`, rotate: `${rotDeg * 0.5}deg`, filter: "brightness(.6)" },
      Object.assign({ filter: "brightness(1)" }, end)];
    dur = FT.swap; ease = "cubic-bezier(.45,.05,.3,1)";
  } else if (kind === "swell") {
    // 2026-11-24 [너울] 밀려남: 물마루에 들려(살짝 뜨고 뒤로 젖혀짐) 뒤로 미끄러지다 조금 넘쳐 출렁이며 내려앉는다
    const dir = dx > 0 ? -1 : 1, lift = to.height * 0.08;
    kf = [Object.assign({ filter: "brightness(1)" }, start),
      { offset: 0.18, translate: `${dx * 0.92}px ${dy * 0.92 - lift}px`, scale: "1.06 1.06", rotate: `${dir * 7}deg`, filter: "brightness(1.15) saturate(1.2) hue-rotate(-12deg)" },
      { offset: 0.66, translate: `${-dx * 0.08}px ${-dy * 0.08 - lift * 0.5}px`, scale: "1.03 1.03", rotate: `${-dir * 4}deg`, filter: "brightness(1.08) hue-rotate(-8deg)" },
      { offset: 0.84, translate: `${dx * 0.02}px ${lift * 0.15}px`, scale: "0.99 1.01", rotate: `${dir * 1.5}deg`, filter: "brightness(1)" },
      Object.assign({ filter: "brightness(1)" }, end)];
    dur = Math.max(FT.move * 2.4, 620); ease = "cubic-bezier(.3,.6,.35,1)";
  } else if (kind === "swellIn") {
    // 바꾼 유닛: 물 밑으로 가라앉듯 어두워지며 앞자리로 들어온다(밀려난 카드 아래로 지나감)
    kf = [Object.assign({ filter: "brightness(1)" }, start),
      { offset: 0.5, translate: `${dx * 0.5}px ${dy * 0.5 + to.height * 0.04}px`, scale: "0.9 0.9", rotate: "0deg", filter: "brightness(.62) saturate(.8)" },
      Object.assign({ filter: "brightness(1)" }, end)];
    dur = Math.max(FT.move * 2.4, 620); ease = "cubic-bezier(.45,.05,.3,1)";
  } else if (kind === "hand") {
    // v2.6 핸드 안에서 모이기·순서 바꾸기: 천천히 출발해 길게 멈춘다 (css/hand.css 내려놓기 곡선)
    kf = [start, end]; dur = FT.handMove; ease = "cubic-bezier(.3,.05,.15,1)";
    if (FX.drag && FX.drag.kind === "hand") { dur = 170; ease = "cubic-bezier(.2,.9,.3,1)"; }   // v3.32.4 끄는 동안 비켜나는 카드는 짧고 빠르게(착)
  } else {
    // 자리 옮기기: 처음에 바로 붙어 움직이고 끝에서 아주 살짝 넘쳤다가 멈춘다
    kf = [start, end]; dur = FT.move; ease = "cubic-bezier(.25,.85,.3,1.06)";
  }
  if ((kind === "rise" || kind === "slam") && G && +el.dataset.p === G.viewer) holdHover(((delay || 0) + dur) * k + 80);
  el.classList.add("flying");
  if (kind === "under" || kind === "swellIn") el.classList.add("under");
  if (kind === "swell") el.classList.add("lift");
  if (kind === "lift") el.classList.add("lift");
  const an = el.animate(kf, { duration: dur * k, delay: (delay || 0) * k, easing: ease, fill: "backwards" });
  an.onfinish = () => {
    el.classList.remove("flying", "under", "lift");
    if (kind === "slam") el.querySelectorAll(".coin").forEach(x => x.classList.add("flip"));
    const cu = +el.dataset.uid;   // v3.9.10 저주가 걸린 카드: 다 내려앉으면 저주 발동
    if ((kind === "rise" || kind === "slam") && FX.curse && FX.curse.has(cu)) setTimeout(() => curseFx(cu), 120 * k);
  };
  an.oncancel = () => el.classList.remove("flying", "under", "lift");
}
/* v1.7 빨려 드는 고리: 칸 둘레에서 카드 크기로 조여들고, 닿는 순간 안쪽이 한 번 환해진다 */
function suckRing(el, delay, dur) {
  const layer = fxLayer(); if (!layer || !el.isConnected) return;
  const host = el.closest(".slot") || el;
  const r = host.getBoundingClientRect();
  const ring = document.createElement("div");
  ring.className = "suck-ring";
  Object.assign(ring.style, { left: r.left + "px", top: r.top + "px", width: r.width + "px", height: r.height + "px" });
  layer.appendChild(ring);
  // 2026-11-21 고리는 가까이에서(1.45배 → 1.26배) 조여들고, 닿으면 안쪽 빛이 짧게(300 → 240ms) 번졌다 사라진다
  ring.animate([
    { opacity: 0, scale: "1.26" },
    { offset: 0.4, opacity: 0.7, scale: "1.14" },
    { offset: 1, opacity: 1, scale: "1" }
  ], { duration: dur, delay, easing: "cubic-bezier(.5,0,.8,.5)", fill: "both" }).onfinish = () => {
    ring.classList.add("hit");
    ring.animate([{ opacity: 1, scale: "1" }, { opacity: 0, scale: "1.045" }], { duration: 240, easing: "cubic-bezier(.2,.8,.2,1)", fill: "forwards" }).onfinish = () => ring.remove();
  };
}
function flipAll(before) {
  const after = new Map();
  boardEl.querySelectorAll("[data-uid]").forEach(el => after.set(el.dataset.uid, el));
  let drawN = 0;
  const mine = [], oppDraw = {};
  for (const [uid, el] of after) {
    let b = before.get(uid);
    if (FX.from[uid]) b = Object.assign({}, b || {}, { r: FX.from[uid], rot: 0, fromGhost: true });
    const nr = el.getBoundingClientRect();
    const newRot = +el.dataset.rot || 0;
    if (!b) {
      if (el.dataset.zone === "hand") {
        const deck = $("#deck" + el.dataset.p);
        // v1.9: 내 핸드로 오는 카드는 drawFly (덱에서 뒷면으로 튀어 올라 날아오며 앞면으로 뒤집힌다)
        if (deck && el.closest(".hand-me")) mine.push(el);
        else if (deck) { (oppDraw[el.dataset.p] = oppDraw[el.dataset.p] || []).push((drawN * FT.drawGap + FT.draw * 0.85) * kAct()); animFrom(el, deck.getBoundingClientRect(), nr, 0, "draw", drawN++ * FT.drawGap); }
      } else if (el.dataset.zone === "field") {
        el.animate([{ opacity: 0, scale: "1.5" }, { opacity: 1, scale: "1" }], { duration: 380 * kSpeed(), easing: "ease-out" });
      }
      continue;
    }
    const moved = b.fromGhost || b.zone !== el.dataset.zone
      || (b.zone === "field" ? b.s !== el.dataset.s : Math.abs(b.r.left - nr.left) + Math.abs(b.r.top - nr.top) > 1);
    if (!moved) { if (b.hc) settleHand(el, b.hm); continue; }
    let kind = el.dataset.zone === "field" && b.zone !== "field" ? "slam" : "move";
    if (kind === "move" && b.zone === "hand" && el.dataset.zone === "hand" && !b.fromGhost) kind = "hand";   // v2.6
    // v1.8: 핸드에서 끌지 않고(더블클릭·버튼·숫자 키) 올린 카드는 위로 떠올랐다가 내려앉는다
    if (kind === "slam" && b.zone === "hand" && !b.fromGhost) kind = "rise";
    const ff = b.zone === "field" && el.dataset.zone === "field";
    if (kind === "move" && ff && FX.lift != null) {
      // 내가 옮긴 카드는 위로(lift), 밀려난 카드는 그 뒤로(under). 끄는 동안 이미 비켜난 카드는 남은 길만 이어 간다
      if (+uid === FX.lift) kind = "lift";
      else if (!(FX.pvUids && FX.pvUids.has(+uid))) kind = "under";
    }
    const sw = ff && G.phase === "combat" && G.fx && G.fx.swell;   // 2026-11-24 [너울]: 밀려난 유닛은 물살에 들려 뒤로, 바꾼 유닛은 가라앉듯 앞으로 (js/abilfx.js)
    if (sw && kind === "move" && (+uid === sw.u || +uid === sw.w)) { kind = +uid === sw.u ? "swell" : "swellIn"; if (+uid === sw.u) FX.swellR = { a: b.r, b: nr }; }
    if (kind === "move" && ff && !(FX.pvUids && FX.pvUids.has(+uid))) sfx("move");
    animFrom(el, b.r, nr, b.rot - newRot, kind, 0);
  }
  FX.lift = null; FX.pvUids = null;
  for (const [uid, b] of before) if (!after.has(uid)) vanish(uid, b);
  if (mine.length) drawHand(mine);
  for (const pi in oppDraw) lifeTicks(+pi, oppDraw[pi]);
  const minePi = mine.length ? +mine[0].dataset.p : -1;
  for (const pi in LIFE_SHOW) if (LIFE_SHOW[pi].g === G && !LIFE_SHOW[pi].on && +pi !== minePi && !oppDraw[pi]) lifeTicks(+pi, []);   // 날아오는 카드가 없으면 바로 실제 값
  FX.shuffled = null;
}
/* ---------- v1.9 드로우: 덱 → 핸드 ----------
   셔플이면 먼저 옛 핸드가 덱으로 날아가 섞이고(덱이 흔들리며 촤라락), 그다음 한 장씩 덱에서 튀어 올라
   뒷면으로 날아오다 반쯤 와서 앞면으로 뒤집히며 제자리에 착 앉는다.
   다 뽑힐 때까지 핸드는 마우스에 반응하지 않고(뽑기가 끝나고 0.5초 뒤부터), 턴 시간은 1초 뒤부터 다시 흐른다 */
const DRAW_T = { fly: 640, gap: 150, shuffleWait: 620, handAfter: 280, clockAfter: 1000 };   // 2026-11-21 handAfter 500 → 280: 다 뽑은 뒤 핸드가 반응하기까지 기다리는 틈을 줄임
function drawHand(els) {
  const k = kAct();
  const p = +els[0].dataset.p, deck = $("#deck" + p);
  if (!deck) return;
  const shuffled = FX.shuffled === p;
  const base = shuffled ? DRAW_T.shuffleWait : 0;
  if (shuffled) setTimeout(() => shuffleDeckFx(deck), (DRAW_T.shuffleWait - 300) * k);
  // 왼쪽 카드부터
  els.sort((a, b) => a.getBoundingClientRect().left - b.getBoundingClientRect().left);
  // 2026-11-16 여러 장을 한꺼번에 뽑을 때(처음 핸드 등) 장마다 뽑기 · 착지 소리를 0.15초 간격으로 겹치면 태엽 감는 소리처럼 들렸다 — 첫 장 뽑기 · 마지막 장 착지만 소리
  const many = els.length > 2;
  els.forEach((el, i) => drawFly(el, deck, (base + i * DRAW_T.gap) * k, DRAW_T.fly * k, many ? { draw: i === 0, land: i === els.length - 1 } : null));
  if (!shuffled) lifeTicks(p, els.map((_, i) => (base + i * DRAW_T.gap + DRAW_T.fly * 0.86) * k));   // v3.62.1 카드가 핸드에 앉는 순간마다 생명 −1
  const end = performance.now() + (base + (els.length - 1) * DRAW_T.gap + DRAW_T.fly) * k;
  holdHand(end);
}
function holdHand(end) {
  FX.handHold = Math.max(FX.handHold, end + DRAW_T.handAfter);
  FX.clockHold = Math.max(FX.clockHold, end + DRAW_T.clockAfter);
  if (boardEl) boardEl.classList.add("hand-locked");
  clearTimeout(FX.handT);
  FX.handT = setTimeout(() => { if (boardEl) { boardEl.classList.remove("hand-locked"); syncHov(); } }, Math.max(0, FX.handHold - performance.now()));
  clockTick();
}
const handLocked = () => performance.now() < FX.handHold;
function shuffleDeckFx(deck) {
  if (!deck.isConnected) return;
  sfx("shuffle");
  const st = deck.querySelector(".deck-stack") || deck;
  st.animate([{ translate: "0 0", rotate: "0deg" }, { translate: "-5px -2px", rotate: "-3deg", offset: 0.2 }, { translate: "5px -3px", rotate: "3deg", offset: 0.45 },
    { translate: "-3px -1px", rotate: "-2deg", offset: 0.7 }, { translate: "0 0", rotate: "0deg" }], { duration: 300 * kAct(), easing: "ease-in-out" });
  const r = deck.getBoundingClientRect(), c = ctrOf(r);
  burst(c.x, c.y, "crys", r.width * 1.2);
}
function drawFly(el, deck, delay, dur, snd) {
  const uid = +el.dataset.uid, card = el.querySelector(".card"), layer = fxLayer();
  if (!card || !layer || !deck.isConnected) return;
  FX.drawing.add(uid); el.classList.add("drawing");
  const w = el.offsetWidth, h = el.offsetHeight;
  const tr = card.getBoundingClientRect(), dr = deck.getBoundingClientRect();
  const to = ctrOf(tr), from = ctrOf(dr);
  const rot = +el.dataset.rot || 0;
  const g = document.createElement("div");
  g.className = "draw-fly";
  Object.assign(g.style, { left: (to.x - w / 2) + "px", top: (to.y - h / 2) + "px", width: w + "px", height: h + "px" });
  const face = card.outerHTML.replace(/\s(data-uid)="[^"]*"/g, "");
  g.innerHTML = `<div class="df-trail"></div><div class="df-in"><div class="df-face">${face}</div><div class="df-back"><div class="card-back"><span>◈</span></div></div></div>`;
  const fc = g.querySelector(".df-face > .card"); if (fc) fc.style.setProperty("--cw", w + "px");
  g.style.visibility = "hidden";
  layer.appendChild(g);
  const dx = from.x - to.x, dy = from.y - to.y, s0 = Math.min(1, dr.width / w);
  const lift = Math.max(90, h * 0.75), side = (Math.random() * 16 - 8);
  const an = g.animate([
    { translate: `${dx}px ${dy}px`, scale: String(s0), rotate: "0deg", opacity: 0.6, easing: "cubic-bezier(.2,.75,.4,1)" },
    { offset: 0.14, translate: `${dx * 0.96}px ${dy - h * 0.35}px`, scale: String(s0 * 1.15), rotate: `${side * 0.5}deg`, opacity: 1, easing: "cubic-bezier(.35,0,.25,1)" },
    { offset: 0.55, translate: `${dx * 0.38}px ${Math.min(dy * 0.38, 0) - lift}px`, scale: "1.32", rotate: `${-side - 6}deg`, opacity: 1, easing: "cubic-bezier(.4,0,.6,1)" },
    { offset: 0.86, translate: `0px ${h * 0.03}px`, scale: "1.03", rotate: `${rot}deg`, opacity: 1, easing: "cubic-bezier(.2,.7,.3,1)" },
    { translate: "0px 0px", scale: "1", rotate: `${rot}deg`, opacity: 1 }
  ], { duration: dur, delay, fill: "both" });
  const inner = g.querySelector(".df-in");
  inner.animate([{ transform: "rotateY(180deg)" }, { offset: 0.3, transform: "rotateY(180deg)" }, { offset: 0.62, transform: "rotateY(0deg)" }, { transform: "rotateY(0deg)" }],
    { duration: dur, delay, fill: "both", easing: "ease-in-out" });
  const trail = g.querySelector(".df-trail");
  trail.animate([{ opacity: 0 }, { offset: 0.2, opacity: 1 }, { offset: 0.8, opacity: 0.7 }, { opacity: 0 }], { duration: dur, delay, fill: "both" });
  setTimeout(() => { g.style.visibility = ""; if (!snd || snd.draw) sfx("draw"); }, delay);
  const done = () => {
    g.remove(); FX.drawing.delete(uid);
    const cur = uidEl(uid); if (!cur) return;
    cur.classList.remove("drawing");
    if (!snd || snd.land) sfx("select", 0.5);
    const hc = cur.querySelector(".hand-card");
    if (hc && !RM()) hc.animate([{ scale: "1.06", filter: "brightness(1.5)" }, { scale: "1", filter: "brightness(1)" }], { duration: 260, easing: "ease-out" });
  };
  an.onfinish = done; an.oncancel = done;
}
/* ---------- v1.9 턴 시간 (모래시계) ----------
   내 준비 단계에서만 흐르고, 드로우가 끝나고 1초 뒤부터 흐른다.
   2026-11-17 v3.91: 준비 단계마다 30초(TURN_LIMIT_MS). 남은 시간을 거꾸로 세고, 0이 되면 준비 완료를 누른 것처럼 턴이 넘어간다
   (유지비가 모자라도 묻지 않고 그대로 마친다 — 유지비가 큰 유닛부터 소각) */
const TURN_LIMIT_MS = 46000;   // 2026-11-22 30초 → 46초 (사용자 결정 — 처음 하는 사람이 읽고 고를 시간)
const CLOCK_PERIOD = TURN_LIMIT_MS / 1000;   // 모래시계가 한 턴에 한 번 다 흐른다
function clockRunning() {
  if (!G || G.cfg.headless || G.phase === "over") return false;
  if (G.phase !== "atkPrep" && G.phase !== "defPrep") return false;
  if (G.control == null || G.control !== G.viewer || G.handoff) return false;
  /* 2026-11-25 컴퓨터 대전 · 순례처럼 상대가 기다리지 않는 판은, 창(설정 · 규칙 · 확인)이 열려 있는 동안 시계를 멈춘다 — 설정을 읽다가 턴이 넘어갔다. 온라인은 그대로 흐른다 */
  if (!G.online && document.querySelector(".modal-wrap")) return false;
  /* 2026-11-25 첫 판 안내 말풍선(Guide)이 떠 있는 동안에도 멈춘다 — 말풍선 다섯(850자쯤)을 46초 안에 읽어야 했고, 읽다가 턴이 넘어갔다 */
  if (!G.online && typeof Guide !== "undefined" && Guide.el && Guide.el.style.visibility !== "hidden") return false;
  return performance.now() >= FX.clockHold;
}
function clockState() {
  if (!G) return null;
  const key = G.turn + ":" + G.phase + ":" + G.control;
  const now = performance.now();
  if (!G.clock || G.clock.key !== key) G.clock = { key, ms: 0, last: now };
  if (clockRunning()) G.clock.ms += Math.min(1100, now - G.clock.last);   // 뒤 탭(1초 간격)에서도 시간이 제대로 흐르게
  G.clock.last = now;
  return G.clock;
}
/* 2026-11-17 관리자는 설정에서 시간 제한을 끌 수 있다(Prefs turnLimitOff). 끄면 예전처럼 흐른 시간만 센다 */
const turnLimitOn = () => !(typeof Store !== "undefined" && Store.isAdmin() && Prefs.get("turnLimitOff", false) === true);
const clockLeft = ms => Math.max(0, TURN_LIMIT_MS - ms);
const clockText = ms => { const t = turnLimitOn() ? Math.ceil(clockLeft(ms) / 1000) : Math.floor(ms / 1000); return Math.floor(t / 60) + ":" + String(t % 60).padStart(2, "0"); };
const clockLow = ms => turnLimitOn() && clockLeft(ms) <= 10000;
const HOURGLASS_SVG = `<svg class="tc-glass" viewBox="0 0 26 36" aria-hidden="true"><g class="tc-flip">
  <path d="M5.5 4c0 7.5 6 10.5 6 14s-6 6.5-6 14h15c0-7.5-6-10.5-6-14s6-6.5 6-14z" fill="rgba(143,220,255,.1)" stroke="#f6e2a8" stroke-width="1.3" stroke-linejoin="round"/>
  <path class="tc-top" d="M7.2 8.5h11.6c-.8 4.2-4.6 6.4-5.3 8.5h-1c-.7-2.1-4.5-4.3-5.3-8.5z" fill="#f0c766"/>
  <path class="tc-bot" d="M6.6 31c.9-4.3 4.4-6.6 6.4-6.6s5.5 2.3 6.4 6.6z" fill="#f0c766"/>
  <line class="tc-stream" x1="13" y1="17.5" x2="13" y2="30.5" stroke="#f0c766" stroke-width=".9" stroke-dasharray="1.6 1.4"/>
  <rect x="2" y="1.5" width="22" height="3" rx="1.2" fill="#d9b46a"/><rect x="2" y="31.5" width="22" height="3" rx="1.2" fill="#d9b46a"/>
</g></svg>`;
function clockHTML() {
  const c = clockState(); if (!c) return "";
  const run = clockRunning();
  return `<div class="turn-clock${run ? "" : " paused"}${clockLow(c.ms) ? " low" : ""}" data-tip="${esc(turnLimitOn() ? "이번 준비 단계에 남은 시간 (" + TURN_LIMIT_MS / 1000 + "초)\n카드를 뽑는 동안은 멈춥니다.\n0이 되면 준비 완료처럼 턴이 넘어갑니다." : "이번 준비 단계에 흐른 시간\n관리자 설정: 시간 제한 끔")}" style="--tc-period:${CLOCK_PERIOD}s;--tc-delay:${(-(c.ms / 1000) % CLOCK_PERIOD).toFixed(2)}s">${HOURGLASS_SVG}<b class="tc-num">${clockText(c.ms)}</b><span class="tc-state">멈춤</span></div>`;
}
function clockTick() {
  if (!G || !boardEl || G.cfg.headless) return;
  const c = clockState(), el = boardEl.querySelector(".turn-clock"); if (!c || !el) return;
  const run = clockRunning();
  const num = el.querySelector(".tc-num"), txt = clockText(c.ms);
  if (num.textContent !== txt) num.textContent = txt;
  el.classList.toggle("low", clockLow(c.ms));
  if (run && c.ms >= TURN_LIMIT_MS && turnLimitOn()) { clockTimeUp(); return; }
  if (el.classList.contains("paused") === run) {
    el.classList.toggle("paused", !run);
    el.style.setProperty("--tc-delay", (-(c.ms / 1000) % CLOCK_PERIOD).toFixed(2) + "s");
  }
}
/* 시간이 다 됨: 잡고 있던 카드를 놓고, 준비 단계에서 연 확인 창(유지비 · 항복)을 닫고, 준비 완료처럼 넘긴다 */
function clockTimeUp() {
  if (!G || !G.ready || G.control == null || G.phase === "over") return;
  if (FX.drag) { if (FX.drag.over) FX.drag.over.classList.remove("drop-hover"); FX.drag.over = null; onPointerUp(); }
  document.querySelectorAll(".modal.turn-modal").forEach(m => { const w = m.closest(".modal-wrap"); if (w) w.remove(); });
  toast("시간이 다 되어 턴이 넘어갑니다.", "warn");
  sfx(G.phase === "defPrep" ? "confirm_def" : "confirm_atk");
  G.sel = null; G.inspect = null; Guide.hide(); const r = G.ready; G.ready = null; G.control = null; render(); if (r) r();
}
setInterval(clockTick, 100);
/* 핸드 카드를 고르거나 풀 때: 카드 몸통(.hand-card)이 예전 자세에서 새 자세로 묵직하게 옮겨 간다.
   화면을 통째로 다시 그려도 '딱' 끊기지 않게 한다.
   v2.6: 예전 자세는 그때의 변환 행렬(capture 의 hm — 움직이는 중이었으면 그 순간 값)이라 기울기까지 그대로 이어진다.
   끝에서 넘치지 않고(예전 1.12), css/hand.css 의 들어 올리기 곡선과 같다. 칸 자체가 옮겨 간 경우는 flipAll 의 "hand" 가 맡는다 */
function settleHand(el, oldM) {
  const hc = el.querySelector(".hand-card"); if (!hc || !oldM) return;
  /* 2026-11-21 바닥 자세는 한 줄 핸드(css/hand-row.css)부터 transform: none 이다. 예전에는 "none"이면 그만둬서,
     마우스를 올리지 않고 고르거나(손가락 · 숫자 키) 마우스가 떠난 뒤 풀면 카드가 중간 없이 "딱" 튀었다 — none 을 제자리 행렬로 읽어 잇는다 */
  const ID = "matrix(1, 0, 0, 1, 0, 0)";
  if (oldM === "none") oldM = ID;
  let nm = getComputedStyle(hc).transform;
  if (nm === "none") nm = ID;
  if (nm === oldM) return;
  // 2026-11-21 고를 때는 끝에서 살짝 넘쳤다가 "착"(css/hand.css 고르기 곡선), 풀 때는 조용히 가라앉는다
  const sel = el.classList.contains("selected");
  hc.animate([{ transform: oldM }, { transform: nm }], { duration: (sel ? FT.select : FT.select * 1.18) * kSpeedUI(), easing: sel ? "cubic-bezier(.2,.9,.25,1.18)" : "cubic-bezier(.3,0,.2,1)" });
}
/* 내 손이 한 일(고르기·집기·놓기)은 배속에 크게 끌려가지 않는다. 느린 배속에서도 손맛은 그대로, 빠른 배속에서만 조금 짧게 */
const kSpeedUI = () => Math.min(1, kSpeed());
function ghostAt(r, html) {
  const g = document.createElement("div");
  g.className = "fly-ghost";
  Object.assign(g.style, { left: r.left + "px", top: r.top + "px", width: r.width + "px", height: r.height + "px" });
  g.innerHTML = html;
  const c = g.firstElementChild;
  if (c) {
    ["acting", "targeted", "countering", "revealing", "selected", "flying", "drag-src", "fresh", "char-out", "struck"].forEach(x => c.classList.remove(x));
    c.removeAttribute("data-uid"); c.style.setProperty("--cw", r.width + "px");
  }
  fxLayer().appendChild(g);
  return g;
}
/* 사라진 카드: 소각장·에테르·장착한 유닛으로 날아간다. v3.19.2: 결정화한 카드는 에테르에서 빛을 남기고 소각장으로 이어 날아간다 */
function vanish(uid, b) {
  const layer = fxLayer(); if (!layer) return;
  if (G.fx && G.fx.shatter && G.fx.shatter.includes(+uid)) { shatterCard(b); return; }
  const dest = (G.leave && G.leave[uid]) || "burn" + b.p;
  const target = dest.startsWith("uid:") ? uidEl(dest.slice(4)) : $("#" + dest);
  const from = FX.from[uid] || b.r;
  const g = ghostAt(from, b.html);
  const k = kAct();
  if (!target) { g.animate([{ opacity: 1 }, { opacity: 0, scale: "0.6" }], { duration: 400 * k, fill: "forwards" }).onfinish = () => g.remove(); return; }
  const tr = target.getBoundingClientRect();
  const kind = dest.startsWith("crys") ? "crys" : dest.startsWith("uid:") ? "equip" : dest.startsWith("deck") ? "deck" : "burn";
  if (kind === "equip") sfx("swing", 0.6);   // v3.7.2 장착: 날아갈 때 휙, 닿으면 "스르릉-철컥"(equip)
  const a = ctrOf(from), t = ctrOf(tr);
  const dx = t.x - a.x, dy = t.y - a.y;
  const sc = kind === "burn" ? Math.max(0.55, tr.width / from.width * 0.9) : 0.32;
  const filt = kind === "burn" ? "sepia(1) saturate(5) hue-rotate(-28deg) brightness(1.15)" : kind === "crys" ? "brightness(1.9) saturate(.3) hue-rotate(170deg)" : kind === "deck" ? "brightness(.7)" : "brightness(2) saturate(.6)";
  const spin = (Math.random() * 30 - 15).toFixed(1);
  const an = g.animate([
    { translate: "0px 0px", scale: "1", rotate: "0deg", opacity: 1, filter: "none" },
    { offset: 0.22, translate: `0px ${-from.height * 0.12}px`, scale: "1.1", rotate: "0deg", opacity: 1, filter: "brightness(1.3)" },
    { translate: `${dx}px ${dy}px`, scale: String(sc), rotate: `${spin}deg`, opacity: kind === "burn" ? 0.85 : 0.1, filter: filt }
  ], { duration: FT.away * k, easing: "cubic-bezier(.4,0,.25,1)", fill: "forwards" });
  an.onfinish = () => {
    if (kind === "equip") cardSfx(uid, "equip", 0.9, "equip");   // 2026-11-15 아이템마다 다른 장착 소리
    else sfx(kind === "crys" ? "crystal" : kind === "burn" ? "burn" : "move", 0.9);
    if (kind === "burn") g.animate([{ opacity: 0.85, filter: filt }, { opacity: 0, filter: "brightness(3) blur(6px)" }], { duration: 260 * k, fill: "forwards" }).onfinish = () => g.remove();
    else if (kind === "crys") crysToBurn(g, from, dx, dy, b.p, k);
    else g.remove();
    burst(t.x, t.y, kind, tr.width * (kind === "burn" ? 1.6 : 1.3));
  };
}

/* v3.19.2 결정화 뒤: 에테르에 닿은 유령 카드가 다시 보이며 소각장으로 날아가 타 든다. 소각장이 화면에 없으면 그 자리에서 사라진다 */
function crysToBurn(g, from, dx, dy, p, k) {
  const pyre = $("#burn" + p);
  if (!pyre) { g.remove(); return; }
  const tr = pyre.getBoundingClientRect(), a = ctrOf(from), t = ctrOf(tr);
  const ex = t.x - a.x, ey = t.y - a.y, sc = Math.max(0.5, tr.width / from.width * 0.85);
  const fire = "sepia(1) saturate(5) hue-rotate(-28deg) brightness(1.15)";
  g.animate([
    { translate: `${dx}px ${dy}px`, scale: "0.32", opacity: 0.1, filter: "brightness(1.9) saturate(.3) hue-rotate(170deg)" },
    { offset: 0.25, translate: `${dx}px ${dy}px`, scale: "0.42", opacity: 0.75, filter: "brightness(.8) saturate(.4)" },
    { translate: `${ex}px ${ey}px`, scale: String(sc), opacity: 0.85, filter: fire }
  ], { duration: FT.away * 0.9 * k, easing: "cubic-bezier(.4,0,.25,1)", fill: "forwards" }).onfinish = () => {
    sfx("burn", 0.6);
    burst(t.x, t.y, "burn", tr.width * 1.4);
    g.animate([{ opacity: 0.85, filter: fire }, { opacity: 0, filter: "brightness(3) blur(6px)" }], { duration: 260 * k, fill: "forwards" }).onfinish = () => g.remove();
  };
}

/* ---------- 효과 조각 ---------- */
/* col(2026-11-21): 빛깔을 따로 줄 때 — 마법 발동은 보라 한 가지가 아니라 그 마법의 원소색으로 */
function burst(x, y, kind, size, col) {
  const layer = fxLayer(); if (!layer || RM()) return;
  const b = document.createElement("div");
  b.className = "burst b-" + kind;
  b.style.left = x + "px"; b.style.top = y + "px"; b.style.setProperty("--s", Math.max(60, size) + "px");
  if (col) b.style.setProperty("--bc", col);
  const n = kind === "hit" ? 14 : kind === "spell" ? 16 : kind === "slam" ? 6 : 10;
  let sp = "";
  // 착지(slam)의 불티는 사방이 아니라 발밑에서 양옆으로만 낮게 튄다
  for (let i = 0; i < n; i++) sp += `<i style="--a:${kind === "slam" ? (i % 2 ? 180 : 0) + (Math.random() * 44 - 30) * (i % 2 ? -1 : 1) : (360 / n) * i + Math.random() * 18}deg;--d:${(0.35 + Math.random() * 0.3) * Math.max(60, size)}px"></i>`;
  b.innerHTML = sp;
  layer.appendChild(b);
  setTimeout(() => b.remove(), 1000);
}
function slash(x, y, size, color) {
  const layer = fxLayer(); if (!layer || RM()) return;
  const s = document.createElement("div");
  s.className = "slash";
  s.style.left = x + "px"; s.style.top = y + "px";
  s.style.setProperty("--s", size + "px"); s.style.setProperty("--c", color || "#ff6a4d");
  s.style.setProperty("--rot", (Math.random() * 60 - 30).toFixed(0) + "deg");
  s.innerHTML = '<svg viewBox="0 0 100 100"><path d="M8 78 L88 12"/><path d="M18 92 L96 30"/><path d="M4 58 L72 4"/></svg>';
  layer.appendChild(s);
  setTimeout(() => s.remove(), 800);
}
function shakeScreen(px, dir) {
  if (typeof IMPACT !== "undefined") { IMPACT.shake(IMPACT.pxToTrauma(px), dir); return; }   // v3.14 트라우마 흔들림 (js/impact.js)
  return;   // v3.16.3 화면 전체 흔들림은 끔 (IMPACT가 없을 때의 예전 흔들림도)
  const g = $("#game"); if (!g || RM() || !px) return;
  g.animate([{ translate: "0 0" }, { translate: `${-px}px ${px * 0.5}px` }, { translate: `${px * 0.8}px ${-px * 0.6}px` }, { translate: `${-px * 0.5}px ${px * 0.3}px` }, { translate: `${px * 0.3}px 0px` }, { translate: "0 0" }], { duration: 320, easing: "ease-out" });
}
function shakeEl(el, px) {
  if (!el) return;
  el.animate([{ translate: "0 0" }, { translate: `${-px}px ${px * 0.3}px` }, { translate: `${px}px ${-px * 0.2}px` }, { translate: `${-px * 0.6}px 0px` }, { translate: `${px * 0.4}px 0px` }, { translate: "0 0" }], { duration: 400, easing: "ease-out" });
  el.classList.add("struck");
}
/* 잔상: 움직이는 캐릭터 뒤로 흐릿한 그림자를 남긴다 */
const fxLite = () => document.documentElement.classList.contains("fx-lite") || document.documentElement.classList.contains("mobile");   // v3.17 설정 '연출: 가볍게'
const fxLow = () => document.documentElement.classList.contains("fx-low");   // 2026-11-22 연출 저사양(설정) — 폰 · 앱은 늘 저사양 (js/impact.js applyFx)
function trail(sp, ms) {
  const layer = fxLayer(); if (!layer) return;
  const t0 = performance.now();
  const id = setInterval(() => {
    if (!sp.isConnected || performance.now() - t0 > ms) { clearInterval(id); return; }
    const r = sp.getBoundingClientRect();
    const g = document.createElement("div");
    g.className = "sprite-trail";
    g.style.cssText = `left:${r.left}px;top:${r.top}px;width:${r.width}px;height:${r.height}px;--el:${sp.style.getPropertyValue("--el")}`;
    g.innerHTML = sp.innerHTML;
    layer.appendChild(g);
    setTimeout(() => g.remove(), 320);
  }, fxLite() ? 90 : 42);   // v3.17 가볍게: 잔상 절반
}

/* ---------- 전투 연출: 카드 속 캐릭터가 뛰쳐나가 상대를 친다 ---------- */
function targetEl(t) { return typeof t === "number" ? uidEl(t) : $("#" + t); }
function elColor(el) { return (el && el.style.getPropertyValue("--el")) || "#ffd27a"; }
/* 2026-11-30 뛰쳐나가는 모습 = 그 카드의 일러스트가 흐릿하게 날아간다(사용자: "검 이미지 대신 카드 일러스트가 흐릿하게"). 그림이 없는 카드는 깃발 문양.
   (2026-11-28 ~ 11-30: 코드로 그린 칼 SWORD_SVG — 칼끝을 과녁 쪽으로 돌렸다) */
const SPRITE_K = 0.62;   // 날아가는 그림 크기 = 카드 그림 칸의 62% (날며 2배까지 커진다)
function spriteBox(cardEl) {
  const art = cardEl && cardEl.querySelector(".c-art");
  if (!art) return null;
  const r = art.getBoundingClientRect();
  if (r.width < 2) return null;
  const w = r.width * SPRITE_K, h = r.height * SPRITE_K;
  return { left: r.left + (r.width - w) / 2, top: r.top + (r.height - h) / 2, width: w, height: h };
}
function spriteArtHTML(cardEl) {
  const img = cardEl.querySelector(".c-art > .c-img");
  if (img && img.getAttribute("src")) return `<img class="sp-art" src="${img.getAttribute("src")}" alt="" draggable="false">`;
  const g = cardEl.querySelector(".c-art > svg");
  return g ? g.outerHTML : "";
}
function makeSprite(cardEl, uid) {
  const ar = spriteBox(cardEl);
  if (!ar) return null;
  const sp = document.createElement("div");
  sp.className = "sprite";
  sp.style.cssText = `left:${ar.left}px;top:${ar.top}px;width:${ar.width}px;height:${ar.height}px`;
  sp.style.setProperty("--el", elColor(cardEl));
  sp.innerHTML = spriteArtHTML(cardEl);
  fxLayer().appendChild(sp);
  return { el: sp, r: ar };
}
function setCharOut(uid, on) {
  if (on) FX.charOut.add(uid); else FX.charOut.delete(uid);
  const el = uidEl(uid); if (el) el.classList.toggle("char-out", on);
}
function clearSprite() {
  if (FX.sprite) { FX.sprite.el.remove(); setCharOut(FX.sprite.uid, false); FX.sprite = null; }
}
function strikeOut(actUid, tgt, dur, kind) {
  clearSprite();
  const a = uidEl(actUid), t = targetEl(tgt);
  if (!a || !t) return;
  const s = makeSprite(a, actUid); if (!s) return;
  setCharOut(actUid, true);
  a.animate([{ scale: "1" }, { scale: "1.06" }, { scale: "1" }], { duration: dur, easing: "ease-out" });
  const tr = t.getBoundingClientRect(), from = ctrOf(s.r), to = ctrOf(tr);
  const stop = 0.86, dx = (to.x - from.x) * stop, dy = (to.y - from.y) * stop;
  const dir = dx >= 0 ? 1 : -1;
  const an = s.el.animate([
    { translate: "0px 0px", scale: "1", rotate: "0deg" },
    { offset: 0.28, translate: `${-dx * 0.06}px ${-dy * 0.06 - 26}px`, scale: "1.4", rotate: `${-6 * dir}deg` },
    { offset: 0.7, translate: `${dx * 0.62}px ${dy * 0.62 - Math.min(90, Math.abs(dx) * 0.25 + 30)}px`, scale: "1.85", rotate: `${4 * dir}deg` },
    { translate: `${dx}px ${dy}px`, scale: "2", rotate: `${8 * dir}deg` }
  ], { duration: dur * 0.95, easing: "cubic-bezier(.45,0,.6,1)", fill: "forwards" });
  trail(s.el, dur);
  setTimeout(() => atkSfx(actUid, "out", 0.8, kind), dur * (kind === "shot" ? 0.12 : 0.3));
  if (typeof IMPACT !== "undefined") { const L = Math.hypot(dx, dy) || 1; setTimeout(() => IMPACT.launch(a, { x: dx / L, y: dy / L }), dur * 0.22); }   // v3.14 발밑 먼지 + 묵직한 휙   // v3.7.1 휘두름 · 총성 · 마법 차오름
  FX.sprite = { el: s.el, uid: actUid, dx, dy, dir, an };
}
/* v1.6.2 [투척]: 공격하러 나가는 순간 같은 유닛에서 던진 것이 날아간다. 맞선 유닛과 같으면 그 유닛에게 */
function throwShot(actUid, tgt, dur) {
  const a = uidEl(actUid), t = uidEl(tgt), layer = fxLayer();
  if (!a || !t || !layer) return;
  const from = ctrOf(a.getBoundingClientRect()), to = ctrOf(t.getBoundingClientRect());
  const b = document.createElement("div");
  b.className = "throw-shot";
  b.style.left = from.x + "px"; b.style.top = from.y + "px";
  layer.appendChild(b);
  const dx = to.x - from.x, dy = to.y - from.y, arc = -Math.min(120, Math.abs(dx) * 0.3 + 40);
  b.animate([
    { translate: "0px 0px", rotate: "0deg", scale: "0.6" },
    { offset: 0.5, translate: `${dx * 0.5}px ${dy * 0.5 + arc}px`, rotate: "360deg", scale: "1.2" },
    { translate: `${dx}px ${dy}px`, rotate: "720deg", scale: "1" }
  ], { duration: dur * 0.9, easing: "cubic-bezier(.4,0,.7,1)", fill: "forwards" });
  setTimeout(() => b.remove(), dur * 0.9 + 60);
}
function throwHit(tgt, actUid) {
  const t = uidEl(tgt); if (!t) return;
  sfx("throw", 0.8);   // v3.7.1 던진 것이 꽂힘 (2026-11-15 공용 [투척] 소리)
  const r = t.getBoundingClientRect(), c = ctrOf(r);
  burst(c.x, c.y, "hit", Math.max(100, r.width * 1.6));
  shakeEl(t, 8);
  if (typeof IMPACT !== "undefined") IMPACT.strike(uidEl(actUid), t, Object.assign({ light: true }, impInfo(tgt)));   // v3.13
}
/* 2026-11-24 [사격] 총 쏘기 (연출 고사양 "rich"에서만 — html.fx-high): 유닛이 몸으로 뛰어드는 대신, 쏘는 카드 위에 흐릿한 총이 떠올라
   대상 카드를 겨누고 쏜다(반동 · 총구 불꽃 · 탄 궤적). 맞는 수(hit)는 gunHit — 대상 카드에 불꽃 · 흔들림. 중간 · 저사양 · 폰은 예전 그대로 */
const fxRich = () => document.documentElement.classList.contains("fx-high") && !document.documentElement.classList.contains("mobile");
const GUN_SVG = '<svg viewBox="0 0 120 60" aria-hidden="true"><defs><linearGradient id="gunMetal" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5b6575"/><stop offset=".45" stop-color="#2a313c"/><stop offset="1" stop-color="#11151b"/></linearGradient></defs><g fill="url(#gunMetal)" stroke="var(--el,#ffd27a)" stroke-width="1.6" stroke-linejoin="round"><path d="M14 9h94l5 4v10H14z"/><path d="M103 5h6v4h-6zM18 6h7v3h-7z"/><path d="M28 23h58v6H60c0 9-5 13-13 13l-6 16H20l8-27z"/><path d="M60 29c1 8 7 11 16 9v-9" fill="none"/></g><path d="M20 13h84" stroke="#cfd8e6" stroke-width="1.2" opacity=".55"/></svg>';
function gunShot(actUid, tgt, dur, kind) {
  const a = uidEl(actUid), t = targetEl(tgt), layer = fxLayer();
  if (!a || !t || !layer) return;
  const ar = a.getBoundingClientRect(), from = ctrOf(ar), to = ctrOf(t.getBoundingClientRect());
  const L0 = Math.hypot(to.x - from.x, to.y - from.y) || 1;
  const art = typeof FXArt !== "undefined" ? FXArt.weapon(actUid, Math.max(110, ar.width * 1.05)) : null;   // 2026-11-24 깃발의 무기 그림(img/fx/FX-W-*) — 아직 안 불러졌으면 SVG 권총
  const off0 = ar.height * (art ? 0.6 : 0.34);   // 무기 그림은 카드 밖(대상 쪽)으로 더 나가 뜬다 — 카드 그림과 겹쳐 묻히지 않게
  from.x += (to.x - from.x) / L0 * off0; from.y += (to.y - from.y) / L0 * off0;   // 총은 카드 가장자리(대상 쪽)에 뜬다 — 그림 한가운데를 가리지 않게
  const dx = to.x - from.x, dy = to.y - from.y, L = Math.hypot(dx, dy) || 1, ux = dx / L, uy = dy / L;
  const ang = Math.atan2(dy, dx) * 180 / Math.PI, flip = Math.abs(ang) > 90 ? -1 : 1;
  let w = Math.max(96, ar.width * 0.9), half = w * 0.45, muzzle = true;
  const g = document.createElement("div");
  if (art) {
    w = art.w; half = art.half; muzzle = art.muzzle;
    g.className = "gun-ghost gun-art";
    g.style.cssText = `left:${from.x - w / 2}px;top:${from.y - art.h / 2}px;width:${w}px;height:${art.h}px;--el:${elColor(a)};rotate:${ang.toFixed(1)}deg`;
    const box = document.createElement("div"); box.style.transform = `scaleY(${flip})`; box.appendChild(art.el); g.appendChild(box);
  } else {
    g.className = "gun-ghost";
    g.style.cssText = `left:${from.x - w / 2}px;top:${from.y - w * 0.25}px;width:${w}px;--el:${elColor(a)};rotate:${ang.toFixed(1)}deg`;   // 총 그림 120×60 → 높이 0.5w, 가운데가 쏘는 카드 위
    g.innerHTML = `<div style="transform:scaleY(${flip})">${GUN_SVG}</div>`;
  }
  layer.appendChild(g);
  const fireAt = 0.5;   // 겨누고(0~50%) 쏘고 반동, 남은 시간에 궤적이 대상에 닿는다
  g.animate([
    { opacity: 0, scale: "0.7", translate: "0px 0px" },
    { offset: 0.3, opacity: 0.85, scale: "1", translate: "0px 0px" },
    { offset: fireAt, opacity: 0.88, scale: "1", translate: "0px 0px" },
    { offset: fireAt + 0.06, opacity: 0.95, scale: "1.04", translate: `${-ux * 16}px ${-uy * 16}px` },
    { offset: 0.8, opacity: 0.75, scale: "1", translate: `${-ux * 4}px ${-uy * 4}px` },
    { opacity: 0, scale: "0.96", translate: "0px 0px" }
  ], { duration: dur * 1.5, easing: "ease-out", fill: "forwards" });
  setTimeout(() => g.remove(), dur * 1.5 + 60);
  setTimeout(() => {
    const mx = from.x + ux * half, my = from.y + uy * half, rest = Math.max(1, L - half);   // 총구(그림 오른쪽 끝)
    const fl = document.createElement("div");
    fl.className = "gun-flash"; fl.style.cssText = `left:${mx}px;top:${my}px;rotate:${ang.toFixed(1)}deg`;
    if (muzzle) layer.appendChild(fl);   // 활 · 쇠뇌는 총구 불꽃 없이 궤적만
    if (muzzle) fl.animate([{ opacity: 1, scale: "0.5 0.8" }, { offset: 0.3, opacity: 1, scale: "1.5 1.2" }, { opacity: 0, scale: "1.9 0.5" }], { duration: 240, easing: "ease-out", fill: "forwards" }).onfinish = () => fl.remove();   // 총구 불꽃
    const tr = document.createElement("div");
    tr.className = "gun-tracer"; tr.style.cssText = `left:${mx}px;top:${my}px;width:${rest}px;rotate:${ang.toFixed(1)}deg`;
    layer.appendChild(tr);
    tr.animate([{ scale: "0 1", opacity: 1 }, { offset: 0.55, scale: "1 1", opacity: 1 }, { scale: "1 0.3", opacity: 0, translate: `${ux * rest * 0.2}px ${uy * rest * 0.2}px` }], { duration: Math.max(140, dur * 0.42), easing: "cubic-bezier(.2,.7,.3,1)", fill: "forwards" }).onfinish = () => tr.remove();
    atkSfx(actUid, "out", 0.8, kind);
  }, dur * fireAt);
}
function gunHit(actUid, tgt, dur, kind) {
  const t = targetEl(tgt); if (!t) return;
  const r = t.getBoundingClientRect(), c = ctrOf(r), col = elColor(uidEl(actUid));
  burst(c.x, c.y, "hit", Math.max(110, r.width * 1.7), col);
  shakeEl(t, 9);
  atkSfx(actUid, "hit", 1, kind);
  setTimeout(() => cardSfx(tgt, "def", 0.75), 70); abilSfx(actUid, tgt, false);
  if (typeof IMPACT !== "undefined") IMPACT.strike(uidEl(actUid), t, Object.assign({ col, light: true }, impInfo(tgt)));
  if (typeof FXArt !== "undefined") FXArt.gunHitArt(actUid, t);   // 2026-11-24 깃발의 타격 그림(img/fx/FX-H-*)
}
function strikeHit(actUid, tgt, dur, kind) {
  const t = targetEl(tgt);
  let s = FX.sprite;
  if (!s || s.uid !== actUid) { strikeOut(actUid, tgt, 1, kind); s = FX.sprite; if (s) s.an.finish(); }
  if (!t) { clearSprite(); return; }
  const tr = t.getBoundingClientRect(), c = ctrOf(tr);
  const col = s ? s.el.style.getPropertyValue("--el") : "#ff6a4d";
  const isLife = typeof tgt !== "number";
  slash(c.x, c.y, Math.max(140, tr.width * 1.5), col);
  burst(c.x, c.y, "hit", Math.max(120, tr.width * 2));
  const hitEl = isLife ? ($("#pinfo" + String(tgt).replace("life", "")) || t) : t;
  shakeEl(hitEl, isLife ? 14 : 10);
  atkSfx(actUid, "hit", isLife ? 1.1 : 1, kind);   // v3.7.1 공격 종류에 맞는 소리 (2026-11-15 친 카드의 공격 소리)
  if (isLife) sfx("hitBig", 0.7);
  else { setTimeout(() => cardSfx(tgt, "def", 0.75), 70); abilSfx(actUid, tgt, false); }   // 2026-11-15 맞은 카드의 방어 소리 · [마력 공격]
  // v3.14 타격감: 번쩍 · 밀려남 · 충격파 · 트라우마 흔들림 · 바닥 소리. 히트 스톱 길이는 세기(피해 · 쓰러짐 · 치명)를 따른다
  const hs = typeof IMPACT !== "undefined" ? IMPACT.strike(uidEl(actUid), hitEl, Object.assign({ col, life: isLife, foeLife: isLife && hitEl.classList.contains("pv-top") }, impInfo(tgt))) : (shakeScreen(isLife ? 14 : 6), FT.hitStop * kSpeed());
  if (!s) return;
  s.an.cancel();
  // 맞는 순간 아주 잠깐 멈칫(히트 스톱): 캐릭터를 맞은 자리에 붙잡아 두었다가 튕겨 나간다
  s.el.style.translate = `${s.dx}px ${s.dy}px`; s.el.style.scale = "2.15"; s.el.style.rotate = `${8 * s.dir}deg`;
  const home = spriteBox(uidEl(actUid));
  const base = { left: parseFloat(s.el.style.left), top: parseFloat(s.el.style.top) };
  const back = home ? [home.left - base.left, home.top - base.top] : [0, 0];
  const ret = s.el.animate([
    { translate: `${s.dx}px ${s.dy}px`, scale: "2", rotate: `${8 * s.dir}deg` },
    { offset: 0.16, translate: `${s.dx + 14 * s.dir}px ${s.dy + 16}px`, scale: "2.35", rotate: `${-12 * s.dir}deg` },
    { offset: 0.34, translate: `${s.dx * 0.94}px ${s.dy * 0.94}px`, scale: "1.8", rotate: "0deg" },
    { offset: 0.7, translate: `${(s.dx + back[0]) * 0.4}px ${(s.dy + back[1]) * 0.4 - 50}px`, scale: "1.35", rotate: `${-4 * s.dir}deg` },
    { translate: `${back[0]}px ${back[1]}px`, scale: "1", rotate: "0deg", opacity: 0.9 }
  ], { duration: Math.max(dur * 1.05, 380 * kSpeed()), delay: hs, easing: "cubic-bezier(.3,.6,.3,1)", fill: "forwards" });
  // v3.14 멈춰 있는 동안 캐릭터가 맞은 자리에서 부르르 떤다
  if (hs > 40 && !RM()) s.el.animate([{ translate: "0px 0px" }, { translate: "3px -2px" }, { translate: "-3px 2px" }, { translate: "2px 1px" }, { translate: "0px 0px" }], { duration: hs, composite: "add" });
  setTimeout(() => trail(s.el, dur), hs);
  const mine = s; FX.sprite = null;
  ret.onfinish = () => { mine.el.remove(); setCharOut(mine.uid, false); };
}
function counterStrike(defUid, atkUid, dur) {
  const d = uidEl(defUid), a = uidEl(atkUid);
  if (!d || !a) return;
  const s = makeSprite(d, defUid); if (!s) return;
  setCharOut(defUid, true);
  const info = impInfo(atkUid);   // v3.13
  const ar = a.getBoundingClientRect(), from = ctrOf(s.r), to = ctrOf(ar);
  const dx = (to.x - from.x) * 0.84, dy = (to.y - from.y) * 0.84, dir = dx >= 0 ? 1 : -1;
  const an = s.el.animate([
    { translate: "0px 0px", scale: "1", rotate: "0deg" },
    { offset: 0.38, translate: `${dx}px ${dy}px`, scale: "1.85", rotate: `${8 * dir}deg` },
    { offset: 0.52, translate: `${dx + 10 * dir}px ${dy + 12}px`, scale: "2.15", rotate: `${-12 * dir}deg` },
    { translate: "0px 0px", scale: "1", rotate: "0deg", opacity: 0.9 }
  ], { duration: dur * 1.15, easing: "cubic-bezier(.35,.1,.3,1)", fill: "forwards" });
  trail(s.el, dur);
  setTimeout(() => {
    const a2 = uidEl(atkUid); if (!a2) return;
    const r = a2.getBoundingClientRect(), c = ctrOf(r);
    slash(c.x, c.y, Math.max(120, r.width * 1.3), s.el.style.getPropertyValue("--el"));
    burst(c.x, c.y, "hit", r.width * 1.6);
    shakeEl(a2, 8);
    atkSfx(defUid, "hit", 0.85);   // v3.7.1 반격도 반격하는 유닛의 공격 종류로
    setTimeout(() => cardSfx(atkUid, "def", 0.65), 70);   // 2026-11-15 반격 맞은 카드의 방어 소리
    abilSfx(defUid, atkUid, true);   // 2026-11-15 [방패 반격] · [마력 공격] (반격)
    if (typeof IMPACT !== "undefined") {   // v3.14 반격도 맞는 순간 멈칫(히트 스톱) · 번쩍 · 밀려남
      const hs = IMPACT.strike(uidEl(defUid), a2, Object.assign({ col: s.el.style.getPropertyValue("--el") }, info));
      if (hs > 30 && an.playState === "running") { an.pause(); setTimeout(() => { if (an.playState === "paused") an.play(); }, hs); }
    }
  }, dur * 0.45);
  an.onfinish = () => { s.el.remove(); setCharOut(defUid, false); };
}
function revealFx(uid, dur) {
  const el = uidEl(uid); if (!el) return;
  el.classList.add("flying");
  /* 2026-11-21 다시 짬. 예전: 앞면인 카드를 갑자기 180° 돌려 놓고 되돌렸다 — 처음 한동안 앞면이 거울처럼 뒤집혀 보였다.
     이제: ① 숨을 고르듯 살짝 움츠렸다가(6%) ② 한 바퀴 돌며 떠오른다 — 등을 보이는 동안(90° ~ 270°)은 진짜 카드 뒷면(.rv-back)이 보인다
     ③ 살짝 넘쳤다가(1.53배) 1.5배로 멈추고, 그 순간 원소색 고리가 퍼지며 카드 위로 빛이 한 번 스친다(.rv-sheen) ④ 읽을 틈 ⑤ 제자리로.
     등을 보이는 구간은 키프레임 경계(T90 · T270)에 딱 맞춰 뒷면을 켜고 끈다 */
  const T0 = 0.06, T90 = 0.12, T270 = 0.215, T360 = 0.3, TSET = 0.37, THOLD = 0.8;
  const host = el.closest(".slot");
  if (host) host.style.perspective = Math.round(el.getBoundingClientRect().width * 7) + "px";   // 도는 동안만 원근 — 납작한 종이가 아니라 두께 있는 카드처럼
  const back = document.createElement("div"); back.className = "card-back field-back rv-back";
  const sheen = document.createElement("i"); sheen.className = "rv-sheen";
  el.append(back, sheen);
  back.animate([{ opacity: 0 }, { opacity: 0, offset: T90 - 0.0001 }, { opacity: 1, offset: T90 }, { opacity: 1, offset: T270 }, { opacity: 0, offset: T270 + 0.0001 }, { opacity: 0 }], { duration: dur, fill: "both" });
  sheen.animate([{ backgroundPosition: "130% 0", opacity: 0 }, { backgroundPosition: "130% 0", opacity: 0, offset: T360 - 0.02 }, { backgroundPosition: "115% 0", opacity: 1, offset: T360 }, { backgroundPosition: "-45% 0", opacity: 1, offset: T360 + 0.2 }, { backgroundPosition: "-45% 0", opacity: 0, offset: T360 + 0.24 }, { backgroundPosition: "-45% 0", opacity: 0 }], { duration: dur, fill: "both" });
  const done = () => { el.classList.remove("flying"); back.remove(); sheen.remove(); if (host) host.style.removeProperty("perspective"); };
  const an = el.animate([
    { rotate: "y 0deg", scale: "1", easing: "cubic-bezier(.4,0,.6,1)" },
    { offset: T0, rotate: "y 0deg", scale: "0.955", easing: "cubic-bezier(.5,0,.9,.6)" },
    { offset: T90, rotate: "y 90deg", scale: "1.12", easing: "linear" },
    { offset: T270, rotate: "y 270deg", scale: "1.4", easing: "cubic-bezier(.1,.6,.3,1)" },
    { offset: T360, rotate: "y 360deg", scale: "1.53", easing: "ease-out" },
    { offset: TSET, rotate: "y 360deg", scale: "1.5", easing: "linear" },
    { offset: THOLD, rotate: "y 360deg", scale: "1.5", easing: "cubic-bezier(.5,0,.25,1)" },
    { rotate: "y 360deg", scale: "1" }
  ], { duration: dur });
  an.onfinish = done; an.oncancel = done;
  const r = el.getBoundingClientRect(), c = ctrOf(r);
  setTimeout(() => burst(c.x, c.y, "spell", r.width * 3, elColor(el)), dur * (T360 - 0.02));
}
/* 마법 이름 띠: 마법이 뒤집히는 순간 화면 가운데 위에 이름이 떠서, 효과(숫자)가 뜨는 동안 머문다.
   길이 = 뒤집기 + 효과 한 수. 배속을 따른다 */
function spellTitle(uid, ms) {
  const layer = fxLayer(); if (!layer || RM()) return;
  const el = uidEl(uid), nm = el && el.querySelector(".c-name"); if (!nm) return;
  if (FX.spellTitle) FX.spellTitle.remove();
  const t = document.createElement("div");
  t.className = "spell-title";
  t.style.setProperty("--el", elColor(el));
  t.innerHTML = `<small>마법 발동</small><b>${esc(nm.textContent.replace("★", "").trim())}</b>`;
  layer.appendChild(t); FX.spellTitle = t;
  const an = t.animate([
    { opacity: 0, transform: "translate(-50%, -40%) scale(.92)", filter: "blur(6px)" },
    { opacity: 1, transform: "translate(-50%, -50%) scale(1)", filter: "blur(0)", offset: 0.14 },
    { opacity: 1, transform: "translate(-50%, -50%) scale(1)", filter: "blur(0)", offset: 0.84 },
    { opacity: 0, transform: "translate(-50%, -56%) scale(1.02)", filter: "blur(4px)" }
  ], { duration: Math.max(900, ms), easing: "ease-out", fill: "forwards" });
  an.onfinish = () => { t.remove(); if (FX.spellTitle === t) FX.spellTitle = null; };
}
/* 2026-11-30 공격 · 반격 · 마법 = 그 카드 깃발의 문장(사용자 — 예전: 띠 위로 옆에서 미끄러져 지나감 · 마법은 카드의 코드 문양).
   문장이 화면 가운데에서 확 튀어나와(쾅) 잠깐 머물고, 커지면서 사라진다. 뒤에는 깃발 색의 둥근 빛(가산 합성).
   움직임은 transform · opacity 뿐, 필터 없음. 반격은 기울기가 반대. 깃발 문장 그림이 없으면 false → 예전 카드 그림 */
/* 2026-11-30 마법 발동 · 공격 · 반격 그림(깃발 문장 · 없으면 카드 그림)은 화면 가운데가 아니라 가운데 띠(단계 · 안내 글 · "상대 준비 중" 줄)에서 떠오른다(사용자) */
function atMidbar(a) {
  const mb = document.querySelector("#board .midbar"), r = mb && mb.getBoundingClientRect();
  if (r && r.height) { a.style.left = (r.left + r.width / 2) + "px"; a.style.top = (r.top + r.height / 2) + "px"; }
}
const FLAG_CUT_ALPHA = 0.5;   // 2026-12-01 공격 · 반격 깃발 문장의 가장 진한 때(1 = 예전)
function flagCutIn(uid, kind, ms) {
  const it = G && G.reg ? G.reg[uid] : null, c = it ? CARDS[it.id] : null;
  const src = c && flagArt("emblem", c.group); if (!src) return false;
  const layer = fxLayer();
  if (FX.arena) { FX.arena.remove(); FX.arena = null; }
  const el = uidEl(uid), dir = kind === "counter" ? -1 : 1, gr = GROUPS[c.group];
  const a = document.createElement("div");
  a.className = "arena-cut " + kind;
  a.style.setProperty("--el", elColor(el));
  if (gr && gr.color) a.style.setProperty("--gc", gr.color);
  a.innerHTML = `<i class="ac-glow"></i><img class="ac-emb" src="${esc(src)}" alt="" draggable="false">`;
  atMidbar(a);
  layer.appendChild(a); FX.arena = a;
  ms = Math.max(700, Math.min(ms, 1400));
  const glow = a.querySelector(".ac-glow"), emb = a.querySelector(".ac-emb");
  const o = { duration: ms, fill: "forwards" };
  /* 2026-12-01 공격 · 반격의 문장은 더 흐리게(사용자): 진하기 FLAG_CUT_ALPHA 배. 마법 발동은 그대로 */
  const q = kind === "spell" ? 1 : FLAG_CUT_ALPHA;
  glow.animate([
    { opacity: 0, transform: "scale(.5)" },
    { opacity: q, transform: "scale(1)", offset: 0.1 },
    { opacity: 0.55 * q, transform: "scale(1.1)", offset: 0.55 },
    { opacity: 0, transform: "scale(1.6)" }
  ], Object.assign({ easing: "ease-out" }, o));
  const an = emb.animate([
    { opacity: 0, transform: `scale(.55) rotate(${-8 * dir}deg)`, easing: "cubic-bezier(.2,.9,.3,1.25)" },
    { opacity: q, transform: "scale(1.08) rotate(0deg)", offset: 0.12 },
    { opacity: q, transform: "scale(1) rotate(0deg)", offset: 0.24 },
    { opacity: 0.95 * q, transform: "scale(1.04) rotate(0deg)", offset: 0.58, easing: "cubic-bezier(.5,0,.8,.6)" },
    { opacity: 0, transform: `scale(1.35) rotate(${3 * dir}deg)` }
  ], o);
  an.onfinish = () => { a.remove(); if (FX.arena === a) FX.arena = null; };
  return true;
}
/* 전장을 지배하는 일러스트: 공격·반격·마법 발동 때 그 카드의 그림이 가운데 띠(atMidbar)에 크게,
   흐리게 떠올랐다가(페이드 인) 사라진다(페이드 아웃) */
function arenaArt(uid, kind, ms) {
  const layer = fxLayer(); if (!layer || RM()) return;
  if (flagCutIn(uid, kind || "attack", ms)) return;   // 2026-11-30 마법도 깃발 문장
  const el = uidEl(uid), art = el && el.querySelector(".c-art > svg"); if (!art) return;
  if (FX.arena) { FX.arena.remove(); FX.arena = null; }
  const a = document.createElement("div");
  a.className = "arena-art " + (kind || "");
  a.style.setProperty("--el", elColor(el));
  a.innerHTML = art.outerHTML;
  atMidbar(a);
  layer.appendChild(a); FX.arena = a;
  ms = Math.max(700, ms);
  const dir = kind === "counter" ? -1 : 1;
  if (fxLite()) {   // v3.17 가볍게: 흐림 필터 없이 투명도 · 크기만 (큰 그림에 흐림을 매 프레임 다시 걸던 것이 공격 연출에서 가장 무거웠다)
    a.animate([
      { opacity: 0, transform: `translate(-50%, -50%) scale(.7) rotate(${-6 * dir}deg)` },
      { opacity: 0.3, transform: "translate(-50%, -50%) scale(1) rotate(0deg)", offset: 0.3 },
      { opacity: 0.26, transform: "translate(-50%, -50%) scale(1.05) rotate(0deg)", offset: 0.72 },
      { opacity: 0, transform: `translate(-50%, -50%) scale(1.18) rotate(${4 * dir}deg)` }
    ], { duration: ms, easing: "ease-in-out", fill: "forwards" }).onfinish = () => { a.remove(); if (FX.arena === a) FX.arena = null; };
    return;
  }
  const an = a.animate([
    { opacity: 0, transform: `translate(-50%, -50%) scale(.6) rotate(${-6 * dir}deg)`, filter: "blur(18px)" },
    { opacity: 0.42, transform: "translate(-50%, -50%) scale(1) rotate(0deg)", filter: "blur(3px)", offset: 0.3 },
    { opacity: 0.36, transform: "translate(-50%, -50%) scale(1.06) rotate(0deg)", filter: "blur(4px)", offset: 0.72 },
    { opacity: 0, transform: `translate(-50%, -50%) scale(1.25) rotate(${4 * dir}deg)`, filter: "blur(22px)" }
  ], { duration: ms, easing: "ease-in-out", fill: "forwards" });
  an.onfinish = () => { a.remove(); if (FX.arena === a) FX.arena = null; };
}
/* v1.5 소환: 카드가 전장 위(소환 영역)에 나타나 칸으로 내려앉는다 */
/* ---------- v3.9.10 저주 발동 (핸드에서 걸린 저주가 전장에 오를 때 드러난다) ----------
   「손끝 저주」 · 「저주 전염」(HAND_OPS.handMod)이 건 변화(it.mod)는 카드에 이 판 내내 남는다.
   그 카드를 전장에 올리면 처음엔 카드에 적힌 값으로 내려앉고, 이어서
   ① 위에서 어둠이 내려앉고 어둠 고리가 조여든다(SpellFX.hex) ② 카드 위에 마법 이름이 한 글자씩 떠올랐다 흩어진다(curseTitle)
   ③ 바뀌는 스탯 숫자가 1씩 깨져 떨어져 나간다(chipNum, ♥−2 수치는 코인 수치와 같은 모양) ④ 바뀐 값(빨강)으로 남는다.
   기다리는 동안의 값은 FX.curse(uid → {rem}) — fieldCardHTML이 rem만큼 되돌려 그린다. 움직임 줄이기 · 배속 0 · headless면 연출 없이 바로 */
const CURSE_GLYPH = { a: "⚔", d: "⛨", h: "♥" };
function queueCurse(it) {
  if (!it.mod || !G || G.cfg.headless || G.speed === 0 || RM()) return;
  const rem = {}; for (const k of ["a", "d", "h"]) if (it.mod[k]) rem[k] = it.mod[k];
  if (!Object.keys(rem).length) return;
  FX.curse = FX.curse || new Map();
  FX.curse.set(it.uid, { rem, started: false });
  setTimeout(() => curseFx(it.uid), (FT.place * RISE_K + 900) * kSpeed());   // 내려앉는 연출(animFrom rise · slam)이 없거나 끊겼을 때를 위한 대비
}
function curseFx(uid) {
  const q = FX.curse, e = q && q.get(uid); if (!e || e.started) return;
  e.started = true;
  const done = () => { if (q.get(uid) === e) { q.delete(uid); if (G) render(); } };
  const el = uidEl(uid), it = G && G.reg[uid];
  if (!el || !it || !G || G.speed === 0 || RM() || !it.t || !it.t.alive) { done(); return; }
  const k = kSpeed();
  const names = [...new Set((it.modBy || []).map(m => m.src).filter(Boolean))];
  const keys = ["h", "a", "d"].filter(s => e.rem[s]);
  const sub = keys.map(s => CURSE_GLYPH[s] + " " + sgnNum(e.rem[s])).join("  ");
  if (typeof SpellFX !== "undefined" && SpellFX.hex) SpellFX.hex(el);
  curseTitle(el, names.length ? names.join(" · ") : "저주", sub, 2300 * k);
  const own = G.players.find(p => p.field.includes(it));
  log(`${own ? own.name + ": " : ""}「${names.join(" · ") || "저주"}」 발동 — ${C(it).name} ${keys.map(s => STAT_KO[s] + sgnNum(e.rem[s])).join(" ")} (핸드에서 걸린 저주)`, "spell");
  let t = 760 * k;
  for (const s of keys) {
    const n = Math.abs(e.rem[s]), step = e.rem[s] < 0 ? 1 : -1;
    setTimeout(() => floatAt(uid, CURSE_GLYPH[s] + sgnNum(e.rem[s]), "cpop " + (e.rem[s] < 0 ? "down" : "up")), t);
    for (let i = 1; i <= n; i++) setTimeout(() => {
      if (q.get(uid) !== e) return;
      e.rem[s] += step;
      const card = uidEl(uid), st = card && card.querySelector(".st-" + s), b = st && st.querySelector("b");
      if (!b || !it.t) return;
      const old = b.textContent, val = (s === "h" ? Math.max(0, hpLeft(it)) : it.t[s]) - e.rem[s];
      b.textContent = val;
      st.classList.remove("up", "down", "hurt"); st.classList.add(step > 0 ? "down" : "up");
      chipNum(st, b, old, step > 0);
    }, t + (i * 380 - 80) * k);
    t += (n * 380 + 300) * k;
  }
  setTimeout(done, t + 380 * k);
}
/* 카드 위에 저주 이름이 어둠 속에서 한 글자씩 떠올랐다가, 위로 흩어지며 사라진다 */
function curseTitle(el, name, sub, ms) {
  const layer = fxLayer(); if (!layer) return;
  const r = el.getBoundingClientRect();
  const t = document.createElement("div");
  t.className = "curse-title";
  t.style.left = (r.left + r.width / 2) + "px";
  t.style.top = (r.top + r.height * 0.3) + "px";
  t.style.setProperty("--k", kSpeed());
  t.style.setProperty("--fs", Math.max(18, Math.min(32, r.width * 0.18)) + "px");
  t.innerHTML = `<small>저주 발동</small><b>${[...("「" + name + "」")].map((ch, i) => `<i style="--i:${i}">${ch === " " ? "&nbsp;" : esc(ch)}</i>`).join("")}</b><em>${statGlyphs(sub)}</em>`;
  layer.appendChild(t);
  const an = t.animate([
    { opacity: 0, transform: "translate(-50%, -40%) scale(.9)", filter: "blur(8px)" },
    { opacity: 1, transform: "translate(-50%, -50%) scale(1)", filter: "blur(0)", offset: 0.16 },
    { opacity: 1, transform: "translate(-50%, -53%) scale(1)", filter: "blur(0)", offset: 0.76 },
    { opacity: 0, transform: "translate(-50%, -78%) scale(1.06)", filter: "blur(7px)" }
  ], { duration: ms, easing: "ease-out", fill: "forwards" });
  an.onfinish = () => t.remove();
  setTimeout(() => t.remove(), ms + 600);
}
/* 숫자가 1 깨질 때: 옛 숫자가 위아래 두 조각으로 갈라져 떨어지고, 칸이 흔들리며 새 숫자가 붉게 번쩍인다 */
function chipNum(st, b, old, down) {
  const layer = fxLayer(); if (!layer) return;
  const k = kSpeed(), r = b.getBoundingClientRect(), cs = getComputedStyle(b);
  if (down) for (const i of [0, 1]) {
    const f = document.createElement("span");
    f.className = "curse-chip";
    f.textContent = old;
    Object.assign(f.style, { left: r.left + "px", top: r.top + "px", width: r.width + "px", height: r.height + "px", fontSize: cs.fontSize, fontFamily: cs.fontFamily, lineHeight: r.height + "px", clipPath: i ? "polygon(0 52%, 100% 38%, 100% 100%, 0 100%)" : "polygon(0 0, 100% 0, 100% 38%, 0 52%)" });
    layer.appendChild(f);
    const dx = (i ? 1 : -1) * (8 + Math.random() * 10), dy = i ? 46 : 22, rot = (i ? 1 : -1) * (28 + Math.random() * 24);
    f.animate([
      { transform: "scale(1.7)", opacity: 1, filter: "brightness(1.8)" },
      { offset: 0.22, transform: `translate(${dx * 0.35}px, -7px) rotate(${rot * 0.25}deg) scale(1.5)`, opacity: 1, filter: "brightness(1.2)" },
      { transform: `translate(${dx}px, ${dy}px) rotate(${rot}deg)`, opacity: 0, filter: "blur(1.5px)" }
    ], { duration: 700 * k, easing: "cubic-bezier(.3,.1,.65,1)", fill: "forwards" }).onfinish = () => f.remove();
    setTimeout(() => f.remove(), 700 * k + 400);
  }
  const col = down ? "#ff4b3e" : "#a6f04a";
  st.animate([
    { scale: "1", translate: "0 0", filter: "none" },
    { offset: 0.18, scale: "1.8", translate: "-2px 0", filter: `drop-shadow(0 0 8px ${col}) brightness(1.5)` },
    { offset: 0.36, scale: "1.65", translate: "2px 0" },
    { offset: 0.54, scale: "1.5", translate: "-1px 0" },
    { scale: "1", translate: "0 0", filter: "none" }
  ], { duration: 520 * k, easing: "ease-out" });
  sfx(down ? "hit" : "sp_buff", 0.45);
}
function conjureFx(uid, dur, pyreP) {
  const el = uidEl(uid); if (!el) return;
  const r = el.getBoundingClientRect();
  const pyre = pyreP != null ? $("#burn" + pyreP) : null;
  if (pyre) { pyreRiseFx(el, r, pyre, dur); return; }
  sfx("summon", 0.85);
  el.classList.add("flying");
  el.animate([
    { translate: `0px ${-r.height * 0.9}px`, scale: "1.12", opacity: 0, filter: "blur(10px) brightness(2)" },
    { offset: 0.38, translate: `0px ${-r.height * 0.75}px`, scale: "1.12", opacity: 1, filter: "blur(0) brightness(1.5)" },
    { offset: 0.8, translate: "0px 0px", scale: "1", opacity: 1, filter: "brightness(1.2)" },
    { translate: "0px 0px", scale: "1", opacity: 1, filter: "none" }
  ], { duration: dur, easing: "cubic-bezier(.4,.1,.3,1)" }).onfinish = () => el.classList.remove("flying");
  const c = ctrOf(r);
  setTimeout(() => burst(c.x, c.y, "spell", r.width * 1.6), dur * 0.8);
  if (el.matches(".card:not(.type-unit)")) spellTitle(uid, dur * 1.9);
}
/* v3.57.2 소각장에서 되살아남(새벽의 부활): 재가 된 카드가 그 편의 소각장(성화대)에서 불꽃과 함께 떠올라 빈 칸으로 날아가 앉는다.
   상대가 쓰면 상대 소각장에서. 핸드 · 하늘에서 떨어지는 보통 소환(conjure)과 다르게 보이도록 */
function pyreRiseFx(el, r, pyre, dur) {
  const tr = pyre.getBoundingClientRect(), a = ctrOf(tr), b = ctrOf(r);
  const dx = a.x - b.x, dy = a.y - b.y, sc = Math.max(0.35, Math.min(1, tr.width / r.width * 0.8));
  const lift = Math.max(40, r.height * 0.45) * (dy > 0 ? 1 : -1);   // 날아가는 길이 살짝 휘게: 소각장 쪽에서 위로 솟았다가
  const ash = "grayscale(1) sepia(.6) brightness(.55) blur(1px)";
  const fire = "sepia(1) saturate(4) hue-rotate(-25deg) brightness(1.35) drop-shadow(0 0 14px rgba(255,170,70,.9))";
  burst(a.x, a.y, "burn", tr.width * 1.4);
  sfx("burn", 0.55);
  el.classList.add("flying");
  el.animate([
    { translate: `${dx}px ${dy}px`, scale: String(sc), opacity: 0, filter: ash },
    { offset: 0.14, translate: `${dx}px ${dy - lift * 0.4}px`, scale: String(sc * 1.05), opacity: 1, filter: fire },
    { offset: 0.55, translate: `${dx * 0.35}px ${dy * 0.35 - lift}px`, scale: "1.15", opacity: 1, filter: "brightness(1.6) drop-shadow(0 0 18px rgba(255,236,190,.95))", easing: "cubic-bezier(.55,.02,.85,.45)" },
    { offset: 0.82, translate: `0px ${r.height * 0.02}px`, scale: "1.05 .92", opacity: 1, filter: "brightness(1.25)" },
    { translate: "0px 0px", scale: "1", opacity: 1, filter: "none" }
  ], { duration: dur * 1.15, easing: "cubic-bezier(.35,.1,.3,1)" }).onfinish = () => el.classList.remove("flying");
  setTimeout(() => { if (!el.isConnected) return; const c = ctrOf(el.getBoundingClientRect()); burst(c.x, c.y, "spell", r.width * 1.6); }, dur * 1.15 * 0.82);
}
/* v1.5 소환 실패: 전장에 빈 칸이 없어, 소환 영역에 나타난 카드가 흐려지며 부서진다 */
function fizzleFx(z, dur) {
  const layer = fxLayer(); if (!layer || !CARDS[z.id]) return;
  const row = boardEl && boardEl.querySelector(`.frow[data-p="${z.p}"] .slots`); if (!row) return;
  const slot = row.querySelector(".slot"); if (!slot) return;
  const sr = slot.getBoundingClientRect(), rr = row.getBoundingClientRect();
  const src = z.from != null ? uidEl(z.from) : null;
  const left = src ? src.getBoundingClientRect().left + sr.width * 0.55 : rr.left + rr.width / 2 - sr.width / 2;
  const top = rr.top - sr.height * 0.62;
  const r = { left, top, width: sr.width, height: sr.height };
  const html = cardHTML(CARDS[z.id], { size: "md", slim: true });
  const g = ghostAt(r, html);
  g.insertAdjacentHTML("beforeend", `<span class="fz-tag">빈 칸 없음</span>`);
  g.animate([
    { translate: `0px ${-sr.height * 0.25}px`, opacity: 0, filter: "blur(10px) brightness(2)" },
    { offset: 0.3, translate: "0px 0px", opacity: 1, filter: "blur(0) brightness(1.4)" },
    { offset: 0.45, opacity: 1, filter: "blur(0) brightness(1)" },
    { offset: 0.5, opacity: 0.55, filter: "blur(2px) grayscale(.6)" },
    { offset: 0.56, opacity: 0.9, filter: "blur(1px) grayscale(.4)" },
    { offset: 0.72, opacity: 0.45, filter: "blur(5px) grayscale(1) brightness(.8)" },
    { opacity: 0.4, filter: "blur(6px) grayscale(1) brightness(.7)" }
  ], { duration: dur * 0.72, easing: "ease-out", fill: "forwards" });
  setTimeout(() => {
    g.remove();
    const b = { r: new DOMRect(r.left, r.top, r.width, r.height), html: `<div style="filter:blur(3px) grayscale(1) brightness(.75);opacity:.6">${html}</div>` };
    shatterCard(b);
  }, dur * 0.72);
}
function combatFx() {
  const fx = G.fx;
  if (fx && fx.dg && fx.imp) {   // 2026-11-30 방어가 피해를 일부 막음(js/engine.js dg) → 맞는 모습에 막는 빛을 함께(IMPACT.strike의 guard). 반격은 맞는 쪽이 fx.act
    const k = String(fx.counter ? fx.act : fx.tgt), o = fx.imp[k] || (fx.imp[k] = { dmg: 0 });
    if (!o.blocked) o.guard = true;
  }
  if (fx && G.speed !== 0 && fxOff()) {   // 2026-11-24 연출 끄기: 그림은 없이 맞는 소리만 (효과음 설정은 따로)
    if (fx.counter) atkSfx(fx.counter, "hit", 0.85);
    else if (fx.act != null && fx.tgt != null && fx.hit) atkSfx(fx.act, "hit", typeof fx.tgt === "number" ? 1 : 1.1, atkKindOf(fx.act, fx.sn));
    return;
  }
  if (!fx || G.speed === 0 || RM()) return;
  const dur = (fx.dur || 450) * kSpeed();
  if (fx.fizzle) { fizzleFx(fx.fizzle, dur); return; }
  if (fx.conjure) { conjureFx(fx.conjure, dur, fx.pyre); return; }
  if (fx.reveal) { arenaArt(fx.reveal, "spell", dur * 1.8); revealFx(fx.reveal, dur); spellTitle(fx.reveal, dur * 1.75); if (typeof SpellFX !== "undefined") SpellFX.reveal(fx.reveal, dur, fx.chain); return; }
  if (fx.counter) { arenaArt(fx.counter, "counter", dur * 1.3); counterStrike(fx.counter, fx.act, dur); return; }
  if (typeof AbilFX !== "undefined") {   // 2026-11-24 [연쇄] · [꿰뚫기] · [너울] 전용 연출 (js/abilfx.js)
    if (fx.hit && fx.chain) AbilFX.chain(fx.act, fx.tgt, fx.chain, dur);
    if (fx.hit && fx.pierce) AbilFX.pierce(fx.act, fx.tgt, fx.pierce, dur);
    if (fx.swell) { AbilFX.swell(fx.swell, dur, FX.swellR); FX.swellR = null; return; }
  }
  const ak = fx.act != null ? atkKindOf(fx.act, fx.sn) : null;   // v3.7.1 공격 소리 종류 (fx.sn = [사격])
  if (fx.sn && typeof fx.tgt === "number" && fxRich()) { if (!fx.hit) { arenaArt(fx.act, "attack", dur * 2.5); gunShot(fx.act, fx.tgt, dur, ak); } else gunHit(fx.act, fx.tgt, dur, ak); return; }   // 2026-11-24 고사양: [사격]은 총을 쏜다
  if (fx.act && fx.tgt != null && !fx.hit) { arenaArt(fx.act, "attack", dur * 2.5); strikeOut(fx.act, fx.tgt, dur, ak); if (fx.thr != null) throwShot(fx.act, fx.thr, dur); }
  else if (fx.act && fx.tgt != null && fx.hit) { strikeHit(fx.act, fx.tgt, dur, ak); if (fx.thr != null && fx.thr !== fx.tgt) throwHit(fx.thr, fx.act); }
}

/* ---------- 마우스 오버 (v3.9.8: 크게 보기는 누를 때만 — 아래 syncZoom) ---------- */
function onHover(e) {
  // v2.4.2: 마우스가 핸드 위에 있는지
  FX.inHand = !!e.target.closest(".hand-me");
  if (FX.drag || FX.pd) return;
  if (FX.touch) return;   // 2026-11-17 손가락 탭이 흉내 내는 mouseover로 핸드 카드가 들썩이지(올라가지) 않게
  // v2.6: 마우스 아래 핸드 카드를 올린다 (.hov). 전투 중에도 자세는 같게
  { const hs = e.target.closest(".hand-me .hand-slot"); setHov(hs && !handLocked() ? +hs.dataset.uid : null); }
  if (hoverHeld()) return;   // v3.9.4 카드가 전장으로 올라가는 중
  if (G && G.phase === "combat") return;
  handHoverSelect(e);
}
/* v1.4.1: 핸드 카드를 눌러 고른 채로 마우스를 옆 카드로 옮기면 그 카드가 골라진다.
   예전 카드는 핸드로 내려가고 새 카드가 올라온다(settleHand 연출). 지나가기만 할 때 바뀌지 않게 아주 잠깐(110ms) 머물러야 한다 */
function handHoverSelect(e) {
  const hs = e.target.closest(".hand-me .hand-slot");
  clearTimeout(FX.hoverSelT);
  if (!hs || !G || !G.sel || G.sel.kind !== "hand") return;
  const me = G.players[G.viewer];
  if (G.control !== me.idx || G.handoff) return;
  const uid = +hs.dataset.uid;
  if (uid === G.sel.uid || !me.hand.some(x => x.uid === uid)) return;
  FX.hoverSelT = setTimeout(() => {
    if (!G || FX.drag || FX.pd || !G.sel || G.sel.kind !== "hand" || G.sel.uid === uid) return;
    if (!hs.isConnected || !(hs.classList.contains("hov") || hs.matches(":hover"))) return;   // v2.6: JS 가 올린 상태(.hov) 기준
    G.sel = { kind: "hand", uid }; G.inspect = null;
    sfx("select"); render();
  }, 190);   // v2.4.3: 110 → 190ms. 지나가기만 할 때 고른 카드가 덜 바뀌게
}
/* ---------- 카드 크게 보기 (v3.9.8) ----------
   핸드 · 전장 카드는 그림 위주로 간단히(slim) 보이고, 카드를 누르면 원본 카드(레벨 · 클래스 · 설명 · 지금 스탯 모두)가
   상대 전장 오른쪽 빈 자리에 크게 뜬다. 무엇을 보일지는 고른 상태로 정한다:
   핸드에서 고른 카드 → 전장에서 고른 내 카드 → 살펴보는 카드(상대 · 내 차례가 아닐 때) → 소각장 맨 위 · 장착 아이템(FX.peek).
   다시 누르기 · Esc · 빈 곳 누르기로 닫힌다(v3.9.9: 빈 곳을 누르면 고른 핸드 카드도 풀림). 마우스를 올리기만 해서는 뜨지 않는다 */
function zoomTarget() {
  if (!G || G.cfg.headless || FX.drag || G.handoff) return null;
  const me = G.players[G.viewer];
  if (G.sel && G.sel.kind === "hand" && G.control === me.idx) { const it = me.hand.find(x => x.uid === G.sel.uid); if (it) return { key: "h" + it.uid, c: C(it), inst: it }; }
  if (G.sel && G.sel.kind === "field") { const it = G.players[G.sel.p] && G.players[G.sel.p].field[G.sel.slot]; if (it) return { key: "f" + it.uid, c: C(it), inst: it }; }
  if (G.inspect) { const it = G.players.map(p => p.field.find(x => x && x.uid === G.inspect)).find(Boolean); if (it) return { key: "i" + it.uid, c: C(it), inst: it }; }
  if (FX.peek && FX.peek.c) return { key: "p" + FX.peek.key, c: FX.peek.c, inst: FX.peek.inst || null };
  return null;
}
/* v3.63.1 크게 보기는 원래 카드 그대로 — 전장(받은 피해 · 저주 · 장착 아이템 · 코인) · 핸드(손에서 걸린 저주 · 판 규칙) 어느 쪽도 지금 값을 넣지 않는다.
   (v3.9.9 ~ v3.63.0: 지금 값과 "값이 왜 다른가" 줄 handLive · changeLines) */
function zoomHTML(t) {
  return `<div class="detail">${cardHTML(t.c, { size: "full" })}</div>`;
}
/* v3.9.9 핸드 카드(handHTML)는 실제로 쓰일 값을 보인다: 카드에 걸린 저주(it.mod) · 판 규칙(방어 · 체력 +N). 바뀐 것이 없으면 null.
   v3.63.1에 크게 보기에서 빼면서 함수까지 지워 첫 손패를 그리다 멈췄다(2026-11-15 되살림) — handHTML이 부르니 지우지 않는다 */
function handLive(it) {
  if (!it || it.t || !isUnit(it) || !G) return null;
  const c = C(it), b = baseStats(it, true);
  if (b.a === c.a && b.d === c.d && b.h === c.h) return null;
  return { a: b.a, d: b.d, h: b.h, max: b.h };
}
function syncZoom() {
  const z = $("#zoom"); if (!z) return;
  const t = zoomTarget();
  if (!t) { hideZoom(); return; }
  const html = zoomHTML(t), fresh = z.hidden || z.dataset.key !== t.key;
  const redo = fresh || z._html !== html;
  if (redo) { z.innerHTML = html; z._html = html; }
  z.dataset.key = t.key;
  z.hidden = false; z.classList.add("pinned");
  if (redo && typeof spillFullCard === "function") spillFullCard(z.querySelector(".card.size-full"));   // 2026-11-28 PC: 넘치는 능력 글은 카드 아래 설명 판으로(보이게 한 뒤에 잰다)
  if (fresh) { z.classList.remove("z-in"); void z.offsetWidth; z.classList.add("z-in"); }
  placeZoom(z);
}
/* 넓은 화면: 상대 전장 줄 오른쪽 끝 ~ 화면 오른쪽, 위 끝 ~ 내 전장 줄 아래 끝 안에서 가장 크게 (카드 폭 최대 520px).
   상대 전장 줄 위 끝에 맞추고, 넘치면 위로 올린다. 좁은 화면(760px 이하)은 예전처럼 화면 가운데 */
function placeZoom(z) {
  const tr = boardEl && boardEl.querySelector(".frow-top .slots"), br = boardEl && boardEl.querySelector(".frow-bot .slots");
  const side = !!(wideBoard() && tr && br);
  z.classList.toggle("side", side);
  if (!side) {
    z.style.removeProperty("--card-full");
    // v3.60 원본 카드는 그림을 자르지 않아 길어질 수 있다 — 화면 높이를 넘으면 카드 폭을 줄인다
    for (let i = 0; i < 4 && z.offsetHeight > innerHeight - 16; i++) {
      const cd = z.querySelector(".card"); if (!cd) break;
      z.style.setProperty("--card-full", Math.max(220, Math.floor(cd.offsetWidth * (innerHeight - 16) / z.offsetHeight) - 2) + "px");
    }
    const zr = z.getBoundingClientRect();
    z.style.left = Math.max(8, (innerWidth - zr.width) / 2) + "px";
    z.style.top = Math.max(8, Math.min(innerHeight - zr.height - 8, (innerHeight - zr.height) / 2)) + "px";
    return;
  }
  const a = tr.getBoundingClientRect(), b = br.getBoundingClientRect();
  const R = innerWidth - 10, T = 8, B = Math.min(innerHeight - 8, b.bottom + 4);
  const L = Math.min(a.right + 14, R - 300);   // 자리가 좁으면(300px 미만) 상대 전장 오른쪽 끝을 조금 덮는다
  const chrome = z.offsetWidth - (z.querySelector(".card") || z).offsetWidth;   // 창 안쪽 여백 + 테두리
  let w = Math.round(Math.min(520, R - L - chrome));
  for (let i = 0; i < 4; i++) {
    z.style.setProperty("--card-full", w + "px");
    const h = z.offsetHeight;
    if (h <= B - T + 0.5) break;
    w = Math.max(220, Math.floor(w * (B - T) / h) - 2);
  }
  const zw = z.offsetWidth, zh = z.offsetHeight;
  z.style.left = Math.round(L + Math.max(0, (R - L - zw) / 2)) + "px";
  z.style.top = Math.round(Math.max(T, Math.min(a.top, B - zh))) + "px";
}
function hideZoom() { clearTimeout(FX.zoomT); FX.zoomEl = null; const z = $("#zoom"); if (z && !z.hidden && performance.now() - (FX.clickAt || 0) > 120) FX.zoomGoneAt = performance.now(); if (z) { z.hidden = true; z.classList.remove("pinned"); z.dataset.key = ""; } }

/* ---------- 끌어서 놓기 ---------- */
function onPointerDown(e) {
  if (e.button !== 0 || !G || FX.drag) return;
  const me = G.players[G.viewer];
  if (G.control !== me.idx || G.handoff) return;
  const hs = e.target.closest(".hand-me .hand-slot");
  const fc = !hs && !e.target.closest(".c-under") && e.target.closest('.frow-bot [data-zone="field"]');
  if (!hs && !fc) return;
  FX.pd = { x: e.clientX, y: e.clientY, src: hs ? { kind: "hand", uid: +hs.dataset.uid } : { kind: "field", uid: +fc.dataset.uid, slot: +fc.dataset.s } };
  window.addEventListener("pointermove", onPointerMove);
  window.addEventListener("pointerup", onPointerUp);
  window.addEventListener("pointercancel", onPointerUp);
}
/* 끌기: 카드는 손가락을 '살짝 늦게' 따라오며(쫀쫀함), 놓을 수 있는 자리에 닿으면 그쪽으로 끌려 들어가고(자석),
   들려 있을 때는 조금 커졌다가 자리에 닿으면 판에 붙듯 낮아진다. 움직이는 방향으로 기울어진다 */
function onPointerMove(e) {
  const pd = FX.pd; if (!pd) return;
  if (!FX.drag) {
    if (Math.hypot(e.clientX - pd.x, e.clientY - pd.y) < 6) return;
    if (!startDrag(pd, e)) return;
  }
  const d = FX.drag;
  d.px = e.clientX; d.py = e.clientY;
  const under = document.elementFromPoint(d.px, d.py);
  const z = under && under.closest('[data-act="slot"],[data-act="ether"],[data-act="burn"]');
  const ok = z && +z.dataset.p === G.viewer && z.matches(".valid,.valid-move,.valid-equip") ? z : null;
  if (ok !== d.over) {
    if (d.over) d.over.classList.remove("drop-hover");
    if (ok) { ok.classList.add("drop-hover"); sfx("hover"); }
    d.over = ok; d.overR = ok ? ok.getBoundingClientRect() : null;
    d.ghost.classList.toggle("over", !!ok);
    if (d.kind === "field") swapPreview(d, ok);
  }
  if (d.kind === "hand" && !ok) handReorder(d);
}
/* v1.9 전장 자리 옮기기 미리 보기: 끄는 카드가 다른 카드 칸에 닿으면, 놓았을 때처럼 사이의 카드들이 한 칸씩
   끄는 카드의 뒤로 비켜난다(작아지고 어두워지며 가라앉았다 떠오름). 다른 칸으로 옮기면 지금 자리에서 새 자리로 이어서 움직이고,
   칸을 벗어나면 제자리로 돌아온다 */
function swapPreview(d, ok) {
  const me = G.players[G.viewer];
  const s = ok && ok.dataset.act === "slot" ? +ok.dataset.s : -1;
  const key = s >= 0 && s !== d.slot && me.field[s] ? s : -1;
  if (d.pv && d.pv.key === key) return;
  boardEl.querySelectorAll(".swap-hover").forEach(x => x.classList.remove("swap-hover"));
  const prev = d.pv ? d.pv.els : new Map();
  // 새 자리: 놓았을 때와 같은 규칙(moveField)
  const want = new Map();
  if (key >= 0 && !RM()) {
    ok.classList.add("swap-hover");
    const nf = moveField(me.field, d.slot, key);
    nf.forEach((it, i) => { if (it && it.uid !== d.uid && me.field[i] !== it) want.set(it.uid, i); });
  }
  const slotEl = i => boardEl.querySelector(`.frow-bot .slot[data-s="${i}"]`);
  const uids = new Set([...prev.keys(), ...want.keys()]);
  const els = new Map();
  for (const uid of uids) {
    const el = uidEl(uid); if (!el) continue;
    const old = prev.get(uid);
    // 지금 보이는 자리(움직이는 중이면 그 중간)에서 이어 간다
    const cur = old ? getComputedStyle(el).translate : "none";
    let cx = 0, cy = 0;
    if (cur && cur !== "none") { const m = cur.split(" "); cx = parseFloat(m[0]) || 0; cy = parseFloat(m[1]) || 0; }
    if (old) old.cancel();
    const homeI = me.field.findIndex(x => x && x.uid === uid);
    const to = want.has(uid) ? want.get(uid) : homeI;
    const a = ctrOf(slotEl(homeI).getBoundingClientRect()), b = ctrOf(slotEl(to).getBoundingClientRect());
    const tx = b.x - a.x, ty = b.y - a.y, h = el.getBoundingClientRect().height;
    if (!want.has(uid) && Math.abs(cx) + Math.abs(cy) < 1) { el.classList.remove("under"); continue; }
    el.classList.add("under");
    const an = el.animate([
      { translate: `${cx}px ${cy}px`, scale: "1", filter: "brightness(1)" },
      { offset: 0.5, translate: `${(cx + tx) / 2}px ${(cy + ty) / 2 + h * 0.05}px`, scale: "0.86", filter: "brightness(.6)" },
      { translate: `${tx}px ${ty}px`, scale: "1", filter: "brightness(1)" }
    ], { duration: FT.swap * kSpeedUI(), easing: "cubic-bezier(.45,.05,.3,1)", fill: "forwards" });
    if (want.has(uid)) els.set(uid, an);
    else an.onfinish = () => { an.cancel(); el.classList.remove("under"); };
  }
  if (want.size) sfx("move");
  d.pv = key >= 0 || els.size ? { key, els } : null;
}
/* v1.7 핸드 순서 바꾸기 → v3.32.4 붙박이 자리(handSlots) 기준으로 다시 짰다.
   예전에는 옆 카드의 가운데를 지나야(+10px) 자리가 바뀌어, 빈 자리로 옮기려면 멀리 끌어야 했고 빈 자리에서 빈 자리로는 아예 못 갔다.
   이제 끌기 시작한 자리에서 옆으로 자리 폭의 30%만 끌어도 한 칸(빈 자리든 카드 자리든) "착" 옮겨 가고, 1.3칸이면 두 칸 …
   되돌아갈 때는 10% 더 돌아와야 해서 경계에서 떨지 않는다. 카드가 있는 자리로 가면 그 카드부터 빈 자리 쪽으로 한 칸씩 밀린다.
   자리 폭(W)과 처음 자리 배치는 끌기 시작할 때 한 번 재어 두고(d.hs), 늘 그 사진에서 다시 계산하므로 되돌아가면 원래대로 돌아온다 */
function handReorder(d) {
  const me = G.players[G.viewer];
  const hand = boardEl.querySelector(".hand-me"); if (!hand) return;
  const hr = hand.getBoundingClientRect();
  d.inHand = !(d.py < hr.top - 40 || d.py > hr.bottom + 60 || d.px < hr.left - 60 || d.px > hr.right + 60);
  if (!d.inHand) return;
  if (!d.hs) {
    const { s, S } = handSlots(me);
    const i0 = me.hand.findIndex(x => x.uid === d.uid); if (i0 < 0) return;
    const els = me.hand.map(it => hand.querySelector(`.hand-slot[data-uid="${it.uid}"]`));
    if (els.some(x => !x)) return;
    const cx = els.map(el => el.offsetLeft + el.offsetWidth / 2), n = els.length;
    const W = n > 1 && s[n - 1] > s[0] ? (cx[n - 1] - cx[0]) / (s[n - 1] - s[0]) : els[0].offsetWidth * 1.08;
    d.hs = { pos: new Map(me.hand.map((it, i) => [it.uid, s[i]])), S, W, a: s[i0], x0: d.px, step: 0 };
  }
  const H = d.hs, raw = (d.px - H.x0) / H.W, mag = Math.abs(raw), dir = Math.sign(raw);
  let n = Math.floor(mag + 0.7);
  if (dir === Math.sign(H.step) && n < Math.abs(H.step)) n = Math.floor(mag + 0.8);   // 되돌아갈 때는 조금 더 돌아와야
  const t = Math.max(0, Math.min(H.S - 1, H.a + dir * n));
  if (t === H.a + H.step) return;
  H.step = t - H.a;
  // 처음 배치에서: 끄는 카드를 빼고(그 자리는 빈다) t에 넣는다. t에 카드가 있으면 t부터 끄는 카드 쪽 가장 가까운 빈 자리까지 한 칸씩 민다
  const pos = new Map(H.pos); pos.delete(d.uid);
  const at = new Map([...pos].map(([u, i]) => [i, u]));
  if (at.has(t)) {
    const toward = t > H.a ? -1 : 1;
    let e = t; while (at.has(e)) e += toward;
    for (let i = e - toward; i !== t - toward; i -= toward) pos.set(at.get(i), i + toward);
  }
  pos.set(d.uid, t);
  const before = me.hand.map(x => x.uid).join();
  me.hand.sort((x, y) => pos.get(x.uid) - pos.get(y.uid));
  HSLOT.m[me.idx] = new Map(me.hand.map(it => [it.uid, pos.get(it.uid)]));
  d.reordered = true;
  if (G.online && me.hand.map(x => x.uid).join() !== before) Online.send({ t: "act", fn: "order", a: [me.hand.map(x => x.uid)] });   // v3.10 핸드 순서도 판에 영향(맨 왼쪽 카드를 겨냥하는 마법)
  sfx("move", 0.6);
  render();
}
function startDrag(pd, e) {
  const src = uidEl(pd.src.uid); if (!src) return false;
  hideZoom();
  const vis = src.matches(".card,.card-back") ? src : src.querySelector(".card");
  if (!vis) return false;
  const vr = vis.getBoundingClientRect();
  setHov(null);   // v2.6: 끌기 시작하면 핸드는 바닥 자세로
  const slot = boardEl.querySelector(".frow-bot .slot");
  const w = slot ? slot.getBoundingClientRect().width : vr.width;
  const g = document.createElement("div");
  g.className = "drag-ghost";
  g.style.width = w + "px"; g.style.height = (w * 1.4) + "px";
  g.innerHTML = vis.outerHTML;
  const c = g.firstElementChild;
  ["selected", "drag-src", "fresh", "flying", "struck"].forEach(x => c.classList.remove(x));
  c.removeAttribute("data-uid"); c.style.setProperty("--cw", w + "px");
  fxLayer().appendChild(g);
  // 카드가 있던 자리에서 출발해 손끝으로 따라붙는다 (갑자기 손끝으로 순간이동하지 않게)
  const vc = ctrOf(vr);
  FX.drag = Object.assign({}, pd.src, { ghost: g, w, h: w * 1.4, px: e.clientX, py: e.clientY, cx: vc.x, cy: vc.y, s: vr.width / w, over: null, overR: null, t: performance.now() });
  G.inspect = null;
  G.sel = pd.src.kind === "hand" ? { kind: "hand", uid: pd.src.uid } : { kind: "field", p: G.viewer, slot: pd.src.slot };
  document.body.classList.add("is-dragging");
  render();
  sfx("pick");
  dragTick(); requestAnimationFrame(dragTick);
  return true;
}
function dragTick() {
  const d = FX.drag; if (!d) return;
  const now = performance.now(), dt = Math.min(50, now - d.t); d.t = now;
  // 손끝 아래 카드 중심(카드 위쪽 42%를 잡은 느낌)
  let tx = d.px, ty = d.py + d.h * 0.08, ts = 1.08;
  if (d.overR) {
    const oc = ctrOf(d.overR), pull = d.over.dataset.act === "slot" ? 0.42 : 0.3;
    tx += (oc.x - tx) * pull; ty += (oc.y - ty) * pull; ts = 1.0;
  }
  else if (d.kind === "hand" && d.inHand && d.hs) {
    // v3.32.4 핸드 안에서 끌 때: 유령 카드가 지금 고른 자리(빈 자리 표시 = 끄는 카드의 원래 요소) 쪽으로 끌려가 "착" 붙는 느낌
    const home = uidEl(d.uid);
    if (home) { const hc = ctrOf(home.getBoundingClientRect()); tx += (hc.x - tx) * 0.5; ty += (hc.y - ty) * 0.3; ts = 1.0; }
  }
  // 2026-11-21 손끝에 더 바짝 붙고(따라붙기 .42 → .5), 기울기는 얌전하게(16° → 11°) — 덜 출렁이고 단단하게 들린 느낌
  const follow = 1 - Math.pow(1 - 0.5, dt / 16.7), grow = 1 - Math.pow(1 - 0.3, dt / 16.7);
  d.cx += (tx - d.cx) * follow; d.cy += (ty - d.cy) * follow; d.s += (ts - d.s) * grow;
  const lagX = tx - d.cx, lagY = ty - d.cy;
  const ry = Math.max(-11, Math.min(11, lagX * 0.42)), rx = Math.max(-11, Math.min(11, -lagY * 0.42));
  d.ghost.style.left = (d.cx - d.w / 2) + "px";
  d.ghost.style.top = (d.cy - d.h / 2) + "px";
  d.ghost.style.transform = `perspective(900px) rotateX(${rx.toFixed(2)}deg) rotateY(${ry.toFixed(2)}deg) scale(${d.s.toFixed(3)})`;
  requestAnimationFrame(dragTick);
}
function onPointerUp() {
  window.removeEventListener("pointermove", onPointerMove);
  window.removeEventListener("pointerup", onPointerUp);
  window.removeEventListener("pointercancel", onPointerUp);
  FX.pd = null;
  const d = FX.drag; if (!d) return;
  FX.drag = null;
  document.body.classList.remove("is-dragging");
  FX.suppress = true; setTimeout(() => { FX.suppress = false; }, 0);
  const z = d.over; if (z) z.classList.remove("drop-hover");
  // 놓는 순간 기울기를 풀고 보이는 크기 그대로의 자리를 잰다
  d.ghost.style.transform = `scale(${d.s.toFixed(3)})`;
  const gr = d.ghost.getBoundingClientRect();
  const me = G.players[G.viewer];
  let ok = false;
  if (z) {
    const act = z.dataset.act;
    if (d.kind === "hand") {
      const it = me.hand.find(x => x.uid === d.uid), c = it && C(it);
      if (c) {
        if (act === "slot") {
          const s = +z.dataset.s;
          if (c.type === "item") ok = actEquip(me, d.uid, s);
          else if (me.field[s] && c.type !== "hand") toast("빈 칸에 올려 주세요.", "warn");
          else ok = actPlace(me, d.uid, s);
        } else if (act === "ether") ok = actCrystal(me, d.uid);
        else if (act === "burn") ok = actBurnHand(me, d.uid);
      }
    } else {
      if (act === "slot" && +z.dataset.s !== d.slot) ok = actMove(me, d.slot, +z.dataset.s);
      else if (act === "burn") ok = actBurnField(me, d.slot);
    }
  }
  if (ok) {
    FX.from[d.uid] = gr;
    if (d.kind === "field") { FX.lift = d.uid; FX.pvUids = d.pv ? new Set(d.pv.els.keys()) : null; }
    G.sel = null;
    d.ghost.remove();
    render();
    return;
  }
  // 놓을 수 없는 곳: 원래 자리로 되돌아간다 (자리에 놓으려다 막혔으면 툭툭, 그냥 놓았으면 조용히)
  if (d.pv) swapPreview(d, null);
  if (!d.reordered) sfx(z ? "back" : "unselect", 0.7);
  G.sel = null; FX.returning = d.uid;
  render();
  const home = uidEl(d.uid);
  const hr = home ? home.getBoundingClientRect() : gr;
  const a = ctrOf(gr), b = ctrOf(hr);
  d.ghost.style.transform = "";
  const s0 = d.s, s1 = hr.width / (gr.width / s0);
  const an = d.ghost.animate([{ translate: "0px 0px", scale: String(s0) }, { translate: `${b.x - a.x}px ${b.y - a.y}px`, scale: String(s1) }], { duration: FT.back, easing: "cubic-bezier(.25,.8,.25,1)", fill: "forwards" });
  an.onfinish = () => { d.ghost.remove(); if (FX.returning === d.uid) FX.returning = null; const h = uidEl(d.uid); if (h) h.classList.remove("drag-src"); };
}

/* v1.9.4 장착 카드 앞뒤 바꾸기: 앞 카드가 옆으로 빠지며 뒤로 가고, 뒤 카드가 반대쪽으로 빠졌다가 앞으로 들어온다 */
function swapFront(uid) {
  if (!G || G.phase === "combat") return;
  const toItem = !FX.itemFront.has(uid);
  if (toItem) FX.itemFront.add(uid); else FX.itemFront.delete(uid);
  // v3.9.8 앞으로 나온 아이템 카드를 크게 보인다 (유닛이 앞으로 돌아오면 닫힘)
  const host = G.reg[uid];
  FX.peek = toItem && host && host.item && CARDS[host.item.id] ? { key: "u" + uid, c: CARDS[host.item.id] } : null;
  if (FX.peek) { G.inspect = null; if (G.sel && G.sel.kind === "field") G.sel = null; }
  hideZoom(); sfx("move", 0.8);
  render();
  const card = boardEl.querySelector(`[data-uid="${uid}"].card`);
  if (!card || matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  const under = card.querySelector(":scope > .c-under"), frame = card.querySelector(":scope > .c-frame");
  if (!under || !frame) return;
  const P = card.closest(".frow-bot") ? "-1.05em" : "1.05em", H = card.closest(".frow-bot") ? "-.5em" : ".5em";
  const dur = 460 / (G.speed || 1) ** 0.5, ease = "cubic-bezier(.45,.05,.3,1)";
  const back = `translateY(${P})`, out = (x, r) => `translate(${x}, ${H}) rotate(${r}deg) scale(1.04)`;
  // 앞으로 오는 카드: 뒤(z 0)에서 옆으로 빠졌다가, 가운데쯤에서 위로 올라와(z 2) 제자리로
  const rise = el => [{ transform: back, zIndex: 0 }, { transform: out("-34%", -7), zIndex: 0, offset: .48 }, { transform: out("-34%", -7), zIndex: 3, offset: .5 }, { transform: "none", zIndex: 3 }];
  // 뒤로 가는 카드: 앞에서 반대쪽으로 빠지며 어두워지고, 뒤 자리로 내려앉는다
  const sink = [{ transform: "none", filter: "brightness(1)" }, { transform: out("30%", 5), filter: "brightness(.85)", offset: .48 }, { transform: back, filter: "brightness(.7)" }];
  if (toItem) { under.animate(rise(), { duration: dur, easing: ease }); frame.animate(sink, { duration: dur, easing: ease }); }
  else { frame.animate(rise(), { duration: dur, easing: ease }); under.animate(sink, { duration: dur, easing: ease }); }
}
/* ---------- 누르기 ---------- */
function onBoardClick(e) {
  if (FX.suppress || !G) return;
  FX.clickAt = performance.now();
  if (FX.tapT) { clearTimeout(FX.tapT); FX.tapT = 0; }   // 기다리던 한 번 탭(핸드 카드 고르기)은 다음 누름이 오면 버린다(같은 카드면 아래에서 더블탭)
  // v3.9.8 소각장 맨 위 · 장착 아이템 · 내 차례가 아닐 때의 핸드 카드를 크게 본 것(FX.peek)은 다음 누르기에 닫힌다
  const peek0 = FX.peek;
  if (peek0) { FX.peek = null; syncZoom(); }
  // v1.9.3: 장착한 유닛 아래로 삐져나온 아이템 카드를 누르면 그 아이템을 크게 본다 (유닛은 고르지 않는다)
  const und = e.target.closest(".c-under");
  // v1.9.4: 누르면 아이템 카드가 앞으로 오고 유닛이 뒤로 간다. 앞에 온 아이템이나 뒤로 간 유닛을 다시 누르면 되돌아온다
  const frontCard = e.target.closest(".card.item-front");
  if (und || frontCard) { swapFront(+(und || frontCard).closest("[data-uid]").dataset.uid); return; }
  const t = e.target.closest("[data-act]");
  // v3.9.9 빈 곳을 누르면 크게 보기가 닫힌다 — 고른 핸드 카드도 풀린다(예전에는 전장 카드만 풀렸다)
  if (!t) { if ((G.inspect || G.sel) && !e.target.closest("[data-focus]")) { const had = G.sel && G.sel.kind === "hand"; G.inspect = null; G.sel = null; if (had) sfx("unselect"); render(); } return; }
  const act = t.dataset.act;
  const me = G.players[G.viewer];
  const ctrl = G.control === me.idx && !G.handoff;
  if (act === "handoff") { G.handoff = false; render(); return; }
  if (act === "speed") { setSpeed(+t.dataset.v); return; }
  if (act === "arc-toggle") { Prefs.set("arcOpen", !Prefs.get("arcOpen", false)); render(); return; }   // 2026-12-01 놀이 상자(파친코 · 결정) 펴고 접기
  if (act === "speed-cycle") { const i = SPEEDS.indexOf(G.speed); setSpeed(SPEEDS[(i + 1) % SPEEDS.length]); return; }
  if (act === "settings") { showSettings(); return; }
  if (act === "snd-music" && typeof BGM !== "undefined") { BGM.toggleMusic(); return; }   // v3.7.2 소리 단추 둘은 툴바 안에
  if (act === "snd-sfx" && typeof BGM !== "undefined") { BGM.toggleSfx(); return; }
  if (act === "rules") { showRules(); return; }
  if (act === "emote") { Emote.toggle(t); return; }
  if (act === "surrender") { surrender(); return; }
  if (act === "do-cancel") { G.sel = null; G.inspect = null; render(); return; }
  // 상대 카드나 내 차례가 아닐 때 누른 전장 카드: 크게 보기
  if (act === "slot" && (!ctrl || +t.dataset.p !== me.idx)) {
    const s = +t.dataset.s, p = G.players[+t.dataset.p], it = p.field[s];
    if (it && !spellHidden(it, p)) { G.inspect = G.inspect === it.uid ? null : it.uid; G.sel = null; render(); }
    return;
  }
  // v3.9.8 크게 보기: 소각장 맨 위 카드(내가 버릴 카드를 고르지 않았을 때) · 내 차례가 아닐 때의 핸드 카드
  if (act === "burn" && !(ctrl && G.sel && +t.dataset.p === me.idx)) {
    const bp = G.players[+t.dataset.p], top = bp && bp.burn[bp.burn.length - 1], key = "b" + (bp && bp.idx) + ":" + (bp && bp.burn.length);
    if (top && !(peek0 && peek0.key === key)) { FX.peek = { key, c: CARDS[top] }; G.inspect = null; if (G.sel && G.sel.kind === "field") G.sel = null; sfx("select"); }
    render(); return;
  }
  if (act === "hand" && !ctrl && !G.handoff) {
    const it = me.hand.find(x => x.uid === +t.dataset.uid), key = it && "h" + it.uid;
    if (it && !(peek0 && peek0.key === key)) { FX.peek = { key, c: C(it), inst: it }; G.inspect = null; sfx("select"); }
    render(); return;
  }
  if (!ctrl) return;
  if (act === "ready") { if (readyGuarded()) return; finishPrep(me); return; }
  if (act === "shuffle") { if (actShuffle(me)) { G.sel = null; G.inspect = null; } render(); return; }
  if (act === "hand") {
    const uid = +t.dataset.uid;
    const now = performance.now(), lc = FX.lastHand, touch = FX.touch;
    if (lc && lc.uid === uid && now - lc.t < (lc.touch ? DBL_TOUCH_MS : DBL_MS)) {
      FX.lastHand = null; G.inspect = null;
      const it = me.hand.find(x => x.uid === uid);
      if (it) { G.sel = { kind: "hand", uid }; FX.rise = uid; placeSelected(me, it); FX.rise = null; }
      return;
    }
    FX.lastHand = { uid, t: now, touch };
    /* 2026-11-17 손가락: 첫 탭에 바로 고르면 카드가 들썩이고 큰 카드가 뜬 뒤에 두 번째 탭으로 올라갔다.
       더블탭 대기(DBL_TOUCH_MS) 동안 두 번째 탭이 없을 때만 고른다(큰 카드) — 더블탭이면 고르기 없이 바로 전장으로 */
    if (touch) {
      const g0 = G;
      FX.tapT = setTimeout(() => {
        FX.tapT = 0;
        if (G !== g0 || !G || G.control !== me.idx || G.handoff || FX.drag || FX.pd || !me.hand.some(x => x.uid === uid)) return;
        pickHand(uid);
      }, DBL_TOUCH_MS);
      return;
    }
    pickHand(uid); return;
  }
  if (act === "do-place" && G.sel && G.sel.kind === "hand") { if (actPlace(me, G.sel.uid, null)) G.sel = null; render(); return; }
  if (act === "do-crystal" && G.sel && G.sel.kind === "hand") { if (actCrystal(me, G.sel.uid)) G.sel = null; render(); return; }
  if (act === "do-burn" && G.sel && G.sel.kind === "hand") { if (actBurnHand(me, G.sel.uid)) G.sel = null; render(); return; }
  if (act === "do-burnfield" && G.sel && G.sel.kind === "field") { if (actBurnField(me, G.sel.slot)) G.sel = null; render(); return; }
  if (act === "slot") {
    const s = +t.dataset.s;
    G.inspect = null;
    if (G.sel && G.sel.kind === "hand") {
      const hc = me.hand.find(x => x.uid === G.sel.uid);
      if (hc && C(hc).type === "item") { if (actEquip(me, G.sel.uid, s)) G.sel = null; render(); return; }
      if (me.field[s]) { G.sel = { kind: "field", p: me.idx, slot: s }; render(); return; }
      if (actPlace(me, G.sel.uid, s)) G.sel = null; render(); return;
    }
    if (G.sel && G.sel.kind === "field") {
      // 2026-11-15 누르기로 다른 칸에 옮기는 것은 뺐다(전장은 늘 왼쪽부터 채워짐). 다른 내 카드를 누르면 그 카드를 고르고, 같은 카드 · 빈 칸이면 풀린다. 끌어서 옮기기는 그대로
      if (G.sel.slot === s || !me.field[s]) { G.sel = null; sfx("unselect"); render(); return; }
      G.sel = { kind: "field", p: me.idx, slot: s }; sfx("select"); render(); return;
    }
    if (me.field[s]) { G.sel = { kind: "field", p: me.idx, slot: s }; sfx("select"); render(); }
    return;
  }
  if (act === "ether" && +t.dataset.p === me.idx && G.sel && G.sel.kind === "hand") { if (actCrystal(me, G.sel.uid)) G.sel = null; render(); return; }
  if (act === "burn" && +t.dataset.p === me.idx && G.sel) {
    if (G.sel.kind === "hand") { if (actBurnHand(me, G.sel.uid)) G.sel = null; }
    else if (G.sel.kind === "field") { if (actBurnField(me, G.sel.slot)) G.sel = null; }
    render(); return;
  }
}
/* 핸드 카드 고르기 · 풀기(한 번 누름) — 고르면 큰 카드가 뜬다 */
function pickHand(uid) {
  FX.clickAt = performance.now();   // 사용자가 누른 것 — 이 때문에 큰 카드가 닫혀도 준비 완료를 막지 않는다
  G.inspect = null;
  G.sel = (G.sel && G.sel.kind === "hand" && G.sel.uid === uid) ? null : { kind: "hand", uid };
  sfx(G.sel ? "select" : "unselect");
  render();
}
/* 2026-11-17 준비 완료 오입력 막기: 큰 카드가 저절로 사라진 직후(턴이 바뀌거나 보던 카드가 부서짐) · 내 준비 차례가 막 시작된 직후의
   누름은 버린다 — 큰 카드를 보려던 손가락이 그 아래 준비 완료 단추(폰은 내 전장 줄 오른쪽)에 떨어지는 일 */
const READY_GUARD_MS = { zoom: 650, ctrl: 450 };
function readyGuarded() {
  const now = performance.now();
  return now - (FX.zoomGoneAt || -1e9) < READY_GUARD_MS.zoom || now - (FX.ctrlAt || -1e9) < READY_GUARD_MS.ctrl;
}
async function finishPrep(me) {
  // 2026-11-22 에테르가 0인데(결정이 하나도 없음) 결정화하지 않고 마치려 하면 한 번 묻는다 — 처음 하는 사람이 빈손으로 턴을 넘기지 않게
  if (etherTotal(me) <= 0 && me.crystals.length === 0 && crysOpen(me)) {
    const ok = await modal(`<h3>아직 결정화하지 않았습니다</h3><p>에테르가 0이라 카드를 낼 수 없습니다. 핸드에서 <b>지금 안 쓸 카드 1장을 누른 뒤 왼쪽 아래 구슬(에테르)을 누르면</b> 결정이 되어 에테르가 1 생깁니다.</p><p class="muted">결정은 판 내내 남아 매 턴 에테르를 줍니다.</p>`,
      [{ label: "돌아가서 결정화", value: false, cls: "primary" }, { label: "그대로 마치기", value: true }], { cls: "turn-modal" });
    if (!ok || !G || !G.ready) return;
  }
  if (ether(me) < 0) {
    const ok = await modal(`<h3>유지비가 모자랍니다</h3><p>이번 턴 에테르가 ${-ether(me)} 모자랍니다. 이대로 마치면 유지비가 큰 유닛부터 소각됩니다.</p><p class="muted">핸드를 결정으로 바꾸면 에테르가 늘어납니다.</p>`,
      [{ label: "돌아가기", value: false }, { label: "그대로 마치기", value: true, cls: "danger" }], { cls: "turn-modal" });
    if (!ok || !G || !G.ready) return;   // 창이 떠 있는 동안 시간이 다 되어 이미 넘어갔으면 그만
  }
  sfx(G.phase === "defPrep" ? "confirm_def" : "confirm_atk");
  G.sel = null; G.inspect = null; Guide.hide(); const r = G.ready; G.ready = null; G.control = null; render(); if (r) r();
}

/* 2026-11-28 (사용자) 항복 단추 → 나가기 단추: 묻고 나면 패배로 기록하고(예전 항복과 같은 정산) 결과 화면 없이 바로 판에서 나간다(G.quit → showResult) */
async function surrender() {
  if (G.phase === "over" || G.cfg.replayView) { exitMatch(); return; }   // 다시보기는 기록이 없으니 묻지 않고 바로 나간다
  const v = await modal(`<h3>게임에서 나갈까요?</h3><p>지금 나가면 이 경기는 패배로 기록됩니다.</p>`, [{ label: "계속 싸우기", value: false }, { label: "나가기", value: true, cls: "danger" }], { cls: "turn-modal" });
  if (!v || !G || G.phase === "over") return;
  sfx("surrender");
  const loser = G.mode === "hotseat" ? (G.control != null ? G.control : G.viewer) : G.online ? G.me : 0;
  G.winner = 1 - loser; G.reason = `${G.players[loser].name}이(가) 나갔습니다.`; G.phase = "over"; G.quit = true;
  if (G.online) { Online.send({ t: "surrender" }); Online.flush(); }   // 2026-11-17 상대 차례(상대 준비 · 코인 결정)를 기다리던 것도 풀어 판이 끝나게
  if (FX.coinAbort) FX.coinAbort();   // 2026-11-17 코인 창이 떠 있으면 닫는다 — 전투 재생은 G.phase를 보고 멈춘다
  G.fx = { dying: [] };   // 멈춘 전투 연출의 남은 표시를 지운다
  if (G.ready) { const r = G.ready; G.ready = null; r(); }
  render();
  if (!G.cfg.headless) showResult();   // 나가기: 컴퓨터 · 전투 재생이 끝나기를 기다리지 않고 바로(판 흐름은 G !== myG를 보고 멈춘다)
}
function exitMatch() { if (G && typeof BLog !== "undefined") BLog.end(G, "판을 끝내지 않고 나감");   /* v3.20.1 */ if (G && G.online) Online.leave(); const cb = G && G.onExit; Guide.hide(); CrysHint.hide(); setCombatRules({}); G = null; boardEl = null; if (cb) cb(); }

function showRules() {
  modal(`<h3>전투 규칙 요약</h3>
  <ol class="rules-list">
    <li><b>보충</b> — 턴이 시작되면 두 플레이어 모두 핸드를 6장까지 뽑고, 뽑은 장수만큼(최소 1) 생명이 줄어듭니다.</li>
    <li><b>에테르</b> — 처음에는 0입니다. 핸드 1장을 누른 뒤 왼쪽 아래 구슬을 눌러 결정으로 바치면(첫 턴부터 턴당 1장, 최대 ${RULES.maxCrystals}개) 결정마다 바로, 그리고 매 턴 에테르 1을 냅니다. Lv N 카드의 비용은 에테르 N. 남은 에테르는 넘어가지 않습니다.</li>
    <li><b>유지비</b> — 레벨 아이콘의 빈 칸 수가 유지비입니다. 소환할 때는 레벨만큼 에테르를 내고, 유닛이 살아남으면 다음 턴부터 에테르가 유지비만큼 빠집니다. 준비를 마칠 때 모자라면 유지비가 큰 유닛부터 소각됩니다. <span>유지비는 턴을 시작할 때 냅니다 — 그 턴에 유닛이 사라져도 낸 에테르는 돌아오지 않습니다.</span></li>
    <li><b>공격 준비</b> — 공격자가 유닛·공격 마법·공용 마법을 빈 칸에 올립니다 (핸드 더블클릭 = 왼쪽부터 빈 칸). 아이템은 공격·방어 준비 어느 때나 클래스가 맞는 내 유닛에 장착하며(아이템 이름 옆 [○○ 전용]이 유닛 오른쪽 아래 열의 클래스 아이콘과 같으면 장착, [공용]은 누구에게나), 유지비가 없습니다.</li>
    <li><b>방어 준비</b> — 방어자가 공격자의 유닛 배치를 보고 유닛·방어 마법·공용 마법을 올립니다. 마법은 뒷면이라 상대에게 보이지 않습니다.</li>
    <li><b>전투</b> — 공격 유닛이 1번 칸부터 차례로 상대의 맨 앞 유닛과 싸웁니다. <b>맞붙을 때마다 공격하는 유닛의 코인을 던집니다</b>(앞면 50%). <b>방어하는 유닛의 코인은 그 전투에서 처음 맞붙을 때 한 번만</b> 던지고, 전투가 끝날 때까지 그 결과를 그대로 씁니다. <b>한 번 정해진 코인은 마법으로도 바뀌지 않습니다</b>(코인 뒷면 · 운명은 아직 던지지 않은 코인에만). 유닛의 공격·방어·체력 코인은 순번이 같으면 동전 하나라 함께 앞·뒷면이 됩니다(공격 2개·방어 1개면 동전 2개). 장착한 아이템의 코인도 함께 세고, 동전은 최대 5개입니다. 내 코인은 내가 <b>"운명 봉인"</b>으로, 상대 코인은 상대가 세웁니다(5초가 지나면 저절로 멈춤). 양쪽이 멈추면 나온 대로 스탯이 바뀐 뒤 공격 → 반격이 이어집니다. 피해 = 공격 − 방어(최소 0). 쓰러진 유닛과 쓴 마법은 그 자리에서 부서지고 남은 카드는 바로 왼쪽으로 당겨집니다. 피해는 그 턴 안에서만 쌓이고, 턴이 끝나면 회복됩니다.</li>
    <li><b>코인 뒤집기</b> — 코인이 멈춘 뒤, 내 유닛의 <b>뒷면 코인</b>(− 코인은 <b>앞면 코인</b>)<b>을 누르면 에테르 1</b>을 내고 그 코인만 다시 던집니다. 맞붙을 때마다 한 번(이미 정해진 방어 코인은 다시 던질 수 없음). 준비 단계에서 남겨 둔 에테르를 여기에 씁니다 (남은 에테르는 다음 턴으로 넘어가지 않습니다).</li>
    <li><b>멀리건</b> — 경기 시작 때 한 번, 시작 핸드에서 고른 카드를 덱에 되돌리고 같은 장수를 새로 뽑습니다. 생명은 줄지 않습니다.</li>
    <li><b>마법 발동</b> — 마법도 대기열의 한 자리입니다. 양쪽 마법이 동시에 발동할 수 있으면 공격 마법 → 방어 마법 번갈아 발동합니다. "적 유닛 N"은 상대 대기열의 맨 앞 N기, "아군 유닛 N"은 이 마법 뒤의 아군 유닛 N기입니다(마법 칸은 건너뜀).</li>
    <li><b>피해와 체력 −</b> — "체력 −N"(대부분의 마법 · 사격 · 화상 등)은 방어와 상관없이 체력을 깎습니다. "피해"(맞붙기 · 반격 · 투척 · 연쇄 · 물리 피해 마법)는 방어만큼 줄어든 뒤 체력을 깎습니다. 보호막과 가호는 둘 다 막습니다.</li>
    <li><b>되살림 · 환영 · 빼앗기</b> — 마법으로 부른 유닛·환영·화약통은 빈 칸이나 그 마법 자리에 서며, 공격 턴이면 차례가 왔을 때 공격합니다(화약통 등 움직이지 않는 소환물은 제외). 환영·소환물은 부서져도 소각장에 남지 않습니다.</li>
    <li><b>계략 마법</b> — 핸드를 겨냥하는 마법. 공격·방어 준비 어느 때나, 칸 없이 내는 즉시 발동하고 소각 더미로 갑니다. 핸드 카드에 건 스탯 변화는 그 카드가 전장에 나와도 이 판 내내 남습니다.</li>
    <li><b>스탯 표시 · 코인으로 쓰러짐</b> — 숫자 옆 <b>🔒 고정</b>은 증가·감소 효과를 모두, <b>▲ 버팀</b>은 감소 효과를, <b>▼ 눌림</b>은 증가 효과를 받지 않습니다(증가·감소 효과 = 마법·특수능력·코인·저주로 스탯이 오르내리는 것). 셋 다 받은 피해는 그대로 쌓이므로 체력만큼 피해를 입으면 쓰러집니다. 코인 때문에 체력이 0 이하가 되면 그 유닛은 쓰러져 소각 더미로 갑니다.</li>
    <li><b>직접 공격</b> — 막을 유닛이 없으면 공격 유닛의 레벨만큼 생명이 줄어듭니다. 대신 직접 공격을 받은 쪽은 <b>다음 턴에 에테르 +1</b>을 일시적으로 얻습니다 (한 턴에 한 번, 그 턴에만).</li>
    <li><b>셔플</b> — 내 준비 단계에 핸드 전부를 덱에 넣고 섞어 같은 장수를 다시 뽑습니다. 한 턴에 한 번, 생명 −1. 그 턴에 카드를 전장에 올렸거나 소각했으면 할 수 없습니다.</li>
    <li><b>승패</b> — 생명이 0 아래로 깎이거나 덱이 0이 되면 패배합니다(생명 0까지는 계속 싸울 수 있음). 동시에 그렇게 되면 다음 턴에 공격하는 쪽이 패배합니다.</li>
  </ol>`, [{ label: "닫기", value: true, cls: "primary" }], { cls: "wide" });
}

function showResult() {
  if (G.cfg.replayView) return replayResult();   // v3.46 다시보기: 보상 · 정산 없이 끝
  if (typeof BLog !== "undefined") BLog.end(G);   // v3.20.1 전투 로그: 판 끝 상태 · 결과
  const w = G.players[G.winner];
  const won = G.mode === "ai" ? G.winner === 0 : G.online ? G.winner === G.me : true;
  const reward = typeof onMatchEnd === "function" ? onMatchEnd(G) : null;
  const econ = econSettle(G);
  if (G.quit) { exitMatch(); return; }   // 나가기: 정산만 하고 결과 화면 없이 나간다
  /* 2026-11-28 (사용자) 전장 보기 = 이 판 다시보기(onMatchEnd가 남긴 기록 — 컴퓨터와 대전 · 순례 · 원정만, 온라인은 없음). 전투 로그 단추는 뺐다 */
  const rp0 = typeof Replays !== "undefined" && !G.online ? Replays.all()[0] : null, rp = rp0 && G.cfg.seed != null && rp0.seed === (G.cfg.seed >>> 0) && rp0.turn === G.turn ? rp0 : null;
  const wrap = document.createElement("div");
  wrap.className = "result " + (won ? "win" : "lose");
  if (typeof FEEL !== "undefined") FEEL.play(won ? "victory" : "defeat");
  wrap.innerHTML = `<div class="res-inner">
    <p class="res-eyebrow">${G.mode === "ai" || G.online ? (won ? "THE ETHER BENDS TO YOUR WILL" : "THE ETHER FADES") : "THE DUEL IS DECIDED"}</p>
    <h2 class="res-title">${won ? "VICTORY" : "DEFEAT"}</h2>
    <p class="res-sub">${G.mode === "hotseat" || G.online ? esc(w.name) + " 승리 · " : ""}${esc(G.reason)}</p>
    <div class="res-stats"><span>라운드 <b>${roundOf(G.turn)}</b></span><span>턴 <b>${G.turn}</b></span><span>${esc(G.players[0].name)} 생명 <b>${G.players[0].life}</b></span><span>${esc(G.players[1].name)} 생명 <b>${G.players[1].life}</b></span></div>
    ${econ ? `<div class="res-gold"><span>${econ.pending ? "이번 판 수입 (예상)" : "이번 판 수입"}</span><b>+${fmtGold(econ.total)}</b><div class="rg-rows"><span>부서진 카드 ${fmtGold(econ.broken)} × ${econ.won ? ECON.winMul : ECON.loseMul}${econ.rate != null && econ.rate !== 1 ? ` × ${+(econ.rate * 100).toFixed(2)}%` : ""} = <i>${fmtGold(econ.bonus)}</i></span><span>전투 중 2% <i>${fmtGold(econ.earned)}</i></span>${econ.pach ? `<span>작은 게임 <i>${fmtGold(econ.pach)}</i></span>` : ""}${econ.lucky && econ.lucky.k === "gold" ? `<span class="rg-lucky">행운 · 환석 조각 <i>${fmtGold(econ.lucky.gold)}</i></span>` : ""}<span>지갑 <i>${fmtGold(Store.gold())}</i></span></div></div>` : ""}
    ${econ && econ.skip ? `<p class="res-check${econ.pending ? " pending" : ""}">${econ.pending ? "⏳ " : ""}${esc(econ.skip)}</p>` : ""}
    ${econ && econ.lucky && econ.lucky.k === "card" && CARDS[econ.lucky.id] ? `<div class="res-lucky"><p><b>행운</b> 환석이 빛나더니 카드 한 장을 내놓았다 — <span class="grade-${econ.lucky.grade}">${GRADES[econ.lucky.grade] ? GRADES[econ.lucky.grade].name : ""}</span> 「${esc(CARDS[econ.lucky.id].name)}」${econ.lucky.gold ? ` (이미 다 가져서 ${fmtGold(econ.lucky.gold)})` : ""}</p>${cardHTML(CARDS[econ.lucky.id], { size: "md" })}</div>` : ""}
    ${econ && typeof LevelUI !== "undefined" ? LevelUI.resultHTML(econ.xp != null ? econ.xp : econ.total) : ""}
    ${reward ? `<div class="res-reward"><p>보상으로 카드 1장을 얻었습니다</p>${cardHTML(CARDS[reward], { size: "md" })}</div>` : ""}
    <div class="res-btns">${G.cfg.exp ? `<button class="btn primary" data-r="lobby">${won ? "원정 계속" : "원정으로"}</button>` : G.cfg.pil ? `<button class="btn" data-r="home">나가기</button><button class="btn primary" data-r="lobby">순례길로</button>` : `<button class="btn primary" data-r="lobby">${G.online && typeof Rooms !== "undefined" && Rooms.inRoom() ? "방으로" : "대기실로"}</button><button class="btn" data-r="again">한 번 더</button>`}${rp ? `<button class="btn ghost" data-r="board" title="이 판을 처음부터 다시 봅니다 — 속도 ×1 ~ ×4">전장 보기</button>` : ""}</div>
  </div>`;
  document.body.appendChild(wrap);
  if (econ && typeof LevelUI !== "undefined") LevelUI.playResult(wrap);
  if (typeof FEEL !== "undefined") {   // 2026-11-15 수입 · 얻은 카드 (등급별 공개 소리)
    if (econ && econ.total > 0) setTimeout(() => FEEL.play("gold_get", .7), 1200);
    const lk = econ && econ.lucky && econ.lucky.k === "card" ? econ.lucky.grade : null;
    const rg = lk || (reward ? gradeOf(CARDS[reward]) : null);
    const rk = { rare: "reveal_rare", epic: "reveal_epic", unique: "reveal_unique", special: "reveal_special" }[rg];
    if (lk || reward) setTimeout(() => FEEL.play(rk || "card_get"), 1900);
  }
  /* 다시보기에서 돌아오면 G는 이미 비어 있다(g0 · 그 onExit로 이어 간다) */
  const g0 = G, cb0 = G.onExit;
  const leave = home => { if (G === g0) { if (home) g0.onExit = null; exitMatch(); } else if (!home && cb0) cb0(); if (home) { App.screen = null; showLobby(); } };
  wrap.addEventListener("click", e => {
    const b = e.target.closest("[data-r]"); if (!b) return;
    if (b.dataset.r === "board") { wrap.style.display = "none"; Replays.view(rp, { back: "결과로", onExit: () => { wrap.style.display = ""; } }); return; }
    wrap.remove();
    if (b.dataset.r === "lobby") leave(false);
    else if (b.dataset.r === "home") leave(true);
    else if (b.dataset.r === "again" && g0.online) { Online.rematch(); }
    else if (b.dataset.r === "again") { const cfg = Object.assign({}, g0.cfg); startMatch(cfg); }
  });
}
