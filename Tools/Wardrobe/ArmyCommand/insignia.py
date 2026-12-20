"""Tailoring and colour charts shared by the Blender and textile passes."""

import json
from pathlib import Path

from layout import tiles

styles = json.loads(Path(__file__).with_name("styles.json").read_text(encoding="utf8"))
# Divide the equipment areas normally used for cartridge boxes and webbing.
tiles.pop("pouch")
for i, name in enumerate(
    ("ribbon", "order", "silver", "board", "badge", "sash", "ruby", "ivory", "azure")
):
    a = 0.61 + 0.07 * (i % 3)
    b = 0.082 * (i // 3)
    tiles[name] = (a, b, a + 0.07, b + 0.082)
tiles["flap"] = (0.45, 0.095, 0.61, 0.20)
tiles["leather"] = (0.45, 0, 0.61, 0.095)
formal = {"Scarlet", "Republic", "Spanish", "MeijiGala", "PrussianBlue"}
sashes = {
    "Scarlet": -1,
    "MeijiGala": 1,
    "Republic": -1,
    "British": 1,
    "American": 1,
    "Russian": 1,
}
field = {"British", "American", "Pike", "Italian", "PrussianGrey", "Russian"}
double = {"Republic", "French", "MeijiGala", "MeijiField", "Spanish"}
