/* Node 서버와 C# 서버 견주기 (서버 계획 Task 21 — docs/superpowers/plans/2026-12-03-unity-server.md)
   node tools/csharp_server/dual.js [--no-build] [--verbose]

   같은 config.json · 같은 db.json 복사본으로 두 서버를 띄워 같은 요청 줄(가입 · 로그인 · 덱 · 상점 · 교역 · 계정 · 방 · 대기실 · 실패 길)을 보내고,
   가릴 것(토큰 · 시각 · rev · 방 번호 · 해시)만 가린 응답과 끝 db.json을 견준다.
   그다음 C#이 쓴 db.json으로 Node 서버를 켜 로그인 · 스냅샷이 C#과 같은지 본다(되돌리기 길).
   마지막 줄: DUAL OK (요청 N개) 또는 DUAL FAIL */
"use strict";
const path = require("path"), fs = require("fs"), os = require("os");
const cp = require("child_process");
const ROOT = path.join(__dirname, "..", "..");
const CONF = process.env.ETHERION_CS_CONFIG || "Debug";
const DLL = path.join(ROOT, "dotnet", "Etherion.Server", "bin", CONF, "net10.0", "Etherion.Server.dll");
const VERBOSE = process.argv.includes("--verbose");
const sleep = ms => new Promise(r => setTimeout(r, ms));
const AGREE = { terms: true, privacy: true, age14: true };
const ADMIN_PW = "dual-admin-password";

if (!process.argv.includes("--no-build")) {
  const r = cp.spawnSync("dotnet", ["build", path.join(ROOT, "dotnet", "Etherion.Server", "Etherion.Server.csproj"), "-c", CONF, "-nologo", "-v", "q"], { encoding: "utf8" });
  if (r.status !== 0) { console.error(r.stdout + r.stderr); console.error("C# 서버 빌드 실패"); process.exit(1); }
}

const kids = [];
process.on("exit", () => { for (const k of kids) try { k.kill("SIGKILL"); } catch (e) {} });

function freePort() { return 25000 + Math.floor(Math.random() * 4000); }
function dir(name, cfg, db) {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-dual-" + name + "-"));
  fs.writeFileSync(path.join(d, "config.json"), JSON.stringify(cfg));
  if (db != null) fs.writeFileSync(path.join(d, "db.json"), db);
  return d;
}
async function up(kind, d) {
  const cfg = JSON.parse(fs.readFileSync(path.join(d, "config.json"), "utf8")); cfg.port = freePort(); fs.writeFileSync(path.join(d, "config.json"), JSON.stringify(cfg));
  const args = ["--config", path.join(d, "config.json"), "--data", path.join(d, "db.json"), "--no-open"];
  const p = kind === "node" ? cp.spawn(process.execPath, [path.join(ROOT, "server", "server.js")].concat(args), { stdio: ["ignore", "pipe", "pipe"] })
    : cp.spawn("dotnet", [DLL].concat(args, ["--port", String(cfg.port), "--host", "127.0.0.1"]), { stdio: ["ignore", "pipe", "pipe"] });
  kids.push(p); let out = ""; p.stdout.on("data", x => out += x); p.stderr.on("data", x => out += x);
  const base = `http://127.0.0.1:${cfg.port}`;
  for (let i = 0; i < 200; i++) { await sleep(100); try { const r = await fetch(base + "/api/hello"); if (r.ok) break; } catch (e) {} }
  return { kind, base, p, out: () => out, dir: d, tok: {} };
}
async function down(s) {
  const done = new Promise(r => s.p.on("exit", r));
  s.p.kill("SIGINT");   // 저장하고 끝냄
  await Promise.race([done, sleep(5000)]);
}
async function call(s, step) {
  const h = { "Content-Type": "application/json" };
  if (step.as) { const t = s.tok[step.as]; if (t) h.Authorization = "Bearer " + t; }
  const body = step.body === undefined ? undefined : typeof step.body === "function" ? step.body(s) : step.body;
  const r = await fetch(s.base + step.path, { method: body === undefined ? "GET" : "POST", headers: h, body: body === undefined ? undefined : (typeof body === "string" ? body : JSON.stringify(body)) });
  const text = await r.text();
  let j = null; try { j = text ? JSON.parse(text) : null; } catch (e) { j = { raw: text }; }
  if (step.keep && j && j.token) s.tok[step.keep] = j.token;
  if (step.room && j && j.room && j.room.id) s.room = j.room.id;
  return { status: r.status, body: j };
}

