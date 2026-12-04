/* 봇 대전 탐침 — tools/bots/e2e.js 사본 + 사람 기기의 canReflip 기록(어긋나면 찍음) · PROBE_SLOW=1이면 기기의 '전투' 배너를 3초 늦춰
   봇이 그 사이에 다시 던지는 경합을 일부러 만든다(RULINGS 서버 계획 S17). Node: node tools/csharp_server/bots_probe.js · C#: node tools/csharp_server/run.js tools/csharp_server/bots_probe.js */
/* 서버 봇 — 진짜 게임 화면(headless Chrome)으로 봇 방에 들어가 한 판 끝까지 (2026-12-01)
   node tools/bots/e2e.js [판 수=1] [스크린샷 폴더]
   임시 포트 · 임시 데이터로 서버를 --bots 1로 띄운다(진짜 server/data · 8787은 건드리지 않음). 사람 쪽 창은 tools/rooms/e2e.js의 손(결정화 · 유닛 내기 · 코인 넘어가기)으로 둔다.
   보는 것: 봇이 방을 연다 → 들어가면 봇이 덱을 맞추고 준비 → 대전 → 전투 · 코인 다시 던지기에서 멈추지 않음(상대 결정 기다림) → 판이 어긋나지 않음 → 결과 · 전적. */
