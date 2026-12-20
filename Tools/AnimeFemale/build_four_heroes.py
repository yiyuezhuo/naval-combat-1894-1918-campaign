"""Build four illustrated Anime Female wardrobes. Run in Blender with AnimeFemale.blend
and pass the neutral UMA_3.blend as the final argument, as for the other wardrobe builders.
"""
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

ROOT=Path.cwd()
sys.path.insert(0,str(ROOT/'Tools/AnimeFemale'))
from build_period import (Garment, bod, lerp, smooth, weights, TAU, shape_arm, fabric_bow,
                          PeriodHair, bind_skirt, hair, atlas_uv, fit_waist)
from build_vestments import body, bp
from four_hero_patterns import IDS, HAIR

A=np.array
sin,cos,pi=np.sin,np.cos,np.pi
ASSETS=ROOT/'Assets/AnimeFemale'

def half_shell(g,fn,front,back,zone='body',rows=22):
    # Use an orthographic horizontal parameter on the decorated face. Continue around
    # the back using a second panel so front-only emblems never repeat on the back.
    edge=1.29
    g.grid(lambda u,t:fn(np.arcsin((2*u-1)*sin(edge)),t),36,rows,front,zone)
    g.grid(lambda u,t:fn(lerp(edge,TAU-edge,u),t),40,rows,back,zone)

def save(g,name,texture):
    g.lining=[(0,0)]*len(g.p)
    return g.save(name,texture)

def gm_bodice(a,z,pad):
    p=bod(a,z,pad)
    # Narrow the waist most, retaining the neck opening and bust depth.
    p[0]*=np.interp(z,[1.20,1.34,1.44,1.56,1.65,1.71],[1,.80,.83,.89,.94,1])
    return p

