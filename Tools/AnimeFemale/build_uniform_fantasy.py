"""Build the four uniforms in AnimeFemale.blend. Pass the neutral UMA_3.blend after --."""
from pathlib import Path
import sys
import bpy
import numpy as np
ROOT=Path.cwd()
sys.path.insert(0,str(ROOT/'Tools/AnimeFemale'))
from build_four_heroes import (Garment, bod, lerp, smooth, shape_arm, weights, fabric_bow,
    half_shell, leg_ring, body, bp, hair, save, bind_skirt, fit_waist, PortraitHair, atlas_uv)
from build_period import TAU
A=np.array
sin,cos,pi=np.sin,np.cos,np.pi
assets=ROOT/'Assets/AnimeFemale'
keys=('Seifuku','AcademyBlazer','WingedValkyrie','Kunoichi')
body.data.calc_loop_triangles()
faces=A([t.vertices[:] for t in body.data.loop_triangles])
normals=A([v.normal[:] for v in body.data.vertices])

def skin_patch(g,field,low,high,select,tile,offset):
    """Cut two level contours in the neutral skin, retaining the skin weights at each cut."""
    values=field(bp)
    cache={}
    def add(i,j,t):
        if t<1e-7:j=i;t=0
        if t>1-1e-7:i=j;t=0
        key=(min(i,j),max(i,j),round(t if i<=j else 1-t,6))
        if key in cache:return cache[key]
        p=lerp(bp[i],bp[j],t);normal=lerp(normals[i],normals[j],t);w={}
        for k,share in ((i,1-t),(j,t)):
            for bone in body.data.vertices[int(k)].groups:
                name=body.vertex_groups[bone.group].name
                w[name]=w.get(name,0)+share*bone.weight
        cache[key]=len(g.p);g.p.append(p+offset*normal);g.weights.append(w);g.lining.append((0,0))
        g.uv.append(atlas_uv(tile,.5+.42*normal[0],np.clip((values[i]*(1-t)+values[j]*t-low)/(high-low),0,1)))
        return cache[key]
    for f in faces[select(bp[faces].mean(1))&(values[faces].max(1)>=low)&(values[faces].min(1)<=high)]:
        ids=[]
        for i,j in zip(f,np.roll(f,-1)):
            a,b=values[i],values[j]
            if low<=a<=high:ids.append(add(i,i,0))
            for cut in ([low,high] if b>a else [high,low]):
                if min(a,b)<cut<max(a,b):ids.append(add(i,j,(cut-a)/(b-a)))
        for i in range(1,len(ids)-1):g.f.append((ids[0],ids[i],ids[i+1]))

def petal(g,base,tip,width,tile,bend=(0,0,0),zone='body',across=None):
    base,tip,bend=map(A,(base,tip,bend));axis=tip-base
    if across is None:across=A([axis[2],0,-axis[0]])
    across=A(across);across=across/max(np.linalg.norm(across),1e-8)
    def surface(u,t):
        k=2*u-1
        w=width*(.12*(1-t)+sin(pi*t)**.72*(1-.25*t)+.004)
        p=lerp(base,tip,t)+bend*sin(pi*t)+across*k*w
        p[1]-=.26*w*(1-k*k)
        return p
    g.grid(surface,8,15,tile,zone)

def relief_plate(g,outline,size,tile,pos):
    """Tessellate a concave illustration silhouette onto a curved, closed plate."""
    from mathutils import Vector
    from mathutils.geometry import tessellate_polygon
    pts=A(outline,dtype=float)/size
    tris=tessellate_polygon([[Vector((u,v,0)) for u,v in pts]])
    indices={}
    def vertex(uv,depth):
        key=(*np.round(uv,6),depth)
        if key not in indices:
            u,v=uv;indices[key]=len(g.p);p=pos(u,v,depth)
            g.p.append(p);g.uv.append(atlas_uv(tile,u,v));g.weights.append(weights(p,'body'))
        return indices[key]
    steps=4
    for i,j,k in tris:
        a,b,c=pts[[i,j,k]]
        for depth in (0,1):
            def at(v,w):
                return vertex(a+(b-a)*v/steps+(c-a)*w/steps,depth)
            for v in range(steps):
                for w in range(steps-v):
                    t=[at(v,w),at(v+1,w),at(v,w+1)]
                    g.f.append(t if depth==0 else t[::-1])
                    if v+w+1<steps:
                        t=[at(v+1,w),at(v+1,w+1),at(v,w+1)]
                        g.f.append(t if depth==0 else t[::-1])
    for a,b in zip(pts,np.roll(pts,-1,axis=0)):
        for k in range(steps):
            x=lerp(a,b,k/steps);y=lerp(a,b,(k+1)/steps)
            g.f.append((vertex(x,0),vertex(y,0),vertex(y,1),vertex(x,1)))

