// node tools/oracle/count_asserts.js > tools/oracle/legacy_counts.json
// 옛 규칙 시험(tools/*/test.js)마다 ok(...) "호출 자리" 수를 센다(정적 — 실행하지 않는다).
// - 낱말 경계 \bok\( 만: `const ok = (cond, msg) =>` 정의는 세지 않고, c.ev(`...ok(...)...`) 같은 글 조각 안의 호출은 센다(진짜 검사다).
// - 반복문 안의 ok( 한 줄은 한 자리다. C# 쪽(Legacy_AssertCountsMatch)도 Ok( + Skip( 호출 자리를 같은 방법으로 센다.
// 결과 JSON: { counts: { 폴더: 수 }, deferred: { 폴더: { count, reason } } } — counts는 C# 클래스가 있어야 하는 파일(R42), deferred는 통째로 미룬 파일.
'use strict';
const fs = require('fs'), path = require('path');

// R42: 통째로 미룬 파일과 까닭(계획에 따라 서버 · 메뉴 계획에서 옮긴다)
const DEFERRED = {
  admin: '서버/화면 (server plan)',
  auth: '서버/화면 (server plan)',
  rooms: '서버/화면 (server plan)',
  resume: '서버/화면 (server plan)',
  match: '서버/화면 (server plan)',
  odds: '규칙서 · odds HTML · pachinko (menu/server plan)',
  pilgrim: '경제 · 진행 (pilgrim-rules.js — server plan)',
  fxlab: 'ok() 호출 0 — 옮길 검사 없음',
  oracle: 'ok() 호출 0 — 옮길 검사 없음 (check()로 묶음 하나씩 — 골든 도구가 대신함)',
};

function countOk(src) { const m = src.match(/\bok\(/g); return m ? m.length : 0; }

function main() {
  const root = path.join(__dirname, '..');
  const counts = {}, deferred = {};
  for (const d of fs.readdirSync(root).sort()) {
    const f = path.join(root, d, 'test.js');
    if (!fs.existsSync(f)) continue;
    const n = countOk(fs.readFileSync(f, 'utf8'));
    if (DEFERRED[d]) deferred[d] = { count: n, reason: DEFERRED[d] };
    else counts[d] = n;
  }
  process.stdout.write(JSON.stringify({ counts, deferred }, null, 2) + '\n');
}
if (require.main === module) main();
module.exports = { countOk, DEFERRED };
