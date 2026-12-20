using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Campaign3
{
    internal sealed class PortRegionOwners
    {
        readonly int width;
        readonly ushort[][] ends;
        readonly short[][] owners;
        readonly ChartPort[] ports;
        readonly float polarLimit;

        public PortRegionOwners(byte[] bytes, Dictionary<string, ChartPort> byName, float polarLimit)
        {
            this.polarLimit = polarLimit;
            using var reader = new BinaryReader(new MemoryStream(bytes));
            width = reader.ReadInt32();
            int height = reader.ReadInt32();
            ports = new ChartPort[reader.ReadInt32()];
            for (int i = 0; i < ports.Length; i++)
                ports[i] = byName[Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()))];
            ends = new ushort[height][];
            owners = new short[height][];
            for (int row = 0; row < height; row++)
            {
                int count = reader.ReadUInt16();
                ends[row] = new ushort[count];
                owners[row] = new short[count];
                for (int i = 0; i < count; i++)
                {
                    ends[row][i] = reader.ReadUInt16();
                    owners[row][i] = reader.ReadInt16();
                }
            }
            LocateRegionCenters();
        }

        // Average the owned water cells, then snap the result back into its region.
        // Use the port's meridian so a region spanning the date line stays together.
        void LocateRegionCenters()
        {
            var sums = new Vector2[ports.Length];
            var weights = new float[ports.Length];
            var best = new float[ports.Length];
            float cell = 360f / width;
            for (int i = 0; i < ports.Length; i++)
            {
                best[i] = float.PositiveInfinity;
                ports[i].RegionCenter = ports[i].Entrance;
            }
            for (int pass = 0; pass < 2; pass++)
            for (int row = 0; row < ends.Length; row++)
            {
                float lat = 90 - (row + .5f) * cell;
                if (Mathf.Abs(lat) >= polarLimit) continue;
                float cos = Mathf.Cos(lat * Mathf.Deg2Rad);
                int start = 0;
                for (int run = 0; run < ends[row].Length; run++)
                {
                    int end = ends[row][run], id = owners[row][run], first = start;
                    start = end;
                    if (id < 0) continue;
                    float middle = -180 + (first + end) * .5f * cell;
                    float dx = WorldSeaChart.Delta(ports[id].Entrance.x, middle);
                    if (pass == 0)
                    {
                        float weight = (end - first) * cos;
                        sums[id] += new Vector2(dx, lat) * weight;
                        weights[id] += weight;
                        continue;
                    }
                    var mean = sums[id] / weights[id];
                    int col = Mathf.Clamp(Mathf.RoundToInt((first + end - 1) * .5f
                        + WorldSeaChart.Delta(dx, mean.x) / cell), first, end - 1);
                    float lon = -180 + (col + .5f) * cell;
                    float x = WorldSeaChart.Delta(ports[id].Entrance.x + mean.x, lon) * cos;
                    float y = lat - mean.y;
                    float distance = x * x + y * y;
                    if (distance >= best[id]) continue;
                    best[id] = distance;
                    ports[id].RegionCenter = new Vector2(lon, lat);
                }
            }
        }

        // Walk every cell with a non-zero length of route inside it, even when
        // one day's travel crosses several regions. Unwrap the date line first.
        public IEnumerable<(ChartPort port, Vector2 position)> Crossings(Vector2 from, Vector2 to)
        {
            double scale = width / 360d;
            double x = (WorldSeaChart.Wrap(from.x) + 180d) * scale, y = (90d - from.y) * scale;
            double dx = WorldSeaChart.Delta(from.x, to.x) * scale, dy = (from.y - to.y) * scale;
            if (dx == 0 && dy == 0) yield break;
            int col = (int)Math.Floor(x), row = (int)Math.Floor(y);
            int sx = Math.Sign(dx), sy = Math.Sign(dy);
            double tx = sx == 0 ? double.PositiveInfinity : (col + (sx > 0 ? 1 : 0) - x) / dx;
            double ty = sy == 0 ? double.PositiveInfinity : (row + (sy > 0 ? 1 : 0) - y) / dy;
            ChartPort previous = null;
            for (double enter = 0; enter < 1;)
            {
                double exit = Math.Min(1, Math.Min(tx, ty));
                if (exit > enter && row >= 0 && row < ends.Length)
                {
                    var port = Cell((col % width + width) % width, row);
                    if (port != null && port != previous)
                        yield return (port, WorldSeaChart.Along(from, to, (enter + exit) / 2));
                    previous = port;
                }
                if (tx <= exit) { col += sx; tx += 1 / Math.Abs(dx); }
                if (ty <= exit) { row += sy; ty += 1 / Math.Abs(dy); }
                enter = exit;
            }
        }

        public ChartPort At(Vector2 position)
        {
            if (Mathf.Abs(position.y) >= polarLimit) return null;
            int scale = width / 360;
            int col = Mathf.FloorToInt((WorldSeaChart.Wrap(position.x) + 180) * scale) % width;
            int row = Mathf.Clamp(Mathf.FloorToInt((90 - position.y) * scale), 0, ends.Length - 1);
            return Cell(col, row);
        }

        ChartPort Cell(int col, int row)
        {
            int run = Array.BinarySearch(ends[row], (ushort)(col + 1));
            int port = owners[row][run >= 0 ? run : ~run];
            return port >= 0 ? ports[port] : null;
        }
    }
}
