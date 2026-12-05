# ETHERION Unity — 준비 · 재료 · 빌드

Unity 이전 3단계(`docs/superpowers/plans/2026-12-03-unity-first-match.md`)의 도구. 맥에서 짓는다("호스트 변경" 절).

## 준비 (한 번)
1. Unity CLI: `curl -fsSL https://unity.com/install.sh | bash` → `~/.unity/bin/unity`. 터미널에서 바로 쓰려면 `~/.zshrc`에 `source ~/.unity/env`.
2. 로그인 · 라이선스: Unity Hub에서 로그인(Unity Personal). `unity license`로 확인.
3. 에디터 + 모듈 (약 10.5GB):
   ```
   unity install 6000.3.30f1 -a arm64 -m android ios mac-il2cpp windows-mono --cm --accept-eula --set-default
   unity terms accept 6000.3.30f1 --yes
   ```
   `--accept-eula`는 안드로이드 SDK · NDK 등의 약관, `terms accept`는 에디터 약관에 동의한다 — 사람이 읽고 정한다.
4. iOS 시뮬레이터 빌드는 Xcode가 필요하다(`xcode-select -p`).

## 재료 옮기기
```
python3 tools/unity/sync.py          # Core Data → Imported/Resources/etherion-data.json, fonts/**/*.ttf|otf → Imported/Resources/Fonts/,
                                     # img/cards · img/ui(png · jpg) → Art/, audio/sfx(mp3 + index.json) · audio/bgm(ogg) → Audio/
python3 tools/unity/sync.py --check  # 쓰지 않고 다르면 종료 코드 1
```
`unity/Assets/Etherion/Imported/`는 생성물이다 — git에 넣지 않고 손으로 고치지 않는다. 한글 글꼴 TTF는 `fonts/ttf/`(Hahmlet · 송명 · 구기, Google Fonts OFL — 웹판의 woff2 조각은 Unity가 읽지 못한다).

## 자체 검사
기기가 .NET과 같은 판 결과를 내는지 본다(Core `Runtime/Flow/SelfCheck.cs`): 컴퓨터끼리 10판의 `Canon` 해시 + 숫자 글 26개.
- 정답 파일 `unity/Assets/Etherion/Resources/selfcheck.json`(커밋): `dotnet run --project dotnet/Etherion.Tools -c Release -- selfcheck`. Core · 데이터가 바뀌면 다시 만든다(dotnet 시험 `SelfCheckFileTests`가 알린다).
- 앱: 시험 화면 맨 위 줄, 또는 `<앱> -batchmode -nographics -etherion-selfcheck <결과 파일>` → `PASS n/n` · `FAIL …`(종료 코드 0 · 1).

- 가져오기 설정은 `unity/Assets/Etherion/Editor/ImportRules.cs`(그림 Sprite · 밉맵 끔 · 카드 1024 / 그 밖 2048, 효과음 Vorbis 0.6 · 불러올 때 풀기, 음악 Vorbis 0.7 · 스트리밍). 처음 가져오기는 몇 분 걸린다.
- 효과음 `.ogg`는 Opus라 Unity가 못 읽어 `.mp3`를 옮긴다. 이름 속 점은 `__`로(`A1-01.atk` → `A1-01__atk.mp3`, `AudioLib.Sfx`가 같은 규칙으로 찾음). `.webp`(연출 그림)는 옮기지 않는다.
- 찾기: `ArtLib`(카드 그림 · 문장 · 틀 · UI 그림) · `AudioLib`(효과음 · 음악) · `Theme`(웹 색 변수 · 등급 · 깃발 · 원소 색 · 글꼴).

## 시험
```
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath unity \
  -runTests -testPlatform EditMode -testResults /tmp/editmode.xml
```
PlayMode(화면으로 한 판 · 성능, `Tests/PlayMode`)는 그림이 필요해 `-nographics` 없이 `-testPlatform PlayMode`로 돌린다(한 번에 10분쯤).
- `FullMatch_ThroughScreen_Completes(normal|hard)`: `Match.unity`에서 사람 쪽을 화면 입력 길(`PrepInput.Execute` · 멀리건 창 · 확인 창)로 자동으로 두어 결과 창까지, 오류 로그 없이. 속도 ×3, 어려움은 굴림 2번.
- `Perf_HardAiThinking_NoLongFrame`: 어려움(굴림 10번)이 생각하는 동안 프레임이 50ms를 넘지 않는다. 폰 60fps 측정은 기기에서.

## 빌드
```
python3 tools/unity/build.py android|mac|ios|ios-sim|windows|all [--zip]
```
| 대상 | 결과 | 확인 |
|---|---|---|
| android | `unity/Builds/Android/ETHERION-unitytest-<해시>.apk` (IL2CPP · ARM64 · API 24+) | 폰에 깔아 화면의 자체 검사 줄 · `tools/android/emulator.sh` |
| mac | `unity/Builds/Mac/ETHERION.app` (IL2CPP · 유니버설) | 빌드 뒤 자동 자체 검사, PASS가 아니면 실패 |
| ios | `unity/Builds/iOS/Xcode` (기기 SDK) | 서명 · 스토어는 7단계 |
| ios-sim | `unity/Builds/iOS-Sim/dd/Build/Products/Release-iphonesimulator/ETHERION.app` | 시뮬레이터에 깔아 화면으로 |
| windows | `unity/Builds/Windows/ETHERION.exe` (Mono · x86_64) | 윈도우 기계에서 한 번 켜 본다 |

