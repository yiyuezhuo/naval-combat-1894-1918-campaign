"""Draw the Qing jackets' embroidery and hair cards in the shared 4 x 4 fabric layout."""

from math import cos, pi, sin
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

OUT = Path("Assets/AnimeFemale")
GOLD = "#e4b35d"
PALE = "#ffdb8e"
RED = "#b63435"
TEAL = "#67878e"
BLUE = "#273e61"
INK = "#131e33"


def embroider(i, base):
    block = base.resize((768, 768))
    d = ImageDraw.Draw(block)

    def scaled(points):
        return [(round(x * 3), round(y * 3)) for x, y in points]

    def line(pts, col=GOLD, w=3):
        d.line(scaled(pts), col, round(w * 3), joint="curve")

    def poly(pts, col):
        d.polygon(scaled(pts), col)

    def ring(x, y, r, col, fill=None, w=3):
        d.ellipse(scaled([(x - r, y - r), (x + r, y + r)]), fill, col, w * 3)

    def scroll(x, y, r, sign, c, w):
        pts = []
        for t in np.linspace(0, 1, 64):
            a = pi * (0.50 - 2.54 * t)
            pts.append((x + sign * cos(a) * r * (1 - 0.89 * t), y + sin(a) * r * (1 - 0.89 * t)))
        line(pts, c, w)

    def cloud(x, y, size, c):
        # One high lobe, two low scrolls and a wisp on each side.
        for s in (-1, 1):
            pts = [
                (x + s * size * dx, y + size * dy)
                for dx, dy in [
                    (0, -0.52),
                    (0.13, -0.51),
                    (0.24, -0.43),
                    (0.30, -0.29),
                    (0.3, -0.19),
                    (0.4, -0.22),
                    (0.51, -0.19),
                    (0.60, -0.11),
                    (0.63, 0.04),
                    (0.54, 0.19),
                    (0.43, 0.24),
                    (0.05, 0.24),
                ]
            ]
            line(pts, c, max(1.9, size * 0.05))
            scroll(x + s * 0.40 * size, y + 0.07 * size, 0.16 * size, s, c, max(1.6, size * 0.037))
            line(
                [
                    (x + s * 0.05 * size, y + 0.36 * size),
                    (x + s * 0.56 * size, y + 0.36 * size),
                    (x + s * 0.75 * size, y + 0.21 * size),
                    (x + s * 0.97 * size, y + 0.21 * size),
                ],
                c,
                max(1.6, size * 0.044),
            )
        scroll(x, y - 0.20 * size, 0.18 * size, 1, c, max(1.6, size * 0.045))

    def waves(y, depth):
        for n in range(4):
            for j in range(-1, 6):
                x = j * 64 + 32 * (n % 2)
                for m in range(3):
                    r = 32 - 6 * m
                    pts = [
                        (x + r * cos(t), y + n * depth - r * 0.62 * sin(t)) for t in np.linspace(0, pi, 25)
                    ]
                    line(pts, (GOLD, TEAL, PALE, TEAL)[n] if m == 0 else "#48718a", 2.8 if m == 0 else 1.8)

    if i == "plum":
        # A single branch climbs from the vent. Keep the outer selvedge plain.
        def bough(points, w):
            line(points, "#78523c", w + 1.8)
            line([(x - 0.6, y) for x, y in points], GOLD, w)

        bough([(224, 224), (218, 195), (190, 170), (175, 133), (148, 108), (143, 81), (121, 54)], 3.1)
        bough([(207, 185), (166, 171), (145, 150), (114, 148), (83, 132), (54, 133)], 2.2)
        bough([(175, 133), (179, 105), (168, 84), (179, 45)], 2.1)
        bough([(144, 86), (116, 82), (95, 66), (76, 63)], 1.8)
        bough([(201, 179), (204, 146), (216, 123)], 1.8)
        for x, y, angle in [
            (136, 78, -1.35),
            (175, 116, -0.74),
            (163, 169, -3.03),
            (164, 166, -1.87),
            (192, 172, 2.23),
            (120, 149, 2.7),
            (104, 144, -2.01),
            (77, 133, 2.23),
            (220, 202, -1.21),
            (202, 153, -2.06),
            (173, 71, -1.19),
        ]:

            def leaf(a, b, x=x, y=y, angle=angle):
                return (x + a * cos(angle) - b * sin(angle), y + a * sin(angle) + b * cos(angle))

            poly([leaf(0, 0), leaf(6, -4), leaf(11, -4.7), leaf(22, -2), leaf(13, 3), leaf(6, 3)], "#649193")
            line([leaf(0, 0), leaf(9, 0), leaf(19, -1)], PALE, 1.1)
        for x, y, r, red in [
            (214, 123, 7, True),
            (119, 49, 10, False),
            (76, 63, 6, True),
            (146, 99, 18, True),
            (178, 48, 8, True),
            (175, 130, 10, False),
            (176, 172, 18, False),
            (96, 138, 14, True),
            (52, 132, 8, False),
            (219, 203, 9, True),
        ]:
            for j in range(5):
                t = 2 * pi * j / 5 + x
                cx, cy = x + 0.53 * r * cos(t), y + 0.53 * r * sin(t)
                ring(cx, cy, 0.435 * r, PALE, "#b62a4a" if red else "#ffe4c1", 1)
            ring(x, y, r * 0.26, "#c48b44", "#de9252" if red else RED, 1)
            for j in range(5):
                a = j * 2 * pi / 5 + x + 0.53
                ring(x + r * 0.38 * cos(a), y + r * 0.38 * sin(a), max(0.92, 0.092 * r), GOLD, PALE, 1)
        cloud(53, 207, 36, TEAL)
        cloud(100, 196, 52, GOLD)
    if i == 3:
        cloud(128, 119, 116, "#c69757")
        line([(22, 180), (137, 180), (161, 159), (236, 159)], TEAL, 4)
        line([(145, 187), (170, 166), (197, 166)], PALE, 3)
    if i == 6:
        # Cuff sun with gold rays and a pair of broad broken gold bands.
        for y in (162, 209):
            for l, r in [(0, 107), (149, 256)]:
                poly([(l, y - 13), (r, y - 13), (r, y + 14), (l, y + 14)], GOLD)
                line([(l, y - 11), (r, y - 11)], PALE, 3)
        for j in range(13):
            a = pi * j / 12
            poly(
                [
                    (128 + 55 * cos(a - 0.10), 100 - 55 * sin(a - 0.10)),
                    (128 + 76 * cos(a), 100 - 76 * sin(a)),
                    (128 + 55 * cos(a + 0.1), 100 - 55 * sin(a + 0.1)),
                ],
                GOLD,
            )
        ring(128, 100, 53, GOLD, RED, 9)
        ring(128, 100, 41, PALE, None, 2)
        poly([(128, 131), (146, 176), (128, 231), (110, 176)], GOLD)
        line([(128, 148), (128, 209)], PALE, 4)
        for s in [-1, 1]:
            scroll(128 + 82 * s, 109, 23, s, GOLD, 5)
    if i == 12:
        cloud(117, 103, 73, GOLD)
        cloud(207, 62, 37, TEAL)
        cloud(48, 59, 34, TEAL)
        waves(183, 16)
        for s in (-1, 1):
            pts = [(128 + s * dx, dy) for dx, dy in [(8, 143), (39, 143), (59, 131), (94, 131), (104, 142)]]
            line(pts, PALE, 2)
        line([(0, 241), (256, 241)], GOLD, 4)
    if i == 13:
        # Embroidered skirt door. Receding sea cliffs behind overlapping waves.
        cloud(127, 56, 69, GOLD)
        for s in (-1, 1):
            cloud(128 + 78 * s, 93, 40, TEAL)
            for j in range(9):
                x = 128 + s * (10 + 12 * j)
                line([(x, 206), (x + s * 47, 152 + 6 * cos(j))], (RED, TEAL, GOLD, BLUE)[j % 4], 5)
        for x, y, w in [(88, 124, 29), (169, 124, 28), (128, 90, 32)]:
            shape = [
                (x - w, 198),
                (x - w * 0.74, y + 23),
                (x - 8, y + 14),
                (x, y),
                (x + 10, y + 18),
                (x + w * 0.67, y + 26),
                (x + w, 195),
            ]
            poly(shape, INK)
            line(shape, PALE, 3)
            for s in (-1, 1):
                line([(x, y + 18), (x + s * w * 0.41, y + 33), (x + s * w * 0.63, 185)], TEAL, 3)
        waves(190, 15)
        for y, c, w in [(238, RED, 5), (244, GOLD, 3)]:
            line([(0, y), (256, y)], c, w)
    if i == 14:
        ring(128, 128, 112, GOLD, "#b3702d", 6)
        ring(128, 128, 101, PALE, None, 4)
        cloud(128, 132, 94, PALE)
    return block.resize(base.size, Image.Resampling.LANCZOS)


