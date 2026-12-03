# 웹판 전투 화면 목록 (Unity 대전 계획의 참고 자료)

기준 커밋 `b7deed93`의 웹 전투 화면을 정리한 것이다. Unity 대전 계획(`docs/superpowers/plans/2026-12-03-unity-first-match.md`)의 화면 Task가 "웹판과 같게"라고 할 때 여기의 파일:줄을 따라가 읽는다. 무엇을 만들지는 계획이 정하고, 이 문서는 지금 있는 것만 적는다.

**줄임말** (저장소 뿌리 기준):

| 줄임 | 경로 |
|---|---|
| GJ | `js/game.js` |
| VJ | `js/view.js` |
| FJ | `js/feel.js` |
| BJ | `js/bgm.js` |
| IJ | `js/impact.js` |
| MJ | `js/mobile.js` |
| RJ | `js/resume.js` |
| EJ | `js/engine.js` |
| CORE | `unity/Packages/com.etherion.core/Runtime/` |
| DATA | `unity/Packages/com.etherion.core/Data/` |
| CSS | `css/` |
| SG | `docs/STYLE_GUIDE.md` |

## 1. 전장의 구역
- **올리기:** `mountBoard` GJ:1303이 `#game`에 네 자식을 만든다: `.g-art`(배경), `#board`, `#fx-layer`(모든 연출 덮개), `#zoom`.
- **그리기:** `render` GJ:3344-3424가 HTML 글을 만들고 `PATCH`(GJ:3055)로 바뀐 조각만 넣는다. 그 뒤 `placeFocus`/`placeCry`, `fitNameIds`, `syncZoom`, `Guide.place`, `CrysHint.place`, `flipAll`(FLIP 이동), `combatFx`, `shieldCoinFx`, `WARM.plan`.
- **전체 배치:** 세 층 — 상대 `.frow-top`, 가운데 띠, 나 `.frow-bot`(`style.css`:1-2). 761px 이상은 넓은 배치(`wideBoard` GJ:3013, `swap.css`). 왼쪽 기둥은 위에서부터 상대 소각장 · 상대 깃발/에테르 · 고른 카드 패널 · 내 깃발/에테르 · 내 소각장(SG 2.11).
- **전장 줄:** `fieldRowHTML` GJ:2458-2481이 `RULES.slots`(5)칸. 카드마다 `fieldCardHTML` GJ:2286-2353(slim). 상태 클래스 `acting` · `targeted` · `countering` · `revealing` · `aura-hit` · `aura-src`(GJ:2290-2295). 숨은 상대 마법은 `.card-back`(GJ:2303). 장착 아이템은 아래에 `.c-under`.
- **전장 카드 칩:** `auraChipsHTML` GJ:2403, `equipChipsHTML` GJ:2434, `grantChipsHTML` GJ:2380, `livePins` GJ:2377, `HOLY_SHIELD_ICO` GJ:2276, `WARD_ICO` GJ:2282.
- **더미(`.f-piles`):** 소각장 `pyreHTML` GJ:1198 · `burnHTML` GJ:2451. 덱 = 카드 뒷면 쌓기, `shuffleBtnHTML` GJ:2484(섞기 단추, 넓은 배치에서 "생명 −1" 표시 `swap.css`:95). `scrapPileHTML` GJ:2362.
- **에테르 제단:** `etherHTML` GJ:2490-2521, `etherAltarSVG` GJ:1255 — 숫자가 든 구슬 + 결정 자리(`ETHER_SLOTS` GJ:1249, `ETHER_ART` GJ:1237).
- **생명:** `infoHTML` GJ:2681(`#pinfo0/1`, `pv-top`/`pv-bot`, `hit`, 10 이하 `low`), `heartGemSVG` GJ:1279, `lifeTicks` GJ:2665, `LIFE_SHOW` GJ:2613, `LIGHT_HOLD` GJ:2616, `lightMote` GJ:2640(새벽빛).
- **깃발 명판:** `nameplateHTML` GJ:2591, `FLAG_ART` GJ:2579, 전적 줄 `npRecHTML` GJ:2583.
- **핸드:** `handHTML` GJ:2713-2739, 고정 자리 `handSlots` GJ:2702-2712(S = max(handSize, n)), `HAND_PUSH` GJ:2745, `setHov` GJ:2753, `syncHov` GJ:2771.
- **가운데 띠:** `phaseText` GJ:2778, `phaseNowHTML` GJ:2798, 턴 시계 `clockHTML` GJ:3810. `actionBarHTML` GJ:2806 = 준비 완료 + 도구 줄(속도 · 규칙 · 감정 표현 · 음악 · 효과음 · 설정 · 항복), 문양 `UI_ICON` GJ:2814. `arcToggleMount` GJ:2792(PC만, GJ:3407).
- **고른 카드 패널:** `focusHTML` GJ:2867-2912, `focusIdleHTML` GJ:2914(단축키 목록), `placeFocus` GJ:2921, `focusTight` GJ:2968, `shortWhy` GJ:2835, `focusKws` GJ:2846, `focusInst` GJ:2851.
- **크게 보기**(`#zoom.side`, 상대 줄 옆의 온전한 카드): GJ:4537-4605(`zoomTarget` · `syncZoom` · `placeZoom` 최대 폭 520 · `hideZoom`).
- **그 밖:** 관리자 알림 `#bnotice` `placeLog` GJ:3017-3043(옛 전투 기록 자리), 첫 판 도움말 `Guide` GJ:1014-1113(`GUIDE_TIPS` GJ:1015), 결정화 도움말 `CrysHint` GJ:2529(`CRYS_TEACH` 3, `CRYS_NUDGE` 4). 앱 배치(`appui`)는 준비 완료 · 모래시계를 내 덱 옆으로(GJ:3406).
- **창:** 결과 `showResult` GJ:5033-5079, 규칙 `showRules` GJ:5011, 설정 `showSettings` GJ:1362.

