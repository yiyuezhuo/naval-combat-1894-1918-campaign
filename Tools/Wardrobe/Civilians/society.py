"""Civilian collection II. Author on the shared UMA3 A-pose, with separate men's cuts."""

import json
import sys
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
OUT = ROOT / ".artifacts/wardrobe/Civilians/Society"
sys.path.insert(0, str(HERE))
import kimono
from build_period import atlas_uv, fabric_bow, flower
from kimono import (
    Garment,
    bind_skirt,
    cotton,
    ease,
    fit_waist,
    hair,
    leg_ring,
    mix,
    save,
    shape_arm,
)

A = np.array
sin, cos, pi, tau = np.sin, np.cos, np.pi, 2 * np.pi
looks = json.loads((HERE / "society.json").read_text())
east = ("Han", "Manchu", "Magua", "Labour")
japan = ("Haori", "Hakama")
work = ("Dock", "Labour")


def gem(g, p, x, tile, zone="body"):
    g.gem(A(p), A(x if isinstance(x, tuple) else [x, x * 0.68, x]), tile, zone)


def stripe(g, fn, top, bottom, tile, pad=0.004, zone="body", sweep=pi, center=0, cols=64):
    rows = max(4, int((top - bottom) * 35))
    g.grid(lambda u, t: fn(center + (2 * u - 1) * sweep, mix(top, bottom, t), pad), cols, rows, tile, zone)


def shell(key, male):
    def blouse(a, z, pad=0):
        if male:
            h = [1.08, 1.16, 1.225, 1.31, 1.40, 1.50, 1.57, 1.626, 1.66, 1.684, 1.706]
            w = np.interp(z, h, [0.212, 0.206, 0.196, 0.188, 0.193, 0.208, 0.226, 0.229, 0.19, 0.147, 0.082])
            r = np.interp(z, h, [0.169, 0.159, 0.146, 0.143, 0.153, 0.154, 0.142, 0.111, 0.090, 0.075, 0.068])
            cy = np.interp(
                z, h, [0.014, 0.008, 0.001, 0.011, 0.022, 0.027, 0.031, 0.046, 0.049, 0.051, 0.052]
            )
            q = A([(w + pad) * sin(a), cy - (r + pad) * cos(a), z])
        elif z < 1.27:
            p = cotton(a, 1.27, pad)
            h = ease((1.27 - z) / 0.215)
            q = mix(p, A([(0.246 + pad) * sin(a), 0.018 - (0.197 + pad) * cos(a), z]), h)
            q[2] = z
        else:
            q = cotton(a, z, pad)
        extra = 0.003
        if key in east + japan:
            extra += 0.002 + 0.009 * ease((1.36 - z) / 0.19)
        if key in ("Blouse", "Dock", "Maid"):
            extra += (
                0.006
                * np.exp(-(((z - 1.393) / 0.063) ** 2))
                * (1 + 0.35 * cos(16 * a))
                * (0.75 + 0.25 * cos(a))
            )
            q[1] -= 0.007 * max(0, cos(a)) ** 4 * ease((1.53 - z) / 0.1) * ease((z - 1.32) / 0.068)
        if key in ("Ball", "Walk"):
            extra -= 0.004
        if male:
            q[1] += 0.007 * max(0, cos(a)) * ease((1.63 - z) / 0.103) * ease((z - 1.19) / 0.097)
        else:
            q[1] += 0.006 * cos(a) * ease((1.50 - z) / 0.085) * ease((z - 1.255) / 0.079)
        return q + A([sin(a), -cos(a), 0]) * extra

    return blouse


def cuffs(g, key, male):
    if key in japan:
        return
    stop = {"Ball": 0.14, "Dock": 0.373, "Labour": 0.423, "Han": 0.482, "Manchu": 0.521}.get(key, 0.55)
    for side in [-1, 1]:

        def shape(a, d, pad=0, side=side):
            r = np.interp(
                d,
                [-0.076, -0.033, 0.02, 0.105, 0.20, 0.302, 0.352, 0.453, 0.55],
                [0.022, 0.078, 0.093, 0.081, 0.071, 0.062, 0.066, 0.056, 0.049],
            )
            r += 0.003 * cos(75 * d + 4 * a) * np.exp(-(((d - 0.312) / 0.077) ** 2))
            if key in east:
                r += (0.039 if key in ("Han", "Manchu") else 0.017) * ease((d + 0.05) / 0.22)
            if key in ("Walk", "Ball", "Blouse", "Maid"):
                puff = {"Walk": 0.080, "Ball": 0.041, "Blouse": 0.024, "Maid": 0.022}[key]
                r += (
                    puff
                    * np.exp(-(((d - 0.096) / (0.136 if key == "Walk" else 0.084)) ** 2))
                    * (1 + 0.084 * cos(11 * a))
                )
                if key == "Blouse":
                    r += 0.026 * np.exp(-(((d - 0.374) / 0.071) ** 2))
            if male:
                r += 0.012
            q = shape_arm(side, d, a, r + pad)
            q[2] -= 0.021 * ease((-d - 0.005) / 0.065)
            if key in east:
                q[2] -= 0.019 * ease(d / 0.24)
            return q

        def patch(d1, d2, pad, tile, n=4, side=side, shape=shape):
            g.grid(lambda u, t: shape(tau * u, mix(d1, d2, t), pad), 36, n, tile, "arm", reverse=side < 0)

        patch(-0.073, stop, 0, 0, 30)
        if key in ("Han", "Manchu"):
            patch(stop - 0.095, stop + 0.007, 0.005, 4)
            for sector in range(7):
                g.grid(
                    lambda u, t, sector=sector: shape(
                        tau * (sector + u) / 7, mix(stop - 0.082, stop - 0.01, t), 0.009
                    ),
                    8,
                    4,
                    12,
                    "arm",
                    reverse=side < 0,
                )
            for z in [stop - 0.095, stop - 0.011]:
                patch(z, z + 0.005, 0.009, 5)
        elif key == "Dock" or key == "Labour":
            patch(stop - 0.062, stop + 0.006, 0.009, 3 if key == "Labour" else 1)
            for n in [0, 0.023, 0.05]:
                patch(stop - 0.06 + n, stop - 0.049 + n, 0.013, 0)
        else:
            trim = 4 if key in ("Magua", "Walk") else 1
            patch(stop - (0.028 if key == "Ball" else 0.076), stop + 0.005, 0.006, trim)
            if key == "Walk":
                patch(stop - 0.06, stop - 0.047, 0.009, 1)
            if key in ("Blouse", "Ball", "Maid"):
                patch(stop - 0.015, stop + 0.018, 0.009, 12)
            if key == "Magua":
                patch(stop - 0.018, stop, 0.008, 3)


