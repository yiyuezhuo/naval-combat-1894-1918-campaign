"""Design original embroidery, orders and facings in the shared tailoring charts."""

import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageColor, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "PeriodInfantry"))
from insignia import double, field, formal, styles
from layout import ROOT, tiles

GOLD = "#e8c478"
SHADOW = "#755126"
RED = "#b12631"
WHITE = "#efe7cb"
DARK = "#191924"


def fabric(row, tile, W, H):
    _key, _, hat, coat, cut, _, palette, _ = row
    wool, pants, neck, crown, band, belt, gold = ["#" + c for c in palette.split()]
    gala = coat in formal
    boot = cut != "Dress"
    base = {
        "front": wool,
        "back": wool,
        "legs": pants,
        "arm": wool,
        "shell": crown,
        "band": band,
        "brass": gold,
        "black": "#252326",
        "leather": belt,
        "belt": belt,
        "board": gold
        if gala or coat in {"Russian", "MeijiField", "PrussianGrey"}
        else wool,
        "flap": wool,
        "ruby": "#ae2328",
        "silver": "#c2bdac",
        "ivory": WHITE,
        "azure": "#294572",
        "device": band,
        "badge": neck,
        "order": DARK,
        "sash": belt,
        "ribbon": RED,
    }[tile]
    im = Image.new("RGB", (W, H), base)
    d = ImageDraw.Draw(im)

    def poly(p, col, edge=None, w=1):
        d.polygon(
            [(round(u * W), round((1 - v) * H)) for u, v in p],
            fill=col,
            outline=edge,
            width=w,
        )

    def line(p, c, w):
        d.line(
            [(round(u * W), round((1 - v) * H)) for u, v in p],
            fill=c,
            width=max(1, round(w * W)),
            joint="curve",
        )

    def bar(v, h, c):
        d.rectangle((0, round((1 - v - h / 2) * H), W, round((1 - v + h / 2) * H)), c)

    def disk(x, y, rx, ry, c):
        d.ellipse(
            ((x - rx) * W, (1 - y - ry) * H, (x + rx) * W, (1 - y + ry) * H), fill=c
        )

    def star(x, y, r, n, c, inner=0.44, aspect=None):
        poly(
            [
                (
                    x + r * math.sin(i * math.pi / n) * (inner if i % 2 else 1),
                    y
                    + r
                    * (aspect or W / H)
                    * math.cos(i * math.pi / n)
                    * (inner if i % 2 else 1),
                )
                for i in range(2 * n)
            ],
            c,
        )

    def oak(x0, y0, width, height, count):
        for j in range(count):
            x = x0 + width * (j + 0.5) / count
            w = width / count
            for sign in [-1, 1]:
                p = [
                    (x - 0.42 * w, y0),
                    (x - 0.25 * w, y0 + sign * 0.32 * height),
                    (x + 0.05 * w, y0 + sign * 0.32 * height),
                    (x + 0.39 * w, y0 + sign * 0.45 * height),
                    (x + 0.24 * w, y0 + sign * 0.19 * height),
                    (x - 0.13 * w, y0 + sign * 0.025 * height),
                ]
                poly(p, gold)
                line([p[0], p[3]], GOLD, w * 0.06)
            disk(x + 0.28 * w, y0, 0.10 * w, 0.09 * height, "#f6dc92")

    if tile in {"front", "back"}:

        def tailor(points, col, edge=None, w=1):
            poly([(0.5 + x / 0.54, (z - 0.90) / 0.87) for x, z in points], col, edge, w)

        def piping(points, col, width=0.002):
            line(
                [(0.5 + x / 0.54, (z - 0.90) / 0.87) for x, z in points],
                col,
                width / 0.54,
            )

        front = tile == "front"
        shade = tuple(int(v * 0.55) for v in ImageColor.getrgb(wool))
        light = tuple(int(v * 1.26) for v in ImageColor.getrgb(wool))
        for sign in (-1, 1):
            piping(
                [
                    (sign * x, z)
                    for x, z in [
                        (0.16, 1.6),
                        (0.139, 1.42),
                        (0.122, 1.29),
                        (0.148, 1.04),
                    ]
                ],
                shade,
                0.0014,
            )
        seam = 0.077 if coat in double else 0.031 if coat == "Russian" else 0
        if front:
            piping([(seam, 1.67), (seam, 1.30), (seam, 1.055)], shade, 0.005)
            piping(
                [(seam + 0.003, 1.661), (seam + 0.003, 1.075)],
                RED
                if coat in ("PrussianBlue", "PrussianGrey", "MeijiField", "Republic")
                else light,
            )
            if coat == "Magua":
                for z in [1.61, 1.50, 1.39, 1.28, 1.17, 1.06]:
                    piping([(-0.059, z), (0, z), (0.059, z)], "#151320", 0.013)
                    piping([(-0.055, z), (0, z), (0.055, z)], "#655449", 0.004)
                for z in [1.10, 1.09, 1.060]:
                    piping([(-0.26, z), (0.26, z)], gold, 0.003)
                oak(0.085, 0.202, 0.83, 0.026, 17)
            if coat in field:
                for x in [-0.103, 0.103]:
                    for z in (1.523, 1.214):
                        if z > 1.4 and coat in ("Russian", "PrussianGrey"):
                            continue
                        tailor(
                            [
                                (x + dx, z + dz)
                                for dx, dz in (
                                    (-0.047, 0),
                                    (0.047, 0),
                                    (0.046, -0.101),
                                    (0.038, -0.110),
                                    (-0.038, -0.11),
                                    (-0.046, -0.101),
                                )
                            ],
                            wool,
                            shade,
                            3,
                        )
                        if coat in ("British", "American"):
                            for f in (-1, 1):
                                piping(
                                    [
                                        (x + f * 0.010, z - 0.099),
                                        (x + f * 0.010, z - 0.03),
                                    ],
                                    light,
                                    0.004,
                                )
                                piping(
                                    [
                                        (x + f * 0.012, z - 0.099),
                                        (x + f * 0.012, z - 0.03),
                                    ],
                                    shade,
                                    0.0015,
                                )
                        tailor(
                            [
                                (x + dx, z + dz)
                                for dx, dz in (
                                    (-0.049, 0),
                                    (0.049, 0),
                                    (0.049, -0.037),
                                    (0, -0.047),
                                    (-0.049, -0.037),
                                )
                            ],
                            light,
                            shade,
                            3,
                        )
            if coat == "British":
                tailor([(-0.073, 1.71), (0.073, 1.71), (0, 1.42)], "#cebda1")
                tailor(
                    [
                        (-0.019, 1.673),
                        (0.019, 1.673),
                        (0.011, 1.62),
                        (0.019, 1.44),
                        (-0.019, 1.44),
                        (-0.011, 1.62),
                    ],
                    "#44362a",
                )
                for side in [-1, 1]:
                    tailor(
                        [
                            (side * x, z)
                            for x, z in [
                                (0.072, 1.69),
                                (0.107, 1.60),
                                (0.081, 1.585),
                                (0.101, 1.566),
                                (0, 1.407),
                                (0.056, 1.66),
                            ]
                        ],
                        light,
                        shade,
                        4,
                    )
                    tailor(
                        [
                            (side * x, z)
                            for x, z in [
                                (0.062, 1.664),
                                (0.077, 1.636),
                                (0.058, 1.585),
                                (0.043, 1.586),
                            ]
                        ],
                        neck,
                    )
            if coat == "French":
                for z in (1.34, 1.36):
                    piping([(-0.18, z), (-0.114, z + 0.012)], shade, 0.006)
        else:
            piping([(0, 1.686), (0, 1.09)], shade, 0.002)
            for x in (-0.054, 0.054):
                piping([(x, 1.30), (x * 1.7, 1.05)], light, 0.004)
        if coat != "British":
            tailor(
                [
                    (-0.087, 1.76),
                    (-0.087, 1.69),
                    (0, 1.645),
                    (0.087, 1.69),
                    (0.087, 1.76),
                ],
                neck,
            )
            piping(
                [(-0.087, 1.69), (0, 1.645), (0.087, 1.69)],
                gold if gala else shade,
                0.003,
            )
    if tile == "arm":
        end = 0.81 if gala else 0.864
        if gala or coat in {"MeijiField", "Magua", "PrussianGrey"}:
            bar(
                (1 + end) / 2,
                1 - end,
                neck if coat in {"PrussianBlue", "Scarlet", "PrussianGrey"} else wool,
            )
        bar(end, 0.008, SHADOW if gala else DARK)
        bar(end + 0.005, 0.005, gold if gala or coat == "MeijiField" else neck)
        if coat in {"Scarlet", "PrussianBlue", "Spanish", "Republic"}:
            for z in [0.834, 0.933, 0.95, 0.967]:
                bar(z, 0.009, gold)
            oak(0.005, 0.885, 0.99, 0.086, 13)
        if coat in {"MeijiGala", "MeijiField", "Italian", "French"}:
            n = {"MeijiGala": 7, "MeijiField": 3, "Italian": 3, "French": 2}[coat]
            for j in range(n):
                v = 0.974 - j * 0.019
                bar(v, 0.009, gold)
                if coat.startswith("Meiji"):
                    for side in [-1, 1]:
                        line(
                            [
                                (0.40 + side * 0.14, v),
                                (0.40 - side * 0.069, v - 0.109),
                                (0.40 - side * 0.046, v - 0.142),
                                (0.40, v - 0.16),
                                (0.40 + side * 0.046, v - 0.142),
                                (0.40 + side * 0.069, v - 0.109),
                                (0.40 - side * 0.14, v),
                            ],
                            gold,
                            0.009,
                        )
            if coat == "French":
                for i in range(3):
                    star(0.325 + i * 0.082, 0.893, 0.033, 5, WHITE)
        if coat == "Magua":
            bar(0.947, 0.09, "#494355")
            for v in [0.902, 0.922, 0.967]:
                bar(v, 0.006, gold)
            oak(0.02, 0.945, 0.96, 0.037, 13)
    if tile == "legs":
        if boot:
            top = (0.511 - 0.06) / 1.26
            bar(
                top / 2,
                top,
                "#332e2c" if coat not in {"British", "American"} else "#493229",
            )
            bar(top - 0.005, 0.009, "#1e1a1b")
            bar(top - 0.014, 0.003, "#5e4c3d")
        col = {
            "Scarlet": RED,
            "French": "#252332",
            "Spanish": "#13171e",
            "MeijiGala": gold,
            "PrussianBlue": RED,
            "Republic": RED,
            "Russian": RED,
            "MeijiField": RED,
            "Pike": RED,
            "PrussianGrey": RED,
        }.get(coat)
        if col:
            for i in (
                [-1, 1]
                if coat
                in {"PrussianBlue", "Russian", "PrussianGrey", "Pike", "Republic"}
                else [0]
            ):
                x = 0.75 + i * 0.022
                line([(x, 0.36 if boot else 0), (x, 0.83)], col, 0.016 if i else 0.035)
    if tile == "shell":
        if hat in {"MeijiCap", "Schirmmutze", "FiveColour", "Furazhka", "StaffCap"}:
            bar(0.42, 0.019, RED)
        if hat in {"Ros", "EmbroideredKepi", "Berretto", "PlumedKepi"}:
            for i in range(8):
                line([(i / 8, 0), (i / 8, 0.61), (0.5, 0.94)], gold, 0.007)
            for y in [0.43, 0.48]:
                bar(y, 0.016, gold)
    if tile == "band":
        if hat in {"Ros", "EmbroideredKepi", "Berretto", "PlumedKepi", "FiveColour"}:
            for y in [0.12, 0.22, 0.85, 0.94]:
                bar(y, 0.047, gold)
            oak(0, 0.54, 1, 0.56, 22)
        if hat == "WinterHat":
            for i in range(120):
                line([(i / 120, 0), (i / 120 + 0.016, 1)], "#3e3030", 0.003)
    if tile == "sash":
        if gala:
            for y in [0.126, 0.874]:
                bar(y, 0.118, WHITE if coat != "Scarlet" else "#b64944")
                bar(y, 0.012, GOLD)
        else:
            for y in [0.09, 0.91]:
                bar(y, 0.031, "#ae815a")
    if tile == "belt":
        for y in [0.08, 0.92]:
            bar(y, 0.023, gold if gala else "#38281d")
        if coat == "MeijiGala":
            bar(0.5, 0.76, "#383333")
            for y in [0.27, 0.5, 0.73]:
                bar(y, 0.048, gold)
        if coat == "Spanish":
            for y in [0.32, 0.56, 0.77]:
                bar(y, 0.042, "#912331")
    if tile == "badge":
        if coat in ("Italian", "Pike", "MeijiField", "Republic"):
            count = 1 if coat == "Italian" else 3
            if count > 1:
                bar(0.5, 0.78, gold)
            for j in range(count):
                star(
                    0.5 + (j - (count - 1) / 2) * 0.287,
                    0.5,
                    0.122 if count > 1 else 0.222,
                    6 if coat == "Pike" else 5,
                    DARK if coat == "MeijiField" else WHITE,
                    aspect=1.45,
                )
        elif coat == "American":
            d.text(
                (W * 0.5, H * 0.51),
                "U.S.",
                anchor="mm",
                font=ImageFont.truetype("C:/Windows/Fonts/timesbd.ttf", int(H * 0.57)),
                fill="#d5af62",
            )
        elif coat == "Magua":
            bar(0.50, 1, WHITE)
        elif coat in ("PrussianGrey", "PrussianBlue"):
            for i in range(3):
                x = 0.2 + i * 0.27
                line(
                    [
                        (x - 0.08, 0.15),
                        (x + 0.065, 0.32),
                        (x - 0.055, 0.62),
                        (x + 0.126, 0.83),
                        (x + 0.09, 0.60),
                        (x, 0.52),
                        (x + 0.127, 0.19),
                    ],
                    GOLD,
                    0.053,
                )
        elif gala:
            oak(0.04, 0.5, 0.92, 0.77, 4)
        elif coat == "French":
            for j in range(3):
                star(0.21 + j * 0.29, 0.5, 0.12, 5, gold)
        for y in [0.062, 0.938]:
            bar(y, 0.049, gold if gala else neck)
    if tile == "board":
        for v in [0.08, 0.92]:
            bar(
                v,
                0.045,
                RED if coat in {"Russian", "MeijiField", "PrussianGrey"} else SHADOW,
            )
        if gala or coat == "PrussianGrey":
            for f in [0, math.pi, 0.5 * math.pi]:
                pts = [
                    (i / 150, 0.5 + 0.275 * math.sin(i / 150 * 29 + f))
                    for i in range(151)
                ]
                line(pts, SHADOW, 0.071)
                line(pts, GOLD, 0.044)
        if coat in {"American", "Russian", "MeijiField", "British"}:
            for j in range(4 if coat == "American" else 3):
                star(
                    0.27 + j * 0.196,
                    0.5,
                    0.092,
                    5,
                    WHITE
                    if coat == "American"
                    else DARK
                    if coat in {"Russian", "MeijiField"}
                    else gold,
                )
    if tile == "ribbon":
        for i, c in enumerate(
            [
                "bc393c",
                "e1c684",
                "51749a",
                "e6d5a6",
                "363837",
                "b13032",
                "ca9552",
                "dbd0b7",
                "454e7a",
                "aa2731",
                "f4d7b1",
                "aa2731",
            ]
        ):
            line([((i + 0.5) / 12, 0), ((i + 0.5) / 12, 1)], "#" + c, 0.091)
        for v in [0.064, 0.918]:
            bar(v, 0.045, SHADOW)
    if tile == "order":
        bar(0.5, 1, gold)
        star(0.5, 0.5, 0.54, 32, GOLD, 0.56, 1)
        for r, c in [
            (0.365, SHADOW),
            (0.311, gold),
            (0.243, RED),
            (0.146, WHITE),
            (0.116, "#aa2523"),
        ]:
            disk(0.5, 0.5, r, r, c)

    if tile == "device":
        circles = {
            "Schirmmutze": ["#202120", WHITE, RED],
            "Furazhka": ["#d9c7a7", "#242324", "#d98c2e", "#232124", "#e29437"],
            "FiveColour": [RED, "#edc43d", "#344879", WHITE, DARK],
            "Ros": [RED, GOLD, RED],
        }.get(hat)
        if hat == "Spike":
            bar(0.5, 1, gold)
            disk(0.50, 0.49, 0.106, 0.165, SHADOW)
            star(0.50, 0.49, 0.137, 7, GOLD, aspect=1.32)
        elif circles:
            for i, c in enumerate(circles):
                r = 0.49 * (1 - i / len(circles))
                disk(0.5, 0.5, r, r, c)
        elif hat == "Feldkappe":
            disk(0.5, 0.5, 0.5, 0.50, gold)
            disk(0.5, 0.5, 0.411, 0.411, "#39281c")
            d.text(
                (W * 0.5, H * 0.51),
                "FJI",
                anchor="mm",
                font=ImageFont.truetype("C:/Windows/Fonts/timesbd.ttf", int(H * 0.36)),
                fill=GOLD,
            )
        elif hat in {"MeijiCap", "PlumedKepi"}:
            star(0.5, 0.5, 0.46, 5, GOLD, aspect=1)
        else:
            if hat in {"Visor", "Berretto"}:
                for side in [-1, 1]:
                    for j in range(6):
                        x = 0.5 + side * (0.05 + 0.043 * j)
                        line(
                            [(x, 0.5), (x + side * 0.13, 0.65 - j * 0.084)], GOLD, 0.052
                        )
                poly(
                    [
                        (0.32, 0.61),
                        (0.68, 0.61),
                        (0.63, 0.31),
                        (0.5, 0.18),
                        (0.37, 0.31),
                    ],
                    gold,
                )
                disk(0.5, 0.67, 0.087, 0.165, GOLD)
            else:
                for side in [-1, 1]:
                    line(
                        [(0.5 + side * 0.23, 0.18), (0.5 - side * 0.24, 0.68)],
                        GOLD,
                        0.063,
                    )
                star(0.5, 0.77, 0.181, 5, GOLD, aspect=1)
                for side in [-1, 1]:
                    for k in range(9):
                        a = k * 0.26
                        disk(
                            0.5 + side * 0.367 * math.sin(a),
                            0.45 - 0.344 * math.cos(a),
                            0.059,
                            0.052,
                            gold,
                        )
    y, x = np.indices((H, W), dtype=np.float32)
    arr = np.array(im, dtype=np.float32)
    if tile not in ("legs", "arm", "back", "front"):
        arr *= (1 + 0.085 * np.cos(3 * y / H) + 0.065 * np.sin(6 * x / W))[..., None]
    if tile in ("brass", "silver", "azure", "ruby", "ivory"):
        arr *= (1 + 0.19 * np.sin(6 * y / H) - 0.17 * np.cos(6.28 * x / W))[..., None]
    if tile in ("front", "back"):
        arr *= (
            1
            + 0.052
            * np.cos(x / W * 81 + y / H * 12)
            * np.exp(-(((y / H - 0.596) / 0.114) ** 2))
        )[..., None]
    return Image.fromarray(np.clip(arr, 0, 255).astype("uint8"))


if __name__ == "__main__":
    size = 2048
    for row in styles:
        img = Image.new("RGB", (size, size))
        for kind, (a, b, c, d) in tiles.items():
            x, y, X, Y = [round(v * size) for v in [a, 1 - d, c, 1 - b]]
            img.paste(fabric(row, kind, X - x, Y - y), (x, y))
        path = ROOT / ".artifacts/wardrobe/ArmyCommand" / row[0] / "Cloth.png"
        path.parent.mkdir(exist_ok=True, parents=True)
        img.save(path)
