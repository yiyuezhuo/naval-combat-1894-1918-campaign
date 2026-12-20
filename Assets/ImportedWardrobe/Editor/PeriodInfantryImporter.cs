using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
using IndexedCharacters;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static class PeriodInfantryImporter
{
    const string Root = "Assets/ImportedWardrobe/PeriodInfantry";
    const string EarlyRoot = "Assets/ImportedWardrobe/EarlyInfantry";
    static JArray EarlyStyles => JArray.Parse(File.ReadAllText("Tools/Wardrobe/EarlyInfantry/styles.json"));
    static readonly string[] Sexes = { "Male", "Female" };
    static JArray Styles => JArray.Parse(File.ReadAllText("Tools/Wardrobe/PeriodInfantry/styles.json"));
    static string HeadgearLabel(string pattern) => pattern switch
    {
        "Spike" => "Pickelhaube",
        "Home" => "Home Service Helmet",
        "Pith" => "Foreign Service Helmet",
        "Furage" => "Kepi",
        "Wrap" => "Head Wrap",
        "Slouch" => "Campaign Hat",
        "Beskozyrka" => "Forage Cap",
        "Chepi" => "Chepi",
        "Brodie" => "Brodie Helmet",
        "Stahlhelm" => "M16 Helmet",
        "Adrian" => "Adrian Helmet",
        "ItalianHelmet" => "Steel Helmet",
        "Jipijapa" => "Straw Hat",
        "Campaign" => "Campaign Hat",
        "Feldkappe" => "Field Cap",
        _ => "Peaked Cap"
    };

    [MenuItem("Tools/Wardrobe/Import Period Infantry")]
    public static void Import() => ImportCollection(false);

    [MenuItem("Tools/Wardrobe/Import Early Infantry")]
    public static void ImportEarly() => ImportCollection(true);

    static void ImportCollection(bool early)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        string root = early ? EarlyRoot : Root;
        string collection = Path.GetFileName(root);
        string meshDir = ".artifacts/wardrobe/" + collection;
        var styles = early ? EarlyStyles : Styles;
        var shared = new HashSet<string>(Styles.SelectMany(row => row.Skip(2).Take(3).Select(p => (string)p)));
        Directory.CreateDirectory(root + "/Patterns"); AssetDatabase.Refresh();
        var index = UMAAssetIndexer.Instance;
        if (!early)
        {
            var leather = PeriodUniformAssets.Fabric(index, Root + "/Boots", "InfantryBootLeather");
            foreach (string sex in Sexes)
            {
                var boot = PeriodUniformAssets.MakeSlot(index, Root, meshDir, "PeriodInfantry", "Boots", sex, false);
                PeriodUniformAssets.Recipe(index, Root + "/Boots", "PeriodInfantry", "Infantry Field Boots", "Boots", sex, "Shoes", boot, leather);
            }
        }
        else
        {
            var cloth = PeriodUniformAssets.Fabric(index, root + "/HuaiShoes", "HuaiShoeCloth");
            foreach (string sex in Sexes)
            {
                var boot = AssetDatabase.LoadAssetAtPath<SlotDataAsset>($"{Root}/Patterns/PeriodInfantryBoots{sex}_slot.asset");
                PeriodUniformAssets.Recipe(index, root + "/HuaiShoes", "EarlyHuaiInfantry", "Huai Army Cloth Shoes (Undated)", "Shoes", sex, "Shoes", boot, cloth);
            }
        }
        var slots = new Dictionary<string, SlotDataAsset>();
        var scene = SceneManager.GetSceneByPath(IndexCharacterCreator.ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(IndexCharacterCreator.ScenePath, OpenSceneMode.Additive);
        try
        {
            int n = 0;
            foreach (var row in styles)
            {
                string key = (string)row[0], label = (string)row[1], dir = root + "/" + key;
                var overlay = PeriodUniformAssets.Fabric(index, dir, key + "FieldCloth");
                var maleParts = new List<UMATextRecipe>();
                foreach (string sex in Sexes)
                    foreach (string piece in new[] { "Tunic", "Trousers", "Headgear" })
                    {
                        string style = (string)row[piece == "Headgear" ? 2 : piece == "Tunic" ? 3 : 4];
                        if (!slots.TryGetValue(style + sex, out var slot))
                        {
                            slot = early && shared.Contains(style)
                                ? AssetDatabase.LoadAssetAtPath<SlotDataAsset>($"{Root}/Patterns/PeriodInfantry{style}{sex}_slot.asset")
                                : PeriodUniformAssets.MakeSlot(index, root, meshDir, collection, style, sex, piece == "Headgear");
                            if (!slot) throw new InvalidDataException("Missing shared infantry pattern " + style + sex);
                            slots.Add(style + sex, slot);
                        }
                        string display = label + " " + (piece == "Headgear" ? HeadgearLabel(style) : piece == "Tunic" && style == "Greatcoat" ? "Greatcoat" : piece);
                        var r = PeriodUniformAssets.Recipe(index, dir, key + "Infantry", display, piece, sex,
                            piece == "Tunic" ? "Uniform" : piece == "Headgear" ? "Cap" : piece, slot, overlay);
                        if (sex == "Male") maleParts.Add(r);
                    }
                foreach (string id in new[] { key == "EarlyHuai" ? "EarlyHuaiInfantryShoesMale_Recipe" : "PeriodInfantryBootsMale_Recipe", "bb_Male_Military_Hair_Recipe", "Eyebrows_Thin_Average" })
                    maleParts.Add(index.GetRecipe(id, false) ?? throw new InvalidDataException(id));
                if (key == "EarlyHuai") maleParts.RemoveAll(r => r.name == "bb_Male_Military_Hair_Recipe");
                string hair = key switch
                {
                    "EarlyFrance" => "Mustache_Full_Bushy",
                    "EarlyPrussia" => "Mustache_Chevron",
                    "EarlyDual" => "Mustache_Shaped",
                    "EarlyCuba" => "Mustache_Small",
                    "EarlyTsar" => "Mustache_Small_Bushy",
                    "EarlyBritain" => "Mustache_Small",
                    "EarlyOverseas" => "Mustache_Small",
                    "EarlyItaly" => "Mustache_Shaped",
                    "French" => "Mustache_Full_Bushy",
                    "Austrian" => "Mustache_Shaped",
                    "German" => "Mustache_Chevron",
                    "Russian" => "Mustache_Small_Bushy",
                    "Spanish" => "Mustache_Small",
                    _ => null
                };
                if (hair != null) maleParts.Add(index.GetRecipe(hair, false) ?? throw new InvalidDataException(hair));
                bool east = key == "Japanese" || key == "Chinese" || key == "EarlyHuai" || key.StartsWith("EarlyMeiji");
                var stock = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/ImportedWardrobe/Jellicoe/John Jellicoe.asset");
                var colors = AvatarDefinition.FromCompressedString(stock.Definition.ToCompressedString()).Colors;
                for (int ci = 0; ci < colors.Length; ci++) if (colors[ci].name == "Hair") colors[ci].shaderParms = new[] { "Color;#302922FF;_RootColor", "Color;#443A30FF;_BaseColor", "Color;#605045FF;_Tip_Color" };
                for (int ci = 0; ci < colors.Length; ci++) if (colors[ci].name == "Eyes")
                    colors[ci].channels[0].mCol = ColorDef.ToUInt(east || n % 3 == 0 ? new Color32(85, 59, 42, 255) : n % 3 == 1 ? new Color32(101, 117, 123, 255) : new Color32(104, 92, 77, 255));
                var p = RoseDressImporter.Asset<UMAPreset>($"{dir}/{label}.asset");
                p.Definition = new AvatarDefinition
                {
                    RaceName = "Human Male 3.0",
                    Colors = colors,
                    Wardrobe = maleParts.Select(r => r.name).ToArray(),
                    Dna = new[]{new DnaDef("headWidth",.44f+.029f*(n%4)),new DnaDef("jawsSize",.4f+.052f*(n%5)),
                new DnaDef("chinSize",.46f+.019f*((n+2)%5)),new DnaDef("noseWidth",.45f+.022f*((n+1)%5)),
                new DnaDef("nosePronounced",east ? .32f:.43f+.045f*(n%4)),new DnaDef("cheekWidth",east ? .62f:.40f+.045f*(n%4)),
                new DnaDef("eyeSize",.37f+.019f*(n%4)),new DnaDef("eyeDepth",east ? .37f:.50f),
                new DnaDef("lipsSize",.40f+.044f*((n+1)%4)),new DnaDef("chinPronounced",.4f+.043f*(n%5)),
                new DnaDef("shoulderWidth",.48f+.02f*(n%4))}
                };
                p.WardrobeRecipes = maleParts.ToArray(); p.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Portrait.png");
                EditorUtility.SetDirty(p); AnimeFemaleImporter.RegisterPreset(p); n++;
            }
            index.ForceSave(); AssetDatabase.SaveAssets();
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
    [MenuItem("Tools/Wardrobe/Update Early Infantry Thumbnails")]
    public static void UpdateEarlyThumbnails()
    {
        PeriodUniformAssets.UpdateThumbnails(EarlyStyles, EarlyRoot, "Infantry", new[] { "Tunic", "Trousers", "Headgear" });
        PeriodUniformAssets.UpdatePieceThumbnail(EarlyRoot + "/HuaiShoes", "EarlyHuaiInfantry", "Shoes");
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Wardrobe/Update Period Infantry Thumbnails")]
    public static void UpdateThumbnails()
    {
        PeriodUniformAssets.UpdateThumbnails(Styles, Root, "Infantry", new[] { "Tunic", "Trousers", "Headgear" });
        PeriodUniformAssets.UpdatePieceThumbnail(Root + "/Boots", "PeriodInfantry", "Boots");
        AssetDatabase.SaveAssets();
    }
}
