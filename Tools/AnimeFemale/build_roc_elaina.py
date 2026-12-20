"""Author ROC Student, ROC Floral Qipao and Elaina. Open AnimeFemale.blend;
pass the neutral UMA_3.blend after --. Export named parts separately with export.py.
"""
from pathlib import Path
import sys
import bpy
import numpy as np

ROOT=Path.cwd()
sys.path.insert(0,str(ROOT/'Tools/AnimeFemale'))
from build_four_heroes import half_shell, PortraitHair, save, leg_ring, hose
from build_period import (Garment, bod, hair, weights, fit_waist, flower, fabric_bow, shape_arm,
                          bind_skirt, lace_boots, smooth, lerp, TAU)
A=np.array
sin,cos,pi=np.sin,np.cos,np.pi
assets=ROOT/'Assets/AnimeFemale'
keys=('ROCStudent','ROCFloral','Elaina')

def lower(n,a,z):
    levels=[.28,.58,.81,.97,1.05,1.14,1.21,1.29,1.38]
    rx=np.interp(z,levels,[
        [.355,.337,.301,.259,.230,.210,.191,.161,.148],
        [.194,.192,.190,.189,.182,.165,.149,.143,.144],
        [.44,.421,.374,.316,.272,.231,.197,.161,.151]][n])
    ry=np.interp(z,levels,[.26,.254,.229,.202,.207,.197,.163,.125,.120])
    depth=0.024
    if n==1:
        # Let the side seam gain width gradually below the waist. Retain seat
        # depth above the openings so a step can pass between the two panels.
        ry=np.interp(z,levels,[.162,.171,.181,.191,.196,.176,.148,.122,.120])
    k=smooth((1.29-z)/.32)
    if n==1:
        # Ease over the outer thigh where the two bound slit edges separate.
        rx+=np.interp(z,[.80,.93,1.03,1.115,1.19],[0,.006,.016,.010,0])*sin(a)**2
        fold=.003*cos(6*a)*k
    else:
        phase=(a*(16 if n==0 else 13)/TAU)%1
        fold=(.003+.016*k)*np.interp(phase,[0,.13,.24,.88,1],[-1,.6,1,.08,-1])
    return A([(rx+fold)*sin(a),depth-(ry+fold)*cos(a),z])

def cut(n,a,z,pad=.008):
    if z>=1.30:return bod(a,z,pad)
    p=lower(n,a,z)+[pad*sin(a),-pad*cos(a),0]
    at=bod(a,1.30,pad);at[2]=z
    return lerp(p,at,smooth((z-1.235)/.065))

def sleeves(g,n):
    for s in (-1,1):
        def sleeve(u,t,add=0):
            d=lerp(-.055,[.525,.150,.574][n],t)
            r=np.interp(t,[0,.17,.38,.65,1],[
                [.058,.080,.074,.078,.119],[.052,.065,.072,.073,.074],
                [.059,.087,.080,.083,.124]][n])+add
            return shape_arm(s,d,TAU*u,r)
        g.grid(sleeve,40,20,2,'arm',reverse=s<0)
        g.grid(lambda u,t:sleeve(u,lerp([.967,.93,.75][n],1,t),.0018),40,8,[6,6,10][n],'arm',reverse=s<0)
        if n==2:
            for j in range(6):
                g.tube(lambda t:sleeve((j+t)/6, .765+.212*abs(2*t-1),.0031),.0026,8,'arm',steps=16)
        if n==1 and s==1:
            g.grid(lambda u,t:shape_arm(s,lerp(.519,.535,t),TAU*u,.045),32,4,14,'arm')

