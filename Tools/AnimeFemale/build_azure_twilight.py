"""Reconstruct the two illustrated wardrobes on the neutral Anime Female rig."""

import json
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_c_series import (
    ASSETS,
    Garment,
    HealerHair,
    bind_skirt,
    bod,
    ease,
    fabric_bow,
    fit_waist,
    hair,
    hose,
    mix,
    piping,
    save,
    shape_arm,
)
from build_four_heroes import leg_ring, tree

A = np.array
sin, cos, pi = np.sin, np.cos, np.pi
tau = 2 * pi
ROWS = json.loads(Path(__file__).with_name("azure_twilight.json").read_text())


def shirt(a, z, pad=0):
    inset = 0.007 * ease((z - 1.326) / 0.08) * ease((1.61 - z) / 0.076) * max(0, cos(a))
    p = bod(a, z, 0.006 + pad - inset)
    # Take in the upper back while preserving the looser yoke and armholes.
    p[1] -= 0.007 * max(0, -cos(a)) * ease((z - 1.346) / 0.053) * ease((1.622 - z) / 0.055)
    # Avoid mistaking the inner upper arm for the ribs in the ray cast.
    limit = np.interp(z, [1.565, 1.618, 1.648, 1.675, 1.705], [0.185, 0.177, 0.146, 0.107, 0.076])
    p[0] = np.clip(p[0], -limit - pad, limit + pad)
    p[1] -= 0.013 * ease((abs(p[0]) - 0.097) / 0.05) * ease((z - 1.573) / 0.038) * max(0, cos(a))
    return p


def emerald(g, z, r, pad):
    # A diamond backing, bevel and four facets meeting at an offset apex.
    for tile, span, depth in [(2, 1, 0), (6, 0.82, 0.003)]:
        p = shirt(0, z, pad + depth)
        for j in range(4):

            def facet(u, t, j=j, span=span, p=p):
                a, b = j * pi / 2, (j + 1) * pi / 2
                x = span * r * mix(sin(a), sin(b), u) * (1 - t)
                h = span * r * mix(cos(a), cos(b), u) * (1 - t)
                return p + [x, -0.011 * t + 0.77 * h, h]

            g.grid(facet, 2, 2, tile)
    g.gem(shirt(0, z + 0.005, pad + 0.015) + [-0.003, 0, 0], A([0.003, 0.002, 0.004]), 1)