def uniform_ring(n,a,z):
    top=[1.34,1.33,1.31,1.34][n];bottom=[.956,.952,.977,.977][n]
    t=np.clip((top-z)/(top-bottom),0,1)
    rx=np.interp(t,[0,.26,.54,1],[.147,.191,.235,[.301,.291,.251,.25][n]])
    ry=np.interp(t,[0,.26,.54,1],[.117,.157,.192,[.214,.210,.199,.203][n]])
    phase=(a*(16 if n==0 else 20)/TAU+.022*sin(pi*t))%1
    fold=(.002+.010*t)*np.interp(phase,[0,.12,.25,.86,1],[-1,-.9,1,.24,-1]) if n<2 else .004*cos(8*a)*t
    return A([(rx+fold)*sin(a),.021-(ry+fold)*cos(a),z])

def jacket(n,a,t):
    low=[1.337,1.167,1.316,1.357][n];high=[1.705,1.711,1.696,1.712][n]
    z=lerp(high,low,t)+(.013*(1-abs(sin(a*2.7)))*t**4 if n==1 else 0)
    if n==0:
        # The bib stops below the collarbones, leaving the neck opening clear.
        z-=.048*max(0,cos(a))**5*(1-t)**4
    if n in (1,2):
        heights=([1.703,1.688,1.666,1.615,1.51,1.405,1.29,1.167] if n==1 else
                 [1.707,1.691,1.666,1.623,1.566,1.49,1.405,1.316])
        z=np.interp(t,np.linspace(0,1,len(heights)),heights)
    ease=[.017,.014,.012,.005][n]
    p=bod(a,max(z,1.25),ease);p[2]=z
    hip=uniform_ring(n,a,z)+A([sin(a),-cos(a),0])*.012
    if n==1:p=lerp(p,hip,smooth((1.348-z)/.13))
    if n==0:p[:2]*=1+.12*t**2
    if n==3:p[0]*=1-.13*smooth((z-1.60)/.09)
    return p

def armcloth(g,n,s):
    # Short bell sleeve, blazer sleeve, armoured bracer or split wrapped sleeve.
    start,end=[(-.054,.193),(-.055,.558),(.337,.557),(.136,.579)][n]
    radii=[[.050,.086,.082,.073,.077],[.052,.080,.073,.054,.050],
           [.055,.061,.055,.045,.046],[.060,.064,.055,.041,.037]][n]
    def sleeve(a,t,extra=0):
        d=lerp(start,end,t)
        return shape_arm(s,d,a,np.interp(t,[0,.18,.36,.68,1],radii)+extra)
    g.grid(lambda u,t:sleeve(np.arccos(2*u-1),t),26,26,2,'arm')
    g.grid(lambda u,t:sleeve(pi+pi*u,t),26,26,4 if n!=2 else 6,'arm')
    bands=[[(.81,1,5),(.85,.87,8),(.91,.93,8)],[(.975,1.025,8)],
           [(0,.08,6),(.83,.91,6),(.96,1.02,8)],
           [(.03,.07,7),(.54,.578,6),(.60,.64,6),(.85,.89,6),(.96,1,6)]][n]
    for lo,hi,tile in bands:
        g.grid(lambda u,t:sleeve(TAU*u,lerp(lo,hi,t),.0024),36,4,tile,'arm')
    if n==2:
        q=sleeve(.42,0,.002);petal(g,q,sleeve(.32,0)+[s*.035,-.013,.065],.035,14,zone='arm')
        q=sleeve(1.38,.92);g.gem(q,A([.018,.011,.018]),6,'arm')

def cape_ring(a,z):
    t=np.clip((1.68-z)/1.47,0,1)
    return A([(lerp(.182,.603,t)+.019*sin(12*a)*t)*sin(a),
              .058+.13*t-(.14+.13*t)*cos(a),z])

