"""Bind the open skirt around its hem, independently of the central tabard."""
import bpy
import numpy as np


def rig_outer_skirt(obj, vertices):
    ids = np.asarray(list(vertices))
    points = np.array([obj.data.vertices[i].co[:] for i in ids])
    x, y, z = points.T
    angle = np.degrees(np.arctan2(x, .018 - y)) % 360
    radius = np.hypot(x, y - .018)
    vesper = obj.name == "VesperHabit"
    layout = ([(66, "LeftEdge"), (180, "Back"), (294, "RightEdge")] if vesper else
              [(50, "LeftEdge"), (100, "LeftSide"), (180, "Back"),
               (260, "RightSide"), (310, "RightEdge")])
    angles = [a for a, _ in layout]
    rig = obj.modifiers["UMA skeleton"].object
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    chains = []
    for azimuth, label in layout:
        sector = abs(angle - azimuth) < 12
        hem = np.percentile(z[sector], 2)
        heights = np.linspace(1.135, hem, 4)
        guides = []
        for height in heights:
            nearby = sector & (abs(z - height) < .075)
            r = np.median(radius[nearby])
            guides.append(np.array([np.sin(np.radians(azimuth))*r,
                                    .018-np.cos(np.radians(azimuth))*r, height]))
        names = []
        for j, head in enumerate(guides):
            name = f"{obj.name}Outer{label}{j+1}"
            bone = rig.data.edit_bones.new(name)
            bone.head = head
            bone.tail = guides[j+1] if j < 3 else head + .1*(head-guides[j-1])
            bone.parent = rig.data.edit_bones[names[-1] if names else "Hips"]
            bone.use_connect = bool(names)
            names.append(name)
        chains.append((heights, names))
    bpy.ops.object.mode_set(mode="OBJECT")
    groups = [[obj.vertex_groups.new(name=n) for n in names] for _, names in chains]
    for i, a, h in zip(ids, angle, z):
        # Keep attached hip fabric and transfer gradually onto the free folds.
        free = np.clip((1.16-h)/.25, 0, 1)
        free = free*free*(3-2*free)
        if free <= 0:
            continue
        across = np.interp(a, angles, np.arange(len(angles)))
        lo = int(across)
        # Across a wide span a single rigid link cannot reproduce both thighs.
        # Retain some of the fitted leg weights between the guides, especially
        # on the broad back of the three-chain habit.
        fraction = across - lo
        gap = angles[min(lo+1, len(angles)-1)] - angles[lo]
        free *= 1 - .65 * min(gap / 110, 1) * 4*fraction*(1-fraction)
        v = obj.data.vertices[int(i)]
        weights = {g.group:(1-free)*g.weight for g in v.groups}
        for col, share in ((lo, 1-(across-lo)), (lo+1, across-lo)):
            if share <= 0:
                continue
            heights = chains[col][0]
            centers = np.r_[(heights[:-1]+heights[1:])*.5, heights[-1]]
            along = np.interp(-h, -centers, np.arange(4))
            row = int(along)
            for j, amount in ((row, 1-(along-row)), (row+1, along-row)):
                if amount > 0:
                    weights[groups[col][j].index] = free*share*amount
        for g in [g.group for g in v.groups]:
            obj.vertex_groups[g].remove([int(i)])
        influences = sorted(weights.items(), key=lambda pair: -pair[1])[:4]
        total = sum(w for _, w in influences)
        for index, w in influences:
            if w > 0:
                obj.vertex_groups[index].add([int(i)], w/total, "REPLACE")
