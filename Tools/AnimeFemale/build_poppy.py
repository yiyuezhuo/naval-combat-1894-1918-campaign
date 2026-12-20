"""Make Poppy Pinafore on the shared neutral UMA rig, in Blender."""

import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_azure_twilight import (
    ASSETS,
    Garment,
    GradientHair,
    bind_skirt,
    ease,
    fit_waist,
    hair,
    mix,
    piping,
    save,
    shape_arm,
)

A = np.array
sin, cos, pi = np.sin, np.cos, np.pi
tau = 2 * pi
key = "GalleryPoppy"
tex = ASSETS / (key + "Fabric.png")


# Section measurements from the neutral mesh. Ease across the chest so that
# the blouse falls straight and the straps don't zigzag with the rib surface.
levels = [1.27, 1.32, 1.38, 1.47, 1.53, 1.57, 1.61, 1.64, 1.666, 1.683, 1.696]
widths = [0.148, 0.142, 0.153, 0.165, 0.171, 0.182, 0.188, 0.178, 0.153, 0.117, 0.074]
depths = [0.124, 0.122, 0.137, 0.153, 0.146, 0.136, 0.114, 0.096, 0.08, 0.071, 0.066]
centers = [0.008, 0.006, 0.006, 0.009, 0.013, 0.023, 0.036, 0.047, 0.049, 0.052, 0.053]


def cotton(a, z, extra=0):
    fold = 0.003 * (0.45 + 0.55 * cos(14 * a + 7 * z)) * ease((1.48 - z) / 0.105)
    w = np.interp(z, levels, widths) + extra + fold
    r = np.interp(z, levels, depths) + extra + fold
    cy = np.interp(z, levels, centers)
    return A([w * sin(a), cy - r * cos(a), z])


def blouse(g):
    g.grid(lambda u, t: cotton(tau * u, mix(1.695, 1.303, t)), 88, 36, 0)

    def neckband(u, t):
        return A(
            [
                (0.076 + 0.008 * t) * sin(tau * u),
                0.053 - (0.074 + 0.006 * t) * cos(tau * u),
                mix(1.721, 1.678, t),
            ]
        )

    g.grid(neckband, 40, 7, 1)

    def placket(u, t):
        return cotton((u - 0.5) * 0.199, mix(1.688, 1.327, t), 0.003)

    g.grid(placket, 6, 35, 1)
    piping(g, lambda t: placket(0, t), 0.0011, 6, steps=32)
    for z in np.linspace(1.658, 1.39, 5):
        p = cotton(0, z, 0.006)
        g.gem(p, A([0.007, 0.003, 0.007]), 5)
        g.gem(p + [0, -0.002, 0], A([0.005, 0.002, 0.005]), 1)

    for s in (-1, 1):

        def lapel(u, t):
            a = s * mix(0.033 + 0.395 * t, 1.09 - 0.307 * t, u)
            return cotton(a, mix(1.699, 1.627 + 0.039 * u, t), 0.012 + 0.005 * sin(pi * t))

        g.grid(lapel, 11, 11, 1)
        piping(g, lambda u: lapel(u, 1), 0.00145, 5, steps=12)
        piping(g, lambda t: lapel(0, t), 0.00125, 5, steps=12)

        # Full cotton sleeves gathering into fitted cuffs.
        def sleeve(u, t):
            a = tau * u
            d = mix(-0.056, 0.5, t)
            r = np.interp(
                d,
                [-0.06, 0.018, 0.11, 0.216, 0.293, 0.418, 0.464, 0.486, 0.5],
                [0.037, 0.077, 0.076, 0.069, 0.069, 0.083, 0.075, 0.063, 0.044],
            )
            r += 0.0038 * sin(6 * a + 12 * t) * sin(pi * t) ** 2 + 0.005 * cos(9 * a + 1) * ease(
                (d - 0.395) / 0.09
            )
            r += 0.0036 * cos(90 * d + 2 * sin(a)) * ease((d - 0.203) / 0.05) * ease((0.42 - d) / 0.09)
            p = shape_arm(s, d, a, r)
            p[1] -= 0.014 * ease((0.19 - d) / 0.17)
            return p

        g.grid(sleeve, 36, 36, 0, "arm")

        def cuff(u, t):
            return shape_arm(s, 0.49 + 0.066 * t, tau * u, 0.054 - 0.009 * t)

        g.grid(cuff, 32, 6, 1, "arm")
        for t in (0, 1):
            piping(g, lambda u: cuff(u, t), 0.0015, 5, "arm", 32)
        g.gem(cuff(0.27, 0.48), A([0.006, 0.004, 0.006]), 5, "arm")


