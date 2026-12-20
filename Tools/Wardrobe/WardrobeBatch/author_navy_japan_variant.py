"""Fit the supplied second Japanese Navy uniform to the neutral UMA3 avatars."""

from pathlib import Path
import sys

import bpy
from mathutils import Vector
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_japan import author_args, author_outfit, bind_point, fit_jacket_over_trousers, fit_uniform, side_name
from author_rose_dress import ROOT, smooth

OUTPUT = ROOT / '.artifacts/wardrobe/NavyJapanVariant'
BLEND = 'Japanese_Navy_Uniform_II_UMA3.blend'
FILES = {'Uniform': 'Navy_Uniform_Japan_2.glb'}


def fit_second_uniform(source, faces, body, male):
    # The second jacket has a deeper front, a narrower back at the waist,
    # and a shallower sleeve opening. Register those sections to the shared
    # neutral jacket fit before adjusting clearance against each body.
    levels = [-.244, -.18, -.12, -.065, -.015, .032, .076, .114, .155, .185, .245]
    back_offsets = [.004, .005, .010, .019, .023, .018, .013, .005, -.002, -.003, -.002]
    registered = []
    for x, y, z in source:
        width = abs(x)
        arm = smooth((width-.123)/.075)*smooth((z-.036)/.045)
        depth = y + np.interp(z,levels,back_offsets)*smooth((y-.008)/.067)
        depth += .003*(1-smooth((y+.046)/.063))*smooth((z+.09)/.142)
        torso = Vector((x,depth,z))
        sleeve_depth = y+np.interp(width,[.14,.22,.31,.47],[.009,.012,.012,.009])
        sleeve_height = z-np.interp(width,[.14,.25,.36,.47],[.004,.005,.004,.001])
        registered.append(torso.lerp(Vector((x,sleeve_depth,sleeve_height)),arm))
    points, arms = fit_uniform(registered, faces, body, male)
    # Give the underarm gusset room where the torso and sleeve widths meet.
    # Keep the correction local so it cannot lift the shoulder silhouette.
    for point in points:
        width = abs(point.x)
        offset = width-abs(body.bones['LeftArm'].x)
        influence = smooth((offset+.047)/.044)*(1-smooth((offset-.038)/.072))
        influence *= smooth((point.z-1.460)/.060)*(1-smooth((point.z-1.557)/.095))
        point.y += (point.y-.062)*(.34 if male else .15)*influence
        point.z -= (.032 if male else .013)*influence*(1-smooth((point.z-1.537)/.064))
    return points, arms


def overlap_trousers(sex, _body):
    trousers_name = sex+' Bottom'
    path = ROOT/'ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend'
    with bpy.data.libraries.load(str(path)) as (_, data):
        data.objects = [trousers_name]
    trousers, = data.objects
    try:
        fit_jacket_over_trousers(bpy.data.objects[sex+' Uniform'], trousers)
    finally:
        mesh = trousers.data
        bpy.data.objects.remove(trousers)
        if mesh.users == 0:
            bpy.data.meshes.remove(mesh)


def bind_second_uniform(part, position, source, body, allowed, arm):
    weights = bind_point(part, position, source, body, allowed, arm)
    width = abs(source.x)
    use_joint = smooth((width-.090)/.046)*(1-smooth((width-.241)/.094))
    use_joint *= smooth((source.z+.014)/.076)
    # Use a continuous cloth binding across the armhole. Nearest skin
    # triangles can switch between the torso and sleeve in the armpit.
    upper_arm = smooth((width-.083)/.153)*smooth((source.z+.040)/.124)
    shoulder = 1.12*upper_arm*(1-upper_arm)
    side = side_name(source.x)
    joint = {'Spine1': (1-upper_arm)*(1-shoulder), side+'Shoulder': shoulder,
             side+'Arm': upper_arm*(1-shoulder)}
    combined = {name: weight*(1-use_joint) for name,weight in weights}
    for name, weight in joint.items():
        combined[name] = combined.get(name,0.)+weight*use_joint
    return sorted(combined.items(), key=lambda pair: (-pair[1],pair[0]))[:4]


if __name__ == '__main__':
    args = author_args(OUTPUT, BLEND, __doc__)
    author_outfit(args, FILES, {'Uniform': fit_second_uniform}, bind_second_uniform, finish_fit=overlap_trousers)
