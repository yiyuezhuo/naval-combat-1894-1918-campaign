"""Swatches for the two Meiji Infantry palettes. Same UVs in both seasons."""
from pathlib import Path

import numpy as np
from PIL import Image


def atlas(summer):
    # Jacket, harness, skirt, boots, brass, seams, tabs, obi, leather edges,
    # laces, hakama, knot, kepi, peak, boot seams, recessed buckle.
    colors = [
        "303956", "4b322b", "303854", "422723", "e2ac4c", "1e263e", "b92f38", "202944",
        "774b35", "20191e", "242e4b", "882c38", "262d48", "211e27", "693d2c", "8e5427",
    ]
    if summer:
        colors[0], colors[2], colors[5], colors[7] = "f1eddf", "eee9d9", "c8c1ae", "d6cebb"
        colors[10], colors[11] = "2a3656", "303c61"
    v, u = np.mgrid[0:256, 0:256] / 255
    atlas = Image.new("RGB", (1024, 1024))
    for i, color in enumerate(colors):
        light = 1.015 - 0.066*v + 0.009*np.cos(218*np.pi*(u + 0.17*v))
        if i in (2, 10):
            # Broad illuminated faces with narrow, shaded returns.
            light += 0.085*np.sin(np.pi*u)**2 - 0.255*np.cos(np.pi*u)**8
        if i in (0, 6, 7, 11, 12):
            light += 0.038*np.cos(4*np.pi*u) - 0.08*v**7 + 0.036*np.sin(np.pi*v)
        if i in (1, 3, 8, 13, 14):
            light += 0.13*np.cos(2*np.pi*u)**6 + 0.18*np.exp(-((v-0.24)/0.06)**2)
        if i == 4:
            light += 0.41*np.exp(-((v-0.08*np.cos(2*np.pi*u)-0.40)/0.15)**2) - 0.17*v + 0.10*np.cos(4*np.pi*v)
        rgb = np.array(list(bytes.fromhex(color)))
        tile = Image.fromarray(np.clip(light[..., None]*rgb, 0, 255).astype("uint8"))
        atlas.paste(tile, (256*(i % 4), 256*(i // 4)))
    target = "MeijiSummerFabric" if summer else "MeijiFabric"
    atlas.save(Path("Assets/AnimeFemale") / (target + ".png"), optimize=True)


if __name__ == "__main__":
    atlas(False)
    atlas(True)
