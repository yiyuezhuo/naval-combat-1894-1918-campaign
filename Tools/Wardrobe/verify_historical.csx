// Unity CLI script eval in Edit Mode, Index Based Character Creator scene.
// Compare generated appearances with complete preset outfits, including female fits.
using System.IO;
using System.Reflection;
using CoreUtils;
using IndexedCharacters;
using Newtonsoft.Json.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using Random = UnityEngine.Random;

var creator = Object.FindAnyObjectByType<IndexCharacterCreator>();
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
var profiles = (UMARandomizer[])typeof(IndexCharacterCreator).GetField("randomProfiles", flags).GetValue(creator);
var presets = (UMAPreset[])typeof(IndexCharacterCreator).GetField("presets", flags).GetValue(creator);
var recipes = UMAAssetIndexer.Instance.GetAllAssets<UMAWardrobeRecipe>().Where(r => r).ToDictionary(r => r.name);
var rules = JObject.Parse(File.ReadAllText("Assets/StreamingAssets/Appearances/random.json"));
var excluded = CorrectedAppearance.NonHistoricalExclusions(CorrectedAppearance.NonHistoricalRecipeNames());
var historical = new HistoricalAppearance(profiles, excluded);
var empty = new HistoricalAppearance(profiles, new HashSet<string>());
var standard = CorrectedAppearance.CreateGenerator(profiles);
var results = new List<string>();
string Slot(string id) => recipes[id].wardrobeSlot;
string Clothing(IEnumerable<string> items) => string.Join("|", items
    .Where(id => Slot(id) is not ("Hair" or "Face" or "Beard" or "Eyebrows")).OrderBy(id => id, StringComparer.Ordinal));

var templates = new HashSet<string>();
foreach (var rule in rules["historicalOutfits"])
foreach (string name in rule["presets"].Values<string>())
{
    var preset = presets.Single(p => p.name == name);
    if (AssetDatabase.GetLabels(preset).Contains("non-historically")) throw new Exception(name);
    var ids = preset.Definition.Wardrobe;
    templates.Add(Clothing(ids));
    if ((string)rule["role"] is "Navy" or "Army" or "Infantry" or "Sailor")
        templates.Add(Clothing(ids).Replace("Male_", "Female_"));
}

var human = profiles.SelectMany(p => p.RandomAvatars).First(p => p.RaceName == "Human Male 3.0");
OverlayColorData[] Palette(string key) => human.SharedColors.First(c => c.ColorName == key).ColorTable.colors;
var naturalEyes = Palette("Eyes").Where(c => rules["historicalEyes"].Values<string>().Contains(c.name))
    .Select(c => ColorDef.ToUInt(c.color)).ToHashSet();
HashSet<string> Natural(string key, string field) => Palette(key)
    .Where(c => rules[field].Values<string>().Contains(c.name))
    .Select(c => string.Join("|", c.PropertyBlock.GetPropertyStrings())).ToHashSet();
var skin = Natural("Skin", "historicalSkin");
var hair = Natural("Hair", "historicalHairColors");
string Properties(AvatarDefinition def, string key) => string.Join("|", def.Colors.Single(c => c.name == key).shaderParms);
var previous = Random.state;
foreach (var style in rules["historicalStyles"])
{
    string race = (string)style["race"];
    var allowed = style["hair"].Values<string>().Concat(style["presetHair"].Values<string>()).ToHashSet();
    var outfits = new HashSet<string>();
    var hairstyles = new HashSet<string>();
    var irises = new HashSet<uint>();
    for (int i = 0; i < 1000; ++i)
    {
        var raw = historical.Generate(race, i);
        if (i < 10 && raw != historical.Generate(race, i)) throw new Exception("Unstable seed " + i);
        var a = AvatarDefinition.FromCompressedString(raw);
        var ids = a.Wardrobe;
        string outfit = Clothing(ids);
        var h = ids.SingleOrDefault(s => Slot(s) == "Hair");
        if (ids.Any(excluded.Contains) || !templates.Contains(outfit) || ids.GroupBy(Slot).Any(g => g.Count() > 1) ||
            (h != null && !allowed.Contains(h)) || (h == null && race != "Human Male 3.0") ||
            (h == "BraidedQueue_Wardrobe" && !ids.Any(s => s is "SilkMaguaMale_Wardrobe" or "IndigoDuanguaMale_Wardrobe")))
            throw new Exception($"Unexpected outfit for {race} seed {i} " + string.Join(", ", ids));
        var iris = a.Colors.Single(c => c.name == "Eyes").channels.Single(c => c.chan == 0).mCol;
        if (!naturalEyes.Contains(iris)) throw new Exception($"Unexpected eyes for {race} seed {i}");
        if (race != "Anime Female" && (!skin.Contains(Properties(a, "Skin")) ||
            !hair.Contains(Properties(a, "Hair")) || Properties(a, "Hair") != Properties(a, "Brows")))
            throw new Exception($"Unexpected skin or hair for {race} seed {i}");
        outfits.Add(outfit);
        hairstyles.Add(h ?? "bald");
        irises.Add(iris);
    }
    results.Add($"{race} 1000 seeds, {outfits.Count} outfits, {hairstyles.Count} hair choices, {irises.Count} eye colors");

    string Chest(Country country, int year, LeaderBackground role) =>
        AvatarDefinition.FromCompressedString(empty.Generate(race, 7, new HistoricalAppearance.Context(year, country, new[] { role })))
            .Wardrobe.Single(id => Slot(id) == "Chest");
    if (!Chest(Country.Japan, 1905, LeaderBackground.Navy).StartsWith("JapaneseNavy") ||
        !Chest(Country.Germany, 1900, LeaderBackground.Army).StartsWith("Waldersee") ||
        !Chest(Country.Germany, 1917, LeaderBackground.Army).StartsWith("Hindenburg") ||
        !Chest(Country.China, 1911, LeaderBackground.Army).StartsWith("NieCommand") ||
        !Chest(Country.China, 1912, LeaderBackground.Army).StartsWith("YuanCommand") ||
        !Chest(Country.Portugal, 1894, LeaderBackground.Navy).StartsWith(
            race == "Human Male 3.0" ? "Civilian" : "VioletGigot"))
        throw new Exception("Country, role, year or fallback failed for " + race);
}
var unrestricted = Enumerable.Range(0, 100).Select(i =>
    AvatarDefinition.FromCompressedString(standard("Human Male 3.0", i))).ToList();
if (!unrestricted.Any(a => !hair.Contains(Properties(a, "Hair"))) ||
    !unrestricted.Any(a => !templates.Contains(Clothing(a.Wardrobe))))
    throw new Exception("Ordinary randomization lost access to the wider pool");
if (!previous.Equals(Random.state)) throw new Exception("The generator changed the caller's random state");
return results;
