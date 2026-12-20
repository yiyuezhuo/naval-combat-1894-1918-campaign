"""Paint original woven wool, drill, silk, braid and cap tallies. UV origin lower left."""

from pathlib import Path
import json
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageColor

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[2] / ".artifacts/wardrobe/PeriodSailors"
RECT = {
    "cloth": (0, 0.58, 0.5, 1),
    "bib": (0.5, 0.58, 0.75, 1),
    "tie": (0.75, 0.58, 1, 1),
    "collar": (0, 0, 0.4, 0.48),
    "trouser": (0.4, 0, 0.6, 0.48),
    "crown": (0.6, 0, 0.8, 0.48),
    "accent": (0.8, 0, 1, 0.48),
    "band": (0, 0.49, 1, 0.57),
}


def main():
    for key, label, cap, tally, coat, collar, bib, crown, n, variant in json.loads(
        (HERE / "styles.json").read_text("utf8")
    ):
        N = 1024
        im = Image.new("RGB", (N, N), "#20232a")
        for tile, (x, y, xx, yy) in RECT.items():
            a, b, c, d = (
                round(x * N),
                round((1 - yy) * N),
                round(xx * N),
                round((1 - y) * N),
            )
            W, H = c - a, d - b
            col = {
                "cloth": coat,
                "trouser": coat,
                "collar": collar,
                "bib": coat,
                "tie": "20212a",
                "band": "1b1d25",
                "crown": crown,
                "accent": "a52c30" if cap == "Bachi" else "ba985b",
            }[tile]
            X, Y = np.meshgrid(np.arange(W), np.arange(H))
            u = X / W
            v = 1 - Y / H
            base = np.zeros((H, W, 3)) + ImageColor.getrgb("#" + col)
            if tile == "collar":
                # Side and bottom braids make a continuous mitre at each rear corner.
                e = np.minimum((1 - u) * 1.0, v * 3.25)
                for j in range(n):
                    base[(e > 0.042 + j * 0.058) & (e < 0.063 + j * 0.058)] = (
                        218,
                        217,
                        202,
                    )
            if tile == "collar" and key in (
                "British",
                "Japanese",
                "American",
                "Italian",
                "Austrian",
                "Spanish",
                "German",
            ):
                base[(u < 0.32) & (v > 0.53)] = (25, 26, 31)
            if tile == "crown" and key == "Russian":
                base[(abs(v - 0.452) < 0.006) | (abs(v - 0.545) < 0.007)] = (
                    209,
                    209,
                    197,
                )
            if tile == "cloth":
                z = 1.10 + 0.61 * v
                x = (u - 0.5) * 0.52
                region = (abs(x) < np.clip((z - 1.46) * 0.5, 0, 0.081)) & (z >= 1.46)
                if key == "Russian":
                    # End the undershirt inside the open collar at its lower edge.
                    region &= z >= 1.477
                base[region] = ImageColor.getrgb("#" + bib)
                if variant == "stripe":
                    base[region & ((z / 0.025 % 1) < 0.41)] = (44, 60, 84)
                if key == "British":
                    base[region & (z > 1.693)] = (48, 55, 66)
                if key in ("Chinese", "British"):
                    # Braided lanyard dipping toward the centre.
                    t = (x + 0.038) / 0.076
                    curve = 1.57 - 0.169 * np.sin(t * np.pi)
                    band = np.sqrt(1 + (0.169 * np.pi * np.cos(t * np.pi) / 0.076) ** 2)
                    base[(t >= 0) & (t <= 1) & (abs(z - curve) < 0.00165 * band)] = (
                        207,
                        203,
                        188,
                    )
            if tile == "bib":
                count = {"American": 3, "Japanese": 2, "French": 2, "German": 2}.get(
                    key, 0
                )
                for j in range(count):
                    base[abs(v - 0.934 + j * 0.013) < 0.0028] = (
                        (52, 68, 89) if key == "Japanese" else (200, 202, 193)
                    )
            if tile == "tie" and variant == "knot":
                base[(v > 0.49) & (v < 0.66)] = (229, 225, 210)
            if key == "Chinese" and tile == "cloth":
                base[(v > 0.174) & (v < 0.228)] = (61, 50, 42)
                base[(v > 0.177) & (v < 0.225) & (abs(u - 0.5) < 0.035)] = (
                    170,
                    146,
                    99,
                )
            if key == "Chinese" and tile == "trouser":
                base[v < 0.40] = (75, 72, 65)
                base[(v < 0.40) & ((v * 41 - u * 0.8) % 1 < 0.16)] = (55, 54, 51)
            # Restrained twill and folded neck silk; leave the initials sharp below.
            grain = (
                np.sin((X + 2 * Y) * 1.58) * 1.0 + np.cos(X * 0.57 - Y * 1.13) * 0.55
            )
            if tile == "tie":
                grain += np.sin(u * 13 + v * 3) * 4
            if tile == "cloth":
                grain += np.sin(u * 32 + v * 6) * 1.4
            patch = Image.fromarray(np.uint8(np.clip(base + grain[:, :, None], 0, 255)))
            if tile == "collar" and key in ("American", "Italian"):
                # A star in each rear corner, within the braid.
                draw = ImageDraw.Draw(patch)
                draw.polygon(
                    [
                        (
                            W
                            * (
                                0.67
                                + (0.073 if j % 2 == 0 else 0.036)
                                * np.sin(j * np.pi / 5)
                            ),
                            H
                            * (
                                0.885
                                - (0.023 if j % 2 == 0 else 0.011)
                                * np.cos(j * np.pi / 5)
                            ),
                        )
                        for j in range(10)
                    ],
                    fill=(225, 218, 192),
                )
            if key == "French" and tile == "bib":
                # The sitter's right sleeve bears a simple anchor.
                draw = ImageDraw.Draw(patch)
                g = (205, 188, 132)
                i, j = W * 0.24, H * 0.70
                draw.ellipse((i - 2, j + 11, i + 2, j + 15), outline=g)
                draw.line([(i, j + 12), (i, j - 10)], fill=g, width=2)
                draw.line([(i - 6, j + 6), (i + 6, j + 6)], fill=g, width=2)
                draw.line(
                    [
                        (i - 9, j - 3),
                        (i - 6, j - 8),
                        (i, j - 11),
                        (i + 6, j - 8),
                        (i + 9, j - 3),
                    ],
                    fill=g,
                    width=2,
                )
            if tile == "band" and tally:
                draw = ImageDraw.Draw(patch)
                jp = key == "Japanese"
                font = ImageFont.truetype(
                    "C:/Windows/Fonts/" + ("msmincho.ttc" if jp else "timesbd.ttf"),
                    33 if jp else 27,
                )
                draw.text(
                    (W / 2, H * 0.51),
                    tally[::-1] if jp else tally,
                    anchor="mm",
                    font=font,
                    fill="#d5b77a",
                    stroke_width=0,
                )
            im.paste(patch, (a, b))
        p = OUT / key
        p.mkdir(parents=True, exist_ok=True)
        im.save(p / "Cloth.png", optimize=True)


if __name__ == "__main__":
    main()
