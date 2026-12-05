/* ETHERION 서버 (v3.22) — 계정 · 보유 카드 · 덱 · 지갑 · 상점 재고 · 교역소의 정본을 갖는다.
   실행:  node server/server.js        (윈도우는 "ETHERION 서버.bat"를 두 번 누름)
   주소:  http://localhost:8787  — 게임 화면도 이 서버가 내준다. 같은 와이파이의 폰은 http://<이 PC의 IP>:8787

   만든 방식 (docs/SERVER_PLAN.md · docs/SERVER.md)
   - 규칙은 게임 파일을 그대로 쓴다(rules.js). 서버의 Store.data = 서버 DB(data/db.json), Store.save = 디스크에 쓰기.
   - Node는 요청을 하나씩 차례로 처리한다 → 같은 카드 마지막 1장 · 같은 거래에 겹친 요청도 저절로 차례대로(TRADE_API 3장 9).
   - 바깥 꾸러미 없이 Node 기본 기능만 쓴다(npm install 필요 없음). Node 18 이상.

   요청 (모두 JSON, 로그인 뒤에는 머리에 Authorization: Bearer <토큰>)
     GET  /api/hello                    서버인지 확인 (+ data: { v 데이터 버전, minApp 최소 앱 버전, size } — server/databundle.js)
     GET  /api/data?v=<버전>            Unity 앱의 데이터 묶음(카드 · 규칙 Core Data) — 로그인 없이
     POST /api/register {id,pw,groups}  새 모험가 → { ok, token, me, … }
     POST /api/login    {id,pw}         로그인
     POST /api/guest    {}              필멸자(기기마다 하나)
     POST /api/auth/code   {email}        메일로 6자리 코드 (가입했든 아니든 같은 답)            — server/auth.js
     POST /api/auth/verify {email, code}  가입한 주소면 로그인, 아니면 { need: "signup", ticket } → register에 ticket을 넣는다
     POST /api/login    {id,pw}         id 자리에 이메일을 넣어도 된다
     계정(로그인 뒤): GET /api/account · POST /api/account/code | email | password | logoutAll | delete
     결제 대비(꺼져 있음): GET /api/billing/catalog · POST /api/billing/order                 — server/billing.js
     POST /api/logout
     GET  /api/me                       내 데이터 다시 받기(스냅샷)
     POST /api/ops      {cid, ops:[{seq, fn, target, args}]}   Store 작업(덱 저장 · 사기 · 팔기 · 보상 …)을 차례로
     POST /api/trade    {fn, args}      교역소(TradeLocal 함수 이름 그대로)
     POST /api/room     {a, …}          온라인 대전 방: 목록 · 만들기 · 입장 · 준비 · 채팅 · 내보내기 (메모리에만, long-poll)   — server/rooms.js
     POST /api/match    {a, id, …}      서버가 갖는 온라인 판: 수 보내기 · 판 소식 (메모리에만, long-poll)   — server/match.js · matchwork.js
     POST /api/lobby    {a, …}          대기실 채팅(메모리에만, long-poll) · 관리자 공지(db.notices)   — server/lobby.js
     POST /api/relay    {a, code, …}    온라인 대전 중계: 두 기기가 둔 수를 건넴 (메모리에만, long-poll)   — server/relay.js
   스냅샷(모든 응답에 붙음): { me(암호 뺌), stock, unread, rev, now, others(관리자만) } */
"use strict";
const http = require("http");
const fs = require("fs");
const path = require("path");
const os = require("os");
const crypto = require("crypto");
const zlib = require("zlib");
const { load } = require("./rules.js");
const { makeMailer } = require("./mailer.js");
const { makeAuth, AUTH_LIMITS, LEGAL } = require("./auth.js");
const { makeBilling } = require("./billing.js");
const { makeRooms, ROOM_LIMITS } = require("./rooms.js");
const { makeRelay, RELAY_LIMITS } = require("./relay.js");
const { makeMatches, MATCH_LIMITS } = require("./match.js");
const { makeLobby, LOBBY_LIMITS } = require("./lobby.js");
const { makeBundles } = require("./databundle.js");

const VERSION = "3.27";
const ROOT = path.join(__dirname, "..");
const DATA_DIR = path.join(__dirname, "data");
const DB_FILE = path.join(DATA_DIR, "db.json");
const CONFIG_FILE = path.join(__dirname, "config.json");
const WEB_PAGES = ["index.html", "privacy.html", "terms.html"];   // 맨 위 폴더에서 내주는 문서
const WEB_DIRS = ["css", "js", "img", "audio", "fonts"];   // tools/android/build_apk.py의 WEB_DIRS와 같게 (게임 파일만 내준다)
const WEB_SKIP = ["audio/inbox", "audio/sfx_gpt_preview", "audio/sfx/preview_v395", "img/ui/src"].map(p => p.split("/").join(path.sep));   // 2026-11-25 게임에서 안 쓰는 원본 · 미리듣기 (build_apk.py SKIP_DIRS와 같게)

/* ---------- 설정 (처음 실행 때 config.json을 만든다) ---------- */
/* v3.45.2 관리자 암호는 공개 코드에 적힌 값을 쓰지 않는다 — 처음 켤 때 아무도 모르는 암호를 만들어 config.json에만 적는다(화면에 찍지 않음).
   adminFrom: "any" 어디서나 관리자 로그인 · "tailnet" 이 컴퓨터와 Tailscale 안(100.64.0.0/10)에서만 (Funnel · 터널로 들어온 바깥 주소는 거절)
   adminHours: 관리자 로그인이 유지되는 시간(안 쓰면 끝, 기본 720 = 30일, 일반 모험가와 같음) */
/* 2026-11-27 관리자 이름 · 암호 해시: adminId(기본 admin) · adminHash(scrypt 해시 — `node server/admin.js set <이름>`이 적는다. 암호 원문은 어디에도 두지 않는다).
   adminHash가 있으면 그것만 쓰고 adminPassword(옛 방식, 원문)는 보지 않는다 */
