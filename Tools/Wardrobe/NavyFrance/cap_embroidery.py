"""Lay out the 1882 Fournier cap embroidery on the French officer's cylindrical band."""
from math import cos, sin, pi
from urllib.request import urlopen

import numpy as np
from PIL import Image, ImageDraw, ImageChops

BASE='https://cellar-c2.services.clever-cloud.com/bertrand-malvaux.com/web/images/2/produits3/26/'
# Detail views from Bertrand Malvaux, item 4212. The packed blend is self-contained.
def detail(work,number,filename,size):
    path=work/f'hat{number}.jpg'
    if not path.exists():
        with urlopen(BASE+filename,timeout=30) as response:
            path.write_bytes(response.read())
    return Image.open(path).convert('RGB').resize(size,Image.Resampling.LANCZOS)

def embroidery(image):
    rgb=np.asarray(image,dtype=float)
    # Lift the metallic needlework off the original cloth and its studio lighting.
    alpha=np.clip((rgb[:,:,0]-rgb[:,:,2]-5)/22,0,1)
    return Image.fromarray(np.uint8(np.dstack([rgb,255*alpha])))

def cut_motif(source,outline):
    patch=embroidery(source)
    mask=Image.new('L',patch.size,0)
    ImageDraw.Draw(mask).polygon(outline,fill=255)
    patch.putalpha(ImageChops.multiply(patch.getchannel('A'),mask))
    return patch.crop(mask.getbbox())

def star(draw,x,y,r):
    pts=[]
    for k in range(10):
        a=k*pi/5-pi/2
        rad=r if k%2==0 else r*.43
        pts.append((x+rad*cos(a),y+rad*sin(a)))
    for k in range(10):
        shade=[215,185,240,154,212,142,205,167,232,186][k]
        draw.polygon([(x,y),pts[k],pts[(k+1)%10]],fill=(shade,shade,min(255,shade+4)))

def cap_atlas(work):
    w,h=2048,1024
    x,y=np.meshgrid(np.arange(w),np.arange(h))
    thread=1.1*np.sin(x*2.4+y*1.6)+1.5*np.sin(y*.10+x*.006)
    cloth=np.array([24,27,36])+thread[:,:,None]
    atlas=Image.fromarray(np.uint8(cloth))
    front=detail(work,3,'produit_image3_19126_1414753564.JPG',(407,570))
    side=detail(work,6,'produit_image6_19126_1414753734.JPG',(570,363))
    def place(piece,box):
        x0,y0,x1,y1=box
        patch=piece.resize((x1-x0,y1-y0),Image.Resampling.LANCZOS)
        atlas.paste(patch,(x0,y0),patch)
    draw=ImageDraw.Draw(atlas)
    # The crown's own badge is separate from the rank devices on the band.
    place(embroidery(front.crop((156,56,294,231))),(976,95,1072,200))
    # Leaves, acorns and the fouled anchor at each end of the visor. Extract
    # these separately so the side anchor does not repeat around the entire band.
    leaf=cut_motif(side,[(310,148),(347,142),(397,140),(448,139),(493,153),(512,165),
                        (495,186),(481,200),(454,203),(419,192),(380,187),(343,173)])
    acorn=cut_motif(side,[(330,216),(345,205),(368,208),(381,223),(370,244),(360,269),
                         (352,274),(343,258),(333,246)])
    anchor=cut_motif(side,[(245,117),(252,105),(273,105),(285,113),(279,131),(309,130),
                          (320,146),(315,157),(277,150),(277,171),(291,166),(309,173),
                          (310,190),(295,207),(278,204),(273,227),(290,222),(316,201),
                          (316,227),(300,244),(269,256),(258,265),(247,252),(220,245),
                          (203,225),(201,202),(218,206),(237,226),(249,228),(246,193),
                          (235,197),(229,188),(235,173),(247,170),(248,152),(218,152),
                          (212,141),(220,129),(245,130)])
    # Pair lobed leaves on opposite sides of a sinuous stem. Leave openings
    # for the front devices and the two side anchors, avoiding rectangular joins.
    for i in range(-1,17):
        left=128*i
        if 885 < left+64 < 1160: continue
        for step in range(128):
            u=left+step
            if min(abs(u-mid) for mid in (512,1536))<39: continue
            yy=323+9*sin(u*pi/64)
            draw.line((u,yy,u+1,yy),fill=(208,164,88),width=3)
        for dx,width,upper in [(-12,100,True),(42,90,False)]:
            x0=left+dx
            if any(x0<mid+42 and x0+width>mid-42 for mid in (512,1536)): continue
            motif=leaf.rotate(8 if upper else -14,resample=Image.Resampling.BICUBIC,expand=True)
            place(motif,(x0,262 if upper else 307,x0+width,330 if upper else 364))
        if min(abs(left+61-mid) for mid in (512,1536))>60:
            place(acorn,(left+52,305,left+70,328))
    for mid in (512,1536):
        place(anchor,(mid-37,265,mid+37,357))
    # Keep the central branches from the front view and change Fournier's two
    # devices to the three silver stars visible on the supplied officer.
    panel=embroidery(front.crop((0,296,407,452)))
    pd=ImageDraw.Draw(panel)
    pd.rectangle((139,41,284,111),fill=(0,0,0,0))
    draw.rectangle((880,265,1168,363),fill=(26,28,34))
    place(panel,(880,263,1168,363))
    for dx,dy in [(-24,10),(0,-14),(24,10)]:
        star(draw,1024+dx,318+dy,15)
    # Wolf teeth on the top border, gold piping and a twisted chin cord.
    for pos in range(0,w,16):
        draw.polygon([(pos,248),(pos+14,236),(pos+16,250)],fill=(191,149,78))
        draw.line([(pos+2,247),(pos+12,239)],fill=(235,193,111),width=2)
    for top,thick in [(249,6),(260,4),(363,5),(375,5)]:
        draw.rectangle((0,top,w,top+thick),fill=(177,131,60))
        for pos in range(-8,w,5):
            draw.line([(pos,top+thick),(pos+5,top)],fill=(231,191,110),width=2)
    # Peak UVs occupy rows 515..763, with a slim reflected edge above the binding.
    for py in range(513,766):
        t=(py-513)/253
        glint=int(12*np.exp(-((t-.76)/.17)**2)+6*np.sin(t*pi))
        draw.line((0,py,w,py),fill=(22+glint,23+glint,28+glint))
    band=atlas.crop((0,232,w,385))
    atlas.paste(band.resize((w,183),Image.Resampling.LANCZOS),(0,202))
    atlas.save(work/'PeakedCap.png')
