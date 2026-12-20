"""Resolve artwork filenames through the same aliases used by the Unity importer."""

import re
from pathlib import Path


_names = Path(__file__).resolve().parents[2] / "Assets/ImportedWardrobe/Runtime/WardrobeRecipeNames.cs"
_previews = {
    source + "Preview.png": part + "Preview.png"
    for source, part in re.findall(
        r'\["(\w+)_Wardrobe"\]\s*=\s*\("(\w+)_Wardrobe",',
        _names.read_text(encoding="utf-8-sig"),
    )
}
if not _previews:
    raise ValueError(f"No wardrobe aliases found in {_names}")


def preview_name(filename):
    return _previews.get(filename, filename)
