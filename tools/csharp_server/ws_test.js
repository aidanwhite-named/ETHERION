/* C# 서버 /ws 시험 (서버 계획 Task 22) — node tools/csharp_server/ws_test.js [--no-build] [--url http://127.0.0.1:8788]
   --url: 이미 떠 있는 서버(예: 오라클 옆 포트를 csharp-tunnel로 연 것)에 붙는다 — 서버를 켜지 않고, 이름은 겹치지 않게 뒤에 글자를 붙인다.
   Node 내장 WebSocket(22+)으로 두 사람이 C# 서버에 붙어, 방(req) → 서버 판 시작 → 판 소식은 sub로만 받으며 한 판을 끝까지 둔다.
   보는 것: auth 없이는 거절 · req가 HTTP와 같은 답 · sub가 바뀔 때마다 판 소식(상대 손패는 uid만) · 중간에 끊었다 커서로 다시 sub하면 이어 받음 · 두 사람의 결과가 같음.
   임시 포트 · 임시 데이터(진짜 server/data는 건드리지 않음). */
"use strict";
const path = require("path"), fs = require("fs"), os = require("os");
const cp = require("child_process");
const ROOT = path.join(__dirname, "..", "..");
const CONF = process.env.ETHERION_CS_CONFIG || "Debug";
const PROJ = path.join(ROOT, "dotnet", "Etherion.Server", "Etherion.Server.csproj");
const DLL = process.env.ETHERION_CS_DLL || path.join(ROOT, "dotnet", "Etherion.Server", "bin", CONF, "net10.0", "Etherion.Server.dll");
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-ws-"));
const URL_ARG = (() => { const i = process.argv.indexOf("--url"); return i > 0 ? process.argv[i + 1].replace(/\/$/, "") : null; })();
const PORT = 24000 + Math.floor(Math.random() * 1000), BASE = URL_ARG || `http://127.0.0.1:${PORT}`;
const WSBASE = BASE.replace(/^http/, "ws");
const SUF = URL_ARG ? "시험" : "";   // 먼 서버: 시험 계정 둘(가람시험 · 미라시험)을 되풀이해 쓴다
const sleep = ms => new Promise(r => setTimeout(r, ms));
let pass = 0, fail = 0;
const ok = (c, name) => { if (c) pass++; else { fail++; console.log("  ✗ " + name); } };

if (!URL_ARG && !process.argv.includes("--no-build")) {
  const b = cp.spawnSync("dotnet", ["build", PROJ, "-c", CONF, "-nologo", "-v", "q"], { encoding: "utf8" });
  if (b.status !== 0) { console.error(b.stdout + b.stderr); process.exit(1); }
}
let out = "", srv = { kill() {} };
if (!URL_ARG) {
fs.writeFileSync(path.join(TMP, "config.json"), JSON.stringify({ port: PORT, host: "127.0.0.1", openBrowser: false, codeGapSec: 0 }));
srv = cp.spawn("dotnet", [DLL, "--config", path.join(TMP, "config.json"), "--data", path.join(TMP, "db.json"), "--no-open"], { stdio: ["ignore", "pipe", "pipe"] });
srv.stdout.on("data", d => out += d); srv.stderr.on("data", d => out += d);
}
process.on("exit", () => { try { srv.kill(); } catch (e) {} });

async function post(p, body, tok) {
  const r = await fetch(BASE + p, { method: "POST", headers: Object.assign({ "Content-Type": "application/json" }, tok ? { Authorization: "Bearer " + tok } : {}), body: JSON.stringify(body) });
  return r.json();
}

