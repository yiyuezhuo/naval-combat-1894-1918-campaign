"""Bake the supplied Scheer reference onto the male service uniform and stock face charts."""
import sys
from pathlib import Path
import cv2
import numpy as np
from PIL import Image
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import distance_transform_edt, gaussian_filter
from pattern import FACE, TUFTS

root = Path(__file__).resolve().parents[3]
out = root / ".artifacts/scheer"
out.mkdir(parents=True, exist_ok=True)
art = np.asarray(Image.open(sys.argv[1]).convert("RGB"))
factor = art.shape[0] / 920

def sample(x, y, source=art):
    return cv2.remap(source, np.asarray(x, np.float32), np.asarray(y, np.float32),
                     cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE).astype(float)

def ref(x, y, source=art):
    return sample(x*factor, y*factor, source)

def grid(h,w):
    y,x=np.mgrid[:h,:w]
    return x/(w-1),y/(h-1)

def save(name, a):
    Image.fromarray(np.uint8(np.clip(a,0,255))).save(out/(name+'.png'))

def wool(u,v):
    return ref(288+6*np.cos(u*6.28)+4*np.sin(v*13),444+29*v)

# Remove the button shading where separate domed brass meshes will sit.
clean = art.copy()
holes=np.zeros(art.shape[:2],np.uint8)
for x in (277,345):
    for y in (258,292,325,358,392,427):
        cv2.circle(holes,(round(x*factor),round(y*factor)),round(8*factor),255,-1)
clean=cv2.inpaint(clean,holes,4,cv2.INPAINT_TELEA)
u,v=grid(768,1024)
x=305+(185+222*u-296)*1.03
y=138+359*v
torso=ref(x,y,clean)
collar=(np.abs(x-305)<33)&(y<192)
skin=collar & (y<162) & (torso[:,:,0]>torso[:,:,2]*1.16)
torso[skin]=[207,201,199]
edge=np.clip((torso.mean(2)-49)/18,0,1)*(~collar)*(y<207)
edge=np.maximum(edge,np.clip((np.abs(x-305)-90)/12,0,1)*np.clip((218-y)/35,0,1))
# Extend wool beyond the open hem and flanks, excluding trouser and backdrop pixels.
limit=np.interp(y,[138,176,219,285,332,395,493,497],[31,87,95,90,88,95,105,105])
edge=np.maximum(edge,np.clip((abs(x-305)-limit+1)/3,0,1))
edge=np.maximum(edge,np.clip((y-493)/3,0,1))
atlas=np.zeros((1024,1024,3))
atlas[:768]=torso*(1-edge[:,:,None])+wool(u,v)*edge[:,:,None]
u,v=grid(256,512)
a=(u-.5)*2*np.pi
cx=397+142*v
cy=187+232*v
width=np.sin(a)*(27-6*v)
sleeve=ref(cx+.85*width,cy-.52*width)
back=ref(cx-2,cy+1)
uncrowned=(v<.65)&(back[:,:,0]>back[:,:,2]*1.24)
back[uncrowned]=wool(u,v)[uncrowned]
mix=np.clip((np.cos(a)+.10)/.47,0,1)[:,:,None]
sleeve=back*(1-mix)+sleeve*mix
mix=np.clip((v-.09)/.27,0,1)[:,:,None]
sleeve=wool(u,v)*(1-mix)+sleeve*mix
cuff=np.clip((v-.970)/.018,0,1)[:,:,None]
atlas[768:,:512]=sleeve*(1-cuff)+np.array([202,201,200])*cuff
atlas[768:,512:768]=wool(*grid(256,256))
u,v=grid(256,256)
atlas[768:,768:]=ref(276.4+(u-.5)*10,257.5+(v-.5)*10)
save('ServiceCoat',atlas)

u,v=grid(512,1024)
a=(u-.5)*2*np.pi
y=12+60*v
x=305+(62-17*v)*np.sin(a)
crown=ref(x,y)
plain=ref(273+3*np.sin(a),26+14*v)
w=np.clip((np.cos(a)-.1)/.65,0,1)*(1-np.clip((21-abs(x-307))/4,0,1))
w*=np.clip((59-y)/5,0,1)*np.clip((y-18)/5,0,1)
w*=1-np.clip((crown.mean(2)-47)/12,0,1)
crown=crown*w[:,:,None]+plain*(1-w[:,:,None])
strap=np.clip((y-53)/2,0,1)[:,:,None]
crown=crown*(1-strap)+np.array([24,23,25])*strap
u,v=grid(256,1024)
peak=ref(305+86*(u-.5),57.3+11.5*v)
top=ref(274+4*np.sin(6.28*u),28+3*v)
u,v=grid(256,512)
top[:,:512]=sample(387+(182+138*u)/2,12+(22+135*v)/2)
save('PeakedCap',np.vstack([crown,peak,top]))

# Separate facial hair pigment from clean skin to keep the Beard slot removable.
uv=np.asarray(FACE)
yy,xx=np.mgrid[:1024,:1024]*640/1024
points=LinearNDInterpolator(uv[:,:2],uv[:,2:])(xx,yy)
valid=np.isfinite(points[:,:,0])
cx,cy=np.moveaxis(np.nan_to_num(points),2,0)
px=412+cx/3
py=110+cy/3
col=sample(px,py)
hair_mask=np.zeros((435,585),np.uint8)
for _,outline in TUFTS:
    cv2.fillPoly(hair_mask,[np.asarray(outline,np.int32)],255)
covered=sample(cx,cy,cv2.dilate(hair_mask,np.ones((7,7),np.uint8)))/255
base=np.asarray(Image.open(root/'Assets/UMA/UMA3/Textures/AlternateFaces/Aged_U.png').convert('RGB'),float)
fade=np.clip(distance_transform_edt(valid)/36,0,1)*np.clip((yy-252)/50,0,1)
for ex in (240,400):
    fade*=np.clip(((xx-ex)/36)**2+((yy-306)/19)**2-.56,0,1)
fade*=1-gaussian_filter(covered,2.0)
pigment=.25*base+.75*col+[28,21,18]+.39*(col-gaussian_filter(col,(9,9,0)))
save('ScheerFace',base+(pigment-base)*fade[:,:,None])
# Directional coarse/fine filaments interrupt the silhouette rather than
# leaving a smooth cut edge around the moustache and the chin tuft.
sd = distance_transform_edt(hair_mask>0)-distance_transform_edt(hair_mask==0)
h,w=hair_mask.shape
v,u=np.mgrid[:h,:w]
flow=np.where(v<289, (u-307)*.71-np.sign(u-307)*(v-245)*.49,
              (u-309)*(1+.0028*(v-356)))
ridges=np.sin(flow*1.73+.35*np.sin(v*.19)) + .55*np.sin(flow*2.57+v*.035)
coverage=np.clip((sd+2.5+2.5*ridges)/9,0,1)
alpha=sample(cx,cy,coverage.astype('float32'))*valid
strokes=sample(cx,cy,ridges.astype('float32'))
gray=col.mean(2,keepdims=True)
pigment=.61*col+.39*gray+(9*strokes)[:,:,None]+np.array([7,8,9])
save('FacialHair',np.dstack([pigment,alpha*255]))