출시는 PC(윈도우 · 맥) + 안드로이드, 애플(iOS · App Store · 맥 공증)은 나중(2026-12-05). 출시 빌드는 `build.py release …` — `docs/unity/RELEASE.md`.
- 맥: Unity Hub에 `mac-il2cpp` 모듈이 있어야 한다(위 "준비" 3). `python3 tools/unity/build.py mac` → 유니버설(Apple Silicon + Intel) `.app`을 짓고 바로 `-etherion-selfcheck`로 자체 검사, PASS가 아니면 실패. 서명 없이 지은 앱은 처음 켤 때 Finder에서 오른쪽 클릭 → 열기.
- iOS: `ios` 모듈 + Xcode. `build.py ios`는 기기용 Xcode 프로젝트만 내보낸다(서명 · 스토어는 나중에), `build.py ios-sim`은 시뮬레이터 앱까지.

위 시험 빌드의 앱 ID는 `com.etherion.unitytest`라 지금 앱(`com.etherion.game`) 옆에 따로 깔린다(출시 빌드는 `com.etherion.game` — 덮어 깔림). 버전은 시험 · 출시 모두 `unity/release.json`, 아이콘은 `Assets/Etherion/Icon/AppIcon.png`(desktop/icon.png). 빌드 기록은 `unity/Builds/logs/`.

## 메뉴 값 · 읽을거리 내보내기 (6단계)
```
node tools/unity/export_meta.js      # 상점 · 확률 · 수첩 · 교역 · 합성 값 → Resources/shopmeta.json
node tools/unity/export_read.js      # 매뉴얼 · 룰북 · 연대기 · 카일란 지도 · 튜토리얼(장 목록 · 둘러보기 · 전투 배우기 · 1분 만에 알기) 글(웹이 그리는 HTML 그대로) → Resources/reading.json
node tools/unity/export_i18n.js      # 말 바꾸기 사전(js/i18n 용어집 · 화면 글 · Unity 보충 · 카드 번역) → Resources/i18n/<en|ja|zh>.json (7단계)
```
셋 다 `--check`로 지금 파일과 견준다(EditMode `ShopTests` · `BookTests` · `LangTests`). `tools/unity/i18n_web.js <말>`은 웹 번역기(js/i18n.js)를 node로 돌려 Unity `Lang`과 견주는 시험 도우미. Unity에만 있는 화면 글의 번역은 `tools/unity/i18n_unity.js`(손으로 씀 — `{ "한국어": [en, ja, zh] }`, 웹 사전에 같은 열쇠가 있으면 웹 것)에 더하고 export_i18n을 다시 돌린다; 못 바꾼 글 찾기는 `Gallery.CaptureMiss -etherionOut <폴더>` → `<폴더>/left.json`. export_read는 룰북을 말마다 웹 번역기로 다시 그려 `Resources/i18n/rulebook_<말>.json`도 만든다. js 글 · 상수를 바꾸면 다시 돌려 커밋한다.

## 데이터 묶음 · 최소 앱 버전 (7단계 Task 2)
- 묶음 = `unity/Packages/com.etherion.core/Data` 전부(sync.py가 앱에 넣는 `etherion-data.json`과 같은 글). 데이터 버전 = 그 글의 SHA-256 앞 16자리.
- 최소 앱 버전 = `Data/app.json`의 `minApp`. 새 능력 키 · 마법 op · 연출처럼 **코드가 필요한** 바뀜을 넣을 때 올리고, 앱 버전(PlayerSettings `bundleVersion`)도 그 이상으로 올려 새 앱을 낸다.
- 서버(`server/databundle.js`)는 켤 때 묶음을 읽어 `/api/hello`의 `data { v, minApp, size, update? }`로 알리고 `/api/data?v=<버전>`으로 내려준다(최근 8벌은 `server/data/bundles/`). `config.json`의 `updateUrl`이 있으면 업데이트 안내의 "내려받기" 단추가 그리로 간다.
- 앱은 모든 요청에 `X-Etherion-App` · `X-Etherion-Data` 머리글을 붙인다. 옛 앱 · 옛 데이터면 서버가 검산 판 시작(matchStart) · 방(만들기 · 입장 · 준비 · 시작)을 거절한다. 웹(머리글 없음)은 그대로.
- 앱(`Net/DataSync.cs`)은 hello 뒤 버전이 다르면 묶음을 받아 확인(버전 · 최소 앱 · 읽힘)하고 기기(`persistentDataPath/data/current.json`)에 둔 뒤, 타이틀 뒤 · 대기실 · 판에서 돌아올 때 바꾸고 장면을 다시 읽는다. 이어 두던 판은 데이터 버전이 다르면 버린다.
- Core Data를 고치면: `python3 tools/unity/sync.py`(앱에 든 묶음) → 서버 다시 켜기. 시험 `node tools/databundle/test.js` · EditMode `DataSyncTests`.

