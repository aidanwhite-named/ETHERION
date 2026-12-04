/* 봇 코인 결정 견주기 — C# ServerBot.NextCoin과 JS botCoin(server/bots/brain.js)이 같은 입력에 같은 자리를 내는지
   node tools/csharp_server/coin_parity.js <덤프.jsonl>
   덤프: C# 서버를 ETHERION_BOT_COIN_DUMP=<파일>로 켜면 봇이 NextCoin을 부를 때마다 { view, me, combat, done, out }을 한 줄씩 적는다.
   JS 쪽은 brain.js와 같은 규칙 문맥(tools/balance/harness)에 brain.js의 botCoin 글을 그대로 넣어 부른다(server/ · js/는 고치지 않음). */
"use strict";
const fs = require("fs"), path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const { load } = require(path.join(ROOT, "tools", "balance", "harness"));
const src = fs.readFileSync(path.join(ROOT, "server", "bots", "brain.js"), "utf8");
const m = src.match(/const EXTRA = `([\s\S]*?)`;\nconst ctx = load/);
if (!m) { console.error("brain.js에서 EXTRA를 찾지 못했습니다"); process.exit(1); }
const ctx = load(path.join(ROOT, "js"), m[1]);

const file = process.argv[2];
if (!file) { console.error("쓰는 법: node tools/csharp_server/coin_parity.js <덤프.jsonl>"); process.exit(1); }
const lines = fs.readFileSync(file, "utf8").split("\n").filter(Boolean);
let same = 0, diff = 0;
for (const [i, ln] of lines.entries()) {
  const j = JSON.parse(ln);
  const js = JSON.parse(ctx.botCoin(j.view, j.me, j.combat, j.done || []));
  const a = JSON.stringify(js), b = JSON.stringify(j.out);
  if (a === b) { same++; continue; }
  diff++;
  if (diff <= 5) console.log(`  ✗ ${i + 1}줄 (턴 ${j.combat && j.combat.turn} · 나 ${j.me} · done ${JSON.stringify(j.done)})\n     JS ${a}\n     C# ${b}`);
}
console.log(`코인 결정 견주기: ${lines.length}개 중 같음 ${same} · 다름 ${diff}`);
process.exit(diff ? 1 : 0);
