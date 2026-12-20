"""Bake Haus's uniform from the two supplied references onto the male naval block."""
from pathlib import Path
import sys
import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT/'ArtSource/Wardrobe/NavyAustria'
WORK = ROOT/'.artifacts/haus'
WORK.mkdir(parents=True, exist_ok=True)
portrait = SOURCE/'Anton Haus.png'
photo = np.asarray(Image.open(portrait).convert('L'))
cap = np.asarray(Image.open(SOURCE/'Peaked cap.png').convert('RGB'))

def grid(h,w):
    v,u=np.mgrid[:h,:w]
    return u/(w-1),v/(h-1)

def sample(img,x,y):
    x,y=np.broadcast_arrays(x,y)
    return cv2.remap(img,x.astype('float32'),y.astype('float32'),cv2.INTER_LINEAR,
                     borderMode=cv2.BORDER_REPLICATE).astype(float)

def blend(a,b,t):
    return a+(b-a)*np.clip(t,0,1)[...,None]

def save(name,img):
    Image.fromarray(np.uint8(np.clip(img,0,255))).save(WORK/(name+'.png'))

def wool(u,v):
    # Unobstructed cloth on the photograph's left hanging panel.
    level=sample(photo,56+40*u,421+155*v)
    return np.array([32,32,36])+(level-54)[...,None]*.38

atlas=np.empty((1024,1024,3))
u,v=grid(768,1024)
chart=130+345*v
dx=(u-.5)*222
front=wool(u,v)
y=np.interp(chart,[130,141,151,166,186,226,475],[158,170,181,194,211,245,474])
x=np.interp(y,[160,182,204,245],[177,180,185,184])+dx*.74
# Transfer the lapel lighting without the grain of the small print.
outline=[(148,165),(153,172),(161,179),(174,185),(181,188),(192,182),(201,174),
         (206,180),(230,200),(238,216),(215,219),(220,226),(187,250),
         (161,222),(138,206),(133,197)]
mask=np.zeros_like(photo)
cv2.fillPoly(mask,[np.int32(outline)],255)
value=sample(cv2.GaussianBlur(photo,(0,0),1.2),x,y)
lapel=np.array([27,27,31])+np.clip(value-43,-16,30)[...,None]*.33
front=blend(front,lapel,sample(mask,x,y)/255)
# Reconstruct the folded white collar and short dark tie in the UV plane.
# The source collar is barely fifty pixels across including both points.
shirt=np.zeros((384,480,4),np.uint8)
def panel(points,colour):
    pts=np.int32([((x+60)*4,(y-125)*4) for x,y in points])
    cv2.fillPoly(shirt,[pts],(*colour,255),cv2.LINE_AA)
panel([(-36,134),(-23,125),(25,125),(36,134),(24,159),(0,202),(-24,159)],(192,188,181))
panel([(-30,128),(27,128),(22,155),(0,199),(-22,155)],(221,220,216))
panel([(-10,156),(0,151),(10,156),(6,166),(11,178),(0,197),(-11,178),(-6,166)],(29,29,34))
panel([(-33,125),(-21,125),(0,154),(-13,169),(-29,150)],(228,227,222))
panel([(20,125),(34,125),(31,149),(14,169),(0,154)],(236,234,230))
collar=sample(shirt,(dx+60)*4,(chart-125)*4)
front=blend(front,collar[:,:,:3],collar[:,:,3]/255)
# Dark edge of the double-breasted fly below the lapel.
seam=29-9*np.clip((chart-225)/156,0,1)
edge=np.exp(-((dx-seam)/1.05)**2)*np.clip((chart-221)/7,0,1)
atlas[:768]=blend(front,front*.62,edge)
u,v=grid(256,512)
sleeve=wool(u,v)
sleeve=blend(sleeve,np.array([190,183,165]),np.clip((v-.975)*180,0,1))
atlas[768:,:512]=sleeve
u,v=grid(256,256)
atlas[768:,512:768]=wool(u,v)
# Gilt button relief, sampled from the clearer of the two lower rows.
button=sample(photo,218.4+(u-.5)*8.3,331.5+(v-.5)*9.4)
atlas[768:,768:]=np.array([101,83,57])+np.clip((button-55)/115,0,1)[...,None]*[118,109,90]
save('ServiceCoat',atlas)

u,v=grid(512,512)
fold=np.cos(u*np.pi*18+.5*np.sin(v*np.pi)) * (1.6+2*v)
cape=wool(u,v)+fold[...,None]
edge=np.minimum(u,1-u)
cape=blend(cape,cape*.64,.8*np.exp(-((edge-.006)/.0028)**2)+.65*np.exp(-((v-.986)/.004)**2))
save('BoatCloak',cape)

u,v=grid(512,2048)
crown=np.array([24,25,26])+sample(cap,110+45*u,106+16*v).mean(axis=2)[...,None]*.15
# Continue the side band's clean cloth, narrow gilt band and braided cord
# around the cap. The sample stops before the central badge.
t=(u*18)%2
repeat=1-abs(t-1)
band=sample(cap,114+43*repeat,153+(v-.43)*145)
crown=blend(crown,band,np.clip((v-.42)*85,0,1))
# Register the gold embroidery on the curved band using the actual front photograph.
sx=204+(u-.5)*805
sy=108+(v-.19)*158
badge=sample(cap,sx,sy)
outline=[(198,109),(206,106),(211,114),(222,116),(224,127),(217,135),
         (230,133),(238,147),(239,170),(229,179),(210,187),(193,184),
         (173,177),(169,159),(177,137),(186,130),(184,122),(187,116),(195,115)]
mask=np.zeros(cap.shape[:2],np.uint8)
cv2.fillPoly(mask,[np.int32(outline)],255)
# Neutralise the photo background between embroidered branches.
warmth=badge[:,:,0]-badge[:,:,2]
embroidery=np.clip((warmth-3)/16,0,1)*sample(mask,sx,sy)/255
crown=blend(crown,np.clip(badge*1.24+[8,5,0],0,255),embroidery)
cord=sample(cap,123+35*repeat,201+(v-.704)*158)
crown=blend(crown,cord,np.clip((v-.701)*180,0,1)*np.clip((.782-v)*210,0,1))
u,v=grid(256,2048)
peak=np.array([17,19,21])+sample(cap,157+90*u,219+19*v).mean(axis=2)[...,None]*.34
save('PeakedCap',np.vstack([crown,peak,peak*.69]))

sys.path.insert(0,str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces
# Actual pixel landmarks on the better-lit half of the seated eye and cheek.
points=np.array([(183,111),(184,119),(184,128),(186,137),(186,144),(185,153),
                 (185,158),(181,179),(178,119),(170,118),(160,119),(177,123),
                 (170,122),(162,123),(169,127),(179,139),(171,154),(162,168),
                 (154,154),(151,132),(155,116),(168,111)])
h,w=photo.shape
faces.BEARDS['Haus']=(66,[19,37,50,47,32],(132,125,114),(126,120,109))
faces.paint('Haus',portrait,(0,0,w*310/h,310),'Senior_U',points*[240/w,250/h])
