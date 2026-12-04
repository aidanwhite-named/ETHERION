/* 진짜 클라이언트로 C# 서버 끝까지 (서버 계획 Task 21 — docs/superpowers/plans/2026-12-03-unity-server.md)
   node tools/csharp_server/client_e2e.js [--no-build] [--shots 폴더]

   C# 서버(dotnet Etherion.Server.dll)를 임시 포트 · 임시 데이터로 띄우고, headless Chrome(폰 흉내 844×390 · 소리 끔 etherion.pref.bgm/sfx = "off")으로
   서버가 내준 진짜 게임에 들어가 — 가입 → 덱 저장 → 상점 사기/팔기 → 둘째 사람과 교역소 거래 · 실시간 교역 → 컴퓨터와 한 판(이어서 검산 · 보상) →
   방 만들어 둘이 서버 판 한 판 — 을 끝까지 한다. 요청은 모두 게임의 net.js · trade.js · rooms.js · online.js가 보낸다(시험은 그 함수를 부르거나 단추를 누를 뿐).
   마지막 줄: CLIENT E2E OK (N개) 또는 CLIENT E2E FAIL */
"use strict";
const { spawn, spawnSync } = require("child_process");
const fs = require("fs"), os = require("os"), path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const CONF = process.env.ETHERION_CS_CONFIG || "Debug";
const DLL = path.join(ROOT, "dotnet", "Etherion.Server", "bin", CONF, "net10.0", "Etherion.Server.dll");
const SHOTS = (() => { const i = process.argv.indexOf("--shots"); return i > 0 ? path.resolve(process.argv[i + 1]) : null; })();
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-client-e2e-"));
const PORT = 26000 + Math.floor(Math.random() * 1000), BASE = `http://127.0.0.1:${PORT}`;
const CHROME = process.env.CHROME || (process.platform === "win32" ? "C:/Program Files/Google/Chrome/Application/chrome.exe" : "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome");
const sleep = ms => new Promise(r => setTimeout(r, ms));
let pass = 0, fail = 0, srvOut = "";
const ok = (c, name) => { if (c) { pass++; console.log("  ✓ " + name); } else { fail++; console.log("  ✗ " + name); } };
const kids = [];
process.on("exit", () => { for (const k of kids) try { k.kill("SIGKILL"); } catch (e) {} });

if (!process.argv.includes("--no-build")) {
  const r = spawnSync("dotnet", ["build", path.join(ROOT, "dotnet", "Etherion.Server", "Etherion.Server.csproj"), "-c", CONF, "-nologo", "-v", "q"], { encoding: "utf8" });
  if (r.status !== 0) { console.error(r.stdout + r.stderr); console.log("CLIENT E2E FAIL (빌드)"); process.exit(1); }
}

const CONFIG = path.join(TMP, "config.json"), DB = path.join(TMP, "db.json");
let SRV = null;
async function server() {
  SRV = spawn("dotnet", [DLL, "--config", CONFIG, "--data", DB, "--no-open"], { stdio: ["ignore", "pipe", "pipe"] });
  kids.push(SRV); SRV.stdout.on("data", d => srvOut += d); SRV.stderr.on("data", d => srvOut += d);
  for (let i = 0; i < 150; i++) { await sleep(150); try { if ((await api("/api/hello")).ok) return; } catch (e) {} }
  throw new Error("C# 서버가 뜨지 않았습니다");
}
async function serverDown() { const done = new Promise(r => SRV.on("exit", r)); SRV.kill("SIGINT"); await Promise.race([done, sleep(6000)]); }
async function api(p, body, token) {
  const r = await fetch(BASE + p, { method: body ? "POST" : "GET", headers: Object.assign({ "Content-Type": "application/json" }, token ? { Authorization: "Bearer " + token } : {}), body: body ? JSON.stringify(body) : undefined });
  return r.json();
}