/* WebSocket 하나: req는 약속으로, 밀려온 소식은 on(ch)로 */
function open(token) {
  return new Promise((res, rej) => {
    const ws = new WebSocket(WSBASE + "/ws");
    const C = { ws, n: 0, wait: new Map(), on: {}, msgs: [], closed: false,
      send: o => ws.send(JSON.stringify(o)),
      req: (p, body, method) => new Promise(r => { if (C.closed) return r({ t: "res", status: 0, body: { ok: false, closed: true } }); const id = ++C.n; C.wait.set(id, r); C.send({ t: "req", id, path: p, body, method }); }),
      close: () => { C.closed = true; ws.close(); C.drop(); },
      drop: () => { for (const r of C.wait.values()) r({ t: "res", status: 0, body: { ok: false, closed: true } }); C.wait.clear(); } };   // 끊긴 연결의 답은 오지 않는다 — 기다리던 쪽을 풀어 준다
    let authed = null;
    ws.onmessage = e => {
      const m = JSON.parse(e.data); C.msgs.push(m);
      if (m.t === "auth") { authed && authed(m); return; }
      if (m.t === "res" && C.wait.has(m.id)) { C.wait.get(m.id)(m); C.wait.delete(m.id); return; }
      if (C.on[m.t]) C.on[m.t](m);
    };
    ws.onerror = e => rej(e);
    ws.onclose = () => { C.closed = true; C.drop(); if (authed) authed({ t: "auth", ok: false, closed: true }); };
    ws.onopen = () => {
      if (token === undefined) return res(C);
      authed = m => { authed = null; m.ok ? res(C) : rej(new Error("auth: " + (m.msg || "닫힘"))); };
      C.send({ t: "auth", token });
    };
  });
}

