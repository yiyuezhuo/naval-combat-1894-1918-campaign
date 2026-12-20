"""Project the visible side of the Hipper portrait onto the Human Male face chart."""
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import distance_transform_edt, gaussian_filter

root = Path(__file__).resolve().parents[3]
photo = np.asarray(Image.open(root / "Assets/StreamingAssets/NavalCombat/Pictures/Leaders/Franz_von_Hipper.png")
                   .convert("L"), dtype=np.float32)
skin = np.asarray(Image.open(root / "Assets/UMA/UMA3/Textures/AlternateFaces/Aged_U.png").convert("RGB"),
                  dtype=float)
# Head UVs at 640 px and the corresponding landmarks on the 480 px wide portrait.
# Use the better exposed cheek for both sides to remove the directional studio light.
landmarks = np.array([
    (320,175,172,52), (410,180,215,50), (475,220,250,75),
    (320,265,165,94), (372,284,176,104), (402,275,193,102), (438,286,215,110),
    (320,320,164,120), (373,310,178,117), (400,305,193,116), (430,310,208,120),
    (400,335,194,130), (320,357,148,146), (340,380,161,156), (360,377,178,152),
    (320,395,154,159), (320,416,154,167), (320,435,155,177), (350,435,175,178),
    (372,441,188,182), (320,455,157,182), (320,475,158,191), (320,502,160,214),
    (320,548,161,230), (375,520,194,219), (419,493,215,211), (463,455,241,191),
    (490,356,259,144), (480,278,254,105)
])
y, x = np.mgrid[:skin.shape[0], :skin.shape[1]] * (640 / skin.shape[0])
coords = LinearNDInterpolator(landmarks[:,:2], landmarks[:,2:])(320 + abs(x-320), y)
valid = np.isfinite(coords[:,:,0])
px, py = np.moveaxis(np.nan_to_num(coords).astype("float32") * (photo.shape[1]/480), 2, 0)
detail = gaussian_filter(photo, 1.45) - gaussian_filter(photo, 12)
relief = cv2.remap(detail, px, py, cv2.INTER_LINEAR)
weight = np.clip(distance_transform_edt(valid)/40, 0, 1)
weight *= np.clip((((abs(x-320)-80)/32)**2 + ((y-306)/14)**2)-.6, 0, 1)
# The moustache and chin tuft are separate wearable meshes. Keep their
# photographed shadows off the clean-shaven skin.
for level, width, height in [(415,65,22), (504,45,49)]:
    weight *= np.clip(((x-320)/width)**2 + ((y-level)/height)**2-.40, 0, 1)
nose = np.exp(-((x-320)/32)**2 - ((y-375)/18)**2)
result = skin + (.66*relief*weight*(1-.72*nose))[:,:,None]
destination = root / "Assets/ImportedWardrobe/Scheer/HipperFace.png"
Image.fromarray(np.uint8(np.clip(result, 0, 255))).save(destination)
