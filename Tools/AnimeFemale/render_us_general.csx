// Run in the Creator's Play Mode with Library 1 / Idle_Loop and the Studio background.
// Write candidates for visual review. Copy only the approved thumbnails into Assets in Edit Mode.
using System.Reflection;
using System.Threading.Tasks;
using UMA;
using UMA.CharacterSystem;
using IndexedCharacters;
using UnityEngine.UIElements;

var creator = Object.FindAnyObjectByType<IndexCharacterCreator>();
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
var root = creator.GetComponent<UIDocument>().rootVisualElement;
var field = creator.GetType().GetField("avatar", flags);
var avatar = (DynamicCharacterAvatar)field.GetValue(creator);
var controls = root.Q<ScrollView>("controls");
if (root.Q<DropdownField>("animationClip").value != "Idle_Loop")
    throw new Exception("Select Idle_Loop first.");
void Click(Button b) => typeof(Clickable).GetMethod("Invoke", flags).Invoke(b.clickable, new object[] { null });
void Angle(float angle) => creator.GetType().GetField("angle", flags).SetValue(creator, angle);
async Task Frames(int n)
{
    int f = Time.frameCount;
    await Wait.Until(() => Time.frameCount >= f + n, timeoutMs: 6000);
}
async Task Preset(string label)
{
    Click(root.Q("tabs").Children().OfType<Button>().Single(b => b.name == "Presets"));
    Click(controls.Query<Button>().ToList().Single(b => b.tooltip == label));
    avatar = (DynamicCharacterAvatar)field.GetValue(creator);
    await Task.Delay(480);
    await Frames(4);
    await Wait.Until(() => avatar.umaData != null && !avatar.UpdatePending() &&
        root.Q("inspector").enabledInHierarchy, timeoutMs: 8000);
    await Frames(2);
}
var cam=Camera.allCameras.Single(c=>c.name=="Portrait camera");
var saved=avatar.GetAvatarDefinition(true, true);
var savedAngle=(float)creator.GetType().GetField("angle",flags).GetValue(creator);
string output="AgentPreview/PershingDesign/";
System.IO.Directory.CreateDirectory(output);

void Render(string title,int width,Vector3 center,float size,Quaternion orientation,bool isolate){
    var prev=cam.targetTexture;
    var rect=cam.rect;
    var old=RenderTexture.active;
    var rt=RenderTexture.GetTemporary(width*4,width*4,24,RenderTextureFormat.ARGB32);
    var result=RenderTexture.GetTemporary(width,width,0,RenderTextureFormat.ARGB32);
    var tex=new Texture2D(width,width,TextureFormat.RGB24,false);
    var rot=cam.transform.rotation;
    var pos=cam.transform.position;
    float orig=cam.orthographicSize;
    int mask=cam.cullingMask;
    var clear=cam.clearFlags;
    var color=cam.backgroundColor;
    try {
        cam.targetTexture=rt;
        cam.rect=new Rect(0,0,1,1);
        cam.orthographicSize=size;
        if(isolate) cam.cullingMask=1<<30;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color(.32f,.36f,.40f);
        cam.transform.SetPositionAndRotation(center-6*(orientation*Vector3.forward),orientation);
        cam.Render();
        rt.filterMode=FilterMode.Bilinear;
        Graphics.Blit(rt,result);
        RenderTexture.active=result;
        tex.ReadPixels(new Rect(0,0,width,width),0,0);
        tex.Apply();
        System.IO.File.WriteAllBytes(output+title+".png",tex.EncodeToPNG());
    } finally {
        cam.targetTexture=prev;
        cam.rect=rect;
        cam.orthographicSize=orig;
        cam.cullingMask=mask;
        cam.clearFlags=clear;
        cam.backgroundColor=color;
        cam.transform.SetPositionAndRotation(pos,rot);
        RenderTexture.active=old;
        RenderTexture.ReleaseTemporary(rt);
        RenderTexture.ReleaseTemporary(result);
        Object.DestroyImmediate(tex);
    }
}
void Item(string id,SlotData slot,string category){
    var go=new GameObject("Wardrobe preview",typeof(MeshFilter),typeof(MeshRenderer));
    var mesh=new Mesh();
    try {
        go.layer=30;
        var data=slot.asset.meshData;
        Vector3 Local(Vector3 v)=>new Vector3(v.x,v.z,-v.y);
        var vertices=data.vertices.Select(Local).ToArray();
        if (category == "Hands"){
            // Show the gloves together instead of a pair of tiny marks at arm's length.
            for(int k=0;k<vertices.Length;k++){
                float s=Mathf.Sign(vertices[k].x);
                vertices[k]=Quaternion.Euler(0,0, -s*35)*(vertices[k]-new Vector3(s*.568f,1.23f,0))+new Vector3(s*.102f,0,0);
            }
        }
        mesh.vertices=vertices;
        mesh.normals=data.normals.Select(Local).ToArray();
        mesh.uv=data.uv;
        mesh.uv2=data.uv2;
        mesh.triangles=data.submeshes[0].GetBaseTriangles();
        mesh.RecalculateBounds();
        go.GetComponent<MeshFilter>().sharedMesh=mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/AnimeFemale/"+id+".mat");
        float yaw=category switch { "Feet"=>122, "Hair"=>-25, "Helmet"=>160,"Hands"=>158, _=>178 };
        float pitch=category switch { "Feet"=>8, "Helmet"=>18, "Legs"=>5, _=>2 };
        var orientation=Quaternion.Euler(pitch,yaw,0);
        var inv=Quaternion.Inverse(orientation);
        var bounds=new Bounds(inv*vertices[0],Vector3.zero);
        foreach(var v in vertices) bounds.Encapsulate(inv*v);
        Render(id+"Preview",128,orientation*bounds.center,Mathf.Max(bounds.extents.x,bounds.extents.y)*1.085f,orientation,true);
    } finally {
        Object.DestroyImmediate(go);
        Object.DestroyImmediate(mesh);
    }
}
var seen = new HashSet<string>();
try {
    foreach(var key in new[]{"A","B","C"}){
        await Preset("US General "+key);
        Angle(0);
        await Frames(5);
        var anim=avatar.GetComponent<Animator>();
        var speed=anim.speed;
        try{
            anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash,0,.15f);
            anim.speed=0;
            await Frames(6);
            int yaw=key=="A"?159:key=="B"?182:169;
            Render("USGeneral"+key+"Portrait",256,new Vector3(-.01f,1.455f,0),.451f,Quaternion.Euler(2,yaw,0),false);
            foreach(var recipe in avatar.WardrobeRecipes.Values.OfType<UMAWardrobeRecipe>()){
                if(!recipe.name.StartsWith("USGeneral")||!seen.Add(recipe.name))continue;
                var sr=recipe.PackedLoad().slotsV3.Single();
                var slot=avatar.umaData.umaRecipe.slotDataList.Single(s=>s?.slotName==sr.id);
                Item(recipe.name.Replace("_Wardrobe",""),slot,recipe.wardrobeSlot);
            }
        } finally {anim.speed=speed;}
    }
} finally {
    creator.GetType().GetMethod("LoadDefinition",flags).Invoke(creator,new object[]{saved});
    Angle(savedAngle);
}
return seen.Count;