def western(g, key, f):
    ball = key == "Ball"

    def neckline(a):
        return (1.566 - 0.044 * cos(a) ** 4 * max(0, cos(a)) + 0.028 * sin(a) ** 2) if ball else 1.698

    def panel(u, t):
        a = tau * u
        return f(a, mix(neckline(a), 1.289, t))

    g.grid(panel, 76, 38, 0)
    if ball:
        for j, tile in enumerate((3, 12, 3)):

            def frill(u, t, j=j):
                a = tau * u
                z = neckline(a) + 0.014 - j * 0.025 - t * 0.032 - 0.009 * sin(10 * a) ** 2
                return f(a, z, 0.006 + 0.011 * t + 0.006 * t * cos(46 * a))

            g.grid(frill, 156, 5, tile)
        for i in range(29):
            a = mix(-1.78, 1.78, i / 28)
            gem(g, f(a, 1.636 - 0.048 * cos(a), 0.012), 0.006, 1)
        gem(g, f(0, 1.586, 0.017), (0.012, 0.01, 0.018), 6)
        flower(g, f(-0.41, 1.499, 0.027), 0.044, 6, True)
        fabric_bow(g, f(0.73, 1.327, 0.026), 0.057, 7, 0.127)
    else:

        def collar(a, z, pad=0):
            r = 0.071 + 0.013 * ease((1.718 - z) / 0.032) + pad
            return A([r * sin(a), 0.051 - r * cos(a), z])

        stripe(g, collar, 1.741, 1.684, 4 if key == "Walk" else 1)
        stripe(g, collar, 1.74, 1.729, 1 if key == "Walk" else 12, 0.006)
        if key == "Walk":
            for j, tile in enumerate((4, 1, 4, 1)):
                g.grid(
                    lambda u, t, j=j: f(
                        tau * u,
                        1.694
                        - 0.066 * (max(0, cos(tau * u)) ** 6)
                        - (j + t) * (0.03 if j == 0 else 0.013)
                        - 0.016 * (j > 0),
                        0.007 + j * 0.002,
                    ),
                    88,
                    4,
                    tile,
                )
            for side in [-1, 1]:
                g.tube(
                    lambda t, side=side: f(side * (0.39 + 0.19 * t), mix(1.592, 1.327, t), 0.004), 0.004, 4
                )
        elif key == "Maid":
            g.grid(
                lambda u, t: f(
                    (u - 0.5) * (0.90 - 0.35 * t), mix(1.606 + 0.014 * cos(tau * u), 1.306, t), 0.009
                ),
                24,
                24,
                1,
            )
            for s in [-1, 1]:

                def strap(u, t, s=s):
                    return f(
                        s * mix(0.35 + 0.31 * u, 0.219 + 0.068 * u, t),
                        mix(1.681 + 0.008 * sin(10 * tau * u), 1.318, t),
                        0.012 + 0.013 * u * cos(52 * t),
                    )

                g.grid(strap, 7, 47, 12, reverse=s < 0)
            fabric_bow(g, f(0, 1.662, 0.017), 0.042, 7, 0.059)
        elif key == "Blouse":
            for i in range(-4, 5):
                a = i * 0.105
                g.tube(
                    lambda t, a=a: f(a * (1 - 0.28 * t), mix(1.66, 1.36 + 0.065 * abs(a), t), 0.003),
                    0.0027,
                    1,
                )
            fabric_bow(g, f(0, 1.666, 0.023), 0.047, 7, 0.156)
        if key != "Maid":
            for z in np.linspace(1.582, 1.365, 7):
                gem(g, f(0, z, 0.01), 0.007, 2 if key == "Walk" else 12)
            gem(g, f(0, 1.676, 0.02), 0.015, 2)
    if key != "Blouse":
        stripe(g, f, 1.357, 1.29, 9, 0.014)
        stripe(g, f, 1.317, 1.308, 3 if ball else 9, 0.018)
        if key == "Walk":
            gem(g, f(0, 1.321, 0.023), (0.029, 0.009, 0.017), 5)


def frog(g, f, z, angle, width=0.105):
    for side in (-1, 1):
        g.tube(lambda t, side=side: f(angle + side * width * t, z, 0.012), 0.0038, 4, steps=6)
        g.gem(f(angle + side * width, z, 0.012), A([0.005, 0.005, 0.005]), 4)
    gem(g, f(angle, z, 0.017), 0.0074, 2)


