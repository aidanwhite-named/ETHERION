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

앱 ID는 시험용 `com.etherion.unitytest`라 지금 앱(`com.etherion.game`) 옆에 따로 깔린다. 빌드 기록은 `unity/Builds/logs/`.
