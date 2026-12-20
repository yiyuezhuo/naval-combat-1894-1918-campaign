"""Build the four reference costumes on AnimeFemale.blend; pass UMA_3.blend after --."""
from pathlib import Path
import sys
import bpy
import numpy as np
ROOT=Path.cwd()
sys.path.insert(0,str(ROOT/'Tools/AnimeFemale'))
from build_four_heroes import Garment,bod,half_shell,save,fit_waist,bind_skirt,PortraitHair,hair,lerp,smooth,TAU,shape_arm,weights,hose,body
from build_uniform_fantasy import leg_band
from build_roc_elaina import pumps
from build_period import lace_boots
from build_yukine_quartet import join_extra
from boot_shafts import fit_boot_shafts

A=np.array
pi,sin,cos=np.pi,np.sin,np.cos
KEYS=('ChapelCleric','MitredCleric','Lunacia','Elysia')
ASSETS=ROOT/'Assets/AnimeFemale'
HEM=(.32,.54,.255,.23)
WAIST=1.315

def ring(n,a,z,pad=0):
    levels=[.20,.56,.88,1.03,1.15,1.235,1.315]
    rx=np.interp(z,levels,[.465,.415,.345,.289,.236,.198,.151])
    ry=np.interp(z,levels,[.316,.289,.229,.207,.176,.141,.119])
    lower=smooth((WAIST-z)/.69)
    rx*=1+lower*(-.16,-.04,.15,.035)[n]
    front=np.interp(z,levels,[.185,.172,.161,.153,.151,.139,.119])
    ry=lerp(ry,front,smooth(cos(a)/.6))
    fold=(.002+.016*lower)*cos((12,14,16,12)[n]*a+.22*sin(3*a))
    return A([sin(a)*(rx+pad+fold),.017-cos(a)*(ry+pad+fold),z])

def bodice(g,n):
    def shell(a,t):
        high=1.707-(.126*sin(a)**4 if n==0 else 0)
        low=WAIST if n<2 else WAIST-.060*(.45+.55*cos(a*3)**2)
        z=lerp(high,low,t)
        p=bod(a,z,.009)
        return lerp(p,ring(n,a,z,.010),smooth((1.36-z)/.09))
    if n==2:
        # A straight-edged white bib sits inside the navy shoulder yoke.
        def bib_edge(t):
            return np.interp(t,[0,.13,.33,.48,.72,1],[1.22,.81,.66,.73,1.13,1.23])
        g.grid(lambda u,t:shell(np.arcsin((2*u-1)*sin(bib_edge(t))),t),40,36,0)
        for top,bottom,tile in [(0,.47,5),(.47,1,4)]:
            def side(u,v):
                t=lerp(top,bottom,v)
                edge=bib_edge(t)
                a=lerp(pi-edge,pi+edge,u) if top==0 else lerp(edge,TAU-edge,u)
                return shell(a,t)
            g.grid(side,66,16,tile)
        # Loft from the actual bib/back seams to the angled cuff. Both ends
        # share their construction curves with the adjacent cloth pieces.
        for sign in (-1,1):
            def yoke(u,v):
                a=TAU*u
                progress=np.interp(u,[0,.075,.425,.575,.925,1],[0,0,.47,.47,0,0])
                edge=bib_edge(progress)
                at=np.interp(u,[0,.075,.425,.575,.925,1],[pi/2,edge,edge,pi-edge,pi-edge,pi/2])
                root=shell(sign*at,progress)
                rim=shape_arm(sign,.128-.043*cos(a),a,.103)
                q=lerp(root,rim,v)
                q+=sin(pi*v)*A([sign*.010,-.016*sin(a),.021*max(0,cos(a))])
                return q
            start=len(g.p)
            g.grid(yoke,80,19,5,'arm',reverse=sign<0)
            for i in range(start,len(g.p)):
                v=(i-start)//81/19
                # The seam on the bodice and the rim on the arm keep their
                # respective weights when the wearer raises her arms.
                q=g.p[i]
                torso,arm=weights(q,'body'),weights(q,'arm')
                f=smooth(v)
                g.weights[i]={bone:lerp(torso.get(bone,0),arm.get(bone,0),f) for bone in torso.keys()|arm.keys()}
            g.grid(lambda u,t:yoke(u,lerp(.970,1,t))+.001*A([sign*cos(TAU*u),-sin(TAU*u),cos(TAU*u)]),
                   80,3,8,'arm')
    else:
        half_shell(g,shell,0,4,rows=34)
    g.grid(lambda u,t:bod(TAU*u,lerp(1.734,1.688,t),.007),50,7,5 if n==0 else 4)
    if n==0:
        for s in [-1,1]:
            g.tube(lambda t:shell(s*pi*t,0),.0055,6,steps=36)
    if n in (0,1):
        # Belt or pointed blue corset over the base of the bodice.
        def belt(u,t):
            a=TAU*u
            z=lerp(1.351 if n==0 else 1.446,1.305 if n==0 else 1.29-.059*max(0,cos(a))**18,t)
            return bod(a,z,.022)
        g.grid(belt,72,9,7)
        if n==1:
            for t in [0,1]:g.tube(lambda u:belt(u,t),.0055,6,steps=70)
            def corset_trim(a,t):
                return belt(a/TAU,t)+A([.004*sin(a),-.004*cos(a),0])
            for side in (-1,1):
                for start,end in ((.04,1.06),(.08,.64)):
                    g.tube(lambda t:corset_trim(side*lerp(start,end,t),.91-.83*t),.005,6,steps=23)
            g.gem(corset_trim(0,.90),A([.028,.008,.028]),6)
            g.gem(corset_trim(0,.90)+[0,-.006,0],A([.017,.006,.016]),5)
        else:
            for a in [-.16,.16]:g.tube(lambda t:belt(a/TAU,t)+[0,-.003,0],.0037,6,steps=8)
            for t in [0,1]:g.tube(lambda u:belt(lerp(-.16,.16,u)/TAU,t)+[0,-.003,0],.0037,6,steps=8)
