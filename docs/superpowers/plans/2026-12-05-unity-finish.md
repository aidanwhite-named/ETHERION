# Unity 이전 7단계 — 마무리 · 전환 계획

설계: `docs/superpowers/specs/2026-12-02-unity-migration-design.md` 8장 7 · 6.6. 앞 단계: `2026-12-04-unity-menus-online.md`(6단계 — 남은 ✗는 말 바꾸기뿐이었음).
끝났다는 것(8장): **세 곳에 출시 · 옛 코드 없음.**

## 지킬 것
- 규칙 · 결과는 그대로. Core 규칙 · `js/` · `server/`는 고치지 않는다(전환 날까지 기준 `b7deed93`).
- PC(맥 · 윈도우)가 먼저, 안드로이드 · iOS는 나중(사용자 결정 2026-12-04).
- Task마다 로컬 커밋(push는 묻기).
- 사용자만 할 수 있는 일(서명 열쇠 · Apple 개발자 계정 · 스토어 심사 제출 · 운영 서버 바꾸기 · JS 지우기)은 짓는 사람이 하지 않고 준비만 한다.

## Task
1. **말 바꾸기(i18n)** — 웹 js/i18n.js를 그대로 옮김: 사전은 웹 파일에서 내보냄 · 화면에 그리기 직전에만 바꿈 · 설정 창 "언어" · 일본어 · 중국어 기기 글꼴. 그다음 Unity에만 있는 화면 글의 보충 사전.
2. **데이터 묶음 내려주기 · 최소 앱 버전**(6.6) — 데이터 버전 = 내용 해시, 서버가 내려주는 카드 데이터 · 최소 앱 버전 검사, 검산은 판 시작 때의 데이터 버전으로.
3. **출시 빌드 준비** — 앱 ID · 버전 · 아이콘 · 맥 서명 · 공증 길(열쇠는 사용자), 윈도우 설치 묶음, 직접 내려받기 안내.
4. **폰 화면** — 안드로이드 · iOS(나중, PC 다음).
5. **전환** — 서버 바꾸기 → 옛 클라이언트 안내 → JS 지움 · `AGENTS.md` 다시 씀(사용자가 정한 날에).

## 시험
- EditMode: 말 바꾸기는 같은 글을 웹 번역기(`tools/unity/i18n_web.js` — js/i18n.js를 node로)와 Unity `Lang`에 넣어 결과가 한 글자도 다르지 않음(세 말 · Unity 코드의 한글 글 조각 전부 + 카드 글 + 사전 열쇠를 바꾼 꼴).
- 그림: `Gallery.CaptureLang`(en · ja · zh 하위 폴더).

