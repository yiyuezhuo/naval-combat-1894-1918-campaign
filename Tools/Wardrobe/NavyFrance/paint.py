"""Paint the French service tunic from the A-pose, and register its aged face."""
from pathlib import Path
import sys

import cv2
import numpy as np
from PIL import Image
from cap_embroidery import cap_atlas

ROOT = Path(__file__).resolve().parents[3]
WORK = ROOT/'.artifacts/lapeyrere'
WORK.mkdir(parents=True, exist_ok=True)
ART = ROOT/'ArtSource/Wardrobe/NavyFrance/Auguste_Boué_de_Lapeyrère_a_pose.webp'
src = np.asarray(Image.open(ART).convert('RGB'))
scale = src.shape[0]/800

def grid(h,w):
    y,x=np.mgrid[:h,:w]
    return x/(w-1),y/(h-1)

def sample(x,y,image=src):
    x,y=np.broadcast_arrays(x,y)
    return cv2.remap(image,(x*scale).astype('float32'),(y*scale).astype('float32'),
                     cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE).astype(float)

def mix(a,b,t):
    return a+(b-a)*np.clip(t,0,1)[:,:,None]

def wool(u,v):
    return sample(301+20*u,360+57*v)

# Raised buttons have their own geometry. Keep the clean placket on the coat.
mask=np.zeros(src.shape[:2],np.uint8)
for y,x1,x2 in [(174,271,341),(202,271,341),(231,273,341),(262,275,341),(293,277,340),(327,282,339)]:
    for x in (x1,x2):
        cv2.circle(mask,(round(x*scale),round(y*scale)),round(7*scale),255,-1)
clean=cv2.inpaint(src,mask,5,cv2.INPAINT_TELEA)
atlas=np.empty((1024,1024,3))
u,v=grid(768,1024)
y=139+(130+345*v-135)*298/338
x=303+(222*u-111)*.92
width=np.interp(y,[128,143,161,190,250,320,437],[23,44,79,91,87,87,110])
front=mix(sample(x,y,clean),wool(u,v),(abs(x-302)-width+3)/4)
# Preserve the turned-down collar and shirt edge below the beard.
jaw=np.interp(abs(x-303),[0,10,21,31,42],[148,144,137,128,123])
front=mix(front,wool(u,v),(jaw-y+1)/2)
# Gold shoulder slides are fitted pieces.
front=mix(front,wool(u,v),np.clip((abs(x-302)-64)/4,0,1)*np.clip((169-y)/5,0,1))
atlas[:768]=front
u,v=grid(256,512)
sy=163+225*v
sx=np.interp(sy,[163,206,265,340,387],[383,400,437,477,491])
a=(u-.5)*2*np.pi
across=np.sin(a)*np.interp(v,[0,.3,.8,1],[9,17,16,15])
sleeve=sample(sx+across*.90,sy-across*.43)
# Insignia belongs on the outside face only.
sleeve=mix(sleeve,wool(u,v),np.maximum((.23-v)/.16,(-np.cos(a)-.05)*2.5))
sleeve=mix(sleeve,wool(u,v),(v-.973)/.014)
atlas[768:,:512]=sleeve
u,v=grid(256,256)
atlas[768:,512:768]=wool(u,v)
atlas[768:,768:]=sample(275+(u-.5)*10,262+(v-.5)*10)
u,v=grid(128,256)
slide=sample(377.2+8.0*u-1.4*v,154.7+2.9*u+5.1*v)
Image.fromarray(np.uint8(np.clip(np.hstack([atlas,np.tile(slide,(8,1,1))]),0,255))).save(WORK/'ServiceCoat.png')
cap_atlas(WORK)

sys.path.insert(0,str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces
# Landmarks on the forward-facing A-pose (600 x 800 display).
landmarks=[(300,74),(300,78),(300,89),(301,98),(301,105),(301,115),(301,120),(301,139),
           (307,79),(316,78),(326,80),(307,83),(315,84),(323,85),(316,89),
           (308,99),(317,116),(319,129),(329,116),(334,94),(329,79),(322,73)]
w,h=Image.open(ART).size
faces.BEARDS['Lapeyrere']=(61,[24,39,53,51,40],(142,134,119),(139,133,119))
faces.paint('Lapeyrere',ART,(0,0,w*310/h,310),'Senior_U',np.asarray(landmarks)*[240/600,250/800])
