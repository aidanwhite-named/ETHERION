#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ETHERION → Unity 재료 옮기기 (tools/unity/sync.py, 3단계 계획 Task 1)

원본에서 unity/Assets/Etherion/Imported/ 를 만든다(git에 넣지 않음 · 손으로 고치지 않음):
  Resources/etherion-data.json   Core Data 폴더 전부 — { "<Data 기준 상대 경로, />": "<파일 글>", … }
  Resources/Fonts/*.ttf|otf      fonts/ 아래의 TTF · OTF 전부(하위 폴더 포함, 이름만으로 평평하게)
  Resources/Art/cards/           img/cards/*.jpg|png (Task 4) — 가로 · 세로가 4의 배수가 아니면(750×600) 가운데를 4의 배수로 잘라(748×600) 다시 쓴다:
                                 BC(PC) · ETC2(폰) 압축은 4의 배수만 되고, 아니면 Unity가 압축 없이 넣는다(APK 630MB가 됐다). 카드 틀이 가장자리를 덮는다
  Resources/Art/ui/**            img/ui/**/*.png|jpg — 하위 폴더 그대로(src/ 원본 폴더 빼고). .webp(연출 그림)는 Unity가 못 읽어 4단계로
  Resources/Art/emote/*.png      img/ui/emote/*.webp → PNG(판 이모티콘 — 6단계 Task 13)
  Resources/Art/title/           img/title/title_art_m.jpg (6단계 Task 3 타이틀 — 4K 원본은 옮기지 않음)
  Resources/Audio/sfx/           audio/sfx/*.mp3 + index.json(→ index.json.txt — Resources의 TextAsset)
                                 이름 속 점은 "__"로(A1-01.atk.mp3 → A1-01__atk.mp3) — Resources.Load는 점 뒤를 확장자로 본다. AudioLib.Sfx가 같은 규칙으로 찾는다
                                 효과음 .ogg는 모두 Opus라 Unity가 못 읽는다(FSBTool "Failed decoding") — 같은 열쇠의 .mp3(128kbps)를 옮긴다
  Resources/Audio/bgm/           audio/bgm/*.ogg(Vorbis)   (.wav는 옮기지 않는다)

바뀐 것이 없으면 파일을 다시 쓰지 않는다(Unity가 다시 가져오지 않게). 지워진 원본의 사본은 지운다.
쓰는 법: python3 tools/unity/sync.py [--check]   (--check: 쓰지 않고 다를 때 종료 코드 1)
"""
import io
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(ROOT, "unity", "Packages", "com.etherion.core", "Data")
FONTS = os.path.join(ROOT, "fonts")
OUT = os.path.join(ROOT, "unity", "Assets", "Etherion", "Imported", "Resources")
FONT_EXT = (".ttf", ".otf")
# (원본 폴더, Resources 아래 폴더, 확장자, 하위 폴더도, 뺄 하위 폴더)
MIRRORS = [
    ("img/cards", "Art/cards", (".jpg", ".png"), False, ()),
    ("img/ui", "Art/ui", (".jpg", ".png"), True, ("src",)),
    ("img/title", "Art/title", ("title_art_m.jpg",), False, ()),   # 6단계 Task 3 타이틀 그림(1920×1080 하나만 — 확장자 자리에 이름 끝을 넣어 고른다)
    ("audio/sfx", "Audio/sfx", (".mp3",), False, ()),
    ("audio/bgm", "Audio/bgm", (".ogg",), False, ()),
]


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


def dst_name(rel):
    """Resources.Load가 찾을 수 있는 이름: 확장자 앞의 점은 "__"로"""
    d, f = os.path.split(rel)
    stem, ext = os.path.splitext(f)
    return os.path.join(d, stem.replace(".", "__") + ext).replace(os.sep, "/")


def mirror_files(src_rel, recursive, skip, exts):
    """{ 대상 기준 상대 경로: 원본 경로 }"""
    src = os.path.join(ROOT, src_rel)
    out = {}
    for dp, dn, fn in os.walk(src):
        if not recursive:
            dn[:] = []
        else:
            dn[:] = sorted(d for d in dn if not (dp == src and d in skip))
        for f in sorted(fn):
            if f.lower().endswith(exts):
                rel = dst_name(os.path.relpath(os.path.join(dp, f), src))
                if rel in out:
                    raise SystemExit("sync: 옮긴 이름이 겹친다 — " + rel)
                out[rel] = os.path.join(dp, f)
    return out


def prune(dst, keep, exts, check, changed):
    """dst 아래에서 keep(상대 경로)에 없는 사본(exts)과 그 .meta를 지운다"""
    if not os.path.isdir(dst):
        return
    for dp, dn, fn in os.walk(dst):
        for f in fn:
            if not f.lower().endswith(exts):
                continue
            rel = os.path.relpath(os.path.join(dp, f), dst).replace(os.sep, "/")
            if rel in keep:
                continue
            full = os.path.join(dp, f)
            changed.append("(지움) " + os.path.relpath(full, ROOT))
            if not check:
                os.remove(full)
                if os.path.exists(full + ".meta"):
                    os.remove(full + ".meta")


def same_file(path, src):
    """크기 · 내용이 같으면 참(큰 파일을 매번 다시 쓰지 않게)"""
    if not os.path.exists(path) or os.path.getsize(path) != os.path.getsize(src):
        return False
    with open(path, "rb") as a, open(src, "rb") as b:
        return a.read() == b.read()


def card_bytes(src):
    """카드 그림: 4의 배수로 가운데 자르기(이미 맞으면 원본 그대로)"""
    from PIL import Image   # Pillow — 카드 그림을 자를 때만
    with open(src, "rb") as h:
        raw = h.read()
    im = Image.open(io.BytesIO(raw))
    w, h4 = im.size
    W, H = w - w % 4, h4 - h4 % 4
    if (W, H) == (w, h4):
        return raw
    x, y = (w - W) // 2, (h4 - H) // 2
    im = im.crop((x, y, x + W, y + H))
    out = io.BytesIO()
    if src.lower().endswith(".png"):
        im.save(out, "PNG", optimize=False)
    else:
        im.convert("RGB").save(out, "JPEG", quality=95, subsampling=0)
    return out.getvalue()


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

    counts = []
    for src_rel, dst_rel, exts, rec, skip in MIRRORS:
        files = mirror_files(src_rel, rec, skip, exts)
        if not files:
            raise SystemExit("sync: 원본이 비었다 — " + src_rel)
        dst = os.path.join(OUT, dst_rel)
        for rel, src in files.items():
            path = os.path.join(dst, rel)
            if dst_rel == "Art/cards":
                # 자른 사본은 원본보다 새것이면 그대로(매번 다시 자르지 않게)
                if os.path.exists(path) and os.path.getmtime(path) >= os.path.getmtime(src) and os.path.getsize(path) != os.path.getsize(src):
                    continue
                put(path, card_bytes(src), check, changed)
                continue
            if same_file(path, src):
                continue
            with open(src, "rb") as h:
                put(path, h.read(), check, changed)
        keep = set(files)
        if dst_rel == "Audio/sfx":
            with open(os.path.join(ROOT, "audio", "sfx", "index.json"), "rb") as h:
                put(os.path.join(dst, "index.json.txt"), h.read(), check, changed)
        prune(dst, keep, exts + ((".ogg", ".mp3") if dst_rel.startswith("Audio/") else ()), check, changed)
        counts.append("%s %d" % (dst_rel, len(files)))

    # 6단계 Task 13: 판 이모티콘(img/ui/emote/*.webp — Unity가 webp를 못 읽어 PNG로 바꿔 Art/emote/에. Art/ui 밖이라 위 정리가 지우지 않음)
    edir, eout, ekeep = os.path.join(ROOT, "img", "ui", "emote"), os.path.join(OUT, "Art", "emote"), set()
    for f in sorted(os.listdir(edir)):
        if not f.lower().endswith(".webp"):
            continue
        src, name = os.path.join(edir, f), os.path.splitext(f)[0] + ".png"
        ekeep.add(name)
        path = os.path.join(eout, name)
        if os.path.exists(path) and os.path.getmtime(path) >= os.path.getmtime(src):
            continue
        from PIL import Image   # Pillow(webp 읽기)
        out = io.BytesIO()
        Image.open(src).convert("RGBA").save(out, "PNG")
        put(path, out.getvalue(), check, changed)
    prune(eout, ekeep, (".png",), check, changed)
    counts.append("Art/emote %d" % len(ekeep))

    for c in changed[:40]:
        print(("다름 " if check else "씀 ") + c)
    if len(changed) > 40:
        print("… 그 밖 %d개" % (len(changed) - 40))
    print("sync: 데이터 묶음 · 글꼴 %d개 · %s — %s" % (len(fonts), " · ".join(counts), ("바뀐 것 %d" % len(changed)) if changed else "바뀐 것 없음"))
    return 1 if (check and changed) else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
