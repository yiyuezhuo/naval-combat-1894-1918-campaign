"""Fit the supplied Chinese Navy wearables to the neutral UMA3 bodies."""

from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_japan import (PARTS, author_args, author_outfit, bind_point, fit_bottom,
                              fit_sections, fit_uniform, side_name, smooth_uv_normals)
from author_rose_dress import ROOT, smooth, source_components

OUTPUT = ROOT / '.artifacts/wardrobe/NavyChina'


def fit_jacket(source, faces, body, male):
    # Register the longer jacket and its slightly downward-sloping sleeves
    # to the fitting routine's collar, waist, elbow and cuff landmarks.
    registered = []
    for x, y, z in source:
        width = abs(x)
        height = np.interp(z, [-.275, -.128, -.021, .055, .124, .161, .199, .233, .271],
                           [-.243, -.133, -.061, .018, .093, .127, .172, .208, .241])
        torso = Vector((x*.947, y*.916 + .003, height))
        arm_z = z - np.interp(width, [.12, .21, .33, .477], [.040, .033, .022, .015])
        arm_y = y + np.interp(width, [.12, .24, .477], [.002, .014, .020])
        sleeve = Vector((x*.987, arm_y, arm_z))
        alpha = smooth((width-.113)/.076) * smooth((z-.050)/.061)
        registered.append(torso.lerp(sleeve, alpha))
    points, sleeves = fit_uniform(registered, faces, body, male)
    for point, arm in zip(points, sleeves):
        x, y, z = point
        front = 1-smooth((y+.060)/.107)
        chest = smooth((z-1.367)/.099) * (1-smooth((z-1.54)/.113))
        chest *= (1-smooth((abs(x)-.116)/.078)) * (1-arm)
        point.y -= (.014 if male else .026) * front * chest
    return points, sleeves


def fit_trousers(source, faces, body, male):
    registered = []
    for x,y,z in source:
        # Preserve the pleated thigh and bring the narrower lower tubes onto
        # the calf and ankle before fitting them inside the boot shaft.
        leg = smooth((.23-z)/.14)
        baseline = np.interp(z, [-.476,-.26,-.06,.2], [.050,.048,.020,.000])
        target = np.interp(z, [-.476,-.26,-.06,.2], [.049,.027,.011,-.007])
        registered.append(Vector((x*(1-.076*leg), y+(target-baseline)*leg, z)))
    return fit_bottom(registered, faces, body, male)


def cap_transform(body):
    head = body.xyz[(body.xyz[:, 2] > 1.84) & (body.xyz[:, 2] < 1.94)]
    x_scale = (np.max(np.abs(head[:,0])) + .017) / .403
    y_min, y_max = head[:,1].min(), head[:,1].max()
    y_scale = (y_max - y_min + .040) / .804
    base = body.xyz[:,2].max() - .089
    # The source is a round cap with a straight band. Its tall original
    # crown clears low-volume hair without suppressing the Hair slot.
    return np.diag([x_scale, y_scale, .301]), np.array([0., (y_min+y_max)*.5, base+.207*.301])


def fit_cap(source, _faces, body, _male):
    matrix, center = cap_transform(body)
    return [Vector(p) for p in np.array(source) @ matrix.T + center], None


def cap_normals(_source, _indices, normals, body):
    matrix, _ = cap_transform(body)
    normals = np.array(normals) @ np.linalg.inv(matrix)
    return normals / np.linalg.norm(normals, axis=1)[:,None]


def shaft_center(body, sign, height):
    side = 'Left' if sign > 0 else 'Right'
    ankle, knee = (body.bones[side+n] for n in ('Foot','Leg'))
    leg = ankle.lerp(knee, np.clip((height-ankle.z)/(knee.z-ankle.z), 0., 1.))
    depth = np.interp(height, [.10,.18,.29,.44], [.061,.058,.051,.043])
    return Vector((leg.x, depth, height))


