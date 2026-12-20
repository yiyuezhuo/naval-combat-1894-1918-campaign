"""Anime Female Meiji infantry samples, using the shared fitted service jacket."""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_redcoat import (
    A, ASSETS, Garment, bind_coattail, bind_skirt, bodice, brass, cos, ease,
    lace_boots, mix, pi, piping, save, sin, skirt_guide, tau, weights,
)

navy = ASSETS / "MeijiFabric.png"
summer = ASSETS / "MeijiSummerFabric.png"


def kepi():
    """Shallow crown, yellow band with a faceted star and a short lacquered peak."""
    g = Garment()
    cy = 0.024

    def cap(a, z, x, y):
        return A([x*sin(a), cy-y*cos(a), z-0.038*y*cos(a)])

    def profile(rows, tile, limit=pi):
        def pt(u, v):
            a = limit*(2*u-1)
            z, x, y = rows[round(v*(len(rows)-1))]
            return cap(a, z, x, y)
        g.grid(pt, 64, len(rows)-1, tile)

    profile([(2.007, 0.0001, 0.0001), (2.006, 0.067, 0.079), (2.002, 0.105, 0.119),
             (1.998, 0.114, 0.129), (1.991, 0.117, 0.132), (1.98, 0.117, 0.133),
             (1.944, 0.113, 0.131)], 12)
    profile([(1.947, 0.114, 0.132), (1.941, 0.114, 0.132), (1.908, 0.113, 0.131),
             (1.904, 0.111, 0.129)], 4)
    profile([(1.915, 0.115, 0.134), (1.904, 0.115, 0.134), (1.901, 0.11, 0.129)], 13)

    def visor(u, v):
        a = (u-0.5)*2.94
        extension = sin(pi*v)**0.75
        return cap(a, 1.91-0.021*cos(a)*extension-0.006*v, 0.11+0.006*extension,
                   0.13+0.044*extension*cos(a))

    g.grid(visor, 48, 10, 13)
    piping(g, lambda u: visor(u, 0.5), 0.0016, 13, steps=48)
    for s in (-1, 1):
        brass(g, cap(s*1.38, 1.913, 0.114, 0.135), 0.005)

    def star(u, v, rim=False):
        i = round(10*u)
        r = (0.018 if i % 2 == 0 else 0.0084)*(1-0.999*v)*(1.18 if rim else 1)
        y = cy-0.133 if rim else cy-0.135-0.007*v
        return A([r*sin(pi*i/5), y, 1.925+r*cos(pi*i/5)])

    g.grid(lambda u, v: star(u, v, True), 10, 1, 15)
    g.grid(star, 10, 1, 4)
    g.weights = [{"Head": 1.0} for _ in g.p]
    save(g, "MeijiKepi", navy)


def rear_knot(g):
    # Folded sash with flat loops and two short diagonal tails, secured at the belt.
    first = len(g.p)
    for s in (-1, 1):
        def loop(u, t):
            f = sin(pi*u)
            return A([s*(0.01+0.079*f), 0.158+0.022*sin(tau*u)+0.009*f,
                      1.304+0.028*f+(t-0.5)*(0.023+0.036*f)])
        g.grid(loop, 20, 6, 11)

        def tail(u, t):
            return A([s*(0.013+0.047*t+(u-0.5)*0.042),
                      0.166+0.078*t+0.009*sin(pi*t)+0.004*cos(pi*2*u),
                      1.312-0.128*t+0.019*u*t])
        g.grid(tail, 9, 10, 11)
    g.grid(lambda u,t: A([(u-0.5)*0.037, 0.169+0.021*cos(tau*t),
                           1.309+0.02*sin(tau*t)]), 6, 16, 11)
    for i in range(first, len(g.p)):
        g.weights[i] = {"LowerBackAdjust": 0.75, "LowerBack": 0.25}


