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
    [MenuItem("UMA/Import Red High Priest")]
    public static void ImportRedHighPriest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import Red High Priest in Edit Mode.");

        const string id = "RedHighPriest";
        var index = UMAAssetIndexer.Instance;
        var fabric = Texture(Folder + id + "Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix, string label, string slot) =>
            Hair(id + suffix, label, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");

        var robe = Cloth("Robe", "Red High Priest Split Robe", "Chest");
        robe.MeshHideAssets = new List<MeshHideAsset>(ChapelCoverage());
        bool UnderRearSkirt(Vector3 p) => p.z > .95f && p.z < 1.31f && p.y > .045f;
        foreach (var name in new[] { Body+"1004", "underwear_white_granit_bottom_slot" })
            robe.MeshHideAssets.Add(CoveredSurface(id+"RearCoverage"+name,index.GetAsset<SlotDataAsset>(name),UnderRearSkirt));
        robe.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        var stockings = Cloth("Hosiery", "White Lace Garter Stockings", "Socks");
        var shoes = Cloth("Shoes", "Black Court Pumps", "Feet");
        bool InsidePump(Vector3 p) => p.z < .034f || (p.y < -.067f && p.z < .063f);
        shoes.MeshHideAssets = new[] { Body + "1004", id + "Hosiery" }.Select(name =>
            PartCoverage(shoes, name, InsidePump)).ToList();

        var strands = Texture(Folder + id + "Strands.png");
        var hair = Hair(id + "Hair", "Side-Parted Wheat Blonde Hair", strands, shader: "Universal Render Pipeline/Lit");
        hair.compatibleRaces = new List<string> { Human };
        foreach (var thumb in hair.wardrobeRecipeThumbs) thumb.race = Human;
        var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + id + "Hair.mat");
        material.CopyPropertiesFromMaterial(AssetDatabase.LoadAssetAtPath<Material>(Folder + "IWS2000Hair.mat"));
        material.SetTexture("_BaseMap", strands);
        material.SetTexture("_MainTex", strands);
        material.SetColor("_BaseColor", Color.white);
        material.SetColor("_Color", Color.white);
        EditorUtility.SetDirty(material);

        var face = PortraitMakeup(index, id, "Asian Woman 3");
        face.MeshModifiers.Add(RedPriestPortraitFit(index));
        var parts = new[] { face, index.GetAsset<UMAWardrobeRecipe>("KyudoBrows_Recipe"), hair, robe,
            index.GetAsset<UMAWardrobeRecipe>("underwear_white_granit_bottom_Recipe"), stockings, shoes };
        if (parts.Any(part => !part)) throw new InvalidOperationException("Incomplete Red High Priest wardrobe.");
        var basis = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "Kyudo Archer.asset").Definition;
        var dna = basis.Dna.ToDictionary(d => d.Name, d => d.Value);
        dna["headWidth"] = .48f; dna["cheekSize"] = .54f; dna["lowCheekPronounced"] = .40f;
        dna["jawsSize"] = .39f; dna["mandibleSize"] = .41f; dna["chinSize"] = .44f;
        dna["eyeSize"] = .47f; dna["eyeSpacing"] = .49f; dna["eyeRotation"] = .56f;
        dna["BrowPosition"] = .55f; dna["noseSize"] = .46f; dna["noseWidth"] = .41f;
        dna["nosePronounced"] = .49f; dna["lipsSize"] = .58f; dna["mouthSize"] = .46f;
        dna["Happy_DNA"] = .51f; dna["shoulderWidth"] = .41f; dna["waist"] = .38f;
        var colors = basis.Colors.ToArray();
        for (int i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            if (color.name != "Eyes" && color.name != "Brows") continue;
            color.channels = (ColorDef[])color.channels.Clone();
            color.channels[0].mCol = ColorDef.ToUInt(color.name == "Eyes" ?
                new Color32(113,105,77,255) : new Color32(139,103,76,255));
            colors[i] = color;
        }
        var preset = Asset<UMAPreset>("Red High Priest");
        preset.WardrobeRecipes = parts;
        preset.Definition = new AvatarDefinition { RaceName = Human, Colors = colors,
            Wardrobe = parts.Select(r => r.name).ToArray(), Dna = dna.Select(kv => new DnaDef(kv.Key,kv.Value)).ToArray() };
        string portrait = Folder + id + "Portrait.png";
        if (File.Exists(portrait)) preset.Icon = Texture(portrait);
        RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("UMA/Import Red High Priest Face Sculpt")]
    public static void ImportRedHighPriestFaceSculpt()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the face sculpt in Edit Mode.");
        AssetDatabase.SaveAssetIfDirty(RedPriestPortraitFit(UMAAssetIndexer.Instance));
    }

    static MeshModifier RedPriestPortraitFit(UMAAssetIndexer index)
    {
        var head = index.GetAsset<SlotDataAsset>("KyudoHumanHead");
        var mesh = head.meshData;
        string slot = string.IsNullOrEmpty(head.sourceSlot) ? head.slotName : head.sourceSlot;
        var changes = new VertexDeltaAdjustmentCollection();
        using var reader = new BinaryReader(File.OpenRead("ArtSource/AnimeFemale/RedHighPriestHead.deltas"));
        if (reader.BaseStream.Length != (long)mesh.vertexCount * 6 * sizeof(float))
            throw new InvalidDataException("Face sculpt vertex count differs from the Kyudo head.");
        Vector3 ReadVector() => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (int i = 0; i < mesh.vertexCount; i++)
        {
            var bind = ReadVector();
            var delta = ReadVector();
            if (!((mesh.vertices[i] - bind).sqrMagnitude <= 4e-12f) || !float.IsFinite(delta.sqrMagnitude))
                throw new InvalidDataException($"Invalid face sculpt data at vertex {i}.");
            if (delta.sqrMagnitude > 1e-14f)
                changes.vertexAdjustments.Add(new VertexDeltaAdjustment { slotName=slot, vertexIndex=i, weight=1, delta=delta });
        }
        var fit = Asset<MeshModifier>("RedHighPriestFeatures");
        fit.EditorModifiers = new List<MeshModifier.Modifier> { new MeshModifier.Modifier {
            ModifierName="Red High Priest face sculpt", SlotName=slot, keepAsIs=true,
            manuallyModified=true, Scale=1, adjustments=changes } };
        fit.SyncRuntimeModifiersFromEditorModifiers();
        return fit;
    }
}