## 2. 카드 얼굴
- **만드는 곳:** `cardHTML` VJ:337-392. 크기 `full` · `md` · `sm` · `lg`, 선택 `slim` · `live` · `badges` · `extra` · `under` · `cls` · `attrs` · `artx`. 클래스 `card fm size-* fac-* type-* grade-* has-frame fr-<깃발> slim`, CSS 변수 `--el`(원소 색) · `--gr`(등급 색).
- **온전한 카드:** `cardFullHTML` VJ:603(크게 보기 · 원본 카드).
- **그림:** VJ:54-74가 `ART_INDEX`(`img/cards/art_index.js`, 706장)로 `img/cards/<id>.jpg`를 쓴다. 없으면 `<id>.png`, 그림이 아예 없으면 `cardGlyph` VJ:46(깃발 문양 SVG).
- **틀:** `FRAME_GROUPS` VJ:99 · `frame_<깃발>_unit.jpg` VJ:115, `framePips` VJ:103(`img/ui/pips/pip_<깃발>.png`, 빈 점 = 유지비), `frameEmblemHTML` VJ:116(`img/ui/ether/ether_emb.png`), `levelPips` VJ:119.
- **배지 · 수치:** `typeIconHTML` VJ:204(레벨 네모), `coinLineHTML` VJ:214, `raceLineHTML` VJ:226(종류 · 종족/계열 · 등급), `RITE_ICON` VJ:241, `STAT_SVG` VJ:258, `PIN_SVG` VJ:266(L/U/D), `coinGroupsHTML` VJ:280, `itemVstatsHTML` VJ:287, `statCellHTML` VJ:306(`up`/`down`/`hurt`/`aura`), `cardGrade` VJ:322, `chipOff` VJ:332.
- **뒷면:** `img/ui/deck/card_back.png?v=3`, 폰은 `card_back_m.png?v=2`(VJ:1048).
- **글꼴:** 이름 `--nfont`(기본 송명, 구기/함렛 고를 수 있음) · `--nweight`(`fmcard.css`:194, `cardtext.css`:49). 틀 있는 카드의 이름 · 글 상자는 고운바탕(`frames.css`:44, 84). 수치는 Cinzel 900(`fmcard.css`:77).
- **등급:** 색은 `GRADES`(SG 3.4). 전장 · 핸드 카드는 0.2em 등급 색 테두리, 낼 수 있는 핸드 카드는 `#5fd17f` 고리(`--ok-ring`). 유니크/스페셜 빛은 `gradefx.css`, 전설은 포일, 스페셜은 `specialFxHTML`.
- **숨은 상대 마법:** `spellHidden` GJ:2271 · `eyeOpen` GJ:2273 = `MatchFlow.SpellHidden` / `EyeOpen`(CORE `Flow/MatchFlow.Misc.cs`:12, 18).

## 3. 준비 단계 입력 → C# MatchFlow
**문.** 모든 준비 입력은 `G.control === me.idx && !G.handoff`일 때만(GJ:4880, 1461). `humanPrep` GJ:1000-1009가 control을 두고 `G.ready`(promise)를 세우고, `finishPrep`이 푼다.

**끌기.** `onPointerDown` GJ:4608, `onPointerMove` GJ:4622(6px 문턱), `startDrag` GJ:4730, `dragTick` GJ:4758, `swapPreview` GJ:4645, `onPointerUp` GJ:4782-4835. 놓을 곳은 `.valid` · `.valid-move` · `.valid-equip`로 빛나고 보는 사람의 것(`data-p`)이어야 한다.

| 끄는 것 | 놓는 곳 | 웹 | C# |
|---|---|---|---|
| 핸드 카드, 아이템 | 칸 | `actEquip(me,uid,s)` | `ActEquip(m,p,uid,slot)` Prep.cs:310 |
| 핸드 카드, 아이템 아님, 찬 칸, 종류 ≠ "hand" | 칸 | 알림 "빈 칸에 올려 주세요." | — (화면이 거절) |
| 핸드 카드, 아이템 아님(빈 칸, 또는 종류 "hand") | 칸 | `actPlace(me,uid,s)` | `ActPlace(m,p,uid,slot)` :309 |
| 핸드 카드 | 에테르 제단 | `actCrystal` | `ActCrystal` :311 |
| 핸드 카드 | 소각장 | `actBurnHand` | `ActBurnHand` :312 |
| 전장 카드 | 다른 칸 | `actMove(me,from,to)` | `ActMove` :314 |
| 전장 카드 | 소각장 | `actBurnField(me,slot)` | `ActBurnField` :313 |
| 핸드 카드 | 핸드 안(구역 없음) | `handReorder` GJ:4692(온라인은 "order" 보냄) | `Reorder(m,p,handUids)` Misc.cs:35 |

실패하면 유령 카드가 `FT.back` 동안 돌아오고 `back`(구역에 닿았으면) 또는 `unselect` 소리.

**누르기**(`onBoardClick` GJ:4863-4962):
- **핸드 카드 한 번:** `pickHand` GJ:4964 고르기 토글(화면만). 터치는 `DBL_TOUCH_MS` 300을 기다렸다 고른다.
- **핸드 카드 두 번**(마우스 `DBL_MS` 420 미만, 터치 300 미만): `placeSelected` GJ:1326. 아이템이면 알림만, "hand"가 아닌 종류에 빈 칸이 없으면 알림, 아니면 `actPlace(uid,null)` → `ActPlace(m,p,uid,null)`(첫 빈 칸).
- **핸드 카드를 고른 뒤 내 칸:** 아이템 → `actEquip`, 찬 칸 → 그 전장 카드로 고르기가 바뀜, 빈 칸 → `actPlace(uid,s)`.
- **전장 카드를 고른 뒤:** 같은 칸 · 빈 칸 → 고르기 풀림, 다른 찬 칸 → 다시 고름. 눌러서 옮기기는 없앴다(GJ:4949) — 옮기기는 끌기만.
- **아무것도 안 고르고 내 찬 칸:** 그 전장 카드를 고른다(화면).
- **고른 것 + 대상:** 핸드 + 내 에테르 → `actCrystal`, 핸드 + 내 소각장 → `actBurnHand`, 전장 + 내 소각장 → `actBurnField`.
- **고른 카드 패널 단추:** `do-place`(`actPlace` 칸 null) · `do-crystal` · `do-burn` · `do-burnfield` · `do-cancel`(화면).
- **`ready`:** 먼저 `readyGuarded`(`READY_GUARD_MS` 크게 보기 650 / ctrl 450, GJ:4973) → `finishPrep` GJ:4978-4992. `etherTotal≤0 && crystals.length==0 && crysOpen`이면 확인 창, `ether<0`(유지비 모자람)이면 확인 창. 그 뒤 `confirm_atk`/`confirm_def` 소리, `G.ready`를 푼다. 고리가 `settleUpkeep` · 단계 넘김(GJ:986-988) = **`MatchFlow.Ready(m,p)`** Prep.cs:293.
- **`shuffle`:** `actShuffle` → `ActShuffle` :315(`ShuffleBlock` :192가 막는 까닭 글).
- **`surrender`**(어느 단계든): 확인 창 → **`Surrender(m,loser)`** Misc.cs:66, 진 쪽 = 핫시트는 control ?? 보는 사람, 온라인은 나, 아니면 0(GJ:5000). `FX.coinAbort`도 부른다.
- **들여다보기(화면만):** control이 없을 때 칸 · 상대 칸 → `G.inspect` 토글(숨은 카드 아니면). 소각장 맨 위 → `FX.peek`. control이 없을 때 핸드 → peek. `.c-under` / `.item-front` → `swapFront` GJ:4838. 빈 곳 → 고르기 · 들여다보기 풀림.
- **도구 줄(화면):** `speed` / `speed-cycle` → `setSpeed` GJ:1440(온라인은 막힘), `arc-toggle`, `settings`, `snd-music`, `snd-sfx`, `rules`, `emote`, `handoff`(핫시트).
- **올려 두기:** `onHover` GJ:4504, `handHoverSelect` GJ:4517(190ms).

