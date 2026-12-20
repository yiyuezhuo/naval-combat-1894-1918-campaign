"""Fit the visible landmarks of the Beatty archive portrait to the stock Human Male face UVs."""
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import distance_transform_edt, gaussian_filter

root = Path(__file__).resolve().parents[3]
directory = root / ".artifacts/jellicoe"
directory.mkdir(parents=True, exist_ok=True)
photo = Image.open(root / "Assets/StreamingAssets/NavalCombat/Pictures/Leaders/David_Beatty.jpg")
# Landmark coordinates below are on this 450px view of the scanned photograph.
crop = photo.convert("L").crop((416, 305, 566, 455)).resize((450, 450), Image.Resampling.BICUBIC)
gray = cv2.GaussianBlur(np.asarray(crop, dtype=np.float32), (0, 0), 1.45)
base = np.asarray(Image.open(root / "Assets/UMA/UMA3/Textures/AlternateFaces/Aged_U.png")
                  .convert("RGB"), dtype=float)
# Stock UV points (640px chart), then their positions on the oblique head.
landmarks = [
    (320,214,297,60), (216,240,145,47), (419,240,388,80),
    (190,284,132,96), (235,277,203,80), (269,287,257,99),
    (371,287,341,104), (403,278,378,98), (435,288,408,106),
    (211,312,158,132), (240,306,210,116), (265,309,250,119),
    (374,310,345,125), (400,305,377,120), (425,311,401,137),
    (239,334,218,149), (400,334,373,152), (320,320,304,143),
    (320,359,322,201), (281,377,263,208), (300,381,281,217),
    (341,381,335,220), (358,377,355,211), (320,395,312,235),
    (320,415,306,271), (270,443,217,294), (293,435,262,290),
    (320,435,303,292), (347,435,337,291), (370,443,364,298),
    (320,456,305,307), (320,475,302,327), (320,503,294,373),
    (320,542,279,403), (221,492,144,356), (417,492,375,355),
    (163,460,104,312), (464,460,403,318), (140,357,83,184),
    (489,357,418,196), (159,277,104,93), (481,277,424,120)]
points = np.asarray(landmarks)
y, x = np.mgrid[:base.shape[0], :base.shape[1]] * (640 / base.shape[0])
mapping = LinearNDInterpolator(points[:, :2], points[:, 2:])(x, y)
valid = np.isfinite(mapping[:,:,0])
coords = np.nan_to_num(mapping).astype("float32")
warped = cv2.remap(gray, coords[:,:,0], coords[:,:,1], cv2.INTER_LINEAR)
# The near cheek and eye are better exposed. Balance out the visor and side lighting
# before transferring details onto the coloured skin tile.
detail = gray - cv2.GaussianBlur(gray, (0, 0), 17)
details = cv2.remap(detail, coords[:,:,0], coords[:,:,1], cv2.INTER_LINEAR)
far = np.clip((x-332)/78, 0, 1) * .60
details = details*(1-far) + details[:, ::-1]*far
tone = (warped+warped[:, ::-1])*.5
tone -= gaussian_filter(tone, 36)
strength = np.clip(distance_transform_edt(valid)/37, 0, 1)*np.clip((y-268)/37, 0, 1)
for eye in (240,400):
    eye_dist = ((x-eye)/36)**2 + ((y-307)/18)**2
    strength *= np.clip(eye_dist-.65, 0, 1)
broad = gaussian_filter(base, (8, 8, 0))
# The dark edge beneath the photographed lip is cast shadow. Attenuate it
# below the vermilion so the neutral mouth keeps its actual thickness in profile.
lower_lip = np.exp(-((x-320)/36)**2 - ((y-463)/12)**2)
new_skin = broad + .49*(base-broad) + (details*.95 + tone*.25)[:,:,None]
new_skin += (lower_lip * np.maximum(-details, 0) * .68)[:,:,None]
result = base + strength[:,:,None]*(new_skin-base)
Image.fromarray(np.clip(result, 0, 255).astype("uint8")).save(directory/"BeattyFace.png")
