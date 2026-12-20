"""Build the editable outfits and hairstyles on AnimeFemale.blend. Pass UMA_3.blend after --."""
from pathlib import Path
import sys
import bpy
import numpy as np
ROOT=Path.cwd()
sys.path.insert(0,str(ROOT/'Tools/AnimeFemale'))
from build_uniform_fantasy import (Garment, bod, half_shell, shape_arm, skin_patch, leg_band,
    save, fit_waist, bind_skirt, PortraitHair, hair, lerp, smooth, TAU, leg_ring)
from build_four_heroes import hose
from build_roc_elaina import pumps
from build_period import lace_boots
from build_vestments import body
from boot_shafts import fit_boot_shafts

A=np.array
pi,sin,cos=np.pi,np.sin,np.cos
KEYS=('Yukine','Sayuri','PearlKnight','Noir')
ASSETS=ROOT/'Assets/AnimeFemale'
WAIST=(1.32,1.325,1.32,1.345)
HEM=(.937,.934,.946,.265)

def ring(n,a,z,pad=0):
    t=np.clip((WAIST[n]-z)/(WAIST[n]-HEM[n]),0,1)
    rx=np.interp(t,[0,.18,.45,1],[.147,.181,.221,[.265,.269,.247,.407][n]])
    ry=np.interp(t,[0,.22,.53,1],[.124,.150,.180,[.205,.201,.181,.290][n]])
    if n==3:
        # Flare through the pelvis before the long fall of the skirt. Scaling
        # these hip sections by total gown length makes the upper tube too narrow.
        levels=[HEM[n],.66,.89,1.01,1.12,1.20,1.275,WAIST[n]]
        rx=np.interp(z,levels,[.310,.286,.263,.248,.230,.210,.180,.150])
        # The train carries the flare. The two front slits hang almost straight
        # from the waistband, with a small allowance over the upper thighs.
        back_depth=np.interp(z,levels,[.289,.260,.235,.218,.198,.180,.148,.123])
        front_depth=np.interp(z,levels,[.202,.164,.150,.150,.150,.147,.138,.123])
        ry=lerp(back_depth,front_depth,smooth(cos(a)/.66))
    elif n<3:
        sizes=([.144,.166,.190,.249],[.146,.169,.202,.267],[.147,.172,.202,.242])[n]
        rx=np.interp(t,[0,.23,.52,1],sizes)
        ry=np.interp(t,[0,.23,.52,1],[.121,.146,.165,.198 if n!=2 else .183])
    if n==0:
        phase=(a*18/TAU+.05*t)%1
        fold=(.002+.013*t)*np.interp(phase,[0,.12,.24,.86,1],[-1,-.85,1,.36,-1])
    else:fold=.002+.009*t*cos((14 if n==3 else 10)*a+.19*sin(4*a))
    return A([(rx+fold+pad)*sin(a),.018-(ry+fold+pad)*cos(a),z])

def blouse(n,a,z,pad=0):
    outer=bod(a,z,(.010 if n==0 else .007)+pad)
    lower=ring(n,a,z,.010+pad)
    if n==2:
        return lerp(outer,ring(n,a,z,pad),smooth((WAIST[n]+.100-z)/.100))
    return lerp(outer,lower,smooth((WAIST[n]+.033-z)/.092))

def bow(g,p,scale,tile,tail_length):
    for s in (-1,1):
        def loop(u,t):
            f=sin(pi*u)
            return p+scale*A([s*f*(.90+.10*sin(pi*t)),.24*sin(TAU*u)-.13*sin(pi*t)*f,
                            .32*f+(1-2*t)*(.075+.37*f**.78)])
        g.grid(loop,20,8,tile)
        def tail(u,t):
            return p+A([scale*s*(.11+.45*t+(u-.5)*(.37+.22*t)),
                        scale*(-.12+.06*sin(pi*t)),-tail_length*t+.010*abs(2*u-1)*t])
        g.grid(tail,8,10,tile)
    g.gem(p-[0,.007,0],scale*A([.21,.18,.21]),tile)

