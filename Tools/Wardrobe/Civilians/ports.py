"""Author the nine Ports outfits on the Civilian UMA3 neutral blocks."""

import json
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from society import (
    Garment,
    author_collection,
    bind_skirt,
    ease,
    fit_waist,
    gem,
    headpiece,
    mix,
    save,
    shape_arm,
    shell,
    stripe,
    trousers,
)

A = np.array
sin, cos, pi, tau = np.sin, np.cos, np.pi, 2 * np.pi
HEM = {
    "Durumagi": 0.412,
    "Stamboul": 0.765,
    "Kurta": 0.704,
    "Sari": 0.154,
    "Maria": 0.132,
    "Chima": 0.149,
    "Nurse": 0.185,
    "Bindalli": 0.132,
}
WIDTH = {
    "Durumagi": 0.312,
    "Stamboul": 0.274,
    "Kurta": 0.277,
    "Sari": 0.316,
    "Maria": 0.415,
    "Chima": 0.434,
    "Nurse": 0.343,
    "Bindalli": 0.398,
}
DEPTH = {
    "Durumagi": 0.242,
    "Stamboul": 0.218,
    "Kurta": 0.234,
    "Sari": 0.224,
    "Maria": 0.335,
    "Chima": 0.32,
    "Nurse": 0.261,
    "Bindalli": 0.323,
}
COATS = ("Durumagi", "Stamboul", "Kurta")


def ribbon(g, f, points, width, tile, pad=0.014, zone="body", cols=6, rows=24):
    levels, angles = zip(*sorted(points))

    def band(u, t):
        z = mix(levels[-1], levels[0], t)
        a = np.interp(z, levels, angles)
        return f(a + (u - 0.5) * width, z, pad)

    g.grid(band, cols, rows, tile, zone)
    return band


def jewel(g, p, r, col=2):
    gem(g, p, (r, r * 0.53, r), col)


def sleeves(g, key, male):
    end = {"Sari": 0.213, "Maria": 0.31, "Nurse": 0.46}.get(key, 0.548)
    for s in (-1, 1):

        def arm(a, d, pad=0, s=s):
            r = np.interp(
                d,
                [-0.077, -0.035, 0.012, 0.107, 0.205, 0.31, 0.37, 0.46, 0.548],
                [0.023, 0.077, 0.092, 0.081, 0.069, 0.061, 0.064, 0.054, 0.047],
            )
            e = ease((d + 0.028) / 0.14)
            if male:
                r += 0.013
            if key in ("Durumagi", "Chima"):
                drop = (
                    (0.055 if key == "Chima" else 0.069)
                    * e
                    * (1 - 0.45 * ease((d - 0.43) / 0.115))
                )
                r += drop * (0.76 - 0.30 * cos(a))
            elif key == "Maria":
                r += 0.036 * e + 0.048 * ease(d / 0.335) + 0.007 * e * cos(10 * a)
            elif key == "Bindalli":
                r += 0.012 * e + 0.039 * ease((d - 0.29) / 0.28)
            elif key == "Nurse":
                r += 0.021 * np.exp(-(((d - 0.103) / 0.079) ** 2)) + 0.022 * e * (
                    1 - ease((d - 0.354) / 0.05)
                )
            elif key in ("Barong", "Kurta"):
                r += 0.015 * e * (1 - ease((d - 0.458) / 0.036))
            if key == "Sari":
                r += 0.009 * (1 - e) - 0.002 * e
            r += 0.0025 * cos(69 * d + 4 * a) * np.exp(-(((d - 0.302) / 0.07) ** 2))
            q = shape_arm(s, d, a, r + pad)
            q[2] -= 0.018 * ease((-d - 0.004) / 0.063)
            if key in ("Durumagi", "Chima", "Bindalli"):
                q[2] -= 0.025 * e
            return q

        def segment(d0, d1, tile, extra=0.004, n=40, m=4, s=s, arm=arm):
            g.grid(
                lambda u, t: arm(u * tau, mix(d0, d1, t), extra),
                n,
                m,
                tile,
                "arm",
                reverse=s < 0,
            )

        segment(-0.073, end, 0, 0, 36, 28)
        if key in ("Sari", "Bindalli", "Maria", "Barong"):
            for j in range(6):
                g.grid(
                    lambda u, t, j=j, arm=arm: arm(
                        tau * (u + j) / 6,
                        end - (0.097 if key == "Bindalli" else 0.062) * (1 - t),
                        0.004,
                    ),
                    7,
                    5,
                    12,
                    "arm",
                    reverse=s < 0,
                )
        if key == "Nurse":
            segment(0.38, end + 0.006, 1, 0.006)
        if key in ("Durumagi", "Chima", "Kurta", "Stamboul"):
            segment(end - 0.044, end + 0.003, 1 if key != "Stamboul" else 4)
        if key == "Chima":
            segment(end - 0.068, end - 0.044, 4)
        if key == "Maria":
            segment(end - 0.011, end + 0.007, 1, 0.005)
        if key in ("Sari", "Bindalli", "Stamboul", "Barong"):
            segment(end - 0.009, end + 0.001, 2 if key != "Barong" else 3, 0.006)
        # Turn the fabric in slightly at the lip.
        g.grid(
            lambda u, t, arm=arm: arm(u * tau, end - 0.014 * t, 0.003 - 0.009 * t),
            36,
            2,
            0,
            "arm",
            reverse=s > 0,
        )


