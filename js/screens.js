/* ETHERION — 화면: 타이틀, 입장, 대기실(덱·채팅), 덱 조정실, 관리자 보관소 */
"use strict";

const App = { screen: null, lobbyGroup: null };

/* ---------- 배경 (에테르 입자) ---------- */
const Bg = {
  cv: null, ctx: null, motes: [], stars: [], mode: "title", raf: 0, w: 0, h: 0, mx: 0, my: 0, reduced: false,
  init() {
    this.cv = $("#bg-canvas"); this.ctx = this.cv.getContext("2d");
    this.reduced = window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches;
    this.lite = document.documentElement.classList.contains("fx-low");   // v3.45 폰 · 앱(2026-11-22 연출 저사양): 별 · 빛방울 캔버스를 돌리지 않는다. 설정에서 바꾸면 setLite
    const rs = () => {
      const dpr = Math.min(2, window.devicePixelRatio || 1);
      this.w = innerWidth; this.h = innerHeight;
      this.cv.width = this.w * dpr; this.cv.height = this.h * dpr; this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      this.stars = Array.from({ length: Math.round(this.w * this.h / (this.lite ? 10400 : 5200)) }, () => ({ x: Math.random() * this.w, y: Math.random() * this.h * 0.8, r: Math.random() * 1.2 + 0.2, p: Math.random() * 6.28, s: Math.random() * 0.02 + 0.005 }));
      this.stillDrawn = false;   // 멈춘 하늘도 창 크기가 바뀌면 한 번 다시 그린다
    };
    rs(); addEventListener("resize", rs);
    addEventListener("pointermove", e => { this.mx = e.clientX / this.w - 0.5; this.my = e.clientY / this.h - 0.5; });
    for (let i = 0; i < (this.lite ? 45 : 90); i++) this.motes.push(this.mote(true));
    /* 2026-11-22 가볍게: 하늘을 그리지 않는 화면(전장 "off" · 그림 한 장을 깐 메뉴)에서는 프레임 루프를 아예 세운다 — 예전에는 아무것도 안 그려도 1초 60번 깨어났다.
       Bg.set이 다시 그릴 화면(타이틀 · 입장 관문)으로 바꾸면 wake가 루프를 다시 돌린다 */
    const loop = now => { if (this.mode === "off" || this.art || this.lite) { this.raf = 0; return; } this.raf = requestAnimationFrame(loop); this.draw(now || performance.now()); };
    this.wake = () => { if (!this.lite && !this.raf) loop(); };
    if (this.lite) this.cv.style.display = "none";   // v3.46 폰 · 앱: 별 · 빛방울 캔버스를 아예 돌리지 않는다(메뉴는 그림 한 장, 타이틀은 타이틀 그림)
    else loop();
    /* v3.45 배경의 세 존재(3D, js/titans.js)는 PC · 폰 모두 그리지 않는다 — 나중에 그림으로 바꾼다(프롬프트 tools/art/prompts/scenes.md). index.html에서도 뺐다.
       대신 메뉴 화면에는 그림 한 장(#menu-art, MENU_ART)을 멈춘 채 깐다 */
    const art = document.createElement("div"); art.id = "menu-art"; art.setAttribute("aria-hidden", "true");
    const mob = document.documentElement.classList.contains("mobile");
    const A = MENU_ART ? (mob && MENU_ART.m || MENU_ART.src) : TITLE_ART && TITLE_ART.src;
    const T = MENU_ART && (mob && MENU_ART.titansM || MENU_ART.titans);   // v3.48.1 세 존재 층(투명) — 배경 위에 겹친다
    const u = x => `url("${new URL(x, location.href).href}")`;
    /* 2026-12-01 메뉴 그림(1.4MB)은 타이틀 그림을 다 받은 뒤에 건다(index.html afterTitle) — 숨은 층이라도 걸면 바로 받아 타이틀 그림과 망을 나눠 썼다 */
    if (A) (typeof afterTitle === "function" ? afterTitle : f => f())(() => { art.style.backgroundImage = T ? `${u(T)}, ${u(A)}` : u(A); });
    if (MENU_ART) art.classList.add("own");
    this.cv.parentNode.insertBefore(art, this.cv);
  },
  setLite(on) { this.lite = on; this.cv.style.display = on ? "none" : ""; if (!on && this.wake) this.wake(); },   // 2026-11-22 설정 '연출'을 바꿀 때 (js/impact.js applyFx)
  mote(any) {
    const hues = ["255,214,140", "140,220,255", "200,170,255", "255,180,120"];
    return { x: Math.random() * this.w, y: any ? Math.random() * this.h : this.h + 10, r: Math.random() * 2.2 + 0.4, v: Math.random() * 0.45 + 0.12, sway: Math.random() * 6.28, c: pick(hues), a: Math.random() * 0.6 + 0.25 };
  },
  /* 빛방울 그림은 색마다 한 번만 만든다 (프레임마다 그라데이션을 새로 만들면 느리다) */
  moteSprite(c) {
    this.sprites = this.sprites || {};
    if (this.sprites[c]) return this.sprites[c];
    const cv = document.createElement("canvas"); cv.width = cv.height = 64;
    const x = cv.getContext("2d"), g = x.createRadialGradient(32, 32, 0, 32, 32, 32);
    g.addColorStop(0, `rgba(${c},1)`); g.addColorStop(1, `rgba(${c},0)`);
    x.fillStyle = g; x.fillRect(0, 0, 64, 64);
    return this.sprites[c] = cv;
  },
  /* v3.45 메뉴 화면("calm")과 입장 관문(타이틀 밖의 "title")은 그림 한 장(#menu-art)을 깔고 별 하늘은 그리지 않는다. 타이틀(그림이 따로 있음)과 전장("off")은 그림 없음 */
  set(mode) {
    this.still = false; this.mode = mode;
    this.art = mode === "calm" || (mode === "title" && App.screen !== "title");
    document.documentElement.classList.toggle("menu-art", this.art);
    this.cv.style.opacity = mode === "off" || this.art ? 0 : 1;
    if (this.wake) this.wake();
  },
  /* v3.9 멈춘 하늘(상점): 별과 입자를 지금 자리에서 한 번만 그리고 더는 그리지 않는다. 다음 Bg.set에서 풀린다 */
  freeze() { this.still = true; this.stillDrawn = false; },
  draw(now) {
    const { ctx, w, h } = this;
    if (this.mode === "off" || this.art) return;
    const wp = this.warp || 0, pl = this.pull || 0, cx = this.cx || w / 2, cy = this.cy || h * 0.46, calm = wp <= 0.01 && pl <= 0.01;
    /* v3.45 타이틀 그림이 하늘을 다 덮고 있는 동안(입장 연출 전)은 그리지 않는다 — 보이지 않는 별을 1초 60번 그리던 것 */
    if (this.mode === "title" && calm && document.querySelector(".screen-title.has-art:not(.awaken)")) { this.lastT = 0; return; }
    /* v3.45 폰은 1초 30장. 입장 연출(warp · pull)은 장마다 움직이므로 그동안은 그대로 */
    if (this.lite && calm && this.lastT && now - this.lastT < 30) return;
    const dt = calm && this.lastT ? Math.min(3, (now - this.lastT) / 16.67) : 1;
    this.lastT = now;
    if (this.still) { if (this.stillDrawn) return; this.stillDrawn = true; }
    ctx.clearRect(0, 0, w, h);
    const t = performance.now() / 1000;
    for (const s of this.stars) {
      const a = 0.35 + 0.45 * Math.sin(t * 2 * s.s * 30 + s.p);
      if (wp > 0.01) {
        /* 입장 연출: 별이 가운데에서 바깥으로 흐른다(문 안으로 날아드는 느낌) */
        const dx = s.x - cx, dy = s.y - cy, k = 0.012 + wp * 0.07;
        s.x += dx * k; s.y += dy * k;
        if (s.x < -40 || s.x > w + 40 || s.y < -40 || s.y > h + 40) { const an = Math.random() * 6.283, r0 = Math.random() * 60 + 8; s.x = cx + Math.cos(an) * r0; s.y = cy + Math.sin(an) * r0; continue; }
        ctx.strokeStyle = `rgba(235,228,255,${Math.min(1, a + wp * 0.5)})`; ctx.lineWidth = s.r * (1 + wp);
        ctx.beginPath(); ctx.moveTo(s.x - dx * wp * 0.22, s.y - dy * wp * 0.22); ctx.lineTo(s.x, s.y); ctx.stroke();
        continue;
      }
      ctx.fillStyle = `rgba(230,225,255,${a * 0.8})`;
      ctx.beginPath(); ctx.arc(s.x + this.mx * -8, s.y + this.my * -6, s.r, 0, 6.283); ctx.fill();
    }
    ctx.globalCompositeOperation = "lighter";
    for (const m of this.motes) {
      if (!this.reduced && !this.still) { m.y -= m.v * dt; m.sway += 0.01 * dt; m.x += Math.sin(m.sway) * 0.3 * dt; }
      if (pl > 0.01) {
        /* 입장 연출: 에테르 입자가 소용돌이치며 문으로 빨려 든다 */
        const dx = cx - m.x, dy = cy - m.y, dist = Math.hypot(dx, dy) || 1, f = pl * (2 + 900 / (dist + 60));
        m.x += (dx / dist * 0.8 + -dy / dist * 0.9) * f; m.y += (dy / dist * 0.8 + dx / dist * 0.9) * f;
        if (dist < 14) Object.assign(m, this.mote(true), { y: Math.random() < 0.5 ? -10 : h + 10 });
      }
      if (m.y < -10 && pl <= 0.01) Object.assign(m, this.mote(false));
      const px = m.x + this.mx * 18 * m.r, py = m.y + this.my * 12 * m.r;
ctx.globalAlpha = m.a; const R = m.r * 6; ctx.drawImage(this.moteSprite(m.c), px - R, py - R, R * 2, R * 2); ctx.globalAlpha = 1;
    }
    ctx.globalCompositeOperation = "source-over";
  }
};

/* ---------- 타이틀 ---------- */
const SEATS = [
  { ang: 0,   el: "earth",     name: "GORBAS" },
  { ang: 45,  el: "wind",      name: "SYREL" },
  { ang: 90,  el: null,        name: "?" },
  { ang: 135, el: "fire",      name: "IGNAL" },
  { ang: 180, el: "water",     name: "MARENSIA" },
  { ang: 225, el: "forest",    name: "VERDAN" },
  { ang: 270, el: "metal",     name: "FEROS" },
  { ang: 315, el: "lightning", name: "ASTRAK" }
];
/* v2.7 에테리온 문장 — 근원신 아르케가 나눈 에테르의 세 갈래(docs/WORLD.md 1장)를 한 문장에.
   바깥 테 = 거인 일곱(몸, 세계의 틀, 구리빛 돌) · 고리 = 용 일곱(힘, 원소색 보석, 동쪽 여덟 번째 자리는 비어 ?) · 가운데 = 신 다섯(뜻, 보라 별과 금빛 끝점) · 한가운데 = 아르케.
   거인은 7등분, 용은 8방위라 두 겹의 자리가 서로 맞지 않는다(셋은 동격, 서로 다른 짜임). 타이틀(ringSVG)과 코인 앞면(COIN_CREST)이 같은 짜임을 쓴다. */
const SIGIL = {
  GIANTS: ["ORDUUN", "THALAKUS", "AURAGON", "DORMAK", "SORGRIM", "KERAUN", "ASHAR"],
  GODS: ["SOLANTE", "MORKAS", "SYLVARE", "VELUMIR", "KRONEA"],
  f: n => +n.toFixed(2),
  pt(deg, r) { const a = (deg - 90) * Math.PI / 180; return [this.f(Math.cos(a) * r), this.f(Math.sin(a) * r)]; },
  arc(a0, a1, R) { const [x0, y0] = this.pt(a0, R), [x1, y1] = this.pt(a1, R); return `M${x0},${y0}A${R},${R} 0 ${a1 - a0 > 180 ? 1 : 0} 1 ${x1},${y1}`; },
  // 거인의 돌: r0~r1 사이, 각도 폭 w0(안)·w1(밖)인 쐐기
  stone(a, r0, r1, w0, w1) { const p = [this.pt(a - w0, r0), this.pt(a - w1, r1), this.pt(a + w1, r1), this.pt(a + w0, r0)]; return "M" + p.map(q => q.join(",")).join("L") + "Z"; },
  // 신의 별: 꼭짓점 다섯(위가 0°), 안쪽 오각형 꼭짓점
  star(r, ri) { const out = [0, 1, 2, 3, 4].map(k => this.pt(k * 72, r)), inn = [0, 1, 2, 3, 4].map(k => this.pt(36 + k * 72, ri)); return { out, inn }; }
};

/* 타이틀 고리 (viewBox -270..270). .seat · .seat.empty(첫 circle) · .runes · .ring-rot는 입장 연출(css)과 지도 비밀(kailan.js armTitle)이 쓴다 */
function ringSVG() {
  const S = SIGIL, R = 176, f = S.f;
  const GOLD = "#d9b46a", HI = "#f6e2a8", BRASS = "#d4893a", BRASS_DEEP = "#3a2412", ARC = "#a57ae6";   // 금 · 금빛 끝 · 거인(아다만트 --brass, 짙은 바탕) · 신(비술 --arcane)
  // 용 일곱 (힘)
  const seats = SEATS.map((s, k) => {
    const [x, y] = S.pt(s.ang, R), [lx, ly] = S.pt(s.ang, R + 23);
    if (!s.el) return `<g class="seat empty" style="--k:${k}"><circle cx="${x}" cy="${y}" r="12" fill="#07080d" fill-opacity=".6" stroke="#6d6a80" stroke-dasharray="2 3"/><text x="${x}" y="${f(y + 5)}" text-anchor="middle">?</text></g>`;
    const col = ELEMENTS[s.el].color;
    return `<g class="seat" style="--c:${col};--k:${k}"><circle cx="${x}" cy="${y}" r="24" fill="url(#seatGlow)" style="color:${col}" opacity=".9"/><circle cx="${x}" cy="${y}" r="12" fill="#07080d" fill-opacity=".7" stroke="${GOLD}" stroke-opacity=".75" stroke-width="1.4"/><circle cx="${x}" cy="${y}" r="7.5" fill="${col}"/><circle cx="${x}" cy="${y}" r="7.5" fill="url(#gemShade)"/><circle cx="${f(x - 2.4)}" cy="${f(y - 2.6)}" r="1.8" fill="#fff" fill-opacity=".85"/><text x="${lx}" y="${f(ly + 4)}" text-anchor="middle">${s.name}</text></g>`;
  }).join("");
  const studs = [0, 3, 4, 5, 6, 7].map(k => { const a = 22.5 + k * 45, [x, y] = S.pt(a, R); return `<path d="M${x},${f(y - 4.5)}L${f(x + 3)},${y}L${x},${f(y + 4.5)}L${f(x - 3)},${y}Z" transform="rotate(${a} ${x} ${y})"/>`; }).join("");
  // 거인 일곱 (몸): 바깥 테의 돌
  const giants = S.GIANTS.map((n, k) => {
    const a = k * 360 / 7, [mx, my] = S.pt(a, 223), [ix, iy] = S.pt(a, 216), [ox, oy] = S.pt(a, 230);
    return `<path d="${S.stone(a, 211, 235, 5.4, 4.6)}" fill="${BRASS_DEEP}" stroke="${BRASS}" stroke-opacity=".85" stroke-width="1.3" stroke-linejoin="round"/><path d="${S.stone(a, 214, 232, 4.2, 3.6)}" fill="none" stroke="${BRASS}" stroke-opacity=".28"/><path d="M${S.pt(a - 2.6, 223).join(",")}L${S.pt(a + 2.6, 223).join(",")}" stroke="${BRASS}" stroke-opacity=".7" stroke-width="1.2"/><circle cx="${ix}" cy="${iy}" r="1.3" fill="${BRASS}" fill-opacity=".8"/><circle cx="${ox}" cy="${oy}" r="1.3" fill="${BRASS}" fill-opacity=".8"/>`;
  }).join("");
  // 신 다섯 (뜻): 별 + 금빛 끝점
  const st = S.star(112, 43);
  const starPath = "M" + [0, 2, 4, 1, 3].map(k => st.out[k].join(",")).join("L") + "Z";
  const pent = "M" + st.inn.map(q => q.join(",")).join("L") + "Z";
  const tips = st.out.map(([x, y], k) => `<circle cx="${x}" cy="${y}" r="9" fill="url(#godGlow)"/><circle cx="${x}" cy="${y}" r="3.4" fill="${HI}"/>`).join("");
  const runes = "ARCHE ✦ IVEL ✦ HARGAN ✦ SEREN ✦ " + S.GIANTS.join(" ✦ ") + " ✦ " + S.GODS.join(" ✦ ") + " ✦ ";
  return `<svg viewBox="-270 -270 540 540" class="ring-svg sigil" aria-hidden="true">
    <defs>
      <radialGradient id="seatGlow"><stop offset="0" stop-color="currentColor" stop-opacity=".7"/><stop offset="1" stop-color="currentColor" stop-opacity="0"/></radialGradient>
      <radialGradient id="gemShade" cx=".35" cy=".3" r=".75"><stop offset="0" stop-color="#fff" stop-opacity=".35"/><stop offset=".55" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".45"/></radialGradient>
      <radialGradient id="godGlow"><stop offset="0" stop-color="${HI}" stop-opacity=".6"/><stop offset="1" stop-color="${HI}" stop-opacity="0"/></radialGradient>
      <radialGradient id="coreGlow"><stop offset="0" stop-color="#ffe7b0" stop-opacity=".35"/><stop offset=".5" stop-color="#9b7bff" stop-opacity=".08"/><stop offset="1" stop-color="#000" stop-opacity="0"/></radialGradient>
      <path id="runePath" d="M0,-252 a252,252 0 1,1 -.1,0"/>
    </defs>
    <circle r="262" fill="url(#coreGlow)"/>
    <g class="ring-rot">
      <circle r="263" fill="none" stroke="${GOLD}" stroke-opacity=".2"/>
      <text class="runes"><textPath href="#runePath">${runes}</textPath></text>
      <circle r="243" fill="none" stroke="${GOLD}" stroke-opacity=".3" stroke-dasharray="1 7"/>
    </g>
    <g class="sg-giants">
      <circle r="218" fill="none" stroke="${BRASS}" stroke-opacity=".35"/><circle r="228" fill="none" stroke="${BRASS}" stroke-opacity=".22"/>
      ${giants}
    </g>
    <g class="sg-dragons">
      <path d="${S.arc(142, 398, R)}" fill="none" stroke="${GOLD}" stroke-opacity=".6" stroke-width="2"/>
      <path d="${S.arc(52, 128, R)}" fill="none" stroke="#6d6a80" stroke-opacity=".8" stroke-width="2" stroke-dasharray=".1 8" stroke-linecap="round"/>
      <circle r="${R - 9}" fill="none" stroke="${GOLD}" stroke-opacity=".14"/>
      <g fill="${GOLD}" fill-opacity=".7">${studs}</g>
    </g>
    <g class="sg-gods ring-rot2">
      <circle r="124" fill="none" stroke="${ARC}" stroke-opacity=".3"/>
      <path d="${starPath}" fill="none" stroke="${ARC}" stroke-opacity=".55" stroke-width="1.6" stroke-linejoin="round"/>
      <path d="${pent}" fill="none" stroke="${HI}" stroke-opacity=".25"/>
      ${tips}
    </g>
    <circle r="18" fill="none" stroke="${HI}" stroke-opacity=".22"/>
    <!-- 아르케: 빈 원 — "아무것도 그려지지 않은 원" (docs/WORLD.md 3장). 속은 비워 둔다 -->
    <circle r="9" fill="#07080d" fill-opacity=".55" stroke="#f3dfa6" stroke-opacity=".9" stroke-width="1.8"/>
    ${seats}
  </svg>`;
}
/* 타이틀 그림 (가이드 0.2 · 2.17): 배경 · 세 존재 · 로고가 모두 들어 있는 그림 한 장. null이면 예전 타이틀(코드로 그린 고리와 로고).
   w · h는 그림의 비율, focus는 그림 속 로고 가운데(0~1) — 입장 연출의 문이 여기서 열린다. 더 큰 그림으로 바꿀 때 비율이 같으면 src만 고친다 */
/* v3.41 폰 · 앱(html.mobile)은 1920×1080 판(title_art_m.jpg) — 4K를 폰 메모리에 풀면 약 33MB, 1920이면 8MB. PC는 4K 그대로(2026-12-01부터 4K · 레티나 PC만, 아래 TITLE_BIG) */
/* v3.45 메뉴 화면(대기실 · 상점 · 교역소 · 덱 조정실 · 원정 · 순례 · 관리자 · 입장 관문) 배경 그림. null이면 타이틀 그림을 그대로 쓴다(지금).
   메뉴 전용 그림을 받으면 여기만 고친다 — 예: { src: "img/ui/menu/menu_bg.jpg", m: "img/ui/menu/menu_bg_m.jpg" }(m = 폰 · 앱용 1920×1080). 프롬프트 tools/art/prompts/scenes.md */
