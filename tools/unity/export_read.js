/* ETHERION → Unity 읽을거리 내보내기 (6단계 Task 11)   node tools/unity/export_read.js [--check]
   서버와 같은 규칙 문맥(server/rules.js)에 js/manual.js · js/rulebook.js · js/chronicle.js를 더 읽어, 웹판이 그리는 HTML을 그대로 돌려
   unity/Assets/Etherion/Resources/reading.json 을 만든다(git에 넣는다 · 손으로 고치지 않는다):
     manual     매뉴얼 장 [{ id, t, en, blocks }]
     rulebook   룰북 섹션 [{ id, t, en, sum, blocks }]
     chronicle  연대기 { chapters: [{ id, n, en, t, blocks, eighth? }], sealed: [{ id, n, en, tease }] }
   blocks 한 줄의 꼴(Unity BookScreen이 그린다):
     { h, lv }  소제목 · { p, k }  문단(k = lead · note · tip · cap · muted, 없으면 보통) · { rows: [[머리, 글, 색?]] }  표
     { li: [...], ol }  목록 · { quote, who }  인용 · { fig: [...] }  그림 대신 글 줄(전장 칸 그림 등)
   글은 TMP 서식(<b> · <i> · <color> · <size>)으로. 숫자는 게임 상수에서 읽은 그대로라, 상수 · 글을 바꾸면 이걸 다시 돌린다.
   js 파일은 고치지 않는다 — 장 목록이 닫힌 함수 안에 있어서 읽을 때 글자만 바꿔(const CH = → 밖으로 내놓기) 꺼낸다.
   + Resources/i18n/rulebook_<en|ja|zh>.json: 룰북 섹션 [{ id, blocks }] — 웹 번역기를 켜고 그린 본문(웹 rbFill이 줄을 통째로 번역)
   --check: 쓰지 않고, 지금 파일과 다르면 종료 코드 1 */
"use strict";
const fs = require("fs"), path = require("path"), vm = require("vm");
const ROOT = path.join(__dirname, "../..");
const OUT = path.join(ROOT, "unity/Assets/Etherion/Resources/reading.json");
const R = require(path.join(ROOT, "server/rules.js")).load();
const run = code => vm.runInContext(code, R.ctx, { filename: "export_read" });
run("var cardHTML = typeof cardHTML === 'function' ? cardHTML : (() => '');");   // 실제 카드 그림은 Unity가 따로 그린다
run("var esc = typeof esc === 'function' ? esc : (s => String(s).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;'));");
function load(f, patch) {
  let src = fs.readFileSync(path.join(ROOT, f), "utf8");
  for (const [a, b] of patch || []) { if (!src.includes(a)) throw new Error(f + ": 바꿀 글을 찾지 못함 — " + a); src = src.replace(a, b); }
  vm.runInContext(src, R.ctx, { filename: f });
}
load("js/rulebook.js");
run("if (typeof PILGRIM !== 'undefined') PILGRIM.open = false");   // Unity판은 순례를 닫아 둔다(대기실 둘러보기 글이 load 때 정해짐)
load("js/manual.js", [["  const CH = [", "  const CH = globalThis.__MN_CH = ["], ["  const TOUR = [", "  const TOUR = globalThis.__MN_TOUR = ["], ["  const PAGES = [", "  const PAGES = globalThis.__MN_PAGES = ["]]);
load("js/intro.js", [["  const SCENES = [", "  const SCENES = globalThis.__IN_SC = ["]]);
load("js/chronicle.js", [["  const CH = [", "  const CH = globalThis.__CR_CH = ["], ["  const SEALED = [", "  const SEALED = globalThis.__CR_SEALED = ["]]);
run("globalThis.__DOC0 = typeof document !== 'undefined' ? document : undefined; document = { documentElement: { classList: { contains: () => false } }, addEventListener: () => {}, readyState: 'complete', getElementById: () => null };");
run("var localStorage = { getItem: () => null, setItem: () => {} }");
load("js/kailan.js", [["  function worldHTML() {", "  globalThis.__KL = { st: () => st, world: () => worldHTML(), legend: () => legendHTML(), EL, COL, KIND, RING, GROUP_CITY, colorOf };\n  function worldHTML() {"]]);
run("document = globalThis.__DOC0");
run("if (typeof PILGRIM !== 'undefined') PILGRIM.open = false");

