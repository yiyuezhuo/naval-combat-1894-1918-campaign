"""Build US General A/B/C on AnimeFemale.blend with the neutral UMA_3.blend as last argument."""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_admiral import inset_tiles, jacket, sleeves, swept_hair
from build_period import atlas_uv, hair
from build_redcoat import (
    ASSETS, A, Garment, bind_coattail, bind_skirt, block, brass, cos, ease, fit_waist,
    lace_boots, mix, pi, piping, save, sin, skirt_guide, tau,
)

prefix = "USGeneral"
fabric = ASSETS / (prefix + "Fabric.png")


def trim(g, side, arm, yoke):
    # A single band of subdued braid and four silver stars per shoulder.
    g.grid(lambda u, t: arm(u, .458 + .097*t, .0035), 36, 6, 0, "arm", reverse=side < 0)
    g.grid(lambda u, t: arm(u, .462 + .009*t, .0045), 36, 2, 1, "arm", reverse=side < 0)
    piping(g, lambda u: arm(u, .553, .004), .002, 9, "arm", 36)

    def board(u, t):
        return yoke(.86-.72*t, .18+.78*u) + [0, -.009, .008]
    g.grid(board, 20, 6, 12, "arm", reverse=side < 0)
    for t in (0, 1):
        piping(g, lambda u: board(u, t), .002, 9, "arm", 16)
    brass(g, yoke(.5, .135) + [0, -.009, .008], .006, "arm")


def collar(g):
    def band(a, t, pad=0):
        return A([(.074+.013*t+pad)*sin(a), .047-(.075+.017*t+pad)*cos(a),
                  1.724-.057*t-.014*(1-t)*max(0, cos(a))**30])

    g.grid(lambda u, t: band(tau*u, t), 64, 8, 0)
    for t in (0, 1):
        piping(g, lambda u: band(tau*u, t), .0016, 9, steps=64)
    for s in (-1, 1):
        g.grid(lambda u, t: band(s*.415+(u-.5)*.75, .12+.72*t, .0025), 16, 5, 6)
        # Tile 6 normally samples a narrow strip. The collar uses the full insignia.
        g.uv[-102:] = [atlas_uv(6, i/16, j/5) for j in range(6) for i in range(17)]


def pocket(g, surface, lower=False, zone="body"):
    # Central expansion pleat, double-stitched edges and a scalloped flap.
    g.grid(lambda u, t: surface(u, t, .004), 16, 10, 0, zone)
    for side in (0, 1):
        piping(g, lambda t: surface(side, t, .004), .0015, 9, zone, 12)
        piping(g, lambda t: surface(.38+.24*side, t, .006), .001, 9, zone, 10)
    piping(g, lambda u: surface(u, 1, .004), .0015, 9, zone, 12)
    g.grid(lambda u, t: surface(.38+.24*u, t, .006), 4, 10, 0, zone)

    def flap(u, t):
        depth = (.34 if lower else .29) + .1*(1-abs(2*u-1))
        return surface(u, t*depth, .008+.003*t)
    g.grid(flap, 16, 4, 0, zone)
    piping(g, lambda u: flap(u, 1), .0016, 9, zone, 16)
    brass(g, flap(.5, .68), .0075, zone)


