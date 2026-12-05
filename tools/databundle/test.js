/* 데이터 묶음 · 최소 앱 버전 시험 (7단계 Task 2 — server/databundle.js)
   node tools/databundle/test.js   시험용 서버를 임시 폴더의 설정 · 데이터로 띄워 HTTP로 두드린다. 진짜 db.json · 8787 서버는 건드리지 않는다.
   보는 것: 묶음 글이 sync.py(Unity 앱에 든 것)와 같은 셈 · /api/hello의 data · /api/data 내려받기(gzip · 버전 · 없는 버전) ·
            옛 앱 · 옛 데이터의 Unity 앱은 matchStart · 방(만들기 · 입장 · 준비 · 시작)을 거절, 머리글 없는 웹은 그대로 · 버전 견주기 */
"use strict";
const { spawn, execFileSync } = require("child_process");
const fs = require("fs"), os = require("os"), path = require("path"), zlib = require("zlib");
const ROOT = path.join(__dirname, "..", "..");
const B = require(path.join(ROOT, "server/databundle.js"));
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-bundle-"));
const PORT = 22000 + Math.floor(Math.random() * 2000), BASE = `http://127.0.0.1:${PORT}`;
const CONFIG = path.join(TMP, "config.json"), DB = path.join(TMP, "db.json");
let pass = 0, fail = 0, out = "";
const ok = (c, name) => { if (c) pass++; else { fail++; console.log("  ✗ " + name); } };
const sleep = ms => new Promise(r => setTimeout(r, ms));
let HEAD = {};
async function api(method, p, body, token, extra) {
  const r = await fetch(BASE + p, { method, headers: Object.assign({ "Content-Type": "application/json" }, HEAD, extra || {}, token ? { Authorization: "Bearer " + token } : {}), body: body ? JSON.stringify(body) : undefined });
  const j = await r.json(); j.status = r.status; return j;
}
const post = (p, b, t) => api("POST", p, b || {}, t), get = (p, t) => api("GET", p, null, t);
const AGREE = { terms: true, privacy: true, age14: true };

