"""Export the edited Meiji outfits, both hairstyles and shared hairpins and their packed silks."""

import runpy
import sys
from pathlib import Path

import bpy

root = Path(__file__).resolve().parents[3]
out = root / ".artifacts/wardrobe/Civilians"
out.mkdir(parents=True, exist_ok=True)
names = ["TabiZori"]
for look in ("Komon", "Furisode"):
    cloth = "Meiji" + look
    names.append(cloth)
    node = next(n for n in bpy.data.objects[cloth].data.materials[0].node_tree.nodes if n.type == "TEX_IMAGE")
    png = node.image.packed_file.data
    if not png.startswith(b"\x89PNG"):
        raise ValueError("Pack the fabric atlas as PNG")
    (out / (look + ".png")).write_bytes(png)
    for fit in ("Human", "Anime"):
        style = fit + look + "Shimada"
        names.append(style)
    names.append("Human" + look + "ShimadaPins")
sys.argv = [sys.argv[0], "--", *names]
runpy.run_path(str(root / "Tools/AnimeFemale/export.py"), run_name="__main__")
