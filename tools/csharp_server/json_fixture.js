/* C# JsJson · JsonDb 시험 고정물 만들기 (Task 3) — Node JSON.parse · JSON.stringify의 답을 적어 둔다.
   실행: node tools/csharp_server/json_fixture.js
     → dotnet/Etherion.Server.Tests/Fixtures/js_json.json   (글 → JSON.stringify(JSON.parse(글)) · 들여 쓴 판 · 읽기 실패)
     → dotnet/Etherion.Server.Tests/Fixtures/node_db.json   (server.js writeNow와 같은 길로 쓴 시험용 db — 사람 · 값은 지어낸 것)
   운영 db.json은 읽지 않는다. */
"use strict";
const fs = require("fs");
const path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const OUT = path.join(ROOT, "dotnet", "Etherion.Server.Tests", "Fixtures");

const TEXTS = [
  '"한글 🎴 \\u2028 \\u2029 \\u007f \u2028 \u2029 é"',
  '"\\u0000\\u0001\\b\\f\\n\\r\\t\\u000b\\u001f\\"\\\\\\/"',
  '"\\ud800 lone \\udc00 x \\ud83c\\udfb4 \\uDBFF"',
  '"\\u00e9\\u00E9\\uAC00"',
  "1e21", "1E21", "1e-7", "1e-6", "0.1", "0.30000000000000004", "-0", "-0.0", "0.000001", "123456789012345678901234567890",
  "9007199254740993", "9007199254740992", "-9007199254740993", "1.7976931348623157e308", "5e-324", "1.0", "100", "-1.5e-10", "2e400", "-2e400",
  "123e-20", "1e+21", "999999999999999999999", "0.1e1", "4.35", "1234.5678e10",
  '{"b":1,"a":2,"2":3,"1":4,"01":5,"-1":6,"4294967294":7,"4294967295":8,"1.5":9,"0":10,"":11}',
  '{"a":1,"a":2,"b":3,"a":4}',
  "{}", "[]", '{"x":{},"y":[],"z":[{}],"w":[[]]}', '[null,true,false,[1,[2,{"k":"v"}]]]',
  '  {"ws" : [ 1 , 2 ] }\n\t\r ',
  '{"__proto__":1,"constructor":{"x":null}}',
  '{"users":{"모험가":{"gold":12.5,"cards":{"B1-01":3},"soft":{"k":"\\u2028"}},"123":{"n":-0}}}',
  "true", "false", "null", '""',
];
const BAD = ["{'a':1}", "[1,]", "{a:1}", "NaN", "Infinity", "01", "1.", ".5", "+1", '"\t"', "/*c*/1", "[1 2]", "", " ", "tru", '"\\x"', '{"a":1,}',
  '"\\u12"', "-", "1e", "[", "nul", '{"a" 1}', "\ufeff{}", "1 2", "[1]]", '"abc', "-01", "0x10", "\u00a0 1"];

const cases = TEXTS.map(t => { const v = JSON.parse(t); return { text: t, out: JSON.stringify(v), pretty: JSON.stringify(v, null, 2) }; });
const bad = BAD.map(t => { try { JSON.parse(t); throw new Error("읽혔다: " + t); } catch (e) { if (/읽혔다/.test(e.message)) throw e; return t; } });
fs.writeFileSync(path.join(OUT, "js_json.json"), JSON.stringify({ note: "tools/csharp_server/json_fixture.js가 만듦", cases, bad }, null, 1) + "\n");

/* 시험용 db: server.js emptyDB() + 시작할 때 붙는 키 + 까다로운 사용자 기록 (값은 모두 지어낸 것) */
const db = { v: 1, created: 1764900000000, users: {}, session: { stale: true }, chat: [], stock: { "B1-01": 3, "G2-05": 0 }, shop: null, trade: null, sessions: {}, rev: 41,
  emails: {}, codes: {}, tickets: {}, nameHold: { "옛이름": 1767000000000 }, orders: {}, paidTid: {}, gone: {}, bots: { ids: ["봇하나"], want: 2 }, adminTag: "0123456789abcdef" };
db.users["시험모험가"] = { id: "시험모험가", uid: "u_test1", pw: "scrypt$" + "0".repeat(32) + "$" + "1".repeat(64), gold: 1234, xp: 0.1 + 0.2, groups: ["B1", "G2"],
  cards: { "B1-01": 3, "A1-02": 1 }, decks: { main: [["B1-01", 3]] }, soft: { "설정": { vol: 0.5, big: 1e21, tiny: 1e-7, neg: -0, line: "a\u2028b\u2029c", ctl: "\u0001\u001f\t", emoji: "🎴🐉" } },
  seen: 1764900000123, ledger: [{ at: 1764900000000, d: -50, why: "상점" }] };
db.users["123"] = { id: "123", gold: 0, cards: {}, guest: true };
db.users["admin"] = { id: "admin", admin: true, gold: 999999999999, cards: {} };
db.sessions["a".repeat(64)] = { uid: "시험모험가", at: 1764900000000, seen: 1764900001000, clients: { c1: { seq: 3 } } };
db.trade = { posts: [], seq: 7, notices: { "시험모험가": [{ t: "판매", at: 1 }] } };
db.notices = { ver: 2, list: [{ id: 1, text: "공지\n둘째 줄", at: 1764900000000, by: "admin" }] };
db.matches = { m1: { uid: "시험모험가", state: "queued", sent: true, job: { seed: 12345, log: [[0, 1, 2]] } } };
db.futureKey = { unknown: [1, "x", null] };
/* server.js writeNow: db.session = null; JSON.stringify(db) */
db.session = null;
fs.writeFileSync(path.join(OUT, "node_db.json"), JSON.stringify(db));
console.log("고정물을 썼습니다:", `js_json.json (글 ${cases.length} · 실패 ${bad.length}) · node_db.json`);
