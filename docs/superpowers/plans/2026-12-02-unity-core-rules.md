# ETHERION Core 대전 규칙 이전 (설계 1단계 + 2단계 대전 부분) 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 기준 커밋의 JS 대전 규칙 · AI를 C# 라이브러리 `Etherion.Core`로 옮기고, JS 정답지와 걸음 단위로 같음을 증명한다.

**Architecture:** Node 기록기(`tools/oracle/`)가 기준 커밋의 JS를 돌려 카드 데이터 JSON과 정답 묶음(난수 · 전투 장면 · 판)을 만든다. C# Core 소스는 Unity 패키지 안(`unity/Packages/com.etherion.core/Runtime`)에 두고 dotnet csproj가 같은 파일을 컴파일한다. xUnit 같음 시험이 정답 묶음과 걸음마다 맞춘다. 엔진 C# 파일은 JS 절과 1:1로 나눠 나란히 읽으며 옮긴다.

**Tech Stack:** .NET 10 SDK(빌드 · 시험), Core = netstandard2.1 · C# 9, xUnit, Newtonsoft.Json 13.0.3, Node 22(기록기).

**Spec:** `docs/superpowers/specs/2026-12-02-unity-migration-design.md` — 4장(제약) · 6.1~6.3(배치 · 카드 데이터 · Core) · 7장(정답지 비교) · 8장 단계 1~2.

**범위:**
- 이 계획 = 설계 8장의 1단계 전부 + 2단계 중 **대전 규칙 · AI · 서버 대전 규칙**.
- 2단계의 메타 규칙(store · economy · fusion · rewards · quests · level · trade · expedition · pilgrim-rules)은 서버(5단계)만 쓰므로 다음 계획 "Core 메타 규칙"에서 한다.
- 떠오르는 글자는 이 계획에서는 JS와 같은 `(target, text, cls)`로 옮긴다. 형 있는 필드(무엇이 · 얼마나 · 어느 능력)와 준비 단계 행동이 돌려줄 사건 목록은 Unity 대전 계획(3단계)에서 연출 지휘자와 함께 붙인다 — 설계 6.3 사건 모델의 나머지 절반이다.
- 이 계획은 Unity 에디터 없이 dotnet만으로 끝난다. Unity 6 LTS 설치는 3단계(대전 한 판) 계획의 첫 Task에서 한다 — 그때 `com.etherion.core` 패키지가 Unity에서 컴파일되는지 처음 확인한다.
- 그림 · 소리 도구(`tools/art` · `tools/sfx`)가 JS 대신 `Data/` JSON을 읽게 고치는 일은 JS를 지우는 7단계 계획에서 한다(그때까지 JS가 남아 있다).

## Global Constraints

- 기준 커밋 `b7deed93`의 `js/`가 정답이다. 이 계획 동안 `js/` · `server/`는 읽기만 하고 고치지 않는다.
- Core 소스는 `unity/Packages/com.etherion.core/Runtime/**` 한 곳에만 둔다. `dotnet/Etherion.Core/Etherion.Core.csproj`는 그 파일을 `<Compile Include>`로 컴파일한다. `TargetFramework` netstandard2.1, `LangVersion` 9.0, `Nullable` disable.
- Core asmdef는 `"noEngineReferences": true`로 둔다(UnityEngine 참조 금지).
- Core의 외부 의존성은 Newtonsoft.Json뿐이다(dotnet 13.0.3 / Unity `com.unity.nuget.newtonsoft-json` 3.2.1).
- **static 가변 상태 금지.** JS 전역(`G` · `RNG` · `RNG_GAME` · `UID` · `CARDS` · `RULES`)은 `Match` · `CombatCtx` · `GameData` 인스턴스 필드로 옮긴다. 바뀌지 않는 등록부(`SPELL_OPS` 표 등)만 `static readonly`.
- **이름 규칙.**
  - 데이터 · 상태 클래스의 필드 이름 = JS 속성 이름 그대로(`a` · `d` · `h` · `rb` · `dmg` · `keep` · `crysBank` …, public 필드).
  - 메서드 이름 = JS 함수 이름의 PascalCase(`runCombatCore` → `RunCombatCore`).
- **엔진 파일 나눔.** 엔진 C# 파일은 JS 절과 1:1(`partial static class Engine`, `Engine.<절>.cs`)이고, 파일 머리에 옮긴 JS 줄 범위를 적는다.
- **정렬 · 비교.** 정렬은 `JsSort.Stable`만 쓴다(`List<T>.Sort` · `Array.Sort` 금지). 문자열 비교는 `string.CompareOrdinal`.
- **실수 → 정수**는 `JsMath`만 거친다. `(int)` 캐스트 · `Math.Round` · `Convert.ToInt32`는 금지한다(Task 17의 소스 검사가 막는다. 꼭 필요한 줄은 끝에 `// js-ok` 주석).
- **키 순서.** JS 객체 키 순서에 기대는 자리(덱 `cards` · 저주 · 오라 · aideck 결과)는 `OrderedMap<TKey,TValue>`(삽입 순)으로.
- **이상한 동작은 고치지 않는다.** `docs/unity/QUIRKS.md`에 적는다(JS 파일:줄 · 무엇이 · 왜 이상한지).
- **정답 묶음 보관.** 큰 정답 묶음은 git에 넣지 않는다(`tools/oracle/golden/`은 gitignore, `tools/oracle/golden/smoke/`만 커밋).
- **커밋.** 커밋 메시지는 한국어로 쓰고 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **핸드 순서를 바꾼 컴퓨터 판:** JS는 온라인에서만 `order`를 기록해 이어하기 · 다시보기가 어긋날 수 있다. Core는 모든 판에서 `order`를 기록하고, 순서를 바꾼 판을 다시 두면 같아야 한다. → Task 13 `Replay_WithHandReorder_SameResult`.
2. **전투 중 코인 다시 굴리기:** 덮어쓰기 표 + 같은 시드로 전투를 처음부터 다시 돈다. 다시 굴린 판이 정답과 같아야 한다. → Task 13 `Matches_WithReflip_MatchGolden`.
3. **두 판을 동시에(스레드 둘 · 데이터 둘):** static 상태가 새면 서버에서 판이 섞인다. → Task 16 `TwoMatchesInParallel_EachMatchesGolden`.
4. **음수 · .5의 반올림과 내림:** C# 캐스트는 0 쪽으로 자르고, `Math.Round`는 짝수 쪽으로 반올림한다. → Task 4 `JsMath_RoundFloorTrunc_MatchJs`, Task 17 `Core_HasNoForbiddenCalls`.
5. **덱 사전의 순서:** 서버 JSON에서 온 덱 순서 그대로 쌓아야 같은 셔플이 나온다. → Task 13 `Deck_BuiltInConfigOrder`.

---

## File Structure

```
.gitignore                                  + dotnet/**/bin, dotnet/**/obj, tools/oracle/golden/* (!golden/smoke)
docs/unity/QUIRKS.md                        옮기다 찾은 이상한 동작
dotnet/Etherion.sln
dotnet/Etherion.Core/Etherion.Core.csproj   Runtime/**/*.cs를 컴파일
dotnet/Etherion.Core.Tests/                 xUnit
  Basics/  JsMathTests · RngTests · DataTests · CanonTests · StateTests
  ParityKit/  GoldenReader · StepDiff · ParityFeatures · ParityRun
  Parity/  FightParityTests · MatchParityTests · AiParityTests · ServerParityTests
  Legacy/  옛 tools/*/test.js를 옮긴 것 (Task 18)
dotnet/Etherion.Tools/                      parity · sim 명령 (Task 17)
unity/Packages/com.etherion.core/
  package.json
  Data/  manifest.json · rules.json · tables.json · keywords.json · decks.json · cards/<깃발>.json · cards/_misc.json
  Runtime/Etherion.Core.asmdef
  Runtime/CoreInfo.cs
  Runtime/Js/      JsMath · JsSort · OrderedMap
  Runtime/Rng/     Mulberry32 · Reflip · HmacStream
  Runtime/Data/    GameData · CardDef · Gift · ItemDef · SpellDef · RulesDef · Tables
  Runtime/State/   Match · Player · CardInst · UnitTurn · Keep
  Runtime/Canon/   CanonWriter · ICanon
  Runtime/Combat/  CombatCtx · Step · Fx
  Runtime/Engine/  Engine.<절>.cs (Task 8~12)
  Runtime/Flow/    MatchFlow.*.cs · Headless · IMoveSource (Task 13)
  Runtime/Ai/      AiNormal · AiHard · AiDeck · Grades (Task 14~15)
  Runtime/Online/  ServerMatch (Task 16)
tools/oracle/
  README.md · load.js · export.js · canon.js · scenarios.js · bot.js · record.js · fields.js · test.js
  fixtures/canon_cases.json
  golden/smoke/   커밋하는 작은 묶음
```

## 정답 묶음 형식 (Task 3이 만들고 Task 4~18이 읽는다)

