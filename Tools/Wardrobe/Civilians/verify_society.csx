// Execute in Play Mode via Unity CLI script eval in Index Based Character Creator.
// Set false only for the initial capture before creating thumbnails with society_icons.py.
using System.IO;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.UIElements;
bool requireIcons = true;
var collection = "Society"; // Set to Ports for the regional outfits.
var checkedRecipes = new HashSet<string>();
var dir = $"AgentPreview/Civilians/{collection}/";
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
await Wait.Until(() => (bool)ready.GetValue(c) && field.GetValue(c) != null);
var savedLib = lib.value;
var savedClip = clip.value;
var saved = ((DynamicCharacterAvatar)field.GetValue(c)).GetAvatarDefinition(false, false);
var results = new List<string>();
var items = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText($"Tools/Wardrobe/Civilians/{collection.ToLowerInvariant()}.json"));
var hairNames = new HashSet<string>();
var idsMade = new HashSet<string>();
foreach (var row in items.Properties())
    foreach (var item in row.Value[2])
    {
        var stem = (string)item[0];
        var kind = (string)item[1];
        if (kind == "Hair") hairNames.Add(stem + "_Wardrobe");
        idsMade.Add(stem + ((string)row.Value[1]=="M" && (kind=="Chest" || kind=="Legs") ? "Male" : "") + "_Wardrobe");
    }
