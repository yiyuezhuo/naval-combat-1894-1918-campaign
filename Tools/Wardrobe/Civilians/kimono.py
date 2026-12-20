"""Author two Meiji ensembles in AnimeFemale.blend. Pass UMA_3.blend as the last argument."""

import sys
from pathlib import Path

import bpy
import numpy as np

ROOT = Path.cwd()
OUT = ROOT / ".artifacts/wardrobe/Civilians"
sys.path.insert(0, str(ROOT / "Tools/AnimeFemale"))
from build_period import atlas_uv, hair
from build_redcoat import (
    Garment,
    bind_skirt,
    cotton,
    ease,
    fit_waist,
    leg_ring,
    mix,
    save,
    shape_arm,
    weights,
)

A = np.array
pi, sin, cos = np.pi, np.sin, np.cos
tau = 2 * pi


def sleeves(g, key, long):
    # Match the four arm anchors per side used by VesperPanelMotion.
    rig = hair.RIG
    ds = [0.111, 0.278, 0.399, 0.535]
    for s, side in ((-1, "Right"), (1, "Left")):
        names = [key + "Outer" + side + "Sleeve" + str(i + 1) for i in range(4)]
        bpy.context.view_layer.objects.active = rig
        bpy.ops.object.mode_set(mode="EDIT")
        for i, d in enumerate(ds):
            b = rig.data.edit_bones.new(names[i])
            b.head = shape_arm(s, d, 0, 0)
            b.tail = b.head.copy()
            b.tail.z -= 0.08
            b.parent = rig.data.edit_bones[side + ("Arm" if i < 2 else "ForeArm")]
        bpy.ops.object.mode_set(mode="OBJECT")

        def sleeve(u, t, s=s):
            a = tau * u
            d = mix(-0.053, 0.543, t)
            r = np.interp(t, [0, 0.14, 0.32, 0.64, 1], [0.049, 0.102, 0.094, 0.089, 0.08])
            q = shape_arm(s, d, a, r)
            free = ease((t - 0.11) / 0.39) * ((1 - cos(a)) * 0.5) ** 1.38
            q += A(
                [
                    s * (0.155 + 0.057 * t + 0.033 * sin(pi * t) - 0.032 * sin(a)) * free,
                    (0.056 - 0.044 * sin(a) + 0.027 * sin(t * 11)) * free,
                    -(0.565 if long else 0.238) * free * (0.97 + 0.035 * sin(t * pi)),
                ]
            )
            return q

        def panel(sample, n, m, tile, inside=0, names=names, s=s):
            start = len(g.p)

            def fn(x, y, s=s):
                u, t = sample(x, y)
                return sleeve(u, t) + A([-s * inside * y, 0, 0.008 * y if inside else 0])

            g.grid(fn, n, m, tile, "arm", reverse=s < 0)
            for j in range(m + 1):
                for i in range(n + 1):
                    u, t = sample(i / n, j / m)
                    d = mix(-0.053, 0.536, t)
                    along = np.interp(d, ds, range(4))
                    drop = ease((t - 0.11) / 0.39) * ((1 - cos(tau * u)) * 0.5) ** 1.38
                    k = ease((drop - 0.036) / 0.28) * ease((d - 0.046) / 0.095)
                    ws = {b: v * (1 - k) for b, v in weights(shape_arm(s, d, 0, 0), "arm").items()}
                    for h, b in enumerate(names):
                        ws[b] = k * max(0, 1 - abs(h - along))
                    idx = start + j * (n + 1) + i
                    g.weights[idx] = ws
                    if tile == 0:
                        g.uv[idx] = atlas_uv(0, t, 1 - abs(2 * u - 1))

        panel(lambda u, t: (u, t), 52, 36, 0)
        panel(lambda u, t: (u, 1), 52, 3, 2, 0.023)
        panel(lambda u, t: (0.296 + 0.204 * t + (0.408 - 0.408 * t) * u, 1), 10, 19, 0)


def ring(a, z, western=False, pad=0):
    h = [0.105, 0.245, 0.54, 0.8, 1.01, 1.109, 1.194, 1.292]
    fold = 0.004 * cos(11 * a + z) * ease((1.16 - z) / 0.5)
    # Nearly straight drop from the hip. Allow for the separation of the neutral feet.
    rx = np.interp(z, h, [0.302, 0.292, 0.278, 0.261, 0.241, 0.233, 0.21, 0.179]) + pad + fold
    ry = np.interp(z, h, [0.203, 0.183, 0.175, 0.181, 0.195, 0.192, 0.168, 0.142]) + pad + fold
    return A([rx * sin(a), 0.026 - ry * cos(a), z])


