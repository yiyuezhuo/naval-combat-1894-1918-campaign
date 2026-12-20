"""Build the three Japanese Sailor variants on the neutral Anime Female rig."""

import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_admiral import inset_tiles, sleeves
from build_period import PeriodHair, hair
from build_redcoat import (
    ASSETS,
    A,
    Garment,
    bind_skirt,
    block,
    brass,
    cos,
    cotton,
    ease,
    fit_waist,
    mix,
    pi,
    piping,
    save,
    sin,
    skirt_guide,
    tau,
    weights,
)

prefix = "JapaneseSailor"
fabric = ASSETS / (prefix + "Fabric.png")


def cap():
    # Flat cap in the human bind pose. HeadwearFit resizes it for Anime Female.
    # Keep both sides of the band and the two swallow tails completely unlettered.
    g = Garment()
    profile = [
        (1.891, 0.112, 0.131),
        (1.894, 0.115, 0.134),
        (1.926, 0.117, 0.135),
        (1.93, 0.119, 0.137),
        (1.936, 0.132, 0.148),
        (1.951, 0.142, 0.155),
        (1.974, 0.147, 0.159),
        (1.987, 0.144, 0.156),
        (1.995, 0.119, 0.13),
        (2.003, 0.073, 0.08),
        (2.006, 0.001, 0.001),
    ]

    def ring(u, v):
        a = tau * u
        h, x, y = [np.interp(v, range(len(profile)), column) for column in zip(*profile)]
        pleat = 0.0012 * cos(12 * a) * ease((v - 3) / 3) * ease((10 - v) / 2)
        return A(
            [(x + pleat) * sin(a), 0.025 - (y + pleat) * cos(a), h - 0.009 * cos(a) * ease((10 - v) / 3)]
        )

    g.grid(lambda u, t: ring(u, 3 * t), 72, 3, 7, reverse=True)
    g.grid(lambda u, t: ring(u, 3 + 7 * t), 72, 7, 8, reverse=True)
    for row in (0.8, 2.7, 7):
        piping(g, lambda u, row=row: ring(u, row), 0.0016, 9 if row < 3 else 8, steps=72)
    for s in [-1, 1]:

        def streamer(u, t, s=s):
            return A(
                [
                    s * (0.012 + 0.061 * t + 0.009 * sin(t * pi)) + 0.022 * (u - 0.5),
                    0.157 + 0.018 * ease(t / 0.28) + 0.011 * sin(t * 5.3) + 0.003 * cos(tau * u),
                    1.916 - 0.151 * t + 0.012 * (1 - 2 * abs(u - 0.5)) * t**8,
                ]
            )

        g.grid(streamer, 6, 17, 7)
    g.weights = [{"Head": 1.0} for _ in g.p]
    save(g, prefix + "Cap", fabric)


