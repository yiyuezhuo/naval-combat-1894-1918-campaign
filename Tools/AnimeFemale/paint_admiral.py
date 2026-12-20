"""Wool, silk braid, oxblood lining and blue-black hair for Japanese Admiral."""

from pathlib import Path

import numpy as np
from PIL import Image

assets = Path("Assets/AnimeFemale")


def paint():
    # Tunic, lining, pleated skirt, boot, brass, cape reverse, ribbed cuff, sash,
    # cape, laces, gored skirt, glove, satin, outsole, leather piping, gilt trim.
    palette = (
        "282839",
        "94223d",
        "202035",
        "211e29",
        "e2b75b",
        "98203c",
        "11121e",
        "131422",
        "1b1a2c",
        "11111a",
        "222237",
        "f7f6f5",
        "38374b",
        "100f19",
        "393543",
        "b99452",
    )
    atlas = Image.new("RGB", (1024, 1024))
    v, u = np.mgrid[0:256, 0:256] / 255
    for i, color in enumerate(palette):
        light = 1.02 - 0.04 * v + 0.015 * np.cos(2 * np.pi * (78 * u + 9 * v))
        if i in (2, 8, 10):
            light += 0.11 * np.sin(np.pi * u) ** 2 - 0.22 * np.cos(np.pi * u) ** 8
        if i in (0, 1, 5, 7, 8, 12):
            light += 0.063 * np.cos(4 * np.pi * u) - 0.09 * v**7 + 0.045 * np.sin(np.pi * v)
        if i in (3, 6, 7, 12, 13, 14):
            light += 0.21 * np.cos(2 * np.pi * u) ** 6 + 0.24 * np.exp(-(((v - 0.24) / 0.11) ** 2))
        if i == 6:
            light += 0.36 * (np.cos(18 * np.pi * v) ** 4) + 0.48 * np.cos(np.pi * v) ** 22
        if i in (4, 15):
            light += (
                0.46 * np.exp(-(((v - 0.08 * np.cos(2 * np.pi * u) - 0.40) / 0.15) ** 2))
                - 0.19 * v
                + 0.10 * np.cos(4 * np.pi * v)
            )
        rgb = np.array(list(bytes.fromhex(color)))
        tile = Image.fromarray(np.clip(light[..., None] * rgb, 0, 255).astype("uint8"))
        atlas.paste(tile, (256 * (i % 4), 256 * (i // 4)))
    atlas.save(assets / "AdmiralFabric.png", optimize=True)

    v, u = np.mgrid[0:512, 0:256]
    u = u / 255
    v = v / 511
    fibre = 0.074 * np.cos(87 * u + v) + 0.055 * np.sin(244 * u - 3 * v)
    sheen = np.exp(-(((v - 0.235 + 0.013 * np.sin(21 * u)) / 0.043) ** 2))
    light = 0.83 + 0.24 * np.sin(np.pi * u / 0.75) ** 2 + fibre + 0.62 * sheen
    color = light[..., None] * [31, 29, 40] + sheen[..., None] * [8, 10, 13]
    color[:, 194:] = [101, 38, 57]
    Image.fromarray(color.astype("uint8")).save(assets / "AdmiralHairColor.png", optimize=True)


if __name__ == "__main__":
    paint()
