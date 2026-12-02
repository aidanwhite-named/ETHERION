/* ETHERION 정답 기록기의 "사람 흉내 봇" — 판의 사람 쪽(isAI false)을 둔다.
   자기 시드 난수(mulberry32, 판의 난수와 따로)로 그때 둘 수 있는 행동 하나를 고른다:
     멀리건(시작 핸드의 무작위 부분 집합) · REPLAY_ACTS 7가지(actPlace · actEquip · actCrystal · actBurnHand · actBurnField · actMove · actShuffle)
     · 핸드 순서 바꾸기(화면의 handReorder처럼 한 장을 빼서 다른 자리에 끼움 — p.hand만 바뀐다) · 준비 완료
     · 전투 중 코인 다시 던지기(화면 coinClash가 허락하는 것만: 손해 본 면 · 0 < p < 1 · 에테르 1 이상 · 고정된 방어 코인 아님 · 교전마다 한 쪽 한 번).
   봇은 고르기만 한다. 실제로 두는 것은 record.js의 driver가 게임의 함수(REPLAY_ACTS · actMulligan · replayCoins)로 한다 — G를 직접 고치지 않는다.

   makeBot(seed) -> { mulligan(p, api) -> [uid], prep(p, api, k) -> 수 | { ready: true }, coin(p, who, groups, api) -> group | null, failed() }
     prep의 수: { fn, a }(REPLAY_ACTS 이름 · 인자) 또는 { order: [uid …] }(새 핸드 순서)
     k = 이번 준비 단계에서 이미 고른 수의 개수(실패한 수 포함). 봇은 MAX_STEPS 수 안에 반드시 준비 완료를 고른다.
   api = vm 안의 게임 함수들(record.js gameApi). */
"use strict";

function mulberry32(a) {
  return function () {
    a |= 0; a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const MAX_STEPS = 16;   // 준비 단계 하나에서 고르는 수의 상한(그 뒤는 준비 완료)
const COIN_P = 0.4;     // 다시 던질 수 있을 때 다시 던지는 비율

function makeBot(seed) {
  const r = mulberry32(seed >>> 0);
  const int = n => Math.floor(r() * n);
  const pick = a => a[int(a.length)];
  /* 무게가 있는 후보 중 하나 */
  const choose = cands => {
    let sum = 0; for (const c of cands) sum += c.w;
    let x = r() * sum;
    for (const c of cands) { x -= c.w; if (x < 0) return c; }
    return cands[cands.length - 1];
  };
  return {
    mulligan(p) {
      return p.hand.filter(() => r() < 0.25).map(it => it.uid);
    },
    prep(p, api, k) {
      if (k >= MAX_STEPS) return { ready: true };
      const hand = p.hand, field = p.field, filled = field.filter(Boolean).length;
      const cands = [{ w: 1 + k * 1.5, make: () => ({ ready: true }) }];
      if (api.crysOpen(p)) cands.push({ w: p.crystals.length < 4 ? 9 : 3, make: () => ({ fn: "actCrystal", a: [pick(hand).uid] }) });
      const playable = hand.filter(it => { const c = api.C(it); return c.type !== "item" && !api.canPlay(p, c); });
      if (playable.length) cands.push({ w: 10, make: () => ({ fn: "actPlace", a: [pick(playable).uid, r() < 0.7 ? null : int(filled + 1)] }) });
      const items = hand.filter(it => { const c = api.C(it); return c.type === "item" && !api.canPlay(p, c); });
      if (items.length) cands.push({ w: 6, make: () => { const it = pick(items), hs = api.equipHosts(p, api.C(it)); return { fn: "actEquip", a: [it.uid, pick(hs).s] }; } });
      if (filled >= 2) cands.push({ w: 1, make: () => { const at = field.map((x, s) => (x ? s : -1)).filter(s => s >= 0), from = pick(at); let to = int(field.length - 1); if (to >= from) to++; return { fn: "actMove", a: [from, to] }; } });
      if (hand.length) cands.push({ w: 0.6, make: () => ({ fn: "actBurnHand", a: [pick(hand).uid] }) });
      if (filled) cands.push({ w: 0.4, make: () => ({ fn: "actBurnField", a: [pick(field.map((x, s) => (x ? s : -1)).filter(s => s >= 0))] }) });
      if (!api.shuffleBlock(p)) cands.push({ w: 0.7, make: () => ({ fn: "actShuffle", a: [] }) });
      if (hand.length >= 2) cands.push({ w: 1.2, make: () => {
        const i = int(hand.length); let j = int(hand.length - 1); if (j >= i) j++;
        const u = hand.map(it => it.uid), [x] = u.splice(i, 1); u.splice(j, 0, x);
        return { order: u };
      } });
      return choose(cands).make();
    },
    /* groups: 지금 다시 던질 수 있는 코인 묶음(coinGroups의 원소) — 고르면 그 묶음, 아니면 null */
    coin(p, who, groups) {
      if (!groups.length || r() >= COIN_P) return null;
      return pick(groups);
    }
  };
}

module.exports = { makeBot, mulberry32, MAX_STEPS };
