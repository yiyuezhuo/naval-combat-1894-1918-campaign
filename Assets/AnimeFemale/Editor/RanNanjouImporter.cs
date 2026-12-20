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
    [MenuItem("UMA/Import Ran Nanjou")]
    public static void ImportRanNanjou()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        const string prefix = "RanNanjou";
        var index = UMAAssetIndexer.Instance;
        var dependencies = new List<(string slot, string overlay, string recipe)>();
        var fabric = Texture(Folder + prefix + "Fabric.png");
        var hairColor = Texture(Folder + prefix + "HairColor.png");
        if (!fabric || !hairColor) throw new InvalidOperationException("Generate both Ran Nanjou maps first.");

        void Tag(UnityEngine.Object item)
        {
            var labels = AssetDatabase.GetLabels(item).ToList();
            if (!labels.Contains("non-commercial")) labels.Add("non-commercial");
            if (!labels.Contains(CorrectedAppearance.NonHistoricalLabel)) labels.Add(CorrectedAppearance.NonHistoricalLabel);
            AssetDatabase.SetLabels(item, labels.ToArray());
        }

        UMAWardrobeRecipe Piece(string suffix, string title, string category, string fit = null)
        {
            string id = prefix + suffix;
            var part = category == "Hair"
                ? Part(id, "UMA/Anime Hair", hairColor)
                : Part(id, "UMA/Illustrated Fabric", fabric);
            var recipe = WardrobePiece(id, title, category, part);
            if (fit != null)
            {
                var pattern = ExistingPiece(fit);
                recipe.MeshHideAssets = new List<MeshHideAsset>(pattern.MeshHideAssets);
                recipe.suppressWardrobeSlots = new List<string>(pattern.suppressWardrobeSlots);
            }
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            Tag(recipe);
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var kimono = Piece("Kimono", "Ran Nanjou Kimono", "Chest", "RedcoatTunicWaist");
        var skirt = Piece("Skirt", "Ran Nanjou Pleated Skirt", "Legs", "RedcoatSkirt");
        var bob = Piece("Hair", "Ran Nanjou Bob", "Hair");
        var ornaments = Piece("Ornaments", "Ran Nanjou Pom-Poms", "Helmet");
        // Reference the shared footwear, hosiery and base layer without modifying their metadata.
        var pieces = new[] { kimono, skirt, bob, ornaments,
            ExistingPiece("PlainWhiteThighHighs"), ExistingPiece("BlackLoafers"),
            AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/ImportedWardrobe/Underwear/underwear_white_Recipe.asset") };
        if (pieces.Any(p => !p)) throw new InvalidOperationException("Missing Ran Nanjou wardrobe item.");

        var preset = Asset<UMAPreset>("Ran Nanjou");
        var dna = new Dictionary<string, float>
        {
            ["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Hero),
            ["eyeSize"] = .53f, ["eyeAspect"] = .673f, ["eyeTilt"] = .828f, ["eyeSpacing"] = .48f,
            ["browHeight"] = .256f,
            ["mouthClosed"] = 1f, ["mouthWidth"] = .25f, ["chinSize"] = .388f, ["jawWidth"] = .45f,
            ["lowerFaceTaper"] = .61f, ["headSize"] = .815f, ["headWidth"] = .49f,
            ["height"] = .26f, ["shoulderWidth"] = .21f, ["breastSize"] = .22f,
            ["waist"] = .24f, ["upperWeight"] = .31f, ["lowerWeight"] = .29f,
            ["armWidth"] = .29f, ["armLength"] = .4f, ["handsSize"] = .37f,
            ["legSeparation"] = .17f, ["legsSize"] = .32f, ["lowerMuscle"] = .24f, ["feetSize"] = .36f
        };
        preset.WardrobeRecipes = pieces;
        preset.Definition = new AvatarDefinition
        {
            RaceName = RaceName,
            Wardrobe = pieces.Select(p => p.name).ToArray(),
            Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray(),
            Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(132, 76, 202, 255)), 0) }
            } }
        };
        preset.Icon = Texture(Folder + prefix + "Portrait.png");
        Tag(preset);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
        SaveUniformEntries(index, dependencies);
    }
}