def bob():
    h = PeriodHair()
    h.shell()
    # Rounded nape with short inner tips. Leave the shoulder flap visible.
    for j, a in enumerate(np.linspace(1.015, tau - 1.015, 25)):
        normal = A([sin(a), -cos(a), 0])
        path = []
        for t, r in ((0.064, 0.004), (0.42, 0.026), (0.9, 0.034), (1.31, 0.034), (1.58, 0.032)):
            p = hair.crown(a + 0.055 * cos(a * 3) * (1 - t / 1.6), t) + normal * 0.011
            p[2] += 0.008 * max(0, 1 - t)
            path.append([*p, r])
        h0 = 1.742 - 0.013 * cos(a) + 0.010 * cos(2.4 * j)
        for t, w in [(0.30, 0.033), (0.68, 0.03), (0.88, 0.016), (1, 0.0005)]:
            turn = 0.011 + 0.008 * sin(t * pi) - 0.024 * t**4
            p = hair.crown(a + 0.064 * t * t * sin(a), 1.58) + normal * turn
            p[2] = mix(1.885, h0, t)
            path.append([*p, w])
        h.lock(path, normal=normal, thickness=0.39)
    # Side part, airy pointed fringe and two longer wisps by the cheeks.
    for s, count in ((-1, 7), (1, 5)):
        for j in range(count):
            k = j / (count - 1)
            x = mix(0.026, s * 0.121, k) if s > 0 else mix(0.018, -0.119, k)
            z = 1.863 + 0.009 * sin(2.31 * j + s) - 0.044 * k**4
            h.lock(
                [
                    (0.034, -0.034, 2.019, 0.009),
                    (0.034 + 0.040 * k * s, -0.092 + 0.03 * k, 1.98, 0.022),
                    (0.032 + 0.62 * (x - 0.025), -0.12 + 0.046 * k * k, 1.926, 0.021 if s < 0 else 0.016),
                    (x - 0.009 * s, -0.119 + 0.045 * k * k, z + 0.032, 0.014),
                    (x + 0.008 * s, -0.109 + 0.039 * k * k, z, 0.00055),
                ],
                normal=(0.55 * k * s, -1, 0),
                thickness=0.27,
            )
        for j in range(3):
            h.lock(
                [
                    (0.077 * s, -0.047, 1.989, 0.008),
                    ((0.12 + j * 0.006) * s, -0.073 + 0.022 * j, 1.906, 0.023),
                    ((0.127 + j * 0.011) * s, -0.067 + 0.026 * j, 1.835, 0.023),
                    ((0.12 + 0.011 * j) * s, -0.063 + 0.023 * j, 1.764, 0.014),
                    ((0.097 + 0.009 * j) * s, -0.075 + 0.02 * j, 1.73 + 0.009 * cos(4 * j), 0.0005),
                ],
                normal=(0.62 * s, -1, 0),
                thickness=0.40,
            )
    # Keep the crown inside the plain band, even across the parting.
    for p in h.vertices:
        band = ease((p[2] - 1.894) / 0.042)
        dist = np.hypot(p[0] / 0.139, (p[1] - 0.043) / 0.162)
        scale = mix(1, min(1, 1 / max(dist, 0.001)), band)
        p[0] *= scale
        p[1] = 0.043 + (p[1] - 0.043) * scale
    hair.bind(h.finish(prefix + "Bob", ASSETS / (prefix + "HairColor.png")))


def strap_shoes():
    # ROC student last with a closed heel counter, a wider vamp and a brass strap stud.
    g = Garment()
    sections = np.array(
        [
            [-0.181, 0.259, 0, 0.022],
            [-0.168, 0.264, 0.032, 0.038],
            [-0.141, 0.266, 0.050, 0.048],
            [-0.105, 0.266, 0.061, 0.060],
            [-0.068, 0.263, 0.064, 0.070],
            [-0.032, 0.253, 0.063, 0.085],
            [0.005, 0.242, 0.057, 0.113],
            [0.044, 0.222, 0.049, 0.122],
            [0.083, 0.213, 0.044, 0.111],
            [0.107, 0.210, 0.029, 0.088],
            [0.121, 0.209, 0, 0.082],
        ]
    ).T
    for sign, side in ((-1, "Right"), (1, "Left")):
        first = len(g.p)

        def last(t, a, sign=sign):
            y = mix(sections[0, 0], sections[0, -1], t)
            x, r, h = [np.interp(y, sections[0], col) for col in sections[1:]]
            return A([sign * (x + r * cos(a)), y, 0.012 + (h - 0.012) * max(0, sin(a)) ** 0.73])

        for edge in (0, pi):

            def upper(u, t, edge=edge):
                opening = ease((u - 0.355) / 0.15) * ease((0.968 - u) / 0.17)
                return last(u, mix(edge, pi / 2 - (1 if edge == 0 else -1) * opening * 1.18, t))

            g.grid(upper, 52, 10, 3, reverse=(edge == 0) == (sign > 0))
            g.tube(lambda u: upper(u, 1), 0.0023, 3, steps=52)
            g.grid(
                lambda u, t, edge=edge: last(u, edge) - [0, 0, 0.016 * t],
                52,
                3,
                13,
                reverse=(edge == 0) == (sign < 0),
            )
        g.grid(lambda u, t: mix(last(u, 0), last(u, pi), t) - [0, 0, 0.016], 52, 4, 13, reverse=sign < 0)

        def strap(u, t):
            return last(mix(0.532, 0.594, t), pi * u) + [0, 0, 0.003]

        g.grid(strap, 32, 4, 3, reverse=sign < 0)
        g.gem(strap(0.137, 0.5), A([0.004, 0.007, 0.007]), 4)
        for i in range(first, len(g.p)):
            x, y, z = g.p[i]
            shin = 0.48 * ease((z - 0.105) / 0.075)
            toe = (1 - shin) * ease((0.78 * (abs(x) - 0.25) - y - 0.049) / 0.096)
            g.weights[i] = {side + "Foot": 1 - toe - shin, side + "ToeBase": toe, side + "Leg": shin}
    save(g, prefix + "Shoes", fabric)


