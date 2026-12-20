"""Two field uniforms based on Conrad's tunic and the shared female Feldkappe."""

import json
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_admiral import inset_tiles, jacket, sleeves
from build_meiji import pleats
from build_redcoat import (
    ASSETS,
    A,
    Garment,
    bind_coattail,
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
    sin,
    skirt_guide,
    tau,
)

prefix = "AustrianGeneral"
atlas = ASSETS / (prefix + "Fabric.png")


def feldkappe():
    src = json.loads(Path(".artifacts/austria/cap.json").read_text())
    g = Garment()
    for v, uv in zip(src["vertices"], src["uv"]):
        # Retain the visor, FJI roundel and paired buttons. Take the height
        # out of the band above the roundel, keeping the original seat.
        z = v["z"]
        g.p.append((-v["x"], v["y"], z - 0.35 * max(0, z - 1.985)))
        g.uv.append((uv["x"], uv["y"]))
        g.weights.append({"Head": 1.0})
    g.f = A(src["submeshes"][0]["triangles"]).reshape(-1, 3)[:, ::-1].tolist()
    save(g, prefix + "Cap", ASSETS.parent / "ImportedWardrobe/ArmyCommand/Conrad/Cloth.png")


def cuff(g, s, arm, yoke):
    g.grid(lambda u, t: arm(u, 0.465 + 0.087 * t, 0.0037), 36, 6, 0, "arm", reverse=s < 0)
    piping(g, lambda u: arm(u, 0.465, 0.004), 0.00235, 1, "arm", 36)
    piping(g, lambda u: arm(u, 0.551, 0.004), 0.0017, 9, "arm", 36)


def collar(g, body):
    def band(a, t, pad=0):
        z = 1.724 - 0.057 * t - 0.012 * (1 - t) * max(0, cos(a)) ** 24
        return A([(0.073 + 0.013 * t + pad) * sin(a), 0.047 - (0.075 + 0.017 * t + pad) * cos(a), z])

    g.grid(lambda u, t: band(tau * u, t), 56, 7, 1)
    for edge in (0, 1):
        piping(g, lambda u, edge=edge: band(tau * u, edge), 0.0019, 15, steps=56)
    for s in (-1, 1):
        # Keep the insignia on the exposed part of the collar.
        def tab(u, t, s=s):
            return band(s * (0.088 + 1.06 * u), 0.20 + 0.59 * t, 0.003)

        g.grid(tab, 18, 5, 12, reverse=s < 0)
        for edge in (0, 1):
            piping(g, lambda u, edge=edge: tab(u, edge), 0.00135, 4, steps=18)

    # Small neck order, with a tapered white enamel cross on a scarlet ribbon.
    g.grid(lambda u, t: body(0.255 * (u - 0.5), 1.682 - 0.043 * t, 0.01), 6, 6, 1)
    p = body(0, 1.625, 0.016)
    for j in range(4):
        a = j * pi / 2

        def enamel(u, t, a=a):
            x = (u - 0.5) * (0.009 + 0.014 * t)
            z = 0.021 * t
            dx = x * cos(a) + z * sin(a)
            dz = z * cos(a) - x * sin(a)
            return p + [dx, 0.73 * dz - 0.0015 * sin(pi * u), dz]

        g.grid(enamel, 4, 3, 13)
        piping(g, lambda u: enamel(u, 1), 0.0013, 4, steps=4)
    brass(g, p + [0, -0.003, 0], 0.009)
    g.gem(p + [0, -0.009, 0], A([0.005, 0.002, 0.005]), 7)


def breast(g, body):
    for s in (-1, 1):
        # Shape the pocket against the chest rather than a single plane.
        def pocket(u, t, pad=0, s=s):
            a = 0.334 + 0.485 * u
            return body(s * a, 1.552 - 0.086 * t + 0.008 * t * abs(2 * u - 1) ** 8, 0.006 + pad)

        g.grid(pocket, 12, 8, 0, reverse=s < 0)
        for edge in (0, 1):
            piping(g, lambda t, edge=edge: pocket(edge, t, 0.0008), 0.0018, 3, steps=8)
        piping(g, lambda u: pocket(u, 1, 0.0008), 0.0018, 3, steps=12)

        def flap(u, t):
            return pocket(u, (0.27 + 0.095 * (1 - abs(2 * u - 1))) * t, 0.003 + 0.002 * t)

        g.grid(flap, 12, 4, 8, reverse=s < 0)
        piping(g, lambda u: flap(u, 1), 0.0018, 3, steps=12)
        brass(g, flap(0.5, 0.72), 0.0064)

    def bar(u, t):
        return body(0.348 + 0.451 * u, 1.604 - 0.030 * t, 0.008)

    g.grid(bar, 16, 4, 14)
    piping(g, lambda u: bar(u, 0), 0.00145, 4, steps=16)
    for i in range(4):
        u = (i + 0.5) * 0.25
        p = body(0.348 + 0.451 * u, 1.567, 0.010)
        g.gem(p, A([0.009, 0.004, 0.009]), (4, 13, 4, 4)[i])
        g.gem(p + [0, -0.004, 0], A([0.004, 0.0015, 0.004]), (13, 4, 7, 13)[i])