/* ---------- 작은 HTML 읽개 ---------- */
const VOID = new Set(["br", "img", "input", "hr", "meta", "link", "wbr"]);
function parse(html) {
  const root = { tag: "#root", attrs: {}, kids: [] }, stack = [root];
  const re = /<!--[\s\S]*?-->|<\/([a-zA-Z0-9]+)\s*>|<([a-zA-Z0-9]+)((?:\s+[^\s=>\/]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s>]+))?)*)\s*(\/?)>|([^<]+)|</g;
  let m;
  while ((m = re.exec(html))) {
    const top = stack[stack.length - 1];
    if (m[0].startsWith("<!--")) continue;
    if (m[1]) {
      const t = m[1].toLowerCase();
      for (let i = stack.length - 1; i > 0; i--) if (stack[i].tag === t) { stack.length = i; break; }
    } else if (m[2]) {
      const t = m[2].toLowerCase(), attrs = {};
      for (const a of (m[3] || "").matchAll(/([^\s=]+)(?:\s*=\s*("([^"]*)"|'([^']*)'|([^\s>]+)))?/g)) attrs[a[1].toLowerCase()] = a[3] ?? a[4] ?? a[5] ?? "";
      const n = { tag: t, attrs, kids: [] };
      top.kids.push(n);
      if (!VOID.has(t) && !m[4]) stack.push(n);
    } else if (m[5] != null) top.kids.push({ text: m[5] });
    else top.kids.push({ text: m[0] });
  }
  return root;
}
const ent = s => s.replace(/&nbsp;/g, " ").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&middot;/g, "·").replace(/&amp;/g, "&");
const cls = n => " " + (n.attrs && n.attrs.class || "") + " ";
const has = (n, c) => cls(n).includes(" " + c + " ");
const styleVar = (n, v) => { const m = new RegExp(v + ":\\s*(#[0-9a-fA-F]{3,8})").exec(n.attrs && n.attrs.style || ""); return m ? m[1] : null; };
const SKIP = new Set(["svg", "input", "label", "script", "style", "nav", "img"]);   // button 안의 글(지도의 장소 이름 등)은 글로 남긴다
const tmpEsc = s => s.replace(/</g, "‹").replace(/>/g, "›");   // 글 속의 < >가 TMP 서식으로 읽히지 않게

