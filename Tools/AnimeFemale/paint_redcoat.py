"""Create the shared Redcoat wool, buff leather, brass and calfskin atlas."""

from pathlib import Path
import numpy as np
from PIL import Image

v, u = np.mgrid[0:256, 0:256] / 255
cos, pi = np.cos, np.pi
atlas = Image.new("RGB", (1024, 1024))
# Each piece uses the same scarlet, ivory and blue-black under the illustrated shader.
colors = "c53139 f7ecd2 343a58 53312b e8b451 922531 fffaf1 252943 d3b994 222032 333853 f4eee1 a3323a 281d22 885340 6c5436"
for i, color in enumerate(colors.split()):
    weave = 0.008 * cos(226 * pi * (u + 0.18 * v))
    light = 1.012 - 0.077 * v + 0.026 * cos(4 * pi * u) + weave
    if i == 0:
        light += 0.039 * cos(2 * pi * u) - 0.083 * np.exp(-(((v - 0.89) / 0.088) ** 2))
    if i in (2, 7, 12):
        light += 0.104 * np.sin(pi * u) ** 2 - 0.13 * cos(pi * u) ** 10
    if i == 4:
        light = (
            0.91
            + 0.42 * np.exp(-(((v + 0.18 * u - 0.39) / 0.17) ** 2))
            - 0.25 * v
            + 0.16 * cos(4 * pi * v)
        )
    if i in (1, 6, 8):
        light += 0.04 * np.sin(pi * v) - 0.076 * cos(pi * v) ** 20
    if i == 3:
        light += 0.24 * cos(2 * pi * u) ** 6 + 0.24 * np.exp(-(((v - 0.79) / 0.055) ** 2))
    if i == 10:
        light += 0.153 * cos(2 * pi * u + 0.6 * v) - 0.09 * v
    if i == 11:
        light += 0.021 * cos(48 * pi * u) - 0.088 * cos(2 * pi * u) ** 4
    if i == 14:
        light += 0.178 * cos(2 * pi * v)
    rgb = np.array(list(bytes.fromhex(color)))
    tile = Image.fromarray(np.clip(light[..., None] * rgb, 0, 255).astype("uint8"))
    atlas.paste(tile, (256 * (i % 4), 256 * (i // 4)))
atlas.save(Path("Assets/AnimeFemale/RedcoatFabric.png"))
