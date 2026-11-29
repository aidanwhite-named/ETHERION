// 2026-11-29 유지비는 턴 시작에 낸다 — 그 턴에 유닛이 사라져도(소각 · 쓰러짐) 에테르가 돌아오지 않는다. node tools/upkeep/test.js
const path = require("path");
const H = require("../balance/harness.js").load(path.join(__dirname, "../../js"));
let bad = 0;
const ok = (c, m) => { console.log((c ? "ok   " : "FAIL ") + m); if (!c) bad++; };
const r = H.ev(`(() => {
  const S = STARTER_DECKS, gs = Object.keys(S);
  startMatch({ mode: "ai", speed: 0, headless: true, p0: { name: "A", group: gs[0], cards: S[gs[0]] }, p1: { name: "B", group: gs[1], cards: S[gs[1]] } });
  const upId = Object.keys(CARDS).find(id => CARDS[id].type === "unit" && CARDS[id].up === 1 && CARDS[id].lv === 2);
  const p = G.players[G.attacker], o = opp(p), out = { upId };
  for (let i = 0; i < 6; i++) p.crystals.push("x");
  const put = () => { const it = mkInst(upId); p.hand.push(it); actPlace(p, it.uid, null); return it; };
  const a = put(), b = put();
  out.t1 = ether(p);
  // 다음 턴(내가 또 준비하도록 공격자를 그대로 두고 턴만 넘김)
  G.turn += 2; beginTurn(); G.phase = G.attacker === p.idx ? "atkPrep" : "defPrep";
  out.start = ether(p); out.upNow = p.upkeepNow; out.log = G.log.filter(l => /유지비/.test(l.t || l.text || l)).map(l => l.t || l.text || l).slice(-2);
  // 1) 내가 소각 → 에테르 그대로
  actBurnField(p, p.field.indexOf(a)); out.afterBurn = ether(p);
  // 2) 쓰러짐(전장에서 빠짐) → 그대로
  p.field[p.field.indexOf(b)] = null; out.afterDie = ether(p);
  // 3) 준비 마침: 이미 낸 몫이라 다른 유닛이 타지 않음
  settleUpkeep(p); out.afterSettle = ether(p);
  // 4) 다음 턴은 남은 유닛(없음) 기준
  G.turn += 2; beginTurn(); out.next = ether(p); out.nextUp = p.upkeepNow; out.total = etherTotal(p);
  // 5) 못 내는 빚: 에테르 1에 유지비 2(빚 1)인데 유지비 유닛 하나가 사라지면 빚만 지우고(0까지, 돌려주지는 않음) 남은 유닛은 타지 않음
  p.crystals.length = 0; p.crystals.push("x"); G.turn += 2;   // 에테르 1 · 유지비 2
  const c1 = mkInst(upId); c1.summoned = 0; const c2 = mkInst(upId); c2.summoned = 0;
  p.field = p.field.map(() => null); p.field[0] = c1; p.field[1] = c2;
  for (const it of [c1, c2]) resetTurn(it, true);
  beginTurn(); out.debt = ether(p);
  p.field[0] = null; settleUpkeep(p); out.debtSettle = ether(p); out.c2Alive = p.field.includes(c2);
  return out;
})()`);
console.log(r);
ok(r.upId, "유지비 1 · 2레벨 유닛 " + r.upId);
ok(r.upNow === 2, "턴 시작 유지비 2를 정함");
ok(r.afterBurn === r.start, `소각해도 에테르 그대로 (${r.start} → ${r.afterBurn})`);
ok(r.afterDie === r.start, `쓰러져도 에테르 그대로 (${r.start} → ${r.afterDie})`);
ok(r.afterSettle === r.start, "준비 마칠 때 바뀌지 않음");
ok(r.nextUp === 0 && r.next === r.total, `다음 턴은 남은 유닛 기준 (유지비 ${r.nextUp}, 에테르 ${r.next}/${r.total})`);
ok(r.debt < 0 && r.debtSettle === 0 && r.c2Alive, `못 낸 몫은 빚으로 안 남음 (${r.debt} → ${r.debtSettle}, 남은 유닛 살아 있음 ${r.c2Alive})`);
process.exit(bad ? 1 : 0);
