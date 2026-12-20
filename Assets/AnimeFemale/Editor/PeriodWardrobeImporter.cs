using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import Sakura Hakama and Violet Cameo")]
    public static void ImportPeriodWardrobe()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the wardrobe in Edit Mode.");
        var fabric = Texture(Folder + "PeriodFabric.png");
        var boots = Hair("PeriodLaceBoots", "Chestnut Lace-up Boots", fabric,
            wardrobeSlot: "Feet", shader: "UMA/Illustrated Fabric");
        var footCoverage = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + "CrimsonGoldBoots_Wardrobe.asset");
        boots.MeshHideAssets = new List<MeshHideAsset>(footCoverage.MeshHideAssets);
        EditorUtility.SetDirty(boots);
        var group = AssetDatabase.LoadAssetAtPath<DNAGroup>(Folder + "AnimeFace.asset");
        AddClosedMouth(group);
        UMAAssetIndexer.Instance.GetRace(RaceName).DNACollection.LoadDictionary();
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        controls.sakuraPortrait = Texture(Folder + "SakuraFace.png");
        controls.sakuraRegions = Texture(Folder + "SakuraRegions.png", true);
        controls.cameoPortrait = Texture(Folder + "CameoFace.png");
        controls.cameoRegions = Texture(Folder + "CameoRegions.png", true);
        EditorUtility.SetDirty(controls);
        // Named presets apply only the DNA they declare when switching on a live avatar.
        foreach (string name in new[] { "Shiona", "Crimson Chapel", "Rose Chapel", "Vesper" })
        {
            var existing = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + name + ".asset");
            if (!existing) continue;
            var values = existing.Definition.Dna.ToList();
            if (!values.Any(d => d.Name == "lowerFaceTaper")) values.Add(new DnaDef("lowerFaceTaper", .5f));
            if (values.Count == existing.Definition.Dna.Length) continue;
            existing.Definition.Dna = values.ToArray();
            EditorUtility.SetDirty(existing);
        }
        foreach (bool violet in new[] { false, true })
        {
            string label = violet ? "Violet Cameo" : "Sakura Hakama";
            string dressName = violet ? "CameoWalkingDress" : "SakuraHakama";
            var dress = Hair(dressName, violet ? "Cameo Walking Dress" : "Sakura Furisode and Hakama",
                fabric, wardrobeSlot: "Chest", shader: "UMA/Illustrated Fabric");
            dress.MeshHideAssets = new[] {1002,1004,1005}.Select(n =>
                AssetDatabase.LoadAssetAtPath<MeshHideAsset>(Folder + "ChapelCoverage" + n + ".asset")).ToList();
            dress.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
            EditorUtility.SetDirty(dress);
            var hair = Hair(violet ? "CameoWaves" : "SakuraWaves", violet ? "Cameo Braided Waves" : "Sakura Waves",
                Texture(Folder + (violet ? "CameoChestnutColor.png" : "SakuraChestnutColor.png")));
            var headwear = Hair(violet ? "CameoRoseHat" : "SakuraKanzashi", violet ? "Cameo Rose Hat" : "Sakura Kanzashi",
                fabric, wardrobeSlot: "Helmet", shader: "UMA/Illustrated Fabric");

            var preset = Asset<UMAPreset>(label);
            preset.WardrobeRecipes = new UMATextRecipe[] { dress, hair, headwear, boots, BlackUnderlayer() };
            var dna = new Dictionary<string, float> {
                {"mouthClosed",1f}, {"eyeSize",violet?.39f:.47f}, {"eyeAspect",violet?.47f:.53f},
                {"eyeSpacing",violet?.48f:.52f}, {"eyeTilt",.48f}, {"headWidth",violet?.46f:.42f}, {"chinSize",violet?.56f:.50f},
                {"jawWidth",violet?.39f:.40f}, {"lowerFaceTaper",violet?.82f:.72f}, {"mouthWidth",violet?.40f:.48f}, {"headSize",violet?.55f:.58f},
                {"shoulderWidth",.31f}, {"waist",.39f},
                {ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(violet ? ShionaHeadControls.EyeStyle.Cameo : ShionaHeadControls.EyeStyle.Sakura)}
            };
            var iris = violet ? new Color32(131,86,87,255) : new Color32(194,67,95,255);
            preset.Definition = new AvatarDefinition {
                RaceName = RaceName, Wardrobe = preset.WardrobeRecipes.Select(r => r.name).ToArray(),
                Dna = dna.Select(d=>new DnaDef(d.Key,d.Value)).ToArray(),
                Colors = new[] { new SharedColorDef("Eyes",2) {
                    channels = new[]{new ColorDef(0,ColorDef.ToUInt(iris),0)} } }
            };
            string portrait = Folder + dressName + "Portrait.png";
            if (File.Exists(portrait)) preset.Icon = Texture(portrait);
            EditorUtility.SetDirty(preset);
            RegisterPreset(preset);
        }
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
