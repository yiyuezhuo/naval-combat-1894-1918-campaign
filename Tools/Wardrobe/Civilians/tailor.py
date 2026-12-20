"""Civilian wool coats, trousers and felt hats. Start from Japanese_Navy_UMA3.blend."""

import json
import math
import sys
from math import cos, pi, sin
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
OUT = ROOT / ".artifacts/wardrobe/Civilians"
sys.path.insert(0, str(HERE.parent / "PeriodInfantry"))
from forms import ball, grid
from layout import uv

sys.path.insert(0, str(HERE.parent / "Jellicoe"))
from build import Surface, components, group_weights

sys.path.insert(0, str(HERE.parent / "WardrobeBatch"))
from author_high_priest_white import smooth_uv_normals

styles = json.loads((HERE / "styles.json").read_text())


def blend(rows):
    vals = {}
    for f, items in rows:
        for b, w in items:
            vals[b] = vals.get(b, 0) + w * max(f, 0)
    keep = sorted(vals.items(), key=lambda p: -p[1])[:4]
    total = sum(w for _, w in keep)
    return [(b, w / total) for b, w in keep if w > 0]


def ease(t):
    t = min(1, max(0, t))
    return t * t * (3 - 2 * t)


def pinstripe_turns(points, sex):
    # Cross-section centres of the fitted blocks, in mm, from cuff to seat.
    # Follow the knee bend in the bind pose, not a projection of the leg's silhouette.
    x, y, z = np.asarray(points).T * 1000
    levels = [100, 220, 360, 460, 500, 550, 600, 680, 760, 840, 915, 980, 1065, 1150, 1240]
    if sex == "Male":
        cx = [216, 208, 200, 194, 189, 174, 159, 143, 134, 124, 113, 104, 103, 93, 90]
        cy = [41, 51, 48, 40, 33, 18, 4, -5, -11, -13, -10, 8, 17, 8, 1]
    else:
        cx = [216, 208, 200, 192, 188, 179, 163, 143, 134, 124, 116, 112, 109, 101, 81]
        cy = [41, 51, 50, 45, 40, 29, 16, 3, -1, -2, 2, 14, 29, 32, 5]
    return np.arctan2(y - np.interp(z, levels, cy), abs(x) - np.interp(z, levels, cx)) / math.tau


def trousers(sex, striped):
    block = bpy.data.objects[sex + " Sailor Trousers"]
    s = Surface()
    for v in block.data.vertices:
        x, y, z = v.co
        t = ease((0.58 - z) / 0.5)
        cx = np.interp(z, [0.1, 0.48, 0.62, 0.9], [0.209, 0.195, 0.15, 0.118])
        cy = np.interp(z, [0.1, 0.48, 0.62, 0.9], [0.06, 0.038, 0, -0.01])
        x = math.copysign(cx + (abs(x) - cx) * (1 - 0.26 * t), x)
        y = cy + (y - cy) * (1 - 0.22 * t)
        # Turn the cuff over the shoe collar on each fitted last.
        u = ease((0.29 - z) / 0.13)
        a = math.atan2(abs(x) - 0.212, -(y - 0.061))
        inset = 0
        if striped and u > 0:
            # The block has a turned hem. Keep its lining off the outer
            # cylinder so the two faces don't flicker over the pinstripes.
            radial = math.copysign(1, x) * v.normal.x * sin(a) - v.normal.y * cos(a)
            inset = 0.005 * ease((0.2 - radial) / 0.8)
        x = x * (1 - u) + math.copysign(0.216 + (0.068 - inset) * sin(a), x) * u
        y = y * (1 - u) + (0.041 - (0.084 - inset) * cos(a)) * u
        z = z * (1 - u) + (0.091 + 0.015 * cos(a) + 0.33 * (z - 0.148)) * u
        s.vert((x, y, z), group_weights(block, v))
    turns = pinstripe_turns(s.p, sex) if striped else None
    for f in block.data.polygons:
        coords = []
        for i in f.vertices:
            x, y, z = s.p[i]
            if striped:
                # Unwrap each face across the inseam. A turn covers 20 of the
                # 25 repeats in the tile, leaving matching fabric on both sides.
                turn = turns[i] - round(turns[i] - turns[f.vertices[0]])
                u = 0.5 + 0.8 * turn
            else:
                axis = np.interp(z, [0.1, 0.48, 0.62, 0.9, 1.2], [0.209, 0.195, 0.15, 0.118, 0.118])
                u = 0.5 + (abs(x) - axis) / 0.32
            coords.append(uv("legs", u, (z - 0.06) / 1.26))
        s.face(f.vertices, coords)
    return s


