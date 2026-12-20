"""Build Japanese Admiral A/B/C from AnimeFemale.blend, with UMA_3.blend last."""

import json
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_meiji import pleats
from build_period import PeriodHair, hair
from build_redcoat import (
    ASSETS,
    A,
    Garment,
    bind_coattail,
    bind_skirt,
    block,
    brass,
    cos,
    cotton,
    ease,
    fabric_bow,
    fit_waist,
    lace_boots,
    mix,
    pi,
    piping,
    save,
    shape_arm,
    sin,
    skirt_guide,
    tau,
)
from build_uniform_fantasy import skin_patch

atlas = ASSETS / "AdmiralFabric.png"


def peaked_cap(source="admiral", name="AdmiralCap", navy="NavyJapan", crown=1.964):
    # The companion editor command reads the original naval cap slot, in UMA space.
    src = json.loads(Path(".artifacts", source, "cap.json").read_text())
    g = Garment()
    for v, uv in zip(src["vertices"], src["uv"]):
        z = v["z"]
        g.p.append((-v["x"], v["y"], z - 0.25 * max(0, z - crown)))
        g.uv.append((uv["x"], uv["y"]))
        g.weights.append({"Head": 1.0})
    g.f = A(src["submeshes"][0]["triangles"]).reshape(-1, 3)[:, ::-1].tolist()
    save(g, name, ASSETS.parent / "ImportedWardrobe" / navy / "Hat/BaseColor.png")


def sleeves(g, trim=None, *, layered=False):
    for s in (-1, 1):

        def arm(u, d, pad=0, s=s):
            a = tau * u
            r = np.interp(
                d,
                [-0.08, -0.031, 0.003, 0.06, 0.115, 0.177, 0.248, 0.302, 0.345, 0.416, 0.49, 0.565],
                [0.016, 0.071, 0.088, 0.087, 0.076, 0.071, 0.064, 0.06, 0.064, 0.059, 0.056, 0.056],
            )
            r += 0.0029 * cos(71 * d + 3 * a) * np.exp(-(((d - 0.315) / 0.077) ** 2))
            p = shape_arm(s, d, a, r + pad)
            p[2] -= 0.025 * ease((-d - 0.003) / 0.068)
            return p

        def band(z, end, pad, tile, rows=3, s=s):
            g.grid(lambda u, t: arm(u, mix(z, end, t), pad), 36, rows, tile, "arm", reverse=s < 0)

        if layered:
            # The tailored half sleeve and its fitted undersleeve supply the rest.
            band(-0.08, 0.010, 0, 0, 7)
        else:
            band(-0.08, 0.552, 0, 0, 36)
        band(0.521, 0.571, -0.004, 11)
        if not layered:
            band(0.535, 0.555, 0.003, 5)
        if trim is None:
            # Three narrow braids over a wider foundation, all in black silk.
            for start, width in ((0.356, 0.017), (0.391, 0.017), (0.426, 0.017), (0.460, 0.052)):
                band(start, start + width, 0.004, 6)
                for edge in (start, start + width):
                    piping(g, lambda u, edge=edge: arm(u, edge, 0.004), 0.0015, 12, "arm", 36)

        def yoke(u, t, s=s):
            neck = A([s * 0.054, 0.049 - 0.094 * (u - 0.5), 1.692])
            p = mix(neck, arm((u - 0.5) * 0.235, 0.031, 0.006), t)
            p[2] += 0.027 * sin(pi * t) - 0.009 * (2 * u - 1) ** 2
            return p

        g.grid(yoke, 10, 12, 0, "arm", reverse=s < 0)
        for side in (0, 1):
            g.grid(lambda u, t, side=side: yoke(side, u) - A([0, 0, 0.048 * t]), 12, 3, 0, "arm")
        if trim:
            trim(g, s, arm, yoke)


