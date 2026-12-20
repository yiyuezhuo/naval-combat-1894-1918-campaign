"""Fit the standalone WhiteWolfDog dress to the neutral UMA3 body."""

import heapq
import sys
from pathlib import Path

import numpy as np
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_high_priest_white import author_args, author_dress
from author_rose_dress import ROOT, fit_bodice, fit_clearance, smooth, source_components

OBJECT = 'White_Wolf_Dog_Dress'
OUTPUT = ROOT / '.artifacts/wardrobe/WardrobeBatch/White_Wolf_Dog'
CENTER_X = .273


def register(point, rig, sleeve):
    source_x, y, z = point
    x = source_x - CENTER_X
    width = abs(x)
    side = 'Left' if x >= 0 else 'Right'
    sign = 1 if x >= 0 else -1
    height = np.interp(z, [-.313, -.23, -.13, -.04, .056, .091, .132, .164, .194, .215, .238],
                       [.15, .34, .61, .85, 1.10, 1.22, 1.345, 1.48, 1.585, 1.663, 1.731])
    scale_x = np.interp(z, [-.313, .041, .090, .119, .147, .177, .210, .238],
                        [2.87, 3.0, 3.18, 3.37, 3.38, 3.10, 3.01, 3.05])
    scale_y = np.interp(z, [-.313, .02, .088, .124, .165, .195, .220, .238],
                        [2.80, 3.40, 3.86, 3.09, 3.55, 3.24, 3.01, 3.24])
    source_center = np.interp(z, [-.313, .041, .078, .105, .144, .170, .207, .238],
                              [-.073, -.075, -.088, -.101, -.101, -.097, -.088, -.080])
    target_center = np.interp(z, [-.313, .041, .100, .151, .192, .238],
                              [.082, .053, .025, .036, .047, .061])
    torso = Vector((x * scale_x, (y - source_center) * scale_y + target_center, height))

    # Shoulder lacing, upper band, and sleeve use a continuous arm transform.
    source_shoulder = Vector((.054, -.086, .195))
    axis = Vector((.75, 0., -.662)).normalized()
    across_source = Vector((-axis.z, 0., axis.x))
    relative = Vector((width, y, z)) - source_shoulder
    along = relative.dot(axis)
    at_elbow, at_wrist = .078, .158
    shoulder, elbow, wrist = (rig.data.bones[side + part].head_local
                             for part in ('Arm', 'ForeArm', 'Hand'))
    upper, lower = elbow - shoulder, wrist - elbow
    transition = smooth((along - at_elbow + .021) / .042)
    center = (shoulder + upper * (along / at_elbow)).lerp(
        elbow + lower * ((along - at_elbow) / (at_wrist - at_elbow)), transition)
    direction = upper.normalized().lerp(lower.normalized(), transition)
    across = Vector((-direction.z * sign, 0., direction.x * sign)).normalized()
    radial = relative.dot(across_source)
    # The long hanging point is below the arm axis and drapes down from the cuff.
    hang = smooth((-radial - .033) / .080)
    arm = center + across * ((radial + .004) * 2.86 * (1 - .15 * hang))
    arm.y += (y - np.interp(along, [0., at_elbow, at_wrist], [-.086, -.090, -.090])) * 3.40
    return torso.lerp(arm, sleeve), sleeve, along - at_elbow + .089, side


def sleeve_factors(source, faces, shell):
    # Use connected UV islands as seeds. A coordinate-only transition through
    # the hanging part of a sleeve would pull it partly with the waist.
    lookup = {}
    welded = {i: lookup.setdefault(tuple(round(v, 5) for v in source[i]), i) for i in sorted(shell)}
    edges = {i: {} for i in lookup.values()}
    islands = {i: set() for i in shell}
    for face in faces:
        if face[0] not in shell:
            continue
        for i, j in zip(face, (*face[1:], face[0])):
            islands[i].add(j)
            islands[j].add(i)
            a, b = welded[i], welded[j]
            edges[a][b] = edges[b][a] = (source[a] - source[b]).length

    arm, body = set(), set()
    remaining = set(shell)
    while remaining:
        group = [remaining.pop()]
        for i in group:
            neighbors = remaining & islands[i]
            group.extend(neighbors)
            remaining.difference_update(neighbors)
        x, y, z = np.median([source[i] for i in group], axis=0)
        width = abs(x - CENTER_X)
        if (width > .101 and -.123 < y < -.058 and -.075 < z < .159
                and max(source[i].z for i in group) > .042):
            arm.update(welded[i] for i in group)
        elif width < .039 or z < -.106 or y > -.046:
            body.update(welded[i] for i in group)

    def distances(seeds):
        result = dict.fromkeys(seeds, 0.)
        queue = [(0., i) for i in seeds]
        heapq.heapify(queue)
        while queue:
            distance, i = heapq.heappop(queue)
            if distance != result[i]:
                continue
            for j, edge in edges[i].items():
                candidate = distance + edge
                if candidate < result.get(j, float('inf')):
                    result[j] = candidate
                    heapq.heappush(queue, (candidate, j))
        return result

    arm_distance, body_distance = distances(arm), distances(body)
    return {i: smooth(.5 + (body_distance[k] - arm_distance[k]) / .080)
            for i, k in welded.items()}


def fit_dress(source, faces, rig, torso, skin):
    components = list(source_components(source, faces))
    shell = set(max(components, key=len))
    factors = sleeve_factors(source, faces, shell)
    registration = [register(p, rig, factors.get(i, 0.)) for i, p in enumerate(source)]
    sleeves = {i for i, row in enumerate(registration) if row[1] > .50}
    bodice = {i for i in shell - sleeves if source[i].z > .127}
    front_panel = {i for ids in components if max(source[i].z for i in ids) < .11
                   and min(source[i].z for i in ids) < -.30 for i in ids}
    main_faces = [f for f in faces if all(i in bodice for i in f)]
    fitted = [row[0] for row in registration]
    for _ in range(2):
        fitted = fit_bodice(fitted, main_faces, source, bodice, sleeves, torso)
    for i, point in enumerate(fitted):
        x, y, z = point
        if i in sleeves:
            _, sleeve, along, side = registration[i]
            elbow = rig.data.bones[side + 'ForeArm'].head_local
            outward = Vector((1 if x > 0 else -1, 0., 1.)).normalized()
            ease = smooth(sleeve) * (1 - smooth(abs(along - .089) / .045))
            point.y += (y - elbow.y) * .22 * ease
            point += outward * ((point - elbow).dot(outward) * .14 * ease)
            continue
        seat = (smooth((y - .074) / .084) * (1 - smooth((abs(x) - .13) / .14))
                * smooth((z - .71) / .21) * (1 - smooth((z - 1.13) / .135)))
        front = (smooth((.025 - y) / .085) * (1 - smooth((abs(x) - .19) / .10))
                 * smooth((z - .41) / .29) * (1 - smooth((z - .97) / .21)))
        point.y += .047 * seat - (.075 if i in front_panel else .048) * front
    return fit_clearance(fitted, skin, faces, minimum_gap=.008), registration, bodice


def skirt_follow(point, default):
    x, y, z = point
    front = smooth((.045 - y) / .17) * (1 - smooth((abs(x) - .20) / .16))
    return max(default, .78 * front * smooth((1.20 - z) / .32))


if __name__ == '__main__':
    author_dress(author_args('WhiteWolfDog.glb', OUTPUT, OBJECT, __doc__),
                 output=OUTPUT, object_name=OBJECT, display_name='White Wolf Dog Dress',
                 split_x=.04, face_count=7344, fit=fit_dress, skirt_follow=skirt_follow)
