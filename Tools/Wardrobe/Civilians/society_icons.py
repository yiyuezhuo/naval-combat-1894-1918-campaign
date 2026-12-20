"""Publish only in-game thumbnails from the Editor captures for Civilian Society."""

import argparse
import json
from pathlib import Path

from PIL import Image

here = Path(__file__).resolve().parent
root = here.parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("collection", choices=["Society", "Ports"], nargs="?", default="Society")
collection = parser.parse_args().collection
src = root / "AgentPreview/Civilians" / collection
out = root / "Assets/AnimeFemale"
styles = json.loads((here / (collection.lower() + ".json")).read_text())
expected = {
    key + suffix
    for key, (_, sex, _, _) in styles.items()
    for suffix in (["", "Female", "Anime"] if sex == "M" else ["", "Anime"])
}
if set((src / "verified.txt").read_text().splitlines()) != expected:
    raise RuntimeError("Incomplete Editor fittings")


def publish(shot, name, size=128):
    with Image.open(src / (shot + ".png")) as im:
        if im.width != im.height:
            raise ValueError(shot)
        im.resize((size, size), Image.Resampling.LANCZOS).save(out / (name + ".png"))


for key, (_, sex, parts, _) in styles.items():
    publish(key + "Head", collection + key + "Portrait", 256)
    for stem, slot, _ in parts:
        shot = {
            "Chest": "Coat",
            "Legs": "Legs",
            "Hands": "Hands",
            "Feet": "Feet",
            "Hair": "Hair",
            "Helmet": "Hat",
        }[slot]
        if slot in ("Hair", "Helmet"):
            publish(key + shot, stem + "Preview")
            publish(key + "Anime" + shot, stem + "AnimePreview")
        elif sex == "M" and slot in ("Chest", "Legs"):
            publish(key + shot, stem + "MalePreview")
            publish(key + "Female" + shot, stem + "FemalePreview")
        else:
            publish(key + shot, stem + "Preview")
