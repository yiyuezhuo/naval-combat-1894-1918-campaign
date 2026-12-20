"""Register each archive portrait to the neutral Human Male head's UV chart."""
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import distance_transform_edt, gaussian_filter

ROOT = Path(__file__).resolve().parents[3]
PHOTOS = ROOT / "Assets/StreamingAssets/NavalCombat/Pictures/Leaders"
SKINS = ROOT / "Assets/UMA/UMA3/Textures/AlternateFaces"
OUTPUT = ROOT / "Assets/ImportedWardrobe/NavalOfficers"
# Midline (forehead, glabella, bridge, nose tip, philtrum, lips, chin), then
# the visible brow, eyelids, nostril, cheek and jaw. UV coordinates use a 640px chart.
CHART = [(320,198),(320,279),(320,324),(320,359),(320,397),(320,435),(320,457),(320,523),
         (372,285),(400,275),(437,287),(372,310),(400,305),(430,311),(400,334),
         (356,378),(372,440),(410,495),(470,448),(483,347),(467,275),(427,216)]
# Crops use the original aspect ratio scaled to 310px high. Landmarks were
# identified on a 240x250 display of each crop; sampling uses the original scan.
FACES = [
    ("Togo","Tōgō_Heihachirō.jpg",(76,38,177,161),"Aged_U",[
        (96,16),(95,76),(92,107),(90,136),(90,151),(92,174),(94,185),(99,226),
        (114,78),(137,74),(170,80),(116,92),(139,94),(164,98),(139,109),
        (126,140),(147,177),(154,202),(188,176),(204,119),(196,74),(159,35)]),
    ("Kamimura","Kamimura_Hikonojo.jpg",(78,26,164,118),"Aged_U",[
        (95,9),(88,66),(86,98),(80,134),(84,154),(87,180),(90,192),(98,230),
        (108,64),(128,60),(156,69),(109,85),(131,85),(155,88),(132,101),
        (108,143),(136,182),(161,210),(185,186),(208,121),(203,77),(166,30)]),
    ("Rozhestvensky","Zinovy Rozhestvensky.jpg",(64,16,166,143),"Senior_U",[
        (168,12),(164,84),(167,108),(170,133),(174,150),(171,179),(166,193),(155,222),
        (147,86),(127,78),(101,84),(145,98),(125,99),(99,106),(120,117),
        (146,146),(119,189),(109,200),(82,179),(57,130),(69,88),(101,37)]),
    ("Vitgeft","Wilgelm_Vitgeft.jpg",(70,56,170,171),"Senior_U",[
        (76,18),(72,79),(64,102),(52,127),(58,146),(63,166),(65,182),(69,216),
        (84,77),(103,73),(127,84),(85,91),(104,92),(125,97),(106,109),
        (86,133),(108,171),(125,197),(155,179),(179,118),(170,79),(136,35)]),
    ("Ding","Ding_Ruchang.jpg",(40,36,176,185),"Aged_U",[
        (81,17),(77,69),(71,105),(58,140),(62,156),(73,181),(75,193),(85,220),
        (94,65),(115,64),(148,78),(95,82),(117,80),(148,89),(117,102),
        (90,151),(119,183),(143,211),(180,181),(202,117),(195,76),(153,38)]),
    ("Liu","Liu_buchan.jpg",(43,36,180,218),"Aged_U",[
        (112,18),(108,77),(105,103),(94,131),(101,150),(106,169),(108,181),(114,222),
        (126,82),(149,77),(178,84),(128,94),(150,93),(174,99),(151,110),
        (130,142),(151,173),(157,202),(184,177),(204,127),(199,85),(163,40)])
]

# Moustache reach and chin widths at successive heights, in face-chart pixels.
# Colours describe the inner coat, which shows through the stock strand meshes.
BEARDS = {
    "Togo": (59,[12,29,42,51,50],(81,76,70),(135,131,123)),
    "Rozhestvensky": (62,[24,42,53,57,48],(48,39,32),(90,78,67)),
    "Vitgeft": (65,[20,44,58,60,54],(61,49,38),(137,123,106)),
    "Ding": (52,[8,16,20,23,17],(51,43,35),(55,46,38)),
    "Liu": (57,[21,39,52,54,47],(45,38,32),(55,46,39))
}


