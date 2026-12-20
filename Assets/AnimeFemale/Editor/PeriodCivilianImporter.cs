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
    const string CivilRoot = "Assets/ImportedWardrobe/Civilians";
    const string CivilMesh = ".artifacts/wardrobe/Civilians";

    // A hem can move above the knee. UDIM 1004 contains the legs and feet,
    // and 1002 also includes the upper thighs. Only mask the fitted bodice.
    const float SkirtWaist = 1.10f;

    static List<MeshHideAsset> DressCoverage(string prefix, Func<Vector3, bool> inside,
        UMAData.UMARecipe maleBody = null)
    {
        SlotDataAsset Slot(int id) => maleBody == null
            ? UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(Body + id)
            : maleBody.slotDataList.Single(s => s?.slotName == Body + id + "_baked_" + TownMale).asset;
        return new List<MeshHideAsset>
        {
            CoveredSurface(prefix + "1002", Slot(1002), p => p.z > SkirtWaist && inside(p)),
            CoveredSurface(prefix + "1005", Slot(1005), inside)
        };
    }

    static void SaveCivilian(string path, string icon, string race, List<UMATextRecipe> pieces, DnaDef[] dna,
        string basis, Color32 iris, string hair, string skin = null)
    {
        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(basis);
        var definition = AvatarDefinition.FromCompressedString(source.Definition.ToCompressedString());
        definition.RaceName = race;
        definition.Wardrobe = pieces.Select(r => r.name).ToArray();
        definition.Dna = dna;
        for (int i = 0; i < definition.Colors.Length; i++)
        {
            if (definition.Colors[i].name == "Hair")
                definition.Colors[i].shaderParms = new[] { "Color;#231C19FF;_RootColor", $"Color;#{hair}FF;_BaseColor", "Color;#483B33FF;_Tip_Color" };
            if (skin != null && definition.Colors[i].name == "Skin")
            {
                var parameters = definition.Colors[i].shaderParms;
                for (int j = 0; j < parameters.Length; j++)
                    if (parameters[j].EndsWith(";_Base_Color", StringComparison.Ordinal))
                        parameters[j] = $"Color;#{skin}FF;_Base_Color";
            }
            if (definition.Colors[i].name == "Eyes")
                definition.Colors[i].channels[0].mCol = ColorDef.ToUInt(iris);
        }
        var preset = RoseDressImporter.Asset<UMAPreset>(path);
        preset.Definition = definition;
        preset.WardrobeRecipes = pieces.ToArray();
        preset.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(icon);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }

    [MenuItem("Tools/Wardrobe/Import Period Civilians")]
    public static void ImportPeriodCivilians()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        Directory.CreateDirectory(CivilRoot + "/Patterns");
        foreach (var robe in new[] { "Komon", "Furisode" })
            File.Copy($"{CivilMesh}/{robe}.png", Folder + "Meiji" + robe + "Fabric.png", true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var index = UMAAssetIndexer.Instance;
        var entries = new List<(string slot, string overlay, string recipe)>();
        UMATextRecipe Find(string name) => index.GetRecipe(name, false) ?? throw new InvalidDataException(name);
        foreach (var row in JArray.Parse(File.ReadAllText("Tools/Wardrobe/Civilians/styles.json")))
        {
            string key = (string)row[0], title = (string)row[1], dir = CivilRoot + "/" + key;
            var overlay = PeriodUniformAssets.Fabric(index, dir, "Civilian" + key + "Cloth");
            var suit = new List<UMATextRecipe>();
            foreach (var sex in new[] { "Male", "Female" })
            {
                for (int i = 2; i <= 4; ++i)
                {
                    string style = (string)row[i];
                    if (style == null) continue;
                    string display = style switch
                    {
                        "Bowler" => "Black Bowler Hat",
                        "TopHat" => "Silk Top Hat",
                        "LoungeJacket" => "Flannel Jacket and Waistcoat",
                        "LoungeTrousers" => "Flannel Suit Trousers",
                        "FrockCoat" => "Double-Breasted Frock Coat",
                        "StripedTrousers" => "Striped Formal Trousers",
                        "DressCoat" => "White Tie and Tailcoat",
                        "DressTrousers" => "Evening Dress Trousers",
                        _ => throw new InvalidDataException(style)
                    };
                    string icon = $"{dir}/{style}Preview.png";
                    if (sex == "Male" && File.Exists(icon)) WardrobeThumbnailUtility.Configure(icon);
                    var slot = PeriodUniformAssets.MakeSlot(index, CivilRoot, CivilMesh, "Civilian", style, sex, i == 2);
                    var recipe = PeriodUniformAssets.Recipe(index, dir, "Civilian", display, style, sex,
                        i == 2 ? "Cap" : i == 3 ? "Uniform" : "Trousers", slot, overlay);
                    entries.Add((slot.slotName, overlay.name, recipe.name));
                    if (sex == "Male") suit.Add(recipe);
                }
            }
            suit.Add(Find("RussianNavyShoesMale_Recipe"));
            suit.Add(Find("bb_Male_Military_Hair_Recipe"));
            suit.Add(Find("Eyebrows_Thin_Average"));
            bool frock = key == "Frock", lounge = key == "Lounge";
            if (frock || lounge) suit.Add(Find(frock ? "Mustache_Full_Bushy" : "Mustache_Small"));
            var dna = new[]
            {
                new DnaDef("headWidth", frock ? .56f : .45f), new DnaDef("jawsSize", lounge ? .45f : .54f),
                new DnaDef("chinSize", frock ? .56f : .44f), new DnaDef("noseWidth", frock ? .57f : .44f),
                new DnaDef("nosePronounced", lounge ? .51f : .61f), new DnaDef("cheekWidth", frock ? .57f : .44f),
                new DnaDef("eyeSize", frock ? .41f : .48f), new DnaDef("eyeDepth", lounge ? .43f : .54f),
                new DnaDef("lipsSize", lounge ? .53f : .44f), new DnaDef("chinPronounced", frock ? .60f : .48f),
                new DnaDef("shoulderWidth", frock ? .55f : .47f), new DnaDef("height", lounge ? .46f : .55f)
            };
            SaveCivilian($"{dir}/{title}.asset", dir + "/Portrait.png", "Human Male 3.0", suit, dna,
                "Assets/ImportedWardrobe/Jellicoe/John Jellicoe.asset",
                frock ? new Color32(84,59,41,255) : new Color32(100,121,129,255), lounge ? "624232" : "352C29");
        }

        var masks = DressCoverage("MeijiRobeCoverage", p => p.z < 1.641f && Mathf.Abs(p.x) < .542f);
        UMAWardrobeRecipe Garment(string key, string label, string category, Texture2D atlas, string headRace = null)
        {
            var part = Part(key, "UMA/Illustrated Fabric", atlas);
            var item = WardrobePiece(key, label, category, part);
            if (headRace != null)
            {
                item.compatibleRaces = new List<string> { headRace };
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(PreviewPath(item));
                if (sp) item.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb> { new WardrobeRecipeThumb(headRace, sp) };
            }
            if (category == "Helmet") ConfigureCivilianHeadwear(item, part.asset);
            entries.Add((part.slotName, key + "_overlay", item.name));
            EditorUtility.SetDirty(item);
            return item;
        }
        var sandals = Garment("TabiZori", "White Tabi and Red Thong Zori", "Feet", Texture(Folder + "MeijiKomonFabric.png"));
        sandals.MeshHideAssets = new List<MeshHideAsset>(ExistingPiece("BlackLoafers").MeshHideAssets);
        foreach (string key in new[] { "Komon", "Furisode" })
        {
            var fabric = Texture(Folder + "Meiji" + key + "Fabric.png");
            bool longSleeve = key == "Furisode";
            var robe = Garment("Meiji" + key, longSleeve ? "Hydrangea Furisode" : "Indigo Komon", "Chest", fabric);
            robe.MeshHideAssets = masks.ToList();
            robe.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
            var outfit = new List<UMATextRecipe> { robe, sandals, Find("KyudoFace_Recipe"), Find("KyudoBrows_Recipe"), Find("underwear_white_Recipe") };
            foreach (var fit in new[] { Human, RaceName })
            {
                var stem = (fit == Human ? "Human" : "Anime") + key + "Shimada";
                var style = Garment(stem, longSleeve ? "High Shimada" : "Low Shimada", "Hair", fabric, fit);
                if (fit == Human)
                {
                    outfit.Add(style);
                    outfit.Add(Garment(stem + "Pins", longSleeve ? "Trailing Flower Kanzashi" : "Camellia Kanzashi", "Helmet", fabric, fit));
                }
            }
            var dna = new[]
            {
                new DnaDef("headWidth", longSleeve ? .46f : .5f), new DnaDef("neckThickness", .38f),
                new DnaDef("eyeSize", longSleeve ? .55f : .48f), new DnaDef("eyeDepth", .36f),
                new DnaDef("eyeSpacing", .50f), new DnaDef("nosePronounced", .32f), new DnaDef("noseWidth", .44f),
                new DnaDef("cheekWidth", longSleeve ? .53f : .59f), new DnaDef("jawsSize", longSleeve ? .33f : .43f),
                new DnaDef("chinSize", .41f), new DnaDef("lipsSize", .42f), new DnaDef("mouthSize", .39f),
                new DnaDef("shoulderWidth", .39f), new DnaDef("height", longSleeve ? .41f : .47f),
                new DnaDef("breastSize", .31f), new DnaDef("waist", .40f), new DnaDef("legsSize", .40f)
            };
            string title = longSleeve ? "Meiji Furisode (Early 20th C.)" : "Meiji Komon (19th C.)";
            SaveCivilian(Folder + title + ".asset", Folder + "Meiji" + key + "Portrait.png", Human, outfit, dna,
                Folder + "Kyudo Archer.asset", new Color32(73,44,34,255), "241D22");
        }
        SaveUniformEntries(index, entries);
    }
}
