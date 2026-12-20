"""Profiles of late nineteenth-century infantry caps and helmets."""

from math import pi, sqrt
from forms import grid, ball, TAU, sin, cos
from layout import uv


def make_hat(s, w, style, sex):
    cy = 0.024

    def ring(zxy, tile="shell", warp=None, arc=pi, n=48):
        def surface(u, v):
            i = round(v * (len(zxy) - 1))
            a = (u * 2 - 1) * arc
            z, rx, ry = zxy[i]
            x, y = rx * sin(a), -ry * cos(a)
            if warp:
                x, y, z = warp(x, y, z, a, i)
            if style == "Furage":
                if tile == "shell":
                    v = 0.54 + 0.44 * v
                elif tile == "band":
                    v = 0.04 + 0.41 * v
            return (x, y + cy, z), w, u, v

        grid(
            s,
            n,
            len(zxy) - 1,
            surface,
            "band" if style == "Furage" and tile == "shell" else tile,
        )

    def dome(z, h, rx, ry):
        return [
            (z + h * sin(b), rx * cos(b), ry * cos(b))
            for b in (0, 0.2, 0.4, 0.59, 0.79, 0.99, 1.18, 1.37, 1.5706)
        ]

    def stud(x, y, z, rx, rz, tile, depth=0.004):
        ball(s, (x, cy + y, z), (rx, depth, rz), w, tile, 16, 6)

    if style in ("Spike", "Pith", "Home"):
        pith = style == "Pith"
        german = style == "Spike"
        h = 0.117 if german else 0.163
        rx, ry = (0.118, 0.136) if not pith else (0.126, 0.145)
        rimx = 0.158 if pith else 0.118
        rimy = 0.201 if pith else 0.168

        def peak(x, y, z, a, i):
            if i == 3:
                return x, y, z
            f = abs(cos(a)) ** 1.4
            return x, y, z - (0.027 if cos(a) > 0 else 0.055) * f

        brim = [
            (1.908, rimx - 0.002, rimy - 0.002),
            (1.910, rimx, rimy),
            (1.914, rimx, rimy),
            (1.929, rx, ry),
        ]
        ring(brim, warp=peak)
        ring(dome(1.926, h, rx, ry))
        if pith:
            ring(
                [
                    (
                        1.923 + i * 0.004,
                        rx + 0.004 - i * 0.00028 + 0.001 * (i % 2),
                        ry + 0.004 - i * 0.00028 + 0.001 * (i % 2),
                    )
                    for i in range(11)
                ],
                "band",
            )
            ball(s, (0, cy, 2.089), (0.023, 0.023, 0.009), w, "band")
        else:
            ring(
                [(z, r + 0.0006, t + 0.0006) for z, r, t in brim[:3]],
                "brass",
                peak,
                1.35,
                32,
            )
            top = 1.926 + h
            ring(
                [
                    (top + z, r, r)
                    for z, r in (
                        (-0.007, 0.039),
                        (0, 0.038),
                        (0.006, 0.017),
                        (0.02, 0.014),
                        (0.023, 0.021),
                        (0.03, 0.015),
                        (0.046, 0.010),
                        (0.09 if german else 0.067, 0.0001),
                    )
                ],
                "brass",
                n=24,
            )
            ring(
                [(1.917, 0.12, 0.151), (1.932, 0.121, 0.138)],
                "black" if german else "brass",
                arc=1.67,
            )
            for sign in (-1, 1):
                ball(s, (sign * 0.12, cy, 1.924), (0.005, 0.012, 0.012), w, "brass")

            # A raised silhouette fitted to the dome instead of a flat billboard.
            def plate(outline, center, z0):
                def vertex(x, z, ridge):
                    y = -ry * sqrt(
                        max(0.01, 1 - (x / rx) ** 2 - ((z + z0 - 1.926) / h) ** 2)
                    )
                    return s.vert((x, cy + y - ridge, z + z0), w)

                vs = [vertex(x, z, 0.006) for x, z in outline]
                center_id = vertex(*center, 0.011)
                for j in range(len(vs)):
                    k = (j + 1) % len(vs)
                    ids = [center_id, vs[j], vs[k]]
                    tx = [
                        uv("device", 0.5 + x / 0.14, 0.5 + z / 0.085)
                        for x, z in (center, outline[j], outline[k])
                    ]
                    if (
                        (outline[j][0] - center[0]) * (outline[k][1] - center[1])
                        - (outline[k][0] - center[0]) * (outline[j][1] - center[1])
                    ) < 0:
                        ids.reverse()
                        tx.reverse()
                    s.face(ids, tx)

            if german:
                for sign in (-1, 1):
                    outline = [
                        (0.005, 0.006),
                        (0.023, 0.021),
                        (0.055, 0.027),
                        (0.047, 0.019),
                        (0.066, 0.017),
                        (0.054, 0.011),
                        (0.063, 0.008),
                        (0.047, 0.004),
                        (0.055, 0),
                        (0.039, -0.003),
                        (0.046, -0.008),
                        (0.026, -0.008),
                        (0.033, -0.015),
                        (0.019, -0.013),
                        (0.006, -0.005),
                    ]
                    plate(
                        [(sign * x, z) for x, z in outline],
                        (sign * 0.020, 0.006),
                        1.967,
                    )
                    plate(
                        [
                            (sign * x, z)
                            for x, z in [
                                (0.004, -0.006),
                                (0.027, -0.021),
                                (0.043, -0.018),
                                (0.036, -0.024),
                                (0.025, -0.025),
                                (0.002, -0.013),
                            ]
                        ],
                        (sign * 0.024, -0.022),
                        1.967,
                    )
                plate(
                    [
                        (-0.012, 0.009),
                        (-0.003, 0.017),
                        (-0.014, 0.019),
                        (-0.007, 0.023),
                        (-0.008, 0.033),
                        (0.008, 0.033),
                        (0.006, 0.021),
                        (0.013, 0.007),
                        (0.009, -0.012),
                        (0.017, -0.027),
                        (0, -0.033),
                        (-0.014, -0.026),
                        (-0.006, -0.013),
                    ],
                    (0, 0),
                    1.967,
                )
            else:
                outline = []
                for k in range(16):
                    r = 0.038 if k % 2 == 0 else 0.021
                    outline.append((r * sin(k * pi / 8), r * cos(k * pi / 8)))
                plate(outline, (0, 0), 1.987)
                plate(
                    [
                        (-0.012, 0.027),
                        (-0.015, 0.040),
                        (0, 0.048),
                        (0.015, 0.040),
                        (0.012, 0.027),
                    ],
                    (0, 0.035),
                    1.987,
                )
    elif style == "Slouch":
        ring(
            [
                (1.91, 0.11, 0.13),
                (1.905, 0.197, 0.206),
                (1.909, 0.198, 0.207),
                (1.914, 0.11, 0.13),
            ],
            warp=lambda x, y, z, a, i: (
                x,
                y,
                z + (0.021 * sin(a) ** 2 - 0.009 * cos(a) if i in (1, 2) else 0),
            ),
        )
        ring([(1.913, 0.111, 0.129), (1.932, 0.111, 0.130)], "band")
        ring(
            [
                (1.928, 0.110, 0.128),
                (1.97, 0.107, 0.125),
                (2.016, 0.093, 0.116),
                (2.05, 0.074, 0.095),
                (2.059, 0.048, 0.075),
                (2.043, 0.019, 0.040),
                (2.041, 0.0001, 0.0001),
            ],
            warp=lambda x, y, z, a, i: (
                x,
                y,
                z - (0.018 * cos(a) ** 2 if i in (3, 4) else 0),
            ),
        )
    elif style == "Wrap":
        ring(dome(1.912, 0.106, 0.114, 0.135))
        for j in range(4):
            z0 = 1.887 + j * 0.016
            ring(
                [
                    (z0, 0.111, 0.13),
                    (z0 + 0.008, 0.118, 0.137),
                    (z0 + 0.020, 0.118, 0.137),
                    (z0 + 0.028, 0.113, 0.133),
                ],
                "band",
                lambda x, y, z, a, i: (
                    x,
                    y,
                    z + 0.015 * cos(a) + 0.012 * sin(a + 0.5 * j),
                ),
            )
        stud(0.03, 0.127, 1.886, 0.026, 0.024, "band", 0.016)
        if sex == "Male":
            # Blend the queue down onto the upper back so it doesn't swing as a rigid cap.
            for k in range(3):

                def strand(u, v):
                    t = 1 - v
                    phase = TAU * (k / 3 + 10 * t)
                    r = 0.009 * (1 - 0.54 * t)
                    x = r * (0.87 * sin(phase) + sin(TAU * u))
                    y = (
                        0.158
                        + 0.061 * sin(min(t * 3, pi / 2))
                        + r * (0.43 * sin(2 * phase) - cos(TAU * u))
                    )
                    z = 1.90 - 0.53 * t
                    f = max(0, min(1, (t - 0.08) / 0.47))
                    weights = [(name, a * (1 - f)) for name, a in w if f < 1]
                    if f > 0:
                        weights.append(("Spine1", f))
                    return (x, y, z), weights, u, v

                grid(s, 6, 65, strand, "black")
    elif style in ("Furage", "Chepi", "Beskozyrka"):
        italy = style == "Chepi"
        rus = style == "Beskozyrka"
        if not rus:
            ring(
                [
                    (1.907, 0.109, 0.128),
                    (1.907, 0.111, 0.131),
                    (1.911, 0.111, 0.132),
                    (1.912, 0.109, 0.127),
                ],
                "black",
                lambda x, y, z, a, i: (
                    (x, y - 0.05 * cos(a) ** 2, z - 0.018 * cos(a))
                    if i in (1, 2)
                    else (x, y, z)
                ),
                pi / 2,
            )
        ring(
            [(1.905, 0.110, 0.128), (1.912, 0.112, 0.130), (1.951, 0.112, 0.131)],
            "band",
        )
        r = 0.128 if rus else 0.108
        top = 2.048 if italy else 2.013
        ring(
            [
                (1.949, 0.112, 0.130),
                (top - 0.02, r, r + 0.019),
                (top - 0.008, r, r + 0.02),
                (top, r - 0.01, r + 0.009),
                (top + 0.003, 0.059, 0.068),
                (top, 0.0001, 0.0001),
            ]
        )
        if not rus:
            ring([(1.916, 0.113, 0.132), (1.927, 0.113, 0.132)], "black", arc=1.61)
        if italy:
            stud(0, -0.132, 1.995, 0.024, 0.024, "device")
            stud(0, -0.133, 1.960, 0.022, 0.017, "brass")
            stud(0, -0.122, 2.044, 0.019, 0.019, "band", 0.016)
        if rus:
            stud(0, -0.132, 1.936, 0.010, 0.015, "device")
    else:
        raise ValueError(style)
    return s
