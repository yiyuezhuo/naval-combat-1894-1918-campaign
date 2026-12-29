"""Build GPT Girl on the neutral AnimeFemale.blend. Supply UMA_3.blend after --."""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_clerics import (
    ASSETS, Garment, TAU, bind_skirt, fit_waist, hair, join_extra, leg_band, lerp,
    pumps, shape_arm, smooth,
)
from build_four_heroes import leg_ring
from build_period import PeriodHair, atlas_uv
from build_poppy import cotton

A = np.array
pi, sin, cos = np.pi, np.sin, np.cos
NAME = "GPTGirl"
FABRIC = ASSETS / (NAME + "Fabric.png")


class Silk(Garment):
    def grid(self, func, cols, rows, tile, zone="body", reverse=False):
        start = len(self.p)
        super().grid(func, cols, rows, tile, zone, reverse)
        # Differentiate mint and pearl on the two sides of the cascading flounces.
        # Illustrated Fabric samples (+1 column, -1 row) on a lined reverse.
        for k in range(start, len(self.p)):
            j, i = divmod(k-start, cols+1)
            guard = .008 if tile in (8, 15) else .042
            self.uv[k] = atlas_uv(tile, lerp(guard, 1-guard, i/cols), lerp(guard, 1-guard, j/rows))
            self.lining[k] = (float(tile == 12), 0)


def knot(g, p, size, turn=0):
    # Map a full disk rather than a stretched square on the crest of a sphere.
    p = A(p)
    def medallion(u, t):
        a = TAU*u
        r = size*(1-.998*t)
        v = sin(a)*r*(1+.036*cos(6*a))
        return p + [v*cos(turn), v*sin(turn)-.003*sin(t*pi/2), r*cos(a)*(1+.036*cos(6*a))]
    # Close the back on the same plane as the applique, including its tilt.
    g.grid(lambda u,t: medallion(u,t)+[0,.007,0],48,2,3)
    g.grid(lambda u,t: medallion(u,0)+[0,.007*t,0],60,1,3)
    start = len(g.p)
    g.grid(medallion, 60, 5, 8)
    for i in range(start, len(g.p)):
        j, k = divmod(i-start, 61)
        a = TAU*k/60
        r = .496*(1-j/5)
        g.uv[i] = atlas_uv(8, .5+r*sin(a), .5-r*cos(a))
    g.tube(lambda u: medallion(u, 0)+[0, .0008, 0], .0016, 10, steps=48, sides=4)


def bow(g, p, size, tail=0, zone="body", turn=0):
    p = A(p)
    def place(x, y, z):
        return p + A([x*cos(turn)-y*sin(turn), x*sin(turn)+y*cos(turn), z])
    for s in (-1, 1):
        def loop(u, t):
            d = sin(pi*u)
            width = .14+.34*d+.075*sin(TAU*u)
            return place(s*size*d, -size*(.12+.24*sin(TAU*u)+.12*sin(2*pi*t))*d,
                         size*(.20*d+.116*sin(TAU*u)+(1-2*t)*width))
        g.grid(loop, 14, 7, 1, zone)
        if tail:
            def streamer(u, t):
                return place(size*(s*(.10+.53*t)+(u-.5)*(.33+.175*t)),
                             -size*(.06+.29*t+.09*sin(2*pi*t)+.08*cos(2*pi*u)),
                             -tail*t+.18*size*t*abs(u-.5)*2)
            g.grid(streamer, 6, 9, 14, zone)
    g.gem(p-[0, .16*size, 0], size*A([.18, .14, .185]), 2, zone)
    g.gem(p-[0, .26*size, 0], size*A([.105, .095, .135]), 11, zone)


def pendant(g, p, height, zone="body"):
    p = A(p)
    g.tube(lambda t: p-[0, 0, t*height], .0022, 2, zone, 5, 5)
    for t, r in [(0, .007), (.32, .005), (.66, .010), (.96, .006)]:
        g.gem(p-[0, 0, t*height], A([r, r, r*1.41]), 2, zone)