def cuff(g, s, arm, yoke):
    # A soft puff into a narrow band at the wrist.
    def cloth(u, t, pad=0):
        d = mix(-0.026, 0.501, t)
        puff = 0.009 + 0.013 * ease((d - 0.3) / 0.154)
        fold = 0.003 * cos(tau * u * 8 + 0.8 * t) * ease((t - 0.54) / 0.32)
        return arm(u, d, pad + (puff + fold) * ease(t / 0.25) * (1 - 0.77 * ease((t - 0.91) / 0.09)))

    g.grid(cloth, 36, 30, 0, "arm", reverse=s < 0)
    g.grid(lambda u, t: arm(u, mix(0.492, 0.562, t), 0.006), 36, 5, 1, "arm", reverse=s < 0)
    for d in (0.509, 0.541):
        g.grid(lambda u, t, d=d: arm(u, d + t * 0.007, 0.008), 36, 1, 6, "arm", reverse=s < 0)


def collar(g):
    # Project the necktie and the bottom of the V directly onto the jumper.
    tree = BVHTree.FromPolygons(g.p, g.f, all_triangles=True)

    def sample(x, z, angle, lift):
        ray = Vector((0, -cos(angle), sin(angle)))
        center = Vector((x, 0.025, z))
        p, _, face, _ = tree.ray_cast(center + 0.61 * ray, -ray, 1)
        if p is None and ray.z > 0.74:
            p, _, face, _ = tree.find_nearest(center + 0.158 * ray)
        if p is None:
            raise ValueError((x, z, angle))
        ids = g.f[face]
        corners = A([g.p[i] for i in ids])
        bary = np.linalg.lstsq(np.vstack([corners.T, np.ones(3)]), [*p, 1], rcond=None)[0]
        w = {}
        for i, f in zip(ids, bary):
            for bone, share in g.weights[i].items():
                w[bone] = w.get(bone, 0) + max(0, f) * share
        return A(p) + A(ray) * lift, w

    def patch(fn, cols, rows, tile, reverse=False):
        ws = []

        def point(u, t):
            p, w = fn(u, t)
            ws.append(w)
            return p

        start = len(g.p)
        g.grid(point, cols, rows, tile, reverse=reverse)
        g.weights[start:] = ws

    # Cut the shoulder and the square back as a continuous yoke. Do not
    # project across the overlapping sleeve cap, which folds the braid.
    # Station, neck edge x, outer edge x, y at inside/outside, z at inside/outside.
    arch = np.array(
        [
            (0.20, 0.044, 0.113, -0.112, -0.093, 1.595, 1.586),
            (0.27, 0.059, 0.14, -0.089, -0.071, 1.627, 1.612),
            (0.34, 0.071, 0.154, -0.066, -0.054, 1.652, 1.644),
            (0.4, 0.077, 0.161, -0.045, -0.04, 1.68, 1.68),
            (0.45, 0.081, 0.162, -0.019, -0.016, 1.7, 1.708),
            (0.50, 0.082, 0.161, 0.015, 0.018, 1.71, 1.721),
            (0.55, 0.077, 0.158, 0.058, 0.061, 1.716, 1.725),
            (0.60, 0.055, 0.149, 0.109, 0.109, 1.714, 1.713),
            (0.64, 0, 0.139, 0.131, 0.14, 1.707, 1.696),
            (0.7, 0, 0.127, 0.155, 0.166, 1.674, 1.667),
            (0.77, 0, 0.121, 0.172, 0.18, 1.627, 1.622),
            (0.85, 0, 0.121, 0.18, 0.186, 1.573, 1.569),
            (0.93, 0, 0.121, 0.181, 0.177, 1.519, 1.519),
            (1, 0, 0.121, 0.18, 0.162, 1.472, 1.472),
        ]
    ).T

    for sign in (-1, 1):

        def flap(u, t, sign=sign):
            inner, outer, yi, yo, zi, zo = [np.interp(t, arch[0], col) for col in arch[1:]]
            if t < 0.2:
                inner = 0.22 * t
                outer = 0.021 + 0.46 * t
            x = sign * mix(inner, outer, u)
            p = A([x, mix(yi, yo, u * u), mix(zi, zo, u)])
            if t < 0.27:
                front, _ = sample(x, 1.54, mix(-0.4, pi + 0.306, t), 0.013)
                p = mix(front, p, ease((t - 0.2) / 0.07))
            w = weights(p, "body")
            shoulder = ease((abs(x) - 0.052) / 0.101) * ease((t - 0.26) / 0.16) * ease((0.83 - t) / 0.19)
            if shoulder > 0:
                w["Spine1"] -= 0.52 * shoulder
                w[("Left" if sign > 0 else "Right") + "Shoulder"] = 0.52 * shoulder
            return p, w

        patch(flap, 16, 60, 12, sign > 0)

        def facing(u, t, sign=sign):
            # Turn the shoulder seam under so the flap has a finished edge in profile.
            p, w = flap(1, t)
            p += A([-sign * 0.005, 0, -0.018]) * u * ease((t - 0.26) / 0.16) * ease((0.76 - t) / 0.12)
            return p, w

        patch(lambda u, t: facing(u, (16 + 29 * t) / 60), 1, 29, 6, sign > 0)

        def scarf(u, t, sign=sign):
            # Roll the inner edge of the sailor V into a black silk neckerchief.
            a = 0.53 * t
            p, w = flap(u * mix(0.72, 0.165, ease(a / 0.25)), a)
            lift = 0.005 + 0.005 * sin(pi * u) - 0.011 * ease((t - 0.87) / 0.13)
            p += lift * A([0, -cos(a * pi), sin(a * pi)])
            return p, w

        patch(scarf, 5, 28, 7, sign > 0)

        def tail(u, t, sign=sign):
            x = sign * (0.006 + 0.028 * t**1.28) + (u - 0.5) * (0.018 + 0.014 * t)
            z = 1.486 - 0.144 * t + 0.012 * (u - 0.5) * sign * t
            return sample(x, z, 0, 0.015 + 0.005 * sin(pi * u) + 0.003 * t)

        patch(tail, 6, 16, 7)

    def knot(u, t):
        x = (2 * u - 1) * (0.018 + 0.006 * sin(pi * t))
        return sample(x, 1.497 - 0.039 * t, 0, 0.023 + 0.012 * sin(pi * u) + 0.002 * cos(tau * t))

    patch(knot, 9, 5, 9)


