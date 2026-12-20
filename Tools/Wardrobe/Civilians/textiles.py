"""Paint original textile maps for the civilian tailoring blocks and the two Meiji robes."""

import math
import random
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[3] / ".artifacts/wardrobe/Civilians"
OUT.mkdir(parents=True, exist_ok=True)
rng = np.random.default_rng(1897)


def rgb(code):
    return np.array(list(bytes.fromhex(code)), float)


def suits():
    import sys

    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "PeriodInfantry"))
    from layout import tiles

    for key, coat, pants, vest, face, tie in [
        ("Lounge", "8c8375", "877e71", "6a6259", "958d80", "7f2332"),
        ("Frock", "252936", "53545d", "4a4a53", "353846", "343349"),
        ("Evening", "1b1c25", "1e2029", "f5f2e7", "383842", "fffdf2"),
    ]:
        a = Image.new("RGB", (1024, 1024))
        colors = [coat, coat, coat, pants, "2a2830", "161621", "f7f5ed", vest, tie, face, "c9a461", "1c1b22"]
        for (tile, (l, b, r, t)), color in zip(tiles.items(), colors):
            x0, y0, x1, y1 = map(round, (1024 * l, 1024 * (1 - t), 1024 * r, 1024 * (1 - b)))
            v, u = np.mgrid[: y1 - y0, : x1 - x0]
            x, y = u / (x1 - x0), v / (y1 - y0)
            m = 1 + rng.normal(0, 0.019, x.shape) + 0.022 * np.sin((u - v) * 2.1)
            if tile in ("arm", "front", "back", "legs"):
                if key == "Lounge":
                    m += 0.036 * np.sign(np.sin((u + v) * 1.8)) + 0.023 * np.cos(x * 231)
                    m -= 0.05 * ((u % 20 < 1) | (v % 20 < 1))
                if tile == "legs":
                    if key == "Frock":
                        # Match tailor.pinstripe_turns, including its inseam overlap.
                        phase = math.tau * 25 * ((u + 0.5) / (1024 * (r - l)) - 0.5)
                        m += 0.085 * np.cos(phase) + 0.028 * np.cos(2 * phase)
                    else:
                        m += 0.06 * np.sin(43 * x + np.cos(19 * y)) + 0.05 * np.cos(65 * x + 4 * y)
                if tile == "arm":
                    m += (
                        0.081
                        * np.sin(44 * y + 4 * np.cos(2 * np.pi * x))
                        * np.exp(-(((y - 0.53) / 0.19) ** 2))
                    )
            if tile in ("device", "pouch", "belt", "shell"):
                m += 0.14 * np.sin(3.14 * x) - 0.16 * (2 * x - 1) ** 8
            if tile == "leather":
                m *= 0.735 if key == "Evening" else 0.825
                m += 0.024 * np.cos(u * 0.69)
            if tile == "pouch" and key == "Evening":
                m *= 0.83
            if tile == "belt" and key == "Evening":
                m *= 0.81 + 0.145 * np.sin(9.42 * y) + 0.038 * np.sin(12 * x)
            if tile == "belt" and key != "Evening":
                m += (
                    0.29 * ((u + 3 * v) % 38 < 4)
                    if key == "Frock"
                    else 0.6 * ((u % 29 - 14) ** 2 + (v % 22 - 11) ** 2 < 5)
                )
            if tile == "brass":
                m += 0.28 * np.sin(x * 15 + 5 * y)
            a.paste(Image.fromarray(np.clip(m[:, :, None] * rgb(color), 0, 255).astype("uint8")), (x0, y0))
        path = OUT / key / "Cloth.png"
        path.parent.mkdir(exist_ok=True)
        a.save(path)


def petal(d, x, y, r, count, colors, center):
    for k in range(count):
        a = k * math.tau / count - 0.4
        pts = []
        for h in np.linspace(0, math.tau, 15):
            t = 0.55 + 0.49 * math.cos(h) - 0.19 * math.exp(-((min(h, math.tau - h) / 0.23) ** 2))
            s = 0.34 * math.sin(h)
            pts.append(
                (x + r * (math.cos(a) * t - math.sin(a) * s), y + r * (math.sin(a) * t + math.cos(a) * s))
            )
        d.polygon(pts, fill=random.choice(colors), outline="#bc9163" if r > 25 else None)
    d.ellipse((x - r * 0.18, y - r * 0.18, x + r * 0.18, y + r * 0.18), fill=center)


