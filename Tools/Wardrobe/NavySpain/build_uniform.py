"""Fit the reference coat and cap to the neutral male naval rig."""
from pathlib import Path
import sys
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/Wardrobe/Jellicoe'))
import build as naval
naval.WORK = ROOT / '.artifacts/cervera'
coat = naval.coat([296 + (x-249)/.83 for x in (227,277)],
                  [135 + (y-128)*338/272 for y in (158,179,201,224,248,271,295,318,341)])
for loop in coat.data.uv_layers.active.data:
    loop.uv.x*=.8

tree=BVHTree.FromPolygons([v.co for v in coat.data.vertices],[tuple(f.vertices) for f in coat.data.polygons])
detail=naval.Surface()
for sign in (-1,1):
    rows=[]
    for j in range(10):
        u=j/9
        row=[]
        for i in range(4):
            t=i/3
            x=sign*(.089+.136*u)
            y=-.016+.054*t+.023*u
            hit,normal,f,_=tree.ray_cast(Vector((x,y,1.84)),Vector((0,0,-1)),.42)
            if hit is None:raise ValueError("Shoulder board extends past the sleeve")
            v=min(coat.data.polygons[f].vertices,key=lambda k:(coat.data.vertices[k].co-hit).length)
            weights=naval.group_weights(coat,coat.data.vertices[v])
            idx=detail.vert(hit+Vector((0,0,.004)),weights)
            row.append((idx,(.801+.198*u,.877+.121*t)))
        rows.append(row)
    for a,b in zip(rows,rows[1:]):
        for i in range(3):
            quad=[a[i],b[i],b[i+1],a[i+1]]
            if sign<0: quad.reverse()
            detail.face([q[0] for q in quad],[q[1] for q in quad])
boards=detail.mesh('ServiceCoat')
boards.data.materials[0]=coat.data.materials[0]
bpy.ops.object.select_all(action='DESELECT')
boards.select_set(True);coat.select_set(True)
bpy.context.view_layer.objects.active=coat;bpy.ops.object.join()
cap=naval.cap([])
for vert in cap.data.vertices:
    p = vert.co
    fraction = max(0, min(1, (p.z-1.91)/.06))
    p.x *= 1-.055*fraction
    p.z = 1.904 + (p.z-1.904)*(.80 if p.z>1.904 else 1)
cap.data.update()
for poly in cap.data.polygons:
    if len(poly.vertices)>60 and poly.center.z>2.005:
        for loop in poly.loop_indices:cap.data.uv_layers.active.data[loop].uv=(.2,.14)
body=bpy.data.objects['Male neutral UMA3']
for obj in list(bpy.data.objects):
    if obj not in (coat,cap,body):bpy.data.objects.remove(obj,do_unlink=True)
for collection in list(body.users_collection):collection.objects.unlink(body)
bpy.context.scene.collection.objects.link(body)
body.hide_render=True;body.hide_set(True)
bpy.data.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/Wardrobe/NavySpain/Spanish service uniform.blend'),compress=True)