def top(g, reader):
    # Share the neckline and yoke boundaries so neither insert floats over the bust.
    def neck(a):
        return 1.696 if reader else 1.66 - 0.057 * max(cos(a * 1.53), 0) ** 2

    def seam(a):
        return (1.544 if reader else 1.503) + (0.036 if reader else 0.072) * abs(a) / 0.87

    def center(u, t):
        a = (2 * u - 1) * 0.87
        return shirt(a, mix(neck(a), seam(a), t), 0.0017 * sin(12 * pi * u) ** 4 if not reader else 0)

    g.grid(center, 48, 15, 1 if reader else 8)
    g.grid(lambda u, t: shirt(0.87 * (2 * u - 1), mix(seam(0.87 * (2 * u - 1)), 1.27, t)), 40, 22, 0)

    def back(u, t):
        a = mix(0.87, tau - 0.87, u)
        return shirt(a, mix(neck(min(a, tau - a)), 1.27, t))

    g.grid(back, 64, 30, 0)
    for s in (-1, 1):

        def edge(t, s=s):
            a = s * 0.87 * t
            return shirt(a, seam(a), 0.003)

        if reader:
            piping(g, edge, 0.0055, 2)

            # White pointed stole with a dark inset seam.
            def lapel(u, t, s=s):
                a = s * mix(0.031 + 0.04 * t, 0.69 + 0.18 * t, u)
                return shirt(a, mix(1.69, 1.561 + 0.061 * u, t), 0.007)

            g.grid(lapel, 13, 13, 1)
            piping(g, lambda t: lapel(0, t), 0.0034, 2)
            piping(g, lambda u: lapel(u, 1), 0.0036, 2)
            piping(g, lambda t: lapel(1, t), 0.003, 2)
        else:
            # A narrow sawtooth line running parallel to the V.
            def zig(t, s=s):
                a = s * 0.865 * t
                return shirt(a, seam(a) - 0.011 - 0.008 * abs(2 * ((7 * t) % 1) - 1), 0.002)

            piping(g, zig, 0.00165, 1, steps=42)
    if reader:
        g.grid(lambda u, t: bod(tau * u, mix(1.724, 1.668, t), 0.011), 44, 8, 1)
        piping(g, lambda t: bod(tau * t, 1.721, 0.012), 0.004, 2, steps=44)
        emerald(g, 1.65, 0.022, 0.016)
        emerald(g, 1.544, 0.018, 0.011)
        for s in (-1, 1):
            # The sash tails sit behind the hips and are weighted with the belt.
            def tail(u, t, s=s):
                return A(
                    [
                        s * (0.105 + 0.121 * t),
                        0.108 + 0.086 * t + 0.028 * sin(pi * u),
                        1.313 + 0.026 * sin(pi * t) + (0.043 + 0.063 * t) * (u - 0.5) - 0.036 * t * t,
                    ]
                )

            g.grid(tail, 10, 14, 1)
    else:
        # Scalloped double flounce with a woven-in navy ribbon.
        for layer in (0, 1):

            def collar(u, t, layer=layer):
                a = mix(-1.13, 1.13, u)
                return shirt(
                    a,
                    neck(a) + 0.009 - (0.037 - 0.012 * layer + 0.003 * cos(44 * pi * u)) * t,
                    0.004 + 0.005 * layer + 0.002 * sin(44 * pi * u) * t,
                )

            g.grid(collar, 110, 5, 15 if layer == 0 else 1)
            piping(g, lambda u: collar(u, 1), 0.00135, 10, steps=110)
        for i in range(15):

            def dash(u, t, i=i):
                a = mix(-1.1, 1.1, (i + 0.76 * u + 0.12) / 15)
                return shirt(a, neck(a) - 0.006 - 0.006 * t, 0.013)

            g.grid(dash, 5, 2, 7)
        fabric_bow(g, shirt(0, 1.591, 0.017), 0.029, 7, 0.039)
        for z in (1.56, 1.539, 1.518):
            g.gem(shirt(0, z, 0.003), A([0.003, 0.003, 0.003]), 14)


def sleeves(g, reader):
    for s in (-1, 1):

        def sleeve(u, t, s=s):
            a, d = tau * u, mix(-0.06, 0.554, t)
            if reader:
                r = np.interp(
                    d,
                    [-0.06, 0.01, 0.082, 0.131, 0.179, 0.21, 0.315, 0.45, 0.554],
                    [0.043, 0.077, 0.111, 0.112, 0.071, 0.054, 0.057, 0.092, 0.142],
                )
                r += 0.005 * cos(7 * a) * sin(pi * t) ** 2
                d += (0.085 * (1 - cos(a)) * 0.5 - (0.036 if s > 0 else 0)) * ease((d - 0.415) / 0.14)
            else:
                r = np.interp(
                    d,
                    [-0.06, 0.012, 0.09, 0.172, 0.26, 0.324, 0.476, 0.55],
                    [0.041, 0.072, 0.073, 0.063, 0.056, 0.06, 0.049, 0.042],
                )
                r += 0.004 * sin(9 * a + 12 * t) * sin(pi * t) ** 2
            return shape_arm(s, d, a, r)

        if reader:
            cut = 0.239 / 0.614
            g.grid(lambda u, t, cut=cut: sleeve(u, cut * t), 44, 14, 1, "arm")
            g.grid(lambda u, t, cut=cut: sleeve(u, mix(cut, 1, t)), 44, 19, 0, "arm")

            def ruffle(u, t, s=s):
                a = tau * u
                return shape_arm(
                    s,
                    0.174 + (0.059 + 0.009 * sin(6 * a)) * t,
                    a,
                    0.076 + 0.015 * t + 0.009 * t * cos(10 * a),
                )

            g.grid(ruffle, 60, 6, 1, "arm")
            g.grid(
                lambda u, t, s=s: shape_arm(s, 0.164 + 0.015 * t, tau * u, 0.091 - 0.012 * t),
                42,
                3,
                2,
                "arm",
            )
            piping(g, lambda t: sleeve(t, 1), 0.0025, 9, "arm", 44)
        else:
            g.grid(sleeve, 36, 32, 0, "arm")
            for lo, hi, tile in [(0.475, 0.547, 0), (0.542, 0.546, 1), (0.547, 0.555, 2)]:
                g.grid(
                    lambda u, t, s=s, lo=lo, hi=hi: shape_arm(
                        s, mix(lo, hi, t), tau * u, 0.052 - 0.059 * (lo - 0.475) + 0.001 * t
                    ),
                    40,
                    4,
                    tile,
                    "arm",
                )
            for d in (0.415, 0.454, 0.493):

                def stud(dx, dy, s=s, d=d):
                    return shape_arm(s, d + dy, 1.24 + dx / 0.052, 0.058 if d < 0.475 else 0.054)

                for sign in (-1, 1):
                    piping(
                        g,
                        lambda t, sign=sign: stud(0.014 * (t - 0.5), sign * 0.014 * (t - 0.5)),
                        0.0024,
                        1,
                        "arm",
                        4,
                    )
                g.gem(stud(0, 0), A([0.004, 0.004, 0.004]), 14, "arm")
        shoulder = A([s * 0.044, 0.049, 1.683 if reader else 1.66])
        g.grid(
            lambda u, t, shoulder=shoulder: mix(sleeve(u, 0), shoulder, t) + [0, 0, 0.015 * sin(pi * t)],
            36,
            7,
            1 if reader else 0,
            "arm",
        )


