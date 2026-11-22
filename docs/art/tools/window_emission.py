"""VARCO 건물 텍스처에서 이미 칠해진 밝은 노란 창 유리·등불만 골라 발광 지도를 만든다(2차 아트 시험 2b).

    python docs/art/tools/window_emission.py Assets/Art3D/Trial2/Buildings/canteen

출력: <폴더>/glow/emission.png (base_color와 같은 크기, 창 밖은 검정).
glow 하위 폴더에 두는 이유: DioramaTools.VarcoMaterial이 모델 폴더의 첫 텍스처를 base color로 쓴다.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter


def build(folder: str) -> float:
    a = np.asarray(Image.open(os.path.join(folder, "base_color.png")).convert("RGB")).astype(float) / 255
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    # 창 유리: 아주 밝은 노랑(지붕 하이라이트의 연어색·나무의 주황은 g/r·b로 걸러진다)
    core = (r > 0.85) & (g > 0.62) & (b < 0.3) & (g / np.maximum(r, 1e-3) > 0.68)
    m = Image.fromarray(core.astype(np.uint8) * 255)
    m = m.filter(ImageFilter.MinFilter(5)).filter(ImageFilter.MaxFilter(9))  # 작은 점 제거 후 되살리기
    warm = (r > 0.7) & (g > 0.45) & (b < 0.4)
    k = (np.asarray(m) > 0) & warm
    soft = np.asarray(Image.fromarray(k.astype(np.uint8) * 255).filter(ImageFilter.GaussianBlur(1.5))).astype(float) / 255
    out = (a * soft[..., None] * 255).clip(0, 255).astype(np.uint8)
    os.makedirs(os.path.join(folder, "glow"), exist_ok=True)
    Image.fromarray(out).save(os.path.join(folder, "glow", "emission.png"))
    return float(k.mean())


if __name__ == "__main__":
    for f in sys.argv[1:]:
        print(f, f"{build(f):.4%}")
