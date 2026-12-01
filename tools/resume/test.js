/* 뒤로가기 · 새로 고침 뒤 이어하기 시험 (2026-12-01, js/resume.js)
   node tools/resume/test.js [--phone] [--shots 폴더]
   임시 포트 · 임시 데이터로 서버를 띄우고(진짜 server/data · 8787은 건드리지 않음) headless Chrome으로:
   ① 대기실: 뒤로가기 한 번 = 안내만(페이지에 남음), 2.5초 안에 한 번 더 = 떠남
   ② 컴퓨터 대전: 뒤로가기 = "게임에서 나갈까요?" 창(판은 그대로), 한 번 더 = 창 닫힘 → 페이지를 떠났다 앞으로 오기 · 새로 고침 → 같은 판(턴 · 단계 · 핸드 · 전장 · 생명 · 기록)
      으로 이어지고 다음 턴까지 흘러감
   ③ 온라인 대전(서버가 판을 가짐): 새로 연 두 창이 서버의 내 방으로 들어가 판에 붙음 → 한쪽이 떠났다 돌아와도 같은 판 */
"use strict";
const { spawn } = require("child_process");
const fs = require("fs"), os = require("os"), path = require("path");
const ROOT = path.join(__dirname, "..", "..");
const PHONE = process.argv.includes("--phone");
const SHOTS = (() => { const i = process.argv.indexOf("--shots"); return i > 0 ? path.resolve(process.argv[i + 1]) : null; })();
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), "etherion-resume-"));
const PORT = 24000 + Math.floor(Math.random() * 1000), BASE = `http://127.0.0.1:${PORT}`;
const CHROME = process.env.CHROME || (process.platform === "win32" ? "C:/Program Files/Google/Chrome/Application/chrome.exe" : "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome");
const sleep = ms => new Promise(r => setTimeout(r, ms));
let pass = 0, fail = 0;
const ok = (c, name) => { if (c) { pass++; console.log("  ✓ " + name); } else { fail++; console.log("  ✗ " + name); } };
const kids = [];
const AGREE = { terms: true, privacy: true, age14: true };
async function api(p, body, token) {
  const r = await fetch(BASE + p, { method: body ? "POST" : "GET", headers: Object.assign({ "Content-Type": "application/json" }, token ? { Authorization: "Bearer " + token } : {}), body: body ? JSON.stringify(body) : undefined });
  return r.json();
}
let CH = null;
async function chrome() {
  const port = 9600 + Math.floor(Math.random() * 300), dir = path.join(TMP, "chrome");
  kids.push(spawn(CHROME, ["--headless=new", `--remote-debugging-port=${port}`, `--user-data-dir=${dir}`, "--mute-audio", "--no-first-run", "--no-default-browser-check",
    "--disable-background-timer-throttling", "--disable-renderer-backgrounding", "--disable-backgrounding-occluded-windows", "--window-size=1440,900", "about:blank"], { stdio: "ignore" }));
  let ver = null;
  for (let i = 0; i < 80 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch (e) {} }
  if (!ver) throw new Error("크롬이 뜨지 않았습니다");
  const ws = new WebSocket(ver.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0; const wait = new Map();
  ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && wait.has(m.id)) { wait.get(m.id)(m.result); wait.delete(m.id); } };
  CH = { port, send: (method, params) => new Promise(res => { const i = ++id; wait.set(i, res); ws.send(JSON.stringify({ id: i, method, params: params || {} })); }) };
}
/* 창 하나 = 모험가 하나. 로그인 토큰 · 소리 끔 · 안내 끔은 그 창의 첫 문서에만 넣는다(그 뒤로는 게임이 쓴 저장소 그대로) */
async function browser(token, name) {
  const ctx = await CH.send("Target.createBrowserContext", {});   // 창마다 저장소를 따로(같은 저장소면 이어하기 기록 · 토큰이 섞인다)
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
    async hist() { return send("Page.getNavigationHistory"); },
    async go(d) { const h = await B.hist(), j = h.currentIndex + d; if (j < 0 || j >= h.entries.length) return false; await send("Page.navigateToHistoryEntry", { entryId: h.entries[j].id }); await sleep(400); return true; },   // 브라우저의 뒤로 · 앞으로 단추와 같은 길
    async tap(sel) {   // 진짜 누름(사용자 활성화가 생긴다 — 지킴 칸이 쌓인다)
      const pt = await B.ev(`(() => { const e = ${sel ? `document.querySelector(${JSON.stringify(sel)})` : "document.body"}; const r = e.getBoundingClientRect(); return [r.left + Math.min(r.width / 2, 40), r.top + Math.min(r.height / 2, 40)]; })()`);
      for (const type of ["mousePressed", "mouseReleased"]) await send("Input.dispatchMouseEvent", { type, x: pt[0], y: pt[1], button: "left", clickCount: 1 });
    },
    async open() {
      await send("Page.navigate", { url: BASE + "/" });
      await B.until(`typeof Store !== "undefined" && document.readyState === "complete" && !!App.screen`, 30000, "게임 읽기");
      await sleep(400);
    }
  };
  await send("Page.enable"); await send("Runtime.enable"); await send("Network.enable"); await send("Network.setCacheDisabled", { cacheDisabled: true });
  await send("Emulation.setDeviceMetricsOverride", PHONE ? { width: 844, height: 390, deviceScaleFactor: 2, mobile: true, screenWidth: 844, screenHeight: 390 } : { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
  if (PHONE) { await send("Emulation.setTouchEmulationEnabled", { enabled: true, maxTouchPoints: 5 }); await send("Emulation.setUserAgentOverride", { userAgent: "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36" }); }
  await send("Page.addScriptToEvaluateOnNewDocument", { source: `try { if (!localStorage.getItem("__t")) { localStorage.setItem("__t", "1"); for (const [k, v] of [["bgm", '"off"'], ["sfx", '"off"'], ["guideDone", "true"], ["guideOff", "true"], ["logOpen", "false"], ["introSeen", "true"]]) localStorage.setItem("etherion.pref." + k, v); localStorage.setItem("etherion.net.token", ${JSON.stringify(token)}); } } catch (e) {}` });
  await send("Page.navigate", { url: "about:blank" });   // 앞 페이지(떠날 곳)
  await sleep(300);
  return B;
}
/* 판의 겉모습: 이어하기 전과 뒤가 같아야 한다 */
const SNAP = `(() => { const s = p => ({ life: p.life, hand: p.hand.map(x => x.id).join(","), field: p.field.map(x => x ? x.id + (x.item ? "+" + x.item.id : "") : "-").join(","), burn: p.burn.length, crys: (p.crystals || []).length, deck: p.deck.length });
  return JSON.stringify({ turn: G.turn, phase: G.phase, att: G.attacker, p0: s(G.players[0]), p1: s(G.players[1]), vlog: G.vlog ? G.vlog.length : -1 }); })()`;

(async () => {
  const CONFIG = path.join(TMP, "config.json"), DB = path.join(TMP, "db.json");
  fs.writeFileSync(CONFIG, JSON.stringify({ port: PORT, host: "127.0.0.1", adminPassword: "test-admin-password", openBrowser: false, codeGapSec: 0 }));
  const srv = spawn(process.execPath, [path.join(ROOT, "server/server.js"), "--config", CONFIG, "--data", DB, "--no-open"], { stdio: ["ignore", "pipe", "pipe"] });
  kids.push(srv); let srvOut = ""; srv.stdout.on("data", d => srvOut += d); srv.stderr.on("data", d => srvOut += d);
  for (let i = 0; i < 100; i++) { await sleep(150); try { if ((await api("/api/hello")).ok) break; } catch (e) {} }
  try {
    const ra = await api("/api/register", { id: "가람", pw: "longpassword", groups: ["B1", "G1"], agree: AGREE });
    const rb = await api("/api/register", { id: "미라", pw: "longpassword", groups: ["A1", "B2"], agree: AGREE });
    if (!ra.ok || !rb.ok) throw new Error("등록 실패");
    await chrome();
    console.log(PHONE ? "폰 844×390" : "PC 1440×900");

    /* ===== ① 대기실 ===== */
    console.log("① 대기실 뒤로가기");
    const A = await browser(ra.token, "가람");
    await A.open();
    await A.until(`App.screen === "title"`, 8000, "첫 화면");
    await A.tap("#t-start");
    await A.until(`App.screen === "lobby"`, 15000, "대기실");
    await sleep(600);
    const h0 = await A.hist();
    ok(h0.entries.length >= 4 && (await A.ev(`history.state && history.state.eth`)) === 2, `누르면 지킴 칸 둘이 쌓임 (기록 ${h0.entries.length}칸)`);
    await A.go(-1); await sleep(500);
    ok(await A.ev(`App.screen === "lobby" && location.href.startsWith(${JSON.stringify(BASE)})`), "뒤로가기 한 번: 대기실에 남음");
    ok(/한 번 더/.test(await A.ev(`document.body.innerText`)), "안내: 한 번 더 누르면 떠남");
    await A.go(-1); await sleep(1200);
    ok(await A.ev(`location.href`) === "about:blank", "2.5초 안에 한 번 더: 페이지를 떠남");
    await A.go(1); await sleep(300);
    await A.until(`typeof Store !== "undefined" && document.readyState === "complete" && !!App.screen`, 30000, "다시 읽기");
    await A.until(`App.screen === "title"`, 5000, "대기실에서 떠났으면 첫 화면");
    ok(true, "대기실에서 떠났다 오면 첫 화면(이어 갈 판 없음)");

    /* ===== ② 컴퓨터 대전 ===== */
    console.log("② 컴퓨터 대전");
    await A.tap("#t-start");
    await A.until(`App.screen === "lobby"`, 15000, "대기실");
    await A.ev(`(() => { const u = Store.user(), f = App.lobbyGroup; launch({ mode: "ai", p0: { name: u.id, group: f, cards: Store.deck(u, f).cards }, p1: { name: "컴퓨터", group: "A1", cards: aiDeckFor("A1", f, Store.deck(u, f).cards).cards, isAI: true, ai: "normal" } }); return 1; })()`);
    await A.until(`G && document.querySelector(".mull-modal")`, 20000, "시작 핸드");
    await A.tap(".mull-modal .modal-btns .btn");
    await A.until(`G && G.control === 0 && G.ready && !document.querySelector(".phase-banner, .modal-wrap")`, 40000, "내 준비 차례");
    ok(await A.ev(`G.cfg.verify === true && G.cfg.mid != null && Array.isArray(G.vlog)`), "서버 검산 판(시드 · 판 번호 · 기록)");
    await A.ev(`(() => { const p = G.players[0]; if (crysLeft(p) > 0) actCrystal(p, p.hand[p.hand.length - 1].uid); const it = p.hand.find(x => { const c = C(x); return c.type === "unit" && !canPlay(p, c); }); if (it) actPlace(p, it.uid, null); render(); return 1; })()`);
    await sleep(300);
    await A.tap("#board");   // 지킴 칸 채우기
    const s1 = await A.ev(SNAP);
    await A.go(-1); await sleep(500);
    ok(await A.ev(`App.screen === "game" && !!G && !!document.querySelector(".modal-wrap .turn-modal")`), "대전 중 뒤로가기: 판에 남고 \"게임에서 나갈까요?\"");
    await A.shot((PHONE ? "phone" : "pc") + "-1-back-in-match");
    await A.go(-1); await sleep(500);
    ok(await A.ev(`App.screen === "game" && !!G && G.phase !== "over" && !document.querySelector(".modal-wrap")`), "한 번 더: 창만 닫히고 판은 그대로");
    ok(await A.ev(SNAP) === s1, "판 상태 그대로");
    /* 페이지를 떠났다(앞 페이지로) 앞으로 돌아오기 */
    const h1 = await A.hist();
    const blank = h1.entries.slice(0, h1.currentIndex).map(e => e.url).lastIndexOf("about:blank");
    await A.send("Page.navigateToHistoryEntry", { entryId: h1.entries[blank].id }); await sleep(1500);
    ok(await A.ev(`location.href`) === "about:blank", "앞 페이지로 떠남");
    await A.go(1);
    await A.until(`typeof Store !== "undefined" && document.readyState === "complete" && !!App.screen`, 30000, "다시 읽기");
    await A.until(`App.screen === "game" && G && G.control === 0 && G.ready && !G.ffwd`, 20000, "이어하기");
    const s2 = await A.ev(SNAP);
    ok(s2 === s1, "앞으로 돌아오면 같은 판으로 이어짐" + (s2 === s1 ? "" : `\n      전: ${s1}\n      뒤: ${s2}`));
    ok(await A.ev(`G.cfg.mid != null && G.cfg.verify && G.speed > 0 && !G.cfg.replay`), "같은 판 번호 · 기록 이어 붙임 · 속도 되돌림");
    await A.shot((PHONE ? "phone" : "pc") + "-2-resumed");
    /* 준비 완료 → 컴퓨터 → 전투 → 다음 턴 */
    const t0 = await A.ev(`G.turn`);
    await A.ev(`(async () => { G.speed = 4; const r = G.ready; G.ready = null; G.control = null; render(); r(); return 1; })()`);
    const bot = `(() => { if (window.__b) return 1; window.__b = setInterval(() => { if (!G || G.phase === "over") return; const cp = document.querySelector(".cs-pass"); if (cp && !cp.__h) { cp.__h = 1; cp.click(); } if (G.ready && G.control === 0) { const r = G.ready; G.ready = null; G.control = null; render(); r(); } }, 300); return 1; })()`;
    await A.ev(bot);
    await A.until(`G && (G.turn >= ${t0 + 2} || G.phase === "over")`, 120000, "다음 턴");
    ok(true, "이어 간 판이 다음 턴까지 흐름");
    /* 새로 고침 */
    await A.ev(`clearInterval(window.__b); window.__b = 0; 1`);
    await A.until(`G && G.control === 0 && G.ready && !document.querySelector(".phase-banner, .modal-wrap")`, 60000, "내 준비 차례(2)");
    const s3 = await A.ev(SNAP);
    await A.send("Page.reload", {});
    await A.until(`typeof Store !== "undefined" && document.readyState === "complete" && App.screen === "game" && G && G.control === 0 && G.ready && !G.ffwd`, 40000, "새로 고침 뒤 이어하기");
    const s4 = await A.ev(SNAP);
    ok(s4 === s3, "새로 고침해도 같은 판" + (s4 === s3 ? "" : `\n      전: ${s3}\n      뒤: ${s4}`));
    /* 끝까지 두기(사람 쪽도 결정화 · 유닛) — 중간에 한 번 더 새로 고침. 서버 검산이 "같음"이어야 이어 붙인 기록이 맞다 */
    const PLAY = `(() => { if (window.__b) return 1; window.__busy = 0; window.__b = setInterval(async () => {
      if (!G || G.phase === "over" || window.__busy) return; if (G.speed > 0 && G.speed < 4) G.speed = 4;
      const cp = document.querySelector(".cs-pass"); if (cp && !cp.__h) { cp.__h = 1; cp.click(); return; }
      if (G.ready && G.control === 0 && !G.ffwd) { window.__busy = 1; const myG = G, p = G.players[0];
        try { if (crysLeft(p) > 0 && p.hand.length) { actCrystal(p, p.hand[p.hand.length - 1].uid); render(); await wait(120); }
          for (let n = 0; n < 6 && G === myG; n++) { const it = p.hand.find(x => { const c = C(x); return c.type === "unit" && !canPlay(p, c); }); if (!it || !actPlace(p, it.uid, null)) break; render(); await wait(120); } } catch (e) { console.error("bot", e); }
        if (G === myG && G.ready) { const r = G.ready; G.ready = null; G.control = null; render(); r(); } window.__busy = 0; } }, 250); return 1; })()`;
    await A.ev(PLAY);
    const t1 = await A.ev(`G.turn`);
    await A.until(`G && (G.turn >= ${t1 + 3} || G.phase === "over")`, 180000, "몇 턴 더");
    if (await A.ev(`G.phase !== "over"`)) {
      await A.until(`G && G.control === 0 && G.ready`, 60000, "내 준비 차례(3)");
      await A.ev(`(() => { const p = G.players[0]; if (crysLeft(p) > 0 && p.hand.length) actCrystal(p, p.hand[0].uid); render(); return 1; })()`);   // 준비 도중(준비 완료 전)에 떠난다
      await A.send("Page.reload", {});
      await A.until(`typeof Store !== "undefined" && document.readyState === "complete" && App.screen === "game" && G && !G.ffwd`, 40000, "준비 도중 새로 고침 → 이어하기");
      ok(true, "준비 단계 도중 새로 고침해도 이어짐");
      await A.ev(PLAY);
    }
    await A.until(`!!document.querySelector(".result")`, 400000, "판 끝");
    let ver = "";
    for (let i = 0; i < 100 && !(ver = (srvOut.match(/검산[^\n]*가람[^\n]*/) || [""])[0]); i++) await sleep(300);
    ok(ver && !/다름|실패/.test(ver), "이어 붙인 기록이 서버 검산과 같음 — " + (ver.trim() || "검산 기록 없음"));
    await A.ev(`clearInterval(window.__b); window.__b = 0; document.querySelector('.result [data-r="lobby"]').click(); 1`);
    await A.until(`App.screen === "lobby"`, 15000, "판 끝 → 대기실");
    await A.send("Page.reload", {});
    await A.until(`typeof Store !== "undefined" && document.readyState === "complete" && App.screen === "title"`, 30000, "끝난 판은 이어 가지 않음");
    ok(await A.ev(`localStorage.getItem("etherion.resume") === null`), "끝낸 판은 이어하기 기록이 없음");
    ok(!A.logs.length, "가람 창 오류 없음" + (A.logs.length ? ": " + A.logs.slice(0, 3).join(" | ") : ""));

    /* ===== ③ 온라인 대전 ===== */
    console.log("③ 온라인 대전");
    const c = await api("/api/room", { a: "create", title: "이어하기", flag: "B1" }, ra.token);
    const j = await api("/api/room", { a: "join", id: c.room && c.room.id, flag: "A1" }, rb.token);
    await api("/api/room", { a: "ready", v: true }, ra.token); await api("/api/room", { a: "ready", v: true }, rb.token);
    const st = await api("/api/room", { a: "start" }, ra.token);
    ok(c.ok && j.ok && st.ok && st.room.status === "play" && !!st.room.match, "서버에서 방 → 대전 시작(서버가 판을 가짐)");
    const B = await browser(rb.token, "미라");
    await A.send("Page.reload", {});
    await B.open();
    for (const X of [A, B]) await X.until(`App.screen === "game" && G && G.cfg.srv && Online.srv && Online.srv.live`, 30000, "새로 연 창이 판에 붙음");
    ok(true, "새로 연 두 창 모두 서버의 판에 붙음(첫 화면 대신)");
    await A.tap("#board");
    await A.until(`G && !document.querySelector(".mull-modal") || document.querySelector(".mull-modal")`, 5000);
    await A.go(-1); await sleep(500);
    ok(await A.ev(`App.screen === "game" && !!G && !!document.querySelector(".modal-wrap")`), "온라인 대전 중 뒤로가기: 판에 남음(창이 뜨거나 닫힘)");
    const id1 = await A.ev(`Online.srv.id`);
    const h2 = await A.hist();
    const blank2 = h2.entries.slice(0, h2.currentIndex).map(e => e.url).lastIndexOf("about:blank");
    await A.send("Page.navigateToHistoryEntry", { entryId: h2.entries[blank2].id }); await sleep(2500);
    await A.go(1);
    await A.until(`typeof Store !== "undefined" && document.readyState === "complete" && App.screen === "game" && G && G.cfg.srv && Online.srv && Online.srv.live`, 30000, "떠났다 돌아와 다시 붙음");
    ok(await A.ev(`Online.srv.id`) === id1, "떠났다 돌아오면 같은 온라인 판으로");
    ok(await B.ev(`App.screen === "game" && G && G.phase !== "over"`), "상대 창의 판도 그대로");
    await A.shot((PHONE ? "phone" : "pc") + "-3-online-resumed");
    ok(!A.logs.length && !B.logs.length, "오류 없음" + (A.logs.length + B.logs.length ? ": " + A.logs.concat(B.logs).slice(0, 3).join(" | ") : ""));
  } catch (e) {
    fail++; console.log("  ✗ " + (e && e.stack || e));
  } finally {
    console.log(`\n${pass} 통과 · ${fail} 실패`);
    for (const k of kids) try { k.kill("SIGKILL"); } catch (e) {}
    try { fs.rmSync(TMP, { recursive: true, force: true }); } catch (e) {}
    process.exit(fail ? 1 : 0);
  }
})();
