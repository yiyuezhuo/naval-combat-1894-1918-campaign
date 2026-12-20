"""Run with Blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend -P this file."""

import bpy, bmesh, json, math, sys
import numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tools/Wardrobe/Jellicoe"))
from build import components, group_weights, Surface

sys.path.insert(0, str(ROOT / "Tools/Wardrobe/WardrobeBatch"))
from author_high_priest_white import smooth_uv_normals

OUT = ROOT / ".artifacts/wardrobe/PeriodSailors"
OUT.mkdir(parents=True, exist_ok=True)
rect = {
    "cloth": (0, 0.58, 0.5, 1),
    "bib": (0.5, 0.58, 0.75, 1),
    "tie": (0.75, 0.58, 1, 1),
    "collar": (0, 0, 0.4, 0.48),
    "trouser": (0.4, 0, 0.6, 0.48),
    "crown": (0.6, 0, 0.8, 0.48),
    "accent": (0.8, 0, 1, 0.48),
    "band": (0, 0.49, 1, 0.57),
}


def uv(tile, u, v):
    x, y, X, Y = rect[tile]
    u = min(0.994, max(0.006, u))
    v = min(0.994, max(0.006, v))
    return (x + (X - x) * u, y + (Y - y) * v)


def grid(s, n, m, fn, tile, rev=False):
    ids = []
    tex = []
    for j in range(m + 1):
        for i in range(n + 1):
            p, w, u, v = fn(i / n, j / m)
            ids.append(s.vert(p, w))
            tex.append(uv(tile, u, v))
    for j in range(m):
        for i in range(n):
            k = j * (n + 1) + i
            ii = [k, k + 1, k + n + 2, k + n + 1]
            if rev:
                ii.reverse()
            s.face([ids[h] for h in ii], [tex[h] for h in ii])


