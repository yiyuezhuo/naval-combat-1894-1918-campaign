"""Bake the campaign's 5 degree close-up tiles. Requires numpy, h5py, opencv-python and pyshp.

python Tools/Campaign/bake_terrain.py GEBCO_2024_sub_ice_topo.nc ne_10m_rivers_lake_centerlines.zip ne_10m_lakes.zip

GEBCO Compilation Group (2024), GEBCO 2024 Grid, doi:10.5285/1c44ce99-0a0d-5f4f-e063-7086abc0ea0f.
Natural Earth 1:10m rivers and lakes. Generalized for simulation, not for navigation.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import gzip
from pathlib import Path
import struct
import zlib

import cv2
import h5py
import numpy as np
import shapefile

GEO = Path(__file__).resolve().parents[2] / 'Assets/StreamingAssets/Geography'
LEVELS = (240, 600, 1200)
ROWS_PER_PACK = 3
PAD = 60  # divisible by every sample step; filters never sample an artificial tile edge
SAMPLES = 1200


def coverage():
    """Use the exact same land mask as the runtime mesh, including small offshore islands."""
    with gzip.open(GEO / 'CoastalDetail.bytes') as f:
        for _ in range(72 * 36):
            v, i = struct.unpack('<ii', f.read(8))
            pts = np.frombuffer(f.read(v * 4), '<u2')
            f.read(i * 2)
            solid = v == 4 and i == 6 and np.all((pts == 0) | (pts == 65535))
            yield 2 if solid else 3 if v else 1  # ocean and land bits


def waterways(paths):
    cells = [[] for _ in range(72 * 36)]
    for path in paths:
        with shapefile.Reader(str(path)) as f:
            for rec in f.iterShapeRecords():
                kind = rec.record.featurecla
                rank = rec.record.scalerank
                if kind not in ('River', 'Lake', 'Alkaline Lake') or rank > 8:
                    continue
                xy = (np.array(rec.shape.points) + [180, -90]) * [240, -240]
                edges = list(rec.shape.parts) + [len(xy)]
                parts = [xy[i:j] for i, j in zip(edges, edges[1:])]
                left, top = np.floor((xy.min(axis=0) - PAD) / SAMPLES).astype(int)
                right, bottom = np.floor((xy.max(axis=0) + PAD) / SAMPLES).astype(int)
                for row in range(max(0, top), min(36, bottom + 1)):
                    for col in range(left, right + 1):
                        cells[row * 72 + col % 72].append((kind, rank, parts, col))
    return cells


def hydrography(image, features, row, size):
    water = np.zeros_like(image)
    lakes = np.zeros_like(image)
    for kind, rank, parts, col in features:
        if rank > (6 if size == LEVELS[0] else 8):
            continue
        origin = np.array([col, row]) * SAMPLES - PAD
        lines = [np.rint(((p - origin) * (size / SAMPLES) - .5) * 16).astype('i4') for p in parts]
        if kind == 'River':
            cv2.polylines(water, lines, False, 255 if rank < 4 else 150, 1, cv2.LINE_AA, 4)
        else:
            cv2.fillPoly(lakes, lines, 255, cv2.LINE_AA, 4)
    hit = water > 36
    image[hit] = 16 + water[hit] // 32
    hit = lakes > 36
    image[hit] = 24 + lakes[hit] // 32


def blur(a, radius):
    return cv2.GaussianBlur(a, (0, 0), radius)


def relief(z, features, row, size):
    h = np.maximum(z, 0)
    near, far = blur(h, .9), blur(h, 3.2)
    # Northwest light. Preserve subtle relief in flat terrain without lighting every small bump.
    y = (90 - row * 5) - (np.arange(len(h), dtype='f') + .5 - PAD * size // SAMPLES) * (5 / size)
    scale = 1 / np.maximum(.5, np.cos(np.deg2rad(y)))[:, None]
    def slope(b, k):
        dx = cv2.Sobel(b, cv2.CV_32F, 1, 0, scale=.125) * scale
        dy = cv2.Sobel(b, cv2.CV_32F, 0, 1, scale=.125)
        return (.61 * dx + .79 * dy) / np.sqrt(k * k + dx * dx + dy * dy)
    shade = slope(near, 74) * 10 + slope(far, 45) * 8 + np.clip((near - far) / 25, -5, 5)
    image = np.rint(7 + shade * .30).clip(0, 14).astype('u1')
    if features:
        hydrography(image, features, row, size)
    return image


def depths(z, size):
    # The first scale matches the overview. Add shallow-water bands near harbour scale.
    depth = blur(np.maximum(-z, 0), 1.32)
    first = 2 if size == LEVELS[0] else 0
    sea = np.full(z.shape, 32 + first * 8, 'u1')
    lo, hi = depth.min(), depth.max()
    thresholds = (20, 75, 200, 1000, 5000)
    for i in range(first, len(thresholds)):
        threshold = thresholds[i]
        if hi <= threshold:
            break
        if lo > threshold:
            sea.fill(40 + i * 8)
            continue
        band = blur((depth > threshold).astype('f'), 1.5)
        mask = band > .235
        sea[mask] = 32 + i * 8 + np.rint((band[mask] - .235) * 15).clip(0, 8).astype('u1')
    return sea


def encode(z, mode, features, row, size):
    pad = PAD * size // SAMPLES
    if size != SAMPLES:
        z = cv2.resize(z, (size + 2*pad,) * 2, interpolation=cv2.INTER_AREA)
    z = z.astype('f')
    # One extra texel on each side is the neighbouring tile's sample for bilinear filtering.
    crop = slice(pad - 1, -pad + 1)
    planes = []
    if mode & 1:
        planes.append(depths(z, size)[crop, crop])
    if mode & 2:
        planes.append(relief(z, features, row, size)[crop, crop])
    raw = b''.join(plane.tobytes() for plane in planes)
    encoder = zlib.compressobj(5, wbits=-15)
    return encoder.compress(raw) + encoder.flush()


def bake(grid, water, out, workers):
    cv2.setNumThreads(1)
    modes = list(coverage())
    out.mkdir(exist_ok=True, parents=True)
    with h5py.File(grid, 'r') as file, ThreadPoolExecutor(workers) as pool:
        dem = file['elevation']
        if dem.shape != (43200, 86400) or file['lon'][0] > -179.99 or file['lat'][0] > -89.99:
            raise ValueError('Expected a global 15 arc-second GEBCO grid, south to north')
        for part in range(36 // ROWS_PER_PACK):
            path = out / f'Terrain{part:02}.bytes'
            with path.open('wb') as dst:
                dst.write(struct.pack('<4siii', b'GCT1', part, ROWS_PER_PACK, len(LEVELS)))
                dst.write(struct.pack('<3i', *LEVELS))
                index = dst.tell()
                dst.write(bytes(72 * ROWS_PER_PACK * len(LEVELS) * 12))
                entries = []
                for row in range(part * ROWS_PER_PACK, (part + 1) * ROWS_PER_PACK):
                    end = (36 - row) * SAMPLES
                    start = end - SAMPLES
                    slab = dem[max(start - PAD, 0):end + PAD][::-1]
                    slab = np.pad(slab, ((max(0, end + PAD - 43200), max(0, PAD - start)), (0, 0)), 'edge')
                    slab = np.pad(slab, ((0, 0), (PAD, PAD)), 'wrap')

                    def tile(col):
                        z = slab[:, col*SAMPLES:(col+1)*SAMPLES+2*PAD]
                        i = row * 72 + col
                        return [encode(z, modes[i], water[i], row, size) for size in LEVELS]

                    for col, levels in enumerate(pool.map(tile, range(72))):
                        for data in levels:
                            entries.append((dst.tell(), len(data), modes[row*72 + col]))
                            dst.write(data)
                    print('Row', row, 'complete, pack bytes', dst.tell(), flush=True)
                    del slab
                dst.seek(index)
                for entry in entries:
                    dst.write(struct.pack('<iii', *entry))


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('grid', type=Path)
    cli.add_argument('rivers', type=Path)
    cli.add_argument('lakes', type=Path)
    cli.add_argument('--out', type=Path, default=GEO/'Terrain')
    cli.add_argument('--workers', type=int, default=4)
    args = cli.parse_args()
    bake(args.grid, waterways([args.rivers, args.lakes]), args.out, args.workers)
