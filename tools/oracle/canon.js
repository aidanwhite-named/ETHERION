/* ETHERION 정답 묶음의 정규 JSON — canon(value) -> string
   같은 값이면 늘 같은 글이 나와야 C#(Task 6 CanonWriter)과 글자 단위로 견줄 수 있다. 규칙:
     - 객체 열쇠는 UTF-16 코드 단위 순으로 정렬한다(JS 기본 sort · C# string.CompareOrdinal).
     - 값이 undefined인 속성은 뺀다. null은 남긴다. 배열 안의 undefined(빈 칸)는 JSON처럼 null.
     - NaN · ±Infinity는 null, -0은 0.
     - 정수는 소수점 없이, 정수가 아닌 수는 JS String(x)(가장 짧게 되돌아오는 꼴). 이 범위에서는 지수 꼴이 나오지 않는다.
     - 0이 아닌 수가 |x| < 1e-6 또는 |x| >= 1e21이면 던진다(지수 꼴 · 정밀도 문제를 정답에 넣지 않는다).
     - 문자열은 JSON.stringify 그대로: " \ 와 U+0000~U+001F만 이스케이프(\b \f \n \r \t, 나머지 \u00XX 소문자),
       짝 없는 서로게이트는 \udXXX, 한글 · 그 밖의 글자는 그대로. 공백은 넣지 않는다.
     - JSON으로 옮길 수 없는 값(함수 · 심볼 · BigInt · Map · Set · Date · 클래스 객체 · 순환)은 던진다 — 조용히 버리지 않는다.
       (vm 문맥 안의 값도 받는다: 객체는 내부 태그와 프로토타입 사슬로 본다)
   raw(json): 이미 canon으로 만든 글을 그대로 끼워 넣는다(긴 상태를 사건마다 미리 굳혀 둘 때). 안의 글은 다시 보지 않는다. */
"use strict";

class Raw { constructor(s) { if (typeof s !== "string") throw new Error("canon.raw: 글이 아니다"); this.s = s; } }
const raw = s => new Raw(s);

const tagOf = v => Object.prototype.toString.call(v);
function isPlainObject(v) {
  if (tagOf(v) !== "[object Object]") return false;
  const p = Object.getPrototypeOf(v);
  return p === null || Object.getPrototypeOf(p) === null;   // 보통 객체(다른 realm의 Object.prototype 포함)
}

function num(x, where) {
  if (!Number.isFinite(x)) return "null";
  if (x === 0) return "0";   // -0도
  const a = Math.abs(x);
  if (a < 1e-6 || a >= 1e21) throw new Error(`canon: ${where}의 수 ${x}는 정규 범위 밖(0이 아닌 |x| < 1e-6 또는 |x| >= 1e21)`);
  return String(x);
}

function canon(value) {
  if (value === undefined) throw new Error("canon: 맨 위 값이 undefined");
  const stack = [];
  const enc = (v, where) => {
    if (v instanceof Raw) return v.s;
    if (v === null) return "null";
    switch (typeof v) {
      case "string": return JSON.stringify(v);
      case "number": return num(v, where);
      case "boolean": return v ? "true" : "false";
      case "object": break;
      default: throw new Error(`canon: ${where}에 JSON이 아닌 값(${typeof v})`);
    }
    if (stack.includes(v)) throw new Error(`canon: ${where}에 순환 참조`);
    stack.push(v);
    let out;
    if (Array.isArray(v)) {
      const parts = [];
      for (let i = 0; i < v.length; i++) parts.push(v[i] === undefined ? "null" : enc(v[i], `${where}[${i}]`));
      out = "[" + parts.join(",") + "]";
    } else {
      if (!isPlainObject(v)) throw new Error(`canon: ${where}에 보통 객체가 아닌 값(${tagOf(v)})`);
      const parts = [];
      for (const k of Object.keys(v).sort()) {
        const x = v[k];
        if (x === undefined) continue;
        parts.push(JSON.stringify(k) + ":" + enc(x, `${where}.${k}`));
      }
      out = "{" + parts.join(",") + "}";
    }
    stack.pop();
    return out;
  };
  return enc(value, "$");
}

module.exports = { canon, raw, Raw, isPlainObject };
