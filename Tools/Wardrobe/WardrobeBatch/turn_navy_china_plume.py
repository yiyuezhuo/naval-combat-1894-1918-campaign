"""Turn the Chinese Navy Cap II plume toward the back in an authored blend."""

from pathlib import Path
import sys

import bpy
from math import cos, radians, sin
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_rose_dress import source_components

PLUME_ANGLE = 75.0


def hat_transform(xyz):
    crown = xyz[(xyz[:,2] > 1.865) & (xyz[:,2] < 1.946)]
    rear, front = crown[:,1].max(), crown[:,1].min()
    width = np.max(np.abs(crown[:,0]))
    matrix = np.diag([(width+.014)/.307, (rear-front+.038)/.620, .241])
    height = xyz[:,2].max()-.090
    center = np.array([.062*matrix[0,0], (front+rear)*.5, height+.204*matrix[2,2]])
    return matrix, center


def turn_plume(sex, xyz):
    reference = bpy.data.objects['Source Hat']
    source = [reference.matrix_world @ vertex.co for vertex in reference.data.vertices]
    reference.data.calc_loop_triangles()
    components = source_components(source, [tuple(t.vertices) for t in reference.data.loop_triangles])
    # The curved stem and hanging strands all extend below the brim. The
    # band, red crown, and knob stay seated in their original positions.
    plume = {i for ids in components if min(source[i].z for i in ids) < -.30 for i in ids}
    cap = bpy.data.objects[sex+' Hat']
    mesh = cap.data
    previous = cap.get('plume_angle_degrees', 0.0)
    if len(source) != len(mesh.vertices) or not 0 < len(plume) < len(source):
        raise ValueError('The Chinese cap does not match the supplied plume geometry.')
    if previous == PLUME_ANGLE:
        return
    matrix, center = hat_transform(xyz)
    pivot = center + matrix @ np.array([-.0422,.0013,0.])
    angle = radians(PLUME_ANGLE-previous)
    rotate = np.array([[cos(angle),-sin(angle),0.], [sin(angle),cos(angle),0.], [0.,0.,1.]])
    # Turn in the source's round plane so the reoriented tassel clears the
    # longer front-to-back radius of the fitted band. Preserve loop normals.
    transform = matrix @ rotate @ np.linalg.inv(matrix)
    normal_transform = np.linalg.inv(transform).T
    normals = []
    for loop, normal in zip(mesh.loops,mesh.corner_normals):
        n = np.array(normal.vector)
        if loop.vertex_index in plume:
            n = normal_transform @ n
        normals.append(n/np.linalg.norm(n))
    for i in plume:
        vertex = mesh.vertices[i]
        vertex.co = pivot + transform @ (np.array(vertex.co)-pivot)
    mesh.update()
    mesh.normals_split_custom_set(normals)
    cap['plume_angle_degrees'] = PLUME_ANGLE
    print(f'{cap.name}: turned {len(plume)} plume vertices to {PLUME_ANGLE:g} degrees')


if __name__ == '__main__':
    for sex in ('Female','Male'):
        body = bpy.data.objects[sex+' neutral UMA3']
        turn_plume(sex,np.array([body.matrix_world @ vertex.co for vertex in body.data.vertices]))
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath)