def collar(g,n):
    dark=6
    g.grid(lambda u,t:bod(TAU*u,lerp(1.738-.006*cos(TAU*u),1.674,t),.006),48,8,2)
    g.tube(lambda t:bod(TAU*t,1.737-.006*cos(TAU*t),.007),.0023,dark,steps=48)
    # Diagonal closure and hand-knotted frogs sit on the wearer's right.
    path=lambda t:cut(n,lerp(.02,-1.12,t),1.683-.129*t,.013)
    g.tube(path,.0027,dark,steps=26)
    for t in [0,.56,.94]:
        p=path(t)
        for s in [-1,1]:
            g.tube(lambda k:p+A([s*.018*sin(pi*k),-.003*sin(pi*k),.007*sin(TAU*k)+s*.006*sin(pi*k)]),.0029,dark,steps=13)
        g.gem(p+[0,-.003,0],A([.005,.003,.004]),dark)

def uniform(n,key,tex):
    g=Garment()
    bottom=[1.153,1.218,1.123][n]
    def jacket(a,t):
        z=lerp(1.704,bottom,t)
        if n==2:z+=.081*t**4*(1-abs(sin(a*2.1)))
        return cut(n,a,z,.014 if n==0 else .008)
    half_shell(g,jacket,0,4 if n!=2 else 0,rows=25)
    sleeves(g,n)
    if n<2:collar(g,n)
    start=len(g.p);hem=[.656,.306,.596][n]
    if n==0:
        g.grid(lambda u,t:lower(n,TAU*u,lerp(1.246,hem+.005*cos(16*TAU*u),t)),128,24,1,'skirt')
    elif n==1:
        # Two independent panels meet over the hip and part at each thigh.
        for rear in [False,True]:
            def panel(u,t):
                z=lerp(bottom,.308+(.014 if rear else 0),t)
                opening=.64*smooth((1.20-z)/.30)+.36*smooth((1.12-z)/.69)
                gap=opening*(.88 if not rear else .53)
                a=(pi if rear else 0)+np.arcsin((2*u-1)*cos(gap))
                return cut(n,a,z,.008)
            g.grid(panel,52,38,5 if rear else 1,'skirt')
            for u in [0,1]:
                g.tube(lambda t:panel(u,t),.0030,6,'skirt',steps=38)
            g.tube(lambda t:panel(t,1),.0028,6,'skirt',steps=48)
        for s in [-1,1]:
            for z in [1.18,1.108]:
                p=cut(n,s*1.33,z,.011);g.gem(p,A([.006,.007,.009]),6,'skirt')
    else:
        # Short pleats under the open, calf-length travelling coat.
        def mini(u,t):
            a=TAU*u;p=lower(0,a,lerp(1.30,.924+.007*cos(16*a),t));p[:2]*=.976
            return p
        g.grid(mini,112,20,1,'skirt')
        g.grid(lambda u,t:mini(u,1)+A([.002*sin(TAU*u),-.002*cos(TAU*u),-.022*t+.004*t*cos(32*TAU*u)]),112,4,11,'skirt')
        # The short underskirt follows the thighs independently of the long coat.
        start=len(g.p)
        for sign in [-1,1]:
            def coat(u,t):
                opening=np.interp(t,[0,.18,.52,1],[.23,.30,.33,.78])
                a=sign*lerp(opening,pi,u)
                z=lerp(1.704,hem+.065*cos(a)+.012*cos(6*a),t)
                p=cut(n,a,z,.021)
                p+=A([sin(a),-cos(a),0])*(.018+.040*t**1.5+.008*t*cos(9*a))
                return p
            g.grid(coat,45,37,4,'skirt',reverse=sign<0)
            g.grid(lambda u,t:coat(.023*u,t)+[0,-.001,0],4,37,8,'skirt',reverse=sign<0)
            g.grid(lambda u,t:coat(u,lerp(.98,1,t))+[0,-.0006,0],45,2,8,'skirt',reverse=sign<0)
            for j in range(start,len(g.p)):
                if g.p[j][2]>1.25:g.weights[j]=weights(g.p[j],'body')
    ids=list(range(start,len(g.p)))
    if n==2:
        # Pointed ivory collar laid on top of the robe opening.
        for side in [-1,1]:
            def lapel(u,t):
                a=side*lerp(.05,.87,u)
                z=lerp(1.712,1.653-.054*sin(pi*u),t)
                return cut(n,a,z,.054)
            g.grid(lapel,20,8,0)
        p=bod(0,1.623,.064);fabric_bow(g,p,.064,7,.117)
        # Gold star brooch and two blue hanging beads.
        brooch=cut(n,.77,1.586,.049)
        g.tube(lambda t:brooch+[.025*sin(TAU*t),-.004,.025*cos(TAU*t)],.0028,6,steps=30)
        for i in range(5):
            def star(t):
                p1=A([sin(i*TAU/5),0,cos(i*TAU/5)]);p2=A([sin((i+2)*TAU/5),0,cos((i+2)*TAU/5)])
                return brooch+.022*lerp(p1,p2,t)+[0,-.005,0]
            g.tube(star,.0018,6,steps=4)
        # Satchel and shoulder strap follow the torso above the bag attachment.
        def strap(u,t,back=False):
            z=lerp(1.674,1.174,t);x=lerp(-.12,.19,t)+.025*(u-.5)
            rx=cut(n,pi/2,z)[0]
            a=np.arcsin(np.clip(x/rx,-.96,.96))
            p=cut(n,pi-a if back else a,z,.040)
            p[0]=x
            if not back:p[1]-=.038*smooth((1.44-z)/.21)
            return p
        for back in [False,True]:g.grid(lambda u,t:strap(u,t,back),5,32,14)
        center=A([.202,-.192,1.174])
        def bag(u,t):
            a=TAU*u
            return center+[np.sign(sin(a))*abs(sin(a))**.50*(.081-.008*t),-.045*np.sign(cos(a))*abs(cos(a))**.53,.101-.194*t-.011*sin(a)]
        g.grid(bag,42,12,14)
        for t in [0,1]:
            g.grid(lambda u,v:lerp(bag(u,t),center+[0,0,.101-.194*t],v),42,3,14)
        g.grid(lambda u,t:bag(lerp(-.215,.215,u),.06+.53*t)+[0,-.004,0],20,8,13)
        g.grid(lambda u,t:bag(lerp(-.029,.029,u),.39+.40*t)+[0,-.006,0],5,10,14)
        g.gem(center+[0,-.053,-.031],A([.012,.003,.010]),6)
    fit_waist(g,1.324,[.070,.085,.115][n])
    obj=save(g,key+'Outfit',tex)
    bind_skirt(obj,ids,True,lambda a,z,_:lower(n,a,z),hem_z=hem)

