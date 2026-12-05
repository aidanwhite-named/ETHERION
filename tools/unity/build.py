#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ETHERION Unity 빌드 (tools/unity/build.py, 3단계 계획 Task 1 · "호스트 변경" 절 — 맥에서 짓는다)

  python3 tools/unity/build.py android|mac|ios|ios-sim|windows|all [--zip] [--server]
  python3 tools/unity/build.py release android|aab|mac|windows|pc|all     (7단계 Task 3 출시 포장 — 아래 "출시")

sync.py를 먼저 돌리고 Unity를 일괄 모드로 띄워 Etherion.EditorTools.Builder.Build<플랫폼>을 부른다.
--server 를 주면 tools/desktop/server.txt 의 서버 주소를 Imported/Resources/server.txt 로 넣어 빌드한 뒤 지운다.
  android  unity/Builds/Android/ETHERION-unitytest-<git 짧은 해시>.apk   (IL2CPP · ARM64)
  mac      unity/Builds/Mac/ETHERION.app                                  (IL2CPP · Apple Silicon + Intel) → 자체 검사를 돌려 PASS가 아니면 실패
  ios      unity/Builds/iOS/Xcode                                         (기기 SDK Xcode 프로젝트 — 서명은 7단계)
  ios-sim  unity/Builds/iOS-Sim/Xcode → xcodebuild로 시뮬레이터 앱(.app)까지
  windows  unity/Builds/Windows/ETHERION.exe                              (Mono · x86_64, 이 맥에서는 실행하지 않는다)
  all      android · mac · ios-sim · windows
출시(release): 앱 ID · 버전은 unity/release.json(지금 안드로이드 앱 com.etherion.game과 같은 ID, 버전 4.0.0 = versionCode 40000).
  서버 주소를 늘 넣고(--server), 결과는 unity/Builds/Release/<버전>/ 에 이름을 붙여 모은다 + SHA256SUMS.txt:
    ETHERION-<버전>-windows.zip · ETHERION-<버전>-mac.zip(서명 · 공증 없음) · ETHERION-<버전>.apk(직접 내려받기) · ETHERION-<버전>.aab(Play 스토어)
  안드로이드는 서명 열쇠 파일(python3 tools/unity/android_keystore.py) + 환경 변수 ETHERION_KEYSTORE_PASS가 있어야 한다(없으면 멈춤).
  git에 넣지 않은 바뀜이 있으면 멈춘다(--dirty로 무시). 윈도우 설치 파일은 윈도우에서 tools/unity/windows_installer.iss(Inno Setup)로.
