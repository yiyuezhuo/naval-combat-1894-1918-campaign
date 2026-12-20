"""Bake the A-pose uniform and rectify rank embroidery from Revel's archive portrait."""
from pathlib import Path
import sys

import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
WORK = ROOT/'.artifacts/revel'
WORK.mkdir(parents=True,exist_ok=True)
ART = ROOT/'ArtSource/Wardrobe/NavyItaly/Paolo Thaon di Revel_A_Pose.webp'
PHOTO = ROOT/'Assets/StreamingAssets/NavalCombat/Pictures/Leaders/Paolo_Thaon_di_Revel.jpg'
src = np.asarray(Image.open(ART).convert('RGB'))
scan = np.asarray(Image.open(PHOTO).convert('L'))
scale = src.shape[0]/840

def grid(h,w):
    y,x=np.mgrid[:h,:w]
    return x/(w-1),y/(h-1)

def sample(image,x,y):
    x,y=np.broadcast_arrays(x,y)
    return cv2.remap(image,x.astype('float32'),y.astype('float32'),cv2.INTER_LINEAR,
                     borderMode=cv2.BORDER_REPLICATE).astype(float)

def pose(x,y):
    return sample(src,x*scale,y*scale)

def mix(a,b,weight):
    return a+(b-a)*np.clip(weight,0,1)[:,:,None]

def save(stem,image):
    Image.fromarray(np.uint8(np.clip(image,0,255))).save(WORK/(stem+'.png'))

def wool(u,v):
    return pose(287+24*u,297+62*v)

def collar_pin():
    """Face-on engraving for one side of the collar, with transparent cutouts."""
    plate=np.zeros((184,132,4),np.uint8)
    gold=(225,191,125,255)
    light=(250,223,164,255)
    # Closed royal crown: two raised arches, central rib, circlet and finial.
    # Leave broad openings between the ribs so they survive portrait-size filtering.
    outline=[(43,55),(37,43),(36,34),(39,27),(46,24),(54,25),
             (64,30),(72,24),(80,21),(89,24),(96,30),(104,26),
             (111,27),(116,34),(115,43),(108,55),(103,62)]
    cv2.polylines(plate,[np.int32(outline)],False,gold,9,cv2.LINE_AA)
    cv2.line(plate,(78,23),(77,54),light,8,cv2.LINE_AA)
    cv2.fillPoly(plate,[np.int32([(41,51),(109,51),(104,68),(47,68)])],gold,cv2.LINE_AA)
    cv2.line(plate,(47,54),(105,54),light,4,cv2.LINE_AA)
    cv2.line(plate,(78,8),(78,23),gold,6,cv2.LINE_AA)
    cv2.line(plate,(72,13),(84,13),gold,5,cv2.LINE_AA)
    # Give each ray a light and a shaded face with a common, solid centre.
    origin=np.array([72,119])
    angles=np.arange(10)*np.pi/5-np.pi/2
    radii=np.tile([44,19],5)
    points=np.rint(origin+np.column_stack([np.cos(angles),np.sin(angles)])*radii[:,None]).astype('int32')
    cv2.fillPoly(plate,[points],gold,cv2.LINE_AA)
    for i in range(10):
        face=np.int32([origin,points[i],points[(i+1)%10]])
        cv2.fillConvexPoly(plate,face,(207,163,96,255) if i%2==0 else light,cv2.LINE_AA)
    return plate

atlas=np.empty((1024,1024,3))
u,v=grid(768,1024)
chart=130+345*v
y=np.interp(chart,[130,135,147,154,181,257,372,473,475],[126,132,146,163,193,258,367,463,464])
center=np.interp(y,[138,202,463],[280,277,277])
x=center+(222*u-111)*.99
width=np.interp(y,[125,145,164,179,211,308,363,463],[22,32,57,90,92,80,89,102])
# Clear the illustration's oversized gold stars on the source image so the
# interpolation into the UV chart preserves the adjoining white collar edge.
source_y,source_x=np.indices(src.shape[:2])/scale
old_pins=(abs(abs(source_x-280.5)-17.5)<9)&(source_y>152)&(source_y<174)
gold=src[:,:,0].astype(float)-src[:,:,2]
pin_mask=cv2.dilate(np.uint8(old_pins & (gold>13)),np.ones((5,5),np.uint8))
clean_collar=cv2.inpaint(src,pin_mask,4,cv2.INPAINT_TELEA)
pixels=sample(clean_collar,x*scale,y*scale)
# Replace the two ribbon rows and their cast shadow with wool from just
# below on the same chest panel, preserving the light falloff at the sleeve.
ribbon_inset=np.minimum.reduce([x-297,361-x,y-196,222-y])
pixels=mix(pixels,pose(x,y+30),ribbon_inset/3)
background=pose(215+0*u,y)
neutral_backdrop=np.max(abs(pixels-background),axis=2)
front=mix(pixels,wool(u,v),np.maximum((abs(x-center)-width+3)/4,
                                     np.clip((y<178)*(30-neutral_backdrop)/17,0,1)))
jaw=np.interp(abs(x-center),[0,9,21,31,42],[151,147,142,133,126])
front=mix(front,wool(u,v),(jaw-y+1)/2)
# Use the flat UV chart for the engraving. The photo projection above
# compresses the two arches at the change of scale near the collar seam.
pin=sample(collar_pin(),(abs(x-center)-15.7)*8.4+59,(chart-156.9)*10.8+84)
front=mix(front,pin[:,:,:3],pin[:,:,3]/255)
# Shoulder straps are independent geometry.
front=mix(front,wool(u,v),np.clip((abs(x-center)-41)/5,0,1)*np.clip((185-y)/5,0,1))
atlas[:768]=front
u,v=grid(256,512)
sy=182+206*v
sx=np.interp(sy,[182,211,266,326,381,388],[370,385,430,463,486,486])
a=(u-.5)*2*np.pi
across=np.sin(a)*np.interp(v,[0,.3,.8,1],[6,14,15,13])
sleeve=pose(sx+.84*across,sy-.54*across)
sleeve=mix(sleeve,wool(u,v),(.18-v)/.13)
sleeve=mix(sleeve,wool(u,v)*.8,(v-.961)*60)
atlas[768:,:512]=sleeve
u,v=grid(256,256)
atlas[768:,512:768]=wool(u,v)
atlas[768:,768:]=wool(u,v)

