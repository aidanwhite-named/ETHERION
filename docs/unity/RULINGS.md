# Core 대전 규칙 이식(계획 1)의 결정 기록

Unity 이전 계획 1("Core 대전 규칙")을 하는 동안 계획 · 명세가 서로 어긋나거나 말이 없어 컨트롤러가 정한 것들이다.
한 줄에 **번호 · 정한 것 · 왜 · 틀렸을 때 드는 값**. 작업 장부(`.superpowers/`)는 git에 없어 여기로 옮겨 적었다.
JS의 이상한 동작을 그대로 옮긴 것은 `QUIRKS.md`, 기준 커밋은 `b7deed93`(명세 `docs/superpowers/specs/2026-12-02-unity-migration-design.md`).

## 번호 있는 결정 (R1–R50)

- R1 · T7: `Snap` · `SnapPlayer`를 `Runtime/Combat/Step.cs`에 recPush 모양으로 정의 · 계획이 `Step.snap`의 형을 정하지 않아서 · 틀리면 T8에서 필드 이름 고침.
- R2 · T8: `Engine.ResetTurn(GameData D, CardInst it, bool atk)` — 실제로 읽는 JS 전역만 받음 · 계획의 `CombatCtx X` 인자는 전투 ctx가 생기기 전 prep()이 부르는 것과 충돌 · 틀리면 T8에서 시그니처만 고침.
- R3 · T13: Deck 시험은 `MatchFlow.BuildDeck` 차례 + 정답 시작 상태의 덱 하나를 확인 · 계획의 "JS도 다르다"는 확인할 수 없는 말이라서 · 비용 없음.
- R4 · T3: 구현자는 `all --limit 3 --jobs 2`만 확인, 큰 묶음 `record.js all --jobs 6`은 컨트롤러가 T3 검토 뒤 백그라운드로 · 하위 에이전트 안에서 몇 시간 걸리는 기록은 불가능 · 틀리면 큰 묶음 불일치가 늦게 발견됨(T8 이후가 기다림).
- R5 · T3: 판 구성을 botbot 40 · botnormal 40 · normal 42 · hard 2(짝당) = 10,044로 · 계획의 9,558이 명세 §7의 10,000 이상과 어긋남, 어려움 AI가 느려 hard를 줄임 · 어려움 정답 판 162개로 적음.
- R6 · T16: 병렬 시험 = 스레드 A `ServerMatch.Replay`(online smoke) + 스레드 B `Headless.Play`(botbot smoke), 각 50번 · "smoke 판 두 개"가 모호해서 · 비용 없음.
- R7 · T3: `aideck.jsonl` 첫 줄 = `{"kind":"deckScore","scores":{<깃발>: deckScore(기본 덱), "<깃발>:elite": deckScore(정예 덱)}}` · T15 시험이 읽는데 계획이 T3에 빠뜨림 · 비용 없음.
- R8 · T3: botbot 묶음은 5판마다 양쪽 덱 사전을 거꾸로 된 키 차례로 · 기본 덱이 알파벳순이라 T13 `Deck_BuiltInConfigOrder`에 비알파벳 정답이 필요 · 비용 없음.
- R9 · T3: 기록기의 핸드 순서 바꾸기 = JS UI와 똑같이 `p.hand`를 바꾸고 `order` 사건을 냄(game.js handReorder/swapLeft/leftToBottom 읽음) · 화면 표식 아래라 헤드리스에선 안 불림 · 틀리면 UI 순서 바꾸기의 다른 규칙 효과를 놓침.
- R10 · T3: 덮개 목표 = 활성 카드가 쓰는 op 68개(전체 74 중 부를 수 없는 echo conjure summon mirror avg mrTideNow 제외), 그래도 1:1로 포팅 · 그 6개는 어떤 카드도 안 써서 정답에 안 나옴(명세 §7 수를 고침) · 틀리면 안 쓰이는 op는 정답이 안 지킴.
- R11 · T3: C#의 떠오르는 글 · 로그는 `wording:true` 글을 따름 · smoke에서 wording 유무와 결과가 같음 · 비용 없음.
- R12 · T3: GoldenReader는 줄 단위로 흘려 읽어야 함 · 큰 matches가 풀면 약 5.8 GB · 틀리면 메모리 터짐.
- R13 · T3: 헤드리스 JS는 coinClash를 안 돌려 정답에 AI 쪽 코인 다시 던지기가 없음. C# Headless도 같게(AI 다시 던지기는 기록에서만), 결정은 순수 `MatchFlow.AiWantsReflip`으로 두고 코드에서 뽑은 경우로만 시험 · 실제 JS 동작이 그러함(확인함) · 틀리면 실제 대전의 AI 다시 던지기가 JS와 다를 수 있음(서버 검증은 기록된 코인을 쓰니 무관).
- R14 · T3: tags에 evName 글에서 나오는 능력을 모두 넣음(`/^증폭/` → amp 등) · 글에서 규칙이 파생돼서 · 비용 없음.
- R15 · T5: JS에서 형이 섞여 보이는 필드(gift/item magic · shred · ranged · crit: boolean|number)는 C#에서도 JS 형 유지(값 형 + IsBool + 숫자) · canon · state 출력이 true와 1을 JS처럼 달리 찍어야 해서 · 엔진 코드에 감싸는 형이 하나 필요.
- R16 · T5: null과 없음을 구분해 보존, CardDef/Gift/ItemDef는 JSON 키 차례(KeyOrder)를 가짐 · 뒤의 for…in 포팅용 · 비용 없음.
- R17 · T5: 깃발 파일로 나뉘어 CARDS/CARD_LIST의 전체 차례(판 갱신 물결)를 잃음. 포팅된 코드는 깃발로 거른 CARD_LIST만 씀(2026-12-03 grep). C# CARD_LIST = 활성 카드를 manifest.groups 파일 차례 + _misc · QUIRKS 행, JS 쪽 지킴이를 `tools/oracle/test.js` export에 추가 · 틀리면 뒤의 포팅이 CARD_LIST를 통째로 돌 때 차례가 다름(T17 소스 검사 `Core_NoWholeCardListIteration`이 막음).
- R18 · T5: `$regex` 값은 `JsRegexDef {Source, Flags}`로 읽음(.NET Regex로 바꾸지 않음), `manifest.baseline`이 `CoreInfo.BaselineCommit`과 다르면 `DataException` · 기준이 어긋난 데이터를 못 읽게 · 비용 없음.
- R19 · T6: canon 숫자 서식 = 새 `JsMath.NumberToString`(E-형식으로 p=1..17을 더듬는 가장 짧은 왕복, ECMAScript 모양) — 런타임 "R"/기본 서식에 기대지 않음 · Mono/IL2CPP가 다름 · 비용 없음.
- R20 · T6: `Clone()` = JSON 왕복 뜻, 널이 아닌 double에 NaN/Inf는 던짐. `StateJson.ReadMatchState`는 Runtime에 두고 엄격 · 없음/널 · 섞인 형은 데이터처럼 보존 · 비용 없음.
- R21 · T6: 큰 정답의 `fields.json` · `coverage.json`을 커밋(.gitignore가 풀어 줌) · 큰 fields.json(64키 + smoke 밖의 형 변화 5)이 state 모델의 근거 · 비용 없음.
- R22 · T7: 정답 폴더 = `ETHERION_GOLDEN` | `tools/oracle/golden`(fights.jsonl.gz 있으면) | smoke, GoldenReader.Dir 찍음. `StepJson.ReadSteps` 엄격 + 왕복 시험 · `StepDiff`가 길이 불일치 보고 · `ParityRun`이 던짐을 실패로 셈 · Ported는 빈 채로 시작 · 비용 없음.
- R23 · T7→T8: 아이템 키 태그 evName/evText/ev는 규칙 특징이 아님(글은 amp/lifeEquip 태그가 되고 ev는 포팅된 코드가 안 읽음, 2026-12-03 grep) → T8 시작 집합에 넣음 · 틀리면 뒤에 ev를 읽는 포팅이 생길 때 계획 한 줄을 고침.
- R24 · T7 Important 1: `UnitTurn`에 soul/bombAt/rootNow/sacTo(없을 수 있는 필드)와 a2Mar/bloodGone/pierce를 필드로 추가, T8이 engine.js `.t.<k> =` 쓰기와 `UnitTurn`을 견주는 지킴이 시험 · uPreSweep + siren 걸음에서 스냅샷에 닿음 · 비용 없음.
- R25 · T7 Important 2: 모든 `Fights_*` 문턱은 `ParityRun.FightsWithAfter` 사용 · 계획이 요구함 · 비용 없음.
- R26 · T7 minor: `ParityRun`이 `run`에 답(steps/after/result)을 벗긴 줄을 넘김 · 계획이 요구함 · 비용 없음.
- R27 · T8: 기록기 태그의 틈(주문 cost.life [제물], op pin이 태그 pin을 같이 씀, 줌으로 얻는 능력 heal/regen/farmor)은 기록기에서 고치지 않음. mod/dmg/destroy/grant는 남은 지킴 자리가 닿는 작업에서 Ported에 들어가고(pin → T9, [제물]/heal/regen/farmor → T11), T12의 문턱은 모든 전투 태그가 Ported(건너뜀 0)로 끝나야 함 · 비용: 중간 문턱이 그 4개 키에만 약함, 마지막 전부-Ported 문턱이 다 잡음.
- R28 · T8 검토: 계획이 코드를 따름(역이 아님) — T9–T12가 T8의 구역 파일을 Modify로, Summon.cs = 870–898, 키 bash/taunt/abOrder는 T11/T12에서 뺌, chain/pin은 T9 목록에서 뺌, T12에 `Engine_NoTodoLeft`(Runtime에 `Todo(` · `NotImplementedException` 없음) + IM_KEPT 수명 검사, R27 메모는 T9/T11에 · 비용 없음(장부 정리).
- R29 · R26 범위: fights 줄의 답은 steps/after뿐이라 R26이 벗기는 것도 그 둘. T13 matches 실행기는 자기 답 키(result 등)를 직접 벗김 · 비용 없음.
- R30 · T9: 구역 시험 `Fights_SpellOps` = Ported 전투 중 그 구역 키가 하나 이상 든 것, `Fights_Core`는 전부-Ported 문턱 그대로 · 비용 없음.
- R31 · T9: 일찍 포팅한 spDrain/a1MindEnd/nwFirmArrange를 받아들임(steal/drain 같음에 필요, 같은 "스텁 아니면 포팅" 규칙), T12 계획에서 SpecialItems.cs/V395.cs는 Modify, drain은 T12 키에서 뺌 · 비용 없음.
- R32 · T10: 정답이 안 닿는 가지는 짠 전투(spec 파일 + JS가 기록한 줄, `tools/oracle/golden/crafted/`, 커밋)로 지킴. `Fights_Crafted_MatchGolden`이 Ported 문턱 없이 돌되 그 줄의 태그는 지금까지 포팅된 코드만 필요해야 함 · 무작위 정답이 한 번도 안 치는 가지를 지킴 · 비용: 몇 KB 고정물 + 시험 하나.
- R33 · T13 준비: T13–T16의 MatchConfig/SideConfig = T6의 `MatchCfg`/`SideCfg`(`Runtime/State/Match.cs`), 새 설정 클래스 없음 · 계획이 코드를 따름 · 비용 없음.
- R34 · T13: (1) C# vlog는 사람 쪽 모두의 act/mull/ready/coin/order를 `p`를 달아 기록(JS는 p0만) — botbot 판이 vlog만으로 다시 두어지게 · QUIRKS의 의도한 차이. (2) `CombatResult.seed`는 long(uint32 범위). (3) `CoinAsk`에 who/groups/kept를 더해 `AiWantsReflip`이 순수하게, 겹쳐 쓰기 `Start(D,cfg,rand)` · `Headless.Play(...,watch)` · 틀리면 T16 로그 모양을 고침(서버는 자기 `ServerMove` 로그를 씀).
- R35 · T13 검토: 모든 정답(matches, online 127,634건)에서 rules가 `{}`(서버는 안 정함, game.js 오프라인 지도 판만 정함) → R32급 틈. T17이 JS 하니스로 기록한 rules 비어 있지 않은 짠 판(freeItem, noSpell, noHeal, lifeTide, handSize, text)과 닿을 수 있는 Surrender/SpellHidden/범위 밖 MoveField를 추가 · 틀리면 T17 전까지 규칙 가지는 읽어서만 확인됨.
- R36 · T14: 기본 `dotnet test`는 smoke 정답을 돌리고 큰 묶음은 `ETHERION_GOLDEN`이 있거나 T17 `parity` 도구로만(T17에서 정답 폴더 규칙 · README 구현). AI 복제 속도 개선은 이 계획 일이 아님(AI 턴이 느리면 Unity 성능 계획) · 전체 시험이 12분에서 47분으로 늘어서 · 비용: 개발 고리가 느려질 뿐.
- R37 · T15: 계획이 코드를 따름 — `AiDeck.AiDeckFor/AiDeckBuild`, `Grades.GradeOf(D,c)`, `DeckScore` → `DeckScoreResult {total,grade,lv,n}`(JS aideck.js/grades.js 이름) · 비용 없음. (어려움 전체 20분은 R36으로 묶임.)
- R38 · T16: matchwork.js `mLog`(= G.log, 클라이언트에 st.log로 가는 한국어 전투 로그 글)는 규칙이 아니라 표시라 Core에서 안 옮김(Core state 모델에는 처음부터 G.log가 없음) → 서버 계획 · Unity 대전 계획이 정함. 받아들임: `Replay(…, int? try)`(matchwork 122/132 try 길) · 읽기 전용 `Bad/Why/Error/Wait/P/Combat` · 형 있는 `ServerView : ICanon`(canon이 JS view와 같음) · 형 있는 `ServerMove`(정수 아닌 인자는 bad — QUIRKS 의도한 차이). 병렬 시험의 A가 매번 12자리를 보는 것은 R6의 뜻(자리마다 한 번의 완전한 다시 두기, 끝 자리가 두 view + result를 견줌)에 충분하다고 판단 · 비용: 서버 계획이 글 로그 생성기를 만듦.
- R39 · 모델 계획: T17 구현자 → opus(R35 짠 판 · R36 · T12/T16 정리 · Tools parity/sim로 범위가 큼), T17 검토 sonnet, T18/T19 sonnet · 비용: opus 한 번 더.
- R40 · T17 준비: parity 도구가 시험 프로젝트에 있는 정답 틀이 필요하므로 ParityKit(GoldenReader, StepDiff, ParityFeatures, ParityRun, GoldenPlay, GoldenOnline, 전투 실행기)을 새 라이브러리 `dotnet/Etherion.Parity`(net10.0, Core 참조)로 옮겨 시험 · 도구가 같이 씀, 시험은 얇은 [Fact] 껍질 · 도구가 xUnit 시험 어셈블리를 참조하는 안은 부서지기 쉬워 버림 · 비용: 기계적인 이동 한 번.
- R41 · R39 수정: T17 검토를 opus로 · diff 282 KB이고 parity 문턱 자체라 거짓 PARITY OK 하나가 앞의 모든 정답 주장을 무효로 만듦 · 비용: opus 검토 한 자리.
- R42 · T18 범위: `tools/*/test.js` 28개(b7deed93 이후 안 바뀜) 중 전투 규칙 · 카드 데이터 · 등급 · AI를 시험하는 20개(abilcap abilfx abyss celestial coin counter curse elf firstturn gnome goblin itemrework mermaid newabil orc rares spellorder troll upgrade upkeep, `ok()` 약 650곳)만 옮김. 통째로 미룸 9개: admin auth rooms resume match(서버 · 화면 → 서버 계획), odds(룰북 · 파친코 → 메뉴/서버 계획), pilgrim(경제 · 진행 → 서버 계획), fxlab · oracle(`ok()` 0). 개수 규칙은 양쪽 정적 호출 자리 수(`count_asserts.js` ↔ `Legacy_AssertCountsMatch`), 화면 · 소스 글 · 경제 단언은 `LegacyKit.Skip(msg, reason)`로 1:1 대응을 보임, "실제 대전" 반복은 고정 시드, JS 단언이 통과하는 자리에서 C#이 실패하면 Core 어긋남이므로 구현자는 멈추고 보고(시험 · Runtime을 고치지 않음) · 비용: 정적 개수는 C#에서 0번 도는 반복을 못 잡음.
- R43 · T18: 검토를 opus로 · diff 291 KB이고 JS 원본보다 약한 C# 단언이 어긋남을 숨기는 것이 위험이라 옆에 두고 꼼꼼히 읽어야 함 · 비용: opus 한 자리.
- R44 · T19 준비: 규칙이 한국어를 읽는 자리(명세 §6.2: abilSlotsOf/unitAbilSlots 차례, evName `/^증폭/`, `/^생명 \+/`)는 명시적 내보낸 필드(evKind amp|life + evN, 선물/아이템마다 미리 계산한 능력 슬롯 차례)로 바꿈, parity 그대로. 명세 밖에서 걸리는 자리 중 한국어가 골든 state나 데이터 모양인 식별자(t.off 능력 이름, STRIP_DEF, cls "공용")는 그대로 두고 줄마다 `// ko-key: <까닭>`을 달며(검사기가 받음) QUIRKS에 "남긴 한국어 식별자 — 키 이주 = 뒤의 데이터 계획"으로 적음, 표시 글 만들기는 면제, 나머지 규칙 읽기는 모두 바꿈 · 식별자를 바꾸면 canon 스냅샷이 달라져 parity가 깨지는데 이 계획 밖이라 · 틀리면 번역가 안전이 데이터 계획이 이주할 때까지 일부만.
- R45 · T18 I1: Core 카드 글 = export.js 최종 체인 = wording.js를 적용한 브라우저 체인. 옛 JS 시험은 wording.js 없이 불러 "~한다" 정규식이 "~함/~음" 문체보다 앞섬 → Core 어긋남이 아니므로 QUIRKS "의도한 차이" 행. 4곳 모두 Core가 가진 하위 조건을 Core(wording) 꼴로 단언하고 정말 없는 부분(WHEN_KO, celestial.js 문구 수)만 주석으로 적음, 호출 자리 수 그대로 · 비용 없음(글 검사가 오히려 강해짐).
- R46 · T18 I2: JS 게임 수(firstturn 9+9, counter 36+9)를 되살림(R42에 충실), 늘어난 약 12판의 어려움 시험 시간 1–2분은 받아들임 · 비용: 기본 시험이 느려짐. **수정**: 6분 44초(추정 +1–2분보다 큼)로 늘어 실제 대전 반복(counter, firstturn, upgrade, goblin)을 각각 `[Trait("Category","Slow")]` 시험으로 나누고(정적 호출 자리 수는 그대로) 빠른 고리 `dotnet test --filter "Category!=Slow"`를 `tools/oracle/README.md`에 적음, 기본 `dotnet test`는 여전히 전부 돌림 · 비용: 기계적인 쪼개기 한 번.
- R47 · 최종 I1: 합치기 전에 고침 — C# 쪽 기준 지킴(시험 `Baseline_JsUnchanged`: `git diff --quiet b7deed93 -- js index.html server tools/balance/harness.js`, `.git` 없으면 건너뜀, parity 도구도 같은 검사로 실패) + `AGENTS.md` 절(이전 동안 규칙 · 카드 수치 동결, 명세 §7 "기준이 움직이면" 절차, parity/시험 명령, QUIRKS 위치) · 합친 뒤에는 JS를 고쳐도 C# 쪽 아무것도 알아채지 못함(명세 §2 실패 1) · 비용: 안 하면 조용한 어긋남.
- R48 · 최종 I2: 명세 §6.3 "스냅샷 네 자리는 복사 방법 하나"(`CloneForCombat` · `CloneSide` · `RecPush`의 `SnapPlayer` · `ApplySnap`)를 아직 안 함(T6은 클래스마다 `Clone()`으로 읽음). 규칙 동결이 풀리는 첫 계획에서 필드 목록 하나로 통일 — 동결 중에는 parity가 네 곳의 일치를 보장 · 틀리면 동결이 풀린 뒤 새 플레이어 필드를 한 곳에서 빠뜨림.
- R49 · 최종 I3–I6: 뒤 계획으로 넘김(아래 "다음 계획으로 넘긴 것"에 계획별로). I3 `ServerMove.FromJson` + 퍼징 → 서버 계획 첫 일, I4 이어 둘 수 있는 `MatchDriver` · 코인 묻기 API · AI 스레드 규약 · `ServerView` 읽기 API → Unity 대전 계획 시작, I5 엄격 로더 · `GameData.Validate` · 기준 → 내용 해시 → 데이터 계획(손으로 고치기 전), I6 정답 meta.json · 해시 · 보관 · coverlet · 죽은 op 짠 전투 → JS를 지우기 전. 그 밖에 HmacStream dispose, NumberToString/문화권 + Unity smoke parity, `tools/cardsim` 이식, AI 복제 성능(R36/R14), 동결이 풀릴 때 `moveField to<0`을 사용자에게 물음 · 비용: 그 계획들까지 열려 있음.
- R50 · 최종 minor: 싼 것은 지금 고침 — 이 문서(R1–R50 + 넘김 목록), `record.js:7` 글 · 안 쓰는 `os`, JsMathTests NaN 주석, `Match.Clone` "바로 둘 수 없음" 문서, `StateJson`/`StepJson` internal(필요하면 InternalsVisibleTo), `static readonly IReadOnlyList`에 `Array.AsReadOnly`, R6 병렬 시험이 한 GameData를 나눠 씀, 명세 머리의 상태를 승인으로(사용자가 2026-12-02 승인), `Headless.Play` 문서(`cfg.replay`를 소비함, `ReplayPrep` false), 검사기가 `new Random` / `DateTime.Now` / `Environment.TickCount` / `Guid.NewGuid` / `Stopwatch`를 막음. 나머지는 검토자의 분류표대로 받아들임 · 비용: 없음.