def hat(sex, tall):
    block = bpy.data.objects[sex + " Hat"]
    w = group_weights(block, block.data.vertices[0])
    s = Surface()

    def band(seq, tile):
        def p(u, v):
            z, r = seq[round(v * (len(seq) - 1))]
            a = u * 2 * pi
            curl = ease((r - 1.06) / 0.39)
            return (
                (
                    0.115 * r * sin(a),
                    0.019 - 0.134 * r * cos(a),
                    1.921 + z + curl * (0.029 * sin(a) ** 4 - 0.012 * cos(a) ** 2),
                ),
                w,
                u,
                v,
            )

        grid(s, 64, len(seq) - 1, p, tile)

    band(
        [(0, 1), (-0.002, 1.23), (0, 1.46), (0.006, 1.47), (0.009, 1.43), (0.006, 1.25), (0.008, 1.01)],
        "shell",
    )
    band([(0.0, 1.455), (0.003, 1.479), (0.009, 1.465), (0.01, 1.417)], "band")
    if tall:
        band(
            [
                (0, 1.026),
                (0.05, 1.004),
                (0.092, 0.99),
                (0.154, 1.04),
                (0.172, 1.087),
                (0.178, 1.077),
                (0.18, 1.039),
                (0.178, 0.92),
                (0.175, 0.001),
            ],
            "shell",
        )
    else:
        band(
            [(0, 1.026), (0.045, 1.014)]
            + [(0.046 + 0.083 * sin(t), 1.013 * cos(t)) for t in np.linspace(0, 1.5706, 12)],
            "shell",
        )
    band([(0.008, 1.043), (0.013, 1.044), (0.038, 1.026), (0.044, 1.026), (0.044, 1.002)], "band")
    for side in (-1, 1):

        def bow(u, v, side=side):
            a = 1.45 + side * 0.31 * u
            b = 1.04 + 0.062 * sin(pi * u)
            return (
                (0.115 * b * sin(a), 0.019 - 0.134 * b * cos(a), 1.947 + (0.017 + 0.022 * u) * (v - 0.5)),
                w,
                u,
                v,
            )

        grid(s, 8, 4, bow, "shell", side < 0)
    ball(s, (0.121, 0.002, 1.947), (0.009, 0.012, 0.011), w, "band")
    return s


