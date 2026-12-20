"""Reconstruct the three Anime Female hairstyles from the race head and the original Bride 4 hair."""
from pathlib import Path
import math
import struct
import zlib

import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

ROOT = Path.cwd()
ASSETS = ROOT / "Assets/AnimeFemale"
RIG = bpy.data.objects["Root"]
TAU = 2 * math.pi


def smooth(value):
    value = np.clip(value, 0, 1)
    return value * value * (3 - 2 * value)


def strand_atlas(name, dark, mid, light, accent=None):
    """Cross-strand pigment and height-based specular bands in a double-sided color atlas."""
    h, w = 512, 512
    y, x = np.mgrid[:h, :w]
    v = 1 - y / (h-1)
    u = np.clip((x / (w-1)-.01)/.73, 0, 1)
    ridge = np.sin(np.pi*u)**.52
    grain = .025*np.cos(33*np.pi*u+1.4*np.sin(v*9)) + .025*np.sin(11*np.pi*u-v*4)
    tip = np.exp(-((v-.83-.018*np.cos(u*9))/.029)**2) * (.35+.65*ridge)
    shade = np.clip(.18+.59*ridge+.12*v+grain,0,1)
    rgb = np.array(dark)+(np.array(mid)-dark)*shade[:,:,None]
    gleam = np.clip(.69*tip+.16*ridge*np.exp(-((v-.48)/.13)**2),0,1)
    rgb += (np.array(light)-rgb)*gleam[:,:,None]
    # The second UV strip supplies the satin bow folds.
    r = np.clip((x / (w-1)-.78)/.21,0,1)
    satin = (.18+.72*np.sin(np.pi*r)**.7+.08*np.cos(r*12))[:,:,None]
    rgb = np.where((x>w*.76)[:,:,None],np.array([86,9,22])+np.array([150,29,27])*satin,rgb)
    if accent is not None:
        rgb[:,int(w*.748):int(w*.778)] = accent
    pixels = np.uint8(np.clip(rgb,0,255))
    def chunk(kind, data):
        return struct.pack(">I",len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))
    data = b"".join(b"\0"+row.tobytes() for row in pixels)
    path = ASSETS / (name+"Color.png")
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",w,h,8,2,0,0,0))+chunk(b"IDAT",zlib.compress(data,9))+chunk(b"IEND",b""))
    return path


def spline(knots, subdivisions=6):
    knots=np.asarray(knots,dtype=float)
    padded=np.vstack((knots[0],knots,knots[-1]))
    result=[]
    for i in range(len(knots)-1):
        a,b,c,d=padded[i:i+4]
        for t in np.arange(subdivisions)/subdivisions:
            result.append(.5*(2*b+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t**3))
    return np.vstack((result,knots[-1]))


def unit(v):
    return v / np.maximum(np.linalg.norm(v,axis=-1,keepdims=True),1e-9)


def crown(angle, polar):
    return np.array([.136*np.sin(polar)*np.sin(angle),
                     .042-.150*np.sin(polar)*np.cos(angle),1.886+.150*np.cos(polar)])