def orient(g, key, f):
    labor = key == "Labour"
    end = {"Magua": 1.109, "Han": 1.061, "Manchu": 1.248, "Labour": 1.117}.get(key, 1.256)

    def body(u, t):
        a = tau * u
        opening = 0.081 * max(0, cos(a)) ** 5 if key in japan else 0
        return f(a, mix(1.701 - opening, end, t))

    g.grid(body, 80, 34, 8 if key == "Haori" else 0)

    def neck(a, z, pad=0):
        r = 0.079 + 0.011 * ease((1.714 - z) / 0.025) + pad
        return A([r * sin(a), 0.05 - r * cos(a), z])

    if key not in japan:
        stripe(g, neck, 1.733, 1.688, 0)
        stripe(g, neck, 1.735, 1.728, 1 if key == "Magua" else 4, 0.006)
    if key in japan:
        formal = key == "Hakama"
        for side in (-1, 1):

            def cross(u, t, side=side):
                return f(
                    side * mix(1.03, -0.37, t) + (0.5 - u) * 0.315, mix(1.702, 1.435, t), 0.009 + 0.003 * side
                )

            g.grid(cross, 7, 26, 8 if not formal else 4)
            g.grid(lambda u, t: cross(1 + 0.27 * u, t) + [0, -0.003, 0], 3, 25, 1)
        stripe(g, f, 1.335, 1.255, 9, 0.014)
        for h in (1.272, 1.309):
            stripe(g, f, h, h - 0.005, 3, 0.016)
        g.tube(
            lambda t: f(0.93 * (t - 0.5), 1.43 + 0.025 * (2 * t - 1) ** 2, 0.035), 0.006, 1 if formal else 7
        )
        for i in range(11):
            a = i * 0.57
            gem(
                g,
                f(0, 1.431, 0.045) + [0.014 * sin(a), 0.01 * cos(a), 0.012 * cos(3 * a)],
                0.014,
                1 if formal else 7,
            )
    elif key in ("Han", "Manchu"):

        def line(t):
            return -0.016 - 1.07 * ease(t * 2.55)

        def trim(u, t):
            return f(line(t) + (0.5 - u) * 0.215, mix(1.703, end, t), 0.005)

        g.grid(trim, 8, 48, 4)
        for u in (0, 1):
            g.tube(lambda t, u=u: trim(u, t), 0.003, 5)
        for t in (0.07, 0.25, 0.46, 0.71, 0.93):
            frog(g, f, mix(1.703, end, t), line(t), 0.128)
        if key == "Han":
            stripe(g, f, 1.149, 1.058, 4)
            for j in range(14):
                stripe(g, f, 1.14, 1.069, 12, 0.009, sweep=pi / 14, center=j * tau / 14, cols=8)
            stripe(g, f, 1.065, 1.058, 5, 0.011)
    else:
        stripe(g, f, 1.702, end, 4, 0.004, sweep=0.052, cols=3)
        for z in np.linspace(1.684, 1.178, 6):
            frog(g, f, z, 0, 0.205)
        stripe(g, f, end + 0.014, end - 0.003, 4, 0.004)
        if labor:
            stripe(g, f, 1.273, 1.223, 9, 0.013)


def dock(g, f):
    g.grid(lambda u, t: f(tau * u, mix(1.705, 1.245, t)), 72, 34, 0)
    stripe(g, f, 1.649, 1.268, 1, sweep=0.05, cols=4)
    for z in np.arange(1.35, 1.65, 0.062):
        gem(g, f(0, z, 0.01), 0.007, 4)
    for s in (-1, 1):

        def strap(u, t, s=s):
            a = s * (0.64 + 0.17 * (u - 0.5) + 0.113 * sin(t * pi))
            return f(a, mix(1.672, 1.262, t), 0.013)

        g.grid(strap, 6, 36, 3, reverse=s < 0)
        g.grid(
            lambda u, t, s=s: f(
                s * mix(1.66 + 0.159 * u, pi - 0.16 + 0.15 * u, t), mix(1.673, 1.287, t), 0.012
            ),
            6,
            28,
            3,
        )
        for j in (0.648, 0.703):
            g.tube(lambda t, j=j: strap(t, j) + [0, -0.004, 0], 0.004, 2, steps=7)
        gem(g, strap(0.5, 0.977) + [0, -0.006, 0], 0.009, 2)
    stripe(g, f, 1.286, 1.238, 9, 0.012)
    fabric_bow(g, f(0, 1.64, 0.036), 0.043, 7, 0.135)
    g.grid(lambda u, t: f(tau * u, mix(1.713, 1.673 - 0.02 * cos(tau * u) ** 6, t), 0.014), 60, 7, 7)


