# ETHERION C# 서버

> 서버 계획(`docs/superpowers/plans/2026-12-03-unity-server.md`)의 C# 서버 문서. 켜기 · 설정 · 짜임 · 시험 · 배포는 서버 Task들이 채운다.
> 이 파일은 지금 메타 규칙(Task 10)이 정한 모양만 적는다.

## 검산 일(`m.job`) 모양 — 메타 규칙 Task 10 → 검산 Task 15

컴퓨터와 대전 · 원정(순례도, 열리면) 판이 끝나면 `Store.matchEnd`(`Runtime/Meta/Rewards.cs`, JS `js/rewards.js`)가
덱을 확인하고 판 기록(`db.matches[id]`)에 `state: "queued"`와 함께 검산 일을 적는다. 검산(서버 일꾼, JS `server/replay.js`)은
이것을 그대로 받아 판을 다시 두고, 결과를 `Store.matchSettle(u, id, res)`로 돌려준다. 끝나면 `job`은 지운다.

```jsonc
{
  "seed": 3141592653,              // matchStart가 준 판 시드(0 ~ 2^32−1)
  "p0": {                          // 사람
    "name": "모험가 id",
    "group": "B1",                 // 판의 깃발(matchStart의 group)
    "cards": { "B1-02": 2, … },    // 보고한 덱(검사를 지난 것 — 원정이면 cleanCards로 다듬은 덱)
    "isAI": false
  },
  "p1": {                          // 컴퓨터
    "name": "AI",
    "group": "G1",
    "cards": { … },
    "isAI": true,
    "ai": "normal" | "hard"        // 원정 판에는 이 열쇠가 없다
  },
  "rules": { "defAll": 1, "name": "…", "text": "…", "who": "…" },   // 원정 판에만: 용 · 빈 자리 규칙 하나 + 이름 · 글 · 누구(30 · 120 · 30자)
  "log": [ … ],                    // 사람 기기의 판 기록(vlog) 앞 5000개 — 모양은 판 엔진의 것 그대로
  "claim": { "won": true, "turns": 17 }   // 기기가 말한 결과(turns는 +rep.turns || 0, 내림하지 않음)
}
```

- 키 차례는 위와 같다(JSON 글이 JS와 글자까지 같아야 한다 — 서버 계획 S2).
- 검산 결과 `res` = `{ winner: 0 | 1, turn, broken: [카드 id …], kills }` 또는 `{ error: "글" }`. `winner === 0`이면 사람이 이긴 판.
- 판 기록의 다른 칸(`uid · mode · trial · group · stage · at · slot · water · arcade · seed · top · orb · end · state · ai · job · claim · kept · pairOut · srvOut`)의 뜻은 `Rewards.cs` 머리 주석과 `js/rewards.js`.
