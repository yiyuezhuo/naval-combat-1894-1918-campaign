"""Create referenced Creator icons only from the completed Editor fitting run."""

import json
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
src = ROOT / "AgentPreview/Civilians"
dst = ROOT / "Assets/ImportedWardrobe/Civilians"
female = ROOT / "Assets/AnimeFemale"
rows = json.loads(Path(__file__).with_name("styles.json").read_text())
expected = {k + s for k, *_ in rows for s in ["", "Female", "Anime"]}
expected.update(k + s for k in ("Komon", "Furisode") for s in ["", "Anime"])
if set((src / "verified.txt").read_text().splitlines()) != expected:
    raise RuntimeError("Run verify.csx in the creator before making icons.")


def publish(name, path, size=128):
    with Image.open(src / (name + ".png")) as im:
        assert im.width == im.height
        im.resize((size, size), Image.Resampling.LANCZOS).save(path)


for key, _, hat, coat, pants in rows:
    publish(key + "Head", dst / key / "Portrait.png", 256)
    for style, part in [(hat, "Hat"), (coat, "Coat"), (pants, "Legs")]:
        if style:
            publish(key + part, dst / key / (style + "Preview.png"))
for key in ("Komon", "Furisode"):
    publish(key + "Head", female / ("Meiji" + key + "Portrait.png"), 256)
    publish(key + "Coat", female / ("Meiji" + key + "Preview.png"))
    for race, suffix in [("Human", ""), ("Anime", "Anime")]:
        stem = race + key + "Shimada"
        publish(key + suffix + "Head", female / (stem + "Preview.png"))
        publish(key + suffix + "Pins", female / (stem + "PinsPreview.png"))
publish("KomonFeet", female / "TabiZoriPreview.png")
