"""Author editable field uniforms on the project's neutral naval tailoring blocks."""

import sys, math, bpy, json
from pathlib import Path
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from layout import rows, ROOT, OUT, uv

early = "--early" in sys.argv
collection = "EarlyInfantry" if early else "PeriodInfantry"
command = "--command" in sys.argv
if command:
    collection = "ArmyCommand"
    script_dir = ROOT / "Tools/Wardrobe" / collection
    sys.path.insert(0, str(script_dir))
    rows = json.loads((script_dir / "styles.json").read_text("utf8"))
    OUT = OUT.parent / collection
shared = set()
if early:
    shared = {p for row in rows for p in row[2:5]} | {"Boots"}
    script_dir = ROOT / "Tools/Wardrobe/EarlyInfantry"
    sys.path.insert(0, str(script_dir))
    from early_hats import make_hat

    rows = json.loads((script_dir / "styles.json").read_text("utf8"))
    OUT = OUT.parent / collection
from forms import grid, ball, box, headgear, TAU, sin, cos

sys.path.insert(0, str(ROOT / "Tools/Wardrobe/Jellicoe"))
from build import Surface, components, group_weights

sys.path.insert(0, str(ROOT / "Tools/Wardrobe/WardrobeBatch"))
from author_high_priest_white import smooth_uv_normals


def blend(rows):
    weights = {}
    for factor, group in rows:
        for bone, w in group:
            weights[bone] = weights.get(bone, 0) + w * max(0, factor)
    kept = sorted(weights.items(), key=lambda p: -p[1])[:4]
    total = sum(w for _, w in kept)
    return [(k, v / total) for k, v in kept if v > 0]


def trousers(sex, style):
    block = bpy.data.objects[
        sex + " Sailor " + ("Gaiters" if style in ("Gaiters", "Loose") else "Trousers")
    ]
    s = Surface()
    for vert in block.data.vertices:
        x, y, z = vert.co
        if style in ("Gaiters", "Loose"):
            # Ease the breeches just above the puttees and meet the shoes without an ankle gap.
            flare = (
                1
                + 0.08 * math.exp(-(((z - 0.61) / 0.091) ** 2))
                + 0.30 * max(0, (0.25 - z) / 0.18)
            )
        else:
            flare = 1 - 0.23 * max(0, (0.48 - z) / 0.40)
        if style == "Loose":
            flare += 0.17 * math.exp(-(((z - 0.72) / 0.165) ** 2))
        center = np.interp(z, [0.10, 0.48, 0.62, 0.9], [0.209, 0.195, 0.15, 0.118])
        yc = np.interp(z, [0.10, 0.48, 0.62, 0.9], [0.06, 0.038, 0, -0.01])
        x = math.copysign(center + (abs(x) - center) * flare, x)
        y = yc + (y - yc) * flare
        s.vert((x, y, z), group_weights(block, vert))
    for face in block.data.polygons:
        ids = list(face.vertices)
        tx = []
        for i in ids:
            x, y, z = s.p[i]
            u = (
                0.5 + math.atan2(abs(x) - 0.197, -(y - 0.037)) / TAU
                if style in ("Gaiters", "Loose")
                else 0.5 + x / 0.63
            )
            tx.append(uv("legs", u, (z - 0.06) / 1.26))
        s.face(ids, tx)
    return s


def boots(sex):
    # Reuse the fitted sole, toe bend and last, leaving off the dress-shoe bows.
    block = boot_blocks[sex]
    s = Surface()
    keep = set().union(*components(block)[:2])
    ids = {}
    for i in sorted(keep):
        v = block.data.vertices[i]
        ids[i] = s.vert(v.co, group_weights(block, v))
    for face in block.data.polygons:
        if face.vertices[0] not in keep:
            continue
        ii = [ids[i] for i in face.vertices]
        s.face(
            ii,
            [
                (0.51 + (s.p[i][1] + 0.026) * 2.8, 0.03 + (s.p[i][2] + 0.004) * 3.6)
                for i in ii
            ],
        )
    for sign, bone in [(-1, "Right"), (1, "Left")]:
        # A short vamp covers the instep and gives way to the shin as
        # the foot bends. Its upper ring is buried inside the gaiter.
        rings = []
        for z, cx, cy, rx, ry, foot in [
            (0.049, 0.226, 0.026, 0.053, 0.090, 1),
            (0.081, 0.223, 0.038, 0.054, 0.082, 1),
            (0.105, 0.219, 0.047, 0.053, 0.072, 0.86),
            (0.132, 0.214, 0.054, 0.048, 0.061, 0.47),
            (0.161, 0.211, 0.057, 0.042, 0.050, 0.16),
            (0.193, 0.208, 0.056, 0.035, 0.042, 0),
        ]:
            row = []
            for i in range(33):
                t = TAU * (i / 32 - 0.5)
                weights = blend(
                    [(1, [(bone + "Foot", foot), (bone + "Leg", 1 - foot)])]
                )
                row.append(
                    s.vert((sign * cx + rx * sin(t), cy - ry * cos(t), z), weights)
                )
            rings.append(row)
        for j in range(5):
            for i in range(32):
                corner = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                s.face(
                    [rings[y][x] for x, y in corner],
                    [(x / 32, 0.51 + 0.095 * y) for x, y in corner],
                )
    return s


