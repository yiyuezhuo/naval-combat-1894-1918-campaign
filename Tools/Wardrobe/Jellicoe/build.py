"""Build the male officer's uniform on the project's fitted male naval clothing block."""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

ROOT=Path(__file__).resolve().parents[3]
WORK=ROOT/'.artifacts/jellicoe'
SOURCE=ROOT/'ArtSource/Wardrobe/Jellicoe'
TAU=2*math.pi
sin,cos=math.sin,math.cos


def components(obj):
    # The source duplicates vertices across its UV seams.
    points=[tuple(round(n,5) for n in v.co) for v in obj.data.vertices]
    roots=list(range(len(points)))
    def parent(i):
        while roots[i]!=i:
            roots[i]=roots[roots[i]]
            i=roots[i]
        return i
    first={}
    for i,p in enumerate(points):roots[i]=first.setdefault(p,i)
    for edge in obj.data.edges:
        i,j=edge.vertices
        roots[parent(i)]=parent(j)
    groups={}
    for i in range(len(points)):groups.setdefault(parent(i),set()).add(i)
    return sorted(groups.values(),key=len,reverse=True)


def group_weights(obj,vertex):
    return [(obj.vertex_groups[g.group].name,g.weight) for g in vertex.groups if g.weight>0]


class Surface:
    def __init__(self):
        self.p=[]; self.w=[]; self.faces=[]; self.uv=[]
    def vert(self,p,w):
        self.p.append(tuple(p)); self.w.append(w)
        return len(self.p)-1
    def face(self,ids,uv):
        self.faces.append(tuple(ids)); self.uv.extend(uv)
    def mesh(self,name):
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata(self.p,[],self.faces)
        mesh.update()
        obj=bpy.data.objects.new(name,mesh)
        bpy.context.scene.collection.objects.link(obj)
        uv=mesh.uv_layers.new(name='Service dress')
        uv.data.foreach_set('uv',np.array(self.uv,'float32').ravel())
        for i,row in enumerate(self.w):
            for bone,w in row:
                g=obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)
                g.add([i],w,'REPLACE')
        for poly in mesh.polygons:poly.use_smooth=True
        sys.path.insert(0,str(ROOT/'Tools/Wardrobe/WardrobeBatch'))
        from author_high_priest_white import smooth_uv_normals
        smooth_uv_normals(mesh)
        im=bpy.data.images.load(str(WORK/(name+'.png')))
        im.pack()
        mat=bpy.data.materials.new(name);mat.use_nodes=True
        node=mat.node_tree.nodes.new('ShaderNodeTexImage');node.image=im
        bs=mat.node_tree.nodes.get('Principled BSDF')
        mat.node_tree.links.new(node.outputs['Color'],bs.inputs['Base Color'])
        bs.inputs['Roughness'].default_value=.82
        mat.node_tree.nodes.active=node
        mesh.materials.append(mat)
        return obj


def unwrap(us):
    if max(us)-min(us)>.5: return [u+1 if u<.5 else u for u in us]
    return us


