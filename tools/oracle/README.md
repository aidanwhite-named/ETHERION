# 기록기 (oracle)

Unity 이전의 **정답지**를 만드는 도구. 기준 커밋 `b7deed93`의 JS(`js/`)를 Node에서 화면 없이 그대로 돌린다.
C# `Etherion.Core`가 읽을 카드 데이터 JSON을 뽑고(`export.js`), C#이 한 걸음씩 견줄 정답 묶음을 기록한다(`record.js`).
`js/` · `server/`는 읽기만 한다.

## 명령

```
node tools/oracle/export.js [--out <폴더>]   # 카드 데이터 내보내기 (기본 unity/Packages/com.etherion.core/Data/)
node tools/oracle/test.js export             # 시험 → "export: all ok"

node tools/oracle/record.js <rng|fights|matches|aideck|online|all> [--smoke] [--out <폴더>] [--jobs n] [--limit n]
node tools/oracle/fields.js [--smoke] [--dir <폴더>]
node tools/oracle/test.js record             # 시험 → "record: all ok" (smoke를 네 번 새로 기록 · 다시 두기 — 2분쯤)
node tools/oracle/meta_record.js [--smoke] [--out <폴더>] [--jobs n] [--limit n]   # 메타 정답(아래 "메타 정답 묶음")
node tools/oracle/test.js meta               # 시험 → "meta: all ok" (앞 시나리오 3개를 두 번 새로 기록 — 20초쯤)
node tools/oracle/crafted.js                 # 짠 전투 · 짠 판(아래 "짠 판") — golden/crafted/(커밋)
                                             #   specs.json → fights.jsonl.gz(C# Fights_Crafted_MatchGolden이 Ported 문 없이 모두 돈다)
                                             #   match-specs.json → matches.jsonl.gz(C# Matches_Crafted_MatchGolden — 15판)

dotnet run --project dotnet/Etherion.Tools -c Release -- parity [--golden <폴더>] [--jobs n] [--no-threshold]   # 같음 문턱(아래)
dotnet run --project dotnet/Etherion.Tools -c Release -- sim <판 수> <A> <B> [normal|hard] [--seed s] [--jobs n]  # 두 덱 승률(아래)
```

- 기준 커밋은 `load.js`의 `BASELINE`(`b7deed93`) 하나뿐이다. `export.js`는 작업 폴더의 `js/` · `index.html`이 기준 커밋과 다르면(`git diff --quiet b7deed93 -- js index.html`) 돌지 않는다. `record.js`도 같고, `server/` · `tools/balance/harness.js`까지 본다.
- 시험(`test.js export`)은 커밋한 `Data/`가 지금 JS로 내보낸 것과 같은지 본다.
- **이 내보내기와 "지금 JS와 같은가" 검사는 Unity 이전 뒤 `Data/`를 처음 손으로 고치기 전까지만 뜻이 있다.** 그 뒤에는 `Data/`가 원본이고 JS는 옛 기록이다 — 다시 내보내면 손으로 고친 것을 지우므로 내보내기를 멈추고 이 검사를 끈다.

### 정답 묶음 기록 (record.js)

- 기본 출력은 `tools/oracle/golden/`(gitignore), `--smoke`는 `tools/oracle/golden/smoke/`(커밋한다 — Task 4~가 쓰는 작은 묶음).
  smoke를 다시 만들려면 `node tools/oracle/record.js all --smoke && node tools/oracle/fields.js --smoke`.
- **큰 묶음** `node tools/oracle/record.js all --jobs 6 && node tools/oracle/fields.js` — 오래 걸리는 명령이다
  (이 기계에서 어림 CPU 70분쯤 → `--jobs 6`이면 15~20분, 컴퓨터 '어려움' 판이 길어지면 더). 결과는 압축해서 수백 MB, 풀면 수 GB.
- `--jobs n`: 경우를 n개의 자식 프로세스로 나눠 돌린다. 출력은 늘 정해진 차례(묶음 · id)로 합쳐 `--jobs 1`과 바이트가 같다.
- `--limit n`: 묶음마다 앞의 n개만(명령이 끝까지 도는지 빨리 볼 때). 덮개 채우기를 하지 않는다.
- 시험용 인자: `--mathseed n`(경우마다 `ctx.seed(n)`, 기본 1) · `--wording off`(matches를 서버 검산의 파일 목록으로 — fights · aideck은 늘 켬, online은 늘 끔) · `--fill-rounds n`(덮개 채우기 바퀴 상한, `all`의 기본 40, `--smoke` · `--limit`이면 0).
- `coverage.json`은 `all`일 때만 쓴다.

| 묶음 | `--smoke` | `all` |
|---|---|---|
| fights | vanilla 30 · card 50 · mixed 20 | vanilla 400 · card 2,728(활성 카드 중 계략 마법 7장을 뺀 682장 × 4) · mixed 2,000 |
| matches | botbot 8 · botnormal 6 · normal 4 · hard 2 | 깃발 81쌍 × (botbot 40 · botnormal 40 · normal 42 · hard 2) = 10,044 + 덮개 채우기 |
| aideck | 머리 줄 + 20 | 머리 줄 + 500 |
| online | 5 | 500 |
| rng | m32 15 · reflip 24 · hmac 6 | 같음 |

- smoke는 all의 부분 집합이다(같은 id = 같은 줄). 경우마다 덱 · 전장 · 시드는 id에서 정한다(`scenarios.js`, FNV-1a + mulberry32).
- 경우마다 vm 문맥을 새로 읽는다(판 · 전투 사이에 남는 전역이 없게).

### 메타 정답 묶음 (meta_record.js, 서버 계획 Task 6 · S8)

Store · TradeLocal(메타 규칙)을 시나리오대로 불러 한 호출에 한 줄씩 적는다. C# 서버 규칙(Task 7~11)이 같은 입력에서 같은 결과 · 같은 DB 변화를 내는지 견주는 정답이다.

