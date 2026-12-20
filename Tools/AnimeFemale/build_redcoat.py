"""British Redcoat A and B on AnimeFemale.blend. Last argument is the neutral UMA_3.blend."""

import sys
from pathlib import Path
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_azure_twilight import (
    ASSETS,
    Garment,
    bind_skirt,
    ease,
    fit_waist,
    hose,
    leg_ring,
    mix,
    piping,
    save,
    shape_arm,
)
from build_poppy import cotton
from build_vestments import weights
from build_period import fabric_bow
from rig_outer_dresses import assign

A = np.array
sin, cos, pi = np.sin, np.cos, np.pi
tau = 2 * pi
tex = ASSETS / "RedcoatFabric.png"


def brass(g, p, size=0.012, zone="body"):
    g.gem(p, A([size, size * 0.59, size]), 4, zone)


def block(g, center, angle, size, tile):
    # Local X along the belt, Y towards the body. Chamfer the pouch corners.
    tangent = A([cos(angle), sin(angle), 0])
    inside = A([-sin(angle), cos(angle), 0])
    up = A([0, 0, 1])
    x, y, z = A(size) * 0.5

    def panel(u, t):
        a = tau * u
        d = 1 - 0.09 * abs(2 * t - 1) ** 10

        def soft(v):
            return np.sign(v) * abs(v) ** 0.27

        return (
            center
            + tangent * (x * d * soft(sin(a)))
            - inside * (y * d * soft(cos(a)))
            + up * z * (1 - 2 * t)
        )

    g.grid(panel, 24, 4, tile)
    for h in (0, 1):
        g.grid(
            lambda u, t: mix(panel(u, h), center + up * z * (1 - 2 * h), t), 24, 1, tile, reverse=h == 1
        )


def sleeves(g, dress, field=False):
    for s in (-1, 1):

        def sleeve(a, d, pad=0):
            r = np.interp(
                d,
                [-0.08, -0.031, 0.003, 0.06, 0.115, 0.177, 0.248, 0.302, 0.345, 0.416, 0.49, 0.565],
                [0.016, 0.071, 0.088, 0.087, 0.076, 0.071, 0.064, 0.06, 0.064, 0.058, 0.053, 0.053],
            )
            r += 0.0029 * cos(71 * d + 3 * a) * np.exp(-(((d - 0.315) / 0.077) ** 2))
            if dress:
                r += 0.012 * np.exp(-(((d - 0.082) / 0.07) ** 2)) * (1 + 0.27 * cos(9 * a))
            q = shape_arm(s, d, a, r + pad)
            q[2] -= 0.025 * ease((-d - 0.003) / 0.068)
            return q

        g.grid(lambda u, t: sleeve(tau * u, mix(-0.08, 0.549, t)), 38, 33, 0, "arm", reverse=s < 0)

        def cuff(a, t, pad=0):
            edge = 0.457 - (0.038 if dress else 0.01) * max(0, cos(a)) ** 4
            return sleeve(a, mix(edge, 0.558, t), 0.007 + 0.004 * t + pad)

        g.grid(lambda u, t: cuff(tau * u, t), 40, 5, 0 if field else 1, "arm", reverse=s < 0)
        if field:
            piping(g, lambda u: cuff(tau * u, 0.12, 0.001), 0.0035, 6, "arm", 40)
        else:
            for t in (0.044, 0.94):
                piping(g, lambda u: cuff(tau * u, t, 0.001), 0.0022, 4, "arm", 40)
        for d in (0.34, 0.65):
            brass(g, cuff(0.86, d, 0.004), 0.007, "arm")

        # Shoulder tabs follow the upper arm. The inner tip tucks under the collar.
        def tab(u, t):
            a = (u - 0.5) * (0.98 if field else 0.81)
            q = sleeve(a, 0.072 * t, 0.007)
            start = A([s * 0.064, 0.049 - 0.052 * (u - 0.5), 1.695 + 0.002 * cos(pi * (u - 0.5))])
            return mix(start, q, ease(t / 0.65)) + A([0, 0, 0.019 * sin(pi * t) ** 2])

        if field:
            # Close the shoulder under the tab where the separate sleeve rotates.
            def yoke(u, t):
                p = tab(u, 0.02 + 0.51*t)
                p[0] -= s * 0.009 * t
                p[1] += (u - 0.5) * 0.044
                p[2] -= 0.004 + 0.014 * (2*u - 1)**2
                return p

            g.grid(yoke, 12, 12, 0, "arm", reverse=s < 0)
            for side in (0, 1):
                g.grid(lambda u, t: yoke(side, u) - A([0, 0, 0.047*t]), 12, 2, 0, "arm")
        g.grid(tab, 9, 14, 6 if field else 1, "arm", reverse=s < 0)
        for b in (0, 1):
            piping(g, lambda t: tab(b, t), 0.0019, 6 if field else 4, "arm", 12)
        brass(g, tab(0.5, 0.216) + [0, 0, 0.005], 0.009, "arm")