def arms(g,n,s):
    end=.170 if n==2 else .558
    def sleeve(a,t,extra=0):
        sizes=([.050,.081,.072,.051,.048], [.050,.079,.073,.057,.062],
               [.050,.079,.085,.077,.060],[.049,.078,.069,.050,.046])[n]
        r=np.interp(t,[0,.20,.48,.83,1],sizes)+extra
        return shape_arm(s,lerp(-.054,end,t),a,r)
    g.grid(lambda u,t:sleeve(TAU*u,t),38,22,2,'arm')
    bands=([(0.84,1,8),(.924,.951,6),(.967,1,6)],[(.835,1,8)],[(.85,1,6)],[(.884,1,8),(.895,.914,9)] )[n]
    for lo,hi,tile in bands:
        pad=.006 if n==0 and tile==6 or n==3 and tile==9 else .003
        g.grid(lambda u,t:sleeve(TAU*u,lerp(lo,hi,t),pad),40,4,tile,'arm')
    if n==1:g.gem(sleeve(.55,.93,.006),A([.006,.005,.007]),9,'arm')
    if n==2:
        # The gloves follow the neutral hand mesh all the way to the fingertips.
        along=lambda p:(abs(p[:,0])-.175)*.71+(1.621-p[:,2])*.704
        skin_patch(g,along,.196,1.15,lambda p:(s*p[:,0]>.23)&(p[:,2]>.87),11,.0036)

def cape(g,n):
    for s in [-1,1]:
        def piece(u,t,pad=0):
            gap=lerp(.02,.067 if n==3 else .027,t)
            a=s*lerp(gap,pi,u)
            low=1.543+.027*abs(sin(a))**2 if n==3 else 1.394+.060*abs(sin(a))**1.4
            p=blouse(n,a,lerp(1.706,low,t),.015+.007*t)
            p[0]+=.110*sin(a)*t**.75 if n==3 else .120*sin(a)*t**.83
            p[1]-=.009*t*cos(a)
            return p+A([sin(a),-cos(a),.2])*pad
        g.grid(piece,38,19,5)
        g.grid(lambda u,t:piece(u,lerp(.91 if n==1 else .920,.995,t),.0036),38,4,7 if n==1 else 8)
        if n==3:
            g.tube(lambda t:piece(0,t),.003,8,steps=18)
        else:
            # Blue tie below the small red throat bow, over the white cape.
            def tie(u,t):
                a=s*(.025+.066*t+(u-.5)*(.08+.18*t))
                return blouse(n,a,lerp(1.673,1.393+.011*abs(2*u-1),t),.046)
            g.grid(tie,10,25,7)
    if n==1:
        p=blouse(n,0,1.689,.036)
        bow(g,p,.041,4,.035)
    else:
        def neck(u,t):
            a=TAU*u
            return bod(a,lerp(1.724+.003*cos(23*a),1.692,t),.004+.003*(1-t)*cos(23*a))
        g.grid(neck,100,6,8)

def top_details(g,n):
    if n in (1,3):cape(g,n)
    if n==0:
        # Sailor collar, inset undershirt, twin wine stripes and high collar back.
        def inset(u,t):
            a=(2*u-1)*lerp(.63,.018,t)
            return blouse(n,a,lerp(1.715,1.594,t),.015)
        g.grid(inset,25,12,7)
        for side in (-1,1):
            def collar(u,t):
                a=side*lerp(.005,pi,u)
                low=np.interp(u,[0,.22,.49,.80,1],[1.575,1.611,1.635,1.574,1.566])
                high=1.695-.055*max(0,cos(a))**2
                return blouse(n,a,lerp(high,low,t),.014+.002*t)+[side*.027*sin(pi*u)*t,0,0]
            g.grid(collar,38,10,8)
            for v0 in (.68,.88):
                g.grid(lambda u,t:collar(u,lerp(v0,v0+.065,t))+[0,-.0006,.0008],38,3,6)
            def pocket(u,t):
                a=side*lerp(.50,1.03,u)
                return blouse(n,a,1.241+.018*u-.014*t,.016)
            g.grid(pocket,12,3,10)
        def badge(u,t):
            a=lerp(.40,.82,u)
            z=lerp(1.545,1.478+.013*abs(2*u-1),t)
            return blouse(n,a,z,.016)
        g.grid(badge,16,14,12)
        g.tube(lambda t:blouse(n,.019,lerp(1.573,1.145,t),.003),.0017,10,steps=27)
        for z in np.linspace(1.559,1.222,4):
            p=blouse(n,0,z,.009)
            g.gem(p,A([.009,.0035,.009]),10);g.gem(p+[0,-.003,0],A([.0065,.002,.0065]),8)
    if n==2:
        def neck(u,t):
            a=TAU*u
            return bod(a,lerp(1.747-.007*max(0,cos(a)),1.677-.017*cos(a),t),.007+.008*sin(pi*t))
        g.grid(neck,52,12,5)
        g.tube(lambda u:neck(u,1),.0045,6,steps=50)
        for s in (-1,1):
            def gold(u,t):
                a=s*(.58+.11*sin(pi*t))+(u-.5)*.065
                return blouse(n,a,lerp(1.684,WAIST[n],t),.003)
            g.grid(gold,7,26,6)
    if n==1:
        g.tube(lambda t:blouse(n,0,lerp(1.45,WAIST[n],t),.003),.0033,8,steps=15)

