#!/usr/bin/env bash
# C# 서버 시험 전부 (서버 계획 Task 21 — docs/superpowers/plans/2026-12-03-unity-server.md, 5단계 끝 기준)
#   bash tools/csharp_server/all.sh            → 마지막 줄 "CSHARP SERVER OK" (하나라도 실패면 "CSHARP SERVER FAIL: …" · 끝 코드 1)
#   ETHERION_SKIP_CORE=1 이면 Core xUnit(5분쯤)을 건너뛴다.
#   차례: 빌드 → xUnit(서버 · Core) → 옛 JS 시험을 C# 서버로(run.js) → WebSocket → Node와 견주기(dual.js) → 진짜 클라이언트(client_e2e.js — headless Chrome, 소리 끔)
set -u
cd "$(dirname "$0")/../.."
FAILED=()
step() {   # step <이름> <명령…> — 출력은 그대로, 끝 코드만 모은다
  local name="$1"; shift
  echo "== $name"
  if "$@"; then echo "   → 통과"; else echo "   → 실패"; FAILED+=("$name"); fi
}

step "빌드" dotnet build dotnet/Etherion.Server/Etherion.Server.csproj -nologo -v q
step "xUnit 서버" dotnet test dotnet/Etherion.Server.Tests -nologo
if [ -z "${ETHERION_SKIP_CORE:-}" ]; then step "xUnit Core" dotnet test dotnet/Etherion.Core.Tests -nologo; fi
for t in tools/auth/test.js tools/admin/test.js tools/rooms/test.js tools/rooms/e2e.js tools/match/test.js tools/resume/test.js tools/replay_check.js tools/bots/e2e.js; do
  step "run.js $t" node tools/csharp_server/run.js "$t" --no-build
done
step "run.js tools/admin/test.js --cs-cli" node tools/csharp_server/run.js tools/admin/test.js --no-build --cs-cli
step "ws_test.js" node tools/csharp_server/ws_test.js --no-build
step "dual.js" node tools/csharp_server/dual.js --no-build
step "client_e2e.js" node tools/csharp_server/client_e2e.js --no-build

if [ ${#FAILED[@]} -eq 0 ]; then echo "CSHARP SERVER OK"; exit 0; fi
echo "CSHARP SERVER FAIL: ${FAILED[*]}"
exit 1
