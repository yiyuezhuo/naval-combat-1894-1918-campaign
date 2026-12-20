"""Build the two chapel dresses and the tied-back hairstyle on the neutral UMA skeleton."""
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path.cwd()
sys.path.insert(0,str(ROOT/'Tools/AnimeFemale'))
import build_hairstyles as hair_tools

TAU=2*np.pi
def smooth(v):
    t=np.clip(v,0,1)
    return t*t*(3-2*t)
def lerp(a,b,t):return (1-t)*a+t*b

# Sample the actual neutral torso. Arm rings use the UMA A-pose bone axis.
with bpy.data.libraries.load(str(Path(sys.argv[-1]))) as (_,dst):
    dst.objects=['UMA30_Body']
body=dst.objects[0]
bpy.context.collection.objects.link(body)
body.parent=None
bp=np.array([tuple(v.co) for v in body.data.vertices])
torso_faces=[p.vertices[:] for p in body.data.polygons if max(abs(bp[i,0]) for i in p.vertices)<.211 and min(bp[i,2] for i in p.vertices)>1.12]
torso=BVHTree.FromPolygons(bp.tolist(),torso_faces)
body.hide_set(True);body.hide_render=True
levels=[1.20,1.27,1.31,1.39,1.47,1.53,1.57,1.61,1.64,1.67,1.70,1.728]
widths=[.168,.143,.130,.142,.157,.168,.176,.179,.158,.117,.072,.064]
depths=[.121,.111,.11,.118,.147,.146,.128,.104,.084,.068,.063,.063]
centres=[.015,.007,.002,.005,.003,.010,.022,.036,.048,.052,.053,.053]
def bod(a,z,pad=0):
    cy=np.interp(z,levels,centres)
    ray=Vector((np.sin(a),-np.cos(a),0))
    rx=np.interp(z,levels,widths);ry=np.interp(z,levels,depths)
    radius=1/np.sqrt((ray.x/rx)**2+(ray.y/ry)**2)
    hit,_,_,dist=torso.ray_cast(Vector((0,cy,z)),ray,.22)
    if hit is not None and (z<1.53 or abs(hit.x)<.16 or z>1.665):
        radius=max(radius,dist+.005)
    r=radius+pad
    return np.array([r*ray.x,cy+r*ray.y,z])

def weights(p,zone):
    x,y,z=p
    if zone=='skirt':
        leg=.80*smooth((1.205-z)/.34)
        shin=.82*smooth((.75-z)/.27)
        left=smooth((x+.075)/.15)
        lower=.22*smooth((z-1.10)/.18)
        return {'Hips':1-leg-lower,'LowerBack':lower,'LeftUpLeg':leg*(1-shin)*left,
                'RightUpLeg':leg*(1-shin)*(1-left),'LeftLeg':leg*shin*left,'RightLeg':leg*shin*(1-left)}
    if zone=='arm':
        s='Left' if x>0 else 'Right'
        along=(abs(x)-.175)*.71+(1.621-z)*.704
        arm=smooth((along+.128)/.19)
        fore=smooth((along-.235)/.15)*arm
        return {'Spine1':(1-arm)*.36,s+'Shoulder':(1-arm)*.64,s+'Arm':arm-fore,s+'ForeArm':fore}
    hips=1-smooth((z-1.16)/.15);upper=smooth((z-1.41)/.17);mid=smooth((z-1.28)/.13)
    return {'Hips':hips,'LowerBack':(1-hips)*(1-mid),'Spine':(1-hips)*mid*(1-upper),'Spine1':(1-hips)*mid*upper}

