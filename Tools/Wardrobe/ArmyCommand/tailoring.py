"""Army command patterns on the common neutral naval block. Distances in metres."""

import math
import sys

import numpy as np
from forms import TAU, ball, box, cos, grid, headgear, sin
from insignia import double, field, formal, sashes
from layout import ROOT, uv
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(ROOT / "Tools/Wardrobe/EarlyInfantry"))
from early_hats import make_hat


def hat(s, w, style, sex):
    if style == "Spike":
        return make_hat(s, w, style, sex)
    if style == "Feldkappe":
        return headgear(s, w, style)

    def lathe(profile, tile, arc=math.pi, sweep=None):
        def ring(u, v):
            j = round(v * (len(profile) - 1))
            z, x, y = profile[j]
            a = arc * (2 * u - 1)
            p = (x * sin(a), -y * cos(a), z)
            if sweep:
                p = sweep(*p, a, j)
            return (p[0], p[1] + 0.024, p[2]), w, u, v

        grid(s, 48 if arc > 2 else 32, len(profile) - 1, ring, tile)

    if style == "WinterHat":
        lathe(
            [
                (1.899, 0.109, 0.126),
                (1.912, 0.124, 0.145),
                (1.965, 0.129, 0.147),
                (1.988, 0.12, 0.137),
                (1.993, 0.105, 0.127),
            ],
            "band",
        )
        lathe(
            [
                (1.982, 0.119, 0.133),
                (2.016, 0.082, 0.093),
                (2.033, 0.035, 0.039),
                (2.036, 0.0001, 0.0001),
            ],
            "shell",
        )
        ball(s, (0, 0.024, 2.036), (0.017, 0.018, 0.008), w, "brass")
        ball(s, (0, 0.024, 2.050), (0.012, 0.012, 0.014), w, "ruby")
        return s
    if style == "PlumedBicorne":
        # Turn the long brim up at the sides. Hackles follow the spine.
        def turn(x, y, z, a, j):
            return x, y, z - (0.034 + 0.081 * j / 5) * abs(cos(a)) ** 3

        lathe(
            [
                (1.938, 0.109, 0.191),
                (1.958, 0.118, 0.206),
                (2.016, 0.121, 0.196),
                (2.059, 0.115, 0.175),
                (2.072, 0.098, 0.156),
                (2.078, 0.0001, 0.133),
            ],
            "shell",
            sweep=turn,
        )
        lathe(
            [(2.060, 0.116, 0.178), (2.071, 0.104, 0.166)],
            "brass",
            sweep=lambda x, y, z, a, j: turn(x, y, z, a, 3 + j),
        )
        for j in range(15):
            t = (j - 7) / 7
            ball(
                s,
                (0.008 * sin(j * 2), 0.024 + 0.149 * t, 2.094 - 0.058 * t * t),
                (0.071 - 0.027 * t * t, 0.035, 0.048 - 0.015 * t * t),
                w,
                "ivory",
                12,
                6,
            )
        for x in (-1, 1):
            ball(s, (x * 0.112, -0.01, 2.011), (0.012, 0.032, 0.044), w, "brass")
            ball(s, (x * 0.12, -0.01, 2.014), (0.009, 0.022, 0.031), w, "ruby")
        return s
    kepi = style in ("MeijiCap", "PlumedKepi", "EmbroideredKepi", "Ros", "Berretto")

    def peak(x, y, z, a, i):
        f = max(0, cos(a)) if i in (1, 2) else 0
        return (
            x,
            y - (0.038 if kepi else 0.052) * f * f,
            z - (0.017 if kepi else 0.026) * f,
        )

    lathe(
        [
            (1.909, 0.107, 0.124),
            (1.909, 0.111, 0.131),
            (1.914, 0.111, 0.131),
            (1.914, 0.107, 0.124),
        ],
        "black",
        1.585,
        peak,
    )
    lathe([(1.903, 0.106, 0.124), (1.907, 0.111, 0.129), (1.955, 0.112, 0.131)], "band")
    wide = {
        "Furazhka": 0.14,
        "Visor": 0.137,
        "Schirmmutze": 0.137,
        "StaffCap": 0.131,
        "FiveColour": 0.135,
    }
    rx = wide.get(style, 0.111)

    def top(x, y, z, a, j):
        f = sin(j * math.pi / 5)
        return (
            x,
            y - (0.002 if kepi else 0.017) * f,
            z + cos(a) * f * (0.003 if kepi else 0.012),
        )

    lathe(
        [
            (1.953, 0.111, 0.13),
            (1.972, rx - 0.002, rx + 0.014),
            (1.998, rx, rx + 0.016),
            (2.005, rx - 0.005, rx + 0.011),
            (2.012, 0.064, 0.076),
            (2.013, 0.0001, 0.0001),
        ],
        "shell",
        sweep=top,
    )
    trim = style in {"EmbroideredKepi", "Ros", "Berretto", "FiveColour", "PlumedKepi"}
    lathe(
        [(1.913, 0.113, 0.133), (1.924, 0.113, 0.133)],
        "brass" if trim else "black",
        1.60,
    )
    for side in (-1, 1):
        ball(s, (side * 0.113, 0.020, 1.919), (0.004, 0.008, 0.008), w, "brass", 10, 5)
    if style == "Schirmmutze":
        ball(s, (0, -0.109, 1.939), (0.012, 0.005, 0.012), w, "silver")
        ball(s, (0, -0.114, 1.939), (0.008, 0.002, 0.008), w, "black")
    if style != "EmbroideredKepi":
        z = (
            1.982
            if style in ("Schirmmutze", "StaffCap", "Visor", "FiveColour")
            else 1.950
        )
        r = 0.026 if style in ("StaffCap", "Visor", "Berretto") else 0.018
        ball(
            s,
            (0, -rx - 0.009 if z > 1.96 else -0.116, z),
            (r, 0.012 if z > 1.96 else 0.009, r),
            w,
            "device",
            24,
            10,
        )
    if style == "PlumedKepi":
        for i in range(9):
            t = i / 8
            ball(
                s,
                (0, -0.099 + 0.09 * t * t, 2.004 + 0.142 * t),
                (0.020 + 0.02 * t, 0.026 + 0.018 * t, 0.051),
                w,
                "ivory" if i >= 4 else "ruby",
                14,
                6,
            )
    return s


