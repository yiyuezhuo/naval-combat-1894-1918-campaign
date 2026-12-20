"""Run on AnimeFemale.blend with -- /path/to/UMA_3.blend. Coordinates face -Y."""

from pathlib import Path
import sys
import bpy
import numpy as np

ROOT = Path.cwd()
sys.path.insert(0, str(ROOT / "Tools/AnimeFemale"))
from build_clerics import (
    Garment,
    bod,
    half_shell,
    save,
    fit_waist,
    bind_skirt,
    PortraitHair,
    hair,
    lerp,
    smooth,
    TAU,
    shape_arm,
    weights,
    hose,
    body,
    leg_band,
    pumps,
    lace_boots,
    join_extra,
    fit_boot_shafts,
    ASSETS,
    WAIST,
)
from build_four_heroes import leg_ring, atlas_uv

A = np.array
pi, sin, cos = np.pi, np.sin, np.cos
KEYS = ("StarHealer", "LaurelHealer", "CrownHealer")


def jewel(g, p, r, tile=14):
    # Raised, four-facet marquise in a bezel.
    for mat, k in [(6, 1), (tile, 0.66)]:

        def fn(u, t):
            a = u * TAU
            return A(p) + [
                r * k * t * sin(a),
                -0.34 * r * (1 - k * t) - (0.002 if k < 1 else 0),
                1.46 * r * k * t * cos(a),
            ]

        g.grid(fn, 4, 2, mat)


def ring(n, a, z, extra=0):
    zs = [0.21, 0.62, 0.96, 1.12, 1.21, 1.315]
    r = np.interp(z, zs, [0.66, 0.473, 0.321, 0.244, 0.198, 0.144])
    d = np.interp(z, zs, [0.375, 0.285, 0.222, 0.189, 0.149, 0.119])
    d = lerp(
        d,
        np.interp(z, zs, [0.196, 0.182, 0.168, 0.154, 0.147, 0.119]),
        smooth(cos(a) / 0.69),
    )
    fold = (0.003 + 0.014 * smooth((WAIST - z) / 0.8)) * cos(14 * a + 0.35 * z)
    return A([(r + extra + fold) * sin(a), 0.018 - (d + extra + fold) * cos(a), z])


