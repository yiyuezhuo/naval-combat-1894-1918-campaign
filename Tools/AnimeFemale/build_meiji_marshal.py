"""Author the three Meiji Marshal variations on AnimeFemale.blend and the neutral UMA body."""

import json
import sys
from pathlib import Path
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_admiral import jacket, sleeves
from build_period import PeriodHair, hair, atlas_uv
from build_redcoat import (
    ASSETS,
    A,
    Garment,
    bind_skirt,
    block,
    brass,
    cos,
    ease,
    fit_waist,
    mix,
    pi,
    piping,
    save,
    shape_arm,
    sin,
    skirt_guide,
    tau,
    weights,
)

prefix = "MeijiMarshal"
atlas = ASSETS / (prefix + "Fabric.png")
src = Path(".artifacts/marshal")


class Uniform(Garment):
    def __init__(self):
        super().__init__()
        self.reverse_ranges = []

    def lined(self, *args, **kwargs):
        # The fabric shader offsets reverse faces from navy tile 0 to scarlet 13.
        start = len(self.p)
        self.grid(*args, **kwargs)
        self.reverse_ranges.append((start, len(self.p)))

    def finish(self, key):
        lined = np.zeros((len(self.p), 2), dtype="f")
        for start, end in self.reverse_ranges:
            lined[start:end, 0] = 1
        self.lining = lined
        for i, (u, v) in enumerate(self.uv):
            x, y = u * 4, (1 - v) * 4
            k = int(x) + 4 * int(y)
            if k not in (8, 9, 12):
                self.uv[i] = atlas_uv(k, 0.08 + 0.84 * (x % 1), 0.08 + 0.84 * (y % 1))
        return self.save(prefix + key, atlas)


def kepi(tilted):
    # Keep the original star, visor and woven band. The last nine balls of
    # the ArmyCommand plume are replaced by tapered, swept feather vanes.
    model = json.loads((src / "cap.json").read_text())
    g = Garment()
    end = len(model["vertices"]) - 9 * 15 * 7
    assert end > 0 and max(v["z"] for v in model["vertices"][:end]) < 2.02
    for p, uv in zip(model["vertices"][:end], model["uv"][:end]):
        g.p.append(A([-p["x"], p["y"], 1.91 + 0.83 * (p["z"] - 1.91)]))
        g.uv.append((uv["x"], uv["y"]))
    tris = A(model["submeshes"][0]["triangles"]).reshape(-1, 3)
    g.f = tris[tris.max(axis=1) < end, ::-1].tolist()
    for i in range(27):
        a = i * tau / 27

        def vane(u, t, a=a, i=i):
            length = 0.153 + 0.019 * sin(3 * a) + 0.017 * cos(7 * a)
            sweep = t * t
            r = 0.004 + 0.054 * t**1.32
            w = (0.00025 + 0.013 * sin(pi * t) ** 0.74) * (1 - 0.47 * t)
            return A(
                [
                    r * sin(a) + w * (2 * u - 1) + (0.026 + 0.045 * cos(3 * a)) * sweep,
                    -0.107 + 0.076 * sweep + r * cos(a) - 0.004 * sin(pi * u),
                    1.956 + length * sin(1.85 * t) + 0.015 * t * cos(a) - 0.009 * abs(2 * u - 1) * t,
                ]
            )

        start = len(g.p)
        g.grid(vane, 4, 12, 0)
        for j in range(13):
            for k in range(5):
                g.uv[start + j * 5 + k] = ((0.645 if j < 3 + i % 3 else 0.708) + 0.004 * k, 0.17 + 0.005 * j)
    for p in g.p:
        if tilted:
            x, y, z = p - [0, 0.025, 1.905]
            p[:] = [
                0.034 + 0.88 * x * cos(0.31) + z * sin(0.31),
                0.028 + 0.92 * y,
                1.91 - 0.88 * x * sin(0.31) + z * cos(0.31),
            ]
    g.weights = [{"Head": 1} for _ in g.p]
    save(
        g,
        prefix + ("TiltCap" if tilted else "Cap"),
        ASSETS.parent / "ImportedWardrobe/ArmyCommand/Oyama/Cloth.png",
    )


