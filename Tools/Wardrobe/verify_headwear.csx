// Run with Unity CLI script eval in the unpaused Index Based Character Creator.
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;

var creator = Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var field = creator.GetType().GetField("avatar", flags);
var ready = creator.GetType().GetField("ready", flags);
var load = creator.GetType().GetMethod("LoadDefinition", flags);
DynamicCharacterAvatar Current() => (DynamicCharacterAvatar)field.GetValue(creator);
var original = Current().GetAvatarDefinition(true, true);

async Task<DynamicCharacterAvatar> Preview(AvatarDefinition definition)
{
    load.Invoke(creator, new object[] { definition });
    var avatar = Current();
    await Wait.Until(() => (bool)ready.GetValue(creator) && !avatar.UpdatePending(), timeoutMs: 8000);
    return avatar;
}

async Task Rebuild(DynamicCharacterAvatar avatar)
{
    bool done = false;
    void Updated(UMAData _) => done = true;
    avatar.CharacterUpdated.AddListener(Updated);
    try
    {
        avatar.BuildCharacter(true);
        await Wait.Until(() => done && !avatar.UpdatePending(), timeoutMs: 8000);
    }
    finally { avatar.CharacterUpdated.RemoveListener(Updated); }
}

try
{
    const string slot = "Hair_MessyPomp_slot";
    var male = await Preview(new AvatarDefinition {
        RaceName = "Human Male 3.0",
        Wardrobe = new[] { "Hair_MessyPomp_Recipe", "JapaneseInfantryHeadgearMale_Recipe" }
    });
    var hat = male.WardrobeRecipes["Helmet"];
    var hair = male.WardrobeRecipes["Hair"];
    var source = male.umaRecipe.GetSlot(slot).asset.meshData.vertices;
    var copy = source.ToArray();
    var fitted = male.VertexOverrides[slot].ToArray();
    var cap = male.umaRecipe.GetSlot("PeriodInfantryKepiMale").asset.meshData.vertices;
    // Check the flat top and the elliptical band above the lower rim of this kepi.
    float roof = cap.Max(p => p.z);
    bool Outside(Vector3 p) => p.z >= roof || (p.z >= 1.90f &&
        new Vector2(p.x / .111f, (p.y - .024f) / .130f).sqrMagnitude >= 1);
    if (!source.Any(Outside) || fitted.Any(Outside))
        throw new Exception("Expected only untucked hair to extend outside the kepi");
    if (!source.Where(p => p.z < 1.84f).SequenceEqual(fitted.Where(p => p.z < 1.84f)))
        throw new Exception("Lower hair changed");

    male.ClearSlot("Helmet");
    await Rebuild(male);
    if (male.VertexOverrides.ContainsKey(slot)) throw new Exception("Stale fit after removing the cap");
    male.SetSlot(hat);
    await Rebuild(male);
    if (!fitted.SequenceEqual(male.VertexOverrides[slot])) throw new Exception("Fit changed on re-equip");
    male.ClearSlot("Hair");
    await Rebuild(male);
    if (male.VertexOverrides.ContainsKey(slot)) throw new Exception("Stale fit after removing hair");
    male.SetSlot(hair);
    await Rebuild(male);
    if (!source.SequenceEqual(copy) || !fitted.SequenceEqual(male.VertexOverrides[slot]))
        throw new Exception("Hair changed after repeated builds");

    foreach (var (style, accessory) in new[] {
        ("LicyHair", "ScarletTwinRibbons"), ("MeijiMarshalPonytail", "MeijiMarshalTiltCap")
    })
    {
        var anime = await Preview(new AvatarDefinition {
            RaceName = "Anime Female",
            Wardrobe = new[] { style + "_Wardrobe", accessory + "_Wardrobe" }
        });
        if (anime.umaRecipe.GetSlot(style) == null || anime.umaRecipe.GetSlot(accessory) == null ||
            anime.VertexOverrides.ContainsKey(style))
            throw new Exception("Expected the original hairstyle with " + accessory);
    }
}
finally { await Preview(original); }
return "Passed kepi clearance, lower hair, removal, re-equip, open ribbons and tilted cap";
