/* ETHERION 서버 봇 — 사람이 지은 것 같은 닉네임 · 방 제목 · 짧은 말 (2026-12-01)
   지킬 것: 눈에 띄는 규칙이 없게. 번호 · 같은 꼬리말 · 같은 길이 · 같은 틀이 되풀이되지 않도록 여러 틀에서 고르고 조각을 섞는다.
   rnd는 0~1 난수 함수(없으면 Math.random). 판 결과와 상관없는 꾸밈이라 Math.random을 써도 된다. */
"use strict";

const pick = (a, r) => a[Math.floor(r() * a.length)];
const chance = (p, r) => r() < p;

/* ---------- 닉네임 ---------- */
const KO_NOUN = ["고양이", "달빛", "새벽", "별빛", "겨울", "바람", "여우", "늑대", "감자", "고구마", "라떼", "모카", "초코", "딸기", "복숭아", "구름", "하늘", "은하", "단풍", "눈송이", "파도",
  "호랑이", "너구리", "펭귄", "수달", "곰돌이", "토끼", "부엉이", "까마귀", "참새", "고래", "해파리", "소금빵", "붕어빵", "호떡", "만두", "김밥", "떡볶이", "녹차", "레몬", "자몽", "귤",
  "체리", "망고", "보리", "콩떡", "연필", "지우개", "안개", "노을", "벚꽃", "장미", "민트", "솜사탕", "젤리", "마카롱", "도토리", "다람쥐", "고슴도치", "치즈", "버터", "꿀벌", "반딧불",
  "용", "기사", "마법사", "검객", "궁수", "방랑자", "나그네", "수호자", "그림자", "칼날", "불꽃", "번개", "얼음", "서리", "폭풍", "심연", "황혼", "여명"];
const KO_ADJ = ["졸린", "배고픈", "작은", "푸른", "하얀", "검은", "붉은", "조용한", "느린", "빠른", "용감한", "수상한", "귀여운", "말랑한", "차가운", "따뜻한", "행복한", "심심한", "떠도는", "잠든",
  "외로운", "반짝이는", "어설픈", "엉뚱한", "소심한", "무서운", "착한", "신난", "멍때리는", "전설의", "초보", "늦잠자는"];
const KO_GIVEN = ["민준", "서연", "지호", "하린", "도윤", "수아", "예준", "지유", "시우", "하윤", "주원", "서윤", "건우", "채원", "우진", "지민", "현우", "유나", "태윤", "다은", "승현", "소율",
  "재원", "나연", "준서", "윤아", "하준", "가은", "은우", "세아", "정우", "연우", "민서", "동현", "혜원", "성민", "지훈", "수빈", "태현", "아린"];
const KO_SOLO = ["하루", "단비", "보람", "여름", "가을", "나비", "새솔", "누리", "한별", "소망", "다솜", "이슬", "봄비", "온새미", "미리내", "아라", "초롱", "라온", "해솔", "가람"];
const EN_WORD = ["night", "moon", "sun", "star", "frost", "ash", "ember", "storm", "rain", "mint", "choco", "lemon", "pixel", "byte", "nova", "luna", "sora", "haru", "rin", "neko", "kuma",
  "fox", "wolf", "raven", "owl", "crow", "tiger", "panda", "otter", "mango", "peach", "zero", "echo", "drift", "rune", "sage", "knight", "rogue", "blade", "spark", "void", "dusk", "dawn",
  "frog", "toast", "bean", "kiwi", "plum", "salt", "ink", "wave", "cloud", "leaf", "pine", "maple", "ghost", "lazy", "sleepy", "tiny", "blue", "red", "grey", "silver", "lucky"];
const EN_NAME = ["Kairos", "Lumen", "Aria", "Theo", "Nyx", "Orion", "Selene", "Rhea", "Felix", "Iris", "Juno", "Silas", "Mira", "Elio", "Vera", "Cyan", "Noel", "Asher", "Lyra", "Ezra",
  "Kai", "Remi", "Yuna", "Leon", "Ivy", "Hugo", "Nora", "Zane", "Cleo", "Arin"];
const ROMAN = ["minjun", "seoyeon", "jiho", "harin", "doyun", "sua", "jimin", "hyun", "taeyun", "dain", "junseo", "yuna", "hajun", "seah", "jungwoo", "minseo", "donghyun", "sungmin", "jihoon", "subin"];
const KO_SUFFIX_RARE = ["이", "쓰", "링", "짱", "냥", "몬", "군", "양"];
const JAMO = ["ㅇㅅㅇ", "ㅎㅅㅎ", "ㅋㅋㅋ", "ㅇㅂㅇ", "ㅁㅅㅁ", "ㅇㅁㅇ"];

