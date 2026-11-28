# 입장 배경(타이틀 그림) · 앱 아이콘 · 이모티콘 — 그림 프롬프트 (2026-11-28)

GPT(이미지) · Gemini에 그대로 붙여 넣는 프롬프트 세 장이다. 서사는 `docs/WORLD.md`(1 · 3 · 4 · 7 · 11장), 그림 규칙은 `docs/STYLE_GUIDE.md`(2.10 · 2.12 · 2.17 · 6.6 · 6.8 스페셜 등급 줄)를 따른다.

- 받은 그림은 아래 파일 이름으로 저장하고 Claude에게 "타이틀 그림(앱 아이콘 · 이모티콘) 넣어 줘"라고 하면 된다.
- 2026-11-28 세 장 모두 받아 넣었다(STYLE_GUIDE v6.47, CHANGELOG "대전 중 이모티콘 · 새 입장 배경 · 새 앱 아이콘"). 다시 받을 때: 타이틀은 워터마크를 지우고 16:9로 잘라 `title_art.jpg`(3840×2160) · `title_art_m.jpg`(1920×1080), 이모티콘은 `python tools/art/emote_slice.py <시트>`.

---

## 1. 입장 배경 — `img/title/title_art.jpg` (3840×2160)

### 무엇을 그리나 (사용자, 2026-11-28)
- **절대자 셋(거인 · 신 · 용)** 을 스페셜 카드처럼 화려하고 강력하게. 배치는 2.10 그대로 — 왼쪽 거인 · 가운데 위 신 · 오른쪽 용. 셋은 동격이고 서로 싸우지 않는다(힘은 바깥으로, 보는 사람 쪽으로).
- **절대자 셋 위의 존재 = 근원신 아르케**(등급 0), 실루엣으로만. 아르케는 모습으로 그리지 않는 것이 규칙이라(상징 = 빈 원) **별이 조금 성긴 자리로만 보이는 윤곽 + 얼굴 자리의 빈 원**으로 그린다. 눈 · 얼굴 · 손 없음.
- **미지의 존재 하나 = 바깥(공허)의 것**, 힌트로만. 동쪽(오른쪽) 지평선의 빈 땅에 선, 이 세계의 것이 아닌 각진 기하학 실루엣. 빛 · 색 · 룬이 없고 에테르 불티가 그 둘레에서 끊긴다(공허는 에테르가 아니다, WORLD 7 · 12장).
- 아래 = 필멸의 땅(용광로 불빛 · 거목 · 흰 첨탑 · 땅에 누운 칠룡의 고리, 동쪽 한 자리 빔).
- **ETHERION 로고는 지금처럼 그림 안, 한가운데**(가로 49% · 세로 50% = `TITLE_ART.focus`). 그래야 파일만 바꾸면 된다.
- 지난 그림의 고칠 점: 거인이 수염 난 노인으로 나왔다 → 수염 · 주름 없음을 못박음.

### 크기
- 16:9 가로, **3840×2160**. AI가 그 크기를 못 주면 가장 큰 16:9로 받아 키운다(업스케일). 폰용(`title_art_v2.jpg`, 로고가 세로 80% 자리)은 받은 뒤 따로 맞춘다.

### 프롬프트 (영어 — 그대로 붙여 넣기)