- **문맥**: 시나리오마다 `server/rules.js`의 `load()`를 새로 부른다(읽어 부르기만). server.js처럼 `Store.data = DB` · `Store.user = () => 지금 사람` · `Store.save` 없음 · `TradeLocal.server = true`.
  vm 문맥 안의 `Date.now`는 시나리오 시계, `Math.random`은 시드 mulberry32(`bot.js`, 시드 = FNV-1a(id))로 바꿔 끼운다. 시간대는 `TZ=Asia/Seoul`로 못 박는다(날 · 주 · 시즌 열쇠가 지역 시각). 같은 id = 같은 줄, `--jobs`와 상관없이 바이트가 같다.
- **시나리오**(`meta_scenarios.js`): `meta-0000` …, 맛 7가지(mixed · shop · match · trade · online · notebook · admin)를 돌아가며. 새 DB(`$init`) → (관리자) → 일반 모험가 2~6명(잘못된 등록 섞어) → (필멸자) → 오래된 계정 손질(거래 조건: 만든 지 24시간 · 3판) → 동작을 무게대로 골라 90줄까지.
  동작: 덱 · 초안, 상점 사고팔기 · 관리자 상점, 카드 주기, 컴퓨터 판(시작 · 아케이드 · 끝 · 검산 반영), 서버 판, 바퀴, 순례, 강화 · 합성, 수첩(퀘스트 · 별 · 업적 · 도감 · 칭호 · 시즌 보상), 교역(올림 · 참여 · 거둠 · 받음 · 내림 · 지금 마감 · 실시간 거래 · 결과 묻기), 시계 작업(sweep · matchSweep), 은퇴 강화 되돌림, 초대, 로그인 · 등록.
  시계는 보통 몇 초 ~ 몇 분, 가끔 자정 · 수요일(주) · 달(시즌) 경계 앞뒤, 1 · 6 · 25시간 건너뜀, 거래 마감 넘기기. 성공 길과 실패 길(없는 카드 · 모자란 돈 · 관리자 · 필멸자 · 새 계정 · 닫힌 거래 · 이상한 인자 "1.2" · "constructor" …)을 함께 고른다.
- **줄** = `{ scn, i, now, fn, target, cur, args, rng, result?, after }`(JSON.stringify 그대로). 칸 설명은 `meta_record.js` 머리 주석.
  - `after` = 호출 전후 DB의 차이 `[[길, 값] | [길]]`. `users` · `matches` · `stock`는 항목마다 통째로, `trade`는 `listings` · `notices` · `live` · `livePend`의 항목마다, 나머지 맨 위 열쇠는 통째로. 열쇠 차례가 "남은 것은 그대로 · 새 것은 끝에"로 안 되면 그 층을 통째로.
    적용: 지우기 먼저, 그다음 차례대로 넣기(`test.js`의 `applyAfter` — 커밋한 smoke를 처음부터 끝까지 적용해 본다).
  - `fn`이 `$`로 시작하는 줄은 기록기 자신(새 DB · 필멸자 · 관리자 손질 · `$set` = 운영 DB에서 읽어 온 상태 흉내)이다. C#은 규칙을 부르지 않고 `after`만 받는다.
- **판의 검산 결과**(matchEnd → matchSettle): 진짜로 다시 둔다. 사람 쪽은 `tools/balance/harness.js` 문맥(읽기만) + 무작위 없는 사람 흉내(`HUMAN_PREP`, replay_check의 humanPrep을 넓힘 — 보통 컴퓨터를 상대로 반쯤 이긴다)로 matchStart가 준 시드의 판을 두어 `vlog` · 승패를 matchEnd에 넘긴다.
  검산은 `server/replay.js`와 똑같이(harness 문맥 · `seed(1)` · `playHeadless({ seed, verify: true, replay, replayAll, p0, p1, rules })`) DB의 `m.job`을 다시 두어 matchSettle에 넘긴다. 서버 판(matchSrvEnd)은 두 사람의 저장한 덱을 보통 컴퓨터끼리 둔 결과. 어려움 판은 한 판 13초쯤이라 드물게만.
- **덮개**(`meta_coverage.json`): 함수마다 성공 · 실패 · 값 없음 횟수와 실패 글. 문턱 = `COVER`의 52개 함수마다 성공 1번 이상, 실패 1번 이상 — 단 실패를 돌려주지 않는 함수(`NO_FAIL`, 16개: setDraft · clearDraft · grantGroup · revokeGroup · grantAllCards · restock · addGold · shopSet · shopStock · matchSrvEnd · TradeLocal board · mine · held · notices · readAll · prune — 까닭은 코드에)는 성공만.
  성공 · 실패 판단(`outcome`): `{ ok: false }` · `skip` · `null` · `false` · sweep류의 0 · register/login의 글 = 실패.
- **smoke**: `node tools/oracle/meta_record.js --smoke` → `golden/smoke/meta.jsonl.gz`(시나리오 40 · 3,628줄 · 풀면 7MB, 압축 0.5MB — 커밋) · `meta_coverage.json`. 1~2분.
- **큰 묶음**: `node tools/oracle/meta_record.js --jobs 6` → `golden/meta.jsonl.gz`(gitignore, 시나리오 2,000 — smoke는 그 앞 40개). CPU 1시간 안팎, 풀면 350MB쯤.
- 시험 `test.js meta`: `diffDb` → `applyAfter` 왕복 · `outcome` · 커밋한 smoke의 모양과 after 적용 · 덮개 문턱 · `--limit 3`을 `--jobs 1` · `--jobs 3`으로 두 번 기록해 바이트가 같고 커밋한 smoke의 앞부분인지.

## C# 시험이 쓰는 정답 묶음 (R36)

