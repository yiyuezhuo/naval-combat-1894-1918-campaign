"""Qing Admiral separates, fitted dress, ceremonial mamian skirt and side-slit qipao on AnimeFemale.blend."""

import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_admiral import inset_tiles, jacket, mantle, peaked_cap, sleeves
from build_period import PeriodHair, hair
from build_redcoat import (
    ASSETS,
    A,
    Garment,
    bind_skirt,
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
    weights,
)

prefix = "QingAdmiral"
atlas = ASSETS / (prefix + "Fabric.png")


def cuff(g, s, arm, yoke):
    # The standing collar and the wide half sleeve echo Chinese Navy Uniform II.
    def upper(u, t, pad=0):
        d = mix(-0.026, 0.226 + 0.013 * cos(tau * u), t)
        r = 0.001 + 0.021 * ease(t) * (0.82 + 0.18 * sin(5 * tau * u))
        return arm(u, d, pad + r)

    g.grid(upper, 32, 12, 0, "arm", reverse=s < 0)
    g.grid(lambda u, t: upper(u, 0.896 + 0.104 * t, 0.0025), 32, 2, 7, "arm", reverse=s < 0)
    piping(g, lambda u: upper(u, 0.905, 0.003), 0.0017, 15, "arm", 40)
    piping(g, lambda u: upper(u, 1, 0.002), 0.0024, 9, "arm", 40)
    g.grid(lambda u, t: arm(u, mix(0.196, 0.559, t), 0.004), 32, 18, 7, "arm", reverse=s < 0)
    sun_cuff(g, s, arm, yoke)


def sun_cuff(g, s, arm, yoke):
    # Two outward facing sun emblems and horizontal bands meeting at the seams.
    for i in (0, 1):
        first = len(g.uv)
        g.grid(
            lambda u, t, i=i: arm((i + u) * 0.5, mix(0.403, 0.551, t), 0.007), 16, 7, 6, "arm", reverse=s < 0
        )
        for k in range(first, len(g.uv)):
            u, v = g.uv[k]
            g.uv[k] = (0.625 + (u - 0.625) / 0.22, v)
    for d in (0.401, 0.552):
        piping(g, lambda u, d=d: arm(u, d, 0.007), 0.0024, 15, "arm", 40)
    # Flat shoulder seam rather than a Western board.
    piping(g, lambda t: yoke(0.5, t) + [0, 0, 0.002], 0.004, 7, "arm", 16)
    brass(g, yoke(0.5, 0.46) + [0, 0, 0.003], 0.008, "arm")


def facing(z):
    return np.interp(z, [1.20, 1.315, 1.49, 1.605, 1.675, 1.70], [0.405, 0.414, 0.344, 0.355, 0.482, 0.616])