def obi(g, long):
    def belt(a, t, pad=0):
        z = 1.44 - 0.208 * t
        return A(
            [
                (np.interp(t, [0, 0.44, 1], [0.18, 0.166, 0.197]) + pad) * sin(a),
                0.012 - (np.interp(t, [0, 0.4, 1], [0.157, 0.144, 0.173]) + pad) * cos(a),
                z,
            ]
        )

    for j in range(4):
        g.grid(lambda u, v, j=j: belt(tau * (u + j - 0.5) / 4, v), 24, 13, 3)
    for t in [0, 1]:
        g.tube(lambda u, t=t: belt(tau * u, t, 0.001), 0.003, 5, steps=72)
    g.grid(
        lambda u, t: belt(u * tau, -0.076 + 0.113 * t + 0.019 * sin(10 * pi * u + 3 * t), 0.004), 112, 6, 6
    )
    for sign in [-1, 1]:
        g.tube(
            lambda t, sign=sign: belt(tau * t, 0.48 + 0.025 * sign + 0.014 * sin(8 * tau * t), 0.005),
            0.005,
            2,
            steps=104,
        )
    g.gem(A([0, -0.144, 1.346]), A([0.026, 0.016, 0.017]), 5)
    g.gem(A([0, -0.156, 1.346]), A([0.016, 0.006, 0.011]), 13)
    start = len(g.p)
    if long:
        for s in [-1, 1]:

            def wing(u, t, s=s):
                a = pi * t
                return A(
                    [
                        s * (0.022 + 0.154 * sin(a)),
                        0.194 + 0.056 * sin(tau * t) + 0.052 * sin(a),
                        1.409 + 0.113 * sin(a) + (0.052 + 0.114 * sin(a)) * (u - 0.5) + 0.013 * sin(u * 12),
                    ]
                )

            g.grid(wing, 12, 24, 3)
            for u in (0, 1):
                g.tube(lambda t, u=u: wing(u, t), 0.004, 5)
            g.grid(
                lambda u, t, s=s: A(
                    [
                        s * (0.09 * t + 0.127 * (u - 0.5)),
                        0.205 + 0.068 * sin(t * pi * 0.65) + 0.012 * sin(8 * u),
                        1.42 - 0.227 * t + 0.026 * u,
                    ]
                ),
                12,
                13,
                3,
            )
        g.gem(A([0, 0.241, 1.418]), A([0.064, 0.049, 0.068]), 2)
    else:

        def drum(u, t):
            angle = t * tau
            return A(
                [
                    0.245 * (u - 0.5),
                    0.214 - 0.058 * cos(angle) + 0.021 * sin(u * pi),
                    1.36 + 0.114 * sin(angle),
                ]
            )

        g.grid(drum, 18, 36, 3)
        for u in (0, 1):
            g.tube(lambda t, u=u: drum(u, t), 0.003, 5, steps=34)
        g.grid(
            lambda u, t: A([0.225 * (u - 0.5), 0.213 + 0.018 * sin(pi * u) + 0.044 * t, 1.302 - 0.117 * t]),
            16,
            10,
            3,
        )
        g.tube(lambda u: A([0.225 * (u - 0.5), 0.257 + 0.018 * sin(pi * u), 1.186]), 0.004, 5)
    g.weights[start:] = [weights(A([0, 0.156, 1.345]), "body")] * (len(g.p) - start)


def robe(key, long, tex):
    g = Garment()

    def top(a, z, pad=0):
        p = cotton(a, z, 0.007 + pad)
        p[1] += 0.009 * cos(a) * ease((1.51 - z) / 0.11) * ease((z - 1.27) / 0.08)
        return p

    for j in range(4):

        def body(u, t, j=j):
            a = tau * (u + j - 0.5) / 4
            return top(a, mix(1.7 - 0.092 * max(0, cos(a)) ** 6, 1.27, t))

        g.grid(body, 20, 30, 0)
    for s in (-1, 1):

        def cross(u, t, s=s):
            t *= 0.40 if s < 0 else 1
            a = s * np.interp(t, [0, 0.353, 1], [1.08, 0, -0.68]) + (u - 0.5) * (0.475 - 0.082 * t)
            return top(a, mix(1.697, 1.425 if s > 0 else 1.451, t), 0.011 + 0.004 * s)

        start = len(g.p)
        g.grid(cross, 12, 30, 0)
        for n in range(31):
            for i in range(13):
                g.uv[start + n * 13 + i] = atlas_uv(0, 0.19 * i / 12, n / 130)
        g.grid(
            lambda u, t, s=s: (
                cross((1.32 - 0.33 * u) if s > 0 else (-0.32 + 0.33 * u), t * 0.96) + [0, 0.001, 0]
            ),
            5,
            24,
            1,
        )
        for b in (0, 1):
            g.tube(lambda t, b=b: cross(b, t), 0.0025, 2, steps=32)
    obi(g, long)
    fit_waist(g, 1.336, 0.046)
    sleeves(g, key, long)
    start = len(g.p)
    for j in range(4):

        def panel(u, t, j=j):
            a = tau * (u + j - 0.5) / 4
            return ring(a, mix(1.251, 0.213 + 0.009 * cos(a + 1), t))

        g.grid(panel, 26, 41, 8, "skirt")
        g.grid(lambda u, t: panel(u, 1) + [0, 0, -0.011 * t], 26, 2, 2, "skirt")

    # The left edge of the outer panel overlaps on the wearer's right.
    def fold(t):
        return ring(-0.67 - 0.29 * t, mix(1.246, 0.213, t), pad=0.005)

    g.tube(fold, 0.0035, 2, "skirt", steps=57)
    g.grid(
        lambda u, t: ring(-0.67 - 0.29 * t + 0.09 * u, mix(1.246, 0.213, t), pad=0.005 * (1 - u)),
        4,
        46,
        0,
        "skirt",
    )
    obj = save(g, key, tex)
    bind_skirt(obj, list(range(start, len(g.p))), False, ring, hem_z=0.209, top_z=1.214)