- `dotnet test dotnet/Etherion.Core.Tests`는 **늘 smoke**(`tools/oracle/golden/smoke/`, 커밋됨)를 쓴다. 큰 묶음(`tools/oracle/golden/`)이 있어도 저절로 쓰지 않는다 — 큰 묶음의 판 시험만 한 시간을 넘는다(보통 컴퓨터 ≈47분 · 어려움 ≈20분).
- 큰 묶음으로 돌리려면 환경 변수 `ETHERION_GOLDEN=tools/oracle/golden`(상대 길은 저장소 뿌리에서 · 없는 폴더면 시험이 멈춘다) 또는 `dotnet run --project dotnet/Etherion.Tools -c Release -- parity`(아래 "같음 문턱").
- 큰 묶음에서만 뜻이 있는 시험(`Step_RoundTrip_FullGolden`)은 `ETHERION_GOLDEN`이 없으면 까닭을 달고 건너뛴다.
- **빠른 고리와 전체**: 옛 규칙 시험(`Legacy/`)의 실제 대전 반복(counter · firstturn · upgrade · goblin · itemrework)은 따로 뗀 `[Trait("Category","Slow")]` 시험이다(검사 · 판 수는 그대로). 빠른 고리 `dotnet test dotnet/Etherion.sln --filter "Category!=Slow"` — 평소 고칠 때 이것을 돌린다. 그냥 `dotnet test`는 Slow까지 모두 돈다(커밋 전 · 끝낼 때).
- 짠 전투 · 짠 판(`golden/crafted/`)은 `ETHERION_GOLDEN`과 상관없이 늘 돈다.
- 시험 틀(정답 줄 읽기 · 견주기 · 판 두기 · 덮개 셈)은 `dotnet/Etherion.Parity`(라이브러리)에 있다. 시험(`Etherion.Core.Tests`)과 도구(`Etherion.Tools`)가 함께 쓰고, 도구는 시험 어셈블리에 기대지 않는다(R40).

## 같음 문턱 (parity 도구)

C# Core가 기준 JS와 같다고 말하는 문턱. 큰 묶음을 기록한 뒤(`node tools/oracle/record.js all --jobs 6 && node tools/oracle/fields.js`)

```
dotnet run --project dotnet/Etherion.Tools -c Release -- parity
```

- 기본 정답 폴더는 `tools/oracle/golden/`(큰 묶음). `--golden <폴더>`(상대 길은 저장소 뿌리에서)가 먼저, 그다음 `ETHERION_GOLDEN`. 짠 전투 · 짠 판은 늘 `golden/crafted/`.
- 묶음마다 `total · passed · failed · skipped`를 한 줄씩 찍는다: `fights`(Ported 문 없이 모두) · `fights:crafted` · `matches:botbot` · `matches:botnormal` · `matches:normal` · `matches:hard` · `matches:crafted` · `aideck`(머리 줄 덱 점수 + 줄마다 aiDeckFor) · `online`(서버 판 — views · result). 견주기는 시험과 같은 틀이다(사건 · 걸음마다, 처음 갈라진 곳을 찍는다).
- 메타 규칙(서버 계획 Task 12): 같은 폴더의 `meta.jsonl.gz`(없으면 이 저장소의 `tools/oracle/golden/meta.jsonl.gz`)를 C# 메타 규칙(`Runtime/Meta` · `MetaApi`)으로 다시 불러 돌려준 값 · db · 난수 수를 견준다(`meta` 줄). 메타만은 `parity meta`.
- 문턱: 모든 묶음 `failed 0` · 건너뜀 0 · 판(matches 파일) ≥ 10,000 · 덮개 689 / 68(아래 R10) · 메타 줄 1개 이상 · 메타 건너뜀(옮기지 않은 fn) 0 · 어긋남 0. 넘으면 마지막 줄 `PARITY OK (meta N줄)`(종료 코드 0), 아니면 `PARITY FAILED: <까닭>`(1). 정답 줄을 읽지 못하는 것도 1. `--no-threshold`는 `failed 0`만 본다(smoke 같은 작은 묶음).
- `--jobs n`(기본 CPU 수)으로 줄 여럿을 함께 돌린다. 결과는 줄 차례로 모아 갈래 수와 상관없이 같다(`Par.Ordered` — Core에는 판끼리 나누는 가변 상태가 없다). smoke에서 `--jobs 1`과 `--jobs 16`의 출력이 시간 말고 같다.
- 이 기계(16 갈래 · Release)에서 큰 묶음 전체(2026-12-03): fights 5,128 · 짠 전투 31 · 판 10,044(botbot 3,240 · botnormal 3,240 · normal 3,402 · hard 162 — 덮개 채우기 판 0) · 짠 판 15 · aideck 501 · online 500 모두 통과, 덮개 689 / 689 · 68 / 68(기록기 `coverage.json`과 같음) — 벽시계 253초(판 220초 · online 24초 · fights 8초, `dotnet run` 빌드를 넣으면 4분 18초).

### 덮개를 다시 세는 법 (R10)

기록기의 `coverage.json`(JS가 기록하며 센 것)을 믿지 않고, **C#이 실제로 둔 판**에서 같은 정의로 다시 센다(`dotnet/Etherion.Parity/Coverage.cs`).

