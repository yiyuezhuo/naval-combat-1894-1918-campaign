using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class FemaleNavalOfficerUniformImporter
{
    const string Root = "Assets/ImportedWardrobe/";
    const string Race = "Human Female 3.0";
    static readonly string[] Collections = { "Jellicoe", "Scheer", "NavyFrance", "NavyUS", "NavySpain", "NavyItaly", "NavyAustria" };

    internal static void ConfigureCap(SlotDataAsset slot, bool officerCap = false)
    {
        var fit = AssetDatabase.LoadAssetAtPath<HeadwearFit>("Assets/ImportedWardrobe/HeadwearFit.asset");
        if (!fit) throw new InvalidDataException("Missing shared HeadwearFit asset.");
        slot.CharacterBegun ??= new UMADataEvent();
        slot.SlotBeginProcessing ??= new UMADataSlotProcessedEvent();
        var listeners = slot.SlotBeginProcessing;
        UnityEngine.Events.UnityAction<UMAData, SlotData> callback = officerCap ? fit.ApplyOfficerCap : fit.Apply;
        for (int i = listeners.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            if (listeners.GetPersistentTarget(i) != fit) continue;
            if (listeners.GetPersistentMethodName(i) == callback.Method.Name) return;
            UnityEditor.Events.UnityEventTools.RemovePersistentListener(listeners, i);
        }
        UnityEditor.Events.UnityEventTools.AddPersistentListener(listeners, callback);
        EditorUtility.SetDirty(slot);
    }

    [MenuItem("Tools/Wardrobe/Import Female Naval Officer Uniforms")]
    public static void Import()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import naval uniforms in Edit Mode.");
        var index = UMAAssetIndexer.Instance;
        var coats = new List<(UMAWardrobeRecipe recipe, string folder, string trousers)>();
        foreach (var collection in Collections)
        {
            foreach (var path in Directory.GetFiles(Root + collection, "*Male_Recipe.asset", SearchOption.AllDirectories)
                         .Where(p => p.EndsWith("Male_Recipe.asset", StringComparison.Ordinal)))
            {
                var source = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(path.Replace('\\','/'));
                if (source.wardrobeSlot == "Beard") continue;
                string folder = Path.GetDirectoryName(path).Replace('\\','/');
                string piece = Path.GetFileName(folder);
                string stem = source.name.Substring(0, source.name.Length - "Male_Recipe".Length);
                var mesh = JsonUtility.FromJson<UMAMeshData>(File.ReadAllText($".artifacts/wardrobe/{collection}/{piece}/Female.json"));
                if (mesh.vertexCount == 0 || mesh.subMeshCount != 1)
                    throw new InvalidDataException("Invalid fitted mesh for " + source.name);
                var thumb = AssetDatabase.LoadAssetAtPath<Sprite>(folder + "/DressPreview.png");
                var overlay = index.GetAsset<OverlayDataAsset>(stem + "_Overlay");
                var part = new NavyJapanImporter.Part(piece, piece, source.wardrobeSlot, source.suppressWardrobeSlots.FirstOrDefault(), null);
                var masks = new List<MeshHideAsset>();
                if (part.Slot == "Chest")
                    masks.AddRange(((UMAWardrobeRecipe)index.GetRecipe("JapaneseNavyUniformFemale_Recipe", false)).MeshHideAssets);
                if (part.Slot == "Legs")
                    foreach (var udim in new[] {1002,1004})
                        masks.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(folder, udim,
                            p => p.z < 1.271f && (p.z > .103f || (p.z > .058f && p.y > -.005f))));
                NavyJapanImporter.CreateRecipe(folder, stem + "Female", source.DisplayValue, Race, part,
                    mesh, overlay, thumb, masks, index);
                if (part.Slot == "Chest")
                {
                    string trousers = collection == "NavyUS" ? "USNavy" : collection == "NavyItaly" ? "ItalianNavy" : "RoyalNavy";
                    coats.Add(((UMAWardrobeRecipe)index.GetRecipe(stem + "Female_Recipe", false), folder, trousers + "ServiceTrousersFemale"));
                }
            }
        }
        foreach (var coat in coats)
        {
            var trousers = index.GetAsset<SlotDataAsset>(coat.trousers);
            coat.recipe.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
                coat.folder + "/CoveredFemaleServiceTrousers.asset", trousers, p => p.z > .987f));
            EditorUtility.SetDirty(coat.recipe);
        }
        foreach (var stem in new[] { "JapaneseNavyCap", "RussianNavyCap", "ChineseNavyCap", "ChineseNavyCapII" })
            ConfigureCap(index.GetAsset<SlotDataAsset>(stem + "Female"));
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
