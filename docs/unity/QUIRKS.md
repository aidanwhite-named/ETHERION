# JS 이상 동작 기록 (QUIRKS)

JS 규칙을 C# Core로 옮기다 발견한, 이상해 보이지만 **JS 그대로 옮긴** 동작을 적는다. JS 정답지와 같은 결과를 내는 것이 우선이라 고치지 않는다.

| JS 파일:줄 | 무엇이 | 왜 이상한지 | 옮긴 Task |
|---|---|---|---|
| js/engine.js:1689 · 1838 | `a2Holy` · `mrWet`가 `C(u).g === "A2"`(`"G3"`) 또는 카드 id 꼴 `/(^\|-)A2(-\|$)/`로 천족 · 인어 유닛을 가린다 | 카드 객체에는 `.g`가 없다(raw 데이터의 `g`는 `group`이 됨) — 앞 조건은 늘 거짓이고 id 꼴만 쓴다. 지금은 A2 62장 · G3 61장 모두 id 꼴과 `group`이 맞는다. C#은 `group`이 아니라 id 꼴 그대로 옮긴다 | Task 3에서 발견(아직 옮기지 않음) |
| js/data.js 외 카드 데이터 파일들(`CARD_LIST` 만드는 자리) | `CARD_LIST`의 차례가 파일을 읽는 차례의 전역 끼워 넣기(여러 파일이 깃발을 번갈아 더함)이다 | Task 2 내보내기가 깃발별 파일(`cards/<깃발>.json` → `_misc.json`)로 나눠 그 끼워 넣기 차례를 잃는다. C# `CARD_LIST`는 `manifest.groups` 차례의 깃발 파일들 → `_misc`, 파일 안 차례 그대로(`active:true`만)이고 `CARDS`도 같은 차례다. 옮길 코드는 `CARD_LIST`를 깃발로 거른 모양으로만 쓰므로 깃발 안 차례(= 파일 차례)만 JS와 같으면 된다. `tools/oracle/test.js export`가 깃발마다 JS의 `CARD_LIST.filter(group===g)` 차례가 파일의 active 차례와 같은지 지킨다 | Task 5 |
| js/data.js 외(카드 `ops` · `area` 객체) | op · area 하위 객체 52개가 카드 정의끼리 같은 객체다(예: `CS-B2.ops[0]`와 `CS-B1.ops[0]`) | JSON으로 내보내면 복사본이 된다. Task 2 검토에서 engine.js가 op · area 객체에 쓰는 곳이 없음을 확인했으므로 판 진행은 같다. C#은 읽어 들인 정의를 읽기 전용으로만 다룬다(고치는 코드를 쓰지 않는다) | Task 5 |