def dress(n,key,texture):
    g=Garment()
    waist=[1.30,1.30,1.346,1.32][n]
    lower=[1.246,1.275,1.323,1.137][n]
    bodice=gm_bodice if n==2 else bod
    def jacket(a,t):
        z=lerp(1.712,lower,t)
        p=bodice(a,z,.006 if n==2 else .008)
        if n==3 and z<1.31:
            taper=smooth((1.31-z)/.17)
            edge=A([.247*sin(a),.026-.207*cos(a),z])
            p=lerp(p,edge,taper)
        return p
    half_shell(g,jacket,0,4,rows=28)
    for s in [-1,1]:
        def sleeve(a,t):
            d=lerp(-.054,.566,t)
            widths=([.061,.082,.070,.053,.059,.073,.053],
                    [.061,.084,.071,.073,.095,.052,.069],
                    [.047,.084,.070,.049,.052,.053,.042],
                    [.061,.082,.071,.061,.056,.055,.059])[n]
            r=np.interp(t,[0,.15,.27,.38,.73,.88,1],widths)
            if n==2:
                # Gather high on the upper arm and keep the original wrist position.
                d=np.interp(t,[0,.28,.55,1],[-.060,.082,.263,.566])
                r+=.004*cos(7*a)*sin(pi*min(1,t/.34))
            return shape_arm(s,d,a,r)
        # Sample from the inner to outer sleeve seam across the visible front.
        g.grid(lambda u,t:sleeve(np.arccos(2*u-1),t),22,26,2,'arm',reverse=s>0)
        g.grid(lambda u,t:sleeve(pi+TAU*u/2,t),22,26,4,'arm',reverse=s<0)
        if n in (0,1,2):
            h0,h1,tile=[(.87,1,7),(.89,.95,7),(.93,1,7)][n]
            def cuff(u,t):
                p=sleeve(TAU*u,lerp(h0,h1,t))
                return p+(p-shape_arm(s,lerp(-.054,.566,lerp(h0,h1,t)),0,0))*(.09+.06*t)
            g.grid(cuff,32,4,tile,'arm')
        if n==0:
            def frill(u,t):
                a=TAU*u;d=lerp(-.035,.080+.006*cos(12*a),t)
                return shape_arm(s,d,a,.074+.019*t+.007*t*cos(13*a))
            g.grid(frill,48,7,15,'arm')
    # The belt is a complete separate layer around the waist. GT's is depicted on the tunic.
    if n!=3:
        tile=6 if n==2 else 8 if n==1 else 4
        half_shell(g,lambda a,t:bodice(a,lerp(waist+.021,waist-.016,t),(.011 if n==2 else .018)+.002*sin(pi*t)),tile,6 if n==2 else 4,rows=5)
    def hip(a,z):
        zs=[.65,.85,.95,1.04,1.12,1.20,1.28,1.35]
        rx=np.interp(z,zs,[
            [.36,.33,.303,.273,.244,.211,.157,.141],
            [.37,.34,.315,.282,.252,.215,.161,.142],
            [.224,.225,.226,.234,.247,.202,.144,.114],
            [.234,.235,.239,.236,.232,.213,.162,.140]][n])
        ry=np.interp(z,zs,[.225,.208,.201,.20,.195,.169,.125,.114])
        if n==2:ry+=.031*np.exp(-((z-1.06)/.096)**2)
        k=smooth((1.32-z)/.31)
        fold=(.003+.011*k)*cos((15 if n in (0,1) else 10)*a+.25*k)
        if n==3:fold*=.09
        return A([(rx+fold)*sin(a),.030-(ry+fold)*cos(a),z])
    start=len(g.p)
    top=waist+.001 if n!=3 else 1.228
    bottom=[.997,.988,1.015,.988][n]
    def skirt(a,t):
        z=lerp(top,bottom+(.002 if n==3 else .009)*cos(8*a)+(.058*smooth((abs(sin(a))-.976)/.024) if n==3 else 0),t)
        p=hip(a,z)
        if n==2:
            # Turn the fabric under at the hem. Keep enough room for each thigh.
            p[0]*=1-.057*smooth((t-.68)/.32)
            p[1]=lerp(p[1],.029,.12*smooth((t-.68)/.32))
            p[2]+=.022*t**4*cos(a)**4
        return p
    half_shell(g,skirt,1,5,'skirt',26)
    if n in (1,2):
        def hem(a,t):
            p=skirt(a,1);p[2]+=.003-.018*t
            p[:2]*=1.003+.004*t*cos(32*a) if n==1 else 1-.025*t
            return p
        half_shell(g,hem,10 if n==1 else 5,10 if n==1 else 5,'skirt',4)
    cape_start=len(g.p)
    if n in (0,1):
        for side in [-1,1]:
            def cape(u,t):
                a=side*lerp((1.18 if n==0 else 1.28)+.13*t,pi,u)
                edge=lerp(.699 if n==0 else .704,.911 if n==0 else .874,smooth(u/.49))+.014*cos(7*a)
                high=1.30 if n==0 else 1.687
                z=lerp(high,edge,t)
                p=hip(a,min(z,1.32))
                if z>1.31:
                    p=lerp(hip(a,1.31),bod(a,z,.024),smooth((z-1.31)/.25));p[2]=z
                p[:2]+=A([sin(a),-cos(a)])*(.017+.023*t+.008*cos(9*a)*t)
                if n==0:
                    # Fold the front of each tail back at mid-thigh, giving the
                    # pointed side an S-curve in the front view.
                    relief=.047*sin(pi*t*1.2)*cos(pi*u/2)**4
                    p[0]+=side*relief
                    p[0]-=side*.073*t**3*cos(pi*u/2)**3
                return p
            g.grid(cape,48,30,10 if n==1 else 5,'skirt',reverse=side<0)
            if n==0:g.grid(lambda u,t:cape(.16*u,.50*t)+A([side*.004,-.003,0]),12,23,14,'skirt')
            if n==1:
                for i in range(len(g.p)-49*31,len(g.p)):
                    if g.p[i][2]>1.285:g.weights[i]=weights(g.p[i],'body')
                # Folded blue mantle over the tops of the shoulders.
                def mantle(u,t):
                    a=side*lerp(.25+.61*t,pi,u);p=bod(a,lerp(1.701,1.588+.014*cos(a),t),.023)
                    p[0]+=.080*sin(a)*t;p[1]-=.017*cos(a)*t
                    return p
                g.grid(mantle,32,10,10,reverse=side<0)
                for i in range(len(g.p)-33*11,len(g.p)):g.weights[i]=weights(g.p[i],'arm' if abs(g.p[i][0])>.17 else 'body')
    ids=list(range(start,len(g.p)))
    accessory_start=len(g.p)
    if n==0:
        anchor=bod(-.39,1.282,.047)
        fabric_bow(g,anchor,.085,7,.187)
        g.gem(anchor+[0,-.018,0],A([.018,.008,.021]),6)
        g.gem(anchor+[0,-.026,0],A([.012,.006,.014]),10)
        g.grid(lambda u,t:anchor+A([.027*(2*u-1),-.030+.003*(2*u-1)**2,.028*(1-2*t)]),10,9,8)
    if n==1:
        anchor=bod(.73,1.30,.030);fabric_bow(g,anchor,.058,13,.126)
    if n==2:
        # The waist DNA acts on LowerBackAdjust. Carry that influence across
        # both belt seams and fade it into the bodice and skirt yoke.
        for i,(_,_,z) in enumerate(g.p):
            w=g.weights[i]
            if any((name.endswith('Arm') or name.endswith('Shoulder')) and v>0 for name,v in w.items()):
                continue
            fit=.9*smooth((z-1.20)/.12)*smooth((1.51-z)/.13)
            if fit>0:
                g.weights[i]={name:v*(1-fit) for name,v in w.items()}
                g.weights[i]['LowerBackAdjust']=fit
    else:
        attachments=[(range(accessory_start,len(g.p)),anchor)] if n in (0,1) else []
        loose=range(cape_start,accessory_start) if n==1 else range(0)
        # The short black jacket, laced waistcoat and uniform each have a different cut.
        fit_waist(g,waist,{0:.14,1:.18,3:.115}[n],attachments,loose)
    obj=save(g,key+'Outfit',texture)
    if n!=3:
        bind_skirt(obj,ids,True,lambda a,z,_:hip(a,z),hem_z=.70 if n in (0,1) else bottom)

