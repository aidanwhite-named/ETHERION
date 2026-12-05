# 웹판과 견준 화면 확인표 (Unity 6단계 Task 13)

웹 화면(`js/` show 함수 · 판 위 단추)을 한 줄씩 Unity판과 맞대어 본다. 기준은 b7deed93의 웹판.
✅ 같음 · △ 일부러 다름(QUIRKS "의도한 차이" 또는 아래 까닭) · ✗ 아직 없음.
그림은 `docs/unity/shots/`(갤러리 `Etherion.EditorTools.Gallery.Capture*`).

## 처음 · 계정

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| showTitle · portal.js 입장 연출 | `TitleScreen` | △ | 그림이 로고를 담아 부제 · Begin만, 입장은 초점으로 다가가는 0.9초(불 붙는 고리 · 소용돌이 캔버스 연출은 없음) · `menu-title.jpg` |
| showLogin 로그인 · 메일 코드 · 새 모험가(동의 · 깃발 셋) | `LoginScreen` · `LoginFlow` · `FactionPicks` | ✅ | 필멸자(손님) 단추는 웹처럼 없음 · 서버 닿지 않음 → 연습 대전만 · `login-*.jpg` |
| 친구 초대(가입 표의 초대 · 체험 덱) | `LoginScreen` 초대 칸 · `DeckEditor` 덱 코드 창 초대 코드 · `LobbyScreen` 체험 띠 · `TrialPanel` · `RoomScreen` 체험 깃발 | ✅ | 가입 결과 글에 체험 덱 안내 · 컴퓨터와 대전 / 온라인 대전(방 깃발 "체험") 모두. `menu_lobby_trial.jpg` · `menu_trial_cards.jpg` · `menu_editor_invite.jpg` · `menu_rooms_trial.jpg` |
| showSettings(판 밖) 속도 · 연출 · 소리 · 관리자 턴 시간 · 서버 봇 · 계정 관리 | `SettingsPanel`(위 띠 "설정") | ✅ | `menu-settings*.jpg` · `menu-account.jpg` |
| showSettings 말 바꾸기(i18n — English · 日本語 · 简体中文) | `Lang` · 설정 창 언어 | ○ | 7단계 Task 1 — 웹 사전 그대로(웹과 다름 0) + Unity에만 있는 화면 글 보충 사전(`tools/unity/i18n_unity.js`) · 룰북은 웹 번역기로 그린 본문. 남은 한국어: 사람 글(이름 · 채팅 · 방 제목 · 공지) · 서버 알림 · 확률 창(웹도 한국어) |

## 대기실 · 위 띠

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| showLobby 덱 보관함 9 · 고른 덱 판(구성 · 전적 · 퀘스트) · 출정 | `LobbyScreen` · `LobbyData` | ✅ | `menu-lobby*.jpg` |
| 공지 · 채팅(lobbychat.js) | `LobbyChat` | ✅ | 관리자 공지 고치기는 보관소 |
| 컴퓨터와 대전 창(난이도 · 상대) | `AiSetupPanel` | ✅ | |
| 원정 계속(하던 원정만) | `ExpeditionScreen` | ✅ | 새 원정은 웹처럼 열지 않음 · `menu-exp*.jpg` |
| 순례(pilgrim.js) | — | △ | PILGRIM.open이 꺼져 웹도 단추가 없음 |
| 위 띠: 대기실 · 상점 · 교역소 · 퀘스트 · 튜토리얼 · 보관소 · 지도 · 연대기 · 소리 · 설정 · 조각 · 이름표 · 나가기 | `TopBar` | ✅ | |
| 소리 창(배경음 · 효과음 · 음량) | `SoundPanel` | ✅ | `menu-sound.jpg` |

## 카드 · 상점 · 합성 · 교역

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| showEditor 덱 조정실(거르기 · 끌어 넣기 · 초안 · 저장 · 덱 코드 · 점수) | `DeckEditor` · `DeckEdit` | ✅ | `menu-editor*.jpg` |
| showShop 상점 나무 · 사기 · 팔기 · 재고 · 크게 보기 | `ShopScreen` · `ShopData` | ✅ | `menu-shop*.jpg` |
| 확률 공개(odds.js) | `OddsPanel` | ✅ | |
| 관리자 상점(상태 칩 · 일괄 · 설정 창 · 재고 채우기) | `ShopScreen` 관리자 줄 · `ShopAdminPanel` | ✅ | `menu-shop-admin*.jpg` |
| 합성소 · 강화(upgrade-ui.js · fusion.js) | `ForgeScreen` · `ForgeData` | ✅ | `menu-forge*.jpg` |
| showTrade 게시판 · 경매 · 실시간 교역 | `TradeScreen` · `TradeLive` · `TradeData` | ✅ | `menu-trade*.jpg` |
| showCardModal 카드 크게 보기 | 화면마다 크게 보기 창 | ✅ | |

