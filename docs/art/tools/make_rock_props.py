"""Draw two transparent 1x boulders for the 32 px/unit terrain props."""

from pathlib import Path

from PIL import Image, ImageDraw


OUT = Path(__file__).resolve().parents[3] / "Temp/ArtFactory/manual/Props"


def draw_rock(out, name, silhouette, top, left, right, cracks, moss):
    image = Image.new("RGBA", (32, 30))
    draw = ImageDraw.Draw(image)
    draw.polygon([(1, 24), (13, 20), (29, 22), (31, 26), (23, 28), (8, 28)], fill="#544638")
    draw.polygon(silhouette, fill="#3b3433")
    draw.polygon(top, fill="#b4a99a")
    draw.polygon(left, fill="#8c8279")
    draw.polygon(right, fill="#635d5a")
    draw.line(top[:3], fill="#d2c2a7")
    for points in cracks:
        draw.line(points, fill="#625955")
    for x, y in moss:
        draw.point((x, y), fill="#899155")
        draw.point((x + 1, y), fill="#667546")
    image.save(out / f"{name}.png")


def generate(out):
    out.mkdir(parents=True, exist_ok=True)
    draw_rock(
        out,
        "rock_round",
        [(2, 21), (5, 12), (10, 6), (21, 4), (27, 8), (30, 18), (28, 24), (18, 28), (7, 26)],
        [(6, 13), (11, 7), (21, 5), (26, 9), (24, 14), (15, 17)],
        [(6, 14), (15, 18), (17, 26), (8, 25), (3, 21)],
        [(16, 18), (25, 15), (29, 18), (27, 23), (18, 27)],
        [[(17, 8), (15, 11), (16, 14)], [(23, 18), (22, 21), (18, 23)], [(7, 17), (9, 20), (9, 23)]],
        [(7, 21), (8, 22), (10, 22), (11, 23), (24, 21), (25, 22)],
    )

    draw_rock(
        out,
        "rock_ridge",
        [(1, 22), (5, 15), (7, 8), (15, 3), (22, 5), (28, 10), (31, 19), (29, 25), (19, 28), (7, 27)],
        [(8, 9), (15, 4), (22, 6), (27, 10), (23, 14), (14, 16)],
        [(7, 10), (13, 17), (17, 26), (7, 26), (2, 22)],
        [(14, 17), (24, 15), (28, 11), (30, 19), (28, 24), (18, 27)],
        [[(12, 8), (15, 9), (19, 8)], [(20, 17), (19, 20), (21, 23)], [(5, 21), (9, 21), (10, 24)]],
        [(5, 23), (6, 24), (8, 24), (11, 25), (25, 21), (26, 22)],
    )


if __name__ == "__main__":
    generate(OUT)
