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
    [MenuItem("UMA/Import Yukine, Sayuri, Female Knight 3 and Black Girl")]
    public static void ImportYukineQuartet()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import these character wardrobes in Edit Mode.");

        MakeQuartetPreset("Yukine", "Miyazawa Yukine", "Cream Academy Blazer and Pleated Skirt",
            "Walnut Hair with Cowlick", null, ShionaHeadControls.EyeStyle.Hero,
            new Color32(80, 72, 146, 255), .48f, .53f, .63f);
        MakeQuartetPreset("Sayuri", "Kurata Sayuri", "Crimson Uniform with White Capelet",
            "Long Ash Brown Hair", "Green Check Hair Bow", ShionaHeadControls.EyeStyle.Cameo,
            new Color32(131, 67, 41, 255), .51f, .55f, .62f);
        MakeQuartetPreset("PearlKnight", "Female Knight 3", "Gold-Edged Pearl Tunic and Gloves",
            "Rose Twin Tails", "Twin Gold Hair Clasps", ShionaHeadControls.EyeStyle.Sakura,
            new Color32(82, 125, 192, 255), .39f, .47f, .71f);
        MakeQuartetPreset("Noir", "Black Girl", "Black Capelet and Double-Slit Dress",
            "Silver Turned-Out Bob", "Twin Plum Bows", ShionaHeadControls.EyeStyle.Hero,
            new Color32(69, 161, 215, 255), .43f, .53f, .64f);

        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void MakeQuartetPreset(string key, string label, string outfitTitle, string hairTitle, string accessory,
        ShionaHeadControls.EyeStyle eyeStyle, Color32 eyeColor, float eyeSize, float eyeAspect, float taper)
    {
        bool yukine = key == "Yukine", sayuri = key == "Sayuri", knight = key == "PearlKnight";
        var textile = Texture(Folder+key+"Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix, string title, string slot) =>
            Hair(key+suffix, title, textile, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");
        MeshHideAsset Mask(string id, string slot, Func<Vector3,bool> inside) =>
            CoveredSurface(key+id, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(slot), inside);
        bool UnderCostume(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .230f && p.z > (key == "Noir" ? 1.015f : 1.066f) && p.z < 1.57f) return true;
            if (x < .147f && p.z >= 1.57f && p.z < 1.655f) return true;
            float along = (x-.175f)*.71f + (1.621f-p.z)*.704f;
            return x > .190f && p.z > 1.13f && along < (knight ? .135f : .534f);
        }
        var outfit = Cloth("Outfit",outfitTitle,"Chest");
        outfit.suppressWardrobeSlots = new List<string>{"Legs","TopUnderlayer"};
        outfit.MeshHideAssets = new[]{"1002","1004","1005"}.Select(id => Mask("CostumeCoverage"+id,Body+id,UnderCostume)).ToList();
        EditorUtility.SetDirty(outfit);

        var parts = new List<UMATextRecipe> {outfit, Hair(key+"Hair",hairTitle,Texture(Folder+key+"Fringe.png"))};
        if (accessory != null) parts.Add(Cloth("Headwear",accessory,"Helmet"));
        var socks = sayuri ? ExistingPiece("MagicSchoolHosiery") :
            Cloth("Hosiery", yukine ? "White School Knee Socks" : knight ? "Gilt-Edged Ivory Thigh Highs" : "Smoke Thigh Highs", "Socks");
        if (!sayuri)
        {
            float height = yukine ? .572f : knight ? .838f : .900f;
            socks.MeshHideAssets = new List<MeshHideAsset> {PartCoverage(socks, Body+"1004", p=>p.z<height)};
            EditorUtility.SetDirty(socks);
        }
        parts.Add(socks);
        var shoes = sayuri ? ExistingPiece("YukineShoes") :
            Cloth(knight ? "Boots" : "Shoes", yukine ? "Chestnut School Loafers" : knight ? "Pearl and Gold Greaves" : "Black Buckled Shoes", "Feet");
        bool InsideShoe(Vector3 p) => knight ? p.z < .443f : p.z < .035f || (p.y < -.067f && p.z < .067f);
        if (!sayuri)
            shoes.MeshHideAssets = new List<MeshHideAsset>{PartCoverage(shoes, Body+"1004",InsideShoe), PartCoverage(shoes, key+"Hosiery",InsideShoe)};
        else
        {
            var sharedSockMask = PartCoverage(shoes, "MagicSchoolHosiery",InsideShoe);
            if (!shoes.MeshHideAssets.Contains(sharedSockMask)) shoes.MeshHideAssets.Add(sharedSockMask);
        }
        EditorUtility.SetDirty(shoes);
        parts.Add(shoes);

        var preset = Asset<UMAPreset>(label);
        preset.WardrobeRecipes = parts.ToArray();
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = parts.Select(p=>p.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(eyeStyle)),
                new DnaDef("mouthClosed",1f), new DnaDef("eyeSize",eyeSize), new DnaDef("eyeAspect",eyeAspect),
                new DnaDef("eyeTilt",knight ? .54f : .47f), new DnaDef("eyeSpacing",sayuri ? .51f : .48f),
                new DnaDef("lowerFaceTaper",taper), new DnaDef("jawWidth",knight ? .37f : .40f),
                new DnaDef("mouthWidth",knight ? .41f : .36f), new DnaDef("browHeight",sayuri ? .48f : .50f),
                new DnaDef("headWidth",knight ? .42f : .46f), new DnaDef("headSize",knight ? .60f : .66f),
                new DnaDef("waist",knight ? .31f : .34f), new DnaDef("shoulderWidth",knight ? .30f : .26f),
                new DnaDef("legsSize",.39f), new DnaDef("lowerWeight",.35f), new DnaDef("legSeparation",.25f),
                new DnaDef("armWidth",.39f), new DnaDef("forearmWidth",.39f), new DnaDef("feetSize",.39f)
            },
            Colors = new[] {new SharedColorDef("Eyes",2){channels = new[]{new ColorDef(0,ColorDef.ToUInt(eyeColor),0)}}}
        };
        string icon = Folder+key+"Portrait.png";
        if (File.Exists(icon)) preset.Icon = Texture(icon);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
