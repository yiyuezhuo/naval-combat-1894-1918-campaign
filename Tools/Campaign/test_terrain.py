"""Read all chart tiles, checking payloads and bilinear gutters across packs and the date line."""
import struct
import unittest
import zlib
import numpy as np

from bake_terrain import GEO, LEVELS, ROWS_PER_PACK, coverage


class TerrainTest(unittest.TestCase):
    def test_packs(self):
        modes = list(coverage())
        bottom = {}
        compared = different = max_delta = 0
        for pack in range(36 // ROWS_PER_PACK):
            with (GEO / 'Terrain' / f'Terrain{pack:02}.bytes').open('rb') as f:
                self.assertEqual(struct.unpack('<4s6i', f.read(28)), (b'GCT1', pack, ROWS_PER_PACK, 3, *LEVELS))
                entries = list(struct.iter_unpack('<iii', f.read(72 * ROWS_PER_PACK * 3 * 12)))
                for local, (offset, length, planes) in enumerate(entries):
                    col = local // 3 % 72
                    row = pack * ROWS_PER_PACK + local // (72 * 3)
                    size = LEVELS[local % 3]
                    self.assertEqual(planes, modes[row*72 + col])
                    self.assertEqual(offset, f.tell())
                    raw = zlib.decompress(f.read(length), -15)
                    image = np.frombuffer(raw, dtype='u1').reshape(2 if planes == 3 else 1, size+2, size+2)
                    if not col and local % 3 == 0:
                        first, right = {}, {}
                    for plane in (1, 2):
                        tag = (size, plane)
                        if not (planes & plane):
                            right.pop(tag, None)
                            bottom.pop((col, tag), None)
                            continue
                        tile = image[0 if plane == 1 else -1]
                        self.assertLessEqual(tile.max(), 72 if plane == 1 else 31)
                        if plane == 1:
                            self.assertGreaterEqual(tile.min(), 32)
                        # Rounding relief and water coverage can change the last palette step.
                        pairs = [(right.get(tag), tile[:, :2]), (bottom.get((col, tag)), tile[:2])]
                        if not col:
                            first[tag] = tile[:, :2].copy()
                        if col == 71:
                            pairs.append((first.get(tag), tile[:, -2:]))
                        for previous, edge in pairs:
                            if previous is not None:
                                if not np.array_equal(previous, edge):
                                    different += np.count_nonzero(previous != edge)
                                    max_delta = max(max_delta, int(np.abs(previous.astype('i2') - edge).max()))
                                compared += edge.size
                        bottom[col, tag] = tile[-2:].copy()
                        right[tag] = tile[:, -2:].copy()
                self.assertEqual(f.read(1), b'')
        print('Different gutter samples:', different, 'of', compared, 'maximum palette delta:', max_delta)
        self.assertLess(different / compared, .0001)
        self.assertLessEqual(max_delta, 1)


if __name__ == '__main__':
    unittest.main()