def sleeves(g,n):
    for s in [-1,1]:
        start=len(g.p)
        def sleeve(u,t,pad=0):
            a=TAU*u
            d=lerp((.132,-.048,.174,-.048)[n],.555,t)
            radii=([.058,.063,.063,.084,.125],[.052,.095,.054,.039,.039],
                   [.050,.065,.047,.079,.144],[.055,.096,.058,.071,.151])[n]
            r=np.interp(t,[0,.18,.36,.68,1],radii)+pad
            return shape_arm(s,d,a,r+.004*cos(9*a)*t)
        g.grid(sleeve,40,28,2,'arm')
        if n==2:
            # The navy bell is a short upper sleeve. Its diagonal opening and
            # the gathered white undersleeve share the upper-arm weights.
            def gather(u,t):
                a=TAU*u
                d=lerp(.120-.043*cos(a),.221,t)
                r=lerp(.098,.046,t)+.007*sin(pi*t)+.004*cos(9*a)*sin(pi*t)
                return shape_arm(s,d,a,r)
            g.grid(gather,56,16,2,'arm')
        elif n>0:
            def puff(u,t):
                a=TAU*u
                radius=.050+.040*sin(pi*t)**.74+.004*cos(9*a)*sin(pi*t)
                return shape_arm(s,lerp(-.043,.145,t),a,radius)
            g.grid(puff,40,14,2,'arm')
            g.grid(lambda u,t:puff(u,lerp(.914,.995,t))+A([s*.001,0,0]),40,2,6 if n==1 else 8,'arm')
        if n==0:
            for lo,hi,tile in [(0,.075,5),(.075,.094,6),(.917,.944,6),(.944,1,5)]:
                g.grid(lambda u,t:sleeve(u,lerp(lo,hi,t),.0024),36,4,tile,'arm')
        elif n==1:
            for lo,hi,tile in [(.295,.322,6),(.905,.99,5),(.90,.92,6),(.978,1,6)]:
                g.grid(lambda u,t:sleeve(u,lerp(lo,hi,t),.003),38,4,tile,'arm')
        else:
            for layer in range(2):
                def frill(u,t):
                    a=TAU*u
                    along=.52+layer*.033+t*(.044+.014*cos(16*a))
                    radius=.115+.014*layer+.017*t+.008*t*cos(16*a)
                    return shape_arm(s,along,a,radius)
                g.grid(frill,96,5,8,'arm')
            if n==3:
                for edge in [-1,1]:
                    g.tube(lambda t:sleeve(.25+edge*.23*t,lerp(.48,.91,t),.004),.006,5,'arm',steps=19)
        for i in range(start,len(g.p)):g.weights[i]=weights(g.p[i],'arm')