**키**(GJ:1450-1476, 창이 열렸거나 입력 칸에 있으면 무시):
- 코인: Space/Enter → `FX.coinStop`, R/ㄱ → `FX.coinReflip`, A/ㅁ → `toggleCoinAuto` GJ:1442(언제나).
- Esc → 고르기 · 들여다보기 · peek 풀기.
- control이 있을 때: 1–9 = 그 핸드 자리 카드 고르기, 같은 키를 또 누르면 `placeSelected`(→ ActPlace null). Q W E R T = 내 칸 0–4 누르기. C → `actCrystal(sel)`. X → `actBurnHand` 또는 `actBurnField(sel)`. S → `actShuffle`. Enter → `finishPrep`(`readyGuarded`를 건너뜀).
- 1–9 · S · X · C는 `handLocked()`(드로우 연출) 동안 막힘.
- M/N = 음악/효과음 토글(BJ:57-64).

**시간 끝.** `clockTimeUp` GJ:3829가 `TURN_LIMIT_MS` 46000에 끌기를 취소하고 `.turn-modal` 창을 닫고 확인 없이 `G.ready`를 푼다(→ `Ready`).

**화면이 표시 · 검사에 쓰는 C# 도우미**(Prep.cs): `CanPlay`(까닭, 낼 수 있으면 null) :64 · `CostOf` :49 · `EquipHosts` :52 · `UpkeepOf` :19 · `EtherTotal` :27 · `UpkeepDue` :30 · `Ether` :40 · `Role` :43 · `PrepIdx` :46 · `CrysLeft` :163 · `CrysOpen` :166 · `ShuffleBlock` :192. 웹 화면이 부르는 규칙은 모두 C#에 있다.

## 4. 멀리건 화면
- **처음 나누기:** `openingDeal` GJ:943(섞고 드로우를 날림, `DRAW_T` GJ:3697 {fly 640, gap 150, shuffleWait 620, handAfter 280, clockAfter 1000}).
- **차례**(GJ:955-965): 컴퓨터 → `aiMulligan` GJ:936(보통: lv≥6 카드를 돌려보냄, 어려움 `aiMulliganHard`), 기록 → `replayMull`, 핫시트 둘째는 "보기" 넘김 창, 사람 → `mulliganUI`.
- **`mulliganUI`** GJ:918-935: 닫을 수 없는 창 `wide-modal mull-modal`, 제목 "시작 핸드". 카드는 `.mull-card` 단추(`cardHTML` md), 누르면 `.on`과 "되돌림" 꼬리표. 단추 "그대로 시작" · "바꾸기"/"N장 바꾸기"(고른 것이 없으면 꺼짐). 설명 글 · 도움말 한 줄.
- **20초 시계:** `MULL_LIMIT_MS` GJ:894, `mullClockHTML` GJ:895, `mullClockStart` GJ:899. 100ms마다, 10초 이하 `low`, 5초 이하 `urgent`. 다른 창이 위에 있으면 멈춤(온라인 제외). 끝나면 고른 것을 비우고 알림, 그대로 시작. 관리자 `turnLimitOff`면 숨김.
- **적용:** `actMulligan` GJ:879 → **`MatchFlow.Mulligan(m,p,uids)`** CORE `Flow/MatchFlow.Start.cs`:102. 돌려보낸 카드는 덱으로 날아가고(`G.leave="deck"+idx`) 덱을 섞고 같은 수를 뽑는다. 소리 `mulligan`.
- **그다음:** 소리 `first_turn`, `phaseBanner("선공"/"후공", 1500ms, cls "coin")` GJ:967-970.

