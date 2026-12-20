"""Valkyrie's side part and loose waves, traced in the front illustration.

The pattern is the original image cropped at (55,115), scaled to 750 px wide.
The fourth knot value is *half* the strand width in that pattern; the third
value is depth in metres, positive behind the head in UMA authoring space.
"""
from pathlib import Path
import numpy as np

SIN, COS, PI = np.sin, np.cos, np.pi
# Face centre, crown and scale of the illustrated pattern on the neutral head.
CX, TOP, SX, SZ = 375., 31., .00195, .00186
# A few broad shapes carry the silhouette. Fine strands belong in the paint.
WAVES = {
    'left_outer': [
        (319,91,.035,6),(312,143,.045,11),(283,191,.069,12),(230,238,.078,9),
        (157,272,.110,8),(97,307,.117,10),(61,360,.136,11),(59,392,.137,9),
        (70,412,.137,6),(84,412,.135,4),(95,400,.132,2),(92,385,.130,.35)],
    'left_inner': [
        (319,97,.065,9),(307,149,.086,16),(282,185,.110,15),(241,229,.141,17),
        (193,276,.174,19),(151,329,.175,16),(127,383,.159,13),
        (123,425,.154,8),(140,450,.143,4),(152,443,.137,.5)],
    'right_outer': [
        (432,99,.035,6),(440,148,.055,10),(471,188,.085,13),(511,227,.106,13),
        (564,261,.120,8),(620,281,.122,7),(657,302,.123,7),
        (674,340,.131,8),(667,378,.137,8),(648,397,.130,6),(627,402,.124,2),(616,392,.116,.4)],
    'right_inner': [
        (431,101,.067,8),(447,158,.098,15),(475,199,.122,15),(516,239,.143,16),
        (552,278,.168,19),(593,324,.173,18),(617,374,.166,13),
        (619,419,.159,8),(605,443,.148,3),(593,440,.140,.4)],
    'left_curl': [
        (311,130,.069,3),(288,167,.086,6),(250,194,.089,6),
        (213,204,.079,6),(182,201,.068,8),(166,185,.051,8),
        (164,161,.041,6),(175,137,.036,3.5),(198,118,.032,2.7),
        (226,112,.031,4.5),(244,115,.034,6),(252,126,.036,5),
        (250,140,.038,3.3),(238,151,.037,.35)],
    'right_wisp': [
        (443,155,.104,3),(465,182,.129,4),(503,206,.156,4),
        (552,225,.180,3.5),(598,253,.188,4),(612,276,.192,2),(615,289,.191,.4)],
    'left_front': [
        (326,114,-.068,4),(330,151,-.080,6.4),(335,183,-.087,6.0),
        (334,214,-.121,5.7),(329,251,-.161,5.2),(329,280,-.177,5.8),
        (335,304,-.171,4.0),(349,325,-.157,.4)],
    'right_front': [
        (427,115,-.067,3.8),(423,148,-.078,6),(419,185,-.089,5.7),
        (423,216,-.120,5.7),(426,249,-.160,6.2),(425,280,-.177,6),
        (419,305,-.171,4),(405,325,-.157,.4)]
}
SIDE = tuple(WAVES)
COLOR_DARK = np.array([72.,46.,42.])
COLOR_MID = np.array([132.,87.,65.])
COLOR_LIGHT = np.array([204.,151.,109.])

def curve(points, subdivisions=5):
    """Interpolating Catmull-Rom spline, including both tapered ends."""
    p=np.array(points,dtype=float);pad=np.vstack([p[0],p,p[-1]])
    t=np.arange(subdivisions)[:,None]/subdivisions
    rows=[]
    for j in range(len(p)-1):
        a,b,c,d=pad[j:j+4]
        rows.extend(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t**3))
    return np.vstack([rows,p[-1]])

