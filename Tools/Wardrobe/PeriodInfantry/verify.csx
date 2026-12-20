using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.UIElements;
using Newtonsoft.Json.Linq;
var collection="PeriodInfantry";
var early=collection=="EarlyInfantry";
var dir="AgentPreview/"+collection+"/captures/";
Directory.CreateDirectory(dir);
var flags=BindingFlags.NonPublic|BindingFlags.Instance;
var c=Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
var root=c.GetComponent<UIDocument>().rootVisualElement;
void Click(Button b)=>typeof(Clickable).GetMethod("Invoke",flags).Invoke(b.clickable,new object[]{null});
var load=c.GetType().GetMethod("LoadDefinition",flags);
var field=c.GetType().GetField("avatar",flags);
var styles=JArray.Parse(File.ReadAllText("Tools/Wardrobe/"+collection+"/styles.json"));
var camgo=new GameObject("Infantry fitting camera");var cam=camgo.AddComponent<Camera>();
cam.enabled=false;cam.orthographic=true;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.32f,.36f,.40f);
void Shot(string name,DynamicCharacterAvatar a,Vector3 target,float size,int width,int height,float angle){
 cam.aspect=(float)width/height;cam.orthographicSize=size;
 cam.transform.position=target+Quaternion.Euler(0,angle,0)*a.transform.forward*4;cam.transform.LookAt(target);
 var old=RenderTexture.active;var rt=RenderTexture.GetTemporary(width,height,24);var tex=new Texture2D(width,height,TextureFormat.RGB24,false);
 try{cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,width,height),0,0);tex.Apply();File.WriteAllBytes(dir+name+".png",tex.EncodeToPNG());}
 finally{cam.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.Destroy(tex);}
}
var idx=UMAAssetIndexer.Instance;
var passed=new System.Collections.Generic.List<string>();
try{
foreach(string race in new[]{"Human Male 3.0","Human Female 3.0","Anime Female"})
foreach(var row in styles){
 string key=(string)row[0],label=(string)row[1];bool male=race=="Human Male 3.0";string sex=male?"Male":"Female";
 var ids=new[]{"Tunic","Trousers","Headgear"}.Select(p=>key+"Infantry"+p+sex+"_Recipe").ToArray();
 if(male){Click(root.Q("tabs").Children().OfType<Button>().Single(b=>b.text=="Presets"));Click(root.Query<Button>().ToList().Single(b=>b.tooltip==label));}
 else{
 var baseDef=race=="Anime Female"?UnityEditor.AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/AnimeFemale/Shiona.asset").Definition:new AvatarDefinition{RaceName=race};
 baseDef.Wardrobe=(baseDef.Wardrobe??Array.Empty<string>()).Where(k=>{var r=idx.GetRecipe(k,false);return r!=null&&new[]{"Head","Face","Hair","Eyebrows","Eyes"}.Contains(r.wardrobeSlot);})
 .Concat(ids).Concat(new[]{key=="EarlyHuai"?"EarlyHuaiInfantryShoesFemale_Recipe":"PeriodInfantryBootsFemale_Recipe"}).ToArray();
 load.Invoke(c,new object[]{baseDef});
 }
 await Task.Delay(450);
 var a=(DynamicCharacterAvatar)field.GetValue(c);
 await Wait.Until(()=>a.umaData!=null&&!a.UpdatePending()&&a.GetComponent<Animator>()&&a.GetComponent<Animator>().isInitialized&&a.activeRace.name==race&&ids.All(id=>a.WardrobeRecipes.Values.Any(r=>r.name==id)));
 if(a.umaData.umaRecipe.slotDataList.Count(s=>s!=null&&(s.slotName.StartsWith("PeriodInfantry")||s.slotName.StartsWith(collection))&&s.GetOverlay(0)?.asset.name==key+"FieldCloth_Overlay")!=3)throw new Exception("Missing fitted geometry: "+key+" "+race);
 var hat=a.umaData.umaRecipe.slotDataList.Single(s=>s!=null&&s.slotName.EndsWith("Infantry"+(string)row[2]+sex));
 if(!a.umaData.umaRecipe.slotDataList.Any(s=>s?.slotName=="PeriodInfantryBoots"+sex&&s.GetOverlay(0)?.asset.name==(key=="EarlyHuai"?"HuaiShoeCloth_Overlay":"InfantryBootLeather_Overlay")))throw new Exception("Missing boots "+race+key);
 if(a.umaData.VertexOverrides.ContainsKey(hat.slotName)!=(race=="Anime Female"))throw new Exception("Unexpected cap fit "+race+key);
 root.Q<DropdownField>("animationLibrary").value="Library 1";
 var clip=root.Q<DropdownField>("animationClip");clip.value="A_TPose";await Task.Delay(390);
 var anim=a.GetComponent<Animator>();var p=a.transform.position;var h=anim.GetBoneTransform(HumanBodyBones.Head).position;
 anim.speed=0;anim.Update(0);anim.enabled=false;
 foreach(bool left in new[]{true,false}){
   var arm=anim.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
   var elbow=anim.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
   var hand=anim.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
   var axis=(Vector3.down+.16f*Mathf.Sign(Vector3.Dot(hand.position-a.transform.position,a.transform.right))*a.transform.right).normalized;
   arm.rotation=Quaternion.FromToRotation(elbow.position-arm.position,axis)*arm.rotation;
   elbow.rotation=Quaternion.FromToRotation(hand.position-elbow.position,axis)*elbow.rotation;
 }
 await Task.Delay(110);
 string suffix=male?"M":race=="Anime Female"?"A":"F";
 Shot(key+suffix+"-Front",a,p+Vector3.up*(early ? 1.08f : 1.04f),early ? 1.20f : 1.14f,432,816,7);
 if(key=="German"||key=="EarlyHuai") Shot(suffix+"-Boots",a,p+Vector3.up*.126f,.245f,256,256,-35);
 if(male){
 bool tall=early && new[]{"EarlyPrussia","EarlyBritain","EarlyOverseas"}.Contains(key);
 Shot(key+"-Portrait",a,h+Vector3.up*(tall ? .026f:-.034f),tall ? .443f:.388f,512,512,6);
 Shot(key+"-Headgear",a,h+Vector3.up*(tall ? .18f:.13f),tall ? .265f:.205f,256,256,12);
 Shot(key+"-Tunic",a,p+Vector3.up*1.44f,.43f,256,256,12);
 Shot(key+"-Trousers",a,p+Vector3.up*.60f,.62f,256,256,12);
 Shot(key+"-Back",a,h-Vector3.up*.10f,.48f,300,360,166);}
 anim.enabled=true;anim.speed=1;
 clip.value="Walk_Formal_Loop";await Task.Delay(330);
 if(!anim.GetCurrentAnimatorClipInfo(0).Any(i=>i.clip.name.Contains("Walk")))throw new Exception("No walk on "+key);
 Shot(key+suffix+"-Moving",a,p+Vector3.up*.99f,1.08f,300,500,53);
 passed.Add(key+" / "+race);File.WriteAllLines(dir+"verified.txt",passed);
}
}finally{Object.Destroy(camgo);}
return "Verified assembled meshes, overlays and cap fitting for "+passed.Count+" combinations";