def tailor(g, body, end, dress):
    waist = 1.339 if dress else 1.318
    # Concealed fastening, narrow darts and two slash-free breast pockets.
    piping(g, lambda t: body(0, mix(1.675, end(0), t), 0.0035), 0.0023, 9, steps=42)
    for s in (-1, 1):
        piping(
            g,
            lambda t, s=s: body(s * (0.95 - 0.19 * t), mix(1.606, end(0.76), t), 0.0023),
            0.0016,
            3,
            steps=26,
        )
    edge = len(g.p)
    breast(g, body)
    collar(g, body)

    def belt(u, t):
        return body(tau * u, waist + 0.024 - 0.048 * t, 0.011)

    g.grid(belt, 72, 6, 7)
    for t in (0, 1):
        piping(g, lambda u, t=t: belt(u, t), 0.0017, 7, steps=72)
    for s in (-1, 1):
        g.grid(
            lambda u, t, s=s: body(s * (0.34 + 0.072 * u), waist + 0.026 - 0.052 * t, 0.014),
            4,
            6,
            7,
            reverse=s < 0,
        )
    center = belt(0, 0.5) + [0, -0.006, 0]
    block(g, center, 0, (0.057, 0.012, 0.041), 4)
    block(g, center + [0, -0.006, 0], 0, (0.045, 0.005, 0.029), 7)
    block(g, center + [-0.013, -0.009, 0], 0, (0.027, 0.004, 0.0035), 4)
    fit_waist(g, 1.318, 0.022)
    sleeves(g, cuff)
    return edge


def coat_dress():
    g = Garment()
    edge = jacket(g, True, tailor)
    # Terminate the jacket inside the raised belt instead of allowing the
    # lower edge of the bodice to protrude through the top of the gores.
    for p in g.p[:edge]:
        if p[2] < 1.329:
            p[2] = mix(1.32, 1.329, (p[2] - 1.302) / 0.027)
            p[0] *= 0.977
            p[1] *= 0.965
    first = len(g.p)
    hem = 0.674

    def guide(a, z, western=False, pad=0):
        q = skirt_guide(a, z, False, pad)
        loose = ease((1.097 - z) / 0.44)
        hip = np.exp(-(((z - 1.055) / 0.19) ** 2)) * ease((1.26 - z) / 0.08)
        q[0] += (-0.004 * hip - 0.056 * loose) * sin(a)
        q[1] += 0.052 * loose * cos(a) + 0.017 * hip * max(0, cos(a))
        return q

    def panel(a, t, pad=0):
        z = mix(1.33, hem - 0.014 * (1 - cos(a)), t)
        return guide(a, z, pad=pad + 0.006 * cos(8 * a) * ease((1.11 - z) / 0.46))

    # Seven main gores. Leave the eighth, at the back, for the inverted pleat.
    for j in range(-3, 4):

        def gore(u, t, j=j):
            return panel((j + u - 0.5) * pi / 4, t)

        g.grid(gore, 12, 32, 10, "skirt")
        piping(g, lambda u: gore(u, 1), 0.002, 3, "skirt", 12)
    for j in range(-4, 4):
        piping(g, lambda t, j=j: panel((j + 0.5) * pi / 4, t, 0.0007), 0.0014, 3, "skirt", 32)
    piping(g, lambda t: panel(0, t, 0.002), 0.0023, 9, "skirt", 32)

    # Two folded lips over a recessed strip. Open out only below the seat.
    profile = [
        (-pi / 8, 0),
        (-0.25, 0.001),
        (-0.12, 0.004),
        (-0.048, 0.005),
        (-0.025, 0.004),
        (-0.025, -0.001),
        (-0.141, -0.011),
        (-0.149, -0.018),
        (0, -0.018),
    ]
    profile += [(-a, d) for a, d in profile[-2::-1]]

    def reverse_pleat(u, t):
        a, d = profile[round(u * (len(profile) - 1))]
        release = ease((t - 0.28) / 0.35)
        return panel(pi + mix((u - 0.5) * pi / 4, a, release), t, d * release)

    g.grid(reverse_pleat, 16, 32, 10, "skirt")
    piping(g, lambda u: reverse_pleat(u, 1), 0.002, 3, "skirt", 16)
    fit_waist(g, 1.318, 0.022, loose=range(first))
    obj = save(g, prefix + "Dress", atlas)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem - 0.035, top_z=1.21)


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    feldkappe()
    pleats(False, slot=prefix + "Skirt", fabric=atlas, short_hem=0.796, stripes=((0.961, 0.012, 15),))
    g = Garment()
    edge = jacket(g, False, tailor, hem_lift=0.019)
    bind_coattail(save(g, prefix + "Tunic", atlas), g, edge, prefix + "Skirt")
    coat_dress()
    inset_tiles(prefix, (12, 14))
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/AustrianGeneral.blend"), compress=True
    )
