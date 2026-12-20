"""Make original cloth panels, seams, facings and hardware in the shared UV layout."""

from PIL import Image, ImageColor, ImageDraw, ImageFont
import numpy as np
import math
from layout import rows, OUT, tiles


def rgb(c):
    return np.array(ImageColor.getrgb("#" + c), float)


def rayadillo(tile, u, v):
    """Lay fine stripes along the cloth grain in the shared infantry UVs."""
    strength = 1.0
    if tile == "legs":
        # Straight trousers use a planar projection of two splayed legs.
        # Follow each leg separately, from cuff to crotch. Half-widths and
        # centres in metres are averaged across the two fitted blocks.
        z = 0.06 + v * 1.26
        heights = [0.10, 0.28, 0.45, 0.50, 0.62, 0.70, 0.85, 0.96, 1.04]
        centre = np.interp(
            z, heights, [0.209, 0.205, 0.195, 0.190, 0.153, 0.139, 0.120, 0.110, 0.108]
        )
        radius = np.interp(
            z, heights, [0.082, 0.088, 0.094, 0.093, 0.083, 0.085, 0.103, 0.110, 0.108]
        )
        side = (abs(u - 0.5) * 0.63 - centre) / radius
        # Approximate arc length around the leg. Soften the foreshortened
        # edges where the front and back of the projection fold together.
        phase = 13 * (side + 0.15 * side**3)
        strength = np.clip((1.02 - abs(side)) / 0.33, 0, 1)
        strength *= np.clip((1.06 - z) / 0.16, 0, 1)
    elif tile in ("front", "back"):
        # The tunic follows the thighs below the pockets. Compensate for
        # the flare without moving the pockets, placket or side seams.
        x = (u - 0.5) * 0.54
        z = 0.90 + 0.87 * v
        hem = np.clip((1.15 - z) / 0.11, 0, 1) ** 2
        phase = (x + 0.039 * hem * np.sin(math.pi * x / 0.23)) * (98 / 0.54)
        strength = 1 - 0.65 * hem
    else:
        phase = 76 * u
    return strength * np.cos(math.tau * phase)


