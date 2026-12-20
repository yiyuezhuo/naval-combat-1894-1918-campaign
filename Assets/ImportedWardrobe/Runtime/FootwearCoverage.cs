using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UMA;
using Unity.Profiling;
using UnityEngine;

/// <summary>Transfer the worn shoe's body mask to close-fitting hosiery in neutral slot space.</summary>
public static class FootwearCoverage
{
    const string BodySlot = "UMA30_Body_UDIM1004";
    static readonly ProfilerMarker Project = new("Wardrobe.FootwearCoverage");
    static readonly ProfilerMarker Map = new("Wardrobe.MapHosiery");
    static ConditionalWeakTable<UMAMeshData, BodyIndex> bodies = new();

    // For comparing the same avatar with and without the fallback. Takes effect on rebuild.
    public static bool Enabled { get; set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Install()
    {
        Enabled = true;
        bodies = new();
        UMAData.UMARecipe.MeshHideMasksUpdated -= Apply;
        UMAData.UMARecipe.MeshHideMasksUpdated += Apply;
    }

    static void Apply(UMAData.UMARecipe recipe, IReadOnlyList<UMATextRecipe> worn, int lod)
    {
        if (!Enabled || !Application.isPlaying) return;
        using var marker = Project.Auto();
        UMATextRecipe shoes = null, socks = null;
        for (int i = 0; i < worn.Count; ++i)
        {
            var item = worn[i];
            if (!item || item.disabled) continue;
            if (item.wardrobeSlot == "Feet") shoes = item;
            if (item.wardrobeSlot == "Socks") socks = item;
        }
        if (!shoes || !socks || !recipe.MeshHideDictionary.TryGetValue(BodySlot, out var validated)) return;

        // The final body mask also contains the stocking's own coverage. Never
        // project that union, which would remove the visible portion of the sock.
        var source = ShoeMask(shoes, validated);
        if (!source) return;
        var slots = recipe.slotDataList;
        UMAMeshData body = null;
        foreach (var slot in slots)
            if (slot != null && slot.slotName == BodySlot) body = slot.asset.meshData;
        if (body?.vertices == null || body.vertices.Length == 0 || body.subMeshCount != 1 ||
            source.triangleFlags?.Length != 1 || source.triangleFlags[0] == null) return;

        var origin = socks.name;
        foreach (var slot in slots)
        {
            // A fitted mask authored for this exact mesh takes precedence.
            if (slot == null || slot.meshHideMask != null || !FromRecipe(slot, origin)) continue;
            var mesh = slot.asset.meshData;
            if (mesh?.vertices == null || mesh.subMeshCount != 1 || mesh == body) continue;
            if (!bodies.TryGetValue(body, out var index))
            {
                index = new BodyIndex(body);
                bodies.Add(body, index);
            }
            slot.meshHideMask = index.For(mesh).Mask(source.triangleFlags[0], lod);
        }
    }

    static bool FromRecipe(SlotData slot, string name)
    {
        for (int i = 0; i < slot.OverlayCount; i++)
            if (slot.GetOverlay(i)?.mergedFromRecipe == name) return true;
        return false;
    }

    static MeshHideAsset ShoeMask(UMATextRecipe shoe, List<MeshHideAsset> validated)
    {
        if (shoe.MeshHideAssets != null)
            foreach (var mask in shoe.MeshHideAssets)
                if (mask && mask.AssetSlotName == BodySlot && validated.Contains(mask)) return mask;
        if (shoe.MeshHideAssetCollections != null)
            foreach (var group in shoe.MeshHideAssetCollections)
            {
                var mask = group ? group.FindBySlotName(BodySlot) : null;
                if (mask && validated.Contains(mask)) return mask;
            }
        return null;
    }

    // Only loaded meshes keep a cache alive. Addressables can unload them without
    // leaving a slot-name cache pointing at an older revision of the geometry.
    sealed class BodyIndex
    {
        const float Radius = .03f;
        readonly Vector3[] vertices;
        readonly Vector3Int min, size;
        readonly int[] first, next;
        readonly int[] triangles;
        readonly ConditionalWeakTable<UMAMeshData, Mapping> mappings = new();
        readonly ConditionalWeakTable<BitArray, bool[]> covered = new();

        static Vector3Int Cell(Vector3 point) => Vector3Int.FloorToInt(point / Radius);
        int Bucket(int x, int y, int z) => x + size.x * (y + size.y * z);

        public BodyIndex(UMAMeshData body)
        {
            vertices = body.vertices;
            triangles = body.submeshes[0].GetBaseTriangles();
            Vector3 low = vertices[0], high = vertices[0];
            foreach (var v in vertices)
            {
                if (low.x > v.x) low.x = v.x;
                if (low.y > v.y) low.y = v.y;
                if (low.z > v.z) low.z = v.z;
                if (high.x < v.x) high.x = v.x;
                if (high.y < v.y) high.y = v.y;
                if (high.z < v.z) high.z = v.z;
            }
            min = Cell(low);
            size = Cell(high) - min + Vector3Int.one;
            first = new int[size.x * size.y * size.z];
            next = new int[vertices.Length];
            // One-based indices, zero ends the chain.
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                int k = Bucket((int)(v.x / Radius - min.x), (int)(v.y / Radius - min.y), (int)(v.z / Radius - min.z));
                next[i] = first[k];
                first[k] = i + 1;
            }
        }

        public Mapping For(UMAMeshData sock)
        {
            if (!mappings.TryGetValue(sock, out var map))
            {
                using var marker = Map.Auto();
                map = new Mapping(this, sock);
                mappings.Add(sock, map);
            }
            return map;
        }

        // Only the cells touching the current distance bound can improve the
        // match. A projected stocking vertex is usually a few mm from skin.
        public int Nearest(Vector3 v)
        {
            float x = v.x / Radius - min.x, y = v.y / Radius - min.y, z = v.z / Radius - min.z;
            int cx = (int)x, cy = (int)y, cz = (int)z;
            int id = 0;
            float best = Radius * Radius;
            if ((uint)cx < size.x && (uint)cy < size.y && (uint)cz < size.z)
                Search(Bucket(cx, cy, cz), v, ref best, ref id);

            float extent = (float)Math.Sqrt(best) / Radius;
            int x0 = Math.Max(0, (int)(x - extent)), x1 = Math.Min(size.x - 1, (int)(x + extent));
            int y0 = Math.Max(0, (int)(y - extent)), y1 = Math.Min(size.y - 1, (int)(y + extent));
            int z0 = Math.Max(0, (int)(z - extent)), z1 = Math.Min(size.z - 1, (int)(z + extent));
            for (int k = z0; k <= z1; k++)
            for (int j = y0; j <= y1; j++)
            for (int i = x0; i <= x1; i++)
                if (i != cx || j != cy || k != cz)
                    Search(Bucket(i, j, k), v, ref best, ref id);
            return id;
        }

        void Search(int bucket, Vector3 v, ref float best, ref int id)
        {
            for (int j = first[bucket]; j != 0; j = next[j - 1])
            {
                var p = vertices[j - 1];
                float dx = v.x - p.x, dy = v.y - p.y, dz = v.z - p.z;
                float d = dx * dx + dy * dy + dz * dz;
                if (d < best)
                {
                    best = d;
                    id = j;
                }
            }
        }

        public bool[] CoveredVertices(BitArray mask)
        {
            if (covered.TryGetValue(mask, out var flags)) return flags;
            if (triangles == null || mask.Length != triangles.Length / 3) return null;
            flags = new bool[vertices.Length + 1];
            for (int i = 0; i < mask.Length; i++)
            {
                if (!mask[i]) continue;
                int j = 3 * i;
                flags[1 + triangles[j]] = flags[1 + triangles[j + 1]] = flags[1 + triangles[j + 2]] = true;
            }
            covered.Add(mask, flags);
            return flags;
        }
    }

