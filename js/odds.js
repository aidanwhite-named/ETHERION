/* ETHERION — 확률 보기 (2026-12-01, 사용자)
   무작위로 무언가를 주는 곳의 확률을 한 창에 모아 보여 준다. 유료 판매를 붙일 때 "게임 안 확률 공개"의 자리로 미리 만들어 둔 것.
   - 숫자는 글에 쓰지 않고 게임 상수에서 읽는다(룰북 RB_TABLES · ECON.pachinko · ECON.lucky · PILGRIM · ORB · REWARD). 상수를 바꾸면 이 창도 따라 바뀐다.
   - 섹션: pachinko(수레바퀴 · 문양 맞추기) · lucky(판 끝 행운) · pilgrim(성로 순례 — PILGRIM.open일 때만) · fuse(승화).
   - 단추: 대기실 수레바퀴(js/pachinko.js) · 전장 문양 맞추기(js/minigames.js) · 순례 화면 · 첫 승 뽑기(js/pilgrim.js) · 룰북 "확률 정보".
     어디서든 Odds.show("pachinko") 처럼 열고, 고른 섹션이 맨 위에 펼쳐진다.
   - 새 확률(뽑기 · 보상)을 만들면 여기 섹션에 더하고 node tools/odds/test.js 를 돌린다. */
"use strict";