모든 값은 `canon`(Task 3) 형식의 JSON이다. 큰 파일은 `.jsonl.gz`(한 줄에 하나).

- **`rng.jsonl`**
  - `{"kind":"m32","seed":<int>,"out":[20개]}`
  - `{"kind":"reflip","seed":s,"turn":t,"n":n,"uid":u,"idx":i,"out":d}`
  - `{"kind":"hmac","key":"<hex>","out":[40개]}`
- **`fights.jsonl.gz`** (한 줄에 전투 하나 — `runCombatCore` 한 번)
  - `{"id","set":"vanilla|card|mixed","tags":[정렬된 기능 열쇠],"seed","ai","turn","sides":[Side,Side],"steps":[Step],"after":[Player,Player]}`
  - `Side` = 시험 도구 `side()`와 같은 최소 플레이어 `{idx,name,life,crystals,burn,reload,bonus,group,field:[{uid,id,item:{id,coins:[]}|null}|null ×5]}`
  - `Step` = 엔진 `recPush` 한 걸음 `{fx,dur,floats:[[target,text,cls]],logs:[[text,cls]],snap}`
  - `after` = 전투 뒤 플레이어 전체(유닛 `t` 포함)
- **`matches.jsonl.gz`** (한 줄에 판 하나)
  - `{"id","set":"botbot|botnormal|normal|hard","seed","p0":Cfg,"p1":Cfg,"timeline":[Ev],"result":{winner,turn,broken,kills}}`
  - `Cfg` = `{name,group,cards:[[id,n],…],isAI,ai}` — **`cards`는 순서 있는 쌍 목록**
  - `Ev`는 다음 중 하나:
    - `{"t":"start",state}`
    - `{"t":"mull",who,u:[uid],state}`
    - `{"t":"act",who,fn,a:[…],state}` — `fn`은 `REPLAY_ACTS` 7개 중 하나
    - `{"t":"order",who,hand:[uid],state}`
    - `{"t":"ai",who,state}` — 컴퓨터가 준비를 마친 뒤
    - `{"t":"ready",who}`
    - `{"t":"coin",turn,n,p,uid,idx}`
    - `{"t":"combat",turn,seed,steps:[Step],state}`
    - `{"t":"end",state}`
  - `state` = `{turn,attacker,phase,uid,players:[Player 전체 — deck · hand · field · burn · fell · crystals · life …]}` (`reg`는 뺀다)
- **`aideck.jsonl`**: `{"group","player":[[id,n]],"seed","out":[[id,n]]}`
- **`online.jsonl.gz`**: `{"id","key":"<hex>","p0","p1","log":[move],"views":[{"after":i,"who":0|1,"view":mView 결과}],"result"}`
- **`coverage.json`**: `{"cards":{id:등장 수},"ops":{op:발동 수}}`
- **`fields.json`**: 상태에 나온 모든 열쇠와 값 종류(Task 6)

**기능 열쇠(tags):** 전투에 나온 카드들의 다음 값을 모은 것이다.
- gift 열쇠(`evName` · `evText` 뺌)
- item 능력 열쇠(`id n g lv cat cls icon a d h co desc prev ev9 limit special` 뺌)
- 마법 op 이름
- 유니크 능력 `u:<이름>`
- 레어 오라 `aura`
- 깃발 고유 규칙 `flag:<깃발>`(빛의 몸 · 물의 몸 · 새벽빛처럼 그 깃발 유닛 전부에 붙는 규칙이 있는 깃발만)
- 아무 능력 없는 유닛만 나온 전투는 `vanilla`.

---

### Task 1: 저장소 뼈대

**Files:**
- Create: `unity/Packages/com.etherion.core/package.json`, `Runtime/Etherion.Core.asmdef`, `Runtime/CoreInfo.cs`
- Create: `dotnet/Etherion.sln`, `dotnet/Etherion.Core/Etherion.Core.csproj`, `dotnet/Etherion.Core.Tests/Etherion.Core.Tests.csproj`, `dotnet/Etherion.Core.Tests/Basics/SmokeTests.cs`
- Create: `docs/unity/QUIRKS.md`(머리말만)
- Modify: `.gitignore`

**Interfaces:**
- Produces: `Etherion.Core.CoreInfo.BaselineCommit` (const string `"b7deed93"`), 빌드 명령 `dotnet test dotnet/Etherion.sln`.

- [ ] **Step 1: 실패하는 시험 쓰기** — `SmokeTests.CoreAssembly_IsEtherionCore`

```csharp
[Fact] public void CoreAssembly_IsEtherionCore() {
    Assert.Equal("Etherion.Core", typeof(Etherion.Core.CoreInfo).Assembly.GetName().Name);
    Assert.Equal("b7deed93", Etherion.Core.CoreInfo.BaselineCommit);
}
```

- [ ] **Step 2: 돌려 실패 확인** — `dotnet test dotnet/Etherion.sln` → 컴파일 실패(`CoreInfo` 없음).
- [ ] **Step 3: 뼈대 만들기**
  - `package.json`: `name` `com.etherion.core`, `version` `0.1.0`, `unity` `6000.0`, `dependencies` `{"com.unity.nuget.newtonsoft-json":"3.2.1"}`.
  - asmdef: `name` `Etherion.Core`, `noEngineReferences: true`, `references: []`, `overrideReferences: true`, `precompiledReferences: ["Newtonsoft.Json.dll"]`.
  - csproj: `<Compile Include="../../unity/Packages/com.etherion.core/Runtime/**/*.cs" />`, `EnableDefaultCompileItems` false, Newtonsoft.Json 13.0.3.
  - Tests: net10.0, xUnit, 프로젝트 참조.
- [ ] **Step 4: 돌려 통과 확인** — `dotnet test dotnet/Etherion.sln` → `Passed: 1`.
- [ ] **Step 5: C# 9 문턱 확인** — Core 파일 하나에 `global using System;`을 잠시 넣고 `dotnet build dotnet/Etherion.Core` → `CS8773`(C# 9에 없는 기능)로 실패하는지 본다 → 그 줄을 지운다.
- [ ] **Step 6: 커밋** — `Unity 이전: Core 패키지 · dotnet 솔루션 뼈대`

### Task 2: 기록기 로더 + 카드 데이터 내보내기

**Files:**
- Create: `tools/oracle/load.js`, `tools/oracle/export.js`, `tools/oracle/test.js`, `tools/oracle/README.md`
- Create(생성물, 커밋함): `unity/Packages/com.etherion.core/Data/*`

**Interfaces:**
- Produces:
  - `require('tools/oracle/load').loadRules({ wording = true } = {}) -> vm context`
    - 스크립트 순서: `index.html`의 `js/data.js` ~ `js/cards.js` 순서 그대로, 이어서 `wording.js` · `lore.js` · `grades.js`(wording 끔이면 이 셋을 뺀다), 그다음 `engine.js` · `game.js`(`/* ---------- 화면 ----------` 앞까지) · `aihard.js` · `aideck.js`.
    - DOM 대역 · `Math.random` 시드 교체는 `tools/balance/harness.js`와 같게 한다.
    - context에 `ev(src)` · `seed(n)` · `playHeadless(cfg)`를 붙인다.
  - `Data/` 파일들:
    - `manifest.json` `{baseline, activeCount, totalCount, groups, functions:[…]}`
    - `rules.json`(= `RULES`)
    - `cards/<깃발>.json` · `cards/_misc.json`(깃발 없는 카드 · 토큰): 카드 id → 카드. 파일 안 순서는 `CARDS` 순서. 각 카드에 `active`(CARD_LIST 안이면 true)를 붙인다.
    - `decks.json` `{STARTER_DECKS, HARD_DECKS}` — 덱은 `[[id,n],…]`
    - `keywords.json` `{ITEM_KW, ITEM_KW_SHORT, SPELL_KW, SPELL_BRIEF, UNIQUE_ABIL, RARE_AURA, ABIL_WHEN, ON_EQUIP_KW}`
    - `tables.json`: 데이터 파일(`data.js` ~ `grades.js`)이 만든 전역 중 함수가 아니고, 위 파일에 들어가지 않은 것 전부(예: `GROUPS` · `GROUP_IDS` · `FACTIONS` · `ABYSS` · `ELF_BOW_UNITS` · `RETIRED_CARDS`). 고르는 법: 데이터 파일을 읽기 전후의 전역 이름을 견준다.
  - 데이터 파일이 만든 **함수** 전역의 이름은 `manifest.functions`에 적는다(옮길 코드 목록 — 예: `itemAbilities` · `unitAbilSlots` · `pinModesOf` · `gradeOf` · `deckScore`).