"use strict";
const { spawn } = require("child_process");
const fs = require("fs"), os = require("os"), path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const NG = +process.argv[2] || 1;
const SHOTS = path.resolve(process.argv[3] || path.join(os.tmpdir(), "etherion-bots-shots"));
const PEERJS = false, LOCAL = false, DBL = false;
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-bots-e2e-"));
const PORT = 23000 + Math.floor(Math.random() * 1000), BASE = `http://127.0.0.1:${PORT}`;
const CHROME = process.env.CHROME || "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
const kids = []; let srvOut = "";
const sleep = ms => new Promise(r => setTimeout(r, ms));
let pass = 0, fail = 0;
const ok = (c, name) => { if (c) { pass++; console.log("  ✓ " + name); } else { fail++; console.log("  ✗ " + name); } };
const AGREE = { terms: true, privacy: true, age14: true };
async function api(p, body, token) {
  const r = await fetch(BASE + p, { method: body ? "POST" : "GET", headers: Object.assign({ "Content-Type": "application/json" }, token ? { Authorization: "Bearer " + token } : {}), body: body ? JSON.stringify(body) : undefined });
  return r.json();
}
/* 크롬 하나에 창 둘(두 모험가). 로그인 토큰은 창마다 메모리에 따로 있으므로(같은 저장소를 쓰지만 읽는 것은 처음 한 번) 창을 차례로 연다 */
let CH = null;
async function chrome() {
  const port = 9400 + Math.floor(Math.random() * 400), dir = path.join(TMP, "chrome");
  const ch = spawn(CHROME, ["--headless=new", `--remote-debugging-port=${port}`, `--user-data-dir=${dir}`, "--mute-audio", "--no-first-run", "--no-default-browser-check",
    "--disable-background-timer-throttling", "--disable-renderer-backgrounding", "--disable-backgrounding-occluded-windows", "--window-size=1440,900", "about:blank"], { stdio: "ignore" });
  kids.push(ch);
  let ver = null;
  for (let i = 0; i < 80 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch (e) {} }
  if (!ver) throw new Error("크롬이 뜨지 않았습니다");
  const ws = new WebSocket(ver.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0; const wait = new Map();
  ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && wait.has(m.id)) { wait.get(m.id)(m.result); wait.delete(m.id); } };
  CH = { port, send: (method, params) => new Promise(res => { const i = ++id; wait.set(i, res); ws.send(JSON.stringify({ id: i, method, params: params || {} })); }) };
}
async function browser(token) {
  const made = await CH.send("Target.createTarget", { url: "about:blank", newWindow: true });
  let target = null;
  for (let i = 0; i < 40 && !target; i++) { await sleep(150); target = (await (await fetch(`http://127.0.0.1:${CH.port}/json`)).json()).find(t => t.id === made.targetId); }
  if (!target) throw new Error("창을 열지 못했습니다");
  const ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0; const wait = new Map(), logs = [];
  ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && wait.has(m.id)) { const [res, rej] = wait.get(m.id); wait.delete(m.id); m.error ? rej(new Error(m.error.message)) : res(m.result); }
    else if (m.method === "Runtime.exceptionThrown") logs.push("EXC " + (m.params.exceptionDetails.exception && m.params.exceptionDetails.exception.description || m.params.exceptionDetails.text));
    else if (m.method === "Runtime.consoleAPICalled" && (m.params.type === "error" || m.params.type === "warning")) logs.push(m.params.type + " " + m.params.args.map(a => a.value || a.description || "").join(" ")); };
  const send = (method, params) => new Promise((res, rej) => { const i = ++id; wait.set(i, [res, rej]); ws.send(JSON.stringify({ id: i, method, params: params || {} })); });
  const B = { send, logs,
    async ev(expr) { const r = await send("Runtime.evaluate", { expression: expr, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error("evaluate: " + (r.exceptionDetails.exception && r.exceptionDetails.exception.description || r.exceptionDetails.text) + "\n  " + expr.slice(0, 200)); return r.result.value; },
    async until(expr, ms, what) { const t0 = Date.now(); for (;;) { const v = await B.ev(expr).catch(() => null); if (v) return v; if (Date.now() - t0 > (ms || 10000)) throw new Error("기다리다 멈춤: " + (what || expr)); await sleep(150); } },
    async shot(name) { const r = await send("Page.captureScreenshot", { format: "png" }); fs.mkdirSync(SHOTS, { recursive: true }); fs.writeFileSync(path.join(SHOTS, name + ".png"), Buffer.from(r.data, "base64")); },
    async open(phone) {
      await send("Emulation.setDeviceMetricsOverride", phone ? { width: 844, height: 390, deviceScaleFactor: 2, mobile: true, screenWidth: 844, screenHeight: 390 } : { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
      await send("Emulation.setTouchEmulationEnabled", { enabled: !!phone, maxTouchPoints: 5 });
      await send("Emulation.setUserAgentOverride", { userAgent: phone ? "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36" : "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36" });
      await send("Page.navigate", { url: BASE + "/" });
      await B.until(`typeof Store !== "undefined" && typeof showLobby === "function" && typeof Rooms !== "undefined" && document.readyState === "complete"`, 30000, "게임 읽기");
      await sleep(600);
      await B.ev(`showLobby(); 1`);
      await B.until(`App.screen === "lobby" && !!Store.user()`, 8000, "대기실");
      /* 두 기기를 잇는 길: 기본은 서버 중계(online.js openRelay). --local = 시험용 통로(같은 브라우저의 두 창, BroadcastChannel — openLocal). --peerjs = PeerJS(WebRTC) */
      if (PEERJS) await B.ev(`Online.relayOn = () => false; 1`);
      if (LOCAL) await B.ev(`Online.local = () => true; Rooms.on = () => typeof Net !== "undefined" && Net.on && !!Net.token; 1`);
    } };
  await send("Page.enable"); await send("Runtime.enable"); await send("Network.enable"); await send("Network.setCacheDisabled", { cacheDisabled: true });
  await send("Page.addScriptToEvaluateOnNewDocument", { source: `try { localStorage.setItem("etherion.pref.bgm", '"off"'); localStorage.setItem("etherion.pref.sfx", '"off"'); localStorage.setItem("etherion.pref.guideDone", "true"); localStorage.setItem("etherion.pref.guideOff", "true"); localStorage.setItem("etherion.pref.logOpen", "false"); localStorage.setItem("etherion.pref.introSeen", "true"); localStorage.setItem("etherion.net.token", ${JSON.stringify(token)}); } catch (e) {}` });
  return B;
}
/* 판을 대신 두는 손: 멀리건은 그대로, 코인은 넘기고, 내 준비 차례에는 결정화 한 장 + 낼 수 있는 유닛을 내고 준비 완료 */
const BOT = `(() => { if (window.__bot) return; const DBL_ON = ${DBL}; window.__busy = false; window.__bot = setInterval(async () => {
  if (typeof G === "undefined" || !G || !G.online || G.phase === "over") return;
  if (G.speed !== 0 && G.speed < 3) G.speed = 3;
  const mb = document.querySelector(".mull-modal .modal-btns .btn"); if (mb) { if (!mb.__hit) { mb.__hit = 1; mb.click(); } return; }
  if (!window.__stale && Online.srv) { window.__stale = { n: 0 }; const sa = Online.srvApply.bind(Online); Online.srvApply = nw => { const S = Online.srv; if (S && nw && !nw.result && nw.wait === "combat" && nw.combat && nw.combat.turn === S.doneTurn) window.__stale.n++; return sa(nw); }; }   // 전투를 다 그린 뒤 "전투 전" 판으로 덮는가(쓰러진 유닛이 다시 생김)
  if (!window.__coin) { window.__coin = []; const os = Online.send.bind(Online); Online.send = m => { if (m && m.t === "coin") window.__coin.push(m.k + (m.flip == null ? "" : "!") ); return os(m); }; }
  const cp = [...document.querySelectorAll(".cs-pass")].find(b => (DBL_ON || !b.__hit) && b.isConnected); if (cp) { cp.__hit = 1; cp.click(); if (DBL_ON) { cp.click(); document.dispatchEvent(new KeyboardEvent("keydown", { key: " ", code: "Space", bubbles: true })); } return; }
  if (G.ready && G.control === G.me && !window.__busy) {
    window.__busy = true; const myG = G;
    try {   // 사람이 둘 수 있는 수만 둔다(결정화 한 장 · 낼 수 있는 유닛) — 상대에게 그대로 전해진다. 컴퓨터의 수(aiPrep)는 판 난수를 써서 두 기기가 어긋난다
      const p = G.players[G.me];
      if (crysLeft(p) > 0 && p.hand.length) { actCrystal(p, p.hand[p.hand.length - 1].uid); render(); await wait(150); }
      for (let n = 0; n < 6 && G === myG; n++) {
        const it = p.hand.find(x => { const c = C(x); return c.type === "unit" && !canPlay(p, c); }); if (!it) break;
        if (!actPlace(p, it.uid, null)) break;
        render(); await wait(150);
      }
    } catch (e) { console.error("bot", e); }
    if (G === myG && G.ready) { G.sel = null; G.inspect = null; const r = G.ready; G.ready = null; G.control = null; render(); r(); }
    window.__busy = false;
  } }, 250); })(); 1`;

(async () => {
  const CONFIG = path.join(TMP, "config.json"), DB = path.join(TMP, "db.json");
  fs.writeFileSync(CONFIG, JSON.stringify({ port: PORT, host: "127.0.0.1", adminPassword: "test-admin-password", openBrowser: false, codeGapSec: 0 }));
  const srv = spawn(process.execPath, [path.join(ROOT, "server/server.js"), "--config", CONFIG, "--data", DB, "--no-open", "--bots", "1"], { stdio: ["ignore", "pipe", "pipe"], env: Object.assign({}, process.env, { ETHERION_BOT_FAST: "0.02" }) });
  kids.push(srv); srv.stdout.on("data", d => srvOut += d); srv.stderr.on("data", d => srvOut += d);
  for (let i = 0; i < 100; i++) { await sleep(150); try { if ((await api("/api/hello")).ok) break; } catch (e) {} }
  try {
    const ra = await api("/api/register", { id: "시험하는사람", pw: "longpassword", groups: ["B1"], agree: AGREE });
    if (!ra.ok) throw new Error("등록 실패 " + ra.msg);
    await chrome();
    const A = await browser(ra.token); await A.open(false);
    for (let gi = 0; gi < NG; gi++) {
      await A.ev(`showRooms ? showRooms() : null; 1`).catch(() => {});
      let rid = null;
      for (let i = 0; i < 120 && !rid; i++) { const L = await api("/api/room", { a: "list" }, ra.token); const r = L.rooms.find(x => x.status === "wait" && x.n === 1); if (r) rid = r.id; else await sleep(1000); }
      ok(!!rid, "봇이 방을 열었다");
      await A.ev(`Rooms.joinUI(${JSON.stringify(rid)}); 1`);
      await A.until(`App.screen === "room" && Rooms.room && Rooms.room.members.length === 2`, 15000, "봇 방 입장");
      const host = await A.ev(`JSON.stringify(Rooms.foe())`);
      console.log("    방 「" + await A.ev(`Rooms.room.title`) + "」 봇 " + host);
      await A.ev(`(() => { window.__cr = []; if (${process.env.PROBE_SLOW ? 1 : 0}) { const _pb = phaseBanner; phaseBanner = async function (...a) { if (G && G.phase === "combat") await new Promise(r => setTimeout(r, 3000)); return _pb.apply(this, a); }; } const _cr = canReflip; canReflip = function (i) { const p = G.players[i], r = _cr(i); __cr.push({ t: G.turn, ph: G.phase, i, r, e: p && ether(p), cry: p && p.crystals.length, sp: p && p.spent, rl: p && p.reloadNow, un: p && p.upkeepNow, bn: p && p.bonusNow, uo: p && upkeepOf(p), f: p && p.field.map(x => x && (x.id + "/" + x.summoned)).join(",") }); return r; }; return 1; })()`);
      await A.ev(`(() => { const e = document.querySelector('[data-act="ready"]'); if (e && !Rooms.me().ready) e.click(); return 1; })()`);
      await A.until(`App.screen === "game" && typeof G !== "undefined" && G && G.online`, 60000, "봇이 준비 · 시작");
      ok(true, "봇이 덱을 맞추고 준비 → 시작");
      await A.ev(BOT);
      const t0 = Date.now(); let last = "", lastAt = Date.now(), lastTurn = "";
      for (;;) {
        const s = await A.ev(`G ? G.phase + " t" + G.turn + " " + G.players.map(p => p.life).join(":") : "null"`).catch(() => "?");
        if (s !== last) { const tn = (/t(\d+) /.exec(s) || [])[1]; if (tn !== lastTurn) { lastTurn = tn; console.log("    … " + s + " (" + Math.round((Date.now() - t0) / 1000) + "초)"); } last = s; lastAt = Date.now(); }
        else if (Date.now() - lastAt > 90000) {
          console.log("    멈춤", await A.ev(`JSON.stringify({ ph: G && G.phase, turn: G && G.turn, ready: !!(G && G.ready), coin: (document.querySelector(".coinstage") || {}).innerText, toast: [...document.querySelectorAll(".toast")].map(t => t.textContent) })`));
          await A.shot("stall"); throw new Error("판이 90초 동안 나아가지 않습니다: " + s);
        }
        if (await A.ev(`Online.warned`)) { console.log("    PROBE canReflip", await A.ev(`JSON.stringify(__cr.slice(-12))`)); console.log("    PROBE logs", A.logs.slice(-6).join(" | ")); await A.shot("desync"); throw new Error("판이 어긋났습니다: " + s); }
        if (await A.ev(`!!document.querySelector(".result")`)) break;
        if (Date.now() - t0 > 25 * 60e3) throw new Error("판이 25분 안에 끝나지 않았습니다: " + s);
        await sleep(1500);
      }
      const res = await A.ev(`({ w: G.winner, me: G.me, turn: G.turn, reason: G.reason })`);
      const flips = (srvOut.match(/코인/g) || []).length;
      console.log("    결과", JSON.stringify(res), Math.round((Date.now() - t0) / 1000) + "초");
      ok(true, `한 판 끝(${res.w === res.me ? "사람" : "봇"} 승 · ${res.turn}턴) — 전투 · 코인에서 멈추지 않음`);
      ok(!(await A.ev(`Online.warned`)), "판이 어긋나지 않음");
      await A.shot("result-" + gi);
      await sleep(2500);
      const me = await api("/api/me", null, ra.token);
      ok(me.me.stats.w + me.me.stats.l === gi + 1, `전적 반영: ${me.me.stats.w}승 ${me.me.stats.l}패`);
      await A.ev(`(() => { const b = document.querySelector('.result [data-r="lobby"]'); if (b) b.click(); return 1; })()`);
      await sleep(3000);
      await api("/api/room", { a: "leave" }, ra.token);
      void flips;
    }
  } catch (e) { fail++; console.log("  ✗ " + e.message); console.log(srvOut.split("\n").slice(-15).join("\n")); }
  finally { for (const k of kids) try { k.kill(); } catch (e) {} }
  console.log(`서버 봇 화면 시험: ${pass}개 통과 · ${fail}개 실패`);
  process.exit(fail ? 1 : 0);
})();
