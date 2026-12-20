"""Paint the service dress and a Human Male face in the project's existing UV layout."""
from pathlib import Path
import sys

import cv2
import numpy as np
from PIL import Image
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import distance_transform_edt, gaussian_filter

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / '.artifacts/jellicoe'
OUT.mkdir(parents=True, exist_ok=True)
art = np.asarray(Image.open(sys.argv[1]).convert('RGB'))
H, W = art.shape[:2]


def sample(x, y, pic=art):
    return cv2.remap(pic, x.astype('float32'), y.astype('float32'), cv2.INTER_LINEAR,
                     borderMode=cv2.BORDER_REPLICATE).astype(float)


def original(x, y):
    return sample(x * W / (890 * W / H), y * H / 890)


def save(name, pixels):
    Image.fromarray(np.clip(pixels, 0, 255).astype('uint8')).save(OUT / (name + '.png'))


def extended(points):
    mask = np.zeros((H, W), np.uint8)
    cv2.fillPoly(mask, [np.rint(np.asarray(points) * H / 890).astype('int32')], 255)
    ij = distance_transform_edt(mask == 0, return_distances=False, return_indices=True)
    return art[tuple(ij)].copy()


def grid(height, width):
    y, x = np.mgrid[:height, :width]
    return x / (width-1), y / (height-1)


def wool(u,v):
    return original(278+11*np.cos(u*6.28)+5*np.sin(v*31),415+26*v+4*np.sin(13*u))


def cloth():
    # The front occupies its own chart. Extend the cloth around the collar opening
    # and side edges before filtering to keep hands, chin and backdrop out of it.
    front = extended([(268,135),(276,144),(295,152),(309,148),(325,135),(333,151),
        (377,166),(394,181),(385,223),(382,280),(382,322),(391,373),(398,469),
        (192,469),(199,375),(210,318),(208,252),(199,201),(199,174),(260,150)])
    for x in (267,331):
        for y in (251,289,328,366):
            mask=np.zeros((H,W),np.uint8)
            cv2.circle(mask,(round(x*H/890),round(y*H/890)),round(8*H/890),255,-1)
            front=cv2.inpaint(front,mask,4,cv2.INPAINT_TELEA)
    u,v=grid(768,1024)
    torso=sample((185+222*u)*H/890,(130+345*v)*H/890,front)
    atlas=np.zeros((1024,1024,3))
    x,y=185+222*u,130+345*v
    collar=(y<180)&(abs(x-296)<31)
    skin=(torso[:,:,0]>torso[:,:,2]*1.12)&(y<149)&collar
    torso[skin]=[182,180,181]
    shoulder=np.clip((np.abs(x-296)-75)/18,0,1)*np.clip((235-y)/48,0,1)
    # The gray photographic backdrop meets the dark shoulder at a shallow angle.
    # Limit the pigment to wool in that area before painting the side seam.
    dirt=np.clip((torso.mean(2)-48)/15,0,1)*np.clip((y-143)/14,0,1)*(~collar)
    amount=np.maximum(shoulder,dirt*(y<193))[:,:,None]
    torso=torso*(1-amount)+wool(u,v)*amount
    atlas[:768]=torso
    u,v=grid(256,512)
    angle=(u-.5)*2*np.pi
    # Along-sleeve distance, shoulder to cuff. The gold bands continue around
    # the hidden side; the rank curl sits only on the outer face of each sleeve.
    centerx=387+131*v
    centery=184+210*v
    radius=(26-4*v)
    width=np.sin(angle)*radius
    sleeve=original(centerx+width*.85,centery-width*.53)
    start=np.array([387,184]); delta=np.array([131,210])
    def at(x,y):return np.dot(np.array([x,y])-start,delta)/np.dot(delta,delta)
    # Average the front of each transverse band for the back-of-arm continuation.
    gold=original(centerx,centery)
    mix=np.clip((np.cos(angle)+.12)/.46,0,1)[:,:,None]
    sleeve=gold*(1-mix)+sleeve*mix
    # Do not repeat the circular rank curl around the arm.
    far=(~(np.cos(angle)>.1)) & (v<at(477,326))
    sleeve[far]=wool(u,v)[far]
    # Keep the shoulder seam dark where the front photograph runs out.
    mix=np.clip((v-.08)/.32,0,1)[:,:,None]
    sleeve=wool(u,v)*(1-mix)+sleeve*mix
    # The white shirt cuff sits inside the dark sleeve opening.
    cuff=np.clip((v-.981)/.013,0,1)[:,:,None]
    sleeve=sleeve*(1-cuff)+cuff*np.array([194.,192.,188.])
    atlas[768:,:512]=sleeve
    atlas[768:,512:768]=wool(*grid(256,256))
    u,v=grid(256,256)
    # Enlarged photographic button for the domed buttons on the front.
    atlas[768:,768:]=original(267.5+(u-.5)*10.1,250.6+(v-.5)*10.1)
    save('ServiceCoat',atlas)


