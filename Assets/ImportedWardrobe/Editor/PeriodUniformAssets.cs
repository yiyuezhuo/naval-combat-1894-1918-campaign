using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

internal static class PeriodUniformAssets
{
    static void Index(UMAAssetIndexer index, UnityEngine.Object asset, string key = null)
    {
        RoseDressImporter.Register(index, asset, key ?? asset.name);
        EditorUtility.SetDirty(asset);
    }
    internal static SlotDataAsset MakeSlot(UMAAssetIndexer index, string root, string meshDir, string prefix, string style, string sex, bool hat)
    {
        string name = prefix + style + sex;
        string path = $"{root}/Patterns/{name}_slot.asset";
        var data = JsonUtility.FromJson<UMAMeshData>(File.ReadAllText($"{meshDir}/{style}{sex}.json"));
        if (data.vertexCount == 0 || data.subMeshCount != 1) throw new InvalidDataException(name);
        var tmp = new Mesh();
        try
        {
            tmp.vertices = data.vertices;
            tmp.uv = data.uv;
            tmp.normals = data.normals;
            tmp.triangles = data.submeshes[0].GetTriangles(0).ToArray();
            tmp.RecalculateTangents();
            data.tangents = tmp.tangents;
            data.PrepareBuildData();
        }
        finally { UnityEngine.Object.DestroyImmediate(tmp); }
        var slot = RoseDressImporter.Asset<SlotDataAsset>(path);
        slot.meshData = data;
        slot.PrepareForAssetPath(path, name);
        if (sex == "Female" && hat)
            FemaleNavalOfficerUniformImporter.ConfigureCap(slot);
        Index(index, slot, slot.slotName);
        return slot;
    }
    internal static OverlayDataAsset Fabric(UMAAssetIndexer index, string dir, string id)
    {
        string stem = dir + "/" + id;
        var mat = RoseDressImporter.Asset(stem + ".mat", () => new Material(Shader.Find("Universal Render Pipeline/Lit")));
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Cloth.png"));
        mat.SetFloat("_Cull", 0); mat.SetFloat("_Smoothness", .13f);
        mat.doubleSidedGI = true; EditorUtility.SetDirty(mat);
        var uma = RoseDressImporter.Asset<UMAMaterial>(stem + "_UMAMaterial.asset");
        uma.material = mat; uma.materialType = UMAMaterial.MaterialType.UseExistingMaterial;
        uma.channels = Array.Empty<UMAMaterial.MaterialChannel>(); Index(index, uma);
        var overlay = RoseDressImporter.Asset<OverlayDataAsset>(stem + "_Overlay.asset");
        overlay.material = uma; Index(index, overlay); return overlay;
    }
    internal static UMAWardrobeRecipe Recipe(UMAAssetIndexer index, string dir, string prefix, string display, string piece, string sex, string blockPiece,
        SlotDataAsset slot, OverlayDataAsset overlay)
    {
        string race = $"Human {sex} 3.0";
        var r = RoseDressImporter.Asset<UMAWardrobeRecipe>($"{dir}/{prefix}{piece}{sex}_Recipe.asset");
        r.DisplayValue = display;
        r.recipeType = "Wardrobe";
        r.wardrobeSlot = blockPiece switch
        {
            "Cap" => "Helmet",
            "Uniform" => "Chest",
            "Shoes" => "Feet",
            "Trousers" => "Legs",
            _ => throw new ArgumentException("Unknown block " + blockPiece)
        };
        r.compatibleRaces = sex == "Male" ? new List<string> { race } : new List<string> { race, "Anime Female" };
        r.suppressWardrobeSlots = new List<string>();
        if (blockPiece == "Uniform") r.suppressWardrobeSlots.Add("TopUnderlayer");
        if (blockPiece == "Trousers") r.suppressWardrobeSlots.Add("BottomUnderlayer");
        string template = (blockPiece == "Shoes" ? "RussianNavy" : "JapaneseNavy") + blockPiece + sex + "_Recipe";
        var block = (UMAWardrobeRecipe)index.GetRecipe(template, false);
        r.MeshHideAssets = block.MeshHideAssets == null ? new List<MeshHideAsset>() : new List<MeshHideAsset>(block.MeshHideAssets);
        var tex = AssetDatabase.LoadAssetAtPath<Sprite>($"{dir}/{piece}Preview.png");
        r.wardrobeRecipeThumbs = tex ? r.compatibleRaces.Select(n => new WardrobeRecipeThumb(n, tex)).ToList() : new List<WardrobeRecipeThumb>();
        var sd = new SlotData(slot); sd.AddOverlay(new OverlayData(overlay));
        r.Save(new UMAData.UMARecipe { slotDataList = new[] { sd } }); Index(index, r); return r;
    }
    internal static void UpdateThumbnails(JArray styles, string root, string wearer, string[] pieces)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Update thumbnails in Edit Mode.");
        AssetDatabase.Refresh();
        foreach (var row in styles)
        {
            string key = (string)row[0], dir = root + "/" + key;
            var p = AssetDatabase.LoadAssetAtPath<UMAPreset>(dir + "/" + (string)row[1] + ".asset");
            p.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Portrait.png"); EditorUtility.SetDirty(p);
            foreach (var piece in pieces) UpdatePieceThumbnail(dir, key + wearer, piece);
        }
        AssetDatabase.SaveAssets();
    }
    internal static void UpdatePieceThumbnail(string dir, string prefix, string piece)
    {
        string path = dir + "/" + piece + "Preview.png";
        WardrobeThumbnailUtility.Configure(path);
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        foreach (var sex in new[] { "Male", "Female" })
        {
            var recipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>($"{dir}/{prefix}{piece}{sex}_Recipe.asset");
            recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(n => new WardrobeRecipeThumb(n, sp)).ToList();
            EditorUtility.SetDirty(recipe);
        }
    }
}
