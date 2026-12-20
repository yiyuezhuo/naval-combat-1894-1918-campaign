"""Export tailored civilian patterns from Tailoring.blend, respecting mesh edits."""

import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from PeriodSailors.export import export

# Patterns are laid out side by side in the editable source.
for obj in bpy.data.collections["Patterns"].objects:
    obj.location = (0, 0, 0)
bpy.context.view_layer.update()
export("Civilians", "Civilian")
