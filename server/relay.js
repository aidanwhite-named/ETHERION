/* ETHERION 서버 — 온라인 대전 중계 (2026-11-28)
   두 기기를 PeerJS(WebRTC)로 바로 잇지 못하는 망(통신사 LTE · 5G, 회사 · 학교 망)이 많고, PeerJS 무료 중계(TURN)는 죽어 있다.
   그래서 서버 모드의 대전(방 · 번호로 직접 연결)은 두 기기가 둔 수를 이 서버가 그대로 건넨다(js/online.js openRelay).
   서버는 메시지를 읽지 않고 차례대로 상대에게 넘길 뿐이다. 메모리에만 둔다(서버를 다시 켜면 사라진다).

   요청: POST /api/relay { a, … }   (로그인 필요)
     open                   → { code, key }        방장: 다섯 글자 번호 · 내 열쇠
     join  { code }         → { key } | { none } | { full }
     send  { code, key, s, m }                      s = 보내는 쪽의 차례 번호(1부터 — 다시 보내도 한 번만 들어간다)
     recv  { code, key, n } → { ms: [{n, m}], gone } long-poll: n 다음 것이 있으면 바로, 없으면 holdMs 뒤 빈 답.
                                                    gone = 상대가 닫았거나 · 오래 소식이 없거나 · 내보내졌다(남은 메시지를 먼저 준다)
     kick  { code, key }    방장: 들어온 상대를 내보내고 다음 사람을 기다린다(버전이 다른 상대 · 방의 도전자가 아닌 사람)
     close { code, key } */
"use strict";
const crypto = require("crypto");

const RELAY = {
  max: 500,          // 서버 전체 중계 수
  holdMs: 20000,     // recv를 붙잡는 시간
  goneMs: 60000,     // 상대가 이만큼 묻지 않으면 끊긴 것으로
  keep: 400,         // 한쪽이 받지 않고 쌓아 둘 메시지 수
  bytes: 64000,      // 메시지 하나 크기(JSON 글자 수) — 덱 두 벌이 든 start도 넉넉히
  /* 2026-11-29 보안 점검: 받지 않고 쌓아 두는 양 · 한 사람이 열어 두는 번호에 상한 (메모리를 채워 서버를 끄거나 번호 500개를 혼자 다 잡던 구멍) */
  sideBytes: 300000, // 한쪽이 받지 않고 쌓아 둘 크기(글자 수) — 보통은 받는 쪽이 바로 가져가 거의 비어 있다
  allBytes: 48e6,    // 서버 전체에 쌓아 둘 크기
  perUser: 2         // 한 사람이 열어 둘 번호(PC · 폰). 더 열면 가장 오래된 것을 닫는다
};
const RELAY_LIMITS = {
  relayOpen: { n: 20, ms: 60e3 },     // 한 사람 1분에 번호 20개
  relayJoin: { n: 30, ms: 60e3 },     // 한 사람 1분에 들어가기 30번(번호 어림 막기)
  relayMsg: { n: 900, ms: 60e3 }      // 한 사람 1분에 send · recv 900번
};
const ABC = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";   // js/online.js ROOM_ABC와 같다

