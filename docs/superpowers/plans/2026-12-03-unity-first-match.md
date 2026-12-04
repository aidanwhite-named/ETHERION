# ETHERION Unity 대전 한 판 (설계 3단계) 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Unity 6 클라이언트에서 사람이 컴퓨터와 한 판을 처음부터 끝까지 둔다(기본 연출 · 소리 · 입력). 안드로이드 APK와 윈도우 EXE로 나온다.

**Architecture:** Unity 프로젝트 `unity/`가 Core 패키지(`Packages/com.etherion.core`)를 그대로 쓴다. 판의 결과는 Core만 정한다. 화면은 Core의 `Match` 상태와 전투 `Step`을 그리기만 한다. 판 진행은 Core에 새로 두는 `MatchDriver`(누구의 입력이 필요한가 · 수를 받는다 · 다음)가 맡고, 컴퓨터의 수는 작업 스레드에서 판의 복제본으로 정한다. 데이터 · 그림 · 소리 · 글꼴은 저장소의 원본(`Data/` · `img/` · `audio/` · `fonts/`)에서 `tools/unity/sync.py`가 git에 넣지 않는 `Assets/Etherion/Imported/`로 옮긴다. 빌드는 Unity CLI + `tools/unity/build.py`.

**Tech Stack:** Unity 6000.3.29f1(Unity 6 LTS), URP 2D, UGUI + TextMeshPro, Input System, Particle System, Unity Test Framework, Unity CLI 1.2, Python 3.12(sync · build 도구), .NET 10(Core 시험 · Tools).

**Spec:** `docs/superpowers/specs/2026-12-02-unity-migration-design.md` — 5.4(화면 기술) · 6.4(Unity 클라이언트) · 8장 3단계 · 9장(성능). 계획 1이 넘긴 일: `docs/unity/RULINGS.md` "다음 계획으로 넘긴 것 → Unity 대전 계획".

**범위:**
- 이 계획 = 설계 8장 3단계: 컴퓨터와 한 판(기본 연출 · 소리 · 입력) + 플랫폼 빌드.
- 이 PC(윈도우)에서는 안드로이드 · 윈도우만 빌드하고 확인한다. macOS · iOS는 빌드 메서드와 안내만 두고, 맥(Xcode)에서 사용자가 돌려 확인한다 — 그 확인 전까지 3단계는 열려 있다.
- 연출은 "기본"까지다: 지금 웹판의 연출 종류를 모두 옮기고 화려하게 만드는 일 · 연출 단계(끔/낮음/보통/화려함) · 원소 시연 장면은 4단계 계획이다.
- 메뉴 · 온라인 · 계정 · 번역은 6 · 7단계다. 이 계획의 판은 기기 안에서만 돈다(덱 = 깃발 기본 덱, 컴퓨터 = 보통 · 어려움). 그래서 계획 1이 넘긴 일 중 온라인 클라이언트용 `ServerView` / `ServerCombat` 읽기 API는 6단계 계획으로 넘긴다.
- 떠오르는 글은 웹처럼 `(target, text, cls)`를 읽는다. 형이 있는 사건 필드(설계 6.3 사건 모델의 나머지)는 4단계 연출 지휘자와 함께 붙인다 — 계획 1 범위 글의 "3단계에서"를 4단계로 미룬다(이 계획은 기본 연출까지라서).
- 웹판 전투 화면 목록: `docs/unity/WEB_BATTLE.md` — 화면 Task들이 "웹판과 같게"라고 할 때 따라가 읽는 파일:줄.

## 호스트 변경 — 맥에서 짓는다 (2026-12-03, 사용자 확인)

작업 기계가 윈도우 PC에서 **맥(Apple Silicon arm64 · Xcode 27.2 · .NET 10 · Python)**으로 바뀌었다. 아래가 이 계획의 윈도우 전제를 덮는다(본문의 "이 PC(윈도우)" 줄보다 이 절이 먼저다).

- **에디터 설치**: Unity CLI(`unity`)로 6000.3 LTS(계획의 6000.3.29f1, 없으면 그 줄의 최신 패치) + 모듈 `android`(SDK · NDK · OpenJDK 포함) · `ios` · `mac-il2cpp` · `windows-mono`. 로그인 · 라이선스는 사용자가 Hub에서 한다.
- **이 맥에서 빌드 · 확인하는 것**: 안드로이드(IL2CPP · ARM64) · **macOS**(IL2CPP · Apple Silicon + Intel) · **iOS**(Xcode 프로젝트 내보내기 → 시뮬레이터 빌드로 켜지는지까지. 기기 서명 · 스토어는 7단계) · 윈도우(Mono · x86_64, 교차 빌드 — 이 맥에서 실행은 못 한다).
- **자체 검사(Review Focus 2)**: 윈도우 EXE 대신 **macOS 앱**을 `-batchmode -nographics -etherion-selfcheck <파일>`로 돌려 자동 확인한다(IL2CPP 경로). iOS는 시뮬레이터에서 화면으로, 안드로이드는 화면(또는 에뮬레이터 `tools/android/emulator.sh`)으로.
- **`build.py`**: `android | mac | ios | windows | all [--zip]`. `all` = 넷 다, mac 자체 검사 PASS가 아니면 실패.
- **3단계 끝**: 네 플랫폼에서 한 판이 끝까지 돎 — 안드로이드 · macOS · iOS(시뮬레이터)는 이 맥에서, 윈도우 EXE는 윈도우 기계에서 사용자가 한 번 켜 본다.
- **겹치는 옛 도구**: `tools/unity_export/`(export_all.js · sync_assets.py, `unity/EtherionUnity/`를 가정)는 이 계획 이전에 따로 만든 것이다. 이 계획은 `tools/oracle/export.js` → Core `Data/` → `tools/unity/sync.py` 길을 쓴다. `tools/unity_export/`는 지우지 않고 쓰지도 않는다 — 정리는 사용자에게 묻는다.

## 대상 변경 — PC 먼저 (2026-12-04, 사용자 결정)

- 지금은 **PC(macOS · Windows)로만 구동하는 프로그램**으로 먼저 만든다. 안드로이드 · iOS는 나중에(빌드 길 `build.py android|ios`와 폰 설정은 지우지 않고 그대로 둔다).
- 그래서 이 계획의 확인은 macOS 빌드(자체 검사 자동) · Windows EXE 빌드로 한다. 폰 전용 일(Task 12의 뒤로 단추 · 세로 덮개 · 안전 영역, 폰 크기 화면)은 폰을 다시 시작할 때 한다.

## Global Constraints

- Unity 에디터는 **6000.3.29f1**. 프로젝트 폴더는 `unity/`(이미 있는 `unity/Packages/com.etherion.core`를 그대로 둔다).
- 화면 기술(설계 5.4 · 11): **URP 2D + UGUI + TextMeshPro + Particle System**. UI Toolkit · VFX Graph는 쓰지 않는다. 입력은 Input System 패키지.
- **기준 해상도 1600×720 가로**, Canvas Scaler = Scale With Screen Size, Match Width Or Height = 1(높이 맞춤). 세로 화면이면 "가로로 돌리세요" 덮개.
- **규칙은 Core만.** 클라이언트는 판의 결과를 계산하지 않는다. `MatchFlow` · `MatchDriver` · `Headless`를 부르고, `Match` 상태와 `Step`(fx · floats · logs · snap)을 그린다. 연출은 `UnityEngine.Random`을 마음대로 쓰되 그 값이 `Match`로 들어가지 않는다.
- **Core는 엔진 없이 그대로.** `noEngineReferences` 유지. Core에 API를 더해도 `dotnet test dotnet/Etherion.sln`과 `dotnet run --project dotnet/Etherion.Tools -c Release -- parity`가 그대로 통과해야 한다(정답 결과가 바뀌면 안 된다). `js/` · `server/` · `index.html`은 고치지 않는다(기준 지킴 시험).
- **문화권.** 클라이언트는 켜질 때 `CultureInfo.DefaultThreadCurrentCulture`와 `DefaultThreadCurrentUICulture`를 `InvariantCulture`로 둔다(RULINGS: 호스트는 invariant).
- **AI 스레드 규약.** 컴퓨터의 수는 `Match.Clone`이 아닌 **놀 수 있는 복제본**(Task 2 `MatchDriver.Snapshot`)으로 작업 스레드에서 정하고, 화면이 그리는 판에는 정해진 수만 메인 스레드에서 둔다. `AiHard`는 판을 바꿨다 되돌리므로(try/finally 없음) 화면이 보는 판에서 직접 돌리지 않는다.
- **데이터 · 재료는 원본에서 생성.** `unity/Assets/Etherion/Imported/**`는 `tools/unity/sync.py`가 만들고 git에 넣지 않는다(손으로 고치지 않는다).
- **빌드:**
  - 안드로이드: IL2CPP · ARM64만 · 최소 API 24(안드로이드 7.0) · 가로 고정 · 앱 ID `com.etherion.unitytest`(테스트용, 지금 앱과 나란히 깔림 — 출시 ID `com.etherion.game`과 정식 서명은 7단계) · Unity 디버그 서명.
  - 윈도우: Mono · x86_64(IL2CPP는 Visual Studio "C++를 사용한 데스크톱 개발"이 필요한데 이 PC에 없다 — IL2CPP 확인은 안드로이드가 맡는다).
  - 결과물은 `unity/Builds/`(git에 넣지 않음).
- **글꼴은 앱에 넣는다**(`fonts/`의 Hahmlet · 송명 · 구기 · Cinzel). Google Fonts를 받지 않는다.
- **글은 한국어만**(번역은 7단계).
- **커밋.** 한국어 메시지, 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. `unity/Library` · `Temp` · `Logs` · `UserSettings` · `Builds` · `Assets/Etherion/Imported`는 커밋하지 않는다. Unity가 만드는 `.meta`(Core 패키지 안의 것 포함)는 커밋한다.