def jacket(sex, style):
    frock = style == "Frock"
    evening = style == "Evening"
    lounge = style == "Lounge"
    block = bpy.data.objects[sex + " Uniform"]
    leg = bpy.data.objects[sex + " Bottom"]
    tree = KDTree(len(leg.data.vertices))
    for v in leg.data.vertices:
        tree.insert(v.co, v.index)
    tree.balance()
    s = Surface()
    lookup = {}
    for i in sorted(components(block)[0]):
        v = block.data.vertices[i]
        x, y, z = v.co
        w = group_weights(block, v)
        if abs(x) < 0.26:
            if z > 1.674:
                z = 1.674 + (z - 1.674) * 0.39
            z += 0.013 * math.exp(-(((z - 1.662) / 0.04) ** 2) - ((abs(x) - 0.096) / 0.07) ** 2)
            t = min(1, max(0, (1.285 - z) / 0.179))
            x *= 1 + 0.09 * t
            y = 0.024 + (y - 0.024) * (1 + 0.14 * t)
            if evening:
                # Waist-length fronts. The independent rear skirts are sewn on below.
                z += 0.128 * t
                x *= 1 - 0.109 * t
                y = 0.024 + (y - 0.024) * (1 - 0.12 * t)
            elif frock:
                z -= 0.31 * t**1.63
                hip = ease((1.292 - z) / 0.215)
                x *= 1 + 0.142 * hip
                y = 0.024 + (y - 0.024) * (1 + 0.21 * hip)
                z -= 0.042 * ease((0.07 - abs(x)) / 0.07) * hip * ease(-y / 0.09) * t**6
            else:
                z -= t * (0.089 - 0.062 * ease((0.067 - abs(x)) / 0.067) * ease(-y / 0.08))
            if z < 1.178:
                b = ease((1.178 - z) / 0.205)
                follow = blend(
                    (1 / (d + 0.01) ** 2, group_weights(leg, leg.data.vertices[j]))
                    for _, j, d in tree.find_n(Vector((x, y, z)), 8)
                )
                w = blend([(1 - b, w), (b, follow)])
        lookup[i] = s.vert((x, y, z), w)
    for f in block.data.polygons:
        if f.vertices[0] not in lookup:
            continue
        ids = [lookup[i] for i in f.vertices]
        mx, my, _mz = np.mean([s.p[i] for i in ids], axis=0)
        coords = []
        for i in ids:
            x, y, z = s.p[i]
            if abs(mx) > 0.265:
                t = ((abs(x) - 0.21) * 0.71 + (1.63 - z) * 0.704) / 0.56
                a = math.atan2(y - 0.065, abs(x) - 0.21 + z - 1.63)
                coords.append(uv("arm", 0.5 + a / (2 * pi), t))
            else:
                coords.append(uv("front" if my < 0.046 else "back", 0.5 + x / 0.56, (z - 0.76) / 1.02))
        s.face(ids, coords)
    cloth = BVHTree.FromPolygons(s.p, s.faces)

    def point(x, z, offset=0):
        p, _, fi, _ = cloth.ray_cast(Vector((x, -0.31, z)), Vector((0, 1, 0)), 0.369)
        if p is None:
            p, _, fi, _ = cloth.find_nearest(Vector((x, -0.07, z)))
        ids = s.faces[fi]
        m = np.array([s.p[k] for k in ids])
        bary = np.linalg.lstsq(np.vstack([m.T, np.ones(len(ids))]), (*p, 1), rcond=None)[0]
        # Back the collar with a continuous shirt front right up to the throat.
        if z > 1.60 and abs(x) < 0.08:
            p = Vector((x, min(p.y, -0.056 + 0.64 * x * x / 0.088 + 0.27 * (z - 1.636)), z))
        p.y -= offset
        return p, blend(zip(bary, [s.w[i] for i in ids]))

    def patch(profile, tile, offset, bulge=0, n=12, m=12):
        # Front panels run from the collar down. X limits allow the lapel notch and peak.
        def surf(u, v):
            x0, x1, z = [np.interp(v, np.linspace(0, 1, len(profile)), col) for col in zip(*profile)]
            p, w = point(x0 + (x1 - x0) * u, z, offset + bulge * sin(pi * u))
            return p, w, u, v

        grid(s, n, m, surf, tile, profile[0][0] < profile[0][1])

    def button(x, z, r=0.011, tile="black", lift=0.009):
        p, w = point(x, z, lift)
        ball(s, p, (r, 0.0045, r), w, tile, n=12, m=6)

    vbottom = 1.247 if evening else 1.289 if lounge else 1.435
    shirtend = 1.375 if evening else 1.477 if lounge else 1.506
    # Standing linen collar and black coat collar, shaped around the neck.
    _, neckw = point(0, 1.646)

    def band(u, v):
        a = u * pi * 2
        return (0.073 * sin(a), 0.037 - 0.081 * cos(a), 1.654 + 0.068 * v - 0.014 * cos(a)), neckw, u, v

    grid(s, 52, 4, band, "leather")

    def fold(u, v):
        a = 0.755 + u * (2 * pi - 1.51)
        return (
            (
                (0.084 + 0.044 * (1 - v)) * sin(a),
                0.038 - (0.091 + 0.025 * (1 - v)) * cos(a),
                1.653 + 0.051 * v - 0.022 * cos(a),
            ),
            neckw,
            u,
            v,
        )

    grid(s, 42, 5, fold, "device")
    patch(
        [(-0.071, 0.071, 1.675), (-0.064, 0.064, 1.568), (-0.052, 0.052, 1.437), (-0.044, 0.044, vbottom)],
        "pouch",
        0.004,
        m=30,
    )
    patch(
        [
            (-0.059, 0.059, 1.69),
            (-0.056, 0.056, 1.596),
            (-0.045, 0.045, (1.58 + shirtend) / 2),
            (-0.001, 0.001, shirtend),
        ],
        "leather",
        0.008,
        m=22,
    )
    for side in [-1, 1]:

        def panel(profile, tile, offset, bulge=0, n=9, m=12, side=side):
            patch([(side * x, side * y, z) for x, y, z in profile], tile, offset, bulge, n, m)

        # Roll, notch, revere and stiff shirt points.
        panel([(0.047, 0.076, 1.684), (0.055, 0.117, 1.632), (0.062, 0.092, 1.587)], "device", 0.012, 0.004)
        panel(
            [
                (0.062, 0.112, 1.60 if lounge else 1.638),
                (0.055, 0.126, 1.568),
                (0.039, 0.097, 1.49),
                (0.012 if frock else 0.033, 0.058, 1.427 if frock else 1.393),
                (
                    -0.018 if frock else 0.046 if evening else 0.002,
                    0.002 if frock else 0.061 if evening else 0.011,
                    vbottom,
                ),
            ],
            "device",
            0.014,
            0.005,
            m=24,
        )
        panel(
            [(0.001, 0.049, 1.703), (0.012, 0.062, 1.674), (0.045, 0.049, 1.616 if not evening else 1.64)],
            "leather",
            0.019,
            0.004,
        )
        if not evening:
            panel(
                [(0.076, 0.157, 1.247), (0.074, 0.156, 1.241), (0.076, 0.154, 1.211), (0.08, 0.149, 1.206)],
                "front",
                0.008,
                0.001,
                m=6,
            )
        else:
            for j in range(3):
                button(side * (0.087 + 0.01 * j), 1.291 + 0.066 * j, 0.010)
    patch([(-0.144, -0.067, 1.505), (-0.141, -0.067, 1.487)], "device", 0.012, m=3)
    patch([(-0.134, -0.086, 1.514), (-0.14, -0.074, 1.51), (-0.14, -0.074, 1.501)], "leather", 0.009, m=4)
    if evening:
        for sign in [-1, 1]:

            def wing(u, v, sign=sign):
                p = Vector(
                    (
                        sign * (0.006 + 0.062 * u),
                        -0.092 - 0.018 * sin(pi * u) - 0.003 * cos(3 * pi * v),
                        1.662 + (v - 0.5) * (0.028 + 0.034 * u) + 0.003 * sin(2 * pi * u),
                    )
                )
                return p, neckw, u, v

            grid(s, 16, 9, wing, "belt", sign < 0)

            def shade(u, v):
                p, w, _, _ = wing(u, v)
                p.y += 0.005
                p.z -= 0.006
                return p, w, u, v

            grid(s, 14, 6, shade, "device", sign < 0)
        ball(s, Vector((0, -0.109, 1.662)), (0.017, 0.015, 0.019), neckw, "belt")
        for z in [1.574, 1.507, 1.44]:
            button(0, z, 0.0048, "black", 0.013)
    else:
        patch(
            [
                (-0.015, 0.015, 1.694),
                (-0.022, 0.022, 1.668),
                (-0.009, 0.009, 1.626),
                (-0.021, 0.021, 1.53),
                (-0.002, 0.002, shirtend + 0.002),
            ],
            "belt",
            0.023,
            0.006,
            m=20,
        )
        button(0, 1.619, 0.005, "brass", 0.031)
    for z in np.arange(shirtend - 0.021, vbottom, -0.038):
        button(0, z, 0.0065, "black" if lounge else "brass", 0.011)
    if not evening:
        for side in [-1, 1] if frock else [1]:
            for i in range(4 if frock else 3):
                button(
                    side * (0.069 - 0.005 * i) if frock else 0,
                    1.426 - 0.063 * i if frock else 1.277 - 0.075 * i,
                )
        end = 0.81 if frock else 1.078
        seam = 0.076 if frock else -0.008
        if not frock:
            patch([(seam, seam + 0.003, 1.28), (seam, seam + 0.003, end)], "band", 0.004, n=1, m=26)
    if evening:
        # Split swallow tails. Blend each towards the matching thigh independently.
        for side in (-1, 1):

            def tail(u, v, side=side):
                a = side * (pi - 0.005 - 0.50 * v * v - u * (1.99 - 0.55 * ease(v / 0.34) - 0.43 * v * v))
                z = 1.278 - v * (0.512 - 0.047 * u**5 - 0.036 * (1 - u) ** 6)
                rx = np.interp(v, [0, 0.16, 0.33, 1], [0.179 if sex == "Male" else 0.158, 0.231, 0.24, 0.229])
                ry = np.interp(v, [0, 0.16, 0.33, 1], [0.132, 0.199, 0.219, 0.223])
                p = Vector((rx * sin(a), 0.018 - ry * cos(a), z))
                w = blend(
                    (1 / (d + 0.012) ** 2, group_weights(leg, leg.data.vertices[j]))
                    for _, j, d in tree.find_n(p, 8)
                )
                return p, w, u, v

            grid(s, 22, 26, tail, "back", side < 0)
            p, w, _, _ = tail(0.26, 0.057)
            ball(s, p + Vector((0, 0.01, 0)), (0.011, 0.006, 0.011), w, "device")
    return s