def tailor(g, body, end, dress):
    # The front bands lie on top of the shaped body at every change of slope.
    def center(u, t, pad=0):
        z = mix(1.689, end(0.4), t)
        a = (2 * u - 1) * facing(z)
        z = mix(1.689, end(a), t)
        return body(a, z, 0.0045 + pad)

    g.grid(center, 14, 36, 7)
    piping(g, lambda t: center(0.5, t, 0.001), 0.002, 9, steps=40)
    for s in (-1, 1):
        edge = 0.5 + 0.5 * s
        piping(g, lambda t, edge=edge: center(edge, t, 0.001), 0.0042, 9, steps=40)
        piping(g, lambda t, edge=edge: center(edge, t, 0.005), 0.0014, 15, steps=40)
        # A pair of swept cloud scrolls, each returning towards the placket.
        for sign in (-1, 1):

            def curl(t, pad, s=s, sign=sign):
                if t < 0.38:
                    u = t / 0.38
                    offset = 0.43 * sin(0.5 * pi * u)
                    z = 1.476 + sign * 0.037 * (1 - cos(pi * u)) * 0.5
                else:
                    u = (t - 0.38) / 0.62
                    r = 1 - 0.91 * u
                    a = tau * u * 1.13
                    z = 1.476 + sign * (0.037 + 0.018 * r * sin(a))
                    offset = 0.26 + 0.17 * r * cos(a)
                return body(s * (facing(z) + offset), z, pad)

            piping(g, lambda t: curl(t, 0.005), 0.0066, 7, steps=30)
            piping(g, lambda t: curl(t, 0.011), 0.0018, 15, steps=30)

    def neck(u, t):
        a = mix(0.058, tau - 0.058, u)
        return A(
            [
                (0.072 + 0.014 * t) * sin(a),
                0.049 - (0.077 + 0.013 * t) * cos(a),
                1.737 - 0.073 * t - 0.011 * max(0, cos(a)) ** 9,
            ]
        )

    g.grid(neck, 64, 9, 0)
    for t in (0, 1):
        piping(g, lambda u, t=t: neck(u, t), 0.0035, 7, steps=64)
    for u in (0, 1):
        piping(g, lambda t, u=u: neck(u, t), 0.0027, 15, steps=10)
    # Rounded cord loops, with a small knot at each end and a gilt centre.
    for z in [1.645, 1.56, 1.475, 1.390, 1.26]:
        if dress and z < 1.31:
            continue
        for s in (-1, 1):

            def frog(t, z=z, s=s):
                a = s * facing(z) * (0.39 - 0.33 * cos(tau * t))
                return body(a, z + 0.007 * sin(tau * t), 0.011)

            piping(g, frog, 0.0034, 15, steps=14)
            g.gem(frog(0.5), A([0.005, 0.004, 0.005]), 15)
        brass(g, body(0, z, 0.013), 0.012)

    def sash(u, t):
        return body(tau * u, 1.351 - 0.061 * t, 0.014)

    g.grid(sash, 80, 8, 9)
    for t in (0, 1):
        piping(g, lambda u, t=t: sash(u, t), 0.00155, 15, steps=80)
    for s in (-1, 1):
        g.grid(lambda u, t, s=s: body(s * (0.349 + 0.088 * u), 1.35 - 0.058 * t, 0.016), 4, 5, 15)
    p = sash(0, 0.5) + [0, -0.009, 0]
    brass(g, p, 0.036)
    # Map the round buckle face in Cartesian coordinates.
    first = len(g.p)
    g.grid(
        lambda u, t: p + A([0.034 * t * sin(tau * u), -0.022 + 0.009 * t**2, 0.034 * t * cos(tau * u)]),
        32,
        5,
        14,
    )
    for k in range(first, len(g.p)):
        x, _, z = (g.p[k] - p) / 0.068
        g.uv[k] = ((2.5 + x * 0.95) / 4, (0.5 + z * 0.95) / 4)
    piping(g, lambda t: p + A([0.034 * sin(tau * t), -0.013, 0.034 * cos(tau * t)]), 0.002, 4, steps=32)
    fit_waist(g, 1.318, 0.03)
    sleeves(g, cuff, layered=True)


