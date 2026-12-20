// Execute in Play Mode via Unity CLI script eval in Index Based Character Creator.
// Set false only for the initial capture before creating thumbnails with icons.py.
using System.IO;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.UIElements;
bool requireIcons = true;
var collection = "ArmyCommand";
var checkedRecipes = new HashSet<string>();
var dir = $"AgentPreview/{collection}/";
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var c = Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var root = c.GetComponent<UIDocument>().rootVisualElement;
void Click(Button b) => typeof(Clickable).GetMethod("Invoke", flags).Invoke(b.clickable, new object[] { null });
var field = c.GetType().GetField("avatar", flags);
var lib = root.Q<DropdownField>("animationLibrary");
var clip = root.Q<DropdownField>("animationClip");
var camgo = new GameObject("Army Command fitting"); var cam = camgo.AddComponent<Camera>();
cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.32f, .36f, .40f);
void Shot(string name, DynamicCharacterAvatar a, Vector3 target, float size, int width, int height, float angle)
{
    cam.aspect = (float)width / height; cam.orthographicSize = size;
    cam.transform.position = target + Quaternion.Euler(0, angle, 0) * a.transform.forward * 4; cam.transform.LookAt(target);
    var old = RenderTexture.active; var rt = RenderTexture.GetTemporary(width, height, 24); var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
    try { cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, width, height), 0, 0); tex.Apply(); File.WriteAllBytes(dir + name + ".png", tex.EncodeToPNG()); }
    finally { cam.targetTexture = null; RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); Object.Destroy(tex); }
}

var load = c.GetType().GetMethod("LoadDefinition", flags);
var ready = c.GetType().GetField("ready", flags);
await Wait.Until(() => (bool)ready.GetValue(c) && field.GetValue(c) != null);
var savedLib = lib.value;
var savedClip = clip.value;
var saved = ((DynamicCharacterAvatar)field.GetValue(c)).GetAvatarDefinition(false, false);

