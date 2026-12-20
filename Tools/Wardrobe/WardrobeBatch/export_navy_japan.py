"""Export the saved, neutral-fitted Navy Japan meshes as UMA3 wardrobe slots."""

import json
from pathlib import Path
import sys

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_japan import OUTPUT, PARTS, SEXES
from export_rose_dress import render_thumbnail, xyz


def unity_vector(vector):
    x, y, z = vector
    return np.array((-x, z, -y), dtype=float)


def export_mesh(obj, binding, matrices, indices, path):
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv_data = mesh.uv_layers.active.data
    group_names = {group.index: group.name for group in obj.vertex_groups}
    # A race's neutral build already contains its DNA bone pose. Undo the
    # blended bone transform using the same weights UMA will use at runtime.
    vertices, transforms, weights = [], [], []
    for vertex in mesh.vertices:
        assigned = [(indices[group_names[g.group]], g.weight)
                    for g in vertex.groups if g.weight > 0.]
        total = sum(w for _, w in assigned)
        if not 1 <= len(assigned) <= 4 or not np.isfinite(total) or total <= 0:
            raise ValueError(f'{obj.name} has invalid weights at {vertex.index}')
        assigned = [(i, weight/total) for i, weight in assigned]
        matrix = sum((matrices[i]*weight for i, weight in assigned), np.zeros((4, 4)))
        posed = unity_vector(obj.matrix_world @ vertex.co)
        unposed = np.linalg.solve(matrix, np.append(posed, 1.))[:3]
        if not np.all(np.isfinite(unposed)):
            raise ValueError(f'{obj.name} has invalid coordinates at {vertex.index}')
        vertices.append(unposed)
        weights.append(assigned)
        transforms.append(matrix[:3,:3].T)

    normals, positions, uvs, counts, packed_weights, triangles = [], [], [], [], [], []
    lookup = {}
    normal_transform = obj.matrix_world.to_3x3().inverted().transposed()
    for triangle in mesh.loop_triangles:
        for loop in reversed(triangle.loops):
            v = mesh.loops[loop].vertex_index
            uv = tuple(uv_data[loop].uv)
            normal = transforms[v] @ unity_vector(normal_transform @ mesh.corner_normals[loop].vector)
            normal /= np.linalg.norm(normal)
            key = (v, uv, tuple(np.round(normal, 6)))
            if key not in lookup:
                lookup[key] = len(positions)
                positions.append(xyz(vertices[v].tolist()))
                normals.append(xyz(normal.tolist()))
                uvs.append(dict(zip('xy', uv)))
                counts.append(len(weights[v]))
                packed_weights.extend({'m_BoneIndex': i, 'm_Weight': w} for i, w in weights[v])
            triangles.append(lookup[key])
    path.write_text(json.dumps(dict(binding, vertices=positions, normals=normals, uv=uvs,
        vertexCount=len(positions), ManagedBonesPerVertex=counts, ManagedBoneWeights=packed_weights,
        subMeshCount=1, submeshes=[{'smtID': 0, 'triangles': triangles,
        'lodRanges': [{'offset': 0, 'count': len(triangles)}]}])), encoding='utf-8')
    print(f'{obj.name}: {len(positions)} exported vertices, {len(triangles)//3} triangles')


def main(output=OUTPUT, parts=PARTS):
    binding = json.loads(bpy.data.texts['UMA_SlotBinding.json'].as_string())
    names = {b['hash']: b['name'] for b in binding['umaBones']}
    indices = {names[h]: i for i, h in enumerate(binding['boneNameHashes']) if h in names}
    matrices = {}
    for sex in SEXES:
        entries = json.loads(bpy.data.texts[sex + ' neutral matrices'].as_string())
        matrices[sex] = np.array([e['matrix'] if e else [0.]*16 for e in entries]).reshape(-1,4,4)
    scene = bpy.context.scene
    scene.display.shading.studiolight_rotate_z = .20
    for part in parts:
        folder = output / part
        folder.mkdir(parents=True, exist_ok=True)
        for sex in SEXES:
            export_mesh(bpy.data.objects[sex + ' ' + part], binding, matrices[sex], indices, folder/f'{sex}.json')
        garment = bpy.data.objects['Female ' + part]
        image = next(node.image for node in garment.data.materials[0].node_tree.nodes if node.type == 'TEX_IMAGE')
        texture = folder/'BaseColor.png'
        packed = image.packed_file.data
        if packed.startswith(b'\x89PNG\r\n\x1a\n'):
            texture.write_bytes(packed)
        else:
            image.file_format = 'PNG'
            image.save(filepath=str(texture))
        render_thumbnail(garment, scene, folder)


if __name__ == '__main__':
    main()
