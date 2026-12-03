#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ETHERION → Unity 재료 옮기기 (tools/unity/sync.py, 3단계 계획 Task 1)

원본에서 unity/Assets/Etherion/Imported/ 를 만든다(git에 넣지 않음 · 손으로 고치지 않음):
  Resources/etherion-data.json   Core Data 폴더 전부 — { "<Data 기준 상대 경로, />": "<파일 글>", … }
  Resources/Fonts/*.ttf|otf      fonts/ 아래의 TTF · OTF 전부(하위 폴더 포함, 이름만으로 평평하게)

바뀐 것이 없으면 파일을 다시 쓰지 않는다(Unity가 다시 가져오지 않게). 지워진 원본의 사본은 지운다.
쓰는 법: python3 tools/unity/sync.py [--check]   (--check: 쓰지 않고 다를 때 종료 코드 1)
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(ROOT, "unity", "Packages", "com.etherion.core", "Data")
FONTS = os.path.join(ROOT, "fonts")
OUT = os.path.join(ROOT, "unity", "Assets", "Etherion", "Imported", "Resources")
FONT_EXT = (".ttf", ".otf")


def data_bundle():
    files = {}
    for dp, dn, fn in os.walk(DATA):
        dn.sort()
        for f in sorted(fn):
            if f.endswith(".meta") or f.startswith("."):
                continue
            full = os.path.join(dp, f)
            rel = os.path.relpath(full, DATA).replace(os.sep, "/")
            with open(full, "r", encoding="utf-8") as h:
                files[rel] = h.read()
    if "manifest.json" not in files:
        raise SystemExit("sync: Core Data에 manifest.json이 없다 — " + DATA)
    return (json.dumps(dict(sorted(files.items())), ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")


def font_files():
    out = {}
    for dp, dn, fn in os.walk(FONTS):
        dn.sort()
        for f in sorted(fn):
            if f.lower().endswith(FONT_EXT):
                if f in out:
                    raise SystemExit("sync: 같은 이름의 글꼴이 둘 — " + f)
                out[f] = os.path.join(dp, f)
    return out


def put(path, data, check, changed):
    old = None
    if os.path.exists(path):
        with open(path, "rb") as h:
            old = h.read()
    if old == data:
        return
    changed.append(os.path.relpath(path, ROOT))
    if check:
        return
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".tmp"
    with open(tmp, "wb") as h:
        h.write(data)
    os.replace(tmp, path)


def main(argv):
    check = "--check" in argv
    changed = []
    put(os.path.join(OUT, "etherion-data.json"), data_bundle(), check, changed)

    fonts = font_files()
    fdir = os.path.join(OUT, "Fonts")
    for name, src in fonts.items():
        with open(src, "rb") as h:
            put(os.path.join(fdir, name), h.read(), check, changed)
    if os.path.isdir(fdir):
        for f in sorted(os.listdir(fdir)):
            if f.lower().endswith(FONT_EXT) and f not in fonts:
                changed.append("(지움) " + os.path.relpath(os.path.join(fdir, f), ROOT))
                if not check:
                    os.remove(os.path.join(fdir, f))
                    meta = os.path.join(fdir, f + ".meta")
                    if os.path.exists(meta):
                        os.remove(meta)

    for c in changed:
        print(("다름 " if check else "씀 ") + c)
    print("sync: 데이터 묶음 · 글꼴 %d개 — %s" % (len(fonts), ("바뀐 것 %d" % len(changed)) if changed else "바뀐 것 없음"))
    return 1 if (check and changed) else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