def dress(n,key,tex):
    g=Garment();top=WAIST[n];hem=HEM[n]
    def bodice(a,t):
        low=1.121+.007*cos(2*a) if n==0 else top if n==2 else top-.012
        return blouse(n,a,lerp(1.700,low,t))
    half_shell(g,bodice,0,4,rows=32)
    top_details(g,n)
    start=len(g.p)
    for s in (-1,1):arms(g,n,s)
    armids=range(start,len(g.p))
    first=len(g.p)
    def base(a,t,pad=0):
        z=lerp(top,hem+.004*cos(12*a),t)
        return ring(n,a,z,pad)
    if n==3:
        # Two physical slits. The central panel covers the front while the side panels retreat.
        central_start=first
        for section in (0,1,2):
            def angle(u,t):
                gap=np.clip((t-.32)/.68,0,1)
                opening=.095*smooth(gap/.24)+.145*gap
                centre=lerp(.41,.56,gap)
                spans=[(-centre+opening,centre-opening),(centre+opening,pi),(-pi,-centre-opening)]
                lo,hi=spans[section];return lerp(lo,hi,u)
            def basque_hem(a):
                u=abs(a)/pi
                return 1.285-.064*max(0,1-abs(u-.21)/.21)-.021*sin(pi*u)
            def skirt(u,t):
                a=angle(u,t)
                z=lerp(top,hem+.004*cos(12*a),t)+(basque_hem(a)-top)*(1-smooth(t/.32))
                return ring(n,a,z,.013*(1-smooth(t/.16)))
            # Sew the white jacket edge into the skirt grid. Overlapping
            # shells at the waist can swap depth order as the knee lifts.
            def basque(u,t):
                a=angle(u,0)
                return ring(n,a,lerp(top+.016,basque_hem(a),t),.013)
            g.grid(lambda u,t:basque(u,.84*t),34,10,4,'skirt')
            g.grid(lambda u,t:basque(u,lerp(.84,1,t)),34,4,8,'skirt')
            g.grid(skirt,34,35,1,'skirt')
            for edge in ((0,1) if section==0 else (0,) if section==1 else (1,)):
                g.tube(lambda t:skirt(edge,lerp(.32,1,t)),.0038,8,'skirt',steps=25)
            g.grid(lambda u,t:skirt(u,lerp(.965,.977,t))*[1.004,1.004,1],34,3,8,'skirt')
            if section==0:central_end=len(g.p)
    elif n==0:
        for i in range(6):g.grid(lambda u,t:base((i+u)*TAU/6,t),30,20,1,'skirt')
    else:
        half_shell(g,lambda a,t:base(a,t),1,4,'skirt',rows=23)
        g.grid(lambda u,t:base(TAU*u,lerp(.975 if n==1 else .955,1,t),.0018),76,4,8 if n==1 else 6,'skirt')
        if n==1:
            g.tube(lambda t:base(0,t,.002),.0032,8,'skirt',steps=23)
            for z in [1.26,1.108, .975]:
                g.gem(ring(n,-.067,z,.007),A([.005,.003,.006]),8,'skirt')
        else:
            for s in (-1,1):
                def line(u,t):
                    a=s*(.58+.05*t)+(u-.5)*.060
                    return base(a,t,.0035)
                g.grid(line,6,23,6,'skirt')
            def vent(u,t):
                a=.98+(u-.5)*.15*(.04+t);z=lerp(hem+.088,hem+.005,t)
                return ring(n,a,z,.004)
            g.grid(vent,11,10,6,'skirt')
    ids=list(range(first,len(g.p)))
    fit_waist(g,top,.042,loose=set(armids))
    obj=save(g,key+'Outfit',tex)
    def slit_weights(across):
        # The piping belongs to its own panel. Blend out the shared seam
        # weights only below the split so its closed upper end stays continuous.
        i=np.asarray(ids)
        z=np.array([obj.data.vertices[v].co.z for v in ids])
        free=smooth((lerp(top,hem,.32)-z)/.13)
        signed=(across+4)%8-4
        center=(i>=central_start)&(i<central_end)
        own=np.where(center,0,np.sign(signed)*np.maximum(1,np.abs(signed)))
        return lerp(signed,own,free)%8
    if n==3:
        # Let a raised knee displace the closed cloth above the slit. The waist
        # itself stays on the pelvis, including the top of the white piping.
        bind_skirt(obj,ids,True,lambda a,z,_:ring(n,a,z),hem_z=hem,
                   adjust_columns=slit_weights,top_z=top-.055)
    else:
        bind_skirt(obj,ids,True,lambda a,z,_:ring(n,a,z),hem_z=hem)

