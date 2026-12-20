"""Paint a symmetrical anime base face in the calibration space of the Shiona head."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import cv2

out=Path('Assets/AnimeFemale')
W,H=768,896
y,x=np.mgrid[:H,:W]
# Map the face into the source portrait's front projection.
X=x-84;Y=y-242
tone=np.broadcast_to(np.array([255.,236.,226.]),(H,W,3)).copy()
def glaze(color,mask):
    global tone
    tone=tone*(1-mask[...,None])+np.array(color)*mask[...,None]
def gaussian(cx,cy,rx,ry):
    return np.exp(-((X-cx)/rx)**2-((Y-cy)/ry)**2)
glaze([255,182,178],.43*(gaussian(145,384,66,32)+gaussian(455,384,66,32)))
glaze([236,175,169],.35*gaussian(300,407,17,10))
glaze([245,196,184],.25*gaussian(300,510,70,24))
# Local UV island for the helix, concha and inner fold.
eu=(x-725)/25; ev=(125-y)/40; radius=np.sqrt(eu**2+ev**2)
# Warm inner bowl with a narrow shadow behind the helix and a soft raised fold.
bowl=np.exp(-((eu+.13)/.51)**2-((ev-.09)/.55)**2)
glaze([190,115,111],.83*bowl)
glaze([192,125,120],.42*np.exp(-((radius-.66)/.11)**2)*np.clip(.55+.62*ev+.35*eu,0,1))
inner_ridge=.18-.32*(ev-.06)**2
glaze([181,112,111],.50*np.exp(-((eu-inner_ridge+.19)/.22)**2-((ev-.03)/.34)**2))
glaze([254,216,200],.90*np.exp(-((eu-inner_ridge)/.13)**2-((ev-.09)/.48)**2))
glaze([247,206,190],.60*np.exp(-((eu+.29*ev+.01)/.11)**2-((ev-.38)/.23)**2))
glaze([251,217,201],.69*np.exp(-((eu+.48)/.20)**2-((ev+.01)/.19)**2))
glaze([255,228,214],.86*np.exp(-((radius-.84)/.13)**2))
face=Image.fromarray(tone.astype('uint8'))
skin=Image.new('L',(W,H),255);eyes=Image.new('L',(W,H));irisMask=Image.new('L',(W,H))
def path(cmds,mirror=False):
    points=[]
    for cmd,*pts in cmds:
        q=np.array([(600-n if mirror else n)+84 if i%2==0 else n+242 for i,n in enumerate(pts)]).reshape(-1,2)
        if cmd in ('moveto','lineto'):
            points.append(q[0])
        elif cmd=='curveto':
            p0=points[-1]
            for t in np.linspace(0,1,25)[1:]:
                points.append((1-t)**3*p0+3*(1-t)**2*t*q[0]+3*(1-t)*t*t*q[1]+t**3*q[2])
    return (np.array(points)*16).astype('int32')
def fill(im,commands,color,mirror=False):
    pixels=np.array(im)
    cv2.fillPoly(pixels,[path(commands,mirror)],color,cv2.LINE_AA,4)
    im.paste(Image.fromarray(pixels))
def eye_path(cmds,color,im=face):
    for mirror in [False,True]:fill(im,cmds,color,mirror)
M='moveto';C='curveto';L='lineto';Z='close'
outline=[(M,110,294),(C,119,249,148,224,181,225),(C,217,226,237,266,243,305),(C,241,343,218,374,185,375),(C,146,376,122,343,110,294),(Z,)]
eye_path(outline,(255,251,250));eye_path(outline,0,skin);eye_path(outline,255,eyes)
for cx in (182,418):
    dx=(x-(cx+84))/46;dy=(y-543)/70
    radius=dx*dx+dy*dy
    a=np.clip((1-radius)*24,0,1)*np.asarray(eyes)/255
    keys=[-.98,-.45,.12,.61,.87,1];colors=[[24,22,68],[32,46,126],[39,103,181],[72,184,232],[117,220,246],[34,92,150]]
    base=np.stack([np.interp(dy,keys,np.array(colors)[:,i]) for i in range(3)],-1)
    rim=.65*np.clip((radius-.74)/.26,0,1)
    base*=1-rim[...,None]
    pupil=np.clip((1-(dx/.40)**2-((dy+.14)/.48)**2)*10,0,1)
    base=base*(1-pupil[...,None])+np.array([27,40,103])*pupil[...,None]
    face=Image.fromarray((np.asarray(face)*(1-a[...,None])+base*a[...,None]).astype('uint8'))
    irisMask=Image.fromarray(np.maximum(np.array(irisMask),(a*255).astype('uint8')))
    pen=ImageDraw.Draw(face);pen.ellipse((cx+64,493,cx+83,517),fill=(255,255,255));pen.ellipse((cx+95,565,cx+104,574),fill=(210,247,255))
upper=[(M,99,272),(L,112,281),(C,124,242,149,216,181,217),(C,215,217,237,258,244,298),(C,228,257,209,231,182,231),(C,150,229,125,260,113,304),(L,103,290),(L,112,292),(Z,)]
brow=[(M,111,199),(C,132,177,169,169,201,179),(C,209,181,216,186,220,190),(C,178,179,145,181,111,199),(Z,)]
for commands,color in [(upper,(63,45,59)),(brow,(143,99,82))]:
    eye_path(commands,color,face);eye_path(commands,0,skin)
mouth=[(M,272,454),(C,287,448,317,448,332,454),(C,331,470,320,486,303,488),(C,288,486,276,471,272,454),(Z,)]
fill(face,mouth,(184,99,108));fill(skin,mouth,0)
fill(face,[(M,277,459),(C,294,455,314,455,329,458),(C,326,479,310,491,298,484),(C,287,480,281,468,277,459),(Z,)],(248,154,159))
fill(face,[(M,295,410),(C,298,412,304,413,307,408),(C,306,416,297,418,295,410),(Z,)],(218,163,153))
# A few light radial strokes in the lower iris and small reflections.
pen=ImageDraw.Draw(face)
for cx in (266,502):
    for theta in np.linspace(.34,2.72,9):
        dx,dy=np.cos(theta),np.sin(theta)
        pen.line((cx+31*dx,541+46*dy,cx+37*dx,541+55*dy),fill=(99,201,235),width=2)
    pen.ellipse((cx+18,524,cx+23,529),fill=(213,245,255))
face.save(out/'FaceColor.png')
Image.merge('RGB',(skin,eyes.filter(ImageFilter.MaxFilter(9)),irisMask)).save(out/'FaceRegions.png')
# Clip the original continuous surface at the hairline. The UV1 projection
# is only assigned to the front of the head, so the back hair stays intact.
cut=Image.new('L',(600,600))
poly=[(104,224),(127,216),(144,303),(160,247),(161,211),(178,199),(192,283),(198,212),(214,214),(238,282),(272,339),(265,237),(295,305),(340,356),(341,239),(353,307),(373,217),(382,184),(392,242),(406,221),(417,221),(433,309),(450,243),(452,210),(469,211),(471,268),(479,240),(497,254),(502,300),(481,353),(440,415),(469,390),(449,421),(469,405),(470,456),(430,494),(388,521),(383,578),(227,578),(229,518),(173,477),(134,439),(123,405),(146,423),(115,380),(156,410),(120,357),(106,321)]
ImageDraw.Draw(cut).polygon(poly,fill=255);cut.filter(ImageFilter.GaussianBlur(1)).save(out/'LongHairCut.png')
# Hand-painted strand directions for the detached open-forehead bob.
H,W=512,1024
y,x=np.mgrid[:H,:W]
u=x/W;v=1-y/H
flow=u*2*np.pi+.11*np.sin(v*2.7+u*5)
wave=.5+.5*np.cos(flow*21+.9*np.sin(flow*7+v*4))
fine=.5+.5*np.cos(flow*87+1.3*np.sin(v*4+flow*4))
sweep=np.exp(-((v-.52-.055*np.sin(flow*3))/.105)**2)
brightness=.32+.34*wave+.13*fine+.26*sweep
palette=np.array([78,42,49])+brightness[:,:,None]*np.array([100,62,43])
Image.fromarray(np.uint8(np.clip(palette,0,255))).save(out/'BobColor.png')
