import struct
import tempfile
import unittest
from pathlib import Path

import numpy as np

from bake_port_regions import boundaries, fast_march, read_sea, write_owners


class PortRegionTests(unittest.TestCase):
    def test_kanmon_connects_both_entrances_without_rounding_kyushu(self):
        sea, scale = read_sea()

        def cell(lon, lat):
            return int((lon + 180) * scale), int((90 - lat) * scale)

        west, north = cell(130.72, 34.11)
        east, south = cell(131.22, 33.83)
        local = sea[north:south + 1, west:east + 1].copy()
        local[:, [0, -1]] = 0  # A local window must not wrap like the world map.
        x, y = cell(130.82, 34.04)
        self.assertTrue(local[y - north, x - west])
        owner = fast_march(local, np.array([[x - west + .5, y - north + .5]]), scale)
        x, y = cell(131.15, 33.91)
        self.assertEqual(owner[y - north, x - west], 0)

    def test_baked_ocean_stops_at_both_polar_limits(self):
        sea, scale = read_sea()
        polar_rows = int((90 - 66.5) * scale)
        self.assertFalse(sea[:polar_rows].any())
        self.assertFalse(sea[-polar_rows:].any())
        self.assertTrue(sea[polar_rows].any())
        self.assertTrue(sea[-polar_rows - 1].any())

    def test_owner_rows_preserve_land_port_zero_and_exclusive_run_ends(self):
        owner = np.array([[-1, 0, 0, 1], [1, 1, 1, 1]], np.int16)
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'owners.bytes'
            write_owners(owner, [{'name': 'A'}, {'name': 'B'}], path)
            with path.open('rb') as f:
                self.assertEqual(struct.unpack('<3i', f.read(12)), (4, 2, 2))
                self.assertEqual(f.read(6), b'\x01\x00A\x01\x00B')
                for expected in [[(1, -1), (3, 0), (4, 1)], [(4, 1)]]:
                    count, = struct.unpack('<H', f.read(2))
                    self.assertEqual(list(struct.iter_unpack('<Hh', f.read(4 * count))), expected)
                self.assertEqual(f.read(), b'')

    def test_open_ocean_has_no_repeated_teeth(self):
        sea = np.ones((180, 360), np.uint8)
        starts = np.array([[120.5, 55.5], [210.5, 55.5]])
        owner = fast_march(sea, starts, 1)
        for row in owner[20:160]:
            self.assertEqual(np.count_nonzero(row != np.roll(row, 1)), 2)
            self.assertEqual(row[164], 0)
            self.assertEqual(row[166], 1)

    def test_peninsula_and_corner_block_propagation(self):
        sea = np.zeros((24, 48), np.uint8)
        sea[4:21, 4:43] = 1
        sea[4:18, 20] = 0
        sea[21, 43] = 1  # Touches the main sea at just one corner.
        owner = fast_march(sea, np.array([[19.5, 6.5], [30.5, 6.5]]), 1)
        self.assertEqual(owner[6, 21], 1)
        self.assertEqual(owner[6, 18], 0)
        self.assertEqual(owner[21, 43], -1)
        self.assertTrue(np.all(owner[sea == 0] == -1))

    def test_adjacency_requires_a_shared_side_and_wraps_at_date_line(self):
        owner = np.full((7, 12), -1, np.int16)
        owner[3, 3:5] = [0, 1]
        owner[4, 5] = 2
        owner[2, 0], owner[2, -1] = 3, 4
        _, pairs = boundaries(owner, 1)
        self.assertEqual(pairs, [(0, 1), (3, 4)])


if __name__ == '__main__':
    unittest.main()