def breeches():
    # Retain the joined crotch and deformation weights of the infantry block.
    model = json.loads((src / "breeches.json").read_text())
    names = {v["hash"]: v["name"] for v in model["umaBones"]}
    g = Uniform()
    offset = 0
    remap = {}
    for j, (p, c) in enumerate(zip(model["vertices"], model["ManagedBonesPerVertex"])):
        ws = {
            names[model["boneNameHashes"][w["m_BoneIndex"]]]: w["m_Weight"]
            for w in model["ManagedBoneWeights"][offset : offset + c]
        }
        offset += c
        x, y, z = -p["x"], p["y"], p["z"]
        if z < 0.477:
            continue
        # Ease the outer thigh while fitting the cuff inside the boot shaft.
        s = 1 if x >= 0 else -1
        h = [0.47, 0.56, 0.63, 0.72, 0.85, 1.02]
        cx = np.interp(z, h, [0.176, 0.163, 0.153, 0.143, 0.128, 0.116])
        cy = np.interp(z, h, [0.064, 0.048, 0.031, 0.016, 0.01, 0.007])
        taper = ease((0.65 - z) / 0.085)
        puff = np.exp(-(((z - 0.861) / 0.137) ** 2)) * ease((1.06 - z) / 0.13)
        dx = abs(x) - cx
        dx *= 1 - 0.28 * taper + 0.21 * puff * ease((dx + 0.03) / 0.096)
        y = cy + (y - cy) * (1 - 0.29 * taper + 0.10 * puff)
        y += 0.003 * sin(101 * z + s * x * 30) * ease((0.86 - z) / 0.16)
        if z < 0.558:
            z = 0.517 + 0.041 * (z - 0.477) / 0.081
        if z > 1.24:
            z += 0.029 * ease((z - 1.24) / 0.055)
        remap[j] = len(g.p)
        g.p.append(A([s * (cx + dx), y, z]))
        g.uv.append(atlas_uv(2, 0.5 + x * 1.5, (1.34 - z) / 0.9))
        g.weights.append(ws)
    for f in A(model["submeshes"][0]["triangles"]).reshape(-1, 3):
        if all(i in remap for i in f):
            g.f.append([remap[i] for i in f[::-1]])
    # Keep the waistband under the tails when waist DNA pinches the belt.
    fit_waist(g, 1.318, 0.022)
    for q in g.p:
        k = ease((q[2] - 1.132) / 0.141)
        q[0] *= 1 - 0.114 * k
        q[1] = 0.01 + (q[1] - 0.01) * (1 - 0.092 * k)
    g.finish("Breeches")


def collar(g):
    def neck(a, t, pad=0):
        z = 1.727 - 0.059 * t - 0.011 * max(0, cos(a)) ** 15
        return A([(0.072 + 0.014 * t + pad) * sin(a), 0.048 - (0.075 + 0.019 * t + pad) * cos(a), z])

    g.grid(lambda u, t: neck(tau * u, t), 56, 5, 1)
    for t in (0, 1):
        piping(g, lambda u, t=t: neck(tau * u, t), 0.0019, 4, steps=56)
    for s in (-1, 1):
        g.grid(
            lambda u, t, s=s: neck(s * (0.066 + 1.32 * u), 0.088 + 0.79 * t, 0.0025), 20, 6, 8, reverse=s < 0
        )
        piping(g, lambda t, s=s: neck(0.043 * s, t, 0.001), 0.0016, 4, steps=7)