def collar(g, key, f):
    def stand(a, z, pad=0):
        r = 0.077 + 0.013 * ease((1.722 - z) / 0.032) + pad
        return A([r * sin(a), 0.051 - r * cos(a), z])

    if key in ("Durumagi", "Chima"):
        low = 1.503 if key == "Chima" else 1.439
        for s in (-1, 1):
            points = [(1.701, s * 1.075), (1.641, s * 0.543), (low, -s * 0.436)]
            ribbon(g, f, points, 0.346, 4 if key == "Chima" else 3, 0.011 + 0.004 * s)
            ribbon(
                g,
                f,
                [(z, a - 0.111 * s) for z, a in points],
                0.104,
                1,
                0.015 + 0.004 * s,
            )
        # The goreum closes off-centre. One loop and unequal tails.
        p = f(-0.407, low + 0.008, 0.032)
        for j in (0, 1):
            length = (0.27 if key == "Chima" else 0.328) - 0.075 * j

            def tail(u, t, j=j, length=length):
                z = low - length * t
                return f(
                    -0.412 + t * (0.21 - 0.33 * j) + 0.16 * (u - 0.5),
                    z,
                    0.029 + 0.009 * j + 0.005 * sin(t * 9),
                )

            g.grid(tail, 5, 16, 7 if key == "Chima" else 9)
        g.grid(
            lambda u, t: (
                p
                + [
                    -0.126 * sin(pi * u),
                    -0.018 * sin(tau * u),
                    0.021 * cos(tau * u) - 0.037 * t + 0.017 * u,
                ]
            ),
            15,
            4,
            7 if key == "Chima" else 9,
        )
        gem(g, p, (0.026, 0.02, 0.019), 7 if key == "Chima" else 9)
    elif key == "Stamboul":
        stripe(g, stand, 1.738, 1.689, 4)
        stripe(g, stand, 1.742, 1.733, 1, 0.006)
        for a in [-0.086, 0.086]:
            ribbon(g, f, [(1.696, a), (1.307, a)], 0.022, 4, 0.006)
        for z in np.linspace(1.674, 1.319, 7):
            jewel(g, f(0, z, 0.011), 0.0098, 3)
        for s in [-1, 1]:
            stripe(g, f, 1.296, 1.253, 4, 0.012, sweep=0.246, center=0.971 * s, cols=12)
    elif key in ("Barong", "Kurta"):
        stripe(g, stand, 1.722, 1.689, 0)
        bottom = 1.423 if key == "Kurta" else 1.377
        if key == "Barong":
            for s in [-1, 1]:
                g.grid(
                    lambda u, t, s=s: f(
                        s * mix(0.122, 1.235, u) * (1 - 0.34 * t) + s * 0.26 * t,
                        mix(1.701, 1.592 + 0.077 * u, t),
                        0.019,
                    ),
                    14,
                    8,
                    1,
                )
                stripe(
                    g, f, 1.615, 1.172, 13, 0.007, sweep=0.231, center=s * 0.37, cols=16
                )
        ribbon(g, f, [(1.701, 0), (bottom, 0)], 0.156, 1, 0.011)
        for z in np.linspace(1.668, bottom + 0.018, 5):
            jewel(g, f(0, z, 0.019), 0.007, 3)
    elif key == "Nurse":
        stripe(g, stand, 1.733, 1.688, 1)
        for s in (-1, 1):
            g.grid(
                lambda u, t, s=s: f(
                    s * (0.05 + 1.41 * u), 1.70 - t * (0.077 - 0.042 * u), 0.019
                ),
                14,
                7,
                1,
            )
    elif key in ("Sari", "Bindalli", "Maria"):
        for j in range(2 if key != "Maria" else 1):

            def chain(t, j=j):
                a = mix(-1.51, 1.51, t)
                return f(a, 1.691 - (0.097 + 0.032 * j) * cos(a) ** 2, 0.019)

            g.tube(chain, 0.0032, 2, steps=38)
        jewel(g, chain(0.5), 0.017)
        jewel(g, chain(0.5) + [0, -0.008, -0.004], 0.009, 6)