def cap():
    mask=extended([(234,35),(241,27),(262,16),(280,12),(298,10),(319,13),(337,20),
        (352,31),(356,40),(350,49),(340,56),(335,64),(330,67),(259,67),
        (255,61),(252,54),(240,48),(235,43)])
    u,v=grid(512,1024)
    a=(u-.5)*2*np.pi
    # Map the frontal crest to the raised front band of the peaked cap.
    y=10+57*v
    span=np.interp(y,[10,24,37,52,67],[61,60,58,48,43])
    front=sample((295.6+span*np.sin(a))*H/890,y*H/890,mask)
    plain=original(264+3*np.sin(a),np.clip(19+25*v,24,44))
    # The badge is constructed separately in relief; restore clean black cloth behind it.
    badge=np.clip((20-np.abs(span*np.sin(a)))/3,0,1)*np.clip((y-12)/3,0,1)*np.clip((47-y)/2,0,1)
    front=front*(1-badge[:,:,None])+plain*badge[:,:,None]
    f=np.clip((np.cos(a)-.05)/.53,0,1)[:,:,None]
    cap=front*f+plain*(1-f)
    # Only the vertical front carries the crown-and-anchor badge. Underneath
    # the strap the peak has its own gilding and its own UV chart.
    band=np.clip((y-51)/3,0,1)[:,:,None]
    cap=cap*(1-band)+np.array([23,22,24])*band
    topblend=np.clip((17-y)/5,0,1)[:,:,None]
    cap=cap*(1-topblend)+plain*topblend
    # Separate peak chart, keeping the oak leaves centred and readable from above.
    u,v=grid(256,1024)
    peak=original(296+(u-.5)*82,53.9+10.8*v)
    u,v=grid(256,1024)
    top=original(274+4*np.sin(6.28*u),24+3*v)
    u,v=grid(256,512)
    top[:,:512]=sample((390+(158+120*u)*244/440),(8+(22+111*v)*255/460))
    save('PeakedCap',np.vstack([cap,peak,top]))


def trousers():
    u,v=grid(1024,512);a=(u-.5)*2*np.pi
    y=477+355*v
    center=np.interp(y,[477,554,680,786,832],[346,345,350,357,362])
    radius=np.interp(y,[477,554,680,786,832],[43,38,33,30,25])
    face=original(center+np.sin(a)*radius,y)
    # Pale pixels beyond the inner calf are backdrop, not a tailoring highlight.
    good=face.mean(2)<47
    nearest=distance_transform_edt(~good,return_distances=False,return_indices=True)
    face=face[tuple(nearest)]
    save('ServiceTrousers',face)


def face():
    base=np.asarray(Image.open(ROOT/'Assets/UMA/UMA3/Textures/AlternateFaces/Aged_U.png').convert('RGB'),float)
    # The landmarks on the left are in a 640px UMA head tile. Points on the
    # right are on the full-resolution photograph cropped to the face.
    pairs=[
        ((320,204),(220,203)),((253,232),(172,202)),((388,232),(269,202)),
        ((209,282),(143,218)),((242,276),(173,213)),((267,286),(193,218)),
        ((375,286),(246,218)),((399,276),(270,212)),((432,282),(299,219)),
        ((214,308),(151,230)),((240,302),(174,228)),((264,309),(191,232)),
        ((376,309),(248,232)),((400,302),(271,228)),((426,308),(295,230)),
        ((238,331),(170,248)),((402,331),(275,248)),
        ((320,320),(219,241)),((320,362),(220,284)),((282,378),(195,291)),
        ((299,382),(202,295)),((341,382),(236,295)),((357,378),(244,290)),
        ((320,393),(220,300)),((320,412),(219,324)),
        ((271,442),(174,345)),((295,433),(198,336)),((320,434),(218,335)),
        ((347,433),(244,337)),((369,442),(264,345)),((320,457),(219,347)),
        ((320,474),(219,355)),((320,507),(217,382)),((320,542),(215,398)),
        ((226,496),(155,365)),((413,496),(282,365)),((176,457),(133,343)),
        ((462,457),(307,342)),((151,355),(123,280)),((489,355),(315,280)),
        ((160,278),(124,223)),((482,278),(314,222))]
    dest,src=(np.asarray(a) for a in zip(*pairs))
    y,x=np.mgrid[:1024,:1024]*640/1024
    uv=LinearNDInterpolator(dest,src)(x,y)
    valid=np.isfinite(uv[:,:,0]); uv=np.nan_to_num(uv)
    col=sample(390+uv[:,:,0]*244/440,8+uv[:,:,1]*255/460)
    # Transfer the local tonal structure. Keep the existing colour at borders,
    # around the moving eyelids, and above the brow where the visor casts shade.
    d=distance_transform_edt(valid)
    fade=np.clip(d/35,0,1)*np.clip((y-260)/48,0,1)
    for ex in (240,400):
        fade*=np.clip(((x-ex)/38)**2+((y-306)/22)**2-.53,0,1)
    smooth=gaussian_filter(col,(16,16,0))
    # Preserve the lower-lid crease and the thin lip line at portrait scale.
    detail=col-gaussian_filter(col,(4.,4.,0))
    adapted=(base*.24+col*.76 + np.array([30.,25.,20.])) + .38*(col-smooth) + .24*detail
    save('JellicoeFace',base+(adapted-base)*fade[:,:,None]*.92)


cloth()
cap()
trousers()
face()