var results = new List<string>();
var items = Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText("Tools/Wardrobe/ArmyCommand/styles.json"));
Directory.CreateDirectory(dir);
try
{
    lib.value = "Library 1"; clip.value = "A_TPose";
    foreach (var race in new[] { "Human Male 3.0", "Anime Female", "Human Female 3.0" })
        foreach (var row in items)
        {
            string key = (string)row[0], title = (string)row[1];
            bool primary = race == "Human Male 3.0";
            string sex = primary ? "Male" : "Female";
            string suffix = primary ? "" : race == "Anime Female" ? "Anime" : "Female";
            var ids = new[] { "Headgear", "Tunic", "Trousers" }.Select(kind => key + "Command" + kind + sex + "_Recipe").ToArray();
            var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>($"Assets/ImportedWardrobe/ArmyCommand/{key}/{title}.asset");
            if (primary)
            {
                if (requireIcons && (!preset.Icon || preset.Icon.width != 256)) throw new Exception("Portrait missing " + key);
                Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
                var entry = root.Query<Button>().ToList().Single(b => b.tooltip == title);
                if (requireIcons && entry.Q<Image>().image != preset.Icon) throw new Exception("Preset thumbnail " + key);
                Click(entry);
            }
            else
            {
                var hair = race == "Anime Female" ? "MeijiBob_Wardrobe" : "Hair_Bob_Recipe";
                var def = new AvatarDefinition { RaceName = race, Wardrobe = ids.Append("PeriodInfantryBootsFemale_Recipe").Append(hair).ToArray() };
                load.Invoke(c, new object[] { def });
            }
            await Task.Delay(360);
            var a = (DynamicCharacterAvatar)field.GetValue(c);
            await Wait.Until(() => (bool)ready.GetValue(c) && a.umaData != null && !a.UpdatePending() && a.GetComponent<Animator>() && a.GetComponent<Animator>().isInitialized);
            var slots = a.umaData.umaRecipe.slotDataList.Where(s => s != null).ToList();
            if (a.activeRace.name != race || !ids.All(id => a.WardrobeRecipes.Values.Any(r => r.name == id))) throw new Exception("Missing pieces " + key + " " + race + " " + string.Join(",", a.WardrobeRecipes.Values.Select(r => r.name)));
            foreach (var recipe in a.WardrobeRecipes.Values.OfType<UMAWardrobeRecipe>().Where(r => ids.Contains(r.name)))
            {
                var sr = recipe.PackedLoad().slotsV3.Single();
                if (requireIcons)
                {
                    if (recipe.wardrobeSlot == "Helmet" && race == "Anime Female" && !a.VertexOverrides.ContainsKey(sr.id))
                        throw new Exception("Missing headwear fit " + sr.id);
                    var icon = recipe.GetWardrobeRecipeThumbFor(race);
                    if (!icon || icon.texture.width != 128 || icon.texture.height != 128 || icon.texture.mipmapCount != 1)
                        throw new Exception("Invalid wardrobe thumbnail " + recipe.name);
                }
                if (checkedRecipes.Add(recipe.name))
                {
                    var op = Addressables.LoadAssetsAsync<UnityEngine.Object>(recipe.name, null);
                    try
                    {
                        await op.Task;
                        if (op.Status != AsyncOperationStatus.Succeeded || !op.Result.OfType<SlotDataAsset>().Any(s => s.slotName == sr.id) ||
                          !op.Result.OfType<OverlayDataAsset>().Any(o => o.name == sr.overlays.Single().id)) throw new Exception("Missing dependencies for " + recipe.name);
                    }
                    finally { Addressables.Release(op); }
                }
                if (!slots.Any(s => s.slotName == sr.id && s.GetOverlay(0)?.asset.name == sr.overlays.Single().id)) throw new Exception("Slot or overlay absent " + sr.id);
            }
            if (primary)
            {
                var details = preset.WardrobeRecipes.OfType<UMAWardrobeRecipe>().Where(r => r.name.StartsWith(key+"Command") && (r.wardrobeSlot=="Beard" || r.wardrobeSlot=="Face"));
                foreach (var r in details)
                {
                    if (!a.WardrobeRecipes.Values.Contains(r) || !r.MeshModifiers.Any()) throw new Exception("Portrait recipe " + r.name);
                    if (requireIcons && !r.GetWardrobeRecipeThumbFor(race)) throw new Exception("Portrait recipe icon " + r.name);
                }
            }
            var p = a.transform.position;
            var anim = a.GetComponent<Animator>();
            clip.value = "A_TPose"; await Task.Delay(220);

            var name = key + suffix;
            var h = anim.GetBoneTransform(HumanBodyBones.Head).position;
            anim.speed = 0; anim.Update(0); anim.enabled = false;
            foreach (bool left in new[] { true, false })
            {
                var arm = anim.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var elbow = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var axis = (Vector3.down + .18f * Mathf.Sign(Vector3.Dot(hand.position - a.transform.position, a.transform.right)) * a.transform.right).normalized;
                arm.rotation = Quaternion.FromToRotation(elbow.position - arm.position, axis) * arm.rotation;
                elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, axis) * elbow.rotation;
            }
            await Task.Delay(110);


            bool anime = race == "Anime Female";
            Shot(name, a, p + Vector3.up * (anime ? 1.19f : 1.075f), anime ? 1.31f : 1.184f, 464, 896, 6);
            bool tall = key is "Oyama" or "Waldersee" or "Kitchener";
            Shot(name + "Portrait", a, h + Vector3.up * (tall ? .056f : -.032f), anime ? .556f : tall ? .470f : .384f, 512, 512, 7);
            if (primary)
            {
                Shot(key + "Face", a, h + Vector3.up * .024f, .226f, 256, 256, 7);
                Shot(key + "Headgear", a, h + Vector3.up * (tall ? .175f : .128f), tall ? .295f : .204f, 256, 256, 14);
                Shot(key + "Tunic", a, p + Vector3.up * 1.414f, .434f, 256, 256, 8);
                Shot(key + "Trousers", a, p + Vector3.up * .6f, .627f, 256, 256, 15);
                Shot(key + "Back", a, p + Vector3.up * 1.40f, .558f, 364, 364, 155);
            }
            anim.enabled = true; anim.speed = 1;
            results.Add(key + " " + race);
            File.WriteAllLines(dir + "verified.txt", results);
        }
}
finally
{
    Object.Destroy(camgo);
    lib.value = savedLib; clip.value = savedClip;
    load.Invoke(c, new object[] { saved });
}
return $"Verified {results.Count} outfits, {checkedRecipes.Count} Addressable recipes";