def tunic(sex, pattern, *, plain=False):
    block = bpy.data.objects[sex + " Uniform"]
    pants = bpy.data.objects[sex + " Bottom"]
    tree = KDTree(len(pants.data.vertices))
    for v in pants.data.vertices:
        tree.insert(v.co, v.index)
    tree.balance()
    s = Surface()
    lookup = {}
    coat = pattern == "Greatcoat"
    for i in sorted(components(block)[0]):
        vert = block.data.vertices[i]
        x, y, z = vert.co
        w = group_weights(block, vert)
        if abs(x) < 0.26:
            if z > 1.674:
                z = 1.674 + (z - 1.674) * 0.725
            z += 0.017 * math.exp(
                -(((z - 1.665) / 0.047) ** 2) - ((abs(x) - 0.103) / 0.079) ** 2
            )
            f = np.clip((1.28 - z) / 0.174, 0, 1)
            ease = 0.057 * math.exp(-(((z - 1.39) / 0.065) ** 2))
            x *= 1 + (0.21 if coat else 0.10) * f + ease
            y = 0.024 + (y - 0.024) * (1 + (0.30 if coat else 0.155) * f + ease)
            z -= (0.187 if coat else 0.064) * f
            if z < 1.177:
                t = min(1.0, (1.177 - z) / 0.145)
                near = tree.find_n(Vector((x, y, z)), 7)
                follow = blend(
                    [
                        (
                            1 / (d + 0.012) ** 2,
                            group_weights(pants, pants.data.vertices[k]),
                        )
                        for _, k, d in near
                    ]
                )
                w = blend([(1 - t, w), (t, follow)])
        if pattern == "HuaiCoat":
            # Shoulder to cuff ease in the plane perpendicular to the arm.
            if abs(x) > 0.28 and z > 1.14:
                gain = min(1, (abs(x) - 0.28) / 0.12)
                slope = 0.93 if sex == "Male" else 1.02
                offset = (z - 1.63 + slope * (abs(x) - 0.209)) * 0.20 * gain
                z += offset
                x += (1 if x > 0 else -1) * offset * slope
                y = 0.065 + (y - 0.065) * (1 + 0.38 * gain)
            elif abs(x) < 0.26:
                ease = 0.14 * math.exp(-(((z - 1.30) / 0.22) ** 2))
                x *= 1 + ease
                y = 0.024 + (y - 0.024) * (1 + ease)
        if abs(x) > 0.53:
            x += math.copysign(0.010, x)
            z -= 0.010
        lookup[i] = s.vert((x, y, z), w)
    for face in block.data.polygons:
        if face.vertices[0] not in lookup:
            continue
        ids = [lookup[i] for i in face.vertices]
        tx = []
        mx, my, mz = np.mean([s.p[i] for i in ids], axis=0)
        for i in ids:
            x, y, z = s.p[i]
            if abs(mx) > 0.262 and mz > 1.15:
                dx = abs(x) - 0.209
                dz = z - 1.63
                end = 0.415 if sex == "Male" else 0.378
                t = (dx * end - dz * 0.385) / (end**2 + 0.385**2)
                angle = math.atan2(y - 0.065, dx * 0.68 + dz * 0.73)
                tx.append(uv("arm", 0.5 + angle / TAU, t))
            else:
                tx.append(
                    uv(
                        "front" if my < 0.047 else "back",
                        0.5 + x / 0.54,
                        (z - 0.90) / 0.87,
                    )
                )
        s.face(ids, tx)
    if plain or pattern == "HuaiCoat":
        return s
    cloth = BVHTree.FromPolygons(s.p, s.faces)

    def hit(a, z, lift=0):
        direction = Vector((sin(a), -cos(a), 0))
        c = Vector((0, 0.013, z))
        p, _, fi, _ = cloth.ray_cast(c + direction * 0.269, -direction, 0.285)
        if p is None:
            p, _, fi, _ = cloth.find_nearest(c + direction * 0.163)
        face = s.faces[fi]
        pts = np.array([s.p[k] for k in face])
        bary = np.linalg.lstsq(
            np.vstack([pts.T, np.ones(len(face))]), (*p, 1.0), rcond=None
        )[0]
        w = blend(zip(bary, [s.w[k] for k in face]))
        return p + lift * direction, w

    z0 = 1.281
    web = pattern == "WebTunic"
    canvas = pattern == "CanvasTunic"

    def belt(u, v):
        p, w = hit(
            u * TAU,
            z0 + (v - 0.5) * (0.074 if web else 0.056),
            0.009 + 0.002 * sin(math.pi * v),
        )
        return p, w, u, v

    grid(s, 64, 4, belt, "belt")
    p, w = hit(0, z0, 0.011)
    box(s, p, 0, (0.061, 0.009, 0.046), w, "brass", "brass")
    if web or canvas:
        box(
            s,
            p + Vector((0, -0.009, 0)),
            0,
            (0.045, 0.005, 0.027),
            w,
            "brass",
            "leather",
        )
    else:
        ball(s, p + Vector((0, -0.010, 0)), (0.014, 0.0025, 0.014), w, "brass")
    if pattern == "LoopTunic":

        def loops(u, v):
            a = 0.27 + (TAU - 0.54) * u
            p, w = hit(
                a,
                z0 + (v - 0.5) * 0.045,
                0.012 + 0.008 * abs(sin(48 * math.pi * u)) * sin(math.pi * v) ** 0.32,
            )
            return p, w, u, v

        grid(s, 192, 4, loops, "belt")
        return s
    for side in [-1, 1]:
        if web:
            boxes = [
                (0.67 + i * 0.276, z0 + 0.008, 0.043, 0.05, 0.076) for i in (-1, 0, 1)
            ] + [(a, z0 + 0.086, 0.047, 0.049, 0.070) for a in (0.52, 0.80)]
        elif canvas:
            boxes = [(0.34 + i * 0.341, z0, 0.047, 0.029, 0.092) for i in range(5)]
        elif pattern == "TripleTunic":
            boxes = [(0.38 + 0.30 * i, z0, 0.048, 0.049, 0.103) for i in range(3)]
        else:
            boxes = [(0.70, z0, 0.111, 0.045, 0.094)]
        for a, z, b, d, h in boxes:
            p, w = hit(side * a, z, 0.009)
            box(
                s,
                p,
                side * a * 0.76,
                (b * (0.93 if sex == "Female" else 1), d, h),
                w,
                "leather",
                "pouch",
            )
    if coat:
        p, w = hit(math.pi, 1.497, 0.007)
        box(s, p, math.pi, (0.301, 0.102, 0.259), w, "leather", "pouch")

        # Field pack and tightly strapped blanket roll in the Verdun photograph.
        def cylinder(tile, levels):
            def strip(u, v):
                x, r = levels[round(v * (len(levels) - 1))]
                return (
                    (x, p.y + 0.041 + r * cos(u * TAU), 1.668 + r * sin(u * TAU)),
                    w,
                    u,
                    v,
                )

            grid(s, 28, len(levels) - 1, strip, tile)

        cylinder(
            "shell",
            [
                (-0.182, 0.0001),
                (-0.182, 0.047),
                (-0.170, 0.060),
                (0, 0.059),
                (0.170, 0.060),
                (0.182, 0.047),
                (0.182, 0.0001),
            ],
        )
        for x in (-0.096, 0.096):
            cylinder("belt", [(x - 0.012, 0.061), (x + 0.012, 0.061)])
    return s