def skirt(g, key, male, f):
    hem = HEM[key]
    top = 1.483 if key == "Chima" else 1.319
    width, depth = WIDTH[key], DEPTH[key]

    def ring(a, z, western=False, pad=0):
        t = np.clip((top - z) / (top - hem), 0, 1)
        e = ease(t)
        x = np.interp(
            z,
            [0.128, 0.564, 0.827, 1.045, 1.146, 1.234, 1.32],
            [0.302, 0.271, 0.251, 0.235, 0.218, 0.195, 0.151]
            if not male
            else [0.309, 0.273, 0.258, 0.239, 0.225, 0.21, 0.196],
        )
        y = np.interp(
            z,
            [0.128, 0.575, 0.86, 1.04, 1.186, 1.318],
            [0.19, 0.175, 0.183, 0.203, 0.17, 0.126]
            if not male
            else [0.19, 0.177, 0.18, 0.194, 0.171, 0.15],
        )
        if key in COATS:
            x += 0.016
            y += 0.024
        wave = (
            0.009
            * cos(13 * a + 0.23 * sin(z * 6) + 0.32 * sin(4 * a))
            * ease((t + 0.013) / 0.52)
        )
        if key == "Chima":
            wave += 0.009 * cos(24 * a) * ease(t / 0.15)
            x = np.interp(
                z,
                [0.149, 0.68, 1.036, 1.273, 1.483],
                [0.431, 0.353, 0.291, 0.238, 0.193],
            )
            y = np.interp(
                z,
                [0.149, 0.68, 1.036, 1.273, 1.483],
                [0.32, 0.265, 0.228, 0.192, 0.158],
            )
        if key == "Sari":
            wave += (
                0.015 * cos(41 * a) * ease((0.414 - abs(a)) / 0.157) * ease(t / 0.247)
            )
        if key == "Bindalli" or key == "Maria":
            wave *= 1.6
        if key in COATS:
            wave *= 0.48
        x = mix(x, width, e * t)
        y = mix(y, depth, e * t)
        q = A([(x + wave) * sin(a), 0.019 - (y + wave) * cos(a), z])
        if z > 1.15:
            q = mix(
                f(a, z, 0.007),
                q,
                ease((top - z) / (0.157 if key != "Chima" else 0.129)),
            )
        return q + A([sin(a), -cos(a), 0]) * pad

    start = len(g.p)

    def band(z0, z1, tile, pad=0, n=8, rows=5):
        for j in range(n):
            g.grid(
                lambda u, t, j=j: ring(
                    tau * ((j + u - 0.5) / n - 0.5), mix(z0, z1, t), pad=pad
                ),
                max(6, 112 // n),
                rows,
                tile,
                "skirt",
            )

    tile = 0 if key in COATS else 14 if key in ("Bindalli", "Chima", "Sari") else 8
    band(top, hem, tile, 0, 8, 34 if key not in COATS else 20)
    band(hem + 0.018, hem, 3 if key in COATS else 4, 0.003)
    if key in ("Maria", "Chima", "Sari", "Bindalli"):
        band(hem + 0.109, hem + 0.017, 12, 0.005, 16)
    if key == "Nurse":

        def apron(u, t):
            return ring(
                (u - 0.5) * (2.21 + 0.225 * cos(t * pi)),
                mix(1.335, 0.289 + 0.049 * (2 * u - 1) ** 6, t),
                pad=0.017,
            )

        g.grid(apron, 52, 37, 1, "skirt")
        for z in [0.92, 0.96]:
            g.grid(
                lambda u, t, z=z: apron(u, z + t * 0.012) + [0, -0.005, 0],
                52,
                2,
                3,
                "skirt",
            )
        for s in [-1, 1]:
            g.grid(
                lambda u, t, s=s: ring(
                    pi + s * (0.064 + 0.149 * u + 0.27 * t), 1.34 - 0.392 * t, pad=0.023
                ),
                6,
                12,
                1,
                "skirt",
            )
            gem(g, [s * 0.058, 0.181, 1.332], (0.073, 0.035, 0.043), 1)
    if key == "Maria":
        # Tapis with a sloping wrap and deep, contrasting embroidered border.
        for j in range(9):

            def tapis(u, t, j=j, extra=0):
                a = (u + j) / 9 * tau - 0.87
                return ring(
                    a,
                    1.319 - (0.39 + 0.099 * cos(a + 0.66)) * t,
                    pad=0.019 + 0.004 * t + extra,
                )

            g.grid(tapis, 15, 21, 9, "skirt")
            g.grid(
                lambda u, t: tapis(u, 0.8 + 0.194 * t, extra=0.006),
                15,
                6,
                12,
                "skirt",
            )
    if key == "Sari":
        for j in range(-3, 4):
            g.grid(
                lambda u, t, j=j: ring(
                    0.087 * j + 0.094 * (u - 0.5) + 0.033 * t,
                    1.306 - t * (1.306 - hem - 0.012),
                    pad=0.02 + 0.012 * sin(u * pi),
                ),
                5,
                32,
                8,
                "skirt",
            )
            g.grid(
                lambda u, t, j=j: ring(
                    0.087 * j + 0.094 * (u - 0.5) + 0.033 * t,
                    hem + 0.11 - 0.105 * t,
                    pad=0.022 + 0.012 * sin(u * pi),
                ),
                5,
                5,
                12,
                "skirt",
            )
    if key in ("Durumagi", "Stamboul", "Kurta"):
        a = -0.324 if key == "Durumagi" else 0
        if key != "Kurta":
            g.grid(
                lambda u, t: ring(a + 0.06 * (u - 0.5), mix(top, hem, t), pad=0.006),
                5,
                19,
                3 if a else 4,
                "skirt",
            )
        if key == "Kurta":
            for s in (-1, 1):
                g.grid(
                    lambda u, t, s=s: ring(
                        s * (1.47 + 0.19 * t) + 0.035 * u, mix(0.958, hem, t), pad=0.006
                    ),
                    3,
                    9,
                    3,
                    "skirt",
                )
    return start, ring, hem


def bodice(g, key, f):
    if key == "Bindalli":
        stripe(g, f, 1.604, 1.315, 13, 0.009, sweep=0.743, cols=28)
        for s in [-1, 1]:
            ribbon(
                g,
                f,
                [(1.675, s * 0.88), (1.582, s * 0.71), (1.321, s * 0.686)],
                0.04,
                3,
                0.012,
            )
        stripe(g, f, 1.348, 1.291, 9, 0.017)
        for a in [-0.151, 0.151]:
            jewel(g, f(a, 1.319, 0.029), 0.028, 2)
            jewel(g, f(a, 1.319, 0.044), 0.012, 6)
    if key == "Nurse":
        # Front bib, crossover straps and raised belt.
        g.grid(
            lambda u, t: f(
                (u - 0.5) * (0.968 + 0.4 * (1 - t)), mix(1.569, 1.308, t), 0.012
            ),
            30,
            23,
            1,
        )
        for s in [-1, 1]:
            for path in [
                [(1.32, 0.482), (1.561, 0.687), (1.658, 0.829), (1.698, 1.466)],
                [(1.698, 1.466), (1.63, 2.29), (1.498, 3.115), (1.319, 3.89)],
            ]:
                ribbon(g, f, [(z, s * a) for z, a in path], 0.288, 1, 0.016)
            jewel(g, f(s * 0.562, 1.551, 0.023), 0.009, 4)
        stripe(g, f, 1.369, 1.296, 1, 0.022)
        for z in [1.599, 1.632]:
            jewel(g, f(0, z, 0.01), 0.007, 1)
    if key == "Maria":
        for s in (-1, 1):

            def shawl(u, t, s=s):
                a = s * mix(0, pi, u)
                top = 1.7 - 0.235 * max(0, cos(a)) ** 2 - 0.106 * max(0, -cos(a))
                bottom = 1.434 + 0.141 * sin(a) ** 2 + 0.045 * max(0, -cos(a))
                return f(a, mix(top, bottom, t), 0.018 + 0.018 * t + 0.008 * cos(8 * a))

            g.grid(shawl, 45, 14, 1, reverse=s < 0)
            for j in range(6):
                g.grid(
                    lambda u, t, j=j: (
                        shawl((j + u) / 6, 0.724 + 0.265 * t) + [0, 0, -0.006]
                    ),
                    9,
                    4,
                    12,
                    reverse=s < 0,
                )
        jewel(g, f(0, 1.453, 0.051), 0.023)
        jewel(g, f(0, 1.451, 0.062), 0.013, 6)
        stripe(g, f, 1.35, 1.293, 9, 0.019)
    if key == "Chima":
        stripe(g, f, 1.49, 1.46, 4, 0.012)
    if key == "Barong":
        stripe(g, f, 1.165, 1.131, 3, 0.005)


def drape(g, key, f, ring):
    def wrap(a, z, pad):
        return f(a, z, pad) if z >= 1.32 else ring(a, z, pad=pad)

    if key == "Sari":
        # Pallu runs from the right hip around the left shoulder, then falls down the back.
        def bridge(u, v):
            # A strip over the top of the shoulder keeps both fabric edges continuous.
            return A(
                [
                    0.135 + 0.106 * (0.5 - u),
                    0.046 + 0.114 * sin(pi * v * 0.50),
                    1.667 + 0.027 * u - 0.051 * v * v + 0.002 * cos(6 * pi * u),
                ]
            )

        def panel(u, t):
            if t > 0.70:
                v = (t - 0.70) / 0.30
                return mix(panel(u, 0.70), bridge(u, v - 1), ease(v * 1.35))
            a = mix(-1.44, 1.58, t) + (0.50 - u) * mix(0.975, 0.65, t)
            h = np.interp(
                t, [0, 0.22, 0.55, 0.778, 1], [1.178, 1.273, 1.46, 1.57, 1.696]
            )
            z = h + (u - 0.5) * 0.242 * (1 - ease((t - 0.61) / 0.385))
            return wrap(a, z, 0.024 + 0.006 * cos(6 * pi * u) + 0.008 * (1 - t))

        def back(u, t):
            if t < 0.13:
                v = t / 0.13
                return mix(bridge(u, v), back(u, 0.13), ease((v - 0.38) / 0.62))
            z = 1.696 - 0.907 * t
            a = mix(1.58, 2.65, ease(t / 0.113)) + (u - 0.50) * mix(0.65, 0.982, t)
            return wrap(a, z, 0.037 + 0.006 * cos(6 * pi * u) + 0.017 * t)

        for fn in [panel, back]:
            g.grid(fn, 21, 36, 8)
            for b in [0, 0.85]:
                for j in range(6):
                    g.grid(
                        lambda u, t, fn=fn, j=j, b=b: (
                            fn(b + 0.15 * t, (u + j) / 6)
                            + [0, -0.003 if fn == panel else 0.004, 0.003]
                        ),
                        7,
                        4,
                        12,
                    )
        for i in range(9):
            p = back(i / 8, 1)
            g.tube(lambda t, p=p: p + [0, 0.003 * t, -0.044 * t], 0.003, 2, steps=4)
        stripe(g, f, 1.339, 1.303, 8, 0.012)
        jewel(g, panel(0.5, 0.68) + [0, -0.005, 0], 0.018)
    elif key == "Kurta":
        for s in (-1, 1):

            def scarf(u, t, s=s):
                a = s * (
                    0.675
                    + 0.459 * (u - 0.5)
                    + 0.49 * (1 - ease(t / 0.13))
                    + 0.055 * sin(6 * t)
                )
                return wrap(
                    a, 1.695 - t * (0.786 + 0.063 * s), 0.022 + 0.005 * cos(4 * pi * u)
                )

            g.grid(scarf, 13, 38, 4)
            for b in [0, 0.935]:
                g.grid(
                    lambda u, t, b=b: scarf(b + 0.065 * u, t) + [0, -0.004, 0], 3, 34, 2
                )
            g.grid(lambda u, t: scarf(u, 0.855 + 0.115 * t) + [0, -0.004, 0], 12, 6, 12)
            for i in range(7):
                p = scarf(i / 6, 1)
                g.tube(lambda t, p=p: p + [0, 0, -0.031 * t], 0.0026, 2, steps=4)
        stripe(g, f, 1.702, 1.638, 4, 0.024, sweep=1.91, center=pi, cols=36)


def outfit(name, key, male, tex):
    g = Garment()
    block = {
        "Sari": "Walk",
        "Maria": "Blouse",
        "Nurse": "Blouse",
        "Barong": "Labour",
        "Durumagi": "Magua",
        "Kurta": "Magua",
        "Chima": "Han",
    }
    f = shell(block.get(key, key), male)

    def top(u, t):
        a = u * tau
        depth = {
            "Sari": 0.072,
            "Bindalli": 0.066,
            "Chima": 0.065,
            "Durumagi": 0.082,
            "Maria": 0.075,
        }.get(key, 0)
        bottom = {"Barong": 1.131, "Chima": 1.455}.get(key, 1.285)
        return f(a, mix(1.702 - depth * max(0, cos(a)) ** 4, bottom, t))

    g.grid(top, 72, 32, 0)
    bodice(g, key, f)
    sleeves(g, key, male)
    if key != "Barong":
        start, ring, hem = skirt(g, key, male, f)
        # Bind long decorations to the same angular columns as the cloth below.
        g0 = len(g.p)
        drape(g, key, f, ring)
        skirt_ids = list(range(start, g0)) + [
            i for i in range(g0, len(g.p)) if g.p[i][2] < 1.204
        ]

    def surface(a, z, pad=0):
        return ring(a, z, pad=pad) if key == "Chima" and z < 1.481 else f(a, z, pad)

    collar(g, key, surface)
    if key in ("Sari", "Maria", "Nurse", "Bindalli"):
        fit_waist(g, 1.324, 0.052 if key != "Sari" else 0.04)
    obj = save(g, name, tex)
    if key != "Barong":
        bind_skirt(obj, skirt_ids, False, ring, hem_z=hem, top_z=1.216)
    return obj


def decorate(g, name):
    def polar(a, r, z, k=1):
        return A([r * sin(a), 0.036 - k * r * cos(a), z])

    def band(r1, r2, z1, z2, tile, k=1, n=48):
        g.grid(
            lambda u, t: polar(u * tau, mix(r1, r2, t), mix(z1, z2, t), k), n, 4, tile
        )

    def string(p, q, bow, r, tile, n=16):
        g.tube(lambda t: mix(A(p), A(q), t) + A(bow) * sin(t * pi), r, tile, steps=n)

    if name == "HorsehairGat":
        band(0.146, 0.316, 1.974, 1.982, 10, 1.012, 72)
        band(0.316, 0.32, 1.981, 1.989, 4, 1.012, 72)
        band(0.138, 0.089, 1.97, 2.153, 10, 1.075)
        band(0.089, 0.001, 2.153, 2.155, 10, 1.075)
        band(0.14, 0.135, 1.982, 2.008, 4, 1.075)
        for s in [-1, 1]:

            def strap(t, s=s):
                return A(
                    [
                        s * (0.134 * cos(t * pi * 0.447) + 0.012 * sin(t * pi)),
                        0.003 - 0.136 * t,
                        1.976 - 0.285 * sin(1.44 * t),
                    ]
                )

            g.tube(strap, 0.0038, 10, steps=28)
            for j in range(8):
                jewel(g, strap(0.592 + 0.055 * j), 0.007, 5 if j % 3 == 1 else 11)
    elif name == "TasselFez":
        band(0.139, 0.109, 1.941, 2.092, 7, 1.11)
        band(0.11, 0.001, 2.092, 2.093, 7, 1.11)
        band(0.14, 0.14, 1.941, 1.953, 4, 1.11)
        jewel(g, A([0, 0.036, 2.098]), 0.013, 10)
        string((0, 0.036, 2.099), (-0.119, 0.047, 2.09), (0, 0, 0.009), 0.007, 10)
        for a in np.arange(7) * tau / 7:
            string(
                (-0.118, 0.047, 2.093),
                (-0.157 + 0.014 * cos(a), 0.058 + 0.014 * sin(a), 1.966),
                (-0.004, 0, 0),
                0.006,
                10,
            )
    elif name == "BambooSalakot":

        def hat(u, t):
            r = 0.003 + 0.278 * t
            return polar(tau * u, r, 2.116 - 0.191 * t**1.35 + 0.014 * t * cos(tau * u))

        g.grid(hat, 72, 16, 7)
        g.tube(lambda t: hat(t, 1), 0.008, 9, steps=72)
        for t in [0.336, 0.77, 0.92]:
            g.tube(lambda u, t=t: hat(u, t), 0.0029, 9, steps=56)
        for k in range(12):
            g.tube(lambda t, k=k: hat(k / 12, t), 0.0022, 3, steps=10)
        gem(g, [0, 0.036, 2.119], (0.021, 0.021, 0.024), 5)
    elif name == "SaffronPagri":
        gem(g, [0, 0.041, 1.996], (0.17, 0.189, 0.121), 7)
        for j in range(6):

            def fold(u, t, j=j):
                a = tau * u
                z = (
                    1.945
                    + 0.021 * j
                    + 0.038 * t
                    + 0.028 * sin(a) * (-1 if j % 2 else 1)
                    + 0.007 * cos(2 * a + j)
                )
                return polar(
                    a, 0.167 + 0.014 * sin(t * pi) - 0.031 * (j / 6) ** 3, z, 1.107
                )

            g.grid(fold, 56, 6, 7 if j % 3 != 1 else 6)
            g.tube(lambda t: fold(t, 0.9), 0.0028, 2, steps=52)
        jewel(g, A([0, -0.167, 2.015]), 0.024, 2)
        jewel(g, A([0, -0.18, 2.014]), 0.015, 4)
    elif name == "NapeKnot":

        def cap(u, t):
            a = tau * u
            v = t * np.interp(
                min(a, tau - a),
                [0, 0.63, 1.23, 1.55, 1.93, 2.45, pi],
                [1.126, 1.135, 1.691, 1.451, 1.856, 2.339, 2.549],
            )
            return A(
                [
                    0.13 * sin(v) * sin(a),
                    0.04 - 0.151 * sin(v) * cos(a),
                    1.877 + 0.149 * cos(v),
                ]
            )

        g.grid(cap, 64, 22, 11)
        for s in [-1, 1]:
            for j in range(4):

                def sweep(t, s=s, j=j):
                    a = s * mix(0.024, 2.928, t)
                    v = 0.508 + 0.124 * j + 1.6 * t - 0.089 * sin(pi * t)
                    return A(
                        [
                            0.129 * sin(v) * sin(a),
                            0.038 - 0.148 * sin(v) * cos(a),
                            1.876 + 0.148 * cos(v),
                        ]
                    )

                g.tube(sweep, 0.017, 11 if j % 2 else 15, steps=27, sides=9)
        gem(g, [0, 0.194, 1.798], (0.095, 0.077, 0.071), 11)
        for j in range(3):
            g.tube(
                lambda t, j=j: A(
                    [
                        (0.08 - j * 0.015) * sin(t * tau),
                        0.228 + j * 0.01,
                        1.797 + (0.058 - j * 0.01) * cos(t * tau),
                    ]
                ),
                0.017,
                15 if j % 2 else 11,
                steps=32,
            )
    elif name == "JadeBinyeo":
        string((-0.146, 0.212, 1.779), (0.153, 0.212, 1.844), (0, 0, 0), 0.008, 5)
        gem(g, [0.152, 0.212, 1.845], (0.031, 0.016, 0.019), 0)
        for s in [-1, 1]:
            jewel(g, A([s * 0.112, 0.212, 1.811 + 0.027 * s]), 0.014, 2)
    elif name == "CoinDiadem":
        for i in range(3):
            g.tube(
                lambda t, i=i: polar(
                    mix(-1.68, 1.68, t),
                    0.141 - 0.007 * i,
                    1.946 + 0.024 * i + 0.017 * abs(sin(3 * pi * t)),
                    1.139,
                ),
                0.0068,
                2,
                steps=43,
            )
        for i in range(-7, 8):
            p = polar(0.208 * i, 0.148, 1.931 + 0.013 * abs(sin(i * 0.62)), 1.109)
            jewel(g, p, 0.016, 2)
            if i % 3 == 0:
                jewel(g, p + [0, -0.008, 0], 0.009, 6)
        for s in [-1, 1]:
            for i in range(6):
                jewel(
                    g,
                    A([s * (0.15 + 0.005 * sin(i)), 0.002, 1.92 - 0.021 * i]),
                    0.012,
                    2,
                )
    elif name == "ManilaComb":
        for i in range(-6, 7):
            string(
                (i * 0.009, 0.164, 1.93),
                (i * 0.017, 0.181, 2.046 - 0.001 * i * i),
                (0, -0.004, 0),
                0.006,
                9,
            )
            jewel(g, A([i * 0.017, 0.181, 2.046 - 0.001 * i * i]), 0.01, 2)
        for i in range(3):
            p = A([-0.131, 0.04 + 0.038 * i, 1.939 + 0.017 * sin(i * pi / 2)])
            for a in np.arange(5) * tau / 5:
                gem(
                    g, p + [0, 0.017 * sin(a), 0.017 * cos(a)], (0.011, 0.013, 0.013), 1
                )
            jewel(g, p + [-0.008, 0, 0], 0.012, 2)
    elif name == "JasmineCirclet":
        for i in range(24):
            a = i * tau / 24
            jewel(
                g,
                A([0.101 * cos(a), 0.199, 1.798 + 0.069 * sin(a)]),
                0.021,
                1 if i % 5 else 6,
            )
        g.tube(
            lambda t: A(
                [0, 0.04 - 0.162 * sin(1.238 * t), 1.88 + 0.154 * cos(1.238 * t)]
            ),
            0.005,
            2,
        )
        jewel(g, A([0, -0.116, 1.934]), 0.016, 2)
        jewel(g, A([0, -0.126, 1.931]), 0.009, 6)
    elif name == "LinenNurseCap":

        def hood(u, t):
            a = tau * u
            v = t * (1.462 - 0.434 * cos(a))
            return A(
                [
                    0.164 * sin(v) * sin(a),
                    0.048 - 0.19 * sin(v) * cos(a),
                    1.882 + 0.179 * cos(v),
                ]
            )

        g.grid(hood, 52, 14, 1)
        g.grid(lambda u, t: hood(u, 0.727 + 0.29 * t) + [0, -0.006, 0.006], 52, 5, 3)
        g.grid(lambda u, t: hood(u, 0.76 + 0.23 * t) + [0, -0.009, 0.008], 52, 4, 1)

        def veil(u, t):
            a = mix(1.231, 2 * pi - 1.231, u)
            p = hood(a, 0.837)
            return mix(
                p,
                A(
                    [
                        0.171 * sin(a),
                        0.108
                        - 0.218 * cos(a)
                        + 0.006 * cos(13 * a)
                        + 0.086 * sin(pi * t) * max(0, -cos(a)),
                        1.718 + 0.017 * cos(a) ** 2,
                    ]
                ),
                t,
            )

        g.grid(veil, 46, 12, 1)
    else:
        raise ValueError(name)
    if name in ("HorsehairGat", "TasselFez", "SaffronPagri", "BambooSalakot"):
        # Seat the crown over the hairline and close the gap in profile.
        drop = {
            "HorsehairGat": 0.024,
            "TasselFez": 0.025,
            "SaffronPagri": 0.018,
            "BambooSalakot": 0.008,
        }[name]
        for p in g.p:
            p[2] -= drop * ease((p[2] - 1.797) / 0.117)


def build(name, kind, variant, key, male, tex):
    if kind in ("Hair", "Helmet"):
        return headpiece(name, kind, variant, tex, decorate)
    if kind == "Legs":

        def cut(x, y, z):
            ease_out = {
                "Durumagi": 0.29,
                "Stamboul": 0.154,
                "Barong": 0.05,
                "Kurta": 0.14,
            }[key]
            w = ease_out * ease((0.84 - z) / 0.347) * ease((z - 0.18) / 0.143)
            if key in ("Durumagi", "Kurta"):
                w -= (0.246 if key == "Durumagi" else 0.145) * ease((0.282 - z) / 0.12)
            axis = np.sign(x) * np.interp(
                z, [0.1, 0.46, 0.63, 0.9], [0.216, 0.194, 0.15, 0.118]
            )
            return x + (x - axis) * w, y + (y - 0.025) * w, z

        return trousers(name, male, tex, cut)
    return outfit(name, key, male, tex)


if __name__ == "__main__":
    author_collection(
        "Ports", json.loads((HERE / "ports.json").read_text()), "Chima", build
    )