def bodice(g, dress, length=None, *, field=False, drop=None):
    belt = 1.334 if dress else 1.318

    def body(a, z, extra=0):
        # A short, vented skirt on the jacket covers the separate waistband.
        p = cotton(a, z, 0.006 + extra)
        p[1] += 0.013 * cos(a) * ease((1.514 - z) / 0.09) * ease((z - 1.27) / 0.09)
        flare = ease((1.319 - z) / 0.152)
        p += A([0.076 * sin(a), -0.058 * cos(a), 0]) * flare
        p[1] += 0.031 * max(0, -cos(a)) * flare**2
        if (length == "Long" or drop is not None) and z < 1.317:
            # Allow for the ridges of the box pleats without flaring the coat out at the belt.
            free = ease(((1.299 - z) / 0.535 - 0.133) / 0.316)
            # Follow the seat more closely so the resting cuff clears the upper back.
            back = ease(-cos(a) / 0.66) * ease((z - 1.115) / 0.10)
            take_in = back * (0.004 + 0.005 * ease((1.258 - z) / 0.025))
            outer = skirt_guide(a, z, False, 0.015 - take_in + 0.020 * free + extra)
            p = mix(p, outer, ease((1.317 - z) / 0.038))
        return p

    def original_edge(a):
        return belt - 0.013 if dress else 1.204 - 0.021 * (1 - cos(a)) + 0.015 * max(cos(a), 0) ** 20

    def bottom(a):
        if drop is not None:
            return original_edge(a) + (belt - 0.024 - drop - original_edge(0))
        if length == "Waist":
            return belt - 0.014  # Finish inside the belt, 1 cm above its lower edge.
        return original_edge(a) - (0.080 if length == "Long" else 0)

    # Keep the fitted chest and all hardware fixed. Redistribute rows below the waist.
    rows = {"Long": 35, "Waist": 24}.get(length, 30)

    def shell(u, t):
        a = tau * u
        if (length is None and drop is None) or t * rows <= 21:
            z = mix(1.699, original_edge(a), t * (rows / 30))
        else:
            z = mix(mix(1.699, original_edge(a), 0.7), bottom(a), (t * rows - 21) / (rows - 21))
        return body(a, z)

    g.grid(shell, 72, rows, 0)
    if not dress and length != "Waist":
        piping(g, lambda u: body(tau * u, bottom(tau * u), 0.001), 0.003, 5, steps=80)
        for s in (-1, 1):

            def vent(t):
                a = s * (0.026 + 0.095 * t * t)
                return body(a, mix(belt - 0.018, bottom(a), t), 0.003)

            piping(g, vent, 0.0027, 5 if field else 1, steps=18 if length == "Long" else 10)
    hem_end = len(g.p)

    def collar(a, t):
        return A([(0.068 + 0.013 * t) * sin(a), 0.049 - (0.068 + 0.019 * t) * cos(a), 1.73 - 0.059 * t])

    g.grid(lambda u, t: collar(tau * u, t), 48, 5, 0 if field else 1)
    for t in (0, 1):
        piping(g, lambda u: collar(tau * u, t), 0.0022, 5 if field else 4, steps=48)
    brass(g, collar(0, 0.51) + [0, -0.002, 0], 0.009)
    # Centre-front edging and polished, evenly spaced domed buttons.
    piping(g, lambda t: body(-0.093, mix(1.683, belt, t), 0.002), 0.0036, 5 if field else 1)
    for z in np.linspace(1.644, belt + 0.048, 5 if field else 6):
        brass(g, body(0.026, z, 0.008), 0.0113)
    for s in (-1, 1):
        for angle in (1.082, 2.58):
            piping(g, lambda t: body(s * (angle - 0.187 * t), mix(1.599, belt, t), 0.001), 0.0019, 5)

        # Buff braces follow the curved tunic and meet the shoulder tabs.
        def brace(u, t, back=False):
            z = mix(1.669, belt, t)
            # Take up the back braces towards the neck, inside the sleeve head.
            taper = ease(t / 0.36)
            a = mix(1.048, 0.752 if dress else 0.793, taper) + 0.211 * (u - 0.5)
            if back:
                a = pi - (mix(0.493, 0.461, taper) + 0.206 * ease((t - 0.52) / 0.48) + 0.167 * (u - 0.5))
            q = body(s * a, z, 0.008)
            if back:
                q[1] += 0.006 * ease((0.56 - t) / 0.18)
            return q

        for back in (False, True):
            g.grid(lambda u, t: brace(u, t, back), 6, 24, 1, reverse=back == (s > 0))
            for b in (0, 1):
                piping(g, lambda t: brace(b, t, back), 0.0015, 8, steps=24)

        # Bridge over the shoulder seam without a visible free end.
        def bridge(u, t):
            p = mix(brace(u, 0), brace(u, 0, True), t)
            p[2] += 0.028 * sin(pi * t) ** 0.86
            p[0] += s * 0.014 * sin(pi * t)
            return p

        g.grid(bridge, 6, 12, 1, reverse=s < 0)
        for t in (0.74, 0.775):
            piping(g, lambda u: brace(u, t) + [s * 0.003, -0.003, 0], 0.0027, 4, steps=7)

    def band(a, t, pad=0):
        return body(a, belt + 0.024 - 0.048 * t, 0.015 + pad)

    g.grid(lambda u, t: band(tau * u, t), 68, 6, 1)
    for t in (0, 1):
        piping(g, lambda u: band(tau * u, t), 0.0021, 8, steps=68)
    buckle = band(0, 0.5, 0.005)
    block(g, buckle, 0, (0.064, 0.015, 0.043), 4)
    block(g, buckle + [0, -0.009, 0], 0, (0.046, 0.004, 0.028), 15)
    brass(g, buckle + [0, -0.012, 0], 0.012)
    if not dress:
        for s in (-1, 1):
            a = s * 0.858
            facing = A([sin(a), -cos(a), 0])
            start = len(g.p)
            center = band(a, 0.51, 0.031)
            block(g, center, a, (0.085, 0.05, 0.077), 8)
            block(g, center + facing * 0.003, a, (0.08, 0.05, 0.069), 1)
            block(g, center + facing * 0.006 + [0, 0, 0.018], a, (0.089, 0.056, 0.034), 1)
            block(g, center + facing * 0.034, a, (0.014, 0.007, 0.043), 8)
            brass(g, center + facing * 0.04 - [0, 0, 0.009], 0.006)
            if field:
                for i in range(start, len(g.p)):
                    g.p[i] = mix(center, g.p[i], 0.8) - facing * 0.005
    fit_waist(g, belt, 0.035 if dress else 0.022)
    sleeves(g, dress, field)
    if dress:
        start = len(g.p)
        p = body(pi, belt, 0.038)
        fabric_bow(g, p, 0.125, 10, 0.14)
        for j in range(start, len(g.p)):
            g.p[j][1] = 2 * p[1] - g.p[j][1] + 0.48 * max(0, belt - g.p[j][2])
            g.weights[j] = {"LowerBackAdjust": 0.74, "LowerBack": 0.26}
    return hem_end