/* v3.55.7 메뉴 배경은 세 존재 그림(scenes.md 2번) 한 장 — 검은 하늘 · 가운데 아래가 비어 메뉴 글자가 읽힌다. 원본 PNG는 tools/art/out/raw/ui/menu/titans_net.png.
   titans · titansM(투명 층)을 다시 주면 그림 위에 겹친다(v3.48.1 방식, 지금은 없음) */
const MENU_ART = { src: "img/ui/menu/menu_bg.jpg?v=2", m: "img/ui/menu/menu_bg_m.jpg?v=2" };
/* 2026-11-28 새 타이틀 그림(절대자 셋 · 맨 위 빈 원의 실루엣 · 로고 한가운데) — PC 3840×2160, 폰 · 앱은 같은 그림의 1920×1080 판(title_art_m.jpg).
   받은 원본은 Gemini 2752×1536(워터마크를 지운 것 tools/art/out/raw/ui/title/title_art_1128.png) — 양옆 11px씩 잘라 16:9로 맞추고 PC 판은 1.4배 키웠다. 예전 폰 전용 그림 title_art_v2.jpg(로고가 아래)는 쓰지 않는다.
   tall = 세로 화면에서 그림을 가로폭의 k배로 키우고 로고를 화면 높이 ly 자리에 둔다(css/title-art.css 와 같은 값을 --tk · --tly 로 넘긴다) */
/* 2026-12-01 큰 판은 index.html이 정한 TITLE_BIG(화면 실제 픽셀이 2000을 넘는 PC)만 — 1920×1080 이하 PC는 폰과 같은 1920px 판(2MB → 0.6MB, 첫 화면이 빨리 뜬다) */
const TITLE_ART = !(typeof TITLE_BIG !== "undefined" ? TITLE_BIG : !document.documentElement.classList.contains("mobile")) ? { src: "img/title/title_art_m.jpg?v=1128b", w: 1920, h: 1080, focus: [.5, .52], tall: { k: 2.05, ly: .45 } } : { src: "img/title/title_art.jpg?v=1128b", w: 3840, h: 2160, focus: [.5, .52], tall: { k: 2.05, ly: .45 } };
/* 2026-12-01 그림 입장(js/portal.js artEnter): 타이틀 그림이 화면에 놓인 자리(css/title-art.css와 같은 셈)와 맨 위 "빈 원"(아르케) 자리, 내려앉을 지도.
   빈 원 = 3840×2160 그림의 (1925, 159) · 안쪽 반지름 135px. 린데어 환석 = 지도 좌표 (712, 700) / 1200×900 (js/kailan.js p_linde) */
const ENTRY_MAP = document.documentElement.classList.contains("mobile") ? { src: "img/ui/map/kailan_base_m.jpg", size: [1600, 1200] } : { src: "img/ui/map/kailan_base.jpg", size: [2000, 1500] };
function entryArt() {
  const A = TITLE_ART; if (!A) return null;
  const W = innerWidth, H = innerHeight, ar = A.w / A.h;
  let rect;
  if (W < H) { const w = A.tall.k * W, h = w / ar; rect = { x: W / 2 - w * A.focus[0], y: A.tall.ly * H - h * A.focus[1], w, h }; }
  else { const k = Math.max(W / A.w, H / A.h); rect = { x: (W - A.w * k) / 2, y: (H - A.h * k) / 2, w: A.w * k, h: A.h * k }; }
  return { title: new URL(A.src, location.href).href, rect, door: [1925 / 3840, 159 / 2160, 135 / 3840], map: new URL(ENTRY_MAP.src, location.href).href, mapSize: ENTRY_MAP.size, land: [712 / 1200, 700 / 900] };
}
function showTitle() {
  App.screen = "title"; Bg.set("title");
  if (TITLE_ART && typeof Titans !== "undefined") Titans.mode(0);   /* 그림이 덮으므로 3D 세 존재는 쉬게 한다 */
  const word = "ETHERION", A = TITLE_ART;
  $("#app").innerHTML = `<section class="screen screen-title${A ? " has-art" : ""}" id="title">
    ${A ? `<div class="t-art" aria-hidden="true" style="--art:url('${new URL(A.src, location.href).href}');--fx:${A.focus[0] * 100}%;--fy:${A.focus[1] * 100}%;--tar:${(A.w / A.h).toFixed(4)};--tfx:${A.focus[0]};--tfy:${A.focus[1]};--tk:${A.tall.k};--tly:${A.tall.ly}"></div>` : ""}
    <div class="t-ring">${ringSVG()}</div>
    <svg class="t-mountains" viewBox="0 0 1440 320" preserveAspectRatio="none" aria-hidden="true">
      <path d="M0 320V210l70-30 60 22 90-70 70 40 60-26 80-86 70 62 50-18 60 46 90-120 40 34 50-20 60 60 70-48 80 70 60-30 90 56 70-22 70 40 60-30 60 28 70-40v192z" fill="#0c0e18"/>
      <path d="M0 320V250l110-24 90 30 120-50 100 36 130-60 90 34 120-48 110 44 120-36 110 40 120-30 120 30 100-12v136z" fill="#07080e"/>
    </svg>
    <div class="t-center">
      <p class="t-eyebrow">Chronicles of the Seven-Dragon Ring</p>
      <h1 class="t-title" aria-label="${word}">${typeof LOGO !== "undefined" ? LOGO.html(word) : [...word].map((ch, i) => { const c = (word.length - 1) / 2; return `<span style="--i:${i};--d:${(c - Math.abs(i - c)).toFixed(1)};--dx:${((c - i) * 14).toFixed(0)}px">${ch}</span>`; }).join("")}</h1>
      <p class="t-sub"><span>The Land Where Ether Flows</span><span class="ko">에테르가 흐르는 땅, 카일란</span></p>
      <button class="t-start" id="t-start" type="button">Press to Begin</button>
      ${typeof BGM !== "undefined" ? `<div class="t-snd" id="t-snd">${BGM.tbHTML()}</div>` : ""}
    </div>
    ${OPEN_PLAY ? `<p class="t-foot">시험 모드: 로그인 없이 모든 카드 사용</p>` : ""}
  </section>`;
  /* 누르면 이세계 입장 연출(js/portal.js): 고리가 깨어나고 가운데 문으로 들어간다 */
  const go = () => {
    if (App.screen !== "title") return;
    /* 2026-12-01 예전(v3.9.7)에는 브라우저가 소리를 막아 둔 채 처음 누르면 그 누름으로 음악만 켜고 타이틀에 머물렀다 —
       처음 연 창에서 Begin이 "아무 반응 없음"으로 보였다(사용자). 이제 첫 누름에 바로 들어간다(소리 잠금은 같은 누름에 풀린다) */
    App.screen = "leaving";
    if (typeof afterTitle === "function") afterTitle.now();   /* 그림을 다 받기 전에 눌렀으면 미뤄 둔 메뉴 · 지도 그림을 지금 받는다 */
    const ring = $("#title .t-ring").getBoundingClientRect();
    let at = { x: ring.left + ring.width / 2, y: ring.top + ring.height / 2 };
    if (TITLE_ART) {   /* 그림이 화면을 덮도록(cover) 늘어난 뒤의 로고 자리 */
      const W = innerWidth, H = innerHeight, A = TITLE_ART, tall = W < H;   /* 세로 화면은 css/title-art.css처럼 로고를 가로 가운데 · 높이 ly 자리에 */
      if (tall) at = { x: W / 2, y: A.tall.ly * H };
      else { const k = Math.max(W / A.w, H / A.h); at = { x: (W - A.w * k) / 2 + A.focus[0] * A.w * k, y: (H - A.h * k) / 2 + A.focus[1] * A.h * k }; }
    }
    $("#title").classList.add("awaken");
    const next = () => { Store.ensureOpen(); Store.user() ? showLobby() : showLogin(); };
    if (typeof Portal !== "undefined") Portal.enter(next, at, entryArt());
    else setTimeout(next, 900);
  };
  if (typeof LOGO !== "undefined" && LOGO.tilt) LOGO.tilt($("#title .t-title"));
  $("#t-start").addEventListener("click", go);
  /* v3.9.7 소리 단추 둘(시작 단추 바로 아래): 오른쪽 아래 떠 있는 단추 대신 */
  const snd = $("#t-snd");
  if (snd) snd.addEventListener("click", e => {
    const b = e.target.closest("[data-act^='snd-']"); if (!b) return;
    e.stopPropagation();
    if (b.dataset.act === "snd-music") BGM.toggleMusic(); else BGM.toggleSfx();
  });
  /* 입장은 Begin 단추(또는 Enter 키)로만 — 빈 곳을 누르면 들어가던 것은 뺐다(창을 처음 누를 때 바로 들어가 버림) */
  App.titleGo = go;
  /* 그림 입장에 쓸 지도를 미리 받아 둔다(누른 뒤 1.7초에 나온다) */
  if (TITLE_ART) (typeof afterTitle === "function" ? afterTitle : f => setTimeout(f, 1500))(() => { if (App.entryMapImg) return; const im = new Image(); im.decoding = "async"; im.src = ENTRY_MAP.src; App.entryMapImg = im; });   /* 2026-12-01 타이틀 그림을 다 받은 뒤에(예전: 1.5초 뒤 — 느린 망에서는 타이틀 그림과 겹쳤다) */
}
document.addEventListener("keydown", e => {
  if (App.screen === "title" && App.titleGo && e.key === "Enter" && !e.repeat) { e.preventDefault(); App.titleGo(); }
});

/* ---------- 입장 (로그인 / 등록) ---------- */
function factionEmblem(f) {
  return `<span class="emblem pic fac-${f}"><img src="img/ui/emblem/faction_${f}.png" alt="" decoding="async" draggable="false"></span>`;   // 2026-12-01 진영 문장 그림(예전: 코드 문양)
}
/* 단체 문장: 단체 색 원 안에 단체 그림 */
function groupEmblem(g, cls) {
  const G = GROUPS[g];
  /* 2026-12-01 깃발 문장 = 일러스트(img/ui/emblem, 사용자 — 예전: 단체 색 원 안의 코드 문양). 그림이 없는 깃발만 예전 문양 */
  const src = flagPicSrc(g);
  if (src) return `<span class="emblem pic gem-${g} fac-${G.faction}${cls ? " " + cls : ""}" style="--gc:${G.color}"><img src="${src}" alt="" decoding="async" draggable="false"></span>`;
  return `<span class="emblem gem-${g} fac-${G.faction}${cls ? " " + cls : ""}" style="--gc:${G.color}">${glyphSVG(G.glyph)}</span>`;
}
/* 단체 고르기 칸: 진영별로 세 단체씩 */
function groupGridHTML(opts) {
  opts = opts || {};
  return `<div class="grp-pick${opts.small ? " small" : ""}">${opts.random ? `<button type="button" class="grp-tile rnd on" data-g="random"><span class="emblem q">?</span><b>무작위</b><span class="en">Random</span></button>` : ""}
    ${Object.values(FACTIONS).map(F => `<div class="grp-col fac-${F.id}"><p class="grp-fac">${F.name}<small>${F.en}</small></p>
      ${F.groups.map(g => { const G = GROUPS[g]; return `<button type="button" class="grp-tile" data-g="${g}" style="--gc:${G.color}">${groupEmblem(g)}<b>${G.name}</b><span class="en">${G.en}</span><span class="role">${G.role} · ${ELEMENTS[G.el].name}</span>${opts.motto ? `<span class="motto">${G.motto}</span>` : ""}${opts.lore ? '<i class="gt-pick" aria-hidden="true">선택함</i>' : ""}</button>`; }).join("")}
    </div>`).join("")}</div>`;
}
/* 새 모험가: 진영(세로 열)마다 하나까지, 1~3개를 무료로 고른다. 같은 진영의 다른 깃발을 고르면 바뀌고, 고른 깃발은 풀 수 있다(v3.23)
   2026-11-28 (사용자) 깃발을 누르면 먼저 아래 이야기 판(loreEl)에 그 깃발의 세계관이 나오고, 판의 단추로 고른다 / 바꾼다 / 푼다 */
function bindFactionPicks(wrap, sumEl, loreEl) {
  const pick = {};
  let view = null;
  const lore = () => {
    if (!loreEl) return;
    if (!view) { loreEl.innerHTML = `<p class="gl-empty">깃발을 누르면 그 깃발의 이야기가 여기에 펼쳐집니다.</p>`; loreEl.style.removeProperty("--gc"); return; }
    const G = GROUPS[view], F = FACTIONS[G.faction], cur = pick[G.faction];
    const btn = cur === view ? ["선택 풀기", ""] : cur ? [`이 깃발로 바꾸기`, " primary"] : ["이 깃발 선택", " primary"];
    loreEl.style.setProperty("--gc", G.color);
    loreEl.innerHTML = `<div class="gl-head">${groupEmblem(view)}<div><b>${G.name}</b><span class="en">${G.en}</span><span class="gl-meta">${F.name} · ${G.role} · ${ELEMENTS[G.el].name}</span></div></div>
      <div class="gl-body"><p class="gl-motto">“${G.motto}”</p><p class="gl-blurb">${G.blurb}</p></div>
      <div class="gl-act"><button type="button" class="btn${btn[1]}" id="gl-pick">${btn[0]}</button>${cur && cur !== view ? `<small>지금 ${F.name}: ${GROUPS[cur].name}</small>` : ""}</div>`;
    loreEl.querySelector("#gl-pick").addEventListener("click", () => {
      if (pick[G.faction] === view) delete pick[G.faction]; else pick[G.faction] = view;
      if (typeof FEEL !== "undefined") FEEL.play("ui_deck", .6);
      show();
    });
  };
  const show = () => {
    $$(".grp-tile", wrap).forEach(x => { x.classList.toggle("on", pick[GROUPS[x.dataset.g].faction] === x.dataset.g); x.classList.toggle("viewing", x.dataset.g === view); });
    if (sumEl) { const n = Object.keys(pick).length; sumEl.innerHTML = Object.values(FACTIONS).map(F => `<span class="${pick[F.id] ? "ok" : ""}">${F.name}: <b>${pick[F.id] ? GROUPS[pick[F.id]].name : "고르지 않음"}</b></span>`).join(" · ") + ` <small>(${n}/3 · 무료)</small>`; }
    lore();
  };
  $$(".grp-tile", wrap).forEach(b => b.addEventListener("click", () => {
    if (loreEl) view = b.dataset.g;
    else { const f = GROUPS[b.dataset.g].faction; if (pick[f] === b.dataset.g) delete pick[f]; else pick[f] = b.dataset.g; }
    show();
  }));
  show();
  return () => Object.keys(FACTIONS).map(f => pick[f]).filter(Boolean);
}
function bindGroupGrid(wrap, def) {
  let v = def;
  $$(".grp-tile", wrap).forEach(b => b.addEventListener("click", () => { v = b.dataset.g; if (typeof FEEL !== "undefined") FEEL.play("ui_deck", .6); $$(".grp-tile", wrap).forEach(x => x.classList.toggle("on", x === b)); }));
  if (def) { const t = wrap.querySelector(`.grp-tile[data-g="${def}"]`); if (t) t.classList.add("on"); }
  return () => v;
}
function showLogin(tab, st) {
  const again = App.screen === "login";   // 2026-11-28 탭을 바꿔 다시 그릴 때는 판이 다시 날아들지 않는다(css .gate-again)
  App.screen = "login"; Bg.set("title");
  /* v3.27 서버 모드: 이름(또는 이메일) + 암호, 또는 메일로 받은 6자리 코드. 새 모험가는 이메일 확인 · 동의 (js/net.js authCode · authVerify, server/auth.js) */
  const srv = typeof Net !== "undefined" && Net.authOn() ? Net.info.auth : null;
  st = st || {};
  const codeTab = tab === "code" && !!srv; if (tab === "code") tab = "login";
  const invite = typeof DeckCode !== "undefined" && typeof Net !== "undefined" && Net.on ? DeckCode.pendingInvite() : "";   // v3.48 친구 초대 링크로 열림
  const invP = invite && typeof inviteParse === "function" ? inviteParse(invite) : null;
  tab = tab || (invP ? "new" : "login");
  let chosen = null;
  $("#app").innerHTML = `<section class="screen screen-login">
    <div class="gate${tab === "login" ? " gate-login" : ""}${srv && tab === "new" ? " gate-srv-new" : ""}${again ? " gate-again" : ""}">
      <div class="gate-land" aria-hidden="true"><b>LINDEAR</b><span>린데어</span></div>
      <p class="gate-eyebrow">The First Milestone</p>
      <h2 class="gate-title">모험가의 첫 돌</h2>
      <p class="gate-lead">길의 첫 돌에 이름을 새기고 모험을 떠나세요.</p>
      <div class="tabs" role="tablist">
        <button class="tab ${tab === "login" ? "on" : ""}" data-tab="login" role="tab">로그인</button>
        <button class="tab ${tab === "new" ? "on" : ""}" data-tab="new" role="tab">새 모험가</button>
      </div>
      <form id="f-login" class="gate-form" ${tab === "login" && !codeTab ? "" : "hidden"}>
        <label>${srv ? "이름 또는 이메일" : "이름"}<input id="li-id" autocomplete="username" maxlength="${srv ? 254 : 16}" required></label>
        <label>암호<input id="li-pw" type="password" autocomplete="current-password" required></label>
        <p class="err" id="li-err"></p>
        <button class="btn primary wide" type="submit">관문 통과</button>
        ${srv ? `<button type="button" class="gate-link" id="li-code">암호 없이 · 암호를 잊었다면 — 메일 코드로 로그인</button>` : ""}
      </form>
      ${srv ? `<form id="f-code" class="gate-form" ${codeTab ? "" : "hidden"}>
        <div class="gate-mail"><label>이메일<input id="lc-mail" type="email" autocomplete="email" maxlength="254" required></label><button type="button" class="btn" id="lc-send">코드 받기</button></div>
        <label>코드 6자리<input id="lc-code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" placeholder="메일로 온 숫자 6자리"></label>
        <p class="gate-hint" id="lc-hint">이메일을 넣고 '코드 받기'를 누르면 6자리 코드가 메일로 갑니다(10분 동안). 처음 오는 주소면 새 모험가 등록으로 이어집니다.</p>
        <p class="err" id="lc-err"></p>
        <button class="btn primary wide" type="submit">코드로 관문 통과</button>
        <button type="button" class="gate-link" id="lc-back">이름 · 암호로 로그인</button>
      </form>` : ""}
      <form id="f-new" class="gate-form" ${tab === "new" ? "" : "hidden"}>
        ${(() => { const inv = typeof Net !== "undefined" && Net.on && typeof inviteParse === "function";   /* v3.55.4 한 화면에: 초대 코드 칸은 이름 · 암호와 한 줄, 설명은 그 아래 한 줄 */
          const mail = !srv ? "" : st.ticket ? `<p class="gate-ok">✓ 이메일 확인됨 — ${esc(st.mask || "")} <small>(${st.minutes || 30}분 안에 등록해 주세요)</small></p>`
            : `<div class="gate-mail three"><label>이메일<input id="nw-mail" type="email" autocomplete="email" maxlength="254" ${srv.emailRequired ? "required" : ""} placeholder="${srv.emailRequired ? "코드를 받을 주소" : "선택 — 코드 로그인 · 암호 찾기용"}"></label><button type="button" class="btn" id="nw-send">코드 받기</button><label>코드<input id="nw-code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" placeholder="6자리"></label></div>`;
          return `${mail}<div class="two${inv ? " has-inv" : ""}"><label>이름<input id="nw-id" maxlength="16" required placeholder="2~16자"></label>
        <label>암호<input id="nw-pw" type="password" autocomplete="new-password" ${srv ? "" : "required"} placeholder="${srv ? `${srv.pwMin}자 이상${st.ticket || srv.emailRequired ? " (비우면 메일 코드로만)" : ""}` : "2자 이상"}"></label>${inv ? `<label class="nw-inv">초대 코드<input id="nw-inv" maxlength="200" value="${esc(invite)}" placeholder="INV:친구이름:깃발"></label>` : ""}</div>${inv ? `<p class="nw-inv-hint">친구 초대 코드는 선택 — 받은 링크나 코드를 넣고 등록하면 친구의 덱을 ${TRIAL.days}일 동안 써 볼 수 있습니다</p>` : ""}`; })()}
        <p class="pick-label">깃발을 최대 3개까지 무료로 고릅니다 — 진영마다 하나까지, 적어도 하나. 고른 깃발마다 기본 덱 ${RULES.deckSize}장과 그 단체의 다른 카드를 1장씩 받습니다. 고르지 않은 깃발은 쓸 수 없습니다. (깃발을 누르면 이야기를 보고 고를 수 있습니다)</p>
        ${groupGridHTML({ lore: true })}
        <div class="grp-lore" id="nw-lore" aria-live="polite"></div>
        <p class="pick-sum" id="nw-sum"></p>
        ${invP ? `<p class="nw-inv-note">「${esc(invP.from)}」님의 초대 — 등록하면 ${esc(invP.from)}님의 <b>${esc(GROUPS[invP.group].name)}</b> 덱을 ${TRIAL.days}일 동안 내 덱처럼 쓸 수 있습니다.</p>` : ""}
        ${srv ? `<div class="gate-agree"><label><input type="checkbox" id="ag-terms"><span><a href="${Net.page("terms.html")}" target="_blank" rel="noopener">이용약관</a> 동의</span></label><label><input type="checkbox" id="ag-priv"><span><a href="${Net.page("privacy.html")}" target="_blank" rel="noopener">개인정보 수집 · 이용</a> 동의</span></label><label><input type="checkbox" id="ag-age"><span>만 14세 이상입니다</span></label>
          <small>수집: 이메일 · 모험가 이름 / 목적: 계정 만들기 · 로그인 · 꼭 필요한 알림 / 보유: 탈퇴할 때까지(2년 동안 들어오지 않으면 삭제). 동의하지 않을 수 있으며, 그러면 필멸자로만 이용할 수 있습니다.</small></div>` : ""}
        <p class="err" id="nw-err"></p>
        <button class="btn primary wide" type="submit">모험가 등록</button>
      </form>
      <div class="gate-or" aria-hidden="true"><span>또는</span></div>
      <button class="btn wide gate-guest" id="gate-guest" type="button">로그인 없이 시작<small>등록 없이 필멸자로 · 9개 단체 덱과 모든 카드</small></button>
      ${Store.ok ? "" : '<p class="err">이 브라우저에서는 저장소를 쓸 수 없어 진행 상황이 저장되지 않습니다.</p>'}
    </div>
  </section>`;
  $$(".tab").forEach(b => b.addEventListener("click", () => showLogin(b.dataset.tab, b.dataset.tab === "new" ? st : null)));
  if (srv) {
    /* 코드 받기 단추: 보낸 뒤 60초 동안 쉰다 */
    const sendBtn = (btn, mailEl, errEl, hintEl) => btn && btn.addEventListener("click", () => {
      const r = Net.authCode(mailEl.value.trim());
      errEl.textContent = r.ok ? "" : r.msg || "코드를 보내지 못했습니다.";
      if (!r.ok) return;
      if (hintEl) hintEl.textContent = `코드를 보냈습니다. 메일함(스팸함도)을 확인해 ${r.minutes || 10}분 안에 넣어 주세요.`; else toast("코드를 보냈습니다. 메일함(스팸함도)을 확인해 주세요.");
      let left = 60; btn.disabled = true; const t0 = btn.textContent;
      const tick = () => { if (!btn.isConnected) return; if (left <= 0) { btn.disabled = false; btn.textContent = t0; return; } btn.textContent = `다시 받기 ${left--}초`; setTimeout(tick, 1000); };
      tick();
    });
    sendBtn($("#lc-send"), $("#lc-mail"), $("#lc-err"), $("#lc-hint"));
    sendBtn($("#nw-send"), $("#nw-mail"), $("#nw-err"), null);
    $("#li-code").addEventListener("click", () => showLogin("code"));
    $("#lc-back").addEventListener("click", () => showLogin("login"));
    $("#f-code").addEventListener("submit", e => {
      e.preventDefault();
      const r = Net.authVerify($("#lc-mail").value.trim(), $("#lc-code").value.trim());
      if (!r.ok) { $("#lc-err").textContent = r.msg || "들어가지 못했습니다."; return; }
      if (r.need === "signup") { toast("처음 오신 주소입니다. 이름과 깃발을 골라 등록해 주세요."); showLogin("new", { ticket: r.ticket, mask: r.email, minutes: r.minutes }); return; }
      if (typeof FEEL !== "undefined") FEEL.play("login_ok", .8);
      toast(`환영합니다, ${Store.user().id}.`); showLobby();
    });
  }
  const getChosen = bindFactionPicks($("#f-new"), $("#nw-sum"), $("#nw-lore"));
  $("#gate-guest").addEventListener("click", () => { Store.guest(); toast("필멸자로 들어왔습니다. 모든 덱을 쓸 수 있습니다."); showLobby(); });
  $("#f-login").addEventListener("submit", e => {
    e.preventDefault();
    const err = Store.login($("#li-id").value, $("#li-pw").value);
    if (err) { $("#li-err").textContent = err; return; }
    if (typeof FEEL !== "undefined") FEEL.play("login_ok", .8);
    toast(`환영합니다, ${Store.user().id}.`); showLobby();
  });
  $("#f-new").addEventListener("submit", e => {
    e.preventDefault();
    chosen = getChosen();
    const inv = $("#nw-inv") ? $("#nw-inv").value.trim() : "";
    let more;
    if (srv) {
      const say = m => { $("#nw-err").textContent = m; };
      if (!$("#ag-terms").checked || !$("#ag-priv").checked || !$("#ag-age").checked) return say("이용약관 · 개인정보 수집 · 이용에 동의하고 만 14세 이상임을 확인해 주세요.");
      if (!st.ticket && $("#nw-mail") && $("#nw-mail").value.trim()) {   // 이메일을 넣었으면 코드를 먼저 확인한다
        if (!$("#nw-code").value.trim()) return say("'코드 받기'를 누르고 메일로 온 6자리 코드를 넣어 주세요.");
        const r = Net.authVerify($("#nw-mail").value.trim(), $("#nw-code").value.trim());
        if (!r.ok) return say(r.msg || "이메일을 확인하지 못했습니다.");
        if (r.token) { toast(`이미 모험가가 있는 이메일입니다. ${Store.user().id}(으)로 들어왔습니다.`); showLobby(); return; }
        Object.assign(st, { ticket: r.ticket, mask: r.email, minutes: r.minutes });
        const row = $("#f-new .gate-mail"); if (row) row.outerHTML = `<p class="gate-ok">✓ 이메일 확인됨 — ${esc(r.email || "")}</p>`;
      }
      more = { ticket: st.ticket || undefined, agree: { terms: true, privacy: true, age14: true } };
    }
    const err = Store.register($("#nw-id").value, $("#nw-pw").value, chosen, inv, more);
    if (err) { $("#nw-err").textContent = err; return; }
    toast(`${chosen.map(g => GROUPS[g].name).join(" · ")}의 깃발로 등록되었습니다.`);
    const ir = typeof Net !== "undefined" ? Net.lastInvite : null;   // v3.48 친구 초대 결과
    if (inv && ir && ir.ok) { try { sessionStorage.removeItem("etherion.invite"); } catch (e) {} setTimeout(() => toast(`${ir.from}님의 ${GROUPS[ir.group].name} 덱을 ${ir.days}일 동안 써 볼 수 있습니다 — 대기실 위의 체험 덱`, "good"), 600); }
    else if (inv && ir && !ir.ok) setTimeout(() => toast(`초대 코드를 쓰지 못했습니다: ${ir.msg || "다시 확인해 주세요"}`, "warn"), 600);
    showLobby();
  });
}

