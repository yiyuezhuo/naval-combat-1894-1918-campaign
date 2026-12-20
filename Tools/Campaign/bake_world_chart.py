"""Bake the Campaign 2 chart and water graph from the project's Natural Earth coastline.
Run with Python, numpy, scipy, Pillow, opencv-python and pyshp. Coordinates start at NW.
"""
from pathlib import Path
import gzip
import struct

import cv2
import numpy as np
import shapefile
from PIL import Image
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'Assets/StreamingAssets/Geography'
SOURCE = ROOT / 'Assets/StreamingAssets/NavalCombat/Coastlines/ne_10m_coastline.shp'
SCALE = 32
W, H = 360 * SCALE, 180 * SCALE
POLAR_LIMIT = 66.5  # Both hemispheres, in degrees from the equator.


def ocean_mask():
    # Cross the vector segments along meridians, starting in Arctic water.
    flips = np.zeros((H + 1, W), np.uint8)
    for shape in shapefile.Reader(str(SOURCE)).iterShapes():
        ends = list(shape.parts) + [len(shape.points)]
        for a, b in zip(ends, ends[1:]):
            points = np.asarray(shape.points[a:b])
            for (x, y), (u, v) in zip(points[:-1], points[1:]):
                if x > u:
                    x, y, u, v = u, v, x, y
                lo = max(0, int(np.ceil((x + 180) * SCALE - .5)))
                hi = min(W, int(np.ceil((u + 180) * SCALE - .5)))
                if hi <= lo:
                    continue
                cols = np.arange(lo, hi)
                lat = y + (v - y) * (((cols + .5) / SCALE - 180 - x) / (u - x))
                rows = np.ceil((90 - lat) * SCALE - .5).astype(int)
                flips[rows, cols] ^= 1
    land = np.bitwise_xor.accumulate(flips[:-1], axis=0)
    water = land == 0
    # A thin island can lie between two water-cell centres. Reserve every cell
    # crossed by the actual shoreline as a coastal margin for the route solver.
    for shape in shapefile.Reader(str(SOURCE)).iterShapes():
        ends = list(shape.parts) + [len(shape.points)]
        for a, b in zip(ends, ends[1:]):
            points = np.asarray(shape.points[a:b])
            cells = np.column_stack(((points[:, 0] + 180) * SCALE, (90 - points[:, 1]) * SCALE)).astype(np.int32)
            cv2.polylines(land, [cells], False, 1, 1, cv2.LINE_8)
    # Retain the original sea cells inside narrow entrances where the offshore
    # margin would isolate an otherwise connected bay or strait.
    for west, south, east, north in [(144.53, -38.37, 144.79, -38.23),
                                      (-75.3, -54.1, -68.2, -52.2),
                                      (132.37, 34.07, 132.61, 34.28)]:
        area = np.s_[int((90-north)*SCALE):int((90-south)*SCALE)+1,
                     int((180+west)*SCALE):int((180+east)*SCALE)+1]
        land[area] = ~water[area]
    # These continuous waterways are narrower than one chart cell in places.
    # Use a four-connected centreline so both routing and sea regions can cross.
    fairways = [
        [(28.99, 40.98), (29.01, 41.02), (29.04, 41.05), (29.05, 41.09),
         (29.08, 41.12), (29.06, 41.15), (29.09, 41.18), (29.14, 41.23)],
        [(26.16, 40.00), (26.27, 40.05), (26.36, 40.12), (26.40, 40.15),
         (26.38, 40.18), (26.43, 40.22), (26.60, 40.31), (26.72, 40.40)],
        [(32.31, 31.30), (32.31, 31.18), (32.32, 30.86), (32.34, 30.74),
         (32.31, 30.59), (32.33, 30.52), (32.43, 30.42), (32.50, 30.33),
         (32.57, 30.23), (32.57, 30.04), (32.57, 29.91)],
        # Kanmon Strait: south of Hikoshima, then northeast past Moji into Suo-nada.
        [(130.84, 34.03), (130.87, 33.96), (130.88, 33.93), (130.91, 33.91),
         (130.93, 33.91), (130.94, 33.94), (130.96, 33.955), (130.98, 33.966),
         (131.00, 33.973), (131.04, 33.96)],
    ]
    for fairway in fairways:
        cells = np.array([((lon + 180) * SCALE, (90 - lat) * SCALE)
                          for lon, lat in fairway], np.int32)
        cv2.polylines(land, [cells], False, 0, 1, cv2.LINE_4)
    return water, land == 0