let CH = null;
async function chrome() {
  const port = 9700 + Math.floor(Math.random() * 250), dir = path.join(TMP, "chrome");
  kids.push(spawn(CHROME, ["--headless=new", `--remote-debugging-port=${port}`, `--user-data-dir=${dir}`, "--mute-audio", "--no-first-run", "--no-default-browser-check",
    "--disable-background-timer-throttling", "--disable-renderer-backgrounding", "--disable-backgrounding-occluded-windows", "--window-size=844,390", "about:blank"], { stdio: "ignore" }));
  let ver = null;
  for (let i = 0; i < 80 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch (e) {} }
  if (!ver) throw new Error("크롬이 뜨지 않았습니다");
  const ws = new WebSocket(ver.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0; const wait = new Map();
  ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && wait.has(m.id)) { wait.get(m.id)(m.result); wait.delete(m.id); } };
  CH = { port, send: (method, params) => new Promise(res => { const i = ++id; wait.set(i, res); ws.send(JSON.stringify({ id: i, method, params: params || {} })); }) };
}
/* 창 하나 = 모험가 하나(저장소를 따로). 폰 흉내 · 소리 끔 · 안내 끔 */
async function browser(name) {
  const ctx = await CH.send("Target.createBrowserContext", {});
  const made = await CH.send("Target.createTarget", { url: "about:blank", browserContextId: ctx.browserContextId });
  let target = null;
  for (let i = 0; i < 40 && !target; i++) { await sleep(150); target = (await (await fetch(`http://127.0.0.1:${CH.port}/json`)).json()).find(t => t.id === made.targetId); }
  const ws = new WebSocket(target.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0; const wait = new Map(), logs = [];
  ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && wait.has(m.id)) { const [res, rej] = wait.get(m.id); wait.delete(m.id); m.error ? rej(new Error(m.error.message)) : res(m.result); }
    else if (m.method === "Runtime.exceptionThrown") logs.push("EXC " + (m.params.exceptionDetails.exception && m.params.exceptionDetails.exception.description || m.params.exceptionDetails.text)); };
  const send = (method, params) => new Promise((res, rej) => { const i = ++id; wait.set(i, [res, rej]); ws.send(JSON.stringify({ id: i, method, params: params || {} })); });
  const B = { send, logs, name,
    async ev(expr) { const r = await send("Runtime.evaluate", { expression: expr, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error("evaluate: " + (r.exceptionDetails.exception && r.exceptionDetails.exception.description || r.exceptionDetails.text)); return r.result.value; },
    async until(expr, ms, what) { const t0 = Date.now(); for (;;) { const v = await B.ev(expr).catch(() => null); if (v) return v; if (Date.now() - t0 > (ms || 10000)) throw new Error(`[${name}] 기다리다 멈춤: ` + (what || expr)); await sleep(150); } },
    async shot(file) { if (!SHOTS) return; fs.mkdirSync(SHOTS, { recursive: true }); const r = await send("Page.captureScreenshot", { format: "png" }); fs.writeFileSync(path.join(SHOTS, file + ".png"), Buffer.from(r.data, "base64")); },
    async open() {
      await send("Page.navigate", { url: BASE + "/" });
      await B.until(`typeof Store !== "undefined" && typeof Net !== "undefined" && document.readyState === "complete" && !!App.screen`, 30000, "게임 읽기");
      await sleep(400);
    },
    drained() { return B.until(`Net.pending.length === 0 && !Net.inflight`, 15000, "서버로 다 보냄"); }
  };
  await send("Page.enable"); await send("Runtime.enable"); await send("Network.enable"); await send("Network.setCacheDisabled", { cacheDisabled: true });
  await send("Emulation.setDeviceMetricsOverride", { width: 844, height: 390, deviceScaleFactor: 2, mobile: true, screenWidth: 844, screenHeight: 390 });
  await send("Emulation.setTouchEmulationEnabled", { enabled: true, maxTouchPoints: 5 });
  await send("Emulation.setUserAgentOverride", { userAgent: "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36" });
  await send("Page.addScriptToEvaluateOnNewDocument", { source: `try { for (const [k, v] of [["bgm", '"off"'], ["sfx", '"off"'], ["guideDone", "true"], ["guideOff", "true"], ["logOpen", "false"], ["introSeen", "true"]]) localStorage.setItem("etherion.pref." + k, v); } catch (e) {}` });
  return B;
}
const txt = sel => `(document.querySelector(${JSON.stringify(sel)}) || {}).textContent || ""`;
const click = sel => `(() => { const e = document.querySelector(${JSON.stringify(sel)}); if (!e) return false; e.click(); return true; })()`;
const modalBtn = label => `(() => { const b = [...document.querySelectorAll(".modal-wrap .modal-btns .btn")].find(x => x.textContent.trim() === ${JSON.stringify(label)}); if (!b) return false; b.click(); return true; })()`;
/* 컴퓨터 판 손: 결정화 한 장 · 낼 수 있는 유닛 · 코인 넘어가기 · 준비 완료 */
const PLAY_AI = `(() => { if (window.__b) return 1; window.__busy = 0; window.__b = setInterval(async () => {
  if (typeof G === "undefined" || !G || G.phase === "over" || window.__busy) return; if (G.speed > 0 && G.speed < 4) G.speed = 4;
  const mb = document.querySelector(".mull-modal .modal-btns .btn"); if (mb && !mb.__h) { mb.__h = 1; mb.click(); return; }
  const cp = document.querySelector(".cs-pass"); if (cp && !cp.__h) { cp.__h = 1; cp.click(); return; }
  if (G.ready && G.control === 0 && !G.ffwd) { window.__busy = 1; const myG = G, p = G.players[0];
    try { if (crysLeft(p) > 0 && p.hand.length) { actCrystal(p, p.hand[p.hand.length - 1].uid); render(); await wait(120); }
      for (let n = 0; n < 6 && G === myG; n++) { const it = p.hand.find(x => { const c = C(x); return c.type === "unit" && !canPlay(p, c); }); if (!it || !actPlace(p, it.uid, null)) break; render(); await wait(120); } } catch (e) { console.error("bot", e); }
    if (G === myG && G.ready) { const r = G.ready; G.ready = null; G.control = null; render(); r(); } window.__busy = 0; } }, 250); return 1; })()`;
/* 온라인 판 손(rooms/e2e.js와 같은 손) */
const PLAY_ON = `(() => { if (window.__bot) return 1; window.__busy = false; window.__bot = setInterval(async () => {
  if (typeof G === "undefined" || !G || !G.online || G.phase === "over") return;
  if (G.speed !== 0 && G.speed < 3) G.speed = 3;
  const mb = document.querySelector(".mull-modal .modal-btns .btn"); if (mb) { if (!mb.__hit) { mb.__hit = 1; mb.click(); } return; }
  const cp = [...document.querySelectorAll(".cs-pass")].find(b => !b.__hit && b.isConnected); if (cp) { cp.__hit = 1; cp.click(); }
  if (G.ready && G.control === G.me && !window.__busy) {
    window.__busy = true; const myG = G;
    try { const p = G.players[G.me];
      if (crysLeft(p) > 0 && p.hand.length) { actCrystal(p, p.hand[p.hand.length - 1].uid); render(); await wait(150); }
      for (let n = 0; n < 6 && G === myG; n++) { const it = p.hand.find(x => { const c = C(x); return c.type === "unit" && !canPlay(p, c); }); if (!it) break; if (!actPlace(p, it.uid, null)) break; render(); await wait(150); }
    } catch (e) { console.error("bot", e); }
    if (G === myG && G.ready) { G.sel = null; G.inspect = null; const r = G.ready; G.ready = null; G.control = null; render(); r(); }
    window.__busy = false;
  } }, 250); return 1; })()`;

(async () => {
  fs.writeFileSync(CONFIG, JSON.stringify({ port: PORT, host: "127.0.0.1", adminPassword: "client-e2e-admin-pw", openBrowser: false, codeGapSec: 0 }));
  await server();
  let A, B;
  try {
    await chrome();
    A = await browser("가람"); B = await browser("미라");
    await A.open(); await B.open();
    const env = await A.ev(`({ w: screen.width, h: screen.height, mobile: document.documentElement.classList.contains("mobile") || document.body.classList.contains("mobile"), bgm: localStorage.getItem("etherion.pref.bgm"), sfx: localStorage.getItem("etherion.pref.sfx") })`);
    ok(env.w === 844 && env.h === 390 && env.mobile && env.bgm === '"off"' && env.sfx === '"off"', "폰 흉내 844×390 · 소리 끔 " + JSON.stringify(env));

    /* ===== 가입 (게임의 Store.register → net.js → /api/register) ===== */
    console.log("가입");
    const AG = `{ agree: { terms: true, privacy: true, age14: true } }`;
    ok(await A.ev(`Store.register("가람", "longpassword", ["B1", "G1"], null, ${AG})`) === null, "가람 가입");
    ok(await B.ev(`Store.register("미라", "longpassword", ["A1", "B2"], null, ${AG})`) === null, "미라 가입");
    ok(await A.ev(`Store.user().id === "가람" && !!Net.token`) && await B.ev(`Store.user().id === "미라" && !!Net.token`), "두 창이 각자 로그인");
    const ta = await A.ev(`Net.token`), tb = await B.ev(`Net.token`);
    /* 교역은 새 모험가에게 닫혀 있다(24시간 · 3판) — 서버를 끄고 두 계정을 "오래된" 계정으로 바꾼 뒤 다시 켠다(기기는 같은 토큰으로 이어 쓴다) */
    await serverDown();
    { const d = JSON.parse(fs.readFileSync(DB, "utf8")); for (const id of ["가람", "미라"]) { d.users[id].created -= 3 * 86400e3; d.users[id].stats = { w: 3, l: 2 }; } fs.writeFileSync(DB, JSON.stringify(d)); }
    await server();
    await A.open(); await B.open();
    ok(await A.ev(`Store.user() && Store.user().id === "가람"`) && await B.ev(`Store.user() && Store.user().id === "미라"`), "서버를 다시 켜도 같은 로그인으로 이어짐");

    /* ===== 덱 저장 ===== */
    console.log("덱 · 상점");
    await A.ev(`showLobby(); 1`); await A.until(`App.screen === "lobby"`, 10000, "대기실");
    const deckName = "불꽃 덱 " + Date.now() % 1000;
    const sd = await A.ev(`(() => { const u = Store.user(), d = Store.deck(u, "B1"); return Store.saveDeck(u, "B1", JSON.parse(JSON.stringify(d.cards)), ${JSON.stringify(deckName)}); })()`);
    await A.drained();
    let me = (await api("/api/me", null, ta)).me;
    ok(sd && sd.ok !== false && me.decks && me.decks.B1 && me.decks.B1.name === deckName, "덱 저장 → 서버에 남음 (" + deckName + ")");
    /* 상점: 살 수 있는 카드 하나 사고 → 팔기 */
    const gold0 = me.gold;
    const bought = await A.ev(`(() => { const u = Store.user(); for (const c of CARD_LIST) { if (c.group !== "B1" || c.tok) continue; const r = Store.buyCard(u, c.id); if (r && r.ok) return { id: c.id, r }; } return null; })()`);
    await A.drained();
    me = (await api("/api/me", null, ta)).me;
    ok(bought && me.gold < gold0 && me.gold === await A.ev(`Store.gold(Store.user())`), `상점 사기 (${bought && bought.id}) — 서버 조각 ${gold0} → ${me.gold}, 기기와 같음`);
    const gold1 = me.gold;
    const sold = await A.ev(`(() => { const u = Store.user(); return Store.sellCard(u, ${JSON.stringify(bought && bought.id)}); })()`);
    await A.drained();
    me = (await api("/api/me", null, ta)).me;
    ok(sold && sold.ok !== false && me.gold > gold1 && me.gold === await A.ev(`Store.gold(Store.user())`), `상점 팔기 — 서버 조각 ${gold1} → ${me.gold}`);

    /* ===== 교역소: 게시판 거래 ===== */
    console.log("교역소");
    const card = await A.ev(`(() => { const u = Store.user(); for (const id of Object.keys(u.collection || {})) if (Store.tradeable && Store.tradeable(u, id) > 0) return id; return null; })()`);
    const L = await A.ev(`TradeAPI.create({ kind: "offer", give: { cards: { ${JSON.stringify(card)}: 1 }, shards: 0 }, want: { cards: {}, shards: 30 }, minutes: 60, note: "시험" })`);
    ok(L && L.ok && L.listing && L.listing.id, "가람: 거래 올림 (" + card + " ↔ 30 조각)" + (L && !L.ok ? " — " + L.msg : ""));
    const board = await B.ev(`TradeAPI.board({})`);
    ok(board && board.ok && JSON.stringify(board).includes(L && L.listing ? L.listing.id : "?"), "미라: 게시판에 보임");
    const of = await B.ev(`TradeAPI.offer(${JSON.stringify(L && L.listing && L.listing.id)}, { cards: {}, shards: 30 })`);
    ok(of && of.ok, "미라: 30 조각으로 참여" + (of && !of.ok ? " — " + of.msg : ""));
    const got = await A.ev(`TradeAPI.get(${JSON.stringify(L && L.listing && L.listing.id)})`);
    const oid = got && got.listing && got.listing.offers && got.listing.offers[0] && got.listing.offers[0].id;
    const acc = await A.ev(`TradeAPI.accept(${JSON.stringify(L && L.listing && L.listing.id)}, ${JSON.stringify(oid)})`);
    ok(acc && acc.ok, "가람: 참여를 골라 바로 성사" + (acc && !acc.ok ? " — " + acc.msg : ""));
    const mb = (await api("/api/me", null, tb)).me;
    ok(((mb.collection || {})[card] || 0) >= 1, "미라가 카드를 받음 (서버)");
    const notes = await B.ev(`TradeAPI.notices()`);
    ok(notes && notes.ok && notes.list.length > 0, "소식이 옴 (" + (notes && notes.list ? notes.list.length : 0) + "개)");
    /* 실시간 교역: 두 기기가 거의 함께 반영 — 먼저 온 쪽은 상대를 기다린다 */
    const ga = (await api("/api/me", null, ta)).me.gold, gb = (await api("/api/me", null, tb)).me.gold;
    const key = "live-" + Date.now();
    const [la, lb] = await Promise.all([
      A.ev(`TradeAPI.liveSettle({ cards: {}, shards: 20 }, { cards: {}, shards: 0 }, "미라", ${JSON.stringify(key)})`),
      (async () => { await sleep(600); return B.ev(`TradeAPI.liveSettle({ cards: {}, shards: 0 }, { cards: {}, shards: 20 }, "가람", ${JSON.stringify(key)})`); })()]);
    ok(la && la.ok && !la.pending && lb && lb.ok && !lb.pending && la.id === lb.id, "실시간 교역: 두 쪽 모두 성사 (먼저 온 쪽이 기다렸다 같은 결과)" + JSON.stringify([la, lb]).slice(0, 200));
    const ga2 = (await api("/api/me", null, ta)).me.gold, gb2 = (await api("/api/me", null, tb)).me.gold;
    ok(ga2 === ga - 20 && gb2 === gb + 20, `조각이 옮겨감 (가람 ${ga} → ${ga2} · 미라 ${gb} → ${gb2})`);
    await A.shot("1-trade");

    /* ===== 컴퓨터와 한 판 → 서버 검산 → 보상 ===== */
    console.log("컴퓨터와 한 판");
    await A.ev(`(() => { const u = Store.user(), f = "B1"; launch({ mode: "ai", p0: { name: u.id, group: f, cards: Store.deck(u, f).cards }, p1: { name: "컴퓨터", group: "A1", cards: aiDeckFor("A1", f, Store.deck(u, f).cards).cards, isAI: true, ai: "normal" } }); return 1; })()`);
    await A.until(`typeof G !== "undefined" && G && G.cfg && G.cfg.verify === true && G.cfg.mid != null`, 20000, "서버 검산 판 시작");
    ok(true, "서버가 시드 · 판 번호를 줌(matchStart)");
    await A.ev(PLAY_AI);
    await A.until(`!!document.querySelector(".result")`, 600000, "컴퓨터 판 끝");
    const aiRes = await A.ev(`({ w: G.winner, turn: G.turn, mid: G.cfg.mid })`);
    await A.ev(`clearInterval(window.__b); window.__b = 0; 1`);
    let ver = "";
    for (let i = 0; i < 150 && !(ver = (srvOut.match(/검산 가람[^\n]*/) || [""])[0]); i++) await sleep(300);
    ok(ver && !/다름|실패/.test(ver), "서버 검산이 기기 결과와 같음 — " + (ver.trim() || "기록 없음"));
    me = (await api("/api/me", null, ta)).me;
    const note = (me.rewardLog || []).slice(-1)[0];
    ok(note && note.id === aiRes.mid && note.ok === true && note.won === (aiRes.w === 0), `보상 소식(rewardLog) — ${JSON.stringify(note || {}).slice(0, 160)}`);
    await A.shot("2-ai-result");
    await A.ev(`document.querySelector('.result [data-r="lobby"]') && document.querySelector('.result [data-r="lobby"]').click(); 1`);
    await A.until(`App.screen === "lobby"`, 15000, "판 끝 → 대기실");

    /* ===== 방 만들어 둘이 서버 판 한 판 ===== */
    console.log("방 · 서버 판");
    await B.ev(`showLobby(); 1`); await B.until(`App.screen === "lobby"`, 10000, "미라 대기실");
    await A.ev(`startOnline(App.lobbyGroup); 1`); await B.ev(`startOnline(App.lobbyGroup); 1`);
    await A.until(`App.screen === "rooms"`, 10000, "가람 방 목록");
    await A.ev(click('[data-rm="create"]')); await A.until(`!!document.querySelector("#rm-f-title")`);
    await A.ev(`document.querySelector("#rm-f-title").value = "C# 서버 시험 방"; 1`); await A.ev(modalBtn("방 만들기"));
    await A.until(`App.screen === "room" && !!Rooms.room`, 10000, "가람 방");
    await B.until(`App.screen === "rooms"`, 10000, "미라 방 목록");
    await B.ev(click('[data-rm="refresh"]')); await B.until(`document.querySelectorAll(".rm-row").length === 1`, 10000, "미라 목록에 방");
    await B.ev(click(".rm-row"));
    await B.until(`App.screen === "room" && Rooms.room && Rooms.room.members.length === 2`, 10000, "미라 입장");
    await A.until(`Rooms.room.members.length === 2`, 10000, "가람이 미라를 봄");
    ok(true, "방 만들기 · 입장 (long-poll로 바로 보임)");
    await B.ev(click('[data-act="ready"]')); await A.until(`Rooms.foe().ready`, 10000, "미라 준비");
    await A.ev(click('[data-act="ready"]')); await A.until(`Rooms.me().ready && !document.querySelector('[data-act="start"]').disabled`, 10000, "가람 준비");
    const s0a = (await api("/api/me", null, ta)).me.stats, s0b = (await api("/api/me", null, tb)).me.stats;
    await A.ev(click('[data-act="start"]'));
    await Promise.all([A.until(`App.screen === "game" && typeof G !== "undefined" && G && G.online`, 45000, "가람 대전 화면"), B.until(`App.screen === "game" && typeof G !== "undefined" && G && G.online`, 45000, "미라 대전 화면")]);
    ok(await A.ev(`!!Online.srv`) && await B.ev(`!!Online.srv`), "서버가 갖는 판으로 시작 (Online.srv)");
    await A.ev(PLAY_ON); await B.ev(PLAY_ON);
    const t0 = Date.now(); let last = "", lastAt = Date.now();
    for (;;) {
      const s = await A.ev(`G ? G.phase + " t" + G.turn + " " + G.players.map(p => p.life).join(":") : "null"`).catch(() => "?");
      if (s !== last) { last = s; lastAt = Date.now(); } else if (Date.now() - lastAt > 90000) throw new Error("판이 90초 동안 나아가지 않습니다: " + s);
      if (await A.ev(`Online.warned`) || await B.ev(`Online.warned`)) throw new Error("판이 어긋났습니다: " + s);
      if (await A.ev(`!!document.querySelector(".result")`) && await B.ev(`!!document.querySelector(".result")`)) break;
      if (Date.now() - t0 > 20 * 60e3) throw new Error("판이 20분 안에 끝나지 않았습니다: " + s);
      await sleep(1500);
    }
    const ra = await A.ev(`({ w: G.winner, turn: G.turn })`), rb = await B.ev(`({ w: G.winner, turn: G.turn })`);
    ok(ra.w === rb.w && ra.turn === rb.turn, `서버 판 끝: 두 기기의 승패 · 턴이 같음 (${ra.w}번 승 · ${ra.turn}턴, ${Math.round((Date.now() - t0) / 1000)}초)`);
    await sleep(2500);
    const sa = (await api("/api/me", null, ta)).me.stats, sb = (await api("/api/me", null, tb)).me.stats;
    const wA = ra.w === 0;   // 판 앞 전적(s0a · s0b)에서 이긴 쪽 승 +1 · 진 쪽 패 +1
    ok(sa.w === s0a.w + (wA ? 1 : 0) && sb.w === s0b.w + (wA ? 0 : 1) && sa.l === s0a.l + (wA ? 0 : 1) && sb.l === s0b.l + (wA ? 1 : 0),
      `전적이 서버 결과로 들어감 (가람 ${s0a.w}승 ${s0a.l}패 → ${sa.w}승 ${sa.l}패 · 미라 ${s0b.w}승 ${s0b.l}패 → ${sb.w}승 ${sb.l}패)`);
    await A.shot("3-online-result"); await B.shot("3-online-result-b");
    const exc = A.logs.concat(B.logs).filter(l => /^EXC/.test(l));
    ok(exc.length === 0, "페이지 오류 없음" + (exc.length ? ": " + exc.slice(0, 3).join(" / ") : ""));
  } catch (e) {
    fail++; console.log("  ✗ 시험이 멈춤: " + (e && e.message || e));
    console.log(srvOut.split("\n").filter(l => /오류|Exception|error/i.test(l)).slice(-10).join("\n"));
  } finally {
    try { await serverDown(); } catch (e) {}
  }
  console.log(fail ? `CLIENT E2E FAIL (${pass}개 통과 · ${fail}개 실패)` : `CLIENT E2E OK (${pass}개)`);
  process.exit(fail ? 1 : 0);
})();
