"""Triangulate Natural Earth land in five-degree tiles for the close-up chart.
Requires pyshp, numpy and Shapely 2.1+. Shared coordinates match bake_world_chart.
"""
import gzip
import struct

import numpy as np
import shapefile
import shapely
from shapely.geometry import LineString, box
from shapely.ops import polygonize, unary_union

from bake_world_chart import SOURCE, OUT


def coastline_index():
    lines, edges = [], []
    for shape in shapefile.Reader(str(SOURCE)).iterShapes():
        parts = list(shape.parts) + [len(shape.points)]
        for a, b in zip(parts, parts[1:]):
            p = np.round(shape.points[a:b], 7)
            edges.append(np.column_stack((p[:-1], p[1:])))
            for i in range(0, len(p) - 1, 128):
                lines.append(LineString(p[i:i+129]))
    tree = shapely.STRtree(lines)
    edges = np.concatenate(edges)
    xmin = np.minimum(edges[:, 0], edges[:, 2])
    xmax = np.maximum(edges[:, 0], edges[:, 2])
    strips = [edges[(xmin < x + 1) & (xmax >= x)] for x in range(-180, 180)]

    def is_land(point):
        x, y = point.x, point.y
        a, b, c, d = strips[int(np.floor(x)) + 180].T
        hit = (a > x) != (c > x)
        crossing_y = b[hit] + (d[hit] - b[hit]) * (x - a[hit]) / (c[hit] - a[hit])
        return np.count_nonzero(crossing_y > y) % 2

    return lines, tree, is_land


def bake():
    lines, tree, is_land = coastline_index()
    with (OUT / 'CoastalDetail.bytes').open('wb') as raw, gzip.GzipFile(fileobj=raw, mode='wb', mtime=0) as f:
        for top in range(90, -90, -5):
            for left in range(-180, 180, 5):
                bounds = box(left, top - 5, left + 5, top)
                cuts = [lines[i].intersection(bounds) for i in tree.query(bounds)]
                faces = polygonize(unary_union([bounds.boundary] + cuts)) if cuts else [bounds]
                triangles = []
                for face in faces:
                    if not is_land(face.representative_point()):
                        continue
                    face = face.simplify(.0015, preserve_topology=True)
                    triangulated = shapely.constrained_delaunay_triangles(face)
                    coords = shapely.get_coordinates(triangulated)
                    if coords.size:
                        triangles.append(coords.reshape(-1, 4, 2)[:, :3])
                if not triangles:
                    f.write(struct.pack('<ii', 0, 0))
                    continue
                points = np.concatenate(triangles).reshape(-1, 2)
                points[:, 0] = (points[:, 0] - left) / 5
                points[:, 1] = (top - points[:, 1]) / 5
                vertices, order = np.unique(np.rint(points * 65535).clip(0, 65535).astype('<u2'), axis=0, return_inverse=True)
                assert len(vertices) < 65536
                indices = order.reshape(-1, 3)
                a, b, c = vertices[indices].astype(float).transpose(1, 0, 2)
                ab, ac = b - a, c - a
                reverse = ab[:, 0] * ac[:, 1] - ab[:, 1] * ac[:, 0] < 0
                indices[reverse] = indices[reverse][:, [0, 2, 1]]
                f.write(struct.pack('<ii', len(vertices), indices.size))
                f.write(vertices.tobytes())
                f.write(indices.astype('<u2').tobytes())


if __name__ == '__main__':
    bake()