def epaulette(g, s):
    # An oval bullion pad, its narrow shoulder strap and a row of free fringes.
    start = len(g.p)

    def pad(a, r, z):
        x = 0.191 + 0.065 * r * sin(a)
        return A([s * x, 0.049 - 0.070 * r * cos(a), z - 0.17 * (x - 0.19)])

    g.grid(lambda u, t: pad(tau * u, t, 1.72 - 0.013 * t * t), 32, 5, 4)
    g.grid(lambda u, t: pad(tau * u, 1, 1.709 - 0.015 * t), 32, 2, 15)
    for z in (1.709, 1.697):
        piping(g, lambda u, z=z: pad(tau * u, 1, z), 0.003, 4, steps=32)
    g.grid(
        lambda u, t: A(
            [
                s * (0.075 + 0.12 * t),
                0.05 + 0.079 * (u - 0.5),
                1.706 + 0.015 * sin(pi * t) - 0.004 * (2 * u - 1) ** 2,
            ]
        ),
        8,
        10,
        4,
    )
    for a in np.linspace(-0.59, pi + 0.58, 22):
        g.grid(
            lambda u, t, a=a: (
                pad(a, 1 + 0.095 * t, 1.698 - 0.052 * t) + A([0.005 * sin(tau * u), 0.005 * cos(tau * u), 0])
            ),
            5,
            2,
            4,
        )
    for i in range(start, len(g.p)):
        p = g.p[i]
        k = ease((abs(p[0]) - 0.071) / 0.114)
        g.weights[i] = {"Spine1": 1 - 0.78 * k, ("Left" if s > 0 else "Right") + "Shoulder": 0.78 * k}


def sash(g, body):
    # Two bias-cut lengths follow the curved chest and back. Join them over
    # the shoulder under the epaulette, with a line of ivory near each edge.
    def strip(u, t, rear):
        z = mix(1.653, 1.312, t)
        target = mix(0.107, -0.094, t) + 0.085 * (u - 0.5)
        a = np.arcsin(np.clip(target / body(pi / 2, z)[0], -0.966, 0.966))
        p = body(pi - a if rear else a, z, 0.011)
        p[1] += (-1 if not rear else 1) * 0.0025 * sin(pi * u)
        return p

    def bridge(u, t):
        a = pi * t
        p = mix(strip(u, 0, False), strip(u, 0, True), 0.5 - 0.5 * cos(a))
        p[2] += (0.049 + 0.011 * u) * sin(a)
        return p

    for path, rows, rev in (
        (lambda u, t: strip(u, t, False), 33, False),
        (lambda u, t: strip(u, t, True), 33, True),
        (bridge, 14, True),
    ):
        g.grid(path, 10, rows, 7, reverse=rev)
        for u in (0.077, 0.923):
            piping(g, lambda t, u=u, path=path: path(u, t), 0.0032, 2, steps=rows)


def decoration(g, body):
    def medals(u, t):
        return body(0.453 + 0.373 * u, 1.596 - 0.025 * t, 0.017)

    g.grid(medals, 16, 3, 12)
    for t in (0, 1):
        piping(g, lambda u, t=t: medals(u, t), 0.0015, 4, steps=15)
    # Silver rays, a gold inner ring and red enamel.
    p = body(0.643, 1.514, 0.025)

    def order(u, t):
        a = tau * u
        r = t * (0.045 if round(32 * u) % 2 == 0 else 0.029)
        x = r * sin(a)
        z = r * cos(a)
        return p + [x, 0.425 * x + 0.32 * z - 0.011 * (1 - t), z]

    g.grid(order, 32, 2, 2)
    brass(g, p + [0, -0.012, 0], 0.018)
    g.gem(p + [0, -0.021, 0], A([0.012, 0.004, 0.012]), 1)


def trim(g, s, arm, kind):
    if kind == "B" and s < 0:
        return
    if kind == "C":

        def puff(u, t):
            r = 0.018 + 0.032 * sin(pi * t) ** 0.66 + 0.006 * cos(9 * tau * u + 2 * t)
            return arm(u, mix(-0.027, 0.172, t), r * ease(t / 0.23))

        g.grid(puff, 52, 13, 0, "arm", reverse=s < 0)
        g.grid(lambda u, t: arm(u, 0.165 + 0.025 * t, 0.018 - 0.01 * t), 38, 3, 3, "arm", reverse=s < 0)
    for d in (0.507, 0.536):
        g.grid(lambda u, t, d=d: arm(u, d + 0.009 * t, 0.004), 32, 2, 4, "arm", reverse=s < 0)
    for k in (-1, 1):

        def loop(t, k=k):
            a = 0.131 + k * 0.129 * sin(pi * t) ** 1.27
            return arm(a, 0.505 - 0.105 * sin(pi * t) + 0.019 * sin(tau * t), 0.004)

        piping(g, loop, 0.0038, 4, "arm", 20)