with bpy.data.libraries.load(
    str(ROOT / "ArtSource/Wardrobe/PeriodSailors/PeriodSailors.blend")
) as (source, loaded):
    loaded.objects = [
        sex + " Sailor " + kind
        for sex in ("Male", "Female")
        for kind in ("Gaiters", "Trousers")
    ]
with bpy.data.libraries.load(
    str(ROOT / "ArtSource/Wardrobe/NavyRussia/Russian_Navy_UMA3.blend")
) as (source, loaded):
    loaded.objects = ["Male Shoes", "Female Shoes"]
boot_blocks = dict(zip(("Male", "Female"), loaded.objects))
patterns = bpy.data.collections.new("Patterns")
if early:
    used = shared & ({"Boots"} | {p for row in rows for p in row[2:5]})
    with bpy.data.libraries.load(
        str(ROOT / "ArtSource/Wardrobe/PeriodInfantry/PeriodInfantry.blend")
    ) as (_, loaded):
        loaded.objects = [
            f"{sex} Infantry {kind}"
            for sex in ("Male", "Female")
            for kind in sorted(used)
        ]
    for obj in loaded.objects:
        patterns.objects.link(obj)

if command:
    from tailoring import officer_pattern

pattern_prefix = " Command " if command else " Early " if early else " Infantry "
for sex in ["Male", "Female"]:
    hat = bpy.data.objects[sex + " Hat"]
    w = group_weights(hat, hat.data.vertices[0])
    for k in [2, 3, 4, None]:
        for style in sorted({row[k] for row in rows}) if k else ["Boots"]:
            if style in shared:
                continue
            if command and k:
                s = officer_pattern(sex, k, style, Surface, w, tunic, trousers, blend)
            elif k is None:
                s = boots(sex)
            elif k == 2:
                s = (
                    make_hat(Surface(), w, style, sex)
                    if early
                    else headgear(Surface(), w, style)
                )
            elif k == 3:
                s = tunic(sex, style)
            else:
                s = trousers(sex, style)
            mesh = bpy.data.meshes.new(style)
            mesh.from_pydata(s.p, [], s.faces)
            mesh.update()
            obj = bpy.data.objects.new(
                sex + pattern_prefix + style, mesh
            )
            patterns.objects.link(obj)
            tx = mesh.uv_layers.new(name="Cloth")
            tx.data.foreach_set("uv", np.array(s.uv, "float32").ravel())
            for i, weights in enumerate(s.w):
                for name, value in weights:
                    g = obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                    g.add([i], value, "REPLACE")
            for poly in mesh.polygons:
                poly.use_smooth = True
            smooth_uv_normals(mesh)
            mesh.materials.append(None)