/* 가릴 것: 시각 같은 큰 수 · 토큰 · 해시 · 방 · 공지 번호 · rev. 난수를 쓰는 작업(questSync의 오늘 퀘스트 뽑기 등)은 줄에 넣지 않는다 */
const MASK_KEYS = new Set(["token", "rev", "now", "uid", "ticket", "seed", "daily", "weekly"]);   // daily · weekly: 오늘 · 이번 주 퀘스트는 Math.random으로 뽑는다
function mask(v, k) {
  if (k && MASK_KEYS.has(k)) return v == null ? v : "<" + k + ">";
  if (typeof v === "number" && v > 1e12 && v < 1e14) return "<t>";
  if (typeof v === "string") {
    if (/^scrypt\$/.test(v)) return "<hash>";
    if (/^[0-9a-f]{24,}$/i.test(v)) return "<hex>";
    if (/^\d{10,14}$/.test(v)) return "<t>";
    if (k === "id" && /^[0-9a-f]{8}$/.test(v)) return "<id>";   // 방 · 공지 번호(난수)
    return v;
  }
  if (Array.isArray(v)) return v.map(x => mask(x));
  if (v && typeof v === "object") { const o = {}; for (const kk of Object.keys(v)) o[kk] = mask(v[kk], kk); return o; }
  return v;
}
function roomMask(v, a, b) { return JSON.parse(JSON.stringify(v).split(a).join("<room>").split(b).join("<room>")); }

