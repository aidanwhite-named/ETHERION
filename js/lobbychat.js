/* ETHERION — 대기실 채팅 · 공지 (2026-12-01, 사용자)
   LobbyChat: 대기실 가운데 채팅창. 서버 모드면 대기실에 있는 모험가끼리 주고받는다(server/lobby.js — POST /api/lobby, long-poll).
              서버 없이 연 게임은 예전처럼 이 기기에만 남는다(js/store.js ChatNet).
   Notice   : 관리자가 쓴 공지. 대기실 채팅창 머리와 대전 화면(예전 전투 기록 자리)에 뜬다.
              여러 개면 주사위처럼 위로 굴러 다음 공지가 나온다(마우스를 올리면 멈춤 · 점을 누르면 그 공지). 한 공지는 여러 줄일 수 있다.
              공지 쓰기 · 고치기는 관리자 보관소 "공지" 탭(js/screens.js showAdmin → LobbyChat.saveNotices).
   이름 · 글은 모두 esc()를 거쳐 넣는다(공지도 — 관리자가 쓴 글이라도 HTML로 읽지 않는다). */
"use strict";

const LobbyChat = {
  msgs: [], n: 0, nv: 0, online: 0,
  notices: [],
  gen: 0, ctl: null, fails: 0, listeners: [],

  on() { return typeof Net !== "undefined" && Net.on && !!Net.token; },
  api(a, body) { return Net.fetch("POST", "/api/lobby", Object.assign({ a }, body || {})); },
  emit() { for (const fn of this.listeners) { try { fn(); } catch (e) { console.warn(e); } } },
  onChange(fn) { this.listeners.push(fn); },

  /* 대기실에 들어오면 켜고, 나가면 끈다(App.screen이 lobby가 아니면 loop가 스스로 멈춘다) */
  start() {
    if (!this.on()) return;
    if (this.running) return;
    this.loop();
  },
  stop() { this.gen++; this.running = false; try { if (this.ctl) this.ctl.abort(); } catch (e) {} this.ctl = null; },
  async loop() {
    const gen = ++this.gen; this.running = true; this.fails = 0;
    while (gen === this.gen && App.screen === "lobby" && this.on()) {
      let r = null, status = 0;
      try {
        this.ctl = new AbortController();
        const res = await fetch(Net.base + "/api/lobby", { method: "POST", signal: this.ctl.signal,
          headers: { "Content-Type": "application/json", Authorization: "Bearer " + Net.token }, body: JSON.stringify({ a: "poll", n: this.n, nv: this.nv }) });
        status = res.status; r = await res.json();
      } catch (e) { r = null; }
      if (gen !== this.gen) return;
      if (r && r.ok) { this.fails = 0; this.apply(r); continue; }
      if (status === 401) { if (typeof Net !== "undefined") Net.lost(); break; }
      this.fails++;
      this.emit();
      await new Promise(ok => setTimeout(ok, status === 429 ? 4000 : Math.min(15000, 1500 * this.fails)));
    }
    if (gen === this.gen) this.running = false;
  },
  apply(r) {
    let fresh = false;
    if (typeof r.n === "number" && r.n < this.n) this.msgs = [];   // 서버를 다시 켰다 — 처음부터
    if (Array.isArray(r.msgs) && r.msgs.length) {
      const seen = new Set(this.msgs.map(m => m.n)), me = (Store.user() || {}).id;
      for (const m of r.msgs) if (!seen.has(m.n)) { this.msgs.push(m); if (this.primed && m.from !== me) fresh = true; }
      if (this.msgs.length > 120) this.msgs.splice(0, this.msgs.length - 120);
    }
    this.primed = true;
    if (typeof r.n === "number") this.n = r.n;
    if (Array.isArray(r.notices)) { this.notices = r.notices; Notice.set(r.notices); }
    if (typeof r.nv === "number") this.nv = r.nv;
    if (typeof r.online === "number") this.online = r.online;
    this.emit();
    if (fresh && typeof FEEL !== "undefined") FEEL.play("chat", .6);
  },
  async send(text) {
    text = String(text || "").trim(); if (!text) return true;
    if (!this.on()) { ChatNet.send(text); return true; }
    const r = await this.api("say", { text });
    if (!r || !r.ok) { toast((r && r.msg) || "보내지 못했습니다.", "warn"); return false; }
    return true;
  },
  /* 대전 화면 · 처음 들어올 때: 공지만 받는다 */
  async fetchNotices() {
    if (!this.on()) return;
    const r = await this.api("notices");
    if (!r || !r.ok || !Array.isArray(r.list)) return;
    const had = Notice.list.length;
    this.notices = r.list; this.nv = r.nv || this.nv; Notice.set(r.list);
    if (had !== r.list.length && typeof G !== "undefined" && G && G.cfg && !G.cfg.headless && typeof render === "function" && App.screen === "game") render();   // 대전 화면: 공지 상자를 넣거나 뺀다
  },
  async saveNotices(list) {
    const r = await this.api("setNotices", { list });
    if (r && r.ok) { this.notices = r.list; this.nv = r.nv; Notice.set(r.list); }
    return r;
  },
  /* 채팅 줄 HTML (서버 모드 · 로컬 모드 같은 모양) */
  linesHTML() {
    const u = Store.user(), me = u ? u.id : null;
    const rows = this.on() ? this.msgs : ChatNet.history().slice(-80).map(m => ({ from: m.from, admin: m.admin, text: m.text, at: m.at }));
    const sys = this.on()
      ? `<div class="msg sys">◈ 대기실에 입장했습니다. 대기실에 있는 모험가와 이야기를 나눌 수 있습니다.</div>`
      : `<div class="msg sys">◈ 대기실에 입장했습니다. 지금은 서버에 연결되어 있지 않아 메시지가 이 기기에만 남습니다.</div>`;
    return sys + rows.map(m => `<div class="msg${m.from === me ? " mine" : ""}${m.admin ? " adm" : ""}"><span class="who" data-i18n-skip>${m.admin ? '<i class="crown">♛</i>' : ""}${esc(m.from)}</span><span class="txt" data-i18n-skip>${esc(m.text)}</span><time>${fmtTime(m.at)}</time></div>`).join("");
  }
};