# Surface-matched socks and boot shafts. Interpolate the same UMA leg weights
# at the ray hit, so the top edge tracks the calf or thigh throughout a step.
body.data.calc_loop_triangles()
tri=A([tri.vertices[:] for tri in body.data.loop_triangles])
tri=tri[(bp[tri,2].max(axis=1)<1.12)&(abs(bp[tri,0]).max(axis=1)<.34)]
tree=BVHTree.FromPolygons(bp.tolist(),tri.tolist(),all_triangles=True)
def leg_ring(s,a,z,extra):
    zs=[.10,.20,.27,.38,.50,.62,.72,.85,.97]
    cx=np.interp(z,zs,[.211,.202,.199,.187,.177,.152,.142,.130,.126])
    cy=np.interp(z,zs,[.051,.063,.066,.067,.061,.032,.016,.008,.014])
    radial=A([s*sin(a),-cos(a),0])
    origin=A([s*cx,cy,z]);q,_,tid,_=tree.ray_cast(origin,radial,.25)
    if q is None:raise ValueError((s,a,z))
    ids=tri[tid];pa,pb,pc=bp[ids];q=A(q)
    f=np.linalg.lstsq(np.column_stack((pb-pa,pc-pa)),q-pa,rcond=None)[0];ws={}
    for ix,w in zip(ids,[1-f.sum(),*f]):
        for group in body.data.vertices[int(ix)].groups:
            bone=body.vertex_groups[group.group].name
            ws[bone]=ws.get(bone,0)+max(0,w)*group.weight
    return q+extra*radial,ws