def pleats(long, *, slot=None, fabric=navy, short_hem=0.759, stripes=((0.929, 0.018, 6),)):
    g = Garment()
    name = slot or ("MeijiHakama" if long else "MeijiSkirt")
    folds, tile, hem = (8, 10, 0.407) if long else (12, 2, short_hem)
    top = 1.299

    def guide(a, z, western=False, pad=0):
        # Ease below the hips only. Keep the knee clear but limit bell flare.
        q = skirt_guide(a, z, False, pad)
        release = ease((1.095-z)/0.40)
        q[0] -= (0.018 if long else 0.021)*release*sin(a)
        q[1] += (0.039 if long else 0.025)*release*cos(a)
        if long:
            # Ease the side seams over the full width of the neutral hips.
            hip = np.exp(-((z-1.055)/0.19)**2) * ease((1.26-z)/0.08)
            q[0] += (0.009*hip - 0.012*release)*sin(a)
            q[1] += 0.021*hip*max(0, cos(a))
            q += A([0.016*sin(a), -0.010*cos(a), 0])*ease((0.70-z)/0.36)
        return q

    # The deeper hakama returns are directed towards the centre of each panel.
    profile = [(-0.5, -0.014), (-0.336, -0.013), (-0.307, -0.008),
               (-0.427, 0.01), (-0.427, 0.015), (-0.393, 0.017),
               (-0.21, 0.019), (0, 0.02), (0.21, 0.019),
               (0.393, 0.017), (0.427, 0.015), (0.427, 0.01),
               (0.307, -0.008), (0.336, -0.013), (0.5, -0.014)]
    # Six mirrored front and side pleats, with two broader panels at the back.
    edges = np.radians([0, 32, 66, 115, 180])
    for j in range(folds):
        def fold(u, t, pad=0):
            x, depth = profile[round(u*(len(profile)-1))]
            free = ease((t-0.025)/0.16) if long else ease((t-0.133)/0.316)
            if long:
                k = min(j, folds-1-j)
                frac = mix(u, 0.5+x, free)
                if j >= folds//2:
                    frac = 1-frac
                a = mix(edges[k], edges[k+1], frac) * (1 if j < folds//2 else -1)
            else:
                a = tau*(j+mix(u-0.5, x, free))/folds
            z = mix(top, hem-0.012*max(0, -cos(a))+0.004*cos(folds*a), t)
            if long:
                # Press the pleats flat over the upper thigh and let them open below.
                depth *= 0.23 + 0.83*ease((1.035-z)/0.26)
            return guide(a, z, pad=pad+free*depth*(1 if long else 0.92))
        g.grid(fold, 14, 29 if long else 18, tile, "skirt")
        if not long:
            for start, width, colour in stripes:
                g.grid(lambda u,t: fold(u, start+width*t, 0.0024), 14, 2, colour, "skirt")

    g.grid(lambda u,t: guide(tau*u, top+0.013-0.05*t, pad=0.004), 60, 5,
           10 if long else 7, "skirt")
    for j,p in enumerate(g.p):
        if p[2] >= 1.171:
            f = 0.82*ease((p[2]-1.19)/0.102)
            g.weights[j] = {k: v*(1-f) for k,v in weights(p, "body").items()}
            g.weights[j]["LowerBackAdjust"] = f
    cloth_count = len(g.p)
    if long:
        rear_knot(g)
    obj = save(g, name, fabric)
    bind_skirt(obj, list(range(cloth_count)), True, guide, hem_z=hem-0.04, top_z=1.21)


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    pleats(False)
    pleats(True)
    for name, drop in (("MeijiTunic", 0.10), ("MeijiSummerTunic", 0.06), ("MeijiWaist", None)):
        g = Garment()
        edge = bodice(g, False, "Waist" if drop is None else None, field=True, drop=drop)
        obj = save(g, name, summer if name == "MeijiSummerTunic" else navy)
        if drop is not None:
            bind_coattail(obj, g, edge, "MeijiSkirt")
    lace_boots("MeijiTallBoots", navy, 0.096)
    kepi()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(
        filepath=str(Path.cwd() / "ArtSource/AnimeFemale/MeijiInfantry.blend"), compress=True
    )