/* ---------- 공지 ---------- */
const Notice = {
  list: [], els: new Set(),
  BASE_MS: 5200, PER_CHAR: 45, MAX_MS: 14000,   // 공지 하나가 머무는 시간 = 5.2초 + 글자당 45ms (최대 14초)

  set(list) {
    const same = JSON.stringify(list.map(x => x.text)) === JSON.stringify(this.list.map(x => x.text));
    this.list = list.slice();
    if (!same) for (const el of [...this.els]) if (!el._ntcOwn) this.paint(el);
  },
  of(el) { return el._ntcOwn || this.list; },   // 관리자 미리 보기는 저장 전 글(el._ntcOwn)로 굴린다
  /* 빈 공지 자리. mount가 속을 채운다 */
  html(cls) { return `<section class="ntc${cls ? " " + cls : ""}${this.list.length ? "" : " empty"}${this.list.length > 1 ? " multi" : ""}" aria-label="공지" aria-live="polite"></section>`; },
  mount(el, own) {
    if (!el) return;
    for (const x of [...this.els]) if (!x.isConnected) this.unmount(x);
    if (own) el._ntcOwn = own;
    this.els.add(el); this.paint(el);
  },
  unmount(el) { clearTimeout(el._ntcT); this.els.delete(el); },
  itemHTML(x) { return `<div class="ntc-item" data-i18n-skip>${esc(x.text).replace(/\n/g, "<br>")}</div>`; },
  paint(el) {
    clearTimeout(el._ntcT);
    const L = this.of(el);
    el.classList.toggle("empty", !L.length);
    el.classList.toggle("multi", L.length > 1);
    if (!L.length) { el.innerHTML = ""; return; }
    el._ntcI = Math.min(el._ntcI != null ? el._ntcI : this.lastI || 0, L.length - 1);
    el.innerHTML = `<span class="ntc-tag"><i aria-hidden="true"></i>공지</span>
      <div class="ntc-vp">${this.itemHTML(L[el._ntcI])}</div>
      ${L.length > 1 ? `<span class="ntc-dots">${L.map((_, i) => `<button type="button" class="${i === el._ntcI ? "on" : ""}" data-ntc="${i}" aria-label="공지 ${i + 1}"></button>`).join("")}</span>` : ""}`;
    if (!el._ntcBound) {
      el._ntcBound = true;
      el.addEventListener("pointerenter", e => { if (e.pointerType !== "mouse") return; el._ntcHold = true; clearTimeout(el._ntcT); });   // 마우스를 올리면 멈춤(터치는 멈추지 않음)
      el.addEventListener("pointerleave", e => { if (e.pointerType !== "mouse") return; el._ntcHold = false; this.next(el, 0); });
      el.addEventListener("click", e => { const b = e.target.closest("[data-ntc]"); if (b) { e.stopPropagation(); this.go(el, +b.dataset.ntc); } });
    }
    this.fitVp(el);
    this.next(el, 0);
  },
  /* 보는 자리 높이 = 가장 긴 공지의 높이(공지마다 상자가 들썩이지 않게) */
  fitVp(el) {
    const vp = el.querySelector(".ntc-vp"); if (!vp || !vp.clientWidth) return;
    const probe = document.createElement("div"); probe.className = "ntc-item ntc-probe";
    probe.style.cssText = "position:absolute;visibility:hidden;left:0;right:0;top:0";
    vp.appendChild(probe);
    let h = 0; for (const x of this.of(el)) { probe.innerHTML = esc(x.text).replace(/\n/g, "<br>"); h = Math.max(h, probe.offsetHeight); }
    probe.remove();
    vp.style.height = h ? h + "px" : "";
  },
  next(el, delay) {
    clearTimeout(el._ntcT);
    const L = this.of(el);
    if (L.length < 2 || el._ntcHold || !el.isConnected) return;
    const cur = L[el._ntcI] || L[0];
    const ms = delay || Math.min(this.MAX_MS, this.BASE_MS + cur.text.length * this.PER_CHAR);
    el._ntcT = setTimeout(() => this.go(el, (el._ntcI + 1) % this.of(el).length), ms);
  },
  /* 주사위처럼 굴리기: 지금 공지는 위로 넘어가며 눕고, 다음 공지가 아래에서 일어선다 (transform · opacity만) */
  go(el, i) {
    if (!el.isConnected) { this.unmount(el); return; }
    const L = this.of(el), vp = el.querySelector(".ntc-vp"); if (!vp || !L[i]) return;
    const old = vp.querySelector(".ntc-item:not(.out)");
    el._ntcI = i; if (!el._ntcOwn) this.lastI = i;
    vp.insertAdjacentHTML("beforeend", this.itemHTML(L[i]));
    const nu = vp.lastElementChild;
    const RM = matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (old && !RM && nu.animate) {
      old.classList.add("out");
      const o = { duration: 620, easing: "cubic-bezier(.45,.05,.3,1)", fill: "forwards" };
      old.animate([{ transform: "translateY(0) rotateX(0deg)", opacity: 1 }, { transform: "translateY(-55%) rotateX(80deg)", opacity: 0 }], o).onfinish = () => old.remove();
      nu.animate([{ transform: "translateY(55%) rotateX(-80deg)", opacity: 0 }, { transform: "translateY(0) rotateX(0deg)", opacity: 1 }], o);
    } else if (old) old.remove();
    el.querySelectorAll("[data-ntc]").forEach(b => b.classList.toggle("on", +b.dataset.ntc === i));
    this.next(el, 0);
  }
};
addEventListener("resize", () => { clearTimeout(Notice._rz); Notice._rz = setTimeout(() => { for (const el of Notice.els) if (el.isConnected) Notice.fitVp(el); }, 150); });
/* 2026-12-01 폰: 앱을 바꿨다 돌아오거나(안드로이드 · iOS) 사파리가 페이지를 얼려 두었다 되살리면(bfcache) 붙잡아 둔 poll은 끊겼거나 죽은 연결일 수 있다 —
   기다리지 않고 바로 새로 묻는다(실패가 쌓였으면 최대 15초 기다리던 것도 건너뛴다) */
document.addEventListener("visibilitychange", () => { if (!document.hidden && LobbyChat.running) { LobbyChat.stop(); LobbyChat.start(); } });