def corsage(g):
    # Bare shoulders with narrow straps, fan pleats gathered into a fitted sash.
    def edge(a):
        return 1.568+.031*max(0, cos(a))**3-.012*max(cos(a), 0)**38
    def silk(a, z, pad=0):
        gather = .005*cos(26*a+3*z)*smooth((z-1.437)/.082)
        return cotton(a, z, .009+pad+gather-.014*smooth((1.46-z)/.032))
    g.grid(lambda u,t: silk(TAU*u,lerp(edge(TAU*u),1.421,t)), 96, 24, 4)
    def lace(u, t):
        a = TAU*u
        f = cos(36*a)
        return silk(a, edge(a)+t*(.029+.006*f), .009+t*(.013+.009*f))
    g.grid(lace, 180, 4, 6)
    g.tube(lambda u: lace(u, 0), .003, 7, steps=96)
    for s in (-1, 1):
        def strap(u, t, pad=0):
            a = lerp(-.085, pi+.09, t)
            return A([s*(.114+.023*(u-.5)-.013*sin(a)), .036-(.106+pad)*cos(a),
                      1.584+(.116+pad)*sin(a)-.021*t])
        g.grid(strap, 6, 25, 1)
        for u in (0, 1):
            g.tube(lambda t: strap(u, t, .0015), .002, 10, steps=22, sides=4)
        # The white inset tapers from the ruffled neckline to the high collar.
        def bib(u, t):
            z = lerp(1.679, 1.556, t)
            return cotton(s*(.78+.05*t)*u,z,.013+.004*cos(6*pi*u)+.018*t)
        g.grid(bib, 20, 14, 0)
        g.tube(lambda t:bib(1,t),.003,10,steps=14)
    def collar(u, t):
        a = TAU*u
        r = .076+.007*t+.006*cos(24*a)
        return A([sin(a)*r,.047-cos(a)*(r+.004),1.726-.055*t+.004*cos(24*a)])
    g.grid(collar, 112, 6, 6)
    g.grid(lambda u,t: A([.088*sin(TAU*u),.047-.092*cos(TAU*u),1.690-.014*t]),
           64,2,1)

    def belt(a,t,pad=0):
        z = lerp(1.456-.014*cos(a)**4,1.309-.039*max(0,cos(a))**6,t)
        q = cotton(a,z,.014+pad)
        q[0] *= 1-.062*sin(pi*t)
        q[1] *= 1-.065*sin(pi*t)
        return q
    g.grid(lambda u,t: belt(TAU*u,t), 80, 12, 1)
    for s in (-1, 1):
        g.grid(lambda u,t:belt(s*u*(.5-.20*t),t,.005), 10, 9, 0)
        g.tube(lambda t:belt(s*(.5-.20*t),t,.007), .003, 2, steps=16)
        for j in range(2):
            g.tube(lambda t:belt(s*(.47+.93*t), .17+.24*j+.26*(t if j==0 else 1-t),.004),
                   .0017,2,steps=16,sides=4)
            g.gem(belt(s*(.50+.36*j),.43,.007), A([.006,.006,.009]), 2)
    for t in (0,1):
        g.tube(lambda u:belt(TAU*u,t,.004), .0034, 2, steps=64)
    bow(g,[0,-.068,1.656],.064,.091)
    # Place the brooch on one rigid mount to preserve its circle in a deep bend.
    start = len(g.p)
    bow(g,[0,-.157,1.485],.081,.106)
    knot(g,[0,-.19,1.501],.039)
    g.weights[start:]=[{"Spine1":.63,"Spine":.37}]*(len(g.p)-start)
    pendant(g,[0,-.169,1.444],.113)


def sleeves(g):
    for s in (-1, 1):
        def cuff(u, d, radius):
            return shape_arm(s, d, TAU*u, radius)
        def puff(u, t):
            d = lerp(.113,.502,t)
            r = np.interp(t,[0,.11,.36,.55,.76,.91,1],[.082,.091,.085,.094,.102,.103,.059])
            fold = .010*cos(TAU*u*10+2*sin(t*6))+.005*cos(TAU*u*6+8*t)
            return cuff(u,d,r+fold*sin(pi*t)**.46)
        g.grid(puff, 60, 28, 0, "arm", reverse=s<0)
        for d, r, direction in ((.113,.084,-1),(.502,.063,1)):
            def frill(u,t):
                f = cos(TAU*13*u)
                return cuff(u,d+direction*t*(.05+.007*f),r+.005+t*(.036+.013*f))
            g.grid(frill, 78, 5, 6, "arm")
            g.grid(lambda u,t:cuff(u,d+.019*(t-.5),r+.008),48,3,1,"arm")
            for edge in (-1, 1):
                g.tube(lambda u:cuff(u,d+.009*edge,r+.008),.0016,2,"arm",48,4)
            a = .148 if direction<0 else .111
            bow(g,cuff(a,d,r+.031),.044 if direction<0 else .029,
                .090 if direction<0 else .04,"arm",s*.35)