def hairstyle(n,key):
    h=PortraitHair();h.shell()
    # Both hair texture regions and the tip silhouettes are authored from each character.
    tips=([1.98,1.78,1.62,1.68,1.50,1.60,1.44,1.62,1.49,1.65,1.56,1.80,1.97],
          [1.98,1.73,1.59,1.66,1.48,1.55,1.69,1.39,1.56,1.63,1.52,1.80,1.97],
          [1.92,1.69,1.46,1.60,1.42,1.49,1.71,1.55,1.37,1.50,1.56,1.76,1.93],
          [1.97,1.78,1.53,1.38,1.29,1.42,1.61,1.49,1.31,1.42,1.60,1.80,1.97])[n]
    us=np.linspace(0,1,71);ts=np.linspace(.015,1,18)
    def bang(u,t):
        a=lerp(-1.36,1.36,u)+[.06,-.07,.14,-.18][n]*sin(pi*t)
        return hair.crown(a,np.interp(u,np.linspace(0,1,len(tips)),tips)*t)+[.008*sin(a),-.013*cos(a),.002]
    i=len(h.uv);h.surface(A([[bang(u,t) for u in us] for t in ts]),us)
    h.uv[i:]=[(.502+.495*u,.997-.994*t) for t in ts for u in us]
    for j,a in enumerate(np.linspace(1.03,TAU-1.03,20)):
        sx,sy=sin(a),-cos(a);length=[.57,.64,.115,.161][n]+.025*cos(j*1.34)
        path=[[*hair.crown(a,phi),w] for phi,w in [(.11,.006),(.60,.025),(1.05,.032),(1.49,.033)]]
        for t in np.linspace(.12,1,8):
            r=.139+[.055,.061,-.015,.030][n]*sin(pi*.78*t)+[.007,.006,.013,.022][n]*t*sin(6*t+j*.42)
            path.append([sx*r,.042+sy*.140+[.125,.142,.016,.02][n]*smooth(t/.72),1.893-length*t,.033*(1-t*t)+.00065])
        h.lock(path,normal=(sx,sy,0),thickness=.37)
    for s in [-1,1]:
        for j in range(3):
            path=[[*hair.crown(s*(.86+.085*j),p),w] for p,w in [(.50,.013),(1.04,.020),(1.48,.022)]]
            for t in np.linspace(.12,1,8):
                x=.117+.007*j+.013*t*sin(5.5*t+.5*j)+(.018 if n<2 else .008)*t
                y=-.073-.102*smooth(t/.78)+.009*j if n<2 else -.078+.006*j-.031*t
                path.append([s*x,y,1.896-([.39,.435,.262,.158][n]+.014*j)*t,.020*(1-t*t)+.00055])
            h.lock(path,normal=(s*.41,-1,0),thickness=.36)
    if n==0:
        h.lock([(0,.026,2.026,.005),(-.012,.030,2.059,.005),(-.008,.038,2.083,.004),
                (.007,.044,2.102,.002),(.026,.047,2.109,.0003)],normal=(0,-1,0),thickness=.45)
    if n==2:
        for s in [-1,1]:
            for j in range(12):
                a=j*TAU/12;path=[]
                for t in np.linspace(0,1,11):
                    levels=[0,.12,.28,.44,.63,.81,1]
                    x=np.interp(t,levels,[.111,.152,.178,.166,.207,.260,.217])
                    z=np.interp(t,levels,[1.985,2.016,1.969,1.879,1.791,1.687,1.556])
                    r=.017+.035*sin(pi*t)**.77
                    x+=.028*sin(8.4*t+.52*j)*t
                    y=.065+.067*sin(pi*.91*t)-.087*t
                    path.append([s*(x+r*cos(a)),y+r*sin(a),z+.041*cos(a)*t,.027*(1-t**3)+.00055])
                h.lock(path,normal=(s*cos(a),sin(a),0),thickness=.48)
    h.uv[:]=[(x*2/3,y) for x,y in h.uv]
    for j,end in enumerate(np.linspace(-1.28,1.28,12)):
        root=.27*end+[.06,-.13,.26,-.22][n]
        depth=np.interp(j/11,np.linspace(0,1,len(tips)),tips)+.21;path=[]
        for t in np.linspace(0,1,10):
            a=lerp(root,end,t)+.12*sin(pi*t)
            q=hair.crown(a,lerp(.36,depth,t))+A([sin(a),-cos(a),.17])*(.015+.002*cos(j))
            path.append([*q,.0009+.016*sin(pi*(.06+.94*t))**.81])
        start=len(h.uv);h.lock(path,normal=(sin(end)*.50,-1,.12),thickness=.34)
        rows=(len(h.uv)-start)//7
        h.uv[start:]=[(2/3+(.012+.976*x)/3,.995-.99*t) for t in np.linspace(0,1,rows) for x in (1+cos(np.linspace(0,TAU,7)))*.5]
    hair.bind(h.finish(key+'Hair',ASSETS/(key+'Fringe.png')))

