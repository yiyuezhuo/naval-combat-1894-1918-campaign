"""Build the initial editable Rose Dress from the source GLB and neutral UMA3 body."""

import argparse
import json
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
from mathutils.kdtree import KDTree


ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / '.artifacts/wardrobe/WardrobeBatch/Rose_Dress'
DOWNLOADS = Path.home() / 'Downloads'


def smooth(value):
    t = max(0., min(1., value))
    return t * t * (3 - 2 * t)


def extract_dress(path, output=OUTPUT, split_x=0., expected_faces=5833, exclude_component=None,
                  include_component=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    source, = (obj for obj in bpy.context.scene.objects if obj.type == 'MESH')
    mesh = source.data
    mesh.calc_loop_triangles()
    positions = [source.matrix_world @ vertex.co for vertex in mesh.vertices]
    if include_component is None:
        selected = []
        for triangle in mesh.loop_triangles:
            is_dress = [positions[i].x > split_x for i in triangle.vertices]
            if any(is_dress) and not all(is_dress):
                raise ValueError('The source split crosses a triangle')
            if all(is_dress):
                selected.append(triangle)
    else:
        components = source_components(positions, [tuple(t.vertices) for t in mesh.loop_triangles])
        included = {i for ids in components if include_component([positions[i] for i in ids])
                    for i in ids}
        selected = [triangle for triangle in mesh.loop_triangles if triangle.vertices[0] in included]
    if exclude_component is not None:
        components = source_components(positions, [tuple(t.vertices) for t in selected])
        excluded = {i for ids in components if exclude_component([positions[i] for i in ids])
                    for i in ids}
        selected = [triangle for triangle in selected if triangle.vertices[0] not in excluded]
    if len(selected) != expected_faces:
        raise ValueError(f'{path.name}: expected {expected_faces} dress faces, got {len(selected)}')

    used = sorted({i for triangle in selected for i in triangle.vertices})
    index = {vertex: i for i, vertex in enumerate(used)}
    faces = [tuple(index[i] for i in t.vertices) for t in selected]
    source_uv = mesh.uv_layers.active.data
    uv = [tuple(source_uv[i].uv) for t in selected for i in t.loops]
    shader = next(n for n in mesh.materials[0].node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    image = shader.inputs['Base Color'].links[0].from_node.image
    (output / 'BaseColor.png').write_bytes(image.packed_file.data)
    bpy.ops.wm.save_as_mainfile(filepath=str(output / 'Reference.blend'))
    return [positions[i] for i in used], faces, uv


def source_components(points, faces):
    # Join UV-split vertices only for region identification. The mesh and
    # its separate fabric surfaces retain their original vertices and UVs.
    parents = list(range(len(points)))

    def root(i):
        while parents[i] != i:
            parents[i] = parents[parents[i]]
            i = parents[i]
        return i

    coincident = {}
    for i, point in enumerate(points):
        key = tuple(round(value, 5) for value in point)
        parents[root(i)] = root(coincident.setdefault(key, i))
    for a, b, c in faces:
        parents[root(b)] = root(a)
        parents[root(c)] = root(a)
    components = {}
    for i in range(len(points)):
        components.setdefault(root(i), []).append(i)
    return components.values()


def sleeve_vertices(points, components):
    sleeves = set()
    for ids in components:
        xyz = np.array([points[i] for i in ids])
        x, _, z = np.median(xyz, axis=0)
        if abs(x - .2595) > .08 and z > .047 and min(xyz[:, 2]) > -.025:
            sleeves.update(ids)
    return sleeves


def fit_bodice(points, faces, sources, bodice, sleeves, skin):
    # Sample the main bodice in angular cross-sections. Apply the same radial
    # displacement to attached trim and nearby layers, preserving their depth.
    angles = 96
    heights = np.linspace(1.02, 1.72, 71)
    directions = np.array([(np.cos(a), np.sin(a), 0.)
                           for a in np.linspace(0, 2*np.pi, angles, endpoint=False)])
    shell = BVHTree.FromPolygons(points, [f for f in faces if f[0] in bodice], all_triangles=True)
    offsets = np.zeros((len(heights), angles))
    supported = np.zeros_like(offsets)
    for row, height in enumerate(heights):
        center = Vector((0., .034 + .025 * smooth((height - 1.45) / .18), height))
        for col, radial in enumerate(directions):
            axis = Vector(radial)
            start = center + axis * .40
            cloth = shell.ray_cast(start, -axis, .40)[0]
            body = skin.ray_cast(start, -axis, .40)[0]
            if cloth is None or body is None:
                continue
            gap = (cloth - body).dot(axis)
            # Slightly more front clearance accommodates the creator's bra.
            target = .010 if axis.y < 0 else .008
            offsets[row, col] = max(-.085, min(.024, target - gap))
            supported[row, col] = 1.

    # Average only valid rays so openings don't pull neighboring fabric out of place.
    for _ in range(3):
        offsets = (4 * offsets + np.roll(offsets, 1, axis=1) + np.roll(offsets, -1, axis=1)
                   + np.roll(offsets, 1, axis=0) + np.roll(offsets, -1, axis=0)) / 8
        supported = (4 * supported + np.roll(supported, 1, axis=1) + np.roll(supported, -1, axis=1)
                     + np.roll(supported, 1, axis=0) + np.roll(supported, -1, axis=0)) / 8
    offsets /= np.maximum(supported, .25)

    result = []
    for i, point in enumerate(points):
        x, y, z = point
        if i in sleeves or z <= heights[0] or z >= heights[-1]:
            result.append(point.copy())
            continue
        center_y = .034 + .025 * smooth((z - 1.45) / .18)
        radial = Vector((x, y - center_y, 0.)).normalized()
        a = (np.arctan2(radial.y, radial.x) % (2 * np.pi)) * angles / (2 * np.pi)
        h = min(len(heights) - 1.000001, (z - heights[0]) / (heights[1] - heights[0]))
        col, row = int(a), int(h)
        epsilon = a - col
        corners = offsets[row:row + 2, col % angles] * (1 - epsilon)
        corners += offsets[row:row + 2, (col + 1) % angles] * epsilon
        displacement = float(corners[0] * (1 - (h - row)) + corners[1] * (h - row))
        fade = smooth((z - 1.03) / .11) * (1 - smooth((z - 1.655) / .065))
        fade *= 1 - smooth((abs(x) - .195) / .065)
        if i not in bodice:
            fade *= smooth((sources[i].z + .027) / .041)
        result.append(point + radial * (displacement * fade))
    return result


def refine_waist_and_shoulders(points, bodice, sleeves):
    result = []
    for i, point in enumerate(points):
        x, y, z = point
        # Leave room over the sleeve caps for the relaxed and bent-arm poses.
        shoulder = smooth((abs(x) - .117) / .073) * (1 - smooth((abs(x) - .29) / .065))
        shoulder *= smooth((z - 1.48) / .10) * (1 - smooth((z - 1.66) / .045))
        point = point + Vector((.016 if x > 0 else -.016, .011, .025)) * shoulder
        if i in sleeves:
            result.append(point)
            continue
        taper = smooth((z - 1.12) / .10) * (1 - smooth((z - 1.35) / .12))
        taper *= 1 - smooth((abs(x) - .18) / .055)
        radial = Vector((x, y - .034, 0.)).normalized()
        # Keep space at the back skirt join for the default bottom underlayer.
        hip = smooth((z - .95) / .09) * (1 - smooth((z - 1.15) / .06))
        hip *= smooth((y - .08) / .06) * (1 - smooth((abs(x) - .105) / .09))
        # The bodice overlaps the skirt here. Give the outer panel a little
        # more room as both panels follow the pelvis in the walk animation.
        rear_allowance = .046 if i in bodice else .032
        result.append(point - radial * (.019 * taper) + Vector((0., rear_allowance * hip, 0.)))
    return result


def register(point, rig, in_sleeve):
    # Measured on the right-hand dress. The front hem and back hem have
    # different source heights, and the cuff flare extends below the hand axis.
    x, y, z = point
    x -= .2595
    side = 'Left' if x >= 0 else 'Right'
    sign = 1 if x >= 0 else -1
    width = abs(x)
    height = np.interp(z, [-.172, -.10, .025, .092, .146, .198, .237],
                       [.69, .86, 1.12, 1.32, 1.49, 1.64, 1.709])
    scale_x = np.interp(z, [-.172, -.10, .04, .09, .17, .21, .237],
                        [2.85, 2.85, 2.78, 3.35, 3.18, 3.0, 2.18])
    scale_x += .40 * smooth((z - .06) / .065) * (1 - smooth((z - .184) / .035))
    scale_y = np.interp(z, [-.172, .04, .09, .14, .18, .202, .237],
                        [2.65, 2.65, 3.4, 4.15, 4.15, 3.8, 2.55])
    offset_y = np.interp(z, [-.172, .02, .087, .145, .196, .237],
                         [.058, .079, .099, .13, .13, .098])
    extra_front = .057 * smooth((z - .096) / .043) * (1 - smooth((z - .157) / .046))
    extra_back = .055 * smooth((z - .090) / .047) * (1 - smooth((z - .186) / .033))
    depth = y * scale_y + offset_y
    depth -= extra_front * smooth((-.008 - y) / .025)
    depth += extra_back * smooth((y + .025) / .024)
    torso = Vector((x * scale_x, depth, height))

    # Locate the arm by distance from the skirt edge, with a continuous
    # transition over the shoulder cap. The source sides differ slightly.
    shoulder_x = .051 if sign > 0 else .059
    shoulder_blend = smooth((width - .048) / .050)
    sleeve = shoulder_blend * (1. if in_sleeve else smooth((z - .145) / .035))
    source_center = Vector((shoulder_x, -.010 if sign > 0 else -.008, .195))
    source_axis = Vector((.124, 0, -.132)).normalized()
    source_radial = Vector((-source_axis.z, 0, source_axis.x))
    relative = Vector((width, y, z)) - source_center
    along = relative.dot(source_axis)
    radial = relative.dot(source_radial)

    shoulder, elbow, wrist = (rig.data.bones[side + suffix].head_local
                             for suffix in ('Arm', 'ForeArm', 'Hand'))
    upper = elbow - shoulder
    lower = wrist - elbow
    joint = .087
    # Leave the hand and the lower bell free at the end of the arm.
    if along < joint:
        center = shoulder + upper * (along / joint)
    else:
        center = elbow + lower * ((along - joint) / .090)
    axis = upper.normalized().lerp(lower.normalized(), smooth((along - .062) / .05))
    outward = Vector((-axis.z * sign, 0, axis.x * sign)).normalized()
    radial += .016 * smooth((along + .005) / .046) * (1 - smooth((along - .116) / .06))
    sleeve_fit = center + outward * (3.15 * radial) + Vector((0, 3.7 * relative.y, 0))
    return torso.lerp(sleeve_fit, sleeve), sleeve, along, side


def fit_clearance(registered, body_tree, faces, minimum_gap=.009):
    # Move layers together using a spatially smoothed displacement. Test the
    # triangle interior as well as the original vertices on coarse panels.
    points = np.array([tuple(point) for point in registered])
    kd = KDTree(len(points))
    for i, point in enumerate(registered):
        kd.insert(point, i)
    kd.balance()

    samples = [(i,) for i in range(len(points))] + faces
    neighborhoods = [kd.find_range(Vector(points[list(ids)].mean(axis=0)), .080) for ids in samples]
    for _ in range(6):
        offsets = np.zeros_like(points)
        amounts = np.zeros(len(points))
        support = np.zeros(len(points))
        for ids, neighbors in zip(samples, neighborhoods):
            point = Vector(points[list(ids)].mean(axis=0))
            if point.z > 1.695 or point.z < .86:
                continue
            hit, normal, _, distance = body_tree.find_nearest(point)
            signed = (point - hit).dot(normal)
            if signed >= minimum_gap or distance > .12:
                continue
            amount = min(.035, minimum_gap - signed)
            correction = np.array(normal) * amount
            for _, i, distance in neighbors:
                influence = smooth(1 - distance / .080)
                amounts[i] = max(amounts[i], influence)
                support[i] += influence
                offsets[i] += correction * influence
        points += offsets * (amounts / np.maximum(support, 1e-7))[:, None]
    return [Vector(point) for point in points]


def bind(dress, body, rig, positions, triangles, tree, registration, binding, skirt_follow=None):
    target_hashes = set(binding['boneNameHashes'])
    supported = {bone['name'] for bone in binding['umaBones'] if bone['hash'] in target_hashes}
    names = {g.index: g.name for g in body.vertex_groups}
    groups = [tuple((names[w.group], w.weight) for w in vertex.groups)
              for vertex in body.data.vertices]
    dress_groups = {}
    for i, (point, (_, sleeve, along, side)) in enumerate(zip(dress.data.vertices, registration)):
        hit, _, face, _ = tree.find_nearest(point.co)
        triangle = triangles[face]
        factors = barycentric_transform(hit, *(positions[j] for j in triangle),
                                        Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
        weights = {}
        for j, factor in zip(triangle, factors):
            for name, weight in groups[j]:
                if name not in supported or name not in rig.data.bones:
                    continue
                if any(part in name for part in ('UpLeg', 'Leg', 'Foot', 'Toe')):
                    name = 'Hips'
                if 'Finger' in name or name == side + 'Hand':
                    name = side + 'ForeArm'
                if 'Maxilar' in name or name == 'HeadAdjust':
                    name = 'NeckAdjust'
                weights[name] = weights.get(name, 0.) + max(0., factor) * weight

        # Broad flared cuffs follow the forearm. Use the same axial weights
        # across both fabric layers so their edges don't pull apart in a bend.
        arm = smooth((sleeve - .45) / .48)
        skirt = (1 - arm) * (1 - smooth((point.co.z - 1.02) / .26))
        forearm = smooth((along - .061) / .056)
        for name in weights:
            weights[name] *= 1 - arm - skirt
        x, y, z = point.co
        # Let the panels next to each thigh follow part of its swing. Taper
        # into the hip-bound waist, the outer flare and the opposite panel.
        leg = .82 * smooth((1.17 - z) / .23) * smooth((.44 - abs(x)) / .23)
        leg *= .55 + .45 * smooth((.10 - y) / .17)
        if skirt_follow is not None:
            leg = skirt_follow(point.co, leg)
        left = smooth((x + .105) / .21)
        for name, weight in ((side + 'Arm', arm * (1 - forearm)),
                             (side + 'ForeArm', arm * forearm),
                             ('Hips', skirt * (1 - leg)),
                             ('LeftUpLeg', skirt * leg * left),
                             ('RightUpLeg', skirt * leg * (1 - left))):
            weights[name] = weights.get(name, 0.) + weight
        chosen = sorted(((name, w) for name, w in weights.items() if w > 1e-6),
                        key=lambda pair: -pair[1])[:4]
        total = sum(w for _, w in chosen)
        if total <= 0:
            raise ValueError(f'Vertex {i} has no UMA weights')
        for name, weight in chosen:
            if name not in dress_groups:
                dress_groups[name] = dress.vertex_groups.new(name=name)
            dress_groups[name].add([i], weight / total, 'REPLACE')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--glb', type=Path, default=DOWNLOADS / 'Rose_Dress.glb')
    parser.add_argument('--body', type=Path, default=DOWNLOADS / 'UMA_3.blend')
    parser.add_argument('--binding', type=Path, default=OUTPUT / 'UMA_SlotBinding.json')
    parser.add_argument('--output', type=Path, default=OUTPUT / 'Rose_Dress_UMA3.blend')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
    OUTPUT.mkdir(parents=True, exist_ok=True)
    binding = json.loads(args.binding.read_text(encoding='utf-8-sig'))
    source, faces, uv = extract_dress(args.glb)
    bpy.ops.wm.open_mainfile(filepath=str(args.body))
    body = bpy.data.objects['UMA30_Body']
    rig = bpy.data.objects['Root']
    rig.animation_data_clear()
    rig.data.pose_position = 'POSE'
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    for key in body.data.shape_keys.key_blocks:
        key.value = 0
    for obj in bpy.context.scene.objects:
        obj.hide_set(obj not in (body, rig))
        obj.hide_render = obj not in (body, rig)
    body.data.materials.clear()
    clay = bpy.data.materials.new('Neutral reference skin')
    clay.diffuse_color = (.64, .46, .36, 1)
    body.data.materials.append(clay)

    body.data.calc_loop_triangles()
    body_points = [body.matrix_world @ vertex.co for vertex in body.data.vertices]
    body_faces = [tuple(face.vertices) for face in body.data.loop_triangles]
    tree = BVHTree.FromPolygons(body_points, body_faces, all_triangles=True)
    components = list(source_components(source, faces))
    sleeves = sleeve_vertices(source, components)
    registration = [register(point, rig, i in sleeves) for i, point in enumerate(source)]
    fitted = fit_clearance([row[0] for row in registration], tree, faces)
    # The main bodice reaches the collar and stays inside the sleeve span.
    bodice = set(max((ids for ids in components
                      if all(.17 < source[i].x < .35 for i in ids)
                      and any(source[i].z > .22 for i in ids)), key=len))
    # Use only the torso for fitting rays so a shoulder ray cannot stop on an arm.
    torso_faces = [face for face in body_faces if all(abs(body_points[i].x) < .199 for i in face)]
    torso = BVHTree.FromPolygons(body_points, torso_faces, all_triangles=True)
    for _ in range(2):
        fitted = fit_bodice(fitted, faces, source, bodice, sleeves, torso)
    fitted = refine_waist_and_shoulders(fitted, bodice, sleeves)
    fitted = fit_clearance(fitted, tree, faces, minimum_gap=.006)
    mesh = bpy.data.meshes.new('Rose Dress')
    mesh.from_pydata(fitted, [], faces)
    mesh.update()
    dress = bpy.data.objects.new('Rose_Dress', mesh)
    bpy.context.scene.collection.objects.link(dress)
    uv_layer = mesh.uv_layers.new(name='UVMap')
    for loop, value in zip(uv_layer.data, uv):
        loop.uv = value
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    provenance = mesh.attributes.new('source_position', 'FLOAT_VECTOR', 'POINT')
    provenance.data.foreach_set('vector', [component for point in source for component in point])
    sleeve = mesh.attributes.new('sleeve_factor', 'FLOAT', 'POINT')
    sleeve.data.foreach_set('value', [row[1] for row in registration])

    texture = bpy.data.images.load(str(OUTPUT / 'BaseColor.png'))
    texture.pack()
    material = bpy.data.materials.new('Rose Dress original texture')
    material.use_nodes = True
    shader = material.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Roughness'].default_value = 1.
    tex_node = material.node_tree.nodes.new('ShaderNodeTexImage')
    tex_node.image = texture
    material.node_tree.links.new(tex_node.outputs['Color'], shader.inputs['Base Color'])
    mesh.materials.append(material)

    bind(dress, body, rig, body_points, body_faces, tree, registration, binding)
    dress.parent = rig
    dress.modifiers.new('UMA3 armature', 'ARMATURE').object = rig
    rig.show_in_front = True

    with bpy.data.libraries.load(str(OUTPUT / 'Reference.blend')) as (_, target):
        target.objects = ['geometry_0']
    reference = bpy.data.collections.new('Original GLB - reference')
    bpy.context.scene.collection.children.link(reference)
    for obj in target.objects:
        reference.objects.link(obj)
        obj.scale *= 2.8
        obj.location = (2.4, .08, 1.21)
    reference.hide_viewport = True
    reference.hide_render = True

    bpy.data.texts.new('UMA_SlotBinding.json').write(json.dumps(binding, separators=(',', ':')))
    bpy.ops.object.select_all(action='DESELECT')
    dress.select_set(True)
    bpy.context.view_layer.objects.active = dress
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                area.spaces.active.shading.color_type = 'TEXTURE'
                area.spaces.active.region_3d.view_location = Vector((0, .08, 1.21))
                area.spaces.active.region_3d.view_distance = 2.3
    args.output.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output.resolve()))
    print(f'Rose Dress authoring: {len(source)} vertices, {len(faces)} original triangles')


if __name__ == '__main__':
    main()
