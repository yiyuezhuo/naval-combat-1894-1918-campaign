"""Construct the double-breasted reefer and cap on the fitted male naval block."""
from pathlib import Path
import sys
import bpy
import bmesh
import math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tools/Wardrobe/Jellicoe'))
import build as naval
naval.WORK=ROOT/'.artifacts/lapeyrere'

ys = [174,202,231,262,293,327]
rows = [135+(y-139)*338/298 for y in ys]
def column(xs):
    return lambda row: 296+(np.interp(row,rows,xs)-303)/.92
coat = naval.coat([column([271,271,273,275,277,282]), column([341,341,341,341,340,339])],rows)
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
            x=sign*(.177+.027*u)
            y=-.018+.066*t+.003*u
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
cap = naval.cap([])
# Reprofile the shared cap's eleven rings; keep the fitted band and visor at
# the hairline. The 1882 crown rises at the front and is almost cylindrical.
rings = [
    (.100,.134,1.895,.002),(.105,.137,1.903,.002),(.108,.141,1.922,.003),
    (.111,.144,1.941,.005),(.114,.149,1.954,.008),(.120,.154,1.970,.010),
    (.125,.158,1.982,.012),(.123,.156,1.993,.010),(.109,.137,2.002,.008),
    (.056,.070,2.010,.003),(.001,.001,2.012,0)]
for row,(rx,ry,z,slope) in enumerate(rings):
    for i in range(81):
        a=math.tau*i/80-math.pi
        cap.data.vertices[row*81+i].co=(rx*math.sin(a),.021-ry*math.cos(a),z+slope*math.cos(a))
        # The military cut stays visible at the nape, just below the band.
        if row < 4:
            cap.data.vertices[row*81+i].co.y += .006*max(0,-math.cos(a))
cap.data.update()
body=bpy.data.objects['Male neutral UMA3']
for obj in list(bpy.data.objects):
    if obj not in (coat,cap,body):bpy.data.objects.remove(obj,do_unlink=True)
for collection in list(body.users_collection):collection.objects.unlink(body)
bpy.context.scene.collection.objects.link(body)
body.hide_render=True;body.hide_set(True)
bpy.data.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/Wardrobe/NavyFrance/French service uniform.blend'),compress=True)
