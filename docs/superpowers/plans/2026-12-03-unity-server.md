# ETHERION C# 서버 (설계 5단계) 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Node 서버(`server/*.js`)가 하는 일을 모두 ASP.NET Core(net10.0) 서버 `Etherion.Server`로 옮긴다. 규칙 · 경제는 `Etherion.Core` 한 벌만 쓴다. 지금 JS 클라이언트를 옛 HTTP API 그대로 붙여 계정 · 상점 · 교역 · 대전 · 검산이 모두 도는 것을 보이고, 그 위에 WebSocket을 더한다. 오라클 기계의 옆 포트에 운영 `db.json` 복사본으로 띄운다.

**Architecture:**
- `Etherion.Core`에 **메타 규칙**(Store · 경제 · 교역 · 레벨 · 보상 · 합성 · 퀘스트 · 순례 · 원정 규칙)을 `Runtime/Meta/`로 옮긴다. 계획 1이 "다음 계획 'Core 메타 규칙'"으로 미룬 일인데, 이것을 쓰는 곳이 서버뿐이라 이 계획의 앞 절(B)로 넣는다. JS 정답지(`tools/oracle/meta_record.js`)와 호출마다 같은 사용자 데이터가 나오는지 견준다.
- 서버 = `dotnet/Etherion.Server`(ASP.NET Core 최소 API). 요청 처리 · 저장 · 암호 · 판 · 방 · 대기실 · 중계 · 봇 · 메일 · 관리자 · 백업 · 속도 제한. 규칙은 Core를 부른다. 저장은 **저장소 인터페이스** 뒤, 첫 구현은 지금 `db.json` 그대로.
- 안쪽은 **커서가 붙은 사건 흐름**(방 `ver` · 판 `ver/ln/en` · 대기실 `n/nv` · 중계 `n`). 옛 롱폴 API와 WebSocket은 같은 흐름을 내주는 두 출입구다.
- 확인은 세 겹: (1) xUnit(`Etherion.Server.Tests`, Core 메타는 `Etherion.Core.Tests/Meta`), (2) **기존 `tools/*/test.js`를 고치지 않고** 새 서버에 돌리는 껍데기 `tools/csharp_server/run.js`, (3) 같은 요청을 Node 서버와 C# 서버에 보내 답을 견주는 `tools/csharp_server/dual.js`.

**Tech Stack:** .NET 10 SDK, ASP.NET Core(net10.0), Core = netstandard2.1 · C# 9 · Newtonsoft.Json 13.0.3, xUnit, Node 22(정답 기록 · 옛 시험 · 견줌), headless Chrome(클라이언트 끝까지 시험).