function inline(n) {
  if (n.text != null) return tmpEsc(ent(n.text));
  if (SKIP.has(n.tag)) return "";
  const kids = () => n.kids.map(inline).join("");
  switch (n.tag) {
    case "br": return "\n";
    case "b": case "strong": return "<b>" + kids() + "</b>";
    case "em": return "<i>" + kids() + "</i>";
    case "i": return !n.kids.length ? "" : /\bs-[adh]\b/.test(cls(n)) ? kids() : "<i>" + kids() + "</i>";
    case "small": { const k = kids().trim(); return k ? " <size=85%><color=#b9b2a0>" + k + "</color></size>" : ""; }
    case "kbd": return "<b>[" + kids() + "]</b>";
    case "a": return "<color=#e6c47c>" + kids() + "</color>";
    case "span": {
      const gr = styleVar(n, "--gr");
      if (gr) return "<color=" + gr + "><b>" + kids() + "</b></color>";
      if (has(n, "mn-cl")) return "<b>" + kids() + "</b>";
      if (has(n, "hx-num")) return "";
      if (has(n, "kl-tag")) return "  <size=85%><color=#b9b2a0>[" + kids() + "]</color></size>";
      if (has(n, "en")) return "  <size=85%><color=#b9b2a0>" + kids() + "</color></size>";
      if (has(n, "mu")) { const nm = find(n, x => x.tag === "em"), st = find(n, x => has(x, "mu-s")); return "<b>" + (nm ? clean(nm.kids.map(inline).join("")) : "") + "</b>" + (st ? " " + st.kids.filter(x => x.tag).map(inline).join("/") : ""); }
      if (has(n, "mn-dot")) return "";
      return kids();
    }
    default: return kids();
  }
}
// Unity 글꼴(Hahmlet)에 없는 글자는 뜻이 같은 글로
const GLYPH = { "🔒": "(고정)", "✦": "◇", "◎": "○", "✓": "◆", "●": "○" };
const glyphs = s => s.replace(/[\u2460-\u2473]/g, c => (c.charCodeAt(0) - 0x245f) + ")").replace(/🔒|✦|◎|✓|●/gu, c => GLYPH[c]);
const clean = s => glyphs(s).replace(/[ \t\r\f\v]+/g, " ").replace(/ *\n */g, "\n").replace(/「/g, "“").replace(/」/g, "”").trim();
const text = n => clean(inline(n));
const find = (n, pred) => { if (n.kids) for (const k of n.kids) { if (k.tag && pred(k)) return k; const f = k.tag ? find(k, pred) : null; if (f) return f; } return null; };
const all = (n, pred, out = []) => { if (n.kids) for (const k of n.kids) { if (k.tag && pred(k)) out.push(k); else if (k.tag) all(k, pred, out); } return out; };