Directory.CreateDirectory(dir);
try
{
    lib.value = "Library 1"; clip.value = "A_TPose";
    foreach (var fit in new[] { "Primary", "Anime", "Female" })
        foreach (var pair in items.Properties())
        {
            string key = pair.Name, title = (string)pair.Value[0];
            bool robe = key is not ("Dock" or "Labour" or "Barong");
            bool primary = fit == "Primary", male = (string)pair.Value[1]=="M";
            if (!male && fit == "Female") continue;
            string race = fit == "Anime" ? "Anime Female" : primary && male ? "Human Male 3.0" : "Human Female 3.0";
            string suffix = primary ? "" : fit;
            var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/AnimeFemale/" + title + ".asset");
            var ids = preset.WardrobeRecipes.Where(r => idsMade.Contains(r.name)).Select(r => r.name).ToArray();
            if (primary)
            {
                if (requireIcons && (!preset.Icon || preset.Icon.width != 256)) throw new Exception("Portrait missing: " + key);
                Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
                var entry = root.Query<Button>().ToList().Single(b => b.tooltip == title);
                if (requireIcons && entry.Q<Image>().image != preset.Icon) throw new Exception("Preset thumbnail: " + key);
                Click(entry);
            }
            else
            {
                ids = ids.Select(n => fit == "Anime" && hairNames.Contains(n) ? n.Replace("_Wardrobe","Anime_Wardrobe") : n.Replace("Male_Wardrobe","Female_Wardrobe")).ToArray();
                var stock = preset.WardrobeRecipes.OfType<UMAWardrobeRecipe>().Where(r => !idsMade.Contains(r.name) &&
                    (r.wardrobeSlot == "Feet" || r.wardrobeSlot == "Hands")).Select(r=>r.name.Replace("Male_Recipe","Female_Recipe"));
                if (key == "Haori" || key == "Hakama" || key == "Dock")
                    stock = stock.Append(fit == "Anime" ? "MeijiBob_Wardrobe" : "Hair_Bob_Recipe");
                if (collection == "Ports")
                {
                    if (male) stock = stock.Append(fit == "Anime" ? "MeijiBob_Wardrobe" : "Hair_Bob_Recipe");
                    if (key == "Maria") stock = stock.Append("CloudBunAnime_Wardrobe");
                }
                var def = new AvatarDefinition { RaceName = race, Wardrobe = ids.Concat(stock).ToArray() };
                load.Invoke(c, new object[] { def });
            }
            await Task.Delay(540);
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
            var p = a.transform.position;
            var anim = a.GetComponent<Animator>();
            clip.value = "A_TPose"; await Task.Delay(220);
            if (robe)
            {
                var motion = a.GetComponent<VesperPanelMotion>();
                if (!motion || motion.GetType().GetField("outerSkirt", flags).GetValue(motion) == null || ((key=="Haori" || key=="Hakama") && motion.GetType().GetField("sleevePanels", flags).GetValue(motion) == null)) throw new Exception("Missing robe motion " + key);
            }
            var name = key + suffix;
            Shot(name + "T", a, p + Vector3.up * 1.116f, 1.264f, 710, 720, 0);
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

            Shot(name, a, p + Vector3.up * 1.112f, 1.248f, 574, 904, 5);
            bool tall = key is "Walk" or "Manchu" or "Durumagi" or "Barong" or "Kurta";
            Shot(name + "Head", a, h + Vector3.up * (tall ? .101f : .026f), tall ? .45f : .383f, 480, 480, 9);
            Shot(name + "Hair", a, h + Vector3.up * .057f, .343f, 340, 340, 136);
            bool longBody = robe && key is not ("Blouse" or "Kurta" or "Stamboul");
            bool rear = key is "Chima" or "Maria";
            Shot(name + "Hat", a, h + Vector3.up * (rear ? .034f : .184f),
                key is "Durumagi" or "Barong" ? .425f : .307f, 320, 320, rear ? 144 : 21);
            Shot(name + "Coat", a, p + Vector3.up * (longBody ? .99f : 1.443f), longBody ? .88f : .427f, 440, 440, 6);
            Shot(name + "Legs", a, p + Vector3.up * .65f, .67f, 384, 384, 11);
            if (key == "Ball") Shot(name + "Hands", a, anim.GetBoneTransform(HumanBodyBones.LeftHand).position + Vector3.up * .11f, .344f, 340, 340, -27);
            if (primary) Shot(key + "Feet", a, p + Vector3.up * .12f, .267f, 300, 300, -29);
            anim.enabled = true; anim.speed = 1;
            clip.value = "Walk_Formal_Loop"; await Task.Delay(360);
            var frame = Time.frameCount;
            await Wait.Until(() => Time.frameCount > frame + 2);
            if (!anim.GetCurrentAnimatorClipInfo(0).Any(i => i.clip.name.Contains("Walk"))) throw new Exception("Walk not playing");
            if (primary) Shot(key + "Side", a, p + Vector3.up * 1.12f, 1.256f, 452, 868, 99);
            Shot(name + "Walk", a, p + Vector3.up * 1.104f, 1.266f, 436, 720, 48);
            if (primary)
            {
                clip.value = "Idle_Loop"; await Task.Delay(400);
                Shot(key + "Idle", a, p + Vector3.up * 1.111f, 1.257f, 508, 874, -17);
            }
            if (requireIcons && a.WardrobeRecipes.ContainsKey("Helmet"))
            {
                var hat = (UMAWardrobeRecipe)a.WardrobeRecipes["Helmet"];
                string hatSlot = hat.PackedLoad().slotsV3.Single().id;
                string[] OtherItems() => a.WardrobeRecipes.Where(r => r.Key != "Helmet")
                    .Select(r => r.Value.name).OrderBy(n => n).ToArray();
                var original = OtherItems();
                foreach (bool wear in new[] { false, true })
                {
                    if (wear) a.SetSlot(hat);
                    else a.ClearSlot("Helmet");
                    a.BuildCharacter(true);
                    await Task.Delay(180);
                    await Wait.Until(() => !a.UpdatePending() && a.umaData.umaRecipe.slotDataList.Any(s => s != null && s.slotName == hatSlot) == wear);
                    if (!wear && a.WardrobeRecipes.TryGetValue("Hair", out var style) &&
                        a.VertexOverrides.ContainsKey(style.name.Replace("_Wardrobe", "")))
                        throw new Exception("Hair still compressed after removing " + hat.name);
                    if (!OtherItems().SequenceEqual(original))
                        throw new Exception("Outfit changed when toggling " + hat.name);
                }
            }
            results.Add(name);
            File.WriteAllLines(dir + "verified.txt", results);
        }
}
finally { Object.Destroy(camgo); lib.value = savedLib; clip.value = savedClip; load.Invoke(c, new object[] { saved }); }
var expected = collection == "Ports" ? (22, 32) : (27, 41);
if ((results.Count, checkedRecipes.Count) != expected) throw new Exception("Incomplete coverage");
return "Verified " + checkedRecipes.Count + " wardrobe recipes across " + results.Count + " fittings.";