## Review Focus

1. **폰이 판 도중 뒤로 가거나 앱이 잠깐 내려갔다 올 때:** 컴퓨터가 생각하는 작업 스레드가 끝난 뒤 판이 그대로 이어져야 하고, 같은 수가 두 번 들어가면 안 된다. → Task 3 `AiTurn_ResultAppliedOnce_AfterPauseResume`.
2. **Mono · IL2CPP에서 같은 결과:** 숫자 글(`JsMath.NumberToString`) · 정렬 · 해시가 .NET과 달라지면 서버 검산이 어긋난다. → Task 1 자체 검사(.NET이 정한 해시와 기기에서 돈 판의 해시가 같음), 윈도우 EXE는 빌드 도구가 자동으로, APK는 화면으로 확인.
3. **사람이 둘 수 없는 수:** 끌어 놓기가 Core가 거절하는 자리(`Act*`가 false)에 떨어지면 카드가 제자리로 돌아오고 판 상태는 그대로여야 한다. → Task 7 `Drop_RejectedAction_StateUnchanged`.
4. **코인 묻기 시간이 지남:** 다시 던질지 묻는 창에서 아무것도 안 누르면 "던지지 않음"으로 정해지고 전투가 이어져야 한다. → Task 10 `CoinAsk_Timeout_DefaultsToKeep`.
5. **세로 화면 · 아주 넓은 화면:** 1600×720 기준에서 21:9 · 4:3 · 세로가 와도 전장이 잘리지 않고 세로면 덮개가 뜬다. → Task 12 `Layout_AspectRatios_NoClip`.

---

## File Structure

```
unity/.gitignore                                   Library/ Temp/ Obj/ Logs/ UserSettings/ Builds/ Assets/Etherion/Imported* *.csproj *.sln .vs/
unity/Packages/manifest.json                       URP · ugui(TMP 포함) · inputsystem · test-framework · newtonsoft
unity/ProjectSettings/**                           Universal 2D 템플릿에서 + Task 1 설정
unity/Assets/Etherion/
  Scenes/Watch.unity · Match.unity                 Builder가 코드로 만든다
  Scripts/Etherion.Client.asmdef                   → Etherion.Core · Unity.TextMeshPro · UnityEngine.UI · Unity.InputSystem
    Boot/      AppBoot                             문화권 · 프레임 · 화면 방향
    Data/      DataBundle · Assets(그림 · 소리 찾기)
    Watch/     SelfCheck · WatchScreen             Task 1 컴퓨터끼리 보기 · 자체 검사
    Match/     MatchSession(판 하나 · 작업 스레드) · 화면 조각들(Task 4~10)
    Audio/     Sfx · Bgm
  Editor/Etherion.Client.Editor.asmdef
    Builder                                         BuildAndroid · BuildWindows · BuildMac · BuildIOS · EnsureScenes
  Resources/selfcheck.json                          .NET이 정한 자체 검사 해시(커밋)
  Imported/                                         sync.py가 만듦(커밋 안 함)
    Resources/etherion-data.json · Fonts/*.ttf
    Art/ · Audio/
  Tests/EditMode/Etherion.Client.Tests.asmdef       Unity Test Framework(EditMode)
unity/Packages/com.etherion.core/Runtime/Flow/MatchDriver.cs   Task 2 (Core)
dotnet/Etherion.Core.Tests/Flow/MatchDriverTests.cs           Task 2
dotnet/Etherion.Tools/SelfCheck.cs                            Task 1 (`selfcheck` 명령)
tools/unity/sync.py · build.py · README.md                    재료 옮기기 · 빌드
```

---

### Task 1: Unity 프로젝트 · 데이터 묶음 · 빌드 길 · 컴퓨터끼리 보기 (테스트 APK · EXE)

**Files:**
- Create: `unity/.gitignore`, `unity/Packages/manifest.json`, `unity/ProjectSettings/**`, `unity/Assets/Etherion/**`(위 배치의 Boot · Data · Watch · Editor · Tests · Resources), `tools/unity/sync.py`, `tools/unity/build.py`, `tools/unity/README.md`, `dotnet/Etherion.Tools/SelfCheck.cs`
- Modify: `dotnet/Etherion.Tools/Program.cs`(`selfcheck` 명령), `unity/Packages/com.etherion.core/**`(Unity가 만드는 `.meta`만)
- Test: `dotnet/Etherion.Core.Tests/Basics/SelfCheckFileTests.cs`, `unity/Assets/Etherion/Tests/EditMode/DataBundleTests.cs`, `SelfCheckTests.cs`

**Interfaces:**
- Consumes: `GameData.Load(Func<string,string> readFile)` · `Headless.Play(GameData, MatchCfg, IMoveSource, IMoveSource)` · `AiNormal` · `AiHard(int sims)` · `Canon.Write(ICanon)` · `GameData.STARTER_DECKS` · `GameData.Manifest.groups`(계획 1).
- Produces:
  - `static GameData DataBundle.Load()` — `Resources.Load<TextAsset>("etherion-data")`의 JSON 객체 `{ "<Data 기준 상대 경로>": "<파일 글>", … }`을 `GameData.Load`에 넘긴다. 없는 경로를 찾으면 그 경로 이름을 담은 예외.
  - `sealed class SelfCheckCase { int seed; string p0, p1; string ai; int sims; string hash; }` · `static SelfCheckResult SelfCheck.Run(GameData D, IReadOnlyList<SelfCheckCase> cases, Action<int> progress)` — 판마다 `Headless.Play`(둘 다 컴퓨터, `verify = true`, `speed = 0`, `headless = true`, 덱 = `STARTER_DECKS[p0/p1]`) → `Canon.Write(match)`의 UTF-8 SHA-256 소문자 16진. `SelfCheckResult { int pass, total; List<string> failures; }`.
  - `dotnet run --project dotnet/Etherion.Tools -c Release -- selfcheck` → `unity/Assets/Etherion/Resources/selfcheck.json`(경우 목록 + .NET 해시)을 쓴다.
  - `python tools/unity/sync.py` → `unity/Assets/Etherion/Imported/Resources/etherion-data.json`(Data 폴더 전부, 경로는 `/`) · `Imported/Resources/Fonts/`(`fonts/`의 ttf 전부). 바뀐 것이 없으면 파일을 다시 쓰지 않는다(Unity가 다시 가져오지 않게).
  - `python tools/unity/build.py android|windows|all [--zip]` → sync 뒤 Unity CLI로 `Etherion.EditorTools.Builder.BuildAndroid` / `BuildWindows`를 돌려 `unity/Builds/Android/ETHERION-unitytest-<git 짧은 해시>.apk` · `unity/Builds/Windows/ETHERION.exe`(+ `--zip`이면 폴더 zip). 윈도우 빌드 뒤 `ETHERION.exe -batchmode -nographics -etherion-selfcheck <결과 파일>`을 돌려 결과가 통과가 아니면 실패로 끝난다.
  - `Builder`: `EnsureScenes()`(없으면 `Watch.unity`를 코드로 만든다 — `WatchScreen` 하나 + `EventSystem`(`InputSystemUIInputModule`)), 빌드 전에 `Imported/Resources/etherion-data.json`이 없으면 실패, `BuildReport` 결과가 Succeeded가 아니면 `EditorApplication.Exit(1)`.

- [ ] **Step 1: 프로젝트 만들기**
  - `unity projects create`로 템플릿 `com.unity.template.universal-2d`(에디터 6000.3.29f1)의 새 프로젝트를 임시 폴더(스크래치)에 만든다. 그 프로젝트의 `Assets/`(템플릿 설정 에셋 — URP 2D 렌더러 · 설정) · `ProjectSettings/` · `Packages/manifest.json`을 `unity/`로 옮긴다. `unity/Packages/com.etherion.core`는 건드리지 않는다. 템플릿의 예제 장면 · 그림은 옮기지 않는다.
  - `manifest.json`에 `com.unity.inputsystem` · `com.unity.test-framework`가 없으면 더한다(에디터가 고르는 버전). 템플릿에 든 2D 기능 묶음은 그대로 둔다.
  - TMP Essential Resources를 가져온다(`Assets/TextMesh Pro/` — 커밋).
  - `unity/.gitignore`를 쓴다(위 배치 맨 윗줄).
  - 에디터로 한 번 열어(`unity run` 일괄 실행 또는 `unity open`) Core 패키지가 **오류 없이 컴파일되는지** 확인한다. 안 되면 오류를 보고하고 멈춘다(Core 소스를 Unity에 맞춰 고치는 것은 이 Task의 일이 아니다 — 고칠 곳 · 까닭을 보고).
- [ ] **Step 2: 실패하는 시험 쓰기**
  - dotnet `SelfCheckFileTests.Committed_SelfCheck_MatchesCore`: 커밋된 `selfcheck.json`의 경우마다 .NET에서 같은 판을 돌린 해시가 파일의 해시와 같다(데이터 · Core가 바뀌면 파일을 다시 만들라고 알린다).
  - Unity EditMode `DataBundleTests.Bundle_LoadsSameDataAsDataDir`: `DataBundle.Load()`와 `GameData.Load("<프로젝트>/Packages/com.etherion.core/Data")`의 `CARD_LIST.Count` · `Manifest.groups` · `Canon` 덱 표(`STARTER_DECKS`)가 같다.
  - Unity EditMode `SelfCheckTests.AllCasesPass_InEditor`: `selfcheck.json` 전체가 에디터(Mono)에서 통과.
