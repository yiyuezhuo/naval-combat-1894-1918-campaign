// Execute in Play Mode via Unity CLI script eval in Index Based Character Creator.
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.UIElements;
var collection = "MeijiMarshal";
var checkedRecipes = new HashSet<string>();
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var c = Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var root = c.GetComponent<UIDocument>().rootVisualElement;
void Click(Button b) => typeof(Clickable).GetMethod("Invoke", flags).Invoke(b.clickable, new object[] { null });
var field = c.GetType().GetField("avatar", flags);
var load = c.GetType().GetMethod("LoadDefinition", flags);
var ready = c.GetType().GetField("ready", flags);
await Wait.Until(() => (bool)ready.GetValue(c) && field.GetValue(c) != null);
var saved = ((DynamicCharacterAvatar)field.GetValue(c)).GetAvatarDefinition(false, false);

var results = new List<string>();
var excluded = IndexedCharacters.CorrectedAppearance.NonHistoricalRecipeNames();
try
{
    foreach (var race in new[] { "Anime Female", "Human Female 3.0" })
        foreach (var key in new[] { "A", "B", "C" })
        {
            string title = "Meiji Marshal " + key;
            bool primary = race == "Anime Female";
            var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>($"Assets/AnimeFemale/{title}.asset");
            if (AssetDatabase.GetLabels(preset).Contains(IndexedCharacters.CorrectedAppearance.NonHistoricalLabel))
                throw new Exception(title);
            var ids = preset.WardrobeRecipes.OfType<UMAWardrobeRecipe>()
                .Where(r => primary || r.wardrobeSlot != "Hair").Select(r => r.name).ToArray();
            if (primary)
            {
                if (!preset.Icon || preset.Icon.width != 256 || preset.Icon.height != 256) throw new Exception("Portrait missing " + key);
                Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
                var entry = root.Query<Button>().ToList().Single(b => b.tooltip == title);
                if (entry.Q<Image>().image != preset.Icon) throw new Exception("Preset thumbnail " + key);
                Click(entry);
            }
            else
            {
                var def = new AvatarDefinition { RaceName = race, Wardrobe = ids.Append("Hair_Bob_Recipe").ToArray() };
                load.Invoke(c, new object[] { def });
            }
            await Task.Delay(360);
            var a = (DynamicCharacterAvatar)field.GetValue(c);
            await Wait.Until(() => (bool)ready.GetValue(c) && a.umaData != null && !a.UpdatePending() &&
                a.GetComponent<Animator>() && a.GetComponent<Animator>().isInitialized);
            var slots = a.umaData.umaRecipe.slotDataList.Where(s => s != null).ToList();
            if (a.activeRace.name != race || !ids.All(id => a.WardrobeRecipes.Values.Any(r => r.name == id)))
                throw new Exception("Missing pieces " + key + " " + race);
            foreach (var recipe in a.WardrobeRecipes.Values.OfType<UMAWardrobeRecipe>().Where(r => ids.Contains(r.name)))
            {
                if (!recipe.compatibleRaces.Contains(race) || (recipe.name.StartsWith(collection) && excluded.Contains(recipe.name)))
                    throw new Exception(recipe.name);
                var sr = recipe.PackedLoad().slotsV3.Single();
                if (recipe.wardrobeSlot == "Helmet" && !a.VertexOverrides.ContainsKey(sr.id))
                    throw new Exception("Missing headwear fit " + sr.id);
                var icon = recipe.GetWardrobeRecipeThumbFor(race);
                if (!icon || icon.texture.width != 128 || icon.texture.height != 128 || icon.texture.mipmapCount != 1)
                    throw new Exception("Invalid wardrobe thumbnail " + recipe.name);
                if (checkedRecipes.Add(recipe.name))
                {
                    var op = Addressables.LoadAssetsAsync<UnityEngine.Object>(recipe.name, null);
                    try
                    {
                        await op.Task;
                        if (op.Status != AsyncOperationStatus.Succeeded ||
                            !op.Result.OfType<SlotDataAsset>().Any(s => s.slotName == sr.id) ||
                            !op.Result.OfType<OverlayDataAsset>().Any(o => o.name == sr.overlays.Single().id))
                            throw new Exception("Missing dependencies for " + recipe.name);
                    }
                    finally { Addressables.Release(op); }
                }
                if (!slots.Any(s => s.slotName == sr.id && s.GetOverlay(0)?.asset.name == sr.overlays.Single().id))
                    throw new Exception("Slot or overlay absent " + sr.id);
            }
            var motion = a.umaData.GetComponent<VesperPanelMotion>();
            if (!motion || !motion.enabled || motion.GetType().GetField("outerSkirt", flags).GetValue(motion) == null)
                throw new Exception("Missing skirt animation on " + title);

            if (key == "B" && Enumerable.Range(1, 4).Any(i =>
                !a.umaData.skeleton.GetBoneTransform("MeijiMarshalFurisodeOuterRightSleeve" + i)))
                throw new Exception("Missing furisode sleeve bones");

            // The riding breeches are a separate item. Both dresses cover the Legs slot.
            var chest = (UMAWardrobeRecipe)a.WardrobeRecipes["Chest"];
            if (chest.suppressWardrobeSlots.Contains("Legs") != (key != "A"))
                throw new Exception("Incorrect leg suppression on " + title);
            foreach (var category in key == "A" ? new[] { "Helmet", "Legs" } : new[] { "Helmet" })
            {
                var recipe = (UMAWardrobeRecipe)a.WardrobeRecipes[category];
                var id = recipe.PackedLoad().slotsV3.Single().id;
                foreach (var equip in new[] { false, true })
                {
                    if (equip) a.SetSlot(recipe);
                    else a.ClearSlot(category);
                    a.BuildCharacter();
                    await Task.Delay(350);
                    await Wait.Until(() => !a.UpdatePending());
                    if (a.umaData.umaRecipe.slotDataList.Any(s => s?.slotName == id) != equip ||
                        a.WardrobeRecipes["Chest"] != chest)
                        throw new Exception("Wardrobe change failed for " + id);
                }
            }
            results.Add(title + " " + race);
        }
}
finally
{
    load.Invoke(c, new object[] { saved });
}
if (checkedRecipes.Count(r => r.StartsWith(collection)) != 9)
    throw new Exception("Expected nine new wardrobe labels.");
return $"Verified {results.Count} outfits, including {checkedRecipes.Count} Addressable recipes.";
