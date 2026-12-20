using NavalCombat.Unity;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    internal static class HistoricalFlags
    {
        // Eight 128 x 64 cells per row; the artwork has a two-pixel inset on each side.
        static ContentFiles source;
        static Dictionary<string, int> cells;
        static Texture2D atlas;

        static void Load()
        {
            if (source == ContentFiles.Current && atlas) return;
            var files = ContentFiles.Current;
            cells = files.Text("Flags/HistoricalFlagIndex.txt")
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select((key, index) => (key, index)).ToDictionary(pair => pair.key, pair => pair.index);
            atlas = files.Texture("Flags/HistoricalFlags.png");
            source = files;
        }

        public static void Draw(MeshGenerationContext ctx, Rect rect, string key)
        {
            if (rect.width <= 0 || rect.height <= 0) return;
            Load();
            if (!cells.TryGetValue(key, out int cell)) return;
            float left = ((cell % 8) * 128 + 2.5f) / atlas.width;
            float top = 1 - ((cell / 8) * 64 + 2.5f) / atlas.height;
            float right = left + 123f / atlas.width;
            float bottom = top - 59f / atlas.height;
            var mesh = ctx.Allocate(4, 6, atlas);
            void Corner(float x, float y, float u, float v)
            {
                mesh.SetNextVertex(new Vertex {
                    position = new Vector3(x, y, Vertex.nearZ), tint = Color.white, uv = new Vector2(u, v)
                });
            }
            Corner(rect.xMin, rect.yMin, left, top);
            Corner(rect.xMax, rect.yMin, right, top);
            Corner(rect.xMax, rect.yMax, right, bottom);
            Corner(rect.xMin, rect.yMax, left, bottom);
            mesh.SetNextIndex(0); mesh.SetNextIndex(1); mesh.SetNextIndex(2);
            mesh.SetNextIndex(2); mesh.SetNextIndex(3); mesh.SetNextIndex(0);
        }
    }
}

