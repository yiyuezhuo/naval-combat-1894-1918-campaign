"""Author the standalone High Priest White dress against the neutral UMA3 body."""

import argparse
import json
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_rose_dress import (ROOT, DOWNLOADS, bind, extract_dress, fit_bodice, fit_clearance,
                              smooth, source_components)

OUTPUT = ROOT / '.artifacts/wardrobe/WardrobeBatch/High_Priest_White'
OBJECT = 'High_Priest_White'


def register(point, rig, sleeve_piece, upper_piece):
    x, y, z = point
    x -= .2645
    width = abs(x)
    side = 'Left' if x >= 0 else 'Right'
    side_sign = 1 if x >= 0 else -1
    height = np.interp(z, [-.383, -.344, -.12, .10, .145, .18, .225, .259, .283, .302],
                       [.055, .16, .60, 1.16, 1.28, 1.38, 1.51, 1.62, 1.707, 1.752])
    width_scale = np.interp(z, [-.383, -.10, .125, .162, .195, .225, .26, .302],
                            [2.85, 2.70, 3.8, 3.83, 3.35, 2.87, 2.85, 2.77])
    depth_scale = np.interp(z, [-.383, -.10, .15, .18, .22, .27, .302],
                            [2.45, 2.35, 2.65, 4.25, 2.72, 2.8, 2.7])
    depth_center = np.interp(z, [-.383, -.10, .14, .175, .23, .302],
                             [.04, .045, .055, .035, .022, .063])
    torso = Vector((x * width_scale, (y + .046) * depth_scale + depth_center, height))

    # The fitted sleeve and loose cuffs share the measured arm axis. Only
    # the disconnected cuff rings bypass the cap-to-bodice transition.
    source_shoulder = Vector((.061, -.033, .247))
    source_elbow = Vector((.110, -.036, .171))
    source_wrist = Vector((.164, -.049, .105))
    source_axis = (source_wrist - source_shoulder).normalized()
    across = Vector((-source_axis.z, 0., source_axis.x)).normalized()
    relative = Vector((width, y, z)) - source_shoulder
    along = relative.dot(source_axis)
    across_distance = relative.dot(across)
    elbow_position = (source_elbow - source_shoulder).dot(source_axis)
    wrist_position = (source_wrist - source_shoulder).dot(source_axis)
    shoulder, elbow, wrist = (rig.data.bones[side + suffix].head_local
                             for suffix in ('Arm', 'ForeArm', 'Hand'))
    upper = elbow - shoulder
    lower = wrist - elbow
    upper_center = shoulder + upper * (along / elbow_position)
    lower_center = elbow + lower * ((along - elbow_position) / (wrist_position - elbow_position))
    elbow_blend = smooth((along - elbow_position + .012) / .024)
    center = upper_center.lerp(lower_center, elbow_blend)
    axis = upper.normalized().lerp(lower.normalized(), elbow_blend)
    across_target = Vector((-axis.z * side_sign, 0., axis.x * side_sign)).normalized()
    # Match the shoulder cap volume and expand the small source forearm tube
    # around its own axis; preserve the turned-back cuff opening.
    scale = 2.75 if sleeve_piece else 3.2
    y_center = np.interp(along, [0., elbow_position, wrist_position], [-.033, -.036, -.049])
    arm = center + across_target * (scale * across_distance + .012)
    arm.y += scale * (y - y_center)
    blend = 1. if sleeve_piece else 0.
    if upper_piece:
        blend = smooth((width - .049 - .45 * max(0., .224 - z)) / .035)
    # The shared binder uses arm distance for the elbow transition.
    return torso.lerp(arm, blend), blend, along - elbow_position + .089, side


