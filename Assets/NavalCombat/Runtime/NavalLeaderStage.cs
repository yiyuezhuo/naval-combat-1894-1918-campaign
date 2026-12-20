using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace NavalCombat.Unity
{
public sealed class NavalLeaderStage : MonoBehaviour
{
    public const int Layer=28;
    public bool Ready { get; private set; }
    public bool Failed { get; private set; }
    public RenderTexture Texture { get; private set; }
    DynamicCharacterAvatar avatar;
    RuntimeAnimatorController poseController;
    SkinnedMeshRenderer[] renderers=System.Array.Empty<SkinnedMeshRenderer>();
    Camera portraitCamera;
    Light portraitLight;
    string appearance;
    bool useSpyglass;
    bool captive;
    Transform portraitHead;
    bool visible;
    bool built;
    bool fullBody;
    float yaw,zoom=1;
    public void SetInspectionView(float angle,float scale)
    {
        fullBody=true;yaw=angle;zoom=scale;
    }
    internal float? BattleAtlasScale { get; set; }
    static readonly HashSet<int> occupiedPositions=new();
    int stagePosition;

    void Awake()
    {
        while(!occupiedPositions.Add(stagePosition))stagePosition++;
        transform.position=new Vector3(20*stagePosition,-10000,0);
        Texture=new RenderTexture(384,480,24,RenderTextureFormat.ARGB32){name="Commander portrait"};Texture.Create();
        portraitCamera=new GameObject("Portrait camera").AddComponent<Camera>();
        portraitCamera.transform.SetParent(transform,false);
        portraitCamera.targetTexture=Texture;
        portraitCamera.clearFlags=CameraClearFlags.SolidColor;
        portraitCamera.backgroundColor=Color.clear;
        portraitCamera.allowHDR=false;
        portraitCamera.cullingMask=1<<Layer;
        portraitCamera.orthographic=true;portraitCamera.nearClipPlane=.01f;portraitCamera.farClipPlane=15;
        portraitCamera.enabled=false;
        var light=portraitLight=new GameObject("Portrait light").AddComponent<Light>();
        light.transform.SetParent(transform,false);
        light.type=LightType.Directional;light.intensity=1.5f;light.cullingMask=1<<Layer;
        light.transform.rotation=Quaternion.Euler(30,160,0);
        light.enabled=false;
        RenderPipelineManager.beginCameraRendering+=OnCameraRendering;
        RenderPipelineManager.endCameraRendering+=OnCameraRendered;
    }

    public void Show(string compressed,bool useSpyglass=false,bool captive=false)
    {
        SetVisible(true);
        if(appearance==compressed && this.useSpyglass==useSpyglass && this.captive==captive)return;
        this.useSpyglass=useSpyglass;
        this.captive=captive;
        portraitHead=null;
        appearance=compressed;Ready=false;Failed=false;built=false;renderers=System.Array.Empty<SkinnedMeshRenderer>();
        portraitCamera.enabled=false;
        if(avatar!=null){avatar.gameObject.SetActive(false);Destroy(avatar.gameObject);}
        avatar=null;
        try
        {
            var definition=AvatarDefinition.FromCompressedString(compressed.Trim());
            if(string.IsNullOrWhiteSpace(definition.RaceName)||UMAAssetIndexer.Instance.GetRace(definition.RaceName)==null)
                throw new System.ArgumentException("Unknown UMA race in commander appearance.");
            var go=new GameObject("Commander UMA");go.transform.SetParent(transform,false);go.layer=Layer;
            avatar=go.AddComponent<DynamicCharacterAvatar>();
            if(BattleAtlasScale is float scale)
            {
                avatar.AtlasResolutionScale=scale;
                avatar.reuseGeneratedTextures=true;
                avatar.reuseGeneratedMeshes=true;
            }
            string pose="Naval/LeaderIdle";
            if(captive)pose="OfficerCaptive";
            else if(fullBody)pose=definition.RaceName is "Human Female 3.0" or "Anime Female" ? "OfficerInspectionFemale" : "OfficerDialogMale";
            poseController=Resources.Load<RuntimeAnimatorController>(pose);
            avatar.animationController=poseController;
            if (fullBody || captive) CharacterAnimations.CharacterClipSettings.ConfigureController(avatar, poseController);
            avatar.CharacterUpdated ??= new UMADataEvent();
            avatar.CharacterUpdated.AddListener(OnBuilt);
            avatar.LoadAvatarDefinition(definition);
        }
        catch(System.Exception e)
        {
            Failed=true;
            Debug.LogWarning("Commander appearance could not be loaded: "+e.Message);
            if(avatar!=null){Destroy(avatar.gameObject);avatar=null;}
        }
    }

    void OnBuilt(UMAData data)
    {
        if(avatar==null||data!=avatar.umaData||data.cancelled)return;
        foreach(var t in avatar.GetComponentsInChildren<Transform>(true))t.gameObject.layer=Layer;
        renderers=avatar.GetComponentsInChildren<SkinnedMeshRenderer>();
        var animator=avatar.GetComponent<Animator>();
        if(animator!=null)
        {
            animator.runtimeAnimatorController=poseController;
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion=false;
            if (captive && !fullBody && animator.isHuman)
            {
                animator.Update(0);
                portraitHead=animator.GetBoneTransform(HumanBodyBones.Head);
            }
            else if (!fullBody && !captive)
            {
                var spyglass = animator.GetComponent<NavalSpyglassPose>() ?? animator.gameObject.AddComponent<NavalSpyglassPose>();
                spyglass.Bind(animator,useSpyglass);
            }
        }
        built=true;
    }

    // All portrait actors share a layer. Scope each directional light to its
    // camera's culling and render pass, including when several previews are open.
    void OnCameraRendering(ScriptableRenderContext context,Camera camera)
    {
        portraitLight.enabled=camera==portraitCamera && built && visible;
    }

    void OnCameraRendered(ScriptableRenderContext context,Camera camera)
    {
        if(camera!=portraitCamera)return;
        portraitLight.enabled=false;
        if(built&&visible)Ready=true;
    }

    public void SetVisible(bool value)
    {
        visible=value;
        if(avatar!=null&&avatar.gameObject.activeSelf!=value)avatar.gameObject.SetActive(value);
        if(portraitCamera!=null)portraitCamera.enabled=value&&built;
    }

    void LateUpdate()
    {
        if(!visible||!built||avatar==null)return;
        if(renderers.Length==0)return;
        var bounds=renderers[0].bounds;
        foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        float height=Mathf.Max(.5f,bounds.size.y);
        var target=new Vector3(avatar.transform.position.x,bounds.min.y+height*(fullBody?.5f:.69f),avatar.transform.position.z);
        // Card capture crops the upper half of the frame. Follow the lowered head.
        if(portraitHead!=null) target=portraitHead.position-Vector3.up*(height*.16f);
        portraitCamera.orthographicSize=height*(fullBody?.57f*zoom:.37f);
        var offset = new Vector3(.45f, portraitHead != null ? -.75f : 0, 3.5f);
        portraitCamera.transform.position=target+Quaternion.Euler(0,yaw,0)*offset;
        portraitCamera.transform.LookAt(target);
        portraitCamera.enabled=true;
    }

    void OnDestroy()
    {
        occupiedPositions.Remove(stagePosition);
        RenderPipelineManager.beginCameraRendering-=OnCameraRendering;
        RenderPipelineManager.endCameraRendering-=OnCameraRendered;
        if(Texture!=null){Texture.Release();Destroy(Texture);}
    }
}
}