def valk_cape(g):
    start=len(g.p)
    for s in (-1,1):
        def mantle(u,t):
            a=s*lerp(1.45,pi,u)
            low=.328+.12*u+.086*(1+cos(10*pi*u))
            return cape_ring(a,lerp(1.66,low,t))
        g.grid(mantle,60,32,9,'skirt')
        for tier in range(3):
            for j in range(8):
                u=(j+.37)/8;a=s*lerp(1.25,pi,u)
                z=1.55-tier*.29-.05*(j%2)
                tipz=z-(.54+.08*tier)+.10*u
                radial=A([sin(a),-cos(a),0]);across=A([cos(a),sin(a),.05])
                base=cape_ring(a,z)+radial*(.018+(2-tier)*.011)
                tip=cape_ring(a-s*.17,tipz)+radial*(.024+(2-tier)*.010)
                petal(g,base,tip,.074+.012*tier,10 if j<4 else 15,
                      bend=radial*.032,zone='skirt',across=across)
        # The foremost vanes fan out in the picture plane. They overlap the
        # cape shell on both sides and keep separated tips in profile.
        for tier in range(3):
            for j in range(4):
                rootz=1.60-tier*.34-.025*j
                tipz=rootz-.59-.063*j
                bx=.16+.09*tier+.017*j
                tx=.30+.098*tier+.048*j
                base=A([s*bx,.073+.026*j,rootz])
                tip=A([s*tx,-.065+.035*j,tipz])
                petal(g,base,tip,.077+.008*tier,10,bend=(s*.022,-.030,.010),zone='skirt')
    for i in range(start,len(g.p)):
        p=g.p[i]
        # Tuck the upper layers behind the cuirass. Spread the feathers back
        # gradually below the hips and retain their full sweep at the hem.
        hang=smooth((1.68-p[2])/.23)
        hem=smooth((1.34-p[2])/1.04)
        # Turn the upper side vanes behind the bracers while retaining space
        # between feather layers. Ease the width out over the full lower fan.
        side=smooth((abs(p[0])-.065)/.16)
        back=.080+.012*hang+.53*p[1]+.142*side*smooth((1.68-p[2])/.17)
        p[1]=lerp(p[1]+.205*hang,back,(1-hem)*smooth((1.67-p[2])/.08))
        p[0]*=1-.49*hang*(1-hem)
        if p[2]>1.22:g.weights[i]=weights(p,'body')
    return range(start,len(g.p))

