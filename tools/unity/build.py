#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ETHERION Unity 빌드 (tools/unity/build.py, 3단계 계획 Task 1 · "호스트 변경" 절 — 맥에서 짓는다)

  python3 tools/unity/build.py android|mac|ios|ios-sim|windows|all [--zip] [--server]

sync.py를 먼저 돌리고 Unity를 일괄 모드로 띄워 Etherion.EditorTools.Builder.Build<플랫폼>을 부른다.
--server 를 주면 tools/desktop/server.txt 의 서버 주소를 Imported/Resources/server.txt 로 넣어 빌드한 뒤 지운다.
  android  unity/Builds/Android/ETHERION-unitytest-<git 짧은 해시>.apk   (IL2CPP · ARM64)
  mac      unity/Builds/Mac/ETHERION.app                                  (IL2CPP · Apple Silicon + Intel) → 자체 검사를 돌려 PASS가 아니면 실패
  ios      unity/Builds/iOS/Xcode                                         (기기 SDK Xcode 프로젝트 — 서명은 7단계)
  ios-sim  unity/Builds/iOS-Sim/Xcode → xcodebuild로 시뮬레이터 앱(.app)까지
  windows  unity/Builds/Windows/ETHERION.exe                              (Mono · x86_64, 이 맥에서는 실행하지 않는다)
  all      android · mac · ios-sim · windows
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


def unity(method, target, out, extra=()):
    os.makedirs(LOGS, exist_ok=True)
    log = os.path.join(LOGS, method + ".log")
    cmd = [editor(), "-batchmode", "-nographics", "-quit", "-projectPath", PROJ, "-buildTarget", target,
           "-executeMethod", "Etherion.EditorTools.Builder." + method, "-etherionOut", out, "-logFile", log] + list(extra)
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


def main(argv):
    if not argv:
        sys.exit(__doc__)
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