def swatch(row, tile, W, H):
    key = row[0]
    wool, pants, leg, hat, band, neck, strap, gold, tab = map(rgb, row[-1].split())
    base = dict(
        front=wool,
        back=wool,
        arm=wool,
        legs=pants,
        shell=hat,
        band=band,
        leather=strap,
        pouch=strap,
        belt=strap,
        device=hat,
        brass=gold,
        black=rgb("292526"),
    )[tile]
    Y, X = np.indices((H, W))
    u = (X + 0.5) / W
    v = 1 - (Y + 0.5) / H
    c = np.full((H, W, 3), base)

    def tint(where, b):
        c[where] = b

    def shade(where, k):
        c[where] *= k

    def stud(dx, dz, r, b=gold):
        d = np.hypot(dx, dz)
        shade(d < r * 1.29, 0.53)
        tint(d < r, b)
        shade((d < r) & (dz > 0), 1.17)
        shade((d < r) & (dz < -0.42 * r), 0.74)
        tint(
            (dx + 0.31 * r) ** 2 + (dz - 0.36 * r) ** 2 < (0.19 * r) ** 2,
            (230, 214, 178),
        )

    stripes = key == "Spanish"
    if stripes and tile in ("arm", "legs", "front", "back"):
        c += rayadillo(tile, u, v)[..., None] * np.array([11.6, 10, 8])
    if tile in ("front", "back"):
        front = tile == "front"
        x = (u - 0.5) * 0.54
        ax = abs(x)
        z = 0.90 + 0.87 * v
        # Vertical easing folds radiate from the belt.
        c *= (
            1
            + (0.048 * np.cos(160 * x + 11 * z) * np.exp(-(((z - 1.29) / 0.145) ** 2)))[
                ..., None
            ]
        )
        if front:
            fly = x - (
                0.039 if key == "Russian" else 0.062 if key == "French" else -0.014
            )
            extent = (z < 1.692) & ((z > 1.48) if key == "Russian" else (z > 1.02))
            shade((abs(fly) < 0.0025) & extent, 0.55)
            shade((fly > 0.0025) & (fly < 0.005) & extent, 1.15)
            if key not in ("Austrian", "German", "Italian"):
                zz = (
                    [1.66, 1.60, 1.54]
                    if key == "Russian"
                    else [1.652, 1.569, 1.486, 1.403, 1.32, 1.23, 1.145]
                    if key == "French"
                    else [1.659, 1.58, 1.501, 1.422, 1.343]
                )
                for h in zz:
                    stud(
                        ax - 0.057
                        if key == "French"
                        else x - (0.029 if key == "Russian" else 0),
                        z - h,
                        0.0090,
                    )
            for high in (True, False):
                if key == "Russian" or (
                    high
                    and key
                    not in ("British", "American", "Spanish", "Austrian", "Chinese")
                ):
                    continue
                h = 1.547 if high else 1.206
                hw = 0.052 if high else 0.061
                px = abs(ax - (0.093 if high else 0.114))
                depth = 0.108 if high else 0.099
                bottom = h - depth + 0.016 * np.clip((px / hw - 0.77) * 4, 0, 1)
                pocket = (z < h) & (z > bottom) & (px < hw)
                shade(pocket, 1.045)
                if key in ("British", "American", "Spanish", "Chinese"):
                    shade(pocket & ((px > hw - 0.003) | (z < bottom + 0.003)), 0.69)
                    if high and key == "British":
                        shade(pocket & (abs(px - 0.011) < 0.002), 0.81)
                flap = h - 0.035 - 0.012 * (1 - np.minimum(1, px / hw))
                shade(pocket & (z > flap), 1.08)
                shade(pocket & (abs(z - flap) < 0.003), 0.58)
                shade(pocket & (z > h - 0.0025), 0.68)
                if key != "Austrian":
                    stud(px, z - flap - 0.011, 0.0065)
        else:
            shade((ax < 0.002) & (z < 1.655), 0.81)
        # Shoulder tabs and fall or standing collar.
        shoulder = (ax > 0.094) & (ax < 0.188) & (z > 1.69 - 0.30 * ax)
        tint(
            shoulder,
            (tab if key in ("Japanese", "Russian", "Chinese") else wool * 1.11),
        )
        shade(shoulder & (z < 1.693 - 0.30 * ax), 0.62)
        if front:
            stud(ax - 0.1, z - 1.668, 0.0062)
        collar = (ax < 0.095) & (z > 1.668 + ax * 0.16)
        if key in ("German", "British", "Italian", "French"):
            collar |= (z > 1.626 + abs(ax - 0.047) * 1.05) & (ax < 0.090)
        tint(collar, neck)
        edge = collar & ~np.roll(collar, -2, axis=0)
        shade(edge, 0.54)
        if front:
            if key in ("Chinese", "Austrian", "Italian", "French"):
                tint(
                    collar & (ax > 0.015) & (ax < 0.061) & (z > 1.673) & (z < 1.704),
                    tab,
                )
            if key == "American":
                stud(ax - 0.042, z - 1.697, 0.012, rgb("80673c"))
            if key in ("Japanese", "Chinese"):
                tint(collar & (z > 1.718) & (z < 1.724), tab)
            if key == "Italian":
                stud(ax - 0.036, z - 1.685, 0.006, rgb("c7c6b8"))
        if key != "American":
            half = 0.025 if key == "British" else 0.014
            guide = (
                0.130 - 0.046 * (1.65 - z)
                if front
                else 0.127 * np.clip((z - 1.428) / 0.22, 0, 1)
            )
            dx = ax - guide
            active = (z > 1.275) & (ax < 0.19)

            def harness(d, w, active, color):
                shade((abs(d) < w + 0.004) & active, 0.55)
                tint((abs(d) < w) & active, color)
                tint((abs(abs(d) - w * 0.82) < 0.0009) & active, color * 1.32)

            harness(dx, half, active, strap)
            if front:
                clasp = (abs(dx) < half + 0.003) & (abs(z - 1.431) < 0.012)
                tint(clasp, gold * 0.81)
                tint(
                    clasp & (abs(dx) < half - 0.002) & (abs(z - 1.431) < 0.008),
                    strap * 0.87,
                )
            if key == "Chinese":
                harness(
                    x - (0.144 - 0.49 * (1.65 - z)) * (1 if front else -1),
                    0.011,
                    z > 1.253,
                    rgb("937451"),
                )
    if tile == "arm":
        shade(abs(v - 0.86) < 0.003, 0.65)
        if key in ("Chinese", "Japanese"):
            tint(abs(v - 0.852) < 0.005, tab)
        if key not in ("Russian", "French"):
            stud((u - 0.42) * 0.32, (v - 0.924) * 0.59, 0.0062)
    if tile == "legs" and not stripes:
        z = 0.06 + v * 1.26
        boot = key in ("Russian", "German")
        below = z < (0.506 if boot else 0.537)
        tint(below, leg)
        shade(below & (z > (0.496 if boot else 0.528)), 0.74)
        if boot:
            shade(below & (abs(u - 0.26) < 0.008), 0.77)
            c += (
                below
                * (
                    3 * np.cos((u - 0.5) * 14)
                    + 4 * np.sin(z * 188 + u * 4) * np.exp(-(((z - 0.22) / 0.082) ** 2))
                )
            )[..., None]
        else:
            turn = (z / 0.043 + u * 1.09) % 1
            shade(below & (turn < 0.09), 0.74)
            shade(below & (turn > 0.89), 1.12)
    if tile == "belt":
        shade((v < 0.075) | (v > 0.925), 0.64)
        shade((abs(v - 0.11) < 0.009) | (abs(v - 0.89) < 0.009), 1.3)
    if tile == "pouch":
        e = np.minimum(u, 1 - u)
        flap = 0.50 + 0.105 * np.clip((0.18 - e) * 6, 0, 1)
        shade(v > flap, 1.08)
        shade((v < flap) & (v > flap - 0.045), 0.56)
        shade((e < 0.055) | (v < 0.06), 0.76)
        shade((abs(v - flap - 0.052) < 0.008) | (abs(e - 0.077) < 0.006), 1.39)
        if key not in ("British", "American"):
            shade((abs(u - 0.5) < 0.085) & (v > 0.17) & (v < 0.64), 0.67)
        stud(
            u - 0.5,
            1.26 * (v - (0.64 if key in ("British", "American") else 0.30)),
            0.060,
        )
    if tile == "band" and key == "American":
        tint((v < 0.28) & (v > 0.17), rgb("6697af"))
    if tile == "band" and key in ("Chinese", "Japanese"):
        tint((v < 0.078) | (v > 0.937), gold * 0.91)
    if key == "Spanish" and tile == "shell":
        c += (4 * np.cos(X * 0.89 + np.sin(Y * 0.43)))[..., None]
    c += (1.7 * np.cos((X + 2 * Y) * 1.48) + 1.1 * np.sin((2 * X - Y) * 1.27))[
        ..., None
    ]
    im = Image.fromarray(np.uint8(np.clip(c, 0, 255)))
    if tile == "device":
        d = ImageDraw.Draw(im)

        def disk(r, color):
            d.ellipse(
                (W * (0.5 - r), H * (0.5 - r), W * (0.5 + r), H * (0.5 + r)), fill=color
            )

        if key == "Russian":
            for r, col in zip(
                [0.5, 0.42, 0.35, 0.275, 0.19, 0.115],
                ["#9d9480", "#252422", "#bc8134", "#1f1c1b", "#c89436", "#222120"],
            ):
                disk(r, col)
        elif key == "Spanish":
            for r, col in zip([0.5, 0.35, 0.14], ["#92292a", "#d3ad3d", "#912426"]):
                disk(r, col)
        elif key == "French":
            disk(0.5, "#52667a")
            disk(0.41, "#8092a4")
            disk(0.34, "#647b8d")
            font = ImageFont.truetype("C:/Windows/Fonts/timesbd.ttf", round(H * 0.28))
            d.text((W / 2, H / 2), "RF", font=font, anchor="mm", fill="#b0bdc7")
        else:
            disk(0.5, "#715326")
            disk(0.44, "#e1bc61")
            disk(0.34, "#745328")
            disk(0.31, "#c19e51")
            if key == "Austrian":
                d.text(
                    (W / 2, H / 2),
                    "FJI",
                    font=ImageFont.truetype(
                        "C:/Windows/Fonts/timesbd.ttf", round(H * 0.21)
                    ),
                    anchor="mm",
                    fill="#534226",
                )
            else:
                disk(0.20, "#58271f")
                disk(0.11, "#e2bb67")
    return im