def dress(row, reader, tex):
    g = Garment()
    top(g, reader)
    sleeves(g, reader)
    hem = 0.563 if reader else 0.731

    def ring(a, z, pad=0):
        t = ease((1.31 - z) / (1.31 - hem))
        levels = [hem, 0.835, 1.065, 1.153, 1.27, 1.32]
        radius = np.interp(
            z,
            levels,
            [0.483, 0.352, 0.258, 0.222, 0.159, 0.142]
            if reader
            else [0.343, 0.305, 0.25, 0.212, 0.155, 0.139],
        )
        depth = np.interp(
            z,
            levels,
            [0.282, 0.227, 0.184, 0.166, 0.13, 0.111]
            if reader
            else [0.248, 0.215, 0.184, 0.17, 0.13, 0.11],
        )
        fold = (0.012 * cos(12 * a + 0.86 * t) + 0.006 * cos(19 * a - 2 * t)) * t
        if not reader:
            fold += 0.008 * cos(21 * a + z) * ease((1.313 - z) / 0.06) * ease((z - 0.867) / 0.37)
            fold *= ease(abs(sin(a)) / 0.22)
        seat = 0.041 * max(0, -cos(a)) * np.exp(-(((z - 1.09) / 0.165) ** 2))
        return A([(radius + fold + pad) * sin(a), 0.016 - (depth + fold + pad) * cos(a) + seat, z])

    first = len(g.p)
    if reader:
        for s in (-1, 1):

            def panel(u, t, s=s):
                opening = 0.196 + 0.315 * ease(t / 0.42) + 0.022 * sin(pi * t)
                a = s * mix(opening, pi, u)
                z = mix(1.314, hem + 0.037 * (1 - cos(a)) + 0.016 * sin(8 * a), t)
                return ring(a, z)

            for lo, hi, tile in [(0, 0.949, 0), (0.949, 1, 2)]:
                g.grid(
                    lambda u, t, lo=lo, hi=hi: panel(u, mix(lo, hi, t)),
                    66,
                    29 if lo == 0 else 3,
                    tile,
                    "skirt",
                    reverse=s < 0,
                )
        center = len(g.p)

        def apron(u, t):
            x = (2 * u - 1) * (0.069 + 0.084 * t)
            z = mix(1.314, 0.681 + 0.018 * (2 * u - 1) ** 2 + 0.008 * cos(tau * u), t)
            a = np.arcsin(x / ring(pi / 2, z)[0])
            p = ring(a, z, 0.009)
            p[0] = x
            p[1] -= 0.009 * sin(pi * t) * cos(4 * pi * u)
            return p

        g.grid(apron, 28, 28, 0, "stole")
    else:

        def gathered(a, t):
            z = mix(1.314, 0.851 + 0.012 * cos(7 * a) - 0.009 * sin(13 * a), t)
            return ring(a, z, 0.008 * sin(pi * t))

        g.grid(lambda u, t: gathered(tau * u, t), 136, 16, 4, "skirt")
        # Two differently gathered flounces share the bodice seam.
        for inner in (True, False):

            def frill(u, t, inner=inner):
                a = tau * u
                w = (0.014 if inner else 0.022) * cos((26 if inner else 17) * a + 0.52 * t)
                z = gathered(a, 1)[2] - (0.135 if inner else 0.112) * t + 0.35 * w * t
                p = ring(a, z, t * w + (-0.029 if inner else 0.011) * t)
                return mix(gathered(a, 1), p, ease(t / 0.14))

            bands = (
                [(0, 1, 1)]
                if inner
                else [(0, 0.783, 4), (0.783, 0.813, 2), (0.813, 0.897, 12), (0.897, 1, 2)]
            )
            for low, high, tile in bands:
                g.grid(
                    lambda u, t, low=low, high=high: frill(u, mix(low, high, t)),
                    136,
                    8 if low == 0 else 1,
                    tile,
                    "skirt",
                )

        def strip(u, t):
            z = mix(1.27, 0.735, t)
            a = np.arcsin(0.020 * (2 * u - 1) / ring(pi / 2, z)[0])
            return ring(a, z, 0.014 + 0.006 * sin(t * pi))

        center = len(g.p)
        g.grid(strip, 8, 32, 12, "skirt")
        for u in (0, 1):
            piping(g, lambda t, u=u: strip(u, t), 0.0015, 9, "skirt", 32)
        for t in np.linspace(0.085, 0.829, 5):
            p = strip(0.5, t) - [0, 0.004, 0]
            g.gem(p, A([0.014, 0.005, 0.014]), 14, "skirt")
            piping(
                g,
                lambda u, p=p: p + [0.012 * cos(tau * u), -0.003, 0.012 * sin(tau * u)],
                0.0016,
                1,
                "skirt",
                16,
            )

    ids = list(range(first, len(g.p)))

    def belt(u, t):
        a = tau * u
        z = mix(1.348, 1.265, t) + 0.005 * cos(a + 0.28) * sin(pi * t)
        # The top of the sash needs to clear the shirt through the abdominal hollow.
        ripple = 0.0026 * sin(6 * pi * t + 0.84 * sin(a))
        p = ring(a, z, 0.012 + ripple)
        q = shirt(a, z, 0.009 + ripple)
        p[0] = np.sign(p[0]) * max(abs(p[0]), abs(q[0]))
        p[1] = min(p[1], q[1]) if cos(a) > 0 else max(p[1], q[1])
        return p

    g.grid(belt, 64, 13, 1 if reader else 5)
    if not reader:
        for t in (0.333, 0.666):
            piping(g, lambda u, t=t: belt(u, t), 0.0012, 9, steps=64)
    fit_waist(g, 1.313, 0.049 if reader else 0.057)
    obj = save(g, row["key"] + "Outfit", tex)

    def front(across):
        signed = (across + 4) % 8 - 4
        z = A([g.p[i][2] for i in ids])
        # A common centre chain prevents the placket or apron from stretching across a stride.
        amount = ease((1.259 - z) / 0.16) * np.where(A(ids) >= center, 0.84 if reader else 0.72, 0)
        if not reader:
            amount = np.maximum(amount, 0.72 * ease((0.39 - np.abs(signed)) / 0.27))
        return (signed * (1 - amount)) % 8

    bind_skirt(obj, ids, True, lambda a, z, _: ring(a, z), hem_z=hem, adjust_columns=front, top_z=1.238)