(async () => {
  const t0 = Date.now();
  for (let i = 0; i < 150; i++) { await sleep(100); try { if ((await (await fetch(BASE + "/api/hello")).json()).ok) break; } catch (e) {} }
  const agree = { terms: true, privacy: true, age14: true };
  const reg = async id => {
    let r = await post("/api/register", { id, pw: "longpassword", groups: ["B1"], agree });
    if (!r.ok && URL_ARG) r = await post("/api/login", { id, pw: "longpassword" });   // 먼 서버: 하루 가입 한도에 닿았으면 전에 만든 시험 계정으로
    if (!r.ok) throw new Error(r.msg); return r.token; };
  const who = ["가람" + SUF, "미라" + SUF], tok = [await reg(who[0]), await reg(who[1])];

  /* auth 없이는 */
  { const C = await open(); const got = new Promise(r => { C.ws.onmessage = e => r(JSON.parse(e.data)); });
    C.send({ t: "sub", ch: "lobby" }); const m = await got; ok(m.t === "auth" && m.ok === false, "auth 없이는 거절"); C.close(); }

  const W = [await open(tok[0]), await open(tok[1])];
  /* req = HTTP */
  { const a = await W[0].req("/api/room", { a: "list" }), b = await post("/api/room", { a: "list" }, tok[0]);
    ok(a.status === 200 && JSON.stringify(a.body) === JSON.stringify(b), "req의 답 = HTTP의 답"); }
  /* 방 → 서버 판 */
  const cr = await W[0].req("/api/room", { a: "create", title: "ws 시험", flag: "B1" });
  ok(cr.body.ok, "방 만들기(req)");
  ok((await W[1].req("/api/room", { a: "join", id: cr.body.room.id, flag: "B1" })).body.ok, "입장(req)");
  await W[0].req("/api/room", { a: "ready", v: true }); await W[1].req("/api/room", { a: "ready", v: true });
  const st = await W[0].req("/api/room", { a: "start" });
  ok(st.body.ok && st.body.room.match, "서버 판 시작");
  const id = st.body.room.match;

  /* 판: 소식은 sub로만 받는다 */
  const S = [null, null], cur = [{ id, ver: -1 }, { id, ver: -1 }], pushes = [0, 0], done = [new Set(), new Set()];
  let leak = 0, over = [null, null], resume = null;
  const busy = [false, false];
  async function act(i) {
    if (busy[i]) return; busy[i] = true;
    try {
      for (;;) {
        const s = S[i]; if (!s) return;
        const C = W[i], me = s.view.players[i];
        if (s.wait === "over") { over[i] = s.result; return; }
        let key = null;
        if (s.wait === "mull" && !s.mull[i]) key = "mull";
        else if (s.wait === "prep" && s.p === i) key = `prep:${s.view.turn}:${s.view.phase}`;
        else if (s.wait === "combat" && !s.cdone[i]) key = `c:${s.combat.turn}`;
        if (!key || done[i].has(key)) return;
        if (C.closed) return;   // 끊긴 연결 — 새 연결의 소식이 다시 부른다
        done[i].add(key);
        if (key === "mull") await C.req("/api/match", { a: "mull", id, u: [] });
        else if (key.startsWith("c:")) await C.req("/api/match", { a: "cdone", id, turn: s.combat.turn });
        else {
          if (me.hand.length) await C.req("/api/match", { a: "act", id, fn: "actCrystal", v: [me.hand[me.hand.length - 1].uid] });
          for (let k = 0; k < 6; k++) {
            const pv = (await C.req("/api/match", { a: "poll", id, ver: -1 })).body.view; if (!pv) break;   // 끊김
            const v = pv.players[i];
            const slot = v.field.indexOf(null); if (slot < 0 || !v.hand.length) break;
            let placed = false;
            for (const h of v.hand) { const r = await C.req("/api/match", { a: "act", id, fn: "actPlace", v: [h.uid, slot] }); if (r.body.ok) { placed = true; break; } }
            if (!placed) break;
          }
          await C.req("/api/match", { a: "ready", id });
        }
        if (C.closed) { done[i].delete(key); return; }   // 두는 중에 끊겼다(먼 서버에서 지연이 있을 때) — 새 연결에서 그 자리를 다시 둔다
      }
    } finally { busy[i] = false; }
  }
  function onMatch(i) {
    return m => {
      pushes[i]++;
      if (m.status !== 200 || !m.ok) { ok(false, "판 소식 실패 " + JSON.stringify(m).slice(0, 200)); return; }
      const foe = m.view.players[1 - i];
      if (foe.hand.some(h => Object.keys(h).join() !== "uid") || "deck" in foe) leak++;
      S[i] = m; Object.assign(cur[i], { ver: m.ver, ln: m.ln, en: m.en });
      act(i);
    };
  }
  for (const i of [0, 1]) { W[i].on.match = onMatch(i); W[i].send(Object.assign({ t: "sub", ch: "match" }, cur[i])); }

  /* 몇 턴 뒤 미라가 끊었다가(폰 앱 전환) 마지막 커서로 다시 sub */
  for (let g = 0; g < 600 && !(S[1] && S[1].view.turn >= 4); g++) await sleep(50);
  W[1].close(); await sleep(300);
  const before = JSON.stringify(cur[1]);
  W[1] = await open(tok[1]);
  const firstAfter = new Promise(r => { const f = onMatch(1); W[1].on.match = m => { if (!resume) resume = m; f(m); r(); }; });
  W[1].send(Object.assign({ t: "sub", ch: "match" }, JSON.parse(before)));
  act(1);   // 끊길 때 두던 자리가 있었으면 새 연결로 마저 둔다(그래야 판이 움직여 커서 뒤 소식이 온다)
  await Promise.race([firstAfter, sleep(5000)]);
  ok(resume && resume.ver >= JSON.parse(before).ver && resume.ln >= JSON.parse(before).ln, "다시 연결 · 커서로 sub → 이어 받음");

  for (let g = 0; g < 2400 && !(over[0] && over[1]); g++) await sleep(100);
  ok(over[0] && over[1], "판이 끝남(두 사람 모두 sub로 받음)");
  if (!(over[0] && over[1])) for (const i of [0, 1]) console.log(`  [${who[i]}] 마지막 소식: wait=${S[i] && S[i].wait} turn=${S[i] && S[i].view.turn} phase=${S[i] && S[i].view.phase} p=${S[i] && S[i].p} ver=${S[i] && S[i].ver} · 한 일 ${[...done[i]].slice(-4).join(" ")} · busy=${busy[i]} · 연결 ${W[i].closed ? "끊김" : "열림"}`);
  ok(over[0] && over[1] && over[0].winner === over[1].winner && over[0].turn === over[1].turn, `두 사람의 결과가 같다 (${over[0] && over[0].turn}턴 · ${over[0] && over[0].how})`);
  ok(leak === 0, "받은 소식에 상대 손패 · 덱이 없다");
  ok(pushes[0] > 10 && pushes[1] > 5, `바뀔 때마다 밀려옴 (${pushes[0]} · ${pushes[1]})`);
  ok(!/\[놓친 오류\]|Exception/.test(out), "서버 오류 기록 없음");
  for (const C of W) C.close();
  console.log(`WebSocket 시험: ${pass}개 통과${fail ? " · " + fail + "개 실패" : ""} · ${Date.now() - t0}ms`);
  if (fail) console.log(out.slice(-2000));
  srv.kill(); process.exit(fail ? 1 : 0);
})().catch(e => { console.error(e); console.error(out.slice(-2000)); srv.kill(); process.exit(1); });
