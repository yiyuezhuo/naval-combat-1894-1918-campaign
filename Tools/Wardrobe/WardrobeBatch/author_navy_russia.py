"""Fit the Russian Navy coat, trousers, cap and shoes to the neutral UMA3 avatars."""

from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_japan import (author_args, author_outfit, bind_point, fit_bottom, fit_sections,
                              fit_sleeves, side_name, smooth_uv_normals)
from author_rose_dress import ROOT, smooth

OUTPUT = ROOT / '.artifacts/wardrobe/NavyRussia'
BLEND = 'Russian_Navy_UMA3.blend'
FILES = {'Uniform': 'Navy_Uniform_Russia.glb', 'Bottom': 'Navy_Pants_Russia.glb',
         'Hat': 'Navy_Hat_Russia.glb', 'Shoes': 'Nacy_Shoes_Russia.glb'}


def sleeve_coordinates(point):
    x, _, z = point
    dx, dz = abs(x)-.150, z-.328
    return .539*dx-.842*dz, .842*dx+.539*dz


def fit_coat(source, faces, body, male):
    levels = [-.475,-.36,-.23,-.10,.055,.13,.21,.28,.355,.407,.474]
    heights = [.64,.774,.915,1.086,1.278,1.371,1.467,1.545,1.627,1.701,1.754]
    widths = [1.48,1.46,1.41,1.32,1.19,1.24,1.35,1.38,1.25,1.17,1.03]
    fronts = [-.179,-.169,-.152,-.124,-.125,-.131,-.153,-.118,-.063,-.037,-.023]
    backs = [.251,.241,.229,.208,.138,.132,.158,.170,.155,.121,.104]
    old_front = [-.158,-.155,-.147,-.139,-.117,-.117,-.120,-.105,-.066,-.051,-.035]
    old_back = [.163,.159,.143,.122,.090,.092,.104,.105,.090,.063,.037]
    points, blends, sleeve_samples = [], [], []
    for point in source:
        x,y,z = point
        width = abs(x)
        scale = np.interp(z,levels,widths)
        front, back = np.interp(z,levels,fronts), np.interp(z,levels,backs)
        if male:
            scale += .17*smooth((z+.16)/.25)*(1-smooth((z-.32)/.10))
            front += .026*smooth((z-.138)/.062)*(1-smooth((z-.255)/.079))
            back += .027*smooth((z-.033)/.140)*(1-smooth((z-.28)/.113))
        a,b = np.interp(z,levels,old_front), np.interp(z,levels,old_back)
        y_fit = front+(y-a)*(back-front)/(b-a)
        collar = smooth((z-.393)/.056)
        y_fit = (1-collar)*y_fit+collar*(.046+y*1.10)
        torso = Vector((x*scale,y_fit,np.interp(z,levels,heights)))

        side = side_name(x)
        sign = 1 if x >= 0 else -1
        distance, radial = sleeve_coordinates(point)
        shoulder,elbow,wrist = (body.bones[side+bone] for bone in ('Arm','ForeArm','Hand'))
        upper, lower = elbow-shoulder, wrist-elbow
        bend = smooth((distance-.218)/.104)
        center = (shoulder+upper*(distance/.267)).lerp(elbow+lower*((distance-.267)/.253),bend)
        axis = upper.normalized().lerp(lower.normalized(),bend).normalized()
        outward = Vector((-axis.z*sign,0.,axis.x*sign)).normalized()
        radius = np.interp(distance,[0.,.15,.26,.49],[1.27,1.22,1.23,1.00])
        sleeve = center+outward*(radial*radius)
        sleeve.y += (y-np.interp(distance,[0.,.15,.28,.50],[.019,.009,-.005,-.039]))*radius
        blend = smooth((width-.114)/.086)*smooth((radial+.117)/.073)
        blend *= 1-smooth((z-.354)/.055)
        points.append(torso.lerp(sleeve,blend))
        blends.append(blend)
        sleeve_samples.append(Vector((sign*np.interp(distance,[0.,.267,.52],[.127,.331,.471]),y,z)))

    shell = [t for t in faces if max(blends[i] for i in t) < .27]
    torso_skin = [t for t in body.faces if max(abs(body.points[i].x) for i in t)<(.235 if male else .196)]
    skin = BVHTree.FromPolygons(body.points,torso_skin,all_triangles=True)
    points = fit_sections(points,shell,skin,np.linspace(1.195,1.702,55),
        lambda z: Vector((0,.037+.021*smooth((z-1.40)/.20),z)), lambda z: .018,
        lambda i,p: (1-blends[i])**3*smooth((p.z-1.203)/.081)*(1-smooth((p.z-1.669)/.029)),
        inward_limit=.025)
    points = fit_sleeves(points,faces,sleeve_samples,body,blends)
    for point in points:
        width,y,z = abs(point.x),point.y,point.z
        shoulder = smooth((width-.113)/.064)*(1-smooth((width-.225)/.081))
        shoulder *= smooth((z-1.558)/.089)*(1-smooth((z-1.673)/.036))
        point.z += (.032 if male else .013)*shoulder
        point.y += (y-.065)*.24*shoulder
        rear_shoulder = smooth((width-.071)/.035)*(1-smooth((width-.146)/.073))
        rear_shoulder *= smooth((y-.079)/.028)*smooth((z-1.609)/.044)*(1-smooth((z-1.687)/.037))
        point.y += .020*rear_shoulder
        point.z += .011*rear_shoulder
    return points, blends