def uniform(g, body, end, dress, kind):
    # The lower buttons sit underneath the sash at its crossing points.
    for s in (-1, 1):
        for z in (1.624, 1.559, 1.495, 1.431, 1.37):
            a = s * 0.435
            if s > 0 and z == 1.495:
                continue
            if abs(body(a, z)[0] - mix(0.107, -0.094, (1.653 - z) / 0.341)) < 0.052:
                continue
            brass(g, body(a, z, 0.005), 0.009)
        piping(
            g, lambda t, s=s: body(s * mix(0.72, 0.53, t), mix(1.615, 1.323, t), 0.001), 0.0015, 3, steps=26
        )
    collar(g)
    sash(g, body)
    decoration(g, body)

    def belt(u, t, pad=0):
        top, depth = {"A": (1.35, 0.062), "B": (1.407, 0.129), "C": (1.345, 0.05)}[kind]
        return body(tau * u, top - depth * t, 0.017 + pad)

    g.grid(belt, 72, 8, 3 if kind != "C" else 0)
    if kind == "B":
        for t in (0.012, 0.272, 0.531, 0.791):
            g.grid(lambda u, v, t=t: belt(u, t + 0.18 * v, 0.002), 72, 3, 4)
    else:
        for t in (0, 1):
            piping(g, lambda u, t=t: belt(u, t), 0.0021, 4 if kind == "A" else 3, steps=72)
    if kind == "A":
        center = belt(0, 0.5, 0.005)
        block(g, center, 0, (0.081, 0.012, 0.046), 4)
        g.gem(center + [0, -0.006, 0], A([0.028, 0.011, 0.028]), 15)
        brass(g, center + [0, -0.013, 0], 0.02)
    elif kind == "C":
        brass(g, belt(0, 0.5, 0.005), 0.01)
    fit_waist(g, 1.318, 0.022)
    sleeves(g, lambda g, s, arm, yoke: trim(g, s, arm, kind))
    for s in (-1, 1):
        epaulette(g, s)


def hanging_sleeve(g):
    # Four gravity-corrected anchors in VesperPanelMotion. The fitted sleeve
    # beneath it is left intact, including its glove overlap.
    rig = hair.RIG
    ds = [0.111, 0.278, 0.399, 0.535]
    names = [prefix + "FurisodeOuterRightSleeve" + str(i + 1) for i in range(4)]
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for i, (name, d) in enumerate(zip(names, ds)):
        bone = rig.data.edit_bones.new(name)
        bone.head = shape_arm(-1, d, 0, 0)
        bone.tail = bone.head.copy()
        bone.tail.z -= 0.08
        bone.parent = rig.data.edit_bones["Right" + ("Arm" if i < 2 else "ForeArm")]
    bpy.ops.object.mode_set(mode="OBJECT")

    def panel(sample, n, m, tile, offset=0):
        start = len(g.p)
        binding = []

        def vertex(x, y):
            u, t = sample(x, y)
            a = tau * u
            d = mix(-0.053, 0.545, t)
            r = np.interp(t, [0, 0.14, 0.32, 0.64, 1], [0.049, 0.102, 0.094, 0.086, 0.078])
            q = shape_arm(-1, d, a, r + offset)
            drop = ease((t - 0.10) / 0.335) * ((1 - cos(a)) * 0.5) ** 1.42
            q += drop * A(
                [
                    -0.009 - 0.135 * t + 0.005 * sin(a),
                    0.063 - 0.031 * sin(a) + 0.014 * sin(t * 10),
                    -0.586 + 0.094 * t - 0.008 * sin(t * pi) - offset,
                ]
            )
            along = np.interp(d, ds, range(4))
            k = ease((drop - 0.036) / 0.28) * ease((d - 0.046) / 0.095)
            ws = {b: v * (1 - k) for b, v in weights(shape_arm(-1, d, 0, 0), "arm").items()}
            for i, b in enumerate(names):
                ws[b] = k * max(0, 1 - abs(i - along))
            binding.append(ws)
            return q

        (g.lined if tile == 0 else g.grid)(vertex, n, m, tile, "arm")
        g.weights[start:] = binding

    panel(lambda u, t: (u, t), 64, 38, 0)
    for i in range(3):
        edge = 0.967 - 0.043 * i
        turn = 0.043 + 0.027 * i
        panel(lambda u, t: ((u - 0.5) * (1 - 2 * turn) + 0.5, edge + 0.019 * t), 58, 2, 4, 0.003)
        for s in (-1, 1):
            panel(lambda u, t: (0.5 + s * (turn + 0.008 * u), mix(0.31, edge, t)), 2, 26, 4, 0.0033)