def generate():
    for row in rows:
        img = Image.new("RGB", (1024, 1024))
        for kind, (a, b, c, d) in tiles.items():
            x, y, X, Y = (
                round(a * 1024),
                round((1 - d) * 1024),
                round(c * 1024),
                round((1 - b) * 1024),
            )
            img.paste(swatch(row, kind, X - x, Y - y), (x, y))
        folder = OUT / row[0]
        folder.mkdir(parents=True, exist_ok=True)
        img.save(folder / "Cloth.png", optimize=True)

    # Sole, vamp and the short shaft. The tongue and laces stay close to the upper.
    folder = OUT / "Boots"
    folder.mkdir(parents=True, exist_ok=True)
    im = Image.new("RGB", (256, 256), "#302923")
    d = ImageDraw.Draw(im)
    d.rectangle((0, 230, 255, 255), fill="#211e1c")
    d.line((0, 227, 255, 227), fill="#574537", width=2)
    d.line((73, 136, 85, 227), fill="#1f1c1b", width=2)
    d.rectangle((110, 0, 146, 127), fill="#261f1b")
    for y in range(8, 106, 16):
        for x in (112, 144):
            d.ellipse((x - 2, y - 2, x + 2, y + 2), fill="#67553c")
        d.line((112, y, 144, y + 16), fill="#191714", width=3)
        d.line((144, y, 112, y + 16), fill="#463a2e", width=2)
    im.save(folder / "Cloth.png")


if __name__ == "__main__":
    generate()