const steps = [];
const S = (name, p, body, as, more) => steps.push(Object.assign({ name, path: p, body, as }, more || {}));
function plan() {
  S("hello", "/api/hello");
  S("가입 실패: 이름", "/api/register", { id: "a<b", pw: "longpassword", groups: ["B1"], agree: AGREE });
  S("가입 실패: 짧은 암호", "/api/register", { id: "가람", pw: "short", groups: ["B1"], agree: AGREE });
  S("가입 실패: 동의 없음", "/api/register", { id: "가람", pw: "longpassword", groups: ["B1"] });
  S("가입 실패: 관리자 이름", "/api/register", { id: "admin", pw: "longpassword", groups: ["B1"], agree: AGREE });
  S("가입 실패: 필멸자", "/api/register", { id: "필멸자1", pw: "longpassword", groups: ["B1"], agree: AGREE });
  S("가입 가람", "/api/register", { id: "가람", pw: "longpassword", groups: ["B1", "G1"], agree: AGREE }, null, { keep: "a" });
  S("가입 미라", "/api/register", { id: "미라", pw: "longpassword", groups: ["A1", "B2"], agree: AGREE }, null, { keep: "b" });
  S("가입 실패: 같은 이름", "/api/register", { id: "가람", pw: "longpassword", groups: ["B1"], agree: AGREE });
  S("로그인 실패", "/api/login", { id: "가람", pw: "wrongpassword" });
  S("로그인 없는 이", "/api/login", { id: "없는이", pw: "wrongpassword" });
  S("로그인 가람", "/api/login", { id: "가람", pw: "longpassword" }, null, { keep: "a" });
  S("관리자 로그인", "/api/login", { id: "admin", pw: ADMIN_PW }, null, { keep: "adm" });
  S("필멸자(닫힘)", "/api/guest", {});
  S("깨진 몸", "/api/login", "{not json");
  S("세션 없음", "/api/me");
  S("없는 주소", "/api/nothing", {}, "a");
  S("me", "/api/me", undefined, "a");
  S("account", "/api/account", undefined, "a");
  S("billing catalog", "/api/billing/catalog");
  S("billing order", "/api/billing/order", { sku: "x" }, "a");
  S("ops 덱 · 초안 · soft · 실패", "/api/ops", { cid: "pc", ops: [
    { seq: 1, fn: "setDraft", args: ["B1", { "B1-02": 2 }, "초안"] }, { seq: 2, fn: "draftAdd", args: ["B1", "B1-05"] }, { seq: 3, fn: "clearDraft", args: ["B1"] },
    { seq: 4, fn: "soft", args: [{ fields: { opt: { bgm: "off" }, gold: 1e9, pw: "x" } }] }, { seq: 5, fn: "valueOf" }, { seq: 6, fn: "addGold", args: [100, "x"] },
    { seq: 7, fn: "grantGroup", target: "미라", args: ["B3"] }, { seq: 8, fn: "clearDraft", target: "미라", args: ["A1"] }, { seq: 9, fn: "saveDeck", args: ["B1", { "B1-02": 1 }, "짧은 덱"] },
    { seq: 10, fn: "buyCard", args: ["B1-02"] }, { seq: 11, fn: "sellCard", args: ["B1-02"] }, { seq: 13, fn: "titleSet", args: ["x"] },
    { seq: 14, fn: "soft", args: [{ patch: true, drop: ["opt"], fields: { n: 1 } }] }] }, "a");
  S("ops 다시 보냄", "/api/ops", { cid: "pc", ops: [{ seq: 3, fn: "soft", args: [{ fields: { again: 1 } }] }] }, "a");
  S("ops 관리자", "/api/ops", { cid: "adm", ops: [{ seq: 1, fn: "grantGroup", target: "미라", args: ["B3"] }, { seq: 2, fn: "shopSet", args: ["B1-02", { on: true }] }, { seq: 3, fn: "restock" }] }, "adm");
  S("trade board", "/api/trade", { fn: "board", args: [{}] }, "a");
  S("trade mine", "/api/trade", { fn: "mine" }, "a");
  S("trade held", "/api/trade", { fn: "held" }, "a");
  S("trade notices", "/api/trade", { fn: "notices" }, "a");
  S("trade readAll", "/api/trade", { fn: "readAll" }, "a");
  S("trade create(새 모험가)", "/api/trade", { fn: "create", args: [{ give: { shards: 10 }, want: { cards: { "B1-02": 1 } } }] }, "a");
  S("trade liveSettle(새 모험가)", "/api/trade", { fn: "liveSettle", args: [{ shards: 10 }, {}, "미라", "k1"] }, "a");
  S("trade 모르는", "/api/trade", { fn: "sweep" }, "a");
  S("trade 관리자", "/api/trade", { fn: "create", args: [{}] }, "adm");
  S("account password 실패", "/api/account/password", { pw: "newpassword1" }, "a");
  S("account password 틀림", "/api/account/password", { pw: "newpassword1", cur: "zzzzzzzzzz" }, "a");
  S("account password", "/api/account/password", { pw: "newpassword1", cur: "longpassword" }, "a");
  S("로그인 새 암호", "/api/login", { id: "가람", pw: "newpassword1" }, null, { keep: "a" });
  S("account email 실패", "/api/account/email", { email: "bad" }, "a");
  S("room list", "/api/room", { a: "list" }, "a");
  S("room create", "/api/room", { a: "create", title: "가람의 방", pw: "", flag: "B1" }, "a", { room: true });
  S("room create 두 번째", "/api/room", { a: "create", title: "또", flag: "B1" }, "a");
  S("room list 2", "/api/room", { a: "list" }, "b");
  S("room join", "/api/room", s => ({ a: "join", id: s.room, flag: "A1" }), "b");
  S("room chat", "/api/room", { a: "chat", text: "안녕하세요" }, "b");
  S("room flag", "/api/room", { a: "flag", flag: "B2" }, "b");
  S("room ready", "/api/room", { a: "ready", ready: true }, "b");
  S("room poll", "/api/room", { a: "poll", ver: -1 }, "a");
  S("room kick 아닌 이", "/api/room", { a: "kick" }, "b");
  S("room leave", "/api/room", { a: "leave" }, "b");
  S("room 모르는", "/api/room", { a: "zzz" }, "a");
  S("lobby say", "/api/lobby", { a: "say", text: "대기실 안녕" }, "a");
  S("lobby notices", "/api/lobby", { a: "notices" }, "a");
  S("lobby setNotices 아닌 이", "/api/lobby", { a: "setNotices", list: ["x"] }, "a");
  S("lobby setNotices", "/api/lobby", { a: "setNotices", list: ["공지 하나", "공지 둘"] }, "adm");
  S("lobby poll", "/api/lobby", { a: "poll", n: 0, nv: -1 }, "b");
  S("bots admin 아닌 이", "/api/admin/bots", { want: 1 }, "a");
  S("match 없는 판", "/api/match", { a: "poll", id: "zz" }, "a");
  S("relay 없는", "/api/relay", { a: "recv", code: "zz" }, "a");
  S("account delete 실패", "/api/account/delete", {}, "b");
  S("account delete", "/api/account/delete", { cur: "longpassword" }, "b");
  S("로그인 지운 이", "/api/login", { id: "미라", pw: "longpassword" });
  S("logoutAll", "/api/account/logoutAll", {}, "a");
  S("me 끝", "/api/me", undefined, "a");
  S("logout", "/api/logout", {}, "adm");
  S("logout 뒤", "/api/me", undefined, "adm");
}