def paint_beard(folder,key,x,y,relief,skin):
    reach,chin,upper_color,lower_color = BEARDS[key]
    side = abs(x-320)
    t = np.clip(side/reach,0,1)
    centre = 412 + 22*t**1.6
    # Two lobes fan out from the philtrum, tapering into the existing whisker
    # cards near each mouth corner. Ding's finer moustache uses those cards alone.
    depth = (8 + 8*np.sin(t*np.pi))*(1-t**2.4)
    if key == "Togo":
        depth *= .73
    upper = np.minimum(depth-abs(y-centre),reach-side)
    upper = np.minimum(upper,side+abs(y-centre)*.38-2.2)
    if key == "Ding":
        upper = np.full_like(upper,-20)
    # Clear the centre of the lower lip while allowing the beard to climb the jaw.
    chin_y = y + .34*side
    chin_width = np.interp(chin_y,[456,475,495,521,549],chin)
    lower = np.minimum.reduce([chin_y-456,549-chin_y,chin_width-side])
    flow = np.where(y<452,side*.76-y*.47,side*(1+.002*(y-490)))
    grain = np.sin(flow*2.9+.52*np.sin(y*.22))+ .6*np.sin(flow*4.17+y*.08)
    distance = np.maximum(upper,lower)
    alpha = np.clip((distance+grain*2.9)/7,0,1)
    color = np.where((upper>lower)[:,:,None],upper_color,lower_color)
    density = np.clip(.34 + .036*distance + .15*grain,.15,.94)[:,:,None]
    pixels = np.clip(skin*(1-density) + (color+(.70*relief+12*grain)[:,:,None])*density,0,255)
    Image.fromarray(np.uint8(np.dstack([pixels,alpha*255]))).save(folder/(key+"BeardRoots.png"))


def paint(key, filename, box, base_name, points):
    image = np.asarray(Image.open(PHOTOS / filename).convert("L"), dtype=np.float32)
    base = np.asarray(Image.open(SKINS / (base_name + ".png")).convert("RGB"), dtype=float)
    y,x = np.mgrid[:base.shape[0], :base.shape[1]] * (640/base.shape[0])
    x0,y0,x1,y1 = box
    source = (np.asarray(points)*[(x1-x0)/240,(y1-y0)/250]+[x0,y0])*(image.shape[0]/310)
    coords = LinearNDInterpolator(CHART, source)(320+abs(x-320),y)
    valid = np.isfinite(coords[:,:,0])
    px,py = np.moveaxis(np.nan_to_num(coords).astype("float32"),2,0)
    # Remove the studio lighting and print grain while keeping lid folds and cheek relief.
    scale = image.shape[0]/620
    soft = gaussian_filter(image,.85*scale)
    relief = soft - gaussian_filter(soft,9*scale)
    sampled = cv2.remap(relief,px,py,cv2.INTER_LINEAR)
    weight = np.clip(distance_transform_edt(valid)/33,0,1)
    weight *= np.clip(((abs(x-320)-80)/31)**2+((y-307)/12)**2-.45,0,1)
    weight *= np.clip(((x-320)/66)**2+((y-422)/22)**2-.55,0,1)
    weight *= np.clip(((x-320)/60)**2+((y-506)/48)**2-.60,0,1)
    # Keep cheek texture legible on lower-resolution studio enlargements.
    broad = gaussian_filter(base,(4,4,0))
    skin = base+weight[:,:,None]*(.82*sampled[:,:,None]-.20*(base-broad))
    folder = OUTPUT / key
    folder.mkdir(parents=True,exist_ok=True)
    Image.fromarray(np.uint8(np.clip(skin,0,255))).save(folder/(key+"Face.png"))
    if key in BEARDS:
        paint_beard(folder,key,x,y,sampled,skin)


if __name__ == "__main__":
    for face in FACES:
        paint(*face)