/* ---------- 대기실 ---------- */
function sortDeckCards(ids) {
  const order = { unit: 0, atk: 1, def: 2, any: 3, hand: 4, item: 5 };   /* v3.10.8 계략(hand)이 빠져 순서가 섞이던 것 */
  return ids.sort((a, b) => { const x = CARDS[a], y = CARDS[b]; return order[x.type] - order[y.type] || x.lv - y.lv || GRADES[gradeOf(x)].rank - GRADES[gradeOf(y)].rank || a.localeCompare(b); });
}
function expandDeck(cards) { const out = []; for (const id in cards) for (let i = 0; i < cards[id]; i++) out.push(id); return sortDeckCards(out); }

/* 메뉴 아이콘 (24×24 선 그림, 색은 바깥에서) */
const MENU_ICON = {
  hall: '<path d="M4 21V10.5L12 4l8 6.5V21"/><path d="M9.5 21v-5a2.5 2.5 0 015 0v5"/><path d="M2.5 21h19"/>',
  journal: '<path d="M6 3.5h11a1.5 1.5 0 011.5 1.5v15.5H7.5A1.5 1.5 0 016 19z"/><path d="M6 17.5a1.5 1.5 0 011.5-1.5h11"/><path d="M10 7.5h5M10 10.5h5"/>',   /* v3.46 퀘스트 */
  trade: '<path d="M4 8.5h13.5l-3.4-3.4M20 15.5H6.5l3.4 3.4"/><path d="M12 10.3l1.7 1.7-1.7 1.7-1.7-1.7z"/>',   /* v3.21 교역소 = 맞바꾸는 두 화살표 + 가운데 마름모 */
  shop: '<path d="M12 4.5V20M7.5 20h9M4.5 7.5h15"/><path d="M4.5 7.5 2.4 13M4.5 7.5 6.6 13M19.5 7.5 17.4 13M19.5 7.5 21.6 13"/><path d="M2.2 13h4.6a2.3 2.3 0 01-4.6 0zM17.2 13h4.6a2.3 2.3 0 01-4.6 0z"/><circle cx="12" cy="3.8" r="1.2" fill="currentColor"/>',
  book: '<path d="M12 6.6C9.6 5 6.6 4.6 3.6 5.3v13c3-.7 6-.3 8.4 1.3 2.4-1.6 5.4-2 8.4-1.3v-13c-3-.7-6-.3-8.4 1.3z"/><path d="M12 6.6v13M6.2 9.2c1.4-.1 2.7.2 3.8.8M6.2 12.4c1.4-.1 2.7.2 3.8.8M14 10c1.1-.6 2.4-.9 3.8-.8"/>',   /* v3.7 연대기 = 펼친 책 */
  map: '<circle cx="12" cy="12" r="8.5"/><path d="M12 5.2l2 6.8-2 6.8-2-6.8z" fill="currentColor" stroke="none"/><path d="M5.2 12h2.2M16.6 12h2.2" />',
  vault: '<circle cx="8" cy="12" r="3.6"/><path d="M11.6 12H21M17.6 12v3M20.2 12v2.4"/>',
  exit: '<path d="M10 4H5.5v16H10"/><path d="M9.5 12h10M15.5 8l4 4-4 4"/>',
  quill: '<path d="M19.5 4.5C12.8 5 8 10 6.6 17.4L5.2 20.5"/><path d="M19.5 4.5c-.4 6.3-5.3 11-11.1 12.2M10.2 13.6l-2.6-.4"/>',
  duel: '<path d="M5 4l9.6 9.6M19 4l-9.6 9.6M4.2 19.8l3.3-3.3M19.8 19.8l-3.3-3.3M6.3 14.3l3.4 3.4M17.7 14.3l-3.4 3.4"/>',
  road: '<path d="M8.5 3.5 4.5 20.5M15.5 3.5l4 17"/><path d="M12 4.5v2.4M12 10v2.8M12 16v3.4"/>',   /* v3.25 성로 순례 = 멀어지는 길(가운데 점선) */
  ring: '<circle cx="12" cy="12" r="7.6"/><circle cx="12" cy="4.4" r="1.7" fill="currentColor"/><circle cx="19.6" cy="12" r="1.7" fill="currentColor"/><circle cx="4.4" cy="12" r="1.7" fill="currentColor"/><circle cx="12" cy="19.6" r="1.7" fill="#0d0e17" stroke-dasharray="1.2 1.2"/>',
  banners: '<path d="M3.5 5h7v6.4c0 3.1-3.5 5.1-3.5 5.1s-3.5-2-3.5-5.1z"/><path d="M13.5 7.5h7v6.4c0 3.1-3.5 5.1-3.5 5.1s-3.5-2-3.5-5.1z"/>',
  guide: '<path d="M12 3v18M8.5 21h7"/><path d="M12 5.2h6.4l2.1 2.3-2.1 2.3H12"/><path d="M12 11.6H5.6l-2.1 2.3 2.1 2.3H12"/><circle cx="12" cy="3" r=".9" fill="currentColor"/>',   /* v3.9 튜토리얼 = 갈림길 이정표 */
  tome: '<path d="M5.5 4.5h11a2 2 0 012 2V20h-11a2 2 0 01-2-2z"/><path d="M5.5 18a2 2 0 012-2h11"/><path d="M12 7.4l1.9 1.9-1.9 1.9-1.9-1.9z"/>'   /* v3.9 매뉴얼 = 닫힌 규칙서(가운데 마름모) */
};
const menuIcon = k => `<svg class="m-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${MENU_ICON[k]}</svg>`;

/* 상단 문장 띠: 왼쪽 날개 = 길(메뉴), 가운데 = 늘어뜨린 쐐기돌 문장(로고 + 지금 있는 곳), 오른쪽 날개 = 지갑 · 모험가 인장 · 나가기 */
/* v3.9.15 모험가 인장 = 레벨 판: 구슬에 레벨(머리글자 대신), 이름 옆에 전적 · 승률, 그 아래 경험치 막대.
   환석 조각은 인장 바로 왼쪽(.tb-shard, 누르면 상점). 지도 · 연대기는 길이라 왼쪽 날개로 옮겼다(오른쪽 날개 폭 확보). 값이 바뀌면 js/level.js LevelUI.paint가 고쳐 쓴다 */
function sealRecord(u) {
  const w = u.stats.w || 0, l = u.stats.l || 0, n = w + l;
  return { w, l, n, rate: n ? Math.round(w / n * 100) : null };
}
function sealHTML(u) {
  const R = sealRecord(u), I = typeof LEVEL !== "undefined" ? LEVEL.info(Store.xp(u)) : null;
  const num = x => x.toLocaleString("ko-KR");
  return `<span class="user-chip seal${I ? " lv" : ""}${I && I.top ? " top" : ""}" title="${esc(sealTitle(u, R, I))}">
          <i class="seal-mark" aria-hidden="true">${I ? `<small>LV</small><b class="sl-lv">${I.lv}</b>` : esc([...u.id][0] || "?").toUpperCase()}</i>
          <span class="seal-txt">
            <span class="seal-row">${u.admin ? '<span class="admin-badge">ADMIN</span>' : ""}<b class="sl-name">${esc(u.id)}</b>${u.title && typeof titleName === "function" && titleName(u.title) ? `<span class="sl-title">${esc(titleName(u.title))}</span>` : ""}<span class="seal-rec"><span><em class="sl-w">${num(R.w)}</em>승 <em class="sl-l">${num(R.l)}</em>패</span><i aria-hidden="true"></i><span><span class="sl-rl">승률 </span><em class="sl-rate">${R.rate == null ? "—" : R.rate + "%"}</em></span></span></span>
            ${I ? `<span class="seal-xp" aria-hidden="true"><i style="--p:${I.p.toFixed(4)}"></i></span>` : ""}
          </span>
        </span>`;
}
function sealTitle(u, R, I) {
  const num = x => Math.round(x).toLocaleString("ko-KR");
  return `${u.id}${u.title && typeof titleName === "function" && titleName(u.title) ? ` 「${titleName(u.title)}」` : ""}${u.admin ? " (관리자)" : ""}${I ? ` · 모험가 레벨 ${I.lv}${I.top ? " (최대)" : ""}` : ""}\n`
    + `${num(R.w)}승 ${num(R.l)}패 · 승률 ${R.rate == null ? "— (아직 대전 기록 없음)" : R.rate + "%"}`
    + (I ? `\n경험치 ${I.top ? "최대 레벨" : `${num(I.into)} / ${num(I.need)} · 다음 레벨까지 ${num(I.left)}`}\n벌어들인 환석 조각이 곧 경험치입니다. 카드를 사도 줄지 않고, 판 값은 경험치가 되지 않습니다.` : "");
}
function shardChipHTML(u) {
  const admin = Store.isAdmin(u);
  return `<button type="button" class="tb-shard" data-nav="shop" title="환석 조각 ${admin ? "∞ (관리자)" : fmtGold(Store.gold(u))}\n전투${PILGRIM.open ? " · 순례" : ""}로 모아 상점에서 카드를 삽니다. 누르면 상점으로.">
          <i class="shard" aria-hidden="true"></i><b>${admin ? "∞" : Store.gold(u).toLocaleString("ko-KR")}</b><small>조각</small></button>`;
}
function headerHTML(title) {
  const u = Store.user();
  const cur = { lobby: "lobby", shop: "shop", trade: "trade", admin: "admin", journal: "journal" }[App.screen] || (title === "관리자 보관소" ? "admin" : "");
  const nav = (k, ico, label, tip, extra) => `<button type="button" class="tb-nav${cur === k ? " on" : ""}" data-nav="${k}"${cur === k ? ' aria-current="page"' : ""}${tip ? ` title="${tip}"` : ""}>${menuIcon(ico)}<span>${label}</span>${extra || ""}</button>`;
  const div = '<i class="tb-div" aria-hidden="true"></i>';
  return `<header class="topbar realm">
    <div class="tb-inner realm">
      <nav class="tb-wing tbw-left" aria-label="주 메뉴">
        ${nav("lobby", "hall", "대기실")}${div}${nav("shop", "shop", "상점", "린데어 상점 — 카드 사고팔기")}${typeof showTrade === "function" ? div + nav("trade", "trade", "교역소", "린데어 교역소 — 모험가끼리 카드 맞바꾸기", typeof TradeUI !== "undefined" ? TradeUI.badgeHTML() : "") : ""}${typeof showJournal === "function" ? div + nav("journal", "journal", "퀘스트", "퀘스트 — 일일 · 주간 퀘스트 · 업적 · 카드 도감 · 온라인 등급 · 다시보기", Journal.badgeHTML()) : ""}${typeof Help !== "undefined" ? nav("tutorial", "guide", "튜토리얼", "튜토리얼 — 대기실 둘러보기 · 전투 배우기 · 연습 대전 (매뉴얼 · 룰북은 연대기 안에)", Help.tutBadgeHTML()) : ""}${u.admin ? div + nav("admin", "vault", "보관소", "관리자 보관소") : ""}${div}${nav("map", "map", "지도", "카일란 대륙 전도")}${nav("chronicle", "book", "연대기", "에테리온 연대기")}
      </nav>
      <button type="button" class="tb-crest${typeof CREST !== "undefined" ? " has-art" : ""}" data-nav="lobby" title="대기실로">${typeof CREST !== "undefined" ? CREST.svg() : ""}<span class="crest-word">ETHERION</span>${title ? `<span class="crest-sub">${title}</span>` : ""}</button>
      <div class="tb-wing tbw-right">
        <button type="button" class="tb-nav tb-sound" data-nav="sound" title="소리 — 배경음 · 효과음 켜기/끄기와 음량" aria-label="소리">${typeof BGM !== "undefined" ? BGM.navIcon() : ""}</button>
        ${typeof LevelUI !== "undefined" ? shardChipHTML(u) : ""}
        ${sealHTML(u)}
        <button type="button" class="tb-nav tb-exit" data-nav="logout" title="${App.screen === "editor" ? "덱 조정실에서 나가 대기실로" : App.screen !== "lobby" ? "대기실로" : OPEN_PLAY ? "처음으로" : "나가기"}">${menuIcon("exit")}<span>${App.screen !== "lobby" ? "대기실로" : OPEN_PLAY ? "처음으로" : "나가기"}</span></button>
        ${typeof showSettings === "function" ? `<button type="button" class="tb-nav tb-set" data-nav="settings" title="설정 — 화면 배치 · 연출 · 소리" aria-label="설정">${typeof uiIcon === "function" ? uiIcon("settings") : "⚙"}</button>` : ""}
      </div>
    </div>
  </header>${typeof LevelUI !== "undefined" ? "" : `
  <div class="gold-dock"><span class="gold-chip" title="환석 조각 — 전투로 모아 상점에서 카드를 산다"><b>${fmtGold(Store.gold(u))}</b></span></div>`}`;   /* v3.1.4 환석 조각은 화면 아래 가운데 (css/hud.css). v3.6: 레벨 판(js/level.js LevelUI)이 있으면 그 판이 조각과 레벨을 함께 보인다 */
}
function bindHeader(root, guard) {
  root.querySelector(".topbar").addEventListener("click", async e => {
    const b = e.target.closest("[data-nav]"); if (!b) return;
    if (b.dataset.nav === "settings") { if (typeof showSettings === "function") showSettings(); return; }   /* v3.20.4 폰 · 앱: 대기실에서도 설정(폰 글자 크기) */
    if (b.dataset.nav === "sound") { if (typeof BGM !== "undefined") BGM.openPanel(b); return; }   /* v3.1.4 소리 창 (js/bgm.js) */
    if (guard && !(await guard())) return;
    if (b.dataset.nav === "lobby") showLobby();
    if (b.dataset.nav === "admin") showAdmin();
    if (b.dataset.nav === "shop") showShop();
    if (b.dataset.nav === "trade" && typeof showTrade === "function") showTrade();
    if (b.dataset.nav === "tutorial") { if (typeof Help !== "undefined") Help.Tutorial.open(); return; }   /* v3.55.4 튜토리얼은 상단 띠 퀘스트 옆(예전 대기실 오른쪽 명판) */
    if (b.dataset.nav === "journal" && typeof showJournal === "function") showJournal();   /* v3.46 퀘스트 (js/journal.js) */   /* v3.21 린데어 교역소 (js/trade-ui.js) */
    if (b.dataset.nav === "map") { if (typeof Kailan !== "undefined") Kailan.open(); }
    if (b.dataset.nav === "chronicle") { if (typeof Chronicle !== "undefined") { const r = b.getBoundingClientRect(); Chronicle.open(r.left + r.width / 2, r.top + r.height / 2); } }   /* v3.7 연대기 (js/chronicle.js) */
    if (b.dataset.nav === "logout") {
      const back = App.screen === "editor" && root.querySelector("#ed-back");   // 2026-11-15 덱 조정실의 나가기 = 조정실에서 나가기(대기실로 단추와 같음 — 고치던 덱은 초안으로 남는다)
      if (back) { back.click(); return; }
      if (App.screen !== "lobby") { showLobby(); return; }   // 2026-11-17 순례 · 원정 · 상점 · 교역소 …의 나가기 = 대기실로 (처음 화면으로는 대기실에서만)
      /* 2026-11-25 대기실의 나가기는 한 번 묻는다 — 다른 화면에서는 같은 단추가 "대기실로"라, 두 번 누르면 확인 없이 로그아웃되어 처음 화면으로 갔다 */
      const u = Store.user();
      const ok = await modal(`<h3>게임에서 나갈까요?</h3><p>처음 화면으로 돌아갑니다. ${u && u.guest ? "필멸자의 덱과 기록은 이 기기에 그대로 남습니다." : "다시 들어오려면 로그인해야 합니다."}</p>`,
        [{ label: "머무르기", value: false }, { label: "나가기", value: true, cls: "primary" }]);
      if (!ok || App.screen !== "lobby") return;
      Store.logout(); showTitle();
    }
  });
  fitTopbar();
}
/* 2026-11-25 Esc = 대기실로: 덱 조정실 · 순례 · 상점 · 교역소 · 퀘스트 …에서 Esc를 누르면 상단 띠의 나가기(대기실로)를 누른 것과 같다.
   창(.modal-wrap) · 큰 카드 · 지도 · 연대기처럼 화면을 덮은 것이 있으면 그쪽이 먼저 닫히게 아무것도 하지 않는다(가운데 점이 #app 안인지로 본다). 글 칸에 쓰는 중에도 하지 않는다.
   대기실 · 첫 화면 · 전장에서는 쓰지 않는다(대기실의 나가기는 로그아웃이라 키로는 하지 않는다). App.back()은 앱의 뒤로 단추가 부를 자리 */