- [ ] **Step 1: 실패하는 시험 쓰기** — `tools/oracle/test.js export`가 다음을 검사한다.
  - `manifest.activeCount === 689`, `manifest.totalCount === 924`, `manifest.baseline === "b7deed93"`
  - `cards/B1.json`의 `B1-03`: `a 4`, `d 0`, `h 1`, `lv 1`, `gift {"ignite":1}`, `co [["a",1,1],["h",1,1]]`, `active true`
  - `rules.json`이 `{"deckSize":50,"maxCopies":4,"startLife":50,"lifeCap":50,"handSize":6,"slots":5,"essence":0,"maxCrystals":13,"crystalsPerTurn":1,"coinP":0.5}`와 같음
  - `decks.json`의 `STARTER_DECKS.B1` 앞 세 쌍이 `["B1-02",2]`, `["B1-05",3]`, `["B1-08",1]`
  - export를 두 번 돌리면 파일 바이트가 같음
  - 어떤 JSON에도 함수 · `undefined` 흔적이 없음
- [ ] **Step 2: 돌려 실패 확인** — `node tools/oracle/test.js export` → 파일 없음으로 실패.
- [ ] **Step 3: `load.js` · `export.js` 구현** — JSON은 2칸 들여쓰기, 키 순서는 JS 순서 그대로(`canon`이 아니다 — 사람이 고치는 원본이므로).
- [ ] **Step 4: 돌려 통과 확인** — `node tools/oracle/export.js && node tools/oracle/test.js export` → `export: all ok`.
- [ ] **Step 5: 커밋** — `Unity 이전: 카드 데이터 내보내기(기준 b7deed93)`

### Task 3: 정답 기록기

**Files:**
- Create: `tools/oracle/canon.js`, `fixtures/canon_cases.json`, `scenarios.js`, `bot.js`, `record.js`, `fields.js`
- Modify: `tools/oracle/test.js`(`record` 검사 추가), `tools/oracle/README.md`
- Create(커밋): `tools/oracle/golden/smoke/*`

**Interfaces:**
- Produces:
  - `canon(value) -> string`. 규칙:
    - 객체 키는 UTF-16 코드 단위 순으로 정렬한다.
    - `undefined`인 속성은 뺀다. `null`은 남긴다.
    - `NaN` · `±Infinity`는 `null`, `-0`은 `0`.
    - 정수는 소수점 없이, 정수가 아닌 수는 JS `String(x)`.
    - `|x| < 1e-6` 또는 `|x| >= 1e21`인 0 아닌 수가 나오면 throw.
    - 문자열은 JSON 이스케이프하되 한글은 그대로 둔다. 공백은 넣지 않는다.
  - `fixtures/canon_cases.json`: `[[입력 JSON 또는 {"$num":"-0"} 같은 표식, 기대 문자열], …]` — C# Task 6이 같은 파일을 읽는다.
  - CLI: `node tools/oracle/record.js <rng|fights|matches|aideck|online|all> [--smoke] [--out <dir>]` — 기본 출력은 `tools/oracle/golden/`, `--smoke`는 `golden/smoke/`.
  - `bot.js` "사람 흉내 봇":
    - 자기 시드 난수로 그때 둘 수 있는 행동 중 하나를 고른다: `REPLAY_ACTS` 7가지, 멀리건 무작위 부분 집합, 핸드 순서 바꾸기, 허락될 때 코인 다시 굴리기, 준비 완료.
    - 행동은 게임의 `act*` 함수로만 둔다(`G`를 직접 고치지 않음).
  - 기록 방법: vm 안에서 `act*` · `aiPrep*` · `runCombatCore` · `ctx` · `SPELL_OPS`의 각 op를 감싸 `timeline` · `steps` · `coverage`를 모은다. 전투 기록은 `ctx`가 늘 `rec` 배열을 받게 해서 얻는다.
- 묶음 크기:
  - `--smoke`: 전투 100(vanilla 30 · card 50 · mixed 20), 판 20(botbot 8 · botnormal 6 · normal 4 · hard 2), aideck 20, online 5.
  - `all`:
    - 전투: vanilla 400 + card(활성 카드마다 4 — 공격 / 방어 × 시드 2, 같은 편은 vanilla 유닛 2기, 상대는 vanilla 유닛 3기) + mixed 2,000
    - 판: 깃발 81쌍 × (botbot 40 · botnormal 40 · normal 42 · hard 2) = 10,044판
    - aideck 500, online 500
    - 덮개 채우기: 판이 1만을 넘고, `coverage`에서 활성 카드 689장 · op 74개가 모두 1 이상이 될 때까지 그 카드를 넣은 판을 더 돌린다.
  - **hard는 JS로 오래 걸린다**(판당 몇 분). `all`은 몇 시간 걸리는 명령으로 README에 적는다.
  - `--jobs <n>`: 일을 n개의 자식 프로세스로 나눠 돌리고, 결과는 정해진 순서(묶음 · id 순)로 합친다 — `--jobs 1`과 `--jobs 4`의 출력 바이트가 같아야 한다.
  - `--limit <n>`: 묶음마다 앞에서부터 n개만(명령이 도는지 빨리 확인하는 용도).

- [ ] **Step 1: 실패하는 시험 쓰기** — `tools/oracle/test.js record`
  - `canon_cases.json`의 모든 경우가 기대 문자열과 같다. 최소 경우: `{"b":1,"a":[1,0.25,-0]}` → `{"a":[1,0.25,0],"b":1}`, `{"x":undefined,"y":null}` → `{"y":null}`, `"불꽃"` → `"불꽃"`, `1/3` → `0.3333333333333333`.
  - `record.js all --smoke`를 두 번 돌리면 모든 파일 바이트가 같다.
  - 판마다 `Math.random` 시드를 바꿔(`ctx.seed(1)` / `ctx.seed(99991)`) 다시 기록해도 같다(판 결과에 `Math.random`이 섞이지 않음).
  - wording 켬 / 끔으로 smoke 판을 돌린 `result`가 같다. **다르면 멈추고 사용자에게 알린다** — 서버 검산(wording 없음)과 화면(wording 있음)의 규칙이 이미 다르다는 뜻이다.
  - smoke `coverage.json`이 있고, `matches` 줄마다 `timeline`이 `start`로 시작해 `end`로 끝난다.
- [ ] **Step 2: 돌려 실패 확인** — `node tools/oracle/test.js record` → 실패.
- [ ] **Step 3: `canon.js` · `scenarios.js` · `bot.js` · `record.js` · `fields.js` 구현**
  - `fields.js`: 정답 묶음의 `state` · `steps[].snap` · `after`를 훑어 플레이어 · 카드 인스턴스 · `t` · `t.keep` · `fx`의 모든 열쇠와 값 종류를 `golden/fields.json`(smoke면 `golden/smoke/fields.json`)에 쓴다.
- [ ] **Step 4: 돌려 통과 확인** — `node tools/oracle/record.js all --smoke && node tools/oracle/fields.js --smoke && node tools/oracle/test.js record` → `record: all ok`.
- [ ] **Step 5: 큰 묶음 명령 확인(커밋 안 함)** — `node tools/oracle/record.js all --limit 3 --jobs 2 --out <임시 폴더>`가 끝까지 돌고 모든 파일을 만드는지, `--jobs 1`과 바이트가 같은지 본다. **전체 `record.js all`은 이 Task가 돌리지 않는다** — Task 3 검토가 끝난 뒤 컨트롤러가 뒤에서 `node tools/oracle/record.js all --jobs 6 && node tools/oracle/fields.js`로 돌리고, `golden/coverage.json`에서 카드 689 · op 74가 모두 1 이상인지 본다. 그동안 Task 4~는 smoke로 진행한다.
- [ ] **Step 6: 커밋** — `golden/smoke/`와 기록기 코드. 메시지 `Unity 이전: JS 정답 기록기 · smoke 묶음`

### Task 4: JS 셈 · 정렬 · 난수

**Files:**
- Create: `Runtime/Js/JsMath.cs`, `Runtime/Js/JsSort.cs`, `Runtime/Js/OrderedMap.cs`, `Runtime/Rng/Mulberry32.cs`, `Runtime/Rng/Reflip.cs`, `Runtime/Rng/HmacStream.cs`
- Test: `Basics/JsMathTests.cs`, `Basics/RngTests.cs`

**Interfaces:**
- Consumes: `golden/smoke/rng.jsonl`(Task 3)
- Produces:
  - `static class JsMath { int Imul(int a, int b); int ToInt32(double x); uint ToUint32(double x); double Round(double x); double Floor(double x); double Ceil(double x); double Trunc(double x); int FloorInt(double x); int RoundInt(double x); }` — `Round`는 JS `Math.round`(0.5는 +∞ 쪽).
  - `static class JsSort { void Stable<T>(List<T> list, Comparison<T> cmp); }`
  - `sealed class OrderedMap<TKey,TValue> : IEnumerable<KeyValuePair<TKey,TValue>>` — 삽입 순서, 지운 뒤 다시 넣으면 맨 뒤(JS 객체와 같음). 숫자처럼 생긴 문자열 키의 JS 정렬은 따르지 않는다 — 카드 id에는 없다.
  - `sealed class Mulberry32 { Mulberry32(int seed); double Next(); }` (`game.js` / `engine.js:100`과 비트 단위로 같게)
  - `static class Reflip { double Rand(int seed, int turn, int n, int uid, int idx); }` — `game.js:65-69` 식 그대로.
  - `sealed class HmacStream { HmacStream(byte[] key); double Next(); }` — `server/matchwork.js` `stream()` 그대로(32바이트 블록마다 `HMAC-SHA256(key, "r"+i)`, 큰 쪽 먼저 uint32 ÷ 2^32).