def outfit(n):
    key=keys[n];g=Garment();tex=assets/(key+'Fabric.png')
    if n==3:
        def tunic_field(p):
            x,y,z=p.T
            # Cut an actual armhole through the outer shoulder and armpit.
            inset=np.interp(z,[1.31,1.50,1.59,1.66,1.70,1.74],[.23,.199,.164,.149,.095,.058])
            return np.minimum.reduce([z-1.315,1.739-z,inset-abs(x)])
        skin_patch(g,tunic_field,0,1,lambda p:abs(p[:,0])<.26,4,.009)
        for i,p in enumerate(g.p):
            x,y,z=p
            if y>.052:continue
            ang=np.arctan2(x,.031-y)
            u=np.clip(.5+.54*sin(ang),0,1)
            v=np.interp(z,[1.315,1.38,1.49,1.62,1.68,1.739],[1,.94,.71,.35,.15,0])
            g.uv[i]=atlas_uv(0,u,v)
    else:half_shell(g,lambda a,t:jacket(n,a,t),0,4,rows=34)
    arms_start=len(g.p)
    for s in [-1,1]:
        if n==3:
            along=lambda p:(abs(p[:,0])-.175)*.71+(1.621-p[:,2])*.704
            arm=lambda p:(s*p[:,0]>.225)&(p[:,2]>1.05)
            skin_patch(g,along,.128,.656,arm,4,.005)
            for lo,hi in [(.144,.159),(.377,.391),(.403,.418),(.522,.536),(.565,.575)]:
                skin_patch(g,along,lo,hi,arm,6,.008)
            p=shape_arm(s,.151,.4,.062)
            first=len(g.p);fabric_bow(g,p,.021,7,.041)
            for i in range(first,len(g.p)):g.weights[i]=weights(p,'arm')
            continue
        first=len(g.p);armcloth(g,n,s)
        for i in range(first,len(g.p)):g.weights[i]=weights(g.p[i],'arm')
    arm_ids=range(arms_start,len(g.p))
    if n==0:
        # Broad square flap down the back. Parallel piping turns with the flap.
        def flap(u,t):
            a=lerp(1.07,TAU-1.07,u);z=lerp(1.70,1.56+.065*cos(a)**2*(1+cos(a)),t)
            p=bod(a,z,.023);p[0]*=1+.055*t;return p
        g.grid(flap,46,12,5)
        for v in [.87,.94]:g.tube(lambda t:flap(t,v),.0027,8,steps=45)
    if n==1:
        for s in (-1,1):
            g.grid(lambda u,t:jacket(n,s*lerp(.57,1.27,u),lerp(.746,.787+.009*sin(pi*u),t))+[s*.001,-.002,0],13,4,4)
    if n==2:
        g.grid(lambda u,t:bod(TAU*u,lerp(1.718,1.688,t),.003),40,6,6)
        for s in [-1,1]:
            outline=[(184,57),(185,43),(180,33),(174,40),(153,24),(154,36),(125,30),
                     (136,43),(90,40),(107,55),(53,70),(78,82),(23,121),(57,119),
                     (20,162),(62,147),(44,175),(79,154),(54,196),(101,151),
                     (123,130),(116,158),(138,140),(144,178),(158,137),(165,104),
                     (182,100),(193,89),(194,72)]
            def pauldron(u,v,depth):
                x=lerp(.332,.087,u)
                return A([s*x,-.102+.12*(1-u)**1.5-.026*sin(pi*v)+.015*depth,1.733-.232*v])
            relief_plate(g,outline,A([208,202]),12,pauldron)
    if n==3:
        skin_patch(g,lambda p:p[:,2],1.025,1.29,lambda p:abs(p[:,0])<.34,13,.006)
        half_shell(g,lambda a,t:bod(a,lerp(1.393,1.30,t),.022+.003*cos(t*6*pi)),7,7,rows=10)
    skirt_start=len(g.p)
    def skirt(a,t):
        hem=[.956,.952,1.00,.988][n]+(.004*cos(16*a) if n<2 else .026*abs(sin(a*2.4)))
        z=lerp([1.35,1.327,1.317,1.34][n],hem,t)
        return uniform_ring(n,a,z)
    if n<2:
        # Sample each pleat return explicitly all the way around the hem.
        for section in range(4):
            g.grid(lambda u,t:skirt((section-.5+u)*TAU/4,t),50,22,1 if section==0 else 5,'skirt')
    elif n==2:
        half_shell(g,skirt,1,4,'skirt',rows=22)
        for s in (-1,1):
            for j in range(4):
                a=s*(.69+.59*j)
                p=uniform_ring(n,a,1.31);q=uniform_ring(n,a+.10*s,.984+.02*j)
                radial=A([sin(a),-cos(a),0])
                petal(g,p+.008*radial,q+.026*radial,.075,14,bend=.018*radial,zone='skirt',across=[cos(a),sin(a),0])
        p=uniform_ring(n,-.80,1.312)+[-.012,-.034,0];fabric_bow(g,p,.093,7,.213)
        g.tube(lambda t:uniform_ring(n,lerp(-1.25,1.50,t),lerp(1.313,1.223,t))+[.006*sin(lerp(-1.25,1.50,t)),-.014*cos(lerp(-1.25,1.50,t)),0],.016,15,'skirt',steps=30)
    else:
        # Short black under-shorts are visible between the three overlapping tunic panels.
        for left,right,drop in [(-.51,.32,-.022),(.86,2.04,.052),(-2.04,-.91,.050),(1.99,TAU-1.99,.026)]:
            def panel(u,t):
                a=lerp(left,right,u)+.23*(1-t)-.07*t
                p=skirt(a,t);p[2]+=drop*t;p[:2]+=A([sin(a),-cos(a)])*.004;return p
            g.grid(panel,25,17,4,'skirt')
            for edge in (0,1):g.tube(lambda t:panel(edge,t),.004,6,'skirt',steps=17)
        p=bod(.84,1.337,.037)
        g.gem(p,A([.029,.022,.027]),7)
        for j in range(2):
            def tail(u,t):
                a=lerp(.80,1.08+.25*j,t)+(.31-.08*j)*(2*u-1)
                z=lerp(1.34,.944+.19*j+.018*(2*u-1),t)
                return uniform_ring(3,a,z)+[.017*sin(a),-.022*cos(a),0]
            g.grid(tail,10,19,7,'skirt')
    skirt_ids=list(range(skirt_start,len(g.p)))
    cape_ids=valk_cape(g) if n==2 else range(0)
    fit_waist(g,[1.34,1.34,1.32,1.35][n],[.055,.085,.10,.10][n],loose=set(arm_ids).union(cape_ids))
    obj=save(g,key+'Outfit',tex)
    guide=cape_ring if n==2 else lambda a,z:uniform_ring(n,a,z)
    bind_skirt(obj,skirt_ids+list(cape_ids),True,lambda a,z,_:guide(a,z),hem_z=.21 if n==2 else .95)

