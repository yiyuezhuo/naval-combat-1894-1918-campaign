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
    [MenuItem("UMA/Import Lily Seraph")]
    public static void ImportLilySeraph()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import Lily Seraph in Edit Mode.");

        var fabric = Texture(Folder + "LilySeraphFabric.png");
        var dress = Hair("LilySeraphGown", "Lily Seraph Gown", fabric, wardrobeSlot: "Chest", shader: "UMA/Illustrated Fabric");
        dress.MeshHideAssets = new[] { 1002, 1004, 1005 }.Select(id =>
            AssetDatabase.LoadAssetAtPath<MeshHideAsset>(Folder + "ChapelCoverage" + id + ".asset")).ToList();
        dress.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        EditorUtility.SetDirty(dress);

        var hair = Hair("LilySeraphWaves", "Lily Seraph Waves", Texture(Folder + "LilySeraphBlondeColor.png"));
        var flowers = Hair("LilySeraphFlowers", "Lily Seraph Flower Ribbons", fabric,
            wardrobeSlot: "Helmet", shader: "UMA/Illustrated Fabric");
        var boots = Hair("LilySeraphBoots", "Lily Seraph Choir Boots", fabric,
            wardrobeSlot: "Feet", shader: "UMA/Illustrated Fabric");
        var coverage = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + "PeriodLaceBoots_Wardrobe.asset");
        boots.MeshHideAssets = new List<MeshHideAsset>(coverage.MeshHideAssets);
        EditorUtility.SetDirty(boots);

        var preset = Asset<UMAPreset>("Lily Seraph");
        preset.WardrobeRecipes = new UMATextRecipe[] { dress, hair, flowers, boots };
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName,
            Wardrobe = preset.WardrobeRecipes.Select(r => r.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura)),
                new DnaDef("mouthClosed", 1f), new DnaDef("eyeSize", .46f), new DnaDef("eyeAspect", .55f),
                new DnaDef("eyeSpacing", .51f), new DnaDef("eyeTilt", .47f), new DnaDef("browHeight", .49f),
                new DnaDef("headWidth", .43f), new DnaDef("chinSize", .51f), new DnaDef("jawWidth", .39f),
                new DnaDef("lowerFaceTaper", .73f), new DnaDef("mouthWidth", .40f), new DnaDef("headSize", .60f),
                new DnaDef("shoulderWidth", .32f), new DnaDef("waist", .38f)
            },
            Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(154, 147, 206, 255)), 0) } } }
        };
        string portrait = Folder + "LilySeraphPortrait.png";
        if (File.Exists(portrait)) preset.Icon = Texture(portrait);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