def harness(g, body, waist):
    # The reference in ArmyCommand has the strap over the wearer's left shoulder.
    # Follow the wool shell over the pocket flaps and around to the back belt.
    def strap(u, t, rear=False):
        a = mix(.99, -.51, t) + (u-.5)*.26
        z = mix(1.675, waist+.009, t)
        q = body(pi-a if rear else a, z, .012 if rear else .023)
        q[1] += (-1 if rear else 1)*.008*ease((1.463-z)/.08)
        return q

    for rear in (False, True):
        g.grid(lambda u, t: strap(u, t, rear), 7, 38, 7, reverse=rear)
        for i in (0, 1):
            piping(g, lambda t: strap(i, t, rear), .0018, 14, steps=38)

    def bridge(u, t):
        q = mix(strap(u, 0), strap(u, 0, True), t)
        q[2] += .031*sin(pi*t)
        return q
    g.grid(bridge, 8, 16, 7)
    for t in (.478, .554):
        piping(g, lambda u: strap(u, t)-[0, .003, 0], .003, 4, steps=8)
    for u in (0, 1):
        piping(g, lambda t: strap(u, .478+.076*t)-[0, .003, 0], .003, 4, steps=8)

    def belt(u, t):
        return body(tau*u, waist+.026-.052*t, .019)
    g.grid(belt, 80, 6, 7)
    for t in (0, 1):
        piping(g, lambda u: belt(u, t), .0019, 14, steps=80)
    for s in (-1, 1):
        g.grid(lambda u, t: body(s*.36+.085*u, waist+.028-.056*t, .022), 5, 6, 14)
    p = belt(0, .5) - [0, .006, 0]
    block(g, p, 0, (.063, .012, .049), 4)
    block(g, p-[0, .006, 0], 0, (.052, .005, .038), 7)
    block(g, p-[.013, .009, 0], 0, (.034, .004, .004), 4)


def dispatch_case(g, body):
    # Shape the pouch around the front of the hip to clear the hand in idle.
    def case(u, t, pad=0):
        return body(.45+.74*u-(.145+.12*u)*t, 1.334-.145*t+.005*abs(2*u-1)**6,
                    .031+.008*sin(pi*u)+pad)
    g.grid(lambda u, t: case(u, t, .017), 18, 14, 7)
    for side in (0, 1):
        g.grid(lambda u, t: case(side, t, -.025+.042*u), 5, 14, 14)
        g.grid(lambda u, t: case(u, side, -.025+.042*t), 18, 4, 14)
        piping(g, lambda t: case(side, t, .017), .002, 14, steps=14)
    g.grid(lambda u, t: case(u, (.30+.12*sin(pi*u))*t, .021), 18, 5, 3)
    piping(g, lambda u: case(u, .30+.12*sin(pi*u), .021), .002, 14, steps=18)
    g.grid(lambda u, t: case(.425+.15*u, .26+.36*t, .023), 5, 7, 14)
    for t in (.408, .556):
        piping(g, lambda u: case(.405+.19*u, t, .026), .002, 4, steps=8)
    for u in (.405, .595):
        piping(g, lambda t: case(u, .408+.148*t, .026), .002, 4, steps=8)
    brass(g, case(.5, .482, .026), .009)


def tailoring(g, body, end, dress, bag):
    waist = 1.339 if dress else 1.318
    piping(g, lambda t: body(0, mix(1.67, end(0), t), .002), .0022, 9, steps=42)
    for z in [1.636, 1.568, 1.5, 1.432, 1.376]:
        brass(g, body(0, z, .006), .010)
    for s in (-1, 1):
        piping(g, lambda t: body(s*(1.02-.22*t), mix(1.615, waist, t), .0018), .0015, 9)
        if not dress:
            def hip(u, t, pad):
                a = s*(.37+.65*u)
                return body(a, mix(1.277, end(a)+.016, t), pad)
            pocket(g, hip, True)
    if bag:
        dispatch_case(g, body)
    edge = len(g.p)
    for s in (-1, 1):
        def breast(u, t, pad):
            return body(s*(.29+.58*u), 1.545-.086*t+.008*t*abs(2*u-1)**6, pad)
        pocket(g, breast)
    g.grid(lambda u, t: body(.225+.59*u, 1.58-.023*t, .008), 16, 4, 15)
    collar(g)
    harness(g, body, waist)
    fit_waist(g, 1.318, .022)
    sleeves(g, trim)
    return edge