- [ ] **Step 3: 실패 확인** — `dotnet test dotnet/Etherion.sln --filter "FullyQualifiedName~SelfCheckFile"` 실패(파일 없음), `unity test unity --mode EditMode` 실패.
- [ ] **Step 4: 만들기**
  - `selfcheck` 경우: 깃발 9개를 `Manifest.groups` 차례로 k번째 대 k+1번째(마지막은 첫째와) · 시드 1..9 · `ai = "normal"` 아홉 판 + `ai = "hard"` · `sims = 2` 한 판(시드 10, 첫째 대 둘째).
  - 숫자 글 동점 경우(계획 1 R49 "NumberToString 동점 시험"): `selfcheck.json`에 `numbers` 목록 — `dotnet/Etherion.Core.Tests/Basics/JsMathTests.cs`의 `NumberToString` 경우(가장 짧은 왕복이 둘 이상인 동점 · 지수 경계 · −0 · 아주 작은/큰 수)를 double 비트(16진)와 기대 글로. 자체 검사가 이것도 견주고, 통과 수에 넣는다.
  - 경우 이름 · 판 수는 `SelfCheckResult.total`이 세는 그대로 화면에 보인다(판 10 + 숫자 경우).
  - `AppBoot`: `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`에서 문화권(Global Constraints) · `Application.targetFrameRate = 60` · 가로 고정.
  - `WatchScreen`(코드로 Canvas를 만든다, Global Constraints의 Canvas Scaler): 맨 위 "ETHERION · Unity 테스트 <앱 버전>" · 자체 검사 줄(돌리는 중 n/전체 → "자체 검사 통과 n/n" 또는 실패한 경우 이름) · 그 아래 컴퓨터끼리 한 판(무작위 깃발 둘 · 무작위 시드 · 보통): 턴 · 두 쪽 생명 · 전장 유닛 이름과 공 · 방 · 체 · 걸음의 `logs` 글을 걸음 `dur` 박자로 흘려 보여 준다 · "다시" 단추(새 판). 자체 검사와 판은 `Task.Run` 작업 스레드에서 돌리고(판 하나를 그 스레드만 만진다), 결과는 메인 스레드에서 그린다.
  - 글꼴: `Imported/Resources/Fonts/`의 Hahmlet을 `TMP_FontAsset.CreateFontAsset`(동적)으로.
  - 명령줄 `-etherion-selfcheck <파일>`이면 화면 없이 자체 검사만 돌려 `PASS n/n` 또는 `FAIL …`을 파일에 쓰고 `Application.Quit(통과 ? 0 : 1)`.
  - Player Settings(Builder가 빌드 때 설정): 회사 · 제품 이름 `ETHERION`, 버전 `0.1.0`, Global Constraints의 안드로이드 · 윈도우 값, Managed Stripping Level = Minimal, `Assets/Etherion/link.xml`이 `Etherion.Core` · `Newtonsoft.Json`을 보존.
  - `tools/unity/README.md`(한국어): 준비(에디터 설치 명령 · 로그인 · 라이선스 · Python), sync · build 명령, 결과물 위치, APK 까는 법(지금 앱과 나란히 깔림).
- [ ] **Step 5: 통과 확인** — dotnet 시험 · `unity test unity --mode EditMode` 통과, `python tools/unity/build.py all --zip` 성공(윈도우 자체 검사 PASS n/n 포함), parity 그대로 `PARITY OK`.
- [ ] **Step 6: 커밋** — `Unity: 프로젝트 · 데이터 묶음 · 빌드 길 — 컴퓨터끼리 보기 테스트판`

### Task 2: Core `MatchDriver` · `CombatRun`(코인 묻기) · 놀 수 있는 스냅숏

**Files:**
- Create: `unity/Packages/com.etherion.core/Runtime/Flow/MatchDriver.cs`, `Runtime/Flow/CombatRun.cs`
- Modify: `Runtime/Flow/Headless.cs`(`MatchDriver` 위의 얇은 고리로), `Runtime/Flow/MatchFlow.Combat.cs` · `MatchFlow.Coins.cs`(`RunCombat` = 원천이 답하는 `CombatRun`), `Runtime/State/Match.cs`(필요하면 — 판 난수 상태까지 복제할 수 있게)
- Test: `dotnet/Etherion.Core.Tests/Flow/MatchDriverTests.cs`

**Interfaces:**
- Consumes: `MatchFlow.Start` · `Mulligan` · `Ready` · `RunCombat`의 안쪽(`AskCoins` · `ReplayCoins` · `ApplySnap`) · `ReplayMull` · `ReplayPrep`(REPLAY_ACTS) · `VlogEntry`(계획 1).
- Produces:
  - `enum NeedKind { Mulligan, Prep, Combat, Over }` · `struct DriverNeed { NeedKind kind; int who; }`(Combat · Over는 who = −1). 차례는 `Headless.Play`와 같다: 0번 멀리건 → 1번 멀리건 → (준비하는 쪽 → 준비 완료)… → 전투 → ….
  - `sealed class MatchDriver(GameData D, MatchCfg cfg, Func<double> rand = null)`: `Match M` · `DriverNeed Need` · `void Mulligan(int who, IReadOnlyList<int> uids)`(빈 목록 = 그대로, 비지 않았을 때만 `MatchFlow.Mulligan`) · `void PrepDone(int who)`(판이 끝났으면 넘어가고, 아니면 `MatchFlow.Ready`) · `CombatRun BeginCombat(bool ask0, bool ask1)`(누구에게 다시 던지기를 물을지) · `Match Snapshot()` · `IReadOnlyList<VlogEntry> Think(IMoveSource ai, DriverNeed need)`(스냅숏에서 그 쪽의 멀리건 또는 준비를 두고 둔 수를 기록으로 돌려줌 — `order` 포함) · `void Apply(DriverNeed need, IReadOnlyList<VlogEntry> acts)`(그 기록을 `M`에 기록 다시 두기 길로 둔다. 한 줄씩 불러도 된다).
  - `sealed class CombatRun`: `IReadOnlyList<Step> Steps`(지금 기록 — 답할 때마다 다시 계산됨) · `CoinAsk Pending`(없으면 null) · `int PendingPlayer` · `int PendingStepIndex`(`Steps`에서 `Pending`의 맞붙음 `n`을 가진 `fx.coin` 걸음 — 화면은 거기까지 재생하고 묻는다) · `void Answer(bool reflip)` · `CombatResult Finish()`(`RunCombat`과 똑같이 `M`에 적용).
  - 묻는 차례는 `AskCoins`와 같다(맞붙음 `n` 오름차순, 공격 a가 방어 d보다 먼저, 그 쪽의 처음 "예"에서 그 맞붙음은 끝, 묻지 않는 쪽 · `keptD` · 에테르 1 미만은 건너뜀).
- AI 스레드 규약(Global Constraints): `Snapshot()`은 판 난수 상태 · 카드 uid 카운터까지 복제하고 vlog를 켠 채로 만든다. 스냅숏에서 생각한 수를 `Apply`하면 원본은 원본에서 바로 생각한 것과 같은 상태(난수 상태 포함)가 되어야 한다.

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Driver_ThinkOnSnapshotThenApply_SameAsDirect`: 시드 1..30 · 둘 다 `AiNormal`, 시드 1..3 · 둘 다 `AiHard(sims: 2)` — `Think` → `Apply`로만 둔 판의 마지막 `Canon.Write(M)`이 같은 cfg의 `Headless.Play`와 같다.
  - `Snapshot_IsIndependent`: 스냅숏에서 `AiNormal.Prep`을 돌려도 원본의 `Canon.Write`와 다음 `M.GRand()` 값이 그대로다.
  - `CombatRun_SameAsRunCombat`: 다시 던지기가 생기는 시드들에서 정책(늘 예 · 늘 아니오 · `MatchFlow.AiWantsReflip`)마다 `CombatRun`에 같은 답을 준 결과(걸음 canon · 판 canon)가 그 정책의 `IMoveSource`로 `RunCombat`한 결과와 같다.
  - `CombatRun_PendingStepIsCoinStep`: 묻는 동안 `Steps[PendingStepIndex].fx.coin.n == Pending.n`.
- [ ] **Step 2: 실패 확인** — `dotnet test dotnet/Etherion.sln --filter "FullyQualifiedName~MatchDriver"`.
- [ ] **Step 3: 만들기** — `Headless.Play`를 `MatchDriver` 위의 고리로 다시 쓴다(지켜보는 쪽 알림 `HeadlessEv`는 그대로).
- [ ] **Step 4: 통과 확인** — 새 시험 + 빠른 고리(`--filter "Category!=Slow"`) + 전체 `dotnet test` + `parity` 모두 그대로 통과(정답이 하나라도 바뀌면 실패 — Core 어긋남으로 보고).
- [ ] **Step 5: 커밋** — `Core: MatchDriver · CombatRun — 이어 둘 수 있는 판 진행과 코인 묻기`

### Task 3: 클라이언트 `MatchSession` — 작업 스레드의 컴퓨터 · 한 번만 적용

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/MatchSession.cs`, `Scripts/Boot/MainThread.cs`
- Test: `unity/Assets/Etherion/Tests/EditMode/MatchSessionTests.cs`