def shoulders(g, n):
    for sign in [-1, 1]:

        def sleeve(u, t, shift):
            a = pi * u + shift
            r = np.interp(
                t,
                [0, 0.135, 0.31, 0.52, 0.80, 1],
                [0.041, 0.089, 0.057, 0.061, 0.091, [0.145, 0.106, 0.131][n]],
            )
            return shape_arm(
                sign, lerp(-0.042, 0.561, t), a, r + 0.003 * cos(8 * a) * t
            )

        for shift in [0, pi]:
            g.grid(lambda u, t: sleeve(u, t, shift), 20, 23, 2, "arm")
        if n:
            for j in range(n):

                def frill(u, t):
                    a = TAU * u
                    d = 0.536 + 0.017 * j + t * (0.041 + 0.007 * cos(a * 14))
                    r = (
                        0.092
                        + 0.018 * (n - 1)
                        - 0.018 * j
                        + t * (0.015 + 0.006 * cos(a * 14))
                    )
                    return shape_arm(sign, d, a, r)

                g.grid(frill, 70, 3, 8, "arm")

        # Each shoulder cape follows the deltoid at its outer edge.
        def cape(u, v):
            a = lerp(-2.32, 2.32, u)
            length = [0.157, 0.105, 0.161][n]
            end = shape_arm(sign, length - 0.018 * cos(a), a, 0.093)
            root = bod(sign * (pi / 2 - a * 0.67), 1.687, 0.014)
            q = lerp(root, end, v)
            q += sin(pi * v) * A(
                [sign * 0.014, -0.041 * sin(a), 0.047 * max(0.24, cos(a))]
            )
            return q

        k = len(g.p)
        g.grid(cape, 38, 14, 15)
        for i in range(k, len(g.p)):
            t = smooth(((i - k) // 39) / 14)
            a, b = weights(g.p[i], "body"), weights(g.p[i], "arm")
            g.weights[i] = {
                j: lerp(a.get(j, 0), b.get(j, 0), t) for j in a.keys() | b.keys()
            }
    if n == 2:

        def mantle(u, t):
            a = lerp(1.77, TAU - 1.77, u)
            start = bod(a, 1.675, 0.014)
            end = A([0.39 * sin(a), 0.11 - 0.15 * cos(a), 1.23 - 0.09 * cos(a) ** 2])
            return lerp(start, end, t) + A([0.045 * sin(a), 0.028, 0.035]) * sin(pi * t)

        for j in range(6):
            # Mirror adjacent spans to keep the border continuous.
            g.grid(
                lambda u, t: mantle((j + (u if j % 2 == 0 else 1 - u)) / 6, t),
                12,
                12,
                15,
                reverse=j % 2 == 1,
            )


def outfit(n, key, tex):
    g = Garment()

    def shell(a, t):
        z = lerp(1.728, WAIST - [0.01, 0.063, 0.049][n] * max(cos(a), 0) ** 8, t)
        return lerp(bod(a, z, 0.010), ring(n, a, z, 0.019), smooth((1.38 - z) / 0.09))

    half_shell(g, shell, 0, 4, rows=32)
    for side in [-1, 1]:
        g.tube(
            lambda t: (
                shell(pi * t * side, 1)
                + 0.003 * A([sin(pi * t * side), -cos(pi * t), 0])
            ),
            0.0045,
            6,
            steps=25,
        )
    if n < 2:
        jewel(
            g,
            shell(0, 1) + [0, -0.006, 0],
            0.022 if n == 0 else 0.014,
            6 if n == 0 else 14,
        )
    k = len(g.p)
    shoulders(g, n)
    arms = set(range(k, len(g.p)))
    first = len(g.p)
    # Keep the centre vertical and the fullness along the sides and train.
    edge = [0.36, 0.52, 0.34][n]

    def outer(a, t):
        hem = [0.248, 0.267, 0.337][n] + 0.100 * sin(a) ** 2 - 0.024 * max(-cos(a), 0)
        return ring(n, a, lerp(WAIST, hem, t), 0.009)

    for s in [-1, 1]:
        for back in (False, True):

            def angle(u):
                return s * (lerp(pi, 1.57, u) if back else lerp(edge, 1.57, u))

            g.grid(
                lambda u, t: outer(angle(u), t),
                24,
                22,
                12,
                "skirt",
                reverse=(s < 0) != back,
            )
            if n == 2:

                def ruffle(u, t):
                    a = angle(u)
                    w = cos(41 * a)
                    q = outer(a, 1)
                    q[2] -= (0.090 + 0.009 * w) * t - 0.004
                    return q + A([sin(a), -cos(a), 0]) * (
                        0.022 * t + 0.010 * w * t - 0.005
                    )

                g.grid(ruffle, 56, 4, 8, "skirt")
        if n == 1:
            p = outer(s * edge, 1)
            jewel(g, p, 0.022)
            jewel(g, p - [0, 0, 0.047], 0.014)
    # Short closed underskirt continues behind the opening.
    bottom = [0.927, 0.979, 0.963][n]

    def inner(a, t):
        z = lerp(WAIST, bottom + 0.008 * cos(a * 18), t)
        return ring(n, a, z, -0.008)

    g.grid(lambda u, v: inner(TAU * u, v), 64, 12, 5 if n == 1 else 10, "skirt")
    if n:

        def petticoat(u, t):
            a = lerp(-1.24, 1.24, u)
            q = inner(a, 1)
            return q + [
                0.002 * sin(a),
                -0.003 * cos(a),
                0.01 - t * (0.030 + 0.006 * cos(a * 36)),
            ]

        g.grid(petticoat, 76, 4, 8, "skirt")

    def front(u, t):
        w = u * 2 - 1
        z = lerp(WAIST, [0.819, 0.937, 0.908][n] + 0.076 * abs(w), t)
        width = lerp([0.055, 0.082, 0.064][n], [0.090, 0.124, 0.087][n], t)
        a = np.arcsin(width * w / ring(n, pi / 2, z)[0])
        return ring(n, a, z, 0.014)

    g.grid(front, 20, 21, 1, "skirt")
    for edgeU in (0, 1):
        g.tube(lambda t: front(edgeU, t), 0.0025, 6, "skirt", steps=15, sides=4)
    if n == 1:
        g.grid(
            lambda u, v: (
                front(u, 1) + [0, -0.001, -v * (0.015 + 0.004 * cos(14 * TAU * u))]
            ),
            64,
            3,
            8,
            "skirt",
        )
    fit_waist(g, WAIST, 0.073, loose=arms)
    g.lining = [(float(int(u * 4) + 4 * int((1 - v) * 4) == 12), 0) for u, v in g.uv]
    obj = g.save(key + "Outfit", tex)
    bind_skirt(
        obj,
        list(range(first, len(g.p))),
        True,
        lambda a, z, _: ring(n, a, z),
        hem_z=0.22,
        top_z=1.247,
    )


class HealerHair(PortraitHair):
    silhouette = False

    def surface(self, points, u, ribbon=False):
        if not self.silhouette and points.shape[1] in (4, 13):
            # Thin long runs but retain both endpoints, including tapered tips.
            ids = np.unique(np.r_[np.arange(0, len(points), 2), len(points) - 1])
            points = points[ids]
        super().surface(points, u, ribbon)


def hairstyle(n, key):
    h = HealerHair()
    h.shell()
    # A pointed centre bang, flanking sweeps and outward curling back locks.
    us = np.linspace(0, 1, 33)
    ts = np.linspace(0.012, 1, 14)

    def fringe(u, t):
        a = (2 * u - 1) * (0.69 - 0.39 * t) + [0.04, -0.05, -0.08][n] * t * t
        tip = 1.80 - 0.20 * abs(2 * u - 1) + 0.049 * cos(u * 6 * pi)
        return hair.crown(a, t * tip) + [0.004 * sin(a), -0.010 * cos(a), 0.004]

    k = len(h.uv)
    h.surface(A([[fringe(u, t) for u in us] for t in ts]), us)
    h.uv[k:] = [(0.505 + 0.49 * u, 0.996 - 0.989 * t) for t in ts for u in us]
    for j, a in enumerate(np.linspace(1.09, TAU - 1.09, 21)):
        sx, sy = sin(a), -cos(a)
        path = [
            [*hair.crown(a, b), w]
            for b, w in [(0.12, 0.006), (0.66, 0.024), (1.11, 0.031), (1.51, 0.032)]
        ]
        length = [0.678, 0.628, 0.387][n] + 0.043 * cos(j * 1.66)
        reach = [0.270, 0.255, 0.085][n]
        for t in np.linspace(0.08, 1, 9):
            x = sx * (
                0.14
                + reach * smooth((t - 0.13) / 0.69)
                + 0.045 * sin(8 * t + j * 0.54) * t
                - 0.040 * smooth((t - 0.81) / 0.19)
            )
            y = (
                0.042
                + 0.147 * sy
                + (0.205 if n < 2 else 0.173) * smooth(t / 0.68)
                + 0.029 * t * cos(6 * t + j * 0.2)
            )
            path.append(
                [x, y, 1.895 - length * t, 0.034 * (1 - 0.29 * t) * (1 - t**5) + 0.0003]
            )
        h.lock(path, normal=(sx, sy, 0), thickness=0.36)
    for sign in [-1, 1]:
        for j in range(3):
            path = []
            for t in np.linspace(0, 1, 9):
                a = sign * (0.20 + j * 0.18 + 0.50 * t**1.9)
                q = hair.crown(a, 0.23 + (1.5 + 0.13 * j) * t) + [
                    0.005 * sin(a),
                    -0.007 * cos(a),
                    0.004,
                ]
                path.append([*q, 0.023 * sin(pi * t) ** 0.68 + 0.0003])
            h.lock(path, normal=(sign * 0.44, -1, 0), thickness=0.27)
        for j in range(2):
            a = sign * (0.89 + j * 0.14)
            path = [
                [*hair.crown(a, p), w]
                for p, w in [(0.25, 0.003), (0.74, 0.015), (1.16, 0.017), (1.53, 0.017)]
            ]
            for t in np.linspace(0.12, 1, 8):
                x = (
                    0.111
                    + 0.013 * j
                    + (0.018 if n == 1 else 0.029) * sin(8 * t + 0.71 * j) * t
                )
                path.append(
                    [
                        sign * x,
                        -0.050 - 0.108 * smooth(t / 0.82),
                        1.891 - [0.37, 0.402, 0.314][n] * t,
                        0.014 * (1 - t**3) + 0.0003,
                    ]
                )
            h.lock(path, normal=(0.6 * sign, -1, 0), thickness=0.31)
        h.silhouette = True
        # Air gaps separate the fine silhouette strands from the thick locks.
        for j in range(5 if n < 2 else 2):
            path = []
            r = [0.35, 0.31, 0.13][n] + 0.023 * cos(j * 2.1)
            for t in np.linspace(0, 1, 13):
                x = (
                    0.128
                    + r * smooth((t - 0.04) / 0.79)
                    + 0.046 * sin(9 * t + j) * t
                    - 0.064 * smooth((t - 0.82) / 0.18)
                )
                y = (
                    0.006
                    + 0.022 * j
                    + 0.158 * smooth(t / 0.59)
                    + 0.041 * sin(4 * t + j) * t
                )
                z = (
                    1.94
                    - ([0.665, 0.601, 0.456][n] + 0.054 * cos(j * 1.25)) * t
                    + 0.035 * smooth((t - 0.91) / 0.09)
                )
                path.append(
                    [
                        sign * x,
                        y,
                        z,
                        (0.007 if j % 2 else 0.017) * sin(pi * t) ** 0.6 + 0.0003,
                    ]
                )
            h.lock(path, normal=(sign * 0.29, -1, 0), thickness=0.46)
        h.silhouette = False
        if n < 2:
            for k in range(3):
                p = []
                for t in np.linspace(0, 1, 27):
                    a = sign * lerp(1.03, pi, t)
                    ph = TAU * (4 * t + k / 3)
                    q = hair.crown(a, lerp(1.32, 1.62, t))
                    q += A([sin(a), -cos(a), 0]) * (0.012 + 0.005 * sin(2 * ph))
                    p.append([q[0], q[1], q[2] + 0.010 * cos(ph), 0.008])
                h.lock(p, normal=(0, 0, 1), thickness=0.85)
    hair.bind(h.finish(key + "Hair", ASSETS / (key + "Fringe.png")))


def crown(n, key, tex):
    g = Garment()
    if n == 2:

        def mitre(a, t):
            # Two pointed leaves meet at the temples and rise above the fringe.
            high = 2.005 + 0.172 * (1 - 0.73 * abs(sin(a)) - 0.27 * sin(a) ** 2)
            low = 1.943 + 0.054 * cos(a) ** 2
            return A(
                [
                    (0.148 + 0.010 * (1 - t)) * sin(a),
                    0.037 - (0.067 + 0.064 * t) * cos(a),
                    lerp(high, low, t),
                ]
            )

        for sign in [1, -1]:

            def sheet(u, t):
                a = np.arcsin(2 * u - 1)
                return mitre(a if sign == 1 else pi - a, t)

            g.grid(sheet, 42, 13, 7)
            for v in [0, 1]:
                g.tube(lambda u: sheet(u, v), 0.004, 6, steps=30, sides=5)
        g.grid(
            lambda u, t: (
                lerp(mitre(pi * u - pi / 2, 0), mitre(1.5 * pi - pi * u, 0), t)
                - [0, 0, 0.046 * sin(pi * t) * sin(pi * u)]
            ),
            32,
            7,
            5,
        )
    else:
        for side in [-1, 1]:
            pos = A([side * 0.147, 0.001, 1.923])

            def bow(u, v):
                x = sin(pi * u)
                return pos + [
                    side * 0.069 * x,
                    0.028 * sin(TAU * u) + 0.015,
                    -0.042 * x + (v - 0.5) * (0.015 + 0.07 * x),
                ]

            g.grid(bow, 16, 6, 5)

            def tail(u, t):
                return pos + [
                    side * (0.085 * t + 0.049 * (u - 0.5)),
                    0.010 + 0.032 * t - 0.006 * cos(TAU * u),
                    -0.179 * t + 0.018 * (u - 0.5),
                ]

            g.grid(tail, 12, 10, 5)
            g.grid(
                lambda u, t: (
                    tail(u, 1) + [0, 0, -0.016 * t * (1 + 0.19 * cos(10 * pi * u))]
                ),
                25,
                3,
                8,
            )
            for j, tilt in enumerate([-0.28, 0.15, 0.64, 1.05, 0.31]):

                def leaf(u, t):
                    l = [0.057, 0.096, 0.071, 0.086, 0.049][j]
                    w = 0.012 * sin(pi * t) * (2 * u - 1)
                    return pos + [
                        side * (l * t * sin(tilt) + w * cos(tilt)),
                        -0.035 - 0.002 * j - 0.009 * sin(pi * t) * (1 - abs(2 * u - 1)),
                        l * t * cos(tilt) - w * sin(tilt),
                    ]

                g.grid(leaf, 4, 9, 6)
            jewel(g, pos + [0, -0.051, 0], 0.014, 6)
            p = A([side * 0.122, -0.006, 1.789])
            g.tube(lambda t: p + [0, 0, 0.03 * t], 0.0015, 6, steps=4)
            jewel(g, p, 0.006)
    hair.bind(save(g, key + "Headwear", tex))


def shoes(n, key, tex):
    g = Garment()
    if n == 1:
        pumps(1, key, tex, plain=True)
        obj = bpy.data.objects[key + "Shoes"]
    else:
        lace_boots(key + "Boots", tex, laced=False)
        obj = bpy.data.objects[key + "Boots"]
        for p in obj.data.uv_layers["Atlas"].data:
            p.uv.y += 0.75
        fit_boot_shafts(obj, body)
    for s in [-1, 1]:
        if n == 2:

            def high(a):
                return 0.331 - 0.071 * max(cos(a), 0) ** 6

            leg_band(
                g,
                s,
                3,
                lambda u, t: (
                    TAU * u,
                    lerp(0.137, high(TAU * u), t),
                    0.011 + 0.008 * t,
                ),
                36,
                12,
            )
            leg_band(
                g, s, 6, lambda u, t: (TAU * u, high(TAU * u) - 0.008 * t, 0.020), 36, 2
            )
        for sign in [-1, 1]:

            def band(u, t):
                a = sign * lerp(-0.9, pi, t)
                return (
                    a,
                    0.164 + 0.043 * sin(a * sign) + (0.016 if n == 2 else 0.012) * u,
                    0.023 if n == 2 else 0.010,
                )

            leg_band(g, s, 6, band, 3, 22)
        if n == 2:
            for side in [-1, 1]:
                leg_band(
                    g,
                    s,
                    6,
                    lambda u, t: (
                        side * (0.03 + 0.58 * t),
                        0.176 + 0.108 * t + 0.014 * u,
                        0.023,
                    ),
                    3,
                    15,
                )
        p, w = leg_ring(s, 0, 0.174, 0.029 if n == 2 else 0.013)
        k = len(g.p)
        jewel(g, p, 0.027 if n == 2 else 0.014)
        g.weights[k:] = [w] * (len(g.p) - k)
        k = len(g.p)
        for side in [-1, 1]:
            g.tube(
                lambda t: A(
                    [
                        s * (0.261 + side * 0.050 * t),
                        -0.096 + 0.013 * t,
                        0.068 - 0.029 * t * t,
                    ]
                ),
                0.004,
                6,
                steps=9,
                sides=5,
            )
        jewel(g, A([s * 0.262, -0.105, 0.065]), 0.021, 14 if n == 1 else 6)
        for i in range(k, len(g.p)):
            g.weights[i] = {("Left" if s > 0 else "Right") + "Foot": 1}
    if n == 2:
        # Keep the separate upper shafts off the gold toe swatch.
        g.uv = [
            atlas_uv(3, 0.33, 0.51)
            if int(u * 4) == 3 and int((1 - v) * 4) == 0
            else (u, v)
            for u, v in g.uv
        ]
    join_extra(obj, save(g, key + "Trims", tex))


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    for n, key in enumerate(KEYS):
        tex = ASSETS / (key + "Fabric.png")
        outfit(n, key, tex)
        hairstyle(n, key)
        if n:
            crown(n, key, tex)
            shoes(n, key, tex)
        if n == 1:
            hose(1, key, tex, top=0.875)
    for key in KEYS:
        group = bpy.data.collections.new(key)
        bpy.context.scene.collection.children.link(group)
        for obj in list(bpy.context.scene.objects):
            if obj.name.startswith(key):
                for parent in list(obj.users_collection):
                    parent.objects.unlink(obj)
                group.objects.link(obj)
        group.hide_viewport = group.hide_render = key != "CrownHealer"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(ROOT / "ArtSource/AnimeFemale/Healers.blend"), compress=True
    )