const DEFAULT_CONFIG = { port: 8787, host: "0.0.0.0", adminPassword: "", openBrowser: true, backupKeep: 14, adminFrom: "any", adminHours: 720, adminId: "admin", adminHash: "" };
const CONFIG_PATH = (() => { const i = process.argv.indexOf("--config"); return i > 0 ? path.resolve(process.argv[i + 1]) : CONFIG_FILE; })();   // 시험 서버용 따로 설정
function loadConfig() {
  let c = {};
  try { c = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8")); } catch (e) { if (e.code !== "ENOENT") console.error("config.json을 읽지 못했습니다:", e.message); }
  const cfg = Object.assign({}, DEFAULT_CONFIG, c);
  if (!fs.existsSync(CONFIG_PATH)) {
    cfg.adminPassword = crypto.randomBytes(12).toString("base64url");
    fs.writeFileSync(CONFIG_PATH, JSON.stringify(cfg, null, 2) + "\n", { mode: 0o600 });
    console.log(`  관리자 암호를 새로 만들어 ${CONFIG_PATH} 의 adminPassword에 적었습니다. 그 파일을 열어 확인하세요.`);
  }
  /* 계정 열쇠(이메일 찾기 · 암호화, 코드 해시) — 없으면 한 번 만들어 config.json에 적는다. 이 파일은 db.json · 백업과 다른 곳에 따로 보관한다.
     열쇠를 잃으면 이메일 로그인 · 메일 보내기를 못 한다(암호 로그인은 됨) */
  if (!/^[0-9a-f]{64}$/.test(String(cfg.secret || "")) || !/^[0-9a-f]{64}$/.test(String(cfg.emailEncKey || ""))) {
    if (!/^[0-9a-f]{64}$/.test(String(cfg.secret || ""))) cfg.secret = crypto.randomBytes(32).toString("hex");
    if (!/^[0-9a-f]{64}$/.test(String(cfg.emailEncKey || ""))) cfg.emailEncKey = crypto.randomBytes(32).toString("hex");
    let cur = {}; try { cur = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8")); } catch (e) {}
    try { fs.writeFileSync(CONFIG_PATH, JSON.stringify(Object.assign(cur, { secret: cfg.secret, emailEncKey: cfg.emailEncKey }), null, 2) + "\n", { mode: 0o600 }); console.log(`  계정 열쇠를 새로 만들어 ${CONFIG_PATH} 에 적었습니다(secret · emailEncKey). 이 파일을 따로 안전하게 보관하세요.`); }
    catch (e) { console.error("config.json에 계정 열쇠를 적지 못했습니다:", e.message); }
  }
  if (process.env.PORT) cfg.port = +process.env.PORT;
  if (process.argv.includes("--no-open")) cfg.openBrowser = false;
  const pi = process.argv.indexOf("--port"); if (pi > 0) cfg.port = +process.argv[pi + 1];
  const di = process.argv.indexOf("--data"); if (di > 0) cfg.dataFile = path.resolve(process.argv[di + 1]);
  return cfg;
}
/* 공개 코드에 적힌 옛 기본값(etherion) · 짧은 암호면 관리자 로그인을 막는다 (v3.45.2) */
function adminPwProblem() {
  if (!ADMIN_NAME_OK) return "관리자 이름(adminId)이 올바르지 않습니다";
  { const o = Object.prototype.hasOwnProperty.call(db.users, ADMIN_NAME) ? db.users[ADMIN_NAME] : null; if (o && !o.admin) return `「${ADMIN_NAME}」은 이미 있는 모험가 이름입니다 — 다른 관리자 이름을 정하세요`; }
  if (CFG.adminHash) return /^scrypt\$[0-9a-f]{32}\$[0-9a-f]{64}$/.test(String(CFG.adminHash)) ? null : "관리자 암호 해시(adminHash)가 깨졌습니다 — node server/admin.js set 으로 다시 정하세요";
  const pw = String(CFG.adminPassword || "");
  if (!pw) return "관리자 암호가 정해지지 않았습니다";
  if (pw === "etherion" || pw === R.ADMIN_PW) return "관리자 암호가 공개된 기본값(etherion)입니다";
  if (pw.length < 10) return "관리자 암호가 10자보다 짧습니다";
  return null;
}
const CFG = loadConfig();
const ADMIN_NAME = String(CFG.adminId || "admin").trim();   // 관리자로 로그인하는 이름 (db.users의 열쇠이기도 하다)
const ADMIN_NAME_OK = ADMIN_NAME.length >= 2 && ADMIN_NAME.length <= 16 && /^[\p{L}\p{N}\p{M} _\-·.]+$/u.test(ADMIN_NAME) && !/^(손님|필멸자)/.test(ADMIN_NAME);
const sameName = (a, b) => String(a).toLowerCase() === String(b).toLowerCase();
const DB_PATH = CFG.dataFile || DB_FILE;
const BACKUP_DIR = path.join(path.dirname(DB_PATH), "backup");   // 데이터 파일 옆 backup/

/* ---------- 규칙 (게임 파일) ---------- */
const R = load();
const { Store, TradeLocal } = R;
TradeLocal.server = true;   // v3.44 실시간 거래는 서버가 양쪽을 맞춰 한 번에 · 새 모험가 거래 제한

/* ---------- DB ---------- */
function emptyDB() { return { v: 1, created: Date.now(), users: {}, session: null, chat: [], stock: {}, shop: null, trade: null, sessions: {}, rev: 0 }; }
function readDB() {
  try {
    const db = JSON.parse(fs.readFileSync(DB_PATH, "utf8"));
    return Object.assign(emptyDB(), db);
  } catch (e) {
    if (e.code === "ENOENT") return emptyDB();
    console.error(`\n!! ${DB_PATH} 를 읽지 못했습니다: ${e.message}\n   data/backup/ 의 최근 파일을 db.json으로 복사하면 되살릴 수 있습니다. 서버를 멈춥니다.`);
    process.exit(1);
  }
}
const db = readDB();
Store.data = db;
let current = null;                                 // 지금 처리 중인 요청의 모험가 (요청은 하나씩 차례로 돈다)
Store.user = () => current;
Store.load = () => {};

let saveTimer = null, dirty = false;
/* v3.29 없앤 강화 카드(6레벨 결과 13장)는 원래 카드 3장씩, v3.29.1 아주 뺀 카드(8레벨 35장)는 상점 값으로 돌려준다 — 한 번 돌려주면 그 뒤로는 0 */
{ const n = Store.refundAllRetiredUpgrades ? Store.refundAllRetiredUpgrades() : 0; if (n > 0) { console.log(`없앤 강화 카드 · 뺀 카드 ${n}장을 돌려줌`); markDirty(); } }
function writeNow() {
  if (saveTimer) { clearTimeout(saveTimer); saveTimer = null; }
  if (!dirty) return;
  dirty = false;
  db.session = null;
  const json = JSON.stringify(db);
  fs.mkdirSync(path.dirname(DB_PATH), { recursive: true });
  const tmp = DB_PATH + ".tmp";
  fs.writeFileSync(tmp, json, { mode: 0o600 });   // 2026-11-29 이 컴퓨터의 다른 사용자가 읽지 못하게 (암호 해시 · 이메일 암호문)
  try { fs.renameSync(tmp, DB_PATH); }
  catch (e) { fs.copyFileSync(tmp, DB_PATH); try { fs.unlinkSync(tmp); } catch (_) {} }   // 윈도우에서 다른 프로그램이 파일을 잡고 있을 때
  backupDaily();
}
function markDirty() { dirty = true; db.rev = (db.rev || 0) + 1; if (!saveTimer) saveTimer = setTimeout(writeNow, 300); }
Store.save = markDirty;

/* 하루에 한 번 data/backup/db-YYYY-MM-DD.json — 최근 backupKeep개만 남긴다 */
function backupDaily() {
  try {
    if (!fs.existsSync(DB_PATH)) return;
    fs.mkdirSync(BACKUP_DIR, { recursive: true });
    const d = new Date(), day = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
    const f = path.join(BACKUP_DIR, `db-${day}.json`);
    if (!fs.existsSync(f)) {
      fs.copyFileSync(DB_PATH, f);
      const all = fs.readdirSync(BACKUP_DIR).filter(x => /^db-\d{4}-\d\d-\d\d\.json$/.test(x)).sort();
      for (const x of all.slice(0, Math.max(0, all.length - CFG.backupKeep))) fs.unlinkSync(path.join(BACKUP_DIR, x));
    }
  } catch (e) { console.error("백업 실패:", e.message); }
}

/* ---------- v3.44 요청 횟수 제한 (암호 대입 · 계정 · 필멸자 마구 만들기 막기) ----------
   Tailscale Funnel · 같은 PC에서 오는 요청은 127.0.0.1로 보이므로, 그때는 프록시가 붙여 주는 X-Forwarded-For의 맨 끝 주소를 쓴다(v3.45.2).
   그 머리가 없으면 "local"로 묶고 넉넉한 한도(LIMITS의 local)를 쓴다 */
const LIMITS = {
  loginFail: { n: 10, ms: 15 * 60e3 },        // 같은 주소에서 암호 틀림 10번 → 15분 쉼
  loginFailId: { n: 20, ms: 15 * 60e3 },      // 같은 이름에 여러 주소에서 20번 → 15분 쉼 (남의 이름을 일부러 잠그기 어렵게 넉넉히)
  register: { n: 3, ms: 24 * 3600e3, local: 30 },   // 같은 주소에서 하루 새 모험가 3명
  guest: { n: 10, ms: 3600e3, local: 60 },    // 같은 주소에서 한 시간 필멸자 10명
  api: { n: 300, ms: 60e3 }                   // 2026-11-25 로그인한 요청(ops · trade · me …): 한 로그인에 1분 300번
};
Object.assign(LIMITS, AUTH_LIMITS);   // 메일 코드 요청 · 틀림 (server/auth.js)
Object.assign(LIMITS, ROOM_LIMITS);   // 2026-11-26 온라인 대전 방: 방 만들기 · 채팅 · 틀린 비밀번호 · 입장 (server/rooms.js)
Object.assign(LIMITS, MATCH_LIMITS);  // 2026-11-29 서버가 갖는 판: 수 보내기 (server/match.js)
Object.assign(LIMITS, LOBBY_LIMITS);  // 2026-12-01 대기실 채팅 · 공지 저장 (server/lobby.js)
Object.assign(LIMITS, RELAY_LIMITS);  // 2026-11-28 대전 중계: 번호 열기 · 들어가기 · 수 주고받기 (server/relay.js)
if (CFG.codeGapSec != null) LIMITS.codeGap.ms = Math.max(0, +CFG.codeGapSec || 0) * 1000;   // 같은 주소로 코드를 다시 받기까지(기본 60초) — 시험용으로 줄일 수 있다
const hits = new Map();
function ipOf(req) {
  const ra = String((req.socket && req.socket.remoteAddress) || "").replace(/^::ffff:/, "");
  const loop = ra === "127.0.0.1" || ra === "::1";
  const xf = String(req.headers["x-forwarded-for"] || "").split(",").map(x => x.trim()).filter(Boolean).pop() || "";   // v3.45.2 맨 끝 = 프록시(Funnel)가 직접 본 주소. 맨 앞은 요청한 쪽이 마음대로 적을 수 있다
  return loop ? (xf.replace(/^::ffff:/, "") || "local") : ra || "?";
}
/* v3.45.2 관리자에게 열린 곳인가: "local"(이 컴퓨터, 프록시 없이) · 127.x · Tailscale 주소(100.64.0.0/10, fd7a:115c:a1e0::/48) */
function insideIp(ip) {
  if (ip === "local" || ip === "::1" || /^127\./.test(ip)) return true;
  const m = /^100\.(\d+)\./.exec(ip); if (m && +m[1] >= 64 && +m[1] <= 127) return true;
  return /^fd7a:115c:a1e0:/i.test(ip);
}
function adminPlaceOk(req) { return CFG.adminFrom !== "tailnet" || insideIp(ipOf(req)); }
function limited(kind, key) {
  const L = LIMITS[kind], k = kind + ":" + key, now = Date.now();
  const arr = (hits.get(k) || []).filter(t => now - t < L.ms); hits.set(k, arr);
  return arr.length >= (key === "local" && L.local ? L.local : L.n);
}
function hit(kind, key) { const k = kind + ":" + key; const arr = hits.get(k) || []; arr.push(Date.now()); hits.set(k, arr); }
setInterval(() => { const now = Date.now(); for (const [k, arr] of hits) { const L = LIMITS[k.split(":")[0]]; if (!arr.some(t => now - t < L.ms)) hits.delete(k); } }, 10 * 60e3);
function sameText(a, b) { const x = Buffer.from(String(a)), y = Buffer.from(String(b)); return x.length === y.length && crypto.timingSafeEqual(x, y); }

/* ---------- 암호 · 토큰 ---------- */
function hashPw(pw) {
  const salt = crypto.randomBytes(16).toString("hex");
  return "scrypt$" + salt + "$" + crypto.scryptSync(String(pw), salt, 32).toString("hex");
}
function checkPw(pw, stored) {
  if (!stored || !stored.startsWith("scrypt$")) return false;
  const [, salt, hex] = stored.split("$");
  const a = crypto.scryptSync(String(pw), salt, 32), b = Buffer.from(hex, "hex");
  return a.length === b.length && crypto.timingSafeEqual(a, b);
}
const tokenKey = t => crypto.createHash("sha256").update(String(t)).digest("hex");
const SESSION_DAYS = 30, GUEST_DAYS = 14, SESSIONS_PER_USER = 10;
const GUEST_OPEN = false;   // 2026-12-01 (사용자) 외부 공개: 로그인 없이 하기(필멸자) 닫음 — /api/guest 거절 · 남은 필멸자 로그인도 끝낸다. 다시 열려면 true   // v3.44 로그인은 30일(필멸자 14일) 안 쓰면 끝, 한 사람 10개까지
function newSession(uid) {
  const mine = Object.keys(db.sessions).filter(k => db.sessions[k].uid === uid).sort((a, b) => db.sessions[a].seen - db.sessions[b].seen);
  for (const k of mine.slice(0, Math.max(0, mine.length - SESSIONS_PER_USER + 1))) delete db.sessions[k];
  const token = crypto.randomBytes(24).toString("base64url");
  db.sessions[tokenKey(token)] = { uid, at: Date.now(), seen: Date.now(), clients: {} };   // v3.27 db에는 토큰의 해시만 — db.json · 백업이 새어도 남의 로그인을 쓸 수 없다
  if (db.users[uid]) db.users[uid].seen = Date.now();   // 마지막으로 들어온 때 (오래 안 온 계정 정리용)
  markDirty();
  return token;
}
/* 안 쓴 지 오래된 로그인인가 — 관리자는 config.json의 adminHours (v3.45.2) */
function sessionOld(s, u, now) {
  const ms = u.admin ? Math.max(1, +CFG.adminHours || 720) * 3600e3 : (u.guest ? GUEST_DAYS : SESSION_DAYS) * 86400e3;
  return now - (s.seen || s.at || 0) > ms;
}
function sessionOf(req) {
  const h = req.headers.authorization || "";
  const m = /^Bearer\s+(\S+)$/.exec(h);
  const key = m ? tokenKey(m[1]) : "";
  const s = m && Object.prototype.hasOwnProperty.call(db.sessions, key) && db.sessions[key];
  if (!s || !Object.prototype.hasOwnProperty.call(db.users, s.uid)) return null;
  if (sessionOld(s, db.users[s.uid], Date.now()) || (!GUEST_OPEN && db.users[s.uid].guest)) { delete db.sessions[key]; markDirty(); return null; }   // 필멸자 입장을 닫았으면 남은 필멸자 로그인도 끝
  s.seen = Date.now();
  { const u = db.users[s.uid]; if (Date.now() - (u.seen || 0) > 86400e3) { u.seen = Date.now(); markDirty(); } }
  return { key, s, u: db.users[s.uid] };
}

/* v3.27 예전 db의 로그인(토큰 원문이 열쇠)을 해시 열쇠로 옮긴다 — 로그인은 그대로 이어진다 */
{ let n = 0; for (const k of Object.keys(db.sessions)) if (!/^[0-9a-f]{64}$/.test(k)) { db.sessions[tokenKey(k)] = db.sessions[k]; delete db.sessions[k]; n++; } if (n) markDirty(); }
/* 이 모험가의 로그인을 모두 끊는다(keep = 남길 하나) */
function dropSessions(uid, keep) { for (const k of Object.keys(db.sessions)) if (db.sessions[k].uid === uid && k !== keep) delete db.sessions[k]; markDirty(); }

/* 오래 안 쓴 로그인 · 필멸자 정리 (켤 때와 6시간마다) */
function pruneSessions() {
  const now = Date.now(); let n = 0, g = 0;
  for (const k of Object.keys(db.sessions)) { const s = db.sessions[k], u = db.users[s.uid]; if (!u || sessionOld(s, u, now)) { delete db.sessions[k]; n++; } }
  const live = new Set(Object.values(db.sessions).map(s => s.uid));
  for (const id of Object.keys(db.users)) if (db.users[id].guest && !live.has(id)) { delete db.users[id]; g++; }
  if (n || g) { log("정리", `끝난 로그인 ${n}개 · 필멸자 ${g}명`); markDirty(); }
  AUTH.prune(); BILL.prune();
}
setTimeout(pruneSessions, 0);   // 2026-11-17 켤 때 정리는 파일을 다 읽은 뒤에 — 바로 부르면 정리할 것이 있을 때 log의 t(404줄)가 아직 없어 서버가 켜지지 않았다
setInterval(pruneSessions, 6 * 3600e3);

/* ---------- 스냅샷: 응답마다 붙이는 내 데이터 ---------- */
/* 기기에 주는 사본: 암호 · 이메일(찾기 열쇠 · 암호문)은 빼고, 가린 주소와 암호가 있는지만 준다. 다른 모험가(관리자 보관소)의 사본에는 이메일을 아예 넣지 않는다 */
const strip = (u, mine) => { const o = JSON.parse(JSON.stringify(u)); delete o.pw; delete o.email; if (mine && !u.guest && !u.admin) o.account = AUTH.publicOf(u); return o; };
function unreadOf(uid) { const box = db.trade && db.trade.notices && db.trade.notices[uid]; return box ? box.filter(n => !n.read).length : 0; }
function snapshot(u) {
  const out = { me: strip(u, true), stock: db.stock || {}, shop: Store.shopCfg(), unread: unreadOf(u.id), rev: db.rev || 0, now: Date.now() };
  if (u.admin) out.others = Object.values(db.users).filter(x => x.id !== u.id).map(x => strip(x));
  return out;
}

/* ---------- 계정 ---------- */
const NAME_RE = /^[\p{L}\p{N}\p{M} _\-·.]+$/u;   // 2026-11-25 새 이름에 쓸 수 있는 글자 (< > " ' & 따위는 뺌)
const GUEST_RE = /^(손님|필멸자)/;   // v3.53 새 계정은 필멸자·XXXX, 예전 손님·XXXX도 그대로
function register(b, ip) {
  const id = String(b.id || "").trim();
  if (GUEST_RE.test(id) || sameName(id, ADMIN_NAME)) return { ok: false, msg: "이 이름은 쓸 수 없습니다." };   // 관리자 이름(config.json adminId)으로는 등록하지 못한다
  if (!NAME_RE.test(id)) return { ok: false, msg: "이름에는 글자 · 숫자 · 띄어쓰기와 _ - · . 만 쓸 수 있습니다." };   // 2026-11-25 이름이 남의 화면에 HTML로 들어가는 길을 미리 막음 (예전 계정은 그대로)
  /* v3.27 이메일 표(ticket: 메일 코드로 확인한 주소) · 암호(8자 이상, 이메일이 있으면 비워도 됨) · 동의 — server/auth.js */
  const chk = AUTH.registerCheck(b, id);
  if (chk.msg) return { ok: false, msg: chk.msg };
  if (limited("register", ip)) return { ok: false, msg: "이 곳에서 오늘 새 모험가를 너무 많이 만들었습니다. 내일 다시 해 주세요." };
  const err = Store.register(id, chk.pw || crypto.randomBytes(12).toString("hex"), b.groups);
  db.session = null;
  if (err) return { ok: false, msg: err };
  const u = db.users[id];
  AUTH.registerDone(u, chk);
  hit("register", ip);
  /* v3.48 친구 초대: 초대한 모험가의 저장한 덱을 7일 체험 덱으로 (js/quests.js inviteApply) */
  const inv = b.invite ? R.ctx.inviteParse(String(b.invite).slice(0, 200)) : null;
  const ir = inv ? Store.inviteApply(u, inv) : null;
  log("등록", id, (b.groups || []).join(" · "), ir ? (ir.ok ? `· 초대 ${ir.from} ${ir.group}` : `· 초대 실패: ${ir.msg}`) : "");
  return Object.assign({ ok: true, token: newSession(id), invite: ir }, snapshot(u));
}
/* 관리자 계정(db.users[ADMIN_NAME], admin: true) — 없으면 게임과 같은 모양으로 만든다. 관리자 이름을 바꿨으면 옛 admin 계정(덱 · 설정)을 그 이름으로 옮긴다.
   관리자는 "칸"이 아니라 역할이다: 모든 카드는 Store.allCards(u.admin)가 그때그때 주므로 새 카드가 생겨도 손댈 것이 없다 */
function adminUser() {
  let u = Object.prototype.hasOwnProperty.call(db.users, ADMIN_NAME) ? db.users[ADMIN_NAME] : null;
  if (u) return u.admin ? u : null;
  if (ADMIN_NAME !== R.ADMIN_ID && db.users[R.ADMIN_ID] && db.users[R.ADMIN_ID].admin) { dropSessions(R.ADMIN_ID); u = db.users[R.ADMIN_ID]; }
  else { Store.login(R.ADMIN_ID, R.ADMIN_PW); db.session = null; u = db.users[R.ADMIN_ID]; }
  delete db.users[R.ADMIN_ID];
  u.id = ADMIN_NAME; delete u.pw; db.users[ADMIN_NAME] = u;
  markDirty();
  return u;
}
/* 켤 때: 지금 관리자 이름이 아닌 관리자 계정 · 암호가 바뀐 관리자의 로그인을 끊는다 */
function adminSweep() {
  const tag = crypto.createHash("sha256").update(ADMIN_NAME + "|" + String(CFG.adminHash || CFG.adminPassword || "")).digest("hex").slice(0, 16);
  const changed = db.adminTag !== tag; let n = 0;
  for (const k of Object.keys(db.sessions)) { const u = db.users[db.sessions[k].uid]; if (u && u.admin && (changed || u.id !== ADMIN_NAME)) { delete db.sessions[k]; n++; } }
  if (changed) { db.adminTag = tag; markDirty(); }
  if (n) { log("관리자", `이름 · 암호가 바뀌어 관리자 로그인 ${n}개를 끊음`); markDirty(); }
}
setTimeout(adminSweep, 0);
function login(b, ip, req) {
  const typed = String(b.id || "").trim().slice(0, 254), pw = String(b.pw || "");
  const byMail = typed.includes("@"), lim = byMail ? AUTH.emailKey(typed.toLowerCase()) : typed.toLowerCase();
  if (limited("loginFail", ip) || limited("loginFailId", lim)) return { ok: false, msg: "암호를 여러 번 틀렸습니다. 15분 뒤에 다시 해 주세요." };   // v3.44
  /* 2026-11-29 기록에는 있는 모험가 이름만 — 이름 칸에 잘못 친 암호 · 이메일이 기록에 남지 않게 */
  const known = !byMail && (Object.prototype.hasOwnProperty.call(db.users, typed) || sameName(typed, ADMIN_NAME));
  const fail = msg => { hit("loginFail", ip); hit("loginFailId", lim); log("로그인 실패", byMail ? "(이메일)" : known ? typed.slice(0, 40) : "(없는 이름)", ip); return { ok: false, msg }; };
  const id = byMail ? AUTH.idOfLogin(typed) : typed.slice(0, 40);   // v3.27 이름 자리에 이메일을 넣어도 된다
  if (byMail) {   // 이메일로는 가입 여부를 알려 주지 않는다 — 없는 주소 · 틀린 암호 · 암호 없는 계정 모두 같은 답
    const u = id ? db.users[id] : null;
    if (!u || u.guest || u.admin || !u.pw || !checkPw(pw, u.pw)) return fail("이메일 또는 암호가 맞지 않습니다. 암호를 정하지 않았다면 '메일 코드로 로그인'을 눌러 주세요.");
    log("로그인", id, "(이메일 + 암호)");
    return Object.assign({ ok: true, token: newSession(id) }, snapshot(u));
  }
  if (sameName(id, ADMIN_NAME) || sameName(id, R.ADMIN_ID)) {
    if (!sameName(id, ADMIN_NAME)) return fail("관리자 암호가 맞지 않습니다.");   // 관리자 이름을 바꿨으면 옛 이름(admin)으로는 못 들어온다
    if (!adminPlaceOk(req)) { log("관리자 로그인 거절", "바깥 주소", ip); return { ok: false, msg: "관리자는 이 주소에서 로그인할 수 없습니다." }; }   // v3.45.2 adminFrom: "tailnet"
    const bad = adminPwProblem();
    if (bad) { log("관리자 로그인 막음", bad + " — node server/admin.js set <이름> 으로 관리자 암호를 정하고 서버를 다시 켜세요."); return fail("관리자 로그인이 꺼져 있습니다. 서버의 관리자 암호를 먼저 바꿔 주세요."); }
    if (!(CFG.adminHash ? checkPw(pw, String(CFG.adminHash)) : sameText(pw, CFG.adminPassword))) return fail("관리자 암호가 맞지 않습니다.");
    const u = adminUser();
    if (!u) return fail("관리자 암호가 맞지 않습니다.");
    log("로그인", u.id, "(관리자)");
    return Object.assign({ ok: true, token: newSession(u.id) }, snapshot(u));
  }
  const u = Object.prototype.hasOwnProperty.call(db.users, id) ? db.users[id] : null;
  if (!u || u.guest) return fail("등록되지 않은 이름입니다. '새 모험가'로 등록해 주세요.");
  if (!u.pw) return fail(u.email ? "암호를 정하지 않은 모험가입니다. '메일 코드로 로그인'으로 들어와 주세요." : "암호가 맞지 않습니다.");
  if (!checkPw(pw, u.pw)) return fail("암호가 맞지 않습니다.");
  log("로그인", id);
  return Object.assign({ ok: true, token: newSession(id) }, snapshot(u));
}
/* 필멸자: 기기(브라우저)마다 하나씩. 모든 카드를 빌려 쓰는 계정이라 거래는 못 한다(게임 규칙 그대로) */
function guest(ip) {
  if (!GUEST_OPEN) return { ok: false, msg: "로그인 없이 하기는 닫았습니다. '새 모험가'로 등록해 주세요." };   // 2026-12-01 (사용자) 외부 공개: 필멸자 입장 닫음
  if (limited("guest", ip)) return { ok: false, msg: "필멸자 입장이 너무 잦습니다. 잠시 뒤에 다시 해 주세요." };   // v3.44
  hit("guest", ip);
  let id;
  do id = "필멸자·" + crypto.randomBytes(3).toString("hex").toUpperCase().slice(0, 4); while (db.users[id]);
  const decks = {}, owned = {};
  for (const g of R.GROUP_IDS) { decks[g] = R.freshDeck(g); owned[g] = true; }
  db.users[id] = { id, pw: null, admin: false, guest: true, created: Date.now(), group: "B1", owned, collection: {}, decks, stats: { w: 0, l: 0 }, gold: R.ECON.startGold };
  markDirty();
  log("필멸자", id);
  return Object.assign({ ok: true, token: newSession(id) }, snapshot(db.users[id]));
}

/* ---------- Store 작업 ----------
   게임의 Store 함수를 서버에서 그대로 부른다. target = 대상 모험가(보통 나, 관리자는 다른 모험가도).
   trust: 지금은 기기가 정한 보상을 믿고 받는 것(전투 정산 · 수레바퀴 · 원정 보상). 보상 추첨을 서버로 옮기면 빠진다(SERVER_PLAN 2장).
   today: 서버 시계의 오늘 · 어제를 셋째 인자로 넣어 부른다(v3.26 순례 첫 승 — 추첨도 서버). */
const OPS = {
  saveDeck: {}, setDraft: {}, clearDraft: {}, draftAdd: {}, buyCard: { noGuest: true }, sellCard: { noGuest: true },   // v3.44 필멸자는 상점 재고를 건드리지 못한다(모든 카드를 빌려 쓰는 계정)
  grantCard: { adminOrGuest: true }, addGold: { adminOrGuest: true, check: a => +a[0] > 0 && +a[0] <= 100000 ? null : "보상으로 받을 수 있는 조각이 아닙니다." },   // 필멸자는 상점 · 거래 · 온라인 대전을 못 하므로 기기가 센 보상을 그대로 받는다   // v3.39 기기가 정한 보상은 받지 않는다 — 보상은 아래 match · wheel 작업으로 서버가 정한다 (js/rewards.js)
  matchStart: {}, matchArcade: {}, matchEnd: {}, wheelSpin: {},
  pilgrimClaim: { today: true },
  upgradeCard: {},
  fuseRare: {},   // v3.52 고급 3장 → 같은 깃발 레어 1장: 뽑기 · 소모를 서버가 한다 (js/fusion.js)
  questSync: {}, questClaim: {}, questReroll: {}, starClaim: {}, achClaim: {}, bookClaim: {}, titleSet: {}, rankClaim: {},   // v3.46 모험 수첩 (js/quests.js) — 필멸자 · 관리자는 함수가 거절   // v3.28 같은 카드 3장 → 강화 카드 1장 (Store.upgradeCard, js/economy.js)   // v3.26 성로 순례 그날 첫 승(받기 / 뽑기): 날짜는 서버 시계로 검사, 같은 날 두 번은 거절. 카드 추첨도 서버가 한다
  grantGroup: { admin: true }, revokeGroup: { admin: true }, grantAllCards: { admin: true },
  restock: { admin: true, noTarget: true },
  shopSet: { admin: true, noTarget: true }, shopStock: { admin: true, noTarget: true }   // v3.37 관리자 상점: 공개 · 내림 · 기간 판매 · 재고 (js/economy.js)
};
/* 기기가 정하는 칸(전적 · 수레바퀴 표 · 원정 · 경험치 · 설정 따위). 이 밖의 칸(PROTECTED)은 서버만 바꾼다 */
const PROTECTED = new Set(["uid", "email", "agree", "account", "seen", "adult", "id", "pw", "admin", "guest", "created", "group", "owned", "collection", "gold", "ledger", "decks", "drafts", "fresh", "pilClaim", "spins", "pilSrv", "rewardDay", "rewardLog", "xp", "stats", "quests", "ach", "titles", "title", "book", "rank", "trial", "invitedBy", "seals", "orbs", "deck50"]);   // v3.56 덱 50장 옮김 표시   // v3.54 순례의 인장   // v3.48 초대 체험 덱   // v3.46 모험 수첩도 서버만   // v3.44 경험치 · 전적도 서버만 (net.js NET_PROTECTED와 같게)   // v3.39 보상 칸도 서버만
/* v3.45 PC · 폰 동시 접속: 기기는 바뀐 칸만 보낸다(patch) — 서버는 그 칸만 고치고, 기기가 지운 칸(drop)만 지운다.
   예전엔 기기가 가진 칸 전체로 통째로 바꿔서, 한 기기의 옛 사본(순례 · 원정 진행)이 다른 기기의 새 진행을 덮었다.
   patch를 모르는 예전 기기(이미 깐 PC 앱)는 칸 전체를 보내므로 덮어쓰기만 하고 지우지는 않는다. */
const SOFT_MAX_KEYS = 200, SOFT_MAX_BYTES = 1000000;   // 모험가 한 명의 기기 칸: 200개 · 1MB까지
const SOFT_BAD = new Set(["__proto__", "constructor", "prototype", "pw", "email"]);
function softUpdate(u, a) {
  const fields = (a && a.fields && typeof a.fields === "object") ? a.fields : {};
  if (JSON.stringify(fields).length > 300000) return { ok: false, msg: "너무 큽니다." };
  const okKey = k => !PROTECTED.has(k) && !SOFT_BAD.has(k);
  /* 2026-11-25 기기가 정하는 칸 전체에 상한 — 새 칸 이름으로 계속 보내 db.json을 끝없이 키우는 것을 막는다 */
  const next = {};
  for (const k of Object.keys(u)) if (okKey(k)) next[k] = u[k];
  if (a && a.patch) for (const k of (Array.isArray(a.drop) ? a.drop : [])) if (okKey(k)) delete next[k];
  for (const k of Object.keys(fields)) if (okKey(k)) next[k] = fields[k];
  if (Object.keys(next).length > SOFT_MAX_KEYS || JSON.stringify(next).length > SOFT_MAX_BYTES) { log("막음", u.id, "soft 칸이 너무 큼"); return { ok: false, msg: "저장할 칸이 너무 큽니다." }; }
  if (a && a.patch) for (const k of (Array.isArray(a.drop) ? a.drop : [])) if (okKey(k)) delete u[k];
  for (const k of Object.keys(fields)) if (okKey(k)) u[k] = fields[k];
  for (const id of (a.freshDrop || [])) if (u.fresh) delete u.fresh[id];
  markDirty();
  return { ok: true };
}
function runOp(me, op) {
  const fn = String(op.fn || "");
  let args = Array.isArray(op.args) ? op.args : [];
  if (fn === "soft") return softUpdate(me, args[0] || {});
  const spec = Object.prototype.hasOwnProperty.call(OPS, fn) ? OPS[fn] : null;   // 2026-11-28 OPS에 적힌 이름만 — valueOf · constructor 같은 Object.prototype 이름으로 Store(= DB 전체)가 응답에 실려 나가던 구멍
  if (!spec || typeof Store[fn] !== "function") return { ok: false, msg: "모르는 작업입니다: " + fn };
  if (spec.admin && !me.admin) return { ok: false, msg: "관리자만 할 수 있습니다." };
  if (spec.adminOrGuest && !me.admin && !me.guest) return { ok: false, msg: "보상은 서버가 정합니다." };   // v3.39
  if (spec.noGuest && me.guest) return { ok: false, msg: "필멸자 계정은 상점에서 사고팔 수 없습니다. '새 모험가'로 등록해 주세요." };
  if (spec.check) { const e = spec.check(args); if (e) return { ok: false, msg: e }; }
  if (fn === "matchStart") { const bad = BUNDLES.check(reqNow); if (bad) return bad; }   // 7단계 Task 2: 옛 앱 · 옛 데이터로는 검산하는 판을 시작하지 않는다(검산은 서버의 지금 규칙으로)
  if (spec.today) args = [args[0], args[1], R.pilOkDays(Date.now())];   // 기기가 보낸 오늘의 날짜는 서버의 오늘 · 어제여야 한다 (기기가 보낸 셋째 값은 버림)
  if (spec.noTarget) return Store[fn](...args);
  const T = op.target ? (Object.prototype.hasOwnProperty.call(db.users, op.target) ? db.users[op.target] : null) : me;
  if (!T) return { ok: false, msg: "없는 모험가입니다." };
  if (T !== me && !me.admin) return { ok: false, msg: "다른 모험가의 데이터는 바꿀 수 없습니다." };
  const r = Store[fn](T, ...args);
  if (spec.trust || spec.today || fn === "upgradeCard" || fn === "fuseRare" || (fn === "matchArcade" && r && r.orb) || fn === "buyCard" || fn === "sellCard" || fn === "matchEnd" || fn === "wheelSpin" || /Claim$/.test(fn)) logOp(me, fn, args, r);
  return r === undefined ? null : r;
}
function ops(sess, body) {
  const cid = String(body.cid || "").slice(0, 40) || "x";
  const clients = sess.s.clients = sess.s.clients || {};
  const last = clients[cid] ? clients[cid].seq : 0;
  const results = {}; let ack = last;
  for (const op of (Array.isArray(body.ops) ? body.ops.slice(0, 200) : [])) {
    const seq = +op.seq || 0;
    if (seq <= ack) continue;                       // 이미 처리한 작업(다시 보낸 것)은 건너뛴다
    let r;
    try { r = runOp(sess.u, op); } catch (e) { console.error(e); r = { ok: false, msg: "서버에서 처리하다 문제가 생겼습니다." }; }
    results[seq] = r; ack = seq;
  }
  clients[cid] = { seq: ack, at: Date.now() };
  if (Object.values(results).some(r => r && r.pending)) setImmediate(rpQueue);   // v3.40 검산할 판
  const ids = Object.keys(clients); if (ids.length > 12) { ids.sort((a, b) => clients[a].at - clients[b].at); for (const k of ids.slice(0, ids.length - 12)) delete clients[k]; }
  markDirty();
  return Object.assign({ ok: true, results, ack }, snapshot(sess.u));
}

/* ---------- 교역소: TradeLocal 함수를 그대로 (uid = 로그인한 모험가) ---------- */
const TRADE_FNS = new Set(["board", "get", "mine", "held", "notices", "readAll", "create", "offer", "withdraw", "accept", "cancel", "forceEnd", "liveSettle"]);
/* v3.44 실시간 거래: 먼저 온 쪽은 상대 쪽 반영이 올 때까지 잠깐(최대 20초) 응답을 붙잡아 둔다 → 두 기기가 거의 함께 끝을 본다 */
async function tradeWait(sess, body) {
  const out = trade(sess, body);
  if (body.fn !== "liveSettle" || !out.result || !out.result.pending) return out;
  const [, , peer, key] = Array.isArray(body.args) ? body.args : [];
  for (let i = 0; i < 100; i++) {
    await new Promise(r => setTimeout(r, 200));
    const r = TradeLocal.liveResult(sess.u.id, String(peer || ""), String(key || "").slice(0, 80));
    if (r) return Object.assign({ ok: true, result: r }, snapshot(sess.u));
  }
  return Object.assign({ ok: true, result: out.result }, snapshot(sess.u));
}
function trade(sess, body) {
  const fn = String(body.fn || "");
  if (!TRADE_FNS.has(fn)) return { ok: false, msg: "모르는 거래 요청입니다." };
  const args = Array.isArray(body.args) ? body.args : [];
  let result;
  try { result = TradeLocal[fn](sess.u.id, ...args); }
  catch (e) { console.error(e); result = { ok: false, msg: "거래 처리 중 문제가 생겼습니다." }; }
  if (["create", "offer", "withdraw", "accept", "cancel", "forceEnd", "liveSettle"].includes(fn)) log("거래", sess.u.id, fn, result && result.ok ? "→ 됨" : "→ " + (result && result.msg));
  return Object.assign({ ok: true, result }, snapshot(sess.u));
}
/* 기한 정산 시계: 20초마다 (거래 게시판의 기한이 지난 거래를 성사 · 닫기) */
setInterval(() => { current = null; try { const n = TradeLocal.sweep(); if (n) log("거래", `기한 정산 ${n}건`); const k = Store.matchSweep ? Store.matchSweep() : 0; if (k) log("보상", `상대 보고 없는 온라인 판 ${k}개 닫음`); } catch (e) { console.error(e); } }, 20000);

/* ---------- v3.40 판 검산 일꾼 (server/replay.js) ----------
   컴퓨터와 대전 · 순례 판이 끝나면(Store.matchEnd가 m.state = "queued") 일꾼이 판을 다시 두고, 그 결과로 Store.matchSettle이 보상을 넣는다.
   일꾼은 따로 돌아서 판을 다시 두는 동안에도 서버는 다른 요청을 받는다. 일꾼이 죽으면 다시 띄운다 */
const { fork } = require("child_process");
const RP = { w: null, ready: false, q: [], busy: null, timer: null };
function rpStart() {
  RP.ready = false;
  RP.w = fork(path.join(__dirname, "replay.js"), [], { stdio: ["ignore", "inherit", "inherit", "ipc"] });
  RP.w.on("message", msg => {
    if (msg && msg.ready) { RP.ready = true; return rpQueue(); }
    if (!RP.busy || !msg || msg.jid !== RP.busy.jid) return;
    clearTimeout(RP.timer); const job = RP.busy; RP.busy = null;
    rpDone(job, msg); rpNext();
  });
  RP.w.on("exit", () => { const job = RP.busy; RP.busy = null; RP.ready = false; if (job) rpDone(job, { error: "일꾼이 멈췄습니다" }); setTimeout(rpStart, 1000); });
}
function rpQueue() {
  for (const id in db.matches || {}) { const m = db.matches[id]; if (m.state === "queued" && m.job && !m.sent && !RP.q.some(j => j.mid === id)) RP.q.push({ jid: id + ":" + Date.now(), mid: id }); }
  rpNext();
}
function rpNext() {
  if (!RP.ready || RP.busy || !RP.q.length) return;
  const j = RP.q.shift(), m = db.matches && db.matches[j.mid]; if (!m || m.state !== "queued" || !m.job) return rpNext();
  RP.busy = j; m.sent = true;
  RP.w.send(Object.assign({ jid: j.jid }, m.job));
  RP.timer = setTimeout(() => { log("검산", "시간 넘김 — 일꾼을 다시 띄움"); try { RP.w.kill(); } catch (e) {} }, 120000);
}
function rpDone(job, res) {
  const m = db.matches && db.matches[job.mid]; if (!m) return;
  const u = db.users[m.uid]; if (!u) return;
  current = u;
  try {
    const c = m.job && m.job.claim, mism = c && res && !res.error && ((res.winner === 0) !== !!c.won);
    const r = R.Store.matchSettle(u, job.mid, res);
    log("검산", u.id, res.error ? "실패: " + res.error : `${res.winner === 0 ? "승" : "패"} ${res.turn}턴 부서짐 ${res.broken.length}${mism ? " (기기의 말과 다름)" : ""}`, r && r.gold != null ? `→ +${r.gold} 조각${r.winCard ? " · 카드 " + (R.CARDS[r.winCard] ? R.CARDS[r.winCard].name : r.winCard) : ""}${r.skip ? " (" + r.skip + ")" : ""}` : "");
  } catch (e) { console.error(e); } finally { current = null; }
  markDirty();
}
for (const id in db.matches || {}) if (db.matches[id].state === "queued") db.matches[id].sent = false;   // 서버를 다시 켜면 못 끝낸 검산을 다시
rpStart();

/* ---------- 기록 ---------- */
const t = () => { const d = new Date(), p = n => String(n).padStart(2, "0"); return `${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}`; };
function log(...a) { console.log(`[${t()}]`, ...a); }
function logOp(me, fn, args, r) {
  const ok = r && r.ok === false ? "→ " + r.msg : "";
  const name = id => (R.CARDS[id] ? R.CARDS[id].name : id);
  if (fn === "buyCard") log("상점", me.id, `구매 ${name(args[0])}`, r && r.ok ? `×${r.n} (${r.price} 조각)` : ok);
  else if (fn === "sellCard") log("상점", me.id, `판매 ${name(args[0])}`, ok);
  else if (fn === "addGold") log("보상", me.id, `+${args[0]} 조각 (${args[1] || ""})`);
  else if (fn === "grantCard") log("보상", me.id, `카드 ${name(args[0])}`, r ? "" : "(이미 최대)");
  else if (fn === "matchEnd") log("보상", me.id, r && r.pending ? "판 끝 → 검산 대기" : r && r.ok ? `판 끝 ${r.won ? "승" : "패"} +${r.gold} 조각${r.winCard ? " · 카드 " + name(r.winCard) : ""}${r.skip ? " (" + r.skip + ")" : ""}` : "→ " + (r && r.msg));
  else if (fn === "wheelSpin") log("보상", me.id, r && r.ok ? `수레바퀴 ${r.kind}${r.gold ? " +" + r.gold : ""}${r.card ? " 카드 " + name(r.card) : ""}${r.orb ? " · 운명의 구슬" : ""}` : "→ " + (r && r.msg));
  else if (/^(quest|star|ach|book|rank)Claim$/.test(fn)) log("수첩", me.id, fn, args.join(" "), r && r.ok ? `→ +${r.gold || 0} 조각${r.card ? " · 카드 " + name(r.card) : ""}${r.spins ? " · 표 " + r.spins : ""}${r.title ? " · 칭호 " + r.title : ""}` : "→ " + (r && r.msg));
  else if (fn === "upgradeCard") log("강화", me.id, `${name(args[0])}`, r && r.ok ? "→ 됨" : "→ " + (r && r.msg));
  else if (fn === "fuseRare") log("승화", me.id, `${name(args[0])} ×3${args[1] ? " + 운명의 구슬" : ""}`, r && r.ok ? `→ ${r.grade === "unique" ? "유니크 " : ""}${name(r.got)} (${Math.round(r.p * 1000) / 10}%)` : "→ " + (r && r.msg));
  else if (fn === "matchArcade" && r && r.orb) log("보상", me.id, "운명의 구슬 (파친코)");
  else if (fn === "pilgrimClaim") log("순례", me.id, `첫 승 ${args[1]} ${args[0] === "gamble" ? "뽑기" : "받기"}`, r && r.ok ? (r.k === "card" ? `→ ${r.grade} ${name(r.id)}${r.gold ? ` (다 가져서 ${r.gold} 조각)` : ""}` : `→ ${r.gold} 조각`) : "→ 거절: " + (r && r.msg));
}

/* ---------- v3.27 계정(메일 코드 · 암호) · 결제 대비 틀 ---------- */
const MAILER = makeMailer(CFG.mail, log);
const AUTH = makeAuth({ db, CFG, markDirty, log, limited, hit, mailer: MAILER, hashPw, checkPw });
const BILL = makeBilling({ db, CFG, markDirty, log,
  grant: (u, give, why) => { if (give && give.gold > 0) Store.addGold(u, give.gold, why); },
  takeBack: (u, give, why) => { const n = (give && give.gold) || 0; if (!n) return true; if (Store.gold(u) < n) return false; Store.addGold(u, -n, why); return true; } });
AUTH.migrate();
/* ---------- 2026-11-26 온라인 대전 방 (server/rooms.js) — 메모리에만, 서버를 다시 켜면 사라진다 ---------- */
/* 2026-11-28 대전 중계 (server/relay.js) — 서버 모드의 대전 수는 PeerJS 대신 서버가 건넨다 */
const RELAY = makeRelay({ limited, hit });
/* 2026-11-29 서버가 갖는 온라인 판 (server/match.js) — 시드 · 덱 · 판정은 서버만. 판이 끝나면 보상 · 전적 · 등급도 서버가 아는 결과로 넣는다 */
const MATCHES = makeMatches({ log, limited, hit, onEnd: (m, res) => {
  current = null;
  try { Store.matchSrvEnd(db.users[m.uids[0]], db.users[m.uids[1]], { winner: res.winner, turns: res.turn, broken: res.broken || [], kills: res.kills || [0, 0], decks: m.decks.map(d => d.cards), id: m.id }); }
  catch (e) { console.error(e); }
  markDirty();
} });
const ROOMS = makeRooms({ R, log, limited, hit, hashPw, checkPw, relay: RELAY, match: MATCHES, clientCheck: req => BUNDLES.check(req) });
/* 2026-12-01 대기실 채팅(메모리에만) · 공지(db.notices, 관리자만 고침) — server/lobby.js */
const LOBBY = makeLobby({ db, log, limited, hit, markDirty });
/* 7단계 Task 2: Unity 앱의 데이터 묶음 · 최소 앱 버전 (server/databundle.js). 켤 때 한 번 읽는다 — Core Data를 바꾸면 서버를 다시 켠다 */
const BUNDLES = makeBundles({ root: ROOT, dataDir: path.dirname(DB_PATH), log });
BUNDLES.load();
let reqNow = null;                                   // 지금 처리 중인 요청(앱 버전 머리글을 보려고 — ops는 차례로 돈다)
/* 2026-12-01 서버 봇 (server/bots) — 방을 열고 들어온 사람과 둔다. config.json "bots": 0~5 (1분마다 다시 읽음) 또는 --bots N */
const BOT_ARG = (() => { const i = process.argv.indexOf("--bots"); return i > 0 ? process.argv[i + 1] : null; })();
const BOTS = require("./bots").makeBots({ R, db, ROOMS, MATCHES, log, markDirty, cfgPath: CONFIG_PATH, fixed: BOT_ARG });
/* 메일 코드 확인: 가입한 주소면 로그인, 아니면 가입 표 */
function authVerify(b, ip) {
  const r = AUTH.authVerify(b, ip);
  if (!r.ok || !r.user) return r;
  if (r.user.admin || r.user.guest) return { ok: false, msg: "이 계정은 메일 코드로 들어올 수 없습니다." };
  return Object.assign({ ok: true, token: newSession(r.user.id) }, snapshot(r.user));
}
/* 탈퇴: 계정 · 로그인 · 소식 · 못 끝낸 판을 지운다. 낸 주문이 있으면 그 장부만 계정 번호로 5년 남는다(billing.detach) */
function wipeUser(u) {
  BILL.detach(u);
  dropSessions(u.id);
  ROOMS.forget(u.id); MATCHES.forget(u.id); LOBBY.forget(u.id);
  if (db.trade && db.trade.notices) delete db.trade.notices[u.id];
  for (const id in db.matches || {}) if (db.matches[id].uid === u.id) delete db.matches[id];
  delete db.users[u.id];
}
async function account(sess, route, body, ip) {
  const u = sess.u, others = () => dropSessions(u.id, sess.key);
  if (route === "/api/account") return Object.assign({ ok: true, account: AUTH.publicOf(u), orders: BILL.list(u.uid), mail: MAILER.real });
  let r;
  if (route === "/api/account/code") r = await AUTH.accountCode(u, body, ip);
  else if (route === "/api/account/email") r = AUTH.accountEmail(u, body, ip, others);
  else if (route === "/api/account/password") r = AUTH.accountPassword(u, body, ip, others);
  else if (route === "/api/account/logoutAll") { others(); log("모든 기기에서 나감", u.id); r = { ok: true }; }
  else if (route === "/api/account/delete") { r = AUTH.accountDelete(u, body, ip, id => TradeLocal.held(id).held, wipeUser); if (r.ok) return r; }
  else return { ok: false, msg: "없는 주소입니다." };
  return r.ok ? Object.assign(r, snapshot(u)) : r;
}

/* ---------- HTTP ---------- */
const MIME = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".json": "application/json; charset=utf-8",
  ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".webp": "image/webp", ".gif": "image/gif", ".svg": "image/svg+xml", ".ico": "image/x-icon",
  ".ogg": "audio/ogg", ".mp3": "audio/mpeg", ".wav": "audio/wav", ".m4a": "audio/mp4", ".woff2": "font/woff2", ".woff": "font/woff", ".ttf": "font/ttf", ".otf": "font/otf" };
function cors(res) {
  res.setHeader("Access-Control-Allow-Origin", "*");
  res.setHeader("Access-Control-Allow-Headers", "Authorization, Content-Type");
  res.setHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
  /* 2026-11-25 보안 머리: 내용 종류 추측 막기 · 다른 사이트의 iframe에 넣기 막기 · 주소 새는 것 줄이기 */
  res.setHeader("X-Content-Type-Options", "nosniff");
  res.setHeader("X-Frame-Options", "SAMEORIGIN");
  res.setHeader("Content-Security-Policy", "frame-ancestors 'self'; object-src 'none'; base-uri 'self'");
  res.setHeader("Referrer-Policy", "strict-origin-when-cross-origin");
}
function send(res, code, obj) {
  const body = JSON.stringify(obj);
  res.writeHead(code, { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" });
  res.end(body);
}
/* 데이터 묶음 내려주기: 버전이 없으면 지금 것, 있으면 그 버전(보관한 것). gzip을 받는 쪽엔 줄여서 */
const BUNDLE_GZ = new Map();   // 버전 → 줄인 묶음 (몇 벌만)
function bundleGz(v, text) {
  if (!BUNDLE_GZ.has(v)) { if (BUNDLE_GZ.size >= 4) BUNDLE_GZ.delete(BUNDLE_GZ.keys().next().value); BUNDLE_GZ.set(v, zlib.gzipSync(Buffer.from(text, "utf8"))); }
  return BUNDLE_GZ.get(v);
}
function sendBundle(req, res, url) {
  const v = (/[?&]v=([0-9a-f]{16})\b/.exec(url) || [])[1] || "";
  const text = BUNDLES.text(v);
  if (text == null) return send(res, 404, { ok: false, msg: "그 버전의 데이터가 없습니다.", data: BUNDLES.info() });
  const head = { "Content-Type": "application/json; charset=utf-8", "Cache-Control": v ? "public, max-age=31536000, immutable" : "no-store", "X-Etherion-Data": v || BUNDLES.info().v };
  if (/\bgzip\b/.test(String(req.headers["accept-encoding"] || ""))) { res.writeHead(200, Object.assign(head, { "Content-Encoding": "gzip" })); return res.end(bundleGz(v || BUNDLES.info().v, text)); }
  res.writeHead(200, head); res.end(text);
}
function readBody(req) {
  return new Promise((ok, bad) => {
    let n = 0; const chunks = [];
    req.on("data", c => { n += c.length; if (n > 1e6) { bad(new Error("too big")); req.destroy(); } else chunks.push(c); });
    req.on("end", () => { if (!n) return ok({}); try { ok(JSON.parse(Buffer.concat(chunks).toString("utf8"))); } catch (e) { bad(e); } });
    req.on("error", bad);
  });
}
/* ---------- 2026-11-28 빨리 받기: 글 파일은 줄여서 보내고(br · gzip), 바뀌면 주소가 바뀌는 파일은 다시 묻지 않게 ----------
   - 글 파일(html · js · css · json · svg · ttf)은 줄여 보낸다 — js + css 3.8MB → 1MB 안팎. 줄인 것은 메모리에 두고 파일이 바뀌면 다시 줄인다.
   - index.html을 내줄 때 js · css 주소의 ?v= 를 그 파일의 꼬리표(크기-고친 때)로 바꿔 넣는다. 그 꼬리표로 온 요청은 "1년 · 안 바뀜"으로 답한다
     → 다음 접속 때 140개 파일을 하나씩 "바뀌었나?" 묻지 않는다. 파일을 고치면 꼬리표가 달라져 새 주소가 되므로 옛 것이 남지 않는다(index.html의 ?v= 를 손으로 올리지 않아도 된다).
   - 그림 · 소리 · 글꼴은 10분 동안 묻지 않고, 그 뒤 7일까지는 가진 것을 먼저 쓰고 뒤에서 확인한다(바꾼 그림은 그다음 열 때 보인다). 바로 보려면 강력 새로고침(Ctrl+Shift+R) */
const ZIP_EXT = new Set([".html", ".js", ".css", ".json", ".svg", ".ttf", ".otf"]);
const ZIP_MIN = 1024, ZIP_KEEP = 64 * 1024 * 1024;
const zipCache = new Map();   // "br:경로" → { tag, buf }
let zipBytes = 0;
const CACHE_ASK = "no-cache", CACHE_FIXED = "public, max-age=31536000, immutable", CACHE_MEDIA = "public, max-age=600, stale-while-revalidate=604800";
const fileTag = st => st.size.toString(36) + "-" + Math.floor(st.mtimeMs).toString(36);
function encOf(req) {
  const ae = String(req.headers["accept-encoding"] || "");
  return /\bbr\b/.test(ae) ? "br" : /\bgzip\b/.test(ae) ? "gzip" : "";
}
function zipBuf(raw, enc, cb) {
  if (enc === "br") zlib.brotliCompress(raw, { params: { [zlib.constants.BROTLI_PARAM_QUALITY]: 6, [zlib.constants.BROTLI_PARAM_SIZE_HINT]: raw.length } }, cb);
  else zlib.gzip(raw, { level: 7 }, cb);
}
function zipped(full, tag, enc, cb) {
  const key = enc + ":" + full, hit = zipCache.get(key);
  if (hit && hit.tag === tag) return cb(null, hit.buf);
  fs.readFile(full, (err, raw) => {
    if (err) return cb(err);
    zipBuf(raw, enc, (e2, buf) => {
      if (e2) return cb(e2);
      if (hit) zipBytes -= hit.buf.length;
      if (zipBytes + buf.length > ZIP_KEEP) { zipCache.clear(); zipBytes = 0; }
      zipCache.set(key, { tag, buf }); zipBytes += buf.length;
      cb(null, buf);
    });
  });
}
/* index.html: js · css 주소에 파일 꼬리표를 넣은 판. 1초 동안은 만든 것을 다시 쓴다 */
let indexMade = null;
function stampedIndex() {
  if (indexMade && Date.now() - indexMade.at < 1000) return indexMade;
  const html = fs.readFileSync(path.join(ROOT, "index.html"), "utf8").replace(/\b(src|href)="((?:js|css|audio|img)\/[^"?#]+\.(?:js|css))(?:\?[^"#]*)?"/g, (m, attr, rel) => {
    try { return `${attr}="${rel}?v=${fileTag(fs.statSync(path.join(ROOT, rel)))}"`; } catch (e) { return m; }
  });
  const buf = Buffer.from(html, "utf8");
  return indexMade = { at: Date.now(), buf, tag: crypto.createHash("sha1").update(buf).digest("base64url").slice(0, 16), zip: {} };
}
function notChanged(req, etag, mtimeMs) {
  const inm = req.headers["if-none-match"], ims = req.headers["if-modified-since"];
  if (inm) return inm.split(",").some(t => t.trim().replace(/^W\//, "") === etag);
  return !!ims && mtimeMs != null && Date.parse(ims) >= Math.floor(mtimeMs / 1000) * 1000;
}
function sendBuf(req, res, head, buf) {
  head["Content-Length"] = buf.length;
  res.writeHead(200, head);
  res.end(req.method === "HEAD" ? undefined : buf);
}
function serveIndex(req, res) {
  let made;
  try { made = stampedIndex(); } catch (e) { res.writeHead(404); return res.end("Not found"); }
  const enc = encOf(req), etag = `"${made.tag}${enc ? "-" + enc : ""}"`;
  const head = { "Content-Type": MIME[".html"], "Cache-Control": CACHE_ASK, "ETag": etag, "Vary": "Accept-Encoding" };
  if (notChanged(req, etag)) { res.writeHead(304, head); return res.end(); }
  if (!enc) return sendBuf(req, res, head, made.buf);
  head["Content-Encoding"] = enc;
  if (made.zip[enc]) return sendBuf(req, res, head, made.zip[enc]);
  zipBuf(made.buf, enc, (err, buf) => {
    if (err) { delete head["Content-Encoding"]; return sendBuf(req, res, head, made.buf); }
    made.zip[enc] = buf; sendBuf(req, res, head, buf);
  });
}
function serveFile(req, res, urlPath) {
  let rel;
  const qi = urlPath.indexOf("?"), query = qi < 0 ? "" : urlPath.slice(qi + 1);
  try { rel = decodeURIComponent(qi < 0 ? urlPath : urlPath.slice(0, qi)); }
  catch (e) { res.writeHead(400); return res.end("Bad request"); }   // 깨진 % 주소(예: /js/%E0%A4%A)로 서버가 꺼지던 것을 막음
  if (rel === "/" || rel === "") rel = "/index.html";
  const norm = path.normalize(rel).replace(/^[/\\]+/, "");
  const top = norm.split(/[/\\]/)[0];
  if (!WEB_PAGES.includes(norm) && !WEB_DIRS.includes(top)) { res.writeHead(404); return res.end("Not found"); }
  { const low = norm.toLowerCase();   // 2026-11-29 맥 · 윈도는 대소문자를 가리지 않는다 — /audio/INBOX/… 로 돌아 들어오던 길
    if (WEB_SKIP.some(d => low === d || low.startsWith(d + path.sep))) { res.writeHead(404); return res.end("Not found"); } }
  if (norm === "index.html") return serveIndex(req, res);
  const full = path.join(ROOT, norm);
  if (!full.startsWith(ROOT + path.sep)) { res.writeHead(403); return res.end(); }
  fs.stat(full, (err, st) => {
    if (err || !st.isFile()) { res.writeHead(404); return res.end("Not found"); }
    /* 2026-11-25 ETag · Last-Modified: 브라우저가 "바뀌었나?"만 묻고(304) 같으면 다시 받지 않는다 (no-cache는 늘 묻기) */
    const ext = path.extname(full).toLowerCase(), tag = fileTag(st), lm = st.mtime.toUTCString();
    const enc = ZIP_EXT.has(ext) && st.size >= ZIP_MIN ? encOf(req) : "";
    const etag = `"${tag}${enc ? "-" + enc : ""}"`;
    const fixed = /(?:^|&)v=([^&]*)/.exec(query);   // index.html에 넣어 준 꼬리표로 온 요청 = 이 주소의 내용은 바뀌지 않는다
    const cache = fixed && fixed[1] === tag ? CACHE_FIXED : /^\.(?:js|css|json|html)$/.test(ext) ? CACHE_ASK : CACHE_MEDIA;
    const head = { "Content-Type": MIME[ext] || "application/octet-stream", "Cache-Control": cache, "ETag": etag, "Last-Modified": lm };
    if (ZIP_EXT.has(ext)) head["Vary"] = "Accept-Encoding";
    if (notChanged(req, etag, st.mtimeMs)) { res.writeHead(304, head); return res.end(); }
    if (enc) return zipped(full, tag, enc, (e2, buf) => {
      if (e2) { res.writeHead(500); return res.end(); }
      head["Content-Encoding"] = enc; sendBuf(req, res, head, buf);
    });
    head["Content-Length"] = st.size;
    res.writeHead(200, head);
    if (req.method === "HEAD") return res.end();
    fs.createReadStream(full).pipe(res);
  });
}

const server = http.createServer(async (req, res) => {
  cors(res);
  if (req.method === "OPTIONS") { res.writeHead(204); return res.end(); }
  const url = req.url || "/";
  if (!url.startsWith("/api/")) {
    try { return serveFile(req, res, url); }
    catch (e) { console.error(e); if (!res.headersSent) res.writeHead(500); return res.end(); }
  }
  const route = url.split("?")[0];
  let body = {};
  if (req.method === "POST") { try { body = await readBody(req); } catch (e) { return send(res, 400, { ok: false, msg: "요청을 읽지 못했습니다." }); } }
  current = null;
  try {
    if (route === "/api/hello") return send(res, 200, { ok: true, etherion: true, version: VERSION, now: Date.now(), auth: { code: true, mail: MAILER.real, emailRequired: AUTH.emailRequired(), pwMin: AUTH.PW_MIN }, legal: LEGAL, data: Object.assign(BUNDLES.info(), CFG.updateUrl ? { update: String(CFG.updateUrl) } : {}) });
    if (route === "/api/data" && req.method === "GET") return sendBundle(req, res, url);
    if (route === "/api/auth/code" && req.method === "POST") return send(res, 200, await AUTH.authCode(body, ipOf(req)));
    if (route === "/api/auth/verify" && req.method === "POST") return send(res, 200, authVerify(body, ipOf(req)));
    if (route === "/api/billing/catalog") return send(res, 200, BILL.catalog());
    if (route === "/api/register" && req.method === "POST") return send(res, 200, register(body, ipOf(req)));
    if (route === "/api/login" && req.method === "POST") return send(res, 200, login(body, ipOf(req), req));
    if (route === "/api/guest" && req.method === "POST") return send(res, 200, guest(ipOf(req)));
    const sess = sessionOf(req);
    if (!sess) return send(res, 401, { ok: false, auth: false, msg: "로그인이 필요합니다. (서버의 세션이 끝났습니다)" });
    if (sess.u.admin && !adminPlaceOk(req)) return send(res, 403, { ok: false, msg: "관리자는 이 주소에서 쓸 수 없습니다." });   // v3.45.2 adminFrom: "tailnet" — 관리자 토큰이 바깥에서 쓰이면 거절
    if (route === "/api/relay" && req.method === "POST") { const out = await RELAY.handle(sess.u, body, req); if (out === null) return res.end(); return send(res, 200, out); }   // 2026-11-28 대전 중계 — 판 하나에 요청이 많아 api 한도 대신 relayMsg 한도
    if (route === "/api/match" && req.method === "POST") { const out = await MATCHES.handle(sess.u, body, req); if (out === null) return res.end(); return send(res, 200, out); }   // 2026-11-29 서버가 갖는 판 — 수가 많아 api 한도 대신 matchAct 한도
    if (route === "/api/lobby" && req.method === "POST") { const out = await LOBBY.handle(sess.u, body, req); if (out === null) return res.end(); return send(res, 200, out); }   // 2026-12-01 대기실 채팅 · 공지 — long-poll이라 api 한도 대신 lobbyChat 한도
    if (limited("api", sess.key)) return send(res, 429, { ok: false, msg: "요청이 너무 잦습니다. 잠시 뒤에 다시 해 주세요." });
    hit("api", sess.key);
    current = sess.u;
    if (route === "/api/room" && req.method === "POST") { const out = await ROOMS.handle(sess.u, body, req); if (out === null) return res.end(); return send(res, 200, out); }   // 2026-11-26 방 (poll은 방이 바뀔 때까지 붙잡는다 — 기기가 먼저 끊으면 null)
    if (route === "/api/admin/bots" && req.method === "POST") return send(res, 200, sess.u.admin ? BOTS.admin(body, sess.u.id) : { ok: false, msg: "관리자만 할 수 있습니다." });   // 2026-12-01 관리자 설정: 서버 봇 켜기 · 끄기 · 수 (server/bots)
    if (route === "/api/logout" && req.method === "POST") { ROOMS.forget(sess.u.id); delete db.sessions[sess.key]; markDirty(); log("나감", sess.u.id); return send(res, 200, { ok: true }); }
    if (route === "/api/me") return send(res, 200, Object.assign({ ok: true }, snapshot(sess.u)));
    if (route === "/api/account" || (route.startsWith("/api/account/") && req.method === "POST")) return send(res, 200, await account(sess, route, body, ipOf(req)));
    if (route === "/api/billing/order" && req.method === "POST") return send(res, 200, BILL.create(sess.u, body.sku));
    if (route === "/api/ops" && req.method === "POST") { reqNow = req; try { return send(res, 200, ops(sess, body)); } finally { reqNow = null; } }
    if (route === "/api/trade" && req.method === "POST") { const out = await tradeWait(sess, body); return send(res, 200, out); }
    return send(res, 404, { ok: false, msg: "없는 주소입니다." });
  } catch (e) {
    console.error(e);
    return send(res, 500, { ok: false, msg: "서버에서 문제가 생겼습니다. 잠시 뒤에 다시 해 주세요." });   // 2026-11-25 자세한 내용은 서버 기록에만
  } finally { current = null; }
});

function lanAddrs() {
  const out = [];
  for (const list of Object.values(os.networkInterfaces())) for (const a of list || []) if (a.family === "IPv4" && !a.internal) out.push(a.address);
  return out;
}
function shutdown() { console.log("\n저장하고 끝냅니다…"); try { dirty = true; writeNow(); } catch (e) { console.error(e); } process.exit(0); }
process.on("SIGINT", shutdown);
process.on("SIGTERM", shutdown);
/* 요청 하나에서 놓친 오류가 서버 전체를 끄지 않게 — 기록만 남긴다 */
process.on("unhandledRejection", e => { console.error("[놓친 오류]", e); });
/* 2026-11-29 시계 작업(방 · 중계 정리, long-poll 끝내기) 안에서 난 오류도 서버를 끄지 않는다 — 요청은 하나씩 따로 돌아 다음 요청에 영향이 없다 */
process.on("uncaughtException", e => { console.error("[놓친 오류]", e); });

server.on("error", e => {
  if (e.code === "EADDRINUSE") console.error(`\n!! ${CFG.port}번 포트를 이미 쓰고 있습니다. 서버가 이미 켜져 있는지 보거나, server/config.json의 port를 바꾸세요.`);
  else console.error(e);
  process.exit(1);
});
server.maxConnections = Math.max(50, +CFG.maxConnections || 1000);   // 2026-11-29 동시에 붙는 연결 상한 (연결만 열어 두고 서버를 붙잡는 것을 막음)
server.listen(CFG.port, CFG.host, () => {
  backupDaily();
  const url = `http://localhost:${CFG.port}`;
  console.log(`\n  ETHERION 서버 v${VERSION}`);
  console.log(`  게임 주소   ${url}`);
  for (const ip of lanAddrs()) console.log(`  같은 와이파이  http://${ip}:${CFG.port}`);
  console.log(`  데이터      ${DB_PATH}  (모험가 ${Object.keys(db.users).length}명)`);
  console.log(`  규칙        게임 파일 ${R.files.length}개 · 카드 ${R.CARD_LIST.length}종`);
  { const bad = adminPwProblem(); console.log(`  관리자      ${bad ? "꺼짐 — " + bad + " (node server/admin.js set <이름>)" : ADMIN_NAME + (CFG.adminHash ? " / 암호 해시(config.json adminHash — node server/admin.js set 으로 바꿈)" : " / server/config.json의 adminPassword")}${CFG.adminFrom === "tailnet" ? " · 이 컴퓨터와 Tailscale 안에서만" : ""}`); }
  console.log(`  메일        ${MAILER.real ? MAILER.provider + " — 인증 코드를 메일로 보냄" : "시험(코드를 이 창에 찍음) — 바깥에 열 때는 config.json의 mail을 채우세요"}${AUTH.emailRequired() ? " · 가입에 이메일 필수" : ""}`);
  console.log(`  끄기        이 창에서 Ctrl + C\n`);
  if (CFG.openBrowser) {
    const cmd = process.platform === "win32" ? `start "" "${url}"` : process.platform === "darwin" ? `open "${url}"` : null;
    if (cmd) require("child_process").exec(cmd);
  }
});