def head(n,key,tex):
    h=PortraitHair();h.shell()
    us=np.linspace(0,1,79);ts=np.linspace(.012,1,19)
    ends=[[1.76,1.46,1.37,1.22,1.37,1.42,1.32,1.05,1.35,1.4,1.27,1.39,1.47,1.58,1.80],
          [1.83,1.54,1.41,1.20,1.29,1.4,1.36,1.2,1.03,1.18,1.38,1.39,1.46,1.56,1.77],
          [1.86,1.52,1.46,1.34,1.41,1.27,1.41,1.52,1.41,1.36,1.24,1.39,1.42,1.55,1.82]][n]
    def fringe(u,t):
        a=lerp(-1.37,1.37,u);phi=t*(.40+np.interp(u,np.linspace(0,1,len(ends)),ends))
        p=hair.crown(a,phi);p+=A([.010*sin(a),-.013*cos(a),.003]);return p
    pos=len(h.uv);h.surface(A([[fringe(u,t) for u in us] for t in ts]),us)
    h.uv[pos:]=[(.501+.498*u,.999-.998*t) for t in ts for u in us]
    for j,a in enumerate(np.linspace(1.16,TAU-1.16,18)):
        s,d=sin(a),-cos(a);pts=[[*hair.crown(a,p),w] for p,w in [(.12,.006),(.63,.028),(1.18,.032),(1.56,.034)]]
        for t,w in [(.22,.033),(.5,.034),(.76,.026),(1,.0006)]:
            l=[.147,.122,.594][n]+.020*sin(1.7*j)
            flare=(.166*sin(pi*t*.81) if n==2 else -.038*t)
            pts.append([s*(.136+flare)+.011*sin(j+t*5)*t,.045+d*.145+(.145 if n==2 else -.014)*t,1.887-l*t,w])
        h.lock(pts,normal=(s,d,0),thickness=.38)
    for s in [-1,1]:
        if n==0:
            # Three locks exchange positions around a tapered centreline.
            for j in range(3):
                pts=[]
                for t in np.linspace(0,1,19):
                    a=j*TAU/3+3.5*pi*t
                    pts.append([s*(.099+.021*t+.011*cos(a)),lerp(-.008,-.158,t)+.010*sin(a),lerp(1.812,1.632,t),.014-.005*t])
                h.lock(pts,normal=(s*.45,-1,0),thickness=.83)
            for j in range(3):
                h.lock([(s*.12,-.159,1.636,.008),(s*(.12+j*.003),-.165,1.608,.012),(s*(.104+j*.013),-.174,1.56+.013*j,.0007)],thickness=.58)
        elif n==1:
            # Pinned low chignon with separate coils behind the right ear.
            for j in range(8 if s<0 else 0):
                pts=[]
                for t in np.linspace(0,1,11):
                    a=TAU*t+j*.39
                    pts.append([-.082+.064*cos(a),.117+.024*sin(j*.8)+.02*sin(a),1.823+.059*sin(a),.016])
                h.lock(pts,normal=(0,1,0),thickness=.8)
        if n==2:
            # Loose silver forelocks curl in front of the coat and show below the hat.
            for j in range(2):
                knots=[(.092,-.045,1.986,.013),(.126,-.060,1.913,.022),
                       (.119,-.090,1.831,.020),(.104,-.115,1.762,.018),
                       (.119,-.146,1.680,.022),(.144,-.181,1.610,.018),
                       (.155,-.184,1.548,.012),(.123,-.182,1.502,.004),(.115,-.180,1.513,.0006)]
                h.lock([(s*(x+j*.009),y+j*.006,z-.022*j,w) for x,y,z,w in knots],normal=(s*.3,-1,0))
        for j in range(2):
            end=1.777+.028*j
            h.lock([(s*.083,-.067,1.987,.016),(s*.115,-.064,1.910,.022),
                    (s*(.126+.005*j),-.082,1.85,.019),(s*.115,-.090,(1.85+end)*.5,.014),
                    (s*(.098+.013*j),-.102 if n!=2 else -.155,end,.0006)],normal=(s*.3,-1,0))
    hair.bind(h.finish(key+'Hair',assets/(key+'Fringe.png')))
    if n==1:
        g=Garment();p=A([-.134,-.079,1.932])
        flower(g,p,.039,12);flower(g,p+[.020,-.003,.019],.020,11)
        hair.bind(save(g,key+'Blossom',tex))