function digits(r) {
  const k = r();
  if (k < 0.30) return String(Math.floor(r() * 10));
  if (k < 0.62) return String(10 + Math.floor(r() * 90));
  if (k < 0.82) return String(80 + Math.floor(r() * 26)).slice(-2);   // 태어난 해 같은 두 자리
  if (k < 0.92) return String(Math.floor(r() * 12) + 1).padStart(2, "0") + String(Math.floor(r() * 28) + 1).padStart(2, "0");
  return String(100 + Math.floor(r() * 900));
}
const cap = s => s.charAt(0).toUpperCase() + s.slice(1);
const NICK_FORMS = [
  [6, r => pick(KO_ADJ, r) + pick(KO_NOUN, r)],
  [5, r => pick(KO_NOUN, r) + pick(KO_NOUN, r)],
  [4, r => pick(KO_NOUN, r)],
  [3, r => pick(KO_NOUN, r) + digits(r)],
  [3, r => pick(KO_SOLO, r)],
  [2, r => pick(KO_GIVEN, r) + (chance(0.5, r) ? pick(KO_SUFFIX_RARE, r) : digits(r))],
  [2, r => pick(KO_NOUN, r) + pick(KO_SUFFIX_RARE, r)],
  [2, r => pick(KO_NOUN, r) + " " + pick(KO_NOUN, r)],
  [1, r => pick(KO_NOUN, r) + "의 " + pick(KO_NOUN, r)],
  [4, r => pick(EN_WORD, r) + pick(EN_WORD, r)],
  [3, r => pick(EN_WORD, r) + (chance(0.5, r) ? "_" : "") + digits(r)],
  [3, r => pick(EN_NAME, r)],
  [2, r => pick(EN_NAME, r) + digits(r)],
  [2, r => cap(pick(EN_WORD, r)) + cap(pick(EN_WORD, r))],
  [2, r => pick(ROMAN, r) + (chance(0.6, r) ? digits(r) : "")],
  [1, r => pick(ROMAN, r) + "_" + pick(EN_WORD, r)],
  [1, r => pick(EN_WORD, r) + "." + pick(EN_WORD, r)],
  [1, r => pick(EN_WORD, r).toUpperCase()],
  [1, r => pick(JAMO, r)],
  [1, r => pick(KO_GIVEN, r).charAt(0) + pick(EN_WORD, r)]
];
function weighted(forms, r) {
  const sum = forms.reduce((s, f) => s + f[0], 0);
  let x = r() * sum;
  for (const f of forms) { x -= f[0]; if (x <= 0) return f[1](r); }
  return forms[forms.length - 1][1](r);
}
const NICK_RE = /^[\p{L}\p{N}\p{M} _\-·.]+$/u;   // server.js NAME_RE와 같다
/* taken(이름) → 이미 있으면 true. 2~16자 · 쓸 수 있는 글자 · 겹치지 않음 */
function nickname(taken, rnd) {
  const r = rnd || Math.random;
  for (let k = 0; k < 200; k++) {
    let s = weighted(NICK_FORMS, r).trim();
    if (s.length < 2 || s.length > 16 || !NICK_RE.test(s) || /^(손님|필멸자|admin)/i.test(s)) continue;
    if (taken(s)) continue;
    return s;
  }
  return null;
}

/* ---------- 방 제목 ---------- */
const TITLE_BARE = ["한판 ㄱㄱ", "ㄱㄱ", "아무나", "아무나 와요", "빠른 대전", "한 판만", "드루와", "초보만", "초보 환영", "고수 환영", "심심하다", "덱 테스트", "연습 상대 구해요", "진지하게 한판",
  "가볍게 한판", "즐겜", "즐겜해요", "매너겜", "들어오세요", "1판", "놀아줘요", "새벽반", "점심 한판", "퇴근하고 한판", "자기 전에 한판", "오늘 첫판", "대전 구함", "상대 구합니다", "같이 해요",
  "덱 짰는데 봐주세요", "새 덱 시험", "연승중", "연패중 살려줘", "복수전", "하수입니다", "적당히 해요", "천천히 둬요", "빨리 둘게요", "누구든", "ㄱㄱㄱ", "레츠고", "gogo", "1v1", "gg",
  "come", "anyone?", "quick game", "아 심심해", "잠깐 한판", "한 판 더", "도전 받습니다", "실력 키우는 중", "등급 올리는 중", "점수 올려요", "아직 배우는 중", "룰 아직 헷갈림"];
const TITLE_TAIL = ["", "", "", "", "", "~", "!", "!!", "ㅋㅋ", "ㅎㅎ", "..", "...", " ㄱ", "?", " 요", " ㅠ"];
const FLAG_FORMS = [
  (r, f) => `${f} 덱 ${pick(["테스트", "연습", "시험중", "써봄", "처음 써봐요"], r)}`,
  (r, f) => `${f}${pick(["로 한판", " 하실분", " 상대 구함", " 쓰는 중"], r)}`,
  (r, f) => `${pick(["오늘은", "요즘", "이번엔"], r)} ${f}`
];
/* flagName = 내 깃발 이름(가끔 제목에 쓴다). 빈 글("")이면 서버가 "이름의 방"으로 붙인다 — 사람도 비워 두는 일이 많다 */
function roomTitle(flagName, rnd) {
  const r = rnd || Math.random;
  const k = r();
  if (k < 0.14) return "";
  let s;
  if (k < 0.24 && flagName) s = pick(FLAG_FORMS, r)(r, flagName);
  else { const b = pick(TITLE_BARE, r); s = b + (chance(0.35, r) ? pick(/^[\x20-\x7e]+$/.test(b) ? ["", "!", "?", "~", " :)", "!!"] : TITLE_TAIL, r) : ""); }
  if (chance(0.06, r)) s = s.replace(/\s+/g, "");
  return s.slice(0, 24);
}

/* ---------- 짧은 말 (드물게) ---------- */
const HELLO = ["ㅎㅇ", "안녕하세요", "하이", "ㅎㅇㅎㅇ", "반가워요", "hi", "잘 부탁해요", "ㅇㅇ ㄱㄱ", "안녕하세요~"];
const GG = ["gg", "ㅈㅈ", "GG", "gg~", "수고하셨어요", "잘했어요", "ㄱㅅ", "재밌었어요", "아깝다", "ㅋㅋ gg"];
const AGAIN = ["한판 더?", "한판 더 ㄱ?", "또 해요?", "한번 더", "ㄱㄱ 한판더"];
const BYE = ["가볼게요", "ㅂㅂ", "수고요", "이만", "다음에 또"];
const say = (kind, rnd) => pick({ hello: HELLO, gg: GG, again: AGAIN, bye: BYE }[kind] || HELLO, rnd || Math.random);

module.exports = { nickname, roomTitle, say };