function blocks(n, out = []) {
  for (const k of n.kids) {
    if (k.text != null) { const t = clean(tmpEsc(ent(k.text))); if (t) out.push({ p: t }); continue; }
    if (SKIP.has(k.tag)) continue;
    const t = k.tag;
    if (/^h[1-6]$/.test(t)) { const s = text(k); if (s) out.push({ h: s, lv: +t[1] }); continue; }
    if (has(k, "kl-chips")) { const s = k.kids.filter(c => c.tag).map(text).filter(Boolean).join(" · "); if (s) out.push({ p: s, k: "cap" }); continue; }
    if (t === "p" && has(k, "num")) { out.push({ p: text(k), k: "num" }); continue; }
    if (has(k, "kl-fac")) { const b = find(k, x => x.tag === "b"), en = find(k, x => has(x, "en")); out.push({ h: (b ? clean(b.kids.map(inline).join("")) : "") + (en ? "  " + clean(inline(en)) : ""), lv: 4, color: styleVar(k, "--fc") }); blocks({ kids: k.kids.filter(c => c !== b && c !== en) }, out); continue; }
    if (t === "p") {
      const s = text(k); if (!s) continue;
      const kind = ["lead", "note", "tip", "cap", "muted"].find(x => has(k, "mn-" + x) || has(k, "hx-" + x) || has(k, x));
      out.push(kind ? { p: s, k: kind } : { p: s }); continue;
    }
    if (t === "blockquote") { const c = find(k, x => x.tag === "cite"); const ps = all(k, x => x.tag === "p").map(text).join("\n"); out.push(c ? { quote: ps, who: text(c) } : { quote: ps }); continue; }
    if (t === "dl") {
      const rows = []; let dt = null;
      for (const c of k.kids) { if (c.tag === "dt") dt = text(c); else if (c.tag === "dd") { rows.push([dt || "", text(c)]); dt = null; } }
      if (rows.length) out.push({ rows }); continue;
    }
    if (t === "table") {
      const rows = all(k, x => x.tag === "tr").map(tr => tr.kids.filter(c => c.tag === "th" || c.tag === "td").map(text));
      if (rows.length) out.push({ rows }); continue;
    }
    if (t === "ul" || t === "ol") {
      if (has(k, "cr-rows")) {
        out.push({ rows: k.kids.filter(c => c.tag === "li").map(li => {
          const d = find(li, x => x.tag === "div") || li;
          const b = find(d, x => x.tag === "b"), sm = find(d, x => x.tag === "small");
          const ps = d.kids.filter(x => x.tag && x.tag !== "b" && x.tag !== "small").map(text).filter(Boolean).join("\n");
          const row = [(b ? text(b) : "") + (sm ? "\n" + text(sm) : ""), ps];
          const c = styleVar(li, "--rc"); if (c) row.push(c);
          return row;
        }) });
        continue;
      }
      if (has(k, "hx-read-list") || has(k, "hx-flow")) {
        out.push({ rows: k.kids.filter(c => c.tag === "li").map(li => { const b = find(li, x => x.tag === "b"); return [b ? text(b) : "", li.kids.filter(x => x !== b && !has(x, "hx-num")).map(x => x.tag === "small" ? clean(x.kids.map(inline).join("")) : clean(inline(x))).filter(Boolean).join("\n")]; }) });
        continue;
      }
      const items = k.kids.filter(c => c.tag === "li").map(text).filter(Boolean);
      const numbered = items.every(x => /^(<b>)?\d+\)/.test(x));   // 글에 이미 번호(①→1))가 있으면 번호를 또 붙이지 않는다
      if (items.length) out.push(t === "ol" && !numbered ? { li: items, ol: true } : { li: items });
      continue;
    }
    if (has(k, "hx-types") || has(k, "hx-coins")) {
      const rows = [];
      for (const s of k.kids.filter(c => c.tag === "span")) {
        if (has(s, "hx-coin-rule")) { out.push({ rows: rows.splice(0) }); out.push({ li: s.kids.filter(c => c.tag === "span").map(text) }); continue; }
        const b = find(s, x => x.tag === "b"), sm = find(s, x => x.tag === "small");
        rows.push([b ? text(b) : "", sm ? text(sm) : ""]);
      }
      if (rows.length) out.push({ rows });
      continue;
    }
    if (has(k, "hx-row")) {
      const who = find(k, x => has(x, "hx-who"));
      const slots = k.kids.filter(c => has(c, "hx-slot")).map((s, i) => { const v = clean(s.kids.filter(c => !(c.tag === "small" && !c.kids.some(z => z.tag)) ).map(inline).join(" ")); return (i + 1) + "번 " + (v || "빈 칸"); });
      const last = out[out.length - 1];
      const line = (who ? "<b>" + text(who) + "</b>  " : "") + slots.join(" · ");
      if (last && last.fig) last.fig.push(line); else out.push({ fig: [line] });
      continue;
    }
    if (has(k, "hx-mid")) { const s = text(k); const last = out[out.length - 1]; if (s) { if (last && last.fig) last.fig.push("<i>" + s + "</i>"); else out.push({ fig: ["<i>" + s + "</i>"] }); } continue; }
    if (has(k, "mn-fac")) {
      const hd = find(k, x => has(x, "mn-fac-h")); if (hd) out.push({ h: text(hd), lv: 3, color: styleVar(k, "--fc") });
      out.push({ rows: all(k, x => has(x, "mn-grp")).map(g => { const d = find(g, x => x.tag === "div") || g; const b = find(d, x => x.tag === "b"), sm = find(d, x => x.tag === "small"); return [(b ? text(b) : "") + (sm ? "\n" + text(sm) : ""), d.kids.filter(x => x.tag === "p").map(text).join("\n"), styleVar(g, "--gc")].filter(x => x != null); }) });
      continue;
    }
    if (has(k, "hx-read-card")) continue;   // 실제 카드 그림 자리(Unity는 목록만)
    const BLOCK = x => x.tag && (/^(p|h[1-6]|table|ul|ol|blockquote|section|article|div|li)$/.test(x.tag) || has(x, "hx-row") || has(x, "hx-mid") || has(x, "hx-coin-rule"));
    if ((t === "div" || t === "span") && !find(k, BLOCK)) { const s = text(k); if (s) out.push(has(k, "hx-key") ? { p: s, k: "cap" } : { p: s }); continue; }
    if (t === "section" || t === "div" || t === "article" || t === "span" || t === "header" || t === "figure" || t === "aside" || t === "main" || t === "li") { blocks(k, out); continue; }
    const s = text(k); if (s) out.push({ p: s });
  }
  return out;
}
const toBlocks = html => blocks(parse(html)).filter(b => !(b.rows && !b.rows.length));

