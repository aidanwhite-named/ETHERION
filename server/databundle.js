/* ETHERION 데이터 묶음 · 앱 버전 (7단계 Task 2 — 설계 6.6 "업데이트")
   Unity 앱의 카드 · 규칙 데이터 = unity/Packages/com.etherion.core/Data 폴더 전부(Core Data). 앱에도 한 벌 들어 있고(tools/unity/sync.py →
   Resources/etherion-data.json), 서버가 지금 것을 내려준다 → 밸런스 패치는 심사 없이.
     묶음 글 = { "<Data 기준 상대 경로, />": "<파일 글>", … }을 열쇠 차례로, 빈칸 없이 JSON으로 + "\n"  (sync.py data_bundle과 한 글자도 같게)
     데이터 버전 = 묶음 글(UTF-8)의 SHA-256 앞 16자리(Unity DataBundle.Version과 같은 셈)
     최소 앱 버전 = 묶음 안 app.json의 minApp — 새 능력 키 · 마법 op · 연출처럼 코드가 필요한 바뀜을 넣을 때 올린다.
                    그보다 낮은 앱은 묶음을 받지 않고 "업데이트" 안내를 띄운다(서버도 판 시작 · 방을 거절).
   서버는 최근 묶음 몇 벌을 server/data/bundles/<버전>.json으로 들고 있는다(옛 앱이 같은 버전을 다시 받거나, 판을 시작한 때의 데이터를 찾을 수 있게).
   앱이 보내는 머리글: X-Etherion-App(앱 버전 — Unity Application.version) · X-Etherion-Data(앱이 쓰는 데이터 버전). 웹 클라이언트는 보내지 않는다(웹은 js가 곧 지금 데이터). */
"use strict";
const fs = require("fs"), path = require("path"), crypto = require("crypto");

const KEEP = 8;

function readDir(dir) {
  const files = {};
  (function walk(d) {
    for (const ent of fs.readdirSync(d, { withFileTypes: true }).sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0))) {
      if (ent.name.startsWith(".") || ent.name.endsWith(".meta")) continue;
      const full = path.join(d, ent.name);
      if (ent.isDirectory()) walk(full);
      else files[path.relative(dir, full).split(path.sep).join("/")] = fs.readFileSync(full, "utf8");
    }
  })(dir);
  if (!files["manifest.json"]) throw new Error("데이터 묶음: manifest.json이 없음 — " + dir);
  return files;
}

/* sync.py: json.dumps(dict(sorted(files.items())), ensure_ascii=False, separators=(",", ":")) + "\n" */
function bundleText(files) {
  const sorted = {};
  for (const k of Object.keys(files).sort((a, b) => (a < b ? -1 : a > b ? 1 : 0))) sorted[k] = files[k];
  return JSON.stringify(sorted) + "\n";
}
const versionOf = text => crypto.createHash("sha256").update(Buffer.from(text, "utf8")).digest("hex").slice(0, 16);

/* "1.2.3" 꼴 견주기 (모자란 자리는 0, 숫자 아닌 꼬리는 버림) */
function cmpVer(a, b) {
  const p = s => String(s || "0").split(/[.+-]/).slice(0, 3).map(x => parseInt(x, 10) || 0);
  const x = p(a), y = p(b);
  for (let i = 0; i < 3; i++) { const d = (x[i] || 0) - (y[i] || 0); if (d) return d < 0 ? -1 : 1; }
  return 0;
}

function makeBundles({ root, dataDir, log }) {
  const SRC = path.join(root, "unity", "Packages", "com.etherion.core", "Data");
  const DIR = dataDir ? path.join(dataDir, "bundles") : null;
  let cur = null;

  function load() {
    const files = readDir(SRC);
    const text = bundleText(files);
    let minApp = "0.0.0";
    try { minApp = String(JSON.parse(files["app.json"] || "{}").minApp || "0.0.0"); } catch (e) { throw new Error("데이터 묶음: app.json을 읽지 못함 — " + e.message); }
    cur = { v: versionOf(text), minApp, text, size: Buffer.byteLength(text, "utf8"), at: Date.now() };
    if (DIR) {
      try {
        fs.mkdirSync(DIR, { recursive: true });
        const f = path.join(DIR, cur.v + ".json");
        if (!fs.existsSync(f)) fs.writeFileSync(f, text);
        const old = fs.readdirSync(DIR).filter(n => /^[0-9a-f]{16}\.json$/.test(n)).map(n => ({ n, t: fs.statSync(path.join(DIR, n)).mtimeMs })).sort((a, b) => b.t - a.t);
        for (const o of old.slice(KEEP)) if (o.n !== cur.v + ".json") fs.unlinkSync(path.join(DIR, o.n));
      } catch (e) { if (log) log("묶음", "보관 실패: " + e.message); }
    }
    if (log) log("묶음", `데이터 ${cur.v} · 최소 앱 ${cur.minApp} · ${(cur.size / 1024).toFixed(0)}KB`);
    return cur;
  }

  /* 버전으로 묶음 글: 지금 것 또는 보관한 것. 없으면 null */
  function text(v) {
    if (!cur) load();
    if (!v || v === cur.v) return cur.text;
    if (!/^[0-9a-f]{16}$/.test(v) || !DIR) return null;
    const f = path.join(DIR, v + ".json");
    return fs.existsSync(f) ? fs.readFileSync(f, "utf8") : null;
  }

  function info() { if (!cur) load(); return { v: cur.v, minApp: cur.minApp, size: cur.size }; }

  /* 요청 머리글로 본 앱 · 데이터 버전. 웹(머리글 없음)은 null */
  function client(req) {
    const h = (req && req.headers) || {};
    const app = String(h["x-etherion-app"] || "").slice(0, 32), dv = String(h["x-etherion-data"] || "").slice(0, 32);
    return app || dv ? { app, dv } : null;
  }
  /* 판 시작 · 방에서 쓰는 검사: 문제가 없으면 null, 있으면 { ok: false, msg, update | stale } */
  function check(req) {
    const c = client(req); if (!c) return null;
    if (!cur) load();
    if (c.app && cmpVer(c.app, cur.minApp) < 0) return { ok: false, update: true, minApp: cur.minApp, msg: `새 버전의 앱이 필요합니다(${cur.minApp} 이상). 앱을 업데이트해 주세요.` };
    if (c.dv && c.dv !== cur.v) return { ok: false, stale: true, data: cur.v, msg: "카드 데이터가 바뀌었습니다. 새 데이터를 받은 뒤 다시 해 주세요." };
    return null;
  }

  return { load, text, info, client, check, get current() { if (!cur) load(); return cur; } };
}

module.exports = { makeBundles, bundleText, versionOf, cmpVer, readDir };