function dbView(raw) {
  const d = JSON.parse(raw);
  const o = Object.assign({}, d);
  o.sessions = Object.keys(d.sessions || {}).length;   // 열쇠는 토큰 해시 — 수만
  delete o.rev;
  if (o.users) for (const id of Object.keys(o.users)) { const u = Object.assign({}, o.users[id]); delete u.pw; o.users[id] = u; }
  delete o.limits; delete o.backupAt;
  return mask(o);
}

let bad = 0;
function same(name, a, b) {
  const sa = JSON.stringify(a), sb = JSON.stringify(b);
  if (sa === sb) { if (VERBOSE) console.log("  = " + name); return true; }
  bad++;
  console.log("  ✗ " + name);
  let i = 0; while (i < sa.length && sa[i] === sb[i]) i++;
  console.log("      node: …" + sa.slice(Math.max(0, i - 80), i + 160));
  console.log("      c#  : …" + sb.slice(Math.max(0, i - 80), i + 160));
  return false;
}

(async () => {
  plan();
  const cfg = { adminPassword: ADMIN_PW, openBrowser: false, codeGapSec: 0, host: "127.0.0.1" };
  const N = await up("node", dir("node", cfg, null)), C = await up("cs", dir("cs", cfg, null));
  try {
    for (const st of steps) {
      const rn = await call(N, st), rc = await call(C, st);
      let a = mask(rn), b = mask(rc);
      if (N.room && C.room) { a = roomMask(a, N.room, C.room); b = roomMask(b, N.room, C.room); }
      same(st.name, a, b);
    }
  } finally { await down(N); await down(C); }
  const dbN = fs.readFileSync(path.join(N.dir, "db.json"), "utf8"), dbC = fs.readFileSync(path.join(C.dir, "db.json"), "utf8");
  same("끝 db.json", dbView(dbN), dbView(dbC));
  /* 되돌리기 길: C#이 쓴 db.json으로 Node를 켠다 */
  const back = await up("node", dir("back", cfg, dbC));
  const C2 = await up("cs", dir("cs2", cfg, dbC));
  try {
    for (const st of [{ name: "되돌리기: 로그인", path: "/api/login", body: { id: "가람", pw: "newpassword1" }, keep: "a" }, { name: "되돌리기: me", path: "/api/me", as: "a" },
      { name: "되돌리기: ops", path: "/api/ops", body: { cid: "pc", ops: [{ seq: 15, fn: "soft", args: [{ fields: { after: 1 } }] }] }, as: "a" }]) {
      same(st.name, mask(await call(back, st)), mask(await call(C2, st)));
    }
  } finally { await down(back); await down(C2); }
  if (bad) { if (VERBOSE) console.log(N.out().slice(-3000) + "\n----\n" + C.out().slice(-3000)); console.log(`DUAL FAIL (다름 ${bad}개 / 요청 ${steps.length + 4}개)`); process.exit(1); }
  console.log(`DUAL OK (요청 ${steps.length}개 · 끝 db.json · 되돌리기 3개)`);
  process.exit(0);
})().catch(e => { console.error(e); console.log("DUAL FAIL"); process.exit(1); });