def suspenders(g):
    # The two narrow straps belong to the skirt. They turn over the shoulder to the back waist.
    for s in (-1, 1):

        def strap(u, t, back=False):
            z = mix(1.323, 1.649, t)
            x = 0.095 + (-0.017 if back else 0.028) * t + 0.022 * (2 * u - 1)
            a = np.arcsin(x / (np.interp(z, levels, widths) + 0.007))
            if back:
                a = pi - a
            p = cotton(s * a, z, 0.009 + 0.001 * sin(pi * u))
            if back:
                p[1] += 0.007 * ease(t / 0.8) * ease((1 - t) / 0.18)
            return p

        def shoulder(u, t):
            p = mix(strap(u, 1), strap(u, 1, True), t)
            # Intersect each strap sample with the same elliptical sections as the blouse.
            # Leave only the thickness of the cotton above the shoulder.
            lo, hi = 1.649, 1.696
            for _ in range(10):
                z = (lo + hi) * 0.5
                w = np.interp(z, levels, widths) + 0.009
                r = np.interp(z, levels, depths) + 0.009
                cy = np.interp(z, levels, centers)
                if (p[0] / w) ** 2 + ((p[1] - cy) / r) ** 2 > 1:
                    hi = z
                else:
                    lo = z
            p[2] = lo + 0.005 * sin(pi * t)
            return p

        g.grid(strap, 9, 28, 3)
        g.grid(shoulder, 9, 14, 3)
        g.grid(lambda u, t: strap(u, t, True), 9, 28, 3)


def ring(a, z, pad=0):
    levels = [0.85, 1.024, 1.142, 1.268, 1.323]
    rx = np.interp(z, levels, [0.283, 0.239, 0.204, 0.165, 0.149])
    ry = np.interp(z, levels, [0.192, 0.17, 0.155, 0.132, 0.121])
    seat = 0.04 * max(-cos(a), 0) * np.exp(-(((z - 1.093) / 0.153) ** 2))
    return A([(rx + pad) * sin(a), 0.019 - (ry + pad) * cos(a) + seat, z])


def pinafore():
    g = Garment()
    blouse(g)
    suspenders(g)
    first = len(g.p)
    hem = 0.883
    count = 14
    for i in range(count):
        # Deep pressed creases, with a broad face and a narrow return on the inside.
        def pleat(u, t):
            f = np.interp(u, [0, 0.1, 0.8, 0.9, 1], [0.04, 0.095, 0.84, 0.96, 1.04])
            a = tau * (i + f - 0.5) / count
            z = mix(1.319, hem + (0.006 * cos(3 * a) + 0.003 * sin(6 * a) + 0.002 * cos(tau * u)), t)
            depth = np.interp(u, [0, 0.1, 0.3, 0.8, 0.9, 1], [-0.7, 0.24, 0.57, 0.77, 0.57, -0.7])
            return ring(a, z, depth * (0.004 + 0.012 * t) * ease(t / 0.167))

        def facing(u, t):
            p = pleat(u, 1)
            p[:2] -= (p[:2] - [0, 0.019]) * 0.036 * t
            return p + [0, 0, 0.018 * t]

        # Allow extra atlas padding for the steep, nearly edge-on pleat walls.
        start = len(g.p)
        g.grid(pleat, 10, 19, 2, "skirt")
        for j in range(start, len(g.uv)):
            u, v = g.uv[j]
            g.uv[j] = (0.625 + (u - 0.625) * 0.65, 0.875 + (v - 0.875) * 0.86)
        g.grid(facing, 10, 2, 4, "skirt")
    skirt = list(range(first, len(g.p)))

    def band(u, t):
        a = tau * u
        z = mix(1.349, 1.276, t)
        p = ring(a, z, 0.014)
        q = cotton(a, z, 0.014)
        p[0] = np.sign(p[0]) * max(abs(q[0]), abs(p[0]))
        p[1] = min(p[1], q[1]) if cos(a) > 0 else max(p[1], q[1])
        return p

    g.grid(band, 80, 9, 3)
    for t in (0, 1):
        piping(g, lambda u: band(u, t), 0.0021, 11, steps=80)
    for s in (-1, 1):
        p = band(s * 0.704 / tau, 0.5)
        normal = A([s * 0.59, -0.807, 0])
        tangent = A([0.807, s * 0.59, 0])
        for shift, r, tile in ((0.003, 0.024, 9), (0.007, 0.021, 7)):

            def stud(u, t):
                disc = tangent * cos(tau * u) + A([0, 0, sin(tau * u)])
                return p + normal * (shift + 0.008 * cos(pi * t)) + r * sin(pi * t) * disc

            g.grid(stud, 18, 8, tile)
        g.gem(p + 0.014 * normal + [-0.004, 0, 0.008], A([0.004, 0.002, 0.004]), 1)
    fit_waist(g, 1.313, 0.055)
    obj = save(g, key + "Outfit", tex)
    bind_skirt(obj, skirt, True, lambda a, z, _: ring(a, z), hem_z=hem, top_z=1.238)


