"""Author Sakura Hakama and Violet Cameo on the neutral Anime Female rig."""
from pathlib import Path
import sys
import bpy
import numpy as np

ROOT = Path.cwd()
sys.path[:0] = [str(ROOT/'Tools/AnimeFemale'),str(ROOT/'Tools/Wardrobe/WardrobeBatch')]
from build_vestments import Garment, bod, body, lerp, smooth, weights, TAU
from boot_shafts import fit_boot_shafts
import build_hairstyles as hair
from rig_outer_dresses import make_chain, assign
A = np.array
sin,cos,pi=np.sin,np.cos,np.pi
atlas=ROOT/'Assets/AnimeFemale/PeriodFabric.png'

def atlas_uv(tile,u,v):
    return ((tile%4+.012+.976*u)/4,1-(tile//4+.012+.976*v)/4)


def ring(a,z,western):
    k=smooth((1.32-z)/.86)
    levels=[.17,.28,.56,.85,1.05,1.17,1.27,1.34,1.4]
    if western:
        rx=np.interp(z,levels,[.49,.48,.423,.35,.28,.22,.172,.15,.14])
        ry=np.interp(z,levels,[.38,.37,.327,.276,.222,.174,.134,.12,.112])
        pleat=(.003+.020*k)*(cos(13*a+.3*k)+.34*cos(8*a-.45*k))
    else:
        rx=np.interp(z,levels,[.37,.366,.331,.29,.252,.212,.177,.15,.14])
        ry=np.interp(z,levels,[.266,.266,.255,.235,.214,.171,.14,.12,.11])
        # Narrow turned-under folds with broad flat pleat faces.
        phase=(a*14/TAU+.5)%1
        pleat=(.005+.028*k)*np.interp(phase,[0,.13,.23,.88,1],[-1, .75,1,.0,-1])
    return A([sin(a)*(rx+pleat),.019-cos(a)*(ry+pleat),z])


def shape_arm(s,d,a,r):
    return A([s*(.175+.71*d+.704*cos(a)*r),.060+.018*d-sin(a)*r,1.621-.704*d+.71*cos(a)*r])


def fabric_bow(g,p,scale,tile,tail=.17):
    p=A(p)
    for s in [-1,1]:
        def loop(u,v):
            f=sin(pi*u)
            return p+scale*A([s*f,(-.12-.24*sin(TAU*u))*f,.17*f+.16*sin(TAU*u)+(1-2*v)*(.12+.30*f)])
        g.grid(loop,18,6,tile)
        def end(u,v):
            return p+A([scale*s*(.16+.58*v+(u-.5)*(.41+.16*v)), -scale*(.1+.18*v+.08*sin(TAU*v)), -tail*v+.011*v*abs(2*u-1)])
        g.grid(end,7,12,tile)
    g.gem(p+[0,-scale*.14,0],scale*A([.23,.20,.22]),tile)


def fit_waist(g, center, take_in, attachments=(), loose=range(0)):
    """Ease the side seams into the belt, with the same waist DNA on all layers."""
    bottom=max(1.19,center-.165)
    def influence(z):
        return smooth((z-bottom)/(center-.035-bottom))*smooth((center+.18-z)/.14)

    # Slide an ornament by its attachment point so its knot retains its volume.
    anchors={i:anchor for indices,anchor in attachments for i in indices}
    for i,(p,w) in enumerate(zip(g.p,g.weights)):
        if i in loose or any(v>0 and k.endswith(('Arm','Shoulder')) for k,v in w.items()):
            continue
        anchor=anchors.get(i,p)
        fit=influence(anchor[2])
        if fit<=0:
            continue
        p[0]-=anchor[0]*take_in*fit
        weight=.82*fit
        g.weights[i]={k:v*(1-weight) for k,v in w.items()}
        g.weights[i]['LowerBackAdjust']=weight


def flower(g,p,r,tile,rose=False):
    p=A(p)
    for layer in range(3 if rose else 1):
        count=7-layer if rose else 5
        for j in range(count):
            a=TAU*(j+.4*layer)/count
            def petal(u,t):
                w=sin(pi*t)**.64*(u*2-1)
                along=(.12+.89*t-.13*w*w)*(1-.23*layer)
                across=w*(.5 if rose else .55)*(1-.2*layer)
                return p+r*A([sin(a)*along+cos(a)*across,-.18-.21*layer-.27*t+.20*w*w,cos(a)*along-sin(a)*across])
            g.grid(petal,6,7,tile)
    g.gem(p+[0,-r*(.78 if rose else .28),0],A([.19,.13,.19])*r,2)


def torso(g,western):
    attachments=[]
    tile=6 if western else 0
    for j in range(4):
        def shell(u,t):
            a=TAU*(j+u)/4
            neckline=1.703 if western else 1.707-.077*max(cos(a),0)**5
            return bod(a,lerp(neckline,1.269,t),.006)
        g.grid(shell,18,20,tile)
    if not western:
        # Wrap the inner collar first. The outer collar crosses over it and reaches the obi.
        for side in (-1,1):
            def overlap(u,t):
                t=t*(.29 if side==-1 else 1)
                z=lerp(1.713,1.347,t)
                a=side*np.interp(t,[0,.24,1],[.99,0,-.82])+(u-.5)*(.33+.10*t)
                return bod(a,z,.014+(.005 if side==1 else 0))
            g.grid(overlap,9,30,1)
            g.tube(lambda t:overlap(0,t),.0037,3)
        g.grid(lambda u,t:bod(TAU*u,lerp(1.408,1.325,t),.017),64,8,2)
        g.grid(lambda u,t:bod(TAU*u,lerp(1.392,1.297,t),.023+.004*sin(pi*t)),64,10,5)
        anchor=bod(.54,1.327,.052)
        first=len(g.p)
        fabric_bow(g,anchor,.092,5,.26)
        attachments.append((range(first,len(g.p)),anchor))
    else:
        # Jabot tiers, scalloped collar, narrow piping and embossed buttons.
        g.grid(lambda u,t:bod(TAU*u,lerp(1.73+.003*cos(24*TAU*u),1.662,t),.008),64,9,8)
        for j in range(3):
            def jabot(u,t):
                a=(u-.5)*(.66+.28*t+.09*j)
                z=lerp(1.675-j*.043,1.607-j*.049+.009*abs(2*u-1)+.003*cos(12*pi*u),t)
                return bod(a,z,.018+j*.001+.005*t*(1+.5*cos(u*10*pi)))
            g.grid(jabot,34,8,8)
        for side in (-1,1):
            def lapel(u,t):
                a=side*(lerp(.91,.18,t)+u*(.36+.35*sin(pi*t))+.18*np.exp(-((t-.35)/.09)**2))
                return bod(a,lerp(1.684,1.465,t),.014)
            g.grid(lapel,7,24,13)
            g.tube(lambda t:lapel(.05,t),.0022,7)
            g.grid(lambda u,t:bod(side*lerp(.08,pi,u),lerp(1.346,1.231+.038*abs(2*u-1),t),.012+.022*t),32,10,6,reverse=side<0)
        fabric_bow(g,bod(0,1.655,.033),.065,10,.086)
        g.gem(bod(0,1.656,.043),A([.013,.006,.017]),2)
        g.gem(bod(0,1.656,.047),A([.009,.005,.012]),11)
        for z in np.linspace(1.32,1.49,5):g.gem(bod(0,z,.017),A([.006,.0038,.006]),2)
    return attachments


def sleeves(g,western):
    for s in (-1,1):
        if western:
            def sleeve(u,t):
                d=lerp(-.04,.575,t);a=u*TAU
                r=np.interp(d,[-.04,.01,.07,.15,.22,.32,.48,.575],[.064,.089,.107,.085,.061,.061,.047,.041])
                r+=.007*cos(7*a+t)*np.exp(-((d-.09)/.10)**2)
                return shape_arm(s,d,a,r)
            g.grid(sleeve,36,29,6,'arm',reverse=s<0)
            def cuff(u,t):return shape_arm(s,lerp(.478,.576,t),u*TAU,lerp(.053,.060,t))
            g.grid(cuff,36,8,8,'arm',reverse=s<0)
            g.grid(lambda u,t:shape_arm(s,lerp(.56,.606+.004*cos(18*TAU*u),t),u*TAU,.050+t*(.014+.005*cos(12*TAU*u))),48,7,8,'arm',reverse=s<0)
            for d in [.501,.54,.568]:g.gem(shape_arm(s,d,1.1,.058),A([.005,.005,.006]),2,'arm')
        else:
            # Cut a pouch into the lower sleeve, leaving the hand opening near the top.
            def furisode(u,t):
                a=TAU*u; d=lerp(-.055,.57,t); r=np.interp(t,[0,.12,.34,1],[.055,.092,.086,.069])
                q=shape_arm(s,d,a,r)
                hang=((1-cos(a))*.5)**.8*smooth(t/.56)
                q+=A([s*.04*hang,-.026*sin(a)*hang,-(.315+.038*t)*hang])
                return q
            start=len(g.p);g.grid(furisode,48,32,0,'arm',reverse=s<0)
            vertices=A(g.p[start:]);hmin,hmax=np.min(vertices[:,2]),np.max(vertices[:,2])
            for j in range(33):
                anchor=shape_arm(s,lerp(-.055,.57,j/32),0,0)
                for i in range(49):
                    n=start+j*49+i;g.weights[n]=weights(anchor,'arm')
                    q=g.p[n];near=np.abs(vertices[:,2]-q[2])<.019
                    span=vertices[near,0]*s
                    g.uv[n]=atlas_uv(0,np.clip((q[0]*s-span.min())/max(np.ptp(span),.014),0,1),(hmax-q[2])/(hmax-hmin))
            # Dark lining around the opening and a sewn lower end.
            cap=len(g.p)
            g.grid(lambda u,t:furisode(u,1)+A([-s*.025*t,0,.018*t]),48,4,3,'arm',reverse=s>0)
            g.grid(lambda u,t:lerp(furisode(.26+.24*t,1),furisode(.74-.24*t,1),u),8,12,0,'arm',reverse=s<0)
            g.weights[cap:]=[weights(shape_arm(s,.57,0,0),'arm')]*(len(g.p)-cap)


def skirt(g,western):
    first=len(g.p)
    hem=.413 if western else .228
    def surface(u,t):
        a=TAU*u
        bottom=hem+(.012*cos(7*a) if western else .008*cos(14*a))
        return ring(a,lerp(1.365,bottom,t),western)
    g.grid(surface,144,36,6 if western else 4,'skirt')
    for j in range(37):
        for i in range(145):
            g.uv[first+j*145+i]=atlas_uv(6 if western else 4,.5+.49*sin(TAU*i/144),j/36)
    if western:
        for tier,(top,bottom,tile) in enumerate([(.444,.336,6),(.362,.265,13),(.302,.210,11)]):
            def frill(u,t):
                a=TAU*u
                z=lerp(top,bottom+.008*cos(10*a),t)
                p=ring(a,z,True);p[:2]+=A([sin(a),-cos(a)])*(.030-.011*tier+.024*t+(.004+.013*t)*cos(39*a+.4*tier))
                return p
            g.grid(frill,156,8,tile,'skirt')
            g.grid(lambda u,t:frill(u,.88+t*.12)+A([.002*sin(TAU*u),-.002*cos(TAU*u),0]),156,3,8 if tile==11 else 9,'skirt')
        for side in (-1,1):
            # Side overskirt gathered at each hip, with three descending swag folds.
            def swag(u,t):
                a=side*lerp(.32,3.12,u)
                bottom=1.19-.36*sin(pi*u)**.78-.050*u
                p=ring(a,lerp(1.302,bottom,t),True)
                relief=.032+.036*t+.032*sin(pi*u)*cos(5*pi*t-2.4*cos(pi*u))
                p[:2]+=relief*A([sin(a),-cos(a)])
                return p
            g.grid(swag,52,24,7,'skirt',reverse=side<0)
            g.grid(lambda u,t:swag(u,.94+.06*t)+A([side*.002,-.001,0]),52,4,9,'skirt',reverse=side<0)
    return list(range(first,len(g.p)))


def bind_skirt(obj,ids,western,guide_ring=ring,hem_z=.232,adjust_columns=None,top_z=1.19):
    q=A([v.co[:] for v in obj.data.vertices])
    angles=np.arange(0,361,45)
    labels=['Front','LeftEdge','LeftSide','LeftRear','Back','RightRear','RightSide','RightEdge']
    heights=np.linspace(top_z,hem_z,4)
    columns=[]
    for a,label in zip(angles,labels):
        guides=[guide_ring(np.radians(a),z,western) for z in heights]
        columns.append((heights,make_chain(obj,obj.name+'Outer'+label,guides)))
    az=np.degrees(np.arctan2(q[ids,0],.019-q[ids,1]))%360
    across=np.interp(az,angles,range(9))
    if adjust_columns is not None:across=adjust_columns(across)
    assign(obj,ids,q,columns+[columns[0]],across)


def headdress(western):
    g=Garment()
    if western:
        def hat(a,r,z):
            x=r*sin(a);return A([x,.04-r*.91*cos(a),z+.37*x+.041*cos(a)*r/.2])
        g.grid(lambda u,t:hat(TAU*u,lerp(.122,.231,t),2.012-.014*sin(t*pi)+.016*t*t),72,12,10)
        g.grid(lambda u,t:hat(TAU*u,lerp(.136,.105,t),2.008+.070*sin(t*pi/2)),56,12,10)
        g.grid(lambda u,t:hat(TAU*u,lerp(.106,.001,t),2.078+.006*t),56,5,10)
        g.grid(lambda u,t:hat(TAU*u,.137,lerp(2.015,2.036,t)),72,4,5)
        g.grid(lambda u,t:hat(TAU*u,lerp(.133,.228,t),2.005-.014*sin(t*pi)+.013*t*t-.003*cos(32*TAU*u)*t**4),128,8,8)
        fabric_bow(g,[-.161,.002,1.956],.075,10,.211)
        for p,r in [((-.095,-.108,2.062),.040),((-.044,-.103,2.081),.029),((-.137,-.084,2.034),.029)]:flower(g,p,r,12,True)
    else:
        fabric_bow(g,[-.127,.057,1.936],.05,10,.091)
        p=A([.125,-.054,1.969])
        flower(g,p,.043,14,True);flower(g,p+[.016,-.010,-.043],.026,11)
        for k in range(3):
            origin=p+A([.014+k*.014,.001,-.045])
            def cord(t):return origin+A([.009*sin(pi*t),0,-(.065+.019*k)*t])
            g.tube(cord,.0022,2,steps=10)
            for t in (.52,1):g.gem(cord(t),A([.008,.006,.014])*(.78+.22*t),14 if k%2==0 else 11)
        for k in range(2):
            g.tube(lambda t:p+A([.031+.021*sin(TAU*t),.003, .012+k*.021+.014*cos(TAU*t)]),.0025,10,steps=24)
    name='CameoRoseHat' if western else 'SakuraKanzashi'
    obj=g.save(name,atlas);hair.bind(obj)


class PeriodHair(hair.Hair):
    def surface(self,points,u,ribbon=False):
        if points.shape[1]==13:
            points,u=points[:,::2],u[::2]
        super().surface(points,u,ribbon)

class SakuraHair(PeriodHair):
    fringe_swatch=None

    def surface(self,points,u,ribbon=False):
        start=len(self.uv)
        super().surface(points,u,ribbon)
        uv=A(self.uv[start:])
        if self.fringe_swatch is None:
            uv[:,0]*=.5
        else:
            rows=len(points)
            across=np.tile(u[::2] if len(u)==13 else u,rows)
            uv[:,0]=(.5+(self.fringe_swatch+.025+.95*across)/8)
            uv[:,1]=np.repeat(.994-.988*np.linspace(0,1,rows)**1.3,len(uv)//rows)
        self.uv[start:]=uv

def hairstyle(western,tex):
    h=PeriodHair() if western else SakuraHair()
    h.shell()
    for j,a in enumerate(np.linspace(1.08,TAU-1.08,18)):
        side,depth=sin(a),-cos(a)
        knots=[[*hair.crown(a,phi),w] for phi,w in [(.12,.005),(.61,.023),(1.13,.033),(1.52,.033)]]
        for t,w in [(.22,.036),(.49,.040),(.76,.032),(1,.00055)]:
            end=(.60 if western else .43)+.028*sin(j*2.1)
            flare=.091 if western else .058
            knots.append([side*(.14+flare*sin(t*pi*.73))+.030*t*sin(8*t+j*.54),.046+.146*depth+.070*t,1.893-t*end,w])
        h.lock(knots,normal=(side,depth,0),thickness=.27)
    if western:
        # The middle part hangs between the eyes. Shorter wisps expose each
        # upper lid, and the outermost locks turn inwards at cheek level.
        t=np.linspace(0,1,9)
        for a,phi,sweep,width in [(-1.04,2.17,-.08,.020),(-.79,1.96,.14,.019),(-.55,1.80,.16,.019),
                                   (-.36,1.73,.11,.017),(-.10,1.90,-.09,.023),(.045,1.81,-.07,.013),
                                   (.27,1.75,-.13,.018),(.54,1.70,-.10,.018),(.70,1.90,-.14,.017),
                                   (.91,2.02,-.07,.021),(1.05,2.15,.09,.020)]:
            angles=lerp(.10+a*.23,a,t)+sweep*sin(pi*t)
            polar=lerp(.19,phi,t)
            points=A([hair.crown(angle,p) for angle,p in zip(angles,polar)])
            # Stagger neighbouring overlapping locks along their normal, as
            # separate sheets. Identical radii cause a serrated highlight.
            points[:,1]-=(.010+.005*cos(a*12))*sin(polar)
            points[:,2]+=.002
            widths=width*A([.16,.70,1,1.06,1.03,.92,.66,.31,.015])
            h.lock(np.column_stack([points,widths]),thickness=.17)
        for s in (-1,1):
            h.lock([(s*x,y,z,w) for x,y,z,w in [
                (.090,-.049,1.978,.014),(.108,-.074,1.916,.021),(.108,-.086,1.859,.023),
                (.103,-.082,1.823,.022),(.095,-.077,1.796,.020),(.079,-.073,1.777,.010),
                (.069,-.068,1.769,.0004)]],
                normal=(s*.34,-1,0))
    else:
        # Rounded, inward-curving bangs meet between the brows. The shorter
        # fans above each iris make room for the upper lashes.
        t=np.linspace(0,1,10)
        for a,end,sweep,width,strip in [(-1.00,2.22,-.17,.022,3),(-.76,2.04,-.13,.020,1),
                (-.59,1.83,-.11,.018,1),(-.36,1.76,-.15,.018,1),(-.21,1.88,-.18,.021,0),
                (.04,1.905,-.045,.030,0),(.18,1.85,.065,.020,0),(.38,1.72,.17,.020,2),
                (.64,1.90,.16,.020,2),(.81,2.02,.13,.019,2),(1.01,2.18,.19,.021,3)]:
            angle=lerp(.04+a*.30,a,t)+sweep*sin(pi*t)
            polar=lerp(.17,end,t)
            points=A([hair.crown(az,p) for az,p in zip(angle,polar)])
            points[:,1]-=(.010+.004*cos(13*a)+(.005 if strip==0 and a>0 and a<.1 else 0))*sin(polar)
            widths=width*A([.15,.64,.93,1,1.06,1.05,1,.84,.51,.018])
            h.fringe_swatch=strip
            h.lock(np.column_stack([points,widths]),thickness=.18)
        for s in (-1,1):
            h.fringe_swatch=3
            h.lock([(s*x,y,z,w) for x,y,z,w in [
                (.086,-.050,1.976,.011),(.108,-.071,1.914,.018),(.111,-.087,1.857,.017),
                (.106,-.087,1.824,.015),(.097,-.077,1.795,.013),(.086,-.074,1.773,.006),
                (.076,-.067,1.762,.0005)]],normal=(s*.3,-1,0))
        h.fringe_swatch=None
    for s in (-1,1):
        for j in range(2):
            points=[(.099,-.034,1.978,.013),(.122,-.065,1.908,.023),(.130,-.071,1.818,.019),(.115,-.080,1.74,.018),(.133,-.092,1.676,.014),(.142,-.116,1.626,.011),(.119,-.123,1.584,.0004)]
            h.lock([(s*(x+.012*j),y+.012*j,z-.015*j,w) for x,y,z,w in points],normal=(s*.36,-1,0))
        if western:
            for strand in range(2):
                pts=[]
                for t in np.linspace(0,1,14):
                    a=.87+.99*t
                    q=hair.crown(s*a,1.24+.57*t)
                    q+=A([s*(.009+.006*sin(t*8*pi+strand*pi)),0,.007*cos(t*8*pi+strand*pi)])
                    pts.append([*q,.012])
                h.lock(pts,normal=(s,.1,0),thickness=.61)
    obj=h.finish('CameoWaves' if western else 'SakuraWaves',tex);hair.bind(obj)


def lace_boots(name="PeriodLaceBoots", texture=atlas, decorate=None, laced=True):
    g=Garment()
    # Horizontal lasts. Forefoot turns out with the neutral UMA foot.
    levels=[.003,.019,.031,.048,.067,.090,.126,.162,.201,.246,.268]
    radius=[.050,.053,.054,.053,.048,.043,.040,.040,.041,.047,.048]
    front=[-.166,-.17,-.167,-.151,-.106,-.067,-.033,-.017,-.013,-.019,-.020]
    back=[.107,.112,.114,.115,.115,.114,.110,.095,.088,.091,.092]
    def point(s,a,z,expand=0):
        toe,heel=np.interp(z,levels,front),np.interp(z,levels,back)
        y=(toe+heel)/2-(heel-toe)*cos(a)/2
        axis=.217-.11*max(z-.10,0)-.28*(y-.039)
        return A([s*(axis+(np.interp(z,levels,radius)+expand)*sin(a)),y-expand*cos(a),z])
    for sign in (-1,1):
        start=len(g.p)
        def band(lo,hi,n,t0,t1,expand=0):
            at=len(g.p)
            g.grid(lambda u,v:point(sign,TAU*u,lerp(lo,hi,v),expand),32,n,15)
            for j in range(n+1):
                for i in range(33):
                    g.uv[at+j*33+i]=atlas_uv(15,lerp(t0,t1,i/32),j/n)
        band(.003,.026,3,.71,.83,.002)
        band(.024,.268,26,.01,.65)
        band(.257,.269,2,.70,.82,.0015)
        for z,inset in ((.003,1),(.267,.27)):
            g.grid(lambda u,t:lerp(point(sign,TAU*u,z),point(sign,TAU*u,z)*[0,0,1]+A([sign*.21,.044,0]),inset*t),32,3,15)
        for side in ((-1,1) if laced else ()):
            def eyelet(t):return point(sign,side*.50,lerp(.075,.244,t),.0015)
            g.tube(eyelet,.0025,15,steps=17)
            for k in range(6):
                z=.082+.028*k
                def lace(t):
                    a=side*lerp(.50,-.50,t)
                    return point(sign,a,z+.028*t,.0034+.002*sin(pi*t))
                first=len(g.p);g.tube(lace,.0027,15,steps=8)
                for n in range(first,len(g.p)):g.uv[n]=atlas_uv(15,.91,.5)
                g.gem(point(sign,.50*side,z,.0028),A([.0044,.0024,.0044]),2)
        if decorate:
            decorate(g, sign, point)
        for n in range(start,len(g.p)):
            _,y,z=g.p[n]
            toe=.68*smooth((-.060-y)/.095);leg=.55*smooth((z-.095)/.11)
            limb='Left' if sign>0 else 'Right'
            g.weights[n]={limb+'Foot':1-toe-leg,limb+'ToeBase':toe,limb+'Leg':leg}
    boot = g.save(name,texture)
    if name in ('ElainaBoots', 'EnglandSchoolBoots', 'LilySeraphBoots'):
        fit_boot_shafts(boot, body)


if __name__ == '__main__':
    for n in ('ForeheadBob','ShionaLongHair'):bpy.data.objects.remove(bpy.data.objects[n],do_unlink=True)
    tex=ROOT/'Assets/AnimeFemale/SakuraChestnutColor.png'
    cameo_tex=hair.strand_atlas('CameoChestnut',[39,30,33],(85,65,67),(151,122,122))
    for western in [False,True]:
        g=Garment();attachments=torso(g,western);sleeves(g,western);ids=skirt(g,western)
        fit_waist(g,1.344 if western else 1.355,.19 if western else .075,attachments)
        g.lining=[(0,0)]*len(g.p)
        obj=g.save('CameoWalkingDress' if western else 'SakuraHakama',atlas)
        bind_skirt(obj,ids,western);headdress(western);hairstyle(western,cameo_tex if western else tex)
    lace_boots()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/AnimeFemale/PeriodWardrobe.blend'))