- [ ] **Step 1: 실패하는 시험 쓰기**

```csharp
[Fact] public void Mulberry32_Seed7_FirstThree() {
    var r = new Mulberry32(7);
    Assert.Equal(0.011704753153026104, r.Next());
    Assert.Equal(0.06195825757458806, r.Next());
    Assert.Equal(0.97690763277933, r.Next());
}
[Fact] public void JsMath_RoundFloorTrunc_MatchJs() {
    Assert.Equal(0.0, JsMath.Round(-0.5)); Assert.Equal(3.0, JsMath.Round(2.5)); Assert.Equal(-2.0, JsMath.Round(-2.5));
    Assert.Equal(-2, JsMath.FloorInt(-1.5)); Assert.Equal(-1.0, JsMath.Trunc(-1.5));
    Assert.Equal(-1, JsMath.ToInt32(4294967295.0)); Assert.Equal(4294967295u, JsMath.ToUint32(-1));
}
[Fact] public void JsSort_Stable_KeepsTieOrder() { /* (key,tag) 쌍 [(1,a),(0,b),(1,c),(0,d)]를 key로 정렬 → b,d,a,c */ }
[Fact] public void OrderedMap_ReinsertGoesLast() { /* a,b,c 넣고 a 지우고 a 다시 → b,c,a */ }
[Fact] public void Rng_MatchesGolden() { /* rng.jsonl의 m32 · reflip · hmac 모든 줄이 같음(double 완전 일치) */ }
```

- [ ] **Step 2: 돌려 실패 확인** — `dotnet test dotnet/Etherion.sln --filter "FullyQualifiedName~Basics"` → 컴파일 실패.
- [ ] **Step 3: 구현** — `Imul`은 `unchecked(a * b)`, `>>> 0`은 `(uint)` 변환. `HmacStream`은 `System.Security.Cryptography.HMACSHA256`.
- [ ] **Step 4: 돌려 통과 확인** — 같은 명령 → 모두 통과.
- [ ] **Step 5: 커밋** — `Core: JS 셈 · 안정 정렬 · 순서 사전 · 난수 셋`

### Task 5: 게임 데이터 모델 + 로더

**Files:**
- Create: `Runtime/Data/GameData.cs`, `CardDef.cs`, `Gift.cs`, `ItemDef.cs`, `SpellDef.cs`, `RulesDef.cs`, `Tables.cs`
- Test: `Basics/DataTests.cs`

**Interfaces:**
- Consumes: `Data/*`(Task 2), `OrderedMap`(Task 4)
- Produces:
  - `sealed class GameData { static GameData Load(string dataDir); static GameData Load(Func<string,string> readFile); string Baseline; RulesDef RULES; IReadOnlyDictionary<string,CardDef> CARDS; IReadOnlyList<CardDef> CARD_LIST; OrderedMap<string,OrderedMap<string,int>> STARTER_DECKS, HARD_DECKS; Keywords KW; Tables T; }`
    - `readFile`는 `Data/` 기준 상대 경로를 받는다(Unity는 나중에 TextAsset으로 넘긴다).
  - `CardDef` · `Gift` · `ItemDef` · `SpellDef`: JS 속성 이름 그대로인 public 필드다. 열쇠 목록은 `Data/cards/*.json`에 나온 열쇠 전부(gift 33종 · item 56종 등).
  - `sealed class DataException : Exception` — 모르는 열쇠를 만나면 `"<카드 id>: unknown key '<열쇠>'"`로 던진다(조용히 버리지 않는다).

- [ ] **Step 1: 실패하는 시험 쓰기**

```csharp
[Fact] public void Load_CountsMatchManifest() { var d = TestData.Load(); Assert.Equal(689, d.CARD_LIST.Count); Assert.Equal(924, d.CARDS.Count); }
[Fact] public void Load_B1_03() { var c = TestData.Load().CARDS["B1-03"];
    Assert.Equal(4, c.a); Assert.Equal(0, c.d); Assert.Equal(1, c.h); Assert.Equal(1, c.lv); Assert.Equal(1, c.gift.ignite); Assert.Equal("B1", c.group); }
[Fact] public void Load_RejectsUnknownKey() { /* B1-03에 "zzz":1을 넣은 JSON을 readFile로 넘김 → DataException, 메시지에 "B1-03"과 "zzz" */ }
[Fact] public void Load_StarterDeckOrderPreserved() { var k = TestData.Load().STARTER_DECKS["B1"].Select(p => p.Key).Take(3); Assert.Equal(new[]{"B1-02","B1-05","B1-08"}, k); }
[Fact] public void Load_RulesExact() { var r = TestData.Load().RULES; Assert.Equal(50, r.deckSize); Assert.Equal(5, r.slots); Assert.Equal(13, r.maxCrystals); Assert.Equal(0.5, r.coinP); }
```

`TestData.Load()`는 저장소 뿌리(위로 올라가며 `unity/Packages/com.etherion.core`가 있는 곳)의 `Data/`를 읽는 시험 도우미다.

- [ ] **Step 2: 돌려 실패 확인** → 컴파일 실패.
- [ ] **Step 3: 구현** — Newtonsoft `JsonTextReader`로 읽고, 열쇠마다 명시적으로 넣는다(리플렉션 매핑 금지 — IL2CPP 잘림).
- [ ] **Step 4: 돌려 통과 확인** → 통과.
- [ ] **Step 5: 커밋** — `Core: 카드 데이터 모델 · 엄격한 로더`

### Task 6: 판 상태 모델 · 복사 · 정규 스냅숏

**Files:**
- Create: `Runtime/State/Match.cs`, `Player.cs`, `CardInst.cs`, `UnitTurn.cs`, `Keep.cs`, `Runtime/Canon/ICanon.cs`, `Runtime/Canon/CanonWriter.cs`
- Test: `Basics/CanonTests.cs`, `Basics/StateTests.cs`