def coat(button_columns=(267.5,331), button_rows=(251,289,328,366)):
    block=bpy.data.objects['Male Uniform']
    groups=components(block)
    selected=groups[0] | groups[2] | groups[3]
    s=Surface(); lookup={}
    trousers=bpy.data.objects['Male Bottom']
    tree=KDTree(len(trousers.data.vertices))
    for v in trousers.data.vertices: tree.insert(v.co,v.index)
    tree.balance()
    for v in block.data.vertices:
        if v.index not in selected:continue
        x,y,z=v.co
        lower=np.clip((1.29-z)/.184,0,1) if abs(x)<.229 else 0
        x*=1+.132*lower
        y=.025+(y-.025)*(1+.165*lower)
        z-=.150*lower
        weights=group_weights(block,v)
        follow=float(np.clip((1.19-z)/.23,0,1))**.77
        if follow:
            # Below the iliac crest the longer coat travels with the covered
            # upper thigh. Blend up to the original spine/hip tailoring at the waist.
            pos=Vector((x,y,z))
            nearby=tree.find_n(pos,8)
            masses=[1/(.006+d)**2 for _,_,d in nearby]
            blended={n:w*(1-follow) for n,w in weights}
            for (_,i,_),mass in zip(nearby,masses):
                for n,w in group_weights(trousers,trousers.data.vertices[i]):
                    blended[n]=blended.get(n,0)+follow*w*mass/sum(masses)
            best=sorted(blended.items(),key=lambda item:-item[1])[:4]
            weights=[(n,w/sum(v for _,v in best)) for n,w in best]
        lookup[v.index]=s.vert((x,y,z),weights)
    x_scale=445.
    zz=[.956,1.19,1.44,1.61,1.69,1.754]
    yy=[473,372,257,181,154,135]
    def torso_uv(x,z):
        return ((296+x*x_scale-185)/222,1-(np.interp(z,zz,yy)-130)/345*.75)
    shoulder=np.array([.209,.063,1.63]);wrist=np.array([.623,.071,1.245])
    axis=wrist-shoulder
    for poly in block.data.polygons:
        if not all(i in lookup for i in poly.vertices):continue
        ids=[lookup[i] for i in poly.vertices]
        ps=np.array([s.p[i] for i in ids]);x,y,z=ps.mean(0)
        if abs(x)>.25 or (abs(x)>.207 and z>1.23 and abs(x)>(1.625-z)*.55+.208):
            side=1 if x>0 else -1
            uvs=[]
            for ix,iy,iz in ps:
                pt=np.array([abs(ix),iy,iz]);t=np.dot(pt-shoulder,axis)/np.dot(axis,axis)
                t=np.clip(t,0,1)
                across=pt-(shoulder+t*axis)
                a=math.atan2(across[0]*.68+across[2]*.73,-across[1])
                uvs.append((.5+a/TAU,t))
            us=unwrap([u for u,t in uvs])
            # The back seam crosses only plain fabric; clamp to its nearest border.
            if max(us)>1: us=[0.998 for _ in us]
            uv=[(.002+.495*u,.248-.245*t) for u,(_,t) in zip(us,uvs)]
        elif y<.055 and abs(x)<.249:
            uv=[tuple(np.clip(torso_uv(ix,iz),(.002,.252),(.998,.998))) for ix,iy,iz in ps]
        else:
            uv=[(.505+.241*np.clip((ix+.28)/.56,0,1),.002+.243*np.clip((iz-.95)/.81,0,1)) for ix,iy,iz in ps]
        s.face(ids,uv)
    # Place domed brass buttons on the fitted surface, following its weights.
    tree=BVHTree.FromPolygons(s.p,s.faces)
    for column in button_columns:
        for py in button_rows:
            px = column(py) if callable(column) else column
            x=(px-296)/x_scale; z=np.interp(py,yy[::-1],zz[::-1])
            hit,normal,fi,_=tree.ray_cast(Vector((x,-.5,z)),Vector((0,1,0)),.6)
            weights=s.w[min(s.faces[fi],key=lambda k:(Vector(s.p[k])-hit).length)]
            n=normal.normalized()
            if n.y>0:n=-n
            across=Vector((1,0,0));across=(across-n*n.dot(across)).normalized()
            up=n.cross(across)
            rings=[]; tex={}
            for r,depth in [(1.,.001),(1.,.004),(.80,.008),(.38,.011),(.025,.012)]:
                ring=[]
                for i in range(16):
                    a=TAU*i/16
                    k=s.vert(hit+n*depth+.014*r*(across*cos(a)+up*sin(a)),weights)
                    tex[k]=(.875+.12*r*cos(a),.125+.12*r*sin(a));ring.append(k)
                rings.append(ring)
            for lo,hi in zip(rings,rings[1:]):
                for i in range(16):
                    j=(i+1)%16;ids=(lo[i],lo[j],hi[j],hi[i]);s.face(ids,[tex[k] for k in ids])
            s.face(rings[-1],[tex[k] for k in rings[-1]])
    return s.mesh('ServiceCoat')