```
Dark fantasy game title key art for the card game ETHERION, painterly digital painting, rich brushwork, dramatic lighting, theme: night sky and golden runes. 4K UHD: exactly 16:9 landscape, 3840x2160 pixels, extremely detailed, one continuous painting from edge to edge.

Subject: the three Absolutes of the world — a Giant (the world's body), a God (the world's will) and a Dragon (the world's power) — three equals revealed in full glory over a night continent. They do not fight and do not face each other as enemies; each shows its power outward, toward the viewer. Each is painted like the highest-grade "special" card of the game: sacred, transcendent, world-shaking; light bursting from the being itself in its own colour; several golden rune rings orbiting behind and around it at different angles; a pillar of light splitting the sky; divine crimson-rose (#ff4d73) and gold light with ether sky-blue (#8fdcff) sparks as accents (about 30% of the light); a body made of its own power, intricate gold filigree, cathedral-level detail; the whole outline crisp in front of its glow.

- Left third — the Giant (copper #d4893a): a colossal primordial stone titan as vast as the mountain range, rising half out of it, one fist driving up out of the ground and the other pressing down a ridge, rock sliding off his shoulders. No armour. Ageless, powerful, youthful build; sharp chiselled rock face, strong jaw and brow; NO beard, no wrinkles, not an old man. A crown of angular stones like a castle tower, eyes burning like furnaces, a blazing copper heart-fire in his chest whose light pours through the cracks of his body as three ore veins — bone grey #9ea3b3, dark blood red #b31a1f, breath blue #61a8ff. His spine continues as the mountain range off the left edge; clouds hang at his shoulders; beside his fist a fortress, scaffolds and tiny forge lights look like ants.
- Upper centre — the God (violet #a57ae6 with gold #f6e2a8): a colossal faceless figure in long robes floating in the sky, as large and majestic as the other two, both arms opened wide, sending down will as a shaft of white-gold light. Behind the head three halo rings and long golden rays framing a five-pointed star (one point up, violet lines, golden dots at the points); two violet orbits wrap diagonally around the body; the hem of the robes dissolves into starlit mist. No golden armour, no weapon.
- Right third — the Dragon (green #6fae55): an immense dragon rearing with both wings spread wide, long coiled body, head turned toward the centre, jaws parted with seven-coloured elemental light rising from its throat. Along the nape of its neck seven blazing gemstones from head to tail: earth #b88a5a, wind #9fe3d6, fire #ff6b3d, water #4fb3ff, forest #58b85f, metal #a9b4c2, lightning #ffd84a; their seven colours streak along its scales and wing membranes.

Above all three — the One beyond them (a hint, a silhouette only): filling the whole top of the sky behind the God's halo, far larger than the three together, the faint outline of the head and shoulders of a vast cloaked presence. It has no features and no light of its own: it is only a shape where the stars are slightly thinner, edged by a hair-thin line of pale gold dust. Where its face would be there is a perfect empty circle — one thin pale-gold ring (#f3dfa6) with nothing inside but starless dark. Very low contrast (about 10-15%): a viewer notices it only on a second look. Do not draw eyes, a face, hands or a body.

Far right, at the horizon — the Unknown (a hint, barely visible): beyond the dragon's wing the land drains into colourless grey haze. Standing in that haze, one tall silhouette that does not belong to this world: hard-edged and geometric, too straight, like a faceted metal monolith that might be a creature or a machine. It is visible only as a flat dark-grey shape (edge #6d6a80) where the stars and mist are missing; no glow, no runes, no colour, and the drifting ether sparks stop and leave an empty gap around it. Small (about 6% of the image height), low contrast, never a focal point.

Below — the mortal world at night, small and dark: left, forge and mine lights in copper; centre, one great tree and a cluster of thin white spires with tiny lights; right, a wide plain with a ring of seven small lights in the seven gem colours lying on the ground, the eighth place on its eastern (right) side empty.

Logo: in the exact centre of the image (horizontal 49%, vertical 50%), the single word "ETHERION" in large engraved serif capitals of polished gold with a dark bevel, a thin gold line and a small four-pointed star beneath it. Spelled exactly E-T-H-E-R-I-O-N, on one line, nothing else written anywhere. Keep the area behind the logo darker and calmer so it reads.

Composition: Giant left, God upper centre, Dragon right, the vast empty-circle silhouette above them, the logo in the centre, the world along the bottom. Keep the bottom 22% dark and quiet (a subtitle and a start button sit there) and keep all important shapes away from the outer 6% of every edge (the image is cropped to fit screens).

Colour: very dark night-blue base (#07080d to #101830); copper, violet-gold and green at full jewel intensity for the three; gold #d9b46a runes; ether sky-blue #8fdcff sparks.

No other text, no letters, no numbers, no UI frame, no border, no watermark, no signature. Not photorealistic, no bold cartoon outlines, no golden armour, no battle between the three, no bright white background.
```

**로고 없이 받을 때** — `Logo:` 문단을 아래로 바꾼다. 이 경우 게임의 코드 로고(`js/logo.js`)를 타이틀에 다시 켜야 한다.

