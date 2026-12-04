# ETHERION C# 서버

> 서버 계획(`docs/superpowers/plans/2026-12-03-unity-server.md`)으로 Node 서버(`server/*.js`)를 옮긴 것. 위치는 `dotnet/Etherion.Server`(ASP.NET Core, net10.0).
> 규칙(대전 · 메타)은 Core(`unity/Packages/com.etherion.core/Runtime`)를 부른다. 응답 모양 · 오류 글 · `db.json` 모양은 Node와 같다 — 다르게 둔 것은 `docs/unity/QUIRKS.md` "서버" 절, 결정은 `docs/unity/RULINGS.md` "서버 계획" 절.
> 지금 운영은 아직 Node(`/opt/etherion` · `etherion.service` · 8787)다. C# 서버는 옆 포트(8788) 시험만 준비돼 있고, 오라클에 올리는 것은 사용자 허락 뒤(Task 24).

## 켜기

```bash
dotnet build dotnet/Etherion.Server/Etherion.Server.csproj
dotnet dotnet/Etherion.Server/bin/Debug/net10.0/Etherion.Server.dll [serve] [--port N] [--host 127.0.0.1] [--data db.json] [--config config.json] [--web 폴더] [--gamedata Data/] [--no-open] [--bots N]
dotnet …/Etherion.Server.dll admin set <이름> | show          # server/admin.js와 같은 일
dotnet …/Etherion.Server.dll backup [--out 폴더] | list <묶음> | restore <묶음>   # server/backup.js와 같은 묶음
```

- 저장소 안에서 돌면 Node와 같은 자리를 쓴다: `server/config.json` · `server/data/db.json` · 웹 파일은 저장소 뿌리. 저장소 밖(배포본)이면 지금 폴더의 `config.json` · `data/db.json`.
- 게임 데이터는 출력 폴더의 `Data/`(빌드가 `unity/Packages/com.etherion.core/Data`를 복사)가 먼저.
- Node와 같은 `config.json`을 읽는다. 열쇠(`secret` · `emailEncKey`)가 없으면 만들어 적고, 옛 원문 토큰 열쇠는 옮긴다(Node와 같은 차례). `PORT` 환경 변수 · `--port` · `--data` · `--no-open`은 Node와 같다. `--host`는 C#만 있다(옆 포트 서버를 127.0.0.1에 붙일 때).
- 같은 `db.json`을 Node와 C#이 번갈아 읽고 쓸 수 있다(되돌리기 길 — `JsJson`이 Node `JSON.stringify`와 같은 글자를 쓴다, S2). 둘을 **동시에** 같은 파일로 켜지는 않는다.

## 짜임

