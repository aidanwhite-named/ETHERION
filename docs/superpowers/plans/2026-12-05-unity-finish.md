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

> **실제 진행 Task 1 (1) (2026-12-05)**: `tools/unity/export_i18n.js` — js/i18n의 용어집 · 화면 글 · 카드 번역을 `Resources/i18n/<말>.json`으로(exact = TERM → KW → 화면 글 → 카드, 웹 init · initCards 차례 · 「」 열쇠는 “” 꼴도, 자리표시 열쇠 pat · 마법 짧은 문구 brief, `--check`). `Scripts/Boot/Lang.cs` — 웹 tr · trPiece · trPattern · splitTry를 그대로 옮김(.NET 정규식: `\A` · `\z` · 숫자 [0-9] · 그림 글자는 갈래로, 정렬은 안정 정렬) + Unity에서 “카드 이름” 꼴도 받음. 글 조각마다 TMP 글 전처리기(`ITextPreprocessor`)를 붙여(`Ui.Text` · `Gfx.Text` · `CardView` 세 곳에서 `Lang.Attach`) 그리기 직전에 서식 꼬리표 사이 글만 바꾼다 — 코드가 읽는 `t.text`는 한국어 그대로. `GetPreferredValues(글)`은 전처리기를 거치지 않아 `Pref` 확장으로 번역된 글을 잰다. 바꾸지 않는 글: 글 칸(입력) · 대기실 · 방 채팅(`Lang.Raw` — 빈 `<noparse></noparse>` 표) · 연대기 · 카일란 지도(`HotPanel.NoLang`, 웹 data-i18n-skip). 단추 글은 넘치면 60%까지 줄임(`Lang.Fit`). 마법 짧은 문구는 카드 ID 번역(대상 칩 색은 한국어 줄에서 — 웹 tones). 글꼴: 일본어 · 중국어는 기기의 그 말 글꼴(웹 css/i18n.css 차례 — 맥 Hiragino Mincho ProN · Songti SC, 윈도우 Yu Mincho · SimSun …)을 본문 · 카드 이름 자리에, 한글은 함렛으로 이어 그림. 설정 창 맨 위 "언어"(말 이름은 그 말 그대로) → 저장 · 글꼴 표 비움 · 장면 다시 읽기 · 타이틀 건너뜀(`MenuHost.SkipTitle`), 판 위에서는 "대전이 끝난 뒤에…"(웹과 같음). 겸사겸사 카드 크게 보기의 `{spread}`(점화 · 화염 갑주 번짐 글 — js/cards.js burnSpreadText)가 채워지지 않던 것을 채움. 시험 EditMode `LangTests` 8(사전 = js · 세 말 6210개 글이 웹과 다름 0 · 서식 · Raw · “” · 전처리기 · 글 칸 · 짧은 문구 · 기기 글꼴). EditMode 172/172. 남은 것: Unity 코드에만 있는 화면 글(조각 약 640 — 이어 붙이는 글은 자리표시 열쇠로)의 보충 사전.