```
No logo and no text anywhere. Keep a calmer, darker band across the centre (horizontal 25-75%, vertical 42-60%) — the game draws its logo there.
```

### 확인할 것 (받은 뒤)
- [ ] 왼쪽 거인 · 가운데 위 신 · 오른쪽 용, 셋이 싸우거나 노려보지 않는다
- [ ] 셋이 스페셜 카드만큼 화려하다(제 색으로 타오름 · 금빛 룬 고리 여러 겹 · 빛기둥) — 그래도 윤곽이 또렷하다
- [ ] 거인에 수염 · 주름이 없다
- [ ] 맨 위의 빈 원 실루엣과 오른쪽 지평선의 각진 실루엣이 **두 번 봐야 보인다**(한눈에 보이면 너무 세다) — 얼굴 · 눈이 그려지지 않았다
- [ ] 로고 철자 ETHERION, 가운데, 다른 글자 없음
- [ ] 아래 22%가 어둡다(부제 · 시작 단추 자리)

---

## 2. 앱 아이콘 — `img/app/icon-512.png` · `icon-192.png` · `apple-touch-icon.png` · `desktop/icon.*` · `android/…/ic_launcher*`

### 무엇을 그리나
- **에테리온 문장**(2.12, WORLD 11장) 하나. 세 겹의 재료가 다르다 — 바깥 거인의 돌 일곱 · 고리에 용의 보석 일곱(동쪽 빈 홈) · 안쪽 신의 다섯 꼭짓점 별 · 한가운데 아르케의 빈 원. 지금 아이콘과 같은 상징을 보석 박힌 성물처럼 더 깊게 그린다.
- 1:1, 1024×1024, 네 귀까지 채운 정사각(둥근 모서리는 OS가 자른다). 문장은 가운데 66% — 안드로이드 적응형 · maskable에서 잘리지 않는다.

### 프롬프트

```
App icon for the dark fantasy card game ETHERION. Square 1:1, 1024x1024, full-bleed (no rounded corners, no drop shadow, no border — the operating system cuts the shape). Painterly digital painting with crisp, simple shapes that still read at 48 px.

Subject: one round emblem floating in the centre — the sigil of the world, built in layers of different materials like a jewelled relic:
- outer rim: seven wedge-shaped blocks of carved stone set in a copper band (#d4893a, dark core #3a2412), evenly spaced, one at the top;
- middle: a thin gold ring (#d9b46a) carrying seven round glowing gems at compass positions — north earth #b88a5a, north-east wind #9fe3d6, south-east fire #ff6b3d, south water #4fb3ff, south-west forest #58b85f, west metal #a9b4c2, north-west lightning #ffd84a — and at the east (right) position an empty dark socket with no gem;
- inside: a five-pointed star drawn in lines of violet light (#a57ae6), one point up, with small gold dots (#f6e2a8) at the points;
- dead centre: a perfect empty circle — a thin pale-gold ring (#f3dfa6) with only darkness inside, a soft ether sky-blue (#8fdcff) glow leaking from behind it.
Light: the gems and the star glow from within; soft gold rim light on the stone; a faint burst of ether sparks behind the emblem.
Background: very dark night blue (#07080d to #101830) with a few fine stars, darker toward the corners.
Composition: the emblem is centred and fills about 66% of the width; nothing important outside the central 80%.

No text, no letters, no numbers, no question mark, no frame, no watermark. Not photorealistic, no flat vector look, no bold cartoon outlines.
```

### 확인할 것
- [ ] 돌 일곱 · 보석 일곱 + 동쪽 빈 홈 · 다섯 꼭짓점 별(위가 꼭짓점) · 가운데 빈 원(속에 아무것도 없음)
- [ ] 48px로 줄여도 고리 · 별 · 빈 원이 보인다
- [ ] 문장이 가운데 66% 안에 있다

---

## 3. 이모티콘 12개 (4×3 한 장) — `img/ui/emote/emote_01.webp` … `emote_12.webp`