/* ---------- 매뉴얼 · 룰북 · 연대기 ---------- */
const manual = run("__MN_CH").map(c => ({ id: c.id, t: c.t, en: c.en, blocks: toBlocks(run(`__MN_CH.find(x => x.id === ${JSON.stringify(c.id)}).body()`)) }));
const rulebook = run("RULEBOOK").map(S => ({ id: S.id, t: S.t, en: S.en, sum: clean(ent(String(S.sum || "").replace(/<[^>]+>/g, ""))),
  blocks: toBlocks(run(`(() => { const S = RULEBOOK.find(x => x.id === ${JSON.stringify(S.id)}); return rbSectionHTML(S, []); })()`)) }));
// 연대기 5장의 "여덟 번째 자리" 문단은 지도에서 찾았을 때만 — 두 번 그려 달라진 블록에 eighth 표시
const crIds = run("__CR_CH.map(c => c.id)");
const chapters = crIds.map(id => {
  const c = run(`(() => { const c = __CR_CH.find(x => x.id === ${JSON.stringify(id)}); return { id: c.id, n: c.n, en: c.en, t: c.t }; })()`);
  run("var localStorage = { getItem: () => null, setItem: () => {} }");
  const base = toBlocks(run(`__CR_CH.find(x => x.id === ${JSON.stringify(id)}).body()`));
  run("var localStorage = { getItem: k => k === 'etherion.kailan' ? JSON.stringify({ eighth: true }) : null, setItem: () => {} }");
  const found = toBlocks(run(`__CR_CH.find(x => x.id === ${JSON.stringify(id)}).body()`));
  const key = b => JSON.stringify(b), seen = new Set(base.map(key));
  c.blocks = found.map(b => seen.has(key(b)) ? b : Object.assign({ eighth: true }, b));
  if (found.length < base.length) throw new Error("연대기 " + id + ": 여덟 번째 자리를 찾으면 글이 줄어듦 — 비교 방식을 고칠 것");
  return c;
});
const sealed = run("__CR_SEALED");
// 카일란 지도(js/kailan.js): 장소 표 · 색 · 고리 · 세계 글(여섯째 장은 여덟 번째 자리를 찾은 뒤에만 — 두 번 그려 eighth 표시) · 단체 근거지
const kailan = (() => {
  const K = run("({ EL: __KL.EL, COL: __KL.COL, KIND: __KL.KIND, RING: __KL.RING, GROUP_CITY: __KL.GROUP_CITY })");
  const places = run(`Kailan.places.map(o => Object.assign({}, o, { c: __KL.colorOf(o) }))`).map(o => {
    const x = {}; for (const k of ["id", "t", "f", "el", "x", "y", "lab", "rot", "anchor", "sea", "cls", "n", "k", "d", "facts", "g", "fac", "kw", "c"]) if (o[k] != null) x[k] = o[k];
    for (const k of ["n", "k", "d"]) if (x[k]) x[k] = clean(tmpEsc(String(x[k])));
    if (x.facts) x.facts = x.facts.map(([a, b]) => [clean(tmpEsc(a)), clean(tmpEsc(b))]);
    return x;
  });
  run("__KL.st().eighth = 0");
  const base = toBlocks(run("__KL.world()"));
  run("__KL.st().eighth = 1");
  const found = toBlocks(run("__KL.world()"));
  const key = b => JSON.stringify(b), seen = new Set(found.map(key)), seenB = new Set(base.map(key));
  // 찾기 전에만 보이는 블록(지워진 장의 얼룩)은 eighth: false, 찾은 뒤에만 보이는 블록은 eighth: true
  const world = [];
  for (const b of found) world.push(seenB.has(key(b)) ? b : Object.assign({ eighth: true }, b));
  base.forEach((b, i) => { if (!seen.has(key(b))) { const at = world.findIndex(w => w.eighth); world.splice(at < 0 ? world.length : at, 0, Object.assign({ eighth: false }, b)); } });
  const legend = toBlocks(run("__KL.legend()"));
  return Object.assign(K, { places, world, legend });
})();
// 튜토리얼(js/manual.js Tutorial · Tour · Lesson + js/intro.js): 장 목록 · 대기실 둘러보기 · 전투 배우기 열한 쪽 · 1분 만에 알기 다섯 장면
const tutorial = (() => {
  const src = fs.readFileSync(path.join(ROOT, "js/manual.js"), "utf8");
  const m = /const ch = (\[[\s\S]*?\n\s*\]);/.exec(src); if (!m) throw new Error("manual.js: 튜토리얼 장 목록(const ch)을 찾지 못함");
  const chapters = run(m[1]).map(([id, no, t, en, x, tm]) => ({ id, no, t, en, x: clean(x), tm }));
  const lead = /<p class="tut-lead">([\s\S]*?)<\/p>/.exec(src);
  const tour = run("__MN_TOUR").map(s => ({ sel: s.sel, t: s.t, x: text(parse(s.x)) }));
  const lesson = run("__MN_PAGES.map(p => ({ t: p.t, html: p.x() }))").map(p => ({ t: p.t, blocks: toBlocks(p.html) }));
  const intro = run("__IN_SC.map(s => ({ t: s.t, dur: s.dur, cap: s.cap, note: s.note, steps: s.steps.map(x => [x[0], x[1] || '', x.length > 2 ? 1 : 0]) }))")
    .map(s => Object.assign(s, { cap: s.cap.map(clean), note: clean(s.note || "") }));
  // 판의 첫 판 안내 · 처음 안내(js/game.js Guide · GUIDE_TIPS · CRYS_GUIDE_TEXT) — game.js는 화면 없이 돌리지 않고 글 자리만 읽어 계산한다
  const gsrc = fs.readFileSync(path.join(ROOT, "js/game.js"), "utf8");
  const tipsM = /const GUIDE_TIPS = (\{[\s\S]*?\n\});/.exec(gsrc), crysM = /const CRYS_GUIDE_TEXT = ("(?:[^"\\]|\\.)*");/.exec(gsrc);
  if (!tipsM || !crysM) throw new Error("game.js: GUIDE_TIPS · CRYS_GUIDE_TEXT를 찾지 못함");
  const stepText = key => { const m = new RegExp('key: "' + key + '", sel: [^\\n]*?title: "[^"]+", text: (.*?) \\}\\);').exec(gsrc); if (!m) throw new Error("game.js: 안내 " + key + " 글을 찾지 못함"); return m[1]; };
  const ev = (expr, canC, phone) => new Function("canC", "isPhone", "return " + expr)(canC, () => phone);
  const tidy = h => text(parse(h));
  const tipsObj = new Function("return " + tipsM[1])();
  const guide = { tips: {}, crys: tidy(new Function("return " + crysM[1])()),
    ether: [false, true].map(c => tidy(ev(stepText("ether"), c, false))), hand: [false, true].map(ph => tidy(ev(stepText("hand"), false, ph))), ready: [false, true].map(ph => tidy(ev(stepText("ready"), false, ph))) };
  for (const k of Object.keys(tipsObj)) guide.tips[k] = { title: tipsObj[k].title, text: tidy(tipsObj[k].text) };
  return { lead: lead ? text(parse(lead[1])) : "", chapters, tour, lesson, intro, guide };
})();
const data = { manual, rulebook, chronicle: { chapters, sealed }, kailan, tutorial };
// 7단계 Task 1: 룰북은 웹이 값을 채우기 전의 줄을 통째로 번역한다(rulebook.js rbFill → I18N.tr) — 말마다 웹 번역기를 켜고 다시 그려
//   Resources/i18n/rulebook_<말>.json 으로(Unity는 말이 켜져 있으면 룰북 본문을 이걸로 그림). 매뉴얼 · 연대기 · 튜토리얼은 웹도 글 마디마다라 Unity 전처리기가 맡는다.
const rbLang = {};
for (const lang of ["en", "ja", "zh"]) {
  run(`var localStorage = { getItem: k => k === 'etherion.pref.lang' ? ${JSON.stringify(JSON.stringify(lang))} : null, setItem: () => {} }`);
  const src = ["js/i18n/glossary.js", `js/i18n/ui.${lang}.js`, `js/i18n/cards.${lang}.js`, "js/i18n.js"].map(f => fs.readFileSync(path.join(ROOT, f), "utf8")).join("\n;\n");
  run(`globalThis.I18N = (function () { ${src}\n; return I18N; })();`);
  if (!run("I18N.on")) throw new Error("웹 번역기가 켜지지 않음: " + lang);
  rbLang[lang] = run("RULEBOOK").map(S => ({ id: S.id,
    blocks: toBlocks(run(`(() => { const S = RULEBOOK.find(x => x.id === ${JSON.stringify(S.id)}); return rbSectionHTML(S, []); })()`)) }));
  run("delete globalThis.I18N; var localStorage = { getItem: () => null, setItem: () => {} }");
}
const rbOut = lang => JSON.stringify(rbLang[lang], null, 1) + "\n";
const rbPath = lang => path.join(ROOT, "unity/Assets/Etherion/Resources/i18n/rulebook_" + lang + ".json");