def fit_boots(source, faces, body, _male):
    feet = {}
    for sign in (-1, 1):
        side = 'Left' if sign > 0 else 'Right'
        ankle, toe = (body.bones[side+n] for n in ('Foot','ToeBase'))
        skin = body.xyz[(sign*body.xyz[:,0] > .13) & (body.xyz[:,2] < .125)]
        feet[sign] = (ankle, toe, skin[:,1].min()-.014, skin[:,1].max()+.013)
    points = []
    for x,y,z in source:
        sign = 1 if x >= 0 else -1
        ankle, toe, front, heel = feet[sign]
        height = np.interp(z, [-.477,-.380,-.311,-.240,-.126,.078,.477],
                           [-.006,.025,.056,.101,.154,.251,.427])
        foot_y = np.interp(y, [-.389,-.099,.128,.392], [front,toe.y-.015,ankle.y+.002,heel])
        foot_x = np.interp(y, [-.389,-.161,.13,.392],
                           [toe.x+sign*.006,toe.x-sign*.008,ankle.x,ankle.x-sign*.005])
        original_x = np.interp(y, [-.389,-.161,.17,.392], [.249,.245,.221,.217])
        foot_width = np.interp(y, [-.389,-.27,-.10,.19,.392], [.46,.45,.426,.393,.349])
        vamp = smooth((z+.463)/.082) * (1-smooth((z+.300)/.089))
        vamp *= 1-smooth((y+.066)/.168)
        height += .020 * vamp
        foot = Vector((foot_x+(x-sign*original_x)*foot_width,foot_y,height))
        shaft_origin = shaft_center(body, sign, height)
        shaft_y = np.interp(z, [-.289,-.171,-.002,.25,.477], [.150,.170,.183,.163,.139])
        shaft_width = np.interp(z, [-.245,-.088,.17,.477], [.37,.42,.51,.58])
        shaft = shaft_origin + Vector(((x-sign*.227)*shaft_width, (y-shaft_y)*.46, 0.))
        points.append(foot.lerp(shaft, smooth((z+.296)/.122)))

    for sign in (-1,1):
        region = [f for f in faces if all(sign*source[i].x > 0 for i in f)]
        leg_faces = [f for f in body.faces if all(sign*body.points[i].x>.05 for i in f)]
        skin = BVHTree.FromPolygons(body.points, leg_faces, all_triangles=True)
        points = fit_sections(points, region, skin, np.linspace(.090,.426,46),
                              lambda z: shaft_center(body, sign, z),
                              lambda z: .015+.020*smooth((z-.11)/.15),
                              lambda i,p: smooth((p.z-.082)/.084) if sign*source[i].x>0 else 0.)
    return points, None


def fit_boot_over_trousers(boots, trousers, body):
    boots.data.calc_loop_triangles()
    trousers.data.calc_loop_triangles()
    points = [v.co.copy() for v in boots.data.vertices]
    cloth = [v.co.copy() for v in trousers.data.vertices]
    for sign in (-1,1):
        shell = [tuple(t.vertices) for t in boots.data.loop_triangles
                 if all(sign * points[i].x > 0 for i in t.vertices)]
        layer = [tuple(t.vertices) for t in trousers.data.loop_triangles
                 if all(sign * cloth[i].x > 0 and cloth[i].z < .46 for i in t.vertices)]
        pants = BVHTree.FromPolygons(cloth, layer, all_triangles=True)
        points = fit_sections(points, shell, pants, np.linspace(.093,.429,43),
                              lambda z: shaft_center(body, sign, z), lambda z: .012,
                              lambda i,p: smooth((p.z-.083)/.034) if sign*p.x>0 else 0.,
                              inward_limit=0.)
    for vertex, point in zip(boots.data.vertices, points):
        vertex.co = point
    boots.data.update()
    smooth_uv_normals(boots.data)


def bind_china(part, position, source, body, allowed, arm_blend):
    if part != 'Shoes' and (part != 'Bottom' or position.z >= .46):
        return bind_point(part, position, source, body, allowed, arm_blend)
    # Both lower trouser legs and boot shafts use the same ankle transition
    # to keep their overlap intact during steps and foot bends.
    side = side_name(source.x)
    leg = smooth((position.z-.086)/.141)
    toe = (1-leg) * smooth((body.bones[side+'ToeBase'].y-position.y+.020)/.070)
    return [(side+'Leg', leg), (side+'Foot', 1-leg-toe), (side+'ToeBase', toe)]


