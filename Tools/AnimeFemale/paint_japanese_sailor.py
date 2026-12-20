"""Woven whites, navy braid, plain cap band and black bob for the Japanese Sailor set."""

from pathlib import Path

import numpy as np
from PIL import Image

out = Path("Assets/AnimeFemale")
palette = [
    "f1efea",
    "fffdf4",
    "f1efea",
    "191d2b",
    "c99442",
    "282e3e",
    "263853",
    "141a2b",
    "f9f5e9",
    "202539",
    "26364f",
    "282839",
    "283e60",
    "15151e",
    "e4bb66",
    "dddce0",
]
atlas = Image.new("RGB", (1024, 1024))
v, u = np.mgrid[0:256, 0:256] / 255
for index, color in enumerate(palette):
    vshine = 0.023 * np.cos(4 * np.pi * u) + 0.015 * np.sin(12 * v + np.sin(6 * u))
    shade = 1 + vshine + 0.009 * np.sin(499 * v) * np.sin(350 * u)
    if index in (2, 10):
        shade += 0.059 * np.sin(np.pi * u) ** 2 - 0.154 * np.cos(np.pi * u) ** 12
    if index in (4, 14):
        shade += 0.44 * np.exp(-(((v - 0.29 + 0.083 * np.cos(u * np.pi)) / 0.25) ** 2)) - 0.12 * v
    if index == 7:
        shade += 0.036 * np.cos(7 * np.pi * u)
    image = shade[:, :, None] * list(bytes.fromhex(color))
    if index == 12:
        # The outer two lines meet at the back corners. Allow for UV inset.
        border = np.minimum(0.977 - u, (0.977 - v) * 4.1)
        for start in (0.061, 0.157):
            image[(border > start) & (border < start + 0.047)] = [246, 245, 235]
    atlas.paste(
        Image.fromarray(np.clip(image, 0, 255).astype("uint8")), ((index % 4) * 256, (index // 4) * 256)
    )
atlas.save(out / "JapaneseSailorFabric.png", optimize=True)

v, u = np.mgrid[0:512, 0:256]
u = np.clip((u / 255 - 0.01) / 0.73, 0, 1)
v = 1 - v / 511
silk = (
    0.56 + 0.46 * np.sin(np.pi * u) ** 0.56 + 0.05 * np.cos(81 * u + 7 * v) + 0.054 * np.sin(23 * u - 8 * v)
)
gleam = np.exp(-(((v - 0.814 + 0.012 * np.sin(9 * u)) / 0.029) ** 2)) + 0.32 * np.exp(
    -(((v - 0.64 + 0.02 * np.cos(u * 7)) / 0.047) ** 2)
)
rgb = silk[:, :, None] * [44, 42, 53] + gleam[:, :, None] * [34, 37, 49]
Image.fromarray(rgb.astype("uint8")).save(out / "JapaneseSailorHairColor.png", optimize=True)
