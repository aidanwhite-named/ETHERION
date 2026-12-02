/* ETHERION 짠 전투 기록 — golden/crafted/specs.json의 전투를 기준 JS(b7deed93)로 기록해 golden/crafted/fights.jsonl.gz에 쓴다.
   node tools/oracle/crafted.js
   무작위 정답 묶음(scenarios.js)에 나올 수 없는 갈래(지난 턴에서 넘어온 keep · 드문 짝)를 사람이 짠다. C# Fights_Crafted_MatchGolden이
   Ported 문 없이 모든 줄을 돌므로, 줄마다 그때까지 옮긴 코드만 쓰게 짠다(뒤 Task가 줄을 더하고 시험의 수를 고친다).

   specs.json = [{ id, task, why, seed, ai, turn, sides: [편 0, 편 1] }]. task · why는 사람이 읽는 것(줄에는 들지 않는다).
     편: { field: [유닛 …] } + 바꿀 Side 값(life · group · burn · fell · crystals · reload · bonus · light …).
         기본은 scenarios.js mkSide와 같게 { idx, name: "P"+idx, life: 30, crystals: [], burn: [], reload: 0, bonus: 0, group: "B1" }, 칸은 RULES.slots까지 null.
     유닛: "카드 id" | { id, item?: "아이템 id", keep?: { … }, summoned?: 턴, hc?: { fear|plague: n } }. uid는 7000001부터 편 0 → 편 1 차례(mkSide와 같음), 아이템은 { id, coins: [] }.
         keep이 있으면 기준 JS resetTurn으로 t를 만든 뒤 t.keep을 넣는다(기록기 fight()가 다시 resetTurn해도 keep은 남는다 — 지난 턴에서 넘어온 값).
         summoned가 있으면 it.summoned(전장에 오른 턴 — 이번 턴이면 [경계의 화살]이 본다, Task 12).
         hc가 있으면 it.hc(핸드에서 걸린 [저주] — 기록기 fight()의 resetTurn이 a1HandCurseIn으로 keep.curse에 옮긴다, Task 12).
   줄 꼴은 record.js fights와 같다(set "crafted") — 줄마다 replayFight(새 vm 문맥). */
"use strict";
const fs = require("fs");
const path = require("path");
const zlib = require("zlib");
const { assertBaseline } = require("./load");
const R = require("./record");

const DIR = path.join(__dirname, "golden", "crafted");
const SIDE_UID0 = 7e6;
const SIDE_KEYS = new Set(["field", "life", "group", "burn", "fell", "crystals", "reload", "bonus", "light"]);
const UNIT_KEYS = new Set(["id", "item", "keep", "summoned", "hc"]);

function sidesOf(V, spec) {
  if (!Array.isArray(spec.sides) || spec.sides.length !== 2) throw new Error(`${spec.id}: sides는 둘`);
  const slots = V.ev("RULES.slots"), tu = { n: SIDE_UID0 };
  return spec.sides.map((o, idx) => {
    for (const k in o) if (!SIDE_KEYS.has(k)) throw new Error(`${spec.id}: 편 ${idx}의 모르는 열쇠 ${k}`);
    const s = Object.assign({ idx, name: "P" + idx, life: 30, crystals: [], burn: [], reload: 0, bonus: 0, group: "B1" }, o, { field: [] });
    if (o.field.length > slots) throw new Error(`${spec.id}: 편 ${idx}의 칸이 ${slots}보다 많다`);
    for (const x of o.field) {
      if (x == null) { s.field.push(null); continue; }
      const u = typeof x === "string" ? { id: x } : x;
      for (const k in u) if (!UNIT_KEYS.has(k)) throw new Error(`${spec.id}: ${u.id}의 모르는 열쇠 ${k}`);
      if (!V.api.CARDS[u.id] || (u.item && !V.api.CARDS[u.item])) throw new Error(`${spec.id}: 모르는 카드 ${u.id} / ${u.item}`);
      const it = { uid: ++tu.n, id: u.id, item: u.item ? { id: u.item, coins: [] } : null };
      if (u.summoned != null) it.summoned = u.summoned;
      if (u.hc) it.hc = u.hc;
      if (u.keep) { V.resetTurn(it); it.t.keep = JSON.parse(JSON.stringify(u.keep)); }
      s.field.push(it);
    }
    while (s.field.length < slots) s.field.push(null);
    return s;
  });
}

function main() {
  assertBaseline(["js", "index.html", "server", "tools/balance/harness.js"], "crafted.js");
  const specs = JSON.parse(fs.readFileSync(path.join(DIR, "specs.json"), "utf8"));
  const seen = new Set(), lines = [];
  for (const spec of specs) {
    if (seen.has(spec.id)) throw new Error(`${spec.id}: id가 겹친다`);
    seen.add(spec.id);
    const V = R.context();
    const q = { id: spec.id, set: "crafted", seed: spec.seed, ai: spec.ai, turn: spec.turn, sides: sidesOf(V, spec) };
    const line = R.replayFight(JSON.stringify(q));
    lines.push(line);
    console.log(spec.id + "  " + JSON.parse(line).tags.join(" "));
  }
  const out = path.join(DIR, "fights.jsonl.gz");
  fs.writeFileSync(out, zlib.gzipSync(Buffer.from(lines.join("\n") + "\n", "utf8"), { level: 9 }));
  console.log(`crafted: ${lines.length}줄 → ${path.relative(process.cwd(), out)}`);
}

if (require.main === module) main();
