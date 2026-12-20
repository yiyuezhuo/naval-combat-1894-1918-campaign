"""Fit the supplied Japanese Navy wearables to the two neutral UMA3 avatars."""

import argparse
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_high_priest_white import smooth_uv_normals
from author_rose_dress import ROOT, smooth

OUTPUT = ROOT / '.artifacts/wardrobe/NavyJapan'
PARTS = ('Uniform', 'Bottom', 'Hat', 'Shoes')
SEXES = ('Female', 'Male')


def blender_point(point):
    x, up, forward = point
    return Vector((-x, -forward, up))


class NeutralBody:
    def __init__(self, data, binding):
        self.points = [blender_point(p) for p in data['points']]
        self.faces = [tuple(reversed(t)) for t in np.array(data['triangles']).reshape(-1, 3)]
        self.tree = BVHTree.FromPolygons(self.points, self.faces, all_triangles=True)
        bone_names = {b['hash']: b['name'] for b in binding['umaBones']}
        self.bones = {bone_names[h]: blender_point(row['position'])
                      for h, row in zip(binding['boneNameHashes'], data['bones'])
                      if h in bone_names and row is not None}
        self.weights = [[(data['names'][int(index)], weight)
                         for index, weight in np.array(row).reshape(4, 2) if weight > 0]
                        for row in data['weights']]
        self.xyz = np.array(self.points)

    def transferred_weights(self, point, allowed):
        hit, _, face, _ = self.tree.find_nearest(point)
        ids = self.faces[face]
        bary = barycentric_transform(hit, *(self.points[i] for i in ids),
                                     Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
        weights = {}
        for i, factor in zip(ids, bary):
            for name, weight in self.weights[i]:
                if name in allowed:
                    weights[name] = weights.get(name, 0.) + max(0., factor) * weight
        return weights


def fit_sections(points, faces, body_tree, heights, center_at, clearance, influence, inward_limit=.062):
    """Fit cross-sections using horizontal body and outer-cloth surface gaps."""
    shell = BVHTree.FromPolygons(points, faces, all_triangles=True)
    angles = 72
    axes = [Vector((np.cos(a), np.sin(a), 0)) for a in np.linspace(0, 2*np.pi, angles, endpoint=False)]
    offsets = np.zeros((len(heights), angles))
    valid = np.zeros_like(offsets)
    for row, z in enumerate(heights):
        center = center_at(z)
        for col, axis in enumerate(axes):
            start = center + axis * .40
            cloth = shell.ray_cast(start, -axis, .40)[0]
            body = body_tree.ray_cast(start, -axis, .40)[0]
            if cloth is None or body is None:
                continue
            gap = (cloth - body).dot(axis)
            offsets[row, col] = np.clip(clearance(z) - gap, -inward_limit, .064)
            valid[row, col] = 1.
    for _ in range(3):
        offsets = (4*offsets + np.roll(offsets, 1, 0) + np.roll(offsets, -1, 0)
                   + np.roll(offsets, 1, 1) + np.roll(offsets, -1, 1)) / 8
        valid = (4*valid + np.roll(valid, 1, 0) + np.roll(valid, -1, 0)
                 + np.roll(valid, 1, 1) + np.roll(valid, -1, 1)) / 8
    offsets /= np.maximum(valid, .26)
    result = []
    for i, point in enumerate(points):
        scale = influence(i, point)
        if scale <= 0 or not heights[0] <= point.z <= heights[-1]:
            result.append(point)
            continue
        radial = (point - center_at(point.z)).normalized()
        angle = (np.arctan2(radial.y, radial.x) % (2*np.pi)) * angles / (2*np.pi)
        col = int(angle) % angles
        heights_offsets = offsets[:, col] * (1 - angle % 1) + offsets[:, (col + 1) % angles] * (angle % 1)
        result.append(point + radial * (float(np.interp(point.z, heights, heights_offsets)) * scale))
    return result


def side_name(x):
    return 'Left' if x >= 0 else 'Right'


def sleeve_frame(body, side, width):
    shoulder, elbow, wrist = (body.bones[side+n] for n in ('Arm', 'ForeArm', 'Hand'))
    upper, lower = elbow - shoulder, wrist - elbow
    transition = smooth((width - .310) / .045)
    upper_center = shoulder + upper * ((width - .127) / (.331 - .127))
    lower_center = elbow + lower * ((width - .331) / (.471 - .331))
    center = upper_center.lerp(lower_center, transition)
    axis = upper.normalized().lerp(lower.normalized(), transition).normalized()
    sign = 1 if side == 'Left' else -1
    across = Vector((-axis.z * sign, 0., axis.x * sign)).normalized()
    return center, across, across.cross(axis).normalized() * sign


def fit_sleeves(points, faces, source, body, arm_blends):
    widths = np.linspace(.142, .473, 44)
    angles = 48
    factors = [(np.cos(a), np.sin(a)) for a in np.linspace(0, 2*np.pi, angles, endpoint=False)]
    for side in ('Left', 'Right'):
        region = [i for i, p in enumerate(source) if side_name(p.x) == side]
        region_set = set(region)
        sleeve_faces = [f for f in faces if all(i in region_set and arm_blends[i] > .27 for i in f)]
        shell = BVHTree.FromPolygons(points, sleeve_faces, all_triangles=True)
        offsets = np.zeros((len(widths), angles))
        for j, width in enumerate(widths):
            center, up, depth = sleeve_frame(body, side, width)
            for k, (c, s) in enumerate(factors):
                axis = up * float(c) + depth * float(s)
                start = center + axis * .145
                cloth = shell.ray_cast(start, -axis, .168)[0]
                skin = body.tree.ray_cast(start, -axis, .145)[0]
                if cloth is not None and skin is not None:
                    target = .014 - .004*smooth((width-.395)/.075)
                    offsets[j,k] = np.clip(target - (cloth-skin).dot(axis), -.016, .057)
        for _ in range(4):
            offsets = (4*offsets + np.roll(offsets, 1, 0) + np.roll(offsets, -1, 0)
                       + np.roll(offsets, 1, 1) + np.roll(offsets, -1, 1)) / 8
        for i in region:
            width = abs(source[i].x)
            if arm_blends[i] <= .27:
                continue
            center, up, depth = sleeve_frame(body, side, width)
            relative = points[i] - center
            u, v = relative.dot(up), relative.dot(depth)
            angle = (np.arctan2(v, u) % (2*np.pi)) * angles / (2*np.pi)
            k = int(angle)
            column = offsets[:, k] * (1 - angle % 1) + offsets[:, (k+1)%angles] * (angle % 1)
            amount = np.interp(width, widths, column) * smooth((arm_blends[i]-.27)/.65)
            points[i] = points[i] + (up*u + depth*v).normalized() * float(amount)
    return points


def fit_uniform(source, faces, body, male):
    points, arm_blends = [], []
    for x, y, z in source:
        width = abs(x)
        height = np.interp(z, [-.243, -.13, -.065, .015, .086, .121, .169, .205, .241],
                           [1.105, 1.214, 1.305, 1.420, 1.531, 1.615, 1.666, 1.708, 1.755])
        scale_x = np.interp(z, [-.243, -.04, .085, .17, .241],
                            [1.37, 1.17, 1.30, 1.46, 1.26]) + (.12 if male else 0.)
        scale_y = np.interp(z, [-.243, -.05, .085, .17, .241],
                            [1.16, 1.06, 1.13, 1.32, 1.28])
        center_y = np.interp(z, [-.243, -.04, .095, .17, .242], [.035, .020, .015, .033, .050])
        torso = Vector((x * scale_x, y * scale_y + center_y, height))

        side = side_name(x)
        center, across, _ = sleeve_frame(body, side, width)
        source_y = np.interp(width, [.127, .20, .30, .471], [.030, .032, .035, .019])
        source_z = np.interp(width, [.127, .22, .32, .471], [.120, .117, .117, .116])
        cross_scale = np.interp(width, [.138, .22, .34, .471], [1.00, 1.09, 1.15, .77])
        sleeve = center + across * ((z - source_z) * cross_scale)
        sleeve.y += (y - source_y) * cross_scale
        blend = smooth((width - .102) / .090) * smooth((z - .005) / .051)
        points.append(torso.lerp(sleeve, blend))
        arm_blends.append(blend)

    torso_faces = [t for t in faces if max(arm_blends[i] for i in t) < .4]
    torso_tree = BVHTree.FromPolygons(body.points, [f for f in body.faces
        if all(abs(body.points[i].x) < (.233 if male else .192) for i in f)], all_triangles=True)
    def center(z):
        return Vector((0, .039 + .023 * smooth((z-1.47)/.20), z))

    points = fit_sections(points, torso_faces, torso_tree, np.linspace(1.106, 1.754, 65), center,
                          lambda z: .018 + .010 * (1-smooth((z-1.16)/.17)),
                          lambda i, p: (1-arm_blends[i]) ** 2)
    points = fit_sleeves(points, faces, source, body, arm_blends)
    for point in points:
        x, y, z = point
        cap = smooth((abs(x)-.139)/.065) * (1-smooth((abs(x)-.238)/.072))
        cap *= smooth((z-1.48)/.080) * (1-smooth((z-1.637)/.060))
        point.x += np.sign(x) * (.016 if male else .009) * cap
        point.y += (y-.062) * .24 * cap
    return points, arm_blends


def fit_bottom(source, faces, body, _male):
    points = []
    for x, y, z in source:
        height = np.interp(z, [-.476, -.29, -.09, .025, .198, .277, .387, .476],
                           [.099, .333, .570, .694, .981, 1.094, 1.203, 1.301])
        sign = 1 if x >= 0 else -1
        blend = smooth((z - .155) / .114)
        center_x = np.interp(height, [.099, .32, .625, .84, 1.04],
                             [.219, .200, .146, .133, .115])
        center_y = np.interp(height, [.099, .40, .625, .85, 1.04],
                             [.061, .056, .034, .028, .034])
        source_mid_y = np.interp(z, [-.476, -.20, -.03, .18], [.049, .025, .009, -.007])
        radius_scale = np.interp(z, [-.476, -.29, -.08, .145, .23], [.66, .82, .81, 1.13, 1.20])
        leg_x = sign * (center_x + (abs(x) - .093) * radius_scale)
        leg_y = center_y + (y - source_mid_y) * (radius_scale + .04)
        hip_room = smooth((height-.76)/.17) * (1-smooth((height-1.11)/.14))
        front = smooth((.036-y)/.117)
        points.append(Vector(((1-blend)*leg_x + blend*x*1.31,
                              (1-blend)*leg_y + blend*(.032+y*1.18) - .032*front*hip_room, height)))

    for sign in [-1, 1]:
        def center(z):
            x = np.interp(z, [.099, .32, .625, .84, 1.04], [.219, .200, .146, .133, .115])
            y = np.interp(z, [.099, .40, .625, .85, 1.04], [.061, .056, .034, .028, .034])
            return Vector((sign*x, y, z))

        region = [f for f in faces if all(sign*source[i].x > 0 for i in f)]
        leg_faces = [f for f in body.faces if all(sign*body.points[i].x > 0 for i in f)]
        leg_tree = BVHTree.FromPolygons(body.points, leg_faces, all_triangles=True)
        points = fit_sections(points, region, leg_tree, np.linspace(.10, 1.045, 72), center,
                              lambda z: .012 + .009*(1-smooth((z-.45)/.38)),
                              lambda i, p: (1-smooth((p.z-.947)/.099)) if sign*source[i].x > 0 else 0.)

    pelvis_faces = [f for f in faces if min(points[i].z for i in f) > .972]
    points = fit_sections(points, pelvis_faces, body.tree, np.linspace(1.023, 1.302, 39),
                          lambda z: Vector((0, .029, z)), lambda z: .013,
                          lambda i, p: smooth((p.z-1.022)/.091))
    return points, None


def hat_transform(body):
    head = body.xyz[(body.xyz[:, 2] > 1.81) & (body.xyz[:, 2] < 1.94)]
    half_width = np.max(abs(head[:, 0]))
    front = head[:, 1].min()
    back = head[:, 1].max()
    scale_x = (half_width + .010) / .319
    scale_y = (back - front + .024) / .682
    center = (front + back) * .5
    height = float(body.xyz[:, 2].max()) - .070
    transform = np.array(((scale_x, 0., 0.), (0., scale_y, 0.), (0., .075, .287)))
    translation = np.array((0., center - .048*scale_y, height + .167*.287 + .090*.075))
    return transform, translation


def crown_room(point):
    x, y, z = point
    radius = np.hypot(x / .380, (y - .042) / .410)
    crown = smooth((z - (.018 - .31*y)) / .066)
    return .019 * crown * (1 - smooth((radius - .15) / .79))


def fit_hat(source, _faces, body, _male):
    transform, translation = hat_transform(body)
    points = np.array(source) @ transform.T + translation
    # Leave space for hair over the scalp while retaining the band and visor.
    points[:, 2] += [crown_room(point) for point in source]
    return [Vector(p) for p in points], None


def fitted_hat_normals(source, source_vertices, normals, body):
    transform, _ = hat_transform(body)
    directions = np.eye(3) * .0001
    inverses = []
    for point in np.array(source):
        gradient = [(crown_room(point + step) - crown_room(point - step)) / .0002 for step in directions]
        jacobian = transform.copy()
        jacobian[2] += gradient
        inverses.append(np.linalg.inv(jacobian))
    normals = np.einsum('ni,nij->nj', normals, np.array(inverses)[source_vertices])
    return normals / np.linalg.norm(normals, axis=1)[:, None]


def fit_shoes(source, _faces, body, _male):
    points = []
    for x, y, z in source:
        side = side_name(x)
        sign = 1 if x >= 0 else -1
        foot = body.bones[side+'Foot']
        toe = body.bones[side+'ToeBase']
        skin = body.xyz[(sign*body.xyz[:, 0] > .13) & (body.xyz[:, 2] < .125)]
        front = skin[:, 1].min() - .012
        heel = skin[:, 1].max() + .014
        target_y = np.interp(y, [-.475, -.19, .13, .472],
                             [front, toe.y-.008, foot.y+.017, heel])
        target_x = np.interp(y, [-.475, -.24, .13, .472],
                             [toe.x+sign*.008, toe.x-sign*.009, foot.x, foot.x-sign*.010])
        source_x = np.interp(y, [-.475, -.19, .13, .475], [.194, .203, .185, .172])
        scale_x = np.interp(y, [-.475, -.25, -.11, .16, .475], [.423, .450, .425, .393, .331])
        profile_shift = np.interp(y, [-.475, -.19, .12, .475], [-.013, -.003, .004, .004])
        upper = smooth((z+.104)/.140) * (.015 + .011*smooth((y+.07)/.24))
        points.append(Vector((target_x + (x-sign*source_x)*scale_x,
                              target_y, -.005 + (z+.1755)*.365 + profile_shift + upper)))
    return points, None


FITTERS = dict(zip(PARTS, (fit_uniform, fit_bottom, fit_hat, fit_shoes)))


def bind_point(part, position, source, body, allowed, arm_blend):
    x, y, z = position
    side = side_name(source.x)
    if part == 'Hat':
        return [('Head', 1.)]
    if part == 'Shoes':
        toe = smooth((body.bones[side+'ToeBase'].y - y + .021) / .074)
        return [(side+'Foot', 1-toe), (side+'ToeBase', toe)]

    if part == 'Bottom':
        region = {n for n in allowed if any(k in n for k in ('Hips', 'LowerBack', 'UpLeg', 'Leg', 'Foot'))}
        weights = body.transferred_weights(position, region)
        if not weights:
            weights = {'Hips': 1.}
        hip_anchor = smooth((z - 1.145) / .125)
    else:
        region = {n for n in allowed if not any(k in n for k in ('Leg', 'Foot', 'Toe', 'Finger', 'Breast'))}
        weights = body.transferred_weights(position, region)
        if not weights:
            weights = {'Spine1': 1.}
        arm = smooth((arm_blend-.35)/.63)
        elbow = smooth((abs(source.x)-.293)/.077)
        hand = .43 * smooth((abs(source.x)-.441)/.039)
        weights = {n: value*(1-arm) for n, value in weights.items()}
        arm_weights = ((side+'Arm', 1-elbow), (side+'ForeArm', elbow*(1-hand)), (side+'Hand', elbow*hand))
        for name, factor in arm_weights:
            weights[name] = weights.get(name, 0.) + arm * factor
        hip_anchor = (1-arm) * (1-smooth((z - 1.289) / .083))
    # Keep the jacket hem and the trouser waistband together during a turn.
    weights = {name: value*(1-hip_anchor) for name, value in weights.items()}
    weights['Hips'] = weights.get('Hips', 0.) + hip_anchor
    return sorted(weights.items(), key=lambda pair: (-pair[1], pair[0]))[:4]


def build_mesh(name, points, faces, collection):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


def fit_jacket_over_trousers(jacket, trousers):
    # Preserve enough overlap for the belt loops and the front button.
    for obj in (jacket, trousers):
        obj.data.calc_loop_triangles()
    points = [p.co.copy() for p in jacket.data.vertices]
    waist_faces = [tuple(t.vertices) for t in jacket.data.loop_triangles
                   if max(abs(points[i].x) for i in t.vertices) < .27]
    pants = BVHTree.FromPolygons([v.co for v in trousers.data.vertices],
                                [tuple(t.vertices) for t in trousers.data.loop_triangles], all_triangles=True)
    fitted = fit_sections(points, waist_faces, pants, np.linspace(1.103, 1.347, 41),
                          lambda z: Vector((0, .032, z)), lambda z: .020,
                          lambda i, p: 1-smooth((p.z-1.302)/.045), inward_limit=0.)
    for vertex, point in zip(jacket.data.vertices, fitted):
        vertex.co = point
    jacket.data.update()
    smooth_uv_normals(jacket.data)


def author_args(output, blend_name, description):
    parser = argparse.ArgumentParser(description=description)
    parser.add_argument('--sources', type=Path, default=Path.home()/'Downloads')
    parser.add_argument('--references', type=Path, default=output)
    parser.add_argument('--output', type=Path, default=output/blend_name)
    return parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])