- 센 판: matches 파일의 판(botbot · botnormal · normal · hard — 덮개 채우기 포함) 가운데 **통과한 판만**. 짠 판 · fights · online은 세지 않는다(기록기의 맨 위 `cards` · `ops`도 matches만 센다).
- 카드: 진짜 전투가 시작될 때 전장에 있던 카드와 그 아이템(`CombatResult.start` — game.js 459 `start`, 기록기 `fieldIds`) · 판이 끝난 뒤 `m.leave`에서 `burn<편>`으로 떠난 계략 마법(type `hand`) — 그렇게 떠나는 길은 `castHand` · `actBurnHand`뿐이고, 사람 쪽은 검산 기록(vlog)에 그 uid의 `actPlace`가 있을 때만(컴퓨터는 `actBurnHand`를 부르지 않는다).
- op: 전투에서 **낸 마법**의 op 가운데 SPELL_OPS인 것, 낼 때마다 op마다 1. 낸 마법 = `castSpell` 바로 뒤의 걸음 `{ spell, shown }` — CombatCore(engine.js 778, dur 800) · echo 안의 마법(945, dur 420). 같은 꼴의 `opBeat`(548 — 한 마법의 op 사이, dur `OP_BEAT_MS` 650)는 뺀다. SPELL_OPS 밖에서 SPELL_OPS를 부르는 곳은 `castSpellCore`(466) 하나이고 SPELL_OPS op에는 `ifNeg` · `ifPrev`가 없어 낸 마법의 SPELL_OPS op는 모두 불린다.
- 기록기와 다른 곳 하나: 기록기는 SPELL_OPS 함수를 감싸 세므로 `g1Crouch` 안의 `SPELL_OPS.pin`(2577 — SPELL_OPS가 SPELL_OPS를 부르는 유일한 곳)도 pin으로 센다. C#은 그 몫을 세지 않는다 — 덜 셀 수만 있으므로 689 / 68을 부풀리지 않는다.
- 과녁: 활성 카드 689장(`CARD_LIST`) · 활성 카드의 `ops`에 이름이 있는 SPELL_OPS 68개(74 − `unreachableOps` 6). 토큰(TK-…) 같은 비활성 카드는 세어도 과녁에 들지 않는다(기록기 `addCov`도 버린다).
- 셈이 기록기와 같은지: `ParityKitTests.Coverage_Recount_SameAsRecorder_Smoke`가 smoke 20판에서 카드 · op마다 **수까지** 같음을 보고(pin만 위의 범위), 도구는 큰 묶음의 `coverage.json`과 같은 견주기(`Coverage.DiffRecorder`)를 한 줄로 알린다(문턱은 아님).

## sim (두 덱 승률)

`tools/balance/rr.js`(9깃발 라운드 로빈) · `tools/*/sim.js 150 [base|elite|덱 json]`의 기본 기능을 하나로 옮긴 것.

```
dotnet run --project dotnet/Etherion.Tools -c Release -- sim 200 B1 G2:elite hard
```

- `<A>`(0번) · `<B>`(1번): 깃발(`B1` … `A3` — `STARTER_DECKS`) · `깃발:elite`(`HARD_DECKS`) · 덱 JSON 파일 `[[id, n], …]`(깃발은 장수가 가장 많은 깃발). 둘 다 컴퓨터(`normal` 기본 · `hard`), rr.js처럼 같은 수준.
- 판 k(0부터)의 시드 = `--seed`(기본 1) + k, 판 cfg = `{ mode: "ai", headless, seed, verify: true }` — JS 도구(`Math.random`)와 달리 같은 인자면 늘 같은 결과(`--jobs`와 상관없이). 어려움은 `HARD.sims` 10번 고정(정답 묶음과 같다).
- 출력 마지막 줄: `wins A <a> · B <b> · draw <d> · games <n> · A <%> · avg turns <t> · <초> s`. `ToolsTests.Sim_TwoGames_WinsSumToTwo`가 `sim 2 B1 B2`의 승수 합이 2인지 본다.

## 파일

- `load.js` — `loadRules({ wording = true } = {})` → vm 문맥(`ev(src)` · `seed(n)` · `playHeadless(cfg)` · `getG()`).
  DOM 대역 · `Math.random` 시드 교체 · `game.js`를 "화면" 절 앞에서 자르기는 `tools/balance/harness.js`와 같다.
  - `wording: true`(기본) — 브라우저 그대로: `index.html`의 `js/data.js` ~ `js/grades.js` 차례, 그다음 `engine.js` · `game.js` · `aihard.js` · `aideck.js`.
  - `wording: false` — 서버 검산 규칙 그대로: `harness.js`의 파일 목록(briefs · wording · lore · grades · aideck 없음). 시험이 harness.js가 실제로 읽는 목록과 견준다.
  - `STATGUIDE_OFF`는 보지 않는다(statguide.js는 늘 읽는다).
  - `trackGlobals: true`면 데이터 파일마다 새로 생긴 전역 이름을 적어 둔다(`dataGlobals(ctx)`, V8 inspector로 `const` 전역까지 센다).