**Interfaces:**
- Consumes: Task 2 `MatchDriver` · `CombatRun` · `DriverNeed`, `AiNormal` · `AiHard`, `MatchFlow.AiWantsReflip`.
- Produces:
  - `sealed class MatchSession(GameData D, MatchCfg cfg, int me, Func<int, IMoveSource> aiFor, Action<Action> post)` — `me` = 사람 쪽(−1이면 컴퓨터끼리), `post` = 메인 스레드에 일을 넘기는 것(Unity에서는 `MainThread.Post`, 시험에서는 바로 부르기 또는 가짜).
  - 읽기: `Match M` · `int Me` · `DriverNeed Need` · `bool AiThinking` · `CombatRun Combat`(전투 중일 때).
  - 알림(메인 스레드): `event Action Changed` · `event Action<CombatRun> CombatStarted` · `event Action Over`.
  - 사람: `bool Act(Func<Match, Player, bool> act)`(지금이 내 준비일 때만 부르고 결과를 돌려줌, 참이면 `Changed`) · `void Mulligan(IReadOnlyList<int> uids)` · `void Ready()` · `void Surrender()`.
  - 컴퓨터: 컴퓨터 차례가 되면 `Task.Run`에서 `driver.Think`(스냅숏) → `post`로 돌아와 수 목록을 `PendingAiActs`에 둔다. 화면이 `bool ApplyNextAiAct()`로 하나씩 둔다(없으면 거짓, 다 두면 세션이 `PrepDone`). 컴퓨터 쪽 코인 답은 `bool AiReflip(CoinAsk ask)`(= `MatchFlow.AiWantsReflip`).
  - 전투: `void CombatDone()`(화면이 재생을 마치면 → `Finish` → 다음).
  - `void Pause()` · `void Resume()`(앱이 내려갔다 올라옴). 생각마다 세대 번호를 두어, 같은 결과가 두 번 오거나 멈춘 동안 온 결과도 **한 번만** 적용한다.
  - `MainThread`: `MonoBehaviour`, `ConcurrentQueue<Action>`을 `Update`마다 비운다. `static void Post(Action)`.

- **만든 것과 계획이 다른 점 (2026-12-04):**
  - 컴퓨터 수의 판 상태: Core 규약(Task 2 — 생각을 마친 복제본을 판으로 삼음) 때문에 **첫 `ApplyNextAiAct`에서 `M`이 그 컴퓨터 차례가 끝난 판으로 바뀐다.** 수 하나씩 판을 바꿔 가며 두지 않는다 — 화면(Task 8)은 자기가 보던 판에서 `LastAiAct`를 따라 연출한다.
  - 컴퓨터 쪽 코인 물음은 세션이 곧바로 `MatchFlow.AiWantsReflip`으로 답한다(`AiReflip` 공개 멤버 대신). 생성자 `aiReflips`(기본 참 = 웹판 coinClash처럼 컴퓨터도 다시 던짐 · 거짓 = Headless처럼 묻지 않음 — 견줌 시험용). 사람 쪽은 `AnswerCoin(bool)`.
  - 그 밖에 `Start()`(이벤트를 단 뒤 첫 차례로) · `Paused` · `LastAiAct` · `AiReady` · `Failed` · `Error`를 더함.
  - Core `MatchDriver.Need`가 판이 끝났으면(멀리건 중 항복) 멀리건보다 먼저 `Over`를 돌려준다.
  - 시험 5개: 계획의 셋 + `Session_HumanSeat_PlaysToEnd` · `Surrender_WhileAiThinks_DropsResult`.
- [ ] **Step 1: 실패하는 시험 쓰기**
  - `AiTurn_ResultAppliedOnce_AfterPauseResume`(Review Focus 1): 가짜 `post`가 생각 결과를 두 번 넘기고, 그 사이에 `Pause` · `Resume` — 수가 한 번만 들어가고 판이 끝까지 가며, 마지막 canon이 같은 cfg의 `Headless.Play`와 같다.
  - `Session_AiVsAi_SameAsHeadless`: `me = −1`, 바로 부르는 `post`, 컴퓨터 수를 모두 바로 적용 · 전투를 바로 `CombatDone` — 시드 1..10의 마지막 canon이 `Headless.Play`와 같다.
  - `Act_WhenNotMyPrep_Refused`: 컴퓨터 차례에 `Act`가 거짓이고 판 canon이 그대로다.
- [ ] **Step 2: 실패 확인** — `unity test unity --mode EditMode --filter MatchSession`.
- [ ] **Step 3: 만들기**.
- [ ] **Step 4: 통과 확인** — EditMode 전체 통과.
- [ ] **Step 5: 커밋** — `Unity: MatchSession — 컴퓨터는 작업 스레드에서, 수는 한 번만`

### Task 4: 재료 — 그림 · 소리 · 글꼴 옮기기와 찾기 · 색

**Files:**
- Modify: `tools/unity/sync.py`, `tools/unity/README.md`
- Create: `unity/Assets/Etherion/Editor/ImportRules.cs`(`AssetPostprocessor`), `Scripts/Data/ArtLib.cs`, `Scripts/Data/AudioLib.cs`, `Scripts/Data/Theme.cs`
- Test: `unity/Assets/Etherion/Tests/EditMode/ArtLibTests.cs`, `AudioLibTests.cs`

**Interfaces:**
- Produces:
  - `sync.py`가 더 옮기는 것(경로는 원본 기준 그대로, `Imported/Resources/` 아래): `img/cards/*.{jpg,png}` → `Art/cards/` · `img/ui/**/*.{png,jpg}` → `Art/ui/` · `audio/sfx/*.ogg` + `audio/sfx/index.json` → `Audio/sfx/` · `audio/bgm/*.ogg` → `Audio/bgm/`. `.webp`(연출 그림 — 4단계) · `.mp3` · `.wav`는 옮기지 않는다.
  - `ImportRules`: `Imported/Resources/Art/**` = Sprite(Single) · 밉맵 끔 · 카드 그림 최대 1024 · 전투 배경 최대 2048 · 그 밖 UI 최대 2048. `Audio/sfx/**` = Vorbis 품질 0.6 · Decompress On Load. `Audio/bgm/**` = Vorbis 품질 0.7 · Streaming.
  - `static class ArtLib`: `Sprite CardArt(string id)`(`img/cards/<id>.jpg` → `.png` → 없으면 null) · `Sprite Emblem(string group)`(`img/ui/emblem/<group>.png` — 그림 없는 카드의 대신) · `Sprite Frame(string group)`(`img/ui/frames/frame_<group>_unit.jpg` — 실제 파일 이름은 `view.js` `FRAME_GROUPS` VJ:99-115를 따른다) · `Sprite Ui(string path)`(`img/ui/` 기준 상대 경로) · `Sprite CardBack(bool phone)`.
  - `static class AudioLib`: `AudioClip Sfx(string key)`(없으면 null) · `IReadOnlyList<string> SfxKeys` · `AudioClip Bgm(string name)`.
  - `static class Theme`: `docs/unity/WEB_BATTLE.md` 9절 색 변수 전부(이름 = CSS 변수에서 `--`를 뺀 PascalCase, 예 `GoldHi`) · `Color Grade(string grade)`(tables `GRADES`) · `Color Group(string group)`(tables `GROUPS.color`) · `Color Element(string el)`(`js/cards.js`:42-53을 옮긴 표) · 글꼴 `TMP_FontAsset Body`(함렛) · `CardName`(송명) · `Number`(Cinzel) · `Title`(Cinzel Decorative) — `Imported/Resources/Fonts/`의 ttf에서 런타임에 동적으로 만든다.
- 결정: 고운바탕 · 본명조는 `fonts/`에 없다. 이 계획에서는 그 자리에 함렛을 쓴다(글꼴을 더하는 일은 7단계).

- **만든 것과 계획이 다른 점 (2026-12-04):**
  - 효과음 `audio/sfx/*.ogg`는 1314개 모두 **Opus**라 Unity가 가져오지 못한다(FSBTool "Failed decoding audio clip"). 같은 열쇠의 `.mp3`(128kbps)를 옮긴다. 음악 `.ogg`는 Vorbis라 그대로.
  - `Resources.Load`는 이름 속 점 뒤를 확장자로 본다 — 옮길 때 이름 속 점은 `__`로(`A1-01.atk` → `A1-01__atk`), `AudioLib.Sfx`가 같은 규칙으로 찾는다. `index.json`은 `index.json.txt`(TextAsset).
  - 더한 것: `ArtLib.BattleBg` · `CardArtOrEmblem` · `Theme.Faction` · `Theme.NameAlt`(구기) · 시험 `BattleRelics_Load` · `ThemeTests`(색 · 글꼴). `Ui.Font()`는 `Theme.Body`를 쓴다.
- [ ] **Step 1: 실패하는 시험 쓰기**
  - `ArtLibTests.EveryActiveCard_HasArtOrEmblem`: `CARD_LIST`의 모든 카드에 `CardArt` 또는 그 깃발의 `Emblem`이 있다.
  - `ArtLibTests.EveryGroup_HasFrameAndEmblem`: `Manifest.groups` 9개.
  - `AudioLibTests.EverySfxKey_Loads`: `audio/sfx/index.json`의 열쇠 중 `.ogg`가 있는 것은 모두 불러진다. `AudioLibTests.BattleBgm_15Tracks`: `bgm_main` + 대전 14곡(`WEB_BATTLE.md` 8절 이름).
- [ ] **Step 2: 실패 확인** · **Step 3: 만들기** · **Step 4: 통과 확인**(EditMode 전체).
- [ ] **Step 5: 커밋** — `Unity: 그림 · 소리 · 글꼴 옮기기와 찾기 · 색 표`