**Spec:** `docs/superpowers/specs/2026-12-02-unity-migration-design.md` — 4장(계정 이어 받기) · 5.3(통신) · 5.5(저장) · 6.5(C# 서버) · 6.6(업데이트) · 7장(메타 규칙 정답지) · 8장 5단계. 앞 계획의 결정 `docs/unity/RULINGS.md`(특히 "다음 계획으로 넘긴 것 → 서버 계획").

**범위:**
- 이 계획 = 설계 8장 5단계 전부 + 2단계에서 미룬 메타 규칙.
- **끝났다는 것(설계 8장):** JS 클라이언트로 계정 · 상점 · 교역 · 대전 · 검산이 모두 돎. 확인 수단 = Task 21의 옛 시험 묶음 + 클라이언트 끝까지 시험 + Task 24의 오라클 옆 포트 실행.
- 하지 않는 것: PostgreSQL 구현과 `db.json` 가져오기 도구(설계 5.5 — 실서버로 갈 때), 데이터 묶음 내려주기 · 최소 앱 버전(7단계 전환), 여러 대로 늘리기, Unity 클라이언트 쪽 WebSocket 붙이기(6단계), Caddy 바꾸기(전환 날).
- 정적 파일 내주기는 설계 6.5에서 "없애는 것"이지만 **전환 기간 어댑터**로 둔다(JS 클라이언트가 이 서버에서 받아 열려야 끝 기준을 볼 수 있다). 전환 뒤 어댑터와 함께 지운다.

## Global Constraints

- 기준 커밋 `b7deed93`의 `js/` · `server/`가 정답이다. `js/` · `index.html` · `server/` · `tools/balance/harness.js`는 **고치지 않는다**(시험 `Baseline_JsUnchanged`). 정답 기록기는 `server/rules.js`의 `load()`를 **읽어 부르기만** 한다.
- 기존 `tools/*/test.js`도 고치지 않는다. 새 서버에 돌리는 것은 껍데기(`tools/csharp_server/`)가 맡는다.
- Core 규칙(계획 1)과 같은 규칙: Core 소스는 `unity/Packages/com.etherion.core/Runtime/**`만, netstandard2.1 · C# 9 · Nullable disable, UnityEngine 참조 금지, 외부 의존성은 Newtonsoft.Json뿐, static 가변 상태 금지, 정렬은 `JsSort.Stable`, 문자열 비교는 `string.CompareOrdinal`, 실수 → 정수는 `JsMath`만, 숫자 → 글은 `JsMath.NumberToString`. Core를 고치면 `dotnet test dotnet/Etherion.sln`과 `dotnet run --project dotnet/Etherion.Tools -c Release -- parity`(마지막 줄 `PARITY OK`)가 그대로 통과해야 한다.
- 메타 규칙은 **시계와 난수를 인자로** 받는다(`IMetaClock` · `Func<double>` — JS `Date.now()` · `Math.random()` 자리). Core 소스 검사가 `DateTime.Now` · `new Random`을 막는다(R50).
- 서버는 **한 프로세스**, 규칙 호출 · DB 고치기는 **단일 큐**(`Serial`, 설계 6.5)에서만. 롱폴 · WebSocket의 기다림은 큐 밖에서 한다.
- 서버의 오류 글 · 응답 모양 · 필드 이름은 Node와 **똑같이** 한다(JS 클라이언트가 그 글을 화면에 띄우고, 옛 시험이 그 모양을 본다). 바꾸고 싶은 것이 보이면 고치지 말고 `docs/unity/QUIRKS.md`에 서버 절을 만들어 적는다.
- `server/data/` · `server/config.json` · 암호 원문 · 운영 `db.json` 복사본은 커밋하지 않는다. 시험용 열쇠 · 해시는 시험 안에서 만들거나 시험용이라고 적은 고정물로만.
- 서버는 invariant 문화권으로 돈다(`CultureInfo.DefaultThreadCurrentCulture = InvariantCulture`, RULINGS "문화권").
- 커밋 메시지는 한국어, 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. 큰 Task마다 커밋.
- 이 계획의 결정 기록은 `docs/unity/RULINGS.md`에 "서버 계획" 절(S1~)로 잇는다.

## 미리 정한 것 (S1~S8)

- **S1 사용자 데이터 = JSON 객체 그대로(`JObject`).** 사용자 기록은 기기 칸(`soft`, 200개 · 1MB)이 마음대로 붙는 열린 가방이고, 전환 날 문제가 생기면 Node로 되돌릴 수 있어야 한다(C#이 쓴 `db.json`을 Node가 그대로 읽음). 그래서 Core 메타 규칙은 `JObject u`를 JS처럼 고친다(키 차례 · 없음/`null` · 숫자 모양이 JS와 같게). 화면 · 서버가 읽기 편하도록 형 있는 읽기 도우미(`UserView`)만 둔다. 대전 상태(계획 1)의 "명시적 클래스" 원칙과 다른 까닭: 대전 상태는 닫힌 모양이고 사용자 기록은 열린 모양이다. PostgreSQL로 갈 때도 사용자 = jsonb + 뽑은 열이 자연스럽다.
- **S2 JSON 쓰기 = `JsJson.Stringify`.** Node `JSON.stringify`와 같은 글자(키 차례 그대로, 한글은 그대로, 제어 글자 · `"` · `\`만 이스케이프 — U+2028/2029는 그대로, 숫자는 `JsMath.NumberToString`, `NaN`/`Infinity` → `null`). `db.json` · 응답 · 정답지 견줌이 모두 이것을 쓴다. 읽기는 Newtonsoft(`FloatParseHandling.Double`, `DateParseHandling.None`).
- **S3 scrypt는 직접 구현**(RFC 7914: PBKDF2-HMAC-SHA256 + Salsa20/8 BlockMix · ROMix, 약 120줄, `Etherion.Server/Crypto/Scrypt.cs`). 바깥 꾸러미를 들이지 않는다. Node `crypto.scryptSync(pw, salt, 32)`의 `salt`는 **hex 글자 그대로의 UTF-8 바이트**다(풀지 않음). RFC 시험 벡터 + Node가 만든 벡터로 확인.
- **S4 서버 판(온라인 대전) · 검산은 일꾼 프로세스 없이** 서버 안의 작업 스레드에서 Core를 부른다(Node는 규칙 문맥 `G`가 하나라 fork했다 — Core는 인스턴스라 필요 없다, 계획 1 Task 16 병렬 시험). 판마다 차례(이전 다시 두기가 끝난 뒤 다음)는 지킨다. 검산 시간 상한 120초 · 서버 판 다시 두기 20초는 `CancellationToken` 대신 "넘으면 그 결과를 버리고 오류로" 한다.
- **S5 판 기록 글(`mLog`, R38).** Core에 선택 사항인 글 받이(`IMatchLog`, 기본 null)를 두고 JS `game.js` `log()`가 부르는 자리에서 같은 글을 넣는다. 받이가 null이면 아무 일도 안 해 parity에 영향이 없다. 정답은 기록기가 online 묶음에 `G.log`를 함께 남겨 견준다(Task 16).
- **S6 정적 파일은 어댑터.** `--web <폴더>`(기본 저장소 뿌리)에서 Node와 같은 목록(`index.html` · `privacy.html` · `terms.html` · `css` `js` `img` `audio` `fonts`, 건너뛸 폴더 같음)만 내준다. ETag · `?v=` 꼬리표 · br/gzip은 Node와 같은 규칙. 전환 뒤 지운다.
- **S7 옆 포트 시험 서버는 바깥에 열지 않는다.** `127.0.0.1:8788`에만 붙고 맥에서 `ssh -L`로 들어가 시험한다. 오라클 방화벽 · Caddy를 건드리지 않는다. 복사한 `config.json`의 `mail`은 지운다(시험 서버가 실사용자에게 메일을 보내지 않게 — 코드는 서버 기록에 찍힘). 봇 수는 0으로.
- **S8 메타 정답지의 시계 · 난수.** 기록기는 `server/rules.js`의 vm 문맥에서 `Date.now`를 시나리오 시계로, `Math.random`을 시드 `mulberry32`로 바꿔 끼운다. C#은 같은 시계 · 같은 `Mulberry32` 흐름을 받는다. 그래서 같은 시나리오면 뽑기(상점 · 수레바퀴 · 합성 · 순례 · 퀘스트)까지 같다.

## Review Focus

1. **기존 사용자가 로그인을 못 함(설계 2장 실패):** 운영 해시 모양 `scrypt$<salt hex>$<hash hex>` · 관리자 `adminHash` · 이메일 HMAC 열쇠 · AES-GCM 암호문을 C#이 그대로 받는다. → Task 2 `Scrypt_MatchesNodeVectors`, `EmailCrypto_DecryptsNodeCiphertext`, Task 24에서 운영 복사본의 실제 계정 몇 개를 비밀번호 없이 확인(해시 모양 · 이메일 풀기만).
2. **C#이 쓴 `db.json`을 Node가 읽음(되돌리기 길):** → Task 3 `JsonDb_RoundTrip_ByteEqual`(Node가 쓴 파일을 읽고 다시 쓰면 바이트가 같음), Task 21 `dual.js`의 "C# 뒤 Node로 켜기".
3. **같은 카드 마지막 1장 · 겹친 입찰:** 단일 큐. → Task 4 `Serial_ConcurrentBuys_OneWins`.
4. **`/api/ops` 다시 보낸 작업:** `cid`/`seq`로 한 번만. → Task 14 `Ops_ResentSeq_AppliedOnce`.
5. **상대에게 숨길 것:** 서버 판 소식에 상대 손패 · 덱 · 뒷면 마법이 없음. → Task 17이 `tools/match/test.js`의 `leak` 검사를 새 서버에 그대로 돌림.
6. **메타 규칙 뽑기:** 상점 · 수레바퀴 · 합성 · 순례의 난수 차례가 JS와 같음. → Task 12 메타 parity 문턱.

---

## File Structure

```
dotnet/Etherion.sln                              + Etherion.Server · Etherion.Server.Tests
dotnet/Etherion.Server/
  Etherion.Server.csproj                         net10.0 web, Core 참조, Data/를 출력에 복사
  Program.cs                                     명령 줄(serve · admin) · 앱 짜기
  Config/ServerConfig.cs                         config.json 읽기 · 처음 값 · 열쇠 만들기 · 명령 줄 덮기
  Crypto/Scrypt.cs · Passwords.cs · EmailCrypto.cs · Tokens.cs
  Json/JsJson.cs                                 (Core에 두면 서버 · 시험이 함께 씀 → Runtime/Meta/JsJson.cs)
  Store/IStores.cs                               저장소 인터페이스 (Users · Sessions · AuthBox · Trade · Orders · Notices · Shop · Matches · Bots · Meta)
  Store/JsonDb.cs                                db.json 구현 (읽기 · 300ms 미뤄 쓰기 · tmp+rename · 600 · 하루 백업)
  Core/Serial.cs                                 단일 큐
  Core/Limits.cs                                 속도 제한 표 · ipOf · insideIp · adminPlaceOk
  Core/Snapshot.cs                               strip · snapshot · unread
  Core/Log.cs                                    [hh:mm:ss] 기록 (Node와 같은 줄 모양 — 옛 시험이 서버 출력을 읽음)
  Api/HttpApi.cs                                 경로 → 처리 (Node server.js 704–746과 같은 차례 · 같은 응답)
  Api/WsApi.cs                                   /ws (Task 22)
  Features/Accounts.cs · Auth.cs · Mailer.cs · Billing.cs
  Features/Ops.cs · Trade.cs · Verify.cs(검산 큐)
  Features/Matches.cs · MatchLog.cs · Rooms.cs · Lobby.cs · Relay.cs
  Features/Bots/BotRunner.cs · BotBrain.cs · BotNames.cs · BotPlan.cs
  Features/StaticFiles.cs                        전환 기간 어댑터 (S6)
  Features/Streams.cs                            커서 사건 흐름(기다림 · 깨우기)
dotnet/Etherion.Server.Tests/                    xUnit — 단위 시험 + 서버를 메모리 안에서 띄운 HTTP 시험(WebApplicationFactory)
  Fixtures/node_vectors.json                     Node가 만든 시험용 암호 벡터 (시험 열쇠만)
unity/Packages/com.etherion.core/
  Data/meta.json                                 경제 · 교역 · 레벨 · 보상 · 합성 · 퀘스트 · 순례 · 원정 표 (Task 5)
  Runtime/Meta/                                  MetaCtx · JsJson · JsObj 도우미 · Store · Economy · Level · Trade · Rewards · Expedition · Pilgrim · Fusion · Quests · Invite
  Runtime/Flow/IMatchLog.cs                      판 기록 글 받이 (S5)
dotnet/Etherion.Core.Tests/Meta/                 메타 parity · 단위 시험
dotnet/Etherion.Parity/GoldenMeta.cs             메타 정답 읽기 · 견줌
tools/oracle/meta_record.js · meta_scenarios.js  메타 정답 기록기 (S8)
tools/oracle/golden/smoke/meta.jsonl             커밋하는 작은 메타 묶음
tools/csharp_server/
  run.js                                         옛 시험을 새 서버에 돌리는 껍데기
  match_shim.js                                  tools/match/test.js용 makeMatches 대역(새 서버의 시험 고리로)
  crypto_vectors.js                              Node 벡터 만들기
  dual.js                                        Node ↔ C# 같은 요청 견줌
  client_e2e.js                                  headless Chrome: 진짜 JS 클라이언트로 계정 · 상점 · 교역 · 대전 · 검산
  all.sh                                         위 전부 한 번에
tools/deploy_oci.sh                              + csharp-deploy · csharp-status · csharp-refresh-db · csharp-stop · csharp-logs · csharp-tunnel
docs/SERVER_CS.md                                새 서버 켜기 · 설정 · 짜임 · 시험 · 배포
```

---

## A. 바탕

### Task 1: 프로젝트 뼈대 · 설정 · `/api/hello`

**Files:** Create `dotnet/Etherion.Server/*` (csproj · Program.cs · Config/ServerConfig.cs · Api/HttpApi.cs의 hello만), `dotnet/Etherion.Server.Tests/*`; Modify `dotnet/Etherion.sln`, `.gitignore`(필요하면).

- [ ] 시험 먼저: `Config_FirstRun_WritesDefaultsAndKeys`(없는 config.json → Node `DEFAULT_CONFIG`와 같은 키 + 무작위 `adminPassword` + 64자 hex `secret`/`emailEncKey`, 파일 권한 600), `Config_KeepsUnknownKeys`(있는 키 · 모르는 키 보존, 열쇠만 덧붙임), `Config_CliOverrides`(`--port` `--data` `--config` `--no-open` `--host`, 환경 변수 `PORT`), `Hello_SameShape`(`{ok, etherion, version, now, auth:{code, mail, emailRequired, pwMin}, legal}` — 값은 Node server.js 717 · auth.js `LEGAL`).
- [ ] 구현: Kestrel을 `cfg.host:cfg.port`에, 문화권 invariant, Core `GameData.Load`(기본 `unity/Packages/com.etherion.core/Data`, 배포본은 출력 폴더의 `Data/`, `--gamedata`로 바꿈). 켤 때 Node처럼 머리 글(주소 · 데이터 · 규칙 카드 수 · 관리자 · 메일)을 찍는다.
- [ ] `dotnet test dotnet/Etherion.sln --filter "Category!=Slow"` 통과, 커밋.

### Task 2: 암호 — scrypt · HMAC · AES-GCM · 토큰

**Files:** Create `Crypto/Scrypt.cs` · `Passwords.cs`(hashPw · checkPw — `scrypt$salt$hash`) · `EmailCrypto.cs`(normEmail · emailKey · encEmail · decEmail · mask) · `Tokens.cs`(tokenKey = sha256 hex, 새 토큰 24바이트 base64url, timing-safe 비교); `tools/csharp_server/crypto_vectors.js`; `Etherion.Server.Tests/Fixtures/node_vectors.json`.

- [ ] `crypto_vectors.js`: 시험용 암호 · 소금 · 열쇠(모두 시험이라고 적은 값)로 Node가 만든 scrypt 해시 20개(한글 · 빈 암호 · 긴 암호), `HMAC("email:"+주소)` 10개, `encEmail` 암호문 10개, mask 10개, `tokenKey` 5개를 JSON으로.
- [ ] 시험 먼저: `Scrypt_Rfc7914Vectors`, `Scrypt_MatchesNodeVectors`, `CheckPw_RejectsBadShape`(접두 · 길이 · hex 아님), `EmailKey_MatchesNode`, `EmailCrypto_DecryptsNodeCiphertext`, `EmailCrypto_NodeDecryptsOurs`(시험 안에서 node를 불러 푼다 — node 없으면 건너뜀), `NormEmail_SameAsNode`(auth.js 정규식 경계 사례), `Mask_SameAsNode`.
- [ ] 구현 · 통과 · 커밋. (`HmacStream` dispose — RULINGS 넘김 목록 — 도 이 Task에서 고치고 parity 확인.)

### Task 3: 저장소 인터페이스 + `db.json` 구현 + `JsJson`

**Files:** Create `Runtime/Meta/JsJson.cs`(Core — 메타 정답지도 씀), `Store/IStores.cs`, `Store/JsonDb.cs`.

- [ ] 인터페이스(설계 5.5 — 파일 전체를 한 덩어리로 다루지 않는다):
  - `IUsers`(Get · Has · Put · Remove · All · Count — 값은 `JObject`, S1)
  - `ISessions`(토큰 해시 → `{uid, at, seen, clients}`)
  - `IAuthBox`(emails · codes · tickets · nameHold)
  - `ITradeStore`(Store `db.trade` 덩어리 — 교역 규칙이 통째로 다룸, Core에 넘기는 `JObject`)
  - `IOrders`(orders · paidTid · gone)
  - `INotices`(`{ver, list}`)
  - `IShop`(stock · shop)
  - `IMatchStore`(`db.matches` — 검산 판), `IBotStore`(`db.bots`)
  - `IMeta`(v · created · rev · adminTag · 모르는 맨 위 키)
  - `IDbWriter`(MarkDirty · WriteNow).
  - Core 메타 규칙은 Node처럼 `Store.data` 하나를 본다 → `JsonDb`는 맨 위 `JObject` 하나를 갖고, 각 저장소는 그 안의 자리를 보는 얇은 창이다. PostgreSQL 구현은 저장소마다 따로 짠다(이번 범위 밖) — 그때 Core가 보는 `JObject`는 요청마다 불러온 사용자들로 만든다.
- [ ] 시험 먼저: `JsJson_MatchesNodeStringify`(Node로 만든 까다로운 값 묶음 — 한글 · 이모지 · 제어 글자 · U+2028 · 1e21 · 0.1+0.2 · -0 · 큰 정수 · 빈 객체 · 키 차례), `JsonDb_RoundTrip_ByteEqual`(Node 서버가 쓴 시험 db.json을 읽어 그대로 쓰면 같은 바이트), `JsonDb_Missing_Empty`(emptyDB 모양), `JsonDb_Broken_Throws`(Node처럼 켜기를 멈춤), `JsonDb_Debounce300_AtomicWrite_Mode600`, `JsonDb_DailyBackup_Keep`(`backup/db-YYYY-MM-DD.json`, 최근 `backupKeep`), `JsonDb_SessionNullOnWrite`(Node 134), `Rev_IncrementsOnMarkDirty`.
- [ ] 구현 · 통과 · 커밋.

### Task 4: 단일 큐 · 속도 제한 · HTTP 틀

**Files:** Create `Core/Serial.cs` · `Core/Limits.cs` · `Core/Log.cs`; Modify `Api/HttpApi.cs`.

- [ ] 시험 먼저: `Serial_ConcurrentBuys_OneWins`(같은 마지막 1장을 동시에 32번 → 1번만), `Limits_Table_SameAsNode`(server.js `LIMITS` + auth · rooms · match · lobby · relay 한도 — 숫자 그대로), `Limits_SlidingWindow_LocalAllowance`, `IpOf_LoopbackUsesLastForwarded`(server.js 178–183), `InsideIp_Tailnet`, `Http_SecurityHeaders`, `Http_BodyTooBig_400`, `Http_BadJson_400Msg`, `Http_NoSession_401Msg`, `Http_UnknownRoute_404Msg`, `Http_Exception_500Msg`(글 Node 그대로), `Http_Options_204`.
- [ ] 구현: 요청마다 `Serial` 안에서 처리하되 롱폴은 처리 함수가 "기다림"을 돌려주면 큐를 놓고 기다린다. 10분마다 묵은 제한 기록 지우기.
- [ ] 통과 · 커밋.

## B. Core 메타 규칙 (계획 1이 미룬 2단계의 나머지)

### Task 5: 메타 표 내보내기

**Files:** Modify `tools/oracle/export.js`(메타 표 절 추가 — 기존 출력 파일은 바이트 그대로), Create `Data/meta.json`, Modify `Runtime/Data/GameData.cs`(있으면 `meta.json` 읽기 — 없어도 대전 규칙은 됨), Create `Runtime/Meta/MetaTables.cs`.

- [ ] 내보낼 것: `server/rules.js`가 읽는 파일들의 메타 전역 — `ECON` · `PRICE_OVERRIDE` · `SHOP_FLAT` · `SHOP_GRADE_PRICE` · `SHOP_VALUE` · `SHOP_STOCK` · `SHOP_SELL_RATE` · `UPGRADE_COST` · `UPGRADE_SEALS` · `TRADE` · `LEVEL` · `PILGRIM` · `REWARD` · `RARE_FUSE` · `ORB` · `QUEST` · `QM` · `QUEST_DAILY` · `QUEST_WEEKLY` · `TITLES` · `AC` · `ACHIEVEMENTS` · `ACH_TIER` · `TRIAL` · `DRAGONS` · `VOID_SEAT` · `EXP_LEN` · `EXP_BONUS_GOLD` · `ADMIN_ID` · `GUEST_ID` · `REG_MAX_FLAGS` · `OPEN_PLAY` 와 상점 · 강화 표가 부르는 카드별 값(`shopPrice` · `stockMax` · `maxCopiesOf` · `cardPrice` 결과를 카드마다 미리 계산한 표 — 함수 몸을 옮기기보다 결과 표가 안전한 것은 표로, 규칙인 것은 Task 7~11에서 옮김. 어느 쪽인지 `manifest.meta`에 적는다). 함수 값은 내보내지 않는다(계획 1의 `functions` 목록처럼 이름만).
- [ ] 시험 먼저: `MetaTables_Load`(키 · 수), `Export_OldFilesUnchanged`(meta 절을 더해도 `cards/*` · `rules.json` · `tables.json` · `keywords.json` · `decks.json` 바이트 그대로 — `tools/oracle/test.js`에 같은 지킴이).
- [ ] `parity` 통과 확인, 커밋.

### Task 6: 메타 정답 기록기

**Files:** Create `tools/oracle/meta_record.js` · `tools/oracle/meta_scenarios.js`, `tools/oracle/golden/smoke/meta.jsonl`, Modify `tools/oracle/README.md` · `tools/oracle/test.js`.

- [ ] 기록기: `server/rules.js` `load()`로 규칙 문맥을 만들고(S8 — `Date.now` · `Math.random` 바꿔 끼우기, `Store.data` = 시나리오의 빈 DB, `Store.user` = 지금 사람, `Store.save` = 아무것도 안 함), 시나리오 시드마다 사람 2~6명을 Node `register`와 같은 길(`Store.register`)로 만들고 무작위 호출을 이어 간다:
  - `OPS` 전부(server.js 362–373 — 관리자 · 필멸자 거름 포함, `runOp`의 거름은 C# 서버가 하므로 여기서는 Store 함수를 바로)
  - `TradeLocal` 전부(`TRADE_FNS` + `liveResult` · `sweep` · `prune`)
  - 판 길: `matchStart` → `matchArcade`/`wheelSpin` → `matchEnd` → (검산 결과를 기록된 판에서 가져와) `matchSettle`, 온라인 `matchSrvEnd`, `matchSweep`
  - `refundAllRetiredUpgrades` · `inviteApply` · `pilgrimClaim`(오늘 · 어제 · 틀린 날)
  - 시계를 하루 · 한 주 · 시즌 경계로 건너뛰는 호출
- [ ] 한 줄 = `{scn, i, now, fn, target, args, rng: 이 호출 전 난수 위치, result, after: {바뀐 사용자들의 JSON, trade?, stock?, shop?, matches?, notices?}}` (`JsJson` 글자 그대로 — S2).
- [ ] 덮개: 함수마다 · 실패 글마다 몇 번 나왔는지 `meta_coverage.json`. 문턱 = 모든 함수가 성공 · 실패 양쪽으로 나옴(실패 길이 없는 함수는 목록에 적음).
- [ ] smoke(시나리오 40개)는 커밋, 큰 묶음(2,000개)은 gitignore. `tools/oracle/test.js`에 기록기 결정성(두 번 돌려 같은 바이트) 시험.
- [ ] 커밋.

### Task 7: 메타 바탕 + Store(`js/store.js`)

**Files:** Create `Runtime/Meta/MetaCtx.cs`(GameData · 맨 위 db `JObject` · 시계 · 난수 · 지금 사람), `Runtime/Meta/Js.cs`(JObject 위 JS 뜻 도우미: 참 거짓 · `x || 0` · `+x` · `String(x)` · `Object.keys` 차례 · `delete`), `Runtime/Meta/Store.cs`; `Etherion.Parity/GoldenMeta.cs`; `Etherion.Core.Tests/Meta/MetaParityTests.cs`.

- [ ] 시험 먼저: `Meta_Store_MatchesGolden`(smoke의 store 함수 줄 — 결과 · after 글자 같음), `Meta_PortedSet`(아직 안 옮긴 함수의 줄은 건너뛰고 수를 보고 — 계획 1의 Ported 틀과 같음), `Meta_NoStaticState`(소스 검사).
- [ ] 옮길 것: store.js 전부(starterCollection · cleanCards · allCards · register · login(관리자 계정 만들기 길) · ownedCount · ownsGroup · deck · starter · validateDeck · saveDeck · draft · setDraft · clearDraft · draftAdd · deckPlayable · grantCard · grantGroup · revokeGroup · grantAllCards). 채팅 · `connect` · `load/save`(기기 쪽)는 빼고 목록에 적음.
- [ ] 통과 · `parity` 통과 · 커밋.

### Task 8: 경제 · 레벨(`js/economy.js` · `js/level.js`)

- [ ] 시험 먼저: `Meta_Economy_MatchesGolden`, `Meta_Level_MatchesGolden`.
- [ ] 옮길 것: gold · addGold(장부 `ledger`) · buyCard · deckUse · sellable · sellCard · shopOwned · stockLeft · restock · shopCfg · shopState · shopOpen · shopMax · shopSet · shopStock · seals · addSeals · upgradeFree · upgradeCheck · upgradeCard · refundRetiredUpgrades · refundGoneCards · fixMovedCards · refundAllRetiredUpgrades, 가격 함수들, level.js의 LEVEL 계산 · xp · addXp(그리고 level.js가 덮어쓰는 `Store.addGold`의 뜻 — 덮어쓴 뒤의 함수가 정답).
- [ ] 통과 · 커밋.

### Task 9: 교역(`js/trade.js` `TradeLocal` 서버 쪽)

- [ ] 시험 먼저: `Meta_Trade_MatchesGolden`(게시판 · 경매 · 맡김 · 기한 정산 · 실시간 `liveSettle`/`liveResult` · 소식).
- [ ] 옮길 것: `TA` 도우미 전부, `TradeLocal`의 server=true 길 전부(board · get · mine · held · notices · readAll · create · offer · withdraw · accept · cancel · forceEnd · liveSettle · liveResult · sweep · prune). 기기 쪽 `TradeHttp` · 화면은 빼고 목록에 적음.
- [ ] 통과 · 커밋.

### Task 10: 보상 · 원정 · 순례 · 합성(`rewards.js` · `expedition.js` 규칙 · `pilgrim-rules.js` · `fusion.js`)

- [ ] 시험 먼저: `Meta_Rewards_MatchesGolden`(matchStart · matchArcade · wheelSpin · matchEnd(검산 대기열 `queued` · `job` 모양) · matchSettle · matchSrvEnd · matchSweep · `_pairEnd` · 하루 상한 · 덱 검사), `Meta_Pilgrim_MatchesGolden`, `Meta_Fusion_MatchesGolden`, `Meta_ExpeditionRules_MatchesGolden`(검산이 쓰는 `DRAGONS` 판 규칙 · `_checkExp`).
- [ ] `matchEnd`가 만드는 검산 일(`m.job` — seed · p0 · p1 · log · rules)은 Task 15의 C# 검산이 그대로 받는 모양이다. 모양을 `docs/SERVER_CS.md`에 적는다.
- [ ] 통과 · 커밋.

### Task 11: 수첩(`js/quests.js`) — 퀘스트 · 업적 · 도감 · 칭호 · 시즌 등급 · 초대

- [ ] 시험 먼저: `Meta_Quests_MatchesGolden`(questEvent · questMatch · questSync · questClaim · questReroll · starClaim · achClaim · bookClaim · titleSet · rankClaim · rankMatch · inviteParse · inviteApply · trialDeckOf).
- [ ] 통과 · 커밋.

### Task 12: 메타 parity 문턱

**Files:** Modify `dotnet/Etherion.Tools/Program.cs`(`parity meta` · `parity`가 메타도 돌림), `Etherion.Core.Tests/Meta/*`, `tools/oracle/README.md`, `docs/unity/RULINGS.md`.

- [ ] 문턱: 큰 메타 묶음 전부 Ported(건너뜀 0) · 모두 같음. `Meta_AllPorted`가 smoke에서 건너뜀 0. 기존 `PARITY OK`는 메타까지 포함해서 찍는다(`PARITY OK (meta N줄)`).
- [ ] `Core_HasNoForbiddenCalls`가 `Runtime/Meta`도 본다.
- [ ] 커밋.

## C. 서버 기능

### Task 13: 계정 — 가입 · 로그인 · 세션 · 메일 코드 · 계정 관리 · 메일 · 결제 장부

**Files:** `Features/Accounts.cs`(server.js 200–356 · 522–572) · `Auth.cs`(auth.js 전부) · `Mailer.cs`(mailer.js — console · resend · brevo · smtp 465 TLS) · `Billing.cs`(billing.js) · `Core/Snapshot.cs`.

- [ ] 시험 먼저(메모리 안 HTTP): 가입 글 · 이름 규칙 · 관리자 이름 막기 · 하루 3명 제한, 이름/이메일 + 암호 로그인 · 틀림 10/20번 잠금 · 기록에 없는 이름 · 이메일 원문이 남지 않음, 관리자 로그인(`adminHash` · 옛 `adminPassword` · 막힌 암호 · `adminFrom: tailnet` · 이름 바꿈 → 옛 admin 계정 옮김 · `adminSweep`), 필멸자 닫힘(`GUEST_OPEN=false` — 남은 필멸자 세션도 끝), 세션 30일/관리자 시간/10개 · 원문 토큰 열쇠 옮기기 · 6시간 정리, 스냅샷(`pw` · `email` 없음, `account`, 관리자는 `others`), 메일 코드(10분 · 한 번 · 5번 틀림 · 1분/시간/하루 한도 · 가입 표 30분), 계정 관리(code · email · password · logoutAll · delete — 맡긴 것 있으면 거절 · 이름 30일 막음), 결제 장부(꺼짐 · 주문 · 탈퇴 시 5년).
- [ ] 이 시험들은 `tools/auth/test.js` · `tools/admin/test.js`가 이미 보는 것과 겹친다 — 겹쳐도 둔다(C# 쪽만 돌릴 때의 빠른 고리).
- [ ] 메일 서버 기록 줄은 Node와 같은 모양(`코드 123456` — `tools/auth/test.js`가 서버 출력에서 읽음).
- [ ] 통과 · 커밋.

### Task 14: `/api/ops` · `soft` · `/api/trade` · 정산 시계

**Files:** `Features/Ops.cs`(server.js 358–433) · `Features/Trade.cs`(435–460).

- [ ] 시험 먼저: `Ops_Whitelist_SameAsNode`(`OPS` 표 · 거름 admin/adminOrGuest/noGuest/check/today/noTarget), `Ops_UnknownOrProtoName_Rejected`(`valueOf` · `constructor`), `Ops_ResentSeq_AppliedOnce`, `Ops_Max200`, `Ops_ClientsKeep12`, `Soft_Patch_Drop_Limits`(200개 · 1MB · 300KB · PROTECTED · SOFT_BAD · freshDrop), `Ops_TargetOtherUser_AdminOnly`, `Trade_Fns_Whitelist`, `Trade_LiveSettle_WaitsForPeer`(최대 20초, 200ms마다), `Sweep_Every20s`(TradeLocal.sweep + matchSweep).
- [ ] `logOp` 줄 모양 Node 그대로.
- [ ] 통과 · 커밋.

### Task 15: 컴퓨터 판 검산 + 보상

**Files:** `Features/Verify.cs`(server.js 462–501 · replay.js).

- [ ] 시험 먼저: `Verify_QueuedMatch_SettlesWithCoreReplay`(Task 6 기록기가 남긴 판 + `tools/replay_check.js`가 쓰는 판으로 승패 · 턴 · 부서진 카드 · 처치가 JS와 같음), `Verify_RestartRequeues`(`sent` 되돌림), `Verify_Timeout120_Error`, `Verify_ClaimMismatch_Logged`, `Verify_DragonRules`(원정 `rules`).
- [ ] 구현: 대기열은 `Channel`, 일은 작업 스레드에서 Core `Headless.Play(… replay …)`(replay.js와 같은 입력: seed · p0 · p1 · log · rules), 결과는 `Serial` 안에서 `matchSettle`.
- [ ] 통과 · 커밋.

### Task 16: 판 기록 글(mLog)

**Files:** Create `Runtime/Flow/IMatchLog.cs`, Modify `Runtime/Flow/MatchFlow.*.cs`(받이 부르기만), `tools/oracle/record.js`(online 묶음에 `log` 추가 — smoke만 다시 뽑음), `Etherion.Parity/GoldenOnline.cs`.

- [ ] 시험 먼저: `Online_LogText_MatchesGolden`(멈춘 자리마다 `G.log` 글 · cls 같음), `Parity_UnchangedWithNullSink`.
- [ ] `game.js` `log(` 33곳 중 규칙 절(1–1164)과 엔진이 부르는 곳만 — 화면 절의 것은 목록에 적고 뺀다.
- [ ] `parity` 통과 · 커밋.

### Task 17: 서버가 갖는 온라인 판

**Files:** `Features/Matches.cs`(match.js 전부), Core `Runtime/Online/ServerMove.cs`(`FromJson` — RULINGS 넘김 첫 일), `tools/csharp_server/movefuzz.js` + 시험.

- [ ] 시험 먼저: `ServerMove_FromJson_SameAcceptAsMatchworkJs`(퍼징 차이 — 무작위 · 경계 값 수 1만 개를 matchwork.js 규칙과 C#에 함께 넣어 bad/ok 같음), `Match_Limits`(300판 · 4000수 · 수 600/분), `Match_Timers`(멀리건 40초 · 자리 비움 90초 · cdone 600초 · 끝난 판 600초 — 시계 주입), `Match_PollCursor`(ver · ln · en, 20초), `Match_Coin_EventsAndHeads`, `Match_QuitAndForget`, `Match_OnEnd_CallsMatchSrvEnd`.
- [ ] 판 하나 안에서는 차례(앞선 다시 두기가 끝난 뒤), 판끼리는 나란히(S4).
- [ ] 통과 · 커밋.

### Task 18: 방 · 대기실 · 중계

**Files:** `Features/Rooms.cs`(rooms.js), `Features/Lobby.cs`(lobby.js), `Features/Relay.cs`(relay.js), `Features/Streams.cs`.

- [ ] 시험 먼저: rooms.js 요청 전부(list · create · join · quick · poll · flag · ready · chat · kick · leave · start · back · ping) · 제한(200방 · 24 · 32 · 200 · 60줄) · 비밀번호 scrypt · 깃발 가림 · 레벨/전적/덱 점수를 서버 값으로(Core `Grades` · `AiDeck.DeckScore` · 메타 Level) · 정리(45초 · 90초 · 방장 넘김), 대기실(100줄 · 50 · 45초 접속 수 · 같은 글 30초 · 공지 8개 · 4줄 · 300자 · 관리자만), 중계(open · join · send 차례 번호 · recv · kick · close · 상한).
- [ ] `Streams`: 방 · 판 · 대기실 · 중계가 "바뀜"을 알리는 한 가지 틀(버전 + 기다리는 이들 깨우기). 롱폴과 Task 22의 WebSocket이 같은 것을 쓴다.
- [ ] 통과 · 커밋.

### Task 19: 서버 봇

**Files:** `Features/Bots/*`(server/bots 전부).

- [ ] 시험 먼저: `Bots_Count_FromAdminOrConfigOrCli`(관리자 설정 `db.bots.want` > config `bots` > `--bots`, 1분마다 다시 읽음), `Bots_AccountsHidden`(`db.bots.ids`에만), `Bots_DeckScaledToFoe`(Core `AiDeck`), `Bots_SeesOnlyView`(봇 생각은 `ServerView`만 받음 — 손패 · 덱이 없는 판으로 Core 상태를 세움), `Bots_CoinDecisionsInOrder`, `Bots_Pace_Fast`(`ETHERION_BOT_FAST`).
- [ ] 생각(brain.js)은 Core `AiHard`를 `BOTS.deep` 값으로. 작업 스레드, 우선순위 낮음.
- [ ] `tools/bots/e2e.js`는 Task 21에서 새 서버에 돌린다.
- [ ] 통과 · 커밋.

### Task 20: 정적 파일(전환 기간 어댑터, S6)

- [ ] 시험 먼저: 목록 밖 404 · 대소문자 돌아 들어오기 막기 · 깨진 `%` 400 · ETag/304 · `?v=` 꼬리표면 1년 고정 · 그림 10분 · br/gzip · index.html에 꼬리표 넣기.
- [ ] 통과 · 커밋.

### Task 21: 옛 JS 시험 · 견줌 · 진짜 클라이언트로 끝까지 — **5단계 끝 기준**

**Files:** Create `tools/csharp_server/run.js` · `match_shim.js` · `dual.js` · `client_e2e.js` · `all.sh`; 서버에 `--test-hooks`(시험에서만 — 판 바로 만들기 `/api/test/match`, 시계 앞당기기) 추가.

- [ ] `run.js <test.js>`: `child_process.spawn/spawnSync`를 감싸 `[server/server.js, …인자]`를 `dotnet <Etherion.Server.dll> …인자`로 바꿔 시험을 그대로 돌린다(`server/admin.js` · `server/backup.js`는 파일 도구라 Node 그대로 — 같은 파일 모양이라 C# 서버와 함께 돈다). `tools/match/test.js`처럼 `server/match.js`를 프로세스 안에서 부르는 시험은 모듈 해석을 `match_shim.js`(같은 `makeMatches` 모양 — 새 서버의 시험 고리를 부름)로 돌린다.
- [ ] 돌릴 것: `tools/auth/test.js` · `tools/admin/test.js` · `tools/rooms/test.js` · `tools/rooms/e2e.js` · `tools/match/test.js` · `tools/resume/test.js` · `tools/replay_check.js` · `tools/bots/e2e.js`. 통과 못 하면 서버를 고친다(시험은 고치지 않는다). 정말 Node만의 것(예: 프로세스 이름)이면 그 단언 하나를 `run.js`의 알려진 차이 목록에 까닭과 함께 적는다.
- [ ] `dual.js`: Node 서버와 C# 서버를 같은 config · 같은 db.json 복사본으로 띄워 같은 요청 줄(가입 · 로그인 · 덱 · 상점(난수 없는 것) · 교역 · 계정 · 방 · 대기실 · 실패 길 전부)을 보내고, 토큰 · 시각 · uid 같은 가릴 것만 가린 응답과 끝 db.json을 견준다. 그다음 C#이 쓴 db.json으로 Node를 켜 로그인 · 스냅샷이 같은지(되돌리기 길, Review Focus 2).
- [ ] `client_e2e.js`: headless Chrome(폰 흉내 · 소리 끔 `etherion.pref.bgm/sfx = "off"`)으로 C# 서버가 내준 진짜 게임에 들어가 — 가입 → 덱 저장 → 상점 사기/팔기 → 둘째 사람과 교역소 거래 · 실시간 교역 → 컴퓨터와 한 판(이어서 검산 · 보상이 들어오는지) → 방 만들어 둘이 서버 판 한 판 — 을 끝까지 한다.
- [ ] `all.sh`가 모두 돌리고 마지막 줄 `CSHARP SERVER OK`.
- [ ] 커밋.

### Task 22: WebSocket

**Files:** `Api/WsApi.cs`, `tools/csharp_server/ws_test.js`.

- [ ] `/ws` 하나(로그인 토큰은 첫 메시지 `{t:"auth", token}`). 메시지:
  - 받기: `{t:"sub", ch:"room"|"match"|"lobby"|"relay", …커서}` → 커서보다 새 것이 생길 때마다 `{t:<ch>, …}`(옛 롱폴의 답과 같은 몸)
  - 보내기: `{t:"req", id, path:"/api/…", body}` → `{t:"res", id, status, body}`(HTTP 처리와 같은 함수 — 계정 · ops · 교역도 이 길로 됨)
  - 다시 연결하면 `sub`의 커서부터 이어 받는다(폰 앱 전환).
- [ ] 시험 먼저: `Ws_SubMatch_PushesSameNewsAsPoll`, `Ws_Reconnect_ResumesFromCursor`, `Ws_Req_SameAsHttp`, `Ws_LimitsApply`, `Ws_AuthRequired`, `Ws_AdminFromTailnet`. Node 22 내장 `WebSocket`으로 한 판을 끝까지 두는 `ws_test.js`.
- [ ] 통과 · 커밋.

### Task 23: 관리자 명령 · 백업

- [ ] `Etherion.Server admin set <이름> | show`(server/admin.js와 같은 config 모양 · 같은 검사 · `ETHERION_ADMIN_PW`), `Etherion.Server backup [--out] | list | restore`(server/backup.js와 같은 묶음 — 같은 tar 길 · 같은 안전 검사). 옛 Node 도구와 서로 바꿔 써도 되는지 시험.
- [ ] `tools/admin/test.js`를 `run.js --cs-cli`로(admin.js · backup.js도 C# 명령으로 바꿔) 한 번 더 돌린다.
- [ ] 커밋.

### Task 24: 오라클 옆 포트 배포 — **하기 전에 사용자 허락**

**Files:** Modify `tools/deploy_oci.sh`(하위 명령 추가 — 기존 명령은 그대로), Create `tools/csharp_server/etherion-cs.service`(틀).

- [ ] 하위 명령:
  - `csharp-deploy`: 맥에서 `dotnet publish dotnet/Etherion.Server -c Release -r linux-arm64 --self-contained`(기계의 `uname -m`을 먼저 물어 맞춤) → `rsync`로 `/opt/etherion-cs/app/` → 웹 파일은 `/opt/etherion`(Node가 쓰는 git 사본)을 `--web`으로 읽기만 → 처음이면 `csharp-refresh-db` → systemd `etherion-cs.service`(User ubuntu, `127.0.0.1:8788`, Restart=always) 다시 켬 → `ssh` 안에서 `curl 127.0.0.1:8788/api/hello`.
  - `csharp-refresh-db`: C# 서버를 멈추고 `/opt/etherion/server/data/db.json`을 `/opt/etherion-cs/data/db.json`으로 **복사**(Node는 tmp+rename으로 쓰므로 읽는 동안 반쪽 파일이 없다), `config.json`도 복사하되 `mail` 지움 · `bots: 0` · `port` · `host` 바꿈(S7), 권한 600, 다시 켬.
  - `csharp-status` · `csharp-logs` · `csharp-stop` · `csharp-tunnel`(`ssh -N -L 8788:127.0.0.1:8788`).
- [ ] 지키는 것: `/opt/etherion` · `etherion.service` · Caddy · 방화벽 · cron은 건드리지 않는다. 운영 db.json은 읽기(복사)만.
- [ ] **사용자에게 할 일(설치 경로 · 서비스 이름 · 포트 · 복사하는 파일 · 바꾸는 config 값)을 말하고 허락을 받은 뒤** 처음 `csharp-deploy`. 그다음 터널로 Task 21 묶음(`all.sh --base http://127.0.0.1:8788` — 가입 · 교역 같은 쓰기는 복사본에만)을 돌리고, 운영 복사본의 계정으로 로그인이 되는지(관리자는 사용자가 직접, 일반 계정은 해시 모양 · 이메일 풀기 수만 — 남의 암호는 모름) 본다.
- [ ] 커밋.

### Task 25: 문서 · 결정 기록

- [ ] `docs/SERVER_CS.md`(켜기 · 설정 · 저장소 인터페이스 · 사건 흐름 · WebSocket 메시지 · 시험 · 배포 · 전환 날 할 일: Caddy 8787 → 8788 바꾸기와 되돌리기), `AGENTS.md`에 서버 절(어디 무엇 · 시험 명령), `docs/unity/RULINGS.md` "서버 계획" S1~ · 넘긴 것, `docs/unity/QUIRKS.md` 서버 절.
- [ ] 최종 확인: `dotnet test dotnet/Etherion.sln` · `parity`(`PARITY OK`) · `tools/csharp_server/all.sh`(`CSHARP SERVER OK`) · `git diff --quiet b7deed93 -- js index.html server tools/balance/harness.js`.
- [ ] 커밋.

---

## 차례 · 나란히 할 수 있는 것

- A(1~4)가 먼저. 그다음 **B(5~12)와 C(13·14·17·18·20)는 파일이 겹치지 않아 나란히** 할 수 있다(B = Core `Runtime/Meta` · `tools/oracle`, C = `dotnet/Etherion.Server*`). C의 14(ops)는 B가 끝나기 전에는 옮긴 함수만 붙고, 끝 기준(Task 21)은 B가 끝나야 넘는다.
- 15(검산)는 10 뒤, 16(mLog)은 17 전, 19(봇)는 17 · 18 뒤, 21은 13~20 뒤, 22는 18 뒤, 24는 21 뒤 + 허락.