def fit_trousers(source, faces, body, male):
    registered = []
    for x,y,z in source:
        leg = 1-smooth((z-.155)/.105)
        center = np.interp(z,[-.475,-.24,0.,.19],[.110,.104,.098,.085])
        width = .093+(abs(x)-center)*.95
        depth = np.interp(z,[-.475,-.24,0.,.19],[.046,.028,.004,-.004])
        target = np.interp(z,[-.475,-.24,0.,.19],[.044,.026,.013,.001])
        registered.append(Vector((x*(1-leg)+np.copysign(width,x)*leg,y+(target-depth)*leg,z)))
    points,_ = fit_bottom(registered,faces,body,male)
    for point in points:
        point.z -= .013*(1-smooth((point.z-.103)/.092))
    return points, None


def cap_transform(body):
    crown = body.xyz[(body.xyz[:,2]>1.865)&(body.xyz[:,2]<1.947)]
    front, back = crown[:,1].min(), crown[:,1].max()
    width = np.max(np.abs(crown[:,0]))
    matrix = np.diag([(width+.014)/.319,(back-front+.036)/.679,.265])
    return matrix, np.array([0.,(front+back)*.5,body.xyz[:,2].max()-.077+.138*.265])


def crown_room(z):
    return .019*smooth((z-.090)/.130)


def fit_cap(source, _faces, body, _male):
    matrix, center = cap_transform(body)
    points = np.array(source)@matrix.T+center
    points[:,2] += [crown_room(p.z) for p in source]
    return [Vector(p) for p in points], None


def cap_normals(source, indices, normals, body):
    matrix, _ = cap_transform(body)
    scales = np.tile(np.diag(matrix),(len(source),1))
    scales[:,2] += [(crown_room(p.z+.0001)-crown_room(p.z-.0001))/.0002 for p in source]
    normals = np.array(normals)/scales[indices]
    return normals/np.linalg.norm(normals,axis=1)[:,None]


def fit_shoes(source, _faces, body, _male):
    feet = {}
    for side,sign in [('Left',1),('Right',-1)]:
        foot,toe = (body.bones[side+name] for name in ('Foot','ToeBase'))
        skin = body.xyz[(sign*body.xyz[:,0]>.13)&(body.xyz[:,2]<.12)]
        feet[side] = foot,toe,skin[:,1].min()-.013,skin[:,1].max()+.011
    points = []
    for x,y,z in source:
        side = side_name(x)
        sign = 1 if x >= 0 else -1
        foot,toe,front,back = feet[side]
        center = np.interp(y,[-.478,-.30,-.14,.12,.48],[.176,.182,.184,.163,.157])
        width = np.interp(y,[-.478,-.31,-.14,.14,.48],[.45,.392,.355,.380,.350])
        x_fit = np.interp(y,[-.478,-.27,.12,.48],[toe.x+sign*.012,toe.x-sign*.009,foot.x,foot.x-sign*.005])
        y_fit = np.interp(y,[-.478,-.20,.10,.479],[front,toe.y-.005,foot.y+.009,back])
        z_fit = (z+.1467)*.405-.004
        toebox = 1-smooth((y+.073)/.144)
        width *= 1+.18*toebox
        z_fit += .026*smooth((z+.139)/.108)*toebox
        points.append(Vector((x_fit+(x-sign*center)*width,y_fit,z_fit)))
    return points, None


