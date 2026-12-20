"""Construct Revel’s concealed-front tunic, shoulder boards, cap and trousers on the fitted male naval block."""
from pathlib import Path
import sys
import bpy
import bmesh
import math
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tools/Wardrobe/Jellicoe'))
import build as naval
naval.WORK=ROOT/'.artifacts/revel'

coat = naval.coat((), ())
# Remove the spare shirt cuff rings from the base; this coat ends in dark braid.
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
        axis_x=sign*(.084+.142*u)
        axis_y=.000+.018*u
        axis_hit,_,axis_face,_=tree.ray_cast(Vector((axis_x,axis_y,1.84)),Vector((0,0,-1)),.42)
        nearest=min(coat.data.polygons[axis_face].vertices,key=lambda k:(coat.data.vertices[k].co-axis_hit).length)
        weights=naval.group_weights(coat,coat.data.vertices[nearest])
        for i in range(4):
            t=i/3
            x=sign*(.084+.142*u)
            width=(.032+.009*u)*math.sqrt(max(.018,1-(min(0,u-.10)/.10)**2))
            y=.000+.018*u+(t-.5)*width
            hit,normal,f,_=tree.ray_cast(Vector((x,y,1.84)),Vector((0,0,-1)),.42)
            if hit is None:raise ValueError("Shoulder board extends past the sleeve")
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
# This peaked cap has a broad flat crown, a narrower cylindrical band,
# and a distinct overhang at the front, as seen in the portrait.
rings = [
    (.100,.134,1.895,.002),(.105,.137,1.903,.002),(.110,.142,1.922,.003),
    (.112,.146,1.940,.005),(.115,.148,1.953,.007),(.136,.163,1.966,.009),
    (.139,.164,1.978,.010),(.130,.153,1.985,.009),(.109,.135,1.995,.007),
    (.056,.070,2.005,.003),(.001,.001,2.008,0)]
for row,(rx,ry,z,slope) in enumerate(rings):
    for i in range(81):
        a=math.tau*i/80-math.pi
        cap.data.vertices[row*81+i].co=(rx*math.sin(a),.021-ry*math.cos(a),z+slope*math.cos(a))
        # The military cut stays visible at the nape, just below the band.
        if row < 4:
            cap.data.vertices[row*81+i].co.y += .006*max(0,-math.cos(a))
cap.data.update()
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
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/Wardrobe/NavyItaly/Italian service uniform.blend'),compress=True)