def mark_dress_panels(obj):
    """Use UV2.y to distinguish main fabric and inset panels on the shared dress."""
    mesh = obj.data
    atlas = mesh.uv_layers["Atlas"].data
    mask = mesh.uv_layers["FaceSpace"].data
    for loop in mesh.loops:
        u, v = atlas[loop.index].uv
        tile = int(u * 4) + 4 * int((1 - v) * 4)
        # The scarlet hem shares tile 0 with the jacket. Only the hem changes.
        hem = tile == 0 and mesh.vertices[loop.vertex_index].co.z < 1.0
        main = tile in (10, 12) or hem
        mask[loop.index].uv.y = 1.0 if main else (2.0 if tile == 7 else 0.0)


def tunic_variants():
    for length in ("Long", "Waist"):
        g = Garment()
        hem_end = bodice(g, False, length)
        obj = save(g, "RedcoatTunic" + length, tex)
        if length == "Long":
            bind_coattail(obj, g, hem_end, "RedcoatSkirt")


def bind_coattail(obj, g, hem_end, skirt_name):
    # Share the pleated skirt's existing chains, including on the piping.
    # When worn without the skirt the chains stay in their hip-relative bind pose.
    prefix = skirt_name + "Outer"
    obj["UMA_OuterPrefix"] = prefix
    columns = []
    for sector in ("Front", "LeftEdge", "LeftSide", "LeftRear", "Back", "RightRear", "RightSide", "RightEdge"):
        names = [prefix + sector + str(i) for i in range(1, 5)]
        heights = A([obj.find_armature().data.bones[n].head_local.z for n in names])
        columns.append((heights, [obj.vertex_groups.new(name=n) for n in names]))
    # Only the shell and piping belong to the hem. The cuffs also reach this height.
    q = A(g.p[:hem_end])
    ids = np.flatnonzero(q[:, 2] < 1.225).tolist()
    across = np.degrees(np.arctan2(q[ids, 0], 0.019 - q[ids, 1])) % 360 / 45
    # Give the front edge a small lead over the pleats as the thighs rise.
    front = ease((0.015 - q[:, 1]) / 0.13)
    q[:, 2] -= 0.018 * front * ease((1.224 - q[:, 2]) / 0.068)
    assign(obj, ids, q, columns + [columns[0]], across)