def guide(a,z,western=True,pad=0):
    levels = [.17,.35,.61,.88,1.02,1.15,1.244,1.319,1.37]
    w = np.interp(z, levels, [.406,.398,.355,.298,.254,.211,.174,.15,.144])
    d = np.interp(z, levels, [.309,.29,.259,.211,.174,.147,.133,.119,.116])
    seat = .044*max(0,-cos(a))*np.exp(-((z-1.04)/.205)**2)
    fold = (.003+.015*smooth((1.29-z)/.86))*cos(16*a+.6*sin(z*6))
    return A([(w+pad+fold)*sin(a),.013-(d+pad+fold)*cos(a)+seat,z])


def skirt(g):
    # One continuous foundation and two gathered petticoat edges.
    g.grid(lambda u,t:guide(TAU*u,lerp(1.345,.245,t)),104,40,0,"skirt")
    for top, hem, extra in [(.32,.182,0),(.395,.268,.006)]:
        def tier(u,t):
            a = TAU*u
            y = cos(44*a)
            z = lerp(top,hem+.009*y+.009*cos(9*a),t)
            return guide(a,z,pad=extra-.008+.014*y*t+.029*t)
        g.grid(tier,220,7,6,"skirt")
    # Long white overpanel has a waved, rising front hem. Fluted side panels
    # turn back on themselves so that the sage lining shows through.
    def apron(a,t):
        scatter = sin(9*a+.45)+.62*cos(14*a-1)
        hem = .265+.196*max(0,cos(a))**2+.044*scatter
        return guide(a,lerp(1.316,hem,t),pad=.009+.026*t+.013*t**3*scatter)
    g.grid(lambda u,t:apron(TAU*u,t),144,31,0,"skirt")
    g.tube(lambda u:apron(TAU*u,1),.0023,7,"skirt",144,4)
    for s in (-1,1):
        # Two staggered cascades. A folded return below each slanted hem shows
        # the inside of the cloth even when the viewer looks level at the model.
        for layer in (0,1):
            count=4 if layer==0 else 3
            step=(.857 if layer==0 else .78)/count
            for j in range(count):
                top=1.234-step*j-.058*layer
                def panel(u,t):
                    # Low scalloped point at the nearer corner of the seam.
                    f=(j+t)/count
                    base=.397+.172*f+.395*layer
                    span=.206+.103*f
                    a=base+(2*u-1)*span*(.48+.52*t)+.085*cos(pi*t+.22)*(1-u)
                    drop=step*(.91+.38*(1-u)**3+.13*sin(pi*u))+.048
                    z=top+.057-t*drop
                    pleat=.012*cos(pi*(u*3+t*.35))+.007*sin(9*u)
                    pad=.041+.008*layer+(.026+.034*(1-u)+pleat)*smooth(t)
                    return guide(s*a,z,pad=pad)
                def inner(u,t):
                    # Tuck a curved mint facing into the top of the next seam.
                    outer=panel(u,1)
                    return outer + A([s*(.057*(1-u)*sin(.62*pi*t)-.034*u*t),
                                      .069*t-.025*sin(pi*t),
                                      -.10*(1-u)**1.85*t+.008*u*t])
                g.grid(panel,16,10,12,"skirt",reverse=s<0)
                g.grid(inner,16,5,9,"skirt",reverse=s>0)
                g.tube(lambda u:panel(u,1),.0019,3,"skirt",18,4)

        def train(u,t):
            a = s*(.89+1.07*u+.31*t)
            return guide(a, lerp(1.308,.302+.55*(1-u)**3+.052*sin(8*u),t),
                         pad=.046+.008*sin(6*pi*u)+.017*t)
        g.grid(train,24,30,1,"skirt")
        g.tube(lambda t:train(.024,t),.0025,2,"skirt",30,5)

        def sash(u,t):
            a = s*(.779+.274*t+(.27-.119*t)*(u-.5))
            pad = .056+(.154+.079*(u-.5))*t**2+.012*sin(9*t)+.006*cos(TAU*u)
            z = lerp(1.308,.515+.055*abs(2*u-1),t)
            return guide(a,z,pad=pad)
        g.grid(sash,9,32,15,"skirt")
        p = sash(.5,1)
        pendant(g,p,.077,"skirt")
        for j in range(7):
            g.tube(lambda t: p+[.012*sin(j)*t,.010*cos(j)*t,-.042-.059*t],.0025,2,"skirt",3,4)
        def streamer(u,t):
            a = s*(.764-.165*t+(u-.5)*(.22-.054*t))
            return guide(a,lerp(1.309,1.037+.026*abs(2*u-1),t),pad=.063+.042*t+.006*cos(TAU*u))
        g.grid(streamer,7,15,14,"skirt")
        pendant(g,streamer(.5,1),.10,"skirt")
        bow(g,guide(s*.765,1.312,pad=.061),.072,.078,"skirt",s*.66)


