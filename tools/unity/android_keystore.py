#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ETHERION 안드로이드 서명 열쇠 → Unity가 쓰는 열쇠 파일 (7단계 Task 3 출시 포장)

지금 앱(WebView APK, com.etherion.game)은 android/signing/etherion-key.json(RSA n · e · d + 인증서)으로 서명한다
(tools/android/build_apk.py가 직접 서명). Unity(Gradle)는 자바 열쇠 파일(.keystore)만 받으므로 같은 열쇠를 PKCS12 열쇠 파일로 옮긴다.
같은 열쇠로 서명해야 폰에 깔린 지금 앱 위로 덮어 깔리고, Play 앱 서명에도 같은 열쇠를 올릴 수 있다(설계 6.6).

  python3 tools/unity/android_keystore.py [--out android/signing/etherion-release.keystore]

암호는 묻는다(화면에 나오지 않음) — 또는 환경 변수 ETHERION_KEYSTORE_PASS. 암호는 어디에도 쓰지 않는다.
결과 파일은 android/signing/ 아래(.gitignore — git에 넣지 않는다). 별칭(alias)은 "etherion", 열쇠 암호 = 열쇠 파일 암호.
출시 빌드(build.py release android)가 이 파일과 ETHERION_KEYSTORE_PASS를 쓴다.
쓰는 것: openssl(맥 기본) · Unity에 든 OpenJDK keytool(지문 확인).
"""
import base64
import getpass
import json
import math
import os
import random
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SRC = os.path.join(ROOT, "android", "signing", "etherion-key.json")
ALIAS = "etherion"


def num(v):
    if isinstance(v, int):
        return v
    s = str(v).strip()
    return int(s, 16) if all(c in "0123456789abcdefABCDEF" for c in s) else int(s)


def factor(n, e, d):
    """n · e · d로 p · q 찾기(표준 확률 방법)."""
    k = d * e - 1
    t = 0
    while k % 2 == 0:
        k //= 2
        t += 1
    rnd = random.Random(1)
    for _ in range(1000):
        g = rnd.randrange(2, n - 1)
        x = pow(g, k, n)
        for _ in range(t):
            y = pow(x, 2, n)
            if y == 1 and x != 1 and x != n - 1:
                p = math.gcd(x - 1, n)
                return p, n // p
            x = y
    raise SystemExit("android_keystore: 열쇠를 풀지 못함(n · e · d가 맞지 않음)")


def der_len(n):
    if n < 0x80:
        return bytes([n])
    b = n.to_bytes((n.bit_length() + 7) // 8, "big")
    return bytes([0x80 | len(b)]) + b


def der_int(v):
    b = v.to_bytes(max(1, (v.bit_length() + 8) // 8), "big")
    return b"\x02" + der_len(len(b)) + b


def pkcs1(n, e, d, p, q):
    body = b"".join(der_int(x) for x in (0, n, e, d, p, q, d % (p - 1), d % (q - 1), pow(q, -1, p)))
    return b"\x30" + der_len(len(body)) + body


def pem(tag, der):
    b = base64.b64encode(der).decode()
    return "-----BEGIN %s-----\n%s\n-----END %s-----\n" % (tag, "\n".join(b[i:i + 64] for i in range(0, len(b), 64)), tag)


def keytool():
    ver = None
    with open(os.path.join(ROOT, "unity", "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8") as h:
        for line in h:
            if line.startswith("m_EditorVersion:"):
                ver = line.split(":", 1)[1].strip()
    k = "/Applications/Unity/Hub/Editor/%s/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool" % ver
    return k if os.path.exists(k) else "keytool"


def main(argv):
    out = os.path.join(ROOT, "android", "signing", "etherion-release.keystore")
    if "--out" in argv:
        out = os.path.abspath(argv[argv.index("--out") + 1])
    if not os.path.exists(SRC):
        sys.exit("android_keystore: 서명 열쇠가 없다 — " + SRC + " (원래 열쇠를 이 자리에 복사)")
    with open(SRC, encoding="utf-8") as h:
        k = json.load(h)
    n, e, d = num(k["n"]), num(k["e"]), num(k["d"])
    p, q = factor(n, e, d)
    if p * q != n:
        sys.exit("android_keystore: p · q가 n과 다름")
    cert = base64.b64decode(k["cert"])
    pw = os.environ.get("ETHERION_KEYSTORE_PASS") or getpass.getpass("열쇠 파일 암호(6자 이상, 잊지 말 것): ")
    if len(pw) < 6:
        sys.exit("android_keystore: 암호는 6자 이상")
    if not os.environ.get("ETHERION_KEYSTORE_PASS") and getpass.getpass("한 번 더: ") != pw:
        sys.exit("android_keystore: 두 암호가 다름")
    if os.path.exists(out):
        sys.exit("android_keystore: 이미 있다 — " + out + " (지우고 다시 하거나 --out으로 다른 자리)")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        kp, cp = os.path.join(tmp, "key.pem"), os.path.join(tmp, "cert.pem")
        with open(kp, "w") as h:
            os.chmod(kp, 0o600)
            h.write(pem("RSA PRIVATE KEY", pkcs1(n, e, d, p, q)))
        with open(cp, "w") as h:
            h.write(pem("CERTIFICATE", cert))
        env = dict(os.environ, ETHERION_KEYSTORE_PASS=pw)
        r = subprocess.run(["openssl", "pkcs12", "-export", "-inkey", kp, "-in", cp, "-name", ALIAS, "-out", out, "-passout", "env:ETHERION_KEYSTORE_PASS"], env=env)
        if r.returncode != 0:
            sys.exit("android_keystore: openssl pkcs12 실패")
    os.chmod(out, 0o600)
    r = subprocess.run([keytool(), "-list", "-v", "-keystore", out, "-storetype", "PKCS12", "-storepass:env", "ETHERION_KEYSTORE_PASS", "-alias", ALIAS],
                       env=dict(os.environ, ETHERION_KEYSTORE_PASS=pw), capture_output=True, text=True)
    fp = next((l.split(":", 1)[1].strip() for l in r.stdout.splitlines() if l.strip().startswith("SHA256:")), None)
    if r.returncode != 0 or not fp:
        sys.exit("android_keystore: keytool로 읽지 못함\n" + r.stdout + r.stderr)
    print("android_keystore: %s (별칭 %s)\n  인증서 SHA-256 %s\n  지금 앱(android/apk)의 서명과 같아야 덮어 깔린다." % (os.path.relpath(out, ROOT), ALIAS, fp))


if __name__ == "__main__":
    main(sys.argv[1:])