def frilled_stockings(g, top):
    for s in (-1, 1):
        for tile in (2, 1):
            ws = []

            def edge(u, t, tile=tile, s=s, ws=ws):
                a = tau * u
                z = top + 0.002 - 0.017 * t if tile == 2 else top - 0.016 - 0.029 * t
                extra = 0.007 if tile == 2 else 0.008 + t * (0.013 + 0.006 * cos(17 * a))
                p, w = leg_ring(s, a, z, extra)
                ws.append(w)
                return p

            start = len(g.p)
            g.grid(edge, 72, 5, tile, reverse=s < 0)
            g.weights[start:] = ws


def shoes(key, tex, reader):
    g = Garment()
    # Horizontal sections of the last from toe to heel. Each end closes at a point.
    last = A(
        [
            [-0.178, 0.260, 0, 0.024],
            [-0.165, 0.264, 0.036, 0.046],
            [-0.141, 0.266, 0.052, 0.055],
            [-0.105, 0.266, 0.061, 0.067],
            [-0.068, 0.263, 0.064, 0.073],
            [-0.032, 0.253, 0.062, 0.082],
            [0.005, 0.242, 0.057, 0.096],
            [0.044, 0.222, 0.049, 0.107],
            [0.083, 0.213, 0.044, 0.099],
            [0.107, 0.210, 0.030, 0.089],
            [0.119, 0.209, 0, 0.077],
        ]
    )
    for side in (-1, 1):
        first = len(g.p)

        def point(u, angle, side=side):
            y = mix(last[0, 0], last[-1, 0], u)
            x, r, h = (np.interp(y, last[:, 0], col) for col in last.T[1:])
            return A([side * (x + r * cos(angle)), y, 0.018 + (h - 0.018) * sin(angle) ** 0.78])

        for edge in (0, pi):

            def upper(u, t, edge=edge):
                opening = ease((u - 0.355) / 0.11) * ease((0.968 - u) / 0.185)
                return point(u, mix(edge, pi / 2 + np.sign(edge - pi / 2) * opening * 1.22, t))

            g.grid(upper, 44, 8, 3)
            g.tube(lambda u: upper(u, 1), 0.0025, 3, steps=40)
            g.grid(lambda u, t, edge=edge: point(u, edge) - [0, 0, 0.020 * t], 44, 2, 13)
        g.grid(lambda u, t: mix(point(u, 0), point(u, pi), t) - [0, 0, 0.020], 44, 3, 13)

        # Follow the sloping instep beneath the sock and join the strap to the quarters.
        def strap(u, t, side=side):
            a = pi * u
            y = mix(-0.025, -0.004, t) - 0.008 * cos(a)
            origin = A([side * 0.239, y, 0.033])
            ray = A([side * cos(a), 0, sin(a)])
            hit = tree.ray_cast(origin, ray, 0.12)[0]
            end = A([side * (0.250 + 0.062 * cos(a)), y, 0.029])
            return mix(end, A(hit) + 0.006 * ray, ease(sin(a) / 0.48))

        g.grid(strap, 28, 4, 3)
        g.gem(strap(0.16, 0.5), A([0.005, 0.011, 0.008]), 14)
        bone = "Left" if side > 0 else "Right"
        for i in range(first, len(g.p)):
            x, y, _ = g.p[i]
            toe = ease((0.78 * (abs(x) - 0.25) - y - 0.049) / 0.096)
            g.weights[i] = {bone + "Foot": 1 - toe, bone + "ToeBase": toe}
    if reader:
        for s in (-1, 1):
            ws = []

            def ankle(u, t, s=s, ws=ws):
                p, w = leg_ring(s, tau * u, 0.173 - 0.029 * t, 0.008)
                ws.append(w)
                return p

            start = len(g.p)
            g.grid(ankle, 40, 4, 3, reverse=s < 0)
            g.weights[start:] = ws
    save(g, key + "Shoes", tex)


