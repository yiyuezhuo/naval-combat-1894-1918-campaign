"""Primitives for cloth and headgear. DCC coordinates are metres, facing -Y."""

import math
from mathutils import Vector
from layout import uv

sin, cos, TAU = math.sin, math.cos, math.tau


def grid(s, n, m, fn, tile, reverse=False):
    ids = []
    tex = []
    for j in range(m + 1):
        for i in range(n + 1):
            p, w, u, v = fn(i / n, j / m)
            ids.append(s.vert(p, w))
            tex.append(uv(tile, u, v))
    for j in range(m):
        for i in range(n):
            k = j * (n + 1) + i
            ii = [k, k + 1, k + n + 2, k + n + 1]
            if reverse:
                ii.reverse()
            s.face([ids[h] for h in ii], [tex[h] for h in ii])


def ball(s, center, size, w, tile, n=16, m=8):
    def surface(u, v):
        a = u * TAU
        b = (v - 0.5) * (math.pi - 0.003)
        p = Vector(center) + Vector(
            (size[0] * sin(a) * cos(b), -size[1] * cos(a) * cos(b), size[2] * sin(b))
        )
        return p, w, 0.5 + 0.5 * sin(a) * cos(b), 0.5 + 0.5 * sin(b)

    grid(s, n, m, surface, tile)


def box(s, p, a, size, w, side, face):
    """Chamfered leather case, offset along the surface normal a."""
    right = Vector((cos(a), sin(a), 0))
    out = Vector((sin(a), -cos(a), 0))
    qx, depth, qz = size
    cr = 0.075
    coords = [
        (-1 + cr, -1),
        (1 - cr, -1),
        (1, -1 + cr),
        (1, 1 - cr),
        (1 - cr, 1),
        (-1 + cr, 1),
        (-1, 1 - cr),
        (-1, -1 + cr),
    ]
    rings = []
    for d, r in [(-0.004, 0.97), (0.004, 1), (depth - 0.003, 1), (depth, 0.954)]:
        ids = []
        for x, z in coords:
            ids.append(
                s.vert(
                    Vector(p)
                    + out * d
                    + right * x * qx * r * 0.5
                    + Vector((0, 0, z * qz * r * 0.5)),
                    w,
                )
            )
        if rings:
            prev = rings[-1]
            for i in range(8):
                j = (i + 1) % 8
                s.face(
                    [prev[i], prev[j], ids[j], ids[i]],
                    [uv(side, h, k) for h, k in ((0, 0), (1, 0), (1, 1), (0, 1))],
                )
        rings.append(ids)
    s.face(
        rings[0][::-1],
        [uv(side, 0.5 + x * 0.48, 0.5 + z * 0.48) for x, z in coords[::-1]],
    )
    s.face(rings[-1], [uv(face, 0.5 + x * 0.48, 0.5 + z * 0.48) for x, z in coords])