def shell(sex, kind, tucked=False, tie=True):
    shirt = kind == "Uniform"
    obj = bpy.data.objects[sex + " " + kind]
    groups = components(obj)
    allowed = groups[0]
    s = Surface()
    lookup = {}
    for i in sorted(allowed):
        vert = obj.data.vertices[i]
        x, y, z = vert.co
        if shirt:
            # Drop the officer stand collar to the edge of the sailor's undershirt.
            if z > 1.685:
                z = 1.685 + (z - 1.685) * 0.225
            # Build ease around the middle and roll the hem in slightly.
            extra = (
                0.09 * math.exp(-(((z - 1.31) / 0.09) ** 2)) if abs(x) < 0.24 else 0.0
            )
            x *= 1 + extra
            y = 0.025 + (y - 0.025) * (1 + extra)
            f = min(1, max(0, (1.31 - z) / 0.16)) if abs(x) < 0.275 else 0
            x *= 1 + 0.06 * f
            y = 0.025 + (y - 0.025) * (1 + 0.09 * f)
            if tucked:
                x *= 1 - 0.135 * f
                y = 0.025 + (y - 0.025) * (1 - 0.145 * f)
                z += 0.060 * f
            if abs(x) > 0.53:
                side = 1 if x > 0 else -1
                # Cover the cuff seam left after removing the officer's shirt inserts.
                x += side * 0.010
                z -= 0.010
        else:
            a = abs(x)
            f = min(1, max(0, (0.58 - z) / 0.39))
            if tucked:
                x = math.copysign(0.205 + (a - 0.205) * (1 - 0.34 * f), x)
                y = 0.056 + (y - 0.056) * (1 - 0.34 * f)
            else:
                # Straighten the tapered service trousers below the knee. Preserve
                # the ankle centre and use an elliptical bell over the shoe.
                heights = [0.10, 0.16, 0.20, 0.26, 0.34, 0.40, 0.48, 0.58, 0.68]
                cen = np.interp(
                    z,
                    heights,
                    [0.209, 0.209, 0.208, 0.204, 0.20, 0.197, 0.195, 0.163, 0.14],
                )
                yc = np.interp(
                    z,
                    heights,
                    [0.062, 0.062, 0.06, 0.054, 0.051, 0.046, 0.038, 0.007, -0.008],
                )
                rx = np.interp(
                    z, heights, [2.11, 2.03, 1.82, 1.55, 1.29, 1.19, 1.15, 1.09, 1]
                )
                ry = np.interp(
                    z, heights, [1.82, 1.73, 1.55, 1.36, 1.16, 1.11, 1.1, 1.08, 1]
                )
                x = math.copysign(cen + (a - cen) * rx, x)
                y = yc + (y - yc) * ry
            z -= 0.022 * f
        lookup[i] = s.vert((x, y, z), group_weights(obj, vert))
    for poly in obj.data.polygons:
        if not all(i in lookup for i in poly.vertices):
            continue
        ids = [lookup[i] for i in poly.vertices]
        tx = []
        center = np.mean([s.p[i] for i in ids], axis=0)
        for i in ids:
            x, y, z = s.p[i]
            if shirt:
                if abs(center[0]) > 0.26:
                    # Project sleeve round the arm axis, using a repeat-free seam under the arm.
                    dx = abs(x) - 0.209
                    dz = z - 1.63
                    end = 0.415 if sex == "Male" else 0.378
                    t = (dx * end - dz * 0.385) / (end * end + 0.385**2)
                    angle = math.atan2(y - 0.065, dx * 0.68 + dz * 0.73)
                    tx.append(
                        uv(
                            "bib",
                            0.25 + 0.22 * angle / math.pi + (0.5 if x > 0 else 0),
                            t,
                        )
                    )
                else:
                    front = center[1] < 0.019 or center[2] > 1.682
                    u = 0.5 + x / 0.52 if front else 0.975
                    tx.append(uv("cloth", u, (z - 1.10) / 0.61))
            else:
                tx.append(
                    uv(
                        "trouser",
                        0.5 + math.atan2(abs(x) - 0.20, -(y - 0.04)) / (2 * math.pi),
                        (z - 0.09) / 1.21,
                    )
                )
        s.face(ids, tx)
    if not shirt:
        return s
    tree = BVHTree.FromPolygons(s.p, s.faces)

    def hit(x, d, origin=(0.025, 1.54), lift=0.005):
        ray = Vector((0, *d)).normalized()
        center = Vector((x, *origin))
        p, _, fi, _ = tree.ray_cast(center + ray * 0.7, -ray, 1)
        if p is None and ray.z > 0.7:
            p, _, fi, _ = tree.find_nearest(center + ray * 0.145)
        if p is None:
            raise ValueError((x, d, origin))
        # Continuous transfer avoids a sawtooth along the collar braids as
        # the arms fall to the sides. Interpolate inside the supporting face.
        face = s.faces[fi]
        q = np.array([s.p[k] for k in face])
        bary = np.linalg.lstsq(
            np.vstack([q.T, np.ones(len(face))]), (*p, 1.0), rcond=None
        )[0]
        mix = {}
        for k, m in zip(face, bary):
            for bone, value in s.w[k]:
                mix[bone] = mix.get(bone, 0) + max(0, m) * value
        weights = sorted(mix.items(), key=lambda p: -p[1])[:4]
        return p + ray * lift, weights

    def chest(x, z, lift):
        return hit(x, (-1, 0), (0.02, z), lift)

    for sign in [-1, 1]:

        def panel(u, t):
            angle = -0.39 + 3.90 * t
            d = (-math.cos(angle), math.sin(angle))
            inner = np.interp(
                t, [0, 0.26, 0.42, 0.54, 0.65, 1], [0, 0.055, 0.071, 0.068, 0, 0]
            )
            outer = np.interp(
                t,
                [0, 0.28, 0.48, 0.69, 0.86, 1],
                [0.014, 0.127, 0.155, 0.148, 0.147, 0.147],
            )
            x = sign * (inner + (outer - inner) * u)
            p, w = hit(x, d, lift=0.010)
            return p, w, u, 1 - t

        grid(s, 11, 44, panel, "collar", sign < 0)

        def tail(u, v):
            z = 1.476 - 0.109 * (1 - v)
            x = sign * (0.009 + (1 - v) * 0.021) + (u - 0.5) * (0.012 + 0.010 * (1 - v))
            z += 0.011 * (1 - v) * (u - 0.5) * sign
            p, w = chest(x, z, 0.012 + 0.004 * math.sin(u * math.pi))
            return p, w, u, 0.4 * v

        if tie:
            grid(s, 4, 12, tail, "tie")

    def knot(u, v):
        z = 1.465 + 0.034 * v
        wide = 0.011 + 0.007 * math.sin(v * math.pi)
        x = (2 * u - 1) * wide
        p, w = chest(x, z, 0.014 + math.sin(u * math.pi) * 0.009)
        return p, w, u, v

    if tie:
        grid(s, 8, 6, knot, "tie")
    return s