class GradientHair(HealerHair):
    def surface(self, points, u, ribbon=False):
        start = len(self.uv)
        super().surface(points, u, ribbon)
        for i in range(start, len(self.uv)):
            x, _ = self.uv[i]
            v = np.clip((self.vertices[i][2] - 1.126) / 0.962, 0.015, 0.985)
            self.uv[i] = [0.015 + 0.97 * (x * 2 - 0.01) / 0.73, v]


def style(key, reader):
    h = GradientHair()
    h.shell()
    # An asymmetric central forelock for the reader, parted wisps for ST14A.
    if reader:
        tips = [
            (-1.16, 2.29),
            (-0.98, 2.16),
            (-0.81, 1.92),
            (-0.66, 1.73),
            (-0.53, 1.58),
            (-0.33, 1.76),
            (-0.185, 1.64),
            (0.005, 1.80),
            (0.188, 1.91),
            (0.308, 1.63),
            (0.51, 1.61),
            (0.69, 1.76),
            (0.86, 1.89),
            (1.08, 2.13),
        ]
    else:
        tips = [
            (-1.17, 2.24),
            (-1.01, 2.16),
            (-0.89, 1.965),
            (-0.73, 1.756),
            (-0.65, 1.67),
            (-0.50, 1.70),
            (-0.405, 1.635),
            (-0.278, 1.773),
            (-0.162, 1.806),
            (-0.072, 1.834),
            (0.06, 1.823),
            (0.208, 1.787),
            (0.235, 1.75),
            (0.37, 1.639),
            (0.531, 1.589),
            (0.682, 1.683),
            (0.82, 1.915),
            (1.022, 2.122),
            (1.15, 2.267),
        ]
    for j, (a, b) in enumerate(tips):
        path = []
        for t in np.linspace(0.008, 1, 14):
            root = 0.63 * a + (-0.41 if reader else -0.086)
            angle = mix(root, a, t**1.68) + (0.066 if reader else 0.147 * cos(5 * a)) * sin(t * pi)
            p = hair.crown(angle, t * b) + (0.008 + 0.003 * cos(j * 3)) * A(
                [sin(angle), -cos(angle), 0.29]
            )
            w = (0.028 if reader else 0.023) * (1 + 0.183 * cos(j * 2.7))
            path.append([*p, 0.00034 + w * sin(pi * t) ** 0.68])
        h.lock(path, normal=(sin(a), -cos(a), 0), thickness=0.29)
    for j, a in enumerate(np.linspace(1.147, tau - 1.147, 25)):
        x, y = sin(a), -cos(a)
        path = [[*hair.crown(a, b), w] for b, w in [(0.13, 0.004), (0.83, 0.024), (1.39, 0.031)]]
        length = (0.932 if reader else 0.773) + 0.065 * cos(2.37 * j) + 0.054 * sin(3 * a)
        for t in np.linspace(0.023, 1, 13):
            lateral = (0.29 if reader else 0.218) * ease(t / 0.86) - 0.077 * ease((t - 0.79) / 0.21)
            xx = x * (0.145 + lateral) + t * (
                0.028 * sin(6 * t + 0.71 * j) - (0.035 if reader else 0.091)
            )
            yy = (
                0.045
                + 0.146 * y
                + (0.235 if reader else 0.183) * ease(t / 0.83)
                + 0.071 * ease(t / 0.29) * ease((0.8 - t) / 0.53)
                + 0.024 * t * sin(6 * t + a)
            )
            z = 1.906 - length * t
            w = 0.044 * (1 + 0.21 * cos(j * 1.38)) * (1 - t**3)
            path.append([xx, yy, z, w + 0.0004])
        h.lock(path, normal=(x, y, 0), thickness=0.39)
    # The outer locks cover the join between the short crown and longer lengths.
    for s in (-1, 1):
        for j in range(4):
            a = s * (1.24 + 0.254 * j)
            path = []
            for t in np.linspace(0.015, 1, 14):
                p = hair.crown(a, 1.605 * ease(t / 0.58))
                p += A([0.012 * sin(a), -0.012 * cos(a), 0.006])
                p += A([s * 0.11, 0.214, -0.361 - 0.038 * j]) * ease((t - 0.54) / 0.58)
                path.append([*p, 0.0006 + 0.023 * sin(pi * t) ** 0.73])
            h.lock(path, normal=(sin(a), -cos(a), 0), thickness=0.35)
        for j in range(3 if reader else 2):
            a = s * (0.91 + 0.083 * j)
            path = [[*hair.crown(a, b), w] for b, w in [(0.53, 0.005), (1.17, 0.020), (1.52, 0.022)]]
            length = (0.303 if reader else 0.485) + 0.048 * cos(j * 2.3)
            for t in np.linspace(0.05, 1, 10):
                xx = s * (
                    0.118
                    + 0.012 * j
                    - 0.016 * sin(pi * t)
                    + 0.014 * sin(4 * t)
                    - 0.055 * t**4 * (not reader)
                )
                yy = (
                    -0.068
                    - 0.096 * ease((length * t - 0.094) / 0.214)
                    + 0.026 * ease((length * t - 0.353) / 0.156)
                )
                w = (0.022 if reader else 0.012) * (1 - 0.93 * t**3)
                path.append([xx, yy, 1.898 - length * t, w])
            h.lock(path, normal=(s * 0.33, -1, 0), thickness=0.41)
    h.silhouette = True
    if reader:
        # High one-sided fall and a small flyaway over the opposite temple.
        for j in range(8):
            a = tau * j / 8
            path = [[0.103, -0.025, 1.961, 0.014], [0.129, -0.032, 1.991, 0.025]]
            for t in np.linspace(0.04, 1, 13):
                path.append(
                    [
                        0.148 + 0.214 * t + 0.031 * sin(a) + 0.025 * sin(6 * t + a),
                        -0.036 + 0.262 * t + 0.029 * cos(a) + 0.061 * ease(t / 0.67),
                        1.984 - (0.51 + 0.059 * sin(a)) * t**1.46,
                        0.028 * (1 - t**3) + 0.0003,
                    ]
                )
            h.lock(path, normal=(0.53, -1, 0), thickness=0.42)
        h.lock(
            [
                [-0.064, -0.086, 1.961, 0.011],
                [-0.107, -0.084, 1.925, 0.013],
                [-0.146, -0.071, 1.923, 0.007],
                [-0.192, -0.048, 1.939, 0.0004],
            ]
        )
    else:
        for s in (-1, 1):
            for j in range(2):
                path = []
                for t in np.linspace(0, 1, 16):
                    a = s * (1.11 + 0.28 * j)
                    p = hair.crown(a, 0.26 + 1.15 * ease(t / 0.43))
                    p += A(
                        [
                            s * 0.174 * t**2.2 + 0.016 * s * sin(11 * t) * t,
                            0.092 * t * t,
                            -(0.47 + j * 0.11) * ease((t - 0.29) / 0.77),
                        ]
                    )
                    path.append([*p, 0.0005 + 0.005 * sin(pi * t)])
                h.lock(path, thickness=0.4)
    hair.bind(h.finish(key + "Hair", ASSETS / (key + "HairColor.png")))