## 번호 없는 결정

- T2 · `loadRules wording:false` = `harness.js`가 읽는 파일 목록 그대로(briefs/wording/lore/grades/aideck 없음) · T3가 브라우저 규칙과 서버 규칙을 충실히 견주게 · 틀리면 T3 견줌이 무의미.
- T2 · `$regex` / `skipped` / `WORDING` 나눔을 받아들임. `tables.json`은 포팅될 코드가 참조하는 전역만, 나머지는 `manifest.chainOnly`(명세: 체인은 안 옮김) · 틀리면 빠진 표를 나중에 다시 내보냄. 없음-대-undefined 존재 검사(CHECK)는 QUIRKS 행으로.
- T6 · plan이 정한 minor 1: `Match.Clone`은 JSON 글자 그대로의 복사본으로 두고(JS는 G를 복제하지 않음) 바로 둘 수 있는 복사본이 아님 — T13 이후의 모의는 JS가 복사하는 자리(cloneForCombat, cloneSide, aihard의 플레이어 복사)에서만 `Player`/`CardInst`/`UnitTurn`을 복제함 · 오용 위험뿐(문서는 최종 검토에서 고침, R50).
- T12 · 검토 (b): T11에서 남은 A2 출혈 · ⛨ 오라 글 가지는 큰 정답의 flag:A2/B2 전투가 닿는다는 구현자의 V8 블록 덮개 실행을 받아들임(방법이 건전, `Fights_All` 5128/0 건너뜀 통과) · 틀리면 두 가지가 검토자의 줄 대조로만 확인됨.
- T14 · 검토: AI가 모의하는 유닛에 IM_KEPT를 쓰는 것을 구현자의 논거대로 받아들임(필드 유닛은 prep 전에 모두 resetTurn, bestHost가 unitAbilSlots를 직접 씀, 정답이 EvalScore 모의 안에서 아이템/자르기 가지를 침) · 틀리면 모의 안에서 본 유닛의 캐시 대 자기 카드 어긋남이 생기는데 normal 6642판은 안 보임.
- T15 · 검토: (a) 큰 정답 수치는 구현자의 실행 결과를 증거로 받아들임(보고서에 명령 · 출력), (b) 어려움 모의의 IM_KEPT도 T14와 같은 결정(어려움 162/162가 어긋남을 안 보임), (c) aideck `out` 키 차례가 `OrderedMap`의 Remove 뒤 다시 넣기 = 맨 끝에 기대는 것은 T4 `OrderedMap_ReinsertGoesLast` + aideck 500/500이 덮음.
- T16 · 검토: 병렬 시험의 12자리 결과는 구현자의 실행 결과로 받아들임(R38(4) 판단과 함께).
- T17 · 검토: parity 문턱(Program.cs 150–160)에는 거짓 PARITY OK 길이 없음(예외는 실패/종료 1, 덮개는 C# 결과로만 셈). 구현자의 큰 실행 출력 · 짠 판 결정성/돌연변이 주장은 증거로 받아들임. 재검토 때 committed spec json이 없으면 Program.cs가 던지는 것은 그대로 받아들임.
- T13 · 검토: AI 가지(Headless.Play의 AI 멀리건 · "ai" watch 시점, `AiWantsReflip`)는 정답이 없어 T14/T15 정답이 처음 확인함(틈이 아님), JS server/replay.js 대 C# vlog 모양은 서버를 C#이 다시 만들어 `ServerMove` 로그가 맡으므로 틈이 아님(R34).
- 서버 계획 Task 7~12 · 메타 규칙: JS 메타 규칙(store · economy · trade(TradeLocal 서버 쪽) · level · pilgrim-rules · expedition 판 규칙 · rewards · fusion · quests)을 `Runtime/Meta`의 static 함수(`MetaCtx`를 받음, static 가변 상태 없음 — `Store._srvCall`은 `MetaCtx.SrvCall`)로 옮겼다. 돌려준 값 · db는 JsJson 글로 견준다(S2). quests.js가 감싼 함수(upgradeCard · fuseRare · wheelSpin · pilgrimClaim)는 감싼 뒤의 뜻이 정답, level.js가 덮은 addGold도 그렇다. 표의 JS 함수(퀘스트 need · on · text, 업적 v)는 meta.json에 없어 id마다 옮겼다. 순례(`PILGRIM.open` false) 길은 옮겼지만 정답에 없다(QUIRKS). 문턱: `parity`가 메타까지 돌려 `PARITY OK (meta N줄)` · 틀리면 표 함수를 바꿀 때 C# 쪽도 손으로 바꿔야 한다.

## 서버 계획 (S1~, `docs/superpowers/plans/2026-12-03-unity-server.md`)

Node 서버를 `dotnet/Etherion.Server`로 옮기며 정한 것. S1~S8은 계획이 미리 정한 것, S9부터는 하면서 정한 것. Node와 다르게 둔 동작 하나하나는 `QUIRKS.md` "서버" 절, 쓰는 법은 `docs/SERVER_CS.md`.

- **S1 사용자 데이터 = `JObject` 그대로.** 사용자 기록은 열린 가방(`soft`)이고 Node로 되돌릴 수 있어야 해서, Core Meta는 `JObject u`를 JS처럼 고친다(키 차례 · 없음/null · 숫자 모양). 대전 상태(닫힌 모양 → 클래스)와 다른 까닭이 이것.
- **S2 JSON 쓰기 = `JsJson.Stringify`**(Node `JSON.stringify`와 같은 글자). db.json · 응답 · 정답 견줌이 모두 이것.
- **S3 scrypt 직접 구현**(바깥 꾸러미 없음). salt는 hex 글자 그대로의 UTF-8 바이트(Node와 같음).
- **S4 서버 판 · 검산은 일꾼 프로세스 없이** 서버 안 작업 스레드에서 Core. 판마다 차례는 지키고, 시간 상한(검산 120초 · 다시 두기 20초)은 "넘으면 결과를 버리고 오류로".
- **S5 판 기록 글(`mLog`)** = Core의 선택 받이 `IMatchLog`(null이면 아무 일 없음 — parity 영향 없음).
- **S6 정적 파일은 전환 기간 어댑터**(Node와 같은 목록 · ETag · 압축). 전환 뒤 지운다.
- **S7 옆 포트 시험 서버는 바깥에 열지 않는다**(`127.0.0.1:8788`, `ssh -L`로). 복사한 config의 `mail` 지움 · 봇 0. 운영 · Caddy · 방화벽 · cron은 그대로.
- **S8 메타 정답지의 시계 · 난수**는 시나리오 시계 · 시드 `mulberry32`로 바꿔 끼워 C#과 같은 흐름을 받는다.
- **S9 단일 큐의 "안" 판정 = 차례를 돌리는 스레드 번호.** 처음엔 AsyncLocal로 했는데, 큐 안에서 건 시간 끝 · 끊김 콜백(ContinueWith · CancellationToken.Register)에 값이 새어 큐 밖 콜백이 큐 안인 줄 알고 곧바로 돌았다(방 기다림 목록이 깨짐, f0643c3c).
- **S10 Core Meta는 save를 부르지 않는다.** JS가 save하는 자리에서만 `MarkDirty`. 그래서 `db.rev`가 오르는 횟수가 Node와 다르다(뜻은 "고쳐졌음"뿐이라 같음 — `dual.js`는 rev를 가림).
- **S11 서버의 MetaApi는 `{ "$user": id }` 치환을 끈다**(`MetaCtx.UserRefs = false`). 서버는 사용자 JObject를 직접 넘기므로 기기가 보낸 값이 남의 기록으로 바뀌지 않게.
- **S12 검산이 120초를 넘으면 그 스레드는 버리고**(.NET은 스레드를 죽일 수 없다) 1초 뒤 새 일꾼으로 다음 일을 한다. 버린 스레드의 결과는 쓰지 않는다. 우선순위는 BelowNormal.
- **S13 `/ws` WebSocket은 C#에만**(Task 22). HTTP와 같은 처리 · 롱폴과 같은 답 — JS 클라이언트는 그대로 롱폴, Unity 클라이언트가 쓸 길.
- **S14 `soft` 지울 칸 이름은 글로 바꾼 뒤 거른다**(Node는 거른 뒤 바꿔 `[["pw"]]`가 지나감 — 보안이라 일부러 다르게).
- **S15 Node의 버그성 동작 중 500이 나는 자리**(깨진 해시 · 끝난 판의 coin 등)는 같은 오류 글 대신 무해한 답으로 — 하나하나 QUIRKS에.
- **S16 배포 명령(Task 24)은 써 두기만** 했다(`tools/deploy_oci.sh csharp-*` · `tools/csharp_server/etherion-cs.service`). 맥에서 `bash -n`과 `dotnet publish -r linux-arm64 --self-contained`까지만 확인. 오라클에 올리는 것은 사용자 허락 뒤.
  - 2026-12-04 사용자 허락("다 구현하고 배포")으로 `csharp-deploy`를 돌려 오라클 `127.0.0.1:8788`에 올렸다(`docs/SERVER_CS.md` 배포 절).
- **S17 사람 기기에게 주는 `combat.over`에는 그 사람이 다시 던진 것만 둔다** — Node `server/match.js`와 다른 점(봇에게는 전부).
  - 까닭: 기기(js/online.js)는 전투 그림을 시작하기 전까지 받은 combat을 시작 그림으로 쓴다. 그 사이(‘전투’ 배너)에 상대가 다시 던지면, over에 결과가 이미 들어 있어 기기는 그 자리를 묻지 않는다. ev로 온 상대 결정은 줄에 남아 다음 전투에서 "판이 어긋남"이 된다.
  - `tools/bots/e2e.js`가 가끔 실패하던 원인이다. Node 서버에서도 난다(맥에서 Node 10판 중 1판, 탐침 5판 중 2판).
  - 상대 결정은 ev로 오므로 기기는 그것만으로 같은 전투를 그린다(다시 접속해도 ev를 처음부터 다시 받아 차례대로 쓴다).
  - `tools/match/test.js`는 다시 던진 사람 자신의 답에서만 over를 보므로 그대로 통과한다.

### 서버 계획에서 넘긴 것
- **Task 24 실행**(첫 `csharp-deploy` · 터널로 시험 묶음 · 운영 복사본 계정 확인) — 사용자 허락 뒤.
- **전환 날**(Caddy 8787 → 8788 · cron 백업 명령 바꾸기 · 되돌리기 길) — `docs/SERVER_CS.md`의 차례대로, 사용자가 날을 정함.
- **`tools/bots/e2e.js` 가끔 실패**(봇과 사람 기기 판 어긋남) — `docs/SERVER_CS.md` "알려진 문제".
- PostgreSQL 저장소(저장소 인터페이스 `Store/IStores.cs`만 만들어 둠) · 정적 파일 어댑터 지우기 · Unity 클라이언트의 `/ws` 쓰기.
- 위 "다음 계획으로 넘긴 것 › 서버 계획" 가운데 `ServerMove.FromJson` 퍼징(`tools/csharp_server/movefuzz.js`) · 미룬 옛 시험(run.js) · `mLog`(Task 16)는 이 계획에서 했다. `HmacStream` dispose는 보지 않았다.

## 다음 계획으로 넘긴 것

R38 · R42 · R44 · R48 · R49와 최종 검토 분류에서 뽑아 **그 일을 맡을 계획별로** 묶었다.

### 서버 계획
- `ServerMove.FromJson`을 Core에 두고, JS가 살아 있는 동안 `matchwork.js`와 견주는 퍼징 차이 시험을 만든다(첫 일).
- `HmacStream`이 `HMACSHA256`을 dispose하지 않는다.
- 미룬 옛 시험: admin · auth · rooms · resume · match(R42, odds · pilgrim은 메뉴/서버 계획).
- `mLog` 전투 로그 글(R38): Core는 G.log를 안 가지므로 클라이언트에 보낼 글 로그를 서버가 만든다.

### Unity 대전 계획
- 이어 둘 수 있는 `MatchDriver`(누구의 입력이 필요한가 / 수를 받는다 / 다음) — `Headless`는 그 위의 얇은 고리로.
- 화면이 먼저 충돌을 보여 줄 수 있게 하는 코인 묻기 API.
- AI 작업 스레드 규약: `AiHard`는 try/finally 없이 살아 있는 판을 바꿨다 되돌린다.
- 온라인 클라이언트용 `ServerView` / `ServerCombat` 읽기 API.
- `NumberToString` 동점 시험 + Unity 안(Mono/IL2CPP)의 smoke parity.
- 문화권: 호스트는 invariant 문화권으로 돌아야 한다(`"방 " + -3`이 sv-SE에서 U+2212가 됨).
- "AI 다시 던지기 결정은 정답이 없다"(R13).
- AI 복제 성능(R36/R14).

### 데이터 계획 (`Data/`를 손으로 고치기 전에)
- 엄격 로더: NaN/Infinity, 주석, 작은따옴표, 끝 쉼표를 거부, int 넘침은 `DataException`.
- `GameData.Validate()`: DataShape 검사 · op 이름 검사(`CastOpOn`에 default가 없음) · enum/그룹 검사를 Core로 옮김.
- `baseline` 필드 → 내용 해시 + 최소 앱 버전(명세 §6.6).
- 읽기 전용 데이터 모델.
- `slotKeys` 고치기 안내.
- 한국어 식별자 키 이주(R44).

### JS를 지우기 전 (JS가 살아 있을 때만 가능)
- 정답 `meta.json`(기준 · Data 해시 · 시나리오 시드) + parity가 manifest와 견줌 + 전체 정답 묶음을 해시와 함께 보관.
- 전체 parity에 coverlet을 돌려 한 번도 안 도는 Engine 줄을 뽑고, 그 줄들을 위한 짠 전투를 만듦.
- 죽은 op echo / conjure / summon / mirror / avg(활성이 아닌 카드로)와 세트 아이템 AI 가지(T14)를 위한 짠 전투.

### 규칙 동결이 풀리는 첫 계획
- 스냅샷 네 자리를 필드 목록 하나로 통일(R48): `MatchFlow.Combat.cs` `CloneForCombat`, `Engine.AiState.cs` `CloneSide`, `Engine.Ctx.cs` `RecPush`의 `SnapPlayer`, `MatchFlow.Combat.cs` `ApplySnap`.
- 사용자에게 물을 것: `moveField`에서 `to<0`이면 카드가 `committed` 없이 사라져 그 턴에 셔플이 가능해진다 — 클라이언트가 권위 서버에 이것을 일으킬 수 있다.
- `tools/cardsim` 이식(명세 §7, 계획 1에 빠짐).