def ease_seams(points, source, upper, sleeves, front_panel):
    result = []
    for i, point in enumerate(points):
        x, y, z = point
        if i in sleeves:
            # Reserve room behind the shoulder and upper arm in relaxed poses.
            upper_arm = smooth((abs(x) - .18) / .08) * (1 - smooth((abs(x) - .32) / .10))
            upper_arm *= smooth((z - 1.42) / .10)
            at_wrist = smooth((abs(x) - .49) / .10)
            result.append(point + Vector((.014 * np.sign(x) * upper_arm,
                                          .027 * upper_arm + .015 * at_wrist,
                                          .010 * upper_arm)))
            continue
        back = smooth((y - .07) / .045) * smooth((z - 1.38) / .12)
        back *= (1 - smooth((z - 1.56) / .09)) * (1 - smooth((abs(x) - .15) / .07))
        side_back = smooth((-x - .077) / .039) * (1 - smooth((-x - .145) / .037))
        side_back *= smooth((y - .027) / .027) * (1 - smooth((y - .087) / .038))
        side_back *= smooth((z - 1.34) / .065) * (1 - smooth((z - 1.454) / .077))
        belt = 0.
        if i not in upper and .117 < source[i].z < .172:
            belt = .013 * smooth((z - 1.17) / .07) * (1 - smooth((z - 1.34) / .06))
        # Keep the narrow hanging panel in front of the default bottoms while
        # retaining the open skirt on either side.
        front = 0.
        if i in front_panel:
            front = .055 * smooth((z - .78) / .18) * (1 - smooth((z - 1.12) / .14))
        radial = Vector((x, y - .041, 0.)).normalized()
        result.append(point + Vector((-.014 * side_back, .011 * back - front, 0.)) + radial * belt)
    return result


def smooth_uv_normals(mesh):
    # Imported UV seams may duplicate a smooth vertex. Match its normals
    # across the seam without welding the vertices or softening hard edges.
    coincident = {}
    for vertex in mesh.vertices:
        key = tuple(round(value, 5) for value in vertex.co)
        coincident.setdefault(key, []).append(vertex.index)
    normals = [vertex.normal.copy() for vertex in mesh.vertices]
    blended = normals.copy()
    for group in coincident.values():
        if len(group) == 1:
            continue
        for index in group:
            direction = normals[index]
            blended[index] = sum((normals[other] for other in group
                                  if direction.dot(normals[other]) > .68), Vector()).normalized()
    mesh.normals_split_custom_set_from_vertices(blended)


def author_dress(args, *, output, object_name, display_name, split_x, face_count, fit,
                 exclude_component=None, include_component=None, skirt_follow=None,
                 smooth_uv_seams=False, adjust_bound_mesh=None):
    output.mkdir(parents=True, exist_ok=True)
    binding_path = args.binding or ROOT / 'ArtSource/Wardrobe/Rose_Dress/Rose_Dress_UMA3.blend'
    if binding_path.suffix == '.blend':
        with bpy.data.libraries.load(str(binding_path)) as (_, target):
            target.texts = ['UMA_SlotBinding.json']
        binding = json.loads(target.texts[0].as_string())
    else:
        binding = json.loads(binding_path.read_text(encoding='utf-8-sig'))
    source, faces, uv = extract_dress(args.glb, output, split_x=split_x,
                                     expected_faces=face_count, exclude_component=exclude_component,
                                     include_component=include_component)

    bpy.ops.wm.open_mainfile(filepath=str(args.body))
    body = bpy.data.objects['UMA30_Body']
    rig = bpy.data.objects['Root']
    rig.animation_data_clear()
    rig.data.pose_position = 'POSE'
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    for key in body.data.shape_keys.key_blocks:
        key.value = 0.
    for obj in bpy.context.scene.objects:
        obj.hide_set(obj not in (body, rig))
        obj.hide_render = obj not in (body, rig)
    body.data.materials.clear()
    skin_material = bpy.data.materials.new('Neutral reference skin')
    skin_material.diffuse_color = (.64, .46, .36, 1.)
    body.data.materials.append(skin_material)

    body.data.calc_loop_triangles()
    skin_points = [body.matrix_world @ v.co for v in body.data.vertices]
    skin_faces = [tuple(f.vertices) for f in body.data.loop_triangles]
    skin = BVHTree.FromPolygons(skin_points, skin_faces, all_triangles=True)
    torso_faces = [face for face in skin_faces if all(abs(skin_points[i].x) < .199 for i in face)]
    torso = BVHTree.FromPolygons(skin_points, torso_faces, all_triangles=True)
    fitted, registration, bodice = fit(source, faces, rig, torso, skin)

    mesh = bpy.data.meshes.new(object_name)
    mesh.from_pydata(fitted, [], faces)
    mesh.update()
    dress = bpy.data.objects.new(object_name, mesh)
    bpy.context.scene.collection.objects.link(dress)
    uv_layer = mesh.uv_layers.new(name='UVMap')
    for loop, value in zip(uv_layer.data, uv):
        loop.uv = value
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    provenance = mesh.attributes.new('source_position', 'FLOAT_VECTOR', 'POINT')
    provenance.data.foreach_set('vector', [value for point in source for value in point])
    fitted_region = mesh.attributes.new('fitted_bodice', 'BOOLEAN', 'POINT')
    fitted_region.data.foreach_set('value', [i in bodice for i in range(len(source))])

    texture = bpy.data.images.load(str(output / 'BaseColor.png'))
    texture.pack()
    material = bpy.data.materials.new(f'{display_name} original texture')
    material.use_nodes = True
    shader = material.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Roughness'].default_value = 1.
    base_color = material.node_tree.nodes.new('ShaderNodeTexImage')
    base_color.image = texture
    material.node_tree.links.new(base_color.outputs['Color'], shader.inputs['Base Color'])
    mesh.materials.append(material)
    bind(dress, body, rig, skin_points, skin_faces, skin, registration, binding, skirt_follow)
    if adjust_bound_mesh is not None:
        adjust_bound_mesh(mesh)
    if smooth_uv_seams:
        smooth_uv_normals(mesh)
    dress.parent = rig
    dress.modifiers.new('UMA3 armature', 'ARMATURE').object = rig
    rig.show_in_front = True

    with bpy.data.libraries.load(str(output / 'Reference.blend')) as (available, target):
        target.objects = available.objects
    reference = bpy.data.collections.new('Original GLB - reference')
    bpy.context.scene.collection.children.link(reference)
    for obj in target.objects:
        reference.objects.link(obj)
        obj.scale *= 2.7
        obj.location = (2.4, .08, 1.1)
    reference.hide_viewport = reference.hide_render = True
    bpy.data.texts.new('UMA_SlotBinding.json').write(json.dumps(binding, separators=(',', ':')))
    bpy.ops.object.select_all(action='DESELECT')
    dress.select_set(True)
    bpy.context.view_layer.objects.active = dress
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                space = area.spaces.active
                space.shading.color_type = 'TEXTURE'
                space.region_3d.view_location = Vector((0, .08, .94))
                space.region_3d.view_distance = 3.1
    args.output.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output.resolve()))
    print(f'{object_name}: {len(source)} vertices, {len(faces)} original triangles')