| 자리 | 하는 일 (Node 짝) |
|---|---|
| `EtherionServer.cs` · `Program.cs` | 켜기 차례 · 시계들 · 길 붙이기 (`server/server.js`) |
| `Config/` | `config.json` · 명령줄 |
| `Crypto/` | scrypt(직접 구현, S3) · HMAC · AES-GCM · 토큰 |
| `Store/IStores.cs` · `JsonDb.cs` | 저장소 인터페이스(사용자 · 세션 · 인증 · 교역 · 주문 · 공지 · 상점 · 판 · 봇 · 메타)와 첫 구현 `JsonDb`(맨 위 JObject 하나, 300ms 모아 쓰기 · tmp+rename · 백업). PostgreSQL은 저장소마다 따로 짜면 된다 |
| `Core/Serial.cs` | 단일 큐 — 규칙 호출 · DB 고치기는 모두 여기서 차례로. "큐 안" 판정은 차례를 돌리는 스레드 번호로(롱폴 · WebSocket 기다림은 큐 밖) |
| `Api/HttpApi.cs` | 길 · 한도 · 세션 단계 · 몸 1e6 |
| `Api/WsApi.cs` | `/ws` (C#만, 아래) |
| `Features/Accounts · Auth · Sessions · Mailer · Billing` | 가입 · 로그인 · 메일 코드 · 계정 관리 · 결제 장부 |
| `Features/Ops.cs` · `Trade.cs` | `/api/ops`(cid/seq 한 번만) · `soft` · `/api/trade` · 20초 정산 시계 |
| `Features/Verify.cs` | 컴퓨터 판 검산(한 번에 하나, 120초 넘으면 버리고 다시) → `matchSettle` |
| `Features/Matches.cs` | 서버가 갖는 온라인 판(Core `ServerMatch.Replay`, 판마다 차례) |
| `Features/Rooms · Lobby · Relay · Streams` | 방 · 대기실 · 중계 · 롱폴 |
| `Features/Bots/` | 서버 봇(Core `ServerBot`) |
| `Features/MetaRules.cs` | `IMetaRules` → Core Meta(`Runtime/Meta`, JS `store · economy · trade · rewards · quests …`) |
| `Features/StaticFiles.cs` | 정적 파일 어댑터(S6, 전환 뒤 지움) |
| `Tools/` | `admin` · `backup` 명령 |

## 사건 흐름 (짧게)

- **요청 하나**: HttpApi가 몸을 읽음 → 한도 → 세션 → `Serial`에 넣어 처리 → 같은 JSON 글로 답. 고친 db는 `MarkDirty` → 300ms 뒤 큐 안에서 씀.
- **컴퓨터 판**: `/api/ops`의 `matchStart`(시드) → 기기가 판 → `matchEnd`(판 기록 `queued` + 검산 일 `job`) → `Ops.OnPending` → `Verify.Queue` → 작업 스레드에서 Core `ServerReplay.Run` → 큐에서 `matchSettle`(보상 · `rewardLog`). 서버를 다시 켜면 `queued` 판을 다시 넣는다.
- **온라인 판**: 방 시작 → `Matches`가 시드 · 두 덱을 갖고 판을 엶 → 기기는 수(`act` · `mull` · `coin` · `cdone`)만 보냄 → 판마다 앞 다시 두기가 끝난 뒤 Core로 다시 둠 → 기기마다 "내가 볼 판"(상대 손패 · 덱 · 뒷면 마법 없음) → 끝나면 `MatchSrvEnd`(전적 · 보상).

## WebSocket `/ws` (C#만 — Node에는 없음)

1. 첫 메시지 `{ t: "auth", token }` → `{ t: "auth", ok: true, id }`, 실패면 `{ t: "auth", ok: false, msg }`를 보내고 닫음(세션 · 관리자 자리 검사는 HTTP와 같다).
2. `{ t: "req", id, path: "/api/…", method?, body }` → `{ t: "res", id, status, body }` — HTTP와 같은 처리.
3. `{ t: "sub", ch, …커서 }` → 새것이 생길 때마다 `{ t: ch, status, …롱폴의 답 }`. `room { ver }` · `match { id, ver, ln, en }` · `lobby { n, nv }` · `relay { code, key, n }`. 실패 · gone이면 그 답을 보내고 구독을 끝냄. 다시 연결하면 마지막 커서로 sub.
4. `{ t: "unsub", ch }`. 메시지 하나는 1e6바이트까지.

지금 JS 클라이언트는 롱폴만 쓴다(`/ws`는 Unity 클라이언트용).

## 시험

| 명령 | 보는 것 |
|---|---|
| `dotnet test dotnet/Etherion.Server.Tests` | 서버 xUnit |
| `dotnet test dotnet/Etherion.sln` · `dotnet run --project dotnet/Etherion.Tools -c Release -- parity` | Core까지 전부 · 정답 묶음(`PARITY OK`) |
| `node tools/csharp_server/run.js tools/<…>/test.js [--no-build] [--cs-cli]` | 옛 JS 시험을 고치지 않고 C# 서버로(`server/server.js` 띄우기를 바꿔 끼움). `--cs-cli`는 admin · backup도 C# 명령으로 |
| `node tools/csharp_server/ws_test.js [--url http://127.0.0.1:8788]` | `/ws` (`--url`: 이미 떠 있는 서버 — 오라클 옆 포트를 `csharp-tunnel`로 연 것. 시험 계정 `가람시험` · `미라시험`을 만들거나 다시 씀) |
| `node tools/csharp_server/coin_parity.js <덤프>` | 봇 코인 결정: C# 서버를 `ETHERION_BOT_COIN_DUMP=<파일>`로 켜 모은 `NextCoin` 입력 · 답을 JS `botCoin`(server/bots/brain.js)과 견줌 |
| `node tools/csharp_server/dual.js` | Node와 C#을 같은 설정으로 띄워 같은 65걸음을 보내고 답 · 마지막 db.json을 견줌(토큰 · 시각 · 난수 자리는 가림) + C# db로 Node 켜기 |
| `node tools/csharp_server/client_e2e.js [--shots 폴더]` | headless Chrome 두 창(폰 흉내 844×390 · 소리 끔)으로 진짜 클라이언트를 끝까지: 가입 → 덱 · 상점 → 교역 → 컴퓨터 판 검산 · 보상 → 방 서버 판 · 전적 |
| `bash tools/csharp_server/all.sh` | 위 전부(빌드 · xUnit · run.js 8종 + `--cs-cli` · ws · dual · client_e2e). 마지막 줄 `CSHARP SERVER OK`. `ETHERION_SKIP_CORE=1`이면 Core xUnit을 건너뜀 |
| `node tools/csharp_server/replay_vec.js` | 검산 정답(replay.js로 만든 판) |

## 알려진 문제

- (고침 2026-12-05) `tools/bots/e2e.js`가 가끔 "판이 어긋났습니다"로 실패하던 것. **Node 서버에서도 나는 경합**이었다.
  - 봇이 다시 던지기를 빨리 정하면, 기기가 '전투' 배너를 띄우는 동안 받은 `combat.over`에 그 결과가 이미 들어 있었다. 그래서 기기는 그 자리를 묻지 않았고, 소식(ev)으로 온 봇의 결정이 줄에 남았다.
  - 고침: 사람에게 주는 over에는 그 사람이 던진 것만 둔다(RULINGS 서버 계획 S17).
  - 확인: `tools/csharp_server/bots_probe.js`(기기 쪽 `canReflip` 기록 · `PROBE_SLOW=1`이면 전투 배너를 3초 늦춰 경합을 일부러 만든다). 봇 결정 입력은 `ETHERION_BOT_COIN_DUMP`로 모아 `coin_parity.js`로 JS `botCoin`과 같은지 본다.

## 배포 — 오라클 옆 포트 (Task 24, **사용자 허락 뒤에만**)

`tools/deploy_oci.sh`의 C# 하위 명령. 운영(`/opt/etherion` · `etherion.service` · Caddy · 방화벽 · cron)은 건드리지 않고, 운영 `db.json`은 복사(읽기)만 한다(S7).

| 명령 | 하는 일 |
|---|---|
| `csharp-deploy` | 서버의 `uname -m`에 맞춰 맥에서 `dotnet publish -c Release -r linux-arm64 --self-contained`(약 117MB) → `rsync`로 `/opt/etherion-cs/app/` → 처음이면 `csharp-refresh-db` → `tools/csharp_server/etherion-cs.service`를 `/etc/systemd/system/`에 깔고 다시 켬 → 서버 안에서 `curl 127.0.0.1:8788/api/hello` |
| `csharp-refresh-db` | C# 서버를 멈추고 `/opt/etherion/server/data/db.json` → `/opt/etherion-cs/data/db.json` 복사, `config.json`도 복사하되 `mail` 지움 · `bots: 0` · `host 127.0.0.1` · `port 8788` · `dataFile`, 권한 600 → 다시 켬 |
| `csharp-status` · `csharp-logs [줄]` · `csharp-stop` | 상태 · 기록 · 멈춤 (운영 Node는 그대로) |
| `csharp-tunnel` | `ssh -N -L 8788:127.0.0.1:8788` — 맥에서 `http://127.0.0.1:8788` |

- 서비스는 `User=ubuntu`, `127.0.0.1:8788`에만 붙고 `Restart=always`. 웹 파일은 `/opt/etherion`(Node가 쓰는 git 사본)을 `--web`으로 읽기만 한다.
- **2026-12-04 올림**(사용자 허락): `/opt/etherion-cs` · `etherion-cs.service`(enabled · active), 메모리 약 45MB. 운영 db 복사본은 관리자 계정 하나(암호는 config `adminHash`)뿐이다.
  - 터널로 `ws_test.js --url` 5번 통과(방 → 서버 판 → 끝까지 · 끊었다 다시 붙기), 하루 가입 한도도 운영 설정대로 걸림.
  - `/` · `/js/*.js` 를 Node(8787)와 C#(8788)이 같은 바이트로 낸다.
  - 시험 뒤 `csharp-refresh-db`로 복사본을 운영 db로 되돌린다. 관리자 로그인(adminHash)은 사용자가 직접 본다.

## 전환 날 할 일 (아직 하지 않음 — 사용자가 정함)

1. `./tools/deploy_oci.sh backup`으로 운영 백업을 맥에 받는다.
2. Node를 멈추고(`sudo systemctl stop etherion.service`) `csharp-refresh-db`로 마지막 db.json을 복사한다(이 순서면 그사이 쓰기가 없다).
3. C# 설정을 운영용으로: 복사한 `config.json`에 `mail`을 되살리고 `bots`를 원래 값으로.
4. Caddy의 `reverse_proxy 127.0.0.1:8787` → `127.0.0.1:8788`로 바꾸고 `sudo systemctl reload caddy.service`. 바깥에서 `/api/hello`와 로그인을 확인한다(`/api/hello` 모양은 Node와 같아 둘을 가르지 못한다 — `csharp-logs`에 요청이 찍히는지로 본다).
5. cron의 `server/backup.js`를 `Etherion.Server backup`으로 바꾼다(같은 묶음 모양). `traffic_guard.js`는 Caddy를 보므로 그대로.
6. **되돌리기**: Caddy를 8787로 돌리고 reload → C#을 멈추고 `/opt/etherion-cs/data/db.json`을 `/opt/etherion/server/data/db.json`으로 복사(C#이 쓴 파일을 Node가 그대로 읽는다 — `dual.js`의 "C# 뒤 Node로 켜기") → `etherion.service` 켬.
7. 정적 파일 어댑터(S6)는 전환이 끝나고 웹 파일 배포 길이 정해지면 지운다.

## 검산 일(`m.job`) 모양 — 메타 규칙 Task 10 → 검산 Task 15

컴퓨터와 대전 · 원정(순례도, 열리면) 판이 끝나면 `Store.matchEnd`(`Runtime/Meta/Rewards.cs`, JS `js/rewards.js`)가
덱을 확인하고 판 기록(`db.matches[id]`)에 `state: "queued"`와 함께 검산 일을 적는다. 검산(서버 일꾼, JS `server/replay.js`)은
이것을 그대로 받아 판을 다시 두고, 결과를 `Store.matchSettle(u, id, res)`로 돌려준다. 끝나면 `job`은 지운다.

```jsonc
{
  "seed": 3141592653,              // matchStart가 준 판 시드(0 ~ 2^32−1)
  "p0": {                          // 사람
    "name": "모험가 id",
    "group": "B1",                 // 판의 깃발(matchStart의 group)
    "cards": { "B1-02": 2, … },    // 보고한 덱(검사를 지난 것 — 원정이면 cleanCards로 다듬은 덱)
    "isAI": false
  },
  "p1": {                          // 컴퓨터
    "name": "AI",
    "group": "G1",
    "cards": { … },
    "isAI": true,
    "ai": "normal" | "hard"        // 원정 판에는 이 열쇠가 없다
  },
  "rules": { "defAll": 1, "name": "…", "text": "…", "who": "…" },   // 원정 판에만: 용 · 빈 자리 규칙 하나 + 이름 · 글 · 누구(30 · 120 · 30자)
  "log": [ … ],                    // 사람 기기의 판 기록(vlog) 앞 5000개 — 모양은 판 엔진의 것 그대로
  "claim": { "won": true, "turns": 17 }   // 기기가 말한 결과(turns는 +rep.turns || 0, 내림하지 않음)
}
```

- 키 차례는 위와 같다(JSON 글이 JS와 글자까지 같아야 한다 — 서버 계획 S2).
- 검산 결과 `res` = `{ winner: 0 | 1, turn, broken: [카드 id …], kills }` 또는 `{ error: "글" }`. `winner === 0`이면 사람이 이긴 판.
- 판 기록의 다른 칸(`uid · mode · trial · group · stage · at · slot · water · arcade · seed · top · orb · end · state · ai · job · claim · kept · pairOut · srvOut`)의 뜻은 `Rewards.cs` 머리 주석과 `js/rewards.js`.
