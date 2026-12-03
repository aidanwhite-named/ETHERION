#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""ETHERION → Unity 6 에셋 및 TTF 글꼴 동기화 스크립트 (tools/unity_export/sync_assets.py)

1. img/ (카드 706장 · UI · 지도 · FX · 타이틀) → unity/EtherionUnity/Assets/StreamingAssets/Art/
2. audio/bgm, audio/sfx → unity/EtherionUnity/Assets/StreamingAssets/Audio/
   - 같은 디스크 안에서는 하드링크(os.link)를 우선 사용해 용량 중복 0MB · 1초 이내로 연결한다.
3. fonts/ 의 Cinzel 계열 TTF 복사 + 웹에서 조각나 있던 한글/다국어 OFL 정식 TTF 원본(Hahmlet, SongMyung, GowunBatang, NotoSansKR)을
   Google Fonts 공식 GitHub 저장소에서 내려받아 Assets/Etherion/Resources/Fonts/ 에 준비한다.
"""
import os
import shutil
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
UNITY_ROOT = os.path.join(ROOT, "unity", "EtherionUnity")
STREAMING = os.path.join(UNITY_ROOT, "Assets", "StreamingAssets")
RES_FONTS = os.path.join(UNITY_ROOT, "Assets", "Etherion", "Resources", "Fonts")

GOOGLE_FONTS_TTF = {
    "Hahmlet-Variable.ttf": "https://raw.githubusercontent.com/google/fonts/main/ofl/hahmlet/Hahmlet%5Bwght%5D.ttf",
    "SongMyung-Regular.ttf": "https://raw.githubusercontent.com/google/fonts/main/ofl/songmyung/SongMyung-Regular.ttf",
    "GowunBatang-Regular.ttf": "https://raw.githubusercontent.com/google/fonts/main/ofl/gowunbatang/GowunBatang-Regular.ttf",
    "GowunBatang-Bold.ttf": "https://raw.githubusercontent.com/google/fonts/main/ofl/gowunbatang/GowunBatang-Bold.ttf",
    "NotoSansKR-Variable.ttf": "https://raw.githubusercontent.com/google/fonts/main/ofl/notosanskr/NotoSansKR%5Bwght%5D.ttf",
}

SKIP_NAMES = {".DS_Store", "Thumbs.db"}


def link_or_copy_tree(src_dir, dst_dir):
    if not os.path.isdir(src_dir):
        print(f"  [경고] 원본 폴더 없음: {src_dir}")
        return 0
    count = 0
    for dirpath, dirnames, filenames in os.walk(src_dir):
        dirnames[:] = [d for d in dirnames if d not in SKIP_NAMES]
        rel = os.path.relpath(dirpath, src_dir)
        target_dir = dst_dir if rel == "." else os.path.join(dst_dir, rel)
        os.makedirs(target_dir, exist_ok=True)
        for fn in filenames:
            if fn in SKIP_NAMES or fn.endswith(".js") or fn.endswith(".meta"):
                continue
            s = os.path.join(dirpath, fn)
            d = os.path.join(target_dir, fn)
            if os.path.exists(d):
                try:
                    if os.path.samefile(s, d):
                        count += 1
                        continue
                except OSError:
                    pass
                os.remove(d)
            try:
                os.link(s, d)
            except OSError:
                shutil.copy2(s, d)
            count += 1
    return count


def sync_fonts():
    os.makedirs(RES_FONTS, exist_ok=True)
    local_ttfs = [
        "Cinzel-Variable.ttf",
        "CinzelDecorative-Black.ttf",
        "CinzelDecorative-Bold.ttf",
    ]
    for fn in local_ttfs:
        src = os.path.join(ROOT, "fonts", fn)
        dst = os.path.join(RES_FONTS, fn)
        if os.path.exists(src) and not os.path.exists(dst):
            shutil.copy2(src, dst)
            print(f"  ✔ 로컬 글꼴 복사: {fn}")

    for fn, url in GOOGLE_FONTS_TTF.items():
        dst = os.path.join(RES_FONTS, fn)
        if os.path.exists(dst) and os.path.getsize(dst) > 10_000:
            print(f"  ✔ 글꼴 이미 준비됨: {fn}")
            continue
        print(f"  ↓ OFL 글꼴 받는 중: {fn}")
        req = urllib.request.Request(url, headers={"User-Agent": "etherion-unity-sync"})
        with urllib.request.urlopen(req, timeout=45) as r, open(dst + ".part", "wb") as f:
            shutil.copyfileobj(r, f)
        os.replace(dst + ".part", dst)
        kb = os.path.getsize(dst) // 1024
        print(f"  ✔ 다운로드 완료: {fn} ({kb} KB)")


def main():
    print("=== ETHERION → Unity 에셋 및 글꼴 동기화 ===")
    art_n = link_or_copy_tree(os.path.join(ROOT, "img"), os.path.join(STREAMING, "Art"))
    print(f"  ✔ 그림 파일 연결 완료: {art_n}개 (StreamingAssets/Art)")

    bgm_n = link_or_copy_tree(os.path.join(ROOT, "audio", "bgm"), os.path.join(STREAMING, "Audio", "bgm"))
    sfx_n = link_or_copy_tree(os.path.join(ROOT, "audio", "sfx"), os.path.join(STREAMING, "Audio", "sfx"))
    print(f"  ✔ 사운드 파일 연결 완료: BGM {bgm_n}개 · SFX {sfx_n}개 (StreamingAssets/Audio)")

    sync_fonts()
    print("=== 동기화 완료 ===")


if __name__ == "__main__":
    main()