function makeRelay({ limited, hit }) {
  const chans = new Map();   // code → { at, side: [방장, 상대], out: [내보낸 상대] }
  let total = 0;             // 서버 전체에 쌓인 크기
  const side = uid => ({ uid, key: crypto.randomBytes(16).toString("hex"), q: [], qb: 0, n: 0, s: 0, seen: Date.now(), closed: false, kicked: false, wait: null });
  const shiftQ = S => { const x = S.q.shift(); S.qb -= x.z; total -= x.z; };
  const empty = S => { while (S.q.length) shiftQ(S); };
  function drop(code) { const ch = chans.get(code); if (!ch) return; for (const x of ch.side.concat(ch.out)) if (x) { x.closed = true; empty(x); wake(x); } chans.delete(code); }
  const fail = (msg, x) => Object.assign({ ok: false, msg }, x);
  function newCode() { for (;;) { let c = ""; for (const b of crypto.randomBytes(5)) c += ABC[b % ABC.length]; if (!chans.has(c)) return c; } }
  function wake(S) { if (S.wait) { const w = S.wait; S.wait = null; w(); } }
  function find(b) {
    const ch = chans.get(String(b.code || "")), key = String(b.key || "");
    if (!ch || !key) return {};
    const i = ch.side.findIndex(x => x && x.key === key);
    if (i >= 0) return { ch, i, S: ch.side[i] };
    const S = ch.out.find(x => x.key === key);
    return S ? { ch, i: -1, S } : {};
  }
  /* 상대가 끊겼나: 닫음 · 내보내짐 · 오래 소식 없음 (아직 들어오지 않은 상대는 끊긴 것이 아니다) */
  function goneFor(ch, i, S) {
    if (S.kicked || S.closed) return true;
    const o = i >= 0 ? ch.side[1 - i] : null;
    return !!(o && (o.closed || Date.now() - o.seen > RELAY.goneMs));
  }
  function take(S, n) {
    while (S.q.length && S.q[0].n <= n) shiftQ(S);   // 받았다고 알린 것은 버린다
    return S.q.map(x => ({ n: x.n, m: x.m }));
  }

  function recv(b, req) {
    const { ch, i, S } = find(b);
    if (!S) return { ok: true, ms: [], gone: true };
    const n = +b.n || 0;
    S.seen = Date.now();
    const now = take(S, n);
    if (now.length || goneFor(ch, i, S)) return { ok: true, ms: now, gone: goneFor(ch, i, S) && !now.length };
    wake(S);   // 앞서 붙잡힌 recv가 있으면 먼저 돌려보낸다
    return new Promise(res => {
      let ended = false;
      const done = () => { if (ended) return; ended = true; clearTimeout(timer); S.seen = Date.now(); if (S.wait === done) S.wait = null; const ms = take(S, n); res({ ok: true, ms, gone: !ms.length && goneFor(ch, i, S) }); };
      const timer = setTimeout(done, RELAY.holdMs);
      S.wait = done;
      if (req) req.on("close", () => { if (ended) return; ended = true; clearTimeout(timer); if (S.wait === done) S.wait = null; res(null); });
    });
  }

  function handle(u, body, req) {
    if (!u) return fail("모험가가 없습니다.");
    const b = body && typeof body === "object" ? body : {}, a = String(b.a || "");
    if (a === "open") {
      if (limited("relayOpen", u.id)) return fail("대전을 너무 자주 열었습니다. 잠시 뒤에 다시 해 주세요.");
      if (chans.size >= RELAY.max) return fail("서버가 붐빕니다. 잠시 뒤에 다시 해 주세요.");
      hit("relayOpen", u.id);
      { const mine = [...chans].filter(([, c]) => c.side[0].uid === u.id).sort((x, y) => x[1].at - y[1].at);   // 한 사람이 열어 둘 번호는 perUser개 — 오래된 것부터 닫는다
        for (const [c] of mine.slice(0, Math.max(0, mine.length - RELAY.perUser + 1))) drop(c); }
      const code = newCode(), S = side(u.id);
      chans.set(code, { at: Date.now(), side: [S, null], out: [] });
      return { ok: true, code, key: S.key };
    }
    if (a === "join") {
      if (limited("relayJoin", u.id)) return fail("너무 자주 들어가려 했습니다. 잠시 뒤에 다시 해 주세요.");
      hit("relayJoin", u.id);
      const ch = chans.get(String(b.code || "").toUpperCase());
      if (!ch || ch.side[0].closed) return fail("그 번호의 방이 없습니다.", { none: true });
      if (ch.only && ch.only !== u.id) return fail("이 방의 도전자가 아닙니다.", { none: true });   // 방에서 연 대전: 그 방의 도전자만 (restrict)
      if (ch.side[1]) return fail("이 방에는 이미 상대가 있습니다.", { full: true });
      const S = side(u.id); ch.side[1] = S;
      return { ok: true, key: S.key };
    }
    if (limited("relayMsg", u.id)) return fail("요청이 너무 잦습니다.", { retry: true });
    hit("relayMsg", u.id);
    if (a === "recv") return recv(b, req);
    const { ch, i, S } = find(b);
    if (a === "send") {
      if (!S || i < 0 || goneFor(ch, i, S)) return fail("상대와 연결이 끊어졌습니다.", { gone: true });
      const o = ch.side[1 - i]; if (!o) return fail("상대가 아직 없습니다.", { gone: true });
      const s = Math.floor(+b.s || 0);
      S.seen = Date.now();
      if (s <= S.s) return { ok: true };   // 이미 받은 것(다시 보냄)
      let size = 0; try { size = JSON.stringify(b.m).length; } catch (e) { size = Infinity; }
      if (!b.m || typeof b.m !== "object" || size > RELAY.bytes) return fail("보낼 수 없는 메시지입니다.");
      if (o.q.length >= RELAY.keep || o.qb + size > RELAY.sideBytes) return fail("상대가 받지 않고 있습니다.", { retry: true });
      if (total + size > RELAY.allBytes) return fail("서버가 붐빕니다. 잠시 뒤에 다시 해 주세요.", { retry: true });
      S.s = s; o.q.push({ n: ++o.n, m: b.m, z: size }); o.qb += size; total += size; wake(o);
      return { ok: true };
    }
    if (a === "kick") {
      if (!S || i !== 0) return { ok: true };
      const o = ch.side[1];
      if (o) { o.kicked = true; ch.side[1] = null; ch.out.push(o); wake(o); }
      return { ok: true };
    }
    if (a === "close") {
      if (!S) return { ok: true };
      S.closed = true; wake(S);
      const o = i >= 0 ? ch.side[1 - i] : null; if (o) wake(o);
      return { ok: true };
    }
    return fail("모르는 중계 요청입니다.");
  }

  /* 둘 다 닫았거나 · 둘 다 오래 소식이 없는 중계는 지운다 (10초마다) */
  function sweep() {
    const now = Date.now();
    for (const [code, ch] of chans) {
      const live = ch.side.filter(x => x && !x.closed && now - x.seen < RELAY.goneMs * 2);
      if (!live.length) { drop(code); continue; }
      ch.out = ch.out.filter(x => { if (now - x.seen < RELAY.goneMs) return true; empty(x); return false; });
    }
  }
  const timer = setInterval(sweep, 10000); if (timer.unref) timer.unref();

  /* 2026-11-29 방(server/rooms.js start)에서 연 대전: 그 번호에는 그 방의 도전자만 들어온다.
     방장이 연 번호가 아니면 false. 먼저 끼어든 다른 사람이 있으면 내보낸다 */
  function restrict(code, hostUid, foeUid) {
    const ch = chans.get(String(code || ""));
    if (!ch || ch.side[0].uid !== hostUid || ch.side[0].closed) return false;
    ch.only = foeUid;
    const o = ch.side[1];
    if (o && o.uid !== foeUid) { o.kicked = true; ch.side[1] = null; ch.out.push(o); wake(o); }
    return true;
  }

  return { handle, sweep, restrict, count: () => chans.size, bytes: () => total, RELAY };
}

module.exports = { makeRelay, RELAY, RELAY_LIMITS };
