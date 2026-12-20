"""Rig the free tabard below the fitted waist. Input vertices include its three trims."""
import bpy
import numpy as np


def rig_panel(dress, vertices):
    # Blender coordinates, in the neutral dress. The short first section follows the hip.
    for i in vertices:
        v = dress.data.vertices[i]
        z = v.co.z
        # A little ease at the attachment keeps the stitched edges outside the pelvis.
        v.co.y -= float(np.interp(z, [1.16, 1.24, 1.28, 1.305], [0, .005, .005, 0]))
        if z < 1.215:
            v.co.y += float(np.interp(z, [.215, .49, .765, 1.04, 1.215], [.114, .090, .050, .005, 0]))
    bind_panel(dress, vertices, "VesperPanel", [1.215, 1.04, .765, .49, .215],
               [-.122, -.18, -.173, -.166, -.159])


def bind_panel(dress, vertices, prefix, heights, depths):
    """Bind four links. The final two links have equal lengths for the runtime tip."""
    armature = dress.find_armature()
    heights = np.asarray(heights)
    names = [f"{prefix}{i + 1}" for i in range(len(heights) - 1)]
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="EDIT")
    for i, name in enumerate(names):
        b = armature.data.edit_bones.new(name)
        b.head = (0, depths[i], heights[i])
        b.tail = (0, depths[i + 1], heights[i + 1])
        b.parent = armature.data.edit_bones[names[i - 1] if i else "Hips"]
        b.use_connect = i > 0
    bpy.ops.object.mode_set(mode="OBJECT")

    # A band spanning each joint shares weights smoothly between the adjacent links.
    centers = (heights[:-1] + heights[1:]) * .5
    groups = [dress.vertex_groups["Hips"]] + [dress.vertex_groups.new(name=n) for n in names]
    for i in vertices:
        v = dress.data.vertices[i]
        z = v.co.z
        if z >= heights[0]:
            continue
        for index in [g.group for g in v.groups]:
            dress.vertex_groups[index].remove([i])
        blend = np.interp(-z, -np.r_[heights[0], centers], np.arange(len(groups)))
        lower = int(blend)
        fraction = blend - lower
        groups[lower].add([i], 1 - fraction, "REPLACE")
        if fraction > 0:
            groups[lower + 1].add([i], fraction, "REPLACE")
    dress.data.update()