def bob():
    h = GradientHair()
    h.shell()
    # Rounded back ends at the nape, with separated little hooks in front of the ears.
    for j, a in enumerate(np.linspace(1.19, tau - 1.19, 22)):
        tend = 2.39 + 0.069 * cos(2.41 * j)
        path = []
        for t in np.linspace(0.019, 1, 12):
            b = a + 0.055 * sin(3 * a) * sin(pi * t)
            normal = A([sin(b), -cos(b), 0])
            p = hair.crown(b, t * tend) + normal * (0.015 + 0.014 * sin(pi * t))
            p[2] += 0.018 * (1 - t) - 0.008 * ease((t - 0.6) / 0.4)
            path.append([*p, 0.0007 + 0.031 * sin(pi * t) ** 0.65])
        h.lock(path, normal=(sin(a), -cos(a), 0), thickness=0.41)

    h.silhouette = True
    # Swept, widely separated fringe with a triangular opening over each eyebrow.
    for a, b, w, bend in [
        (-1.2, 2.47, 0.029, -0.04),
        (-1.04, 2.24, 0.036, -0.12),
        (-0.75, 2.16, 0.032, -0.185),
        (-0.85, 1.97, 0.044, -0.136),
        (-0.55, 1.59, 0.03, -0.125),
        (-0.31, 1.706, 0.021, -0.047),
        (0.086, 1.784, 0.032, -0.091),
        (0.565, 1.615, 0.04, -0.053),
        (0.881, 1.808, 0.041, 0.034),
        (0.837, 2.205, 0.036, 0.195),
        (1.028, 2.108, 0.038, 0.079),
        (1.197, 2.323, 0.024, 0.01),
    ]:
        path = []
        for t in np.linspace(0.012, 1, 13):
            angle = mix(-0.32 + 0.51 * a, a, t**1.53) + bend * sin(t * pi)
            p = hair.crown(angle, t * b) + (0.014 + 0.009 * sin(pi * t)) * A(
                [sin(angle), -cos(angle), 0.43]
            )
            p[2] += 0.012 * (1 - t)
            path.append([*p, 0.0004 + w * sin(pi * t) ** 0.75])
        h.lock(path, normal=(sin(a), -cos(a), 0), thickness=0.35)
    # A single fine strand lifts just off the part.
    h.lock(
        [
            [-0.01, 0.016, 2.042, 0.002],
            [-0.013, -0.031, 2.068, 0.0026],
            [-0.036, -0.063, 2.083, 0.0016],
            [-0.061, -0.076, 2.08, 0.0003],
        ]
    )
    ties = Garment()
    for s in (-1, 1):
        root = A([s * 0.142, 0.058, 1.795])
        # Paired low, turned-in tufts with a split outer edge.
        for j, (dx, dy, dz, w) in enumerate(
            [
                (0.057, -0.008, -0.09, 0.026),
                (0.024, -0.001, -0.11, 0.027),
                (0.035, 0.027, -0.099, 0.027),
                (0.07, 0.018, -0.079, 0.018),
                (0.011, 0.034, -0.09, 0.02),
            ]
        ):
            path = []
            for t in np.linspace(0, 1, 10):
                x = s * (dx * t + (0.031 if j != 3 else 0.018) * sin(pi * t))
                y = dy * t + 0.029 * sin(t * pi / 2)
                z = dz * t**1.33
                p = root + [x, y, z]
                path.append([*p, 0.0005 + w * (0.325 * (1 - t) + 0.83 * sin(pi * t) ** 0.72)])
            h.lock(path, normal=(s * 0.23, -1, 0.08), thickness=0.71)
        ties.gem(root, A([0.021, 0.023, 0.021]), 8)
        for k in (-1, 1):
            bead = root + [s * k * 0.009, -0.027, 0.019 * k]
            ties.gem(bead, A([0.017, 0.017, 0.017]), 8)
            ties.gem(bead + [-0.004, -0.015, 0.007], A([0.004, 0.002, 0.004]), 7)

            def tab(u, t):
                offset = (u - 0.5) * (0.009 + 0.017 * t)
                return root + [
                    s * (t * 0.061 - 0.38 * k * offset),
                    -0.009 + 0.012 * sin(pi * t) + 0.002 * cos(tau * u),
                    0.012 + 0.019 * t * k + 0.014 * sin(pi * t) + offset,
                ]

            ties.grid(tab, 7, 10, 8)
            piping(ties, lambda u: tab(u, 1), 0.0011, 9, steps=7)
    hair.bind(h.finish(key + "Hair", ASSETS / (key + "HairColor.png")))
    hair.bind(save(ties, key + "Headwear", tex))


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    pinafore()
    bob()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/Poppy.blend"), compress=True
    )
