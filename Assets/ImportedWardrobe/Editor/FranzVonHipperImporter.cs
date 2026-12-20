using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class FranzVonHipperImporter
{
    const string Folder = "Assets/ImportedWardrobe/Scheer/";
    const string Race = "Human Male 3.0";

    [MenuItem("Tools/Wardrobe/Import Franz von Hipper")]
    public static void Import()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import Hipper in Edit Mode.");

        var scheer = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "Reinhard Scheer.asset");
        var index = UMAAssetIndexer.Instance;
        var face = JohnJellicoeImporter.ImportFace(index, Folder, "Hipper", null);
        var beard = ImportBeard(index);
        var brows = index.GetRecipe("Eyebrows_Average_Average", false);
        var parts = scheer.WardrobeRecipes.Where(r => r.wardrobeSlot != face.wardrobeSlot &&
            r.wardrobeSlot != "Beard" && r.wardrobeSlot != "Hair" && r.wardrobeSlot != "Eyebrows")
            .Concat(new[] { face, beard, brows }).ToArray();

        var definition = AvatarDefinition.FromCompressedString(scheer.Definition.ToCompressedString());
        definition.Wardrobe = parts.Select(r => r.name).ToArray();
        var features = new Dictionary<string, float> {
            {"headWidth",.49f}, {"EyePosition",.73f}, {"eyeSize",.40f}, {"eyeDepth",.63f},
            {"eyeSpacing",.48f}, {"BrowPosition",.49f}, {"cheekWidth",.53f}, {"cheekSize",.37f},
            {"cheekPosition",.65f}, {"lowCheekPronounced",.63f}, {"jawsSize",.53f},
            {"jawsPosition",.54f}, {"chinSize",.60f}, {"chinPronounced",.66f}, {"chinPosition",.60f},
            {"nosePosition",.32f}, {"noseSize",.65f}, {"nosePronounced",.72f}, {"noseWidth",.48f},
            {"mouthSize",.46f}, {"lipsSize",.28f}
        };
        definition.Dna = definition.Dna.Select(d => features.TryGetValue(d.Name, out float value)
            ? new DnaDef(d.Name, value) : d).ToArray();
        for (int i = 0; i < definition.Colors.Length; i++)
        {
            ref var color = ref definition.Colors[i];
            if (color.name == "Hair") color.shaderParms = new[] {
                "Color;#2F2A28FF;_RootColor", "Color;#463E39FF;_BaseColor", "Color;#71675EFF;_Tip_Color"};
            if (color.name == "Brows") color.channels[0].mCol = ColorDef.ToUInt(new Color32(80,68,62,255));
        }
        var preset = RoseDressImporter.Asset<UMAPreset>(Folder + "Franz von Hipper.asset");
        preset.Definition = definition;
        preset.WardrobeRecipes = parts;
        preset.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "HipperPortrait.png");
        EditorUtility.SetDirty(preset);
        AnimeFemaleImporter.RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static UMAWardrobeRecipe ImportBeard(UMAAssetIndexer index)
    {
        var combined = new UMAData.UMARecipe();
        index.GetRecipe("Beard_Goatee_Bushy", false).Load(combined, index);
        var moustache = new UMAData.UMARecipe();
        index.GetRecipe("Mustache_Full_Bushy", false).Load(moustache, index);
        combined.Merge(moustache, false);

        var beard = RoseDressImporter.Asset<UMAWardrobeRecipe>(Folder + "HipperFacialHair_Recipe.asset");
        beard.recipeType = "Wardrobe";
        beard.wardrobeSlot = "Beard";
        beard.DisplayValue = "Hipper Moustache and Goatee";
        beard.compatibleRaces = new List<string> { Race };
        beard.Save(combined);
        string icon = Folder + "HipperBeardPreview.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(icon))
        {
            WardrobeThumbnailUtility.Configure(icon);
            beard.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb> {
                new WardrobeRecipeThumb(Race, AssetDatabase.LoadAssetAtPath<Sprite>(icon)) };
        }
        RoseDressImporter.Register(index, beard, beard.name);
        EditorUtility.SetDirty(beard);
        return beard;
    }
}
