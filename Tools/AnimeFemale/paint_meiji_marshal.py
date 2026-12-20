"""Paint the marshal's embroidery, silk, wool and hair atlases."""

from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[2] / "Assets/AnimeFemale"
palette = (
    "242437",
    "ad2133",
    "f5e7d5",
    "131324",
    "d9a94d",
    "27263a",
    "842331",
    "cd2638",
    "96202b",
    "232236",
    "35334a",
    "191829",
    "c3944e",
    "a31a2c",
    "f6e7d6",
    "b47c32",
)


def laurel(tile):
    d = ImageDraw.Draw(tile)
    d.line([(8, 208), (68, 162), (142, 112), (239, 68)], fill="#e1b95b", width=6)
    for i in range(6):
        x = 18 + 35 * i
        y = 200 - 22 * i
        for sign in [-1, 1]:
            pts = []
            for t in np.linspace(0, 1, 23):
                pts.append(
                    (
                        x + (49 if sign > 0 else 12) * t + sign * 11 * np.sin(np.pi * t),
                        y + sign * 67 * t - 13 * np.sin(np.pi * t),
                    )
                )
            for t in np.linspace(1, 0, 23):
                pts.append(
                    (
                        x + (49 if sign > 0 else 12) * t - sign * 10 * np.sin(np.pi * t),
                        y + sign * 67 * t + 9 * np.sin(np.pi * t),
                    )
                )
            d.polygon(pts, fill="#f7cb71")
            d.line(pts[:20], fill="#c08132", width=4)


def feather(tile):
    # Paint directly in the coordinates of the full overlapping skirt panel.
    d = ImageDraw.Draw(tile)

    def shaft(t):
        return 65 + 107 * t + 14 * np.sin(5 * t), 197 - 84 * t

    for i in range(72):
        t = i / 72
        x, y = shaft(t)
        for s in (-1, 1):
            w = np.sin(t * np.pi) ** 0.72 * (30 if s < 0 else 25) * (0.78 + 0.22 * np.cos(i * 2.65))
            pts = [
                (x, y),
                (x + s * 0.56 * w, y - w * (0.51 - 0.26 * s)),
                (x + s * w + 6, y - w * (0.78 - 0.42 * s)),
                (x + s * w * 0.4 - 1, y + 0.9 - w * (0.37 - 0.2 * s)),
                (x - 2, y + 5),
            ]
            d.polygon(pts, fill=("#fff3e6", "#ead5c1", "#f7ede5")[i % 3])
    d.line([shaft(t) for t in np.linspace(-0.09, 1, 80)], fill="#e2ad57", width=3)
    for s in (-1, 1):
        for i in range(3):
            x, y = 64 + s * 7 * i, 199 + 2 * i
            d.polygon(
                [(x, y), (x + s * 12, y - 4), (x + s * 20, y - 12), (x + s * 8, y - 10)], fill="#e5b454"
            )
    d.arc((37, 194, 98, 210), 0, 180, fill="#f4bd54", width=3)


def paint():
    v, u = np.mgrid[0:256, 0:256] / 255
    atlas = Image.new("RGB", (1024, 1024))
    for i, code in enumerate(palette):
        shade = 1.03 - 0.08 * v + 0.013 * np.cos(135 * u + 19 * v)
        if i in (0, 5, 10):
            shade += 0.065 * np.cos(4 * np.pi * u) + 0.056 * np.sin(v * np.pi)
        if i in (4, 15):
            shade += (
                0.33 * np.exp(-(((v - 0.32 - 0.08 * np.cos(6 * u)) / 0.16) ** 2))
                + 0.12 * np.cos(5 * np.pi * v)
                - 0.10 * v
            )
        if i == 14:
            shade += 0.052 * np.sin(np.pi * u) ** 2 - 0.13 * np.cos(np.pi * u) ** 6
        if i in (1, 7, 13):
            shade += 0.11 * np.sin(u * np.pi) + 0.05 * np.cos(14 * v)
        tile = Image.fromarray(np.clip(shade[..., None] * list(bytes.fromhex(code)), 0, 255).astype("uint8"))
        if i == 8:
            laurel(tile)
        if i == 9:
            feather(tile)
        if i == 12:
            d = ImageDraw.Draw(tile)
            for j, c in enumerate(["#aa3034", "#2b4974", "#f1dbba", "#9e2c36"]):
                x = 4 + 62 * j
                d.rectangle((x, 0, x + 58, 255), fill=c)
                for k in (6, 50):
                    d.rectangle((x + k, 0, x + k + 4, 255), fill="#eec27c" if j != 2 else "#cc393b")
        atlas.paste(tile, (i % 4 * 256, i // 4 * 256))
    atlas.save(OUT / "MeijiMarshalFabric.png", optimize=True)
    v, u = np.mgrid[0:512, 0:256]
    v = 1 - v / 511
    u = u / 255
    a = np.clip((u - 0.01) / 0.73, 0, 1)
    light = (
        0.52
        + 0.56 * np.sin(a * np.pi) ** 0.63
        + 0.05 * np.sin(85 * a + np.sin(29 * v))
        + 0.11 * np.sin(v * 3)
    )
    glint = np.exp(-(((v - 0.79 + 0.018 * np.sin(9 * a)) / 0.033) ** 2)) + 0.45 * np.exp(
        -(((v - 0.43 + 0.021 * np.cos(a * 8)) / 0.065) ** 2)
    )
    rgb = light[..., None] * [49, 37, 42] + glint[..., None] * [33, 27, 32]
    rgb = np.where(
        (u > 0.76)[..., None],
        (1 + 0.18 * np.cos(52 * u) + 0.12 * np.sin(161 * v))[..., None] * [218, 166, 73],
        rgb,
    )
    Image.fromarray(np.clip(rgb, 0, 255).astype("uint8")).save(
        OUT / "MeijiMarshalHairColor.png", optimize=True
    )


if __name__ == "__main__":
    paint()