def chart(water):
    # Chart colours and shore shading are derived from the same mask used for navigation.
    cover = cv2.resize(water.astype(np.float32), (4096, 2048), interpolation=cv2.INTER_AREA)
    sea = (cover > .5).astype(np.uint8)
    depth = cv2.distanceTransform(sea, cv2.DIST_L2, 3)
    inland = cv2.distanceTransform(1 - sea, cv2.DIST_L2, 3)
    def ramp(a, b, t):
        return np.array(a) + (np.array(b) - a) * t[:, :, None]
    ocean = ramp((77, 127, 135), (32, 73, 89), 1 - np.exp(-depth / 13))
    land = ramp((221, 210, 173), (171, 169, 137), 1 - np.exp(-inland / 12))
    color = land + (ocean - land) * cover[:, :, None]
    Image.fromarray(color.astype(np.uint8)).save(OUT / 'AdmiraltyChart.png')


def graph(water):
    polar_rows = int((90 - POLAR_LIMIT) * SCALE)
    water[:polar_rows] = False
    water[H - polar_rows:] = False
    # Keep just connected ocean. Merge components touching across the date line.
    labels, _ = ndimage.label(water)
    pacific = int(labels[H // 2, 0])
    assert pacific != 0, 'Open-ocean seed on the equator must be navigable'
    open_ids = {pacific}
    pairs = np.unique(np.stack([labels[:, 0], labels[:, -1]], axis=1), axis=0)
    while True:
        before = len(open_ids)
        for a, b in pairs:
            if a and b and (a in open_ids or b in open_ids):
                open_ids.update((a, b))
        if before == len(open_ids):
            break
    navigable = np.isin(labels, list(open_ids))
    del labels
    # Disjoint square water tiles. Offshore tiles can be 2 degrees across,
    # while the cells in a narrow harbour can be as small as 1/32 degree.
    eligible = navigable.copy()
    owner = np.full((H, W), -1, np.int32)
    chunks = []
    count = 0
    for size in (64, 32, 16, 8, 4, 2, 1):
        rows, cols = np.where(eligible.reshape(H//size, size, W//size, size).all(axis=(1, 3)))
        xs, ys = cols * size, rows * size
        ids = np.arange(count, count + len(xs), dtype=np.int32)
        for dy in range(size):
            for dx in range(size):
                owner[ys + dy, xs + dx] = ids
                eligible[ys + dy, xs + dx] = False
        chunks.append(np.column_stack((xs, ys, np.full(len(xs), size))).astype('<u2'))
        count += len(xs)
    nodes = np.concatenate(chunks)
    # Connect tiles sharing a side. Corner-only contacts cannot be sailed through.
    all_pairs = []
    def add_edges(a, b):
        mask = (a != b) & (a >= 0) & (b >= 0)
        x, y = a[mask].astype(np.int64), b[mask].astype(np.int64)
        all_pairs.append(np.unique(np.minimum(x, y) * count + np.maximum(x, y)))
    for row in range(0, H, 64):
        slab = owner[row:row + 64]
        add_edges(slab, np.roll(slab, 1, axis=1))
        end = min(row + 64, H - 1)
        add_edges(owner[row:end], owner[row + 1:end + 1])
    edges = np.unique(np.concatenate(all_pairs))
    edge_data = np.column_stack((edges // count, edges % count)).astype('<i4')
    with (OUT / 'SeaLanes.bytes').open('wb') as raw, gzip.GzipFile(fileobj=raw, mode='wb', mtime=0) as f:
        f.write(struct.pack('<5i', W, H, SCALE, count, len(edges)))
        f.write(np.packbits(navigable, bitorder='little').tobytes())
        f.write(nodes.tobytes())
        f.write(edge_data.tobytes())
        f.write(struct.pack('<f', POLAR_LIMIT))
    print(f'{count} sea tiles, {len(edges)} shared edges')


if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    display, navigable = ocean_mask()
    chart(display)
    graph(navigable)