## 5. 턴 · 단계 흐름
- **시작:** `startMatch` GJ:839-877 → `loop` GJ:951-999. C# `MatchFlow.Start`(Start.cs:76/78) + `Headless.Play` 고리(CORE `Flow/Headless.cs`:31-64)가 같은 차례.
- **단계:** atkPrep → defPrep → combat → 다음 턴. 라운드 = ceil(turn/2)(`roundOf` GJ:103, C#에 없음).
- **띠 글:** 턴:단계마다 한 번 `phaseBanner` GJ:1480(커지며 나옴 · 머묾 · 작아지며 사라짐, ms ÷ max(1, speed×0.75), 준비 띠는 3배 머묾). 글은 `bannerFor` GJ:1508 — 준비: "ROUND n" + 이름 · 깃발, 칼 또는 방패 문양. 컴퓨터 판 상대 준비: "상대 차례". 온라인 상대 공격: "상대 공격". 전투: "전투 A → D". `bannerSfx` GJ:1502 = `banner_*` · `ether_gain` · `upkeep` · `aura`.
- **준비하는 쪽:** 컴퓨터 → `aiPrep` GJ:786-834(`T()` 쉼 500/320/420/350) 또는 `aiPrepHard`, 원격 → `Online.remotePrep`, 기록 → `replayPrep`, 사람 → `humanPrep` + `Guide.maybe`.
- **준비 뒤:** `settleUpkeep` → 단계 넘김, 기록 "공격 준비 완료" / "방어 준비 완료" = C# `Ready`.
- **턴 시계:** `TURN_LIMIT_MS` 46000 GJ:3777, 모래시계 SVG GJ:3803, 100ms마다(GJ:3837). 내가 control을 가질 때만(`clockRunning` GJ:3779-3788). 창이 열렸거나 Guide가 보이면(오프라인) · `FX.clockHold`(드로우) 동안 멈춤. 10초 이하 `low`.
- **새 턴:** `beginTurn` GJ:383(C# `BeginTurn` Combat.cs:16) + `bloodRiseFx` GJ:406. 드로우 연출 `drawHand` GJ:3698, `holdHand` GJ:3714, `shuffleDeckFx` GJ:3723, `drawFly` GJ:3732.
- **전투 뒤**(GJ:548-564): 얻은 · 돌아온 카드를 핸드로, 부서진 카드 · 쓰러뜨린 수 · `econBreak` 금화(웹만), `compactFields` → `checkEnd`, 그리기, `T(700)`, turn++, 공격 바꿈, `beginTurn`. C# `RunCombat` Combat.cs:79-114가 700ms 쉼 · 금화 말고 같다.
- **끝:** 그리기, `T(500)`, `showResult`(GJ:998).
- **속도:** `SPEEDS` [0.5,1,1.5,2,3] GJ:18, `T(ms)=ms/speed` GJ:25, 온라인은 1 고정.

## 6. 전투 재생
**엔진과 화면.** C# `RunCombat(m,s0,s1)`은 `CombatResult{steps,seed,start}`를 돌려주고 코인 다시 던지기는 그 안의 `AskCoins`(Coins.cs:30-67)에서 이미 정해진다. Step(CORE `Combat/Step.cs`:13)은 `fx` · `dur` · `floats[(target,text,cls)]` · `logs[(text,cls)]` · `snap`. 웹은 엔진을 먼저 돌리고 재생하다가 다시 던지기를 재생 도중에 정하고, `over[n:uid:idx]`로 엔진을 다시 돌려 같은 코인 걸음으로 돌아간다(GJ:522-536).

**걸음마다**(`runCombat` GJ:470-542):
1. 판이 바뀌었거나 `over`면 멈춤.
2. `normFloats` GJ:633: "♥−N" 약화 → "−N" `dmg`, "♥+N" 강화 → `heal`, 여러 수치 글은 줄로 나눔(넷째 원소 `row`).
3. dur = round(dur × `PACE` 1.75 × (연출 끔이면 `FX_OFF_PACE` 0.55))(GJ:17, 1180).
4. `applySnap` GJ:691 = C# `ApplySnap` Combat.cs:134.
5. `G.fx = {dying:[], ...fx, dur, imp: impOf(s)}`. `impOf` GJ:1524 = 대상마다 {dmg, kill, crit, blocked, life}.
6. 기록 글 쓰기, `BLog.step`(`battlelog.js`:20).
7. 마법 연쇄: `fx.reveal`이 `casting`을 두고 `spellRun`++(공개 걸음은 소리 높이용으로 `G.fx.chain`을 spellRun−1로 덮음). `spellBreak`(act/counter/coin, GJ:567)에서 0으로.
8. `fxSpell`(casting이고 reveal/coin/spellCoin/shatter/conjure/fizzle 아님) → `SpellFX.cast(s,casting)`이 대상별 맞는 지연을 돌려줌.
9. 맞는 때: 반격은 dur×kSpeed×0.45, `fx.chain` / `fx.pierce` 대상은 dur×kSpeed×`AbilFX.CHAIN_AT` .5 / `PIERCE_AT` .4.
10. `holdStats` GJ:573가 바뀐 유닛의 `t` · 생명을 앞 스냅숏으로 되돌려 두고, 맞는 순간 `revealStat` GJ:583이 그 카드 · 생명판만 새 값으로 바꿈.
11. `harmStages` GJ:610(마법): 공격 → 방어 → 체력 차례로, `HARM_GAP` 280ms×kSpeed 간격(`revealPart` GJ:673).
12. `lightHoldFrame` 뒤 `render()`. render가 `combatFx()` · `shieldCoinFx()`(GJ:3421-3422)와 `flipAll` → `vanish`(GJ:3686)를 부름.
13. `floatAt(target,text,cls,row)`는 hitAt + row×GAP에.
14. `sameFx` GJ:652(마법 아닌 걸음): 직접 맞지 않았는데 피해 입은 유닛에 `IMPACT.hurt`, +강화/회복에 `SpellFX.kit.aura` 후광.
15. 연쇄의 마지막 마법이 부서지면 dur×0.3에 `FEEL.spellFinale(n)`.
16. `fx.spellCoin` → `await spellCoinFx`, `fx.coin` → `await coinClash`(7절).
17. 아니면 `await T(dur)`, 단계 공개가 걸음을 넘기면 (maxD + 180 − dur×kSpeed)만큼 더, 그 뒤 `HOLD.tok`++.

속도 0 · 헤드리스는 기록 글과 마지막 스냅숏만(GJ:544-547).

**`combatFx` 고르기**(GJ:4475-4501), 차례대로:
1. `dg` + `imp` → 맞은 대상에 `guard`(막기 빛).
2. 연출 끔: 소리만 — 반격 `atkSfx(counter,"hit")`, 맞음 `atkSfx(act,"hit")`.
3. 속도 0 또는 줄인 움직임(`RM`)이면 끝.
4. dur = (fx.dur || 450) × kSpeed.
5. 필드에 따라:

| Fx 필드 | 처리 |
|---|---|
| `fizzle` | `fizzleFx` GJ:4448("빈 칸 없음" 꼬리표 → 회색 → 부서짐) |
| `conjure` | `conjureFx` GJ:4410(칸 위의 흐린 카드가 내려앉음), `pyre`면 `pyreRiseFx` GJ:4429 |
| `reveal` | `arenaArt(uid,"spell",dur×1.8)` GJ:4283 + `revealFx` GJ:4189(돌며 1.5배로 · 원소 고리 · 광택) + `spellTitle` GJ:4221(dur×1.75) + `SpellFX.reveal(uid,dur,chain)` |
| `counter` | `arenaArt(counter,"counter",dur×1.3)` + `counterStrike` GJ:4158(그림 돌진, 0.45에 맞음: 베기 · 터짐 · 흔들림 · 방어 소리 · `IMPACT.strike` 히트 스톱) |
| hit + `chain` / hit + `pierce` | `AbilFX.chain` / `AbilFX.pierce`(`abilfx.js`:10) |
| `swell` | `AbilFX.swell` 뒤 끝, `flipAll`도 `G.fx.swell`을 씀(GJ:3680) |
| `sn` + 수 `tgt` + `fxRich`(fx-high, 폰 아님) | 안 맞음 → `arenaArt` + `gunShot` GJ:4065(FXArt 무기 또는 `GUN_SVG`, 총구 불꽃, 0.5에 궤적), 맞음 → `gunHit` GJ:4111 |
| `act` + `tgt`, 안 맞음 | `arenaArt(act,"attack",dur×2.5)` + `strikeOut` GJ:4015(그림이 튀어나와 86%까지 호를 그리며 2배로, 꼬리, `IMPACT.launch`), `thr`면 `throwShot` GJ:4037 |
| `act` + `tgt`, 맞음 | `strikeHit` GJ:4121(베기 · 터짐 · 흔들림 10/생명 14 · 공격/방어 소리 · 생명이면 `hitBig` · `IMPACT.strike` → 히트 스톱 뒤 튕기고 돌아옴), `thr≠tgt`면 `throwHit` GJ:4053 |

- `arenaArt`는 먼저 `flagCutIn` GJ:4247(깃발 문장 컷인)을 해 본다.
- `aura`/`auraSrc` → 카드 클래스 `aura-hit`/`aura-src`(GJ:2294-2295).
- `shown`/`spell` → SpellFX · SpellScene · FXArt의 출처 · 테마.
- `coinRes`(엔진 440ms 걸음, EJ:626)는 처리 없이 기다림.

**사라짐 · 죽음.** `flipAll` GJ:3646-3692가 앞뒤를 견줌. `vanish` GJ:3871: `fx.shatter`에 uid가 있으면 `shatterCard` GJ:2155(가운데서 금 → 조각, `SH_STAGGER` 70), 아니면 유령 카드가 `G.leave` 또는 소각장으로 날아감(burn/crys/equip/deck 필터, 결정 → `crysToBurn` GJ:3904). 소리 `crystal` · `burn` · `move` · 카드별 `equip`.

**떠오르는 글**(`floatAt` GJ:1605-1658): 한국어 글 → 명판(`plateParts` GJ:1546, 함렛 꼬리표 + 숫자). `cpop` → 그림 40% 높이의 코인 증감, 120ms 간격으로 쌓이고 수치 배지가 뜀. `aim` → 카드 위쪽 꼬리표. `dmg` → `imp-num` 큰 숫자(`--pw` = n/8). `lightmote` → `lightMote`. `plasma` → `plasmaDrain` GJ:1582. 소리는 `floatSfx` GJ:1570 · `FLOAT_SFX` 정규식 표 GJ:1557.

**그 밖.**
- **보호막 코인:** 그릴 때마다 `shieldCoinFx` GJ:3430. 유닛마다 `t.sroll{n,h}`를 한 번 보임, `flipShieldCoin` GJ:3442가 900ms 돌리고 1750ms에 "보호막" 또는 "보호막 실패".
- **저주:** `queueCurse` GJ:4321, `curseFx` GJ:4329, `curseTitle` GJ:4362, `chipNum` GJ:4383.
- **도우미:** `burst` GJ:3923, `slash` GJ:3937, `shakeScreen` GJ:3948, `shakeEl` GJ:3954, `trail` GJ:3962, `makeSprite` GJ:3997, `landFx` GJ:3538, `animFrom` GJ:3545. `IMPACT` IJ:40: `TUNE` :41-49, `power` :63, `stopMs` :72(55–170ms, 쓰러뜨리면 +40), API :428 = strike · block · spell · hurt · shatter · land · launch · shake · screenFlash · impactFrame · sparks · ringAt. `SpellFX`(`spellfx.js`:13), `SpellScene`(`spellscene.js`:21), `FXArt`(`fxart.js`:11).
- **엔진 박자(dur에 들어감):** `PIECE_MS` 460 / `WARD_MS` 300(EJ:72).
- **속도 배율:** `kSpeed` = 1/speed(GJ:1181), `kSpeedUI` = min(1, kSpeed). 연출 단계 `html.fx-off` / `fx-low` / `fx-lite` / `fx-high`(`applyFx` IJ:28). `RM()` GJ:1178 = 연출 끔 또는 prefers-reduced-motion.

## 7. 코인 맞붙음 화면
**언제.** `fx.coin`이 있는 걸음. 코인 자료 `FxCoin{n,a,d,pa,pd,coinsA,coinsD,keptD}`(Fx.cs:86), `ClashCoin` :125. 화면은 `coinClash` GJ:1800-2146, 연출 층이 없거나 속도 0이면 바로 `[]`.

**값.** `COIN_LIMIT_MS` 6500(자동 봉인), `REFLIP_LIMIT_MS` 8000(고르는 시간), `COIN_CARD_REF` 252(크기 기준)(GJ:1666-1668). 설정 `coinAuto` · `coinNoFlip`.

**두 쪽.**
- `a` = 공격(`info.a` · `coinsA` · `pa`), `d` = 방어.
- `human(pi)`: 기록이 아니고 컴퓨터가 아님. 온라인 → 나만, 핫시트 → 둘 다, 컴퓨터 판 → 0번.
- 코인 묶음 `coinGroups` → `{g, heads, p, parts[{st,v}]}` = C# `Engine.CoinGroups`(`Engine.Coins.cs`:108, `CoinGroup` :141).
- **봉인됨:** `keptD`이고 방어 쪽에 코인이 있으면 그 전투에서 이미 정해진 코인 — 그 쪽은 이미 내려앉은 채(`cs-kept`), 무대는 `cs-solo`, 패널에 "운명이 봉인되어 있다" · "코인 고정", 다시 던지기 없음.
- **가림**(GJ:1814-1819): 사람 쪽이 돌리는 동안 사람도 봉인도 아닌 다른 쪽은 `hide` — 코인이 천천히 돌고 "?"를 보이며 다시 던지기도 조용히 한다. 모든 결정 뒤에 드러남(`revealSide` GJ:1953) + "에테르 −1" 떠오름. 핫시트는 가리지 않음.

**배치.** 내 패널이 왼쪽(`meIdx`: 컴퓨터 판 0, 온라인 나, 핫시트 보는 사람), 가운데 "VS", 닫기 ×. 패널마다(`sideHTML` GJ:1847): 이름 띠 · 유닛 줄(수치 문양 + 이름 + "공격"/"방어") · `probHTML` 확률 줄(`RULES.coinP`: `clean` → "50% −50% = 0%", `fate`/`jam` → 묶음마다 "+ 동전 p%" / "− 동전 p%", 꼬리표 "운명"/"자기장 교란") · 컴퓨터 상태 글 · 코인(앞 `COIN_CREST` GJ:1678 / 뒤 `COIN_BACK` GJ:1719 SVG, 여러 부분이면 `.multi`) · 결과 줄 · `.cs-flip` 도움말과 단추 · `.cs-opts` 체크 "자동으로 봉인 [A]" · "다시 던지기 건너뛰기" · 모래 막대(`--cs-limit`). 크기 `fitStage` GJ:1866: `--csz` = min(상한, 폭 97% / 높이 95%) ÷ 1.2, 상한 PC 1.5 · 폰 1.2 · 760px 이하 1, PC는 max(0.72, 1.25×칸 높이/252)로도 막음.

**들어옴.** 무대 200ms 나타남, 패널 ±60px 300ms 미끄러짐, VS 1.8→1 360ms(지연 120), 소리 `coin_flip`.

**도는 동안:**
- 사람 봉인: "운명 봉인" 단추 또는 Space/Enter(처음 400ms 입력은 무시). `snapAnim`이 바로 결과(180ms).
- 컴퓨터 봉인: min((900 + rand×1400)×k, 6200)ms에. `landAnim`이 rotateY 1080(뒷면 +180)까지 620ms, 640에 멈춤.
- 자동 봉인 설정: 1000×k 뒤(돌던 중 켜면 500×k).
- 한계: 6500ms에 모든 쪽 봉인.
- 내려앉으면: `is-heads`/`is-tails`, `coinRing`(앞면 코인마다 `coinHeads` + `ching` 반짝임 120ms 간격, 없으면 `coinTails`), 결과 글 "앞면 N — 공격 +1 · …" / "뒷면" / "모두 뒷면", `burst` slam 220. 모든 쪽이 내려앉으면 → `decide`(GJ:1970).

**고르는 동안**(봉인 아닌 쪽마다):
- **나쁜 코인:** `coinBad(o,who)`이고 0 < p < 1(`coinSwap`/`coinNeg`/`coinBad` GJ:1672-1674 = C# Coins.cs:70/78/88).
- **건너뜀:** 기록, 나쁜 코인 없음, `!canReflip`(에테르 1 미만, C# `CanReflip` :91), 사람 쪽 `noFlip`(온라인은 `flip:null`을 보냄).
- **고를 순서:** `worth`/`pref`(공격 a2 h1 d0, 방어 d2 h2 a0)로 가장 나은 코인을 미리 고름(C# `AiWantsReflip` :97과 같은 식).
- **사람 쪽:** 나쁜 코인에 `can-flip`, 가장 나은 것에 `picked`. 도움말(맞바꿈 코인 / − 코인 / + 코인)과 "남은 에테르 N · 한 번". 단추 "다시 굴리기 (에테르 1 · R)" · "굴리지 않고 넘어가기 (Space · Enter)". 다른 나쁜 코인을 누르면 그것을 고르고, 고른 코인을 누르면 다시 굴림. 모래 막대가 8000ms로 다시 시작, 끝나면 `skipSide`. 자동 봉인이 켜져 있으면 3000×k 뒤 넘김.
- **온라인 상대:** `Online.next("coin")`, 열쇠 `${turn}:${n}:${who}`, 서버가 가진 판은 묶음 `g`.
- **컴퓨터:** worth ≤ 0이면 안 던짐. 아니면 "…코인을 다시 던집니다…"를 보이고 650×k 뒤 `doFlip`.

**`doFlip`**(GJ:2057-2090): heads = 강제값 ?? `reflipRand(n,uid,g) < p`(C# `ReflipRand` Coins.cs:19). `{p, uid, idx:g, heads}`를 넣고 `crys`+p에 "에테르 −1" 떠오름, `.reflip`로 돌고 소리 `coin_reflip`. +520에 `landAnim` 620, +640에 결과 도움말("앞면! 값이 붙습니다" / "또 뒷면…" / − 코인 · 맞바꿈 코인 글) 뒤 `burst` slam(좋음) 또는 hit. 서버가 가진 사람 쪽은 먼저 `Online.srvCoin`.

**닫히는 때.** 고를 것이 없으면 (2200 + 공개)×k 뒤. 고른 뒤에는 max(ms || 1800, 공개가 있으면 2200) + 공개, 넘김은 900. `finish`가 240ms 사라지며 결과를 넘김. × 닫기(GJ:2095)는 무대를 숨기고 내 코인을 바로 봉인하고 내 결정을 넘김(에테르 안 씀) — 모두 300ms. `FX.coinAbort`(항복)는 `[]`, 판이 바뀌면 200ms 지킴이가 무대를 닫음.

**결과가 가는 곳.** 웹(GJ:525-535): `over[n:uid:idx]=heads`, `players[p].spent += 1`, `vrec{t:"coin"}` 기록, "에테르 1로 코인을 다시 던짐 → 앞면/뒷면" 글, 엔진을 다시 돌려 같은 코인 `n`으로 돌아감. C# `AskCoins`: 맞붙음 `n` 오름차순, 공격 "a"가 방어 "d"보다 먼저. 원천이 null · `keptD` · 에테르 1 미만은 건너뜀. 나쁜 묶음마다 `src.Reflip(m,P,CoinAsk{turn,n,uid,idx,who,groups,kept=false})`, 처음 "예"에서 그 쪽은 끝(맞붙음마다 한 쪽에 한 번). 그 뒤 `Vrec`와 `ReplayCoins`. `Headless`는 컴퓨터 쪽에 null을 넘김(`IMoveSource.cs`, Headless.cs:57). 컴퓨터 다시 던지기 판단은 `MatchFlow.AiWantsReflip`.

**마법 코인**(`spellCoinFx` GJ:1758-1799, 입력 없음): 자료 `FxSpellCoin{uid,id,sets[{v,faces,label,gate}]}`(Fx.cs:171/199). 패널 `.spellcoin`, 제목 = 카드 이름 + "코인", 묶음마다 줄 "label ±v × n" 또는 "앞면이면 발동". 코인이 650ms 돈 뒤 +j×170 간격으로 560ms에 하나씩 내려앉음(앞면 `coinHeads` + `ching`, 뒷면 `coinTails`). 결과 "앞면 N — label ±v×N" · "앞면 — 발동" · "뒷면 — 발동 안 함" · "모두 뒷면", `burst` slam 200, 1100×k 뒤 닫힘.

**카드 위 코인 증감.** `cpop` 떠오름(6절), 색 `--coin-up` #a6f04a · `--coin-down` #ff4b3e.

**스타일.** `spellfx.css`:3-20(`.coinstage` 크기 · `csChing` · `csGlint`), :137(`.spellcoin`), `battle-v19.css`:187(`.cs-auto`) · :193(`.shield-flip`), SG 2.9(코인 면).

## 8. 소리
- **효과음 엔진**(`FEEL`, FJ): 박자 `FEEL.t` FJ:9-25(press 70 · pick 140 · place 350 · move 260 · handMove 300 · swap 300 · draw 480 · drawGap 95 · away 460 · back 300 · select 220 · hitStop 65 · riseK 1.8). 크기 off 0 / low .45 / mid 1(FJ:26), 전체 0.4(:27). `SND_ALIAS` :51(많은 열쇠를 null로 꺼 둠), 버전 `SND_VER` :66 · `SND_ALL` "v2s1121" :74 · `SND_CAST` "1124w" :75. 주소 `sndUrl` :76 → `audio/sfx/<열쇠>.ogg|mp3?v=`, 열쇠 목록 `audio/sfx/index.json`. 틀기 `preload` :113 · `play` :122 · `playAt` :131, `chainRate` :138(1 + 0.03n, n ≤ 4), `spellChain` :139(`sp_chain`), `spellFinale` :145. `out` :146: 같은 열쇠 45ms 안 겹침 막기, 불러오는 데 350ms 넘으면 버림, 버스 없이 바로 출력. `card(id,part,v,fb)` :176 = 카드별 `<id>.atk/.def/.cast/.equip`, `atk` :185, 단추 누름/올림 소리 :193-236.
- **전투 쪽 감싸개**(GJ): `sfx` :28(헤드리스 · 속도 0이면 조용), `atkKindOf` :31, `atkSfx` :38, `abilSfx` :45(shield_bash/arcane), `cardSfx` :54, `FLOAT_SFX`/`floatSfx` :1557-1579, `bannerSfx` :1502.
- **전투에서 쓰는 열쇠:**
  - 화면: `select` · `unselect` · `back` · `mulligan` · `first_turn` · `confirm_atk`/`confirm_def` · `surrender`.
  - 띠: `banner_atk/def/foe/combat` · `ether_gain` · `upkeep` · `aura`.
  - 코인: `coin_flip` · `coinHeads` · `coinTails` · `coin_reflip` · `shield_coin` · `shield_break`.
  - 카드 움직임 · 맞음: `swing` · `equip` · `crystal` · `burn` · `move` · `throw` · `hitBig` · `sp_chain`.
  - 능력 떠오름: 전투 결과 `miss` · `thorns` · `guard` · `pierce` · `chain` · `negate` · `steal` · `cleanse` · `charge` · `rage` · `regrow` / 출혈 · 저주 · 불 `bleed` · `debuff` · `mark` · `heal` · `fear` · `plague` · `burn_burst` · `scorch` · `ignite` · `flame_armor` / 회복 · 보호 `regen` · `mend` · `sea_guard` · `ward` · `purify` · `firm` · `retreat` / 특수 아이템 `huntfire` · `riposte` · `overload` · `devour` · `drain` · `flow` · `judge` · `sentry` / 그 밖 `life_heal` · `snipe`.
  - 마법 장면은 `sc_*`.
- **음악**(`BGM`, BJ): 곡 :24-28 — 타이틀 `bgm_main` + 대전 14곡(lantern · library · anvil · clockwork · moss · tide · halo · field · oath · cinder · stonedrum · abyss · gale · lastcard), 파일 `audio/bgm/<이름>.ogg|mp3?v=g2`. 크기 :30 off 0 / low .22 / mid .5 / 사용자, `MAXV` .8, `fadeMs` 1800. M/N 키 :57-64, `scene()` :82, `pick` :93은 최근 min(3, n−1)곡을 피함. 남은 시간이 4초 아래면 교차 페이드 시작(4000ms, :110-116). 마스터링 :141-164 — EQ(lowshelf 95Hz +2.8 · peak 250Hz +1.2 · peak 3.1kHz −2.2 · highshelf 6.2kHz −2.8) → 포화(tanh, a = 1.18, 2배 오버샘플) → 리버브(1.8초 생성 IR → lowpass 1.8kHz, wet .14 / dry .94) → 압축(threshold −14 · knee 10 · ratio 2.2 · attack .015 · release .25) → 리미터(threshold −1 · ratio 16 · attack .002 · release .1). `duck` :207(IJ:60, 313, 385, 407에서 부름, `TUNE.duck` .55). `toggleMusic` :263, `toggleSfx` :270, 도구 줄 단추 :277-283.

## 9. 글꼴 · 색 · 전투 배경
- **색**(`style.css`:6-36, SG 2.2): `--night` #07080d · `--night-2` #0d1019 · `--panel` rgba(16,19,30,.86) · `--panel-solid` #121522 · `--line` #2b3047 · `--line-gold` rgba(217,180,106,.38) · `--ink` #ece6d6 · `--ink-2` #b9b2a0 · `--muted` #8a8577 · `--gold` #d9b46a · `--gold-hi` #f6e2a8 · `--gold-deep` #8a6a2a · `--ether` #8fdcff · `--good` #7fd49a · `--warn` #f0b44c · `--bad` #ef6a5c · `--brass` / `--verdant` / `--arcane`(+ `-deep`) 진영 색 · `--rite-atk` #e0674f · `--rite-def` #5aa2e6 · `--rite-any` #5fc9b0 · `--rite-hand` #b98be6 · `--card-sm/md/lg` 96 / 138 / 220px. 오라 `--aura` #ffb02e · `--aura-hi` #ffd27a(`cardtext.css`). 연출(`spellfx.css`:3-10) `--coin-up` #a6f04a · `--coin-down` #ff4b3e · `--fx-blood` #e0344a · `--fx-shield` #9be8ff · `--fx-heal` #7fe39c · `--fx-spark` #ffd27a.
- **데이터 색:** 등급 DATA `tables.json` `GRADES`(common #f4f1ea · uncommon #f2cf3d · rare #4ea8ff · upgrade #3fe0c0 · epic #b46cff · unique #ff8a2a · special #ff4d73), 깃발 `GROUPS.color`, 원소 `js/cards.js`:42-53(웹만).
- **글꼴:** 로컬 `@font-face` Cinzel / Cinzel Decorative(`style.css`:3-5, `fonts/`), `--display` · `--caps`(Cinzel), `--body`(바탕 계열) :30-32. 한국어 본문 `--kfont`는 `applyFont` GJ:1351(`FONTS` GJ:1337, `NAME_FONTS` GJ:1346). 카드 이름 송명 / 구기 / 함렛(`css/fonts-names.css`), 명판 함렛 800(`css/fonts-hahmlet.css`, `spellfx.css`:196), 틀 카드 글 고운바탕. Google Fonts 링크 `index.html`:46, 규칙 SG 2.3.
- **전투 글:** 단계 글 `--kfont` 21px 800 #f6e2a8(`midbar.css`:21), 턴 시계 Cinzel 20px `--gold-hi`(`battle-v19.css`:49), 섞기 단추 `battle-v19.css`:33-35, 명판 숫자 Cinzel 900(`spellfx.css`:210), 코인 증감 `spellfx.css`:24.
- **배경**(`relic-art.css`:72-78): `.screen-game > .g-art` = `var(--battle-bg, img/ui/battle/battle_bg.jpg)`, 60% 가운데, cover, 불투명 .9. 세 쪽 판 `.bg-war` = `battle_bg_war.jpg`, 폰 `html.mobile` = `battle_bg_v2.jpg?v=1`. `applyBattleBg` GJ:1293. 바탕 `body::before` 방사 그라디언트 #1a1630 → #0b0d17 → night(`style.css`:40). 전장 줄은 `rotateX(7deg)`(SG 2.10).
- **전장 성물**(SG 2.11): 소각장 `img/ui/pyre/pyre_{back,fire,front}.png`, 에테르 `img/ui/ether/ether_back.png?v=5` · `ether_front.png`(크기 287) + SVG 결정, 심장 `img/ui/life/heart_{glass,blood,top}.png`(`--cut` 자르기), 깃발 `img/ui/emblem/{id}.png?v=2` · `img/ui/banner/{id}.png?v=1`.
- **연출 단계:** `applyFx` IJ:28이 html 클래스, `css/nopulse.css` 토글, `css/mobile-lite.css`.

## 10. 안드로이드 뒤로 · 세로 화면
- **BackNav**(RJ:88-119): http(s)에서만(:89) — 안드로이드 앱 껍데기는 `MainActivity`가 따로(:10). 믿을 수 있는 누름 · 키가 지킴 기록을 둘까지 넣음(`eth` 0–2, :92-98, :127-129). `popstate` → `pop`(:100-113) 차례: ① 맨 위 `.modal-wrap` 닫기 ② `.result`가 보이면 무시 ③ 끝나지 않은 판이면 `surrender()`(확인 창) ④ 아니면 `App.back` → Esc → 2.5초 안에 한 번 더 누르면 나감(`leave` :114).
- **이어하기**(RJ:22-86): 컴퓨터 판은 `pagehide`/`visibilitychange`에 시드와 `vlog`를 localStorage에 저장(:122-123), 12시간(`MAX_MS`) 뒤 버림. `boot`가 속도 0으로 다시 두고(`G.ffwd`) `live`(:60)에서 손을 넘김. 멀리건 중에 나갔으면 그대로 시작, 코인 맞붙음 중이면 그 전투는 다시 던지기 없이 끝남. 온라인은 방에 다시 붙음(:74-85).
- **`mobile.js`:** `AppUI` / `appui`(MJ:17-35, 설정 `etherion.pref.layout2`). 폰/앱 알아보기(:36-47): `file:///android_asset/` · iOS 껍데기 · 거친 포인터 + 화면 720 미만 → 클래스 `appui` · `mobile` · `fx-lite` · `fx-low` · `app` · `ios` · `standalone`(:43-54). 화면 맞춤(:49-75): `LEVELS` m 720 / l 620(기본) / xl 580, 가로 폭 = W × H0 / H. 세로 덮개 `rotateAsk`(:79-89) "폰을 가로로 돌려 주세요"(CSS `.rotate-ask`), 타이틀 · 로그인은 예외(`rot-free`). 브라우저는 첫 누름에 전체 화면 + `screen.orientation.lock("landscape")`(:95-106). `MobileFit.set`(:107-115). 안드로이드 앱은 AndroidManifest가 가로 고정(:8).
- **게임 쪽:** `isPhone` GJ:2804, `html.mobile`이면 코인 무대 크기 · 준비 완료 자리 · 아케이드 없음 · 폰 카드 뒷면이 바뀜. `DBL_TOUCH_MS` 300, BackNav는 터치에서 `pointerup`에만 켜짐(:128).

## 11. Core 밖에서 필요한 것
**Core `Data/*.json`에 있음:**
- `cards/{A1,A2,A3,B1,B2,B3,G1,G2,G3,_misc}.json`: id · type · name · group · faction · el · lv · up · a · d · h · co · cl · gift · flavor · kin · grade · special · unique · legend · base.
- `keywords.json`: ITEM_KW · ITEM_KW_SHORT · SPELL_KW · SPELL_BRIEF · UNIQUE_ABIL · RARE_AURA · ABIL_WHEN · ON_EQUIP_KW(CORE `Data/Keywords.cs`:105-131).
- `tables.json`: RETIRED_CARDS · GONE_CARDS · UNIQUE_ABIL_SHORT · UNIQUE_DECK_MAX · ABYSS · ELF_BOW_UNITS · FACTIONS · GROUPS(name · short · en · faction · role · el · glyph · color · ai · motto · blurb) · STAT_KO · PIN_KO · PIN_MARK · PIN_KO_KEYS · STAT_ICON ⚔⛨♥ · SP_ABIL_NAMES · ABIL_CAP · ABIL_SLOT_KEYS · ITEM_KW_GEN · COIN_NOTE · CLASS_NAMES · GRADES · CARD_GRADES · DECK_GRADE_PT.
- `rules.json`: deckSize · maxCopies · startLife · lifeCap · handSize · slots · essence · maxCrystals · crystalsPerTurn · coinP.
- `decks.json`: STARTER_DECKS · HARD_DECKS. `manifest.json`.

**Core C# 코드에 있음(JSON 아님):** `GRANT_KO`(CORE `Engine/Engine.Hurt.cs`:141), `A1_CURSE` 이름 · 도움말(`Engine/Engine.V395.cs`:93), 키워드 · 꼬리표 글 만들기(`Data/CardFns.cs`, 예 :144), `Engine.CoinGroups`, 걸음 `logs` 글.

**Core에 없음(웹만):**
- `ELEMENTS` 이름 · 문양 · 색(`js/cards.js`:42-53), `AURA_EFF_KO` / `AURA_AB_KO`(GJ:2392-2393), `roundOf`(GJ:103).
- 코인 면 SVG `COIN_CREST` / `COIN_BACK`(`js/screens.js`의 `SIGIL` / `SEATS` 필요), 총 문양 `GUN_SVG`(GJ:4064).
- 마법 테마 표(`spellfx.js` `KIND_OF_EL` / `THEME_BY_NAME`), 깃발별 `SpellScene` 장면, `FXArt` 덮개 목록(`tools/art/fx_overlays.json`).
- 모든 그림: `img/cards`(+ `art_index.js`), `img/ui/{frames,pips,ether,pyre,life,deck,emblem,banner,battle,emote}`, `img/fx/*.webp`.
- 모든 소리: `audio/sfx`(+ `index.json`), 카드별 소리 표, `audio/bgm`.
- 모든 화면 글: 한국어가 GJ에 박혀 있음(띠 · 창 · 코인 글 · 알림 · `GUIDE_TIPS` · `showRules` · `CrysHint`). 번역 `js/i18n/{cards,ui}.{en,ja,zh}.js` · `glossary.js` · `js/i18n.js`.
- 박자: `PACE` · `FX_OFF_PACE` · `SPEEDS` · `DRAW_T` · `FEEL.t` · `TURN_LIMIT_MS` · `MULL_LIMIT_MS` · `COIN_*` · `REFLIP_LIMIT_MS` · `HARM_GAP` · `READY_GUARD_MS` · `DBL_MS` · `SH_STAGGER`.
- 플레이어 정보(명판 이름 · 깃발 · 전적, `Store`), 경제 · 금화(`econBreak`) · 보상 · 퀘스트 처치 수, `BLog`, `Online`, `Arcade`, `Emote`(12, `img/ui/emote`), `Notice`.

**Core 주석에 이미 적힌 차이:** C# `Reorder`는 모든 판에서 `vlog`를 남김(Misc.cs:31-34). C# `ReflipRand`는 늘 시드 식(Coins.cs:17-18). C# `RunCombat`의 다시 던지기 묻기는 수 원천을 통해 동기식(Combat.cs:74-78).
