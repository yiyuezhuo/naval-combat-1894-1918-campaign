using UMA;
using System.IO;

var race = UMAAssetIndexer.Instance.GetRace("Human Male 3.0");
var recipe = new UMAData.UMARecipe();
race.baseRaceRecipe.Load(recipe, race);
var head = recipe.slotDataList.Single(s =>
    s?.slotName == "UMA30_Body_UDIM1001_baked_Human Male 3.0").asset;
Directory.CreateDirectory(".artifacts/scheer");
File.WriteAllText(".artifacts/scheer/male-head.json", JsonUtility.ToJson(head.meshData));
return new { head.meshData.vertexCount, head.sourceSlot };