def pant_pattern(s):
    # Splay-aware UVs keep the piping at the outseam from ankle to hip.
    s.uv.clear()
    for face in s.faces:
        chart = []
        for i in face:
            x, y, z = s.p[i]
            h = [0.10, 0.28, 0.45, 0.50, 0.62, 0.70, 0.85, 0.96, 1.04]
            cx = np.interp(
                z, h, [0.209, 0.205, 0.195, 0.19, 0.153, 0.139, 0.12, 0.11, 0.108]
            )
            cy = np.interp(
                z, h, [0.058, 0.055, 0.04, 0.034, 0, -0.008, -0.006, 0, 0.007]
            )
            a = math.atan2(abs(x) - cx, -(y - cy))
            chart.append((0.5 + a / TAU, (z - 0.06) / 1.26))
        wrap = max(u for u, v in chart) - min(u for u, v in chart) > 0.5
        s.uv.extend(uv("legs", u + 1 if wrap and u < 0.5 else u, v) for u, v in chart)
    return s


def officer_pattern(sex, k, style, Surface, weights, tunic, trousers, blend):
    if k == 2:
        return hat(Surface(), weights, style, sex)
    if k == 4:
        cut = {"Dress": "Trousers", "Riding": "Gaiters", "Loose": "Loose"}[style]
        return pant_pattern(trousers(sex, cut))
    s = tunic(sex, "HuaiCoat" if style == "Magua" else "Officer", plain=True)
    gala = style in formal
    cloth = BVHTree.FromPolygons(s.p, s.faces)

    def fit(p, d, lift):
        hit, _, fi, _ = cloth.ray_cast(p, d, 0.67)
        if hit is None:
            raise ValueError((style, sex, p, d))
        face = s.faces[fi]
        points = np.array([s.p[i] for i in face])
        bary = np.linalg.lstsq(
            np.vstack([points.T, np.ones(len(face))]), (*hit, 1.0), rcond=None
        )[0]
        w = blend(zip(bary, [s.w[i] for i in face]))
        return hit - Vector(d) * lift, w

    def front(x, z, lift=0.006):
        return fit((x, -0.34, z), (0, 1, 0), lift)

    def patch(x, z, width, height, tile, lift=0.008, tilt=0):
        def point(u, v):
            dx = width * (u - 0.5)
            p, w = front(
                x + dx,
                z + height * (v - 0.5) + tilt * dx,
                lift + 0.001 * sin(math.pi * v),
            )
            return p, w, u, v

        grid(s, 6, 3, point, tile)

    def stud(x, z, r=0.009, tile="brass", lift=0.004):
        p, w = front(x, z, lift)
        ball(s, p, (r, r * 0.64, r), w, tile, 10, 5)

    if style == "Magua":
        for z in [1.61, 1.5, 1.39, 1.28, 1.17, 1.08]:
            patch(0, z, 0.108, 0.010, "black")
            stud(0.012, z, 0.006, "brass", 0.011)
            stud(-0.011, z, 0.006, "leather", 0.011)
        return s

    for sign in (-1, 1):
        if style != "British":
            patch(0.041 * sign, 1.670, 0.060, 0.033, "badge", 0.005, sign * 0.26)
        else:
            stud(sign * 0.067, 1.625, 0.005)
        if style in field:
            for z in [1.18, 1.49]:
                if z > 1.3 and style in ("PrussianGrey", "Russian"):
                    continue
                stud(sign * 0.103, z, 0.006)
        if style not in ("French", "Pike", "Italian"):
            # A raised, slightly bevelled shoulder board with a woven top.
            width = 0.082 if gala else 0.06
            end = 0.22 if sex == "Male" else 0.206

            def board(u, v, end=end, width=width, sign=sign):
                x = 0.088 + (end - 0.088) * u
                y = 0.047 + width * (v - 0.5) * (0.86 + 0.18 * u)
                p, w = fit(
                    (sign * x, y, 1.89), (0, 0, -1), 0.012 + 0.003 * sin(math.pi * v)
                )
                if u in (0.0, 1.0) or v in (0.0, 1.0):
                    p.z -= 0.010
                return p, w, u, v

            grid(s, 14, 10, board, "board", sign < 0)
            p, w, _, _ = board(0.119, 0.5)
            ball(s, p, (0.008, 0.008, 0.005), w, "brass", 10, 5)
            if style in ("Republic", "MeijiGala"):
                for i in range(15):
                    a = (i - 7) * 0.205
                    p, w, _, _ = board(0.85 + 0.12 * cos(a), 0.5 + 0.48 * sin(a))
                    ball(
                        s,
                        p + Vector((sign * 0.008, 0, -0.023)),
                        (0.008, 0.006, 0.034),
                        w,
                        "brass",
                        7,
                        4,
                    )

    heights = [1.625, 1.557, 1.489, 1.421, 1.353, 1.21, 1.134]
    if style == "British":
        heights = [1.41, 1.344, 1.219, 1.149]
    if style == "Russian":
        heights = [1.633, 1.569, 1.505]
    if style in ("Pike", "Italian"):
        heights = [1.626]
    for z in heights:
        if style in double:
            for sign in (-1, 1):
                stud(sign * (0.062 if style != "MeijiGala" else 0.084), z)
        else:
            stud(0.026 if style == "Russian" else 0, z)
    if style in sashes:
        side = sashes[style]

        # Fit the front and back portions of the diagonal baldric independently.
        def strap(u, v):
            t = 0.5 - 0.5 * cos(math.pi * u)
            x = side * (0.135 - 0.233 * t * t * (2 - t)) + (v - 0.5) * (
                0.083 if gala else 0.037
            )
            z = 1.638 - 0.368 * t
            p, w = fit(
                (x, 0.38 if rear else -0.38, z), (0, -1 if rear else 1, 0), 0.012
            )
            return p, w, u, v

        for rear in (False, True):
            grid(s, 38, 5, strap, "sash", rear)

        def bridge(u, v):
            a = math.pi * u
            d = Vector((0, -cos(a), sin(a)))
            x = side * 0.135 + (v - 0.5) * (0.083 if gala else 0.037)
            p, w = fit(Vector((x, 0.062, 1.638)) + 0.32 * d, -d, 0.012)
            return p, w, u, v

        grid(s, 10, 5, bridge, "sash", True)
        if not gala:
            p, w = front(side * 0.070, 1.484, 0.016)
            box(s, p, 0, (0.045, 0.007, 0.022), w, "brass", "brass")
            box(
                s,
                p + Vector((0, -0.006, 0)),
                0,
                (0.034, 0.006, 0.013),
                w,
                "leather",
                "leather",
            )

    if style not in ("French", "MeijiField", "Italian"):

        def belt(u, v):
            a = u * TAU
            d = Vector((sin(a), -cos(a), 0))
            z = 1.282 + (v - 0.5) * (0.092 if style == "Spanish" else 0.058)
            p, w = fit(
                Vector((0, 0.014, z)) + 0.256 * d, -d, 0.013 + 0.003 * sin(math.pi * v)
            )
            return p, w, u, v

        grid(s, 64, 5, belt, "belt")
        if style != "Spanish":
            p, w = front(0, 1.282, 0.017)
            box(s, p, 0, (0.065, 0.010, 0.046), w, "brass", "brass")
            if gala:
                ball(s, p + Vector((0, -0.011, 0)), (0.015, 0.004, 0.015), w, "order")
            else:
                box(
                    s,
                    p + Vector((0, -0.008, 0)),
                    0,
                    (0.053, 0.007, 0.033),
                    w,
                    "leather",
                    "leather",
                )

    def order(x, z, r, cross=False):
        p, w = front(x, z, 0.025)
        n = 12 if cross else 32
        core = s.vert(p + Vector((0, -0.009, 0)), w)
        outline = []
        tex = []
        for i in range(n):
            a = i * TAU / n
            if cross:
                a = (i // 3) * math.pi / 2 + (-0.36, 0.36, math.pi / 4)[i % 3]
            rad = r * (
                (0.36 if i % 3 == 2 else 1) if cross else (1 if i % 2 == 0 else 0.66)
            )
            dx, dz = rad * sin(a), rad * cos(a)
            outline.append(s.vert(p + Vector((dx, -0.003 + 0.35 * dz, dz)), w))
            tex.append(
                uv(
                    "silver" if cross else ("silver" if x < 0.09 else "order"),
                    0.5 + 0.46 * dx / r,
                    0.5 + 0.46 * dz / r,
                )
            )
        for i in range(n):
            s.face(
                [core, outline[i], outline[i - 1]],
                [uv("order", 0.5, 0.5), tex[i], tex[i - 1]],
            )
        ball(
            s,
            p + Vector((0, -0.010, 0)),
            (0.33 * r, 0.004, 0.33 * r),
            w,
            "black" if cross else ("azure" if x < 0 else "ruby"),
            10,
            5,
        )

    if gala or style in ("Pike", "Russian", "MeijiField", "PrussianGrey"):
        count = {
            "Scarlet": 6,
            "Spanish": 4,
            "PrussianBlue": 5,
            "Republic": 5,
            "MeijiGala": 4,
            "MeijiField": 3,
            "Russian": 3,
            "Pike": 5,
            "PrussianGrey": 2,
        }[style]
        for i in range(count):
            x = 0.092 + (i - (count - 1) / 2) * 0.019
            patch(
                x,
                1.554,
                0.018,
                0.037,
                ["ribbon", "ruby", "azure", "ribbon", "ruby", "ivory"][i],
                0.019,
            )
            stud(x, 1.528, 0.009, "silver" if i % 2 else "brass", 0.022)
        if gala:
            order(0.105, 1.472, 0.037)
            order(0.088, 1.396, 0.032)
            if style == "MeijiGala":
                # Looped aiguillette and the linked collar above the breast stars.
                for shift in (0, 0.012):

                    def braid(u, v, shift=shift):
                        x = -0.142 + 0.082 * u
                        z = 1.628 - 0.188 * sin(u * math.pi * 0.58) + shift + 0.009 * v
                        p, w = front(x, z, 0.013 + 0.003 * sin(math.pi * v))
                        return p, w, u, v

                    grid(s, 20, 3, braid, "brass")
                for j in range(-5, 6):
                    stud(
                        0.018 * j,
                        1.576 + 0.079 * abs(j / 5) ** 1.6,
                        0.009,
                        "brass" if j % 2 else "silver",
                        0.024,
                    )
                order(0, 1.548, 0.021)
            if style in ("MeijiGala", "Republic", "PrussianBlue"):
                order(0.024, 1.451, 0.028)
                order(-0.034, 1.393, 0.034)
                order(0.015, 1.373, 0.024)
        if style in ("PrussianGrey", "PrussianBlue", "Russian", "Pike"):
            patch(
                0,
                1.631,
                0.026,
                0.035,
                "azure" if style.startswith("Prussian") else "ruby",
                0.018,
            )
            order(0, 1.602, 0.026, True)
    elif style != "French":
        patch(0.097, 1.55, 0.099, 0.014, "ribbon")
        patch(0.09, 1.568, 0.082, 0.013, "ribbon")
    return s