def jumper(g, dress):
    def body(a, z, pad=0):
        p = cotton(a, z, 0.007 + pad)
        p[1] += 0.015 * cos(a) * ease((1.508 - z) / 0.102) * ease((z - 1.27) / 0.09)
        relax = 0.0026 * sin(pi * ease((1.47 - z) / 0.16)) + 0.002 * sin(12 * a + z) * ease((1.45 - z) / 0.1)
        p += A([sin(a), -cos(a), 0]) * relax
        return mix(p, skirt_guide(a, z, False, 0.014 + pad), ease((1.328 - z) / 0.049))

    hem = 1.302 if dress else 1.27
    g.grid(lambda u, t: body(tau * u, mix(1.699, hem, t)), 80, 30, 0)
    sleeves(g, cuff, layered=True)
    collar(g)
    if not dress:
        piping(g, lambda t: body(tau * t, hem), 0.0025, 8, steps=80)
    fit_waist(g, 1.318, 0.031)


def lower(style):
    dress = style == "Dress"
    navy = style == "NavySkirt"
    g = Garment()
    if dress:
        jumper(g, True)
    first = len(g.p)
    hem = 0.69 if dress else 0.848 if navy else 0.802
    top = 1.323 if dress else 1.302

    def guide(a, z, western=False, pad=0):
        q = skirt_guide(a, z, False, pad)
        release = ease((1.09 - z) / 0.41)
        hip = np.exp(-(((z - 1.048) / 0.18) ** 2)) * ease((1.25 - z) / 0.106)
        q[0] += (0.008 * hip - 0.006 * release) * sin(a)
        q[1] += 0.036 * release * cos(a) + 0.017 * hip * max(0, cos(a))
        return q

    if dress:
        # Smooth gored A-line hem with shallow radial folds and a broad border.
        def fall(u, t, pad=0):
            a = tau * u
            z = mix(top, hem - 0.017 * max(0, -cos(a)) + 0.004 * sin(a * 12), t)
            depth = 0.014 * (cos(a * 12) - 0.28 * cos(a * 24)) * ease((t - 0.18) / 0.82)
            return guide(a, z, pad=pad + depth)

        g.grid(fall, 120, 30, 0, "skirt")
        for start, span, col, lift in [
            (0.861, 0.139, 6, 0.002),
            (0.89, 0.012, 1, 0.0035),
            (0.966, 0.012, 1, 0.0035),
        ]:
            g.grid(
                lambda u, t, start=start, span=span, lift=lift: fall(u, start + span * t, lift),
                120,
                5 if col == 6 else 2,
                col,
                "skirt",
            )
    else:
        # Broad box pleats in white. Narrow, pressed knife pleats in navy.
        box = [
            (0, -0.014),
            (0.166, -0.014),
            (0.069, 0.012),
            (0.1, 0.016),
            (0.25, 0.018),
            (0.5, 0.019),
            (0.75, 0.018),
            (0.9, 0.016),
            (0.931, 0.012),
            (0.834, -0.014),
            (1, -0.014),
        ]
        knife = [
            (0, -0.012),
            (0.114, -0.011),
            (-0.057, 0.012),
            (0.024, 0.015),
            (0.34, 0.016),
            (0.69, 0.014),
            (0.954, 0.011),
            (1, -0.012),
        ]
        profile = knife if navy else box
        count = 18 if navy else 12
        cols = len(profile) - 1
        for j in range(count):

            def fold(u, t, pad=0, j=j):
                x, depth = profile[round(cols * u)]
                drop = ease((t - 0.116) / 0.267)
                a = tau * (j + mix(u, x, drop) - 0.5) / count
                z = mix(top, hem - 0.012 * max(0, -cos(a)) + 0.003 * cos(count * a), t)
                return guide(a, z, pad=pad + drop * depth)

            g.grid(fold, cols, 21, 10 if navy else 2, "skirt")
            for start in (0.908, 0.948):
                g.grid(
                    lambda u, t, start=start: fold(u, start + 0.014 * t, 0.0025),
                    cols,
                    2,
                    1 if navy else 6,
                    "skirt",
                )

    # The waist of each separate skirt is covered by the blouse. A slim
    # buckle sits below its edge. The dress gets a deeper inset sash.
    z0, z1 = (1.346, 1.256) if dress else (1.278, 1.216)

    def belt(a, t, pad=0):
        z = mix(z0, z1, t)
        if dress:
            return mix(cotton(a, z, 0.021 + pad), guide(a, z, pad=0.020 + pad), ease((1.33 - z) / 0.07))
        return guide(a, z, pad=0.007 + pad)

    g.grid(lambda u, t: belt(tau * u, t), 80, 9, 6 if dress else 7)
    if dress:
        for s in [-1, 1]:
            for t in (0.26, 0.74):
                a = 0.651 * s
                brass(g, belt(a, t, 0.004), 0.013)
    elif not navy:
        p = belt(0, 0.55, 0.004)
        block(g, p, 0, (0.071, 0.011, 0.039), 4)
        block(g, p + [0, -0.006, 0], 0, (0.051, 0.007, 0.022), 7)
        block(g, p + [0.011, -0.011, 0], 0, (0.035, 0.004, 0.006), 4)

    for i in range(first, len(g.p)):
        if g.p[i][2] > 1.17:
            g.weights[i] = weights(g.p[i], "body")
    fit_waist(g, 1.318, 0.031, loose=range(first))
    obj = save(g, prefix + style, fabric)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem - 0.039, top_z=1.21)


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    cap()
    strap_shoes()
    g = Garment()
    jumper(g, False)
    save(g, prefix + "Blouse", fabric)
    for piece in ("Skirt", "NavySkirt", "Dress"):
        lower(piece)
    inset_tiles(prefix, (12,))
    bob()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/JapaneseSailor.blend"), compress=True
    )