def hose(n,key,texture,top=None,decorate=None):
    g=Garment()
    if top is None: top=[.926,.896,.601][n]
    for s in [-1,1]:
        def band(z1,z0,steps,tile):
            ws=[]
            def pt(u,t):
                q,w=leg_ring(s,TAU*u,lerp(z1,z0,t),.006 if tile==11 else .0069)
                ws.append(w);return q
            start=len(g.p);g.grid(pt,56,steps,tile,reverse=s<0);g.weights[start:]=ws
        band(top,.116,42,11)
        if n==0:band(top+.001,top-.032,3,13)
    # Complete the stocking over the bare foot. Clip at ankle height and
    # interpolate cut-edge weights, retaining the toe and foot articulation.
    cache={}
    def insert(a,b):
        edge=tuple(sorted((a,b)))
        if edge in cache:return cache[edge]
        t=0 if a==b else (.121-bp[a,2])/(bp[b,2]-bp[a,2])
        q=lerp(bp[a],bp[b],t)
        normal=lerp(A(body.data.vertices[int(a)].normal),A(body.data.vertices[int(b)].normal),t)
        q+=.0025*normal
        q[2]=max(.005,q[2])
        w={}
        for ix,share in ((a,1-t),(b,t)):
            for group in body.data.vertices[int(ix)].groups:
                name=body.vertex_groups[group.group].name
                w[name]=w.get(name,0)+group.weight*share
        index=len(g.p);g.p.append(q);g.weights.append(w);g.lining.append((0,0))
        g.uv.append(atlas_uv(11,.5,.85));cache[edge]=index
        return index
    for face in tri[bp[tri,2].min(axis=1)<.121]:
        clipped=[]
        for a,b in zip(face,np.roll(face,-1)):
            if bp[a,2]<=.121:clipped.append(insert(a,a))
            if (bp[a,2]<.121)!=(bp[b,2]<.121):clipped.append(insert(a,b))
        for i in range(1,len(clipped)-1):g.f.append((clipped[0],clipped[i],clipped[i+1]))
    if decorate:
        decorate(g,top)
    save(g,key+'Hosiery',texture)

def shoes(n,key,texture):
    g=Garment();height=[.132,.343,.330,.58][n]
    zs=[.003,.022,.034,.052,.070,.091,.12]
    def point(s,a,z):
        if z>=.119:
            cuff=(.018 if n in (1,2) else .003)*smooth((z-height+.063)/.026)
            return leg_ring(s,a,z,.009+cuff)
        width=np.interp(z,zs,[.050,.053,.054,.051,.048,.042,.041])
        toe=np.interp(z,zs,[-.168,-.170,-.165,-.147,-.106,-.064,.003])
        heel=np.interp(z,zs,[.112,.115,.115,.114,.113,.110,.096])
        y=(toe+heel)/2-(heel-toe)*cos(a)/2
        p=A([s*(.215-.24*(y-.039)+width*sin(a)),y,z]);side='Left' if s>0 else 'Right'
        foot=.7*smooth((-.055-y)/.10);shin=.4*smooth((z-.087)/.043)
        return p,{side+'Foot':1-foot-shin,side+'ToeBase':foot,side+'Leg':shin}
    for s in [-1,1]:
        ws=[]
        def shell(a,t):
            z=np.interp(t,[0,.48,.72,.90,1],[height,.55*height,.115 if height>.20 else .075,.053,.021])
            q,w=point(s,a,z);ws.append(w);return q
        start=len(g.p);half_shell(g,shell,3,13,rows=35);g.weights[start:]=ws
        for lid in (True,False):
            ws=[]
            def cap(u,t):
                z=.022 if lid else height
                q,w=point(s,TAU*u,z);ws.append(w)
                if lid:
                    q[2]=lerp(.022,.002,min(1,t*3))
                    q[:2]=lerp(q[:2],A([s*.218,-.012]),max(0,(t-.33)/.67))
                else:q[:2]=lerp(q[:2],A([s*.2,.047]),.24*t)
                return q
            start=len(g.p);g.grid(cap,48,4,13);g.weights[start:]=ws
        if n==0:
            p,w=point(s,0,.080);start=len(g.p);fabric_bow(g,p,.035,7,.017)
            g.gem(p+[0,-.008,0],A([.008,.006,.009]),6)
            g.weights[start:]=[w]*(len(g.p)-start)
    save(g,key+'Footwear',texture)