def skirt(g, key, male, f):
    hem = {
        "Ball": 0.121,
        "Walk": 0.154,
        "Haori": 0.196,
        "Hakama": 0.202,
        "Magua": 0.198,
        "Manchu": 0.185,
    }.get(key, 0.18)
    west = key not in east + japan

    def ring(a, z, western=False, pad=0):
        t = np.clip((1.308 - z) / (1.308 - hem), 0, 1)
        w, d = {
            "Walk": (0.465, 0.374),
            "Ball": (0.537, 0.461),
            "Blouse": (0.365, 0.287),
            "Maid": (0.362, 0.269),
            "Hakama": (0.355, 0.249),
            "Han": (0.371, 0.267),
        }.get(key, (0.299, 0.189))
        flare = ease((t - 0.084) / 1.06) ** (1.24 if key == "Blouse" else 0.8)
        z0 = [0.12, 0.53, 0.84, 1.026, 1.14, 1.234, 1.313]
        x = np.interp(
            z,
            z0,
            [0.309, 0.272, 0.256, 0.234, 0.221, 0.188, 0.149]
            if not male
            else [0.309, 0.271, 0.259, 0.237, 0.222, 0.211, 0.194],
        )
        y = np.interp(
            z,
            z0,
            [0.19, 0.173, 0.181, 0.196, 0.183, 0.149, 0.123]
            if not male
            else [0.19, 0.174, 0.177, 0.183, 0.175, 0.157, 0.149],
        )
        wave = (
            (0.006 if not west else 0.018)
            * cos(14 * a + 0.31 * sin(6 * a) + 0.41 * z)
            * ease((t - 0.02) / 0.59)
        )
        if key in ("Hakama", "Han"):
            wave = (
                0.017
                * (1 - abs(((a / pi * (16 if key == "Hakama" else 32)) % 2) - 1) * 2)
                * ease((t + 0.045) / 0.22)
            )
            if key == "Han":
                wave *= ease((1.12 - z) / 0.17)
                wave *= ease((abs(sin(a)) - 0.32) / 0.14)
        if key in ("Han", "Magua"):
            # The skirt pleats start beneath the hem of the jacket.
            hide = ease((z - (1.048 if key == "Han" else 1.091)) / 0.069)
            x -= (0.039 if key == "Han" else 0.033) * hide
            y -= (0.038 if key == "Han" else 0.031) * hide
        r = pad + wave
        train = 0.102 * flare * max(0, -cos(a)) ** 3 if key in ("Ball", "Walk") else 0
        return A(
            [
                (x + (w - 0.301) * flare + r) * sin(a),
                0.019 - (y + (d - 0.19) * flare + r) * cos(a) + train,
                z - 0.43 * train,
            ]
        )

    start = len(g.p)
    upper = 1.308 if key not in japan else 1.275
    if key == "Blouse":
        stripe(g, f, 1.364, 1.286, 9, 0.017)
        stripe(g, f, 1.322, 1.309, 4, 0.019)
        gem(g, f(0, 1.329, 0.026), (0.031, 0.01, 0.018), 5)
    tile = 8
    for j in range(8):
        g.grid(lambda u, t, j=j: ring((u + j - 0.5) * pi / 4, mix(upper, hem, t)), 16, 34, tile, "skirt")

    def edge(top, low, num, pad=0.005):
        stripe(g, lambda a, z, p: ring(a, z, pad=p), top, low, num, pad, "skirt", cols=128)

    edge(hem + 0.016, hem, 4 if key in ("Manchu", "Han", "Walk") else tile)
    if key in ("Manchu", "Han", "Ball"):
        for j in range(16):
            g.grid(
                lambda u, t, j=j: ring((j + u) * tau / 16, mix(hem + 0.124, hem + 0.022, t), pad=0.012),
                10,
                5,
                12,
                "skirt",
            )
        for h in (hem + 0.13, hem + 0.018):
            edge(h + 0.006, h, 5, 0.009)
    if key == "Han":
        for a in (0, pi):
            for w, k, pad in ((0.386, 4, 0.008), (0.355, 5, 0.011), (0.331, 8, 0.014)):
                stripe(g, lambda a, z, p: ring(a, z, pad=p), 1.101, hem, k, pad, "skirt", w, a, 30)
            stripe(g, lambda a, z, p: ring(a, z, pad=p), hem + 0.024, hem, 5, 0.021, "skirt", 0.386, a, 26)
            for j in range(3):
                stripe(
                    g,
                    lambda a, z, p: ring(a, z, pad=p),
                    0.979 - 0.234 * j,
                    0.757 - 0.234 * j,
                    13,
                    0.018,
                    "skirt",
                    0.278,
                    a,
                    20,
                )
    if key == "Manchu":
        # Embroider the skirt as small independent front and rear motifs.
        for a in [0, pi]:
            for i in range(2):
                stripe(
                    g,
                    lambda a, z, p: ring(a, z, pad=p),
                    0.91 - 0.302 * i,
                    0.725 - 0.302 * i,
                    13,
                    0.006,
                    "skirt",
                    0.238,
                    a + 0.24 * (-1) ** i,
                    12,
                )
        for a in (-1.086, pi * 0.5, -pi * 0.5):
            stripe(
                g,
                lambda a, z, p: ring(a, z, pad=p),
                1.26 if a == -1.086 else 0.83,
                hem,
                4,
                0.011,
                "skirt",
                0.064,
                a,
                5,
            )
            g.tube(
                lambda t, a=a: ring(a - 0.063, mix(1.26 if a == -1.086 else 0.83, hem, t), pad=0.014),
                0.003,
                5,
                "skirt",
            )
    if key in ("Walk", "Blouse", "Maid"):
        for offset in (0.09, 0.113, 0.143):
            edge(hem + offset + 0.009, hem + offset, 4 if key != "Maid" else 0, 0.006)
    if key == "Maid":

        def apron(u, t):
            return ring(
                (u - 0.5) * (1.92 + 0.21 * cos(t * pi)),
                mix(1.318, 0.346 + 0.068 * abs(2 * u - 1) ** 5, t),
                pad=0.019,
            )

        g.grid(apron, 55, 38, 1, "skirt")
        g.grid(lambda u, t: apron(u, 0.933 + 0.045 * t) + [0, -0.004, 0], 55, 4, 12, "skirt")
        for s in [-1, 1]:
            g.grid(
                lambda u, t, s=s: ring(
                    pi + s * (0.175 + t * 0.31 + 0.21 * u), mix(1.322, 0.849 + 0.05 * u, t), pad=0.034
                ),
                8,
                15,
                1,
                "skirt",
            )
            gem(g, [s * 0.058, 0.186, 1.322], (0.069, 0.041, 0.054), 1)
    if key == "Magua":
        g.tube(lambda t: ring(-0.46, mix(1.115, hem, t), pad=0.005), 0.0038, 4, "skirt")
        edge(hem + 0.019, hem, 4, 0.006)
    if key == "Ball":
        for j in range(10):

            def festoon(u, t, j=j):
                return ring(
                    (u + j) * tau / 10,
                    0.61 + 0.13 * cos(tau * u) - 0.097 * t,
                    pad=0.014 + 0.014 * t * cos(12 * tau * u),
                )

            g.grid(festoon, 36, 8, 12, "skirt")
            center = ring(j * tau / 10, 0.729, pad=0.021)
            tangent = A([cos(j * tau / 10), sin(j * tau / 10), 0])
            for a in np.arange(5) * tau / 5:
                gem(g, center + 0.017 * (tangent * cos(a) + A([0, 0, sin(a)])), 0.014, 6, "skirt")
            gem(g, center + A([sin(j * tau / 10), -cos(j * tau / 10), 0]) * 0.012, 0.01, 2, "skirt")
    if key in japan:

        def coat(a, z, pad=0):
            k = ease((1.357 - z) / 0.141)
            return mix(f(a, z), ring(a, z), k) + A([sin(a), -cos(a), 0]) * (0.024 + pad)

        for s in (-1, 1):

            def jacket(u, t, s=s):
                return coat(s * mix(0.339 + 0.17 * (1 - t), pi, u), mix(1.691, 0.858, t))

            g.grid(jacket, 44, 34, 0, reverse=s < 0)
            g.grid(lambda u, t: jacket(u * 0.084, t) + [0, -0.005, 0], 7, 35, 4)
            if key == "Hakama":
                for angle in (0.79, pi) if s == 1 else (0.79,):
                    for a in np.arange(5) * tau / 5:
                        gem(
                            g,
                            coat(s * angle, 1.566, 0.008)
                            + [0.01 * cos(a) * cos(angle), 0.01 * cos(a) * s * sin(angle), 0.01 * sin(a)],
                            0.006,
                            1,
                        )
            g.tube(lambda t, s=s: coat(s * (0.339 + 0.17 * (1 - t)), mix(1.691, 0.857, t), 0.006), 0.0035, 4)
        if key == "Haori":
            g.tube(lambda t: ring(-0.236, mix(1.265, hem, t), pad=0.006), 0.004, 4, "skirt")
        else:
            for h in [1.271, 1.247, 1.223]:
                edge(h + 0.016, h, 4, 0.024)
            gem(g, ring(0, 1.244, pad=0.039), (0.043, 0.018, 0.03), 4)
    return start, ring, hem