def headwear(n,key,tex):
    g=Garment()
    if n==2:
        for s in [-1,1]:
            def tie(u,t):
                a=TAU*u
                w=(t-.5)*.020
                return A([s*(.127+.83*w-.52*.027*cos(a)),.065+.027*sin(a),1.999+.52*w+.83*.027*cos(a)])
            g.grid(tie,32,7,6)
            # A polished clasp arches over the visible root and returns behind it.
            def clasp(u,t):
                a=lerp(-1.30,1.83,u)
                return A([s*(.123+.013*(t-.5)+.008*sin(a)),.058+.057*sin(a),
                          1.985+.057*cos(a)-.005*(t-.5)])
            g.grid(clasp,30,5,6)
            for edge in (0,1):g.tube(lambda u:clasp(u,edge),.0016,14,steps=24)
    elif n==1:
        # Both ends of each folded strip meet inside the knot. The loops curve
        # around the back of the crown; the free tails follow the fall of the hair.
        knot=A([.034,.200,1.944])
        for side in (-1,1):
            def loop(u,t):
                f=sin(pi*t);roll=sin(TAU*t);across=2*u-1
                width=.011+.051*sin(pi*.50*f)**1.5
                return knot+[side*((.171-.017*across**2)*f+.008*across*f),
                             -.041*f*f+.041*roll+.010*across*roll-.019*side*f,
                             .030*f+width*across+.012*roll+.010*side*f]
            g.grid(loop,14,32,12)
            def tail(u,t):
                across=2*u-1;width=lerp(.016,.039,t)
                return knot+[side*(.096*t+.026*sin(pi*t)+across*width),
                             .106*smooth(t/.92)+.012*sin(pi*t)+(.008*cos(pi*across)+.013*across)*t,
                             -(.229+.017*side)*t+.018*across*t*t]
            g.grid(tail,12,20,12)
        g.gem(knot+[0,.009,0],A([.029,.024,.032]),12)
    else:
        # Anchor the mirrored knots high on the temples. The loop and broad tail
        # both fall below the knot, with the tail overlapping the lower fold.
        for side in (-1,1):
            knot=A([side*.119,-.008,1.966])
            def loop(u,t):
                f=sin(pi*t);roll=sin(TAU*t);across=2*u-1
                width=.004+.019*f
                return knot+[side*(.071*f+.53*width*across),
                             .008*f+.015*roll+.003*across,
                             -.045*f+.84*width*across+.005*roll]
            g.grid(loop,14,30,12)
            def tail(u,t):
                across=2*u-1;width=.006+.021*smooth(t)
                return knot+[side*(.050*t+.012*sin(pi*t)+across*width),
                             -.009*t-.006*sin(pi*u)*sin(pi*t),
                             -.112*t+.012*across*t]
            g.grid(tail,14,18,12)
            g.gem(knot,A([.010,.012,.014]),12)
    hair.bind(save(g,key+'Headwear',tex))