### Task 5: 카드 모습 — 전장(slim) · 핸드 · 크게 보기

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/CardFace.cs`(순수 — Match/CardInst → 보일 값), `Scripts/Match/CardView.cs`(UGUI)
- Test: `unity/Assets/Etherion/Tests/EditMode/CardFaceTests.cs`

**Interfaces:**
- Consumes: Task 4 `ArtLib` · `Theme`, Core `CardDef` · `CardInst` · `CardFns`(키워드 · 꼬리표 글) · `MatchFlow.SpellHidden` · `CanPlay`.
- Produces:
  - `enum CardSize { Field, Hand, Zoom, Mulligan }`.
  - `sealed class CardFace`: `id · name · level · type · group · grade · el · artId · hidden` · 수치 `a · d · h`와 각 수치의 상태(`Up` · `Down` · `Hurt` · `Aura` · `Base` — `view.js` `statCellHTML` VJ:306의 뜻) · `coinLine`(글) · 칩 목록(장착 · 오라 · 내려 준 능력 · 핀 — `fieldCardHTML` GJ:2286-2353과 칩 함수들) · `text`(핸드 · 크게 보기의 능력 글) · `shield` · `ward` · `playable`. `static CardFace Of(Match m, CardInst it, int viewer, CardSize size)` · `static CardFace Of(GameData D, CardDef c)`.
  - `CardView`: `static CardView Create(Transform parent, CardSize size)` · `void Bind(CardFace f)`. 웹 `cardHTML` VJ:337-392의 차례로 그린다: 깃발 틀 · 그림(없으면 깃발 문장) · 이름(송명) · 레벨 네모 · 수치(Cinzel, 문양 ⚔⛨♥) · 코인 줄 · 등급 색 테두리(카드 폭의 2.5%) · 낼 수 있으면 `#5fd17f` 고리 · 칩 · 숨은 상대 마법은 카드 뒷면. 글 크기는 카드 폭 × 0.1에 비례(설계 6.4).

- **만든 것과 계획이 다른 점 (2026-12-04):**
  - 능력 칩 글은 Core `CardFns.ItemAbilities`(웹 itemAbilities와 같은 글)에서, 마법 짧은 문구는 `keywords.json` `SPELL_BRIEF`에서. 크게 보기 뜻 글은 `ITEM_KW` · `SPELL_KW` · `UNIQUE_ABIL` · `evText`의 `{n}`을 채운 것.
  - 낼 수 있음(`playable`)은 웹 handHTML처럼 `MatchFlow.CanPlay == null`만 본다(에테르도 그 안).
  - 공 · 방 · 체 문양(STAT_SVG) · 표시 아이콘 · 속이 빈 유지비 칸 · 등급 빛 · 스페셜 광휘는 아직 그림이 없어 색 글자 · 흐린 칸으로 대신한다(전투 연출 단계에서 문양 그림을 더함). 크게 보기의 넘치는 문단 옮기기(v6.42)는 크게 보기 화면(Task 8)에서.
  - 확인용 `Editor/Gallery.cs`(메뉴 "Etherion/카드 견본 그림" · 배치 `-executeMethod Etherion.EditorTools.Gallery.Capture -etherionOut <png>`, -nographics 없이). 시험 `Face_HandCard_PlayableFollowsCore` 더함.
- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Face_EveryActiveCard_MatchesDef`: 모든 카드의 `CardFace.Of(D, c)` 이름 · 레벨 · 수치가 `CardDef`와 같고 예외가 없다.
  - `Face_FieldUnit_StatStates`: 헤드리스 판을 몇 턴 돌린 뒤 전장 유닛마다 수치 상태가 그 유닛의 지금 값과 원래 값의 차이와 맞다(올랐으면 Up, 다쳤으면 Hurt …).
  - `Face_HiddenEnemySpell_HasNoName`: `SpellHidden`이 참인 카드는 `hidden`이고 이름 · 글이 비었다.
- [ ] **Step 2: 실패 확인** · **Step 3: 만들기** · **Step 4: 통과 확인**.
- [ ] **Step 5: 커밋** — `Unity: 카드 모습 — 전장 · 핸드 · 크게 보기`

### Task 6: 전장 그리기 — 상태에서 화면으로

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/BoardLayout.cs`(순수 — 화면 크기 → 구역 사각형), `BoardView.cs`, 구역 조각 `FieldRow.cs` · `HandRow.cs` · `EtherAltar.cs` · `PyreView.cs` · `LifeGem.cs` · `Nameplate.cs` · `MidBar.cs` · `ZoomPanel.cs`
- Modify: `unity/Assets/Etherion/Editor/Builder.cs`(`EnsureScenes`가 `Match.unity`도 만든다)
- Test: `unity/Assets/Etherion/Tests/EditMode/BoardViewTests.cs`

**Interfaces:**
- Consumes: Task 5 `CardView` · `CardFace`, Task 4, Core `MatchFlow.Ether` · `EtherTotal` · `UpkeepDue` · `CrysLeft`.
- Produces:
  - `static BoardRects BoardLayout.Compute(Vector2 canvas)` — `docs/unity/WEB_BATTLE.md` 1절의 넓은 배치: 위 상대 줄(전장 5칸) · 가운데 띠(단계 글 · 턴 시계 · 준비 완료 · 도구 줄) · 아래 내 줄 · 맨 아래 핸드 · 왼쪽 기둥(상대 소각장 · 상대 깃발/에테르 · 고른 카드 패널 · 내 깃발/에테르 · 내 소각장) · 덱 · 생명. 크게 보기는 상대 줄 옆(최대 폭 520).
  - `BoardView.Render(Match m, int viewer)` — 상태만 보고 모든 구역을 그린다(몇 번을 불러도 같은 결과). 카드 `CardView`는 uid로 다시 쓴다. 상대 핸드는 뒷면.
  - 배경 `img/ui/battle/battle_bg.jpg`(폰은 `battle_bg_v2.jpg`), 성물 그림은 `WEB_BATTLE.md` 9절 "전장 성물".

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Render_ShowsEveryCardOnce`: 헤드리스 판을 턴 k(1 · 5 · 10)까지 돌린 상태를 그리면 전장 `CardView` 수 = 전장 유닛 수, 내 핸드 = `p.hand` 수, 상대 핸드 = 뒷면 수, 생명 · 에테르 글 = Core 값.
  - `Render_Twice_SameTree`: 같은 상태를 두 번 그리면 카드 객체가 새로 생기지 않는다.
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 전장 그리기`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 구역 조각 8개 파일 대신 `BoardParts.cs` 하나(Gfx 도구 · Nameplate · EtherAltar · PyreView · DeckView · LifeGem · MidBar). 전장 줄 · 핸드 줄은 `BoardView` 안 함수(PlaceField · PlaceHand · PlaceOppHand). ZoomPanel은 자리(`BoardRects.zoom`)만 — 그림은 누르기가 붙는 Task 7에서.
> - 배치 수치는 웹판을 헤드리스 Chrome으로 1600×720 · 1280×720에서 잰 값(`BoardLayout` 주석). 여백 = 폭 × 0.026, 왼쪽 기둥은 왼쪽, 덱 · 생명은 오른쪽, 전장 · 핸드는 가운데.
> - `Match.unity` + `MatchScreen`: 지금은 컴퓨터끼리 두는 판을 그린다(전투는 연출 없이 1.2초 뒤 끝냄). 빌드 장면 목록에 Watch 다음으로 들어간다.
> - 시험 3개(`Render_ShowsEveryCardOnce` · `Render_Twice_SameTree` · `Layout_FitsCanvas`), EditMode 21/21.
> - 견본: `Gallery.CaptureBoard` → `docs/unity/shots/task6-board-1600.png` · `-1280.png`. 웹판과 다른 점(뒤 Task에서): 도구 줄 단추 · 결정 칸 둘레 · 생명 눈금 · 소각장 장수 인장 모양.

### Task 7: 준비 단계 입력 — 끌어 놓기 · 누르기 · 키

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/PrepCommand.cs`, `InputRules.cs`(순수), `PrepInput.cs`(UGUI 이벤트), `FocusPanel.cs`
- Test: `unity/Assets/Etherion/Tests/EditMode/InputRulesTests.cs`, `PrepInputTests.cs`

**Interfaces:**
- Consumes: Task 3 `MatchSession.Act`, Task 6 `BoardView`, Core `MatchFlow.Act*` · `Reorder` · `CanPlay` · `EquipHosts` · `ShuffleBlock`.
- Produces:
  - `PrepCommand`(종류: `Place(uid, slot?)` · `Equip(uid, slot)` · `Crystal(uid)` · `BurnHand(uid)` · `BurnField(slot)` · `Move(from, to)` · `Shuffle` · `Reorder(uids)` · `Ready` · `Select(uid)` · `Deselect` · `Toast(text)`).
  - `InputRules.Drop(Match m, Player me, DragSource src, DropTarget dst)` · `Click(…)` · `DoubleClick(…)` · `Key(…)` → `PrepCommand`. 규칙은 `docs/unity/WEB_BATTLE.md` 3절 표와 누르기 · 키 목록 그대로(찬 칸에 아이템 아닌 카드 → `Toast("빈 칸에 올려 주세요.")`, 눌러서 옮기기 없음, 1–9 · Q W E R T · C · X · S · Enter · Esc).
  - 값: 끌기 문턱 6(1600×720 단위) · 두 번 누르기 마우스 420ms / 터치 300ms · 준비 완료 지킴 650ms(크게 보기) / 450ms · 준비 완료 확인 창 두 가지(GJ:4978-4992). 놓을 수 있는 곳을 `CanPlay` · `EquipHosts`로 빛낸다.
  - 실행: 명령 → `session.Act(...)`. 거짓이면 끌던 카드가 제자리로 돌아오고(300ms) 판은 그대로.

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `InputRulesTests`: `WEB_BATTLE.md` 3절 표의 줄마다 한 경우, 누르기 목록 · 키 목록의 경우마다 한 경우.
  - `PrepInputTests.Drop_RejectedAction_StateUnchanged`(Review Focus 3): 에테르가 모자란 카드를 칸에 놓으면 `Act`가 거짓, 판 canon 그대로, 카드 `CardView`가 핸드 자리로 돌아온다.
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 준비 단계 입력`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - `FocusPanel.cs`에 크게 보기 · 고른 카드 단추와 함께 알림(`ToastView`) · 묻는 창(`AskModal`)도 둔다. Task 6에서 미룬 ZoomPanel이 이것이다.
> - `PrepInput`은 UGUI 이벤트(EventSystem) 대신 Input System을 직접 읽고, 보드 · 단추 · 창을 Canvas 좌표로 찾는다(`BoardView.CardAt` · `ZoneAt`). 시험이 `PointerDown/Move/Up` · `Key` · `Tick`을 바로 부른다.
> - 숫자 키 1–9는 `p.hand[k−1]`(Unity 핸드는 p.hand 차례로 놓는다 — 웹 v3.19.4 자리 고정은 아직 없음).
> - 손가락 한 번 탭은 300ms를 기다리지 않고 바로 고른다(PC 먼저). 올려 두기 고르기(190ms) · 장착 아이템 앞뒤 바꾸기 · 시간 끝(46초)은 Task 8 이후.
> - 놓을 수 없는 곳: 판이 거절하면 까닭(`CanPlay` · `ShuffleBlock` …)을 알림으로 보이고 카드가 300ms에 제자리로.
> - 전장은 늘 왼쪽부터 찬다(Core `ActPlace`가 PackField) — 빈 칸 2에 끌어 놓아도 맨 왼쪽 빈 칸에 들어간다(웹과 같음).
> - `MatchScreen`이 사람(0번) 대 컴퓨터가 되었다. 멀리건은 그대로 가져가고, 코인 다시 던지기 물음엔 "아니요"(화면은 Task 8~9).
> - 시험: `InputRulesTests` 15 · `PrepInputTests` 3, EditMode 40/40. 견본 `docs/unity/shots/task7-prep-{select,drag,ask}.png`(`Gallery.CapturePrep`).