def author_outfit(args, files, fitters, binder=bind_point, hat_normals=fitted_hat_normals,
                  finish_fit=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    binding_json = (args.references/'binding.json').read_text(encoding='utf-8-sig')
    binding = json.loads(binding_json)
    bpy.data.texts.new('UMA_SlotBinding.json').write(binding_json)
    allowed = {row['name'] for row in binding['umaBones'] if row['hash'] in binding['boneNameHashes']}
    data = {sex: json.loads((args.references/f'{sex}-neutral.json').read_text(encoding='utf-8-sig')) for sex in SEXES}
    bodies = {sex: NeutralBody(data[sex], binding) for sex in SEXES}
    collections = {sex: bpy.data.collections.new(sex) for sex in SEXES}
    for sex, collection in collections.items():
        scene.collection.children.link(collection)
        reference = build_mesh(f'{sex} neutral UMA3', bodies[sex].points, bodies[sex].faces, collection)
        reference.color = (.64, .46, .35, 1.)
        for face in reference.data.polygons:
            face.use_smooth = True
        bpy.data.texts.new(sex + ' neutral matrices').write(json.dumps(data[sex]['bones'], separators=(',', ':')))

    sources = bpy.data.collections.new('Supplied GLB references')
    scene.collection.children.link(sources)
    for part, filename in files.items():
        existing = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=str(args.sources/filename))
        source, = (obj for obj in bpy.data.objects if obj not in existing and obj.type == 'MESH')
        source.name = 'Source ' + part
        geometry = source.data
        geometry.calc_loop_triangles()
        source_points = [source.matrix_world @ v.co for v in geometry.vertices]
        triangles = [tuple(t.vertices) for t in geometry.loop_triangles]
        uvs = [tuple(geometry.uv_layers.active.data[i].uv) for t in geometry.loop_triangles for i in t.loops]
        source_normals = [source.matrix_world.to_3x3().inverted().transposed() @ geometry.corner_normals[i].vector
                          for t in geometry.loop_triangles for i in t.loops] if part == 'Hat' else None
        material, = geometry.materials
        filter_texture = next(node.image for node in material.node_tree.nodes if node.type == 'TEX_IMAGE')
        filter_texture.pack()
        for sex, collection in collections.items():
            body = bodies[sex]
            points, arm_blends = fitters[part](source_points, triangles, body, sex == 'Male')
            fitted = build_mesh(sex + ' ' + part, points, triangles, collection)
            fitted.data.materials.append(material)
            uv = fitted.data.uv_layers.new()
            uv.data.foreach_set('uv', [v for point in uvs for v in point])
            for face in fitted.data.polygons:
                face.use_smooth = True
            if part == 'Hat':
                normals = hat_normals(source_points, np.ravel(triangles), source_normals, body)
                fitted.data.normals_split_custom_set(normals)
            else:
                smooth_uv_normals(fitted.data)
            for i, (position, orig) in enumerate(zip(points, source_points)):
                weights = binder(part, position, orig, body, allowed, arm_blends[i] if arm_blends else 0.)
                total = sum(weight for _, weight in weights)
                for name, weight in weights:
                    if weight <= 0.:
                        continue
                    group = fitted.vertex_groups.get(name) or fitted.vertex_groups.new(name=name)
                    group.add([i], weight/total, 'REPLACE')
            print(f'{fitted.name}: {len(triangles)} triangles, {len(fitted.vertex_groups)} bone groups')
        for collection in list(source.users_collection):
            collection.objects.unlink(source)
        sources.objects.link(source)
    for sex in SEXES:
        if 'Uniform' in files and 'Bottom' in files:
            fit_jacket_over_trousers(bpy.data.objects[sex+' Uniform'], bpy.data.objects[sex+' Bottom'])
        if finish_fit is not None:
            finish_fit(sex, bodies[sex])
    sources.hide_viewport = sources.hide_render = True
    collections['Male'].hide_viewport = collections['Male'].hide_render = True
    scene.display.shading.color_type = 'TEXTURE'
    bpy.context.preferences.filepaths.save_version = 0
    args.output.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output.resolve()))


if __name__ == '__main__':
    files = {part: f'Navy_{part}_Japan.glb' for part in PARTS}
    author_outfit(author_args(OUTPUT, 'Japanese_Navy_UMA3.blend', __doc__), files, FITTERS)
