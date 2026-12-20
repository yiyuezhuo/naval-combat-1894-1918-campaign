"""Sample coat panels, cuff lace and the crowned anchor from the supplied reference."""
from pathlib import Path
import sys
import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
ART = ROOT/'ArtSource/Wardrobe/NavySpain/Pascual Cervera y Topete.webp'
WORK = ROOT/'.artifacts/cervera'
WORK.mkdir(parents=True, exist_ok=True)
src = np.asarray(Image.open(ART).convert('RGB'))
scale = src.shape[0]/760

def grid(h,w):
    y,x = np.mgrid[:h,:w]
    return x/(w-1), y/(h-1)

def sample(x,y,image=src):
    x,y=np.broadcast_arrays(x,y)
    return cv2.remap(image,(x*scale).astype('float32'),(y*scale).astype('float32'),
                     cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE).astype(float)

def mix(a,b,t):
    return a+(b-a)*np.clip(t,0,1)[:,:,None]

def save(name,arr):
    Image.fromarray(np.uint8(np.clip(arr,0,255))).save(WORK/(name+'.png'))

def wool(u,v):
    return sample(239+17*u,285+90*v)

mask=np.zeros(src.shape[:2],np.uint8)
for y,x1,x2 in [(158,224,277),(179,225,278),(201,226,278),(224,228,277),(248,228,277),
                 (271,229,277),(295,229,277),(318,230,277),(341,230,277)]:
    for x in (x1,x2):
        cv2.circle(mask,(round(x*scale),round(y*scale)),round(6.5*scale),255,-1)
clean=cv2.inpaint(src,mask,round(3*scale),cv2.INPAINT_TELEA)
u,v=grid(768,1024)
y=128+(130+345*v-135)*272/338
x=249+(222*u-111)*.83
width=np.interp(y,[120,134,152,177,221,275,400],[21,32,69,78,76,70,91])
front=mix(sample(x,y,clean),wool(u,v),(abs(x-249)-width+2)/4)
# The beard above the high collar belongs to the face layer.
collar=np.interp(abs(x-249),[0,5,18,28,35],[139,136,130,123,121])
front=mix(front,wool(u,v),(collar-y+1)/2)
atlas=np.empty((1024,1024,3))
atlas[:768]=front
u,v=grid(256,512)
sy=151+191*v
sx=np.interp(sy,[151,189,265,293,316,342],[325,343,398,417,431,443])
a=(u-.5)*2*np.pi
across=np.sin(a)*np.interp(v,[0,.3,.8,1],[11,17,18,15])
sleeve=sample(sx+across*.86,sy-across*.50)
sleeve=mix(sleeve,wool(u,v),(.18-v)/.13)
sleeve=mix(sleeve,np.array([234,230,227]),(v-.971)*90)
atlas[768:,:512]=sleeve
u,v=grid(256,256)
atlas[768:,512:768]=wool(u,v)
atlas[768:,768:]=sample(228+(u-.5)*9.5,224+(v-.5)*9.5)
u,v=grid(128,256)
board=sample(289+38*u-1.2*v,133+13.8*u+4.4*v)
save('ServiceCoat',np.hstack([atlas,np.tile(board,(8,1,1))]))

u,v=grid(512,1024)
a=(u-.5)*2*np.pi
fy=7+55*v
fx=250+np.sin(a)*42
# Continue the rear band without mirroring a second badge onto the cap.
rear=wool(u,v)*.78
for lo,hi in ((.48,.535),(.655,.693),(.72,.752)):
    rear=mix(rear,sample(221+4*np.sin(a),39+.5*np.sin(3*a)),
             np.clip((v-lo)*150,0,1)*np.clip((hi-v)*150,0,1))
front=sample(fx,fy+4*np.sin(a)**2)
front=mix(front,wool(u,v)*.78,(10+12*np.sin(a)**2-fy)/2)
crown=mix(rear,front,(np.cos(a)-.26)*3.8)
u,v=grid(256,1024)
peak=sample(249+(u-.5)*55,48.1+1.6*v+1.6*(2*u-1)**2)
under=wool(u,v)*.8
save('PeakedCap',np.vstack([crown,peak,under]))

sys.path.insert(0,str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces
points=np.array([(202,13),(202,72),(198,120),(200,155),(200,179),(200,215),(200,234),(200,319),
                 (223,71),(253,65),(283,75),(227,97),(254,96),(282,106),(252,121),
                 (228,160),(252,217),(262,271),(295,223),(313,129),(306,70),(272,20)])
w,h=Image.open(ART).size
points=(points/[340,360]*[84,89]+[202,51])*scale*[240/w,250/h]
faces.BEARDS['Cervera']=(61,[25,40,53,55,45],(145,138,127),(163,157,147))
faces.paint('Cervera',ART,(0,0,w*310/h,310),'Senior_U',points)
# Preserve his glabellar creases and under-eye folds while retaining the neutral
# skin at the eye openings, hairline and facial-hair boundaries.
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import gaussian_filter, distance_transform_edt
folder=faces.OUTPUT/'Cervera'
face_path=folder/'CerveraFace.png'
base=np.asarray(Image.open(face_path),dtype=float)
yy,xx=np.mgrid[:base.shape[0],:base.shape[1]]*(640/base.shape[0])
coords=LinearNDInterpolator(faces.CHART,points*[w/240,h/250])(320+abs(xx-320),yy)
valid=np.isfinite(coords[:,:,0])
px,py=np.moveaxis(np.nan_to_num(coords).astype('float32'),2,0)
lum=cv2.cvtColor(src,cv2.COLOR_RGB2GRAY).astype('float32')
contrast=gaussian_filter(lum,.7)-gaussian_filter(lum,10)
relief=cv2.remap(contrast,px,py,cv2.INTER_LINEAR)
crease=np.exp(-((xx-320)/45)**2-((yy-257)/55)**2)
cheek=np.exp(-((abs(xx-320)-85)/33)**2-((yy-352)/22)**2)
strength=(.95*crease+.65*cheek)*np.clip(distance_transform_edt(valid)/18,0,1)
Image.fromarray(np.uint8(np.clip(base+(strength*relief)[:,:,None],0,255))).save(face_path)