def jacket(g, dress, tailoring=None, hem_lift=0):
    waist = 1.318

    def body(a, z, pad=0):
        p = cotton(a, z, 0.006 + pad)
        p[1] += 0.013 * cos(a) * ease((1.514 - z) / 0.09) * ease((z - 1.27) / 0.09)
        if z < waist:
            # Close over the top pleats, leaving space for the returns.
            free = ease(((1.299 - z) / 0.54 - 0.133) / 0.316)
            p = mix(p, skirt_guide(a, z, False, 0.014 + 0.018 * free + pad), ease((waist - z) / 0.039))
        return p

    def end(a):
        if dress:
            return 1.302
        return 1.197 + hem_lift - 0.011 * (1 - cos(a)) + 0.023 * max(0, 1 - abs(np.arctan2(sin(a), cos(a))) / 0.138)

    g.grid(lambda u, t: body(tau * u, mix(1.699, end(tau * u), t)), 80, 26 if dress else 34, 0)
    if not dress:
        piping(g, lambda u: body(tau * u, end(tau * u), 0.001), 0.0026, 5, steps=80)
    if tailoring:
        return tailoring(g, body, end, dress)
    # Concealed placket and darts, with shallow welt pockets on either side.
    piping(g, lambda t: body(0, mix(1.68, end(0), t), 0.002), 0.0024, 5, steps=34)
    for s in (-1, 1):
        piping(
            g,
            lambda t, s=s: body(s * (0.91 - 0.20 * t), mix(1.616, end(0.71), t), 0.001),
            0.0017,
            5,
            steps=28,
        )
        if not dress:

            def welt(u, t, s=s):
                return body(s * (0.46 + 0.89 * u), 1.276 - 0.007 * u - 0.018 * t, 0.006 + 0.003 * sin(pi * t))

            g.grid(welt, 16, 3, 7, reverse=s < 0)
            piping(g, lambda u: welt(u, 0.02), 0.0025, 5, steps=16)
    edge = len(g.p)

    def collar(a, t):
        return A([(0.074 + 0.010 * t) * sin(a), 0.049 - (0.072 + 0.016 * t) * cos(a), 1.722 - 0.052 * t])

    g.grid(lambda u, t: collar(tau * u, t), 48, 6, 0)
    for t in (0, 1):
        piping(g, lambda u, t=t: collar(tau * u, t), 0.0026, 5, steps=48)
    for s in (-1, 1):
        brass(g, collar(s * 0.249, 0.34) + [0, -0.002, 0], 0.0082)

    if dress:

        def sash(u, t):
            return body(tau * u, 1.347 - 0.057 * t, 0.009)

        g.grid(sash, 72, 8, 7)
        for v in (0, 1):
            piping(g, lambda u, v=v: sash(u, v), 0.0022, 12, steps=72)
        center = sash(0, 0.5) + [0, -0.005, 0]
        block(g, center, 0, (0.050, 0.012, 0.032), 4)
        block(g, center + [0, -0.007, 0], 0, (0.042, 0.005, 0.024), 7)
        brass(g, center + [0, -0.011, 0], 0.009)
        start = len(g.p)
        p = body(pi, waist, 0.018)
        fabric_bow(g, p, 0.104, 7, 0.103)
        for j in range(start, len(g.p)):
            g.p[j][1] = 2 * p[1] - g.p[j][1] + 0.39 * max(0, waist - g.p[j][2])
            g.weights[j] = {"LowerBackAdjust": 0.78, "LowerBack": 0.22}
    fit_waist(g, waist, 0.022)
    sleeves(g)
    return edge


def day_dress():
    g = Garment()
    jacket(g, True)
    first = len(g.p)
    hem = 0.49

    def guide(a, z, western=False, pad=0):
        p = skirt_guide(a, z, False, pad)
        loose = ease((1.086 - z) / 0.50)
        hip = np.exp(-(((z - 1.055) / 0.19) ** 2)) * ease((1.26 - z) / 0.08)
        p[0] += (0.009 * hip - 0.027 * loose) * sin(a)
        p[1] += 0.047 * loose * cos(a) + 0.018 * hip * max(0, cos(a))
        return p

    for i in range(8):

        def panel(u, t, pad=0, i=i):
            a = tau * (i + u - 0.5) / 8
            z = mix(1.325, hem - 0.012 * max(0, -cos(a)) + 0.004 * cos(8 * a), t)
            depth = 0.008 * cos(8 * a) + 0.003 * sin(16 * a)
            return guide(a, z, pad=pad + depth * ease((1.14 - z) / 0.44))

        g.grid(panel, 10, 32, 10, "skirt")
        for start, width, tile in ((0.905, 0.017, 7), (0.935, 0.031, 7), (0.985, 0.005, 15)):
            g.grid(
                lambda u, t, start=start, width=width: panel(u, start + width * t, 0.0027),
                10,
                2,
                tile,
                "skirt",
            )
        piping(g, lambda t: panel(0, t, 0.0007), 0.0016, 5, "skirt", 32)
    fit_waist(g, 1.318, 0.022, loose=range(first))
    obj = save(g, "AdmiralDress", atlas)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem - 0.04, top_z=1.21)