App.back = () => {
  const btn = document.querySelector("#app > .screen:not(.screen-lobby):not(.screen-title):not(.screen-login):not(.screen-game) .topbar .tb-exit");
  if (!btn || document.querySelector(".modal-wrap, .card-preview:not([hidden])")) return false;
  const top = document.elementFromPoint(innerWidth / 2, innerHeight / 2);
  if (!top || !top.closest("#app")) return false;
  btn.click(); return true;
};
addEventListener("keydown", e => {
  if (e.key !== "Escape" || e.repeat || e.defaultPrevented) return;
  const ae = document.activeElement;
  if (ae && /^(INPUT|TEXTAREA|SELECT)$/.test(ae.tagName)) return;
  if (App.back()) { e.preventDefault(); e.stopPropagation(); }
}, true);
/* 2026-11-22 상단 띠 맞춤: 해상도 · 이름 길이 · 칭호 · 전적 자릿수가 달라도 양쪽 날개가 넘치거나 이름이 잘리지 않게,
   넘칠 때만 덜 중요한 것부터 한 단계씩 접는다(css/hud.css 맨 아래 .fitN). 화면 폭 기준(@media)은 바탕으로 그대로 남는다.
   오른쪽: 1 나가기 글자 → 2 "조각" → 3 "승률" → 4 승 · 패 → 5 칭호 → 6 전적 칸 → 7 이름(구슬만) → 8 소리 아이콘. 왼쪽: 1 튜토리얼 글자 → 2 보관소 글자 → 3 모든 글자(아이콘만) */
function fitTopbar() {
  const bar = document.querySelector(".topbar.realm"); if (!bar) return;
  const L = bar.querySelector(".tbw-left"), R = bar.querySelector(".tbw-right");
  const overL = () => L.scrollWidth > L.clientWidth + 1;
  const overR = () => {   // 이름이 제 폭(최대 폭까지)보다 좁게 눌렸거나, 날개가 왼쪽(가운데 문장 쪽)으로 넘쳤다
    const n = R.querySelector(".sl-name");
    return (n && n.offsetParent && n.clientWidth + 1 < Math.min(n.scrollWidth, parseFloat(getComputedStyle(n).maxWidth) || 1e9))
      || [...R.children].some(e => e.scrollWidth > e.clientWidth + 1)   // 인장이 구슬보다 좁게 눌림
      || R.firstElementChild.getBoundingClientRect().left < R.getBoundingClientRect().left - 1;
  };
  for (const [w, over, max] of [[L, overL, 3], [R, overR, 8]]) {
    for (let s = 1; s <= max; s++) w.classList.remove("fit" + s);
    for (let s = 1; s <= max && over(); s++) w.classList.add("fit" + s);
  }
}
addEventListener("resize", () => { cancelAnimationFrame(fitTopbar.raf); fitTopbar.raf = requestAnimationFrame(fitTopbar); });
if (document.fonts && document.fonts.ready) document.fonts.ready.then(fitTopbar);

/* v3.1 덱 보관함의 덱 상자 (가이드 2.16): 단체 문장 뒤에 부채꼴로 펼친 카드 뒷면 셋 = "덱", 고른 덱은 문장 둘레에 점선 고리가 돈다 */
function deckSealHTML(g) {
  /* 2026-11-28 문장 = 깃발 대표 문장 그림(img/ui/emblem/<ID>.png, 전장 명판과 같은 그림 · 프롬프트 tools/art/prompts/flags.md 1절). 예전: 금테 원 + 임시 문양(glyphSVG) */
  return `<span class="dt-seal" aria-hidden="true"><i class="dt-fan"><i></i><i></i><i></i></i><span class="emblem pic gem-${g}" style="--gc:${GROUPS[g].color}"><img src="img/ui/emblem/${g}.png?v=2" alt="" decoding="async"></span><svg class="dt-ring" viewBox="0 0 64 64"><circle cx="32" cy="32" r="30" fill="none" stroke="currentColor" stroke-width="1.2" stroke-dasharray="2 4.2"/><path d="M32 .5l2.2 2.2-2.2 2.2-2.2-2.2z" fill="currentColor"/></svg></span>`;
}
/* 덱 장수 계기판 10칸(한 칸 = 덱 장수의 1/10). 덱 조정실 계기판과 같은 색 규칙: 모자람 = 에테르 하늘빛, 저장된 덱 = 금 */
function vaultGaugeHTML(n, ready) {
  const per = RULES.deckSize / 10;
  return `<i class="dt-gauge${ready ? " full" : ""}" title="${n} / ${RULES.deckSize}장">${Array.from({ length: 10 }, (_, i) => `<i style="--f:${Math.max(0, Math.min(1, (n - i * per) / per)).toFixed(2)}"></i>`).join("")}</i>`;
}
const LOCK_MINI = '<svg class="lk" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><rect x="5" y="11" width="14" height="9" rx="1.5"/><path d="M8 11V8a4 4 0 018 0v3"/></svg>';

/* 2026-11-28 PC 대기실 접기: 왼쪽 덱 보관함 → 깃발 문장만 남은 좁은 띠, 오른쪽 열(출정의 단 · 채팅) → 출정 단추 아이콘만 남은 좁은 띠.
   (2026-11-30 가운데는 카드 대신 덱 요약 — fitLobby는 세 열 높이만 맞춘다). 접은 상태는 etherion.pref.lobbyFold에 남는다. 1180px 이하 · 앱식 배치에서는 쓰지 않는다(css/lobby.css) */
const lobbyFold = () => { try { return JSON.parse(localStorage.getItem("etherion.pref.lobbyFold")) || {}; } catch (e) { return {}; } };
const lobbyFoldCls = () => { const f = lobbyFold(); return (f.vault ? " fold-vault" : "") + (f.side ? " fold-side" : ""); };
function toggleLobbyFold(k) {
  const f = lobbyFold(); f[k] = !f[k];
  try { localStorage.setItem("etherion.pref.lobbyFold", JSON.stringify(f)); } catch (e) {}
  const lobby = $(".screen-lobby .lobby"); if (!lobby) return;
  lobby.classList.toggle("fold-" + k, !!f[k]);
  fitLobby();
}
function showLobby() {
  App.screen = "lobby"; Bg.set("calm");
  if (typeof Titans !== "undefined") Titans.mode(0);   /* v3.5.8: 대기실에는 배경 그림(3D 세 존재)을 두지 않는다 */
  Store.ensureOpen();
  const u = Store.user(); if (!u) return showLogin();
  if (!App.lobbyGroup || !Store.ownsGroup(u, App.lobbyGroup)) App.lobbyGroup = Store.ownsGroup(u, u.group) ? u.group : GROUP_IDS.find(g => Store.ownsGroup(u, g));
  const f = App.lobbyGroup;
  $("#app").innerHTML = `<section class="screen screen-lobby">
    ${headerHTML("대기실")}
    <div class="lobby${lobbyFoldCls()}">
      <nav class="decks" aria-label="내 덱">
        <button type="button" class="lf-tog lf-vault" data-fold="vault" title="덱 보관함 접기 · 펴기" aria-label="덱 보관함 접기 · 펴기"><i aria-hidden="true"></i></button>
        <h3 class="panel-title">덱 보관함 <small>단체마다 덱 하나</small><em class="dk-hint">누르면 고르기 · 두 번 누르면 덱 조정실</em></h3>
        ${typeof trialBannerHTML === "function" ? trialBannerHTML(u) : ""}
        ${Object.values(FACTIONS).map(F => `<div class="deck-fac fac-${F.id}"><p class="df-head"><span class="df-crest">${typeof factionCrestSVG === "function" ? factionCrestSVG(F.id) : ""}</span>${F.name}<small>${F.en}</small></p>
        ${F.groups.map(g => {
          const G = GROUPS[g], own = Store.ownsGroup(u, g);
          const d = own ? Store.deck(u, g) : null;
          const n = d ? countMap(d.cards) : 0;
          const playable = own && Store.deckPlayable(u, g);
          return `<button class="deck-tile rq fac-${F.id}${g === f ? " on" : ""}${own ? "" : " locked"}${playable ? " dt-ready" : ""}" data-g="${g}" style="--gc:${G.color}" ${own ? "" : 'aria-disabled="true"'}>
            <i class="rq-plate" aria-hidden="true"></i><span class="dt-mark" aria-hidden="true">${groupFlagPic(g)}</span>
            ${deckSealHTML(g)}
            <span class="dt-body"><b>${own ? esc(d.name) : G.name}</b><span class="en">${G.name} · ${G.role}</span>
            <span class="dt-state">${own ? `${vaultGaugeHTML(n, playable)}<span class="dt-st ${playable ? "ok" : "bad"}"><b>${n}</b>/${RULES.deckSize} · ${playable ? "출전 가능" : "저장 필요"}</span>` : `<span class="dt-st lock">${LOCK_MINI} 보유하지 않은 덱</span>`}</span></span>
          </button>`;
        }).join("")}</div>`).join("")}
        <p class="note">${u.admin ? "관리자는 9개 단체의 덱과 모든 카드를 가지고 있습니다." : u.guest ? "필멸자로 들어왔습니다. 9개 단체의 덱과 모든 카드를 쓸 수 있습니다. 내 깃발과 카드를 모으려면 나가서 '새 모험가'로 등록하세요." : "등록할 때 고른 깃발(최대 3개)의 덱만 쓸 수 있습니다. 순례 · 컴퓨터와 대전에서 카드를 얻고, 상점에서 사고팔 수도 있습니다."}</p>
      </nav>
      <main class="deck-view lobby-mid" id="deck-view">
      <section class="lobby-deck" id="lobby-deck" aria-label="고른 덱"></section>
      <aside class="chat lobby-chat" aria-label="대기실 채팅">
        <div class="chat-head"><h3 class="panel-title">대기실 채팅</h3><span class="net off" id="chat-net"></span></div>
        <div class="side-altar chat-altar" id="side-altar"></div>
        ${typeof Notice !== "undefined" ? Notice.html("ntc-lobby") : ""}
        <div class="chat-log" id="chat-log"></div>
        <form class="chat-form" id="chat-form"><input id="chat-in" maxlength="200" placeholder="메시지 입력…" autocomplete="off" aria-label="채팅 메시지"><button class="btn sm primary" type="submit">보내기</button></form>
      </aside>
      </main>
      <aside class="side-col">
      </aside>
    </div>
  </section>`;   /* v3.55.4 튜토리얼 · 매뉴얼 · 룰북 명판은 뺐다 — 튜토리얼은 상단 띠, 매뉴얼 · 룰북은 연대기 머리 */
  const root = $(".screen-lobby");
  bindHeader(root);
  $$(".lf-tog", root).forEach(b => b.addEventListener("click", () => toggleLobbyFold(b.dataset.fold)));
  $$(".deck-tile", root).forEach(b => b.addEventListener("click", () => {
    if (b.classList.contains("locked")) { toast("보유하지 않은 덱입니다.", "warn"); return; }
    App.lobbyGroup = b.dataset.g;
    if (typeof FEEL !== "undefined") FEEL.play("flag_pick", .7);
    $$(".deck-tile", root).forEach(x => x.classList.toggle("on", x === b));
    if (lobbyCompact()) { openDeckSheet(b.dataset.g); return; }
    renderDeckView();   // 2026-11-22 깃발을 바꿀 때는 덱 보기 · 출정의 단만 다시 그린다(상단 띠 · 채팅은 그대로 — 예전엔 대기실 전체를 다시 그려 0.3초)
  }));
  /* 2026-11-30 덱은 누르면 고르고, 두 번 누르면 그 덱의 덱 조정실로(사용자). 폰 · 앱식 배치는 한 번 누르면 출정 창이 떠서 그대로 */
  $$(".deck-tile", root).forEach(b => b.addEventListener("dblclick", () => { if (!b.classList.contains("locked") && !lobbyCompact()) showEditor(b.dataset.g); }));
  renderDeckView();
  renderChat.drawn = false; renderChat();
  { /* 2026-12-01 목록 높이가 바뀌어도(공지가 뜨고 빠짐 · 창 크기) 맨 아래를 보던 중이면 맨 아래에 붙여 둔다 */
    const log = $("#chat-log"); let end = true;
    log.addEventListener("scroll", () => { end = log.scrollHeight - log.scrollTop - log.clientHeight < 40; }, { passive: true });
    if (typeof ResizeObserver !== "undefined") new ResizeObserver(() => { if (end) log.scrollTop = log.scrollHeight; }).observe(log); }
  if (typeof Notice !== "undefined") Notice.mount($(".ntc-lobby", root));
  if (typeof LobbyChat !== "undefined") LobbyChat.start();
  $("#chat-form").addEventListener("submit", async e => {
    e.preventDefault(); const inp = $("#chat-in"), v = inp.value.trim(); if (!v || inp.dataset.busy) return;
    inp.dataset.busy = "1";
    const ok = typeof LobbyChat !== "undefined" ? await LobbyChat.send(v) : (ChatNet.send(v), true);
    delete inp.dataset.busy;
    if (ok) inp.value = "";
  });
}
/* 2026-12-01 PC 대기실 가운데 = 대기실 채팅 + 공지(사용자). 같은 날 가운데를 반으로 — 왼쪽 고른 덱 패널(renderLobbyDeck) · 오른쪽 채팅.
   폰 · 앱식 배치(가운데 칸이 없음)는 채팅을 오른쪽 열 출정의 단 아래로 옮긴다(placeLobbyChat) */
function placeLobbyChat() {
  const chat = $(".screen-lobby .lobby-chat"), mid = $("#deck-view"), side = $(".screen-lobby .side-col"); if (!chat || !mid || !side) return;
  const want = lobbyCompact() ? side : mid;
  if (chat.parentElement !== want) { want.appendChild(chat); const el = $(".ntc-lobby", chat); if (el && typeof Notice !== "undefined") Notice.fitVp(el); }
}
function renderDeckView() {
  placeLobbyChat();
  const side = $("#side-altar");   /* 2026-12-01 출정 단추(컴퓨터와 대전 · 온라인 대전 …)는 채팅창 머리 아래 한 줄(사용자 — 오른쪽 열을 걷어 채팅을 넓힘) */
  if (lobbyCompact()) { if (side) side.innerHTML = ""; return; }   /* v3.32.2 폰 · 앱: 출정의 단은 깃발을 누르면 뜨는 출정 창에 */
  const f = App.lobbyGroup;
  if (side) { side.innerHTML = altarHTML(f, true); bindAltar(side, f); }
  renderLobbyDeck(f);
  fitLobby();
}
/* 2026-12-01 PC 대기실 가운데 왼쪽 = 고른 덱 패널(사용자 — 채팅은 절반 폭으로 오른쪽). 덱을 누를 때마다 다시 그린다.
   머리(deckSumHTML — 폰 출정 창과 같음) · 덱 점수(deckScoreHTML — 덱 조정실과 같음) · 등급별 장수 · 카드 목록(종류별 묶음, 누르면 큰 카드) */