    sealed class Mapping
    {
        readonly BodyIndex body;
        readonly UMAMeshData sock;
        readonly int[] vertex;
        // Retain just the last shoe/LOD for this stocking. The combiner often
        // requests the same mask again immediately after wardrobe resolution.
        BitArray previous;
        int previousLod;
        BitArray[] result;

        public Mapping(BodyIndex body, UMAMeshData sock)
        {
            this.body = body;
            this.sock = sock;
            vertex = new int[sock.vertices.Length];
            for (int i = 0; i < vertex.Length; i++) vertex[i] = body.Nearest(sock.vertices[i]);
        }

        public BitArray[] Mask(BitArray mask, int lod)
        {
            var submesh = sock.submeshes[0];
            lod = Math.Min(lod, Math.Max(0, submesh.LODCount() - 1));
            if (mask == previous && previousLod == lod) return result;
            var inside = body.CoveredVertices(mask);
            if (inside == null) return null;
            // Read the appended LOD buffer in place. Requesting a single LOD copies it.
            var tri = submesh.getManagedTriangles(-1);
            if (tri == null) return null;
            var range = submesh.GetLODRange(lod);
            if ((long)range.offset + range.count > tri.Length) return null;
            var flags = new BitArray((int)range.count / 3);
            bool any = false;
            // Keep the triangle at openings if any corner is exposed or unmapped.
            for (int i = 0, j = (int)range.offset; i < flags.Length; i++, j += 3)
            {
                if (inside[vertex[tri[j]]] && inside[vertex[tri[j + 1]]] && inside[vertex[tri[j + 2]]])
                    flags[i] = any = true;
            }
            previous = mask;
            previousLod = lod;
            result = any ? new[] { flags } : null;
            return result;
        }
    }
}
