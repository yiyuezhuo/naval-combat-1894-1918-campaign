using UnityEngine;
using UnityEditor;
using UMA;
using UMA.CharacterSystem;
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
public static class Bride4Importer {
 static string PartId(string source) => source == "Stockings"
     ? WardrobeRecipeNames.PartId("Bride4_" + source + "_Original") : source;
 static string RecipeFile(string source) => PartId(source) + "_Wardrobe.asset";
 public static readonly string[] Names={"Dress","Hair","Stockings"};
 static T Get<T>(string path,Func<T> create) where T:UnityEngine.Object {var obj=AssetDatabase.LoadAssetAtPath<T>(path);if(obj==null){obj=create();AssetDatabase.CreateAsset(obj,path);}return obj;}
 public static string Import(){
  if(EditorApplication.isPlayingOrWillChangePlaymode)
   throw new System.InvalidOperationException("Import wardrobe assets in Edit mode; preview sessions must never save scenes.");
  var previewGui=UnityEngine.Object.FindAnyObjectByType<NewUMAGUI>();
  if(previewGui!=null && (!previewGui.enabled || !previewGui.GetComponentInParent<Canvas>().enabled || (Camera.main!=null && Camera.main.orthographic)))
   throw new System.InvalidOperationException("Creator is in screenshot-preview state. Restore GUI, Canvas and perspective camera before importing/saving.");
  AssetDatabase.Refresh();var summary=new List<string>();
  foreach(var n in Names){
   if(n=="Hair"){AnimeFemaleImporter.ImportBrideHair();summary.Add("Hair: Anime Female");continue;}
   string p="Assets/ImportedWardrobe/Bride4";var d=JsonUtility.FromJson<UMAMeshData>(File.ReadAllText(".artifacts/wardrobe/WardrobeBatch/Bride4/"+n+"-weighted.json"));
   var mesh=new Mesh();mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.vertices=d.vertices;mesh.uv=d.uv;mesh.triangles=d.submeshes[0].GetTriangles(0).ToArray();mesh.RecalculateNormals();var normals=mesh.normals;var positions=mesh.vertices;foreach(var group in Enumerable.Range(0,positions.Length).GroupBy(i=>new Vector3Int(Mathf.RoundToInt(positions[i].x*100000),Mathf.RoundToInt(positions[i].y*100000),Mathf.RoundToInt(positions[i].z*100000)))){var sum=Vector3.zero;foreach(int i in group)sum+=normals[i];sum.Normalize();foreach(int i in group)normals[i]=sum;}mesh.normals=normals;mesh.RecalculateTangents();d.normals=mesh.normals;d.tangents=mesh.tangents;UnityEngine.Object.DestroyImmediate(mesh);
   string part = PartId(n);
   bool stockings = n == "Stockings";
   string slotPath = p + "/" + part + "_slot.asset";
   var slot = Get<SlotDataAsset>(slotPath, ImportedWardrobeBatch.CreateSlot);
   slot.meshData = d;
   slot.PrepareForAssetPath(slotPath, stockings ? part : "Bride4_" + n + "_OriginalClothing");
   var rendererAsset=Get<UMARendererAsset>(p+"/"+part+"Renderer.asset",()=>ScriptableObject.CreateInstance<UMARendererAsset>());
   var rendererSettings=new SerializedObject(rendererAsset);rendererSettings.FindProperty("_RendererName").stringValue=stockings ? part : "Bride4"+n;rendererSettings.FindProperty("_UpdateWhenOffscreen").boolValue=true;rendererSettings.ApplyModifiedProperties();
   slot.RendererAsset=rendererAsset;
   slot.CharacterCompleted=new UMADataEvent();
   RoseDressImporter.BindFrontPanel(slot);
   d.PrepareBuildData();EditorUtility.SetDirty(slot);
   var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(p+"/BaseColor.png");var mat=Get<Material>(p+"/"+part+".mat",()=>new Material(Shader.Find("Universal Render Pipeline/Lit")));mat.name=stockings ? part : n+"_Original";mat.SetTexture("_BaseMap",tex);mat.SetFloat("_Smoothness",.18f);mat.SetFloat("_Cull",n=="Hair"?0:2);EditorUtility.SetDirty(mat);
   var um=Get<UMAMaterial>(p+"/"+part+(stockings ? "Material.asset" : "_UMAMaterial.asset"),()=>ScriptableObject.CreateInstance<UMAMaterial>());um.name=stockings ? part+"Material" : "Bride4_"+n+"_UMAMaterial";um.material=mat;um.materialType=UMAMaterial.MaterialType.UseExistingMaterial;um.channels=Array.Empty<UMAMaterial.MaterialChannel>();EditorUtility.SetDirty(um);
   var overlay=Get<OverlayDataAsset>(p+"/"+part+"_overlay.asset",()=>ScriptableObject.CreateInstance<OverlayDataAsset>());overlay.name=stockings ? part+"_overlay" : "Bride4_"+n+"_OriginalOverlay";overlay.material=um;EditorUtility.SetDirty(overlay);
   foreach(var obj in new UnityEngine.Object[]{slot,overlay,um})UMAAssetIndexer.Instance.EvilAddAsset(obj.GetType(),obj);
   var recipe = Get<UMAWardrobeRecipe>(p + "/" + RecipeFile(n), () => ScriptableObject.CreateInstance<UMAWardrobeRecipe>());
   (recipe.name, recipe.DisplayValue) = WardrobeRecipeNames.ForImport("Bride4_" + n + "_OriginalWardrobe", "Bride 4 " + n);
   recipe.recipeType="Wardrobe";recipe.wardrobeSlot=n=="Dress"?"Chest":n=="Hair"?"Hair":"Socks";recipe.compatibleRaces=new List<string>{"Human Female 3.0"};
   recipe.suppressWardrobeSlots = n == "Dress" ? new List<string> { "Legs" } : new List<string>();
   recipe.UserField="Bride4 independent original part fitted in Blender to UMA3. Left character reference only. Original texture and openings retained.";
   var sd=new SlotData(slot);sd.AddOverlay(new OverlayData(overlay));recipe.Save(new UMAData.UMARecipe{slotDataList=new[]{sd}});
   recipe.MeshHideAssets=new List<MeshHideAsset>();
   if(n=="Dress") foreach(var bodyPath in AssetDatabase.FindAssets("UMA30_Body_UDIM t:SlotDataAsset").Select(AssetDatabase.GUIDToAssetPath)){
    var body=AssetDatabase.LoadAssetAtPath<SlotDataAsset>(bodyPath);if(body==null||body.meshData==null||!body.name.StartsWith("UMA30_Body_UDIM100"))continue;
    var hide=Get<MeshHideAsset>(p+"/Hide_"+body.name+".asset",()=>ScriptableObject.CreateInstance<MeshHideAsset>());hide.asset=body;hide.Initialize();var md=body.meshData;bool sleeves=n!="town_bride"&&n!="Type97";
    // This recipe is a composable dress, not a complete outfit. Keep the lower body intact.
    for(int sm=0;sm<md.subMeshCount;sm++) {
     var tris=md.submeshes[sm].GetTriangles(0).ToArray();
     for(int i=0;i<tris.Length;i+=3) {
      bool covered=true;
      for(int j=0;j<3;j++) {
       var v=md.vertices[tris[i+j]];
       bool torso=Mathf.Abs(v.x)<.20f && v.z>1.22f && v.z<1.46f;
       bool arms=sleeves && Mathf.Abs(v.x)>.205f && Mathf.Abs(v.x)<.57f && v.z>1.22f && v.z<1.46f;
       covered &= torso;
      }
      hide.triangleFlags[sm][i/3]=covered;
     }
    }
    hide.UpdateEditorHashAndUVMaskFromFlags(body);EditorUtility.SetDirty(hide);recipe.MeshHideAssets.Add(hide);
   }
   var iconPath=p+"/"+part+"Preview.png";if(!File.Exists(iconPath))throw new FileNotFoundException("Missing authored thumbnail",iconPath);WardrobeThumbnailUtility.Configure(iconPath);recipe.wardrobeRecipeThumbs=new List<WardrobeRecipeThumb>{new WardrobeRecipeThumb("Human Female 3.0",AssetDatabase.LoadAssetAtPath<Sprite>(iconPath))};EditorUtility.SetDirty(recipe);UMAAssetIndexer.Instance.EvilAddAsset(recipe.GetType(),recipe);summary.Add(n+": "+d.vertexCount+" vertices");
  }
  UMAAssetIndexer.Instance.ForceSave();AssetDatabase.SaveAssets();var gui=UnityEngine.Object.FindAnyObjectByType<NewUMAGUI>();if(gui!=null){Undo.RecordObject(gui,"Add original GLB wardrobe");foreach(var n in Names){var r=AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/ImportedWardrobe/Bride4/"+RecipeFile(n));var list=n=="Dress"?gui.BodyItems:n=="Hair"?gui.HairItems:gui.LegsItems;if(!list.Contains(r))list.Add(r);}EditorUtility.SetDirty(gui);PrefabUtility.RecordPrefabInstancePropertyModifications(gui);UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gui.gameObject.scene);UnityEditor.SceneManagement.EditorSceneManager.SaveScene(gui.gameObject.scene);}
  return string.Join("\n",summary);
 }
}





