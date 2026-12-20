"""Russian Admiral separates, two coat dresses and a lined winter mantle."""

import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_admiral import inset_tiles, jacket, mantle, peaked_cap, sleeves
from build_meiji import pleats
from build_period import PeriodHair, hair
from build_redcoat import (
    ASSETS,
    A,
    Garment,
    bind_coattail,
    bind_skirt,
    brass,
    cos,
    ease,
    fit_waist,
    hose,
    lace_boots,
    mix,
    pi,
    piping,
    save,
    sin,
    skirt_guide,
    tau,
)

prefix = "RussianAdmiral"
atlas = ASSETS / (prefix + "Fabric.png")


def embroidery(g, section, repeats, zone="body", reverse=False):
    for i in range(repeats):
        first = len(g.p)
        g.grid(lambda u, t, i=i: section((i + u) / repeats, t), 16, 6, 6, zone, reverse=reverse)
        # The standard tile 6 UVs use only the central 22% for plain satin.
        for k in range(first, len(g.p)):
            u, v = g.uv[k]
            g.uv[k] = (0.625 + (u - 0.625) / 0.22, v)


def sleeve_trim(g, s, arm, yoke):
    def cuff(u, t, pad=0):
        return arm(u, mix(0.458, 0.548, t), 0.005 + 0.001 * t + pad)

    embroidery(g, cuff, 3, "arm", s < 0)
    for t in (0, 1):
        piping(g, lambda u, t=t: cuff(u, t, 0.001), 0.0025, 4, "arm", 36)
    brass(g, cuff(0.214, 0.56, 0.003), 0.007, "arm")

    # Short stiff boards, with a woven face and a pair of raised bullion edges.
    def board(u, t):
        p = yoke(0.5 + 0.68 * (u - 0.5), 0.11 + 0.73 * t)
        p[2] += 0.012 + 0.012 * t**2 - 0.006 * sin(pi * t)
        p[0] += s * 0.006 * t
        return p

    start = len(g.p)
    g.grid(board, 10, 14, 15, "arm", reverse=s < 0)
    for u in (0, 1):
        piping(g, lambda t, u=u: board(u, t), 0.0033, 4, "arm", 14)
    for t in (0, 1):
        piping(g, lambda u, t=t: board(u, t), 0.003, 4, "arm", 10)
    for u in (0.31, 0.5, 0.69):
        piping(g, lambda t, u=u: board(u, t) + [0, 0, 0.001], 0.0015, 4, "arm", 12)
    brass(g, board(0.5, 0.16) + [0, 0, 0.004], 0.007, "arm")
    # Keep the board stiffer than the underlying uniform sleeve.
    side = "Left" if s > 0 else "Right"
    for i in range(start, len(g.p)):
        t = ease((abs(g.p[i][0]) - 0.085) / 0.14)
        g.weights[i] = {"Spine1": 0.45 * (1 - t), side + "Shoulder": 0.55 + 0.25 * t, side + "Arm": 0.2 * t}


