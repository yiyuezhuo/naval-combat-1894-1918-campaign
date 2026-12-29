using System;
using System.Collections.Generic;
using System.Linq;
using IndexedCharacters;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import GPT Girl")]
    public static void ImportGPTGirl()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        const string prefix = "GPTGirl";
        var index = UMAAssetIndexer.Instance;
        var cloth = Texture(Folder + prefix + "Fabric.png");
        var hair = Texture(Folder + prefix + "HairColor.png");
        if (!cloth || !hair) throw new InvalidOperationException("Generate the GPT Girl swatches first.");
        var dependencies = new List<(string slot, string overlay, string recipe)>();

        void Modern(UnityEngine.Object asset)
        {
            var tags = AssetDatabase.GetLabels(asset);
            if (!tags.Contains(CorrectedAppearance.NonHistoricalLabel))
                AssetDatabase.SetLabels(asset, tags.Append(CorrectedAppearance.NonHistoricalLabel).ToArray());
        }

        UMAWardrobeRecipe Piece(string key, string title, string category)
        {
            var id = prefix + key;
            var part = category == "Hair" ? Part(id, "UMA/Anime Hair", hair)
                : Part(id, "UMA/Illustrated Fabric", cloth);
            var recipe = WardrobePiece(id, title, category, part);
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            if (key is "Gown" or "Ribbon") Modern(recipe);
            return recipe;
        }

        var gown = Piece("Gown", "Emerald Cascade Gown", "Chest");
        gown.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        // Keep the shoulder openings, neckline, hands and legs intact.
        bool Covered(Vector3 p)
        {
            var x = Mathf.Abs(p.x);
            if (x < .197f && p.z > 1.14f && p.z < 1.568f) return true;
            float along = (x - .175f) * .71f + (1.621f - p.z) * .704f;
            return x > .21f && p.z > 1.17f && along > .115f && along < .496f;
        }
        gown.MeshHideAssets = new[] { "1002", "1005" }
            .Select(id => PartCoverage(gown, Body + id, Covered)).ToList();
        var curls = Piece("Hair", "Long Mint Ringlets", "Hair");
        var ribbon = Piece("Ribbon", "Emerald Knot Hair Ribbon", "Helmet");
        var shoes = Piece("Shoes", "Ivory Ribbon Pumps", "Feet");
        shoes.MeshHideAssets = new List<MeshHideAsset> {
            PartCoverage(shoes, Body + "1004", p => p.z < .034f || p.y < -.069f && p.z < .061f)
        };

        var pieces = new[] { gown, curls, ribbon, shoes, WhiteUnderlayer() };
        var dna = new Dictionary<string, float>
        {
            ["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura),
            ["eyeSize"] = .46f, ["eyeAspect"] = .384f, ["eyeTilt"] = .465f, ["eyeSpacing"] = .47f,
            ["browHeight"] = .38f, ["mouthClosed"] = 1f, ["mouthWidth"] = .265f,
            ["chinSize"] = .41f, ["jawWidth"] = .425f, ["lowerFaceTaper"] = .63f,
            ["height"] = .49f, ["headSize"] = .602f, ["headWidth"] = .46f,
            ["shoulderWidth"] = .34f, ["waist"] = .21f, ["breastSize"] = .35f,
            ["armLength"] = .185f, ["forearmLength"] = .405f, ["armWidth"] = .27f, ["handsSize"] = .36f,
            ["lowerWeight"] = .28f, ["upperWeight"] = .31f, ["lowerMuscle"] = .24f,
            ["legsSize"] = .33f, ["legSeparation"] = .16f, ["feetSize"] = .36f
        };
        var preset = Asset<UMAPreset>("GPT Girl");
        preset.WardrobeRecipes = pieces;
        preset.Definition = new AvatarDefinition
        {
            RaceName = RaceName,
            Wardrobe = pieces.Select(p => p.name).ToArray(),
            Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray(),
            Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(119, 187, 111, 255)), 0) }
            } }
        };
        preset.Icon = Texture(Folder + prefix + "Portrait.png");
        Modern(preset);
        RegisterPreset(preset);
        SaveUniformEntries(index, dependencies);
    }
}
