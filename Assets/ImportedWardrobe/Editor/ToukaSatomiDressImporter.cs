using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class ToukaSatomiDressImporter
{
    private const string Folder = "Assets/ImportedWardrobe/Touka_Satomi";
    private const string BodyFolder = "Assets/UMA/UMA3/Races/Slots/UMA30_Body";

    [MenuItem("Tools/Wardrobe/Import Touka Satomi Dress")]
    private static void ImportFromMenu() => Debug.Log(Import());

    public static string Import()
    {
        string result = RoseDressImporter.ImportDress("Touka_Satomi", "ToukaSatomiDress", "Touka Satomi Dress", true);
        var recipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>($"{Folder}/ToukaSatomiDress_Wardrobe.asset");
        recipe.MeshHideAssets = new[] { 1002, 1005 }
            .Select(udim => CreateCoveredSkinMask(Folder, udim, IsCovered)).ToList();
        EditorUtility.SetDirty(recipe);
        AssetDatabase.SaveAssets();
        return result;
    }

    internal static MeshHideAsset CreateCoveredSkinMask(string folder, int udim, System.Predicate<Vector3> isCovered)
    {
        string name = $"UMA30_Body_UDIM{udim}_slot";
        var slot = AssetDatabase.LoadAssetAtPath<SlotDataAsset>($"{BodyFolder}/{name}.asset");
        return CreateCoveredSkinMask($"{folder}/Hide_{name}.asset", slot, isCovered);
    }

    internal static MeshHideAsset CreateCoveredSkinMask(string path, SlotDataAsset slot, System.Predicate<Vector3> isCovered)
    {
        var mask = AssetDatabase.LoadAssetAtPath<MeshHideAsset>(path);
        if (mask == null)
        {
            mask = ScriptableObject.CreateInstance<MeshHideAsset>();
            AssetDatabase.CreateAsset(mask, path);
        }
        mask.asset = slot;
        mask.Initialize();
        var mesh = slot.meshData;
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            var triangles = mesh.submeshes[sm].GetTriangles(0).ToArray();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                mask.triangleFlags[sm][i / 3] = isCovered(mesh.vertices[triangles[i]]) &&
                    isCovered(mesh.vertices[triangles[i + 1]]) &&
                    isCovered(mesh.vertices[triangles[i + 2]]);
            }
        }
        mask.UpdateEditorHashAndUVMaskFromFlags(slot);
        EditorUtility.SetDirty(mask);
        return mask;
    }

    private static bool IsCovered(Vector3 p)
    {
        float x = Mathf.Abs(p.x);
        // Keep the mask inside the covered armhole and the rear of the closed skirt.
        bool armhole = x > .105f && x < .255f && p.z > 1.415f && p.z < 1.628f;
        bool seat = x < .15f && p.y > .10f && p.z > 1.025f && p.z < 1.177f;
        return armhole || seat;
    }
}
