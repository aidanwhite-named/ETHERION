/* Unity판 보충 사전 (7단계 Task 1) — export_i18n.js(Unity 사전)와 i18n_web.js(웹 번역기로 견주기)가 같이 쓴다.
   extra(lang, glossary, groups) → { "한국어": "번역" }: tools/unity/i18n_unity.js 손 번역 + 단체 기본 덱 이름("<단체 이름> 덱").
   웹 화면 글 사전(js/i18n/ui.<말>.js)에 같은 열쇠가 있으면 웹 것을 쓴다(덮어 쓰지 않음 — 웹과 똑같이 바꾸도록). */
"use strict";
const LI = { en: 0, ja: 1, zh: 2 };
const DECK = ["{0} Deck", "{0}デッキ", "{0}卡组"];
function extra(lang, glossary, groups) {
  const li = LI[lang], out = {};
  delete require.cache[require.resolve("./i18n_unity.js")];
  const U = require("./i18n_unity.js");
  for (const [k, arr] of Object.entries(U)) if (arr && arr[li]) out[k] = arr[li];
  for (const g of Object.values(groups || {})) {
    const n = glossary.TERM[g.name] && glossary.TERM[g.name][li];
    if (n) out[g.name + " 덱"] = DECK[li].replace("{0}", n);
  }
  return out;
}
module.exports = { extra };
