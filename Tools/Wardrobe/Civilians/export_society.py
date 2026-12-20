"""Export only the edited meshes and packed textiles. No fitting happens here."""

import json
import runpy
import sys
from pathlib import Path

import bpy

root = Path(__file__).resolve().parents[3]
collection = Path(bpy.data.filepath).stem
if collection not in ("Society", "Ports"):
    raise ValueError("Expected Society.blend or Ports.blend")
out = root / ".artifacts/wardrobe/Civilians" / collection
out.mkdir(parents=True, exist_ok=True)
maps = {}
parts = []
# Earlier source blends include fitted hat copies. Only hair retains a second mesh.
styles = json.loads(Path(__file__).with_name(collection.lower() + ".json").read_text())
retired = {stem + "Anime" for _, _, parts_in_style, _ in styles.values()
           for stem, slot, _ in parts_in_style if slot == "Helmet"}
for obj in bpy.data.objects:
    if "TownFabric" not in obj or obj.name in retired:
        continue
    key = obj["TownFabric"]
    node = next(n for n in obj.data.materials[0].node_tree.nodes if n.type == "TEX_IMAGE")
    png = node.image.packed_file.data
    if not png.startswith(b"\x89PNG") or maps.setdefault(key, png) != png:
        raise ValueError("Supply one packed PNG for " + key)
    parts.append(obj.name)
for key, png in maps.items():
    (out / (key + ".png")).write_bytes(png)
sys.argv = [sys.argv[0], "--", *parts]
runpy.run_path(str(root / "Tools/AnimeFemale/export.py"), run_name="__main__")