def flowers(d, x, y, r):
    for dx, dy in [(1, 0.6), (-1, -0.6), (-1, 0.64), (0.1, -1.1)]:
        d.polygon(
            [
                (x, y),
                (x + r * dx * 0.25 - r * dy * 0.4, y + r * dy * 0.25 + r * dx * 0.4),
                (x + r * dx * 1.43, y + r * dy * 1.43),
                (x + r * dx * 0.59 + r * dy * 0.4, y + r * dy * 0.59 - r * dx * 0.4),
            ],
            random.choice(["#56766a", "#426565", "#748d72"]),
        )
        d.line([(x, y), (x + r * dx * 1.32, y + r * dy * 1.32)], "#b5b88f", 2)
    for j in range(32):
        a = j * 2.4
        t = math.sqrt(j / 32)
        petal(
            d,
            x + r * t * math.cos(a),
            y + r * t * math.sin(a) * 0.89,
            r * 0.248,
            4,
            ["#4572b1", "#8ca6d1", "#a6c7ec", "#5768a7", "#c5d3ef"],
            "#ffebb0",
        )


def sprig(d, x, y, w, h):
    for side in [-1, 1]:
        path = [
            (x + w * (t + side * 0.25 * t**2), y - h * t * (1 if side > 0 else 0.72))
            for t in np.linspace(0, 1, 63)
        ]
        d.line(path, fill="#8c5d38", width=4)
        for j in range(6):
            X, Y = path[14 + 9 * j]
            d.line((X, Y, X + side * 38, Y - 26), fill="#876336", width=3)
            petal(
                d,
                X + side * 42,
                Y - 28,
                random.randrange(15, 27),
                5,
                ["#fffaf4", "#ffe8e4", "#f9abb3", "#fcf6ef"],
                "#da9773",
            )


def bamboo(d, x, y, size, angle, height, palette):
    # Tapered leaves share a single branch. Flatten for the long skirt panels.
    def point(u, v):
        return (
            x + size * (u * math.cos(angle) - v * math.sin(angle)),
            y + size * height * (u * math.sin(angle) + v * math.cos(angle)),
        )

    d.line([point(-0.75, 0.17), point(-0.19, 0.01), point(0.34, -0.02)], palette[0], 2)
    for i, (u, v, a, length) in enumerate(
        [
            (-0.49, 0.10, -1.13, 0.83),
            (-0.34, 0.07, 0.84, 0.93),
            (-0.06, 0.0, -0.58, 1.15),
            (0.21, -0.03, 0.54, 1.04),
            (0.28, -0.02, -0.09, 1.27),
        ]
    ):
        contour = []
        for side in (-1, 1):
            for t in np.linspace(0, 1, 13)[::side]:
                s = t * length
                h = side * 0.118 * math.sin(t * math.pi) + 0.19 * t * t
                contour.append(
                    point(u + s * math.cos(a) - h * math.sin(a), v + s * math.sin(a) + h * math.cos(a))
                )
        d.polygon(contour, palette[i % len(palette)])


def komon(d, skirt):
    # The garment maps four panels around the body. Keep the collar corner plain.
    scatter = np.random.default_rng(84 if skirt else 58)
    rows = 7 if skirt else 5
    for j in range(rows):
        for k in range(4):
            x = 47 + 119 * k + (j % 2) * 40 + scatter.integers(-16, 17)
            y = (34 + j * 47 if skirt else 52 + j * 96) + scatter.integers(-16, 17)
            if not skirt and x < 106 and y < 130:
                continue
            bamboo(
                d,
                x,
                y,
                scatter.uniform(14, 22),
                scatter.uniform(-1.2, 1.2),
                0.46 if skirt else 0.74,
                ["#476078", "#3c556e", "#52687c"],
            )
    if not skirt:
        return

    # Drifting ribbons below the tea utensils meet at the atlas inset.
    for h, width, color, offset in [(449, 7, "#425e73", 0), (458, 2, "#b19972", 0), (467, 3, "#778e92", 27)]:
        d.line(
            [
                (u, h + 10 * math.sin(math.tau * (u - 6) / 500) + offset * math.cos(math.tau * (u - 6) / 500))
                for u in range(512)
            ],
            color,
            width,
        )
    bamboo(d, 67, 399, 42, -0.87, 0.45, ["#839892", "#bd9f70", "#9aac9e"])
    bamboo(d, 392, 419, 48, -0.39, 0.45, ["#789290", "#bf9a6b", "#acb6a2"])

    # A shallow footed bowl and a lacquered, lidded natsume.
    d.rounded_rectangle((135, 424, 178, 431), 3, "#be8859")
    d.polygon([(103, 401), (113, 416), (134, 425), (179, 425), (197, 417), (209, 401)], "#c49e73")
    d.ellipse((103, 393, 209, 409), "#dfccb1")
    d.ellipse((110, 398, 202, 407), "#788778")
    d.arc((123, 405, 195, 420), 16, 162, "#9a6c4f", 2)
    d.rounded_rectangle((273, 370, 344, 415), 14, "#b7865e")
    d.rounded_rectangle((276, 371, 341, 412), 13, "#82544b")
    d.ellipse((275, 369, 342, 378), "#be9363")
    d.line((274, 384, 343, 384), "#e1bd8a", 2)
    bamboo(d, 305, 399, 20, -0.72, 0.46, ["#d9b785", "#b98f6a"])


