using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UnityEditor;
using UnityEngine;

public static class FootwearAlignmentImporter
{
    private const string Input = ".artifacts/wardrobe/feet-alignment/alignment.json";

    [Serializable] private sealed class Revision
    {
        public SlotRevision[] slots;
        public MaskRevision[] masks;
    }

    [Serializable] private sealed class SlotRevision
    {
        public string path;
        public Vector3[] vertices;
        public Vector2[] uv;
        public int[] counts;
        public BoneWeight1[] weights;
        public int[] triangles;
    }

    [Serializable] private sealed class MaskRevision
    {
        public string path;
        public bool[] flags;
    }

    [MenuItem("Tools/Wardrobe/Apply Custom Footwear Alignment")]
    private static void ImportFromMenu() => Debug.Log(Apply());

    // The shared Blender file includes retired parts and uses the original Shoes/Stockings names.
    private static string PublishedPath(string path)
    {
        string folder = Path.GetDirectoryName(path);
        string source = Path.GetFileName(folder);
        if (!ImportedWardrobeBatch.Names.Contains(source)) return null;
        string file = Path.GetFileName(path);
        foreach (string kind in new[] { "Shoes", "Stockings" })
            if (file.StartsWith(kind + "_slot.", StringComparison.Ordinal) || file.StartsWith(kind + "Hide_", StringComparison.Ordinal))
                return $"Assets/ImportedWardrobe/{source}/{WardrobeRecipeNames.PartId(source + "_Original" + kind)}{file[kind.Length..]}";
        return path;
    }

    public static string Apply(bool save = true)
    {
        if (save && EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Save footwear alignment in Edit mode.");

        var revision = JsonUtility.FromJson<Revision>(File.ReadAllText(Input));
        foreach (var row in revision.slots) row.path = PublishedPath(row.path);
        foreach (var row in revision.masks) row.path = PublishedPath(row.path);
        var slots = revision.slots.Where(row => row.path != null)
            .Select(row => (row, slot: AssetDatabase.LoadAssetAtPath<SlotDataAsset>(row.path))).ToArray();
        var masks = revision.masks.Where(row => row.path != null)
            .Select(row => (row, mask: AssetDatabase.LoadAssetAtPath<MeshHideAsset>(row.path))).ToArray();
        if (slots.Length == 0) throw new InvalidDataException("The export contains no active footwear slots.");
        foreach (var (row, slot) in slots)
        {
            if (!slot || slot.meshData.vertexCount != row.vertices.Length ||
                slot.meshData.uv.Length != row.uv.Length || slot.meshData.subMeshCount != 1 ||
                !slot.meshData.submeshes[0].GetTriangles(0).ToArray().SequenceEqual(row.triangles) ||
                row.triangles.Any(i => (slot.meshData.uv[i] - row.uv[i]).sqrMagnitude > 1e-14f) ||
                row.counts.Length != row.vertices.Length || row.counts.Any(n => n < 1 || n > 4) ||
                row.counts.Sum() != row.weights.Length ||
                row.weights.Any(w => w.boneIndex < 0 || w.boneIndex >= slot.meshData.boneNameHashes.Length ||
                    !(w.weight > 0f && w.weight <= 1f)) || row.vertices.Any(v => !float.IsFinite(v.sqrMagnitude)))
                throw new InvalidDataException($"Unexpected topology, UVs or skin weights for {row.path}");
        }
        foreach (var (row, mask) in masks)
            if (!mask || mask.triangleFlags.Length != 1 || mask.triangleFlags[0].Length != row.flags.Length)
                throw new InvalidDataException($"Unexpected mask topology for {row.path}");

        foreach (var (row, slot) in slots)
        {
            if (save) Undo.RecordObject(slot, "Align custom footwear");
            var data = slot.meshData;
            data.vertices = row.vertices;
            data.ManagedBonesPerVertex = row.counts.Select(n => (byte)n).ToArray();
            data.ManagedBoneWeights = row.weights;
            RebuildNormals(data, row.triangles);
            data.PrepareBuildData(false);
            if (save) EditorUtility.SetDirty(slot);
        }
        foreach (var (row, mask) in masks)
        {
            if (save) Undo.RecordObject(mask, "Align custom footwear skin coverage");
            for (int i = 0; i < row.flags.Length; i++)
                mask.triangleFlags[0][i] = row.flags[i];
            if (save)
            {
                mask.UpdateEditorHashAndUVMaskFromFlags(mask.asset);
                EditorUtility.SetDirty(mask);
            }
        }
        if (save) AssetDatabase.SaveAssets();
        return $"Updated {slots.Length} footwear and stocking slots and {masks.Length} masks.";
    }

    private static void RebuildNormals(UMAMeshData data, int[] triangles)
    {
        var mesh = new Mesh();
        try
        {
            mesh.vertices = data.vertices;
            mesh.uv = data.uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            var sums = new Dictionary<Vector3Int, Vector3>();
            for (int i = 0; i < normals.Length; i++)
            {
                var key = Vector3Int.RoundToInt(data.vertices[i] * 100000);
                sums.TryGetValue(key, out var sum);
                sums[key] = sum + normals[i];
            }
            for (int i = 0; i < normals.Length; i++)
                normals[i] = sums[Vector3Int.RoundToInt(data.vertices[i] * 100000)].normalized;
            mesh.normals = normals;
            mesh.RecalculateTangents();
            data.normals = mesh.normals;
            data.tangents = mesh.tangents;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(mesh);
        }
    }
}