def hairdo(n):
    if n==2:
        from valkyrie_hair import build
        return build(assets/'WingedValkyrieFringe.png')
    h=PortraitHair();h.shell()
    # Curved painted fringe with each tip sampled on the silhouette, not a flat card.
    lengths=[[1.92,1.85,1.67,1.72,1.53,1.61,1.48,1.68,1.75,1.55,1.45,1.59,1.55,1.74,1.98],
             [1.97,1.80,1.63,1.68,1.50,1.61,1.42,1.62,1.73,1.58,1.47,1.59,1.55,1.74,1.96],
             [1.97,1.83,1.72,1.76,1.65,1.51,1.64,1.46,1.29,1.20,1.28,1.43,1.56,1.72,1.92],
             [1.99,1.81,1.70,1.63,1.67,1.42,1.54,1.50,1.64,1.48,1.40,1.59,1.61,1.77,1.98]][n]
    us=np.linspace(0,1,73);ts=np.linspace(.012,1,22)
    def bang(u,t):
        a=lerp(-1.36,1.36,u);p=hair.crown(a,t*np.interp(u,np.linspace(0,1,len(lengths)),lengths))
        return p+A([.007*sin(a),-.013*cos(a),.002])
    first=len(h.uv);h.surface(A([[bang(u,t) for u in us] for t in ts]),us)
    h.uv[first:]=[(.501+.498*u,.999-.998*t) for t in ts for u in us]
    for j,a in enumerate(np.linspace(1.14,TAU-1.14,21)):
        sx,sy=sin(a),-cos(a)
        path=[[*hair.crown(a,p),w] for p,w in [(.10,.005),(.59,.024),(1.08,.033),(1.48,.034)]]
        reach=[.49,.56,.60,.127][n]+.028*sin(j*1.42)
        for t in np.linspace(.12,1,9):
            wave=sin(j*.64+5.0*t)
            r=.139+[.066,.053,.179,-.031][n]*sin(pi*t*.77)
            x=sx*r+(.047 if n==2 else .008)*wave*t
            y=.041+sy*.141+(.123 if n<3 else .04)*smooth(t/.5)+.014*t*wave
            path.append([x,y,1.894-reach*t,.037*(1-t**2)+.00055])
        h.lock(path,normal=(sx,sy,0),thickness=.32)
    for side in (-1,1):
        for j in range(3):
            path=[[*hair.crown(side*(.80+.085*j),p),w] for p,w in [(.48,.013),(1.00,.021),(1.46,.021)]]
            for t in np.linspace(.08,1,9):
                x=.119+.009*j+.018*sin(4*t+j)*t+(.04 if n==2 else .01)*t
                y=-.069-.067*t if n<3 else -.074+.010*t
                path.append([side*x,y,1.901-[.38,.46,.48,.21][n]*t+.012*j,.018*(1-t**2)+.0005])
            h.lock(path,normal=(side*.38,-1,0),thickness=.39)
    if n==3:
        # Fan the high ponytail off the rear knot and across the right shoulder.
        for j in range(18):
            a=j*TAU/18;path=[]
            for t in np.linspace(0,1,14):
                r=.020+.042*sin(pi*t)**.7
                x=-.015-.201*smooth(t)+.043*sin(TAU*t)+r*cos(a)
                y=.110+.145*sin(pi*t*.79)+r*sin(a)
                z=2.045+.078*sin(pi*min(t/.50,1))-(.49+.055*cos(2*a))*t**1.22
                path.append([x,y,z,.020*(1-t**2)+.00055])
            h.lock(path,normal=(cos(a),sin(a),0),thickness=.57)
    h.uv[:]=[(x*2/3,y) for x,y in h.uv]
    # Individual tapered fringe locks open narrow gaps over the eyebrows.
    for j in range(11):
        end=lerp(-1.33,1.33,j/10)
        reach=np.interp(j/10,np.linspace(0,1,len(lengths)),lengths)+(.18 if n!=2 else .13)
        root=(.34 if n==2 else -.09)+.28*end
        path=[]
        for t in np.linspace(0,1,11):
            a=lerp(root,end,t)+(.22 if n==2 else .11)*sin(pi*t)
            phi=lerp(.36,reach,t)
            q=hair.crown(a,phi)+A([sin(a),-cos(a),.18])*(.015+.003*sin(j))
            width=.001+.020*(sin(pi*(.06+.94*t))**.83)
            path.append([*q,width])
        start=len(h.uv)
        h.lock(path,normal=(sin(end)*.55,-1,.12),thickness=.37)
        rows=(len(h.uv)-start)//7
        h.uv[start:]=[(2/3+((j%3)+.04+.92*x)/9,.994-.988*t) for t in np.linspace(0,1,rows)
                      for x in (1+cos(np.linspace(0,TAU,7)))*.5]
    hair.bind(h.finish(keys[n]+'Hair',assets/(keys[n]+'Fringe.png')))

