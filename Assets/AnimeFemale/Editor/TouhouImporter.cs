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
    [MenuItem("UMA/Import Illustrated Touhou Presets")]
    public static void ImportTouhou()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the Touhou wardrobes in Edit Mode.");

        MakeTouhou("Reimu", "Hakurei Reimu", "Scarlet Shrine Maiden Dress", "Dark Temple Locks", "Embroidered Shrine Bow",
            "Gathered White Ankle Socks", "Oxblood Mary Janes", ShionaHeadControls.EyeStyle.Cameo,
            new Color32(141, 51, 62, 255), .43f, .48f, .60f, .226f);
        MakeTouhou("AliceMargatroid", "Alice Margatroid", "Dollmaker's Capelet Dress", "Golden Bob", "Lace-Edged Red Headband",
            "Ivory Boot Socks", null, ShionaHeadControls.EyeStyle.Hero,
            new Color32(44, 102, 199, 255), .44f, .51f, .63f, .335f);
        MakeTouhou("Koishi", "Komeiji Koishi", "Buttercup Jacket and Green Skirt", "Wavy Mint Bob", "Black Hat with Canary Ribbon",
            "Ruffled Charcoal Anklets", "Violet Heart Shoes", ShionaHeadControls.EyeStyle.Sakura,
            new Color32(69, 140, 104, 255), .42f, .50f, .56f, .228f);
        MakeTouhou("Daiyousei", "Daiyousei", "Blue Fairy Pinafore", "Green Side Ponytail", "Buttercup Ponytail Bow",
            "Frilled White Anklets", "Cobalt Mary Janes", ShionaHeadControls.EyeStyle.Hero,
            new Color32(52, 99, 201, 255), .47f, .53f, .55f, .230f);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void MakeTouhou(string key, string label, string dressTitle, string hairTitle, string headTitle,
        string socksTitle, string shoesTitle, ShionaHeadControls.EyeStyle eye, Color32 iris,
        float eyeSize, float eyeAspect, float taper, float sockTop)
    {
        var fabric = Texture(Folder + key + "Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix, string title, string slot) =>
            Hair(key + suffix, title, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Mask(string suffix, string slot, Func<Vector3, bool> covered) =>
            CoveredSurface(key + suffix, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slot), covered);

        bool shrine = key == "Reimu";
        var dress = Cloth("Outfit", dressTitle, "Chest");
        dress.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        bool Covered(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .230f && p.z > 1.03f && p.z < 1.552f) return true;
            if (x < (shrine ? .113f : .151f) && p.z >= 1.552f && p.z < 1.654f) return true;
            float along = (x-.175f)*.71f + (1.621f-p.z)*.704f;
            if (shrine) return x > .225f && p.z > 1.14f && along > .14f && along < .46f;
            return x > .198f && p.z > 1.16f && along < (key == "Koishi" ? .505f : .13f);
        }
        dress.MeshHideAssets = new[] { "1002", "1004", "1005" }.Select(id => Mask("Coverage"+id, Body+id, Covered)).ToList();
        EditorUtility.SetDirty(dress);

        var socks = Cloth("Hosiery", socksTitle, "Socks");
        socks.MeshHideAssets = new List<MeshHideAsset> { PartCoverage(socks, Body+"1004", p => p.z < sockTop) };
        EditorUtility.SetDirty(socks);
        bool Toe(Vector3 p) => p.z < .035f || (p.y < -.067f && p.z < .067f);
        UMAWardrobeRecipe shoes;
        if (shoesTitle == null)
        {
            shoes = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder+"PeriodLaceBoots_Wardrobe.asset");
            var sockMask = PartCoverage(shoes, key+"Hosiery", p => p.z < .246f);
            if (!shoes.MeshHideAssets.Contains(sockMask)) shoes.MeshHideAssets.Add(sockMask);
        }
        else
        {
            shoes = Cloth("Shoes", shoesTitle, "Feet");
            shoes.MeshHideAssets = new List<MeshHideAsset> { PartCoverage(shoes, Body+"1004", Toe), PartCoverage(shoes, key+"Hosiery", p => key == "Koishi" ? p.z < .164f : Toe(p)) };
        }
        EditorUtility.SetDirty(shoes);
        var parts = new UMATextRecipe[] { dress, Hair(key+"Hair", hairTitle, Texture(Folder+key+"Fringe.png")),
            Cloth("Headwear", headTitle, "Helmet"), socks, shoes };
        var preset = Asset<UMAPreset>(label);
        preset.WardrobeRecipes = parts;
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = parts.Select(p => p.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(eye)),
                new DnaDef("eyeSize",eyeSize), new DnaDef("eyeAspect",eyeAspect), new DnaDef("eyeTilt",shrine ? .51f : .48f),
                new DnaDef("eyeSpacing",.49f), new DnaDef("lowerFaceTaper",taper), new DnaDef("headWidth",.47f),
                new DnaDef("jawWidth",.41f), new DnaDef("headSize",.68f), new DnaDef("browHeight",.48f),
                new DnaDef("mouthClosed",1f), new DnaDef("mouthWidth",.37f), new DnaDef("waist",.34f),
                new DnaDef("shoulderWidth",.26f), new DnaDef("armWidth",.39f), new DnaDef("forearmWidth",.39f),
                new DnaDef("legsSize",.40f), new DnaDef("lowerWeight",.36f), new DnaDef("feetSize",.38f),
                new DnaDef("legSeparation",.25f)
            },
            Colors = new[] { new SharedColorDef("Eyes",2) { channels = new[] { new ColorDef(0,ColorDef.ToUInt(iris),0) } } }
        };
        string portrait = Folder+key+"Portrait.png";
        if (File.Exists(portrait)) preset.Icon = Texture(portrait);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