- `export.js` — 브라우저 차례로 다 읽은 마지막 결과를 쓴다.
  - **규칙이 읽는 미리 계산한 필드(Task 19 · 설계 6.2)**: 카드의 `gift` · `item` 객체마다 맨 끝에 `slotKeys`(능력 칸 열쇠를 카드에 보이는 차례로 — `abilSlotsOf(src).map(s => s.k)`, 장착할 때 한 번인 `[생명 +N]` 칸은 뺌, 빈 목록 가능)를, `evName`이 `/^증폭/` · `/^생명 \+/`인 것에는 `evKind`("amp" · "life")와 `evN`(`parseInt(evName.replace(/\D/g, "")) || 0`)을 덧붙인다. 규칙(C# 엔진)은 한국어 글(`raw` · `evName`) 대신 이것을 읽고, 글은 화면용으로 남는다. 모양 설명은 `Runtime/Data/Gift.cs` · `ItemDef.cs` 주석, 같음 시험은 `Basics/RuleFieldsTests`. 능력 열쇠를 손으로 고치면 `slotKeys`도 함께 고친다(불러올 때 어긋나면 멈춘다).
- `canon.js` — `canon(value) -> string` 정규 JSON(아래). `fixtures/canon_cases.json`이 C# CanonWriter와 함께 쓰는 경우 목록.
- `meta_record.js` · `meta_scenarios.js` — 메타 정답 기록기 · 시나리오(위 "메타 정답 묶음").
- `scenarios.js` — 경우 목록(무엇을 기록할지). `bot.js` — 사람 흉내 봇. `record.js` — 기록기. `fields.js` — 상태 열쇠 목록.
- `test.js` — `node tools/oracle/test.js <이름>`. 묶음은 파일 끝 `SUITES`에 더한다.
- `.gitattributes` — `golden/**`는 줄 끝을 바꾸지 않는다(`core.autocrlf`여도 커밋한 정답이 기록기 출력과 바이트가 같게).

## canon (정규 JSON)

- 객체 열쇠는 UTF-16 코드 단위 순으로 정렬(JS 기본 `sort` · C# `string.CompareOrdinal`). 공백 없음.
- 값이 `undefined`인 속성은 뺀다. `null`은 남긴다. 배열 안의 `undefined`는 `null`.
- `NaN` · `±Infinity` → `null`, `-0` → `0`. 정수는 소수점 없이, 정수가 아닌 수는 JS `String(x)`.
- 0이 아닌 수가 `|x| < 1e-6` 또는 `|x| >= 1e21`이면 **던진다**(정답에 지수 꼴을 넣지 않는다).
- 문자열은 `JSON.stringify` 그대로(`"` · `\` · U+0000~U+001F만 이스케이프 — `\b \f \n \r \t`, 나머지 `\u00XX` 소문자 · 짝 없는 서로게이트 `\udXXX`). 한글 · 이모지 · U+007F · U+2028은 그대로.
- JSON으로 옮길 수 없는 값(함수 · 심볼 · BigInt · Map · Set · Date · 클래스 객체 · 순환)은 던진다.
- `fixtures/canon_cases.json` = `[[입력, 기대 문자열 | null], …]`. 입력 안의 표식: `{"$num": "<JS Number() 글>"}` → 그 수(`"-0"` · `"NaN"` · `"Infinity"` · `"1e-7"` …), `{"$undefined": true}` → `undefined`(열쇠가 정확히 하나인 객체만 표식). 기대가 `null`이면 던져야 한다.

## 정답 묶음

형식의 원본은 `.superpowers/sdd/2026-12-02-unity-core-rules/golden-formats.md`. 모든 줄은 canon. 여기에는 그 형식에 **더한 것**과 정한 것을 적는다.

- **rng.jsonl** — `m32`(게임의 `mulberry32`), `reflip`(`reflipRand` — `G = { cfg: { seed, verify: true }, turn }`으로 부름), `hmac`(`server/matchwork.js`의 `stream(key)`를 글 그대로 가져옴).
- **fights.jsonl.gz** — 전투 하나 = `tools/goblin/test.js`의 `prep`(유닛마다 `resetTurn(it)`) → `ctx(P, ai, turn, [], { seed })` → `runCombatCore` → `resetRng()`.
  - `Side`의 카드 uid는 7000001부터. 아이템은 `{ id, coins: [] }`(uid 없음). `turn`: vanilla 1~10 · card 3 · mixed 1~15.
  - **더한 것: `Side.light`** — `group`이 `A2`(천족)인 편에만 있다(`mkPlayer`가 A2에만 `light: 0`을 주는 것과 같게). card 묶음은 0, mixed는 0~`A2_LIGHT_CAP`(37).
  - card 묶음: 활성 카드(계략 마법 `hand` 7장 제외)마다 4 — 변형 0~3 = 공격 · 방어 · 공격 · 방어(공격 마법은 늘 공격, 방어 마법은 늘 방어), 그 카드의 자리 0 · 0 · 1 · 2. 우리 편 = 그 카드 + vanilla 유닛 2기(카드 깃발이 vanilla 깃발이면 그 깃발 것), 아이템은 그것을 낄 수 있는 vanilla 유닛에 끼움. 상대 = 한 vanilla 깃발의 유닛 3기. 생명 30.
  - mixed: 편마다 깃발 하나 · 카드 1~5장(70% 그 깃발 · 공격 마법은 공격 편에만 · 방어 마법은 방어 편에만) · 유닛의 35%에 낄 수 있는 아이템 · 생명 5~40 · 결정 0~6 · 소각장 0~8 · 장전 0~2 · 보너스 0~1.
  - **tags**(정렬): 전투에 나온 카드(시작 전장 · 아이템 · `X.toks` · 끝 전장)의 gift 열쇠(`evName` · `evText` 뺌, `u`는 `u:<이름>`) · 아이템 능력 열쇠(형식의 뺄 목록 그대로 — `evName` 등은 남는다) · op 이름 · `aura`(gift `aura`/`auraG`) · **더한 것: `pin`**(카드 표시 — `pinModesOf`가 비지 않음) · **evName 능력**(아래) · `flag:<깃발>`(아래). 하나도 없으면 `["vanilla"]`.
  - **evName 능력**(R14): 규칙 코드가 `evName` 글을 정규식으로 읽어 정하는 능력도 열쇠로 둔다. 기준 커밋에서 그런 자리는 둘뿐이다(engine.js · game.js 규칙 절 · aihard.js · aideck.js · 옮길 데이터 함수를 찾아봄 — cards.js `abilSlotsOf`가 `evName`을 능력 칸으로 세는 것은 이 능력 자체의 칸).

    | 열쇠 | 능력 | 규칙 자리 | 카드 |
    |---|---|---|---|
    | `amp` | [증폭 N] | engine.js 42 `abilRaw` — gift · 아이템의 `evName`이 `/^증폭/` | gift 12장(B3-05 · B3-13 · B3-29 · B3-34 · B3-36 · SP-B3 · PN-B3-U1은 이것뿐) · 아이템 IB3-1 · IB3-5 · SR-B3 |
    | `lifeEquip` | 장착할 때 [생명 +N] | game.js 189 `actEquip` — 아이템의 `evName`이 `/^생명 \+/` | 아이템 IG3-2 · IG3-4 |

    다른 `evName`(또는 `evName` 없는 `evText`)이 나오면 기록이 멈춘다 — 열쇠를 정하지 않은 채 `vanilla`로 두지 않는다.
- **matches.jsonl.gz** — **더한 것: `verify: true`**(판 cfg — `reflipRand`가 판 시드로 정해지고, 어려움 AI가 `HARD.sims`번으로 고정된다).
  - 판 cfg = `{ mode: "ai", speed: 0, headless: true, seed, verify: true, replay: [], replayAll: [], p0, p1 }`. `replay`가 있으면 사람 쪽(`isAI: false`)의 멀리건 · 준비를 `replayMull` · `replayPrep`가 두므로 그 둘을 봇으로 바꿔 끼운다.
  - 묶음: botbot(봇 대 봇) · botnormal(봇 대 보통) · normal(보통 대 보통) · hard(봇 대 어려움). 봇 = `isAI: false, ai: null`.
  - 덱: k % 3 = 기본 덱 · 정예 덱 · 그 깃발 카드로 무작위 50장(같은 카드 장수 · 유니크 종수를 지킴), p1은 k + 1. botbot에서 k % 5 = 4이면 두 덱 모두 열쇠 차례를 뒤집어 넘긴다 — `Cfg.cards`는 실제로 넘긴 차례.
  - `mull` 사건은 `actMulligan`을 부를 때마다(컴퓨터 · 봇 모두). 봇이 아무것도 고르지 않으면 사건이 없다. `ai` 사건은 컴퓨터의 `aiPrep` / `aiPrepHard`가 끝난 뒤. `act` · `order` · `ready`는 봇 쪽만, `act`는 둔 수가 참을 돌려줄 때만 적는다(거짓이면 판이 그대로인지 확인한다).
  - `coin`(봇 쪽만): 화면 `coinClash`가 허락하는 것 — 손해 본 면(`coinBad`, game.js 화면 절의 글 그대로) · `0 < p < 1` · 에테르 1 이상 · 고정된 방어 코인이 아님 · 교전마다 한 쪽 한 번. 적용은 원래 `replayCoins`에 그 사건 하나만 든 `replayAll`로.
  - `combat` = `runCombat`이 끝난 뒤(다음 턴 `beginTurn`까지 들어간 state). `steps`는 코인 다시 던지기까지 끝난 마지막 기록, `seed`는 그 전투의 시드.
  - 덮개 채우기 판은 id `fill-r<바퀴>-<번호>`, set `botbot`으로 matches 끝에 붙는다.
- **aideck.jsonl** — 첫 줄 `{"kind":"deckScore","scores":{"<깃발>": deckScore(STARTER_DECKS[깃발]), "<깃발>:elite": deckScore(HARD_DECKS[깃발]) …}}`(9깃발).
  그다음 줄마다 `aiDeckFor(group, myGroup, player, { scale, seed })` — **더한 것: `myGroup` · `scale`(0.9 ~ 1.1) · `score` · `target` · `ratio` · `base`**(aiDeckFor가 돌려주는 나머지). `out`은 돌려준 덱의 열쇠 차례.
- **online.jsonl.gz** — 봇 둘이 wording 끔 문맥에서 `server/matchwork.js`와 같은 cfg(`rand: stream(key)` · `seed: HMAC(key, "reflip")` · `verify`)로 둔 판의 수 기록(`log` — `server/match.js`가 쌓는 꼴: 멀리건 둘이 함께 · `{t:"act",p,fn:"order",a:[[uid…]]}` · 전투마다 `{t:"cdone"}`).
  `views`와 `result`는 **진짜 `server/matchwork.js`를 띄워** log 앞부분(`after` = 들어간 마지막 수의 번호, 처음 -1, 멀리건 하나만 든 0은 뺌)마다 물어 얻은 것. `result`에는 matchwork처럼 `reason`이 있다. 살아 있는 판의 결과와 matchwork의 결과가 다르면 기록이 멈춘다.
- **golden/crafted/matches.jsonl.gz**(짠 판 — R35, `crafted.js`) — 무작위 묶음(판 규칙이 늘 `{}`)이 닿지 못하는 판 갈래 15판: 원정 판 규칙 `defAll` · `hpAll` · `coinMul` · `lifeTide` · `handSize` · `noHeal` · `freeItem` · `noSpell` · `text` 각각 · `lifeTide`의 상한(`lifeTide` 5 — 턴 시작 생명 + 5가 `RULES.lifeCap` 50을 넘는 자리) · 나가기(`surrender`) · 가린 마법(`spellHidden` · `eyeOpen`) · 칸 밖 `actMove`(길이 + 2 · −1).
  - 줄 꼴은 matches와 같고 set `crafted`. **더한 것**: `rules`(판 cfg.rules — 있을 때만) · `result.reason` · 사건 `look`(`{ who, eye, hid, spells }` — 보는 사람 0 · 1의 `eyeOpen` · 가린 마법 uid · 편마다 전장의 마법 uid) · `surrender`(`{ who, state }`) · 둘 수 없는 수 `{ t: "act", who, fn, a, ok: false, why?, state }`(why = `canPlay` 글).
  - 판마다 `branch`에 닿았는지 `crafted.js`의 `reached()`가 기록할 때 본다 — 규칙 판은 규칙을 뺀 다시 두기가 갈라지는지(대조: 규칙을 둔 다시 두기는 같은지)까지, 상한 판은 `beginTurn` · `refill`을 지켜보기만 하는 감싸개가 상한에 걸린 자리(턴 시작 생명 + lifeTide > 50 → 50)를 적은 것까지, `text`는 G.log 줄(C#은 G.log를 옮기지 않아 나머지 판이 같은지만 본다). 닿지 않으면 쓰지 않고 멈춘다.
- **coverage.json** — `cards`(활성 카드 689장, 0 포함) · `ops`(SPELL_OPS 74개, 0 포함)는 **matches(덮개 채우기 포함)만** 센다. 카드는 진짜 전투가 시작될 때 전장에 있던 카드(아이템 포함) · 계략 마법은 `castHand`로 냈을 때, op는 진짜 전투의 마지막 기록에서 부른 수.
  **더한 것: `byset`**(`fights` · `matches` · `online` 따로) · **`unreachableOps`** — 활성 카드의 `ops`에 이름이 없어 어떤 판으로도 부를 수 없는 op: `echo conjure summon mirror avg mrTideNow`(mrTideNow는 은퇴한 SG3-08만 쓴다). 그래서 "op 74개가 모두 1 이상"은 될 수 없고, 덮개 채우기는 나머지 68개를 채운다.
- **fields.json** — matches의 state · steps, fights의 sides · steps · after에 나온 종류별 열쇠와 값 종류(`fields.js` 머리 주석). `fields.js`는 파일을 한 줄씩 스트림으로 읽고(큰 묶음 matches는 풀면 수 GB), matches · fights 중 하나라도 없으면 멈춘다.
- `test.js record`는 smoke 크기 파일만 읽는다(파일 하나를 글 하나로 — 압축 8MB가 넘는 파일을 가리키면 멈춘다).

### 깃발 고유 규칙 (`flag:<깃발>`)

`js/engine.js`에서 그 깃발 유닛 전부(또는 그 깃발 플레이어)에 붙는 규칙은 셋이다. 그래서 vanilla 묶음은 나머지 여섯 깃발(B1 · B3 · G1 · G2 · A1 · A3)의 유닛(gift · 유니크 · 스페셜 · 전설 · 토큰 · 카드 표시 없음, 152장)만 쓴다.

| 열쇠 | 규칙 | 붙는 조건(tags) |
|---|---|---|
| `flag:A2` | 빛의 몸(`a2Holy`, engine.js 1689) — 출혈이 1 적게 붙는다. 새벽빛(플레이어 `light`, `mkPlayer`가 A2에만 줌) | 유닛 카드 id가 `/(^|-)A2(-|$)/` · 또는 `light`가 있는 편 |
| `flag:G3` | 물의 몸(`mrWet`, engine.js 1838) — 화상이 1 적게 붙는다 | 유닛 카드 id가 `/(^|-)G3(-|$)/` |
| `flag:B2` | 드워프(`A1_DWARF = "B2"`, engine.js 2824) — [공포]가 방어를 1 더 깎는다 | 유닛 카드 `group`이 `B2` |

- `a2Holy` · `mrWet`는 `C(u).g === "A2" || id 꼴`로 본다. 카드에는 `.g`가 없어(raw 데이터의 `g`는 `group`으로 바뀜) 실제로는 id 꼴만 쓴다. 지금은 A2 · G3 유닛 모두 id 꼴과 `group`이 맞는다 — C#은 id 꼴 그대로 옮긴다(`docs/unity/QUIRKS.md`).

## Data/ (사람이 고치는 원본이 된다)

| 파일 | 내용 |
|---|---|
| `manifest.json` | `baseline` · `activeCount`(CARD_LIST) · `totalCount`(CARDS) · `groups` · `functions`(데이터 파일이 만든 함수 = 옮길 코드 목록) · `skipped`(데이터가 아니어서 쓰지 않은 전역과 까닭) · `chainOnly`(덮어쓰기 사슬에서만 쓰여 값을 쓰지 않은 전역 이름, 정렬) |
| `rules.json` | `RULES` |
| `cards/<깃발>.json` · `cards/_misc.json` | 카드 id → 카드, `CARDS` 차례. `_misc`는 토큰(`tok`)과 깃발 없는 카드. 카드마다 `active`(CARD_LIST 안이면 true) |
| `decks.json` | `{STARTER_DECKS, HARD_DECKS}`, 덱은 `[[id, n], …]`(JS 열쇠 차례) |
| `keywords.json` | `ITEM_KW` · `ITEM_KW_SHORT` · `SPELL_KW` · `SPELL_BRIEF` · `UNIQUE_ABIL` · `RARE_AURA` · `ABIL_WHEN` · `ON_EQUIP_KW` |
| `tables.json` | 데이터 파일이 만든 전역 중 함수가 아니고 위에 들지 않은 것 가운데 **옮길 코드가 이름으로 부르는 것**(파일 · 선언 차례) |
| `meta.json` | 메타 규칙(서버 계획 Task 5)이 읽는 표 — 아래 "meta.json" |

- **tables.json과 chainOnly**: 덮어쓰기 사슬(data.js의 `SIM_UNITS` → names.js `NAME_FIX` → rebalance.js `REBAL_*` …)은 옮기지 않는다. 그 마지막 결과는 이미 `cards/`에 있다. 그래서 사슬의 재료는 tables에 넣지 않는다(고쳐도 아무 일이 없으므로).
  - 옮길 코드 = `engine.js` · `game.js`(`/* ---------- 화면 ----------` 앞까지) · `aihard.js` · `aideck.js` · `manifest.functions`의 함수마다의 소스.
  - 그 글에서 주석을 뺀 뒤 이름이 낱말로 나오면(문자열 안도 셈) tables에, 안 나오면 이름만 `manifest.chainOnly`에 넣는다.
  - 주석 빼기(`stripComments`)를 잘못하면 덜 세게 되므로, 뺀 글이 컴파일되는지 보고 아니면 내보내기가 멈춘다.
- JSON은 2칸 들여쓰기, 열쇠는 JS 차례 그대로(정렬하지 않음), 원시값만 든 배열은 한 줄.
- **정규식 표식**: JS `RegExp` 값은 어디에 있든 객체 `{"$regex": "<source>", "flags": "<flags>"}`로 쓴다.
  - `$regex` = JS `RegExp.prototype.source`(JSON 문자열로 이스케이프됨), `flags` = JS `RegExp.prototype.flags`(없으면 `""`).
  - 지금은 `keywords.json`의 `ON_EQUIP_KW`(`{"$regex": "^\\[생명 \\+", "flags": ""}`)와 `tables.json`의 `COIN_NOTE`(`flags` `"g"`) 둘뿐이다.
  - 열쇠가 정확히 이 둘뿐인 객체가 표식이다. C# 로더는 이것을 정규식으로 되살린다.
    - 글은 JS 문법이다. .NET의 `\d`는 유니코드 숫자도 받으니 `RegexOptions.ECMAScript`로 JS와 맞춘다.
    - `g`는 JS `replace`의 "모두 바꾸기" 뜻이고 `Regex.Replace`가 원래 그렇다. `lastIndex` 상태는 옮기지 않는다.
### meta.json (메타 규칙 표, 서버 계획 Task 5)

`export.js`가 대전 데이터와 함께 쓴다. 대전 문맥(`load.js`)이 아니라 **서버 규칙 문맥**(`server/rules.js`의 `load()` — 읽어 부르기만 한다)에서 뽑는다. 그래서 파일 차례도 서버 차례다(data.js ~ economy.js, 그다음 EXTRA). meta.json을 더해도 그 전의 `Data/` 파일은 바이트 그대로다(`test.js export`의 "기존 Data/ 파일 바이트 그대로" — `fixtures/data_sha256.json` = 커밋 e0981c6b의 해시).

| 열쇠 | 내용 |
|---|---|
| `baseline` | 기준 커밋 |
| `files` | 서버 문맥이 읽은 메타 파일 차례(`js/grades.js` 뒤 — store · economy · trade · level · pilgrim-rules · expedition · rewards · fusion · quests). 덮어쓰기(level.js가 `Store.addGold`를 감쌈 · quests.js가 `upgradeCard` · `fuseRare` · `wheelSpin` · `pilgrimClaim`을 감쌈)가 이 차례로 쌓인다 |
| `tables` | **표(값 그대로)**: 메타 파일이 줄 첫머리에 선언한 전역 가운데 함수 · 코드 묶음이 아닌 것, 파일 · 선언 차례 — `ADMIN_ID` · `ADMIN_PW`(store.js의 공개 시제품 값, 서버는 관리자 계정을 만들 때만 씀) · `GUEST_ID` · `GUEST_OLD` · `REG_MAX_FLAGS` · `OPEN_PLAY` · `ECON` · `PRICE_OVERRIDE` · `SHOP_*` · `UPGRADE_COST` · `UPGRADE_SEALS` · `TRADE` · `LEVEL`(`table`은 `build()`가 만든 누적 경험치 표, `noXp`는 `$regex` 표식) · `PILGRIM` · `DRAGONS` · `VOID_SEAT` · `EXP_LEN` · `EXP_BONUS_GOLD` · `REWARD` · `RARE_FUSE` · `ORB` · `QUEST` · `QUEST_DAILY` · `QUEST_WEEKLY` · `TITLES` · `ACHIEVEMENTS` · `ACH_TIER` · `TRIAL` …. 값 안의 함수 칸(`QUEST_DAILY[].on` · `ACHIEVEMENTS[].v` · `LEVEL.of` …)은 빼고 `functions`에 경로만 적는다 |
| `data` | 데이터 파일(data.js ~ grades.js)의 전역 가운데 `manifest.chainOnly`인데(대전 규칙은 안 씀) 메타 파일이 이름으로 부르는 것 — `DECK50_ADD` · `DECK_LISTS` · `ELEMENTS` · `GONE_SWAP` · `UPGRADE_RETIRED`. 그러니 이 다섯은 "고쳐도 아무 일이 없는" chainOnly가 아니다(메타 규칙이 읽음) |
| `cardFields` · `cards` | **미리 계산한 값(카드별)**: `cards[id] = [grade, maxCopies, cardPrice, shopPriceBase, stockMax, tradable]`(CARDS 차례, 모든 카드) = `gradeOf` · `maxCopiesOf` · `cardPrice` · `shopPriceBase` · `stockMax` · `shopTradable`의 결과. 이 함수들은 카드 데이터와 위 표만 읽는 순수 함수라 결과 표로 둔다. 관리자 상점 설정(`db.shop.c[id].price` · `max`)을 보는 `shopPrice` · `shopMax` · `shopSellPrice`는 **규칙**(Task 8에서 옮김) — 표의 `shopPriceBase` · `stockMax`는 설정이 없을 때의 값이다 |
| `functions` | 메타 파일의 맨 위 함수와 값 안의 함수 칸(`이름.칸` · 배열 원소는 `이름[id].칸`) — 값은 쓰지 않는다. 옮길 코드 목록(Task 7~11) |
| `code` | 코드 묶음 객체(`Store` · `ChatNet` · `TA` · `TradeLocal` · `TradeAPI` · `LevelUI` · `Exp`)마다 함수 이름(덮어쓰기가 다 끝난 뒤의 열쇠 차례). 화면 · 기기 쪽(`ChatNet` · `TradeAPI` · `LevelUI` · `Exp`)은 옮기지 않지만 목록에는 둔다 |
| `skipped` | 쓰지 않은 전역과 까닭(`BOOK_POOL` 캐시 · `ACH` 찾기 표) |

- manifest.json은 건드리지 않는다(계획 Task 5의 "`manifest.meta`에 적는다"는 기존 파일을 바이트 그대로 두라는 조건과 부딪혀, 표인지 미리 계산한 값인지는 meta.json 자체의 칸 나눔 · 이 절에 적는다).
- C# `Runtime/Meta/MetaTables.cs`(`GameData.Meta` — `meta.json`이 없으면 null, 대전 규칙은 그대로 돈다). 표는 JObject 그대로(S1), 카드 값은 `MetaCard`. 시험 `Etherion.Core.Tests/Meta/MetaTablesTests`.

- 값이 `undefined`인 속성은 JSON처럼 빠진다(지금은 마법 카드의 `e` · `eA` · `eB`).
- 그 밖에 JSON으로 옮길 수 없는 값(함수 · Map · Set · 순환 · NaN …)을 만나면 내보내기가 멈춘다. 이름으로 정해 둔 예외만 `export.js`의 `SPLIT`(함수 칸은 `functions`에 `이름.칸`으로 · 나머지는 tables) · `SKIP`(→ `manifest.skipped`)에 있다.
