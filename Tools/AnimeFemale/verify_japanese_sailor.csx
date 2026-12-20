// Run in Play Mode in Index Based Character Creator after importing the samples.
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UIElements;

var creator = Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var root = creator.GetComponent<UIDocument>().rootVisualElement;
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var field = creator.GetType().GetField("avatar", flags);
void Click(Button b) => typeof(Clickable).GetMethod("Invoke", flags).Invoke(b.clickable, new object[] { null });

var excluded = IndexedCharacters.CorrectedAppearance.NonHistoricalRecipeNames();
var checkedLabels = new HashSet<string>();
async Task CheckLabel(UMAWardrobeRecipe recipe)
{
    if (!checkedLabels.Add(recipe.name)) return;
    var op = Addressables.LoadAssetsAsync<UnityEngine.Object>(recipe.name, null);
    try
    {
        await op.Task;
        var part = recipe.PackedLoad().slotsV3.Single();
        var slot = part.id;
        var overlay = part.overlays.Single().id;
        if (op.Status != AsyncOperationStatus.Succeeded ||
            !op.Result.OfType<SlotDataAsset>().Any(s => s.slotName == slot) ||
            !op.Result.OfType<OverlayDataAsset>().Any(o => o.name == overlay))
            throw new Exception("Missing slot or overlay for " + recipe.name);
    }
    finally { Addressables.Release(op); }
}

foreach (string suffix in new[] { "A", "B", "C" })
{
    string label = "Japanese Sailor " + suffix;
    Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
    var button = root.Query<Button>().ToList().Single(b => b.tooltip == label);
    var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/AnimeFemale/" + label + ".asset");
    if (!preset.Icon || preset.Icon.width != 256 || button.Q<Image>().image != preset.Icon)
        throw new Exception("Missing preset icon for " + label);
    if (AssetDatabase.GetLabels(preset).Contains(IndexedCharacters.CorrectedAppearance.NonHistoricalLabel))
        throw new Exception("Unexpected historical exclusion " + label);
    var recipes = preset.WardrobeRecipes.Cast<UMAWardrobeRecipe>().ToArray();
    foreach (var recipe in recipes.Where(r => r.name.StartsWith("JapaneseSailor")))
    {
        if (excluded.Contains(recipe.name)) throw new Exception("Unexpected historical exclusion " + recipe.name);
        if (recipe.wardrobeSlot != "Hair" && !recipe.compatibleRaces.Contains("Human Female 3.0"))
            throw new Exception("Missing human fit for " + recipe.name);
        foreach (var race in recipe.compatibleRaces)
        {
            var thumb = recipe.GetWardrobeRecipeThumbFor(race);
            if (!thumb || thumb.texture.width != 128) throw new Exception("Missing thumbnail for " + recipe.name);
        }
        await CheckLabel(recipe);
    }

    Click(button);
    await Task.Delay(510);
    var avatar = (DynamicCharacterAvatar)field.GetValue(creator);
    await Wait.Until(() => avatar.umaData != null && !avatar.UpdatePending());
    if (!recipes.All(r => avatar.WardrobeRecipes.Values.Any(s => s.name == r.name)))
        throw new Exception("Missing wardrobe in " + label);
    if (!avatar.umaData.VertexOverrides.ContainsKey("JapaneseSailorCap"))
        throw new Exception("Missing Anime Female head fit " + label);
    foreach (var category in new[] { "Helmet", "Legs", "Feet", "Socks", "BottomUnderlayer" }.Where(k => recipes.Any(r => r.wardrobeSlot == k)))
    {
        var recipe = recipes.Single(r => r.wardrobeSlot == category);
        string slot = recipe.PackedLoad().slotsV3.Single().id;
        foreach (bool equipped in new[] { false, true })
        {
            if (equipped) avatar.SetSlot(recipe);
            else avatar.ClearSlot(category);
            avatar.BuildCharacter();
            await Task.Delay(410);
            await Wait.Until(() => !avatar.UpdatePending());
            bool present = avatar.umaData.umaRecipe.slotDataList.Any(s => s?.slotName == slot);
            if (present != equipped || !avatar.WardrobeRecipes.ContainsKey("Chest") ||
                !avatar.WardrobeRecipes.ContainsKey("Hair"))
                throw new Exception("Failed wardrobe change for " + recipe.name);
        }
    }
}
if (checkedLabels.Count != 8) throw new Exception("Expected eight Japanese Sailor recipes");
// Ink Knee Socks share the boot-compatible slot with British Redcoat.
await CheckLabel(AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/AnimeFemale/RedcoatHosiery_Wardrobe.asset"));
await CheckLabel(AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/AnimeFemale/BlackSchoolStrapShoes_Wardrobe.asset"));
return "Verified three Japanese Sailor presets, eight wardrobe labels and both original footwear labels.";
