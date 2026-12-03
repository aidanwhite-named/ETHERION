#!/usr/bin/env node
/* ETHERION 월간 트래픽 안전차단기 (오라클 클라우드 무료 한도 10 TB 과금 방지)
   - vnstat 월간 외부 전송량(tx)을 5분마다 확인한다 (오라클 기준 1 TB = 10^12 bytes 보수적 계산).
   - 5 TB 도달 시: config.json의 mail 설정으로 경고 메일 1회 발송
   - 8 TB 도달 시: 요금(10 TB~) 발생 전에 Caddy(80/443) 자동 일시 중지 + 긴급 메일 발송 */
"use strict";
const fs = require("fs");
const path = require("path");
const tls = require("tls");
const crypto = require("crypto");
const { execFileSync } = require("child_process");

const CFG_FILE = path.join(__dirname, "config.json");
const STATE_FILE = path.join(__dirname, "data", "traffic_guard.json");
const TB = 1e12;

const cfg = JSON.parse(fs.readFileSync(CFG_FILE, "utf8"));
const g = Object.assign({ warnTB: 5, stopTB: 8, to: "lotate80@gmail.com" }, cfg.trafficGuard || {});

const raw = JSON.parse(execFileSync("vnstat", ["--json", "m"], { encoding: "utf8" }));
const now = new Date();
const year = now.getUTCFullYear(), month = now.getUTCMonth() + 1;
const ym = `${year}-${String(month).padStart(2, "0")}`;

let txBytes = 0;
for (const iface of raw.interfaces || []) {
  if (iface.name === "lo") continue;
  for (const m of (iface.traffic && iface.traffic.month) || []) {
    if (m.date && m.date.year === year && m.date.month === month) txBytes += Number(m.tx || 0);
  }
}
const txTB = txBytes / TB;
const txGB = txBytes / 1e9;

let st = {};
try { st = JSON.parse(fs.readFileSync(STATE_FILE, "utf8")); } catch (_) {}

const b64 = s => Buffer.from(s, "utf8").toString("base64");
const word = s => `=?UTF-8?B?${b64(s)}?=`;
async function sendAlert(subject, text) {
  const m = Object.assign({ host: "smtp.gmail.com", port: 465 }, cfg.mail || {});
  if (m.provider !== "smtp" || !m.user || !m.pass) { console.log("[guard]", subject, text); return; }
  const from = m.from || m.user;
  const msg = [
    `From: ${word("ETHERION 서버감시")} <${from}>`,
    `To: <${g.to}>`,
    `Subject: ${word(subject)}`,
    `Date: ${new Date().toUTCString()}`,
    `Message-ID: <${crypto.randomUUID()}@etherion>`,
    "MIME-Version: 1.0",
    "Content-Type: text/plain; charset=UTF-8",
    "Content-Transfer-Encoding: base64",
    "",
    b64(text).replace(/.{1,76}/g, "$&\r\n"),
    ""
  ].join("\r\n");

  const sock = tls.connect({ host: m.host, port: m.port, servername: m.host });
  const replies = [], waiting = []; let rest = "", fail = null;
  const settle = () => { while (waiting.length && (replies.length || fail)) { const w = waiting.shift(); replies.length ? w.resolve(replies.shift()) : w.reject(fail); } };
  const die = e => { fail = fail || e; settle(); };
  sock.setEncoding("utf8");
  sock.on("data", d => { rest += d; let i; while ((i = rest.indexOf("\n")) >= 0) { const line = rest.slice(0, i).replace(/\r$/, ""); rest = rest.slice(i + 1); if (line[3] !== "-") replies.push(line); } settle(); });
  sock.on("error", die);
  sock.setTimeout(15000, () => { die(new Error("timeout")); sock.destroy(); });
  const step = async (cmd, ok) => {
    if (cmd != null) sock.write(cmd + "\r\n");
    const line = await new Promise((res, rej) => { waiting.push({ resolve: res, reject: rej }); settle(); });
    if (!line.startsWith(ok)) throw new Error("SMTP " + line.slice(0, 3));
  };
  try {
    await step(null, "220");
    await step("EHLO etherion", "250");
    await step("AUTH PLAIN " + b64(`\0${m.user}\0${m.pass}`), "235");
    await step(`MAIL FROM:<${from}>`, "250");
    await step(`RCPT TO:<${g.to}>`, "25");
    await step("DATA", "354");
    await step(msg + ".", "250");
    await step("QUIT", "221").catch(() => {});
  } finally { sock.destroy(); }
}

(async () => {
  if (process.argv.includes("--status")) {
    console.log(`이번 달(${ym}) 외부 전송량: ${txGB.toFixed(2)} GB (${txTB.toFixed(4)} TB) / 경고 ${g.warnTB} TB · 자동정지 ${g.stopTB} TB (오라클 무료 10 TB)`);
    return;
  }
  if (txTB >= g.stopTB && st.stoppedMonth !== ym) {
    execFileSync("sudo", ["systemctl", "stop", "caddy.service"]);
    execFileSync("sudo", ["systemctl", "disable", "caddy.service"]);
    st.stoppedMonth = ym;
    fs.mkdirSync(path.dirname(STATE_FILE), { recursive: true });
    fs.writeFileSync(STATE_FILE, JSON.stringify(st, null, 2));
    await sendAlert(
      `[ETHERION 긴급차단] 월 트래픽 ${txTB.toFixed(2)}TB 도달 — 과금 전 외부 접속 일시 중지됨`,
      `이번 달(${ym}) 서버 외부 전송량이 ${txTB.toFixed(2)} TB (${txGB.toFixed(0)} GB)에 도달했습니다.\n\n오라클 무료 한도(10 TB)를 넘어 요금이 발생하기 전에 웹 관문(Caddy 80/443)을 자동으로 일시 중지했습니다.\n서버 안의 게임 데이터는 안전하게 보존되어 있습니다.\n\n다시 열려면 맥 터미널에서 아래 명령을 실행하세요:\n  ./tools/deploy_oci.sh resume\n`
    );
  } else if (txTB >= g.warnTB && st.warnedMonth !== ym) {
    st.warnedMonth = ym;
    fs.mkdirSync(path.dirname(STATE_FILE), { recursive: true });
    fs.writeFileSync(STATE_FILE, JSON.stringify(st, null, 2));
    await sendAlert(
      `[ETHERION 트래픽 알림] 월 트래픽 ${txTB.toFixed(2)}TB 도달 (무료 한도의 50%)`,
      `이번 달(${ym}) 서버 외부 전송량이 ${txTB.toFixed(2)} TB (${txGB.toFixed(0)} GB)에 도달했습니다.\n\n${g.stopTB} TB에 도달하면 과금(10 TB) 전에 자동으로 외부 접속을 일시 중지합니다.\n`
    );
  }
})().catch(e => { console.error("[traffic_guard]", e.message); process.exit(1); });
