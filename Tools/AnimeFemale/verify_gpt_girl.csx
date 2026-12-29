// Unity Pipeline script eval, Creator Play Mode. Use a scratch .cs copy.
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using IndexedCharacters;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UIElements;

var creator = Object.FindAnyObjectByType<IndexCharacterCreator>();
var root = creator.GetComponent<UIDocument>().rootVisualElement;
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
void Click(Button b) => typeof(Clickable).GetMethod("Invoke", flags).Invoke(b.clickable, new object[] { null });
var field = creator.GetType().GetField("avatar", flags);
var load = creator.GetType().GetMethod("LoadDefinition", flags);
var ready = creator.GetType().GetField("ready", flags);
DynamicCharacterAvatar Current() => (DynamicCharacterAvatar)field.GetValue(creator);
await Wait.Until(() => (bool)ready.GetValue(creator) && Current());
var saved = Current().GetAvatarDefinition(true, true);
var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/AnimeFemale/GPT Girl.asset");
var recipes = preset.WardrobeRecipes.OfType<UMAWardrobeRecipe>().ToArray();
var seen = new HashSet<string>();
async Task Built()
{
    int frame = Time.frameCount;
    await Task.Delay(375);
    await Wait.Until(() => Time.frameCount >= frame + 4 && (bool)ready.GetValue(creator)
        && Current().umaData != null && !Current().UpdatePending()
        && Current().GetComponent<Animator>()?.isInitialized == true, timeoutMs: 12000);
}
if (recipes.Length != 5 || !preset.Definition.Wardrobe.SequenceEqual(recipes.Select(r => r.name)) ||
    !recipes.Any(r => r.name == "underwear_white_Recipe"))
    throw new Exception("Incorrect preset definition or missing ivory underlayer.");
try
{
    Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
    var button = root.Query<Button>().ToList().Single(b => b.tooltip == preset.name);
    if (!preset.Icon || preset.Icon.width != 256 || preset.Icon.height != 256 || button.Q<Image>().image != preset.Icon)
        throw new Exception("Invalid preset portrait.");
    foreach (string race in new[] { "Anime Female", "Human Female 3.0" })
    {
        var items = recipes.Where(r => r.compatibleRaces.Contains(race)).ToArray();
        if (race == "Anime Female") Click(button);
        else
        {
            var def = new AvatarDefinition { RaceName = race,
                Wardrobe = items.Select(r => r.name).Append("Hair_Bob_Recipe").ToArray() };
            load.Invoke(creator, new object[] { def });
        }
        await Built();
        var a = Current();
        if (a.activeRace.name != race || !items.All(r => a.WardrobeRecipes.Values.Any(v => v.name == r.name)))
            throw new Exception("Missing recipe on " + race);
        var motion = a.umaData.GetComponent<VesperPanelMotion>();
        if (!motion || !motion.enabled || motion.GetType().GetField("outerSkirt", flags).GetValue(motion) == null)
            throw new Exception("Skirt solver missing on " + race);
        foreach (var recipe in items.Where(r => r.name.StartsWith("GPTGirl")))
        {
            var part = recipe.PackedLoad().slotsV3.Single();
            var overlay = part.overlays.Single().id;
            var slot = a.umaData.umaRecipe.slotDataList.Single(s => s?.slotName == part.id);
            var renderer = a.umaData.GetRenderers()[slot.skinnedMeshRenderer];
            if (slot.GetOverlay(0).asset.name != overlay || !renderer.enabled ||
                !renderer.sharedMaterials[slot.submeshIndex].shader.isSupported)
                throw new Exception("Invalid renderer for " + part.id);
            var icon = recipe.GetWardrobeRecipeThumbFor(race);
            if (!icon || icon.texture.width != 128 || icon.texture.height != 128 || icon.texture.mipmapCount != 1)
                throw new Exception("Invalid thumbnail for " + part.id);
            if (!seen.Add(recipe.name)) continue;
            var op = Addressables.LoadAssetsAsync<Object>(recipe.name, null);
            try
            {
                await op.Task;
                if (op.Status != AsyncOperationStatus.Succeeded ||
                    !op.Result.OfType<SlotDataAsset>().Any(s => s.slotName == part.id) ||
                    !op.Result.OfType<OverlayDataAsset>().Any(o => o.name == overlay))
                    throw new Exception("Missing packed dependencies for " + part.id);
            }
            finally { Addressables.Release(op); }
        }
        foreach (var recipe in items.Where(r => r.wardrobeSlot is "Helmet" or "Feet"))
        {
            var id = recipe.PackedLoad().slotsV3.Single().id;
            foreach (bool equip in new[] { false, true })
            {
                if (equip) a.SetSlot(recipe);
                else a.ClearSlot(recipe.wardrobeSlot);
                a.BuildCharacter();
                await Built();
                if (a.umaData.umaRecipe.slotDataList.Any(s => s?.slotName == id) != equip ||
                    a.WardrobeRecipes["Chest"].name != "GPTGirlGown_Wardrobe")
                    throw new Exception("Wardrobe toggle failed for " + id);
            }
        }
    }
}
finally { load.Invoke(creator, new object[] { saved }); }
if (seen.Count != 4) throw new Exception("Expected four new recipes.");
return "GPT Girl verified on Anime Female. Gown and shoes verified on Human Female 3.0.";
