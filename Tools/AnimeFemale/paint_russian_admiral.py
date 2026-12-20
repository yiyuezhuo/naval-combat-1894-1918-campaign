"""Material swatches and gilt embroidery for the Russian naval dresses."""

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path("Assets/AnimeFemale")


def laurel():
    # Two sprays, each rising from its own end of the collar / cuff repeat.
    tile = Image.new("RGB", (768, 768), "#242430")
    pen = ImageDraw.Draw(tile)

    def stroke(points, width, color):
        pen.line([(round(x * 3), round(y * 3)) for x, y in points], color, width * 3, joint="curve")

    for s in (-1, 1):

        def xy(t, off=0, s=s):
            return 128 + s * (119 - 117 * t), 155 - 36 * np.sin(t * np.pi) + off

        stroke([xy(t) for t in np.linspace(0, 1, 32)], 6, "#95632d")
        stroke([xy(t, -2) for t in np.linspace(0, 1, 32)], 3, "#ffe4a0")
        for j, t in enumerate(np.linspace(0.05, 0.87, 5)):
            for direction in (1, -1):
                x, y = xy(t, 0.5)
                dx = -s * (22 + 4 * np.sin(t * 5))
                dy = direction * (54 + 17 * np.sin(t * 4 + j))
                a = np.linspace(0, 1, 11)
                X = x + a * dx + s * 6 * np.sin(np.pi * a)
                Y = y + a * dy
                w = 10 * np.sin(np.pi * a) ** 0.71
                leaf = np.c_[np.r_[X + w, (X - w)[::-1]], np.r_[Y, Y[::-1]]]
                pen.polygon([tuple(v * 3) for v in leaf], fill="#deb66e")
                stroke(list(zip(X, Y)), 2, "#fff2b7")
                stroke(list(zip(X - w, Y)), 2, "#a66f31")
    for y in (13, 24, 232, 243):
        stroke([(0, y), (256, y)], 4, "#e3bd76")
    return tile.resize((256, 256), Image.Resampling.LANCZOS)


def paint():
    palette = (
        "292932",
        "7d2035",
        "272731",
        "1e1b22",
        "d9ac5e",
        "841c32",
        "211f29",
        "171821",
        "24232e",
        "11121b",
        "272831",
        "3c353e",
        "bfbec5",
        "13141b",
        "38353f",
        "cda361",
    )
    atlas = Image.new("RGB", (1024, 1024))
    v, u = np.mgrid[0:256, 0:256] / 255
    for i, code in enumerate(palette):
        light = 1.02 - 0.055 * v + 0.014 * np.cos(403 * u + 61 * v)
        if i in (2, 8, 10):
            light += 0.102 * np.sin(np.pi * u) ** 2 - 0.22 * np.cos(np.pi * u) ** 8
        if i in (0, 1, 5, 8):
            light += 0.062 * np.cos(4 * np.pi * u) + 0.047 * np.sin(np.pi * v)
        if i in (3, 7, 13, 14):
            light += 0.17 * np.cos(2 * np.pi * u) ** 6 + 0.19 * np.exp(-(((v - 0.3) / 0.14) ** 2))
        if i in (4, 15):
            light += (
                0.34 * np.exp(-(((v - 0.33 - 0.08 * np.cos(2 * np.pi * u)) / 0.15) ** 2))
                + 0.12 * np.cos(6 * np.pi * v)
                - 0.17 * v
            )
        if i == 11:
            # Warm highlights through the charcoal knit.
            light += 0.15 * np.sin(np.pi * u) ** 4 - 0.23 * u**3 + 0.07 * np.cos(7 * v)
        if i == 12:
            hair = u + 0.012 * np.sin(13 * v + 16 * u) + 0.04 * v
            light += (
                0.14 * np.sin(np.pi * v)
                - 0.17 * v**4
                + 0.068 * np.sin(496 * hair)
                + 0.07 * np.cos(307 * hair + u)
            )
        tile = Image.fromarray(
            np.clip(light[..., None] * np.array(list(bytes.fromhex(code))), 0, 255).astype("uint8")
        )
        if i == 6:
            tile = laurel()
        atlas.paste(tile, (256 * (i % 4), 256 * (i // 4)))
    atlas.save(ROOT / "RussianAdmiralFabric.png", optimize=True)

    v, u = np.mgrid[0:512, 0:256]
    v = v / 511
    u = u / 255
    sheen = np.exp(-(((v - 0.24 + 0.016 * np.cos(17 * u)) / 0.042) ** 2))
    wave = np.exp(-(((v - 0.71 + 0.034 * np.sin(u * 15)) / 0.072) ** 2))
    light = (
        0.87
        + 0.18 * np.sin(np.pi * u / 0.75) ** 2
        + 0.13 * sheen
        + 0.08 * wave
        + 0.031 * np.cos(113 * u + 6 * v)
        + 0.012 * np.sin(258 * u - 2 * v)
    )
    silver = (
        light[..., None] * [195, 194, 201] + sheen[..., None] * [21, 13, 2] + wave[..., None] * [16, 9, -3]
    )
    silver[:, 194:] = [92, 32, 50]
    Image.fromarray(np.clip(silver, 0, 255).astype("uint8")).save(
        ROOT / "RussianAdmiralHairColor.png", optimize=True
    )


if __name__ == "__main__":
    paint()
