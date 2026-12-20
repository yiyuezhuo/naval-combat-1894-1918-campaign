"""Fit the tall boot lasts in UMA bind space and match the ankle skinning to the leg."""
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform


def fit_boot_shafts(boot, body, *, scanned=False):
    mesh = body.data
    mesh.calc_loop_triangles()
    vertices = mesh.vertices
    coords = [v.co.copy() for v in vertices]
    triangles = [tuple(t.vertices) for t in mesh.loop_triangles
                 if all(coords[i].z < .50 for i in t.vertices)]
    tree = BVHTree.FromPolygons(coords, triangles, all_triangles=True)
    axes = (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))

    # Shaft centres measured on the scan and on the horizontal lace-boot last.
    # The folded top of Elaina's cuff extends beyond the last at the same centre.
    levels = [.08, .12, .15, .18, .22, .27, .33]
    if scanned:
        last_x = [.215, .211, .209, .205, .202, .201, .201]
        last_y = [.043, .052, .044, .043, .042, .042, .042]
    else:
        last_x = [.215, .213, .210, .208, .204, .199, .199]
        last_y = [.045, .041, .039, .038, .037, .036, .036]
    leg_x = [.215, .208, .205, .204, .201, .199, .195]
    leg_y = [.045, .054, .060, .063, .065, .066, .068]
    groups = {g.name: g for g in boot.vertex_groups}

    for v in boot.data.vertices:
        x, y, z = v.co
        if z <= levels[0]:
            continue
        side = 1 if x > 0 else -1
        cx = np.interp(z, levels, last_x)
        cy = np.interp(z, levels, last_y)
        # Keep the sole and heel. The modest extra shaft width clears the calf
        # and the England uniform's separate stockings as both follow leg DNA.
        t = min(1., (z - levels[0]) / .075)
        blend = t*t*(3-2*t)
        width = 1 + .10*blend
        v.co.x = side * (np.interp(z, levels, leg_x) + (abs(x) - cx)*width)
        v.co.y = np.interp(z, levels, leg_y) + (y - cy)*width

        hit, _, face, _ = tree.find_nearest(v.co)
        ids = triangles[face]
        if any(side * coords[i].x <= 0 for i in ids):
            raise ValueError(f"Wrong leg at {boot.name} vertex {v.index}")
        shares = barycentric_transform(hit, *(coords[i] for i in ids), *axes)
        weights = {}
        for g in list(v.groups):
            group = boot.vertex_groups[g.group]
            weights[group.name] = g.weight*(1-blend)
        for i, share in zip(ids, shares):
            for g in vertices[i].groups:
                name = body.vertex_groups[g.group].name
                weights[name] = weights.get(name, 0.) + max(share, 0.)*g.weight*blend
        total = sum(w for w in weights.values() if w > 1e-6)
        for name, w in weights.items():
            if w > 1e-6:
                if name not in groups:
                    groups[name] = boot.vertex_groups.new(name=name)
                groups[name].add([v.index], w/total, 'REPLACE')
            elif name in groups:
                groups[name].remove([v.index])
    boot.data.update()
