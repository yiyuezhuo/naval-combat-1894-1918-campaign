// Unity CLI script eval in Edit Mode, Index Based Character Creator scene.
// Compare generated appearances with complete preset outfits, including female fits.
using System.IO;
using System.Reflection;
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
var tagged = CorrectedAppearance.NonHistoricalRecipeNames();
var excluded = CorrectedAppearance.NonHistoricalExclusions(tagged);
var historical = new HistoricalAppearance(profiles, excluded);
var empty = CorrectedAppearance.CreateGenerator(profiles, new HashSet<string>());
var standard = CorrectedAppearance.CreateGenerator(profiles);
var results = new List<string>();
string Slot(string id) => recipes[id].wardrobeSlot;
string Clothing(IEnumerable<string> items) => string.Join("|", items
    .Where(id => Slot(id) is not ("Hair" or "Face" or "Beard" or "Eyebrows")).OrderBy(id => id, StringComparer.Ordinal));

var templates = new Dictionary<string, string>();
foreach (var rule in rules["historicalOutfits"])
foreach (string name in rule["presets"].Values<string>())
{
    var preset = presets.Single(p => p.name == name);
    if (AssetDatabase.GetLabels(preset).Contains("non-historically")) throw new Exception(name);
    var ids = preset.Definition.Wardrobe;
    string role = (string)rule["role"];
    string clothing = Clothing(ids);
    templates[clothing] = role;
    if (role is "Navy" or "Army" or "Infantry" or "Sailor")
        templates[clothing.Replace("Male_", "Female_")] = role;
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
        if (i < 10 && raw != empty(race, i)) throw new Exception("Empty exclusion set changed historical generation");
        var a = AvatarDefinition.FromCompressedString(raw);
        var ids = a.Wardrobe;
        string outfit = Clothing(ids);
        var h = ids.SingleOrDefault(s => Slot(s) == "Hair");
        if (ids.Any(excluded.Contains) || !templates.ContainsKey(outfit) || ids.GroupBy(Slot).Any(g => g.Count() > 1) ||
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
    var roles = outfits.Select(o => templates[o]).ToHashSet();
    if (!roles.SetEquals(new[] { "Navy", "Army", "Sailor", "Infantry", "Formal", "Civilian" }))
        throw new Exception("Incomplete historical pool for " + race);
    results.Add($"{race} 1000 seeds, {outfits.Count} outfits, {roles.Count} categories, {hairstyles.Count} hair choices, {irises.Count} eye colors");
}
var unrestricted = Enumerable.Range(0, 100).Select(i =>
    AvatarDefinition.FromCompressedString(standard("Human Male 3.0", i))).ToList();
if (!unrestricted.Any(a => !hair.Contains(Properties(a, "Hair"))) ||
    !unrestricted.Any(a => !templates.ContainsKey(Clothing(a.Wardrobe))))
    throw new Exception("Ordinary randomization lost access to the wider pool");

// Check the campaign entry point with the current model selection, leaving preferences intact.
var settings = typeof(Campaign3.CampaignAppearanceSettings);
var factory = settings.GetMethod("CreateGenerator", BindingFlags.Static | BindingFlags.NonPublic);
var campaign = (Func<int, string>)factory.Invoke(null, new object[] { profiles, tagged });
bool include = (bool)settings.GetProperty("IncludeNonHistorical", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
for (int seed = 0; seed < 300; ++seed)
{
    string raw = campaign(seed);
    string race = AvatarDefinition.FromCompressedString(raw).RaceName;
    string expected = include ? standard(race, seed) : historical.Generate(race, seed);
    if (raw != expected) throw new Exception($"Campaign pool differs for {race} seed {seed}");
}
results.Add($"Campaign matched 300 seeds, Include Non-historically = {include}");
if (!previous.Equals(Random.state)) throw new Exception("The generator changed the caller's random state");
return results;
