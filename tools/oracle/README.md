# 기록기 (oracle)

Unity 이전의 **정답지**를 만드는 도구. 기준 커밋 `b7deed93`의 JS(`js/`)를 Node에서 화면 없이 그대로 돌려,
C# `Etherion.Core`가 읽을 카드 데이터 JSON을 뽑는다(다음 단계에서 정답 묶음 기록도 여기에 더한다).
`js/` · `server/`는 읽기만 한다.

## 명령

```
node tools/oracle/export.js [--out <폴더>]   # 카드 데이터 내보내기 (기본 unity/Packages/com.etherion.core/Data/)
node tools/oracle/test.js export             # 시험 → "export: all ok"
```

- 기준 커밋은 `load.js`의 `BASELINE`(`b7deed93`) 하나뿐이다. `export.js`는 작업 폴더의 `js/` · `index.html`이 기준 커밋과 다르면(`git diff --quiet b7deed93 -- js index.html`) 돌지 않는다.
- 시험(`test.js export`)은 커밋한 `Data/`가 지금 JS로 내보낸 것과 같은지 본다.
- **이 내보내기와 "지금 JS와 같은가" 검사는 Unity 이전 뒤 `Data/`를 처음 손으로 고치기 전까지만 뜻이 있다.** 그 뒤에는 `Data/`가 원본이고 JS는 옛 기록이다 — 다시 내보내면 손으로 고친 것을 지우므로 내보내기를 멈추고 이 검사를 끈다.

## 파일

- `load.js` — `loadRules({ wording = true } = {})` → vm 문맥(`ev(src)` · `seed(n)` · `playHeadless(cfg)` · `getG()`).
  DOM 대역 · `Math.random` 시드 교체 · `game.js`를 "화면" 절 앞에서 자르기는 `tools/balance/harness.js`와 같다.
  - `wording: true`(기본) — 브라우저 그대로: `index.html`의 `js/data.js` ~ `js/grades.js` 차례, 그다음 `engine.js` · `game.js` · `aihard.js` · `aideck.js`.
  - `wording: false` — 서버 검산 규칙 그대로: `harness.js`의 파일 목록(briefs · wording · lore · grades · aideck 없음). 시험이 harness.js가 실제로 읽는 목록과 견준다.
  - `STATGUIDE_OFF`는 보지 않는다(statguide.js는 늘 읽는다).
  - `trackGlobals: true`면 데이터 파일마다 새로 생긴 전역 이름을 적어 둔다(`dataGlobals(ctx)`, V8 inspector로 `const` 전역까지 센다).
- `export.js` — 브라우저 차례로 다 읽은 마지막 결과를 쓴다.
- `test.js` — `node tools/oracle/test.js <이름>`. 묶음은 파일 끝 `SUITES`에 더한다.

## Data/ (사람이 고치는 원본이 된다)

| 파일 | 내용 |
|---|---|
| `manifest.json` | `baseline` · `activeCount`(CARD_LIST) · `totalCount`(CARDS) · `groups` · `functions`(데이터 파일이 만든 함수 = 옮길 코드 목록) · `skipped`(데이터가 아니어서 쓰지 않은 전역과 까닭) · `chainOnly`(덮어쓰기 사슬에서만 쓰여 값을 쓰지 않은 전역 이름, 정렬) |
| `rules.json` | `RULES` |
| `cards/<깃발>.json` · `cards/_misc.json` | 카드 id → 카드, `CARDS` 차례. `_misc`는 토큰(`tok`)과 깃발 없는 카드. 카드마다 `active`(CARD_LIST 안이면 true) |
| `decks.json` | `{STARTER_DECKS, HARD_DECKS}`, 덱은 `[[id, n], …]`(JS 열쇠 차례) |
| `keywords.json` | `ITEM_KW` · `ITEM_KW_SHORT` · `SPELL_KW` · `SPELL_BRIEF` · `UNIQUE_ABIL` · `RARE_AURA` · `ABIL_WHEN` · `ON_EQUIP_KW` |
| `tables.json` | 데이터 파일이 만든 전역 중 함수가 아니고 위에 들지 않은 것 가운데 **옮길 코드가 이름으로 부르는 것**(파일 · 선언 차례) |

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
- 값이 `undefined`인 속성은 JSON처럼 빠진다(지금은 마법 카드의 `e` · `eA` · `eB`).
- 그 밖에 JSON으로 옮길 수 없는 값(함수 · Map · Set · 순환 · NaN …)을 만나면 내보내기가 멈춘다. 이름으로 정해 둔 예외만 `export.js`의 `SPLIT`(함수 칸은 `functions`에 `이름.칸`으로 · 나머지는 tables) · `SKIP`(→ `manifest.skipped`)에 있다.