def skirts(g,n):
    first=len(g.p)
    def cloth(lo,hi,hem,tile,depth,trim=None,lace=False):
        def point(u,t):
            a=lerp(lo,hi,u)
            z=lerp(WAIST,hem(a),t)
            ripples=(.016 if n==2 else .008)*cos((14 if n==2 else 12)*a+.75*t)*smooth(t/.62)
            pad=depth*(.18+.82*smooth(t/.32))+ripples
            if tile==12 and n>0:
                # A loose bias-cut edge turns over in alternating folds at the opening.
                angle=abs(np.arctan2(sin(a),cos(a)))
                phase=(12 if n==1 else 16)*angle+depth*48
                free=smooth((t-.64)/.36)*smooth((angle-.30)/.22)*smooth((2.10-angle)/.40)
                z+=free*(.045 if n==1 else .068)*sin(phase)
                pad+=free*(.042 if n==1 else .061)*cos(phase)
            return ring(n,a,z,pad)
        count=max(16,int((160 if n==2 else 112)*(hi-lo)/TAU))
        g.grid(point,count,31,tile,'skirt')
        if trim is not None:
            g.grid(lambda u,t:point(u,lerp(.964,.989,t))+A([sin(lerp(lo,hi,u)),-cos(lerp(lo,hi,u)),0])*.002,count,3,trim,'skirt')
            if hi-lo<TAU-.01:
                for edge in (0,1):g.tube(lambda t:point(edge,t),.004,trim,'skirt',steps=37)
        if lace:
            def scallop(u,t):
                a=lerp(lo,hi,u);q=point(u,1)
                q[2]-=t*(.018+.004*cos(46*a))
                return q+A([sin(a),-cos(a),0])*(.004*t*cos(42*a))
            g.grid(scallop,count,5,8,'skirt')
            if n==2:
                g.grid(lambda u,t:point(u,lerp(.965,.979,t))+A([sin(lerp(lo,hi,u)),-cos(lerp(lo,hi,u)),0])*.0025,count,2,14,'skirt')
        return point
    def rise(a):return smooth((abs(np.arctan2(sin(a),cos(a)))-.32)/1.69)
    if n==0:
        cloth(-pi,pi,lambda a:.966+.008*cos(12*a),5,0,6)
        cloth(.49,TAU-.49,lambda a:.364+.045*cos(a)**2,12,.012,6)
        cloth(-.33,.33,lambda a:.952+.016*abs(sin(a)),5,.018,6)
        # Leather hip satchel with its diagonal suspension strap and folded flap.
        def bag(u,t):
            a=lerp(.85,1.48,u);z=lerp(1.238,1.086,t)-.01*u
            return ring(n,a,z,.023+.012*sin(pi*t))
        g.grid(bag,14,9,7,'skirt')
        g.grid(lambda u,t:bag(u,.42*t)+[.004,-.003,.004],14,6,7,'skirt')
        g.tube(lambda t:ring(n,lerp(.44,1.24,t),lerp(1.322,1.238,t),.022),.012,7,'skirt',steps=16)
    elif n==1:
        cloth(-pi,pi,lambda a:.77+.012*cos(14*a),1,.0,6,True)
        for s in [-1,1]:
            for layer in range(2):
                lo,hi=.40,pi
                def cascade(a):
                    f=(abs(a)-lo)/(hi-lo)
                    return (1.12 if layer==1 else .82)-(.25 if layer==1 else .24)*sin(pi*.78*f)+.013*cos(11*a)
                cloth(lo if s>0 else -hi,hi if s>0 else -lo,cascade,12,.022+.018*layer,6)
        cloth(-.28,.28,lambda a:.742+.077*abs(a)/.28,5,.046,6)
    elif n==2:
        cloth(-pi,pi,lambda a:1.009-.70*rise(a)+.011*cos(16*a),5,0,None,True)
        cloth(-pi,pi,lambda a:.982+.009*cos(18*a),1,.006,None,True)
        for level in range(3):
            def cascade(a):
                angle=abs(np.arctan2(sin(a),cos(a)))
                drop=smooth((angle-.19)/(.99+.23*level))
                return 1.08+.071*level-(.67-.13*level)*drop-.021*cos(14*a)
            cloth(.32,TAU-.32,cascade,12,.028+.030*level,None,True)
    else:
        cloth(-pi,pi,lambda a:1.04-.73*rise(a)+.013*cos(12*a),9,0)
        cloth(-pi,pi,lambda a:.989+.012*cos(16*a),1,.005)
        def overskirt_hem(a):
            return 1.067-.83*rise(a)-.026*cos(12*a)
        outer=cloth(.35,TAU-.35,overskirt_hem,12,.021)
        for s in [-1,1]:
            def stripe(u,t):
                a=s*(.47+.86*t+.062*(u-.5))
                wrapped=a%TAU
                return outer((wrapped-.35)/(TAU-.70),t)+.004*A([sin(a),-cos(a),0])
            g.grid(stripe,6,26,5,'skirt')
            g.grid(lambda u,t:ring(n,s*lerp(.36,1.5,u),1.196-.09*u+.021*t,.031),25,5,6,'skirt')
    return list(range(first,len(g.p)))