def cap(sex, style):
    s = Surface()
    obj = bpy.data.objects[sex + " Hat"]
    w = group_weights(obj, obj.data.vertices[0])
    broad = 1.065 if style in ("Broad", "Ribbon") else 1.0
    cy = 0.023
    bottom = 1.895
    top = 2.014 if style == "Bachi" else 2.001
    if sex == "Male":
        top += 0.014

    def make_ring(z, rx, ry, u):
        a = (u - 0.5) * math.tau
        return Vector(
            (rx * math.sin(a), cy - ry * math.cos(a), z - 0.05 * ry * math.cos(a))
        )

    rings = [
        (bottom, 0.107, 0.126),
        (bottom + 0.004, 0.110, 0.129),
        (bottom + 0.039, 0.114, 0.133),
        (bottom + 0.041, 0.116, 0.134),
        (bottom + 0.053, 0.130 * broad, 0.149 * broad),
        (top - 0.026, 0.139 * broad, 0.155 * broad),
        (top - 0.015, 0.136 * broad, 0.153 * broad),
        (top - 0.006, 0.112, 0.128),
        (top, 0.072, 0.079),
        (top + 0.004, 0.00005, 0.00005),
    ]
    for j, (lo, hi) in enumerate(zip(rings, rings[1:])):
        tile = "band" if j <= 2 else "crown"

        def strip(u, v):
            z, rx, ry = np.array(lo) * (1 - v) + np.array(hi) * v
            p = make_ring(z, rx, ry, u)
            return (
                p,
                w,
                u,
                (z - bottom) / 0.04
                if tile == "band"
                else 0.12 + 0.8 * (j + v) / len(rings),
            )

        grid(s, 72, 1, strip, tile)
    if style in ("Ribbon", "Cockade", "Bachi"):
        for sign in [-1, 1]:

            def streamer(u, v):
                t = 1 - v
                return (
                    (
                        sign * (0.022 + 0.027 * t) + 0.021 * (u - 0.5),
                        cy + 0.122 + 0.041 * t + 0.008 * math.sin(t * 4),
                        bottom + 0.023 - 0.130 * t + 0.008 * (u - 0.5) * sign * t,
                    ),
                    w,
                    0.01 + 0.05 * u,
                    v,
                )

            grid(s, 3, 10, streamer, "band")
    if style in ("Cockade", "Bachi"):
        pom = style == "Bachi"
        radius = 0.031 if pom else 0.014

        def deco(u, v):
            a = u * math.tau
            b = 0.002 + v * (math.pi - 0.004)
            swell = 1 + 0.055 * math.sin(16 * a) * math.sin(9 * b) if pom else 1
            X = radius * math.cos(a) * math.sin(b) * swell
            Y = radius * math.sin(a) * math.sin(b) * swell
            Z = radius * math.cos(b)
            return (
                (
                    X,
                    cy + Y if pom else cy - 0.15 + Y * 0.32,
                    top + 0.025 + Z if pom else bottom + 0.069 + Z,
                ),
                w,
                u,
                v,
            )

        grid(s, 32, 14, deco, "accent", True)
    return s


