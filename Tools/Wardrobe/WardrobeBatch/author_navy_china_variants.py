"""Fit the Chinese Navy's second uniform and cap, and its separate cape."""

from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_japan import author_args, author_outfit, bind_point, fit_sections, fit_sleeves, side_name
from author_high_priest_white import smooth_uv_normals
from author_rose_dress import ROOT, smooth, source_components
from turn_navy_china_plume import hat_transform, turn_plume

OUTPUT = ROOT / '.artifacts/wardrobe/NavyChinaVariants'
BLEND = 'Chinese_Navy_Variants_UMA3.blend'
FILES = {'Uniform': 'Navy_Uniform_China_2.glb', 'Cape': 'Navy_Cape_China.glb', 'Hat': 'Navy_Hat_China_2.glb'}


def source_sleeve(point):
    x, _, z = point
    # The source hangs its sleeves only about 16 degrees away from vertical.
    dx, dz = abs(x) - .218, z - .300
    distance = .273*dx - .962*dz
    radius = .962*dx + .273*dz
    return distance, radius


def fit_uniform(source, faces, body, male):
    levels = [-.476, -.38, -.245, -.15, -.09, .025, .115, .205, .295, .35, .395, .476]
    heights = [1.083, 1.132, 1.202, 1.254, 1.301, 1.397, 1.480, 1.558, 1.630, 1.672, 1.710, 1.752]
    old_front = [-.205, -.212, -.207, -.199, -.194, -.186, -.180, -.159, -.120, -.090, -.078, -.047]
    old_back = [.214, .204, .159, .117, .093, .110, .131, .143, .127, .101, .077, .047]
    new_front = [-.127, -.132, -.129, -.124, -.122, -.128, -.154, -.105, -.057, -.029, -.017, -.024]
    new_back = [.215, .199, .164, .133, .117, .135, .151, .163, .151, .130, .112, .103]
    points, arm_blends, sleeve_samples = [], [], []
    for point in source:
        x,y,z = point
        width = abs(x)
        side = side_name(x)
        sign = 1 if x >= 0 else -1
        w = np.interp(z, levels, [.92,.90,.82,.77,.79,.82,.91,1.05,1.09,1.04,.95,.99])
        w += (.17 if male else 0.) * (1-smooth((z-.31)/.11))
        f = np.interp(z, levels, new_front)
        b = np.interp(z, levels, new_back)
        if male:
            f += .028 * smooth((z-.033)/.10) * (1-smooth((z-.165)/.07)) - .008*(1-smooth((z-.09)/.13))
            b += .031*smooth((z+.27)/.23)*(1-smooth((z-.19)/.16))
        y_scale = (b-f)/(np.interp(z,levels,old_back)-np.interp(z,levels,old_front))
        depth = f+(y-np.interp(z,levels,old_front))*y_scale
        collar = smooth((z-.373)/.070)
        depth = (1-collar)*depth + collar*(.046+.84*y)
        torso = Vector((x*w, depth, np.interp(z,levels,heights)))

        distance, radius = source_sleeve(point)
        shoulder, elbow, wrist = (body.bones[side+name] for name in ('Arm','ForeArm','Hand'))
        upper, lower = elbow-shoulder, wrist-elbow
        transition = smooth((distance-.252)/.093)
        center = (shoulder+upper*(distance/.297)).lerp(elbow+lower*((distance-.297)/.362), transition)
        axis = upper.normalized().lerp(lower.normalized(), transition).normalized()
        outward = Vector((-axis.z*sign, 0, axis.x*sign)).normalized()
        radius_scale = np.interp(distance,[0,.16,.34,.655],[1.04,.80,.67,.67])
        sleeve = center+outward*(radius*radius_scale+.012*(1-smooth((distance-.10)/.14)))
        sleeve.y += (y - np.interp(distance,[0,.25,.58],[.026,.011,0.]))*radius_scale
        edge = np.interp(z,[-.43,-.34,-.29,-.245,-.20,-.155,-.11,-.065,-.020,.03,.15,.26,.34,.41],
                         [.278,.261,.247,.236,.226,.207,.188,.187,.193,.176,.171,.159,.144,.151])
        underarm = smooth((z+.035)/.155)
        arm = smooth((width-edge)/(.024+.039*underarm))*(1-smooth((z-.349)/.053))
        sleeve_depth = smooth((y+.148)/.051)*(1-smooth((y-.099)/.057))
        arm *= 1-underarm*(1-sleeve_depth)
        points.append(torso.lerp(sleeve, arm))
        arm_blends.append(arm)
        sleeve_samples.append(Vector((sign*np.interp(distance,[0,.297,.659],[.127,.331,.471]),y,z)))

    torso = [t for t in faces if max(arm_blends[i] for i in t) < .27]
    skin = [t for t in body.faces if max(abs(body.points[i].x) for i in t) < (.240 if male else .198)]
    body_tree = BVHTree.FromPolygons(body.points, skin, all_triangles=True)
    points = fit_sections(points, torso, body_tree, np.linspace(1.09,1.704,82),
                          lambda z: Vector((0, .028+.037*smooth((z-1.42)/.24), z)),
                          lambda z: .018 + .012*(1-smooth((z-1.22)/.11)),
                          lambda i,p: (1-arm_blends[i])**3 * (1-smooth((p.z-1.662)/.038)) * .66,
                          inward_limit=.027)
    points = fit_sleeves(points, faces, sleeve_samples, body, arm_blends)
    for point in points:
        width, y, z = abs(point.x), point.y, point.z
        front_cap = smooth((width-.139)/.060)*(1-smooth((width-.256)/.079))
        front_cap *= smooth((z-1.548)/.048)*(1-smooth((z-1.657)/.041))
        front_cap *= 1-smooth((y-.030)/.060)
        point.y -= (.022 if male else .011)*front_cap
        point.z += .009*front_cap
    return points, arm_blends