### 무엇을 그리나
- 세 절대자의 **꼬마 모습 셋**이 감정을 맡는다 — 꼬마 거인(돌 · 구리빛 금 · 어깨의 소나무) · 꼬마 용(초록 · 목덜미 보석 일곱) · 꼬마 신(보라 두건, 얼굴 없이 금빛 눈 두 점 · 별 후광).
- 세계관 농담: 거인은 잔다(12) · 다 함께 드는 것은 에테리온 금화(11).
- 4×3 한 장으로 받아 12칸으로 자른다. 투명 바탕, 안 되면 단색 자홍 `#ff00ff`(게임 색에 없는 색 — 잘라 내기 쉽다).
- 글자는 넣지 않는다(뜻은 게임이 말풍선 · 이름으로 붙인다).

| # | 누구 | 뜻 | # | 누구 | 뜻 |
|---|---|---|---|---|---|
| 1 | 용 | 안녕 | 7 | 용 | 엉엉 · 졌다 |
| 2 | 신 | 잘 부탁해 | 8 | 거인 | 화남 |
| 3 | 거인 | 좋은 수! | 9 | 용 | 미안 |
| 4 | 용 | ㅋㅋ | 10 | 신 | 고마워 |
| 5 | 거인 | 헉 | 11 | 셋 | 승리 · 수고했어 |
| 6 | 신 | 생각 중 | 12 | 거인 | 기다림 · 졸림 |

### 프롬프트

```
Emoticon sticker sheet for the dark fantasy card game ETHERION. One image, 4 columns x 3 rows = 12 separate stickers on an even grid with clear gaps, each sticker centred in its own square cell, nothing crossing between cells. 4:3 landscape sheet, as large as possible. Transparent background (if transparency is not possible: one flat solid magenta #ff00ff background, no gradient, no shadows on it).

Style: cute chibi mascots (big head, small body, about two heads tall), soft painterly shading, big clear expressions, simple bold shapes that read at 48 px, a thin warm-gold rim light around each figure instead of a black outline. The same three characters in every cell, always drawn the same way:
- GIANT: a small round stone titan, grey-brown rock body with glowing copper (#d4893a) cracks, a little crown of angular stones, round ember-orange eyes, a tiny pine tree and a patch of moss on one shoulder. No beard.
- DRAGON: a baby dragon with green (#6fae55) scales, small wings, stubby horns, big eyes, and a row of seven tiny coloured gems down its neck (brown, mint, orange, blue, green, silver, yellow).
- GOD: a small floating hooded figure in a violet (#a57ae6) robe with no face — only two soft gold light-dot eyes in the dark of the hood — and a small gold five-pointed star halo behind the head; the robe hem fades into sparkles.

Cells, left to right, top to bottom:
1. DRAGON waving one paw, happy (hello).
2. GOD bowing politely with sleeves together, halo tilted (pleased to meet you).
3. GIANT giving a big thumbs-up, eyes shining (good move).
4. DRAGON rolling on its back laughing, tiny puffs of wind (laughing).
5. GIANT shocked, eyes wide, pebbles jumping off his head (surprise).
6. GOD thinking, one sleeve at its chin, three small star dots circling the halo (thinking).
7. DRAGON crying big blue tears, ears down (sad, I lost).
8. GIANT angry, cheeks puffed, copper fire flaring from the cracks and steam rising from his crown (angry).
9. DRAGON bowing its head low, paws together, one sweat drop (sorry).
10. GOD holding out a small glowing heart made of gold starlight (thank you).
11. GIANT, DRAGON and GOD together lifting one big gold coin stamped with a ring-and-star emblem, sparkles around (victory, good game).
12. GIANT curled up asleep like a little hill, the pine tree on his shoulder, small sleep bubbles (waiting, sleepy).

Colour: night-blue shadows, gold highlights, ether sky-blue (#8fdcff) sparkles as the shared accent.
No text, no letters, no numbers, no "zzz", no writing in bubbles, no frame lines between cells, no watermark.
```

**한 칸만 다시 받을 때** — 받은 시트를 함께 넣고: `Same three characters and the same style as the attached sheet. Draw only one sticker, centred, square 1:1, transparent background: [칸 설명 한 줄].`

### 확인할 것
- [ ] 12칸이 서로 겹치지 않고, 세 꼬마가 칸마다 같은 모습이다
- [ ] 48px로 줄여도 표정이 읽힌다
- [ ] 글자가 없다