def headdress(n):
    key=keys[n];g=Garment()
    if n==2:
        def circlet(u,t):
            a=lerp(-1.48,1.48,u);b=lerp(-.56,-.13,t)
            return A([.156*sin(a)*cos(b),.042+.158*sin(b),1.888+.163*cos(a)*cos(b)])
        g.grid(circlet,60,8,14)
        g.tube(lambda t:circlet(t,1),.004,6,steps=58)
        for s in (-1,1):
            outline=[(56,7),(65,36),(82,72),(108,110),(124,140),(136,170),(141,194),(138,235),
                     (135,257),(128,266),(115,255),(104,251),(85,237),(101,236),(80,229),(58,209),
                     (88,207),(58,190),(29,150),(68,168),(48,134),(27,82),(69,118),(57,88),(52,63),(51,39)]
            def wing(u,v,depth):
                return A([s*lerp(.280,.085,u),-.092+.061*(1-u)+.013*depth-.015*sin(pi*v),
                          lerp(2.258,1.824,v)])
            relief_plate(g,outline,A([157,297]),11,wing)
            anchor=A([s*.127,-.085,1.906])
            petal(g,anchor,anchor+[s*.010,-.010,-.069],.019,14)
    elif n==3:
        p=A([-.012,.114,2.043])
        fabric_bow(g,p,.073,7,.112)
        g.gem(p,A([.033,.029,.025]),7)
    elif n==1:
        for j in range(2):
            def pin(t):
                p=hair.crown(lerp(.77,1.24,t),lerp(1.57,1.33,t)+j*.087)
                return p+[.012,-.011,.002]
            g.tube(pin,.0027,8,steps=12)
    hair.bind(save(g,key+'Headwear',assets/(key+'Fabric.png')))

def leg_band(g,side,tile,surface,cols=46,rows=12):
    skin=[]
    def point(u,t):
        angle,z,pad=surface(u,t)
        p,w=leg_ring(side,angle,z,pad)
        skin.append(w);return p
    start=len(g.p);g.grid(point,cols,rows,tile)
    g.weights[start:]=skin