def fit_cape(source, faces, body, male):
    levels = [-.475,-.31,-.12,.05,.19,.29,.344,.38,.42,.454,.476]
    heights = [.456,.665,.938,1.185,1.403,1.545,1.612,1.666,1.727,1.759,1.770]
    widths = [1.17,1.23,1.28,1.40,1.48,1.56,1.60,1.50,1.38,1.24,1.18]
    depths = [.89,.92,.99,1.09,1.18,1.36,1.43,1.29,1.02,.95,.96]
    neck = body.bones['Neck']
    shoulder = body.bones['LeftArm']
    drape = set(max(source_components(source,faces),key=len))
    points = []
    for i,(x,y,z) in enumerate(source):
        height = np.interp(z,levels,heights)
        mantle = smooth((z-.270)/.068)*(1-smooth((z-.387)/.050))
        lateral = smooth((abs(x)-.085)/.093)
        width = np.interp(z,levels,widths) + (.135 if male else 0.)*(1-smooth((z-.37)/.087))
        depth = np.interp(z,levels,depths)
        rearward = np.interp(z,levels,[.145,.128,.107,.081,.075,.065,.062,.059,.052,.046,.046])
        back = smooth((y-.030)/.054)*(1-smooth((z-.23)/.17))
        rearward += (.042 if male else .025)*back
        front_edge = 1-smooth((y+.035)/.106)
        lower = 1-smooth((z+.10)/.39)
        # Swing the open edges around the thighs, preserving the back folds.
        width += .23*front_edge*lower
        point = Vector((x*width, y*depth+rearward+.053*front_edge*lower, height+.035*mantle*lateral))
        opening = smooth((height-1.03)/.19)*(1-smooth((height-1.48)/.15))
        point.x *= 1+.19*front_edge*opening
        # Below the mantle, sweep the side cloth behind the arm's resting
        # plane so the sleeve comes out through the opening in front of it.
        if i in drape:
            beside_arm = smooth((abs(point.x)-.127)/.070)*smooth((height-1.04)/.18)
            beside_arm *= 1-smooth((height-1.553)/.090)
            rear = (.196 if male else .173)+.020*smooth((height-1.25)/.22)
            # Translate the cloth continuously so neighbouring lining and
            # outside faces still keep their original order along the fold.
            point.y += max(0.,rear-point.y)*.89*beside_arm
        point.z += .014*mantle*lateral
        over_collar = smooth((height-1.667)/.071)
        point.x *= 1+.22*over_collar
        point.y += .029*over_collar*smooth((y+.008)/.058)
        # Keep the outer shoulder flare over the sleeves while the neck opening
        # stays centered on the high collar and the clasp stays in front.
        point.y += (shoulder.y-.064)*lateral+(neck.y-.067)*(1-lateral)
        point.y -= .027*smooth((-.073-y)/.035)*smooth((z-.331)/.045)*(1-smooth((z-.406)/.037))
        points.append(point)
    return points, None


def fit_hat(source, _faces, body, _male):
    matrix, center = hat_transform(body.xyz)
    points = np.array(source)@matrix.T+center
    points[:,2] += [crown_room(p.z) for p in source]
    return [Vector(p) for p in points], None


def crown_room(z):
    return .034*smooth((z-.035)/.163)


def hat_normals(source, indices, normals, body):
    matrix, _ = hat_transform(body.xyz)
    dz = np.array([(crown_room(p.z+.0001)-crown_room(p.z-.0001))/.0002 for p in source])
    scale = np.tile(np.diag(matrix),(len(source),1))
    scale[:,2] += dz
    normals = np.array(normals)/scale[indices]
    return normals/np.linalg.norm(normals,axis=1)[:,None]


def bind_variant(part, point, source, body, allowed, arm):
    if part == 'Cape':
        # The hanging cloth follows the torso, with just enough upper-arm
        # influence to let the short shoulder mantle move with the sleeve cap.
        z = point.z
        neck = smooth((z-1.677)/.094)*(1-smooth((abs(point.x)-.042)/.080))
        hips = .52*(1-smooth((z-.73)/.74))
        shoulder = .20*smooth((abs(point.x)-.155)/.12)*smooth((z-1.50)/.145)
        return [('Neck',neck), ('Hips',hips), (side_name(point.x)+'Arm',shoulder),
                ('Spine1',1-neck-hips-shoulder)]
    if part == 'Uniform':
        distance, _ = source_sleeve(source)
        sign = 1 if source.x >= 0 else -1
        original_width = np.interp(distance,[0,.297,.659],[.127,.331,.471])
        source = Vector((sign*original_width,source.y,source.z))
    return bind_point(part, point, source, body, allowed, arm)