### Task 8: 판 흐름 — 시작 화면 · 멀리건 · 띠 · 드로우 · 턴 시계 · 컴퓨터 차례 · 결과

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/MatchScreen.cs`(맨 위 지휘), `StartScreen.cs`, `MulliganPanel.cs`, `PhaseBanner.cs`, `BannerText.cs`(순수), `Clocks.cs`(순수 — 멀리건 · 턴 시계), `ResultPanel.cs`, `ConfirmDialog.cs`
- Test: `unity/Assets/Etherion/Tests/EditMode/FlowTests.cs`

**Interfaces:**
- Consumes: Task 3 · 6 · 7.
- Produces:
  - 시작 화면: 내 깃발 고르기(9 — 이름 · 색 · 문장) · 상대(무작위 또는 고르기) · 컴퓨터 보통/어려움 · "대전 시작" · "컴퓨터끼리 보기"(Task 1 화면) · 자체 검사 줄. cfg = `mode "ai"`, 0번 = 사람(`STARTER_DECKS[깃발]`), 1번 = 컴퓨터(`ai` = 수준), `verify = true`, 시드 = 무작위 32비트.
  - 멀리건(`WEB_BATTLE.md` 4절): 제목 "시작 핸드", 누르면 "되돌림", "그대로 시작" · "N장 바꾸기", 20초 시계(10초 이하 low · 5초 이하 urgent, 끝나면 그대로 시작).
  - 띠: 선공/후공 1500ms, 단계마다 `bannerFor`(GJ:1508)의 글 — `BannerText.For(Match m, int viewer)`.
  - 드로우 연출 `DRAW_T` {fly 640, gap 150, shuffleWait 620, handAfter 280, clockAfter 1000}.
  - 턴 시계 46초(내 준비에서만, 창이 열려 있거나 드로우 중이면 멈춤, 10초 이하 low, 끝나면 확인 없이 준비 완료).
  - 컴퓨터 차례: "상대 차례" 띠 · 생각 중 표시 · `ApplyNextAiAct`를 GJ:786-834 `aiPrep`의 쉼 박자로 하나씩.
  - 전투 뒤 700ms → 다음 턴. 끝나면 500ms 뒤 결과 창(승리/패배 · 까닭 · "다시" · "처음으로").
  - 항복(확인 창 → `session.Surrender`), 속도 단추 `SPEEDS` [0.5, 1, 1.5, 2, 3](기본 1, 모든 박자 ÷ 속도).

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Clocks_MulliganTimeout_KeepsOnce` · `Clocks_TurnTimeout_ReadyOnce` · `Clocks_PauseWhileDialog`(가짜 시계).
  - `BannerText_Cases`: 내 공격 준비 · 내 방어 준비 · 컴퓨터 준비("상대 차례") · 전투("전투 A → D").
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 판 흐름 — 시작 · 멀리건 · 띠 · 시계 · 결과`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 파일: `BannerText.cs` · `Clocks.cs`(Countdown · Pace 박자) · `StartScreen.cs` · `FlowPanels.cs`(PhaseBanner · MulliganPanel · ResultPanel · 좌표 단추 FlatButton · PointerFrame) · `MatchScreen.cs`. `ConfirmDialog`는 따로 두지 않고 Task 7의 `AskModal`을 쓴다(나가기 확인 등).
> - 항복은 웹 v2026-11-28처럼 "나가기" 단추: 묻고 나면 `Surrender` 뒤 결과 창 없이 시작 화면으로.
> - 컴퓨터 차례 박자: `ApplyNextAiAct`를 처음 500 · 결정화/소각 320 · 내기/장착 420 · 끝 350 ms(÷ 속도)로 부른다. 다만 첫 호출에 판이 그 차례가 끝난 상태가 되므로(Task 3 설계) 수가 하나씩 보이지는 않는다 — 하나씩 보이기는 뒤 Task에서.
> - 전투는 아직 연출 없이 "전투" 띠 뒤 1.2초 멈췄다 끝내고 700ms 쉰다. 코인 다시 던지기 물음엔 늘 "아니요"(Task 9).
> - 드로우: 새로 손에 든 카드(처음 나누기 · 멀리건 · 드로우 · 셔플)를 덱 자리에서 날린다(fly 640 · gap 150). 셔플 흔들기(shuffleWait)는 아직. 턴 시계는 다 날고 1초 뒤부터, 핸드는 280ms 뒤부터.
> - 빌드 장면 차례가 Match(시작 화면) → Watch. 시작 화면 "컴퓨터끼리 보기" = Watch 장면, Watch에 "처음으로" 단추.
> - 시험 `FlowTests` 6(시계 셋 · 속도 · 띠 글 · 멀리건 창), EditMode 46/46. 견본 `docs/unity/shots/task8-{start,mulligan,banner,result}.png`(`Gallery.CaptureFlow`).

### Task 9: 전투 재생 — 기본 연출

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/CombatPlayer.cs`, `StepSchedule.cs`(순수 — 박자), `FloatText.cs`(`normFloats` 옮김 + 떠오르는 글 모양), `Fx/Motions.cs`, `Fx/Tween.cs`(작은 트윈 도우미 — 에셋 스토어 팩은 4단계)
- Test: `unity/Assets/Etherion/Tests/EditMode/StepScheduleTests.cs`, `FloatTextTests.cs`, `CombatPlayerTests.cs`

**Interfaces:**
- Consumes: Task 2 `CombatRun`, Task 3 `CombatStarted` · `CombatDone`, Task 6 `BoardView`, Core `Step` · `Fx` · `MatchFlow.ApplySnap`.
- Produces:
  - `StepSchedule.Of(Step s, double speed)` → 걸음 길이(dur × 1.75 ÷ 속도) · 대상별 맞는 때(반격 0.45 · 연쇄 0.5 · 관통 0.4) · 마법 단계 공개 간격 280ms · 떠오르는 글의 줄 간격 · 걸음을 넘기는 공개의 덧붙는 시간(`WEB_BATTLE.md` 6절 1~17).
  - `CombatPlayer.Play(CombatRun run)`: 재생용 판 복사본에 걸음마다 `ApplySnap` → `BoardView.Render`, 바뀐 수치는 맞는 순간까지 앞 값으로 붙잡았다가 바꾼다(`holdStats` · `revealStat`). `run.Pending`이 있으면 `PendingStepIndex` 걸음에서 멈추고 Task 10 코인 창을 부른다. 답한 뒤 새 `Steps`의 같은 걸음부터 이어 간다. 끝나면 `session.CombatDone()`.
  - 기본 연출(`combatFx` 표의 줄마다 하나): 공격 돌진과 맞음(흔들림 · 번쩍 · 파티클 터짐 · 생명이면 더 크게) · 반격 · 사격/투척 탄 · 연쇄/관통 줄 · 마법 공개(돌며 1.5배 · 이름 글) · 소환 내려앉음 · 불발(회색 → 부서짐) · 부서짐(조각 · `SH_STAGGER` 70) · 사라짐(소각장 · 덱 · 결정으로 날아감) · 오라 빛 · 막기 빛 · 보호막 코인 900ms.
  - 떠오르는 글(설계 6.4 연출 기준): 체력 감소 = 붉은 큰 숫자(크기 = 피해량), 회복 = 초록, 공 · 방 상승 = 금색 후광, 한국어 글 = 명판(함렛 800 + Cinzel 숫자), `cpop` 코인 증감 `#a6f04a` / `#ff4b3e`.
