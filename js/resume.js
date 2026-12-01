/* ETHERION — 브라우저 뒤로가기 · 새로 고침 뒤에도 판이 남게 (2026-12-01, 사용자: "뒤로가기 하고 다시 돌아오면 사라진다")
   예전: 게임은 한 페이지인데 화면 전환을 브라우저 기록(history)에 두지 않아, 뒤로가기 = 페이지를 떠남이었다. 돌아오면 페이지를 새로 읽어
   첫 화면(타이틀)부터 — 하던 판은 기기에 남지 않았다(온라인 판은 서버에 남아 있었지만 다시 붙는 길이 첫 화면에 없었다).

   1) BackNav — 게임 안의 뒤로가기는 페이지를 떠나지 않는다.
      - 사람이 화면을 누를(pointerdown · keydown) 때마다 브라우저 기록에 "지킴 칸"을 둘까지 채운다(history.state.eth = 0 · 1 · 2).
        사용자 활성화 없이 쌓은 기록은 크롬이 뒤로가기 때 건너뛰므로(history manipulation intervention), 누를 때만 쌓는다.
      - 뒤로가기(popstate) = 게임 안의 "뒤로": 창이 떠 있으면 닫기(바깥 누름과 같음 — 닫을 수 없는 창은 그대로) → 대전 중이면 나가기 확인(surrender)
        → 큰 카드 · 지도 · 연대기처럼 덮은 것은 Esc → 대기실 밖 화면은 대기실로(App.back) → 대기실 · 첫 화면은 2.5초 안에 한 번 더 누르면 떠난다.
      - http(s)로 연 게임에서만(파일 · 앱 껍데기는 앱의 뒤로 단추가 따로 있다 — android MainActivity).
   2) Resume — 페이지를 떠났다 돌아와도(뒤로 → 앞으로 · 새로 고침 · 주소 다시 열기) 하던 판으로.
      - 컴퓨터와 대전 · 순례 · 원정: 판 시드 + 사람 쪽 기록(G.vlog — 서버 검산 · 다시보기와 같은 기록, js/replays.js가 모든 컴퓨터 판에 keepLog)을
        페이지가 가려질 때(pagehide · visibilitychange) localStorage에 둔다. 다시 열면 같은 시드 · 같은 판 번호(cfg.mid)로 기록을 속도 0으로 다시 둔 뒤
        (game.js loop의 G.ffwd · replayPrep), 기록이 끝난 자리부터 사람이 둔다(Resume.live). 판이 끝났거나 대기실에서 닫으면 지운다.
        시작 핸드를 고르던 중에 떠났으면 "그대로 시작"으로, 전투(코인 창) 중이었으면 그 전투는 다시 던지기 없이 끝까지 간다.
      - 온라인: 서버가 판을 갖고 있다(server/match.js). 로그인돼 있고 서버의 방 목록이 "내 방"(mine)을 주면 방으로 들어가고,
        방 소식이 그 판에 다시 붙인다(js/rooms.js refresh → join → enter → apply → Online.srvJoin). 서버는 90초 동안 묻지 않으면 끊긴 것으로 친다
        (MATCH.goneMs · ROOM.playMs) — 그 안에 돌아와야 한다.
   확인: tools/resume/test.js(headless Chrome · 임시 서버). */
"use strict";

const Resume = {
  KEY: "etherion.resume",
  MAX_MS: 12 * 3600e3,   // 이보다 오래된 기록은 버린다
  speed: null,
  can(g) { return !!(g && g.cfg && g.mode === "ai" && !g.cfg.headless && !g.cfg.replayView && g.cfg.seed != null && Array.isArray(g.vlog) && g.phase !== "over" && !g.quit); },
  save() {
    try {
      const g = typeof G !== "undefined" ? G : null;
      if (!this.can(g)) { localStorage.removeItem(this.KEY); return; }
      const u = typeof Store !== "undefined" ? Store.user() : null; if (!u) return;
      const skip = new Set(["replay", "replayAll", "onExit", "rand", "expect", "resume", "speed"]);
      const cfg = JSON.parse(JSON.stringify(g.cfg, (k, v) => (skip.has(k) ? undefined : v)));
      localStorage.setItem(this.KEY, JSON.stringify({ v: 1, at: Date.now(), uid: u.id, speed: g.ffwd ? this.speed : g.speed, turn: g.turn, cfg, log: g.vlog }));
    } catch (e) { /* 저장소가 막힌 창 — 이어하기만 못 한다 */ }
  },
  clear() { try { localStorage.removeItem(this.KEY); } catch (e) {} },
  load() {
    try {
      const x = JSON.parse(localStorage.getItem(this.KEY) || "null");
      if (!x || x.v !== 1 || !(Date.now() - x.at < this.MAX_MS) || !Array.isArray(x.log) || !x.cfg || x.cfg.mode !== "ai" || x.cfg.seed == null || !x.cfg.p0 || !x.cfg.p1) return null;
      const u = typeof Store !== "undefined" ? Store.user() : null;
      return u && u.id === x.uid ? x : null;
    } catch (e) { return null; }
  },
  exitFor(cfg) {
    if (cfg.pil && typeof showPilgrim === "function") { const f = cfg.p0.group; return () => { App.screen = null; App.pilTab = "road"; showPilgrim(f); }; }
    if (cfg.exp && typeof showExpedition === "function") return () => { App.screen = null; showExpedition(); };
    return () => { App.screen = null; showLobby(); };
  },
  start(x) {
    const cfg = Object.assign({}, x.cfg, { resume: true, replay: x.log.slice(), replayAll: x.log.slice(), speed: 0 });
    this.speed = typeof x.speed === "number" && x.speed > 0 ? x.speed : null;
    App.screen = "game"; if (typeof Bg !== "undefined") Bg.set("off");
    cfg.onExit = this.exitFor(cfg);
    startMatch(cfg);
    toast("하던 대전을 이어서 합니다.", "good");
  },
  /* 기록을 다 두었다: 이제부터 사람이 둔다 (game.js loop가 부른다) */
  live(myG) {
    if (typeof G === "undefined" || G !== myG || !G.ffwd) return;
    G.ffwd = false;
    G.speed = this.speed != null ? this.speed : Prefs.get("speed", 1);
    const c = G.cfg; delete c.resume; delete c.speed; c.replay = null; c.replayAll = null;   // "한 번 더"(cfg 복사)가 새 판으로 시작하게
    render();
  },
  /* 첫 화면 대신: 이어 갈 컴퓨터 판이 있으면 그 판으로 (js/screens.js boot) */
  boot() {
    const x = this.load(); if (!x) return false;
    try { this.start(x); return true; }
    catch (e) { console.warn("[resume]", e); this.clear(); try { G = null; } catch (_) {} return false; }
  },
  /* 온라인: 서버에 내 방이 있으면(대전 중이면 판에 다시 붙는다) 그 방으로 */
  async online() {
    try {
      if (typeof Rooms === "undefined" || !Rooms.on() || !Store.user()) return;
      const r = await Rooms.api("list");
      if (!r || !r.ok || !r.mine || Rooms.room) return;
      if (App.screen !== "title" && App.screen !== "lobby") return;   // 그사이 사람이 다른 데로 갔다
      const u = Store.user(); if (!u || !Rooms.pickDefault(u, App.lobbyGroup)) return;
      const row = (r.rooms || []).find(x => x.id === r.mine);
      toast(row && row.status === "play" ? "하던 온라인 대전으로 돌아갑니다." : "있던 방으로 돌아갑니다.", "good");
      showRooms();   // Rooms.refresh가 mine에 다시 들어가고, 방 소식이 대전 중인 판에 붙인다
    } catch (e) { console.warn("[resume] online", e); }
  }
};