def cap(crest_outline=None):
    s=Surface(); weights=[('Head',1.0)]
    # Front-to-back slope keeps the cap clear of both the eyes and the short hair.
    levels=[(.099,.133,1.895,.002,.78),(.105,.137,1.903,.003,.74),
        (.109,.142,1.934,.004,.56),(.118,.151,1.946,.005,.46),
        (.142,.166,1.958,.007,.37),(.151,.171,1.978,.008,.27),
        (.150,.170,2.000,.009,.22),(.133,.153,2.012,.006,.13),
        (.100,.117,2.031,.004,.075),(.040,.050,2.040,.002,.02),(.001,.001,2.042,.001,.005)]
    rows=[]
    for rx,ry,z,tilt,v in levels:
        rows.append([s.vert((rx*sin(a),.021-ry*cos(a),z+tilt*cos(a)),weights)
                     for a in np.linspace(-math.pi,math.pi,81)])
    for j,(lo,hi) in enumerate(zip(rows,rows[1:])):
        for i in range(80):
            ids=(lo[i],lo[i+1],hi[i+1],hi[i])
            uv=[(k/80,1-.5*levels[r][4]) for k,r in [(i,j),(i+1,j),(i+1,j+1),(i,j+1)]]
            s.face(ids,uv)
    s.face(rows[-1],[(.78,.125)]*81)
    s.face(rows[0][::-1],[(.78,.125)]*81)
    # Actual patent peak: chart follows its curved top rather than stamping
    # the gold oak leaves onto the near-vertical hatband.
    peak=[]
    for i in range(49):
        a=np.interp(i,[0,48],[-1.27,1.27]); f=max(0,cos(a/1.27*math.pi/2))
        row=[]
        for t in (0,.26,.66,1,1,.66,.26,0):
            under=len(row)>=4
            row.append(s.vert(((.105+.016*t*f)*sin(a),.021-(.139+.052*t*f)*cos(a),
                1.908-.006*cos(a)-.020*t*f-(.004 if under else 0)),weights))
        peak.append(row)
    for i in range(48):
        for j in range(7):
            ids=(peak[i][j],peak[i+1][j],peak[i+1][j+1],peak[i][j+1])
            ts=(0,.26,.66,1,1,.66,.26,0)
            uv=[(.5+.496*sin(np.interp(k,[0,48],[-1.52,1.52])),.497-.243*ts[n])
                for k,n in [(i,j),(i+1,j),(i+1,j+1),(i,j+1)]]
            if j>=3:uv=[(.78,.10)]*4
            s.face(ids[::-1],uv[::-1])
    # Trace the reference crest and drape it onto the curved front of the cap.
    border=[(197,45),(202,39),(211,38),(215,30),(223,30),(226,36),(238,37),(242,45),
        (238,57),(231,66),(235,73),(245,62),(252,59),(253,73),(261,65),(261,82),
        (270,80),(267,96),(260,106),(270,106),(262,116),(243,123),(220,128),
        (200,124),(181,120),(167,112),(174,108),(166,99),(164,83),(173,85),
        (169,72),(181,78),(181,64),(194,73),(204,78),(206,65)]
    if crest_outline is not None:
        border=crest_outline
    if not border:
        return s.mesh('PeakedCap')
    tex={}; layers=[]
    for scale in (.015,.35,.72,1):
        ring=[]
        for bx,by in border:
            px=219+(bx-219)*scale; py=87+(by-87)*scale
            x=(px-219)*.00069; z=1.945+(128-py)*.00070
            radii=np.array([(h+tilt,rx,ry) for rx,ry,h,tilt,_ in levels])
            rx=np.interp(z,radii[:,0],radii[:,1]);ry=np.interp(z,radii[:,0],radii[:,2])
            y=.021-ry*math.sqrt(max(0,1-(x/rx)**2))-.0017-.0013*(1-scale)
            k=s.vert((x,y,z),weights);ring.append(k)
            tex[k]=(.5*(px-158)/120,.25*(1-(py-22)/111))
        layers.append(ring)
    for inn,out in zip(layers,layers[1:]):
        for i in range(len(border)):
            j=(i+1)%len(border);ids=(inn[i],inn[j],out[j],out[i])
            s.face(ids,[tex[k] for k in ids])
    s.face(layers[0][::-1],[tex[k] for k in layers[0][::-1]])
    return s.mesh('PeakedCap')