def skirt_guide(a, z, dress, pad=0):
    levels = [0.61, 0.72, 0.82, 0.937, 1.07, 1.154, 1.208, 1.264, 1.305, 1.335]
    w = np.interp(z, levels, [0.332, 0.308, 0.289, 0.266, 0.239, 0.209, 0.186, 0.162, 0.145, 0.143])
    d = np.interp(z, levels, [0.262, 0.243, 0.223, 0.202, 0.177, 0.154, 0.14, 0.126, 0.115, 0.114])
    expand = ease((1.235 - z) / 0.51)
    seat = 0.045 * max(0, -cos(a)) * np.exp(-(((z - 1.077) / 0.167) ** 2))
    if dress:
        w += 0.043 * expand + 0.008
        d += 0.028 * expand + 0.007
    return A([(w + pad) * sin(a), 0.009 + 0.01 * expand - (d + pad) * cos(a) + seat, z])


def skirt(g, dress):
    top = 1.335 if dress else 1.299
    hem = 0.701 if dress else 0.764
    name = "RedcoatDress" if dress else "RedcoatSkirt"
    first = len(g.p)

    def guide(a, z, western=False, pad=0):
        return skirt_guide(a, z, dress, pad)

    if not dress:
        # Each closed box pleat has a broad face, two returns and a recessed valley.
        folds = 12
        profile = [
            (-0.5, -0.014),
            (-0.336, -0.013),
            (-0.307, -0.008),
            (-0.427, 0.01),
            (-0.427, 0.015),
            (-0.393, 0.017),
            (-0.21, 0.019),
            (0, 0.02),
            (0.21, 0.019),
            (0.393, 0.017),
            (0.427, 0.015),
            (0.427, 0.01),
            (0.307, -0.008),
            (0.336, -0.013),
            (0.5, -0.014),
        ]

        def pleat(j, u, t, pad=0):
            index = int(round(u * (len(profile) - 1)))
            x, r = profile[index]
            free = ease((t - 0.133) / 0.316)
            a = tau * (j + mix(u - 0.5, x, free)) / folds
            z = mix(top, hem - 0.015 * max(0, -cos(a)) + 0.005 * cos(folds * a), t)
            return guide(a, z, pad=pad + free * r)

        for j in range(folds):
            g.grid(lambda u, t: pleat(j, u, t), 14, 18, 2, "skirt")
            g.grid(lambda u, t: pleat(j, u, 0.918 + 0.027 * t, 0.0026), 14, 2, 0, "skirt")
        g.grid(lambda u, t: guide(tau * u, top + 0.013 - 0.055 * t, pad=0.004), 60, 5, 7, "skirt")
    else:
        # Eight flared gores with contrasting side inserts, corded edges and an ivory underskirt.
        def drape(a, t, pad=0):
            z = mix(top, hem + 0.013 * cos(8 * a) - 0.054 * max(0, -cos(a)), t)
            depth = ease(t / 0.81) * (0.021 * cos(8 * a) + 0.009 * cos(16 * a))
            return guide(a, z, pad=pad + depth)

        for j in range(8):

            def panel(u, t, pad=0):
                return drape(tau * (j + u - 0.5) / 8, t, pad)

            g.grid(panel, 20, 22, 12 if j in (2, 6) else 10, "skirt")
            g.grid(lambda u, t: panel(u, 0.937 + 0.028 * t, 0.0045), 20, 2, 1, "skirt")
            g.grid(lambda u, t: panel(u, 0.983 + 0.017 * t, 0.003), 20, 2, 0, "skirt")
            if j in (1, 2, 5, 6):
                piping(g, lambda t: panel(1, t, 0.003), 0.003, 4, "skirt", 28)
            if j in (1, 7):

                def inset(u, t):
                    return panel(mix(0.5, u, 0.32 + 0.68 * ease(t / 0.65)) * 0.54 + 0.23, t, 0.0028)

                g.grid(inset, 12, 20, 7, "skirt")
                for b in (0, 1):
                    piping(g, lambda t: inset(b, t), 0.0032, 4, "skirt")
                for t in (0.75, 0.835, 0.913):
                    brass(g, panel(0.5, t, 0.008), 0.009, "skirt")

        def lining(u, t):
            a = tau * u
            p = drape(a, 1, -0.021 + 0.019 * t + 0.007 * cos(48 * a))
            return p + [0, 0, 0.023 - t * (0.054 + 0.005 * cos(48 * a))]

        g.grid(lining, 240, 5, 6, "skirt")
    for j in range(first, len(g.p)):
        z = g.p[j][2]
        if z < 1.171:
            continue
        w = weights(g.p[j], "body")
        f = 0.82 * ease((z - 1.19) / 0.102)
        g.weights[j] = {k: v * (1 - f) for k, v in w.items()}
        g.weights[j]["LowerBackAdjust"] = f
    obj = save(g, name, tex)
    if dress:
        mark_dress_panels(obj)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem - 0.045, top_z=1.21)


