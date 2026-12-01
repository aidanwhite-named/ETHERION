/* ETHERION 서버 — 대기실 채팅 · 공지 (2026-12-01, 사용자)
   대기실 가운데 채팅창(js/lobbychat.js)에 대기실에 있는 모험가끼리 쓰는 채팅을 건네고, 관리자가 쓴 공지를 내준다.

   - 채팅은 메모리에만 둔다(db.json에 쓰지 않음, 서버를 다시 켜면 사라짐). 최근 LOBBY.keep 줄만 남긴다.
   - 공지는 서버 데이터(db.notices = { ver, list: [{ id, text, at, by }] })에 남는다. 관리자(u.admin)만 고친다 — 관리자 보관소 "공지" 탭.
     공지 하나는 여러 줄일 수 있다(줄바꿈 \n, LOBBY.noticeLines 줄까지).
   - 받은 글은 믿지 않는다: 제어 글자 · 보이지 않는 글자를 빼고 길이를 자른다(clean). 화면에는 esc()로만 넣는다(기기 쪽).
   - 너무 잦은 글은 막는다(LOBBY_LIMITS — server.js LIMITS에 합쳐짐) · 같은 글을 잇달아 보내도 막는다.

   요청: POST /api/lobby { a, … }
     poll { n, nv }      → { msgs: n 다음 줄들, n, notices?(nv가 다를 때만), nv, online } (long-poll — 새 줄 · 공지가 없으면 20초 붙잡음)
     say  { text }       → { ok }
     notices             → { list, nv }  (대전 화면이 공지만 받을 때)
     setNotices { list: ["공지 글", …] }   관리자만 → { list, nv } */
"use strict";
const crypto = require("crypto");

const LOBBY = {
  chat: 200,           // 채팅 한 줄 글자 수
  keep: 100,           // 서버가 남기는 채팅 줄 수
  first: 50,           // 처음 들어온 기기에 주는 줄 수
  holdMs: 20000,       // long-poll을 붙잡는 시간
  seenMs: 45000,       // 이만큼 묻지 않으면 대기실에 없는 사람
  sameMs: 30000,       // 같은 글을 잇달아 보내지 못하는 시간
  notices: 8,          // 공지 수
  noticeLen: 300,      // 공지 하나의 글자 수
  noticeLines: 4       // 공지 하나의 줄 수
};
const LOBBY_LIMITS = {
  lobbyChat: { n: 5, ms: 10e3 },      // 한 사람 10초에 채팅 5줄
  lobbyChatMin: { n: 20, ms: 60e3 },  // 한 사람 1분에 채팅 20줄
  lobbyNotice: { n: 30, ms: 60e3 }    // 관리자 1분에 공지 저장 30번
};

