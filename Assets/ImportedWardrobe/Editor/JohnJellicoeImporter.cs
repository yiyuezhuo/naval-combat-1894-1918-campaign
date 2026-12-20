using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class JohnJellicoeImporter
{
    const string Folder = "Assets/ImportedWardrobe/Jellicoe/";
    const string Race = "Human Male 3.0";

    [MenuItem("Tools/Wardrobe/Import John Jellicoe")]
    public static void Import()
    {
        var parts = new[]
        {
            new NavyJapanImporter.Part("ServiceCoat", "ServiceCoat", "Chest", "TopUnderlayer",
                NavyJapanImporter.UnderJacket, 1002, 1005) { DisplayName = "Double-Breasted Service Coat" },
            new NavyJapanImporter.Part("PeakedCap", "PeakedCap", "Helmet", null, null)
                { DisplayName = "Admiral's Peaked Cap" },
            new NavyJapanImporter.Part("ServiceTrousers", "ServiceTrousers", "Legs", "BottomUnderlayer",
                p => p.z < 1.271f && (p.z > .103f || (p.z > .058f && p.y > -.005f)), 1002, 1004) { DisplayName = "Service Trousers" }
        };
        NavyJapanImporter.ImportOutfit("Jellicoe", "Royal Navy", parts, new[] { "Male" });
        var index = UMAAssetIndexer.Instance;
        var coat = (UMAWardrobeRecipe)index.GetRecipe("RoyalNavyServiceCoatMale_Recipe", false);
        var trouserSlot = index.GetAsset<SlotDataAsset>("RoyalNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            Folder + "ServiceCoat/CoveredServiceTrousers.asset", trouserSlot, p => p.z > .987f));
        EditorUtility.SetDirty(coat);
        ImportPortraits();
    }

    [MenuItem("Tools/Wardrobe/Update Jellicoe and Beatty Portraits")]
    public static void ImportPortraits()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Update the portraits in Edit Mode.");
        var index = UMAAssetIndexer.Instance;
        var body = new UMAData.UMARecipe();
        var race = index.GetRace(Race);
        race.baseRaceRecipe.Load(body, race);
        var head = body.slotDataList.Single(s => s?.slotName == "UMA30_Body_UDIM1001_baked_Human Male 3.0").asset;
        WritePreset("John Jellicoe", "Jellicoe", index, head);
        WritePreset("David Beatty", "Beatty", index, head);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void WritePreset(string label, string id, UMAAssetIndexer index, SlotDataAsset head)
    {
        bool jellicoe = id == "Jellicoe";
        var face = ImportFace(index, Folder, id, Sculpt(id, head));
        var stock = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/UMA/UMA3/Presets/Eddie.asset");
        // Copy through the public recipe format to keep the stock palette independent.
        var definition = AvatarDefinition.FromCompressedString(stock.Definition.ToCompressedString());
        definition.RaceName = Race;
        var recipes = new[] { "RoyalNavyServiceCoatMale_Recipe", "RoyalNavyPeakedCapMale_Recipe",
            "RoyalNavyServiceTrousersMale_Recipe", face.name, "RussianNavyShoesMale_Recipe",
            "bb_Male_Military_Hair_Recipe", jellicoe ? "Eyebrows_Thin_Average" : "Eyebrows_Average_Average" }
            .Select(name => index.GetRecipe(name, false)).ToArray();
        if (recipes.Any(r => !r)) throw new InvalidOperationException("Missing wardrobe piece for " + label);
        definition.Wardrobe = recipes.Select(r => r.name).ToArray();
        definition.Colors = definition.Colors.Where(c =>
            c.name == "Eyes" || c.name == "Skin" || c.name == "Hair" || c.name == "Brows").ToArray();
        for (int i = 0; i < definition.Colors.Length; i++)
        {
            ref var c = ref definition.Colors[i];
            if (c.name == "Hair") c.shaderParms = new[] {"Color;#443C38FF;_RootColor",
                "Color;#615854FF;_BaseColor", "Color;#867C75FF;_Tip_Color"};
            if (c.name == "Skin") c.shaderParms = c.shaderParms.Concat(new[] {
                "Vector;0.10,0.35,0,0;_Smoothness_Remap", "Float;0.07;_OilLobeWeight" }).ToArray();
            if (c.name == "Eyes") c.channels[0].mCol = ColorDef.ToUInt(new Color32(145,142,128,255));
            if (c.name == "Brows") c.channels[0].mCol = ColorDef.ToUInt(new Color32(99,85,77,255));
        }
        DnaDef Feature(string name, float john, float david) => new DnaDef(name, jellicoe ? john : david);
        definition.Dna = new[] {
            new DnaDef("shoulderWidth",.52f), new DnaDef("upperMuscle",.44f), new DnaDef("upperWeight",.47f),
            new DnaDef("waist",.47f), new DnaDef("neckThickness",.52f), new DnaDef("headSize",.50f),
            Feature("headWidth",.49f,.59f), Feature("EyePosition",.91f,.78f),
            Feature("eyeSize",.47f,.40f), Feature("eyeSpacing",.49f,.53f),
            Feature("BrowPosition",.51f,.61f), Feature("eyeDepth",.55f,.48f),
            Feature("cheekPosition",.59f,.48f), Feature("cheekSize",.37f,.53f),
            Feature("cheekWidth",.52f,.61f), Feature("lowCheekPronounced",.38f,.65f),
            Feature("jawsSize",.42f,.78f), Feature("jawsPosition",.54f,.38f),
            Feature("chinPosition",.62f,.44f), Feature("chinPronounced",.55f,.65f),
            Feature("chinSize",.48f,.69f), Feature("nosePosition",.30f,.54f),
            Feature("noseSize",.62f,.53f), Feature("nosePronounced",.67f,.53f),
            Feature("noseWidth",.41f,.62f), Feature("mouthSize",.51f,.65f),
            Feature("lipsSize",.30f,.33f)
        };
        var preset = RoseDressImporter.Asset<UMAPreset>(Folder + label + ".asset");
        preset.Definition = definition;
        preset.WardrobeRecipes = recipes;
        preset.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + id + "Portrait.png");
        EditorUtility.SetDirty(preset);
        AnimeFemaleImporter.RegisterPreset(preset);
    }

    internal static UMAWardrobeRecipe ImportFace(UMAAssetIndexer index, string folder, string id, MeshModifier sculpt,
        string baseName = "Aged_U", string race = Race)
    {
        const string source = "Assets/UMA/UMA3/Textures/AlternateFaces/";
        var baseFace = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(source + baseName + "_Overlay.asset");
        var overlay = RoseDressImporter.Asset<OverlayDataAsset>(folder + id + "Face_Overlay.asset");
        EditorUtility.CopySerialized(baseFace, overlay);
        overlay.name = id + "Face_Overlay";
        overlay._oldOverlayName = "";
        var skin = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + id + "Face.png");
        if (!skin) throw new InvalidOperationException("Missing face texture for " + id);
        overlay.textureList[0] = skin;
        overlay.textureNames[0] = skin.name;
        RoseDressImporter.Register(index, overlay, overlay.overlayName);
        EditorUtility.SetDirty(overlay);
        var aged = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(source + baseName + "_Wardrobe.asset");
        var face = RoseDressImporter.Asset<UMAWardrobeRecipe>(folder + id + "Face_Recipe.asset");
        face.DisplayValue = id;
        face.recipeType = aged.recipeType;
        face.wardrobeSlot = aged.wardrobeSlot;
        face.compatibleRaces = new List<string> { race };
        face.recipeString = aged.recipeString.Replace(baseFace.overlayName, overlay.overlayName);
        face.MeshModifiers = sculpt ? new List<MeshModifier> { sculpt } : new List<MeshModifier>();
        var icon = folder + id + "FacePreview.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(icon))
        {
            WardrobeThumbnailUtility.Configure(icon);
            face.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb> {
                new WardrobeRecipeThumb(race, AssetDatabase.LoadAssetAtPath<Sprite>(icon)) };
        }
        RoseDressImporter.Register(index, face, face.name);
        EditorUtility.SetDirty(face);
        return face;
    }

    // The baked male head stores X across, negative Y forward and Z up in metres.
    // Smooth fields cross the lip seam on both lips without disturbing eyelids or teeth.
    static MeshModifier Sculpt(string id, SlotDataAsset head)
    {
        bool john = id == "Jellicoe";
        var asset = RoseDressImporter.Asset<MeshModifier>(Folder + id + "Features.asset");
        string key = string.IsNullOrEmpty(head.sourceSlot) ? head.slotName : head.sourceSlot;
        var changes = new VertexDeltaAdjustmentCollection();
        for (int i = 0; i < head.meshData.vertexCount; i++)
        {
            Vector3 p = head.meshData.vertices[i];
            float x = Mathf.Abs(p.x);
            float Field(float cx, float cy, float cz, float rx, float ry, float rz)
            {
                float dx = (x-cx)/rx, dy = (p.y-cy)/ry, dz = (p.z-cz)/rz;
                return Mathf.Exp(-(dx*dx + dy*dy + dz*dz));
            }
            float bridge = Field(0,-.096f,1.831f,.011f,.021f,.021f);
            float tip = Field(0,-.108f,1.813f,.012f,.014f,.010f);
            float lipCorner = Field(.025f,-.077f,1.778f,.009f,.011f,.008f);
            float chinSide = Field(.024f,-.062f,1.745f,.018f,.029f,.017f);
            float chin = Field(0,-.076f,1.739f,.028f,.020f,.013f);
            Vector3 delta = new Vector3(Mathf.Sign(p.x) * chinSide * (john ? -.0022f : .0035f),
                (john ? -.0028f : .0006f)*bridge - (john ? .0015f : .003f)*chin,
                (john ? -.0036f : .0012f)*tip - (john ? .0013f : .0007f)*lipCorner);
            if (delta.sqrMagnitude < 2.5e-11f) continue;
            changes.vertexAdjustments.Add(new VertexDeltaAdjustment {
                slotName = key, vertexIndex = i, weight = 1f, delta = delta
            });
        }
        asset.EditorModifiers = new List<MeshModifier.Modifier> { new MeshModifier.Modifier {
            ModifierName = id, SlotName = key, keepAsIs = true, manuallyModified = true,
            Scale = 1f, adjustments = changes
        }};
        asset.SyncRuntimeModifiersFromEditorModifiers();
        EditorUtility.SetDirty(asset);
        return asset;
    }
}