def gown():
    g=Silk()
    corsage(g)
    sleeves(g)
    first=len(g.p)
    skirt(g)
    fit_waist(g,1.318,.026)
    # Leave the crossed ankle ribbons visible after the long-skirt solver relaxes.
    def fit_skirt(p):
        extent=smooth((1.21-p[2])/.87)
        # Slim the side panels near the resting hands, leaving room at the seat.
        side=abs(p[0])**2/(p[0]**2+(p[1]-.015)**2+.0001)
        p[0]*=1-.096*extent-.221*side*np.exp(-((p[2]-1.019)/.221)**2)
        p[1]*=1-.065*extent
        p[2]+=.144*extent
    for p in g.p[first:]:
        fit_skirt(p)
    def fitted_guide(a,z,western):
        q=guide(a,z-.144*smooth((1.21-z)/.87))
        fit_skirt(q)
        q[2]=z
        return q
    obj=g.save(NAME+"Gown", FABRIC)
    bind_skirt(obj,list(range(first,len(g.p))),True,fitted_guide,hem_z=.30,top_z=1.232)


def curls():
    h=PeriodHair()
    h.shell()
    # Light overlapping centre fringe and parted temple locks.
    for i,(target,end,width) in enumerate([
        (-1.08,1.92,.032),(-.86,1.77,.031),(-.56,1.65,.031),(-.32,1.71,.022),
        (-.11,1.76,.019),(.12,1.70,.033),(.34,1.62,.025),(.68,1.69,.036),
        (.92,1.86,.032),(1.16,2.00,.023),
    ]):
        angles = np.linspace(.26,target,7)+.18*np.sin(np.linspace(0,pi,7))*np.sign(target-.16)
        points = []
        for a, polar, w in zip(angles, np.linspace(.14,end,7), [.09,.59,.95,1,.97,.61,.014]):
            q = hair.crown(a,polar)
            q[1] -= (.012+.003*sin(i*5))*sin(polar)
            q[2] += .004
            points.append([*q,w*width])
        h.lock(points,thickness=.315)
        if i in (1,2,4,5,6,7):
            h.lock([(x+.007-.016*t/6,y-.007,z-.008*t/6,w*.237)
                    for t,(x,y,z,w) in enumerate(points)],thickness=.43)

    # Scallop the curtain into waves that grow below the shoulder blades.
    for i,a in enumerate(np.linspace(.99,TAU-.99,27)):
        x,y=sin(a),-cos(a)
        locks=[]
        for polar, radius in [(.075,.005),(.4,.018),(.9,.031),(1.37,.039)]:
            q=hair.crown(a+.137*(1-polar),polar)
            locks.append([*q,radius])
        phase=.67*i+sin(i*7)
        end=.789+.139*sin(i*2.1)+.063*cos(i*5)
        for t in np.linspace(0,1,15):
            z=lerp(1.856,end,t)
            wave=sin(phase+TAU*2.26*t)
            open_out=smooth((1.82-z)/.62)
            behind=smooth((1.855-z)/.262)
            xx=(.144+.17*open_out+.014*wave)*x
            xx+=.031*sin(phase+TAU*2.61*t)*open_out
            yy=.047+.152*y+behind*(.15+.036*(1-y))+.063*open_out+.029*wave*behind
            r=(.031+.025*open_out)*(.91+.09*sin(phase+10*t))
            locks.append([xx,yy,z,.00044+r*(1-smooth((t-.73)/.27))])
        h.lock(locks,(x*.44,-.38 if y<.35 else y,0),.47)

    for s in (-1,1):
        # Loose ringlets in silhouette. The centre of each coil stays open.
        for j in range(9):
            phase=2.17*j
            width=.010+.0105*(j%3)
            length=1.052+.131*sin(phase*4)
            t=np.linspace(0,1,75)
            a=phase+TAU*(2.31+.11*j)*t
            b=smooth(t/.62)
            wave=smooth(t/.42)
            radius=(.028+.041*b)*(.96+.10*sin(phase))
            x=.128+(.184+.039*cos(j*2.3))*b+radius*cos(a)*wave+.065*sin(pi*t)
            x+=.048*sin(26*t+phase*.4)*smooth((t-.55)/.41)
            y=.065+(.121+.014*j)*smooth(t/.36)+.049*b+.048*sin(a)*wave
            z=1.909-length*t+.034*cos(a+.19)*b
            xyz=np.stack((s*x,y,z),axis=1)
            tangent=hair.unit(np.gradient(xyz,axis=0))
            side=hair.unit(np.cross([0,-1,0],tangent))
            outward=hair.unit(np.cross(tangent,side))
            u=np.linspace(0,TAU,9)
            w=.0004+width*(1-smooth((t-.71)/.29))*smooth(t/.17)
            w*=1-.40*np.maximum(0,cos(a))**4
            cross=side[:,None,:]*cos(u)[None,:,None]+.41*outward[:,None,:]*sin(u)[None,:,None]
            h.surface(xyz[:,None,:]+w[:,None,None]*cross, (1+cos(u))/2)
        for j in range(3):
            h.lock([(s*x,y,z,w) for x,y,z,w in [
                (.096+.009*j,-.039,1.973,.014),
                (.119+.009*j,-.062,1.887,.023),
                (.108+.012*j,-.069,1.81,.019),
                (.106+.009*j,-.069,1.749,.015),
                (.139+.009*j,-.076,1.696-.014*j,.014),
                (.151-.012*j,-.107,1.633-.012*j,.011),
                (.125-.011*j,-.133,1.591-.013*j,.008),
                (.121+.014*j,-.126,1.546-.012*j,.004),
                (.144+.012*j,-.113,1.555-.01*j,.0005)]],
                (s*.35,-1,0),.37)
    for j in range(2):
        h.lock([(.023,0,2.03,.001),(-.032,.012*j,2.051,.003),
                (-.093,-.011,2.024+.009*j,.002),(-.143,.014,1.933,.0004)])
    obj=h.finish(NAME+"Hair",ASSETS/(NAME+"HairColor.png"))
    # Extend height-based colour variation down to the ends of the ringlets.
    for loop,uv in zip(obj.data.loops,obj.data.uv_layers["Atlas"].data):
        uv.uv.y=np.clip((h.vertices[loop.vertex_index][2]-.58)/1.49,.01,.99)
    hair.bind(obj)
    # Let the ends follow the hips in deep bends instead of pivoting with the head.
    group=obj.vertex_groups.new(name="Hips")
    for i,p in enumerate(h.vertices):
        w=.79*smooth((1.24-p[2])/.39)
        if w>0:
            group.add([i],w,"REPLACE")
            obj.vertex_groups["Spine"].add([i],1-w,"REPLACE")


