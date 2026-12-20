"""Refit the saved dress skirt on the neutral UMA3 body."""

import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_rose_dress import smooth, source_components
from author_white_wolf_dog import OBJECT, sleeve_factors


def front_parts(source, faces):
    # The white front panel is the only component reaching below this GLB's
    # black hem. Its UV seams are coincident in source space.
    parts = list(source_components(source, faces))
    panel = next(ids for ids in parts if min(source[i].z for i in ids) < -.31)
    bow = next(ids for ids in parts if min(source[i].z for i in ids) > -.03
               and min(source[i].y for i in ids) < -.15)
    return set(panel), bow


def restore_panel_profile(points, source, panel):
    for i in panel:
        original = source[i]
        point = points[i]
        # Remove the slight slope of the original panel's centerline before
        # transferring its depth. This keeps the folds on a near-vertical
        # drape instead of conforming the panel to individual body sections.
        source_depth = np.interp(original.z, [-.30, -.09, .04, .093],
                                 [-.142, -.143, -.138, -.128])
        depth = np.interp(point.z, [.15, 1.20], [-.122, -.112])
        depth += (original.y - source_depth) * 2.70
        attachment = smooth((original.z - .066) / .027)
        point.y = depth * (1 - attachment) + point.y * attachment


def settle_bow_tails(points, source, faces, panel, bow):
    cloth = BVHTree.FromPolygons(points, [f for f in faces if f[0] in panel],
                                all_triangles=True)
    for i in bow:
        p = points[i]
        strength = smooth((.079 - source[i].z) / .069)
        if strength == 0.:
            continue
        surface = cloth.ray_cast(Vector((p.x, -.5, p.z)), Vector((0., 1., 0.)), .5)[0]
        shift = .052 * strength
        if surface is not None:
            shift = min(shift, max(0., surface.y - .009 - p.y))
        p.y += shift


def attach_bow_knot(dress, points, source, faces, panel, bow):
    panel_faces = [f for f in faces if f[0] in panel]
    cloth = BVHTree.FromPolygons(points, panel_faces, all_triangles=True)
    # Match the rear of the knot to the skirt under the waistband. The full
    # knot moves together so the front folds and loops keep their thickness.
    gaps = []
    for i in bow:
        p = points[i]
        if source[i].z > .087 and abs(p.x) < .023:
            hit = cloth.ray_cast(Vector((p.x, -.5, p.z)), Vector((0., 1., 0.)), .5)[0]
            if hit is not None:
                gaps.append(hit.y - p.y)
    if not gaps:
        raise ValueError('The bow knot does not overlap the front skirt in projection')
    # Let the back of the knot tuck slightly into the skirt to hide the seam.
    shift = max(0., float(np.percentile(gaps, 23)) + .005)

    mesh = dress.data
    weights = [{g.group: g.weight for g in vertex.groups} for vertex in mesh.vertices]
    groups = {group.index: group for group in dress.vertex_groups}
    basis = [Vector((1., 0., 0.)), Vector((0., 1., 0.)), Vector((0., 0., 1.))]
    for i in bow:
        p = points[i]
        factor = smooth((source[i].z - .035) / .052)
        p.y += factor * shift
        if factor < .0001:
            continue
        # The root should move with the same fabric it is sewn to. Blend
        # into the existing ribbon weights below it so the ends can swing.
        hit, _, face_index, _ = cloth.find_nearest(p)
        face = panel_faces[face_index]
        factors = barycentric_transform(hit, *(points[j] for j in face), *basis)
        blend = {k: w * (1. - factor) for k, w in weights[i].items()}
        for j, amount in zip(face, factors):
            for k, w in weights[j].items():
                blend[k] = blend.get(k, 0.) + w * max(0., amount) * factor
        ranked = sorted((k for k in blend if blend[k] > 1e-7), key=blend.get, reverse=True)[:4]
        total = sum(blend[k] for k in ranked)
        for k in weights[i].keys() - set(ranked):
            groups[k].remove([i])
        for k in ranked:
            groups[k].add([i], blend[k] / total, 'REPLACE')


