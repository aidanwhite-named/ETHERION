/* ETHERION v3.10 — 온라인 대전 (친구와 두 기기에서)
   - 서버 없이 두 브라우저를 바로 잇는다(WebRTC). 처음 서로를 찾는 일만 PeerJS의 공개 중계(0.peerjs.com)를 빌린다.
     PeerJS 스크립트는 처음 온라인 대전을 열 때 js/vendor/peerjs.min.js에서 읽는다(없으면 CDN · SRI 확인). 중계 때문에 인터넷은 있어야 한다.
   - 방을 만든 쪽(host)이 0번, 들어온 쪽(guest)이 1번 플레이어. 두 기기는 같은 시드로 같은 판을 계산하고(js/game.js GRand · shuffleG),
     서로 '둔 수'만 주고받는다: 준비 단계의 행동(act) · 준비 완료(ready) · 멀리건(mull) · 코인 다시 던지기(coin).
   - 받은 수는 도착한 차례대로 줄(q)에 쌓였다가 그 수를 기다리는 곳(상대 준비 · 멀리건 · 코인 창)이 하나씩 꺼낸다.
     항복 · 나가기 · 한 번 더 · 점검(sum)은 줄을 거치지 않고 바로 처리한다.
   - 턴마다 판의 요약(sum)을 맞대어, 두 기기의 판이 달라지면 알려 준다.
   - 시험: 주소 끝에 #local 을 붙이면 같은 컴퓨터의 두 탭끼리 BroadcastChannel로 잇는다(인터넷 없이).
   - 2026-11-28 서버로 연 게임(방 · 번호로 직접 연결)은 PeerJS 대신 게임 서버가 수를 건넨다(server/relay.js · openRelay).
     PeerJS는 직접 잇지 못하는 망(LTE · 5G · 회사 망)에서 무료 TURN에 기대는데 그 TURN이 죽어 있어 연결이 되지 않았다. PeerJS는 서버 없이 연 게임에만 쓴다. */
"use strict";

const ONLINE_VER = "3.10";
const PEER_PREFIX = "etherion-v310-";
/* 2026-11-25 PeerJS는 게임과 함께 낸 파일(js/vendor, npm 1.5.4 그대로)을 먼저 쓰고, 없을 때만 CDN — CDN 파일은 SRI로 내용이 같은지 확인한다 */
const PEER_SRI = "sha384-nlUQ8ZqCbvStErob+biJNzSgltf6urV3VGqhfIfzhmg9RXmpeRm76ELw0pYnKlTR";
const PEER_SRC = ["js/vendor/peerjs.min.js", "https://cdn.jsdelivr.net/npm/peerjs@1.5.4/dist/peerjs.min.js", "https://unpkg.com/peerjs@1.5.4/dist/peerjs.min.js"];
const ROOM_ABC = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";   // 헷갈리는 글자(0 O 1 I L) 뺌
const ACT_FNS = ["actPlace", "actEquip", "actCrystal", "actBurnHand", "actBurnField", "actMove", "actShuffle"];

/* 내 쪽에서 둔 행동은 상대에게도 보낸다. 상대가 보낸 행동은 원래 함수(ORIG)로 둔다 */
const ORIG_ACT = {};
for (const name of ACT_FNS) {
  const f = window[name]; ORIG_ACT[name] = f;
  window[name] = function (p, ...a) {
    if (typeof G !== "undefined" && G && G.cfg && G.cfg.srv && p && p.idx === G.me && !Online.applying) {   // 2026-11-29 서버가 갖는 판: 내 화면에 먼저 두고 서버에 보낸다 — 서버가 판정한 판이 돌아와 덮는다
      if (name === "actShuffle") { Online.srvAct(name, a); return true; }   // 덱이 기기에 없다 — 서버만 섞는다
      const ok = f(p, ...a); if (ok) Online.srvAct(name, a); return ok;
    }
    const r = f(p, ...a);
    if (r && typeof G !== "undefined" && G && G.online && p && p.idx === G.me && !Online.applying) Online.send({ t: "act", fn: name, a });
    return r;
  };
}