def tunic(bag):
    g = Garment()
    edge = jacket(g, False, lambda *args: tailoring(*args, bag), hem_lift=-.006 if bag else -.052)
    if bag:
        obj = save(g, prefix+"Jacket", fabric)
        bind_coattail(obj, g, edge, prefix+"Skirt")
    else:
        # The service tunic only needs to clear fitted breeches, not a skirt.
        for p in g.p[:edge]:
            gather = ease((1.29-p[2])/.175)
            p[0] *= 1-.137*gather
            p[1] = .01+(p[1]-.01)*(1-.106*gather)
        save(g, prefix+"Tunic", fabric)


def guide(a, z, western=False, pad=0):
    q = skirt_guide(a, z, False, pad)
    loose = ease((1.097-z)/.5)
    hip = np.exp(-(((z-1.055)/.19)**2))*ease((1.26-z)/.08)
    q[0] += (.011*hip-.016*loose+.12*max(0, .65-z))*sin(a)
    q[1] += (.027*loose+.012*hip)*cos(a)
    return q


def riding_skirt():
    g = Garment()
    hem = .733
    # Eight actual folded gores. Two front folds reveal buff inset cloth.
    for j in range(8):
        center = (j+.5)*pi/4
        def fold(u, t):
            z = mix(1.31, hem-.014*(1-cos(center)), t)
            open_out = ease((1.191-z)/.57)
            w = .021+.126*open_out
            depth = .016*ease(t/.34)
            levels = [(-pi/8, 0), (-w, depth), (-w-.033, -.004), (0, -.007),
                      (w+.033, -.004), (w, depth), (pi/8, 0)]
            angle, pad = (np.interp(u, range(7), series) for series in zip(*levels))
            a = center+angle
            z = mix(1.31, hem-.014*(1-cos(a)), t)
            return guide(a, z, pad=pad)
        for start, stop, cols in [(0, 1, 6), (1, 2, 2), (2, 4, 6), (4, 5, 2), (5, 6, 6)]:
            tile = 10 if j in (0, 7) and start == 2 else 2
            g.grid(lambda u, t: fold(mix(start, stop, u), t), cols, 26, tile, "skirt")
            piping(g, lambda u: fold(mix(start, stop, u), 1), .0018, 9, "skirt", cols)
            if start in (0, 5):
                piping(g, lambda t: fold(1 if start == 0 else 5, t), .00145, 9, "skirt", 26)
    fit_waist(g, 1.318, .022)
    obj = save(g, prefix+"Skirt", fabric)
    bind_skirt(obj, list(range(len(g.p))), False, guide, hem_z=hem-.032, top_z=1.21)


def field_coat():
    g = Garment()
    edge = jacket(g, True, lambda *args: tailoring(*args, False))
    for p in g.p[:edge]:
        if p[2] < 1.329:
            p[2] = mix(1.32, 1.329, (p[2]-1.302)/.027)
            p[:2] *= .97
    first = len(g.p)
    hem = .481

    def panel(a, z, pad=0):
        return guide(a, z, pad=pad+.008*cos(10*a)*ease((1.11-z)/.53))

    for j in range(10):
        def gore(u, t):
            a = (j+u)*tau/10
            return panel(a, mix(1.331, hem-.018*(1-cos(a)), t))
        g.grid(gore, 12, 40, 0, "skirt")
        piping(g, lambda u: gore(u, 1), .002, 9, "skirt", 12)
        piping(g, lambda t: gore(0, t), .00125, 9, "skirt", 40)
    piping(g, lambda t: panel(0, mix(1.33, hem, t), .003), .002, 9, "skirt", 48)
    for z in np.arange(1.266, .73, -.081):
        brass(g, panel(0, z, .007), .0105, "skirt")
    for s in (-1, 1):
        pocket(g, lambda u, t, pad: panel(s*(.55+.57*u), 1.21-.135*t, pad), True, "skirt")
    fit_waist(g, 1.318, .022, loose=range(first))
    obj = save(g, prefix+"Coat", fabric)
    bind_skirt(obj, list(range(first, len(g.p))), True, guide, hem_z=hem-.04, top_z=1.21)


