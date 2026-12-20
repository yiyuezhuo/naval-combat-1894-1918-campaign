"""Register Montojo's naval archive photograph to the Human Male face chart."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT/'Tools/Wardrobe/NavalOfficers'))
import paint_faces as faces

# Centreline, then the near eye, nose wing, jaw and temple. Coordinates are
# marked on a 2x enlargement of the original scan's (308,102)-(544,357) crop.
landmarks = np.array([
    (279,75),(302,212),(323,267),(349,308),(334,353),(333,395),(332,412),(320,464),
    (274,224),(242,219),(185,231),(270,241),(234,248),(182,264),(234,271),
    (303,329),(254,405),(212,443),(145,402),(115,293),(142,221),(169,105)
])
photo = faces.PHOTOS/'Patricio_Montojo.jpg'
width,height = Image.open(photo).size
points = (landmarks/2+[308,102])*[240/width,250/height]
# Keep the jaw clean. The silver moustache has a broad centre and soft tips.
faces.BEARDS['Montojo'] = (67, [-20]*5, (148,140,124), (148,140,124))
faces.paint('Montojo',photo,(0,0,width*310/height,310),'Senior_U',points)