def outfit(n,key,tex):
    g=Garment();bodice(g,n)
    k=len(g.p);sleeves(g,n);arms=range(k,len(g.p))
    ids=skirts(g,n);fit_waist(g,1.33,.075,loose=set(arms))
    # Illustrated Fabric samples the adjacent reverse swatch on the inside of tile 12.
    for i,(u,v) in enumerate(g.uv):
        tile=int(u*4)+4*int((1-v)*4);g.lining[i]=(float(tile==12),0)
    obj=g.save(key+'Outfit',tex)
    bind_skirt(obj,ids,True,lambda a,z,_:ring(n,a,z),hem_z=HEM[n],top_z=1.245)

def headwear(n,key,tex):
    g=Garment()
    if n==0:
        knot=A([0,.122,2.002])
        for s in (-1,1):
            def loop(u,t):
                w=2*u-1;f=sin(pi*t)
                return knot+[s*(.023+.133*f),.038*sin(TAU*t)-.013*f*w,.023*f+.017*sin(TAU*t)+w*(.012+.043*f**.64)]
            g.grid(loop,10,26,5)
            for u in (0,1):g.tube(lambda t:loop(u,t),.0035,6,steps=23)
            def tail(u,t):
                w=2*u-1
                return knot+[s*(.072+.117*t+w*(.021+.022*t)),.013+.035*t+.006*cos(pi*w),-.015-.208*t+.012*w*t]
            g.grid(tail,10,14,5);g.grid(lambda u,t:tail(u,lerp(.94,.98,t))+[0,.001,0],10,3,6)
        g.gem(knot,A([.029,.018,.032]),5)
    elif n==1:
        def hat(u,t):
            a=TAU*u
            width=np.interp(t,[0,.18,.52,1],[.150,.176,.177,.002])
            depth=np.interp(t,[0,.18,.52,1],[.148,.165,.153,.002])
            return A([width*sin(a),.044-depth*cos(a),1.969+.196*t+.024*cos(2*a)*(1-t)])
        g.grid(hat,76,27,4)
        def band(u,t):
            a=TAU*u;peak=max(0,1-abs(np.arctan2(sin(a),cos(a)))/1.28)
            return hat(u,lerp(.026,.23+.34*peak**2,t))+[.003*sin(a),-.003*cos(a),0]
        g.grid(band,72,10,5)
        for t in (0,1):g.tube(lambda u:band(u,t),.005,6,steps=74)
        g.gem(band(0,.79)+[0,-.004,0],A([.015,.003,.020]),6)
    else:
        def band(u,t):
            a=lerp(-1.48,1.48,u)
            y=lerp(-.051,-.005,t)
            r=np.sqrt(1-((y-.042)/.158)**2)
            return A([.144*r*sin(a),y,1.887+.164*r*cos(a)])
        g.grid(band,56,10,10)
        if n==2:
            for side in (.10,.90):
                g.tube(lambda u:band(u,side)+[0,-.001,.001],.002,8,steps=55)
            for a in np.linspace(.15,.85,23):
                q=band(a,.5)
                g.gem(q+A([.001*sin((a-.5)*pi),-.002,.001]),A([.003,.003,.003]),8)
    hair.bind(save(g,key+'Headwear',tex))

