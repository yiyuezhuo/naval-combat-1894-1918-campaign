using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import British Redcoat Samples")]
    public static void ImportBritishRedcoat()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        var fabric = Texture(Folder + "RedcoatFabric.png");
        UMAWardrobeRecipe Piece(string id, string title, string slot) =>
            Hair("Redcoat" + id, "British Redcoat " + title, fabric,
                wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Cover(string id, string slot, Func<Vector3, bool> inside) =>
            CoveredSurface("Redcoat" + id, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slot), inside);

        var tunic = Piece("Tunic", "Short Tunic", "Chest");
        var longTunic = Piece("TunicLong", "Long Tunic", "Chest");
        var waistTunic = Piece("TunicWaist", "Waist-Length Tunic", "Chest");
        var skirt = Piece("Skirt", "Box Pleat Skirt", "Legs");
        var dress = Piece("Dress", "Panel Dress", "Chest");
        var socks = Piece("Hosiery", "Knee Socks", "Socks");
        var boots = Piece("Boots", "Lace Boots", "Feet");
        var tights = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + "MidnightBlueTights_Wardrobe.asset");
        var model = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "G3.asset");
        var hair = model.WardrobeRecipes.OfType<UMAWardrobeRecipe>().Single(r => r.wardrobeSlot == "Hair");

        // Both jackets cover the same upper body. The skirt is detachable in A.
        bool UnderJacket(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .203f && p.z > 1.241f && p.z < 1.649f) return true;
            if (x < .2f && p.z >= 1.62f && p.z < 1.683f) return true;
            float along = (x - .175f) * .71f + (1.621f - p.z) * .704f;
            return x > .164f && p.z > 1.08f && along > -.023f && along < .54f;
        }
        var jacketCoverage = new[] { "1002", "1004", "1005" }
            .Select(id => Cover("Jacket" + id, Body + id, UnderJacket)).ToList();
        var hipCoverage = Cover("Waist", Body + "1004",
            p => Mathf.Abs(p.x) < .245f && p.z > 1.07f && p.z < 1.262f);
        foreach (var jacket in new[] { tunic, longTunic, waistTunic })
        {
            jacket.MeshHideAssets = new List<MeshHideAsset>(jacketCoverage);
            jacket.suppressWardrobeSlots = new List<string> { "TopUnderlayer" };
        }
        // Keep the abdomen below the belt visible when wearing low-rise bottoms.
        waistTunic.MeshHideAssets[0] = Cover("WaistTunic1002", Body + "1002",
            p => UnderJacket(p) && (Mathf.Abs(p.x) >= .23f || p.z >= 1.298f));
        // The original infantry trouser waistband sits inside the tunic belt.
        var trousers = UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>("PeriodInfantryStraightFemale");
        if (trousers)
        {
            longTunic.MeshHideAssets.Add(CoveredSurface("RedcoatLongTrouserTop", trousers, p => p.z > 1.215f));
            waistTunic.MeshHideAssets.Add(CoveredSurface("RedcoatTrouserTop", trousers,
                p => p.z > 1.274f && p.y > -.025f));
        }
        skirt.MeshHideAssets = new List<MeshHideAsset> { hipCoverage };
        dress.MeshHideAssets = jacketCoverage.Append(hipCoverage).ToList();
        dress.suppressWardrobeSlots = new List<string> { "TopUnderlayer", "Legs" };
        // The first overlay selects the material. All three palettes share one rigged slot.
        UMAWardrobeRecipe DressColour(string colour, Vector4 tiles)
        {
            var name = "RedcoatDress" + colour;
            var overlay = FabricOverlay(name, "UMA/Illustrated Fabric", fabric);
            var material = overlay.material.material;
            material.SetVector("_PanelTiles", tiles);
            material.SetFloat("_UsePanelTiles", 1);
            material.EnableKeyword("_PANEL_TILES");
            EditorUtility.SetDirty(material);
            var part = new SlotData(AssetDatabase.LoadAssetAtPath<SlotDataAsset>(Folder + "RedcoatDress_slot.asset"));
            part.AddOverlay(new OverlayData(overlay));
            var recipe = WardrobePiece(name, "British Redcoat Dress - " + colour + " Skirt", "Chest", part);
            recipe.MeshHideAssets = new List<MeshHideAsset>(dress.MeshHideAssets);
            recipe.suppressWardrobeSlots = new List<string>(dress.suppressWardrobeSlots);
            EditorUtility.SetDirty(recipe);
            return recipe;
        }
        // Tile coordinates start at the bottom left. Insets use a deeper tone.
        var red = DressColour("Red", new Vector4(0, 3, 0, 0));
        var navy = DressColour("Navy", new Vector4(2, 1, 3, 2));
        socks.MeshHideAssets = new List<MeshHideAsset> { Cover("SockCoverage", Body + "1004", p => p.z < .564f) };
        boots.MeshHideAssets = new[] { Body + "1004", "GalleryCamelliaHosiery", "RedcoatHosiery" }
            .Select(WardrobeRecipeNames.PartId)
            .Select(slot => Cover("BootsOver" + slot, slot, p => p.z < .235f)).ToList();
        foreach (var piece in new[] { tunic, longTunic, waistTunic, skirt, dress, boots, socks })
            EditorUtility.SetDirty(piece);

        // Preserve the fitted G3 face, bob and build for a controlled comparison.
        void Sample(string variant, params UMAWardrobeRecipe[] pieces)
        {
            var preset = Asset<UMAPreset>("British Redcoat " + variant);
            var definition = model.Definition;
            var dna = definition.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["armLength"] = .32f;
            dna["breastSize"] = .07f;
            dna["handsSize"] = .36f;
            dna["height"] = .09f;
            definition.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            definition.Wardrobe = pieces.Select(r => r.name).ToArray();
            preset.Definition = definition;
            preset.WardrobeRecipes = pieces;
            preset.Icon = Texture(Folder + "Redcoat" + variant.Replace(" ", "") + "Portrait.png");
            EditorUtility.SetDirty(preset);
            RegisterPreset(preset);
        }
        Sample("A", tunic, skirt, hair, tights, boots);
        Sample("A Long", longTunic, skirt, hair, tights, boots);
        Sample("A Waist", waistTunic, skirt, hair, tights, boots);
        var underlayer = WhiteUnderlayer();
        Sample("B", dress, hair, socks, boots, underlayer);
        Sample("B Red", red, hair, socks, boots, underlayer);
        Sample("B Navy", navy, hair, socks, boots, underlayer);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
