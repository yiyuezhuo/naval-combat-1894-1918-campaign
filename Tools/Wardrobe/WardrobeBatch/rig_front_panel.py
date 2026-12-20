"""Run once on a fitted source to author its central tabard. Save to the path after --."""
import sys
from pathlib import Path

import bpy
import numpy as np

here = Path(__file__).resolve().parent
sys.path[:0] = [str(here), str(here.parents[1] / 'AnimeFemale')]
from author_rose_dress import source_components
from refit_white_wolf_dog_skirt import front_parts
from vesper_panel import bind_panel


def rig(dress, prefix):
    if dress.find_armature().data.bones.get(prefix + '1'):
        raise ValueError('This source already has its front panel rig')
    mesh = dress.data
    faces = [list(p.vertices) for p in mesh.polygons]
    source = [a.vector.copy() for a in mesh.attributes['source_position'].data]
    if prefix == 'WhiteWolfDogDressPanel':
        panel, bow = front_parts(source, faces)
        ids = set(panel).union(bow)
        heights = [1.20, 1.06, .76, .46, .16]
        depths = [-.108, -.120, -.124, -.128, -.132]
    elif prefix == 'HighPriestWhitePanel':
        ids = {i for part in source_components(source, faces)
               if min(source[i].x for i in part) > .22 and max(source[i].x for i in part) < .31
               and max(source[i].y for i in part) < -.054 for i in part}
        heights = [1.21, 1.06, .76, .46, .16]
        depths = [-.101, -.111, -.091, -.086, -.081]
    else:
        # The strip meets both outer panels at the sewn waistband. Split the
        # connectivity search just below that seam, including coincident UV edges.
        q = np.array([v.co[:] for v in mesh.vertices])
        lower_faces = [f for f in faces if max(q[f, 2]) < 1.16]
        ids, = [part for part in source_components(q, lower_faces)
                if len(part) > 100 and max(abs(q[part, 0])) < .10 and max(q[part, 1]) < -.10]
        heights = [1.135, 1.01, .84, .67, .50]
        depths = [-.117, -.137, -.139, -.141, -.143]
        # Remove the baked forward slope but keep the folds across the strip.
        for i in ids:
            v = mesh.vertices[i]
            v.co.y += float(np.interp(v.co.z, [.50, .63, .80, .945, 1.093, 1.135],
                                       [.105, .099, .070, .027, .0, .0]))
    bind_panel(dress, ids, prefix, heights, depths)


for name, prefix in [('White_Wolf_Dog_Dress', 'WhiteWolfDogDressPanel'),
                     ('High_Priest_White', 'HighPriestWhitePanel'), ('Licy_Dress', 'LicyFilteredPanel')]:
    if name in bpy.data.objects:
        rig(bpy.data.objects[name], prefix)
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=str(Path(sys.argv[sys.argv.index('--') + 1]).resolve()))
        break
else:
    raise ValueError('Expected a fitted White Wolf Dog, High Priest White or Licy source')