def hairstyle(n,key):
    h=PortraitHair();h.shell()
    tips=([1.96,1.66,1.43,1.57,1.44,1.64,1.50,1.58,1.42,1.64,1.95],
          [1.93,1.73,1.48,1.61,1.28,1.36,1.55,1.43,1.67,1.78,1.94],
          [2.09,1.92,1.63,1.52,1.65,1.78,1.62,1.47,1.57,1.89,2.08],
          [1.98,1.73,1.58,1.62,1.57,1.64,1.55,1.64,1.58,1.75,1.98])[n]
    us=np.linspace(0,1,65);ts=np.linspace(.012,1,18)
    def fringe(u,t):
        a=lerp(-1.32,1.32,u)+(.08,-.19,.13,-.05)[n]*sin(pi*t)
        p=hair.crown(a,t*np.interp(u,np.linspace(0,1,len(tips)),tips))
        return p+[.006*sin(a),-.011*cos(a),.002]
    first=len(h.uv);h.surface(A([[fringe(u,t) for u in us] for t in ts]),us)
    h.uv[first:]=[(.502+.494*u,.997-.994*t) for t in ts for u in us]
    # Crown-to-tip locks form the back curtain. Individual outer locks echo
    # the waves and leave negative space between the longest silver strands.
    if n==2:
        # Overlapping curved fringe locks converge gently between the eyes.
        for angle,tip,sweep,width in [(-.90,1.96,-.19,.020),(-.67,1.76,-.13,.023),
                (-.37,1.53,-.14,.022),(-.15,1.76,.28,.027),(.12,1.68,.38,.023),
                (.40,1.52,.37,.023),(.70,1.78,.15,.023),(.96,2.01,.12,.019)]:
            path=[]
            for t in np.linspace(0,1,10):
                a=angle+sweep*smooth(t)
                q=hair.crown(a,lerp(.36,tip,t))+A([.006*sin(a),-.013*cos(a),.002])
                path.append([*q,.48*width*sin(pi*t)**.80+.0003])
            h.lock(path,normal=(sin(angle),-cos(angle),0),thickness=.18)
    for j,a in enumerate(np.linspace(1.04,TAU-1.04,26)):
        sx,sy=sin(a),-cos(a)
        length=(.57,.55,1.04,1.13)[n]+.042*cos(1.57*j)
        path=[[*hair.crown(a,p),w] for p,w in [(.11,.007),(.61,.024),(1.08,.033),(1.49,.034)]]
        for t in np.linspace(.09,1,14):
            wave=(.031,.052,.061,.012)[n]*sin((7,9,6,4)[n]*t+.25*j)*smooth(t/.32)
            r=.140+(.060,.074,.196,.113)[n]*smooth(t/.7)+wave
            if n==2:
                r+=.043*sin(2.25*pi*t-.54+.18*j)*smooth(t/.52)*abs(sx)
            x=sx*r
            y=.042+sy*.147+(.151,.149,.227,.199)[n]*smooth(t/.63)+.018*t*cos(5*t+j*.2)
            path.append([x,y,1.897-length*t,.033*(1-.35*t)*(1-t**5)+.0005])
        h.lock(path,normal=(sx,sy,0),thickness=.36)
    for s in [-1,1]:
        for j in range(3):
            a=s*(.95+.092*j)
            path=[[*hair.crown(a,p),w] for p,w in [(.46,.009),(1.02,.020),(1.47,.019)]]
            for t in np.linspace(.12,1,10):
                width=(.020,.025,.015,.017)[n]
                wave=(.024,.039,.041,.008)[n]*sin((8,9,6,4)[n]*t+.6*j)
                x=.124+.009*j+(.020,.063,.224,.092)[n]*sin(t*pi*.64)+wave*t
                y=-.061+.006*j-(.083 if n<2 else .042)*sin(pi*t)+(.006 if n<2 else .019)*t
                path.append([s*x,y,1.895-((.45,.38,.95,1.02)[n]+.018*j)*t,width*(1-t**3)+.0006])
            h.lock(path,normal=(s*.6,-1,0),thickness=.34)
    if n==2:
        for side in (-1,1):
            for layer in range(3):
                az=side*(1.46+.12*layer)
                path=[[*hair.crown(az,p),w] for p,w in [(.2,.002),(.70,.011),(1.14,.014)]]
                for t in np.linspace(0,1,25):
                    x=.134+.287*smooth(t/.69)+.062*sin(2.65*pi*t-.66+layer*.58)*smooth(t/.44)+.012*layer
                    z=1.886-(.96+.041*layer)*t
                    y=lerp(hair.crown(az,1.56)[1],.094-.10*sin(pi*t)+.032*layer+.054*sin(2*pi*t+.46*layer)*t,smooth(t/.38))
                    path.append([side*x,y,z,(.011+.003*layer)*(1-t**2)+.0004])
                h.lock(path,normal=(side*.62,-1,0),thickness=.44)
    hair.bind(h.finish(key+'Hair',ASSETS/(key+'Fringe.png')))

