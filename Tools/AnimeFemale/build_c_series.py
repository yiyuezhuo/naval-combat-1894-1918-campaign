"""Rebuild the four C-series wardrobes on the editable Anime Female fitting rig."""

import json
import sys
from pathlib import Path
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_healers import (
    Garment,
    HealerHair,
    body,
    bod,
    shape_arm,
    half_shell,
    fit_waist,
    bind_skirt,
    lace_boots,
    fit_boot_shafts,
    save,
    hair,
    hose,
    jewel,
    weights,
    atlas_uv,
    ASSETS,
)
from build_period import fabric_bow
from build_roc_elaina import pumps

A = np.array
sin, cos, pi = np.sin, np.cos, np.pi
tau = pi * 2
waist = 1.315


def mix(a, b, t):
    return a + (b - a) * t


def ease(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


def piping(g, fn, r, tile, zone="body", steps=24):
    g.tube(fn, r, tile, zone, steps=steps, sides=5)


def arms(g, i):
    for side in (-1, 1):
        start = 0.086 if i == 3 else -0.045

        def sleeve(u, t):
            a = tau * u
            d = mix(start, 0.553, t)
            rad = np.interp(
                d,
                [-0.046, 0.029, 0.101, 0.18, 0.34, 0.46, 0.553],
                [0.049, 0.088, 0.079, 0.063, 0.047, 0.049, 0.041],
            )
            if i == 2:
                rad += 0.11 * ease(t) ** 1.45
            if i == 1:
                rad += 0.010 * sin(pi * t) ** 2
            if i == 3:
                rad += 0.011 * sin(pi * t)
            return shape_arm(side, d, a, rad + 0.002 * cos(9 * a) * t)

        g.grid(sleeve, 32, 25, 2, "arm")

        def cuff(u, t):
            lo = [0.439, 0.527, 0.456, 0.521][i - 1]
            radius = [0.055, 0.149, 0.069, 0.050][i - 1]
            return shape_arm(side, mix(lo, 0.557, t), tau * u, radius + 0.002 * t)

        g.grid(cuff, 32, 7, [3, 2, 5, 0][i - 1], "arm")
        g.grid(
            lambda u, t: cuff(u, mix(0.02, 0.13, t)) + [side * 0.001, -0.001, 0.001],
            32,
            2,
            [7, 6, 3, 6][i - 1],
            "arm",
        )
        if i == 2:
            g.grid(
                lambda u, t: shape_arm(side, mix(0.516, 0.574, t), tau * u, 0.044),
                26,
                7,
                3,
                "arm",
            )
        if i in (2, 4):
            # The mantle and jacket lapels bridge the sleeve seam.
            def flap(u, t):
                a = mix(-2.25, 2.25, u)
                root = bod(side * (pi / 2 - 0.67 * a), 1.692, 0.016)
                end = shape_arm(side, 0.148 if i == 2 else 0.071, a, 0.095)
                return mix(root, end, t) + sin(pi * t) * A(
                    [side * 0.016, -0.036 * sin(a), 0.033 * max(0.1, cos(a))]
                )

            for lo, hi, tile in (
                [(0, 0.79, 3), (0.79, 0.84, 4), (0.84, 0.94, 3), (0.94, 1, 6)]
                if i == 2
                else [(0, 0.93, 0), (0.93, 1, 6)]
            ):
                start_v = len(g.p)
                g.grid(lambda u, t: flap(u, mix(lo, hi, t)), 24, 8, tile)
                for j in range(start_v, len(g.p)):
                    t = ease(mix(lo, hi, ((j - start_v) // 25) / 8))
                    b, w = weights(g.p[j], "body"), weights(g.p[j], "arm")
                    g.weights[j] = {
                        k: mix(b.get(k, 0), w.get(k, 0), t) for k in b.keys() | w.keys()
                    }
        if i == 3:

            def puff(u, t):
                return shape_arm(
                    side,
                    mix(0.064, 0.205, t),
                    tau * u,
                    0.069 + 0.034 * sin(pi * t) ** 0.72 + 0.005 * cos(tau * u * 5),
                )

            g.grid(puff, 35, 13, 3, "arm")


def dress(i, key, tex):
    g = Garment()

    def torso(a, t):
        neckline = 1.716
        if i == 3:
            neckline -= 0.105 * abs(sin(a)) ** 2.4
        z = mix(neckline, 1.295, t)
        return bod(a, z, 0.014 + 0.008 * ease((1.38 - z) / 0.09))

    half_shell(g, torso, [0, 0, 3, 1][i - 1], [0, 0, 4, 0][i - 1], rows=24)
    start = len(g.p)
    arms(g, i)
    loose = set(range(start, len(g.p)))

    def stripe(lo, hi, width, tile, pad=0.026):
        g.grid(lambda u, t: bod((u * 2 - 1) * width, mix(hi, lo, t), pad), 14, 10, tile)

    g.grid(
        lambda u, t: bod(tau * u, mix(1.671, 1.728, t), 0.011),
        40,
        6,
        [4, 3, 4, 5][i - 1],
    )
    if i >= 3:
        g.grid(lambda u, t: bod(tau * u, mix(1.715, 1.727, t), 0.014), 40, 2, 6)
    if i < 3:
        width = 0.76 if i == 1 else 0.69
        g.grid(
            lambda u, t: bod((2 * u - 1) * width, mix(1.69, 1.32, t), 0.022), 24, 16, 3
        )
        for side in (-1, 1):
            piping(g, lambda t: bod(side * width, mix(1.69, 1.32, t), 0.024), 0.005, 6)
        # One red cross on the blue robe. Two bordered crosses on the mint robe.
        for z, h in [(1.568, 0.112)] if i == 1 else [(1.561, 0.115), (1.690, 0.041)]:
            for depth, thick, tile in (
                [(0.030, 1, 7)] if i == 1 else [(0.028, 1.4, 6), (0.032, 1, 10)]
            ):
                stripe(z - h * 0.62, z + h * 0.38, 0.061 * thick, tile, depth)
                stripe(
                    z + h * 0.08 - 0.008 * thick,
                    z + h * 0.08 + 0.008 * thick,
                    0.31 * h / 0.112,
                    tile,
                    depth + 0.0015,
                )
        if i == 2:
            stripe(1.32, 1.473, 0.70, 4)
    else:
        for side in (-1, 1):
            if i == 4:
                # Two white jacket fronts wrap over the dark green underdress.
                g.grid(
                    lambda u, t: bod(
                        side * mix(0.70 - 0.57 * t, 1.8, u),
                        mix(1.665, 1.341 + 0.025 * u, t),
                        0.022,
                    ),
                    20,
                    19,
                    0,
                )
                g.grid(
                    lambda u, t: bod(
                        (u - 0.5) * 1.67, 1.399 + 0.068 * u - 0.018 * t, 0.034
                    ),
                    20,
                    3,
                    3,
                )

            def lapel(u, t):
                angular = (
                    (0.29 + 0.80 * u) * (1 - 0.77 * t) + 0.57 * t
                    if i == 4
                    else (0.06 + 0.90 * u) * (1 - 0.28 * t)
                )
                z = mix(
                    1.675 - 0.07 * u,
                    1.342 + 0.074 * u if i == 4 else 1.463 + 0.016 * u,
                    t,
                )
                return bod(side * angular, z, 0.027 + 0.005 * t)

            g.grid(lapel, 18, 15, 12 if i == 4 else 4)
            for u in (0, 1):
                piping(g, lambda t: lapel(u, t), 0.007, 6)
            piping(g, lambda u: lapel(u, 1), 0.008, 6)
            if i == 3:
                g.grid(
                    lambda u, t: bod(
                        side * (0.04 + t * 0.69 + u * 0.19), 1.675 - 0.178 * t, 0.037
                    ),
                    8,
                    16,
                    3,
                )
        jewel(g, bod(0, 1.645, 0.044), 0.033, 13)
    g.grid(
        lambda u, t: bod(tau * u, mix(1.333, 1.39, t), 0.028 + 0.002 * cos(8 * t)),
        52,
        7,
        [5, 14, 5, 14][i - 1],
    )
    if i in (3, 4):
        p = bod(0, 1.360, 0.035)
        for s in (-1, 1):
            piping(
                g,
                lambda t: p + [s * 0.032, -0.002, (2 * t - 1) * 0.022],
                0.006,
                8,
                steps=3,
            )
            piping(
                g,
                lambda t: p + [(2 * t - 1) * 0.032, -0.002, s * 0.022],
                0.006,
                8,
                steps=3,
            )
    if i in (1, 2):
        fabric_bow(
            g,
            bod(-1.05 if i == 1 else 0.95, 1.34, 0.064),
            0.108 if i == 1 else 0.093,
            5,
            0.131,
        )
    first = len(g.p)

    def ring(a, z, extra=0):
        f = ease((waist - z) / 0.47)
        rad = np.interp(
            z,
            [0.25, 0.60, 0.89, 1.12, 1.22, waist],
            [0.454, 0.377, 0.294, 0.232, 0.187, 0.150],
        )
        depth = np.interp(z, [0.25, 0.89, 1.16, waist], [0.318, 0.223, 0.166, 0.125])
        depth = mix(depth, 0.170, f * ease(cos(a)))
        fold = (0.003 + 0.013 * f) * cos((12 if i in (2, 3, 4) else 8) * a + 0.36 * f)
        return A(
            [(rad + fold + extra) * sin(a), 0.015 - (depth + fold + extra) * cos(a), z]
        )

    def skirt(fn, tile, cols=72, rows=22):
        g.grid(fn, cols, rows, tile, "skirt")

    short = [1.01, 0.918, 0.952, 0.985][i - 1]

    def inner(u, t):
        return ring(
            (2 * u - 1) * pi, mix(waist, short + 0.009 * cos(12 * tau * u), t), -0.002
        )

    skirt(inner, 1)
    if i != 2:
        skirt(
            lambda u, t: (
                inner(u, mix(0.89, 0.938, t))
                + [0.001 * sin(tau * (u - 0.5)), -0.001 * cos(tau * (u - 0.5)), 0]
            ),
            4 if i == 3 else 6,
            72,
            2,
        )
    low = [0.30, 0.895, 0.268, 0.354][i - 1]

    def outer(u, t):
        if i == 1:
            a = (2 * u - 1) * pi
            hem = 0.335 + 0.731 * ((1 + cos(a + 0.48)) * 0.5) ** 3
        else:
            edge = {2: 0.33, 3: 0.46, 4: 0.18}[i] + {2: 0.38, 3: 0.41, 4: 0.84}[
                i
            ] * ease(t / 0.7)
            a = mix(edge, tau - edge, u)
            hem = (
                low
                + 0.045 * sin(a) ** 2
                + (0.42 if i == 4 else 0.22 if i == 3 else 0.04)
                * max(0, -cos(a)) ** 1.7
                + 0.042 * max(0, cos(a))
            )
        z = mix(waist, hem, t)
        return ring(a, z, 0.009 + 0.016 * t + 0.011 * cos(7 * a + 0.6 * t) * t)

    skirt(outer, 12)
    skirt(
        lambda u, t: (
            outer(u, mix(0.967, 1, t))
            + [0.0008 * sin(tau * (u - 0.5)), -0.0008 * cos(tau * (u - 0.5)), 0]
        ),
        6 if i != 2 else 12,
        72,
        3,
    )
    if i > 1:
        for side in (0, 1):
            skirt(
                lambda u, t: (
                    outer(mix(side, 0.025 if side == 0 else 0.975, u), t)
                    + [0.0008 * (1 - 2 * side), -0.001, 0]
                ),
                6,
                4,
                24,
            )
    if i == 2:

        def stole(u, t):
            a = (2 * u - 1) * 0.28 - 0.22 * t
            return ring(a, mix(waist, 0.922 + 0.014 * cos(u * pi), t), 0.016)

        skirt(stole, 4, 18, 18)
        for side in (0, 1):
            piping(g, lambda t: stole(side, t), 0.004, 6, "skirt", 18)
    if i == 3:
        skirt(
            lambda u, t: ring(
                (2 * u - 1) * 0.51, mix(waist, 1.146 + 0.053 * abs(2 * u - 1), t), 0.019
            ),
            5,
            22,
            12,
        )
    if i in (1, 2):
        for sign in (-1, 1):

            def tail(u, t):
                a = (
                    (-1.05 if i == 1 else 0.95)
                    + sign * 0.28 * t
                    + (u - 0.5) * (0.26 - 0.085 * t)
                )
                return ring(
                    a, mix(waist, 1.015 + 0.08 * sign, t), 0.025 + 0.032 * sin(pi * t)
                )

            skirt(tail, 5, 7, 14)
    fit_waist(g, waist, 0.071, loose=loose)
    g.lining = [
        (float(j >= first and i != 2 and int(u * 4) + 4 * int((1 - v) * 4) == 12), 0)
        for j, (u, v) in enumerate(g.uv)
    ]
    obj = g.save(key + "Outfit", tex)
    bind_skirt(
        obj,
        list(range(first, len(g.p))),
        True,
        lambda a, z, _: ring(a, z),
        hem_z=min(p[2] for p in g.p[first:]),
        top_z=1.23,
    )


def coiffure(i, key, tex):
    h = HealerHair()
    h.shell()
    for j, a in enumerate(np.linspace(-1.14, 1.14, 19)):
        root = a * 0.74 + [-0.27, 0.11, -0.44, -0.34][i - 1]
        tip = (
            1.62
            + 0.14 * sin(3 * a + 0.32 * i)
            + 0.076 * cos(2.33 * j)
            + 0.34 * ease((abs(a) - 0.70) / 0.44)
        )
        path = []
        for t in np.linspace(0, 1, 13):
            b = mix(root, a, t**1.64) + (0.19 if i == 3 else 0.09) * sin(pi * t)
            p = hair.crown(b, 0.10 + tip * t) + 0.009 * A([sin(b), -cos(b), 0.34])
            path.append(
                [*p, 0.0005 + 0.019 * (1 + 0.29 * cos(1.7 * j)) * sin(pi * t) ** 0.67]
            )
        h.lock(path, normal=(sin(a), -cos(a), 0))
    for j, a in enumerate(np.linspace(1.11, tau - 1.11, 23)):
        x, y = sin(a), -cos(a)
        length = [0.786, 0.705, 0.245, 0.18][i - 1] * (1 + 0.095 * cos(j * 0.85))
        path = [
            [*hair.crown(a, b), w]
            for b, w in [(0.17, 0.003), (0.79, 0.024), (1.41, 0.032)]
        ]
        for t in np.linspace(0.022, 1, 10):
            spread = [0.302, 0.262, 0.03, 0.009][i - 1] * ease(t / 0.85)
            xx = x * (0.143 + spread + 0.034 * sin(6.8 * t + j * 0.48) * t)
            yy = 0.044 + 0.148 * y + (0.215 if i < 3 else 0.055) * ease(t / 0.78)
            if i < 3:
                xx += (-0.114 if i == 1 else -0.057) * t**1.8 + 0.031 * sin(
                    6 * t + a
                ) * t
            z = 1.907 - length * t
            w = 0.036 * (1 + 0.27 * cos(j * 2.14)) * (1 - t**4) + 0.0004
            path.append([xx, yy, z, w])
        h.lock(path, normal=(x, y, 0), thickness=0.37)
    for s in (-1, 1):
        length = [0.115, 0.395, 0.23, 0.192][i - 1]
        for j in range(2):
            a = s * (0.94 + 0.12 * j)
            path = [
                [*hair.crown(a, b), w]
                for b, w in [(0.55, 0.004), (1.16, 0.023), (1.51, 0.018)]
            ]
            for t in np.linspace(0.04, 1, 9):
                path.append(
                    [
                        s * (0.117 + 0.015 * j - 0.027 * sin(t * pi)),
                        -0.068 - 0.117 * ease((length * t - 0.13) / 0.21),
                        1.897 - length * t,
                        (0.014 if i in (1, 3, 4) else 0.020) * (1 - t**3) + 0.0003,
                    ]
                )
            h.lock(path, normal=(0.4 * s, -1, 0))
        if i >= 3:
            z0 = 1.947 if i == 3 else 1.990
            h.silhouette = True
            for j in range(11):
                a = tau * j / 11
                path = [
                    [s * 0.105, 0.073, z0, 0.012],
                    [s * 0.148, 0.087, z0 + 0.022, 0.028],
                ]
                for t in np.linspace(0.025, 1, 13):
                    x = (
                        0.166
                        + 0.030 * cos(a)
                        + (0.174 if i == 3 else 0.216) * ease(t / 0.92)
                        + 0.037 * t * sin(8 * t + 0.51 * j)
                    )
                    y = (
                        0.085
                        + 0.029 * sin(a)
                        + 0.194 * ease(t / 0.72)
                        + 0.019 * sin(7 * t + a) * t
                    )
                    z = z0 - (0.97 if i == 3 else 0.90) * (1 + 0.11 * sin(j * 1.80)) * t
                    path.append(
                        [
                            s * x,
                            y,
                            z,
                            0.033 * (1 + 0.19 * cos(j * 2.46)) * (1 - t**4) + 0.0003,
                        ]
                    )
                h.lock(path, normal=(s * 0.57, -1, 0), thickness=0.38)
            h.silhouette = False
    h.silhouette = True
    for j in range(2 if i < 3 else 1):
        path = []
        for t in np.linspace(0, 1, 13):
            q = [
                (-0.15 if i != 1 or j == 0 else 0.13) * t + 0.024 * sin(2 * pi * t),
                0.015 - 0.025 * sin(t * pi) + 0.012 * j,
                2.034
                + (0.109 if i == 1 else 0.085) * sin(pi * t)
                - (0.024 if i < 3 else 0.08) * t,
                0.006 * (1 - t) + 0.002 * sin(pi * t) + 0.0002,
            ]
            if i == 1 and j:
                q[0] = 0.059 * t + 0.036 * sin(pi * t)
                q[2] = 2.032 + 0.062 * sin(pi * t * 0.82)
            if j and i == 2:
                q[0] += 0.072 * t
            path.append(q)
        h.lock(path, normal=(0, -1, 0), thickness=0.24)
    hair.bind(h.finish(key + "Hair", ASSETS / (key + "HairColor.png")))
    if i < 3:
        return
    g = Garment()
    for s in (-1, 1):
        p = A([s * 0.143, -0.002, 1.933 if i == 3 else 1.991])
        for d in (-1, 1):

            def wing(u, t):
                w = (2 * u - 1) * (
                    0.001
                    + (0.025 if i == 4 else 0.042)
                    * (sin(pi * t) ** 1.3 if i == 4 else sin(pi * t) ** 0.85)
                )
                return p + [
                    s * ((0.142 if i == 4 else 0.116) * t - d * 0.65 * w),
                    -0.018
                    - 0.033 * sin(pi * t)
                    + 0.008 * sin(tau * t)
                    + 0.014 * cos(pi * u) * sin(pi * t),
                    d * (0.111 if i == 4 else 0.052) * t
                    + (0.026 * sin(pi * t) if i == 4 else 0.009 * cos(t * pi))
                    + w,
                ]

            g.grid(wing, 8, 18, 7)

            def end(u, t):
                w = (u - 0.5) * (0.020 + 0.045 * t)
                return p + [
                    s * (d * 0.028 * t + w),
                    0.011 + 0.034 * t + 0.014 * sin(5 * t),
                    -(0.134 if i == 3 else 0.078) * t + 0.016 * cos(pi * u) * t,
                ]

            g.grid(end, 6, 13, 7)
        g.gem(p, A([0.019, 0.016, 0.025]), 7)
    hair.bind(save(g, key + "Headwear", tex))


def footwear(i, key, tex):
    if i < 3:
        pumps(0, key, tex)
        uv = bpy.data.objects[key + "Shoes"].data.uv_layers["Atlas"].data
        for loop in uv:
            if loop.uv.y > 0.75:
                loop.uv.y -= 0.75
            else:
                loop.uv = atlas_uv(10, 0.5, 0.5)
    else:

        def trim(g, s, pt):
            def cuff(u, t):
                a = tau * u
                z = mix(0.199, 0.268, t) + 0.026 * cos(2 * a) * t
                return pt(s, a, z, 0.003 + 0.007 * t)

            g.grid(cuff, 42, 8, 6)
            g.grid(
                lambda u, t: cuff(u, 0.08 + 0.78 * t) + [s * 0.0008, -0.001, 0],
                42,
                6,
                4 if i == 3 else 12,
            )
            g.grid(
                lambda u, t: pt(s, (2 * u - 1) * 0.27, mix(0.047, 0.256, t), 0.012),
                10,
                14,
                6,
            )

        lace_boots(key + "Shoes", tex, decorate=trim, laced=False)
        fit_boot_shafts(bpy.data.objects[key + "Shoes"], body)


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    for i, row in enumerate(
        json.loads(Path(__file__).with_name("c_series.json").read_text()), 1
    ):
        key = row["key"]
        tex = ASSETS / (key + "Fabric.png")
        dress(i, key, tex)
        coiffure(i, key, tex)
        hose(1, key, tex, top=row["top"])
        footwear(i, key, tex)
        group = bpy.data.collections.new(row["name"])
        bpy.context.scene.collection.children.link(group)
        for obj in list(bpy.context.scene.objects):
            if obj.name.startswith(key):
                for parent in list(obj.users_collection):
                    parent.objects.unlink(obj)
                group.objects.link(obj)
        group.hide_viewport = group.hide_render = i != 1
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/CSeries.blend"), compress=True
    )
