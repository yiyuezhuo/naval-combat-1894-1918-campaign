using UnityEngine;
using UnityEditor;
using UMA;
using UMA.CharacterSystem;
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
public static class ImportedFootwearBatch {
 [Serializable] public class Shape { public float zMin,zMax; }
 static T Get<T>(string p,Func<T> factory) where T:UnityEngine.Object {var o=AssetDatabase.LoadAssetAtPath<T>(p);if(o==null){o=factory();AssetDatabase.CreateAsset(o,p);}return o;}
 static (string id, string display) NamesFor(string source, string kind) =>
     WardrobeRecipeNames.ForImport(source + "_Original" + kind + "Wardrobe", source.Replace('_', ' ') + " " + kind);

 public static UMAWardrobeRecipe Load(string source, string kind) =>
     AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>($"Assets/ImportedWardrobe/{source}/{NamesFor(source, kind).id}.asset");

 public static string Import(){
  if(EditorApplication.isPlayingOrWillChangePlaymode)
   throw new System.InvalidOperationException("Import wardrobe assets in Edit mode; preview sessions must never save scenes.");
  var previewGui=UnityEngine.Object.FindAnyObjectByType<NewUMAGUI>();
  if(previewGui!=null && (!previewGui.enabled || !previewGui.GetComponentInParent<Canvas>().enabled || (Camera.main!=null && Camera.main.orthographic)))
   throw new System.InvalidOperationException("Creator is in screenshot-preview state. Restore GUI, Canvas and perspective camera before importing/saving.");
  AssetDatabase.Refresh();var race=UMAAssetIndexer.Instance.GetAsset<RaceData>("Human Female 3.0");if(!race.wardrobeSlots.Contains("Socks")){Undo.RecordObject(race,"Add socks wardrobe slot");race.wardrobeSlots.Add("Socks");EditorUtility.SetDirty(race);}var results=new List<string>();var gui=UnityEngine.Object.FindAnyObjectByType<NewUMAGUI>();if(gui!=null)Undo.RecordObject(gui,"Add original footwear");
  foreach(var n in ImportedWardrobeBatch.Names)foreach(var kind in new[]{"Shoes","Stockings"}){
   var source=".artifacts/wardrobe/WardrobeBatch/"+n+"/"+kind+"-weighted.json";if(!File.Exists(source))continue;var p="Assets/ImportedWardrobe/"+n;var d=JsonUtility.FromJson<UMAMeshData>(File.ReadAllText(source));var shape=JsonUtility.FromJson<Shape>(File.ReadAllText(".artifacts/wardrobe/WardrobeBatch/"+n+"/"+kind+"-fitted.json"));
   var mesh=new Mesh();mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.vertices=d.vertices;mesh.uv=d.uv;mesh.triangles=d.submeshes[0].GetTriangles(0).ToArray();mesh.RecalculateNormals();
   var normals=mesh.normals;var sums=new Dictionary<Vector3Int,Vector3>();for(int i=0;i<d.vertexCount;i++){var key=Vector3Int.RoundToInt(d.vertices[i]*100000);if(!sums.ContainsKey(key))sums[key]=Vector3.zero;sums[key]+=normals[i];}for(int i=0;i<d.vertexCount;i++)normals[i]=sums[Vector3Int.RoundToInt(d.vertices[i]*100000)].normalized;mesh.normals=normals;mesh.RecalculateTangents();d.normals=normals;d.tangents=mesh.tangents;UnityEngine.Object.DestroyImmediate(mesh);
   var names = NamesFor(n, kind);
   string part = WardrobeRecipeNames.PartFromRecipe(names.id);
   string slotPath = p + "/" + part + "_slot.asset";
   var slot = Get<SlotDataAsset>(slotPath, ImportedWardrobeBatch.CreateSlot);
   slot.meshData = d;
   slot.PrepareForAssetPath(slotPath, part);
   d.PrepareBuildData();
   EditorUtility.SetDirty(slot);
   UMAAssetIndexer.Instance.EvilAddAsset(typeof(SlotDataAsset),slot);
   var overlay = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(p + "/" + ImportedWardrobeBatch.AtlasId(n) + "_overlay.asset");
   var recipe = Get<UMAWardrobeRecipe>(p + "/" + names.id + ".asset", () => ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
   recipe.DisplayValue = names.display;
   recipe.recipeType="Wardrobe";recipe.wardrobeSlot=kind=="Shoes"?"Feet":"Socks";recipe.compatibleRaces=new List<string>{"Human Female 3.0"};recipe.UserField="Original GLB footwear extraction; source UV and atlas preserved. Stockings occupy the independent Socks slot.";var sd=new SlotData(slot);sd.AddOverlay(new OverlayData(overlay));recipe.Save(new UMAData.UMARecipe{slotDataList=new[]{sd}});recipe.MeshHideAssets=new List<MeshHideAsset>();
   foreach(var bp in AssetDatabase.FindAssets("UMA30_Body_UDIM t:SlotDataAsset").Select(AssetDatabase.GUIDToAssetPath)){
    var body=AssetDatabase.LoadAssetAtPath<SlotDataAsset>(bp);if(body==null||!body.name.StartsWith("UMA30_Body_UDIM100"))continue;var hide=Get<MeshHideAsset>(p+"/"+part+"Hide_"+body.name+".asset",()=>ScriptableObject.CreateInstance<MeshHideAsset>());hide.asset=body;hide.Initialize();var md=body.meshData;
    for(int sm=0;sm<md.subMeshCount;sm++){var tris=md.submeshes[sm].GetTriangles(0).ToArray();for(int i=0;i<tris.Length;i+=3){bool inside=true;for(int j=0;j<3;j++){var v=md.vertices[tris[i+j]];inside &= v.z<shape.zMax-.004f&&(kind=="Shoes"||v.z>shape.zMin+.004f);}hide.triangleFlags[sm][i/3]=inside;}}
    hide.UpdateEditorHashAndUVMaskFromFlags(body);EditorUtility.SetDirty(hide);recipe.MeshHideAssets.Add(hide);
   }
   string ip=p+"/"+part+"Preview.png";
   // These shoes have dedicated renders of the cleaned mesh. The fitting previews still join the feet.
   bool dedicatedPreview = kind == "Shoes" && (n == "town_bride" || n == "Jiang_Chengxue2");
   if (!dedicatedPreview) File.Copy(".artifacts/wardrobe/WardrobeBatch/"+n+"/"+kind+"-preview.png",ip,true);
   WardrobeThumbnailUtility.Configure(ip);recipe.wardrobeRecipeThumbs=new List<WardrobeRecipeThumb>{new WardrobeRecipeThumb("Human Female 3.0",AssetDatabase.LoadAssetAtPath<Sprite>(ip))};EditorUtility.SetDirty(recipe);UMAAssetIndexer.Instance.EvilAddAsset(typeof(UMAWardrobeRecipe),recipe);if(gui!=null&&!gui.LegsItems.Contains(recipe))gui.LegsItems.Add(recipe);results.Add(n+" "+kind+": "+d.vertexCount);
  }
  UMAAssetIndexer.Instance.ForceSave();AssetDatabase.SaveAssets();if(gui!=null){EditorUtility.SetDirty(gui);PrefabUtility.RecordPrefabInstancePropertyModifications(gui);UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gui.gameObject.scene);UnityEditor.SceneManagement.EditorSceneManager.SaveScene(gui.gameObject.scene);}return string.Join("\n",results);
 }
}
