"""Author outer skirt chains on a fitted wardrobe source. Pass the output blend after --."""
from pathlib import Path
import sys

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_rose_dress import source_components

# Edge azimuths are measured at the first long fold on each side of the opening.
GARMENTS = {
    'Licy_Dress': ('Licy_Filtered_OriginalClothing', 40, False),
    'White_Wolf_Dog_Dress': ('WhiteWolfDogDress', 63, False),
    'High_Priest_White': ('HighPriestWhite', 73, False),
    'Priest_Dress': ('PriestDress', 43, True),
    'Bride4_Dress': ('Bride4_Dress_OriginalClothing', 55, True),
    'ShionaSkirt2_Dress': ('Shiona_Skirt_2_OriginalClothing', 40, True),
}


def make_chain(obj, prefix, guides):
    rig = obj.find_armature()
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    parent = rig.data.edit_bones['Hips']
    names = []
    for j, head in enumerate(guides):
        bone = rig.data.edit_bones.new(prefix + str(j+1))
        bone.head = head
        bone.tail = guides[j+1] if j < 3 else head + .1*(head-guides[j-1])
        bone.parent = parent
        bone.use_connect = j > 0
        parent = bone
        names.append(bone.name)
    bpy.ops.object.mode_set(mode='OBJECT')
    return [obj.vertex_groups.new(name=n) for n in names]


def assign(obj, ids, q, columns, coordinate):
    for i, across in zip(ids, coordinate):
        v = obj.data.vertices[i]
        height = q[i, 2]
        top = columns[int(across)][0][0]
        free = np.clip((top+.015-height)/.14, 0, 1)
        free = free*free*(3-2*free)
        if free <= 0:
            continue
        weights = {g.group: g.weight*(1-free) for g in v.groups}
        lo = int(across)
        for col, share in ((lo, 1-across+lo), (lo+1, across-lo)):
            if share <= 0:
                continue
            heights, groups = columns[col]
            centers = np.r_[(heights[:-1] + heights[1:])*.5, heights[-1]]
            along = np.interp(-height, -centers, range(4))
            row = int(along)
            for j, frac in ((row, 1-along+row), (row+1, along-row)):
                if frac > 0:
                    g = groups[j].index
                    weights[g] = weights.get(g, 0) + free*share*frac
        for g in [g.group for g in v.groups]:
            obj.vertex_groups[g].remove([i])
        retained = sorted(weights.items(), key=lambda t: -t[1])[:4]
        total = sum(w for _, w in retained)
        for g, w in retained:
            if w > 0:
                obj.vertex_groups[g].add([i], w/total, 'REPLACE')


def rig(obj, slot, edge, closed):
    prefix = slot + 'Outer'
    if obj.find_armature().data.bones.get(prefix + 'Back1'):
        raise ValueError('Outer skirt already rigged')
    mesh = obj.data
    q = np.array([v.co[:] for v in mesh.vertices])
    mesh.calc_loop_triangles()
    faces = [list(t.vertices) for t in mesh.loop_triangles if max(q[list(t.vertices), 2]) < 1.19]
    parts = sorted(source_components(q, faces), key=len, reverse=True)
    main = parts[0]
    layers = [main]
    if obj.name in ('High_Priest_White', 'Bride4_Dress'):
        # Side drapes lie behind the front opening. The central tabard is separate.
        layers += [p for p in parts[1:] if len(p)>50 and min(q[p,2])<.7
                   and (min(q[p,0])>.09 or max(q[p,0])<-.09)]
    ids = [i for p in layers for i in p if not any('Panel' in obj.vertex_groups[g.group].name
                                                    and g.weight>0 for g in mesh.vertices[i].groups)]
    az = np.degrees(np.arctan2(q[:,0], .018-q[:,1])) % 360
    radius = np.hypot(q[:,0], q[:,1]-.018)
    layout = [(edge,'LeftEdge'), (96,'LeftSide'), (146,'LeftRear'), (180,'Back'),
              (214,'RightRear'), (264,'RightSide'), (360-edge,'RightEdge')]
    if closed:
        layout.insert(0, (0,'Front'))
    columns = []
    for a, label in layout:
        sel = np.array([i for i in ids if abs((az[i]-a+180)%360-180)<13])
        hem = np.percentile(q[sel,2],2)
        heights = np.linspace(1.16, hem, 4)
        guides = []
        for h in heights:
            take = sel[np.argsort(abs(q[sel,2]-h))[:max(5, min(25,len(sel)//8))]]
            r = np.median(radius[take])
            guides.append(np.array([np.sin(np.radians(a))*r, .018-np.cos(np.radians(a))*r, h]))
        columns.append((heights, make_chain(obj, prefix+label, guides)))
    angles = [a for a,_ in layout]
    if closed:
        angles.append(360)
        columns.append(columns[0])
    assign(obj, ids, q, columns, np.interp(az[ids], angles, range(len(columns))))
    if obj.name == 'Licy_Dress':
        # Two separate loose sash tails attach at the back of the waistband.
        tails = [p for p in parts[1:] if len(p)>50 and min(q[p,2])<.9 and min(q[p,1])>.1]
        assert len(tails)==2
        for p in tails:
            heights = np.linspace(q[p,2].max(), q[p,2].min(), 4)
            guides = [np.median(q[np.array(p)[np.argsort(abs(q[p,2]-h))[:7]]],axis=0) for h in heights]
            label = 'LeftRibbon' if q[p,0].mean()>0 else 'RightRibbon'
            assign(obj,p,q,[(heights,make_chain(obj,prefix+label,guides))],np.zeros(len(p)))
    mesh.update()


if __name__ == '__main__':
    obj, = [bpy.data.objects[n] for n in GARMENTS if n in bpy.data.objects]
    rig(obj, *GARMENTS[obj.name])
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(Path(sys.argv[sys.argv.index('--')+1]).resolve()))
