"""Export the saved Rose Dress mesh and weights to the UMA3 slot format."""

import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector


ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AnimeFemale'))
from uma_bones import extend_rig

OUTPUT = ROOT / '.artifacts/wardrobe/WardrobeBatch/Rose_Dress'


def xyz(vector):
    return dict(zip('xyz', vector))


def render_thumbnail(dress, scene, output):
    # Called in background Blender. The authoring file is never saved here.
    for obj in scene.objects:
        obj.hide_render = obj != dress
    points = [dress.matrix_world @ vertex.co for vertex in dress.data.vertices]
    minimum = Vector(tuple(min(v[i] for v in points) for i in range(3)))
    maximum = Vector(tuple(max(v[i] for v in points) for i in range(3)))
    center = (minimum + maximum) * .5
    camera = bpy.data.objects.new('Dress thumbnail', bpy.data.cameras.new('Dress thumbnail'))
    scene.collection.objects.link(camera)
    camera.location = center + Vector((.35, -4., .10))
    camera.rotation_euler = (center - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = max(maximum - minimum) * 1.11
    scene.camera = camera
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'TEXTURE'
    scene.view_settings.view_transform = 'Standard'
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.resolution_x = scene.render.resolution_y = 128
    scene.render.resolution_percentage = 100
    scene.render.filepath = str(output / 'DressPreview.png')
    bpy.ops.render.render(write_still=True)


def export(object_name='Rose_Dress', output=OUTPUT):
    dress = bpy.data.objects[object_name]
    rig = bpy.data.objects['Root']
    mesh = dress.data
    mesh.calc_loop_triangles()
    uv_layer = mesh.uv_layers.active.data
    binding = json.loads(bpy.data.texts['UMA_SlotBinding.json'].as_string())
    bone_indices = extend_rig(dress, binding, ('WhiteWolfDogDressPanel', 'HighPriestWhitePanel',
                                             'WhiteWolfDogDressOuter', 'HighPriestWhiteOuter', 'PriestDressOuter'))
    groups = {g.index: g.name for g in dress.vertex_groups}
    positions, normals, uvs, triangles, counts, weights = [], [], [], [], [], []
    vertices = {}
    group_error = {}
    world = dress.matrix_world
    normal_transform = world.to_3x3().inverted().transposed()

    for face in mesh.loop_triangles:
        for loop_index in reversed(face.loops):
            i = mesh.loops[loop_index].vertex_index
            uv = tuple(uv_layer[loop_index].uv)
            normal = (normal_transform @ mesh.corner_normals[loop_index].vector).normalized()
            key = (i, uv, tuple(round(v, 6) for v in normal))
            if key not in vertices:
                vertices[key] = len(positions)
                x, y, z = world @ mesh.vertices[i].co
                if not all(math.isfinite(v) for v in (x, y, z, *uv)):
                    raise ValueError(f'Invalid coordinates at vertex {i}')
                positions.append(xyz((-x, y, z)))
                normals.append(xyz((-normal.x, normal.y, normal.z)))
                uvs.append(dict(zip('xy', uv)))
                assigned = sorted(((groups[g.group], g.weight) for g in mesh.vertices[i].groups
                                   if g.weight > 0), key=lambda item: -item[1])
                total = sum(w for _, w in assigned)
                if not 1 <= len(assigned) <= 4 or not math.isfinite(total) or total <= 0:
                    raise ValueError(f'Invalid weights at vertex {i}')
                counts.append(len(assigned))
                for name, weight in assigned:
                    index = bone_indices[name]
                    if name not in group_error:
                        raw = binding['bindPoses'][index]
                        inverse_bind = Matrix([[raw[f'e{r}{c}'] for c in range(4)] for r in range(4)])
                        unity = inverse_bind.inverted().translation
                        blender = rig.matrix_world @ rig.data.bones[name].head_local
                        error = (Vector((-blender.x, blender.y, blender.z)) - unity).length
                        if error > .0001:
                            raise ValueError(f'Unity bind-pose mismatch for {name}: {error:.6f} m')
                        group_error[name] = error
                    weights.append({'m_BoneIndex': index, 'm_Weight': weight / total})
            triangles.append(vertices[key])

    binding.update(vertices=positions, normals=normals, uv=uvs, vertexCount=len(positions),
                   ManagedBonesPerVertex=counts, ManagedBoneWeights=weights,
                   submeshes=[dict(smtID=0, lodRanges=[dict(offset=0, count=len(triangles))],
                                   triangles=triangles)], subMeshCount=1)
    output.mkdir(parents=True, exist_ok=True)
    (output / 'Dress-weighted.json').write_text(json.dumps(binding), encoding='utf-8')
    image, = (node.image for node in mesh.materials[0].node_tree.nodes
              if node.type == 'TEX_IMAGE' and node.image and node.image.packed_file)
    (output / 'BaseColor.png').write_bytes(image.packed_file.data)
    print(f'{object_name} slot: {len(positions)} vertices, {len(triangles)//3} triangles, '
          f'{len(group_error)} weighted bones, max bind-head difference {max(group_error.values()):.7f} m')
    render_thumbnail(dress, bpy.context.scene, output)


if __name__ == '__main__':
    export()