const Online = {
  peer: null, conn: null, role: null, code: "", deck: null, foeDeck: null, foeName: "",
  q: [], waiters: [], applying: false, wantAgain: false, foeAgain: false, sums: {}, warned: false,
  ui: null, lastSeed: 0,

  local() { return /#local\b/.test(location.hash); },
  relayOn() { return !this.local() && typeof Net !== "undefined" && Net.on && !!Net.token; },
  sig() {   // 카드 데이터가 같은지 (두 사람의 게임 파일 버전이 다르면 판이 어긋난다)
    const s = ONLINE_VER + JSON.stringify(RULES) + JSON.stringify(CARDS);
    let h = 5381; for (let i = 0; i < s.length; i++) h = (h * 33 + s.charCodeAt(i)) >>> 0;
    return h.toString(36);
  },
  newCode() { let c = ""; for (let i = 0; i < 5; i++) c += ROOM_ABC[Math.floor(Math.random() * ROOM_ABC.length)]; return c; },

  /* ---------- 잇기 ---------- */
  loadPeer() {
    if (window.Peer) return Promise.resolve(window.Peer);
    if (this._loading) return this._loading;
    const tryOne = i => new Promise((res, rej) => {
      if (i >= PEER_SRC.length) { rej(new Error("load")); return; }
      const s = document.createElement("script"); s.src = PEER_SRC[i]; s.async = true;
      if (/^https:/.test(PEER_SRC[i])) { s.integrity = PEER_SRI; s.crossOrigin = "anonymous"; }
      s.onload = () => (window.Peer ? res(window.Peer) : tryOne(i + 1).then(res, rej));
      s.onerror = () => { s.remove(); tryOne(i + 1).then(res, rej); };
      document.head.appendChild(s);
    });
    this._loading = tryOne(0).catch(e => { this._loading = null; throw e; });
    return this._loading;
  },
  /* host: 방을 열고 기다린다. onStatus(text)로 상태를 알린다 */
  async host(deck, onStatus) {
    this.reset(); this.role = "host"; this.deck = deck;
    if (this.local()) { this.code = this.newCode(); this.openLocal(); onStatus("ready"); return this.code; }
    if (this.relayOn()) {
      const r = await Net.fetch("POST", "/api/relay", { a: "open" });
      if (!r || !r.ok) throw new Error((r && r.msg) || "relay");
      this.code = r.code; this.conn = this.openRelay(r.code, r.key); onStatus("ready"); return this.code;
    }
    const Peer = await this.loadPeer();
    for (let tries = 0; tries < 4; tries++) {
      const code = this.newCode();
      const ok = await new Promise(res => {
        const peer = new Peer(PEER_PREFIX + code, { debug: 0 });
        peer.on("open", () => { this.peer = peer; this.code = code; res(true); });
        peer.on("error", e => {
          if (!this.peer) { peer.destroy(); res(e && e.type === "unavailable-id" ? false : e); return; }
          this.peerError(e);
        });
        peer.on("connection", c => {
          if (this.conn && this.conn.open) { c.on("open", () => { c.send({ t: "deny", why: "이 방에는 이미 상대가 있습니다." }); setTimeout(() => c.close(), 300); }); return; }
          this.bind(c);
        });
        peer.on("disconnected", () => { if (this.peer === peer && !peer.destroyed) try { peer.reconnect(); } catch (e) {} });
      });
      if (ok === true) { onStatus("ready"); return this.code; }
      if (ok !== false) throw ok;
    }
    throw new Error("code");
  },
  /* guest: 코드로 방에 들어간다 */
  async join(code, deck) {
    this.reset(); this.role = "guest"; this.deck = deck; this.code = code;
    if (this.local()) { this.openLocal(); this.send({ t: "hello", v: ONLINE_VER, sig: this.sig(), deck, em: 1 }); return; }
    if (this.relayOn()) {
      const r = await Net.fetch("POST", "/api/relay", { a: "join", code });
      if (!r || !r.ok) { const e = new Error(r && r.full ? "full" : (r && r.msg) || "relay"); if (r && r.none) e.type = "peer-unavailable"; throw e; }
      this.conn = this.openRelay(code, r.key);
      this.send({ t: "hello", v: ONLINE_VER, sig: this.sig(), deck, em: 1 });
      return;
    }
    const Peer = await this.loadPeer();
    await new Promise((res, rej) => {
      const peer = new Peer({ debug: 0 }); this.peer = peer;
      let opened = false;
      peer.on("open", () => {
        const c = peer.connect(PEER_PREFIX + code, { reliable: true, serialization: "json" });
        this.bind(c, () => { opened = true; this.send({ t: "hello", v: ONLINE_VER, sig: this.sig(), deck, em: 1 }); res(); });
        setTimeout(() => { if (!opened) rej(new Error("timeout")); }, 15000);
      });
      peer.on("error", e => { if (!opened) rej(e); else this.peerError(e); });
    });
  },
  bind(c, onOpen) {
    c.on("open", () => { this.conn = c; if (onOpen) onOpen(); });
    c.on("data", m => this.recv(m));
    c.on("close", () => { if (this.conn === c) this.lost(); });
    c.on("error", () => {});
  },
  /* 시험용: 같은 컴퓨터의 두 탭 */
  openLocal() {
    const me = Math.random().toString(36).slice(2);
    const bc = new BroadcastChannel("etherion-room-" + this.code);
    let other = null;
    bc.onmessage = e => {
      const { from, m } = e.data || {};
      if (from === me) return;
      if (!other) other = from;
      if (from !== other) return;
      if (m && m.t === "__close") { this.lost(); return; }
      this.recv(m);
    };
    this.conn = { open: true, local: true, send: m => bc.postMessage({ from: me, m: JSON.parse(JSON.stringify(m)) }), close: () => { try { bc.postMessage({ from: me, m: { t: "__close" } }); } catch (e) {} bc.close(); } };
  },
  /* 2026-11-28 서버 중계(server/relay.js): 보내기는 차례 번호를 붙여 하나씩(다시 보내도 한 번만), 받기는 long-poll */
  openRelay(code, key) {
    let live = true, s = 0, n = 0, chain = Promise.resolve(), ctl = null;
    const api = b => Net.fetch("POST", "/api/relay", Object.assign({ code, key }, b));
    const end = () => { if (!live) return; live = false; conn.open = false; try { if (ctl) ctl.abort(); } catch (e) {} if (this.conn === conn) this.lost(); };
    const conn = {
      open: true, relay: true,
      send: m => {
        const body = { a: "send", s: ++s, m };
        chain = chain.then(async () => {
          for (let i = 0; i < 5 && live; i++) {
            const r = await api(body);
            if (r && r.ok) return;
            if (r && r.gone) return end();
            if (r && !r.net && !r.retry) { console.warn("[online] relay send", r.msg); return; }
            await wait(700 * (i + 1));
          }
        });
      },
      kick: () => { chain = chain.then(() => api({ a: "kick" })); },   // 방장: 들어온 상대만 내보내고 계속 기다린다
      close: () => {
        if (!live) return; live = false; conn.open = false;
        try { if (ctl) ctl.abort(); } catch (e) {}
        chain = chain.then(() => api({ a: "close" }));   // 앞서 보낸 bye가 먼저 가도록 줄 뒤에
      }
    };
    (async () => {
      let fails = 0;
      while (live) {
        let r = null;
        try {
          ctl = new AbortController();
          const res = await fetch(Net.base + "/api/relay", { method: "POST", signal: ctl.signal,
            headers: { "Content-Type": "application/json", Authorization: "Bearer " + Net.token }, body: JSON.stringify({ a: "recv", code, key, n }) });
          r = await res.json();
        } catch (e) { r = null; }
        if (!live) return;
        if (r && r.ok) {
          fails = 0;
          for (const x of r.ms || []) { if (!live) return; if (x.n <= n) continue; n = x.n; this.recv(x.m); }
          if (r.gone) return end();
          continue;
        }
        if (++fails >= 8) return end();
        await wait(r && r.retry ? 3000 : 1500);
      }
    })();
    return conn;
  },
  /* 들어온 상대를 돌려보낸다(버전이 다름 · 방의 도전자가 아님). PeerJS는 그 연결만 닫고, 중계는 자리를 비워 다음 사람을 기다린다 */
  dropFoe() {
    const c = this.conn; if (!c || c.local) return;
    if (c.relay) c.kick(); else { this.conn = null; c.close(); }
  },
  peerError(e) { console.warn("[online] peer", e && e.type, e); },
  send(m) { try { if (this.conn && this.conn.open !== false) this.conn.send(m); } catch (e) { console.warn("[online] send", e); } },
  reset() {
    this.close();
    Object.assign(this, { role: null, code: "", foeDeck: null, foeName: "", q: [], waiters: [], wantAgain: false, foeAgain: false, sums: {}, warned: false, byeSeen: false, expect: null, foeEmote: false, srv: null });
  },
  close() {
    const c = this.conn, p = this.peer; this.conn = null; this.peer = null;
    try { if (c) c.close(); } catch (e) {}
    try { if (p) p.destroy(); } catch (e) {}
    this.flush();
  },
  /* 경기를 떠날 때 (대기실로) */
  leave() { this.send({ t: "bye" }); setTimeout(() => this.reset(), 150); },

  /* ---------- 2026-11-29 서버가 갖는 판 (server/match.js) ----------
     시드 · 두 덱 · 판정은 서버만 갖는다. 이 기기는 서버가 준 "내가 볼 판"(내 손패 · 공개된 전장 · 상대 손패 장수 · 덱 장수)을 그리고 수만 보낸다.
     준비 단계의 수는 내 화면에 먼저 두고(srvAct) 서버의 판이 돌아오면 그것으로 덮는다. 전투는 서버가 준 시드 · 시작 그림으로 이 기기가 그린다(js/game.js runCombat) */
  srv: null,
  HID: "__hid",   // 상대가 뒷면으로 놓은 마법의 자리(무슨 카드인지 이 기기는 모른다)
  srvPost(b) { const S = this.srv; return Net.fetch("POST", "/api/match", Object.assign({ id: S.id, ln: S.ln, en: S.en }, b)); },
  async srvJoin(id) {
    this.reset();
    if (!Object.prototype.hasOwnProperty.call(CARDS, this.HID)) Object.defineProperty(CARDS, this.HID, { value: { id: this.HID, name: "마법 카드", type: "spell", lv: 0, group: null, co: [], text: "", hid: true }, enumerable: false });
    const S = this.srv = { id, ver: -1, ln: 0, en: 0, nw: null, live: true, chain: Promise.resolve(), pend: 0, wake: [], ctl: null, log: [], combat: null, inCombat: false, doneTurn: 0 };
    const nw = await this.srvPost({ a: "poll", ver: -1 });
    if (!nw || !nw.ok || this.srv !== S) { if (this.srv === S) this.srv = null; throw new Error((nw && nw.msg) || "match"); }
    this.role = "srv"; this.me = nw.you; this.foeName = nw.names[1 - nw.you]; this.foeEmote = true;
    S.nw = nw; S.ver = nw.ver; S.log = nw.log.slice(); S.ln = nw.ln; S.en = nw.en;
    this.conn = { open: true, srv: true, send: m => this.srvSend(m), close: () => { if (!S.live) return; S.live = false; try { if (S.ctl) S.ctl.abort(); } catch (e) {} const w = S.wake; S.wake = []; for (const f of w) f(); } };
    if (this.ui) { this.ui.close(); this.ui = null; }
    const inRoom = typeof Rooms !== "undefined" && Rooms.inRoom();
    if (inRoom) Rooms.onBegin();
    document.querySelectorAll(".result, .modal-wrap").forEach(e => e.remove());
    const nm = i => String(nw.names[i] || "").replace(/[<>&"'`]/g, "").slice(0, 16) || (i ? "도전자" : "방장");
    const side = i => ({ name: nm(i), group: nw.groups[i], cards: {}, rec: nw.info && nw.info.rec ? nw.info.rec[i] : null });
    const cfg = { mode: "online", srv: true, me: this.me, p0: side(0), p1: side(1), trial: !!(nw.info && nw.info.trial && nw.info.trial[this.me]) };
    if (typeof App !== "undefined") { App.screen = "game"; if (typeof Bg !== "undefined") Bg.set("off"); }
    cfg.onExit = () => { if (typeof App !== "undefined") App.screen = null; if (typeof Rooms !== "undefined" && Rooms.inRoom()) Rooms.back(); else if (inRoom && typeof showRooms === "function") showRooms(); else if (typeof showLobby === "function") showLobby(); };
    startMatch(cfg);
    if (typeof FEEL !== "undefined") FEEL.play("match_found", .9);
    toast(`${this.foeName}와(과) 연결되었습니다. 행운을!`, "good");
    this.srvPoll(S);
  },
  /* 서버가 준 판을 화면의 판(G)에 옮긴다 */
  srvApply(nw) {
    const v = nw && nw.view, S = this.srv; if (!v || !G || !G.cfg.srv) return;
    G.turn = v.turn; G.attacker = v.attacker; G.rules = v.rules || {}; UID = v.uid; G.leave = Object.assign({}, v.leave || {});
    if (G.phase !== "over") G.phase = v.phase;
    v.players.forEach((vp, i) => {
      const p = G.players[i], keep = { name: p.name, rec: p.rec };
      Object.assign(p, JSON.parse(JSON.stringify(vp)), keep);
      p.hand = p.hand.map(h => (h.id ? h : { uid: h.uid, id: this.HID }));
      p.field = p.field.map(it => (!it ? null : it.hid ? { uid: it.uid, id: this.HID } : it));
      p.deck = Array(vp.deckN).fill(this.HID);
      for (const it of p.hand) G.reg[it.uid] = it;
      for (const it of p.field) if (it) { G.reg[it.uid] = it; if (it.item && it.item.uid != null) G.reg[it.item.uid] = it.item; }
    });
    G.log = S.log.map(x => ({ text: x.text, cls: x.cls || "" }));
    if (G.sel && G.sel.kind === "hand" && !G.players[G.me].hand.some(it => it.uid === G.sel.uid)) G.sel = null;
  },
  srvInit() { this.srvApply(this.srv.nw); },
  /* 서버 소식 하나를 받는다(poll · 수의 답 어느 쪽이든): 기록 · 소식은 겹치지 않게 잇고, 판은 보낸 수가 다 판정된 뒤 · 전투를 그리는 중이 아닐 때만 덮는다 */
  srvTake(nw, force) {
    const S = this.srv; if (!S || !nw || !nw.view || !S.live) return;
    { const from = nw.ln - nw.log.length; for (let k = Math.max(0, S.ln - from); k < nw.log.length; k++) S.log.push(nw.log[k]); S.ln = Math.max(S.ln, nw.ln); }
    for (const e of nw.ev || []) {
      if (e.n <= S.en) continue; S.en = e.n;
      if (e.p === this.me) continue;
      if (e.t === "emote") { if (typeof Emote !== "undefined") Emote.recv({ i: e.i }); }
      else if (e.t === "coin") this.recv({ t: "coin", k: e.k, flip: e.flip, heads: e.heads });
    }
    if (nw.ver < S.ver && !force) return;
    S.ver = nw.ver; S.nw = nw;
    if (nw.wait === "combat" && nw.combat && !S.inCombat) S.combat = nw.combat;
    if (nw.result) this.srvOver(nw);
    else if (this.srvStale(nw)) { /* 전투 전 그림 — 덮지 않는다 */ }
    else if (!S.inCombat && (S.pend === 0 || force) && this.inMatch() && G.phase !== "over") { this.srvApply(nw); render(); }
    /* 2026-11-29 서버가 시작 핸드 시한(server/match.js mullMs)으로 먼저 넘겼으면 멀리건 창을 '그대로 시작'으로 닫는다 */
    if (nw.wait !== "mull") { const mb = document.querySelector(".mull-modal .modal-btns .btn"); if (mb) mb.click(); }
    const w = S.wake; S.wake = []; for (const f of w) f();
  },
  /* 2026-11-29 내 화면은 이 전투를 다 그렸는데 서버는 아직 상대가 다 그리기를 기다리는 동안, 서버의 판은 "전투 전" 그림이다.
     그것으로 덮으면 쓰러진 유닛이 전장에 다시 생겼다가 다음 턴 판이 올 때 한꺼번에 소각장으로 날아갔다(사용자) — 다음 판이 올 때까지 내가 그린 전투 끝 그림을 둔다 */
  srvStale(nw) { const S = this.srv; return !!(S && nw && !nw.result && nw.wait === "combat" && nw.combat && nw.combat.turn === S.doneTurn); },
  srvOver(nw) {
    const S = this.srv; if (!this.inMatch() || G.phase === "over") return;
    if (!S.inCombat) this.srvApply(nw);
    G.winner = nw.result.winner; G.reason = nw.result.reason || ""; G.phase = "over";
    if (nw.result.how && nw.result.how !== "play" && G.winner === this.me && typeof FEEL !== "undefined") FEEL.play("foe_left", .8);
    const mb = document.querySelector(".mull-modal .modal-btns .btn"); if (mb) mb.click();
    if (typeof FX !== "undefined" && FX.coinAbort) FX.coinAbort();
    if (G.ready) { const r = G.ready; G.ready = null; G.control = null; r(); }
    this.flush();
    render();
  },
  async srvPoll(S) {
    let fails = 0;
    while (S.live && this.srv === S) {
      let r = null;
      try {
        S.ctl = new AbortController();
        const res = await fetch(Net.base + "/api/match", { method: "POST", signal: S.ctl.signal, headers: { "Content-Type": "application/json", Authorization: "Bearer " + Net.token }, body: JSON.stringify({ a: "poll", id: S.id, ver: S.ver, ln: S.ln, en: S.en }) });
        r = await res.json();
      } catch (e) { r = null; }
      if (!S.live || this.srv !== S) return;
      if (r && r.ok) { fails = 0; this.srvTake(r); if (r.result) return; continue; }
      if ((r && r.gone) || ++fails >= 8) { S.live = false; if (this.conn && this.conn.srv) this.lost(); const w = S.wake; S.wake = []; for (const f of w) f(); return; }
      await wait(1500);
    }
  },
  /* 준비 단계의 수: 차례대로 보낸다. 둘 수 없다는 답이 오면 서버의 판으로 되돌린다 */
  srvAct(fn, a) {
    const S = this.srv; if (!S || !S.live) return;
    S.pend++;
    S.chain = S.chain.then(() => this.srvPost({ a: "act", fn, v: a })).then(r => {
      S.pend--;
      if (r && r.bad) { toast(r.msg || "둘 수 없는 수입니다.", "warn"); this.srvTake(r, true); }
      else if (r && r.ok) this.srvTake(r);
      else if (r && !r.net && this.inMatch() && S.nw) { toast((r && r.msg) || "수를 보내지 못했습니다.", "warn"); if (S.pend === 0) { this.srvApply(S.nw); render(); } }
    }).catch(e => { S.pend = Math.max(0, S.pend - 1); console.warn("[online] act", e); });
  },
  /* 코인 다시 던지기: 결과(앞면인가)는 서버가 정한다. 던질 수 없으면 null */
  async srvCoin(n, uid, g, k) {
    const r = await this.srvPost({ a: "coin", n, uid, idx: g, k });
    if (r && r.ok && typeof r.heads === "boolean") { this.srvTake(r); return r.heads; }
    return null;
  },
  /* 예전 길(상대 기기에 보내기)로 나가던 말을 서버 요청으로 */
  srvSend(m) {
    const S = this.srv; if (!S || !S.live || !m) return;
    if (m.t === "act" && m.fn === "order") this.srvAct("order", m.a);
    else if (m.t === "coin" && m.flip == null) this.srvPost({ a: "coin", idx: null, k: m.k });
    else if (m.t === "emote") this.srvPost({ a: "emote", i: m.i });
    else if (m.t === "surrender" || m.t === "bye") { if (!S.nw || !S.nw.result) this.srvPost({ a: "quit" }); }
    else if (m.t === "again") toast(typeof Rooms !== "undefined" && Rooms.inRoom() ? "방으로 돌아가 다시 준비해 주세요." : "대기실에서 다시 방을 만들어 주세요.", "warn");
  },
  /* 판의 흐름: 서버가 기다리는 것(wait)에 따라 — 시작 핸드 → 준비(내 차례면 내가 두고 준비 완료) → 전투(그리고 끝났다고 알림) → … */
  async srvLoop(myG, deal) {
    const S = this.srv; let shown = null, mulled = false, first = false;
    const live = () => G === myG && S.live && this.srv === S && G.phase !== "over";
    const changed = () => new Promise(r => S.wake.push(r));
    if (deal) await openingDeal(myG, deal);
    while (live()) {
      const nw = S.nw;
      if (nw.result) break;
      if (nw.wait === "mull") {
        if (!mulled) {
          mulled = true; G.viewer = G.me; render();
          const mine = await mulliganUI(G.players[G.me]);
          if (!live()) break;
          const r = await this.srvPost({ a: "mull", u: mine }); if (r && r.ok) this.srvTake(r, true);
          if (live() && S.nw.wait === "mull") toast("상대가 시작 핸드를 고르는 중…", "");
          else if (mine.length) toast(`${mine.length}장을 새로 뽑았습니다.`, "good");
          continue;
        }
        await changed(); continue;
      }
      if (!first) {
        first = true; G.viewer = G.me; render(); sfx("first_turn");
        await phaseBanner(G.attacker === G.viewer ? "선공" : "후공", `동전 던지기 결과: ${G.players[G.attacker].name}이(가) 먼저 공격합니다`, "coin", 1500);
        continue;
      }
      const bk = G.turn + ":" + G.phase;
      if (bk !== shown) { shown = bk; const b = bannerFor(G.phase); if (b) { bannerSfx(b); await phaseBanner(b[0], b[1], b[2], 0, G.phase === "combat" ? 1 : 3, b[3]); } if (!live()) break; continue; }
      if (nw.wait === "prep") {
        if (nw.p === G.me) {
          const key = bk;
          await humanPrep(G.players[G.me]);
          if (!live()) break;
          G.control = null; G.sel = null; render();
          await S.chain;   // 보낸 수가 다 판정된 뒤에 준비 완료
          const r = await this.srvPost({ a: "ready" });
          if (r && r.ok) this.srvTake(r, true);
          else if (live() && G.turn + ":" + G.phase === key) { await wait(800); }   // 닿지 않았다 — 다시 둔다
        } else { if (G.control != null) { G.control = null; G.sel = null; render(); } await changed(); }
        continue;
      }
      if (nw.wait === "combat" && nw.combat && S.doneTurn !== nw.combat.turn) {
        S.combat = nw.combat; S.inCombat = true; G.control = null; G.phase = "combat"; render();
        try { await runCombat(); } finally { S.inCombat = false; }
        if (G !== myG || this.srv !== S) return;
        S.doneTurn = nw.combat.turn;
        if (G.phase === "over") break;
        const r = await this.srvPost({ a: "cdone", turn: nw.combat.turn });
        if (r && r.ok) this.srvTake(r, true); else if (S.nw && !this.srvStale(S.nw)) { this.srvApply(S.nw); render(); }
        continue;
      }
      await changed();
    }
    if (G !== myG) return;
    if (S.nw && S.nw.result && G.phase !== "over") this.srvOver(S.nw);
    render(); await T(500);
    if (G === myG) showResult();
  },

  /* ---------- 받기 ---------- */
  recv(m) {
    if (!m || typeof m !== "object") return;
    switch (m.t) {
      case "hello": return this.onHello(m);
      case "start": return this.onStart(m);
      case "deny": toast(m.why || "들어갈 수 없습니다.", "warn"); if (this.ui) this.ui.fail(m.why); this.reset(); return;
      case "surrender": return this.foeGone(`${this.foeName || "상대"}이(가) 나갔습니다.`);
      case "bye":
        this.foeAgain = false; this.byeSeen = true;
        if (this.inMatch() && G.phase !== "over") this.foeGone(`${this.foeName || "상대"}이(가) 경기를 떠났습니다.`);
        else if (this.ui) this.ui.fail("상대가 나갔습니다.");
        else toast(`${this.foeName || "상대"}이(가) 대기실로 돌아갔습니다.`, "warn");
        return;
      case "again": this.foeAgain = true; toast(`${this.foeName || "상대"}이(가) 한 번 더 하자고 합니다.`, "good"); this.tryAgain(); return;
      case "sum": return this.onSum(m);
      case "emote": if (typeof Emote !== "undefined") Emote.recv(m); return;   // 2026-11-28 이모티콘: 판의 수가 아니라 줄(q)을 거치지 않는다
    }
    this.q.push(m);
    if (this.waiters.length) this.waiters.shift()(this.q.shift());
  },
  /* 줄에서 다음 수를 꺼낸다. 경기가 끝나면 null */
  next(type) {
    if (this.q.length) {
      const m = this.q.shift();
      if (type && m.t !== type) this.desync(`expected ${type}, got ${m.t}`);
      return Promise.resolve(m);
    }
    if (!this.inMatch() || G.phase === "over") return Promise.resolve(null);
    return new Promise(res => this.waiters.push(m => { if (m && type && m.t !== type) this.desync(`expected ${type}, got ${m.t}`); res(m); }));
  },
  flush() { const w = this.waiters; this.waiters = []; for (const f of w) f(null); },
  inMatch() { return typeof G !== "undefined" && !!G && !!G.online; },
  lost() {
    this.conn = null;
    if (this.inMatch() && G.phase !== "over") this.foeGone("상대와 연결이 끊어졌습니다.");
    else if (this.ui) this.ui.fail("연결이 끊어졌습니다.");
    else if (this.inMatch() && !this.byeSeen) toast("상대와 연결이 끊어졌습니다.", "warn");
    this.foeAgain = false;
  },
  foeGone(reason) {
    if (!this.inMatch() || G.phase === "over") return;
    G.winner = G.me; G.reason = reason; G.phase = "over";
    if (typeof FEEL !== "undefined") FEEL.play("foe_left", .8);
    log(`◆ ${reason}`, "turn");
    const mb = document.querySelector(".mull-modal .modal-btns .btn"); if (mb) mb.click();   // 멀리건 창은 '그대로 시작'으로 닫는다
    if (G.ready) { const r = G.ready; G.ready = null; G.control = null; r(); }
    this.flush();
    render();
  },

  /* ---------- 경기 시작 ---------- */
  onHello(m) {
    if (this.role !== "host") return;
    if (m.v !== ONLINE_VER || m.sig !== this.sig()) {
      this.send({ t: "deny", why: "두 사람의 게임 버전이 다릅니다. 같은 ETHERION 폴더(같은 버전)로 해 주세요." });
      if (this.ui) this.ui.status("상대의 게임 버전이 달라 들어오지 못했습니다. 기다리는 중…");
      setTimeout(() => this.dropFoe(), 400);
      return;
    }
    if (!this.validDeck(m.deck)) { this.send({ t: "deny", why: "덱을 읽을 수 없습니다." }); return; }
    /* 2026-11-26 방(js/rooms.js)에서 연 대전: 그 방의 도전자만 받는다 — 코드를 어림해 붙은 다른 사람은 돌려보내고 계속 기다린다 */
    if (this.expect && String(m.deck.name || "") !== this.expect) {
      this.send({ t: "deny", why: "이 방의 도전자가 아닙니다." });
      setTimeout(() => { if (!this.inMatch()) this.dropFoe(); }, 400);
      return;
    }
    this.foeDeck = m.deck; this.foeEmote = !!m.em;
    this.startNew();
  },
  startNew() {
    const seed = (Math.random() * 4294967296) >>> 0;
    const decks = [this.deck, this.foeDeck];
    this.send({ t: "start", seed, decks, v: ONLINE_VER, em: 1 });
    this.begin(seed, decks);
  },
  onStart(m) {
    if (this.role !== "guest") return;
    /* 2026-11-29 방장 기기가 보낸 시작: 덱 두 벌이 올바르고 내 덱이 내가 보낸 그대로여야 한다 */
    if (!Array.isArray(m.decks) || m.decks.length !== 2 || !this.validDeck(m.decks[0]) || !this.validDeck(m.decks[1]) || !this.deck || m.decks[1].group !== this.deck.group || !this.sameCards(m.decks[1].cards, this.deck.cards) || !Number.isFinite(+m.seed)) {
      toast("상대가 보낸 대전 정보가 올바르지 않아 시작하지 않았습니다.", "warn"); if (this.ui) this.ui.fail("대전 정보가 올바르지 않습니다."); this.leave(); return;
    }
    this.foeEmote = !!m.em;
    this.begin(m.seed >>> 0, m.decks);
  },
  /* 2026-11-29 상대 기기가 보낸 덱: 그 깃발의 카드 · 같은 카드 최대 장수 · 정확히 RULES.deckSize장 (Store.validateDeck과 같은 규칙, 보유는 서버가 판 끝에 본다).
     예전엔 카드 ID만 봐서 아무 카드나 몇 장이든 넣은 덱 · 장수 10억(상대 화면 멈춤)이 통했다 */
  validDeck(d) {
    if (!d || typeof d !== "object" || typeof d.group !== "string" || !Object.prototype.hasOwnProperty.call(GROUPS, d.group)) return false;
    const cs = d.cards; if (!cs || typeof cs !== "object" || Array.isArray(cs)) return false;
    let n = 0;
    for (const id of Object.keys(cs)) {
      const k = cs[id], c = Object.prototype.hasOwnProperty.call(CARDS, id) ? CARDS[id] : null;
      if (k === 0) continue;
      if (!c || !deckable(c, d.group) || !Number.isInteger(k) || k < 0 || k > maxCopiesOf(c)) return false;
      n += k;
    }
    return n === RULES.deckSize;
  },
  sameCards(a, b) { const f = m => Object.keys(m || {}).filter(k => m[k] > 0).sort().map(k => k + ":" + m[k]).join(","); return f(a) === f(b); },
  begin(seed, decks) {
    this.me = this.role === "host" ? 0 : 1;
    this.foeName = decks[1 - this.me].name;
    this.q = []; this.waiters = []; this.sums = {}; this.wantAgain = this.foeAgain = false; this.warned = false; this.lastSeed = seed;
    if (this.ui) { this.ui.close(); this.ui = null; }
    const inRoom = typeof Rooms !== "undefined" && Rooms.inRoom();   // 2026-11-26 방에서 연 대전은 끝나면 방으로 돌아간다
    if (inRoom) Rooms.onBegin();
    document.querySelectorAll(".result, .modal-wrap").forEach(e => e.remove());
    const name = (d, i) => String(d.name || "").replace(/[<>&"'`]/g, "").slice(0, 16) || (i ? "도전자" : "방장");   // 2026-11-25 상대 기기가 보낸 이름은 HTML 글자를 빼고 씀
    const p0 = { name: name(decks[0], 0), group: decks[0].group, cards: decks[0].cards, rec: decks[0].rec };
    const p1 = { name: name(decks[1], 1), group: decks[1].group, cards: decks[1].cards, rec: decks[1].rec };
    if (p0.name === p1.name) p1.name += " ②";
    const cfg = { mode: "online", seed, me: this.me, p0, p1, trial: !!(this.deck && this.deck.trial) };   // v3.48 trial: 내 쪽이 체험 덱(서버 보상 검사)
    if (typeof App !== "undefined") { App.screen = "game"; if (typeof Bg !== "undefined") Bg.set("off"); }
    cfg.onExit = () => { if (typeof App !== "undefined") App.screen = null; if (typeof Rooms !== "undefined" && Rooms.inRoom()) Rooms.back(); else if (inRoom && typeof showRooms === "function") showRooms(); else if (typeof showLobby === "function") showLobby(); };
    startMatch(cfg);
    if (typeof FEEL !== "undefined") FEEL.play("match_found", .9);
    toast(`${this.foeName}와(과) 연결되었습니다. 행운을!`, "good");
  },

  /* ---------- 경기 중 ---------- */
  async mulligan(myG) {
    const me = G.players[G.me];
    G.viewer = G.me; render();
    const mine = await mulliganUI(me);
    if (G !== myG || G.phase === "over") return;
    this.send({ t: "mull", uids: mine });
    if (!this.q.length) toast("상대가 시작 핸드를 고르는 중…", "");
    const m = await this.next("mull");
    if (G !== myG || !m || G.phase === "over") return;
    // 두 사람 것을 0번 → 1번 차례로 (덱 섞기 난수의 차례를 맞춘다)
    for (const p of G.players) { const u = p.idx === G.me ? mine : (m.uids || []); if (u.length) actMulligan(p, u); }
    if (mine.length) toast(`${mine.length}장을 새로 뽑았습니다.`, "good");
    render();
  },
  async remotePrep(p) {
    const myG = G;
    G.control = null; G.sel = null; render();
    for (;;) {
      const m = await this.next();
      if (!m || G !== myG || G.phase === "over") return;
      if (m.t === "ready") return;
      if (m.t !== "act") { this.desync("prep got " + m.t); continue; }
      this.apply(p, m);
      render();
      await wait(140);
      if (G !== myG) return;
    }
  },
  apply(p, m) {
    if (m.fn === "order") {
      const by = new Map(p.hand.map(x => [x.uid, x])), nh = (m.a[0] || []).map(u => by.get(u)).filter(Boolean);
      if (nh.length === p.hand.length) p.hand = nh; else this.desync("order");
      return;
    }
    const f = ORIG_ACT[m.fn]; if (!f) { this.desync("fn " + m.fn); return; }
    this.applying = true;
    let ok = false;
    try { ok = f(p, ...(m.a || [])); } catch (e) { console.error(e); } finally { this.applying = false; }
    if (!ok) this.desync(`${m.fn}(${JSON.stringify(m.a)}) 실패`);
  },
  /* 판 요약: 두 기기가 같은 판을 보고 있는지 */
  digest() {
    const s = JSON.stringify([G.turn, G.attacker, UID, G.players.map(p => [p.life, p.deck, p.hand.map(x => x.uid + ":" + x.id), p.field.map(x => (x ? x.uid + ":" + x.id + ":" + (x.item ? x.item.id : "") : 0)), p.crystals, p.burn.length, p.reload, p.bonus || 0])]);
    let h = 5381; for (let i = 0; i < s.length; i++) h = (h * 33 + s.charCodeAt(i)) >>> 0;
    return h;
  },
  checkTurn() {
    if (!this.inMatch() || G.phase === "over" || G.cfg.srv) return;
    const h = this.digest(), k = G.turn;
    this.sums[k] = Object.assign(this.sums[k] || {}, { mine: h });
    this.send({ t: "sum", turn: k, h });
    this.cmpSum(k);
  },
  onSum(m) { this.sums[m.turn] = Object.assign(this.sums[m.turn] || {}, { theirs: m.h }); this.cmpSum(m.turn); },
  cmpSum(k) { const s = this.sums[k]; if (s && s.mine != null && s.theirs != null && s.mine !== s.theirs) this.desync("turn " + k + " sum"); },
  desync(why) {
    console.warn("[online] 판이 어긋남:", why);
    if (this.warned) return; this.warned = true;
    toast("두 기기의 판이 어긋났습니다. 이 판은 정확하지 않을 수 있어요 — 끝나면 다시 시작해 주세요.", "warn");
  },

  /* ---------- 한 번 더 ---------- */
  rematch() {
    if (!this.conn) { toast(typeof Rooms !== "undefined" && Rooms.inRoom() ? "상대가 이미 방으로 돌아갔습니다. 방으로 돌아가 다시 준비해 주세요." : "상대와 연결이 끊어져 있습니다. 대기실에서 다시 방을 만들어 주세요.", "warn"); return; }
    this.wantAgain = true; this.send({ t: "again" });
    toast(this.foeAgain ? "새 판을 시작합니다." : `${this.foeName || "상대"}에게 한 번 더를 청했습니다. 상대도 누르면 시작합니다.`, "good");
    this.tryAgain();
  },
  tryAgain() { if (this.role === "host" && this.wantAgain && this.foeAgain && this.foeDeck) this.startNew(); }
};

/* 턴이 시작될 때마다 판 요약을 맞댄다 */
(() => {
  const bt = window.beginTurn;
  window.beginTurn = function () { const r = bt.apply(this, arguments); if (typeof G !== "undefined" && G && G.online) Online.checkTurn(); return r; };
})();

/* ---------- 대기실 창 ---------- */
/* 2026-11-26 온라인 대전 = 방 목록(js/rooms.js). 서버 없이 연 게임(파일 · 로컬 앱) · #local 시험은 예전 번호 방식(onlineDirect) */
async function startOnline(f, opts) {   // opts.trial = v3.48 친구 초대 체험 덱
  // 2026-11-30 온라인 대전 앞에는 한눈에 보기를 띄우지 않는다(사용자) — 컴퓨터 대전 첫 판 앞에만(game.js startMatch)
  if (typeof Rooms !== "undefined" && Rooms.on()) return Rooms.open(f, opts);
  return onlineDirect(f, opts);
}
/* 번호로 직접 연결: 한 사람이 방을 열어 받은 다섯 글자 코드를 상대가 넣는다 (v3.10 방식 그대로) */
async function onlineDirect(f, opts) {
  const u = Store.user();
  const trial = opts && opts.trial && typeof trialDeckOf === "function" ? trialDeckOf(u) : null;
  if (opts && opts.trial && !trial) { toast("체험 기간이 끝났습니다.", "warn"); return; }
  if (!trial && !Store.deckPlayable(u, f)) { toast(`저장된 ${RULES.deckSize}장 덱이 있어야 대전할 수 있습니다.`, "warn"); return; }
  const deck = { name: u.id, group: f, cards: trial ? trial.cards : Store.deck(u, f).cards, trial: !!trial, rec: { w: (u.stats && u.stats.w) || 0, l: (u.stats && u.stats.l) || 0 } };   // v3.47 rec: 상대 깃발 명판에 보일 전적(화면에만)
  const v = await modal(`<h3>${typeof Rooms !== "undefined" && Rooms.on() ? "번호로 직접 연결" : "온라인 대전"}</h3>
    <p class="muted">친구와 각자의 컴퓨터에서 겨룹니다. 한 사람이 방을 만들고, 받은 <b>방 코드</b>를 친구에게 알려 주세요. 덱은 지금 고른 <b>${esc(GROUPS[f].name)}</b> 덱을 씁니다.</p>
    <div class="ol-choose">
      <button type="button" class="ol-pick" data-v="host"><b>방 만들기</b><span>코드를 받아 친구를 기다립니다</span></button>
      <div class="ol-pick ol-join"><b>방 들어가기</b><span>친구에게 받은 코드</span><input id="ol-code" maxlength="5" placeholder="ABCDE" autocomplete="off" spellcheck="false"><button type="button" class="btn primary" data-v="join">들어가기</button></div>
    </div>
    <p class="ol-note">인터넷이 필요합니다. 두 사람 모두 <b>같은 버전의 ETHERION</b>이어야 합니다.${Online.local() ? " <b>· 시험 모드(#local): 같은 컴퓨터의 두 탭</b>" : ""}</p>`,
    [{ label: "취소", value: false }], { cls: "ol-modal", onOpen: w => {
      const inp = w.querySelector("#ol-code");
      inp.addEventListener("input", () => { inp.value = inp.value.toUpperCase().replace(/[^A-Z0-9]/g, ""); });
      inp.addEventListener("keydown", e => { if (e.key === "Enter") w.querySelector('[data-v="join"]').click(); });
      w.addEventListener("click", e => {
        const b = e.target.closest("[data-v]"); if (!b) return;
        const code = inp.value.trim();
        if (b.dataset.v === "join" && code.length < 5) { toast("다섯 글자 방 코드를 넣어 주세요.", "warn"); inp.focus(); return; }
        w.remove(); (b.dataset.v === "host" ? onlineHostUI : onlineJoinUI)(deck, code);
      });
    } });
  if (v === false) return;
}
/* 기다리는 창: 상태 글을 바꾸고, 경기가 시작되면 닫힌다 */
function onlineWaitUI(title, body, onCancel) {
  const wrap = document.createElement("div");
  wrap.className = "modal-wrap";
  wrap.innerHTML = `<div class="modal ol-modal" role="dialog" aria-modal="true"><h3>${title}</h3>${body}<p class="ol-status"><i class="ol-spin"></i><span>연결하는 중…</span></p><div class="modal-btns"><button type="button" class="btn" data-x>취소</button></div></div>`;
  document.body.appendChild(wrap);
  const ui = {
    el: wrap,
    status(t) { const s = wrap.querySelector(".ol-status span"); if (s) s.textContent = t; },
    fail(t) { const s = wrap.querySelector(".ol-status"); if (s) { s.classList.add("bad"); s.innerHTML = `<span>${esc(t || "연결하지 못했습니다.")}</span>`; } wrap.querySelector("[data-x]").textContent = "닫기"; },
    close() { wrap.remove(); }
  };
  wrap.querySelector("[data-x]").addEventListener("click", () => { ui.close(); if (Online.ui === ui) Online.ui = null; onCancel(); });
  return ui;
}
async function onlineHostUI(deck) {
  const ui = onlineWaitUI("방 만들기", `<div class="ol-code-box"><span class="ol-code-label">방 코드</span><b class="ol-code">· · · · ·</b><button type="button" class="btn xs ghost ol-copy" disabled>복사</button></div>
    <p class="muted">이 코드를 친구에게 알려 주세요. 친구가 <b>대전 → 온라인 대전 → 방 들어가기</b>에 넣으면 바로 시작합니다.</p>`, () => Online.reset());
  Online.ui = ui;
  try {
    const code = await Online.host(deck, () => {});
    if (Online.ui !== ui) return;
    ui.el.querySelector(".ol-code").textContent = code;
    const cp = ui.el.querySelector(".ol-copy"); cp.disabled = false;
    cp.addEventListener("click", () => { try { navigator.clipboard.writeText(code).then(() => toast("방 코드를 복사했습니다.", "good"), () => {}); } catch (e) {} });
    ui.status("친구를 기다리는 중…");
  } catch (e) {
    console.warn(e);
    if (Online.ui === ui) ui.fail(e && e.message === "load" ? "온라인 연결 도구를 받지 못했습니다. 인터넷 연결을 확인해 주세요." : "방을 열지 못했습니다. 잠시 뒤 다시 해 주세요.");
  }
}
async function onlineJoinUI(deck, code) {
  const ui = onlineWaitUI("방 들어가기", `<div class="ol-code-box"><span class="ol-code-label">방 코드</span><b class="ol-code">${esc(code)}</b></div>`, () => Online.reset());
  Online.ui = ui;
  try {
    await Online.join(code, deck);
    if (Online.ui === ui) ui.status("연결되었습니다. 방장의 응답을 기다리는 중…");
  } catch (e) {
    console.warn(e);
    if (Online.ui !== ui) return;
    const t = e && e.type === "peer-unavailable" ? "그 코드의 방이 없습니다. 코드를 다시 확인해 주세요."
      : e && e.message === "full" ? "이 방에는 이미 상대가 있습니다."
      : e && e.message === "load" ? "온라인 연결 도구를 받지 못했습니다. 인터넷 연결을 확인해 주세요."
      : e && e.message === "timeout" ? "방장과 연결하지 못했습니다. (네트워크가 막혀 있을 수 있어요)"
      : "연결하지 못했습니다. 잠시 뒤 다시 해 주세요.";
    ui.fail(t); Online.reset();
  }
}
/* 2026-12-01 폰: 앱을 바꿨다 돌아오거나(안드로이드 · iOS) 사파리가 얼려 둔 페이지를 되살리면(bfcache) 붙잡아 둔 판 poll이 죽은 연결일 수 있다 —
   끊고 1.5초 뒤 새로 묻는다(srvPoll). 서버는 90초 안에 다시 물으면 그대로 이어 준다(MATCH.goneMs) */
if (typeof document !== "undefined") document.addEventListener("visibilitychange", () => {
  const S = Online.srv; if (!document.hidden && S && S.live && S.ctl) try { S.ctl.abort(); } catch (e) {}
});