def pants():
    o=bpy.data.objects['Male Bottom'];s=Surface()
    # Retain the neutral fit at the knee and seat. Give the lower leg the
    # straight fall and slight break over the laced shoe visible in the photo.
    coords=[]
    for v in o.data.vertices:
        x,y,z=v.co
        cx=np.interp(z,[.1,.36,.62,.83,1.05],[.219,.2,.146,.133,.115])
        cy=np.interp(z,[.1,.4,.62,.85,1.05],[.061,.056,.034,.028,.034])
        a=math.atan2(abs(x)-cx,-(y-cy))
        widen=np.clip((.55-z)/.45,0,1)
        x=np.sign(x)*(cx+(abs(x)-cx)*(1+.43*widen))
        y=cy+(y-cy)*(1+.20*widen)
        z-=.025*widen
        s.vert((x,y,z),group_weights(o,v))
        coords.append((.5+a/TAU,np.clip((z-.073)/.91,0,1)))
    # The original narrow hem has a ragged edge. Cut both legs at the lower
    # shin, then continue the actual boundary down over the shoe and turn it in.
    cut=.20; out=Surface()
    def interpolate(p,q,f):
        values={}
        for name,w in s.w[p]:values[name]=w*(1-f)
        for name,w in s.w[q]:values[name]=values.get(name,0)+w*f
        nearest=sorted(values.items(),key=lambda e:-e[1])[:4]
        total=sum(w for _,w in nearest)
        return [(n,w/total) for n,w in nearest if w>0]
    def panel(ids,chart):
        us=unwrap([v[0] for v in chart])
        out.face(ids,[(u,.005+.99*v[1]) for u,v in zip(us,chart)])
    for face in o.data.polygons:
        ids=list(face.vertices);points=[];cut_edge=[]
        for j,k in zip(ids,ids[1:]+ids[:1]):
            p,q=np.array(s.p[j]),np.array(s.p[k])
            if p[2]>=cut:points.append((out.vert(p,s.w[j]),coords[j]))
            if (p[2]>=cut)==(q[2]>=cut):continue
            f=(cut-p[2])/(q[2]-p[2]);v=p+(q-p)*f
            w=interpolate(j,k,f);i=out.vert(v,w)
            uu=unwrap([coords[j][0],coords[k][0]])
            chart=((uu[0]+(uu[1]-uu[0])*f)%1,(cut-.073)/.91)
            points.append((i,chart))
            cut_edge.append((i,v,w,chart))
        if len(points)>=3:panel([i for i,_ in points],[uv for _,uv in points])
        if len(cut_edge)!=2:continue
        strips=[]
        for i,v,w,chart in cut_edge:
            side=1 if v[0]>0 else -1
            az=math.atan2(abs(v[0])-.216,-(v[1]-.062))
            ring=[(i,chart)]
            for t,rx,ry,z,sock in [(.60,.071,.084,.119,False),(1,.074,.091,.064,False),
                                    (1,.071,.087,.065,False),(1,.045,.062,.074,True),
                                    (1,.050,.069,.043,True)]:
                center=.225+.010*cos(az)
                target=np.array([side*(center+rx*sin(az)),.058-ry*cos(az),z+.010*cos(az)])
                pos=v+(target-v)*t;pos[2]=target[2]
                shoe=(.63 if sock else .40)*t
                weights={n:a*(1-shoe) for n,a in w}
                foot=('Left' if side>0 else 'Right')+'Foot'
                weights[foot]=weights.get(foot,0)+shoe
                best=sorted(weights.items(),key=lambda e:-e[1])[:4]
                idx=out.vert(pos,[(n,a/sum(pair[1] for pair in best)) for n,a in best])
                ring.append((idx,(chart[0],.02 if sock else max(.006,(pos[2]-.073)/.91))))
            strips.append(ring)
        for j in range(len(strips[0])-1):
            row=[strips[0][j],strips[1][j],strips[1][j+1],strips[0][j+1]]
            ids=[i for i,_ in row]
            pts=np.array([out.p[i] for i in ids])
            radial=pts.mean(0)-[np.sign(pts[0,0])*.223,.058,pts[:,2].mean()]
            if np.dot(np.cross(pts[1]-pts[0],pts[2]-pts[0]),radial)<0:row.reverse()
            panel([i for i,_ in row],[uv for _,uv in row])
    # Restore shared vertices on the cut panels before calculating normals.
    import bmesh
    obj=out.mesh('ServiceTrousers')
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.000005)
    bm.to_mesh(obj.data);bm.free();obj.data.update()
    return obj



if __name__ == "__main__":
    body=bpy.data.objects['Male neutral UMA3']
    pieces=[coat(),cap(),pants()]
    for o in list(bpy.data.objects):
        if o!=body and o not in pieces:bpy.data.objects.remove(o,do_unlink=True)
    for c in list(body.users_collection):c.objects.unlink(body)
    bpy.context.scene.collection.objects.link(body)
    body.hide_render=True
    body.hide_set(True)
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'John Jellicoe.blend'),compress=True)

