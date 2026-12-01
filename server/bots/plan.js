/* ETHERION 서버 봇 — 생각한 수를 서버가 받는 수로 (2026-12-01)
   생각하는 일꾼(brain.js)은 전장 자리를 카드 번호(uid)로 적는다(둘 때마다 칸이 밀리므로). 보낼 때 그때 판(view)의 칸 번호로 바꾼다. */
"use strict";

const slotOf = (view, me, uid) => { const f = view.players[me].field; for (let s = 0; s < f.length; s++) if (f[s] && f[s].uid === uid) return s; return -1; };
const inHand = (view, me, uid) => view.players[me].hand.some(x => x && x.uid === uid);

/* 적은 수 하나 → { fn, v } (보낼 수) · null(지금 판에서는 둘 수 없음 — 건너뜀) */
function resolveAct(view, me, a) {
  if (!a || !a.fn) return null;
  if (a.fn === "actEquip") { const s = slotOf(view, me, a.host); return s >= 0 && inHand(view, me, a.uid) ? { fn: a.fn, v: [a.uid, s] } : null; }
  if (a.fn === "actBurnField") { const s = slotOf(view, me, a.host); return s >= 0 ? { fn: a.fn, v: [s] } : null; }
  if (a.fn === "actShuffle") return { fn: a.fn, v: [] };
  if (a.fn === "actMove") return null;   // 자리는 끝에 order로 맞춘다
  if (!Array.isArray(a.v) || !inHand(view, me, a.v[0])) return null;
  return { fn: a.fn, v: a.v.slice(0, 3) };
}
/* 전장 순서를 order(uid 목록)로 맞출 다음 한 수(자리 옮기기) — 다 맞았으면 null.
   actMove(from, to): to 칸에 카드가 있으면 그 자리에 끼우고 사이가 한 칸씩 밀린다 */
function nextMove(view, me, order) {
  if (!Array.isArray(order)) return null;
  const f = view.players[me].field, cur = f.filter(Boolean).map(x => x.uid);
  const want = order.filter(u => cur.includes(u)).concat(cur.filter(u => !order.includes(u)));
  for (let i = 0; i < want.length; i++) {
    if (cur[i] === want[i]) continue;
    const from = slotOf(view, me, want[i]), to = slotOf(view, me, cur[i]);
    if (from < 0 || to < 0 || from === to) return null;
    return { fn: "actMove", v: [from, to] };
  }
  return null;
}

module.exports = { resolveAct, nextMove, slotOf };