class PortraitHair(PeriodHair):
    def surface(self,points,u,ribbon=False):
        start=len(self.uv)
        super().surface(points,u,ribbon)
        self.uv[start:]=[A([uv[0]*.5,uv[1]]) for uv in self.uv[start:]]

def hairstyle(n,key):
    h=PortraitHair();h.shell()
    cx,top,rx,ends,*_=HAIR[n]
    # A curved fringe, with silhouette and painted parting taken from this
    # character. The other half of the atlas belongs to the rear and side locks.
    us=np.linspace(0,1,101);ts=np.linspace(.012,1,23)
    def fringe(u,t):
        a=lerp(-1.36,1.36,u);end=np.interp(u,np.linspace(0,1,len(ends)),ends)
        phi=t*(np.arccos(np.clip(1-(end-top)/rx,-.96,1))+[.20,.24,.19,.24][n])
        q=hair.crown(a,phi);q[:2]+=A([sin(a),-cos(a)])*(.006+.0024*cos(a*24))*sin(phi);q[2]+=.003
        return q
    grid=A([[fringe(u,t) for u in us] for t in ts])
    start=len(h.uv);h.surface(grid,us)
    h.uv[start:]=[(.501+.498*u,.999-.998*t) for t in ts for u in us]
    length=[.719,.495,.19,.184][n]
    for j,a in enumerate(np.linspace(1.19,TAU-1.19,20)):
        side,depth=sin(a),-cos(a)
        pts=[[*hair.crown(a,p),w] for p,w in [(.11,.006),(.54,.023),(1.05,.033),(1.47,.035)]]
        for t,w in [(.23,.035),(.48,.039),(.74,.030),(.91,.017),(1,.0006)]:
            flare=(.070 if n<2 else .010)*sin(pi*t*.88)
            x=side*(.138+flare-(.035*t**2 if n>=2 else 0))+(.010 if n<2 else .005)*sin(j+t*6)*t
            y=.043+.145*depth+(.125 if n<2 else -.007)*smooth(t/.83)
            pts.append([x,y,1.9-t*(length+.027*sin(j*2.12)),w])
        h.lock(pts,normal=(side,depth,0),thickness=.30)
    for s in (-1,1):
        # Separate temple locks overlap the cheek in three-quarter view.
        for j in range(2):
            temple=[(.085,-.050,1.982,.012),(.101,-.082,1.926,.018),(.106,-.096,1.873,.022),
                    (.106,-.094,1.837,.021),(.095,-.087,1.809,.018),(.077,-.083,1.788,.012),(.065,-.080,1.785,.0005)]
            h.lock([(s*(x+.008*j),y+.010*j,z-.010*j,w) for x,y,z,w in temple],normal=(s*.30,-1,0))
        if n<2:
            for j in range(2):
                pts=[(.094,-.043,1.979,.014),(.122,-.064,1.917,.022),(.113,-.082,1.841,.023),
                     (.099,-.080,1.769,.019),(.120,-.107,1.704,.022),(.139,-.147,1.639,.018),
                     (.132,-.153,1.579,.014),(.104,-.139,1.538,.0004)]
                h.lock([(s*(x+.009*j),y+.012*j,z-.014*j,w*(.8 if n==1 else 1)) for x,y,z,w in pts],normal=(s*.35,-1,0))
        else:
            for j in range(3):
                pts=[(.086,-.039,1.986,.011),(.125,-.045,1.929,.022),(.131,-.065,1.871,.021),
                     (.126,-.066,1.815,.018),(.111,-.063,1.776,.013),(.095,-.068,1.756,.0004)]
                h.lock([(s*(x+.010*j),y+.016*j,z-.006*j,w) for x,y,z,w in pts],normal=(s*.45,-1,0))
        if n==2:
            pts=[(.105,-.012,1.914,.020),(.124,-.031,1.851,.033),(.102,-.066,1.787,.037),
                 (.082,-.087,1.742,.018),(.084,-.096,1.726,.014),(.092,-.108,1.697,.031),
                 (.084,-.123,1.647,.034),(.062,-.143,1.586,.001)]
            h.lock([(s*x,y,z,w) for x,y,z,w in pts],normal=(s*.16,-1,0),thickness=.63)
    obj=h.finish(key+'Hair',ASSETS/(key+'Fringe.png'));hair.bind(obj)
    if n==2:
        # Gold ties use the fabric atlas. Keep them in the hair wardrobe recipe.
        ties=Garment()
        for s in (-1,1):
            ties.grid(lambda u,t:A([s*.083+.021*sin(TAU*u),-.094-.016*cos(TAU*u),lerp(1.725,1.738,t)]),24,3,6)
        hair.bind(save(ties,key+'HairTies',ASSETS/(key+'CostumeFabric.png')))