function makeLobby({ db, log, limited, hit, markDirty }) {
  const msgs = [];              // { n, from, admin, guest, text, at }
  let lastN = 0;
  const waiters = new Set();    // { done }
  const seen = new Map();       // uid → 마지막으로 물은 때
  const lastSay = new Map();    // uid → { text, at }

  /* ---------- 글 다듬기 ---------- */
  const CTRL = new RegExp("[\\u0000-\\u0009\\u000b-\\u001f\\u007f\\u200b-\\u200f\\u2028-\\u202f\\ufeff]", "g");   // 줄바꿈(\n) 말고 제어 글자 · 보이지 않는 글자 · 글 방향 뒤집기
  const clean = (s, n) => String(s == null ? "" : s).replace(/\r\n?/g, "\n").replace(CTRL, " ").replace(/\s+/g, " ").trim().slice(0, n);
  const cleanNotice = s => String(s == null ? "" : s).replace(/\r\n?/g, "\n").replace(CTRL, " ").split("\n")
    .map(l => l.replace(/\s+/g, " ").trim()).filter(Boolean).slice(0, LOBBY.noticeLines).join("\n").slice(0, LOBBY.noticeLen);

  /* ---------- 공지 (db.notices) ---------- */
  function store() {
    if (!db.notices || typeof db.notices !== "object" || !Array.isArray(db.notices.list)) db.notices = { ver: 1, list: [] };
    return db.notices;
  }
  const noticeView = () => store().list.map(x => ({ id: x.id, text: x.text, at: x.at }));

  /* ---------- 알림 ---------- */
  function bump() { const list = [...waiters]; waiters.clear(); for (const w of list) w.done(); }
  function online() {
    const now = Date.now(); let k = 0;
    for (const [uid, t] of seen) { if (now - t > LOBBY.seenMs) seen.delete(uid); else k++; }
    return k;
  }
  function since(n) {
    n = Math.floor(+n || 0);
    if (n <= 0 || n > lastN) return msgs.slice(-LOBBY.first);   // 처음 · 서버를 다시 켠 뒤
    return msgs.filter(m => m.n > n);
  }
  function answer(b) {
    const N = store(), out = { ok: true, msgs: since(b.n), n: lastN, nv: N.ver, online: online() };
    if ((+b.nv || 0) !== N.ver) out.notices = noticeView();
    return out;
  }

  /* ---------- 요청 ---------- */
  const fail = msg => ({ ok: false, msg });
  function poll(u, b, req) {
    seen.set(u.id, Date.now());
    const N = store(), n = Math.floor(+b.n || 0);
    if (n !== lastN || (+b.nv || 0) !== N.ver) return answer(b);
    return new Promise(res => {
      let ended = false;
      const w = { done: () => { if (ended) return; ended = true; clearTimeout(timer); waiters.delete(w); seen.set(u.id, Date.now()); res(answer(b)); } };
      const timer = setTimeout(w.done, LOBBY.holdMs);
      waiters.add(w);
      if (req) req.on("close", () => { if (ended) return; ended = true; clearTimeout(timer); waiters.delete(w); res(null); });
    });
  }
  function say(u, b) {
    const text = clean(b.text, LOBBY.chat); if (!text) return fail("빈 글입니다.");
    if (limited("lobbyChat", u.id) || limited("lobbyChatMin", u.id)) return fail("채팅이 너무 잦습니다. 잠깐 쉬었다가 보내 주세요.");
    const prev = lastSay.get(u.id), now = Date.now();
    if (prev && prev.text === text && now - prev.at < LOBBY.sameMs) return fail("같은 글을 잇달아 보낼 수 없습니다.");
    hit("lobbyChat", u.id); hit("lobbyChatMin", u.id);
    lastSay.set(u.id, { text, at: now });
    seen.set(u.id, now);
    msgs.push({ n: ++lastN, from: u.id, admin: !!u.admin, guest: !!u.guest, text, at: now });
    if (msgs.length > LOBBY.keep) msgs.splice(0, msgs.length - LOBBY.keep);
    bump();
    return { ok: true, n: lastN };
  }
  function setNotices(u, b) {
    if (!u.admin) return fail("관리자만 공지를 고칠 수 있습니다.");
    if (limited("lobbyNotice", u.id)) return fail("너무 잦습니다. 잠깐 뒤에 다시 저장해 주세요.");
    hit("lobbyNotice", u.id);
    if (!Array.isArray(b.list)) return fail("공지 목록이 없습니다.");
    const N = store(), old = new Map(N.list.map(x => [x.text, x])), now = Date.now();
    const list = b.list.slice(0, LOBBY.notices).map(cleanNotice).filter(Boolean)
      .map(text => old.get(text) || { id: crypto.randomBytes(4).toString("hex"), text, at: now, by: u.id });
    N.list = list; N.ver = (N.ver || 1) + 1;
    markDirty();
    log("공지", `${u.id} · ${list.length}개`);
    bump();
    return { ok: true, list: noticeView(), nv: N.ver };
  }

  function handle(u, body, req) {
    if (!u) return fail("모험가가 없습니다.");
    const b = body && typeof body === "object" ? body : {}, a = String(b.a || "");
    if (a === "poll") return poll(u, b, req);
    if (a === "say") return say(u, b);
    if (a === "notices") { const N = store(); return { ok: true, list: noticeView(), nv: N.ver }; }
    if (a === "setNotices") return setNotices(u, b);
    return fail("모르는 대기실 요청입니다.");
  }
  /* 계정을 지우거나 로그인이 모두 끊기면 대기실에서도 뺀다 */
  function forget(uid) { seen.delete(uid); lastSay.delete(uid); }
  const timer = setInterval(() => { online(); const now = Date.now(); for (const [k, v] of lastSay) if (now - v.at > LOBBY.sameMs) lastSay.delete(k); }, 60e3);
  if (timer.unref) timer.unref();

  return { handle, forget, online, LOBBY };
}

module.exports = { makeLobby, LOBBY, LOBBY_LIMITS };