def service_cap():
    # Follow the ArmyCommand visor silhouette, with an independent fitted crown
    # and brown leather peak. The eagle is a relief, not a printed roundel.
    g = Garment()

    def ring(a, z, x, y):
        return A([x*sin(a), .024-y*cos(a), z])

    def top(a, t):
        steps = [0, .11, .31, .56, .83, 1]
        x = np.interp(t, steps, [.0001, .078, .135, .143, .14, .113])
        depth = np.interp(t, steps, [.0001, .09, .15, .159, .157, .132])
        z = np.interp(t, steps, [2.012, 2.011, 2.006, 1.995, 1.969, 1.948])
        return ring(a, z+.014*cos(a)*sin(pi*t), x, depth) - [0, .014*sin(pi*t), 0]
    g.grid(lambda u, t: top(tau*u, t), 80, 20, 0)
    piping(g, lambda u: top(tau*u, .39), .00165, 2, steps=80)
    g.grid(lambda u, t: ring(tau*u, 1.951-.05*t, .114, .133), 80, 5, 2)

    def peak(a, t):
        shade = max(0, cos(a))
        return ring(a, 1.912-.029*shade*t, .108+.009*t, .125+(.011+.047*shade)*t)
    g.grid(lambda u, t: peak(pi*(u-.5), t), 56, 10, 14)
    piping(g, lambda u: peak(pi*(u-.5), 1), .0027, 13, steps=56)
    g.grid(lambda u, t: ring(pi*(u-.5), 1.927-.012*t, .116, .136), 56, 3, 3)
    for s in (-1, 1):
        brass(g, A([s*.118, .018, 1.921]), .008)
    badge = len(g.p)
    for s in (-1, 1):
        for j in range(5):
            def feather(u, t):
                span = .038-.004*j
                height = .019-.007*j
                x = .005+span*t
                z = 1.966+height*t+.006*sin(pi*t)+(.004-.003*t**5)*(2*u-1)
                return A([s*x, -.153+.006*t**2-.002*sin(pi*u), z])
            g.grid(feather, 4, 9, 4)
        piping(g, lambda t: A([s*(.002+.014*t), -.155, 1.96-.013*t]), .0023, 4, steps=6)
    for j in (-1, 0, 1):
        piping(g, lambda t: A([j*.008*t, -.153, 1.956-.016*t]), .0026, 4, steps=6)
    g.gem(A([0, -.153, 1.967]), A([.011, .006, .017]), 4)
    g.gem(A([-.003, -.153, 1.984]), A([.007, .005, .007]), 4)
    g.gem(A([-.009, -.153, 1.984]), A([.006, .004, .0026]), 4)
    for j in (-1, 0, 1):
        piping(g, lambda t: A([j*.004, -.159, 1.972-.012*t]), .0009, 1, steps=5)
    # Mount the relief against the sloped front, including the lower tail feathers.
    # Sample the same horizontal rings as the crown. Retain the device's local depth.
    profile = A([top(0, t) for t in np.linspace(1, .5, 11)])
    for p in g.p[badge:]:
        p[2] += .014
        p[1] += .150 + np.interp(p[2], profile[:, 2], profile[:, 1])
    g.weights = [{"Head": 1.0} for p in g.p]
    save(g, prefix+"Cap", fabric)


