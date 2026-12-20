"""Original swatches for the US expeditionary officer. Run with Python, NumPy and Pillow."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

assets = Path(__file__).resolve().parents[2] / "Assets/AnimeFemale"
# Match the UV islands of the shared riding breeches, gloves, mantle and tall boots.
palette = (
    "808058", "b08342", "626044", "81472d",
    "d4a45a", "cc9648", "645f3e", "814b2e",
    "716f47", "554733", "d9ba7b", "523632",
    "6e684d", "342820", "603825", "786c48",
)


def insignia(tile, n):
    draw = ImageDraw.Draw(tile)
    if n == 6:
        font = ImageFont.truetype("timesbd.ttf", 114)
        draw.text((128, 119), "U.S.", font=font, anchor="mm", fill="#ffe094", stroke_width=3, stroke_fill="#553b23")
    if n == 12:
        angles = np.arange(10) * np.pi / 5
        radius = np.tile([1, .46], 5)
        for x in (35, 97, 159, 221):
            points = list(zip(x + 31 * radius * np.sin(angles), 128 - 82 * radius * np.cos(angles)))
            draw.polygon(points, fill="#fffbee", outline="#494332", width=3)
            for j in range(0, 10, 2):
                draw.polygon([points[j], points[j+1], (x, 128)], fill="#c7c9c6")
    if n == 15:
        for i, (base, stripe) in enumerate((("a2322c", "f9e6b8"), ("355677", "c95745"),
                                            ("ece3d0", "ae3832"), ("68394b", "efc479"))):
            x = i * 64
            draw.rectangle((x, 0, x + 61, 255), fill="#" + base)
            for dx in [9, 45]:
                draw.rectangle((x + dx, 0, x + dx + 7, 255), fill="#" + stripe)
        for y in range(0, 256, 13):
            draw.line((0, y, 255, y), fill="#5d4935", width=2)


def paint():
    atlas = Image.new("RGB", (1024, 1024))
    v, u = np.mgrid[0:256, 0:256] / 255
    for n, code in enumerate(palette):
        light = 1.035 - .066 * v + .018 * np.sin(2*np.pi*(65*u+24*v))
        if n in (0, 1, 2, 5, 8, 10):
            light += .032 * np.cos(4*np.pi*u) - .085 * np.cos(np.pi*u)**10
        if n in (3, 4, 7, 11, 14):
            light += .16*np.cos(np.pi*2*u)**6 + .14*np.exp(-((v-.25)/.135)**2) - .08*v**6
        if n == 4:
            light += .44*np.exp(-((v-.38-.08*np.cos(u*6.28))/.12)**2) - .13*v
        tile = Image.fromarray(np.clip(light[..., None]*list(bytes.fromhex(code)), 0, 255).astype("uint8"))
        insignia(tile, n)
        atlas.paste(tile, (256*(n % 4), 256*(n // 4)))
    atlas.save(assets / "USGeneralFabric.png", optimize=True)

    # The long coat's dark boots share the tall riding last and use four swatches.
    v, u = np.mgrid[0:64, 0:64] / 63
    leather = Image.new("RGB", (256, 256), "#412e28")
    for n, code in [(3, "502f26"), (4, "bc9456"), (13, "251d1b"), (14, "3a231d")]:
        light = 1.08 + .26*np.cos(np.pi*2*u)**6 + .15*np.exp(-((v-.25)/.135)**2) - .13*v**6
        rgb = light[..., None]*list(bytes.fromhex(code))
        leather.paste(Image.fromarray(np.clip(rgb, 0, 255).astype("uint8")), (64*(n % 4), 64*(n // 4)))
    leather.save(assets / "USGeneralFieldLeather.png", optimize=True)

    v, u = np.mgrid[0:512, 0:512] / 511
    across = np.clip((u-.01)/.73, 0, 1)
    shine = np.exp(-((v-.245-.016*np.cos(8*across))/.042)**2)
    light = .69+.37*np.sin(np.pi*across)**.55+.035*np.cos(61*across+v*4)-.085*v
    rgb = light[..., None]*[163, 94, 54] + shine[..., None]*[48, 41, 28]
    silk = .73 + .35*np.sin(np.pi*np.clip((u-.78)/.21, 0, 1))
    rgb = np.where((u>.76)[..., None], silk[..., None]*[255, 218, 127], rgb)
    Image.fromarray(np.clip(rgb, 0, 255).astype("uint8")).save(assets / "USGeneralHairColor.png", optimize=True)


if __name__ == "__main__":
    paint()
