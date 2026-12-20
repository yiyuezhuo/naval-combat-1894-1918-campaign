using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    // Earliest-arrival boundaries baked on the sea-lane grid. Paths end at the date line.
    internal sealed class PortSeaRegions
    {
        readonly (Rect bounds, Vector2[] points)[] paths;

        public PortSeaRegions(byte[] data)
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            paths = new (Rect, Vector2[])[reader.ReadInt32()];
            for (int i = 0; i < paths.Length; i++)
            {
                var points = new Vector2[reader.ReadInt32()];
                Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity);
                Vector2 max = -min;
                for (int j = 0; j < points.Length; j++)
                {
                    var p = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    points[j] = p;
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
                paths[i] = (Rect.MinMaxRect(min.x, min.y, max.x, max.y), points);
            }
        }

        public void Draw(Painter2D pen, Vector2 center, float unit, Rect viewport)
        {
            Vector2 half = viewport.size / (2 * unit);
            pen.strokeColor = new Color32(123, 222, 211, 220);
            pen.lineWidth = 1.5f;
            foreach (var (bounds, points) in paths)
            {
                if (bounds.yMax < center.y - half.y || bounds.yMin > center.y + half.y) continue;
                int first = Mathf.CeilToInt((center.x - half.x - bounds.xMax) / 360);
                int last = Mathf.FloorToInt((center.x + half.x - bounds.xMin) / 360);
                for (int copy = first; copy <= last; copy++)
                {
                    Vector2 origin = viewport.center + new Vector2(360 * copy - center.x, center.y) * unit;
                    Vector2 Project(Vector2 p) => origin + new Vector2(p.x, -p.y) * unit;
                    pen.BeginPath();
                    pen.MoveTo(Project(points[0]));
                    for (int j = 1; j < points.Length; j++) pen.LineTo(Project(points[j]));
                    pen.Stroke();
                }
            }
        }
    }
}