def headwear(n,key,texture):
    g=Garment()
    if n==0:
        p=A([0,.068,2.008])
        for s in [-1,1]:
            def loop(u,t):
                return p+A([s*(.013+.172*u),.010+.012*sin(pi*u)-.021*t,
                             .007+.023*u+(.013+.033*u)*(1-2*t)-.013*sin(pi*u)])
            g.grid(loop,20,8,12)
            g.grid(lambda u,t:p+A([s*(.060+.092*t+(u-.5)*.052),.012+.050*t,-.002-.128*t+.019*abs(u*2-1)]),8,14,15)
        anchor=A([.118,-.064,1.980])
        fabric_bow(g,anchor,.034,15,.044)
        for j in range(5):
            a=j*TAU/5;g.gem(anchor+A([.017*sin(a),-.009,.016*cos(a)]),A([.009,.005,.011]),10)
        g.gem(anchor+[0,-.017,0],A([.009,.005,.009]),9)
    else:
        def cap(a,t):
            w=lerp(.118,.073,t);d=lerp(.114,.076,t)
            return A([sin(a)*w,.037-cos(a)*d,1.993+.070*t+.012*abs(sin(a))-.009*cos(a)])
        half_shell(g,cap,4,4,rows=10)
        g.grid(lambda u,t:lerp(cap(TAU*u,1),A([0,.04,2.069]),t),44,8,4)
        # Braid follows the folded seam along each side of the cap.
        for s in [-1,1]:
            g.tube(lambda t:cap(s*lerp(.38,2.8,t),.54)+A([s*.001,0,0]),.0018,6,steps=25)
        g.grid(lambda u,t:cap((u-.5)*2.3,1-t)+A([0,-.0023,0]),26,12,9)
    hair.bind(save(g,key+'Headwear',texture))

if __name__ == '__main__':
    for old in ('ForeheadBob','ShionaLongHair'):
        bpy.data.objects.remove(bpy.data.objects[old],do_unlink=True)
    for n,key in enumerate(IDS):
        texture=ASSETS/(key+'CostumeFabric.png')
        dress(n,key,texture);hairstyle(n,key);shoes(n,key,texture)
        if n<3:hose(n,key,texture)
        if n in (0,3):headwear(n,key,texture)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/FourHeroes.blend'))