> **실제 진행 Task 1 (1) (2026-12-05)**: `tools/unity/export_i18n.js` — js/i18n의 용어집 · 화면 글 · 카드 번역을 `Resources/i18n/<말>.json`으로(exact = TERM → KW → 화면 글 → 카드, 웹 init · initCards 차례 · 「」 열쇠는 “” 꼴도, 자리표시 열쇠 pat · 마법 짧은 문구 brief, `--check`). `Scripts/Boot/Lang.cs` — 웹 tr · trPiece · trPattern · splitTry를 그대로 옮김(.NET 정규식: `\A` · `\z` · 숫자 [0-9] · 그림 글자는 갈래로, 정렬은 안정 정렬) + Unity에서 “카드 이름” 꼴도 받음. 글 조각마다 TMP 글 전처리기(`ITextPreprocessor`)를 붙여(`Ui.Text` · `Gfx.Text` · `CardView` 세 곳에서 `Lang.Attach`) 그리기 직전에 서식 꼬리표 사이 글만 바꾼다 — 코드가 읽는 `t.text`는 한국어 그대로. `GetPreferredValues(글)`은 전처리기를 거치지 않아 `Pref` 확장으로 번역된 글을 잰다. 바꾸지 않는 글: 글 칸(입력) · 대기실 · 방 채팅(`Lang.Raw` — 빈 `<noparse></noparse>` 표) · 연대기 · 카일란 지도(`NoLangArea`, 웹 data-i18n-skip). 단추 글은 넘치면 60%까지 줄임(`Lang.Fit`). 마법 짧은 문구는 카드 ID 번역(대상 칩 색은 한국어 줄에서 — 웹 tones). 글꼴: 일본어 · 중국어는 기기의 그 말 글꼴(웹 css/i18n.css 차례 — 맥 Hiragino Mincho ProN · Songti SC, 윈도우 Yu Mincho · SimSun …)을 본문 · 카드 이름 자리에, 한글은 함렛으로 이어 그림. 설정 창 맨 위 "언어"(말 이름은 그 말 그대로) → 저장 · 글꼴 표 비움 · 장면 다시 읽기 · 타이틀 건너뜀(`MenuHost.SkipTitle`), 판 위에서는 "대전이 끝난 뒤에…"(웹과 같음). 겸사겸사 카드 크게 보기의 `{spread}`(점화 · 화염 갑주 번짐 글 — js/cards.js burnSpreadText)가 채워지지 않던 것을 채움. 시험 EditMode `LangTests` 8(사전 = js · 세 말 6210개 글이 웹과 다름 0 · 서식 · Raw · “” · 전처리기 · 글 칸 · 짧은 문구 · 기기 글꼴). EditMode 172/172. 남은 것: Unity 코드에만 있는 화면 글(조각 약 640 — 이어 붙이는 글은 자리표시 열쇠로)의 보충 사전.

> **실제 진행 Task 1 (2) (2026-12-05)**: Unity에만 있는 화면 글의 보충 사전 `tools/unity/i18n_unity.js`(446개 — 위 띠 · 대기실 · 설정 · 판 · 상점 · 대장간 · 일지 · 덱 조정실 · 로그인 · 방 · 원정 · 거래 · 책 · 튜토리얼, 이어 붙이는 글은 자리표시 열쇠) + `i18n_extra.js`(단체 기본 덱 이름 "<단체> 덱"을 용어집 이름으로). export_i18n은 웹 화면 글 뒤 · 카드 앞에 얹고(웹에 같은 열쇠가 있으면 웹 것), i18n_web도 같은 보충을 웹 사전에 얹어 견준다 — 세 말 6329개 글 다름 0. 룰북은 웹이 값을 채우기 전 줄을 통째로 번역하므로(rbFill) export_read가 말마다 웹 번역기를 켜고 다시 그려 `Resources/i18n/rulebook_<말>.json` → `Reading.Book("rulebook")`이 말이 켜져 있으면 그걸 줌. 연대기 · 카일란 지도는 `NoLangArea`(갈래 아래 글 그대로 — 연대기는 책 종류에 따라 켬). 고친 것: 장면을 바꾸면 런타임에 만든 일본어 · 중국어 글꼴 자산이 지워져(UnloadUnusedAssets) 글이 네모로 나오던 것 — 글꼴 자산을 `DontUnloadUnusedAsset`으로 지키고, 지워졌으면 다시 만듦(말을 바꾸면 지킴을 뗌). 카드 크게 보기의 능력 이름 · 설명을 따로 번역. 못 찾은 글 모으기 `Gallery.CaptureMiss`(en으로 모든 화면 → left.json). 남은 한국어(뜻대로): 사람 글(이름 · 채팅 · 방 제목 · 거래 한마디 · 공지) · 서버가 만든 거래 알림 · 확률 창(js/odds.js — 웹 사전에도 없어 웹도 한국어). 시험 `LangTests` 9 · EditMode 173/173.

