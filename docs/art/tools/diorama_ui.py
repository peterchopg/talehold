"""디오라마 시험 HUD 그림: 말풍선(9칸 늘림), 원, 동기 아이콘 2종(배고픔=빵, 사귐=말풍선 둘).
2D로 남는 아이콘(09 9.0.10)과 같은 색상표의 평면 그림. 4배로 그려 줄인다.
  python -I docs/art/tools/diorama_ui.py
"""
from pathlib import Path
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[3] / "Assets/Art3D/UI"
OUT.mkdir(parents=True, exist_ok=True)
INK = (59, 42, 32, 255)       # #3b2a20
PAPER = (255, 255, 255, 255)  # 색은 Image.color로 곱한다
S = 4


def save(im, name, size):
    im.resize(size, Image.LANCZOS).save(OUT / name)


# 말풍선: 둥근 사각형 + 짙은 갈색 테두리 2px(64px 기준)
im = Image.new("RGBA", (64 * S, 64 * S), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.rounded_rectangle((2 * S, 2 * S, 62 * S, 62 * S), radius=16 * S, fill=PAPER, outline=INK, width=3 * S)
save(im, "bubble.png", (64, 64))

im = Image.new("RGBA", (64 * S, 64 * S), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.ellipse((2 * S, 2 * S, 62 * S, 62 * S), fill=PAPER, outline=INK, width=3 * S)
save(im, "circle.png", (64, 64))

# 배고픔: 빵 덩어리(호박색) + 칼집 세 줄
im = Image.new("RGBA", (64 * S, 64 * S), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.rounded_rectangle((6 * S, 18 * S, 58 * S, 50 * S), radius=15 * S, fill=(201, 150, 63, 255), outline=INK, width=3 * S)
d.rounded_rectangle((10 * S, 20 * S, 54 * S, 32 * S), radius=8 * S, fill=(224, 168, 56, 255))
for x in (20, 32, 44):
    d.line(((x - 4) * S, 26 * S, (x + 3) * S, 38 * S), fill=INK, width=3 * S)
save(im, "motive_hunger.png", (64, 64))

# 사귐: 겹친 말풍선 둘(저녁 파랑·크림)
im = Image.new("RGBA", (64 * S, 64 * S), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.rounded_rectangle((4 * S, 8 * S, 40 * S, 34 * S), radius=10 * S, fill=(79, 106, 134, 255), outline=INK, width=3 * S)
d.polygon(((12 * S, 32 * S), (10 * S, 42 * S), (20 * S, 33 * S)), fill=(79, 106, 134, 255), outline=INK)
d.rounded_rectangle((24 * S, 26 * S, 60 * S, 52 * S), radius=10 * S, fill=(243, 230, 200, 255), outline=INK, width=3 * S)
d.polygon(((50 * S, 50 * S), (54 * S, 60 * S), (44 * S, 51 * S)), fill=(243, 230, 200, 255), outline=INK)
save(im, "motive_social.png", (64, 64))
print("ui", OUT)
