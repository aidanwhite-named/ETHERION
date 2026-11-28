"""이모티콘 시트(4×3, 자홍 #ff00ff 바탕) → img/ui/emote/emote_01.webp … emote_12.webp (256², 투명)
쓰기: python tools/art/emote_slice.py <시트 그림> [확인용 그림을 둘 폴더]
프롬프트 tools/art/prompts/title_icon.md 3번. 자홍 바탕을 투명으로 바꾸고(가장자리의 자홍 물도 뺌) 칸마다 그림에 맞춰 잘라 가운데에 놓는다."""
import os, sys
import numpy as np
from PIL import Image, ImageFilter

COLS, ROWS, N = 4, 3, 256
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "img", "ui", "emote")

def key(src):
    a = np.asarray(src.convert("RGB")).astype(np.float32)
    mg = np.minimum(a[..., 0], a[..., 2]) - a[..., 1]          # 자홍다움: 바탕 ≈ 250, 그림 ≈ 60 아래
    alpha = np.clip((190 - mg) / 80, 0, 1)
    al = np.clip(alpha, .05, 1)[..., None]
    rgb = np.clip((a - (1 - al) * np.array([255, 0, 255], np.float32)) / al, 0, 255)   # C = (P − (1−a)·M) / a
    # 투명한 곳에서 5px 안쪽까지는 남은 자홍 물(빨강 · 파랑이 초록보다 넘치는 몫)을 덜어 낸다 — 그 안쪽의 보라 옷은 건드리지 않는다
    near = np.asarray(Image.fromarray((alpha * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(11))) < 250
    ex = np.clip(np.minimum(rgb[..., 0], rgb[..., 2]) - rgb[..., 1] - 8, 0, None) * near * .85
    rgb[..., 0] -= ex; rgb[..., 2] -= ex
    return Image.fromarray(np.dstack([rgb, alpha[..., None] * 255]).astype(np.uint8), "RGBA")

def main(path, check=None):
    sheet = key(Image.open(path))
    cw, ch = sheet.width / COLS, sheet.height / ROWS
    os.makedirs(OUT, exist_ok=True)
    prev = Image.new("RGB", (COLS * N, ROWS * N), (24, 26, 40))
    for i in range(COLS * ROWS):
        c, r = i % COLS, i // COLS
        cell = sheet.crop((round(c * cw), round(r * ch), round((c + 1) * cw), round((r + 1) * ch)))
        cell = cell.crop(cell.getchannel("A").point(lambda v: 255 if v > 24 else 0).getbbox())
        side = round(max(cell.size) * 1.06)
        sq = Image.new("RGBA", (side, side), (0, 0, 0, 0))
        sq.paste(cell, ((side - cell.width) // 2, (side - cell.height) // 2))
        im = sq.resize((N, N), Image.LANCZOS)
        im.save(os.path.join(OUT, "emote_%02d.webp" % (i + 1)), "WEBP", quality=90, method=6)
        prev.paste(im, (c * N, r * N), im)
    if check:
        prev.save(os.path.join(check, "emote_preview.png"))
        prev.resize((COLS * 56, ROWS * 56), Image.LANCZOS).save(os.path.join(check, "emote_small.png"))
    print("이모티콘 %d개 → %s" % (COLS * ROWS, os.path.normpath(OUT)))

if __name__ == "__main__":
    if len(sys.argv) < 2: sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