def beret(key, tex):
    g = Garment()

    def cap(a, t):
        angle = mix(0.01, 1.54, t)
        p = A(
            [0.177 * sin(a) * sin(angle), 0.065 - 0.19 * cos(a) * sin(angle), 1.93 + 0.137 * cos(angle)]
        )
        p[2] += 0.068 * cos(a) * t + 0.011 * sin(a) * t
        return p

    g.grid(lambda u, t: cap(tau * u, t), 62, 16, 1)
    g.grid(lambda u, t: mix(cap(tau * u, 1), hair.crown(tau * u, 1.09), t), 62, 6, 1)

    def band(u, t):
        a = tau * u
        p = cap(a, 1)
        p[2] -= 0.017 * t
        return p + [0.001 * sin(a), -0.001 * cos(a), 0]

    g.grid(band, 62, 4, 7)
    root = A([0.135, -0.075, 1.970])
    for d in (-1, 1):

        def ribbon(u, t, d=d):
            return root + [
                0.016 * d * t + 0.046 * (u - 0.5),
                0.005 * sin(t * tau) - 0.006 * cos(pi * u) - 0.014 * t,
                -(0.096 + 0.029 * d) * t + 0.011 * abs(2 * u - 1) * t,
            ]

        g.grid(ribbon, 9, 12, 7)
    g.gem(root, A([0.024, 0.021, 0.025]), 7)
    hair.bind(save(g, key + "Headwear", tex))


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    for row in ROWS:
        key = row["key"]
        reader = key == "GalleryAzureReader"
        tex = ASSETS / (key + "Fabric.png")
        dress(row, reader, tex)
        style(key, reader)
        if reader:
            beret(key, tex)
        hose(1, key, tex, top=row["top"], decorate=frilled_stockings if reader else None)
        shoes(key, tex, reader)
        group = bpy.data.collections.new(row["name"])
        bpy.context.scene.collection.children.link(group)
        for obj in list(bpy.context.scene.objects):
            if obj.name.startswith(key):
                for original in list(obj.users_collection):
                    original.objects.unlink(obj)
                group.objects.link(obj)
        group.hide_render = group.hide_viewport = not reader
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/AzureTwilight.blend"), compress=True
    )