patterns = bpy.data.collections.new("Patterns")
for sex in ["Male", "Female"]:
    for style in [
        "Jumper",
        "OpenJumper",
        "LandingJumper",
        "Trousers",
        "Gaiters",
        "Flat",
        "Ribbon",
        "Broad",
        "Bachi",
        "Cockade",
    ]:
        s = (
            shell(
                sex,
                "Uniform",
                style == "LandingJumper",
                style not in ("OpenJumper", "LandingJumper"),
            )
            if "Jumper" in style
            else shell(sex, "Bottom", style == "Gaiters")
            if style in ("Trousers", "Gaiters")
            else cap(sex, style)
        )
        mesh = bpy.data.meshes.new(style)
        mesh.from_pydata(s.p, [], s.faces)
        mesh.update()
        obj = bpy.data.objects.new(sex + " Sailor " + style, mesh)
        patterns.objects.link(obj)
        tx = mesh.uv_layers.new(name="Cloth")
        tx.data.foreach_set("uv", np.array(s.uv, "float32").ravel())
        for i, weights in enumerate(s.w):
            for name, weight in weights:
                g = obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                g.add([i], weight, "REPLACE")
        if style in ("Trousers", "Gaiters"):
            # Preserve the open hems and waist. Repair two smaller boundary loops
            # in the original pattern and relax the crease over each kneecap.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=0.00002)
            # These little loops cross themselves. Weld each slit rather
            # than laying a twisted ngon over a doubled edge.
            boundary = {v for e in bm.edges if e.is_boundary for v in e.verts}
            bm.verts.index_update()
            while boundary:
                loop = [min(boundary, key=lambda v: v.index)]
                boundary.remove(loop[0])
                for vert in loop:
                    for edge in vert.link_edges:
                        other = edge.other_vert(vert)
                        if edge.is_boundary and other in boundary:
                            loop.append(other)
                            boundary.remove(other)
                if len(loop) <= 7:
                    middle = sum((v.co for v in loop), Vector()) / len(loop)
                    bmesh.ops.pointmerge(bm, verts=loop, merge_co=middle)
            knee = [v for v in bm.verts if 0.53 < v.co.z < 0.63 and v.co.y < 0.025]
            for _ in range(3):
                bmesh.ops.smooth_vert(
                    bm,
                    verts=knee,
                    factor=0.46,
                    use_axis_x=True,
                    use_axis_y=True,
                    use_axis_z=True,
                )
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            bm.to_mesh(mesh)
            bm.free()
            mesh.update()
        for poly in mesh.polygons:
            poly.use_smooth = True
        smooth_uv_normals(mesh)
        mesh.materials.append(None)

# Keep the binding but remove the source block from this derived document.
src = ROOT / "ArtSource/Wardrobe/PeriodSailors"
src.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
for obj in list(scene.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
for col in list(scene.collection.children):
    scene.collection.children.unlink(col)
scene.collection.children.link(patterns)
patterns.hide_viewport = patterns.hide_render = True
for name in (
    "UMA_SlotBinding.json",
    "Male neutral matrices",
    "Female neutral matrices",
):
    bpy.data.texts[name].use_fake_user = True
rows = json.loads(Path(__file__).with_name("styles.json").read_text("utf8"))
for j, row in enumerate(rows):
    key = row[0]
    image = bpy.data.images.load(str(OUT / key / "Cloth.png"))
    image.name = key + " Cloth"
    image.pack()
    material = bpy.data.materials.new(key + " Sailcloth")
    material.use_nodes = True
    node = material.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = image
    material.node_tree.links.new(
        node.outputs[0],
        material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"],
    )
    material.node_tree.nodes.active = node
    styles = [
        "OpenJumper" if key in ("French", "Russian") else "Jumper",
        "Trousers",
        row[2],
    ]
    if key == "Chinese":
        styles = ["LandingJumper", "Gaiters", "Flat"]
    for sex in ["Male", "Female"]:
        group = bpy.data.collections.new(key + " " + sex)
        scene.collection.children.link(group)
        group.hide_viewport = group.hide_render = sex == "Female"
        for shape in styles:
            origin = patterns.objects[sex + " Sailor " + shape]
            obj = origin.copy()
            group.objects.link(obj)
            obj.name = key + " " + sex + " " + shape
            obj.location = ((j % 5 - 2) * 1.42, 0, 2.12 * (1 - j // 5))
            obj.material_slots[0].link = "OBJECT"
            obj.material_slots[0].material = material
for area in bpy.context.screen.areas:
    if area.type == "VIEW_3D":
        space = area.spaces.active
        space.overlay.show_overlays = False
        space.shading.type = "SOLID"
        space.shading.color_type = "TEXTURE"
        region = space.region_3d
        region.view_perspective = "ORTHO"
        region.view_rotation = (0.7071, 0.7071, 0, 0)
        region.view_distance = 8.0
        region.view_location = (0, 0, 2.1)
bpy.data.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(src / "PeriodSailors.blend"), compress=True)