def outfit(name, key, male, tex):
    g = Garment()
    f = shell(key, male)
    if name != "GoredSkirt":
        if key == "Dock":
            dock(g, f)
        elif key in east + japan:
            orient(g, key, f)
        else:
            western(g, key, f)
        cuffs(g, key, male)
        if key in japan:
            kimono.sleeves(g, name, False)
            if key == "Hakama":
                for side in (-1, 1):
                    center = shape_arm(side, 0.113, -pi * 0.5, 0.108)
                    for a in np.arange(5) * tau / 5:
                        gem(g, center + [0.011 * cos(a), 0, 0.011 * sin(a)], 0.006, 1, "arm")
            # The under-kimono cuff stays on the forearm inside the open haori sleeve.
            for side in [-1, 1]:
                g.grid(
                    lambda u, t, side=side: shape_arm(side, 0.271 + 0.246 * t, tau * u, 0.073 - 0.014 * t),
                    32,
                    19,
                    0,
                    "arm",
                    reverse=side < 0,
                )
                g.grid(
                    lambda u, t, side=side: shape_arm(side, 0.51 + 0.016 * t, tau * u, 0.061),
                    32,
                    3,
                    1,
                    "arm",
                    reverse=side < 0,
                )
    full = key not in work and name != "TuckedLawn"
    if full:
        start, guide, hem = skirt(g, key, male, f)
    if key in ("Walk", "Ball", "Blouse", "Maid"):
        fit_waist(g, 1.328, 0.082 if key in ("Walk", "Ball") else 0.044)
    obj = save(g, name, tex)
    if full:
        bind_skirt(obj, list(range(start, len(g.p))), False, guide, hem_z=hem, top_z=1.208)
    return obj


def trousers(name, male, tex, reshape=None):
    # Reuse the tailored knee block. Undo the reference DNA matrices exactly once.
    sex = "Male" if male else "Female"
    block = bpy.data.objects[sex + " Civilian LoungeTrousers"]
    m = block.data
    src = json.loads(bpy.data.texts["TownBinding"].as_string())
    names = {b["hash"]: b["name"] for b in src["umaBones"]}
    poses = json.loads(bpy.data.texts[sex + " neutral matrices"].as_string())
    transforms = {
        names[h]: A(p["matrix"]).reshape(4, 4)
        for h, p in zip(src["boneNameHashes"], poses)
        if p and h in names
    }
    m.calc_loop_triangles()
    g = Garment()
    for v in m.vertices:
        w = {block.vertex_groups[u.group].name: u.weight for u in v.groups}
        x, y, z = v.co
        if reshape:
            x, y, z = reshape(x, y, z)
        elif name.startswith("Hemp"):
            fullness = 0.20 * ease((0.90 - z) / 0.32) * ease((z - 0.092) / 0.19)
            x += (
                x - np.sign(x) * np.interp(z, [0.1, 0.46, 0.63, 0.9], [0.216, 0.194, 0.15, 0.118])
            ) * fullness
            y += (y - 0.025) * fullness
        M = sum(transforms[b] * k for b, k in w.items()) / sum(w.values())
        u, vv, zz, _ = np.linalg.solve(M, A([-x, z, -y, 1]))
        g.p.append(A([-u, vv, zz]))
        g.weights.append(w)
        g.uv.append(atlas_uv(8, 0.5 + x * (1.25 if reshape else 1.6), z * 0.74))
    g.f = [t.vertices[:] for t in m.loop_triangles]
    return save(g, name, tex)