def footwear(n,key,tex):
    if n!=1:
        pumps(0,key,tex)
        if n in (2,3):
            trim=Garment()
            for s in (-1,1):
                k=len(trim.p)
                p=A([s*.295,-.022,.074])
                trim.gem(p,A([.006,.011,.009]),6 if n==3 else 10)
                for i in range(k,len(trim.p)):trim.weights[i]={('Left' if s>0 else 'Right')+'Foot':1}
            join_extra(bpy.data.objects[key+'Shoes'],save(trim,key+'Clasps',tex))
        return
    lace_boots(key+'Boots',tex,laced=False)
    boot=bpy.data.objects[key+'Boots'];fit_boot_shafts(boot,body)
    g=Garment()
    for s in (-1,1):
        def rim(a):return .595-.045*max(0,1-abs(np.arctan2(sin(a),cos(a)))/.96)
        leg_band(g,s,3,lambda u,t:(TAU*u,lerp(.149,rim(TAU*u),t),.011+.004*sin(4*pi*t)**2),54,25)
        leg_band(g,s,6,lambda u,t:(TAU*u,rim(TAU*u)-.016*t,.016),54,4)
    join_extra(boot,save(g,key+'BootTops',tex))

if __name__=='__main__':
    for name in ('ForeheadBob','ShionaLongHair'):bpy.data.objects.remove(bpy.data.objects[name],do_unlink=True)
    for n,key in enumerate(KEYS):
        tex=ASSETS/(key+'Fabric.png')
        outfit(n,key,tex);hairstyle(n,key);headwear(n,key,tex);footwear(n,key,tex)
    hose(1,KEYS[0],ASSETS/(KEYS[0]+'Fabric.png'),top=.949)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/Clerics.blend'),compress=True)