# Rectify the actual right shoulder board in its longitudinal frame. The
# upper and lower borders in the scan diverge toward the sleeve head.
u,v=grid(128,256)
top_x=44+407*u
top_y=24+137*u
bottom_x=34+380*u
bottom_y=61+160*u
bx=305+((1-v)*top_x+v*bottom_x)/4
by=302+((1-v)*top_y+v*bottom_y)/4
relief=sample(scan,bx,by)
# Retain the dark ground and the individual motifs, using the A-pose for hue.
# Preserve the thread paths from the low-resolution scan. Compress the
# bright cores and darken their flanks so adjacent insignia stay separate.
tone=np.clip((relief-66)/145,0,1)
soft=cv2.GaussianBlur(tone,(0,0),2.3)
thread=np.clip(tone+1.2*(tone-soft),0,1)
weave=.88+.12*np.cos(176*u+86*v)
board=mix(np.array([21,21,29]),np.array([208,183,136]),thread*weave)
# The source's perimeter is greatly foreshortened; model the binding at even
# width in the board plane after rectifying the three internal motifs.
inner=np.minimum.reduce([u*3.6,(1-u)*3.6,v,1-v])
board=mix(np.array([26,25,32]),board,np.clip((inner-.105)/.065,0,1))
piping=np.exp(-((inner-.045)/.029)**2)
board=mix(board,np.array([218,200,159]),.92*piping)
save('ServiceCoat',np.hstack([atlas,np.tile(board,(8,1,1))]))

u,v=grid(1024,512)
py=467+322*v
mid=np.interp(py,[467,564,686,789],[326,333,341,342])
rad=np.interp(py,[467,564,686,789],[35,26,24,19])
trousers=pose(mid+np.sin((u-.5)*2*np.pi)*rad,py)
save('ServiceTrousers',mix(trousers,wool(u,v),.20*np.ones_like(u)))

# The cap photograph is oblique. Unroll one unobstructed angular braid
# repeat and compensate for the slope of its two rails before wrapping it.
u,v=grid(512,2048)
a=(u-.5)*2*np.pi
grain=1.1*np.sin(u*3700+v*820)+1.4*np.sin(v*39)
crown=np.array([27,27,34])+grain[:,:,None]
local=(u*15+.5)%1
t=np.clip((v-.405)/.318,0,1)
cx=137+(263+118*local)/3
cy=70+(88+12*local+116*t)/3
thread=sample(scan,cx,cy)
band=mix(np.array([22,22,28]),np.array([221,186,119]),(thread-24)/160)
inside=np.clip((v-.405)*400,0,1)*np.clip((.723-v)*400,0,1)
crown=mix(crown,band,inside)
# The chin strap passes below the band in front. Its edge and visor are dark.
crown=mix(crown,np.array([20,19,23]),np.clip((v-.717)*180,0,1)*np.clip((.778-v)*160,0,1))
for edge in (.418,.721):
    cord=(.75+.25*np.cos(u*1400+v*200)) * np.exp(-((v-edge)/.005)**2)
    crown=mix(crown,np.array([194,162,109]),cord)
# Isolate the crowned oval, anchor and flanking branches from the original
# scan so the band does not repeat through the centre of the cockade.
sx=(u-.5)*2047/210*180+183
sy=(v-.287)/.404*159+34
outline=np.array([(142,37),(162,33),(183,27),(200,36),(221,36),(225,54),(211,80),
 (231,98),(246,120),(257,100),(265,107),(261,149),(280,156),(273,183),(246,193),
 (217,192),(190,202),(146,197),(119,192),(99,189),(108,166),(95,150),(101,120),
 (119,132),(125,105),(143,91),(151,79),(139,57)])
mask=np.zeros((303,567),np.uint8)
cv2.fillPoly(mask,[outline.astype('int32')],255,lineType=cv2.LINE_AA)
badge=sample(scan,137+sx/3,70+sy/3)
badge=mix(np.array([22,26,32]),np.array([224,190,131]),(badge-12)/155)
crown=mix(crown,badge,sample(mask,np.clip(sx,0,566),np.clip(sy,0,302))/255)
u,v=grid(256,2048)
visor=np.array([21,21,25])+ (4+11*np.exp(-((v-.71)/.13)**2)+3*np.cos(u*6))[:,:,None]
under=np.zeros_like(visor)+[23,22,24]
save('PeakedCap',np.vstack([crown,visor,under]))

sys.path.insert(0,str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces
# Near-side eye, cheek and beard from the lit side of the original portrait.
points=np.array([(94,21),(92,49),(87,83),(83,125),(86,146),(91,181),(95,196),(123,264),
                 (122,43),(150,34),(183,42),(130,58),(156,60),(179,63),(155,75),
                 (119,132),(158,187),(177,229),(224,192),(261,114),(235,53),(191,24)])
w,h=Image.open(PHOTO).size
faces.BEARDS['Revel']=(64,[16,32,44,45,36],(110,101,87),(126,119,105))
faces.paint('Revel',PHOTO,(0,0,w*310/h,310),'Senior_U',(points/2+[146,165])*[240/w,250/h])