def skirt(kind):
    g = Garment()
    dress = kind == "Dress"
    long = kind == "Mamian"
    if dress:
        jacket(g, True, tailor)
    first = len(g.p)
    hem = {"Dress": 0.655, "Mamian": 0.371, "Skirt": 0.789}[kind]
    top = 1.322 if dress else 1.30

    def guide(a, z, western=False, pad=0):
        p = skirt_guide(a, z, False, pad)
        fall = ease((1.095 - z) / 0.45)
        hip = np.exp(-(((z - 1.055) / 0.19) ** 2)) * ease((1.26 - z) / 0.08)
        p[0] += (0.010 * hip - 0.031 * fall + (0.034 if long else 0.0) * ease((0.76 - z) / 0.42)) * sin(a)
        p[1] += 0.045 * fall * cos(a) + 0.018 * hip * max(0, cos(a))
        return p

    def point(a, t, depth=0):
        z = mix(top, hem - 0.016 * max(0, -cos(a)), t)
        return guide(a, z, pad=depth)

    def band(fn, cols, start, width, tile, lift=0.002):
        g.grid(lambda u, t: fn(u, start + width * t, lift), cols, 3, tile, "skirt")

    def woven(surface, columns, rows, tile, start, end, reverse=False, width=1):
        # Map the motif into the hem on the shell itself. The unembroidered
        # fabric above it samples the plain selvedge of the same swatch.
        offset = len(g.uv)
        g.grid(surface, columns, rows, tile, "skirt", reverse=reverse)
        for k in range(offset, len(g.uv)):
            j, i = divmod(k - offset, columns + 1)
            u = min(0.995, max(0.005, (i / columns - 0.5) / width + 0.5))
            v = min(0.99, max(0.01, (j / rows - start) / (end - start)))
            g.uv[k] = ((tile % 4 + u) / 4, 1 - (tile // 4 + v) / 4)

    if dress:
        # A narrow black facing continues below the buckle to the hem.
        def fall(a, t, pad=0):
            pleat = 0.011 * cos(10 * a) * ease((1.15 - abs(cos(a))) / 0.56) * ease((t - 0.23) / 0.63)
            return point(a, t, pad + pleat)

        def seam(t):
            return mix(0.410, 0.236, ease(t / 0.76))

        def front(u, t, pad=0):
            return fall((u * 2 - 1) * seam(t), t, pad)

        g.grid(front, 14, 36, 7, "skirt")
        for s in (-1, 1):

            def side(u, t, pad=0, s=s):
                return fall(s * mix(seam(t), pi, u), t, pad)

            def wave_panel(u, t):
                return side(u * 0.315, t)

            woven(wave_panel, 18, 36, 12, 0.728, 0.977, s < 0)
            g.grid(lambda u, t: side(0.315 + 0.685 * u, t), 35, 36, 0, "skirt", reverse=s < 0)
            piping(g, lambda t: side(0, t, 0.0015), 0.0024, 15, "skirt", 36)
            band(side, 52, 0.977, 0.023, 7)
            band(side, 52, 0.974, 0.006, 4, 0.003)
        piping(g, lambda t: front(0.5, t, 0.001), 0.0028, 9, "skirt", 36)
        band(front, 14, 0.974, 0.006, 4)
    elif long:
        # Two uninterrupted flat doors with directional knife pleats on the sides.
        half = 0.563
        for angle in [0, pi]:

            def door(u, t, pad=0, angle=angle):
                a = angle + half * (2 * u - 1)
                p = point(a, t, pad)
                q = point(angle, t, pad)
                p[1] = mix(p[1], q[1], 0.58 * ease((t - 0.085) / 0.35))
                return p

            woven(door, 24, 38, 13, 0.688, 0.968)
            for u in (0, 1):
                piping(g, lambda t, u=u: door(u, t, 0.002), 0.004, 7, "skirt", 38)
                piping(g, lambda t, u=u: door(u, t, 0.006), 0.00165, 4, "skirt", 38)
            band(door, 24, 0.963, 0.037, 7)
            band(door, 24, 0.973, 0.008, 1, 0.003)
            band(door, 24, 0.987, 0.005, 4, 0.003)
        profile = [
            (0, 0.014),
            (0.32, 0.016),
            (0.7, 0.017),
            (1.12, 0.016),
            (1.14, 0.012),
            (0.72, -0.011),
            (0.78, -0.014),
            (0.99, -0.014),
            (1, 0.014),
        ]
        for s in (-1, 1):
            for j in range(8):

                def tuck(u, t, pad=0, j=j, s=s):
                    release = ease((t - 0.045) / 0.32)
                    dx, dy = profile[round(u * 8)]
                    # Taper the final return so it ends before the back door binding.
                    if j == 7:
                        dx = min(dx, 0.98) if u < 1 else 1
                        dy *= ease((1 - u) / 0.80)
                    a = s * mix(half, pi - half, (j + mix(u, dx, release)) / 8)
                    p = point(a, t, pad + dy * release)
                    # Meet the flattened door edges even while the pleats open.
                    correction = 0.58 * ease((t - 0.085) / 0.35)
                    for edge in (0, pi):
                        near = ease((half + 0.27 - abs(abs(a) - edge)) / 0.27)
                        p[1] += near * correction * (point(edge, t, pad)[1] - point(a, t, pad)[1])
                    p[0] -= s * 0.014 * release * abs(sin(half)) * max(0, 1 - j - u)
                    p[1] += 0.014 * release * cos(a) * max(0, 1 - j - u)
                    return p

                g.grid(tuck, 8, 31, 10, "skirt", reverse=s < 0)
                band(tuck, 8, 0.963, 0.037, 7)
                band(tuck, 8, 0.973, 0.008, 1, 0.003)
                band(tuck, 8, 0.987, 0.005, 4, 0.003)
    else:
        # A broad box pleat on either side carries a small cloud spray.
        profile = [
            (-0.5, -0.013),
            (-0.31, -0.012),
            (-0.43, 0.012),
            (-0.36, 0.016),
            (-0.18, 0.018),
            (0, 0.019),
            (0.18, 0.018),
            (0.36, 0.016),
            (0.43, 0.012),
            (0.31, -0.012),
            (0.5, -0.013),
        ]
        for i in range(12):

            def fold(u, t, pad=0, i=i):
                x, d = profile[round(u * 10)]
                free = ease((t - 0.13) / 0.32)
                return point(tau * (i + mix(u - 0.5, x, free)) / 12, t, pad + free * d)

            if i in (1, 11):
                woven(fold, 10, 23, 3, 0.69, 0.93, width=0.43)
            else:
                g.grid(fold, 10, 23, 2, "skirt")
            band(fold, 10, 0.952, 0.013, 4)
            band(fold, 10, 0.968, 0.032, 7)
    if not dress:
        g.grid(lambda u, t: guide(tau * u, 1.318 - 0.058 * t, pad=0.004), 64, 4, 7, "skirt")
    fit_waist(g, 1.318, 0.03, loose=range(first))
    obj = save(g, prefix + kind, atlas)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem - 0.036, top_z=1.21)


def qipao_bodice(g, body, end, dress):
    shell = list(range(len(g.p)))

    # A rounded mandarin collar with a short centre opening.
    def neck(u, t):
        a = mix(0.04, tau - 0.04, u)
        opening = ease((0.26 - min(a, tau - a)) / 0.22)
        a += 0.073 * opening * (1 - t) ** 3 * (1 if a < pi else -1)
        return A(
            [
                (0.072 + 0.014 * t) * sin(a),
                0.049 - (0.078 + 0.013 * t) * cos(a),
                1.742 - 0.077 * t - 0.012 * max(0, cos(a)) ** 9 - 0.012 * opening * (1 - t) ** 3,
            ]
        )

    g.grid(neck, 64, 8, 7)
    piping(g, lambda u: neck(u, 0), 0.0024, 15, steps=64)
    piping(g, lambda u: neck(u, 1), 0.0026, 1, steps=64)
    for u in (0, 1):
        piping(g, lambda t, u=u: neck(u, t), 0.0025, 15, steps=9)

    # Curve around the right chest and turn into the wearer's right side seam.
    def placket(t, offset=0, pad=0):
        a = -1.36 * ease((t + 0.045) / 0.853)
        z = 1.674 - 0.28 * t + 0.026 * sin(pi * t)
        # Offsets in the tangent plane keep the width even over the breast.
        tilt = 0.96 * sin(pi * min(1, t / 0.833))
        return body(a + offset * cos(tilt) / 0.15, z - offset * sin(tilt), 0.004 + pad)

    g.grid(lambda u, t: placket(t, (u - 0.5) * 0.025), 5, 40, 7)
    for offset in (-0.012, 0.012):
        piping(g, lambda t, offset=offset: placket(t, offset, 0.001), 0.0023, 15, steps=40)
    piping(g, lambda t: placket(t, 0, 0.001), 0.0026, 1, steps=40)
    for t in (0.085, 0.341, 0.601, 0.873):
        for s in (-1, 1):

            def loop(u, t=t, s=s):
                return placket(t + 0.015 * sin(tau * u), s * (0.021 - 0.018 * cos(tau * u)), 0.005)

            piping(g, loop, 0.0032, 4, steps=16)
        p = placket(t, 0, 0.006)
        g.gem(p, A([0.010, 0.010, 0.010]), 4)
        g.gem(p + (p - [0, 0.01, p[2]]) * 0.038, A([0.006, 0.006, 0.006]), 1)
    sleeves(g, sun_cuff)
    return body, placket, shell


def qipao():
    g = Garment()
    body, placket, shell = jacket(g, True, qipao_bodice)
    first = len(g.p)
    top, slit, hem = 1.302, 0.912, 0.341
    # Front and back depths measured separately from the neutral hip and calf.
    levels = [hem, 0.49, 0.62, 0.79, 0.936, 1.02, 1.08, 1.14, 1.2, 1.24, 1.28, top]
    width = [0.264, 0.26, 0.249, 0.245, 0.252, 0.244, 0.23, 0.208, 0.181, 0.161, 0.148, 0.148]
    front = [0.137, 0.135, 0.134, 0.141, 0.149, 0.143, 0.132, 0.124, 0.122, 0.118, 0.116, 0.116]
    back = [0.181, 0.179, 0.174, 0.173, 0.18, 0.197, 0.205, 0.19, 0.157, 0.133, 0.122, 0.122]

    def guide(a, z, western=False, pad=0):
        w = np.interp(z, levels, width)
        f = np.interp(z, levels, front)
        b = np.interp(z, levels, back)
        # Ease the bias-cut fabric over the outside of each thigh.
        c = cos(a)
        ease_side = 1 + 0.18 * sin(a) ** 2 * ease((1.21 - z) / 0.21)
        x = (w + pad) * sin(a)
        y = (b - f) * 0.5 - ((b + f) * 0.5 + pad) * c * ease_side
        # The rear vent corners pass the fullest part of the calves in the rest pose.
        y += 0.035 * ease((0.851 - z) / 0.41) * ease((-c - 0.07) / 0.26) * ease((abs(sin(a)) - 0.49) / 0.32)
        seam = ease((z - 1.241) / (top - 1.241))
        if seam:
            rim = body(a, top, pad)
            rim[2] = z
            return mix(A([x, y, z]), rim, seam)
        return A([x, y, z])

    # The two grids meet along the hips. Below the vent each edge has its own
    # binding and skin weights. Reserve a complete row for the apex.
    rows = 54
    cols = 40
    upper = 22
    for face in (0, pi):

        def panel(u, t, pad=0, face=face):
            row = t * rows
            z = (
                mix(top, slit, row / upper)
                if row <= upper
                else mix(slit, hem, (row - upper) / (rows - upper))
            )
            down = max(0, (slit - z) / (slit - hem))
            opening = 0.29 * (1 - np.exp(-down * 4)) + 0.115 * down
            a = face + (2 * u - 1) * (pi * 0.5 - opening)
            z += 0.018 * ease((down - 0.91) / 0.09) * ease((abs(u - 0.5) - 0.44) / 0.06)
            return guide(a, z, pad=pad)

        start = len(g.p)
        g.grid(panel, cols, rows, 0, "skirt")
        shell.extend(range(start, start + (upper + 1) * (cols + 1)))
        for i in range(start, len(g.p)):
            row, col = divmod(i - start, cols + 1)
            if row <= upper:
                # Use the same waist groups as the bodice down to the hip.
                g.weights[i] = weights(g.p[i], "body")
            if face == 0:
                # Keep the flower embroidery on the front skirt, right of centre.
                u = np.clip((col / cols - 0.25) / 0.75, 0.005, 0.995)
                v = np.clip((row - upper - 3) / (rows - upper - 3), 0.005, 0.995)
                g.uv[i] = ((2 + u) / 4, 1 - (2 + v) / 4)
        for s in (0, 1):

            def vent(u, t, pad=0, s=s):
                return panel(s + (1 - 2 * s) * 0.037 * u, (upper + (rows - upper) * t) / rows, 0.002 + pad)

            g.grid(vent, 3, 32, 7, "skirt", reverse=s == 1)
            piping(g, lambda t: vent(0.86, t, 0.001), 0.0021, 15, "skirt", 32)
            piping(g, lambda t: vent(0.06, t, 0.001), 0.0028, 1, "skirt", 32)

        def binding(u, t):
            return panel(u, 1 - 0.032 * t, 0.0025)

        g.grid(binding, 40, 3, 7, "skirt", reverse=True)
        piping(g, lambda u: binding(u, 0.84), 0.0026, 15, "skirt", 40)
        piping(g, lambda u: binding(u, 0.09), 0.0027, 1, "skirt", 40)

    # Continue the curved placket along the right seam to the vent.
    def side_band(t, offset=0, pad=0):
        z = mix(placket(1)[2], slit, t)
        a = mix(-1.36, -pi * 0.5, ease(t / 0.33))
        a += offset / np.interp(z, levels, front)
        return (body if z >= top else guide)(a, z, pad=0.004 + pad)

    g.grid(lambda u, t: side_band(t, (u - 0.5) * 0.023), 4, 32, 7)
    for s in (-1, 1):
        piping(g, lambda t, s=s: side_band(t, s * 0.011, 0.001), 0.0021, 15, steps=32)
        # Small double loops finish the binding across each vent.
        for side in (-1, 1):

            def bar(u, s=s, side=side):
                return guide(
                    s * pi * 0.5 + side * (0.096 - 0.088 * cos(tau * u)),
                    slit + 0.009 + 0.006 * sin(tau * u),
                    pad=0.008,
                )

            piping(g, bar, 0.003, 4, steps=14)
        p = guide(s * pi * 0.5, slit + 0.009, pad=0.009)
        g.gem(p, A([0.007, 0.011, 0.010]), 4)
        g.gem(p + [s * 0.005, 0, 0], A([0.004, 0.006, 0.006]), 1)
    piping(g, lambda t: side_band(t, 0, 0.001), 0.0026, 1, steps=32)

    fit_waist(g, 1.313, 0.046)
    # Use the ink lining only for the front panel, leaving the gilt trims opaque.
    count = (cols + 1) * (rows + 1)
    g.lining = [(0, 0)] * len(g.p)
    g.lining[first : first + count] = [(1, 0)] * count
    obj = g.save(prefix + "Qipao", ASSETS / (prefix + "QipaoFabric.png"))
    ids = list(range(first, len(g.p)))

    def free_edges(across):
        # Blend the sides towards their own front or rear chain only below the slit.
        z = A(g.p)[first:, 2]
        amount = 0.76 * ease((slit - z) / 0.16)
        side = np.where(across < 4, 2.0, 6.0)
        offset = across - side
        return across + amount * np.clip(offset / 0.25, -1, 1) * np.maximum(0, 1 - abs(offset))

    bind_skirt(obj, ids, True, guide, hem_z=hem - 0.012, top_z=1.196, adjust_columns=free_edges)
    # Share normals across the waist and closed hip seams without joining the vents.
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    mesh.verts.ensure_lookup_table()
    bmesh.ops.remove_doubles(mesh, verts=[mesh.verts[i] for i in shell], dist=0.00001)
    mesh.to_mesh(obj.data)
    mesh.free()
    obj.data.update()


def braids():
    class BlackSilk(PeriodHair):
        def surface(self, points, u, ribbon=False):
            super().surface(points[::2] if len(points) > 70 else points, u, ribbon)

    h = BlackSilk()
    h.shell()
    # Fine blunt bangs with small openings at the brow.
    for j in range(15):
        x = j / 7 - 1
        z = 1.870 - 0.023 * abs(x) ** 4 + 0.009 * cos(j * 2.7)
        h.lock(
            [
                (0.026 * x, -0.032, 2.023, 0.011),
                (0.070 * x, -0.094 + 0.022 * x * x, 1.971, 0.020),
                (0.101 * x - 0.002, -0.121 + 0.041 * x * x, 1.917, 0.017),
                (0.112 * x - 0.006, -0.124 + 0.046 * x * x, z + 0.017, 0.010),
                (0.113 * x - 0.003 + 0.004 * sin(j * 4), -0.119 + 0.043 * x * x, z, 0.0004),
            ],
            thickness=0.21,
        )
    for s in (-1, 1):
        for j in range(3):
            h.lock(
                [
                    (s * x, y + j * 0.014, z + j * 0.009, r)
                    for x, y, z, r in [
                        (0.096, -0.045, 1.978, 0.016),
                        (0.125, -0.064, 1.905, 0.023),
                        (0.119 + 0.008 * j, -0.079, 1.823, 0.018),
                        (0.131 + 0.004 * j, -0.094, 1.782, 0.014),
                        (0.128, -0.105, 1.742, 0.010),
                        (0.110 - 0.006 * j, -0.117, 1.703 + 0.012 * j, 0.0005),
                    ]
                ],
                (s * 0.46, -1, 0),
                0.29,
            )
    # Sleek long back curtain, tucked narrowly behind the shoulder.
    for j, a in enumerate(np.linspace(-1.43, 1.43, 19)):
        x, q = sin(a), cos(a)
        end = 1.141 + 0.098 * x * x + 0.034 * cos(2.28 * j)
        h.lock(
            [
                (0.085 * x, 0.048 + 0.090 * q, 2.012, 0.025),
                (0.138 * x, 0.050 + 0.142 * q, 1.914, 0.031),
                (0.147 * x, 0.099 + 0.119 * q, 1.827, 0.029),
                (0.145 * x, 0.165 + 0.073 * q, 1.730, 0.033),
                (0.128 * x, 0.219 + 0.029 * q, 1.603, 0.027),
                (0.115 * x, 0.230 + 0.014 * q, 1.487, 0.028),
                (0.117 * x, 0.206 + 0.013 * q, 1.342, 0.027),
                (0.130 * x + 0.007 * sin(j), 0.201 + 0.012 * q, end + 0.046, 0.021),
                (0.114 * x + 0.011 * sin(j), 0.211 + 0.011 * q, end, 0.0005),
            ],
            (x * 0.57, q, 0),
            0.47,
        )
    for s in (-1, 1):
        # Each temple plait consists of three crossing strands.
        for j in range(3):
            braid = []
            for t in np.linspace(0, 1, 47):
                a = 1.46 * (1 - t)
                tw = 13 * pi * t + tau * j / 3
                r = 0.009 * cos(tw)
                braid.append(
                    (
                        s * (0.157 + r) * sin(a),
                        0.042 + 0.078 * t + (0.149 + r) * cos(a),
                        1.897 - 0.161 * t - 0.028 * sin(pi * t) + 0.007 * sin(tw),
                        0.0076,
                    )
                )
            h.lock(braid, (s * 0.42, 1, 0), 0.94)

    # Keep grazing hair samples away from the atlas edge and the tassel.
    h.uv = [(0.115 + 0.67 * u, v) for u, v in h.uv]

    def knot(points, gold=False):
        start = len(h.uv)
        h.lock(points, (0, 1, 0), 0.84, True)
        for k in range(start, len(h.uv)):
            u, v = h.uv[k]
            h.uv[k] = (0.93 if gold else 0.80 + 0.36 * (u - 0.78), v)

    # Interwoven diamond, double side loops and paired knotted silk tassels.
    for s in (-1, 1):
        knot(
            [
                (0, 0.272, 1.768, 0.004),
                (s * 0.019, 0.282, 1.742, 0.004),
                (0, 0.281, 1.716, 0.004),
                (-s * 0.011, 0.276, 1.739, 0.004),
                (0, 0.276, 1.758, 0.004),
            ]
        )
        knot(
            [
                (0, 0.275, 1.744, 0.004),
                (s * 0.031, 0.273, 1.758, 0.005),
                (s * 0.045, 0.272, 1.745, 0.004),
                (s * 0.033, 0.274, 1.736, 0.004),
                (0, 0.279, 1.741, 0.004),
            ]
        )
        knot([(0, 0.275, 1.733, 0.003), (s * 0.017, 0.275, 1.693, 0.003), (s * 0.023, 0.281, 1.668, 0.003)])
        knot(
            [
                (s * 0.023, 0.28, 1.681, 0.004),
                (s * 0.023, 0.281, 1.67, 0.009),
                (s * 0.023, 0.281, 1.663, 0.004),
            ],
            True,
        )
        knot(
            [
                (s * 0.023, 0.281, 1.663, 0.004),
                (s * 0.023, 0.284, 1.653, 0.009),
                (s * 0.024, 0.289, 1.603, 0.011),
                (s * 0.024, 0.289, 1.6, 0.009),
            ]
        )
    knot([(0, 0.284, 1.751, 0.003), (0, 0.288, 1.741, 0.009), (0, 0.284, 1.732, 0.003)], True)
    obj = h.finish(prefix + "Hair", ASSETS / (prefix + "HairColor.png"))
    hair.bind(obj)
    p = A(h.vertices)
    x, y, z = p.T
    lift = ease((1.816 - z) / 0.262) * ease((y - 0.05) / 0.106)
    # Keep the side locks clear of the cape when the head tilts to one side.
    shoulder = (
        ease((1.839 - z) / 0.155)
        * ease((z - 1.39) / 0.283)
        * ease((y - 0.04) / 0.09)
        * ease((abs(x) - 0.055) / 0.05)
    )
    p[:, 0] *= 1 + 0.13 * lift
    p[:, 1] += (0.065 + 0.109 * ease((1.71 - z) / 0.46)) * lift + 0.045 * shoulder
    cape = obj.shape_key_add(name=prefix + "HairCape", from_mix=False)
    cape.data.foreach_set("co", p.astype("f").ravel())


def sleeve_ease(p):
    x, y, _ = p
    f = ease((x - 0.30) / 0.112) * ease((0.09 - y) / 0.05) * ease((y + 0.070) / 0.055)
    p += A([0.007, -0.009, 0.007]) * f
    # Round the bottom corner over the cuff for a bent arm across the chest.
    x, y, z = p
    corner = (
        ease((1.55 - z) / 0.077)
        * ease((-y - 0.045) / 0.05)
        * ease((x - 0.129) / 0.065)
        * ease((0.367 - x) / 0.074)
    )
    p += A([0.007, -0.008, 0.014]) * corner


def fit_cape_reach(cape):
    # Open only the upper leading edge for the broad sleeve on a full forward reach.
    x, y, z = A([v.co[:] for v in cape.data.vertices]).T
    front = (
        ease((z - 1.49) / 0.08)
        * ease((1.69 - z) / 0.06)
        * ease((-y - 0.08) / 0.05)
        * ease((0.23 - abs(x)) / 0.072)
    )
    for side, sign in (("Left", 1), ("Right", -1)):
        key = cape.data.shape_keys.key_blocks["AdmiralReach" + side]
        coords = A([v.co[:] for v in key.data])
        coords[:, 0] += sign * 0.040 * front * ease((sign * x - 0.026) / 0.04)
        key.data.foreach_set("co", coords.astype("f").ravel())


def clasp(g, s, drape):
    # Short frog closure with a twin disc at each end. The open sides show the lining.
    p = drape(0.054, 0.153) + [0, -0.007, 0.004]
    # This ornament is not lined. Keep the reverse gold as well.
    start = len(g.p)
    g.gem(p, A([0.019, 0.008, 0.017]), 15)
    g.gem(p + [0, -0.007, 0], A([0.010, 0.005, 0.010]), 1)
    for y in (0, 0.007):

        def cord(t, y=y):
            q = mix(p, A([0, -0.093, 1.676]), t)
            q[1] -= 0.011 * sin(pi * t)
            q[2] -= 0.005 * sin(pi * t) + y
            return q

        piping(g, cord, 0.0033, 4, steps=10)
    if s > 0:
        brass(g, cord(1), 0.0095)
    g.lining[start:] = [(0, 0)] * (len(g.p) - start)


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    peaked_cap("qingadm", prefix + "Cap", "NavyChinaVariants", 1.968)
    braids()
    # Both separate skirts start their motion below the short jacket.
    g = Garment()
    jacket(g, False, tailor, hem_lift=0.043)
    save(g, prefix + "Tunic", atlas)
    for kind in ("Skirt", "Dress", "Mamian"):
        skirt(kind)
    qipao()
    mantle(prefix + "Cape", atlas, clasp, ease_sleeve=sleeve_ease, reach_scale=1.36)
    fit_cape_reach(bpy.data.objects[prefix + "Cape"])
    inset_tiles(prefix, (3, 6, 12, 13, 14))
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/QingAdmiral.blend"), compress=True
    )
