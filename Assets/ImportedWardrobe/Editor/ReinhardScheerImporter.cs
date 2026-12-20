using System;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class ReinhardScheerImporter
{
    const string Folder = "Assets/ImportedWardrobe/Scheer/";
    const string Race = "Human Male 3.0";

    [MenuItem("Tools/Wardrobe/Import Reinhard Scheer")]
    public static void Import()
    {
        var pieces = new[] {
            new NavyJapanImporter.Part("ServiceCoat", "ServiceCoat", "Chest", "TopUnderlayer",
                NavyJapanImporter.UnderJacket, 1002, 1005) { DisplayName = "Double-Breasted Service Coat" },
            new NavyJapanImporter.Part("PeakedCap", "PeakedCap", "Helmet", null, null)
                { DisplayName = "Cockade Cap" },
            new NavyJapanImporter.Part("FacialHair", "FacialHair", "Beard", null, null)
                { DisplayName = "Moustache and Goatee" }
        };
        NavyJapanImporter.ImportOutfit("Scheer", "Imperial Navy", pieces, new[] { "Male" });
        var beardMaterial = AssetDatabase.LoadAssetAtPath<Material>(
            Folder + "FacialHair/ImperialNavyFacialHair.mat");
        beardMaterial.SetFloat("_AlphaClip", 1f);
        beardMaterial.SetFloat("_Cutoff", .26f);
        beardMaterial.EnableKeyword("_ALPHATEST_ON");
        beardMaterial.SetOverrideTag("RenderType", "TransparentCutout");
        beardMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        EditorUtility.SetDirty(beardMaterial);
        var index = UMAAssetIndexer.Instance;
        var coat = (UMAWardrobeRecipe)index.GetRecipe("ImperialNavyServiceCoatMale_Recipe", false);
        var trousers = index.GetAsset<SlotDataAsset>("RoyalNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            Folder + "ServiceCoat/CoveredServiceTrousers.asset", trousers, p => p.z > .987f));
        EditorUtility.SetDirty(coat);
        UpdatePreset();
    }

    public static void UpdatePreset()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Update the portrait in Edit Mode.");
        var index = UMAAssetIndexer.Instance;
        var face = JohnJellicoeImporter.ImportFace(index, Folder, "Scheer", null);
        var parts = new[] {"ImperialNavyServiceCoatMale_Recipe", "ImperialNavyPeakedCapMale_Recipe",
            "ImperialNavyFacialHairMale_Recipe", "RoyalNavyServiceTrousersMale_Recipe",
            "RussianNavyShoesMale_Recipe", "bb_Male_Military_Hair_Recipe", "Eyebrows_Thin_Average", face.name}
            .Select(n => index.GetRecipe(n, false)).ToArray();
        if (parts.Any(p => !p)) throw new InvalidOperationException("Missing a Scheer wardrobe recipe.");
        var stock = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/ImportedWardrobe/Jellicoe/John Jellicoe.asset");
        var colors = AvatarDefinition.FromCompressedString(stock.Definition.ToCompressedString()).Colors;
        for (int i = 0; i < colors.Length; i++)
        {
            if (colors[i].name == "Hair") colors[i].shaderParms = new[] {
                "Color;#514C47FF;_RootColor", "Color;#797570FF;_BaseColor", "Color;#A9A49DFF;_Tip_Color"};
            if (colors[i].name == "Eyes") colors[i].channels[0].mCol = ColorDef.ToUInt(new Color32(144,154,155,255));
        }
        var preset = RoseDressImporter.Asset<UMAPreset>(Folder + "Reinhard Scheer.asset");
        preset.Definition = new AvatarDefinition {
            RaceName = Race, Colors = colors, Wardrobe = parts.Select(p => p.name).ToArray(),
            Dna = new[] {
                new DnaDef("shoulderWidth",.56f), new DnaDef("upperMuscle",.46f), new DnaDef("upperWeight",.50f),
                new DnaDef("waist",.47f), new DnaDef("neckThickness",.54f), new DnaDef("headSize",.50f),
                new DnaDef("headWidth",.53f), new DnaDef("EyePosition",.86f), new DnaDef("eyeSize",.46f),
                new DnaDef("eyeSpacing",.54f), new DnaDef("BrowPosition",.56f), new DnaDef("eyeDepth",.53f),
                new DnaDef("cheekPosition",.58f), new DnaDef("cheekSize",.43f), new DnaDef("cheekWidth",.62f),
                new DnaDef("lowCheekPronounced",.52f), new DnaDef("jawsSize",.64f), new DnaDef("jawsPosition",.47f),
                new DnaDef("chinPosition",.55f), new DnaDef("chinPronounced",.60f), new DnaDef("chinSize",.54f),
                new DnaDef("nosePosition",.41f), new DnaDef("noseSize",.58f), new DnaDef("nosePronounced",.59f),
                new DnaDef("noseWidth",.56f), new DnaDef("mouthSize",.56f), new DnaDef("lipsSize",.37f)
            }
        };
        preset.WardrobeRecipes = parts;
        preset.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "ScheerPortrait.png");
        EditorUtility.SetDirty(preset);
        AnimeFemaleImporter.RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