def hairpiece(key, anime, festive, tex):
    g = Garment()

    # Swept forelock, side rolls, nape and folded chignon. The two heads have different skulls.
    def cap(u, t):
        a = tau * u
        stop = np.interp(
            min(a, tau - a), [0, 0.5, 1, 1.26, 1.62, 2.38, pi], [1.226, 1.268, 1.60, 1.91, 1.63, 2.37, 2.59]
        )
        v = mix(0.001, stop, t)
        return A([0.125 * sin(v) * sin(a), 0.039 - 0.141 * sin(v) * cos(a), 1.878 + 0.139 * cos(v)])

    def roll(pos, scale, col, axis=0):
        def sample(u, t):
            a = u * tau
            polar = pi * (t - 0.5)
            f = 1 + 0.013 * sin(a * 20) * cos(polar)
            vals = np.roll(A([sin(a) * cos(polar) * f, -cos(a) * cos(polar) * f, sin(polar)]), axis)
            return A(pos) + vals * scale

        g.grid(sample, 44, 17, col)

    g.grid(cap, 80, 24, 15)
    roll([0, -0.049, 1.981], [0.108, 0.081, 0.060], 11)
    for side in (-1, 1):

        def temple(u, t, side=side):
            a = 0.035 + 0.982 * u + 0.47 * t
            z = 1.918 + 0.014 * sin(pi * u) - 0.058 * u**3
            return A(
                [
                    side * (0.113 + 0.026 * t) * sin(a),
                    0.031 - (0.141 + 0.018 * sin(pi * t)) * cos(a),
                    mix(z, 2.026 - 0.03 * u, t),
                ]
            )

        g.grid(temple, 26, 12, 15, reverse=side < 0)
    roll([0, 0.139, 1.929], [0.115, 0.085, 0.122], 15, 2)
    for s in (-1, 1):
        roll([s * 0.099, 0.042, 1.947], [0.052, 0.115, 0.072], 11)
        roll(
            [s * 0.051, 0.102, 2.046 if festive else 2.003],
            [0.06 if festive else 0.075, 0.086, 0.063 if festive else 0.055],
            11,
            1,
        )
        g.tube(
            lambda t, s=s: A([s * (0.109 + 0.011 * sin(pi * t)), 0.001 - 0.029 * t, 1.93 - 0.09 * t]),
            0.006,
            11,
        )
    roll([0, 0.085, 2.056 if festive else 2.01], [0.024, 0.07, 0.041], 13 if festive else 4)
    if anime:
        g.p = [(p - [0, 0.039, 1.878]) * [1.178, 1.132, 1.182] + [0, 0.042, 1.886] for p in g.p]
    g.weights = [{"Head": 1.0}] * len(g.p)
    obj = save(g, key, tex)
    if anime:
        hair.bind(obj)
        return  # Pins share a single slot fitted by HeadwearFit.
    g = Garment()
    g.tube(lambda t: A([-0.174 + 0.346 * t, 0.083, 1.984 + 0.063 * t]), 0.005, 5)
    for s in (-1, 1):
        g.gem(A([s * 0.171, 0.083, 2.016 + s * 0.031]), A([0.012, 0.012, 0.012]), 12)
    for i in range(4 if festive else 1):
        c = A([0.132 + 0.024 * sin(i * 3.1), -0.027 + 0.023 * i, 1.984 + 0.034 * sin(2 * i)])
        r = 0.036 if i == 0 else 0.025
        for j in range(6):
            a = j * pi / 3
            g.gem(
                c + A([r * 0.71 * sin(a), -0.003, r * 0.71 * cos(a)]),
                A([r * 0.426, 0.012, r * 0.435]),
                7 if i % 2 == 0 else 1,
            )
        g.gem(c + [0, -0.012, 0], A([0.012, 0.008, 0.012]), 5)
    if festive:
        for j in range(3):
            p = A([0.158 + 0.009 * j, -0.026 + 0.016 * j, 1.964])
            g.tube(lambda t, j=j, p=p: p + [0.008 * t, 0, -(0.081 + 0.013 * j) * t], 0.0017, 5)
            for n in range(3):
                g.gem(
                    p + [0.004, 0, -0.026 * (n + 1) - 0.011 * j], A([0.006, 0.006, 0.012]), 6 if n % 2 else 7
                )
    g.weights = [{"Head": 1.0}] * len(g.p)
    save(g, key + "Pins", tex)