const Odds = (() => {
  const P = p => rbP(p), N = v => rbN(v), chip = g => rbChip(g);
  const tbl = (cols, rows) => `<div class="rb-tbl"><table class="mn-table rb-data od-tbl"><thead><tr>${cols.map(c => `<th>${c}</th>`).join("")}</tr></thead><tbody>${rows.map(r => `<tr>${r.map(c => `<td>${c}</td>`).join("")}</tr>`).join("")}</tbody></table></div>`;
  const rb = name => { const T = RB_TABLES[name] && RB_TABLES[name](); return T ? tbl(T.cols, T.rows) : ""; };
  const grades = () => (typeof GRADE_IDS !== "undefined" ? GRADE_IDS : Object.keys(GRADES));

  /* 파친코 카드 당첨에서 고르는 카드 — economy.js pachinkoRoll과 같은 셈(아직 최대 장수만큼 갖지 않은 카드, 다 가졌으면 모든 카드) */
  function pachPool(u) {
    let pool = CARD_LIST.filter(c => !c.base && (!u || (u.collection[c.id] || 0) < maxCopiesOf(c)));
    if (!pool.length) pool = CARD_LIST.filter(c => !c.base);
    return pool;
  }
  /* 등급마다 { n: 카드 수, share: 카드 당첨 안에서의 비율 } */
  function poolByGrade(pool) {
    const out = {};
    for (const c of pool) { const g = gradeOf(c); (out[g] = out[g] || { n: 0 }).n++; }
    for (const g in out) out[g].share = out[g].n / pool.length;
    return out;
  }

  const SECTIONS = {
    pachinko: {
      t: "크로네아의 수레바퀴 · 문양 맞추기",
      html(u) {
        const E = ECON.pachinko, pool = pachPool(u), by = poolByGrade(pool);
        const rows = grades().filter(g => by[g]).map(g => [chip(g), by[g].n + "종", P(by[g].share), P(E.card.p * by[g].share)]);
        const mine = u && !(Store.allCards && Store.allCards(u));
        return `<p>대기실 수레바퀴와 전장의 문양 맞추기는 <b>같은 확률</b>입니다. 한 번 돌릴 때마다 아래 가운데 하나가 나옵니다.</p>
          ${rb("pachinko")}
          <h4>카드 1장이 나올 때</h4>
          <p>카드는 ${mine ? "<b>내가 아직 최대 장수만큼 갖지 않은</b> " : ""}모든 카드(강화 카드 빼고) ${N(pool.length)}종 가운데 한 장을 <b>똑같은 확률</b>로 고릅니다 — 한 종마다 한 번 돌릴 때 ${P(E.card.p / pool.length)}. 그래서 등급마다 나오는 정도는 그 등급의 카드 수에 따릅니다.${mine ? " 카드를 모을수록 고르는 카드가 줄어 아래 값이 조금씩 바뀝니다." : ""}</p>
          ${tbl(["등급", "카드", "카드 당첨 중", "한 번 돌릴 때"], rows)}
          ${typeof ORB !== "undefined" ? `<h4>${esc(ORB.name)}</h4><p>위 결과와 따로, 돌릴 때마다 <b>${P(ORB.p)}</b> 확률로 ${esc(ORB.name)} 1개를 함께 얻습니다(하루 ${ORB.daily}개까지, 서버에 로그인한 모험가만).</p>` : ""}
          ${typeof REWARD !== "undefined" ? `<p class="muted small">전장 문양 맞추기는 라운드마다 한 번이고, 작은 게임으로 받은 조각이 하루 ${N(REWARD.arcadeDaily)}에 이르면 그날은 꽝만 나옵니다. 대기실 수레바퀴는 대전 한 판마다 표 1장.</p>` : ""}`;
      }
    },
    lucky: {
      t: "판 끝의 행운",
      html() {
        const L = ECON.lucky, G = PILGRIM.gamble;
        const rows = Object.keys(G).map(g => [chip(g), P(G[g]), P(L.card * G[g])]);
        return `<p>대전이 끝날 때마다(이기든 지든) 한 번 굴립니다.</p>
          ${tbl(["결과", "확률"], [["카드 1장", P(L.card)], [N(L.gold.gold) + " 조각", P(L.gold.p)], ["없음", P(1 - L.card - L.gold.p)]])}
          <h4>카드가 나올 때의 등급</h4>
          ${tbl(["등급", "등급 확률", "한 판에"], rows)}
          <p class="muted small">그 등급 안에서는 가진 깃발의 카드 가운데 아직 최대 장수만큼 갖지 않은 카드를 똑같은 확률로 고릅니다. 이미 다 가진 카드면 그 카드의 상점 값만큼 조각을 받습니다. 스페셜은 나오지 않습니다.</p>`;
      }
    },
    pilgrim: {
      t: "성로 순례",
      open: () => typeof PILGRIM !== "undefined" && !!PILGRIM.open,
      html() {
        return `<h4>오늘의 첫 승 · 카드 뽑기</h4>
          <p>첫 승 보상을 조각 대신 걸면 카드 한 장을 받습니다(꽝 없음).</p>
          ${rb("pilGamble")}
          <p class="muted small">그 등급 안에서는 가진 깃발의 카드 가운데 아직 최대 장수만큼 갖지 않은 카드를 똑같은 확률로 고릅니다. 이미 다 가진 카드면 그 카드의 상점 값만큼 조각을 받습니다. 스페셜은 나오지 않습니다.</p>
          <h4>한 주 이정표</h4>
          ${rb("pilSteps")}
          <p class="muted small">"카드 1장 — 등급 확률"로 적힌 이정표는 위와 같은 방법으로 그 등급의 카드를 고릅니다.</p>`;
      }
    },
    fuse: {
      t: "승화 (고급 3장 → 레어)",
      html() {
        return `<p>같은 고급 카드 ${typeof RARE_FUSE !== "undefined" ? RARE_FUSE.cost : 3}장을 바치면 같은 깃발의 레어 카드 한 장이 나옵니다. 낮은 레벨의 레어가 더 잘 나옵니다.</p>
          ${rb("fuseLevels")}
          ${typeof ORB !== "undefined" ? `<p>${esc(ORB.name)}을 함께 넣으면 좋은 레어만 나오고, <b>${P(ORB.unique)}</b> 확률로 유니크가 나옵니다.</p>` : ""}
          <p class="muted small">카드 한 장마다의 정확한 확률은 내가 가진 카드에 따라 달라서, 합성소의 「확률 보기」에서 그때그때 보여 줍니다.</p>`;
      }
    }
  };
  const ORDER = ["pachinko", "lucky", "pilgrim", "fuse"];
  const live = () => ORDER.filter(k => !SECTIONS[k].open || SECTIONS[k].open());

  function sectionHTML(k, u, opened) {
    let body = "";
    try { body = SECTIONS[k].html(u); } catch (e) { body = `<p class="muted">확률표를 읽지 못했습니다.</p>`; }
    return `<details class="od-sec" data-od="${k}"${opened ? " open" : ""}><summary>${esc(SECTIONS[k].t)}</summary><div class="od-body">${body}</div></details>`;
  }
  /* 창의 HTML. focus 섹션을 맨 위에 펼치고, 나머지는 접어서 아래에 */
  function html(focus) {
    const u = Store.user(), ks = live();
    if (focus && ks.includes(focus)) ks.splice(ks.indexOf(focus), 1), ks.unshift(focus);
    return `<h3>확률 정보</h3>
      <p class="muted small od-lead">무작위로 무언가를 얻는 곳의 확률입니다. 값은 게임이 실제로 쓰는 수에서 바로 읽어 옵니다.</p>
      <div class="od-list">${ks.map((k, i) => sectionHTML(k, u, i === 0 || !focus)).join("")}</div>`;
  }
  function show(focus) { return modal(html(focus), [{ label: "닫기", value: null, cls: "primary" }], { cls: "od-modal" }); }
  /* 다른 화면에 붙이는 작은 단추 — data-odds를 누르면 아래 문서 클릭 한 곳이 받는다 */
  const btn = (k, cls) => `<button type="button" class="od-btn ${cls || ""}" data-odds="${k}" title="확률 보기">확률 보기</button>`;
  if (typeof document !== "undefined") document.addEventListener("click", e => {
    const b = e.target.closest && e.target.closest("[data-odds]"); if (!b) return;
    e.preventDefault(); e.stopPropagation(); show(b.dataset.odds);
  }, true);
  return { SECTIONS, ORDER, live, html, show, btn, pachPool, poolByGrade };
})();
