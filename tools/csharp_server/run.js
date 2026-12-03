/* 옛 JS 시험을 C# 서버에 돌리는 껍데기 (서버 계획 Task 21 — docs/superpowers/plans/2026-12-03-unity-server.md)
   node tools/csharp_server/run.js tools/auth/test.js [--no-build] [시험 인자…]

   시험 파일은 고치지 않는다. child_process.spawn · spawnSync를 감싸서
     [node] server/server.js …인자   →   dotnet dotnet/Etherion.Server/bin/<구성>/net10.0/Etherion.Server.dll …인자
   로 바꿔 띄운다. server/admin.js · server/backup.js 같은 파일 도구는 Node 그대로 돈다(같은 config.json · db.json 모양이라 C# 서버와 함께 쓴다).
   server/match.js를 require하는 시험(tools/match/test.js)은 match_shim.js로 돌린다(같은 makeMatches 모양 — C# 서버를 --test-hooks로 띄워 부른다).
   --cs-cli: server/admin.js · server/backup.js도 C# 명령(`dotnet <dll> admin …` · `dotnet <dll> backup …`, 서버 계획 Task 23)으로 바꾼다.
   먼저 C# 서버를 빌드한다(--no-build면 건너뜀). 구성은 ETHERION_CS_CONFIG(기본 Debug). */
"use strict";
const path = require("path"), fs = require("fs");
const cp = require("child_process");
const ROOT = path.join(__dirname, "..", "..");
const SERVER_JS = path.join(ROOT, "server", "server.js");
const ADMIN_JS = path.join(ROOT, "server", "admin.js"), BACKUP_JS = path.join(ROOT, "server", "backup.js");
const PROJ = path.join(ROOT, "dotnet", "Etherion.Server", "Etherion.Server.csproj");
const CONF = process.env.ETHERION_CS_CONFIG || "Debug";
const DLL = path.join(ROOT, "dotnet", "Etherion.Server", "bin", CONF, "net10.0", "Etherion.Server.dll");

const argv = process.argv.slice(2);
const noBuild = argv.includes("--no-build"), csCli = argv.includes("--cs-cli");
const rest = argv.filter(a => a !== "--no-build" && a !== "--cs-cli");
const test = rest.shift();
if (!test) { console.log("쓰는 법: node tools/csharp_server/run.js <tools/…/test.js> [--no-build] [인자…]"); process.exit(2); }

if (!noBuild) {
  /* 다른 일꾼이 함께 빌드하면 파일 잠금으로 실패할 수 있다 — 몇 번 다시 */
  let ok = false, last = null;
  for (let i = 0; i < 5 && !ok; i++) {
    last = cp.spawnSync("dotnet", ["build", PROJ, "-c", CONF, "-nologo", "-v", "q"], { encoding: "utf8" });
    ok = last.status === 0;
    if (!ok) cp.spawnSync(process.execPath, ["-e", "setTimeout(()=>{}, 3000)"]);
  }
  if (!ok) { console.error((last.stdout || "") + (last.stderr || "")); console.error("C# 서버 빌드 실패"); process.exit(1); }
}
if (!fs.existsSync(DLL)) { console.error("C# 서버가 없습니다: " + DLL); process.exit(1); }

/* [node, server/server.js, …] → [dotnet, dll, …] */
function swap(cmd, args) {
  if (Array.isArray(args) && args.length && (cmd === process.execPath || /(^|[\/\\])node(\.exe)?$/.test(String(cmd)))) {
    const first = path.resolve(String(args[0]));
    if (first === SERVER_JS) return ["dotnet", [DLL].concat(args.slice(1))];
    if (csCli && first === ADMIN_JS) return ["dotnet", [DLL, "admin"].concat(args.slice(1))];
    if (csCli && first === BACKUP_JS) return ["dotnet", [DLL, "backup"].concat(args.slice(1))];
  }
  return [cmd, args];
}
const spawn0 = cp.spawn, spawnSync0 = cp.spawnSync, execFile0 = cp.execFile;
cp.spawn = function (cmd, args, opt) { const [c, a] = swap(cmd, args); return spawn0.call(this, c, a, opt); };
cp.spawnSync = function (cmd, args, opt) { const [c, a] = swap(cmd, args); return spawnSync0.call(this, c, a, opt); };
cp.execFile = function (cmd, args, ...more) { const [c, a] = swap(cmd, args); return execFile0.call(this, c, a, ...more); };

/* require("…/server/match.js") → match_shim.js (tools/match/test.js처럼 서버 판을 프로세스 안에서 부르는 시험 — 대역이 C# 서버의 --test-hooks를 부른다) */
const Module = require("module");
const MATCH_JS = path.join(ROOT, "server", "match.js"), SHIM = path.join(__dirname, "match_shim.js");
const resolve0 = Module._resolveFilename;
Module._resolveFilename = function (request, parent, ...more) {
  const f = resolve0.call(this, request, parent, ...more);
  return f === MATCH_JS && !(parent && parent.filename === SHIM) ? SHIM : f;
};
process.env.ETHERION_CS_DLL = DLL;

process.argv = [process.argv[0], path.resolve(test)].concat(rest);
require(path.resolve(test));