def komon_obi(d):
    for h in (24, 40, 472, 488):
        d.line((0, h, 512, h), "#e1b677", 4)
    for y, angle in [(128, -0.35), (384, 0.35)]:
        for offset, width, color in [(0, 27, "#ba8351"), (20, 3, "#daac70")]:
            d.line(
                [(u, y + offset + 39 * math.sin(math.tau * (u - 6) / 500 + angle)) for u in range(512)],
                color,
                width,
            )
    bamboo(d, 115, 147, 76, -0.42, 1.22, ["#d69f5c", "#e5bc7c", "#c89155"])
    bamboo(d, 350, 363, 78, 2.82, 1.22, ["#d69f5c", "#e5bc7c", "#c89155"])


def robes(festive):
    if festive:
        # Preserve the original Furisode palette sequence independently of Komon.
        # The old atlas drew two sets of 136 blossoms, an obi, and four hem flowers.
        random.seed(1897)
        for petals, shades in [(136 * 5, 2), (7 * 9 * 6, 3), (140 * 5, 2)]:
            for _ in range(petals):
                random.randrange(shades)
    colors = [
        "f0ecdf" if festive else "324760",
        "fcf8f1",
        "c9433e" if festive else "d1ab74",
        "9f303c" if festive else "ab713d",
        "c18656",
        "f0cd86",
        "e1b0a1",
        "a93838",
        "f3ece0" if festive else "30455e",
        "e9cfa0",
        "28212a",
        "231c24",
        "f1d9a5",
        "693248",
        "3b3141",
        "171320",
    ]
    a = Image.new("RGB", (2048, 2048))
    for i, c in enumerate(colors):
        v, u = np.mgrid[0:512, 0:512]
        x, y = u / 512, v / 512
        m = 1 + 0.018 * np.sin(2 * u + v) + 0.022 * np.cos(41 * x + np.sin(y * 8))
        if i in (11, 14, 15):
            m += 0.095 * np.sin(243 * x + np.sin(y * 3)) + 0.44 * np.exp(
                -(((y - 0.36 - 0.013 * np.sin(x * 17)) / 0.074) ** 2)
            )
        if i in (3, 4, 5, 6, 9, 12):
            m += 0.08 * np.sin(3.14 * y) - 0.12 * (2 * y - 1) ** 6
        if not festive and i == 3:
            m += 0.03 * np.sin(v * 1.75)
        if not festive and i == 8:
            m -= 0.21 * np.clip((y - 0.60) / 0.38, 0, 1)
        col = m[:, :, None] * rgb(c)
        if festive and i in (0, 8):
            f = np.clip((y + 0.073 * np.sin(x * 11) - 0.274) * 1.76, 0, 1)
            col = col * (1 - f[:, :, None]) + rgb("d8ab82") * f[:, :, None]
        tile = Image.fromarray(np.clip(col, 0, 255).astype("uint8"))
        d = ImageDraw.Draw(tile)
        if i in (0, 8):
            if festive:
                sprig(d, 48, 495, 150, 241)
                sprig(d, 392, 476, -110, 282 if i == 8 else 213)
                for xx, yy, rr in [(94, 375, 57), (179, 424, 49), (331, 352, 41), (408, 400, 55)]:
                    flowers(d, xx, yy, rr)
                for j in range(23):
                    petal(
                        d,
                        random.randint(30, 487),
                        random.randint(127, 492),
                        random.randint(6, 13),
                        5,
                        ["#fff3eb", "#ffdfd4"],
                        "#bc8255",
                    )
            else:
                komon(d, i == 8)
        if i == 3 and not festive:
            komon_obi(d)
        if i == 3 and festive:
            for j in range(7):
                for k in range(9):
                    xx, yy = k * 70 - 4 + j % 2 * 35, j * 84 + 4
                    d.regular_polygon((xx, yy, 39), 6, rotation=30, outline="#e8bc67", width=3)
                    petal(d, xx, yy, 27, 6, ["#fee7ae", "#f6c66c", "#d5a347"], "#9a4335")
            for h in (12, 22, 490, 500):
                d.line((0, h, 512, h), fill="#f8d18a", width=4)
        a.paste(tile, (512 * (i % 4), 512 * (i // 4)))
    a.save(OUT / ("Furisode.png" if festive else "Komon.png"))


if __name__ == "__main__":
    suits()
    robes(False)
    robes(True)