**Interfaces:**
- Consumes: `golden/smoke/fields.json` · `matches.jsonl.gz` · `fixtures/canon_cases.json`(Task 3)
- Produces:
  - `Match`(JS `G`의 판 부분: `mode turn attacker phase reg players rules cfg vlog broken kills leave winner reason` + `uid` 카운터 + `GameData D` + `Func<double> rand`) — `double GRand()`는 `rand()`를 부른다(JS `GRand`). 판 결과를 바꾸는 난수는 모두 이것만 쓴다.
  - `Player`(`game.js:81-82` 열쇠 전부 + `fields.json`에 나온 것)
  - `CardInst {uid,id,item,summoned,t,mod,modBy,hc,from,tokTemp,phantom}`
  - `UnitTurn`(= `t`, `fields.json`의 `t` 열쇠 전부)
  - `Keep`(= `t.keep`)
  - 각 클래스는 `Clone()`(JS `JSON.parse(JSON.stringify())`와 같은 깊은 복사)과 `ICanon.WriteCanon(CanonWriter w)`를 가진다.
  - `static class Canon { string Write(ICanon o); string WriteValue(object v); }` — Task 3 `canon` 규칙 그대로. 시험에서 정답 JSON을 상태로 읽는 `StateJson.ReadMatchState(string json, GameData d) -> Match`.

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Canon_Fixtures_MatchJs`: `canon_cases.json` 모든 경우가 같은 문자열.
  - `StateModel_CoversAllGoldenKeys`: `fields.json`의 열쇠마다 해당 클래스에 같은 이름 필드가 있다(시험 안에서는 리플렉션 써도 됨).
  - `Canon_RoundTrip_GoldenStates`: smoke `matches`의 모든 `state`를 `ReadMatchState`로 읽고 `Canon.Write` → 원래 문자열과 같다.
  - `Clone_IsDeep`: 복사본의 유닛 `t.keep` 값을 고쳐도 원본 `Canon.Write`가 그대로다.
- [ ] **Step 2: 돌려 실패 확인** → 실패.
- [ ] **Step 3: 구현** — 열쇠가 없을 수도 있는(JS `undefined`) 필드는 nullable이고, 비어 있으면 canon에서 뺀다. `fields.json`의 값 종류에 `null`이 있는 열쇠는 JS가 `null`을 일부러 넣는 곳이다 — 이런 필드는 "없음"과 "null"을 따로 담을 수 있게 하고(방법은 짓는 사람이 정함), `Canon_RoundTrip_GoldenStates`가 둘을 구분하는지 지킨다.
- [ ] **Step 4: 돌려 통과 확인** → 통과.
- [ ] **Step 5: 커밋** — `Core: 판 상태 모델 · 깊은 복사 · 정규 스냅숏`

### Task 7: 같음 시험 틀 (ParityKit)

**Files:**
- Create: `dotnet/Etherion.Core.Tests/ParityKit/GoldenReader.cs`, `StepDiff.cs`, `ParityFeatures.cs`, `ParityRun.cs`
- Create: `Runtime/Combat/Step.cs`, `Runtime/Combat/Fx.cs`, `Runtime/Combat/CombatCtx.cs`(필드만, 동작은 Task 8)
- Test: `ParityKit/ParityKitTests.cs`

**Interfaces:**
- Produces:
  - `Step { Fx fx; int dur; List<(string target,string text,string cls)> floats; List<(string text,string cls)> logs; Snap snap; }` — `ICanon`, JS `recPush`(engine.js 316-325) 모양 그대로.
  - `Snap { List<SnapPlayer> players; OrderedMap<string,UnitTurn> units; OrderedMap<string,string> toks; }`, `SnapPlayer { List<int?> field; int life; List<string> crystals, burn, fell; int reload, bonus; int? light; }` — `recPush`가 남기는 열쇠 그대로(`fields.json`과 맞춘다). `Step.cs`에 함께 둔다.
  - `Fx`: `act tgt hit thr sn chain pierce dg counter coin coinRes spellCoin reveal spell shown shatter conjure pyre fizzle aura auraSrc swell` + `fields.json`에 나온 `fx` 열쇠 전부(nullable).
  - `GoldenReader.Fights(string file)`, `GoldenReader.Matches(string file)` → 줄마다 원문 JSON + 읽은 머리(`id` · `tags` · `set`).
  - `StepDiff.First(IReadOnlyList<string> expectedCanon, IReadOnlyList<string> actualCanon) -> Divergence?` — `Divergence { int step; string path; string expected; string actual; }`, 경로 예 `steps[12].snap.units.7000003.dmg`.
  - `ParityFeatures.Ported`: `HashSet<string>` — 지금까지 옮긴 기능 열쇠. Task 8~12가 늘린다.
  - `ParityRun.Fights(string file, Func<string, IReadOnlyList<Step>> run) -> Report { int total, skipped, passed; List<(string id, Divergence d)> failed; }` — `run`은 정답 한 줄(JSON 원문)을 받아 C# 걸음 목록을 돌려준다. `tags`가 `Ported`에 다 들지 않은 줄은 건너뛴다(skipped).
  - 시험 정답 위치: 환경 변수 `ETHERION_GOLDEN`, 없으면 `<repo>/tools/oracle/golden`. 없으면 `smoke/`.

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `StepDiff_NoneForIdentical`
  - `StepDiff_FindsAlteredField`: smoke fight 하나의 `steps[3].snap`에서 숫자 하나를 바꿔 넣으면 `step == 3`이고 `path`가 그 열쇠로 끝난다.
  - `GoldenReader_ReadsSmoke`: smoke fights 100줄 · matches 20줄.
- [ ] **Step 2 ~ 4**: 실패 확인 → 구현 → `dotnet test --filter "FullyQualifiedName~ParityKit"` 통과.
- [ ] **Step 5: 커밋** — `Core 시험: 정답 비교 틀`

### Task 8: 엔진 바탕 (engine.js 1–863)

**Files:**
- Create: `Runtime/Engine/Engine.Abil.cs`(1–164: `abilOf` 등), `Engine.Turn.cs`(165–204: `resetTurn`), `Engine.Coins.cs`(205–280), `Engine.Ctx.cs`(281–326: `ctx` · `step` · `recPush` · `fl` · `lg` · `resetRng` · `setCombatRules`), `Engine.Hurt.cs`(327–432), `Engine.Cast.cs`(433–565), `Engine.Attack.cs`(566–732: `snipeOne` · `attackOne`), `Engine.CombatCore.cs`(733–830), `Engine.AiState.cs`(831–863: `cloneSide` · `evalScore` · `simulate` · `unitWorth`)
- Create: `Runtime/Engine/Engine.Stubs.cs` — 바탕이 부르는 뒤 절 함수(`uPreSweep` · `uPostSweep` · `rareAuraSync` · 깃발 갈래 훅들)의 임시 본체. 아무것도 바꾸지 않는 값을 돌려준다. Task 9~12가 하나씩 지우고, Task 12 끝에 파일을 지운다.
- Create: 엔진이 부르는 카드 함수(`cards.js`의 `pinModesOf` · `unitAbilSlots` · `abilSlotsOf` · `itemAbilities`) → `Runtime/Data/CardFns.cs`. `itemAbilities` 문자열 정렬은 `CompareOrdinal`로.
- Test: `Parity/FightParityTests.cs`

**Interfaces:**
- Consumes: Task 4~7 전부.
- Produces:
  - `static CombatCtx Engine.Ctx(GameData D, Player[] P, int ai, int turn, List<Step> rec, CtxOpts opts)` — `CtxOpts { int? seed; Dictionary<string,int> over; RulesDef rules; }`
  - `static void Engine.RunCombatCore(CombatCtx X)`
  - `static void Engine.ResetTurn(GameData D, CardInst it, bool atk)` — 전투 컨텍스트를 만들기 **전에** 불린다(시험 도구 `prep()` · 판 진행). JS `resetTurn`이 다른 전역(`G` 등)을 읽으면 그 값만 매개변수로 더하고 보고서에 적는다.
  - `static void Engine.Step(CombatCtx X, Fx fx, int dur)` — 기록이 없어도(`rec == null`) `RareAuraSync`를 부른다.
  - `static Player[] Engine.CloneSide(...)`, `static double Engine.EvalScore(...)`, `static ... Engine.Simulate(...)` — 매개변수는 JS와 같은 순서.
  - 시험 도우미 `FightCase.Run(GameData D, string json) -> List<Step>`: 정답의 `sides`로 플레이어를 만들고 유닛마다 `ResetTurn` → `Ctx(seed)` → `RunCombatCore` (= `tools/goblin/test.js`의 `fight()`).
- `UnitTurn`(Task 6)에 엔진이 쓰는 열쇠 `soul` · `bombAt` · `rootNow` · `sacTo`를 "없음"이 되는 필드로 더한다(`uPreSweep`이 죽은 유닛에 쓰고 세이렌 걸음이 그 상태를 기록할 수 있다 — 따로 두면 정답과 어긋난다). `a2Mar` · `bloodGone`은 기록되기 전에 유닛이 빠지고, `pierce`는 기준 커밋에서 쓰이지 않는다 — 이 셋은 옮길 때 같은 규칙으로 필드로 둔다. 시험: engine.js의 `.t.<열쇠> =` 쓰기를 모두 찾아 `UnitTurn` 필드와 견주는 가드(Task 7 `CombatCtx_HasEveryJsCtxField`와 같은 방식).
- `ParityFeatures.Ported`에 더할 열쇠(시작 배정): `vanilla ranged throw every crit chain shred magic thorns shield ward lock pin amp evName evText ev`
  - `evName` · `evText` · `ev`는 아이템 열쇠가 그대로 태그에 들어간 것이다. 글(`evName` · `evText`)의 규칙 효과는 `amp` · `lifeEquip` 태그가 따로 맡고, `ev`는 engine.js · game.js 규칙 절 · aihard.js · aideck.js 어디서도 읽지 않는다(2026-12-03 확인). 옮긴 코드가 이 셋을 읽게 되면 이 줄을 고친다.
  - `pin`은 세 가지를 함께 뜻한다(기록기 README): 마법 op `pin`, 아이템 열쇠 `pin`, PN-* 카드의 스탯 표시. 이 Task에서 `pinModesOf` · `floorOf`까지 옮긴다.
  - `amp`는 `gift.evName`이 `/^증폭/`인 유닛([증폭 N], engine.js:42 · 51)이다 — `abilOf` · `amplify` · `AMP_KINDS` · `ampKind`를 이 Task에서 옮긴다.
  - 시작 배정은 짐작이다. 어떤 열쇠의 규칙 코드가 실제로는 다른 절에 있으면 그 열쇠를 그 절의 Task로 옮기고, 이 계획의 해당 Task 줄도 고친다.

- [ ] **Step 1: 실패하는 시험 쓰기** — `Fights_Core_MatchGolden`: `ParityRun.FightsWithAfter(fights, …)`(걸음 + 전투 뒤 플레이어를 함께 견줌, Task 7) 보고서에서 `failed`가 0이고 `passed >= 1`. Task 9~12의 `Fights_*` 시험도 모두 `FightsWithAfter`를 쓴다. 실패하면 처음 어긋난 `id` · `path`를 메시지로 낸다.
- [ ] **Step 2: 돌려 실패 확인** → `Engine` 없음.
- [ ] **Step 3: 옮기기** — JS 함수마다 같은 이름의 PascalCase 메서드로, 줄 순서를 지켜 옮긴다. 이상한 동작은 고치지 말고 `QUIRKS.md`에 적는다.
- [ ] **Step 4: 돌려 통과 확인** — smoke로 먼저, 그다음 `ETHERION_GOLDEN`(큰 묶음)으로 `dotnet test --filter "FullyQualifiedName~Fights_Core"` → `failed 0`.
- [ ] **Step 5: 커밋** — `Core 엔진: 바탕(engine.js 1–863) — 정답 같음`

### Task 9: 마법 등록부 · 소환 규칙 (engine.js 864–1343)

**Files:**
- Create: `Engine.Summon.cs`(870–898 소환 규칙: `tokUid` · `landSlot` · `landAt` · `packField` · `fizzle`)
- Modify: `Runtime/Engine/Engine.SpellOps.cs`(Task 8이 만듦: `SPELL_OPS` 표 74개 이름 · `addStat` · `chain`은 이미 옮김. 이 Task가 `sideUnits` · `setStats` · `statNow`와 923–1343 op 본체를 채운다), `Engine.Stubs.cs`(옮긴 함수의 임시 본체 지움), `ParityFeatures.cs`
- Test: `Parity/FightParityTests.cs`에 `Fights_SpellOps_MatchGolden`

**Interfaces:**
- Produces: `static readonly IReadOnlyDictionary<string, SpellOp> Engine.SPELL_OPS` — `delegate void SpellOp(CombatCtx X, ...)`의 매개변수는 JS `SPELL_OPS` 함수와 같은 순서. Task 8이 JS `Object.keys` 순서의 74개 이름을 한 표에 다 올려 두었다(아직 안 옮긴 op는 `engine.js:<줄> … — Task N`으로 던짐). 이 Task와 Task 11 · 12는 그 던지는 본체를 진짜 본체로 바꾼다.
- 더할 열쇠: `multi echo conjure summon swapPos guard perAlly steal mirror blast sumDef rally hp2a duel dsumA rot swapSt selfHit xchg matchA move drain levelA avg mimic fate negate` (`chain` · `pin`은 Task 8에서 이미 Ported. op `pin` 본체는 이 Task)
- 이 Task에서 op `pin`이 옮겨지면 `mod`를 Ported에 넣어 본다(R27: 태그 없이 뒤 절 코드를 타는 전투 — 남은 던짐 자리가 있으면 그 자리의 Task로 미룬다)

- [ ] **Step 1**: `Fights_SpellOps_MatchGolden` — 지금까지 옮긴 열쇠의 전투 모두 같음.
- [ ] **Step 2**: 실패 확인. **Step 3**: 옮기기. **Step 4**: smoke → 큰 묶음 통과.
- [ ] **Step 5: 커밋** — `Core 엔진: 마법 등록부 · 소환(864–1343)`

### Task 10: 유니크 강화 능력 (engine.js 1344–1663)

**Files:**
- Modify: `Runtime/Engine/Engine.Uniques.cs`(Task 8이 만듦: `uK` · `uHas` · `uSideOf` · `uLive` · `linkSoloOp`은 다 옮김, `uOnHit` · `uPreSweep` · `uBury` · `uPostSweep`는 일부 — 나머지를 채운다), `Engine.Stubs.cs`, `ParityFeatures.cs`
- Test: `Fights_Uniques_MatchGolden`

**Interfaces:**
- 더할 열쇠: `u:*`(`keywords.json` `UNIQUE_ABIL`의 이름 전부), 유니크 카드 gift의 `u`

- [ ] **Step 1 ~ 4**: Task 9와 같은 순서(시험 → 실패 → 옮기기 → smoke · 큰 묶음 통과).
- [ ] **Step 5: 커밋** — `Core 엔진: 유니크 능력(1344–1663)`

### Task 11: 깃발 갈래 ① (engine.js 1664–2230)

**Files:**
- Create: `Runtime/Engine/Engine.RareAura.cs`(1904–1985), `Engine.Elf.cs`(1986–2013)
- Modify: `Engine.Abyss.cs`(1664–1785), `Engine.Mermaid.cs`(1786–1903), `Engine.Goblin.cs`(2014–2163), `Engine.NewAbil.cs`(2164–2230) — 넷 다 Task 8이 일부를 옮겨 만들었다. 나머지를 채운다.
- Modify: `Engine.Stubs.cs`, `ParityFeatures.cs`
- Test: `Fights_FlagsA_MatchGolden`

**Interfaces:**
- 더할 열쇠:
  - 심연: `pact rob leech veil bleed paidSteal confuse phantom tithe paidHit rebirth`
  - 인어: `arcane heal calm mesmer randSwap mindCapture mrPurge mrVeil sortFoe flag:G3`
  - 레어 오라: `aura auraG`
  - 엘프: `retreat volley`
  - 고블린: `ignite farmor scorch detonate gbKegs gbBlast scorchMod`
  - 새 능력: `regen firm purify` (`bash` · `taunt`는 Task 8에서 이미 Ported)
  - [제물](마법 `cost.life`) · `grant`로 준 능력(heal · regen · farmor)은 자기 태그가 없다(R27). 이 Task에서 그 던짐 자리가 다 옮겨지면 `dmg` · `destroy` · `grant`를 Ported에 넣는다.

- [ ] **Step 1 ~ 4**: 같은 순서.
- [ ] **Step 5: 커밋** — `Core 엔진: 깃발 갈래 ①(1664–2230)`

### Task 12: 깃발 갈래 ② (engine.js 2231–3048)

**Files:**
- Create: `Runtime/Engine/Engine.Troll.cs`(2231–2302), `Engine.Claws.cs`(2553–2635, CS-G2 포함), `Engine.ElfBow.cs`(2693–2731), `Engine.MermaidSwell.cs`(2995–3048)
- Modify: `Engine.SpecialItems.cs`(2471–2552, Task 9가 `spDrain`을 옮겨 만듦), `Engine.V395.cs`(2732–2970: 천족 심판 · 엘프 혼란 · 마족 저주, Task 9가 `a1MindEnd`를 옮겨 만듦)
- Modify: `Engine.Celestial.cs`(2303–2470), `Engine.OrcOath.cs`(2636–2692), `Engine.Keraun.cs`(2971–2994) — Task 8이 일부를 옮겨 만들었다.
- Delete: `Engine.Stubs.cs`
- Modify: `ParityFeatures.cs` — 이 Task 끝에 `Ported`는 정답 묶음에 나온 열쇠 **전부**다.
- Test: `Fights_All_MatchGolden`(mixed 포함 모든 전투, `skipped == 0`)
- Test: `Engine_NoTodoLeft` — `Runtime/` 아래 어디에도 `Todo(` · `NotImplementedException`이 남지 않는다(Task 8~11의 임시 본체는 `Engine.Stubs.cs` 밖 절 파일에도 있다).
- `IM_KEPT`(engine.js:56–69 `itemKept` 캐시, QUIRKS 1번): `t.look`이 들어오는 이 Task에서 JS 캐시의 수명(언제 비우는지)을 확인하고, 판 정답에서 결과가 달라질 수 있으면 같은 수명의 캐시로 옮긴다.

**Interfaces:**
- 더할 열쇠:
  - 트롤: `armorCrush hpGather hpSlam`
  - 천족: `a2Hush a2Redeem a2Scale a2Retrib a2Dawn a2Martyr a2Judge a2Wound flag:A2`
  - 특별 아이템: `judge sentry mark huntfire riposte overload devour flow special` (`abOrder`는 Task 8, `drain`은 Task 9에서 이미 Ported — 태그 `drain`은 op `drain`과 [뿌리 흡수]를 함께 뜻한다)
  - 발톱 · 뿔 마법: `g1Crouch g1Victory g1Ram g2Weight negBuff d0Swap`
  - 오크 맹세: `g1Oath g1Grudge`
  - 엘프 활: `a3Arm a3Volley a3Confuse`
  - 마족 저주: `curse a1Hellfire a1Possess a1Dominate`
  - 케라운: `conduct shock`
  - 인어 너울: `tidal swell mrTideNow`
  - 그 밖에 아직 남은 열쇠 전부

- [ ] **Step 1**: `Fights_All_MatchGolden` — `skipped == 0`, `failed == 0`.
- [ ] **Step 2 ~ 4**: 같은 순서.
- [ ] **Step 5: 커밋** — `Core 엔진: 깃발 갈래 ②(2231–3048) — 모든 전투 정답 같음`

### Task 13: 판 진행 규칙 (game.js 규칙 부분)

**Files:**
- Create:
  - `Runtime/Flow/MatchFlow.Start.cs`: `mkInst` · `mkPlayer` · `shuffleG` · `startMatch` · 멀리건
  - `MatchFlow.Prep.cs`: `REPLAY_ACTS` 7개 `actPlace` · `actEquip` · `actCrystal` · `actBurnHand` · `actBurnField` · `actMove` · `actShuffle` + `canPlay` · `crysLeft` · `upkeepOf` · `upkeepDue` · `etherTotal` · `settleUpkeep` · `prepAura`
  - `MatchFlow.Combat.cs`: `runCombat`의 규칙 부분 — 전투 시드 · `cloneForCombat` · `applySnap` · 핸드 얻기 · `compactFields` · `checkEnd` · `turn++` · 공격 바꿈 · `beginTurn`
  - `MatchFlow.Coins.cs`: `coinSwap` · `coinNeg` · `coinBad` · `canReflip` · `reflipRand` · 기록된 코인 다시 굴리기(`replayCoins`)를 덮어쓰기 표로 전투를 처음부터 다시 · 그리고 `coinClash`(game.js ~1960-2020) 안의 **컴퓨터 다시 굴리기 판단**을 순수 함수 `MatchFlow.AiWantsReflip(Match m, Player p, CoinAsk ask) -> bool`로.
    - JS 헤드리스 판은 `coinClash`를 부르지 않아 컴퓨터가 다시 굴리지 않는다(정답 묶음에도 없음). 그러니 `Headless.Play`도 컴퓨터 쪽 다시 굴리기는 기록(`coin` 사건)으로만 둔다. `AiWantsReflip`은 실제로 대전하는 화면(Unity 계획)에서만 부른다.
    - 정답 묶음이 이것을 덮지 못하므로, `AiWantsReflip`은 game.js 코드를 읽고 뽑은 경우들로 따로 시험한다: 손해인 면 · 확률 0 또는 1 · `canReflip` 거짓 · 에테르 모자람 · 이미 봉인(`kept`).
  - `MatchFlow.Misc.cs`: `spellHidden` · `handReorder` · `surrender`
  - `Runtime/Flow/IMoveSource.cs`, `Runtime/Flow/Headless.cs`
- Test: `Parity/MatchParityTests.cs`

**Interfaces:**
- Consumes: Task 4~12.
- Produces:
  - `static Match MatchFlow.Start(GameData D, MatchCfg cfg)` — `MatchCfg` · `SideCfg`는 Task 6이 `Runtime/State/Match.cs`에 만든 것을 그대로 쓴다(`seed` · `verify` · `keepLog` · `p0` · `p1` · `rules` 등 — 새 설정 클래스를 만들지 않는다).
  - 행동: `bool MatchFlow.ActPlace(Match m, Player p, int uid, int? slot)` 등 7개(이름 · 매개변수는 JS 순서) — 둘 수 없으면 false, 상태는 그대로.
  - `void MatchFlow.Mulligan(Match m, Player p, IReadOnlyList<int> uids)`, `void MatchFlow.Reorder(Match m, Player p, IReadOnlyList<int> handUids)`(**모든 판에서 `vlog`에 `order`를 남긴다** — JS는 온라인만. `QUIRKS.md`에 "의도한 차이"로 적는다), `void MatchFlow.Ready(Match m, Player p)`
  - `CombatResult MatchFlow.RunCombat(Match m, IMoveSource s0, IMoveSource s1)` — `CombatResult { List<Step> steps; int seed; }`. 코인 다시 굴리기를 물을 때 그 코인 주인의 `IMoveSource.Reflip`을 부른다.
  - `interface IMoveSource { void Mulligan(Match m, Player p); void Prep(Match m, Player p); bool Reflip(Match m, Player p, CoinAsk ask); }` — `CoinAsk { int turn, n, uid, idx; }`(JS `coin` 기록과 같은 열쇠)
  - `static Match Headless.Play(GameData D, MatchCfg cfg, IMoveSource s0, IMoveSource s1)` — JS `loop(g)`와 같은 차례를 동기식으로.
  - 시험용 `GoldenMoves : IMoveSource`(정답 `timeline`의 사람 쪽 수를 그대로 둠)
- 각 `Ev` 뒤의 `state`를 그 자리에서 견준다(`StepDiff`).

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Matches_BotVsBot_MatchGolden`: `set == "botbot"`인 판 모두 — 사건마다 `state` 같음, 전투마다 `steps` 같음, `result` 같음.
  - `Matches_WithReflip_MatchGolden`: 위 판 중 `coin` 사건이 있는 판만 따로 세어 1 이상이고 모두 같음.
  - `Deck_BuiltInConfigOrder`: `MatchFlow.BuildDeck(SideCfg s) -> List<string>`(섞기 전 덱, `mkPlayer`의 앞부분)이 `cards` `[["B1-36",4],["B1-02",2]]`이면 `B1-36`×4 다음 `B1-02`×2, 거꾸로 주면 거꾸로 쌓는다. 그리고 `cards` 순서가 알파벳 순이 아닌 정답 판 하나의 `start` state 덱이 C#과 같다.
  - `Replay_WithHandReorder_SameResult`: 핸드 순서를 바꾼 botbot 판을 `vlog`만으로 다시 두면 `Canon.Write`(마지막 state)가 같다.
  - `AiWantsReflip_Cases`: 위에 적은 다섯 경우 각각의 기대값(코드에서 읽은 대로, 시험 주석에 game.js 줄 번호).
- [ ] **Step 2 ~ 4**: 실패 확인 → 옮기기 → smoke · 큰 묶음 통과.
- [ ] **Step 5: 커밋** — `Core: 판 진행 규칙 · 헤드리스 — botbot 정답 같음`

### Task 14: 컴퓨터 '보통'

**Files:**
- Create: `Runtime/Ai/AiNormal.cs` — `game.js`의 `aiCrystalPlan`(719~) · `spellGain`(744~) · `negateHope` · `aiPrep`(786~) · 유닛 정렬(830)
- Test: `Parity/AiParityTests.cs`

**Interfaces:**
- Produces: `sealed class AiNormal : IMoveSource` — 난수는 `Match`의 `GRand`만 쓰고, 부르는 횟수까지 JS와 같아야 한다.

- [ ] **Step 1**: `Matches_Normal_MatchGolden`(`set` normal · botnormal 모두 같음).
- [ ] **Step 2 ~ 4**: 실패 확인 → 옮기기 → 통과.
- [ ] **Step 5: 커밋** — `Core AI: 보통 — 정답 같음`

### Task 15: 컴퓨터 '어려움' · AI 덱 · 덱 점수

**Files:**
- Create: `Runtime/Ai/AiHard.cs`(`aihard.js` 전부 — `hardTimed` · 시계 부분은 옮기지 않는다), `Runtime/Ai/AiDeck.cs`(`aideck.js`), `Runtime/Ai/Grades.cs`(`grades.js`의 `gradeOf` · `deckScore`)
- Test: `AiParityTests.cs`에 더함

**Interfaces:**
- Produces:
  - `sealed class AiHard : IMoveSource { AiHard(int sims = 10); }` — 시뮬 횟수는 생성자 값만 쓴다(JS headless · 검산의 `HARD.sims` 10과 같음). 실제 시간은 보지 않는다.
  - `static AiDeckResult AiDeck.AiDeckFor(GameData D, string oppGroup, string myGroup, OrderedMap<string,int> myCards, double? scale, double? seed)` · `AiDeck.AiDeckBuild(GameData D, string g, double target, Func<double> rnd)` — JS `aideck.js` 이름 · 매개변수 그대로(R37, 계획이 코드를 따른다).
  - `static DeckScoreResult Grades.DeckScore(GameData D, OrderedMap<string,int> cards)`(`{total, grade, lv, n}`), `static string Grades.GradeOf(GameData D, CardDef c)`
- 비교 지점: 판의 `ai` 사건 뒤 `state`.

- [ ] **Step 1**: `Matches_Hard_MatchGolden`, `AiDeck_MatchesGolden`(`aideck.jsonl` 모두 같음), `Grades_DeckScore_StarterDecks`(9깃발 기본 덱 점수가 JS 값과 같음 — 기록기가 `aideck.jsonl` 머리에 남긴 값).
- [ ] **Step 2 ~ 4**: 실패 확인 → 옮기기 → 통과.
- [ ] **Step 5: 커밋** — `Core AI: 어려움(고정 횟수) · AI 덱 · 덱 점수`

### Task 16: 서버가 주인인 대전 규칙

**Files:**
- Create: `Runtime/Online/ServerMatch.cs` — `server/matchwork.js`의 규칙 부분: HMAC 난수로 판 만들기, 수를 처음부터 다시 두기(`mLog`), 상대에게 숨김(`mView`), 공개 판으로 전투(`mCombat`), `mCoin*`
- Test: `Parity/ServerParityTests.cs`

**Interfaces:**
- Produces:
  - `sealed class ServerMatch { static ServerMatch Replay(GameData D, byte[] key, SideCfg p0, SideCfg p1, IReadOnlyList<ServerMove> log); object ViewFor(int who); MatchResult Result; }`
  - `ServerMove`는 `matchwork.js`가 받는 수 모양 그대로(`a` · `p` · 그 밖 열쇠).
  - 서버 계획(5단계)이 이것을 그대로 쓴다.

- [ ] **Step 1**:
  - `ServerMatches_MatchGolden`: `online.jsonl.gz`의 모든 판 — `views` 모두 같음, `result` 같음.
  - `TwoMatchesInParallel_EachMatchesGolden`: `GameData`를 두 번 따로 읽어 두 개를 만들고, 스레드 A는 smoke `online` 판 하나를 `ServerMatch.Replay`로, 스레드 B는 smoke `botbot` 판 하나를 `Headless.Play`로 각각 50번 되풀이한다. 두 스레드를 동시에 돌려도 매번 정답과 같다.
- [ ] **Step 2 ~ 4**: 실패 확인 → 옮기기 → 통과.
- [ ] **Step 5: 커밋** — `Core: 서버 대전 규칙(matchwork) — 정답 같음`

### Task 17: 같음 문턱 · 도구 · 소스 검사

**Files:**
- Create: `dotnet/Etherion.Tools/Etherion.Tools.csproj`, `Program.cs` — 명령 `parity [--golden <dir>]`, `sim <판 수> <깃발A> <깃발B> [normal|hard]`
- Create: `dotnet/Etherion.Core.Tests/Basics/SourceRulesTests.cs`
- Create: `dotnet/Etherion.Core.Tests/Basics/DataShapeTests.cs`
- Create: `tools/oracle/golden/crafted/match-specs.json` · `matches.jsonl.gz`(짠 판 — R35), `tools/oracle/crafted.js`가 함께 기록
- Modify: `docs/unity/QUIRKS.md`(정리), `tools/oracle/README.md`(문턱 넘는 법), `dotnet/Etherion.Core.Tests/Parity/FightParityTests.cs`(겹치는 시험 정리), `Parity/MatchParityTests.cs`(짠 판 시험)

**Interfaces:**
- Produces:
  - `dotnet run --project dotnet/Etherion.Tools -- parity`: 큰 묶음 전체를 돌려 전투 · 판 · aideck · online 각각 `total / passed / failed`를 찍고, 덮개(활성 카드 689 · 활성 카드가 쓰는 op 68 — R10)를 다시 센다. 실패가 하나라도 있으면 종료 코드 1.
  - `sim <판 수> <A> <B> [normal|hard]`: `tools/balance/rr.js` 기본 기능(두 덱 승률)을 옮긴 것. `A` · `B`는 깃발(기본 덱), `깃발:elite`(정예 덱), 또는 덱 JSON 경로(`[[id,n],…]`) — 깃발마다 있던 `tools/*/sim.js 150 [base|elite|덱 json]` 쓰임새를 이 하나로 덮는다.

- [ ] **Step 1**: `Core_HasNoForbiddenCalls` — `Runtime/**/*.cs`에서 `(int)` · `Math.Round(` · `.Sort(` · `Convert.ToInt32(` · `UnityEngine` · `static` 가변 필드(`static` 이면서 `readonly`/`const` 아님)를 찾고, 줄 끝 `// js-ok`가 없으면 실패한다.
  - 같은 파일에 `Core_NoWholeCardListIteration`(R17) — `Runtime/**/*.cs`가 `CARD_LIST` · `CARDS`를 깃발로 거르지 않고 통째로 도는 곳이 없다(C# `CARD_LIST` 차례는 JS와 다르다). 꼭 필요한 줄은 `// js-ok`와 이유.
  - `DataShapeTests.Data_RejectedOpShapesAbsent`(Task 12 지적): `Engine.SpellOps.cs`의 `OpXNum` · `StKey` · `CoinX`와 `Engine.Hurt.cs`가 `InvalidOperationException("…data shape not in card data")`로 막는 모양(문자열 `x`, 목록 `st` 등)이 그 op를 쓰는 어느 카드에도 없다 — 데이터가 바뀌면 전투 중이 아니라 시험에서 걸린다.
  - `Matches_Crafted_MatchGolden`(R35): 정답이 닿지 못하는 판 갈래를 짠 판으로 — 판 규칙 `freeItem` · `noSpell` · `noHeal` · `lifeTide` · `handSize` · `text` 각각, 그리고 `Surrender` · `SpellHidden`(가능하면 `EyeOpen`) · 칸 밖 `MoveField`. 판은 기준 JS(`b7deed93`) 헤드리스로 `crafted.js`가 기록하고(botbot과 같은 사람 쪽 봇, `cfg.rules`만 넣음), C#은 Task 13 시험 틀(ParityKit)로 사건마다 견준다. 짠 판 수를 정확히 단언한다.
  - 겹치는 시험 정리(Task 12 지적): 이제 `Ported`가 모든 열쇠를 덮어 `Fights_Core_MatchGolden` · `Fights_Core_Smoke`가 `Fights_All_*`과 같은 묶음을 돈다 — Core 쪽을 지운다.
  - 기본 시험은 smoke만(R36): 큰 묶음 판 시험이 47분을 넘는다. 정답 위치 규칙을 "환경 변수 `ETHERION_GOLDEN`이 있으면 그것, 없으면 `smoke/`"로 바꾸고(큰 묶음이 있어도 저절로 쓰지 않는다), 큰 묶음은 `ETHERION_GOLDEN=tools/oracle/golden` 또는 `parity` 도구로 돌린다. `tools/oracle/README.md`에 적는다.
- [ ] **Step 2**: 실패 확인(걸리는 줄이 있으면 `JsMath` · `JsSort`로 고치거나 이유를 달아 `// js-ok`).
- [ ] **Step 3**: Tools 구현.
- [ ] **Step 4: 문턱 확인** — `dotnet run --project dotnet/Etherion.Tools -- parity` → 모든 묶음 `failed 0`, 판 수 ≥ 10,000, 덮개 689 / 68(R10). 출력 마지막 줄 `PARITY OK`.
- [ ] **Step 5: 커밋** — `Core: 같음 문턱 통과 · parity / sim 도구`

### Task 18: 옛 규칙 시험 옮기기

**Files:**
- Create: `dotnet/Etherion.Core.Tests/Legacy/LegacyKit.cs` — `tools/goblin/test.js`의 `side` · `prep` · `fight` 대역
- Create: `dotnet/Etherion.Core.Tests/Legacy/<폴더>Tests.cs` — `tools/*/test.js` 파일마다 시험 클래스 하나(규칙 시험만 — `tools/match/test.js` · `tools/resume/test.js`처럼 화면 · 서버를 시험하는 것은 해당 계획으로 미룸)
- Create: `tools/oracle/count_asserts.js` — 파일마다 `ok(` 개수를 센다.

**Interfaces:**
- Consumes: Engine · MatchFlow · GameData.
- Produces: `LegacyKit.Side(int idx, string[] ids, int life = 40)`, `LegacyKit.Fight(GameData D, Player[] P, int ai, int turn = 1, int seed = 7) -> CombatCtx`

- [ ] **Step 1**: `node tools/oracle/count_asserts.js > tools/oracle/legacy_counts.json`. `Legacy_AssertCountsMatch`: C# 각 클래스의 검사 수(`LegacyKit.Ok` 호출 수를 세는 카운터)가 JS 수와 같다.
- [ ] **Step 2**: 실패 확인.
- [ ] **Step 3**: 파일마다 `ok(조건, 메시지)` → `LegacyKit.Ok(조건, 메시지)`로 한 줄씩 옮긴다(메시지 그대로, 한국어).
- [ ] **Step 4**: `dotnet test --filter "FullyQualifiedName~Legacy"` 모두 통과.
- [ ] **Step 5: 커밋** — `Core 시험: 옛 규칙 시험 옮김`

### Task 19: 한국어 글에 기대는 규칙을 명시적 필드로 (설계 6.2)

**Files:**
- Modify: `tools/oracle/export.js`(필드 추가), `Runtime/Data/CardFns.cs`, `Runtime/Engine/Engine.Abil.cs` 등 글을 읽는 자리, `Runtime/Data/Gift.cs` · `ItemDef.cs`
- Test: `Basics/SourceRulesTests.cs`에 더함

**Interfaces:**
- 대상은 세 곳이다.
  - `unitAbilSlots` · `abilSlotsOf`: `itemAbilities`가 만든 한국어 문자열을 정렬하고 `ON_EQUIP_KW`와 맞춘다(cards.js:264-284).
  - `evName` `/^증폭/`(engine:42).
  - `/^생명 \+/`(game.js:189).
- 이 셋이 고르던 값을 내보내기 때 미리 계산한 필드로 바꾼다. 예: 능력 칸 순서 열쇠 목록, `evKind: "amp" | "life" | null`. 이름과 모양은 짓는 사람이 정해 `Data/` · 로더 · 이 Task 줄에 적는다.

- [ ] **Step 1**: `Core_RulesDoNotReadKoreanText` — `Runtime/Engine/**` · `Runtime/Data/CardFns.cs` · `Runtime/Flow/**`에서 한글이 든 문자열 상수가 `StartsWith(` · `Contains(` · `Regex` · `CompareOrdinal(` · `==`의 인자로 쓰이면 실패. 떠오르는 글자 · 로그를 만드는 문자열은 걸리지 않는다.
- [ ] **Step 2**: 실패 확인(지금 세 곳이 걸림).
- [ ] **Step 3**: 필드를 내보내고 세 곳을 바꾼다.
- [ ] **Step 4**: `Core_RulesDoNotReadKoreanText` 통과 + `dotnet run --project dotnet/Etherion.Tools -- parity` → `PARITY OK`(결과가 하나도 바뀌지 않음).
- [ ] **Step 5: 커밋** — `Core: 규칙이 한국어 글 대신 명시적 필드를 읽음`