def paint(source, target):
    from PIL import Image,ImageDraw
    from scipy.ndimage import map_coordinates, distance_transform_edt, gaussian_filter, binary_erosion
    pic=Image.open(source).convert('RGBA')
    # All floating-point samples are taken from the original art.
    art=np.array(pic,dtype=float)
    def sample(x,y):
        q=[115+y*914/750,55+x*914/750]
        return np.stack([map_coordinates(art[:,:,j],q,order=1,mode='nearest') for j in range(4)],axis=-1)
    def image(rgb):return Image.fromarray(np.uint8(np.clip(rgb,0,255)))
    atlas=Image.new('RGB',(1024,1024))
    # Cropped fringe projection. Extend only hair pigment into the gutter at the
    # hairline, so neither skin nor the gold circlet can get painted on the scalp.
    outline=[(312,111),(313,88),(320,68),(331,52),(345,43),(362,38),(377,36),(395,40),
             (411,47),(423,57),(430,73),(432,96),(430,127),(425,137),(423,115),
             (414,103),(405,87),(392,69),(388,84),(378,102),(363,119),(365,108),
             (350,112),(337,118),(330,126),(324,139),(318,127)]
    def chart(x,y):return (x-302)*511/142,(y-20)*511/130
    m=Image.new('L',(512,512));ImageDraw.Draw(m).polygon([chart(x,y) for x,y in outline],fill=255)
    v,u=np.mgrid[0:512,0:512]/511
    col=sample(302+142*u,20+130*v)[:,:,:3]
    r,g,b=col.transpose(2,0,1)
    mask=binary_erosion(np.asarray(m)>0,iterations=6)
    valid=mask&(r>g+20)&(g>b+4)&(g-b<(r-g)*.87)&(r<207)&(g<150)
    near=distance_transform_edt(~valid,return_distances=False,return_indices=True)
    fringe=col[tuple(near)]
    # Pigment outside the traced part is extended toward the roots, where
    # the scalp remains visible when the crown is removed.
    dist=distance_transform_edt(~valid)
    fade=np.exp(-dist/21)[:,:,None]
    shadow=COLOR_MID-10+np.cos(8*u-2*v)[:,:,None]*5
    fringe=shadow+(fringe-shadow)*fade
    atlas.paste(image(fringe),(0,0))

    # A single continuous painting spans the scalp and back. The highlights
    # cross several locks, with finer strokes bending down each lock.
    t,a=np.mgrid[0:512,0:512]/511
    angle=2*PI*a
    wave=angle+.072*np.sin(6*t+angle)+.075*t*np.sin(2*angle-.4)
    phase=7.0*wave+.52*np.sin(2*wave)+.29*np.sin(4*wave+.55)
    rib=.5+.5*np.cos(phase)
    ends=np.clip((t-.24)/.55,0,1)
    tone=.29+.20*rib+.095*np.cos(3*wave+1.2)+.055*np.cos(phase*2+.4)
    ridge=(.065+.075*ends)*np.cos(phase+.30)**5
    gloss=(.32*np.exp(-((t-.22+.024*np.cos(3*angle))/.080)**2)+
           .22*np.exp(-((t-.64+.09*np.cos(2*angle+.8))/.158)**2))*(.34+.66*rib)
    streak=.047*np.cos(3*phase+t*3)**14*rib
    back=COLOR_DARK+(COLOR_MID-COLOR_DARK)*(tone+ridge)[:,:,None]
    back+=(COLOR_LIGHT-back)*(gloss+streak)[:,:,None]
    # Ink and stepped reflections describe broad planes, including at grazing
    # angles where this project's unlit hair shader has no normal response.
    cusp=np.cos(phase+.32*np.sin(2*PI*t))
    crease=np.clip((-cusp-.73)/.21,0,1)*(.45+.55*np.sin(PI*t))
    tiplight=np.exp(-((t-.48-.13*np.cos(2*wave)-.023*np.sin(phase*2))/.105)**2)
    shine=np.clip((tiplight-.48)/.18,0,1)*(.18+.82*rib)
    back+=shine[:,:,None]*np.array([36,30,21])-crease[:,:,None]*np.array([18,14,12])
    back+=(.04*np.sin(phase*3+t*13)*rib)[:,:,None]*COLOR_LIGHT
    atlas.paste(image(back),(0,512))
    # Unwrap the visible pigment down each individual lock. Fall back smoothly
    # to the strand swatch where an illustrated clasp, sleeve or feather lies in front.
    vv,uu=np.mgrid[0:1024,0:64]/np.array([1023,63])[:,None,None]
    for j,name in enumerate(SIDE):
        path=curve(WAVES[name]);d=np.gradient(path[:,:2],axis=0)
        d=d/np.maximum(np.linalg.norm(d,axis=1)[:,None],1e-8)
        indices=np.arange(len(path));f=vv*(len(path)-1)
        def at(values):return np.interp(f,indices,values)
        width=at(path[:,3]);off=(2*uu-1)*width
        pixels=sample(at(path[:,0])+off*at(d[:,1]),at(path[:,1])-off*at(d[:,0]))
        r,g,b,alpha=pixels.transpose(2,0,1)
        ok=(alpha>246)&(r>g+18)&(g>b+4)&(g-b<(r-g)*.85)&(r<215)&(g<151)
        rib=np.sin(PI*uu)**.78
        # A lock crossing gold trim or a feather in the view keeps its own
        # longitudinal pigment. Borrow only low-frequency light from the art.
        base=COLOR_DARK+(COLOR_MID-COLOR_DARK)*(.26+.74*rib)[:,:,None]
        streak=(.23+.26*np.exp(-((vv-.48+.12*uu)/.16)**2))*(rib**1.4)
        if 'front' in name:streak*=.77
        base+=(COLOR_LIGHT-base)*streak[:,:,None]
        signal=np.where(ok,r-130,0)
        numerator=gaussian_filter(signal,(30,6))
        denominator=gaussian_filter(ok.astype(float),(30,6))
        light=np.clip(numerator/np.maximum(.15,denominator),-28,38)
        rgb=base+light[:,:,None]*np.array([.69,.56,.45])
        plane=uu+.06*np.sin(vv*7+j)
        bevel=np.interp(plane,[0,.09,.23,.46,.68,.86,1],[-12,-5,9,16,5,-7,-16])
        ray=vv+.13*uu+.015*np.sin(uu*27+j)
        bands=np.exp(-((ray-.31-.045*(j%4))/.085)**2)+.8*np.exp(-((ray-.81+.025*(j%3))/.125)**2)
        shine=np.clip((bands-.54)/.22,0,1)*(.25+.75*rib)
        groove=np.exp(-((plane-.68-.10*np.sin(5*vv+j))/.029)**2)*np.sin(PI*vv)**.5
        rgb+=bevel[:,:,None]+shine[:,:,None]*np.array([37,31,23])-groove[:,:,None]*np.array([22,17,14])
        rgb-=((abs(2*uu-1)**7)*15)[:,:,None]
        atlas.paste(image(rgb),(512+64*j,0))
    atlas.save(target)

