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
    const string CommandRoot = "Assets/ImportedWardrobe/ArmyCommand";
    const string CommandSource = "Tools/Wardrobe/ArmyCommand/";
    static JArray CommandStyles => JArray.Parse(File.ReadAllText(CommandSource + "styles.json"));
    static readonly string[] CommandPieces = { "Headgear", "Tunic", "Trousers" };

    // Keep facial changes on the face and beard recipes, independent of the uniform.
    static UMAWardrobeRecipe CommandDetail(UMAAssetIndexer index, string folder, string name,
        string key, UMAWardrobeRecipe source, MeshModifier sculpt)
    {
        string id = key + "Command" + source.wardrobeSlot;
        var detail = RoseDressImporter.Asset<UMAWardrobeRecipe>($"{folder}/{id}_Recipe.asset");
        detail.DisplayValue = name + (source.wardrobeSlot == "Beard" ? " Facial Hair" : "");
        detail.recipeType = source.recipeType;
        detail.wardrobeSlot = source.wardrobeSlot;
        detail.compatibleRaces = new List<string> { "Human Male 3.0" };
        detail.recipeString = source.recipeString;
        detail.MeshModifiers = new List<MeshModifier> { sculpt };
        RoseDressImporter.Register(index, detail, detail.name);
        EditorUtility.SetDirty(detail);
        return detail;
    }

    static MeshModifier ShapeWhiskers(string dir, string key, SlotDataAsset slot, JToken style)
    {
        var shape = RoseDressImporter.Asset<MeshModifier>($"{dir}/{key}Whiskers.asset");
        var adjust = new VertexDeltaAdjustmentCollection();
        var vertices = slot.meshData.vertices;
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = vertices[i];
            float wing = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.014f, .045f, Mathf.Abs(p.x)));
            float fringe = Mathf.InverseLerp(1.797f, 1.767f, p.z);
            var delta = new Vector3(Mathf.Sign(p.x) * wing * (float)style["reach"], -wing * 5f,
                wing * wing * (float)style["curl"] - fringe * (float)style["depth"]);
            if (slot.slotName.StartsWith("Beard_", StringComparison.Ordinal))
            {
                float tip = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.762f, 1.719f, p.z));
                delta = new Vector3(-p.x * tip * 105f, -tip * 6f, -tip * (float)style["length"]);
            }
            if (delta.sqrMagnitude > .0001f)
                adjust.vertexAdjustments.Add(new VertexDeltaAdjustment { vertexIndex = i, slotName = slot.sourceSlot,
                    weight = 1f, delta = .001f * delta });
        }
        shape.EditorModifiers = new List<MeshModifier.Modifier> { new MeshModifier.Modifier {
            ModifierName = key, SlotName = slot.sourceSlot, Scale = 1f, manuallyModified = true,
            keepAsIs = true, adjustments = adjust } };
        shape.SyncRuntimeModifiersFromEditorModifiers();
        EditorUtility.SetDirty(shape);
        return shape;
    }

    [MenuItem("Tools/Wardrobe/Import Army Command")]
    public static void ImportArmyCommand()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        Directory.CreateDirectory(CommandRoot + "/Patterns");
        AssetDatabase.Refresh();
        var portraits = JObject.Parse(File.ReadAllText(CommandSource + "portraits.json"));
        var index = UMAAssetIndexer.Instance;
        var race = index.GetRace("Human Male 3.0");
        var body = new UMAData.UMARecipe();
        race.baseRaceRecipe.Load(body, race);
        var skull = body.slotDataList.Single(s => s?.slotName == "UMA30_Body_UDIM1001_baked_Human Male 3.0").asset;
        var slots = new Dictionary<string, SlotDataAsset>();
        var links = new List<(string slot, string overlay, string recipe)>();
        var stock = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/ImportedWardrobe/Jellicoe/John Jellicoe.asset");
        foreach (var row in CommandStyles)
        {
            string key = (string)row[0], title = (string)row[1], dir = CommandRoot + "/" + key;
            string prefix = key + "Command";
            var head = portraits[key];
            var parts = new List<UMATextRecipe>();
            if (!AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Cloth.png"))
                throw new InvalidDataException("Export Blender patterns first. Missing fabric for " + key);
            var fabric = PeriodUniformAssets.Fabric(index, dir, prefix + "Cloth");
            foreach (string sex in new[] { "Male", "Female" })
            for (int i = 0; i < CommandPieces.Length; i++)
            {
                var piece = CommandPieces[i];
                string pattern = (string)row[i + 2];
                if (!slots.TryGetValue(pattern + sex, out var slot))
                {
                    slot = PeriodUniformAssets.MakeSlot(index, CommandRoot, ".artifacts/wardrobe/ArmyCommand",
                        "ArmyCommand", pattern, sex, i == 0);
                    slots.Add(pattern + sex, slot);
                }
                string label = i == 0 ? (string)row[7] : pattern == "Magua" ? "Jacket" :
                    pattern == "Riding" ? "Breeches" : piece;
                string block = i == 0 ? "Cap" : i == 1 ? "Uniform" : "Trousers";
                var item = PeriodUniformAssets.Recipe(index, dir, prefix, (string)row[5] + " " + label,
                    piece, sex, block, slot, fabric);
                links.Add((slot.slotName, fabric.name, item.name));
                if (sex == "Male") parts.Add(item);
            }

            foreach (var id in new[] { "PeriodInfantryBootsMale_Recipe", key == "Nie" ? "" : "bb_Male_Military_Hair_Recipe",
                (string)head["brows"], (string)head["beard"] })
            {
                if (string.IsNullOrEmpty(id)) continue;
                var item = (UMAWardrobeRecipe)index.GetRecipe(id, false);
                if (!item) throw new InvalidDataException(id);
                if (item.wardrobeSlot == "Beard" && head["whiskers"] != null)
                {
                    var data = new UMAData.UMARecipe();
                    item.Load(data, index);
                    var source = data.slotDataList.Single();
                    var shape = ShapeWhiskers(dir, key, source.asset, head["whiskers"]);
                    item = CommandDetail(index, dir, title, key, item, shape);
                    links.Add((source.slotName, source.GetOverlay(0).asset.name, item.name));
                }
                parts.Add(item);
            }
            var aged = (UMAWardrobeRecipe)index.GetRecipe((string)head["face"], false);
            var features = NavalOfficerPortraitImporter.ShapeHead(prefix,
                head["shape"].ToObject<NavalOfficerPortraitImporter.FaceShape>(), dir + "/", skull);
            parts.Add(CommandDetail(index, dir, title, key, aged, features));

            Color32 Colour(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out var c)
                ? (Color32)c : throw new FormatException(hex);
            var colours = AvatarDefinition.FromCompressedString(stock.Definition.ToCompressedString()).Colors;
            var hair = head["hair"].ToObject<string[]>();
            for (int i = 0; i < colours.Length; i++)
            {
                ref var colour = ref colours[i];
                if (colour.name == "Hair" || colour.name == "Brows")
                    colour.shaderParms = new[] { $"Color;#{hair[0]}FF;_RootColor", $"Color;#{hair[1]}FF;_BaseColor", $"Color;#{hair[2]}FF;_Tip_Color" };
                if (colour.name == "Brows") colour.channels[0].mCol = ColorDef.ToUInt(Colour(hair[0]));
                if (colour.name == "Eyes") colour.channels[0].mCol = ColorDef.ToUInt(Colour((string)head["iris"]));
            }
            var p = RoseDressImporter.Asset<UMAPreset>($"{dir}/{title}.asset");
            p.Definition = new AvatarDefinition
            {
                RaceName = "Human Male 3.0", Colors = colours, Wardrobe = parts.Select(r => r.name).ToArray(),
                Dna = head["dna"].ToObject<Dictionary<string, float>>().Select(d => new DnaDef(d.Key, d.Value)).ToArray()
            };
            p.WardrobeRecipes = parts.ToArray();
            p.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Portrait.png");
            EditorUtility.SetDirty(p);
            RegisterPreset(p);
        }
        SaveUniformEntries(index, links);
    }

    [MenuItem("Tools/Wardrobe/Update Army Command Thumbnails")]
    public static void UpdateArmyCommandThumbnails()
    {
        PeriodUniformAssets.UpdateThumbnails(CommandStyles, CommandRoot, "Command", CommandPieces);
        foreach (var row in CommandStyles)
        {
            string key = (string)row[0], dir = CommandRoot + "/" + key;
            string icon = dir + "/FacePreview.png";
            WardrobeThumbnailUtility.Configure(icon);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(icon);
            foreach (var kind in new[] { "Face", "Beard" })
            {
                var r = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>($"{dir}/{key}Command{kind}_Recipe.asset");
                if (!r) continue;
                r.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb> { new WardrobeRecipeThumb("Human Male 3.0", sprite) };
                EditorUtility.SetDirty(r);
            }
        }
        AssetDatabase.SaveAssets();
    }
}
