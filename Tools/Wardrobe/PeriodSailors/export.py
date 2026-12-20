"""Export edited sailor patterns and packed colour maps without refitting."""

from pathlib import Path
import sys, json
import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tools/Wardrobe/WardrobeBatch"))
from export_navy_japan import export_mesh


def export(collection, wearer, extra_maps=()):
    out = ROOT / ".artifacts/wardrobe" / collection
    out.mkdir(parents=True, exist_ok=True)
    binding = json.loads(bpy.data.texts["UMA_SlotBinding.json"].as_string())
    names = {b["hash"]: b["name"] for b in binding["umaBones"]}
    indices = {
        names[h]: i for i, h in enumerate(binding["boneNameHashes"]) if h in names
    }
    for sex in ["Male", "Female"]:
        entries = json.loads(bpy.data.texts[sex + " neutral matrices"].as_string())
        matrices = np.array(
            [e["matrix"] if e else [0.0] * 16 for e in entries]
        ).reshape(-1, 4, 4)
        for obj in bpy.data.collections["Patterns"].objects:
            if obj.name.startswith(sex + " " + wearer + " "):
                # A Blender seam weld can reorder the influences. Native Unity
                # skinning rejects an entire combined renderer on one unsorted row.
                for v in obj.data.vertices:
                    row = [(g.group, g.weight) for g in v.groups]
                    ordered = sorted(row, key=lambda pair: -pair[1])
                    if row != ordered:
                        vi = v.index
                        for group, _ in row:
                            obj.vertex_groups[group].remove([vi])
                        for group, weight in ordered:
                            obj.vertex_groups[group].add([vi], weight, "REPLACE")
                        if [(g.group, g.weight) for g in v.groups] != ordered:
                            raise ValueError((obj.name, vi, "Unsorted skin weights"))
                export_mesh(
                    obj,
                    binding,
                    matrices,
                    indices,
                    out / (obj.name.split()[-1] + sex + ".json"),
                )
    rows = json.loads(
        (ROOT / "Tools/Wardrobe" / collection / "styles.json").read_text("utf8")
    )
    for key in [row[0] for row in rows] + list(extra_maps):
        p = ROOT / "Assets/ImportedWardrobe" / collection / key / "Cloth.png"
        p.parent.mkdir(parents=True, exist_ok=True)
        image = bpy.data.images[key + " Cloth"]
        data = image.packed_file.data
        if not data.startswith(b"\x89PNG"):
            raise ValueError("Pack the cloth image as PNG")
        if not p.exists() or p.read_bytes() != data:
            p.write_bytes(data)


if __name__ == "__main__":
    export("PeriodSailors", "Sailor")
