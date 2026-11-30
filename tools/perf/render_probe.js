/* 2026-11-30 전투 다시 그리기(render) 무게 재기 — 브라우저 콘솔(또는 자동 도구)에서 게임 페이지에 붙여 쓴다.
   RenderProbe.start(): AI끼리 판을 열고 render() · 그 안의 단계별 시간 · 긴 작업(50ms+)을 모은다.
   RenderProbe.report(): 수 종류별 평균 · 최대 render 시간, 단계별 합계, 긴 작업 수 */
(function () {
  const P = {}, R = [], LT = [];
  let inR = 0, on = false;
  const add = (k, d) => { const a = P[k] || (P[k] = { n: 0, ms: 0 }); a.n++; a.ms += d; };
  const wrapG = n => { const f = window[n]; if (typeof f !== "function") return; window[n] = function () { const t = performance.now(); try { return f.apply(this, arguments); } finally { if (inR) add(n, performance.now() - t); } }; };
  const wrapM = (o, on_, m) => { if (!o || typeof o[m] !== "function") return; const f = o[m]; o[m] = function () { const t = performance.now(); try { return f.apply(this, arguments); } finally { if (inR) add(on_ + "." + m, performance.now() - t); } }; };
  function hook() {
    if (on) return; on = true;
    ["capture", "syncBoxVars", "placeLog", "placeFocus", "placeCry", "fitNameIds", "syncZoom", "flipAll", "syncHov", "combatFx", "shieldCoinFx", "fieldRowHTML", "handHTML"].forEach(wrapG);
    wrapM(PATCH, "PATCH", "apply"); wrapM(PATCH, "PATCH", "fit");
    if (typeof Arcade !== "undefined") { wrapM(Arcade, "Arcade", "mount"); wrapM(Arcade, "Arcade", "place"); }
    const rd = window.render;
    window.render = function () {
      inR++; const t = performance.now(), sw = PATCH.stat.swapped;
      try { return rd.apply(this, arguments); }
      finally { inR--; const f = G && G.fx; R.push({ d: performance.now() - t, sw: PATCH.stat.swapped - sw, k: G && G.phase === "combat" && f ? Object.keys(f).filter(x => !["dying", "dur", "imp", "chain"].includes(x)).join(",") || "-" : (G ? G.phase : "") }); }
    };
    try { new PerformanceObserver(l => l.getEntries().forEach(e => LT.push(Math.round(e.duration)))).observe({ type: "longtask" }); } catch (e) {}
  }
  window.RenderProbe = {
    start(a = 2, b = 5) {
      hook();
      const S = STARTER_DECKS, gs = Object.keys(S);
      startMatch({ mode: "ai", p0: { name: "A", group: gs[a], cards: S[gs[a]], isAI: true }, p1: { name: "B", group: gs[b], cards: S[gs[b]], isAI: true } });
      setTimeout(() => document.querySelectorAll(".modal-wrap").forEach(m => m.style.display = "none"), 1500);
    },
    report() {
      const by = {};
      for (const r of R) { const a = by[r.k] || (by[r.k] = { n: 0, ms: 0, max: 0, sw: 0 }); a.n++; a.ms += r.d; a.max = Math.max(a.max, r.d); a.sw += r.sw; }
      const tot = R.reduce((s, r) => s + r.d, 0);
      return {
        renders: R.length, avg: +(tot / (R.length || 1)).toFixed(1), over50: R.filter(r => r.d > 50).length,
        byStep: Object.entries(by).map(([k, a]) => `${k}: n${a.n} avg${(a.ms / a.n).toFixed(0)} max${a.max.toFixed(0)} swap${(a.sw / a.n).toFixed(1)}`),
        parts: Object.entries(P).map(([k, a]) => [k, a.ms]).sort((x, y) => y[1] - x[1]).slice(0, 10).map(([k, ms]) => `${k} ${(ms / (R.length || 1)).toFixed(1)}`),
        longtasks: LT.length, longMax: Math.max(0, ...LT),
        patch: PATCH.stat,   // skipped = 읽지 않고 그대로 둔 꼬리표 조각(PATCH.cut)
        warm: typeof WARM !== "undefined" ? { jobs: WARM.stat.jobs, ms: Math.round(WARM.stat.ms), left: WARM.q.length } : null   // 쉬는 틈에 미리 그려 둔 카드
      };
    },
    reset() { R.length = 0; LT.length = 0; for (const k in P) delete P[k]; }
  };
})();
