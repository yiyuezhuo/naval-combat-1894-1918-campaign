"""Paint the two costumes' shared fabric atlas using the original illustrations."""
from portrait_atlas import paint_face
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
N = 512
sakura, violet = [Image.open(p).convert('RGB') for p in sys.argv[1:3]]
atlas = Image.new('RGB', (4*N,4*N))
rng = np.random.default_rng(28)
y,x = np.mgrid[:N,:N]/(N-1)

def panel(im, rows):
    # Each row is an interior span of fabric in the 567 x 850 composition guide.
    # Sample from the full-resolution illustration, following the cut of the piece.
    rows = np.array(rows)
    sy = rows[0,0]+y*(rows[-1,0]-rows[0,0])
    left = np.interp(sy,rows[:,0],rows[:,1])
    right = np.interp(sy,rows[:,0],rows[:,2])
    src = np.asarray(im)
    return Image.fromarray(src[np.rint(sy*im.height/850).astype(int),
                               np.rint((left+(right-left)*x)*im.width/567).astype(int)])

def cloth(rgb, strength=1, fancy=False):
    noise = rng.normal(0,.8,x.shape) + .7*np.sin(y*N*2.2)+.45*np.cos(x*N*1.7)
    change = strength*(4*np.cos(x*2*np.pi)+2.5*np.sin(y*5)+noise)
    if fancy:
        a=x*12*np.pi;b=y*12*np.pi
        change+=1.8*np.cos(a+.9*np.sin(b))*np.cos(b)+1.2*np.sin(2*a-2*b)
    return Image.fromarray(np.uint8(np.clip(np.array(rgb)+change[:,:,None],0,255)))

def lace(rgb,light):
    im=cloth(rgb,.7)
    draw=ImageDraw.Draw(im)
    for i in range(-1,19):
        cx=i*N/16
        draw.arc((cx-17,110,cx+17,437),0,180,fill=light,width=5)
        for j in range(6):
            angle=j*np.pi/5
            px=cx+14*np.cos(angle);py=279+154*np.sin(angle)
            draw.ellipse((px-1.7,py-5,px+1.7,py+5),fill=light)
    for h in (66,87,126):draw.line((0,h,N,h),fill=light,width=3)
    return im

# A continuous rectangle taken from the printed face of the original sleeve.
floral=panel(sakura,[(212,377,379),(251,355,391),(286,357,419),(326,362,444),
                     (350,365,445),(379,371,427),(414,378,413),(460,388,424),(493,401,425)])
brocade=panel(violet,[(468,187,381),(509,151,406),(557,138,424),(600,124,435)])
hakama=panel(sakura,[(432,194,363),(480,184,375),(600,162,398),(714,145,410)])
swag=panel(violet,[(339,212,241),(362,196,238),(391,183,230),(422,167,213),(440,163,186)])
def petal(rgb):
    veins=np.cos((x-.5)*(13-5*y))*.5+.5
    height=np.sin(y*np.pi*.89)*(.62+.38*veins)*(1-(x-.5)**2)
    return Image.fromarray(np.uint8(np.clip(np.array(rgb)[None,None,:]*(.71+.33*height[...,None])+14*y[...,None],0,255)))

leather=cloth((73,51,53),1.3)
leather.paste(cloth((48,35,39)),(int(.69*N),0))
leather.paste(cloth((116,86,78),1.4),(int(.84*N),0))
tiles=[floral,cloth((247,224,209)),cloth((206,163,104)),cloth((104,49,62)),
       hakama,cloth((110,57,79),1.6),brocade,
       swag,lace((229,208,190),(255,240,219)),lace((141,117,136),(199,166,169)),
       cloth((111,54,75),1.4),cloth((245,225,202)),petal((244,221,209)),cloth((91,72,96)),
       petal((175,66,89)),leather]
for i,tile in enumerate(tiles):atlas.paste(tile,(i%4*N,i//4*N))
atlas.save(ROOT/'Assets/AnimeFemale/PeriodFabric.png')

def paint_sakura_hair():
    out=ROOT/'Assets/AnimeFemale'
    hair=Image.new('RGB',(1024,512))
    hair.paste(Image.open(out/'PeriodChestnutColor.png'),(0,0))
    # Follow four strands from crown to tip in the drawing. The narrow ends of
    # each sampling strip stay on the hair where skin is visible on either side.
    strips=[
        [(28,490,508),(54,482,508),(83,483,518),(112,485,521),(142,495,522),(163,510,518)],
        [(30,480,488),(54,463,481),(79,449,470),(107,445,456),(131,440,447),(154,435,437)],
        [(32,518,526),(53,524,541),(81,534,551),(112,543,557),(137,550,565),(154,558,564)],
        [(42,462,476),(75,434,448),(111,422,436),(153,424,433),(180,432,437),(201,443,445)]]
    yy,xx=np.mgrid[0:512,0:128]
    source=np.asarray(sakura)
    for i,rows in enumerate(strips):
        rows=np.array(rows);sy=np.interp(yy[:,0],[0,511],rows[[0,-1],0])
        left=np.interp(sy,rows[:,0],rows[:,1])[:,None]
        right=np.interp(sy,rows[:,0],rows[:,2])[:,None]
        swatch=source[np.rint(sy[:,None]).astype(int),np.rint(left+(right-left)*xx/127).astype(int)]
        # Fade painted strokes into the neighbouring plain locks at the part.
        # Sideburns sit in shade and have a weaker reflection than the fringe.
        relief=(.55+.45*np.sin(np.pi*xx/127))*(.40+.60*np.clip(yy/100,0,1))
        amount=relief*(.48 if i==3 else .85)
        strand=np.array([64,46,54])+12*np.sin(np.pi*xx/127)[...,None]
        swatch=np.uint8(strand+(swatch-strand)*amount[...,None])
        hair.paste(Image.fromarray(swatch),(512+128*i,0))
    hair.save(out/'SakuraChestnutColor.png')

paint_sakura_hair()

paint_face('Sakura',sakura,[(438,178),(442,174),(449,164),(458,158),(467,156),(477,157),
           (483,160),(489,167),(483,165),(484,173),(483,183),(478,190),(466,192),(454,187),(446,183)],
           (469,174),(13,18))
paint_face('Cameo',violet,[(450,172),(454,169),(457,164),(463,160),(470,158),(480,159),
           (489,163),(494,170),(490,168),(490,176),(488,183),(480,188),(471,189),(461,184),(455,177)],
           (476,174),(12,15))
