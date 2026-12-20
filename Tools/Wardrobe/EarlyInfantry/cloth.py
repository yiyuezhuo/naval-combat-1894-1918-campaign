"""Draw original 1890s facings, unit patch, helmet plates and woven cloth."""

import json
import sys
from pathlib import Path
from PIL import Image, ImageFont, ImageDraw
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "PeriodInfantry"))
from layout import tiles, ROOT
from atlas import swatch, rgb


def cloth(row, kind, W, H):
    name = row[0].removeprefix("Early")
    jp = name.startswith("Meiji")
    code = {
        "Cuba": "Spanish",
        "Tsar": "Russian",
        "Dual": "Austrian",
        "France": "French",
    }.get(name, "Japanese" if jp else "Plain")
    wool, pants, leg, hat, band, neck, strap, gold, tab = map(rgb, row[-1].split())
    old = swatch([code, row[-1]], kind, W, H)
    Y, X = np.indices((H, W))
    u = (X + 0.5) / W
    v = 1 - (Y + 0.5) / H
    ax = abs(u - 0.5) * 0.54
    x = (u - 0.5) * 0.54
    z = 0.90 + 0.87 * v
    c = np.asarray(old, dtype=float).copy()

    def finish():
        return Image.fromarray(np.uint8(np.clip(c, 0, 255)))

    def weave():
        c[:] += (1.95 * np.sin(X * 1.66 + Y * 2.7) + 0.99 * np.cos(X * 2.45 - Y * 1.2))[
            ..., None
        ]

    def button(dx, dz, r):
        size = np.hypot(dx, dz)
        c[size < 1.30 * r] *= 0.55
        c[size < r] = gold
        c[(size < r) & (dz < -0.34 * r)] *= 0.69
        c[(dx + 0.23 * r) ** 2 + (dz - 0.32 * r) ** 2 < (0.25 * r) ** 2] = [
            243,
            222,
            180,
        ]

    if kind in ("front", "back", "arm") and name == "Huai":
        c[:] = wool
        if kind == "arm":
            c[v > 0.912] = tab
        else:
            collar = np.sqrt(x * x + (z - 1.745) ** 2)
            edge = (collar < 0.144) | (z < 1.10)
            if kind == "front":
                flap = np.interp(
                    z, [1.07, 1.36, 1.61, 1.66], [-0.207, -0.214, -0.096, 0]
                )
                edge |= (abs(x - flap) < 0.025) & (z < 1.661)
                # Twin cloud-scroll motifs above the split hem.
                edge |= (
                    ((ax < 0.043) & (z < 1.192))
                    | ((ax - 0.029) ** 2 + (z - 1.192) ** 2 < 0.035**2)
                    | ((x**2 + (z - 1.219) ** 2) < 0.025**2)
                )
                edge &= ~(
                    ((ax - 0.031) ** 2 + (z - 1.191) ** 2 < 0.014**2) & (ax > 0.024)
                )
            c[edge] = tab
            c[edge & ~np.roll(edge, 3, 0)] *= 0.76
            r = np.hypot(x, z - 1.427)
            c[r < 0.121] = [32, 26, 34]
            c[r < 0.117] = [229, 206, 158]
            c[(r > 0.111) & (r < 0.113)] = [118, 83, 45]
        weave()
        im = finish()
        if kind != "arm":
            # Front DCC +X is viewer right. Rotate the reading order on the back.
            plate = Image.new("RGBA", (440, 440))
            d = ImageDraw.Draw(plate)

            def word(x, y, txt, size):
                d.text(
                    (x, y),
                    txt,
                    anchor="mm",
                    font=ImageFont.truetype("C:/Windows/Fonts/simkai.ttf", size),
                    fill="#241e1b",
                    stroke_width=1,
                )

            word(220, 55, "字盛", 46)
            word(220, 106, "營右軍左", 47)
            word(220, 202, "淮", 127)
            word(220, 327, "勇", 125)
            word(331, 244, "哨", 40)
            word(331, 292, "隊", 40)
            if kind == "back":
                plate = plate.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            plate = plate.resize(
                (round(W * 0.23 / 0.54), round(H * 0.23 / 0.87)),
                Image.Resampling.LANCZOS,
            )
            im.paste(
                plate,
                (
                    (W - plate.width) // 2,
                    round(H * (1.77 - 1.427) / 0.87 - plate.height / 2),
                ),
                plate,
            )
        return im
    if kind in ("front", "back") and name not in ("Cuba", "France", "Dual"):
        c[:] = wool
        c *= (
            1
            + (0.055 * np.sin(x * 143 + z * 14) * np.exp(-(((z - 1.26) / 0.12) ** 2)))[
                ..., None
            ]
        )
        if kind == "front":
            seam = x - (0.033 if name == "Tsar" else -0.014)
            visible = (z > 1.47) if name == "Tsar" else np.ones_like(z, dtype=bool)
            c[(abs(seam) < 0.002) & visible] *= 0.60
            if name in ("Prussia", "Britain"):
                c[abs(seam) < 0.002] = tab
            if name == "Tsar":
                buttons = [1.66, 1.598, 1.536]
            else:
                count = 7 if name in ("Prussia", "Britain") else 5
                buttons = np.linspace(1.652, 1.33, count)
            for h in buttons:
                button(x - (0.025 if name == "Tsar" else 0), z - h, 0.009)
        collar = (ax < 0.096) & (z > 1.665 + 0.17 * ax)
        c[collar] = neck
        c[collar & ~np.roll(collar, -3, 0)] *= 0.73
        if name == "Italy":
            c[collar & (ax > 0.016) & (ax < 0.068)] = tab
            button(ax - 0.043, z - 1.685, 0.005)
        if name != "Regular":
            epaulet = (ax > 0.088) & (ax < 0.194) & (z > 1.688 - 0.295 * ax)
            c[epaulet] = [215, 205, 180] if name == "Prussia" else tab
            button(ax - 0.105, z - 1.663, 0.005)
        if name not in ("Regular", "Tsar"):
            guide = (
                0.136 - (1.65 - z) * 0.08
                if kind == "front"
                else abs(0.138 - (1.65 - z) * 0.7)
            )
            active = (z > 1.28) & (ax < 0.183)
            c[(abs(ax - guide) < 0.016) & active] *= 0.54
            c[(abs(ax - guide) < 0.013) & active] = strap
            c[(abs(abs(ax - guide) - 0.010) < 0.001) & active] *= 1.2
            if kind == "front":
                c[(abs(ax - guide) < 0.016) & (abs(z - 1.437) < 0.01)] = gold * 0.86
                c[(abs(ax - guide) < 0.011) & (abs(z - 1.437) < 0.006)] = strap
        weave()
    if kind == "arm" and name in ("Britain", "Prussia", "Italy"):
        cuff = (
            0.855 - 0.084 * np.clip(1 - abs(u - 0.5) * 4, 0, 1)
            if name == "Britain"
            else 0.858
        )
        c[v > cuff] = tab if name != "Italy" else wool
        c[abs(v - cuff) < 0.006] = tab * 1.15
        for vv in [0.868, 0.917, 0.966]:
            button((u - 0.46) * 0.32, (v - vv) * 0.59, 0.006)
    if kind == "legs" and name != "Cuba":
        c[:] = pants
        h = 0.06 + v * 1.26
        tall = name in ("Tsar", "Prussia")
        puttee = name in ("Overseas", "Huai")
        if row[4] != "Straight":
            height = 0.503 if tall or puttee or name == "Regular" else 0.317
            c[h < height] = leg
            c[(h < height) & (h > height - 0.009)] *= 0.65
            if puttee:
                c[(h < height) & ((h / 0.043 + u) % 1 < 0.09)] *= 0.72
            else:
                c[(h < height) & (abs(u - 0.77) < 0.008)] *= 0.64
                if not tall:
                    for h0 in np.arange(0.18, height, 0.028):
                        button((u - 0.755) * 0.31, h - h0, 0.004)
        weave()
    if kind == "device":
        if name in ("Britain", "Prussia"):
            c[:] = gold
            r = np.hypot((u - 0.5) * 1.65, v - 0.5)
            if name == "Prussia":
                feather = (v - 0.49) / np.maximum(abs(u - 0.5), 0.055)
                c[abs(u - 0.5) > 0.09] *= (
                    0.90 + 0.16 * np.cos(feather * 28)[abs(u - 0.5) > 0.09, None]
                )
            else:
                c *= (0.94 + 0.14 * np.cos(32 * np.arctan2(v - 0.5, (u - 0.5) * 1.65)))[
                    ..., None
                ]
                c[r < 0.21] = [43, 40, 37]
                c[(r > 0.163) & (r < 0.19)] = gold
            im = finish()
            ImageDraw.Draw(im).text(
                (W / 2, H / 2),
                "FR" if name == "Prussia" else "VR",
                font=ImageFont.truetype("C:/Windows/Fonts/timesbd.ttf", int(H * 0.095)),
                anchor="mm",
                fill="#473721" if name == "Prussia" else "#ebce86",
            )
            return im
        if name == "Italy":
            r = np.hypot(u - 0.5, v - 0.5)
            c[:] = [174, 45, 46]
            c[r < 0.37] = [228, 222, 197]
            c[r < 0.24] = [53, 110, 67]
    if kind == "shell" and name == "France":
        # Same UV tile used by the blanket roll. Remap the red cap to band (see early_hats).
        c[:] = [87, 91, 98]
        weave()
    if kind == "band" and name == "France":
        c[v > 0.5] = hat
        c[(v > 0.5) & (abs((u * 4 + 0.5) % 1 - 0.5) < 0.025)] = band
    if kind == "band" and name == "Italy":
        c[(v > 0.83) & (v < 0.95)] = tab
    if kind == "band" and name == "Huai":
        c *= 1 + 0.14 * np.cos(7 * v)[..., None]
    if kind == "black" and name == "Huai":
        c[:] = [36, 29, 30]
        c[(v > 0.04) & (v < 0.105)] = [116, 37, 38]
    return finish()


for row in json.loads((HERE / "styles.json").read_text("utf8")):
    size = 1024
    img = Image.new("RGB", (size, size))
    for kind, (a, b, c, d) in tiles.items():
        x, y, X, Y = map(round, (size * a, size * (1 - d), size * c, size * (1 - b)))
        img.paste(cloth(row, kind, X - x, Y - y), (x, y))
    out = ROOT / ".artifacts/wardrobe/EarlyInfantry" / row[0]
    out.mkdir(parents=True, exist_ok=True)
    img.save(out / "Cloth.png", optimize=True)
# Use the field shoe last with a cloth upper, plain instep and stitched pale sole.
shoe = Image.new("RGB", (256, 256), "#25232b")
d = ImageDraw.Draw(shoe)
d.rectangle((0, 226, 255, 251), fill="#b9aa90")
for y in range(228, 250, 4):
    d.line((0, y, 255, y), fill="#8d816e")
d.line((0, 223, 255, 223), fill="#423d39", width=3)
out = ROOT / ".artifacts/wardrobe/EarlyInfantry/HuaiShoes"
out.mkdir(parents=True, exist_ok=True)
shoe.save(out / "Cloth.png")