def tailored(g, body, end, dress):
    # The lower placket shares the coat-tail weights on the separate jacket.
    piping(g, lambda t: body(0, mix(1.686, end(0), t), 0.003), 0.0039, 4, steps=42)
    for s in (-1, 1):
        piping(
            g,
            lambda t, s=s: body(s * (0.97 - 0.25 * t), mix(1.615, end(0.72), t), 0.001),
            0.0015,
            9,
            steps=24,
        )
    edge = len(g.p)
    for z in np.linspace(1.638, 1.37, 5):
        p = body(0.095, z, 0.007)
        brass(g, p, 0.0128)
        g.gem(p + [0, -0.006, 0], A([0.007, 0.0025, 0.007]), 15)

    def collar(u, t):
        a = tau * u
        z = 1.731 - 0.064 * t - 0.013 * (1 - t) * max(0, cos(a)) ** 24
        return A([(0.071 + 0.013 * t) * sin(a), 0.048 - (0.074 + 0.016 * t) * cos(a), z])

    embroidery(g, collar, 4)
    for t in (0, 1):
        piping(g, lambda u, t=t: collar(u, t), 0.0022, 4, steps=64)
    piping(g, lambda t: collar(0, t), 0.002, 4, steps=7)

    def belt(u, t):
        return body(tau * u, 1.345 - 0.054 * t, 0.012)

    g.grid(belt, 72, 6, 7)
    for t in (0, 1):
        piping(g, lambda u, t=t: belt(u, t), 0.0015, 15, steps=72)
    for s in (-1, 1):
        g.grid(lambda u, t, s=s: body(s * (0.36 + 0.072 * u), 1.348 - 0.060 * t, 0.016), 4, 6, 3)
    center = belt(0, 0.5) + [0, -0.005, 0]
    g.gem(center, A([0.033, 0.009, 0.033]), 15)
    piping(g, lambda u: center + [0.028 * sin(tau * u), -0.006, 0.028 * cos(tau * u)], 0.003, 4, steps=32)
    g.gem(center + [0, -0.009, 0], A([0.016, 0.003, 0.018]), 4)
    fit_waist(g, 1.318, 0.022)
    sleeves(g, sleeve_trim)
    return edge


def coat_dress(winter):
    g = Garment()
    jacket(g, True, tailored)
    first = len(g.p)
    hem = 0.526 if winter else 0.686

    def guide(a, z, western=False, pad=0):
        p = skirt_guide(a, z, False, pad)
        loose = ease((1.086 - z) / 0.50)
        hip = np.exp(-(((z - 1.055) / 0.19) ** 2)) * ease((1.26 - z) / 0.08)
        p[0] += (0.009 * hip - 0.034 * loose) * sin(a)
        p[1] += 0.056 * loose * cos(a) + 0.018 * hip * max(0, cos(a))
        return p

    def drape(a, t, pad=0):
        # Put the soft returns at the side/back and keep the front facing flat.
        z = mix(1.326, hem - 0.031 * (1 - cos(a)) + 0.003 * cos(8 * a), t)
        fold = (
            (0.007 * cos(8 * a) + 0.005 * sin(14 * a)) * ease((1.125 - z) / 0.43) * ease((1 - cos(a)) / 0.22)
        )
        return guide(a, z, pad=fold + pad)

    for i in range(8):

        def panel(u, t, i=i):
            return drape(tau * (i + u - 0.5) / 8, t)

        g.grid(panel, 12, 34, 10, "skirt")
        piping(g, lambda t: panel(0, t), 0.0014, 9, "skirt", 32)
    piping(g, lambda t: drape(0, t, 0.003), 0.004, 4, "skirt", 44)
    piping(g, lambda u: drape(tau * u, 1, 0.0008), 0.003, 7, "skirt", 96)
    if winter:
        piping(g, lambda u: drape(tau * u, 0.978, 0.0014), 0.0019, 15, "skirt", 96)
    fit_waist(g, 1.318, 0.022, loose=range(first))
    obj = save(g, prefix + ("WinterDress" if winter else "Dress"), atlas)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem - 0.06, top_z=1.21)


