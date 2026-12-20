using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import Scarlet Acolyte")]
    public static void ImportScarletAcolyte()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import Scarlet Acolyte in Edit Mode.");

        const string key = "GalleryScarlet";
        var index = UMAAssetIndexer.Instance;
        var fabric = Texture(Folder + key + "Fabric.png");
        var strands = Texture(Folder + key + "Strands.png");
        UMAWardrobeRecipe Cloth(string suffix, string label, string slot) =>
            Hair(key + suffix, label, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Cover(string name, string slot, Func<Vector3, bool> covered) =>
            CoveredSurface(key + name, index.GetAsset<SlotDataAsset>(slot), covered);

        bool UnderRobe(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .210f && p.z > 1.165f && p.z < 1.681f) return true;
            if (p.y > .045f && p.z > .98f && p.z < 1.25f && x < .231f) return true;
            float along = (x - .175f) * .71f + (1.621f - p.z) * .704f;
            return x > .17f && p.z > 1.08f && along > -.026f && along < .524f;
        }
        var robe = Cloth("Outfit", "Scarlet Acolyte Embroidered Robe", "Chest");
        robe.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        robe.MeshHideAssets = new[] { "1002", "1004", "1005" }
            .Select(id => Cover("Coverage" + id, Body + id, UnderRobe)).ToList();
        var stockings = Cloth("Hosiery", "Pearl Lace Stockings", "Socks");
        stockings.MeshHideAssets = new List<MeshHideAsset> { PartCoverage(stockings, Body + "1004", p => p.z < .91f) };
        var shoes = Cloth("Shoes", "Espresso Mary Janes", "Feet");
        bool InShoe(Vector3 p) => p.z < .033f || (p.y < -.061f && p.z < .062f);
        shoes.MeshHideAssets = new List<MeshHideAsset> {
            PartCoverage(shoes, Body + "1004", InShoe), PartCoverage(shoes, key + "Hosiery", InShoe)
        };

        var hair = Hair(key + "Hair", "Long Flaxen Hair with Wispy Bangs", strands, shader: "Universal Render Pipeline/Lit");
        var ribbons = Cloth("Ribbons", "Scarlet Twin Ribbons", "Helmet");
        var pass = Cloth("Pass", "Blue Event Pass", "Shoulders");
        foreach (var piece in new[] { hair, ribbons, pass })
        {
            piece.compatibleRaces = piece == pass ? new List<string> { Human, RaceName } : new List<string> { Human };
            string path = PreviewPath(piece);
            if (File.Exists(path))
                piece.wardrobeRecipeThumbs = piece.compatibleRaces.Select(r =>
                    new WardrobeRecipeThumb(r, AssetDatabase.LoadAssetAtPath<Sprite>(path))).ToList();
            EditorUtility.SetDirty(piece);
        }
        var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + key + "Hair.mat");
        material.CopyPropertiesFromMaterial(AssetDatabase.LoadAssetAtPath<Material>(Folder + "RedHighPriestHair.mat"));
        material.SetTexture("_BaseMap", strands);
        material.SetTexture("_MainTex", strands);
        EditorUtility.SetDirty(material);

        var face = PortraitMakeup(index, key, "Scarlet Acolyte Makeup");
        face.MeshModifiers.Add(AssetDatabase.LoadAssetAtPath<MeshModifier>(Folder + "WhiteHighPriestSmile.asset"));
        var parts = new[] { face, index.GetAsset<UMAWardrobeRecipe>("KyudoBrows_Recipe"), hair, ribbons, robe, pass,
            index.GetAsset<UMAWardrobeRecipe>("underwear_white_granit_bottom_Recipe"), stockings, shoes };
        if (parts.Any(p => !p) || face.MeshModifiers.Any(m => !m))
            throw new InvalidOperationException("Missing Scarlet Acolyte wardrobe or face modifier.");

        var basis = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "Kyudo Archer.asset").Definition;
        var dna = basis.Dna.ToDictionary(d => d.Name, d => d.Value);
        dna["headSize"] = .715f;
        dna["headWidth"] = .575f;
        dna["eyeSize"] = .625f;
        dna["eyeSpacing"] = .495f;
        dna["eyeRotation"] = .51f;
        dna["BrowPosition"] = .49f;
        dna["cheekSize"] = .64f;
        dna["cheekWidth"] = .52f;
        dna["lowCheekPronounced"] = .46f;
        dna["jawsSize"] = .41f;
        dna["mandibleSize"] = .38f;
        dna["chinSize"] = .32f;
        dna["noseWidth"] = .425f;
        dna["nosePronounced"] = .46f;
        dna["mouthSize"] = .44f;
        dna["lipsSize"] = .47f;
        dna["Happy_DNA"] = .59f;
        dna["waist"] = .37f;
        dna["shoulderWidth"] = .35f;
        dna["legsSize"] = .47f;
        var colors = basis.Colors.ToArray();
        for (int i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            if (color.name != "Eyes" && color.name != "Brows") continue;
            color.channels = (ColorDef[])color.channels.Clone();
            color.channels[0].mCol = ColorDef.ToUInt(color.name == "Eyes" ?
                new Color32(79, 60, 54, 255) : new Color32(126, 91, 61, 255));
            colors[i] = color;
        }
        var preset = Asset<UMAPreset>("Scarlet Acolyte");
        preset.WardrobeRecipes = parts;
        preset.Definition = new AvatarDefinition {
            RaceName = Human, Colors = colors, Wardrobe = parts.Select(r => r.name).ToArray(),
            Dna = dna.Select(pair => new DnaDef(pair.Key, pair.Value)).ToArray()
        };
        string portrait = Folder + key + "Portrait.png";
        if (File.Exists(portrait)) preset.Icon = Texture(portrait);
        RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
