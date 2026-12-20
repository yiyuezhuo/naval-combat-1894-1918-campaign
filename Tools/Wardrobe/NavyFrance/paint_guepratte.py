"""Bake Guépratte's clean-shaven portrait and white cap cover."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces

source = ROOT/'Assets/ImportedWardrobe/NavyFrance'
work = ROOT/'.artifacts/guepratte'
work.mkdir(parents=True, exist_ok=True)
photo = faces.PHOTOS/'Émile_Paul_Guépratte.jpg'
scan = Image.open(photo).convert('L')
w,h = scan.size
# Midline and near-side landmarks on the 3x head crop at (120,132).
points = np.array([
    (348,55),(357,87),(382,125),(410,164),(394,207),(385,239),(382,262),(384,365),
    (315,80),(281,71),(243,72),(318,91),(283,95),(248,100),(283,112),
    (364,173),(289,261),(263,308),(183,284),(168,158),(197,77),(251,60)
])
faces.paint('Guepratte',photo,(0,0,w*310/h,310),'Senior_U',(points/3+[120,132])*[240/w,250/h])

# The visor casts a hard diagonal shadow across the near cheekbone. Reduce
# that component of the projection so the face can be lit independently.
face_path=faces.OUTPUT/'Guepratte/GuepratteFace.png'
painted=np.asarray(Image.open(face_path),dtype=float)
neutral=np.asarray(Image.open(faces.SKINS/'Senior_U.png').convert('RGB'),dtype=float)
y,x=np.mgrid[:painted.shape[0],:painted.shape[1]]*(640/painted.shape[0])
cheek=np.exp(-((abs(x-320)-75)/52)**2-((y-344)/44)**2)
blend=(.82*cheek)[:,:,None]
Image.fromarray(np.uint8(painted*(1-blend)+neutral*blend)).save(face_path)

# The white cotton cover conceals the dark crown badge; the embroidered band
# and patent visor remain exposed. The cap closure's tiny top face has its own UV.
cap=Image.open(source/'PeakedCap/BaseColor.png').convert('RGB')
yy,xx=np.mgrid[:204,:cap.width]
grain=1.3*np.sin(xx*2.4+yy*1.6)+1.6*np.sin(yy*.10+xx*.006)
cover=np.array([230,228,222])+grain[:,:,None]-4*(yy/204)[:,:,None]
cap.paste(Image.fromarray(np.uint8(cover)),(0,0))
cap.paste((230,228,222),(1024,785,1040,801))
cap.save(work/'WhiteCap.png')