function renderLobbyDeck(f) {
  const box = $("#lobby-deck"); if (!box) return;
  const u = Store.user(), G_ = GROUPS[f], d = Store.deck(u, f), ids = Object.keys(d.cards).filter(id => d.cards[id] > 0 && CARDS[id]);
  sortDeckCards(ids);
  const gN = {}; for (const id of ids) { const g = gradeOf(id); gN[g] = (gN[g] || 0) + d.cards[id]; }
  const grades = GRADE_IDS.filter(g => gN[g]).map(g => `<span class="ld-gr" style="--gr:${GRADES[g].color}" title="${GRADES[g].name} (${GRADES[g].en})"><i></i>${GRADES[g].name} <b>${gN[g]}</b></span>`).join("");
  const SEC = [["unit", "유닛"], ["spell", "마법"], ["item", "아이템"]];
  const list = SEC.map(([k, l]) => {
    const rows = ids.filter(id => kindOf(CARDS[id]) === k); if (!rows.length) return "";
    const n = rows.reduce((s, id) => s + d.cards[id], 0);
    return `<p class="ld-sec k-${k}">${l} <b>${n}</b></p><div class="ld-rows">${rows.map(id => {
      const c = CARDS[id], sub = c.type === "unit" ? `${c.a}/${c.d}/${c.h}` : c.type === "item" ? "아이템" : TYPES[c.type].name;
      return `<button type="button" class="ld-row k-${k}" data-card="${id}" data-face="${id}" style="--el:${ELEMENTS[c.el].color};--gr:${GRADES[gradeOf(c)].color}" title="${esc(c.name)} — 누르면 크게 보기"><span class="ld-lv">${c.lv}</span><span class="ld-name">${esc(c.name)}</span><span class="ld-sub">${sub}</span><span class="ld-n">×${d.cards[id]}</span></button>`;
    }).join("")}</div>`;
  }).join("");
  box.className = `lobby-deck fac-${G_.faction}`; box.style.setProperty("--gc", G_.color);
  /* 2026-12-01 탭(사용자): 카드 구성 · 내 전적(전체 · 시즌 · 깃발별 승리) · 퀘스트(오늘 · 주간). 연 탭만 그린다 — 자료는 로그인 때 받은 계정(u.stats · u.rank · u.ach · u.quests)이라 서버에 묻지 않는다 */
  const tab = LOBBY_TABS.some(([k]) => k === Prefs.get("lobbyTab", "deck")) ? Prefs.get("lobbyTab", "deck") : "deck";
  const qn = lobbyQuestReady(u);
  const body = tab === "stats" ? lobbyStatsHTML(u, f) : tab === "quest" ? lobbyQuestHTML(u)
    : `${grades ? `<p class="ld-grades">${grades}</p>` : ""}<div class="ld-list">${list || '<p class="empty">덱이 비어 있습니다. 덱을 두 번 눌러 덱 조정실에서 꾸미세요.</p>'}</div>`;
  box.innerHTML = `${deckSumHTML(f)}
    <div class="ed-score ld-score">${deckScoreHTML(d.cards, f)}</div>
    <nav class="ld-tabs" role="tablist">${LOBBY_TABS.map(([k, l]) => `<button type="button" class="ld-tab${k === tab ? " on" : ""}" data-ltab="${k}" role="tab" aria-selected="${k === tab}">${l}${k === "quest" && qn ? `<i class="jr-dot">${qn}</i>` : ""}</button>`).join("")}</nav>
    <div class="ld-body ld-${tab}">${body}</div>
    ${tab === "deck" ? '<p class="ld-tip">덱을 두 번 누르면 덱 조정실</p>' : ""}`;
  if (!box.dataset.bound) {
    box.dataset.bound = "1";
    if (typeof bindPreview === "function") bindPreview(box, { pin: true, hover: false });
    box.addEventListener("click", e => {
      const t = e.target.closest("[data-ltab],[data-lq],[data-lqr],[data-ljr]"); if (!t) return;
      const u = Store.user(), d = t.dataset; if (!u) return;
      if (d.ltab) { Prefs.set("lobbyTab", d.ltab); return renderLobbyDeck(App.lobbyGroup); }
      if (d.ljr) return showJournal(d.ljr);
      if (d.lq) {
        const [k, i] = d.lq.split(":"), r = Store.questClaim(u, k, +i);
        if (!r || r.ok === false) toast((r && r.msg) || "받지 못했습니다.", "warn");
        else { toast(`퀘스트: ${[r.gold ? `+${r.gold.toLocaleString("ko-KR")} 조각` : "", r.spins ? `수레바퀴 표 ${r.spins}장` : ""].filter(Boolean).join(" · ") || "받았습니다"}`, "good"); if (typeof FEEL !== "undefined") FEEL.play("quest_done", .9); }
      }
      if (d.lqr != null) { const r = Store.questReroll(u, +d.lqr); if (r && r.ok === false) toast(r.msg, "warn"); }
      if (typeof Journal !== "undefined") Journal.badge();   /* 상단 띠 조각 · 점은 Store.save가 다시 칠한다 */
      renderLobbyDeck(App.lobbyGroup);
    });
  }
}
const LOBBY_TABS = [["deck", "카드 구성"], ["stats", "내 전적"], ["quest", "퀘스트"]];
const lobbyQuestOk = u => typeof questOk === "function" && questOk(u) && u.quests;
const lobbyQuestReady = u => lobbyQuestOk(u) ? (u.quests.daily || []).concat(u.quests.weekly || []).filter(q => q.done && !q.got).length : 0;
const ldNum = n => Math.round(n || 0).toLocaleString("ko-KR");
const ldBar = (n, goal) => `<span class="jr-bar"><i style="--p:${Math.min(1, goal ? n / goal : 0).toFixed(3)}"></i></span>`;
/* 내 전적: 전체 승패 · 이번 시즌 온라인 등급 · 깃발별 승리(고른 덱의 깃발을 밝힘) · 쌓인 기록(업적 칸) */
function lobbyStatsHTML(u, f) {
  const S = u.stats || {}, w = S.w || 0, l = S.l || 0, n = w + l, rate = n ? Math.round(w / n * 100) : null;
  const A = (u.ach && u.ach.c) || {}, flags = (u.ach && u.ach.flags) || {};
  let rank = "";
  if (typeof QUEST !== "undefined" && typeof questTierOf === "function" && u.rank) {
    const R = u.rank, pts = R.pts || 0, t = questTierOf(pts), T = QUEST.tiers[t], N = QUEST.tiers[t + 1];
    rank = `<section class="ld-card ld-rank"><header><b>이번 시즌 온라인 등급</b><small>${esc(R.season || "")}</small></header>
      <div class="jr-tier t${t}"><i class="jr-tier-mark">${esc(T.name)}</i><div><b>${ldNum(pts)}점</b><small>${R.w || 0}승 ${R.l || 0}패</small>
        ${N ? ldBar(pts - T.pts, N.pts - T.pts) + `<small>${esc(N.name)}까지 ${ldNum(N.pts - pts)}점</small>` : "<small>가장 높은 등급입니다</small>"}</div></div></section>`;
  }
  const mine = GROUP_IDS.filter(g => Store.ownsGroup(u, g)), fmax = Math.max(1, ...mine.map(g => flags[g] || 0));
  const flagRows = mine.map(g => `<li class="${g === f ? "on" : ""}" style="--gc:${GROUPS[g].color}"><span class="ld-fn">${esc(GROUPS[g].name)}</span><span class="ld-fb"><i style="--p:${((flags[g] || 0) / fmax).toFixed(3)}"></i></span><b>${ldNum(flags[g])}</b></li>`).join("");
  const cell = (v, l) => `<span><b>${ldNum(v)}</b><small>${l}</small></span>`;
  return `<section class="ld-card ld-total"><header><b>전체 전적</b><small>컴퓨터 · 온라인 · 순례 모두</small></header>
      <div class="ld-wl">${cell(w, "승")}${cell(l, "패")}<span><b>${rate == null ? "—" : rate + "%"}</b><small>승률</small></span>${cell(n, "판")}</div>
      ${n ? `<span class="ld-wlbar"><i style="--p:${(w / n).toFixed(3)}"></i></span>` : ""}</section>
    ${rank}
    <section class="ld-card"><header><b>깃발별 승리</b><small>고른 덱의 깃발이 밝게</small></header><ol class="ld-flags">${flagRows}</ol></section>
    <section class="ld-card"><header><b>쌓인 기록</b></header><div class="ld-wl ld-ach">${cell(A.kills, "쓰러뜨린 유닛")}${cell(A.hard, "어려움 승리")}${cell(A.online, "온라인 승리")}${cell(A.quick, "12턴 안 승리")}</div></section>`;
}
/* 퀘스트: 오늘 · 주간 줄(받기 · 바꾸기는 여기서 바로), 별 자리 · 업적은 퀘스트 화면 */
function lobbyQuestHTML(u) {
  if (!lobbyQuestOk(u)) return '<p class="ld-empty">필멸자 · 관리자 계정은 퀘스트가 없습니다. \'새 모험가\'로 등록하면 퀘스트를 쓸 수 있습니다.</p>';
  if (typeof questFresh === "function" && questFresh(u)) Store.save();   /* 날이 바뀌었으면 새 퀘스트(퀘스트 화면을 열 때와 같음) */
  const Q = u.quests;
  const row = (q, kind, i) => `<li class="jr-q${q.done ? " done" : ""}${q.got ? " got" : ""}">
      <div class="jr-q-main"><b>${esc(questText(q))}</b>${ldBar(q.n, q.goal)}<small>${ldNum(q.n)} / ${ldNum(q.goal)} · <i class="shard" aria-hidden="true"></i>${ldNum(q.gold)}</small></div>
      <div class="jr-q-side">${q.got ? '<span class="jr-ok">받음</span>' : q.done ? `<button type="button" class="btn xs primary" data-lq="${kind}:${i}">받기</button>`
        : kind === "daily" && (Q.reroll || 0) < QUEST.rerollPerDay ? `<button type="button" class="btn xs ghost" data-lqr="${i}" title="하루 한 번, 끝내지 않은 퀘스트를 다른 것으로">바꾸기</button>` : ""}</div></li>`;
  return `<section class="ld-card"><header><b>오늘의 퀘스트</b><small>셋 모두 받으면 수레바퀴 표 ${QUEST.allDailySpins}장${Q.allBonus ? " (받음)" : ""}</small></header><ul class="jr-qs">${(Q.daily || []).map((q, i) => row(q, "daily", i)).join("")}</ul></section>
    <section class="ld-card"><header><b>주간 퀘스트</b><small>별 ★${Q.stars || 0}</small></header><ul class="jr-qs">${(Q.weekly || []).map((q, i) => row(q, "weekly", i)).join("")}</ul></section>
    <button type="button" class="btn sm ghost ld-more" data-ljr="quest">별 자리 · 업적은 퀘스트 화면에서 ›</button>`;
}
/* 덱 점수 · 평가(S~D) 한 줄: 덱 조정실 점수판(#ed-score)과 대기실 덱 패널이 함께 쓴다 */
function deckScoreHTML(cards, f) {
  const N = RULES.deckSize, sc = deckScore(cards), st = deckScore(Store.starter(f).cards), full = sc.n === N;
  const ratio = st.total ? sc.total * (N / Math.max(1, sc.n)) / st.total : 1;   /* 40장이 안 되면 같은 평균으로 채웠다고 보고 견준다 */
  const tier = sc.n ? DECK_TIERS.find(([r]) => ratio >= r)[1] : "–";
  const diff = Math.round((ratio - 1) * 100);
  return `<span class="sc-tier t-${tier === "–" ? "none" : tier}" title="덱 평가 — 기본 덱(${st.total}점)에 견준 비율"><i>${tier}</i></span>
        <span class="sc-main"><em>덱 점수</em><b>${sc.total}</b><small>점${full ? "" : ` · ${sc.n}/${N}장`}</small></span>
        <span class="sc-sub"><span>등급 <b>${sc.grade}</b> + 레벨 <b>${sc.lv}</b></span><span>기본 덱 ${st.total}점 ${sc.n ? (diff >= 0 ? "대비 +" : "대비 ") + diff + "%" : ""}</span></span>`;
}
/* 덱 요약 머리: 대기실 가운데(renderDeckView) · 폰 출정 창(openDeckSheet)이 함께 쓴다 */
function deckSumHTML(f) {
  const u = Store.user(), G_ = GROUPS[f], FA = FACTIONS[G_.faction], d = Store.deck(u, f), dr = Store.draft(u, f);
  const n = countMap(d.cards), playable = Store.deckPlayable(u, f);
  const ids = expandDeck(d.cards), curve = [1, 2, 3, 4, 5, 6, 7, 8].map(l => ids.filter(id => CARDS[id].lv === l).length), mx = Math.max(...curve, 1);
  const kinds = [["unit", "유닛"], ["spell", "마법"], ["item", "아이템"]].map(([k, l]) => `<span class="k-${k}">${l} <b>${ids.filter(id => kindOf(CARDS[id]) === k).length}</b></span>`).join("");
  return `<div class="ds-head">
      ${groupEmblem(f, "big")}
      <div class="ds-title"><p class="eyebrow">${G_.en} · ${FA.name}</p><h3>${esc(d.name)}</h3><p class="muted">${G_.name} · ${G_.role} · ${G_.motto}</p>
        <p class="ds-st"><span class="dt-st ${playable ? "ok" : "bad"}"><b>${n}</b>/${RULES.deckSize} · ${playable ? "출전 가능" : `저장 필요 — 덱 조정실에서 ${RULES.deckSize}장을 저장하세요`}</span><span class="ds-kinds">${kinds}</span>${dr ? '<span class="ds-draft">고치던 초안 있음</span>' : ""}</p></div>
      <div class="dv-curve" title="레벨별 장수">${curve.map((k, i) => `<span><i style="height:${k / mx * 100}%"></i><em>${i + 1}</em></span>`).join("")}</div>
    </div>`;
}
/* 출정의 단: 덱 조정실 · 컴퓨터와 대전 · 순례 · (원정 계속) · 대전. PC는 덱 보기 아래, 폰 · 앱은 깃발을 누르면 뜨는 출정 창(openDeckSheet) */
function altarHTML(f, side) {
  const playable = Store.deckPlayable(Store.user(), f);
  const pilOn = typeof PILGRIM !== "undefined" && PILGRIM.open;   /* 2026-11-28 순례 잠시 닫음(PILGRIM.open) */
  const expOn = typeof Exp !== "undefined" && Exp.get() && !Exp.get().over;   /* v3.26 대기실의 원정 자리는 순례로. 원정은 하던 것을 마칠 때만 보인다 */
  /* 2026-11-15 출정의 단 단추는 모두 같은 모양(금테 · 밤색 바탕, css/realm.css .altar .btn.rite) — 순례 금색 · 온라인 보라 · 컴퓨터와 대전 강조를 걷어냄 */
  /* 2026-12-01 PC 대기실: 채팅창 머리 아래 한 줄 — 컴퓨터와 대전 · (순례) · 온라인 대전 · (원정 계속). 덱 조정실 단추는 뺐다(사용자 — 덱을 두 번 누르면 덱 조정실) */
  if (side) return `<div class="altar side-altar-in"><div class="altar-gates bar">
        <button class="btn rite" id="go-ai" title="컴퓨터와 대전" ${playable ? "" : "disabled"}>${menuIcon("duel")}<b>컴퓨터와 대전</b><small>SPARRING</small></button>
        ${pilOn ? `<button class="btn rite" id="go-pil" title="성로 순례 — 하루에 한 번 열리는 길. 여덟 관문과 망각의 숲">${menuIcon("road")}<b>순례</b><small>PILGRIMAGE</small></button>` : ""}
        <button class="btn rite" id="go-pvp" title="온라인 대전"${playable ? "" : "disabled"}>${menuIcon("banners")}<b>온라인 대전</b><small>ONLINE</small></button>
        ${expOn ? `<button class="btn rite" id="go-exp" title="칠룡의 고리 원정 — 하던 원정을 마저 한다 (새 원정은 열리지 않음)">${menuIcon("ring")}<b>원정 계속</b><small>EXPEDITION</small></button>` : ""}
      </div></div>`;
  return `<div class="dv-actions altar">
      <button class="btn rite-side" id="go-edit">${menuIcon("quill")}<span>덱 조정실</span></button>
      <div class="altar-gates${expOn ? " n4" : ""}">
        <button class="btn rite" id="go-ai" ${playable ? "" : "disabled"}>${menuIcon("duel")}<b>컴퓨터와 대전</b><small>SPARRING</small></button>
        ${pilOn ? `<button class="btn rite" id="go-pil" title="성로 순례 — 하루에 한 번 열리는 길. 여덟 관문과 망각의 숲">${menuIcon("road")}<b>순례</b><small>PILGRIMAGE</small></button>` : ""}
        ${expOn ? `<button class="btn rite" id="go-exp" title="칠룡의 고리 원정 — 하던 원정을 마저 한다 (새 원정은 열리지 않음)">${menuIcon("ring")}<b>원정 계속</b><small>EXPEDITION</small></button>` : ""}
        <button class="btn rite" id="go-pvp" ${playable ? "" : "disabled"}>${menuIcon("banners")}<b>온라인 대전</b><small>ONLINE</small></button>
      </div>
    </div>`;
}
function bindAltar(box, f, before) {
  const on = (sel, fn) => { const b = $(sel, box); if (b) b.addEventListener("click", () => { if (b.disabled) return; if (before) before(); fn(); }); };
  on("#go-edit", () => showEditor(f));
  on("#go-ai", () => startVsAI(f));
  on("#go-exp", () => showExpedition(f));
  on("#go-pil", () => { if (typeof FEEL !== "undefined") FEEL.play("map_open"); if (typeof showPilgrim === "function") showPilgrim(f); });
  on("#go-pvp", () => startPvP(f));
}
/* v3.32.2 폰 · 앱(html.mobile): 대기실에는 깃발만. 깃발을 누르면 출정 창 — 덱 이름 · 장수 · 레벨 곡선과 출정의 단.
   덱의 카드는 덱 조정실에서 본다(대기실에서는 40장을 그리지 않아 대기실이 빨리 뜬다) */
const lobbyCompact = () => document.documentElement.classList.contains("appui");   /* v3.32.3 PC도 앱식 배치(설정 "화면 배치")면 */
function openDeckSheet(f) {
  const G_ = GROUPS[f], d = Store.deck(Store.user(), f);
  $$(".deck-sheet-wrap").forEach(w => w.remove());
  const wrap = document.createElement("div");
  wrap.className = "modal-wrap deck-sheet-wrap";
  wrap.innerHTML = `<div class="modal deck-sheet fac-${G_.faction}" role="dialog" aria-modal="true" aria-label="${esc(d.name)} 출정" style="--gc:${G_.color}">
    <button type="button" class="ds-x" aria-label="닫기">✕</button>
    ${deckSumHTML(f)}
    ${altarHTML(f)}
  </div>`;
  document.body.appendChild(wrap);
  const close = () => wrap.remove();
  wrap.addEventListener("click", e => { if (e.target === wrap || e.target.closest(".ds-x")) close(); });
  bindAltar(wrap, f, close);
  const onKey = e => { if (!wrap.isConnected) { removeEventListener("keydown", onKey); return; } if (e.key === "Escape") close(); };
  addEventListener("keydown", onKey);
}
/* v3.36 PC 대기실: 덱 보기 · 오른쪽 열의 높이 = 덱 보관함 높이(--lobby-h). 2026-11-28 한쪽이라도 접었으면 창 아래 끝까지(아래 여백 24px).
   2026-11-30 가운데에 카드 목록을 그리지 않아(덱 요약만) 카드 폭 맞춤 · 거르기는 뺐다 */
function fitLobby() {
  const dv = $("#deck-view"), vault = $(".screen-lobby .decks"), lobby = $(".screen-lobby .lobby");
  if (!dv || !vault || !lobby) return;
  placeLobbyChat();
  dv.classList.remove("dv-fit"); lobby.style.removeProperty("--lobby-h");
  if (matchMedia("(max-width: 1180px)").matches) return;
  const folded = lobby.classList.contains("fold-vault");   /* 2026-12-01 오른쪽 열(fold-side)은 PC에서 없어졌다 */
  let lh = vault.getBoundingClientRect().height;
  if (folded) lh = Math.max(innerHeight - lobby.getBoundingClientRect().top - (parseFloat(getComputedStyle(lobby).paddingTop) || 0) - 24, 480);
  lobby.style.setProperty("--lobby-h", Math.round(lh) + "px");
  dv.classList.add("dv-fit");
}
addEventListener("resize", () => { clearTimeout(fitLobby.t); fitLobby.t = setTimeout(() => { if (App.screen === "lobby") fitLobby(); }, 120); });
if (document.fonts && document.fonts.ready) document.fonts.ready.then(() => { if (App.screen === "lobby") fitLobby(); });
function renderChat() {
  const box = $("#chat-log"); if (!box) return;
  const atEnd = box.scrollHeight - box.scrollTop - box.clientHeight < 40;   // 위로 올려 읽는 중이면 그 자리에 둔다
  box.innerHTML = typeof LobbyChat !== "undefined" ? LobbyChat.linesHTML() : "";
  if (atEnd || !renderChat.drawn) box.scrollTop = box.scrollHeight;
  renderChat.drawn = true;
  const net = $("#chat-net");
  if (net) {
    const on = typeof LobbyChat !== "undefined" && LobbyChat.on(), bad = on && LobbyChat.fails > 1;
    net.className = "net " + (on && !bad ? "on" : "off");
    net.textContent = !on ? "● 오프라인" : bad ? "● 연결 중…" : I18N.t("● {0}명", Math.max(1, LobbyChat.online));
    net.title = !on ? "서버 미연결: 메시지는 이 기기에만 저장됩니다" : "지금 대기실에 있는 모험가";
  }
}
ChatNet.onMessage(m => { if (App.screen === "lobby") renderChat(); const u = Store.user(); if (m && u && m.from !== u.id && typeof FEEL !== "undefined") FEEL.play("chat", .6); });
if (typeof LobbyChat !== "undefined") LobbyChat.onChange(() => { if (App.screen === "lobby") renderChat(); });

