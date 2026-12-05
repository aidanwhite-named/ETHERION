# ETHERION Unity판 출시 포장 (7단계 Task 3)

지금 출시하는 곳: **윈도우 · 맥(직접 내려받기) · 안드로이드(APK 직접 내려받기 · Play 스토어)**. 아이폰 · 아이패드(App Store)는 나중에(사용자 결정 2026-12-05 — 애플 계정이 생기면).

## 한 번 준비 (사용자)
1. **안드로이드 서명 열쇠 파일** — 지금 앱(`com.etherion.game`)과 같은 열쇠여야 폰에 깔린 앱 위로 덮어 깔린다.
   ```bash
   python3 tools/unity/android_keystore.py
   ```
   암호를 두 번 묻는다(어디에도 저장하지 않음 — 잊지 말 것). 결과 `android/signing/etherion-release.keystore`(git에 넣지 않음, `etherion-key.json`과 함께 따로 백업).
   끝에 나오는 인증서 SHA-256이 폰에 깔린 앱의 서명과 같아야 한다. 이 맥의 열쇠는 `57:95:56:F8:…:98:98:13`(android/apk의 APK들과 같음).
   폰에 깐 앱을 윈도우 PC에서 만들었다면 그 PC의 `android/signing/etherion-key.json`을 이 맥에 옮긴 뒤 만든다(android/README.md "서명 열쇠").
2. (선택) 서버 `config.json`에 `"updateUrl": "https://…내려받기 쪽"` — 옛 앱에 뜨는 "새 버전의 앱이 필요합니다" 창의 [내려받기] 단추가 그리로 간다.

## 출시 빌드 (맥에서)
```bash
ETHERION_KEYSTORE_PASS='열쇠 파일 암호' python3 tools/unity/build.py release all
```
- `release pc`(윈도우 + 맥) · `release android`(APK) · `release aab`(Play 스토어용) · `release windows` · `release mac`도 된다.
- 앱 ID · 버전은 `unity/release.json`(지금 `4.0.0`, 안드로이드 versionCode 40000 — 웹 APK v3.x(3xxxx) 위로 덮어 깔림). 새로 낼 때마다 version을 올린다.
- 서버 주소(`tools/desktop/server.txt`)를 늘 넣는다. 커밋하지 않은 바뀜이 있으면 멈춘다.
- 결과 `unity/Builds/Release/<버전>/`: `ETHERION-<버전>-windows.zip` · `ETHERION-<버전>-mac.zip` · `ETHERION-<버전>.apk` · `ETHERION-<버전>.aab` · `SHA256SUMS.txt`.
- 맥 빌드는 짓고 바로 자체 검사(규칙 36판)를 돌려 PASS가 아니면 실패.

### 윈도우 설치 파일(선택)
zip 그대로 나눠도 된다(풀고 ETHERION.exe). 설치 파일을 원하면 윈도우에서 Inno Setup 6으로 `tools/unity/windows_installer.iss`(머리 주석의 순서).

### 카드 데이터만 바꿀 때 — 앱을 다시 낼 필요 없음
`unity/Packages/com.etherion.core/Data`를 고치고 → `python3 tools/unity/sync.py` → 커밋 → 서버를 다시 켜면 앱이 켜질 때 새 데이터를 받는다(tools/unity/README.md "데이터 묶음"). 새 능력 · 연출처럼 **코드**가 필요하면 `Data/app.json`의 minApp과 `release.json` version을 올리고 새 앱을 낸다.

## 받는 사람 안내 (내려받기 쪽에 붙일 글)
- **윈도우**: zip을 풀고 `ETHERION.exe`. "Windows의 PC 보호" 창이 뜨면 **추가 정보 → 실행**(코드 서명 인증서가 없어 뜨는 경고).
- **맥**: zip을 풀고 `ETHERION.app`을 응용 프로그램 폴더로. 처음엔 **오른쪽 클릭 → 열기 → 열기**(애플 공증을 받지 않은 앱이라). 그래도 막히면 시스템 설정 → 개인정보 보호 및 보안 → "그래도 열기".
- **안드로이드**: APK를 폰에서 열어 설치. "출처를 알 수 없는 앱" 허용 · Play 프로텍트 경고는 "무시하고 설치". 지금 깐 ETHERION 위로 덮어 깔리고, 계정 · 카드는 서버에 있어 그대로.
- 계정은 웹 · 옛 앱과 같다(같은 서버). 로그인만 다시 하면 된다.

## 사용자만 할 수 있는 일
- 열쇠 파일 암호 정하기 · 열쇠 백업.
- Play 스토어: 개발자 계정 · 앱 등록 · Play 앱 서명에 지금 열쇠 올리기(`.aab`을 올림) · 심사 제출.
- 윈도우 코드 서명 인증서(경고를 없애려면 — 선택) · 내려받기 쪽(웹 페이지 · 드라이브 등)에 파일 올리기.
- App Store · 맥 공증은 애플 개발자 계정이 생긴 뒤.