class Hair:
    def __init__(self):
        self.vertices=[]; self.faces=[]; self.uv=[]

    def surface(self, points, u, ribbon=False):
        rows,cols=points.shape[:2]
        start=len(self.vertices)
        self.vertices.extend(points.reshape(-1,3))
        v=np.clip((points[:,:,2]-1.26)/.835,.015,.985)
        self.uv.extend(np.stack(np.broadcast_arrays((.78+.21*u if ribbon else .01+.73*u),v),-1).reshape(-1,2))
        for i in range(rows-1):
            for j in range(cols-1):
                k=start+i*cols+j
                self.faces.extend([(k,k+cols,k+cols+1),(k,k+cols+1,k+1)])

    def lock(self, knots, normal=(0,-1,0), thickness=.19, ribbon=False):
        sample=spline(knots)
        centre=sample[:,:3]
        width=np.maximum(sample[:,3],.00025)
        tangent=unit(np.gradient(centre,axis=0))
        n=np.broadcast_to(normal,centre.shape)
        side=unit(np.cross(n,tangent))
        outward=unit(np.cross(tangent,side))
        angle=np.linspace(0,TAU,13)
        pts=centre[:,None,:]+width[:,None,None]*(side[:,None,:]*np.cos(angle)[None,:,None]+thickness*outward[:,None,:]*np.sin(angle)[None,:,None])
        # Sample tangents on the fine spline, then keep alternate rings in the mesh.
        self.surface(pts[::2],(1+np.cos(angle))/2,ribbon)

    def shell(self):
        # Continuous coverage below the sculpted locks, with a shallow temple hairline.
        for strip in range(26):
            a=np.linspace(-np.pi+strip*TAU/26,-np.pi+(strip+1)*TAU/26,4)
            end=2.30-1.08*np.maximum(np.cos(a),0)**2
            points=np.array([[crown(ang,t*e) for ang,e in zip(a,end)] for t in np.linspace(.0001,1,25)])
            self.surface(points,np.linspace(0,1,len(a)))

    def finish(self,name,texture):
        mesh=bpy.data.meshes.new(name);mesh.from_pydata(self.vertices,[],self.faces);mesh.update()
        obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj)
        indices=np.empty(len(mesh.loops),dtype='i');mesh.loops.foreach_get('vertex_index',indices)
        mesh.uv_layers.new(name="Atlas").data.foreach_set("uv",np.asarray(self.uv,dtype='f')[indices].ravel())
        mesh.polygons.foreach_set("use_smooth",np.ones(len(mesh.polygons),dtype=bool))
        mat=bpy.data.materials.new(name);mat.use_nodes=True
        image=mat.node_tree.nodes.new("ShaderNodeTexImage");image.image=bpy.data.images.load(str(texture));image.image.pack()
        mat.node_tree.links.new(image.outputs["Color"],mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
        obj.data.materials.append(mat)
        return obj


def back(hair,holy):
    # Overlapping crown-to-tip locks form a curtain with a scalloped, open hem.
    for i,a in enumerate(np.linspace(1.14,TAU-1.14,19)):
        s,c=np.sin(a),np.cos(a); end=1.33+.055*np.cos(i*1.8) if holy else 1.40+.050*np.sin(i*2.1)
        pts=[]
        for polar,width in [(.08,.004),(.48,.023),(1.02,.034),(1.53,.035)]:
            q=crown(a+.10*(1-polar),polar);q[1]+=.002
            pts.append([*q,width])
        # Keep the lengths behind the shoulders. Both styles part into distinct free tips.
        for t,w in [(.22,.038),(.46,.044),(.70,.042),(.86,.032),(1,.0006)]:
            wave=np.sin(t*(TAU if holy else np.pi)+i*.47)
            flare=.145+(.145 if holy else .088)*np.sin(t*2.25)**2
            xx=s*flare+(.062 if holy else .029)*wave*t
            yy=.045-.151*c+.145*smooth(t/.55)+.035*wave*t
            zz=1.891+(end-1.891)*t
            if holy and t>.84: xx-=s*.071*(t-.84)/.16;zz+=.065*(t-.84)/.16
            pts.append([xx,yy,zz,w])
        hair.lock(pts,normal=(s,-c,0),thickness=.33)


def bang(hair, start, end, angles, widths):
    pts=[]
    for j,(a,p,w) in enumerate(zip(angles,np.linspace(start,end,len(angles)),widths)):
        q=crown(a,p)
        q[1]-=.009*np.sin(p);q[2]+=.002
        pts.append([*q,w])
    hair.lock(pts,thickness=.21)


def bows(hair):
    for s in (-1,1):
        def band(rows,thickness=.18):
            hair.lock([(s*x,y,z,w) for x,y,z,w in rows],thickness=thickness,ribbon=True)
        band([(.118,-.018,1.929,.009),(.144,-.025,1.947,.015),(.175,-.017,1.951,.018),(.168,.003,1.940,.014),(.126,-.014,1.931,.007)])
        band([(.122,-.022,1.930,.008),(.137,-.040,1.908,.014),(.146,-.048,1.886,.013),(.152,-.048,1.871,.011)])
        band([(.126,-.010,1.931,.008),(.155,.003,1.909,.015),(.183,.013,1.883,.012),(.206,.020,1.867,.009)])
        band([(.116,-.028,1.934,.008),(.124,-.031,1.932,.012),(.130,-.025,1.924,.007)],.70)


def style(holy):
    hair=Hair();hair.shell();back(hair,holy)
    if holy:
        # A broad S-shaped fringe crosses the bridge, flanked by cheek-length inward curls.
        bang(hair,.22,1.76,[-.49,-.24,.02,.18,.19,.05,-.13],[.006,.020,.030,.036,.031,.018,.0004])
        bang(hair,.26,1.60,[.08,.18,.35,.51,.66,.79],[.004,.019,.025,.027,.019,.0004])
        bang(hair,.20,1.65,[-.51,-.63,-.68,-.72,-.74,-.68],[.006,.020,.027,.030,.016,.0005])
    else:
        # Licy's part opens over one brow; the narrow central locks divide the fringe.
        for target,end,width in [(-.90,1.86,.029),(-.60,1.70,.029),(-.31,1.61,.029),(.07,1.55,.019),(.48,1.60,.034),(.85,1.82,.029)]:
            angles=np.linspace(-.12,target,6)+.13*np.sin(np.linspace(0,np.pi,6))*np.sign(target+.1)
            bang(hair,.20,end,angles,[.003,width*.63,width,width*.92,width*.61,.0004])
        hair.lock([(-.014,.015,2.031,.002),(-.037,-.015,2.046,.0035),(-.082,-.024,2.044,.0025),(-.114,-.027,2.021,.0003)])
        bows(hair)
    for s in (-1,1):
        def lock(rows,depth=.22):
            hair.lock([(s*x,y,z,w) for x,y,z,w in rows],normal=(.38*s,-1,0),thickness=depth)
        if holy:
            # Two loose waves sweep clear of the main curtain and turn up at the ends.
            lock([(.125,.048,1.903,.018),(.143,.081,1.798,.023),(.157,.122,1.696,.030),
                  (.213,.143,1.623,.032),(.285,.151,1.570,.030),(.302,.157,1.508,.025),
                  (.274,.161,1.465,.022),(.245,.166,1.424,.016),(.249,.166,1.395,.009),
                  (.266,.162,1.399,.0004)],.28)
            lock([(.137,.074,1.835,.012),(.155,.119,1.719,.015),(.204,.159,1.668,.019),
                  (.283,.175,1.625,.017),(.316,.174,1.578,.014),(.307,.173,1.534,.008),
                  (.289,.171,1.525,.0004)],.24)
            for j in range(2):
                lock([(.031+.018*j,.017,2.030,.007),(.077+.017*j,-.045,1.998,.024),(.106+.014*j,-.067,1.936,.032),(.112+.012*j,-.079,1.864,.031),(.108+.009*j,-.087,1.811-.008*j,.026),(.088,-.097,1.779-.012*j,.016),(.067-.009*j,-.101,1.783-.012*j,.0004)])
            lock([(.119,-.006,1.895,.018),(.119,-.031,1.799,.021),(.090,-.067,1.728,.020),(.113,-.112,1.680,.018),(.128,-.141,1.638,.017),(.101,-.154,1.604,.012),(.108,-.157,1.587,.0004)])
            # A wound coil faces diagonally forward on each temple.
            origin=np.array([s*.139,.012,1.944]); side=np.array([s*.82,.57,0]); outward=np.array([s*.57,-.82,0])
            pts=[]
            for v in np.linspace(0,1,47):
                phase=v*TAU*2.5;rad=.003+.048*v
                q=origin+side*(rad*np.cos(phase))+np.array([0,0,rad*.89*np.sin(phase)])+outward*(.020*(1-v))
                pts.append([*q,.011+.004*np.sin(v*np.pi)])
            hair.lock(pts,normal=outward,thickness=.78)
        else:
            lock([(.124,.025,1.918,.010),(.145,.053,1.814,.013),(.168,.077,1.727,.012),
                  (.219,.095,1.650,.010),(.262,.110,1.576,.010),(.269,.122,1.521,.007),
                  (.257,.128,1.490,.0004)])
            lock([(.019,.012,2.032,.006),(.071,-.057,1.992,.028),(.098,-.077,1.918,.028),(.103,-.082,1.840,.022),(.099,-.098,1.747,.021),(.096,-.117,1.692,.022),(.109,-.134,1.671,.012),(.127,-.136,1.684,.0005)])
            lock([(.117,.016,1.935,.022),(.132,.015,1.846,.026),(.148,.040,1.744,.027),(.191,.078,1.656,.024),(.229,.086,1.605,.014),(.253,.090,1.616,.005),(.258,.088,1.639,.0005)])
    name="HolygirlHair" if holy else "LicyHair"
    path=strand_atlas(name,*([(89,69,73),(217,192,182),(255,237,224)] if holy else [(50,22,29),(127,78,65),(230,185,155)]))
    return hair.finish(name,path)


def bind(obj):
    mesh=obj.data
    for old in list(obj.modifiers):obj.modifiers.remove(old)
    obj.parent=None;obj.vertex_groups.clear()
    for name in ("Head","Spine1","Spine"):obj.vertex_groups.new(name=name)
    pts=np.array([tuple(v.co) for v in mesh.vertices])
    for i,(x,y,z) in enumerate(pts):
        head=smooth((z-1.52)/.22); mid=smooth((z-1.24)/.25)*(1-head)
        for bone,w in [("Head",head),("Spine1",mid),("Spine",1-head-mid)]:
            if w>1e-7:obj.vertex_groups[bone].add([i],w,"REPLACE")
    obj.modifiers.new("UMA skeleton","ARMATURE").object=RIG
    obj.shape_key_add(name="Basis")
    key=obj.shape_key_add(name="ShionaFaceWidth");key.slider_min=-1
    h=(pts[:,2]-1.728)/1.03+.64
    pts[:,0]+=pts[:,0]*.095*smooth((h-.635)/.05)*smooth((.93-h)/.085)
    key.data.foreach_set("co",pts.astype('f').ravel())
    for n in ("FaceSpace","Neck"):
        if not mesh.uv_layers.get(n):mesh.uv_layers.new(name=n,do_init=False)


def build_hairstyles():
    # Keep the bald race head as a hidden, editable fitting reference.
    for name in ("ShionaLongHair","ForeheadBob"):bpy.data.objects.remove(bpy.data.objects[name],do_unlink=True)
    with bpy.data.libraries.load(str(ROOT/"ArtSource/Wardrobe/Bride4/Bride4_UMA3.blend")) as (src,dst):
        dst.objects=["Bride4_Hair"]
    bride=dst.objects[0];bpy.context.collection.objects.link(bride);bride.name="Bride4AnimeHair"
    bride.data.uv_layers.active.name="Atlas"
    # Ray fit each crown vertex to the actual bald head. Keep original UVs on all bridal locks.
    head=bpy.data.objects["AnimeBaseHead"].data
    skull=BVHTree.FromPolygons([v.co for v in head.vertices],[p.vertices[:] for p in head.polygons])
    centre=Vector((0,.040,1.881))
    def scalp_surface(point):
        direction=(Vector(point)-centre).normalized()
        hit=skull.ray_cast(centre,direction)[0]
        return hit,direction

    for v in bride.data.vertices:
        x,y,z=v.co
        w=smooth((z-1.64)/.16)
        v.co=(x*(1+.22*w),y+.055*w+.035*(1-w),z+.004*w)
        if z>1.785:
            hit,direction=scalp_surface(v.co)
            if hit is not None:
                depth=(hit-v.co).dot(direction)+.006
                if depth>0:v.co+=depth*direction*smooth((z-1.785)/.054)
    # Fill gaps between the bridal source's separate hair cards with a close scalp lining.
    # Its UVs sample a light taupe lock in the original Bride 4 atlas.
    bm=bmesh.new();bm.from_mesh(bride.data)
    atlas=bm.loops.layers.uv.get("Atlas")
    rows=[]
    for i in range(25):
        row=[]
        for j in range(96):
            a=j*TAU/96
            end=2.28-1.05*max(np.cos(a),0)**2
            hit,direction=scalp_surface(crown(a,.014+(end-.014)*i/24))
            row.append(bm.verts.new(hit+.0025*direction))
        rows.append(row)
    for i in range(24):
        for j in range(96):
            k=(j+1)%96
            face=bm.faces.new((rows[i][j],rows[i+1][j],rows[i+1][k],rows[i][k]))
            face.smooth=True
            for loop in face.loops:loop[atlas].uv=(.64673,.94946)
    bm.to_mesh(bride.data);bm.free();bride.data.update()
    for obj in [bride,style(False),style(True)]:bind(obj)
    bpy.context.preferences.filepaths.save_version=0
    for obj in bpy.context.scene.objects:
        obj.hide_set(obj.type=="MESH" and obj.name!="LicyHair" and obj.name!="AnimeBaseHead")
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/"ArtSource/AnimeFemale/Hairstyles.blend"))


if __name__ == "__main__":
    build_hairstyles()
