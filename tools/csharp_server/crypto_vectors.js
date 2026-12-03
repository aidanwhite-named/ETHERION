/* C# 서버 암호 시험 벡터 만들기 (Task 2) — Node가 만든 값을 C#이 그대로 내는지 본다.
   실행: node tools/csharp_server/crypto_vectors.js  → dotnet/Etherion.Server.Tests/Fixtures/node_vectors.json
   모든 암호 · 소금 · 열쇠는 시험용으로 지어낸 값이다(운영 값이 아님). 운영 config.json · db.json은 읽지 않는다.
   정규화 · 이메일 열쇠 · 풀기 · 가리기는 server/auth.js · server/mailer.js의 함수를 그대로 부른다(고치지 않고 읽기만). */
"use strict";
const crypto = require("crypto");
const fs = require("fs");
const path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const { makeAuth } = require(path.join(ROOT, "server", "auth.js"));
const { mask } = require(path.join(ROOT, "server", "mailer.js"));

const TEST_SECRET = "7e57".repeat(16);          // 시험용 secret (64자 hex)
const TEST_ENC_KEY = "0123456789abcdef".repeat(4);   // 시험용 emailEncKey (64자 hex)
const AUTH = makeAuth({ db: {}, CFG: { secret: TEST_SECRET, emailEncKey: TEST_ENC_KEY }, markDirty() {}, log() {}, limited: () => false, hit() {},
  mailer: { mask, real: false }, hashPw: () => "", checkPw: () => false });

/* server.js hashPw와 같은 모양 — 소금만 정해 둔다 */
const hashWith = (pw, salt) => "scrypt$" + salt + "$" + crypto.scryptSync(String(pw), salt, 32).toString("hex");
const saltOf = i => crypto.createHash("md5").update("test-salt-" + i).digest("hex");   // 32자 hex
const PWS = ["test-password-1", "", "시험용암호입니다", "TEST pw with spaces", "a", "x".repeat(200), "🔑test-이모지-🎴", "tab\tnew\nline", "null\u0000inside", "ÄÖÜ-ß-é",
  "test-pw-" + "가".repeat(100), "1234567890", "\"quotes\" and \\back", "test😀😀", "  lead-trail  ", "日本語テスト", "x".repeat(1000), "ㅎㅎㅎㅎ", "pw$with$dollars", "end"];
const scrypt = PWS.map((pw, i) => ({ pw, salt: saltOf(i), stored: hashWith(pw, saltOf(i)) }));

const EMAILS = ["test@example.com", "Test.User+tag@Example.COM", "한글@example.test", "a.b@c.co", "x_y-z@sub.domain.test", "user@test.io", "u@d.xyz", "long" + "x".repeat(50) + "@example.test", "e@xn--hxa.test", "o'neil@example.test"];
const hmac = EMAILS.map(e => ({ email: e, norm: AUTH.normEmail(e), key: AUTH.emailKey(AUTH.normEmail(e) || e) }));

/* auth.js encEmail과 같은 길 — iv만 정해 둔다 */
function encWith(e, iv) {
  const c = crypto.createCipheriv("aes-256-gcm", Buffer.from(TEST_ENC_KEY, "hex"), iv);
  const ct = Buffer.concat([c.update(e, "utf8"), c.final()]);
  return ["v1", iv.toString("base64url"), c.getAuthTag().toString("base64url"), ct.toString("base64url")].join(".");
}
const enc = EMAILS.map((e, i) => {
  const iv = crypto.createHash("sha256").update("test-iv-" + i).digest().subarray(0, 12);
  const s = encWith(e, iv);
  if (AUTH.decEmail(s) !== e) throw new Error("decEmail 실패 " + e);
  return { email: e, enc: s };
});
/* 풀리지 않아야 하는 것 (decEmail → null) */
const encBad = ["v2" + enc[0].enc.slice(2), enc[0].enc.slice(0, -2), "v1.x.y.z", "", "garbage", enc[1].enc.replace(/\.([^.]*)\./, ".AAAAAAAAAAAAAAAAAAAAAA.")]
  .map(s => ({ enc: s, dec: AUTH.decEmail(s) }));

const MASKS = ["test@example.com", "ab@cd.ef", "a@b", "noatsign", "@example.com", "x@", "한글이름@도메인.한국", "a@b.c.d", "abc@nodot", "a@b@c.d", "", "abc@.com"];
const masks = MASKS.map(e => ({ email: e, mask: mask(e) }));

const NORM = ["  Test@Example.com  ", "a@b.co", "a@b.c", "a b@c.de", "a@b c.de", "a<b@c.de", "a@b.c0m", "a@b.-x", "x".repeat(65) + "@a.bc", "x".repeat(64) + "@a.bc",
  "a@" + "b".repeat(250) + ".cd", "\u00a0a@b.cd\u3000", "\ufeffa@b.cd", "a@b.cd\n", "a\u0085b@c.de", "İ@b.cd", "ΑΣ@b.cd", "ΑΣΑ@b.cd", "a@B.CD", "a,b@c.de", "a@b.ÇD", "null", "x@y.zz\u2028"];
const norm = NORM.map(e => ({ email: e, norm: AUTH.normEmail(e) }));

const TOKENS = ["", "abc", "토큰", "dGVzdC10b2tlbi1mb3ItY3NoYXJw", "x".repeat(100)];
const tokenKey = TOKENS.map(t => ({ token: t, key: crypto.createHash("sha256").update(String(t)).digest("hex") }));

const out = { note: "시험용 값만 — tools/csharp_server/crypto_vectors.js가 만듦", secret: TEST_SECRET, emailEncKey: TEST_ENC_KEY, scrypt, hmac, enc, encBad, masks, norm, tokenKey };
const file = path.join(ROOT, "dotnet", "Etherion.Server.Tests", "Fixtures", "node_vectors.json");
fs.mkdirSync(path.dirname(file), { recursive: true });
fs.writeFileSync(file, JSON.stringify(out, null, 1) + "\n");
console.log("벡터를 썼습니다:", path.relative(ROOT, file), `(scrypt ${scrypt.length} · hmac ${hmac.length} · enc ${enc.length} · mask ${masks.length} · norm ${norm.length} · token ${tokenKey.length})`);