def gloves():
    g = Garment()

    def along(p):
        return (abs(p[:, 0]) - 0.175) * 0.71 + (1.621 - p[:, 2]) * 0.704

    for s in (-1, 1):
        skin_patch(g, along, 0.511, 1.15, lambda p, s=s: (s * p[:, 0] > 0.23) & (p[:, 2] > 0.87), 11, 0.0024)
    save(g, "AdmiralGloves", atlas)


def swept_hair():
    h = PeriodHair()
    h.shell()
    # Tuck the lower edge behind the ears and taper the nape into the tie.
    for p in h.vertices:
        k = ease((1.88 - p[2]) / 0.10)
        p[0] *= 1 - 0.18 * k
        p[1] += 0.042 * k
    for a in (-1, 1):
        angles = np.linspace(0.09, 1.29, 25)
        h.surface(
            A([[hair.crown(a * x, t * (1.47 + 0.27 * x)) for x in angles] for t in np.linspace(0.04, 1, 16)]),
            angles / 1.3,
        )
    # An off-centre part with tapered, swept bangs that clear the eyes.
    for s, count in ((-1, 6), (1, 4)):
        for j in range(count):
            t = j / (count - 1)
            tip = mix(0.01, 0.116, t) if s < 0 else mix(0.053, 0.120, t)
            z = 1.861 - 0.041 * t**3 + 0.009 * sin(1.9 * j)
            h.lock(
                [
                    (0.029, -0.037, 2.022, 0.011),
                    (0.025 + s * 0.047 * t, -0.094 + 0.026 * t, 1.974, 0.025),
                    (0.025 + s * (0.016 + 0.065 * t), -0.117 + 0.043 * t * t, 1.919, 0.023),
                    (s * tip * 0.9 + 0.008, -0.118 + 0.043 * t * t, z + 0.021, 0.014),
                    (s * tip, -0.111 + 0.039 * t * t, z, 0.0006),
                ],
                thickness=0.24,
            )
        for i in range(3):
            h.lock(
                [
                    (s * 0.09, -0.033, 1.972, 0.019),
                    (s * (0.12 + i * 0.007), -0.051 + i * 0.022, 1.895, 0.026),
                    (s * (0.113 + i * 0.009), -0.069 + i * 0.022, 1.824, 0.018),
                    (s * (0.102 + i * 0.013), -0.069 + i * 0.023, 1.760 + i * 0.012, 0.012),
                    (s * (0.088 + i * 0.020), -0.068 + i * 0.025, 1.702 + i * 0.018, 0.0004),
                ],
                normal=(s * 0.5, -1, 0),
            )
        for j in range(5):
            h.lock(
                [
                    (s * 0.091, 0.042 + 0.016 * j, 1.978, 0.028),
                    (s * (0.138 - 0.012 * j), 0.056 + 0.026 * j, 1.88, 0.033),
                    (s * (0.105 - 0.009 * j), 0.107 + 0.016 * j, 1.807, 0.035),
                    (s * 0.026, 0.181, 1.764, 0.018),
                    (s * 0.012, 0.19, 1.756, 0.008),
                ],
                normal=(s, 0.3, 0),
                thickness=0.57,
            )
    return h


def ponytail():
    h = swept_hair()
    for j in range(14):
        a = tau * j / 14
        x, y = sin(a), cos(a)
        h.lock(
            [
                (0.023 * x, 0.169 + 0.02 * y, 1.795, 0.015),
                (0.024 * x, 0.192 + 0.02 * y, 1.756, 0.017),
                (0.044 * x, 0.228 + 0.032 * y, 1.691, 0.024),
                (0.063 * x, 0.253 + 0.039 * y, 1.562, 0.033),
                (0.069 * x + 0.014, 0.277 + 0.045 * y, 1.418, 0.029),
                (0.068 * x + 0.008, 0.287 + 0.039 * y, 1.34 + 0.021 * sin(a * 3), 0.021),
                (0.058 * x - 0.018, 0.285 + 0.038 * y, 1.249 + 0.058 * sin(a * 4), 0.0004),
            ],
            (x, y, 0),
            0.53,
        )
    angles = np.linspace(0, tau, 25)
    h.surface(
        A(
            [
                [
                    [0.042 * sin(a), 0.190 + 0.04 * cos(a) - 0.01 * t, 1.748 + 0.024 * t + 0.014 * cos(a)]
                    for a in angles
                ]
                for t in (0, 0.5, 1)
            ]
        ),
        angles / tau,
        True,
    )
    hair.bind(h.finish("AdmiralHair", ASSETS / "AdmiralHairColor.png"))