def fit_high_priest_white(source, faces, rig, torso, skin):
    components = list(source_components(source, faces))
    upper = set(max((ids for ids in components if max(source[i].z for i in ids) > .29), key=len))
    cuffs = {i for ids in components
             if max(source[i].x for i in ids) < .132 or min(source[i].x for i in ids) > .40
             for i in ids}
    front_panel = {i for ids in components
                   if min(source[i].x for i in ids) > .22
                   and max(source[i].x for i in ids) < .31
                   and max(source[i].y for i in ids) < -.054
                   for i in ids}
    registration = [register(point, rig, i in cuffs, i in upper) for i, point in enumerate(source)]
    sleeves = {i for i, row in enumerate(registration) if row[1] > .55}
    bodice = upper - sleeves
    fitted = [row[0] for row in registration]
    for _ in range(2):
        fitted = fit_bodice(fitted, [f for f in faces if all(i in bodice for i in f)],
                            source, bodice, sleeves, torso)
    fitted = ease_seams(fitted, source, upper, sleeves, front_panel)
    fitted = fit_clearance(fitted, skin, faces, minimum_gap=.009)
    return fitted, registration, bodice


def author_args(file_name, output, object_name, description):
    parser = argparse.ArgumentParser(description=description)
    parser.add_argument('--glb', type=Path, default=DOWNLOADS / file_name)
    parser.add_argument('--body', type=Path, default=DOWNLOADS / 'UMA_3.blend')
    parser.add_argument('--binding', type=Path)
    parser.add_argument('--output', type=Path, default=output / f'{object_name}_UMA3.blend')
    return parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])


if __name__ == '__main__':
    author_dress(author_args('High Priest White.glb', OUTPUT, OBJECT, __doc__), output=OUTPUT,
                 object_name=OBJECT, display_name='High Priest White', split_x=.055,
                 face_count=6235, fit=fit_high_priest_white)