def lace_boots(name, texture, extra_height=0, *, heel=0, riding=False):
    g = Garment()
    for s in (-1, 1):
        start = len(g.p)

        # Instep, toe cap and ankle surround share a continuous last.
        def last(a, z, pad=0):
            if z >= 0.13:
                return leg_ring(s, a, z, 0.013 + pad + 0.006 * ease((z - 0.215) / 0.03))[0]
            levels = [0, 0.03, 0.052, 0.068, 0.081, 0.097, 0.113, 0.13]
            x = np.interp(z, levels, [0.061, 0.061, 0.061, 0.058, 0.054, 0.05, 0.049, 0.049])
            toe = np.interp(z, levels, [-0.182, -0.182, -0.174, -0.156, -0.098, -0.053, -0.019, -0.001])
            heel = np.interp(z, levels, [0.12, 0.12, 0.12, 0.119, 0.114, 0.11, 0.108, 0.108])
            y = mix(toe, heel, (1 - cos(a)) * 0.5) - pad * cos(a)
            p = A([s * (0.217 - 0.25 * (y - 0.037) + (x + pad) * sin(a)), y, z])
            return (
                mix(p, leg_ring(s, a, 0.13, 0.013 + pad)[0] - [0, 0, 0.13 - z], ease((z - 0.102) / 0.028))
                if z > 0.102
                else p
            )

        def band(z0, z1, tile, pad, rows):
            g.grid(lambda u, t: last(tau * u, mix(z0, z1, t), pad), 44, rows, tile, reverse=s < 0)

        top = 0.247 + extra_height
        band(top, 0.025, 3, 0, 34 + round(extra_height / 0.008))
        band(0.033, 0.005, 13, 0.004, 3)
        band(0.034, 0.029, 14, 0.005, 1)
        band(top + 0.001, top - 0.020, 14, 0.002, 2)
        band(top - 0.016, top - 0.021, 4, 0.003, 1)
        g.grid(lambda u, t: mix(last(tau * u, 0.005, 0.004), A([s * 0.227, -0.023, 0.005]), t), 44, 1, 13)
        g.grid(lambda u, t: last(tau * u, top, -0.011 * t), 44, 2, 3)
        if riding:
            band(top - 0.024, top - 0.055, 3, 0.004, 3)
            band(0.178, 0.159, 14, 0.004, 2)
            brass(g, last(1.48, 0.168, 0.006), 0.009)
        pairs = 0 if riding else 6 + round(extra_height / 0.024)
        for i in range(pairs):
            z = 0.095 + 0.024 * i
            for side in (-1, 1):
                brass(g, last(side * 0.385, z, 0.004), 0.0056)
                if i < pairs - 1:
                    piping(
                        g,
                        lambda t: last(side * 0.385 * (1 - 2 * t), z + 0.024 * t, 0.005),
                        0.0026,
                        9,
                        steps=8,
                    )
        for side in (-1, 1):
            seam = 1.95 if riding else 0.56
            piping(g, lambda t: last(side * seam, 0.095 + (0.126 + extra_height) * t, 0.002), 0.0017, 14, steps=36 if riding else 15)
        if heel:
            # Lift the arch, retaining the original toe pivot and the ankle opening.
            for p in g.p[start:]:
                p[2] += heel * ease((p[1]+0.099)/0.135) * ease((0.124-p[2])/0.091)

            def stack(a, t):
                y = 0.071 - (0.045 - 0.006*t)*cos(a)
                x = 0.217 - 0.25*(y-0.037) + (0.045-0.007*t)*sin(a)
                return A([s*x, y, 0.005+(heel+0.009)*(1-t)])

            g.grid(lambda u,t: stack(tau*u,t), 32, 5, 13, reverse=s < 0)
            g.grid(lambda u,t: mix(stack(tau*u,1), A([s*0.2085,0.071,0.005]), t), 32, 1, 13)
        bone = "Left" if s > 0 else "Right"
        for j in range(start, len(g.p)):
            x, y, z = g.p[j]
            toe = ease((0.63 * (abs(x) - 0.25) - y - 0.058) / 0.104)
            shin = ease((z - 0.088) / 0.10)
            g.weights[j] = {
                bone + "Foot": (1 - toe) * (1 - shin),
                bone + "ToeBase": toe,
                bone + "Leg": (1 - toe) * shin,
            }
    save(g, name, texture)


def footwear():
    lace_boots("RedcoatBoots", tex)

    def stripes(g, top):
        for s in (-1, 1):
            for drop, h, tile in ((0, 0.043, 6), (0.007, 0.006, 0), (0.022, 0.009, 7)):
                ws = []

                def cuff(u, t):
                    p, w = leg_ring(s, tau * u, top - drop - h * t, 0.0075 if tile == 6 else 0.009)
                    ws.append(w)
                    return p

                first = len(g.p)
                g.grid(cuff, 56, 3, tile, reverse=s < 0)
                g.weights[first:] = ws

    hose(1, "Redcoat", tex, top=0.57, decorate=stripes)


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    tunic = Garment()
    bodice(tunic, False)
    save(tunic, "RedcoatTunic", tex)
    skirt(Garment(), False)
    tunic_variants()
    dress = Garment()
    bodice(dress, True)
    skirt(dress, True)
    footwear()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/BritishRedcoat.blend"), compress=True
    )