def coat_tails(g):
    def guide(a, z, western=False, pad=0):
        t = ease((1.17 - z) / 0.82)
        return skirt_guide(a, z, False, pad + 0.008) + A([0.018 * t * sin(a), 0.017 * t, 0])

    for side in (-1, 1):

        def tail(u, t):
            lead = 0.143 + 0.78 * ease(t / 0.61) + 0.61 * t
            a = side * mix(lead, pi + 0.015 - 0.163 * t**4, u)
            z = mix(1.326, 0.336 + 0.206 * u**0.81, t)
            return guide(a, z, pad=0.009 * sin(5 * pi * u) * t)

        g.lined(tail, 32, 41, 0, "skirt", reverse=side < 0)
        piping(g, lambda t: tail(0, t), 0.0045, 4, "skirt", 41)
        piping(g, lambda u: tail(u, 1), 0.0028, 4, "skirt", 32)
    return guide, 0.306


def wrap(g):
    def guide(a, z, western=False, pad=0):
        k = ease((1.162 - z) / 0.32)
        q = skirt_guide(a, z, False, pad + 0.005)
        r = 0.244 + 0.014 * ease((0.89 - z) / 0.67) + pad
        fold = 0.004 * cos(11 * a + z)
        floor = A([(r + fold) * sin(a), 0.024 - (0.187 + pad + fold) * cos(a), z])
        return mix(q, floor, k)

    # Tie the sash at the outer edge of the obi.
    def knot(u, t):
        a = -1.265 + 0.338 * (u - 0.5) + 0.054 * sin(t * pi)
        z = mix(1.397, 1.133, t)
        return guide(a, z, pad=0.047 + 0.016 * sin(2 * pi * u + 0.8 * t) + 0.006 * t)

    g.grid(knot, 14, 12, 6, "skirt")
    g.gem(knot(0.49, 0.24), A([0.035, 0.046, 0.041]), 1, "skirt")
    # A continuous underlap, with only the exposed front gore in red.
    for a, b, tile, n in ((-0.078, 1.36, 1, 18), (1.36, tau - 0.078, 0, 60)):
        g.grid(lambda u, t: guide(mix(a, b, u), mix(1.311, 0.271, t)), n, 32, tile, "skirt")

    def overlap(u, t):
        a = mix(-0.59 + 0.049 * sin(6 * t) + 1.87 * max(0, (t - 0.654) / 0.346) ** 1.55, 1.565, u)
        z = mix(1.305, 0.279, t)
        return guide(a, z, pad=0.010)

    g.grid(overlap, 35, 50, 9, "skirt")
    piping(g, lambda t: overlap(0, t), 0.0037, 4, "skirt", 55)
    piping(g, lambda u: overlap(u, 1), 0.003, 4, "skirt", 16)
    return guide, 0.272


def bell(g):
    def guide(a, z, western=False, pad=0):
        k = ease((1.26 - z) / 0.73)
        return skirt_guide(a, z, True, pad + 0.028 * k + 0.011 * cos(18 * a + 0.6) * k)

    def skirt(u, t, extra=0):
        a = tau * u
        return guide(a, mix(1.32, 0.619 + 0.008 * cos(9 * a) + 0.005 * cos(18 * a), t), pad=extra)

    g.grid(skirt, 108, 24, 14, "skirt")
    g.grid(lambda u, t: skirt(u, 0.899 + 0.036 * t, 0.003), 108, 2, 1, "skirt")
    for j in range(9):

        def petal(u, t):
            w = 2 * u - 1
            a = (j + 0.5 * w * (1.12 - 0.13 * t**4)) * tau / 9
            hem = 0.754 + 0.051 * w * w + 0.104 * (1 - np.sqrt(max(0, 1 - w * w))) + 0.016 * abs(w)
            return guide(a, mix(1.316, hem, t), pad=0.012 + 0.012 * (1 - w * w) * t + 0.008 * u)

        g.grid(petal, 16, 18, 0, "skirt")
        for u in (0, 1):
            piping(g, lambda t: petal(u, 0.103 + 0.897 * t), 0.0037, 4, "skirt", 18)
        piping(g, lambda u: petal(u, 1), 0.004, 4, "skirt", 16)
    return guide, 0.615


