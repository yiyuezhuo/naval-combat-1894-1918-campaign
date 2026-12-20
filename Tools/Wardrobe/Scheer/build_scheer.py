"""Build Scheer's removable beard, decorated coat and cap on the neutral male fitting block."""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import tessellate_polygon

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent/'Jellicoe')]
from pattern import CREST
import build as naval

WORK = ROOT/'.artifacts/scheer'
naval.WORK = WORK
def facial_hair():
    # Retain the exact face topology and weights under the whiskers. This lets
    # the very thin shell follow lip and jaw animation without bridging the lips.
    head = json.loads((WORK/'male-head.json').read_text(encoding='utf-8-sig'))
    binding = json.loads(bpy.data.texts['UMA_SlotBinding.json'].as_string())
    matrices = json.loads(bpy.data.texts['Male neutral matrices'].as_string())
    transforms = {h: np.asarray(m['matrix']).reshape(4,4) for h,m in
                  zip(binding['boneNameHashes'],matrices) if m}
    names = {b['hash']: b['name'] for b in head['umaBones']}
    offsets = np.cumsum([0]+head['ManagedBonesPerVertex'])
    uv = np.array([(v['x'],v['y']) for v in head['uv']])
    tris = np.asarray(head['submeshes'][0]['triangles']).reshape(-1,3)
    shell = naval.Surface()
    lookup = {}
    for tri in tris:
        chart = uv[tri] * [640,-640] + [0,640]
        if (chart[:,0].max()<238 or chart[:,0].min()>403 or
            chart[:,1].max()<385 or chart[:,1].min()>565):
            continue
        for j in tri:
            if j in lookup: continue
            p = np.array([head['vertices'][j][k] for k in 'xyz'])
            n = np.array([head['normals'][j][k] for k in 'xyz'])
            u,v = uv[j]*[640,-640]+[0,640]
            tuft = math.exp(-((u-320)/21)**2)*np.clip((v-487)/46,0,1)
            p += n * (.0016+.0012*tuft)
            p[2] -= .0065*tuft
            weights = [(head['boneNameHashes'][e['m_BoneIndex']],e['m_Weight'])
                       for e in head['ManagedBoneWeights'][offsets[j]:offsets[j+1]]]
            weights=sorted(weights,key=lambda hw:-hw[1])[:4]
            total=sum(w for _,w in weights)
            weights=[(h,w/total) for h,w in weights if w>0]
            posed = sum(w*transforms[h] for h,w in weights) @ np.append(p,1)
            lookup[j]=shell.vert((-posed[0],-posed[2],posed[1]),[(names[h],w) for h,w in weights])
        order=tri[::-1]
        shell.face([lookup[j] for j in order],[(float(uv[j,0]),float(uv[j,1])) for j in order])
    obj=shell.mesh('FacialHair')
    mat=obj.data.materials[0]
    nodes=mat.node_tree.nodes
    mat.node_tree.links.new(next(n for n in nodes if n.type=='TEX_IMAGE').outputs['Alpha'],
                            nodes.get('Principled BSDF').inputs['Alpha'])
    return obj


def add_badge(cap):
    tree = BVHTree.FromPolygons([v.co for v in cap.data.vertices],
                                [tuple(p.vertices) for p in cap.data.polygons])
    patch = naval.Surface()
    pts = [Vector((x,y,0)) for x,y in CREST]
    lookup = {}
    def vertex(p):
        px,py = p.x,p.y
        key = (round(px,4),round(py,4))
        if key not in lookup:
            x=(px-251)*.00061
            z=1.943+(150-py)*.00061
            hit=tree.ray_cast(Vector((x,-.5,z)),Vector((0,1,0)),1)[0]
            hit.y-=.0016
            i=patch.vert(hit,[('Head',1)])
            lookup[key]=(i,(.5*(px-182)/138,.25*(1-(py-22)/135)))
        return lookup[key]
    def tessellate(a,b,c,depth):
        if depth:
            ab,bc,ca=(a+b)/2,(b+c)/2,(c+a)/2
            for t in [(a,ab,ca),(ab,b,bc),(ca,bc,c),(ab,bc,ca)]:
                tessellate(*t,depth-1)
            return
        row=[vertex(p) for p in (a,b,c)]
        pos=np.array([patch.p[i] for i,_ in row])
        if np.cross(pos[1]-pos[0],pos[2]-pos[0])[1]>0:row.reverse()
        patch.face([i for i,_ in row],[uv for _,uv in row])
    for i,j,k in tessellate_polygon([pts]):
        tessellate(pts[i],pts[j],pts[k],2)
    join_detail(cap,patch.mesh('PeakedCap'))