def witch_hat(tex):
    g=Garment()
    # Trace the brim in 3D: the left rear edge doubles back under the lifted
    # wing, the front crosses the brow, and the rear hangs below both temples.
    rim=A([
        [0,-.315,1.966],[.152,-.290,1.938],[.288,-.226,1.921],
        [.399,-.114,1.928],[.435,.008,1.917],[.379,.155,1.858],
        [.216,.278,1.812],[0,.319,1.792],[-.146,.284,1.788],
        [-.262,.217,1.805],[-.233,.171,1.863],[-.327,.133,1.834],
        [-.400,.062,1.906],[-.434,-.004,1.967],[-.345,-.149,2.009],
        [-.231,-.249,2.019],[-.109,-.304,1.997]])
    # A closed Hermite curve keeps the binding and lining on the very same rim.
    def outline(u):
        at=(u%1)*len(rim)
        i=int(at);f=at-i
        p0,p1,p2,p3=rim[(np.arange(i-1,i+3))%len(rim)]
        return lerp(p1,p2,smooth(f))+.5*f*(1-f)*((1-f)*(p2-p0)-f*(p3-p1))
    def brim(u,t):
        edge=outline(u)
        a=np.arctan2(edge[0],.039-edge[1])
        inner=A([.130*sin(a),.039-.115*cos(a),2.002+.007*cos(a+.4)])
        p=lerp(inner,edge,t)
        # Sweep the fold inward from the notch. Its ridge fades into the crown.
        fold=np.exp(-((u-.595+.030*(1-t))/.044)**2)
        p[2]+=.013*sin(pi*t)+.049*fold*sin(pi*t)**1.3
        return p
    segments=len(rim)*5
    g.grid(brim,segments,10,4)
    g.grid(lambda u,t:brim(u,t)-[0,0,.004],segments,10,12,reverse=True)
    g.tube(lambda t:brim(t,1)-[0,0,.002],.0037,4,steps=segments)
    # Curved cone with a second fold and a pendant hanging from the tip.
    # Orient the upper cross-sections along the bent tip. Horizontal rings
    # flatten the two overhanging bends and leave a blocky crest in profile.
    knots=[(0,.137,1.995),(.004,.114,2.052),(.032,.087,2.119),(.080,.048,2.179),
           (.108,.043,2.148),(.148,.031,2.116),(.177,.021,2.130),
           (.202,.012,2.141),(.218,.002,2.088)]
    stations=hair.spline(knots,8)
    slopes=np.gradient(stations[:,[0,2]],axis=0)
    def cone(u,t,over=0):
        at=np.clip(t,0,1)*(len(stations)-1)
        i=min(int(at),len(stations)-2)
        x,r,z=lerp(stations[i],stations[i+1],at-i)
        dx,dz=lerp(slopes[i],slopes[i+1],at-i)
        angle=np.arctan2(dx,dz)*.80*smooth((t-.15)/.31)
        a=TAU*u
        r*=1+.075*sin(5*a+.9*t)*sin(pi*t)**2
        across=(r+over)*sin(a)
        return A([x+across*cos(angle),.043-(.89*r+over)*cos(a),
                  z+.030*smooth(t/.44)-across*sin(angle)+.010*cos(a+.4)*r/.137])
    g.grid(cone,42,40,4)
    for lo,hi in [(.024,.094),(.129,.197)]:
        def ribbon(u,t):
            a=TAU*u
            level=lerp(lo,hi,t)+.024*sin(a+.35)+.008*cos(2*a+.8)
            return cone(u,level,.0023)
        g.grid(ribbon,60,6,9)
    p=cone(0,1)
    g.tube(lambda t:p+[0,0,-.021*t],.0025,6,steps=5)
    g.gem(p+[0,0,-.036],A([.016,.006,.023]),6)
    hair.bind(save(g,'ElainaHat',tex))

