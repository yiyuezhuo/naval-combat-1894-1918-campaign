using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import Poppy Pinafore")]
    public static void ImportPoppy()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        const string key = "GalleryPoppy";
        AddEyeStyles(Asset<DNAGroup>("AnimeFace"));
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        controls.poppyPortrait = Texture(Folder + key + "Face.png");
        controls.poppyRegions = Texture(Folder + key + "Regions.png", true);
        EditorUtility.SetDirty(controls);

        var fabric = Texture(Folder + key + "Fabric.png");
        var dress = Hair(key + "Outfit", "Poppy Blouse and Pleated Pinafore", fabric,
            wardrobeSlot: "Chest", shader: "UMA/Illustrated Fabric");
        dress.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        bool UnderBlouse(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .210f && p.z > 1.114f && p.z < 1.647f) return true;
            if (x >= .108f && x < .196f && p.z >= 1.647f && p.z < 1.68f) return true;
            if (x < .069f && p.z >= 1.56f && p.z < 1.681f) return true;
            float arm = (x - .175f) * .71f + (1.621f - p.z) * .704f;
            return x > .174f && p.z > 1.08f && arm > -.023f && arm < .532f;
        }
        dress.MeshHideAssets = new[] { "1002", "1004", "1005" }.Select(id =>
            CoveredSurface(key + "Coverage" + id, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(Body + id), UnderBlouse)).ToList();
        EditorUtility.SetDirty(dress);

        var parts = new[]
        {
            dress,
            Hair(key + "Hair", "Poppy Low Twin Tails", Texture(Folder + key + "HairColor.png")),
            Hair(key + "Headwear", "Poppy Marigold Ties", fabric, wardrobeSlot: "Helmet", shader: "UMA/Illustrated Fabric"),
            AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + "WhiteSchoolKneeSocks_Wardrobe.asset"),
            AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + "BurgundyAnkleStrapShoes_Wardrobe.asset")
        };
        var preset = Asset<UMAPreset>("Poppy Pinafore");
        preset.WardrobeRecipes = parts;
        preset.Definition = new AvatarDefinition
        {
            RaceName = RaceName,
            Wardrobe = parts.Select(r => r.name).ToArray(),
            Dna = new[]
            {
                new DnaDef(ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Poppy)),
                new DnaDef("headSize", 1f), new DnaDef("headWidth", .68f),
                new DnaDef("chinSize", .245f), new DnaDef("lowerFaceTaper", .26f), new DnaDef("jawWidth", .53f),
                new DnaDef("eyeSize", .675f), new DnaDef("eyeAspect", .635f),
                new DnaDef("eyeTilt", .485f), new DnaDef("eyeSpacing", .49f),
                new DnaDef("mouthClosed", 1f), new DnaDef("mouthWidth", .35f),
                new DnaDef("shoulderWidth", .13f), new DnaDef("waist", .455f), new DnaDef("armWidth", .31f),
                new DnaDef("height", .09f), new DnaDef("handsSize", .36f), new DnaDef("armLength", .32f),
                new DnaDef("breastSize", .07f), new DnaDef("upperWeight", .29f),
                new DnaDef("legsSize", .28f), new DnaDef("legSeparation", .22f),
                new DnaDef("lowerWeight", .29f), new DnaDef("feetSize", .4f)
            },
            Colors = new[] { new SharedColorDef("Eyes", 2)
            {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(247, 192, 52, 255)), 0) }
            } }
        };
        preset.Icon = Texture(Folder + key + "Portrait.png");
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
