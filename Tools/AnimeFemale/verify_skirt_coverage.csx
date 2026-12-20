// Run with Unity script eval in Edit Mode. Verify the garment's masks in isolation.
// Footwear and socks may have legitimate masks on the same body when equipped.
using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;

if (EditorApplication.isPlayingOrWillChangePlaymode)
    throw new InvalidOperationException("Check skirt coverage in Edit Mode.");

var index = UMAAssetIndexer.Instance;
var male = index.GetRace("Human Male 3.0");
var baked = new UMAData.UMARecipe();
male.baseRaceRecipe.Load(baked, male);
var errors = new List<string>();
var checkedRecipes = new HashSet<string>();
foreach (string guid in AssetDatabase.FindAssets("t:UMAWardrobeRecipe", new[] { "Assets" }))
{
    var recipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(AssetDatabase.GUIDToAssetPath(guid));
    if (!recipe || recipe.wardrobeSlot is not ("Chest" or "Legs" or "FullBody")) continue;
    var parts = recipe.PackedLoad().slotsV3;
    if (parts == null || !parts.Any(part => VesperPanelSetup.SupportsSlot(part.id))) continue;
    checkedRecipes.Add(recipe.name);
    if (recipe.MeshHideAssets == null) continue;
    foreach (var mask in recipe.MeshHideAssets)
    {
        if (!mask || string.IsNullOrEmpty(mask.AssetSlotName))
        {
            errors.Add(recipe.name + " has a missing mask");
            continue;
        }
        string name = mask.AssetSlotName;
        if (!name.StartsWith("UMA30_Body_UDIM1004") && !name.StartsWith("UMA30_Body_UDIM1002")) continue;
        var slot = baked.slotDataList.FirstOrDefault(s => s?.slotName == name)?.asset
            ?? index.GetAsset<SlotDataAsset>(name);
        if (!slot || slot.meshData == null) throw new Exception("Missing body mesh for " + mask.name);
        var mesh = slot.meshData;
        if (mask.triangleFlags == null || mask.triangleFlags.Length != mesh.subMeshCount)
            throw new Exception("Stale submeshes for " + mask.name);
        for (int sm = 0; sm < mesh.subMeshCount; ++sm)
        {
            var indices = mesh.submeshes[sm].GetBaseTriangles();
            var hidden = mask.triangleFlags[sm];
            if (hidden == null || hidden.Length * 3 != indices.Length) throw new Exception("Stale mask " + mask.name);
            // Both UMA3 body layouts include upper thigh triangles in 1002.
            // Allow local coverage at the hip and any coverage on non-body layers.
            int belowHip = 0;
            for (int i = 0; i < hidden.Length; ++i)
            {
                if (!hidden[i]) continue;
                int t = 3 * i;
                float z = (mesh.vertices[indices[t]].z + mesh.vertices[indices[t+1]].z + mesh.vertices[indices[t+2]].z) / 3f;
                if (z < .99f) ++belowHip;
            }
            if (belowHip > 0) errors.Add($"{recipe.name} hides {belowHip} leg triangles with {mask.name}");
        }
    }
}
if (!checkedRecipes.Contains("MeijiKomon_Wardrobe") || !checkedRecipes.Contains("GoredSkirt_Wardrobe"))
    throw new Exception("The check must include both dresses and separate skirts.");
if (errors.Count > 0) throw new Exception(string.Join("\n", errors));
return $"Checked {checkedRecipes.Count} recipes with skirt motion.";
