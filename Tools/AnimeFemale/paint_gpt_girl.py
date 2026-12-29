"""Procedural satin, folded chiffon, knot appliques and mint curls for GPT Girl."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ASSETS = Path(__file__).resolve().parents[2] / "Assets/AnimeFemale"
# Row 0: pearl, green silk, bullion, shoes. Row 1: chiffon, mint reverse, lace, shadow.
# Row 2: rosette, velvet, pale trim, stones. Row 3: gathers, soles, ribbons, embroidery.
SWATCHES = ("fff7fb", "26765d", "f5cb73", "fffbfa",
            "fffbff", "98ceba", "fffaff", "d9cad9",
            "fffefd", "99cdb9", "c5e6d9", "39895e",
            "fff8fa", "356c60", "348567", "226850")


def rosette():
    # Six overlapping hooks with a common hexagonal opening. Ink each overpass
    # separately so the white channel remains visible on the small chest brooch.
    size = 1024
    im = Image.new("RGB", (size, size), "#fffefb")
    draw = ImageDraw.Draw(im)
    def pts(z):
        p = size/2 + 1j*size/2 + size*.45*z
        return list(zip(p.real, p.imag))
    turns = np.exp(1j*np.pi*np.arange(6)/3)
    for rotation in turns:
        a = np.exp(1j*np.deg2rad(np.linspace(240, 420, 70)))
        draw.polygon(pts(rotation*(.45+np.r_[.536*a, .364*a[::-1]])), fill="#18775b")
    for rotation in turns:
        # Flat edges at the hexagon, white separator through the crossing.
        a = np.exp(1j*np.deg2rad(np.linspace(240, 280, 26)))
        draw.polygon(pts(rotation*np.r_[-.18-.288j, .45+.586*a, .45+.33*a[::-1], -.05-.098j]),
                     fill="#fffefb")
    for rotation in turns:
        a = np.exp(1j*np.deg2rad(np.linspace(240, 312, 32)))
        draw.polygon(pts(rotation*np.r_[-.145-.275j, .45+.536*a, .45+.364*a[::-1], -.145-.077j]),
                     fill="#18775b")
    for rotation in turns:
        draw.polygon(pts(rotation*np.array([-.141-.32j, -.09-.34j, -.09-.178j, -.141-.148j])), fill="#fffefb")
    draw.polygon(pts(.163j*turns), fill="#fffefb")
    return im.resize((256, 256), Image.Resampling.LANCZOS)


def textile(n, code):
    v, u = np.mgrid[0:256, 0:256]/255
    if n == 8:
        return rosette()
    if n in (0, 4, 5, 6, 7, 9, 12):
        folds = {0: 15, 4: 10, 5: 2, 6: 16, 7: 3, 9: 2, 12: 2}[n]
        phase = 2*np.pi*folds*u+.54*np.sin(7*v+u*13)+.39*np.sin(13*v)
        light = .987+.044*np.sin(phase)-.063*np.maximum(0, np.cos(phase))**5
        light += .014*np.sin(phase*2+.3)-.048*(1-v)**6
    elif n == 2:
        light = .79+.38*np.sin(np.pi*u)**2+.27*np.exp(-((v-.28)/.14)**2)
    else:
        light = .78+.26*np.sin(np.pi*u)**.48+.10*np.sin(9*u+2*v)+.14*np.exp(-((u-.31)/.067)**2)
        light += .09*np.exp(-((v-.38+.08*np.sin(7*u))/.095)**2)
    light += .009*np.cos((u*95+v*52)*2*np.pi)
    rgb = np.array(list(bytes.fromhex(code)))*light[..., None]
    im = Image.fromarray(np.clip(rgb, 0, 255).astype("uint8"))
    draw = ImageDraw.Draw(im)
    if n == 15:
        for x in [14, 241]:
            draw.line((x, 0, x, 256), fill="#f4d695", width=5)
        for y in (150, 196):
            for r in (57, 41):
                draw.polygon([(128-r, y), (128, y-r*2/3), (128+r, y), (128, y+r*2/3)],
                             outline="#ffdf9d", width=4)
    if n == 6:
        for x in range(0, 256, 16):
            draw.arc([x-8, 169, x+8, 230], 0, 180, fill="#ccabba", width=3)
            draw.ellipse([x-3, 198, x+3, 210], fill="#e1cdda")
    return im


def paint():
    atlas = Image.new("RGB", (1024, 1024))
    for n, code in enumerate(SWATCHES):
        atlas.paste(textile(n, code), ((n % 4)*256, (n//4)*256))
    atlas.save(ASSETS/"GPTGirlFabric.png", optimize=True)

    y, x = np.mgrid[0:512, 0:512]/511
    u = np.clip((x-.01)/.73, 0, 1)
    v = 1-y
    ridge = np.sin(np.pi*u)**.48
    value = .09+.54*ridge+.24*v+.034*np.cos(45*u+3*v)+.018*np.cos(94*u-5*v)
    deep, light = np.array([76, 135, 124]), np.array([245, 251, 224])
    rgb = deep+(light-deep)*value[..., None]
    gleam = np.exp(-((v-.874+.008*np.cos(u*14))/.020)**2)
    gleam += .43*np.exp(-((v-.61+.026*np.cos(u*8))/.036)**2)
    gleam += .36*np.exp(-((v-.32-.029*np.sin(u*11))/.041)**2)
    rgb += (np.array([255, 255, 250])-rgb)*(.84*gleam*ridge)[..., None]
    Image.fromarray(np.clip(rgb, 0, 255).astype("uint8")).save(ASSETS/"GPTGirlHairColor.png", optimize=True)


if __name__ == "__main__":
    paint()