def sandals(tex, height=0.201, name="TabiZori", thong=7):
    g = Garment()
    for s in (-1, 1):
        start = len(g.p)

        def foot(a, z, pad=0, s=s):
            levels = [0, 0.035, 0.052, 0.071, 0.094, 0.116, 0.132]
            x = np.interp(z, levels, [0.061, 0.061, 0.061, 0.056, 0.049, 0.046, 0.044])
            toe = np.interp(z, levels, [-0.181, -0.179, -0.168, -0.119, -0.052, -0.014, 0])
            heel = np.interp(z, levels, [0.117, 0.117, 0.117, 0.116, 0.113, 0.108, 0.106])
            y = mix(toe, heel, (1 - cos(a)) * 0.5) - pad * cos(a)
            q = A([s * (0.217 - 0.25 * (y - 0.037) + (x + pad) * sin(a)), y, z])
            if z > 0.101:
                return mix(
                    q,
                    leg_ring(s, a, max(0.13, z), 0.008 + pad)[0] - [0, 0, max(0, 0.13 - z)],
                    ease((z - 0.101) / 0.029),
                )
            return q

        for hi, lo, tile, pad, n in [
            (height, 0.029, 1, 0, 29),
            (0.034, 0.004, 4, 0.004, 4),
            (0.013, 0.003, 10, 0.005, 2),
            (0.032, 0.028, 5, 0.005, 1),
        ]:
            g.grid(
                lambda u, v, hi=hi, lo=lo, pad=pad: foot(tau * u, mix(hi, lo, v), pad),
                40,
                n,
                tile,
                reverse=s < 0,
            )
        g.grid(
            lambda u, t, s=s: mix(foot(tau * u, 0.003, 0.005), A([s * 0.218, -0.019, 0.003]), t), 40, 2, 10
        )
        for k in (-1, 1):
            g.tube(
                lambda t, k=k: foot(
                    -0.34 * (1 - t) + k * 1.51 * t, 0.052 + 0.039 * sin(pi * t) - 0.017 * t, 0.004
                ),
                0.009,
                thong,
                steps=30,
            )
        g.tube(lambda t: foot(-0.34, 0.031 + 0.026 * t, 0.006), 0.007, thong)
        bone = "Left" if s > 0 else "Right"
        for i in range(start, len(g.p)):
            x, y, z = g.p[i]
            toe = ease((0.63 * (abs(x) - 0.25) - y - 0.058) / 0.104)
            shin = ease((z - 0.088) / 0.10)
            g.weights[i] = {
                bone + "Foot": (1 - toe) * (1 - shin),
                bone + "ToeBase": toe,
                bone + "Leg": (1 - toe) * shin,
            }
    return save(g, name, tex)


if __name__ == "__main__":
    for n in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)
    for key in ["Komon", "Furisode"]:
        tex = OUT / (key + ".png")
        long = key == "Furisode"
        robe("Meiji" + key, long, tex)
        for anime in (False, True):
            hairpiece(("Anime" if anime else "Human") + key + "Shimada", anime, long, tex)
    sandals(OUT / "Komon.png")
    # Toggle whole looks in the outliner without changing the object's bind coordinates.
    for key in ("Komon", "Furisode"):
        for prefix in ("Meiji", "Human", "Anime"):
            group = bpy.data.collections.new(prefix + " " + key)
            bpy.context.scene.collection.children.link(group)
            for obj in list(bpy.context.scene.objects):
                if obj.name.startswith(prefix + key):
                    for c in list(obj.users_collection):
                        c.objects.unlink(obj)
                    group.objects.link(obj)
            group.hide_viewport = group.hide_render = key == "Komon" or prefix == "Human"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(ROOT / "ArtSource/Wardrobe/Civilians/Meiji.blend"), compress=True
    )