# Keep the binding but remove the source block from this derived document.
src = ROOT / "ArtSource/Wardrobe" / collection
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


def make_material(key):
    folder = (
        ROOT / "Assets/ImportedWardrobe/PeriodInfantry"
        if (early or command) and key == "Boots"
        else OUT
    )
    image = bpy.data.images.load(str(folder / key / "Cloth.png"))
    image.name = key + " Cloth"
    image.pack()
    material = bpy.data.materials.new(key + " Field Cloth")
    material.use_nodes = True
    node = material.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = image
    material.node_tree.links.new(
        node.outputs[0],
        material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"],
    )
    material.node_tree.nodes.active = node
    return material


boot_material = make_material("Boots")
huai_shoes = make_material("HuaiShoes") if early else None
for j, row in enumerate(rows):
    key = row[0]
    material = make_material(key)
    styles = row[2:5] + ["Boots"]
    for sex in ["Male", "Female"]:
        group = bpy.data.collections.new(key + " " + sex)
        scene.collection.children.link(group)
        group.hide_viewport = group.hide_render = sex == "Female"
        for shape in styles:
            origin = patterns.objects[
                sex
                + (" Infantry " if shape in shared else pattern_prefix)
                + shape
            ]
            obj = origin.copy()
            group.objects.link(obj)
            obj.name = key + " " + sex + " " + shape
            cols = 7 if command else 6 if early else 5
            obj.location = (
                (j % cols - (cols - 1) / 2) * 1.42,
                0,
                2.12 * (1 - j // cols),
            )
            obj.material_slots[0].link = "OBJECT"
            obj.material_slots[0].material = (
                (huai_shoes if key == "EarlyHuai" else boot_material)
                if shape == "Boots"
                else material
            )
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
bpy.ops.wm.save_as_mainfile(filepath=str(src / (collection + ".blend")), compress=True)