const empty = [];
for (const c of manual) if (!c.blocks.length) empty.push("manual " + c.id);
for (const c of rulebook) if (!c.blocks.length) empty.push("rulebook " + c.id);
for (const c of chapters) if (!c.blocks.length) empty.push("chronicle " + c.id);
for (const p of tutorial.lesson) if (!p.blocks.length) empty.push("lesson " + p.t);
if (empty.length) throw new Error("빈 장: " + empty.join(", "));
const leftover = JSON.stringify(data).match(/<(?!\/?(b|i|color|size)\b)[a-z][^>]*>/g);
if (leftover) throw new Error("남은 HTML 꼬리표: " + [...new Set(leftover)].slice(0, 5).join(" "));

const textOut = JSON.stringify(data, null, 1) + "\n";
if (process.argv.includes("--check")) {
  const cur = fs.existsSync(OUT) ? fs.readFileSync(OUT, "utf8") : "";
  if (cur !== textOut) { console.error("reading.json이 js와 다릅니다 — node tools/unity/export_read.js"); process.exit(1); }
  for (const l in rbLang) if (!fs.existsSync(rbPath(l)) || fs.readFileSync(rbPath(l), "utf8") !== rbOut(l)) { console.error("rulebook_" + l + ".json이 js와 다릅니다 — node tools/unity/export_read.js"); process.exit(1); }
  console.log("reading.json 같음");
} else {
  fs.writeFileSync(OUT, textOut);
  for (const l in rbLang) fs.writeFileSync(rbPath(l), rbOut(l));
  console.log("reading.json: 매뉴얼 " + manual.length + "장 · 룰북 " + rulebook.length + "섹션 · 연대기 " + chapters.length + "장 + 봉인 " + sealed.length + " · 튜토리얼 " + tutorial.lesson.length + "쪽 · " + (textOut.length / 1024).toFixed(0) + "KB");
}
