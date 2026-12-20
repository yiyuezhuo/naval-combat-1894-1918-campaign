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
    [MenuItem("UMA/Import Illustrated Japanese Uniforms, Valkyrie and Ninja")]
    public static void ImportUniformFantasy()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the wardrobes in Edit Mode.");

        MakeUniformFantasy("Seifuku", "Japanese Schoolgirl - Sailor Uniform", "Summer Sailor Uniform",
            "Straight Ink Hair", null, null, ShionaHeadControls.EyeStyle.Sakura, new Color32(92, 85, 107, 255));
        MakeUniformFantasy("AcademyBlazer", "Japanese Schoolgirl - Blazer Uniform", "Blazer and Tartan Skirt",
            "Long Ink Hair", "Silver Hairpins", null, ShionaHeadControls.EyeStyle.Cameo, new Color32(73, 79, 103, 255));
        MakeUniformFantasy("WingedValkyrie", "Valkyrie", "Gilded Cuirass and Feather Mantle",
            "Chestnut Windswept Hair", "Winged Diadem", "Winged Gold Greaves", ShionaHeadControls.EyeStyle.Hero, new Color32(147, 83, 168, 255));
        MakeUniformFantasy("Kunoichi", "Female Ninja", "Crimson Wrap Tunic and Shorts",
            "High Side Ponytail", "Crimson Ponytail Ribbon", "Open-Toe Shin Guards", ShionaHeadControls.EyeStyle.Hero, new Color32(130, 59, 71, 255));
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void MakeUniformFantasy(string key, string label, string garmentName, string hairName,
        string headwearName, string footwearName, ShionaHeadControls.EyeStyle eyes, Color32 iris)
    {
        bool sailor = key == "Seifuku", blazer = key == "AcademyBlazer", ninja = key == "Kunoichi";
        bool student = sailor || blazer;
        var fabric = Texture(Folder + key + "Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix, string title, string slot) =>
            Hair(key + suffix, title, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Mask(string id, string slot, Func<Vector3,bool> enclosed) =>
            CoveredSurface(id, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slot), enclosed);

        var outfit = Cloth("Outfit", garmentName, "Chest");
        outfit.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        bool UnderClothing(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .235f && p.z > 1.095f && p.z < 1.575f) return true;
            if (x < (student ? .158f : .113f) && p.z >= 1.575f && p.z < 1.659f) return true;
            if (blazer && x > .19f && x < .551f && p.z > 1.18f) return true;
            return sailor && x > .18f && x < .261f && p.z > 1.55f;
        }
        outfit.MeshHideAssets = new[] {"1002", "1004", "1005"}.Select(id =>
            Mask(key + "CostumeCoverage" + id, Body + id, UnderClothing)).ToList();
        EditorUtility.SetDirty(outfit);
        var parts = new List<UMATextRecipe> {outfit,
            Hair(key + "Hair", hairName, Texture(Folder + key + "Fringe.png"))};
        if (headwearName != null) parts.Add(Cloth("Headwear", headwearName, "Helmet"));
        if (student)
        {
            parts.Add(ExistingPiece("MagicSchoolHosiery"));
            parts.Add(ExistingPiece("MagicSchoolShoes"));
            parts.Add(BlackUnderlayer());
        }
        else
        {
            var footwear = Cloth("Footwear", footwearName, "Feet");
            bool UnderBoot(Vector3 p) => p.z < (ninja ? .545f : .599f) && (!ninja || p.y > -.080f);
            footwear.MeshHideAssets = new List<MeshHideAsset> {PartCoverage(footwear, Body + "1004", UnderBoot)};
            if (ninja)
            {
                var stockings = Cloth("Hosiery", "Crimson-Banded Thigh Highs", "Socks");
                stockings.MeshHideAssets = new List<MeshHideAsset> {PartCoverage(stockings, Body + "1004",
                    p => p.z > .120f && p.z < .938f)};
                footwear.MeshHideAssets.Add(PartCoverage(footwear, key + "Hosiery", p => p.z < .55f));
                EditorUtility.SetDirty(stockings);
                parts.Add(stockings);
            }
            EditorUtility.SetDirty(footwear);
            parts.Add(footwear);
        }
        var preset = Asset<UMAPreset>(label);
        preset.WardrobeRecipes = parts.ToArray();
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = parts.Select(p => p.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(eyes)),
                new DnaDef("mouthClosed", 1f), new DnaDef("eyeSize", sailor ? .40f : blazer ? .37f : ninja ? .34f : .46f),
                new DnaDef("eyeAspect", ninja ? .42f : .50f), new DnaDef("eyeTilt", ninja ? .57f : .50f),
                new DnaDef("eyeSpacing", .49f), new DnaDef("lowerFaceTaper", sailor ? .63f : ninja ? .76f : .70f),
                new DnaDef("headWidth", student ? .44f : .42f), new DnaDef("jawWidth", .38f),
                new DnaDef("browHeight", ninja ? .43f : .49f), new DnaDef("mouthWidth", .40f),
                new DnaDef("waist", student ? .36f : .32f), new DnaDef("headSize", student ? .59f : .60f),
                new DnaDef("armWidth", .40f), new DnaDef("forearmWidth", .40f), new DnaDef("shoulderWidth", student ? .28f : .34f),
                new DnaDef("legsSize", .39f), new DnaDef("lowerWeight", .34f),
                new DnaDef("legSeparation", student ? .21f : .29f), new DnaDef("feetSize", .40f)
            },
            Colors = new[] {new SharedColorDef("Eyes", 2) {channels = new[] {new ColorDef(0, ColorDef.ToUInt(iris), 0)}}}
        };
        string portrait = Folder + key + "Portrait.png";
        if (File.Exists(portrait)) preset.Icon = Texture(portrait);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