> **실제 진행 Task 2 (2026-12-05 — 사용자가 `server/` 고치기를 허락)**: 서버 `server/databundle.js` — Core Data 폴더를 sync.py와 한 글자도 같은 묶음 글로(데이터 버전 = SHA-256 앞 16자리), 최소 앱 버전은 묶음 안 `app.json` minApp(지금 0.1.0). `/api/hello`에 `data { v, minApp, size, update? }`(update = config `updateUrl`) · `GET /api/data?v=`(gzip · 버전이 있으면 오래 캐시 · 없는 버전 404) · 최근 8벌을 `server/data/bundles/`에. 앱은 모든 요청에 `X-Etherion-App` · `X-Etherion-Data` 머리글(`ClientStamp`) — 옛 앱 · 옛 데이터면 서버가 matchStart · 방 만들기 · 입장 · 준비 · 시작을 거절(stale · update 표), 웹은 머리글이 없어 그대로. Unity `DataBundle` — 기기에 둔 묶음을 먼저(Play일 때 · 망가졌거나 새 앱이 필요하면 앱에 든 것), `Store`(버전 · 최소 앱 · GameData 읽힘 확인 → 기기에 씀) · `ApplyPending`. `Net/DataSync` — hello 뒤 확인 · 받기, 거절 표를 받으면 다시 확인. `MenuHost` — 타이틀 뒤 · 서버에 붙은 뒤 · 판에서 돌아올 때 · 대기실에서 받았을 때 바꾸고 장면을 다시 읽음("새 카드 데이터를 받았습니다."), 옛 앱이면 업데이트 안내(내려받기 주소가 있으면 단추). 이어 두던 판은 시작 때의 데이터 버전(`ResumeData.dv`)과 다르면 버림. **남은 한계**: 지금 서버(Node)는 검산을 서버의 지금 JS 규칙으로만 한다 — 판 도중 데이터가 바뀌면 그 판 검산이 어긋날 수 있다(판 시작은 지금 데이터만 받으므로 드묾). "판을 시작한 때의 데이터 버전으로 검산"은 Core가 GameData를 인자로 받으니 C# 서버(다른 갈래 `claude/unity-server-207043`)에서 보관한 묶음으로 하면 된다. 시험: `node tools/databundle/test.js` 23 · EditMode `DataSyncTests` 4(버전 셈 = 서버 · 넣기 거절 셋 · 기기 묶음 먼저 · 망가지면 앱 것 · 내려받기 · 다시 받지 않음 · 깨진 내려받기 · 업데이트 · 진짜 로컬 서버 머리글 · 옛 데이터 거절).

> **실제 진행 Task 3 (2026-12-05)**: 사용자 결정 — 출시는 윈도우 · 맥(직접 내려받기, 서명 · 공증 없음) · 안드로이드, 애플은 나중. 순서는 시험 빌드를 사용자가 해 보고 고칠 것을 말하는 동안 포장을 준비하고, 고친 뒤 출시 빌드. 포장: `unity/release.json`(버전 4.0.0 → 안드로이드 versionCode 40000 — 웹 APK v3.x 위로 덮어 깔림, 앱 ID com.etherion.game) · Builder `-etherionRelease`(앱 ID · 서명 열쇠 ETHERION_KEYSTORE(_PASS) 필수 · `-etherionAab`) · 아이콘(desktop/icon.png → `Assets/Etherion/Icon/AppIcon.png`, PC · 안드로이드 옛 꼴 · 둥근) · `tools/unity/android_keystore.py`(지금 앱의 JSON 서명 열쇠 → PKCS12 열쇠 파일, 암호는 묻고 저장하지 않음 — 인증서 지문이 android/apk의 APK와 같음을 확인) · `build.py release android|aab|mac|windows|pc|all`(서버 주소 늘 · 커밋 안 한 바뀜이면 멈춤 · `Builds/Release/<버전>/` + SHA256SUMS) · `tools/unity/windows_installer.iss`(윈도우에서 Inno Setup) · 안내 `docs/unity/RELEASE.md`. 사용자 몫: 열쇠 파일 암호 · Play 개발자 계정 · 심사 · 내려받기 쪽에 올리기 · (선택) 윈도우 코드 서명 인증서.