def fantasy_feet(n):
    key=keys[n];tex=assets/(key+'Fabric.png');g=Garment()
    ninja=n==3
    if ninja:
        # The stockings end at the ankle, keeping the toes visible in the open sandals.
        for s in (-1,1):
            leg_band(g,s,11,lambda u,t:(TAU*u,lerp(.115,.942,t),.0055),52,38)
            for lo,hi,tile in [(.904,.925,7),(.936,.945,13)]:
                leg_band(g,s,tile,lambda u,t:(TAU*u,lerp(lo,hi,t),.0072),44,4)
            p,w=leg_ring(s,pi/2,.91,.009);first=len(g.p);fabric_bow(g,p,.027,7,.059)
            g.weights[first:]=[w]*(len(g.p)-first)
        save(g,key+'Hosiery',tex);g=Garment()
    from build_four_heroes import tree,tri
    from mathutils.geometry import barycentric_transform
    from mathutils import Vector
    axes=[Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))]
    for s in (-1,1):
        first=len(g.p)
        heights=[.012,.027,.046,.065,.088,.107,.129,.150]
        front=[-.179,-.180,-.163,-.120,-.065,-.024,-.006,.012]
        back=[.112,.115,.116,.115,.111,.105,.096,.092]
        widths=[.056,.059,.060,.057,.050,.046,.041,.041]
        def last(a,z):
            lo=np.interp(z,heights,front);hi=np.interp(z,heights,back)
            y=.5*((lo+hi)-(hi-lo)*cos(a))
            axis=.217-.27*(y-.039)-.011*smooth((z-.085)/.065)
            return A([s*(axis+np.interp(z,heights,widths)*sin(a)),y,z])
        def upper(u,t):
            z=lerp(.012,.15,t)
            lo=np.interp(z,heights,front);hi=np.interp(z,heights,back)
            cut=np.arccos(np.clip((lo+hi+2*.116)/(hi-lo),-1,1)) if ninja else 0
            return last(lerp(cut,TAU-cut,u),z)
        g.grid(upper,58,26,13 if ninja else 8)
        if ninja:
            for edge in (0,1):
                g.tube(lambda t:upper(edge,t*.43),.0028,6,steps=12)
        else:
            # Sabaton plates cross the instep and overlap the greave at the ankle.
            for z in [.043,.071,.099,.127]:
                g.grid(lambda u,t:last(lerp(-1.30,1.30,u),z+.010*t)+
                       [.002*s*sin(lerp(-1.30,1.30,u)),-.003*cos(lerp(-1.30,1.30,u)),0],25,4,6)
        def bottom(u,t,z):
            p=last(TAU*u,.012);p[:2]=lerp(p[:2],A([s*.230,-.027]),t);p[2]=z;return p
        g.grid(lambda u,t:bottom(u,0,lerp(-.006,.012,t)),58,3,13)
        for z in (-.006,.012):g.grid(lambda u,t:bottom(u,t,z),58,4,13)
        for i in range(first,len(g.p)):
            hit,_,face,_=tree.find_nearest(g.p[i]);ids=tri[face]
            shares=barycentric_transform(hit,*(body.data.vertices[int(k)].co for k in ids),*axes)
            ws={}
            for k,share in zip(ids,shares):
                for bone in body.data.vertices[int(k)].groups:
                    name=body.vertex_groups[bone.group].name
                    ws[name]=ws.get(name,0)+max(share,0)*bone.weight
            g.weights[i]=ws
        height=.628 if ninja else .704
        def shin(u,t):
            a=TAU*u
            z=lerp(.113,height+(.023 if ninja else .071)*cos(a)-.021*cos(2*a),t)
            return a,z,(.011 if ninja else .014)+.008*sin(pi*t)
        if ninja:
            leg_band(g,s,4,shin,58,24)
            for z in [.156,.211,.570]:
                leg_band(g,s,6,lambda u,t:(TAU*u,z+.011*t+.013*sin(TAU*u),.0165),50,4)
        else:
            for front in (True,False):
                def plate(u,t):
                    a=lerp(-1.35,1.35,u) if front else lerp(1.35,TAU-1.35,u)
                    return shin(a/TAU,1-t)
                leg_band(g,s,3 if front else 6,plate,36,30)
            for j in range(2):
                p,w=leg_ring(s,.35+.3*j,.515,.022)
                tip,_=leg_ring(s,1.09+.34*j,.701+.037*j,.030)
                first=len(g.p);petal(g,p,tip+[s*.027,0,.015],.028,14)
                g.weights[first:]=[w]*(len(g.p)-first)
            leg_band(g,s,6,lambda u,t:(TAU*u,lerp(.153,.177,t)+.020*cos(TAU*u),.017),44,5)
    save(g,key+'Footwear',tex)

if __name__=='__main__':
    for old in ('ForeheadBob','ShionaLongHair'):
        bpy.data.objects.remove(bpy.data.objects[old],do_unlink=True)
    for n in range(4):
        outfit(n);hairdo(n)
        if n:headdress(n)
        if n>=2:fantasy_feet(n)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/UniformFantasy.blend'))
