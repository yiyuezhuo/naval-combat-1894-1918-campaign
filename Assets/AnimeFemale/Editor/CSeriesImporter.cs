using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    static JArray CSeriesRows() => JArray.Parse(File.ReadAllText("Tools/AnimeFemale/c_series.json"));

    static JArray CCollectionRows() => JArray.Parse(File.ReadAllText("Tools/AnimeFemale/c_collection.json"));

    static JArray AzureTwilightRows() => JArray.Parse(File.ReadAllText("Tools/AnimeFemale/azure_twilight.json"));

    [MenuItem("UMA/Import Celeste Noir")]
    public static void ImportCeleste() => ImportPortrait("celeste", (controls, face, regions) =>
        (controls.celestePortrait, controls.celesteRegions) = (face, regions));

    [MenuItem("UMA/Import Moonlit Yuki")]
    public static void ImportMoonlitYuki() => ImportPortrait("moonlit_yuki", (controls, face, regions) =>
        (controls.yukiPortrait, controls.yukiRegions) = (face, regions));

    [MenuItem("UMA/Import Amber Quill")]
    public static void ImportAmberQuill() => ImportPortrait("amber_quill", (controls, face, regions) =>
        (controls.quillPortrait, controls.quillRegions) = (face, regions));

    [MenuItem("UMA/Import Silver Camellia")]
    public static void ImportSilverCamellia() => ImportPortrait("silver_camellia", (controls, face, regions) =>
        (controls.camelliaPortrait, controls.camelliaRegions) = (face, regions));

    static void ImportPortrait(string source, Action<ShionaHeadControls, Texture2D, Texture2D> assign)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        var row = JObject.Parse(File.ReadAllText($"Tools/AnimeFemale/{source}.json"));
        AddEyeStyles(Asset<DNAGroup>("AnimeFace"));
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        assign(controls, Texture(Folder + row["key"] + "Face.png"), Texture(Folder + row["key"] + "Regions.png", true));
        EditorUtility.SetDirty(controls);
        ImportCSeriesCharacter(row);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("UMA/Import Ivory Nocturne and Aster Academy")]
    public static void ImportIvoryPair()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        AddEyeStyles(Asset<DNAGroup>("AnimeFace"));
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        controls.nocturnePortrait = Texture(Folder + "GalleryNocturneFace.png");
        controls.nocturneRegions = Texture(Folder + "GalleryNocturneRegions.png", true);
        controls.asterPortrait = Texture(Folder + "GalleryAsterFace.png");
        controls.asterRegions = Texture(Folder + "GalleryAsterRegions.png", true);
        EditorUtility.SetDirty(controls);
        foreach (var row in JArray.Parse(File.ReadAllText("Tools/AnimeFemale/ivory_pair.json")))
            ImportCSeriesCharacter(row);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("UMA/Import Azure Reader and ST14A")]
    public static void ImportAzureTwilight()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        foreach (var row in AzureTwilightRows()) ImportCSeriesCharacter(row);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("UMA/Import C5-C11 and School Characters")]
    public static void ImportCCollection()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        foreach (var row in CCollectionRows()) ImportCSeriesCharacter(row);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("UMA/Import C Series Characters")]
    public static void ImportCSeries()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        foreach (var row in CSeriesRows()) ImportCSeriesCharacter(row);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void ImportCSeriesCharacter(JToken row)
    {
        string key = (string)row["key"], label = (string)row["name"];
        bool collection = row["dna"] is JObject;
        int index = collection ? -1 : int.Parse(label.Substring(1)) - 1;
        bool isC1OrC2 = index == 0 || index == 1;
        bool openNeck = row.Value<bool>("openNeck");
        bool coversShoulders = row.Value<bool>("coversShoulders");
        var fabric = Texture(Folder + key + "Fabric.png");
        UMAWardrobeRecipe Piece(string suffix, string title, string slot) =>
            Hair(key + suffix, label + " " + title, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Cover(string name, string slot, Func<Vector3,bool> covered) =>
            CoveredSurface(key + name, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slot), covered);
        bool CoveredByDress(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (openNeck && p.z > 1.594f && x < .108f) return false;
            if (coversShoulders && x >= .108f && x < .196f && p.z >= 1.647f && p.z < 1.68f) return true;
            if (x < (index == 2 ? .144f : .210f) && p.z > 1.114f && p.z < 1.647f) return true;
            if (x < .069f && p.z >= 1.56f && p.z < 1.681f) return true;
            float arm = (x - .175f) * .71f + (1.621f - p.z) * .704f;
            // Keep the forearm visible inside C10's flared cuff when the elbow bends.
            float sleeveCoverage = label == "C10" ? .365f : .532f;
            return x > .174f && p.z > 1.08f && arm > (index == 2 ? .097f : -.023f) && arm < sleeveCoverage;
        }
        var dress = Piece("Outfit", (string)row["dress"], "Chest");
        dress.suppressWardrobeSlots = new List<string> { "Legs","TopUnderlayer" };
        dress.MeshHideAssets = new[]{"1002","1004","1005"}.Select(id => Cover("Coverage"+id,Body+id,CoveredByDress)).ToList();
        var hair = Hair(key+"Hair", label+" "+(string)row["hair"], Texture(Folder+key+"HairColor.png"));
        var hosiery = Piece("Hosiery", "Stockings", "Socks");
        hosiery.MeshHideAssets = new List<MeshHideAsset>{PartCoverage(hosiery, Body+"1004", p => p.z < (float)row["top"]-.006f)};
        bool lowShoes = collection || isC1OrC2;
        var shoes = Piece("Shoes", label is "Crimson Tie Blazer" or "Aster Academy" ? "Loafers" : lowShoes ? "Strap Shoes" : "Gilt Boots", "Feet");
        bool InsideShoe(Vector3 p) => lowShoes ? p.z < .031f || (p.y < -.049f && p.z < .067f) : p.z < .249f;
        shoes.MeshHideAssets = new List<MeshHideAsset>{PartCoverage(shoes, Body+"1004",InsideShoe),PartCoverage(shoes, key+"Hosiery",InsideShoe)};
        var parts = new List<UMAWardrobeRecipe> {dress,hair,hosiery,shoes};
        if (row.Value<string>("hat") is string hat) parts.Insert(2,Piece("Headwear",hat,"Helmet"));
        if (key == "GalleryNocturne") parts.Add(WhiteUnderlayer());
        foreach (var r in new[]{dress, hosiery, shoes}) EditorUtility.SetDirty(r);
        var preset = Asset<UMAPreset>(label);
        if (!ColorUtility.TryParseHtmlString("#"+(string)row["eyes"],out var eyes)) throw new InvalidDataException(key);
        var style = index==1 ? ShionaHeadControls.EyeStyle.Cameo : ShionaHeadControls.EyeStyle.Sakura;
        if (collection) style=Enum.Parse<ShionaHeadControls.EyeStyle>((string)row["eyeStyle"]);
        var dna = new Dictionary<string,float>
        {
            {ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(style)},
            {"headSize",collection ? .5f : new[]{.96f,.91f,.94f,.90f}[index]}, {"headWidth",isC1OrC2 ? .54f:.51f},
            {"chinSize",isC1OrC2 ? .34f:.38f},{"lowerFaceTaper",isC1OrC2 ? .48f:.58f},{"jawWidth",.43f},
            {"eyeSize",collection ? .5f : new[]{.78f,.68f,.77f,.68f}[index]},{"eyeAspect",.92f},{"eyeTilt",isC1OrC2 ? .43f:.56f},{"eyeSpacing",.48f},
            {"mouthClosed",1f},{"mouthWidth",.29f},{"shoulderWidth",isC1OrC2 ? .22f:.18f},{"waist",.24f},
            {"armWidth",.32f},{"legsSize",isC1OrC2 ? .27f:.33f},{"legSeparation",.20f},{"lowerWeight",.24f},{"feetSize",.42f}
        };
        if (row["dna"] is JObject overrides)
            foreach (var entry in overrides.Properties()) dna[entry.Name]=(float)entry.Value;
        preset.WardrobeRecipes = parts.ToArray();
        preset.Definition = new AvatarDefinition {
            RaceName=RaceName, Wardrobe=parts.Select(r=>r.name).ToArray(),
            Dna=dna.Select(d=>new DnaDef(d.Key,d.Value)).ToArray(),
            Colors=new[]{new SharedColorDef("Eyes",2){channels=new[]{new ColorDef(0,ColorDef.ToUInt(eyes),0)}}}
        };
        preset.Icon = Texture(Folder+key+"Portrait.png");
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }

    [MenuItem("UMA/Update C Series Icons")]
    public static void CSeriesIcons() => UpdateCSeriesIcons(CSeriesRows());

    [MenuItem("UMA/Update Azure Reader and ST14A Icons")]
    public static void AzureTwilightIcons() => UpdateCSeriesIcons(AzureTwilightRows());

    [MenuItem("UMA/Update C5-C11 and School Icons")]
    public static void CCollectionIcons() => UpdateCSeriesIcons(CCollectionRows());

    static void UpdateCSeriesIcons(JArray rows)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Update icons in Edit Mode.");
        AssetDatabase.Refresh();
        foreach (var row in rows)
        {
            var preset = Asset<UMAPreset>((string)row["name"]);
            preset.Icon = Texture(Folder+(string)row["key"]+"Portrait.png");
            EditorUtility.SetDirty(preset);
            foreach (var recipe in preset.WardrobeRecipes.Cast<UMAWardrobeRecipe>())
            {
                ConfigureWardrobeCompatibility(recipe,PreviewPath(recipe));
                EditorUtility.SetDirty(recipe);
            }
        }
        AssetDatabase.SaveAssets();
    }
}
