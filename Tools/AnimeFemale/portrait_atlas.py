"""Stamp an illustrated eye pair and a dyeable iris mask onto the Anime Female head UV."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageOps

ROOT = Path(__file__).resolve().parents[2]

def paint_face(name, source, contour, iris_center, radii, size=(161,102), pigment=None):
    out=ROOT/'Assets/AnimeFemale'
    face=Image.open(out/'ChapelClosedFace.png').convert('RGBA')
    regions=Image.open(out/'FaceRegions.png').convert('RGB')
    yy,xx=np.mgrid[:face.height,:face.width]
    skin=np.broadcast_to([255.,236.,226.],(face.height,face.width,3)).copy()
    for cx in (229,539):
        blush=.43*np.exp(-((xx-cx)/66)**2-((yy-626)/32)**2)
        skin=skin*(1-blush[...,None])+np.array([255,182,178])*blush[...,None]
    clean=Image.fromarray(np.uint8(skin)).convert('RGBA')
    clean.putalpha(0)
    mask=Image.new('L',source.size)
    ImageDraw.Draw(mask).polygon(contour,fill=255)
    box=mask.getbbox()
    eye=source.crop(box).resize(size,Image.Resampling.LANCZOS)
    mask=mask.crop(box).resize(eye.size,Image.Resampling.LANCZOS)
    ey,ex=np.mgrid[:eye.height,:eye.width]
    ax=box[0]+ex*(box[2]-box[0])/eye.width
    ay=box[1]+ey*(box[3]-box[1])/eye.height
    dist=((ax-iris_center[0])/radii[0])**2+((ay-iris_center[1])/radii[1])**2
    pixels=np.asarray(eye)/255.
    iris=np.clip((1-dist)*8,0,1)*np.clip((.96-pixels.min(2))*9,0,1)
    neutral=pixels.min(2);lum=pixels.mean(2)
    canonical=np.stack([.82*neutral,.88*neutral+.24*lum,np.clip(neutral+.65*lum,0,1)],axis=-1)
    if pigment is not None:
        # Encode the source colour ramp in the same blue-pigment basis decoded
        # by ShionaPaintedFace. Dark lashes and near-white highlights stay neutral.
        tint=np.asarray(pigment,dtype=float)/226.
        centered=tint-tint.mean()
        chroma=np.maximum(0,np.sum(pixels*centered,axis=-1)/np.dot(centered,centered))
        base=np.clip(lum-chroma*tint.mean(),0,1)
        canonical=np.stack((base,base,np.minimum(1,base+chroma)),axis=-1)
    if name=='Sakura':
        # Preserve the dark rim and let the shared eye colour tint the bright ruby gradient.
        canonical=np.stack([.66*neutral,.71*neutral+.16*lum,
                            np.clip(.71*neutral+1.05*pixels[:,:,0],0,1)],axis=-1)
    eye=Image.fromarray(np.uint8(np.clip(pixels*(1-iris[...,None])+canonical*iris[...,None],0,1)*255)).convert('RGBA')
    eye.putalpha(0)
    region=Image.merge('RGB',(Image.new('L',mask.size),Image.new('L',mask.size,255),Image.fromarray(np.uint8(iris*255))))
    for cx,mirror in ((266,False),(502,True)):
        clear=Image.new('L',face.size)
        ImageDraw.Draw(clear).ellipse((cx-110,396,cx+109,640),fill=255)
        clear=clear.filter(ImageFilter.GaussianBlur(3))
        face.paste(clean,(0,0),clear)
        regions.paste((255,0,0),(0,0,regions.width,regions.height),clear)
        stamped=lambda pic:ImageOps.mirror(pic) if mirror else pic
        xy=(cx-eye.width//2,540-eye.height//2)
        face.paste(stamped(eye),xy,stamped(mask))
        regions.paste(stamped(region),xy,stamped(mask))
        ImageDraw.Draw(face).line([(cx-62,475 if not mirror else 466),(cx-19,460),(cx+17,461),
                                   (cx+55,466 if not mirror else 475)],fill=(115,82,89,0),width=4)
    def stamp_features(features):
        # Match the surrounding illustrated skin to the face atlas before feathering.
        clear=Image.new('L',face.size)
        for box in [(357,627,411,672),(354,690,414,724)]:
            ImageDraw.Draw(clear).ellipse(box,fill=255)
        face.paste(clean,(0,0),clear.filter(ImageFilter.GaussianBlur(3)))
        for box,size,center in features:
            detail=np.asarray(source.crop(box).resize(size,Image.Resampling.BICUBIC),dtype=float)
            ground=np.median(np.concatenate((detail[:,0],detail[:,-1])),axis=0)
            detail=Image.fromarray(np.uint8(np.clip(detail-ground+[255,236,226],0,255))).convert('RGBA')
            detail.putalpha(0)
            mask=Image.new('L',size)
            ImageDraw.Draw(mask).rounded_rectangle((2,2,size[0]-3,size[1]-3),radius=5,fill=255)
            face.paste(detail,(center[0]-size[0]//2,center[1]-size[1]//2),mask.filter(ImageFilter.GaussianBlur(1.6)))
    if name=='Cameo':
        stamp_features([((504,190,523,209),(49,38),(384,632)),((500,216,528,227),(57,23),(384,692))])
    elif name=='Sakura':
        stamp_features([((500,194,518,208),(39,30),(384,634)),((495,221,528,233),(80,29),(384,696))])
    # The upper-neck swatch fades to body skin at the lower seam in the shader.
    nx,ny=round(.97*face.width),round(.75*face.height)
    ImageDraw.Draw(face).rectangle((nx-6,ny-6,nx+6,ny+6),fill=(231,200,188,0))
    face.save(out/(name+'Face.png'))
    regions.save(out/(name+'Regions.png'))