const BackNav = {
  on: typeof location !== "undefined" && /^https?:$/.test(location.protocol) && typeof history !== "undefined" && !!history.pushState,
  lastAt: 0, leaving: false,
  lv() { const s = history.state; return s && typeof s.eth === "number" ? s.eth : -1; },
  arm() {
    if (!this.on || this.leaving) return;
    try {
      let lv = this.lv();
      if (lv < 0) { history.replaceState(Object.assign({}, history.state || {}, { eth: 0 }), ""); lv = 0; }
      while (lv < 2) history.pushState({ eth: ++lv }, "");
    } catch (e) {}
  },
  pop() {
    if (!this.on || this.leaving || typeof App === "undefined") return;
    const wraps = document.querySelectorAll(".modal-wrap");
    if (wraps.length) { wraps[wraps.length - 1].dispatchEvent(new MouseEvent("click", { bubbles: true })); return; }   // 닫을 수 있는 창이면 닫힌다(바깥 누름과 같음)
    if (document.querySelector(".result")) return;   // 결과 화면은 그 단추로
    if (App.screen === "game") { if (typeof G !== "undefined" && G && G.phase !== "over" && typeof surrender === "function") surrender(); return; }   // 대전: "게임에서 나갈까요?"
    if (App.screen === "leaving") return;   // 입장 연출 중
    if (App.back && App.back()) return;   // 대기실 밖 화면 → 대기실로(Esc와 같음 — 방은 "방 나가기" 확인)
    const top = document.elementFromPoint(innerWidth / 2, innerHeight / 2);
    if (top && !top.closest("#app, #portal")) { document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true })); return; }   // 큰 카드 · 지도 · 연대기
    if (Date.now() - this.lastAt < 2500) { this.leave(); return; }
    this.lastAt = Date.now();
    toast("뒤로가기를 한 번 더 누르면 게임을 떠납니다.", "");
  },
  leave() {
    this.leaving = true;
    history.go(-(Math.max(0, this.lv()) + 1));
    setTimeout(() => { this.leaving = false; }, 1500);   // 앞 페이지가 없으면(새 탭으로 연 게임) 그대로 남는다
  }
};

if (typeof addEventListener === "function" && typeof document !== "undefined") {
  addEventListener("pagehide", () => Resume.save());
  document.addEventListener("visibilitychange", () => { if (document.hidden) Resume.save(); });
  if (BackNav.on) {
    /* 사람이 누른 것만(게임이 만든 Esc 등은 사용자 활성화가 아니다). 마우스는 누를 때, 손가락 · 펜은 뗄 때 — 터치의 pointerdown은 사용자 활성화가 아니라서
       (HTML 규격: 터치는 pointerup · touchend가 활성화) 그때 쌓은 칸은 사파리 · 크롬이 뒤로가기 때 건너뛸 수 있다(2026-12-01 모바일 점검) */
    addEventListener("pointerdown", e => { if (e.isTrusted && e.pointerType === "mouse") BackNav.arm(); }, true);
    addEventListener("pointerup", e => { if (e.isTrusted && e.pointerType !== "mouse") BackNav.arm(); }, true);
    addEventListener("keydown", e => { if (e.isTrusted && !e.repeat) BackNav.arm(); }, true);
    addEventListener("popstate", () => BackNav.pop());
  }
}