def join_detail(base,obj):
    obj.data.materials[0]=base.data.materials[0]
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True);base.select_set(True)
    bpy.context.view_layer.objects.active=base
    bpy.ops.object.join()


def tailored_details(coat):
    # Project the collar bow and both pocket flaps onto the actual weighted coat.
    tree = BVHTree.FromPolygons([v.co for v in coat.data.vertices],
                                [tuple(f.vertices) for f in coat.data.polygons])
    mesh = naval.Surface()
    pieces = [
        ((296,169),[(282,158),(291,160),(301,166),(304,172),(299,177),(286,177),(282,174)]),
        ((316,169),[(309,166),(317,161),(328,157),(328,173),(322,178),(310,174)]),
        ((305,170),[(300,164),(307,163),(311,166),(310,174),(305,177),(299,174)]),
        ((231,406),[(205,392),(253,391),(250,417),(247,421),(202,419)]),
        ((382,406),[(361,392),(398,390),(402,416),(370,421),(365,418)])]
    for part,(center,outline) in enumerate(pieces):
        rings=[]; tex={}
        for scale in (.02,.46,.88,1):
            ring=[]
            for point in outline:
                px,py=np.asarray(center)+(np.asarray(point)-center)*scale
                x=(px-305)/1.03/445
                old_y=130+(py-138)/359*345
                z=np.interp(old_y,[135,154,181,257,372,473],[1.754,1.69,1.61,1.44,1.19,.956])
                for attempt in range(16):
                    hit,normal,idx,_=tree.ray_cast(Vector((x,-.6,z)),Vector((0,1,0)),1)
                    if hit is not None:break
                    x*=.986
                if hit is None:raise ValueError("Could not fit tailoring detail")
                nearest=min(coat.data.polygons[idx].vertices,key=lambda k:(coat.data.vertices[k].co-hit).length)
                depth=(.003+.009*(1-scale**2)) if part<3 else (.004+.003*scale)
                if part==2:depth+=.004
                i=mesh.vert(hit+Vector((0,-depth,0)),naval.group_weights(coat,coat.data.vertices[nearest]))
                tex[i]=((296+(px-305)/1.03-185)/222,1-.75*(old_y-130)/345)
                ring.append(i)
            rings.append(ring)
        for a,b in zip(rings,rings[1:]):
            for i in range(len(a)):
                j=(i+1)%len(a);ids=[a[i],a[j],b[j],b[i]]
                q=np.asarray([mesh.p[k] for k in ids])
                if np.cross(q[1]-q[0],q[2]-q[0])[1]>0:ids.reverse()
                mesh.face(ids,[tex[k] for k in ids])
        mesh.face(rings[0],[tex[k] for k in rings[0]])
    join_detail(coat,mesh.mesh('ServiceCoat'))


columns = [296+(x-305)/1.03 for x in (277,345)]
rows = [130+(y-138)*345/359 for y in (258,292,325,358,392,427)]
coat = naval.coat(columns,rows)
tailored_details(coat)
cap = naval.cap([])
add_badge(cap)
beard = facial_hair()
body = bpy.data.objects['Male neutral UMA3']
for obj in list(bpy.data.objects):
    if obj not in (body,coat,cap,beard):bpy.data.objects.remove(obj,do_unlink=True)
for collection in list(body.users_collection):collection.objects.unlink(body)
bpy.context.scene.collection.objects.link(body)
body.hide_render=True
body.hide_set(True)
bpy.data.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/Wardrobe/Scheer/Reinhard Scheer.blend'),compress=True)

