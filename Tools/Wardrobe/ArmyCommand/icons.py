"""Publish the five UI textures per officer. Keep full-size reviews outside Assets."""

import json
from pathlib import Path

from PIL import Image, ImageChops

ROOT = Path(__file__).resolve().parents[3]
work = ROOT / "AgentPreview/ArmyCommand"
dest = ROOT / "Assets/ImportedWardrobe/ArmyCommand"
styles = json.loads(Path(__file__).with_name("styles.json").read_text("utf8"))
expected = {
    f"{r[0]} {race}"
    for r in styles
    for race in ("Human Male 3.0", "Human Female 3.0", "Anime Female")
}
if set((work / "verified.txt").read_text("utf8").splitlines()) != expected:
    raise RuntimeError("Run verify.csx for all three fits before publishing icons.")

for key, *_ in styles:
    im = Image.open(work / f"{key}.png").convert("RGB")
    clear = Image.new("RGB", im.size, im.getpixel((0, 0)))
    bounds = ImageChops.difference(im, clear).getbbox()
    if not bounds or bounds[3] < 745 or min(bounds[:2]) < 1 or bounds[2] >= im.width:
        raise ValueError(f"Check the framing for {key} {bounds}")
    for piece in ("Portrait", "Face", "Tunic", "Headgear", "Trousers"):
        path = (
            dest
            / key
            / ("Portrait.png" if piece == "Portrait" else piece + "Preview.png")
        )
        size = 256 if piece == "Portrait" else 128
        image = Image.open(work / f"{key}{piece}.png").convert("RGB")
        image.resize((size, size), Image.Resampling.LANCZOS).save(path)