def hairpiece():
    g=Silk()
    p=A([-.11,-.084,1.947])
    bow(g,p+[-.024,.029,-.037],.064,.137,turn=-.66)
    knot(g,p+[.012,-.029,.013],.051,-.425)
    hair.bind(g.save(NAME+"Ribbon",FABRIC))


def shoes():
    pumps(1,NAME,FABRIC,plain=True)
    obj=bpy.data.objects[NAME+"Shoes"]
    g=Silk()
    for s in [-1,1]:
        for sign in (-1,1):
            leg_band(g,s,10,lambda u,t:(sign*lerp(-.94,pi,t),
                     .135+.036*sin(3.1*t-.86)+.012*u,.009),3,26)
        start=len(g.p)
        ankle,ws=leg_ring(s,1.34,.153,.012)
        bow(g,ankle,.033,.046,turn=s*.79)
        g.weights[start:]=[ws]*(len(g.p)-start)
        first=len(g.p)
        p=A([s*.263,-.093,.066])
        bow(g,p,.027,.015)
        g.gem(p-[0,.002,-.006],A([.006,.006,.006]),2)
        side="Left" if s==1 else "Right"
        g.weights[first:]=[{side+"Foot":.78,side+"ToeBase":.22}]*(len(g.p)-first)
    join_extra(obj,g.save("GPTShoeDetails",FABRIC))


if __name__=="__main__":
    for name in ("ForeheadBob","ShionaLongHair"):
        if name in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[name],do_unlink=True)
    gown()
    curls()
    hairpiece()
    shoes()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(Path.cwd()/"ArtSource/AnimeFemale/GPTGirl.blend"),compress=True)
