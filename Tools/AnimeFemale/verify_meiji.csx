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

var checkedLabels = new HashSet<string>();
async Task CheckLabel(UMAWardrobeRecipe recipe)
{
    if (!checkedLabels.Add(recipe.name)) return;
    var op = Addressables.LoadAssetsAsync<UnityEngine.Object>(recipe.name, null);
    try
    {
        await op.Task;
        var slot = recipe.PackedLoad().slotsV3.Single().id;
        string overlay = recipe.name.Replace("_Wardrobe", "_overlay");
        if (op.Status != AsyncOperationStatus.Succeeded ||
            !op.Result.OfType<SlotDataAsset>().Any(s => s.slotName == slot) ||
            !op.Result.OfType<OverlayDataAsset>().Any(o => o.name == overlay))
            throw new Exception("Missing slot or overlay for " + recipe.name);
    }
    finally { Addressables.Release(op); }
}

foreach (string suffix in new[] { "A", "Summer A", "B", "Summer B" })
{
    string label = "Meiji Infantry " + suffix;
    Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
    var button = root.Query<Button>().ToList().Single(b => b.tooltip == label);
    var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/AnimeFemale/" + label + ".asset");
    if (!preset.Icon || preset.Icon.width != 256 || button.Q<Image>().image != preset.Icon)
        throw new Exception("Missing preset icon for " + label);
    var recipes = preset.WardrobeRecipes.Cast<UMAWardrobeRecipe>().ToArray();
    foreach (var recipe in recipes.Where(r => r.name.StartsWith("Meiji")))
    {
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
    foreach (var category in new[] { "Helmet", "Legs" })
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
if (checkedLabels.Count != 12) throw new Exception("Expected 12 Meiji recipes");
// Ensure the shared slots still resolve under their original labels.
foreach (var id in new[] { "Gallery3Hair", "RedcoatBoots" })
    await CheckLabel(AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/AnimeFemale/" + id + "_Wardrobe.asset"));
return "Verified four Meiji presets, twelve new wardrobe labels and both original shared slots.";
