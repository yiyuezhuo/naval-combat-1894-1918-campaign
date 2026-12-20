// Run with Unity CLI script eval in Play Mode in Index Based Character Creator.
// Start in a fresh session to observe cold "Wardrobe.MapHosiery" samples in the Profiler.
// "Wardrobe.FootwearCoverage" includes projection. Rebuilds below time the full DCA update.
// The active avatar definition and the coverage switch are restored afterwards.
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using SW = System.Diagnostics.Stopwatch;

var creator = Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var field = creator.GetType().GetField("avatar", flags);
var ready = creator.GetType().GetField("ready", flags);
var load = creator.GetType().GetMethod("LoadDefinition", flags);
DynamicCharacterAvatar Current() => (DynamicCharacterAvatar)field.GetValue(creator);
var original = Current().GetAvatarDefinition(true, true);
var enabled = FootwearCoverage.Enabled;
var log = new List<string>();
const string boot = "BrownLacedCuffBoots_Wardrobe";
const string pump = "BlackSchoolStrapShoes_Wardrobe";
const string stocking = "IvoryThighHighStockings";

async Task<DynamicCharacterAvatar> Load(string shoe, string sock, string race = "Anime Female")
{
    var names = new[] { "ROCStudentOutfit_Wardrobe", shoe, sock + "_Wardrobe" }.Where(n => n != null).ToArray();
    var def = new AvatarDefinition { RaceName = race, Wardrobe = names };
    load.Invoke(creator, new object[] { def });
    var avatar = Current();
    await Wait.Until(() => (bool)ready.GetValue(creator) && !avatar.UpdatePending() &&
        avatar.GetComponent<Animator>() && avatar.GetComponent<Animator>().isInitialized);
    if (names.Skip(1).Any(n => !avatar.WardrobeRecipes.Values.Any(r => r.name == n)))
        throw new Exception("Missing wardrobe item for " + shoe + " / " + sock);
    return avatar;
}

SlotData Sock(DynamicCharacterAvatar avatar, string name) =>
    avatar.umaData.umaRecipe.slotDataList.Single(s => s?.slotName == name);
int Hidden(SlotData slot) => slot.meshHideMask?.Sum(v => v.Cast<bool>().Count(x => x)) ?? 0;

async Task Check(string shoe, string sock, bool projected, bool authored = false, string race = "Anime Female")
{
    FootwearCoverage.Enabled = true;
    var avatar = await Load(shoe, sock, race);
    var recipe = avatar.umaData.umaRecipe;
    var slot = Sock(avatar, sock);
    int actual = Hidden(slot);
    FootwearCoverage.Enabled = false;
    recipe.UpdateMeshHideMasks(0);
    int baseline = Hidden(slot);
    if ((baseline > 0) != authored || (projected ? actual <= baseline : actual != baseline))
        throw new Exception($"Unexpected coverage for {shoe} / {sock}: {baseline} -> {actual}");
    FootwearCoverage.Enabled = true;
    if (projected)
    {
        recipe.UpdateMeshHideMasks(1);
        int count = slot.asset.meshData.submeshes[0].GetTriangleCount(1) / 3;
        if (slot.meshHideMask?[0].Length != count || Hidden(slot) == 0)
            throw new Exception("Invalid LOD mask for " + sock);
    }
    recipe.UpdateMeshHideMasks(0);
    if (Hidden(slot) != actual) throw new Exception("Mask changed after refresh");
    log.Add($"{race} / {shoe} / {sock}: {baseline} -> {actual}");
}

async Task Rebuilds()
{
    var avatar = await Load(boot, stocking);
    var boots = avatar.WardrobeRecipes["Feet"];
    var pumps = UMAAssetIndexer.Instance.GetAsset<UMAWardrobeRecipe>(pump);
    var times = new[] { new List<double>(), new List<double>() };
    var watch = new SW();
    double elapsed = -1;
    void Updated(UMAData _) => elapsed = watch.Elapsed.TotalMilliseconds;

    avatar.umaData.OnCharacterUpdated += Updated;
    try
    {
        // Alternate shoes every time. Both modes see each shoe twice per block.
        for (int i = 0; i < 72; i++)
        {
            bool on = i % 8 < 2 || i % 8 >= 6;
            var item = i % 2 == 0 ? pumps : boots;
            FootwearCoverage.Enabled = on;
            avatar.SetSlot(item);
            elapsed = -1;
            watch.Restart();
            avatar.BuildCharacter(true);
            await Wait.Until(() => elapsed >= 0 && !avatar.UpdatePending());
            var slots = avatar.umaData.umaRecipe.slotDataList;
            if ((Hidden(Sock(avatar, stocking)) > 0) != on ||
                !slots.Any(s => s?.slotName == item.name.Replace("_Wardrobe", "")))
                throw new Exception("Unexpected wardrobe after rebuild " + i);
            if (i >= 8) times[on ? 1 : 0].Add(elapsed);
            await Task.Yield();
        }
    }
    finally { avatar.umaData.OnCharacterUpdated -= Updated; }

    for (int i = 0; i < times.Length; i++)
    {
        var t = times[i];
        t.Sort();
        log.Add($"Enabled={i == 1}, n={t.Count}, median={(t[15] + t[16]) / 2:F2} ms, p95={t[30]:F2} ms");
    }
}

try
{
    await Check(boot, stocking, true);
    await Check(boot, stocking, true, race: "Human Female 3.0");
    await Check(pump, stocking, true);
    await Check("JapaneseSailorShoes_Wardrobe", "WhiteSchoolKneeSocks", false, authored: true);
    await Check("F_ChallengerBoots_Recipe", stocking, false);
    await Check(null, stocking, false);
    await Rebuilds();
    return log;
}
finally
{
    FootwearCoverage.Enabled = enabled;
    load.Invoke(creator, new object[] { original });
}
