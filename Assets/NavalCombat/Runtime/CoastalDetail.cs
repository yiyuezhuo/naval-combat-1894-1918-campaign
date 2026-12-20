using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
    // The overview stays behind this layer, including while a tile is in flight.
    public sealed class CoastalDetail : VisualElement
    {
        sealed class Tile
        {
            public Vector2[] Points;
            public ushort[] Indices;
            public (Vector2 a, Vector2 b)[] Shore;

            // Interior edges occur twice, in opposite directions. Discard the straight
            // clipping edges as well, or the outlines would trace the 5-degree grid.
            public void FindShore()
            {
                var edges = new HashSet<uint>();
                for (int i = 0; i < Indices.Length; i += 3)
                {
                    Edge(Indices[i], Indices[i + 1]);
                    Edge(Indices[i + 1], Indices[i + 2]);
                    Edge(Indices[i + 2], Indices[i]);
                }
                void Edge(uint a, uint b)
                {
                    if (!edges.Remove((b << 16) | a)) edges.Add((a << 16) | b);
                }
                var line = new List<(Vector2, Vector2)>();
                foreach (uint key in edges)
                {
                    Vector2 a = Points[key >> 16], b = Points[key & 65535];
                    if ((a.x == b.x && (a.x == 0 || a.x == 1)) ||
                        (a.y == b.y && (a.y == 0 || a.y == 1))) continue;
                    line.Add((a, b));
                }
                Shore = line.ToArray();
            }
        }

        const int Degrees = 5, Columns = ChartTerrain.Columns, Rows = ChartTerrain.Rows;
        readonly Tile[] tiles = new Tile[Rows * Columns];
        readonly ChartTerrain terrain;
        readonly Texture2D overview;
        readonly List<int> visibleTiles = new();
        Vector2 origin;
        float width;
        int left, right, top, bottom, level = -1;
        bool show;

        public CoastalDetail(ContentFiles files, Texture2D overview)
        {
            this.overview = overview;
            this.StretchToParentSize();
            pickingMode = PickingMode.Ignore;
            terrain = new ChartTerrain(this, files);
            generateVisualContent += Draw;
            RegisterCallback<DetachFromPanelEvent>(_ => { terrain.Clear(); level = -1; });
            var data = files.Bytes("Geography/CoastalDetail.bytes");
            using var file = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            using var reader = new BinaryReader(file);
            for (int i = 0; i < tiles.Length; i++)
            {
                int count = reader.ReadInt32(), indices = reader.ReadInt32();
                if (count == 0) continue;
                var tile = tiles[i] = new Tile { Points = new Vector2[count], Indices = new ushort[indices] };
                for (int k = 0; k < count; k++)
                    tile.Points[k] = new Vector2(reader.ReadUInt16() / 65535f, reader.ReadUInt16() / 65535f);
                for (int k = 0; k < indices; k++) tile.Indices[k] = reader.ReadUInt16();
            }
        }

        public void SetView(Vector2 center, float unit, Rect viewport, float zoom)
        {
            width = unit * Degrees;
            origin = viewport.center + new Vector2(-180 - center.x, center.y - 90) * unit;
            show = zoom >= 7;
            MarkDirtyRepaint();
            if (zoom < 6)
            {
                if (level >= 0) { terrain.Clear(); level = -1; visibleTiles.Clear(); }
                return;
            }
            // Warm the cache just before the 7x transition. Further levels depend on
            // projected size so different window sizes use the appropriate resolution.
            var old = (level, left, right, top, bottom);
            level = ChartTerrain.Level(width);
            left = Mathf.FloorToInt(-origin.x / width);
            right = Mathf.CeilToInt((viewport.width - origin.x) / width) - 1;
            top = Mathf.Max(0, Mathf.FloorToInt(-origin.y / width));
            bottom = Mathf.Min(Rows - 1, Mathf.CeilToInt((viewport.height - origin.y) / width) - 1);
            if (old == (level, left, right, top, bottom)) return;
            visibleTiles.Clear();
            for (int row = top; row <= bottom; row++)
            for (int column = left; column <= right; column++)
            {
                int id = Id(row, column);
                visibleTiles.Add(id);
                if (tiles[id] is { Shore: null } tile) tile.FindShore();
            }
            float Distance(int id)
            {
                float dx = Mathf.Abs((id % Columns + .5f) * Degrees - 180 - center.x);
                dx = Mathf.Min(dx, 360 - dx);
                float dy = 90 - (id / Columns + .5f) * Degrees - center.y;
                return dx*dx + dy*dy;
            }
            visibleTiles.Sort((a,b) => Distance(a).CompareTo(Distance(b)));
            terrain.Request(level, visibleTiles);
        }

        static int Id(int row, int column) => row * Columns + (column % Columns + Columns) % Columns;

        // Clip the backing sheet before building the mesh. At 96x a full-width
        // UI Image would otherwise be hundreds of thousands of points across.
        void DrawOverview(MeshGenerationContext ctx)
        {
            float w = width * Columns, h = width * Rows;
            float y0 = Mathf.Max(0, origin.y), y1 = Mathf.Min(contentRect.height, origin.y + h);
            if (y1 <= y0) return;
            for (int repeat = -1; repeat <= 1; repeat++)
            {
                float start = origin.x + repeat * w;
                float x0 = Mathf.Max(0, start), x1 = Mathf.Min(contentRect.width, start + w);
                if (x1 <= x0) continue;
                var sheet = ctx.Allocate(4, 6, overview);
                void Corner(float x, float y)
                {
                    sheet.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ),
                        tint = Color.white, uv = new Vector2((x-start)/w, 1-(y-origin.y)/h) });
                }
                Corner(x0, y0); Corner(x1, y0); Corner(x1, y1); Corner(x0, y1);
                sheet.SetNextIndex(0); sheet.SetNextIndex(1); sheet.SetNextIndex(2);
                sheet.SetNextIndex(2); sheet.SetNextIndex(3); sheet.SetNextIndex(0);
            }
        }

        void Draw(MeshGenerationContext ctx)
        {
            if (!(width > 0)) return;
            DrawOverview(ctx);
            if (!show) return;
            for (int row = top; row <= bottom; row++)
            for (int column = left; column <= right; column++)
            {
                int id = Id(row, column);
                Texture2D texture = terrain.Get(id);
                if (!texture) continue;
                var tile = tiles[id];
                Vector2 start = origin + new Vector2(column, row) * width;
                // Raw rows are uploaded north-first, so V increases southward. Coastal
                // textures stack the ocean and land planes, each with a one-texel gutter.
                bool both = texture.height > texture.width;
                float inner = texture.width - 2, u = 1f / texture.width, v = 1f / texture.height;
                Vertex At(Vector2 pos, float plane = 0)
                {
                    var p = start + pos * width;
                    return new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = Color.white,
                        uv = new Vector2((1 + pos.x * inner) * u, plane + (1 + pos.y * inner) * v) };
                }
                if (tile == null || both)
                {
                    var water = ctx.Allocate(4, 6, texture);
                    water.SetNextVertex(At(Vector2.zero)); water.SetNextVertex(At(Vector2.right));
                    water.SetNextVertex(At(Vector2.one)); water.SetNextVertex(At(Vector2.up));
                    water.SetNextIndex(0); water.SetNextIndex(1); water.SetNextIndex(2);
                    water.SetNextIndex(2); water.SetNextIndex(3); water.SetNextIndex(0);
                }
                if (tile == null) continue;
                var mesh = ctx.Allocate(tile.Points.Length, tile.Indices.Length, texture);
                foreach (var pos in tile.Points) mesh.SetNextVertex(At(pos, both ? .5f : 0));
                foreach (var index in tile.Indices) mesh.SetNextIndex(index);
            }
            // Draw above all fills, so neighbouring tiles cannot clip the stroke.
            for (int row = top; row <= bottom; row++)
            for (int column = left; column <= right; column++)
            {
                int id = Id(row, column);
                var tile = tiles[id];
                if (tile == null || tile.Shore.Length == 0 || !terrain.Get(id)) continue;
                var start = origin + new Vector2(column, row) * width;
                var pen = ctx.painter2D;
                pen.strokeColor = new Color32(179, 187, 168, 216);
                pen.lineWidth = 1;
                pen.BeginPath();
                foreach (var (a,b) in tile.Shore)
                {
                    pen.MoveTo(start + a * width);
                    pen.LineTo(start + b * width);
                }
                pen.Stroke();
            }
        }
    }
}
