# JS 이상 동작 기록 (QUIRKS)

JS 규칙을 C# Core로 옮기다 발견한, 이상해 보이지만 **JS 그대로 옮긴** 동작을 적는다. JS 정답지와 같은 결과를 내는 것이 우선이라 고치지 않는다.

| JS 파일:줄 | 무엇이 | 왜 이상한지 | 옮긴 Task |
|---|---|---|---|
| js/engine.js:1689 · 1838 | `a2Holy` · `mrWet`가 `C(u).g === "A2"`(`"G3"`) 또는 카드 id 꼴 `/(^\|-)A2(-\|$)/`로 천족 · 인어 유닛을 가린다 | 카드 객체에는 `.g`가 없다(raw 데이터의 `g`는 `group`이 됨) — 앞 조건은 늘 거짓이고 id 꼴만 쓴다. 지금은 A2 62장 · G3 61장 모두 id 꼴과 `group`이 맞는다. C#은 `group`이 아니라 id 꼴 그대로 옮긴다 | Task 3에서 발견(아직 옮기지 않음) |
| js/data.js 외 카드 데이터 파일들(`CARD_LIST` 만드는 자리) | `CARD_LIST`의 차례가 파일을 읽는 차례의 전역 끼워 넣기(여러 파일이 깃발을 번갈아 더함)이다 | Task 2 내보내기가 깃발별 파일(`cards/<깃발>.json` → `_misc.json`)로 나눠 그 끼워 넣기 차례를 잃는다. C# `CARD_LIST`는 `manifest.groups` 차례의 깃발 파일들 → `_misc`, 파일 안 차례 그대로(`active:true`만)이고 `CARDS`도 같은 차례다. 옮길 코드는 `CARD_LIST`를 깃발로 거른 모양으로만 쓰므로 깃발 안 차례(= 파일 차례)만 JS와 같으면 된다. `tools/oracle/test.js export`가 깃발마다 JS의 `CARD_LIST.filter(group===g)` 차례가 파일의 active 차례와 같은지 지킨다 | Task 5 |
| js/data.js 외(카드 `ops` · `area` 객체) | op · area 하위 객체 52개가 카드 정의끼리 같은 객체다(예: `CS-B2.ops[0]`와 `CS-B1.ops[0]`) | JSON으로 내보내면 복사본이 된다. Task 2 검토에서 engine.js가 op · area 객체에 쓰는 곳이 없음을 확인했으므로 판 진행은 같다. C#은 읽어 들인 정의를 읽기 전용으로만 다룬다(고치는 코드를 쓰지 않는다) | Task 5 |
| js/engine.js:56–69 (`itemKept` · `IM_KEPT`) | 장착 아이템에서 잘린 능력을 뺀 사본을 모듈 전역 `IM_KEPT`에 `it.id + "\|" + it.item.id` 열쇠로 한 번만 만들어 두는데, 만들 때는 `C(it)`(이번 턴 바뀐 모습 `t.look`을 따름)로 능력 칸을 센다 | 열쇠에는 `t.look`이 없어서, 모습이 바뀐 유닛이 먼저 셈을 하면 그 결과가 같은 카드 짝에 계속 남는다(브라우저 한 판 동안). C#은 캐시를 두지 않고 부를 때마다 센다 — 정답 기록기는 전투마다 새 맥락이라 같다. `t.look`을 거는 규칙(Task 12)이 옮겨지면 다시 볼 것 | Task 8 |
| js/engine.js:667 (`attackOne` [관통]) | `red = min(aA, Du.t.d)`를 빼고 `applyFloor` 한 뒤에도, 떠오르는 글자는 앞서 센 `red`로 "관통 ⛨−red"를 띄운다 | 방어에 표시(▲ · 🔒)가 있어 `applyFloor`가 방어를 되돌리면 실제로는 깎이지 않았는데 깎였다고 보인다([증폭] `ampHit` 419–428은 `applyFloor` 뒤의 실제 값을 띄운다). C#도 같은 글자를 띄운다 | Task 8 |
| js/engine.js:700 (`attackOne` 반격 조건) | 반격 조건에 `!Du.t.noCounter`가 있다 | `t.noCounter`를 거는 곳이 기준 커밋에 없다(주석: 환각이 쓰다가 뺐다) — 늘 참. C#은 `UnitTurn`에 그 열쇠가 없어 조건을 빼고 주석으로 남겼다(결과 같음) | Task 8 |
| js/engine.js:2023–2029 · 2087 (`gbBurns` · `gbBurnTick`) | 전투가 시작될 때마다 살아 있는 모든 유닛의 `keep`에 화상이 없어도 `burns = []` · `scorch = 0` · `scorchT = null`을 적는다(`uK`로 `keep`이 없으면 만든다) | 고블린 화상과 상관없는 유닛 상태에도 열쇠 셋이 생긴다(전투 뒤 상태 · 기록 그림에 보인다). C#도 똑같이 적는다(Task 8이 이 몫만 옮김) | Task 8 |
| js/engine.js:1177 (`SPELL_OPS.swapSt`) | `if (nv.d != null) nv.d = nv.d;` | 제 값을 제게 다시 넣는 줄이라 하는 일이 없다(바로 뒤 `nv.a = Math.max(0, nv.a)`와 짝을 맞추려던 흔적으로 보인다 — 방어는 음수로 남는다). C#은 그 줄을 주석으로만 남겼다(결과 같음) | Task 9 |
| js/engine.js:1403–1406 (`uLinkSplit` [강철 사슬]) | 사슬 유닛이 나눠 받는 몫을 `hurt`를 거치지 않고 `other.t.dmg += give`로 바로 깎고, 체력이 0 이하면 그 자리에서 쓰러뜨린다 | 그래서 사슬 유닛에게는 [불굴](`t.endure` — 체력 1로 버팀)이 통하지 않고, 쓰러져도 `t.killer`가 없어 쓰러뜨린 쪽의 [전리품] · [영혼 강탈] · [먼지 짐승 무리] · [강탈] · [세이렌의 노래]가 세지 않는다(능력 글은 "보호막 · 가호는 처음 맞은 유닛 것만 씀"까지만 적는다). C#도 똑같이 바로 깎는다 | Task 10 |
