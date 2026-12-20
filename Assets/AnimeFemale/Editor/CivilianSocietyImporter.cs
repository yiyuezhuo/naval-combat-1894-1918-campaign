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
    const string TownMale = "Human Male 3.0";
    const string TownList = "Tools/Wardrobe/Civilians/society.json";

    [MenuItem("Tools/Wardrobe/Import Civilian Society")]
    public static void ImportCivilianSociety() => ImportCivilians("Society", TownList);

    [MenuItem("Tools/Wardrobe/Import Civilian Ports")]
    public static void ImportCivilianPorts() => ImportCivilians("Ports", "Tools/Wardrobe/Civilians/ports.json");

    // Keep one slot and one recipe. The two thumbnail views still show the respective fitted heads.
    static void ConfigureCivilianHeadwear(UMAWardrobeRecipe recipe, SlotDataAsset slot)
    {
        FemaleNavalOfficerUniformImporter.ConfigureCap(slot);
        if (!recipe.compatibleRaces.Contains(RaceName)) recipe.compatibleRaces.Add(RaceName);
        string stem = slot.slotName;
        string anime = stem.StartsWith("Human", StringComparison.Ordinal) ? "Anime" + stem[5..] : stem + "Anime";
        recipe.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>();
        foreach (var race in recipe.compatibleRaces)
        {
            var path = Folder + (race == RaceName ? anime : stem) + "Preview.png";
            if (race == RaceName && File.Exists(path)) WardrobeThumbnailUtility.Configure(path);
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (icon) recipe.wardrobeRecipeThumbs.Add(new WardrobeRecipeThumb(race, icon));
        }
        EditorUtility.SetDirty(recipe);
    }

    static void ImportCivilians(string collection, string catalog)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");
        var styles = JObject.Parse(File.ReadAllText(catalog));
        string Silk(string key) => Folder + collection + key + "Fabric.png";
        foreach (var row in styles.Properties())
        {
            var input = File.ReadAllBytes($"{CivilMesh}/{collection}/{row.Name}.png");
            var path = Silk(row.Name);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(input))
                File.WriteAllBytes(path, input);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var index = UMAAssetIndexer.Instance;
        var links = new List<(string slot, string overlay, string recipe)>();
        var parts = new Dictionary<string, UMAWardrobeRecipe>();
        var maleRace = index.GetRace(TownMale);
        var baked = new UMAData.UMARecipe();
        maleRace.baseRaceRecipe.Load(baked, maleRace);
        var coverage = new Dictionary<string, List<MeshHideAsset>>();
        List<MeshHideAsset> Cover(string key, bool male, Func<Vector3, bool> contains)
        {
            if (male) key += "Male";
            if (!coverage.TryGetValue(key, out var masks))
            {
                masks = new List<MeshHideAsset>();
                foreach (int id in new[] { 1002, 1004, 1005 })
                {
                    var body = male ? baked.slotDataList.Single(s => s?.slotName == Body + id + "_baked_" + TownMale).asset
                                     : index.GetAsset<SlotDataAsset>(Body + id);
                    masks.Add(CoveredSurface("Society" + key + id, body, contains));
                }
                coverage.Add(key, masks);
            }
            return masks.ToList();
        }
        void Fit(UMAWardrobeRecipe item, string kind, string stem)
        {
            bool male = item.compatibleRaces.Contains(TownMale);
            if (kind == "Hands")
            {
                item.MeshHideAssets = new List<MeshHideAsset> {
                    CoveredSurface("OperaGlovesHands1005", index.GetAsset<SlotDataAsset>(Body + 1005),
                        p => Mathf.Abs(p.x) > .255f && p.z > .87f &&
                             (Mathf.Abs(p.x)-.175f)*.71f + (1.621f-p.z)*.704f > .239f)
                };
            }
            if (kind == "Feet")
            {
                item.MeshHideAssets = new List<MeshHideAsset> {
                    CoveredSurface("SocietyFoot1004", index.GetAsset<SlotDataAsset>(Body + 1004), p => p.z < .18f)
                };
                if (male)
                {
                    var foot = baked.slotDataList.Single(s => s?.slotName == Body + "1004_baked_" + TownMale);
                    item.MeshHideAssets.Add(CoveredSurface("SocietyFootMale1004", foot.asset, p => p.z < .236f));
                }
            }
            if (kind == "Legs")
            {
                if (stem == "GoredSkirt")
                {
                    item.suppressWardrobeSlots.Clear();
                    item.MeshHideAssets = new List<MeshHideAsset>
                    {
                        CoveredSurface("SocietyGored1002", index.GetAsset<SlotDataAsset>(Body + 1002),
                            p => p.z > SkirtWaist && p.z < 1.212f && Mathf.Abs(p.x) < .35f)
                    };
                    return;
                }
                item.suppressWardrobeSlots = new List<string> { "BottomUnderlayer" };
                item.MeshHideAssets = Cover("WorkLegs", male,
                    p => p.z > .131f && p.z < 1.212f && Mathf.Abs(p.x) < .35f);
            }
            if (kind != "Chest") return;
            float? shirtHem = stem switch
            {
                "CottonKurta" or "StamboulCoat" or "IvoryDurumagi" => 1.206f,
                "PinaBarong" => 1.151f, "BracesShirt" => 1.254f,
                "TuckedLawn" => 1.299f, "IndigoDuangua" => 1.14f, _ => null
            };
            item.suppressWardrobeSlots = new List<string> { "TopUnderlayer" };
            if (!shirtHem.HasValue) item.suppressWardrobeSlots.Add("Legs");
            bool haori = stem is "IndigoHaori" or "CrestHaori";
            float sleeve = stem switch
            {
                "RubySari" => .27f, "PanueloDress" => .329f, "HospitalPinafore" => .449f,
                "BracesShirt" => .399f, "GildedTulle" => .214f,
                "IndigoHaori" or "CrestHaori" => .438f,
                "IndigoDuangua" => .432f, "PeonyMamian" => .467f, _ => .528f
            };
            bool openNeck = haori || stem is "JadeHanbok" or "IvoryDurumagi" or "RubySari"
                or "VelvetBindalli" or "PanueloDress";
            // Preserve the neckline at the front, including when a short sleeve rotates up.
            float Neckline(Vector3 p)
            {
                if (stem == "GildedTulle") return 1.486f;
                bool shoulder = Mathf.Abs(p.x) >= .095f;
                if (openNeck && !shoulder && (collection != "Ports" || p.y < .05f)) return 1.583f;
                return collection == "Ports" && shoulder ? 1.724f : 1.677f;
            }
            bool UpperBody(Vector3 p) => p.z < Neckline(p) && Mathf.Abs(p.x) < sleeve;
            item.MeshHideAssets = shirtHem is float bottom
                ? Cover(stem, male, p => p.z > bottom && UpperBody(p))
                : DressCoverage("Society" + stem + (male ? "Male" : ""), UpperBody, male ? baked : null);
        }
        foreach (var row in styles.Properties())
        {
            bool male = (string)row.Value[1] == "M";
            var fabric = Texture(Silk(row.Name));
            foreach (var part in row.Value[2])
            {
                string stem = (string)part[0], kind = (string)part[1], display = (string)part[2];
                bool split = male && (kind is "Chest" or "Legs");
                void Add(string id, params string[] fits)
                {
                    var slot = Part(id, "UMA/Illustrated Fabric", fabric);
                    var r = WardrobePiece(id, display, kind, slot);
                    r.compatibleRaces = fits.ToList();
                    Fit(r, kind, stem);
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PreviewPath(r));
                    if (kind == "Helmet") ConfigureCivilianHeadwear(r, slot.asset);
                    else if (sprite)
                        r.wardrobeRecipeThumbs = fits.Select(fit => new WardrobeRecipeThumb(fit, sprite)).ToList();
                    EditorUtility.SetDirty(r);
                    parts.Add(id, r);
                    links.Add((slot.slotName, slot.GetOverlay(0).asset.name, r.name));
                }
                if (kind == "Hair")
                {
                    if (male) Add(stem, TownMale, Human);
                    else Add(stem, Human);
                    Add(stem + "Anime", RaceName);
                }
                else if (split)
                {
                    Add(stem + "Male", TownMale);
                    Add(stem + "Female", Human, RaceName);
                }
                else if (male) Add(stem, TownMale, Human, RaceName);
                else Add(stem, Human, RaceName);
            }
        }

        UMATextRecipe Piece(string id) => parts.TryGetValue(id, out var item)
            ? item : index.GetRecipe(id, false) ?? throw new InvalidDataException(id);
        foreach (var row in styles.Properties())
        {
            string key = row.Name;
            bool male = (string)row.Value[1] == "M";
            bool east = key is "Haori" or "Hakama" or "Magua" or "Labour" or "Manchu" or "Han"
                or "Durumagi" or "Chima" or "Nurse" or "Barong" or "Maria";
            var outfit = new List<UMATextRecipe>();
            foreach (var part in row.Value[2])
            {
                string id = (string)part[0];
                outfit.Add(Piece(parts.ContainsKey(id) ? id : id + "Male"));
            }
            outfit.AddRange(row.Value[3].Values<string>().Select(Piece));
            if (male) outfit.Add(Piece("Eyebrows_Thin_Average"));
            else
            {
                if (east)
                {
                    outfit.Add(Piece("KyudoFace_Recipe"));
                    outfit.Add(Piece("KyudoBrows_Recipe"));
                }
                else outfit.Add(Piece("KyudoBrows_Recipe"));
                outfit.Add(Piece("underwear_white_Recipe"));
            }
            var (width, jaw, eyes, nose, cheek, stature) = key switch
            {
                "Dock" => (.56f,.64f,.42f,.56f,.57f,.52f),
                "Walk" => (.44f,.37f,.49f,.51f,.48f,.54f),
                "Ball" => (.49f,.33f,.55f,.39f,.51f,.47f),
                "Blouse" => (.46f,.43f,.46f,.48f,.44f,.57f),
                "Maid" => (.52f,.45f,.52f,.41f,.55f,.43f),
                "Haori" => (.51f,.41f,.47f,.35f,.57f,.45f),
                "Hakama" => (.48f,.55f,.43f,.44f,.53f,.53f),
                "Magua" => (.55f,.52f,.41f,.38f,.61f,.49f),
                "Han" => (.48f,.36f,.51f,.32f,.52f,.46f),
                "Manchu" => (.52f,.42f,.48f,.36f,.57f,.50f),
                "Labour" => (.49f,.56f,.45f,.37f,.54f,.44f),
                "Durumagi" => (.51f,.54f,.43f,.42f,.58f,.53f),
                "Chima" => (.49f,.36f,.49f,.37f,.55f,.46f),
                "Stamboul" => (.52f,.58f,.43f,.62f,.51f,.55f),
                "Bindalli" => (.48f,.39f,.51f,.48f,.55f,.53f),
                "Barong" => (.54f,.48f,.45f,.41f,.54f,.47f),
                "Maria" => (.47f,.43f,.52f,.43f,.53f,.45f),
                "Kurta" => (.47f,.53f,.53f,.54f,.49f,.55f),
                "Sari" => (.48f,.4f,.57f,.5f,.54f,.49f),
                "Nurse" => (.52f,.44f,.47f,.34f,.57f,.48f),
                _ => throw new InvalidDataException(key)
            };
            var dna = new[]
            {
                new DnaDef("headWidth", width), new DnaDef("jawsSize", jaw), new DnaDef("eyeSize", eyes),
                new DnaDef("eyeDepth", east ? .38f : .51f), new DnaDef("nosePronounced", nose),
                new DnaDef("cheekWidth", cheek), new DnaDef("height", stature),
                new DnaDef("shoulderWidth", male ? .52f : .42f), new DnaDef("chinSize", male ? .51f : .42f),
                new DnaDef("noseWidth", male ? .53f : .41f), new DnaDef("lipsSize", male ? .5f : .45f),
                new DnaDef("breastSize", male ? .5f : .33f), new DnaDef("waist", male ? .51f : .38f)
            };
            string basis = male ? "Assets/ImportedWardrobe/Jellicoe/John Jellicoe.asset" :
                east ? Folder + "Kyudo Archer.asset" : "Assets/UMA/UMA3/Presets/Julie.asset";
            string skin = key switch
            {
                "Kurta" => "AF7856", "Sari" => "B88160", "Barong" => "CB9F7D", "Maria" => "DCA98D",
                "Stamboul" => "C69B80", "Bindalli" => "E2BCA1", "Durumagi" => "DDC1A9",
                "Chima" => "F0DBCE", "Nurse" => "EFD8CB", _ => null
            };
            SaveCivilian(Folder + (string)row.Value[0] + ".asset", Folder + collection + key + "Portrait.png",
                male ? TownMale : Human, outfit, dna, basis,
                east || skin != null ? new Color32(72,46,32,255) : new Color32(93,103,101,255),
                east || skin != null ? "211D1A" : "59332A", skin);
        }
        SaveUniformEntries(index, links);
    }
}
