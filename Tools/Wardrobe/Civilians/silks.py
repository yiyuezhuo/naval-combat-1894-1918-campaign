"""Draw original civilian silk, calico and wool atlases. No photographs are bundled."""

import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[3] / ".artifacts/wardrobe/Civilians/Society"
# jacket, braid, border, flower, neckwear, skirt, belt
swatches = {
    "Dock": "ded4bc 7a5946 51443c ac774e 8a3f32 474448 59433a",
    "Walk": "573962 312439 252032 a56992 52305e 50325e 281e32",
    "Ball": "e4afa6 fbe2c4 b77d55 ac3953 ab5667 eec6b8 cd7879",
    "Blouse": "f7f1e2 b2bdb9 31444d 914338 883037 233743 5c3529",
    "Maid": "27252a b9b4ac 18161e cda88b 252330 242329 fcf8ee",
    "Haori": "374650 6e8593 242c37 a56e42 90734f 51636f 665240",
    "Hakama": "191a21 f3f1e6 12121a 84654f f8f3eb 55535a 2e3038",
    "Magua": "292535 665458 15131c a32c24 a47150 647087 332e36",
    "Han": "82bbac 9b3245 1d3441 bf4459 5f8a72 98324a 243542",
    "Manchu": "576998 c4d6d2 19223b d74d75 628b7e 576998 29263a",
    "Labour": "374f66 6b8189 26384a 8d6245 827258 57565b 2d323d",
}


def embroidery(d, x, y, r, colors):
    for k in range(3):
        a = k * 2.1
        d.polygon(
            [
                (x, y),
                (x + r * math.cos(a - 0.22), y + r * math.sin(a - 0.22)),
                (x + 1.65 * r * math.cos(a), y + 1.65 * r * math.sin(a)),
                (x + r * math.cos(a + 0.22), y + r * math.sin(a + 0.22)),
            ],
            "#82a18a",
        )
    for k in range(8):
        a = k * math.pi / 4
        u, v = x + 0.62 * r * math.cos(a), y + 0.62 * r * math.sin(a)
        w = 0.405 * r
        d.ellipse((u - w, v - w, u + w, v + w), colors[k % 2])
    d.ellipse((x - r * 0.31, y - r * 0.31, x + r * 0.31, y + r * 0.31), "#eac375")


def atlas(key):
    upper, cord, trim, rose, tie, lower, belt = swatches[key].split()
    hair = key in ("Walk", "Ball", "Blouse", "Maid", "Dock")
    palette = [
        upper,
        "fff8ef",
        "dfb478",
        cord,
        trim,
        "d2a460",
        rose,
        tie,
        lower,
        belt,
        "1d1921",
        "4b3029" if hair else "221e29",
        trim if key in ("Han", "Manchu") else "f5ebd7",
        upper if key != "Han" else lower,
        "784739" if hair else "312635",
        "36232a" if hair else "18151c",
    ]
    out = Image.new("RGB", (1024, 1024))
    v, u = np.mgrid[0:256, 0:256]
    x, y = u / 256, v / 256
    rng = np.random.default_rng(917)
    for i, c in enumerate(palette):
        m = 1 + 0.019 * rng.normal(size=x.shape) + 0.015 * np.sin(u * 2.15 - v * 1.93)
        if i in (0, 8, 13):
            m += 0.027 * np.sin(math.tau * 6 * x + 0.75 * np.sin(6 * y)) + 0.012 * np.sin(83 * x + 3 * y)
        if i in (2, 5, 9):
            m += 0.14 * np.cos(10 * y - 0.6) - 0.09 * np.cos(4 * math.pi * x)
        if i in (11, 14, 15):
            m += 0.08 * np.sin(137 * x + np.cos(5 * y)) + 0.38 * np.exp(
                -(((y - 0.37 + 0.02 * np.sin(x * 13)) / 0.104) ** 2)
            )

        if key == "Dock" and i == 8:
            m += 0.022 * np.sin((u - v) * 1.23)
        if key == "Haori" and i in (0, 8):
            m += 0.06 * np.cos((u + v) * 0.51) * np.cos((u - v) * 0.51)
        if i == 8 and key == "Hakama":
            m += 0.26 * np.cos(18 * math.pi * (u - 3) / 250) + 0.075 * np.cos(36 * math.pi * (u - 3) / 250)
        if i == 0 and key == "Magua":
            m += 0.044 * np.sin(9 * math.pi * (x + y)) * np.cos(9 * math.pi * (x - y))
        if key == "Blouse" and i == 3:
            m += 0.065 * np.cos(v * 1.3)
        if key == "Ball" and i == 8:
            m += 0.125 * np.exp(-(((y - 0.48) / 0.38) ** 2))
        tile = Image.fromarray(np.clip(m[:, :, None] * list(bytes.fromhex(c)), 0, 255).astype("uint8"))
        d = ImageDraw.Draw(tile)
        if i == 12:
            for h in (9, 17, 238, 246):
                d.line((0, h, 256, h), "#d5ac70", 4)
            if key in ("Han", "Manchu"):
                d.line([(u, 128 + 48 * math.sin((u - 3) * math.tau / 250)) for u in range(256)], "#a58d5d", 7)
                embroidery(d, 73, 151, 45, ["#dda56f", "#e78375"])
                embroidery(d, 191, 92, 33, ["#92cfc0", "#d2e8cb"])
            else:
                for j in range(3):
                    d.arc((j * 83 - 4, 22, j * 83 + 88, 226), 0, 180, "#d4bf9e", 8)
                    d.arc((j * 83 + 7, 29, j * 83 + 77, 195), 0, 180, "#e0cead", 5)
        if i == 13 and key in ("Han", "Manchu", "Ball"):
            for k in range(2):
                z = 214 - 103 * k
                d.line(
                    [(128 + 68 * math.sin(2 * math.pi * j / 105), z - j) for j in range(106)], "#ac925e", 4
                )
                embroidery(d, 77, z - 13, 34, ["#dfa670", "#ffe7c3"])
                embroidery(d, 178, z - 70, 27, ["#d58a91", "#fdd8ad"])
        if i == 0 and key == "Manchu":
            for xx, yy in [(55, 76), (181, 187)]:
                embroidery(d, xx, yy, 15, ["#a48ca6", "#ba99a0"])
        out.paste(tile, (i % 4 * 256, i // 4 * 256))
    out.save(OUT / (key + ".png"))


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True, parents=True)
    for key in swatches:
        atlas(key)
