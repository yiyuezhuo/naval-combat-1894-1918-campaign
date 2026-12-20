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
    [MenuItem("UMA/Import Illustrated Female Knights")]
    public static void ImportFemaleKnights()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the knight wardrobes in Edit Mode.");

        MakeKnight(false);
        MakeKnight(true);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void MakeKnight(bool azure)
    {
        string key = azure ? "AzureKnight" : "IvoryKnight";
        var fabric = Texture(Folder + key + "Fabric.png");
        UMAWardrobeRecipe Cloth(string id, string title, string slot) =>
            Hair(key + id, title, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Mask(string id, string slot, Func<Vector3, bool> inside) =>
            CoveredSurface(key + id, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slot), inside);

        var outfit = Cloth("Outfit", azure ? "Sapphire Fleur-de-Lis Surcoat" : "Ivory Cuirass and Split Surcoat", "Chest");
        outfit.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        bool UnderOutfit(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .23f && p.z > 1.09f && p.z < 1.575f) return true;
            if (x < .15f && p.z >= 1.575f && p.z < 1.666f) return true;
            float along = (x-.175f)*.71f + (1.621f-p.z)*.704f;
            return x > .192f && p.z > 1.12f && along < (azure ? .502f : .275f);
        }
        outfit.MeshHideAssets = new[] {"1002", "1004", "1005"}.Select(id =>
            Mask("Coverage" + id, Body + id, UnderOutfit)).ToList();
        EditorUtility.SetDirty(outfit);
        var boots = Cloth("Footwear", azure ? "Sapphire Armored Ankle Boots" : "Ivory Greaves and Sabatons", "Feet");
        float bootTop = azure ? .292f : .617f;
        boots.MeshHideAssets = new List<MeshHideAsset> { PartCoverage(boots, Body+"1004", p => p.z < bootTop) };
        var parts = new List<UMATextRecipe> {
            outfit, Hair(key + "Hair", azure ? "Wavy Flaxen Hair" : "Indigo Knight Ponytail", Texture(Folder + key + "Fringe.png")),
            Cloth("Headwear", azure ? "Sapphire Hair Ribbon" : "Winged Gold Hairband", "Helmet"), boots
        };
        if (azure)
        {
            var hose = Cloth("Hosiery", "Gilt Diamond Thigh Highs", "Socks");
            hose.MeshHideAssets = new List<MeshHideAsset> { PartCoverage(hose, Body+"1004", p => p.z < .942f) };
            boots.MeshHideAssets.Add(PartCoverage(boots, key+"Hosiery", p => p.z < bootTop));
            EditorUtility.SetDirty(hose);
            parts.Add(hose);
        }
        EditorUtility.SetDirty(boots);
        string label = azure ? "Female Knight 2" : "Female Knight";
        var preset = Asset<UMAPreset>(label);
        preset.WardrobeRecipes = parts.ToArray();
        var eye = azure ? ShionaHeadControls.EyeStyle.Sakura : ShionaHeadControls.EyeStyle.Hero;
        Color32 iris = azure ? new Color32(89,137,199,255) : new Color32(116,104,161,255);
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = parts.Select(p => p.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(eye)),
                new DnaDef("eyeSize",azure ? .36f : .32f), new DnaDef("eyeAspect",azure ? .49f : .40f),
                new DnaDef("eyeTilt",azure ? .50f : .55f), new DnaDef("eyeSpacing",.48f),
                new DnaDef("lowerFaceTaper",azure ? .67f : .73f), new DnaDef("jawWidth",azure ? .40f : .38f),
                new DnaDef("headWidth",azure ? .44f : .42f), new DnaDef("headSize",.57f),
                new DnaDef("browHeight",azure ? .48f : .44f), new DnaDef("mouthClosed",1f),
                new DnaDef("mouthWidth",azure ? .38f : .42f), new DnaDef("waist",azure ? .32f : .34f),
                new DnaDef("shoulderWidth",azure ? .29f : .34f), new DnaDef("armWidth",.40f),
                new DnaDef("forearmWidth",.40f), new DnaDef("legsSize",.40f), new DnaDef("lowerWeight",.35f),
                new DnaDef("legSeparation",.24f), new DnaDef("feetSize",.40f)
            },
            Colors = new[] {new SharedColorDef("Eyes",2) {channels = new[] {new ColorDef(0,ColorDef.ToUInt(iris),0)}}}
        };
        if (File.Exists(Folder + key + "Portrait.png")) preset.Icon = Texture(Folder + key + "Portrait.png");
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