def campaign_hat():
    g = Garment()

    def ring(a, z, x, y):
        return A([x*sin(a), .024-y*cos(a), z])

    def brim(a, t):
        return ring(a, 1.902-.019*t+.017*sin(a)**4*t*t, .105+.088*t, .119+.087*t)
    g.grid(lambda u, t: brim(tau*u, t), 88, 10, 0)
    piping(g, lambda u: brim(tau*u, 1), .0025, 9, steps=88)

    def crown(a, t):
        # Four pinches towards the peak of the felt crown.
        dent = (.02+.024*sin(2*a)**2)*ease((t-.25)/.71)
        shrink = 1-.999*ease((t-.822)/.178)
        return ring(a, 1.899+.128*t-.013*sin(2*a)**2*t*t*shrink,
                    (.115-dent)*shrink, (.133-dent)*shrink)
    g.grid(lambda u, t: crown(tau*u, 1-t), 88, 24, 0)
    g.grid(lambda u, t: ring(tau*u, 1.927-.024*t, .116, .134), 88, 5, 7)
    for s in (-1, 1):
        piping(g, lambda u: ring(tau*u, 1.91+s*.002*cos(42*tau*u), .118, .136),
               .0023, 1 if s < 0 else 4, steps=216)
        piping(g, lambda u: ring(s*.23*u, 1.91-.008*sin(.82*pi*u), .119, .14), .0038, 4)
        brass(g, ring(s*.23, 1.905, .119, .14), .007)
    g.weights = [{"Head": 1.0} for p in g.p]
    save(g, prefix+"Hat", fabric)


def side_tail():
    h = swept_hair()
    for p in h.vertices:
        p[0] -= .098*ease((1.885-p[2])/.13)*ease((p[1]-.085)/.094)
    for j in range(14):
        a = tau*j/14
        x, y = sin(a), cos(a)
        h.lock([
            (-.084+.022*x, .162+.02*y, 1.795, .015),
            (-.12+.025*x, .192+.02*y, 1.756, .017),
            (-.155+.047*x, .224+.03*y, 1.69, .026),
            (-.183+.06*x, .261+.042*y, 1.601, .029),
            (-.177+.064*x, .289+.042*y, 1.489, .032),
            (-.207+.063*x, .284+.04*y, 1.406+.018*sin(4*a), .021),
            (-.251+.053*x, .25+.04*y, 1.39+.038*sin(4*a), .0005),
        ], (x, y, 0), .53)
    for s in (-1, 1):
        h.lock([
            (s*.084, -.032, 1.858, .012),
            (s*.091, -.06, 1.794, .014),
            (s*.088, -.048, 1.735, .013),
            (s*.109, -.035, 1.707, .007),
            (s*.119, -.049, 1.732, .0003),
        ], (s*.4, -1, 0), .39)
        h.lock([
            (-.131, .174, 1.766, .009),
            (-.15+s*.018, .177+s*.032, 1.781, .021),
            (-.164+s*.036, .177+s*.063, 1.787, .032),
            (-.15+s*.019, .191+s*.037, 1.768, .023),
            (-.13, .18, 1.764, .009),
        ], (-1, .4, 0), .42, True)
        h.lock([
            (-.133, .175, 1.764, .01),
            (-.162, .169+s*.018, 1.725, .016),
            (-.18, .164+s*.037, 1.709, .016),
            (-.198, .181+s*.044, 1.664+.018*s, .015),
        ], (-1, -.5, 0), .21, True)
    h.lock([(-.139, .171, z, r) for z, r in [(1.79, .002), (1.777, .021), (1.755, .02), (1.746, .003)]],
           (-1, 0, 0), .92, True)
    hair.bind(h.finish(prefix+"Hair", ASSETS/(prefix+"HairColor.png")))


if __name__ == "__main__":
    for name in ("ForeheadBob", "ShionaLongHair"):
        if name in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    tunic(False)
    riding_skirt()
    tunic(True)
    field_coat()
    service_cap()
    campaign_hat()
    side_tail()
    lace_boots(prefix+"LaceBoots", fabric, extra_height=.121, heel=.016)
    inset_tiles(prefix, (6, 12, 15))
    for key in ("Tunic", "Coat", "Hat"):
        bpy.data.objects[prefix+key].hide_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(Path.cwd()/"ArtSource/AnimeFemale/USGeneral.blend"), compress=True)
