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

public static class PeriodSailorImporter
{
    const string Root = "Assets/ImportedWardrobe/PeriodSailors";
    const string MeshDir = ".artifacts/wardrobe/PeriodSailors";
    static readonly string[] Sexes = { "Male", "Female" };
    static JArray Styles => JArray.Parse(File.ReadAllText("Tools/Wardrobe/PeriodSailors/styles.json"));
    [MenuItem("Tools/Wardrobe/Import Period Sailors")]
    public static void Import()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        Directory.CreateDirectory(Root + "/Patterns"); AssetDatabase.Refresh();
        var index = UMAAssetIndexer.Instance;
        var slots = new Dictionary<string, SlotDataAsset>();
        var scene = SceneManager.GetSceneByPath(IndexCharacterCreator.ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(IndexCharacterCreator.ScenePath, OpenSceneMode.Additive);
        try
        {
            int n = 0;
            foreach (var row in Styles)
            {
                string key = (string)row[0], label = (string)row[1], dir = Root + "/" + key;
                var overlay = PeriodUniformAssets.Fabric(index, dir, key + "Sailcloth");
                var maleParts = new List<UMATextRecipe>();
                foreach (string sex in Sexes)
                    foreach (string piece in new[] { "Jumper", "Trousers", "Cap" })
                    {
                        string style = piece == "Cap" ? (string)row[2] : piece;
                        if (piece == "Jumper" && (key == "French" || key == "Russian")) style = "OpenJumper";
                        if (key == "Chinese") style = piece == "Cap" ? "Flat" : piece == "Jumper" ? "LandingJumper" : "Gaiters";
                        if (!slots.TryGetValue(style + sex, out var slot))
                            slots.Add(style + sex, slot = PeriodUniformAssets.MakeSlot(index, Root, MeshDir, "PeriodSailor", style, sex, piece == "Cap"));
                        string display = $"{(key == "Austrian" ? "Austro-Hungarian" : key)} Sailor {piece}";
                        var r = PeriodUniformAssets.Recipe(index, dir, key + "Sailor", display, piece, sex,
                            piece == "Jumper" ? "Uniform" : piece, slot, overlay);
                        if (sex == "Male") maleParts.Add(r);
                    }
                foreach (string id in new[] { "RussianNavyShoesMale_Recipe", "bb_Male_Military_Hair_Recipe", "Eyebrows_Thin_Average" })
                    maleParts.Add(index.GetRecipe(id, false) ?? throw new InvalidDataException(id));
                if (key == "French" || key == "Russian") maleParts.Add(index.GetRecipe("Mustache_Small", false) ?? throw new InvalidDataException("Mustache_Small"));
                bool east = key == "Japanese" || key == "Chinese";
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
                    Dna = new[]{new DnaDef("headWidth",.46f+.025f*(n%4)),new DnaDef("jawsSize",.42f+.033f*(n%5)),
                new DnaDef("chinSize",.46f+.019f*((n+2)%5)),new DnaDef("noseWidth",.45f+.022f*((n+1)%5)),
                new DnaDef("nosePronounced",east ? .32f:.43f+.045f*(n%4)),new DnaDef("cheekWidth",east ? .62f:.40f+.045f*(n%4)),
                new DnaDef("eyeSize",.4f+.025f*(n%4)),new DnaDef("eyeDepth",east ? .37f:.50f),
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
    [MenuItem("Tools/Wardrobe/Update Period Sailor Thumbnails")]
    public static void UpdateThumbnails() => PeriodUniformAssets.UpdateThumbnails(Styles, Root, "Sailor", new[] { "Jumper", "Trousers", "Cap" });
}