- 결정: 떠오르는 글은 웹과 같이 `(target, text, cls)`를 읽는다(`FloatText` 한 곳에 모음). 형이 있는 사건 필드로 바꾸는 일은 4단계 연출 지휘자와 함께.

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `StepScheduleTests`: 반격 · 연쇄 · 관통 · 마법 단계 공개 · 속도 0.5/3의 경우.
  - `FloatTextTests.NormFloats_MatchesWeb`: "♥−N" → dmg, "♥+N" → heal, 여러 수치 → 줄 나눔(GJ:633의 경우들).
  - `CombatPlayerTests.Playback_EndsOnFinalState`: 시험용 순간 재생으로 전투 하나를 끝까지 돌리면 화면이 `Finish` 뒤의 `M`을 그린 것과 같다.
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 전투 재생 — 기본 연출`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 시험은 한 파일 `CombatPlayTests` 6(박자 길이 · 반격/연쇄/관통 · 마법 단계 공개 · normFloats · 컴퓨터끼리 한 판 전부 재생 · 생명 붙잡기). 재생 시험은 판 끝까지 모든 전투를 돌려 걸음 수 · 끝난 판 그림 · Headless 결과와 같은지를 본다. EditMode 52/52.
> - 연출은 단순한 모양만: 돌진(42% 나갔다 옴) · 맞음 흔들림 + 붉은 번쩍 · 마법 공개 1.5배 · 소환 내려앉음 · 부서짐/불발(유령 사각이 커지며 사라짐) · 떠오르는 글(피해 붉은 큰 숫자 · 회복 초록 · 상승 금 · 한국어 명판 · 코인 증감). 파티클 · 탄 · 연쇄/관통 줄 · 사라짐 날기 · 오라/막기 빛 · 보호막 코인은 4단계 연출 지휘자에서.
> - 코인 다시 던지기 물음은 재생이 그 걸음 앞에서 멈추고 `CoinAsked`를 부르지만, 창(Task 10)이 없어 지금은 "아니요"로 답하고 바로 잇는다. 코인 걸음은 결과를 읽게 1.2초(÷ 속도) 더 쉰다.
> - 고친 버그: `string.StartsWith`가 문화권 비교라 ⚔ · ⛨ 같은 기호를 같은 글자로 보았다 — `FloatText` · `Motions`에서 `StringComparison.Ordinal`로.
> - 컴퓨터 수 하나씩 보이기는 여전히 뒤 Task. 견본 `docs/unity/shots/task9-combat-{0,1}.png`(`Gallery.CaptureCombat`).

### Task 10: 코인 맞붙음 · 마법 코인

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Match/CoinFlow.cs`(순수 — 돌기 · 봉인 · 고르기 · 드러냄 · 닫힘 상태 기계), `CoinClashPanel.cs`, `SpellCoinPanel.cs`
- Test: `unity/Assets/Etherion/Tests/EditMode/CoinFlowTests.cs`

**Interfaces:**
- Consumes: Task 2 `CombatRun.Pending`(`CoinAsk.groups` — 묻는 쪽의 코인 묶음) · `Answer`, 걸음의 `Fx.coin`(`FxCoin` — 두 쪽 코인 표시) · `Fx.spellCoin`, Task 3 `AiReflip`, Core `MatchFlow.CoinBad` · `CoinNeg` · `CoinSwap` · `CanReflip` · `AiWantsReflip`.
- Produces: `docs/unity/WEB_BATTLE.md` 7절 그대로 — 값 `COIN_LIMIT_MS` 6500 · `REFLIP_LIMIT_MS` 8000 · 처음 400ms 입력 무시 · 컴퓨터 봉인 min((900 + 무작위×1400), 6200)ms · 자동 봉인 1000ms(돌던 중 켜면 500) · 자동 봉인이면 고르기를 3000ms 뒤 넘김 · 컴퓨터 다시 던지기 650ms 뒤 · 닫힘 박자. 내 패널 왼쪽 · VS · 확률 줄(`RULES.coinP`) · 봉인된 방어 코인 · 사람이 고르는 동안 컴퓨터 쪽 가림 · 가장 나은 나쁜 코인 미리 고름 · 단추 "다시 굴리기 (에테르 1 · R)" · "굴리지 않고 넘어가기 (Space · Enter)" · 체크 "자동으로 봉인 [A]" · "다시 던지기 건너뛰기" · × 닫기. 마법 코인 창(입력 없음, 650ms 돈 뒤 170ms 간격으로 내려앉음, 1100ms 뒤 닫힘).
  - `CoinFlow`는 시계를 바깥에서 받는다(`Tick(double ms)`) — 시험이 가짜 시계로 돌린다. 결과 `bool? Decision`(다시 던질지).

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `CoinAsk_Timeout_DefaultsToKeep`(Review Focus 4): 사람 쪽이 아무것도 안 누르고 8000ms가 지나면 결정 = 아니오, 창이 닫히고 전투가 이어진다.
  - `CoinFlow_SealsAt6500` · `CoinFlow_IgnoresInputFirst400ms` · `CoinFlow_CpuSide_UsesAiWantsReflip` · `CoinFlow_KeptDefense_NoQuestion`.
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 코인 맞붙음 · 마법 코인`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 파일: `CoinFlow.cs`(맞붙음 상태 기계 + `SpellCoinFlow` 박자) · `CoinBridge.cs`(창 ↔ 판) · `CoinClashPanel.cs`(맞붙음 창 + `SpellCoinPanel`). 시험 `CoinFlowTests` 9.
> - 판은 동전마다 따로 묻는다(`CombatRun.Pending`). 창은 웹처럼 한 번에 고르고, `CoinBridge`가 고른 동전 물음에만 "예" · 나머지 "아니요"로 답한다. 넘김 · 시간 끝 · × · "다시 던지기 건너뛰기"는 모두 "아니요".
> - 컴퓨터 쪽 다시 던지기는 `MatchSession`이 이미 답했다(AiWantsReflip). 창은 그것을 Core에 더한 읽기 전용 `CombatRun.Flips`에서 읽어 보이기만 한다(다시 던지기 전 면을 손해 면으로 되돌려 보여 주고, 650ms 뒤 다시 던지는 모습). 가린 상대 쪽은 내가 정한 뒤 드러낼 때 읽는다. 다시 던진 결과는 판의 값과 같다(시험이 판마다 대조).
> - `CombatPlayer`는 `PendingStepIndex` 앞에서 멈추던 것을 버리고, 웹 runCombat처럼 코인 걸음을 그린 뒤 `Clash` · `SpellCoin`을 부르고 창이 닫히면 (다시 돈) 기록의 같은 맞붙음 다음부터 잇는다.
> - 코인 그림은 금빛 원(앞) · 청동 원(뒤) + 값 글자, 돌기는 가로 폭으로 흉내(4단계에서 COIN_CREST 그림). 소리(`coin_flip` 등)는 알림만 남기고 Task 11에서 잇는다. 에테르 −1은 지금은 알림 글. 설정 `coinAuto` · `coinNoFlip`은 PlayerPrefs `etherion.pref.*`.
> - EditMode 61/61. 견본 `docs/unity/shots/task10-coin-{spin,pick,result,spell}.png`(`Gallery.CaptureCoin`).

### Task 11: 소리 — 효과음 · 배경음 · 믹서

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Audio/SfxPicker.cs`(순수 — `FLOAT_SFX` 표 · `atkKindOf` · `bannerSfx` · `SND_ALIAS`), `Sfx.cs`, `BgmPicker.cs`(순수), `Bgm.cs`, `Editor/MixerSetup.cs`(믹서를 코드로 만든다) → `Assets/Etherion/Audio/Master.mixer`
- Test: `unity/Assets/Etherion/Tests/EditMode/SfxPickerTests.cs`, `BgmPickerTests.cs`