def pumps(n,key,tex,loafer=False,plain=False):
    g=Garment()
    # Project a low-cut upper onto the neutral foot. The foot and socks remain
    # visible through the opening and above the separate instep strap.
    for s in [-1,1]:
        start=len(g.p)
        # Width, arch and toe follow the turned-out foot along its long axis.
        sections=np.array([
            [-.180,.259,.006,.022],[-.168,.264,.032,.038],[-.141,.266,.050,.048],
            [-.105,.266,.061,.060],[-.068,.263,.064,.070],[-.032,.253,.063,.085],
            [.005,.242,.057,.113],[.044,.222,.049,.122],[.083,.213,.042,.104],
            [.107,.210,.026,.081],[.117,.209,.004,.075]])
        def last(d,across):
            y=lerp(sections[0,0],sections[-1,0],d)
            x,r,h=(np.interp(y,sections[:,0],col) for col in sections.T[1:])
            arch=.021*smooth((d-.49)/.27) if n==1 else 0
            return A([s*(x+r*cos(across)),y,.012+arch+(h-.012)*sin(across)**.73])
        for side in [-1,1]:
            def upper(u,t):
                opening=smooth((u-(.58 if loafer else .34))/.15)*smooth((.985-u)/.17)
                angle=lerp(0,pi/2-opening*1.21,t)
                return last(u,angle if side==1 else pi-angle)
            g.grid(upper,52,10,3)
            g.tube(lambda u:upper(u,1),.0028,3,steps=45)
        g.grid(lambda u,t:lerp(last(u,0),last(u,pi),t)-[0,0,.016],50,5,13)
        for angle in [0,pi]:
            g.grid(lambda u,t:last(u,angle)-[0,0,.016*t],50,3,13)
        if loafer:
            g.grid(lambda u,t:last(lerp(.46,.54,t),pi*u)+[0,0,.0035],32,5,3)
            g.grid(lambda u,t:last(.499+.016*(t-.5),lerp(1.29,1.85,u))+[0,0,.0045],10,2,13)
        elif n==0:
            g.grid(lambda u,t:last(lerp(.532,.586,t),pi*u)+[0,0,.003],32,4,3)
        else:
            if not plain:
                g.grid(lambda u,t:leg_ring(s,TAU*u,lerp(.160,.169,t),.0025)[0],36,3,3)
                for edge in [0,pi]:
                    low=last(.86,edge)+[0,0,.025];high=leg_ring(s,pi*.57 if edge==0 else -pi*.57,.163,.003)[0]
                    g.grid(lambda u,t:lerp(low,high,t)+[0,.008*(u-.5),0],4,8,3)
            def heel(u,t):
                a=TAU*u
                return A([s*(.212+(.016+.004*t)*sin(a)),.088-(.020+.004*t)*cos(a),lerp(-.004,.039,t)])
            g.grid(heel,28,5,13)
            g.grid(lambda u,t:lerp(heel(u,0),A([s*.212,.088,-.004]),t),28,2,13)
            if not plain:
                flower(g,last(.31,.77),.013,12)
        side='Left' if s==1 else 'Right'
        for i in range(start,len(g.p)):
            x,y,z=g.p[i];shin=.48*smooth((z-.105)/.075)
            if key == 'ROCStudent':
                # Fit the flex band to the UMA30 bare forefoot in bind space.
                toe=(1-shin)*smooth((.78*(abs(x)-.25)-y-.049)/.096)
            else:
                toe=.70*smooth((-.055-y)/.10)
            g.weights[i]={side+'Foot':1-toe-shin,side+'ToeBase':toe,side+'Leg':shin}
    save(g,key+'Shoes',tex)

def boots(g,s,point):
    def band(u,t):
        a=TAU*u;z=lerp(.263-.053*abs(sin(a)),.296+.031*abs(cos(a)),t)
        p=point(s,a,min(.268,z),.014-.004*t);p[2]=z
        return p
    g.grid(band,48,9,10)
    g.tube(lambda t:band(t,0),.003,6,steps=42)
    for side in [-1,1]:
        g.tube(lambda t:point(s,side*lerp(.05,1.92,t),lerp(.086,.151,t),.003),.0034,9,steps=14)

if __name__=='__main__':
    for name in ('ForeheadBob','ShionaLongHair'):bpy.data.objects.remove(bpy.data.objects[name],do_unlink=True)
    for n,key in enumerate(keys):
        tex=assets/(key+'Fabric.png');uniform(n,key,tex);head(n,key,tex)
        if n<2:pumps(n,key,tex)
        if n==0:hose(1,key,tex,top=.295)
        if n==2:witch_hat(tex);lace_boots('ElainaBoots',tex,decorate=boots,laced=False)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/ROCElaina.blend'))