class Garment:
    def __init__(self): self.p=[];self.f=[];self.uv=[];self.weights=[];self.lining=[]
    def grid(self,func,cols,rows,tile,zone='body',reverse=False):
        start=len(self.p)
        for j in range(rows+1):
            v=j/rows
            for i in range(cols+1):
                u=i/cols;p=np.asarray(func(u,v))
                self.p.append(p)
                anchor=p.copy()
                if zone=="stole":anchor[0]=0
                self.weights.append(weights(anchor,"skirt" if zone=="stole" else zone))
                self.lining.append((float(tile==4),0.0))
                panel_u=.5+(u-.5)*({5:.52,6:.22}.get(tile,1))
                self.uv.append(((tile%4+(4.5+383*panel_u)/392)/4,1-(tile//4+(4.5+383*v)/392)/4))
        for j in range(rows):
            for i in range(cols):
                k=start+j*(cols+1)+i
                tri=[(k,k+cols+1,k+cols+2),(k,k+cols+2,k+1)]
                self.f.extend([face[::-1] for face in tri] if reverse else tri)
    def tube(self,path,r,tile,zone='body',steps=24,sides=6):
        def sample(u,t):
            p=path(t);along=path(min(1,t+.001))-path(max(0,t-.001))
            along=along/max(np.linalg.norm(along),1e-8)
            ax=np.cross(along,[0,1,0] if abs(along[1])<.93 else [0,0,1]);ax/=max(np.linalg.norm(ax),1e-8)
            return p+r*(np.cos(TAU*u)*ax+np.sin(TAU*u)*np.cross(along,ax))
        self.grid(sample,sides,steps,tile,zone)
    def gem(self,origin,size,tile,zone='body'):
        self.grid(lambda u,t:origin+size*np.array([np.sin(np.pi*t)*np.cos(TAU*u),np.sin(np.pi*t)*np.sin(TAU*u),np.cos(np.pi*t)]),12,7,tile,zone)
    def bow(self,pos,scale,rose=True,zone='body'):
        p=np.asarray(pos); col=10 if rose else 9
        for sign in [-1,1]:
            def loop(u,v):
                x=np.sin(np.pi*u);w=.10+.33*x**.58+.055*np.sin(TAU*u)
                return p+scale*np.array([sign*x,-(.09+.22*np.sin(TAU*u)+.10*np.sin(np.pi*v))*x,.16*x+.11*np.sin(TAU*u)+(1-2*v)*w])
            self.grid(loop,16,5,col,zone)
            def tail(u,v):
                return p+scale*np.array([sign*(.12+.47*v+(u-.5)*(.31+.10*v)),-.06-.12*v-.025*np.sin(TAU*v),-.06-1.15*v+.11*v*abs(u-.5)*2])
            self.grid(tail,5,12,col,zone)
        self.gem(p+[0,-scale*.10,0],scale*np.array([.21,.19,.22]),2,zone)
        if rose:
            for a in np.arange(5)*TAU/5:
                self.gem(p+scale*np.array([.15*np.sin(a),-.26,.15*np.cos(a)]),scale*np.array([.12,.05,.12]),11,zone)
            self.gem(p+scale*np.array([0,-.32,0]),scale*np.array([.064,.04,.064]),2,zone)
    def save(self,name,texture=None):
        m=bpy.data.meshes.new(name);m.from_pydata(self.p,[],self.f);m.update()
        o=bpy.data.objects.new(name,m);bpy.context.collection.objects.link(o)
        m.polygons.foreach_set('use_smooth',np.ones(len(m.polygons),dtype=bool))
        idx=np.empty(len(m.loops),dtype='i');m.loops.foreach_get('vertex_index',idx)
        m.uv_layers.new(name='Atlas').data.foreach_set('uv',np.asarray(self.uv,dtype='f')[idx].ravel())
        m.uv_layers.new(name='FaceSpace').data.foreach_set('uv',np.asarray(self.lining,dtype='f')[idx].ravel())
        m.uv_layers.new(name='Neck',do_init=False)
        for i,ws in enumerate(self.weights):
            for n,w in ws.items():
                if w>1e-7:(o.vertex_groups.get(n) or o.vertex_groups.new(name=n)).add([i],w,'REPLACE')
        o.modifiers.new("UMA skeleton","ARMATURE").object=hair_tools.RIG
        mat=bpy.data.materials.new(name);mat.use_nodes=True
        tex=mat.node_tree.nodes.new("ShaderNodeTexImage");tex.image=bpy.data.images.load(str(texture or ROOT/'Assets/AnimeFemale'/(name+'Color.png')),check_existing=True);tex.image.pack()
        mat.node_tree.links.new(tex.outputs['Color'],mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
        o.data.materials.append(mat)
        return o

def dress(rose):
    g=Garment()
    # Base bodice, ivory inset, high collar and the separate folded waist sash.
    g.grid(lambda u,v:bod(TAU*u,lerp(1.704,1.235,v)),56,19,0)
    g.grid(lambda u,v:bod((u-.5)*lerp(1.52,.96,v),lerp(1.688,1.270,v),.0045),22,26,5)
    for side in (-1,1):
        g.tube(lambda v:bod(side*.5*lerp(1.52,.96,v),lerp(1.688,1.270,v),.005),.0028,2)
    g.grid(lambda u,v:bod(TAU*u,lerp(1.733,1.665,v),.004+(.003*np.cos(TAU*u*20)*(1-v) if rose else 0)),64,7,8 if rose else 1)
    g.grid(lambda u,v:bod(TAU*u,lerp(1.327,1.242,v),.011+.0025*np.sin(8*np.pi*v+2*np.sin(TAU*u))),64,12,7)
    def cape(u,t):
        a=TAU*u;front=abs(np.sin(a))
        z=lerp(1.696,1.523+.020*np.cos(a)**2,t)
        p=bod(a,z,.010)
        p[0]+=np.sin(a)*.122*t**1.5;p[1]-=np.cos(a)*.018*t
        return p
    if rose:
        def collar(u,t):
            a=(u-.5)*2.38
            return bod(a,lerp(1.696,1.603+.028*abs(np.sin(a))+.004*np.cos(12*a),t),.009+.005*t)
        g.grid(collar,48,8,8)
        g.bow(bod(0,1.673,.023),.045)
    else:
        # A split capelet exposes the cross on the white inset.
        for s in [-1,1]:
            def flap(u,t):
                opening=lerp(.155,.086,t)
                point=cape(s*lerp(opening,.5,u),t)
                point[2]-=.016*np.sin(np.pi*u)*t
                return point
            g.grid(flap,36,14,0)
            g.tube(lambda t:flap(0,t),.0033,2,steps=20)
            g.tube(lambda u:flap(u,1),.005,2,steps=40)
    def arm(s,d,a,r):
        return np.array([s*(.175+.71*d+.704*np.cos(a)*r),.060+.018*d-.99*np.sin(a)*r,1.621-.704*d+.71*np.cos(a)*r])
    for s in [-1,1]:
        def sleeve(u,t):
            a=TAU*u;d=lerp(-.018,.581,t)
            radius=np.interp(d,[-.018,.06,.13,.20,.32,.44,.515,.581],[.074,.078,.069,.061,.055,.052,.046,.040])
            if rose:radius+=.040*smooth((d-.39)/.17)
            return arm(s,d,a,radius)
        g.grid(sleeve,32,24,0 if rose else 1,'arm')
        def puff(u,t):
            a=TAU*u;d=lerp(-.065,.154,t)
            r=.054+.052*np.sin(np.pi*t)**.72+.006*np.sin(np.pi*t)*np.cos(7*a)
            return arm(s,d,a,r)
        g.grid(puff,32,12,13 if rose else 0,'arm')
        def cuff(u,t):
            a=TAU*u;d=lerp(.460,.586,t)
            if rose:
                hang=(1-np.cos(a))/2
                d+=t*(.059*hang-.022)
                r=lerp(.061,.095+.065*hang,t)
            else:r=lerp(.045,.049,t)
            return arm(s,d,a,r)
        g.grid(cuff,32,8,12 if rose else 1,'arm')
        for edge in (0,1):
            g.tube(lambda t:cuff(t,edge),.003,2,'arm',32)
        if rose:
            def frill(u,t):
                a=TAU*u
                hang=(1-np.cos(a))/2
                tipd=.578+.059*hang-.022
                return arm(s,tipd+.049*t+.012*t*np.cos(12*a),a,.092+.065*hang+t*(.025+.012*np.cos(12*a)))
            g.grid(frill,84,7,8,'arm')
            def pleat(u,t):
                a=TAU*u;hang=(1-np.cos(a))/2
                return arm(s,.573+.059*hang-.022+.024*t,a,.095+.065*hang+.015*t+.003*np.cos(24*a))
            g.grid(pleat,72,4,10,'arm')
            g.bow(arm(s,.524,np.pi/2,.092),.035,True,'arm')
        else:
            for d in (.51,.55):g.gem(arm(s,d,np.pi/2,.048),np.array([.004,.003,.005]),2,'arm')
    def skirtpoint(a,z,extra=0):
        depth=max(0,1.266-z)
        # The hip flare starts immediately below the sash, with deeper folds near the floor.
        rx=np.interp(z,[.08,.45,.80,1.02,1.11,1.19,1.25,1.28],[.445,.377,.293,.251,.224,.185,.148,.143])
        ry=np.interp(z,[.08,.45,.80,1.02,1.11,1.19,1.25,1.28],[.310,.281,.223,.199,.183,.138,.112,.109])
        fold=(.005+.025*smooth(depth/.85))*(np.cos(11*a+.8*depth)+.31*np.cos(17*a-1.6*depth))
        return np.array([np.sin(a)*(rx+fold+extra),.019-np.cos(a)*(ry+fold+extra),z])
    def wing(u,t,s,lining=0,frill=0):
        opening=lerp(.11,.66 if rose else .61,t)
        a=s*(opening+(np.pi-opening)*u)
        front=1-smooth(u/(.67 if rose else .72))
        hem=(.35 if rose else .16)+(.55 if rose else .71)*front**2+.024*np.sin(5*np.pi*u)*np.sin(np.pi*u)
        z=lerp(1.254,hem,t)-frill*(.018+.006*np.cos(65*u))
        return skirtpoint(a,z,-.0035 if lining else (.002*frill))
    for s in [-1,1]:
        g.grid(lambda u,v:wing(u,v,s),50,18,4,'skirt',reverse=s<0)
        g.tube(lambda t:wing(0,t,s),.0042,2,'skirt',36)
        g.tube(lambda t:wing(t,1,s),.0042,2,'skirt',62)
        if rose:
            g.grid(lambda u,v:wing(u,1,s,1,1.8*v),96,4,8,'skirt')
            
    if rose:
        # A second long, open tier lies underneath the high-cut embroidered wings.
        for s in [-1,1]:
            def lower(u,t,ruffle=0):
                a=s*lerp(.43+.61*smooth(t/.60),np.pi,u)
                hem=.365+.072*abs(np.sin(a))-.033*np.cos(a*7)
                z=lerp(1.244,hem,t)-ruffle*(.036+.009*np.cos(70*u))
                return skirtpoint(a,z,-.014-.007*np.sin(np.pi*t)+.055*smooth((t-.48)/.5)*np.sin(a)**2)
            g.grid(lower,43,16,4,'skirt',reverse=s<0)
            g.grid(lambda u,v:lower(u,1,v),84,4,8,'skirt')
            g.tube(lambda t:lower(0,t),.0034,2,'skirt',32)
            g.bow(lower(.092,.77)+[0,-.014,0],.049,True,'skirt')
    def underskirt(u,t):
        a=u*TAU;z=lerp(1.247,.871+.009*np.cos(12*a),t)
        return skirtpoint(a,z,-.005)
    g.grid(underskirt,64,14,0,'skirt')
    g.grid(lambda u,v:underskirt(u,.965+.035*v),64,2,8 if rose else 2,'skirt')
    def stole(u,t):
        z=lerp(1.249,.53 if rose else .68,t)-(.035*(1-abs(2*u-1))*t**12 if rose else 0)
        w=lerp(.040,.070 if rose else .061,smooth(t))
        outer=skirtpoint(0,z)
        return np.array([(2*u-1)*w,outer[1]-.009+.009*(2*u-1)**2,z])
    g.grid(stole,10,32,6,'stole')
    if rose:
        pos=bod(.44,1.286,.044)
        for sign in (-1,1):
            def ivory_ribbon(u,v):
                return pos+np.array([sign*(.019+.110*v+.016*np.sin(TAU*v)+(u-.5)*(.038+.033*v)),-.008-.015*v,
                                      -.014-.301*v+.032*v*abs(2*u-1)])
            g.grid(ivory_ribbon,7,18,1,'skirt')
        for sign in (-1,1):
            def underloop(u,v):
                amp=np.sin(np.pi*u)
                return pos+[sign*.137*amp,-.012-.010*np.sin(TAU*u),
                            .018*amp+.009*np.sin(TAU*u)+(.5-v)*(.014+.102*amp**.60)]
            g.grid(underloop,16,5,1)
        g.bow(pos+[0,-.020,0],.103)
        g.bow(bod(np.pi,1.265,.024),.091,False)
    for j in range(2):
        def chain(t):
            a=lerp(.08,1.15+j*.11,t);z=1.255-(.063+j*.030)*np.sin(np.pi*t)
            return skirtpoint(a,z,.014)
        g.tube(chain,.0022 if rose else .0027,2,'skirt',28)
    return g.save('RoseChapel' if rose else 'CrimsonChapel')

def ponytail():
    h=hair_tools.Hair();h.shell();hair_tools.back(h,False)
    for a,end,w in [(-.91,1.79,.029),(-.59,1.66,.028),(-.28,1.58,.027),(.06,1.55,.022),(.45,1.65,.028),(.76,1.76,.029)]:
        hair_tools.bang(h,.18,end,np.linspace(-.17,a,6),[.005,.017,w,w*.9,w*.55,.00035])
    for s in [-1,1]:
        for j in range(2):
            h.lock([(s*x,y,z,w) for x,y,z,w in [(.035,.004,2.026,.005),(.084,-.052,1.982,.022),(.110,-.064,1.900,.022),(.116,-.062,1.815,.019),(.110,-.069,1.76-.012*j,.016),(.112+.012*j,-.08,1.715-.035*j,.007),(.127+.014*j,-.077,1.716-.037*j,.0004)]],normal=(s*.36,-1,0))
        h.lock([(s*.113,.056,1.925,.012),(s*.135,.083,1.824,.016),(s*.16,.083,1.738,.013),(s*.212,.104,1.65,.010),(s*.217,.102,1.592,.004),(s*.20,.094,1.586,.0003)])
    # The topknot and gathered tail sit to the wearer's left (right in the illustration).
    for a in np.linspace(0,TAU,11,endpoint=False):
        c=np.cos(a);s=np.sin(a)
        h.lock([(.079+.013*c,.046+.015*s,2.002,.012),(.088+.018*c,.068+.016*s,2.052,.016),(.125+.018*c,.083+.019*s,2.068,.020),(.153+.016*c,.097+.021*s,2.020,.021),(.148+.030*c,.113+.032*s,1.925,.028),(.155+.035*c,.148+.039*s,1.818,.029),(.223+.044*c,.151+.041*s,1.71,.027),(.248+.030*c,.137+.026*s,1.632+.034*s,.018),(.223+.031*c,.136+.025*s,1.576+.029*s,.0005)],normal=(c,-.8+.35*s,0),thickness=.30)
    for k,pts in enumerate([[(.075,-.014,2.013,.011),(.101,-.017,2.039,.021),(.134,-.012,2.046,.018),(.132,.003,2.029,.011),(.089,-.001,2.014,.005)],[(.085,-.015,2.012,.009),(.127,-.022,1.999,.020),(.160,-.007,1.973,.018),(.177,-.006,1.963,.014)],[(.087,-.011,2.012,.009),(.107,-.029,1.984,.017),(.129,-.033,1.943,.018),(.139,-.030,1.922,.013)]]):
        h.lock(pts,ribbon=True,thickness=.23)
    for j in range(2):
        points=[]
        for v in np.linspace(0,1,13):
            row=[]
            for u in np.linspace(0,1,7):
                x=.089+(.063+.033*j)*v+(.012+.013*np.sin(v*np.pi))*(2*u-1)
                y=-.024+.015*v+.004*np.cos(TAU*u)
                z=2.018-(.102-.025*j)*v+.012*v**7*(1-abs(2*u-1))
                row.append((x,y,z))
            points.append(row)
        h.surface(np.asarray(points),np.linspace(0,1,7),ribbon=True)
    # Petals and a gilt centre use the amber stripe of this style's atlas.
    for k in range(5):
        a=k*TAU/5;dx,dz=.012*np.cos(a),.012*np.sin(a)
        start=len(h.uv)
        h.lock([(.088,-.026,2.012,.003),(.088+dx*.7,-.032,2.012+dz*.7,.006),(.088+dx,-.029,2.012+dz,.001)],thickness=.65)
        h.uv[start:]=[(.763,.5)]*(len(h.uv)-start)
    h.lock([(-.010,.009,2.029,.002),(-.033,-.005,2.065,.003),(-.079,-.019,2.076,.003),(-.119,-.026,2.055,.002),(-.138,-.030,2.027,.0003)])
    name='CrimsonSidePony'
    tex=hair_tools.strand_atlas(name,[52,22,29],(133,71,61),(235,179,152),accent=(250,195,96))
    obj=h.finish(name,tex);hair_tools.bind(obj)
    return obj

if __name__ == "__main__":
    for n in ('ShionaLongHair','ForeheadBob'):bpy.data.objects.remove(bpy.data.objects[n],do_unlink=True)
    red=dress(False);pink=dress(True);hair=ponytail()
    pink.hide_set(True);pink.hide_render=True
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/ChapelWardrobe.blend'))