## 수첩 · 읽을거리

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| showJournal 퀘스트 · 업적 · 칭호 · 도감 · 등급 · 다시보기 | `JournalScreen` · `JournalData` | ✅ | `menu-journal*.jpg` |
| 다시보기 재생 · 속도 · 라운드 고르기(replays.js) | `MatchScreen.PlayReplay` · `ReplayBar` | ✅ | `menu-replay-bar.jpg` · `match-replay-round.jpg` |
| 매뉴얼 · 룰북 · 연대기 | `BookScreen` | ✅ | `menu-book-*.jpg` |
| 카일란 대륙 전도 · 여덟 번째 자리 | `MapScreen` | ✅ | `menu-map*.jpg` |
| 튜토리얼 · 1분 만에 알기(intro.js) · 대기실 둘러보기 · 전투 배우기 · 연습 대전 | `TutorialScreen` | ✅ | `menu-tut*.jpg` |

## 온라인

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| showRooms 방 목록 · 빠른 입장 · 방 만들기(비밀번호 · 깃발 비공개) | `RoomScreen` · `RoomClient` | ✅ | `menu-rooms*.jpg` |
| showRoom 두 자리 · 준비 · 내보내기 · 방 채팅 · 시작 | `RoomScreen` | ✅ | `menu-room.jpg` |
| 서버 판(멀리건 · 행동 · 코인 · 자리 비움 · 다시 붙기) | `OnlineSession` · `OnlineView` · `OnlineCombat` · `OnlineCoins` | ✅ | 시험 `OnlineTests` · PlayMode `OnlineMatchTests`(두 기기 끝까지) |

## 판 화면

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| 전장 · 핸드 · 덱 · 생명 · 소각장 · 결정 구슬 · 가운데 띠 | `BoardView` | ✅ | `task6-board-*.png` |
| 준비 입력(누르기 · 끌기 · 결정화 · 소각 · 셔플 · 준비 완료 · 턴 시계) | `PrepInput` | ✅ | |
| 멀리건 · 코인 다시 던지기 · 전투 연출 · 마법 연출 | `FlowPanels` · `CoinFlow` · `CombatPlayer` · 연출 | ✅ | |
| 첫 판 안내 · 처음 안내 · 결정화 손짓 | `FirstGuide` | ✅ | `match-guide-*.jpg` |
| showResult 결과 · 서버 보상 줄 | `ResultPanel` · `MatchRewards` | ✅ | |
| 도구 칸: 연출 속도 · 나가기 | `BoardView` 도구 칸 | ✅ | 웹처럼 셔플 · 규칙 · 이모티콘 · 속도 · 설정 · 나가기. 연출 단계는 설정 창 · F 키(Unity가 4단계에 둔 단추는 자리가 없어 뺌) |
| 도구 칸: 규칙(showRules 전투 규칙 요약) | `RulesPanel` | ✅ | 글은 export_meta.js가 game.js에서(숫자는 게임 상수) · `match-rules.jpg` |
| 도구 칸: 이모티콘(emote.js — 고르는 판 · 내 깃발 말풍선 · 온라인이면 상대에게) | `EmoteBox` · `OnlineSession.SendEmote` · `Emote` | ✅ | 그림은 sync.py가 webp → PNG · 2.5초 쉼 · 2.8초 · 상대 것 1초 거름 · `match-emote-*.jpg` |
| 도구 칸: 설정 | `SettingsPanel`(판 위에서 열림) | ✅ | |
| 도구 칸: 소리 단추 둘(배경음 · 효과음) | M · N 키 · 설정 창 | △ | 도구 칸에 자리가 없어 웹 폰처럼 설정 창으로(소리 단계가 설정 창에 있음) |
| 전장의 작은 게임(놀이 상자 · 문양 맞추기 · 결정 키우기) | `ArcadeBox` | △ | 서버 판 번호가 있는 판에만(QUIRKS) · `match-arcade-*.jpg` |
| 개발용 전투 로그(battlelog.js) | — | △ | 개발 도구 — 옮기지 않음 |

## 관리자

| 웹 | Unity | 상태 | 비고 · 그림 |
|---|---|---|---|
| showAdmin 단체 · 모험가 관리 · 공지 | `VaultScreen` | ✅ | `menu-vault*.jpg` |

## 남은 것(✗)

- 말 바꾸기(i18n) — 7단계 Task 1에서 마침(`docs/superpowers/plans/2026-12-05-unity-finish.md`). 확률 창(js/odds.js 글)은 웹 사전에도 없어 웹처럼 한국어.

## 확인한 것

- 두 기기 온라인 끝까지(로컬 서버): EditMode `OnlineTests`(서버 판 · 방 화면) · PlayMode `OnlineMatchTests`(로그인 → 방 → 판 화면 끝까지 → 방으로).
- 빌드: `python3 tools/unity/build.py mac` → `unity/Builds/Mac/ETHERION.app` · 자체 검사 PASS 36/36. `build.py windows` → `unity/Builds/Windows/ETHERION.exe`.
