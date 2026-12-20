"""Wool, leather, brass, embroidered collar tabs and miniature ribbons."""

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2] / "Assets/AnimeFemale"
PALETTE = [
    "7b8994",
    "a63538",
    "515e6b",
    "535d68",
    "d5b56b",
    "596777",
    "eec992",
    "49352c",
    "8998a5",
    "485662",
    "7b8994",
    "34343c",
    "bc893d",
    "ece8db",
    "262934",
    "823039",
]


def collar(tile):
    # Gold braid and a row of three silver six-pointed stars on each tab.
    draw = ImageDraw.Draw(tile)
    for i in range(12, 246, 6):
        draw.line((8, i, 247, i + 5), fill="#bc914b", width=2)
    for margin, color in ((7, "#795332"), (13, "#ffdf91"), (19, "#9c672d")):
        draw.rectangle((margin, margin, 255 - margin, 255 - margin), outline=color, width=4)
    for x in (57, 128, 199):
        angles = np.arange(12) * np.pi / 6
        radius = np.tile([1, 0.51], 6)
        star = list(zip(x + 32 * radius * np.sin(angles), 128 - 83 * radius * np.cos(angles)))
        draw.polygon(star, fill="#fffdf4", outline="#936129", width=3)
        for j in range(0, 12, 2):
            draw.polygon([star[j], star[j + 1], (x, 128)], fill="#cdd2db")
    return tile


def ribbons(tile):
    draw = ImageDraw.Draw(tile)
    for i, (field, selvedge) in enumerate(
        (("#b53935", "#fff7db"), ("#385e8e", "#c59b59"), ("#ede6ce", "#a42c36"), ("#b02935", "#743442"))
    ):
        x = 8 + i * 60
        draw.rectangle((x, 0, x + 58, 255), fill=field)
        for end in (x + 6, x + 48):
            draw.rectangle((end, 0, end + 4, 255), fill=selvedge)
        for j in range(1, 58, 6):
            draw.line((x + j, 0, x + j, 255), fill="#47353a", width=1)
    return tile


def paint():
    atlas = Image.new("RGB", (1024, 1024))
    v, u = np.mgrid[0:256, 0:256] / 255
    for i, code in enumerate(PALETTE):
        shade = 1.025 - 0.055 * v
        if i in (0, 1, 8):
            shade += 0.037 * np.cos(4 * np.pi * u) + 0.034 * np.sin(np.pi * v)
        if i in (2, 10):
            shade += 0.052 * np.sin(np.pi * u) ** 2 - (0.165 if i == 2 else 0.026) * np.cos(np.pi * u) ** 8
        if i == 7:
            shade += 0.15 * np.exp(-(((v - 0.3) / 0.17) ** 2)) + 0.07 * np.cos(4 * np.pi * u)
        if i == 11:
            shade += 0.10 * np.sin(np.pi * u) ** 4 - 0.12 * u**3
        if i in (4, 12, 13):
            shade += (
                0.31 * np.exp(-(((v - 0.31 - 0.075 * np.cos(2 * np.pi * u)) / 0.155) ** 2))
                + 0.095 * np.cos(6 * np.pi * v)
                - 0.15 * v
            )
        if i == 12:
            shade += 0.06 * np.sin(210 * u + 55 * v)
        tile = Image.fromarray(np.clip(shade[..., None] * list(bytes.fromhex(code)), 0, 255).astype("uint8"))
        if i == 12:
            tile = collar(tile)
        if i == 14:
            tile = ribbons(tile)
        atlas.paste(tile, (256 * (i % 4), 256 * (i // 4)))
    atlas.save(ROOT / "AustrianGeneralFabric.png", optimize=True)

    # Ash-blond overlay for the swept bob, with a subdued sheen below the visor.
    v, u = np.mgrid[0:512, 0:256]
    u = np.clip((u / 255 - 0.01) / 0.73, 0, 1)
    v = v / 511
    light = 0.69 + 0.34 * np.sin(np.pi * u) ** 0.59 + 0.027 * np.sin(71 * u + 6 * v) - 0.08 * v**4
    sheen = np.exp(-(((v - 0.35 + 0.021 * np.sin(8 * u)) / 0.05) ** 2))
    hair = light[..., None] * [226, 207, 175] + sheen[..., None] * [28, 29, 32]
    Image.fromarray(np.clip(hair, 0, 255).astype("uint8")).save(
        ROOT / "AustrianGeneralHairColor.png", optimize=True
    )


if __name__ == "__main__":
    paint()