def finish_uniform(sex, body):
    mesh = bpy.data.objects[sex+' Uniform'].data
    reference = bpy.data.objects['Source Uniform']
    mesh.calc_loop_triangles()
    reference.data.calc_loop_triangles()
    source = [reference.matrix_world@v.co for v in reference.data.vertices]
    faces = [tuple(t.vertices) for t in reference.data.loop_triangles]
    components = source_components(source, faces)
    shell = set(max(components,key=len))
    outer_faces = [tuple(t.vertices) for t in reference.data.loop_triangles
                   if t.vertices[0] in shell and t.normal.y < -.06]
    direction = np.zeros(len(source))
    area = np.zeros(len(source))
    for t in reference.data.loop_triangles:
        for i in t.vertices:
            direction[i] += t.normal.y*t.area
            area[i] += t.area
    direction /= np.maximum(area,1e-8)

    fitted = [v.co.copy() for v in mesh.vertices]
    original_shell = BVHTree.FromPolygons(source,outer_faces,all_triangles=True)
    fitted_shell = BVHTree.FromPolygons(fitted,outer_faces,all_triangles=True)
    widths = np.linspace(-.216,.216,45)
    heights = np.linspace(1.12,1.69,63)

    def sample(tree,x,z):
        return tree.ray_cast(Vector((x,-.5,z)),Vector((0,1,0)),.58)[0]

    depths = np.empty((len(heights),len(widths)))
    for j,z in enumerate(heights):
        row = [sample(fitted_shell,x,z) for x in widths]
        valid = [i for i,hit in enumerate(row) if hit is not None]
        depths[j] = np.interp(widths,widths[valid],[row[i].y for i in valid])
    for _ in range(7):
        padded = np.pad(depths,1,mode='edge')
        depths = (2*depths+padded[:-2,1:-1]+padded[2:,1:-1]+padded[1:-1,:-2]+padded[1:-1,2:])/6
    # Retain clearance over the chest when the low-pass surface rounds the
    # sharpest part of the body's profile. Apply the same offset to both layers.
    for j,z in enumerate(heights):
        chest = smooth((z-1.363)/.053)*(1-smooth((z-1.555)/.061))
        if chest <= 0:
            continue
        for i,x in enumerate(widths):
            if abs(x) > .176:
                continue
            skin = sample(body.tree,x,z)
            if skin is not None:
                depths[j,i] -= max(0.,depths[j,i]-skin.y+.016)*chest

    def depth_at(x,z):
        column = int(np.clip(np.searchsorted(widths,x)-1,0,len(widths)-2))
        blend = np.clip((x-widths[column])/(widths[column+1]-widths[column]),0,1)
        return float(np.interp(z,heights,depths[:,column]*(1-blend)+depths[:,column+1]*blend))

    influence = np.zeros(len(source))
    for i in shell:
        x,y,z = fitted[i]
        u,v,h = source[i]
        alpha = (1-smooth((abs(x)-.142)/.073))*smooth((-.067-v)/.064)
        alpha *= smooth((z-1.125)/.070)*(1-smooth((z-1.605)/.070))
        # Leave the belt buckle and sash seated at the waist.
        alpha *= 1-smooth((z-1.245)/.020)*(1-smooth((z-1.310)/.022))
        if alpha <= 0:
            continue
        hit = sample(original_shell,u,h)
        if hit is None:
            continue
        separation = max(-.004,min(.026,v-hit.y))
        lining = .025*smooth((direction[i]-.08)/.48)
        target = depth_at(x,z) + separation*.55 + lining
        mesh.vertices[i].co.y = (1-alpha)*y + alpha*target
        influence[i] = alpha
    mesh.update()
    smooth_uv_normals(mesh)
    normals = [v.normal.copy() for v in mesh.vertices]
    for i in shell:
        if influence[i] <= 0:
            continue
        x, _, z = mesh.vertices[i].co
        dx = (depth_at(x+.006,z)-depth_at(x-.006,z))/.012
        dz = (depth_at(x,z+.006)-depth_at(x,z-.006))/.012
        normal = Vector((dx,-1.,dz)).normalized()
        if direction[i] > .32:
            normal.negate()
        normals[i] = normals[i].lerp(normal,.69*influence[i]).normalized()
    mesh.normals_split_custom_set_from_vertices(normals)


def finish_variants(sex, body):
    finish_uniform(sex,body)
    turn_plume(sex,body.xyz)


if __name__ == '__main__':
    args = author_args(OUTPUT,BLEND,__doc__)
    author_outfit(args,FILES,{'Uniform':fit_uniform,'Cape':fit_cape,'Hat':fit_hat},bind_variant,hat_normals,finish_variants)
