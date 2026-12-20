// Execute in Play Mode via Unity CLI script eval in Index Based Character Creator.
// Set false only for the initial capture before creating thumbnails with previews.py.
using System.IO;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.UIElements;
bool requireIcons = true;
var checkedRecipes = new HashSet<string>();
var dir = "AgentPreview/Civilians/";
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var c = Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var root = c.GetComponent<UIDocument>().rootVisualElement;
void Click(Button b) => typeof(Clickable).GetMethod("Invoke", flags).Invoke(b.clickable, new object[] { null });
var field = c.GetType().GetField("avatar", flags);
var lib = root.Q<DropdownField>("animationLibrary");
var clip = root.Q<DropdownField>("animationClip");
var camgo = new GameObject("Civilian fitting"); var cam = camgo.AddComponent<Camera>();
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
var savedLib = lib.value;
var savedClip = clip.value;
var saved = ((DynamicCharacterAvatar)field.GetValue(c)).GetAvatarDefinition(false, false);
var results = new List<string>();
var items = new Dictionary<string, string>{
 {"Lounge","Lounge Suit 1897"},{"Frock","Frock Coat 1890s"},{"Evening","White Tie 1905"},
 {"Komon","Meiji Komon (19th C.)"},{"Furisode","Meiji Furisode (Early 20th C.)"}
};
Directory.CreateDirectory(dir);
try
{
    lib.value = "Library 1"; clip.value = "A_TPose";
    foreach (var fit in new[] { "Primary", "Anime", "Female" })
        foreach (var pair in items)
        {
            string key = pair.Key;
            bool robe = key == "Komon" || key == "Furisode";
            bool primary = fit == "Primary";
            if (robe && fit == "Female") continue;
            string race = fit == "Anime" ? "Anime Female" : primary && !robe ? "Human Male 3.0" : "Human Female 3.0";
            string suffix = primary ? "" : fit;
            string path = (robe ? "Assets/AnimeFemale/" : "Assets/ImportedWardrobe/Civilians/" + key + "/") + pair.Value + ".asset";
            var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>(path);
            var ids = preset.WardrobeRecipes.Where(r => r.name.StartsWith("Civilian") || r.name.Contains("Shimada") || r.name.StartsWith("Meiji") || r.name.StartsWith("TabiZori")).Select(r => r.name).ToArray();
            if (primary)
            {
                if (requireIcons && (!preset.Icon || preset.Icon.width != 256)) throw new Exception("Portrait missing: " + key);
                Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
                var entry = root.Query<Button>().ToList().Single(b => b.tooltip == pair.Value);
                if (requireIcons && entry.Q<Image>().image != preset.Icon) throw new Exception("Preset thumbnail: " + key);
                Click(entry);
            }
            else
            {
                ids = ids.Select(n => n.EndsWith("Shimada_Wardrobe") ? n.Replace("Human" + key, "Anime" + key) : n.Replace("Male_Recipe", "Female_Recipe")).ToArray();
                var def = new AvatarDefinition { RaceName = race, Wardrobe = robe ? ids : ids.Append("RussianNavyShoesFemale_Recipe").ToArray() };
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
                if (recipe.wardrobeSlot == "Helmet" && race == "Anime Female" && !a.VertexOverrides.ContainsKey(sr.id))
                    throw new Exception("Missing headwear fit " + sr.id);
                if (requireIcons && !recipe.GetWardrobeRecipeThumbFor(race)) throw new Exception("Missing thumbnail " + recipe.name);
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
            var p = a.transform.position;
            var anim = a.GetComponent<Animator>();
            clip.value = "A_TPose"; await Task.Delay(220);
            if (robe)
            {
                var motion = a.GetComponent<VesperPanelMotion>();
                if (!motion || motion.GetType().GetField("outerSkirt", flags).GetValue(motion) == null || motion.GetType().GetField("sleevePanels", flags).GetValue(motion) == null) throw new Exception("Missing robe motion " + key);
            }
            var name = key + suffix;
            Shot(name + "T", a, p + Vector3.up * 1.03f, 1.18f, 710, 720, 0);
            if (primary) Shot(name + "Back", a, p + Vector3.up * 1.03f, 1.18f, 690, 760, 170);
            var h = anim.GetBoneTransform(HumanBodyBones.Head).position;
            anim.speed = 0; anim.Update(0); anim.enabled = false;
            foreach (bool left in new[] { true, false })
            {
                var arm = anim.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var elbow = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var axis = (Vector3.down + (robe ? .35f : .18f) * Mathf.Sign(Vector3.Dot(hand.position - a.transform.position, a.transform.right)) * a.transform.right).normalized;
                arm.rotation = Quaternion.FromToRotation(elbow.position - arm.position, axis) * arm.rotation;
                elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, axis) * elbow.rotation;
            }
            await Task.Delay(110);

            Shot(name, a, p + Vector3.up * 1.076f, 1.208f, 574, 904, 5);
            Shot(name + "Head", a, h + Vector3.up * (key == "Frock" ? .058f : .018f), key == "Frock" ? .433f : .397f, 480, 480, 9);
            if (robe) Shot(name + "Pins", a, h + Vector3.up * .16f - a.transform.right * .125f, .184f, 300, 300, -8);
            if (primary)
            {
                Shot(key + "Hat", a, h + Vector3.up * .166f, .223f, 320, 320, 22);
                Shot(key + "Coat", a, p + Vector3.up * (robe ? 1.095f : 1.437f), robe ? .82f : .414f, 384, 384, 7);
                Shot(key + "Legs", a, p + Vector3.up * .61f, .618f, 300, 300, 13);
                Shot(key + "Feet", a, p + Vector3.up * .109f, .26f, 300, 300, -29);
            }
            anim.enabled = true; anim.speed = 1;
            clip.value = "Walk_Formal_Loop"; await Task.Delay(360);
            var frame = Time.frameCount;
            await Wait.Until(() => Time.frameCount > frame + 2);
            if (!anim.GetCurrentAnimatorClipInfo(0).Any(i => i.clip.name.Contains("Walk"))) throw new Exception("Walk not playing");
            if (primary) Shot(key + "Side", a, p + Vector3.up * 1.05f, 1.2f, 452, 868, 99);
            Shot(name + "Walk", a, p + Vector3.up * .976f, 1.17f, 436, 720, 48);
            if (primary)
            {
                clip.value = "Idle_Loop"; await Task.Delay(400);
                Shot(key + "Idle", a, p + Vector3.up * 1.085f, 1.22f, 508, 874, -17);
            }
            results.Add(name);
            File.WriteAllLines(dir + "verified.txt", results);
        }
}
finally { Object.Destroy(camgo); lib.value = savedLib; clip.value = savedClip; load.Invoke(c, new object[] { saved }); }
if (results.Count != 13 || checkedRecipes.Count != 25) throw new Exception("Incomplete coverage");
return "Verified " + checkedRecipes.Count + " wardrobe recipes across " + results.Count + " fittings.";