def peplum(g, bell):
    for s in (-1, 1):

        def flap(u, t):
            a = s * mix(0.21 * t if bell else 0.005, pi, u)
            z = mix(1.31, 1.224 - 0.016 * cos(a) if bell else 1.163, t)
            return skirt_guide(a, z, bell, 0.017 + (0.019 if bell else 0.005) * t)

        g.grid(flap, 46, 8, 0, "skirt", reverse=s < 0)
        piping(g, lambda u: flap(u, 1), 0.0038, 4 if bell else 3, "skirt", 46)
        if bell:
            piping(g, lambda t: flap(0, t), 0.0037, 4, "skirt", 10)


def outfit(kind, key):
    g = Uniform()
    jacket(g, True, lambda g, body, end, dress: uniform(g, body, end, dress, kind))
    if kind == "B":
        hanging_sleeve(g)
    first = len(g.p)
    guide, hem = {"A": coat_tails, "B": wrap, "C": bell}[kind](g)
    if kind != "A":
        peplum(g, kind == "C")
    fit_waist(g, 1.318, 0.022, loose=range(first))
    obj = g.finish(key)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem, top_z=1.21)


def swept_hair(kind):
    h = PeriodHair()
    h.shell()
    for j, a in enumerate(np.linspace(1.04, tau - 1.04, 21)):
        x, y = sin(a), -cos(a)
        knots = [
            [*hair.crown(a, phi), w]
            for phi, w in ((0.26, 0.009), (0.78, 0.027), (1.21, 0.029), (1.53, 0.029))
        ]
        if kind == "Bob":
            fall = 0.014 * sin(1.73 * j)
            knots.extend(
                [
                    [0.151 * x, 0.042 + 0.155 * y, 1.823, 0.036],
                    [0.171 * x + 0.01, 0.045 + 0.164 * y, 1.79 + fall, 0.031],
                    [0.156 * x - 0.006, 0.058 + 0.142 * y, 1.758 + fall, 0.023],
                    [0.152 * x - 0.013, 0.071 + 0.162 * y, 1.746 + fall, 0.012],
                    [0.181 * x, 0.084 + 0.174 * y, 1.778 + fall, 0.0006],
                ]
            )
        else:
            low = kind == "Bun"
            knots.extend(
                [
                    [0.135 * x, 0.071 + 0.143 * y, 1.832, 0.028],
                    [0.103 * x - 0.025 * low, 0.102 + 0.113 * y, 1.792 if low else 1.82, 0.029],
                    [0.059 * x - 0.071 * low, 0.146 + 0.064 * y, 1.79 if low else 1.861, 0.018],
                    [0.015 * x - 0.078 * low, 0.175, 1.787 if low else 1.913, 0.003],
                ]
            )
        h.lock(knots, normal=(x, y, 0), thickness=0.42)
    # A part just off centre, the longer arc ends clear of the near eyelid.
    for j, (a, end) in enumerate(
        [
            (-1.05, 2.19),
            (-0.84, 2.01),
            (-0.67, 1.92),
            (-0.48, 1.815),
            (-0.31, 1.735),
            (-0.16, 1.694),
            (0.056, 1.623),
            (0.57, 1.64),
            (0.76, 1.83),
            (0.98, 2.16),
        ]
    ):
        t = np.linspace(0, 1, 8)
        path = []
        for m, v in enumerate(t):
            ang = mix(0.23, a, v**1.54)
            phi = mix(0.19, end, v)
            q = hair.crown(ang, phi)
            q[1] -= (0.011 + 0.006 * sin(j * 2.1) + 0.009 * sin(v * pi)) * sin(phi)
            path.append([*q, [0.004, 0.012, 0.021, 0.024, 0.025, 0.021, 0.015, 0.0005][m]])
        h.lock(path, thickness=0.27)
    for s in (-1, 1):
        for j in (0, 1):
            path = [
                (0.089, -0.034, 1.962, 0.004),
                (0.117, -0.065, 1.913, 0.019),
                (0.119, -0.062, 1.863, 0.015),
                (0.111, -0.061, 1.817, 0.013),
                (0.108, -0.052, 1.778, 0.010),
                (0.115, -0.067, 1.742, 0.004),
                (0.103, -0.068, 1.727, 0.0003),
            ]
            h.lock(
                [
                    (s * (x + 0.008 * j), y + 0.012 * j, z + 0.024 * j, w * (1 - 0.45 * j))
                    for x, y, z, w in path
                ],
                normal=(s * 0.53, -1, 0),
                thickness=0.41,
            )
    if kind == "Ponytail":
        for j in range(18):
            a = j * tau / 18
            x, y = cos(a), sin(a)
            r = 0.024 + 0.006 * sin(j * 4)
            z = 1.372 + 0.088 * cos(3.1 * j) + 0.028 * sin(2 * j)
            h.lock(
                [
                    (0.019 * x, 0.158 + 0.02 * y, 1.898, 0.011),
                    (-0.048 + 0.042 * x, 0.223 + 0.039 * y, 1.942, r),
                    (-0.107 + 0.059 * x, 0.269 + 0.055 * y, 1.88, r * 1.24),
                    (-0.172 + 0.063 * x, 0.28 + 0.057 * y, 1.729, r * 1.3),
                    (-0.263 + 0.084 * x, 0.30 + 0.059 * y, 1.585 + 0.042 * x, r * 1.41),
                    (-0.34 + 0.095 * x, 0.322 + 0.055 * y, 1.445 + 0.054 * x, r),
                    (-0.315 + 0.086 * x, 0.316 + 0.066 * y, z + 0.027, r * 0.54),
                    (-0.249 + 0.096 * x, 0.34 + 0.051 * y, z, 0.0007),
                ],
                normal=(x, y, 0),
                thickness=0.49,
            )
    if kind == "Bun":
        for i in range(12):
            a = tau * i / 12
            path = []
            for t in np.linspace(-0.12, 1.14, 11):
                b = a + 0.82 * t
                path.append(
                    [
                        -0.076 + sin(b) * 0.084 * sin(pi * t),
                        0.181 + 0.056 * cos(pi * t),
                        1.791 + 0.068 * cos(b) * sin(pi * t),
                        0.024,
                    ]
                )
            h.lock(path, normal=(sin(a), 0, cos(a)), thickness=0.74)
        h.lock(
            [
                (-0.095, 0.135, 1.8, 0.004),
                (-0.218, 0.135, 1.838, 0.004),
                (-0.231, 0.135, 1.842, 0.011),
                (-0.236, 0.135, 1.844, 0.001),
            ],
            normal=(0, -1, 0),
            thickness=1,
            ribbon=True,
        )
        for j in range(2):
            x = -0.197 - 0.012 * j
            h.lock(
                [
                    (x, 0.135, z, w)
                    for z, w in [
                        (1.85, 0.001),
                        (1.831, 0.013),
                        (1.816, 0.004),
                        (1.792, 0.003),
                        (1.755 + 0.014 * j, 0.007),
                        (1.74 + 0.014 * j, 0.001),
                    ]
                ],
                thickness=0.89,
                ribbon=True,
            )
    h.uv = [(0.026 + u * 0.87 if u < 0.76 else 0.84 + (u - 0.78) * 0.53, v) for u, v in h.uv]
    hair.bind(h.finish(prefix + kind, ASSETS / (prefix + "HairColor.png")))


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    kepi(False)
    kepi(True)
    breeches()
    for kind, key, style in (
        ("A", "Tailcoat", "Ponytail"),
        ("B", "Furisode", "Bun"),
        ("C", "BellDress", "Bob"),
    ):
        outfit(kind, key)
        swept_hair(style)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/MeijiMarshal.blend"), compress=True
    )