def hat(g, name):
    def brim(a, r, z):
        return A(
            [
                r * sin(a),
                0.032 - r * 1.036 * cos(a),
                z + 0.012 * cos(a) + (0.16 * r * sin(a) if name == "PlumeBonnet" else 0),
            ]
        )

    if name in ("PlumeBonnet", "StrawBoater", "TweedCap"):
        flat = name == "TweedCap"
        plume = name == "PlumeBonnet"
        col = 4 if plume else 8 if flat else 2
        z = 1.954 if flat else 2.004
        radius = 0.136 if flat else 0.151
        if flat:
            g.grid(
                lambda u, t: brim((u - 0.5) * 2.85, 0.111 + 0.104 * sin(u * pi) * t, z - 0.028 * t),
                48,
                7,
                col,
            )
            g.grid(
                lambda u, t: brim(
                    tau * u,
                    0.139 * cos(pi * 0.499 * t) + 0.039 * sin(t * pi),
                    z + 0.104 * sin(pi * 0.5 * t) - 0.023 * cos(tau * u) * sin(t * pi),
                ),
                56,
                18,
                col,
            )
        else:
            w = 0.225 if plume else 0.206
            g.grid(
                lambda u, t: brim(
                    tau * u, mix(0.128, w, t), z + 0.01 * t * t + 0.006 * cos(tau * u * 3) * t * plume
                ),
                80,
                8,
                col,
            )
            g.grid(lambda u, t: brim(tau * u, mix(radius, 0.123, t), z + 0.075 * t), 56, 8, col)
            g.grid(lambda u, t: brim(tau * u, mix(0.124, 0.0001, t), z + 0.075 + 0.008 * t), 56, 4, col)
            g.tube(
                lambda t: brim(tau * t, w, z + 0.01 + 0.006 * cos(tau * t * 3) * plume), 0.004, 7, steps=72
            )
        g.grid(lambda u, t: brim(tau * u, radius + 0.01 - 0.006 * t, z + 0.031 * t), 60, 5, 4 if flat else 7)
        if plume:
            for j in range(3):
                flower(
                    g,
                    [-0.131 + j * 0.04, -0.079 - j * 0.026, 2.027 + j * 0.016],
                    0.039,
                    6 if j != 1 else 12,
                    True,
                )
            for j in range(3):

                def feather(u, t, j=j):
                    return A(
                        [
                            -0.116 + 0.038 * j - t * (0.113 - 0.052 * j) + 0.029 * sin(pi * t) * (2 * u - 1),
                            -0.068 + 0.121 * t + 0.004 * sin(t * 101),
                            2.042 + (0.181 - j * 0.024) * sin(t * 2.04) + 0.015 * abs(2 * u - 1),
                        ]
                    )

                g.grid(feather, 7, 40, 1 if j == 1 else 0)
                g.tube(lambda t: feather(0.5, t) + [0, -0.005, 0], 0.002, 2)
    elif name == "ServiceCap":
        g.grid(
            lambda u, t: (
                brim(
                    tau * u,
                    0.144 * cos(1.569 * t) + 0.006 * sin(17 * tau * u),
                    1.999 + 0.114 * sin(t * 1.569),
                )
                + [0, 0.059, 0]
            ),
            62,
            15,
            1,
        )
        g.grid(
            lambda u, t: (
                brim(tau * u, 0.142 + 0.019 * t + 0.01 * t * cos(32 * tau * u), 2.021 - 0.057 * t)
                + [0, 0.059, 0]
            ),
            144,
            7,
            12,
        )
    elif name == "PearlComb":
        for j in range(25):
            a = (j - 12) * 0.076
            pos = brim(a, 0.156, 1.945 + 0.031 * cos(a))
            gem(g, pos, 0.008, 1)
            if j % 3 == 0:
                length = 0.044 * cos(a) ** 4 + 0.009
                g.tube(lambda t, length=length, pos=pos: pos + [0, 0.026 * t, length * t], 0.003, 5, steps=6)
                gem(g, pos + [0, 0.026, length], 0.011, 6 if j == 12 else 1)
    elif name in ("KnottedCloth", "MelonCap"):
        wrap = name == "KnottedCloth"
        g.grid(
            lambda u, t: brim(tau * u, 0.137 * cos(t * 1.568), 1.93 + 0.107 * sin(t * 1.568)),
            60,
            14,
            3 if wrap else 4,
        )
        g.grid(
            lambda u, t: brim(
                tau * u,
                0.142 + 0.003 * cos(t * 12),
                1.925 + 0.043 * t + 0.01 * wrap * sin(2 * tau * u + 2 * t),
            ),
            72,
            10,
            0 if wrap else 10,
        )
        if wrap:
            gem(g, [0.106, 0.14, 1.942], 0.036, 3)
            for j in [-1, 1]:
                g.grid(
                    lambda u, t, j=j: A(
                        [
                            0.105 + 0.043 * j * t + 0.045 * (u - 0.5),
                            0.155 + 0.06 * t,
                            1.943 - (0.156 + j * 0.04) * t,
                        ]
                    ),
                    6,
                    14,
                    3,
                )
        else:
            for j in range(6):
                g.tube(
                    lambda t, j=j: brim(j * tau / 6, 0.138 * cos(t * 1.568), 1.931 + 0.108 * sin(t * 1.568)),
                    0.0017,
                    3,
                )
            gem(g, [0, 0.032, 2.047], 0.016, 6)
            gem(g, brim(0, 0.145, 1.947), (0.011, 0.006, 0.014), 2)
    elif name == "JadeHairpin":
        g.tube(lambda t: A([-0.205 + 0.407 * t, 0.105, 2.017 + 0.018 * t]), 0.005, 5)
        for s in (-1, 1):
            flower(g, [s * 0.107, 0.018, 1.984], 0.042, 6 if s < 0 else 7, True)
            gem(g, [s * 0.189, 0.105, 2.024], 0.012, 7)
            for j in range(5):
                gem(g, [s * 0.173, 0.105, 2.017 - 0.017 * j], 0.006, 2)
    elif name == "WingedHeaddress":
        for s in (-1, 1):

            def wing(u, t, s=s):
                a = tau * u
                h = 0.108 + 0.018 * t
                return A(
                    [
                        s * 0.265 * t,
                        0.068 - 0.052 * cos(a) * (1 - 0.27 * t),
                        2.037 + 0.058 * t**2 + h * 0.59 * sin(a),
                    ]
                )

            g.grid(wing, 28, 19, 15)
            g.grid(lambda u, t, s=s: mix(wing(u, 1), A([s * 0.266, 0.068, 2.095]), t), 28, 2, 15)
            flower(g, [0.144 * s, 0.005, 2.067], 0.049, 1, True)
            flower(g, [0.205 * s, 0.012, 2.083], 0.024, 7)
            for k in range(3):
                p = A([s * (0.212 + 0.012 * k), 0.037, 2.054])
                g.tube(lambda t, p=p: p + [0, 0, -t * 0.151], 0.002, 5, steps=7)
                gem(g, p + [0, 0, -0.14], 0.007, 2)
                gem(g, p + [0, 0, -0.184], (0.007, 0.006, 0.049), 6)
        flower(g, [0, -0.011, 2.07], 0.076, 6, True)
        flower(g, [0.074, -0.018, 2.057], 0.031, 2)