/* ---------- 대전 시작 ---------- */
async function startVsAI(f, opts) {   // opts.practice = 튜토리얼 ③ 연습 대전 (v3.24.3, 결정화 손짓은 이 판에서만) · opts.trial = v3.48 친구 초대 체험 덱
  const u = Store.user();
  const trial = opts && opts.trial && typeof trialDeckOf === "function" ? trialDeckOf(u) : null;
  if (opts && opts.trial && !trial) { toast("체험 기간이 끝났습니다.", "warn"); return; }
  if (!trial && !Store.deckPlayable(u, f)) { toast(`저장된 ${RULES.deckSize}장 덱이 있어야 대전할 수 있습니다.`, "warn"); return; }
  const myCards = trial ? trial.cards : Store.deck(u, f).cards;
  let get;
  /* v3.16 난이도: 보통(예전 컴퓨터) · 어려움(js/aihard.js — 모든 수를 전투로 미리 굴려 본다). 마지막 고른 것을 기억한다
     v3.19.3: 어려움은 덱도 정예 덱(HARD_DECKS ← js/decks.js HARD_DECK_LISTS) */
  let diff = Prefs.get("aiDiff", "normal") === "hard" ? "hard" : "normal";
  const diffHTML = `<div class="ai-diff" role="radiogroup" aria-label="난이도">
      <button type="button" class="ai-diff-btn${diff === "normal" ? " on" : ""}" data-d="normal" role="radio"><b>보통</b><small>가끔 실수하는 상대</small></button>
      <button type="button" class="ai-diff-btn hard${diff === "hard" ? " on" : ""}" data-d="hard" role="radio"><b>어려움</b><small>모든 수를 미리 굴려 보고 둔다</small></button>
    </div>`;
  const ok = await modal(`<h3>컴퓨터와 대전</h3>${diffHTML}<p class="muted">상대 단체를 고르세요. 컴퓨터의 덱은 그 단체 카드로 <b>내 덱과 같은 세기(덱 점수 100%)</b>에 맞춰 꾸밉니다. 어려움은 수를 더 깊이 읽습니다.</p>${groupGridHTML({ small: true, random: true })}`,
    [{ label: "취소", value: false }, { label: "전투 시작", value: true, cls: "primary" }], { cls: "wide-modal", onOpen: w => {
      get = bindGroupGrid(w, "random");
      w.addEventListener("click", e => { const b = e.target.closest(".ai-diff-btn"); if (!b) return; diff = b.dataset.d; w.querySelectorAll(".ai-diff-btn").forEach(x => { x.classList.toggle("on", x === b); x.setAttribute("aria-checked", x === b); }); });
    } });
  if (!ok) return;
  Prefs.set("aiDiff", diff);
  let ag = get(); if (ag === "random") ag = pick(GROUP_IDS.filter(g => g !== f));
  launch({ mode: "ai", practice: !!(opts && opts.practice), trial: !!trial, p0: { name: u.id, group: f, cards: myCards }, p1: { name: GROUPS[ag].ai, group: ag, cards: aiDeckFor(ag, f, myCards).cards, isAI: true, ai: diff } });   // v3.35 보통 · 어려움 모두 상대 덱 = 내 덱 점수의 100% (예전: 보통 기본 덱 · 어려움 정예 덱)
}
async function startPvP(f) {
  /* v3.36 대전 = 온라인 대전. 한 화면에서 두 사람이 번갈아 하던 대전(mode "hotseat")은 메뉴에서 뺐다(엔진의 hotseat는 그대로) */
  const u = Store.user();
  if (!Store.deckPlayable(u, f)) { toast(`저장된 ${RULES.deckSize}장 덱이 있어야 대전할 수 있습니다.`, "warn"); return; }
  startOnline(f);
}
function launch(cfg) {
  App.screen = "game"; Bg.set("off");
  cfg.onExit = () => { App.screen = null; showLobby(); };
  startMatch(cfg);
}
/* 경기 종료 시 호출 (game.js) — 기록과 보상 */
function onMatchEnd(g) {
  const u = Store.user(); if (!u || g._recorded) return g._reward || null;
  if (g.cfg.replayView) return null;   // v3.46 다시보기는 아무것도 세지 않는다
  g._recorded = true;
  if (typeof Replays !== "undefined") Replays.save(g);   // v3.46 지난 판 다시보기 (이 기기에 5판)
  if (g.mode !== "ai") return null;
  const won = g.winner === 0;
  /* v3.46 퀘스트: 파일로 연 게임은 이 기기가 센다 (서버 모드는 서버가 검산한 결과로 — js/rewards.js _settle) */
  if (Store.questMatch && !(typeof Net !== "undefined" && Net.on))
    Store.questMatch(u, { mode: g.cfg.pil ? "pil" : g.cfg.exp ? "exp" : "ai", won, turns: g.turn, kills: g.kills ? g.kills[0] : 0, group: g.players[0].group, ai: g.players[1].ai,
      forest: !!(g.cfg.pil && typeof Pilgrim !== "undefined" && typeof PILGRIM !== "undefined" && Pilgrim.get() && Pilgrim.get().stage >= PILGRIM.gates - 1) });
  u.stats[won ? "w" : "l"]++;
  u.spins = (u.spins || 0) + 1;   // 크로네아의 수레바퀴 표 1장
  if (g.cfg.exp && typeof Exp !== "undefined") { Exp.onEnd(g); Store.save(); g._reward = null; return null; }
  if (g.cfg.pil && typeof Pilgrim !== "undefined") { Pilgrim.onEnd(g); Store.save(); g._reward = null; return null; }   // v3.25 성로 순례: 보상은 순례 화면에서
  let reward = null;
  if (won && !Store.allCards(u)) {
    const pool = cardsOfGroup(g.players[0].group).filter(c => !c.base && (u.collection[c.id] || 0) < maxCopiesOf(c));   // v3.28 강화 카드는 합쳐서만
    if (pool.length) { const weights = pool.map(c => 9 - c.lv); let r = Math.random() * weights.reduce((a, b) => a + b, 0); for (let i = 0; i < pool.length; i++) { r -= weights[i]; if (r <= 0) { reward = pool[i].id; break; } } reward = reward || pool[0].id; Store.grantCard(u, reward); }
  }
  Store.save();
  g._reward = reward;
  return reward;
}

/* ---------- 덱 조정실 ---------- */
/* v3.0 덱 조정실
   - 넣기: 카드 더블클릭(덱에 없으면 가득, 가득이면 모두 빼기, v3.57.0) · + 단추 1장 · 카드 아래 마름모를 누르면 그 장수로 맞춤 · 덱 칸으로 끌어다 놓기. 한 번 누르기 = 큰 카드 고정
   - 빼기: 오른쪽 누르기(우클릭) · 덱 목록의 − 또는 줄 누르기 · 덱 줄을 보유 카드 쪽으로 끌어다 놓기
   - 덱 장수(RULES.deckSize, 지금 50) 규칙: 위 띠의 계기판. 그보다 많이 넣으려 하면 경보(붉은 띠 · 흔들림 · 소리). 정확히 그 장수일 때만 저장 단추가 켜진다
   - 덱 초안(Store.draft): 고치는 중인 덱은 저장 전에도 남는다. 상점에서 산 카드도 이 초안에 들어온다(js/shop.js)
   - 배경: v3.10.7부터 타이틀 그림(img/title/title_art.jpg) 한 장을 멈춘 채 깐다(css/title-art.css .ed-art). 예전의 운명의 감실(js/scenes.js)은 쓰지 않는다 */
/* v3.10.8 카드 보관함 종류 거르기: 한 줄에 하나만 켜진다. 공격 · 방어 · 공용 · 계략은 '마법' 칸에 붙은 작은 칸.
   예전에는 종류(전체 · 유닛 · 마법 · 아이템)와 마법 종류(모든 마법 · 공격 …)가 따로 켜져서, 유닛을 켠 채 공격을 누르면 0장이 나왔다 */
const POOL_TYPES = [["all", "전체"], ["unit", "유닛"], ["spell", "마법"], ["item", "아이템"], ["upgrade", "업그레이드"]];   // v3.28 업그레이드 = 강화 카드(js/upgrades.js)
const SPELL_KINDS = [["atk", "공격", "내 공격 턴에만"], ["def", "방어", "내 방어 턴에만"], ["any", "공용", "어느 턴에든"], ["hand", "계략", "칸 없이 바로 발동"]];
/* 보관함 묶음 제목 (여러 종류가 함께 보일 때) */
const POOL_SECS = { unit: ["유닛", ""], atk: ["공격 마법", "내 공격 턴 · 뒷면으로 칸에"], def: ["방어 마법", "내 방어 턴 · 뒷면으로 칸에"], any: ["공용 마법", "어느 턴이든 · 뒷면으로 칸에"], hand: ["계략 마법", "칸 없이 내는 즉시 발동"], item: ["아이템", ""] };
function poolTypeMatch(c, type, kind) {
  if (type === "upgrade") return !!c.base;
  if (type === "unit") return c.type === "unit";
  if (type === "item") return c.type === "item";
  if (type === "spell") return c.type !== "unit" && c.type !== "item" && (kind === "all" || c.type === kind);
  return true;
}
function poolMatch(c, E) {
  if (!poolTypeMatch(c, E.type, E.kind)) return false;
  if (E.lv && c.lv !== E.lv) return false;
  if (E.q && !c.name.includes(E.q)) return false;
  return true;
}
const kindOf = c => c.type === "unit" ? "unit" : c.type === "item" ? "item" : "spell";
/* v3.12.1 덱 점수(DECK_GRADE_PT · cardScore · deckScore)는 v3.24.4에 js/grades.js로 옮겼다(컴퓨터 맞춤 덱 js/aideck.js와 함께 쓴다).
   덱 평가(S~D)는 그 단체 기본 덱 점수에 견준 비율이다(기본 덱 = B 한가운데). 나눈 법은 docs/GRADES.md */