def paint():
    palette = [
        "243853",
        "8f1c2c",
        "294467",
        "294467",
        "d8a252",
        "721e2d",
        "131c31",
        "131c2d",
        "121a2b",
        "0e1525",
        "243e60",
        "e8dcca",
        "243853",
        "243853",
        "bd7a32",
        "bd8e4e",
    ]
    atlas = Image.new("RGB", (1024, 1024))
    v, u = np.mgrid[0:256, 0:256] / 255.0
    for i, color in enumerate(palette):
        shade = 1.018 - 0.052 * v + 0.012 * np.cos(410 * u + 72 * v)
        if i in (0, 1, 5, 8, 12, 13):
            shade += 0.052 * np.sin(np.pi * v) + 0.047 * np.cos(4 * np.pi * u)
        if i in (2, 3, 10):
            x = 0.5 + (u - 0.5) * 0.43 if i == 3 else u
            shade += 0.135 * np.sin(np.pi * x) ** 2 - 0.22 * np.cos(np.pi * x) ** 10
        if i in (4, 15):
            shade += (
                0.43 * np.exp(-(((v - 0.38 - 0.09 * np.cos(np.pi * u)) / 0.2) ** 2))
                + 0.14 * np.cos(6 * np.pi * v)
                - 0.11 * v
            )
        swatch = Image.fromarray(
            np.clip(shade[:, :, None] * list(bytes.fromhex(color)), 0, 255).astype("uint8")
        )
        if i in (3, 6, 12, 13, 14):
            swatch = embroider(i, swatch)
        atlas.paste(swatch, ((i % 4) * 256, (i // 4) * 256))
    atlas.save(OUT / "QingAdmiralFabric.png", optimize=True)
    # Swatch 10 reverses to ink silk (swatch 7) with Illustrated Fabric's UV offset.
    # A single bolt of navy cloth runs from the collar to the hem.
    silk = Image.fromarray(
        np.clip(
            (1.03 + 0.034 * np.cos(4 * np.pi * u) + 0.012 * np.cos(410 * u + 72 * v))[:, :, None]
            * [36, 56, 83],
            0,
            255,
        ).astype("uint8")
    )
    atlas.paste(silk, (0, 0))
    atlas.paste(embroider("plum", silk), (512, 512))
    atlas.save(OUT / "QingAdmiralQipaoFabric.png", optimize=True)
    v, u = np.mgrid[0:512, 0:256]
    v, u = v / 511, u / 255
    light = (
        0.79
        + 0.41 * np.sin(np.pi * u / 0.75) ** 2
        + 0.08 * np.cos(119 * u + 3 * v)
        + 0.044 * np.cos(291 * u - 7 * v)
    )
    satin = np.exp(-(((v - 0.24 + 0.015 * np.sin(19 * u)) / 0.047) ** 2)) + 0.39 * np.exp(
        -(((v - 0.74 + 0.026 * np.sin(18 * u)) / 0.080) ** 2)
    )
    color = light[:, :, None] * [31, 38, 54] + satin[:, :, None] * [30, 38, 44]
    color[:, 193:228] = light[:, 193:228, None] * [168, 35, 47]
    color[:, 228:247] = light[:, 228:247, None] * [225, 167, 83]
    Image.fromarray(np.clip(color, 0, 255).astype("uint8")).save(
        OUT / "QingAdmiralHairColor.png", optimize=True
    )


if __name__ == "__main__":
    paint()