def settle_placket(jacket, reference):
    mesh, source_mesh = jacket.data, reference.data
    mesh.calc_loop_triangles()
    source_mesh.calc_loop_triangles()
    source = [reference.matrix_world @ v.co for v in source_mesh.vertices]
    faces = [tuple(t.vertices) for t in source_mesh.loop_triangles]
    parts = sorted(source_components(source, faces), key=len, reverse=True)
    shell = set(parts[0])
    shell_faces = [tuple(t.vertices) for t in source_mesh.loop_triangles
                   if t.vertices[0] in shell and t.normal.y < -.04]
    lining_direction = np.zeros(len(source))
    lining_area = np.zeros(len(source))
    for triangle in source_mesh.loop_triangles:
        for i in triangle.vertices:
            lining_direction[i] += triangle.area * triangle.normal.y
            lining_area[i] += triangle.area
    lining_direction /= np.maximum(lining_area,1e-8)
    points = [v.co.copy() for v in mesh.vertices]
    original = BVHTree.FromPolygons(source, shell_faces, all_triangles=True)
    fitted = BVHTree.FromPolygons(points, shell_faces, all_triangles=True)
    widths = np.linspace(-.148, .148, 35)
    heights = np.linspace(1.106, 1.731, 61)
    forward = Vector((0,1,0))

    def front(tree, x, z):
        return tree.ray_cast(Vector((x,-.5,z)), forward, .72)[0]

    depth = np.zeros((len(heights),len(widths)))
    for row, z in enumerate(heights):
        center = front(fitted,0.,z)
        for col, x in enumerate(widths):
            hit = front(fitted,x,z)
            depth[row,col] = hit.y if hit is not None else (center.y if center is not None else -.07)
    for _ in range(3):
        pad = np.pad(depth, 1, mode='edge')
        depth = (4*depth + pad[:-2,1:-1] + pad[2:,1:-1] + pad[1:-1,:-2] + pad[1:-1,2:])/8

    def depth_at(x,z):
        row = np.clip(np.searchsorted(heights,z)-1,0,len(heights)-2)
        blend = np.clip((z-heights[row])/(heights[row+1]-heights[row]),0.,1.)
        value = (1-blend)*depth[row] + blend*depth[row+1]
        return float(np.interp(x,widths,value))

    influence = np.zeros(len(points))
    for i in shell:
        x,y,z = points[i]
        before = source[i]
        weight = (1-smooth((abs(x)-.068)/.068)) * (1-smooth((before.y+.062)/.037))
        weight *= smooth((z-1.105)/.015) * (1-smooth((z-1.668)/.053))
        sample = front(original,before.x,before.z)
        if weight <= 0 or sample is None:
            continue
        thickness = max(-.002,min(.018,before.y-sample.y))
        thickness += .021 * smooth((lining_direction[i]-.14)/.53)
        mesh.vertices[i].co.y = (1-weight)*y + weight*(depth_at(x,z) + thickness)
        influence[i] = weight

    points = [v.co.copy() for v in mesh.vertices]
    fitted = BVHTree.FromPolygons(points, shell_faces, all_triangles=True)
    for ids in parts[1:]:
        pivot = sum((source[i] for i in ids),Vector()) / len(ids)
        center = sum((points[i] for i in ids),Vector()) / len(ids)
        attach = front(fitted, center.x, center.z)
        if attach is None:
            continue
        scale = 1.14
        center.y = attach.y - .004
        _, _, face, _ = fitted.find_nearest(center)
        anchor = min(shell_faces[face],key=lambda i:(points[i]-center).length_squared)
        weights = [(g.group,g.weight) for g in mesh.vertices[anchor].groups if g.weight > 0]
        for group in jacket.vertex_groups:
            group.remove(ids)
        for group, weight in weights:
            jacket.vertex_groups[group].add(ids,weight,'REPLACE')
        for i in ids:
            mesh.vertices[i].co = center + (source[i]-pivot)*scale

    mesh.update()
    smooth_uv_normals(mesh)
    normals = [v.normal.copy() for v in mesh.vertices]
    for i in shell:
        if influence[i] <= 0:
            continue
        x, _, z = mesh.vertices[i].co
        dx = (depth_at(x+.003,z)-depth_at(x-.003,z))/.006
        dz = (depth_at(x,z+.006)-depth_at(x,z-.006))/.012
        normal = Vector((dx,-1.,dz)).normalized()
        if lining_direction[i] > .56:
            normal.negate()
        normals[i] = normals[i].lerp(normal,float(influence[i])).normalized()
    mesh.normals_split_custom_set_from_vertices(normals)


def finish_fit(sex, body):
    obj = bpy.data.objects
    settle_placket(obj[sex+' Uniform'],obj['Source Uniform'])
    fit_boot_over_trousers(obj[sex+' Shoes'],obj[sex+' Bottom'],body)


if __name__ == '__main__':
    files = {part: f"Navy_{'Pants' if part == 'Bottom' else part}_China.glb" for part in PARTS}
    fitters = dict(zip(PARTS,(fit_jacket,fit_trousers,fit_cap,fit_boots)))
    author_outfit(author_args(OUTPUT,'Chinese_Navy_UMA3.blend',__doc__), files, fitters,
                  bind_china, cap_normals, finish_fit)