def winter_trim(g, s, drape):
    # Model the fold of a narrow fur stole. Small crests break up the outline.
    def fur(u, t):
        a = mix(0.425, pi, u)
        d = tau * t
        r = (0.034 + 0.003 * sin(33 * a) + 0.0026 * cos(57 * a + d) + 0.002 * cos(91 * a - 2 * d)) * (
            0.55 + 0.45 * ease(u / 0.10)
        )
        radius = 0.134 + r * cos(d)
        return A(
            [
                s * radius * sin(a),
                0.039 - (radius + 0.016) * cos(a),
                1.754 - 0.081 * max(0, cos(a)) ** 3 - 0.031 * max(0, -cos(a)) ** 3 + r * 0.86 * sin(d),
            ]
        )

    g.grid(fur, 94, 12, 12, reverse=s < 0)
    g.grid(lambda u, t: mix(fur(0, u), fur(0.003, u + 0.5), t), 12, 2, 12)
    p = drape(0.047, 0.212) + [0, -0.009, 0]
    g.gem(p, A([0.016, 0.008, 0.016]), 15)
    brass(g, p + [0, -0.006, 0], 0.010)

    # Half the hanging chain per side, with the same centre attachment.
    def chain(t):
        q = mix(p, A([0, -0.122, 1.594]), t)
        q[2] -= 0.014 * sin(pi * t)
        q[1] -= 0.017 * sin(pi * t) + 0.006 * (1 - t)
        return q

    for i in range(8):

        def link(u, v, i=i):
            center = chain((i + 0.48 + 0.61 * cos(tau * u)) / 8)
            return center + A(
                [
                    0.0013 * cos(tau * v),
                    (0.006 if i % 2 else 0.002) * sin(tau * u),
                    (0.003 if i % 2 else 0.006) * sin(tau * u) + 0.0014 * sin(tau * v),
                ]
            )

        g.grid(link, 10, 4, 4)