def join_extra(base,addition):
    bpy.ops.object.select_all(action='DESELECT');base.select_set(True);addition.select_set(True)
    bpy.context.view_layer.objects.active=base;bpy.ops.object.join()

def footwear(n,key,tex):
    if n==0:
        pumps(0,key,tex,loafer=True);hose(1,key,tex,top=.580)
    elif n==3:
        pumps(0,key,tex,loafer=True)
        g=Garment()
        for s in (-1,1):
            leg_band(g,s,3,lambda u,t:(TAU*u,lerp(.122,.147,t),.0085),36,4)
            p,w=leg_ring(s,.90,.138,.012);i=len(g.p)
            g.gem(p,A([.009,.004,.010]),14);g.weights[i:]=[w]*(len(g.p)-i)
        join_extra(bpy.data.objects[key+'Shoes'],save(g,key+'Buckles',tex))
        hose(1,key,tex,top=.909)
    elif n==2:
        # Split the fitted ankle last and the embroidered calf into editable geometry.
        lace_boots(key+'Boots',tex,laced=False);boot=bpy.data.objects[key+'Boots']
        for vertex in boot.data.vertices:
            if vertex.co.z>.152:vertex.co.z=.152+(vertex.co.z-.152)*.19
        fit_boot_shafts(boot,body)
        g=Garment()
        for s in (-1,1):
            def shaft(a,t):
                high=.473+.043*cos(a)-.038*max(0,cos(a))**8
                return a,lerp(high,.155,t),.014+.006*sin(4*pi*t)**2
            for lo,hi,tile in [(-1.30,1.30,3),(1.30,TAU-1.30,4)]:
                leg_band(g,s,tile,lambda u,t:shaft(lerp(lo,hi,u),t),32,29)
            leg_band(g,s,6,lambda u,t:(TAU*u,shaft(TAU*u,0)[1]-.009*t,.018),48,3)
            # Two gilt chevrons and a pointed central ornament at the ankle.
            for z0 in (.162,.185):
                leg_band(g,s,6,lambda u,t:(lerp(-1.05,1.05,u),z0+.025*(1-abs(2*u-1))+.006*t,.023),32,4)
            def ornament(u,t):
                a=(2*u-1)*.28*sin(pi*t)
                return a,lerp(.165,.220,t),.024
            leg_band(g,s,6,ornament,9,12)
        join_extra(boot,save(g,key+'Greaves',tex))
        hose(1,key,tex,top=.846);sock=bpy.data.objects[key+'Hosiery'];g=Garment()
        for s in (-1,1):
            leg_band(g,s,6,lambda u,t:(TAU*u,lerp(.845,.828,t),.008),48,3)
            leg_band(g,s,6,lambda u,t:(TAU*u,lerp(.812,.803,t),.008),48,3)
            leg_band(g,s,12,lambda u,t:(lerp(-.85,.85,u),lerp(.845,.781,t),.009),30,8)
        join_extra(sock,save(g,key+'StockingTrim',tex))

if __name__=='__main__':
    for old in ('ForeheadBob','ShionaLongHair'):bpy.data.objects.remove(bpy.data.objects[old],do_unlink=True)
    for n,key in enumerate(KEYS):
        texture=ASSETS/(key+'Fabric.png')
        dress(n,key,texture);hairstyle(n,key)
        if n:headwear(n,key,texture)
        footwear(n,key,texture)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/YukineQuartet.blend'),compress=True)