def build(texture):
    import build_hairstyles as hair
    h=hair.Hair()
    def grid(p,uv):
        rows,cols=p.shape[:2]
        start=len(h.vertices)
        h.vertices.extend(p.reshape(-1,3));h.uv.extend(np.asarray(uv).reshape(-1,2))
        for row in range(rows-1):
            for col in range(cols-1):
                i=start+row*cols+col
                h.faces.extend([(i,i+cols,i+cols+1),(i,i+cols+1,i+1)])
    def rear_uv(a,t):
        return (.002+.496*(a+PI)/(2*PI),.498-.496*t)
    def front_uv(x,z):
        px=x/SX+CX
        py=(2.035-z)/SZ+TOP
        return (np.clip((px-302)/142,.003,.997)*.5,1-.5*np.clip((py-20)/130,.003,.997))
    def ease(x):
        k=np.clip(x,0,1)
        return k*k*(3-2*k)
    # The crown and nape are the same continuous surface. Front sectors end at
    # the natural hairline; temple sectors gradually carry that surface down
    # behind the ears. The shoulder envelope takes the fall over the mantle.
    def sheet(a,t,inner):
        sn,cs=SIN(a),-COS(a)
        fall=ease((abs(a)-1.16)/.59)
        polar=np.interp(a,[-PI,-1.69,-1.38,-1.04,-.64,-.34,0,.28,.53,.85,1.15,1.40,1.69,PI],
                        [1.66,1.66,1.80,1.53,1.26,1.13,1.02,.76,1.00,1.26,1.53,1.80,1.66,1.66])
        root=hair.crown(a,polar)
        if t<=.30:
            p=hair.crown(a,polar*t/.30)
            p[0]*=1.012;p[2]+=.002
            return p
        k=(t-.30)/.70
        phase=7*a+.52*SIN(2*a)+.29*SIN(4*a+.55)
        lobes=.5+.5*COS(phase)
        end=1.410+.038*abs(sn)**2+.037*SIN(3*a+.4)-.116*lobes**1.55
        z=root[2]+.002-k*fall*(root[2]-end)
        zz=[1.28,1.38,1.46,1.53,1.60,1.68,1.77,1.86,1.95]
        rx=np.interp(z,zz,[.235,.285,.303,.269,.222,.178,.143,.135,.126])
        middle=np.interp(z,zz,[.615,.608,.564,.460,.295,.216,.202,.193,.179])
        side=np.interp(z,zz,[.215,.211,.187,.134,.092,.063,.048,.043,.040])
        sag=.017*k*COS(phase+.55*SIN(PI*k))
        outer=np.array([(rx+sag)*sn+.014*k*SIN(5*k+a),
                        side+(middle-side+sag)*cs,z])
        blend=ease(k/.18)*fall
        p=root.copy();p[0]*=1.012;p[2]=z;p[:2]=(1-blend)*p[:2]+blend*outer[:2]
        if inner:p[1]-=.049*ease(k/.20)*(1-ease((k-.86)/.14))*fall
        return p
    for inner in (False,True):
        for j in range(24):
            pts=[];tex=[]
            far=max(abs(-PI+j*2*PI/24),abs(-PI+(j+1)*2*PI/24))
            if inner and far<=1.16:continue
            crown_rows=np.linspace(.0001,.30,12)
            lengths=np.linspace(.30,1,23)
            rows=lengths if inner else (np.r_[crown_rows,lengths[1:]] if far>1.16 else crown_rows)
            for t in rows:
                row=[];uv=[]
                for u in np.linspace(0,1,5):
                    a=-PI+(j+u)*2*PI/24;p=sheet(a,t,inner)
                    row.append(p);uv.append(rear_uv(a,t))
                pts.append(row);tex.append(uv)
            grid(np.array(pts),tex)
    # The actual asymmetrical hairline in the illustration. Two curved masses
    # converge at the high off-centre part; the extended tip remains over one brow.
    borders=[[(311,116),(317,131),(324,139),(327,124),(335,120),(347,114),(358,105),
              (367,94),(363,110),(360,120),(370,112),(380,97),(387,80),(392,66)],
             [(392,66),(400,78),(409,91),(418,105),(423,118),(426,134),(431,121),(434,107)]]
    for edge in borders:
        bottom=curve(edge,3)
        pts=[];tex=[]
        for t in np.linspace(0,1,29):
            row=[];uv=[]
            for px,py in bottom:
                # The part curves over the skull. Underlapping the two roots
                # hides the scalp seam without filling the triangular opening.
                x=(px-CX)*SX
                z_end=2.035-(py-TOP)*SZ
                root_x=.024+.58*(x-.024)
                x= (1-t)*root_x+t*x-.008*SIN(PI*t)*(1 if px<392 else -1)
                root_z=1.886+.154*np.sqrt(max(.02,1-(root_x/.142)**2))-.002
                z=root_z*(1-t)+z_end*t
                depth=np.sqrt(max(.04,1-(x/.146)**2-((z-1.886)/.158)**2))
                y=.041-.156*depth-.005-.003*SIN(PI*t)
                row.append((x,y,z))
                uv.append(front_uv(x,z))
            pts.append(row);tex.append(uv)
        grid(np.array(pts),tex)

    # The lifted waves use their own trajectories and do not share a single
    # outward bow. Start every root inside the continuous scalp or underlayer.
    for col,name in enumerate(SIDE):
        pts=curve(WAVES[name],5);px,py,y,r=pts.T
        span=np.clip((abs(px-CX)-64)/178,0,1)
        x=(px-CX)*SX*(1-.15*span)
        z=2.035-(py-TOP)*SZ
        centers=np.column_stack([x,y,z])
        tangent=hair.unit(np.gradient(centers,axis=0))
        side=hair.unit(np.cross(np.array([0,-1.,0]),tangent))
        normal=hair.unit(np.cross(tangent,side))
        rr=np.maximum(r*.00195,.00035)
        theta=np.linspace(0,2*PI,11)
        tube=centers[:,None,:]+rr[:,None,None]*(side[:,None,:]*COS(theta)[None,:,None]+
             .23*normal[:,None,:]*SIN(theta)[None,:,None])
        us=(512+64*col+2+60*(1+COS(theta))*.5)/1024
        t=np.linspace(.003,.997,len(pts))
        uv=[[(u,1-v) for u in us] for v in t]
        grid(tube,uv)
    def strand(knots,normal,swatch,thickness=.25):
        path=curve(knots,4);centers=path[:,:3];rr=np.maximum(path[:,3],.00035)
        tangent=hair.unit(np.gradient(centers,axis=0))
        across=hair.unit(np.cross(normal,tangent));out=hair.unit(np.cross(tangent,across))
        angle=np.linspace(0,2*PI,9)
        tube=centers[:,None,:]+rr[:,None,None]*(across[:,None,:]*COS(angle)[None,:,None]+
              thickness*out[:,None,:]*SIN(angle)[None,:,None])
        u=(512+64*swatch+2+60*(1+COS(angle))*.5)/1024
        grid(tube,[[(x,1-t) for x in u] for t in np.linspace(.003,.997,len(path))])
    for side in [-1,1]:
        # Taper a flat side section over each temple. Its root runs underneath
        # the diadem and its tip blends into the swept length behind the ear.
        pts=[]
        for a,phi,w in [(.62,.49,.006),(.92,.77,.018),(1.13,1.06,.022),
                        (1.19,1.40,.024),(1.18,1.64,.022),(1.20,1.85,.019)]:
            q=hair.crown(side*a,phi)
            q+=np.array([side*.008,-.005,.002]);pts.append([*q,w])
        pts.extend([[side*.132,-.008,1.815,.017],[side*.144,.015,1.775,.011],[side*.162,.033,1.740,.0004]])
        strand(pts,(side*.70,-.70,.08),6 if side<0 else 7)
        # A quieter broad layer lies between the floating outer locks and
        # the continuous nape, with a separate thinner flyaway at the end.
        strand([(side*.110,.060,1.967,.011),(side*.132,.075,1.893,.021),
                (side*.151,.105,1.802,.029),(side*.197,.118,1.715,.035),
                (side*.277,.135,1.621,.038),(side*.344,.150,1.548,.035),
                (side*.392,.161,1.468,.026),(side*.395,.170,1.379,.015),
                (side*.367,.173,1.316,.006),(side*.353,.169,1.301,.0005)],
               (side*.24,-1,.05),1 if side<0 else 3)
    # Subordinate overlapping sections give the rear a layered taper. Their
    # upper edges bury in the sheet and the lower tips turn out independently.
    for j,a in enumerate([1.90,2.30,2.76,3.16,3.62,4.02,4.40]):
        aa=(a+PI)%(2*PI)-PI
        radial=np.array([SIN(aa),-COS(aa),0]);pts=[]
        for t in np.linspace(.16,1,14):
            shift=.10*SIN(PI*t*1.6+j*.62)*t
            ang=(aa+shift+PI)%(2*PI)-PI
            p=sheet(ang,t,False)
            lift=np.interp(t,[.16,.34,.55,.84,1],[-.005,.003,.016,.018,.015])
            p+=radial*lift
            p[2]-=np.interp(t,[.16,.70,1],[0,.004,.060+.018*SIN(2*j)])
            w=np.interp(t,[.16,.38,.64,.83,1],[.004,.021,.041,.033,.0005])
            pts.append([*p,w])
        strand(pts,radial,(1,3,0,2)[j%4],.28)
    obj=h.finish('WingedValkyrieHair',texture)
    hair.bind(obj)
    return obj