const DECK_TIERS = [[1.25, "S"], [1.12, "A"], [0.95, "B"], [0.8, "C"], [0, "D"]];
/* 40칸 계기판: 칸마다 유닛(금) · 마법(보라) · 아이템(황동) 색, 10칸마다 마디. 넘친 칸은 붉게 */
function deckGaugeHTML(cards) {
  const ids = sortDeckCards(Object.keys(cards).filter(k => cards[k] > 0)), seq = [];
  for (const id of ids) for (let i = 0; i < cards[id]; i++) seq.push(kindOf(CARDS[id]));
  const N = RULES.deckSize, n = seq.length, cells = [];
  for (let i = 0; i < Math.max(N, n); i++) cells.push(`<i class="g-cell ${i < n ? "k-" + seq[i] : ""}${i >= N ? " over" : ""}${i % 10 === 9 && i < N - 1 ? " notch" : ""}"></i>`);
  return `<div class="g-cells" style="--n:${Math.max(N, n)}">${cells.join("")}</div>`;
}
function showEditor(f, focusId) {
  let u = Store.user();
  if (!Store.ownsGroup(u, f)) { toast("보유하지 않은 덱입니다.", "warn"); return; }
  App.screen = "editor"; Bg.set("calm"); Bg.freeze(); Bg.cv.style.opacity = 0; if (typeof Titans !== "undefined") Titans.mode("off");   /* v3.10.7 움직이는 하늘 · 세 존재 · 감실 장면 대신 타이틀 그림 한 장(컴퓨터 자원) */
  const all = Store.allCards(u);
  const fromStore = () => { const d = Store.draft(u, f) || Store.deck(u, f); return { cards: Object.assign({}, d.cards), name: d.name || Store.deck(u, f).name }; };
  const st = fromStore();
  const E = { f, cards: st.cards, name: st.name, type: "all", kind: "all", lv: 0, grade: "", q: "", hideOut: false, own: "have", scope: lobbyCompact() && !focusId ? "deck" : "pool", dType: "all", dKind: "all", dGrade: "" };
  const dirty = () => !!Store.draft(u, f);
  const persist = () => Store.setDraft(u, f, E.cards, E.name);
  const F = GROUPS[f];
  const freshN = () => cardsOfGroup(f).filter(c => u.fresh && u.fresh[c.id]).length;
  const boughtN = () => cardsOfGroup(f).filter(c => (u.collection[c.id] || 0) > 0).length;
  const ownChips = () => (all
    ? [["have", "모든 카드"], ["bought", `상점에서 산 카드 ${boughtN()}`], ["fresh", `새로 산 카드 ${freshN()}`]]
    : [["have", "가진 카드"], ["fresh", `새로 산 카드 ${freshN()}`], ["every", "모든 카드 (못 가진 것도)"]])
    .map(([k, l]) => `<button class="chip${E.own === k ? " on" : ""}${k === "fresh" && freshN() ? " has-new" : ""}" data-own="${k}">${l}</button>`).join("");
  $("#app").innerHTML = `<section class="screen screen-editor">
    <div class="ed-art" aria-hidden="true"></div>
    ${headerHTML("덱 조정실")}
    <div class="ed-bar fac-${F.faction}" style="--gc:${F.color}">
      <div class="ed-name rq" style="--gc:${F.color}"><i class="rq-plate" aria-hidden="true"></i>${groupEmblem(f)}<label class="sr" for="ed-name">덱 이름</label><input id="ed-name" maxlength="24" value="${esc(E.name)}"></div>
      <div class="ed-gauge" id="ed-gauge" role="status" aria-live="polite"></div>
      <div class="ed-btns">
        <button class="btn ghost" id="ed-back">대기실로</button>
        <button class="btn" id="ed-revert" title="초안을 버리고 마지막으로 저장한 덱으로 되돌립니다">되돌리기</button>
        <button class="btn ghost" id="ed-starter" title="이 단체의 기본 덱 ${RULES.deckSize}장으로 바꿉니다 (저장해야 반영)">기본 덱</button>
        ${typeof DeckCode !== "undefined" ? '<button class="btn ghost" id="ed-code" title="덱 코드 — 지금 덱을 글로 복사하거나, 받은 덱 코드로 꾸밉니다">덱 코드</button>' : ""}
        <button class="btn primary ed-save" id="ed-save">저장</button>
        <button class="btn primary alt" id="ed-play">이 덱으로 대전</button>
      </div>
    </div>
    <div class="editor">
      <section class="ed-deck" id="ed-drop">
        <h3 class="panel-title">운명의 서 <span id="ed-deck-n"></span></h3>
        <div class="ed-alarm" id="ed-alarm" hidden></div>
        <div id="ed-mix" class="ed-mix"></div>
        <div id="ed-curve" class="ed-curve" aria-label="레벨별 장수"></div>
        <div id="ed-deck-list" class="deck-list"></div>
        <div class="ed-deck-foot"><span class="muted small">− 단추로 1장 · 가득이면 더블클릭으로 모두 · 오른쪽으로 끌어내도 뺍니다</span><button class="btn xs ghost" id="ed-clear" title="덱을 모두 비웁니다 (저장 전에는 되돌리기로 돌아옵니다)">비우기</button></div>
      </section>
      <section class="ed-pool" id="ed-pool-panel">
        <div class="pool-head"><h3 class="panel-title">${all ? "카드 보관함" : "보유 카드"} <small>${F.name}의 유닛·마법·아이템만 넣을 수 있습니다</small></h3>
          <input id="ed-q" class="ed-q" placeholder="이름 검색" aria-label="카드 이름 검색"></div>
        <div class="chips" id="ed-own">${ownChips()}<span class="sep"></span><button class="chip ghost" data-goshop="1" title="이 단체의 카드를 상점에서 삽니다">상점에서 사기 →</button></div>
        <div class="ed-filts">
          <div class="ed-filt ed-filt-pool" id="ed-filt-pool">
            <div class="edf-head"><button type="button" class="edf-tab" data-scope="pool">카드 보관함</button><small>가진 카드 전체</small></div>
            <div class="dv-kinds ed-kinds" id="ed-filter" role="group" aria-label="카드 종류로 거르기"></div>
            <div class="chips dv-grades ed-grades" id="ed-grades" role="group" aria-label="등급으로 거르기"></div>
            <div class="chips" id="ed-filter2">
              <button class="chip on" data-lv="0">모든 레벨</button>${[1, 2, 3, 4, 5, 6, 7, 8].map(l => `<button class="chip" data-lv="${l}">Lv${l}</button>`).join("")}
              <span class="sep"></span>
              <label class="chip tog"><input type="checkbox" id="ed-hideout"> 남은 카드만</label>
            </div>
          </div>
          <div class="ed-filt ed-filt-deck" id="ed-filt-deck">
            <div class="edf-head"><button type="button" class="edf-tab" data-scope="deck">내 덱</button><small>운명의 서에 든 카드만</small></div>
            <div class="ed-score" id="ed-score" role="status" aria-live="polite"></div>
            <div class="dv-kinds ed-kinds" id="ed-dfilter" role="group" aria-label="내 덱 카드 종류로 거르기"></div>
            <div class="chips dv-grades ed-grades" id="ed-dgrades" role="group" aria-label="내 덱 카드 등급으로 거르기"></div>
          </div>
        </div>
        <p class="ed-help"><span><kbd>누르기</kbd> 크게 보기 · 끌어서 옮김</span><span><kbd>더블클릭</kbd> 없으면 가득 · 가득이면 모두 빼기</span><span><kbd>우클릭</kbd> 1장 빼기</span><span><b>◆</b> 마름모로 장수 맞추기</span><span>끌어서 왼쪽 서에 놓기</span><span><b>⌕</b> 크게 보기</span></p>
        <div id="ed-pool" class="pool-grid"></div>
      </section>
    </div>
  </section>`;
  const root = $(".screen-editor");
  bindHeader(root);
  bindPreview($("#ed-deck-list"), { pin: true, hover: false });   // 2026-11-15 마우스를 올려서는 크게 보이지 않고 누를 때만(레벨 · 능력 · 클래스 말풍선은 그대로). 뜬 큰 카드는 끌어서 옮긴다
  bindPreview($("#ed-pool"), { pin: true, hover: false });   // v3.55.5 보관함 카드도 마우스를 올리면 크게 (덱이 가득 차 넣을 수 없어도). v3.57.0 한 번 누르면 큰 카드가 고정

  let lastN = -1;
  const draw = () => {
    u = Store.user();
    const n = countMap(E.cards), N = RULES.deckSize, isDirty = dirty(), valid = n === N;
    const status = n > N ? { c: "bad", t: `${n - N}장 초과 — 빼야 저장할 수 있습니다` } : n < N ? { c: "need", t: `${N - n}장 더 넣어야 저장할 수 있습니다` } : isDirty ? { c: "ready", t: `${N}장 완성 — 저장할 수 있습니다` } : { c: "ok", t: "저장됨 · 출전 준비 완료" };
    $("#ed-gauge").className = `ed-gauge st-${status.c}`;
    $("#ed-gauge").innerHTML = `<div class="g-num"><b>${n}</b><span>/ ${N}</span></div><div class="g-body">${deckGaugeHTML(E.cards)}<em class="g-msg">${status.t}</em></div>`;
    $("#ed-deck-n").textContent = `${n} / ${N}`;
    const save = $("#ed-save");
    save.disabled = !valid || !isDirty;
    save.innerHTML = !valid ? `저장 <small>${n < N ? N - n + "장 부족" : n - N + "장 초과"}</small>` : isDirty ? "저장" : "저장됨";
    save.title = !valid ? `덱은 정확히 ${N}장이어야 저장할 수 있습니다 (지금 ${n}장)` : isDirty ? "덱을 저장합니다 (Ctrl+S)" : "바뀐 것이 없습니다";
    save.classList.toggle("save-ready", valid && isDirty);   // 2026-11-17 예전 "ready"는 전장 준비 완료(.ready)의 여백이 붙어 띠가 흔들렸다
    const canPlayNow = !isDirty && Store.deckPlayable(u, f);
    $("#ed-play").disabled = !canPlayNow;
    $("#ed-play").title = canPlayNow ? "" : `${N}장을 채우고 저장해야 게임에 들어갈 수 있습니다.`;
    $("#ed-revert").disabled = !isDirty;
    $("#ed-clear").disabled = !n;
    const ids = sortDeckCards(Object.keys(E.cards).filter(k => E.cards[k] > 0));
    const by = t => ids.filter(id => t(CARDS[id])).reduce((s, id) => s + E.cards[id], 0);
    $("#ed-mix").innerHTML = `<span class="k-unit">유닛 <b>${by(c => c.type === "unit")}</b></span><span class="k-spell">마법 <b>${by(c => c.type !== "unit" && c.type !== "item")}</b></span><span class="k-item">아이템 <b>${by(c => c.type === "item")}</b></span>`;
    const lvN = [1, 2, 3, 4, 5, 6, 7, 8].map(l => by(c => c.lv === l)), lvMax = Math.max(4, ...lvN);
    $("#ed-curve").innerHTML = lvN.map((k, i) => `<button class="cv-col${E.lv === i + 1 ? " on" : ""}" data-lv="${i + 1}" title="레벨 ${i + 1} · ${k}장 (누르면 보유 카드를 이 레벨로 거름)"><span class="cv-candle" style="--h:${(k / lvMax * 100).toFixed(0)}%">${k ? '<i class="cv-flame"></i>' : ""}</span><b>${k || ""}</b><small>${i + 1}</small></button>`).join("");
    $("#ed-deck-list").innerHTML = ids.map(id => {
      const c = CARDS[id];
      const sub = c.type === "unit" ? `${c.a}/${c.d}/${c.h}${c.up ? " ◆" + c.up : ""}` : c.type === "item" ? "아이템" : TYPES[c.type].name;
      const canAdd = (E.cards[id] || 0) < Math.min(maxCopiesOf(id), Store.ownedCount(u, id)) && !(typeof uniqueBlock === "function" && uniqueBlock(E.cards, id));
      return `<div class="dl-row k-${kindOf(c)} ${c.faction ? "fac-" + c.faction : "fac-item"}" data-card="${id}" draggable="true" style="--el:${ELEMENTS[c.el].color}">
        <button class="dl-main" data-face="${id}" title="누르기: 크게 보기 고정 · 더블클릭: 덱에 가득이면 모두 빼기 · 우클릭: 1장 빼기"><span class="dl-lv">${c.lv}</span><span class="dl-name">${esc(c.name)}</span><span class="dl-type">${sub}</span></button>
        <span class="dl-ctl"><button class="dl-b" data-rm="${id}" aria-label="${esc(c.name)} 1장 빼기">−</button><span class="dl-n">×${E.cards[id]}</span><button class="dl-b" data-add="${id}" ${canAdd ? "" : "disabled"} aria-label="${esc(c.name)} 1장 넣기">+</button></span></div>`;
    }).join("") || '<p class="empty">운명의 서가 비어 있습니다.<br>오른쪽 카드를 더블클릭하거나 끌어 오세요.</p>';
    const order = { unit: 0, atk: 1, def: 2, any: 3, hand: 4, item: 5 };
    /* v3.10.8 종류 칸의 수: 종류를 뺀 다른 거르기(보유 · 레벨 · 검색 · 남은 카드 · 등급)를 거친 카드 중 그 종류의 수 = 누르면 보일 장수 */
    const pre = cardsOfGroup(f).filter(c => poolMatch(c, { type: "all", kind: "all", lv: E.lv, q: E.q }))
      .filter(c => (E.type === "upgrade" && c.base) || E.own === "every" ? true : E.own === "bought" ? (u.collection[c.id] || 0) > 0 : E.own === "fresh" ? !!(u.fresh && u.fresh[c.id]) : Store.ownedCount(u, c.id) > 0)
      .filter(c => !E.hideOut || Store.ownedCount(u, c.id) - (E.cards[c.id] || 0) > 0);
    /* v3.12.1 종류 · 등급 줄 그리기 (카드 보관함과 내 덱이 같은 모양을 쓴다).
       cnt = 장수 셈법(보관함은 종 수, 내 덱은 덱에 든 장수), pkA · grA = 누르기 속성, unit = 제목의 단위 */
    const filterRows = (list, cnt, S, kindSel, gradeSel, pkA, grA, unit) => {
      const sum = arr => arr.reduce((s, c) => s + cnt(c), 0);
      const base = list.filter(c => poolTypeMatch(c, S.type, S.kind));
      const preG = list.filter(c => !S.grade || gradeOf(c) === S.grade);
      const btn = (t, k, label, tip, cls) => { const n = sum(preG.filter(c => poolTypeMatch(c, t, k || "all"))), on = S.type === t && (t !== "spell" || S.kind === (k || "all"));
        return `<button type="button" class="dv-k ${cls}${on ? " on" : ""}" data-${pkA}="${t}${k ? ":" + k : ""}" aria-pressed="${on}" ${n || on ? "" : "disabled"} title="${tip}"><span>${label}</span><b>${n}</b></button>`; };
      $(kindSel).innerHTML = `<span class="dv-gl">종류</span>`
        + btn("all", "", "전체", "모든 종류", "k-all") + btn("unit", "", "유닛", "유닛만 보기", "k-unit")
        + `<span class="ed-spell-grp${S.type === "spell" ? " on" : ""}">${btn("spell", "", "마법", "모든 마법 보기", "k-spell")}<span class="ed-sub">${SPELL_KINDS.map(([k, l, tip]) => btn("spell", k, l, `${l} 마법만 보기 — ${tip}`, "k-" + k)).join("")}</span></span>`
        + btn("item", "", "아이템", "아이템만 보기", "k-item")
        + btn("upgrade", "", "업그레이드", "강화 카드 — 같은 카드 3장을 합쳐 만든다 (못 가진 것도 보임)", "k-upgrade");
      /* v3.7.6 등급 칸: 다른 거르기를 다 거친 카드 안의 등급과 그 수. 고른 등급이 사라지면 '모든 등급'으로 */
      const gN = {}; for (const c of base) { const g = gradeOf(c); gN[g] = (gN[g] || 0) + cnt(c); }
      if (S.grade && !gN[S.grade]) S.grade = "";
      $(gradeSel).innerHTML = `<span class="dv-gl">등급</span><button type="button" class="dv-g g-all${S.grade ? "" : " on"}" data-${grA}="" aria-pressed="${!S.grade}"><span>모든 등급</span><b>${sum(base)}</b></button>`
        + GRADE_IDS.filter(g => gN[g]).map(g => { const G = GRADES[g], on = S.grade === g;
          return `<button type="button" class="dv-g grade-${g}${on ? " on" : ""}" data-${grA}="${g}" style="--gr:${G.color}" aria-pressed="${on}" title="${G.name} (${G.en}) ${gN[g]}${unit}만 보기"><span>${G.name}</span><b>${gN[g]}</b></button>`; }).join("");
      return base.filter(c => !S.grade || gradeOf(c) === S.grade);
    };
    const PS = { type: E.type, kind: E.kind, grade: E.grade };
    const poolSel = filterRows(pre, () => 1, PS, "#ed-filter", "#ed-grades", "pk", "gr", "종");
    E.grade = PS.grade;
    /* v3.12.1 내 덱 거르기: 덱에 든 카드만 (검색은 함께 적용, 레벨 · 보유 · 남은 카드는 쓰지 않는다). 수는 덱에 든 장수 */
    const deckList = ids.map(id => CARDS[id]).filter(c => c && (!E.q || c.name.includes(E.q)));
    const DS = { type: E.dType, kind: E.dKind, grade: E.dGrade };
    const deckSel = filterRows(deckList, c => E.cards[c.id] || 0, DS, "#ed-dfilter", "#ed-dgrades", "dpk", "dgr", "장");
    E.dGrade = DS.grade;
    {
      const full = deckScore(E.cards).n === N;
      $("#ed-score").innerHTML = deckScoreHTML(E.cards, f);
      $("#ed-score").title = `카드 한 장 점수 = 등급 점수 + 레벨\n등급 점수: ${GRADE_IDS.map(g => GRADES[g].name + " " + DECK_GRADE_PT[g]).join(" · ")}\n평가: 기본 덱 대비 S 125%↑ · A 112%↑ · B 95%↑ · C 80%↑ · D 그 아래${full ? "" : "\n(${N}장이 안 되면 지금 평균으로 ${N}장을 채웠다고 보고 평가)"}`;
    }
    $("#ed-filt-pool").classList.toggle("active", E.scope === "pool");
    $("#ed-filt-deck").classList.toggle("active", E.scope === "deck");
    $$(".edf-tab", root).forEach(b => b.setAttribute("aria-pressed", b.dataset.scope === E.scope));
    $("#ed-pool-panel").classList.toggle("scope-deck", E.scope === "deck");
    const pool = (E.scope === "deck" ? deckSel : poolSel)
      .sort((a, b) => order[a.type] - order[b.type] || a.lv - b.lv || GRADES[gradeOf(a)].rank - GRADES[gradeOf(b)].rank || a.id.localeCompare(b.id));   /* 같은 레벨은 등급 순 — ID는 등급이 바뀐 카드(성광의 검 등)에서 어긋난다 */
    /* v3.10.8 여러 종류가 함께 보이면 종류마다 제목 줄을 넣는다 (유닛 → 공격 → 방어 → 공용 → 계략 → 아이템). 내 덱에서는 장수 */
    const secN = {}; for (const c of pool) secN[c.type] = (secN[c.type] || 0) + (E.scope === "deck" ? E.cards[c.id] || 0 : 1);
    const showSec = Object.keys(secN).length > 1;
    /* v3.57.1 종류마다 묶음 상자(.pool-grp, --n = 그 묶음 카드 수). 몇 장뿐인 묶음은 옆으로 나란히 붙고, 많은 묶음은 한 줄을 다 쓴다(css/realm.css) */
    const tileN = {}; for (const c of pool) tileN[c.type] = (tileN[c.type] || 0) + 1;
    $("#ed-pool").classList.toggle("pool-grouped", showSec);
    let lastSec = "";
    $("#ed-pool").innerHTML = pool.map(c => {
      let head = "";
      if (showSec && c.type !== lastSec) { const [t, sub] = POOL_SECS[c.type] || [c.type, ""];
        head = `${lastSec ? "</div></section>" : ""}<section class="pool-grp k-${c.type}" style="--n:${tileN[c.type]}"><div class="pool-sec k-${c.type}"><span class="ps-name">${t}</span><b>${secN[c.type]}</b>${sub ? `<small>${sub}</small>` : ""}</div><div class="pg-cards">`;
        lastSec = c.type; }
      return head + poolCardHTML(c);
    }).join("") + (showSec && pool.length ? "</div></section>" : "") ||`<p class="empty">${E.scope === "deck" ? (countMap(E.cards) ? "내 덱에 이 조건의 카드가 없습니다." : "운명의 서가 비어 있습니다. 카드 보관함에서 카드를 넣으세요.") : E.own === "fresh" ? "새로 산 카드가 없습니다. 상점에서 카드를 사면 여기 NEW로 나옵니다." : E.own === "bought" ? "상점에서 산 이 단체의 카드가 없습니다." : "조건에 맞는 카드가 없습니다."}</p>`;
    function poolCardHTML(c) {
      const own = Store.ownedCount(u, c.id), inDeck = E.cards[c.id] || 0, cap = Math.min(maxCopiesOf(c), own), left = own - inDeck;
      const bought = u.collection[c.id] || 0, fresh = u.fresh && u.fresh[c.id];
      if (!own) return `<div class="pool-card locked" data-pc="${c.id}">
        <div class="pc-face" aria-label="${esc(c.name)} (가지고 있지 않음)">${cardHTML(c, { size: "md", brief: true })}<span class="pc-lock">가지고 있지 않음</span></div>
        <button class="btn xs gold pc-shop" data-goshop="${c.id}">상점에서 사기</button></div>`;
      const pips = Array.from({ length: maxCopiesOf(c) }, (_, k) => `<button class="pip${k < inDeck ? " on" : ""}${k >= cap ? " no" : ""}" data-set="${c.id}" data-k="${k + 1}" ${k >= cap ? "disabled" : ""} aria-label="덱에 ${k + 1}장으로"></button>`).join("");
      return `<div class="pool-card${left <= 0 ? " out" : ""}${inDeck ? " in-deck" : ""}${fresh ? " fresh" : ""}" data-pc="${c.id}">
        <button class="pc-face" data-face="${c.id}" draggable="true" title="누르기: 크게 보기 고정 · 더블클릭: 덱에 없으면 가득 넣기, 가득이면 모두 빼기 · 우클릭: 1장 빼기" aria-label="${esc(c.name)} 크게 보기">${cardHTML(c, { size: "md", brief: true })}${inDeck ? `<span class="pc-badge">${inDeck}</span>` : ""}${fresh ? '<span class="pc-new">NEW</span>' : ""}${typeof Forge !== "undefined" ? Forge.badgeHTML(c, u) : ""}</button>
        <button class="pc-zoom" data-show="${c.id}" aria-label="${esc(c.name)} 크게 보기" title="크게 보기">⌕</button>
        <div class="pc-ctrl">
          <button class="pc-btn pc-minus" data-rm="${c.id}" ${inDeck ? "" : "disabled"} aria-label="${esc(c.name)} 덱에서 1장 빼기">−</button>
          <span class="pc-pips" role="group" aria-label="덱에 ${inDeck}장">${pips}</span>
          <button class="pc-btn pc-plus" data-add="${c.id}" ${left <= 0 || inDeck >= cap ? "disabled" : ""} aria-label="${esc(c.name)} 덱에 1장 넣기">+</button>
        </div>
        <span class="pc-meta">${all ? (bought ? `상점에서 산 것 <b>${bought}</b>` : "관리자 카드") : `남음 <b>${Math.max(0, left)}</b> · 보유 ${bought}`}</span></div>`;
    }
    $("#ed-own").innerHTML = ownChips() + '<span class="sep"></span><button class="chip ghost" data-goshop="1" title="이 단체의 카드를 상점에서 삽니다">상점에서 사기 →</button>' + (typeof Forge !== "undefined" && !all ? `<button class="chip ghost fg-open" data-fuse="" data-fuse-g="${f}" title="같은 카드 3장 합치기 — 일반 → 강화 · 고급 → 레어 뽑기">${fuseIcon("up")} 합성소</button>` : "");
    if (typeof fitBriefs === "function") fitBriefs($("#ed-pool"));   // 2026-11-15 긴 마법 문구만 글자를 줄여 글 상자에 넣는다
    if (typeof Scenes !== "undefined") Scenes.editorState(n, lvN);
    if (lastN !== -1 && n === N && lastN !== N) { $("#ed-gauge").classList.add("complete"); if (typeof FEEL !== "undefined") FEEL.play("deck_full", .55); }
    lastN = n;
  };
  /* 경보: 덱 장수(RULES.deckSize)를 넘게 넣으려 할 때 등 */
  let alarmT = 0;
  const alarm = (msg, kind) => {
    const a = $("#ed-alarm"); a.hidden = false; a.className = "ed-alarm " + (kind || "bad");   // .out(서서히 사라짐)도 여기서 떨어진다
    a.innerHTML = `<i class="al-ico" aria-hidden="true">!</i><span>${msg}</span>`;
    a.classList.remove("ring"); void a.offsetWidth; a.classList.add("ring");
    const g = $("#ed-gauge"); g.classList.remove("shake"); void g.offsetWidth; g.classList.add("shake");
    if (typeof FEEL !== "undefined") FEEL.play("deny", .9);
    clearTimeout(alarmT); alarmT = setTimeout(() => { a.classList.add("out"); alarmT = setTimeout(() => { a.hidden = true; }, 450); }, 2200);   // 잠깐 보이고 사라진다(css/scenes.css .ed-alarm.out)
  };
  const tile = id => $(`.pool-card[data-pc="${id}"]`, root);
  const row = id => $(`.dl-row[data-card="${id}"]`, root);
  /* 넣은 카드가 서(덱 목록)로 날아간다 */
  const fly = id => {
    if (Bg.reduced) return;
    const t = tile(id), src = t && t.querySelector(".pc-face .card"), dst = row(id);
    if (!src || !dst) { if (dst) { dst.classList.remove("flash"); void dst.offsetWidth; dst.classList.add("flash"); } return; }
    const a = src.getBoundingClientRect(), b = dst.getBoundingClientRect();
    const w = document.createElement("div"); w.className = "ed-fly"; w.style.left = a.left + "px"; w.style.top = a.top + "px";
    const cl = src.cloneNode(true); w.setAttribute("aria-hidden", "true");
    for (const el of [cl, ...cl.querySelectorAll("[data-card],[data-tip],[title]")]) { el.removeAttribute("data-card"); el.removeAttribute("data-tip"); el.removeAttribute("title"); }   // 2026-11-15 날아가는 사본은 크게 보기 · 말풍선을 띄우지 않는다
    w.appendChild(cl); document.body.appendChild(w);
    const s0 = a.width / (cl.getBoundingClientRect().width || a.width);
    const dx = b.left + b.width * .5 - (a.left + a.width / 2), dy = b.top + b.height / 2 - (a.top + a.height / 2);
    w.animate([
      { transform: `translate(0,0) scale(${s0})`, opacity: 1, filter: "brightness(1.2)" },
      { transform: `translate(${dx * .45}px,${dy * .45 - 60}px) scale(${s0 * .7}) rotate(-6deg)`, opacity: 1, offset: .45 },
      { transform: `translate(${dx}px,${dy}px) scale(${s0 * .16}) rotate(4deg)`, opacity: 0, filter: "brightness(2.2)" }
    ], { duration: 520, easing: "cubic-bezier(.4,.1,.3,1)" }).onfinish = () => { w.remove(); dst.classList.remove("flash"); void dst.offsetWidth; dst.classList.add("flash"); };
  };
  const setCount = (id, k, silent) => {
    const c = CARDS[id], inDeck = E.cards[id] || 0, own = Store.ownedCount(u, id), cap = Math.min(maxCopiesOf(c), own);
    k = Math.max(0, k);
    if (k > inDeck) {
      if (inDeck >= own) { alarm(all ? "이 카드는 더 넣을 수 없습니다." : `덱 밖에 남은 「${esc(c.name)}」가 없습니다. 상점에서 더 사세요.`, "warn"); return false; }
      if (inDeck >= maxCopiesOf(c)) { alarm(maxCopiesOf(c) < RULES.maxCopies ? `「${esc(c.name)}」는 덱에 ${maxCopiesOf(c)}장만 넣을 수 있습니다.` : `같은 카드는 ${RULES.maxCopies}장까지입니다.`, "warn"); return false; }
      { const ub = typeof uniqueBlock === "function" ? uniqueBlock(E.cards, id) : null; if (ub) { alarm(ub + " 다른 유니크를 빼고 넣으세요.", "warn"); return false; } }   // v3.31
      const room = RULES.deckSize - countMap(E.cards);
      if (room <= 0) { alarm(`<b>덱이 가득 찼습니다 (${RULES.deckSize} / ${RULES.deckSize})</b> — ${RULES.deckSize}장을 넘길 수 없습니다. 다른 카드를 빼고 넣으세요.`); return false; }
      const want = k;
      k = Math.min(k, cap, inDeck + room);
      if (want > k && inDeck + room < want && !silent) setTimeout(() => alarm(`${RULES.deckSize}장까지만 넣었습니다. 더 넣으려면 다른 카드를 빼세요.`), 0);
    }
    if (k === inDeck) return false;
    if (k) E.cards[id] = k; else delete E.cards[id];
    if (k > inDeck && u.fresh && u.fresh[id]) { delete u.fresh[id]; }
    persist(); draw();
    if (k > inDeck) { fly(id); if (typeof FEEL !== "undefined") FEEL.play("deck_add", .3); }   // 2026-11-15 .5 → .3 (파일도 낮고 부드럽게 다시 다듬음)
    else if (typeof FEEL !== "undefined") FEEL.play("deck_remove", .5);
    return true;
  };
  const addCard = (id, n) => setCount(id, (E.cards[id] || 0) + (n || 1));
  const rmCard = id => setCount(id, (E.cards[id] || 0) - 1);
  const fillCard = id => setCount(id, Math.min(maxCopiesOf(id), Store.ownedCount(u, id)));
  // 크게 보기 창에서도 넣고 뺄 수 있다
  const showPoolCard = async id => {
    const own = Store.ownedCount(u, id), inDeck = E.cards[id] || 0, left = own - inDeck;
    const btns = [];
    if (inDeck) btns.push({ label: "− 1장 빼기", value: "rm" });
    if (left > 0) btns.push({ label: "+ 1장 넣기", value: "add", cls: "primary" });
    if (left > 1 && inDeck < maxCopiesOf(id)) btns.push({ label: "가득 넣기", value: "fill" });
    const ub = typeof Upgrade !== "undefined" ? Upgrade.button(id) : null; if (ub) btns.push(ub);   // v3.28 업그레이드(원래 카드 · 강화 카드 어느 쪽에서든)
    btns.push({ label: "닫기", value: null });
    const v = await showCardModal(CARDS[id], btns, `덱 <b>${inDeck}</b>장 · 남음 <b>${left}</b> · 보유 ${all ? "모두" : own}${typeof Upgrade !== "undefined" && Upgrade.kindOf(id) ? "<br>" + Upgrade.note(id) : ""}`);
    if (v === "upgrade") { const r = await Upgrade.run(id); if (r && r.ok) { u = Store.user(); draw(); } return; }   // v3.52 합성소(강화 · 레어)
    if (v === "rm") rmCard(id); else if (v === "add") addCard(id); else if (v === "fill") fillCard(id);
  };
  const goShop = id => { SHOP.node = f; SHOP.open[GROUPS[f].faction] = true; showShop(); if (id && id !== "1") setTimeout(() => shopCardModal(id), 60); };
  root.addEventListener("forge:done", () => { u = Store.user(); draw(); });   // v3.52 표식 · 합성소 단추로 연 합성소가 닫힘
  root.addEventListener("click", e => {
    const gs = e.target.closest("[data-goshop]"); if (gs) { goShop(gs.dataset.goshop); return; }
    const show = e.target.closest("[data-show]"); if (show) { showPoolCard(show.dataset.show); return; }
    const set = e.target.closest("[data-set]");
    if (set) { const k = +set.dataset.k, cur = E.cards[set.dataset.set] || 0; setCount(set.dataset.set, k === cur ? k - 1 : k); return; }
    const rm = e.target.closest("[data-rm]"); if (rm) { rmCard(rm.dataset.rm); return; }
    const add = e.target.closest("[data-add]"); if (add) { if (e.shiftKey) fillCard(add.dataset.add); else addCard(add.dataset.add); return; }
    const top = () => { const pg = $("#ed-pool"); if (pg) pg.scrollTop = 0;
      const pp = $(".ed-pool", root); if (pp && root.classList.contains("ed-flow") && pp.getBoundingClientRect().top < 0) pp.scrollIntoView({ block: "start" }); };   // 페이지째 스크롤할 때는 카드 칸 맨 위로
    /* v3.12.1 카드 보관함 쪽 거르기를 누르면 보관함을, 내 덱 쪽을 누르면 내 덱만 보인다 */
    const sc = e.target.closest("[data-scope]");
    if (sc) { E.scope = sc.dataset.scope; top(); draw(); return; }
    const own = e.target.closest("[data-own]");
    if (own) { E.own = own.dataset.own; E.scope = "pool"; draw(); return; }
    const gr = e.target.closest("[data-gr]");
    if (gr) { E.grade = E.scope === "pool" && E.grade === gr.dataset.gr ? "" : gr.dataset.gr; E.scope = "pool"; draw(); return; }
    const pk = e.target.closest("[data-pk]");
    if (pk) { const [t, k] = pk.dataset.pk.split(":"); const again = E.scope === "pool" && t === "spell" && k && E.type === "spell" && E.kind === k;
      E.type = t; E.kind = t === "spell" && k && !again ? k : "all"; E.scope = "pool"; top(); draw(); return; }
    const dgr = e.target.closest("[data-dgr]");
    if (dgr) { E.dGrade = E.scope === "deck" && E.dGrade === dgr.dataset.dgr ? "" : dgr.dataset.dgr; E.scope = "deck"; top(); draw(); return; }
    const dpk = e.target.closest("[data-dpk]");
    if (dpk) { const [t, k] = dpk.dataset.dpk.split(":"); const again = E.scope === "deck" && t === "spell" && k && E.dType === "spell" && E.dKind === k;
      E.dType = t; E.dKind = t === "spell" && k && !again ? k : "all"; E.scope = "deck"; top(); draw(); return; }
    const chip = (attr, key, conv) => { const b = e.target.closest(`[data-${attr}]`); if (!b) return false; E.scope = "pool"; E[key] = conv(b.dataset[attr]); if (b.classList.contains("cv-col") && E[key] && E[key] === +$(`#ed-filter2 .chip.on`, root).dataset.lv) E[key] = 0; $$(`#ed-filter [data-${attr}], #ed-filter2 [data-${attr}]`, root).forEach(x => x.classList.toggle("on", x.dataset[attr] == E[key])); draw(); return true; };
    if (chip("lv", "lv", Number)) return;
  });
  /* v3.57.0 더블클릭 = 덱에 한 장도 없으면 가득 넣기(같은 카드 최대 · 가진 만큼), 가득 찼으면 모두 빼기. 그 사이 장수면 아무 일 없음(+ · − 단추로).
     한 번 누르기는 큰 카드 고정(js/view.js CardPreview pin) */
  root.addEventListener("dblclick", e => {
    const t = e.target.closest(".pc-face[data-face], .dl-main[data-face]"); if (!t) return;
    const id = t.dataset.face; if (!CARDS[id]) return;
    e.preventDefault(); const sel = getSelection && getSelection(); if (sel && sel.removeAllRanges) sel.removeAllRanges();
    const inDeck = E.cards[id] || 0, cap = Math.min(maxCopiesOf(id), Store.ownedCount(u, id));
    if (!inDeck) fillCard(id); else if (inDeck >= cap) setCount(id, 0);
  });
  // 우클릭 = 1장 빼기 (보유 카드 · 덱 줄)
  root.addEventListener("contextmenu", e => {
    const t = e.target.closest(".pool-card[data-pc], .dl-row[data-card]"); if (!t || !$(".editor", root).contains(t)) return;
    e.preventDefault(); rmCard(t.dataset.pc || t.dataset.card);
  });
  // 끌어다 놓기: 보유 카드 → 운명의 서 = 넣기, 서의 줄 → 보유 카드 쪽 = 빼기
  root.addEventListener("dragstart", e => {
    const face = e.target.closest(".pc-face[data-face]"), r = e.target.closest(".dl-row[data-card]");
    if (face) { e.dataTransfer.setData("text/plain", "add:" + face.dataset.face); e.dataTransfer.effectAllowed = "copy"; root.classList.add("dragging-add"); }
    else if (r) { e.dataTransfer.setData("text/plain", "rm:" + r.dataset.card); e.dataTransfer.effectAllowed = "move"; root.classList.add("dragging-rm"); }
  });
  root.addEventListener("dragend", () => { root.classList.remove("dragging-add", "dragging-rm"); $$(".drop-on", root).forEach(x => x.classList.remove("drop-on")); });
  for (const [sel, kind] of [["#ed-drop", "add"], ["#ed-pool-panel", "rm"]]) {
    const z = $(sel, root);
    z.addEventListener("dragover", e => { if (root.classList.contains("dragging-" + kind)) { e.preventDefault(); z.classList.add("drop-on"); } });
    z.addEventListener("dragleave", e => { if (!z.contains(e.relatedTarget)) z.classList.remove("drop-on"); });
    z.addEventListener("drop", e => {
      e.preventDefault(); z.classList.remove("drop-on");
      const [k, id] = (e.dataTransfer.getData("text/plain") || "").split(":");
      if (k === kind && CARDS[id]) { if (k === "add") addCard(id); else rmCard(id); }
    });
  }
  // 덱 조정실은 1.5배로 보인다(css zoom). 덱 목록과 보유 카드 칸이 화면 높이에 맞게 스크롤되도록 높이를 잰다
  const fit = () => {
    const ed = $(".editor", root); if (!ed || !ed.isConnected) { removeEventListener("resize", fit); return; }
    const z = parseFloat(getComputedStyle(ed).zoom) || 1;
    const top = ed.getBoundingClientRect().top;
    const fitH = (innerHeight - top - (lobbyCompact() ? 8 : 14)) / z - (lobbyCompact() ? 14 : 32);
    /* 2026-11-15 작은 PC 화면(맞춘 패널 높이가 700 아래): 패널을 화면에 가두면 카드 칸이 몇백 px뿐이라, 페이지째 스크롤한다(ed-flow).
       보유 카드 칸은 카드 수만큼 길게 흐르고, 왼쪽 운명의 서는 화면 높이로 위에 붙어 따라온다(css/style.css) */
    const flow = !lobbyCompact() && fitH < 700;
    root.classList.toggle("ed-flow", flow);
    const tb = $(".topbar", root), tbH = flow && tb ? tb.getBoundingClientRect().height : 0;   // 위 메뉴 띠(sticky) 아래에 붙인다
    if (flow) ed.style.setProperty("--edtop", (tbH + 8) / z + "px");
    ed.style.setProperty("--avail", (flow ? (innerHeight - tbH - 16) / z : Math.max(lobbyCompact() ? 240 : 320, fitH)) + "px");   /* v3.32.2 폰 · 앱은 아래 여백을 줄인다 */
  };
  addEventListener("resize", fit); fit();
  const onKey = e => {
    if (!root.isConnected) { removeEventListener("keydown", onKey); return; }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") { e.preventDefault(); $("#ed-save").click(); }
  };
  addEventListener("keydown", onKey);
  $("#ed-hideout").addEventListener("change", e => { E.hideOut = e.target.checked; E.scope = "pool"; draw(); });
  $("#ed-q").addEventListener("input", e => { E.q = e.target.value.trim(); draw(); });
  $("#ed-name").addEventListener("input", e => { E.name = e.target.value; persist(); draw(); });
  $("#ed-save").addEventListener("click", () => {
    const n = countMap(E.cards);
    if (n !== RULES.deckSize) { alarm(n < RULES.deckSize ? `덱은 정확히 ${RULES.deckSize}장이어야 저장할 수 있습니다. <b>${RULES.deckSize - n}장</b>이 더 필요합니다.` : `<b>${n - RULES.deckSize}장 초과</b> — ${RULES.deckSize}장으로 줄여야 저장할 수 있습니다.`); return; }
    const r = Store.saveDeck(u, f, E.cards, E.name);
    if (!r.ok) { alarm(esc(r.msg)); return; }
    E.name = Store.deck(u, f).name; $("#ed-name").value = E.name;
    toast("덱을 저장했습니다. 이제 이 덱으로 대전할 수 있습니다.", "good");
    if (typeof FEEL !== "undefined") FEEL.play("deck_save", .8);
    if (typeof Scenes !== "undefined") Scenes.seal();
    draw();
  });
  $("#ed-revert").addEventListener("click", () => { Store.clearDraft(u, f); const d = Store.deck(u, f); E.cards = Object.assign({}, d.cards); E.name = d.name; $("#ed-name").value = E.name; draw(); toast("마지막으로 저장한 덱으로 되돌렸습니다."); });
  $("#ed-clear").addEventListener("click", async () => {
    if (!(await modal(`<h3>운명의 서 비우기</h3><p>덱의 카드 ${countMap(E.cards)}장을 모두 뺍니다. 저장하기 전에는 <b>되돌리기</b>로 돌아올 수 있습니다.</p>`, [{ label: "취소", value: false }, { label: "비우기", value: true, cls: "danger" }]))) return;
    E.cards = {}; persist(); draw();
  });
  $("#ed-starter").addEventListener("click", () => { const d = Store.starter(f); const own = {}; for (const id in d.cards) own[id] = Math.min(d.cards[id], Store.ownedCount(u, id)); E.cards = own; E.name = d.name; $("#ed-name").value = E.name; persist(); draw(); toast("기본 덱을 불러왔습니다. 저장해야 반영됩니다."); });
  { const dcb = $("#ed-code"); if (dcb) dcb.addEventListener("click", () => DeckCode.dialog(u, f, E.cards, cards => { E.cards = cards; persist(); draw(); })); }   // v3.46 덱 코드 (js/deckcode.js)
  $("#ed-back").addEventListener("click", () => { if (dirty()) toast("고치던 덱은 초안으로 남아 있습니다. 다시 오면 이어서 고칠 수 있습니다."); showLobby(); });
  $("#ed-play").addEventListener("click", async () => {
    if (dirty() || !Store.deckPlayable(u, f)) { alarm(`${RULES.deckSize}장을 채우고 저장해야 게임에 들어갈 수 있습니다.`, "warn"); return; }
    const v = await modal(`<h3>대전 방식</h3><p>저장된 「${esc(Store.deck(u, f).name)}」로 출전합니다.</p>`, [{ label: "취소", value: null }, { label: "온라인 대전", value: "pvp" }, ...(PILGRIM.open ? [{ label: "순례", value: "pil" }] : []), { label: "컴퓨터와 대전", value: "ai" }]   /* 2026-11-15 네 단추 모두 같은 모양 */);
    if (v === "ai") startVsAI(f); else if (v === "pvp") startPvP(f);
    else if (v === "pil" && typeof showPilgrim === "function") { App.lobbyGroup = f; showPilgrim(f); }   // v3.34 순례도 덱 조정실에서 바로
  });
  // 다른 탭에서 상점으로 카드를 사면(같은 브라우저 저장소) 여기에도 바로 들어온다
  App.refresh = () => {
    if (App.screen !== "editor" || !root.isConnected) return;
    u = Store.user(); if (!u) return;
    const d = fromStore(); E.cards = d.cards; if (document.activeElement !== $("#ed-name")) { E.name = d.name; $("#ed-name").value = E.name; }
    draw();
  };
  draw();
  if (focusId && CARDS[focusId]) {
    if (!tile(focusId)) { E.own = all ? "have" : "every"; draw(); }
    const t = tile(focusId);
    if (t) { t.scrollIntoView({ block: "center", behavior: "smooth" }); t.classList.add("focus"); setTimeout(() => t.classList.remove("focus"), 2400); }
  }
}
function sortObj(o) { const r = {}; Object.keys(o).filter(k => o[k] > 0).sort().forEach(k => r[k] = o[k]); return r; }