**Interfaces:**
- Produces(값은 `docs/unity/WEB_BATTLE.md` 8절):
  - `Sfx.Play(string key, float pitch = 1)` — 같은 열쇠 45ms 안 겹침 막기, 크기 off 0 / low 0.45 / mid 1 × 전체 0.4, 연쇄 마법 음 높이 1 + 0.03n(n ≤ 4), 카드별 `<id>.atk/.def/.cast/.equip`가 있으면 그것, 없으면 기본 열쇠.
  - `SfxPicker.ForFloat(string text, string cls)` · `ForAttack(…)` · `ForBanner(…)` → 열쇠 또는 null(GJ:28-54 · 1502 · 1557-1579를 옮김).
  - `Bgm`: 시작 화면 `bgm_main`, 대전은 14곡 중 `BgmPicker.Pick(recent)`(최근 min(3, n−1)곡 피함), 남은 시간 4초 아래에서 4000ms 교차 페이드, 크기 low 0.22 / mid 0.5, 최대 0.8, 큰 타격 때 0.55로 낮춤.
  - 믹서: 그룹 Music · Sfx. 마스터링은 Unity 믹서 효과로 비슷하게(ParamEQ 4개 · Compressor · 리버브 보내기 · 리미터 대신 높은 비율 Compressor). tanh 포화는 Unity 믹서에 없어 뺀다(결정).
  - M/N 키 = 음악/효과음 끄고 켜기, 설정은 `PlayerPrefs`.

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `SfxPickerTests.FloatSfx_Table`: `FLOAT_SFX`의 줄마다 그 정규식에 맞는 글 하나 → 같은 열쇠.
  - `SfxPickerTests.Dedupe45ms`(가짜 시계).
  - `BgmPickerTests.PickAvoidsRecent` · `CrossfadeStartsAt4s`.
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 소리 — 효과음 · 배경음 · 믹서`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 파일: `Scripts/Audio/SfxPicker.cs`(순수 — SND_ALIAS · FLOAT_SFX/floatSfx · bannerSfx · chainRate · 크기, 그리고 `SfxGate` 45ms · `BgmPicker`) · `Sfx.cs` · `Bgm.cs`. 시험은 한 파일 `SoundPickTests` 7(떠오름 표 · cls 규칙 · 별칭/띠 · 쓰는 열쇠가 다 있음 · 45ms · 최근 곡 피하기 · 4초 교차).
> - **믹서는 만들지 않았다.** Unity는 AudioMixer 에셋을 코드로 만드는 공개 API가 없어(내부 클래스를 리플렉션으로 써야 함) 깨지기 쉽다 — 효과음 · 음악 크기는 AudioSource에서 바로 정하고, 웹 마스터링(EQ · 포화 · 잔향 · 압축 · 리미터)은 4단계에서 믹서를 에디터에서 손으로 만들어 붙인다.
> - 소리를 붙인 곳: 준비 행동(고르기 · 놓기 · 장착 + 아이템 장착 소리 · 결정/소각 불 · 셔플 · 거절 · 준비 완료) · 멀리건 · 드로우 · 단계 띠(+ 에테르 차오름 · 유지비) · 전투(마법 공개 카드 소리 + 연쇄 음높이 · 공격/반격 카드 공격 · 방어 소리 · 생명 타격 + 음악 낮춤 · 떠오름 · 부서짐) · 코인 창(돌기 · 앞/뒷면 · 다시 던지기) · 마법 코인 창(돌기만).
> - 단추 누름/올림 소리(FEEL.bindPress) · 능력 소리(abilSfx) · 마법 연쇄 고동(sp_chain) · 마무리(sp_finale)는 4단계 연출 지휘자와 함께. M/N 키는 시작 화면 · 판 어디서나.
> - 확인은 파일 · 시험으로(소리를 직접 들어 보지는 않음). EditMode 68/68, 맥 자체 검사 PASS.

### Task 12: 플랫폼 — 뒤로 단추 · 세로 덮개 · 안전 영역 · 화면비 · 이어하기

**Files:**
- Create: `unity/Assets/Etherion/Scripts/Platform/BackButton.cs`, `RotateOverlay.cs`, `SafeArea.cs`, `ResumeStore.cs`
- Test: `unity/Assets/Etherion/Tests/EditMode/LayoutTests.cs`, `ResumeTests.cs`, `BackButtonTests.cs`

**Interfaces:**
- Produces:
  - 뒤로 단추(안드로이드 뒤로 · Esc, `docs/unity/WEB_BATTLE.md` 10절 차례): ① 맨 위 창 닫기 ② 결과 창이면 무시 ③ 끝나지 않은 판이면 항복 확인 창 ④ 시작 화면이면 2.5초 안에 한 번 더 누르면 끝(알림).
  - 세로 덮개 "폰을 가로로 돌려 주세요"(화면이 세로일 때, 윈도우 창을 세로로 줄였을 때도).
  - 안전 영역: 전장을 `Screen.safeArea` 안에.
  - 이어하기(설계 6.4): 앱이 내려가거나 꺼질 때 `persistentDataPath/resume.json`에 cfg(시드 · 덱 · 컴퓨터 수준)와 vlog를 저장, 12시간 지나면 버림. 시작 화면에 "이어하기" — 기록을 속도 0으로 다시 두고 손을 넘긴다(멀리건 중이었으면 그대로 시작, 코인 맞붙음 중이었으면 그 전투는 다시 던지기 없이).

- [ ] **Step 1: 실패하는 시험 쓰기**
  - `Layout_AspectRatios_NoClip`(Review Focus 5): `BoardLayout.Compute`에 16:9 · 20:9 · 21:9 · 4:3 · 1:1 — 모든 구역이 화면 안이고 서로 겹치지 않는다.
  - `Resume_RebuildsSameState`: 세션으로 몇 턴 둔 뒤 저장 → 다시 세운 판의 canon이 같다.
  - `BackButton_Order`: 창이 열렸을 때 · 판 중 · 결과 창 · 시작 화면 경우마다 위 차례.
- [ ] **Step 2~4** · **Step 5: 커밋** — `Unity: 플랫폼 — 뒤로 · 세로 · 안전 영역 · 이어하기`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 파일: `Scripts/Platform/ScreenFit.cs`(화면 맞춤 + `RotateOverlay`) · `BackButton.cs` · `ResumeStore.cs`(`ResumeData` · `ResumeRunner`). `SafeArea.cs`는 따로 두지 않고 `ScreenFit`이 안전 영역까지 맡는다. 시험은 한 파일 `PlatformTests` 5.
> - 화면 맞춤: Canvas를 고정 배율(ConstantPixelSize)로 두고, 안전 영역 안에 높이 720 · 폭 1280 이상인 `Frame`을 놓는다(모든 화면 조각이 그 아래). 4:3 · 1:1 · 세로로 줄인 창은 폭 1280에 맞추고 위아래를 비운다(빈 곳은 밤색). 16:9 · 20:9 · 21:9 · 16:10 · 32:9 × 720/1080/1440px · 노치에서 모든 구역이 화면 안 · 서로 겹치지 않음을 시험한다(깃발 명판이 제단 밑으로 들어가는 것은 웹 배치 그대로라 뺌).
> - 뒤로 = Esc(안드로이드 뒤로는 그 Task에서 같은 길로). 선택 · 크게 보기가 있으면 Esc는 그것을 먼저 푼다(웹 키 처리와 같음), 없을 때 뒤로 차례로 넘어간다. 멀리건 · 코인 창 위에 뜬 확인 창도 누를 수 있게 했다.
> - 이어하기: 사람 차례(멀리건 · 준비)가 올 때마다와 앱이 내려가거나 꺼질 때 `resume.json`(시드 · 단체 둘 · 수준 · 저장한 턴과 단계 · 사람 쪽 vlog)을 쓴다. 다시 열면 같은 cfg로 판을 열고 기록을 한 프레임 12ms씩 다시 두며(컴퓨터 생각은 그대로 작업 스레드), 다 두면 지금 단계 띠부터 넘겨받는다. 시험은 여러 시드에서 몇 턴(멀리건 · 결정화 · 놓기 · 핸드 순서 · 코인 다시 던지기 섞음) 둔 판과 다시 세운 판의 canon 전체가 같음을 본다.
> - 기록 끝의 전투가 이미 끝난 것인지는 저장한 턴 · 단계로 가린다(그 전이면 마저 끝내고, 전투 중 저장이면 화면이 그 전투를 다시 재생 — 웹처럼 다시 던지기 없이).
> - EditMode 73/73, 맥 자체 검사 PASS. 화면을 직접 띄워 보는 확인은 Task 13의 PlayMode 한 판 시험에서.

### Task 13: 마무리 — 화면으로 한 판 자동 시험 · 성능 · 맥/iOS 빌드 길 · 최종 빌드

**Files:**
- Create: `unity/Assets/Etherion/Tests/PlayMode/Etherion.Client.PlayTests.asmdef`, `FullMatchTests.cs`, `PerfTests.cs`
- Modify: `unity/Assets/Etherion/Editor/Builder.cs`(`BuildMac` · `BuildIOS`), `tools/unity/build.py`(`mac` · `ios`는 맥에서만), `tools/unity/README.md`(맥 · iOS 안내)

**Interfaces:**
- Produces:
  - `FullMatch_ThroughScreen_Completes`: `Match.unity`에서 사람 쪽을 자동 입력(`PrepCommand`를 화면 입력 길로 넣음 — 낼 수 있는 카드 하나 놓고 준비 완료), 속도 3 · 시계는 시험용으로 짧게 → 결과 창까지 가고 오류 로그가 없다. 컴퓨터 보통 · 어려움(`sims` 2) 각각.
  - `Perf_HardAiThinking_NoLongFrame`: 어려움 컴퓨터가 생각하는 동안(기본 sims 10) 에디터 PlayMode에서 한 프레임이 50ms를 넘지 않는다(폰 기준 9장 60fps 측정은 사용자 기기에서).
  - `BuildMac`(StandaloneOSX, IL2CPP, Apple Silicon + Intel) · `BuildIOS`(Xcode 프로젝트 내보내기) — 맥에서 Unity에 `mac-il2cpp` · `ios` 모듈을 깔고 돌리는 방법을 README에 적는다. 이 PC에서는 빌드하지 않는다.
  - 최종 `python tools/unity/build.py all --zip`: 앱이 시작 화면으로 켜지고(컴퓨터끼리 보기 · 자체 검사는 시작 화면에서), 윈도우 자체 검사 PASS.

- [ ] **Step 1: 실패하는 시험 쓰기** — 위 두 PlayMode 시험.
- [ ] **Step 2: 실패 확인** — `unity test unity --mode PlayMode`.
- [ ] **Step 3: 만들기** — 시험이 드러낸 문제를 고치고 맥/iOS 빌드 메서드 · README.
- [ ] **Step 4: 통과 확인** — EditMode · PlayMode 전체, dotnet 전체 · parity, `build.py all --zip`.
- [ ] **Step 5: 커밋** — `Unity: 대전 한 판 마무리 — 자동 한 판 시험 · 성능 · 맥/iOS 빌드 길`

> **실제 진행 (2026-12-04)** — 계획과 다른 점:
> - 범위: 사용자 결정으로 PC(맥 · 윈도우) 먼저. 최종 빌드는 `build.py all` 대신 `mac --zip` · `windows --zip`만(안드로이드 · iOS 길은 그대로 두고 지금은 짓지 않음). `BuildMac` · `BuildIOS`는 앞 Task에서 이미 있어 README 안내만 더했다.
> - 시험 손잡이: `MatchScreen`에 `Live` · `TestStart(g0, g1, level, seed, sims)` · `TestKeepHand()` · `Prep` · `ResultOpen` 등을 열었다. 사람 쪽 자동 입력(`Tests/PlayMode/AutoPilot.cs`)은 `PrepInput.Execute`(놓기 → 없으면 결정화 → 준비 완료) · 확인 창 `Choose(1)` · 멀리건 창 닫기로만 둔다. 코인 창은 자동 모드 설정으로 닫힌다. 시계를 짧게 할 필요는 없었다(자동 입력이 바로 둔다).
> - 장면은 빌드 목록과 상관없이 `EditorSceneManager.LoadSceneAsyncInPlayMode`로 연다.
> - 결과: 화면 한 판 보통 · 어려움(굴림 2) 각 10턴 · 약 55초, 오류 로그 없음. 성능은 어려움(굴림 10) 생각 20번(그 전에 판이 끝나면 거기까지) 동안의 프레임을 잰다 — 생각 11번 · 프레임 206개에서 가장 긴 프레임 20.7ms(생각은 작업 스레드라 화면을 막지 않음).
