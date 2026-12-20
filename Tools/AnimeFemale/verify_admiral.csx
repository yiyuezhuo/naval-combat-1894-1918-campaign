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

void CheckHair(DynamicCharacterAvatar avatar, string collection, bool worn)
{
    var slot = avatar.umaData.umaRecipe.slotDataList.Single(s => s?.slotName == collection + "AdmiralHair");
    var hair = avatar.umaData.GetRenderer(slot.skinnedMeshRenderer);
    int i = hair.sharedMesh.GetBlendShapeIndex(slot.slotName + "Cape");
    if (i < 0 || Mathf.Abs(hair.GetBlendShapeWeight(i) - (worn ? 100 : 0)) > .01f)
        throw new Exception("Hair clearance did not follow cape equipment");
}

var excluded = IndexedCharacters.CorrectedAppearance.NonHistoricalRecipeNames();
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

foreach (var collection in new[] { "Japanese", "Russian", "Qing" })
foreach (string suffix in collection == "Qing" ? new[] { "A", "B", "C", "D" } : new[] { "A", "B", "C" })
{
    string label = collection + " Admiral " + suffix;
    Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
    var button = root.Query<Button>().ToList().Single(b => b.tooltip == label);
    var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/AnimeFemale/" + label + ".asset");
    if (!preset.Icon || preset.Icon.width != 256 || button.Q<Image>().image != preset.Icon)
        throw new Exception("Missing preset icon for " + label);
    if (AssetDatabase.GetLabels(preset).Contains(IndexedCharacters.CorrectedAppearance.NonHistoricalLabel))
        throw new Exception("Unexpected historical exclusion " + label);
    var recipes = preset.WardrobeRecipes.Cast<UMAWardrobeRecipe>().ToArray();
    foreach (var recipe in recipes.Where(r => r.name.StartsWith("Admiral") || r.name.StartsWith("RussianAdmiral") || r.name.StartsWith("QingAdmiral")))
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
    if (collection != "Japanese") CheckHair(avatar, collection, suffix == "C");
    if (suffix == "C")
    {
        string slotId = collection == "Japanese" ? "AdmiralCape" : collection + "AdmiralCape";
        var cape = avatar.umaData.umaRecipe.slotDataList.Single(s => s?.slotName == slotId);
        var mesh = avatar.umaData.GetRenderer(cape.skinnedMeshRenderer).sharedMesh;
        foreach (var side in new[] { "Left", "Right" })
            if (mesh.GetBlendShapeIndex("AdmiralReach" + side) < 0)
                throw new Exception("Missing " + side + " reach");
    }
    foreach (var category in new[] { "Helmet", "Legs", "Hands", "Shoulders", "BottomUnderlayer" }.Where(k => recipes.Any(r => r.wardrobeSlot == k)))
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
            if (category == "Shoulders" && avatar.GetComponent<AdmiralCapeMotion>()?.enabled != equipped)
                throw new Exception("Cape binding did not follow equipment");
            if (category == "Shoulders" && collection != "Japanese") CheckHair(avatar, collection, equipped);
            if (present != equipped || !avatar.WardrobeRecipes.ContainsKey("Chest") ||
                !avatar.WardrobeRecipes.ContainsKey("Hair"))
                throw new Exception("Failed wardrobe change for " + recipe.name);
        }
    }
}
if (checkedLabels.Count != 29) throw new Exception("Expected nine Japanese, twelve Russian and eight Qing Admiral recipes");
// Ensure the shared boots still resolve under their original labels.
foreach (var id in new[] { "RedcoatBoots", "MeijiBoots" })
    await CheckLabel(AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/AnimeFemale/" + id + "_Wardrobe.asset"));
return "Verified ten Japanese, Russian and Qing Admiral presets, 29 wardrobe labels and both original boot labels.";