def bind_russia(part, position, source, body, allowed, arm):
    if part != 'Uniform':
        return bind_point(part,position,source,body,allowed,arm)
    x,y,z = position
    if source.z < -.055 and arm < .12:
        # The closed coat follows both thighs through the step, with a smooth
        # overlap at the middle seam so the fabric stays connected.
        thigh = .90*(1-smooth((z-.883)/.327))
        left = smooth((x+.105)/.210)
        return [('Hips',1-thigh),('LeftUpLeg',thigh*left),('RightUpLeg',thigh*(1-left))]
    distance, _ = sleeve_coordinates(source)
    width = np.interp(distance,[0.,.267,.52],[.127,.331,.471])
    shoulder = smooth((abs(source.x)-.090)/.052)*(1-smooth((distance-.12)/.14))
    shoulder *= smooth((source.z-.114)/.096)
    side = side_name(source.x)
    original = Vector((np.copysign(width,source.x),source.y,source.z))
    base = bind_point(part,position,original,body,allowed,arm)
    mesh = {name: value*(1-shoulder) for name,value in base}
    reach = smooth((distance+.030)/.195)
    joint = .29*4*reach*(1-reach)
    for name,value in [('Spine1',(1-joint)*(1-reach)),(side+'Shoulder',joint),(side+'Arm',(1-joint)*reach)]:
        mesh[name] = mesh.get(name,0.)+value*shoulder
    return sorted(mesh.items(),key=lambda pair:(-pair[1],pair[0]))[:4]


def fit_skirt_over_trousers(sex, _body):
    coat = bpy.data.objects[sex+' Uniform'].data
    trousers = bpy.data.objects[sex+' Bottom'].data
    reference = bpy.data.objects['Source Uniform'].data
    coat.calc_loop_triangles()
    trousers.calc_loop_triangles()
    reference.calc_loop_triangles()
    points = [v.co.copy() for v in coat.vertices]
    shell = [tuple(t.vertices) for t in coat.loop_triangles if max(points[i].z for i in t.vertices)<1.228]
    pants = BVHTree.FromPolygons([v.co for v in trousers.vertices],
                                [tuple(t.vertices) for t in trousers.loop_triangles],all_triangles=True)
    points = fit_sections(points,shell,pants,np.linspace(.643,1.207,47),
        lambda z: Vector((0,.041,z)),lambda z: .030+.012*(1-smooth((z-.87)/.22)),
        lambda i,p: 1-smooth((p.z-1.147)/.059),inward_limit=0.)
    # The source has a separate inner surface in the long coat. Keep it
    # inside the outward-facing fabric, including near the uneven hem.
    outward, direction, areas = [], np.zeros(len(points)), np.zeros(len(points))
    for tri in reference.loop_triangles:
        if max(points[i].z for i in tri.vertices)>1.244:
            continue
        center = sum((reference.vertices[i].co for i in tri.vertices),Vector())/3
        radial = Vector((center.x,center.y,0.))
        facing = tri.normal.dot(radial.normalized())
        if facing>.14:
            outward.append(tuple(tri.vertices))
        for i in tri.vertices:
            direction[i] += facing*tri.area
            areas[i] += tri.area
    outer = BVHTree.FromPolygons(points,outward,all_triangles=True)
    for i,point in enumerate(points):
        if areas[i]==0 or point.z>=1.224:
            continue
        lining = smooth((-direction[i]/areas[i]-.02)/.39)
        if lining<=0:
            continue
        radial = Vector((point.x,point.y-.041,0.)).normalized()
        hit = outer.ray_cast(point+radial*.32,-radial,.55)[0]
        if hit is None:
            continue
        back_center = smooth((point.y-.092)/.068)*(1-smooth((abs(point.x)-.026)/.070))
        thickness = .008+(.026+.014*back_center)*smooth((point.z-.647)/.041)
        need = max(0.,thickness+(point-hit).dot(radial))
        points[i] = point-radial*min(need,.061)*lining
    for vertex,point in zip(coat.vertices,points):
        vertex.co = point
    coat.update()
    smooth_uv_normals(coat)


if __name__ == '__main__':
    args = author_args(OUTPUT,BLEND,__doc__)
    fitters = {'Uniform':fit_coat,'Bottom':fit_trousers,'Hat':fit_cap,'Shoes':fit_shoes}
    author_outfit(args,FILES,fitters,bind_russia,cap_normals,fit_skirt_over_trousers)