def mantle(name="AdmiralCape", fabric=atlas, winter_trim=None, *, ease_sleeve=None, reach_scale=1):
    g = Garment()
    reach = {"Left": {}, "Right": {}}
    # Half-pattern from collar to the open front, over the sleeve cap and round
    # to centre back. The side edge follows the upper arm in the neutral A pose.
    stops = [0, 0.18, 0.36, 0.49, 0.59, 0.72, 0.85, 1]
    rim = A(
        [
            [0.238, -0.119, 1.444],
            [0.308, -0.091, 1.446],
            [0.395, -0.056, 1.457],
            [0.452, 0.065, 1.475],
            [0.423, 0.161, 1.441],
            [0.312, 0.214, 1.385],
            [0.175, 0.221, 1.39],
            [0, 0.221, 1.372],
        ]
    )
    shoulder = A(
        [
            [0.112, -0.157, 1.593],
            [0.178, -0.159, 1.61],
            [0.240, -0.104, 1.642],
            [0.268, 0.059, 1.684],
            [0.244, 0.166, 1.658],
            [0.168, 0.185, 1.624],
            [0.093, 0.181, 1.608],
            [0, 0.181, 1.604],
        ]
    )

    if winter_trim:
        # Ease over the shoulder boards. Leave the arm openings above the elbow.
        shoulder[2:6, 2] += [0.019, 0.037, 0.025, 0.012]
        shoulder[2:6, 0] += [0.009, 0.012, 0.009, 0.004]
        rim[5:, 2] = [1.385, 1.38, 1.315]
        rim[5:, 1] += [0.01, 0.034, 0.011]

    def interp(u, points):
        return A([np.interp(u, stops, v) for v in points.T])

    for s in (-1, 1):

        def drape(u, t, s=s):
            a = mix(0.426, pi, u)
            base = A([0.078 * sin(a), 0.046 - 0.089 * cos(a), 1.707])
            edge = interp(u, rim)
            seam = interp(u, shoulder)
            f = min(1, t / 0.342)
            q = mix(base, seam, f)
            q[2] += (0.018 + 0.008 * sin(a)) * sin(f * pi)
            q[1] -= 0.03 * sin(f * pi) * ease((0.44 - u) / 0.28)
            if t > 0.342:
                f = (t - 0.342) / 0.658
                q = mix(seam, edge, f)
                q[1] -= 0.036 * sin(pi * f) * ease((0.412 - u) / 0.34)
                q[2] += 0.026 * sin(pi * f) * ease((u - 0.12) / 0.25) * ease((0.85 - u) / 0.22)
            q += A([sin(a), -cos(a), 0]) * (0.011 * t**1.4 * cos(12 * pi * u))
            q[1] += 0.042 * ease((u - 0.58) / 0.18) * ease((1 - u) / 0.12) * ease(t / 0.36)
            q[1] += 0.022 * ease((u - 0.61) / 0.19) * ease((1 - u) / 0.11) * ease((t - 0.27) / 0.65)
            q[0] += 0.021 * ease((u - 0.35) / 0.1) * ease((0.63 - u) / 0.12) * ease((t - 0.56) / 0.40)
            if winter_trim:
                q[2] += 0.026 * ease((u - 0.21) / 0.20) * ease((0.815 - u) / 0.2) * ease((0.22 - t) / 0.20)
                q[2] += 0.018 * ease((u - 0.15) / 0.23) * ease((0.83 - u) / 0.22) * sin(pi * min(1, t / 0.38))
            if ease_sleeve:
                ease_sleeve(q)
            q[0] *= s
            return q

        def surface(fn, cols, rows, tile, lined=False, s=s):
            start = len(g.p)

            def point(u, t):
                a, height = fn(u, t)
                p = drape(a, height)
                if tile == 1:
                    p += A([-s * 0.013, -0.007, 0]) * (1 - u) * ease(t / 0.34)
                return p

            g.grid(point, cols, rows, tile, reverse=s < 0)
            for j in range(start, len(g.p)):
                u, t = fn(((j - start) % (cols + 1)) / cols, ((j - start) // (cols + 1)) / rows)
                if lined:
                    g.lining[j] = (1, 0)
                # The front and side wings follow the sleeve. Back gores use
                # three independent chains. Match weights across the central seam.
                arm = ease((u - 0.13) / 0.43) * ease((0.912 - u) / 0.231)
                attached = ease((t - 0.131) / 0.27)
                front = 1 - ease((u - 0.50) / 0.26)
                side = "Left" if s > 0 else "Right"
                w = {
                    "Spine1": 1 - attached,
                    side + "Arm": attached * arm,
                    "Spine": attached * (1 - arm) * front,
                }
                back = attached * (1 - arm) * (1 - front)
                central = ease((u - 0.746) / 0.254)
                step = np.clip((t - 0.333) * 3.45, 0, 2)
                for label, share in (("Back", central), (side, 1 - central)):
                    for k in range(3):
                        w[name + "Outer" + label + str(k + 1)] = back * share * max(0, 1 - abs(k - step))
                g.weights[j] = w
                # Let the opening slip out past the elbow on a forward reach.
                lift = ease((0.49 - u) / 0.49) * ease((t - 0.035) / 0.69)
                fold = ease((u - 0.49) / 0.17) * ease((0.90 - u) / 0.14) * ease((t - 0.28) / 0.54)
                reach[side][j] = A([s * 0.115, 0.115, 0.068]) * lift * reach_scale + A([s * 0.04, 0, 0.022]) * fold

        surface(lambda u, t: (u, t), 56, 25, 8, True)
        # Fold the wine-red facing out along the open edges.
        surface(lambda u, t: (-0.016 * (1 - u) * ease(t / 0.43), t), 5, 25, 1)
        surface(lambda u, t: (u, 1 + 0.018 * t), 56, 2, 5)
        if winter_trim:
            winter_trim(g, s, drape)
        else:
            brass(g, drape(0.036, 0.153) + [0, -0.009, 0], 0.011)
    obj = g.save(name, fabric)
    obj.shape_key_add(name="Basis")
    for side, deltas in reach.items():
        shape = obj.shape_key_add(name="AdmiralReach" + side)
        for i, delta in deltas.items():
            shape.data[i].co = g.p[i] + delta
    rig = obj.find_armature()
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for side, x in (("Back", 0), ("Left", 0.18), ("Right", -0.18)):
        parent = rig.data.edit_bones["Spine1"]
        for j in range(3):
            bone = rig.data.edit_bones.new(name + "Outer" + side + str(j + 1))
            bone.head = (x, 0.18 + j * 0.017, 1.612 - 0.111 * j)
            bone.tail = (x, 0.197 + j * 0.017, 1.501 - 0.111 * j)
            bone.parent = parent
            bone.use_connect = j > 0
            parent = bone
    bpy.ops.object.mode_set(mode="OBJECT")


def inset_tiles(prefix, patterned=()):
    # Reserve tile 5 for the cape reverse (shader offsets UV by +.25,+.25).
    # Keep narrow trims away from their neighbours at coarse mip levels.
    for obj in bpy.data.objects:
        if not obj.name.startswith(prefix) or obj.name in (prefix + "Hair", prefix + "Cap"):
            continue
        for corner in obj.data.uv_layers["Atlas"].data:
            u, v = corner.uv
            col, row = int(4 * u), int(4 * (1 - v))
            tile = 4 * row + col
            if tile == 5:
                row += 1
            margin = 0.15 if tile in (5, 6, 7, 9, 12, 14, 15) else 0.035
            if tile in patterned:
                margin = 0.012
            corner.uv = (
                (col + margin + (4 * u - col) * (1 - 2 * margin)) / 4,
                1 - (row + margin + (4 * (1 - v) - tile // 4) * (1 - 2 * margin)) / 4,
            )


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    pleats(False, slot="AdmiralSkirt", fabric=atlas, stripes=((0.902, 0.022, 7), (0.948, 0.026, 7)))
    tunic = Garment()
    hem = jacket(tunic, False)
    bind_coattail(save(tunic, "AdmiralTunic", atlas), tunic, hem, "AdmiralSkirt")
    day_dress()
    lace_boots("AdmiralHeels", atlas, heel=0.037)
    gloves()
    ponytail()
    peaked_cap()
    mantle()
    inset_tiles("Admiral")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/JapaneseAdmiral.blend"), compress=True
    )
