/* ETHERION — 대전 중 이모티콘 (2026-11-28, 사용자)
   - 전장 툴바의 이모티콘 단추(js/game.js data-act="emote") → 12칸 고르는 판 → 고르면 내 깃발에 그림 + 한마디가 잠깐 뜬다.
   - 온라인 대전이면 상대에게도 보낸다: Online.send({ t: "emote", i }) → 상대 쪽 Online.recv → Emote.recv. 판의 수가 아니라서 판 요약(sum) · 줄(q)과 무관하다.
     이모티콘을 모르는 옛 버전(앱 · 실행 파일)은 처음 보는 메시지를 판의 수로 읽어 "판이 어긋났습니다"를 띄우므로, hello · start에 em: 1을 실어 서로 아는 때에만 보낸다(Online.foeEmote).
   - 그림 img/ui/emote/emote_01.webp … 12 (256², 투명 — tools/art/emote_slice.py, 프롬프트 tools/art/prompts/title_icon.md 3번). 차례는 EMOTES와 같다.
   - 판과 그림은 #game(전장 화면)에 붙인다 — #board 안은 render()가 갈아 끼운다(PATCH). 화면을 나가면 함께 사라진다. */
"use strict";

const EMOTES = ["안녕!", "잘 부탁해", "좋은 수!", "ㅋㅋㅋ", "헉!", "생각 중…", "엉엉", "화났어", "미안", "고마워", "수고했어", "졸려…"];

const Emote = {
  COOL: 2500,     // 다시 보낼 수 있을 때까지(ms)
  SHOW: 2800,     // 떠 있는 시간(ms) — css/emote.css .em-pop 의 움직임 길이와 같다
  sentAt: -1e9, gotAt: -1e9,
  src: i => `img/ui/emote/emote_${String(i + 1).padStart(2, "0")}.webp`,

  /* 고르는 판: 단추 위(자리가 없으면 아래)에 연다. 다시 누르거나 바깥을 누르면 닫힌다 */
  toggle(btn) {
    if (this.pick) { this.close(); return; }
    const host = document.getElementById("game"); if (!host) return;
    const el = document.createElement("div");
    el.className = "em-pick"; el.setAttribute("role", "menu"); el.setAttribute("aria-label", "이모티콘");
    el.innerHTML = EMOTES.map((t, i) => `<button type="button" class="em-btn" role="menuitem" data-em="${i}" aria-label="${t}" data-tip="${t}"><img src="${this.src(i)}" alt="" draggable="false"></button>`).join("");
    host.appendChild(el);
    const r = btn.getBoundingClientRect(), w = el.offsetWidth, h = el.offsetHeight, gap = 10;
    el.style.left = Math.max(8, Math.min(innerWidth - w - 8, r.left + r.width / 2 - w / 2)) + "px";
    el.style.top = (r.top - h - gap >= 8 ? r.top - h - gap : Math.min(innerHeight - h - 8, r.bottom + gap)) + "px";
    el.addEventListener("click", e => { const b = e.target.closest("[data-em]"); if (b) this.send(+b.dataset.em); });
    this.pick = el;
    const left = this.COOL - (performance.now() - this.sentAt);
    if (left > 0) { el.classList.add("cool"); setTimeout(() => el.classList.remove("cool"), left); }
    this.away = e => { if (!e.target.closest(".em-pick, [data-act='emote']")) this.close(); };
    document.addEventListener("pointerdown", this.away, true);
  },
  close() {
    if (!this.pick) return;
    this.pick.remove(); this.pick = null;
    document.removeEventListener("pointerdown", this.away, true);
  },

  send(i) {
    if (typeof G === "undefined" || !G || !EMOTES[i] || performance.now() - this.sentAt < this.COOL) return;
    this.sentAt = performance.now();
    this.close();
    this.show(G.viewer, i);
    if (G.online && Online.foeEmote) Online.send({ t: "emote", i });
  },
  /* 상대 기기에서 온 것: 번호만 믿고(0~11 정수), 너무 잦으면 버린다 */
  recv(m) {
    if (typeof G === "undefined" || !G || !G.online || !Number.isInteger(m.i) || !EMOTES[m.i]) return;
    if (performance.now() - this.gotAt < 1000) return;
    this.gotAt = performance.now();
    this.show(1 - G.me, m.i);
  },

  /* 그 플레이어의 깃발(#np0 · #np1)에 띄운다. 같은 사람의 앞 것은 바로 바꾼다 */
  show(pi, i) {
    const host = document.getElementById("game"), np = document.getElementById("np" + pi);
    if (!host || !np) return;
    host.querySelectorAll(`.em-pop[data-p="${pi}"]`).forEach(e => e.remove());
    const top = pi !== G.viewer, r = np.getBoundingClientRect();
    const el = document.createElement("div");
    el.className = "em-pop " + (top ? "em-top" : "em-bot"); el.dataset.p = pi;
    el.innerHTML = `<img src="${this.src(i)}" alt="" draggable="false"><b>${EMOTES[i]}</b>`;
    host.appendChild(el);
    const w = el.offsetWidth, h = el.offsetHeight;
    /* 깃발 가운데, 가운데 띠 쪽으로 반쯤 걸친다 — 에테르 제단 · 전장 카드를 가리지 않고, 두 사람 것이 함께 떠도 겹치지 않는다 */
    el.style.left = Math.max(8, Math.min(innerWidth - w - 8, r.left + r.width / 2 - w / 2)) + "px";
    const mb = host.querySelector(".midbar"), mr = mb && mb.getBoundingClientRect(), mid = mr ? mr.top + mr.height / 2 : innerHeight / 2;   // 가운데 띠의 한가운데를 넘지 않는다(폰은 두 깃발이 가깝다)
    el.style.top = Math.max(8, Math.min(innerHeight - h - 8, top ? Math.min(r.bottom - h * .45, mid - h) : Math.max(r.top - h * .55, mid))) + "px";
    if (typeof sfx === "function") sfx("pick");
    setTimeout(() => el.remove(), this.SHOW);
  }
};
