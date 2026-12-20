"""Construct the single-breasted tunic and shoulder boards on the fitted male naval block."""
from pathlib import Path
import sys
import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tools/Wardrobe/Jellicoe'))
import build as naval
naval.WORK=ROOT/'.artifacts/dewey'

coat=naval.coat((296,),[135+(y-121)*338/281 for y in (148,180,215,251,290,327)])
# This tunic finishes in a single open sleeve. The fitting block also contains
# two separate shirt cuffs which would protrude through that opening.
cuffs = [i for group in naval.components(coat) if
         all(abs(coat.data.vertices[i].co.x)>.57 for i in group) for i in group]
bm=bmesh.new()
bm.from_mesh(coat.data)
bm.verts.ensure_lookup_table()
bmesh.ops.delete(bm,geom=[bm.verts[i] for i in cuffs],context='VERTS')
bm.to_mesh(coat.data)
bm.free()
coat.data.update()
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
for poly in cap.data.polygons:
    if len(poly.vertices)>60 and poly.center.z>2.03:
        for loop in poly.loop_indices:cap.data.uv_layers.active.data[loop].uv=(.2,.14)
trousers=naval.pants()
for vertex in trousers.data.vertices:
    p=vertex.co
    amount=max(0,min(1,(.19-p.z)/.10))
    if amount:
        centre=.225 if p.x>0 else -.225
        p.x+=(p.x-centre)*.10*amount
        p.y+=(p.y-.058)*.10*amount
trousers.data.update()
body=bpy.data.objects['Male neutral UMA3']
for obj in list(bpy.data.objects):
    if obj not in (coat,cap,trousers,body):bpy.data.objects.remove(obj,do_unlink=True)
for collection in list(body.users_collection):collection.objects.unlink(body)
bpy.context.scene.collection.objects.link(body)
body.hide_render=True;body.hide_set(True)
bpy.data.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/Wardrobe/NavyUS/Summer service uniform.blend'),compress=True)
