"""Bake port sea regions and their shared-edge adjacency from the navigable ocean.

First-order multi-source Fast Marching on the spherical chart. Requires numpy,
numba and Shapely. Costs are nautical miles (time at a common speed scales them
uniformly). Port geometry is static, so this runs only when rebuilding the map.
"""
import csv
import gzip
import heapq
import math
import struct
from pathlib import Path

import numpy as np
import shapely
from numba import njit

OUT = Path(__file__).resolve().parents[2] / 'Assets/StreamingAssets/Geography'


def read_sea():
    with gzip.open(OUT / 'SeaLanes.bytes', 'rb') as f:
        width, height, scale, _, _ = struct.unpack('<5i', f.read(20))
        sea = np.unpackbits(np.frombuffer(f.read(width * height // 8), np.uint8),
                            bitorder='little').reshape(height, width)
    return sea, scale


def entrances(ports, scale, sea):
    starts = []
    for port in ports:
        # Match WorldSeaChart.Approach, including its nearest-water tie order.
        x = float((np.float32(port['approachLongitude']) + np.float32(180)) * scale)
        y = float((np.float32(90) - np.float32(port['approachLatitude'])) * scale)
        col, row = math.floor(x), math.floor(y)
        if not sea[row, col]:
            candidates = [(i + .5, j + .5) for j in range(row - 8, row + 9)
                          for i in range(col - 8, col + 9)
                          if 0 <= j < sea.shape[0] and sea[j, i % sea.shape[1]]]
            if not candidates:
                raise ValueError('No sea entrance for ' + port['name'])
            x, y = min(candidates, key=lambda p: (x-p[0])**2 + (y-p[1])**2)
        starts.append((x % sea.shape[1], y))
    return np.array(starts)


@njit
def upwind(horizontal, vertical, dx, dy):
    # Solve ((T-a)/dx)^2 + ((T-b)/dy)^2 = 1 using only upwind samples.
    one_axis = min(horizontal + dx, vertical + dy)
    if one_axis <= max(horizontal, vertical):
        return one_axis
    xx, yy = dx * dx, dy * dy
    delta = horizontal - vertical
    root = dx * dy * math.sqrt(max(0., xx + yy - delta*delta))
    return horizontal + (root - xx * delta) / (xx + yy)


@njit
def fast_march(sea, starts, scale):
    height, width = sea.shape
    dy = 3440.065 * math.pi / (180 * scale)
    dx = dy * np.sin((np.arange(height) + .5) * math.pi / height)
    times = np.full(sea.shape, np.inf)
    owner = np.full(sea.shape, -1, np.int16)
    accepted = np.zeros(sea.shape, np.uint8)
    heap = []
    for port, (x, y) in enumerate(starts):
        i, j = int(x), int(y)
        t = math.hypot((i+.5-x)*dx[j], (j+.5-y)*dy)
        times[j, i], owner[j, i] = t, port
        heap.append((t, port, j*width+i))
    heapq.heapify(heap)

    while heap:
        t, port, cell = heapq.heappop(heap)
        row, col = divmod(cell, width)
        if accepted[row, col] or owner[row, col] != port or times[row, col] != t:
            continue
        accepted[row, col] = 1
        for j, i in ((row, (col-1) % width), (row, (col+1) % width),
                     (row-1, col), (row+1, col)):
            if j < 0 or j >= height or not sea[j, i] or accepted[j, i]:
                continue
            # Only combine samples belonging to this same advancing front.
            horizontal, vertical = np.inf, np.inf
            for k in ((i-1) % width, (i+1) % width):
                if accepted[j, k] and owner[j, k] == port:
                    horizontal = min(horizontal, times[j, k])
            for k in (j-1, j+1):
                if 0 <= k < height and accepted[k, i] and owner[k, i] == port:
                    vertical = min(vertical, times[k, i])
            trial = upwind(horizontal, vertical, dx[j], dy)
            if trial < times[j, i] or (trial == times[j, i] and port < owner[j, i]):
                times[j, i], owner[j, i] = trial, port
                heapq.heappush(heap, (trial, port, j*width+i))
    return owner


def boundaries(owner, scale):
    height, width = owner.shape
    sections, neighbors = [], set()

    def crossings(a, b):
        y, x = np.where((a >= 0) & (b >= 0) & (a != b))
        pairs = np.sort(np.column_stack((a[y, x], b[y, x])), axis=1)
        neighbors.update(map(tuple, np.unique(pairs, axis=0)))
        return y, x

    for start in range(0, height, 128):
        slab = owner[start:start+128]
        y, x = crossings(slab, np.roll(slab, 1, axis=1))
        seam = x == 0
        y, x = np.r_[y, y[seam]] + start, np.r_[x, x[seam] + width]
        sections.append(np.stack((np.column_stack((x,y)), np.column_stack((x,y+1))), axis=1))
        end = min(start+128, height-1)
        y, x = crossings(owner[start:end], owner[start+1:end+1])
        y += start+1
        sections.append(np.stack((np.column_stack((x,y)), np.column_stack((x+1,y))), axis=1))

    segments = shapely.linestrings(np.concatenate(sections))
    lines = shapely.line_merge(shapely.multilinestrings(segments))
    paths = []
    for line in shapely.get_parts(lines):
        points = np.asarray(line.coords)
        mid = (points[1:]+points[:-1])*.5
        geo = np.vstack((points[0], mid, points[-1])) * [1/scale, -1/scale] + [-180, 90]
        paths.append(np.asarray(shapely.LineString(geo).simplify(.7/scale).coords, dtype='<f4'))
    return paths, sorted(neighbors)


def write_owners(owner, ports, path):
    # Store the end column (exclusive) and port index for each horizontal run.
    height, width = owner.shape
    with path.open('wb') as f:
        f.write(struct.pack('<3i', width, height, len(ports)))
        for port in ports:
            name = port['name'].encode('utf-8')
            f.write(struct.pack('<H', len(name)) + name)
        for row in owner:
            ends = np.r_[np.flatnonzero(row[1:] != row[:-1]) + 1, width]
            runs = np.empty(len(ends), dtype=[('end', '<u2'), ('port', '<i2')])
            runs['end'], runs['port'] = ends, row[ends - 1]
            f.write(struct.pack('<H', len(runs)) + runs.tobytes())


def bake():
    with (OUT / 'Ports.csv').open(encoding='utf-8-sig') as f:
        ports = list(csv.DictReader(f))
    sea, scale = read_sea()
    starts = entrances(ports, scale, sea)
    owner = fast_march(sea, starts, scale)
    assert np.array_equal(owner[starts[:, 1].astype(int), starts[:, 0].astype(int)], np.arange(len(ports)))
    assert np.count_nonzero(owner >= 0) == np.count_nonzero(sea)
    write_owners(owner, ports, OUT / 'PortRegionOwners.bytes')
    paths, neighbors = boundaries(owner, scale)
    with (OUT / 'PortRegions.bytes').open('wb') as f:
        f.write(struct.pack('<i', len(paths)))
        for path in paths:
            f.write(struct.pack('<i', len(path)))
            f.write(path.tobytes())
    with (OUT / 'PortNeighbors.csv').open('w', encoding='utf-8', newline='') as f:
        writer = csv.writer(f, lineterminator='\n')
        writer.writerow(('port', 'neighbor'))
        writer.writerows((ports[a]['name'], ports[b]['name']) for a, b in neighbors)
    print(f'{len(paths)} boundary paths, {len(neighbors)} port pairs')


if __name__ == '__main__':
    bake()