에디터: 환경 변수 UNITY_EDITOR, 없으면 /Applications/Unity/Hub/Editor/<ProjectVersion>/Unity.app
"""
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
PROJ = os.path.join(ROOT, "unity")
BUILDS = os.path.join(PROJ, "Builds")
LOGS = os.path.join(BUILDS, "logs")


def editor():
    e = os.environ.get("UNITY_EDITOR")
    if e:
        return e
    with open(os.path.join(PROJ, "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8") as h:
        ver = re.search(r"m_EditorVersion:\s*(\S+)", h.read()).group(1)
    e = "/Applications/Unity/Hub/Editor/%s/Unity.app/Contents/MacOS/Unity" % ver
    if not os.path.exists(e):
        sys.exit("build: Unity %s 에디터가 없다 — tools/unity/README.md의 설치 명령" % ver)
    return e


def git_short():
    try:
        return subprocess.check_output(["git", "rev-parse", "--short", "HEAD"], cwd=ROOT, text=True).strip()
    except Exception:
        return "nogit"


RELEASE = False


def unity(method, target, out, extra=()):
    os.makedirs(LOGS, exist_ok=True)
    log = os.path.join(LOGS, method + ".log")
    cmd = [editor(), "-batchmode", "-nographics", "-quit", "-projectPath", PROJ, "-buildTarget", target,
           "-executeMethod", "Etherion.EditorTools.Builder." + method, "-etherionOut", out, "-logFile", log] + list(extra) + (["-etherionRelease"] if RELEASE else [])
    print("build: %s → %s (기록 %s)" % (method, os.path.relpath(out, ROOT), os.path.relpath(log, ROOT)), flush=True)
    r = subprocess.run(cmd)
    if r.returncode != 0:
        tail = ""
        if os.path.exists(log):
            with open(log, encoding="utf-8", errors="replace") as h:
                lines = h.read().splitlines()
            tail = "\n".join([l for l in lines if "error" in l.lower()][-20:] or lines[-30:])
        sys.exit("build: %s 실패(종료 코드 %d)\n%s" % (method, r.returncode, tail))


def zip_dir(path):
    base = path.rstrip("/")
    out = shutil.make_archive(base, "zip", os.path.dirname(base), os.path.basename(base))
    print("build: zip " + os.path.relpath(out, ROOT))


def build_android(z):
    out = os.path.join(BUILDS, "Android", "ETHERION-unitytest-%s.apk" % git_short())
    unity("BuildAndroid", "Android", out)


def build_mac(z):
    app = os.path.join(BUILDS, "Mac", "ETHERION.app")
    unity("BuildMac", "OSXUniversal", app)
    res = os.path.join(BUILDS, "Mac", "selfcheck.txt")
    if os.path.exists(res):
        os.remove(res)
    exe = os.path.join(app, "Contents", "MacOS", "ETHERION")
    print("build: 자체 검사(IL2CPP) …", flush=True)
    r = subprocess.run([exe, "-batchmode", "-nographics", "-etherion-selfcheck", res, "-logFile", os.path.join(LOGS, "mac-selfcheck.log")], timeout=900)
    line = open(res, encoding="utf-8").read().strip() if os.path.exists(res) else "(결과 파일 없음)"
    print("build: mac 자체 검사 " + line)
    if r.returncode != 0 or not line.startswith("PASS"):
        sys.exit("build: mac 자체 검사 실패")
    if z:
        zip_dir(app)


def build_ios(z, sim=False):
    out = os.path.join(BUILDS, "iOS-Sim" if sim else "iOS", "Xcode")
    unity("BuildIOS", "iOS", out, ["-etherionSim"] if sim else [])
    if sim:
        dd = os.path.join(BUILDS, "iOS-Sim", "dd")
        cmd = ["xcodebuild", "-project", os.path.join(out, "Unity-iPhone.xcodeproj"), "-scheme", "Unity-iPhone", "-configuration", "Release",
               "-sdk", "iphonesimulator", "-derivedDataPath", dd, "CODE_SIGNING_ALLOWED=NO", "build"]
        print("build: xcodebuild (시뮬레이터) …", flush=True)
        with open(os.path.join(LOGS, "xcodebuild-sim.log"), "w") as h:
            r = subprocess.run(cmd, stdout=h, stderr=subprocess.STDOUT)
        if r.returncode != 0:
            sys.exit("build: xcodebuild 실패 — unity/Builds/logs/xcodebuild-sim.log")
        print("build: 시뮬레이터 앱 " + os.path.relpath(os.path.join(dd, "Build", "Products", "Release-iphonesimulator", "ETHERION.app"), ROOT))


def build_windows(z):
    out = os.path.join(BUILDS, "Windows", "ETHERION.exe")
    unity("BuildWindows", "Win64", out)
    if z:
        zip_dir(os.path.dirname(out))


def stage_server():
    """tools/desktop/server.txt 의 http(s) 주소를 Imported/Resources/server.txt 로 임시 복사한다."""
    src = os.path.join(ROOT, "tools", "desktop", "server.txt")
    if not os.path.exists(src):
        sys.exit("build: server.txt 없음 — " + src)
    url = ""
    with open(src, encoding="utf-8") as h:
        for line in h:
            l = line.strip()
            if l.startswith("http://") or l.startswith("https://"):
                url = l
                break
    if not url:
        sys.exit("build: server.txt 에 http(s) 주소가 없다 — " + src)
    dst = os.path.join(PROJ, "Assets", "Etherion", "Imported", "Resources", "server.txt")
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as h:
        h.write(url + "\n")
    print("build: 서버 주소 포함 → " + url, flush=True)
    return dst


def release_info():
    import json
    with open(os.path.join(PROJ, "release.json"), encoding="utf-8") as h:
        return json.load(h)


def sha256(path):
    import hashlib
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


def release(argv):
    """출시 빌드: 서버 주소를 넣고 지어 unity/Builds/Release/<버전>/ 에 모은다."""
    global RELEASE
    what = argv[1] if len(argv) > 1 else ""
    groups = {"android": ["apk"], "aab": ["aab"], "mac": ["mac"], "windows": ["windows"], "pc": ["windows", "mac"], "all": ["windows", "mac", "apk", "aab"]}
    if what not in groups:
        sys.exit(__doc__)
    if "--dirty" not in argv:
        st = subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT, text=True).strip()
        if st:
            sys.exit("build: git에 넣지 않은 바뀜이 있다 — 커밋한 뒤 짓는다(--dirty로 무시)\n" + st[:2000])
    info = release_info()
    ver = info["version"]
    if any(k in ("apk", "aab") for k in groups[what]):
        if not os.environ.get("ETHERION_KEYSTORE_PASS"):
            sys.exit("build: ETHERION_KEYSTORE_PASS(안드로이드 서명 열쇠 파일 암호)가 없다")
        ks = os.environ.get("ETHERION_KEYSTORE") or os.path.join(ROOT, "android", "signing", "etherion-release.keystore")
        if not os.path.exists(ks):
            sys.exit("build: 서명 열쇠 파일이 없다 — python3 tools/unity/android_keystore.py (" + ks + ")")
    RELEASE = True
    dest = os.path.join(BUILDS, "Release", ver)
    os.makedirs(dest, exist_ok=True)
    r = subprocess.run([sys.executable, os.path.join(HERE, "sync.py")])
    if r.returncode != 0:
        sys.exit("build: sync 실패")
    staged = stage_server()
    made = []
    try:
        for k in groups[what]:
            if k == "windows":
                out = os.path.join(BUILDS, "Release", "_windows", "ETHERION", "ETHERION.exe")
                if os.path.exists(os.path.dirname(out)):
                    shutil.rmtree(os.path.dirname(out))
                unity("BuildWindows", "Win64", out)
                for junk in ("ETHERION_BurstDebugInformation_DoNotShip", "ETHERION_BackUpThisFolder_ButDontShipItWithYourGame"):
                    shutil.rmtree(os.path.join(os.path.dirname(out), junk), ignore_errors=True)
                base = os.path.join(dest, "ETHERION-%s-windows" % ver)
                made.append(shutil.make_archive(base, "zip", os.path.dirname(os.path.dirname(out)), "ETHERION"))
            elif k == "mac":
                build_mac(False)
                app = os.path.join(BUILDS, "Mac", "ETHERION.app")
                zp = os.path.join(dest, "ETHERION-%s-mac.zip" % ver)
                if os.path.exists(zp):
                    os.remove(zp)
                subprocess.run(["ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", app, zp], check=True)   # 맥 앱은 ditto로(묶음 속 링크 · 권한 그대로)
                made.append(zp)
            elif k in ("apk", "aab"):
                out = os.path.join(dest, "ETHERION-%s.%s" % (ver, k))
                unity("BuildAndroid", "Android", out, ["-etherionAab"] if k == "aab" else [])
                made.append(out)
    finally:
        for p in (staged, staged + ".meta"):
            if os.path.exists(p):
                os.remove(p)
    sums = os.path.join(dest, "SHA256SUMS.txt")
    old = {}
    if os.path.exists(sums):
        for line in open(sums, encoding="utf-8"):
            parts = line.split()
            if len(parts) == 2:
                old[parts[1]] = parts[0]
    for m in made:
        old[os.path.basename(m)] = sha256(m)
    with open(sums, "w", encoding="utf-8") as h:
        for n in sorted(old):
            if os.path.exists(os.path.join(dest, n)):
                h.write("%s  %s\n" % (old[n], n))
    for m in made:
        print("build: 출시 %s (%.0f MB)" % (os.path.relpath(m, ROOT), os.path.getsize(m) / 1048576))
    print("build: 출시 끝 — %s %s → %s" % (what, ver, os.path.relpath(dest, ROOT)))


def main(argv):
    if not argv:
        sys.exit(__doc__)
    if argv[0] == "release":
        return release(argv)
    what, z, srv = argv[0], "--zip" in argv, "--server" in argv
    r = subprocess.run([sys.executable, os.path.join(HERE, "sync.py")])
    if r.returncode != 0:
        sys.exit("build: sync 실패")
    steps = {
        "android": [build_android], "mac": [build_mac], "ios": [build_ios], "ios-sim": [lambda z: build_ios(z, True)], "windows": [build_windows],
        "all": [build_android, build_mac, lambda z: build_ios(z, True), build_windows],
    }
    if what not in steps:
        sys.exit(__doc__)
    staged = stage_server() if srv else None
    try:
        for f in steps[what]:
            f(z)
    finally:
        if staged:
            for p in (staged, staged + ".meta"):
                if os.path.exists(p):
                    os.remove(p)
    print("build: 끝 — " + what)


if __name__ == "__main__":
    main(sys.argv[1:])