def hairstyle(g, name):
    queue = name == "BraidedQueue"
    bun = name == "CloudBun"
    a = 15 if queue or bun else 11

    def cap(u, t):
        az = u * tau
        theta = np.interp(
            min(az, tau - az),
            [0, 0.65, 1.17, 1.52, 2.22, pi],
            [1.09, 1.16, 1.74, 1.51, 2.34, 2.66] if not queue else [0.525, 0.672, 1.162, 1.397, 2.221, 2.547],
        )
        v = mix(0.001, theta, t)
        return A([0.128 * sin(v) * sin(az), 0.039 - 0.146 * sin(v) * cos(az), 1.877 + 0.14 * cos(v)])

    g.grid(cap, 76, 22, a)
    if not queue:
        gem(g, [0, -0.052, 1.968], (0.082, 0.071, 0.068), a)
    if queue:
        for k in range(3):

            def braid(t, k=k):
                v = k * tau / 3 + t * 83
                return A(
                    [
                        0.026 * sin(t * 5) + 0.011 * cos(v) * (1 - 0.6 * t),
                        0.175 + 0.054 * sin(t * pi * 0.75) + 0.01 * sin(v),
                        1.843 - 0.693 * t,
                    ]
                )

            g.tube(braid, 0.011, 11 if k == 2 else 15, steps=113)
        gem(g, braid(1), (0.018, 0.017, 0.026), 7)
        gem(g, braid(1) + [0, 0, -0.059], (0.021, 0.018, 0.055), 15)
    else:
        for s in (-1, 1):
            for j in range(5):

                def curl(t, s=s, j=j):
                    return A(
                        [
                            s * (0.102 - 0.073 * (1 - t) ** 3 + 0.016 * sin(pi * t) + 0.002 * j),
                            -0.017 - 0.085 * (1 - t) ** 2 + 0.015 * sin(t * 9 + j * 0.35) + 0.009 * j,
                            1.991 - 0.134 * t - 0.006 * j + 0.018 * sin(4 * t),
                        ]
                    )

                g.tube(curl, 0.013, a if j % 2 else 15, steps=21, sides=8)
            for i in range(8):

                def roll(t, i=i, s=s):
                    ang = 0.043 * i + 1.58 * t + 0.054 * sin(pi * t)
                    el = 1.103 - 0.075 * i + 0.257 * t - 0.148 * sin(pi * t)
                    r = 0.158 + 0.01 * sin(pi * t)
                    return A(
                        [
                            s * 0.91 * r * sin(ang) * sin(el),
                            0.035 - r * cos(ang) * sin(el),
                            1.879 + 0.14 * cos(el) - 0.025 * t * t,
                        ]
                    )

                g.tube(roll, 0.014 if bun else 0.02, a if i % 3 else 14, steps=24, sides=8)
            gem(g, [s * 0.098, 0.104, 1.935], (0.048, 0.096, 0.095), a)
            g.tube(
                lambda t, s=s: A(
                    [s * (0.118 + 0.006 * sin(8 * t)), 0.001 + 0.009 * sin(t * 5), 1.931 - 0.103 * t]
                ),
                0.006,
                a,
            )
        pos = A([0, 0.158, 1.963 if bun else 1.888])
        gem(g, pos, (0.094, 0.089, 0.086), a)
        for j in range(6):
            g.tube(
                lambda t, j=j: (
                    pos
                    + [0.083 * cos(tau * t), 0.082 * sin(tau * t), -0.045 + 0.016 * j + 0.015 * sin(t * tau)]
                ),
                0.014,
                a,
                steps=35,
            )
        if bun:
            gem(g, [0, 0.092, 2.021], (0.081, 0.094, 0.054), 15)


def headpiece(name, kind, anime, tex, design=None):
    g = Garment()
    if design:
        design(g, name)
    elif kind == "Hair":
        hairstyle(g, name)
    else:
        hat(g, name)
    if not anime:
        # The human skull is narrower than the illustrated head. Leave room for the ears.
        scale = [0.78, 0.866, 0.858] if name != "BraidedQueue" else [0.78, 0.878, 0.903]
        if name in ("TweedCap", "MelonCap", "KnottedCloth", "TasselFez", "HorsehairGat", "BambooSalakot", "SaffronPagri"):
            scale = [0.861, 0.955, 0.97]
        g.p = [
            (p - [0, 0.039, 1.878]) * scale + [0, 0.039, 1.878]
            if name != "BraidedQueue"
            else mix(p, (p - [0, 0.039, 1.878]) * scale + [0, 0.039, 1.878], ease((p[2] - 1.666) / 0.146))
            for p in g.p
        ]
    if anime:
        g.p = [(p - [0, 0.039, 1.878]) * [1.178, 1.132, 1.182] + [0, 0.042, 1.886] for p in g.p]
    g.weights = [{"Head": 1.0}] * len(g.p)
    obj = save(g, name + ("Anime" if anime else ""), tex)
    if anime:
        hair.bind(obj)
    if name == "BraidedQueue":
        for v in obj.data.vertices:
            if v.co.z > 1.726:
                continue
            for group in list(v.groups):
                obj.vertex_groups[group.group].remove([v.index])
            for bone, w in kimono.weights(v.co, "body").items():
                if w > 0:
                    (obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)).add(
                        [v.index], w, "REPLACE"
                    )
    return obj