def main():
    with bpy.data.libraries.load(str(ROOT / "ArtSource/Wardrobe/PeriodSailors/PeriodSailors.blend")) as (
        _,
        loaded,
    ):
        loaded.objects = [sex + " Sailor Trousers" for sex in ("Male", "Female")]
    patterns = bpy.data.collections.new("Patterns")
    for j, (key, _, head, coat, legs) in enumerate(styles):
        im = bpy.data.images.load(str(OUT / key / "Cloth.png"))
        im.name = key + " Cloth"
        im.pack()
        mat = bpy.data.materials.new(key)
        mat.use_nodes = True
        node = mat.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = im
        mat.node_tree.links.new(node.outputs[0], mat.node_tree.nodes["Principled BSDF"].inputs[0])
        for sex in ["Male", "Female"]:
            pieces = {coat: jacket(sex, key), legs: trousers(sex, legs == "StripedTrousers")}
            if head:
                pieces[head] = hat(sex, head == "TopHat")
            for name, s in pieces.items():
                m = bpy.data.meshes.new(name)
                m.from_pydata(s.p, [], s.faces)
                m.update()
                o = bpy.data.objects.new(sex + " Civilian " + name, m)
                patterns.objects.link(o)
                m.uv_layers.new(name="Cloth").data.foreach_set("uv", np.array(s.uv, "f").ravel())
                for k, ws in enumerate(s.w):
                    for b, w in ws:
                        (o.vertex_groups.get(b) or o.vertex_groups.new(name=b)).add([k], float(w), "REPLACE")
                m.polygons.foreach_set("use_smooth", np.ones(len(m.polygons), dtype=bool))
                smooth_uv_normals(m)
                m.materials.append(mat)
                o.location = (1.52 * (j - 1), 0, 0 if sex == "Male" else -2.24)
    scene = bpy.context.scene
    for o in list(scene.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for c in list(scene.collection.children):
        scene.collection.children.unlink(c)
    scene.collection.children.link(patterns)
    for n in ["UMA_SlotBinding.json", "Male neutral matrices", "Female neutral matrices"]:
        bpy.data.texts[n].use_fake_user = True
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    out = ROOT / "ArtSource/Wardrobe/Civilians"
    out.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(out / "Tailoring.blend"), compress=True)


if __name__ == "__main__":
    main()