def refit_skirt(dress, body):
    mesh = dress.data
    mesh.calc_loop_triangles()
    points = [v.co.copy() for v in mesh.vertices]
    source = [item.vector.copy() for item in mesh.attributes['source_position'].data]
    faces = [tuple(tri.vertices) for tri in mesh.loop_triangles]
    parts = sorted(source_components(source, faces), key=len, reverse=True)
    shell = set(parts[0])
    panel, bow = front_parts(source, faces)
    sleeve = sleeve_factors(source, faces, shell)
    skirt = {i for i in shell | panel if source[i].z < .134 and sleeve.get(i, 0.) < .20}
    skirt_faces = [face for face in faces if all(i in skirt for i in face)]

    body_mesh = body.data
    body_mesh.calc_loop_triangles()
    transform = dress.matrix_world.inverted() @ body.matrix_world
    skin = BVHTree.FromPolygons([transform @ v.co for v in body_mesh.vertices],
                               [tuple(tri.vertices) for tri in body_mesh.loop_triangles],
                               all_triangles=True)
    cloth = BVHTree.FromPolygons(points, skirt_faces, all_triangles=True)
    heights = np.linspace(.87, 1.32, 46)
    steps = 128
    angles = np.arange(steps) * 2 * np.pi / steps
    shifts = np.zeros((len(heights), steps))
    valid = np.zeros_like(shifts)
    for row, height in enumerate(heights):
        center = Vector((0., .039, height))
        for col, angle in enumerate(angles):
            direction = Vector((np.cos(angle), np.sin(angle), 0.))
            origin = center + direction * .58
            outer = cloth.ray_cast(origin, -direction, .58)[0]
            inner = skin.ray_cast(origin, -direction, .58)[0]
            if outer is None or inner is None:
                continue
            front = smooth((-direction.y - .21) / .55)
            lower = 1 - smooth((height - .97) / .21)
            # The rear needs more room over the lower underlayer. Ease out to
            # the flared skirt below the hips and allow the front panel to move.
            target = (.014 + .042 * lower if direction.y < 0
                      else .024 + .054 * lower)
            target += .010 * front * lower
            shifts[row, col] = np.clip(target - (outer - inner).dot(direction), -.14, .015)
            valid[row, col] = 1.

    for _ in range(4):
        for values in (shifts, valid):
            values[:] = (.5 * values + .125 * (np.roll(values, 1, axis=0) +
                         np.roll(values, -1, axis=0) + np.roll(values, 1, axis=1) +
                         np.roll(values, -1, axis=1)))
    shifts /= np.maximum(valid, .38)

    def move(i, point):
        x, y, z = point
        radial = Vector((x, y - .039, 0.))
        if radial.length < 1e-6:
            return point
        angle = np.arctan2(radial.y, radial.x) % (2 * np.pi) * steps / (2 * np.pi)
        row = float(np.clip((z - heights[0]) / (heights[1] - heights[0]), 0, len(heights) - 1.00001))
        a, h = int(angle), int(row)
        samples = shifts[h:h+2, a % steps] * (1 - angle + a)
        samples += shifts[h:h+2, (a+1) % steps] * (angle - a)
        displacement = float(samples[0] * (1 - row + h) + samples[1] * (row - h))
        upper = smooth((z - .69) / .28) * (1 - smooth((z - 1.235) / .095))
        # Shorten the excess front/back depth below the hips while keeping
        # the across-body flare and nearly all of the original hem width.
        lower = smooth((z - .16) / .28) * (1 - smooth((z - .78) / .27))
        finish = point + radial.normalized() * min(.009, displacement * upper)
        finish.y = .039 + (finish.y - .039) * (1 - .23 * lower)
        # Ease the inward transition through the front of the outer skirt.
        front_drop = smooth((z - .65) / .25) * (1 - smooth((z - .99) / .16))
        front_drop *= smooth((-.066 - y) / .10) * (1 - smooth((abs(x) - .09) / .14))
        finish.y += .026 * front_drop
        return finish

    fitted = points.copy()
    for i in skirt:
        fitted[i] = move(i, points[i])
    restore_panel_profile(fitted, source, panel)

    # Leave the bow anchored at its knot and reserve space for the folds of
    # the white hanging panel behind the ends of the ribbon.
    for i in bow:
        move_by = (move(i, points[i]) - points[i]) * .33
        panel_clearance = .012 * smooth((.093 - source[i].z) / .095)
        fitted[i] = points[i] + move_by + Vector((0., -panel_clearance, 0.))
    settle_bow_tails(fitted, source, faces, panel, bow)
    attach_bow_knot(dress, fitted, source, faces, panel, bow)

    for i, point in enumerate(fitted):
        mesh.vertices[i].co = point

    # Keep the black slit edge with the adjacent thigh farther down than
    # the waistband. This gives the tighter skirt room during a long step.
    groups = {group.index: group for group in dress.vertex_groups}
    by_name = {group.name: group for group in groups.values()}
    for i in skirt & shell:
        x, y, z = fitted[i]
        side = smooth((abs(x) - .08) / .11)
        front_side = 1 - smooth((y - .044) / .16)
        height = smooth((1.14 - z) / .24) * smooth((z - .53) / .35)
        follow = .65 * side * front_side * height
        if follow < .001:
            continue
        thigh = by_name['LeftUpLeg' if x > 0 else 'RightUpLeg']
        weights = {groups[item.group].index: item.weight * (1 - follow)
                   for item in mesh.vertices[i].groups}
        weights[thigh.index] = weights.get(thigh.index, 0.) + follow
        ranked = sorted(weights, key=weights.get, reverse=True)
        total = sum(weights[index] for index in ranked[:4])
        for index in ranked[:4]:
            groups[index].add([i], weights[index] / total, 'REPLACE')
        for index in ranked[4:]:
            groups[index].remove([i])
    mesh.update()


if __name__ == '__main__':
    panel_only = '--panel-only' in sys.argv
    if panel_only or '--knot-only' in sys.argv:
        dress = bpy.data.objects[OBJECT]
        mesh = dress.data
        mesh.calc_loop_triangles()
        source = [item.vector.copy() for item in mesh.attributes['source_position'].data]
        faces = [tuple(tri.vertices) for tri in mesh.loop_triangles]
        panel, bow = front_parts(source, faces)
        points = [v.co.copy() for v in mesh.vertices]
        if panel_only:
            restore_panel_profile(points, source, panel)
            settle_bow_tails(points, source, faces, panel, bow)
        attach_bow_knot(dress, points, source, faces, panel, bow)
        for i in panel.union(bow) if panel_only else bow:
            mesh.vertices[i].co = points[i]
        mesh.update()
    else:
        refit_skirt(bpy.data.objects[OBJECT], bpy.data.objects['UMA30_Body'])
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath)