(async () => {
  /* 버전 셈 · 견주기 (서버 없이) */
  const DATA = path.join(ROOT, "unity/Packages/com.etherion.core/Data");
  const text = B.bundleText(B.readDir(DATA)), v = B.versionOf(text);
  const py = execFileSync("python3", ["-c", "import sys; sys.path.insert(0, 'tools/unity'); import sync; sys.stdout.buffer.write(sync.data_bundle())"], { cwd: ROOT, maxBuffer: 64 << 20 });
  ok(py.toString("utf8") === text, "묶음 글이 sync.py(앱에 든 묶음)와 한 글자도 같다");
  ok(/^[0-9a-f]{16}$/.test(v), "데이터 버전 = SHA-256 앞 16자리");
  ok(B.cmpVer("0.1.0", "0.1.0") === 0 && B.cmpVer("0.1.0", "0.2") < 0 && B.cmpVer("1.10.0", "1.9.9") > 0 && B.cmpVer("2", "1.99.99") > 0, "앱 버전 견주기");
  const minApp = JSON.parse(fs.readFileSync(path.join(DATA, "app.json"), "utf8")).minApp;

  fs.writeFileSync(CONFIG, JSON.stringify({ port: PORT, host: "127.0.0.1", adminPassword: "test-admin-password", openBrowser: false, codeGapSec: 0 }));
  const srv = spawn(process.execPath, [path.join(ROOT, "server/server.js"), "--config", CONFIG, "--data", DB, "--no-open"], { stdio: ["ignore", "pipe", "pipe"] });
  srv.stdout.on("data", d => out += d); srv.stderr.on("data", d => out += d);
  for (let i = 0; i < 100; i++) { await sleep(150); try { if ((await get("/api/hello")).ok) break; } catch (e) {} }
  try {
    const h = await get("/api/hello");
    ok(h.data && h.data.v === v && h.data.minApp === minApp && h.data.size === Buffer.byteLength(text), "hello: 데이터 버전 · 최소 앱 버전 · 크기");
    ok(fs.existsSync(path.join(TMP, "bundles", v + ".json")), "서버가 묶음을 data/bundles/<버전>.json으로 보관");

    let r = await fetch(BASE + "/api/data?v=" + v, { headers: { "Accept-Encoding": "gzip" } });
    const raw = Buffer.from(await r.arrayBuffer());
    ok(r.status === 200 && r.headers.get("x-etherion-data") === v, "내려받기: 200 · 버전 머리글");
    ok(raw.toString("utf8") === text, "내려받은 글 = 묶음(gzip은 받는 쪽이 풂)");
    r = await fetch(BASE + "/api/data", { headers: { "Accept-Encoding": "identity" } });
    ok((await r.text()) === text && r.headers.get("cache-control") === "no-store", "버전 없이 = 지금 것 · 줄이지 않고도");
    const nz = await new Promise(res => require("http").get(BASE + "/api/data?v=" + v, { headers: { "Accept-Encoding": "gzip" } }, rr => { const c = []; rr.on("data", d => c.push(d)); rr.on("end", () => res({ enc: rr.headers["content-encoding"], body: Buffer.concat(c) })); }));
    ok(nz.enc === "gzip" && zlib.gunzipSync(nz.body).toString("utf8") === text && nz.body.length < text.length / 3, "gzip으로 줄여 보냄");
    r = await fetch(BASE + "/api/data?v=0000000000000000");
    ok(r.status === 404, "없는 버전 404");

    const reg = async id => { const x = await post("/api/register", { id, pw: "longpassword", groups: ["B1"], agree: AGREE }); if (!x.ok) throw new Error("등록 실패 " + id + ": " + x.msg); return x.token; };
    const A = await reg("가람"), C = await reg("미라");
    const start = t => post("/api/ops", { cid: "c" + Math.random(), ops: [{ seq: 1, fn: "matchStart", args: [{ mode: "ai", group: "B1", stage: 0 }] }] }, t).then(x => x.results && x.results[1]);

    HEAD = {};
    ok((await start(A)).ok, "웹(머리글 없음): matchStart 됨");
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": v };
    ok((await start(A)).ok, "지금 앱 · 지금 데이터: matchStart 됨");
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": "0123456789abcdef" };
    let s = await start(A);
    ok(s && !s.ok && s.stale && s.data === v, "옛 데이터: matchStart 거절(stale · 새 버전 알림)");
    HEAD = { "X-Etherion-App": "0.0.1", "X-Etherion-Data": v };
    s = await start(A);
    ok(minApp === "0.0.0" || (s && !s.ok && s.update && s.minApp === minApp), "옛 앱: matchStart 거절(update)");

    /* 방: 옛 데이터는 만들기 · 입장 · 준비 · 시작 거절, 목록 · 준비 풀기는 됨 */
    const room = (t, b) => post("/api/room", b, t);
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": "0123456789abcdef" };
    ok((await room(A, { a: "list" })).ok, "옛 데이터도 방 목록은 본다");
    r = await room(A, { a: "create", title: "판", flag: "B1" });
    ok(!r.ok && r.stale, "옛 데이터: 방 만들기 거절");
    HEAD = {};
    r = await room(A, { a: "create", title: "판", flag: "B1" });
    ok(r.ok, "웹: 방 만들기 됨");
    const rid = r.room.id;
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": "0123456789abcdef" };
    ok(!(await room(C, { a: "join", id: rid, flag: "B1" })).ok, "옛 데이터: 입장 거절");
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": v };
    ok((await room(C, { a: "join", id: rid, flag: "B1" })).ok, "지금 데이터: 입장 됨");
    ok((await room(C, { a: "ready", v: true })).ok, "지금 데이터: 준비 됨");
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": "0123456789abcdef" };
    ok(!(await room(C, { a: "ready", v: true })).ok, "옛 데이터: 준비 거절");
    ok((await room(C, { a: "ready", v: false })).ok, "옛 데이터도 준비 풀기는 됨");
    HEAD = {};
    await room(C, { a: "ready", v: true }); await room(A, { a: "ready", v: true });
    HEAD = { "X-Etherion-App": minApp, "X-Etherion-Data": "0123456789abcdef" };
    ok(!(await room(A, { a: "start" })).ok, "옛 데이터 방장: 시작 거절");
  } catch (e) { fail++; console.log("  ✗ 예외: " + (e.stack || e)); }
  finally {
    srv.kill();
    try { fs.rmSync(TMP, { recursive: true, force: true }); } catch (e) {}
    console.log(`databundle: ${pass} 통과 · ${fail} 실패`);
    if (fail) { console.log(out.slice(-3000)); process.exit(1); }
  }
})();
