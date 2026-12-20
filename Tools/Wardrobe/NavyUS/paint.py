"""Bake the summer uniform and register each officer's portrait to the male head UVs."""
from pathlib import Path
import sys
import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
ART = ROOT / 'ArtSource/Wardrobe/NavyUS/George Dewey.webp'
WORK = ROOT / '.artifacts/dewey'
WORK.mkdir(parents=True, exist_ok=True)
src = np.asarray(Image.open(ART).convert('RGB'),dtype=np.float32)
scale = src.shape[1]/550

def grid(h,w):
    y,x = np.mgrid[:h,:w]
    return x/(w-1),y/(h-1)

def sample(x,y,image=src):
    x,y=np.broadcast_arrays(x,y)
    return cv2.remap(image,(x*scale).astype('float32'),(y*scale).astype('float32'),cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)

def save(name,pixels):
    Image.fromarray(np.uint8(np.clip(pixels,0,255))).save(WORK/(name+'.png'))

def fabric(u,v):
    return sample(223+20*u,219+43*v)

def mix(a,b,t):
    return a+(b-a)*np.clip(t,0,1)[:,:,None]

# Remove photographic buttons before projecting the front onto the fitted tunic.
mask=np.zeros(src.shape[:2],np.uint8)
for x,y in [(275,148),(276,180),(277,215),(278,251),(280,290),(282,327)]:
    cv2.circle(mask,(round(x*scale),round(y*scale)),round(5.3*scale),255,-1)
clean=cv2.inpaint(src.astype('uint8'),mask,5,cv2.INPAINT_TELEA).astype('float32')
u,v=grid(768,1024)
y=121+(130+345*v-135)*281/338
# Keep the front placket on the line of the buttons at every height.
center=np.interp(y,[119,148,327,402],[274,275,282,277])
x=center+(222*u-111)*.77
width=np.interp(y,[116,128,143,158,205,291,402],[22,28,43,65,67,67,77])
front=mix(sample(x,y,clean),fabric(u,v),(abs(x-274)-width+4)/5)
front=mix(front,fabric(u,v),(120-y)/3)
u,v=grid(256,512)
a=(u-.5)*2*np.pi
sy=153+216*v
sx=np.interp(sy,[153,185,247,345,369],[351,356,371,392,392])
rad=np.interp(v,[0,.3,.88,1],[12,15,14,13])
sleeve=sample(sx+np.sin(a)*rad,sy-2*np.cos(a))
sleeve=mix(sleeve,fabric(u,v),np.clip((.18-v)/.16,0,1))
# Keep the narrow dark sleeve stripe continuous around the cuff.
band=np.clip((v-.874)*180,0,1)*np.clip((.899-v)*180,0,1)
sleeve=mix(sleeve,fabric(u,v),np.clip((v-.84)/.025,0,1))
sleeve=mix(sleeve,sample(390+u*8,344.5+v*.5),band)
atlas=np.empty((1024,1024,3))
atlas[:768]=front
atlas[768:,:512]=sleeve
u,v=grid(256,256)
atlas[768:,512:768]=fabric(u,v)
atlas[768:,768:]=sample(276+(u-.5)*8,180+(v-.5)*8)
# Black and gold star shoulder board chart, also used for its piping.
u,v=grid(128,256)
board=sample(310+39*u-2*v,129.4+14.9*u+7*v)
trim=np.tile(board,(8,1,1))
save('ServiceCoat',np.hstack([atlas,trim]))
u,v=grid(512,1024)
angle=(u-.5)*2*np.pi
# Project the eagle onto the crown; preserve the white top at every angle.
fy=7+51*v
fx=275+np.sin(angle)*37
plain=sample(254+4*np.sin(angle),np.minimum(23,13+10*v))
black=sample(250+4*np.sin(angle),34+v)
crown=mix(plain,black,(v-.47)*45)
gold=sample(275+4*np.sin(angle),35.6+.9*np.sin(angle)**2)
crown=mix(crown,gold,np.clip((v-.587)*110,0,1)*np.clip((.665-v)*110,0,1))
outline=np.array([(154,66),(166,61),(180,56),(196,52),(214,52),(231,56),
                  (244,62),(257,66),(257,74),(249,86),(241,101),(241,120),
                  (229,130),(213,135),(195,135),(178,129),(170,121),(169,100),(157,78)])
badge_mask=np.zeros(src.shape[:2],np.uint8)
cv2.fillPoly(badge_mask,[np.int32(np.round((outline/3.95+[225,0])*scale))],255,lineType=cv2.LINE_AA)
crown=mix(crown,sample(fx,fy),sample(fx,fy,badge_mask)/255*np.clip(np.cos(angle)*3,0,1))
u,v=grid(256,1024)
peak=sample(273+(u-.5)*48,45.2+1.5*v)
top=sample(254+3*np.sin(u*4),15+3*v)
top[:,512:]=[36,32,31]  # underside chart
save('PeakedCap',np.vstack([crown,peak,top]))
u,v=grid(1024,512)
y=403+282*v
mid=np.interp(y,[403,515,622,685],[312,319,323,324])
r=np.interp(y,[403,515,622,685],[30,25,24,19])
trousers=sample(mid+np.sin((u-.5)*2*np.pi)*r,y)
# Remove backdrop and shoe shadows from the outer UV seam. Retain the linen
# weave and vertical folds, leaving directional lighting to the scene.
trousers=np.maximum(trousers,[145,140,136])
save('ServiceTrousers',.73*trousers+.27*np.array([215,212,207]))

sys.path.insert(0,str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces

def portrait(name,path,points,skin):
    # Coordinates below are marked directly on the original scan.
    w,h=Image.open(path).size
    points=np.asarray(points)*[240/w,250/h]
    faces.paint(name,path,(0,0,w*310/h,310),skin,points)

# Landmarks on a 328 x 292 enlargement of the face in the full-length reference.
points=np.array([(174,5),(175,40),(177,80),(178,111),(178,134),(180,171),(179,190),(177,240),
                 (200,44),(227,34),(256,42),(204,58),(228,58),(250,67),(228,79),
                 (204,116),(240,177),(241,210),(264,185),(273,100),(262,40),(230,8)])
# The upper lip has no chin beard. Draw the parted grey whiskers on their own shell.
faces.BEARDS['Dewey']=(64,[-20]*5,(112,104,92),(112,104,92))
portrait('Dewey',ART,(points/[328,292]*[83,74]+[232,49])*scale,'Aged_U')
faces.BEARDS['Mahan']=(55,[24,37,45,49,41],(155,150,140),(173,169,160))
portrait('Mahan',faces.PHOTOS/'Alfred_Thayer_Mahan.jpg',[
 (167,88),(155,166),(146,211),(144,255),(146,279),(147,308),(150,329),(152,381),
 (181,173),(206,163),(240,172),(187,193),(208,191),(236,203),(210,212),
 (175,263),(206,324),(230,349),(270,315),(304,225),(300,163),(247,91)],'Senior_U')