def waves():
    class SilverHair(PeriodHair):
        def surface(self, points, u, ribbon=False):
            # Preserve the plait crossing pattern without exporting dense spline samples.
            if len(points) > 70:
                points = points[::2]
            super().surface(points, u, ribbon)

    h = SilverHair()
    h.shell()
    # Rounded, parted fringe with a few longer wisps between the brows.
    for s in (-1, 1):
        for j in range(6):
            t = j / 5
            end = 1.855 + 0.025 * sin(pi * t) - 0.032 * t**3 + 0.010 * cos(9 * t + s)
            tip = 0.012 + 0.106 * t + 0.005 * s
            h.lock(
                [
                    (-0.013, -0.044, 2.023, 0.011),
                    (-0.012 + s * (0.013 + 0.053 * t), -0.089 + 0.021 * t, 1.986, 0.028),
                    (s * (0.008 + 0.089 * t), -0.119 + 0.036 * t * t, 1.924, 0.023),
                    (s * tip - 0.01, -0.122 + 0.054 * t * t, end + 0.019, 0.015),
                    (s * (tip + 0.005) - 0.009, -0.112 + 0.053 * t * t, end, 0.0005),
                ],
                thickness=0.28,
            )
        for j in range(3):
            side = [
                (0.105, -0.024, 1.979, 0.016),
                (0.122, -0.060, 1.898, 0.022),
                (0.105, -0.076, 1.809, 0.016),
                (0.124, -0.085, 1.774, 0.014),
                (0.131, -0.096, 1.750, 0.011),
                (0.120, -0.099, 1.719, 0.0004),
            ]
            h.lock(
                [(s * (x + j * 0.009), y + j * 0.013, z + 0.006 * j, w) for x, y, z, w in side],
                (s * 0.3, -1, 0),
                0.34,
            )

    # Layered silver locks over the cape. Alternate the curl direction along the ends.
    for j, a in enumerate(np.linspace(-1.42, 1.42, 21)):
        x = sin(a)
        q = cos(a)
        phase = 0.78 * j
        end = 1.186 + 0.085 * x * x + 0.047 * sin(phase)
        knots = [
            (0.089 * x, 0.047 + 0.089 * q, 2.01, 0.022),
            (0.142 * x, 0.052 + 0.141 * q, 1.906, 0.031),
            (0.150 * x, 0.101 + 0.123 * q, 1.802, 0.031),
            (0.149 * x, 0.216 + 0.059 * q, 1.718, 0.033),
            (0.154 * x, 0.305 + 0.018 * q, 1.612, 0.035),
            (0.155 * x + 0.008 * sin(phase), 0.351 - 0.007 * q, 1.502, 0.036),
            (0.162 * x - 0.015 * cos(phase), 0.365 + 0.004 * q, end + 0.151, 0.036),
            (0.171 * x + 0.019 * sin(phase), 0.356 + 0.006 * q, end + 0.078, 0.029),
            (0.180 * x + 0.024 * cos(phase), 0.326 + 0.024 * q, end + 0.024, 0.018),
            (0.152 * x + 0.018 * cos(phase), 0.312 + 0.033 * q, end, 0.0006),
        ]
        h.lock(knots, (x * 0.58, q, 0), 0.56)
    for s in (-1, 1):
        # A pair of three-strand plaits running from the temples to the centre back.
        for strand in range(3):
            braid = []
            for t in np.linspace(0, 1, 47):
                a = mix(1.15, 0.017, t)
                twist = 11 * pi * t + tau * strand / 3
                r = 0.012 * cos(twist)
                braid.append(
                    (
                        s * (0.157 + r) * sin(a),
                        0.049 + 0.084 * t + (0.158 + r) * cos(a),
                        1.924 - 0.198 * t - 0.029 * sin(pi * t) + 0.009 * sin(twist),
                        0.009,
                    )
                )
            h.lock(braid, (s * 0.4, 1, 0), 0.95)
        h.lock(
            [
                (0, 0.294, 1.736, 0.008),
                (s * 0.028, 0.306, 1.75, 0.018),
                (s * 0.043, 0.305, 1.742, 0.015),
                (s * 0.021, 0.302, 1.731, 0.016),
                (0, 0.299, 1.733, 0.008),
            ],
            (0, 1, 0),
            0.56,
            True,
        )
        h.lock(
            [
                (0, 0.306, 1.727, 0.011),
                (s * 0.023, 0.331, 1.686, 0.012),
                (s * 0.032, 0.349, 1.62, 0.013),
                (s * 0.025, 0.364, 1.589, 0.011),
            ],
            (0, 1, 0),
            0.14,
            True,
        )
    h.lock(
        [(0, 0.309, 1.755, 0.006), (0, 0.313, 1.738, 0.014), (0, 0.315, 1.72, 0.006)], (0, 1, 0), 0.72, True
    )
    # Only lift the curtain over the fur when a cape is actually worn.
    draped = A(h.vertices)
    relaxed = draped.copy()
    y, z = draped[:, 1], draped[:, 2]
    fall = ease((1.818 - z) / 0.267) * ease((y - 0.05) / 0.13)
    relaxed[:, 1] -= (0.109 - 0.024 * ease((1.385 - z) / 0.20)) * fall
    # Leave the shoulders clear, then gather the lower locks inside the elbows.
    # Over the mantle they sweep outside the wrists instead.
    back = ease((relaxed[:, 1] - 0.05) / 0.095)
    relaxed[:, 0] *= 1 - 0.30 * ease((1.805 - z) / 0.32) * back
    relaxed[:, 1] += 0.025 * ease((z - 1.46) / 0.120) * ease((1.81 - z) / 0.11) * back
    relaxed[:, 1] -= 0.042 * ease((1.527 - z) / 0.149)
    draped[:, 1] += 0.043 * ease((1.56 - z) / 0.26)
    h.vertices = relaxed.tolist()
    obj = h.finish(prefix + "Hair", ASSETS / (prefix + "HairColor.png"))
    hair.bind(obj)
    cape = obj.shape_key_add(name=prefix + "HairCape", from_mix=False)
    cape.data.foreach_set("co", draped.astype("f").ravel())


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    peaked_cap("rusadm", prefix + "Cap", "NavyRussia", 1.952)
    waves()
    pleats(False, slot=prefix + "Skirt", fabric=atlas, short_hem=0.794, stripes=((0.963, 0.012, 15),))
    g = Garment()
    tail = jacket(g, False, tailored)
    bind_coattail(save(g, prefix + "Tunic", atlas), g, tail, prefix + "Skirt")
    for winter in (False, True):
        coat_dress(winter)
    hose(0, prefix, atlas, top=0.749)
    lace_boots(prefix + "TallBoots", atlas, 0.331, heel=0.031, riding=True)
    mantle(prefix + "Cape", atlas, winter_trim)
    inset_tiles(prefix, (6, 12))
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/RussianAdmiral.blend"), compress=True
    )