/* ---------- 관리자 보관소 ---------- */
function showAdmin(tab) {
  const u = Store.user(); if (!u || !u.admin) return showLobby();
  App.screen = "admin"; Bg.set("calm");
  tab = tab || "B1";
  const users = Object.values(Store.data.users).filter(x => !x.admin);
  const sec = (title, sub, cards) => `<div class="vault-group"><h4>${title} <small>${sub}</small></h4><div class="vault-cards">${cards.map(c => cardHTML(c, { size: "md" })).join("")}</div></div>`;
  let body = "";
  if (GROUPS[tab]) {
    const G = GROUPS[tab], cs = cardsOfGroup(tab);
    const sp = cs.filter(c => c.type !== "unit" && c.type !== "item").sort((a, b) => a.lv - b.lv);
    const deck = STARTER_DECKS[tab], deckIds = sortDeckCards(Object.keys(deck));
    body = `<section class="vault-fac fac-${G.faction}" style="--gc:${G.color}"><h3>${groupEmblem(tab)}<span>${G.name}</span><small>${G.en} · ${FACTIONS[G.faction].name} · ${G.role}</small><button class="btn sm" data-edit="${tab}">${G.name} 덱 조정실</button></h3>
      <p class="muted small vault-blurb">${G.blurb} 카드 ${cs.length}종: 유닛 40 · 마법 ${sp.length} · 아이템 ${cs.filter(c => c.type === "item").length}</p>
      ${sec("기본 덱", `${RULES.deckSize}장 · 컴퓨터끼리 대전시켜 다듬은 덱 (${deckIds.map(id => deck[id]).reduce((a, b) => a + b, 0)}장)`, deckIds.map(id => CARDS[id]))}
      ${sec("유닛", "40장 · 코인 카드 시뮬레이터", cs.filter(c => c.type === "unit"))}
      ${sec("마법", `${sp.length}장 · 마법 카드 시뮬레이터 v0.3 잣대`, sp)}
      ${sec("아이템", `${cs.filter(c => c.type === "item").length}장 · 아이템 카드 시뮬레이터 잣대`, cs.filter(c => c.type === "item"))}
    </section>`;
  } else if (tab === "notice") {
    /* 2026-12-01 공지 쓰기 · 고치기(사용자): 대기실 채팅창 머리 · 대전의 예전 전투 기록 자리에 뜬다. 저장은 서버 데이터(server/lobby.js db.notices) */
    const on = typeof LobbyChat !== "undefined" && LobbyChat.on();
    body = `<div class="users adm-notice">
      <h3 class="panel-title">공지 <small>대기실 채팅창 위 · 대전 화면에 뜹니다 · 여러 개면 돌아가며 · 한 공지에 여러 줄(4줄 · 300자까지) · 8개까지</small></h3>
      ${on ? `<div class="an-list" id="an-list"></div>
      <div class="an-btns"><button type="button" class="btn sm" id="an-add">+ 공지 더하기</button><button type="button" class="btn sm primary" id="an-save">저장</button><span class="an-state muted small" id="an-state"></span></div>
      <h4 class="an-pv-h">미리 보기</h4>${typeof Notice !== "undefined" ? Notice.html("ntc-admin") : ""}`
      : `<p class="empty">공지는 서버(ETHERION 서버)로 연 게임에서 씁니다. 지금은 서버에 연결되어 있지 않습니다.</p>`}
    </div>`;
  } else {
    body = `<div class="users">${users.length ? `<table class="utable"><thead><tr><th>모험가</th><th>시작 단체</th>${GROUP_IDS.map(g => `<th>${GROUPS[g].name}</th>`).join("")}<th>보유 카드</th><th>레벨</th><th>전적</th><th></th></tr></thead><tbody>
        ${users.map(x => `<tr><td><b>${esc(x.id)}</b></td><td>${GROUPS[x.group] ? GROUPS[x.group].name : "-"}</td>
          ${GROUP_IDS.map(g => `<td><button class="btn xs ${x.owned[g] ? "on" : ""}" data-u="${esc(x.id)}" data-tog="${g}" ${x.group === g ? "disabled" : ""}>${x.owned[g] ? "보유" : "미보유"}</button></td>`).join("")}
          <td>${countMap(x.collection)}장</td><td>${typeof LEVEL !== "undefined" ? "Lv " + Store.level(x) : "-"}</td><td>${x.stats.w}승 ${x.stats.l}패</td>
          <td><button class="btn xs" data-u="${esc(x.id)}" data-all="1">모든 카드 지급</button></td></tr>`).join("")}
        </tbody></table>` : '<p class="empty">아직 등록된 모험가가 없습니다. 로그아웃한 뒤 "새 모험가"로 등록하면 여기에 나타납니다.</p>'}
        <p class="note">${typeof Net !== "undefined" && Net.on ? "서버에 등록된 모든 모험가입니다. 지급 · 회수는 서버에 바로 반영됩니다." : "이 목록은 이 브라우저에 저장된 계정입니다. 서버(ETHERION 서버.bat)로 열면 서버의 전체 계정을 관리합니다."}</p></div>`;
  }
  const tabs = GROUP_IDS.map(g => [g, `${GROUPS[g].name} (${cardsOfGroup(g).length})`, GROUPS[g].faction]).concat([["users", `모험가 관리 (${users.length})`, ""], ["notice", "공지", ""]]);
  $("#app").innerHTML = `<section class="screen screen-admin">
    ${headerHTML("관리자 보관소")}
    <div class="admin">
      <div class="tabs">${tabs.map(([k, l, fa]) => `<button class="tab ${tab === k ? "on" : ""}${fa ? " fac-" + fa : ""}" data-tab="${k}">${l}</button>`).join("")}</div>
      ${tab === "users" || tab === "notice" ? body : `<div class="vault">${body}</div>`}
    </div>
  </section>`;
  const root = $(".screen-admin");
  bindHeader(root);
  $$(".tab", root).forEach(b => b.addEventListener("click", () => showAdmin(b.dataset.tab)));
  if (tab === "notice") { bindNoticeAdmin(root); return; }
  if (tab !== "users") {
    bindPreview(root);
    root.addEventListener("click", e => { const b = e.target.closest("[data-edit]"); if (b) showEditor(b.dataset.edit); });
  } else {
    root.addEventListener("click", e => {
      const b = e.target.closest("[data-u]"); if (!b) return;
      const x = Store.data.users[b.dataset.u]; if (!x) return;
      if (b.dataset.tog) { const g = b.dataset.tog; if (x.owned[g]) Store.revokeGroup(x, g); else Store.grantGroup(x, g); toast(`${x.id}: ${GROUPS[g].name} 덱 ${x.owned[g] ? "지급" : "회수"}`); }
      if (b.dataset.all) { Store.grantAllCards(x); toast(`${x.id}: 보유 단체의 모든 카드를 ${RULES.maxCopies}장씩 지급`); }
      showAdmin("users");
    });
  }
}

/* 관리자 보관소 "공지" 탭: 공지마다 글 상자 하나(줄바꿈 = 공지 안의 줄), 빼기 · 차례 바꾸기, 저장하면 서버에 */
async function bindNoticeAdmin(root) {
  const listEl = $("#an-list", root); if (!listEl) return;
  const st = $("#an-state", root), pv = $(".ntc-admin", root);
  let rows = [];
  const say = (t, cls) => { st.textContent = t; st.className = "an-state small " + (cls || "muted"); };
  /* 미리 보기는 저장 전 글로 굴린다(다른 화면의 공지는 저장해야 바뀐다) */
  const preview = () => {
    if (!pv) return;
    const txt = rows.map(r => r.trim()).filter(Boolean);
    pv._ntcI = Math.min(pv._ntcI || 0, Math.max(0, txt.length - 1));
    Notice.mount(pv, txt.map((text, i) => ({ id: "pv" + i, text })));
  };
  const paint = () => {
    listEl.innerHTML = rows.map((t, i) => `<div class="an-row"><span class="an-no">${i + 1}</span><textarea rows="2" maxlength="300" data-i="${i}" aria-label="공지 ${i + 1}" data-i18n-skip>${esc(t)}</textarea>
      <span class="an-ops"><button type="button" class="btn xs" data-up="${i}" ${i ? "" : "disabled"} aria-label="위로">▲</button><button type="button" class="btn xs" data-dn="${i}" ${i < rows.length - 1 ? "" : "disabled"} aria-label="아래로">▼</button><button type="button" class="btn xs" data-del="${i}">빼기</button></span></div>`).join("")
      || '<p class="muted small">공지가 없습니다. "+ 공지 더하기"를 누르세요.</p>';
    $("#an-add", root).disabled = rows.length >= 8;
    preview();
  };
  say("불러오는 중…");
  await LobbyChat.fetchNotices();
  rows = Notice.list.map(x => x.text);
  say(rows.length ? `저장된 공지 ${rows.length}개` : "저장된 공지가 없습니다.");
  paint();
  listEl.addEventListener("input", e => { const t = e.target.closest("textarea[data-i]"); if (!t) return; rows[+t.dataset.i] = t.value; say("저장하지 않은 변경이 있습니다.", "warn"); clearTimeout(listEl._pv); listEl._pv = setTimeout(preview, 250); });
  listEl.addEventListener("click", e => {
    const b = e.target.closest("button"); if (!b) return;
    const sw = (i, j) => { [rows[i], rows[j]] = [rows[j], rows[i]]; };
    if (b.dataset.del != null) rows.splice(+b.dataset.del, 1);
    else if (b.dataset.up != null) sw(+b.dataset.up, +b.dataset.up - 1);
    else if (b.dataset.dn != null) sw(+b.dataset.dn, +b.dataset.dn + 1);
    else return;
    say("저장하지 않은 변경이 있습니다.", "warn"); paint();
  });
  $("#an-add", root).addEventListener("click", () => { if (rows.length >= 8) return; rows.push(""); paint(); const ts = $$("textarea", listEl); if (ts.length) ts[ts.length - 1].focus(); });
  $("#an-save", root).addEventListener("click", async () => {
    const b = $("#an-save", root); b.disabled = true; say("저장하는 중…");
    const r = await LobbyChat.saveNotices(rows.map(t => t.trim()).filter(Boolean));
    b.disabled = false;
    if (!r || !r.ok) { say((r && r.msg) || "저장하지 못했습니다.", "bad"); return; }
    rows = Notice.list.map(x => x.text); paint();
    say(`저장했습니다 · 공지 ${rows.length}개`, "good"); toast("공지를 저장했습니다.", "good");
  });
}

/* ---------- 시작 ---------- */
function boot() {
  Store.load();
  Store.ensureOpen();
  applyFont();
  // 카드 그림(img/cards/<카드ID>.png)이 있는지 한 번 확인해 두고, 확인이 끝나면 지금 화면을 다시 그린다
  Art.probe(Object.keys(CARDS), () => { if (Art.ok.size) { if (typeof render === "function" && G) render(); } });
  Bg.init();
  ChatNet.connect();
  /* v3.0 상점과 덱 조정실을 다른 탭에 띄워도 같은 저장소를 쓴다: 한쪽에서 사거나 고치면 다른 쪽이 바로 다시 그린다 */
  addEventListener("storage", e => { if (e.key !== STORE_KEY) return; Store.load(); if (typeof App.refresh === "function") App.refresh(); });
  /* 2026-12-01 뒤로가기 · 새로 고침으로 떠났다 돌아오면 하던 판으로(js/resume.js): 컴퓨터 판은 바로, 온라인은 서버에 내 방이 있으면 방으로 */
  if (typeof Resume !== "undefined" && Resume.boot()) return;
  showTitle();
  if (typeof Resume !== "undefined") Resume.online();
}
document.addEventListener("DOMContentLoaded", boot);