def headgear(s, w, style):
    cy = 0.024

    def ring(seq, tile, angle=math.pi, warp=None):
        # Profiles run outside-in or bottom-up. Height contrasts distinguish
        # the shallow Brodie, flared Stahlhelm and peaked cloth caps.
        def surf(u, v):
            j = round(v * (len(seq) - 1))
            z, rx, ry = seq[j]
            a = angle * (2 * u - 1)
            x, y = rx * sin(a), -ry * cos(a)
            if warp:
                x, y, z = warp(x, y, z, a, j)
            if style == "Brodie":
                z -= 0.013 * min(1, max(0, (2.02 - z) / 0.093))
            return (x, cy + y, z), w, u, v

        grid(s, 64 if angle > 2 else 36, len(seq) - 1, surf, tile)

    def dome(z, rx, ry, rise):
        return [
            (z + rise * sin(b), rx * cos(b), ry * cos(b))
            for b in [0, 0.25, 0.5, 0.72, 0.96, 1.17, 1.38, 1.5705]
        ]

    if style == "Brodie":
        ring(
            [
                (1.917, 0.174, 0.188),
                (1.920, 0.179, 0.191),
                (1.923, 0.178, 0.19),
                (1.932, 0.136, 0.146),
                (1.938, 0.124, 0.137),
            ]
            + dome(1.946, 0.121, 0.134, 0.082),
            "shell",
        )
        ball(s, (0, cy, 2.027), (0.006, 0.006, 0.0025), w, "band")
    elif style == "Stahlhelm":

        def skirt(x, y, z, a, j):
            dip = max(0, min(1, (abs(a) - 0.64) / 0.62))
            t = min(1, max(0, (1.949 - z) / 0.052))
            return (
                x * (1 + 0.085 * t * dip),
                y - 0.012 * t * max(0, cos(a)),
                z - 0.061 * t * dip,
            )

        ring(
            [
                (1.894, 0.124, 0.157),
                (1.896, 0.129, 0.161),
                (1.9, 0.127, 0.16),
                (1.918, 0.119, 0.145),
                (1.941, 0.116, 0.136),
            ]
            + dome(1.959, 0.115, 0.134, 0.087),
            "shell",
            warp=skirt,
        )
        for sign in (-1, 1):
            ball(s, (sign * 0.114, -0.005, 1.959), (0.013, 0.008, 0.008), w, "band")
            ball(s, (sign * 0.103, -0.043, 1.914), (0.004, 0.005, 0.005), w, "band")
    elif style in ("Adrian", "ItalianHelmet"):
        ring(
            [
                (1.893, 0.139, 0.173),
                (1.896, 0.143, 0.178),
                (1.899, 0.143, 0.178),
                (1.916, 0.116, 0.139),
            ]
            + dome(1.919, 0.115, 0.136, 0.113),
            "shell",
        )

        # Raised longitudinal comb. Lower its ends onto the skull.
        def comb(u, v):
            b = (v - 0.48) * 2.31
            ridge = 0.016 * sin(math.pi * u) * sin(math.pi * v) ** 0.45
            x = (2 * u - 1) * 0.018 * (0.52 + 0.48 * sin(math.pi * v))
            return (
                (x, cy + (0.134 + ridge) * sin(b), 1.919 + (0.112 + ridge) * cos(b)),
                w,
                u,
                v,
            )

        grid(s, 9, 27, comb, "band")
        if style == "Adrian":
            ball(s, (0, cy - 0.133, 1.947), (0.016, 0.005, 0.016), w, "device", 24)
            for t in [-1, 0, 1]:
                ball(
                    s,
                    (t * 0.0065, cy - 0.124, 1.968),
                    (0.004, 0.004, 0.013 - 0.003 * abs(t)),
                    w,
                    "band",
                )
    elif style in ("Campaign", "Jipijapa"):
        usa = style == "Campaign"

        def bend(x, y, z, a, j):
            f = max(0, min(1, (math.hypot(x, y) - 0.127) / 0.07))
            return x, y, z + f * ((0.006 if usa else 0.027) * sin(a) ** 2 - 0.008)

        ring(
            [
                (1.903, 0.111, 0.129),
                (1.903, 0.202, 0.215),
                (1.907, 0.203, 0.215),
                (1.908, 0.156, 0.170),
                (1.910, 0.108, 0.127),
            ],
            "shell",
            warp=bend,
        )
        ring(
            [(1.910, 0.111, 0.130), (1.916, 0.113, 0.132), (1.937, 0.111, 0.130)],
            "band",
        )

        def dents(x, y, z, a, j):
            d = 1 - 0.245 * sin(2 * a) ** 2 * math.exp(-(((z - 2.032) / 0.044) ** 2))
            return x * d, y * d, z

        if usa:
            seq = [
                (1.933, 0.110, 0.129),
                (1.965, 0.109, 0.126),
                (1.992, 0.105, 0.120),
                (2.021, 0.095, 0.110),
                (2.045, 0.084, 0.097),
                (2.059, 0.062, 0.071),
                (2.079, 0.020, 0.023),
                (2.082, 0.0001, 0.0001),
            ]
            ring(seq, "shell", warp=dents)
            for sign in (-1, 1):
                ball(
                    s,
                    (sign * 0.007, cy - 0.132, 1.923),
                    (0.006, 0.005, 0.007),
                    w,
                    "band",
                )
        else:
            ring(
                [
                    (1.936, 0.110, 0.129),
                    (1.992, 0.10, 0.118),
                    (2.015, 0.095, 0.111),
                    (2.029, 0.078, 0.094),
                    (2.033, 0.0001, 0.0001),
                ],
                "shell",
            )
            ball(s, (0, cy - 0.129, 1.939), (0.017, 0.005, 0.018), w, "device")
    else:
        soft = style == "Feldkappe"
        kepi = style == "Kepi"

        # Polished peak tapers into the sides over the temples.
        def peak(x, y, z, a, j):
            f = max(0, cos(a))
            return (
                x,
                y - (0.047 if j in (1, 2) else 0) * f * f,
                z - (0.024 if j in (1, 2) else 0) * f,
            )

        ring(
            [
                (1.908, 0.108, 0.127),
                (1.908, 0.110, 0.130),
                (1.913, 0.110, 0.130),
                (1.913, 0.108, 0.127),
            ],
            "black",
            1.57,
            peak,
        )
        ring(
            [(1.903, 0.108, 0.126), (1.906, 0.111, 0.130), (1.952, 0.112, 0.130)],
            "band",
        )
        rx = 0.114 if soft or kepi else 0.132
        ring(
            [
                (1.950, 0.111, 0.129),
                (1.990, rx, rx + 0.016),
                (2.009, rx - 0.002, rx + 0.014),
                (2.016, rx - 0.012, rx + 0.003),
                (2.024, 0.061, 0.07),
                (2.026, 0.00005, 0.00005),
            ],
            "shell",
        )
        if not soft:
            ring([(1.91, 0.113, 0.132), (1.921, 0.113, 0.132)], "black", 1.60)
            for sign in (-1, 1):
                ball(s, (sign * 0.113, cy, 1.915), (0.003, 0.005, 0.005), w, "brass")
        if soft:
            ring(
                [(1.917, 0.113, 0.132), (1.958, 0.115, 0.133), (1.961, 0.114, 0.132)],
                "band",
                warp=lambda x, y, z, a, j: (
                    x,
                    y,
                    z - (0.014 * max(cos(a), 0) ** 6 if j else 0),
                ),
            )
            for z in [1.919, 1.936]:
                ball(s, (0, cy - 0.133, z), (0.006, 0.004, 0.006), w, "brass")
        if kepi:
            star = []
            for j in range(10):
                a = j * TAU / 10
                r = 0.018 if j % 2 == 0 else 0.008
                star.append(s.vert((-r * sin(a), cy - 0.133, 1.941 + r * cos(a)), w))
            center = s.vert((0, cy - 0.139, 1.941), w)
            for j in range(10):
                s.face(
                    [center, star[j], star[(j + 1) % 10]],
                    [
                        uv("brass", 0.1, 0.2),
                        uv("brass", 0.7, 0.4),
                        uv("brass", 0.5, 0.9),
                    ],
                )
        else:
            ball(
                s,
                (0, cy - (0.131 if soft else 0.137), 1.974 if soft else 1.952),
                (0.015, 0.006, 0.019),
                w,
                "device",
                24,
            )
    return s
