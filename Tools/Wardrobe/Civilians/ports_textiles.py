"""Textile swatches for the Ports collection. No external artwork is used."""

from math import cos, pi, sin, tau
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[3] / ".artifacts/wardrobe/Civilians/Ports"
# Ground, piping, facing, blossom, ties, lower garment, belt, embroidery, motif ground
SWATCHES = {
    "Durumagi": "e8e5d8 b8c0bd d2d2c6 848d97 343340 e5dfcf edecdf b5aa95 e4e2d7",
    "Chima": "96c8b9 f6deb6 523450 cc7e87 842f51 8b3658 783350 f1b979 7e3052",
    "Stamboul": "252c39 141822 151a25 7a2a33 932332 39414e 131820 535967 282e39",
    "Bindalli": "522343 e1b765 722b50 c36158 712c4d 522343 b88a45 f2c97b 522343",
    "Barong": "ede2c6 b5986c d5b789 985336 c2a16e 37394a 705644 ae8758 f1e5cc",
    "Maria": "fff1d6 ddb375 273649 993847 9d3847 942f48 293f4b dca864 314053",
    "Kurta": "f1e5cd b27b3e 923528 f6b844 d86725 ded3bb 983323 f7c572 962d23",
    "Sari": "14554e f5b45a 842138 a42c33 9a2432 a32b37 143c38 f5c15f a52b35",
    "Nurse": "536379 b4c6d3 344559 889ab3 34455d 506075 f9f9f3 e4e7e8 fffefa",
}


def blossom(draw, x, y, r, floss, dark, aspect=1.0):
    for k in range(6):
        a = tau * k / 6

        def p(l, b=0, a=a):
            return (
                x + r * (l * cos(a) - b * sin(a)),
                y + aspect * r * (l * sin(a) + b * cos(a)),
            )

        draw.polygon([p(0.05), p(0.51, -0.21), p(1), p(0.51, 0.21)], floss)
        draw.line([p(0.29), p(0.67)], dark, 1)
    draw.ellipse((x - r * 0.13, y - r * 0.13, x + r * 0.13, y + r * 0.13), "#ffdfa0")


def branch(d, x, y, h, sign, c, dark, aspect=1.0):
    def stem(t):
        return x + sign * (22 * sin(7 * t) + 8 * t), y - h * t

    d.line([stem(i / 80) for i in range(81)], c, 4)
    for i in range(1, 8):
        t = i / 9
        a, b = stem(t)
        s = sign * (1 if i % 2 else -1)
        d.line([(a, b), (a + s * 17, b - 6), (a + s * 31, b - 22)], c, 2)
        if i % 3 == 1:
            blossom(d, a + s * 34, b - 24, 19, c, dark, aspect)
        else:
            d.polygon(
                [
                    (a + s * 9, b - 4),
                    (a + s * 19, b - 16),
                    (a + s * 35, b - 26),
                    (a + s * 26, b - 9),
                ],
                c,
            )
    blossom(d, *stem(1), 22, c, dark, aspect)


def paint(key):
    upper, cord, trim, rose, tie, lower, belt, floss, border = [
        "#" + k for k in SWATCHES[key].split()
    ]
    palette = [
        upper,
        "#fffaf1",
        "#ecc374",
        cord,
        trim,
        "#ba8742",
        rose,
        tie,
        lower,
        belt,
        "#211e26",
        "#241b20",
        border,
        upper,
        lower,
        "#181519",
    ]
    out = Image.new("RGB", (1024, 1024))
    y, x = np.mgrid[0:256, 0:256] / 256
    for i, c in enumerate(palette):
        # Vary the lighting across woven folds, keep repetition below the aliasing threshold.
        a = (
            0.965
            + 0.029 * np.sin(2 * pi * x)
            + 0.009 * np.cos(tau * 6 * x)
            + 0.006 * np.sin(tau * 26 * y)
        )
        if i in (8, 14):
            a += (
                0.043 if key not in ("Stamboul", "Kurta", "Barong") else 0.014
            ) * np.sin(tau * 3 * x + 0.08 * np.sin(y * pi))
        if i in (11, 15):
            a += 0.11 * np.sin(23 * tau * x) + 0.12 * np.sin(4 * pi * x)
        if key == "Barong" and i == 7:
            a += 0.049 * np.sin(tau * 18 * y)
        rgb = np.array(list(bytes.fromhex(c[1:])))
        tile = Image.fromarray(np.clip(a[:, :, None] * rgb, 0, 255).astype(np.uint8))
        d = ImageDraw.Draw(tile)
        if key == "Maria" and i == 8:
            for k in range(2):
                for dx, w, tone in [
                    (25, 20, "#b94b52"),
                    (49, 3, "#e1b479"),
                    (95, 13, "#6f2737"),
                ]:
                    d.rectangle((k * 128 + dx, 0, k * 128 + dx + w, 255), tone)
        if i == 12:
            for z in [10, 24, 229, 243]:
                d.line([(0, z), (255, z)], floss, 5 if z in [10, 243] else 2)
            if key == "Sari":
                for x0 in [0, 128, 256]:
                    d.polygon(
                        [(x0, 42), (x0 + 59, 128), (x0, 214), (x0 - 59, 128)],
                        outline=floss,
                        width=6,
                    )
                    blossom(d, x0, 128, 48, floss, c)
            elif key == "Bindalli":
                for s in [-1, 1]:
                    branch(d, 128 + s * 59, 219, 160, s, floss, c)
            elif key == "Maria":
                for j in range(5):
                    d.arc((51 * j - 8, 44, 51 * j + 59, 212), 0, 180, floss, 4)
                    blossom(d, 51 * j + 25, 129, 29, floss, c)
            else:
                d.line([(j, 129 + 48 * sin(j * pi / 64)) for j in range(256)], floss, 3)
                for x0 in [32, 96, 160, 224]:
                    blossom(d, x0, 128 - 48 * sin(x0 * pi / 64), 36, floss, c)
        if i == 13:
            for sign in [-1, 1]:
                branch(
                    d,
                    128 + sign * 48,
                    247,
                    212,
                    sign,
                    floss,
                    c,
                    0.25 if key == "Barong" else 0.83,
                )
        if i == 14:
            if key == "Bindalli":
                for s in [-1, 1]:
                    branch(d, 128 + s * 56, 225, 105, s, floss, c, 0.26)
                blossom(d, 128, 67, 36, floss, c, 0.185)
            if key in ("Chima", "Sari"):
                for xx, yy in [(65, 84), (189, 195)]:
                    blossom(d, xx, yy, 18, floss, c, 0.214)
        out.paste(tile, (i % 4 * 256, i // 4 * 256))
    out.save(OUT / (key + ".png"))


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True, parents=True)
    for key in SWATCHES:
        paint(key)