def gloves(name, tex):
    from build_uniform_fantasy import skin_patch

    g = Garment()

    def along(p):
        return (abs(p[:, 0]) - 0.175) * 0.71 + (1.621 - p[:, 2]) * 0.704

    for side in [-1, 1]:
        skin_patch(
            g, along, 0.221, 1.15, lambda p, side=side: (side * p[:, 0] > 0.235) & (p[:, 2] > 0.87), 1, 0.0034
        )
        skin_patch(
            g,
            along,
            0.219,
            0.241,
            lambda p, side=side: (side * p[:, 0] > 0.235) & (p[:, 2] > 0.87),
            12,
            0.0056,
        )
    return save(g, name, tex)


def shoes(name, tex):
    g = Garment()
    pedestal = name == "PedestalShoes"
    slippers = name == "SilkSlippers"
    for s in (-1, 1):
        start = len(g.p)

        def boot(a, z, pad=0, s=s):
            h = [0.005, 0.034, 0.058, 0.083, 0.109, 0.14]
            r = np.interp(z, h, [0.061, 0.062, 0.063, 0.053, 0.048, 0.045]) + pad
            front = np.interp(z, h, [-0.185, -0.185, -0.168, -0.089, -0.025, -0.005])
            y = mix(front, 0.113, (1 - cos(a)) * 0.5) - pad * cos(a)
            q = A([s * (0.217 - 0.25 * (y - 0.037) + r * sin(a)), y, z])
            if z > 0.113:
                return mix(
                    q,
                    leg_ring(s, a, max(0.133, z), 0.006 + pad)[0] - [0, 0, max(0, 0.133 - z)],
                    ease((z - 0.113) / 0.02),
                )
            return q

        for z0, z1, k, pad in [
            (0.251, 0.036, 1 if not slippers else 12, 0),
            (0.108, 0.022, 6 if pedestal else 3 if slippers else 10, 0.005),
            (0.027, 0.01, 1 if not slippers else 5, 0.008),
            (0.014, 0.002, 10, 0.009),
        ]:
            g.grid(
                lambda u, t, z0=z0, z1=z1, pad=pad: boot(tau * u, mix(z0, z1, t), pad),
                36,
                17 if z0 > 0.11 else 8,
                k,
                reverse=s < 0,
            )
        g.grid(
            lambda u, t, s=s: mix(boot(tau * u, 0.003, 0.009), A([s * 0.215, -0.017, 0.003]), t), 36, 2, 10
        )
        if pedestal:
            # Lift the embroidered vamp above the flared central wooden platform.
            for q in g.p[start:]:
                q[2] += 0.074 * ease((0.185 - q[2]) / 0.096)

            def base(u, t, s=s):
                a = tau * u
                r = 1 - 0.295 * sin(t * pi)
                return A([s * (0.218 + 0.046 * sin(a) * r), 0.011 - 0.063 * cos(a) * r, 0.079 - 0.077 * t])

            g.grid(base, 28, 9, 2, reverse=s < 0)
            g.grid(lambda u, t, s=s: mix(base(u, 1), A([s * 0.218, 0.011, 0.002]), t), 28, 2, 4)
            gem(g, boot(0, 0.072, 0.012) + [0, 0, 0.073], (0.023, 0.017, 0.023), 5)
        if slippers:
            gem(g, boot(0, 0.083, 0.015), (0.029, 0.016, 0.009), 7)
        side = "Left" if s > 0 else "Right"
        for i in range(start, len(g.p)):
            x, y, z = g.p[i]
            toe = ease((0.63 * (abs(x) - 0.25) - y - 0.058) / 0.104)
            shin = ease((z - 0.088) / 0.10)
            g.weights[i] = {
                side + "Foot": (1 - toe) * (1 - shin),
                side + "ToeBase": toe,
                side + "Leg": (1 - toe) * shin,
            }
    return save(g, name, tex)


def author_collection(collection, catalog, default, builder):
    for n in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)
    binding = bpy.data.texts["UMA_SlotBinding.json"]
    with bpy.data.libraries.load(str(ROOT / "ArtSource/Wardrobe/Civilians/Tailoring.blend")) as (_, data):
        data.objects = ["Male Civilian LoungeTrousers", "Female Civilian LoungeTrousers"]
        data.texts = ["UMA_SlotBinding.json", "Male neutral matrices", "Female neutral matrices"]
    data.texts[0].name = "TownBinding"
    assert bpy.data.texts["UMA_SlotBinding.json"] == binding
    for key, (_, gender, parts, _) in catalog.items():
        tex = OUT.parent / collection / (key + ".png")
        for stem, slot, _ in parts:
            is_head = slot in ("Hair", "Helmet")
            split = gender == "M" and slot in ("Legs", "Chest")
            for variant in range(2 if slot == "Hair" or split else 1):
                male = split and variant == 0
                name = stem + ("Male" if male else "Female" if split else "")
                if builder:
                    obj = builder(name, slot, variant, key, male, tex)
                elif is_head:
                    obj = headpiece(name, slot, variant, tex)
                elif slot == "Hands":
                    obj = gloves(name, tex)
                elif slot == "Feet":
                    if name == "BlackZori":
                        obj = kimono.sandals(tex, height=0.26, name=name, thong=10)
                    else:
                        obj = shoes(name, tex)
                elif slot == "Legs" and split:
                    obj = trousers(name, male, tex)
                else:
                    obj = outfit(name, key, male, tex)
                assert obj.name == name + ("Anime" if variant and is_head else ""), obj.name
                assert all(v.groups for v in obj.data.vertices)
                print("Authored", obj.name, len(obj.data.polygons), flush=True)
                label = key + (" Alternate" if variant else "")
                coll = bpy.data.collections.get(label)
                if not coll:
                    coll = bpy.data.collections.new(label)
                    bpy.context.scene.collection.children.link(coll)
                    coll.hide_render = coll.hide_viewport = label != default
                for c in list(obj.users_collection):
                    c.objects.unlink(obj)
                coll.objects.link(obj)
                obj["TownFabric"] = key
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(ROOT / "ArtSource/Wardrobe/Civilians" / (collection + ".blend")), compress=True
    )


if __name__ == "__main__":
    author_collection("Society", looks, "Walk", None)
